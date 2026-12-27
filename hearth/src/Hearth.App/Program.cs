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
        string? render = null, tour = null, page = null, appKey = null, theme = null, date = null;
        int width = 1120, height = 900;
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (args[i])
            {
                case "--db": dbPath = Next(); break;
                case "--render": render = Next(); break;
                case "--tour": tour = Next(); break;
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

        Theme.Load(theme is null ? null : theme == "dark");
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Theme.Apply(app);
        Ui.ApplyScrollbarStyle(app);
        using var store = new Store(dbPath);

        if (render is not null)
        {
            try { return Render(app, store, dbPath, render, page, date, width, height); }
            catch (Exception e) { File.WriteAllText(render + ".error.txt", e.ToString()); return 4; }
        }
        if (tour is not null) return Tour.Run(app, new MainWindow(store, dbPath), tour);

        // One dashboard at a time: if it's already open, bring it to the front.
        using var mutex = new Mutex(true, @"Local\Hearth.Dashboard", out bool first);
        if (!first)
        {
            // Look at our own processes only: a folder window can also be called Hearth.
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

    static int Paused(string dbPath, string[] rest)
    {
        if (rest.Length < 5) return 2;
        Theme.Load();
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Theme.Apply(app);
        using var store = new Store(dbPath);
        uint.TryParse(rest[3], out uint pid);
        int.TryParse(rest[4], out int minutes);
        var w = new PausedWindow(store, rest[0], rest[1], rest[2], pid, minutes);
        app.MainWindow = w;
        w.Show();
        return app.Run();
    }

    // Draws a page to a PNG without showing a window. CI uses it to check the layout.
    static int Render(Application app, Store store, string dbPath, string path, string? page, string? date, int width, int height)
    {
        Motion.Off = true;
        var main = new MainWindow(store, dbPath);
        if (page == "paused")
        {
            var p = new PausedWindow(store, "C:\\Program Files\\Discord\\Discord.exe", "Discord", "timer", 0, 45);
            var overlay = (FrameworkElement)p.Content;
            p.Content = null;
            return Draw(overlay, path, width, height, Theme.Dark ? Theme.B("#2A2A2E") : Theme.B("#7A7F88"));
        }
        if (page is not null) main.ShowPage(page);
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
