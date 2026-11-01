using HymnProjector.Models;

namespace HymnProjector.Services;

/// <summary>
/// A kezelőablak és a vetítőablak közös állapota: melyik énekek vannak betöltve,
/// melyik ének és versszak az aktuális, valamint a megjelenési beállítások.
/// </summary>
public sealed class PresentationSession
{
    public const double MinFontSizeLimit = 20;
    public const double MaxFontSizeLimit = 600;

    public event Action? Changed;
    public event Action? AppearanceChanged;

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

    public bool NextVerse() => CanNextVerse && GoToVerse(VerseIndex + 1);
    public bool PrevVerse() => CanPrevVerse && GoToVerse(VerseIndex - 1);
    public bool GoToLastVerse() => GoToVerse(int.MaxValue);

    public bool NextHymn()
    {
        int idx = IndexOfCurrent();
        if (idx + 1 >= Hymns.Count) return false;
        SelectHymn(Hymns[idx + 1]);
        return true;
    }

    public bool PrevHymn()
    {
        int idx = IndexOfCurrent();
        if (idx <= 0) return false;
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
