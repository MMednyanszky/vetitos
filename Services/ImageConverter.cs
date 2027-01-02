using System.IO;
using System.Windows.Media.Imaging;

namespace HymnProjector.Services;

/// <summary>A böngészők (az OBS böngészőforrása) által nem támogatott képformátumok átalakítása.</summary>
public static class ImageConverter
{
    /// <summary>PNG-vé alakítja a képet (pl. TIFF-et). Hiba esetén null.</summary>
    public static byte[]? ToPngBytes(string path)
    {
        try
        {
            BitmapDecoder decoder = BitmapDecoder.Create(
                new Uri(path, UriKind.Absolute), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(decoder.Frames[0]);

            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        catch
        {
            return null;
        }
    }
}
