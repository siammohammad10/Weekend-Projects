using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Hearth.App;

// An on/off switch that moves the way the one in iOS does: the knob stretches while you hold it,
// then slides across as the color comes in.
internal sealed class Toggle : CheckBox
{
    const double TrackWidth = 50, Edge = 2, Knob = 26, Stretched = 31;
    readonly Border _knob, _color;
    readonly TranslateTransform _at = new();

    public Toggle(bool on)
    {
        Template = Shape();
        ApplyTemplate();
        _knob = (Border)Template.FindName("knob", this);
        _color = (Border)Template.FindName("color", this);
        _knob.RenderTransform = _at;
        IsChecked = on;
        Place(moving: false);
    }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e) { base.OnIsPressedChanged(e); Place(); }
    protected override void OnChecked(RoutedEventArgs e) { base.OnChecked(e); Place(); }
    protected override void OnUnchecked(RoutedEventArgs e) { base.OnUnchecked(e); Place(); }

    void Place(bool moving = true)
    {
        if (_knob is null) return;
        bool on = IsChecked == true;
        double width = IsPressed ? Stretched : Knob;
        int ms = !moving ? 0 : IsPressed ? 160 : 300;
        Motion.Glide(_knob, WidthProperty, width, ms);
        Motion.Glide(_at, TranslateTransform.XProperty, on ? TrackWidth - Edge - width : Edge, ms);
        Motion.Glide(_color, OpacityProperty, on ? 1 : 0, ms);
    }

    // For the tour in CI.
    internal bool Settled => _knob.Width == Knob && _at.X == (IsChecked == true ? TrackWidth - Edge - Knob : Edge) && _color.Opacity == (IsChecked == true ? 1 : 0);

    static readonly Dictionary<bool, ControlTemplate> Shapes = [];
    static ControlTemplate Shape()
    {
        if (Shapes.TryGetValue(Theme.Dark, out var t)) return t;
        t = (ControlTemplate)XamlReader.Parse($"""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
              <Grid Width="50" Height="30" Background="Transparent">
                <Border CornerRadius="15" Background="{((SolidColorBrush)Theme.FillStrong).Color}"/>
                <Border x:Name="color" CornerRadius="15" Background="{((SolidColorBrush)Theme.Accent).Color}" Opacity="0"/>
                <Border x:Name="knob" Width="26" Height="26" CornerRadius="13" Background="White" HorizontalAlignment="Left">
                  <Border.Effect><DropShadowEffect BlurRadius="5" ShadowDepth="1" Direction="270" Opacity="0.22"/></Border.Effect>
                </Border>
              </Grid>
            </ControlTemplate>
            """);
        Shapes[Theme.Dark] = t;
        return t;
    }
}
