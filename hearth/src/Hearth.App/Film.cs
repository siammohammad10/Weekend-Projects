using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearth.App;

// Films the real window for the video. Every movement runs 16 times slower and each frame is drawn at twice the size,
// so the film plays at normal speed and stays sharp. The mouse is the real one, moved and clicked by this code.
internal static class Film
{
    const int W = 1400, H = 760, Fps = 30;

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, IntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string? cls, string? title);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool r);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public ushort vk; [FieldOffset(10)] public ushort scan; [FieldOffset(12)] public uint flags; }

    static readonly Stopwatch Clock = new();
    static double Now => Clock.Elapsed.TotalSeconds / Motion.Slow;
    static readonly StringBuilder Notes = new();
    static Point _from, _to, _at;
    static double _moveStart = -1, _moveEnd;
    static bool _down;

    static void Step(double t)
    {
        if (t >= _moveEnd) _at = _to;
        else if (t > _moveStart)
        {
            double p = (t - _moveStart) / (_moveEnd - _moveStart);
            p = p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
            _at = new Point(_from.X + (_to.X - _from.X) * p, _from.Y + (_to.Y - _from.Y) * p);
        }
        SetCursorPos((int)Math.Round(_at.X), (int)Math.Round(_at.Y));
    }

    static void MoveTo(Point p, double seconds) { (_from, _to, _moveStart, _moveEnd) = (_at, p, Now, Now + seconds); }
    static async Task Until(double t) { while (Now < t) await Task.Delay(4); }
    static void Place(double x, double y) { _at = _from = _to = new Point(x, y); }

    // ---------- the dashboard ----------

    public static int Run(Application app, MainWindow main, string file, string clip)
    {
        main.WindowStyle = WindowStyle.None;
        main.ResizeMode = ResizeMode.NoResize;
        main.WindowState = WindowState.Normal;
        main.WindowStartupLocation = WindowStartupLocation.Manual;
        (main.Left, main.Top, main.Width, main.Height, main.Topmost) = (0, 0, W, H, true);
        TextOptions.SetTextFormattingMode(main, TextFormattingMode.Ideal);
        string? first = clip switch { "downtime" => "App timers", "focus" => "Downtime", _ => null };
        if (first is not null) main.ShowPage(first);
        Place(W * 0.62, H * 0.8);
        SetCursorPos((int)_at.X, (int)_at.Y);

        int code = 0;
        main.Loaded += async (_, _) =>
        {
            try { await Shoot(main, file, clip); }
            catch (Exception e) { File.WriteAllText(file + ".error.txt", e.ToString()); code = 5; }
            File.WriteAllText(file + ".txt", Notes.ToString());
            app.Shutdown();
        };
        app.MainWindow = main;
        main.Show();
        app.Run();
        return code;
    }

    static async Task Shoot(MainWindow main, string file, string clip)
    {
        if (clip != "activity") await Task.Delay((int)(1100 * Motion.Slow));
        using var ff = Process.Start(new ProcessStartInfo("ffmpeg",
            $"-y -loglevel error -f rawvideo -pix_fmt bgra -s {W * 2}x{H * 2} -r {Fps} -i - -c:v libx264 -crf 10 -preset fast -pix_fmt yuv420p \"{file}\"")
        { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
        var pixels = new byte[W * 2 * H * 2 * 4];
        var bmp = new RenderTargetBitmap(W * 2, H * 2, 192, 192, PixelFormats.Pbgra32);
        TimeSpan? start = null;
        int frame = 0, late = 0;
        void Frame(object? s, EventArgs e)
        {
            var at = ((RenderingEventArgs)e).RenderingTime;
            if (start is null) { start = at; Clock.Restart(); }
            double t = (at - start.Value).TotalSeconds / Motion.Slow;
            Step(t);
            if (t * Fps < frame) return;
            bmp.Clear();
            bmp.Render((Visual)main.Content);
            bmp.CopyPixels(pixels, W * 2 * 4, 0);
            int copies = 0;
            while (t * Fps >= frame)
            {
                ff.StandardInput.BaseStream.Write(pixels, 0, pixels.Length);
                Notes.AppendLine(string.Create(CultureInfo.InvariantCulture, $"cursor {frame} {_at.X:0.0} {_at.Y:0.0} {(_down ? 1 : 0)}"));
                frame++;
                if (copies++ > 0) late++;
            }
        }
        CompositionTarget.Rendering += Frame;
        while (!Clock.IsRunning) await Task.Delay(2);
        double end = clip switch
        {
            "activity" => await Activity(main),
            "timers" => await Timers(main),
            "downtime" => await Downtime(main),
            "focus" => await Focus(main),
            "report" => await Report(main),
            _ => throw new ArgumentException(clip),
        };
        await Until(end);
        CompositionTarget.Rendering -= Frame;
        ff.StandardInput.Close();
        ff.WaitForExit();
        Notes.AppendLine($"frames {frame}, repeated {late}, ffmpeg {ff.ExitCode}");
        if (ff.ExitCode != 0) throw new InvalidOperationException("ffmpeg failed");
    }

    static async Task<double> Activity(MainWindow m) { await Click(m, "Week", 3.4); await Until(4.2); MoveTo(new Point(W * 0.72, H * 0.86), 0.7); return 5.6; }
    static async Task<double> Timers(MainWindow m)
    {
        await Click(m, "App timers", 0.9);
        await Click(m, "Snake", 2.3);
        await Click(m, "45 m", 3.6);
        await Click(m, "Add timer", 4.9);
        await Until(5.4); MoveTo(new Point(W * 0.5, H * 0.9), 0.7);
        return 7;
    }
    static async Task<double> Downtime(MainWindow m)
    {
        await Click(m, "Downtime", 0.9);
        await Click(m, "Use downtime", 2.4);
        await Click(m, "Allow Spotify during downtime", 4.2);
        await Until(4.9); MoveTo(new Point(W * 0.56, H * 0.92), 0.7);
        return 6.2;
    }
    static async Task<double> Focus(MainWindow m)
    {
        await Click(m, "Focus mode", 0.9);
        await Click(m, "Turn on now", 2.5);
        await Until(3.0); MoveTo(new Point(W * 0.5, H * 0.8), 0.7);
        return 4.6;
    }
    static async Task<double> Report(MainWindow m) { await Click(m, "Report", 1.0); await Until(1.7); MoveTo(new Point(W * 0.55, H * 0.93), 0.8); return 4; }

    static async Task Click(MainWindow main, string name, double at, double move = 0.65)
    {
        await Until(at - move);
        var e = Target(main, name) ?? throw new InvalidOperationException($"Nothing called {name}");
        // Wide rows are clicked near their name.
        double x = e.ActualWidth > 260 ? 130 : e.ActualWidth / 2;
        MoveTo(e.TranslatePoint(new Point(x, e.ActualHeight / 2 + 2), (UIElement)main.Content), move - 0.08);
        await Until(at);
        _down = true;
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        await Until(at + 0.12);
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        _down = false;
        Notes.AppendLine(string.Create(CultureInfo.InvariantCulture, $"click {at:0.00} {_at.X:0} {_at.Y:0} {name}"));
        await Until(at + 0.2);
    }

    static FrameworkElement? Target(DependencyObject root, string name)
    {
        if (root is FrameworkElement f && AutomationProperties.GetName(f) == name) return f;
        if (root is TextBlock { Text: var text } && text == name)
            for (DependencyObject? p = root; p is not null; p = VisualTreeHelper.GetParent(p)) if (p is Button b) return b;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Target(VisualTreeHelper.GetChild(root, i), name) is { } found) return found;
        return null;
    }

    // ---------- the paused screen, on the real desktop, recorded at normal speed ----------

    public static int Desk(string file, string snake)
    {
        const int Sw = 1920, Sh = 1030;
        var game = Process.Start(new ProcessStartInfo(snake, "40 40 1180 950") { UseShellExecute = false })!;
        var pad = Process.Start("notepad.exe");
        for (int i = 0; i < 100 && pad.MainWindowHandle == IntPtr.Zero; i++) { Thread.Sleep(100); pad.Refresh(); }
        for (int i = 0; i < 100 && game.MainWindowHandle == IntPtr.Zero; i++) { Thread.Sleep(100); game.Refresh(); }
        MoveWindow(pad.MainWindowHandle, 1250, 40, 620, 950, true);
        Activate(pad.MainWindowHandle);
        Thread.Sleep(800);
        // Bigger text, the way Ctrl and + does it.
        for (int i = 0; i < 9; i++) { keybd_event(0x11, 0, 0, 0); keybd_event(0xBB, 0, 0, 0); keybd_event(0xBB, 0, 2, 0); keybd_event(0x11, 0, 2, 0); Thread.Sleep(60); }
        Type("Lab report\r\r", 10);
        Thread.Sleep(400);
        Activate(game.MainWindowHandle);
        Place(700, 1000);
        SetCursorPos(700, 1000);
        Thread.Sleep(1500);

        using var ff = Process.Start(new ProcessStartInfo("ffmpeg",
            $"-y -loglevel error -f gdigrab -framerate {Fps} -draw_mouse 0 -offset_x 0 -offset_y 0 -video_size {Sw}x{Sh} -i desktop -c:v libx264 -crf 8 -preset ultrafast -pix_fmt yuv420p \"{file}\"")
        { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
        Thread.Sleep(1500);
        // A small red mark at the edge, cut off later, ties these times to the recording.
        var mark = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Background = Brushes.Red, Left = 1900, Top = 0, Width = 20, Height = 40 };
        mark.Show();
        mark.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        Clock.Restart();
        double T() => Clock.Elapsed.TotalSeconds;
        void Pump() => mark.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        void Log(string s) => Notes.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{T():0.000} {s}"));
        void Wait(double s) { double e = T() + s; while (T() < e) { Thread.Sleep(10); } Pump(); }
        void Glide(double x, double y, double seconds)
        {
            MoveTo(new Point(x, y), seconds);
            while (T() < _moveEnd + 0.02) { Step(T()); Log($"cursor {_at.X:0.0} {_at.Y:0.0} 0"); Thread.Sleep(8); }
        }
        void Press() { Log($"click {_at.X:0} {_at.Y:0}"); mouse_event(2, 0, 0, 0, 0); Thread.Sleep(110); mouse_event(4, 0, 0, 0, 0); Log("released"); }
        Point Button(IntPtr h, string name)
        {
            for (int i = 0; i < 40; i++)
            {
                var b = AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
                if (b is not null) { var r = b.Current.BoundingRectangle; return new Point(r.X + r.Width / 2, r.Y + r.Height / 2 + 4); }
                Thread.Sleep(50);
            }
            throw new InvalidOperationException($"No button called {name}");
        }

        int code = 0;
        try
        {
            IntPtr cover = 0;
            while (T() < 60 && (cover = FindWindowW(null, "Snake is paused")) == IntPtr.Zero) Thread.Sleep(5);
            if (cover == IntPtr.Zero) throw new InvalidOperationException("The cover didn't come up");
            Log("covered");
            Wait(2.0);
            Glide(1500, 520, 0.8);
            Press();
            Wait(0.35);
            Type("Results are in. Next, the graphs.", 62);
            Log("typed");
            Wait(0.6);
            var p = Button(cover, "Ignore limit");
            Glide(p.X, p.Y, 0.85);
            Press();
            Wait(0.75);
            cover = FindWindowW(null, "Snake is paused");
            p = Button(cover, "One more minute");
            Glide(p.X, p.Y, 0.6);
            Press();
            Glide(700, 1000, 0.7);
            Wait(2.5);
            Log("end");
        }
        catch (Exception e) { File.WriteAllText(file + ".error.txt", $"{e}\n{Notes}"); code = 5; }
        ff.StandardInput.Write("q");
        ff.WaitForExit(20000);
        File.WriteAllText(file + ".txt", Notes.ToString());
        foreach (var x in new[] { game, pad }) try { x.Kill(); } catch (Exception) { }
        return code;
    }

    static void Activate(IntPtr h) { SendInput(1, new INPUT[1], 40); SetForegroundWindow(h); Thread.Sleep(200); }

    static void Type(string text, int gap)
    {
        var rng = new Random(4);
        foreach (char c in text)
        {
            bool enter = c == '\r';
            var i = new INPUT[2];
            i[0] = new INPUT { type = 1, vk = (ushort)(enter ? 13 : 0), scan = enter ? (ushort)0 : c, flags = enter ? 0u : 4u };
            i[1] = i[0]; i[1].flags |= 2;
            SendInput(2, i, 40);
            Thread.Sleep((int)(gap * (0.6 + rng.NextDouble() * 0.9)));
        }
    }
}
