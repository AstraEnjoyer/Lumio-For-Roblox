using Avalonia;
using Avalonia.Threading;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Machy.Core;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// Each live control has exactly one parent, even when the launcher is hidden.
internal sealed class DesktopWidgets
{
    private readonly MainWindow _main;
    private readonly MainViewModel _model;
    private readonly Dictionary<Control, WidgetWindow> _windows = new();
    internal IEnumerable<WidgetWindow> Windows => _windows.Values;

    private readonly DispatcherTimer _focus = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private bool _allowDesktop = true;
    internal bool ShowDesktop => Editor == null && _allowDesktop;

    private void CheckFocus()
    {
        bool watch = _model.Tools.Hud.RobloxOnly && OperatingSystem.IsWindows() && _windows.Count != 0 && Editor == null;
        if (_focus.IsEnabled != watch) _focus.IsEnabled = watch;
        bool visible = !watch || OverlaySurface.RobloxFocused();
        if (_allowDesktop == visible) return;
        _allowDesktop = visible;
        foreach (var widget in Windows) widget.RefreshVisibility();
        ArrangeBars();
    }

    internal HudSession? Editor { get; private set; }

    internal void Edit()
    {
        if (Editor != null) return;
        Editor = new HudSession(_main, _model);
        _focus.Stop();
        Editor.Start();
    }

    internal void EndEdit(bool restore = true)
    {
        if (Editor is not { } session) return;
        Editor = null;
        session.Close(restore);
        if (!restore) return;
        CheckFocus();
        foreach (var widget in Windows) widget.RefreshVisibility();
        ArrangeBars();
        // HWNDs can get their final DPI and position only after being shown again.
        Dispatcher.UIThread.Post(ArrangeBars, DispatcherPriority.Loaded);
    }

    internal DesktopWidgets(MainWindow main, MainViewModel model)
    {
        _main = main;
        _model = model;
        _focus.Tick += (_, _) => CheckFocus();
        model.PropertyChanged += Changed;
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(model.Tools)) CheckFocus();
        }
        main.Closed += (_, _) =>
        {
            model.PropertyChanged -= Changed;
            _focus.Stop();
            EndEdit(false);
            foreach (var widget in _windows.Keys.ToArray()) Remove(widget);
        };
    }

    internal void SyncTheme()
    {
        foreach (var overlay in Windows) overlay.SyncTheme();
        if (Editor != null) foreach (var editor in Editor.Editors) editor.SyncTheme();
    }

    internal void Save(MeterKind? kind, DesktopPosition position)
    {
        if (kind is { } k) _model.SetMeter(k, _model.Meter(k) with { Enabled = true, Desktop = position });
        else _model.SetMusic(_model.Music with { Enabled = true, Desktop = position, Docked = false });
    }

    internal void Remove(Control widget)
    {
        if (widget.Parent is Canvas parent) parent.Children.Remove(widget);
        if (_windows.Remove(widget, out var desktop))
        {
            desktop.DisposeWindow();
            if (_windows.Count == 0) _focus.Stop();
            ArrangeBars();
        }
    }

    internal void ArrangeBars()
    {
        if (!Windows.Any(w => w.ControlsWindow != null)) return;
        var occupied = Windows.Where(w => w.IsVisible).Select(w => w.Occupied).ToList();
        foreach (var w in Windows)
        {
            if (!w.IsVisible || w.ControlsWindow is not { } bar) continue;
            var screen = _main.Screens.ScreenFromPoint(w.Position) ?? _main.Screens.Primary;
            if (screen != null) bar.Place(w, screen.WorkingArea, occupied);
        }
    }

    internal void Sync(Control widget, MeterKind? kind, DesktopPosition? position)
    {
        if (position == null)
        {
            if (!_windows.ContainsKey(widget)) return;
            Remove(widget);
            _main.FloatingLayer.Children.Add(widget);
            return;
        }
        if (!_windows.TryGetValue(widget, out var desktop))
        {
            _main.FloatingLayer.Children.Remove(widget);
            desktop = new WidgetWindow(_main, widget, kind, () =>
            {
                _main.ShowWindow();
                _model.NavigateCommand.Execute(Section.Widgets);
                _main.UpdateLayout();
                _main.ToolHost.GetVisualDescendants().OfType<WidgetCatalog>().FirstOrDefault()
                    ?.Open(WidgetDefinition.All.Single(w => w.Kind == kind));
            });
            _windows.Add(widget, desktop);
            CheckFocus();
        }
        desktop.Apply(position);
    }
}

