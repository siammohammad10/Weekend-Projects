namespace Hearth.Core;

public enum Category
{
    Other = 0,
    Social,
    Entertainment,
    Games,
    Productivity,
    Creativity,
    Education,
    Browsing,
    Utilities,
}

public static class Categories
{
    public static string Label(Category c) => c switch
    {
        Category.Social => "Social",
        Category.Entertainment => "Entertainment",
        Category.Games => "Games",
        Category.Productivity => "Productivity",
        Category.Creativity => "Creativity",
        Category.Education => "Education",
        Category.Browsing => "Web browsing",
        Category.Utilities => "Utilities",
        _ => "Other",
    };

    // A limit on a whole category is kept under a key like an app's.
    const string Prefix = "category:";
    public static string Key(Category c) => Prefix + c;
    public static bool IsKey(string? key) => key is not null && key.StartsWith(Prefix, StringComparison.Ordinal);
    public static Category? FromKey(string? key) => IsKey(key) && Enum.TryParse<Category>(key![Prefix.Length..], out var c) ? c : null;

    // A starting guess from the program's file name. People can change any app's category in the dashboard.
    static readonly Dictionary<string, Category> ByExe = new(StringComparer.OrdinalIgnoreCase)
    {
        // Social and messaging
        ["discord"] = Category.Social, ["slack"] = Category.Social, ["teams"] = Category.Social, ["ms-teams"] = Category.Social,
        ["whatsapp"] = Category.Social, ["whatsapp.root"] = Category.Social, ["telegram"] = Category.Social,
        ["signal"] = Category.Social, ["messenger"] = Category.Social, ["zoom"] = Category.Social,
        ["skype"] = Category.Social, ["outlook"] = Category.Social, ["olk"] = Category.Social, ["thunderbird"] = Category.Social,
        // Entertainment
        ["spotify"] = Category.Entertainment, ["vlc"] = Category.Entertainment, ["netflix"] = Category.Entertainment,
        ["primevideo"] = Category.Entertainment, ["disneyplus"] = Category.Entertainment, ["applemusic"] = Category.Entertainment,
        ["appletv"] = Category.Entertainment, ["itunes"] = Category.Entertainment, ["mpc-hc64"] = Category.Entertainment,
        ["mpv"] = Category.Entertainment, ["video.ui"] = Category.Entertainment, ["microsoft.media.player"] = Category.Entertainment,
        ["obs64"] = Category.Entertainment, ["twitch"] = Category.Entertainment,
        // Games and launchers
        ["steam"] = Category.Games, ["steamwebhelper"] = Category.Games, ["epicgameslauncher"] = Category.Games,
        ["battle.net"] = Category.Games, ["riotclientux"] = Category.Games, ["leagueclient"] = Category.Games,
        ["league of legends"] = Category.Games, ["valorant"] = Category.Games, ["minecraft"] = Category.Games,
        ["javaw"] = Category.Games, ["robloxplayerbeta"] = Category.Games, ["xboxpcapp"] = Category.Games,
        ["gamebar"] = Category.Games, ["ea desktop"] = Category.Games, ["eadesktop"] = Category.Games,
        // Productivity and engineering
        ["winword"] = Category.Productivity, ["excel"] = Category.Productivity, ["powerpnt"] = Category.Productivity,
        ["onenote"] = Category.Productivity, ["notion"] = Category.Productivity, ["obsidian"] = Category.Productivity,
        ["code"] = Category.Productivity, ["devenv"] = Category.Productivity, ["rider64"] = Category.Productivity,
        ["idea64"] = Category.Productivity, ["pycharm64"] = Category.Productivity, ["clion64"] = Category.Productivity,
        ["windowsterminal"] = Category.Productivity, ["cmd"] = Category.Productivity, ["powershell"] = Category.Productivity,
        ["pwsh"] = Category.Productivity, ["notepad"] = Category.Productivity, ["notepad++"] = Category.Productivity,
        ["matlab"] = Category.Productivity, ["ltspice"] = Category.Productivity, ["xvii"] = Category.Productivity,
        ["kicad"] = Category.Productivity, ["arduino ide"] = Category.Productivity, ["arduino"] = Category.Productivity,
        ["quartus"] = Category.Productivity, ["vivado"] = Category.Productivity, ["multisim"] = Category.Productivity,
        ["acrobat"] = Category.Productivity, ["acrord32"] = Category.Productivity, ["sumatrapdf"] = Category.Productivity,
        ["claude"] = Category.Productivity, ["chatgpt"] = Category.Productivity,
        // Creativity
        ["photoshop"] = Category.Creativity, ["illustrator"] = Category.Creativity, ["afterfx"] = Category.Creativity,
        ["adobe premiere pro"] = Category.Creativity, ["lightroom"] = Category.Creativity, ["figma"] = Category.Creativity,
        ["blender"] = Category.Creativity, ["resolve"] = Category.Creativity, ["mspaint"] = Category.Creativity,
        ["clipchamp"] = Category.Creativity, ["fusion360"] = Category.Creativity, ["solidworks"] = Category.Creativity,
        ["sldworks"] = Category.Creativity, ["gimp-2.10"] = Category.Creativity, ["krita"] = Category.Creativity,
        // Education
        ["anki"] = Category.Education, ["duolingo"] = Category.Education, ["mathematica"] = Category.Education,
        ["geogebra"] = Category.Education,
        // Browsers
        ["chrome"] = Category.Browsing, ["msedge"] = Category.Browsing, ["firefox"] = Category.Browsing,
        ["brave"] = Category.Browsing, ["opera"] = Category.Browsing, ["vivaldi"] = Category.Browsing,
        ["arc"] = Category.Browsing, ["zen"] = Category.Browsing,
        // Utilities
        ["explorer"] = Category.Utilities, ["systemsettings"] = Category.Utilities, ["taskmgr"] = Category.Utilities,
        ["calculatorapp"] = Category.Utilities, ["calculator"] = Category.Utilities, ["snippingtool"] = Category.Utilities,
        ["control"] = Category.Utilities, ["mmc"] = Category.Utilities, ["regedit"] = Category.Utilities,
        ["7zfm"] = Category.Utilities, ["winrar"] = Category.Utilities,
    };

