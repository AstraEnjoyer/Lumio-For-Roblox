using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using static Lumio.Desktop.Views.MusicMelt;

namespace Lumio.Desktop.Views;

public partial class MusicPlayer
{
    internal TimeProvider HoldClock { get; set; } = TimeProvider.System;
    private static readonly IBrush PlayInk = Brush.Parse("#181820");
    private const double HoldSeconds = 2;
    private long _holdStart;
    private bool _committed, _landing;
    private MusicMelt? _melt;
    private Rect _source;
    private double _radius;
    private readonly BlurEffect _defocus = new();
    private readonly ConicGradientBrush _sweep = new()
    {
        GradientStops =
        {
            new(Colors.Transparent, 0), new(Colors.Transparent, .45), new(Color.Parse("#AC996AFF"), .73),
            new(Color.Parse("#70DEFF"), .91), new(Colors.White, .975), new(Colors.Transparent, 1)
        }
    };

    internal event Action<bool>? DockRequested;
    internal bool Docked => _options?.Docked == true;

    private void SetDockAppearance()
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window && !Docked) window.Heading.Margin = default;
        Shadow.IsVisible = Backdrop.IsVisible = Rim.IsVisible = Sleeve.IsVisible = ArtistPort.IsVisible =
            Seek.IsVisible = Elapsed.IsVisible = Length.IsVisible = !Docked;
        if (Docked) return;
        Title.Foreground = BlurredTitle.Foreground = BackIcon.Ink = NextIcon.Ink = Brushes.White;
        PlayIcon.Fill = PauseIcon.Fill = PlayInk;
        PlayPause.Background = Brushes.White;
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
        PlayPause.Background = Brushes.Transparent;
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

    private void CheckHold(Canvas layer)
    {
        if (TopLevel.GetTopLevel(this) is not MainWindow window) return;
        double edge = BarEdge(window, layer);
        if (Canvas.GetTop(this) > edge + 10) { CancelHold(); return; }
        if (_holdStart != 0) return;
        _holdStart = HoldClock.GetTimestamp();
        Trace.BorderBrush = Halo.BorderBrush = _sweep;
        Trace.CornerRadius = Halo.CornerRadius = Dim.CornerRadius = Shell.CornerRadius;
        Hold.IsVisible = true;
        AdvanceHold(0);
        Animate();
    }

    private void CancelHold()
    {
        if (_holdStart == 0) return;
        _holdStart = 0;
        _committed = false;
        Hold.IsVisible = false;
        Shell.Effect = null;
        Opacity = 1;
        if (_melt?.Parent is Canvas layer) layer.Children.Remove(_melt);
        _melt = null;
    }

    private void AdvanceHold(double seconds)
    {
        if (_holdStart == 0 || Parent is not Canvas layer || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        double elapsed = seconds - HoldSeconds;
        if (!_committed)
        {
            if (_press == null || _options!.Locked) { CancelHold(); return; }
            double veil = _reduced ? 1 : Ease((seconds - .18) / .24);
            _sweep.Angle = _reduced ? 0 : seconds * 320;
            Trace.Opacity = Halo.Opacity = _reduced ? 0 : Ease(seconds / .14);
            Dim.Opacity = .69 * veil;
            if (!_reduced)
            {
                _defocus.Radius = 2.5 * veil;
                Shell.Effect = _defocus;
            }
            Prompt.Text = seconds < 1.15 ? "Hold it there to merge into top bar..." : "Just a little longer...";
            Prompt.Opacity = _reduced ? 1 : veil * Ease(Math.Abs(seconds - 1.15) / .1);
            if (elapsed < 0) return;
            _committed = true;
            _pointer?.Capture(null);
            _source = new(Canvas.GetLeft(this), Canvas.GetTop(this), Width * _scale.ScaleX, Height * _scale.ScaleY);
            _radius = Glass.Radius * _scale.ScaleX;
        }
        if (!_reduced)
        {
            double fade = Ease(elapsed / .24);
            Prompt.Opacity = Trace.Opacity = Halo.Opacity = 1 - fade;
            Dim.Opacity = .69 + .31 * fade;
            _defocus.Radius = 2.5 + 10 * fade;
            if (_melt == null) Shell.Effect = _defocus;
            if (elapsed < .24) return;
            if (_melt == null)
            {
                _melt = new MusicMelt { IsHitTestVisible = false };
                layer.Children.Add(_melt);
                Hold.IsVisible = false;
                Shell.Effect = null;
            }
            _melt.Width = layer.Bounds.Width;
            _melt.Height = layer.Bounds.Height;
            double edge = BarEdge(window, layer);
            double travel = elapsed - .24;
            _melt.Show(_source, _radius, edge, Destination(window), travel);
            Opacity = Ease((travel - .95) / .22);
            if (travel < .92) return;
        }
        if (!Docked)
        {
            _landing = true;
            try { DockRequested?.Invoke(true); }
            finally { _landing = false; }
        }
        if (_reduced || !Docked || elapsed >= 1.41)
        {
            CancelHold();
        }
    }
}
