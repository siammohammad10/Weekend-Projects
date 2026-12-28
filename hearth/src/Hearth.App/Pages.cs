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

    // The window takes the body when it shows the page. Holding on to it here would keep the whole old page in memory.
    public FrameworkElement? TakeBody() { var b = Body; Body = null; return b; }

    // Turning a schedule on, its hours and its days: the same card for bedtime and downtime.
    // Changes are functions of what's saved, so two quick ones both count.
    protected Border ScheduleCard(string title, bool enabled, TimeWindow w, Action<bool> turn, Action<Func<TimeWindow, TimeWindow>> change)
    {
        string Show(TimeOnly t) => t.ToString("t", CultureInfo.CurrentCulture);
        void Save(Func<TimeWindow, TimeWindow> f) { change(f); Main.Refresh(Change.Body); }
        var days = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var d in OrderedDays())
            days.Children.Add(Chip(CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(d), w.Days.Has(d), () => Save(x => x with { Days = x.Days ^ DaysExt.Of(d) })));
        return Card(Stack(
            Row(Stack(T(title, 15, Theme.SemiBold), T(enabled ? $"{w.Days.Describe()}, {Show(w.Start)} to {Show(w.End)}" : "Off", 13, Theme.Regular, Theme.Secondary)),
                Switch(enabled, on => { turn(on); Main.RefreshSoon(); }, title)),
            Divider(),
            Row(T("Starts", 14, Theme.Medium), Stepper(Show(w.Start), () => Save(x => x with { Start = x.Start.AddMinutes(-15) }), () => Save(x => x with { Start = x.Start.AddMinutes(15) }), "start time")),
            Row(T("Ends", 14, Theme.Medium), Stepper(Show(w.End), () => Save(x => x with { End = x.End.AddMinutes(-15) }), () => Save(x => x with { End = x.End.AddMinutes(15) }), "end time")).With(r => r.Margin = new Thickness(0, 10, 0, 0)),
            Divider(),
            T("Days", 14, Theme.Medium),
            days));
    }

    protected static IEnumerable<DayOfWeek> OrderedDays()
    {
        var first = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        for (int i = 0; i < 7; i++) yield return (DayOfWeek)(((int)first + i) % 7);
    }

    // Open while you're choosing an app that isn't in a list yet.
    protected AppPicker? Adding { get; private set; }

    protected void StartAdding(Action<string> picked)
    {
        void Close() { Adding = null; Main.Refresh(Change.Body); }
        Adding = new AppPicker(Main, key => { picked(key); Close(); }, Close);
    }

    protected UIElement AddAppRow(Action<string> picked)
    {
        var row = Stack(Orientation.Horizontal,
            new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Background = Theme.Fill, Margin = new Thickness(0, 0, 14, 0),
                Child = Glyph(GlyphPlus, Theme.Accent, 13),
            },
            T("Add another app or game", 14, Theme.SemiBold, Theme.Accent).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        return RowButton(row, () => { StartAdding(picked); Main.Refresh(Change.Body); })
            .With(b => System.Windows.Automation.AutomationProperties.SetName(b, "Add another app or game"));
    }

    // Apps used in the last week, plus any already chosen, each with a switch.
    protected UIElement AppSwitches(IEnumerable<string> chosen, bool sites, Action<string, bool> set, Func<string, string> what)
    {
        if (Adding is { } adding) return adding.View();
        var on = new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase);
        var apps = Store.Week(Store.Today().AddDays(-6)).Apps.Select(a => a.App).ToList();
        foreach (var key in on)
            if (!apps.Any(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase)) && Store.FindApp(key) is { } extra) apps.Insert(0, extra);
        var list = Stack(AddAppRow(key => set(key, true)));
        foreach (var app in apps.Where(a => !Apps.AlwaysAllowed(a.Key) && (sites || !Sites.IsSite(a.Key))).Take(40))
        {
            var row = new Grid { Margin = new Thickness(10, 6, 10, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Native.IconView(app.Key, app.Name, app.Category, 30));
            var name = Stack(T(app.Name, 14, Theme.SemiBold), T(Categories.Label(app.Category), 12, Theme.Regular, Theme.Secondary));
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var sw = Switch(on.Contains(app.Key), v => { set(app.Key, v); Main.RefreshSoon(); }, what(app.Name));
            Grid.SetColumn(sw, 2);
            row.Children.Add(sw);
            list.Children.Add(row);
        }
        if (list.Children.Count == 1) list.Children.Add(T("Apps you've used in the last week show up here.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10)));
        return list;
    }
}

// ---------------------------------------------------------------- activity

internal sealed class ActivityPage(MainWindow main) : Page(main)
{
    public override string Name => "Activity";
    public override string Glyph => GlyphActivity;

    enum View { Day, Week, Report }
    View _view;
    DateOnly _day = main.Store.Today();
    DateOnly _today = main.Store.Today();
    bool _showAllApps;

    public void ShowDay(DateOnly d) { _view = View.Day; _day = d; }
    public void ShowWeek() { _view = View.Week; }
    public void ShowReport() { _view = View.Report; _day = Store.Today().AddDays(-7); }

    // Weeks start on the user's first day of the week.
    static DateOnly WeekStart(DateOnly d) => WeekReport.WeekStart(d, CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek);

    public override UIElement Build()
    {
        var today = Store.Today();
        // Left open past midnight, "Today" moves on to the new day.
        if (_day == _today) _day = today;
        _today = today;
        var page = Stack();

        // Header: title, Day | Week | Report, and arrows to move through days or weeks.
        bool weekly = _view != View.Day;
        // A report needs a finished week.
        var last = _view == View.Report ? WeekStart(today).AddDays(-1) : today;
        _day = Min(_day, last);
        var nav = Stack(Orientation.Horizontal,
            Btn("‹", () => { _day = _day.AddDays(weekly ? -7 : -1); Main.Refresh(Change.Body, enter: true, -1); }, Kind.Plain, 22).With(b => System.Windows.Automation.AutomationProperties.SetName(b, weekly ? "Previous week" : "Previous day")),
            T(DateLabel(today), 15, Theme.SemiBold).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.MinWidth = 150; t.TextAlignment = TextAlignment.Center; }),
            Btn("›", () => { _day = Min(_day.AddDays(weekly ? 7 : 1), last); Main.Refresh(Change.Body, enter: true, 1); }, Kind.Plain, 22).With(b =>
            {
                b.IsEnabled = weekly ? WeekStart(_day) < WeekStart(last) : _day < today;
                System.Windows.Automation.AutomationProperties.SetName(b, weekly ? "Next week" : "Next day");
            }));
        page.Children.Add(Row(Title("Activity"), Segmented(["Day", "Week", "Report"], (int)_view, i =>
        {
            int from = (int)_view;
            _view = (View)i;
            Main.Refresh(Change.Body, enter: true, i > from ? 1 : -1);
        })));
        page.Children.Add(nav.With(n => n.Margin = new Thickness(-8, 4, 0, 16)));

        // Chart and unlocks on the left, the apps on the right.
        var left = Stack(SectionLabel(_view == View.Day ? "Screen time" : "Daily average", 0));
        var right = Stack(SectionLabel("Most used", 0));
        if (_view == View.Day) BuildDay(left, right, today);
        else if (_view == View.Week) BuildWeek(left, right, today);
        else BuildReport(left, right);
        Body = new Columns(left, right) { LeftShare = 0.56 };
        page.Children.Add(Body);
        return page;
    }

    // Last week next to the week before.
    void BuildReport(StackPanel left, StackPanel right)
    {
        var r = WeekReport.Make(Store, WeekStart(_day));
        if (r.Total == 0)
        {
            left.Children.Add(Card(T("Nothing was counted that week. Your first report comes after your first full week.", 14, Theme.Regular, Theme.Secondary, TextWrapping.Wrap)));
            right.Children.Add(Card(AppList([]), 8));
            return;
        }

        var card = Stack(T(Format.Duration(r.Average), 40, Theme.Bold).With(t => t.Margin = new Thickness(0, -4, 0, 0)));
        card.Children.Add(T(r.Change switch
        {
            null => "No earlier week to compare with yet",
            { } c when Math.Abs(c) < 0.01 => "About the same as the week before",
            { } c => $"{(c > 0 ? "↑" : "↓")} {Math.Abs(c).ToString("P0", CultureInfo.CurrentCulture)} {(c > 0 ? "more" : "less")} than the week before",
        }, 13, Theme.Medium, Theme.Secondary));
        long max = Math.Max(r.Average, r.PreviousAverage ?? 0);
        card.Children.Add(CompareBar(DateLabel(Store.Today()), r.Average, max, Theme.Accent).With(b => b.Margin = new Thickness(0, 20, 0, 0)));
        if (r.PreviousAverage is { } before) card.Children.Add(CompareBar("Week before", before, max, Theme.CategoryBrush(Category.Other)).With(b => b.Margin = new Thickness(0, 14, 0, 0)));
        left.Children.Add(Card(card));

        left.Children.Add(SectionLabel("The week"));
        UIElement Fact(string name, string value) => Row(T(name, 14, Theme.Medium), T(value, 14, Theme.Medium, Theme.Secondary));
        var facts = Stack(Fact("Total", Format.Duration(r.Total)));
        void Add(string name, string value) { facts.Children.Add(Divider()); facts.Children.Add(Fact(name, value)); }
        if (r.BusiestDay is { } busiest) Add("Longest day", $"{busiest.ToString("dddd", CultureInfo.CurrentCulture)}, {Format.Duration(r.BusiestSeconds)}");
        if (r.TopCategory is { } top) Add("Top category", $"{Categories.Label(top)}, {Format.Duration(r.TopCategorySeconds)}");
        Add("Unlocks", $"About {r.UnlocksPerDay} a day");
        left.Children.Add(Card(facts));

        right.Children.Clear();
        right.Children.Add(SectionLabel("Most used, average a day", 0));
        right.Children.Add(Card(ChangeRows(r.Apps.Take(5), a => Format.Duration(a.Seconds)), 8));
        if (r.Changes.Count > 0)
        {
            right.Children.Add(SectionLabel("Changed the most"));
            right.Children.Add(Card(ChangeRows(r.Changes.Take(5), a => $"{(a.Change > 0 ? "↑" : "↓")} {Format.Duration(Math.Abs(a.Change))} a day"), 8));
        }
    }

    static StackPanel CompareBar(string name, long seconds, long max, Brush color)
    {
        var bar = new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = color, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        Motion.Grow(bar, upwards: false);
        var host = new Grid { Children = { bar } };
        host.SizeChanged += (_, e) => bar.Width = Math.Max(10, e.NewSize.Width * seconds / Math.Max(1, max));
        return Stack(Row(T(name, 14, Theme.Medium), T(Format.Duration(seconds), 14, Theme.Medium, Theme.Secondary)), host);
    }

    UIElement ChangeRows(IEnumerable<AppChange> apps, Func<AppChange, string> value)
    {
        var list = Stack();
        foreach (var a in apps)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Native.IconView(a.App.Key, a.App.Name, a.App.Category, 30));
            var info = Row(Stack(T(a.App.Name, 14, Theme.SemiBold), T(Categories.Label(a.App.Category), 12, Theme.Regular, Theme.Secondary)), T(value(a), 14, Theme.Medium, Theme.Secondary));
            Grid.SetColumn(info, 1);
            row.Children.Add(info);
            list.Children.Add(RowButton(row, () => Main.ShowTimers(a.App.Key)).With(b => b.ToolTip = $"Set a timer for {a.App.Name}"));
        }
        return list;
    }

    static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    string DateLabel(DateOnly today)
    {
        if (_view != View.Day)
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
            Caption("Turning the PC on, unlocking it, waking it up, or the screen turning back on each count once.").With(c => c.Margin = new Thickness(0, 10, 0, 0)))));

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

    string? _editing;          // the app or category being given a timer
    bool _categories;          // which list to pick from

    public void Edit(string key) => _editing = key;
    public void Add() => StartAdding(Edit);

    static readonly int[] Presets = [15, 30, 45, 60, 90, 120, 180];

    public override UIElement Build()
    {
        var page = Stack(Title("App timers"),
            Caption(Edition.IsStore
                ? "Give an app or a whole category a daily limit. When the time is up, it's paused until midnight."
                : "Give an app, a website or a whole category a daily limit. When the time is up, it's paused until midnight. Websites need the browser extension (see Settings)."));
        var today = Store.Today();
        var now = DateTimeOffset.UtcNow;
        var timers = Store.Timers();

        // Your timers on the left; on the right, the one being changed or what you can add one for.
        var left = Stack(SectionLabel("Timers", 0));
        var right = _editing is { } key
            ? Stack(SectionLabel("Timer", 0), Card(Editor(key, timers.FirstOrDefault(t => string.Equals(t.AppKey, key, StringComparison.OrdinalIgnoreCase)))))
            : Stack(SectionLabel("Add a timer", 0), Card(Adding is { } adding ? adding.View() : Picker(timers), 8));

        var list = Stack();
        if (timers.Count == 0) list.Children.Add(T("No timers yet.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10, 8, 10, 8)));
        // Categories first, then apps, each by name.
        foreach (var t in timers.OrderBy(t => !Categories.IsKey(t.AppKey)).ThenBy(t => Store.LimitName(t.AppKey), StringComparer.CurrentCultureIgnoreCase))
        {
            long remaining = t.MinutesPerDay * 60L - Store.UsedSeconds(t.AppKey, today);
            bool ignored = t.IsIgnored(now), paused = t.IsLimited && remaining <= 0 && !ignored;
            var status = !t.IsLimited ? "No limit today"
                : remaining > 0 ? $"{Format.Duration(remaining)} left today"
                : !ignored ? "Paused for today"
                : t.IgnoreUntil >= Store.StartOf(today.AddDays(1)) ? "Ignored for today"
                : $"Ignored until {Store.ToLocal(t.IgnoreUntil!.Value).ToString("t", CultureInfo.CurrentCulture)}";
            list.Children.Add(RowButton(LimitRow(t.AppKey, t.Describe(), status, paused), () => { _editing = t.AppKey; Main.Refresh(Change.Body); },
                string.Equals(_editing, t.AppKey, StringComparison.OrdinalIgnoreCase)));
        }
        left.Children.Add(Card(list, 8));
        Body = new Columns(left, right) { RightFirst = _editing is not null, Margin = new Thickness(0, 22, 0, 0) };
        page.Children.Add(Body);
        return page;
    }

    Grid LimitRow(string key, string line, string? right, bool warn = false)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (Categories.FromKey(key) is { } category)
            row.Children.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Background = Theme.CategoryBrush(category),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Child = Glyph(GlyphCategory, Brushes.White, 14),
            });
        else row.Children.Add(Native.IconView(key, Store.LimitName(key), Store.CategoryOf(key), 30));
        var info = Stack(T(Store.LimitName(key), 14, Theme.SemiBold), T(line, 12, Theme.Regular, Theme.Secondary));
        Grid.SetColumn(info, 1);
        row.Children.Add(info);
        if (right is not null)
        {
            var r = T(right, 13, Theme.Medium, warn ? Theme.Danger : Theme.Secondary).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(12, 0, 0, 0); });
            Grid.SetColumn(r, 2);
            row.Children.Add(r);
        }
        return row;
    }

    UIElement Picker(List<AppTimer> timers)
    {
        var week = Store.Week(Store.Today().AddDays(-6));
        var have = new HashSet<string>(timers.Select(t => t.AppKey), StringComparer.OrdinalIgnoreCase);
        var list = Stack(Segmented([Edition.IsStore ? "Apps" : "Apps and websites", "Categories"], _categories ? 1 : 0, i => { _categories = i == 1; Main.Refresh(Change.Body); })
            .With(s => { s.Margin = new Thickness(8, 6, 8, 8); s.HorizontalAlignment = HorizontalAlignment.Left; }));
        void Add(string key, long seconds) => list.Children.Add(RowButton(LimitRow(key, seconds == 0 ? "Not used in the last week" : $"{Format.Duration(seconds / 7)} a day on average", null),
            () => { _editing = key; Main.Refresh(Change.Body); }));

        if (_categories)
        {
            var used = Enum.GetValues<Category>().Select(c => (Key: Categories.Key(c),
                Seconds: week.Apps.Where(a => a.App.Category == c && !Apps.AlwaysAllowed(a.App.Key)).Sum(a => a.Seconds)));
            foreach (var (key, seconds) in used.Where(c => !have.Contains(c.Key)).OrderByDescending(c => c.Seconds)) Add(key, seconds);
            list.Children.Add(Caption("A category's limit covers everything in it together. You can move an app to another category in Settings.").With(c => c.Margin = new Thickness(10, 8, 10, 8)));
            return list;
        }
        list.Children.Add(AddAppRow(key => _editing = key));
        var apps = week.Apps.Where(a => !have.Contains(a.App.Key) && !Apps.AlwaysAllowed(a.App.Key)).ToList();
        if (apps.Count == 0) list.Children.Add(T("Apps you've used in the last week show up here.", 14, Theme.Regular, Theme.Secondary).With(t => t.Margin = new Thickness(10)));
        foreach (var a in apps.Take(30)) Add(a.App.Key, a.Seconds);
        return list;
    }

    int _draftMinutes;
    int[]? _draftDays;
    string? _draftFor;

    // Small steps for short limits, quarter hours for long ones.
    static int Less(int m) => m <= 5 ? Math.Max(1, m - 1) : m <= 60 ? m - 5 : m >= AppTimer.NoLimit ? 23 * 60 : m - 15;
    static int More(int m, int max) => Math.Min(max, m < 5 ? m + 1 : m < 60 ? m + 5 : m >= 23 * 60 ? AppTimer.NoLimit : m + 15);

    void Done() { _editing = null; _draftFor = null; Main.Refresh(Change.Body); }

    UIElement Editor(string key, AppTimer? existing)
    {
        if (Apps.AlwaysAllowed(key))
            return Stack(
                LimitRow(key, $"Used {Format.Duration(Store.UsedSeconds(key, Store.Today()))} today", null),
                Caption("This one is never paused, so that you can always get around Windows and change your timers.").With(c => c.Margin = new Thickness(0, 14, 0, 14)),
                Btn("OK", Done));
        if (_draftFor != key)
        {
            _draftFor = key;
            _draftDays = existing?.ByDay?.ToArray();
            _draftMinutes = existing is null || existing.ByDay is not null ? 60 : existing.MinutesPerDay;
        }
        void Set(Action change) { change(); Main.Refresh(Change.Body); }

        var limit = Stack(Segmented(["Every day", "By day"], _draftDays is null ? 0 : 1, i => Set(() =>
                _draftDays = i == 1 ? Enumerable.Repeat(_draftMinutes, 7).ToArray() : null)).With(s => { s.HorizontalAlignment = HorizontalAlignment.Left; s.Margin = new Thickness(0, 16, 0, 14); }));
        if (_draftDays is { } days)
        {
            foreach (var d in OrderedDays())
            {
                int i = (int)d;
                var name = CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(d);
                limit.Children.Add(Row(T(name, 14, Theme.Medium), Stepper(AppTimer.Show(days[i]), () => Set(() => days[i] = Less(days[i])), () => Set(() => days[i] = More(days[i], AppTimer.NoLimit)),
                    $"time on {name}", "Less", "More")).With(r => r.Margin = new Thickness(0, 0, 0, 8)));
            }
        }
        else
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            foreach (var m in Presets) chips.Children.Add(Chip(Format.Minutes(m), _draftMinutes == m, () => Set(() => _draftMinutes = m)));
            limit.Children.Add(chips);
            limit.Children.Add(Row(T("Daily limit", 14, Theme.Medium), Stepper(Format.Minutes(_draftMinutes),
                () => Set(() => _draftMinutes = Less(_draftMinutes)), () => Set(() => _draftMinutes = More(_draftMinutes, 23 * 60)), "time", "Less", "More")));
        }

        var buttons = Stack(Orientation.Horizontal,
            Btn(existing is null ? "Add timer" : "Save", () => { Store.SetTimer(key, _draftDays?[1] ?? _draftMinutes, _draftDays); Done(); }, Kind.Primary),
            Btn("Cancel", Done).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
        if (existing is not null)
            buttons.Children.Add(Btn("Delete timer", () => { Store.SetTimer(key, null); Done(); }, Kind.Danger).With(b => b.Margin = new Thickness(8, 0, 0, 0)));
        return Stack(
            LimitRow(key, $"Used {Format.Duration(Store.UsedSeconds(key, Store.Today()))} today", null),
            limit,
            buttons.With(b => b.Margin = new Thickness(0, 18, 0, 0)));
    }
}

