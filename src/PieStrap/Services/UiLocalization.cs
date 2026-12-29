using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace PieStrap.Services;

public static class UiLocalization
{
    public sealed record LocalizedText(string Tr, string En);
    private static readonly IReadOnlyDictionary<string, LocalizedText> Strings = LoadStrings();
    private static readonly IReadOnlyDictionary<string, string> English = Strings.Values
        .GroupBy(x => x.Tr, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => group.First().En, StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, string> Turkish = Strings.Values
        .GroupBy(x => x.En, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => group.First().Tr, StringComparer.Ordinal);
    private static bool _english;

    public static bool IsEnglish => _english;

    /// <summary>Tarih, gün adı ve sayılar Windows'un değil uygulamanın diliyle yazılır.</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(_english ? "en-US" : "tr-TR");

    /// <summary>İlk profilin kayıtlı adı hep "Varsayılan"dır; ekranda seçili dilde görünür.</summary>
    public static string ProfileName(string name) => name == "Varsayılan" ? Translate(name) : name;

    public static void SetLanguage(string? language)
    {
        _english = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase);
        if (Application.Current is null) return;
        foreach (var (key, text) in Strings)
            Application.Current.Resources[key] = _english ? text.En : text.Tr;
    }

    public static string Translate(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        if (_english && English.TryGetValue(text, out var english)) return english;
        if (!_english && Turkish.TryGetValue(text, out var turkish)) return turkish;
        return text;
    }

    public static string TranslateKey(string key)
    {
        if (!Strings.TryGetValue(key, out var text)) return key;
        return _english ? text.En : text.Tr;
    }

    public static string FormatKey(string key, params object?[] values)
    {
        if (!Strings.TryGetValue(key, out var text)) return key;
        var template = _english ? text.En : text.Tr;
        return string.Format(Culture, template, values.Select(v => v is string s ? ProfileName(s) : v).ToArray());
    }

    public static string ResourceKey(string source) =>
        "UiText_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))[..12];

    private static IReadOnlyDictionary<string, LocalizedText> LoadStrings()
    {
        using var stream = Application.GetResourceStream(new Uri("/PieStrap;component/Assets/ui.en.json", UriKind.Relative))?.Stream
            ?? throw new InvalidOperationException("UI translation resource is missing.");
        return JsonSerializer.Deserialize<Dictionary<string, LocalizedText>>(stream,
                   new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? new Dictionary<string, LocalizedText>();
    }

}
