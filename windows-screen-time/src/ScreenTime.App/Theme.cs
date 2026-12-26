using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ScreenTime.Core;

namespace ScreenTime.App;

// Colors and type. Light and dark follow the Windows app setting.
internal static class Theme
{
    public static bool Dark { get; private set; }

    public static Brush Window = null!, Sidebar = null!, Card = null!, Text = null!, Secondary = null!, Tertiary = null!,
        Separator = null!, Accent = null!, AccentText = null!, Fill = null!, FillStrong = null!, Selected = null!, Danger = null!,
        Track = null!, Overlay = null!;

    // Created on first use, after the Application exists, because pack:// addresses need it.
    static FontFamily? _font;
    public static FontFamily Font => _font ??= new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Inter");

    public static void Load(bool? dark = null)
    {
        Dark = dark ?? SystemIsDark();
        if (Dark)
        {
            Window = B("#000000"); Sidebar = B("#141416"); Card = B("#1C1C1E"); Text = B("#F5F5F7");
            Secondary = B("#98989F"); Tertiary = B("#636366"); Separator = B("#2C2C2E"); Accent = B("#4C82FF");
            AccentText = B("#FFFFFF"); Fill = B("#2C2C2E"); FillStrong = B("#3A3A3C"); Selected = B("#26304A");
            Danger = B("#FF6961"); Track = B("#2C2C2E"); Overlay = B("#B3000000");
        }
        else
        {
            Window = B("#F2F2F7"); Sidebar = B("#E8E8ED"); Card = B("#FFFFFF"); Text = B("#1C1C1E");
            Secondary = B("#6E6E73"); Tertiary = B("#AEAEB2"); Separator = B("#E5E5EA"); Accent = B("#2F6BFF");
            AccentText = B("#FFFFFF"); Fill = B("#EFEFF4"); FillStrong = B("#E3E3E8"); Selected = B("#DCE6FF");
            Danger = B("#E5372B"); Track = B("#EFEFF4"); Overlay = B("#8C000000");
        }
    }

    public static Brush CategoryBrush(Category c) => B(c switch
    {
        Category.Social => Dark ? "#6B98FF" : "#4A7DFF",
        Category.Entertainment => Dark ? "#3FD3E3" : "#1FB5C7",
        Category.Games => Dark ? "#B28CFF" : "#9061F9",
        Category.Productivity => Dark ? "#FFB04D" : "#FF9500",
        Category.Creativity => Dark ? "#FF7AA2" : "#F2477D",
        Category.Education => Dark ? "#4FD98E" : "#2FB36B",
        Category.Browsing => Dark ? "#9AA7BD" : "#7D8AA3",
        Category.Utilities => Dark ? "#7C7C82" : "#B9B9BF",
        _ => Dark ? "#5A5A5F" : "#D1D1D6",
    });

    static readonly Dictionary<string, SolidColorBrush> Cache = [];
    public static SolidColorBrush B(string hex)
    {
        if (Cache.TryGetValue(hex, out var b)) return b;
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        Cache[hex] = b;
        return b;
    }

    static bool SystemIsDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch (Exception) { return false; }
    }

    public static readonly FontWeight Regular = FontWeights.Normal, Medium = FontWeights.Medium,
        SemiBold = FontWeights.SemiBold, Bold = FontWeights.Bold;

    public static void Apply(Application app)
    {
        app.Resources[SystemColors.WindowBrushKey] = Card;
        app.Resources[SystemColors.ControlTextBrushKey] = Text;
        app.Resources[SystemColors.HighlightBrushKey] = Accent;
        var text = new Style(typeof(System.Windows.Controls.TextBlock));
        text.Setters.Add(new Setter(System.Windows.Controls.TextBlock.FontFamilyProperty, Font));
        app.Resources[typeof(System.Windows.Controls.TextBlock)] = text;
    }
}
