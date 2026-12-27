using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Hearth.Core;
using static Hearth.App.Ui;

namespace Hearth.App;

// The list behind "Add another app or game": what's installed on this PC, with a search box, and a way to choose
// a program's file for anything that isn't in it.
internal sealed class AppPicker(MainWindow main, Action<string> picked, Action cancel)
{
    const int AtOnce = 30;
    List<InstalledApp>? _found;
    bool _looking;
    string _query = "";
    StackPanel? _results;   // the list on screen now; the page can be built again while this is open

    public UIElement View()
    {
        var results = _results = Stack();
        if (_found is null && Motion.Off) _found = Installed.Find();   // drawing a picture in CI
        Fill();
        if (_found is null && !_looking)
        {
            _looking = true;
            Installed.FindAsync(main.Dispatcher, list => { _looking = false; _found = list; Fill(); });
        }
        return Stack(
            SearchBox("Search your apps and games", _query, q => { _query = q; Fill(); }).With(s => s.Margin = new Thickness(8, 8, 8, 8)),
            Stack(Orientation.Horizontal,
                Btn("Choose a program file", Browse),
                Btn("Cancel", cancel, Kind.Plain).With(b => b.Margin = new Thickness(10, 0, 0, 0))).With(s => s.Margin = new Thickness(8, 4, 8, 4)),
            results.With(r => r.Margin = new Thickness(0, 0, 0, 8)));
    }

    void Fill()
    {
        if (_results is not { } list) return;
        list.Children.Clear();
        void Say(string text) => list.Children.Add(Caption(text).With(c => c.Margin = new Thickness(10, 8, 10, 8)));
        if (_found is null) { Say("Looking for your apps and games…"); return; }

        var words = _query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var match = _found.Where(a => words.All(w => a.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList();
        foreach (var (title, group) in new[] { ("Games", match.Where(a => a.Game).ToList()), ("Apps", match.Where(a => !a.Game).ToList()) })
        {
            if (group.Count == 0) continue;
            list.Children.Add(SectionLabel(title, 10).With(l => l.Margin = new Thickness(10, 10, 10, 4)));
            foreach (var a in group.Take(AtOnce)) list.Children.Add(Line(a));
            if (group.Count > AtOnce) Say($"And {group.Count - AtOnce} more. Type a name to find one.");
        }
        if (match.Count == 0) Say(words.Length == 0 ? "No apps found. You can choose a program's file instead." : $"Nothing called \"{_query.Trim()}\". You can choose its program file instead.");
    }

    Button Line(InstalledApp a)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Native.IconView(a.Key ?? IconFile(a.Icon) ?? "", a.Name, a.Game ? Category.Games : Categories.Guess(a.Key ?? ""), 30));
        var name = Stack(T(a.Name, 14, Theme.SemiBold), T(a.From, 12, Theme.Regular, Theme.Secondary));
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        return RowButton(row, () => Pick(Installed.KeyOf(a), a.Name, a.Game, a.Folder))
            .With(b => System.Windows.Automation.AutomationProperties.SetName(b, a.Name));
    }

    // Some stores write an icon as "C:\game.exe,0".
    static string? IconFile(string? icon)
    {
        if (icon is null) return null;
        int comma = icon.LastIndexOf(',');
        if (comma > 0 && int.TryParse(icon[(comma + 1)..], out _)) icon = icon[..comma];
        icon = icon.Trim('"');
        return File.Exists(icon) ? icon : null;
    }

    void Pick(string key, string name, bool game, string? folder) => picked(main.Store.AddApp(key, name, game, folder));

    void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose a program", Filter = "Programs (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(main) != true) return;
        var path = dialog.FileName;
        // A file from a game that's in the list is that game.
        if (_found?.FirstOrDefault(a => a.Folder is { } f && new AppFolder(f, "", "").Has(path)) is { } game) { Pick(path, game.Name, true, game.Folder); return; }
        string? name = null;
        try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch (Exception) { }
        Pick(path, string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(path) : name, false, null);
    }
}
