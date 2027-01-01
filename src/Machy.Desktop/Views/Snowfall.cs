using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Machy.Desktop.Views;

// One drawing layer for the whole window. Soft edges come from a reusable radial
// falloff, so neither the page nor individual flakes need a blur pass.
public sealed class Snowfall : Control
{
    private readonly record struct Flake(double X, double Y, double Phase, double Speed, double Radius);
    private static readonly Lazy<Flake[]> Field = new(() =>
    {
        var random = new Random(1221);
        return Enumerable.Range(0, 144).Select(i =>
        {
            double depth = i % 3;
            return new Flake(random.NextDouble(), random.NextDouble(), random.NextDouble() * Math.Tau,
                9 + depth * 10 + random.NextDouble() * 8, (1 + depth * .65) * (.75 + random.NextDouble() * .6));
        }).ToArray();
    });

    private Color _tint;
    private IPen? _crystal;
    private IBrush[] _layers = [];
    private TimeSpan? _last;
    private bool _pending;
    private readonly Action<TimeSpan> _frame;
    internal bool Moving { get; private set; }
    internal double Seconds { get; private set; }

    public Snowfall() => _frame = Tick;

    internal void SetTint(Color color)
    {
        if (_tint == color) return;
        _tint = color;
        Color Alpha(byte a) => Color.FromArgb(a, color.R, color.G, color.B);
        _crystal = new Pen(new SolidColorBrush(Alpha(80)), 1.35, lineCap: PenLineCap.Round);
        _layers =
        [
            new SolidColorBrush(Alpha(46)),
            new SolidColorBrush(Alpha(96)),
            new RadialGradientBrush
            {
                GradientStops = [new(Alpha(98), 0), new(Alpha(62), .36), new(Alpha(0), 1)]
            }
        ];
        InvalidateVisual();
    }

    internal void SetMotion(bool moving)
    {
        if (Moving == moving) return;
        Moving = moving;
        _last = null;
        if (moving) InvalidateVisual();
    }

    private void Tick(TimeSpan now)
    {
        _pending = false;
        if (!Moving || !IsEffectivelyVisible) return;
        if (_last is { } last) Seconds += Math.Clamp((now - last).TotalSeconds, 0, .1);
        _last = now;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_layers.Length == 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var field = Field.Value;
        int count = Math.Clamp((int)(Bounds.Width * Bounds.Height / 10500), 36, field.Length);
        double height = Bounds.Height + 16;
        double wind = 14 * Math.Sin(Seconds * .32);
        for (int i = 0; i < count; i++)
        {
            var f = field[i];
            int layer = i % 3;
            double y = (f.Y * height + Seconds * f.Speed) % height - 8;
            double x = f.X * Bounds.Width + wind + (8 + layer * 5) * Math.Sin(f.Phase + Seconds * f.Speed * .02);
            if (i % 15 == 1)
            {
                double r = f.Radius * 3;
                context.DrawLine(_crystal!, new(x, y - r), new(x, y + r));
                context.DrawLine(_crystal!, new(x - .866 * r, y - r / 2), new(x + .866 * r, y + r / 2));
                context.DrawLine(_crystal!, new(x - .866 * r, y + r / 2), new(x + .866 * r, y - r / 2));
                continue;
            }
            double radius = layer == 2 ? f.Radius * 2 : f.Radius;
            context.DrawEllipse(_layers[layer], null, new Point(x, y), radius, radius);
        }
        if (Moving && !_pending && TopLevel.GetTopLevel(this) is { } host)
        {
            _pending = true;
            host.RequestAnimationFrame(_frame);
        }
    }
}
