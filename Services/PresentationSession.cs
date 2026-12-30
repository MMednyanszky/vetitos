using System.IO;
using HymnProjector.Models;
using System.Windows.Media;

namespace HymnProjector.Services;

public enum ContentType { None, Verse, Image, Video }
public enum MediaCommand { Play, Pause, Restart }

/// <summary>Rövid felirat és szöveg a kezelőablak előnézetéhez.</summary>
public sealed record PreviewInfo(string Label, string Text);

/// <summary>
/// A kezelőablak és a vetítőablak közös állapota: énekek, énekrend, az aktuális tartalom
/// (versszak, kép vagy videó) és a megjelenési beállítások.
/// </summary>
public sealed class PresentationSession
{
    public const double MinFontSizeLimit = 20;
    public const double MaxFontSizeLimit = 600;

    public event Action? Changed;
    public event Action? AppearanceChanged;
    public event Action? PlaylistChanged;
    public event Action<string>? Notice;
    public event Action<MediaCommand>? MediaCommandRequested;
    /// <summary>A videó hangerejének vagy némításának változása (csak a hangot érinti).</summary>
    public event Action? AudioChanged;

    private readonly List<PlaylistItem> _items = new();
    private ContentType _media = ContentType.None;

    public IReadOnlyList<Hymn> Hymns { get; private set; } = Array.Empty<Hymn>();
    public Hymn? CurrentHymn { get; private set; }
    public int VerseIndex { get; private set; }

    /// <summary>A kép/videó útvonala, ha éppen ilyen tartalom van a vetítőn.</summary>
    public string? CurrentMediaPath { get; private set; }

    /// <summary>Növekszik, valahányszor új tartalom kerül a vetítőre (versszakváltáskor nem).</summary>
    public int ContentVersion { get; private set; }

    public IReadOnlyList<PlaylistItem> PlaylistItems => _items;
    /// <summary>A vetített énekrendi elem sorszáma (0-tól), vagy -1, ha nem az énekrendből vetítünk.</summary>
    public int PlaylistIndex { get; private set; } = -1;
    public bool AutoAdvance { get; private set; } = true;

    public string FontFamilyName { get; private set; } = "Segoe UI";
    public double MaxFontSize { get; private set; } = 160;
    public Color TextColor { get; private set; } = Colors.White;
    public Color BackgroundColor { get; private set; } = Colors.Black;

    /// <summary>Háttérkép az énekszövegek mögött (null: nincs) és annak elsötétítése 0–0,9.</summary>
    public ImageSource? BackgroundImage { get; private set; }
    public double BackgroundDim { get; private set; } = 0.35;

    /// <summary>A szöveg elmozdítása a vetítés szélességének/magasságának törtrészében (-0,5…0,5).</summary>
    public double TextOffsetX { get; private set; }
    public double TextOffsetY { get; private set; }

    /// <summary>Páros vetítés: be van-e kapcsolva (csak énekrendi énekeknél érvényesül), és a másodlagos szöveg stílusa.</summary>
    public bool DualEnabled { get; private set; }
    public Color SecondaryColor { get; private set; } = Color.FromRgb(0xFF, 0xE6, 0x00);
    public double SecondaryScale { get; private set; } = 0.7;

    /// <summary>Igaz, ha a vetítőablakra fekete réteg került (a mögötte lévő tartalom közben változhat).</summary>
    public bool IsBlackout { get; private set; }

    /// <summary>Videó hangereje 0 és 1 között.</summary>
    public double Volume { get; private set; } = 1.0;
    public bool IsMuted { get; private set; }

    public ContentType CurrentContent => CurrentHymn != null ? ContentType.Verse : _media;

    public string CurrentVerseText => CurrentHymn?.Verses[VerseIndex].Text ?? "";

    /// <summary>
    /// A másodlagos szöveg a páros vetítéshez. Üres, ha a páros vetítés ki van kapcsolva, ha az ének nem az
    /// énekrendből fut, vagy ha nincs párja az aktuális versszakhoz (pl. a páros ének rövidebb).
    /// </summary>
    public string CurrentSecondaryText
    {
        get
        {
            if (!DualEnabled || CurrentHymn == null || PlaylistIndex < 0 || PlaylistIndex >= _items.Count) return "";

            PlaylistItem item = _items[PlaylistIndex];
            if (item.Kind != PlaylistItemKind.Hymn) return "";

            switch (item.Pairing)
            {
                case PairingMode.NextVerse:
                    return VerseIndex + 1 < CurrentHymn.Verses.Count ? CurrentHymn.Verses[VerseIndex + 1].Text : "";

                case PairingMode.Hymn:
                    Hymn? pair = Hymns.FirstOrDefault(h => h.Number == item.PairNumber);
                    return pair != null && VerseIndex < pair.Verses.Count ? pair.Verses[VerseIndex].Text : "";

                default:
                    return "";
            }
        }
    }

