using System.Text.Json;
using PieStrap.Models;

namespace PieStrap.Services;

public sealed record ModPackInfo(string Name, int FileCount, bool Enabled);

/// <summary>
/// Manages cosmetic overrides (sky, cursor, death sound, font) and Mods/ content packs,
/// backing up original Roblox content files before applying overrides and restoring them when disabled.
/// </summary>
public sealed class ModService
{
    private const string ManifestFileName = ".piestrap-mod-manifest.json";
    private const string BackupFolderName = ".piestrap-mod-backup";

    private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".sys", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".jse", ".msi", ".com", ".scr", ".hta"
    };

    private static readonly string[] FontTargets =
    {
        @"content\fonts\BuilderSans-Regular.otf",
        @"content\fonts\BuilderSans-Medium.otf",
        @"content\fonts\BuilderSans-Bold.otf",
    };

    private static readonly string[] CursorTargets =
    {
        @"content\textures\Cursors\KeyboardMouse\ArrowCursor.png",
        @"content\textures\Cursors\KeyboardMouse\ArrowFarCursor.png",
    };

    // 2025'te varsayılan ses yeniden oof.ogg oldu; bazı oyunlar hâlâ ötekini kullanır.
    private const string Oof = @"content\sounds\oof.ogg", Ouch = @"content\sounds\ouch.ogg";
    private static readonly string[] DeathSoundTargets = { Oof, Ouch };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string ModsRoot { get; }
    private readonly string _cacheRoot;

    public ModService(string? modsRoot = null, string? cacheRoot = null)
    {
        _cacheRoot = cacheRoot ?? Path.Combine(AppPaths.BaseDir, "cache");
        ModsRoot = string.IsNullOrWhiteSpace(modsRoot)
            ? Path.Combine(AppPaths.BaseDir, "Mods")
            : modsRoot;
    }

    public IReadOnlyList<ModPackInfo> ListModPacks(AppSettings settings)
    {
        if (!Directory.Exists(ModsRoot))
            return Array.Empty<ModPackInfo>();

        var enabled = new HashSet<string>(settings.EnabledModPacks ?? new(), StringComparer.OrdinalIgnoreCase);
        var packs = new List<ModPackInfo>();

        foreach (var dir in Directory.GetDirectories(ModsRoot).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(dir);
            if (string.IsNullOrWhiteSpace(name) || name.StartsWith('.')) continue;

            var count = EnumeratePackFiles(dir).Count();
            packs.Add(new ModPackInfo(name, count, enabled.Contains(name)));
        }
        return packs;
    }

    public int ApplyMods(string versionDir, AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(versionDir) || !Directory.Exists(versionDir))
            return 0;

        var desired = BuildDesiredMap(settings);
        // Hazır seste iki dosya da önce aslına döner.
        if (PresetSound(settings) is not null) foreach (var target in DeathSoundTargets) desired.Remove(target);
        var manifestPath = Path.Combine(versionDir, ManifestFileName);
        var backupRoot = Path.Combine(versionDir, BackupFolderName);
        var previous = LoadManifest(manifestPath);

        // Restore files that were previously overridden but are no longer active.
        foreach (var oldRel in previous)
        {
            if (desired.ContainsKey(oldRel)) continue;
            RestoreSingleFile(versionDir, backupRoot, oldRel);
        }
        previous.IntersectWith(desired.Keys); // geri dönen dosya yeniden değişecekse yeniden yedeklenir

        if (desired.Count == 0 && PresetSound(settings) is null)
        {
            CleanupBackupArtifacts(manifestPath, backupRoot);
            return 0;
        }

        // Ses Roblox'un kendi içinden gelir: istenen sesin aslı ötekinin yerine konur.
        if (PresetSound(settings) is { } preset)
        {
            var (source, target) = preset == "ouch" ? (Ouch, Oof) : (Oof, Ouch);
            if (File.Exists(Path.Combine(versionDir, target))) desired[target] = Path.Combine(versionDir, source);
        }

        var ready = new List<(string Relative, string Source, string Target)>();
        foreach (var (relPath, srcPath) in desired)
        {
            if (!TryResolveUnderRoot(versionDir, relPath, out var destPath)) continue;
            if (!IsUsableAssetFile(srcPath)) continue;

            var backupPath = Path.Combine(backupRoot, relPath);
            if (!previous.Contains(relPath) && File.Exists(destPath) && !File.Exists(backupPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                File.Copy(destPath, backupPath, overwrite: true);
            }
            ready.Add((relPath, srcPath, destPath));
        }

        // Kopyalama yarıda kesilirse de hangi dosyaların geri döneceği bilinsin.
        var applied = ready.Select(r => r.Relative).ToList();
        if (applied.Count > 0) File.WriteAllText(manifestPath, JsonSerializer.Serialize(applied, JsonOptions));
        foreach (var (_, source, target) in ready)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }

        if (applied.Count == 0) CleanupBackupArtifacts(manifestPath, backupRoot);

        return applied.Count;
    }

    public void RestoreAllMods(string versionDir)
    {
        if (string.IsNullOrWhiteSpace(versionDir) || !Directory.Exists(versionDir))
            return;

        var manifestPath = Path.Combine(versionDir, ManifestFileName);
        var backupRoot = Path.Combine(versionDir, BackupFolderName);
        foreach (var oldRel in LoadManifest(manifestPath))
            RestoreSingleFile(versionDir, backupRoot, oldRel);

        CleanupBackupArtifacts(manifestPath, backupRoot);
    }

    private static string? PresetSound(AppSettings settings) =>
        settings.EnableCustomDeathSound && settings.DeathSoundPreset is "oof" or "ouch" ? settings.DeathSoundPreset : null;

    /// <summary>Mod uygulanmışsa sesin aslı yedek klasöründedir.</summary>
    internal static string OriginalDeathSound(string versionDir, string preset)
    {
        var file = preset == "ouch" ? Ouch : Oof;
        var backup = Path.Combine(versionDir, BackupFolderName, file);
        return File.Exists(backup) ? backup : Path.Combine(versionDir, file);
    }

    private Dictionary<string, string> BuildDesiredMap(AppSettings settings)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(ModsRoot) && settings.EnabledModPacks is { Count: > 0 })
        {
            foreach (var packName in settings.EnabledModPacks)
            {
                if (string.IsNullOrWhiteSpace(packName) || packName.Contains("..")) continue;
                if (!TryResolveUnderRoot(ModsRoot, packName, out var packDir) || !Directory.Exists(packDir))
                    continue;

                foreach (var (relPath, fullPath) in EnumeratePackFiles(packDir))
                    map[relPath] = fullPath;
            }
        }

        if (settings.EnableCustomDeathSound && IsUsableAssetFile(settings.CustomDeathSoundPath))
            foreach (var target in DeathSoundTargets)
                map[target] = settings.CustomDeathSoundPath!;

        if (settings.EnableCustomCursor && settings.CursorDesign is { } cursor)
        {
            if (Prepare(() => CursorDesigns.File(cursor, settings.CursorColor, Path.Combine(_cacheRoot, "cursors"))) is { } file)
                foreach (var target in CursorTargets)
                    map[target] = file;
        }
        else if (settings.EnableCustomCursor && IsUsableAssetFile(settings.CustomCursorPath))
        {
            foreach (var target in CursorTargets)
                map[target] = settings.CustomCursorPath!;
        }

        if (settings.EnableCustomFont && IsUsableAssetFile(settings.CustomFontPath))
        {
            foreach (var target in FontTargets)
                map[target] = settings.CustomFontPath!;
        }

        if (!string.IsNullOrEmpty(settings.SkyDesign))
            foreach (var (target, source) in Prepare(() => SkyMaker.Files(settings.SkyDesign, settings.CustomSkyPath, Path.Combine(_cacheRoot, "sky"))) ?? [])
                map[target] = source;

        return map;
    }

    /// <summary>Hazırlanamayan bir görünüm yüzünden oyun açılmaz olmasın.</summary>
    private static T? Prepare<T>(Func<T?> make) where T : class
    {
        try { return make(); }
        catch (Exception ex)
        {
            AppLog.Write("Mod dosyası hazırlanamadı.", ex);
            return null;
        }
    }

    private static IEnumerable<(string RelativePath, string FullPath)> EnumeratePackFiles(string packDir)
    {
        // Gökyüzü paketleri PlatformContent klasörünü kullanır.
        var folders = new[] { "content", @"PlatformContent\pc\textures" }.Select(f => Path.Combine(packDir, f)).Where(Directory.Exists);
        foreach (var file in folders.SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories)))
        {
            if (!IsUsableAssetFile(file)) continue;
            var rel = Path.GetRelativePath(packDir, file);
            if (IsAllowedContentRelativePath(rel))
                yield return (rel, file);
        }
    }

    public static bool IsAllowedContentRelativePath(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return false;

        var normalized = relativePath.Replace('/', '\\').TrimStart('\\');
        if (!normalized.StartsWith("content\\", StringComparison.OrdinalIgnoreCase) && !normalized.StartsWith(@"PlatformContent\pc\textures\", StringComparison.OrdinalIgnoreCase))
            return false;

        var segments = normalized.Split('\\');
        if (segments.Any(s => s is "." or ".." or ""))
            return false;

        var ext = Path.GetExtension(normalized);
        return !BlockedExtensions.Contains(ext);
    }

    private static bool IsUsableAssetFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;
        var ext = Path.GetExtension(path);
        return !BlockedExtensions.Contains(ext);
    }

    private static bool TryResolveUnderRoot(string root, string relativePath, out string fullPath)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                       + Path.DirectorySeparatorChar;
        fullPath = Path.GetFullPath(Path.Combine(rootFull, relativePath));
        return fullPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase);
    }

    private static HashSet<string> LoadManifest(string manifestPath)
    {
        if (!File.Exists(manifestPath))
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(manifestPath));
            return new HashSet<string>(list ?? new(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            AppLog.Write("Mod manifesti okunamadı.", ex);
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void RestoreSingleFile(string versionDir, string backupRoot, string relPath)
    {
        if (!TryResolveUnderRoot(versionDir, relPath, out var destPath)) return;
        if (!TryResolveUnderRoot(backupRoot, relPath, out var backupPath)) return;

        try
        {
            if (File.Exists(backupPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                File.Move(backupPath, destPath, overwrite: true);
            }
            else if (File.Exists(destPath))
            {
                File.Delete(destPath);
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"Mod dosyası geri yüklenemedi: {relPath}", ex);
        }
    }

    private static void CleanupBackupArtifacts(string manifestPath, string backupRoot)
    {
        try
        {
            if (File.Exists(manifestPath)) File.Delete(manifestPath);
            if (Directory.Exists(backupRoot)) Directory.Delete(backupRoot, recursive: true);
        }
        catch (Exception ex)
        {
            AppLog.Write("Mod yedek klasörü temizlenemedi.", ex);
        }
    }
}
