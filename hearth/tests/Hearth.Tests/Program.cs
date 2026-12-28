using Hearth.Core;

if (args.Length is 2 or 3 && args[0] == "--fixture") return Fixture.Write(args[1], sites: args.Length == 2);
if (args.Length == 5 && args[0] == "--timer") return Fixture.Timer(args[1], args[2], int.Parse(args[3]), int.Parse(args[4]));
if (args.Length == 2 && args[0] == "--dump") return Fixture.Dump(args[1]);
if (args.Length == 2 && args[0] == "--big") return Fixture.Big(args[1]);
if (args.Length >= 3 && args[0] == "--set") return Fixture.Set(args[1], args[2], args[3..]);
if (args.Length == 4 && args[0] == "--rule") return Fixture.Rule(args[1], args[2], args[3]);
// The browser extension test starts this program as its native host, the way Chrome starts the tracker on Windows.
if (args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.Ordinal))
{
    var dbPath = Environment.GetEnvironmentVariable("HEARTH_DB") ?? Store.DefaultPath();
    using var hostStore = new Store(dbPath);
    new NativeHost(hostStore, Console.OpenStandardInput(), Console.OpenStandardOutput()).Run();
    return 0;
}

// A small test runner with no packages, so the tests also run where NuGet can't be reached.
// Run with: dotnet run --project tests/Hearth.Tests
var tests = new List<(string Name, Action Body)>();
void Test(string name, Action body) => tests.Add((name, body));

static void Eq<T>(T expected, T actual, string what = "")
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"{what} expected {expected}, got {actual}");
}
static void True(bool cond, string what) { if (!cond) throw new Exception(what); }

var t0 = new DateTimeOffset(2026, 12, 7, 15, 0, 0, TimeSpan.Zero); // a Monday
Sample S(int sec, string? app = "C:\\Apps\\code.exe", bool locked = false, bool display = true, int idle = 0, bool full = false, bool keepOn = false) =>
    new(t0.AddSeconds(sec), app, app is null ? null : Apps.FileStem(app), locked, display, TimeSpan.FromSeconds(idle), full, keepOn);

// ---------- counting ----------

Test("counts seconds while you're using an app", () =>
{
    var c = new UsageCounter();
    for (int s = 0; s <= 30; s++) c.Add(S(s));
    var u = c.TakeUsage();
    Eq(1, u.Count, "rows");
    Eq(30, u[0].Seconds, "seconds");
    Eq("code", u[0].AppName, "name");
});

Test("splits a stretch across minute boundaries", () =>
{
    var c = new UsageCounter();
    for (int s = 50; s <= 70; s++) c.Add(S(s));
    var u = c.TakeUsage();
    Eq(2, u.Count, "rows");
    Eq(10, u[0].Seconds, "first minute");
    Eq(10, u[1].Seconds, "second minute");
});

Test("credits time to the app that was in front", () =>
{
    var c = new UsageCounter();
    for (int s = 0; s <= 10; s++) c.Add(S(s));
    for (int s = 11; s <= 30; s++) c.Add(S(s, "C:\\Apps\\chrome.exe"));
    var u = c.TakeUsage().ToDictionary(x => x.AppName, x => x.Seconds);
    Eq(11, u["code"], "code");
    Eq(19, u["chrome"], "chrome");
});

Test("stops counting when the PC is locked or the screen is off", () =>
{
    var c = new UsageCounter();
    for (int s = 0; s <= 10; s++) c.Add(S(s));
    for (int s = 11; s <= 40; s++) c.Add(S(s, locked: true));
    for (int s = 41; s <= 50; s++) c.Add(S(s, display: false));
    Eq(11, c.TakeUsage().Sum(x => x.Seconds), "seconds");
});

Test("stops counting after five minutes with no input", () =>
{
    var c = new UsageCounter();
    for (int s = 0; s <= 400; s++) c.Add(S(s, idle: s));
    Eq(300, c.TakeUsage().Sum(x => x.Seconds), "seconds");
});

Test("keeps counting while a video keeps the screen on, or in full screen", () =>
{
    var c = new UsageCounter();
    for (int s = 0; s <= 600; s++) c.Add(S(s, idle: 1000 + s, keepOn: true));
    Eq(600, c.TakeUsage().Sum(x => x.Seconds), "video");
    var f = new UsageCounter();
    for (int s = 0; s <= 600; s++) f.Add(S(s, idle: 1000 + s, full: true));
    Eq(600, f.TakeUsage().Sum(x => x.Seconds), "full screen");
});

Test("but not for hours with no input at all", () =>
{
    var c = new UsageCounter();
    int start = (int)Rules.WatchingLimit.TotalSeconds;
    for (int s = 0; s <= 60; s++) c.Add(S(s, idle: start + s, keepOn: true));
    Eq(0, c.TakeUsage().Sum(x => x.Seconds), "seconds");
});

Test("doesn't count a sleep gap", () =>
{
    var c = new UsageCounter();
    c.Add(S(0)); c.Add(S(1));
    c.Add(S(3600)); c.Add(S(3601));
    Eq(2, c.TakeUsage().Sum(x => x.Seconds), "seconds");
});

Test("doesn't count the desktop", () =>
{
    var c = new UsageCounter();
    for (int s = 0; s <= 10; s++) c.Add(S(s, app: null));
    Eq(0, c.TakeUsage().Count, "rows");
});

Test("counts unlocks, wake-ups and the screen coming back on", () =>
{
    var c = new UsageCounter();
    c.Add(S(0)); c.Add(S(1));                     // tracker starts: not an unlock
    c.Add(S(2, locked: true)); c.Add(S(3, locked: true));
    c.Add(S(4));                                   // unlock 1
    c.Add(S(5, display: false)); c.Add(S(6));      // screen back on: 2
    c.Add(S(5000));                                // woke from sleep: 3
    var u = c.TakeUnlocks();
    Eq(3, u.Count, "unlocks");
    Eq(t0.AddSeconds(4), u[0], "first");
    Eq(0, c.TakeUnlocks().Count, "taken");
});

