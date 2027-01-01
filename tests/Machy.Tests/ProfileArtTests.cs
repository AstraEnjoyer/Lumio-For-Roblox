using Machy.Desktop.Services;
using SkiaSharp;

namespace Machy.Tests;

public class ProfileArtTests : Fixture
{
    [Fact]
    public void PersonalProfileRejectsUnsafeImagesAndRetainsLastGoodCrop()
    {
        using var bitmap = new SKBitmap(300, 120);
        bitmap.Erase(SKColors.Magenta);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        foreach (bool wide in new[] { false, true })
        {
            using var input = data.AsStream();
            ProfileArt.Import(Root, input, wide);
            var path = ProfileArt.FileName(Root, wide);
            var original = File.ReadAllBytes(path);
            using var result = SKBitmap.Decode(original);
            Assert.Equal(wide ? 1600 : 384, result.Width);
            Assert.Equal(wide ? 400 : 384, result.Height);
            Assert.Equal(SKColors.Magenta, result.GetPixel(100, 100));
            using var invalid = new MemoryStream([1, 2, 3, 4]);
            Assert.Throws<InvalidDataException>(() => ProfileArt.Import(Root, invalid, wide));
            using var large = new MemoryStream(new byte[ProfileArt.Limit + 1]);
            Assert.Throws<InvalidDataException>(() => ProfileArt.Import(Root, large, wide));
            Assert.Equal(original, File.ReadAllBytes(path));
        }
    }
}