    public string StatusText
    {
        get
        {
            string file = Path.GetFileName(CurrentMediaPath ?? "");
            Hymn? h = CurrentHymn;
            if (h != null) return $"{h.Number}. ének – {VerseIndex + 1}/{h.Verses.Count}. versszak";
            if (_media == ContentType.Image) return "Kép: " + file;
            if (_media == ContentType.Video) return "Videó: " + file;
            return PlaylistIndex >= 0 ? "Az énekrend aktuális eleme nem jeleníthető meg" : "Nincs kiválasztott ének";
        }
    }

    public string PlaylistStatusText
    {
        get
        {
            if (PlaylistIndex < 0 || PlaylistIndex >= _items.Count) return "";
            string next = HasNextItem
                ? " – következő: " + _items[PlaylistIndex + 1].Describe()
                : " – ez az énekrend utolsó eleme";
            return $"Énekrend: {PlaylistIndex + 1}/{_items.Count}. elem{next}";
        }
    }

    private bool HasNextItem => PlaylistIndex >= 0 && PlaylistIndex < _items.Count - 1;
    private bool HasPrevItem => PlaylistIndex > 0;

    public bool CanNextVerse =>
        (CurrentHymn != null && VerseIndex < CurrentHymn.Verses.Count - 1) || (AutoAdvance && HasNextItem);

    public bool CanPrevVerse =>
        (CurrentHymn != null && VerseIndex > 0) || (AutoAdvance && HasPrevItem);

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

    // ---------- Előnézet ----------

    /// <summary>Az éppen vetített tartalom rövid leírása.</summary>
    public PreviewInfo CurrentPreview
    {
        get
        {
            Hymn? h = CurrentHymn;
            if (h != null)
                return new PreviewInfo($"Most látszik: {VerseIndex + 1}. versszak", h.Verses[VerseIndex].Text);

            string file = Path.GetFileName(CurrentMediaPath ?? "");
            if (_media == ContentType.Image) return new PreviewInfo("Most látszik: kép", file);
            if (_media == ContentType.Video) return new PreviewInfo("Most látszik: videó", file);
            return new PreviewInfo("Most látszik", "(nincs kiválasztott tartalom)");
        }
    }

    /// <summary>Az, ami a „Következő versszak” lépésre kerülne a vetítőre.</summary>
    public PreviewInfo NextPreview
    {
        get
        {
            if (CurrentHymn != null && VerseIndex < CurrentHymn.Verses.Count - 1)
                return new PreviewInfo($"Következő: {VerseIndex + 2}. versszak", CurrentHymn.Verses[VerseIndex + 1].Text);

            if (AutoAdvance && HasNextItem) return DescribeNextItem(PlaylistIndex + 1);

            if (CurrentHymn == null && _media == ContentType.None) return new PreviewInfo("Következő", "");

            string text = PlaylistIndex >= 0 && HasNextItem
                ? "(itt a vége – a következő elemre a „Következő elem” gombbal léphet)"
                : PlaylistIndex >= 0 ? "(ez az énekrend utolsó eleme)"
                : CurrentHymn != null ? "(ez az ének utolsó versszaka)"
                : "(nincs több tartalom)";
            return new PreviewInfo("Következő", text);
        }
    }

    private PreviewInfo DescribeNextItem(int index)
    {
        PlaylistItem item = _items[index];
        const string label = "Következő elem";

        if (item.Kind == PlaylistItemKind.Hymn)
        {
            Hymn? hymn = Hymns.FirstOrDefault(x => x.Number == item.Number);
            return hymn == null
                ? new PreviewInfo(label, $"⚠ A(z) {item.Number}. ének nem található a betöltött énekfájlban.")
                : new PreviewInfo($"{label}: {hymn.Number}. ének – 1. versszak", hymn.Verses[0].Text);
        }

        bool exists = !string.IsNullOrEmpty(item.FilePath) && File.Exists(item.FilePath);
        return new PreviewInfo(label, exists ? item.Describe() : "⚠ A fájl nem található: " + item.Describe());
    }

    // ---------- Énekek ----------

