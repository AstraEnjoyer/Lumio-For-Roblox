using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Threading;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

internal sealed class HomeController(MainWindow window, MainViewModel model)
{
    private readonly DispatcherTimer _slideshow = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private bool _slideshowEligible;
    private long _lastSlideTick;
    private readonly SlideNavigation _slides = new();
    private TranslateTransform _featureShift = new();
    private readonly TranslateTransform _gridShift = new();
    private readonly HomeBackdrop _backdrop = new(window, model);
    private bool _refreshQueued;
    private double _landingOffset;

    internal void SwitchHistory(bool open)
    {
        if (open == window.HomeView.InHistory) return;
        if (open) _landingOffset = window.Scroll.Offset.Y;
        window.StopScrolling();
        _backdrop.ClearHover();
        window.HomeView.ShowHistory(open);
        if (!model.Home || model.ViewingGame) return;
        window.Scroll.UpdateLayout();
        window.Scroll.Offset = new Vector(0, open ? 0 : _landingOffset);
        RevealLibrary();
        window.ScheduleThumbnails();
        if (open && !model.ReducedMotion) window.Motion.FlyIn(window.HomeView.History, 0);
        if (!open) QueueFeatureUpdate();
    }

    internal void Attach()
    {
        var expiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        expiry.Tick += (_, _) => model.Browse.ExpireThumbnails(Environment.TickCount64);
        window.Opened += (_, _) => expiry.Start();
        window.Closed += (_, _) => expiry.Stop();
        window.HomeView.HistoryRequested += SwitchHistory;
        window.HomeView.HistoryFiltered += () =>
        {
            if (!model.Home || model.ViewingGame) return;
            window.StopScrolling();
            window.Scroll.Offset = default;
            window.ScheduleThumbnails();
        };
        _backdrop.Attach();
        if (window.HomeView.Stage is { } stage) _featureShift = stage.Parallax;
        else window.HomeView.FeatureCopy.RenderTransform = _featureShift;
        window.HomeView.Library.RenderTransform = _gridShift;
        window.HomeView.Front.SizeChanged += (_, _) => SizeHero();
        if (window.HomeView.Stage == null)
        {
            _slides.Attach(window.HomeView.SlideControls);
            window.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
            {
                if (model.Home && !model.ViewingGame && !window.HomeView.InHistory && window.HomeView.SlideControls.IsHitTestVisible)
                    window.HomeView.TrackArrows(e.GetPosition(window.HomeView.SlideControls));
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            window.PointerExited += (_, _) => window.HomeView.TrackArrows(null);
        }
        window.HomeView.StepRequested += Advance;
        window.HomeView.BrowseRequested += () => window.ScrollTo(window.HomeView.Front.Bounds.Height);
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty ||
                e.Property == Window.IsActiveProperty)
                UpdateSlideshow();
        };

