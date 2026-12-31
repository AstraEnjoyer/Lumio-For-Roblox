using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Lumio.Core;
using Lumio.Desktop.ViewModels;
using Lumio.Desktop.Views;

namespace Lumio.Tests;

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
        foreach (var y in new[] { 78, 202, 318 })
        {
            var preferred = Box(-748, y, 136, 36);
            var bar = new PixelRect(MeterToolbar.FindSpace(preferred, area, occupied, 6 * scale), preferred.Size);
            Assert.True(area.Contains(bar));
            Assert.DoesNotContain(occupied, r => r.Intersects(bar));
            if (y == 78) Assert.Equal(preferred, bar);
            occupied.Add(bar);
        }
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
