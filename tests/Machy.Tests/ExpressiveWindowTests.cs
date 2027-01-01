using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Machy.Core;
using Machy.Desktop.Expressive;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Tests;

public class ExpressiveWindowTests : Fixture
{
    [AvaloniaFact]
    public void RailChangesOncePerDestinationAcrossInputMethods()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        var window = new MainWindow(model, expressive: true);
        window.Show();
        try
        {
            Layout(window);
            var preview = window.ExpressivePreview!;
            var previous = preview.TargetIndex;
            void ChangedTo(Section page)
            {
                Assert.Equal(page, model.Page);
                Assert.NotEqual(previous, preview.TargetIndex);
                previous = preview.TargetIndex;
            }

            var profiles = Link(window, "Profiles");
            var bounds = profiles.Bounds;
            window.MouseMove(profiles.TranslatePoint(new Rect(bounds.Size).Center, window)!.Value);
            Assert.Equal(previous, preview.TargetIndex);
            Assert.True(profiles.Focus(NavigationMethod.Tab));
            Assert.Equal(previous, preview.TargetIndex);
            Assert.Equal(1, profiles.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FocusRing").Opacity);
            var start = preview.Rotation;
            Press(window, PhysicalKey.Space);
            ChangedTo(Section.Profiles);
            Assert.True(preview.Rotation > start);
            Assert.True(profiles.IsFocused);
            Assert.Equal(bounds, profiles.Bounds);
            Click(window, profiles);
            Assert.Equal(previous, preview.TargetIndex);

            Click(window, Link(window, "Settings"));
            ChangedTo(Section.Settings);
            Click(window, Link(window, "Go to Roblox Player"));
            Assert.True(model.PlayerSection);
            Assert.Equal(previous, preview.TargetIndex);
            Press(window, PhysicalKey.Escape);
            ChangedTo(Section.Profiles);
            Press(window, PhysicalKey.K, RawInputModifiers.Control);
            window.KeyTextInput("About Machy");
            Assert.Equal(previous, preview.TargetIndex);
            Press(window, PhysicalKey.Enter);
            ChangedTo(Section.About);

            // Reverse repeatedly before a frame can finish. Each draw excludes the last target.
            model.ReducedMotion = false;
            foreach (var page in new[] { Section.Home, Section.About, Section.Home, Section.Graphics, Section.Home })
            {
                var before = preview.TargetCenter.Y;
                model.NavigateCommand.Execute(page);
                ChangedTo(page);
                Assert.Equal(Math.Sign(preview.TargetCenter.Y - before), Math.Sign(preview.RotationTarget - preview.Rotation));
            }
            Assert.False(preview.AboutAnimating);
            model.ReducedMotion = true;
            Layout(window);
            Assert.Equal(previous, preview.TargetIndex);
            AssertCentered(window, "Home");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AboutFollowsThemeLayoutAndWindowLifetimeWithoutPersistingPreview()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, ThemeIndex = (int)Appearance.Dark };
        var window = new MainWindow(model, expressive: true);
        window.Show();
        try
        {
            Layout(window);
            Click(window, Link(window, "About Machy"));
            var preview = window.ExpressivePreview!;
            var target = (preview.TargetIndex, preview.RotationTarget);
            void Check(string name)
            {
                window.MouseMove(new Point(360, 32));
                Layout(window);
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                if (Environment.GetEnvironmentVariable("MACHY_CAPTURE_DIR") is { } dir)
                    frame.Save(Path.Combine(dir, $"expressive-{name}.png"));
                Assert.Equal(target, (preview.TargetIndex, preview.RotationTarget));
                AssertCentered(window, "About Machy");
                Assert.False(preview.AboutAnimating);
                var about = window.Pages.Children.OfType<AboutPage>().Single();
                Assert.True(about.TranslatePoint(default, window)!.Value.X > window.Navigation.TranslatePoint(
                    new Point(window.Navigation.Bounds.Width, 0), window)!.Value.X);
                var machi = window.Pages.GetVisualDescendants().OfType<ContentControl>()
                    .Single(c => c.IsEffectivelyVisible && c.Classes.Contains("wave") && c.Classes.Contains("machi"));
                Assert.False(machi.IsHitTestVisible);
                var scarf = machi.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                    .First(p => p.Classes.Contains("scarf"));
                Assert.Same(window.Resources["SolidAccent"], scarf.Fill);
            }

            Assert.True(window.SidebarCollapsed);
            Check("about-dark");
            Click(window, window.Collapse);
            Assert.False(window.SidebarCollapsed);
            Check("rail-expanded");
            var release = window.Pages.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("release"));
            var bounds = release.Bounds;
            window.MouseMove(release.TranslatePoint(new Rect(bounds.Size).Center, window)!.Value);
            Assert.True(release.IsPointerOver);
            Assert.Same(window.Resources["ExpressivePrimary"], release.Background);
            Assert.True(release.Focus(NavigationMethod.Tab));
            Layout(window);
            Assert.Equal(bounds, release.Bounds);
            Click(window, window.Collapse);
            model.ThemeIndex = (int)Appearance.Light;
            model.Colours.Single(c => c.Value == Highlight.Rose).Choose!.Execute(null);
            Check("about-light");
            model.Themes.Single(t => t.Family.Name == ColourScheme.Snow).Choose.Execute(null);
            Check("about-snow");
            window.Width = 720;
            window.Height = 590;
            model.Themes.Single(t => t.Family.Name == ColourScheme.Mono).Choose.Execute(null);
            Check("about-mono-compact");
            Click(window, window.Collapse);
            Check("rail-compact-expanded");

            var about = window.Pages.Children.OfType<AboutPage>().Single();
            var halo = about.GetVisualDescendants().OfType<ContourView>().Single();
            Assert.False(halo.IsHitTestVisible);
            Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(halo));
            var spin = (RotateTransform)halo.RenderTransform!;
            foreach (var seconds in new[] { 5.99, 6, 6.01, 35.99, 36, 36.01 })
            {
                about.Draw(seconds);
                Assert.Equal(seconds * 5 - 8, spin.Angle, 8);
            }

