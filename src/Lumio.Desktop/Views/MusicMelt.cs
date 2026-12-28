using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lumio.Desktop.Views;

// Draw only during the handoff. All coordinates are in the window's floating layer.
internal sealed class MusicMelt : Control
{
    private Rect _source, _destination;
    private double _edge, _radius, _time;
    private readonly LinearGradientBrush _light = new()
    {
        StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops =
        {
            new(Colors.Transparent, 0), new(Color.Parse("#E09776FF"), .28),
            new(Colors.White, .5), new(Color.Parse("#E03DC8FF"), .72), new(Colors.Transparent, 1)
        }
    };

    internal void Show(Rect source, double radius, double edge, Rect destination, double time)
    {
        (_source, _radius, _edge, _destination, _time) = (source, radius, edge, destination, time);
        InvalidateVisual();
    }

    internal static double Ease(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public override void Render(DrawingContext context)
    {
        double press = Ease(_time / .46);
        double gather = Ease(_time / .34);
        double slide = Ease((_time - .36) / .52);
        double lift = Ease((_time - .76) / .31);
        double reveal = Ease((_time - .92) / .23);
        double stretch = 4 * slide * (1 - slide);
        double x = _source.Center.X + (_destination.Center.X - _source.Center.X) * slide;
        double y = _source.Center.Y + (_edge - _source.Center.Y) * press
            + 23 * Math.Sin(press * Math.PI)
            + (_destination.Center.Y - _edge) * lift;
        double width = _source.Width * (1 - gather) + gather * (40 + 58 * stretch)
            + lift * (_destination.Width - 52);
        double height = (_source.Height * (1 - gather) + 48 * gather) * (1 - press)
            + 14 * press + 16 * lift + 9 * Math.Sin(press * Math.PI);
        double radius = _radius * (1 - gather) + height / 2 * gather;

        // The contact widens as the droplet flattens, then tapers behind it.
        double contact = Ease((_time - .04) / .15) * (1 - lift);
        if (contact > 0)
        {
            double neck = Math.Min(34, width * .23) * contact;
            double shoulder = neck + 46 * contact;
            var bridge = new StreamGeometry();
            using (var path = bridge.Open())
            {
                path.BeginFigure(new(x - shoulder, _edge), true);
                path.CubicBezierTo(new(x - neck, _edge), new(x - neck, y), new(x - neck, y));
                path.LineTo(new(x + neck, y));
                path.CubicBezierTo(new(x + neck, y), new(x + neck, _edge), new(x + shoulder, _edge));
                path.EndFigure(true);
            }
            context.DrawGeometry(Brushes.Black, null, bridge);
        }
        using (context.PushOpacity(1 - reveal))
            context.DrawRectangle(Brushes.Black, null, new Rect(x - width / 2, y - height / 2, width, height), radius, radius);

        double glow = Ease((_time + .22) / .22) * (1 - lift);
        using var fade = context.PushOpacity(glow);
        double span = 125 + 85 * press + 58 * stretch;
        ReadOnlySpan<double> bands = [18, 9, 4, 1.6];
        foreach (double size in bands)
        {
            using var intensity = context.PushOpacity(size > 2 ? .85 / size : 1);
            context.DrawRectangle(_light, null, new Rect(x - span, _edge - size / 2, span * 2, size));
        }
    }
}
