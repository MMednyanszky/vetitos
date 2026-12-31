using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using HymnProjector.Models;

namespace HymnProjector.Services;

public sealed record LoadedPlaylist(List<PlaylistItem> Items, string? HymnFile, List<string> Warnings);

/// <summary>Az énekrendfájl szerkezete (JSON).</summary>
public sealed class PlaylistFileModel
{
    public int Version { get; set; } = 1;
    public string? HymnFile { get; set; }
    public List<PlaylistItem>? Items { get; set; }
}

/// <summary>
/// Énekrend mentése és betöltése. A fájlútvonalakat az énekrendfájlhoz képest relatívan menti
/// (ha lehetséges), így a mappa/pendrájv együtt vihető.
/// </summary>
public static class PlaylistService
{
    public const string Extension = ".enekrend";
    private const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // az ékezetek olvashatók maradnak
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void Save(string path, IReadOnlyList<PlaylistItem> items, string? hymnFile)
    {
        try
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
            var model = new PlaylistFileModel
            {
                Version = CurrentVersion,
                HymnFile = Rel(dir, hymnFile),
                Items = items.Select(i => new PlaylistItem
                {
                    Kind = i.Kind,
                    Number = i.Kind == PlaylistItemKind.Hymn ? i.Number : null,
                    Pairing = i.Kind != PlaylistItemKind.Hymn ? PairingMode.None
                            : i.Pairing == PairingMode.Hymn && i.PairNumber == null ? PairingMode.None
                            : i.Pairing,
                    PairNumber = i.Kind == PlaylistItemKind.Hymn && i.Pairing == PairingMode.Hymn ? i.PairNumber : null,
                    PairVerse = i.Kind == PlaylistItemKind.Hymn && i.Pairing != PairingMode.None
                                && !(i.Pairing == PairingMode.Hymn && i.PairNumber == null) ? i.PairVerse : null,
                    FilePath = i.Kind == PlaylistItemKind.Hymn ? null : Rel(dir, i.FilePath)
                }).ToList()
            };

            string json = JsonSerializer.Serialize(model, Options);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        catch (UnauthorizedAccessException)
        {
            throw new HymnFormatException("Az énekrend nem menthető: nincs írási jogosultság ezen a helyen.");
        }
        catch (IOException ex)
        {
            throw new HymnFormatException("Az énekrend nem menthető: " + ex.Message);
        }
    }

    public static LoadedPlaylist Load(string path)
    {
        string text;
        try
        {
            if (!File.Exists(path))
                throw new HymnFormatException("Az énekrend fájl nem található: " + path);
            text = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (UnauthorizedAccessException)
        {
            throw new HymnFormatException("Az énekrend fájlhoz nincs hozzáférési jogosultság.");
        }
        catch (IOException ex)
        {
            throw new HymnFormatException("Az énekrend fájl nem olvasható: " + ex.Message);
        }

        PlaylistFileModel? model;
        try
        {
            model = JsonSerializer.Deserialize<PlaylistFileModel>(text, Options);
        }
        catch (JsonException)
        {
            throw new HymnFormatException("Az énekrend fájl sérült, vagy nem énekrend formátumú.");
        }

        if (model?.Items == null)
            throw new HymnFormatException("Az énekrend fájlban nincs elemlista.");
        if (model.Version > CurrentVersion)
            throw new HymnFormatException("Az énekrend újabb programverzióval készült, ez a program nem tudja megnyitni.");

        string dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        var items = new List<PlaylistItem>();
        var warnings = new List<string>();

        for (int i = 0; i < model.Items.Count; i++)
        {
            PlaylistItem? it = model.Items[i];
            int pos = i + 1;
            if (it == null) { warnings.Add($"{pos}. elem: üres, kimaradt."); continue; }

            if (it.Kind == PlaylistItemKind.Hymn)
            {
                if (it.Number is null or < 0 or > 9999)
                {
                    warnings.Add($"{pos}. elem: érvénytelen éneksorszám, kimaradt.");
                    continue;
                }
                PlaylistItem hymnItem = PlaylistItem.ForHymn(it.Number.Value);
                if (it.Pairing == PairingMode.NextVerse)
                {
                    hymnItem.Pairing = PairingMode.NextVerse;
                }
                else if (it.Pairing == PairingMode.Hymn)
                {
                    if (it.PairNumber is >= 0 and <= 9999)
                    {
                        hymnItem.Pairing = PairingMode.Hymn;
                        hymnItem.PairNumber = it.PairNumber;
                    }
                    else
                    {
                        warnings.Add($"{pos}. elem: érvénytelen páros énekszám, a párosítás kimaradt.");
                    }
                }
                if (hymnItem.Pairing != PairingMode.None && it.PairVerse != null)
                {
                    if (it.PairVerse is >= 1 and <= 999) hymnItem.PairVerse = it.PairVerse;
                    else warnings.Add($"{pos}. elem: érvénytelen páros versszak, az automatikus versszak lesz használatban.");
                }
                items.Add(hymnItem);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(it.FilePath))
                {
                    warnings.Add($"{pos}. elem: hiányzik a fájl útvonala, kimaradt.");
                    continue;
                }
                items.Add(PlaylistItem.ForMedia(it.Kind, Abs(dir, it.FilePath)!));
            }
        }

        return new LoadedPlaylist(items, Abs(dir, model.HymnFile), warnings);
    }

    private static string? Rel(string dir, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        try { return Path.GetRelativePath(dir, path); }   // más meghajtón az abszolút útvonalat adja vissza
        catch { return path; }
    }

    private static string? Abs(string dir, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        try { return Path.GetFullPath(path, dir); }
        catch { return path; }
    }
}
