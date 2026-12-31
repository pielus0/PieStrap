using System.IO.Compression;
using System.Text.Json;
using PieStrap.Models;

namespace PieStrap.Services;

/// <summary>Yedekte ne olduğu; geri yüklemeden önce kullanıcıya gösterilir.</summary>
internal sealed record BackupContent(DateTime CreatedUtc, string AppVersion, AppSettings Settings, IReadOnlyList<string> Designs);

/// <summary>
/// Ayarları ve kullanıcının tasarımlarını tek dosyada saklar. Hesap adları ve oturumları yedeğe hiç girmez; geri yüklerken de
/// bu bilgisayardaki hesaplara dokunulmaz.
/// </summary>
internal static class SettingsBackup
{
    public const string Extension = ".piestrapbackup";
    private const int Format = 1, MaxEntries = 2000, MaxJsonBytes = 32 * 1024 * 1024, KeepAutomatic = 3;
    private const long MaxTotalBytes = 4L * 1024 * 1024 * 1024;
    private const string InfoFile = "backup.json", SettingsFile = "settings.json", DesignFolder = "Themes/";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private sealed record Info(int Format, DateTime CreatedUtc, string AppVersion);

    public static void Create(AppSettings settings, string target, string? themesDir = null)
    {
        var temp = target + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                Write(zip, InfoFile, new Info(Format, DateTime.UtcNow, AppInfo.Version));
                Write(zip, SettingsFile, Portable(settings));
                var root = themesDir ?? ThemeService.ThemesDir;
                foreach (var folder in Directory.Exists(root) ? Directory.GetDirectories(root) : [])
                {
                    var theme = Path.Combine(folder, DesignPackage.ThemeFile);
                    if (!File.Exists(theme)) continue;
                    var name = DesignFolder + Path.GetFileName(folder) + "/";
                    zip.CreateEntryFromFile(theme, name + DesignPackage.ThemeFile);
                    foreach (var media in Directory.GetFiles(folder).Where(DesignPackage.IsMedia))
                        zip.CreateEntryFromFile(media, name + Path.GetFileName(media), CompressionLevel.NoCompression);
                }
            }
            File.Move(temp, target, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    /// <summary>Hesaplara ve bu bilgisayara ait olanlar çıkarılmış kopya.</summary>
    internal static AppSettings Portable(AppSettings settings)
    {
        var copy = Copy(settings);
        copy.SaveAccountNames = false;
        copy.SavedAccountNames = new();
        copy.GameAccounts = new();
        copy.SelectedAccountName = copy.LastRobloxAccount = copy.InstallDir = copy.ClipMicrophoneId = null;
        copy.ShowCountryBeforeJoin = copy.AutoMutePending = false; // ülke sorgusu hesabı kullanır, orada yeniden onaylanmalı
        copy.ServerHistory = (copy.ServerHistory ?? new()).Where(s => s.Blocked).ToList();
        return copy;
    }

    public static BackupContent Read(string file)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            if (zip.Entries.Count > MaxEntries) throw new PackageException(PackageProblem.TooBig);
            var info = Load<Info>(zip, InfoFile);
            if (info.Format > Format) throw new PackageException(PackageProblem.NewerVersion);
            var designs = zip.Entries.Select(DesignPart).Where(p => p?.File == DesignPackage.ThemeFile).Select(p => p!.Value.Design).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return new BackupContent(info.CreatedUtc, info.AppVersion ?? "", Load<AppSettings>(zip, SettingsFile), designs);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException) { throw new PackageException(PackageProblem.NotAPackage); }
    }

    /// <summary>Yedekteki ayarlar; hesaplar ve kurulum klasörü bu bilgisayardaki gibi kalır.</summary>
    public static AppSettings Merge(AppSettings backup, AppSettings current)
    {
        var merged = Copy(backup);
        merged.SaveAccountNames = current.SaveAccountNames;
        merged.SavedAccountNames = current.SavedAccountNames ?? new();
        merged.SelectedAccountName = current.SelectedAccountName;
        merged.GameAccounts = current.GameAccounts ?? new();
        merged.LastRobloxAccount = current.LastRobloxAccount;
        merged.InstallDir = current.InstallDir;
        merged.ClipMicrophoneId = current.ClipMicrophoneId;
        merged.ShowCountryBeforeJoin = current.ShowCountryBeforeJoin;
        merged.AutoMutePending = current.AutoMutePending;
        merged.FirstRunCompleted = true;
        merged.ShareUsage = current.ShareUsage;
        merged.LastCountedDay = current.LastCountedDay;
        // Başka bilgisayarda bulunmayan dosyalar.
        if (!File.Exists(merged.CustomDeathSoundPath)) (merged.EnableCustomDeathSound, merged.CustomDeathSoundPath) = (merged.EnableCustomDeathSound && merged.DeathSoundPreset is not null, null);
        if (!File.Exists(merged.CustomCursorPath)) (merged.EnableCustomCursor, merged.CustomCursorPath) = (merged.EnableCustomCursor && merged.CursorDesign is not null, null);
        if (!File.Exists(merged.CustomFontPath)) (merged.EnableCustomFont, merged.CustomFontPath) = (false, null);
        if (!File.Exists(merged.CustomSkyPath)) (merged.SkyDesign, merged.CustomSkyPath) = (merged.SkyDesign == SkyMaker.Own ? null : merged.SkyDesign, null);
        return merged;
    }

    /// <summary>Tasarımları önce geçici klasöre açar, hepsi sağlamsa yerine koyar. Yedekte olmayan tasarımlar kalır.</summary>
    public static void RestoreDesigns(string file, string? themesDir = null)
    {
        var root = Directory.CreateDirectory(themesDir ?? ThemeService.ThemesDir).FullName;
        var staging = Path.Combine(Path.GetDirectoryName(root)!, "restore-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            var left = MaxTotalBytes;
            using (var zip = ZipFile.OpenRead(file))
                foreach (var entry in zip.Entries)
                {
                    if (DesignPart(entry) is not { } part) continue;
                    var folder = Directory.CreateDirectory(Path.Combine(staging, part.Design)).FullName;
                    var limit = part.File == DesignPackage.ThemeFile ? DesignPackage.MaxThemeBytes : Math.Min(DesignPackage.MaxMediaBytes, left);
                    left -= DesignPackage.Extract(entry, Path.Combine(folder, part.File), limit);
                }
            foreach (var folder in Directory.GetDirectories(staging).Where(f => File.Exists(Path.Combine(f, DesignPackage.ThemeFile))))
            {
                var target = Path.Combine(root, Path.GetFileName(folder));
                var old = Path.Combine(staging, "old-" + Guid.NewGuid().ToString("N"));
                var replaced = Directory.Exists(target);
                if (replaced) Directory.Move(target, old);
                try { Directory.Move(folder, target); }
                catch { if (replaced) Directory.Move(old, target); throw; }
            }
        }
        catch (InvalidDataException) { throw new PackageException(PackageProblem.NotAPackage); }
        finally { DesignPackage.Discard(staging); }
    }

    /// <summary>Geri yüklemeden önce şimdiki hali saklar; en yeni üç tanesi tutulur.</summary>
    public static string CreateAutomatic(AppSettings settings, string folder, string? themesDir = null)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss}{Extension}");
        Create(settings, path, themesDir);
        foreach (var old in Directory.GetFiles(folder, "before-restore-*" + Extension).OrderByDescending(f => f, StringComparer.Ordinal).Skip(KeepAutomatic))
            File.Delete(old);
        return path;
    }

    /// <summary>Yalnızca "Themes/ad/dosya" biçimindeki, türü bilinen dosyalar; başka her yol yok sayılır.</summary>
    private static (string Design, string File)? DesignPart(ZipArchiveEntry entry)
    {
        if (!entry.FullName.StartsWith(DesignFolder, StringComparison.Ordinal)) return null;
        var parts = entry.FullName[DesignFolder.Length..].Split('/');
        return parts.Length == 2 && parts.All(p => ThemeService.IsPlainName(p) && p.Trim(' ', '.') == p) && (parts[1] == DesignPackage.ThemeFile || DesignPackage.IsMedia(parts[1]))
            ? (parts[0], parts[1]) : null;
    }

    private static AppSettings Copy(AppSettings settings) => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;

    private static void Write<T>(ZipArchive zip, string name, T value)
    {
        using var stream = zip.CreateEntry(name).Open();
        JsonSerializer.Serialize(stream, value, Json);
    }

    private static T Load<T>(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name) ?? throw new PackageException(PackageProblem.NotAPackage);
        using var source = entry.Open();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            if (memory.Length + read > MaxJsonBytes) throw new PackageException(PackageProblem.TooBig);
            memory.Write(buffer, 0, read);
        }
        return JsonSerializer.Deserialize<T>(memory.ToArray()) ?? throw new PackageException(PackageProblem.NotAPackage);
    }
}
