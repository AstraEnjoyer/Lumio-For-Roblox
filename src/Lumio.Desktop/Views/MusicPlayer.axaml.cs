using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Lumio.Core;
using Lumio.Desktop.Services;

namespace Lumio.Desktop.Views;

public partial class MusicPlayer : UserControl
{
    private readonly ScaleTransform _scale = new();
    private readonly RotateTransform _spin = new();
    private readonly TranslateTransform _scroll = new();
    private readonly DispatcherTimer _progress = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private MusicOptions? _options;
    private Playback? _track;
    private bool _reduced, _expanded, _pending, _moving;
    private double _open, _start, _offset, _overflow;
    private long _spring, _last;
    private Point? _press;
    private Point _origin;
    internal event Action<double, double>? Moved;
    internal event Action<MediaAction, double>? Command;
    internal bool Expanded => _expanded;

    public MusicPlayer()
    {
        InitializeComponent();
        RenderTransform = _scale;
        Cover.RenderTransform = _spin;
        Title.RenderTransform = BlurredTitle.RenderTransform = _scroll;
        Seek.Seek += fraction => Command?.Invoke(MediaAction.Seek, fraction * (_track?.Duration ?? 0));
        _progress.Tick += (_, _) => Progress();
        DetachedFromVisualTree += (_, _) => _progress.Stop();
        Shell.PointerPressed += Press;
        Shell.PointerMoved += Drag;
        Shell.PointerReleased += Release;
        Shell.PointerCaptureLost += (_, _) => _press = null;
        Title.SizeChanged += (_, _) => MeasureTitle();
        TitlePort.SizeChanged += (_, _) => MeasureTitle();
    }

    internal void Configure(MusicOptions options, bool reduced)
    {
        if (_options?.Expanded != options.Expanded) _expanded = options.Expanded;
        _options = options;
        _reduced = reduced;
        if (reduced || !options.Spin) _spin.Angle = 0;
        Wash.Opacity = options.Tint / 100d;
        Settle();
        Visibility();
    }

    internal void Update(Playback? state, MediaArt? art)
    {
        if (_track?.Title != state?.Title || _track?.Artist != state?.Artist)
        {
            _offset = _scroll.X = _spin.Angle = 0;
            Title.Text = BlurredTitle.Text = state?.Title;
            Artist.Text = state?.Artist;
            ToolTip.SetTip(this, state?.Title);
        }
        _track = state;
        Cover.Source = art?.Cover;
        Wash.Source = art?.Frost;
        Fallback.IsVisible = art == null;
        Spindle.IsVisible = art != null;
        if (state != null)
        {
            Previous.IsEnabled = state.Previous;
            Next.IsEnabled = state.Next;
            PlayPause.IsEnabled = state.Toggle;
            Seek.IsEnabled = state.Seek;
            Seek.Opacity = state.Seek ? 1 : .55;
            PlayIcon.IsVisible = !state.Playing;
            PauseIcon.IsVisible = state.Playing;
            Length.Text = state.Duration > 0 ? Clock(state.Duration) : "—";
            Progress();
        }
        Visibility();
    }

    private void Visibility()
    {
        IsVisible = _track != null && (_track.Playing || _options?.HidePaused == false);
        if (IsVisible && _track is { Playing: true, Duration: > 0 }) _progress.Start();
        else _progress.Stop();
        if (!IsVisible)
        {
            _last = 0;
            if (_spring != 0) Settle();
        }
        else Animate();
    }

    private static string Clock(double seconds) => TimeSpan.FromSeconds(seconds)
        .ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");

    private void Progress()
    {
        if (_track == null) return;
        var seconds = _track.At(DateTimeOffset.UtcNow);
        Seek.Show(_track.Duration > 0 ? seconds / _track.Duration : 0);
        if (_expanded) Elapsed.Text = Clock(Seek.Fraction * _track.Duration);
    }

