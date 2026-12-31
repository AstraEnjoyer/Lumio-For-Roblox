using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Machy.Desktop.Views;

public sealed class PlacementGrid : Control
{
    public override void Render(DrawingContext context) =>
        Draw(context, Bounds.Size, this.FindResource("Ink") as IBrush ?? Brushes.White);

    internal static void Draw(DrawingContext context, Size size, IBrush ink)
    {
        using var fade = context.PushOpacity(.16);
        var line = new Pen(ink);
        for (int x = HudDisplay.GridStep; x < size.Width; x += HudDisplay.GridStep)
            context.DrawLine(line, new(x, 0), new(x, size.Height));
        for (int y = HudDisplay.GridStep; y < size.Height; y += HudDisplay.GridStep)
            context.DrawLine(line, new(0, y), new(size.Width, y));
    }
}

// The drag source keeps capture. This visual-only HWND must never become the
// window under the cursor when checking a drop over a covered launcher.
internal sealed class DesktopGrid : Window
{
    internal DesktopGrid(MainWindow main, HudDisplay display)
    {
        OverlaySurface.HideFromSwitcher(this);
        WindowStartupLocation = WindowStartupLocation.Manual;
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = ShowActivated = CanResize = IsHitTestVisible = false;
        Topmost = true;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = TransparencyBackgroundFallback = Brushes.Transparent;
        Resources["Ink"] = Brushes.White;
        Content = new PlacementGrid { IsHitTestVisible = false };
        Position = display.Area.Position;
        Width = display.Size.Width;
        Height = display.Size.Height;
        Opened += (_, _) => { if (!OverlaySurface.MakePassive(this)) Hide(); };
        main.Closed += Shutdown;
        Closed += (_, _) => main.Closed -= Shutdown;
        void Shutdown(object? sender, EventArgs args) => Close();
    }
}
