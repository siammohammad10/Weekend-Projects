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

// Covers an app's windows once its timer runs out or Focus mode pauses it, and nothing else on the screen.
// The tracker starts one for each paused app, a little before its time is up: Hearth.exe --paused <app key> <name>
// It reads the timer from the database itself, so it goes away when you change the timer, and comes back
// at once if you open the app again.
internal sealed class Cover
{
    readonly Application _app;
    readonly Store _store;
    readonly string _key, _name;
    readonly Dictionary<IntPtr, CoverWindow> _windows = [];
    List<IntPtr> _targets = [];
    PauseReason _reason;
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
        long now = Environment.TickCount64;
        if (now - _checkedAt >= 250) CheckReason(now);
        if (_reason == PauseReason.None)
        {
            RemoveAll();
            // Stay ready for a moment: "one more minute" is over soon.
            if (now - _neededAt > 90_000) _app.Shutdown();
            return;
        }

        if (now - _listedAt >= 120)
        {
            _listedAt = now;
            _targets = CoverNative.VisibleWindows(_key);
            foreach (var gone in _windows.Keys.Except(_targets).ToList()) Remove(gone);
            foreach (var h in _targets)
                if (!_windows.ContainsKey(h)) _windows[h] = new CoverWindow(this, h, _store.App(_key, _name), _reason);
        }
        if (_targets.Count > 0) _neededAt = now;
        else if (now - _neededAt > 120_000) { _app.Shutdown(); return; }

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
        if (!Mutex.TryOpenExisting(@"Local\Hearth.Tracker", out var tracker)) { _app.Shutdown(); return; }
        tracker.Dispose();
        var timer = _store.Timers().FirstOrDefault(t => string.Equals(t.AppKey, _key, StringComparison.OrdinalIgnoreCase));
        var reason = Pausing.Check(_key, timer is null ? 0 : _store.UsedSeconds(_key, _store.Today()), timer, _store.Focus(), DateTimeOffset.UtcNow);
        if (reason != _reason) RemoveAll();
        if (reason != PauseReason.None) _neededAt = now;
        _reason = reason;
    }

    void RemoveAll() { foreach (var h in _windows.Keys.ToList()) Remove(h); _listedAt = -10_000; }
    void Remove(IntPtr target)
    {
        _windows[target].Finish();
        _windows.Remove(target);
    }

    // ---------- what the buttons do ----------

    public void Minimize() { CoverNative.Minimize(_targets); _listedAt = -10_000; }
    public void CloseApp() => CoverNative.Close(_targets);

    public void Ignore(DateTimeOffset until, IntPtr target)
    {
        _store.IgnoreTimer(_key, until);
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

    public DateTimeOffset Midnight() => _store.StartOf(_store.Today().AddDays(1));
}

// One cover over one window.
internal sealed class CoverWindow : Window
{
    readonly IntPtr _target;
    Hearth.Tracker.Win32.RECT _at;
    bool _finished;
    public IntPtr Handle { get; }

    public CoverWindow(Cover cover, IntPtr target, AppRow app, PauseReason reason)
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
        var card = View(cover, target, app, reason);
        Content = card;
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) cover.Minimize(); };
        Closing += (_, e) => { if (!_finished) { e.Cancel = true; cover.Minimize(); } };

        // Put it in place before it's shown, so it never appears anywhere else first.
        Handle = new WindowInteropHelper(this).EnsureHandle();
        CoverNative.Style(Handle, target);
        _at = CoverNative.Bounds(target);
        CoverNative.Move(Handle, _at);
        Show();
        CoverNative.Move(Handle, _at);
        if (Motion.On) Motion.Run((FrameworkElement)card, OpacityProperty, 0, 1, 260);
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
    public static UIElement View(Cover? cover, IntPtr target, AppRow app, PauseReason reason)
    {
        bool focus = reason == PauseReason.Focus;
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
                : Wide("Ignore limit", Choices, Kind.Plain));
        }

        void Choices()
        {
            buttons.Children.Clear();
            buttons.Children.Add(Wide("One more minute", () => cover?.Ignore(DateTimeOffset.UtcNow.AddMinutes(1), target), Kind.Secondary));
            buttons.Children.Add(Wide("Remind me in 15 minutes", () => cover?.Ignore(DateTimeOffset.UtcNow.AddMinutes(15), target), Kind.Secondary));
            buttons.Children.Add(Wide("Ignore limit for today", () => { if (cover is not null) cover.Ignore(cover.Midnight(), target); }, Kind.Secondary));
            buttons.Children.Add(Wide("Cancel", Main, Kind.Plain));
            if (Motion.On) Motion.Run(buttons, OpacityProperty, 0, 1, 200);
        }
        Main();

        var card = Stack(
            Glyph(focus ? GlyphFocus : GlyphTimer, Theme.Secondary, 52).With(g => { g.StrokeThickness = 2.6; g.HorizontalAlignment = HorizontalAlignment.Center; g.Margin = new Thickness(0, 0, 0, 20); }),
            T(focus ? "Focus mode" : "Time limit", 28, Theme.Bold).With(t => t.HorizontalAlignment = HorizontalAlignment.Center),
            T(focus ? $"{app.Name} is paused while Focus mode is on." : $"You've reached your limit on {app.Name}.", 15, Theme.Regular, Theme.Secondary, TextWrapping.Wrap)
                .With(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 8, 0, 28); }),
            buttons);
        card.Width = 380;
        // Shrinks to fit a small window.
        return new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = card, Margin = new Thickness(16) };
    }
}