Test("carries fractions of a second over", () =>
{
    var c = new UsageCounter();
    var at = t0;
    for (int i = 0; i <= 5; i++) { c.Add(new Sample(at, "a.exe", "a", false, true, TimeSpan.Zero, false, false)); at = at.AddMilliseconds(500); }
    Eq(2, c.TakeUsage().Sum(x => x.Seconds), "first take");
    c.Add(new Sample(at, "a.exe", "a", false, true, TimeSpan.Zero, false, false));
    Eq(1, c.TakeUsage().Sum(x => x.Seconds), "second take");
});

// ---------- rules ----------

Test("bedtime windows cross midnight", () =>
{
    var w = new TimeWindow(new TimeOnly(22, 30), new TimeOnly(7, 0), Days.Weekdays);
    True(w.IsActive(new DateTime(2026, 12, 7, 23, 0, 0)), "Monday night");
    True(w.IsActive(new DateTime(2026, 12, 8, 6, 59, 0)), "Tuesday morning, from Monday");
    True(!w.IsActive(new DateTime(2026, 12, 8, 7, 0, 0)), "ends at 7");
    True(!w.IsActive(new DateTime(2026, 12, 7, 6, 0, 0)), "Monday morning belongs to Sunday night");
    True(w.IsActive(new DateTime(2026, 12, 12, 6, 0, 0)), "Saturday morning belongs to Friday night");
    True(!w.IsActive(new DateTime(2026, 12, 12, 23, 0, 0)), "Saturday night is off");
    var day = new TimeWindow(new TimeOnly(9, 0), new TimeOnly(17, 0), Days.Every);
    True(day.IsActive(new DateTime(2026, 12, 7, 12, 0, 0)), "daytime window");
    True(!day.IsActive(new DateTime(2026, 12, 7, 18, 0, 0)), "after it");
});

Test("timers pause an app once its time is used up", () =>
{
    var timer = new AppTimer("C:\\Apps\\discord.exe", 30);
    var focus = FocusSettings.Default;
    Eq(PauseReason.None, Pausing.Check(timer.AppKey, 29 * 60 + 59, timer, focus, t0), "just under");
    Eq(PauseReason.Timer, Pausing.Check(timer.AppKey, 30 * 60, timer, focus, t0), "used up");
    Eq(PauseReason.None, Pausing.Check(timer.AppKey, 99999, null, focus, t0), "no timer");
});

Test("Focus mode pauses its apps, except during a break", () =>
{
    var apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "C:\\Apps\\Discord.exe" };
    var focus = new FocusSettings(true, null, null, apps);
    Eq(PauseReason.Focus, Pausing.Check("c:\\apps\\discord.exe", 0, null, focus, t0), "in focus");
    Eq(PauseReason.None, Pausing.Check("c:\\apps\\code.exe", 0, null, focus, t0), "other app");
    var onBreak = focus with { BreakUntil = t0.AddMinutes(5) };
    Eq(PauseReason.None, Pausing.Check("c:\\apps\\discord.exe", 0, null, onBreak, t0), "on a break");
    Eq(PauseReason.Focus, Pausing.Check("c:\\apps\\discord.exe", 0, null, onBreak, t0.AddMinutes(6)), "break over");
    var ended = focus with { Until = t0 };
    Eq(PauseReason.None, Pausing.Check("c:\\apps\\discord.exe", 0, null, ended, t0), "until has passed");
});

Test("Windows itself and this app are never paused", () =>
{
    var timer = new AppTimer("C:\\Windows\\explorer.exe", 1);
    Eq(PauseReason.None, Pausing.Check(timer.AppKey, 9999, timer, FocusSettings.Default, t0), "explorer");
    Eq(PauseReason.None, Pausing.Check("C:\\x\\Hearth.exe", 9999, timer with { AppKey = "C:\\x\\Hearth.exe" }, FocusSettings.Default, t0), "itself");
});

Test("guesses categories from the program name", () =>
{
    Eq(Category.Browsing, Categories.Guess("C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe"), "chrome");
    Eq(Category.Social, Categories.Guess("C:\\Users\\m\\AppData\\Local\\Discord\\app-1.0\\Discord.exe"), "discord");
    Eq(Category.Utilities, Categories.Guess("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"), "packaged calculator");
    Eq(Category.Other, Categories.Guess("C:\\x\\something.exe"), "unknown");
});

Test("formats durations like the dashboard shows them", () =>
{
    Eq("0 m", Format.Duration(0), "zero");
    Eq("40 s", Format.Duration(40), "seconds");
    Eq("35 m", Format.Duration(35 * 60 + 20), "minutes");
    Eq("4 h 12 m", Format.Duration(4 * 3600 + 12 * 60), "hours");
    Eq("2 h", Format.Duration(7200), "whole hours");
});

// ---------- storage ----------

string TempDb() => Path.Combine(Path.GetTempPath(), $"st-test-{Guid.NewGuid():N}.db");
var chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

Test("saves usage and adds up a day by hour, app and category", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        // 9:00 to 9:10 local on Dec 7 is 15:00 UTC.
        var c = new UsageCounter();
        for (int s = 0; s < 600; s++) c.Add(S(s));
        for (int s = 600; s <= 900; s++) c.Add(S(s, "C:\\Apps\\chrome.exe"));
        store.Record(c.TakeUsage(), [t0]);
        var day = store.Day(new DateOnly(2026, 12, 7));
        Eq(900L, day.TotalSeconds, "total");
        Eq("code", day.Apps[0].App.Name, "top app");
        Eq(600L, day.Apps[0].Seconds, "top app time");
        Eq(600L, day.HourByCategory[9, (int)Category.Productivity], "9 am productivity");
        Eq(300L, day.ByCategory[Category.Browsing], "browsing");
        Eq(1, day.Unlocks, "unlocks");
        Eq(9, day.FirstUnlock!.Value.Hour, "first unlock hour");
        Eq(0L, store.Day(new DateOnly(2026, 12, 8)).TotalSeconds, "next day empty");
        Eq(600L, store.UsedSeconds("C:\\Apps\\CODE.exe", new DateOnly(2026, 12, 7)), "used, any case");
    }
    File.Delete(path);
});

