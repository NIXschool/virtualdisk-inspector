using System.Globalization;

namespace VirtualDiskInspector.Core.Localization;

/// <summary>
/// Minimal localisation: all UI texts live in <see cref="Strings"/> as one row per key with the
/// translations in <see cref="Languages"/> order. The language is chosen once at start-up.
/// </summary>
public static class Loc
{
    /// <summary>Supported languages (ISO 639-1) – column order of <see cref="Strings.Table"/>.</summary>
    public static readonly string[] Languages = ["en", "de", "fr", "es", "it", "el"];

    /// <summary>Native language names for the language menu.</summary>
    public static readonly string[] NativeNames = ["English", "Deutsch", "Français", "Español", "Italiano", "Ελληνικά"];

    private static int _index;

    public static string Language => Languages[_index];

    /// <summary>
    /// Selects the language: explicit code if supported, otherwise the Windows UI language, otherwise English.
    /// Also sets the thread cultures so numbers and dates are formatted accordingly.
    /// </summary>
    public static void Init(string? code)
    {
        var system = CultureInfo.CurrentUICulture;
        var wanted = string.IsNullOrWhiteSpace(code) ? system.TwoLetterISOLanguageName : code.Trim().ToLowerInvariant();
        _index = Math.Max(0, Array.IndexOf(Languages, wanted));

        // Keep the user's regional format when it matches the language (e.g. de-AT), else use the language default.
        var culture = CultureInfo.CurrentCulture.TwoLetterISOLanguageName == Language
            ? CultureInfo.CurrentCulture
            : CultureInfo.GetCultureInfo(Language == "en" ? "en-GB" : Language);
        var uiCulture = CultureInfo.GetCultureInfo(Language);
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = uiCulture;
    }

    /// <summary>Resolves a language setting (null = Windows language) to a supported code.</summary>
    public static string Resolve(string? code)
    {
        var wanted = string.IsNullOrWhiteSpace(code) ? CultureInfo.InstalledUICulture.TwoLetterISOLanguageName : code.Trim().ToLowerInvariant();
        return Array.IndexOf(Languages, wanted) >= 0 ? wanted : "en";
    }

    /// <summary>Text in a specific language (used to ask about a restart in the newly chosen language).</summary>
    public static string TIn(string language, string key)
    {
        var i = Math.Max(0, Array.IndexOf(Languages, language));
        return Strings.Table.TryGetValue(key, out var row) ? (i < row.Length && row[i].Length > 0 ? row[i] : row[0]) : key;
    }

    /// <summary>Translated text for <paramref name="key"/> (falls back to English, then to the key itself).</summary>
    public static string T(string key)
    {
        if (!Strings.Table.TryGetValue(key, out var row))
        {
            return key;
        }

        var text = _index < row.Length ? row[_index] : null;
        return string.IsNullOrEmpty(text) ? row[0] : text;
    }

    /// <summary>Translated, formatted text (<c>{0}</c>, <c>{1}</c>, ... placeholders, culture-aware).</summary>
    public static string T(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);
}
