using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Hearth.Core;
using static Hearth.Tracker.Win32;

namespace Hearth.Tracker;

// The part that always runs: a tray icon and a hidden window that wakes once a second, looks at
// which app is in front, and saves what it counted about every 30 seconds. It has no visible window
// of its own, so it stays small. The dashboard (Hearth.exe) is a separate program that only runs
// while it's open, or to cover an app whose time is up.
internal static unsafe class Program
{
    const uint TrayMessage = WM_APP + 1;
    const nuint TickTimer = 1;
    const int CmdOpen = 1, CmdQuit = 2;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "Hearth";

    static IntPtr _hwnd;
    static uint _taskbarCreated;
    static Store _store = null!;
    static readonly UsageCounter Counter = new();
    // Time on websites, counted a second time for the browser they're open in. Only its timer uses this.
    static readonly UsageCounter InBrowser = new();
    static readonly List<MinuteUsage> Unsaved = [], UnsavedSites = [];
    static readonly List<DateTimeOffset> UnsavedUnlocks = [];
    static Tray _tray = null!;

    static bool _locked, _displayOn = true;
    static long _lastSave, _lastSettingsCheck, _dataVersion = -1;
    static DateOnly _today;
    static readonly Dictionary<string, long> SavedToday = new(StringComparer.OrdinalIgnoreCase);

    static LimitRules _rules = null!;
    static readonly Dictionary<string, Category> CategoryCache = new(StringComparer.OrdinalIgnoreCase);
    static BedtimeSettings _bedtime = BedtimeSettings.Default;
    static readonly Grayscale Gray = new();

    // The programs covering paused apps, one for each app.
    static readonly Dictionary<string, (Process Process, long At)> Covers = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, DateOnly> Warned = new(StringComparer.OrdinalIgnoreCase);
    static string _dbPath = "";
    static string? _noticePage;   // what clicking the last notification opens
    static long _lastReportCheck = -60_000;
    static int _keysChanged;

    static long _exitAfter = -1, _startedAt;
    static bool _packaged;
#if WINDOWS10_0_19041_0_OR_GREATER
    static long _lastNotificationPoll;
    static readonly NotificationCounter Notifications = new();
#endif

