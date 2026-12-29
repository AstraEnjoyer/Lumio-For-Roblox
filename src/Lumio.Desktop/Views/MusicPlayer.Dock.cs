using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using static Lumio.Desktop.Views.MusicMelt;

namespace Lumio.Desktop.Views;

public partial class MusicPlayer
{
    private const double HoldSeconds = 2;
    private enum Transfer { None, Dock, Open, Close, Pull }
    private Transfer _transfer;
    private long _holdStart, _withdraw, _flight, _pressedAt, _cueRelease;
    private double _cueOpacity;
    private const double GripSeconds = .30;

    private bool _landing, _preview;
    private bool InFlight => _transfer != Transfer.None;
    private MusicMelt? _melt;
    private Rect _card, _slot;
    private double _radius, _veil, _trace, _angle, _prompt;
    private readonly MatrixTransform _unfold = new();
    private readonly BlurEffect _defocus = new();
    private readonly ConicGradientBrush _sweep = new();

    internal event Action<bool>? DockRequested;
    internal bool Docked => _options?.Docked == true && !_preview;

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
        if (TopLevel.GetTopLevel(this) is MainWindow window && !Docked) window.Heading.Margin = default;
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
        Trace.BorderBrush = Halo.BorderBrush = _sweep;
        Trace.CornerRadius = Halo.CornerRadius = Dim.CornerRadius = Shell.CornerRadius;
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
        Trace.Opacity = Halo.Opacity = _trace * remaining;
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
        Body.RenderTransform = _shrink;
        Shell.Effect = null;
        Opacity = 1;
        if (_melt?.Parent is Canvas layer) layer.Children.Remove(_melt);
        _melt = null;
    }

    private void AdvanceHold(double seconds)
    {
        if (_press == null || _options!.Locked) { Withdraw(); return; }
        double veil = _reduced ? 1 : Ease((seconds - .14) / .32);
        _sweep.Angle = _reduced ? 0 : _angle + seconds * 320;
        Trace.Opacity = Halo.Opacity = _reduced ? 0 : _trace + (1 - _trace) * Ease(seconds / .16);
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

    private Rect CardBounds() =>
        new(Canvas.GetLeft(this), Canvas.GetTop(this), Width * _scale.ScaleX, Height * _scale.ScaleY);

    private void BeginTransfer(Transfer kind)
    {
        if (Parent is not Canvas layer || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        FinishEntry();
        _pressedAt = _cueRelease = 0;
        DockCue.Opacity = 0;
        Face.IsHitTestVisible = false;
        _transfer = kind;
        _flight = Clock.GetTimestamp();
        _holdStart = _withdraw = 0;
        _slot = Destination(window);
        _card = CardBounds();
        _radius = Glass.Radius * _scale.ScaleX;
        if (kind == Transfer.Dock) _pointer?.Capture(null);
        if (!_reduced)
        {
            _melt = new MusicMelt(Accent(window)) { Opacity = 0 };
            layer.Children.Add(_melt);
        }
        if (kind == Transfer.Pull)
        {
            _expanded = false;
            RequestDock(false);
            if (Docked) { ResetDockMotion(); return; }
            _origin = new Point(_press!.Value.X - Width * _scale.ScaleX / 2, _press.Value.Y - 32);
            Progress();
        }
        AdvanceTransfer(_reduced ? 2 : 0);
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
        if (Parent is not Canvas layer || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        bool reverse = _transfer is Transfer.Pull or Transfer.Open;
        bool merging = _transfer == Transfer.Dock;
        double intro = merging ? .20 : _transfer == Transfer.Pull ? 0 : .11;
        double duration = merging ? .88 : _transfer == Transfer.Pull ? .37 : .46;
        double t = Math.Clamp((elapsed - intro) / duration, 0, 1);
        double fade = intro == 0 ? 1 : Ease(elapsed / intro);
        double reveal = Ease((elapsed - intro - duration) / .20);
        if (merging)
        {
            Prompt.Opacity = Trace.Opacity = Halo.Opacity = 1 - fade;
            Dim.Opacity = .76 + .24 * fade;
        }
        if (fade < 1)
        {
            _defocus.Radius = (merging ? 4 : 0) + 8 * fade;
            Shell.Effect = _defocus;
            if (!merging) Opacity = 1 - fade;
        }
        else
        {
            Hold.IsVisible = false;
            Shell.Effect = null;
            Opacity = reveal;
            if (_transfer == Transfer.Open && !_preview)
            {
                _preview = _expanded = true;
                Settle();
                Progress();
                Visibility();
            }
            if (t >= .8 && !Docked)
            {
                if (merging) RequestDock(true);
                if (_transfer == Transfer.Close)
                {
                    _preview = false;
                    Settle();
                    Visibility();
                }
            }
        }
        if (_melt != null)
        {
            _melt.Width = layer.Bounds.Width;
            _melt.Height = layer.Bounds.Height;
            _melt.Opacity = (merging ? (fade == 1 ? 1 : 0) : fade) * (1 - reveal);
            if (reverse && !Docked)
            {
                _card = CardBounds();
                _radius = Glass.Radius * _scale.ScaleX;
            }
            if (Docked || merging) _slot = Destination(window);
            Rect shape = _melt.Show(_card, _radius, BarEdge(window, layer), _slot, reverse ? 1 - t : t);
            if (reverse && t > .76)
            {
                // Bring the actual artwork along with the expanding silhouette.
                // Uniform scale keeps the cover and transport icons in register.
                double scale = Math.Min(shape.Width / _card.Width, shape.Height / _card.Height);
                var offset = (shape.Center - _card.Center) / _scale.ScaleX;
                _unfold.Matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset.X, offset.Y);
                Body.RenderTransform = _unfold;
                double visible = Ease((t - .76) / .24);
                _defocus.Radius = 10 * (1 - visible);
                Shell.Effect = visible < 1 ? _defocus : null;
                Opacity = 1;
                _melt.Opacity = 1 - visible;
            }
        }
        if (reverse ? t >= 1 : reveal >= 1) ResetDockMotion();
    }
}
