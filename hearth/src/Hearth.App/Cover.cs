using System.ComponentModel;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Hearth.Core;
using static Hearth.App.Ui;

namespace Hearth.App;

// Covers an app's windows once a limit runs out, or Focus mode or downtime pauses it, and nothing else on the screen.
// The tracker starts one for each paused app, a little before its time is up: Hearth.exe --paused <app key> <name>
// It reads the limits from the database itself, so it goes away when you change them, and comes back
// at once if you open the app again.
internal sealed class Cover
{
    readonly Application _app;
    readonly Store _store;
    readonly string _key, _name;
    readonly Dictionary<IntPtr, CoverWindow> _windows = [];
    List<IntPtr> _targets = [];
    Verdict _why;
    readonly Dictionary<string, long> _used = new(StringComparer.OrdinalIgnoreCase);
    long _version = -1, _usedAt = -10_000;
    DateOnly _today;
    bool _done;
    long _checkedAt = -10_000, _listedAt = -10_000, _neededAt = Environment.TickCount64, _focusedAt = -10_000;

    public Cover(Application app, Store store, string key, string name)
    {
        (_app, _store, _key, _name) = (app, store, key, name);
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
    }

    void Tick()
    {
        if (_done) return;
        long now = Environment.TickCount64;
        if (now - _checkedAt >= 250) CheckReason(now);
        if (_done) return;
        if (_why.Reason == PauseReason.None)
        {
            RemoveAll();
            // Stay ready for a moment: "one more minute" is over soon.
            if (now - _neededAt > 90_000) Exit();
            return;
        }

        if (now - _listedAt >= 120)
        {
            _listedAt = now;
            _targets = CoverNative.VisibleWindows(_key);
            foreach (var gone in _windows.Keys.Except(_targets).ToList()) Remove(gone);
            foreach (var h in _targets)
                if (!_windows.ContainsKey(h)) _windows[h] = new CoverWindow(this, h, _store.App(_key, _name), _why);
        }
        if (_targets.Count > 0) _neededAt = now;
        else if (now - _neededAt > 120_000) { Exit(); return; }

        var front = CoverNative.GetForegroundWindow();
        foreach (var (target, cover) in _windows)
        {
            if (!CoverNative.StillVisible(target)) { _listedAt = 0; continue; }
            bool inFront = front == target || front == cover.Handle;
            cover.Follow(inFront);
            // Take the keyboard as well, so typing doesn't reach the paused app.
            if (front == target && now - _focusedAt > 250) { _focusedAt = now; CoverNative.Focus(cover.Handle); }
        }
    }

    void CheckReason(long now)
    {
        _checkedAt = now;
        // Without the tracker nothing is being counted, so nothing should stay paused.
        if (!Mutex.TryOpenExisting(@"Local\Hearth.Tracker", out var tracker)) { Exit(); return; }
        tracker.Dispose();
        // The time used only changes when the tracker saves, so there's no need to add it up four times a second.
        long version = _store.DataVersion;
        var today = _store.Today();
        if (version != _version || today != _today || now - _usedAt > 5_000) { _used.Clear(); (_version, _today, _usedAt) = (version, today, now); }
        long Used(string k) => _used.TryGetValue(k, out var s) ? s : _used[k] = _store.UsedSeconds(k, today);
        var why = _store.Rules().Check(_key, _store.CategoryOf(_key), Used, DateTimeOffset.UtcNow, _store.Now());
        if (why != _why) RemoveAll();
        if (why.Reason != PauseReason.None) _neededAt = now;
        _why = why;
    }

    // Take the covers away first. A cover that Windows closes for us counts as pressing OK, which minimizes the app.
    void Exit() { _done = true; RemoveAll(); _app.Shutdown(); }

    void RemoveAll() { foreach (var h in _windows.Keys.ToList()) Remove(h); _listedAt = -10_000; }
    void Remove(IntPtr target)
    {
        _windows[target].Finish();
        _windows.Remove(target);
    }

    // ---------- what the buttons do ----------

    public void Minimize() { CoverNative.Minimize(_targets); _listedAt = -10_000; }
    public void CloseApp() => CoverNative.Close(_targets);

    // Null means for the rest of today, or until downtime ends.
    public void Ignore(int? minutes, IntPtr target)
    {
        var until = minutes is { } m ? DateTimeOffset.UtcNow.AddMinutes(m)
            : _why.Reason == PauseReason.Downtime ? DowntimeEnds() : _store.StartOf(_store.Today().AddDays(1));
        if (_why.Reason == PauseReason.Downtime) _store.IgnoreDowntime(_key, until);
        else if (_why.LimitKey.Length > 0) _store.IgnoreTimer(_why.LimitKey, until);
        BackTo(target);
    }

    public void TakeBreak(IntPtr target)
    {
        _store.SetFocus(true, _store.Focus().Until, DateTimeOffset.UtcNow.AddMinutes(5));
        BackTo(target);
    }

    void BackTo(IntPtr target)
    {
        CoverNative.Focus(target);
        _checkedAt = -10_000;
        Tick();
    }

    DateTimeOffset DowntimeEnds() => _store.ToInstant(_store.Downtime().Window.NextEnd(_store.Now()));

