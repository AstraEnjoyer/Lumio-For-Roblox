using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Lumio.Core;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

// Leave pointer capture on the original surface until release. A single snapshot
// crosses the edge, avoiding reparenting or another render of the player per move.
internal sealed class WidgetDrag
{
    private Window? _preview;
    private RenderTargetBitmap? _bitmap;
    private Control? _source;
    private readonly BlurEffect _blur = new();
    private PixelPoint _target;
    private Point _local;
    private bool _outside;
    internal bool Active => _preview != null;


    internal void Move(MainWindow main, Control source, PixelPoint cursor, Point grab, Size size)
    {
        var model = (MainViewModel)main.DataContext!;
        var visible = main.IsVisible && main.WindowState != WindowState.Minimized;
        var point = visible ? main.PointToClient(cursor) : default;
        var distance = visible ? Math.Min(Math.Min(point.X, main.Bounds.Width - point.X),
            Math.Min(point.Y, main.Bounds.Height - point.Y)) : double.NegativeInfinity;
        _outside = distance < 0;
        var fromDesktop = TopLevel.GetTopLevel(source) is WidgetWindow;
        // Keep the player's top-bar hold gesture available inside the launcher.
        bool docking = source is MusicPlayer && !_outside && point.Y <= grab.Y + 80 &&
            point.X > 32 && point.X < main.Bounds.Width - 32;
        bool fits = distance > 32 && point.X >= grab.X && point.Y >= grab.Y &&
            point.X + size.Width - grab.X <= main.Bounds.Width &&
            point.Y + size.Height - grab.Y <= main.Bounds.Height;
        if (!fromDesktop && (docking || fits))
        {
            Cancel();
            return;
        }
        var scale = main.Screens.ScreenFromPoint(cursor)?.Scaling ?? main.RenderScaling;
        _target = new(cursor.X - (int)Math.Round((grab.X + WidgetWindow.Inset) * scale),
            cursor.Y - (int)Math.Round((grab.Y + WidgetWindow.Header) * scale));
        if (!_outside) _local = main.FloatingLayer.PointToClient(cursor) - (Vector)grab;
        if (_preview == null)
        {
            if (source.Bounds.Width == 0) main.UpdateLayout();
            if (source.Bounds.Width == 0) return;
            _source = source;
            _bitmap = new RenderTargetBitmap(PixelSize.FromSize(source.Bounds.Size, scale), new Vector(96 * scale, 96 * scale));
            _bitmap.Render(source);
            _preview = new Window
            {
                SystemDecorations = SystemDecorations.None, Topmost = true, CanResize = false,
                ShowActivated = false, ShowInTaskbar = false, IsHitTestVisible = false,
                Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
                Width = size.Width + 24, Height = size.Height + 24, WindowStartupLocation = WindowStartupLocation.Manual,
                Content = new Image { Source = _bitmap, Stretch = Stretch.Fill, Margin = new(12) }
            };
            source.Opacity = 0;
        }
        var amount = model.ReducedMotion ? 0 : Math.Max(0, 1 - Math.Abs(distance) / 32);
        amount *= amount * (3 - 2 * amount);
        _blur.Radius = amount * 9;
        var image = (Image)_preview.Content!;
        image.Effect = amount > 0 ? _blur : null;
        image.Opacity = 1 - amount * .8;
        _preview.Position = new(_target.X, _target.Y + (int)Math.Round((WidgetWindow.Header - 12) * scale));
        if (!_preview.IsVisible) _preview.Show();
    }

    internal bool Drop(MainWindow main, MeterKind? kind, Size size)
    {
        if (_source == null) return false;
        bool desktop = TopLevel.GetTopLevel(_source) is WidgetWindow;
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

    internal void Cancel()
    {
        if (_source != null) _source.Opacity = 1;
        _source = null;
        _preview?.Close();
        _preview = null;
        _bitmap?.Dispose();
        _bitmap = null;
    }
}
