using HymnProjector.Models;

namespace HymnProjector.Services;

/// <summary>
/// A kezelőablak és a vetítőablak közös állapota: betöltött énekek, aktuális ének és versszak,
/// megjelenési beállítások. Mindkét ablak ezt figyeli, így mindig szinkronban vannak.
/// </summary>
public sealed class PresentationSession
{
    public const double MinFontSizeLimit = 20;
    public const double MaxFontSizeLimit = 600;

    public event Action? Changed;
    public event Action? AppearanceChanged;
    /// <summary>Rövid tájékoztatás (pl. „ez az utolsó versszak"), ha a lépés nem hajtható végre. Nem hiba.</summary>
    public event Action<string>? Notice;

    public IReadOnlyList<Hymn> Hymns { get; private set; } = Array.Empty<Hymn>();
    public Hymn? CurrentHymn { get; private set; }
    public int VerseIndex { get; private set; }

    public string FontFamilyName { get; private set; } = "Segoe UI";
    public double MaxFontSize { get; private set; } = 160;

    public string CurrentVerseText => CurrentHymn?.Verses[VerseIndex].Text ?? "";

    public string StatusText => CurrentHymn == null
        ? "Nincs kiválasztott ének"
        : $"{CurrentHymn.Number}. ének – {VerseIndex + 1}/{CurrentHymn.Verses.Count}. versszak";

    public bool CanNextVerse => CurrentHymn != null && VerseIndex < CurrentHymn.Verses.Count - 1;
    public bool CanPrevVerse => CurrentHymn != null && VerseIndex > 0;

    /// <summary>Jelzés az ének elejéről/végéről; üres, ha az ének közepén járunk.</summary>
    public string PositionText
    {
        get
        {
            if (CurrentHymn == null) return "";
            int count = CurrentHymn.Verses.Count;
            if (count == 1) return "Egyversszakos ének – ez egyszerre az eleje és a vége.";
            if (VerseIndex == 0) return "Az ének eleje – ez az első versszak.";
            if (VerseIndex == count - 1) return "Az ének vége – ez az utolsó versszak.";
            return "";
        }
    }

    public void SetHymns(IReadOnlyList<Hymn> hymns)
    {
        Hymns = hymns;
        CurrentHymn = null;
        VerseIndex = 0;
        Changed?.Invoke();
    }

    public void SelectHymn(Hymn? hymn)
    {
        CurrentHymn = hymn;
        VerseIndex = 0;
        Changed?.Invoke();
    }

    public bool GoToVerse(int index)
    {
        if (CurrentHymn == null) return false;
        index = Math.Clamp(index, 0, CurrentHymn.Verses.Count - 1);
        if (index == VerseIndex) return false;
        VerseIndex = index;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Következő versszak. A végén nem hiba: értesítést küld, és nem változtat semmit.</summary>
    public bool NextVerse()
    {
        if (CurrentHymn == null) { Notice?.Invoke("Nincs kiválasztott ének."); return false; }
        if (!CanNextVerse) { Notice?.Invoke("Ez az ének utolsó versszaka, nincs több versszak."); return false; }
        return GoToVerse(VerseIndex + 1);
    }

    /// <summary>Előző versszak. Az elején nem hiba: értesítést küld, és nem változtat semmit.</summary>
    public bool PrevVerse()
    {
        if (CurrentHymn == null) { Notice?.Invoke("Nincs kiválasztott ének."); return false; }
        if (!CanPrevVerse) { Notice?.Invoke("Ez az ének első versszaka, nincs előző versszak."); return false; }
        return GoToVerse(VerseIndex - 1);
    }

    public bool GoToLastVerse() => GoToVerse(int.MaxValue);

    public bool NextHymn()
    {
        int idx = IndexOfCurrent();
        if (idx + 1 >= Hymns.Count) { Notice?.Invoke("Ez az utolsó ének a listában."); return false; }
        SelectHymn(Hymns[idx + 1]);
        return true;
    }

    public bool PrevHymn()
    {
        int idx = IndexOfCurrent();
        if (idx <= 0) { Notice?.Invoke("Ez az első ének a listában."); return false; }
        SelectHymn(Hymns[idx - 1]);
        return true;
    }

    private int IndexOfCurrent()
    {
        for (int i = 0; i < Hymns.Count; i++)
            if (ReferenceEquals(Hymns[i], CurrentHymn)) return i;
        return -1;
    }

    public void SetAppearance(string fontFamily, double maxFontSize)
    {
        FontFamilyName = string.IsNullOrWhiteSpace(fontFamily) ? "Segoe UI" : fontFamily;
        MaxFontSize = Math.Clamp(maxFontSize, MinFontSizeLimit, MaxFontSizeLimit);
        AppearanceChanged?.Invoke();
    }
}
