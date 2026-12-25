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
        foreach (var (name, value) in new[] { ("sorok", Line), ("versszakok", Verse), ("énekek", Song) })
        {
            if (value.Length == 0)
                throw new HymnFormatException($"A(z) {name} elválasztója nem lehet üres.");
            if (value.Any(char.IsDigit))
                throw new HymnFormatException($"A(z) {name} elválasztója nem tartalmazhat számjegyet (összetéveszthető a sorszámmal).");
        }

        // Feldolgozási sorrend: ének -> versszak -> sor.
        // A durvább elválasztó nem lehet része/azonos a finomabbal, különben a felosztás félreérthető.
        CheckPair("énekek", Song, "versszakok", Verse);
        CheckPair("énekek", Song, "sorok", Line);
        CheckPair("versszakok", Verse, "sorok", Line);
    }

    private static void CheckPair(string coarseName, string coarse, string fineName, string fine)
    {
        if (fine.Contains(coarse))
            throw new HymnFormatException(
                $"Az elválasztók félreérthetők: a(z) {coarseName} elválasztója („{Show(coarse)}”) azonos a(z) {fineName} elválasztójával " +
                $"(„{Show(fine)}”), vagy része annak. A finomabb elválasztó lehet része a durvábbnak (pl. sor: \\n, versszak: \\n\\n), fordítva nem.");
    }
}