// ---------------------------------------------------------------- downtime

internal sealed class DowntimePage(MainWindow main) : Page(main)
{
    public override string Name => "Downtime";
    public override string Glyph => GlyphClock;

    public override UIElement Build()
    {
        var d = Store.Downtime();
        var page = Stack(Title("Downtime"),
            Caption("Time away from the screen. During downtime, only the apps you allow here work, and everything else is paused. You get a notification 5 minutes before it starts."));
        var left = Stack(SectionLabel("Schedule", 0), ScheduleCard("Use downtime", d.Enabled, d.Window,
            on => Store.SetDowntime(on, Store.Downtime().Window),
            change => { var saved = Store.Downtime(); Store.SetDowntime(saved.Enabled, change(saved.Window)); }));
        if (d.IsActive(Store.Now()))
            left.Children.Add(Caption($"Downtime is on now, until {d.Window.End.ToString("t", CultureInfo.CurrentCulture)}.").With(c => c.Margin = new Thickness(4, 12, 0, 0)));
        var right = Stack(SectionLabel("Always allowed", 0),
            Card(AppSwitches(d.Allowed, sites: false, Store.SetDowntimeApp, name => $"Allow {name} during downtime"), 8),
            Caption("Windows itself, File Explorer and Hearth always work." + (Edition.IsStore ? "" : " Allowing Chrome or Edge allows the websites in it too.")).With(c => c.Margin = new Thickness(4, 12, 0, 0)));
        Body = new Columns(left, right) { Margin = new Thickness(0, 22, 0, 0) };
        page.Children.Add(Body);
        return page;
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

        void Update(Func<BedtimeSettings, BedtimeSettings> change) => Store.SetBedtime(change(Store.Bedtime()));
        var left = Stack(SectionLabel("Schedule", 0), ScheduleCard("Use bedtime", b.Enabled, b.Window,
            on => Update(n => n with { Enabled = on }), change => Update(n => n with { Window = change(n.Window) })));
        var right = Stack(SectionLabel("At bedtime", 0));
        right.Children.Add(Card(Row(
            Stack(T("Grayscale", 15, Theme.SemiBold), T("The whole screen shows in shades of gray.", 13, Theme.Regular, Theme.Secondary)),
            Switch(b.Grayscale, on => { Update(n => n with { Grayscale = on }); Main.RefreshSoon(); }, "Grayscale at bedtime"))));
        Body = new Columns(left, right) { Margin = new Thickness(0, 22, 0, 0) };
        page.Children.Add(Body);
        return page;
    }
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

