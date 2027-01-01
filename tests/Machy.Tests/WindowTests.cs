using Machy.Desktop.Services;
using Machy.Core;
using Machy.Desktop;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

[assembly: AvaloniaTestApplication(typeof(Machy.Tests.TestApp))]

namespace Machy.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class WindowTests : Fixture
{
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task HudHoverFadesOnlyTheThemeTint(bool light, bool mono)
    {
        var model = new MainViewModel(Store, PlayerService)
        {
            ReducedMotion = false, ThemeIndex = (int)(light ? Appearance.Light : Appearance.Dark)
        };
        if (mono) model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
        var main = new MainWindow(model);
        main.Show();
        try
        {
            main.Desktops.Edit();
            var editor = Assert.Single(main.Desktops.Editor!.Editors);
            editor.UpdateLayout();
            var search = editor.FindControl<Button>("Find")!;
            var layer = search.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "HoverLayer");
            Assert.Equal(0, layer.Opacity);
            foreach (var entering in new[] { true, false })
            {
                editor.MouseMove(entering ? search.TranslatePoint(new Point(20, 15), editor)!.Value : new Point(2, 2));
                double target = entering ? 1 : 0;
                for (int frame = 0; frame < 60; frame++)
                {
                    await Task.Delay(16);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Same(editor.Resources["Hover"], layer.Background);
                    Assert.Equal(0, Assert.IsAssignableFrom<ISolidColorBrush>(search.Background).Color.A);
                    if (layer.Opacity == target) break;
                }
                Assert.Equal(target, layer.Opacity);
            }
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public async Task HudFoldReversesAndWheelChangesDirection()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false };
        var main = new MainWindow(model);
        main.Show();
        try
        {
            main.Desktops.Edit();
            var editor = Assert.Single(main.Desktops.Editor!.Editors);
            var commands = editor.FindControl<StackPanel>("Commands")!;
            var list = editor.FindControl<ScrollViewer>("Choices")!;
            async Task Until(Func<bool> done)
            {
                for (int i = 0; i < 80 && !done(); i++)
                {
                    await Task.Delay(16);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    Dispatcher.UIThread.RunJobs();
                    editor.UpdateLayout();
                }
                Assert.True(done());
            }
            await Until(() => list.Bounds.Height > 0 && list.Extent.Height > list.Viewport.Height);
            var point = list.TranslatePoint(new Point(50, 50), editor)!.Value;
            editor.MouseMove(point);
            editor.MouseWheel(point, new Vector(0, -1));
            await Until(() => list.Offset.Y > 0);
            editor.MouseWheel(point, new Vector(0, 1));
            await Until(() => list.Offset.Y == 0);
            double wide = commands.Bounds.Width;
            ClickControl(editor, "Toggle toolbar");
            Assert.False(commands.IsHitTestVisible);
            await Until(() => !commands.IsVisible);
            Assert.True(editor.FindControl<Button>("Fold")!.IsVisible);
            ClickControl(editor, "Toggle toolbar");
            // Layout rounds to full width before the final animation frame releases the clip.
            await Until(() => commands.IsVisible && commands.Bounds.Width == wide && !commands.ClipToBounds);
            Assert.True(commands.IsHitTestVisible);
            Assert.Equal(1, commands.Opacity);
            Assert.Null(commands.Effect);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void HudShiftDragStartsOnlyAfterMovementAndResizeCanBeCancelled()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets, ReducedMotion = true };
        var main = new MainWindow(model) { Width = 820, Height = 630 };
        main.Show();
        try
        {
            Capture(main, "hud-compact");
            var card = main.GetVisualDescendants().OfType<Border>()
                .Single(c => AutomationProperties.GetName(c) == "Drag Performance");
            var start = card.TranslatePoint(new Point(80, 50), main)!.Value;
            main.MouseDown(start, MouseButton.Left, RawInputModifiers.Shift);
            main.MouseMove(start + new Vector(1, 1), RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
            Assert.Null(main.Desktops.Editor);
            main.MouseMove(start + new Vector(22, 15), RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
            var session = Assert.IsType<HudSession>(main.Desktops.Editor);
            var editor = Assert.Single(session.Editors);
            var item = Assert.IsType<HudItem>(session.Selected);
            Assert.Equal(MeterKind.Performance, item.Definition.Kind);
            var destination = new Point(490, 416);
            editor.MouseMove(destination, RawInputModifiers.LeftMouseButton);
            editor.MouseUp(destination, MouseButton.Left);
            Capture(editor, "hud-drop");
            Assert.InRange(((Vector)(editor.Face(item).Center - destination)).Length, 0, 18);
            var corner = editor.Face(item).BottomRight;
            editor.MouseDown(corner, MouseButton.Left);
            editor.MouseMove(corner + new Vector(52, 32), RawInputModifiers.LeftMouseButton);
            editor.MouseUp(corner + new Vector(52, 32), MouseButton.Left);
            Assert.True(item.Large);
            Click(editor, "Cancel");
            Assert.Null(main.Desktops.Editor);
            Assert.False(model.Meter(MeterKind.Performance).Enabled);
            Assert.Empty(main.Desktops.Windows);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void HudFailedWriteRetainsDraftAndAllowsRetry()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var main = new MainWindow(model);
        main.Show();
        try
        {
            main.Desktops.Edit();
            var session = main.Desktops.Editor!;
            var editor = Assert.Single(session.Editors);
            session.Add(editor, session.Items.Single(i => i.Definition.Kind == MeterKind.Keystrokes));
            var draft = session.Selected!.Position;
            var path = Path.Combine(Root, "preferences.json");
            if (File.Exists(path)) File.Move(path, path + ".bak");
            Directory.CreateDirectory(path);
            session.Save();
            Assert.Same(session, main.Desktops.Editor);
            Assert.True(editor.IsVisible);
            Assert.Equal(draft, session.Selected.Position);
            Assert.False(model.Meter(MeterKind.Keystrokes).Enabled);
            Directory.Delete(path);
            session.Save();
            Assert.Null(main.Desktops.Editor);
            Assert.Equal(draft, Store.Load().Tools.Meters[MeterKind.Keystrokes].Desktop);
        }
        finally { main.Close(); }
    }

    [Fact]
    public void HudCoordinatesRecoverFromTemporaryClampingAndRespectMixedDpi()
    {
        var size = new Size(290, 132);
        var original = new DesktopPosition(2170, 1230, false);
        foreach (var display in new HudDisplay[]
        {
            new(new(0, 0, 2560, 1600), 1), new(new(0, 0, 2048, 1536), 1.25),
            new(new(0, 0, 800, 600), 1), new(new(-1920, -60, 1920, 1080), 1.5),
            new(new(0, 0, 2560, 1600), 1)
        })
        {
            var face = display.Face(original, size);
            Assert.InRange(face.Right, 0, display.Size.Width);
            Assert.InRange(face.Bottom, 0, display.Size.Height);
            var saved = display.Position(face.Position, size, false);
            Assert.False(saved.Pinned);
            if (display.Area.Width == 2560) Assert.Equal(original, saved);
            else Assert.NotEqual(original, saved);
            Assert.Equal(face, display.Face(saved, size));
        }
        Assert.Equal((350d, (double?)400), HudDisplay.Snap(354, 100, 800, [], true));
        Assert.Equal((120d, (double?)120), HudDisplay.Snap(117, 60, 800, [(20, 96)], true));
        Assert.Equal((180d, (double?)210), HudDisplay.Snap(177, 60, 800, [(20, 140), (280, 410)], true));
        Assert.Null(HudDisplay.Snap(177, 60, 800, [(20, 140), (280, 410)], false).Guide);
    }

    [AvaloniaFact]
    public void HudEditsStayInTheDraftUntilSaveAndRestoreTheLauncher()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets, ReducedMotion = true };
        model.SetMusic(model.Music with { Docked = true });
        var music = model.Music;
        var main = new MainWindow(model);
        main.Show();
        try
        {
            Capture(main, "hud-entry");
            Click(main, "Edit desktop HUD");
            var session = Assert.IsType<HudSession>(main.Desktops.Editor);
            var editor = Assert.Single(session.Editors);
            Capture(editor, "hud-empty");
            ClickControl(editor, "Performance");
            var item = Assert.IsType<HudItem>(session.Selected);
            var initial = editor.Face(item);
            editor.MouseDown(initial.Center, MouseButton.Left);
            editor.MouseMove(initial.Center + new Vector(105, 42), RawInputModifiers.LeftMouseButton);
            editor.MouseUp(initial.Center + new Vector(105, 42), MouseButton.Left);
            Assert.NotEqual(initial, editor.Face(item));
            var x = item.Position!.X;
            Press(editor, PhysicalKey.ArrowRight);
            Assert.True(item.Position.X > x);
            ClickControl(editor, "Larger widget");
            ClickControl(editor, "Toggle always on top");
            Assert.True(item.Large);
            Assert.False(item.Position.Pinned);
            Capture(editor, "hud-selected");
            ClickControl(editor, "Search widgets");
            editor.FindControl<TextBox>("Query")!.Text = "mouse";
            Capture(editor, "hud-search");
            ClickControl(editor, "Mouse Motion");
            Assert.Empty(Store.Load().Tools.Meters);
            Assert.Empty(main.Desktops.Windows);
            model.ThemeIndex = (int)Appearance.Dark;
            ClickControl(editor, "HUD preferences");
            Capture(editor, "hud-preferences");
            ClickControl(editor, "Toggle toolbar");
            model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
            Capture(editor, "hud-mono");
            Click(editor, "Save layout");
            Assert.Null(main.Desktops.Editor);
            Assert.Equal(WindowState.Normal, main.WindowState);
            Assert.Equal(2, main.Desktops.Windows.Count());
            var saved = Store.Load().Tools;
            Assert.Equal(item.Position, saved.Meters[MeterKind.Performance].Desktop);
            Assert.True(saved.Meters[MeterKind.Performance].Large);
            Assert.NotNull(saved.Meters[MeterKind.Mouse].Desktop);
            Assert.Equal(music, saved.Music);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void HudCancelKeepsTrayLocksPinAndMusicDock()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.SetMusic(model.Music with { Docked = true });
        model.SetMeter(MeterKind.Mouse, new(Enabled: true, Locked: true, Desktop: new(190, 260, false)));
        var initial = model.Tools;
        var main = new MainWindow(model);
        main.Show();
        try
        {
            main.Hide();
            var live = Assert.Single(main.Desktops.Windows);
            main.Desktops.Edit();
            var session = main.Desktops.Editor!;
            var editor = Assert.Single(session.Editors);
            Assert.False(live.IsVisible);
            Capture(editor, "hud-tray");
            var locked = session.Items.Single(i => i.Locked);
            var center = editor.Face(locked).Center;
            editor.MouseDown(center, MouseButton.Left);
            editor.MouseMove(new(400, 332), RawInputModifiers.LeftMouseButton);
            editor.MouseUp(new(400, 332), MouseButton.Left);
            Assert.False(locked.Changed);
            ClickControl(editor, "Add HUD");
            ClickControl(editor, "Music Player");
            Capture(editor, "hud-music");
            editor.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Null(main.Desktops.Editor);
            Assert.False(main.IsVisible);
            Assert.True(live.IsVisible);
            Assert.False(live.Topmost);
            Assert.Equal(initial, model.Tools);
            Assert.True(Store.Load().Tools.Music.Docked);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void MachiFollowsTheThemeAndOnlyAppearsInEmptyListsAndAbout()
    {
        Store.Save(new Preferences { History = [new(DateTimeOffset.Now, "Test", "Entry")] });
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = (int)Appearance.Light };
        var window = new MainWindow(model) { Width = 720, Height = 590 };
        window.Show();
        try
        {
            IEnumerable<ContentControl> VisiblePoses() => window.GetVisualDescendants().OfType<ContentControl>()
                .Where(c => c.Classes.Contains("machi") && c.IsEffectivelyVisible);

            void CheckPose(string pose)
            {
                Capture(window, $"machi-{pose}");
                var illustration = Assert.Single(VisiblePoses());
                Assert.Contains(pose, illustration.Classes);
                Assert.False(illustration.IsHitTestVisible);
                var scarf = illustration.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                    .Where(p => p.Classes.Contains("scarf")).ToArray();
                Assert.NotEmpty(scarf);
                Assert.All(scarf, p => Assert.Same(window.Resources["SolidAccent"], p.Fill));
            }

            model.NavigateCommand.Execute(Section.About);
            CheckPose("wave");
            model.ThemeIndex = (int)Appearance.Dark;
            model.NavigateCommand.Execute(Section.Activity);
            window.UpdateLayout();
            Assert.Empty(VisiblePoses());
            model.ClearHistoryCommand.Execute(null);
            CheckPose("sleep");

            model.NavigateCommand.Execute(Section.Home);
            model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "zzznomatches";
            CheckPose("peek");
            model.Search.Query = "About Machy";
            window.UpdateLayout();
            Assert.Empty(VisiblePoses());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PerformanceModePreservesTheUsersMotionSettings()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, MotionBlur = 63 };
        model.PerformanceMode = true;
        Assert.True(model.ReducedMotion);
        Assert.Equal(0, model.MotionBlur);
        var again = new MainViewModel(Store, PlayerService);
        Assert.True(again.PerformanceMode);
        Assert.False(again.OfferPerformanceMode);
        var window = new MainWindow(again) { Width = 1120, Height = 780 };
        window.Show();
        try
        {
            Click(window, "Settings");
            ClickControl(window, "Go to Performance");
            Capture(window, "performance-section");
            Assert.True(again.PerformanceSection);
            ClickControl(window, "Performance mode");
            Assert.False(again.PerformanceMode);
            Assert.False(again.ReducedMotion);
            Assert.Equal(63, again.MotionBlur);
            Assert.False(new MainViewModel(Store, PlayerService).OfferPerformanceMode);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PerformanceSuggestionRequiresAChoice(bool accept)
    {
        Assert.Null(StartupPanel.Recommendation(8,0));
        Assert.Null(StartupPanel.Recommendation(8,8388608));
        Assert.NotNull(StartupPanel.Recommendation(2,8388608));
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, ThemeIndex = 1 };
        var window = new MainWindow(model);
        var panel = new StartupPanel(window, model, StartupPanel.Recommendation(8,4194304));
        window.Show();
        try
        {
            for (int i = 0; i < 40 && !panel.Suggestion.IsVisible; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Capture(window, "performance-suggestion");
            Assert.True(panel.Suggestion.IsVisible);
            Assert.False(model.PerformanceMode);
            ClickAt(window, accept ? panel.Enable : panel.Keep);
            Assert.Null(panel.Parent);
            Assert.Equal(accept, Store.Load().PerformanceMode);
            Assert.True(Store.Load().PerformancePromptAnswered);
            Assert.Single(window.GetVisualDescendants().OfType<WelcomePanel>());
        }
        finally { window.Close(); }
    }

    [Fact]
    public void WelcomePreservesExistingUsersAndKeepsProfileOutOfBackups()
    {
        Assert.False(Store.Load().WelcomeComplete);
        File.WriteAllText(Path.Combine(Root, "preferences.json"), "{}");
        var existing = Store.Load();
        Assert.True(existing.WelcomeComplete);
        var local = existing with { DisplayName = "Milo", FavouritePlaces = [1, 2, 3] };
        Assert.False((local with { FavouritePlaces = [1, 1, 2] }).IsValid());
        Assert.False((local with { FavouritePlaces = [0, 1, 2] }).IsValid());
        Assert.False((local with { DisplayName = new string('a', 33) }).IsValid());
        var path = Path.Combine(Root, "backup.json");
        PreferenceStore.Export(path, local);
        var exported = File.ReadAllText(path);
        Assert.DoesNotContain("Milo", exported);
        using var document = System.Text.Json.JsonDocument.Parse(exported);
        Assert.Empty(document.RootElement.GetProperty("FavouritePlaces").EnumerateArray());
        var restored = PreferenceStore.Import(path, local);
        Assert.Equal(local.DisplayName, restored.DisplayName);
        Assert.Equal(local.FavouritePlaces, restored.FavouritePlaces);
        Assert.False(PreferenceStore.Import(path, existing with { WelcomeComplete = false }).WelcomeComplete);
    }

    [AvaloniaTheory]
    [InlineData(ColourScheme.Classic, 0, 1180, 820)]
    [InlineData(ColourScheme.Snow, 1, 1180, 820)]
    [InlineData(ColourScheme.Mono, 1, 720, 590)]
    public void WelcomeGuidesThroughRealPagesAndReplaysWithoutLosingPicks(ColourScheme scheme, int theme, int width, int height)
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = theme };
        model.Themes.Single(t => t.Family.Name == scheme).Choose.Execute(null);
        var window = new MainWindow(model) { Width = width, Height = height };
        window.Show();
        try
        {
            window.ShowWelcome();
            Capture(window, "welcome-" + scheme);
            var panel = Assert.Single(window.GetVisualDescendants().OfType<WelcomePanel>());
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.False(model.Search.IsOpen);
            ClickAt(window, panel.Continue);
            Assert.False(panel.Continue.IsEnabled);
            panel.Nickname.Text = "  Milo  ";
            Capture(window, "identity-" + scheme);
            Assert.True(panel.Continue.IsEnabled);
            Press(window, PhysicalKey.Enter);
            var games = panel.Choices.Children.Cast<CheckBox>().ToArray();
            Assert.Equal(Game.Catalog.Length, games.Length);
            foreach (var game in games.Take(2)) ClickAt(window, game);
            Assert.False(panel.Continue.IsEnabled);
            foreach (var game in games.Skip(2).Take(3)) ClickAt(window, game);
            Assert.False(games[5].IsEnabled);
            ClickAt(window, games[4]);
            Assert.True(games[5].IsEnabled);
            Capture(window, "picks-" + scheme);
            Assert.False(Store.Load().WelcomeComplete);
            ClickAt(window, panel.Continue);
            Assert.False(window.SidebarCollapsed);
            Assert.True(model.Home);
            Capture(window, "sidebar-" + scheme);
            ClickAt(window, panel.Advance);
            Assert.True(model.IsAdvanced);
            Capture(window, "advanced-" + scheme);
            ClickAt(window, panel.Advance);
            Assert.True(model.Settings);
            Capture(window, "settings-" + scheme);
            ClickAt(window, panel.Advance);
            Assert.True(model.Home);
            Assert.True(window.SidebarCollapsed);
            Assert.Null(panel.Parent);
            var saved = Store.Load();
            Assert.True(saved.WelcomeComplete);
            Assert.Equal("Milo", saved.DisplayName);
            Assert.Equal(Game.Catalog.Take(4).Select(g => g.PlaceId), saved.FavouritePlaces);
            Assert.False(new MainViewModel(Store, PlayerService).NeedsWelcome);

            model.Page = Section.About;
            Capture(window, "about-" + scheme);
            Click(window, "Replay welcome tour");
            var replay = Assert.Single(window.GetVisualDescendants().OfType<WelcomePanel>());
            ClickAt(window, replay.Continue);
            Assert.Equal("Milo", replay.Nickname.Text);
            replay.Nickname.Text = "Other";
            ClickAt(window, replay.Continue);
            Assert.Equal(4, replay.Choices.Children.Cast<CheckBox>().Count(c => c.IsChecked == true));
            ClickAt(window, replay.Previous);
            Assert.Equal("Other", replay.Nickname.Text);
            Press(window, PhysicalKey.Escape);
            Assert.Null(replay.Parent);
            Assert.True(model.Home);
            Assert.Equal("Milo", Store.Load().DisplayName);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task StartupLayerLeavesAfterFirstFrames()
    {
        var model = new MainViewModel(Store, PlayerService) { ThemeIndex = 1 };
        var main = new MainWindow(model);
        var panel = new StartupPanel(main, model, null);
        main.Show();
        try
        {
            Capture(main, "startup-screen");
            for (int i = 0; i < 50 && panel.Parent != null; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Null(panel.Parent);
            var welcome = Assert.Single(main.GetVisualDescendants().OfType<WelcomePanel>());
            Capture(main, "welcome-startup");
            var paw = welcome.Machi.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Name == "WavePaw");
            Assert.IsType<RotateTransform>(paw.RenderTransform);
            ClickAt(main, welcome.SkipButton);
            for (int i = 0; i < 40 && welcome.Parent != null; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.True(Store.Load().WelcomeComplete);
            Assert.Null(welcome.Parent);
            Assert.True(main.IsVisible);
            Assert.False(model.PerformanceMode);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void StudioUpdatesThePreviewAndAdaptsToNarrowWindows()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets, ThemeIndex = 1, ReducedMotion = true };
        var window = new MainWindow(model) { Width = 1240, Height = 830 };
        window.Show();
        try
        {
            ClickControl(window, "Music Player settings");
            Capture(window, "studio-wide");
            var studio = Assert.Single(window.GetVisualDescendants().OfType<WidgetStudio>());
            var player = Assert.Single(studio.GetVisualDescendants().OfType<MusicPlayer>());
            ClickControl(window, "Start expanded");
            Capture(window, "studio-expanded");
            Assert.True(player.Expanded);
            Assert.True(Store.Load().Tools.Music.Expanded);
            window.Width = 720;
            window.Height = 590;
            Capture(window, "studio-small");
            Assert.True(studio.Bounds.Right <= window.Bounds.Width);
            Assert.All(studio.Children, c => Assert.InRange(c.Bounds.Right, 0, studio.Bounds.Width + 1));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void WidgetPaletteFollowsLauncherAcrossWindows()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, Page = Section.Widgets };
        model.SetMeter(MeterKind.Mouse, new(Enabled: true, Desktop: new(350, 260)));
        var main = new MainWindow(model) { Width = 1180, Height = 810 };
        main.Show();
        try
        {
            var overlay = Assert.Single(main.Desktops.Windows);
            var before = ((ISolidColorBrush)overlay.Resources["WidgetTint"]!).Color;
            model.Colours.Single(c => c.Value == Highlight.Teal).Choose!.Execute(null);
            Assert.NotEqual(before, ((ISolidColorBrush)overlay.Resources["WidgetTint"]!).Color);
            Assert.Same(main.Resources["WidgetTint"], overlay.Resources["WidgetTint"]);
            Capture(main, "themed-gallery");
            var previews = main.GetVisualDescendants().OfType<WidgetSky>().ToList();
            Assert.Equal(WidgetDefinition.All.Length, previews.Count);
            Assert.All(previews, sky => Assert.True(Assert.IsType<BlurEffect>(sky.Sample?.Effect).Radius > 0));
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void CoveredLauncherRejectsDesktopDropEvenWhenCoveredAtRelease()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.SetMeter(MeterKind.Mouse, new(Enabled: true, Desktop: new(350, 260)));
        var main = new MainWindow(model) { Width = 980, Height = 720 };
        main.Show();
        try
        {
            var overlay = Assert.Single(main.Desktops.Windows);
            var widget = Assert.Single(overlay.GetVisualDescendants().OfType<MeterWidget>());
            var size = new Size(widget.Width, widget.Height);
            bool exposed = true;
            var drag = new WidgetDrag((_, moving, _) => moving == overlay && exposed);
            drag.Move(main, widget, main.PointToScreen(new Point(300, 250)), new Point(25, 25), size);
            exposed = false;
            Assert.True(drag.Drop(main, MeterKind.Mouse, size));
            Assert.NotNull(model.Meter(MeterKind.Mouse).Desktop);
            Assert.Same(overlay, Assert.Single(main.Desktops.Windows));
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void DesktopDragMovesTheLiveWindowWithoutDimmedCopy()
    {
        var model = new MainViewModel(Store, PlayerService);
        model.SetMeter(MeterKind.Mouse, new(Enabled: true, Desktop: new(350,260)));
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var overlay = Assert.Single(window.Desktops.Windows);
            window.Hide();
            Capture(overlay, "studio-mouse");
            var widget = Assert.Single(overlay.GetVisualDescendants().OfType<MeterWidget>());
            var origin = overlay.Position;
            overlay.MouseDown(new(52,82), MouseButton.Left);
            overlay.MouseMove(new(72,94), RawInputModifiers.LeftMouseButton);
            Assert.NotEqual(origin, overlay.Position);
            Assert.Equal(1, widget.Opacity);
            Assert.Null(widget.Effect);
            Assert.Same(overlay, TopLevel.GetTopLevel(widget));
            overlay.MouseUp(new(52,82), MouseButton.Left);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DesktopWidgetsMoveAcrossTheEdgeAndSurviveTray()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets, ReducedMotion = true };
        var main = new MainWindow(model) { Width = 820, Height = 630 };
        main.Show();
        try
        {
            Capture(main, "overlay-library");
            var card = main.GetVisualDescendants().OfType<Border>()
                .Single(c => AutomationProperties.GetName(c) == "Drag Performance");
            var start = card.TranslatePoint(new Point(80, 50), main)!.Value;
            var outside = new Point(960, 300);
            main.MouseDown(start, MouseButton.Left);
            main.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            main.MouseUp(outside, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            var overlay = Assert.Single(main.Desktops.Windows);
            Assert.True(overlay.Topmost);
            Capture(overlay, "desktop-performance");
            var live = Assert.Single(overlay.GetVisualDescendants().OfType<MeterWidget>());
            ClickControl(overlay, "Always on top");
            Assert.False(overlay.Topmost);
            Assert.False(Store.Load().Tools.Meters[MeterKind.Performance].Desktop!.Pinned);
            main.Hide();
            Assert.True(overlay.IsVisible);
            ClickControl(overlay, "Widget settings");
            Assert.True(main.IsVisible);
            Assert.Equal(Section.Widgets, model.Page);
            Assert.Contains(main.GetVisualDescendants().OfType<Control>(),
                c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == "Large size");
            ClickControl(main, "Large size");
            Assert.Equal(290, live.Width);
            var end = overlay.PointToClient(main.PointToScreen(new Point(360, 260)));
            overlay.MouseDown(new Point(55, 80), MouseButton.Left);
            overlay.MouseMove(end, RawInputModifiers.LeftMouseButton);
            overlay.MouseUp(end, MouseButton.Left);
            Assert.Empty(main.Desktops.Windows);
            Assert.Null(model.Meter(MeterKind.Performance).Desktop);
            Assert.Same(live, Assert.Single(main.FloatingLayer.Children));
            main.UpdateLayout();
            main.MouseDown(live.TranslatePoint(new Point(40, 30), main)!.Value, MouseButton.Left);
            main.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            main.MouseUp(outside, MouseButton.Left);
            Assert.Single(main.Desktops.Windows);
        }
        finally { main.Close(); }
        Assert.Empty(main.Desktops.Windows);
        var reopened = new MainWindow(new MainViewModel(Store, PlayerService));
        reopened.Show();
        try
        {
            var restored = Assert.Single(reopened.Desktops.Windows);
            Assert.Equal(314, restored.Width);
            Assert.True(restored.IsVisible);
        }
        finally { reopened.Close(); }
    }

    [AvaloniaFact]
    public async Task DesktopMusicUsesOneSessionAndReturnsOnReset()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.SetMusic(model.Music with { Desktop = new(400, 200) });
        var main = new MainWindow(model);
        var media = new TestMedia();
        int sessions = 0;
        new MusicHost(main, model, () => { sessions++; return media; }).Attach();
        main.Show();
        try
        {
            var publish = await media.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            publish(new Playback("Sky", "River", true, 30, 100, DateTimeOffset.UtcNow, 1, true, true, true, true), true, TestCover());
            Dispatcher.UIThread.RunJobs();
            var overlay = Assert.Single(main.Desktops.Windows);
            Assert.True(overlay.IsVisible);
            // The media callback creates a new top-level during the dispatcher pass.
            // Give its renderer a frame of its own before taking the first screenshot.
            for (int i = 0; i < 40; i++)
            {
                overlay.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                using var frame = overlay.CaptureRenderedFrame();
                if (frame != null) break;
                await Task.Delay(20);
            }
            Capture(overlay, "desktop-music");
            Assert.Equal(390, overlay.ClientSize.Width);
            Assert.Equal(144, overlay.ClientSize.Height);
            var player = Assert.Single(overlay.GetVisualDescendants().OfType<MusicPlayer>());
            main.WindowState = WindowState.Minimized;
            Assert.True(overlay.IsVisible);
            model.MusicExpanded = true;
            Assert.True(overlay.Height > 460);
            Capture(overlay, "desktop-expanded");
            Assert.Equal(524, overlay.ClientSize.Height);
            main.ShowWindow();
            model.ResetMusicPositionCommand.Execute(null);
            Assert.Empty(main.Desktops.Windows);
            Assert.Same(player, Assert.Single(main.FloatingLayer.Children));
            model.MusicExpanded = false;
            main.UpdateLayout();
            var from = player.TranslatePoint(new Point(36, 36), main)!.Value;
            var outside = new Point(main.Bounds.Width + 120, 320);
            main.MouseDown(from, MouseButton.Left);
            main.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            main.MouseUp(outside, MouseButton.Left);
            var detached = Assert.Single(main.Desktops.Windows);
            Assert.Same(player, Assert.Single(detached.GetVisualDescendants().OfType<MusicPlayer>()));
            Assert.Equal(1, sessions);
        }
        finally { main.Close(); }
    }

    [Fact]
    public void DesktopPlacementUsesScaledWorkArea()
    {
        Assert.Equal(new PixelPoint(-400, 700), WidgetWindow.Clamp(new(600, 1300),
            new(-1600, 0, 1600, 900), new(200, 100), 2));
    }

    [AvaloniaFact]
    public void WidgetsMatchTheMiniPlayerOnLightAndDarkSurfaces()
    {
        var rows = new StackPanel();
        var window = new Window { Width = 1880, Height = 352, Content = rows };
        foreach (var color in new[] { "#F4F5FA", "#191B25" })
        {
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal,
                Height = 176, Spacing = 28, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
            rows.Children.Add(new Border { Background = Brush.Parse(color), Child = row });
            row.Children.Add(WidgetDefinition.All.First(w => w.Kind == null).Sample);
            foreach (var kind in Enum.GetValues<MeterKind>())
                row.Children.Add(new MeterWidget(kind, true));
        }
        window.Show();
        try
        {
            Capture(window, "glass-comparison");
            using var frame = window.CaptureRenderedFrame()!;
            using var stream = new MemoryStream();
            frame.Save(stream);
            using var pixels = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            foreach (var surface in rows.Children.Cast<Border>())
            {
                var controls = Assert.IsType<StackPanel>(surface.Child).Children;
                // The left inset is free of artwork, labels and graph marks in every widget.
                SkiaSharp.SKColor Sample(Control control)
                {
                    var at = control.TranslatePoint(new Point(7, control.Bounds.Height / 2), window)!.Value;
                    return pixels.GetPixel((int)at.X, (int)at.Y);
                }
                var reference = Sample(controls[0]);
                foreach (var widget in controls.Skip(1))
                {
                    var actual = Sample(widget);
                    Assert.InRange(Math.Abs(actual.Red - reference.Red), 0, 3);
                    Assert.InRange(Math.Abs(actual.Green - reference.Green), 0, 3);
                    Assert.InRange(Math.Abs(actual.Blue - reference.Blue), 0, 3);
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void GalleryParallaxRespectsMotionAndSizeControls()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets, ReducedMotion = false };
        var window = new MainWindow(model) { Width = 1180, Height = 840 };
        window.Show();
        try
        {
            Capture(window, "gallery-before");
            var sky = window.GetVisualDescendants().OfType<WidgetSky>().First();
            var sample = ((Grid)sky.Parent!).Children.OfType<Viewbox>().Single();
            var shift = Assert.IsType<TranslateTransform>(sample.RenderTransform);
            window.MouseMove(sky.TranslatePoint(new Point(36,48), window)!.Value);
            Assert.True(shift.X < 0);
            model.ReducedMotion = true;
            Assert.Equal(0, shift.X);
            Assert.Equal(0, shift.Y);
            ClickControl(window, "Performance settings");
            Capture(window, "performance-options");
            ClickControl(window, "Large size");
            ClickControl(window, "Show widget");
            var meter = Assert.IsType<MeterWidget>(Assert.Single(window.FloatingLayer.Children));
            Assert.Equal(290, meter.Width);
            Assert.True(Store.Load().Tools.Meters[MeterKind.Performance].Large);
            ClickControl(window, "Show widget");
            Assert.Empty(window.FloatingLayer.Children);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task WidgetMotionCleansUpWhenReaddedDuringExit()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, MusicEnabled = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            model.SetMeter(MeterKind.Clock, new(Enabled: true));
            var first = Assert.Single(window.FloatingLayer.Children.OfType<MeterWidget>());
            Assert.True(Assert.IsType<ScaleTransform>(first.RenderTransform).ScaleX < 1);
            first.FinishEntry();
            model.SetMeter(MeterKind.Clock, new());
            Assert.False(first.IsHitTestVisible);
            model.SetMeter(MeterKind.Clock, new(Enabled: true));
            var second = window.FloatingLayer.Children.OfType<MeterWidget>().Single(m => m.IsHitTestVisible);
            for (int i = 0; i < 80 && (first.Parent != null || second.RenderTransform != null); i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.Null(first.Parent);
            Assert.Same(second, Assert.Single(window.FloatingLayer.Children.OfType<MeterWidget>()));
            Assert.Equal(1, second.Opacity);
            Assert.Null(second.RenderTransform);
            Assert.Null(second.Effect);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void WidgetRemovalAndHudPreferencesAreSharedWithEditor()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets,
            ReducedMotion = true, MusicEnabled = false };
        var window = new MainWindow(model) { Width = 1180, Height = 840 };
        window.Show();
        try
        {
            Capture(window, "widgets-before");
            ClickControl(window, "Add Performance");
            Capture(window, "widgets-added");
            ClickControl(window, "Remove Performance");
            Assert.False(model.Meter(MeterKind.Performance).Enabled);
            Assert.Empty(window.FloatingLayer.Children.OfType<MeterWidget>());

            ClickControl(window, "HUD preferences");
            Capture(window, "widgets-options");
            var settings = window.GetVisualDescendants().OfType<HudPreferences>().Single();
            var panel = Assert.IsType<Border>(settings.Parent);
            var card = window.GetVisualDescendants().OfType<Border>()
                .First(c => AutomationProperties.GetName(c) == "Drag Music Player");
            Assert.Equal(panel.TranslatePoint(default, window)!.Value.X + 10,
                card.TranslatePoint(default, window)!.Value.X, 1);
            static CheckBox FocusOption(Window host) => host.GetVisualDescendants().OfType<CheckBox>()
                .Single(c => c.Content is "Show only when Roblox is focused");
            ClickAt(window, FocusOption(window));
            Assert.True(Store.Load().Tools.Hud.RobloxOnly);
            window.Desktops.Edit();
            var editor = Assert.Single(window.Desktops.Editor!.Editors);
            Capture(editor, "widget-choices");
            ClickControl(editor, "HUD preferences");
            Capture(editor, "widget-options");
            Assert.True(FocusOption(editor).IsChecked);
            ClickAt(editor, FocusOption(editor));
            Assert.True(Store.Load().Tools.Hud.RobloxOnly);
            Click(editor, "Save layout");
            Assert.False(Store.Load().Tools.Hud.RobloxOnly);
            Assert.False(FocusOption(window).IsChecked);

            model.SetMeter(MeterKind.Clock, new(Enabled: true, Scale: 125, Solid: true, AccentBorder: true));
            var clock = Assert.Single(window.FloatingLayer.Children.OfType<MeterWidget>());
            Assert.Equal(237.5, clock.Width);
            model.SetMeter(MeterKind.Battery, new(Enabled: true));
            model.SetMeter(MeterKind.Weather, new(Enabled: true));
            Assert.Equal(3, window.FloatingLayer.Children.OfType<MeterWidget>().Count());
            window.GetVisualDescendants().OfType<WidgetCatalog>().Single()
                .Open(WidgetDefinition.All.Single(d => d.Kind == MeterKind.Weather));
            Capture(window, "weather-settings");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void GalleryAddsLiveMetersAndRestoresTheirSizes()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets, ThemeIndex = 1,
            ReducedMotion = true, MusicEnabled = false };
        var window = new MainWindow(model) { Width = 1180, Height = 840 };
        window.Show();
        try
        {
            Capture(window, "gallery");
            ClickControl(window, "Add Performance");
            Assert.True(model.Meter(MeterKind.Performance).Enabled);
            ClickControl(window, "Add Keystrokes");
            ClickControl(window, "Add Mouse Motion");
            Capture(window, "meters");
            var widgets = window.FloatingLayer.Children.OfType<MeterWidget>().ToArray();
            Assert.Equal(3, widgets.Length);
            var keys = widgets.Single(w => w.Kind == MeterKind.Keystrokes);
            Assert.True(Canvas.GetLeft(keys) > window.Sidebar.Bounds.Right);
            var display = keys.GetVisualDescendants().OfType<MeterDisplay>().Single();
            window.KeyPressQwerty(PhysicalKey.W, RawInputModifiers.None);
            Assert.True(display.Pressed(Key.W));
            window.KeyReleaseQwerty(PhysicalKey.W, RawInputModifiers.None);
            Assert.False(display.Pressed(Key.W));
            var start = keys.TranslatePoint(new Point(24,24), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(new Point(430,350), RawInputModifiers.LeftMouseButton);
            Assert.True(window.DragGrid.IsVisible);
            window.MouseUp(new Point(430,350), MouseButton.Left);
            Assert.False(window.DragGrid.IsVisible);
            Assert.InRange(model.Meter(MeterKind.Keystrokes).X,.3,.5);
            model.SetMeter(MeterKind.Keystrokes, model.Meter(MeterKind.Keystrokes) with { Large = true });
            Assert.Equal(206, keys.Width);
            Assert.True(Store.Load().Tools.Meters[MeterKind.Keystrokes].Large);
            model.SetMeter(MeterKind.Keystrokes, new());
            Assert.DoesNotContain(keys, window.FloatingLayer.Children);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MouseTrailIsBoundedAndReturnsToRest()
    {
        var display = new MeterDisplay(MeterKind.Mouse, false);
        display.Move(new Vector(700,-400), false);
        Assert.InRange(display.Dot.Length, .99, 1.001);
        for (int i = 0; i < 100; i++) display.Decay(.016);
        Assert.Equal(default, display.Dot);
        Assert.False(display.Decay(.016));
    }

    [AvaloniaFact]
    public async Task WidgetAddMovesTheLivePlayerAndHonoursLockAndNavigation()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, Page = Section.Widgets };
        var window = new MainWindow(model) { Width = 1100, Height = 700 };
        var session = new TestMedia();
        new MusicHost(window, model, () => session).Attach();
        window.Show();
        try
        {
            var publish = await session.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            publish(new Playback("Afterglow", "Violet Ridge", true, 74, 210, DateTimeOffset.UtcNow, 1,
                true, true, true, true), true, TestCover());
            Capture(window, "widgets-live");
            var clock = new MotionClock();
            window.GetVisualDescendants().OfType<WidgetCatalog>().Single().Clock = clock;
            var player = Assert.IsType<MusicPlayer>(Assert.Single(window.FloatingLayer.Children));
            await WaitForEntrance(player);
            model.MusicLocked = true;
            var before = model.Music;
            ClickControl(window, "Reposition Music Player");
            Assert.Equal(before, model.Music);
            Assert.True(player.IsHitTestVisible);
            model.MusicLocked = false;
            ClickControl(window, "Reposition Music Player");
            Assert.False(player.IsHitTestVisible);
            Assert.InRange(Canvas.GetLeft(player), 360, 385);
            Assert.Equal((window.FloatingLayer.Bounds.Width - player.Width) / 2, Canvas.GetLeft(player), 2);
            clock.Now += 240;
            for (int i = 0; i < 30 && Canvas.GetLeft(player) < 500; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.Equal(8 + (window.FloatingLayer.Bounds.Width - player.Width - 16) * .75, Canvas.GetLeft(player), 2);
            model.Page = Section.Home;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(player.IsHitTestVisible);
            Assert.Equal(1, model.Music.Y);
            model.Page = Section.Widgets;
            for (int i = 0; i < 80 && window.Pages.Opacity != 1; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.Equal(1, window.Pages.Opacity);
            Capture(window, "widgets-return");
            window.GetVisualDescendants().OfType<WidgetCatalog>().Single().Clock = clock;
            ClickControl(window, "Reposition Music Player");
            Assert.False(player.IsHitTestVisible);
            clock.Now += 500;
            for (int i = 0; i < 80 && !player.IsHitTestVisible; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.True(player.IsHitTestVisible);
            Assert.Same(player, Assert.Single(window.FloatingLayer.Children));
            Assert.Equal(.5, model.Music.Y);
            Assert.Equal(1, model.Music.X);
            Assert.Equal("Afterglow", player.Title.Text);
            Capture(window, "widgets-placed");
        }
        finally { window.Close(); }
    }

    [Fact]
    public void WidgetPlacementPrefersUnusedSidesAndStaysInBounds()
    {
        Assert.Equal(new Point(1, .5), WidgetLayout.FreeSide([]));
        Assert.Equal(new Point(0, .5), WidgetLayout.FreeSide([new Point(.96, .45)]));
        Assert.Equal(new Point(.5, 1), WidgetLayout.FreeSide([new Point(0, .6), new Point(1, .5)]));
        var room = WidgetLayout.Room(new Size(720, 590), new Size(366, 84));
        Assert.Equal(new Point(1, 0), WidgetLayout.Relative(room, new Point(900, -50)));
        Assert.Equal(new Point(346, 8), WidgetLayout.Position(room, new Point(1, 0)));
    }

    [AvaloniaFact]
    public void WidgetsShareMusicSettingsAndSupportDragAndAdd()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, MusicEnabled = false, ThemeIndex = 1 };
        var window = new MainWindow(model) { Width = 720, Height = 590 };
        window.Show();
        try
        {
            Click(window, "Widgets");
            Capture(window, "widget-library");
            Assert.Equal(Section.Widgets, model.Page);
            ClickControl(window, "Add Music Player");
            Assert.True(model.MusicEnabled);
            Assert.Equal(.5, model.Music.Y);
            Assert.Equal(1, model.Music.X);
            Assert.Empty(window.FloatingLayer.Children);
            var preview = window.GetVisualDescendants().OfType<Border>()
                .Single(c => AutomationProperties.GetName(c) == "Drag Music Player");
            var start = preview.TranslatePoint(new Point(90, 60), window)!.Value;
            var drop = new Point(265, 400);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(drop, RawInputModifiers.LeftMouseButton);
            Capture(window, "widget-drag");
            Assert.Single(window.FloatingLayer.Children);
            window.MouseUp(drop, MouseButton.Left);
            Assert.Empty(window.FloatingLayer.Children);
            Assert.InRange(model.Music.X, .1, .4);
            Assert.InRange(model.Music.Y, .6, .8);
            Assert.Equal(model.Music, Store.Load().Tools.Music);
            ClickControl(window, "Music Player settings");
            Capture(window, "widget-settings");
            ClickControl(window, "Scroll long titles and artists");
            Assert.False(model.MusicMarquee);
            ClickControl(window, "All widgets");
            Click(window, "Settings");
            ClickControl(window, "Go to Music Player");
            ClickControl(window, "Scroll long titles and artists");
            Assert.True(Store.Load().Tools.Music.Marquee);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task DockRestoresWithLongTitlesAndResetBringsBackThePlayer()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, ThemeIndex = 1 };
        model.SetMusic(model.Music with { Docked = true, Locked = true, Expanded = true });
        var window = new MainWindow(model) { Width = 720, Height = 590 };
        var session = new TestMedia();
        new MusicHost(window, model, () => session).Attach();
        window.Show();
        try
        {
            var publish = await session.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var song = new Playback("A very long song title that needs to keep scrolling in the top bar",
                "Violet Ridge", true, 30, 100, DateTimeOffset.UtcNow, 1, true, true, true, true);
            publish(song, true, TestCover());
            Capture(window, "dock-restored");
            var player = Assert.IsType<MusicPlayer>(Assert.Single(window.FloatingLayer.Children));
            Assert.True(player.Docked);
            Assert.False(player.Expanded);
            Assert.True(player.Soft.IsVisible);
            Assert.False(player.ArtistPort.IsVisible);
            ClickAt(window, player.TitlePort);
            Assert.True(model.Music.Docked);
            model.ResetMusicPositionCommand.Execute(null);
            Capture(window, "dock-reset");
            Assert.False(player.Docked);
            Assert.False(model.Music.Locked);
            Assert.Equal(464, player.Height);
            Assert.True(player.ArtistPort.IsVisible);
            Assert.Equal(default, window.Heading.Margin);
        }
        finally { window.Close(); }
    }

    private static async Task WaitForEntrance(MusicPlayer player)
    {
        for (int i = 0; i < 60 && player.Body.Effect != null; i++)
        {
            await Task.Delay(20);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }
        Assert.Null(player.Body.Effect);
        Assert.Equal(1, player.Body.Opacity);
        Assert.Equal(1, Assert.IsType<ScaleTransform>(player.Body.RenderTransform).ScaleX);
    }

    [AvaloniaFact]
    public async Task MusicBounceScalesTheWholeCardWithoutMovingItsContents()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false };
        var window = new MainWindow(model);
        var clock = new MotionClock();
        var player = new MusicPlayer { Clock = clock };
        window.FloatingLayer.Children.Add(player);
        window.Show();
        try
        {
            window.UpdateLayout();
            player.Configure(new MusicOptions(), false);
            player.Update(new Playback("Afterglow", "Violet Ridge", true, 74, 210, DateTimeOffset.UtcNow, 0,
                true, true, true, true), null);
            async Task Step(int milliseconds, Func<bool> reached)
            {
                clock.Now += milliseconds;
                for (int i = 0; i < 40 && !reached(); i++)
                {
                    await Task.Delay(20);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    window.UpdateLayout();
                }
                Assert.True(reached());
            }

            Assert.Equal(0, player.Body.Opacity);
            await Step(120, () => player.Body.Opacity > 0);
            Assert.Equal(.75, player.Body.Opacity, 3);
            Assert.Equal(4, Assert.IsType<BlurEffect>(player.Body.Effect).Radius, 3);
            await Step(120, () => player.Body.Effect == null);
            Assert.Equal(1, player.Body.Opacity);

            foreach (var height in new[] { 464, 84 })
            {
                ClickAt(window, player.Sleeve);
                var scale = Assert.IsType<ScaleTransform>(player.RenderTransform);
                await Step(480, () => scale.ScaleX > 1 && player.Height == height);
                var controls = new Control[] { player.Sleeve, player.TitlePort, player.ArtistPort,
                    player.Previous, player.PlayPause, player.Next, player.Seek };
                var layout = controls.Select(c => c.Bounds).ToArray();
                await Step(150, () => scale.ScaleX < 1);
                Assert.Equal(layout, controls.Select(c => c.Bounds).ToArray());
                Assert.Equal(scale.ScaleX, scale.ScaleY);
                await Step(220, () => scale.ScaleX == 1);
                Assert.Equal(layout, controls.Select(c => c.Bounds).ToArray());
                Assert.Null(player.Cover.RenderTransform);
            }
        }
        finally { window.Close(); }
    }

    private sealed class MotionClock : TimeProvider
    {
        public long Now = 1;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Now;
    }

    [Fact]
    public void MusicTopEdgeResistanceIncreasesContinuously()
    {
        Assert.Equal(120, MusicPlayer.Resist(120, 78));
        double last = 96, speed = 1;
        for (int y = 95; y >= -80; y--)
        {
            double top = MusicPlayer.Resist(y, 78);
            Assert.True(top > 80);
            Assert.InRange(last - top, 0, speed);
            speed = last - top;
            last = top;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MusicDockRequiresHoldAndCanBePulledOut(bool reduced)
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = reduced };
        var window = new MainWindow(model) { Width = 1000, Height = 620 };
        var session = new TestMedia();
        new MusicHost(window, model, () => session).Attach();
        window.Show();
        try
        {
            var publish = await session.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var song = new Playback("Afterglow", "Violet Ridge", true, 30, 100, DateTimeOffset.UtcNow, 1, true, true, true, true);
            publish(song, true, TestCover());
            Capture(window, "dock-start");
            var player = Assert.IsType<MusicPlayer>(Assert.Single(window.FloatingLayer.Children));
            await WaitForEntrance(player);
            var clock = new MotionClock();
            player.Clock = clock;
            async Task Step(int milliseconds)
            {
                clock.Now += milliseconds;
                await Task.Delay(35);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }
            var start = player.TranslatePoint(new Point(40, 40), window)!.Value;
            var contact = new Point(112, 116);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(contact, RawInputModifiers.LeftMouseButton);
            await Step(600);
            Assert.True(player.Hold.IsVisible);
            Assert.Equal("Hold it there to merge into top bar...", player.Prompt.Text);
            Assert.Null(ToolTip.GetTip(player));
            Assert.Equal(window.Resources["SystemAccentColor"],
                Assert.IsType<ConicGradientBrush>(player.Trace.BorderBrush).GradientStops[2].Color);
            window.MouseMove(start, RawInputModifiers.LeftMouseButton);
            await Step(110);
            if (!reduced)
            {
                Assert.True(player.Hold.IsVisible);
                Assert.InRange(player.Dim.Opacity, .01, .75);
                Assert.InRange(Assert.IsType<BlurEffect>(player.Shell.Effect).Radius, .01, 3.99);
            }
            await Step(2200);
            Assert.Null(player.Shell.Effect);
            Assert.False(player.Hold.IsVisible);
            Assert.False(model.Music.Docked);
            window.MouseMove(contact, RawInputModifiers.LeftMouseButton);
            await Step(1400);
            Assert.Equal("Just a little longer...", player.Prompt.Text);
            window.MouseUp(contact, MouseButton.Left);
            await Step(900);
            Assert.False(model.Music.Docked);
            Assert.False(player.Hold.IsVisible);

            window.MouseDown(contact, MouseButton.Left);
            window.MouseMove(contact + new Vector(12, 0), RawInputModifiers.LeftMouseButton);
            await Step(650);
            if (!reduced) Capture(window, "dock-hold");
            await Step(900);
            if (!reduced) Capture(window, "dock-longer");
            await Step(500);
            window.MouseUp(contact + new Vector(12, 0), MouseButton.Left);
            if (!reduced)
            {
                await Step(80);
                Assert.InRange(player.Opacity, .01, .99);
                Assert.IsType<BlurEffect>(player.Shell.Effect);
                Assert.Single(window.FloatingLayer.Children);
                Capture(window, "dock-out");
                await Step(180);
                Assert.True(player.Docked);
                Assert.InRange(player.Opacity, .01, .99);
                Assert.IsType<BlurEffect>(player.Shell.Effect);
                Capture(window, "dock-in");
                await Step(650);
            }
            Capture(window, "dock-finish");
            Assert.True(player.Docked);
            Assert.False(player.Expanded);
            Assert.True(Store.Load().Tools.Music.Docked);
            Assert.Single(window.FloatingLayer.Children);
            Assert.False(player.Backdrop.IsVisible);
            Assert.False(player.Seek.IsVisible);
            Assert.Equal(song.Title, player.Title.Text);
            ClickAt(window, player.Next);
            for (int i = 0; i < 50 && session.Sent.IsEmpty; i++) await Task.Delay(20);
            Assert.Contains((MediaAction.Next, 0d), session.Sent);
            window.Width = 720;
            Capture(window, "dock-small");
            var right = window.MusicSpace.TranslatePoint(new Point(window.MusicSpace.Bounds.Width, 0), window.FloatingLayer)!.Value;
            Assert.Equal(right.X - 10, Canvas.GetLeft(player) + player.Width, 1);
            ClickAt(window, player.TitlePort);
            await Step(850);
            Assert.True(player.Docked);
            Assert.True(model.Music.Docked);
            Assert.True(player.Next.IsEffectivelyVisible);
            var card = Assert.IsType<MusicPlayer>(Assert.Single(window.FloatingLayer.Children, c => c != player));
            Assert.True(card.Expanded);
            Assert.True(card.Seek.IsVisible);
            Assert.Equal(464, card.Height);
            Assert.True(Canvas.GetTop(card) >= window.TopBar.Bounds.Height);
            Assert.Same(player.Cover.Source, card.Cover.Source);
            Assert.Equal(player.Title.Text, card.Title.Text);
            ClickAt(window, card.PlayPause);
            for (int i = 0; i < 50 && session.Sent.Count < 2; i++) await Task.Delay(20);
            Assert.Contains((MediaAction.Toggle, 0d), session.Sent);
            Capture(window, "dock-popover");
            Press(window, PhysicalKey.Escape);
            await Step(850);
            Assert.True(player.Docked);
            Assert.False(player.Expanded);
            Assert.False(player.Seek.IsVisible);
            Assert.Single(window.FloatingLayer.Children);
            ClickAt(window, player.TitlePort);
            await Step(320);
            Assert.Equal(2, window.FloatingLayer.Children.Count);
            ClickAt(window, player.TitlePort);
            await Step(320);
            Assert.Single(window.FloatingLayer.Children);
            ClickAt(window, player.TitlePort);
            await Step(320);
            Assert.Equal(2, window.FloatingLayer.Children.Count);
            window.MouseDown(new Point(300, 575), MouseButton.Left);
            window.MouseUp(new Point(300, 575), MouseButton.Left);
            await Step(320);
            Assert.Single(window.FloatingLayer.Children);
            var grip = player.TitlePort.TranslatePoint(new Point(12, 10), window)!.Value;
            var drop = grip + new Vector(-60, 190);
            window.MouseDown(grip, MouseButton.Left);
            window.MouseMove(drop, RawInputModifiers.LeftMouseButton);
            window.MouseUp(drop, MouseButton.Left);
            Assert.True(model.Music.Docked);
            Assert.False(player.Seek.IsVisible);
            window.MouseDown(grip, MouseButton.Left);
            await Step(320);
            if (!reduced) Assert.True(player.DockCue.Opacity > 0);
            window.MouseMove(drop, RawInputModifiers.LeftMouseButton);
            window.MouseUp(drop, MouseButton.Left);
            Assert.False(model.Music.Docked);
            Assert.True(player.Seek.IsVisible);
            Assert.True(player.Backdrop.IsVisible);
            Assert.Equal(366, player.Width);
            if (!reduced)
            {
                await Step(200);
                Assert.Single(window.FloatingLayer.Children);
                Assert.IsType<BlurEffect>(player.Shell.Effect);
                Assert.InRange(player.Opacity, .01, .99);
            }
            await Step(650);
            Assert.Single(window.FloatingLayer.Children);
            Assert.Equal(1, player.Opacity);
            Assert.False(player.Expanded);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task MusicMarqueesSurviveDragAndWindowsTrackGapsCanBeInterrupted()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false };
        var window = new MainWindow(model);
        var session = new TestMedia { InterruptionGrace = new WindowsMediaSession().InterruptionGrace };
        new MusicHost(window, model, () => session).Attach();
        window.Show();
        try
        {
            var publish = await session.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var song = new Playback("A title longer than the whole music player", "Violet Ridge and the Mountain Orchestra",
                true, 5, 180, DateTimeOffset.UtcNow, 1, true, true, true, true);
            publish(song, true, TestCover());
            Capture(window, "music-duet");
            var player = Assert.IsType<MusicPlayer>(Assert.Single(window.FloatingLayer.Children));
            Assert.True(player.ArtistSoft.IsVisible);
            var title = Assert.IsType<TranslateTransform>(player.Title.RenderTransform);
            var artist = Assert.IsType<TranslateTransform>(player.Artist.RenderTransform);
            Assert.Same(artist, player.BlurredArtist.RenderTransform);

            async Task Until(Func<bool> ready)
            {
                for (int i = 0; !ready() && i < 150; i++)
                {
                    await Task.Delay(20);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                }
                Assert.True(ready());
            }

            await Until(() => title.X < -2 && artist.X < -2);
            var start = player.TranslatePoint(new Point(40, 40), window)!.Value;
            var end = start - new Vector(100, 100);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(model.Music.X < 1);
            Assert.True(title.X < 0 && artist.X < 0);
            publish(song with { Playing = false }, false, null);
            await Until(() => player.PlayIcon.Opacity == 1 && !player.PauseIcon.IsVisible);
            var art = player.Cover.Source;
            ClickAt(window, player.Next);
            publish(null, true, null);
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(150);
            Assert.True(player.IsVisible);
            Assert.False(player.Dismissing);
            Assert.Same(art, player.Cover.Source);
            publish(song with { Title = "Second" }, true, TestCover());
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Second", player.Title.Text);
            Assert.True(player.IsVisible);

            publish(null, true, null);
            await Until(() => player.Dismissing);
            Assert.IsType<BlurEffect>(player.Body.Effect);
            publish(song, true, TestCover());
            Dispatcher.UIThread.RunJobs();
            Assert.Null(player.Body.Effect);
            Assert.Equal(1, player.Body.Opacity);
            Assert.False(player.Dismissing);
            publish(null, true, null);
            await Until(() => !player.IsVisible);
            Assert.Null(player.Cover.Source);
            Assert.Null(player.Body.Effect);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task MusicSpringSettlesOnScreenAndHiddenWindowReleasesTheSession()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, MusicSize = 120 };
        var window = new MainWindow(model) { Width = 720, Height = 590 };
        var first = new TestMedia();
        var second = new TestMedia();
        int starts = 0;
        new MusicHost(window, model, () => ++starts == 1 ? first : second).Attach();
        window.Show();
        try
        {
            var publish = await first.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var song = new Playback("Afterglow", "Violet Ridge", true, 30, 100, DateTimeOffset.UtcNow, 1, true, true, true, true);
            publish(song, true, TestCover());
            Dispatcher.UIThread.RunJobs();
            var player = Assert.IsType<MusicPlayer>(Assert.Single(window.FloatingLayer.Children));
            Assert.IsType<BlurEffect>(player.Body.Effect);
            Assert.True(player.Body.Opacity < 1);
            await WaitForEntrance(player);
            Capture(window, "music-small");
            Assert.Null(player.Cover.RenderTransform);
            Assert.Equal(10, player.Sleeve.Bounds.Top);
            Assert.Equal(34, player.Shell.CornerRadius.TopLeft);
            Assert.Equal(24, player.Sleeve.CornerRadius.TopLeft);
            Assert.Equal(Brushes.Transparent.Color, Assert.IsAssignableFrom<ISolidColorBrush>(player.PlayPause.Background).Color);
            ClickAt(window, player.Artist);
            Assert.True(player.Expanded);
            for (int i = 0; i < 50 && (player.Height != 464 || player.RenderTransform is ScaleTransform { ScaleX: not 1.2 }); i++)
            {
                await Task.Delay(25);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Capture(window, "music-small-expanded");
            Assert.Equal(464, player.Height);
            Assert.Null(player.Cover.RenderTransform);
            Assert.Equal(0, player.Sleeve.Bounds.Top);
            Assert.Equal(320, player.Width);
            Assert.Equal(320, player.Cover.Bounds.Height);
            Assert.Equal(0, player.Cover.Bounds.Top);
            Assert.True(player.Height > player.Width);
            Assert.True(player.Width < window.FloatingLayer.Bounds.Width);
            Assert.Equal(player.Height, player.Sleeve.Bounds.Height);
            Assert.Equal(1, player.Shade.Opacity);
            Assert.Same(player.Wash.Source, player.Mist.Source);
            Assert.NotNull(player.Mist.Source);
            Assert.IsType<LinearGradientBrush>(player.FrostBand.OpacityMask);
            Assert.Equal(player.Sleeve.Bounds.Left, player.Sleeve.Bounds.Top);
            Assert.Equal(player.Width - player.Sleeve.Bounds.Right, player.Sleeve.Bounds.Top);
            Assert.Equal(player.Shell.CornerRadius.TopLeft - player.Sleeve.Bounds.Left, player.Sleeve.CornerRadius.TopLeft);
            Assert.True(player.Height - player.PlayPause.Bounds.Bottom >= 28);
            Assert.Equal(player.Previous.Bounds.Center.Y, player.Next.Bounds.Center.Y);
            var edge = player.TranslatePoint(new Point(player.Width, player.Height), window)!.Value;
            Assert.InRange(edge.Y, 570, 590);
            Assert.InRange(edge.X, 700, 720);
            window.Hide();
            Assert.True(first.Lifetime.IsCancellationRequested);
            Assert.Null(player.Cover.Source);
            window.Show();
            var resume = await second.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            resume(song with { Title = "Second session" }, true, null);
            publish(song, true, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Second session", player.Title.Text);
            Assert.Equal(2, starts);
        }
        finally { window.Close(); }
        Assert.True(second.Lifetime.IsCancellationRequested);
    }

    private sealed class TestMedia : IMediaSession
    {
        public TimeSpan InterruptionGrace { get; init; }
        public readonly TaskCompletionSource<Action<Playback?, bool, MediaArt?>> Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly System.Collections.Concurrent.ConcurrentQueue<(MediaAction Action, double Position)> Sent = new();
        public CancellationToken Lifetime;
        public Task WatchAsync(Action<Playback?, bool, MediaArt?> publish, CancellationToken stop)
        {
            Lifetime = stop;
            Ready.TrySetResult(publish);
            return Task.Delay(Timeout.Infinite, stop);
        }

        public Task<bool> SendAsync(MediaAction action, double position)
        {
            Sent.Enqueue((action, position));
            return Task.FromResult(true);
        }
    }

    private static MediaArt TestCover()
    {
        using var cover = new RenderTargetBitmap(new PixelSize(512, 512));
        using (var dc = cover.CreateDrawingContext())
        {
            dc.FillRectangle(new LinearGradientBrush
            {
                StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight,
                GradientStops = { new(Color.Parse("#352D80"), 0), new(Color.Parse("#B05092"), .47), new(Color.Parse("#FFAC56"), 1) }
            }, new Rect(0, 0, 512, 512));
            dc.DrawEllipse(Brushes.LemonChiffon, null, new Point(310, 218), 98, 98);
            dc.DrawGeometry(Brush.Parse("#FB766B"), null, Geometry.Parse("M0 272L138 164L255 280L348 236L512 290V512H0Z"));
            dc.DrawGeometry(Brush.Parse("#8C3162"), null, Geometry.Parse("M0 334L145 222L303 333L460 241L512 270V512H0Z"));
            dc.DrawGeometry(Brush.Parse("#262040"), null, Geometry.Parse("M0 335Q216 467 512 281V512H0Z"));
        }
        using var bytes = new MemoryStream();
        cover.Save(bytes);
        return Assert.IsType<MediaArt>(MediaArt.Decode(bytes.ToArray()));
    }

    [AvaloniaFact]
    public async Task MusicPlayerControlsSeekDragAndFollowSessionLifetime()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = 1 };
        var window = new MainWindow(model);
        var session = new TestMedia();
        new MusicHost(window, model, () => session).Attach();
        window.Show();
        try
        {
            var publish = await session.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Empty(window.FloatingLayer.Children);
            var song = new Playback("Afterglow", "Violet Ridge", true, 74, 210, DateTimeOffset.UtcNow, 1, true, true, true, true);
            Assert.Equal(75, song.At(song.Updated.AddSeconds(1)));
            Assert.Equal(210, song.At(song.Updated.AddHours(1)));
            publish(song, true, TestCover());
            Capture(window, "music-pill");
            var player = Assert.IsType<MusicPlayer>(Assert.Single(window.FloatingLayer.Children));
            Assert.True(player.IsEffectivelyVisible);
            Assert.Equal(song.Title, player.Title.Text);
            Assert.False(player.Expanded);
            ClickControl(window, "Play or pause");
            ClickControl(window, "Previous track");
            ClickControl(window, "Next track");
            ClickAt(window, player.Seek);
            for (int i = 0; i < 50 && session.Sent.Count < 4; i++) await Task.Delay(20);
            Assert.Equal(4, session.Sent.Count);
            Assert.Contains((MediaAction.Toggle, 0d), session.Sent);
            Assert.Contains((MediaAction.Next, 0d), session.Sent);
            Assert.Contains((MediaAction.Previous, 0d), session.Sent);
            Assert.InRange(session.Sent.Single(s => s.Action == MediaAction.Seek).Position, 103, 107);
            Assert.False(player.Expanded);

            var start = player.TranslatePoint(new Point(40, 40), window)!.Value;
            var end = start - new Vector(130, 120);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Capture(window, "music-moved");
            var options = Store.Load().Tools.Music;
            Assert.InRange(options.X, .1, .99);
            Assert.InRange(options.Y, .1, .99);
            Assert.False(player.Expanded);
            ClickAt(window, player.Sleeve);
            Capture(window, "music-expanded");
            Assert.True(player.Expanded);
            Assert.Equal(new Size(320, 464), player.Bounds.Size);
            Assert.True(player.Width < window.FloatingLayer.Bounds.Width);
            Assert.True(player.Height < window.FloatingLayer.Bounds.Height);
            Assert.True(player.CollapsePlayer.IsVisible);
            ClickAt(window, player.Seek);
            Assert.True(player.Expanded);
            Assert.InRange(player.Seek.Fraction, .49, .51);
            var seekClock = new MotionClock();
            player.Clock = seekClock;
            ClickAt(window, player.Seek);
            seekClock.Now += 250;
            publish(song, false, null);
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(player.Seek.Fraction, .49, .51);
            Assert.Equal("1:45", player.Elapsed.Text);
            publish(song with { Position = 126, Rate = 0 }, false, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(.6, player.Seek.Fraction, 3);
            Assert.Equal("2:06", player.Elapsed.Text);
            player.Clock = TimeProvider.System;
            window.Width = 840;
            window.Height = 650;
            Capture(window, "music-resized");
            Assert.Equal(new Size(320, 464), player.Bounds.Size);
            Assert.True(player.Width < window.FloatingLayer.Bounds.Width);
            Assert.True(player.Height < window.FloatingLayer.Bounds.Height);
            Press(window, PhysicalKey.Escape);
            Assert.False(player.Expanded);
            ClickAt(window, player.Sleeve);
            Assert.True(player.Expanded);
            ClickAt(window, player.CollapsePlayer);
            Assert.False(player.Expanded);
            ClickAt(window, player.Sleeve);
            Assert.True(player.Expanded);
            ClickAt(window, player.TitlePort);
            Assert.False(player.Expanded);
            var saved = player.Bounds;
            ClickAt(window, player.Sleeve);
            Assert.True(player.Expanded);
            var grip = player.TranslatePoint(new Point(240, 125), window)!.Value;
            var drop = grip - new Vector(100, 80);
            window.MouseDown(grip, MouseButton.Left);
            window.MouseMove(drop, RawInputModifiers.LeftMouseButton);
            window.MouseUp(drop, MouseButton.Left);
            window.UpdateLayout();
            Assert.True(player.Expanded);
            Assert.Equal(new Size(320, 464), player.Bounds.Size);
            Assert.True(model.Music.X < options.X && model.Music.Y < options.Y);
            Assert.Equal(model.Music, Store.Load().Tools.Music);
            ClickAt(window, player.TitlePort);
            Assert.False(player.Expanded);
            Assert.Equal(saved.Size, player.Bounds.Size);
            Assert.True(player.Bounds.X < saved.X && player.Bounds.Y < saved.Y);
            model.MusicLocked = true;
            model.MusicSize = 115;
            model.MusicTint = 60;
            model.MusicHidePaused = true;
            publish(song with { Playing = false }, false, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(player.IsVisible);
            model.MusicHidePaused = false;
            Assert.True(player.IsVisible);
            Assert.True(player.PlayIcon.IsVisible);
            Assert.NotNull(player.Cover.Source);
            publish(song with { Seek = false, Next = false, Title = "A very long song title that must scroll across the pill" }, true, null);
            Capture(window, "music-fallback");
            Assert.False(player.Next.IsEnabled);
            Assert.False(player.Seek.IsEnabled);
            Assert.True(player.Fallback.IsVisible);
            model.ReducedMotion = false;
            Capture(window, "music-marquee");
            Assert.True(player.Soft.IsVisible);
            model.ResetMusicPositionCommand.Execute(null);
            Assert.False(model.Music.Locked);
            Assert.Equal(1, model.Music.X);
            publish(null, true, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(player.IsVisible);
            model.MusicEnabled = false;
            Assert.True(session.Lifetime.IsCancellationRequested);
            publish(song, false, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(player.IsVisible);
            Assert.Equal(model.Music, Store.Load().Tools.Music);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MusicSettingsHaveTheirOwnRailSectionAndPersist()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model) { Width = 720, Height = 610 };
        window.Show();
        try
        {
            model.Page = Section.Settings;
            Capture(window, "music-settings-top");
            ClickControl(window, "Go to Music Player");
            Capture(window, "music-settings");
            Assert.True(model.MusicSection);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<ToggleSwitch>(),
                toggle => AutomationProperties.GetName(toggle) == "Spin cover while playing");
            ClickControl(window, "Scroll long titles and artists");
            Assert.False(Store.Load().Tools.Music.Marquee);
            ClickControl(window, "Go to Roblox Player");
            Assert.True(model.PlayerSection);
            Assert.False(model.MusicSection);
            Assert.False((model.Tools with { Music = model.Music with { X = double.NaN } }).Valid());
        }
        finally { window.Close(); }
    }

    [Theory]
    [InlineData("12h 59m 59s", "13h 00m 00s", 1, "1,4,5,8,9")]
    [InlineData("129 FPS", "130 FPS", 1, "1,2")]
    [InlineData("1,000 playing", "999 playing", -1, "0,1,2")]
    [InlineData("999", "1,000", 1, "0,2,3,4")]
    [InlineData("47%", "42%", -1, "1")]
    [InlineData("2× MSAA", "4× MSAA", 1, "0")]
    public void RollingDigitsLeaveUnchangedColumnsAlone(string before, string after, int direction, string indices)
    {
        var roll = RollingText.Roll.Between(before, after, 0, false);
        Assert.NotNull(roll);
        Assert.Equal(direction, roll.Direction);
        Assert.Equal(indices, string.Join(",", roll.Cells.Select(cell => cell.After)));
        Assert.False(roll.Whole);
    }

    [Fact]
    public void LabelChangesOnlyRollForSliderReadouts()
    {
        Assert.Null(RollingText.Roll.Between("Waiting", "10 players", 0, false));
        Assert.True(RollingText.Roll.Between("High", "Medium", -1, true)?.Whole);
    }

    [AvaloniaFact]
    public async Task RollingReadoutsKeepLatestTextDuringCarriesAndFastDrags()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false, MotionBlur = 100 };
        var timer = new RollingText { Text = "12h 59m 59s", FontSize = 42, Foreground = Brushes.White };
        var slider = new Scrubber { Maximum = 1000, Value = 129 };
        var fps = new RollingText { Text = "129", Slider = slider, TextAlignment = TextAlignment.Right,
            Foreground = Brushes.White, FontSize = 36 };
        var window = new Window { DataContext = model, Width = 340, Height = 160, Background = Brushes.Black,
            Content = new StackPanel { Margin = new Thickness(15), Children = { timer, fps } } };
        window.Show();
        try
        {
            Capture(window, "roll-before");
            timer.Text = "13h 00m 00s";
            slider.Value = 130;
            fps.Text = "130";
            Capture(window, "roll-start");
            await Task.Delay(50);
            Capture(window, "roll-mid");
            foreach (int value in new[] { 135, 144, 165, 240, 1000, 98, 60 })
            {
                slider.Value = value;
                fps.Text = value.ToString();
                Capture(window, "roll-drag");
                Assert.Equal(value.ToString(), fps.Text);
            }
            await Task.Delay(330);
            Capture(window, "roll-end");
            Assert.Equal("13h 00m 00s", timer.Text);
            model.ReducedMotion = true;
            fps.Text = "Auto";
            Capture(window, "roll-static");
            Assert.Equal("Auto", fps.Text);
        }
        finally { window.Close(); }
    }

    private static void CheckInset(Border frame, Control child, CornerRadius radius, bool top, bool bottom)
    {
        var origin = child.TranslatePoint(default, frame)!.Value;
        var inset = frame.CornerRadius.TopLeft - radius.TopLeft;
        Assert.True(inset > 0);
        Assert.Equal(inset, origin.X, 3);
        Assert.Equal(inset, frame.Bounds.Width - child.Bounds.Width - origin.X, 3);
        if (top) Assert.Equal(inset, origin.Y, 3);
        if (bottom) Assert.Equal(inset, frame.Bounds.Height - child.Bounds.Height - origin.Y, 3);
    }

    [AvaloniaTheory]
    [InlineData(720, 1.25)]
    [InlineData(1180, 1.5)]
    public void ProfileHeaderAndFinalGroupShareTheOuterCornerCentres(int width, double scale)
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = 1, Page = Section.Profiles };
        var window = new MainWindow(model) { Width = width };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var card = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FlagsCard");
            var toggle = card.GetVisualDescendants().OfType<Button>().First();
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            scroll.ScrollToEnd();
            window.UpdateLayout();
            window.MouseMove(toggle.TranslatePoint(new Point(15, 15), window)!.Value);
            Dispatcher.UIThread.RunJobs();
            CheckInset(card, toggle, toggle.CornerRadius, true, true);
            SaveScaled("header");
            foreach (var profile in window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("profile") && b.IsEffectivelyVisible))
            {
                var title = profile.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("profileName"));
                Assert.DoesNotContain(title.TextLayout.TextLines, line => line.HasCollapsed);
                var tile = profile.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("tile"));
                var gap = profile.CornerRadius.TopLeft - tile.CornerRadius.TopLeft;
                var position = tile.TranslatePoint(default, profile)!.Value;
                Assert.Equal(gap, position.X, 3);
                Assert.Equal(gap, position.Y, 3);
                Assert.Equal(gap, profile.Bounds.Height - position.Y - tile.Bounds.Height, 3);
            }
            var point = toggle.TranslatePoint(new Point(15, 15), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            CheckInset(card, toggle, toggle.CornerRadius, true, true);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            scroll.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var groups = card.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("optionCard")).ToArray();
            Assert.NotEmpty(groups);
            CheckInset(card, toggle, toggle.CornerRadius, true, false);
            foreach (var group in groups)
                CheckInset(card, group, group.CornerRadius, false, group == groups.Last());
            SaveScaled("geometry");

            void SaveScaled(string name)
            {
                if (CaptureDirectory is not { } dir) return;
                var root = (Control)window.Content!;
                using var frame = new RenderTargetBitmap(PixelSize.FromSize(root.Bounds.Size, scale), new Vector(96 * scale, 96 * scale));
                frame.Render(root);
                frame.Save(Path.Combine(dir, $"{name}-{width}.png"));
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CustomTitleBarKeepsOnlyTheResizeFrame()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            foreach (var backdrop in new[] { 0, 1, 2, 3 })
            {
                model.Backdrop = backdrop;
                Assert.Equal(SystemDecorations.BorderOnly, window.SystemDecorations);
                Assert.Equal(OperatingSystem.IsWindows(), window.ExtendClientAreaToDecorationsHint);
                if (OperatingSystem.IsWindows())
                    Assert.Equal(Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome, window.ExtendClientAreaChromeHints);
                Assert.DoesNotContain(window.GetVisualDescendants().OfType<Avalonia.Controls.Chrome.TitleBar>(),
                    bar => bar.IsEffectivelyVisible);
                Assert.True(window.CanResize);
                Assert.Equal(3, window.GetVisualDescendants().OfType<Button>()
                    .Count(b => b.IsEffectivelyVisible && b.Classes.Contains("caption")));
            }
            ClickControl(window, "Maximize or restore");
            Assert.Equal(WindowState.Maximized, window.WindowState);
            ClickControl(window, "Maximize or restore");
            Assert.Equal(WindowState.Normal, window.WindowState);
            ClickControl(window, "Minimize");
            Assert.Equal(WindowState.Minimized, window.WindowState);
            window.WindowState = WindowState.Normal;
            ClickControl(window, "Close");
            Assert.False(window.IsVisible);
        }
        finally { if (window.IsVisible) window.Close(); }
    }

    [AvaloniaFact]
    public async Task StatisticsUpdatesBetweenPlayerChecks()
    {
        // The fake service has no polling loop. Only the visible window timer can update the label.
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, TrackTime = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            ClickControl(window, "Statistics");
            var tick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(model.SessionTime) && model.SessionTime != "0h 00m 00s")
                    tick.TrySetResult();
            };
            model.UpdateClock(true);
            await tick.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Text == model.SessionTime);
            Assert.Equal(0, Store.Load().Tools.Seconds);
            model.UpdateClock(false);
            Assert.Null(model.NextSessionTick);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void TopBarShowsMatchingCommunityLinksWithoutPlayerStatus()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-test");
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            foreach (var width in new[] { 1445, 720 })
            {
                window.Width = width;
                PlayerService.Running = width == 720;
                model.RefreshCommand.Execute(null);
                window.UpdateLayout();
                Capture(window, $"top-bar-{width}");
                var bar = window.TopBar.GetVisualDescendants().ToArray();
                Assert.DoesNotContain(bar.OfType<TextBlock>(), t => t.Text == model.TopStatus);
                Assert.DoesNotContain(bar.OfType<Button>(), b => b.Command == model.RefreshCommand);
                var discord = bar.OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Join Machy on Discord");
                var github = bar.OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Open Machy on GitHub");
                Assert.Equal(github.Bounds.Size, discord.Bounds.Size);
                Assert.True(discord.Bounds.Right <= github.Bounds.Left);
                foreach (var button in new[] { discord, github })
                {
                    Assert.True(button.IsEffectivelyVisible);
                    Assert.IsType<PathIcon>(button.Content);
                    window.MouseMove(button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value);
                    Dispatcher.UIThread.RunJobs();
                    var hover = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>()
                        .Single(e => e.Name == "HoverLayer");
                    Assert.Equal(1, hover.Opacity);
                    Assert.Equal(hover.Bounds.Width, hover.Bounds.Height);
                }
                ClickControl(window, "Join Machy on Discord");
                Assert.Equal(Destination.Discord, PlayerService.Opened);
                Assert.Equal("https://discord.gg/7vDtaSmKhe", Bootstrapper.DestinationUrl(Destination.Discord));
                ClickControl(window, "Open Machy on GitHub");
                Assert.Equal(Destination.Repository, PlayerService.Opened);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void StatisticsUsesMainRailAndActivityUsesAdvancedRail()
    {
        var prefs = Store.Load();
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = Enumerable.Range(0, 360).Where(i => i % 3 != 1)
            .ToDictionary(i => today.AddDays(-i), i => 480L + (i * 2657 + 3400) % 9600);
        Store.Save(prefs with { Tools = prefs.Tools with { DailySeconds = days, Seconds = days.Values.Sum(), TrackTime = true } });
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            ClickControl(window, "Statistics");
            Assert.False(model.IsAdvanced);
            Assert.Equal(7, model.WeekDays.Length);
            var home = window.MainRail.GetVisualDescendants().OfType<Button>()
                .Single(b => AutomationProperties.GetName(b) == "Home");
            window.MouseMove(home.TranslatePoint(new Point(10, 10), window)!.Value);
            Dispatcher.UIThread.RunJobs();
            var pill = home.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "HoverLayer");
            Assert.Equal(1, pill.Opacity);
            Assert.True(pill.CornerRadius.TopLeft >= pill.Bounds.Height / 2);
            Capture(window, "statistics");
            var calendar = window.GetVisualDescendants().OfType<PlayCalendar>().Single();
            ClickAt(window, calendar);
            Assert.True(model.CanAdvanceWeek);
            Assert.NotNull(ToolTip.GetTip(calendar));
            Click(window, "This week");
            Assert.False(model.CanAdvanceWeek);
            ClickControl(window, "Previous week");
            Assert.True(model.CanAdvanceWeek);
            window.Width = 720;
            model.ThemeIndex = 1;
            Capture(window, "compact-statistics");
            ClickControl(window, "Next week");
            Assert.False(model.CanAdvanceWeek);
            window.Width = 1180;
            ClickControl(window, "Advanced");
            ClickControl(window, "Activity");
            Assert.True(model.Activity && model.IsAdvanced);
            ClickControl(window, "Back to main menu");
            Assert.Equal(Section.Statistics, model.Page);
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            scroll.ScrollToEnd();
            window.UpdateLayout();
            var reset = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ResetPlaytime");
            ClickAt(window, reset);
            var dialog = Assert.IsType<Flyout>(reset.Flyout);
            Assert.True(dialog.IsOpen);
            Assert.NotEmpty(Store.Load().Tools.DailySeconds);
            var content = Assert.IsAssignableFrom<Control>(dialog.Content);
            var popup = TopLevel.GetTopLevel(content)!;
            popup.UpdateLayout();
            ClickAt(popup, content.GetVisualDescendants().OfType<Button>().Single());
            Assert.False(dialog.IsOpen);
            Assert.Empty(Store.Load().Tools.DailySeconds);
        }
        finally { window.Close(); }
    }

    private sealed class PreviewResponses(byte[] image) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadAsStringAsync(token);
                using var json = System.Text.Json.JsonDocument.Parse(body);
                var data = json.RootElement.EnumerateArray().Select(item => new
                {
                    requestId = item.GetProperty("requestId").GetString(),
                    state = "Completed",
                    imageUrl = "https://t1.rbxcdn.com/test.png"
                });
                return new HttpResponseMessage { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { data })) };
            }
            return new HttpResponseMessage { Content = new ByteArrayContent(image) };
        }
    }

    [AvaloniaFact]
    public void MenuSelectsQualityAndResetsOnlyThisProfile()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = 1 };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "home-dark");
            Click(window, "Profiles");
            Click(window, "Quality");
            Capture(window, "quality-summary");
            ClickControl(window, "Profile FFlags");
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            window.UpdateLayout();
            scroll.Offset = new Vector(0, 260);
            Capture(window, "quality-open");
            Assert.Equal(1, model.MaxQualityMode);
            ClickControl(window, "Max Quality");
            var combo = window.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => AutomationProperties.GetName(c) == "Max Quality");
            Assert.True(combo.IsDropDownOpen);
            Dispatcher.UIThread.RunJobs();
            var off = Assert.IsType<ComboBoxItem>(combo.ContainerFromIndex(2));
            var popup = TopLevel.GetTopLevel(off)!;
            popup.UpdateLayout();
            var surface = off.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("menuSurface"));
            foreach (int index in new[] { 0, 2 })
            {
                var item = Assert.IsType<ComboBoxItem>(combo.ContainerFromIndex(index));
                var highlight = item.GetVisualChildren().OfType<Border>().Single();
                CheckInset(surface, highlight, highlight.CornerRadius, index == 0, index == 2);
            }
            using (var image = popup.CaptureRenderedFrame())
                if (CaptureDirectory is { } dir) image?.Save(Path.Combine(dir, "menu.png"));
            ClickAt(popup, off);
            Assert.False(combo.IsDropDownOpen);
            Assert.False(Store.Load().Current.Graphics.MaxQuality);
            model.TextureIndex = 2;
            ClickControl(window, "Reset to defaults");
            Assert.True(Store.Load().Current.Graphics.MaxQuality);
            Assert.Equal(2, model.TextureIndex);
            Assert.False(Store.Load().Profiles[1].Graphics.MaxQuality);
            ClickControl(window, "Max Quality");
            Assert.True(combo.IsDropDownOpen);
            Press(window, PhysicalKey.Escape);
            Assert.False(combo.IsDropDownOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task GallerySlidesBothWaysAndSceneClearsAfterExit()
    {
        var model = new MainViewModel(Store, PlayerService, new GalleryGames()) { ReducedMotion = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            window.UpdateLayout();
            var before = ((ISolidColorBrush)window.Resources["Accent"]!).Color;
            model.Colours.Single(c => c.Value == Highlight.Teal).Choose!.Execute(null);
            Assert.Equal(before, ((ISolidColorBrush)window.Resources["Accent"]!).Color);
            await Task.Delay(300);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(before, ((ISolidColorBrush)window.Resources["Accent"]!).Color);
            model.Browse.Catalog.First().Open.Execute(null);
            var game = model.Experience!;
            await game.Pending;
            window.UpdateLayout();
            var scene = window.FindControl<Image>("SceneImage")!;
            Assert.NotNull(scene.Source);
            var gallery = window.GetVisualDescendants().OfType<Gallery>().Single();
            var incoming = Assert.IsType<Image>(gallery.Children[1]);
            game.NextImageCommand.Execute(null);
            Assert.True(Assert.IsType<TranslateTransform>(incoming.RenderTransform).X > 0);
            game.PreviousImageCommand.Execute(null);
            Assert.True(Assert.IsType<TranslateTransform>(incoming.RenderTransform).X < 0);
            await Task.Delay(650);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Capture(window, "gallery");
            Assert.Null(incoming.RenderTransform);
            Assert.Equal(1, window.FindControl<Grid>("GameScene")!.Opacity);
            model.CloseExperience();
            await Task.Delay(420);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(scene.Source);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task DetailsPickerAppliesTheSelectedProfileAndGalleryTracksNavigation()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-test");
        var model = new MainViewModel(Store, PlayerService, new GalleryGames()) { ReducedMotion = true, Minimize = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var card = model.Browse.Catalog.First();
            card.Open.Execute(null);
            var game = Assert.IsType<ExperienceViewModel>(model.Experience);
            await game.Pending;
            var page = window.ExperienceView;
            Capture(window, "details-wide");
            Assert.True(page.SlideControls.IsEffectivelyVisible);
            Assert.Equal((2, 0), page.GalleryMeter.Position);
            Assert.DoesNotContain(page.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == game.Counter);
            ClickControl(window, "Next game image");
            Assert.Equal((2, 1), page.GalleryMeter.Position);
            ClickControl(window, "Next game image");
            Assert.Equal((2, 0), page.GalleryMeter.Position);
            ClickControl(window, "Previous game image");
            Assert.Equal((2, 1), page.GalleryMeter.Position);
            var centre = page.Artwork.TranslatePoint(new Rect(page.Artwork.Bounds.Size).Center, window)!.Value;
            window.MouseMove(centre);
            window.MouseWheel(centre, new Vector(0, -1), RawInputModifiers.Shift);
            Assert.Equal((2, 0), page.GalleryMeter.Position);

            Assert.Same(model, page.Selector.DataContext);
            ClickControl(window, "Choose launch profile");
            var flyout = Assert.IsType<Flyout>(page.Selector.Picker.Flyout);
            Assert.True(flyout.IsOpen);
            var menu = Assert.IsAssignableFrom<Control>(flyout.Content);
            var popup = TopLevel.GetTopLevel(menu)!;
            popup.UpdateLayout();
            var option = menu.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Performance");
            ClickAt(popup, option.FindAncestorOfType<Button>()!);
            Assert.False(flyout.IsOpen);
            Assert.Equal("Performance", Store.Load().Current.Name);
            Assert.Equal("Performance", page.Selector.PickerLabel.Text);
            Assert.Equal("Performance", window.HomeView.Selector.PickerLabel.Text);
            window.Width = 720;
            window.Height = 590;
            Capture(window, "details-compact");
            Assert.True(page.Selector.IsEffectivelyVisible);
            ClickControl(window, "Play experience");
            if (game.PlayCommand.ExecutionTask is { } task) await task;
            Assert.Equal(Profile.Create(Preset.Performance).Graphics, PlayerService.Configured);
            Assert.Equal(card.Game.PlaceId, PlayerService.Joined?.Place);
        }
        finally { window.Close(); }
    }

    private sealed class GalleryGames : IDiscovery
    {
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) =>
            Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, g.Name, 100, null)
            {
                Gallery = [new Uri("https://tr.rbxcdn.com/first"), new Uri("https://tr.rbxcdn.com/second")]
            }).ToArray());
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage([], null));
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token)
        {
            using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Machy/Assets/Machy.png"));
            using var bytes = new MemoryStream();
            asset.CopyTo(bytes);
            return Task.FromResult(bytes.ToArray());
        }
    }

    [AvaloniaFact]
    public void ProfileDropdownEditsActiveFlagsAndGameShortcutPersists()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, GameShortcut = 1 };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Profiles");
            Click(window, "Performance");
            window.UpdateLayout();
            ClickControl(window, "Profile FFlags");
            var panel = window.GetVisualDescendants().OfType<ProfilePage>().Single();
            window.UpdateLayout();
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            scroll.Offset = new Vector(0, 470);
            Capture(window, "profile-flags");
            Assert.Equal(18, model.ProfileGroups.Sum(group => group.Rows.Length));
            Assert.Contains(panel.GetVisualDescendants().OfType<Scrubber>(), c => c.IsEffectivelyVisible);
            OptionRow Quality() => model.ProfileGroups.SelectMany(group => group.Rows)
                .Single(row => row.Spec.Name == "DFIntDebugFRMQualityLevelOverride");
            Assert.Equal("Higher FPS", model.Choices[1].Caption);
            Assert.Equal("Sharper visuals", model.Choices[2].Caption);
            Assert.Equal(1, Quality().Position);
            Quality().Position = 5;
            Assert.Equal("Customized", model.Choices[1].Caption);
            model.Choices[2].Select.Execute(null);
            Assert.Equal(21, Quality().Position);
            model.Choices[1].Select.Execute(null);
            Assert.Equal(5, Quality().Position);
            model.Page = Section.FastFlags;
            Assert.Empty(model.ProfileGroups);
            Assert.Equal(5, model.AdvancedGroups.SelectMany(group => group.Rows)
                .Single(row => row.Spec.Name == "DFIntDebugFRMQualityLevelOverride").Position);
            Assert.Equal(1, Store.Load().GameShortcut);
            Press(window, PhysicalKey.G, RawInputModifiers.Control);
            Assert.False(model.Search.IsOpen);
            Press(window, PhysicalKey.G, RawInputModifiers.Control | RawInputModifiers.Shift);
            Assert.True(model.Search.GamesOnly);
            Press(window, PhysicalKey.G, RawInputModifiers.Control | RawInputModifiers.Shift);
            Assert.True(model.Search.GamesOnly);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task LiveRefreshKeepsCardIdentityOrderAndScrollModel()
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames());
        using var browse = model.Browse;
        browse.SetRecent([Game.Catalog[0].PlaceId]);
        await browse.RecentLoad;
        await browse.MoreCommand.ExecuteAsync(null);
        var before = browse.VisibleGames.ToArray();
        var recent = browse.Recent.Single();
        Assert.True(await browse.RefreshVisibleAsync(before.Take(2)));
        Assert.Equal(before, browse.VisibleGames);
        Assert.Same(recent, browse.Recent.Single());
        Assert.Equal(3, recent.Details?.Playing);
        Assert.Equal(3, before[1].Details?.Playing);
        Assert.Equal(2, before[2].Details?.Playing);
    }

    [AvaloniaFact]
    public async Task OneHomeRefreshUpdatesBothLists()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Recents = [123456];
        var model = new MainViewModel(Store, PlayerService, new LiveGames()) { ReducedMotion = true };
        await model.PollAsync(true, default);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "combined-refresh");
            var browse = model.Browse;
            var recent = Assert.Single(browse.Recent);
            var feed = browse.VisibleGames.First();
            var before = (recent.Playing, feed.Playing);
            var refresh = Assert.Single(window.HomeView.GetVisualDescendants().OfType<Button>(),
                b => b.Content is Glyph { Kind: "Refresh" });
            Assert.Same(browse.RefreshCommand, refresh.Command);
            ClickControl(window, "Refresh games");
            if (browse.RefreshCommand.ExecutionTask is { } task) await task;
            await browse.RecentLoad;
            Assert.NotEqual(before.Item1, recent.Playing);
            Assert.NotEqual(before.Item2, feed.Playing);
            Assert.Equal("—", feed.Visits);
            Assert.Equal("—", feed.Capacity);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HomePreloadsAnotherBatchWithoutScrolling()
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames()) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            window.UpdateLayout();
            await Task.Delay(150);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, window.FindControl<ScrollViewer>("Scroll")!.Offset.Y);
            Assert.True(model.Browse.VisibleGames.Count > 12);
        }
        finally { window.Close(); }
    }

    private sealed class LiveGames : IDiscovery
    {
        private int _round;
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token)
        {
            _round++;
            return Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, g.Name, _round, null)).ToArray());
        }
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage(Game.Catalog, null));
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class FeatureService : IDiscovery
    {
        public Dictionary<Uri, byte[]> Images { get; } = [];
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) => Task.FromResult<GameDetails[]>([]);
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage([], null));
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => Task.FromResult(Images[uri]);
    }

    [AvaloniaFact]
    public async Task SlideshowResumesFromTheSamePointAfterMinimizing()
    {
        var model = new MainViewModel(Store, PlayerService, new FeatureService()) { ReducedMotion = false };
        for (int id = 1; id <= 2; id++)
        {
            var card = new GameCard(new Game(id, id, $"Game {id}", "Adventure"), _ => { });
            var url = new Uri($"https://t0.rbxcdn.com/{id}");
            card.Apply(new GameDetails(id, card.Game.Name, 100, url) { UniverseId = id });
            card.ReplaceThumbnail(new RenderTargetBitmap(new PixelSize(96, 54)), url);
            model.Browse.VisibleGames.Add(card);
        }
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.HomeView;
            async Task WaitForProgress(double previous)
            {
                for (int i = 0; i < 80 && home.Progress <= previous; i++) await Task.Delay(25);
                Assert.True(home.Progress > previous);
            }
            await WaitForProgress(0);
            var slide = home.Rotation.Current;
            var progress = home.Progress;
            window.WindowState = WindowState.Minimized;
            await Task.Delay(300);
            Assert.Equal(progress, home.Progress);
            window.WindowState = WindowState.Normal;
            Assert.Equal(progress, home.Progress);
            await WaitForProgress(progress);
            Assert.Same(slide, home.Rotation.Current);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task FeaturedGameFollowsTheArtAndTheViewport()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-ready");
        PlayerService.Recents = [91, 92];
        var service = new FeatureService();
        var model = new MainViewModel(Store, PlayerService, service) { Minimize = false, ReducedMotion = true, ThemeIndex = 1 };
        await model.PollAsync(true, default);
        // Deterministic covers, including the same universe in both lists.
        void Paint(GameCard card, long id, string name, string colour)
        {
            card.Apply(new GameDetails(card.Game.PlaceId, name, 4250, new Uri($"https://t0.rbxcdn.com/{id}"))
                { UniverseId = id, Genre = "Adventure", Visits = 12_300_000, MaxPlayers = 24 });
            var cover = new RenderTargetBitmap(new PixelSize(768, 432));
            using (var dc = cover.CreateDrawingContext())
            {
                dc.FillRectangle(new LinearGradientBrush
                {
                    StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight,
                    GradientStops = { new(Colors.MidnightBlue, 0), new(Color.Parse(colour), 1) }
                }, new Rect(0, 0, 768, 432));
                dc.DrawEllipse(Brushes.LemonChiffon, null, new Point(540, 187), 82, 82);
                dc.DrawGeometry(Brushes.MidnightBlue, null, Geometry.Parse("M0 230L300 100L515 321L670 196L768 258V432H0Z"));
            }
            using var bytes = new MemoryStream();
            cover.Save(bytes);
            service.Images[card.Details!.Thumbnail!] = bytes.ToArray();
            card.ReplaceThumbnail(cover, card.Details.Thumbnail);
        }
        var recent = model.Browse.Recent;
        Paint(recent[0], 100, "Sunset Valley", "#FF8061");
        Paint(recent[1], 200, "Night Shift", "#82AEFF");
        foreach (var (i, name) in new[] { "Sunset Valley", "Summit", "Daybreak", "Northbound" }.Index())
        {
            var card = new GameCard(new Game(300 + i, 100 + i, name, "Adventure"), _ => { });
            Paint(card, 100 + i, name, i % 2 == 0 ? "#FF8061" : "#41DEBB");
            model.Browse.VisibleGames.Add(card);
        }
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.FindControl<HomePage>("HomeView")!;
            var art = window.FindControl<Image>("StageArt")!;
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            var front = home.FindControl<Grid>("Front")!;
            var play = home.FindControl<Button>("PlayFeatured")!;
            Capture(window, "feature");
            static void AssertStats(Control scope)
            {
                var controls = scope.GetVisualDescendants().ToArray();
                foreach (var kind in new[] { "Playing", "Visits", "Players" })
                    Assert.Contains(controls.OfType<Glyph>(), icon => icon.Kind == kind);
                var values = controls.OfType<RollingText>().Select(t => t.Text).ToArray();
                Assert.Contains(4.25.ToString("0.#") + "K", values);
                Assert.Contains(12.3.ToString("0.#") + "M", values);
                Assert.Contains("24", values);
            }
            AssertStats(home.Caption);
            AssertStats(home.RecentCards.ContainerFromIndex(0)!);
            AssertStats(home.DiscoverCards.ContainerFromIndex(0)!);
            Assert.Same(recent[0].Cover, art.Source);
            Assert.Equal(scroll.Bounds.Height, front.Bounds.Height);
            Assert.Same(window.Resources["PlayFill"], play.Background);
            Assert.Same(window.Resources["OnPlay"], play.Foreground);
            ClickControl(window, "Toggle sidebar");
            Capture(window, "feature-expanded");
            Assert.True(home.Previous.Bounds.Left > 120);
            Assert.Equal(0, home.Rotation.Index);
            Assert.Equal(5, home.Rotation.Count);
            Assert.Equal(205, window.FindControl<Border>("PageMarker")!.Width);
            ClickControl(window, "Toggle sidebar");
            window.MouseWheel(new Point(760, 420), new Vector(-1, 0));
            Assert.Same(model.Browse.VisibleGames[1].Cover, art.Source);
            window.MouseWheel(new Point(760, 420), new Vector(0, 1), RawInputModifiers.Shift);
            Assert.Same(recent[0].Cover, art.Source);
            Assert.Equal(0, scroll.Offset.Y);
            ClickControl(window, "Next featured game");
            Assert.Same(model.Browse.VisibleGames[1].Cover, art.Source);
            Assert.Equal(1, home.Rotation.Index);
            ClickControl(window, "Play featured game");
            if (model.PlayFeaturedCommand.ExecutionTask is { } launch) await launch;
            Assert.Equal(301L, PlayerService.Joined?.Place);
            Assert.Same(PlayerService.Installation, PlayerService.JoinedPlayer);
            ClickControl(window, "Previous featured game");
            ClickControl(window, "View featured game");
            Assert.Equal(91L, model.Experience?.Place);
            Capture(window, "game-statistics");
            Assert.False(window.ExperienceView.SlideControls.IsVisible);
            foreach (var kind in new[] { "Playing", "Visits", "Players" })
                Assert.Contains(window.ExperienceView.Stats.GetVisualDescendants().OfType<Glyph>(), icon => icon.Kind == kind);
            Press(window, PhysicalKey.Escape);
            Capture(window, "feature-back");
            Assert.Same(recent[0].Cover, art.Source);
            ClickControl(window, "Browse games");
            Assert.True(scroll.Offset.Y > 0);
            window.MouseMove(new Point(4, 5));
            Capture(window, "feature-theme");
            Border[] vignette = [window.HorizontalVignette, window.VerticalVignette];
            Assert.True(RenderOptions.GetRequiresFullOpacityHandling(window.HomeStage));
            Assert.All(vignette, edge => Assert.Equal(1, edge.Opacity));
            Assert.Equal(0, window.ArtLayers.Opacity);
            for (int i = 0; i < 30 && !recent[1].HasThumbnail; i++) await Task.Delay(20);
            Assert.True(recent[1].HasThumbnail);
            var tile = home.FindControl<ItemsControl>("RecentCards")!.ContainerFromIndex(1)!;
            window.MouseMove(tile.TranslatePoint(new Rect(tile.Bounds.Size).Center, window)!.Value);
            Assert.NotSame(recent[1].Cover, art.Source);
            window.MouseMove(new Point(4, 5));
            await Task.Delay(90);
            Assert.Equal(0, window.ArtLayers.Opacity);
            Assert.NotSame(recent[1].Cover, art.Source);

            async Task HoverSecondCard()
            {
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                window.MouseMove(tile.TranslatePoint(new Rect(tile.Bounds.Size).Center, window)!.Value);
                for (int i = 0; i < 50 && art.Source != recent[1].Cover; i++) await Task.Delay(10);
                Assert.True(elapsed.ElapsedMilliseconds >= 45);
            }
            await HoverSecondCard();
            Capture(window, "feature-grid");
            Assert.Equal(1, window.ArtLayers.Opacity);
            Assert.Same(recent[1].Cover, art.Source);
            Assert.True(Assert.IsType<BlurEffect>(art.Effect).Radius > 1);
            window.Width = 720;
            window.Height = 590;
            window.MouseMove(new Point(4, 5));
            scroll.Offset = default;
            Capture(window, "feature-small");
            Assert.All(vignette, edge => Assert.Equal(.78, edge.Opacity));
            Assert.Equal(1, window.ArtLayers.Opacity);
            var marker = window.FindControl<Border>("PageMarker")!;
            var selected = window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.IsEffectivelyVisible && b.Classes.Contains("nav") && b.Classes.Contains("current"));
            Assert.Equal(selected.TranslatePoint(default, window), marker.TranslatePoint(default, window));
            Assert.Same(recent[0].Cover, art.Source);
            Assert.Null(art.Effect);
            Assert.Equal(BitmapInterpolationMode.HighQuality, RenderOptions.GetBitmapInterpolationMode(art));
            model.ReducedMotion = false;
            bool entered = false;
            tile.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.OpacityProperty && tile.Opacity < 1) entered = true;
            };
            scroll.Offset = new Vector(0, scroll.Viewport.Height / 2);
            Capture(window, "feature-half");
            Assert.True(entered);
            Assert.All(vignette, edge => Assert.Equal(.89, edge.Opacity, 2));
            Assert.Equal(.5, window.ArtLayers.Opacity, 2);
            Assert.InRange(Assert.IsType<BlurEffect>(art.Effect).Radius, 9, 13);
            Assert.Equal(BitmapInterpolationMode.LowQuality, RenderOptions.GetBitmapInterpolationMode(art));
            // The library is interactive before the hero has scrolled completely away.
            await HoverSecondCard();
            Capture(window, "partial-preview");
            Assert.Same(recent[1].Cover, art.Source);
            Assert.Null(window.LeavingArt.Source);
            async Task SettleBackdrop(double target)
            {
                for (int i = 0; i < 50 && window.ArtLayers.Opacity != target; i++)
                {
                    await Task.Delay(20);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                }
            }
            await SettleBackdrop(1);
            Assert.Equal(1, window.ArtLayers.Opacity);
            var previewBlur = Assert.IsType<BlurEffect>(art.Effect).Radius;
            // A headless capture can drain the entire animation. Inspect the layers
            // during the fade itself, including the first frame after pointer exit.
            var frames = new List<(double Opacity, IImage? Cover, double? Blur, IImage? Leaving)>();
            void ObserveFade(object? sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == Visual.OpacityProperty && window.ArtLayers.Opacity is > 0 and < 1)
                    frames.Add((window.ArtLayers.Opacity, art.Source, (art.Effect as BlurEffect)?.Radius, window.LeavingArt.Source));
            }
            window.ArtLayers.PropertyChanged += ObserveFade;
            window.MouseMove(new Point(4, 5));
            Capture(window, "partial-exit");
            await SettleBackdrop(0);
            window.ArtLayers.PropertyChanged -= ObserveFade;
            Assert.True(RenderOptions.GetRequiresFullOpacityHandling(window.ArtLayers));
            Assert.NotEmpty(frames);
            Assert.All(frames, frame =>
            {
                Assert.Same(recent[1].Cover, frame.Cover);
                Assert.Equal(previewBlur, frame.Blur);
                Assert.Null(frame.Leaving);
            });
            Assert.True(frames.Select(f => f.Opacity).SequenceEqual(frames.Select(f => f.Opacity).OrderDescending()));
            Assert.Equal(0, window.ArtLayers.Opacity);
            Assert.Null(art.Source);
            Assert.Null(art.Effect);
            scroll.Offset = default;
            window.UpdateLayout();
            // No animation ticks or delays should be needed on the return to the top.
            Assert.All(vignette, edge => Assert.Equal(.78, edge.Opacity));
            Assert.Equal(1, window.ArtLayers.Opacity);
            Assert.Equal(1, art.Opacity);
            ClickControl(window, "Pause slideshow");
            Assert.Equal("Resume slideshow", AutomationProperties.GetName(home.FindControl<Button>("Pause")!));
            // Trigger directly so we can observe the first frame before the headless dispatcher drains it.
            var next = home.GetVisualDescendants().OfType<Button>()
                .Single(b => AutomationProperties.GetName(b) == "Next featured game");
            var motion = Assert.IsType<TranslateTransform>(art.RenderTransform);
            next.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(motion.X > 0);
            Assert.Equal(0, motion.Y);
            Capture(window, "feature-motion");
            for (var i = 0; i < 50 && motion.X > 0; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.Equal(0, motion.X);
            Assert.Null(art.Effect);
            Assert.Null(window.FindControl<Image>("LeavingArt")!.Source);
            Assert.Same(model.Browse.VisibleGames[1].Cover, art.Source);
            Assert.Equal("Summit", home.FindControl<TextBlock>("GameTitle")!.Text);
            home.SlideControls.Classes.Remove("hint");
            var arrow = home.Next;
            var centre = arrow.TranslatePoint(new Rect(arrow.Bounds.Size).Center, window)!.Value;
            window.MouseMove(centre - new Vector(64, 0));
            Assert.Contains("near", arrow.Classes);
            Assert.DoesNotContain("near", home.Previous.Classes);
            window.MouseMove(centre);
            window.MouseDown(centre, MouseButton.Left);
            await Task.Delay(230);
            Capture(window, "arrow-held");
            Assert.True(arrow.IsPressed);
            Assert.InRange(arrow.RenderTransform!.Value.M11, .89, .97);
            window.MouseUp(centre, MouseButton.Left);
            window.MouseMove(new Point(4, 5));
            await Task.Delay(400);
            Capture(window, "arrow-hidden");
            Assert.False(arrow.IsPressed);
            Assert.DoesNotContain("near", arrow.Classes);
            Assert.Equal(1, arrow.RenderTransform?.Value.M11 ?? 1, 2);
            Assert.Equal(0, arrow.Opacity, 2);
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            Capture(window, "feature-search");
            var input = home.FindControl<TextBox>("GameInput")!;
            Assert.True(input.IsFocused);
            Assert.InRange(input.TranslatePoint(default, scroll)!.Value.Y, 0, scroll.Bounds.Height - input.Bounds.Height);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RecentGridUsesTheSameColumnsAsDiscovery()
    {
        var model = new MainViewModel(Store, PlayerService);
        model.Browse.SetRecent(Game.Catalog.Take(8).Select(g => g.PlaceId).ToArray());
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var cards = window.FindControl<HomePage>("HomeView")!.FindControl<ItemsControl>("RecentCards")!;
            foreach (var (width, columns) in new[] { (1180, 4), (720, 3) })
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var first = cards.ContainerFromIndex(0)!.Bounds;
                var next = cards.ContainerFromIndex(columns)!.Bounds;
                Assert.Equal(first.X, next.X);
                Assert.True(next.Y >= first.Bottom);
                Assert.Equal(first.Y, cards.ContainerFromIndex(columns - 1)!.Bounds.Y);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RecentOverflowSearchesAllLocalGamesAndRestoresHome()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.Browse.SetRecent(Enumerable.Range(101, 12).Select(x => (long)x).ToArray());
        foreach (var card in model.Browse.Recent)
        {
            using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Machy/Assets/Machy.png"));
            card.ReplaceThumbnail(new Bitmap(asset));
        }
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.FindControl<HomePage>("HomeView")!;
            Capture(window, "stack");
            Assert.Equal(8, home.RecentCards.ItemCount);
            Assert.Equal(5, Assert.IsType<RecentStack>(home.RecentCards.Items[7]).Games.Length);
            var stack = home.RecentCards.ContainerFromIndex(7)!;
            window.MouseMove(stack.TranslatePoint(new Rect(stack.Bounds.Size).Center, window)!.Value);
            Capture(window, "stack-peek");
            Assert.Contains("peeking", home.Classes);
            ClickControl(window, "View all recently played games");
            Assert.DoesNotContain("peeking", home.Classes);
            Capture(window, "all-history");
            Assert.True(home.InHistory);
            Assert.Equal(12, home.HistoryCards.ItemCount);
            ClickControl(window, "Search history");
            Assert.True(home.HistoryInput.IsFocused);
            home.HistoryInput.Text = "place 112";
            Capture(window, "filtered-history");
            Assert.Equal(1, home.HistoryCards.ItemCount);
            Assert.Same(model.Browse.Recent.Last(), home.HistoryCards.Items[0]);
            model.Browse.Recent.Last().Open.Execute(null);
            Assert.True(model.ViewingGame);
            Press(window, PhysicalKey.Escape);
            Capture(window, "history-return");
            Assert.True(home.InHistory);
            Assert.Equal("place 112", home.HistoryInput.Text);
            Press(window, PhysicalKey.Escape);
            Capture(window, "cleared-history");
            Assert.Equal(12, home.HistoryCards.ItemCount);
            ClickControl(window, "Back to Home");
            Assert.False(home.InHistory);
            window.Width = 720;
            Capture(window, "narrow-stack");
            Assert.Equal(6, home.RecentCards.ItemCount);
            model.Browse.SetRecent([101, 102, 103, 104, 105, 106]);
            Capture(window, "exact-fit");
            Assert.All(home.RecentCards.Items, item => Assert.IsType<GameCard>(item));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HomeKeepsVisibleCoversAndRestoresScrollAcrossNavigation()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var cards = Enumerable.Range(1, 40).Select(i => new GameCard(new Game(i, i, $"Test {i}", "Adventure"), _ => { })).ToArray();
        foreach (var card in cards) model.Browse.VisibleGames.Add(card);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            window.UpdateLayout();
            scroll.Offset = new Vector(0, 510);
            window.UpdateLayout();
            await Task.Delay(160);
            var tiles = window.FindControl<HomePage>("HomeView")!.FindControl<ItemsControl>("DiscoverCards")!;
            var visible = Enumerable.Range(0, tiles.ItemCount).Select(i => tiles.ContainerFromIndex(i)!)
                .Where(tile => tile.TranslatePoint(default, scroll)!.Value.Y is > 10 and < 440)
                .Select(tile => (GameCard)tile.DataContext!).ToArray();
            Assert.True(visible.Length >= 2);
            foreach (var card in visible)
            {
                using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Machy/Assets/Machy.png"));
                card.ReplaceThumbnail(new Bitmap(asset));
            }
            var cover = visible[1].Cover;
            model.Browse.Catalog.Last().Open.Execute(null);
            Assert.True(model.ViewingGame);
            await Task.Delay(170);
            Assert.Same(cover, visible[1].Cover);
            model.NavigateCommand.Execute(Section.Profiles);
            await Task.Delay(170);
            Assert.Same(cover, visible[1].Cover);
            model.Page = Section.Home;
            await Task.Delay(170);
            Assert.Equal(510, scroll.Offset.Y);
            Assert.Same(cover, visible[1].Cover);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SearchFilterMenuBlursOnlyFlaggedResults()
    {
        Store.Save(new Preferences { Tools = new Toolkit { Shortcuts = [new(10, "Grow a Garden"), new(11, "Garden Tales")] } });
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            model.Browse.Search.Query = "garden";
            window.UpdateLayout();
            var picker = window.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => AutomationProperties.GetName(c) == "Game search filter");
            Assert.True(picker.IsEffectivelyVisible);
            var labels = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("gameTitle"));
            Assert.IsType<BlurEffect>(labels.Single(t => t.Text == "Grow a Garden").Effect);
            Assert.Null(labels.Single(t => t.Text == "Garden Tales").Effect);
            Capture(window, "search-filter");
            picker.SelectedIndex = 1;
            Assert.Equal("Garden Tales", Assert.Single(model.Browse.Displayed).Name);
            picker.SelectedIndex = 2;
            window.UpdateLayout();
            Assert.Equal(2, model.Browse.Displayed.Count());
            Assert.Null(labels.Single(t => t.Text == "Grow a Garden").Effect);
        }
        finally { window.Close(); }
    }

    private sealed class ServersService : IDiscovery
    {
        public List<(string? Cursor, int Limit)> Pages { get; } = [];
        public Task<ServerPage> ServersAsync(long place, string? cursor, CancellationToken token,
            ServerOrder order, bool excludeFull, int limit)
        {
            Pages.Add((cursor, limit));
            return Task.FromResult(new ServerPage(Enumerable.Range(1, limit)
                .Select(i => new Server(Guid.NewGuid(), i, 50, i + 10, 60)).ToArray(), cursor == null ? "page2" : null));
        }
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage([], null));
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) => Task.FromResult<GameDetails[]>([]);
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => throw new NotSupportedException();
    }

    [AvaloniaFact]
    public async Task CompactCardsOnlyScrollAndPrefetchAfterShowAll()
    {
        var service = new ServersService();
        var model = new MainViewModel(Store, PlayerService, service) { ReducedMotion = true };
        var window = new MainWindow(model) { Width = 770 };
        window.Show();
        try
        {
            model.Browse.Catalog.First().Open.Execute(null);
            var game = model.Experience!;
            await game.ToggleServersCommand.ExecuteAsync(null);
            window.UpdateLayout();
            var browser = window.FindControl<ExperiencePage>("ExperienceView")!.GetVisualDescendants().OfType<ServerBrowser>().Single();
            var list = browser.FindControl<ScrollViewer>("List")!;
            Assert.Equal(2 * game.Browser.Columns, game.Browser.Visible.Count);
            var server = list.GetVisualDescendants().OfType<ServerTile>().First();
            var frame = Assert.IsType<Border>(server.Content);
            var join = frame.GetVisualDescendants().OfType<Button>().Single();
            CheckInset(frame, join, join.CornerRadius, false, true);
            Assert.Equal(0, list.ScrollBarMaximum.Y);
            Assert.Single(service.Pages);
            await game.Browser.ToggleCommand.ExecuteAsync(null);
            window.UpdateLayout();
            Assert.True(list.ScrollBarMaximum.Y > 0);
            Assert.Equal(50, service.Pages.Last().Limit);
            window.FindControl<ScrollViewer>("Scroll")!.Offset = new Vector(0, 280);
            Capture(window, "server-all");
            model.ReducedMotion = false;
            Assert.Contains("motion", window.Classes);
            Assert.Equal(0, list.Offset.Y);
            var point = list.TranslatePoint(new Point(120, 64), window)!.Value;
            var offsets = new List<double>();
            list.PropertyChanged += (_, e) =>
            {
                if (e.Property == ScrollViewer.OffsetProperty) offsets.Add(list.Offset.Y);
            };
            window.MouseWheel(point, new Vector(0, -1), RawInputModifiers.None);
            Assert.Contains(offsets, y => y > 0 && y < 96);
            await Task.Delay(260);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(list.Offset.Y, 95, 97);
            model.ReducedMotion = true;
            list.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("page2", service.Pages.Last().Cursor);
            Assert.Equal(100, game.Browser.Visible.Count);
            await game.Browser.ToggleCommand.ExecuteAsync(null);
            window.UpdateLayout();
            Assert.Equal(0, list.ScrollBarMaximum.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task GameEntranceAndServerExpansionAnimateToRest()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            model.Browse.Catalog.First().Open.Execute(null);
            var page = window.FindControl<ExperiencePage>("ExperienceView")!;
            var play = page.FindControl<Grid>("PlaySlot")!;
            Assert.True(play.Opacity < 1);
            var vm = model.Experience!;
            for (var i = 1; i <= 8; i++)
                vm.Servers.Add(new ServerRow(new Server(Guid.NewGuid(), i, 12, 30, 60), vm.Back));
            window.UpdateLayout();
            var panel = page.GetVisualDescendants().OfType<ServerPanel>().Single();
            vm.ShowServers = true;
            window.UpdateLayout();
            Assert.Equal(0, panel.Bounds.Height);
            await Task.Delay(600);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(panel.Bounds.Height > 300);
            Assert.Equal(1, play.Opacity);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HistoryArrowsPageAndServerPanelMovesStats()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.Browse.SetRecent(Game.Catalog.Take(8).Select(g => g.PlaceId).ToArray());
        using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Machy/Assets/Machy.png"));
        using var bytes = new MemoryStream();
        asset.CopyTo(bytes);
        using var http = new HttpClient(new PreviewResponses(bytes.ToArray()));
        var window = new MainWindow(model, http);
        async Task WaitForPreview()
        {
            for (int i = 0; i < 50; i++)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
                if (window.GetVisualDescendants().OfType<PreviewImage>().Any(p => p.IsEffectivelyVisible && p.Source != null)) return;
                await Task.Delay(30);
            }
            Assert.Fail("No visible preview decoded.");
        }
        window.Show();
        try
        {
            Capture(window, "history-row");
            var recent = window.FindControl<HomePage>("HomeView")!.FindControl<ItemsControl>("RecentCards")!;
            Assert.Equal(model.Browse.Recent.Length, recent.ItemCount);
            model.Browse.Recent.First().Open.Execute(null);
            Capture(window, "before-servers");
            var page = window.FindControl<ExperiencePage>("ExperienceView")!;
            var stats = page.FindControl<Border>("Stats")!;
            var start = stats.Bounds.Y;
            var vm = model.Experience!;
            for (var i = 1; i <= 9; i++)
                vm.Servers.Add(new ServerRow(new Server(Guid.NewGuid(), i, 12, 30, 60) { PlayerTokens = ["one", "two", "three", "four", "five"] }, vm.Back));
            ClickControl(window, "Public servers");
            await WaitForPreview();
            Capture(window, "open-servers");
            Assert.True(stats.Bounds.Y > start + 300);
            ClickControl(window, "Public servers");
            Capture(window, "closed-servers");
            Assert.Equal(start, stats.Bounds.Y);
            model.NavigateCommand.Execute(Section.Mods);
            model.Community = [new PackListing(new CommunityPack("Example", "Studio", "Sample pack",
                "https://cdn.froststrap.xyz/Download/Test.zip", new string('A',64),
                "https://cdn.froststrap.xyz/Thumbnails/Test.png"), new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => Task.CompletedTask))];
            window.UpdateLayout();
            window.FindControl<ScrollViewer>("Scroll")!.ScrollToEnd();
            window.UpdateLayout();
            await WaitForPreview();
            Capture(window, "mod-preview");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void TypingGlideRestoresNativeCaretOnBlurAndHonoursReducedMotion()
    {
        var model = new MainViewModel(Store, PlayerService);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var caret = window.FindControl<Border>("TypingCaret")!;
            var moved = false;
            var positions = new List<double>();
            var transform = Assert.IsType<TranslateTransform>(caret.RenderTransform);
            transform.PropertyChanged += (_, e) =>
            {
                if (e.Property == TranslateTransform.XProperty && caret.IsVisible) positions.Add(transform.X);
            };
            caret.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.IsVisibleProperty && caret.IsVisible) moved = true;
            };
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            window.KeyTextInput("a");
            Dispatcher.UIThread.RunJobs();
            window.KeyTextInput("b");
            Dispatcher.UIThread.RunJobs();
            Assert.True(moved);
            foreach (var letter in "cdefghi")
            {
                window.KeyTextInput(letter.ToString());
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            }
            Assert.NotEmpty(positions);
            Assert.Equal(positions.Order(), positions);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.False(caret.IsVisible);
            model.ReducedMotion = true;
            moved = false;
            window.KeyTextInput("c");
            Dispatcher.UIThread.RunJobs();
            Assert.False(moved);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void FoldedNavigationNeverSamplesPreviousSelection()
    {
        var model = new MainViewModel(Store, PlayerService) { ThemeIndex = 1, Backdrop = 2, MotionBlur = 100 };
        model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var rail = window.FindControl<Grid>("Navigation")!;
            var glass = rail.GetVisualDescendants().OfType<RailGlass>().ToArray();
            Assert.NotEmpty(glass);
            foreach (var title in new[] { "Profiles", "Graphics", "Profiles", "Home" })
            {
                var button = rail.GetVisualDescendants().OfType<Button>()
                    .Single(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == title);
                var centre = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
                window.MouseMove(centre);
                window.MouseDown(centre, MouseButton.Left);
                Assert.Null(button.Effect);
                window.MouseUp(centre, MouseButton.Left);
                window.MouseMove(new Point(360, 32));
                Capture(window, "rail-" + title);
                Assert.All(glass, g => Assert.False(g.BlurContent));
                Assert.Contains("current", button.Classes);
            }
            ClickControl(window, "Toggle sidebar");
            Assert.All(glass, g => Assert.True(g.BlurContent));
            ClickControl(window, "Profiles");
            Assert.All(glass, g => Assert.False(g.BlurContent));
            Assert.Null(rail.Effect);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SidebarToggleStaysAnchoredAndSearchReopensDuringExit()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        Assert.Equal(Highlight.Blue, model.Highlight);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var toggle = window.FindControl<Button>("Collapse")!;
            Assert.Contains("folded", window.Classes);
            ClickAt(window, toggle);
            Assert.DoesNotContain("folded", window.Classes);
            var origin = toggle.Bounds.Center;
            ClickAt(window, toggle);
            Assert.Contains("folded", window.Classes);
            Assert.Equal(origin, toggle.Bounds.Center);
            window.MouseMove(new Point(340, 40));
            Capture(window, "folded");
            Assert.Equal(1, window.FindControl<Border>("RailLogo")!.Opacity);
            window.MouseMove(new Point(35, 38));
            Capture(window, "hover-toggle");
            Assert.Equal(0, window.FindControl<Border>("RailLogo")!.Opacity);
            ClickAt(window, toggle);
            Assert.DoesNotContain("folded", window.Classes);
            ClickAt(window, toggle);
            model.Browse.Catalog.First().Open.Execute(null);
            Capture(window, "experience");
            Assert.True(model.ViewingGame);
            Press(window, PhysicalKey.Escape);
            Assert.False(model.ViewingGame);
            model.ReducedMotion = false;
            var panel = window.FindControl<SearchPanel>("Spotlight")!;
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(model.Search.IsOpen);
            // RunJobs drains animation frames. Inspect the start of dismissal synchronously.
            model.Search.CloseCommand.Execute(null);
            Assert.True(panel.IsVisible);
            Assert.False(panel.IsHitTestVisible);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(panel.IsHitTestVisible);
            model.ReducedMotion = true;
            Press(window, PhysicalKey.Escape);
            Assert.False(panel.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PageMotionUsesSidebarOrderAndHonoursReduceMotion()
    {
        var model = new MainViewModel(Store, PlayerService);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var pages = window.FindControl<Grid>("Pages")!;
            var offset = Assert.IsType<TranslateTransform>(pages.RenderTransform);
            var marker = window.FindControl<Border>("PageMarker")!;
            var position = Assert.IsType<TranslateTransform>(marker.RenderTransform);
            var home = position.Y;
            Assert.True(home > 0);
            model.NavigateCommand.Execute(Section.Settings);
            Assert.True(offset.Y > 0);
            model.NavigateCommand.Execute(Section.Activity);
            Assert.True(offset.Y < 0);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "About Machy";
            model.Search.Activate();
            Assert.True(model.About);
            Assert.True(offset.Y > 0);

            model.ReducedMotion = true;
            Assert.Equal(0, offset.Y);
            Assert.Equal(1, pages.Opacity);
            Assert.True(position.Y > home);
            model.NavigateCommand.Execute(Section.Home);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(home, position.Y);
            Assert.Equal(0, offset.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void PersonalProfilePersistsAndOpensRecentGames()
    {
        var prefs = Store.Load();
        Store.Save(prefs with { Tools = prefs.Tools with { TrackTime = true, Seconds = 7752,
            GameTimes = new() { [101] = new("Summit", 2040), [102] = new("Sunset Valley", 5712) } } });
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = (int)Appearance.Dark };
        model.Browse.SetRecent([101, 102, 103]);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Assert.Equal([Section.Profile, Section.Settings, Section.About], model.FooterPages.Select(p => p.Page));
            ClickControl(window, "Profile");
            Capture(window, "profile-default");
            Assert.Equal(Section.Profile, model.Page);
            var profile = window.GetVisualDescendants().OfType<PersonalPage>().Single();
            var bio = profile.FindControl<TextBox>("BioInput")!;
            ClickAt(window, bio);
            window.KeyTextInput("Building worlds and chasing sunsets.");
            var avatar = profile.FindControl<Button>("Portrait")!;
            window.MouseMove(avatar.TranslatePoint(new Point(60, 60), window)!.Value);
            Capture(window, "profile-edit");
            Assert.Equal(1, profile.FindControl<Border>("Crayon")!.Opacity);
            Assert.Equal(avatar.Bounds.Width, avatar.Bounds.Height);
            Assert.Equal(profile.Bounds.Width / 2, avatar.TranslatePoint(new Rect(avatar.Bounds.Size).Center, profile)!.Value.X, 0);
            ClickControl(window, "Settings");
            Assert.Equal("Building worlds and chasing sunsets.", Store.Load().Bio);
            ClickControl(window, "Back to main menu");
            Assert.Equal(Section.Profile, model.Page);
            foreach (var (i, title) in new[] { "Summit", "Sunset Valley", "Daybreak" }.Index())
            {
                var card = model.Browse.Recent[i];
                card.Apply(new GameDetails(card.Game.PlaceId, title, 1, null));
                var image = new RenderTargetBitmap(new PixelSize(128, 80));
                using (var dc = image.CreateDrawingContext())
                {
                    dc.FillRectangle(new SolidColorBrush(new[] { Colors.SlateBlue, Colors.Coral, Colors.Teal }[i]), new Rect(0, 0, 128, 80));
                    dc.DrawEllipse(Brushes.LemonChiffon, null, new Point(92, 27), 14, 14);
                    dc.DrawGeometry(Brushes.MidnightBlue, null, Geometry.Parse("M0 67L50 22L104 72L128 55V80H0Z"));
                }
                card.ReplaceThumbnail(image, null);
            }
            window.MouseMove(new Point(2, 3));
            window.UpdateLayout();
            Capture(window, "profile");
            Assert.Equal("0h 34m 00s", model.ProfileRecent[0].Time);
            Assert.Equal("Sunset Valley", model.MostPlayed[0].Card.Name);
            Assert.Equal("No time recorded", model.ProfileRecent[2].Time);
            window.Width = 720;
            window.Height = 590;
            model.ThemeIndex = (int)Appearance.Light;
            Capture(window, "profile-small");
            var link = window.FooterRail.GetVisualDescendants().OfType<Button>().First();
            var marker = window.PageMarker;
            Assert.InRange(Math.Abs(link.TranslatePoint(new Rect(link.Bounds.Size).Center, marker)!.Value.Y
                - marker.Bounds.Height / 2), 0, 1);
            ClickControl(window, "Summit");
            Assert.Equal(101, model.Experience?.Place);
            Press(window, PhysicalKey.Escape);
            Assert.Equal(Section.Profile, model.Page);
            model.ShowRecent = false;
            model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
            Capture(window, "profile-private");
            Assert.Empty(model.ProfileRecent);
            Assert.Empty(model.MostPlayed);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "Profile";
            Assert.Equal("Profile", model.Search.Results[0].Label);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SnowmenTradeSnowballsWithoutBlockingHome()
    {
        var model = new MainViewModel(Store, PlayerService, new FeatureService())
            { ReducedMotion = true, ThemeIndex = (int)Appearance.Dark };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.HomeView;
            var pair = home.Snowmen;
            Assert.False(pair.IsEffectivelyVisible);
            window.Width = 720;
            window.Height = 590;
            model.Themes.Single(t => t.Family.Name == ColourScheme.Snow).Choose.Execute(null);
            Capture(window, "snowmen-compact");
            Assert.True(pair.IsEffectivelyVisible);
            var players = pair.GetVisualChildren().OfType<Button>().ToArray();
            Assert.Equal(2, players.Length);
            Assert.True(players[0].Bounds.Contains(new Point(46, 55)));
            Assert.True(players[1].Bounds.Contains(new Point(154, 55)));
            ClickAt(window, players[0]);
            Assert.Same(players[0], pair.Thrower);
            Assert.False(pair.InFlight);
            Assert.True(players[1].Focus(NavigationMethod.Tab));
            Press(window, PhysicalKey.Space);
            Assert.Same(players[1], pair.Thrower);
            Assert.False(pair.InFlight);

            for (int id = 1; id <= 2; id++)
            {
                var card = new GameCard(new Game(id, id, $"Game {id}", "Adventure"), _ => { });
                var url = new Uri($"https://t0.rbxcdn.com/{id}");
                card.Apply(new GameDetails(id, card.Game.Name, 100, url) { UniverseId = id });
                card.ReplaceThumbnail(new RenderTargetBitmap(new PixelSize(96, 54)), url);
                model.Browse.VisibleGames.Add(card);
            }
            Capture(window, "snowmen-feature");
            Assert.True(home.HasFeature);
            ClickAt(window, players[0]);
            Assert.Same(players[0], pair.Thrower);
            ClickControl(window, "Next featured game");
            Assert.Equal(1, home.Rotation.Index);

            // Inspect the throw on the click itself. Draining the headless render
            // queue can outlast a whole toss on a software renderer.
            model.ReducedMotion = false;
            bool started = false;
            void CheckThrow(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
            {
                Assert.Same(sender, pair.Thrower);
                Assert.True(pair.InFlight);
                started = true;
            }
            players[1].Click += CheckThrow;
            ClickAt(window, players[1]);
            Assert.True(started);
            ClickAt(window, players[0]);
            Assert.Same(players[0], pair.Thrower);
            for (int i = 0; i < 100 && pair.InFlight; i++)
            {
                await Task.Delay(16);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.False(pair.InFlight);
            started = false;
            players[1].Click += (_, _) => model.PerformanceMode = true;
            ClickAt(window, players[1]);
            Assert.True(started);
            Assert.True(model.PerformanceMode);
            Assert.False(pair.InFlight);
            ClickAt(window, players[0]);
            Assert.False(pair.InFlight);
            Assert.Same(players[0], pair.Thrower);
            window.Width = 1100;
            window.Height = 760;
            model.ThemeIndex = (int)Appearance.Light;
            Capture(window, "snowmen-light");
            ClickControl(window, "Browse games");
            Assert.True(window.Scroll.Offset.Y > 0);
            Assert.False(home.SnowScene.IsEnabled);
            model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
            Assert.False(pair.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SnowFollowsVisibilityAndMotionPreferences()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = (int)Appearance.Dark };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var snow = window.FindControl<Snowfall>("Flakes")!;
            Assert.False(snow.IsEffectivelyVisible);
            window.Width = 720;
            Click(window, "Settings");
            ClickControl(window, "Snow colour theme");
            Assert.True(snow.IsEffectivelyVisible);
            Assert.False(snow.IsHitTestVisible);
            Assert.False(snow.Moving);
            Assert.Equal(ColourScheme.Snow, new MainViewModel(Store, PlayerService).CurrentTheme.Name);
            Capture(window, "snow-small");
            model.Page = Section.About;
            Capture(window, "snow-machi");
            Assert.Contains(window.GetVisualDescendants().OfType<ContentControl>(),
                c => c.Classes.Contains("beanie") && c.IsEffectivelyVisible);
            model.Page = Section.Activity;
            Capture(window, "snow-activity");
            model.ReducedMotion = false;
            Assert.True(snow.Moving);
            for (int i = 0; i < 20 && snow.Seconds == 0; i++)
            {
                await Task.Delay(16);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.True(snow.Seconds > 0);
            model.PerformanceMode = true;
            Assert.False(snow.Moving);
            Assert.True(snow.IsEffectivelyVisible);
            model.PerformanceMode = false;
            Assert.True(snow.Moving);
            window.WindowState = WindowState.Minimized;
            Assert.False(snow.Moving);
            window.WindowState = WindowState.Normal;
            Assert.True(snow.Moving);
            window.Hide();
            Assert.False(snow.Moving);
            window.Show();
            Assert.True(snow.Moving);
            model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
            Assert.False(snow.Moving);
            Assert.False(snow.IsEffectivelyVisible);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<ContentControl>(),
                c => c.Classes.Contains("beanie") && c.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ColourThemesApplyToBothModesPreviewsAndSearch()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Settings");
            ClickControl(window, "Teal");
            Assert.Equal(Enum.GetValues<ColourScheme>().Length, model.Themes.Length);
            foreach (var family in ThemeFamily.All)
            {
                ClickControl(window, $"{family.Name} colour theme");
                Assert.Equal(family.Name, Store.Load().Scheme);
                Assert.Equal(Highlight.Teal, model.Highlight);
                Assert.Same(family, Assert.Single(model.Themes, t => t.Selected).Family);
                Assert.All(window.GetVisualDescendants().OfType<ThemePreview>(), p => Assert.Same(family, p.Family));
                foreach (var mode in new[] { Appearance.Dark, Appearance.Light })
                {
                    ClickControl(window, $"{mode} theme");
                    var colours = mode == Appearance.Dark ? family.Dark : family.Light;
                    Assert.Same(colours.Surface, window.FindControl<Border>("Shell")!.Background);
                    Assert.Null(window.FindControl<Border>("Sidebar")!.Background);
                    var accent = ((ISolidColorBrush)window.Resources["SolidAccent"]!).Color;
                    if (family.Name == ColourScheme.Mono)
                    {
                        Assert.Equal(((ISolidColorBrush)colours.Ink).Color, accent);
                        Assert.Equal(accent, ((ISolidColorBrush)window.Resources["PlayFill"]!).Color);
                        Assert.Equal(mode == Appearance.Dark ? Colors.Black : Colors.White,
                            ((ISolidColorBrush)window.Resources["OnPlay"]!).Color);
                    }
                    else Assert.Equal(Color.Parse("#119A99"), accent);
                    if (CaptureDirectory != null)
                        Capture(window, $"{family.Name}-{mode}");
                }
            }
            ClickControl(window, "Open Machy on GitHub");
            Assert.Equal(Destination.Repository, PlayerService.Opened);
            Assert.False(model.Dark);
            ClickControl(window, "Dark theme");
            Assert.True(model.Dark);
            Assert.Equal(ColourScheme.Mono, model.CurrentTheme.Name);
            ClickControl(window, "System theme");
            ClickControl(window, "Ocean colour theme");
            Assert.True(model.SystemSelected);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "Iris";
            model.Search.Activate();
            Assert.Equal(ColourScheme.Iris, model.CurrentTheme.Name);
            var restored = new MainViewModel(Store, PlayerService);
            Assert.Equal(ColourScheme.Iris, restored.CurrentTheme.Name);
            Assert.True(restored.SystemSelected);
            Assert.Equal(Highlight.Teal, restored.Highlight);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HomeWheelMovesImmediatelyAndStopsWhenLeavingHome()
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames());
        var window = new MainWindow(model);
        window.Show();
        try
        {
            window.UpdateLayout();
            var viewer = window.GetVisualDescendants().OfType<ScrollViewer>().Single(c => c.Name == "Scroll");
            var point = new Point(700, 420);
            window.MouseWheel(point, new Vector(0, -1));
            var first = viewer.Offset.Y;
            Assert.InRange(first, 1, 96);
            window.MouseWheel(point, new Vector(0, 1));
            Assert.True(viewer.Offset.Y < first);
            window.MouseWheel(point, new Vector(0, -1));
            model.NavigateCommand.Execute(Section.Settings);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, viewer.Offset.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HomeAndSpotlightHaveIndependentGameSearchAndKeyboardNavigation()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "home-new");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("highlight colour");
            Assert.False(model.Search.Empty);
            ClickControl(window, "Search Roblox games");
            Assert.True(model.Search.Empty);
            Press(window, PhysicalKey.Escape);
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            window.KeyTextInput("horror");
            Assert.Equal(2, model.Browse.Displayed.Count());
            Capture(window, "home-search");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("adventure");
            Assert.False(model.Search.GamesOnly);
            ClickControl(window, "Search Roblox games");
            Assert.True(model.Search.GamesOnly);
            Assert.Equal(4, model.Search.Results.Length);
            Assert.All(model.Search.Results, r => Assert.Equal("Game", r.Group));
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal(1, model.Search.Index);
            Capture(window, "games-pill");
            Press(window, PhysicalKey.Enter);
            Assert.Equal(16732694052L, model.Experience?.Place);
            Assert.False(model.Search.IsOpen);
            Assert.Equal("horror", model.Browse.Search.Query);
            Press(window, PhysicalKey.G, RawInputModifiers.Control);
            Assert.True(model.Search.GamesOnly);
            Assert.True(model.Search.IsOpen);
            window.KeyTextInput("pizza");
            Assert.Equal("Work at a Pizza Place", Assert.Single(model.Search.Results).Label);
            Press(window, PhysicalKey.Escape);
            Press(window, PhysicalKey.F, RawInputModifiers.Control);
            Press(window, PhysicalKey.Escape);
            Assert.False(model.Browse.Search.Active);
            Assert.Same(model.Browse.VisibleGames, model.Browse.Displayed);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AdvancedPagesScrollSmoothlyWithFadingEdgesAndActiveGlyph()
    {
        var model = new MainViewModel(Store, PlayerService);
        var window = new MainWindow(model) { Height = 600 };
        window.Show();
        try
        {
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            var shell = window.FindControl<Border>("Shell")!;
            Assert.Equal(new CornerRadius(14), shell.CornerRadius);
            model.NavigateCommand.Execute(Section.GlobalSettings);
            Capture(window, "global-top");
            var glyph = Assert.Single(window.GetVisualDescendants().OfType<Glyph>(),
                g => g.Filled && g.IsEffectivelyVisible);
            Assert.Equal("Sliders", glyph.Kind);
            var point = new Point(700, 420);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.NotNull(scroll.OpacityMask);
            window.MouseWheel(point, new Vector(0, -1));
            var first = scroll.Offset.Y;
            Assert.InRange(first, 1, 96);
            window.MouseWheel(point, new Vector(0, 1));
            Assert.True(scroll.Offset.Y < first);
            model.ReducedMotion = true;
            scroll.Offset = new Vector(0, 120);
            Capture(window, "global-edges");
            var mask = Assert.IsType<LinearGradientBrush>(scroll.OpacityMask);
            Assert.Equal(0, mask.GradientStops[0].Color.A);
            Assert.Equal(0, mask.GradientStops.Last().Color.A);
            scroll.ScrollToEnd();
            Capture(window, "global-end");
            mask = Assert.IsType<LinearGradientBrush>(scroll.OpacityMask);
            Assert.Equal(255, mask.GradientStops.Last().Color.A);
            model.NavigateCommand.Execute(Section.About);
            Capture(window, "about");
            Assert.Null(scroll.OpacityMask);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void GameCoverOnlyShowsLiveArt()
    {
        var card = new GameCard(Game.Catalog[0], _ => { });
        Assert.Null(card.Cover);
        Assert.True(card.ShowPlaceholder);
        var live = new RenderTargetBitmap(new PixelSize(10, 10));
        card.ReplaceThumbnail(live);
        Assert.Same(live, card.Cover);
        card.ReplaceThumbnail(null);
        Assert.Null(card.Cover);
        var remote = new GameCard(new Game(123, 321, "Test", "Adventure"), _ => { });
        Assert.True(remote.ShowPlaceholder);
        remote.ReplaceThumbnail(new RenderTargetBitmap(new PixelSize(10, 10)));
        Assert.False(remote.ShowPlaceholder);
        remote.ReplaceThumbnail(null);
        Assert.True(remote.ShowPlaceholder);
    }

    [AvaloniaTheory]
    [InlineData(ColourScheme.Classic, 0, 1180)]
    [InlineData(ColourScheme.Mono, 1, 720)]
    [InlineData(ColourScheme.Snow, 1, 1180)]
    public async Task LoadingSlideReservesTheViewportUntilTheFirstCover(ColourScheme scheme, int theme, int width)
    {
        var service = new RecommendationTests.RankedGames
        {
            Delay = new(TaskCreationOptions.RunContinuationsAsynchronously),
            Picture = new(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var model = new MainViewModel(Store, PlayerService, service) { ReducedMotion = true, ThemeIndex = theme };
        model.Themes.Single(t => t.Family.Name == scheme).Choose.Execute(null);
        var window = new MainWindow(model) { Width = width, Height = width == 720 ? 590 : 820 };
        window.Show();
        try
        {
            var home = window.HomeView;
            Capture(window, "loading-" + scheme);
            Assert.True(home.LoadingSlide.IsEffectivelyVisible);
            Assert.True(home.BrowseGames.IsEffectivelyVisible);
            Assert.Equal(window.Scroll.Bounds.Height, home.Front.Bounds.Height);
            var before = home.Library.Bounds.Y;
            service.Delay.SetResult(Enumerable.Range(1, 60).Select(i => new Game(i, 1000 + i, $"Galaxy {i}", "Action")).ToArray());
            for (var i = 0; i < 100 && model.Browse.VisibleGames.Count == 0; i++) await Task.Delay(10);
            var card = model.Browse.VisibleGames.First();
            Assert.NotNull(card.Details?.Thumbnail);
            Assert.True(home.LoadingSlide.IsEffectivelyVisible);
            using var asset = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Machy/Assets/Machy.png"));
            using var buffer = new MemoryStream();
            asset.CopyTo(buffer);
            service.Picture.SetResult(buffer.ToArray());
            for (var i = 0; i < 100 && !home.Caption.IsEffectivelyVisible; i++) await Task.Delay(10);
            Capture(window, "loaded-" + scheme);
            Assert.False(home.Waiting.IsVisible);
            Assert.True(home.Caption.IsEffectivelyVisible);
            Assert.Equal(before, home.Library.Bounds.Y);
            ClickControl(window, "Browse games");
            Capture(window, "for-you-" + scheme);
            ClickControl(window, "Not interested in " + card.Name);
            Assert.DoesNotContain(card, model.Browse.VisibleGames);
            Assert.True(model.FeedHistory.Hidden(card.Game));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task LoadingSlideOffersRetryAfterCoverFailureWithoutMovingTheLibrary()
    {
        var service = new RecommendationTests.RankedGames { Picture = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var model = new MainViewModel(Store, PlayerService, service) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var home = window.HomeView;
            var before = home.Library.Bounds.Y;
            service.Picture.SetException(new HttpRequestException());
            for (var i = 0; i < 150 && !home.NoSlide.IsEffectivelyVisible; i++) await Task.Delay(10);
            Assert.True(home.NoSlide.IsEffectivelyVisible);
            Assert.False(home.LoadingSlide.IsVisible);
            Assert.True(home.BrowseGames.IsEffectivelyVisible);
            Assert.Equal(before, home.Library.Bounds.Y);
            service.Picture = new(TaskCreationOptions.RunContinuationsAsynchronously);
            ClickControl(window, "Try again");
            for (var i = 0; i < 100 && !home.LoadingSlide.IsEffectivelyVisible; i++) await Task.Delay(10);
            Assert.True(home.LoadingSlide.IsEffectivelyVisible);
            Assert.Equal(before, home.Library.Bounds.Y);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HomePickerSelectsSavesAndLaunchesTheChosenProfile()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-test");
        var model = new MainViewModel(Store, PlayerService) { Minimize = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            var picker = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Picker");
            var flyout = Assert.IsType<Flyout>(picker.Flyout);
            void Choose(string name)
            {
                ClickControl(window, "Choose launch profile");
                Assert.True(flyout.IsOpen);
                var content = Assert.IsAssignableFrom<Control>(flyout.Content);
                var popup = TopLevel.GetTopLevel(content)!;
                popup.UpdateLayout();
                using (var frame = popup.CaptureRenderedFrame())
                    if (CaptureDirectory is { } directory)
                        frame?.Save(Path.Combine(directory, "picker.png"));
                var label = content.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == name);
                ClickAt(popup, label.FindAncestorOfType<Button>()!);
                Assert.False(flyout.IsOpen);
            }

            Choose("Performance");
            Assert.Equal("Performance", model.ActiveName);
            Assert.Equal("Performance", Store.Load().Current.Name);
            Choose("Quality");
            Assert.Equal("Quality", model.ActiveName);
            Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Quality");
            Click(window, "Launch Roblox");
            if (model.LaunchCommand.ExecutionTask is { } task) await task;
            Assert.Equal(Profile.Create(Preset.Quality).Graphics, PlayerService.Launched);
            Choose("Manage profiles");
            Assert.True(model.Profiles);
            Click(window, "New profile");
            model.NewName = "High detail";
            Click(window, "Create");
            Click(window, "Home");
            Choose("Balanced");
            Choose("High detail");
            Assert.Equal("High detail", Store.Load().Current.Name);
            Assert.True(model.CanDelete);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ThemesPersistAndPreviewsFollowTheSidebar()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Settings");
            var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PreviewTitle");
            var pages = model.PrimaryPages.Concat(model.AdvancedPages).Concat(model.FooterPages).Select(item => item.Page).ToArray();
            Assert.Equal(Enum.GetValues<Section>().Length, pages.Length);
            Assert.Equal(Section.Home, pages.First());
            Assert.Equal(3, window.GetVisualDescendants().OfType<ThemePreview>().Count());
            foreach (var page in pages)
            {
                Assert.Equal($"Preview · {NavigationItem.Label(page)}", title.Text);
                Capture(window, $"preview-{page}");
                ClickControl(window, "Next preview");
                Assert.True(model.Settings);
            }
            Assert.Equal("Preview · Home", title.Text);
            ClickControl(window, "Previous preview");
            Assert.Equal($"Preview · {pages.Last()}", title.Text);
            ClickControl(window, "Back to main menu");
            Click(window, "Settings");
            Assert.Equal("Preview · Home", title.Text);

            foreach (var theme in new[] { Appearance.Dark, Appearance.System, Appearance.Light })
            {
                ClickControl(window, $"{theme} theme");
                Assert.Equal(theme, Store.Load().Theme);
                var chosen = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("theme")
                    && b.Classes.Contains("chosen"));
                Assert.Equal(theme, chosen.CommandParameter);
                Capture(window, $"theme-{theme}");
            }
            window.Width = 720;
            window.Height = 590;
            Capture(window, "themes-compact");
            ClickControl(window, "Dark theme");
            Assert.True(model.Dark);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void NavigateAndCustomize()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "home");
            Click(window, "Profiles");
            Click(window, "Performance");
            Assert.Equal("Performance", model.ActiveName);
            Assert.Equal(1, model.TextureIndex);

            Assert.True(model.Profiles);
            Click(window, "New profile");
            model.NewName = "Custom";
            Click(window, "Create");
            Assert.Equal("Custom", model.ActiveName);
            Capture(window, "profiles");
            Click(window, "Edit graphics");
            Assert.True(model.GraphicsPage);
            Capture(window, "graphics");
            Click(window, "Statistics");
            Click(window, "Advanced");
            ClickControl(window, "Activity");
            Capture(window, "activity");
            ClickControl(window, "Back to main menu");
            Click(window, "Settings");
            Capture(window, "settings");
            var previews = window.GetVisualDescendants().OfType<ThemePreview>().ToArray();
            Assert.Equal(3, previews.Length);
            foreach (var preview in previews)
            {
                var borders = preview.GetVisualAncestors().OfType<Border>().Take(2).ToArray();
                CheckInset(borders[1], borders[0], borders[0].CornerRadius, true, false);
            }
            ClickControl(window, "Back to main menu");
            Assert.Equal(Section.Statistics, model.Page);
            Click(window, "Home");
            model.ThemeIndex = 1;
            Assert.True(model.Dark);
            window.Width = 720;
            Capture(window, "compact");
            Assert.Contains("compact", window.Classes);
            Click(window, "Open Roblox");
            Assert.Equal(Destination.Website, PlayerService.Opened);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RapidNavigationAndPlayerLaunch()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-test");
        var model = new MainViewModel(Store, PlayerService) { Minimize = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Profiles");
            Click(window, "Graphics");
            Click(window, "Home");
            await Task.Delay(300);
            Assert.True(model.Home);
            Capture(window, "player");
            Click(window, "Profiles");
            Click(window, "Quality");
            Click(window, "Home");
            Click(window, "Launch Roblox");
            if (model.LaunchCommand.ExecutionTask is { } task) await task;
            Assert.Equal(Texture.Maximum, PlayerService.Launched?.Texture);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void KeyboardSearchAndHighlight()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "initial");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            Assert.True(model.Search.IsOpen);
            Capture(window, "spotlight");
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal(1, model.Search.Index);
            Press(window, PhysicalKey.ArrowUp);
            Assert.Equal(0, model.Search.Index);
            window.KeyTextInput("highlight");
            Capture(window, "query");
            Assert.Equal("Highlight colour", Assert.Single(model.Search.Results).Label);
            Press(window, PhysicalKey.Enter);
            Assert.True(model.Settings);
            Assert.False(model.Search.IsOpen);
            ClickControl(window, "Rose");
            Assert.Equal(Highlight.Rose, model.Highlight);
            Capture(window, "appearance");
            ClickControl(window, "Back to main menu");
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("no result here");
            Assert.True(model.Search.Empty);
            Press(window, PhysicalKey.Escape);
            Assert.False(model.Search.IsOpen);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("pizza");
            Press(window, PhysicalKey.Enter);
            Assert.Equal(192800L, model.Experience?.Place);
        }
        finally { window.Close(); }
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    [AvaloniaFact]
    public async Task MouseSearchAndRecentGames()
    {
        PlayerService.SupportsPlayer = true;
        PlayerService.Installation = new Player("version-ready");
        PlayerService.Recents = [2753915549, 123456];
        var model = new MainViewModel(Store, PlayerService, new LiveGames()) { ReducedMotion = true };
        await model.PollAsync(true, default);
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Capture(window, "recent");
            var home = window.FindControl<HomePage>("HomeView")!;
            Button Tile(string name) => home.FindControl<ItemsControl>(name)!.GetVisualDescendants()
                .OfType<Button>().First(b => b.Classes.Contains("game"));
            foreach (var width in new[] { 1180, 720, 1180 })
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var recent = Tile("RecentCards");
                var discover = Tile("DiscoverCards");
                Assert.True(recent.Bounds.Width > 140);
                Assert.InRange(Math.Abs(recent.Bounds.Width - discover.Bounds.Width), 0, 1);
                Assert.Equal(discover.Bounds.Height, recent.Bounds.Height);
            }
            Click(window, "Place 123456");
            Assert.Equal(123456, model.Experience?.Place);
            ClickControl(window, "Search");
            Assert.True(model.Search.IsOpen);
            var results = window.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible).ToArray();
            ClickAt(window, results.First(i => i.DataContext is SearchResult { Label: "Profiles" }));
            Assert.True(model.Profiles);
            Assert.False(model.Search.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CursorPickerPreservesManualColoursAndThemePacksFollowTheAccent()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, Pointer = 2 };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Customize");
            Capture(window, "cursor-manual");
            var editors = window.GetVisualDescendants().OfType<CursorColour>().ToArray();
            Assert.Equal(2, editors.Length);
            ClickControl(window, "Pick start colour");
            Assert.True(editors[0].Swatch.Flyout!.IsOpen);
            editors[0].Red.Value = 20;
            editors[0].Green.Value = 186;
            editors[0].Blue.Value = 99;
            Assert.Equal("#14BA63", model.ColourA);
            var popup = TopLevel.GetTopLevel(editors[0].Red)!;
            popup.UpdateLayout();
            if (CaptureDirectory is { } dir)
            {
                using var image = popup.CaptureRenderedFrame();
                image?.Save(Path.Combine(dir, "cursor-picker.png"));
            }
            ClickAt(popup, editors[0].Accept);
            Assert.False(editors[0].Swatch.Flyout!.IsOpen);
            window.Width = 720;
            window.Height = 590;
            Dispatcher.UIThread.RunJobs();
            Capture(window, "cursor-compact");
            window.Width = 1200;
            window.Height = 820;
            Click(window, "Use one colour");
            Assert.Equal("#14BA63", model.ColourB);
            editors[1].GetVisualDescendants().OfType<TextBox>().Single().Text = "#AE3399";
            Assert.Equal("#AE3399", model.ColourB);
            Click(window, "Save cursor set");
            var manual = Assert.Single(Store.Load().Tools.Packs);
            Assert.Null(manual.Cursor);
            ClickControl(window, "Match theme colour");
            Assert.True(model.MatchCursorTheme);
            Assert.False(editors[0].IsEffectivelyVisible);
            Capture(window, "cursor-theme");
            Click(window, "Save cursor set");
            var saved = Store.Load().Tools;
            Assert.True(saved.MatchCursorTheme);
            var themed = saved.Packs.Last();
            Assert.Equal(new ThemedCursor(2, 3), themed.Cursor);
            model.SetHighlightCommand.Execute(Highlight.Rose);
            Assert.Equal("#DA4780", model.CursorStart);
            Assert.Equal(model.CursorStart, model.CursorEnd);
            var library = new AssetLibrary(Root);
            var build = Path.Combine(Root, "version-test");
            var expected = Machy.Desktop.Services.CursorArt.Set(2, 3, "#DA4780", "#DA4780");
            foreach (var path in expected.Keys)
            {
                var file = Path.Combine(build, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "original");
            }
            library.Apply(build, saved.Packs, ModTarget.Player, model.RenderCursor);
            foreach (var (path, bytes) in expected)
                Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(build, path)));
            model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
            Assert.Equal(model.Dark ? "#FAFAFA" : "#101010", model.CursorStart);
            library.Apply(build, [themed, manual], ModTarget.Player, model.RenderCursor);
            Assert.Equal(Machy.Desktop.Services.CursorArt.Render(2, "#14BA63", "#AE3399"),
                File.ReadAllBytes(Path.Combine(build, AssetLibrary.Arrow)));
            ClickControl(window, "Match theme colour");
            Assert.Equal("#14BA63", model.CursorStart);
            Assert.Equal("#AE3399", model.CursorEnd);
            var reopened = new MainViewModel(Store, PlayerService);
            Assert.False(reopened.MatchCursorTheme);
            Assert.Equal(model.CursorStart, reopened.CursorStart);
            Assert.Equal(model.CursorEnd, reopened.CursorEnd);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AdvancedOverlayReturnsToPriorPageAndGlobalSettingsPersist()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Quick Play");
            Assert.Equal(Section.QuickPlay, model.Page);
            Capture(window, "quick-play");
            Click(window, "Customize");
            Capture(window, "customize");
            Click(window, "Save cursor set");
            Assert.Single(Store.Load().Tools.Packs);
            Click(window, "Advanced");
            Assert.True(model.IsAdvanced);
            Assert.Equal(Section.Bootstrapper, model.Page);
            foreach (var item in model.AdvancedPages)
            {
                ClickControl(window, item.Title);
                Assert.Equal(item.Page, model.Page);
                Capture(window, $"advanced-{item.Page}");
            }
            ClickControl(window, "Global settings");
            ClickControl(window, "FPS limit");
            Assert.Equal("144", Store.Load().Tools.Globals["FramerateCap"]);
            var input = window.GetVisualDescendants().OfType<Scrubber>()
                .Single(n => n.IsEffectivelyVisible && AutomationProperties.GetName(n) == "FramerateCap");
            input.Value = 240;
            Assert.Equal("240", Store.Load().Tools.Globals["FramerateCap"]);
            ClickControl(window, "Back to main menu");
            Assert.Equal(Section.Customize, model.Page);
            model.Search.ShowCommand.Execute(null);
            model.Search.Query = "DFFlagDisableDPIScale";
            model.Search.Activate();
            Assert.Equal(Section.FastFlags, model.Page);
            ClickControl(window, "Preserve native resolution");
            Assert.Equal("True", Store.Load().Current.Graphics.Overrides()["DFFlagDisableDPIScale"]);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Equal(Section.Customize, model.Page);
            window.Width = 720;
            window.Height = 590;
            Dispatcher.UIThread.RunJobs();
            Capture(window, "compact-before");
            ClickControl(window, "Advanced");
            Assert.Equal(Section.Bootstrapper, model.Page);
            ClickControl(window, "Roblox website");
            Assert.Equal(Destination.Website, PlayerService.Opened);
            ClickControl(window, "Server status");
            Assert.Equal(Destination.Status, PlayerService.Opened);
            ClickControl(window, "Integrations");
            Assert.Equal(Section.Integrations, model.Page);
            Capture(window, "compact-advanced");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SettingsRailScrollsAndTracksTheSectionWithoutChangingPages()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model) { Width = 720, Height = 610 };
        window.Show();
        try
        {
            model.Page = Section.Profiles;
            model.Page = Section.Settings;
            Capture(window, "settings-small");
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            Assert.DoesNotContain(model.AdvancedPages, p => p.Title == "Appearance");
            Assert.False(model.PlayerSection);
            model.ReducedMotion = false;
            // A busy renderer can finish the animation during ForceRenderTimerTick.
            // Check the path taken, regardless of the exact frame sampled when it returns.
            var offsets = new List<double>();
            scroll.ScrollChanged += (_, _) => offsets.Add(scroll.Offset.Y);
            ClickControl(window, "Go to Roblox Player");
            await Task.Delay(90);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Dispatcher.UIThread.RunJobs();
            var end = scroll.Extent.Height - scroll.Viewport.Height;
            Assert.Contains(offsets, y => y >= 1 && y <= end - 1);
            await Task.Delay(550);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
            Capture(window, "settings-player");
            Assert.True(model.PlayerSection);
            Assert.True(model.Settings);
            Assert.InRange(scroll.Offset.Y, end - 1, end + 1);
            model.ReducedMotion = true;
            ClickControl(window, "Go to Appearance");
            Assert.Equal(0, scroll.Offset.Y);
            Assert.False(model.PlayerSection);
            scroll.ScrollToEnd();
            Capture(window, "settings-scrolled");
            Assert.True(model.PlayerSection);
            Press(window, PhysicalKey.Escape);
            Assert.True(model.Profiles);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void MotionAndAcrylicSlidersPersistAndZeroDisablesBlur()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Click(window, "Settings");
            var page = window.FindControl<PreferencesPage>("PreferencesView")!;
            var blur = page.FindControl<Scrubber>("BlurSlider")!;
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            model.Backdrop = 2;
            page.FindControl<Scrubber>("MotionSlider")!.Value = 22;
            blur.Value = 75;
            var restored = new MainViewModel(Store, PlayerService);
            Assert.True(restored.Acrylic);
            foreach (var resource in new[] { "Rail", "Sidebar", "CardSurface", "OverlaySurface" })
                Assert.InRange(((ISolidColorBrush)window.Resources[resource]!).Opacity, .01, .95);
            Assert.Equal(22, restored.MotionBlur);
            Assert.Equal(75, restored.AcrylicStrength);
            scroll.Offset = new Vector(0, 440);
            Capture(window, "acrylic");
            blur.Value = 0;
            Assert.DoesNotContain(WindowTransparencyLevel.AcrylicBlur, window.TransparencyLevelHint);
            blur.Value = 50;
            Assert.Contains(WindowTransparencyLevel.AcrylicBlur, window.TransparencyLevelHint);
            model.Backdrop = 1;
            Assert.False(blur.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void SlidersMapOnlyToSupportedValues()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.GlobalSettings };
        OptionRow Row(string name) => model.Groups.SelectMany(g => g.Rows).Single(r => r.Spec.Name == name);
        var fps = Row("FramerateCap");
        fps.Enabled = true;
        fps.Position = 0;
        Assert.Equal("-1", Store.Load().Tools.Globals["FramerateCap"]);
        fps.Position = 240;
        Assert.Equal("240", Store.Load().Tools.Globals["FramerateCap"]);
        var sensitivity = Row("MouseSensitivity");
        sensitivity.Enabled = true;
        sensitivity.Position = 0;
        Assert.Equal("0.001", Store.Load().Tools.Globals["MouseSensitivity"]);
        sensitivity.Position = .85;
        Assert.Equal("0.85", Store.Load().Tools.Globals["MouseSensitivity"]);
        model.Page = Section.FastFlags;
        var samples = Row("FIntDebugForceMSAASamples");
        samples.Enabled = true;
        for (var i = 0; i < 5; i++)
        {
            samples.Position = i;
            Assert.Equal(new[] { 0, 1, 2, 4, 8 }[i], samples.Number);
        }
        Assert.False((model.Tools with { AcrylicStrength = 101 }).Valid());
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FeedReturnAnimatesAndHonoursReducedMotion(bool reduced)
    {
        var model = new MainViewModel(Store, PlayerService, new LiveGames()) { ReducedMotion = reduced };
        var window = new MainWindow(model) { Height = 610 };
        window.Show();
        try
        {
            await model.Browse.MoreCommand.ExecuteAsync(null);
            var scroll = window.FindControl<ScrollViewer>("Scroll")!;
            var top = window.FindControl<Button>("ToTop")!;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            scroll.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(top.IsVisible);
            // The 25 px entrance can move the 46 px button past the sampled
            // centre between mouse events. Hit-test only once it has landed.
            // Avalonia supplies an intermediate TransformOperations while the
            // button style transitions to the final translation.
            for (int i = 0; i < 40 && top.RenderTransform is not TranslateTransform { Y: 0 }; i++)
            {
                await Task.Delay(20);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Equal(0, Assert.IsType<TranslateTransform>(top.RenderTransform).Y);
            Assert.Equal(1, top.Opacity);
            var bottom = scroll.Offset.Y;
            // Capture intermediate frames even if rendering drains several frames at once.
            var positions = new List<double>();
            scroll.PropertyChanged += (_, args) =>
            {
                if (args.Property == ScrollViewer.OffsetProperty) positions.Add(scroll.Offset.Y);
            };
            bool clicked = false;
            top.Click += (_, _) => clicked = true;
            ClickAt(window, top);
            Assert.True(clicked);
            if (!reduced)
            {
                for (int i = 0; i < 40 && scroll.Offset.Y > 0; i++)
                {
                    await Task.Delay(25);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    Dispatcher.UIThread.RunJobs();
                }
                Assert.Contains(positions, y => y > 0 && y < bottom);
                Assert.Equal(positions.OrderDescending(), positions);
            }
            else Assert.DoesNotContain(positions, y => y > 0 && y < bottom);
            window.UpdateLayout();
            Assert.Equal(0, scroll.Offset.Y);
            Assert.False(top.IsVisible);
        }
        finally { window.Close(); }
    }

    private static void ClickControl(Window window, string name)
    {
        window.UpdateLayout();
        var control = window.GetVisualDescendants().OfType<Control>()
            .First(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);
        ClickAt(window, control);
    }

    private static void ClickAt(TopLevel window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void Click(Window window, string text)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var label = window.GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(t => t.IsEffectivelyVisible && t.Text == text && t.FindAncestorOfType<Button>() != null);
        if (label == null)
        {
            var nav = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b =>
                b.IsEffectivelyVisible && b.Classes.Contains("nav") && AutomationProperties.GetName(b) == text);
            Assert.True(nav != null, $"Missing button {text}");
            ClickAt(window, nav);
            return;
        }
        var point = label.TranslatePoint(new Point(3, 4), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static string? CaptureDirectory => Environment.GetEnvironmentVariable("MACHY_CAPTURE_DIR")
        ?? Environment.GetEnvironmentVariable("LUMIO_CAPTURE_DIR");

    private static void Capture(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (CaptureDirectory is { } dir)
            frame.Save(Path.Combine(dir, name + ".png"));
    }
}
