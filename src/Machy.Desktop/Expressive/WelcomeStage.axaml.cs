using System.ComponentModel;
using System.Diagnostics;
using System.Numerics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Machy.Desktop.Views;

namespace Machy.Desktop.Expressive;

public partial class WelcomeStage : WelcomeOverlay
{
    private readonly SpringValue _position, _exit;
    private readonly Vector2[] _outline = new Vector2[Contours.Segments * 3];
    private readonly Vector2[] _hello = Shape("Cookie9Sided"), _profile = Shape("Clover4Leaf");
    private readonly List<SpringValue> _marks = [];
    private readonly TranslateTransform _lift = new();
    private readonly RotateTransform _paw = new();
    private double _lastMorph = -1;
    private long _greeting;
    private bool _waving, _framePending;
    private ViewModels.MainViewModel? _model;

    private static Vector2[] Shape(string name) => Contours.Eligible.Single(s => s.Name == name).Points;

    public WelcomeStage()
    {
        InitializeComponent();
        Connect(new(Chrome, Nickname, Portrait, Photo, DefaultPicture, Choices, Previous, Continue, SkipButton, Advance, Warning, Problem));
        _position = new(this, 23, Draw);
        _exit = new(this, 35, Fade);
        _ = new WheelMotion(GameScroll, () => !Model.ReducedMotion);
        foreach (string shape in new[] { "Flower", "Cookie6Sided", "Sunny", "Clover4Leaf", "SoftBurst" }) AddStamp(shape);
        AddStop("Meet your sidebar", "Use the Machy icon to open or fold the sidebar. From here you can browse games, arrange widgets and visit your profile.");
        AddStop("Explore Advanced", "Advanced opens a second sidebar for Player builds, mods and activity. The back arrow takes you to the main menu.");
        AddStop("Make Machy yours", "Choose a colour theme or reduce motion in Appearance. You can replay this tour anytime from About Machy.");
        Photo.PropertyChanged += (_, e) =>
        {
            if (e.Property == Image.SourceProperty && Photo.Source != null) PhotoLabel.Text = "Change picture";
        };
        SizeChanged += (_, e) => Fit(e.NewSize);
        Loaded += (_, _) =>
        {
            _model = Model;
            _model.PropertyChanged += MotionChanged;
            Main.PropertyChanged += WindowChanged;
        };
        DetachedFromVisualTree += (_, e) =>
        {
            if (_model != null) _model.PropertyChanged -= MotionChanged;
            _model = null;
            if (e.Root is MainWindow main) main.PropertyChanged -= WindowChanged;
            StopWave();
        };
    }

    private void Fit(Size size)
    {
        double amount = Math.Clamp(Math.Min((size.Width - 720) / 440, (size.Height - 590) / 215), 0, 1);
        double gap = 20 + 16 * amount;
        Layout.Margin = new Thickness(gap, 60 + 10 * amount, gap, gap);
        Layout.RowSpacing = 14 + 8 * amount;
        StageCard.CornerRadius = new(34 + 18 * amount);
        Copy.Margin = new(30 + 32 * amount, 0, 10 + 10 * amount, 0);
        Opening.FontSize = 32 + 16 * amount;
        Wordmark.FontSize = 66 + 36 * amount;
        Wordmark.LetterSpacing = -3 - 2 * amount;
        Wordmark.Margin = new(-2, -7 - 5 * amount, 0, 0);
        Games.Margin = new Thickness(14 + 20 * amount);
        Resources["PickRadius"] = SurfaceGeometry.NestedRadius(StageCard.CornerRadius.TopLeft, Games.Margin.Left + 3, 22, 68);
        GamePrompt.FontSize = 25 + 12 * amount;
        foreach (var stamp in Stamps.Children) stamp.Width = stamp.Height = 29 + 13 * amount;
    }

