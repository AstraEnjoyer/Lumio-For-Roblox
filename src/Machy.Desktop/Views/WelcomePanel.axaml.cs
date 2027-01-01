using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Machy.Core;
using Machy.Desktop.Services;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

public partial class WelcomePanel : UserControl
{
    private enum Stage { Welcome, Identity, Games, Sidebar, Advanced, Settings }
    private Stage _stage;
    private MainWindow Main => (MainWindow)TopLevel.GetTopLevel(this)!;
    private MainViewModel Model => (MainViewModel)DataContext!;
    private readonly Dictionary<CheckBox, long> _games = [];
    private byte[]? _crop;
    private int _animation;
    private bool _picking, _closing;

    public WelcomePanel()
    {
        InitializeComponent();
        Nickname.TextChanged += (_, _) => UpdateActions();
        Loaded += (_, _) =>
        {
            SizeGlyph.Kind = Main.SizeIcon.Kind;
            Nickname.Text = Model.DisplayName;
            Show(Stage.Welcome);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            ++_animation;
            (Photo.Source as Bitmap)?.Dispose();
            Photo.Source = null;
        };
    }

    private void Show(Stage stage)
    {
        _stage = stage;
        Warning.IsVisible = false;
        Wordmark.IsVisible = Sky.IsVisible = Setup.IsVisible = stage < Stage.Sidebar;
        Tour.IsVisible = !Setup.IsVisible;
        Intro.IsVisible = stage == Stage.Welcome;
        Identity.IsVisible = stage == Stage.Identity;
        Games.IsVisible = stage == Stage.Games;
        Trail.IsVisible = Planes.IsVisible = !Games.IsVisible;
        if (Games.IsVisible)
        {
            GamePrompt.Text = NameInput.Length <= 16 ? $"What do you play, {NameInput}?" : "Which games do you like?";
            Main.TourShade.IsVisible = false;
        }
        Previous.IsVisible = stage != Stage.Welcome;
        ContinueLabel.Text = stage switch
        {
            Stage.Welcome => "Get started",
            Stage.Games => "Take the tour",
            _ => "Continue"
        };
        if (Identity.IsVisible && Photo.Source == null)
        {
            var path = ProfileArt.FileName(Model.ProfileFolder, false);
            if (File.Exists(path))
            {
                try { SetPhoto(new Bitmap(path)); }
                catch (Exception) { Warn("Couldn’t open your picture. You can choose another."); }
            }
        }
        if (Games.IsVisible && _games.Count == 0) PopulateGames();
        if (Tour.IsVisible)
        {
            var (page, title, detail) = stage switch
            {
                Stage.Sidebar => (Section.Home, "Meet your sidebar",
                    "Use the Machy icon to open the sidebar. Find games on Home, arrange your widgets or visit your profile."),
                Stage.Advanced => (Section.Bootstrapper, "A closer look at Advanced",
                    "Advanced opens a second sidebar for Player builds, mods and activity. Use the back arrow to return to the main menu."),
                _ => (Section.Settings, "Make Machy yours",
                    "Choose a theme or reduce motion under Appearance. You can always replay this tour from About Machy.")
            };
            Main.TourPage(page);
            Step.Text = $"QUICK TOUR   ·   {(int)(stage - Stage.Sidebar) + 1} / 3";
            Headline.Text = title;
            Explanation.Text = detail;
            SkipTour.IsVisible = stage != Stage.Settings;
            Advance.Content = stage == Stage.Settings ? "Go to Home" : "Next";
        }
        UpdateActions();
        if (Identity.IsVisible) Nickname.Focus();
        else if (Games.IsVisible) _games.Keys.First(g => g.IsEnabled).Focus();
        else if (Tour.IsVisible) Advance.Focus();
        else Continue.Focus();
        Animate();
    }

