using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Lumio.Desktop.Views;

public sealed class MusicGlass : Control
{
    internal double Radius { get; set; }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        if (area.Width <= 0 || area.Height <= 0) return;
        context.Custom(new RailGlass.Frost(area, Radius));
        context.DrawRectangle(Tint, null, area, Radius, Radius);
    }
    private static readonly IBrush Tint = Brush.Parse("#8C29283A");
}

public sealed class MusicSeek : Control
{
    private static readonly IBrush Track = Brush.Parse("#58FFFFFF");
    static MusicSeek() => AffectsRender<MusicSeek>(IsPointerOverProperty, IsFocusedProperty, IsEnabledProperty);
    private bool _dragging;
    private double _fraction;
    internal double Fraction => _fraction;
    internal event Action<double>? Seek;
    internal event Action<double>? PreviewChanged;

    internal void Show(double fraction)
    {
        if (_dragging || fraction == _fraction) return;
        _fraction = fraction;
        InvalidateVisual();
    }

    private void Preview(PointerEventArgs e)
    {
        _fraction = Math.Clamp((e.GetPosition(this).X - 4) / Math.Max(1, Bounds.Width - 8), 0, 1);
        PreviewChanged?.Invoke(_fraction);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = true;
        e.Pointer.Capture(this);
        Preview(e);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_dragging) Preview(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!_dragging) return;
        Preview(e);
        e.Pointer.Capture(null);
        Seek?.Invoke(_fraction);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _dragging = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right)) return;
        Show(Math.Clamp(_fraction + (e.Key == Key.Left ? -.05 : .05), 0, 1));
        PreviewChanged?.Invoke(_fraction);
        Seek?.Invoke(_fraction);
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        double width = Math.Max(0, Bounds.Width - 8), y = Bounds.Height / 2;
        double h = Bounds.Height < 24 ? 4 : 6;
        if (IsEnabled && (_dragging || IsPointerOver || IsFocused)) h += _dragging ? 4 : 2;
        context.DrawRectangle(Track, null, new Rect(4, y - h / 2, width, h), h, h);
        if (_fraction > 0)
            context.DrawRectangle(Brushes.White, null, new Rect(4, y - h / 2, width * _fraction, h), h, h);
    }
}
