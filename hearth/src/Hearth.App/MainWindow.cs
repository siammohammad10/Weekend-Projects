using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Hearth.Core;
using static Hearth.App.Ui;
using ShapePath = System.Windows.Shapes.Path;

namespace Hearth.App;

// How a page changes: at once, by fading the part below its header, or as a whole new page.
internal enum Change { Instant, Body, Page }

// The dashboard: a sidebar on the left and the chosen page on the right.
internal sealed class MainWindow : Window
{
    const double RowHeight = 38, RowPitch = 42;

    public Store Store { get; }
    public string DbPath { get; }
    readonly List<Page> _pages;
    readonly ActivityPage _activity;
    readonly TimersPage _timers;
    Page _current;
    readonly Grid _root = new();
    readonly Grid _content = new() { ClipToBounds = true };
    readonly List<(Border Highlight, ShapePath Icon, TextBlock Label)> _nav = [];
    Page? _shown;
    // After a switch is flipped, the page is built again once the switch has finished moving.
    readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(320) };
    readonly DispatcherTimer _tidy = new(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(3) };
    ScrollViewer? _scroll;
    FrameworkElement? _body;
    long _dataVersion;
    bool _fullScreen;
    WindowState _before;

    // Set from the window's size: a taller window gets a taller chart and a longer list.
    public double ChartHeight { get; private set; } = 150;
    public int ListRows { get; private set; } = 8;

    public MainWindow(Store store, string dbPath)
    {
        Store = store;
        DbPath = dbPath;
        Title = "Hearth";
        Width = 1240;
        Height = 820;
        MinWidth = 820;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Window;
        FontFamily = Theme.Font;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        RestoreWindow();

        _activity = new ActivityPage(this);
        _timers = new TimersPage(this);
        _pages = [_activity, _timers, new DowntimePage(this), new BedtimePage(this), new FocusPage(this), new SettingsPage(this)];
        _current = _activity;

        _root.Background = Theme.Window;
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_content, 1);
        _root.Children.Add(_content);
        _root.Children.Add(Sidebar());
        Content = _root;
        _dataVersion = Store.DataVersion;

        // The page is built once the window's size is known, and again when the size changes enough to matter.
        var resized = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        resized.Tick += (_, _) => { resized.Stop(); Refresh(); };
        _content.SizeChanged += (_, e) =>
        {
            bool first = _scroll is null;
            if (!FitTo(e.NewSize) && !first) return;
            if (first) Refresh(enter: true);
            else { resized.Stop(); resized.Start(); }
        };

        _soon.Tick += (_, _) => { if (Mouse.LeftButton != MouseButtonState.Pressed) Refresh(Change.Body); };

        // .NET keeps memory from pages that are gone in case it's needed again. Once you've stopped clicking for
        // a moment, give it back to Windows.
        _tidy.Tick += (_, _) =>
        {
            if (_content.Children.Count > 1 || Mouse.LeftButton == MouseButtonState.Pressed) return;
            _tidy.Stop();
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        };

        // Keep the numbers fresh while the window is open: the tracker saves about every 30 seconds.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) =>
        {
            long v = Store.DataVersion;
            bool busy = _content.IsKeyboardFocusWithin || _content.Children.Count > 1 || _soon.IsEnabled || Mouse.LeftButton == MouseButtonState.Pressed;
            if (v != _dataVersion && !busy) { _dataVersion = v; Refresh(); }
        };
        timer.Start();

        // The tracker needs to know which day your weeks start on, for the weekly report.
        var firstDay = ((int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek).ToString(CultureInfo.InvariantCulture);
        if (Store.Setting("week.first") != firstDay) Store.SetSetting("week.first", firstDay);
        // Opened again from a notification while this window was already open.
        Activated += (_, _) =>
        {
            if (Store.Setting("open.page") is not { } wanted) return;
            Store.SetSetting("open.page", null);
            ShowPage(wanted);
        };

        SourceInitialized += (_, _) => Native.StyleTitleBar(this);
        Closing += (_, _) => RememberWindow();
        PreviewKeyDown += (_, e) =>
        {
            // Ctrl+1..6 jump between pages; F11 is full screen.
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D6) { Show(_pages[e.Key - Key.D1]); e.Handled = true; }
            else if (e.Key == Key.F11) { FullScreen(!_fullScreen); e.Handled = true; }
            else if (e.Key == Key.Escape && _fullScreen) { FullScreen(false); e.Handled = true; }
        };
    }

    // ---------- window ----------

    // Opens filling the screen the first time, then however it was left.
    void RestoreWindow()
    {
        var size = Store.Setting("window")?.Split('x');
        if (size is [var w, var h]
            && double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
            && double.TryParse(h, NumberStyles.Float, CultureInfo.InvariantCulture, out var height))
        {
            Width = Math.Clamp(width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
            Height = Math.Clamp(height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        }
        else WindowState = WindowState.Maximized;
    }

    void RememberWindow()
    {
        if (WindowState == WindowState.Minimized) return;
        try
        {
            Store.SetSetting("window", _fullScreen || WindowState == WindowState.Maximized ? "max"
                : string.Create(CultureInfo.InvariantCulture, $"{ActualWidth:0}x{ActualHeight:0}"));
        }
        catch (Exception) { }
    }

    void FullScreen(bool on)
    {
        if (on == _fullScreen) return;
        _fullScreen = on;
        if (on) _before = WindowState;
        // Windows only covers the taskbar if the window is maximized after its frame is gone.
        WindowState = WindowState.Normal;
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = on ? ResizeMode.NoResize : ResizeMode.CanResize;
        WindowState = on ? WindowState.Maximized : _before;
    }

    // Returns whether the page needs building again for this size.
    public bool FitTo(Size size)
    {
        double chart = Math.Round(Math.Clamp(size.Height - 670, 150, size.Width - 72 >= Columns.WideFrom ? 440 : 220) / 10) * 10;
        int rows = size.Width - 72 >= Columns.WideFrom ? Math.Max(8, (int)((size.Height - 190) / 62)) : 8;
        if (chart == ChartHeight && rows == ListRows) return false;
        ChartHeight = chart;
        ListRows = rows;
        return true;
    }

    // ---------- sidebar ----------

    DockPanel Sidebar()
    {
        var sidebar = new DockPanel { Background = Theme.Sidebar };
        var brand = Stack(Orientation.Horizontal,
            new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/icon.png")), Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0) },
            T("Hearth", 17, Theme.Bold).With(t => t.VerticalAlignment = VerticalAlignment.Center))
            .With(s => s.Margin = new Thickness(22, 26, 12, 22));
        DockPanel.SetDock(brand, Dock.Top);
        sidebar.Children.Add(brand);
        var footer = Caption("Counting on this PC only").With(c => c.Margin = new Thickness(22, 0, 12, 20));
        DockPanel.SetDock(footer, Dock.Bottom);
        sidebar.Children.Add(footer);

        // As on a Mac, the row you click lights up at once and the page follows.
        var rows = Stack();
        foreach (var page in _pages)
        {
            var icon = Glyph(page.Glyph, Theme.Secondary).With(g => g.Margin = new Thickness(0, 0, 12, 0));
            var label = T(page.Name, 14, Theme.Medium);
            var row = RowButton(Stack(Orientation.Horizontal, icon, label), () => Show(page), shades: false).With(b =>
            {
                b.Height = RowHeight;
                b.Padding = new Thickness(10, 0, 10, 0);
                System.Windows.Automation.AutomationProperties.SetName(b, page.Name);
            });
            var highlight = new Border { CornerRadius = new CornerRadius(10), Background = Theme.Selected, Opacity = 0 };
            _nav.Add((highlight, icon, label));
            rows.Children.Add(new Grid { Height = RowHeight, Margin = new Thickness(0, 0, 0, RowPitch - RowHeight), Children = { highlight, row } });
        }
        sidebar.Children.Add(new Grid { Margin = new Thickness(12, 0, 12, 0), Children = { rows } });
        MarkCurrent();
        return sidebar;
    }

    void MarkCurrent()
    {
        for (int i = 0; i < _nav.Count; i++)
        {
            bool on = _pages[i] == _current;
            _nav[i].Icon.Stroke = on ? Theme.Accent : Theme.Secondary;
            _nav[i].Label.FontWeight = on ? Theme.SemiBold : Theme.Medium;
            Motion.Glide(_nav[i].Highlight, OpacityProperty, on ? 1 : 0, on ? 0 : 160);
        }
    }

    // ---------- pages ----------

    public void Show(Page page)
    {
        if (page == _current && _scroll is not null) { Refresh(); return; }
        _current = page;
        MarkCurrent();
        // Before the window has a size, the page is built when it gets one.
        if (_scroll is null) return;
        // Building the page takes a moment, so let the highlight show first.
        Motion.AfterLayout(Dispatcher, () =>
        {
            if (_current != page || _shown == page) return;
            int from = _shown is null ? 0 : _pages.IndexOf(_shown);
            Refresh(Change.Page, enter: true, _pages.IndexOf(page) >= from ? 1 : -1);
        });
    }

    public void ShowPage(string name)
    {
        if (name.Equals("week", StringComparison.OrdinalIgnoreCase)) { _activity.ShowWeek(); Show(_activity); return; }
        if (name.Equals("report", StringComparison.OrdinalIgnoreCase)) { _activity.ShowReport(); Show(_activity); return; }
        var p = _pages.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || x.GetType().Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        if (p is not null) Show(p);
    }
    public void ShowAddTimer() { _timers.Add(); Show(_timers); }
    public void ShowTimers(string appKey) { _timers.Edit(appKey); Show(_timers); }
    public void ShowDay(DateOnly day) { _activity.ShowDay(day); Show(_activity); }

    public void RefreshSoon() { _soon.Stop(); _soon.Start(); }

    // Builds the current page again. The old one stays on top and fades away, so nothing flashes.
    public void Refresh(Change change = Change.Instant, bool enter = false, int direction = 0)
    {
        _soon.Stop();
        _tidy.Stop();
        _tidy.Start();
        _shown = _current;
        var old = _scroll;
        double offset = change != Change.Page && old is not null ? old.VerticalOffset : 0;

        Motion.Entering = enter;
        var oldBody = _body;
        FrameworkElement built;
        try { built = (FrameworkElement)_current.Build(); _body = _current.TakeBody() ?? built; }
        catch (Exception e) { LastError = e; _body = built = Stack(Title("Something went wrong"), Caption(e.Message)); }
        finally { Motion.Entering = false; }

        var column = new Border { MaxWidth = 2000, Padding = new Thickness(36, 30, 36, 40), Child = built };
        _scroll = Scroll(column).With(s => s.Background = Theme.Window);
        if (Motion.Force) _built.Add(new WeakReference(_scroll));
        if (offset > 0) _scroll.ScrollToVerticalOffset(offset);

        // Anything still fading from an earlier click goes at once.
        for (int i = _content.Children.Count - 1; i >= 0; i--)
            if (_content.Children[i] != old) _content.Children.RemoveAt(i);
        _content.Children.Insert(0, _scroll);
        if (old is null) return;
        if (change == Change.Instant || !Motion.On) { _content.Children.Remove(old); return; }

        old.IsHitTestVisible = false;
        if (change == Change.Body && oldBody is not null && old.IsLoaded)
        {
            // The header stays; only what's below it changes.
            double top = Math.Clamp(oldBody.TranslatePoint(new Point(0, 0), old).Y, 0, old.ActualHeight);
            old.Clip = new RectangleGeometry(new Rect(0, top, old.ActualWidth, old.ActualHeight - top));
        }
        old.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);

        var at = new TranslateTransform();
        FrameworkElement moving = change == Change.Page ? column : _body;
        bool sideways = change == Change.Body && direction != 0;
        double from = change == Change.Page ? 18 * direction : 32 * direction;
        moving.RenderTransform = at;
        var property = sideways ? TranslateTransform.XProperty : TranslateTransform.YProperty;
        if (direction != 0) at.SetValue(property, from);
        Motion.AfterLayout(Dispatcher, () =>
        {
            if (!_content.Children.Contains(old)) { at.SetValue(property, 0.0); return; }
            if (direction != 0) Motion.Run(at, property, from, 0, 380);
            Motion.Run(old, OpacityProperty, 1, 0, 200, done: () => _content.Children.Remove(old));
        });
    }

    internal Exception? LastError { get; private set; }
    // Pages that were built and are still in memory; only the one showing should be.
    readonly List<WeakReference> _built = [];
    internal int PagesAlive { get { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return _built.Count(w => w.IsAlive); } }
    internal string CurrentName => _current.Name;
    // For the tour in CI: nothing left over from a transition.
    internal bool Settled => _content.Children.Count == 1 && _content.Children[0] == _scroll && _shown == _current
        && _nav.Select((n, i) => n.Highlight.Opacity == (_pages[i] == _current ? 1 : 0)).All(ok => ok);
}