Test("never stores more than 60 seconds in a minute", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        var m = t0.ToUnixTimeSeconds() / 60;
        store.Record([new MinuteUsage(m, "a.exe", "a", 50)], []);
        store.Record([new MinuteUsage(m, "a.exe", "a", 50)], []);
        Eq(60L, store.TotalSeconds(new DateOnly(2026, 12, 7)), "capped");
    }
    File.Delete(path);
});

Test("days follow local midnight, including daylight saving changes", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        // Nov 1 2026 is 25 hours long in Chicago.
        var start = store.StartOf(new DateOnly(2026, 11, 1));
        var end = store.StartOf(new DateOnly(2026, 11, 2));
        Eq(25.0, (end - start).TotalHours, "fall back day");
        Eq(new DateTimeOffset(2026, 11, 1, 5, 0, 0, TimeSpan.Zero), start, "starts at 05:00 UTC");
    }
    File.Delete(path);
});

Test("adds up a week and a daily average", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        var monday = new DateOnly(2026, 12, 7);
        for (int d = 0; d < 7; d++)
        {
            var noon = store.StartOf(monday.AddDays(d)).AddHours(12);
            var rows = Enumerable.Range(0, d + 1).Select(i => new MinuteUsage(noon.ToUnixTimeSeconds() / 60 + i, "C:\\g\\steam.exe", "Steam", 60)).ToList();
            store.Record(rows, []);
        }
        var week = store.Week(monday);
        Eq(60L, week.DayTotals[0], "Monday");
        Eq(420L, week.DayTotals[6], "Sunday");
        Eq(28L * 60, week.TotalSeconds, "total");
        Eq(Category.Games, week.Apps[0].App.Category, "category");
        Eq((60L + 120 + 180 + 240 + 300 + 360 + 420) / 7, store.DailyAverage(monday.AddDays(7)), "average");
    }
    File.Delete(path);
});

Test("keeps timers, bedtime, focus apps and category changes", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        store.SetTimer("C:\\Apps\\Discord.exe", 45);
        store.SetTimer("C:\\Apps\\steam.exe", 60);
        store.SetTimer("C:\\Apps\\steam.exe", null);
        var timers = store.Timers();
        Eq(1, timers.Count, "timers");
        Eq(45, timers[0].MinutesPerDay, "minutes");

        Eq(false, store.Bedtime().Enabled, "bedtime off by default");
        store.SetBedtime(new BedtimeSettings(true, new TimeWindow(new TimeOnly(22, 15), new TimeOnly(6, 45), Days.Weekdays), false));
        var b = store.Bedtime();
        Eq(true, b.Enabled, "on");
        Eq(new TimeOnly(22, 15), b.Window.Start, "start");
        Eq(Days.Weekdays, b.Window.Days, "days");
        Eq(false, b.Grayscale, "grayscale");

        store.SetFocusApp("C:\\Apps\\Discord.exe", true);
        store.SetFocus(true, null, t0.AddMinutes(5));
        var f = store.Focus();
        True(f.On && f.Apps.Contains("c:\\apps\\discord.exe"), "focus app kept");
        Eq(t0.AddMinutes(5), f.BreakUntil!.Value, "break");

        store.SetCategory("C:\\Apps\\Discord.exe", Category.Productivity);
        Eq(Category.Productivity, store.FindApp("C:\\Apps\\Discord.exe")!.Category, "category override");
        store.SetCategory("C:\\Apps\\Discord.exe", null);
        Eq(Category.Social, store.FindApp("C:\\Apps\\Discord.exe")!.Category, "back to the guess");
    }
    File.Delete(path);
});

Test("notices writes from another connection", () =>
{
    var path = TempDb();
    using (var a = new Store(path, chicago))
    using (var b = new Store(path, chicago))
    {
        long before = a.DataVersion;
        b.SetTimer("x.exe", 10);
        True(a.DataVersion != before, "data_version changed");
        Eq(1, a.Timers().Count, "sees the timer");
    }
    File.Delete(path);
});

// ---------- websites ----------

Test("turns addresses into site names", () =>
{
    Eq("youtube.com", Sites.SiteOf("https://www.youtube.com/watch?v=abc"), "www");
    Eq("facebook.com", Sites.SiteOf("https://m.facebook.com/"), "subdomain");
    Eq("bbc.co.uk", Sites.SiteOf("https://www.bbc.co.uk/news"), "second level");
    Eq("prothomalo.com.bd", Sites.SiteOf("https://en.prothomalo.com.bd/"), "bd");
    Eq("localhost", Sites.SiteOf("http://localhost:8080/"), "localhost");
    Eq("192.168.1.1", Sites.SiteOf("http://192.168.1.1/"), "ip");
    Eq<string?>(null, Sites.SiteOf("chrome://settings"), "browser page");
    Eq<string?>(null, Sites.SiteOf("file:///C:/x.html"), "file");
    Eq<string?>(null, Sites.SiteOf("not a url"), "junk");
    Eq(Category.Entertainment, Categories.Guess("site:youtube.com"), "category");
    Eq(Category.Education, Categories.Guess("site:depts.ttu.edu"), "edu");
    Eq(Category.Browsing, Categories.Guess("site:example.com"), "default");
});