    private void Transport(object? sender, RoutedEventArgs e) =>
        Command?.Invoke(sender == Previous ? MediaAction.Previous : sender == Next ? MediaAction.Next : MediaAction.Toggle, 0);

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Parent is not Canvas layer) return;
        var point = e.GetPosition(Face);
        if (Previous.Bounds.Contains(point) || Next.Bounds.Contains(point) ||
            PlayPause.Bounds.Contains(point) || Seek.Bounds.Contains(point)) return;
        _moving = false;
        _press = e.GetPosition(layer);
        _origin = new(Canvas.GetLeft(this), Canvas.GetTop(this));
        e.Pointer.Capture(Shell);
        e.Handled = true;
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        if (_press is not { } start || Parent is not Canvas layer) return;
        var delta = e.GetPosition(layer) - start;
        if (!_moving && Math.Abs(delta.X) + Math.Abs(delta.Y) < 5) return;
        if (_spring != 0) Settle();
        _moving = true;
        if (_options!.Locked) return;
        var room = Room(layer);
        Canvas.SetLeft(this, Math.Clamp(_origin.X + delta.X, room.X, room.Right));
        Canvas.SetTop(this, Math.Clamp(_origin.Y + delta.Y, room.Y, room.Bottom));
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (_press == null || Parent is not Canvas layer) return;
        _press = null;
        e.Pointer.Capture(null);
        e.Handled = true;
        if (_moving)
        {
            if (_options!.Locked) return;
            var room = Room(layer);
            Moved?.Invoke((Canvas.GetLeft(this) - room.X) / room.Width, (Canvas.GetTop(this) - room.Y) / room.Height);
            return;
        }
        _expanded = !_expanded;
        _start = _open;
        _spring = Stopwatch.GetTimestamp();
        Progress();
        if (_reduced) Settle();
        else Animate();
    }

    // Store a fraction of available travel so resize, scaling and expansion keep the same edge affinity.
    private Rect Room(Canvas layer) => new(8, 8, Math.Max(1, layer.Bounds.Width - Width * _scale.ScaleX - 16),
        Math.Max(1, layer.Bounds.Height - Height * _scale.ScaleY - 16));

    internal void Place()
    {
        if (_options == null || Parent is not Canvas layer) return;
        _scale.ScaleX = _scale.ScaleY = Math.Min(_options.Size / 100d,
            Math.Max(.1, Math.Min((layer.Bounds.Width - 16) / 366, (layer.Bounds.Height - 16) / 464)));
        var room = Room(layer);
        Canvas.SetLeft(this, room.X + room.Width * _options.X);
        Canvas.SetTop(this, room.Y + room.Height * _options.Y);
    }

    private bool Spin => _options?.Spin == true && _track?.Playing == true && !_expanded && Cover.Source != null;
    private void Animate()
    {
        if (!IsVisible || _pending || _reduced || (_spring == 0 && !Spin && _overflow == 0)) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        _pending = true;
        top.RequestAnimationFrame(Frame);
    }

    private void Frame(TimeSpan _)
    {
        _pending = false;
        if (!IsVisible || _reduced) return;
        long now = Stopwatch.GetTimestamp();
        var dt = Math.Min(.05, Stopwatch.GetElapsedTime(_last, now).TotalSeconds);
        _last = now;
        if (_spring != 0)
        {
            var t = Stopwatch.GetElapsedTime(_spring, now).TotalSeconds;
            if (t > .62) Settle();
            else
            {
                var f = 1 - Math.Exp(-11 * t) * (Math.Cos(15 * t) + 11d / 15 * Math.Sin(15 * t));
                _open = _start + ((_expanded ? 1 : 0) - _start) * f;
                LayoutPlayer();
            }
        }
        if (Spin) _spin.Angle = (_spin.Angle + dt * 18) % 360;
        if (_overflow > 0 && _spring == 0)
        {
            // Pause with the first and last letters inside the clear part of the mask.
            double edge = TitlePort.Width * .105;
            double distance = _overflow + 2 * edge;
            double travel = distance + 32;
            _offset = (_offset + dt * 30) % (2 * travel);
            _scroll.X = edge - Math.Clamp(travel - Math.Abs(_offset - travel) - 16, 0, distance);
        }
        Animate();
    }

    private void Settle()
    {
        _spring = 0;
        _open = _expanded ? 1 : 0;
        LayoutPlayer();
        MeasureTitle();
    }

    private void MeasureTitle()
    {
        if (_options == null) return;
        _offset = _scroll.X = 0;
        bool marquee = !_reduced && _options.Marquee;
        Title.MaxWidth = marquee ? double.PositiveInfinity : TitlePort.Width;
        Title.TextTrimming = marquee ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        _overflow = marquee ? Math.Max(0, Title.Bounds.Width - TitlePort.Width) : 0;
        if (_overflow > 0) _scroll.X = TitlePort.Width * .105;
        Soft.IsVisible = _overflow > 0;
        Sharp.OpacityMask = Soft.IsVisible ? ClearCentre : null;
        Soft.OpacityMask = SoftEdges;
        Animate();
    }

    private static readonly IBrush ClearCentre = Mask(false), SoftEdges = Mask(true);
    private static IBrush Mask(bool edges)
    {
        var brush = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
        foreach (var x in new[] { 0d, .045, .105, .895, .955, 1 })
        {
            bool show = edges ? x is .045 or .955 : x is .105 or .895;
            brush.GradientStops.Add(new GradientStop(show ? Colors.White : Colors.Transparent, x));
        }
        return brush;
    }

    private static void Box(Control item, double x, double y, double width, double height)
    {
        Canvas.SetLeft(item, x);
        Canvas.SetTop(item, y);
        item.Width = width;
        item.Height = height;
    }

    private void LayoutPlayer()
    {
        double t = Math.Clamp(_open, 0, 1);
        double Mix(double a, double b) => a + (b - a) * t;
        Width = Mix(366, 320);
        Height = Mix(84, 464);
        Glass.Radius = Mix(42, 44);
        Shadow.CornerRadius = Rim.CornerRadius = Shell.CornerRadius = new(Glass.Radius);
        Shade.Opacity = t;
        double side = Mix(60, 276);
        Box(Sleeve, Mix(12, 22), Mix(12, 22), side, side);
        Sleeve.Clip = Superellipse(side, t);
        Cover.RenderTransform = t == 0 ? _spin : null;
        Fallback.Width = Fallback.Height = side * .46;
        Groove.Opacity = Spindle.Opacity = 1 - t;
        Box(TitlePort, Mix(84, 26), Mix(12, 312), Mix(148, 268), Mix(23, 31));
        Title.FontSize = BlurredTitle.FontSize = Mix(15, 22);
        Box(Artist, Mix(84, 26), Mix(34, 343), Mix(148, 268), Mix(19, 25));
        Artist.FontSize = Mix(12, 15);
        double button = Mix(34, 44), play = Mix(38, 52);
        Box(Previous, Mix(236, 64), Mix(17, 399), button, button);
        Box(PlayPause, Mix(273, 134), Mix(15, 395), play, play);
        Box(Next, Mix(314, 212), Mix(17, 399), button, button);
        BackIcon.Width = NextIcon.Width = BackIcon.Height = NextIcon.Height = Mix(15, 21);
        PlayIcon.Width = PauseIcon.Width = PlayIcon.Height = PauseIcon.Height = Mix(16, 22);
        Box(Seek, Mix(80, 22), Mix(52, 365), Mix(252, 276), Mix(20, 26));
        Elapsed.Opacity = Length.Opacity = t;
        Box(Elapsed, 26, 389, 58, 18);
        Box(Length, 237, 389, 57, 18);
        Place();
        // Let the spring overshoot without making the collapsed layout smaller than its controls.
        var bounce = 1 + Math.Abs(_open - t) * .38;
        Shell.RenderTransform = bounce == 1 ? null : new ScaleTransform(bounce, bounce);
    }

    private static StreamGeometry Superellipse(double side, double t)
    {
        var path = new StreamGeometry();
        using var ctx = path.Open();
        double r = side / 2;
        double Curve(double v) => r * (1 + Math.CopySign(Math.Pow(Math.Abs(v), 1 / (1 + 5 * t)), v));
        ctx.BeginFigure(new Point(side, r), true);
        for (int i = 1; i < 128; i++)
        {
            double a = i * Math.Tau / 128;
            ctx.LineTo(new Point(Curve(Math.Cos(a)), Curve(Math.Sin(a))));
        }
        ctx.EndFigure(true);
        return path;
    }
}
