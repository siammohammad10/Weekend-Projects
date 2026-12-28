using System.Globalization;

namespace Hearth.Core;

public sealed record AppRow(long Id, string Key, string Name, Category Category);
public sealed record AppTotal(AppRow App, long Seconds);

public sealed class DaySummary
{
    public DateOnly Date { get; init; }
    public long TotalSeconds { get; init; }
    public long[,] HourByCategory { get; init; } = new long[24, Enum.GetValues<Category>().Length]; // seconds
    public List<AppTotal> Apps { get; init; } = [];
    public Dictionary<Category, long> ByCategory { get; init; } = [];
    public int Unlocks { get; init; }
    public int[] UnlocksByHour { get; init; } = new int[24];
    public DateTime? FirstUnlock { get; init; }
}

public sealed class WeekSummary
{
    public DateOnly Start { get; init; }                 // the first day shown
    public long[] DayTotals { get; init; } = new long[7];
    public long[,] DayByCategory { get; init; } = new long[7, Enum.GetValues<Category>().Length];
    public List<AppTotal> Apps { get; init; } = [];
    public Dictionary<Category, long> ByCategory { get; init; } = [];
    public int Unlocks { get; init; }
    public long TotalSeconds => DayTotals.Sum();
}

// Everything is kept in one SQLite file in the user's AppData folder. The tracker writes usage;
// the dashboard reads it and writes settings. Neither sends anything anywhere.
public sealed class Store : IDisposable
{
    readonly Db _db;
    TimeZoneInfo _tz;
    readonly Dictionary<string, AppRow> _appsByKey = new(StringComparer.OrdinalIgnoreCase);

