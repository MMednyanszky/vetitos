using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace HymnProjector.Services;

/// <summary>A program témájának (sötét/világos/rendszer szerinti) beállítása.</summary>
public static class ThemeService
{
    public static void Apply(string? theme)
    {
        try
        {
            Application.Current.ThemeMode = theme switch
            {
                "Light" => ThemeMode.Light,
                "System" => ThemeMode.System,
                _ => ThemeMode.Dark
            };
        }
        catch
        {
            // Ha a téma nem alkalmazható, a klasszikus megjelenés marad.
        }

        ApplyPalette(IsDark(theme));
    }

    /// <summary>
    /// A kezelőfelület saját színei (kártyák, akcentszín, halvány szöveg). Az ablakok DynamicResource-szal
    /// használják őket, ezért témaváltáskor azonnal frissülnek.
    /// </summary>
    private static void ApplyPalette(bool dark)
    {
        try
        {
            ResourceDictionary res = Application.Current.Resources;
            res["CardBrush"] = Solid(dark ? "#2B2B30" : "#FFFFFF");
            res["CardBorderBrush"] = Solid(dark ? "#3C3C43" : "#E1E1E6");
            res["MutedTextBrush"] = Solid(dark ? "#A8A8B3" : "#5B6068");
            res["AccentBrush"] = Solid(dark ? "#3B82F6" : "#0F62FE");
            res["DangerBrush"] = Solid("#C62828");
        }
        catch
        {
            // A kezelőfelület ilyenkor az alapértelmezett színeket használja.
        }
    }

    private static SolidColorBrush Solid(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    /// <summary>Igaz, ha a kiválasztott téma sötét (a „rendszer szerinti" a Windows beállítását követi).</summary>
    public static bool IsDark(string? theme) => theme switch
    {
        "Light" => false,
        "System" => SystemUsesDarkTheme(),
        _ => true
    };

    private static bool SystemUsesDarkTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return false;
        }
    }
}
