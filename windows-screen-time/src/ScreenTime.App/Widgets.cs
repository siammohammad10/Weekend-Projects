using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;
using ScreenTime.Core;

namespace ScreenTime.App;

// The Windows 11 widget (Win + W). Windows starts ScreenTime.exe through COM when a widget is added
// or shown, and this class answers. It only works in the installed package (the .msix), because
// Windows finds widget providers through the package's manifest.
[ComVisible(true)]
[ComDefaultInterface(typeof(IWidgetProvider))]
[Guid(WidgetProvider.ClassId)]
public sealed class WidgetProvider : IWidgetProvider, IWidgetProvider2
{
    public const string ClassId = "5E0A6B8C-1D43-4B7A-9F2E-3C8D7A41B6E9";
    public const string Definition = "ScreenTimeToday";

    static readonly Dictionary<string, (WidgetSize Size, bool Active)> Widgets = [];
    static readonly object Gate = new();
    static Timer? _timer;
    public static readonly ManualResetEvent Empty = new(false);

    public WidgetProvider()
    {
        // Widgets added before this process started are still there; pick them up.
        try
        {
            foreach (var info in WidgetManager.GetDefault().GetWidgetInfos())
            {
                var ctx = info.WidgetContext;
                lock (Gate) Widgets[ctx.Id] = (ctx.Size, ctx.IsActive);
            }
        }
        catch (Exception) { }
        _timer ??= new Timer(_ => UpdateAll(), null, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));
    }

    public void CreateWidget(WidgetContext ctx)
    {
        lock (Gate) Widgets[ctx.Id] = (ctx.Size, true);
        Empty.Reset();
        Update(ctx.Id, ctx.Size);
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        lock (Gate)
        {
            Widgets.Remove(widgetId);
            if (Widgets.Count == 0) Empty.Set();
        }
    }

    public void OnActionInvoked(WidgetActionInvokedArgs args)
    {
        if (args.Verb == "open")
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false }); }
            catch (Exception) { }
        }
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs args)
    {
        var ctx = args.WidgetContext;
        lock (Gate) Widgets[ctx.Id] = (ctx.Size, ctx.IsActive);
        Update(ctx.Id, ctx.Size);
    }

    public void Activate(WidgetContext ctx)
    {
        lock (Gate) Widgets[ctx.Id] = (ctx.Size, true);
        Update(ctx.Id, ctx.Size);
    }

    public void Deactivate(string widgetId)
    {
        lock (Gate) if (Widgets.TryGetValue(widgetId, out var w)) Widgets[widgetId] = (w.Size, false);
    }

    public void OnCustomizationRequested(WidgetCustomizationRequestedArgs args) { }

    static void UpdateAll()
    {
        List<(string Id, WidgetSize Size)> list;
        lock (Gate) list = Widgets.Where(w => w.Value.Active).Select(w => (w.Key, w.Value.Size)).ToList();
        foreach (var (id, size) in list) Update(id, size);
    }

    static void Update(string id, WidgetSize size)
    {
        try
        {
            var options = new WidgetUpdateRequestOptions(id)
            {
                Template = WidgetCards.Template(size),
                Data = WidgetCards.Data(size),
            };
            WidgetManager.GetDefault().UpdateWidget(options);
        }
        catch (Exception) { }
    }
}

// The Adaptive Cards the widget shows, and the numbers that fill them.
public static class WidgetCards
{
    public static string Data(WidgetSize size)
    {
        using var store = new Store(Store.DefaultPath());
        var today = store.Today();
        var day = store.Day(today);
        var avg = store.DailyAverage(today);
        int count = size switch { WidgetSize.Small => 0, WidgetSize.Medium => 3, _ => 5 };
        long max = day.Apps.Count > 0 ? day.Apps[0].Seconds : 1;
        var apps = new JsonArray();
        foreach (var a in day.Apps.Take(count))
            apps.Add(new JsonObject
            {
                ["name"] = a.App.Name,
                ["time"] = Format.Duration(a.Seconds),
                ["share"] = Math.Max(1, (int)Math.Round(100.0 * a.Seconds / max)),
                ["rest"] = Math.Max(1, 100 - (int)Math.Round(100.0 * a.Seconds / max)),
            });
        var timers = new JsonArray();
        if (size == WidgetSize.Large)
        {
            foreach (var t in store.Timers())
            {
                long left = t.MinutesPerDay * 60L - store.UsedSeconds(t.AppKey, today);
                if (left > 15 * 60) continue;
                var name = store.FindApp(t.AppKey)?.Name ?? Sites.Name(t.AppKey);
                timers.Add(new JsonObject { ["text"] = left <= 0 ? $"{name} is paused for today" : $"{name}: {Format.Duration(left)} left" });
            }
        }
        string compare = avg > 0 && day.TotalSeconds > 0
            ? $"{(day.TotalSeconds >= avg ? "↑" : "↓")} {Math.Abs((day.TotalSeconds - avg) / (double)avg):P0} vs. your average"
            : "Today";
        var data = new JsonObject
        {
            ["total"] = Format.Duration(day.TotalSeconds),
            ["compare"] = compare,
            ["apps"] = apps,
            ["hasApps"] = apps.Count > 0,
            ["timers"] = timers,
            ["hasTimers"] = timers.Count > 0,
            ["unlocks"] = $"{day.Unlocks} unlock{(day.Unlocks == 1 ? "" : "s")}",
        };
        return data.ToJsonString();
    }

