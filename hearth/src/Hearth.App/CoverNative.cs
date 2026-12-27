using System.Runtime.InteropServices;
using Hearth.Tracker;

namespace Hearth.App;

// The window functions the paused screen needs: finding an app's windows, and staying exactly on top of one.
internal static class CoverNative
{
    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr param);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint SendInput(uint count, [In] INPUT[] inputs, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out Win32.RECT value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // Big enough for the mouse variant of INPUT, the largest one, on 64-bit Windows.
    [StructLayout(LayoutKind.Sequential, Size = 40)]
    struct INPUT { public uint type; }

    const int GWL_EXSTYLE = -20;
    const long WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
    const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    static readonly IntPtr HWND_TOP = 0, HWND_TOPMOST = -1, HWND_NOTOPMOST = -2;

    static long ExStyle(IntPtr h) => (long)GetWindowLongPtr(h, GWL_EXSTYLE);
    static bool IsTopmost(IntPtr h) => (ExStyle(h) & WS_EX_TOPMOST) != 0;

    // The app's windows a person can see. Its hidden helpers, tooltips and tool windows aren't among them.
    public static List<IntPtr> VisibleWindows(string appKey)
    {
        var list = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            long ex = ExStyle(h);
            if ((ex & WS_EX_TRANSPARENT) != 0 || ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0)) return true;
            // Hidden by Windows itself, such as on another desktop or a suspended Store app.
            if (DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, out int cloaked, 4) == 0 && cloaked != 0) return true;
            var r = Bounds(h);
            if (r.Right - r.Left < 100 || r.Bottom - r.Top < 60) return true;
            if (Foreground.ForWindow(h) is { } app && string.Equals(app.Key, appKey, StringComparison.OrdinalIgnoreCase)) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // What you see of a window, without the invisible border Windows puts around it.
    public static Win32.RECT Bounds(IntPtr h)
    {
        if (DwmGetWindowAttribute(h, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out Win32.RECT r, 16) != 0) Win32.GetWindowRect(h, out r);
        if (!IsZoomed(h)) return r;
        var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfoW(Win32.MonitorFromWindow(h, 2), ref info)) return r;
        var m = info.rcMonitor;
        return new Win32.RECT { Left = Math.Max(r.Left, m.Left), Top = Math.Max(r.Top, m.Top), Right = Math.Min(r.Right, m.Right), Bottom = Math.Min(r.Bottom, m.Bottom) };
    }

    public static bool StillVisible(IntPtr h) => IsWindowVisible(h) && !IsIconic(h);

    // Keeps the cover out of Alt+Tab and gives it the same corners as the window below it.
    public static void Style(IntPtr cover, IntPtr target)
    {
        SetWindowLongPtr(cover, GWL_EXSTYLE, (IntPtr)(ExStyle(cover) | WS_EX_TOOLWINDOW));
        int corners = IsZoomed(target) ? 1 /* square */ : 2 /* round */;
        DwmSetWindowAttribute(cover, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref corners, 4);
    }

    public static void Move(IntPtr cover, Win32.RECT r) =>
        SetWindowPos(cover, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, SWP_NOACTIVATE | SWP_NOOWNERZORDER | 0x4 /* SWP_NOZORDER */);

    // In front of everything while its app is in front; otherwise just above its own window,
    // so other apps can sit on top of both.
    public static void Stack(IntPtr cover, IntPtr target, bool appInFront)
    {
        const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        if (appInFront || IsTopmost(target))
        {
            if (!IsTopmost(cover)) SetWindowPos(cover, HWND_TOPMOST, 0, 0, 0, 0, flags);
            return;
        }
        if (IsTopmost(cover)) SetWindowPos(cover, HWND_NOTOPMOST, 0, 0, 0, 0, flags);
        var above = GetWindow(target, 3 /* GW_HWNDPREV */);
        if (above == cover) return;
        SetWindowPos(cover, above == IntPtr.Zero || IsTopmost(above) ? HWND_TOP : above, 0, 0, 0, 0, flags);
    }

    // Windows only lets the program that got the last input take the focus, so send an empty mouse event first.
    public static void Focus(IntPtr hwnd)
    {
        SendInput(1, [new INPUT()], Marshal.SizeOf<INPUT>());
        SetForegroundWindow(hwnd);
    }

    const uint GW_OWNER = 4;

    // Asks the app to close, the same way clicking its X does, so it can save its work.
    public static void Close(IEnumerable<IntPtr> windows)
    {
        foreach (var h in windows) if (GetWindow(h, GW_OWNER) == IntPtr.Zero) PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Minimize(IEnumerable<IntPtr> windows)
    {
        foreach (var h in windows) if (GetWindow(h, GW_OWNER) == IntPtr.Zero) ShowWindow(h, 6 /* SW_MINIMIZE */);
    }
}
