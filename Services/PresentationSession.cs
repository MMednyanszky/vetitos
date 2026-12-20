using System.IO;
using HymnProjector.Models;
using System.Windows.Media;

namespace HymnProjector.Services;

public enum ContentType { None, Verse, Image, Video }
public enum MediaCommand { Play, Pause, Restart }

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

    public ContentType CurrentContent => CurrentHymn != null ? ContentType.Verse : _media;

    public string CurrentVerseText => CurrentHymn?.Verses[VerseIndex].Text ?? "";

    public string StatusText
    {
        get
        {
            string file = Path.GetFileName(CurrentMediaPath ?? "");
            Hymn? h = CurrentHymn;
            if (h != null) return I18n.F("StatusHymn", h.Number, VerseIndex + 1, h.Verses.Count);
            if (_media == ContentType.Image) return I18n.T("ImagePrefix") + file;
            if (_media == ContentType.Video) return I18n.T("VideoPrefix") + file;
            return PlaylistIndex >= 0 ? I18n.T("StatusItemNotShown") : I18n.T("NoHymnSelected");
        }
    }

    public string PlaylistStatusText
    {
        get
        {
            if (PlaylistIndex < 0 || PlaylistIndex >= _items.Count) return "";
            string next = HasNextItem
                ? I18n.F("PlNext", _items[PlaylistIndex + 1].Describe())
                : I18n.T("PlLast");
            return I18n.F("PlStatus", PlaylistIndex + 1, _items.Count, next);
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
            if (count == 1) return I18n.T("PosSingle");
            if (VerseIndex == 0) return I18n.T("PosStart");
            if (VerseIndex == count - 1) return I18n.T("PosEnd");
            return "";
        }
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
        if (CurrentContent == ContentType.None && PlaylistIndex < 0) return I18n.T("NoItemSelected");
        if (PlaylistIndex >= 0 && !HasNextItem) return I18n.T("EndOfPlaylist");
        if (CurrentHymn != null)
            return PlaylistIndex >= 0
                ? I18n.T("LastVerseWithPl")
                : I18n.T("LastVerse");
        return I18n.T("NextItemHint");
    }

    private string NoPrevMessage()
    {
        if (CurrentContent == ContentType.None && PlaylistIndex < 0) return I18n.T("NoItemSelected");
        if (PlaylistIndex >= 0 && !HasPrevItem) return I18n.T("FirstItemNoPrev");
        if (CurrentHymn != null)
            return PlaylistIndex >= 0
                ? I18n.T("FirstVerseWithPl")
                : I18n.T("FirstVerse");
        return I18n.T("PrevItemHint");
    }

    public bool GoToLastVerse() => GoToVerse(int.MaxValue);

    public bool NextHymn()
    {
        int idx = IndexOfCurrent();
        if (idx + 1 >= Hymns.Count) { Notice?.Invoke(I18n.T("LastHymnInList")); return false; }
        SelectHymn(Hymns[idx + 1]);
        return true;
    }

    public bool PrevHymn()
    {
        int idx = IndexOfCurrent();
        if (idx <= 0) { Notice?.Invoke(I18n.T("FirstHymnInList")); return false; }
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
                problem = I18n.F("HymnNotFoundInFile", item.Number);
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
                problem = I18n.F("FileNotFound", item.FilePath);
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
        if (_items.Count == 0) { Notice?.Invoke(I18n.T("PlaylistEmpty")); return false; }
        int target = PlaylistIndex + 1;   // -1-ből az első elemre lép
        if (target >= _items.Count) { Notice?.Invoke(I18n.T("LastPlaylistItem")); return false; }
        return PlayPlaylistItem(target);
    }

    public bool PrevItem()
    {
        if (_items.Count == 0) { Notice?.Invoke(I18n.T("PlaylistEmpty")); return false; }
        if (PlaylistIndex < 0) { Notice?.Invoke(I18n.T("PlaylistNotStarted")); return false; }
        if (PlaylistIndex == 0) { Notice?.Invoke(I18n.T("FirstPlaylistItem")); return false; }
        return PlayPlaylistItem(PlaylistIndex - 1);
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
    public void SetColors(Color text, Color background)
    {
        TextColor = text;
        BackgroundColor = background;
        AppearanceChanged?.Invoke();
    }
}
