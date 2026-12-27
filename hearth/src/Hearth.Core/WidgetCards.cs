using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hearth.Core;

public enum WidgetCardSize { Small, Medium, Large }

// The Adaptive Cards the widget shows, and the numbers that fill them.
public static class WidgetCards
{
    static JsonArray Arr(params JsonNode?[] items) => new(items);

    public static string Data(WidgetCardSize size)
    {
        using var store = new Store(Store.DefaultPath());
        return Data(store, size);
    }

    public static string Data(Store store, WidgetCardSize size)
    {
        var today = store.Today();
        var day = store.Day(today);
        var avg = store.DailyAverage(today);
        int count = size switch { WidgetCardSize.Small => 0, WidgetCardSize.Medium => 3, _ => 5 };
        long max = day.Apps.Count > 0 ? day.Apps[0].Seconds : 1;
        var apps = Arr();
        foreach (var a in day.Apps.Take(count))
            apps.Add((JsonNode)new JsonObject
            {
                ["name"] = a.App.Name,
                ["time"] = Format.Duration(a.Seconds),
                ["share"] = Math.Max(1, (int)Math.Round(100.0 * a.Seconds / max)),
                ["rest"] = Math.Max(1, 100 - (int)Math.Round(100.0 * a.Seconds / max)),
            });
        var timers = Arr();
        if (size == WidgetCardSize.Large)
        {
            foreach (var t in store.Timers())
            {
                long left = t.MinutesPerDay * 60L - store.UsedSeconds(t.AppKey, today);
                if (left > 15 * 60 || t.IsIgnored(DateTimeOffset.UtcNow)) continue;
                var name = store.FindApp(t.AppKey)?.Name ?? Sites.Name(t.AppKey);
                timers.Add((JsonNode)new JsonObject { ["text"] = left <= 0 ? $"{name} is paused for today" : $"{name}: {Format.Duration(left)} left" });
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

    public static string Template(WidgetCardSize size)
    {
        var body = Arr(
            new JsonObject { ["type"] = "TextBlock", ["text"] = "Screen time", ["size"] = "small", ["isSubtle"] = true, ["weight"] = "bolder" },
            new JsonObject { ["type"] = "TextBlock", ["text"] = "${total}", ["size"] = size == WidgetCardSize.Small ? "extraLarge" : "extraLarge", ["weight"] = "bolder", ["spacing"] = "none" },
            new JsonObject { ["type"] = "TextBlock", ["text"] = "${compare}", ["size"] = "small", ["isSubtle"] = true, ["spacing"] = "none", ["wrap"] = true });
        if (size != WidgetCardSize.Small)
        {
            body.Add((JsonNode)new JsonObject
            {
                ["type"] = "Container",
                ["spacing"] = "medium",
                ["$when"] = "${hasApps}",
                ["items"] = Arr(
                    new JsonObject
                    {
                        ["type"] = "Container",
                        ["$data"] = "${apps}",
                        ["spacing"] = "small",
                        ["items"] = Arr(
                            new JsonObject
                            {
                                ["type"] = "ColumnSet",
                                ["columns"] = Arr(
                                    new JsonObject { ["type"] = "Column", ["width"] = "stretch", ["items"] = Arr( new JsonObject { ["type"] = "TextBlock", ["text"] = "${name}", ["size"] = "small", ["weight"] = "bolder" }) },
                                    new JsonObject { ["type"] = "Column", ["width"] = "auto", ["items"] = Arr( new JsonObject { ["type"] = "TextBlock", ["text"] = "${time}", ["size"] = "small", ["isSubtle"] = true }) }),
                            },
                            new JsonObject
                            {
                                ["type"] = "ColumnSet",
                                ["spacing"] = "none",
                                ["columns"] = Arr(
                                    new JsonObject { ["type"] = "Column", ["width"] = "${share}", ["style"] = "accent", ["minHeight"] = "4px", ["items"] = Arr() },
                                    new JsonObject { ["type"] = "Column", ["width"] = "${rest}", ["items"] = Arr() }),
                            }),
                    }),
            });
            body.Add((JsonNode)new JsonObject { ["type"] = "TextBlock", ["text"] = "Apps you use show up here.", ["size"] = "small", ["isSubtle"] = true, ["$when"] = "${!hasApps}", ["wrap"] = true });
        }
        if (size == WidgetCardSize.Large)
        {
            body.Add((JsonNode)new JsonObject { ["type"] = "TextBlock", ["text"] = "${unlocks}", ["size"] = "small", ["isSubtle"] = true, ["spacing"] = "medium" });
            body.Add((JsonNode)new JsonObject
            {
                ["type"] = "Container",
                ["$when"] = "${hasTimers}",
                ["spacing"] = "small",
                ["items"] = Arr( new JsonObject { ["type"] = "TextBlock", ["$data"] = "${timers}", ["text"] = "${text}", ["size"] = "small", ["wrap"] = true, ["color"] = "attention" }),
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

