using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;
using Lumio.Core;

namespace Lumio.Desktop.Views;

// Read only the displayed movement states, only while Player has focus.
// No input hooks, text conversion, history, or access to game memory.
internal sealed class RobloxMovement(MeterKind kind, MeterDisplay display, Action<Point> move, Action clear)
{
    private readonly DispatcherTimer _timer = new();
    private uint _process;
    private bool _playing;

    internal void Start()
    {
        _timer.Interval = TimeSpan.FromMilliseconds(200);
        _timer.Tick += Sample;
        _timer.Start();
    }

    internal void Stop()
    {
        _timer.Stop();
        _timer.Tick -= Sample;
        if (_playing) clear();
    }

    private void Sample(object? sender, EventArgs e)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint id);
        if (id != _process)
        {
            _process = id;
            if (_playing) clear();
            _playing = IsPlayer(id);
            _timer.Interval = TimeSpan.FromMilliseconds(_playing ? 25 : 200);
            if (_playing) clear();
        }
        if (!_playing) return;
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

    private static bool IsPlayer(uint id)
    {
        if (id == 0 || id == Environment.ProcessId) return false;
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint id);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PixelPoint point);
}
