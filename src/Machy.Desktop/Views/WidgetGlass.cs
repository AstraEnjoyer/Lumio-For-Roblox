using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Machy.Desktop.Views;

public sealed class WidgetGlass : Border
{
    public static IBrush Shade { get; } = Brush.Parse("#62090909");
    public static IBrush Rim { get; } = Brush.Parse("#46FFFFFF");
    public static BoxShadows Shadow { get; } = BoxShadows.Parse("0 6 22 0 #40000000");

    internal static void CopyPalette(MainWindow main, Window target)
    {
        foreach (var pair in main.Resources)
            if (pair.Key is string key && key.StartsWith("Widget", StringComparison.Ordinal))
                target.Resources[key] = pair.Value;
    }

    internal double Radius
    {
        get => CornerRadius.TopLeft;
        set => CornerRadius = new(value);
    }

    private readonly Frost _frost;
    public WidgetGlass()
    {
        ClipToBounds = true;
        _frost = new Frost(this);
        var tint = new Border();
        tint.Bind(BackgroundProperty, this.GetResourceObservable("WidgetTint"));
        Child = new Grid { Children = { _frost, tint } };
        AttachedToVisualTree += (_, _) =>
        {
            var sky = this.FindAncestorOfType<WidgetStudio>()?.Sky ??
                this.FindAncestorOfType<Viewbox>()?.FindAncestorOfType<Grid>()?.Children.OfType<WidgetSky>().FirstOrDefault();
            if (sky == null) return;
            _frost.Sky = sky;
            sky.Sample = _frost;
            _frost.Margin = new(-22);
            _frost.Effect = new BlurEffect { Radius = 14 };
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_frost.Sky is { } sky) sky.Sample = null;
            _frost.Sky = null;
            _frost.Margin = default;
            _frost.Effect = null;
        };
    }

    // Draw just the portion of the wallpaper under this widget. Never sample
    // the scroll viewer's masked surface or blur the controls themselves.
    private sealed class Frost(WidgetGlass owner) : Control
    {
        internal WidgetSky? Sky;
        public override void Render(DrawingContext context)
        {
            if (Sky is { } sky && sky.TransformToVisual(this) is { } transform)
            {
                using var scope = context.PushTransform(transform);
                sky.Render(context);
            }
            else if (TopLevel.GetTopLevel(this) is MainWindow main &&
                     this.FindAncestorOfType<Canvas>() == main.FloatingLayer)
                context.Custom(new RailGlass.Frost(new Rect(Bounds.Size), owner.Radius));
        }
    }
}
