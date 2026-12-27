using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearth.Core;
using static Hearth.App.Ui;

namespace Hearth.App;

internal abstract class Page(MainWindow main)
{
    protected MainWindow Main => main;
    protected Store Store => main.Store;
    public abstract string Name { get; }
    public abstract string Glyph { get; }
    public abstract UIElement Build();
    // The part below the page's own header, for changes that keep the header still.
    public FrameworkElement? Body { get; protected set; }
}

// ---------------------------------------------------------------- activity

internal sealed class ActivityPage(MainWindow main) : Page(main)
{
    public override string Name => "Activity";
    public override string Glyph => GlyphActivity;

    bool _week;
    DateOnly _day = main.Store.Today();
    bool _showAllApps;

    public void ShowDay(DateOnly d) { _week = false; _day = d; }
    public void ShowWeek() { _week = true; }

    DateOnly WeekStart(DateOnly d)
    {
        // Weeks start on the user's first day of the week.
        var first = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        int back = ((int)d.DayOfWeek - (int)first + 7) % 7;
        return d.AddDays(-back);
    }

    public override UIElement Build()
    {
        var today = Store.Today();
        var page = Stack();

        // Header: title, Day | Week, and arrows to move through days or weeks.
        var nav = Stack(Orientation.Horizontal,
            Btn("‹", () => { _day = _day.AddDays(_week ? -7 : -1); Main.Refresh(Change.Body, enter: true, -1); }, Kind.Plain, 22).With(b => System.Windows.Automation.AutomationProperties.SetName(b, _week ? "Previous week" : "Previous day")),
            T(DateLabel(today), 15, Theme.SemiBold).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.MinWidth = 150; t.TextAlignment = TextAlignment.Center; }),
            Btn("›", () => { _day = Min(_day.AddDays(_week ? 7 : 1), today); Main.Refresh(Change.Body, enter: true, 1); }, Kind.Plain, 22).With(b =>
            {
                b.IsEnabled = _week ? WeekStart(_day) < WeekStart(today) : _day < today;
                System.Windows.Automation.AutomationProperties.SetName(b, _week ? "Next week" : "Next day");
            }));
        page.Children.Add(Row(Title("Activity"), Segmented(["Day", "Week"], _week ? 1 : 0, i => { _week = i == 1; Main.Refresh(Change.Body, enter: true, _week ? 1 : -1); })));
        page.Children.Add(nav.With(n => n.Margin = new Thickness(-8, 4, 0, 16)));

        // Chart and unlocks on the left, the apps on the right.
        var left = Stack(SectionLabel(_week ? "Daily average" : "Screen time", 0));
        var right = Stack(SectionLabel("Most used", 0));
        if (_week) BuildWeek(left, right, today); else BuildDay(left, right, today);
        Body = new Columns(left, right) { LeftShare = 0.56 };
        page.Children.Add(Body);
        return page;
    }

    static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    string DateLabel(DateOnly today)
    {
        if (_week)
        {
            var start = WeekStart(_day);
            if (start == WeekStart(today)) return "This week";
            if (start == WeekStart(today).AddDays(-7)) return "Last week";
            return $"{start:MMM d} – {start.AddDays(6):MMM d}";
        }
        if (_day == today) return "Today";
        if (_day == today.AddDays(-1)) return "Yesterday";
        return _day.ToString("dddd, MMM d", CultureInfo.CurrentCulture);
    }

    void BuildDay(StackPanel page, StackPanel right, DateOnly today)
    {
        var day = Store.Day(_day);
        var avg = Store.DailyAverage(_day);
        var groups = Charts.Groups(day.ByCategory);

        var headline = Stack(
            T(Format.Duration(day.TotalSeconds), 40, Theme.Bold).With(t => t.Margin = new Thickness(0, -4, 0, 0)));
        if (avg > 0 && day.TotalSeconds > 0)
        {
            double change = (day.TotalSeconds - avg) / (double)avg;
            var word = change >= 0 ? "above" : "below";
            headline.Children.Add(T($"{(change >= 0 ? "↑" : "↓")} {Math.Abs(change):P0} {word} your daily average of {Format.Duration(avg)}", 13, Theme.Medium, Theme.Secondary));
        }
        else if (day.TotalSeconds == 0)
        {
            headline.Children.Add(T(_day == today ? "Nothing counted yet today. Time starts counting while you use apps." : "No screen time this day.", 13, Theme.Regular, Theme.Secondary, TextWrapping.Wrap));
        }

        var chartCard = Stack(headline, Charts.Hours(day, groups, Main.ChartHeight).With(c => c.Margin = new Thickness(0, 20, 0, 0)));
        if (groups.Count > 0) chartCard.Children.Add(Charts.Legend(groups));
        page.Children.Add(Card(chartCard));

        right.Children.Add(Card(AppList(day.Apps), 8));

        page.Children.Add(SectionLabel("Unlocks"));
        var first = day.FirstUnlock is { } f ? $"First unlock at {f.ToString("t", CultureInfo.CurrentCulture)}" : "No unlocks counted";
        page.Children.Add(Card(Stack(
            Row(Stack(T(day.Unlocks.ToString(CultureInfo.CurrentCulture), 28, Theme.Bold), T(first, 13, Theme.Regular, Theme.Secondary))),
            Charts.Mini(day.UnlocksByHour, Theme.Accent).With(m => m.Margin = new Thickness(0, 14, 0, 0)),
            Caption("Unlocking the PC, waking it up, or the screen turning back on each count once.").With(c => c.Margin = new Thickness(0, 10, 0, 0)))));

        var notes = Store.Notifications(_day);
        if (notes.Count > 0 || Native.IsPackaged)
        {
            page.Children.Add(SectionLabel("Notifications"));
            var card = Stack();
            if (notes.Count > 0)
            {
                card.Children.Add(T(notes.Sum(n => n.Count).ToString(CultureInfo.CurrentCulture), 28, Theme.Bold));
                card.Children.Add(T("notifications", 13, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(0, 0, 0, 10)));
                int max = notes[0].Count;
                foreach (var (name, count) in notes.Take(8))
                {
                    var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
                    Motion.Grow(bar, upwards: false);
                    var host = new Grid();
                    host.Children.Add(bar);
                    host.SizeChanged += (_, e) => bar.Width = Math.Max(4, e.NewSize.Width * count / (double)max);
                    card.Children.Add(Row(T(name, 14, Theme.Medium), T(count.ToString(CultureInfo.CurrentCulture), 14, Theme.Medium, Theme.Secondary)));
                    card.Children.Add(host);
                }
            }
            else if (!Native.NotificationAccessAllowed())
            {
                card.Children.Add(T("Count notifications", 15, Theme.SemiBold));
                card.Children.Add(Caption("See which apps send you the most notifications. Windows asks you first; the app only counts them and never reads what they say."));
                card.Children.Add(Btn("Allow", async () => { await Native.AskForNotificationAccess(); Main.Refresh(); }, Kind.Primary).With(b => b.Margin = new Thickness(0, 12, 0, 0)));
            }
            else card.Children.Add(T(_day == today ? "No notifications yet today." : "No notifications this day.", 14, Theme.Regular, Theme.Secondary));
            page.Children.Add(Card(card));
        }
    }

    void BuildWeek(StackPanel page, StackPanel right, DateOnly today)
    {
        var start = WeekStart(_day);
        var week = Store.Week(start);
        int days = Enumerable.Range(0, 7).Count(i => start.AddDays(i) <= today && week.DayTotals[i] > 0);
        long avg = days == 0 ? 0 : week.TotalSeconds / days;
        var groups = Charts.Groups(week.ByCategory);

        var headline = Stack(
            T(Format.Duration(avg), 40, Theme.Bold).With(t => t.Margin = new Thickness(0, -4, 0, 0)),
            T($"{Format.Duration(week.TotalSeconds)} in total", 13, Theme.Medium, Theme.Secondary));
        var chartCard = Stack(headline, Charts.Week(week, groups, avg, today, Main.ChartHeight).With(c => c.Margin = new Thickness(0, 20, 0, 0)));
        if (groups.Count > 0) chartCard.Children.Add(Charts.Legend(groups));
        page.Children.Add(Card(chartCard));

        right.Children.Add(Card(AppList(week.Apps), 8));

        page.Children.Add(SectionLabel("Unlocks"));
        page.Children.Add(Card(Row(Stack(
            T(week.Unlocks.ToString(CultureInfo.CurrentCulture), 28, Theme.Bold),
            T(days == 0 ? "No unlocks counted" : $"About {Math.Round(week.Unlocks / (double)Math.Max(1, days))} a day", 13, Theme.Regular, Theme.Secondary)))));
    }

    UIElement AppList(List<AppTotal> apps)
    {
        var list = Stack();
        if (apps.Count == 0)
        {
            list.Children.Add(T("Apps you use show up here.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10)));
            return list;
        }
        long max = apps[0].Seconds;
        var shown = _showAllApps ? apps : apps.Take(Main.ListRows).ToList();
        foreach (var a in shown)
        {
            var bar = new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.CategoryBrush(a.App.Category),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0),
            };
            Motion.Grow(bar, upwards: false);
            var barHost = new Grid();
            barHost.Children.Add(bar);
            barHost.SizeChanged += (_, e) => bar.Width = Math.Max(4, e.NewSize.Width * a.Seconds / (double)max);
            var info = Stack(
                Row(T(a.App.Name, 14, Theme.SemiBold), T(Format.Duration(a.Seconds), 14, Theme.Medium, Theme.Secondary)),
                T(Sites.IsSite(a.App.Key) ? $"Website · {Categories.Label(a.App.Category)}" : Categories.Label(a.App.Category), 12, Theme.Regular, Theme.Secondary),
                barHost);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = Native.IconView(a.App.Key, a.App.Name, a.App.Category, 32);
            row.Children.Add(icon);
            Grid.SetColumn(info, 1);
            row.Children.Add(info);
            list.Children.Add(RowButton(row, () => Main.ShowTimers(a.App.Key)).With(b =>
            {
                b.ToolTip = $"Set a timer for {a.App.Name}";
                b.Margin = new Thickness(0, 0, 0, 2);
            }));
        }
        if (apps.Count > Main.ListRows)
            list.Children.Add(Btn(_showAllApps ? "Show less" : $"Show all {apps.Count}", () => { _showAllApps = !_showAllApps; Main.Refresh(Change.Body); }, Kind.Plain)
                .With(b => b.Margin = new Thickness(6, 4, 0, 4)));
        return list;
    }
}