    private void AddStamp(string name)
    {
        var hollow = new Ellipse { StrokeThickness = 2, Margin = new(4) };
        hollow.Bind(Ellipse.StrokeProperty, this.GetResourceObservable("Ring"));
        var fill = new ContourView();
        fill.SetOutline(Shape(name));
        fill.Bind(ContourView.FillProperty, this.GetResourceObservable("ExpressivePrimary"));
        var check = new Glyph { Kind = "Check", Width = 18, Height = 18 };
        check.Bind(Glyph.ForegroundProperty, this.GetResourceObservable("ExpressiveOnPrimary"));
        var scale = new ScaleTransform();
        var mark = new Grid { Children = { fill, check }, RenderTransform = scale };
        Stamps.Children.Add(new Grid { Children = { hollow, mark } });
        _marks.Add(new(this, 28, t =>
        {
            mark.Opacity = t;
            hollow.Opacity = 1 - t;
            fill.Angle = -42 * (1 - t);
            scale.ScaleX = scale.ScaleY = .56 + .44 * t;
        }));
    }

    private void AddStop(string heading, string detail)
    {
        var title = new TextBlock
        {
            Text = heading, FontSize = 27, FontWeight = FontWeight.Bold, LetterSpacing = -.8, TextWrapping = TextWrapping.Wrap
        };
        var text = new TextBlock { Text = detail, FontSize = 16, LineHeight = 23, TextWrapping = TextWrapping.Wrap };
        text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("Secondary"));
        var stop = new StackPanel { Spacing = 8, Children = { title, text }, RenderTransform = new TranslateTransform() };
        Stops.Children.Add(stop);
    }

    protected override void PreviewName(string name) => PreviewNameLabel.Text = name.Length == 0 ? "Your nickname" : name;

    protected override void SelectionChanged(int count)
    {
        Counter.Text = $"Pick 3 to 5 games   ·   {count} selected";
        for (int i = 0; i < _marks.Count; i++)
        {
            int goal = i < count ? 1 : 0;
            var mark = _marks[i];
            if (goal != mark.Target || !mark.Moving || Model.ReducedMotion)
                mark.Move(goal, !Model.ReducedMotion && mark.Target != goal);
        }
    }

    protected override void Present(Stage stage)
    {
        bool tour = stage >= Stage.Sidebar;
        if (tour)
        {
            TourStep.Text = $"Quick tour   ·   {(int)(stage - Stage.Sidebar) + 1} of 3";
            StopIcon.Kind = stage switch { Stage.Sidebar => "Home", Stage.Advanced => "Layers", _ => "Settings" };
            SkipTour.IsVisible = stage != Stage.Settings;
            Advance.Content = stage == Stage.Settings ? "Go to Home" : "Next";
        }
        else
        {
            Step.Text = $"Setup   ·   {(int)stage + 1} of 3";
            ContinueLabel.Text = stage switch
            {
                Stage.Welcome => "Get started", Stage.Games => "Take the tour", _ => "Continue"
            };
            AutomationProperties.SetName(Continue, ContinueLabel.Text);
            if (stage == Stage.Games)
            {
                GamePrompt.Text = NameInput.Length <= 16 ? $"What do you play, {NameInput}?" : "Which games do you like?";
                LocalNote.Text = Model.Personalize ? "Your picks help shape For you on this device." :
                    "Personalization is off. Your picks stay on this device.";
            }
        }

        // Change focus and input immediately. Drawing can still be catching up.
        Activate(Setup, !tour);
        Activate(Tour, tour);
        Activate(Identity, stage == Stage.Identity);
        Activate(Games, stage == Stage.Games);
        _position.Move((int)stage, !Model.ReducedMotion && (_position.Moving || _position.Target != (int)stage));
        if (stage == Stage.Welcome && !Model.ReducedMotion && !_waving) Wave();
    }

    private static void Activate(Control view, bool active)
    {
        if (active) view.IsVisible = true;
        view.IsHitTestVisible = active;
        KeyboardNavigation.SetTabNavigation(view, active ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.None);
    }

    private void Draw(double position)
    {
        double profile = Math.Clamp(position, 0, 1);
        double games = Math.Clamp(position - 1, 0, 1);
        double tour = Math.Clamp(position - 2, 0, 1);
        ShowLayer(Setup, 1 - tour, Current < Stage.Sidebar);
        ShowLayer(Tour, tour, Current >= Stage.Sidebar);
        ShowLayer(Games, TextOpacity(games), Current == Stage.Games);
        ShowLayer(Spread, TextOpacity(1 - games), Current < Stage.Games);
        ShowLayer(Landscape, 1 - games);
        ShowLayer(Identity, TextOpacity(profile), Current == Stage.Identity);
        ShowLayer(Profile, profile);
        ShowLayer(Intro, TextOpacity(1 - profile));
        ShowLayer(Greeting, 1 - profile);
        Progress.Width = 32 * (1 + profile + games);

        if (_lastMorph != profile)
        {
            _lastMorph = profile;
            for (int i = 0; i < _outline.Length; i++)
                _outline[i] = Vector2.Lerp(_hello[i], _profile[i], (float)profile);
            Bloom.SetOutline(_outline);
            Bloom.Angle = 6 + 84 * profile;
        }
        for (int i = 0; i < Stops.Children.Count; i++)
        {
            var stop = Stops.Children[i];
            double distance = Math.Clamp(position - 3 - i, -1, 1);
            ShowLayer(stop, TextOpacity(1 - Math.Abs(distance)), Current == Stage.Sidebar + i);
            ((TranslateTransform)stop.RenderTransform!).X = -24 * distance;
        }
    }

    // Let outgoing type clear before the next prompt takes the same space.
    private static double TextOpacity(double weight) => Math.Max(0, 2 * weight - 1);

    private static void ShowLayer(Control control, double opacity, bool active = false)
    {
        control.IsVisible = active || opacity > 0;
        control.Opacity = opacity;
    }

    private void Wave()
    {
        if (Machi.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
            .FirstOrDefault(p => p.Name == "WavePaw") is { } paw) paw.RenderTransform = _paw;
        Machi.RenderTransform = _lift;
        _greeting = Stopwatch.GetTimestamp();
        _waving = true;
        ScheduleWave();
    }

    private void ScheduleWave()
    {
        if (_framePending) return;
        _framePending = true;
        Main.RequestAnimationFrame(WaveFrame);
    }

    private void WaveFrame(TimeSpan _)
    {
        _framePending = false;
        if (!_waving || !this.IsAttachedToVisualTree()) return;
        if (!Greeting.IsEffectivelyVisible) { StopWave(); return; }
        double elapsed = Stopwatch.GetElapsedTime(_greeting).TotalSeconds;
        double t = Math.Clamp((elapsed - .23) / 1.16, 0, 1);
        double lift = Math.Min(elapsed / .88, 1);
        _lift.Y = -19 * Math.Sin(lift * Math.PI * 2) * Math.Pow(1 - lift, 2);
        _paw.Angle = 14 * Math.Sin(t * Math.PI * 4) * Math.Sin(t * Math.PI);
        if (t < 1) ScheduleWave();
        else StopWave();
    }

    private void StopWave()
    {
        _waving = false;
        _lift.Y = _paw.Angle = 0;
    }

    private void MotionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Model.ReducedMotion) && Model.ReducedMotion) Settle();
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty && Main.WindowState == WindowState.Minimized) Settle();
    }

    private void Settle()
    {
        StopWave();
        _position.Move(_position.Target, false);
        foreach (var mark in _marks) mark.Move(mark.Target, false);
        if (_exit.Moving) _exit.Move(1, false);
    }

    protected override void Dismiss() => _exit.Move(1, true);

    private void Fade(double progress)
    {
        if (!this.IsAttachedToVisualTree()) return;
        Opacity = Main.TourShade.Opacity = 1 - progress;
        if (progress == 1) Main.TourPage(ViewModels.Section.Home, finished: true);
    }
}
