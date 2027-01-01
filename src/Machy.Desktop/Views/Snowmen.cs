using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Machy.Desktop.Views;

// Two real buttons with stationary hit areas. The illustration moves independently
// so a hop or a flying snowball can never take focus or intercept a click.
public sealed class Snowmen : Control
{
    public static readonly StyledProperty<IBrush> AccentProperty =
        AvaloniaProperty.Register<Snowmen, IBrush>(nameof(Accent), Brushes.White);
    public IBrush Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    static Snowmen() => AffectsRender<Snowmen>(AccentProperty);

    private readonly Button _cat, _pom;
    private bool _motion, _pending;
    private long _start, _lastTick;
    private double _catLift, _pomLift;
    private readonly Action<TimeSpan> _tick;
    private double _elapsed = 1;
    internal bool InFlight => _elapsed < 1;
    internal Button? Thrower { get; private set; }

    public Snowmen()
    {
        _tick = Tick;
        _cat = AddPlayer("Throw a snowball with the cat-hat snowman");
        _pom = AddPlayer("Throw a snowball with the pom-pom snowman");
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _cat.Measure(availableSize);
        _pom.Measure(availableSize);
        return new Size(200, 116);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _cat.Arrange(new Rect(new Point(6, 14), _cat.DesiredSize));
        _pom.Arrange(new Rect(new Point(114, 14), _pom.DesiredSize));
        return finalSize;
    }