// ---------------------------------------------------------------- app timers

internal sealed class TimersPage(MainWindow main) : Page(main)
{
    public override string Name => "App timers";
    public override string Glyph => GlyphTimer;

    string? _editing;          // app being given a timer

    public void Edit(string appKey) => _editing = appKey;

    static readonly int[] Presets = [15, 30, 45, 60, 90, 120, 180];

    public override UIElement Build()
    {
        var page = Stack(Title("App timers"),
            Caption("Give an app or a website a daily limit. When the time is up, it's paused for the rest of the day, and it starts again at midnight. Websites need the browser extension (see Settings)."));
        var today = Store.Today();
        var timers = Store.Timers();

        // Your timers on the left; on the right, the one being changed or the apps you can add one for.
        var left = Stack(SectionLabel("Timers", 0));
        var right = _editing is { } key
            ? Stack(SectionLabel("Timer", 0), Card(Editor(key, timers.FirstOrDefault(t => string.Equals(t.AppKey, key, StringComparison.OrdinalIgnoreCase)))))
            : Stack(SectionLabel("Add a timer", 0), Card(Picker(timers), 8));

        var list = Stack();
        if (timers.Count == 0) list.Children.Add(T("No app timers yet.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10, 8, 10, 8)));
        foreach (var t in timers.OrderBy(t => Store.FindApp(t.AppKey)?.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var app = Store.FindApp(t.AppKey);
            if (app is null) continue;
            long used = Store.UsedSeconds(t.AppKey, today);
            long remaining = t.MinutesPerDay * 60L - used;
            var status = t.IsIgnored(DateTimeOffset.UtcNow) && remaining <= 0
                ? t.IgnoreUntil >= Store.StartOf(today.AddDays(1)) ? "Limit ignored for today" : $"Limit ignored until {Store.ToLocal(t.IgnoreUntil!.Value).ToString("t", CultureInfo.CurrentCulture)}"
                : remaining > 0 ? $"{Format.Duration(remaining)} left today" : "Paused for the rest of today";
            list.Children.Add(RowButton(AppRow(app, $"{Format.Minutes(t.MinutesPerDay)} a day", status, remaining <= 0 && !t.IsIgnored(DateTimeOffset.UtcNow)), () => { _editing = t.AppKey; Main.Refresh(Change.Body); }, string.Equals(_editing, t.AppKey, StringComparison.OrdinalIgnoreCase)));
        }
        left.Children.Add(Card(list, 8));
        Body = new Columns(left, right) { RightFirst = _editing is not null, Margin = new Thickness(0, 22, 0, 0) };
        page.Children.Add(Body);
        return page;
    }

    Grid AppRow(AppRow app, string main, string? right, bool warn = false)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Native.IconView(app.Key, app.Name, app.Category, 30));
        var info = Stack(T(app.Name, 14, Theme.SemiBold), T(main, 12, Theme.Regular, Theme.Secondary));
        Grid.SetColumn(info, 1);
        row.Children.Add(info);
        if (right is not null)
        {
            var r = T(right, 13, Theme.Medium, warn ? Theme.Danger : Theme.Secondary).With(t => t.VerticalAlignment = VerticalAlignment.Center);
            Grid.SetColumn(r, 2);
            row.Children.Add(r);
        }
        return row;
    }

    UIElement Picker(List<AppTimer> timers)
    {
        var today = Store.Today();
        var week = Store.Week(today.AddDays(-6));
        var have = new HashSet<string>(timers.Select(t => t.AppKey), StringComparer.OrdinalIgnoreCase);
        var list = Stack();
        var apps = week.Apps.Where(a => !have.Contains(a.App.Key) && !Apps.AlwaysAllowed(a.App.Key)).ToList();
        if (apps.Count == 0) list.Children.Add(T("Apps you've used in the last week show up here.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10)));
        foreach (var a in apps.Take(30))
            list.Children.Add(RowButton(AppRow(a.App, $"{Format.Duration(a.Seconds / 7)} a day on average", null), () => { _editing = a.App.Key; Main.Refresh(Change.Body); }));
        return list;
    }

    int _draftMinutes;
    string? _draftFor;

    UIElement Editor(string key, AppTimer? existing)
    {
        var app = Store.App(key);
        if (_draftFor != key) { _draftFor = key; _draftMinutes = existing?.MinutesPerDay ?? 60; }
        var chips = new WrapPanel { Margin = new Thickness(0, 14, 0, 4) };
        foreach (var m in Presets) chips.Children.Add(Chip(Format.Minutes(m), _draftMinutes == m, () => { _draftMinutes = m; Main.Refresh(Change.Body); }));
        var stepper = Stepper(Format.Minutes(_draftMinutes),
            () => { _draftMinutes = _draftMinutes <= 5 ? Math.Max(1, _draftMinutes - 1) : Math.Max(5, _draftMinutes - 5); Main.Refresh(Change.Body); },
            () => { _draftMinutes = _draftMinutes < 5 ? _draftMinutes + 1 : Math.Min(23 * 60, _draftMinutes + 5); Main.Refresh(Change.Body); }, "limit");
        var buttons = Stack(Orientation.Horizontal,
            Btn(existing is null ? "Add timer" : "Save", () =>
            {
                Store.SetTimer(key, _draftMinutes);
                _editing = null; _draftFor = null;
                Main.Refresh(Change.Body);
            }, Kind.Primary),
            Btn("Cancel", () => { _editing = null; _draftFor = null; Main.Refresh(Change.Body); }).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
        if (existing is not null)
            buttons.Children.Add(Btn("Delete timer", () => { Store.SetTimer(key, null); _editing = null; _draftFor = null; Main.Refresh(Change.Body); }, Kind.Danger).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
        long used = Store.UsedSeconds(key, Store.Today());
        return Stack(
            AppRow(app, $"Used {Format.Duration(used)} today", null),
            chips,
            Row(T("Daily limit", 14, Theme.Medium), stepper),
            buttons.With(b => b.Margin = new Thickness(0, 18, 0, 0)));
    }
}

// ---------------------------------------------------------------- bedtime

internal sealed class BedtimePage(MainWindow main) : Page(main)
{
    public override string Name => "Bedtime";
    public override string Glyph => GlyphMoon;

    public override UIElement Build()
    {
        var b = Store.Bedtime();
        var page = Stack(Title("Bedtime"),
            Caption("At bedtime the screen turns gray, which makes it a little less tempting to keep going. It goes back to color in the morning, or as soon as you turn bedtime off."));

        // Changes start from what's saved, so two quick ones both count.
        void Save(Func<BedtimeSettings, BedtimeSettings> change) { Store.SetBedtime(change(Store.Bedtime())); Main.Refresh(Change.Body); }
        void Flip(Func<BedtimeSettings, BedtimeSettings> change) { Store.SetBedtime(change(Store.Bedtime())); Main.RefreshSoon(); }
        TimeOnly Step(TimeOnly t, int minutes) => t.AddMinutes(minutes);
        string Show(TimeOnly t) => t.ToString("t", CultureInfo.CurrentCulture);

        var left = Stack(SectionLabel("Schedule", 0));
        var right = Stack(SectionLabel("At bedtime", 0));
        var days = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var d in OrderedDays())
        {
            bool on = b.Window.Days.Has(d);
            days.Children.Add(Chip(CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(d), on, () =>
                Save(n => n with { Window = n.Window with { Days = n.Window.Days ^ DaysExt.Of(d) } })));
        }
        left.Children.Add(Card(Stack(
            Row(Stack(T("Use bedtime", 15, Theme.SemiBold), T(b.Enabled ? Describe(b) : "Off", 13, Theme.Regular, Theme.Secondary)),
                Switch(b.Enabled, on => Flip(n => n with { Enabled = on }), "Use bedtime")),
            Divider(),
            Row(T("Starts", 14, Theme.Medium), Stepper(Show(b.Window.Start), () => Save(n => n with { Window = n.Window with { Start = Step(n.Window.Start, -15) } }),
                () => Save(n => n with { Window = n.Window with { Start = Step(n.Window.Start, 15) } }), "start time")),
            Row(T("Ends", 14, Theme.Medium), Stepper(Show(b.Window.End), () => Save(n => n with { Window = n.Window with { End = Step(n.Window.End, -15) } }),
                () => Save(n => n with { Window = n.Window with { End = Step(n.Window.End, 15) } }), "end time")).With(r => r.Margin = new Thickness(0, 10, 0, 0)),
            Divider(),
            T("Days", 14, Theme.Medium),
            days)));

        right.Children.Add(Card(Row(
            Stack(T("Grayscale", 15, Theme.SemiBold), T("The whole screen shows in shades of gray.", 13, Theme.Regular, Theme.Secondary)),
            Switch(b.Grayscale, on => Flip(n => n with { Grayscale = on }), "Grayscale at bedtime"))));
        Body = new Columns(left, right) { Margin = new Thickness(0, 22, 0, 0) };
        page.Children.Add(Body);
        return page;
    }

    static IEnumerable<DayOfWeek> OrderedDays()
    {
        var first = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        for (int i = 0; i < 7; i++) yield return (DayOfWeek)(((int)first + i) % 7);
    }

    static string Describe(BedtimeSettings b) =>
        $"{b.Window.Days.Describe()}, {b.Window.Start.ToString("t", CultureInfo.CurrentCulture)} to {b.Window.End.ToString("t", CultureInfo.CurrentCulture)}";
}

// ---------------------------------------------------------------- focus mode

internal sealed class FocusPage(MainWindow main) : Page(main)
{
    public override string Name => "Focus mode";
    public override string Glyph => GlyphFocus;

    public override UIElement Build()
    {
        var f = Store.Focus();
        var now = DateTimeOffset.UtcNow;
        var page = Stack(Title("Focus mode"),
            Caption("Pick the apps that distract you. While Focus mode is on, they're paused, and you can take a short break whenever you need one."));

        string state = !f.On ? "Off"
            : f.BreakUntil is { } br && now < br ? $"On a break until {Store.ToLocal(br).ToString("t", CultureInfo.CurrentCulture)}"
            : "On. Your distracting apps are paused.";
        var actions = Stack(Orientation.Horizontal);
        if (!f.On) actions.Children.Add(Btn("Turn on now", () => { Store.SetFocus(true); Main.Refresh(Change.Body); }, Kind.Primary));
        else
        {
            actions.Children.Add(Btn("Turn off", () => { Store.SetFocus(false); Main.Refresh(Change.Body); }, Kind.Primary));
            foreach (var m in new[] { 5, 15, 30 })
                actions.Children.Add(Btn($"Break, {m} m", () => { Store.SetFocus(true, f.Until, DateTimeOffset.UtcNow.AddMinutes(m)); Main.Refresh(Change.Body); })
                    .With(b => b.Margin = new Thickness(8, 0, 0, 0)));
        }
        var left = Stack(SectionLabel("Now", 0));
        var right = Stack(SectionLabel("Distracting apps", 0));
        left.Children.Add(Card(Stack(
            T(state, 17, Theme.SemiBold),
            T(f.Apps.Count == 0 ? "No apps chosen yet." : $"{f.Apps.Count} distracting app{(f.Apps.Count == 1 ? "" : "s")}", 13, Theme.Regular, Theme.Secondary),
            actions.With(a => a.Margin = new Thickness(0, 14, 0, 0)))));

        var today = Store.Today();
        var used = Store.Week(today.AddDays(-6)).Apps.Select(a => a.App).ToList();
        foreach (var key in f.Apps)
            if (!used.Any(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase)) && Store.FindApp(key) is { } extra) used.Add(extra);
        var list = Stack();
        if (used.Count == 0) list.Children.Add(T("Apps you've used in the last week show up here.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10)));
        foreach (var app in used.Where(a => !Apps.AlwaysAllowed(a.Key)).Take(40))
        {
            bool on = f.Apps.Contains(app.Key);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Native.IconView(app.Key, app.Name, app.Category, 30));
            var name = Stack(T(app.Name, 14, Theme.SemiBold), T(Categories.Label(app.Category), 12, Theme.Regular, Theme.Secondary));
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var sw = Switch(on, v => { Store.SetFocusApp(app.Key, v); Main.RefreshSoon(); }, $"Pause {app.Name} in Focus mode");
            Grid.SetColumn(sw, 2);
            row.Children.Add(sw);
            list.Children.Add(row.With(r => r.Margin = new Thickness(10, 6, 10, 6)));
        }
        right.Children.Add(Card(list, 8));
        Body = new Columns(left, right) { Margin = new Thickness(0, 22, 0, 0) };
        page.Children.Add(Body);
        return page;
    }
}

// ---------------------------------------------------------------- settings

internal sealed class SettingsPage(MainWindow main) : Page(main)
{
    public override string Name => "Settings";
    public override string Glyph => GlyphSettings;

    bool _confirmDelete;
    string? _categoryFor;

    public override UIElement Build()
    {
        var page = Stack(Title("Settings"));
        bool startup = Store.Setting("startup") != "0";

        var left = Stack(SectionLabel("General", 0));
        var right = Stack(SectionLabel("App categories", 0));
        if (Native.IsPackaged)
            left.Children.Add(Card(Stack(
                T("Starts with Windows", 15, Theme.SemiBold),
                T("Windows starts the tracker when you sign in. You can turn it off in Windows Settings → Apps → Startup.", 13, Theme.Regular, Theme.Secondary, TextWrapping.Wrap))));
        else
            left.Children.Add(Card(Stack(
                Row(Stack(T("Start with Windows", 15, Theme.SemiBold), T("Counting only happens while the tracker is running, so leave this on.", 13, Theme.Regular, Theme.Secondary, TextWrapping.Wrap)),
                    Switch(startup, on => { Store.SetSetting("startup", on ? "1" : "0"); Native.SetStartWithWindows(on); Main.RefreshSoon(); }, "Start with Windows")))));

        left.Children.Add(SectionLabel("Websites"));
        left.Children.Add(Card(WebsitesCard()));

        var cats = Stack(Caption("Categories color the charts. Click an app to change its category.").With(c => c.Margin = new Thickness(10, 4, 10, 8)));
        var apps = Store.Week(Store.Today().AddDays(-6)).Apps.Select(a => a.App).ToList();
        if (apps.Count == 0) cats.Children.Add(T("Apps you use show up here.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10)));
        foreach (var app in apps.Take(40))
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Native.IconView(app.Key, app.Name, app.Category, 26));
            var n = T(app.Name, 14, Theme.Medium).With(t => t.VerticalAlignment = VerticalAlignment.Center);
            Grid.SetColumn(n, 1);
            row.Children.Add(n);
            var c = Stack(Orientation.Horizontal,
                new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Theme.CategoryBrush(app.Category), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) },
                T(Categories.Label(app.Category), 13, Theme.Regular, Theme.Secondary)).With(s => s.VerticalAlignment = VerticalAlignment.Center);
            Grid.SetColumn(c, 2);
            row.Children.Add(c);
            cats.Children.Add(RowButton(row, () => { _categoryFor = _categoryFor == app.Key ? null : app.Key; Main.Refresh(Change.Body); }, _categoryFor == app.Key));
            if (_categoryFor == app.Key)
            {
                var chips = new WrapPanel { Margin = new Thickness(50, 6, 10, 6) };
                foreach (var cat in Enum.GetValues<Category>())
                    chips.Children.Add(Chip(Categories.Label(cat), cat == app.Category, () => { Store.SetCategory(app.Key, cat); _categoryFor = null; Main.Refresh(Change.Body); }));
                chips.Children.Add(Chip("Default", false, () => { Store.SetCategory(app.Key, null); _categoryFor = null; Main.Refresh(Change.Body); }));
                cats.Children.Add(chips);
            }
        }
        right.Children.Add(Card(cats, 8));

        left.Children.Add(SectionLabel("Your data"));
        var folder = System.IO.Path.GetDirectoryName(Main.DbPath) ?? "";
        var data = Stack(
            T("Everything stays on this PC", 15, Theme.SemiBold),
            T($"Usage is saved in {Main.DbPath}. Nothing is sent anywhere.", 13, Theme.Regular, Theme.Secondary, TextWrapping.Wrap),
            Stack(Orientation.Horizontal,
                Btn("Open folder", () => { try { System.Diagnostics.Process.Start("explorer.exe", folder); } catch (Exception) { } }),
                _confirmDelete
                    ? Btn("Yes, delete all usage", () => { Store.DeleteAllData(); _confirmDelete = false; Main.Refresh(Change.Body); }, Kind.Danger).With(b => b.Margin = new Thickness(8, 0, 0, 0))
                    : Btn("Delete usage history", () => { _confirmDelete = true; Main.Refresh(Change.Body); }, Kind.Danger).With(b => b.Margin = new Thickness(8, 0, 0, 0))
            ).With(s => s.Margin = new Thickness(0, 14, 0, 0)));
        if (_confirmDelete) data.Children.Add(Caption("This deletes every day of screen time and unlocks. Timers and settings stay.").With(c => c.Margin = new Thickness(0, 8, 0, 0)));
        left.Children.Add(Card(data));

        var version = typeof(SettingsPage).Assembly.GetName().Version;
        Body = new Columns(left, right) { Margin = new Thickness(0, 14, 0, 0) };
        page.Children.Add(Body);
        page.Children.Add(Caption("Ctrl+1 to Ctrl+5 jump between pages. F11 covers the whole screen.").With(c => c.Margin = new Thickness(4, 18, 0, 0)));
        page.Children.Add(Caption($"Hearth {version?.ToString(3)}. Free and open source.").With(c => c.Margin = new Thickness(4, 6, 0, 0)));
        return page;
    }

    static bool InStores()
    {
        var ids = NativeHost.StoreIds.Load(System.IO.Path.Combine(AppContext.BaseDirectory, "extension", "store.json"));
        return ids.ChromeId is not null || ids.EdgeId is not null;
    }

    UIElement WebsitesCard()
    {
        var browsers = Store.BrowsersReporting(DateTimeOffset.UtcNow.AddMinutes(-2));
        string Pretty(string b) => b == "edge" ? "Edge" : "Chrome";
        var status = browsers.Count > 0
            ? $"Counting websites in {string.Join(" and ", browsers.Select(Pretty))}."
            : Store.LastBrowserReport() is { } last
                ? $"The extension last reported {Format.Duration((long)(DateTimeOffset.UtcNow - last).TotalSeconds)} ago. Open Chrome or Edge to count websites."
                : "Not set up yet. Until it is, time in Chrome and Edge counts as the browser.";
        // The tracker keeps a copy of the extension in the data folder, where Chrome can always open it.
        var folder = System.IO.Path.Combine(Store.DataFolder(), "extension");
        var steps = Stack(
            T("Websites in Chrome and Edge", 15, Theme.SemiBold),
            T(status, 13, Theme.Regular, browsers.Count > 0 ? Theme.Accent : Theme.Secondary, TextWrapping.Wrap),
            Caption(InStores()
                ? "Chrome and Edge should ask you once to turn on the Hearth extension. If you missed it, open chrome://extensions (or edge://extensions) and switch it on. Or add it by hand:"
                : "To count websites and give them timers, add the extension once:").With(c => c.Margin = new Thickness(0, 12, 0, 6)),
            Caption("1. In Chrome, go to chrome://extensions (in Edge, edge://extensions)."),
            Caption("2. Turn on Developer mode."),
            Caption("3. Click Load unpacked and choose the extension folder."),
            Btn("Open the extension folder", () => { try { System.Diagnostics.Process.Start("explorer.exe", folder); } catch (Exception) { } })
                .With(b => { b.Margin = new Thickness(0, 12, 0, 0); b.IsEnabled = System.IO.Directory.Exists(folder); }));
        return steps;
    }
}
