using System.Diagnostics;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Machy.Desktop.Views;

namespace Machy.Desktop.Expressive;

public partial class AboutPage : UserControl
{
    private static readonly Vector2[][] Shapes =
        new[] { "Cookie9Sided", "Flower", "Clover4Leaf", "Sunny", "Cookie6Sided", "SoftBurst" }
            .Select(name => Contours.Eligible.Single(shape => shape.Name == name).Points).ToArray();
    private readonly Vector2[] _points = new Vector2[Contours.Segments * 3];
    private long _last;
    private double _seconds;
    private bool _pending;
    internal bool Animating { get; private set; }

    public AboutPage()
    {
        InitializeComponent();
        Still();
        Replay.Click += (_, _) => ((MainWindow)TopLevel.GetTopLevel(this)!).ShowWelcome();
    }

    internal void Fit(Size size, double railWidth)
    {
        // The shared scroll host already reserves the folded rail and centers
        // wide pages. Only consume the remaining overlap as the rail opens.
        double gutter = Math.Max(0, size.Width - 1120) / 2;
        double inset = Math.Max(0, railWidth - 66 - gutter);
        Margin = new Thickness(inset, 0, 0, 0);
        double width = Math.Min(size.Width, 1120) - inset;
        double scale = Math.Clamp((width - 610) / 300, 0, 1);
        double radius = 32 + 12 * scale;
        double gap = 28 + 28 * scale;
        Stage.CornerRadius = new CornerRadius(radius);
        Stage.Padding = new Thickness(gap, 18 + 6 * scale, 18 + 18 * scale, 18 + 6 * scale);
        Wordmark.FontSize = 62 + 30 * scale;
        Wordmark.LetterSpacing = -3 - 2 * scale;
        Intro.FontSize = 18 + 4 * scale;
        Resources["ActionRadius"] = SurfaceGeometry.NestedRadius(radius, gap, 26, 46 + 6 * scale);
        Classes.Set("compactAbout", width < 810);
        MinHeight = Math.Clamp(size.Height - 34, 0, 720);
        Composition.ColumnDefinitions[0].Width = new GridLength(1.3 - .3 * scale, GridUnitType.Star);
    }

    internal void UpdateMotion(bool enabled, bool reduced)
    {
        if (reduced) Still();
        if (enabled == Animating) return;
        Animating = enabled;
        _last = Stopwatch.GetTimestamp();
        if (Animating)
        {
            Draw(_seconds);
            RequestFrame();
        }
    }

    private void Still()
    {
        Halo.SetOutline(Shapes[0]);
        Halo.Angle = -8;
    }

    private void RequestFrame()
    {
        if (_pending || TopLevel.GetTopLevel(this) is not MainWindow main) return;
        _pending = true;
        main.RequestAnimationFrame(Tick);
    }

    private void Tick(TimeSpan _)
    {
        _pending = false;
        if (!Animating || !this.IsAttachedToVisualTree()) return;
        long now = Stopwatch.GetTimestamp();
        _seconds += Stopwatch.GetElapsedTime(_last, now).TotalSeconds;
        _last = now;
        Draw(_seconds);
        RequestFrame();
    }

    // The spin runs on elapsed visible time, independent of each contour's
    // eased phase. Its angle and angular velocity never reset at a seam.
    internal void Draw(double seconds)
    {
        const double period = 6;
        var phase = seconds / period;
        int index = (int)(phase % Shapes.Length);
        var t = (float)(phase - Math.Floor(phase));
        var mix = t * t * t * (t * (6 * t - 15) + 10);
        var from = Shapes[index];
        var to = Shapes[(index + 1) % Shapes.Length];
        for (int i = 0; i < _points.Length; ++i)
            _points[i] = Vector2.Lerp(from[i], to[i], mix);
        Halo.SetOutline(_points);
        Halo.Angle = -8 + 5 * seconds;
    }
}
