namespace ScreenTime.Core;

// Websites are counted like apps, with keys such as "site:youtube.com". The browser extension
// tells the tracker which site is in the active tab.
public static class Sites
{
    public const string Prefix = "site:";

    public static bool IsSite(string? key) => key is not null && key.StartsWith(Prefix, StringComparison.Ordinal);
    public static string Key(string site) => Prefix + site;
    public static string Name(string key) => IsSite(key) ? key[Prefix.Length..] : key;

    // Second-level names under which people register sites, so "bbc.co.uk" stays whole.
    static readonly HashSet<string> SecondLevel = new(StringComparer.OrdinalIgnoreCase)
    {
        "co.uk", "org.uk", "ac.uk", "gov.uk", "com.au", "net.au", "org.au", "edu.au", "co.jp", "ne.jp", "or.jp",
        "co.in", "net.in", "org.in", "ac.in", "com.bd", "edu.bd", "gov.bd", "net.bd", "org.bd", "com.br", "com.mx",
        "co.nz", "co.za", "com.cn", "com.tw", "com.hk", "com.sg", "co.kr", "com.tr", "com.pk", "com.ng",
    };

    // https://www.youtube.com/watch?v=x -> youtube.com; m.facebook.com -> facebook.com; not a web page -> null.
    public static string? SiteOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        var host = uri.Host.ToLowerInvariant().TrimEnd('.');
        if (host.Length == 0) return null;
        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6) return host;
        var parts = host.Split('.');
        if (parts.Length <= 2) return host;
        var lastTwo = parts[^2] + "." + parts[^1];
        return SecondLevel.Contains(lastTwo) ? parts[^3] + "." + lastTwo : lastTwo;
    }

    static readonly Dictionary<string, Category> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["youtube.com"] = Category.Entertainment, ["netflix.com"] = Category.Entertainment, ["twitch.tv"] = Category.Entertainment,
        ["primevideo.com"] = Category.Entertainment, ["disneyplus.com"] = Category.Entertainment, ["hulu.com"] = Category.Entertainment,
        ["max.com"] = Category.Entertainment, ["spotify.com"] = Category.Entertainment, ["soundcloud.com"] = Category.Entertainment,
        ["crunchyroll.com"] = Category.Entertainment, ["9gag.com"] = Category.Entertainment,
        ["facebook.com"] = Category.Social, ["instagram.com"] = Category.Social, ["x.com"] = Category.Social,
        ["twitter.com"] = Category.Social, ["reddit.com"] = Category.Social, ["tiktok.com"] = Category.Social,
        ["linkedin.com"] = Category.Social, ["discord.com"] = Category.Social, ["whatsapp.com"] = Category.Social,
        ["messenger.com"] = Category.Social, ["snapchat.com"] = Category.Social, ["pinterest.com"] = Category.Social,
        ["threads.net"] = Category.Social, ["bsky.app"] = Category.Social, ["mail.google.com"] = Category.Social,
        ["outlook.com"] = Category.Social, ["outlook.live.com"] = Category.Social,
        ["github.com"] = Category.Productivity, ["gitlab.com"] = Category.Productivity, ["stackoverflow.com"] = Category.Productivity,
        ["notion.so"] = Category.Productivity, ["figma.com"] = Category.Creativity, ["canva.com"] = Category.Creativity,
        ["office.com"] = Category.Productivity, ["google.com"] = Category.Browsing, ["bing.com"] = Category.Browsing,
        ["claude.ai"] = Category.Productivity, ["chatgpt.com"] = Category.Productivity, ["overleaf.com"] = Category.Productivity,
        ["wikipedia.org"] = Category.Education, ["khanacademy.org"] = Category.Education, ["coursera.org"] = Category.Education,
        ["edx.org"] = Category.Education, ["udemy.com"] = Category.Education, ["duolingo.com"] = Category.Education,
        ["chegg.com"] = Category.Education, ["quizlet.com"] = Category.Education, ["instructure.com"] = Category.Education,
        ["ttu.edu"] = Category.Education, ["mathworks.com"] = Category.Education, ["wolframalpha.com"] = Category.Education,
        ["steampowered.com"] = Category.Games, ["epicgames.com"] = Category.Games, ["roblox.com"] = Category.Games,
        ["chess.com"] = Category.Games, ["lichess.org"] = Category.Games,
    };

    public static Category Guess(string key)
    {
        var site = Name(key);
        if (Known.TryGetValue(site, out var c)) return c;
        if (site.EndsWith(".edu", StringComparison.OrdinalIgnoreCase)) return Category.Education;
        return Category.Browsing;
    }
}
