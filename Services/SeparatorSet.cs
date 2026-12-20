using System.Text.RegularExpressions;

namespace HymnProjector.Services;

/// <summary>
/// A három elválasztó (sor, versszak, ének). A megadott szövegben escape-jelek használhatók:
/// \n, \r, \t, \\ és \uXXXX (négy hexa számjegy).
/// </summary>
public sealed record SeparatorSet(string Line, string Verse, string Song)
{
    public static SeparatorSet Default { get; } = new("/", "|", "#");

    /// <summary>Feloldja az escape-jeleket, normalizálja az újsorokat és ellenőrzi az értékeket.</summary>
    public SeparatorSet Resolve()
    {
        var resolved = new SeparatorSet(Decode(Line), Decode(Verse), Decode(Song));
        resolved.Validate();
        return resolved;
    }

    private static string Decode(string? s)
    {
        s ??= "";
        s = Regex.Replace(s, @"\\(u[0-9A-Fa-f]{4}|[nrt\\])", m => m.Value[1] switch
        {
            'n' => "\n",
            'r' => "\r",
            't' => "\t",
            '\\' => "\\",
            _ => ((char)Convert.ToInt32(m.Value.Substring(2), 16)).ToString()
        });
        return s.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private static string Show(string s) => s.Replace("\n", "\\n").Replace("\t", "\\t");

    private void Validate()
    {
        foreach (var (name, value) in new[] { (I18n.T("SepNameLine"), Line), (I18n.T("SepNameVerse"), Verse), (I18n.T("SepNameSong"), Song) })
        {
            if (value.Length == 0)
                throw new HymnFormatException(I18n.F("SepEmpty", name));
            if (value.Any(char.IsDigit))
                throw new HymnFormatException(I18n.F("SepDigit", name));
        }

        // Feldolgozási sorrend: ének -> versszak -> sor.
        // A durvább elválasztó nem lehet része/azonos a finomabbal, különben a felosztás félreérthető.
        CheckPair(I18n.T("SepNameSong"), Song, I18n.T("SepNameVerse"), Verse);
        CheckPair(I18n.T("SepNameSong"), Song, I18n.T("SepNameLine"), Line);
        CheckPair(I18n.T("SepNameVerse"), Verse, I18n.T("SepNameLine"), Line);
    }

    private static void CheckPair(string coarseName, string coarse, string fineName, string fine)
    {
        if (fine.Contains(coarse))
            throw new HymnFormatException(
                I18n.F("SepAmbiguous", coarseName, Show(coarse), fineName, Show(fine)));
    }
}
