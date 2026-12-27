using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearth.Core;
using static Hearth.App.Ui;

namespace Hearth.App;

// Shown over the screen when an app's timer has run out or Focus mode is pausing it.
// The tracker opens it with: Hearth.exe --paused <app key> <name> <timer|focus> <pid> <minutes>
internal sealed class PausedWindow : Window
{
    public PausedWindow(Store store, string appKey, string name, string reason, uint pid, int minutes)
    {
        Title = $"{name} is paused";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Theme.Overlay;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        // Cover every monitor.
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        FontFamily = Theme.Font;

        var app = store.App(appKey, name);
        bool focus = reason == "focus";
        var icon = Native.IconView(appKey, name, app.Category, 64);
        icon.Opacity = 0.55;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var gray = new Border { Child = icon, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 18) };

        var buttons = Stack(Orientation.Horizontal);
        buttons.HorizontalAlignment = HorizontalAlignment.Center;
        buttons.Children.Add(Btn($"Close {name}", () => { Native.CloseApp(pid); Close(); }, Kind.Primary));
        buttons.Children.Add(Btn("OK", () => { Native.MinimizeApp(pid); Close(); }).With(b => b.Margin = new Thickness(10, 0, 0, 0)));

        var extra = Stack(Orientation.Horizontal);
        extra.HorizontalAlignment = HorizontalAlignment.Center;
        extra.Margin = new Thickness(0, 14, 0, 0);
        if (focus)
            extra.Children.Add(Btn("Take a 5-minute break", () =>
            {
                var f = store.Focus();
                store.SetFocus(true, f.Until, DateTimeOffset.UtcNow.AddMinutes(5));
                Close();
            }, Kind.Plain));
        else
            extra.Children.Add(Btn("Change the timer", () =>
            {
                try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--page timers --app \"{appKey}\"") { UseShellExecute = false }); } catch (Exception) { }
                Native.MinimizeApp(pid);
                Close();
            }, Kind.Plain));

        string body = focus
            ? $"{name} is paused while Focus mode is on."
            : $"You've used your {Format.Minutes(minutes)} for {name} today. It starts again at midnight.";
        var card = new Border
        {
            Background = Theme.Card,
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(40, 36, 40, 30),
            Width = 460,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Stack(
                gray,
                T($"{name} is paused", 24, Theme.Bold).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; }),
                T(body, 15, Theme.Regular, Theme.Secondary, TextWrapping.Wrap).With(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 10, 0, 24); }),
                buttons,
                extra),
        };
        Content = new Grid { Children = { card } };
        Loaded += (_, _) => { Activate(); Focus(); };
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { Native.MinimizeApp(pid); Close(); } };
    }
}