    // What the cover says under its title.
    public string Explain(string app, Verdict why) => why.Reason switch
    {
        PauseReason.Focus => $"{app} is paused while Focus mode is on.",
        PauseReason.Downtime => $"{app} is paused until {_store.ToLocal(DowntimeEnds()).ToString("t", System.Globalization.CultureInfo.CurrentCulture)}.",
        PauseReason.Category => $"You've reached your limit on {_store.LimitName(why.LimitKey)}.",
        _ => $"You've reached your limit on {app}.",
    };
}

// One cover over one window.
internal sealed class CoverWindow : Window
{
    readonly IntPtr _target;
    Hearth.Tracker.Win32.RECT _at;
    bool _finished;
    public IntPtr Handle { get; }

    public CoverWindow(Cover cover, IntPtr target, AppRow app, Verdict why)
    {
        _target = target;
        Title = $"{app.Name} is paused";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Background = Theme.Window;
        FontFamily = Theme.Font;
        UseLayoutRounding = true;
        var card = View(cover, target, app, why.Reason, cover.Explain(app.Name, why));
        var fix = Environment.GetEnvironmentVariable("HEARTH_COVER_TRY");
        Content = fix is "a" or "ab" ? new Grid { Background = Theme.Window, Children = { card } } : card;
        if (double.TryParse(Environment.GetEnvironmentVariable("HEARTH_FILM_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out var zoom))
        {
            Motion.Force = true;
            ((FrameworkElement)card).LayoutTransform = new ScaleTransform(zoom, zoom);
        }
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) cover.Minimize(); };
        Closing += (_, e) => { if (!_finished) { e.Cancel = true; cover.Minimize(); } };

        // Put it in place before it's shown, so it never appears anywhere else first.
        Handle = new WindowInteropHelper(this).EnsureHandle();
        CoverNative.Style(Handle, target);
        _at = CoverNative.Bounds(target);
        CoverNative.Move(Handle, _at);
        Show();
        CoverNative.Move(Handle, _at);
        if (Motion.On)
        {
            if (fix == "c") { card.Opacity = 0; ContentRendered += (_, _) => Motion.Run((FrameworkElement)card, OpacityProperty, 0, 1, 260); }
            else Motion.Run((FrameworkElement)card, OpacityProperty, 0, 1, 260);
        }
    }

    public void Follow(bool inFront)
    {
        var r = CoverNative.Bounds(_target);
        // Ask Windows where the cover is, because it also moves when the display's scaling changes.
        Hearth.Tracker.Win32.GetWindowRect(Handle, out _at);
        if (r.Left != _at.Left || r.Top != _at.Top || r.Right != _at.Right || r.Bottom != _at.Bottom)
        {
            CoverNative.Move(Handle, r);
            CoverNative.Style(Handle, _target);
        }
        CoverNative.Stack(Handle, _target, inFront);
    }

    public void Finish() { _finished = true; Close(); }

    // Also drawn on its own by CI, without a cover or a window.
    public static UIElement View(Cover? cover, IntPtr target, AppRow app, PauseReason reason, string text)
    {
        bool focus = reason == PauseReason.Focus, downtime = reason == PauseReason.Downtime;
        var buttons = Stack();
        buttons.HorizontalAlignment = HorizontalAlignment.Center;

        Button Wide(string text, Action click, Kind kind) => Btn(text, click, kind, 15).With(b =>
        {
            b.Width = 250;
            if (kind == Kind.Secondary) b.Background = Theme.FillStrong;
            b.Height = 42;
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.Margin = new Thickness(0, 0, 0, 8);
        });

        void Main()
        {
            buttons.Children.Clear();
            buttons.Children.Add(Wide("OK", () => cover?.Minimize(), Kind.Primary));
            buttons.Children.Add(Wide($"Close {app.Name}", () => cover?.CloseApp(), Kind.Secondary));
            buttons.Children.Add(focus
                ? Wide("Take a 5-minute break", () => cover?.TakeBreak(target), Kind.Plain)
                : Wide(downtime ? "Ignore downtime" : "Ignore limit", Choices, Kind.Plain));
        }

        void Choices()
        {
            buttons.Children.Clear();
            buttons.Children.Add(Wide("One more minute", () => cover?.Ignore(1, target), Kind.Secondary));
            buttons.Children.Add(Wide("Remind me in 15 minutes", () => cover?.Ignore(15, target), Kind.Secondary));
            buttons.Children.Add(Wide(downtime ? "Ignore until it ends" : "Ignore limit for today", () => cover?.Ignore(null, target), Kind.Secondary));
            buttons.Children.Add(Wide("Cancel", Main, Kind.Plain));
            if (Motion.On) Motion.Run(buttons, OpacityProperty, 0, 1, 200);
        }
        Main();

        var card = Stack(
            Glyph(focus ? GlyphFocus : downtime ? GlyphClock : GlyphTimer, Theme.Secondary, 52).With(g => { g.StrokeThickness = 2.6; g.HorizontalAlignment = HorizontalAlignment.Center; g.Margin = new Thickness(0, 0, 0, 20); }),
            T(focus ? "Focus mode" : downtime ? "Downtime" : "Time limit", 28, Theme.Bold).With(t => t.HorizontalAlignment = HorizontalAlignment.Center),
            T(text, 15, Theme.Regular, Theme.Secondary, TextWrapping.Wrap)
                .With(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 8, 0, 28); }),
            buttons);
        card.Width = 380;
        // Shrinks to fit a small window.
        return new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = card, Margin = new Thickness(16) };
    }
}
