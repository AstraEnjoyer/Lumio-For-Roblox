using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Machy.Core;

namespace Machy.Desktop.Views;

public partial class HudEditor : Window
{
    private readonly HudSession _session = null!;
    internal HudDisplay Display { get; }
    private readonly Dictionary<HudItem, Viewbox> _faces = [];
    private readonly Guides _guides;
    private readonly Border _frame = new() { BorderThickness = new(2), CornerRadius = new(28), IsHitTestVisible = false };
    private readonly Border _handle = new() { Width = 20, Height = 20, CornerRadius = new(10),
        BorderBrush = Brushes.White, BorderThickness = new(2), Cursor = new(StandardCursorType.BottomRightCorner) };
    private readonly HudTransition _commands = null!, _library = null!, _preferences = null!,
        _grid = null!, _header = null!, _footer = null!, _selection = null!;
    private HudItem? _drag;
    private Point _grab;
    private bool _resizing;
    private double? _x, _y;

    public HudEditor()
    {
        InitializeComponent();
        _guides = new Guides(this);
    }

    internal HudEditor(HudSession session, HudDisplay display) : this()
    {
        _session = session;
        Display = display;
        SyncTheme();
        Width = display.Size.Width;
        Height = display.Size.Height;
        Position = display.Area.Position;
        Choices.MaxHeight = Math.Clamp(Height - 300, 105, 360);
        Brand.IsVisible = Width >= 580;
        Label.IsVisible = Width >= 585;
        var grid = new PlacementGrid { IsHitTestVisible = false };
        grid.Resources["Ink"] = Brushes.White;
        Backdrop.Children.Add(grid);
        _grid = new(session.Main, grid);
        Backdrop.Children.Add(_guides);
        Stage.Children.Add(_frame);
        Stage.Children.Add(_handle);
        _frame.ZIndex = 2;
        _handle.ZIndex = 3;
        var arrow = new RotateTransform(180);
        Chevron.RenderTransform = arrow;
        _commands = new(session.Main, Commands, horizontal: true, arrow: arrow);
        _library = new(session.Main, Library);
        _preferences = new(session.Main, Preferences);
        _header = new(session.Main, Header);
        _footer = new(session.Main, Footer);
        _selection = new(session.Main, Selection, horizontal: true);
        Choices.AddHandler(PointerWheelChangedEvent, Wheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Choices.AddHandler(PointerPressedEvent, (_, _) => _scrolling = false, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Add.Click += (_, _) => ShowLibrary(false);
        Find.Click += (_, _) => ShowLibrary(true);
        Query.TextChanged += (_, _) => Filter();
        Options.Click += (_, _) =>
        {
            _library.Show(false);
            _preferences.Show(!_preferences.Open);
        };
        Fold.Click += (_, _) =>
        {
            Dismiss();
            _commands.Show(!_commands.Open);
        };
        Settings.Changed += options => { session.Options = options; session.Refresh(); };
        Cancel.Click += (_, _) => session.Finish();
        Save.Click += (_, _) => session.Save();
        Smaller.Click += (_, _) => SizeStep(-1);
        Larger.Click += (_, _) => SizeStep(1);
        Pin.Click += (_, _) =>
        {
            if (session.Selected is not { Locked: false, Position: { } pos } item) return;
            item.Position = pos with { Pinned = !pos.Pinned };
            item.Changed = true;
            session.Refresh();
        };
        AddHandler(PointerMovedEvent, ResumePlacement, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, _) => session.PendingPlacement = null, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Stage.PointerPressed += Begin;
        Stage.PointerMoved += Drag;
        Stage.PointerReleased += (_, e) => e.Pointer.Capture(null);
        Stage.PointerCaptureLost += (_, _) => EndDrag();
        AddHandler(KeyDownEvent, Keys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Opened += (_, _) => Fade(true);
        Closing += (_, e) =>
        {
            if (!session.Editors.Contains(this) || e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            Dispatcher.UIThread.Post(() => { if (session.Editors.Contains(this)) session.Finish(); });
        };
    }

    private int _fadeVersion;
    internal void Fade(bool entering, Action? done = null)
    {
        int version = ++_fadeVersion;
        double from = entering ? 0 : Root.Opacity;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (version != _fadeVersion) return;
            double t = !IsVisible || _session.Model.ReducedMotion ? 1 :
                Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 155);
            Root.Opacity = entering ? 1 - Math.Pow(1 - t, 3) : from * (1 - t * t);
            if (t < 1) RequestAnimationFrame(Frame);
            else done?.Invoke();
        }
    }

    internal void SyncTheme()
    {
        RequestedThemeVariant = _session.Main.ActualThemeVariant;
        foreach (var resource in _session.Main.Resources) Resources[resource.Key] = resource.Value;
        _frame.BorderBrush = _handle.Background = (IBrush)Resources["SolidAccent"]!;
        Classes.Set("motion", !_session.Model.ReducedMotion);
    }

    internal Rect Face(HudItem item) => Display.Face(item.Position!, item.Size);

    internal void ShowLibrary(bool focus)
    {
        _preferences.Show(false);
        _library.Show(true);
        Query.Text = "";
        Choices.Offset = default;
        Filter();
        if (focus) Query.Focus();
    }

    private bool _scrolling;
    private double _destination;
    private int _wheelVersion;

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if (_session.Model.ReducedMotion || e.Delta.Y == 0 || e.KeyModifiers != KeyModifiers.None) return;
        var limit = Math.Max(0, Choices.Extent.Height - Choices.Viewport.Height);
        if (limit == 0) return;
        double from = Choices.Offset.Y, delta = -e.Delta.Y * 72;
        // Accumulate wheel ticks, dropping the old destination on reversal.
        double origin = _scrolling && (_destination - from) * delta > 0 ? _destination : from;
        _destination = Math.Clamp(origin + delta, 0, limit);
        _scrolling = e.Handled = true;
        int version = ++_wheelVersion;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (!_scrolling || version != _wheelVersion) return;
            double t = _session.Model.ReducedMotion || !_library.Open ? 1 :
                Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 195);
            Choices.Offset = new Vector(0, _destination + (from - _destination) * Math.Pow(1 - t, 3));
            if (t < 1) RequestAnimationFrame(Frame);
            else _scrolling = false;
        }
    }

    private void Filter()
    {
        _scrolling = false;
        Choices.Offset = default;
        Results.Children.Clear();
        foreach (var item in _session.Items)
        {
            var name = item.Definition.Title;
            if (!name.Contains(Query.Text?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)) continue;
            var row = new Grid { ColumnDefinitions = new("108,*,Auto"), ColumnSpacing = 10 };
            var preview = new Viewbox { Child = Preview(item), IsHitTestVisible = false, Margin = new(4) };
            var tile = new Border { Height = 56, CornerRadius = new(13), Child = preview };
            tile.Bind(Border.BackgroundProperty, this.GetResourceObservable("WidgetBar"));
            row.Children.Add(tile);
            var status = new TextBlock { Text = item.Locked ? "Locked" : item.Position == null ? "Add" : "Select",
                VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = (IBrush)Resources["Accent"]! };
            Grid.SetColumn(status, 2);
            var title = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(title, 1);
            row.Children.Add(title);
            row.Children.Add(status);
            var button = new Button { Content = row, Height = 68, Padding = new(6), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, IsEnabled = !item.Locked || item.Position != null };
            button.Classes.Add("hud");
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) =>
            {
                Dismiss();
                _session.Add(this, item);
            };
            Results.Children.Add(button);
        }
        NoMatch.IsVisible = Results.Children.Count == 0;
    }

    private Control Preview(HudItem item)
    {
        var preview = item.Definition.Sample;
        if (preview is MeterWidget sample) sample.Configure(_session.Model.Meter(sample.Kind) with { Large = item.Large });
        if (preview is MusicPlayer music)
            music.Configure(_session.Model.Music with { Enabled = true, HidePaused = false, Docked = false, Size = 100 }, true);
        return preview;
    }

    private void Dismiss()
    {
        _library.Show(false);
        _preferences.Show(false);
        Stage.Focus();
    }

    internal void ShowError(string? message)
    {
        Hint.Text = message ?? "Could not save the layout.";
        Message.IsVisible = true;
    }

    internal void Refresh()
    {
        _grid.Show(_session.Options.Grid);
        Settings.Update(_session.Options);
        var current = _session.On(this).ToArray();
        foreach (var pair in _faces) pair.Value.IsVisible = current.Contains(pair.Key);
        foreach (var item in current)
        {
            if (!_faces.TryGetValue(item, out var box))
            {
                var preview = Preview(item);
                _faces[item] = box = new Viewbox { Child = preview, Cursor = new(item.Locked ? StandardCursorType.No : StandardCursorType.SizeAll) };
                AutomationProperties.SetName(box, item.Definition.Title);
                Stage.Children.Add(box);
                if (item.Changed) WidgetMotion.Transition(_session.Main, box, true);
            }
            box.IsVisible = true;
            box.ZIndex = item == _session.Selected ? 1 : 0;
            if (box.Child is MeterWidget meter && meter.Width != item.Size.Width) meter.Configure(_session.Model.Meter(meter.Kind) with { Large = item.Large });
            Place(box, Face(item));
        }

        var selected = current.FirstOrDefault(i => i == _session.Selected);
        _frame.IsVisible = selected != null;
        _handle.IsVisible = selected is { Locked: false };
        if (selected != null)
        {
            var rect = Face(selected);
            Place(_frame, rect.Inflate(4));
            Place(_handle, new(rect.Right - 8, rect.Bottom - 8, 20, 20));
            Label.Text = selected.Definition.Title;
            Pin.Content = selected.Position!.Pinned ? "Pinned" : "Pin";
            Pin.Background = selected.Position.Pinned ? (IBrush)Resources["Active"]! : Brushes.Transparent;
            bool music = selected.Definition.Kind == null;
            SizeLabel.Text = music ? $"{selected.Percent}%" : selected.Large ? "Large" : "Small";
            Smaller.IsEnabled = music ? selected.Percent > 80 : selected.Large;
            Larger.IsEnabled = music ? selected.Percent < 120 : !selected.Large;
            var grip = new Rect(rect.Center.X - 68, rect.Top - 42, 136, 36);
            Hint.Text = selected.Locked ? "Unlock this widget in Settings to move it."
                : current.Any(i => i != selected && grip.Intersects(Face(i))) ? "Tight spacing above this widget. Its toolbar may move."
                : music ? "Preview only · Music Player appears during playback" : "Arrow keys to nudge  ·  Hold Alt to move freely";
        }
        else Hint.Text = current.Length == 0 ? "Choose Add HUD to place a widget" : "Drag a widget to move it  ·  Esc to cancel";
        _selection.Show(selected != null);
        if (selected != null) Selection.IsEnabled = !selected.Locked;
        Message.IsVisible = true;
        _guides.InvalidateVisual();
    }

    private static void Place(Control control, Rect rect)
    {
        Canvas.SetLeft(control, rect.X);
        Canvas.SetTop(control, rect.Y);
        control.Width = rect.Width;
        control.Height = rect.Height;
    }

    internal void StartPlacement(WidgetDefinition entry, PixelPoint cursor)
    {
        foreach (var editor in _session.Editors) editor.Dismiss();
        var item = _session.Items.Single(i => i.Definition == entry);
        _session.Add(this, item);
        Activate();
        var center = new Vector(item.Size.Width / 2, item.Size.Height / 2);
        Move(item, Display.Local(cursor) - center, _session.Options.Snap);
        _session.PendingPlacement = item;
    }

    private void ResumePlacement(object? sender, PointerEventArgs e)
    {
        if (_session.PendingPlacement is not { } item) return;
        _session.PendingPlacement = null;
        if (!e.GetCurrentPoint(Stage).Properties.IsLeftButtonPressed) return;
        _drag = item;
        _resizing = false;
        _grab = new(item.Size.Width / 2, item.Size.Height / 2);
        e.Pointer.Capture(Stage);
        Drag(sender, e);
        e.Handled = true;
    }

    private void Begin(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Stage).Properties.IsLeftButtonPressed) return;
        _session.PendingPlacement = null;
        Dismiss();
        var point = e.GetPosition(Stage);
        _resizing = e.Source == _handle;
        var item = _resizing ? _session.Selected : _session.On(this)
            .OrderByDescending(i => _faces[i].ZIndex).FirstOrDefault(i => Face(i).Contains(point));
        _session.Select(item);
        if (item == null || item.Locked) return;
        _drag = item;
        _grab = point - Face(item).Position;
        e.Pointer.Capture(Stage);
        e.Handled = true;
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        if (_drag is not { } item || e.Pointer.Captured != Stage) return;
        if (!e.GetCurrentPoint(Stage).Properties.IsLeftButtonPressed)
        {
            e.Pointer.Capture(null);
            return;
        }
        var point = e.GetPosition(Stage);
        if (_resizing)
        {
            var width = point.X - Face(item).X;
            if (item.Definition.Kind is { } kind)
                item.Large = width * 100 / _session.Model.Meter(kind).Scale > (MeterWidget.FaceSize(kind, true).Width + MeterWidget.FaceSize(kind, false).Width) / 2;
            else item.Percent = Math.Clamp((int)Math.Round(width * 100 / (_session.Model.Music.Expanded ? 320 : 366)), 80, 120);
            Move(item, Face(item).Position, false);
            return;
        }
        var pixel = this.PointToScreen(point);
        var target = _session.At(pixel);
        foreach (var editor in _session.Editors)
        {
            editor._x = editor._y = null;
            editor._header.Show(false);
            editor._footer.Show(false);
        }
        target.Move(item, target.Display.Local(pixel) - _grab, _session.Options.Snap && !e.KeyModifiers.HasFlag(KeyModifiers.Alt));
    }

    private void EndDrag()
    {
        if (_drag == null) return;
        _drag = null;
        foreach (var editor in _session.Editors)
        {
            editor._x = editor._y = null;
            editor._header.Show(true);
            editor._footer.Show(true);
            editor._guides.InvalidateVisual();
        }
    }

    private void Move(HudItem item, Point point, bool snap)
    {
        if (snap)
        {
            var others = _session.On(this).Where(i => i != item).Select(Face).ToArray();
            var x = HudDisplay.Snap(point.X, item.Size.Width, Display.Size.Width,
                others.Select(r => (r.Left, r.Right)), _session.Options.Spacing);
            var y = HudDisplay.Snap(point.Y, item.Size.Height, Display.Size.Height,
                others.Select(r => (r.Top, r.Bottom)), _session.Options.Spacing);
            point = new(x.Start, y.Start);
            _x = x.Guide;
            _y = y.Guide;
        }
        item.Position = Display.Position(point, item.Size, item.Position!.Pinned);
        item.Changed = true;
        _session.Refresh();
    }

    private void SizeStep(int step)
    {
        if (_session.Selected is not { Locked: false } item) return;
        var point = Face(item).Position;
        if (item.Definition.Kind == null) item.Percent = Math.Clamp(item.Percent + step * 5, 80, 120);
        else item.Large = step > 0;
        Move(item, point, false);
        if (_faces.TryGetValue(item, out var face)) OverlaySurface.Reveal(this, face.Child!, _session.Main);
    }

    private void Keys(object? sender, KeyEventArgs e)
    {
        if (_session.Finishing) { e.Handled = true; return; }
        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control) && _drag == null)
        {
            e.Handled = true;
            _session.Save();
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _session.Finish();
            return;
        }
        if (e.Key == Key.Enter && _library.Open && Query.IsFocused)
        {
            if (Results.Children.OfType<Button>().FirstOrDefault(b => b.IsEnabled) is { } button)
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            e.Handled = true;
            return;
        }
        if (_library.Open || _preferences.Open || _session.Selected is not { Locked: false } item ||
            !_session.On(this).Contains(item)) return;
        Vector delta = e.Key switch
        {
            Key.Left => new(-1, 0), Key.Right => new(1, 0), Key.Up => new(0, -1), Key.Down => new(0, 1), _ => default
        };
        if (delta == default) return;
        Move(item, Face(item).Position + delta * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1), false);
        e.Handled = true;
    }

    private sealed class Guides(HudEditor editor) : Control
    {
        public override void Render(DrawingContext context)
        {
            var size = Bounds.Size;
            var accent = new Pen((IBrush)editor.Resources["WidgetAccent"]!, 2);
            if (editor._x is double left) context.DrawLine(accent, new(left, 0), new(left, size.Height));
            if (editor._y is double top) context.DrawLine(accent, new(0, top), new(size.Width, top));
        }
    }
}
