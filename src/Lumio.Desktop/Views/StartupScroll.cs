using Avalonia.Controls;
using Avalonia.Media;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

// Render a small independent viewport under the startup cover. Using the live
// offset would trigger feed pagination, hover, slideshow and thumbnail requests.
internal sealed class StartupScroll : Grid
{
    private readonly WindowMotion _motion;
    private readonly ScrollViewer _viewport = new();
    private readonly ScrollEdges _edges = new();
    private readonly TranslateTransform _feature = new(), _grid = new(), _arrival = new();
    private readonly Image _cover;
    private readonly ContentControl _tile;

    internal StartupScroll(MainWindow window, GameCard card, IImage fallback)
    {
        _motion = window.Motion;
        _cover = new Image
        {
            Source = card.Cover ?? fallback, Stretch = Stretch.UniformToFill,
            Height = 150, RenderTransform = _feature
        };
        _tile = new ContentControl
        {
            Content = card, ContentTemplate = window.HomeView.DiscoverCards.ItemTemplate,
            RenderTransform = _arrival
        };
        _viewport.Content = new StackPanel
        {
            Children = { _cover, new Border { Child = _tile, MinHeight = 280, RenderTransform = _grid } }
        };
        _edges.PageBlur = _motion.BlurScale * 4;
        Children.Add(_viewport);
        Children.Add(_edges);
    }

    internal void Advance()
    {
        // The first committed frame provides real scroll extents. Exercise the
        // next frame using the same drawing paths as a wheel tick and row entry.
        _edges.PageBlur = 0;
        _motion.DrawScroll(_viewport, _edges, 0, 192, .5);
        var y = _viewport.Offset.Y;
        var reveal = HomeController.ScrollReveal(y / Math.Max(1, _viewport.Viewport.Height));
        HomeController.MoveLayers(_feature, _grid, y, reveal, true);
        _cover.Opacity = 1 - reveal;
        HomeBackdrop.BlurCover(_cover, 22 * reveal);
        _motion.DrawFlyIn(_tile, _arrival, .35);
    }
}
