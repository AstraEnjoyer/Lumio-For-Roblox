using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

public partial class StartupPanel : UserControl
{
    [DllImport("kernel32.dll")]
    private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);

    internal static string? Recommendation(int threads, ulong memoryKiB) =>
        threads <= 2 ? "This PC has limited CPU capacity." :
        memoryKiB is > 0 and <= 4194304 ? "This PC has 4 GB of memory or less." : null;

    public StartupPanel() => InitializeComponent();

    private MainWindow? Host => TopLevel.GetTopLevel(this) as MainWindow;
    private readonly string? _reason;

    internal static void Start(MainWindow main, MainViewModel model)
    {
        ulong memory = 0;
        if (OperatingSystem.IsWindows() && model.OfferPerformanceMode)
            GetPhysicallyInstalledSystemMemory(out memory);
        _ = new StartupPanel(main, model, Recommendation(Environment.ProcessorCount, memory));
    }

    internal StartupPanel(MainWindow main, MainViewModel model, string? reason) : this()
    {
        _reason = model.OfferPerformanceMode ? reason : null;
        var root = (Grid)main.Shell.Child!;
        Grid.SetColumnSpan(this, 2);
        root.Children.Add(this);
        Loaded += Prepare;
    }

    private void Prepare(object? sender, RoutedEventArgs e)
    {
        Loaded -= Prepare;
        if (Host is not { DataContext: MainViewModel model } main) return;
        // Render the actual Home page under the startup layer. Exercise the same
        // transform, text and blur paths used by navigation on this compositor.
        if (!model.ReducedMotion && _reason == null)
        {
            Mark.RenderTransform = new ScaleTransform(.96,.96);
            main.Motion.Soften(Mark, 4);
        }
        main.RequestAnimationFrame(_ =>
        {
            Mark.RenderTransform = null;
            Mark.Effect = null;
            // Count from the first rendered frame, not window construction.
            // Keep startup work running and avoid a busy animation loop while waiting.
            DispatcherTimer.RunOnce(() =>
            {
                if (!main.Lifetime.IsCancellationRequested) main.RequestAnimationFrame(Reveal);
            }, TimeSpan.FromMilliseconds(model.ReducedMotion ? 320 : 560));
        });
    }

    private void Reveal(TimeSpan time)
    {
        if (Host is not { DataContext: MainViewModel model } main || main.Lifetime.IsCancellationRequested) return;
        if (_reason != null)
        {
            Brand.IsVisible = false;
            Reason.Text = _reason + " Performance mode reduces Lumio’s animations and turns off motion blur to leave more resources for games.";
            Suggestion.IsVisible = true;
            Keep.Focus();
            return;
        }
        IsHitTestVisible = false;
        long start = Stopwatch.GetTimestamp();
        void Fade(TimeSpan _)
        {
            if (main.Lifetime.IsCancellationRequested) return;
            var t = model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 180);
            Opacity = 1 - t * t * (3 - 2 * t);
            if (t < 1) main.RequestAnimationFrame(Fade);
            else (Parent as Panel)?.Children.Remove(this);
        }
        Fade(time);
    }

    private void Accept(object? sender, RoutedEventArgs e) => Finish(true);
    private void Decline(object? sender, RoutedEventArgs e) => Finish(false);
    private void Finish(bool enabled)
    {
        if (DataContext is MainViewModel model) model.PerformanceMode = enabled;
        (Parent as Panel)?.Children.Remove(this);
    }
}
