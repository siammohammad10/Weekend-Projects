using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Hearth.App;

// Small builders for the controls the pages use, so the whole UI is plain C# with no XAML files.
internal static class Ui
{
    public static TextBlock T(string text, double size = 14, FontWeight? weight = null, Brush? color = null, TextWrapping wrap = TextWrapping.NoWrap) =>
        new()
        {
            Text = text,
            FontFamily = Theme.Font,
            FontSize = size,
            FontWeight = weight ?? Theme.Regular,
            Foreground = color ?? Theme.Text,
            TextWrapping = wrap,
            TextTrimming = wrap == TextWrapping.NoWrap ? TextTrimming.CharacterEllipsis : TextTrimming.None,
        };

    public static TextBlock Title(string text) => T(text, 28, Theme.Bold).With(t => t.Margin = new Thickness(0, 0, 0, 4));
    public static TextBlock Caption(string text) => T(text, 13, Theme.Regular, Theme.Secondary, TextWrapping.Wrap).With(t => { t.MaxWidth = 580; t.HorizontalAlignment = HorizontalAlignment.Left; });
    public static TextBlock SectionLabel(string text, double top = 22) => T(text, 13, Theme.SemiBold, Theme.Secondary).With(t => t.Margin = new Thickness(4, top, 0, 8));

    public static T With<T>(this T element, Action<T> setup) { setup(element); return element; }

    public static Border Card(UIElement child, double pad = 18) => new()
    {
        Background = Theme.Card,
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(pad),
        Child = child,
        Effect = Theme.Dark ? null : new DropShadowEffect { BlurRadius = 18, ShadowDepth = 1, Direction = 270, Opacity = 0.05, Color = Colors.Black },
    };

    public static StackPanel Stack(params UIElement[] children) => Stack(Orientation.Vertical, children);
    public static StackPanel Stack(Orientation o, params UIElement[] children)
    {
        var s = new StackPanel { Orientation = o };
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    // A row with something on the left that takes the space and something on the right.
    public static Grid Row(UIElement left, UIElement? right = null, double gap = 12)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (left is FrameworkElement l) l.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(left, 0);
        g.Children.Add(left);
        if (right is FrameworkElement fe)
        {
            fe.Margin = new Thickness(gap, 0, 0, 0);
            fe.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(fe, 1);
            g.Children.Add(fe);
        }
        return g;
    }

    public static Rectangle Divider(double left = 0) => new() { Height = 1, Fill = Theme.Separator, Margin = new Thickness(left, 10, 0, 10) };

    // ---------- buttons ----------

    // Buttons are rounded rectangles. WPF stretches a radius bigger than half the height into an oval.
    const double ButtonRadius = 9;

    static readonly Dictionary<string, ControlTemplate> Templates = [];