byte[] Frame(string json)
{
    var body = System.Text.Encoding.UTF8.GetBytes(json);
    var all = new byte[body.Length + 4];
    BitConverter.GetBytes((uint)body.Length).CopyTo(all, 0);
    body.CopyTo(all, 4);
    return all;
}

List<string> Unframe(byte[] data)
{
    var list = new List<string>();
    int i = 0;
    while (i + 4 <= data.Length)
    {
        int n = (int)BitConverter.ToUInt32(data, i);
        list.Add(System.Text.Encoding.UTF8.GetString(data, i + 4, n));
        i += 4 + n;
    }
    return list;
}

Test("the native host records the active site and answers with paused sites", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        var now = t0;
        store.SetTimer("site:youtube.com", 30);
        store.Record([new MinuteUsage(now.ToUnixTimeSeconds() / 60 - 40, "site:youtube.com", "youtube.com", 60)], []);
        var input = new MemoryStream([.. Frame("{\"type\":\"active\",\"browser\":\"chrome\",\"site\":\"www.YouTube.com\"}"), .. Frame("{\"type\":\"active\",\"browser\":\"edge\",\"site\":null}")]);
        var output = new MemoryStream();
        new NativeHost(store, input, output) { Clock = () => now }.Run();
        var replies = Unframe(output.ToArray());
        Eq(2, replies.Count, "a reply per message");
        True(replies[0].Contains("\"paused\":[]"), "not paused yet: " + replies[0]);
        Eq("youtube.com", store.BrowserSite("chrome", now, TimeSpan.FromSeconds(6)), "site saved, cleaned");
        Eq<string?>(null, store.BrowserSite("edge", now, TimeSpan.FromSeconds(6)), "no site in edge");
        Eq<string?>(null, store.BrowserSite("chrome", now.AddSeconds(10), TimeSpan.FromSeconds(6)), "too old to trust");

        // Use up the timer: 30 minutes today.
        var rows = Enumerable.Range(1, 30).Select(i => new MinuteUsage(now.ToUnixTimeSeconds() / 60 - i, "site:youtube.com", "youtube.com", 60)).ToList();
        store.Record(rows, []);
        var state = System.Text.Encoding.UTF8.GetString(new NativeHost(store, Stream.Null, Stream.Null) { Clock = () => now }.State());
        True(state.Contains("\"site\":\"youtube.com\",\"reason\":\"timer\",\"minutes\":30"), "paused by timer: " + state);
    }
    File.Delete(path);
});

Test("the native host pauses Focus mode sites and takes breaks", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        var now = t0;
        store.SetFocusApp("site:reddit.com", true);
        store.SetFocus(true);
        var host = new NativeHost(store, new MemoryStream(Frame("{\"type\":\"break\",\"minutes\":5}")), new MemoryStream()) { Clock = () => now };
        True(System.Text.Encoding.UTF8.GetString(host.State()).Contains("reddit.com"), "paused in focus");
        host.Run();
        True(!System.Text.Encoding.UTF8.GetString(host.State()).Contains("reddit.com"), "free during the break");
        Eq(now.AddMinutes(5), store.Focus().BreakUntil!.Value, "break saved");
    }
    File.Delete(path);
});

Test("the native host ignores junk and stops at the end of input", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        var output = new MemoryStream();
        var input = new MemoryStream([.. Frame("not json"), 0xFF, 0xFF, 0xFF, 0x7F]);
        new NativeHost(store, input, output).Run();
        Eq(1, Unframe(output.ToArray()).Count, "answered the junk, then stopped at the oversized length");
    }
    File.Delete(path);
});

Test("writes a native host manifest Chrome can read", () =>
{
    var m = NativeHost.Manifest("Hearth.Tracker.exe", ["abc"]);
    using var doc = System.Text.Json.JsonDocument.Parse(m);
    Eq("com.siammohammad10.hearth", doc.RootElement.GetProperty("name").GetString(), "name");
    Eq("chrome-extension://abc/", doc.RootElement.GetProperty("allowed_origins")[0].GetString(), "origin");
});

Test("keeps notification counts by app", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        store.RecordNotifications([(t0, "Discord", "Discord"), (t0.AddMinutes(1), "Discord", "Discord"), (t0.AddMinutes(2), "Microsoft.Outlook", "Outlook"), (t0.AddDays(1), "Discord", "Discord")]);
        var n = store.Notifications(new DateOnly(2026, 12, 7));
        Eq(2, n.Count, "apps");
        Eq(("Discord", 2), n[0], "most first");
        Eq(("Outlook", 1), n[1], "then the rest");
    }
    File.Delete(path);
});

Test("the widget's cards are valid and filled from the day's numbers", () =>
{
    var path = TempDb();
    using (var store = new Store(path))
    {
        var today = store.Today();
        var noon = store.StartOf(today).AddHours(12).ToUnixTimeSeconds() / 60;
        store.Record([.. Enumerable.Range(0, 90).Select(i => new MinuteUsage(noon + i, "C:\\a\\code.exe", "Visual Studio Code", 60)),
                      .. Enumerable.Range(0, 30).Select(i => new MinuteUsage(noon + 100 + i, "site:youtube.com", "youtube.com", 60))], []);
        store.SetTimer("site:youtube.com", 35);
        foreach (var size in Enum.GetValues<WidgetCardSize>())
        {
            using var template = System.Text.Json.JsonDocument.Parse(WidgetCards.Template(size));
            Eq("AdaptiveCard", template.RootElement.GetProperty("type").GetString(), $"{size} card type");
            using var data = System.Text.Json.JsonDocument.Parse(WidgetCards.Data(store, size));
            Eq("2 h", data.RootElement.GetProperty("total").GetString(), $"{size} total");
            int apps = data.RootElement.GetProperty("apps").GetArrayLength();
            Eq(size == WidgetCardSize.Small ? 0 : 2, apps, $"{size} apps");
            // Every ${name} the template uses must be in the data.
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(WidgetCards.Template(size), @"\$\{!?(\w+)\}"))
            {
                var key = m.Groups[1].Value;
                bool inTop = data.RootElement.TryGetProperty(key, out _);
                bool inApp = apps > 0 && data.RootElement.GetProperty("apps")[0].TryGetProperty(key, out _);
                bool inTimer = key == "text";
                True(inTop || inApp || inTimer, $"{size}: ${{{key}}} has data");
            }
        }
        using var large = System.Text.Json.JsonDocument.Parse(WidgetCards.Data(store, WidgetCardSize.Large));
        Eq("youtube.com: 5 m left", large.RootElement.GetProperty("timers")[0].GetProperty("text").GetString(), "timer running low");
    }
    File.Delete(path);
});