    public static Category Guess(string appKey)
    {
        if (Sites.IsSite(appKey)) return Sites.Guess(appKey);
        var stem = Apps.FileStem(appKey);
        if (ByExe.TryGetValue(stem, out var c)) return c;
        // Packaged apps: "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App" -> look at the name part.
        var lower = appKey.ToLowerInvariant();
        if (lower.Contains("spotify")) return Category.Entertainment;
        if (lower.Contains("whatsapp")) return Category.Social;
        if (lower.Contains("calculator")) return Category.Utilities;
        if (lower.Contains("xbox") || lower.Contains("minecraft")) return Category.Games;
        if (lower.Contains("netflix") || lower.Contains("disney") || lower.Contains("primevideo")) return Category.Entertainment;
        return Category.Other;
    }
}

public static class Apps
{
    // "C:\Program Files\Google\Chrome\Application\chrome.exe" -> "chrome"
    public static string FileStem(string appKey)
    {
        var s = appKey;
        int bang = s.IndexOf('!');
        if (bang >= 0) s = s[..bang];
        int slash = Math.Max(s.LastIndexOf('\\'), s.LastIndexOf('/'));
        if (slash >= 0) s = s[(slash + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s;
    }

    // "C:\...\Discord\app-1.0.9\Discord.exe" -> "C:\...\Discord\app-*\Discord.exe"
    public static string WithoutVersion(string appKey)
    {
        var parts = appKey.Split('\\');
        for (int i = 1; i < parts.Length - 1; i++)
            if (parts[i].StartsWith("app-", StringComparison.OrdinalIgnoreCase) && parts[i].Length > 4 && char.IsAsciiDigit(parts[i][4])) parts[i] = "app-*";
        return string.Join('\\', parts);
    }

    // Some programs describe themselves as "SnippingTool.exe". Show that without the ending.
    public static string DisplayName(string name)
    {
        name = name.Trim();
        return name.Length > 4 && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    // Programs that are part of Windows itself and are never paused or counted as an app.
    static readonly HashSet<string> Shell = new(StringComparer.OrdinalIgnoreCase)
    {
        "lockapp", "logonui", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "searchapp",
        "searchui", "shellhost", "textinputhost", "dwm", "csrss", "winlogon", "consent", "screenclippinghost",
        "widgets", "widgetboard", "applicationframehost",
    };

    // Windows' own questions: passwords, permissions, installers and choosing a file. Never in the way of these.
    static readonly HashSet<string> Prompts = new(StringComparer.OrdinalIgnoreCase)
    {
        "credentialuibroker", "pickerhost", "openwith", "smartscreen", "msiexec", "useraccountcontrolsettings", "sihost", "securityhealthsystray", "sechealthui",
    };

    // The same parts of Windows by their package's name, which is what the Start menu and search go by.
    static readonly string[] ShellPackages =
    [
        "Microsoft.Windows.StartMenuExperienceHost_", "Microsoft.Windows.ShellExperienceHost_", "Microsoft.Windows.Search_", "Microsoft.Windows.Cortana_",
        "MicrosoftWindows.Client.CBS_", "MicrosoftWindows.Client.Core_", "MicrosoftWindows.Client.WebExperience_", "Microsoft.LockApp_",
    ];
    static readonly string[] AllowedPackages = ["windows.immersivecontrolpanel_", "Microsoft.SecHealthUI_", "Microsoft.CredDialogHost_"];
    static bool InPackage(string appKey, string[] packages) => appKey.Contains('!') && packages.Any(p => appKey.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    public static bool IsWindowsShell(string appKey) => Shell.Contains(FileStem(appKey)) || InPackage(appKey, ShellPackages);

    // Programs that are never paused by a timer or Focus mode, so you can always fix a mistake.
    public static bool AlwaysAllowed(string appKey)
    {
        var stem = FileStem(appKey);
        return IsWindowsShell(appKey) || Prompts.Contains(stem) || InPackage(appKey, AllowedPackages)
            || stem.Equals("explorer", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("taskmgr", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("systemsettings", StringComparison.OrdinalIgnoreCase)
            || stem.StartsWith("Hearth", StringComparison.OrdinalIgnoreCase);
    }
}
