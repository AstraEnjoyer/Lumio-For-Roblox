using System.Numerics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Machy.Desktop.Expressive;

// Only the outline moves. Text, focus, hit testing and the illustration
// stay in their ordinary Avalonia controls outside this drawing.
public sealed class ContourView : Control
{
    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<ContourView, IBrush?>(nameof(Fill));
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    private StreamGeometry? _path;
    private readonly RotateTransform _rotation = new();

    static ContourView() => AffectsRender<ContourView>(FillProperty);

    public ContourView()
    {
        IsHitTestVisible = false;
        Focusable = false;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        RenderTransform = _rotation;
    }

    internal double Angle { set => _rotation.Angle = value; }

    // Avalonia's Skia backend retains the path until the next morph. Turning,
    // moving, resizing and changing the brush don't require new geometry.
    internal void SetOutline(ReadOnlySpan<Vector2> points)
    {
        static Point P(Vector2 v) => new(v.X, v.Y);
        var path = new StreamGeometry();
        using (var writer = path.Open())
        {
            writer.BeginFigure(P(points[^1]), true);
            for (int i = 0; i < points.Length; i += 3)
                writer.CubicBezierTo(P(points[i]), P(points[i + 1]), P(points[i + 2]));
            writer.EndFigure(true);
        }
        _path = path;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_path == null) return;
        var radius = Math.Min(Bounds.Width, Bounds.Height) * .5;
        var matrix = Matrix.CreateScale(radius, radius) * Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
        using var transform = context.PushTransform(matrix);
        context.DrawGeometry(Fill, null, _path);
    }
}
