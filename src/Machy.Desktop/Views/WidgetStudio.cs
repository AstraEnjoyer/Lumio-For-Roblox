using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Machy.Core;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// One preview and one set of controls, rearranged in place as space changes.
internal sealed class WidgetStudio : Panel
{
    private readonly MainViewModel _model;
    private readonly MainWindow _window;
    private bool Expressive => _window.ExpressivePreview != null;
    private readonly WidgetDefinition _entry;
    private readonly Control _sample;
    private readonly Viewbox _stage = new() { ClipToBounds = false, IsHitTestVisible = false };
    private readonly TextBlock _state = new() { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Rotate3DTransform _tilt = new() { Depth = 740 };
    private readonly TranslateTransform _lift = new();
    internal WidgetSky Sky { get; } = new() { Opacity = .56 };
    private readonly Border _scene;
    private readonly Grid _holder = new();
    private readonly List<(Border Card, Point Target)> _cards = [];
    private readonly List<Action> _sync = [];
    private bool _updating;
    private readonly Guides _guides;
    private double _size = 1;
    private sealed class Guides(WidgetStudio owner) : Control
    {
        public override void Render(DrawingContext context) => owner.DrawGuides(context);
    }
    private int _focus = -1;
    private double _x, _y;
    private bool _pending;

    internal WidgetStudio(MainWindow window, MainViewModel model, WidgetDefinition entry)
    {
        _model = model;
        _window = window;
        _entry = entry;
        _sample = entry.Sample;
        Sky.DataContext = entry;
        _scene = new Border
        {
            Child = Sky, IsHitTestVisible = false, ClipToBounds = true, CornerRadius = new(42),
            OpacityMask = new RadialGradientBrush
            {
                GradientStops = [new(Colors.Black, 0), new(Color.Parse("#AF000000"), .58), new(Colors.Transparent, 1)]
            }
        };
        _holder.Children.Add(_sample);
        _stage.Child = _holder;
        _stage.RenderTransform = new TransformGroup { Children = { _tilt, _lift } };
        Children.Add(_scene);
        Children.Add(_stage);
        Children.Add(_state);
        Children.Add(_guides = new Guides(this) { IsHitTestVisible = false });
        if (Expressive)
        {
            _guides.IsVisible = false;
            _scene.OpacityMask = null;
            _scene.CornerRadius = new(36);
            Sky.Opacity = 1;
            _state.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("Secondary"));
        }
        Background = Brushes.Transparent;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        MaxWidth = 1140;
        if (entry.Kind is { } kind)
        {
            MeterOptions Read() => model.Meter(kind);
            Toggle("Show widget", "Monitor", () => Read().Enabled,
                on => model.SetMeter(kind, Read() with { Enabled = on }), new(.1, .35));
            Toggle("Large size", "Restore", () => Read().Large,
                on => model.SetMeter(kind, Read() with { Large = on }), new(.91, .64));
            Toggle("Lock position", "Panel", () => Read().Locked,
                on => model.SetMeter(kind, Read() with { Locked = on }), new(.22,.9));
            Slider("Widget scale", "Sliders", 75, 150, () => Read().Scale,
                value => model.SetMeter(kind, Read() with { Scale = (int)value }), new(.85,.85));
            Toggle("Solid background", "Layers", () => Read().Solid,
                on => model.SetMeter(kind, Read() with { Solid = on }), new(.08,.62));
            Toggle("Accent border", "Star", () => Read().AccentBorder,
                on => model.SetMeter(kind, Read() with { AccentBorder = on }), new(.92,.27));
            if (kind == MeterKind.Clock)
                Toggle("12-hour time", "History", () => Read().TwelveHour,
                    on => model.SetMeter(kind, Read() with { TwelveHour = on }), new(.22,.18));
            if (kind == MeterKind.Weather)
            {
                var city = new TextBox { Text = Read().City, MaxLength = 80, Watermark = "City", MinWidth = 70 };
                AutomationProperties.SetName(city, "Weather city");
                var save = new Button { Content = "Set", Padding = new(9, 6) };
                save.Click += (_, _) => model.SetMeter(kind, Read() with { City = city.Text?.Trim() ?? "" });
                var form = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4 };
                Grid.SetColumn(save, 1);
                form.Children.Add(city);
                form.Children.Add(save);
                var content = new StackPanel { Spacing = 2, Children =
                    { new TextBlock { Text = "City sent to Open-Meteo", FontSize = 11 }, form } };
                Card("", "Globe", content, new(.12,.23));
                Toggle("Fahrenheit", "Sun", () => Read().Fahrenheit,
                    on => model.SetMeter(kind, Read() with { Fahrenheit = on }), new(.9,.62));
            }
        }
        else
        {
            Toggle("Show music player", "Music", () => model.MusicEnabled, v => model.MusicEnabled = v, new(.06,.3));
            Toggle("Hide when paused", "Playing", () => model.MusicHidePaused, v => model.MusicHidePaused = v, new(.8,.4));
            Toggle("Scroll long titles and artists", "Arrow", () => model.MusicMarquee, v => model.MusicMarquee = v, new(.32,.37));
            Toggle("Start expanded", "Restore", () => model.MusicExpanded, v => model.MusicExpanded = v, new(.95,.18));
            Slider("Cover tint", "Sun", 0, 100, () => model.MusicTint, v => model.MusicTint = v, new(.15,.58));
            Slider("Player size", "Sliders", 80, 120, () => model.MusicSize, v => model.MusicSize = v, new(.96,.68));
            Toggle("Lock position", "Panel", () => model.MusicLocked, v => model.MusicLocked = v, new(.16,.9));
            var reset = new Button { Content = "Reset position", Command = model.ResetMusicPositionCommand,
                Background = Brushes.Transparent, Padding = new(4), HorizontalAlignment = HorizontalAlignment.Stretch };
            Card("", "Refresh", reset, new(.87,.9));
        }
        PointerMoved += (_, e) =>
        {
            var at = e.GetPosition(this);
            Aim(at.X / Bounds.Width - .5, at.Y / Bounds.Height - .5);
        };
        PointerExited += (_, _) => Aim(0,0);
        AttachedToVisualTree += (_, _) =>
        {
            model.PropertyChanged += Changed;
            Refresh(false);
        };