    public void SetHymns(IReadOnlyList<Hymn> hymns)
    {
        Hymns = hymns;
        ClearContent();
        PlaylistIndex = -1;
        ContentVersion++;
        PlaylistChanged?.Invoke();   // a hiányzó énekek jelzése miatt
        Changed?.Invoke();
    }

    /// <summary>Ének kiválasztása a listából: kilép az énekrendből (az énekrend megmarad).</summary>
    public void SelectHymn(Hymn? hymn)
    {
        PlaylistIndex = -1;
        ClearContent();
        CurrentHymn = hymn;
        ContentVersion++;
        Changed?.Invoke();
    }

    private void ClearContent()
    {
        CurrentHymn = null;
        VerseIndex = 0;
        _media = ContentType.None;
        CurrentMediaPath = null;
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

    /// <summary>
    /// Következő versszak. Az ének végén, ha az automatikus továbblépés be van kapcsolva és van
    /// következő énekrendi elem, arra lép. Egyébként nem hiba: értesítést küld.
    /// </summary>
    public bool NextVerse()
    {
        if (CurrentHymn != null && VerseIndex < CurrentHymn.Verses.Count - 1) return GoToVerse(VerseIndex + 1);
        if (AutoAdvance && HasNextItem) return PlayPlaylistItem(PlaylistIndex + 1);
        Notice?.Invoke(NoNextMessage());
        return false;
    }

    public bool PrevVerse()
    {
        if (CurrentHymn != null && VerseIndex > 0) return GoToVerse(VerseIndex - 1);
        if (AutoAdvance && HasPrevItem) return PlayPlaylistItem(PlaylistIndex - 1, startAtEnd: true);
        Notice?.Invoke(NoPrevMessage());
        return false;
    }

    private string NoNextMessage()
    {
        if (CurrentContent == ContentType.None && PlaylistIndex < 0) return "Nincs kiválasztott elem.";
        if (PlaylistIndex >= 0 && !HasNextItem) return "Az énekrend végére értél, nincs több elem.";
        if (CurrentHymn != null)
            return PlaylistIndex >= 0
                ? "Az ének utolsó versszaka. A következő elemre a „Következő elem” gombbal léphet."
                : "Ez az ének utolsó versszaka, nincs több versszak.";
        return "A következő elemre a „Következő elem” gombbal léphet.";
    }

    private string NoPrevMessage()
    {
        if (CurrentContent == ContentType.None && PlaylistIndex < 0) return "Nincs kiválasztott elem.";
        if (PlaylistIndex >= 0 && !HasPrevItem) return "Ez az énekrend első eleme, nincs előző elem.";
        if (CurrentHymn != null)
            return PlaylistIndex >= 0
                ? "Az ének első versszaka. Az előző elemre az „Előző elem” gombbal léphet."
                : "Ez az ének első versszaka, nincs előző versszak.";
        return "Az előző elemre az „Előző elem” gombbal léphet.";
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

    // ---------- Énekrend ----------

    public void SetAutoAdvance(bool value)
    {
        AutoAdvance = value;
        Changed?.Invoke();
    }

    public void SetPlaylist(IEnumerable<PlaylistItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        PlaylistIndex = -1;
        PlaylistChanged?.Invoke();
        Changed?.Invoke();
    }

    public void AddToPlaylist(PlaylistItem item)
    {
        _items.Add(item);
        PlaylistChanged?.Invoke();
        Changed?.Invoke();
    }

    public void RemoveFromPlaylist(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        _items.RemoveAt(index);
        if (index < PlaylistIndex) PlaylistIndex--;
        else if (index == PlaylistIndex) PlaylistIndex = -1;   // a vetített tartalom megmarad, de nem énekrendi elem többé
        PlaylistChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Elem mozgatása felfelé (-1) vagy lefelé (+1). Visszaadja az elem új helyét.</summary>
    public int MoveInPlaylist(int index, int delta)
    {
        int target = index + delta;
        if (index < 0 || index >= _items.Count || target < 0 || target >= _items.Count) return index;

        (_items[index], _items[target]) = (_items[target], _items[index]);
        if (PlaylistIndex == index) PlaylistIndex = target;
        else if (PlaylistIndex == target) PlaylistIndex = index;

        PlaylistChanged?.Invoke();
        Changed?.Invoke();
        return target;
    }

    /// <summary>Az énekrend adott elemének vetítése. Hiányzó ének/fájl esetén üzenetet küld, nem hibázik.</summary>
    public bool PlayPlaylistItem(int index, bool startAtEnd = false)
    {
        if (index < 0 || index >= _items.Count) return false;

        PlaylistItem item = _items[index];
        PlaylistIndex = index;
        string? problem = null;
        ClearContent();

        if (item.Kind == PlaylistItemKind.Hymn)
        {
            Hymn? hymn = Hymns.FirstOrDefault(h => h.Number == item.Number);
            if (hymn == null)
            {
                problem = $"A(z) {item.Number}. ének nem található a betöltött énekfájlban.";
            }
            else
            {
                CurrentHymn = hymn;
                VerseIndex = startAtEnd ? hymn.Verses.Count - 1 : 0;
            }
        }
        else
        {
            if (string.IsNullOrEmpty(item.FilePath) || !File.Exists(item.FilePath))
            {
                problem = "A fájl nem található: " + item.FilePath;
            }
            else
            {
                _media = item.Kind == PlaylistItemKind.Image ? ContentType.Image : ContentType.Video;
                CurrentMediaPath = item.FilePath;
            }
        }

        ContentVersion++;
        Changed?.Invoke();
        if (problem != null) Notice?.Invoke(problem);
        return true;
    }

    public bool NextItem()
    {
        if (_items.Count == 0) { Notice?.Invoke("Az énekrend üres."); return false; }
        int target = PlaylistIndex + 1;   // -1-ből az első elemre lép
        if (target >= _items.Count) { Notice?.Invoke("Ez az énekrend utolsó eleme."); return false; }
        return PlayPlaylistItem(target);
    }

    public bool PrevItem()
    {
        if (_items.Count == 0) { Notice?.Invoke("Az énekrend üres."); return false; }
        if (PlaylistIndex < 0) { Notice?.Invoke("Az énekrend még nincs elindítva."); return false; }
        if (PlaylistIndex == 0) { Notice?.Invoke("Ez az énekrend első eleme."); return false; }
        return PlayPlaylistItem(PlaylistIndex - 1);
    }

    // ---------- Elsötétítés és hang ----------

    public void SetBlackout(bool on)
    {
        if (IsBlackout == on) return;
        IsBlackout = on;
        Changed?.Invoke();
    }

    public void ToggleBlackout() => SetBlackout(!IsBlackout);

    /// <summary>Videó hangereje 0 (néma) és 1 (teljes) között.</summary>
    public void SetVolume(double volume)
    {
        Volume = Math.Clamp(volume, 0, 1);
        AudioChanged?.Invoke();
    }

    public void SetMuted(bool muted)
    {
        IsMuted = muted;
        AudioChanged?.Invoke();
    }

    // ---------- Média, megjelenés, üzenetek ----------

    public void RequestMedia(MediaCommand command) => MediaCommandRequested?.Invoke(command);

    public void Report(string message) => Notice?.Invoke(message);

    public void SetAppearance(string fontFamily, double maxFontSize)
    {
        FontFamilyName = string.IsNullOrWhiteSpace(fontFamily) ? "Segoe UI" : fontFamily;
        MaxFontSize = Math.Clamp(maxFontSize, MinFontSizeLimit, MaxFontSizeLimit);
        AppearanceChanged?.Invoke();
    }
    public void SetBackground(ImageSource? image, double dim)
    {
        BackgroundImage = image;
        BackgroundDim = Math.Clamp(dim, 0, 0.9);
        AppearanceChanged?.Invoke();
    }

    public void SetTextOffset(double x, double y)
    {
        TextOffsetX = Math.Clamp(x, -0.5, 0.5);
        TextOffsetY = Math.Clamp(y, -0.5, 0.5);
        AppearanceChanged?.Invoke();
    }

    public void SetSecondaryStyle(Color color, double scale)
    {
        SecondaryColor = color;
        SecondaryScale = Math.Clamp(scale, 0.3, 1.0);
        AppearanceChanged?.Invoke();
    }

    public void SetDualEnabled(bool on)
    {
        DualEnabled = on;
        Changed?.Invoke();
    }

    /// <summary>Egy énekrendi ének párosításának módosítása (csak énekekhez van értelme).</summary>
    public void SetPairing(int index, PairingMode mode, int? number)
    {
        if (index < 0 || index >= _items.Count || _items[index].Kind != PlaylistItemKind.Hymn) return;
        _items[index].Pairing = mode;
        _items[index].PairNumber = mode == PairingMode.Hymn ? number : null;
        PlaylistChanged?.Invoke();
        Changed?.Invoke();
    }

    public void SetColors(Color text, Color background)
    {
        TextColor = text;
        BackgroundColor = background;
        AppearanceChanged?.Invoke();
    }
}