        _slideshow.Tick += (_, _) =>
        {
            var now = Stopwatch.GetTimestamp();
            double seconds = Stopwatch.GetElapsedTime(_lastSlideTick, now).TotalSeconds;
            _lastSlideTick = now;
            if (!window.LiveHome || !window.IsActive || model.AwaitingLaunch || window.HomeView.Paused ||
                window.HomeView.Interacting || !window.SidebarCollapsed || window.WelcomeVisible) return;
            window.HomeView.UpdateMeter(false, Math.Min(seconds, .25));
            if (window.HomeView.Progress >= 1) Advance(1);
        };
        window.Scroll.SizeChanged += (_, _) =>
        {
            if (window.HomeView.Stage != null && window.Scroll.Bounds.Height > 0)
            {
                window.HomeView.Front.Height = window.HomeView.Library.MinHeight = window.Scroll.Bounds.Height;
                SizeHero();
            }
            if (model.Browse.SupportsCharts && !window.HomeView.HasFeature && window.Scroll.Bounds.Height > 0)
                window.HomeView.Present(null, window.Scroll.Bounds.Height, model.ReducedMotion);
            QueueFeatureUpdate();
        };
        window.Scroll.ScrollChanged += (_, e) =>
        {
            if (e.OffsetDelta.Y < 0) _backdrop.ScrollingUp();
            var previousShift = _gridShift.Y;
            RevealLibrary();
            if (e.OffsetDelta.Y > 0 && window.LiveHome && window.HomeView.HasFeature && !model.ReducedMotion && !window.RestoringHome)
                window.HomeView.RevealRows(window, window.Scroll, e.OffsetDelta.Y + previousShift - _gridShift.Y);
        };
        window.Loaded += (_, _) => RefreshFeature();
        model.Browse.ArtworkChanged += QueueFeatureUpdate;
        model.Browse.VisibleGames.CollectionChanged += (_, _) => QueueFeatureUpdate();
        model.Browse.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DiscoveryViewModel.Recent))
                window.HomeView.UpdateRecent(model.Browse.Recent, window.Classes.Contains("narrow"));
            if (e.PropertyName is nameof(DiscoveryViewModel.Recent) or nameof(DiscoveryViewModel.Loading)
                or nameof(DiscoveryViewModel.Displayed) or nameof(DiscoveryViewModel.SlopMode)
                or nameof(DiscoveryViewModel.Heading)) QueueFeatureUpdate();
        };
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.Page) or nameof(MainViewModel.Experience))
            {
                _backdrop.ClearHover();
                if (!model.Home || model.ViewingGame)
                {
                    _slideshowEligible = false;
                    _slideshow.Stop();
                    _backdrop.ClearArt();
                }
                else QueueFeatureUpdate();
            }
            if (e.PropertyName is nameof(MainViewModel.ReducedMotion) or nameof(MainViewModel.Dark))
                QueueFeatureUpdate();
        };
        window.Closed += (_, _) =>
        {
            _slideshow.Stop();
            model.Browse.ArtworkChanged -= QueueFeatureUpdate;
        };
    }

    internal void SizeHero()
    {
        if (window.HomeView.Stage is { } stage)
        {
            double gutter = Math.Max(0, (window.Scroll.Bounds.Width - window.HomeView.Front.Bounds.Width) / 2
                - window.ContentArea.Margin.Left);
            stage.Margin = new Thickness(Math.Max(0, window.Navigation.Bounds.Width - 66 - gutter), 0, 0, 0);
            return;
        }
        _featureShift.X = Math.Clamp(window.Navigation.Bounds.Width - 66, 0, 165);
        window.HomeView.Previous.Margin = new Thickness(_featureShift.X, 0, 0, 0);
        window.HomeView.Caption.MaxWidth = Math.Clamp(window.HomeView.Front.Bounds.Width - _featureShift.X - 124, 240, 680);
    }

    private void QueueFeatureUpdate()
    {
        if (_refreshQueued || window.Lifetime.IsCancellationRequested) return;
        _refreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            if (!window.Lifetime.IsCancellationRequested) RefreshFeature();
        }, DispatcherPriority.Loaded);
    }

    private void RefreshFeature()
    {
        if (!model.Home || model.ViewingGame || window.Scroll.Bounds.Height <= 0) return;
        if (window.HomeView.InHistory)
        {
            window.HomeView.RefreshHistory();
            _backdrop.UpdateArt();
            window.ScheduleThumbnails();
            return;
        }
        var deck = window.HomeView.Rotation;
        deck.Update(model.Browse, chooseLoaded: !window.HomeView.HasFeature);
        // Reserve the viewport before artwork arrives, even if the user has already scrolled.
        var current = deck.Current is { HasThumbnail: true } ready ? ready : null;
        var reveal = window.HomeView.Stage == null && current != null && !window.HomeView.HasFeature && window.HomeView.Waiting.IsVisible;
        window.HomeView.Present(current, window.Scroll.Bounds.Height, model.ReducedMotion);
        if (reveal && !model.ReducedMotion && window.Scroll.Offset.Y < 1)
            _backdrop.ChangeArt(current!, 0, reveal: true);
        RevealLibrary();
        window.ScheduleThumbnails();
    }

    internal bool SlideWheel(PointerWheelEventArgs e) =>
        !window.HomeView.InHistory && model.Home && !model.ViewingGame && window.HomeView.HasFeature &&
        window.HomeView.Rotation.Multiple && window.Scroll.Offset.Y <= 1 && _slides.Wheel(e, Advance);

    private void Advance(int direction)
    {
        if (!window.HomeView.HasFeature || !window.HomeView.Rotation.Step(direction)) return;
        _slideshow.Stop();
        var next = window.HomeView.Rotation.Current!;
        window.HomeView.Present(next, window.Scroll.Bounds.Height, model.ReducedMotion, direction);
        if (window.HomeView.Stage == null) _backdrop.ChangeArt(next, direction);
        RevealLibrary();
        window.ScheduleThumbnails();
    }

    // Scrub both layers from the actual viewport position. Wheel, drag, touch and
    // scrolling back up all follow exactly the same curve, without queued animations.
    internal static double ScrollReveal(double position) => position * position * (3 - 2 * position);

    private void RevealLibrary()
    {
        if (!model.Home || model.ViewingGame) return;
        var hero = window.HomeView.HasStage && !window.HomeView.InHistory;
        double position = hero ? Math.Clamp(window.Scroll.Offset.Y / Math.Max(1, window.Scroll.Bounds.Height), 0, 1) : 1;
        var reveal = ScrollReveal(position);
        var animate = hero && !model.ReducedMotion;
        if (window.HomeView.Stage is { } stage)
        {
            stage.Reveal(animate ? reveal : 0);
        }
        else
        {
            if (position >= .55) window.HomeView.TrackArrows(null);
            window.HomeView.FeatureCopy.Opacity = animate ? 1 - Math.Min(1, reveal * 1.7) : 1;
            window.HomeView.SlideControls.Opacity = window.HomeView.FeatureCopy.Opacity;
            window.HomeView.FeatureCopy.IsHitTestVisible = window.HomeView.SlideControls.IsHitTestVisible = !hero || position < .55;
            window.HomeView.BrowseGames.Opacity = animate ? 1 - Math.Min(1, position * 1.5) : 1;
        }
        MoveLayers(_featureShift, _gridShift, position * window.Scroll.Bounds.Height, reveal, animate);
        window.HomeView.Library.Opacity = animate ? .44 + .56 * Math.Min(1, reveal * 1.5) : 1;
        _slideshowEligible = animate && window.HomeView.HasFeature && position < .01 &&
            (window.HomeView.Stage?.CanStep ?? window.HomeView.Rotation.Multiple);
        UpdateSlideshow();
        _backdrop.Reveal(position, reveal);
    }

    internal static void MoveLayers(TranslateTransform feature, TranslateTransform grid, double offset, double reveal, bool animate)
    {
        feature.Y = animate ? offset * .36 : 0;
        grid.Y = animate ? 52 * (1 - reveal) : 0;
    }

    private void UpdateSlideshow()
    {
        if (!_slideshowEligible || !window.IsVisible || !window.IsActive ||
            window.WindowState == WindowState.Minimized || window.Lifetime.IsCancellationRequested)
        {
            _slideshow.Stop();
            return;
        }
        if (_slideshow.IsEnabled) return;
        // Keep the current slide and meter, excluding time spent in the background.
        _lastSlideTick = Stopwatch.GetTimestamp();
        _slideshow.Start();
    }
}
