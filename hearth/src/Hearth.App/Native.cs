using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearth.Core;

namespace Hearth.App;

internal static partial class Native
{
    // ---------- app icons, through the shell, for programs and Store apps alike ----------

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr bindCtx, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr obj, int size, out BITMAP bmp);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr hdc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    static readonly Dictionary<string, ImageSource?> Icons = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? AppIcon(string appKey, int size)
    {
        var cacheKey = $"{size}|{appKey}";
        if (Icons.TryGetValue(cacheKey, out var cached)) return cached;
        ImageSource? img = null;
        try
        {
            // A Store app's ID isn't a path, so ask the Apps folder for it.
            var parse = appKey.Contains('!') && !appKey.Contains('\\') ? @"shell:AppsFolder\" + appKey : appKey;
            if (SHCreateItemFromParsingName(parse, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory) == 0)
            {
                // SIIGBF_BIGGERSIZEOK | SIIGBF_ICONONLY
                if (factory.GetImage(new SIZE { cx = size, cy = size }, 0x1 | 0x4, out var hbmp) == 0 && hbmp != IntPtr.Zero)
                {
                    img = FromHBitmap(hbmp);
                    DeleteObject(hbmp);
                }
                Marshal.ReleaseComObject(factory);
            }
        }
        catch (Exception) { img = null; }
        Icons[cacheKey] = img;
        return img;
    }

    // Copies the bitmap's pixels with their alpha, which Imaging.CreateBitmapSourceFromHBitmap would lose.
    static BitmapSource? FromHBitmap(IntPtr hbmp)
    {
        if (GetObject(hbmp, Marshal.SizeOf<BITMAP>(), out var bm) == 0) return null;
        int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
        // Ask for 32-bit rows from the top down, whatever order the bitmap keeps them in.
        var info = new BITMAPINFOHEADER { biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var bits = new byte[w * h * 4];
        var dc = GetDC(IntPtr.Zero);
        int lines = GetDIBits(dc, hbmp, 0, (uint)h, bits, ref info, 0);
        ReleaseDC(IntPtr.Zero, dc);
        if (lines != h) return null;
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, bits, w * 4);
        src.Freeze();
        return src;
    }

    // The app's icon at a size, or a rounded square with its first letter when Windows has none.
    public static FrameworkElement IconView(string appKey, string name, Category category, double size)
    {
        var img = AppIcon(appKey, (int)Math.Round(size * 2));
        if (img is not null)
            return new Image { Source = img, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        var letter = string.IsNullOrWhiteSpace(name) ? "?" : name.Trim()[..1].ToUpperInvariant();
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.24),
            Background = Theme.CategoryBrush(category),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = Ui.T(letter, size * 0.5, Theme.SemiBold, Brushes.White).With(t =>
            {
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
            }),
        };
    }

    // ---------- title bar ----------

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void StyleTitleBar(Window w)
    {
        var hwnd = new WindowInteropHelper(w).EnsureHandle();
        int dark = Theme.Dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, 4);
        // Rounded corners on Windows 11.
        int round = 2;
        DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, 4);
    }

    // ---------- closing or hiding a paused app ----------

    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr param);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

    static List<IntPtr> TopWindowsOf(HashSet<uint> pids)
    {
        var list = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var pid);
            if (pids.Contains(pid) && IsWindowVisible(h) && GetWindow(h, 4 /* GW_OWNER */) == IntPtr.Zero) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // Every running process of the same program, so all of its windows are handled together.
    static HashSet<uint> SameProgram(uint pid)
    {
        var pids = new HashSet<uint> { pid };
        try
        {
            using var p = Process.GetProcessById((int)pid);
            foreach (var other in Process.GetProcessesByName(p.ProcessName)) { pids.Add((uint)other.Id); other.Dispose(); }
        }
        catch (Exception) { }
        return pids;
    }

    // Asks the app to close, the same way clicking its X does, so it can save its work.
    public static void CloseApp(uint pid)
    {
        foreach (var h in TopWindowsOf(SameProgram(pid))) PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
    }

    public static void MinimizeApp(uint pid)
    {
        foreach (var h in TopWindowsOf(SameProgram(pid))) ShowWindow(h, 6 /* SW_MINIMIZE */);
    }

    // ---------- the .msix package ----------

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetCurrentPackageFullName(ref uint length, IntPtr buffer);

    public static bool IsPackaged
    {
        get { uint n = 0; return GetCurrentPackageFullName(ref n, IntPtr.Zero) != 15700; }
    }

    public static bool NotificationAccessAllowed()
    {
        try
        {
            return Windows.UI.Notifications.Management.UserNotificationListener.Current.GetAccessStatus()
                == Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed;
        }
        catch (Exception) { return false; }
    }

    public static async Task<bool> AskForNotificationAccess()
    {
        try
        {
            var status = await Windows.UI.Notifications.Management.UserNotificationListener.Current.RequestAccessAsync();
            if (status == Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed) return true;
        }
        catch (Exception) { }
        // If Windows didn't ask, the switch is in Settings.
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true }); } catch (Exception) { }
        return false;
    }

    // ---------- start with Windows ----------

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "Hearth";

    public static string TrackerPath => System.IO.Path.Combine(AppContext.BaseDirectory, "Hearth.Tracker.exe");

    public static void SetStartWithWindows(bool on)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) key.SetValue(RunValue, $"\"{TrackerPath}\"");
            else key.DeleteValue(RunValue, false);
        }
        catch (Exception) { }
    }

    public static void StartTrackerIfNeeded()
    {
        try
        {
            if (Process.GetProcessesByName("Hearth.Tracker").Length > 0) return;
            if (System.IO.File.Exists(TrackerPath)) Process.Start(new ProcessStartInfo(TrackerPath) { UseShellExecute = false });
        }
        catch (Exception) { }
    }
}
