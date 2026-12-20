using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace HymnProjector.Services;

/// <summary>An entry of the language list in the settings.</summary>
public sealed record LanguageOption(string Code, string Name);

/// <summary>
/// Localization. Built-in languages: English (en) and Hungarian (hu).
/// More languages can be added without recompiling: put a JSON file named "&lt;code&gt;.json"
/// (e.g. de.json) into the "lang" folder next to the exe. See lang\_template.json.
/// Missing keys fall back to English, then to the key itself, so the program never shows an empty label.
/// </summary>
public static class I18n
{
    public const string Auto = "Auto";

    private static Dictionary<string, string> _current = Strings.En;
    private static readonly Dictionary<string, string> _fallback = Strings.En;

    /// <summary>Two-letter (or longer) code of the language in use, e.g. "en", "hu".</summary>
    public static string Code { get; private set; } = "en";

    /// <summary>Selects the language. <paramref name="setting"/> is "Auto" (OS language) or a language code.</summary>
    public static void Init(string? setting)
    {
        string code = string.IsNullOrWhiteSpace(setting) || setting.Equals(Auto, StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            : setting.Trim();
        code = code.ToLowerInvariant();

        Dictionary<string, string>? dict = LoadExternal(code);
        if (dict == null)
        {
            dict = code switch
            {
                "hu" => Strings.Hu,
                _ => Strings.En
            };
            if (!ReferenceEquals(dict, Strings.Hu)) code = "en";
        }
        _current = dict;
        Code = code;
    }

    /// <summary>Text for a key.</summary>
    public static string T(string key)
    {
        if (_current.TryGetValue(key, out string? s) && !string.IsNullOrEmpty(s)) return s;
        if (_fallback.TryGetValue(key, out s)) return s;
        return key;
    }

    /// <summary>Text for a key, with the {0}, {1}... placeholders filled in.</summary>
    public static string F(string key, params object?[] args)
    {
        string format = T(key);
        try { return string.Format(CultureInfo.CurrentCulture, format, args); }
        catch (FormatException) { return format; }   // a broken translation must not crash the program
    }

    /// <summary>The languages the user can choose from: Automatic, built-in ones, and the files in the lang folder.</summary>
    public static List<LanguageOption> AvailableLanguages()
    {
        var list = new List<LanguageOption>
        {
            new(Auto, T("LangAuto")),
            new("en", "English"),
            new("hu", "Magyar")
        };
        try
        {
            string dir = LangDir;
            if (Directory.Exists(dir))
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*.json").OrderBy(f => f))
                {
                    string code = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    if (code.StartsWith('_') || list.Any(l => l.Code == code && code is "en" or "hu")) continue;
                    var dict = ReadFile(file);
                    if (dict == null) continue;
                    string name = dict.TryGetValue("_name", out string? n) && !string.IsNullOrWhiteSpace(n) ? n : code;
                    list.RemoveAll(l => l.Code == code);
                    list.Add(new LanguageOption(code, name));
                }
            }
        }
        catch { /* the lang folder is optional */ }
        return list;
    }

    private static string LangDir => Path.Combine(AppContext.BaseDirectory, "lang");

    private static Dictionary<string, string>? LoadExternal(string code)
    {
        try
        {
            if (code.Length == 0 || code.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string file = Path.Combine(LangDir, code + ".json");
            return File.Exists(file) ? ReadFile(file) : null;
        }
        catch { return null; }
    }

    private static Dictionary<string, string>? ReadFile(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file, Encoding.UTF8));
        }
        catch { return null; }   // a broken language file is ignored
    }
}
