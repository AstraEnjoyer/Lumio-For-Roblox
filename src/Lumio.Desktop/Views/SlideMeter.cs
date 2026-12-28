using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Lumio.Desktop.Views;

/// <summary>The active dot stretches into an eight-second progress track.</summary>
public sealed class SlideMeter : TemplatedControl
{
    public static readonly StyledProperty<(int Count, int Index)> PositionProperty =
        AvaloniaProperty.Register<SlideMeter, (int, int)>(nameof(Position));

    public (int Count, int Index) Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PositionProperty) Show(Position.Count, Position.Index, 1);
    }

    private int _count, _index;
    private double _progress;
    static SlideMeter() => AffectsRender<SlideMeter>(ForegroundProperty);

    internal void Show(int count, int index, double progress)
    {
        if (_count == count && _index == index && _progress == progress) return;
        if (_count != count) Width = Math.Max(0, count * 13 + 15);
        (_count, _index, _progress) = (count, index, progress);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double x = 0;
        for (int i = 0; i < _count; i++)
        {
            double width = i == _index ? 28 : 7;
            var rect = new Rect(x, 0, width, 7);
            using (context.PushOpacity(.64)) context.DrawRectangle(Foreground, null, rect, 3.5, 3.5);
            if (i == _index)
                context.DrawRectangle(Foreground, null, new Rect(x, 0, 7 + 21 * _progress, 7), 3.5, 3.5);
            x += width + 6;
        }
    }
}