    public static string DataFolder()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (Edition.DataFolder(local) is { } own) { Directory.CreateDirectory(own); return own; }
        var dir = Path.Combine(local, "Hearth");
        // Before it was called Hearth, the app kept its history in "WindowsScreenTime". Bring it along once.
        var old = Path.Combine(local, "WindowsScreenTime");
        if (!Directory.Exists(dir) && Directory.Exists(old))
        {
            try { Directory.Move(old, dir); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string DefaultPath()
    {
        var path = Path.Combine(DataFolder(), "usage.db");
        // Someone who moves from the .exe version to the one in the Store keeps their history.
        if (Edition.Family is not null && Edition.IsStore)
            Import(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearth", "usage.db"), path);
        return path;
    }

    // Copies another version's history, once, if there's none here yet. The dashboard and the tracker can start together,
    // so only one of them does it while the other waits.
    public static bool Import(string from, string to)
    {
        if (File.Exists(to) || !File.Exists(from)) return false;
        var copy = to + ".import";
        void Clean() { foreach (var f in new[] { copy, copy + "-wal", copy + "-shm" }) if (File.Exists(f)) File.Delete(f); }
        try
        {
            using var turn = WaitFor(to + ".lock");
            if (turn is null || File.Exists(to)) return false;
            Clean();
            File.Copy(from, copy);
            if (File.Exists(from + "-wal")) File.Copy(from + "-wal", copy + "-wal");
            bool good;
            using (var db = new Db(copy))
            {
                good = db.Query("PRAGMA quick_check").First().Text(0) == "ok";
                if (good) db.Query("PRAGMA journal_mode=DELETE");   // puts everything in the one file
            }
            if (good) File.Move(copy, to);
            Clean();
            return good;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            try { Clean(); } catch (Exception) { }
            return false;
        }
    }

    static FileStream? WaitFor(string path)
    {
        for (int i = 0; i < 100; i++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(50); }
        }
        return null;
    }

    public Store(string path, TimeZoneInfo? tz = null)
    {
        _tz = tz ?? LocalZone();
        _db = new Db(path);
        try
        {
            _db.Query("PRAGMA journal_mode=WAL");
            _db.Execute("PRAGMA synchronous=NORMAL");
            Migrate();
        }
        catch { _db.Dispose(); throw; }
    }

    // Opens the history file. If it's damaged, for example after a power cut or a disk problem, keeps it
    // beside the new one and starts again, so counting never just stops.
    public static Store Open(string path)
    {
        try { return new Store(path); }
        catch (SqliteException e) when (e.IsDamaged)
        {
            var aside = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
                $"{Path.GetFileNameWithoutExtension(path)}-damaged-{DateTime.Now:yyyyMMdd-HHmmss}{Path.GetExtension(path)}");
            File.Move(path, aside);
            foreach (var extra in new[] { "-wal", "-shm" }) if (File.Exists(path + extra)) File.Delete(path + extra);
            return new Store(path);
        }
    }

    // The tests move midnight with HEARTH_TEST_UTC_OFFSET, in minutes, to see a day end without waiting for one.
    static TimeZoneInfo LocalZone() =>
        int.TryParse(Environment.GetEnvironmentVariable("HEARTH_TEST_UTC_OFFSET"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var m) && Math.Abs(m) <= 14 * 60
            ? TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromMinutes(m), "Test", "Test") : TimeZoneInfo.Local;

    // After the PC's time zone changes, as on a trip.
    public void ReloadTimeZone()
    {
        TimeZoneInfo.ClearCachedData();
        _tz = LocalZone();
    }

    void Migrate()
    {
        long version = _db.Scalar("PRAGMA user_version");
        if (version < 1)
        {
            _db.Transaction(() =>
            {
                _db.Execute("CREATE TABLE IF NOT EXISTS apps (id INTEGER PRIMARY KEY, key TEXT NOT NULL UNIQUE COLLATE NOCASE, name TEXT NOT NULL, category INTEGER)");
                _db.Execute("CREATE TABLE IF NOT EXISTS usage (minute INTEGER NOT NULL, app INTEGER NOT NULL, seconds INTEGER NOT NULL, PRIMARY KEY (minute, app)) WITHOUT ROWID");
                _db.Execute("CREATE TABLE IF NOT EXISTS unlocks (at INTEGER NOT NULL)");
                _db.Execute("CREATE INDEX IF NOT EXISTS unlocks_at ON unlocks (at)");
                _db.Execute("CREATE TABLE IF NOT EXISTS timers (app INTEGER PRIMARY KEY, minutes INTEGER NOT NULL)");
                _db.Execute("CREATE TABLE IF NOT EXISTS focus_apps (app INTEGER PRIMARY KEY)");
                _db.Execute("CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL)");
                _db.Execute("PRAGMA user_version = 1");
            });
        }
        if (version < 2)
        {
            _db.Transaction(() =>
            {
                // What the browser extension last reported for each browser.
                _db.Execute("CREATE TABLE IF NOT EXISTS browser_state (browser TEXT PRIMARY KEY, site TEXT, at INTEGER NOT NULL)");
                _db.Execute("PRAGMA user_version = 2");
            });
        }
        if (version < 3)
        {
            _db.Transaction(() =>
            {
                // Notifications seen in the Windows notification center (only in the .msix version).
                _db.Execute("CREATE TABLE IF NOT EXISTS notifications (at INTEGER NOT NULL, app TEXT NOT NULL, name TEXT NOT NULL)");
                _db.Execute("CREATE INDEX IF NOT EXISTS notifications_at ON notifications (at)");
                _db.Execute("PRAGMA user_version = 3");
            });
        }
        if (version < 5)
        {
            // 0.5 took the browser extension out and dropped this table; 0.6 brings the extension back.
            _db.Execute("CREATE TABLE IF NOT EXISTS browser_state (browser TEXT PRIMARY KEY, site TEXT, at INTEGER NOT NULL)");
            _db.Execute("PRAGMA user_version = 5");
        }
        if (version < 6)
        {
            _db.Transaction(() =>
            {
                // The tracker and the dashboard may both open an older file at the same moment.
                if (_db.Scalar("SELECT COUNT(*) FROM pragma_table_info('timers') WHERE name = 'ignore_until'") == 0)
                    _db.Execute("ALTER TABLE timers ADD COLUMN ignore_until INTEGER");
                // Time on websites, by the browser they were open in, so a timer on Chrome includes them.
                _db.Execute("CREATE TABLE IF NOT EXISTS browser_sites (minute INTEGER NOT NULL, app INTEGER NOT NULL, seconds INTEGER NOT NULL, PRIMARY KEY (minute, app)) WITHOUT ROWID");
                _db.Execute("PRAGMA user_version = 6");
            });
        }
        if (version < 7)
        {
            _db.Transaction(() =>
            {
                if (_db.Scalar("SELECT COUNT(*) FROM pragma_table_info('timers') WHERE name = 'days'") == 0)
                    _db.Execute("ALTER TABLE timers ADD COLUMN days TEXT");
                // Limits on whole categories, and which apps downtime lets through.
                _db.Execute("CREATE TABLE IF NOT EXISTS category_timers (category INTEGER PRIMARY KEY, minutes INTEGER NOT NULL, ignore_until INTEGER, days TEXT)");
                _db.Execute("CREATE TABLE IF NOT EXISTS downtime_apps (app INTEGER PRIMARY KEY, allowed INTEGER NOT NULL DEFAULT 0, ignore_until INTEGER)");
                _db.Execute("PRAGMA user_version = 7");
            });
        }
        if (version < 8)
        {
            _db.Transaction(() =>
            {
                // Games you added, by folder: every program in one counts as that game.
                _db.Execute("CREATE TABLE IF NOT EXISTS app_folders (folder TEXT PRIMARY KEY COLLATE NOCASE, app INTEGER NOT NULL)");
                _db.Execute("PRAGMA user_version = 8");
            });
        }
    }

    // ---------- notifications ----------

    public void RecordNotifications(IEnumerable<(DateTimeOffset At, string App, string Name)> items)
    {
        var list = items.ToList();
        if (list.Count == 0) return;
        _db.Transaction(() =>
        {
            foreach (var (at, app, name) in list) _db.Execute("INSERT INTO notifications (at, app, name) VALUES (?, ?, ?)", at.ToUnixTimeSeconds(), app, name);
        });
    }

    // Notifications on a day, by app name, most first.
    public List<(string Name, int Count)> Notifications(DateOnly day)
    {
        long from = StartOf(day).ToUnixTimeSeconds(), to = StartOf(day.AddDays(1)).ToUnixTimeSeconds();
        return _db.Query("SELECT name, COUNT(*) FROM notifications WHERE at >= ? AND at < ? GROUP BY app, name ORDER BY COUNT(*) DESC, name", from, to)
            .Select(r => (r.Text(0), r.Int(1))).ToList();
    }

    // ---------- browsers ----------

    public void SetBrowserState(string browser, string? site, DateTimeOffset at) =>
        _db.Execute("INSERT INTO browser_state (browser, site, at) VALUES (?, ?, ?) ON CONFLICT (browser) DO UPDATE SET site = excluded.site, at = excluded.at",
            browser, site, at.ToUnixTimeMilliseconds());

    // The site in the browser's active tab, if the extension reported it recently enough to trust.
    public string? BrowserSite(string browser, DateTimeOffset now, TimeSpan maxAge)
    {
        foreach (var r in _db.Query("SELECT site, at FROM browser_state WHERE browser = ?", browser))
            if (now.ToUnixTimeMilliseconds() - r.Long(1) <= maxAge.TotalMilliseconds) return r.TextOrNull(0);
        return null;
    }

    // When the extension last talked to the app from any browser.
    public DateTimeOffset? LastBrowserReport()
    {
        long at = _db.Scalar("SELECT MAX(at) FROM browser_state");
        return at > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(at) : null;
    }

    public List<string> BrowsersReporting(DateTimeOffset since) =>
        _db.Query("SELECT browser FROM browser_state WHERE at >= ? ORDER BY browser", since.ToUnixTimeMilliseconds()).Select(r => r.Text(0)).ToList();

    // Changes whenever another process (the dashboard or the tracker) commits to the file.
    public long DataVersion => _db.Scalar("PRAGMA data_version");

    // ---------- apps ----------

    public AppRow App(string key, string? name = null)
    {
        if (name is not null) name = Apps.DisplayName(name);
        if (_appsByKey.TryGetValue(key, out var cached))
        {
            if (name is not null && name != cached.Name && !string.IsNullOrWhiteSpace(name))
            {
                _db.Execute("UPDATE apps SET name = ? WHERE id = ?", name, cached.Id);
                cached = cached with { Name = name };
                _appsByKey[key] = cached;
            }
            return cached;
        }
        foreach (var r in _db.Query("SELECT id, key, name, category FROM apps WHERE key = ?", key))
        {
            var row = ToApp(r);
            _appsByKey[key] = row;
            return App(key, name);
        }
        if (MovedByUpdate(key) is { } old)
        {
            _db.Execute("UPDATE apps SET key = ? WHERE id = ?", key, old.Id);
            _appsByKey.Remove(old.Key);
            KeysChanged++;
            return App(key, name);
        }
        // Another part of Hearth may be adding the same app at this moment.
        _db.Execute("INSERT OR IGNORE INTO apps (key, name, category) VALUES (?, ?, NULL)", key, string.IsNullOrWhiteSpace(name) ? Apps.FileStem(key) : name);
        return App(key, name);
    }

    // Goes up when an app's key changed, so the tracker reads its timers again.
    public int KeysChanged { get; private set; }

    // Some apps (Discord, Slack) install each update into a new folder, "app-1.0.9" and then "app-1.0.10".
    // It's still the same app, so its history and timer move along once the old program is gone.
    AppRow? MovedByUpdate(string key)
    {
        var plain = Apps.WithoutVersion(key);
        if (plain == key) return null;
        return AllApps().FirstOrDefault(a => a.Key != key && !File.Exists(a.Key)
            && string.Equals(Apps.WithoutVersion(a.Key), plain, StringComparison.OrdinalIgnoreCase));
    }

    static AppRow ToApp(Db.Row r) =>
        new(r.Long(0), r.Text(1), Apps.DisplayName(r.Text(2)), r.IsNull(3) ? Categories.Guess(r.Text(1)) : (Category)r.Int(3));

    public AppRow? FindApp(string key)
    {
        foreach (var r in _db.Query("SELECT id, key, name, category FROM apps WHERE key = ?", key)) return ToApp(r);
        return null;
    }

    public List<AppRow> AllApps()
    {
        var list = _db.Query("SELECT id, key, name, category FROM apps").Select(ToApp).ToList();
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    // Adds an app you may not have used yet, so it can have a timer. Returns the key it's kept under.
    public string AddApp(string key, string name, bool game = false, string? folder = null)
    {
        if (folder is not null)
        {
            // If you've played it already, keep that history: use the program in the folder with the most time.
            var known = new AppFolder(folder, "", "");
            var played = _db.Query("SELECT a.key FROM apps a LEFT JOIN usage u ON u.app = a.id GROUP BY a.id ORDER BY TOTAL(u.seconds) DESC")
                .Select(r => r.Text(0)).FirstOrDefault(known.Has);
            key = AppFolders().FirstOrDefault(f => string.Equals(f.Folder, folder, StringComparison.OrdinalIgnoreCase))?.Key ?? played ?? key;
        }
        var app = App(key, name);
        if (folder is not null) _db.Execute("INSERT INTO app_folders (folder, app) VALUES (?, ?) ON CONFLICT (folder) DO UPDATE SET app = excluded.app", folder, app.Id);
        if (game && app.Category != Category.Games)
        {
            // Unless you've chosen a category for it yourself.
            _db.Execute("UPDATE apps SET category = ? WHERE id = ? AND category IS NULL", (int)Category.Games, app.Id);
            _appsByKey.Remove(key);
        }
        return key;
    }

    public List<AppFolder> AppFolders() =>
        _db.Query("SELECT f.folder, a.key, a.name FROM app_folders f JOIN apps a ON a.id = f.app").Select(r => new AppFolder(r.Text(0), r.Text(1), Apps.DisplayName(r.Text(2)))).ToList();

    public void SetCategory(string key, Category? category)
    {
        var app = App(key);
        _db.Execute("UPDATE apps SET category = ? WHERE id = ?", category is null ? null : (int)category, app.Id);
        _appsByKey.Remove(key);
    }

    // ---------- writing usage ----------

    public void Record(IReadOnlyCollection<MinuteUsage> usage, IReadOnlyCollection<DateTimeOffset> unlocks)
    {
        if (usage.Count == 0 && unlocks.Count == 0) return;
        _db.Transaction(() =>
        {
            foreach (var u in usage)
            {
                var app = App(u.AppKey, u.AppName);
                _db.Execute("INSERT INTO usage (minute, app, seconds) VALUES (?, ?, ?) ON CONFLICT (minute, app) DO UPDATE SET seconds = MIN(60, seconds + excluded.seconds)",
                    u.MinuteUtc, app.Id, Math.Min(60, u.Seconds));
            }
            foreach (var t in unlocks) _db.Execute("INSERT INTO unlocks (at) VALUES (?)", t.ToUnixTimeSeconds());
        });
    }

    // Signing in, which is how turning the PC on ends, happens before the tracker starts, so the tracker reports it here.
    // Each one counts once, however often the tracker is started after it.
    public bool RecordSignIn(DateTimeOffset at, DateTimeOffset now, bool atTheScreen = true)
    {
        var id = at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        if (Setting("signin.last") == id) return false;
        SetSetting("signin.last", id);
        // Locked straight after signing in, as after an update: unlocking it is what counts.
        if (!atTheScreen || at > now.AddMinutes(1) || at < StartOf(DateOnly.FromDateTime(ToLocal(now)))) return false;
        long t = at.ToUnixTimeSeconds();
        if (_db.Scalar("SELECT COUNT(*) FROM unlocks WHERE at BETWEEN ? AND ?", t - 60, t + 60) > 0) return false;
        _db.Execute("INSERT INTO unlocks (at) VALUES (?)", t);
        return true;
    }

    // Time spent on websites, credited to the browser as well. It only counts towards the browser's timer.
    public void RecordSitesInBrowser(IReadOnlyCollection<MinuteUsage> usage)
    {
        if (usage.Count == 0) return;
        _db.Transaction(() =>
        {
            foreach (var u in usage)
                _db.Execute("INSERT INTO browser_sites (minute, app, seconds) VALUES (?, ?, ?) ON CONFLICT (minute, app) DO UPDATE SET seconds = MIN(60, seconds + excluded.seconds)",
                    u.MinuteUtc, App(u.AppKey, u.AppName).Id, Math.Min(60, u.Seconds));
        });
    }

    // ---------- days and time zones ----------

    public DateTime ToLocal(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, _tz).DateTime;
    public DateTime Now() => ToLocal(DateTimeOffset.UtcNow);
    public DateOnly Today() => DateOnly.FromDateTime(Now());

    public DateTimeOffset StartOf(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // In the rare zones where clocks jump at midnight, the day starts at the first valid time.
        while (_tz.IsInvalidTime(local)) local = local.AddMinutes(30);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, _tz), TimeSpan.Zero);
    }

