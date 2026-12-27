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

    public static int Write(string path)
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
        var rng = new Random(7);
        for (int d = 13; d >= 0; d--)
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
        store.SetTimer(apps[5].Key, 60);
        store.SetFocusApp(apps[3].Key, true);
        store.SetFocusApp(apps[5].Key, true);
        store.SetBedtime(new BedtimeSettings(true, new TimeWindow(new TimeOnly(23, 0), new TimeOnly(7, 0), Days.Every), true));
        Console.WriteLine($"Wrote fixture data to {path}");
        return 0;
    }
}
