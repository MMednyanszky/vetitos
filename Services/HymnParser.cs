using System.Globalization;
using System.Text.RegularExpressions;
using HymnProjector.Models;

namespace HymnProjector.Services;

/// <summary>
/// Szövegfeldolgozás. Három, egymástól külön lépés: énekekre bontás, versszakokra bontás, sorokra bontás.
/// Nem érint fájlt és felületet.
/// </summary>
public static class HymnParser
{
    public const int MaxDigits = 4;

    public static ParseResult Parse(string text, SeparatorSet configured)
    {
        SeparatorSet sep = configured.Resolve();   // HymnFormatException, ha az elválasztók hibásak

        if (string.IsNullOrWhiteSpace(text))
            throw new HymnFormatException("A fájl üres, nincs benne feldolgozható szöveg.");

        text = text.Replace("\r\n", "\n").Replace('\r', '\n');

        // Ha egyik elválasztó sem használ újsort, a fájl sortörései csak szóközök.
        bool newlineIsSeparator = sep.Line.Contains('\n') || sep.Verse.Contains('\n') || sep.Song.Contains('\n');
        text = newlineIsSeparator
            ? Regex.Replace(text, @"[ \t]+(?=\n)", "")   // sorvégi szóközök eltávolítása
            : text.Replace('\n', ' ');

        var result = new ParseResult();
        int blockNo = 0;

        foreach (string raw in text.Split(sep.Song))
        {
            string block = raw.Trim();
            if (block.Length == 0) continue;           // pl. a fájl eleji vagy végi elválasztó
            blockNo++;
            ParseSong(block, blockNo, sep, result);
        }

        foreach (var g in result.Hymns.GroupBy(h => h.Number).Where(g => g.Count() > 1))
            result.Issues.Add(new ParseIssue(IssueSeverity.Warning,
                $"A(z) {g.Key}. sorszám {g.Count()}-szor szerepel; a listában mindegyik megjelenik."));

        return result;
    }

    private static void ParseSong(string block, int blockNo, SeparatorSet sep, ParseResult result)
    {
        string where = $"{blockNo}. énekblokk („{Snippet(block)}”)";

        int i = 0;
        while (i < block.Length && char.IsAsciiDigit(block[i])) i++;

        if (i == 0)
        {
            result.Issues.Add(new ParseIssue(IssueSeverity.Error,
                $"{where}: hiányzik az éneksorszám – minden éneknek számmal kell kezdődnie. Az ének kimaradt."));
            return;
        }
        if (i > MaxDigits)
        {
            result.Issues.Add(new ParseIssue(IssueSeverity.Error,
                $"{where}: az éneksorszám túl hosszú ({i} számjegy, legfeljebb {MaxDigits} lehet). Az ének kimaradt."));
            return;
        }
        if (i < block.Length && char.IsLetter(block[i]))
        {
            result.Issues.Add(new ParseIssue(IssueSeverity.Error,
                $"{where}: a sorszámot szóköznek vagy elválasztónak kell követnie, nem betűnek. Az ének kimaradt."));
            return;
        }

        int number = int.Parse(block.AsSpan(0, i), CultureInfo.InvariantCulture);
        string body = block[i..].TrimStart(' ', '\t', '\n', '.', ':', ')');

        var verses = new List<Verse>();
        string[] rawVerses = body.Split(sep.Verse);

        for (int v = 0; v < rawVerses.Length; v++)
        {
            var lines = rawVerses[v].Split(sep.Line)
                                    .Select(CleanLine)
                                    .Where(l => l.Length > 0)
                                    .ToList();
            if (lines.Count == 0)
            {
                // Az elején/végén álló üres részt csendben eldobjuk, a közbülsőről figyelmeztetünk.
                if (v > 0 && v < rawVerses.Length - 1)
                    result.Issues.Add(new ParseIssue(IssueSeverity.Warning,
                        $"{number}. ének: üres versszak (a(z) {v + 1}. pozícióban) kimaradt."));
                continue;
            }
            verses.Add(new Verse(lines));
        }

        if (verses.Count == 0)
        {
            result.Issues.Add(new ParseIssue(IssueSeverity.Error, $"{number}. ének: nincs szövege, kimaradt."));
            return;
        }

        result.Hymns.Add(new Hymn(number, verses));
    }

    private static string CleanLine(string s) => Regex.Replace(s, @"[ \t]+", " ").Trim();

    private static string Snippet(string s)
    {
        s = Regex.Replace(s, @"\s+", " ");
        return s.Length <= 30 ? s : s[..30] + "…";
    }
}
