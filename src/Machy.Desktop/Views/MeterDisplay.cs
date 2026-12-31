using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Machy.Core;
using Machy.Desktop.Services;

namespace Machy.Desktop.Views;

internal sealed class MeterDisplay(MeterKind kind, bool sample) : Control
{
    private static readonly IBrush Muted = Brush.Parse("#CCFFFFFF"), Pad = Brush.Parse("#23FFFFFF");
    internal static readonly StyledProperty<IBrush> AccentProperty =
        AvaloniaProperty.Register<MeterDisplay, IBrush>("Accent", Brushes.White);
    internal static readonly StyledProperty<IBrush> GlowProperty =
        AvaloniaProperty.Register<MeterDisplay, IBrush>("Glow", Pad);
    static MeterDisplay() => AffectsRender<MeterDisplay>(AccentProperty, GlowProperty);
    protected override void OnInitialized()
    {
        base.OnInitialized();
        Bind(AccentProperty, this.GetResourceObservable("WidgetAccent"));
        Bind(GlowProperty, this.GetResourceObservable("WidgetGlow"));
    }
    private static readonly Typeface Font = new(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter"), FontStyle.Normal, FontWeight.SemiBold);
    internal bool Large;
    internal double Scale = 1;
    internal WidgetReading? Reading;
    private readonly HashSet<Key> _keys = [];
    private readonly Queue<(double cpu, double ram)> _history = new();
    private readonly List<Vector> _trail = [];
    internal Vector Dot { get; private set; }
    private ulong _total, _idle;
    private double _cpu = -1, _ram = -1;

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, Page, AvailablePage, Virtual, AvailableVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref Memory memory);

