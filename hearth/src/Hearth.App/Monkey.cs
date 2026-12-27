using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Hearth.App;

// CI only: clicks buttons and switches at random, hundreds of times, in the real window, changing its size now
// and then. Any error, a page that can't be built, or a transition left halfway fails the run and prints the clicks
// that led to it. Usage: --monkey <report file>,<clicks>,<seed>
internal static class Monkey
{
    // These open something outside the app.
    static readonly HashSet<string> Skip = ["Open folder", "Open the extension folder", "Allow", "Choose a program file"];

    public static int Run(Application app, MainWindow main, string spec)
    {
        var parts = spec.Split(',');
        var log = new StringBuilder();
        var recent = new Queue<string>();
        int code = 0;
        Motion.Force = true;
        void Fail(Exception e)
        {
            if (code != 0) return;
            code = 5;
            log.AppendLine($"FAILED: {e}\nLast clicks: {string.Join(" > ", recent)}");
        }
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Fail(e.Exception); };
        main.Loaded += async (_, _) =>
        {
            try { await Walk(main, int.Parse(parts[1]), new Random(int.Parse(parts[2])), recent, log, () => code != 0); }
            catch (Exception e) { Fail(e); }
            File.WriteAllText(parts[0], log.ToString());
            app.Shutdown();
        };
        app.MainWindow = main;
        main.Show();
        app.Run();
        return code;
    }

    static async Task Walk(MainWindow main, int clicks, Random random, Queue<string> recent, StringBuilder log, Func<bool> failed)
    {
        var click = typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await Task.Delay(1000);
        string before = Memory();
        var clock = Stopwatch.StartNew();
        double slowest = 0;
        string slowestClick = "";
        var seen = new HashSet<string>();
        for (int i = 0; i < clicks && !failed(); i++)
        {
            var all = new List<ButtonBase>();
            Find((DependencyObject)main.Content, all);
            var b = all[random.Next(all.Count)];
            var name = $"{main.CurrentName}/{Name(b)}";
            seen.Add(name);
            recent.Enqueue(name);
            if (recent.Count > 25) recent.Dequeue();
            double t = clock.Elapsed.TotalMilliseconds;
            click.Invoke(b, null);
            // Let the page be built, then time how long the window was busy.
            await main.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            t = clock.Elapsed.TotalMilliseconds - t;
            if (t > slowest) (slowest, slowestClick) = (t, name);
            if (random.Next(3) > 0) await Task.Delay(random.Next(5, 90));
            if (i % 60 == 59)
            {
                main.WindowState = WindowState.Normal;
                (main.Width, main.Height) = (random.Next(820, 1020), random.Next(560, 740));
            }
            if (main.LastError is { } e) throw new InvalidOperationException($"{main.CurrentName} couldn't be built", e);
        }
        await Task.Delay(5000);
        if (!main.Settled) throw new InvalidOperationException("A transition was left halfway");
        log.AppendLine($"{clicks} random clicks on {seen.Count} different buttons: no errors. Slowest {slowest:0} ms ({slowestClick}). Memory {before} before, {Memory()} after ({main.PagesAlive} pages alive)");
    }

    // As it is, and then once everything that can be given back has been.
    static string Memory()
    {
        static long Private() { using var p = Process.GetCurrentProcess(); return p.PrivateMemorySize64 / 1048576; }
        long now = Private();
        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        long forced = Private();
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        return $"{now}/{forced}/{Private()} MB (heap {GC.GetTotalMemory(false) / 1048576}, committed {GC.GetGCMemoryInfo().TotalCommittedBytes / 1048576})";
    }

    static string Name(ButtonBase b) => AutomationProperties.GetName(b) is { Length: > 0 } n ? n : Text(b) ?? b.GetType().Name;

    static string? Text(DependencyObject o)
    {
        if (o is TextBlock t) return t.Text;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) if (Text(VisualTreeHelper.GetChild(o, i)) is { } s) return s;
        return null;
    }

    static void Find(DependencyObject o, List<ButtonBase> found)
    {
        // A page that's fading out can't be clicked.
        if (o is UIElement { IsHitTestVisible: false }) return;
        if (o is ButtonBase { IsEnabled: true, IsVisible: true } b && o is not RepeatButton && !Skip.Contains(Name(b))) found.Add(b);
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Find(VisualTreeHelper.GetChild(o, i), found);
    }
}
