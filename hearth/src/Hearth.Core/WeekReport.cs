namespace Hearth.Core;

public sealed record AppChange(AppRow App, long Seconds, long Change);

// A finished week next to the one before it. Averages only count days with any use, so a trip away doesn't look like a win.
public sealed record WeekReport(DateOnly Start, long Total, int Days, long Average, long? PreviousAverage,
    DateOnly? BusiestDay, long BusiestSeconds, Category? TopCategory, long TopCategorySeconds, int UnlocksPerDay,
    List<AppChange> Apps, List<AppChange> Changes)
{
    // -0.08 for 8% less than the week before; null when there's nothing to compare with.
    public double? Change => PreviousAverage is > 0 and var p ? (Average - p) / (double)p : null;

    public static DateOnly WeekStart(DateOnly day, DayOfWeek first) => day.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7));

    public static WeekReport Make(Store store, DateOnly start)
    {
        var week = store.Week(start);
        var before = store.Week(start.AddDays(-7));
        int days = week.DayTotals.Count(s => s > 0), daysBefore = before.DayTotals.Count(s => s > 0);
        int busiest = Array.IndexOf(week.DayTotals, week.DayTotals.Max());
        var top = week.ByCategory.OrderByDescending(kv => kv.Value).Select(kv => ((Category?)kv.Key, kv.Value)).FirstOrDefault();

        // Changes are in seconds a day, so weeks with a different number of days still compare fairly.
        var was = before.Apps.ToDictionary(a => a.App.Id, a => a.Seconds / Math.Max(1, daysBefore));
        var now = week.Apps.ToDictionary(a => a.App.Id, a => a.Seconds / Math.Max(1, days));
        var all = week.Apps.Concat(before.Apps.Where(a => !now.ContainsKey(a.App.Id)))
            .Select(a => new AppChange(a.App, now.GetValueOrDefault(a.App.Id), now.GetValueOrDefault(a.App.Id) - was.GetValueOrDefault(a.App.Id))).ToList();
        return new WeekReport(start, week.TotalSeconds, days, days == 0 ? 0 : week.TotalSeconds / days,
            daysBefore == 0 ? null : before.TotalSeconds / daysBefore,
            week.TotalSeconds == 0 ? null : start.AddDays(busiest), week.DayTotals.Max(), top.Item1, top.Item2,
            days == 0 ? 0 : (int)Math.Round(week.Unlocks / (double)days),
            all.Where(a => a.Seconds > 0).OrderByDescending(a => a.Seconds).ToList(),
            daysBefore == 0 ? [] : all.Where(a => Math.Abs(a.Change) >= 60).OrderByDescending(a => Math.Abs(a.Change)).ToList());
    }

    // The week to tell someone about now, or null if it was already shown or it's too early in the day.
    public static DateOnly? Due(DateTime local, DayOfWeek first, string? lastShown)
    {
        if (local.Hour < 8) return null;
        var start = WeekStart(DateOnly.FromDateTime(local), first).AddDays(-7);
        return lastShown == start.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ? null : start;
    }

    public string Sentence()
    {
        var text = $"You averaged {Format.Duration(Average)} a day last week";
        return Change switch
        {
            null => text + ".",
            { } c when Math.Abs(c) < 0.01 => text + ", about the same as the week before.",
            { } c => $"{text}, {Math.Round(Math.Abs(c) * 100)}% {(c > 0 ? "more" : "less")} than the week before.",
        };
    }
}
