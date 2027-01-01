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

    public string? BackgroundImagePath { get; set; }
    public double BackgroundDim { get; set; } = 35;      // 0–90 %
    public double TextOffsetX { get; set; }              // a szélesség törtrésze, -0,5…0,5
    public double TextOffsetY { get; set; }              // a magasság törtrésze, -0,5…0,5
    public double TextOffset2X { get; set; }             // a másodlagos szöveg eltolása
    public double TextOffset2Y { get; set; }
    public bool MoveTogether { get; set; } = true;       // a páros szövegek együtt mozognak-e húzáskor
    public bool MorphEnabled { get; set; } = true;
    public double MorphMs { get; set; } = 450;           // 150–1200 ms

    public bool ObsEnabled { get; set; }                 // OBS böngészőforrás-kimenet (helyi webszerver)
    public int ObsPort { get; set; } = 8765;
    public bool DualEnabled { get; set; }
    public string SecondaryColor { get; set; } = "#FFE600";
    public double SecondaryScale { get; set; } = 70;     // az elsődleges méretének %-a, 30–100

    public void Normalize()
    {
        if (string.IsNullOrEmpty(LineSeparator)) LineSeparator = SeparatorSet.Default.Line;
        if (string.IsNullOrEmpty(VerseSeparator)) VerseSeparator = SeparatorSet.Default.Verse;
        if (string.IsNullOrEmpty(SongSeparator)) SongSeparator = SeparatorSet.Default.Song;
        if (string.IsNullOrWhiteSpace(FontFamilyName)) FontFamilyName = "Segoe UI";
        MaxFontSize = Math.Clamp(MaxFontSize, PresentationSession.MinFontSizeLimit, PresentationSession.MaxFontSizeLimit);
        if (Theme is not ("Dark" or "Light" or "System")) Theme = "Dark";
        VideoVolume = double.IsNaN(VideoVolume) ? 100 : Math.Clamp(VideoVolume, 0, 100);
        BackgroundDim = double.IsNaN(BackgroundDim) ? 35 : Math.Clamp(BackgroundDim, 0, 90);
        TextOffsetX = double.IsNaN(TextOffsetX) ? 0 : Math.Clamp(TextOffsetX, -0.5, 0.5);
        TextOffsetY = double.IsNaN(TextOffsetY) ? 0 : Math.Clamp(TextOffsetY, -0.5, 0.5);
        TextOffset2X = double.IsNaN(TextOffset2X) ? 0 : Math.Clamp(TextOffset2X, -0.5, 0.5);
        TextOffset2Y = double.IsNaN(TextOffset2Y) ? 0 : Math.Clamp(TextOffset2Y, -0.5, 0.5);
        MorphMs = double.IsNaN(MorphMs) ? 450 : Math.Clamp(MorphMs, 150, 1200);
        if (ObsPort is < 1024 or > 65535) ObsPort = 8765;
        SecondaryScale = double.IsNaN(SecondaryScale) ? 70 : Math.Clamp(SecondaryScale, 30, 100);
        if (!ColorHelper.TryParse(SecondaryColor, out _)) SecondaryColor = "#FFE600";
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
