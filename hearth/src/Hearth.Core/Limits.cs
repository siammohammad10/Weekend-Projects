namespace Hearth.Core;

[Flags]
public enum Days
{
    None = 0,
    Sunday = 1, Monday = 2, Tuesday = 4, Wednesday = 8, Thursday = 16, Friday = 32, Saturday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekend = Saturday | Sunday,
    Every = Weekdays | Weekend,
}

public static class DaysExt
{
    public static Days Of(DayOfWeek d) => (Days)(1 << (int)d);
    public static bool Has(this Days days, DayOfWeek d) => (days & Of(d)) != 0;

    public static string Describe(this Days d) => d switch
    {
        Days.Every => "Every day",
        Days.Weekdays => "Weekdays",
        Days.Weekend => "Weekends",
        Days.None => "Never",
        _ => string.Join(", ", Enum.GetValues<DayOfWeek>().Where(x => d.Has(x)).Select(x => x.ToString()[..3])),
    };
}

// A daily time window such as 22:30 to 07:00. "Days" are the days the window starts on,
// so a Friday-night bedtime runs into Saturday morning.
public sealed record TimeWindow(TimeOnly Start, TimeOnly End, Days Days)
{
    public bool IsActive(DateTime local)
    {
        var t = TimeOnly.FromDateTime(local);
        if (Start == End) return false;
        if (Start < End) return Days.Has(local.DayOfWeek) && t >= Start && t < End;
        // Overnight: either the evening part (started today) or the morning part (started yesterday).
        if (t >= Start) return Days.Has(local.DayOfWeek);
        if (t < End) return Days.Has(local.AddDays(-1).DayOfWeek);
        return false;
    }
}

// "Ignore limit" on the paused screen sets IgnoreUntil: a minute, 15 minutes, or until midnight.
public sealed record AppTimer(string AppKey, int MinutesPerDay, DateTimeOffset? IgnoreUntil = null)
{
    public bool IsIgnored(DateTimeOffset now) => IgnoreUntil is { } until && now < until;
}

public sealed record BedtimeSettings(bool Enabled, TimeWindow Window, bool Grayscale)
{
    public static readonly BedtimeSettings Default =
        new(false, new TimeWindow(new TimeOnly(23, 0), new TimeOnly(7, 0), Days.Every), true);

    public bool IsActive(DateTime local) => Enabled && Window.IsActive(local);
}

// Focus mode is on until it's turned off (or until a set time), and can be paused for a short break.
public sealed record FocusSettings(bool On, DateTimeOffset? Until, DateTimeOffset? BreakUntil, IReadOnlySet<string> Apps)
{
    public static readonly FocusSettings Default = new(false, null, null, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    public bool IsActive(DateTimeOffset now) =>
        On && (Until is null || now < Until) && !(BreakUntil is { } b && now < b);
}

public enum PauseReason { None, Timer, Focus }

public static class Pausing
{
    public static PauseReason Check(string? appKey, long usedTodaySeconds, AppTimer? timer, FocusSettings focus, DateTimeOffset now)
    {
        if (appKey is null || Apps.AlwaysAllowed(appKey)) return PauseReason.None;
        if (focus.IsActive(now) && focus.Apps.Contains(appKey)) return PauseReason.Focus;
        if (timer is { MinutesPerDay: > 0 } && usedTodaySeconds >= timer.MinutesPerDay * 60L && !timer.IsIgnored(now)) return PauseReason.Timer;
        return PauseReason.None;
    }

    // How long until the timer pauses the app, if it stays in use.
    public static double SecondsLeft(long usedTodaySeconds, AppTimer timer, DateTimeOffset now)
    {
        double limit = Math.Max(0, timer.MinutesPerDay * 60L - usedTodaySeconds);
        return timer.IsIgnored(now) ? Math.Max(limit, (timer.IgnoreUntil!.Value - now).TotalSeconds) : limit;
    }

    // Like Digital Wellbeing, a timer that has run out stays paused until midnight.
    public static DateTime NextMidnight(DateTime local) => local.Date.AddDays(1);
}

public static class Format
{
    // 4 h 12 m, 35 m, 40 s
    public static string Duration(long seconds)
    {
        if (seconds < 60) return seconds <= 0 ? "0 m" : $"{seconds} s";
        long m = seconds / 60, h = m / 60;
        m %= 60;
        if (h == 0) return $"{m} m";
        return m == 0 ? $"{h} h" : $"{h} h {m} m";
    }

    public static string Minutes(int minutes) => Duration(minutes * 60L);
}
