using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Tests;

public sealed class StartupTests : Fixture
{
    [AvaloniaTheory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task StartupOnlyWarmsWithMotionAndPreservesUserSearch(bool reduced, bool performance, bool openSearch)
    {
        var model = new MainViewModel(Store, PlayerService)
        {
            ReducedMotion = reduced, MotionBlur = 70, PerformanceMode = performance
        };
        var window = new MainWindow(model);
        var panel = new StartupPanel(window, model, null);
        var warmed = false;
        var scrolled = false;
        panel.Layers.Children.CollectionChanged += (_, args) =>
        {
            if (args.NewItems?[0] is not Grid samples) return;
            var preview = samples.Children.OfType<StartupScroll>().Single();
            var viewport = preview.Children.OfType<ScrollViewer>().Single();
            viewport.ScrollChanged += (_, _) =>
            {
                if (viewport.Offset.Y <= 0) return;
                scrolled = preview.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("game"))
                    && preview.GetVisualDescendants().OfType<Image>().Any(i => i.Effect is BlurEffect)
                    && preview.GetVisualDescendants().OfType<ContentControl>().Any(c =>
                        c.RenderTransform is TranslateTransform { Y: > 0 } && c.Opacity is > 0 and < 1);
            };
        };
        window.Spotlight.LayoutUpdated += (_, _) =>
        {
            if (warmed || !window.Spotlight.IsVisible || model.Search.IsOpen) return;
            if (window.Spotlight.Sheet is not { Effect: BlurEffect, RenderTransform: TranslateTransform { Y: > 0 } }) return;
            warmed = true;
            if (openSearch) Dispatcher.UIThread.Post(() => model.Search.ShowCommand.Execute(null));
        };
        window.Show();
        try
        {
            for (int i = 0; i < 75 && panel.Parent != null; i++)
            {
                await Task.Delay(16);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Null(panel.Parent);
            Assert.Equal(!reduced && !performance, warmed);
            Assert.Equal(!reduced && !performance, scrolled);
            Assert.Equal(0, window.Scroll.Offset.Y);
            Assert.Empty(panel.Layers.GetVisualDescendants().OfType<StartupScroll>());
            Assert.Equal(openSearch, window.Spotlight.IsVisible);
            Assert.Equal(openSearch, model.Search.IsOpen);
            if (openSearch)
            {
                Assert.Empty(window.GetVisualDescendants().OfType<WelcomePanel>());
                Assert.True(model.NeedsWelcome);
            }
            Assert.Null(window.Spotlight.Sheet.Effect);
            Assert.Equal(1, window.Spotlight.Opacity);
            Assert.Null(window.PreferencesView.Content);
            Assert.True(model.Home);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HomeLeavesHiddenPagesEmptyAndEachVisitReusesItsControls()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var pages = window.Pages.GetLogicalDescendants().OfType<UserControl>().ToArray();
            (Section Section, UserControl Page)[] deferred =
            [
                (Section.Settings, window.PreferencesView),
                (Section.Profiles, pages.OfType<ProfilePage>().Single()),
                (Section.Graphics, pages.OfType<GraphicsOptions>().Single()),
                (Section.Activity, pages.OfType<ActivityPage>().Single())
            ];
            Assert.All(deferred, item => Assert.Null(item.Page.Content));
            Assert.Null(window.ExperienceView.Content);

            foreach (var (section, page) in deferred)
            {
                model.NavigateCommand.Execute(section);
                var content = Assert.IsAssignableFrom<Control>(page.Content);
                model.NavigateCommand.Execute(Section.Home);
                model.NavigateCommand.Execute(section);
                Assert.Same(content, page.Content);
            }

            model.NavigateCommand.Execute(Section.Home);
            Assert.Null(window.ExperienceView.Content);
            var card = model.Browse.Catalog.First();
            card.Open.Execute(null);
            var details = Assert.IsAssignableFrom<Control>(window.ExperienceView.Content);
            model.CloseExperience();
            model.Browse.Catalog.Last().Open.Execute(null);
            Assert.Same(details, window.ExperienceView.Content);
            Assert.Same(model.Experience, window.ExperienceView.DataContext);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SettingsSelectedBeforeShowLoadsWithSavedValues()
    {
        var model = new MainViewModel(Store, PlayerService)
        {
            ReducedMotion = true, MotionBlur = 42, Backdrop = 2, AcrylicStrength = 63, Page = Section.Settings
        };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(42, window.PreferencesView.MotionSlider.Value);
            Assert.Equal(63, window.PreferencesView.BlurSlider.Value);
            Assert.NotEmpty(window.PreferencesView.Fonts.Items);
            Assert.Null(window.ExperienceView.Content);
        }
        finally { window.Close(); }
    }
}
