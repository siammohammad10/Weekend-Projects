using System.IO;
using System.Threading;
using System.Windows.Threading;
using Hearth.Core;
using Microsoft.Win32;

namespace Hearth.App;

// Finds the apps and games on this PC, so one can have a limit before it's ever been counted: everything in the
// Start menu, and the games Steam, Epic, Riot, GOG, Ubisoft, EA, Roblox and Minecraft have installed.
// It only looks when you open the list, and keeps nothing.
internal static class Installed
{
    public static void FindAsync(Dispatcher dispatcher, Action<List<InstalledApp>> done)
    {
        var t = new Thread(() =>
        {
            List<InstalledApp> found = [];
            try { found = Find(); }
            catch (Exception e) { Program.Log(e); }
            dispatcher.BeginInvoke(() => done(found));
        }) { IsBackground = true };
        // The Start menu's list comes from the shell, which wants this kind of thread.
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public static List<InstalledApp> Find()
    {
        var games = new List<InstalledApp>();
        foreach (var source in new Func<IEnumerable<InstalledApp>>[] { Steam, Epic, Riot, Gog, Ubisoft, Ea, Others })
        {
            // One store's odd file shouldn't hide the others.
            try { games.AddRange(source().Where(g => g.Folder is { Length: > 3 } f && Directory.Exists(f))); }
            catch (Exception e) { Program.Log(e); }
        }
        games = games.DistinctBy(g => g.Folder, StringComparer.OrdinalIgnoreCase).ToList();

        List<InstalledApp> apps = [];
        try { apps = StartMenu(); }
        catch (Exception e) { Program.Log(e); }
        // A game's own shortcut would only repeat it.
        var names = new HashSet<string>(games.Select(g => g.Name), StringComparer.OrdinalIgnoreCase);
        var folders = games.Select(g => new AppFolder(g.Folder!, "", "")).ToList();
        apps = apps.Where(a => !names.Contains(a.Name) && !folders.Any(f => f.Has(a.Key!)) && !Apps.AlwaysAllowed(a.Key!))
            .DistinctBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToList();
        return games.Concat(apps).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // The key an app is kept under. For a game that means finding its program, which can take a moment, so it's done when you pick it.
    public static string KeyOf(InstalledApp a)
    {
        if (a.Key is not null) return a.Key;
        var folder = a.Folder!;
        var look = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true };
        string? exe = null;
        try { exe = GameFiles.MainProgram(new DirectoryInfo(folder).EnumerateFiles("*.exe", look).Select(f => (f.FullName, f.Length)), a.Name); }
        catch (Exception e) { Program.Log(e); }
        return exe ?? $@"{folder}\{Path.GetFileName(folder)}.exe";
    }

    // ---------- the Start menu ----------

    static List<InstalledApp> StartMenu()
    {
        var list = new List<InstalledApp>();
        var type = Type.GetTypeFromProgID("Shell.Application");
        if (type is null) return list;
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic? folder = shell.NameSpace("shell:AppsFolder");
        if (folder is null) return list;
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        var xbox = XboxGames();
        foreach (dynamic item in folder.Items())
        {
            try
            {
                string name = item.Name, id = item.Path;
                var target = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                if (string.IsNullOrWhiteSpace(target))
                {
                    // A Store app, or an Xbox game.
                    if (id.Contains('!') && !id.Contains('\\')) list.Add(new InstalledApp(name, xbox.Contains(name) ? "Xbox" : "Microsoft Store or Windows", xbox.Contains(name), id));
                    continue;
                }
                if (target.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                var stem = Path.GetFileNameWithoutExtension(target).ToLowerInvariant();
                // Discord and others start through an updater; the app itself is in the newest "app-" folder beside it.
                if (stem == "update") target = Updated(target, item.ExtendedProperty("System.Link.Arguments") as string);
                // Websites installed as apps run in the browser, and Riot's shortcuts all open its launcher.
                if (target is null || stem is "chrome_proxy" or "msedge_proxy" or "riotclientservices" || stem.StartsWith("unins", StringComparison.Ordinal)
                    || name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase) || !File.Exists(target)) continue;
                list.Add(new InstalledApp(name, "Windows app", Categories.Guess(target) == Category.Games, target));
            }
            catch (Exception) { }
        }
        return list;
    }

    static string? Updated(string updater, string? arguments)
    {
        var parts = (arguments ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim('"')).ToList();
        var exe = parts.FirstOrDefault(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        var folder = Path.GetDirectoryName(updater);
        if (exe is null || folder is null) return null;
        return Directory.GetDirectories(folder, "app-*").Select(d => new FileInfo(Path.Combine(d, exe))).Where(f => f.Exists)
            .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
    }

    static HashSet<string> XboxGames()
    {
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var d in DriveInfo.GetDrives())
        {
            try { if (d is { IsReady: true, DriveType: DriveType.Fixed }) foreach (var g in new DirectoryInfo(Path.Combine(d.Name, "XboxGames")).GetDirectories()) names.Add(g.Name); }
            catch (Exception) { }
        }
        return names;
    }

    // ---------- game stores ----------

    static string? Reg(RegistryHive hive, string path, string value)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry32);
        using var key = root.OpenSubKey(path);
        return key?.GetValue(value) as string;
    }

    // Every key below `path` in the 32-bit part of the registry, where game stores keep theirs.
    static List<(string Id, Func<string, string?> Value)> Keys(string path)
    {
        var list = new List<(string, Func<string, string?>)>();
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var parent = root.OpenSubKey(path);
        if (parent is null) return list;
        foreach (var id in parent.GetSubKeyNames())
        {
            using var k = parent.OpenSubKey(id);
            if (k is null) continue;
            var values = k.GetValueNames().ToDictionary(n => n, n => k.GetValue(n) as string, StringComparer.OrdinalIgnoreCase);
            list.Add((id, n => values.GetValueOrDefault(n)));
        }
        return list;
    }

    static IEnumerable<InstalledApp> Steam()
    {
        var root = Reg(RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamPath") ?? Reg(RegistryHive.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
        if (string.IsNullOrWhiteSpace(root)) yield break;
        root = GameFiles.Clean(root);
        var libraries = new List<string> { root };
        var index = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(index)) libraries.AddRange(GameFiles.SteamLibraries(File.ReadAllText(index)));
        foreach (var library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var file in Directory.GetFiles(apps, "appmanifest_*.acf"))
            {
                if (GameFiles.SteamGame(File.ReadAllText(file)) is not { } g) continue;
                var id = Path.GetFileNameWithoutExtension(file)["appmanifest_".Length..];
                yield return new InstalledApp(g.Name, "Steam", true, Folder: Path.Combine(apps, "common", g.Folder), Icon: SteamIcon(id));
            }
        }
    }

    static string? SteamIcon(string id)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {id}");
        return key?.GetValue("DisplayIcon") as string;
    }

    static IEnumerable<InstalledApp> Epic()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(folder)) yield break;
        foreach (var file in Directory.GetFiles(folder, "*.item"))
            if (GameFiles.EpicGame(File.ReadAllText(file)) is { } g) yield return g;
    }

    static IEnumerable<InstalledApp> Riot()
    {
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "Metadata");
        if (!Directory.Exists(data)) yield break;
        foreach (var file in Directory.GetFiles(data, "*.product_settings.yaml", SearchOption.AllDirectories))
        {
            var id = Path.GetFileName(file).Split('.')[0];
            var name = id switch { "valorant" => "VALORANT", "league_of_legends" => "League of Legends", "bacon" => "Legends of Runeterra", "lion" => "2XKO", _ => null };
            if (name is not null && GameFiles.RiotFolder(File.ReadAllText(file)) is { } folder) yield return new InstalledApp(name, "Riot Games", true, Folder: folder);
        }
    }

    static IEnumerable<InstalledApp> Gog() => Keys(@"SOFTWARE\GOG.com\Games")
        // Add-ons name the game they belong to.
        .Where(k => k.Value("gameName") is { Length: > 0 } && k.Value("path") is { Length: > 0 } && string.IsNullOrEmpty(k.Value("dependsOn")))
        .Select(k => new InstalledApp(k.Value("gameName")!, "GOG", true, Folder: GameFiles.Clean(k.Value("path")!), Icon: k.Value("exe")));

    static IEnumerable<InstalledApp> Ubisoft() => Keys(@"SOFTWARE\Ubisoft\Launcher\Installs")
        .Where(k => k.Value("InstallDir") is { Length: > 0 }).Select(k => GameFiles.Clean(k.Value("InstallDir")!))
        .Select(f => new InstalledApp(Path.GetFileName(f), "Ubisoft", true, Folder: f));

    static IEnumerable<InstalledApp> Ea() => Keys(@"SOFTWARE\EA Games")
        .Where(k => k.Value("Install Dir") is { Length: > 0 }).Select(k => GameFiles.Clean(k.Value("Install Dir")!))
        .Select(f => new InstalledApp(Path.GetFileName(f), "EA", true, Folder: f));

    // Roblox moves to a new folder with every update, and Minecraft: Java Edition runs in Java, so both go by a folder further up.
    static IEnumerable<InstalledApp> Others()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return new InstalledApp("Roblox", "Roblox", true, Folder: Path.Combine(local, "Roblox", "Versions"));
        yield return new InstalledApp("Minecraft: Java Edition", "Minecraft", true, Folder: Path.Combine(local, "Packages", "Microsoft.4297127D64EC6_8wekyb3d8bbwe", "LocalCache", "Local", "runtime"));
        yield return new InstalledApp("Minecraft: Java Edition", "Minecraft", true, Folder: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft", "runtime"));
    }
}