    // What a timer goes by: the app's own time and, for a browser, the websites open in it. For a category,
    // the time of everything in it that can be paused.
    public long UsedSeconds(string appKey, DateOnly day)
    {
        long from = StartOf(day).ToUnixTimeSeconds() / 60, to = StartOf(day.AddDays(1)).ToUnixTimeSeconds() / 60;
        if (Categories.FromKey(appKey) is { } category)
            return _db.Query("SELECT a.id, a.key, a.name, a.category, SUM(u.seconds) FROM usage u JOIN apps a ON a.id = u.app WHERE u.minute >= ? AND u.minute < ? GROUP BY a.id", from, to)
                .Where(r => ToApp(r).Category == category && !Apps.AlwaysAllowed(r.Text(1))).Sum(r => r.Long(4));
        var app = FindApp(appKey);
        if (app is null) return 0;
        return _db.Scalar("SELECT SUM(seconds) FROM usage WHERE app = ? AND minute >= ? AND minute < ?", app.Id, from, to)
            + _db.Scalar("SELECT SUM(seconds) FROM browser_sites WHERE app = ? AND minute >= ? AND minute < ?", app.Id, from, to);
    }

    public long TotalSeconds(DateOnly day)
    {
        long from = StartOf(day).ToUnixTimeSeconds() / 60, to = StartOf(day.AddDays(1)).ToUnixTimeSeconds() / 60;
        return _db.Scalar("SELECT SUM(seconds) FROM usage WHERE minute >= ? AND minute < ?", from, to);
    }

