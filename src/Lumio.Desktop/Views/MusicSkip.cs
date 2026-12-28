using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lumio.Desktop.Views;

public sealed class MusicSkip : Control
{
    private static readonly Geometry Arrow = Geometry.Parse(
        "M0 3 Q0 0 2.7 1.6 L12 7.5 Q14.2 9 12 10.5 L2.7 16.4 Q0 18 0 15 Z");
    private double _progress;
    private IBrush _ink = Brushes.White;
    internal IBrush Ink
    {
        set
        {
            if (_ink == value) return;
            _ink = value;
            InvalidateVisual();
        }
    }

    internal void Roll(double progress)
    {
        if (progress == _progress) return;
        _progress = progress;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        // The leading arrow shrinks away while the trailing one takes its place.
        double unit = Bounds.Width / 26;
        void Draw(double x, double size)
        {
            if (size <= 0) return;
            double scale = size * unit;
            using var transform = context.PushTransform(Matrix.CreateScale(scale, scale) *
                Matrix.CreateTranslation(x * unit, Bounds.Height / 2 - 9 * scale));
            context.DrawGeometry(_ink, null, Arrow);
        }
        Draw(0, _progress);
        Draw(13 * _progress, 1);
        Draw(13 * (1 + _progress), 1 - _progress);
    }
}