    [STAThread]
    static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception e) { Log(e); return 1; }
    }

    static int Run(string[] args)
    {
        // Ask a running tracker to save and quit (the installer uses this before updating).
        if (args.Contains("--quit"))
        {
            var running = FindWindowW("HearthTracker", null);
            if (running != IntPtr.Zero) PostMessageW(running, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            return 0;
        }

        string dbPath = Store.DefaultPath();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--db" && i + 1 < args.Length) dbPath = args[++i];
            else if (args[i] == "--exit-after" && i + 1 < args.Length) _exitAfter = long.Parse(args[++i]) * 1000;
        }

        // Started by Chrome or Edge for the extension: talk over stdin and stdout, then exit.
        if (args.Length > 0 && (args[0].StartsWith("chrome-extension://", StringComparison.Ordinal) || args.Contains("--native-host")))
        {
            using var hostStore = Store.Open(dbPath);
            new NativeHost(hostStore, Console.OpenStandardInput(), Console.OpenStandardOutput()).Run();
            return 0;
        }

        // One tracker per user.
        CreateMutexW(IntPtr.Zero, true, @"Local\Hearth.Tracker");
        if (Marshal.GetLastPInvokeError() == 183 /* ERROR_ALREADY_EXISTS */) return 0;

        _dbPath = dbPath;
        _store = Store.Open(dbPath);
        _today = _store.Today();
        _startedAt = Environment.TickCount64;
        ReloadSettings();
        _packaged = IsPackaged();
        // In the .msix package, Windows starts the tracker through the package's startup task instead.
        if (!_packaged) RegisterStartup();
        // The Store version can't talk to browsers (see Edition).
        if (!Edition.IsStore)
        {
            RemoveOldName();
            CopyExtension();
            RegisterNativeHost();
            AddStoreExtension();
        }

        fixed (char* cls = "HearthTracker")
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = GetModuleHandleW(null),
                lpszClassName = cls,
            };
            RegisterClassExW(wc);
        }
        _hwnd = CreateWindowExW(0, "HearthTracker", "Hearth", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) return 1;

        WTSRegisterSessionNotification(_hwnd, 0);
        RegisterPowerSettingNotification(_hwnd, GUID_CONSOLE_DISPLAY_STATE, 0);
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        _locked = IsLocked();
        CountSignIn();

        _tray = new Tray(_hwnd, TrayMessage);
        _tray.Add();
        SetTimer(_hwnd, TickTimer, 1000, IntPtr.Zero);
        Tick();

        while (GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(msg);
            DispatchMessageW(msg);
        }
        Shutdown();
        return 0;
    }

    [UnmanagedCallersOnly]
    static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (msg)
            {
                case WM_TIMER:
                    Tick();
                    return IntPtr.Zero;
                case WM_WTSSESSION_CHANGE:
                    if ((int)wParam == WTS_SESSION_LOCK) { _locked = true; Tick(); Save(); }
                    else if ((int)wParam == WTS_SESSION_UNLOCK) { _locked = false; Tick(); }
                    return IntPtr.Zero;
                case WM_POWERBROADCAST:
                    if ((int)wParam == PBT_POWERSETTINGCHANGE)
                    {
                        var s = (POWERBROADCAST_SETTING*)lParam;
                        if (s->PowerSetting == GUID_CONSOLE_DISPLAY_STATE) { _displayOn = s->Data != 0; Tick(); }
                    }
                    else if ((int)wParam == PBT_APMSUSPEND) { Tick(); Save(); }
                    return 1;
                case WM_TIMECHANGE:
                    // Also sent when the time zone changes.
                    _store.ReloadTimeZone();
                    _todayCacheAt = -1;
                    return IntPtr.Zero;
                case WM_QUERYENDSESSION:
                    Tick();
                    Save();
                    return 1;
                case WM_ENDSESSION:
                    if (wParam != IntPtr.Zero) { Shutdown(); DestroyWindow(hwnd); }
                    return IntPtr.Zero;
                case TrayMessage:
                    int ev = (int)(lParam & 0xFFFF);
                    if (ev == WM_LBUTTONUP) OpenDashboard();
                    else if (ev == NIN_BALLOONUSERCLICK) OpenDashboard(_noticePage);
                    else if (ev == WM_RBUTTONUP || ev == WM_CONTEXTMENU) ShowMenu();
                    return IntPtr.Zero;
                case WM_DESTROY:
                    PostQuitMessage(0);
                    return IntPtr.Zero;
            }
            if (msg == _taskbarCreated && _taskbarCreated != 0) { _tray.Add(); return IntPtr.Zero; }
        }
        catch (Exception e) { Log(e); }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    // ---------- every second ----------

    static void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        var app = Foreground.Current(out var hwnd);
        // Looking at a paused screen isn't time in any app.
        if (app is not null && Covers.Values.Any(c => c.Process.Id == app.Pid && !c.Process.HasExited)) app = null;
        var program = app;
        // In Chrome or Edge, the extension says which site is in the active tab; count the site instead.
        if (app is not null && BrowserOf(app.Path) is { } browser && _store.BrowserSite(browser, now, TimeSpan.FromSeconds(6)) is { } site)
            app = app with { Key = Sites.Key(site), Name = site };
        var input = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
        uint idleMs = GetLastInputInfo(ref input) ? unchecked(GetTickCount() - input.dwTime) : 0;
        CallNtPowerInformation(16 /* SystemExecutionState */, IntPtr.Zero, 0, out uint state, 4);

        var sample = new Sample(now, app?.Key, app?.Name, _locked, _displayOn, TimeSpan.FromMilliseconds(idleMs),
            Foreground.IsFullscreen(hwnd), (state & 0x2 /* ES_DISPLAY_REQUIRED */) != 0);
        Counter.Add(sample);
        InBrowser.Add(app is not null && Sites.IsSite(app.Key) ? sample with { AppKey = program!.Key, AppName = program.Name } : sample with { AppKey = null, AppName = null });

        long tick = Environment.TickCount64;
        if (_store.Today() != _today) { Save(); _today = _store.Today(); _dataVersion = -1; ReloadSettings(); }
        if (tick - _lastSave >= 30_000) Save();
        if (tick - _lastSettingsCheck >= 900) { _lastSettingsCheck = tick; ReloadSettings(); }

        CheckPaused(program, now);
        WarnBeforeDowntime(now);
        if (tick - _lastReportCheck >= 60_000 && !_locked && _displayOn) { _lastReportCheck = tick; OfferReport(); }
