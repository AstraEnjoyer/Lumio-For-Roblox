using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Desktop.Expressive;

// A development-only presentation attached to the real window. No parallel
// navigation history, preferences, startup lifecycle or launcher commands.
internal sealed class ExpressivePreview
{
    private readonly MainWindow _window;
    private readonly MainViewModel _model;
    private readonly AboutPage _about = new();
    private readonly RailMotion _rail = new(Random.Shared);
    private readonly ContourView _indicator = new() { Name = "RailIndicator" };
    private readonly TranslateTransform _position = new();
    private long _last;
    private bool _placed, _pending, _selection;
    private double _radius;

    internal int TargetIndex => _rail.TargetIndex;
    internal double RotationTarget => _rail.RotationTarget;
    internal double Rotation => _rail.Rotation;
    internal Point TargetCenter { get; private set; }
    internal bool AboutAnimating => _about.Animating;

    internal ExpressivePreview(MainWindow window, MainViewModel model)
    {
        (_window, _model) = (window, model);
        window.Classes.Add("expressive");
        window.Styles.Add((Styles)AvaloniaXamlLoader.Load(new Uri("avares://Machy/Expressive/PreviewStyles.axaml")));
        var rail = new Border
        {
            Name = "RailSurface", CornerRadius = new CornerRadius(30), Margin = new Thickness(1, 9, 1, 12)
        };
        Grid.SetRowSpan(rail, 3);
        window.Navigation.Children.Insert(0, rail);
        window.PageMarker.IsVisible = false;
        ((Canvas)window.PageMarker.Parent!).Children.Add(new Border
        {
            Child = _indicator, IsHitTestVisible = false, RenderTransform = _position
        });
        window.Pages.Children.Remove(window.AboutContent);
        window.Pages.Children.Add(_about);
        window.HomeView.UseExpressiveStage();
        window.HomeView.Styles.Add((Styles)AvaloniaXamlLoader.Load(new Uri("avares://Machy/Expressive/LibraryStyles.axaml")));
        window.Scroll.SizeChanged += FitAbout;
        window.Navigation.SizeChanged += FitAbout;
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty) UpdateMotion();
        };
        window.Closed += (_, _) => _about.UpdateMotion(false, false);
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(model.ReducedMotion) or nameof(model.Page) or nameof(model.Experience))
                UpdateMotion();
        };
    }

    private void FitAbout(object? sender, SizeChangedEventArgs e) =>
        _about.Fit(_window.Scroll.Bounds.Size, _window.Navigation.Bounds.Width);

    private bool Visible => _window.IsVisible && _window.WindowState != WindowState.Minimized;
    private bool CanMove => Visible && !_model.ReducedMotion;

    internal void UpdateMotion()
    {
        _about.UpdateMotion(CanMove && _model.About && !_model.ViewingGame && !_window.WelcomeVisible, _model.ReducedMotion);
        if (!CanMove && _rail.Moving)
        {
            _rail.Settle();
            Draw();
        }
    }

    // Committed pages and Settings sections share the same draw and spring.
    internal void Select()
    {
        if (_rail.Moving) Advance();
        _rail.Select();
        _selection = true;
    }

    internal void Align(Point center, double rowHeight)
    {
        double radius = rowHeight / 2 + 1;
        if (_placed && !_selection && center == TargetCenter && radius == _radius) return;
        _radius = radius;
        _indicator.Width = _indicator.Height = radius * 2;
        TargetCenter = center;
        bool animate = _placed && CanMove && (_selection || _rail.Moving || _model.Settings);
        _rail.Move(center.Y, _selection && _placed, animate);
        _placed = true;
        _selection = false;
        if (!_pending) _last = Stopwatch.GetTimestamp();
        Draw();
    }

    private void Draw()
    {
        _position.X = TargetCenter.X - _radius;
        _position.Y = _rail.Position - _radius;
        _indicator.Angle = _rail.Rotation;
        _indicator.SetOutline(_rail.Outline);
        if (!_rail.Moving || _pending) return;
        _pending = true;
        _window.RequestAnimationFrame(Tick);
    }

    private void Tick(TimeSpan _)
    {
        _pending = false;
        if (!_rail.Moving || _window.Lifetime.IsCancellationRequested) return;
        Advance();
        Draw();
    }

    private void Advance()
    {
        long now = Stopwatch.GetTimestamp();
        _rail.Advance(Stopwatch.GetElapsedTime(_last, now).TotalSeconds);
        _last = now;
    }

    internal static void AddRoles(Dictionary<string, IBrush> targets, Color surface, Color accent, Color primary)
    {
        Color Blend(Color to, double amount)
        {
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
            return Color.FromRgb(Mix(surface.R, to.R), Mix(surface.G, to.G), Mix(surface.B, to.B));
        }

        // Follow the light/dark accent just far enough to separate the
        // selected silhouette from the rail while retaining a readable icon.
        var rail = Blend(accent, .095);
        var background = MainWindow.Luminance(rail) + .05;
        var indicator = primary;
        for (int i = 1; i < 100; ++i)
        {
            var color = Blend(primary, .01 * i);
            var ratio = (MainWindow.Luminance(color) + .05) / background;
            if (ratio > 1 / 3.05 && ratio < 3.05) continue;
            indicator = color;
            break;
        }
        targets["ExpressiveSurface"] = new SolidColorBrush(Blend(accent, .063));
        targets["ExpressiveRail"] = new SolidColorBrush(rail);
        targets["ExpressiveSecondaryContainer"] = new SolidColorBrush(Blend(accent, .16));
        targets["ExpressivePrimaryContainer"] = new SolidColorBrush(Blend(accent, .29));
        targets["ExpressiveIndicator"] = new SolidColorBrush(indicator);
        targets["ExpressivePrimary"] = new SolidColorBrush(primary);
        targets["ExpressiveOnPrimary"] = MainWindow.Contrast(primary);
    }
}
