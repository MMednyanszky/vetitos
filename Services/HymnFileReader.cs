using System.Text;

namespace HymnProjector.Services;

/// <summary>Egyetlen felelősség: a fájl biztonságos beolvasása szigorú UTF-8 dekódolással.</summary>
public static class HymnFileReader
{
    private const long MaxBytes = 20L * 1024 * 1024;

    public static string ReadAllText(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
                throw new HymnFormatException(I18n.F("FileNotFound", path));
            if (info.Length == 0)
                throw new HymnFormatException(I18n.T("FileEmpty"));
            if (info.Length > MaxBytes)
                throw new HymnFormatException(I18n.T("FileTooLarge"));

            byte[] bytes = File.ReadAllBytes(path);

            if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
                throw new HymnFormatException(I18n.T("FileUtf16"));

            int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            throw new HymnFormatException(I18n.T("FileNotUtf8"));
        }
        catch (UnauthorizedAccessException)
        {
            throw new HymnFormatException(I18n.T("FileNoAccess"));
        }
        catch (IOException ex)
        {
            throw new HymnFormatException(I18n.F("FileNotReadable", ex.Message));
        }
    }
}