    private void PopulateGames()
    {
        foreach (var game in Game.Catalog)
        {
            var pick = new CheckBox
            {
                Content = game.Name, IsChecked = Model.FavouritePlaces.Contains(game.PlaceId),
                Tag = game.Genre switch
                {
                    "Adventure" => "Gem", "Roleplay" => "Home", "Action" => "Bolt", "Horror" => "Moon",
                    "Simulation" => "Box", "Obby" => "Layers", "Fashion" => "Star", _ => "Gamepad"
                },
                Classes = { "pick" }
            };
            _games.Add(pick, game.PlaceId);
            pick.IsCheckedChanged += (_, _) => UpdateActions();
            Choices.Children.Add(pick);
        }
    }

    private string NameInput => Nickname.Text?.Trim() ?? "";
    private void UpdateActions()
    {
        if (_stage == Stage.Games)
        {
            int count = _games.Keys.Count(g => g.IsChecked == true);
            Counter.Text = $"Pick 3 to 5 games   ·   {count} selected";
            foreach (var pick in _games.Keys) pick.IsEnabled = count < 5 || pick.IsChecked == true;
            Continue.IsEnabled = count is >= 3 and <= 5;
        }
        else Continue.IsEnabled = _stage != Stage.Identity ||
            (!_picking && NameInput.Length > 0 && !NameInput.Any(char.IsControl));
    }

    private void NameKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !Continue.IsEnabled) return;
        e.Handled = true;
        Show(Stage.Games);
    }

    private void Next(object? sender, RoutedEventArgs e)
    {
        if (_stage == Stage.Settings) Finish();
        else Show(_stage + 1);
    }

    private void Back(object? sender, RoutedEventArgs e) => Show(_stage - 1);
    private void Skip(object? sender, RoutedEventArgs e) => SkipSetup();

    internal void SkipSetup()
    {
        if (_picking || _closing) return;
        if (Tour.IsVisible) Finish();
        else
        {
            if (Model.NeedsWelcome) Model.CompleteWelcome(Model.DisplayName, Model.FavouritePlaces.ToArray());
            CloseTour();
        }
    }

    private void Finish()
    {
        if (_crop != null)
        {
            try { ProfileArt.Save(Model.ProfileFolder, _crop, false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Warn("Couldn’t save your picture. Check folder permissions and try again.");
                return;
            }
        }
        var places = _games.Where(pair => pair.Key.IsChecked == true).Select(pair => pair.Value).ToArray();
        if (!Model.CompleteWelcome(NameInput, places))
        {
            Warn("Couldn’t save setup. Check folder permissions and try again.");
            return;
        }
        CloseTour();
    }

    private void CloseTour()
    {
        var main = Main;
        if (Model.ReducedMotion)
        {
            main.TourPage(Section.Home, finished: true);
            return;
        }

        _closing = true;
        IsEnabled = false;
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

    private void Warn(string message)
    {
        Problem.Text = message;
        Warning.IsVisible = true;
    }

    private void SetPhoto(Bitmap picture)
    {
        var old = Photo.Source as Bitmap;
        Photo.Source = picture;
        DefaultPicture.IsVisible = false;
        old?.Dispose();
    }

    private async void ChoosePicture(object? sender, RoutedEventArgs e)
    {
        if (_picking) return;
        _picking = true;
        Warning.IsVisible = false;
        Previous.IsEnabled = SkipButton.IsEnabled = Portrait.IsEnabled = false;
        UpdateActions();
        try
        {
            var crop = await ProfileArt.ChooseAsync(Main, false);
            if (crop == null || Parent == null) return;
            using var stream = new MemoryStream(crop);
            SetPhoto(new Bitmap(stream));
            _crop = crop;
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException error) { Warn(error.Message); }
        catch (Exception) { Warn("Couldn’t open this picture. Try another image."); }
        finally
        {
            _picking = false;
            Previous.IsEnabled = SkipButton.IsEnabled = Portrait.IsEnabled = true;
            UpdateActions();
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
            double delay = _stage == Stage.Welcome ? 155 : 45;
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
