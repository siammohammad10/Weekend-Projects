using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Hearth.App;

// Movement: quick to start and soft to stop. Follows Windows' "Animation effects" setting.
internal static class Motion
{
    public static bool Off;      // drawing pages to images
    public static bool Force;    // the CI tour, on a machine where Windows' animations are off
    public static double Slow = 1;   // filming: how much longer every movement takes
    public static bool On => !Off && (Force || SystemParameters.ClientAreaAnimation);

    // True while a page is built because it's being opened, so its bars grow into place.
    public static bool Entering;

    // What a control showed before the page was rebuilt, so it can move from there.
    static readonly Dictionary<string, int> Last = [];
    public static int Previous(string key, int now)
    {
        int was = Last.GetValueOrDefault(key, now);
        Last[key] = now;
        return was;
    }

    static DoubleAnimationUsingKeyFrames Curve(double? from, double to, int ms, int delay)
    {
        (ms, delay) = ((int)(ms * Slow), (int)(delay * Slow));
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(ms + delay) };
        if (from is { } f)
        {
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(f, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(f, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        }
        a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms + delay)), new KeySpline(0.25, 0.8, 0.25, 1)));
        return a;
    }

    // Moves a value from one number to another and leaves it there.
    public static void Run<T>(T target, DependencyProperty property, double from, double to, int ms, int delay = 0, Action? done = null)
        where T : DependencyObject, IAnimatable
    {
        target.SetValue(property, from);
        var a = Curve(from, to, ms, delay);
        a.Completed += (_, _) =>
        {
            target.SetValue(property, to);
            target.BeginAnimation(property, null);
            done?.Invoke();
        };
        target.BeginAnimation(property, a);
    }

    // Moves a value from wherever it is right now, so a second click takes over smoothly.
    public static void Glide<T>(T target, DependencyProperty property, double to, int ms) where T : DependencyObject, IAnimatable
    {
        if (!On || ms == 0) { target.BeginAnimation(property, null); target.SetValue(property, to); return; }
        target.BeginAnimation(property, Curve(null, to, ms, 0), HandoffBehavior.SnapshotAndReplace);
    }

    // Grows an element from its bottom edge (upwards) or its left edge (sideways) when its page opens.
    public static void Grow(FrameworkElement e, bool upwards, int delay = 0)
    {
        if (!On || !Entering) return;
        var scale = upwards ? new ScaleTransform(1, 0) : new ScaleTransform(0, 1);
        e.RenderTransformOrigin = upwards ? new Point(0.5, 1) : new Point(0, 0.5);
        e.RenderTransform = scale;
        e.Loaded += Start;
        void Start(object s, RoutedEventArgs _)
        {
            e.Loaded -= Start;
            Run(scale, upwards ? ScaleTransform.ScaleYProperty : ScaleTransform.ScaleXProperty, 0, 1, 520, delay);
        }
    }

    // Runs once the new layout is on screen, so a slow first frame doesn't eat the start of the movement.
    public static void AfterLayout(Dispatcher d, Action action) => d.BeginInvoke(DispatcherPriority.Loaded, action);
}
