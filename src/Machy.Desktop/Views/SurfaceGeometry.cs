using Avalonia;

namespace Machy.Desktop.Views;

// An inset is measured from the outside of the stroke. Avalonia adds the
// border thickness to Padding, so both must be deducted from the radius.
public static class SurfaceGeometry
{
    // Blend back to a component's own curvature once it clears the parent corner.
    internal static CornerRadius NestedRadius(double outer, double gap, double intended, double shortestSide)
    {
        double radius = intended;
        if (gap <= outer / 2) radius = outer - gap;
        else if (gap <= outer * 1.25) radius = outer / 2;
        else if (gap < outer * 2)
        {
            var t = (gap - outer * 1.25) / (outer * .75);
            radius = outer / 2 + (intended - outer / 2) * t * t * (3 - 2 * t);
        }
        return new CornerRadius(Math.Clamp(radius, 0, shortestSide / 2));
    }

    private const double Inner = 10;
    private const double Inset = 8;
    private const double RoomyInset = 12;
    private const double PanelInset = 16;

    public static CornerRadius ControlRadius { get; } = new(Inner);
    public static CornerRadius CardRadius { get; } = new(Inner + Inset);
    public static CornerRadius RoomyRadius { get; } = new(Inner + RoomyInset);
    public static CornerRadius PanelRadius { get; } = new(Inner + PanelInset);
    public static Thickness PanelPadding { get; } = new(PanelInset - 1);
    public static Thickness FormPadding { get; } = new(20, 0, RoomyInset - 1, 0);
    public static Thickness CardPadding { get; } = new(Inset - 1);
    public static Thickness PreviewPadding { get; } = new(Inset - 2);
    public static Thickness RoomyPadding { get; } = new(RoomyInset - 1);
}
