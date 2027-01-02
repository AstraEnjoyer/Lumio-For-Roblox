using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

public partial class WelcomePanel : WelcomeOverlay
{
    private int _animation;

    public WelcomePanel()
    {
        InitializeComponent();
        Connect(new(Chrome, Nickname, Portrait, Photo, DefaultPicture, Choices, Previous, Continue, SkipButton, Advance, Warning, Problem));
        DetachedFromVisualTree += (_, _) => ++_animation;
    }

    protected override void SelectionChanged(int count) => Counter.Text = $"Pick 3 to 5 games   ·   {count} selected";

    protected override void Present(Stage stage)
    {
        Sky.IsVisible = Setup.IsVisible = stage < Stage.Sidebar;
        Tour.IsVisible = !Setup.IsVisible;
        Intro.IsVisible = stage == Stage.Welcome;
        Identity.IsVisible = stage == Stage.Identity;
        Games.IsVisible = stage == Stage.Games;
        Trail.IsVisible = Planes.IsVisible = !Games.IsVisible;
        if (Games.IsVisible)
        {
            GamePrompt.Text = NameInput.Length <= 16 ? $"What do you play, {NameInput}?" : "Which games do you like?";
        }
        ContinueLabel.Text = stage switch
        {
            Stage.Welcome => "Get started",
            Stage.Games => "Take the tour",
            _ => "Continue"
        };
        if (Tour.IsVisible)
        {
            var (title, detail) = stage switch
            {
                Stage.Sidebar => ("Meet your sidebar",
                    "Use the Machy icon to open the sidebar. Find games on Home, arrange your widgets or visit your profile."),
                Stage.Advanced => ("A closer look at Advanced",
                    "Advanced opens a second sidebar for Player builds, mods and activity. Use the back arrow to return to the main menu."),
                _ => ("Make Machy yours",
                    "Choose a theme or reduce motion under Appearance. You can always replay this tour from About Machy.")
            };
            Step.Text = $"QUICK TOUR   ·   {(int)(stage - Stage.Sidebar) + 1} / 3";
            Headline.Text = title;
            Explanation.Text = detail;
            SkipTour.IsVisible = stage != Stage.Settings;
            Advance.Content = stage == Stage.Settings ? "Go to Home" : "Next";
        }
        Animate();
    }

    protected override void Dismiss()
    {
        var main = Main;
        var run = ++_animation;
        var shift = new TranslateTransform();
        var content = Tour.IsVisible ? (Control)Bubble : Setup;
        content.RenderTransform = shift;
        var start = Stopwatch.GetTimestamp();
        main.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (run != _animation || main.Lifetime.IsCancellationRequested) return;
            double t = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 220);
            double fade = t * t * (3 - 2 * t);
            shift.Y = -16 * fade;
            main.Motion.Soften(content, 6 * fade);
            Opacity = main.TourShade.Opacity = 1 - fade;
            if (t < 1) main.RequestAnimationFrame(Frame);
            else main.TourPage(Section.Home, finished: true);
        }
    }

    private void Animate()
    {
        var main = Main;
        var model = Model;
        int run = ++_animation;
        var body = Tour.IsVisible ? (Control)Bubble : PageBody;
        var mascot = Tour.IsVisible ? Guide : Machi;
        var lift = new TranslateTransform();
        var buttons = new TranslateTransform();
        var bounce = new RotateTransform();
        var rise = new TranslateTransform();
        var shimmer = new ScaleTransform();
        var wave = new RotateTransform();
        if (Intro.IsVisible && Machi.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
            .FirstOrDefault(p => p.Name == "WavePaw") is { } paw) paw.RenderTransform = wave;
        body.RenderTransform = lift;
        Actions.RenderTransform = buttons;
        mascot.RenderTransform = new TransformGroup { Children = { bounce, rise } };
        Stars.RenderTransform = shimmer;
        // Time the greeting to the reveal of the startup cover.
        double lead = Intro.IsVisible && main.Shell.Child is Grid root &&
            root.Children.OfType<StartupPanel>().Any() ? 260 : 0;
        long start = Stopwatch.GetTimestamp();
        Frame(default);

        void Frame(TimeSpan _)
        {
            if (run != _animation || main.Lifetime.IsCancellationRequested) return;
            double ms = model.ReducedMotion ? 1500 : Math.Max(0, Stopwatch.GetElapsedTime(start).TotalMilliseconds - lead);
            double t = Math.Clamp(ms / 330, 0, 1);
            double rest = Math.Pow(1 - t, 3);
            lift.Y = rest * 22;
            body.Opacity = 1 - rest;
            main.Motion.Soften(body, 7 * rest);
            double delay = Current == Stage.Welcome ? 155 : 45;
            double fade = Math.Pow(1 - Math.Clamp((ms - delay) / 290, 0, 1), 3);
            Actions.Opacity = 1 - fade;
            buttons.Y = fade * 16;
            if (Intro.IsVisible || Tour.IsVisible)
            {
                double phase = Math.Min(ms / 860, 1);
                double spring = Math.Sin(phase * Math.PI * 3) * Math.Pow(1 - phase, 2);
                rise.Y = -spring * 19;
                bounce.Angle = -spring * 9;
                double glow = Math.Min(ms / 1100, 1);
                shimmer.ScaleX = shimmer.ScaleY = 1 - .38 * Math.Pow(1 - glow, 5) +
                    .065 * Math.Sin(glow * Math.PI * 2) * (1 - glow);
                Stars.Opacity = Math.Min(glow * 3, 1);
                // Two waves around the shoulder, easing back to the original pose.
                double greeting = Math.Clamp((ms - 310) / 1150, 0, 1);
                wave.Angle = 11 * Math.Sin(greeting * Math.PI * 4) * Math.Sin(greeting * Math.PI);
            }
            if (ms < (Intro.IsVisible ? 1460 : Tour.IsVisible ? 860 : 340)) main.RequestAnimationFrame(Frame);
        }
    }
}
