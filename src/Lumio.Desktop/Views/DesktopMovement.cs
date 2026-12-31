using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Lumio.Core;

namespace Lumio.Desktop.Views;

// Read only the displayed movement states, only for a visible, placed widget.
// No global hooks, text conversion, history, or access to game memory.
internal sealed class DesktopMovement(MeterKind kind, MeterDisplay display, Action<Vector> move, Action clear)
{
    private readonly DispatcherTimer _timer = new();
    private readonly MouseFrame _mouse = new();
    private RawMouse? _raw;
    private bool _pending;

    internal void Start(Window window)
    {
        if (kind == MeterKind.Mouse)
        {
            var raw = new RawMouse(window, OnMovement);
            if (raw.Start())
            {
                _raw = raw;
                return;
            }
        }
        // Keystrokes and the cursor fallback if Raw Input is unavailable.
        _timer.Interval = TimeSpan.FromMilliseconds(25);
        _timer.Tick += Sample;
        _timer.Start();
    }

    internal void Stop()
    {
        _raw?.Dispose();
        _raw = null;
        _mouse.Focus(0);
        _timer.Stop();
        _timer.Tick -= Sample;
        clear();
    }

    private bool Ready()
    {
        var foreground = display.IsEffectivelyVisible ? GetForegroundWindow() : 0;
        if (_mouse.Focus(foreground)) clear();
        return foreground != 0;
    }

    private void OnMovement(Vector delta)
    {
        // A high polling rate mouse can send many packets per rendered frame.
        if (!_pending)
        {
            if (!Ready() || TopLevel.GetTopLevel(display) is not { } host) return;
            _pending = true;
            host.RequestAnimationFrame(Flush);
        }
        _mouse.Add(delta);
    }

    private void Flush(TimeSpan now)
    {
        _pending = false;
        if (_raw == null || !Ready()) return;
        var cursor = new CursorInfo { Size = (uint)Marshal.SizeOf<CursorInfo>() };
        bool available = GetCursorInfo(ref cursor);
        move(_mouse.Take(available ? cursor.Position : null, (cursor.Flags & 1) != 0));
    }

    private void Sample(object? sender, EventArgs e)
    {
        if (!Ready()) return;
        if (kind == MeterKind.Mouse)
        {
            move(_mouse.Take(GetCursorPos(out var p) ? p : null, true));
            return;
        }
        display.Press(Key.W, GetAsyncKeyState('W') < 0);
        display.Press(Key.A, GetAsyncKeyState('A') < 0);
        display.Press(Key.S, GetAsyncKeyState('S') < 0);
        display.Press(Key.D, GetAsyncKeyState('D') < 0);
        display.Press(Key.Space, GetAsyncKeyState(0x20) < 0);
        if (display.Large) display.Press(Key.LeftShift, GetAsyncKeyState(0xA0) < 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo
    {
        public uint Size, Flags;
        public nint Cursor;
        public PixelPoint Position;
    }

    [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorInfo cursor);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PixelPoint point);
}

internal sealed class MouseFrame
{
    private nint _foreground;
    private PixelPoint? _previous;
    private bool _visible;
    private Vector? _relative;

    internal bool Focus(nint foreground)
    {
        if (_foreground == foreground) return false;
        _foreground = foreground;
        _previous = null;
        _relative = default;
        return true;
    }

    internal void Add(Vector delta)
    {
        // Zero requests a screen sample for an absolute device. Two opposite
        // relative packets can also sum to zero, but still count as raw input.
        if (delta != default) _relative = _relative.GetValueOrDefault() + delta;
    }

    internal Vector Take(PixelPoint? cursor, bool visible)
    {
        // Preserve Windows' pointer speed for a freely moving cursor. A game
        // may hide or recenter it between frames. Never add both measurements.
        var delta = _relative.GetValueOrDefault();
        bool useCursor = visible == _visible && (visible || _relative == null);
        if (useCursor && _previous is { } from && cursor is { } to && from != to)
            delta = new Vector(to.X - from.X, to.Y - from.Y);
        _previous = cursor;
        _visible = visible;
        _relative = default;
        return delta;
    }
}
