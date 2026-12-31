using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Tests;

public sealed class WindowBehaviorTests : Fixture
{
    [Theory]
    [InlineData(1920, 1040, 1, 1445, 874)]
    [InlineData(3840, 2080, 2, 1445, 874)]
    [InlineData(1920, 1040, 1.25, 1382.4, 748.8)]
    [InlineData(2560, 1400, 1.5, 1445, 840)]
    [InlineData(1200, 1800, 1.5, 720, 874)]
    [InlineData(1280, 720, 2, 576, 324)]
    public void WindowFitsAndCentersInOffsetWorkArea(int w, int h, double scale, double width, double height)
    {
        var area = new PixelRect(-1560, 48, w, h);
        var result = MainWindow.Placement(area, scale);
        Assert.Equal(width, result.Width, 6);
        Assert.Equal(height, result.Height, 6);
        Assert.InRange(Math.Abs(result.Origin.X + width * scale / 2 - (area.X + w / 2d)), 0, .5);
        Assert.InRange(Math.Abs(result.Origin.Y + height * scale / 2 - (area.Y + h / 2d)), 0, .5);
    }

    [AvaloniaFact]
    public void ClosePreferenceIsIndependentOfShortcutsAndSurvivesRestart()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        Assert.True(model.CloseToTray);
        var window = new MainWindow(model);
        window.ConfigureDesktop();
        window.Show();
        try
        {
            model.NavigateCommand.Execute(Section.Settings);
            var toggle = window.GetVisualDescendants().OfType<ToggleSwitch>()
                .Single(t => AutomationProperties.GetName(t) == "Close to system tray");
            Assert.True(toggle.IsChecked);
            toggle.IsChecked = false;
            Assert.False(model.CloseToTray);
            Assert.False(model.Tray);
            Assert.False(new MainViewModel(Store, PlayerService).CloseToTray);
        }
        finally { window.Close(); }
        Assert.True(window.Lifetime.IsCancellationRequested);
    }
}
