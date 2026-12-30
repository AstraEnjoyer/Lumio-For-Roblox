using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Lumio.Core;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

internal sealed class MeterWidget : Grid
{
    internal MeterKind Kind { get; }
    internal bool Sample { get; }
    private readonly MeterDisplay _display;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private MainWindow? _window;
    private MainViewModel Model => (MainViewModel)_window!.DataContext!;
    private readonly WidgetDrag _transfer = new();
    private Point? _drag, _mouse;
    private bool _pending;
    private TimeSpan _last;

    internal MeterWidget(MeterKind kind, bool sample)
    {
        Kind = kind;
        Sample = sample;
        _display = new MeterDisplay(kind, sample);
        const double radius = 24;
        Children.Add(new Border { CornerRadius = new(radius), BoxShadow = WidgetGlass.Shadow });
        Children.Add(new WidgetGlass { Radius = radius, IsHitTestVisible = false });
        Children.Add(new Border
        {
            CornerRadius = new(radius), Background = WidgetGlass.Shade,
            BorderBrush = WidgetGlass.Rim, BorderThickness = new(1), Child = _display
        });
        Resize(false);
        if (sample) return;
        DetachedFromVisualTree += (_, _) => { _pending = false; _last = default; };
        _timer.Tick += (_, _) => _display.ReadSystem();
        PointerPressed += (_, e) =>
        {
            if (Model.Meter(Kind).Locked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _drag = e.GetPosition(this);
            e.Pointer.Capture(this);
            e.Handled = true;
        };
        PointerMoved += (_, e) =>
        {
            if (_drag is not { } offset || TopLevel.GetTopLevel(this) is not Window host) return;
            _transfer.Move(_window!, this, host.PointToScreen(e.GetPosition(host)), offset, new(Width, Height));
            if (host == _window) Place(WidgetLayout.Relative(Room, e.GetPosition(_window.FloatingLayer) - offset));
        };
        PointerReleased += (_, e) =>
        {
            if (_drag == null) return;
            var pos = WidgetLayout.Relative(Room, new Point(Canvas.GetLeft(this), Canvas.GetTop(this)));
            _drag = null;
            e.Pointer.Capture(null);
            if (_transfer.Drop(_window!, Kind, new(Width, Height))) return;
            Model.SetMeter(Kind, Model.Meter(Kind) with { X = pos.X, Y = pos.Y });
        };
        PointerCaptureLost += (_, _) => { if (_drag != null) { _drag = null; _transfer.Cancel(); Restore(); } };
        var remove = new MenuItem { Header = "Remove widget" };
        remove.Click += (_, _) => Model.SetMeter(Kind, Model.Meter(Kind) with { Enabled = false });
        ContextMenu = new ContextMenu { Items = { remove } };
    }

    internal void Resize(bool large)
    {
        (Width, Height) = Kind switch
        {
            MeterKind.Performance => large ? (290, 132) : (235, 76),
            MeterKind.Keystrokes => large ? (206, 155) : (166, 112),
            _ => large ? (176, 176) : (120, 120)
        };
        _display.Large = large;
        _display.InvalidateVisual();
    }

    private Rect Room => WidgetLayout.Room(_window!.FloatingLayer.Bounds.Size, new Size(Width, Height));

    private void Restore()
    {
        var options = Model.Meter(Kind);
        Resize(options.Large);
        _window!.Desktops.Sync(this, Kind, options.Desktop);
        if (options.Desktop == null) Place(new Point(options.X, options.Y));
    }

    private void Place(Point relative)
    {
        var p = WidgetLayout.Position(Room, relative);
        Canvas.SetLeft(this, p.X);
        Canvas.SetTop(this, p.Y);
    }

    internal static void AttachHost(MainWindow window, MainViewModel model)
    {
        var widgets = new Dictionary<MeterKind, MeterWidget>();
        bool closed = false;
        void Sync()
        {
            foreach (var kind in Enum.GetValues<MeterKind>())
            {
                if (closed || !model.Meter(kind).Enabled)
                {
                    if (widgets.Remove(kind, out var old))
                    {
                        old.Listen(false);
                        old._transfer.Cancel();
                        window.Desktops.Remove(old);
                    }
                    continue;
                }
                if (!widgets.TryGetValue(kind, out var item))
                {
                    widgets[kind] = item = new MeterWidget(kind, false) { _window = window };
                    window.FloatingLayer.Children.Add(item);
                }
                item.Restore();
                item.Listen(model.Meter(kind).Desktop != null || window.IsVisible && window.WindowState != WindowState.Minimized);
            }
        }
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(model.Tools)) Sync();
        }
        model.PropertyChanged += Changed;
        window.Opened += (_, _) => Sync();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == IsVisibleProperty) Sync();
        };
        window.FloatingLayer.SizeChanged += (_, _) => { foreach (var item in widgets.Values) item.Restore(); };
        window.Deactivated += (_, _) => { foreach (var item in widgets.Values) item.ClearInput(); };
        window.Closed += (_, _) => { closed = true; model.PropertyChanged -= Changed; Sync(); };
    }

    private RobloxMovement? _movement;
    private bool _listening;
    private void Listen(bool active)
    {
        bool external = active && OperatingSystem.IsWindows() && Kind != MeterKind.Performance &&
            Model.Meter(Kind).Desktop != null;
        if (external && _movement == null)
        {
            _movement = new(Kind, _display, Track, ClearInput);
            _movement.Start();
        }
        else if (!external && _movement != null)
        {
            _movement.Stop();
            _movement = null;
        }
        if (_listening == active) return;
        _listening = active;
        if (!active)
        {
            _timer.Stop();
            _window!.RemoveHandler(KeyDownEvent, Keys);
            _window.RemoveHandler(KeyUpEvent, Keys);
            _window.RemoveHandler(PointerMovedEvent, Mouse);
            ClearInput();
        }
        else if (Kind == MeterKind.Performance)
        {
            _display.ReadSystem();
            _timer.Start();
        }
        else if (Kind == MeterKind.Keystrokes)
        {
            _window!.AddHandler(KeyDownEvent, Keys, RoutingStrategies.Tunnel, true);
            _window.AddHandler(KeyUpEvent, Keys, RoutingStrategies.Tunnel, true);
        }
        else _window!.AddHandler(PointerMovedEvent, Mouse, RoutingStrategies.Tunnel, true);
    }

    private void ClearInput()
    {
        _mouse = null;
        _display.Clear();
    }

    private void Keys(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.W or Key.A or Key.S or Key.D or Key.Space or Key.LeftShift)) return;
        bool down = e.RoutedEvent == KeyDownEvent;
        if (down && _window!.FocusManager?.GetFocusedElement() is TextBox) return;
        _display.Press(e.Key, down);
    }

    private void Mouse(object? sender, PointerEventArgs e) => Track(e.GetPosition(_window));

    private void Track(Point point)
    {
        if (_mouse == point) return;
        if (_mouse is { } previous)
        {
            _display.Move((Vector)(point - previous), Model.ReducedMotion);
            if (!_pending)
            {
                _pending = true;
                TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Return);
            }
        }
        _mouse = point;
    }

    private void Return(TimeSpan now)
    {
        double dt = _last == default ? .016 : Math.Clamp((now - _last).TotalSeconds, .001, .05);
        _last = now;
        _pending = _listening && _display.Decay(dt);
        if (_pending) TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Return);
        else _last = default;
    }

    internal static Control Settings(MainViewModel model, MeterKind kind)
    {
        var panel = new StackPanel { Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = kind switch
        {
            MeterKind.Performance => "System CPU and RAM usage, refreshed once a second. Large adds a history graph.",
            MeterKind.Keystrokes => "Highlights W, A, S, D and Space in Lumio or, when on the desktop, in Roblox. Large adds left Shift. No typing history is saved.",
            _ => "Move the pointer in Lumio or, with the desktop widget, in Roblox to see the trail. The dot springs back to center."
        }, TextWrapping = TextWrapping.Wrap });
        void Toggle(string name, bool value, Func<MeterOptions, bool, MeterOptions> update)
        {
            var toggle = new ToggleSwitch { IsChecked = value };
            Avalonia.Automation.AutomationProperties.SetName(toggle, name);
            var row = new DockPanel();
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
            panel.Children.Add(row);
            toggle.IsCheckedChanged += (_, _) => model.SetMeter(kind, update(model.Meter(kind), toggle.IsChecked == true));
        }
        var o = model.Meter(kind);
        Toggle("Show widget", o.Enabled, (old, value) => old with { Enabled = value });
        Toggle("Large size", o.Large, (old, value) => old with { Large = value });
        Toggle("Lock position", o.Locked, (old, value) => old with { Locked = value });
        return panel;
    }
}