Test("updating from 0.5 brings back the browser table", () =>
{
    var path = TempDb();
    using (new Store(path, chicago)) { }
    using (var db = new Db(path))
    {
        db.Execute("DROP TABLE browser_state");
        db.Execute("PRAGMA user_version = 4");
    }
    using (var store = new Store(path, chicago))
    {
        store.SetBrowserState("chrome", "youtube.com", t0);
        Eq("youtube.com", store.BrowserSite("chrome", t0, TimeSpan.FromSeconds(6)), "works again");
    }
    File.Delete(path);
});

Test("ignoring a limit lasts as long as it says", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        const string key = @"C:\Apps\discord.exe";
        store.SetTimer(key, 30);
        store.IgnoreTimer(key, t0.AddMinutes(1));
        var timer = store.Timers().Single();
        Eq(PauseReason.None, Pausing.Check(key, 1800, timer, FocusSettings.Default, t0), "one more minute");
        Eq(60.0, Pausing.SecondsLeft(1800, timer, t0), "a minute left");
        Eq(PauseReason.Timer, Pausing.Check(key, 1860, timer, FocusSettings.Default, t0.AddMinutes(1)), "then paused again");
        store.SetTimer(key, 20);
        Eq(PauseReason.Timer, Pausing.Check(key, 1860, store.Timers().Single(), FocusSettings.Default, t0), "changing the timer ends it");
    }
    File.Delete(path);
});

Test("starts again when the history file is damaged, and keeps the old one", () =>
{
    var dir = Directory.CreateTempSubdirectory().FullName;
    var path = Path.Combine(dir, "usage.db");
    File.WriteAllText(path, new string('x', 9000));
    using (var store = Store.Open(path))
    {
        store.SetTimer("steam.exe", 30);
        Eq(1, store.Timers().Count, "a working file");
    }
    Eq(1, Directory.GetFiles(dir, "usage-damaged-*.db").Length, "the old file is kept");
    using (var store = Store.Open(path)) Eq(1, store.Timers().Count, "and a good file is left alone");
    Directory.Delete(dir, true);
});

Test("the tracker, dashboard and browser host can write at the same moment", () =>
{
    var path = TempDb();
    new Store(path, chicago).Dispose();
    var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();
    var threads = Enumerable.Range(0, 4).Select(n => new Thread(() =>
    {
        try
        {
            using var store = new Store(path, chicago);
            for (int i = 0; i < 60; i++)
            {
                store.Record([new MinuteUsage(29_000_000 + i, $"app{i}.exe", $"App {i}", 10)], []);
                store.SetTimer($"app{i}.exe", 10 + n);
            }
        }
        catch (Exception e) { errors.Add(e); }
    })).ToList();
    threads.ForEach(t => t.Start());
    threads.ForEach(t => t.Join());
    Eq("", string.Join("; ", errors.Select(e => e.Message)), "errors");
    using (var store = new Store(path, chicago))
    {
        Eq(60, store.AllApps().Count, "each app once");
        Eq(60, store.Timers().Count, "timers");
    }
    File.Delete(path);
});

Test("limits can differ by day", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        const string key = @"C:\Apps\steam.exe";
        store.SetTimer(key, 60, [180, 60, 60, 60, 60, 60, 180]);
        Eq(60, store.Timers(new DateOnly(2026, 12, 7)).Single().MinutesPerDay, "Monday");
        Eq(180, store.Timers(new DateOnly(2026, 12, 6)).Single().MinutesPerDay, "Sunday");
        Eq("1 h on weekdays, 3 h on weekends", store.Timers().Single().Describe(), "in words");
        store.SetTimer(key, 60, [AppTimer.NoLimit, 60, 60, 60, 60, 60, AppTimer.NoLimit]);
        Eq(false, store.Timers(new DateOnly(2026, 12, 6)).Single().IsLimited, "no limit on Sunday");
        store.SetTimer(key, 45);
        Eq("45 m a day", store.Timers().Single().Describe(), "back to one limit");
    }
    File.Delete(path);
});

Test("a category's limit counts everything in it", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        long minute = t0.ToUnixTimeSeconds() / 60;
        var day = DateOnly.FromDateTime(store.ToLocal(t0));
        const string discord = @"C:\Apps\discord.exe", slack = @"C:\Apps\slack.exe", code = @"C:\Apps\code.exe";
        store.Record([new MinuteUsage(minute, discord, "Discord", 40), new MinuteUsage(minute, "site:reddit.com", "reddit.com", 20), new MinuteUsage(minute, code, "Code", 60)], []);
        var social = Categories.Key(Category.Social);
        store.SetTimer(social, 1);
        Eq(60L, store.UsedSeconds(social, day), "an app and a site together");
        Verdict Check(string key) => store.Rules().Check(key, store.CategoryOf(key), k => store.UsedSeconds(k, day), t0, store.ToLocal(t0));
        Eq(new Verdict(PauseReason.Category, social, 1), Check(discord), "discord");
        Eq(PauseReason.Category, Check(slack).Reason, "one not opened yet today");
        Eq(PauseReason.None, Check(code).Reason, "another category");
        store.IgnoreTimer(social, t0.AddMinutes(15));
        Eq(PauseReason.None, Check(discord).Reason, "ignored for all of it");
        store.SetTimer(discord, 1);
        Eq(PauseReason.None, Check(discord).Reason, "its own limit isn't used up");
        store.SetCategory(code, Category.Social);
        store.SetTimer(social, 2);
        Eq(120L, store.UsedSeconds(social, day), "follows a changed category");
        Eq("Social", store.LimitName(social), "name");
        store.SetTimer(social, null);
        Eq(1, store.Timers().Count, "removed");
    }
    File.Delete(path);
});

