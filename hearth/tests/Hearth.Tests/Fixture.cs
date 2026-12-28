using Hearth.Core;

// Made-up usage for checking the dashboard's layout in CI. It's never shown as real data:
// the README's screenshots come from a real PC.
static class Fixture
{
    // A timer with some of today's minutes already used, for testing the paused screen on a real window.
    public static int Timer(string path, string appKey, int minutes, int usedSeconds)
    {
        using var store = new Store(path);
        store.SetTimer(appKey, minutes);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60, first = store.StartOf(store.Today()).ToUnixTimeSeconds() / 60;
        var rows = new List<MinuteUsage>();
        for (long m = now - 1; usedSeconds > 0 && m >= first; m--)
        {
            rows.Add(new MinuteUsage(m, appKey, Apps.FileStem(appKey), Math.Min(60, usedSeconds)));
            usedSeconds -= 60;
        }
        store.Record(rows, []);
        return usedSeconds > 0 ? 3 : 0;
    }

    // What a database holds for today, as lines the PowerShell tests can read.
    public static int Dump(string path)
    {
        using var store = new Store(path);
        foreach (var a in store.Day(store.Today()).Apps) Console.WriteLine($"app|{a.App.Key}|{a.Seconds}");
        foreach (var t in store.Timers()) Console.WriteLine($"timer|{t.AppKey}|{t.MinutesPerDay}|{store.UsedSeconds(t.AppKey, store.Today())}");
        foreach (var k in new[] { "report.shown", "open.page", "window", "startup" }) Console.WriteLine($"setting|{k}|{store.Setting(k)}");
        Console.WriteLine($"unlocks|{store.Day(store.Today()).Unlocks}");
        return 0;
    }

    // Small changes for one test: bedtime now, Focus mode on some apps, a timer, a setting.
    public static int Set(string path, string what, string[] rest)
    {
        using var store = new Store(path);
        var now = TimeOnly.FromDateTime(store.Now());
        switch (what)
        {
            case "bedtime": store.SetBedtime(new BedtimeSettings(true, new TimeWindow(now.AddHours(-1), now.AddHours(1), Days.Every), true)); break;
            case "bedtime-off": store.SetBedtime(store.Bedtime() with { Enabled = false }); break;
            case "focus": foreach (var key in rest) store.SetFocusApp(key, true); store.SetFocus(true); break;
            case "downtime-soon": store.SetDowntime(true, new TimeWindow(now.AddMinutes(4), now.AddHours(2), Days.Every)); break;
            case "timer": store.SetTimer(rest[0], int.Parse(rest[1])); break;
            // A game known by its folder, with a 1-minute limit that's nearly used up.
            case "game":
                var gameKey = store.AddApp(rest[0], rest[1], game: true, folder: rest[2]);
                store.SetTimer(gameKey, 1);
                store.Record([new MinuteUsage(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60, gameKey, rest[1], 48)], []);
                break;
            case "setting": store.SetSetting(rest[0], rest[1]); break;
            default: return 2;
        }
        return 0;
    }

    // Over a year of heavy use of many apps and sites, to check the pages stay quick.
    public static int Big(string path)
    {
        using var store = new Store(path);
        var rng = new Random(3);
        var keys = Enumerable.Range(0, 60).Select(i => $@"C:\Fixture\A program with a rather long name number {i}\program{i}.exe").Concat(Enumerable.Range(0, 60).Select(i => $"site:website{i}.com")).ToList();
        foreach (var k in keys) store.App(k, Sites.IsSite(k) ? Sites.Name(k) : "A program with a rather long name number " + Apps.FileStem(k));
        for (int d = 400; d >= 0; d--)
        {
            long start = store.StartOf(store.Today().AddDays(-d)).ToUnixTimeSeconds() / 60;
            var rows = new List<MinuteUsage>();
            for (int m = 480; m < 1380; m++)
            {
                rows.Add(new MinuteUsage(start + m, keys[rng.Next(keys.Count)], "", 40));
                rows.Add(new MinuteUsage(start + m, keys[rng.Next(keys.Count)], "", 20));
            }
            store.Record(rows, [.. Enumerable.Range(0, 30).Select(i => DateTimeOffset.FromUnixTimeSeconds((start + 480 + i * 30) * 60))]);
        }
        foreach (var k in keys.Take(25)) store.SetTimer(k, 30);
        return 0;
    }

