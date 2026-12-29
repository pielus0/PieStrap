using System.Text.Json;
using PieStrap.Models;

namespace PieStrap.Services;

public class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsPath;
    private bool _loadFailedWithoutBackup;
    public string? LoadWarning { get; private set; }
    public string? LoadWarningBackupPath { get; private set; }
    public bool LoadWarningBackupFailed { get; private set; }

    public SettingsService()
    {
        Directory.CreateDirectory(AppPaths.BaseDir);
        _settingsPath = Path.Combine(AppPaths.BaseDir, "settings.json");
    }

    public AppSettings Load()
    {
        LoadWarning = null;
        LoadWarningBackupPath = null;
        LoadWarningBackupFailed = false;
        _loadFailedWithoutBackup = false;
        if (!File.Exists(_settingsPath))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(_settingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.FastFlagProfiles ??= new();
            settings.DisabledFastFlagProfiles ??= new();
            if (settings.FastFlagProfiles.Count == 0)
                settings.FastFlagProfiles[settings.ActiveFastFlagProfile] = new(settings.FastFlags);
            if (!settings.FastFlagProfiles.ContainsKey(settings.ActiveFastFlagProfile))
                settings.ActiveFastFlagProfile = settings.FastFlagProfiles.Keys.First();
            foreach (var profile in settings.FastFlagProfiles.Keys)
            {
                if (!settings.DisabledFastFlagProfiles.ContainsKey(profile))
                    settings.DisabledFastFlagProfiles[profile] = new();
                else
                    settings.DisabledFastFlagProfiles[profile] = settings.DisabledFastFlagProfiles[profile]
                        .Where(settings.FastFlagProfiles[profile].ContainsKey)
                        .Distinct(StringComparer.Ordinal).ToList();
            }
            settings.FastFlags = new(settings.FastFlagProfiles[settings.ActiveFastFlagProfile]);
            return settings;
        }
        catch (Exception ex)
        {
            string? backupPath = null;
            try
            {
                backupPath = _settingsPath + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
                File.Copy(_settingsPath, backupPath, overwrite: false);
            }
            catch (Exception backupError)
            {
                backupPath = null;
                AppLog.Write("Ayarlar dosyası okunamadı ve yedeklenemedi.", backupError);
            }

            _loadFailedWithoutBackup = backupPath is null;
            LoadWarningBackupPath = backupPath;
            LoadWarningBackupFailed = backupPath is null;
            LoadWarning = backupPath is null
                ? $"Ayar dosyası okunamadı. Dosyanın üzerine yazmadım; yedek oluşturulamadı.\n\n{ex.Message}"
                : $"Ayar dosyası okunamadı. Varsayılanlarla devam edilecek; eski dosyanın yedeği burada:\n{backupPath}\n\n{ex.Message}";
            AppLog.Write("Ayarlar dosyası okunamadı; varsayılan ayarlar kullanılıyor.", ex);
            return new AppSettings();
        }
    }

    private bool _closed;

    /// <summary>Son kayıt: uygulama yeniden açılana kadar eski ayarlar bunun üzerine yazılamaz.</summary>
    public void SaveLast(AppSettings settings)
    {
        Save(settings);
        _closed = true;
    }

    public void Save(AppSettings settings)
    {
        if (_closed) return;
        if (_loadFailedWithoutBackup)
        {
            AppLog.Write("Ayarlar kaydı, okunamayan özgün dosyanın üzerine yazmamak için atlandı.");
            return;
        }

        var tempPath = _settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(json);
                writer.Flush();
                stream.Flush(true);
            }
            File.Move(tempPath, _settingsPath, true);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }
    }
}

