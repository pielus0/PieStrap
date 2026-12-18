namespace PieStrap.Services;

/// <summary>Local, opt-in username labels only. This type never accepts or stores credentials.</summary>
public static class SavedAccountNames
{
    public const int Maximum = 5;

    public static bool TryAdd(IList<string> names, string? candidate, out string normalizedName, out string error)
    {
        normalizedName = candidate?.Trim() ?? string.Empty;
        error = string.Empty;

        if (normalizedName.Length is < 3 or > 20 ||
            normalizedName.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
        {
            error = "Kullanıcı adı 3–20 karakter olmalı; yalnızca harf, rakam ve alt çizgi kullanılabilir.";
            return false;
        }
        if (names.Contains(normalizedName, StringComparer.OrdinalIgnoreCase))
        {
            error = "Bu kullanıcı adı zaten kayıtlı.";
            return false;
        }
        if (names.Count >= Maximum)
        {
            error = "En fazla beş kullanıcı adı kaydedebilirsin.";
            return false;
        }

        names.Add(normalizedName);
        return true;
    }
}
