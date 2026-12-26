using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ScreenTime.Core;
using static ScreenTime.App.Ui;

namespace ScreenTime.App;

// The dashboard: a sidebar on the left and the chosen page on the right.
internal sealed class MainWindow : Window
{
    public Store Store { get; }
    public string DbPath { get; }
    readonly List<Page> _pages;
    readonly ActivityPage _activity;
    readonly TimersPage _timers;
    Page _current;
    readonly Grid _root = new();
    readonly Border _content = new();
    readonly StackPanel _nav = new() { Margin = new Thickness(12, 0, 12, 0) };
    ScrollViewer? _scroll;
    long _dataVersion;

    public MainWindow(Store store, string dbPath)
    {
        Store = store;
        DbPath = dbPath;
        Title = "Screen Time";
        Width = 1120;
        Height = 780;
        MinWidth = 820;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Window;
        FontFamily = Theme.Font;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _activity = new ActivityPage(this);
        _timers = new TimersPage(this);
        _pages = [_activity, _timers, new BedtimePage(this), new FocusPage(this), new SettingsPage(this)];
        _current = _activity;

        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sidebar = new DockPanel { Background = Theme.Sidebar };
        var brand = Stack(Orientation.Horizontal,
            new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/icon.png")), Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0) },
            T("Screen Time", 17, Theme.Bold).With(t => t.VerticalAlignment = VerticalAlignment.Center))
            .With(s => s.Margin = new Thickness(22, 26, 12, 22));
        DockPanel.SetDock(brand, Dock.Top);
        sidebar.Children.Add(brand);
        var footer = Caption("Counting on this PC only").With(c => c.Margin = new Thickness(22, 0, 12, 20));
        DockPanel.SetDock(footer, Dock.Bottom);
        sidebar.Children.Add(footer);
        sidebar.Children.Add(_nav);
        _root.Children.Add(sidebar);

        Grid.SetColumn(_content, 1);
        _root.Children.Add(_content);
        Content = _root;

        Refresh();
        _dataVersion = Store.DataVersion;

        // Keep the numbers fresh while the window is open: the tracker saves about every 30 seconds.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) =>
        {
            long v = Store.DataVersion;
            if (v != _dataVersion && !IsKeyboardFocusWithin) { _dataVersion = v; Refresh(keepScroll: true); }
        };
        timer.Start();
        SourceInitialized += (_, _) => Native.StyleTitleBar(this);
        PreviewKeyDown += (_, e) =>
        {
            // Ctrl+1..5 jump between pages.
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key >= Key.D1 && e.Key <= Key.D5) { Show(_pages[e.Key - Key.D1]); e.Handled = true; }
        };
    }

    public void Show(Page page) { _current = page; Refresh(); }
    public void ShowPage(string name)
    {
        if (name.Equals("week", StringComparison.OrdinalIgnoreCase)) { _activity.ShowWeek(); Show(_activity); return; }
        var p = _pages.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || x.GetType().Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        if (p is not null) Show(p);
    }
    public void ShowTimers(string appKey) { _timers.Edit(appKey); Show(_timers); }
    public void ShowDay(DateOnly day) { _activity.ShowDay(day); Show(_activity); }

    public void Refresh(bool keepScroll = false)
    {
        double offset = keepScroll && _scroll is not null ? _scroll.VerticalOffset : 0;
        _nav.Children.Clear();
        foreach (var p in _pages)
        {
            bool on = p == _current;
            var row = Stack(Orientation.Horizontal,
                Glyph(p.Glyph, on ? Theme.Accent : Theme.Secondary).With(g => g.Margin = new Thickness(0, 0, 12, 0)),
                T(p.Name, 14, on ? Theme.SemiBold : Theme.Medium, Theme.Text));
            var page = p;
            _nav.Children.Add(RowButton(row, () => Show(page), on).With(b =>
            {
                b.Margin = new Thickness(0, 0, 0, 2);
                b.Padding = new Thickness(12, 9, 12, 9);
                System.Windows.Automation.AutomationProperties.SetName(b, p.Name);
            }));
        }
        UIElement body;
        try { body = _current.Build(); }
        catch (Exception e) { body = Stack(Title("Something went wrong"), Caption(e.Message)); }
        var column = new Border { MaxWidth = 760, Padding = new Thickness(36, 30, 36, 40), Child = body, HorizontalAlignment = HorizontalAlignment.Stretch };
        var host = new Grid();
        host.Children.Add(column);
        _scroll = Scroll(host);
        _content.Child = _scroll;
        if (offset > 0) _scroll.ScrollToVerticalOffset(offset);
    }
}
