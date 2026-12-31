using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Machy.Core;
using Machy.Desktop.Services;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

public partial class MusicSettings : UserControl
{
    public MusicSettings() => InitializeComponent();
}

// A catalog entry supplies its own content and persistence. Placement and
// animation are shared and never have to start a second service or watcher.
public sealed record WidgetDefinition(string Title, string Description,
    Func<Control> Preview, string IdleMessage, Func<MainViewModel, Point?> Position, Func<MainViewModel, bool> Locked,
    Action<MainViewModel, Point> Save, Func<MainWindow, Control?> Current)
{
    public string DragLabel => $"Drag {Title}";
    public string AddLabel => $"Add {Title}";
    public string SettingsLabel => $"{Title} settings";
    public Control Sample => Preview();
    public MeterKind? Kind { get; init; }
    public string Format => Kind switch
    {
        MeterKind.Performance => "CPU   /   RAM",
        MeterKind.Keystrokes => "WASD",
        MeterKind.Mouse => "XY",
        _ => "MEDIA"
    };
    public double PreviewWidth => Kind switch
    {
        MeterKind.Mouse => 136, MeterKind.Keystrokes => 198, MeterKind.Performance => 270, _ => 310
    };

    private static WidgetDefinition Meter(MeterKind kind, string title, string description) =>
        new WidgetDefinition(title, description,
            () => new MeterWidget(kind, true), "",
            m => m.Meter(kind) is { Enabled: true, Desktop: null } o ? new Point(o.X, o.Y) : null,
            m => m.Meter(kind).Locked,
            (m, p) => m.SetMeter(kind, m.Meter(kind) with { Enabled = true, Desktop = null, X = p.X, Y = p.Y }),
            w => w.FloatingLayer.Children.OfType<MeterWidget>().FirstOrDefault(c => c.Kind == kind && !c.Sample))
        { Kind = kind };

    internal static readonly WidgetDefinition[] All =
    [
        new("Music Player", "Control playback on Windows",
            () =>
            {
                var sample = new MusicPlayer { IsHitTestVisible = false };
                sample.Configure(new MusicOptions(), true);
                sample.Shadow.BoxShadow = default;
                sample.Update(new Playback("Music Player", "Windows media", false, 72, 180,
                    DateTimeOffset.UtcNow, 0, true, true, true, true), null);
                return sample;
            },
            "Start playback in a Windows app to see it.",
            m => m.Music.Enabled && m.Music.Desktop == null && !m.Music.Docked ? new Point(m.Music.X, m.Music.Y) : null,
            m => m.Music.Locked,
            (m, p) => m.SetMusic(m.Music with { Enabled = true, Docked = false, Desktop = null, X = p.X, Y = p.Y }),
            w => w.FloatingLayer.Children.OfType<MusicPlayer>().FirstOrDefault(c => c.IsVisible && c.IsHitTestVisible)),
        Meter(MeterKind.Performance, "Performance", "Windows processor and memory"),
        Meter(MeterKind.Keystrokes, "Keystrokes", "Movement keys and space"),
        Meter(MeterKind.Mouse, "Mouse Motion", "Pointer direction and speed")
    ];
}

internal static class WidgetLayout
{
    public static Rect Room(Size area, Size widget) => new(8, 8, Math.Max(1, area.Width - widget.Width - 16),
        Math.Max(1, area.Height - widget.Height - 16));

    public static Point FreeSide(IEnumerable<Point> occupied)
    {
        Point[] sides = [new(1, .5), new(0, .5), new(.5, 1), new(.5, 0)];
        var counts = new int[sides.Length];
        foreach (var point in occupied)
            counts[Enumerable.Range(0, sides.Length).MinBy(i => ((Vector)(point - sides[i])).Length)]++;
        return sides[Array.IndexOf(counts, counts.Min())];
    }

    public static Point Relative(Rect room, Point point) =>
        new(Math.Clamp((point.X - room.X) / room.Width, 0, 1), Math.Clamp((point.Y - room.Y) / room.Height, 0, 1));

    public static Point Position(Rect room, Point fraction) =>
        new(room.X + fraction.X * room.Width, room.Y + fraction.Y * room.Height);
}

public partial class WidgetCatalog : UserControl
{
    private MainViewModel Model => (MainViewModel)DataContext!;
    private readonly WidgetDrag _drag = new();
    private Point? _start;
    private Control? _sample;
    private WidgetDefinition? _entry;
    private Point _restore;
    private bool _live;
    private int _generation;
    internal TimeProvider Clock { get; set; } = TimeProvider.System;
    private MainWindow Window => (MainWindow)TopLevel.GetTopLevel(this)!;

