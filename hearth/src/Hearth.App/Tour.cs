using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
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

        foreach (var page in new[] { "App timers", "Settings", "Activity", "week" })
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