    // Under the pointer a button gets a light shade; pressed, a deeper one, and it gives a little,
    // then springs back. Rows and segments only get the shade.
    static ControlTemplate ButtonTemplate(double radius, bool gives = true, bool shades = true)
    {
        var key = $"button{radius}{gives}{shades}{Theme.Dark}{Motion.On}";
        if (Templates.TryGetValue(key, out var t)) return t;
        string shade = ((SolidColorBrush)Theme.Text).Color.ToString();
        string Fade(string target, double to, int ms) =>
            $"""<DoubleAnimation Storyboard.TargetName="{target}" Storyboard.TargetProperty="Opacity" To="{Number(to)}" Duration="{Ms(ms)}"/>""";
        string Scale(double to, int ms) => !gives ? "" : string.Concat(new[] { "ScaleX", "ScaleY" }.Select(axis =>
            $"""<DoubleAnimation Storyboard.TargetName="root" Storyboard.TargetProperty="(UIElement.RenderTransform).(ScaleTransform.{axis})" To="{Number(to)}" Duration="{Ms(ms)}"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation>"""));
        string Trigger(string property, string enter, string exit) => $"""
            <Trigger Property="{property}" Value="True">
              <Trigger.EnterActions><BeginStoryboard><Storyboard>{enter}</Storyboard></BeginStoryboard></Trigger.EnterActions>
              <Trigger.ExitActions><BeginStoryboard><Storyboard>{exit}</Storyboard></BeginStoryboard></Trigger.ExitActions>
            </Trigger>
            """;
        t = (ControlTemplate)XamlReader.Parse($$"""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
              <Grid x:Name="root" RenderTransformOrigin="0.5,0.5">
                <Grid.RenderTransform><ScaleTransform/></Grid.RenderTransform>
                <Border Background="{TemplateBinding Background}" CornerRadius="{{Number(radius)}}"/>
                <Border x:Name="hover" Background="{{shade}}" Opacity="0" CornerRadius="{{Number(radius)}}"/>
                <Border x:Name="press" Background="{{shade}}" Opacity="0" CornerRadius="{{Number(radius)}}"/>
                <Border Padding="{TemplateBinding Padding}" BorderThickness="2" BorderBrush="Transparent">
                  <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/>
                </Border>
              </Grid>
              <ControlTemplate.Triggers>
                {{Trigger("IsMouseOver", Fade("hover", shades ? 0.045 : 0, 120), Fade("hover", 0, 220))}}
                {{Trigger("IsPressed", Fade("press", shades ? 0.09 : 0, 60) + Scale(0.965, 110), Fade("press", 0, 260) + Scale(1, 280))}}
                <Trigger Property="IsEnabled" Value="False"><Setter TargetName="root" Property="Opacity" Value="0.4"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        Templates[key] = t;
        return t;
    }

    static string Number(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    static string Ms(int ms) => $"0:0:{Number(Motion.On ? ms / 1000.0 : 0)}";

    // The outline for moving around with the Tab key. WPF only draws it for the keyboard, never after a click.
    static readonly Dictionary<double, Style> Outlines = [];
    static Style Outline(double radius)
    {
        if (Outlines.TryGetValue(radius, out var s)) return s;
        s = (Style)XamlReader.Parse($$"""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Control">
              <Setter Property="Template">
                <Setter.Value>
                  <ControlTemplate TargetType="Control">
                    <Border BorderThickness="2" BorderBrush="{{((SolidColorBrush)Theme.Accent).Color}}" CornerRadius="{{Number(radius + 2)}}" Margin="-2" SnapsToDevicePixels="True"/>
                  </ControlTemplate>
                </Setter.Value>
              </Setter>
            </Style>
            """);
        Outlines[radius] = s;
        return s;
    }

    public enum Kind { Primary, Secondary, Plain, Danger }

    public static Button Btn(string text, Action onClick, Kind kind = Kind.Secondary, double size = 14)
    {
        var b = new Button
        {
            Template = ButtonTemplate(ButtonRadius),
            Content = T(text, size, Theme.SemiBold, kind switch
            {
                Kind.Primary => Theme.AccentText,
                Kind.Danger => Theme.Danger,
                Kind.Plain => Theme.Accent,
                _ => Theme.Text,
            }),
            Background = kind switch { Kind.Primary => Theme.Accent, Kind.Plain => Brushes.Transparent, _ => Theme.Fill },
            Padding = kind == Kind.Plain ? new Thickness(6, 4, 6, 4) : new Thickness(14, 6, 14, 6),
            Cursor = System.Windows.Input.Cursors.Hand,
            FocusVisualStyle = Outline(ButtonRadius),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => onClick();
        return b;
    }

    // A full-width clickable row, like the rows in iOS Settings.
    public static Button RowButton(UIElement content, Action onClick, bool selected = false, bool shades = true)
    {
        var b = new Button
        {
            Template = ButtonTemplate(10, gives: false, shades),
            Content = content,
            Background = selected ? Theme.Selected : Brushes.Transparent,
            Padding = new Thickness(10, 7, 10, 7),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = System.Windows.Input.Cursors.Hand,
            FocusVisualStyle = Outline(10),
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    // ---------- switch ----------

    public static CheckBox Switch(bool on, Action<bool> changed, string accessibleName)
    {
        var c = new Toggle(on) { Cursor = System.Windows.Input.Cursors.Hand, FocusVisualStyle = Outline(15) };
        System.Windows.Automation.AutomationProperties.SetName(c, accessibleName);
        c.Click += (_, _) => changed(c.IsChecked == true);
        return c;
    }

    // ---------- segmented control (Day | Week) ----------

    public static Border Segmented(string[] options, int selected, Action<int> changed)
    {
        // The selected segment is a shape behind the labels that slides across when you pick another.
        var at = new TranslateTransform();
        var under = new UniformGrid { Rows = 1, Columns = options.Length };
        var labels = new UniformGrid { Rows = 1, Columns = options.Length };
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            under.Children.Add(i != selected ? new Border() : new Border
            {
                Background = Theme.Dark ? Theme.FillStrong : Theme.Card,
                CornerRadius = new CornerRadius(7),
                RenderTransform = at,
                Effect = Theme.Dark ? null : new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Direction = 270, Opacity = 0.12 },
            });
            var b = new Button
            {
                Template = ButtonTemplate(7, gives: false),
                Content = T(options[i], 13, Theme.SemiBold, Theme.Text),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Background = Brushes.Transparent,
                Padding = new Thickness(22, 5, 22, 5),
                FocusVisualStyle = Outline(7),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            b.Click += (_, _) => { if (index != selected) changed(index); };
            labels.Children.Add(b);
        }
        int was = Motion.Previous($"segments {string.Join('|', options)}", selected);
        if (was != selected && Motion.On)
        {
            under.Loaded += Slide;
            void Slide(object s, RoutedEventArgs e)
            {
                under.Loaded -= Slide;
                Motion.Run(at, TranslateTransform.XProperty, (was - selected) * under.ActualWidth / options.Length, 0, 320);
            }
        }
        return new Border
        {
            Background = Theme.Fill, CornerRadius = new CornerRadius(9), Padding = new Thickness(2),
            Child = new Grid { Children = { under, labels } },
        };
    }

    // A button that can be picked from a set, for minutes and days.
    public static Button Chip(string text, bool on, Action onClick)
    {
        var b = new Button
        {
            Template = ButtonTemplate(ButtonRadius),
            Content = T(text, 13, Theme.SemiBold, on ? Theme.AccentText : Theme.Text),
            Background = on ? Theme.Accent : Theme.Fill,
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 8),
            FocusVisualStyle = Outline(ButtonRadius),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    // − 10:30 PM +  style stepper.
    public static StackPanel Stepper(string value, Action minus, Action plus, string what, string less = "Earlier", string more = "Later")
    {
        Button Small(string glyph, Action a, string name)
        {
            var b = new Button
            {
                Template = ButtonTemplate(ButtonRadius),
                Content = T(glyph, 16, Theme.SemiBold, Theme.Text).With(t => t.Margin = new Thickness(0, -2, 0, 0)),
                Background = Theme.Fill,
                Width = 32,
                Height = 32,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                FocusVisualStyle = Outline(ButtonRadius),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => a();
            return b;
        }
        var label = T(value, 15, Theme.SemiBold).With(t => { t.MinWidth = 92; t.TextAlignment = TextAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        return Stack(Orientation.Horizontal, Small("−", minus, $"{less} {what}"), label, Small("+", plus, $"{more} {what}"));
    }

    // ---------- scrolling ----------

    public static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Focusable = false,
        PanningMode = PanningMode.VerticalOnly,
    };

    public static void ApplyScrollbarStyle(Application app)
    {
        var thumb = Theme.Dark ? "#55FFFFFF" : "#40000000";
        var style = (Style)XamlReader.Parse($"""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                   xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
              <Setter Property="Width" Value="10"/>
              <Setter Property="MinWidth" Value="10"/>
              <Setter Property="Template">
                <Setter.Value>
                  <ControlTemplate TargetType="ScrollBar">
                    <Track x:Name="PART_Track" IsDirectionReversed="True">
                      <Track.Thumb>
                        <Thumb>
                          <Thumb.Template>
                            <ControlTemplate TargetType="Thumb">
                              <Border CornerRadius="4" Background="{thumb}" Margin="2,4,2,4"/>
                            </ControlTemplate>
                          </Thumb.Template>
                        </Thumb>
                      </Track.Thumb>
                    </Track>
                  </ControlTemplate>
                </Setter.Value>
              </Setter>
            </Style>
            """);
        app.Resources[typeof(ScrollBar)] = style;
    }

    // A search box, with a hint while it's empty.
    public static Grid SearchBox(string hint, string text, Action<string> changed)
    {
        var label = T(hint, 14, Theme.Regular, Theme.Secondary).With(t => { t.Margin = new Thickness(14, 0, 14, 0); t.VerticalAlignment = VerticalAlignment.Center; t.IsHitTestVisible = false; });
        label.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var box = new TextBox
        {
            Text = text, FontFamily = Theme.Font, FontSize = 14, Foreground = Theme.Text, CaretBrush = Theme.Text, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 80,
            FocusVisualStyle = null,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, hint);
        box.TextChanged += (_, _) => { label.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; changed(box.Text); };
        box.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
        return new Grid { Height = 36, Children = { new Border { Background = Theme.Fill, CornerRadius = new CornerRadius(ButtonRadius) }, label, box } };
    }

    // ---------- icons drawn as paths ----------

    public static Path Glyph(string data, Brush color, double size = 18) => new()
    {
        Data = Geometry.Parse(data),
        Stroke = color,
        StrokeThickness = 1.8,
        StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public const string GlyphActivity = "M3,20 L3,13 M8,20 L8,8 M13,20 L13,11 M18,20 L18,4";
    public const string GlyphTimer = "M6,3 L18,3 M6,21 L18,21 M7,3 C7,9 12,10 12,12 C12,14 7,15 7,21 M17,3 C17,9 12,10 12,12 C12,14 17,15 17,21";
    public const string GlyphPlus = "M12,4 L12,20 M4,12 L20,12";
    public const string GlyphMoon = "M20,14.5 A8.5,8.5 0 1 1 9.5,4 A7,7 0 0 0 20,14.5 Z";
    public const string GlyphClock = "M12,3 A9,9 0 1 1 11.99,3 Z M12,7.5 L12,12 L15.2,14";
    public const string GlyphCategory = "M4,4 L10,4 L10,10 L4,10 Z M14,4 L20,4 L20,10 L14,10 Z M4,14 L10,14 L10,20 L4,20 Z M14,14 L20,14 L20,20 L14,20 Z";
    public const string GlyphFocus = "M12,3 A9,9 0 1 1 11.99,3 Z M12,8 A4,4 0 1 1 11.99,8 Z";
    public const string GlyphSettings = "M4,7 L20,7 M4,17 L20,17 M9,4 L9,10 M15,14 L15,20";
}
