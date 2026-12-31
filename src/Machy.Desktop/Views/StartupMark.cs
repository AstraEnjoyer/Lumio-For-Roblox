using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Machy.Desktop.Views;

public sealed class StartupMark : Control
{
    public static readonly StyledProperty<IImage?> SourceProperty = Image.SourceProperty.AddOwner<StartupMark>();
    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#070E24")).ToImmutable();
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

        // Replace just the right eye in Machy.svg coordinates while the lid moves.
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / 256, Bounds.Height / 256));
        context.FillRectangle(Brushes.White, new Rect(140, 121, 64, 41));
        var eye = new StreamGeometry();
        using (var path = eye.Open())
        {
            var lift = 8 * _closed;
            path.BeginFigure(new Point(144, 150 - lift), true);
            path.CubicBezierTo(new Point(147, 119 + 30 * _closed), new Point(198, 119 + 30 * _closed), new Point(200, 150 - lift));
            path.QuadraticBezierTo(new Point(201, 158 - 4 * _closed), new Point(193, 155 - _closed));
            path.QuadraticBezierTo(new Point(172, 145 + 23 * _closed), new Point(151, 155 - _closed));
            path.QuadraticBezierTo(new Point(143, 158 - 4 * _closed), new Point(144, 150 - lift));
            path.EndFigure(true);
        }
        context.DrawGeometry(Ink, null, eye);
    }
}
