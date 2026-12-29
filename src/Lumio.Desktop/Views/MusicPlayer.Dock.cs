using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Interactivity;
using Lumio.Desktop.Services;

namespace Lumio.Desktop.Views;

public partial class MusicPlayer
{
    private const double HoldSeconds = 2;
    private enum Transfer { None, Dock, Pull }
    private Transfer _transfer;
    private long _holdStart, _withdraw, _flight, _pressedAt, _cueRelease;
    private double _cueOpacity;
    private const double GripSeconds = .30;

    private bool _landing;
    private MusicPlayer? _owner, _popover;
    private MediaArt? _currentArt;
    private bool IsPopover => _owner != null;
    private bool InFlight => _transfer != Transfer.None;
    private double _veil, _trace, _angle, _prompt;
    private readonly BlurEffect _defocus = new();
    private readonly ConicGradientBrush _sweep = new();

    internal event Action<bool>? DockRequested;
    internal bool Docked => _options?.Docked == true && !IsPopover;

    private void ReleaseCue()
    {
        _pressedAt = 0;
        if (DockCue.Opacity == 0) return;
        _cueRelease = Clock.GetTimestamp();
        _cueOpacity = DockCue.Opacity;
        Animate();
    }

    private void AdvanceCue(long now)
    {
        if (_cueRelease != 0)
        {
            DockCue.Opacity = _cueOpacity * (1 - Ease(Clock.GetElapsedTime(_cueRelease, now).TotalSeconds / .16));
            if (DockCue.Opacity == 0) _cueRelease = 0;
        }
        else if (_pressedAt != 0)
        {
            double t = Clock.GetElapsedTime(_pressedAt, now).TotalSeconds / GripSeconds;
            DockCue.Opacity = .78 * Ease((t - .28) / .72);
        }
    }

