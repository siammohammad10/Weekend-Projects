using Hearth.Core;
using static Hearth.Tracker.Win32;

namespace Hearth.Tracker;

// The icon in the notification area. Its tooltip shows today's screen time.
internal sealed unsafe class Tray(IntPtr hwnd, uint callbackMessage)
{
    IntPtr _icon;
    string _tip = "Screen time";

    NOTIFYICONDATAW Data(uint flags)
    {
        var d = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = hwnd,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = callbackMessage,
            hIcon = _icon,
        };
        var tip = _tip.Length > 127 ? _tip[..127] : _tip;
        for (int i = 0; i < tip.Length; i++) d.szTip[i] = tip[i];
        d.szTip[tip.Length] = '\0';
        return d;
    }

    public void Add()
    {
        if (_icon == IntPtr.Zero && Environment.ProcessPath is { } exe)
        {
            ExtractIconExW(exe, 0, out var large, out var small, 1);
            if (large != IntPtr.Zero && small != IntPtr.Zero) DestroyIcon(large);
            _icon = small != IntPtr.Zero ? small : large;
        }
        var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIconW(NIM_ADD, ref d);
        d.uTimeoutOrVersion = 4; // NOTIFYICON_VERSION_4
        Shell_NotifyIconW(NIM_SETVERSION, ref d);
    }

    public void SetToday(long seconds)
    {
        var tip = $"Screen time today: {Format.Duration(seconds)}";
        if (tip == _tip) return;
        _tip = tip;
        var d = Data(NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIconW(NIM_MODIFY, ref d);
    }

    // A normal Windows notification, bottom right.
    public void Notify(string title, string text)
    {
        var d = Data(NIF_INFO);
        for (int i = 0; i < Math.Min(title.Length, 63); i++) d.szInfoTitle[i] = title[i];
        for (int i = 0; i < Math.Min(text.Length, 255); i++) d.szInfo[i] = text[i];
        Shell_NotifyIconW(NIM_MODIFY, ref d);
    }

    public void Remove()
    {
        var d = Data(0);
        Shell_NotifyIconW(NIM_DELETE, ref d);
        if (_icon != IntPtr.Zero) { DestroyIcon(_icon); _icon = IntPtr.Zero; }
    }
}
