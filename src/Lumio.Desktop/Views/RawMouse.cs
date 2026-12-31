using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;

namespace Lumio.Desktop.Views;

// Receive mouse movement on Lumio's own HWND, including when it is in the tray.
// Leave legacy messages and Windows' normal processing of WM_INPUT intact.
internal sealed class RawMouse(Window window, Action<Vector> motion) : IDisposable
{
    private const uint InputSink = 0x100, Remove = 1, WmInput = 0x00ff, RidInput = 0x10000003;
    private static readonly uint DeviceSize = (uint)Marshal.SizeOf<Device>();
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<Header>();
    private static readonly uint PacketSize = (uint)Marshal.SizeOf<Packet>();
    private nint _target;

    internal bool Start()
    {
        if (_target != 0 || window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND", Handle: var hwnd }
            || !TryRegister(hwnd)) return false;
        _target = hwnd;
        Win32Properties.AddWndProcHookCallback(window, OnMessage);
        return true;
    }

    public void Dispose()
    {
        if (_target == 0) return;
        Win32Properties.RemoveWndProcHookCallback(window, OnMessage);
        Unregister(_target);
        _target = 0;
    }

    // Raw Input allows one recipient per device class per process. Never
    // replace an existing registration or remove a different window's one.
    internal static bool TryRegister(nint hwnd)
    {
        if (hwnd == 0 || !TryGetMouse(out var existing) || existing != null) return false;
        var mouse = new Device(1, 2, InputSink, hwnd);
        return RegisterRawInputDevices(in mouse, 1, DeviceSize);
    }

    internal static bool Unregister(nint hwnd)
    {
        if (hwnd == 0 || !TryGetMouse(out var existing) || existing != new Device(1, 2, InputSink, hwnd))
            return false;
        var mouse = new Device(1, 2, Remove, 0);
        return RegisterRawInputDevices(in mouse, 1, DeviceSize);
    }

    private static bool TryGetMouse(out Device? mouse)
    {
        mouse = null;
        uint count = 0;
        if (GetRegisteredRawInputDevices(null, ref count, DeviceSize) == uint.MaxValue) return false;
        if (count == 0) return true;
        var devices = new Device[count];
        var read = GetRegisteredRawInputDevices(devices, ref count, DeviceSize);
        if (read == uint.MaxValue) return false;
        for (int i = 0; i < read; i++)
            if (devices[i] is { Page: 1, Usage: 2 }) mouse = devices[i];
        return true;
    }

    private nint OnMessage(nint hwnd, uint message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WmInput || hwnd != _target) return 0;
        var size = PacketSize;
        if (GetRawInputData(lParam, RidInput, out var packet, ref size, HeaderSize) == PacketSize &&
            packet.Header.Type == 0 && packet.Mouse.Movement is { } delta)
            motion(delta);
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Device(ushort Page, ushort Usage, uint Flags, nint Target);

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Type, Size;
        public nint Device, Param;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Packet
    {
        public Header Header;
        public MouseData Mouse;
    }

    // RAWMOUSE. Skip the button fields. Absolute devices report normalized
    // coordinates, so request a cursor sample without adding a relative delta.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct MouseData
    {
        [FieldOffset(0)] public ushort Flags;
        [FieldOffset(12)] public int X;
        [FieldOffset(16)] public int Y;

        internal readonly Vector? Movement => (Flags & 1) != 0 ? default(Vector) :
            X == 0 && Y == 0 ? null : new Vector(X, Y);
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterRawInputDevices(in Device device, uint count, uint size);
    [DllImport("user32.dll")]
    private static extern uint GetRegisteredRawInputDevices([Out] Device[]? devices, ref uint count, uint size);
    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(nint input, uint command, out Packet data, ref uint size, uint headerSize);
}
