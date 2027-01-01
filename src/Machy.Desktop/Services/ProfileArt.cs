using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SkiaSharp;

namespace Machy.Desktop.Services;

internal static class ProfileArt
{
    internal const int Limit = 8 * 1024 * 1024;
    private const string Invalid = "Choose a PNG, JPEG or WebP image up to 8 MB and 16 megapixels.";

    internal static string FileName(string folder, bool wide) =>
        Path.Combine(folder, wide ? "profile-cover.png" : "profile-picture.png");

    internal static async Task<byte[]?> ChooseAsync(TopLevel window, bool wide)
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Choose a picture · up to 8 MB",
            FileTypeFilter = [new("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"] }]
        });
        using var file = files.FirstOrDefault();
        if (file == null) return null;
        await using var input = await file.OpenReadAsync();
        return await Task.Run(() => Crop(input, wide));
    }

    // Store only a bounded crop. Neither the source path nor photo metadata is retained.
    internal static void Import(string folder, Stream input, bool wide) => Save(folder, Crop(input, wide), wide);

    private static byte[] Crop(Stream input, bool wide)
    {
        if (input.CanSeek && input.Length > Limit) throw new InvalidDataException(Invalid);
        using var buffer = new MemoryStream();
        var block = new byte[65536];
        int read;
        while ((read = input.Read(block)) > 0)
        {
            if (buffer.Length + read > Limit) throw new InvalidDataException(Invalid);
            buffer.Write(block, 0, read);
        }
        buffer.Position = 0;
        using var codec = SKCodec.Create(buffer);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Webp)
            || codec.Info.Width is <= 0 or > 8192 || codec.Info.Height is <= 0 or > 8192 ||
            (long)codec.Info.Width * codec.Info.Height > 16_000_000) throw new InvalidDataException(Invalid);
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height);
        using var source = new SKBitmap(info);
        if (codec.GetPixels(info, source.GetPixels()) != SKCodecResult.Success) throw new InvalidDataException(Invalid);
        var target = new SKImageInfo(wide ? 1600 : 384, wide ? 400 : 384);
        using var output = SKSurface.Create(target);
        var canvas = output.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(target.Width / 2f, target.Height / 2f);
        var origin = codec.EncodedOrigin;
        bool sideways = origin >= SKEncodedOrigin.LeftTop;
        if (origin is SKEncodedOrigin.TopRight or SKEncodedOrigin.BottomLeft or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom)
            canvas.Scale(-1, 1);
        canvas.RotateDegrees(origin switch
        {
            SKEncodedOrigin.BottomRight or SKEncodedOrigin.BottomLeft => 180,
            SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftTop => 90,
            SKEncodedOrigin.LeftBottom or SKEncodedOrigin.RightBottom => -90,
            _ => 0
        });
        float scale = Math.Max((float)target.Width / (sideways ? info.Height : info.Width),
            (float)target.Height / (sideways ? info.Width : info.Height));
        canvas.Scale(scale);
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
        canvas.DrawBitmap(source, -info.Width / 2f, -info.Height / 2f, paint);
        using var image = output.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    internal static void Save(string folder, byte[] crop, bool wide)
    {
        Directory.CreateDirectory(folder);
        var path = FileName(folder, wide);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, crop);
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
