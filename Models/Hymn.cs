namespace HymnProjector.Models;

/// <summary>Egy versszak: nem üres sorok listája.</summary>
public sealed class Verse
{
    public Verse(IReadOnlyList<string> lines) => Lines = lines;

    public IReadOnlyList<string> Lines { get; }

    /// <summary>A versszak szövege, a sorok között újsorral.</summary>
    public string Text => string.Join("\n", Lines);
}

/// <summary>Egy ének sorszámmal és versszakokra bontott szöveggel.</summary>
public sealed class Hymn
{
    public Hymn(int number, IReadOnlyList<Verse> verses)
    {
        Number = number;
        Verses = verses;
    }

    public int Number { get; }
    public IReadOnlyList<Verse> Verses { get; }

    /// <summary>Felirat az énekek listájához.</summary>
    public string ListLabel
    {
        get
        {
            string first = Verses.Count > 0 && Verses[0].Lines.Count > 0 ? Verses[0].Lines[0] : "";
            if (first.Length > 45) first = first[..45] + "…";
            return $"{Number}.  {first}";
        }
    }
}
