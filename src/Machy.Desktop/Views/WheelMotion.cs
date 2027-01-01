using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Machy.Desktop.Views;

// Nested vertical lists may be hosted in a window or a separate flyout.
internal sealed class WheelMotion
{
    private readonly ScrollViewer _list;
    private readonly Func<bool> _enabled;

    internal WheelMotion(ScrollViewer list, Func<bool> enabled)
    {
        (_list, _enabled) = (list, enabled);
        list.AddHandler(InputElement.PointerWheelChangedEvent, Wheel, RoutingStrategies.Tunnel);
        list.AddHandler(InputElement.PointerPressedEvent, (_, _) => Stop(), RoutingStrategies.Tunnel);
        list.AddHandler(InputElement.KeyDownEvent, (_, _) => Stop(), RoutingStrategies.Tunnel);
        list.DetachedFromVisualTree += (_, _) => Stop();
    }

    private int _motion;
    private double _target;
    private bool _moving;

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Delta.Y == 0 || !_enabled() ||
            TopLevel.GetTopLevel(_list) is not { } window) return;
        var from = _list.Offset.Y;
        var delta = -e.Delta.Y * 96;
        var start = _moving && (_target - from) * delta > 0 ? _target : from;
        _target = Math.Clamp(start + delta, 0, _list.ScrollBarMaximum.Y);
        if (_target == from) { Stop(); return; }
        if (Math.Abs(e.Delta.Y) < 1)
        {
            Stop();
            _list.Offset = new Vector(0, Math.Clamp(from + delta, 0, _list.ScrollBarMaximum.Y));
            e.Handled = true;
            return;
        }
        e.Handled = true;
        _moving = true;
        // Respond before the first frame, then ease the remaining distance.
        from += (_target - from) * .16;
        _list.Offset = new Vector(0, from);
        var version = ++_motion;
        var time = Stopwatch.GetTimestamp();
        void Step(TimeSpan _)
        {
            if (version != _motion) return;
            var t = Math.Min(1, Stopwatch.GetElapsedTime(time).TotalMilliseconds / 190);
            if (!_enabled()) t = 1;
            _list.Offset = new Vector(0, _target + (from - _target) * Math.Pow(1 - t, 3));
            if (t < 1) window.RequestAnimationFrame(Step);
            else _moving = false;
        }
        window.RequestAnimationFrame(Step);
    }

    internal void Stop()
    {
        ++_motion;
        _moving = false;
    }
}