internal sealed class WidgetWindow : Window
{
    internal MainWindow Main { get; }
    private readonly Control _widget;
    private readonly Button _pin;
    private readonly Border _toolbar;
    private DesktopPosition? _position;
    private bool _closing;
    internal MeterToolbar? ControlsWindow { get; private set; }
    internal PixelRect Occupied
    {
        get
        {
            int Px(double value) => (int)Math.Round(value * RenderScaling);
            if (ControlsWindow == null) return new(Position.X, Position.Y, Px(Width), Px(Height));
            return new(Position.X + Px(Inset), Position.Y + Px(Header), Px(_size.Width), Px(_size.Height));
        }
    }
    internal const int Inset = 12, Header = 48;

    internal WidgetWindow(MainWindow main, Control widget, MeterKind? kind, Action settings)
    {
        Main = main;
        OverlaySurface.HideFromSwitcher(this);
        WidgetGlass.CopyPalette(main, this);
        _widget = widget;
        Title = "Machy · " + WidgetDefinition.All.Single(w => w.Kind == kind).Title;
        DataContext = main.DataContext;
        SystemDecorations = SystemDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = OverlaySurface.Backdrops;
        Background = TransparencyBackgroundFallback = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = CanResize = false;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Button ActionButton(string label, string path, Action action)
        {
            var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(path), Fill = Brushes.White, Stretch = Stretch.Uniform, Width = 15, Height = 15 };
            var button = new Button
            {
                Content = icon, Width = 34, Height = 30, Padding = default, CornerRadius = new(15),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent, Foreground = Brushes.White, BorderThickness = default
            };
            AutomationProperties.SetName(button, label);
            ToolTip.SetTip(button, label);
            button.Click += (_, _) =>
            {
                action();
                if (main.DataContext is not MainViewModel { ReducedMotion: false } model) return;
                var scale = new ScaleTransform(.72, .72);
                icon.RenderTransform = scale;
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                RequestAnimationFrame(Frame);
                void Frame(TimeSpan _)
                {
                    if (icon.RenderTransform != scale) return;
                    var t = model.ReducedMotion ? 1 : Math.Min(1,
                        System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 310);
                    scale.ScaleX = scale.ScaleY = 1 - .28 * Math.Cos(t * 8) * Math.Pow(1 - t, 3);
                    if (t < 1) RequestAnimationFrame(Frame);
                    else icon.RenderTransform = null;
                }
            };
            row.Children.Add(button);
            return button;
        }
        ActionButton("Open Machy", "M2 11 L12 2 22 11 20 13 19 12 19 22 14 22 14 15 10 15 10 22 5 22 5 12 4 13 Z", main.ShowWindow);
        ActionButton("Widget settings", "M1 5H5V3H8V5H23V7H8V9H5V7H1Z M1 11H15V9H18V11H23V13H18V15H15V13H1Z M1 17H8V15H11V17H23V19H11V21H8V19H1Z", settings);
        _pin = ActionButton("Always on top", "M6 2H18V5H16V11L20 15V16H13L12 23 11 16H4V15L8 11V5H6Z",
            () => main.Desktops.Save(kind, _position! with { Pinned = !Topmost }));
        var edit = new MenuItem { Header = "Edit desktop HUD" };
        edit.Click += (_, _) => main.Desktops.Edit();
        row.ContextMenu = new ContextMenu { Items = { edit } };
        _toolbar = new Border
        {
            Child = row, CornerRadius = new(18), Padding = new(2), Background = (IBrush)Resources["WidgetBar"]!,
            BorderBrush = WidgetGlass.Rim, BorderThickness = new(1), BoxShadow = WidgetGlass.Shadow
        };
        Content = new Canvas { Children = { widget, _toolbar } };
        Canvas.SetLeft(widget, Inset);
        Canvas.SetTop(widget, Header);
        Canvas.SetTop(_toolbar, 6);
        Opened += (_, _) =>
        {
            if (ControlsWindow == null && (widget is MusicPlayer && OverlaySurface.Native(this) ||
                widget is MeterWidget && OverlaySurface.MakePassive(this)))
            {
                ((Canvas)Content!).Children.Remove(_toolbar);
                ControlsWindow = new MeterToolbar(this, widget, _toolbar) { Topmost = Topmost };
                ControlsWindow.SetLocked(_widget is MeterWidget m ? ((MainViewModel)DataContext!).Meter(m.Kind).Locked : ((MainViewModel)DataContext!).MusicLocked);
                Main.Desktops.ArrangeBars();
                ControlsWindow.Show(this);
            }
            Shape();
            if (widget is MeterWidget { IsHitTestVisible: true } meter) WidgetMotion.Transition(Main, meter, true);
            else OverlaySurface.Reveal(this, (Control)Content!, Main);
        };
        ScalingChanged += (_, _) => { Shape(); Main.Desktops.ArrangeBars(); };
        widget.PropertyChanged += WidgetChanged;
        main.Screens.Changed += ScreensChanged;
        Closing += (_, e) =>
        {
            if (_closing || e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            // Alt+F4 returns the widget to Machy.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_closing || DataContext is not MainViewModel m) return;
                if (kind is { } k) m.SetMeter(k, m.Meter(k) with { Desktop = null });
                else m.SetMusic(m.Music with { Desktop = null });
            });
        };
    }

    private void ScreensChanged(object? sender, EventArgs e) => Fit(_size);

    private void WidgetChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && _position != null) Apply(_position);
    }

    internal void SyncTheme()
    {
        WidgetGlass.CopyPalette(Main, this);
        if (ControlsWindow != null) WidgetGlass.CopyPalette(Main, ControlsWindow);
        _toolbar.Background = (IBrush)Resources["WidgetBar"]!;
        _pin.Background = Topmost ? (IBrush)Resources["WidgetPin"]! : Brushes.Transparent;
    }

    internal void Apply(DesktopPosition position)
    {
        _position = position;
        Topmost = position.Pinned;
        if (ControlsWindow != null)
        {
            ControlsWindow.Topmost = Topmost;
            ControlsWindow.SetLocked(_widget is MeterWidget m ? ((MainViewModel)DataContext!).Meter(m.Kind).Locked : ((MainViewModel)DataContext!).MusicLocked);
        }
        _pin.Background = Topmost ? (IBrush)Resources["WidgetPin"]! : Brushes.Transparent;
        AutomationProperties.SetHelpText(_pin, Topmost ? "On" : "Off");
        if (_widget is MusicPlayer music)
        {
            if (!double.IsFinite(music.Width)) return;
            music.Place();
        }
        else Fit(new(_widget.Width, _widget.Height));
        RefreshVisibility();
        Main.Desktops.ArrangeBars();
    }

    internal void RefreshVisibility()
    {
        if (_position == null || _closing) return;
        bool visible = _widget.IsVisible && Main.Desktops.ShowDesktop;
        if (_widget is MeterWidget meter) meter.Listen(visible && meter.IsHitTestVisible);
        if (visible && !IsVisible) Show();
        else if (!visible && IsVisible) Hide();
        if (ControlsWindow is { } bar && bar.IsVisible != visible)
        {
            if (visible) bar.Show(this);
            else bar.Hide();
        }
    }

    internal Size BodySize => _size;

    internal void RestorePosition() => Fit(_size);

    private Size _size;
    internal void Fit(Size size)
    {
        if (_position == null) return;
        bool resized = _size != size;
        _size = size;
        Width = size.Width + 2 * Inset;
        Height = size.Height + Header + Inset;
        if (ControlsWindow == null) Canvas.SetLeft(_toolbar, (Width - 108) / 2);
        var target = new PixelPoint(_position.X, _position.Y);
        var screen = Main.Screens.ScreenFromPoint(target) ?? Main.Screens.Primary;
        if (screen != null) target = Clamp(target, screen.WorkingArea, new(Width, Height), screen.Scaling);
        if (Position != target) Position = target;
        if (resized && IsVisible) Shape();
        if (IsVisible) Main.Desktops.ArrangeBars();
    }

    private void Shape()
    {
        double radius = _widget is MusicPlayer music ? music.Glass.Radius * _size.Width / music.Width : 24;
        OverlaySurface.Shape(this, new Rect(new Point(Inset, Header), _size), radius,
            ControlsWindow == null ? new Rect((Width - 108) / 2, 6, 108, 36) : null);
    }

    internal static PixelPoint Clamp(PixelPoint p, PixelRect area, Size size, double scale) =>
        new(Math.Clamp(p.X, area.X, Math.Max(area.X, area.Right - (int)Math.Ceiling(size.Width * scale))),
            Math.Clamp(p.Y, area.Y, Math.Max(area.Y, area.Bottom - (int)Math.Ceiling(size.Height * scale))));

    internal void DisposeWindow()
    {
        _closing = true;
        Main.Screens.Changed -= ScreensChanged;
        _widget.PropertyChanged -= WidgetChanged;
        ControlsWindow?.Close();
        Close();
    }
}