    // ---------- reading for the dashboard ----------

    public DaySummary Day(DateOnly day)
    {
        var start = StartOf(day);
        long from = start.ToUnixTimeSeconds() / 60, to = StartOf(day.AddDays(1)).ToUnixTimeSeconds() / 60;
        var apps = AllApps().ToDictionary(a => a.Id);
        var hours = new long[24, Enum.GetValues<Category>().Length];
        var perApp = new Dictionary<long, long>();
        var perCat = new Dictionary<Category, long>();
        long total = 0;
        foreach (var r in _db.Query("SELECT minute, app, seconds FROM usage WHERE minute >= ? AND minute < ?", from, to))
        {
            long minute = r.Long(0), appId = r.Long(1), sec = r.Long(2);
            if (!apps.TryGetValue(appId, out var app) || Apps.IsWindowsShell(app.Key)) continue;
            int hour = ToLocal(DateTimeOffset.FromUnixTimeSeconds(minute * 60)).Hour;
            hours[hour, (int)app.Category] += sec;
            perApp[appId] = perApp.GetValueOrDefault(appId) + sec;
            perCat[app.Category] = perCat.GetValueOrDefault(app.Category) + sec;
            total += sec;
        }
        var unlockHours = new int[24];
        int unlocks = 0;
        DateTime? first = null;
        foreach (var r in _db.Query("SELECT at FROM unlocks WHERE at >= ? AND at < ? ORDER BY at", from * 60, to * 60))
        {
            var local = ToLocal(DateTimeOffset.FromUnixTimeSeconds(r.Long(0)));
            unlockHours[local.Hour]++;
            unlocks++;
            first ??= local;
        }
        return new DaySummary
        {
            Date = day,
            TotalSeconds = total,
            HourByCategory = hours,
            Apps = perApp.Select(kv => new AppTotal(apps[kv.Key], kv.Value)).OrderByDescending(a => a.Seconds).ToList(),
            ByCategory = perCat,
            Unlocks = unlocks,
            UnlocksByHour = unlockHours,
            FirstUnlock = first,
        };
    }

