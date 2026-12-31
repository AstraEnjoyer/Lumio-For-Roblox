using Avalonia;
using Machy.Core;

namespace Machy.Desktop.Views;

// DesktopPosition is the window origin in physical pixels. The alignment grid
// uses the visible widget rectangle in the destination monitor's logical units.
internal readonly record struct HudDisplay(PixelRect Area, double Scale)
{
    internal Size Size => new(Area.Width / Scale, Area.Height / Scale);
    private static readonly Vector Padding = new(WidgetWindow.Inset, WidgetWindow.Header);

    internal Point Local(PixelPoint pixel) => (pixel - Area.Position).ToPoint(Scale);

    private PixelPoint Clamp(PixelPoint point, Size size)
    {
        var window = new Size(size.Width + 2 * WidgetWindow.Inset, size.Height + WidgetWindow.Header + WidgetWindow.Inset);
        return WidgetWindow.Clamp(point, Area, window, Scale);
    }

    internal Rect Face(DesktopPosition position, Size size) =>
        new(Local(Clamp(new(position.X, position.Y), size)) + Padding, size);

    internal DesktopPosition Position(Point face, Size size, bool pinned)
    {
        var point = Area.Position + PixelPoint.FromPoint(face - Padding, Scale);
        var origin = Clamp(point, size);
        return new(origin.X, origin.Y, pinned);
    }

    internal const int GridStep = 24;
    internal static (double Start, double? Guide) Snap(double start, double length, double extent,
        IEnumerable<(double Start, double End)> neighbours, bool spacing)
    {
        double best = 8, result = Math.Round(start / GridStep) * GridStep;
        double? guide = null;
        void Try(double target, double offset)
        {
            var delta = Math.Abs(start + offset - target);
            if (delta >= best) return;
            best = delta;
            result = target - offset;
            guide = target;
        }

        Try(extent / 2, length / 2);
        var edges = neighbours.OrderBy(n => n.Start).ToArray();
        foreach (var (left, right) in edges)
        {
            Try(left, 0);
            Try(right, length);
            Try((left + right) / 2, length / 2);
            if (!spacing) continue;
            Try(left - GridStep, length);
            Try(right + GridStep, 0);
        }
        if (spacing)
            for (int i = 1; i < edges.Length; i++)
            {
                var gap = edges[i].Start - edges[i - 1].End;
                if (gap <= 0) continue;
                if (gap >= length) Try(edges[i - 1].End + gap / 2, length / 2);
                Try(edges[i].End + gap, 0);
                Try(edges[i - 1].Start - gap, length);
            }
        return (result, guide);
    }
}