Test("downtime pauses everything but the apps you allow", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        const string steam = @"C:\Apps\steam.exe", word = @"C:\Apps\winword.exe";
        var night = new DateTime(2026, 12, 7, 22, 30, 0);
        var now = store.ToInstant(night);
        store.SetDowntime(true, new TimeWindow(new TimeOnly(22, 0), new TimeOnly(7, 0), Days.Weekdays));
        store.SetDowntimeApp(word, true);
        PauseReason Check(string key, DateTime at) => store.Rules().Check(key, store.CategoryOf(key), _ => 0, store.ToInstant(at), at).Reason;
        Eq(PauseReason.Downtime, Check(steam, night), "not allowed");
        Eq(PauseReason.None, Check(word, night), "allowed");
        Eq(PauseReason.None, Check(@"C:\Windows\explorer.exe", night), "Windows itself");
        Eq(PauseReason.None, Check("site:youtube.com", night), "sites follow the browser");
        Eq(PauseReason.None, Check(steam, new DateTime(2026, 12, 7, 21, 59, 0)), "before it starts");
        Eq(PauseReason.Downtime, Check(steam, new DateTime(2026, 12, 8, 6, 59, 0)), "until morning");
        store.IgnoreDowntime(steam, now.AddMinutes(15));
        Eq(PauseReason.None, Check(steam, night), "ignored");
        Eq(PauseReason.Downtime, Check(steam, night.AddMinutes(15)), "for 15 minutes");
        Eq(new DateTime(2026, 12, 8, 7, 0, 0), store.Downtime().Window.NextEnd(night), "ends");
        store.SetDowntimeApp(steam, true);
        Eq(2, store.Downtime().Allowed.Count, "allowed later");
    }
    File.Delete(path);
});

Test("compares a week with the one before", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        var start = new DateOnly(2026, 12, 6);
        void Use(DateOnly day, string key, int minutes)
        {
            long m = store.StartOf(day).ToUnixTimeSeconds() / 60 + 600;
            store.Record([.. Enumerable.Range(0, minutes).Select(i => new MinuteUsage(m + i, key, Apps.FileStem(key), 60))], []);
        }
        Use(start.AddDays(-7), "steam.exe", 100);
        Eq(null, WeekReport.Make(store, start.AddDays(-7)).Change, "nothing before the first week");
        Use(start, "steam.exe", 40); Use(start.AddDays(2), "code.exe", 120);
        var r = WeekReport.Make(store, start);
        Eq(80 * 60L, r.Average, "average of the two days used");
        Eq(-0.2, Math.Round(r.Change!.Value, 3), "change");
        Eq(start.AddDays(2), r.BusiestDay!.Value, "busiest day");
        Eq(Category.Productivity, r.TopCategory!.Value, "top category");
        Eq(-80 * 60L, r.Changes[0].Change, "steam went down the most");
        Eq("You averaged 1 h 20 m a day last week, 20% less than the week before.", r.Sentence(), "sentence");
        Eq(0L, WeekReport.Make(store, start.AddDays(70)).Total, "an empty week");
    }
    File.Delete(path);
});

Test("offers the weekly report once, on the first day of the week", () =>
{
    var sunday = new DateTime(2026, 12, 13, 9, 0, 0);
    Eq(new DateOnly(2026, 12, 6), WeekReport.Due(sunday, DayOfWeek.Sunday, null)!.Value, "last week");
    Eq(null, WeekReport.Due(sunday, DayOfWeek.Sunday, "2026-12-06"), "already shown");
    Eq(null, WeekReport.Due(sunday.AddHours(-3), DayOfWeek.Sunday, null), "too early");
    Eq(new DateOnly(2026, 11, 30), WeekReport.Due(sunday, DayOfWeek.Monday, null)!.Value, "weeks starting on Monday");
});

Test("the browser host covers a category's sites and can ignore its limit", () =>
{
    var path = TempDb();
    using (var store = new Store(path))
    {
        long minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        store.Record([new MinuteUsage(minute, "site:reddit.com", "reddit.com", 60)], []);
        store.SetTimer(Categories.Key(Category.Social), 1);
        string Say(string json)
        {
            var body = System.Text.Encoding.UTF8.GetBytes(json);
            var input = new MemoryStream([.. BitConverter.GetBytes(body.Length), .. body]);
            var output = new MemoryStream();
            new NativeHost(store, input, output).Run();
            return System.Text.Encoding.UTF8.GetString(output.ToArray()[4..]);
        }
        var state = Say("""{"type":"active","browser":"chrome","site":"tiktok.com"}""");
        Eq(true, state.Contains("reddit.com") && state.Contains("tiktok.com") && state.Contains("\"limit\":\"Social\""), state);
        state = Say("""{"type":"ignore","site":"reddit.com","minutes":15}""");
        Eq(false, state.Contains("reddit.com"), state);
    }
    File.Delete(path);
});