    public WeekSummary Week(DateOnly start)
    {
        var apps = AllApps().ToDictionary(a => a.Id);
        var totals = new long[7];
        var byCat = new long[7, Enum.GetValues<Category>().Length];
        var perApp = new Dictionary<long, long>();
        var perCat = new Dictionary<Category, long>();
        int unlocks = 0;
        for (int d = 0; d < 7; d++)
        {
            var day = start.AddDays(d);
            long from = StartOf(day).ToUnixTimeSeconds() / 60, to = StartOf(day.AddDays(1)).ToUnixTimeSeconds() / 60;
            foreach (var r in _db.Query("SELECT app, SUM(seconds) FROM usage WHERE minute >= ? AND minute < ? GROUP BY app", from, to))
            {
                if (!apps.TryGetValue(r.Long(0), out var app) || Apps.IsWindowsShell(app.Key)) continue;
                long sec = r.Long(1);
                totals[d] += sec;
                byCat[d, (int)app.Category] += sec;
                perApp[app.Id] = perApp.GetValueOrDefault(app.Id) + sec;
                perCat[app.Category] = perCat.GetValueOrDefault(app.Category) + sec;
            }
            unlocks += (int)_db.Scalar("SELECT COUNT(*) FROM unlocks WHERE at >= ? AND at < ?", from * 60, to * 60);
        }
        return new WeekSummary
        {
            Start = start,
            DayTotals = totals,
            DayByCategory = byCat,
            Apps = perApp.Select(kv => new AppTotal(apps[kv.Key], kv.Value)).OrderByDescending(a => a.Seconds).ToList(),
            ByCategory = perCat,
            Unlocks = unlocks,
        };
    }