    private void SetDockAppearance()
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window && !Docked && !IsPopover) window.Heading.Margin = default;
        Shadow.IsVisible = Backdrop.IsVisible = Rim.IsVisible = Sleeve.IsVisible = ArtistPort.IsVisible =
            Seek.IsVisible = Elapsed.IsVisible = Length.IsVisible = !Docked;
        if (Docked) return;
        Title.Foreground = BlurredTitle.Foreground = BackIcon.Ink = NextIcon.Ink = Brushes.White;
        PlayIcon.Fill = PauseIcon.Fill = Brushes.White;
    }

    private Rect Destination(MainWindow window)
    {
        var space = window.MusicSpace;
        var right = space.TranslatePoint(new Point(space.Bounds.Width, space.Bounds.Height / 2), window.FloatingLayer) ?? default;
        double available = Math.Clamp(space.Bounds.Width - 108, 148, 248);
        double width = Math.Clamp(Math.Ceiling(Title.Bounds.Width * 13 / Title.FontSize) + 118, 148, available);
        return new(right.X - width - 10, right.Y - 18, width, 36);
    }

    internal void AlignDock()
    {
        if (!Docked || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        var rect = Destination(window);
        window.Heading.Margin = IsVisible ? new Thickness(0, 0, rect.Width + 18, 0) : default;
        _scale.ScaleX = _scale.ScaleY = 1;
        Width = rect.Width;
        Height = rect.Height;
        Canvas.SetLeft(this, rect.Left);
        Canvas.SetTop(this, rect.Top);
        Shell.CornerRadius = default;
        Face.RenderTransform = null;
        var ink = window.Heading.Foreground ?? Brushes.White;
        Title.Foreground = BlurredTitle.Foreground = PlayIcon.Fill = PauseIcon.Fill = ink;
        BackIcon.Ink = NextIcon.Ink = ink;
        CollapsePlayer.IsVisible = false;
        Face.Opacity = TransportRow.Opacity = 1;
        TransportRow.Width = Width;
        TransportRow.Height = Height;
        Title.FontSize = BlurredTitle.FontSize = 13;
        Box(TitlePort, 0, 8, Width - 104, 20);
        Box(Previous, Width - 96, 2, 32, 32);
        Box(PlayPause, Width - 64, 2, 32, 32);
        Box(Next, Width - 32, 2, 32, 32);
        _popover?.Place();
        BackIcon.Width = NextIcon.Width = BackIcon.Height = NextIcon.Height = 16;
        PlayIcon.Width = PauseIcon.Width = PlayIcon.Height = PauseIcon.Height = 14;
    }

    private static double BarEdge(MainWindow window, Canvas layer) =>
        window.TopBar.TranslatePoint(new Point(0, window.TopBar.Bounds.Height), layer)?.Y ?? 0;

    private static Color Accent(MainWindow window) =>
        window.Resources["SystemAccentColor"] is Color color ? color : Colors.White;

    // Match the pointer's speed at entry, approaching the lower rim asymptotically.
    internal static double Resist(double top, double edge)
    {
        double travel = edge + 18 - top;
        return travel <= 0 ? top : edge + 2 + 16 * Math.Exp(-travel / 16);
    }

    private void CheckHold(Canvas layer, double requestedTop)
    {
        if (TopLevel.GetTopLevel(this) is not MainWindow window) return;
        double edge = BarEdge(window, layer);
        if (requestedTop > edge + (_holdStart == 0 ? 10 : 16)) { Withdraw(); return; }
        if (_holdStart != 0) return;
        _withdraw = 0;
        _holdStart = Clock.GetTimestamp();
        var color = Accent(window);
        var clear = Color.FromArgb(0, color.R, color.G, color.B);
        _sweep.GradientStops = [new(clear, 0), new(clear, .40), new(color, .83),
            new(Colors.White, .96), new(clear, 1)];
        Trace.BorderBrush = _sweep;
        Trace.CornerRadius = Dim.CornerRadius = Shell.CornerRadius;
        _angle = _sweep.Angle;
        _prompt = Hold.IsVisible ? Prompt.Opacity : 0;
        _veil = Hold.IsVisible ? Dim.Opacity : 0;
        _trace = Hold.IsVisible ? Trace.Opacity : 0;
        Hold.IsVisible = true;
        AdvanceHold(0);
        Animate();
    }

    private void Withdraw()
    {
        if (_holdStart == 0 || InFlight) return;
        _holdStart = 0;
        if (_reduced) { ResetDockMotion(); return; }
        _withdraw = Clock.GetTimestamp();
        _angle = _sweep.Angle;
        _veil = Dim.Opacity;
        _trace = Trace.Opacity;
        _prompt = Prompt.Opacity;
        Animate();
    }

    private void AdvanceWithdrawal(double seconds)
    {
        double remaining = 1 - Ease(seconds / .30);
        _sweep.Angle = _angle + 48 * (1 - Math.Pow(1 - Math.Min(1, seconds / .30), 2));
        Trace.Opacity = _trace * remaining;
        Dim.Opacity = _veil * remaining;
        Prompt.Opacity = _prompt * (1 - Ease(seconds / .17));
        _defocus.Radius = 4 * remaining * _veil / .76;
        if (remaining == 0) ResetDockMotion();
    }

    private void ResetDockMotion()
    {
        _holdStart = _withdraw = _flight = _pressedAt = _cueRelease = 0;
        DockCue.Opacity = 0;
        _transfer = Transfer.None;
        Hold.IsVisible = false;
        Face.IsHitTestVisible = true;
        Shell.Effect = null;
        Opacity = 1;
    }

    private void AdvanceHold(double seconds)
    {
        if (_press == null || _options!.Locked) { Withdraw(); return; }
        double veil = _reduced ? 1 : Ease((seconds - .14) / .32);
        _sweep.Angle = _reduced ? 0 : _angle + seconds * 320;
        Trace.Opacity = _reduced ? 0 : _trace + (.65 - _trace) * Ease(seconds / .16);
        Dim.Opacity = .76 * veil + _veil * (1 - veil);
        if (!_reduced)
        {
            _defocus.Radius = 4 * Dim.Opacity / .76;
            Shell.Effect = _defocus;
        }
        Prompt.Text = seconds < 1.15 ? "Hold it there to merge into top bar..." : "Just a little longer...";
        Prompt.Opacity = _reduced ? 1 : (_prompt + (1 - _prompt) * veil) * Ease(Math.Abs(seconds - 1.15) / .12);
        if (seconds >= HoldSeconds) BeginTransfer(Transfer.Dock);
    }

    internal static double Ease(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private void BeginTransfer(Transfer kind)
    {
        RemovePopover();
        FinishEntry();
        Face.IsHitTestVisible = false;
        _transfer = kind;
        _flight = Clock.GetTimestamp();
        _pressedAt = _cueRelease = 0;
        DockCue.Opacity = 0;
        if (kind == Transfer.Dock) _pointer?.Capture(null);
        else
        {
            _expanded = false;
            RequestDock(false);
            if (Docked) { ResetDockMotion(); return; }
            _origin = new Point(_press!.Value.X - Width * _scale.ScaleX / 2, _press.Value.Y - 32);
            Progress();
        }
        AdvanceTransfer(_reduced ? 1 : 0);
        Animate();
    }

    private void RequestDock(bool dock)
    {
        _landing = true;
        try { DockRequested?.Invoke(dock); }
        finally { _landing = false; }
    }

    private void AdvanceTransfer(double elapsed)
    {
        // Switch layouts only when the outgoing card is fully transparent.
        double intro = _transfer == Transfer.Dock ? .16 : 0;
        Shell.Effect = _defocus;
        if (elapsed < intro)
        {
            double fade = Ease(elapsed / intro);
            Opacity = 1 - fade;
            _defocus.Radius = 4 + 8 * fade;
            return;
        }
        Hold.IsVisible = false;
        if (_transfer == Transfer.Dock && !Docked)
        {
            Opacity = 0;
            RequestDock(true);
            if (!Docked) { ResetDockMotion(); return; }
        }
        Opacity = Ease((elapsed - intro) / .24);
        _defocus.Radius = 10 * (1 - Opacity);
        if (Opacity >= 1) ResetDockMotion();
    }

    private void TogglePopover()
    {
        if (_popover != null) { ClosePopover(); return; }
        if (Parent is not Canvas layer || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        // Reuse the portrait layout and the same session. The title and playback
        // buttons stay interactive, and the host retains ownership of the art.
        _popover = new MusicPlayer { _owner = this, _expanded = true, Clock = Clock };
        layer.Children.Add(_popover);
        _popover.Command += ForwardCommand;
        _popover.Configure(_options!, _reduced);
        _popover.Update(_track, _currentArt);
        window.AddHandler(PointerPressedEvent, OutsidePress, RoutingStrategies.Tunnel);
        window.Deactivated += Deactivated;
    }

    private void ForwardCommand(MediaAction action, double position) => Command?.Invoke(action, position);

    private void OutsidePress(object? sender, PointerPressedEventArgs e)
    {
        if (_popover is { } card && !new Rect(card.Bounds.Size).Contains(e.GetPosition(card))
            && !new Rect(Bounds.Size).Contains(e.GetPosition(this))) ClosePopover();
    }

    private void Deactivated(object? sender, EventArgs e) => ClosePopover();

    private void ClosePopover()
    {
        if (_popover is { Dismissing: false } card) card.Dismiss(RemovePopover);
    }

    private void RemovePopover()
    {
        if (_popover is not { } card) return;
        _popover = null;
        if (TopLevel.GetTopLevel(card) is MainWindow window)
        {
            window.RemoveHandler(PointerPressedEvent, OutsidePress);
            window.Deactivated -= Deactivated;
        }
        card.Command -= ForwardCommand;
        card.Update(null, null);
        if (card.Parent is Canvas layer) layer.Children.Remove(card);
    }
}
