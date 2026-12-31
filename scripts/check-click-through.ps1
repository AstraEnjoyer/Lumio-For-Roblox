# Use only the isolated Windows runner. Exercise real desktop hit testing between
# Machy and a different process, without forwarding messages to either app.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Requires a disposable GitHub-hosted Windows desktop.'
}
Add-Type -ReferencedAssemblies System.Windows.Forms,System.Drawing -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class InputTarget : Form {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RectangleEdges bounds);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point at);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowLongW(IntPtr hwnd, int index);
    static void CheckToolWindow(IntPtr hwnd) {
        const uint toolWindow = 0x80, appWindow = 0x40000;
        if ((GetWindowLongW(hwnd, -20) & (toolWindow | appWindow)) != toolWindow)
            throw new Exception("Desktop overlay can appear in the Windows task switcher.");
    }
    struct RectangleEdges { public int Left, Top, Right, Bottom; }

    int downs, ups, drags, wheels;
    public InputTarget() {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen.WorkingArea;
        BackColor = Color.White;
        MouseDown += (s,e) => downs++;
        MouseUp += (s,e) => ups++;
        MouseMove += (s,e) => { if (e.Button == MouseButtons.Left) drags++; };
        MouseWheel += (s,e) => wheels += e.Delta;
    }
    static void Pump(int ms) {
        var clock = Stopwatch.StartNew();
        do { Application.DoEvents(); System.Threading.Thread.Sleep(10); } while (clock.ElapsedMilliseconds < ms);
    }
    public void Check(string name) {
        string title = "Machy \u00b7 " + name;
        RectangleEdges body, bar;
        var controls = FindWindow(null, title + " controls");
        if (controls == IntPtr.Zero || !GetWindowRect(controls, out bar) ||
            !GetWindowRect(FindWindow(null, title), out body)) throw new Exception("Missing windows for " + name);
        var at = new Point((body.Left + body.Right)/2, body.Top + (body.Bottom-body.Top)*2/3);
        var button = new Point((bar.Left+bar.Right)/2, (bar.Top+bar.Bottom)/2);
        if (WindowFromPoint(button) != controls) throw new Exception("Toolbar covered for " + name);
        // A hidden or blank pass-through window must not count as a pass.
        using (var patch = new Bitmap(92,48))
        using (var graphics = Graphics.FromImage(patch)) {
            graphics.CopyFromScreen(at.X-46,at.Y-24,0,0,patch.Size);
            int low = 255, high = 0;
            for (int x=0; x<patch.Width; x++)
            for (int y=0; y<patch.Height; y++) {
                int b = patch.GetPixel(x,y).G;
                low = Math.Min(low,b); high = Math.Max(high,b);
            }
            if (high-low < 12) throw new Exception(name + " is blank over the receiving window: " + low);
        }
        Cursor.Position = at;
        Pump(120);
        if (GetForegroundWindow() != Handle || WindowFromPoint(at) != Handle)
            throw new Exception(name + " blocked the receiving window");
        downs = ups = drags = wheels = 0;
        mouse_event(2,0,0,0,UIntPtr.Zero);
        try { Pump(80); Cursor.Position = new Point(at.X+12,at.Y+8); Pump(80); }
        finally { mouse_event(4,0,0,0,UIntPtr.Zero); }
        Pump(80);
        mouse_event(0x800,0,0,120,UIntPtr.Zero);
        Pump(120);
        if (downs != 1 || drags == 0 || ups != 1 || wheels != 120 || GetForegroundWindow() != Handle)
            throw new Exception(name + " did not pass down, drag, up and wheel with focus intact");
        Console.WriteLine(name + " passed mouse down, drag, up, wheel and focus. Toolbar accessible.");
        if (name == "Mouse Motion") {
            var grip = new Point(bar.Left + (bar.Right-bar.Left)/8,button.Y);
            Cursor.Position = grip;
            Pump(120);
            if (WindowFromPoint(grip) != controls) throw new Exception("Grip is obstructed");
            mouse_event(2,0,0,0,UIntPtr.Zero);
            try { Pump(120); Cursor.Position = new Point(grip.X+32,grip.Y+24); Pump(200); }
            finally { mouse_event(4,0,0,0,UIntPtr.Zero); }
            Pump(250);
            RectangleEdges moved;
            if (!GetWindowRect(FindWindow(null,title),out moved) ||
                moved.Left != body.Left+32 || moved.Top != body.Top+24)
                throw new Exception("Dragging the grip did not move the meter with the pointer.");
            Console.WriteLine("Toolbar grip moved the live mouse meter over the receiving window.");

            // Stack the meter below Keystrokes. Check the narrow hit region on
            // the side, then drag the vertical grip back to the starting spot.
            for (int i=0; i<2; i++) {
                if (!GetWindowRect(controls, out bar)) throw new Exception("Missing toolbar");
                int cx = (bar.Left+bar.Right)/2, cy = (bar.Top+bar.Bottom)/2;
                var handle = i == 0 ? new Point(cx-51,cy) : new Point(cx,cy-51);
                if (WindowFromPoint(handle) != controls) throw new Exception("Cannot reach the grip");
                Cursor.Position = handle;
                Pump(100);
                mouse_event(2,0,0,0,UIntPtr.Zero);
                try {
                    Pump(100);
                    Cursor.Position = i == 0 ? new Point(handle.X-252,handle.Y+111) : new Point(handle.X+220,handle.Y-135);
                    Pump(150);
                } finally { mouse_event(4,0,0,0,UIntPtr.Zero); }
                Pump(500);
                if (!GetWindowRect(controls, out bar)) throw new Exception("Lost toolbar after moving");
                cx = (bar.Left+bar.Right)/2; cy = (bar.Top+bar.Bottom)/2;
                bool vertical = WindowFromPoint(new Point(cx,cy+50)) == controls;
                bool horizontal = WindowFromPoint(new Point(cx+50,cy)) == controls;
                if (vertical != (i == 0) || horizontal != (i == 1) ||
                    WindowFromPoint(new Point(cx+50,cy+50)) != Handle)
                    throw new Exception("Unexpected toolbar hit region after rotating.");
            }
            Console.WriteLine("Side and top grips work. Empty corners pass through.");
            CheckToolWindow(controls);
            CheckToolWindow(FindWindow(null, title));
            CheckHud(controls, title, false);
            CheckHud(controls, title, true);
        }
    }
    void CheckHud(IntPtr controls, string title, bool save) {
        RectangleEdges bar, before, after;
        var meter = FindWindow(null, title);
        if (!GetWindowRect(controls, out bar) || !GetWindowRect(meter, out before))
            throw new Exception("Missing meter before HUD edit");
        var grip = new Point((bar.Left+bar.Right)/2-51,(bar.Top+bar.Bottom)/2);
        Cursor.Position = grip;
        Pump(120);
        keybd_event(0x10,0,0,UIntPtr.Zero);
        try {
            Pump(100);
            mouse_event(2,0,0,0,UIntPtr.Zero);
            Pump(100);
            Cursor.Position = new Point(grip.X-40,grip.Y+50);
            Pump(700);
            Cursor.Position = save ? new Point(426,300) : new Point(360,380);
            Pump(150);
        } finally {
            mouse_event(4,0,0,0,UIntPtr.Zero);
            keybd_event(0x10,0,2,UIntPtr.Zero);
        }
        Pump(300);
        var editor = FindWindow(null, "Machy \u00b7 Desktop HUD");
        if (!IsWindowVisible(editor) || IsWindowVisible(meter) || IsWindowVisible(controls))
            throw new Exception("Shift-drag did not replace the live widget with the HUD editor.");
        // Activate the edit surface even if the no-activate grip did not transfer focus.
        Cursor.Position = new Point(35,410);
        Pump(100);
        mouse_event(2,0,0,0,UIntPtr.Zero);
        mouse_event(4,0,0,0,UIntPtr.Zero);
        Pump(150);
        if (GetForegroundWindow() != editor) throw new Exception("HUD did not take focus");
        if (save) {
            SendKeys.SendWait("^s");
            Pump(950);
            if (IsWindowVisible(editor) || !IsWindowVisible(controls) || !IsWindowVisible(meter) ||
                !GetWindowRect(meter,out after) || !GetWindowRect(controls,out bar) ||
                Math.Abs(after.Left - 354) > 16 || Math.Abs(after.Top - 192) > 16)
                throw new Exception("HUD save did not apply the draft.");
            int cx = (bar.Left+bar.Right)/2, cy = (bar.Top+bar.Bottom)/2;
            if (WindowFromPoint(new Point(cx,cy-51)) != controls ||
                WindowFromPoint(new Point(cx+50,cy)) == controls)
                throw new Exception("Saved grip is not accessible beside Keystrokes.");
            Console.WriteLine("HUD save moved the toolbar clear of Keystrokes. Overlay tool styles verified.");
            return;
        }
        SendKeys.SendWait("{ESC}");
        Pump(650);
        if (IsWindowVisible(editor) || !IsWindowVisible(controls) || !IsWindowVisible(meter) ||
            !GetWindowRect(meter,out after) || after.Left != before.Left || after.Top != before.Top)
            throw new Exception("Cancel did not restore the desktop meter and grip.");
        Console.WriteLine("Shift-drag entered the desktop HUD. Escape restored the original meter and grip.");
    }
    public void RunChecks() {
        Show(); Activate(); Pump(500);
        Check("Performance"); Check("Keystrokes"); Check("Mouse Motion");
    }
}
'@

