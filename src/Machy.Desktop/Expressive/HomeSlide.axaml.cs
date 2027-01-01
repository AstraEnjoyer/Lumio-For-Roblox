using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Expressive;

public partial class HomeSlide : UserControl
{
    private readonly ScaleTransform _zoom = new();
    private readonly TranslateTransform _offset = new();
    private readonly LinearGradientBrush _shade = new() { StartPoint = new RelativePoint(.5, 1, RelativeUnit.Relative) };
    private int _direction;
    private double _velocity;

    internal GameCard Card => (GameCard)DataContext!;
    internal Image Previous { get; } = Thumbnail();
    internal Image Current { get; } = Thumbnail();
    internal Image Next { get; } = Thumbnail();

    private static Image Thumbnail()
    {
        // Bind to the owning card so an eviction also clears a departing thumbnail.
        var image = new Image { DataContext = null, Stretch = Stretch.UniformToFill };
        image.Bind(Image.SourceProperty, new Binding(nameof(GameCard.Cover)));
        return image;
    }

    public HomeSlide()
    {
        InitializeComponent();
        Shade.Background = _shade;
        Artwork.RenderTransform = _zoom;
        Copy.RenderTransform = _offset;
        Copy.SizeChanged += (_, _) => FitShade();
        SizeChanged += (_, _) => FitShade();
    }

    internal void Prepare(GameCard card, int direction)
    {
        DataContext = card;
        Current.DataContext = card;
        _direction = direction;
        Opacity = 0;
        _velocity = 0;
        Draw();
    }

    internal void Fit(double inset, double fontSize, double buttonHeight)
    {
        Copy.Margin = new Thickness(inset, 0, inset, inset + buttonHeight + 24);
        Title.FontSize = fontSize;
        Title.LineHeight = fontSize * 1.09;
        Title.LetterSpacing = -.045 * fontSize;
        FitShade();
    }

    private void FitShade()
    {
        // Keep the dark portion behind both lines even on a short window.
        double copyHeight = Copy.Bounds.Height + Copy.Margin.Bottom;
        _shade.EndPoint = new RelativePoint(.5, 1 - (copyHeight + 150) / Math.Max(1, Bounds.Height), RelativeUnit.Relative);
    }

    internal void Tint(Color color)
    {
        Color Stop(byte alpha) => Color.FromArgb(alpha, (byte)(color.R * .19), (byte)(color.G * .19), (byte)(color.B * .19));
        _shade.GradientStops = [new(Stop(252), 0), new(Stop(216), .48), new(Stop(164), .7), new(Stop(0), 1)];
    }

    // Crossfade the artwork continuously, but show text only for a slide
    // contributing more than half the picture, even after a rapid reversal.
    internal static double CaptionOpacity(double share) => Math.Clamp((share - .5) / .34, 0, 1);

    internal void Step(Spring spring, bool show, double exposure)
    {
        var (value, speed) = spring.Step(Opacity, _velocity, show ? 1 : 0);
        Opacity = Math.Clamp(value, 0, 1);
        Copy.Opacity = CaptionOpacity(Opacity * exposure);
        _velocity = speed;
        Draw();
    }

    internal void Finish()
    {
        Copy.Opacity = Opacity = 1;
        _velocity = 0;
        Draw();
    }

    private void Draw()
    {
        Previous.Opacity = Current.Opacity = Next.Opacity = Opacity;
        var rest = 1 - Opacity;
        _zoom.ScaleX = _zoom.ScaleY = 1 + .06 * rest;
        _offset.X = _direction * 32 * rest;
        _offset.Y = 12 * rest;
    }
}
