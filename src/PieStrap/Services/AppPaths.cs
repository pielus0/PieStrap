namespace PieStrap.Services;

public static class AppPaths
{
    public static string LocalAppData { get; } =
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>PieStrap'in ayar ve günlük dosyaları; eski FStrap verileri ilk açılışta taşınır.</summary>
    public static string BaseDir { get; } = ResolveBaseDir();

    private static string ResolveBaseDir()
    {
        var current = Path.Combine(LocalAppData, "PieStrap");
        foreach (var legacyName in new[] { "FStrap", "Launchpad" })
        {
            var legacy = Path.Combine(LocalAppData, legacyName);
            if (Directory.Exists(current) || !Directory.Exists(legacy)) continue;
            try { Directory.Move(legacy, current); }
            catch (IOException) { return legacy; }
            catch (UnauthorizedAccessException) { return legacy; }
        }
        return current;
    }

    /// <summary>Roblox istemcisinin kendi günlüklerini yazdığı klasör (istemci nereye kurulursa kurulsun).</summary>
    public static string RobloxLogsDir { get; } = Path.Combine(LocalAppData, "Roblox", "logs");

    /// <summary>İstemci sürümlerinin (Versions\) tutulacağı kök klasör.</summary>
    public static string ResolveInstallRoot(string? custom) =>
        string.IsNullOrWhiteSpace(custom) ? BaseDir : custom;

    public static bool SameDirectory(string a, string b) =>
        string.Equals(
            Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);
}