        DetachedFromVisualTree += (_, _) => model.PropertyChanged -= Changed;
    }

    internal void Enter()
    {
        _window.Motion.FlyIn(_scene, 35);
        _window.Motion.FlyIn(_holder, 60);
        _window.Motion.FlyIn(_state, 110);
        _window.Motion.FlyIn(_guides, 145);
        for (int i = 0; i < _cards.Count; i++) _window.Motion.FlyIn(_cards[i].Card, 80 + 30 * i);
    }

    private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ReducedMotion)) { Aim(0,0); Refresh(false); }
        else if (e.PropertyName == (_entry.Kind == null ? nameof(MainViewModel.Music) : nameof(MainViewModel.Tools)))
            Refresh(true);
    }

    private void Refresh(bool animate, MusicOptions? preview = null)
    {
        if (_updating) return;
        _updating = true;
        try
        {
            if (preview == null) foreach (var update in _sync) update();
            bool enabled, locked;
            if (_sample is MeterWidget meter)
            {
                var options = _model.Meter(meter.Kind);
                meter.Configure(options);
                enabled = options.Enabled;
                locked = options.Locked;
            }
            else
            {
                var options = preview ?? _model.Music;
                enabled = options.Enabled;
                locked = options.Locked;
                _size = options.Size / 100d;
                var player = (MusicPlayer)_sample;
                player.Configure(options with { Docked = false, HidePaused = false }, _model.ReducedMotion);
                player.Update(new("Along the Coast at Midnight", "Machy Radio", options.HidePaused,
                    72, 180, DateTimeOffset.UtcNow, 0, true, true, true, true), null);
                player.Backdrop.Background = _window.Resources["WidgetArt"] as IBrush;
                player.Backdrop.Opacity = .65 + options.Tint / 300d;
            }
            _state.Text = (enabled ? "On" : "Preview only") + (locked ? "  ·  Position locked" : "  ·  Unlocked") +
                (_entry.Kind is MeterKind.Keystrokes or MeterKind.Mouse ? "  ·  Shows input across apps" : "");
            InvalidateMeasure();
            if (animate)
            {
                _window.Motion.Pulse(_stage, 240, 9);
                var live = _entry.Current(_window) ?? _window.Desktops.Windows
                    .SelectMany(w => w.GetVisualDescendants()).OfType<Control>()
                    .FirstOrDefault(c => c is MeterWidget m ? m.Kind == _entry.Kind : c is MusicPlayer && _entry.Kind == null);
                if (live != null && preview == null) _window.Motion.Pulse(live, 230, 8);
            }
        }
        finally { _updating = false; }
    }

    private void Toggle(string label, string icon, Func<bool> read, Action<bool> write, Point target)
    {
        var toggle = new ToggleSwitch { IsChecked = read() };
        _sync.Add(() => toggle.IsChecked = read());
        toggle.IsCheckedChanged += (_, _) => { if (!_updating) write(toggle.IsChecked == true); };
        Card(label, icon, toggle, target);
    }

    private void Slider(string label, string icon, int low, int high, Func<double> read, Action<double> write, Point target)
    {
        var slider = new Scrubber { Minimum = low, Maximum = high, Setting = read(), Suffix = "%" };
        AutomationProperties.SetName(slider, label);
        var percent = new TextBlock { Text = $"{read()}%", VerticalAlignment = VerticalAlignment.Center };
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Scrubber.SettingProperty && !_updating) write(slider.Setting);
            if (e.Property != Scrubber.ValueProperty) return;
            percent.Text = $"{slider.Value:0}%";
            if (_sample is MeterWidget meter)
            {
                meter.Configure(_model.Meter(meter.Kind) with { Scale = (int)slider.Value });
                InvalidateMeasure();
                return;
            }
            Refresh(false, low == 0 ? _model.Music with { Tint = (int)slider.Value } :
                _model.Music with { Size = (int)slider.Value });
        };
        _sync.Add(() => slider.Setting = read());
        Card(label, icon, percent, target, slider);
    }

    private void Card(string label, string icon, Control control, Point target, Scrubber? slider = null)
    {
        var row = new DockPanel { LastChildFill = true };
        var glyph = new Glyph { Kind = icon, Width = 18, Height = 18, Margin = new(0,0,10,0), VerticalAlignment = VerticalAlignment.Center };
        glyph.Bind(Glyph.ForegroundProperty, this.GetResourceObservable(Expressive ? "ExpressivePrimary" : "SolidAccent"));
        row.Children.Add(glyph);
        if (label.Length > 0)
        {
            DockPanel.SetDock(control, Dock.Right);
            if (slider == null) AutomationProperties.SetName(control, label);
        }
        row.Children.Add(control);
        if (label.Length > 0) row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap,
            FontSize = 13, Margin = new(0,0,6,0), VerticalAlignment = VerticalAlignment.Center });
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { row } };
        if (slider != null) content.Children.Add(slider);
        var card = new Border { CornerRadius = new(20), Padding = new(14,6), BorderThickness = new(1), Child = content };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable(Expressive ? "ExpressiveSurface" : "CardSurface"));
        if (!Expressive) card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("Line"));
        int index = _cards.Count;
        card.PointerEntered += (_, _) => { _focus = index; _guides.InvalidateVisual(); };
        card.PointerExited += (_, _) => { _focus = -1; _guides.InvalidateVisual(); };
        _cards.Add((card, target));
        Children.Add(card);
    }

    private void Aim(double x, double y)
    {
        (_x, _y) = (x * 23, -y * 26);
        if (_model.ReducedMotion) { _tilt.AngleX = _tilt.AngleY = _lift.X = _lift.Y = 0; _guides.InvalidateVisual(); return; }
        if (_pending) return;
        _pending = true;
        _window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            _pending = false;
            if (!this.IsAttachedToVisualTree() || _model.ReducedMotion) return;
            _tilt.AngleX += (_y - _tilt.AngleX) * .21;
            _tilt.AngleY += (_x - _tilt.AngleY) * .21;
            _lift.Y = -.86 * _tilt.AngleX;
            _lift.X = .66 * _tilt.AngleY;
            _guides.InvalidateVisual();
            Sky.Sample?.InvalidateVisual();
            if (Math.Abs(_tilt.AngleX - _y) + Math.Abs(_tilt.AngleY - _x) < .05)
            {
                _tilt.AngleX = _y;
                _tilt.AngleY = _x;
                _lift.Y = -.86 * _y;
                _lift.X = .66 * _x;
                return;
            }
            _pending = true;
            _window.RequestAnimationFrame(Frame);
        }
    }

    private bool Wide(double width) => width >= (Expressive ? 760 : _entry.Kind == null ? 875 : 780);
    private double CardWidth(double width) => Wide(width)
        ? Expressive ? Math.Clamp(width * .39, 320, 410) : Math.Min(240, width * .25)
        : (width - 12) / 2;
    private double StageHeight => _entry.Kind == null && _model.MusicExpanded ? 390 : _entry.Kind == null ? 178 : 290;
    protected override Size MeasureOverride(Size available)
    {
        double w = Math.Min(1140, available.Width);
        foreach (var item in _cards) item.Card.Measure(new(CardWidth(w), 80));
        _guides.Measure(available);
        _scene.Measure(available);
        _stage.Measure(new(w, 500));
        _state.Measure(new(w, 30));
        if (Expressive && Wide(w)) return new(w, Math.Max(StageHeight + 80, _cards.Count * 80 - 6));
        return new(w, Wide(w) ? (_entry.Kind == null && _model.MusicExpanded ? 596 : 486) : StageHeight + 42 + 92 * ((_cards.Count + 1) / 2));
    }

    protected override Size ArrangeOverride(Size final)
    {
        _guides.Arrange(new Rect(final));
        double w = final.Width, cw = CardWidth(w);
        bool wide = Wide(w);
        if (Expressive && wide)
        {
            double preview = w - cw - 20;
            double height = final.Height - 38;
            _scene.Arrange(new Rect(0, 0, preview, height));
            double fit = Math.Min((preview - 52) / _sample.Width, (height - 54) / _sample.Height);
            double zoom = Math.Min(fit, _entry.Kind == null ? 1.45 * _size : 1.75);
            double sw = _sample.Width * zoom, sh = _sample.Height * zoom;
            _stage.Arrange(new Rect((preview - sw) / 2, (height - sh) / 2, sw, sh));
            _state.Arrange(new Rect(0, height + 10, preview, 24));
            for (int i = 0; i < _cards.Count; i++)
            {
                var card = _cards[i].Card;
                double top = i == 0 ? 26 : 8, bottom = i == _cards.Count - 1 ? 26 : 8;
                card.CornerRadius = new(top, top, bottom, bottom);
                card.Arrange(new Rect(w - cw, i * 80, cw, 74));
            }
            return final;
        }
        double center = wide ? final.Height / 2 : StageHeight / 2;
        var area = new Size(wide ? w - 2 * cw - 52 : w - 42, wide ? final.Height - 98 : StageHeight - 20);
        double limit = Math.Min(area.Width / _sample.Width, area.Height / _sample.Height);
        double scale = Math.Min(limit, _entry.Kind == null ? 1.45 * _size : 1.75);
        var backdrop = new Size(Math.Min(w,area.Width + 48), wide ? final.Height : StageHeight);
        _scene.Arrange(new Rect((w - backdrop.Width)/2, 0, backdrop.Width, backdrop.Height));
        var size = new Size(_sample.Width * scale, _sample.Height * scale);
        _stage.Arrange(new Rect((w - size.Width)/2, center - size.Height/2, size.Width, size.Height));
        _state.Arrange(new Rect(0, Expressive ? StageHeight + 8 : center + size.Height/2 + 15, w, 24));
        for (int i = 0; i < _cards.Count; i++)
        {
            bool right = i % 2 == 1;
            if (Expressive) _cards[i].Card.CornerRadius = new(20);
            int count = (_cards.Count + (right ? 0 : 1)) / 2;
            var top = wide ? center + (i / 2 - (count - 1) / 2d) * 100 - 40 : StageHeight + 42 + i / 2 * 92;
            _cards[i].Card.Arrange(new Rect(right ? w - cw : 0, top, cw, 80));
        }
        _guides.InvalidateVisual();
        return final;
    }

    private void DrawGuides(DrawingContext context)
    {
        var box = _stage.Bounds;
        for (int i = 0; i < _cards.Count; i++)
        {
            if (!Wide(Bounds.Width) && i != _focus) continue;
            var (card, target) = _cards[i];
            if (_entry.Kind == null && _model.MusicExpanded)
                target = i switch
                {
                    1 => new Point(.5,.843),
                    2 => new Point(.12,.686),
                    4 => new Point(.25,.54),
                    _ => target
                };
            var from = Wide(Bounds.Width) ? new Point(i % 2 == 0 ? card.Bounds.Right : card.Bounds.Left, card.Bounds.Center.Y)
                : new Point(card.Bounds.Center.X, card.Bounds.Top);
            var to = _stage.TranslatePoint(new Point(target.X * box.Width, target.Y * box.Height), this) ?? box.Center;
            var ink = i == _focus ? this.FindResource("SolidAccent") as IBrush : this.FindResource("Muted") as IBrush;
            using var opacity = context.PushOpacity(i == _focus ? 1 : .62);
            var path = new StreamGeometry();
            using (var line = path.Open())
            {
                line.BeginFigure(from, false);
                var mid = (from.X + to.X) / 2;
                line.CubicBezierTo(new(mid,from.Y), new(mid,to.Y), to);
                line.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(ink, 1.3), path);
            context.DrawEllipse(ink, null, from, 3, 3);
            context.DrawEllipse(ink, new Pen(Brushes.White, 1), to, i == _focus ? 4 : 2.6, i == _focus ? 4 : 2.6);
        }
    }
}
