using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Machy.Core;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// Move existing desktop windows directly. When crossing from the launcher,
// keep capture in Machy and draw a second control at the destination DPI.
internal sealed class WidgetDrag(Func<MainWindow, WidgetWindow?, PixelPoint, bool>? canDrop = null)
{
    private readonly Func<MainWindow, WidgetWindow?, PixelPoint, bool> _canDrop = canDrop ?? OverlaySurface.CanDrop;
    private Window? _preview;
    private DesktopGrid? _grid;
    private MainWindow? _gridHost;
    private HudDisplay _display;

    private void Grid(MainWindow main, PixelPoint cursor, bool desktop)
    {
        _gridHost = main;
        bool enabled = ((MainViewModel)main.DataContext!).Tools.Hud.Grid;
        main.DragGrid.IsVisible = enabled && !desktop;
        var screen = main.Screens.ScreenFromPoint(cursor);
        if (!desktop || !enabled || screen == null || !OverlaySurface.Native(main))
        {
            _grid?.Close();
            _grid = null;
            return;
        }
        var display = new HudDisplay(screen.WorkingArea, screen.Scaling);
        if (_grid != null && _display == display) return;
        _grid?.Close();
        _display = display;
        _grid = new DesktopGrid(main, display);
        _grid.Show();
    }
    private WidgetWindow? _desktop;
    private Control? _source;
    private readonly BlurEffect _blur = new();
    private PixelPoint _target, _cursor;
    private Point _local;
    private bool _outside;
    internal bool Active => _source != null;


    internal void Move(MainWindow main, Control source, PixelPoint cursor, Point grab, Size size)
    {
        _cursor = cursor;
        var model = (MainViewModel)main.DataContext!;
        var visible = main.IsVisible && main.WindowState != WindowState.Minimized;
        var point = visible ? main.PointToClient(cursor) : default;
        var distance = visible ? Math.Min(Math.Min(point.X, main.Bounds.Width - point.X),
            Math.Min(point.Y, main.Bounds.Height - point.Y)) : double.NegativeInfinity;
        _outside = distance < 0;
        var overlay = TopLevel.GetTopLevel(source) as WidgetWindow;
        var fromDesktop = overlay != null;
        if (fromDesktop && !_outside && !_canDrop(main, overlay, cursor))
        {
            _outside = true;
            distance = double.NegativeInfinity;
        }
        // Keep the player's top-bar hold gesture available inside the launcher.
        bool docking = source is MusicPlayer && !_outside && point.Y <= grab.Y + 80 &&
            point.X > 32 && point.X < main.Bounds.Width - 32;
        bool fits = distance > 32 && point.X >= grab.X && point.Y >= grab.Y &&
            point.X + size.Width - grab.X <= main.Bounds.Width &&
            point.Y + size.Height - grab.Y <= main.Bounds.Height;
        if (!fromDesktop && (docking || fits))
        {
            if (_source != null) Cancel();
            if (!docking) Grid(main, cursor, false);
            else ClearGrid();
            return;
        }
        Grid(main, cursor, _outside);
        var scale = main.Screens.ScreenFromPoint(cursor)?.Scaling ?? main.RenderScaling;
        _target = new(cursor.X - (int)Math.Round((grab.X + WidgetWindow.Inset) * scale),
            cursor.Y - (int)Math.Round((grab.Y + WidgetWindow.Header) * scale));
        if (!_outside) _local = main.FloatingLayer.PointToClient(cursor) - (Vector)grab;
        _source = source;
        if (overlay != null)
        {
            _desktop = overlay;
            _desktop.Position = _target;
        }
        else if (_preview == null)
        {
            main.UpdateLayout();
            var copy = source switch
            {
                MusicPlayer music => (Control)music.DragCopy(),
                MeterWidget meter => meter.DragCopy(),
                _ => throw new InvalidOperationException("Unknown widget")
            };
            _preview = new Window
            {
                SystemDecorations = SystemDecorations.None, Topmost = true, CanResize = false,
                ShowActivated = false, ShowInTaskbar = false, IsHitTestVisible = false,
                Background = Brushes.Transparent, TransparencyBackgroundFallback = Brushes.Transparent,
                TransparencyLevelHint = OverlaySurface.Backdrops,
                Width = size.Width + 48, Height = size.Height + 48, WindowStartupLocation = WindowStartupLocation.Manual,
                Content = new Viewbox { Child = copy, Stretch = Stretch.Uniform, Margin = new(24), ClipToBounds = false }
            };
            OverlaySurface.HideFromSwitcher(_preview);
            var preview = _preview;
            void Shape() => OverlaySurface.Shape(preview, new Rect(new Point(24, 24), size),
                source is MusicPlayer m ? m.Glass.Radius * size.Width / m.Width : 24);
            preview.ScalingChanged += (_, _) => Shape();
            preview.Opened += (_, _) => { Shape(); OverlaySurface.Reveal(preview, copy, main); };
            WidgetGlass.CopyPalette(main, preview);
            source.Opacity = 0;
        }
        var amount = model.ReducedMotion ? 0 : Math.Max(0, 1 - Math.Abs(distance) / 24);
        amount *= amount * (3 - 2 * amount);
        _blur.Radius = amount * 16 * main.Motion.BlurScale;
        var face = _preview?.Content as Control ?? source;
        face.Effect = amount > 0 ? _blur : null;
        if (_preview == null) return;
        _preview.Position = new(_target.X - (int)Math.Round(12 * scale),
            _target.Y + (int)Math.Round((WidgetWindow.Header - 24) * scale));
        if (!_preview.IsVisible) _preview.Show();
    }

    internal bool Drop(MainWindow main, MeterKind? kind, Size size)
    {
        if (_source == null) { ClearGrid(); return false; }
        bool desktop = TopLevel.GetTopLevel(_source) is WidgetWindow;
        if (desktop && !_canDrop(main, _desktop, _cursor)) _outside = true;
        _desktop = null;
        Cancel();
        var model = (MainViewModel)main.DataContext!;
        if (_outside)
        {
            var old = kind is { } k ? model.Meter(k).Desktop : model.Music.Desktop;
            main.Desktops.Save(kind, new(_target.X, _target.Y, old?.Pinned ?? true));
            return true;
        }
        if (!desktop) return false;
        var room = WidgetLayout.Room(main.FloatingLayer.Bounds.Size, size);
        WidgetDefinition.All.Single(w => w.Kind == kind).Save(model, WidgetLayout.Relative(room, _local));
        return true;
    }

    private void ClearGrid()
    {
        if (_gridHost != null) _gridHost.DragGrid.IsVisible = false;
        _gridHost = null;
        _grid?.Close();
        _grid = null;
    }

    internal void Cancel()
    {
        ClearGrid();
        _desktop?.RestorePosition();
        _desktop = null;
        if (_source != null)
        {
            if (_source.Effect == _blur) _source.Effect = null;
            if (_preview != null) _source.Opacity = 1;
        }
        _source = null;
        _preview?.Close();
        _preview = null;

    }
}
