using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Lumio.Core;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

// The card stays put under the pointer. Its backdrop and sample move at
// different depths, using the existing scroll events rather than a timer.
public sealed class WidgetSky : Control
{
    private MainWindow? _window;
    private Border? _card;
    private readonly TranslateTransform _sample = new();
    private double _x, _y, _hoverX, _hoverY;
    private int _motion;
    private Avalonia.Media.Imaging.Bitmap? _paper;
    internal Control? Sample { get; set; }
    internal Avalonia.Media.Imaging.Bitmap? Wallpaper
    {
        get => _paper;
        set { _paper = value; InvalidateVisual(); Sample?.InvalidateVisual(); }
    }
    private long _entered;
    private double _startX, _startY, _targetX, _targetY;
    private LinearGradientBrush? _sky, _ridge, _near;
    private static readonly StyledProperty<Color> AccentProperty =
        AvaloniaProperty.Register<WidgetSky, Color>("Accent", Colors.SlateGray);

    public WidgetSky()
    {
        Bind(AccentProperty, this.GetResourceObservable("SystemAccentColor"));
        PropertyChanged += (_, e) =>
        {
            if (e.Property == AccentProperty || e.Property == DataContextProperty) Palette();
        };
        Palette();
        AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not MainWindow w || Parent is not Grid grid ||
                grid.Parent is not Border card) return;
            _window = w;
            _card = card;
            grid.Children.OfType<Viewbox>().Single().RenderTransform = _sample;
            card.PointerEntered += Enter;
            card.PointerMoved += Move;
            card.PointerExited += Reset;
            w.Scroll.ScrollChanged += Scroll;
            w.DataContextChanged += Reset;
            if (w.DataContext is MainViewModel model) model.PropertyChanged += Motion;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_window == null || _card == null) return;
            _card.PointerEntered -= Enter;
            _card.PointerMoved -= Move;
            _card.PointerExited -= Reset;
            _window.Scroll.ScrollChanged -= Scroll;
            _window.DataContextChanged -= Reset;
            if (_window.DataContext is MainViewModel model) model.PropertyChanged -= Motion;
            _motion++;
            _window = null;
            _card = null;
        };
    }

    private void Motion(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ReducedMotion)) Reset(null, EventArgs.Empty);
    }

    private void Scroll(object? sender, ScrollChangedEventArgs e) => Shift(_hoverX, _hoverY);
    private void Reset(object? sender, EventArgs e)
    {
        _entered = 0;
        int generation = ++_motion;
        if (_window?.DataContext is not MainViewModel { ReducedMotion: false }) { Shift(0, 0); return; }
        double x = _hoverX, y = _hoverY;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        _window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (_window == null || _motion != generation) return;
            var t = Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 320);
            double rest = Math.Pow(1 - t, 3);
            Shift(x * rest, y * rest);
            if (t < 1) _window.RequestAnimationFrame(Frame);
        }
    }
    private void Enter(object? sender, PointerEventArgs e)
    {
        if (_window?.DataContext is not MainViewModel { ReducedMotion: false }) return;
        int generation = ++_motion;
        _entered = System.Diagnostics.Stopwatch.GetTimestamp();
        (_startX, _startY) = (_hoverX, _hoverY);
        Move(sender, e);
        _window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (_window == null || _motion != generation || _entered == 0) return;
            Interpolate();
            if (_entered != 0) _window.RequestAnimationFrame(Frame);
        }
    }

    private void Interpolate()
    {
        double t = _entered == 0 ? 1 : Math.Min(1,
            System.Diagnostics.Stopwatch.GetElapsedTime(_entered).TotalMilliseconds / 320);
        double rest = Math.Pow(1 - t, 3);
        Shift(_targetX + (_startX - _targetX) * rest, _targetY + (_startY - _targetY) * rest);
        if (t == 1) _entered = 0;
    }

    private void Move(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        _targetX = Math.Clamp(p.X / Math.Max(1, Bounds.Width) - .5, -.5, .5);
        _targetY = Math.Clamp(p.Y / Math.Max(1, Bounds.Height) - .5, -.5, .5);
        Interpolate();
    }

    private void Shift(double x, double y)
    {
        if (_window?.DataContext is MainViewModel { ReducedMotion: true }) x = y = 0;
        (_hoverX, _hoverY) = (x,y);
        if (_window?.DataContext is MainViewModel { ReducedMotion: false }) y += Math.Clamp((_window?.Scroll.Offset.Y ?? 0) / 600, 0, 1);
        if (_x == x && _y == y) return;
        (_x, _y) = (x, y);
        _sample.X = 9 * x;
        _sample.Y = 6 * y;
        Sample?.InvalidateVisual();
        InvalidateVisual();
    }

    private void Palette()
    {
        var accent = GetValue(AccentProperty);
        Color Tone(double ratio)
        {
            byte Mix(byte value) => (byte)Math.Round(value * (1 - Math.Abs(ratio)) + 255 * Math.Max(0,ratio));
            return Color.FromRgb(Mix(accent.R), Mix(accent.G), Mix(accent.B));
        }
        LinearGradientBrush Gradient(double from, double to) => new()
        {
            StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight,
            GradientStops = [new(Tone(from), 0), new(Tone(to), 1)]
        };
        double depth = (DataContext as WidgetDefinition)?.Kind switch
        {
            MeterKind.Performance => .2, MeterKind.Keystrokes => .32, MeterKind.Mouse => .44, _ => .08
        };
        _sky = Gradient(-.76, .38 + depth);
        _ridge = Gradient(.55, -.1 - depth);
        _near = Gradient(-.06, -.5 - depth);
        Sample?.InvalidateVisual();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (Wallpaper is { } paper)
        {
            double scale = Math.Max((w + 28) / paper.Size.Width, (h + 48) / paper.Size.Height);
            var size = paper.Size * scale;
            context.DrawImage(paper, new Rect((w - size.Width) / 2 - 17 * _x, (h - size.Height) / 2 - 14 * _y, size.Width, size.Height));
            return;
        }
        context.FillRectangle(_sky!, new Rect(Bounds.Size));
        void Wave(double depth, IBrush? fill)
        {
            double dx = _x * depth, dy = _y * depth;
            double level = h * .46 + depth * 2.3 - dy;
            var path = new StreamGeometry();
            using (var p = path.Open())
            {
                p.BeginFigure(new(0,level + 22),true);
                p.CubicBezierTo(new(.44*w - dx, level + 93), new(.58*w - dx, level - 158), new(w,level - 76));
                p.LineTo(new(w,h));
                p.LineTo(new(0,h));
                p.EndFigure(true);
            }
            context.DrawGeometry(fill,null,path);
        }
        Wave(8,_ridge);
        Wave(25,_near);
    }
}
