using System.Windows;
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
