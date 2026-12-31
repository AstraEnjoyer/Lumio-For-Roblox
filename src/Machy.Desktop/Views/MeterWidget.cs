using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Machy.Core;
using Machy.Desktop.Services;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

internal sealed class MeterWidget : Grid
{
    internal MeterKind Kind { get; }
    internal bool Sample { get; }
    private readonly MeterDisplay _display;
    private readonly Border _surface;
    private MeterOptions _options = new();
    private IDisposable? _accent;
    private CancellationTokenSource? _weather;
    private DateTimeOffset _nextWeather;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private MainWindow? _window;
    private MainViewModel Model => (MainViewModel)_window!.DataContext!;
    private readonly WidgetDrag _transfer = new();
    private Point? _drag, _mouse;
    private bool _pending;
    private int _generation;

    internal MeterWidget(MeterKind kind, bool sample, MeterDisplay? mirror = null)
    {
        Kind = kind;
        Sample = sample;
        _display = new MeterDisplay(kind, sample) { Mirror = mirror };
        const double radius = 24;
        if (!sample) Children.Add(new Border { CornerRadius = new(radius), BoxShadow = WidgetGlass.Shadow });
        Children.Add(new WidgetGlass { Radius = radius, IsHitTestVisible = false });
        Children.Add(_surface = new Border
        {
            CornerRadius = new(radius), Background = WidgetGlass.Shade,
            BorderBrush = WidgetGlass.Rim, BorderThickness = new(1), Child = _display
        });
        Resize(false);
        if (sample) return;
        DetachedFromVisualTree += (_, _) =>
        {
            // A transfer starts listening again on the new host after Restore.
            if (Kind == MeterKind.Mouse) Listen(false);
        };
        _timer.Tick += (_, _) => Read();
        PointerPressed += (_, e) =>
        {
            if (Model.Meter(Kind).Locked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            FinishEntry();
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

    internal void FinishEntry()
    {
        if (RenderTransform is not ScaleTransform) return;
        Opacity = 1;
        RenderTransform = null;
        Effect = null;
    }

    internal MeterWidget DragCopy()
    {
        var copy = new MeterWidget(Kind, true, _display);
        copy.Configure(_options);
        return copy;
    }

    internal static Size FaceSize(MeterKind kind, bool large) => kind switch
    {
        MeterKind.Performance => large ? new(290, 132) : new(235, 76),
        MeterKind.Keystrokes => large ? new(206, 155) : new(166, 112),
        MeterKind.Mouse => large ? new(176, 176) : new(120, 120),
        MeterKind.Weather => large ? new(266, 104) : new(238, 76),
        _ => large ? new(238, 104) : new(190, 76)
    };

    internal void Configure(MeterOptions options)
    {
        if (_options == options) return;
        bool refresh = _options.City != options.City || _options.Fahrenheit != options.Fahrenheit ||
            _options.TwelveHour != options.TwelveHour;
        _options = options;
        if (refresh) _nextWeather = default;
        if (Sample)
            _display.Reading = Kind switch
            {
                MeterKind.Clock when options.TwelveHour => new("Local time", "2:32 PM", "Friday, 12 April"),
                MeterKind.Weather when options.Fahrenheit => new("Weather", "64°F  Clear", "Open-Meteo"),
                _ => null
            };
        _display.Scale = options.Scale / 100d;
        _surface.Background = options.Solid ? Brushes.Black : WidgetGlass.Shade;
        _accent?.Dispose();
        _surface.BorderBrush = WidgetGlass.Rim;
        _accent = options.AccentBorder ? _surface.Bind(Border.BorderBrushProperty, this.GetResourceObservable("WidgetAccent")) : null;
        _surface.BorderThickness = new(options.AccentBorder ? 2 : 1);
        Resize(options.Large);
        if (refresh && _listening) Read();
    }

    private void Read()
    {
        if (Kind == MeterKind.Performance) { _display.ReadSystem(); return; }
        if (Kind == MeterKind.Weather) { ReadWeather(); return; }
        var now = DateTime.Now;
        _display.Reading = Kind == MeterKind.Battery ? WidgetReadings.Battery() :
            new WidgetReading("Local time", now.ToString(_options.TwelveHour ? "h:mm tt" : "HH:mm"), now.ToString("dddd, d MMMM"));
        _display.InvalidateVisual();
    }

    private async void ReadWeather()
    {
        // A quick return to Roblox should reuse the last reading.
        var remaining = _nextWeather - DateTimeOffset.UtcNow;
        if (remaining > TimeSpan.Zero) { _timer.Interval = remaining; return; }
        _timer.Interval = TimeSpan.FromMinutes(20);
        _weather?.Cancel();
        using var request = _weather = new CancellationTokenSource();
        _display.Reading = new("Weather", "Updating…", "Open-Meteo");
        _display.InvalidateVisual();
        try
        {
            var reading = await WidgetReadings.Weather(_options.City, _options.Fahrenheit, request.Token);
            if (!request.IsCancellationRequested) _display.Reading = reading;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            if (!request.IsCancellationRequested) _display.Reading = new("Weather", "Unavailable", "Open-Meteo");
        }
        finally
        {
            if (_weather == request)
            {
                _weather = null;
                if (!request.IsCancellationRequested) _nextWeather = DateTimeOffset.UtcNow.AddMinutes(20);
            }
            _display.InvalidateVisual();
        }
    }

    internal void Resize(bool large)
    {
        var size = FaceSize(Kind, large) * _display.Scale;
        Width = size.Width;
        Height = size.Height;
        _display.Large = large;
        _display.InvalidateVisual();
    }

    private Rect Room => WidgetLayout.Room(_window!.FloatingLayer.Bounds.Size, new Size(Width, Height));

    private void Restore()
    {
        var options = Model.Meter(Kind);
        Configure(options);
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
                        if (closed) window.Desktops.Remove(old);
                        else WidgetMotion.Transition(window, old, false, () => window.Desktops.Remove(old));
                    }
                    continue;
                }
                var added = !widgets.TryGetValue(kind, out var item);
                if (item == null)
                {
                    widgets[kind] = item = new MeterWidget(kind, false) { _window = window };
                    window.FloatingLayer.Children.Add(item);
                }
                item.Restore();
                if (added && model.Meter(kind).Desktop == null) WidgetMotion.Transition(window, item, true);
                if (model.Meter(kind).Desktop == null)
                    item.Listen(window.IsVisible && window.WindowState != WindowState.Minimized);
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
            // Avalonia raises Activated before updating IsActive. Switch input
            // sources only once the property reflects the new focus.
            if (e.Property == WindowBase.IsActiveProperty)
                foreach (var item in widgets.Values) item.UpdateMovement();
        };
        window.FloatingLayer.SizeChanged += (_, _) => { foreach (var item in widgets.Values) item.Restore(); };
        window.Closed += (_, _) => { closed = true; model.PropertyChanged -= Changed; Sync(); };
    }

