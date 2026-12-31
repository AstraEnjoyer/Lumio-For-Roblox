# Run on a clean Windows test desktop after building Machy in Release.
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class CaptionCheck {
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")]
    public static extern uint GetStyle(IntPtr window, int index);
    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr window, int command);

    private struct Rect { public int Left, Top, Right, Bottom; }
    private struct Point { public int X, Y; }
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll", EntryPoint="SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint="GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    public static void CheckPlacement(IntPtr window) {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref info) || !GetWindowRect(window, out var rect))
            throw new Exception("Cannot measure startup placement.");
        var area = info.Work;
        var scale = GetDpiForWindow(window) / 96.0;
        var width = Math.Min(1445 * scale, (area.Right - area.Left) * .9);
        var height = Math.Min(874 * scale, (area.Bottom - area.Top) * .9);
        Console.WriteLine("Startup size {0} x {1}, scale {2}", rect.Right - rect.Left, rect.Bottom - rect.Top, scale);
        if (Math.Abs(rect.Right - rect.Left - width) > 2 || Math.Abs(rect.Bottom - rect.Top - height) > 2 ||
            Math.Abs(rect.Left + rect.Right - area.Left - area.Right) > 4 ||
            Math.Abs(rect.Top + rect.Bottom - area.Top - area.Bottom) > 4)
            throw new Exception("Unexpected initial window size or center.");
    }

    public static void CheckFrame(IntPtr window, bool restored) {
        var origin = new Point();
        if (!GetWindowRect(window, out var rect) || !ClientToScreen(window, ref origin))
            throw new Exception("Cannot measure window frame.");
        Console.WriteLine("Top inset: {0}px", origin.Y - rect.Top);
        if (origin.Y != rect.Top) throw new Exception("Window frame reserves space above the client.");
        if (!restored) return;

        // WM_NCHITTEST at the top centre must still return HTTOP for resizing.
        int position = ((rect.Top + 1) << 16) | (((rect.Left + rect.Right) / 2) & 0xffff);
        var hit = SendMessage(window, 0x84, IntPtr.Zero, new IntPtr(position));
        if (hit.ToInt64() != 12) throw new Exception("Expected HTTOP, got " + hit);
    }
}
'@
$app = Start-Process -FilePath "$PSScriptRoot/../src/Machy.Desktop/bin/Release/net10.0-windows10.0.19041.0/Machy.exe" -PassThru
try {
    for ($i = 0; $i -lt 100; $i++) {
        $app.Refresh()
        if ($app.HasExited) { throw "Machy exited before opening a window." }
        if ($app.MainWindowHandle -ne 0) { break }
        Start-Sleep -Milliseconds 200
    }
    $window = $app.MainWindowHandle
    if ($window -eq 0) { throw "No Machy window found." }
    for ($i = 0; $i -lt 50 -and [CaptionCheck]::GetForegroundWindow() -ne $window; $i++) { Start-Sleep -Milliseconds 100 }
    if ([CaptionCheck]::GetForegroundWindow() -ne $window) { throw "Launcher did not receive foreground on startup." }
    Write-Host "Launcher received foreground on startup."
    # Check the real HWND on startup, maximize, restore, minimize and restore.
    foreach ($command in 0, 3, 9, 6, 9) {
        if ($command) { [void][CaptionCheck]::ShowWindow($window, $command) }
        Start-Sleep -Milliseconds 750
        if ($command -eq 0) { [CaptionCheck]::CheckPlacement($window) }
        $style = [CaptionCheck]::GetStyle($window, -16)
        Write-Host ('ShowWindow {0} style 0x{1:X8}' -f $command, $style)
        if ($command -ne 6) { [CaptionCheck]::CheckFrame($window, ($command -ne 3)) }
        if (!$style -or ($style -band 0x00CB0000)) { throw "Unexpected native caption or buttons." }
        if ($command -in 0, 9 -and !($style -band 0x00040000)) { throw "Missing resize frame." }
        if ($command -eq 3 -and !($style -band 0x01000000)) { throw "Maximize failed." }
        if ($command -eq 6 -and !($style -band 0x20000000)) { throw "Minimize failed." }
        if ($command -eq 9 -and ($style -band 0x21000000)) { throw "Restore failed." }
    }
    # A second launch must restore this HWND and exit without starting another UI.
    [void][CaptionCheck]::ShowWindow($window, 6)
    Start-Sleep -Milliseconds 500
    if (!([CaptionCheck]::GetStyle($window, -16) -band 0x20000000)) { throw "Expected minimized window." }
    $second = Start-Process -FilePath $app.Path -PassThru
    try {
        if (!$second.WaitForExit(10000) -or $second.ExitCode -ne 0) { throw "Second launch failed to exit cleanly." }
        for ($i = 0; $i -lt 50; $i++) {
            if (!([CaptionCheck]::GetStyle($window, -16) -band 0x20000000)) { break }
            Start-Sleep -Milliseconds 100
        }
        $app.Refresh()
        if ($app.HasExited -or $app.MainWindowHandle -ne $window -or
            ([CaptionCheck]::GetStyle($window, -16) -band 0x20000000)) { throw "Original window was not restored." }
    } finally {
        if (!$second.HasExited) { $second.Kill() }
    }
    # Closing with default preferences should hide the same live HWND until reactivation.
    if (!$app.CloseMainWindow()) { throw "Could not request close." }
    for ($i = 0; $i -lt 50 -and [CaptionCheck]::IsWindowVisible($window); $i++) {
        Start-Sleep -Milliseconds 100
    }
    if ($app.HasExited -or [CaptionCheck]::IsWindowVisible($window)) { throw "Close did not hide to tray." }
    $relaunch = Start-Process -FilePath $app.Path -PassThru
    try {
        if (!$relaunch.WaitForExit(10000) -or $relaunch.ExitCode -ne 0) { throw "Tray relaunch failed." }
        for ($i = 0; $i -lt 50 -and ![CaptionCheck]::IsWindowVisible($window); $i++) {
            Start-Sleep -Milliseconds 100
        }
        $app.Refresh()
        if ($app.HasExited -or $app.MainWindowHandle -ne $window -or ![CaptionCheck]::IsWindowVisible($window)) {
            throw "The original tray window did not return."
        }
        [CaptionCheck]::CheckFrame($window, $true)
    } finally {
        if (!$relaunch.HasExited) { $relaunch.Kill() }
    }
} finally {
    if (!$app.HasExited) {
        [void]$app.CloseMainWindow()
        if (!$app.WaitForExit(5000)) { $app.Kill() }
    }
}

# The receiving form uses Windows PowerShell's desktop .NET Framework runtime.
if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
    powershell.exe -NoProfile -NonInteractive -File "$PSScriptRoot/check-click-through.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'Desktop widget input check failed.' }
}
