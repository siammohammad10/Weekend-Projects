using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Hearth.Core;

namespace Hearth.App;

internal static class Charts
{
    public sealed record Series(string Label, Brush Color, long Seconds);

    // The three biggest categories keep their color; the rest are shown together as Other, like Screen Time does.
    public static List<(Category[] Members, Series S)> Groups(Dictionary<Category, long> byCategory)
    {
        var sorted = byCategory.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).ToList();
        var groups = sorted.Take(3).Select(kv => (new[] { kv.Key }, new Series(Categories.Label(kv.Key), Theme.CategoryBrush(kv.Key), kv.Value))).ToList();
        var rest = sorted.Skip(3).ToList();
        if (rest.Count > 0)
            groups.Add((rest.Select(r => r.Key).ToArray(), new Series("Other", Theme.CategoryBrush(Category.Other), rest.Sum(r => r.Value))));
        return groups;
    }

    // Seconds for a nice top of the axis: 15 m, 30 m, 1 h, 2 h, 3 h, 4 h, 6 h, 8 h, 12 h, 16 h, 24 h.
    static long NiceMax(long seconds, bool hourly)
    {
        long[] steps = hourly ? [900, 1800, 3600] : [3600, 7200, 10800, 14400, 21600, 28800, 43200, 57600, 86400];
        foreach (var s in steps) if (seconds <= s) return s;
        return steps[^1];
    }

    static string AxisLabel(long seconds) => seconds >= 3600 ? $"{seconds / 3600} h" : $"{seconds / 60} m";

    // A bar chart with a light grid and labels on the right, as in Screen Time.
    static Grid Frame(int columns, long max, double height, out Grid bars, string[] xLabels, Func<int, bool> showLabel, double hideNear = double.NaN)
    {
        var outer = new Grid();
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(height) });
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Grid lines at the top, middle and bottom.
        foreach (var (frac, label) in new[] { (0.0, AxisLabel(max)), (0.5, AxisLabel(max / 2)), (1.0, "0") })
        {
            var line = new Line
            {
                X1 = 0, X2 = 1, Stretch = Stretch.Fill, Stroke = Theme.Separator, StrokeThickness = 1,
                StrokeDashArray = frac == 1.0 ? null : new DoubleCollection { 3, 3 },
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, frac * (height - 1), 0, 0),
            };
            outer.Children.Add(line);
            // Leave room for the average's own label.
            if (Math.Abs(frac * height - hideNear) < 14) continue;
            var t = Ui.T(label, 11, Theme.Regular, Theme.Secondary).With(x =>
            {
                x.VerticalAlignment = VerticalAlignment.Top;
                x.Margin = new Thickness(8, Math.Clamp(frac * height - 8, 0, height - 15), 0, 0);
            });
            Grid.SetColumn(t, 1);
            outer.Children.Add(t);
        }

        bars = new Grid();
        for (int i = 0; i < columns; i++) bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outer.Children.Add(bars);

        var labels = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        for (int i = 0; i < columns; i++) labels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < columns; i++)
        {
            if (!showLabel(i)) continue;
            var t = Ui.T(xLabels[i], 11, Theme.Regular, Theme.Secondary).With(x => x.HorizontalAlignment = columns > 12 ? HorizontalAlignment.Left : HorizontalAlignment.Center);
            Grid.SetColumn(t, i);
            if (columns > 12) Grid.SetColumnSpan(t, Math.Min(6, columns - i));
            labels.Children.Add(t);
        }
        Grid.SetRow(labels, 1);
        outer.Children.Add(labels);
        return outer;
    }

    static FrameworkElement Bar(IEnumerable<(Brush Color, long Seconds)> segments, long max, double height, double widthFrac, string tooltip, int delay)
    {
        var col = new Grid { Background = Brushes.Transparent, ToolTip = tooltip };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center };
        var list = segments.Where(s => s.Seconds > 0).ToList();
        bool first = true;
        // Stacked from the bottom up, so add the top segment first.
        for (int i = list.Count - 1; i >= 0; i--)
        {
            double h = Math.Max(2, height * Math.Min(1, list[i].Seconds / (double)max));
            stack.Children.Add(new Border
            {
                Height = h,
                Background = list[i].Color,
                CornerRadius = first ? new CornerRadius(3, 3, 0, 0) : new CornerRadius(0),
                Margin = new Thickness(0, 0, 0, i > 0 ? 1.5 : 0),
            });
            first = false;
        }
        col.SizeChanged += (_, e) => stack.Width = Math.Clamp(e.NewSize.Width * widthFrac, 3, 64);
        Motion.Grow(stack, upwards: true, delay);
        col.Children.Add(stack);
        return col;
    }

    // Follows whether this PC shows a 12 or 24-hour clock.
    static string HourName(int h) => CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('H') ? $"{h:00}:00" : h == 0 ? "12 AM" : h < 12 ? $"{h} AM" : h == 12 ? "12 PM" : $"{h - 12} PM";

    public static FrameworkElement Hours(DaySummary day, List<(Category[] Members, Series S)> groups, double height)
    {
        long maxHour = 0;
        for (int h = 0; h < 24; h++)
        {
            long sum = 0;
            for (int c = 0; c < day.HourByCategory.GetLength(1); c++) sum += day.HourByCategory[h, c];
            maxHour = Math.Max(maxHour, sum);
        }
        long max = NiceMax(Math.Max(maxHour, 1), hourly: true);
        var labels = Enumerable.Range(0, 24).Select(HourName).ToArray();
        var frame = Frame(24, max, height, out var bars, labels, i => i % 6 == 0);
        for (int h = 0; h < 24; h++)
        {
            var segs = groups.Select(g => (g.S.Color, g.Members.Sum(c => day.HourByCategory[h, (int)c]))).ToList();
            long total = segs.Sum(s => s.Item2);
            var tip = total == 0 ? $"{HourName(h)}: no screen time"
                : $"{HourName(h)} to {HourName((h + 1) % 24)}: {Format.Duration(total)}\n" +
                  string.Join("\n", groups.Zip(segs).Where(z => z.Second.Item2 > 0).Select(z => $"{z.First.S.Label}  {Format.Duration(z.Second.Item2)}"));
            var bar = Bar(segs, max, height, 0.62, tip, h * 6);
            Grid.SetColumn(bar, h);
            bars.Children.Add(bar);
        }
        return frame;
    }

    public static FrameworkElement Week(WeekSummary week, List<(Category[] Members, Series S)> groups, long average, DateOnly today, double height)
    {
        long max = NiceMax(Math.Max(Math.Max(week.DayTotals.Max(), average), 1), hourly: false);
        var labels = Enumerable.Range(0, 7).Select(i => week.Start.AddDays(i).DayOfWeek.ToString()[..1]).ToArray();
        double y = height - height * Math.Min(1, average / (double)max);
        var frame = Frame(7, max, height, out var bars, labels, _ => true, average > 0 ? y : double.NaN);
        for (int d = 0; d < 7; d++)
        {
            var date = week.Start.AddDays(d);
            var segs = groups.Select(g => (g.S.Color, g.Members.Sum(c => week.DayByCategory[d, (int)c]))).ToList();
            var tip = $"{date:dddd, MMM d}: {Format.Duration(week.DayTotals[d])}";
            var bar = Bar(date > today ? [] : segs, max, height, 0.5, tip, d * 20);
            Grid.SetColumn(bar, d);
            bars.Children.Add(bar);
        }
        if (average > 0)
        {
            var avg = new Grid { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, y - 1, 0, 0), IsHitTestVisible = false };
            avg.Children.Add(new Line { X1 = 0, X2 = 1, Stretch = Stretch.Fill, Stroke = Theme.CategoryBrush(Category.Education), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 } });
            frame.Children.Add(avg);
            var label = Ui.T("avg", 11, Theme.SemiBold, Theme.CategoryBrush(Category.Education)).With(t =>
            {
                t.VerticalAlignment = VerticalAlignment.Top;
                t.Margin = new Thickness(8, Math.Max(0, y - 8), 0, 0);
            });
            Grid.SetColumn(label, 1);
            frame.Children.Add(label);
        }
        return frame;
    }

    public static FrameworkElement Legend(List<(Category[] Members, Series S)> groups)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        foreach (var (_, s) in groups)
        {
            panel.Children.Add(Ui.Stack(
                Ui.Stack(Orientation.Horizontal,
                    new Ellipse { Width = 8, Height = 8, Fill = s.Color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) },
                    Ui.T(s.Label, 12, Theme.Medium, Theme.Secondary)),
                Ui.T(Format.Duration(s.Seconds), 15, Theme.SemiBold).With(t => t.Margin = new Thickness(14, 2, 0, 0))
            ).With(p => p.Margin = new Thickness(0, 0, 28, 0)));
        }
        return panel;
    }

    // Small bars for unlocks by hour.
    public static FrameworkElement Mini(int[] values, Brush color)
    {
        var g = new Grid { Height = 48 };
        int max = Math.Max(1, values.Max());
        for (int i = 0; i < values.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var b = new Border
            {
                Height = values[i] == 0 ? 2 : Math.Max(3, 48.0 * values[i] / max),
                Background = values[i] == 0 ? Theme.Track : color,
                CornerRadius = new CornerRadius(1.5),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                ToolTip = $"{HourName(i)}: {values[i]} unlock{(values[i] == 1 ? "" : "s")}",
            };
            if (values[i] > 0) Motion.Grow(b, upwards: true, i * 6);
            Grid.SetColumn(b, i);
            g.Children.Add(b);
        }
        return g;
    }
}
