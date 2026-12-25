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
                throw new HymnFormatException($"A fájl nem található: {path}");
            if (info.Length == 0)
                throw new HymnFormatException("A kiválasztott fájl üres.");
            if (info.Length > MaxBytes)
                throw new HymnFormatException("A fájl túl nagy (legfeljebb 20 MB lehet).");

            byte[] bytes = File.ReadAllBytes(path);

            if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
                throw new HymnFormatException("A fájl UTF-16 kódolásúnak tűnik. Mentse el UTF-8 kódolással (pl. Jegyzettömb → Mentés másként → Kódolás: UTF-8).");

            int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            throw new HymnFormatException("A fájl nem érvényes UTF-8 kódolású, ezért az ékezetes betűk sérülnének. Mentse el UTF-8 kódolással.");
        }
        catch (UnauthorizedAccessException)
        {
            throw new HymnFormatException("A fájlhoz nincs hozzáférési jogosultság.");
        }
        catch (IOException ex)
        {
            throw new HymnFormatException("A fájl nem olvasható (talán használatban van): " + ex.Message);
        }
    }
}