Test("a browser's timer includes the websites open in it", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        long minute = t0.ToUnixTimeSeconds() / 60;
        var day = DateOnly.FromDateTime(store.ToLocal(t0));
        store.Record([new MinuteUsage(minute, "chrome.exe", "Google Chrome", 20), new MinuteUsage(minute, "site:youtube.com", "youtube.com", 40)], []);
        store.RecordSitesInBrowser([new MinuteUsage(minute, "chrome.exe", "Google Chrome", 40)]);
        Eq(60L, store.UsedSeconds("chrome.exe", day), "for the timer");
        Eq(40L, store.UsedSeconds("site:youtube.com", day), "the site alone");
        Eq(60L, store.Day(day).TotalSeconds, "not counted twice in the day");
    }
    File.Delete(path);
});

Test("a timer follows an app that updates into a new folder", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        store.SetTimer(@"C:\Local\Discord\app-1.0.9\Discord.exe", 30);
        store.App(@"C:\Local\Discord\app-1.0.10\Discord.exe", "Discord");
        Eq(@"C:\Local\Discord\app-1.0.10\Discord.exe", store.Timers().Single().AppKey, "moved");
        Eq(1, store.KeysChanged, "the tracker is told");
        store.App(@"C:\Local\slack\app-1.0.10\slack.exe", "Slack");
        Eq(2, store.AllApps().Count, "another app stays separate");
    }
    File.Delete(path);
});

Test("shows app names without .exe", () =>
{
    var path = TempDb();
    using (var store = new Store(path, chicago))
    {
        Eq("SnippingTool", store.App(@"C:\Apps\SnippingTool.exe", "SnippingTool.exe").Name, "new app");
        Eq("SnippingTool", store.FindApp(@"C:\Apps\SnippingTool.exe")!.Name, "read back");
        Eq("Google Chrome", store.App("chrome.exe", "Google Chrome").Name, "a normal name");
    }
    File.Delete(path);
});

Test("reads the extension's store IDs and allows them", () =>
{
    var path = Path.Combine(Path.GetTempPath(), $"store-{Guid.NewGuid():N}.json");
    File.WriteAllText(path, "{\"chrome\": \"abcdefghijklmnopabcdefghijklmnop\", \"edge\": \"not an id\"}");
    var ids = NativeHost.StoreIds.Load(path);
    Eq("abcdefghijklmnopabcdefghijklmnop", ids.ChromeId, "chrome");
    Eq<string?>(null, ids.EdgeId, "a bad id is ignored");
    Eq(2, NativeHost.AllowedIds(ids).Count(), "the Developer mode ID and the Chrome one");
    Eq<string?>(null, NativeHost.StoreIds.Load(path + ".missing").ChromeId, "missing file");
    File.Delete(path);
    // The real file must parse, even while its IDs are still empty.
    var real = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "extension", "store.json");
    if (File.Exists(real)) { NativeHost.StoreIds.Load(real); using var _ = System.Text.Json.JsonDocument.Parse(File.ReadAllText(real)); }
});

// ---------- signing in, and apps you haven't used yet ----------

Store NewStore(out string path) { path = Path.Combine(Path.GetTempPath(), $"new-{Guid.NewGuid():N}.db"); return new Store(path, TimeZoneInfo.Utc); }

Test("counts turning the PC on once", () =>
{
    var now = new DateTimeOffset(2026, 12, 27, 19, 0, 0, TimeSpan.Zero);
    using (var store = NewStore(out var path))
    {
        var day = new DateOnly(2026, 12, 27);
        True(store.RecordSignIn(now.AddMinutes(-20), now), "the sign-in counts");
        True(!store.RecordSignIn(now.AddMinutes(-20), now), "starting the tracker again doesn't count it again");
        Eq(1, store.Day(day).Unlocks, "unlocks");
        Eq(18, store.Day(day).FirstUnlock!.Value.Hour, "first unlock");
        True(!store.RecordSignIn(now.AddDays(-1), now), "one from yesterday is too old");
        True(!store.RecordSignIn(now.AddMinutes(-5), now, atTheScreen: false), "still locked");
        store.Record([], [now.AddMinutes(-1)]);
        True(!store.RecordSignIn(now.AddMinutes(-1).AddSeconds(-20), now), "already counted as an unlock");
        Eq(2, store.Day(day).Unlocks, "unlocks at the end");
    }
});

Test("a game's folder counts as one app and keeps its history", () =>
{
    const string folder = @"D:\SteamLibrary\steamapps\common\Test Rocket";
    using var store = NewStore(out _);
    store.Record([new MinuteUsage(100, folder + @"\bin\game.exe", "game", 60), new MinuteUsage(101, folder + @"\launcher.exe", "Launcher", 5)], []);
    var key = store.AddApp(folder + @"\Test Rocket.exe", "Test Rocket", true, folder);
    Eq(folder + @"\bin\game.exe", key, "the program already played");
    Eq("Test Rocket", store.FindApp(key)!.Name, "name");
    Eq(Category.Games, store.CategoryOf(key), "category");
    Eq(key, store.AddApp(folder + @"\other.exe", "Test Rocket", true, folder), "adding it again");
    var f = store.AppFolders().Single();
    True(f.Has(folder.ToUpperInvariant() + @"\x\y.exe") && !f.Has(folder + @" 2\game.exe") && !f.Has(folder), "what's in the folder");
    store.SetCategory(key, Category.Education);
    store.AddApp(key, "Test Rocket", true, folder);
    Eq(Category.Education, store.CategoryOf(key), "a category you chose stays");
    // An app that has never been used can have a timer too.
    var other = store.AddApp(@"C:\Apps\new.exe", "New");
    store.SetTimer(other, 45);
    Eq("New", store.LimitName(store.Timers().Single().AppKey), "a timer on an unused app");
});

