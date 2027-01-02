using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Machy.Core;
using Machy.Desktop.Expressive;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Tests;

public partial class ExpressiveWindowTests
{
    [AvaloniaFact]
    public void ExpressiveWidgetCountTracksPlacementRemovalAndDesktopSave()
    {
        var model = new MainViewModel(Store, PlayerService) { Page = Section.Widgets, ReducedMotion = true };
        var window = new MainWindow(model, expressive: true);
        window.Show();
        try
        {
            Layout(window);
            var header = window.GetVisualDescendants().OfType<WidgetHeader>().Single();
            var initial = header.Count.Text;
            var place = window.GetVisualDescendants().OfType<Button>()
                .Single(b => AutomationProperties.GetName(b) == "Add Performance");
            Click(window, place);
            Assert.True(model.Meter(MeterKind.Performance).Enabled);
            Assert.NotEqual(initial, header.Count.Text);
            var enabled = header.Count.Text;
            Assert.Equal("Remove Performance", AutomationProperties.GetName(place));
            Click(window, place);
            Assert.False(model.Meter(MeterKind.Performance).Enabled);
            Assert.Equal(initial, header.Count.Text);
            Click(window, header.Edit);
            var editor = Assert.Single(window.Desktops.Editor!.Editors);
            Layout(editor);
            var clock = editor.Results.Children.OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Clock");
            clock.BringIntoView();
            Layout(editor);
            Click(editor, clock);
            Click(editor, editor.Save);
            Assert.Null(window.Desktops.Editor);
            Assert.NotNull(new MainViewModel(Store, PlayerService).Meter(MeterKind.Clock).Desktop);
            Assert.Equal(enabled, header.Count.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1180, Appearance.Light, ColourScheme.Iris)]
    [InlineData(720, Appearance.Dark, ColourScheme.Mono)]
    [InlineData(940, Appearance.Dark, ColourScheme.Snow)]
    public void ExpressiveWidgetLibraryEditsAndReflows(int width, Appearance appearance, ColourScheme scheme)
    {
        var model = new MainViewModel(Store, PlayerService)
            { Page = Section.Widgets, ReducedMotion = true, ThemeIndex = (int)appearance };
        model.Themes.Single(t => t.Family.Name == scheme).Choose.Execute(null);
        var window = new MainWindow(model, expressive: true) { Width = width, Height = 820 };
        window.Show();
        try
        {
            Layout(window);
            var catalog = window.GetVisualDescendants().OfType<WidgetCatalog>().Single();
            var header = catalog.GetVisualDescendants().OfType<WidgetHeader>().Single();
            Assert.Equal(WidgetDefinition.All.Length, catalog.Cards.ItemCount);
            Capture(window, $"library-{scheme}");
            var button = catalog.Cards.GetVisualDescendants().OfType<Button>()
                .Single(b => AutomationProperties.GetName(b) == "Performance settings");
            button.BringIntoView();
            Layout(window);
            Click(window, button);
            var studio = Assert.IsType<WidgetStudio>(catalog.SettingsHost.Content);
            var toggle = studio.GetVisualDescendants().OfType<ToggleSwitch>()
                .Single(t => AutomationProperties.GetName(t) == "Accent border");
            bool before = model.Meter(MeterKind.Performance).AccentBorder;
            Capture(window, $"studio-{scheme}");
            toggle.BringIntoView();
            Layout(window);
            Click(window, toggle);
            Assert.NotEqual(before, model.Meter(MeterKind.Performance).AccentBorder);
            window.Width = width == 720 ? 1180 : 720;
            Layout(window);
            Assert.Same(studio, catalog.SettingsHost.Content);
            catalog.BackLink.BringIntoView();
            Layout(window);
            Click(window, catalog.BackLink);
            Assert.True(header.IsEffectivelyVisible);
            Assert.True(button.IsFocused);
            header.Edit.BringIntoView();
            Layout(window);
            Click(window, header.Edit);
            var session = Assert.IsType<HudSession>(window.Desktops.Editor);
            var editor = Assert.Single(session.Editors);
            Assert.Contains("expressive", editor.Classes);
            editor.ShowLibrary(true);
            editor.Query.Text = "Clock";
            Layout(editor);
            Capture(editor, $"hud-{scheme}");
            Click(editor, Assert.IsType<Button>(Assert.Single(editor.Results.Children)));
            Assert.Equal(MeterKind.Clock, session.Selected?.Definition.Kind);
            Click(editor, editor.Cancel);
            Assert.Null(window.Desktops.Editor);
            Assert.Null(model.Meter(MeterKind.Clock).Desktop);
        }
        finally { window.Close(); }
    }
}
