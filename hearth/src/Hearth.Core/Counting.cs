namespace Hearth.Core;

// One look at the PC, taken about once a second by the tracker.
public sealed record Sample(
    DateTimeOffset At,
    string? AppKey,          // full path of the program in front, or a packaged app's ID; null for the desktop or nothing
    string? AppName,
    bool Locked,
    bool DisplayOn,
    TimeSpan SinceInput,     // how long since the last key press or mouse move
    bool Fullscreen,         // the window in front covers its whole monitor
    bool DisplayRequired);   // some program asked Windows to keep the screen on, as video players do

// The rules for what counts as screen time.
public static class Rules
{
    // With no key press or mouse move for this long, you've probably walked away.
    public static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(5);
    // Even a video or a full-screen window stops counting after this long with no input.
    public static readonly TimeSpan WatchingLimit = TimeSpan.FromHours(3);
    // A gap between samples longer than this means the PC was asleep or the tracker was stopped,
    // so the gap isn't counted.
    public static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(5);

    public static bool ScreenAvailable(Sample s) => !s.Locked && s.DisplayOn;

    public static bool Counts(Sample s)
    {
        if (!ScreenAvailable(s)) return false;
        if (s.SinceInput < IdleLimit) return true;
        return (s.Fullscreen || s.DisplayRequired) && s.SinceInput < WatchingLimit;
    }
}

public readonly record struct MinuteUsage(long MinuteUtc, string AppKey, string AppName, int Seconds);

// Turns samples into seconds per app per minute, and counts unlocks.
// Each stretch between two samples is credited to the app that was in front at the start of it.
public sealed class UsageCounter
{
    Sample? _last;
    bool _wasAvailable;
    readonly Dictionary<(long, string), (string Name, double Seconds)> _pending = [];
    readonly List<DateTimeOffset> _unlocks = [];

    public void Add(Sample s)
    {
        bool available = Rules.ScreenAvailable(s);
        if (_last is { } prev)
        {
            var gap = s.At - prev.At;
            bool slept = gap > Rules.MaxGap;
            if (!slept && gap > TimeSpan.Zero && Rules.Counts(prev) && prev.AppKey is { } key)
                Credit(prev.At, s.At, key, prev.AppName ?? key);
            // Coming back to the screen after it was locked, off, or the PC asleep counts as an unlock.
            if (available && (!_wasAvailable || slept)) _unlocks.Add(s.At);
        }
        // The very first sample isn't an unlock: the tracker may have started mid-session.
        _last = s;
        _wasAvailable = available;
    }

    void Credit(DateTimeOffset from, DateTimeOffset to, string key, string name)
    {
        // Split at minute boundaries so each minute gets its own share.
        var t = from;
        while (t < to)
        {
            long minute = t.ToUnixTimeSeconds() / 60;
            var minuteEnd = DateTimeOffset.FromUnixTimeSeconds((minute + 1) * 60);
            var end = minuteEnd < to ? minuteEnd : to;
            var k = (minute, key);
            _pending.TryGetValue(k, out var cur);
            _pending[k] = (name, cur.Seconds + (end - t).TotalSeconds);
            t = end;
        }
    }

    // Seconds not yet saved, grouped by minute and app. Fractions of a second carry over to the next call.
    public List<MinuteUsage> TakeUsage()
    {
        var list = new List<MinuteUsage>();
        long current = _last is { } l ? l.At.ToUnixTimeSeconds() / 60 : long.MaxValue;
        foreach (var ((minute, key), (name, seconds)) in _pending.ToArray())
        {
            int whole = (int)Math.Floor(seconds + 1e-6);
            if (whole > 0) list.Add(new MinuteUsage(minute, key, name, whole));
            double rest = seconds - whole;
            // Keep a leftover fraction only while its minute may still grow.
            if (rest > 1e-6 && minute >= current - 1) _pending[(minute, key)] = (name, rest);
            else _pending.Remove((minute, key));
        }
        list.Sort((a, b) => a.MinuteUtc != b.MinuteUtc ? a.MinuteUtc.CompareTo(b.MinuteUtc) : string.CompareOrdinal(a.AppKey, b.AppKey));
        return list;
    }

    // Seconds counted but not yet taken, for one app or for all of them.
    public double Pending(string key) =>
        _pending.Where(kv => string.Equals(kv.Key.Item2, key, StringComparison.OrdinalIgnoreCase)).Sum(kv => kv.Value.Seconds);

    public double PendingWhere(Func<string, bool> matches) => _pending.Where(kv => matches(kv.Key.Item2)).Sum(kv => kv.Value.Seconds);

    public double PendingTotal() => _pending.Values.Sum(v => v.Seconds);

    public List<DateTimeOffset> TakeUnlocks()
    {
        var list = _unlocks.ToList();
        _unlocks.Clear();
        return list;
    }
}