    // The same for a category's limit (nearly used up in another app) or downtime that lets one app through.
    public static int Rule(string path, string kind, string appKey)
    {
        using var store = new Store(path);
        if (kind == "category")
        {
            const string word = @"C:\Fixture\winword.exe";
            store.SetTimer(Categories.Key(Category.Productivity), 1);
            store.SetCategory(appKey, Category.Productivity);
            store.Record([new MinuteUsage(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60, word, "Word", 55)], []);
        }
        else
        {
            var now = TimeOnly.FromDateTime(store.Now());
            store.SetDowntime(true, new TimeWindow(now.AddHours(-1), now.AddHours(2), Days.Every));
            store.SetDowntimeApp(appKey, true);
        }
        return 0;
    }

    public static int Write(string path, bool sites = true)
    {
        if (File.Exists(path)) File.Delete(path);
        using var store = new Store(path);
        var today = store.Today();
        var apps = new (string Key, string Name, double Weight)[]
        {
            (@"C:\Program Files\Microsoft VS Code\Code.exe", "Visual Studio Code", 5),
            (@"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google Chrome", 4),
            (@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", "Microsoft Edge", 1.5),
            (@"C:\Users\fixture\AppData\Local\Discord\app-1.0.9\Discord.exe", "Discord", 2),
            (@"C:\Users\fixture\AppData\Roaming\Spotify\Spotify.exe", "Spotify", 1.2),
            (@"C:\Program Files (x86)\Steam\steam.exe", "Steam", 1),
            (@"C:\Windows\explorer.exe", "Windows Explorer", 0.6),
            (@"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE", "Microsoft Word", 1.4),
            (@"C:\Program Files\KiCad\9.0\bin\kicad.exe", "KiCad", 0.8),
            ("site:youtube.com", "youtube.com", 1.3),
            ("site:github.com", "github.com", 0.9),
        };
        if (!sites) apps = [.. apps.Where(a => !Sites.IsSite(a.Key))];
        var rng = new Random(7);
        for (int d = 20; d >= 0; d--)
        {
            var day = today.AddDays(-d);
            var start = store.StartOf(day);
            var rows = new List<MinuteUsage>();
            var unlocks = new List<DateTimeOffset>();
            int[] activeHours = [8, 9, 10, 11, 13, 14, 15, 16, 19, 20, 21, 22];
            foreach (int h in activeHours)
            {
                int minutes = rng.Next(12, 50);
                unlocks.Add(start.AddHours(h).AddMinutes(rng.Next(0, 10)));
                for (int m = 0; m < minutes; m++)
                {
                    double pick = rng.NextDouble() * apps.Sum(a => a.Weight * (h >= 19 && a.Name is "Discord" or "Spotify" or "Steam" ? 3 : 1));
                    foreach (var a in apps)
                    {
                        pick -= a.Weight * (h >= 19 && a.Name is "Discord" or "Spotify" or "Steam" ? 3 : 1);
                        if (pick <= 0)
                        {
                            rows.Add(new MinuteUsage(start.AddHours(h).ToUnixTimeSeconds() / 60 + m, a.Key, a.Name, 60));
                            break;
                        }
                    }
                }
            }
            store.Record(rows, unlocks);
        }
        var now = DateTimeOffset.Now;
        store.RecordNotifications([.. Enumerable.Range(0, 14).Select(i => (now.AddMinutes(-10 * i), "Discord", "Discord")),
            .. Enumerable.Range(0, 6).Select(i => (now.AddMinutes(-15 * i), "Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows", "Outlook")),
            .. Enumerable.Range(0, 3).Select(i => (now.AddMinutes(-20 * i), "Chrome", "Google Chrome"))]);
        store.SetTimer(apps[3].Key, 45);
        store.SetTimer(apps[5].Key, 60, [180, 60, 60, 60, 60, 60, 180]);
        store.SetTimer(Categories.Key(Category.Entertainment), 90);
        store.SetTimer(Categories.Key(Category.Social), 120, [AppTimer.NoLimit, 45, 45, 45, 45, 45, AppTimer.NoLimit]);
        store.SetDowntime(true, new TimeWindow(new TimeOnly(22, 0), new TimeOnly(7, 0), Days.Weekdays));
        store.SetDowntimeApp(apps[7].Key, true);
        store.SetDowntimeApp(apps[4].Key, true);
        store.SetFocusApp(apps[3].Key, true);
        store.SetFocusApp(apps[5].Key, true);
        store.SetBedtime(new BedtimeSettings(true, new TimeWindow(new TimeOnly(23, 0), new TimeOnly(7, 0), Days.Every), true));
        Console.WriteLine($"Wrote fixture data to {path}");
        return 0;
    }
}