    private DesktopMovement? _movement;
    private bool _listening;
    private void UpdateMovement()
    {
        if (Kind is not (MeterKind.Keystrokes or MeterKind.Mouse)) return;
        ClearInput();
        bool external = _listening && OperatingSystem.IsWindows() && !_window!.IsActive &&
            _window.TryGetPlatformHandle()?.HandleDescriptor == "HWND";
        if (external && _movement == null)
        {
            _movement = new(Kind, _display, MoveDot, ClearInput);
            _movement.Start(_window!);
        }
        else if (!external && _movement != null)
        {
            _movement.Stop();
            _movement = null;
        }
    }

    internal void Listen(bool active)
    {
        if (_listening == active) return;
        _listening = active;
        UpdateMovement();
        if (!active)
        {
            _timer.Stop();
            _weather?.Cancel();
            _window!.RemoveHandler(KeyDownEvent, Keys);
            _window.RemoveHandler(KeyUpEvent, Keys);
            _window.RemoveHandler(PointerMovedEvent, Mouse);
            ClearInput();
        }
        else if (Kind is not (MeterKind.Keystrokes or MeterKind.Mouse))
        {
            _timer.Interval = Kind switch
            {
                MeterKind.Weather => TimeSpan.FromMinutes(20),
                MeterKind.Battery => TimeSpan.FromSeconds(30),
                _ => TimeSpan.FromSeconds(1)
            };
            Read();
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
        _pending = false;
        _generation++;
        _display.Clear();
    }

    private void Keys(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.W or Key.A or Key.S or Key.D or Key.Space or Key.LeftShift)) return;
        bool down = e.RoutedEvent == KeyDownEvent;
        if (down && _window!.FocusManager?.GetFocusedElement() is TextBox) return;
        _display.Press(e.Key, down);
    }

    private void Mouse(object? sender, PointerEventArgs e)
    {
        // Do not also track Avalonia pointer events over an inactive window.
        if (_movement != null) return;
        var point = e.GetPosition(_window);
        if (_mouse is { } previous) MoveDot((Vector)(point - previous));
        _mouse = point;
    }

    private void MoveDot(Vector delta)
    {
        if (delta == default) return;
        _display.Move(delta, Model.ReducedMotion);
        if (_pending || TopLevel.GetTopLevel(this) is not { } host) return;
        StartReturn(host);
    }

    private void StartReturn(TopLevel host)
    {
        int generation = _generation;
        TimeSpan last = default;
        _pending = true;
        host.RequestAnimationFrame(Return);
        void Return(TimeSpan now)
        {
            // A frame queued before a focus change or transfer belongs to the old trail.
            if (generation != _generation) return;
            double dt = last == default ? .016 : Math.Clamp((now - last).TotalSeconds, .001, .05);
            last = now;
            _pending = _listening && _display.Decay(dt);
            if (_pending) host.RequestAnimationFrame(Return);
        }
    }

}
