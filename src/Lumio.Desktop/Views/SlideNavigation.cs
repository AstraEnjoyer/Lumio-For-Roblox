using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Lumio.Desktop.Views;

// Keep the same discovery hint, pointer range and trackpad response on both surfaces.
internal sealed class SlideNavigation
{
    private long _lastSwipe;

    internal void Attach(Grid controls)
    {
        bool shown = false;
        var hint = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        hint.Tick += (_, _) => Clear();
        controls.DetachedFromVisualTree += (_, _) => Clear();
        controls.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty && controls.IsVisible) Reveal();
        };
        if (controls.IsVisible) Reveal();

        void Reveal()
        {
            if (shown) return;
            shown = true;
            controls.Classes.Add("hint");
            hint.Start();
        }

        void Clear()
        {
            hint.Stop();
            controls.Classes.Remove("hint");
        }
    }

    internal static void Track(Button previous, Button next, Point? pointer)
    {
        SetNear(previous);
        SetNear(next);

        void SetNear(Button arrow)
        {
            var centre = arrow.Bounds.Center;
            bool near = pointer is { } p && Math.Abs(p.X - centre.X) < 108 && Math.Abs(p.Y - centre.Y) < 114;
            arrow.Classes.Set("near", near);
        }
    }

    internal bool Wheel(PointerWheelEventArgs e, Action<int> advance)
    {
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return false;
        if (e.KeyModifiers == KeyModifiers.None && Math.Abs(e.Delta.X) <= Math.Abs(e.Delta.Y)) return false;
        double delta = e.KeyModifiers == KeyModifiers.Shift && e.Delta.X == 0 ? e.Delta.Y : e.Delta.X;
        if (delta == 0) return false;
        e.Handled = true;
        // A precision trackpad emits many wheel events, including an inertia tail.
        var now = Stopwatch.GetTimestamp();
        var newGesture = _lastSwipe == 0 || Stopwatch.GetElapsedTime(_lastSwipe, now).TotalMilliseconds > 180;
        _lastSwipe = now;
        if (newGesture || e.KeyModifiers == KeyModifiers.Shift) advance(-Math.Sign(delta));
        return true;
    }
}
