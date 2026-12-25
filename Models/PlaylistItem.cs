using System.IO;

namespace HymnProjector.Models;

public enum PlaylistItemKind { Hymn, Image, Video }

/// <summary>Egy énekrendi elem: ének (sorszámmal), kép vagy videó (fájlútvonallal).</summary>
public sealed class PlaylistItem
{
    public PlaylistItemKind Kind { get; set; }
    public int? Number { get; set; }        // csak énekhez
    public string? FilePath { get; set; }   // csak képhez/videóhoz

    public static PlaylistItem ForHymn(int number) => new() { Kind = PlaylistItemKind.Hymn, Number = number };
    public static PlaylistItem ForMedia(PlaylistItemKind kind, string path) => new() { Kind = kind, FilePath = path };

    private string FileName => System.IO.Path.GetFileName(FilePath ?? "");

    /// <summary>Rövid, emberi felirat a listákhoz.</summary>
    public string Describe() => Kind switch
    {
        PlaylistItemKind.Hymn => $"{Number}. ének",
        PlaylistItemKind.Image => "Kép: " + FileName,
        PlaylistItemKind.Video => "Videó: " + FileName,
        _ => "?"
    };
}
