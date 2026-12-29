using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lumio.Desktop.Views;

// One silhouette in floating-layer coordinates, sampled forwards or backwards.
internal sealed class MusicMelt : Control
{
    private Rect _bounds;
    private double _edge, _radius, _contact, _stretch;
    private readonly LinearGradientBrush _light = new()
    {
        StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative)
    };

    internal MusicMelt(Color accent)
    {
        IsHitTestVisible = false;
        var clear = Color.FromArgb(0, accent.R, accent.G, accent.B);
        _light.GradientStops = [new(clear, 0), new(accent, .35), new(Colors.White, .5),
            new(accent, .65), new(clear, 1)];
    }

    internal static double Ease(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal Rect Show(Rect card, double radius, double edge, Rect dock, double t)
    {
        _edge = edge;
        double gather = Ease(t / .48);
        double travel = Math.Min(1, Math.Abs(dock.Center.X - card.Center.X) / 240);
        double lift = Ease((t - .48 - .19 * travel) / (.52 - .19 * travel));
        // The front starts travelling while the tail still clings to the edge.
        double distance = dock.Center.X - card.Center.X;
        double lag = Math.Min(.17, Math.Abs(distance) / 2400);
        double front = Ease((t - .27) / (.63 - lag));
        double tail = Ease((t - .27 - lag) / .63);
        double x = card.Center.X + distance * (front + tail) / 2;
        double stretch = Math.Abs(distance) * (front - tail);
        double width = card.Width * (1 - gather) + 54 * gather + Math.Min(178, stretch)
            + (dock.Width - 54) * lift;
        double height = card.Height * (1 - gather) + 10 * gather + (dock.Height - 10) * lift
            + 7 * Math.Sin(Math.PI * gather);
        double top = card.Top + (_edge - card.Top) * Ease(t / .28) + (dock.Top - _edge) * lift;
        // Hold the card's aspect ratio and corner geometry through the artwork
        // crossfade. Only the fully opaque droplet is free to deform.
        double deform = Ease((t - .24) / .21);
        double scale = 1 - gather;
        width = card.Width * scale * (1 - deform) + width * deform;
        height = card.Height * scale * (1 - deform) + height * deform;
        _radius = radius * scale * (1 - deform) + height / 2 * deform;
        _contact = Ease((t - .24) / .12) * (1 - Ease(lift / .34));
        _stretch = stretch;
        _bounds = new Rect(x - width / 2, top, width, height);
        InvalidateVisual();
        return _bounds;
    }

    public override void Render(DrawingContext context)
    {
        double left = _bounds.Left, right = _bounds.Right, bottom = _bounds.Bottom, top = _bounds.Top;
        double radius = _radius, contact = _contact;
        double flare = (26 + Math.Min(35, _stretch * .28)) * contact;
        double corner = radius * (1 - contact) - flare;

        // Invert the upper corners at contact, keeping horizontal tangents at
        // the bar and vertical tangents where the shoulders meet the body.
        var shape = new StreamGeometry();
        using (var p = shape.Open())
        {
            p.BeginFigure(new(left + corner, top), true);
            p.LineTo(new(right - corner, top));
            p.CubicBezierTo(new(right - corner * .448, top), new(right, top + radius * .448), new(right, top + radius));
            p.LineTo(new(right, bottom - radius));
            p.CubicBezierTo(new(right, bottom - radius * .448), new(right - radius * .448, bottom), new(right - radius, bottom));
            p.LineTo(new(left + radius, bottom));
            p.CubicBezierTo(new(left + radius * .448, bottom), new(left, bottom - radius * .448), new(left, bottom - radius));
            p.LineTo(new(left, top + radius));
            p.CubicBezierTo(new(left, top + radius * .448), new(left + corner * .448, top), new(left + corner, top));
            p.EndFigure(true);
        }
        context.DrawGeometry(Brushes.Black, null, shape);

        if (contact <= 0) return;
        using var fade = context.PushOpacity(contact);
        double span = _bounds.Width / 2 + flare + 74;
        ReadOnlySpan<double> bands = [18, 9, 4, 1.6];
        foreach (double size in bands)
        {
            using var intensity = context.PushOpacity(size > 2 ? .85 / size : 1);
            context.DrawRectangle(_light, null, new Rect(_bounds.Center.X - span, _edge - size / 2, span * 2, size));
        }
    }
}