        right.Children.Add(Card(AppSwitches(f.Apps, sites: true, Store.SetFocusApp, name => $"Pause {name} in Focus mode"), 8));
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

        left.Children.Add(Card(Row(Stack(T("Weekly report", 15, Theme.SemiBold), T("A notification at the start of each week with how the last one went.", 13, Theme.Regular, Theme.Secondary, TextWrapping.Wrap)),
            Switch(Store.Setting("report.on") != "0", on => { Store.SetSetting("report.on", on ? "1" : "0"); Main.RefreshSoon(); }, "Weekly report"))).With(c => c.Margin = new Thickness(0, 12, 0, 0)));

        if (!Edition.IsStore)
        {
            left.Children.Add(SectionLabel("Websites"));
            left.Children.Add(Card(WebsitesCard()));
        }

        var cats = Stack(Caption("Categories color the charts and can share a time limit. Click an app to change its category.").With(c => c.Margin = new Thickness(10, 4, 10, 8)));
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
        page.Children.Add(Caption("Ctrl+1 to Ctrl+6 jump between pages. F11 covers the whole screen.").With(c => c.Margin = new Thickness(4, 18, 0, 0)));
        page.Children.Add(Caption($"Hearth {version?.ToString(3)}. Free and open source.").With(c => c.Margin = new Thickness(4, 6, 0, 0)));
        return page;
    }

    static bool InStores()
    {
        var ids = NativeHost.StoreIds.Load(System.IO.Path.Combine(Native.ProgramFolder, "extension", "store.json"));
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