            model.ReducedMotion = false;
            Assert.True(preview.AboutAnimating);
            window.WindowState = WindowState.Minimized;
            Assert.False(preview.AboutAnimating);
            window.WindowState = WindowState.Normal;
            Assert.True(preview.AboutAnimating);
            model.PerformanceMode = true;
            Assert.False(preview.AboutAnimating);
            model.PerformanceMode = false;
            Assert.True(preview.AboutAnimating);
            window.Hide();
            Assert.False(preview.AboutAnimating);
        }
        finally { window.Close(); }

        var normal = new MainWindow(new MainViewModel(Store, PlayerService));
        normal.Show();
        try { Assert.Null(normal.ExpressivePreview); }
        finally { normal.Close(); }
    }

    private static Button Link(MainWindow window, string name) => window.Navigation.GetVisualDescendants()
        .OfType<Button>().Single(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == name);

    private static void AssertCentered(MainWindow window, string name)
    {
        var icon = Link(window, name).GetVisualDescendants().OfType<Glyph>().First();
        var center = icon.TranslatePoint(new Rect(icon.Bounds.Size).Center, window.Navigation)!.Value;
        Assert.InRange(((Vector)(window.ExpressivePreview!.TargetCenter - center)).Length, 0, 1);
        var shape = window.Navigation.GetVisualDescendants().OfType<ContourView>().Single();
        var actual = shape.TranslatePoint(new Rect(shape.Bounds.Size).Center, window.Navigation)!.Value;
        Assert.InRange(((Vector)(actual - center)).Length, 0, 1);
    }

    private static void Click(MainWindow window, Button button)
    {
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Layout(window);
    }

    private static void Press(MainWindow window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Layout(window);
    }

    private static void Layout(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
