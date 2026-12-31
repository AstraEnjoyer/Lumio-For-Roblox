using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

internal static class WidgetMotion
{
    // Animate the preview or meter itself, leaving its saved bounds untouched.
    internal static void Transition(MainWindow main, Control face, bool show, Action? remove = null)
    {
        var host = TopLevel.GetTopLevel(face) as Window;
        var model = (MainViewModel)main.DataContext!;
        var scale = new ScaleTransform();
        face.RenderTransform = scale;
        face.RenderTransformOrigin = RelativePoint.Center;
        face.IsHitTestVisible = show;
        var start = Stopwatch.GetTimestamp();
        var from = show && face.Opacity == 1 ? 0 : face.Opacity;
        void Frame(TimeSpan _)
        {
            if (face.RenderTransform != scale) return;
            double t = model.ReducedMotion || host is not { IsVisible: true } || host.WindowState == WindowState.Minimized
                ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / (show ? 230 : 185));
            double amount = show ? 1 - (1 - from) * Math.Pow(1 - t, 3) : from * (1 - t * t);
            face.Opacity = amount;
            scale.ScaleX = scale.ScaleY = .68 + .32 * amount;
            main.Motion.Soften(face, (1 - amount) * 16);
            if (t < 1) { host!.RequestAnimationFrame(Frame); return; }
            face.RenderTransform = null;
            face.Effect = null;
            remove?.Invoke();
        }
        Frame(default);
        // Hidden hosts can stop delivering frames before a dismissal finishes.
        if (!show && face.RenderTransform == scale)
            Avalonia.Threading.DispatcherTimer.RunOnce(() => Frame(default), TimeSpan.FromMilliseconds(250));
    }
}
