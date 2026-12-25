using System.Text;
using System.Text.Json;

namespace HymnProjector.Services;

public sealed class AppSettings
{
    // Az elválasztók escape-elt formában tárolódnak (pl. "\n").
    public string LineSeparator { get; set; } = SeparatorSet.Default.Line;
    public string VerseSeparator { get; set; } = SeparatorSet.Default.Verse;
    public string SongSeparator { get; set; } = SeparatorSet.Default.Song;

    public string FontFamilyName { get; set; } = "Segoe UI";
    public double MaxFontSize { get; set; } = 160;
    public bool StartFullScreen { get; set; }
    public string? LastFilePath { get; set; }
    public string? ProjectionDisplay { get; set; }
    public string? LastPlaylistPath { get; set; }
    public string TextColor { get; set; } = "#FFFFFF";
    public string BackgroundColor { get; set; } = "#000000";
    public string Theme { get; set; } = "Dark";   // "Dark", "Light" vagy "System"
    public bool AutoAdvance { get; set; } = true;
    public double VideoVolume { get; set; } = 100;   // 0–100

    public void Normalize()
    {
        if (string.IsNullOrEmpty(LineSeparator)) LineSeparator = SeparatorSet.Default.Line;
        if (string.IsNullOrEmpty(VerseSeparator)) VerseSeparator = SeparatorSet.Default.Verse;
        if (string.IsNullOrEmpty(SongSeparator)) SongSeparator = SeparatorSet.Default.Song;
        if (string.IsNullOrWhiteSpace(FontFamilyName)) FontFamilyName = "Segoe UI";
        MaxFontSize = Math.Clamp(MaxFontSize, PresentationSession.MinFontSizeLimit, PresentationSession.MaxFontSizeLimit);
        if (Theme is not ("Dark" or "Light" or "System")) Theme = "Dark";
        VideoVolume = double.IsNaN(VideoVolume) ? 100 : Math.Clamp(VideoVolume, 0, 100);
        if (!ColorHelper.TryParse(TextColor, out _)) TextColor = "#FFFFFF";
        if (!ColorHelper.TryParse(BackgroundColor, out _)) BackgroundColor = "#000000";
    }
}

/// <summary>Beállítások mentése: %AppData%\EnekVetito\settings.json. Hiba esetén alapértékek.</summary>
public static class SettingsService
{
    private static string FilePath
    {
        get
        {
            string exeDir = AppContext.BaseDirectory;
            string portableSettings = Path.Combine(exeDir, "settings.json");
            bool portable = File.Exists(Path.Combine(exeDir, "portable.txt")) || File.Exists(portableSettings);
            return portable
                ? portableSettings
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                               "EnekVetito", "settings.json");
        }
    }
    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (s != null) { s.Normalize(); return s; }
            }
        }
        catch { /* sérült beállításfájl: alapértékekkel indulunk */ }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath,
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }),
                Encoding.UTF8);
        }
        catch { /* a mentés hibája nem kritikus */ }
    }
}