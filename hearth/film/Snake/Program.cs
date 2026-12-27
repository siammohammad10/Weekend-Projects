using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

// A small snake game that plays itself, so there's a real app on screen for Hearth to pause.
static class Program
{
    [STAThread]
    static void Main(string[] a)
    {
        var w = new Window { Title = "Snake", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual, Content = new Board(), Background = Board.Ground };
        if (a.Length == 4) (w.Left, w.Top, w.Width, w.Height) = (int.Parse(a[0]), int.Parse(a[1]), int.Parse(a[2]), int.Parse(a[3]));
        new Application().Run(w);
    }
}

sealed class Board : FrameworkElement
{
    const int Cols = 20, Rows = 14;
    const double StepTime = 0.13;
    static Brush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
    public static readonly Brush Ground = B("#173A36");
    static readonly Brush Field = B("#1F4A45"), Body = B("#F4B942"), Head = B("#FFD479"), Food = B("#F2684E"), Ink = B("#EAF3EF"), Dark = B("#173A36");
    readonly List<(int X, int Y)> _s = [(6, 7), (5, 7), (4, 7), (3, 7), (2, 7), (2, 8), (2, 9), (3, 9), (4, 9)];
    List<(int X, int Y)> _was;
    (int X, int Y) _food = (13, 4);
    readonly Random _rng = new(5);
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last;
    int _score = 340;

    public Board() { _was = [.. _s]; CompositionTarget.Rendering += (_, _) => { while (_clock.Elapsed.TotalSeconds - _last > StepTime) { _last += StepTime; Move(); } InvalidateVisual(); }; }

    static bool Inside((int X, int Y) p) => p.X >= 0 && p.Y >= 0 && p.X < Cols && p.Y < Rows;
    static IEnumerable<(int X, int Y)> Around((int X, int Y) p) { yield return (p.X + 1, p.Y); yield return (p.X, p.Y + 1); yield return (p.X - 1, p.Y); yield return (p.X, p.Y - 1); }

    void Move()
    {
        _was = [.. _s];
        var next = Path();
        _s.Insert(0, next);
        if (next == _food)
        {
            _score += 10;
            do _food = (_rng.Next(1, Cols - 1), _rng.Next(1, Rows - 1)); while (_s.Contains(_food));
            _was.Add(_was[^1]);
        }
        else _s.RemoveAt(_s.Count - 1);
        if (_s.Count > 26) { _s.RemoveRange(12, _s.Count - 12); _was = _was[..12]; }
    }

    (int X, int Y) Path()
    {
        var from = new Dictionary<(int, int), (int X, int Y)> { [_s[0]] = _s[0] };
        var q = new Queue<(int X, int Y)>([_s[0]]);
        while (q.TryDequeue(out var p))
        {
            if (p == _food) { while (from[p] != _s[0]) p = from[p]; return p; }
            foreach (var n in Around(p)) if (Inside(n) && !_s.Contains(n) && from.TryAdd(n, p)) q.Enqueue(n);
        }
        foreach (var n in Around(_s[0])) if (Inside(n) && !_s.Contains(n)) return n;
        return _s[0];
    }

    protected override void OnRender(DrawingContext d)
    {
        double top = 92, cell = Math.Min((ActualWidth - 60) / Cols, (ActualHeight - top - 30) / Rows);
        double w = cell * Cols, h = cell * Rows, x0 = (ActualWidth - w) / 2, y0 = top;
        d.DrawRectangle(Ground, null, new Rect(0, 0, ActualWidth, ActualHeight));
        void Text(string t, double x, bool right) { var f = new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 34, Ink, 1); d.DrawText(f, new Point(right ? x - f.Width : x, 26)); }
        Text("Snake", x0, false);
        Text(_score.ToString(CultureInfo.InvariantCulture), x0 + w, true);
        d.DrawRoundedRectangle(Field, null, new Rect(x0, y0, w, h), 18, 18);
        double p = Math.Clamp((_clock.Elapsed.TotalSeconds - _last) / StepTime, 0, 1);
        Point C(int i) { var a = i < _was.Count ? _was[i] : _s[i]; var b = _s[i]; return new Point(x0 + (a.X + (b.X - a.X) * p + 0.5) * cell, y0 + (a.Y + (b.Y - a.Y) * p + 0.5) * cell); }
        d.DrawEllipse(Food, null, new Point(x0 + (_food.X + 0.5) * cell, y0 + (_food.Y + 0.5) * cell), cell * 0.34, cell * 0.34);
        var pen = new Pen(Body, cell * 0.72) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(C(0), false, false); for (int i = 1; i < _s.Count; i++) { c.LineTo(new Point(x0 + (_s[i].X + 0.5) * cell, y0 + (_s[i].Y + 0.5) * cell), true, true); } }
        d.DrawGeometry(null, pen, g);
        d.DrawEllipse(Head, null, C(0), cell * 0.42, cell * 0.42);
        var o = C(0);
        d.DrawEllipse(Dark, null, new Point(o.X - cell * 0.14, o.Y - cell * 0.1), cell * 0.06, cell * 0.06);
        d.DrawEllipse(Dark, null, new Point(o.X + cell * 0.14, o.Y - cell * 0.1), cell * 0.06, cell * 0.06);
    }
}
