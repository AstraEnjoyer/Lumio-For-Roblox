using Avalonia;
using Avalonia.Automation;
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
    private readonly ScaleTransform _scale = new();
    private readonly Marquee _title, _artist;
    private MusicSkip? _rolling;
    private readonly ScaleTransform _play = new(), _pause = new(), _shrink = new();
    private readonly BlurEffect _blur = new();
    private long _entry, _exit, _skip, _toggle;
    private long _seekStarted;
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
    private readonly WidgetDrag _desktopDrag = new();
    private Size DrawSize => new(Width * _scale.ScaleX, Height * _scale.ScaleY);
    private MainWindow? Launcher => TopLevel.GetTopLevel(this) switch
    {
        WidgetWindow widget => widget.Main, MainWindow main => main, _ => null
    };
    private Point _origin;
    internal event Action<double, double>? Moved;
    internal event Action<MediaAction, double>? Command;
    internal bool Expanded => !Docked && _expanded;

    public MusicPlayer()
    {
        InitializeComponent();
        RenderTransform = _scale;
        _title = new(TitlePort, Soft, Sharp, Title, BlurredTitle, Animate);
        _artist = new(ArtistPort, ArtistSoft, ArtistSharp, Artist, BlurredArtist, Animate);
        Title.SizeChanged += (_, _) => AlignDock();
        Body.RenderTransform = _shrink;
        BackIcon.RenderTransform = new ScaleTransform(-1, 1);
        PlayIcon.RenderTransform = _play;
        PauseIcon.RenderTransform = _pause;
        Seek.PreviewChanged += fraction =>
        {
            if (_expanded && _track != null) Elapsed.Text = FormatTime(fraction * _track.Duration);
        };
        Seek.Seek += fraction =>
        {
            if (_track is not { Seek: true } track) return;
            _seekStarted = Clock.GetTimestamp();
            _progress.Start();
            Command?.Invoke(MediaAction.Seek, fraction * track.Duration);
        };
        _progress.Tick += (_, _) => Progress();
        DetachedFromVisualTree += (_, _) => { _progress.Stop(); _desktopDrag.Cancel(); _pending = false; };
        Shell.PointerPressed += Press;
        Shell.PointerMoved += Drag;
        Shell.PointerReleased += Release;
        Shell.PointerCaptureLost += (_, _) =>
        {
            if (_press != null) _desktopDrag.Cancel();
            _press = null;
            _pointer = null;
            ReleaseCue();
            Withdraw();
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
        if (!_landing) ResetDockMotion();
        if (!options.Docked) RemovePopover();
        else _popover?.Configure(options, reduced);
        if (!IsPopover && _options?.Expanded != options.Expanded) _expanded = options.Expanded;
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
            AutomationProperties.SetName(this, state?.Title ?? "Now playing");
        }
        if (!_reduced && IsVisible && state != null && _track?.Playing != state.Playing)
        {
            _pauseStart = PauseIcon.Opacity;
            _toggle = Clock.GetTimestamp();
        }
        if (_track != state) _seekStarted = 0;
        _track = state;
        _currentArt = art;
        if (_popover is { Dismissing: true }) RemovePopover();
        else _popover?.Update(state, art);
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
        if (IsVisible && !Docked && (_seekStarted != 0 || _track is { Playing: true, Duration: > 0 })) _progress.Start();
        else
        {
            _seekStarted = 0;
            _progress.Stop();
        }
        if (!IsVisible)
        {
            ResetDockMotion();
            RemovePopover();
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
        // A timer tick can arrive before Windows reports the requested position.
        // Keep the preview until the session changes, with a bound for failed seeks.
        if (_seekStarted != 0)
        {
            if (Clock.GetElapsedTime(_seekStarted).TotalSeconds < 1)
            {
                if (_expanded) Elapsed.Text = FormatTime(Seek.Fraction * _track.Duration);
                return;
            }
            _seekStarted = 0;
            if (!_track.Playing) _progress.Stop();
        }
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
        _shrink.ScaleX = _shrink.ScaleY = 1 - (IsPopover ? .045 : .28) * hidden;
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
        RemovePopover();
        ResetDockMotion();
        FinishEntry();
        _exit = Clock.GetTimestamp();
        _dismissed = completed;
        _blur.Radius = 0;
        Body.Effect = _blur;
        Animate();
    }

    internal MusicPlayer DragCopy()
    {
        var copy = new MusicPlayer { IsHitTestVisible = false };
        copy.Configure(_options! with { Expanded = Expanded, Docked = false }, true);
        copy.Update(_track, _currentArt);
        return copy;
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (InFlight || Dismissing || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Parent is not Canvas layer) return;
        var point = e.GetPosition(Face);
        if ((CollapsePlayer.IsVisible && CollapsePlayer.Bounds.Contains(point)) ||
            Previous.Bounds.Contains(point) || Next.Bounds.Contains(point) ||
            PlayPause.Bounds.Contains(point) || (!Docked && Seek.Bounds.Contains(point))) return;
        if (Docked && !_options!.Locked)
        {
            _pressedAt = Clock.GetTimestamp();
            _cueRelease = 0;
            Animate();
        }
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
        if (_options!.Locked || IsPopover || Dismissing || (InFlight && _transfer != Transfer.Pull)) return;
        if (Docked)
        {
            if (_pressedAt == 0 || delta.Y < 18 || Clock.GetElapsedTime(_pressedAt).TotalSeconds < GripSeconds) return;
            BeginTransfer(Transfer.Pull);
            if (Docked) return;
        }
        if (!InFlight && Launcher is { } main && TopLevel.GetTopLevel(this) is Window host)
        {
            _desktopDrag.Move(main, this, host.PointToScreen(e.GetPosition(host)), start - _origin, DrawSize);
            if (_desktopDrag.Active)
            {
                Withdraw();
                if (host is WidgetWindow || !main.Bounds.Contains(e.GetPosition(main))) return;
            }
        }
        var room = Room(layer);
        double top = _origin.Y + delta.Y;
        if (TopLevel.GetTopLevel(this) is MainWindow window) top = Resist(top, BarEdge(window, layer));
        Canvas.SetLeft(this, Math.Clamp(_origin.X + delta.X, room.X, room.Right));
        Canvas.SetTop(this, Math.Clamp(top, room.Y, room.Bottom));
        if (!InFlight && !_desktopDrag.Active) CheckHold(layer, top);
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (_press == null || Parent is not Canvas layer) return;
        _press = null;
        e.Pointer.Capture(null);
        e.Handled = true;
        Withdraw();
        if (Docked || IsPopover)
        {
            if (!_moving && !InFlight)
            {
                if (Docked) TogglePopover();
                else _owner?.ClosePopover();
            }
            return;
        }
        if (_moving)
        {
            if (_options!.Locked) return;
            if (Launcher is { } main && _desktopDrag.Drop(main, null, DrawSize)) return;
            var room = Room(layer);
            var fraction = WidgetLayout.Relative(room, new Point(Canvas.GetLeft(this), Canvas.GetTop(this)));
            Moved?.Invoke(fraction.X, fraction.Y);
            return;
        }
        if (_withdraw != 0) ResetDockMotion();
        Transition(!_expanded);
    }

    private void CollapseClick(object? sender, RoutedEventArgs e) => Collapse();

    internal void Collapse()
    {
        if (InFlight) return;
        if (IsPopover) _owner?.ClosePopover();
        else if (_expanded && !Docked) Transition(false);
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
    private Rect Room(Canvas layer) => WidgetLayout.Room(layer.Bounds.Size, new Size(Width * _scale.ScaleX, Height * _scale.ScaleY));

    internal void Place()
    {
        if (_options == null || Parent is not Canvas layer) return;
        if (Docked) { AlignDock(); return; }
        if (layer.Parent is WidgetWindow desktop)
        {
            _scale.ScaleX = _scale.ScaleY = _options.Size / 100d * _bounce;
            desktop.Fit(DrawSize);
            return;
        }
        _scale.ScaleX = _scale.ScaleY = Math.Min(_options.Size / 100d * _bounce,
            Math.Max(.1, Math.Min((layer.Bounds.Width - 16) / 366, (layer.Bounds.Height - 16) / 464)));
        if (IsPopover && TopLevel.GetTopLevel(this) is MainWindow window)
        {
            double top = BarEdge(window, layer) + 4;
            _scale.ScaleX = _scale.ScaleY = Math.Max(.1, Math.Min(_scale.ScaleX, (layer.Bounds.Height - top - 8) / Height));
            var bounds = Room(layer);
            Canvas.SetLeft(this, Math.Clamp(_owner!.Destination(window).Center.X - Width * _scale.ScaleX / 2, bounds.X, bounds.Right));
            Canvas.SetTop(this, Math.Min(top, bounds.Bottom));
            return;
        }
        var at = WidgetLayout.Position(Room(layer), new Point(_options.X, _options.Y));
        Canvas.SetLeft(this, at.X);
        Canvas.SetTop(this, at.Y);
    }

    private void Animate()
    {
        if (!IsVisible || _pending) return;
        bool cue = _cueRelease != 0 || (_pressedAt != 0 && DockCue.Opacity < .78);
        bool motion = cue || _spring != 0 || _skip != 0 || _toggle != 0 || Dismissing || _entry != 0 || _title.Active || _artist.Active;
        if (_holdStart == 0 && _withdraw == 0 && !InFlight && (_reduced || !motion)) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        _pending = true;
        top.RequestAnimationFrame(Frame);
    }

    private void Frame(TimeSpan _)
    {
        _pending = false;
        if (!IsVisible) return;
        long now = Clock.GetTimestamp();
        if (InFlight) AdvanceTransfer(Clock.GetElapsedTime(_flight, now).TotalSeconds);
        else if (_withdraw != 0) AdvanceWithdrawal(Clock.GetElapsedTime(_withdraw, now).TotalSeconds);
        else if (_holdStart != 0) AdvanceHold(Clock.GetElapsedTime(_holdStart, now).TotalSeconds);
        if (_reduced) { Animate(); return; }
        AdvanceCue(now);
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
                if (_open == next) Place();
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
        double t = _open;
        double Mix(double a, double b) => a + (b - a) * t;
        Width = Mix(366, 320);
        Height = Mix(84, 464);
        Glass.Radius = Mix(34, 48);
        Shadow.CornerRadius = Rim.CornerRadius = Shell.CornerRadius = new(Glass.Radius);
        // Keep the square cover uncropped at the top. The cached blur continues
        // through the controls and reaches full opacity before the cover ends.
        Glass.IsVisible = t < 1;
        Backdrop.Background = Glass.IsVisible ? null : Brushes.Black;
        Shade.Opacity = Ease(t / .4);
        double inset = Mix(10, 0);
        double side = Mix(64, 320);
        Box(Sleeve, inset, inset, side, Height - 2 * inset);
        Sleeve.CornerRadius = new(Glass.Radius - inset);
        Cover.Height = side;
        Fallback.Width = Fallback.Height = Mix(29, 80);
        Fallback.Margin = new Thickness(0, 0, 0, Height - 2 * inset - side);

        bool portrait = t > .4;
        Face.Opacity = portrait ? Ease((t - .49) / .48) : 1 - Ease(t / .22);
        // Wait for room below the timeline before revealing the transport row.
        TransportRow.Opacity = portrait ? Ease((t - .78) / .2) : 1;
        TransportRow.Width = Width;
        TransportRow.Height = Height;
        CollapsePlayer.IsVisible = portrait;
        Box(CollapsePlayer, Width / 2 - 30, 2, 60, 36);
        double line = portrait ? Height - 174 : 12;
        double left = portrait ? 26 : inset + side + 12;
        double textWidth = portrait ? Width - 2 * left : 234 - left;
        Box(TitlePort, left, line, textWidth, portrait ? 29 : 23);
        Title.FontSize = BlurredTitle.FontSize = portrait ? 21 : 15;
        Box(ArtistPort, left, line + (portrait ? 28 : 22), textWidth, portrait ? 23 : 19);
        Artist.FontSize = BlurredArtist.FontSize = portrait ? 15 : 12;
        double center = portrait ? Width / 2 : 292;
        double y = portrait ? Height - 56 : 34;
        double gap = portrait ? 84 : 39;
        double button = portrait ? 48 : 34, play = portrait ? 52 : 38;
        Box(Previous, center - gap - button / 2, y - button / 2, button, button);
        Box(PlayPause, center - play / 2, y - play / 2, play, play);
        Box(Next, center + gap - button / 2, y - button / 2, button, button);
        BackIcon.Width = NextIcon.Width = BackIcon.Height = NextIcon.Height = portrait ? 33 : 19;
        PlayIcon.Width = PauseIcon.Width = PlayIcon.Height = PauseIcon.Height = portrait ? 31 : 19;
        Box(Seek, left - 4, portrait ? line + 48 : 52, portrait ? textWidth + 8 : 340 - left, portrait ? 26 : 20);
        Elapsed.Opacity = Length.Opacity = portrait ? 1 : 0;
        Box(Elapsed, left, line + 70, 58, 18);
        Box(Length, Width - left - 58, line + 70, 58, 18);
        Place();
    }
}