Test("reads what game stores have installed", () =>
{
    var libs = GameFiles.SteamLibraries("\"libraryfolders\"\n{\n \"0\"\n {\n  \"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n \"label\" \"\"\n }\n \"1\" { \"path\" \"D:\\\\SteamLibrary\" }\n}");
    Eq(@"C:\Program Files (x86)\Steam|D:\SteamLibrary", string.Join('|', libs), "libraries");
    Eq(("Counter-Strike 2", "Counter-Strike Global Offensive"), GameFiles.SteamGame("\"AppState\" { \"appid\" \"730\" \"name\"\t\t\"Counter-Strike 2\"\n \"installdir\"\t\t\"Counter-Strike Global Offensive\" }")!.Value, "a game");
    True(GameFiles.SteamGame("\"name\" \"Steamworks Common Redistributables\" \"installdir\" \"Steamworks Shared\"") is null, "not a game");
    True(GameFiles.SteamGame("half a fi") is null, "a broken file");
    var epic = GameFiles.EpicGame("""{"AppName":"Sugar","MainGameAppName":"Sugar","DisplayName":"Rocket League","InstallLocation":"C:\\Games\\rocketleague","LaunchExecutable":"Binaries/Win64/RocketLeague.exe","AppCategories":["public","games","applications"]}""")!;
    Eq(@"Rocket League|C:\Games\rocketleague|C:\Games\rocketleague\Binaries\Win64\RocketLeague.exe", $"{epic.Name}|{epic.Folder}|{epic.Icon}", "Epic");
    True(GameFiles.EpicGame("""{"AppName":"AddOn","MainGameAppName":"Sugar","DisplayName":"Add-on","InstallLocation":"C:\\Games\\x"}""") is null, "an add-on");
    True(GameFiles.EpicGame("not json") is null, "a broken Epic file");
    Eq(@"C:\Riot Games\VALORANT\live", GameFiles.RiotFolder("a: 1\nproduct_install_full_path: \"C:/Riot Games/VALORANT/live\"\nproduct_install_root: \"C:/Riot Games\"\n"), "Riot");
});

Test("picks a game's own program", () =>
{
    string? Main(string name, params (string, long)[] files) => GameFiles.MainProgram(files, name);
    Eq(@"g\bin\cs2.exe", Main("Counter-Strike 2", (@"g\bin\cs2.exe", 4_000), (@"g\UnityCrashHandler64.exe", 9_000), (@"g\unins000.exe", 8_000)), "the biggest that isn't a helper");
    Eq(@"g\Hades.exe", Main("Hades", (@"g\Hades.exe", 10), (@"g\engine.exe", 9_000)), "one with the game's name");
    Eq(@"g\bin\rocket.exe", Main("Test Rocket", (@"g\launcher.exe", 50), (@"g\bin\rocket.exe", 50)), "the game before its launcher");
    Eq(@"g\setup.exe", Main("Odd", (@"g\setup.exe", 10)), "only a helper");
    Eq<string?>(null, Main("Empty"), "nothing there");
});

Test("the Start menu and search are part of Windows", () =>
{
    foreach (var key in new[] { "Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy!App", "MicrosoftWindows.Client.CBS_cw5n1h2txyewy!CortanaUI", "Microsoft.Windows.Search_cw5n1h2txyewy!CortanaUI", @"C:\Windows\SystemApps\x\SearchHost.exe" })
        True(Apps.IsWindowsShell(key) && Apps.AlwaysAllowed(key), key);
    True(Apps.AlwaysAllowed("windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"), "Settings is never paused");
    True(!Apps.IsWindowsShell("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"), "Spotify is an app");
    using var store = NewStore(out _);
    long minute = store.StartOf(store.Today()).ToUnixTimeSeconds() / 60;
    store.Record([new MinuteUsage(minute, "Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy!App", "Windows Start Experience Host", 20), new MinuteUsage(minute, @"C:\Apps\a.exe", "A", 30)], []);
    Eq("A", store.Day(store.Today()).Apps.Single().App.Name, "older ones aren't listed either");
});

Test("brings the history along from another version, once", () =>
{
    var dir = Directory.CreateTempSubdirectory("hearth-import").FullName;
    string from = Path.Combine(dir, "old.db"), to = Path.Combine(dir, "new.db");
    True(!Store.Import(from, to) && !File.Exists(to), "nothing to bring");
    using (var old = new Store(from))
    {
        old.Record([new MinuteUsage(old.StartOf(old.Today()).ToUnixTimeSeconds() / 60, @"C:\Apps\a.exe", "A", 30)], []);
        old.SetTimer(@"C:\Apps\a.exe", 45);
        // Still open, so part of it is in the -wal file.
        var results = new bool[4];
        Parallel.For(0, 4, i => results[i] = Store.Import(from, to));
        Eq(1, results.Count(r => r), "only one of several does it");
    }
    using (var store = new Store(to))
    {
        Eq(30L, store.Day(store.Today()).TotalSeconds, "usage");
        Eq(45, store.Timers().Single().MinutesPerDay, "timers");
        store.SetTimer(@"C:\Apps\a.exe", 60);
    }
    True(!Store.Import(from, to), "not twice");
    using (var store = new Store(to)) Eq(60, store.Timers().Single().MinutesPerDay, "what changed since is kept");
    Eq("new.db,old.db", string.Join(",", Directory.GetFiles(dir).Select(Path.GetFileName).Where(f => !f!.Contains('-')).Order()), "nothing left over");
    var bad = Path.Combine(dir, "bad.db"); File.WriteAllText(bad, new string('x', 9000));
    True(!Store.Import(bad, Path.Combine(dir, "fresh.db")) && !File.Exists(Path.Combine(dir, "fresh.db")), "a damaged one isn't brought along");
});

// ---------- run ----------

int failed = 0;
foreach (var (name, body) in tests)
{
    try { body(); Console.WriteLine($"ok    {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"FAIL  {name}\n      {e.Message}"); }
}
Console.WriteLine($"\n{tests.Count - failed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