#if WINDOWS10_0_19041_0_OR_GREATER
        if (_packaged && tick - _lastNotificationPoll >= 10_000)
        {
            _lastNotificationPoll = tick;
            Notifications.Poll();
            try { _store.RecordNotifications(Notifications.Take()); } catch (Exception e) { Log(e); }
        }
#endif
        Gray.Set(_bedtime.Grayscale && _bedtime.IsActive(_store.Now()));
        _tray.SetToday(TodayTotal());

        if (_exitAfter >= 0 && tick - _startedAt >= _exitAfter) DestroyWindow(_hwnd);
    }

    static string? BrowserOf(string path) => Apps.FileStem(path).ToLowerInvariant() switch
    {
        "chrome" => "chrome",
        "msedge" => "edge",
        _ => null,
    };

    static void Save()
    {
        _lastSave = Environment.TickCount64;
        Unsaved.AddRange(Counter.TakeUsage());
        UnsavedUnlocks.AddRange(Counter.TakeUnlocks());
        UnsavedSites.AddRange(InBrowser.TakeUsage());
        InBrowser.TakeUnlocks();
        bool any = Unsaved.Count > 0;
        // If the file can't be written right now, keep what was counted and try again next time.
        try
        {
            _store.Record(Unsaved, UnsavedUnlocks);
            Unsaved.Clear();
            UnsavedUnlocks.Clear();
            _store.RecordSitesInBrowser(UnsavedSites);
            UnsavedSites.Clear();
        }
        catch (Exception e) { Log(e); return; }
        if (_store.KeysChanged != _keysChanged) { _keysChanged = _store.KeysChanged; _dataVersion = -1; }
        // What was just saved is no longer pending, so read the totals again from the file next time.
        if (any) SavedToday.Clear();
        _todayCacheAt = -1;
    }

    static long UsedToday(string key)
    {
        if (!SavedToday.TryGetValue(key, out var saved))
        {
            saved = _store.UsedSeconds(key, _today);
            SavedToday[key] = saved;
        }
        double pending = Categories.FromKey(key) is { } category
            ? Counter.PendingWhere(k => !Apps.AlwaysAllowed(k) && CategoryOf(k) == category)
            : Counter.Pending(key) + InBrowser.Pending(key);
        return saved + (long)pending;
    }

    static Category CategoryOf(string key)
    {
        if (!CategoryCache.TryGetValue(key, out var c)) CategoryCache[key] = c = _store.CategoryOf(key);
        return c;
    }

    static long _todayCache, _todayCacheAt = -1;
    static long TodayTotal()
    {
        long tick = Environment.TickCount64;
        if (_todayCacheAt < 0 || tick - _todayCacheAt > 30_000) { _todayCache = _store.TotalSeconds(_today); _todayCacheAt = tick; }
        return _todayCache + (long)Counter.PendingTotal();
    }

    static void ReloadSettings()
    {
        long v = _store.DataVersion;
        if (v == _dataVersion) return;
        _dataVersion = v;
        SavedToday.Clear();
        CategoryCache.Clear();
        _rules = _store.Rules();
        _bedtime = _store.Bedtime();
        Foreground.Folders = _store.AppFolders();
    }

    static void CountSignIn()
    {
        try
        {
            if (SignedInAt() is { } at) _store.RecordSignIn(at, DateTimeOffset.UtcNow, atTheScreen: !_locked);
        }
        catch (Exception e) { Log(e); }
    }

    // ---------- limits, Focus mode and downtime ----------

    static void CheckPaused(ForegroundApp? app, DateTimeOffset now)
    {
        if (app is null || _locked) return;
        var category = CategoryOf(app.Key);
        var local = _store.ToLocal(now);
        var why = _rules.Check(app.Key, category, UsedToday, now, local);
        if (why.Reason != PauseReason.None)
        {
            // The cover goes by what's in the database, so make sure the last seconds are there.
            if (why.LimitKey.Length > 0) Save();
            StartCover(app);
            return;
        }
        // Have the cover ready a little early, so it's there the moment the time is up or downtime starts.
        var soon = TimeSpan.FromSeconds(12);
        if (!Apps.AlwaysAllowed(app.Key) && _rules.Downtime.Pauses(app.Key, now + soon, local + soon)) StartCover(app);
        if (_rules.Next(app.Key, category, UsedToday, now) is not { } next) return;
        if (next.Seconds <= soon.TotalSeconds) StartCover(app);
        var limit = next.Limit;
        if (next.Seconds <= 300 && next.Seconds > 60 && limit.MinutesPerDay > 5 && !limit.IsIgnored(now) && Warned.GetValueOrDefault(limit.AppKey) != _today)
        {
            Warned[limit.AppKey] = _today;
            var name = Categories.IsKey(limit.AppKey) ? _store.LimitName(limit.AppKey) : app.Name;
            Notify("Time limit", $"{(int)Math.Ceiling(next.Seconds / 60)} minutes left for {name} today.", "timers");
        }
    }

    static void WarnBeforeDowntime(DateTimeOffset now)
    {
        var d = _rules.Downtime;
        var local = _store.ToLocal(now);
        if (!d.Enabled || _locked || d.IsActive(local) || !d.IsActive(local.AddMinutes(5)) || Warned.GetValueOrDefault("downtime") == _today) return;
        Warned["downtime"] = _today;
        Notify("Downtime starts soon", "In 5 minutes, only the apps you allow will work.", "downtime");
    }

    // Once a week, on the first morning you're at the PC after the week ends.
    static void OfferReport()
    {
        if (_store.Setting("report.on") == "0") return;
        var first = int.TryParse(_store.Setting("week.first"), out var f) && f is >= 0 and <= 6 ? (DayOfWeek)f : DayOfWeek.Sunday;
        if (WeekReport.Due(_store.Now(), first, _store.Setting("report.shown")) is not { } start) return;
        var report = WeekReport.Make(_store, start);
        if (report.Total == 0) return;
        _store.SetSetting("report.shown", start.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        Notify("Your weekly report", report.Sentence(), "report");
    }

    static void Notify(string title, string text, string page)
    {
        _noticePage = page;
        _tray.Notify(title, text);
    }

    static void StartCover(ForegroundApp app)
    {
        long tick = Environment.TickCount64;
        if (Covers.TryGetValue(app.Key, out var c) && (!c.Process.HasExited || tick - c.At < 2_000)) return;
        var exe = Path.Combine(AppContext.BaseDirectory, "Hearth.exe");
        if (!File.Exists(exe)) return;
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var arg in new[] { "--db", _dbPath, "--paused", app.Key, app.Name }) psi.ArgumentList.Add(arg);
            if (Process.Start(psi) is { } p)
            {
                c.Process?.Dispose();
                Covers[app.Key] = (p, tick);
            }
        }
        catch (Exception e) { Log(e); }
    }

    // ---------- tray ----------

    static void ShowMenu()
    {
        var menu = CreatePopupMenu();
        AppendMenuW(menu, MF_STRING, CmdOpen, "Open Hearth");
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        AppendMenuW(menu, MF_STRING | MF_GRAYED, 0, $"Today: {Format.Duration(TodayTotal())}");
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        AppendMenuW(menu, MF_STRING, CmdQuit, "Quit");
        GetCursorPos(out var p);
        SetForegroundWindow(_hwnd);
        int cmd = TrackPopupMenu(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY, p.X, p.Y, 0, _hwnd, IntPtr.Zero);
        DestroyMenu(menu);
        if (cmd == CmdOpen) OpenDashboard();
        else if (cmd == CmdQuit) DestroyWindow(_hwnd);
    }

    static void OpenDashboard(string? page = null)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Hearth.exe");
        if (!File.Exists(exe)) return;
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        if (_dbPath != Store.DefaultPath()) { start.ArgumentList.Add("--db"); start.ArgumentList.Add(_dbPath); }
        if (page is not null) { start.ArgumentList.Add("--page"); start.ArgumentList.Add(page); }
        try { Process.Start(start); }
        catch (Exception e) { Log(e); }
    }

    // ---------- start, stop ----------

    static void RegisterStartup()
    {
        // On by default; the dashboard's settings can turn it off.
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            // Setup adds the entry on every update, so take it out again for someone who turned it off.
            if (_store.Setting("startup") == "0") { key.DeleteValue(RunValue, false); return; }
            var exe = Environment.ProcessPath;
            if (exe is not null) key.SetValue(RunValue, $"\"{exe}\"");
        }
        catch (Exception e) { Log(e); }
    }

    // Lets the Chrome and Edge extension start this program to report sites. The manifest lives in the
    // data folder, and in the package it points at the package's alias for this program.
    static void RegisterNativeHost()
    {
        try
        {
            string host = _packaged
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "HearthTracker.exe")
                : Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Hearth.Tracker.exe");
            var manifest = Path.Combine(Store.DataFolder(), NativeHost.Name + ".json");
            File.WriteAllText(manifest, NativeHost.Manifest(host, NativeHost.AllowedIds(StoreIds())));
            foreach (var browser in new[] { @"Software\Google\Chrome", @"Software\Microsoft\Edge" })
            {
                using var key = Registry.CurrentUser.CreateSubKey($@"{browser}\NativeMessagingHosts\{NativeHost.Name}");
                key.SetValue("", manifest);
            }
        }
        catch (Exception e) { Log(e); }
    }

    // The app used to be called Windows Screen Time. Remove the startup entry and browser setup it left under that name.
    static void RemoveOldName()
    {
        try
        {
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) run?.DeleteValue("WindowsScreenTime", false);
            foreach (var browser in new[] { @"Software\Google\Chrome", @"Software\Microsoft\Edge" })
                Registry.CurrentUser.DeleteSubKeyTree($@"{browser}\NativeMessagingHosts\com.siammohammad10.screentime", false);
            var data = Store.DataFolder();
            var oldManifest = Path.Combine(data, "com.siammohammad10.screentime.json");
            if (File.Exists(oldManifest)) File.Delete(oldManifest);
        }
        catch (Exception e) { Log(e); }
    }

    static NativeHost.StoreIds StoreIds() => NativeHost.StoreIds.Load(Path.Combine(AppContext.BaseDirectory, "extension", "store.json"));

    // Once the extension is in the Chrome Web Store and Edge Add-ons, point each browser at it. The browser
    // then asks you once to turn it on. (The installer can also add the same entries for every user.)
    static void AddStoreExtension()
    {
        var ids = StoreIds();
        try
        {
            if (ids.ChromeId is { } chrome)
            {
                using var key = Registry.CurrentUser.CreateSubKey($@"Software\Google\Chrome\Extensions\{chrome}");
                key.SetValue("update_url", NativeHost.ChromeStoreUpdateUrl);
            }
            if (ids.EdgeId is { } edge)
            {
                using var key = Registry.CurrentUser.CreateSubKey($@"Software\Microsoft\Edge\Extensions\{edge}");
                key.SetValue("update_url", NativeHost.EdgeStoreUpdateUrl);
            }
        }
        catch (Exception e) { Log(e); }
    }

    // Keeps a copy of the extension in the data folder, where Chrome's "Load unpacked" can always reach it.
    static void CopyExtension()
    {
        try
        {
            var from = Path.Combine(AppContext.BaseDirectory, "extension");
            if (!Directory.Exists(from)) return;
            var to = Path.Combine(Store.DataFolder(), "extension");
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (!File.Exists(target) || File.GetLastWriteTimeUtc(target) != File.GetLastWriteTimeUtc(file) || new FileInfo(target).Length != new FileInfo(file).Length)
                {
                    File.Copy(file, target, true);
                    File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(file));
                }
            }
        }
        catch (Exception e) { Log(e); }
    }

    static bool IsPackaged()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, null) != 15700 /* APPMODEL_ERROR_NO_PACKAGE */;
    }

    static bool IsLocked()
    {
        var desk = OpenInputDesktop(0, false, 0x0100 /* DESKTOP_SWITCHDESKTOP */);
        if (desk == IntPtr.Zero) return true;
        CloseDesktop(desk);
        return false;
    }

    static bool _shutDown;
    static void Shutdown()
    {
        if (_shutDown) return;
        _shutDown = true;
        try { Tick(); } catch (Exception) { }
        Save();
        Gray.Set(false);
        _tray.Remove();
        _store.Dispose();
    }

    static void Log(Exception e)
    {
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(Store.DefaultPath())!, "tracker.log");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e}\n");
        }
        catch (Exception) { }
    }
}