    internal void ReadSystem()
    {
        if (!OperatingSystem.IsWindows()) return;
        var memory = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        if (GlobalMemoryStatusEx(ref memory)) _ram = memory.Load;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong total = kernel + user;
            if (_total != 0 && total > _total)
                _cpu = Math.Clamp(100 - 100.0 * (idle - _idle) / (total - _total), 0, 100);
            (_total, _idle) = (total, idle);
        }
        if (_cpu >= 0 && _ram >= 0)
        {
            if (_history.Count == 48) _history.Dequeue();
            _history.Enqueue((_cpu, _ram));
        }
        InvalidateVisual();
    }

    internal void Press(Key key, bool down)
    {
        if (down ? _keys.Add(key) : _keys.Remove(key)) InvalidateVisual();
    }

    internal bool Pressed(Key key) => _keys.Contains(key);
    internal void Clear()
    {
        Dot = default;
        _keys.Clear();
        _trail.Clear();
        _total = 0;
        InvalidateVisual();
    }

    internal void Move(Vector delta, bool reduced)
    {
        if (reduced) _trail.Clear();
        else Remember();
        var next = Dot + delta * .012;
        Dot = next / Math.Max(1, next.Length);
        InvalidateVisual();
    }

    private void Remember()
    {
        if (_trail.Count >= 18) _trail.RemoveAt(0);
        _trail.Add(Dot);
    }

    internal bool Decay(double seconds)
    {
        if (Dot.Length < .008)
        {
            Dot = default;
            if (_trail.Count == 0) return false;
            _trail.RemoveAt(0);
        }
        else
        {
            if (_trail.Count > 0) Remember();
            Dot *= Math.Exp(-9 * seconds);
        }
        InvalidateVisual();
        return true;
    }

    internal MeterDisplay? Mirror { get; init; }

    public override void Render(DrawingContext c)
    {
        if (Mirror != null) { Mirror.Render(c); return; }
        var accent = GetValue(AccentProperty);
        using var scale = c.PushTransform(Matrix.CreateScale(Scale, Scale));
        double w = Bounds.Width / Scale, h = Bounds.Height / Scale;
        if (w < 10 || h < 10) return;
        void Text(string value, double x, double y, int size, IBrush ink, bool center = false)
        {
            var label = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Font, size, ink);
            c.DrawText(label, new Point(center ? x - label.Width / 2 : x, y - label.Height / 2));
        }
        if (kind is MeterKind.Clock or MeterKind.Battery or MeterKind.Weather)
        {
            var reading = Reading ?? kind switch
            {
                MeterKind.Clock => new WidgetReading("Local time", "14:32", "Friday, 12 April"),
                MeterKind.Battery => new WidgetReading("Charging", "82%", "Plugged in"),
                _ => new WidgetReading("Weather", "18°C  Clear", "Open-Meteo")
            };
            string Fit(string line, int max) => line.Length > max ? line[..(max - 1)] + "…" : line;
            Text(Fit(reading.Caption, 21), 18, 20, 12, accent);
            Text(reading.Value, 18, 48, kind == MeterKind.Clock ? 25 : 19, Brushes.White);
            if (Large) Text(Fit(reading.Detail, 27), 18, 80, 13, Muted);
        }
        else if (kind == MeterKind.Performance)
        {
            void Stat(double x, string name, double amount, IBrush color)
            {
                c.DrawEllipse(color, null, new Point(x + 3, 19), 3, 3);
                Text(name, x + 13, 19, 11, Muted);
                Text(amount >= 0 ? $"{amount:0}%" : "—", x, 47, 26, Brushes.White);
            }
            Stat(19, "CPU", sample ? 28 : _cpu, accent);
            Stat(19 + w / 2, "RAM", sample ? 62 : _ram, Brushes.White);
            c.DrawLine(new Pen(Pad), new(w / 2, 15), new(w / 2, 58));
            if (!Large) return;
            var cpuPen = new Pen(accent, 2);
            var ramPen = new Pen(Brushes.White, 2);
            Point? cpu = null, ram = null;
            double x = w - 18 - (_history.Count - 1) * (w - 36) / 47;
            foreach (var point in _history)
            {
                var a = new Point(x, h - 16 - point.cpu * .45);
                var b = new Point(x, h - 16 - point.ram * .45);
                if (cpu.HasValue) c.DrawLine(cpuPen, cpu.Value, a);
                if (ram.HasValue) c.DrawLine(ramPen, ram.Value, b);
                cpu = a;
                ram = b;
                x += (w - 36) / 47;
            }
        }
        else if (kind == MeterKind.Keystrokes)
        {
            double unit = (w - 34) / 3, row = (h - 24) / 3;
            void Cap(Key key, string label, int col, int line, int cells = 1)
            {
                var box = new Rect(12 + col * (unit + 5), 14 + line * row, (unit + 5) * cells - 5, row - 5);
                bool on = sample ? key is Key.W or Key.D : Pressed(key);
                c.DrawRectangle(on ? accent : Pad, null, box, 8, 8);
                Text(label, box.Center.X, box.Center.Y, label.Length > 1 ? 10 : 14, on ? Brushes.Black : Brushes.White, true);
            }
            Cap(Key.W,"W",1,0);
            Cap(Key.A,"A",0,1);
            Cap(Key.S,"S",1,1);
            Cap(Key.D,"D",2,1);
            if (Large) Cap(Key.LeftShift,"SHIFT",0,2);
            Cap(Key.Space,"SPACE",Large ? 1 : 0,2,Large ? 2 : 3);
        }
        else
        {
            var center = new Point(w / 2, h / 2);
            double radius = w / 2 - 14;
            var pen = new Pen(Pad);
            c.DrawEllipse(null, pen, center, radius, radius);
            c.DrawEllipse(null, pen, center, radius / 2, radius / 2);
            c.DrawLine(pen, new(10, h / 2), new(w - 10, h / 2));
            c.DrawLine(pen, new(w / 2, 10), new(w / 2, h - 10));
            c.DrawEllipse(Brushes.White, null, center, 2, 2);
            int count = sample ? 18 : _trail.Count;
            for (int i = 0; i < count; i++)
            {
                double t = (i + 1d) / count;
                var p = sample ? new Vector(.7 * t, .24 * Math.Sin(t * 5) - .25 * t) : _trail[i];
                using var alpha = c.PushOpacity(.6 * t);
                c.DrawEllipse(accent, null, center + p * radius, 3 * t, 3 * t);
            }
            var dot = center + (sample ? new Vector(.7,-.48) : Dot) * radius;
            c.DrawEllipse(GetValue(GlowProperty), null, dot, 10, 10);
            c.DrawEllipse(accent, null, dot, 5, 5);
        }
    }
}
