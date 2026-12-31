using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// The meter's HWND is entirely passive. Only this small owned window takes input.
internal sealed class MeterToolbar : Window
{
    private const int Length = 136, Thickness = 36;
    private readonly RotateTransform _turn = new(), _upright = new();
    private readonly StackPanel _row;
    private readonly MainWindow _main;
    private PixelRect? _destination;
    private int _generation;
    private long _lastDrag;
    private readonly WidgetDrag _drag = new();
    private readonly Border _grip;
    private bool _locked;
    private Point? _grab;
    private PixelPoint _start, _barStart;

    internal MeterToolbar(WidgetWindow owner, Control widget, Border bar)
    {
        var main = _main = owner.Main;
        var model = (MainViewModel)main.DataContext!;
        var kind = (widget as MeterWidget)?.Kind;
        Title = owner.Title + " controls";
        WidgetGlass.CopyPalette(main, this);
        OverlaySurface.HideFromSwitcher(this);
        SystemDecorations = SystemDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowActivated = ShowInTaskbar = CanResize = false;
        TransparencyLevelHint = OverlaySurface.Backdrops;
        Background = TransparencyBackgroundFallback = Brushes.Transparent;
        // Give the capsule room to turn without resizing the HWND every frame.
        // Only the visible capsule participates in Windows hit testing.
        Width = Height = Length;
        bar.Width = Length;
        bar.Height = Thickness;
        bar.RenderTransform = _turn;
        _row = (StackPanel)bar.Child!;
        foreach (var button in _row.Children.OfType<Button>()) button.RenderTransform = _upright;
        Content = new Grid { Children = { bar } };
        Opened += (_, _) => { Shape(); OverlaySurface.Reveal(this, bar, main); };
        ScalingChanged += (_, _) => Shape();
        Closed += (_, _) => _generation++;

        _grip = new Border
        {
            Width = 28, Height = 30, Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M1 1h3v3H1Z M7 1h3v3H7Z M1 7h3v3H1Z M7 7h3v3H7Z M1 13h3v3H1Z M7 13h3v3H7Z"),
                Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        AutomationProperties.SetName(_grip, "Move widget");
        ToolTip.SetTip(_grip, "Drag to move or return to Machy");
        _row.Children.Insert(0, _grip);
        var remove = new MenuItem { Header = "Remove widget" };
        remove.Click += (_, _) =>
        {
            if (kind is { } k) model.SetMeter(k, model.Meter(k) with { Enabled = false });
            else model.MusicEnabled = false;
        };
        var edit = new MenuItem { Header = "Edit desktop HUD" };
        edit.Click += (_, _) => main.Desktops.Edit();
        _grip.ContextMenu = new ContextMenu { Items = { edit, remove } };

        // Both borderless windows use physical desktop origins. Their local
        // coordinates may be in different DPI scales at a monitor boundary.
        PixelPoint ScreenPoint(PointerEventArgs e) => Position + PixelPoint.FromPoint(e.GetPosition(this), RenderScaling);

        _grip.PointerPressed += (_, e) =>
        {
            if ((kind is { } k ? model.Meter(k).Locked : model.MusicLocked) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (widget is MeterWidget meter) meter.FinishEntry();
            _generation++;
            _destination = null;
            _lastDrag = 0;
            _row.Effect = null;
            _start = ScreenPoint(e);
            _barStart = Position;
            _grab = (_start - owner.Position).ToPoint(owner.RenderScaling) - new Vector(WidgetWindow.Inset, WidgetWindow.Header);
            e.Pointer.Capture(_grip);
            e.Handled = true;
        };
        _grip.PointerMoved += (_, e) =>
        {
            if (_grab is not { } grab) return;
            var cursor = ScreenPoint(e);
            var delta = cursor - _start;
            if (!_drag.Active && Math.Abs(delta.X) < 3 && Math.Abs(delta.Y) < 3) return;
            if (!_drag.Active && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                _grab = null;
                e.Pointer.Capture(null);
                main.Desktops.Edit();
                if (main.Desktops.Editor is { } session)
                    session.At(cursor).StartPlacement(WidgetDefinition.All.Single(w => w.Kind == kind), cursor);
                return;
            }
            _drag.Move(main, widget, cursor, grab, owner.BodySize);
            if (Position != _barStart + delta)
            {
                Position = _barStart + delta;
                if (main.Motion.BlurScale > 0)
                {
                    bool idle = _lastDrag == 0;
                    _lastDrag = Stopwatch.GetTimestamp();
                    if (idle) FadeDragBlur(_generation);
                }
            }
        };
        _grip.PointerReleased += (_, e) =>
        {
            if (_grab == null || e.InitialPressMouseButton != MouseButton.Left) return;
            _grab = null;
            e.Pointer.Capture(null);
            _drag.Drop(main, kind, owner.BodySize);
            main.Desktops.ArrangeBars();
        };
        _grip.PointerCaptureLost += (_, _) =>
        {
            if (_grab == null) return;
            _grab = null;
            _drag.Cancel();
            main.Desktops.ArrangeBars();
        };
    }

    internal void SetLocked(bool locked)
    {
        if (_locked == locked) return;
        _locked = locked;
        _grip.Opacity = locked ? .4 : 1;
        _grip.Cursor = new Cursor(locked ? StandardCursorType.No : StandardCursorType.SizeAll);
        ToolTip.SetTip(_grip, locked ? "Unlock position in widget settings" : "Drag to move or return to Machy");
    }

    private void Shape() => OverlaySurface.ShapeToolbar(this, Length, Thickness, _turn.Angle);

    private void FadeDragBlur(int generation)
    {
        void Frame(TimeSpan _)
        {
            if (_generation != generation) return;
            double remaining = Math.Max(0, 1 - Stopwatch.GetElapsedTime(_lastDrag).TotalMilliseconds / 120);
            _main.Motion.Soften(_row, 4 * remaining * remaining);
            if (_row.Effect != null) RequestAnimationFrame(Frame);
            else _lastDrag = 0;
        }
        Frame(default);
    }

    internal void Place(WidgetWindow owner, PixelRect area, List<PixelRect> occupied)
    {
        int Px(double value) => (int)Math.Round(value * owner.RenderScaling);
        if (_grab != null)
        {
            int inset = Px((Length - Thickness) / 2);
            occupied.Add(_turn.Angle < 45
                ? new(Position.X, Position.Y + inset, Px(Length), Px(Thickness))
                : new(Position.X + inset, Position.Y, Px(Thickness), Px(Length)));
            return;
        }
        var target = FindSpace(owner.Occupied, new PixelSize(Px(Length), Px(Thickness)), area, occupied, Px(6));
        // Reserve the destination immediately, even while another bar is moving.
        occupied.Add(target);
        MoveTo(target);
    }

    internal void MoveTo(PixelRect target)
    {
        if (_destination == target && IsVisible) return;
        _destination = target;
        var start = Position;
        var from = _turn.Angle;
        double angle = target.Height > target.Width ? 90 : 0;
        int half = Math.Max(target.Width, target.Height) / 2;
        var end = target.Center - new PixelPoint(half, half);
        int generation = ++_generation;
        var model = (MainViewModel)_main.DataContext!;
        long began = Stopwatch.GetTimestamp();

        void Frame(TimeSpan _)
        {
            if (generation != _generation) return;
            double t = !IsVisible || model.ReducedMotion ? 1 :
                Math.Min(1, Stopwatch.GetElapsedTime(began).TotalMilliseconds / 230);
            double ease = t * t * (3 - 2 * t);
            var next = new PixelPoint((int)Math.Round(start.X + (end.X - start.X) * ease),
                                      (int)Math.Round(start.Y + (end.Y - start.Y) * ease));
            if (Position != next) Position = next;
            double turn = from + (angle - from) * ease;
            if (_turn.Angle != turn)
            {
                _turn.Angle = turn;
                _upright.Angle = -turn;
                Shape();
            }
            _main.Motion.Soften(_row, 32 * t * (1 - t));
            if (t < 1) RequestAnimationFrame(Frame);
        }
        if (start == end && from == angle) _row.Effect = null;
        else Frame(default);
    }

    internal static PixelRect FindSpace(PixelRect body, PixelSize size, PixelRect area, List<PixelRect> occupied, int gap)
    {
        PixelRect Fit(int x, int y, int w, int h) =>
            new(WidgetWindow.Clamp(new(x, y), area, new(w, h), 1), new PixelSize(w, h));
        bool Clear(PixelRect candidate) => !occupied.Any(r => r.Intersects(candidate));

        int length = size.Width, thickness = size.Height;
        int x = body.Center.X - length / 2, y = body.Center.Y - length / 2;
        var above = Fit(x, body.Y - gap - thickness, length, thickness);
        if (Clear(above)) return above;
        var right = Fit(body.Right + gap, y, thickness, length);
        if (Clear(right)) return right;
        var left = Fit(body.X - gap - thickness, y, thickness, length);
        if (Clear(left)) return left;
        var below = Fit(x, body.Bottom + gap, length, thickness);
        if (Clear(below)) return below;

        // Tight stacks can block all four edges. Try offsets around neighbouring
        // windows in both orientations before giving up the preferred location.
        var best = above;
        double distance = double.PositiveInfinity;
        foreach (bool vertical in new[] { false, true })
        {
            int w = vertical ? thickness : length, h = vertical ? length : thickness;
            var xs = new List<int> { body.Center.X - w / 2 };
            var ys = new List<int> { body.Center.Y - h / 2 };
            foreach (var r in occupied)
            {
                xs.Add(r.Right + gap);
                xs.Add(r.X - w - gap);
                ys.Add(r.Bottom + gap);
                ys.Add(r.Y - h - gap);
            }
            foreach (int cx in xs)
            foreach (int cy in ys)
            {
                var candidate = Fit(cx, cy, w, h);
                if (!Clear(candidate)) continue;
                var delta = candidate.Center - body.Center;
                double score = (double)delta.X * delta.X + (double)delta.Y * delta.Y;
                if (score >= distance) continue;
                distance = score;
                best = candidate;
            }
        }
        return best;
    }
}