    private Button AddPlayer(string label)
    {
        var player = new Button { Width = 80, Height = 96, Classes = { "snowman" } };
        AutomationProperties.SetName(player, label);
        LogicalChildren.Add(player);
        VisualChildren.Add(player);
        player.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsPointerOverProperty || e.Property == IsFocusedProperty)
            {
                if (_motion) QueueFrame();
                else InvalidateVisual();
            }
            if (e.Property == Button.IsPressedProperty) InvalidateVisual();
        };
        player.Click += (_, _) =>
        {
            Thrower = player;
            _start = Stopwatch.GetTimestamp();
            _elapsed = _motion ? 0 : 1;
            InvalidateVisual();
            QueueFrame();
        };
        return player;
    }

    internal void SetMotion(bool enabled)
    {
        if (_motion == enabled) return;
        _motion = enabled;
        if (!enabled) _elapsed = 1;
        _catLift = Ready(_cat);
        _pomLift = Ready(_pom);
        InvalidateVisual();
    }

    private static double Ready(Button player) => player.IsPointerOver || player.IsFocused ? 1 : 0;

    private void QueueFrame()
    {
        if (!_motion || _pending || TopLevel.GetTopLevel(this) is not { } window) return;
        _lastTick = Stopwatch.GetTimestamp();
        _pending = true;
        window.RequestAnimationFrame(_tick);
    }

    private void Tick(TimeSpan _)
    {
        _pending = false;
        if (!_motion) return;
        bool visible = IsEffectivelyVisible && IsEnabled;
        double decay = visible ? Math.Exp(-26 * Stopwatch.GetElapsedTime(_lastTick).TotalSeconds) : 0;
        double Approach(double value, double target) =>
            Math.Abs(value - target) < .01 ? target : target + (value - target) * decay;
        _catLift = Approach(_catLift, Ready(_cat));
        _pomLift = Approach(_pomLift, Ready(_pom));
        if (InFlight) _elapsed = visible ? Math.Min(1, Stopwatch.GetElapsedTime(_start).TotalSeconds) : 1;
        InvalidateVisual();
        if (InFlight || _catLift != Ready(_cat) || _pomLift != Ready(_pom)) QueueFrame();
    }

    private static readonly IBrush Ink = Brush.Parse("#142042"), Ice = Brush.Parse("#C9E7FA"),
        Blush = Brush.Parse("#FFB8AC"), Carrot = Brush.Parse("#FF9354"), Shadow = Brush.Parse("#36142042");
    private static readonly Pen Outline = new(Ink, 2.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Geometry CatHat = Geometry.Parse(
        "M-24 -59 Q-28 -92 -20 -88 L-8 -78 Q0 -80 8 -78 L20 -88 Q28 -92 24 -59Z");
    private static readonly Geometry Cap = Geometry.Parse("M-23 -59 C-25 -89 21 -93 23 -59Z");
    private static readonly Geometry Brim = Geometry.Parse(
        "M-24 -66 Q0 -72 24 -66 Q30 -61 24 -56 Q0 -62 -24 -56 Q-30 -61 -24 -66Z");
    private static readonly Geometry Scarf = Geometry.Parse(
        "M-17 -39 Q-34 -38 -34 -18 Q-20 -18 -14 -32Z M-20 -42 Q2 -36 19 -42 Q26 -36 19 -31 Q0 -25 -20 -31 Q-27 -37 -20 -42Z");
    private static readonly Geometry Smile = Geometry.Parse("M-11 -49 Q-8 -55 -5 -49 M8 -49 Q11 -55 14 -49");
    private static readonly Geometry Nose = Geometry.Parse("M1 -48 Q-2 -44 2 -43 L12 -45Z");
    private static readonly Geometry Powder = Geometry.Parse(
        "M-19 -73 Q-21 -81 -11 -82 C-10 -94 11 -92 12 -82 Q23 -80 19 -73 Q14 -70 9 -74 Q4 -66 -4 -74 Q-14 -69 -19 -73Z");

    public override void Render(DrawingContext c)
    {
        base.Render(c);
        DrawPlayer(c, _cat, 46, 1);
        DrawPlayer(c, _pom, 154, -1);
        if (Thrower == null) return;

        // Release after the wind-up, arc to the other hat, then scatter powder.
        double t = (_elapsed - .16) / .42;
        if (t is >= 0 and < 1)
        {
            double x = 80 + 74 * t;
            double y = 60 - 35 * t - 116 * t * (1 - t);
            c.DrawEllipse(Brushes.White, Outline, new(Thrower == _cat ? x : 200 - x, y), 7, 7);
        }
        double burst = (_elapsed - .58) / .38;
        if (burst is >= 0 and < 1)
        {
            double x = Thrower == _cat ? 154 : 46;
            for (int i = -3; i <= 3; i++)
            {
                double r = (3 + (i & 1)) * (1 - burst);
                c.DrawEllipse(Brushes.White, null, new(x + i * (5 + 11 * burst),
                    28 - (84 - i * i * 7) * burst + 105 * burst * burst), r, r);
            }
        }
    }

    private void DrawPlayer(DrawingContext c, Button player, double x, int side)
    {
        bool cat = player == _cat;
        double ready = _motion ? (cat ? _catLift : _pomLift) : Ready(player);
        bool throwing = player == Thrower;
        bool hit = Thrower != null && !throwing && _elapsed >= .58;
        double windup = throwing ? Pulse(0, .16) : 0;
        double hop = throwing ? Pulse(.12, .35) : Pulse(.58, .32);
        double squash = windup + (hit ? Pulse(.80, .16) : 0);
        double lean = _motion ? ready * .07 - .18 * windup + (throwing ? .18 : -.22) * hop : 0;
        if (_motion && player.IsPressed) squash += .8;
        c.DrawEllipse(Shadow, null, new(x, 107), 38 - 6 * hop, 6);
        using var pose = c.PushTransform(Matrix.CreateScale(side * (1 + .06 * squash), 1 - .1 * squash)
            * Matrix.CreateRotation(lean) * Matrix.CreateTranslation(x, 106 - 9 * hop));
        c.DrawEllipse(Brushes.White, Outline, new(0, -21), 28, 23);
        c.DrawEllipse(Ice, null, new(0, -5), 15, 4);
        c.DrawEllipse(Ink, null, new(2, -21), 2.6, 2.6);
        c.DrawEllipse(Ink, null, new(2, -12), 2.3, 2.3);
        c.DrawEllipse(Brushes.White, Outline, new(0, -51), 25, 21);
        c.DrawGeometry(Accent, Outline, Scarf);
        c.DrawGeometry(Accent, Outline, cat ? CatHat : Cap);
        if (!cat) c.DrawEllipse(Brushes.White, Outline, new(-4, -86), 7, 7);
        c.DrawGeometry(cat ? Ice : Brushes.White, Outline, Brim);
        if (hit) c.DrawGeometry(Brushes.White, Outline, Powder);
        c.DrawEllipse(Blush, null, new(-14, -44), 4, 2.5);
        c.DrawEllipse(Blush, null, new(17, -44), 4, 2.5);
        if (hit || ready > .45 || throwing && InFlight) c.DrawGeometry(null, Outline, Smile);
        else
        {
            c.DrawEllipse(Ink, null, new(-8, -50), 2.4, 3);
            c.DrawEllipse(Ink, null, new(11, -50), 2.4, 3);
        }
        c.DrawGeometry(Carrot, null, Nose);
        c.DrawEllipse(Brushes.White, Outline, new(-25, -23), 7, 8);
        double lift = throwing && InFlight ? 1 - windup * .55 : ready;
        c.DrawLine(Outline, new(23, -24), new(33, -28 - lift * 15));
        c.DrawEllipse(Accent, Outline, new(33, -28 - lift * 15), 7, 8);
        double ball = !InFlight ? ready : throwing && _elapsed < .16 ? 1 : 0;
        if (ball > 0)
            c.DrawEllipse(Brushes.White, Outline, new(34, -41 - lift * 15), 6 * ball, 6 * ball);
    }

    private double Pulse(double start, double duration) =>
        _elapsed > start && _elapsed < start + duration ? Math.Sin(Math.PI * (_elapsed - start) / duration) : 0;
}
