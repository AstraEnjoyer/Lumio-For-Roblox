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
    private readonly Marquee _title, _artist;
    private MusicSkip? _rolling;
    private readonly ScaleTransform _play = new(), _pause = new(), _shrink = new();
    private readonly BlurEffect _blur = new();
    private long _exit, _skip, _toggle;
    private double _pauseStart;
    private Action? _dismissed;
    internal bool Dismissing => _exit != 0;
    private readonly DispatcherTimer _progress = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private MusicOptions? _options;
    private Playback? _track;
    private bool _reduced, _expanded, _pending, _moving;
    private double _open, _start;
    private long _spring, _last;
    private Point? _press;
    private IPointer? _pointer;
    private Point _origin;
    internal event Action<double, double>? Moved;
    internal event Action<MediaAction, double>? Command;
    internal bool Expanded => _expanded;

    public MusicPlayer()
    {
        InitializeComponent();
        RenderTransform = _scale;
        Cover.RenderTransform = _spin;
        _title = new(TitlePort, Soft, Sharp, Title, BlurredTitle, Animate);
        _artist = new(ArtistPort, ArtistSoft, ArtistSharp, Artist, BlurredArtist, Animate);
        Title.SizeChanged += (_, _) => AlignDock();
        Body.RenderTransform = _shrink;
        BackIcon.RenderTransform = new ScaleTransform(-1, 1);
        PlayIcon.RenderTransform = _play;
        PauseIcon.RenderTransform = _pause;
        Seek.Seek += fraction => Command?.Invoke(MediaAction.Seek, fraction * (_track?.Duration ?? 0));
        _progress.Tick += (_, _) => Progress();
        DetachedFromVisualTree += (_, _) => _progress.Stop();
        Shell.PointerPressed += Press;
        Shell.PointerMoved += Drag;
        Shell.PointerReleased += Release;
        Shell.PointerCaptureLost += (_, _) =>
        {
            _press = null;
            _pointer = null;
            if (!_committed) CancelHold();
        };
    }

    internal void Configure(MusicOptions options, bool reduced)
    {
        if (_options is { } old && _reduced == reduced && (old with { X = options.X, Y = options.Y }) == options)
        {
            _options = options;
            Place();
            return;
        }
        if (!_landing) CancelHold();
        if (_options?.Expanded != options.Expanded) _expanded = options.Expanded;
        _options = options;
        _reduced = reduced;
        if (reduced || !options.Spin) _spin.Angle = 0;
        if (reduced)
        {
            ResetIcons();
            if (Dismissing) _dismissed?.Invoke();
        }
        Wash.Opacity = options.Tint / 100d;
        Settle();
        Visibility();
    }

    internal void Update(Playback? state, MediaArt? art)
    {
        if (Dismissing)
        {
            _exit = 0;
            _dismissed = null;
            Body.Effect = null;
            Body.Opacity = _shrink.ScaleX = _shrink.ScaleY = 1;
        }
        if (_track?.Title != state?.Title || _track?.Artist != state?.Artist)
        {
            _spin.Angle = 0;
            _title.Reset();
            _artist.Reset();
            Title.Text = BlurredTitle.Text = state?.Title;
            Artist.Text = BlurredArtist.Text = state?.Artist;
            ToolTip.SetTip(this, state?.Title);
        }
        if (!_reduced && IsVisible && state != null && _track?.Playing != state.Playing)
        {
            _pauseStart = PauseIcon.Opacity;
            _toggle = Stopwatch.GetTimestamp();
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
            if (_toggle == 0) ShowPause(state.Playing ? 1 : 0);
            Length.Text = state.Duration > 0 ? Clock(state.Duration) : "—";
            Progress();
        }
        Visibility();
    }

    private void Visibility()
    {
        IsVisible = _track != null && (_track.Playing || _options?.HidePaused == false);
        if (Docked) AlignDock();
        if (IsVisible && !Docked && _track is { Playing: true, Duration: > 0 }) _progress.Start();
        else _progress.Stop();
        if (!IsVisible)
        {
            CancelHold();
            _pointer?.Capture(null);
            _last = 0;
            ResetIcons();
            if (_spring != 0) Settle();
        }
        else Animate();
    }

    private static string Clock(double seconds) => TimeSpan.FromSeconds(seconds)
        .ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");

    private void Progress()
    {
        if (_track == null || Docked) return;
        var seconds = _track.At(DateTimeOffset.UtcNow);
        Seek.Show(_track.Duration > 0 ? seconds / _track.Duration : 0);
        if (_expanded) Elapsed.Text = Clock(Seek.Fraction * _track.Duration);
    }

    private void ResetIcons()
    {
        _skip = _toggle = 0;
        _rolling?.Roll(0);
        if (_track != null) ShowPause(_track.Playing ? 1 : 0);
    }

    private void ShowPause(double amount)
    {
        PlayIcon.IsVisible = amount < 1;
        PauseIcon.IsVisible = amount > 0;
        PlayIcon.Opacity = 1 - amount;
        PauseIcon.Opacity = amount;
        _play.ScaleX = _play.ScaleY = 1 - .65 * amount;
        _pause.ScaleX = _pause.ScaleY = .35 + .65 * amount;
    }

    private void Transport(object? sender, RoutedEventArgs e)
    {
        if (!_reduced && sender != PlayPause)
        {
            _rolling?.Roll(0);
            _rolling = sender == Previous ? BackIcon : NextIcon;
            _skip = Stopwatch.GetTimestamp();
            Animate();
        }
        Command?.Invoke(sender == Previous ? MediaAction.Previous : sender == Next ? MediaAction.Next : MediaAction.Toggle, 0);
    }

    internal void Dismiss(Action completed)
    {
        if (_reduced || !IsVisible) { completed(); return; }
        CancelHold();
        _exit = Stopwatch.GetTimestamp();
        _dismissed = completed;
        _blur.Radius = 0;
        Body.Effect = _blur;
        Animate();
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (_committed || Dismissing || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Parent is not Canvas layer) return;
        var point = e.GetPosition(Face);
        if (Previous.Bounds.Contains(point) || Next.Bounds.Contains(point) ||
            PlayPause.Bounds.Contains(point) || (!Docked && Seek.Bounds.Contains(point))) return;
        _moving = false;
        _press = e.GetPosition(layer);
        _origin = new(Canvas.GetLeft(this), Canvas.GetTop(this));
        _pointer = e.Pointer;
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
        if (_committed || Dismissing) return;
        if (Docked)
        {
            if (delta.Y < 16) return;
            DockRequested?.Invoke(false);
            if (Docked) return;
            _origin = new Point(start.X - Width * _scale.ScaleX / 2, start.Y - 32);
        }
        var room = Room(layer);
        Canvas.SetLeft(this, Math.Clamp(_origin.X + delta.X, room.X, room.Right));
        Canvas.SetTop(this, Math.Clamp(_origin.Y + delta.Y, room.Y, room.Bottom));
        CheckHold(layer);
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (_press == null || Parent is not Canvas layer) return;
        _press = null;
        e.Pointer.Capture(null);
        e.Handled = true;
        if (_committed) return;
        CancelHold();
        if (Docked)
        {
            if (!_moving && !_options!.Locked) DockRequested?.Invoke(false);
            return;
        }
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
        if (Docked) { AlignDock(); return; }
        _scale.ScaleX = _scale.ScaleY = Math.Min(_options.Size / 100d,
            Math.Max(.1, Math.Min((layer.Bounds.Width - 16) / 366, (layer.Bounds.Height - 16) / Math.Max(464, Height))));
        var room = Room(layer);
        Canvas.SetLeft(this, room.X + room.Width * _options.X);
        Canvas.SetTop(this, room.Y + room.Height * _options.Y);
    }

    private bool Spin => !Docked && _options?.Spin == true && _track?.Playing == true && !_expanded && Cover.Source != null;
    private void Animate()
    {
        if (!IsVisible || _pending) return;
        bool motion = _spring != 0 || _skip != 0 || _toggle != 0 || Dismissing || Spin || _title.Active || _artist.Active;
        if (_holdStart == 0 && (_reduced || !motion)) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        _pending = true;
        top.RequestAnimationFrame(Frame);
    }

    private void Frame(TimeSpan _)
    {
        _pending = false;
        if (!IsVisible) return;
        long now = Stopwatch.GetTimestamp();
        if (_holdStart != 0) AdvanceHold(HoldClock.GetElapsedTime(_holdStart).TotalSeconds);
        if (_reduced) { Animate(); return; }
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
        if (_spring == 0)
        {
            _title.Advance(dt);
            _artist.Advance(dt);
        }
        if (_skip != 0)
        {
            double t = Math.Min(1, Stopwatch.GetElapsedTime(_skip, now).TotalSeconds / .28);
            _rolling!.Roll(t == 1 ? 0 : t * t * (3 - 2 * t));
            if (t == 1) _skip = 0;
        }
        if (_toggle != 0)
        {
            double t = Math.Min(1, Stopwatch.GetElapsedTime(_toggle, now).TotalSeconds / .2);
            double target = _track!.Playing ? 1 : 0;
            ShowPause(target + (_pauseStart - target) * Math.Pow(1 - t, 3));
            if (t == 1) _toggle = 0;
        }
        if (Dismissing)
        {
            double t = Math.Min(1, Stopwatch.GetElapsedTime(_exit, now).TotalSeconds / .24);
            _shrink.ScaleX = _shrink.ScaleY = 1 - .28 * t * t;
            _blur.Radius = 16 * t * t;
            Body.Opacity = 1 - t * t;
            if (t == 1) _dismissed?.Invoke();
        }
        Animate();
    }

    private void Settle()
    {
        _spring = 0;
        _open = _expanded ? 1 : 0;
        LayoutPlayer();
        _title.Measure(!_reduced && _options!.Marquee);
        _artist.Measure(!Docked && !_reduced && _options!.Marquee);
    }

    private sealed class Marquee
    {
        private readonly TranslateTransform _scroll = new();
        private readonly Grid _port;
        private readonly Canvas _soft, _sharp;
        private readonly TextBlock _label;
        private readonly Action _animate;
        private double _offset, _overflow;
        private bool _enabled;
        internal bool Active => _overflow > 0;

        internal Marquee(Grid port, Canvas soft, Canvas sharp, TextBlock label, TextBlock blurred, Action animate)
        {
            (_port, _soft, _sharp, _label, _animate) = (port, soft, sharp, label, animate);
            label.RenderTransform = blurred.RenderTransform = _scroll;
            label.SizeChanged += (_, _) => Measure(_enabled);
            port.SizeChanged += (_, _) => Measure(_enabled);
            soft.OpacityMask = SoftEdges;
        }

        internal void Reset()
        {
            _offset = 0;
            _scroll.X = Active ? _port.Width * .105 : 0;
        }

        internal void Measure(bool enabled)
        {
            _enabled = enabled;
            _label.MaxWidth = enabled || double.IsNaN(_port.Width) ? double.PositiveInfinity : _port.Width;
            _label.TextTrimming = enabled ? TextTrimming.None : TextTrimming.CharacterEllipsis;
            _overflow = enabled ? Math.Max(0, _label.Bounds.Width - _port.Width) : 0;
            _soft.IsVisible = Active;
            _sharp.OpacityMask = Active ? ClearCentre : null;
            Reset();
            if (Active) _animate();
        }

        internal void Advance(double dt)
        {
            if (!Active) return;
            // Pause with the first and last letters inside the clear part of the mask.
            double edge = _port.Width * .105;
            double distance = _overflow + 2 * edge;
            double travel = distance + 32;
            _offset = (_offset + dt * 30) % (2 * travel);
            _scroll.X = edge - Math.Clamp(travel - Math.Abs(_offset - travel) - 16, 0, distance);
        }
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
        SetDockAppearance();
        if (Docked) { AlignDock(); return; }
        double t = Math.Clamp(_open, 0, 1);
        double Mix(double a, double b) => a + (b - a) * t;
        Width = Mix(366, 320);
        // Keep the spring inside the measured bounds, including at the window edges.
        double extra = Math.Abs(_open - t) * Mix(30, 150);
        Height = Mix(84, 464) + extra;
        Face.RenderTransform = extra == 0 ? null : new TranslateTransform(0, extra / 2);
        Glass.Radius = Mix(42, 44);
        Shadow.CornerRadius = Rim.CornerRadius = Shell.CornerRadius = new(Glass.Radius);
        Shade.Opacity = t;
        double side = Mix(60, 264);
        Box(Sleeve, Mix(12, 28), Mix(12, 22), side, side);
        Sleeve.Clip = Superellipse(side, t);
        Cover.RenderTransform = t == 0 ? _spin : null;
        Fallback.Width = Fallback.Height = side * .46;
        Groove.Opacity = Spindle.Opacity = 1 - t;
        Box(TitlePort, Mix(84, 26), Mix(12, 300), Mix(148, 268), Mix(23, 31));
        Title.FontSize = BlurredTitle.FontSize = Mix(15, 22);
        Box(ArtistPort, Mix(84, 26), Mix(34, 331), Mix(148, 268), Mix(19, 25));
        Artist.FontSize = BlurredArtist.FontSize = Mix(12, 15);
        double button = Mix(34, 44), play = Mix(38, 52);
        Box(Previous, Mix(236, 64), Mix(17, 387), button, button);
        Box(PlayPause, Mix(273, 134), Mix(15, 383), play, play);
        Box(Next, Mix(314, 212), Mix(17, 387), button, button);
        BackIcon.Width = NextIcon.Width = BackIcon.Height = NextIcon.Height = Mix(19, 27);
        PlayIcon.Width = PauseIcon.Width = PlayIcon.Height = PauseIcon.Height = Mix(16, 22);
        Box(Seek, Mix(80, 22), Mix(52, 353), Mix(252, 276), Mix(20, 26));
        Elapsed.Opacity = Length.Opacity = t;
        Box(Elapsed, 26, 377, 58, 18);
        Box(Length, 237, 377, 57, 18);
        Place();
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
