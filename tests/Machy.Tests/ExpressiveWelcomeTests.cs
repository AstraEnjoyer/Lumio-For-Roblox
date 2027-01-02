using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Machy.Core;
using Machy.Desktop.Expressive;
using Machy.Desktop.Services;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Tests;

public partial class ExpressiveWindowTests
{
    [AvaloniaTheory]
    [InlineData(ColourScheme.Iris, Appearance.Light, 1180, 820)]
    [InlineData(ColourScheme.Snow, Appearance.Dark, 720, 590)]
    [InlineData(ColourScheme.Mono, Appearance.Dark, 920, 720)]
    public void ExpressiveWelcomeShowsDraftAndToursRealPages(ColourScheme scheme, Appearance mode, int width, int height)
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = (int)mode };
        model.Themes.Single(t => t.Family.Name == scheme).Choose.Execute(null);
        model.SetHighlightCommand.Execute(Highlight.Violet);
        var window = new MainWindow(model, expressive: true) { Width = width, Height = height };
        window.Show();
        try
        {
            window.ShowWelcome();
            Layout(window);
            var stage = Assert.Single(window.GetVisualDescendants().OfType<WelcomeStage>());
            Assert.Empty(window.GetVisualDescendants().OfType<WelcomePanel>());
            Assert.True(stage.Continue.IsFocused);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.False(model.Search.IsOpen);
            Capture(window, $"welcome-{scheme}");
            Click(window, stage.Continue);
            Assert.True(stage.Nickname.IsFocused);
            stage.Nickname.Text = "   ";
            Layout(window);
            Assert.False(stage.Continue.IsEnabled);
            stage.Nickname.Text = "  Milo  ";
            Layout(window);
            Assert.Equal("Milo", stage.PreviewNameLabel.Text);
            Assert.True(stage.Continue.IsEnabled);
            Assert.Empty(Store.Load().DisplayName);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Capture(window, $"identity-{scheme}");
            Press(window, PhysicalKey.Enter);
            var games = stage.Choices.Children.Cast<CheckBox>().ToArray();
            Assert.Equal(Game.Catalog.Length, games.Length);
            Assert.True(games[0].IsFocused);
            Press(window, PhysicalKey.Space);
            Click(window, games[1]);
            Assert.False(stage.Continue.IsEnabled);
            foreach (var game in games.Skip(2).Take(3)) Click(window, game);
            Assert.False(games[5].IsEnabled);
            Click(window, games[3]);
            Assert.True(games[5].IsEnabled);
            Assert.Contains("4 selected", stage.Counter.Text);
            window.MouseMove(new Point(4, 4));
            Capture(window, $"games-{scheme}");
            Assert.False(Store.Load().WelcomeComplete);
            Click(window, stage.Continue);
            Assert.True(model.Home);
            Assert.False(window.SidebarCollapsed);
            Capture(window, $"tour-{scheme}");
            Click(window, stage.TourBack);
            Assert.True(stage.Games.IsVisible);
            Assert.True(games[0].IsChecked);
            Assert.False(window.TourShade.IsVisible);
            Click(window, stage.Previous);
            Assert.Equal("Milo", stage.PreviewNameLabel.Text);
            Click(window, stage.Continue);
            Click(window, stage.Continue);
            Click(window, stage.Advance);
            Assert.True(model.IsAdvanced);
            Capture(window, $"advanced-{scheme}");
            Click(window, stage.Advance);
            Assert.True(model.Settings);
            Assert.False(stage.SkipTour.IsVisible);
            Assert.True(stage.Advance.IsFocused);
            Assert.False(Store.Load().WelcomeComplete);
            Capture(window, $"tour-settings-{scheme}");
            Click(window, stage.Advance);
            Assert.False(window.WelcomeVisible);
            Assert.True(window.SidebarCollapsed && model.Home);
            var saved = Store.Load();
            Assert.True(saved.WelcomeComplete);
            Assert.Equal("Milo", saved.DisplayName);
            Assert.Equal(new[] { 0, 1, 2, 4 }.Select(i => Game.Catalog[i].PlaceId), saved.FavouritePlaces);
            Assert.False(new MainViewModel(Store, PlayerService).NeedsWelcome);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ExpressiveWelcomeReplaysWithLocalPictureAndDistinguishesSkips()
    {
        var model = new MainViewModel(Store, PlayerService) { PerformanceMode = true, Personalize = false };
        using (var art = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Machy/Assets/Machy.png")))
            ProfileArt.Import(Root, art, false);
        var window = new MainWindow(model, expressive: true);
        window.Show();
        try
        {
            window.ShowWelcome();
            Layout(window);
            var first = window.GetVisualDescendants().OfType<WelcomeStage>().Single();
            Click(window, first.Continue);
            Assert.NotNull(first.Photo.Source);
            first.Nickname.Text = "Milo";
            Layout(window);
            Click(window, first.Continue);
            Assert.Contains("off", first.LocalNote.Text);
            foreach (var game in first.Choices.Children.Cast<CheckBox>().Take(3)) Click(window, game);
            Click(window, first.Continue);
            Click(window, first.SkipTour);
            Assert.Null(first.Parent);
            Assert.Null(first.Photo.Source);
            Assert.Equal("Milo", Store.Load().DisplayName);
            Assert.False(model.Personalize);
            model.Page = Section.About;
            Layout(window);
            Click(window, window.GetVisualDescendants().OfType<AboutPage>().Single().Replay);
            var replay = window.GetVisualDescendants().OfType<WelcomeStage>().Single();
            Click(window, replay.Continue);
            Assert.Equal("Milo", replay.Nickname.Text);
            Assert.NotNull(replay.Photo.Source);
            replay.Nickname.Text = "Different";
            Layout(window);
            Click(window, replay.Continue);
            Assert.Equal(3, replay.Choices.Children.Cast<CheckBox>().Count(c => c.IsChecked == true));
            Click(window, (CheckBox)replay.Choices.Children[4]);
            Press(window, PhysicalKey.Escape);
            Assert.Null(replay.Parent);
            Assert.Equal("Milo", Store.Load().DisplayName);
            Assert.Equal(3, Store.Load().FavouritePlaces.Length);
            Assert.True(model.Home);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ExpressiveWelcomeInterruptsStepsAndReleasesTheStartupCover()
    {
        var model = new MainViewModel(Store, PlayerService) { ThemeIndex = (int)Appearance.Dark };
        var window = new MainWindow(model, expressive: true);
        var startup = new StartupPanel(window, model, null);
        window.Show();
        try
        {
            async Task Until(Func<bool> done)
            {
                for (int i = 0; i < 120 && !done(); ++i)
                {
                    await Task.Delay(20);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    Layout(window);
                }
                Assert.True(done());
            }
            await Until(() => startup.Parent == null && window.WelcomeVisible);
            var stage = window.GetVisualDescendants().OfType<WelcomeStage>().Single();
            var paw = stage.Machi.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Name == "WavePaw");
            Assert.IsType<RotateTransform>(paw.RenderTransform);
            Click(window, stage.Continue);
            Click(window, stage.Previous);
            Click(window, stage.Continue);
            Assert.True(stage.Nickname.IsFocused);
            model.ReducedMotion = true;
            Layout(window);
            Assert.False(stage.Intro.IsVisible);
            Assert.Equal(1, stage.Identity.Opacity);
            Assert.Equal(0, ((RotateTransform)paw.RenderTransform!).Angle);
            model.ReducedMotion = false;
            Click(window, stage.SkipButton);
            await Until(() => !window.WelcomeVisible);
            Assert.True(Store.Load().WelcomeComplete);
            Assert.True(model.Home && window.SidebarCollapsed);
        }
        finally { window.Close(); }
    }
}