    // Average over the days before `day` that have any use, up to `days` of them.
    public long DailyAverage(DateOnly day, int days = 7)
    {
        long sum = 0;
        int counted = 0;
        for (int i = 1; i <= days; i++)
        {
            long t = TotalSeconds(day.AddDays(-i));
            if (t > 0) { sum += t; counted++; }
        }
        return counted == 0 ? 0 : sum / counted;
    }

    // ---------- settings ----------

    // The limits on apps, websites and categories, with each one's minutes for `day` (today if not given).
    public List<AppTimer> Timers(DateOnly? day = null)
    {
        int weekday = (int)(day ?? Today()).DayOfWeek;
        AppTimer Read(string key, Db.Row r)
        {
            var byDay = ParseDays(r.TextOrNull(3));
            return new AppTimer(key, byDay?[weekday] ?? r.Int(1), r.IsNull(2) ? null : DateTimeOffset.FromUnixTimeSeconds(r.Long(2)), byDay);
        }
        var list = _db.Query("SELECT a.key, t.minutes, t.ignore_until, t.days FROM timers t JOIN apps a ON a.id = t.app").Select(r => Read(r.Text(0), r)).ToList();
        list.AddRange(_db.Query("SELECT category, minutes, ignore_until, days FROM category_timers").Select(r => Read(Categories.Key((Category)r.Int(0)), r)));
        return list;
    }