    public static string Template(WidgetSize size)
    {
        var body = new JsonArray
        {
            new JsonObject { ["type"] = "TextBlock", ["text"] = "Screen time", ["size"] = "small", ["isSubtle"] = true, ["weight"] = "bolder" },
            new JsonObject { ["type"] = "TextBlock", ["text"] = "${total}", ["size"] = size == WidgetSize.Small ? "extraLarge" : "extraLarge", ["weight"] = "bolder", ["spacing"] = "none" },
            new JsonObject { ["type"] = "TextBlock", ["text"] = "${compare}", ["size"] = "small", ["isSubtle"] = true, ["spacing"] = "none", ["wrap"] = true },
        };
        if (size != WidgetSize.Small)
        {
            body.Add(new JsonObject
            {
                ["type"] = "Container",
                ["spacing"] = "medium",
                ["$when"] = "${hasApps}",
                ["items"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["type"] = "Container",
                        ["$data"] = "${apps}",
                        ["spacing"] = "small",
                        ["items"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["type"] = "ColumnSet",
                                ["columns"] = new JsonArray
                                {
                                    new JsonObject { ["type"] = "Column", ["width"] = "stretch", ["items"] = new JsonArray { new JsonObject { ["type"] = "TextBlock", ["text"] = "${name}", ["size"] = "small", ["weight"] = "bolder" } } },
                                    new JsonObject { ["type"] = "Column", ["width"] = "auto", ["items"] = new JsonArray { new JsonObject { ["type"] = "TextBlock", ["text"] = "${time}", ["size"] = "small", ["isSubtle"] = true } } },
                                },
                            },
                            new JsonObject
                            {
                                ["type"] = "ColumnSet",
                                ["spacing"] = "none",
                                ["columns"] = new JsonArray
                                {
                                    new JsonObject { ["type"] = "Column", ["width"] = "${share}", ["style"] = "accent", ["minHeight"] = "4px", ["items"] = new JsonArray() },
                                    new JsonObject { ["type"] = "Column", ["width"] = "${rest}", ["items"] = new JsonArray() },
                                },
                            },
                        },
                    },
                },
            });
            body.Add(new JsonObject { ["type"] = "TextBlock", ["text"] = "Apps you use show up here.", ["size"] = "small", ["isSubtle"] = true, ["$when"] = "${!hasApps}", ["wrap"] = true });
        }
        if (size == WidgetSize.Large)
        {
            body.Add(new JsonObject { ["type"] = "TextBlock", ["text"] = "${unlocks}", ["size"] = "small", ["isSubtle"] = true, ["spacing"] = "medium" });
            body.Add(new JsonObject
            {
                ["type"] = "Container",
                ["$when"] = "${hasTimers}",
                ["spacing"] = "small",
                ["items"] = new JsonArray { new JsonObject { ["type"] = "TextBlock", ["$data"] = "${timers}", ["text"] = "${text}", ["size"] = "small", ["wrap"] = true, ["color"] = "attention" } },
            });
        }
        var card = new JsonObject
        {
            ["type"] = "AdaptiveCard",
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["version"] = "1.5",
            ["body"] = body,
            ["selectAction"] = new JsonObject { ["type"] = "Action.Execute", ["verb"] = "open" },
        };
        return card.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }
}

// Lets Windows create WidgetProvider objects in this process through COM.
internal static class WidgetServer
{
    [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IClassFactory
    {
        [PreserveSig] int CreateInstance(IntPtr outer, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
    }

    [ComVisible(true)]
    sealed class Factory : IClassFactory
    {
        public int CreateInstance(IntPtr outer, ref Guid riid, out IntPtr ppv)
        {
            ppv = IntPtr.Zero;
            if (outer != IntPtr.Zero) return unchecked((int)0x80040110); // CLASS_E_NOAGGREGATION
            if (riid == typeof(WidgetProvider).GUID || riid == new Guid("00000000-0000-0000-C000-000000000046"))
            {
                ppv = WinRT.MarshalInspectable<IWidgetProvider>.FromManaged(new WidgetProvider());
                return 0;
            }
            return unchecked((int)0x80004002); // E_NOINTERFACE
        }

        public int LockServer(bool fLock) => 0;
    }

    [DllImport("ole32.dll")]
    static extern int CoRegisterClassObject(ref Guid clsid, [MarshalAs(UnmanagedType.IUnknown)] object factory, uint context, uint flags, out uint cookie);
    [DllImport("ole32.dll")]
    static extern int CoRevokeClassObject(uint cookie);

    // Runs until the last widget is removed, or for ten minutes with none shown.
    public static int Run()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        var clsid = typeof(WidgetProvider).GUID;
        int hr = CoRegisterClassObject(ref clsid, new Factory(), 0x4 /* CLSCTX_LOCAL_SERVER */, 0x1 /* REGCLS_MULTIPLEUSE */, out uint cookie);
        if (hr != 0) return hr;
        WidgetProvider.Empty.WaitOne(TimeSpan.FromHours(12));
        CoRevokeClassObject(cookie);
        return 0;
    }
}
