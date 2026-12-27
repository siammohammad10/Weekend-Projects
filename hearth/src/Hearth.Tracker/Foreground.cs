using System.Diagnostics;
using System.Runtime.InteropServices;
using Hearth.Core;
using static Hearth.Tracker.Win32;

namespace Hearth.Tracker;

internal sealed record ForegroundApp(string Key, string Name, uint Pid, string Path);

// Works out which app is in front: the program's path (or a Store app's ID) and a friendly name.
internal static unsafe class Foreground
{
    sealed record Cached(string Path, string Key, string Name, long At);
    static readonly Dictionary<uint, Cached> ByPid = [];
    static readonly Dictionary<string, string> NameByPath = new(StringComparer.OrdinalIgnoreCase);

    // The games you added, from the database.
    public static IReadOnlyList<AppFolder> Folders { get; set; } = [];

    public static ForegroundApp? Current(out IntPtr hwnd)
    {
        hwnd = GetForegroundWindow();
        return ForWindow(hwnd);
    }

    public static ForegroundApp? ForWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        var cls = ClassName(hwnd);
        // The desktop and the taskbar aren't apps.
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return null;

        GetWindowThreadProcessId(hwnd, out uint pid);
        var app = ForPid(pid);
        if (app is null) return null;

        // Store apps run inside ApplicationFrameHost; the real app is one of its child windows.
        if (Apps.FileStem(app.Path).Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            uint child = HostedPid(hwnd, pid);
            if (child == 0) return null;
            app = ForPid(child);
            if (app is null) return null;
        }
        if (Apps.IsWindowsShell(app.Key) || Apps.IsWindowsShell(app.Path)) return null;
        foreach (var f in Folders) if (f.Has(app.Path)) return app with { Key = f.Key, Name = f.Name };
        return app;
    }

    public static bool IsFullscreen(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return false;
        var mon = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!GetMonitorInfoW(mon, ref info)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    static string ClassName(IntPtr hwnd)
    {
        char* buf = stackalloc char[256];
        int n = GetClassNameW(hwnd, buf, 256);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    static ForegroundApp? ForPid(uint pid)
    {
        long now = Environment.TickCount64;
        if (ByPid.TryGetValue(pid, out var c) && now - c.At < 60_000) return new ForegroundApp(c.Key, c.Name, pid, c.Path);

        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            char* buf = stackalloc char[1024];
            uint size = 1024;
            if (!QueryFullProcessImageNameW(h, 0, buf, ref size)) return null;
            var path = new string(buf, 0, (int)size);

            string key = path;
            uint len = 512;
            char* aumid = stackalloc char[512];
            if (GetApplicationUserModelId(h, ref len, aumid) == 0 && len > 1) key = new string(aumid, 0, (int)len - 1);

            var name = FriendlyName(path);
            if (ByPid.Count > 500) ByPid.Clear();
            ByPid[pid] = new Cached(path, key, name, now);
            return new ForegroundApp(key, name, pid, path);
        }
        finally { CloseHandle(h); }
    }

    static string FriendlyName(string path)
    {
        if (NameByPath.TryGetValue(path, out var n)) return n;
        string name = Apps.FileStem(path);
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            if (!string.IsNullOrWhiteSpace(v.FileDescription)) name = v.FileDescription!.Trim();
            else if (!string.IsNullOrWhiteSpace(v.ProductName)) name = v.ProductName!.Trim();
        }
        catch (Exception) { }
        NameByPath[path] = name;
        return name;
    }

    // ---------- Store apps ----------
    static uint _hostPid, _foundPid;

    static uint HostedPid(IntPtr frame, uint hostPid)
    {
        _hostPid = hostPid;
        _foundPid = 0;
        EnumChildWindows(frame, &EnumChild, IntPtr.Zero);
        return _foundPid;
    }

    [UnmanagedCallersOnly]
    static int EnumChild(IntPtr hwnd, IntPtr param)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != _hostPid && pid != 0) { _foundPid = pid; return 0; }
        return 1;
    }
}
