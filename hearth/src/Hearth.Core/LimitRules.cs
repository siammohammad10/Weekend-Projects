namespace Hearth.Core;

// Downtime: during these hours only the apps you allow work. IgnoredUntil holds the apps you let through for a while.
public sealed record DowntimeSettings(bool Enabled, TimeWindow Window, IReadOnlySet<string> Allowed, IReadOnlyDictionary<string, DateTimeOffset> IgnoredUntil)
{
    public static readonly DowntimeSettings Default = new(false, new TimeWindow(new TimeOnly(22, 0), new TimeOnly(7, 0), Days.Every),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase), new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase));

    public bool IsActive(DateTime local) => Enabled && Window.IsActive(local);

    public bool Pauses(string appKey, DateTimeOffset now, DateTime local) =>
        IsActive(local) && !Allowed.Contains(appKey) && !(IgnoredUntil.TryGetValue(appKey, out var until) && now < until);
}

// Why something is paused, and which limit did it: the app's own key, or its category's.
public readonly record struct Verdict(PauseReason Reason, string LimitKey = "", int Minutes = 0);

// Every rule that can pause an app or a website, in one place. The tracker, the cover and the browser host all ask here.
public sealed record LimitRules(IReadOnlyDictionary<string, AppTimer> Timers, FocusSettings Focus, DowntimeSettings Downtime)
{
    // The limits that apply to an app: its own, and its category's.
    public IEnumerable<AppTimer> LimitsFor(string key, Category category)
    {
        if (Timers.TryGetValue(key, out var own) && own.IsLimited) yield return own;
        if (Timers.TryGetValue(Categories.Key(category), out var shared) && shared.IsLimited) yield return shared;
    }

    // `used` gives the seconds used today for an app's or a category's key.
    public Verdict Check(string? key, Category category, Func<string, long> used, DateTimeOffset now, DateTime local)
    {
        if (key is null || Apps.AlwaysAllowed(key)) return default;
        if (Focus.IsActive(now) && Focus.Apps.Contains(key)) return new(PauseReason.Focus);
        // Websites follow their browser: if the browser is allowed, so are they.
        if (!Sites.IsSite(key) && Downtime.Pauses(key, now, local)) return new(PauseReason.Downtime);
        foreach (var t in LimitsFor(key, category))
            if (!t.IsIgnored(now) && used(t.AppKey) >= t.MinutesPerDay * 60L)
                return new(Categories.IsKey(t.AppKey) ? PauseReason.Category : PauseReason.Timer, t.AppKey, t.MinutesPerDay);
        return default;
    }

    // The limit that will pause the app first if it stays in use, and how long that takes.
    public (AppTimer Limit, double Seconds)? Next(string key, Category category, Func<string, long> used, DateTimeOffset now)
    {
        if (Apps.AlwaysAllowed(key)) return null;
        (AppTimer, double)? next = null;
        foreach (var t in LimitsFor(key, category))
        {
            double left = Pausing.SecondsLeft(used(t.AppKey), t, now);
            if (next is null || left < next.Value.Item2) next = (t, left);
        }
        return next;
    }
}
