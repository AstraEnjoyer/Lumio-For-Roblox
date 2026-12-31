using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Media.Imaging;

namespace Lumio.Desktop.Views;

internal static class WidgetWallpaper
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SystemParametersInfo(uint action, uint length, StringBuilder path, uint flags);

    // One local, downsampled image per gallery. Never fetch a remote wallpaper.
    internal static Bitmap? Load()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var path = new StringBuilder(32768);
        if (!SystemParametersInfo(0x73, (uint)path.Capacity, path, 0)) return null;
        var file = path.ToString();
        try
        {
            if (!Path.IsPathFullyQualified(file) || file.StartsWith(@"\\") ||
                new DriveInfo(Path.GetPathRoot(file)!).DriveType != DriveType.Fixed) return null;
            using var stream = File.OpenRead(file);
            if (stream.Length > 32 * 1024 * 1024) return null;
            return Bitmap.DecodeToWidth(stream, 1100);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
