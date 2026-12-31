using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// The target state controls input immediately. Reversals begin at the last drawn frame.
internal sealed class HudTransition(MainWindow main, Control panel, bool horizontal = false,
    bool vertical = false, RotateTransform? arrow = null)
{
    internal bool Open { get; private set; } = panel.IsVisible;
    private double _amount = panel.IsVisible ? 1 : 0;
    private int _generation;

    internal void Show(bool open)
    {
        if (open == Open) return;
        Open = open;
        int generation = ++_generation;
        var host = TopLevel.GetTopLevel(panel) as Window;
        var model = (MainViewModel)main.DataContext!;
        double from = _amount, target = open ? 1 : 0;
        double duration = (horizontal ? 240 : 175) * Math.Abs(target - from);
        panel.IsVisible = true;
        panel.IsEnabled = open;
        panel.IsHitTestVisible = open;
        if (horizontal || vertical)
        {
            panel.ClipToBounds = true;
            if (horizontal) panel.MaxWidth = double.PositiveInfinity;
            else panel.MaxHeight = double.PositiveInfinity;
            panel.Measure(new Size(horizontal ? double.PositiveInfinity : main.Bounds.Width, double.PositiveInfinity));
        }
        var size = panel.DesiredSize;
        long start = Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (generation != _generation) return;
            double t = duration == 0 || model.ReducedMotion || host is not { IsVisible: true }
                ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration);
            _amount = target + (from - target) * Math.Pow(1 - t, 3);
            if (horizontal) panel.MaxWidth = t == 1 ? double.PositiveInfinity : size.Width * _amount;
            if (vertical) panel.MaxHeight = t == 1 ? double.PositiveInfinity : size.Height * _amount;
            if (arrow != null) arrow.Angle = 180 * _amount;
            panel.Opacity = _amount;
            if (horizontal || vertical) main.Motion.Soften(panel, 7 * (1 - _amount));
            if (t < 1) host!.RequestAnimationFrame(Frame);
            else
            {
                panel.IsVisible = open;
                panel.Effect = null;
                if (horizontal || vertical) panel.ClipToBounds = false;
            }
        }
    }
}
