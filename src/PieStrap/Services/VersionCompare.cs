namespace PieStrap.Services;

internal static class VersionCompare
{
    /// <summary>
    /// Sürümler ayrıştırılabiliyorsa sayısal karşılaştırır; ayrıştırılamıyorsa (ör. "version-abc…" etiketi)
    /// farklı olmayı "yeni sürüm var" sayar. Böylece bilinmeyen biçim yanlışlıkla "güncel" görünmez.
    /// </summary>
    public static bool IsNewer(string latest, string installed)
    {
        latest = RemoveVersionPrefix(latest);
        installed = RemoveVersionPrefix(installed);
        if (Version.TryParse(latest, out var l) && Version.TryParse(installed, out var i)) return l > i;
        return !string.Equals(latest.Trim(), installed.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string RemoveVersionPrefix(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length > 1 && (trimmed[0] is 'v' or 'V') && char.IsAsciiDigit(trimmed[1])
            ? trimmed[1..]
            : trimmed;
    }
}
