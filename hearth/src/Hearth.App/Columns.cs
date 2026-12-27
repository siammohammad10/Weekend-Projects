using System.Windows;
using System.Windows.Controls;

namespace Hearth.App;

// Two columns side by side when there's room, one above the other when there isn't.
internal sealed class Columns : Panel
{
    public const double Gap = 24, WideFrom = 900;
    public double LeftShare { get; init; } = 0.5;
    public bool RightFirst { get; init; }   // when stacked

    public Columns(UIElement left, UIElement right) { Children.Add(left); Children.Add(right); }

    double LeftWidth(double width) => Math.Floor((width - Gap) * LeftShare);

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? WideFrom : available.Width;
        UIElement left = Children[0], right = Children[1];
        if (w >= WideFrom)
        {
            double lw = LeftWidth(w);
            left.Measure(new Size(lw, double.PositiveInfinity));
            right.Measure(new Size(w - Gap - lw, double.PositiveInfinity));
            return new Size(w, Math.Max(left.DesiredSize.Height, right.DesiredSize.Height));
        }
        left.Measure(new Size(w, double.PositiveInfinity));
        right.Measure(new Size(w, double.PositiveInfinity));
        return new Size(w, left.DesiredSize.Height + Gap + right.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        UIElement left = Children[0], right = Children[1];
        if (final.Width >= WideFrom)
        {
            double lw = LeftWidth(final.Width);
            left.Arrange(new Rect(0, 0, lw, left.DesiredSize.Height));
            right.Arrange(new Rect(lw + Gap, 0, final.Width - Gap - lw, right.DesiredSize.Height));
        }
        else
        {
            var (first, second) = RightFirst ? (right, left) : (left, right);
            first.Arrange(new Rect(0, 0, final.Width, first.DesiredSize.Height));
            second.Arrange(new Rect(0, first.DesiredSize.Height + Gap, final.Width, second.DesiredSize.Height));
        }
        return final;
    }
}
