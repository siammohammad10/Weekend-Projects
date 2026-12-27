using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hearth.Core;

// An app or game found on this PC. A game is known by its folder, because it can be made of several programs
// (a launcher, then the game itself); anything else by its program or Store ID.
public sealed record InstalledApp(string Name, string From, bool Game, string? Key = null, string? Folder = null, string? Icon = null);

// A folder whose programs all count as one app.
public sealed record AppFolder(string Folder, string Key, string Name)
{
    public bool Has(string path) => path.Length > Folder.Length + 1 && path[Folder.Length] == '\\' && path.StartsWith(Folder, StringComparison.OrdinalIgnoreCase);
}

// Reads the small files game stores keep about what's installed. Finding those files is the dashboard's job.
public static class GameFiles
{
    public static string Clean(string folder) => folder.Trim().Replace('/', '\\').TrimEnd('\\');

    static IEnumerable<string> Values(string text, string name) =>
        Regex.Matches(text, $"\"{Regex.Escape(name)}\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase)
            .Select(m => Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1"));

    // Steam's libraryfolders.vdf: every drive that has games.
    public static List<string> SteamLibraries(string vdf) => Values(vdf, "path").Select(Clean).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // Steam's appmanifest_730.acf: a game's name and its folder under steamapps\common.
    public static (string Name, string Folder)? SteamGame(string acf)
    {
        var name = Values(acf, "name").FirstOrDefault();
        var folder = Values(acf, "installdir").FirstOrDefault();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(folder)) return null;
        // Parts of Steam itself that are installed like games.
        if (Regex.IsMatch(name, @"^(Steamworks|Proton |Steam Linux Runtime|SteamVR$)", RegexOptions.IgnoreCase)) return null;
        return (name.Trim(), folder);
    }

    // Epic's *.item files. Add-ons are listed too, so skip what belongs to another game.
    public static InstalledApp? EpicGame(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            string Text(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            string name = Text("DisplayName"), folder = Clean(Text("InstallLocation")), exe = Text("LaunchExecutable"), main = Text("MainGameAppName");
            if (name.Length == 0 || folder.Length == 0 || (main.Length > 0 && main != Text("AppName"))) return null;
            if (r.TryGetProperty("AppCategories", out var c) && c.ValueKind == JsonValueKind.Array && !c.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "games")) return null;
            return new InstalledApp(name.Trim(), "Epic Games", true, Folder: folder, Icon: exe.Length > 0 ? folder + "\\" + Clean(exe) : null);
        }
        catch (JsonException) { return null; }
    }

    // Riot's valorant.live.product_settings.yaml.
    public static string? RiotFolder(string yaml)
    {
        var m = Regex.Match(yaml, "^\\s*product_install_full_path:\\s*\"?([^\"\\r\\n]+)\"?", RegexOptions.Multiline);
        return m.Success ? Clean(m.Groups[1].Value) : null;
    }

    static readonly Regex Helper = new("unins|crash|redist|dxsetup|dotnet|setup|install|anticheat|battleye|beservice|helper|report|prereq|cefprocess|benchmark|dedicated|config|bootstrap|updater|launcher", RegexOptions.IgnoreCase);
    static string Letters(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    // Which program in a game's folder is the game: one named like it, or else the biggest that isn't an obvious helper.
    public static string? MainProgram(IEnumerable<(string Path, long Size)> programs, string name)
    {
        var all = programs.ToList();
        var likely = all.Where(p => !Helper.IsMatch(Apps.FileStem(p.Path))).ToList();
        var wanted = Letters(name);
        return likely.Where(p => Letters(Apps.FileStem(p.Path)) == wanted).OrderByDescending(p => p.Size).Select(p => p.Path).FirstOrDefault()
            ?? (likely.Count > 0 ? likely : all).OrderByDescending(p => p.Size).Select(p => p.Path).FirstOrDefault();
    }
}
