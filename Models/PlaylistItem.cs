using System.IO;
using System.Text.Json.Serialization;

namespace HymnProjector.Models;

public enum PlaylistItemKind { Hymn, Image, Video }

/// <summary>Páros vetítés típusa egy énekrendi éneknél.</summary>
public enum PairingMode
{
    None,        // egy szöveg
    NextVerse,   // az aktuális versszak mellett a következő versszak is
    Hymn         // egy másik ének azonos sorszámú versszaka is
}

/// <summary>Egy énekrendi elem: ének (sorszámmal), kép vagy videó (fájlútvonallal).</summary>
public sealed class PlaylistItem
{
    public PlaylistItemKind Kind { get; set; }
    public int? Number { get; set; }        // csak énekhez
    public string? FilePath { get; set; }   // csak képhez/videóhoz

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PairingMode Pairing { get; set; }   // csak énekhez
    public int? PairNumber { get; set; }       // csak Pairing == Hymn esetén
    public int? PairVerse { get; set; }        // a páros szöveg rögzített versszaka (1-től); null: automatikus

    public static PlaylistItem ForHymn(int number) => new() { Kind = PlaylistItemKind.Hymn, Number = number };
    public static PlaylistItem ForMedia(PlaylistItemKind kind, string path) => new() { Kind = kind, FilePath = path };

    private string PairSuffix => Pairing switch
    {
        PairingMode.NextVerse when PairVerse != null => $" (+ {PairVerse}. versszak)",
        PairingMode.NextVerse => " (+ köv. versszak)",
        PairingMode.Hymn when PairNumber != null && PairVerse != null => $" (+ {PairNumber}. ének, {PairVerse}. vsz.)",
        PairingMode.Hymn when PairNumber != null => $" (+ {PairNumber}. ének)",
        _ => ""
    };

    private string FileName => System.IO.Path.GetFileName(FilePath ?? "");

    /// <summary>Rövid, emberi felirat a listákhoz.</summary>
    public string Describe() => Kind switch
    {
        PlaylistItemKind.Hymn => $"{Number}. ének{PairSuffix}",
        PlaylistItemKind.Image => "Kép: " + FileName,
        PlaylistItemKind.Video => "Videó: " + FileName,
        _ => "?"
    };
}
