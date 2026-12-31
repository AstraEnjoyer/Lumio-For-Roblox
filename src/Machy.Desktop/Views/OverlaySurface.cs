using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

internal static class OverlaySurface
{
    internal static readonly WindowTransparencyLevel[] Backdrops =
        [WindowTransparencyLevel.Blur, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Transparent];

    internal static void Reveal(Window host, Control face, MainWindow main)
    {
        if (main.DataContext is not MainViewModel { ReducedMotion: false } model) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            double t = !host.IsVisible || model.ReducedMotion ? 1 :
                Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 265);
            double rest = Math.Pow(1 - t, 3);
            face.Opacity = 1 - .55 * rest;
            main.Motion.Soften(face, 22 * rest);
            if (t < 1) host.RequestAnimationFrame(Frame);
        }
    }

    internal static bool Native(Window window) => OperatingSystem.IsWindows() && Handle(window) != 0;

    // WS_EX_NOACTIVATE keeps playback and toolbar clicks from taking focus
    // away from the game. Only MakePassive turns on mouse transparency.
    internal static void HideFromSwitcher(Window window)
    {
        if (!OperatingSystem.IsWindows()) return;
        const uint toolWindow = 0x80, appWindow = 0x40000, noActivate = 0x08000000;
        Win32Properties.AddWindowStylesCallback(window, (style, ex) =>
            (style, (ex & ~appWindow) | toolWindow | noActivate));
    }

    internal static bool RobloxFocused()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == 0 || GetWindowThreadProcessId(hwnd, out var pid) == 0) return false;
        try
        {
            using var app = System.Diagnostics.Process.GetProcessById((int)pid);
            return app.ProcessName.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);

    private static nint Handle(Window? window) =>
        window?.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle ? handle.Handle : 0;

    // HTTRANSPARENT alone only searches windows on this thread. A transparent
    // layered window lets Windows route the entire gesture to another process.
    internal static bool MakePassive(Window window)
    {
        if (!OperatingSystem.IsWindows() || Handle(window) == 0) return false;
        const int extendedStyle = -20, layered = 0x80000, transparent = 0x20, noActivate = 0x08000000;
        var hwnd = Handle(window);
        int original = GetWindowLongW(hwnd, extendedStyle);
        const int flags = layered | transparent | noActivate;
        SetWindowLongW(hwnd, extendedStyle, original | flags);
        if ((GetWindowLongW(hwnd, extendedStyle) & flags) == flags &&
            SetLayeredWindowAttributes(hwnd, 0, 255, 2)) return true;
        SetWindowLongW(hwnd, extendedStyle, original);
        return false;
    }

    // Captured mouse events always arrive at the widget. Walk actual window
    // stacking order and ignore only our own drag surface and click-through layers.
    internal static bool CanDrop(MainWindow main, WidgetWindow? moving, PixelPoint cursor)
    {
        if (!OperatingSystem.IsWindows()) return true;
        var target = Handle(main);
        if (target == 0) return true;
        nint skip = Handle(moving);
        nint grip = Handle(moving?.ControlsWindow);
        var current = GetTopWindow(0);
        for (int i = 0; current != 0 && i < 2048; i++, current = GetWindow(current, 2))
        {
            if (current == target) return true;
            if (current == skip || current == grip || !IsWindowVisible(current) || IsIconic(current)) continue;
            if (!GetWindowRect(current, out var rect) || !rect.Contains(cursor)) continue;
            if ((GetWindowLongW(current, -20) & 0x20) != 0) continue;
            if (main.Desktops.Windows.Any(w => Handle(w.ControlsWindow) == current) &&
                !InRegion(current, cursor.X - rect.Left, cursor.Y - rect.Top)) continue;
            if (DwmGetWindowAttribute(current, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
            return false;
        }
        return false;
    }

    private static bool InRegion(nint hwnd, int x, int y)
    {
        var region = CreateRoundRectRgn(0, 0, 1, 1, 1, 1);
        if (region == 0) return true;
        try { return GetWindowRgn(hwnd, region) == 0 || PtInRegion(region, x, y); }
        finally { DeleteObject(region); }
    }

    internal static void ShapeToolbar(Window window, int length, int thickness, double degrees)
    {
        if (!OperatingSystem.IsWindows() || Handle(window) == 0) return;
        double inset = (length - thickness) / 2d;
        double radius = thickness / 2d;
        if (degrees is 0 or 90)
        {
            Shape(window, degrees == 0 ? new Rect(0, inset, length, thickness)
                : new Rect(inset, 0, thickness, length), radius);
            return;
        }

        // Trace both semicircles around the same pivot as the Avalonia transform.
        const int steps = 20;
        var points = new PixelPoint[2 * (steps + 1)];
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        for (int i = 0; i <= steps; i++)
        {
            var (s, c) = Math.SinCos(Math.PI * (i / (double)steps - .5));
            double x = inset + radius * c, y = radius * s;
            double dx = x * cos - y * sin, dy = x * sin + y * cos;
            points[i] = PixelPoint.FromPoint(new(length / 2d + dx, length / 2d + dy), window.RenderScaling);
            points[i + steps + 1] = PixelPoint.FromPoint(new(length / 2d - dx, length / 2d - dy), window.RenderScaling);
        }
        var region = CreatePolygonRgn(points, points.Length, 1);
        if (region != 0 && SetWindowRgn(Handle(window), region, true) == 0) DeleteObject(region);
    }

    // An acrylic window otherwise paints its padding, including the gap
    // between the pill and toolbar. Give Windows their two rounded regions.
    internal static void Shape(Window window, Rect body, double radius, Rect? bar = null)
    {
        if (!OperatingSystem.IsWindows()) return;
        var hwnd = Handle(window);
        if (hwnd == 0 || body.Width <= 0 || body.Height <= 0) return;
        double scale = window.RenderScaling;
        int Px(double value) => (int)Math.Round(value * scale);
        nint Round(Rect r, double corner) => CreateRoundRectRgn(Px(r.Left), Px(r.Top), Px(r.Right)+1,
            Px(r.Bottom)+1, Px(corner*2), Px(corner*2));
        var region = Round(body, radius);
        if (region == 0) return;
        try
        {
            if (bar is { } toolbar)
            {
                var extra = Round(toolbar, toolbar.Height / 2);
                if (extra == 0) return;
                try { if (CombineRgn(region, region, extra, 2) == 0) return; }
                finally { DeleteObject(extra); }
            }
            // On success the window manager owns the region.
            if (SetWindowRgn(hwnd, region, true) != 0) region = 0;
        }
        finally { if (region != 0) DeleteObject(region); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
        public readonly bool Contains(PixelPoint p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
    }

    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint parent);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Bounds rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int x, int y, int right, int bottom, int w, int h);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(nint result, nint first, nint second, int mode);
    [DllImport("gdi32.dll")] private static extern nint CreatePolygonRgn(PixelPoint[] points, int count, int mode);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region, int x, int y);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint hwnd, nint region);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
}