    static int[]? ParseDays(string? s)
    {
        if (s is null) return null;
        var parts = s.Split(',');
        var days = new int[7];
        if (parts.Length != 7) return null;
        for (int i = 0; i < 7; i++) if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out days[i])) return null;
        return days;
    }

    public LimitRules Rules() => new(Timers().ToDictionary(t => t.AppKey, StringComparer.OrdinalIgnoreCase), Focus(), Downtime());

    public Category CategoryOf(string appKey) => FindApp(appKey)?.Category ?? Categories.Guess(appKey);

    // The app's name, or "Games" for a category's limit.
    public string LimitName(string key) => Categories.FromKey(key) is { } c ? Categories.Label(c) : FindApp(key)?.Name ?? Sites.Name(key);

    public void IgnoreTimer(string appKey, DateTimeOffset until)
    {
        if (Categories.FromKey(appKey) is { } c) _db.Execute("UPDATE category_timers SET ignore_until = ? WHERE category = ?", until.ToUnixTimeSeconds(), (int)c);
        else _db.Execute("UPDATE timers SET ignore_until = ? WHERE app = ?", until.ToUnixTimeSeconds(), App(appKey).Id);
    }

    // Pass seven limits, Sunday first, for a different one each day. No minutes removes the timer.
    public void SetTimer(string appKey, int? minutes, int[]? byDay = null)
    {
        var (table, column) = Categories.IsKey(appKey) ? ("category_timers", "category") : ("timers", "app");
        long id = Categories.FromKey(appKey) is { } c ? (int)c : App(appKey).Id;
        if (minutes is null or <= 0) { _db.Execute($"DELETE FROM {table} WHERE {column} = ?", id); return; }
        var days = byDay is { Length: 7 } ? string.Join(',', byDay.Select(m => m.ToString(CultureInfo.InvariantCulture))) : null;
        _db.Execute($"INSERT INTO {table} ({column}, minutes, days) VALUES (?, ?, ?) ON CONFLICT ({column}) DO UPDATE SET minutes = excluded.minutes, days = excluded.days, ignore_until = NULL",
            id, minutes.Value, days);
    }

    public string? Setting(string key)
    {
        foreach (var r in _db.Query("SELECT value FROM settings WHERE key = ?", key)) return r.Text(0);
        return null;
    }

    public void SetSetting(string key, string? value)
    {
        if (value is null) _db.Execute("DELETE FROM settings WHERE key = ?", key);
        else _db.Execute("INSERT INTO settings (key, value) VALUES (?, ?) ON CONFLICT (key) DO UPDATE SET value = excluded.value", key, value);
    }

    public BedtimeSettings Bedtime()
    {
        var d = BedtimeSettings.Default;
        return new BedtimeSettings(
            Setting("bedtime.on") == "1",
            new TimeWindow(ParseTime(Setting("bedtime.start"), d.Window.Start), ParseTime(Setting("bedtime.end"), d.Window.End),
                int.TryParse(Setting("bedtime.days"), out var days) ? (Days)days : d.Window.Days),
            Setting("bedtime.grayscale") is { } g ? g == "1" : d.Grayscale);
    }

    public void SetBedtime(BedtimeSettings b)
    {
        _db.Transaction(() =>
        {
            SetSetting("bedtime.on", b.Enabled ? "1" : "0");
            SetSetting("bedtime.start", b.Window.Start.ToString("HH:mm", CultureInfo.InvariantCulture));
            SetSetting("bedtime.end", b.Window.End.ToString("HH:mm", CultureInfo.InvariantCulture));
            SetSetting("bedtime.days", ((int)b.Window.Days).ToString(CultureInfo.InvariantCulture));
            SetSetting("bedtime.grayscale", b.Grayscale ? "1" : "0");
        });
    }

    public DowntimeSettings Downtime()
    {
        var d = DowntimeSettings.Default;
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ignored = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in _db.Query("SELECT a.key, d.allowed, d.ignore_until FROM downtime_apps d JOIN apps a ON a.id = d.app"))
        {
            if (r.Int(1) == 1) allowed.Add(r.Text(0));
            if (!r.IsNull(2)) ignored[r.Text(0)] = DateTimeOffset.FromUnixTimeSeconds(r.Long(2));
        }
        return new DowntimeSettings(Setting("downtime.on") == "1",
            new TimeWindow(ParseTime(Setting("downtime.start"), d.Window.Start), ParseTime(Setting("downtime.end"), d.Window.End),
                int.TryParse(Setting("downtime.days"), out var days) ? (Days)days : d.Window.Days), allowed, ignored);
    }

    // The schedule only; SetDowntimeApp and IgnoreDowntime change the apps.
    public void SetDowntime(bool enabled, TimeWindow window)
    {
        _db.Transaction(() =>
        {
            SetSetting("downtime.on", enabled ? "1" : "0");
            SetSetting("downtime.start", window.Start.ToString("HH:mm", CultureInfo.InvariantCulture));
            SetSetting("downtime.end", window.End.ToString("HH:mm", CultureInfo.InvariantCulture));
            SetSetting("downtime.days", ((int)window.Days).ToString(CultureInfo.InvariantCulture));
        });
    }

    public void SetDowntimeApp(string appKey, bool allowed) =>
        _db.Execute("INSERT INTO downtime_apps (app, allowed) VALUES (?, ?) ON CONFLICT (app) DO UPDATE SET allowed = excluded.allowed", App(appKey).Id, allowed ? 1 : 0);

    public void IgnoreDowntime(string appKey, DateTimeOffset until) =>
        _db.Execute("INSERT INTO downtime_apps (app, ignore_until) VALUES (?, ?) ON CONFLICT (app) DO UPDATE SET ignore_until = excluded.ignore_until", App(appKey).Id, until.ToUnixTimeSeconds());

    public DateTimeOffset ToInstant(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (_tz.IsInvalidTime(local)) local = local.AddMinutes(30);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, _tz), TimeSpan.Zero);
    }

    static TimeOnly ParseTime(string? s, TimeOnly fallback) =>
        TimeOnly.TryParseExact(s ?? "", "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : fallback;

    public FocusSettings Focus()
    {
        var apps = new HashSet<string>(
            _db.Query("SELECT a.key FROM focus_apps f JOIN apps a ON a.id = f.app").Select(r => r.Text(0)),
            StringComparer.OrdinalIgnoreCase);
        return new FocusSettings(Setting("focus.on") == "1", ParseInstant(Setting("focus.until")), ParseInstant(Setting("focus.break")), apps);
    }

    public void SetFocus(bool on, DateTimeOffset? until = null, DateTimeOffset? breakUntil = null)
    {
        _db.Transaction(() =>
        {
            SetSetting("focus.on", on ? "1" : "0");
            SetSetting("focus.until", until?.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            SetSetting("focus.break", breakUntil?.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        });
    }

    public void SetFocusApp(string appKey, bool included)
    {
        var app = App(appKey);
        if (included) _db.Execute("INSERT OR IGNORE INTO focus_apps (app) VALUES (?)", app.Id);
        else _db.Execute("DELETE FROM focus_apps WHERE app = ?", app.Id);
    }

    static DateTimeOffset? ParseInstant(string? s) =>
        long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? DateTimeOffset.FromUnixTimeSeconds(n) : null;

    public void DeleteAllData()
    {
        _db.Transaction(() =>
        {
            _db.Execute("DELETE FROM usage");
            _db.Execute("DELETE FROM browser_sites");
            _db.Execute("DELETE FROM unlocks");
            _db.Execute("DELETE FROM notifications");
        });
    }

    public void Dispose() => _db.Dispose();
}
