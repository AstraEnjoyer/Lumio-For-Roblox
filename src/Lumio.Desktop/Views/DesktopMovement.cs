using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;
using Lumio.Core;

namespace Lumio.Desktop.Views;

// Read only the displayed movement states, only for a visible, placed widget.
// No input hooks, text conversion, history, or access to game memory.
internal sealed class DesktopMovement(MeterKind kind, MeterDisplay display, Action<Point> move, Action clear)
{
    private readonly DispatcherTimer _timer = new();
    private nint _foreground;

    internal void Start()
    {
        _timer.Interval = TimeSpan.FromMilliseconds(25);
        _timer.Tick += Sample;
        _timer.Start();
    }

    internal void Stop()
    {
        _timer.Stop();
        _timer.Tick -= Sample;
        clear();
    }

    private void Sample(object? sender, EventArgs e)
    {
        var foreground = GetForegroundWindow();
        if (_foreground != foreground)
        {
            clear();
            _foreground = foreground;
        }
        if (foreground == 0 || !display.IsEffectivelyVisible) return;
        if (kind == MeterKind.Mouse)
        {
            if (GetCursorPos(out var p)) move(new Point(p.X, p.Y));
            return;
        }
        display.Press(Key.W, GetAsyncKeyState('W') < 0);
        display.Press(Key.A, GetAsyncKeyState('A') < 0);
        display.Press(Key.S, GetAsyncKeyState('S') < 0);
        display.Press(Key.D, GetAsyncKeyState('D') < 0);
        display.Press(Key.Space, GetAsyncKeyState(0x20) < 0);
        if (display.Large) display.Press(Key.LeftShift, GetAsyncKeyState(0xA0) < 0);
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PixelPoint point);
}
