using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lumio.Desktop.Views;

public sealed class WidgetGlass : Control
{
    // Keep the shade separate from the frost so album art can sit between them.
    public static IBrush Shade { get; } = Brush.Parse("#62090A13");
    public static IBrush Rim { get; } = Brush.Parse("#46FFFFFF");
    public static BoxShadows Shadow { get; } = BoxShadows.Parse("0 6 22 0 #40000000");

    internal double Radius { get; set; }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        if (area.Width <= 0 || area.Height <= 0) return;
        // A transparent top-level has no app pixels behind it to sample.
        if (TopLevel.GetTopLevel(this) is WidgetWindow)
            context.DrawRectangle(DesktopLight, null, area, Radius, Radius);
        else context.Custom(new RailGlass.Frost(area, Radius));
        context.DrawRectangle(Tint, null, area, Radius, Radius);
    }
    private static readonly LinearGradientBrush DesktopLight = new()
    {
        StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight,
        GradientStops = [new(Color.Parse("#50E1E5FF"), 0), new(Color.Parse("#141E2032"), 1)]
    };
    private static readonly IBrush Tint = Brush.Parse("#8C29283A");
}
