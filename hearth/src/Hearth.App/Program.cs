using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearth.Core;

namespace Hearth.App;

internal static class Program
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);

    [STAThread]
    static int Main(string[] args)
    {
        // Started by Windows to serve the widget (only happens in the .msix package).
        if (args.Contains("--widgets") || args.Contains("-Embedding"))
        {
            int code = 0;
            // COM calls into the widget arrive on other threads, so serve it from a multithreaded apartment.
            var t = new Thread(() => code = WidgetServer.Run());
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            t.Join();
            return code;
        }

        string dbPath = Store.DefaultPath();
        string? render = null, tour = null, monkey = null, page = null, appKey = null, theme = null, date = null;
        int width = 1120, height = 900;
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (args[i])
            {
                case "--db": dbPath = Next(); break;
                case "--render": render = Next(); break;
                case "--tour": tour = Next(); break;
                case "--monkey": monkey = Next(); break;
                case "--culture": CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = new CultureInfo(Next()); break;
                case "--page": page = Next(); break;
                case "--app": appKey = Next(); break;
                case "--theme": theme = Next(); break;
                case "--date": date = Next(); break;
                case "--size":
                    var parts = Next().Split('x');
                    width = int.Parse(parts[0]); height = int.Parse(parts[1]);
                    break;
                case "--paused":
                    return Paused(dbPath, args[(i + 1)..]);
            }
        }

        if (args is ["--film-desk", var video, var snake]) return Film.Desk(video, snake);
        string? film = Environment.GetEnvironmentVariable("HEARTH_FILM");
        if (film is not null) (Motion.Slow, Motion.Force) = (16, true);
        Theme.Load(theme is null ? null : theme == "dark");
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        if (film is null && render is null && tour is null && monkey is null) KeepRunning(app);
        Theme.Apply(app);
        Ui.ApplyScrollbarStyle(app);
        using var store = Store.Open(dbPath);

        if (film is not null)
        {
            Theme.Apply(app);
            return Film.Run(app, new MainWindow(store, dbPath), film, page ?? "");
        }
        if (render is not null)
        {
            try { return Render(app, store, dbPath, render, page, date, width, height); }
            catch (Exception e) { File.WriteAllText(render + ".error.txt", e.ToString()); return 4; }
        }
        if (tour is not null) return Tour.Run(app, new MainWindow(store, dbPath), tour);
        if (monkey is not null) return Monkey.Run(app, new MainWindow(store, dbPath), monkey);

        // One dashboard at a time: if it's already open, bring it to the front.
        using var mutex = new Mutex(true, @"Local\Hearth.Dashboard", out bool first);
        if (!first)
        {
            // Look at our own processes only: a folder window can also be called Hearth.
            // It shows the page we were asked for when it comes forward.
            if (page is not null) store.SetSetting("open.page", page);
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("Hearth"))
            {
                if (p.Id == Environment.ProcessId || p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle != "Hearth") continue;
                if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9 /* SW_RESTORE */);
                SetForegroundWindow(p.MainWindowHandle);
            }
            return 0;
        }

        Native.StartTrackerIfNeeded();
        var main = new MainWindow(store, dbPath);
        if (appKey is not null) main.ShowTimers(appKey);
        else if (page is not null) main.ShowPage(page);
        app.MainWindow = main;
        main.Show();
        return app.Run();
    }

    // One failed click or a busy file shouldn't close the window. Keep a note of it and carry on.
    static void KeepRunning(Application app) => app.DispatcherUnhandledException += (_, e) =>
    {
        e.Handled = true;
        Log(e.Exception);
    };

    public static void Log(Exception e)
    {
        try
        {
            var log = Path.Combine(Store.DataFolder(), "dashboard.log");
            if (File.Exists(log) && new FileInfo(log).Length > 256 * 1024) File.Delete(log);
            File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e}\n");
        }
        catch (Exception) { }
    }

    static int Paused(string dbPath, string[] rest)
    {
        if (rest.Length < 2) return 2;
        Theme.Load();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Apply(app);
        KeepRunning(app);
        using var store = Store.Open(dbPath);
        _ = new Cover(app, store, rest[0], rest[1]);
        return app.Run();
    }

    // Draws a page to a PNG without showing a window. CI uses it to check the layout.
    static int Render(Application app, Store store, string dbPath, string path, string? page, string? date, int width, int height)
    {
        Motion.Off = true;
        var main = new MainWindow(store, dbPath);
        if (page is "paused" or "paused-downtime")
        {
            var discord = new AppRow(0, "C:\\Program Files\\Discord\\Discord.exe", "Discord", Category.Social);
            return Draw((FrameworkElement)CoverWindow.View(null, IntPtr.Zero, discord,
                page == "paused" ? PauseReason.Timer : PauseReason.Downtime, page == "paused" ? "You've reached your limit on Discord." : "Discord is paused until 7:00 AM."), path, width, height, Theme.Window);
        }
        // An editor that's open on a timer with a different limit each day.
        if (page == "editor") main.ShowTimers(store.Timers().First(t => t.ByDay is not null && !Categories.IsKey(t.AppKey)).AppKey);
        else if (page is not null) main.ShowPage(page);
        if (date is not null) main.ShowDay(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture));
        var content = (FrameworkElement)main.Content;
        main.Content = null;
        return Draw(content, path, width, height, Theme.Window);
    }

    static int Draw(FrameworkElement? element, string path, int width, int height, Brush background)
    {
        if (element is null) return 3;
        var host = new System.Windows.Controls.Border { Background = background, Child = element, Width = width, Height = height };
        host.Measure(new Size(width, height));
        host.Arrange(new Rect(0, 0, width, height));
        host.UpdateLayout();
        // A second pass lets size-dependent bars settle.
        host.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        host.UpdateLayout();
        var bmp = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(path);
        enc.Save(f);
        return 0;
    }
}
