using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Machy.Core;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Tests;

public sealed class MeterToolbarTests : Fixture
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void StackedBarsAvoidBodiesAndEachOtherOnOffsetScreens(int scale)
    {
        var area = new PixelRect(-800 * scale, 0, 800 * scale, 600 * scale);
        PixelRect Box(int x, int y, int w, int h) => new(x * scale, y * scale, w * scale, h * scale);
        List<PixelRect> occupied = [Box(-740, 120, 120, 120), Box(-763, 244, 166, 112), Box(-798, 360, 235, 76)];
        foreach (var body in occupied.ToArray())
        {
            var bar = MeterToolbar.FindSpace(body, new PixelSize(136 * scale, 36 * scale), area, occupied, 6 * scale);
            Assert.True(area.Contains(bar));
            Assert.DoesNotContain(occupied, r => r.Intersects(bar));
            if (body == occupied[0]) Assert.Equal(Box(-748, 78, 136, 36), bar);
            else Assert.True(bar.Height > bar.Width);
            occupied.Add(bar);
        }
    }

    [Fact]
    public void RightScreenEdgeUsesTheLeftSideUntilTheTopIsClear()
    {
        var area = new PixelRect(0, 0, 800, 600);
        var body = new PixelRect(665, 220, 120, 120);
        var other = new PixelRect(650, 80, 150, 130);
        var size = new PixelSize(136, 36);
        Assert.Equal(new PixelRect(623, 212, 36, 136), MeterToolbar.FindSpace(body, size, area, [body, other], 6));
        Assert.Equal(new PixelRect(657, 178, 136, 36), MeterToolbar.FindSpace(body, size, area, [body], 6));
    }

    [AvaloniaFact]
    public void SidePlacementCounterRotatesButtonsAndReturnsWithoutBlurInReducedMotion()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.SetMeter(MeterKind.Mouse, new(Enabled: true, Desktop: new(250, 190)));
        var main = new MainWindow(model);
        main.Show();
        try
        {
            var body = Assert.Single(main.Desktops.Windows);
            var meter = Assert.Single(body.GetVisualDescendants().OfType<MeterWidget>());
            var canvas = Assert.IsType<Canvas>(body.Content);
            var controls = Assert.Single(canvas.Children.OfType<Border>());
            canvas.Children.Remove(controls);
            var bar = new MeterToolbar(body, meter, controls);
            bar.Show(body);
            var row = Assert.IsType<StackPanel>(controls.Child);
            var buttons = row.Children.OfType<Button>().ToArray();
            Assert.Equal(3, buttons.Length);
            bar.MoveTo(new(388, 230, 36, 136));
            bar.UpdateLayout();
            Assert.Equal(90, Assert.IsType<RotateTransform>(controls.RenderTransform).Angle);
            Assert.All(buttons, b => Assert.Equal(-90, Assert.IsType<RotateTransform>(b.RenderTransform).Angle));
            Assert.True(buttons[2].TranslatePoint(default, bar)!.Value.Y > buttons[0].TranslatePoint(default, bar)!.Value.Y);
            Assert.Null(row.Effect);
            bar.MoveTo(new(254, 196, 136, 36));
            Assert.Equal(0, Assert.IsType<RotateTransform>(controls.RenderTransform).Angle);
            Assert.All(buttons, b => Assert.Equal(0, Assert.IsType<RotateTransform>(b.RenderTransform).Angle));
            Assert.Null(row.Effect);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void GripMovesTheLiveWidgetAndHonoursPositionLock()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true };
        model.SetMeter(MeterKind.Mouse, new(Enabled: true, Desktop: new(250, 190)));
        var main = new MainWindow(model);
        main.Show();
        try
        {
            main.Hide();
            var body = Assert.Single(main.Desktops.Windows);
            var meter = Assert.Single(body.GetVisualDescendants().OfType<MeterWidget>());
            var canvas = Assert.IsType<Canvas>(body.Content);
            var controls = Assert.Single(canvas.Children.OfType<Border>());
            canvas.Children.Remove(controls);
            var bar = new MeterToolbar(body, meter, controls) { Position = new(254,196) };
            bar.Show(body);
            bar.UpdateLayout();
            var origin = body.Position;
            var grip = bar.GetVisualDescendants().OfType<Border>().Single(b => AutomationProperties.GetName(b) == "Move widget");
            var start = grip.TranslatePoint(new Rect(grip.Bounds.Size).Center, bar)!.Value;
            Assert.True(grip.IsEffectivelyVisible);
            void Drag()
            {
                bar.MouseDown(start, MouseButton.Left);
                bar.MouseMove(start + new Vector(20, 10), RawInputModifiers.LeftMouseButton);
                if (!model.Meter(MeterKind.Mouse).Locked) Assert.NotEqual(origin, body.Position);
                bar.MouseUp(start, MouseButton.Left);
            }
            Drag();
            Assert.Equal(new PixelPoint(origin.X + 20, origin.Y + 10), body.Position);
            Assert.Equal(body.Position.X, Store.Load().Tools.Meters[MeterKind.Mouse].Desktop!.X);
            var saved = body.Position;
            model.SetMeter(MeterKind.Mouse, model.Meter(MeterKind.Mouse) with { Locked = true });
            Drag();
            Assert.Equal(saved, body.Position);
            Assert.Same(body, TopLevel.GetTopLevel(meter));
        }
        finally { main.Close(); }
    }
}
