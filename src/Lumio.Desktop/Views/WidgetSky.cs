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
    private double _x, _y;
    private LinearGradientBrush? _sky, _ridge, _near;

    public WidgetSky()
    {
        AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not MainWindow w || Parent is not Grid grid ||
                grid.Parent is not Border card) return;
            _window = w;
            _card = card;
            grid.Children.OfType<Viewbox>().Single().RenderTransform = _sample;
            card.PointerMoved += Move;
            card.PointerExited += Reset;
            w.Scroll.ScrollChanged += Scroll;
            w.DataContextChanged += Reset;
            if (w.DataContext is MainViewModel model) model.PropertyChanged += Motion;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_window == null || _card == null) return;
            _card.PointerMoved -= Move;
            _card.PointerExited -= Reset;
            _window.Scroll.ScrollChanged -= Scroll;
            _window.DataContextChanged -= Reset;
            if (_window.DataContext is MainViewModel model) model.PropertyChanged -= Motion;
            _window = null;
            _card = null;
        };
    }

    private void Motion(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ReducedMotion)) Reset(null, EventArgs.Empty);
    }

    private void Scroll(object? sender, ScrollChangedEventArgs e) => Shift(0, 0);
    private void Reset(object? sender, EventArgs e) => Shift(0, 0);
    private void Move(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        Shift(Math.Clamp(p.X / Math.Max(1, Bounds.Width) - .5, -.5, .5),
            Math.Clamp(p.Y / Math.Max(1, Bounds.Height) - .5, -.5, .5));
    }

    private void Shift(double x, double y)
    {
        if (_window?.DataContext is MainViewModel { ReducedMotion: true }) x = y = 0;
        else y += Math.Clamp((_window?.Scroll.Offset.Y ?? 0) / 600, 0, 1);
        if (_x == x && _y == y) return;
        (_x, _y) = (x, y);
        _sample.X = 9 * x;
        _sample.Y = 6 * y;
        InvalidateVisual();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        static LinearGradientBrush Gradient(string from, string to) => new()
        {
            StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight,
            GradientStops = [new(Color.Parse(from), 0), new(Color.Parse(to), 1)]
        };
        var (a,b,d,f) = (DataContext as WidgetDefinition)?.Kind switch
        {
            MeterKind.Performance => ("#113961","#67DCCA","#087C93","#183D63"),
            MeterKind.Keystrokes => ("#40317E","#E3BEFF","#8269DA","#45348F"),
            MeterKind.Mouse => ("#06576F","#9DDEFF","#378ED9","#214F9F"),
            _ => ("#582F69","#FFBD8F","#DB6691","#813B83")
        };
        _sky = Gradient(a,b);
        _ridge = Gradient(b,d);
        _near = Gradient(d,f);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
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
