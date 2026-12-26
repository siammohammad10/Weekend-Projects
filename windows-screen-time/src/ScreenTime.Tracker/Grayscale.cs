using static ScreenTime.Tracker.Win32;

namespace ScreenTime.Tracker;

// Turns the whole screen gray during bedtime, using the Windows Magnification API's color effect.
// It only lasts while this process runs, so quitting the tracker always brings the color back.
internal sealed unsafe class Grayscale
{
    bool _ready, _on;

    public void Set(bool on)
    {
        if (on == _on) return;
        if (!_ready)
        {
            if (!on) return;
            try { _ready = MagInitialize(); } catch (Exception) { _ready = false; }
            if (!_ready) return;
        }
        var effect = new MAGCOLOREFFECT();
        // Rows are the output red, green, blue, alpha and offset; gray uses the usual luminance weights.
        float[] m = on
            ? [0.299f, 0.299f, 0.299f, 0, 0,
               0.587f, 0.587f, 0.587f, 0, 0,
               0.114f, 0.114f, 0.114f, 0, 0,
               0, 0, 0, 1, 0,
               0, 0, 0, 0, 1]
            : [1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1];
        for (int i = 0; i < 25; i++) effect.transform[i] = m[i];
        if (MagSetFullscreenColorEffect(ref effect)) _on = on;
        if (!on && _ready) { MagUninitialize(); _ready = false; }
    }
}
