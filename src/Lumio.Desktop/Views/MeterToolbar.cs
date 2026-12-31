using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

// The meter's HWND is entirely passive. Only this small owned window takes input.
internal sealed class MeterToolbar : Window
{
    private readonly WidgetDrag _drag = new();
    private readonly Border _grip;
    private bool _locked;
    private Point? _grab;
    private PixelPoint _start, _barStart;

    internal MeterToolbar(WidgetWindow owner, MeterWidget meter, Border bar)
    {
        var main = owner.Main;
        var model = (MainViewModel)main.DataContext!;
        Title = owner.Title + " controls";
        WidgetGlass.CopyPalette(main, this);
        if (OperatingSystem.IsWindows())
            Win32Properties.AddWindowStylesCallback(this, (style, ex) => (style, ex | 0x08000000)); // WS_EX_NOACTIVATE
        SystemDecorations = SystemDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowActivated = ShowInTaskbar = CanResize = false;
        TransparencyLevelHint = OverlaySurface.Backdrops;
        Background = TransparencyBackgroundFallback = Brushes.Transparent;
        Width = 136;
        Height = 36;
        Content = bar;
        void Shape() => OverlaySurface.Shape(this, new Rect(0, 0, Width, Height), 18);
        Opened += (_, _) => { Shape(); OverlaySurface.Reveal(this, bar, main); };
        ScalingChanged += (_, _) => Shape();

        _grip = new Border
        {
            Width = 28, Height = 30, Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M1 1h3v3H1Z M7 1h3v3H7Z M1 7h3v3H1Z M7 7h3v3H7Z M1 13h3v3H1Z M7 13h3v3H7Z"),
                Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        AutomationProperties.SetName(_grip, "Move widget");
        ToolTip.SetTip(_grip, "Drag to move or return to Lumio");
        ((StackPanel)bar.Child!).Children.Insert(0, _grip);
        var remove = new MenuItem { Header = "Remove widget" };
        remove.Click += (_, _) => model.SetMeter(meter.Kind, model.Meter(meter.Kind) with { Enabled = false });
        _grip.ContextMenu = new ContextMenu { Items = { remove } };

        // Both borderless windows use physical desktop origins. Their local
        // coordinates may be in different DPI scales at a monitor boundary.
        PixelPoint ScreenPoint(PointerEventArgs e) => Position + PixelPoint.FromPoint(e.GetPosition(this), RenderScaling);

        _grip.PointerPressed += (_, e) =>
        {
            if (model.Meter(meter.Kind).Locked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _start = ScreenPoint(e);
            _barStart = Position;
            _grab = (_start - owner.Position).ToPoint(owner.RenderScaling) - new Vector(WidgetWindow.Inset, WidgetWindow.Header);
            e.Pointer.Capture(_grip);
            e.Handled = true;
        };
        _grip.PointerMoved += (_, e) =>
        {
            if (_grab is not { } grab) return;
            var cursor = ScreenPoint(e);
            var delta = cursor - _start;
            if (!_drag.Active && Math.Abs(delta.X) < 3 && Math.Abs(delta.Y) < 3) return;
            _drag.Move(main, meter, cursor, grab, new(meter.Width, meter.Height));
            Position = _barStart + delta;
        };
        _grip.PointerReleased += (_, e) =>
        {
            if (_grab == null || e.InitialPressMouseButton != MouseButton.Left) return;
            _grab = null;
            e.Pointer.Capture(null);
            _drag.Drop(main, meter.Kind, new(meter.Width, meter.Height));
            main.Desktops.ArrangeBars();
        };
        _grip.PointerCaptureLost += (_, _) =>
        {
            if (_grab == null) return;
            _grab = null;
            _drag.Cancel();
            main.Desktops.ArrangeBars();
        };
    }

    internal void SetLocked(bool locked)
    {
        if (_locked == locked) return;
        _locked = locked;
        _grip.Opacity = locked ? .4 : 1;
        _grip.Cursor = new Cursor(locked ? StandardCursorType.No : StandardCursorType.SizeAll);
        ToolTip.SetTip(_grip, locked ? "Unlock position in widget settings" : "Drag to move or return to Lumio");
    }

    internal void Place(WidgetWindow owner, PixelRect area, List<PixelRect> occupied)
    {
        var scale = owner.RenderScaling;
        int Px(double value) => (int)Math.Round(value * scale);
        var preferred = new PixelRect(owner.Position.X + Px((owner.Width - Width) / 2),
            owner.Position.Y + Px(6), Px(Width), Px(Height));
        if (_grab == null) Position = FindSpace(preferred, area, occupied, Px(6));
        occupied.Add(new PixelRect(Position, preferred.Size));
    }

    // Try the original location first. If stacked, move just the bar to the
    // nearest clear edge, retaining every saved widget position.
    internal static PixelPoint FindSpace(PixelRect preferred, PixelRect area, List<PixelRect> occupied, int gap)
    {
        var xs = new List<int> { preferred.X };
        var ys = new List<int> { preferred.Y };
        foreach (var r in occupied)
        {
            xs.Add(r.Right + gap);
            xs.Add(r.X - preferred.Width - gap);
            ys.Add(r.Bottom + gap);
            ys.Add(r.Y - preferred.Height - gap);
        }
        var best = preferred.Position;
        double distance = double.PositiveInfinity;
        foreach (int x in xs)
        foreach (int y in ys)
        {
            var p = WidgetWindow.Clamp(new(x, y), area, new(preferred.Width, preferred.Height), 1);
            var candidate = new PixelRect(p, preferred.Size);
            if (occupied.Any(r => r.Intersects(candidate))) continue;
            double dx = p.X - preferred.X, dy = p.Y - preferred.Y;
            if (dx * dx + dy * dy >= distance) continue;
            best = p;
            distance = dx * dx + dy * dy;
            if (distance == 0) return best;
        }
        return best;
    }
}
