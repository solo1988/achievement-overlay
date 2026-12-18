using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace AchievementOverlay;

/// <summary>WPF does not decode WebP. Skia does, then the bitmap is frozen for the UI thread.</summary>
public static class WebpImages
{
    public static ImageSource? Load(string? path, int decodeWidth)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;
        if (!path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
            return TipLineView.LoadFrozen(path, decodeWidth);

        try
        {
            using var bitmap = SKBitmap.Decode(path);
            if (bitmap == null)
                return null;
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 90);
            var stream = new MemoryStream();
            data.SaveTo(stream);
            stream.Position = 0;
            var result = new BitmapImage();
            result.BeginInit();
            result.CacheOption = BitmapCacheOption.OnLoad;
            result.StreamSource = stream;
            if (decodeWidth > 0)
                result.DecodePixelWidth = decodeWidth;
            result.EndInit();
            result.Freeze();
            return result;
        }
        catch (Exception ex)
        {
            Logger.Warn($"WebP '{path}': {ex.Message}");
            return null;
        }
    }
}