    private void EditDesktop(object? sender, RoutedEventArgs e) => Window.Desktops.Edit();

    public WidgetCatalog()
    {
        InitializeComponent();
        Cards.ItemsSource = WidgetDefinition.All;
        Cards.SizeChanged += (_, _) =>
        {
            if (Cards.ItemsPanelRoot is Avalonia.Controls.Primitives.UniformGrid grid)
                grid.Columns = Cards.Bounds.Width >= 720 ? 2 : 1;
        };
        Loaded += async (_, _) =>
        {
            int token = ++_wallpaperVersion;
            var paper = await Task.Run(WidgetWallpaper.Load);
            if (token != _wallpaperVersion || paper == null) { paper?.Dispose(); return; }
            _paper = paper;
            foreach (var sky in this.GetVisualDescendants().OfType<WidgetSky>())
            {
                sky.Wallpaper = paper;
                sky.InvalidateVisual();
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            Cancel();
            _wallpaperVersion++;
            foreach (var sky in this.GetVisualDescendants().OfType<WidgetSky>()) sky.Wallpaper = null;
            _paper?.Dispose();
            _paper = null;
        };
    }

    private int _wallpaperVersion;
    private Avalonia.Media.Imaging.Bitmap? _paper;
    private void ArrowEnter(object? sender, PointerEventArgs e) => SlideArrow((Button)sender!, 5);
    private void ArrowLeave(object? sender, PointerEventArgs e) => SlideArrow((Button)sender!, 0);
    private void SlideArrow(Button button, double to)
    {
        if (button.GetVisualDescendants().OfType<Glyph>().FirstOrDefault() is not { } arrow) return;
        double from = (arrow.RenderTransform as TranslateTransform)?.X ?? 0;
        var shift = new TranslateTransform(from, 0);
        arrow.RenderTransform = shift;
        var window = TopLevel.GetTopLevel(this);
        if (window == null || Model.ReducedMotion) { shift.X = 0; return; }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (arrow.RenderTransform != shift || !this.IsAttachedToVisualTree()) return;
            double t = Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 190);
            shift.X = to + (from - to) * Math.Pow(1 - t, 3);
            if (t < 1) window.RequestAnimationFrame(Frame);
        }
    }

    private void Details(object? sender, RoutedEventArgs e) => Open((WidgetDefinition)((Control)sender!).DataContext!);

    internal void Open(WidgetDefinition entry)
    {
        Cancel();
        Heading.Text = entry.Title;
        SettingsHost.Content = new WidgetStudio(Window, Model, entry);
        Library.IsVisible = false;
        Page.IsVisible = true;
        var studio = (WidgetStudio)SettingsHost.Content;
        studio.Sky.Wallpaper = _paper;
        Window.Motion.FlyIn(BackLink, 0);
        Window.Motion.FlyIn(Heading, 35);
        studio.Enter();
        Window.Scroll.Offset = default;
    }

    private void Back(object? sender, RoutedEventArgs e)
    {
        SettingsHost.Content = null;
        Page.IsVisible = false;
        Library.IsVisible = true;
        Window.Scroll.Offset = default;
        Window.Motion.FlyIn(Library.Children[0], 0);
        for (int i = 0; i < Cards.ItemCount; i++)
            if (Cards.ContainerFromIndex(i) is { } card) Window.Motion.FlyIn(card, 35 + 45 * i);
    }

    private bool Begin(WidgetDefinition entry)
    {
        if (entry.Locked(Model))
        {
            Feedback.Text = $"Unlock the position in {entry.Title} settings to move it.";
            return false;
        }
        Feedback.Text = "";
        _entry = entry;
        var original = entry.Current(Window);
        _live = original != null && entry.Position(Model) != null;
        if (_live)
        {
            // Move the existing control so artwork, marquee and progress stay live.
            _sample = original!;
            _restore = entry.Position(Model)!.Value;
        }
        else
        {
            _sample = entry.Preview();
            if (_sample is MeterWidget meter) meter.Resize(Model.Meter(meter.Kind).Large);
            Window.FloatingLayer.Children.Add(_sample);
        }
        _sample.IsHitTestVisible = false;
        return true;
    }

    private Size SampleSize
    {
        get
        {
            var scale = _sample!.RenderTransform as ScaleTransform;
            return new(_sample.Width * (scale?.ScaleX ?? 1), _sample.Height * (scale?.ScaleY ?? 1));
        }
    }

    private Rect Travel => WidgetLayout.Room(Window.FloatingLayer.Bounds.Size, SampleSize);

    private void Position(Point fraction)
    {
        var at = WidgetLayout.Position(Travel, fraction);
        Canvas.SetLeft(_sample!, at.X);
        Canvas.SetTop(_sample!, at.Y);
    }

    private void Cancel()
    {
        _drag.Cancel();
        _generation++;
        if (_sample?.Parent is Canvas layer)
        {
            if (_live && TopLevel.GetTopLevel(_sample) is WidgetWindow) _sample.IsHitTestVisible = true;
            else if (_live)
            {
                var origin = WidgetLayout.Position(WidgetLayout.Room(layer.Bounds.Size, SampleSize), _restore);
                Canvas.SetLeft(_sample, origin.X);
                Canvas.SetTop(_sample, origin.Y);
                _sample.IsHitTestVisible = true;
            }
            else layer.Children.Remove(_sample);
        }
        _live = false;
        _sample = null;
        _entry = null;
        _start = null;
    }

    private void Finish(Point fraction)
    {
        var entry = _entry!;
        Cancel();
        entry.Save(Model, fraction);
        if (entry.Position(Model) == fraction)
            Feedback.Text = entry.Current(Window) == null
                ? $"{entry.Title} added. {entry.IdleMessage}"
                : $"{entry.Title} placed.";
    }

    private void Add(object? sender, RoutedEventArgs e)
    {
        Cancel();
        var entry = (WidgetDefinition)((Control)sender!).DataContext!;
        if (!Begin(entry)) return;
        var target = WidgetLayout.FreeSide(WidgetDefinition.All.Where(item => item != entry)
            .Select(item => item.Position(Model)).OfType<Point>());
        // Leave the rail and title buttons accessible on automatic placement.
        // Manual dragging still has access to the whole canvas.
        if (target.X == 0) target = new Point(Math.Min(.4, (Window.Sidebar.Bounds.Right + 8) / Travel.Width), .5);
        if (target.Y == 0) target = new Point(.5, Math.Min(.4, Window.TopBar.Bounds.Height / Travel.Height));
        if (Model.ReducedMotion) { Finish(target); return; }
        int generation = _generation;
        var start = Clock.GetTimestamp();
        Point center = new(.5, .5);
        Position(center);
        Window.RequestAnimationFrame(Animate);
        void Animate(TimeSpan time)
        {
            if (_generation != generation) return;
            double t = Math.Min(1, Clock.GetElapsedTime(start).TotalSeconds / .48);
            if (t == 1 || Model.ReducedMotion) { Finish(target); return; }
            Position(center + (target - center) * (t * t * (3 - 2 * t)));
            Window.RequestAnimationFrame(Animate);
        }
    }

    private void StartDrag(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Cancel();
        _start = e.GetPosition(Window.FloatingLayer);
        e.Pointer.Capture((Control)sender!);
        e.Handled = true;
    }

    private Point DropPoint(PointerEventArgs e) => WidgetLayout.Relative(Travel,
        e.GetPosition(Window.FloatingLayer) - new Vector(SampleSize.Width / 2, SampleSize.Height / 2));

    private void MoveDrag(object? sender, PointerEventArgs e)
    {
        if (_start is not { } start) return;
        if (_sample == null)
        {
            if (((Vector)(e.GetPosition(Window.FloatingLayer) - start)).Length < 5) return;
            var entry = (WidgetDefinition)((Control)sender!).DataContext!;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && !entry.Locked(Model))
            {
                var cursor = Window.PointToScreen(e.GetPosition(Window));
                _start = null;
                e.Pointer.Capture(null);
                Window.Desktops.Edit();
                if (Window.Desktops.Editor is { } session)
                    session.At(cursor).StartPlacement(entry, cursor);
                e.Handled = true;
                return;
            }
            if (!Begin(entry)) { _start = null; return; }
        }
        Position(DropPoint(e));
        _drag.Move(Window, _sample!, Window.PointToScreen(e.GetPosition(Window)),
            new(SampleSize.Width / 2, SampleSize.Height / 2), SampleSize);
    }

    private void Drop(object? sender, PointerReleasedEventArgs e)
    {
        if (_start != null)
        {
            if (_sample != null)
            {
                if (_drag.Drop(Window, _entry!.Kind, SampleSize)) Cancel();
                else Finish(DropPoint(e));
            }
            else Open((WidgetDefinition)((Control)sender!).DataContext!);
        }
        e.Pointer.Capture(null);
    }

    private void Lost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_start != null) Cancel();
    }
}
