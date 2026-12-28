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
    internal TimeProvider Clock { get; set; } = TimeProvider.System;
    private readonly ScaleTransform _scale = new(), _rebound = new(), _bleed = new();
    private readonly Marquee _title, _artist;
    private MusicSkip? _rolling;
    private readonly ScaleTransform _play = new(), _pause = new(), _shrink = new();
    private readonly BlurEffect _blur = new();
    private long _entry, _exit, _skip, _toggle;
    private double _pauseStart;
    private Action? _dismissed;
    internal bool Dismissing => _exit != 0;
    private readonly DispatcherTimer _progress = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private MusicOptions? _options;
    private Playback? _track;
    private bool _reduced, _expanded, _pending, _moving;
    private double _open, _start, _bounce = 1, _bounceStart = 1;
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
        Stage.RenderTransform = _rebound;
        Sleeve.RenderTransform = _bleed;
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
            _title.Reset();
            _artist.Reset();
            Title.Text = BlurredTitle.Text = state?.Title;
            Artist.Text = BlurredArtist.Text = state?.Artist;
            ToolTip.SetTip(this, state?.Title);
        }
        if (!_reduced && IsVisible && state != null && _track?.Playing != state.Playing)
        {
            _pauseStart = PauseIcon.Opacity;
            _toggle = Clock.GetTimestamp();
        }
        _track = state;
        Cover.Source = art?.Cover;
        Mist.Source = Wash.Source = art?.Frost;
        Fallback.IsVisible = art == null;
        if (state != null)
        {
            Previous.IsEnabled = state.Previous;
            Next.IsEnabled = state.Next;
            PlayPause.IsEnabled = state.Toggle;
            Seek.IsEnabled = state.Seek;
            Seek.Opacity = state.Seek ? 1 : .55;
            if (_toggle == 0) ShowPause(state.Playing ? 1 : 0);
            Length.Text = state.Duration > 0 ? FormatTime(state.Duration) : "—";
            Progress();
        }
        Visibility();
    }

    private void Visibility()
    {
        bool wasVisible = IsVisible;
        IsVisible = _track != null && (_track.Playing || _options?.HidePaused == false);
        if (!IsVisible || _reduced) FinishEntry();
        else if (!wasVisible)
        {
            _entry = Clock.GetTimestamp();
            Body.Effect = _blur;
            Reveal(1);
        }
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

    private static string FormatTime(double seconds) => TimeSpan.FromSeconds(seconds)
        .ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");

    private void Progress()
    {
        if (_track == null || Docked) return;
        var seconds = _track.At(DateTimeOffset.UtcNow);
        Seek.Show(_track.Duration > 0 ? seconds / _track.Duration : 0);
        if (_expanded) Elapsed.Text = FormatTime(Seek.Fraction * _track.Duration);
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
            _skip = Clock.GetTimestamp();
            Animate();
        }
        Command?.Invoke(sender == Previous ? MediaAction.Previous : sender == Next ? MediaAction.Next : MediaAction.Toggle, 0);
    }

    // Entry and exit share the same curve in opposite directions.
    private void Reveal(double hidden)
    {
        _shrink.ScaleX = _shrink.ScaleY = 1 - .28 * hidden;
        _blur.Radius = 16 * hidden;
        Body.Opacity = 1 - hidden;
    }

    private void FinishEntry()
    {
        if (_entry == 0) return;
        _entry = 0;
        Reveal(0);
        Body.Effect = null;
    }

    internal void Dismiss(Action completed)
    {
        if (_reduced || !IsVisible) { completed(); return; }
        CancelHold();
        FinishEntry();
        _exit = Clock.GetTimestamp();
        _dismissed = completed;
        _blur.Radius = 0;
        Body.Effect = _blur;
        Animate();
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (_committed || Dismissing || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Parent is not Canvas layer) return;
        var point = e.GetPosition(Face);
        if ((CollapsePlayer.IsVisible && CollapsePlayer.Bounds.Contains(point)) ||
            Previous.Bounds.Contains(point) || Next.Bounds.Contains(point) ||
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
        if (_expanded && !Docked)
        {
            _moving = true;
            return;
        }
        if (_spring != 0) Settle();
        _moving = true;
        if (_options!.Locked) return;
        if (_committed || Dismissing) return;
        if (Docked)
        {
            if (delta.Y < 16) return;
            _expanded = false;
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
        var distance = e.GetPosition(layer).Y - _press.Value.Y;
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
        if (_expanded)
        {
            if (!_moving || distance > 52) Collapse();
            return;
        }
        if (_moving)
        {
            if (_options!.Locked) return;
            var room = Room(layer);
            Moved?.Invoke((Canvas.GetLeft(this) - room.X) / room.Width, (Canvas.GetTop(this) - room.Y) / room.Height);
            return;
        }
        Transition(true);
    }

    private void CollapseClick(object? sender, RoutedEventArgs e) => Collapse();

    internal void Collapse()
    {
        if (_expanded && !Docked) Transition(false);
    }

    private void Transition(bool expand)
    {
        _expanded = expand;
        _start = _open;
        _bounceStart = _bounce;
        _spring = Clock.GetTimestamp();
        Progress();
        if (_reduced) Settle();
        else Animate();
    }

    // Store a fraction of available travel so resize, scaling and expansion keep the same edge affinity.
    private Rect Room(Canvas layer) => new(8, 8, Math.Max(1, layer.Bounds.Width - Width * _scale.ScaleX - 16),
        Math.Max(1, layer.Bounds.Height - Height * _scale.ScaleY - 16));

    internal void Place()
    {
        if (_options != null) LayoutPlayer();
    }

    private double CardScale(Canvas layer) => Math.Min(_options!.Size / 100d,
        Math.Max(.1, Math.Min((layer.Bounds.Width - 16) / 366, (layer.Bounds.Height - 16) / 84)));

    private void Position(Canvas layer)
    {
        // Keep the outer edge fixed in full screen. Only the content rebounds there.
        double scale = CardScale(layer);
        double inner = MusicMelt.Ease(_open);
        _rebound.ScaleX = _rebound.ScaleY = 1 + (_bounce - 1) * inner;
        _scale.ScaleX = _scale.ScaleY = (scale + (1 - scale) * _open) * (_bounce / _rebound.ScaleX);
        double margin = 8 * (1 - _open);
        Canvas.SetLeft(this, margin + Math.Max(0, layer.Bounds.Width - Width * _scale.ScaleX - 2 * margin) * _options!.X);
        Canvas.SetTop(this, margin + Math.Max(0, layer.Bounds.Height - Height * _scale.ScaleY - 2 * margin) * _options.Y);
    }

    private void Animate()
    {
        if (!IsVisible || _pending) return;
        bool motion = _spring != 0 || _skip != 0 || _toggle != 0 || Dismissing || _entry != 0 || _title.Active || _artist.Active;
        if (_holdStart == 0 && (_reduced || !motion)) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        _pending = true;
        top.RequestAnimationFrame(Frame);
    }

    private void Frame(TimeSpan _)
    {
        _pending = false;
        if (!IsVisible) return;
        long now = Clock.GetTimestamp();
        if (_holdStart != 0) AdvanceHold(Clock.GetElapsedTime(_holdStart, now).TotalSeconds);
        if (_reduced) { Animate(); return; }
        var dt = Math.Min(.05, Clock.GetElapsedTime(_last, now).TotalSeconds);
        _last = now;
        if (_spring != 0)
        {
            var t = Clock.GetElapsedTime(_spring, now).TotalSeconds;
            if (t >= .84) Settle();
            else
            {
                // Finish the layout once. Only the whole card rebounds, so every
                // detail stays registered to the artwork during the settle.
                double phase = Math.Min(1, t / .48);
                double progress = 1 - Math.Pow(1 - phase, 3) * (1 + 3 * phase);
                double target = _expanded ? 1 : 0;
                double pulse = Math.Clamp((t - .22) / .62, 0, 1);
                _bounce = 1 + (_bounceStart - 1) * (1 - progress)
                    + .082 * (1 - pulse) * Math.Sin(2 * Math.PI * pulse) * Math.Pow(Math.Sin(Math.PI * pulse), 2)
                    * Math.Abs(target - _start);
                double next = _start + (target - _start) * progress;
                if (_open == next && Parent is Canvas layer) Position(layer);
                else
                {
                    _open = next;
                    LayoutPlayer();
                }
            }
        }
        if (_entry != 0)
        {
            double t = Math.Min(1, Clock.GetElapsedTime(_entry, now).TotalSeconds / .24);
            Reveal((1 - t) * (1 - t));
            if (t == 1) FinishEntry();
        }
        if (_spring == 0)
        {
            _title.Advance(dt);
            _artist.Advance(dt);
        }
        if (_skip != 0)
        {
            double t = Math.Min(1, Clock.GetElapsedTime(_skip, now).TotalSeconds / .28);
            _rolling!.Roll(t == 1 ? 0 : t * t * (3 - 2 * t));
            if (t == 1) _skip = 0;
        }
        if (_toggle != 0)
        {
            double t = Math.Min(1, Clock.GetElapsedTime(_toggle, now).TotalSeconds / .2);
            double target = _track!.Playing ? 1 : 0;
            ShowPause(target + (_pauseStart - target) * Math.Pow(1 - t, 3));
            if (t == 1) _toggle = 0;
        }
        if (Dismissing)
        {
            double t = Math.Min(1, Clock.GetElapsedTime(_exit, now).TotalSeconds / .24);
            Reveal(t * t);
            if (t == 1) _dismissed?.Invoke();
        }
        Animate();
    }

    private void Settle()
    {
        _spring = 0;
        _bounce = 1;
        SetDockAppearance();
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
        if (Docked) { AlignDock(); return; }
        if (Parent is not Canvas layer) return;
        double t = _open;
        double Mix(double a, double b) => a + (b - a) * t;
        double scale = CardScale(layer);
        Width = Mix(366 * scale, layer.Bounds.Width) / Mix(scale, 1);
        Height = Mix(84 * scale, layer.Bounds.Height) / Mix(scale, 1);
        Glass.Radius = Mix(34, 0);
        Shadow.CornerRadius = Rim.CornerRadius = Shell.CornerRadius = new(Glass.Radius);
        Rim.Opacity = Shadow.Opacity = 1 - t;
        Shade.Opacity = MusicMelt.Ease((t - .28) / .53);
        // Once the artwork covers the window there is no need to sample the app behind it.
        Glass.IsVisible = t < .82;
        Backdrop.Background = Glass.IsVisible ? null : Brushes.Black;
        double inset = Mix(10, 0);
        // The artwork unfolds from the mini player's square into a full bleed crop.
        double reveal = MusicMelt.Ease(t / .82);
        double coverWidth = (Width - 2 * inset) * reveal + 64 * (1 - reveal);
        Box(Sleeve, inset, inset, coverWidth, Height - 2 * inset);
        Sleeve.CornerRadius = new(Glass.Radius - inset);
        _bleed.ScaleX = _bleed.ScaleY = 1 + .025 * t;
        Fallback.Width = Fallback.Height = Mix(29, 92);
        Fallback.Margin = new Thickness(0, 0, 0, t * Height * .28);

        bool full = t > .4;
        Face.Opacity = full ? MusicMelt.Ease((t - .54) / .42) : 1 - MusicMelt.Ease(t / .12);
        TransportRow.Opacity = full ? MusicMelt.Ease((t - .68) / .29) : 1;
        TransportRow.Width = Width;
        TransportRow.Height = Height;
        CollapsePlayer.IsVisible = full;
        Box(CollapsePlayer, Width / 2 - 26, 12, 52, 40);

        double center = full ? Width / 2 : 292;
        double textWidth = full ? Math.Min(620, Width * .76) : 148;
        double left = full ? center - textWidth / 2 : 86;
        double line = full ? Height - Math.Clamp(Height * .355, 232, 292) : 12;
        Box(TitlePort, left, line, textWidth, full ? 38 : 23);
        Title.FontSize = BlurredTitle.FontSize = full ? 28 : 15;
        Box(ArtistPort, left, line + (full ? 37 : 22), textWidth, full ? 27 : 19);
        Artist.FontSize = BlurredArtist.FontSize = full ? 18 : 12;
        double y = full ? line + 116 + (Height - line - 116) * .43 : 34;
        double gap = full ? Math.Min(128, textWidth / 4) : 39;
        double button = full ? 58 : 34, play = full ? 64 : 38;
        Box(Previous, center - gap - button / 2, y - button / 2, button, button);
        Box(PlayPause, center - play / 2, y - play / 2, play, play);
        Box(Next, center + gap - button / 2, y - button / 2, button, button);
        BackIcon.Width = NextIcon.Width = BackIcon.Height = NextIcon.Height = full ? 39 : 19;
        PlayIcon.Width = PauseIcon.Width = PlayIcon.Height = PauseIcon.Height = full ? 36 : 19;
        Box(Seek, left - 4, full ? line + 68 : 52, full ? textWidth + 8 : 254, full ? 28 : 20);
        Elapsed.Opacity = Length.Opacity = full ? 1 : 0;
        Box(Elapsed, left, line + 94, 58, 18);
        Box(Length, Width - left - 58, line + 94, 58, 18);
        Position(layer);
    }
}
