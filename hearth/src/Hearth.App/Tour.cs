using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearth.App;

// CI only: opens the real window, clicks through the pages, saves a few frames of each transition,
// and checks that every one finishes cleanly, including when pages are changed faster than they move.
internal static class Tour
{
    public static int Run(Application app, MainWindow main, string folder)
    {
        Directory.CreateDirectory(folder);
        Motion.Force = true;
        var log = new StringBuilder();
        int code = 0;
        main.Loaded += async (_, _) =>
        {
            try { await Walk(main, folder, log); }
            catch (Exception e) { log.AppendLine(e.ToString()); code = 5; }
            File.WriteAllText(Path.Combine(folder, "tour.txt"), log.ToString());
            app.Shutdown();
        };
        app.MainWindow = main;
        main.Show();
        app.Run();
        return code;
    }

    static async Task Walk(MainWindow main, string folder, StringBuilder log)
    {
        await Task.Delay(1200);
        log.AppendLine($"Opened {main.WindowState}, {main.ActualWidth:0} x {main.ActualHeight:0}");
        Check(main, "opening");
        Save(main, folder, "0-open");

        foreach (var page in new[] { "App timers", "Downtime", "Settings", "Activity", "week", "report" })
        {
            // Frame times, without taking pictures.
            var (frames, longest) = await Watch(() => main.ShowPage(page));
            Check(main, page);
            log.AppendLine($"{page}: {frames} frames in 600 ms, longest gap {longest:0} ms");
        }
        main.ShowPage("App timers");
        for (int i = 0; i < 4; i++) { await Task.Delay(i == 0 ? 30 : 60); Save(main, folder, $"1-page-{i}"); }
        await Task.Delay(600);
        Check(main, "page with pictures");

        // Faster than the movement takes.
        foreach (var page in new[] { "Bedtime", "Focus mode", "Settings", "Activity", "App timers", "Activity" })
        {
            main.ShowPage(page);
            await Task.Delay(45);
        }
        await Task.Delay(800);
        Check(main, "quick clicks");
        Save(main, folder, "2-after-quick-clicks");
        log.AppendLine("Every transition finished cleanly");

        // Real mouse clicks. The highlight must move without a keyboard outline showing up before it.
        main.ShowPage("Activity");
        await Task.Delay(700);
        await Press(Named<Button>(main, "Bedtime"), hold: 90);
        for (int i = 0; i < 4; i++) { Save(main, folder, $"3-click-{i}"); await Task.Delay(50); }
        await Task.Delay(600);
        Check(main, "a real click");
        if (main.CurrentName != "Bedtime") throw new InvalidOperationException("The click didn't reach the sidebar");

        // Two switches, the second before the page is built again for the first.
        var before = main.Store.Bedtime();
        await Press(Named<Toggle>(main, "Use bedtime"), hold: 130, () => Save(main, folder, "4-switch-held"));
        for (int i = 0; i < 3; i++) { await Task.Delay(40); Save(main, folder, $"4-switch-{i}"); }
        await Press(Named<Toggle>(main, "Grayscale at bedtime"), hold: 40);
        await Task.Delay(1200);
        Check(main, "two switches");
        var after = main.Store.Bedtime();
        if (after.Enabled == before.Enabled || after.Grayscale == before.Grayscale) throw new InvalidOperationException("One of two quick switches was lost");
        foreach (var t in new[] { "Use bedtime", "Grayscale at bedtime" })
            if (!Named<Toggle>(main, t).Settled) throw new InvalidOperationException($"{t} stopped halfway");
        Save(main, folder, "4-switch-done");
        log.AppendLine("Clicks and switches finished cleanly");
    }

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, IntPtr extra);

    static async Task Press(FrameworkElement e, int hold, Action? held = null)
    {
        var p = e.PointToScreen(new Point(e.ActualWidth / 2, e.ActualHeight / 2));
        SetCursorPos((int)p.X, (int)p.Y);
        await Task.Delay(60);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(hold);
        held?.Invoke();
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        await Task.Delay(20);
    }

    static T Named<T>(DependencyObject root, string name) where T : FrameworkElement =>
        Find<T>(root, name) ?? throw new InvalidOperationException($"Nothing called {name}");

    static T? Find<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        if (root is T e && System.Windows.Automation.AutomationProperties.GetName(e) == name) return e;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find<T>(VisualTreeHelper.GetChild(root, i), name) is { } found) return found;
        return null;
    }

    static void Check(MainWindow main, string what)
    {
        if (!main.Settled) throw new InvalidOperationException($"After {what}, something is left over from the transition");
    }

    static async Task<(int Frames, double Longest)> Watch(Action change)
    {
        int frames = 0;
        double longest = 0;
        var clock = Stopwatch.StartNew();
        double last = 0;
        void Frame(object? s, EventArgs e)
        {
            double now = clock.Elapsed.TotalMilliseconds;
            longest = Math.Max(longest, now - last);
            last = now;
            frames++;
        }
        CompositionTarget.Rendering += Frame;
        change();
        await Task.Delay(600);
        CompositionTarget.Rendering -= Frame;
        await Task.Delay(150);
        return (frames, longest);
    }

    static void Save(MainWindow main, string folder, string name)
    {
        var view = (FrameworkElement)main.Content;
        var bmp = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(view);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(folder, name + ".png"));
        enc.Save(f);
    }
}
