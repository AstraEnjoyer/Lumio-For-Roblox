using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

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

    private IDisposable? _fallback;
    private TranslateTransform? _searchShift;
    private Grid? _samples;

    private async void Prepare(object? sender, RoutedEventArgs e)
    {
        Loaded -= Prepare;
        if (Host is not { DataContext: MainViewModel model } main) return;
        // A suspended compositor (e.g. minimized on launch) must not strand the cover.
        _fallback = DispatcherTimer.RunOnce(() => FinishStartup(main), TimeSpan.FromSeconds(2));
        var compositor = ElementComposition.GetElementVisual(this)?.Compositor;
        if (compositor == null)
        {
            FinishStartup(main);
            return;
        }

        try
        {
            // Present Home and the cover before doing optional work on this window.
            await RenderFrame();
            if (!Active()) return;
            if (model.ReducedMotion || _reason != null)
            {
                FinishStartup(main);
                return;
            }

            var scroll = ShowSamples(main, model);
            await RenderFrame();
            if (!Active()) return;
            if (!model.ReducedMotion && model.Home)
            {
                scroll.Advance();
                await RenderFrame();
                if (!Active()) return;
            }
            ClearSamples(main);
            await RenderFrame();
            if (!Active()) return;
            if (model.ReducedMotion) FinishStartup(main);
            else Reveal(main, model);
        }
        catch (Exception error) when (error is OperationCanceledException or InvalidOperationException)
        {
            // Losing the renderer during startup should leave the normal window usable.
            FinishStartup(main);
        }

        bool Active() => _fallback != null && !main.Lifetime.IsCancellationRequested;
        async Task RenderFrame()
        {
            var rendered = compositor.RequestCompositionBatchCommitAsync().Rendered;
            await rendered.WaitAsync(main.Lifetime);
            await Task.Yield(); // Never mutate the scene inside a synchronous render callback.
        }
    }

    private StartupScroll ShowSamples(MainWindow main, MainViewModel model)
    {
        // Reuse the real search controls without opening a search or taking focus.
        if (!main.Spotlight.IsVisible)
        {
            _searchShift = new TranslateTransform();
            KeyboardNavigation.SetTabNavigation(main.Spotlight, KeyboardNavigationMode.None);
            main.Spotlight.Sheet.RenderTransform = _searchShift;
            main.Spotlight.IsVisible = true;
            main.Motion.DrawSearch(_searchShift, .45);
        }

        // Exercise Settings templates and navigation blur under the opaque cover.
        // Keep the full Settings page deferred and avoid binding to preferences.
        var scroll = new StartupScroll(main, model.Browse.Catalog.First(), Mark.Source!);
        _samples = new Grid
        {
            Width = 280, Height = 280, IsHitTestVisible = false,
            Children =
            {
                new StackPanel
                {
                    Children =
                    {
                        new ComboBox { ItemsSource = model.Backdrops, SelectedIndex = 0 },
                        new Scrubber { Setting = model.MotionBlur, Suffix = "%" },
                        new ToggleSwitch { Content = "Reduce motion" }
                    }
                },
                scroll
            }
        };
        KeyboardNavigation.SetTabNavigation(_samples, KeyboardNavigationMode.None);
        Layers.Children.Insert(0, _samples);
        return scroll;
    }

    private void ClearSamples(MainWindow main)
    {
        if (_samples != null) Layers.Children.Remove(_samples);
        _samples = null;
        if (_searchShift == null) return;
        KeyboardNavigation.SetTabNavigation(main.Spotlight, KeyboardNavigationMode.Cycle);
        // A real Ctrl+K replaces the transform and owns the panel from then on.
        if (main.Spotlight.Sheet.RenderTransform == _searchShift)
        {
            main.Spotlight.IsVisible = false;
            main.Spotlight.Sheet.RenderTransform = null;
            main.Spotlight.Sheet.Effect = null;
            main.Spotlight.Opacity = 1;
        }
        _searchShift = null;
    }

    private void Reveal(MainWindow main, MainViewModel model)
    {
        // Prepare the welcome scene underneath the fading cover, without flashing Home.
        if (model.NeedsWelcome) main.ShowWelcome(this);
        long start = Stopwatch.GetTimestamp();
        main.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (_fallback == null || main.Lifetime.IsCancellationRequested) return;
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (model.ReducedMotion || elapsed >= 490)
            {
                FinishStartup(main);
                return;
            }
            Mark.Wink(elapsed);
            var t = Math.Max(0, (elapsed - 280) / 210);
            Opacity = 1 - t * t * (3 - 2 * t);
            if (t > 0) IsHitTestVisible = false;
            main.RequestAnimationFrame(Frame);
        }
    }

    private void FinishStartup(MainWindow main)
    {
        _fallback?.Dispose();
        _fallback = null;
        ClearSamples(main);
        if (main.Lifetime.IsCancellationRequested) return;
        if (_reason == null)
        {
            if (main.DataContext is MainViewModel { NeedsWelcome: true }) main.ShowWelcome(this);
            (Parent as Panel)?.Children.Remove(this);
            return;
        }
        Brand.IsVisible = false;
        Reason.Text = _reason + " Performance mode reduces Machy’s animations and turns off motion blur to leave more resources for games.";
        Suggestion.IsVisible = true;
        Keep.Focus();
    }

    private void Accept(object? sender, RoutedEventArgs e) => Finish(true);
    private void Decline(object? sender, RoutedEventArgs e) => Finish(false);
    private void Finish(bool enabled)
    {
        if (DataContext is MainViewModel model)
        {
            model.PerformanceMode = enabled;
            if (model.NeedsWelcome) Host?.ShowWelcome(this);
        }
        (Parent as Panel)?.Children.Remove(this);
    }
}
