using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lumio.Desktop.Views;

public sealed class StartupMark : Control
{
    public static readonly StyledProperty<IImage?> SourceProperty = Image.SourceProperty.AddOwner<StartupMark>();
    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#030817")).ToImmutable();
    private double _closed;

    internal void Wink(double milliseconds)
    {
        // Close quickly, hold for 40 ms, then ease the lid back up.
        var t = milliseconds < 90 ? milliseconds / 90 : Math.Clamp((310 - milliseconds) / 180, 0, 1);
        var closed = t * t * (3 - 2 * t);
        if (closed == _closed) return;
        _closed = closed;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (Source is not { } logo) return;
        context.DrawImage(logo, new Rect(Bounds.Size));
        if (_closed == 0) return;

        // Work in Lumio.svg coordinates. Extend the cheek's vertical gradient
        // across just the right eye and bend its original outline into a lid.
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / 256, Bounds.Height / 256));
        context.DrawImage(logo, new Rect(119, 125, 16, 34), new Rect(138, 125, 48, 34));
        var eye = new StreamGeometry();
        using (var path = eye.Open())
        {
            var lift = 3 * _closed;
            path.BeginFigure(new Point(144, 149 - lift), true);
            path.CubicBezierTo(new Point(148, 126 + 25 * _closed), new Point(177, 126 + 25 * _closed), new Point(180, 149 - lift));
            path.QuadraticBezierTo(new Point(181, 154 - lift), new Point(175, 152));
            path.QuadraticBezierTo(new Point(162, 148 + 8 * _closed), new Point(149, 152));
            path.QuadraticBezierTo(new Point(143, 154 - lift), new Point(144, 149 - lift));
            path.EndFigure(true);
        }
        context.DrawGeometry(Ink, null, eye);
    }
}
