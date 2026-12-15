namespace FStrap.Services;

internal static class VersionCompare
{
    /// <summary>
    /// Sürümler ayrıştırılabiliyorsa sayısal karşılaştırır; ayrıştırılamıyorsa (ör. "version-abc…" etiketi)
    /// farklı olmayı "yeni sürüm var" sayar. Böylece bilinmeyen biçim yanlışlıkla "güncel" görünmez.
    /// </summary>
    public static bool IsNewer(string latest, string installed)
    {
        if (Version.TryParse(latest, out var l) && Version.TryParse(installed, out var i)) return l > i;
        return !string.Equals(latest.Trim(), installed.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
