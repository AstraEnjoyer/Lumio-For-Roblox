using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Lumio.Core;
using Lumio.Desktop.ViewModels;
using Lumio.Desktop.Views;

namespace Lumio.Tests;

public sealed class MouseMotionTests : Fixture
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CameraTurnsSurviveRecenteringAndAreConsumedOnce(bool visible)
    {
        var frame = new MouseFrame();
        var center = new PixelPoint(1280, 800);
        frame.Focus(1);
        Assert.Equal(default, frame.Take(center, visible));
        frame.Add(new(14, -3));
        frame.Add(new(8, 1));
        Assert.Equal(new Vector(22, -2), frame.Take(center, visible));
        Assert.Equal(default, frame.Take(center, visible));
    }

    [Fact]
    public void FreeCursorUsesScreenSpeedWithoutDoublingAndLockChangesDoNotJump()
    {
        var frame = new MouseFrame();
        frame.Take(new(-200, 50), true);
        frame.Add(new(10, -5));
        Assert.Equal(new Vector(16, -8), frame.Take(new(-184, 42), true));
        frame.Add(new(4, 2));
        Assert.Equal(new Vector(4, 2), frame.Take(new(800, 500), false));
        frame.Add(new(-20, 0));
        frame.Add(new(20, 0));
        Assert.Equal(default, frame.Take(new(790, 510), false));
        Assert.Equal(default, frame.Take(new(-184, 42), true));
        Assert.Equal(new Vector(3, 4), frame.Take(new(-181, 46), true));
    }

    [Fact]
    public void FocusChangesDiscardQueuedPacketsAndResetTheCursorBaseline()
    {
        var frame = new MouseFrame();
        frame.Focus(1);
        frame.Take(new(80, 60), true);
        frame.Add(new(40, -80));
        Assert.True(frame.Focus(2));
        Assert.Equal(default, frame.Take(new(1920, 1080), true));
        frame.Add(new(-8, 5));
        Assert.False(frame.Focus(2));
        Assert.Equal(new Vector(-8, 5), frame.Take(null, false));
        Assert.Equal(default, frame.Take(new(40, 80), true));
        Assert.True(frame.Focus(0));
        Assert.Equal(default, frame.Take(new(-200, 0), true));
    }

    [Fact]
    public void RawMouseReadsSignedMotionAndIgnoresButtonAndWheelData()
    {
        Span<byte> bytes = stackalloc byte[24];
        bytes.Clear();
        bytes[4] = 1;
        bytes[5] = 4;
        bytes[6] = 120;
        Assert.Null(MemoryMarshal.Read<RawMouse.MouseData>(bytes).Movement);
        bytes[0] = 8; // MOUSE_MOVE_NOCOALESCE still reports relative motion.
        BinaryPrimitives.WriteInt32LittleEndian(bytes[12..], -91);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[16..], 13);
        Assert.Equal(new Vector(-91, 13), MemoryMarshal.Read<RawMouse.MouseData>(bytes).Movement);
    }

    [Fact]
    public void AbsoluteDeviceUsesScreenCoordinatesInsteadOfNormalizedRawValues()
    {
        var frame = new MouseFrame();
        var absolute = new RawMouse.MouseData { Flags = 3, X = 65535, Y = 32000 };
        frame.Take(new(400, 300), false);
        frame.Add(absolute.Movement!.Value);
        Assert.Equal(new Vector(-5, 20), frame.Take(new(395, 320), false));
    }

    [Fact]
    public void MouseRegistrationRequiresAWindowAndReleasesItsSlot()
    {
        Assert.False(RawMouse.TryRegister(0));
        Assert.False(RawMouse.Unregister(0));
        if (OperatingSystem.IsWindows())
        {
            // A message-only window exercises user32 without moving the real
            // pointer, processing user input or activating anything on screen.
            var hwnd = CreateWindowExW(0, "STATIC", "", 0, 0, 0, 0, 0, -3, 0, 0, 0);
            Assert.NotEqual(0, hwnd);
            try
            {
                Assert.True(RawMouse.TryRegister(hwnd));
                Assert.False(RawMouse.TryRegister(hwnd));
                Assert.False(RawMouse.Unregister(hwnd + 1));
                Assert.True(RawMouse.Unregister(hwnd));
                Assert.True(RawMouse.TryRegister(hwnd));
            }
            finally
            {
                RawMouse.Unregister(hwnd);
                DestroyWindow(hwnd);
            }
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);

    [AvaloniaFact]
    public void LocalPointerRestartsCleanlyAfterMovingTheWidgetToAndFromDesktop()
    {
        var model = new MainViewModel(Store, PlayerService) { ReducedMotion = true, MusicEnabled = false };
        var window = new MainWindow(model);
        window.Show();
        try
        {
            model.SetMeter(MeterKind.Mouse, new(Enabled: true));
            var display = Assert.Single(window.FloatingLayer.GetVisualDescendants().OfType<MeterDisplay>());
            window.MouseMove(new(250, 160));
            window.MouseMove(new(270, 180));
            Assert.True(display.Dot.X > 0 && display.Dot.Y > 0);
            model.SetMeter(MeterKind.Mouse, new(Enabled: true, Desktop: new(420, 240)));
            Assert.Equal(default, display.Dot);
            model.SetMeter(MeterKind.Mouse, new(Enabled: true));
            window.MouseMove(new(650, 270));
            Assert.Equal(default, display.Dot);
            window.MouseMove(new(640, 270));
            Assert.True(display.Dot.X < 0);
            window.Hide();
            Assert.Equal(default, display.Dot);
        }
        finally { window.Close(); }
    }
}