$folder = Join-Path $env:LOCALAPPDATA 'Lumio'
$file = Join-Path $folder 'preferences.json'
$original = if (Test-Path $file) { [IO.File]::ReadAllText($file) }
[void][IO.Directory]::CreateDirectory($folder)
$inputTarget = $null
$app = $null
try {
    [IO.File]::WriteAllText($file, @'
{"ReducedMotion":false,"PerformancePromptAnswered":true,"ProfileDefaultsVersion":2,"Tools":{"Meters":{
"Performance":{"Enabled":true,"Desktop":{"X":40,"Y":60,"Pinned":true}},
"Keystrokes":{"Enabled":true,"Desktop":{"X":340,"Y":60,"Pinned":true}},
"Mouse":{"Enabled":true,"Desktop":{"X":580,"Y":60,"Pinned":true}}
}}}
'@)
    $app = Start-Process -FilePath "$PSScriptRoot/../src/Machy.Desktop/bin/Release/net10.0-windows10.0.19041.0/Machy.exe" -PassThru
    if (!$app.WaitForInputIdle(15000)) { throw 'Machy failed to start' }
    Start-Sleep -Seconds 3
    $inputTarget = New-Object InputTarget
    $inputTarget.RunChecks()
} finally {
    if ($inputTarget) { $inputTarget.Dispose() }
    if ($app -and !$app.HasExited) { $app.Kill(); $app.WaitForExit() }
    if ($null -ne $original) { [IO.File]::WriteAllText($file,$original) }
    else { [IO.File]::Delete($file) }
}
