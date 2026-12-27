using Hearth.Core;

// Sample data for the video. The video says on screen that it's sample data.
static class FilmFixture
{
    public static int Write(string path, string snake)
    {
        using var store = new Store(path);
        const string code = @"C:\Fixture\Code.exe", chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            word = @"C:\Fixture\WINWORD.EXE", kicad = @"C:\Fixture\kicad.exe", discord = @"C:\Fixture\Discord.exe",
            spotify = @"C:\Fixture\Spotify.exe", edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", explorer = @"C:\Windows\explorer.exe";
        var names = new Dictionary<string, string>
        {
            [code] = "Visual Studio Code", [chrome] = "Google Chrome", [word] = "Microsoft Word", [kicad] = "KiCad", [discord] = "Discord",
            [spotify] = "Spotify", [edge] = "Microsoft Edge", [explorer] = "Windows Explorer", [snake] = "Snake",
        };
        var rng = new Random(11);
        var today = store.Today();
        int nowHour = store.Now().Hour, nowMinute = store.Now().Minute;
        // The report compares last week with the week before.
        var thisWeek = today.AddDays(-(int)today.DayOfWeek);
        for (int d = 24; d >= 0; d--)
        {
            var day = today.AddDays(-d);
            var start = store.StartOf(day);
            int week = day >= thisWeek ? 2 : day >= thisWeek.AddDays(-7) ? 1 : 0;
            bool weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var rows = new List<MinuteUsage>();
            var unlocks = new List<DateTimeOffset>();
            foreach (int h in weekend ? new[] { 10, 11, 13, 14, 15, 17, 19, 20, 21 } : [8, 9, 10, 11, 13, 14, 15, 16, 19, 20, 21])
            {
                bool evening = h >= 19;
                int minutes = week == 0 ? rng.Next(24, 45) : rng.Next(26, 52);
                if (d == 0 && h == nowHour) minutes = Math.Min(minutes, nowMinute);
                if (d == 0 && h > nowHour) continue;
                unlocks.Add(start.AddHours(h).AddMinutes(rng.Next(0, 6)));
                (string Key, double Weight)[] pick = evening
                    ? [(snake, d == 0 ? 0 : week == 0 ? 0.8 : week == 1 ? 3.2 : 3.6), (chrome, 1.6), (discord, 1.8), (spotify, 1), (word, 0.5)]
                    : [(code, week == 0 ? 5.6 : 4.4), (chrome, 2.6), (word, week == 0 ? 4.2 : 1.7), (kicad, 1.3), (edge, 0.6), (spotify, 0.8), (explorer, 0.25), (discord, 0.5)];
                double all = pick.Sum(p => p.Weight);
                int m = 0;
                // Today's time in the game is fixed, so the timer shows a few minutes left.
                if (d == 0 && evening) for (; m < Math.Min(minutes, h == 19 ? 13 : h == 20 ? 17 : 8); m++) rows.Add(new MinuteUsage(start.AddHours(h).ToUnixTimeSeconds() / 60 + m, snake, "Snake", 60));
                while (m < minutes)
                {
                    double r = rng.NextDouble() * all;
                    var app = pick.First(p => (r -= p.Weight) <= 0 || p == pick[^1]).Key;
                    for (int run = rng.Next(1, 5); run > 0 && m < minutes; run--, m++)
                        rows.Add(new MinuteUsage(start.AddHours(h).ToUnixTimeSeconds() / 60 + m, app, names[app], 60));
                }
            }
            store.Record(rows, unlocks);
        }
        store.SetCategory(snake, Category.Games);
        store.SetTimer(discord, 60);
        store.SetTimer(Categories.Key(Category.Entertainment), 90);
        store.SetDowntime(false, new TimeWindow(new TimeOnly(22, 0), new TimeOnly(7, 0), Days.Every));
        store.SetDowntimeApp(word, true);
        store.SetFocusApp(snake, true);
        store.SetFocusApp(discord, true);
        Console.WriteLine($"Sample data for {today}, local time {store.Now():HH:mm}");
        foreach (var a in store.Day(today).Apps) Console.WriteLine($"  {a.App.Name}: {a.Seconds / 60} m");
        return 0;
    }
}
