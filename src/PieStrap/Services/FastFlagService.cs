using System.Security.Cryptography;
using System.Text.Json;
using PieStrap.Models;

namespace PieStrap.Services;

public sealed record FastFlagProfileData(Dictionary<string, object> Flags, List<string> DisabledFlags);

public class FastFlagService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private sealed class ManagedFlagFileState
    {
        public int Version { get; set; } = 1;
        public string? ManagedSha256 { get; set; }
        public List<string> BackupFiles { get; set; } = new();
    }

    // Roblox, 29 Eylül 2025'ten beri yalnızca "Fast Flag Allowlist"teki anahtarları okur; diğerleri sessizce yok sayılır.
    // Kaynak: Roblox DevForum duyurusu "Allowlist for local client configuration via Fast Flags" (3966569).
    // Liste 15 Aralık 2026'da resmi duyuruyla karşılaştırıldı: 18 anahtar (4 geometri, 13 işleme, 1 arayüz).
    // Roblox listeyi uyarı vermeden değiştirebilir (yeni anahtar eklemekten çok çıkarmayı hedeflediklerini belirtti);
    // sürüm çıkarmadan önce duyuruyla karşılaştır. İstemci, listeyi kanal başına imzalı olarak da alıyor; bu yerel liste yalnızca
    // kullanıcıyı etkisiz bayraklar konusunda uyarmak ve yazmamak içindir.

    /// <summary>İzin listesindeki bayraklar ve Roblox'un varsayılan değerleri (yazılmayan bayrak bu değeri kullanır).</summary>
    public static readonly IReadOnlyDictionary<string, object> Defaults = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        // Geometri
        ["DFIntCSGLevelOfDetailSwitchingDistance"] = 250L,
        ["DFIntCSGLevelOfDetailSwitchingDistanceL12"] = 500L,
        ["DFIntCSGLevelOfDetailSwitchingDistanceL23"] = 750L,
        ["DFIntCSGLevelOfDetailSwitchingDistanceL34"] = 1000L,
        // İşleme
        ["FFlagHandleAltEnterFullscreenManually"] = true,
        ["DFFlagTextureQualityOverrideEnabled"] = false,
        ["DFIntTextureQualityOverride"] = 3L,
        ["FIntDebugForceMSAASamples"] = 0L,
        ["DFFlagDisableDPIScale"] = false,
        ["FFlagDebugGraphicsPreferD3D11"] = false,
        ["FFlagDebugSkyGray"] = false,
        ["DFFlagDebugPauseVoxelizer"] = false,
        ["DFIntDebugFRMQualityLevelOverride"] = 0L,
        ["FIntFRMMaxGrassDistance"] = 290L,
        ["FIntFRMMinGrassDistance"] = 100L,
        ["FFlagDebugGraphicsPreferVulkan"] = false,
        ["FFlagDebugGraphicsPreferOpenGL"] = false,
        // Arayüz
        ["FIntGrassMovementReducedMotionFactor"] = 5L,
    };

    public static readonly IReadOnlySet<string> AllowedFlags =
        new HashSet<string>(Defaults.Keys, StringComparer.Ordinal);

    /// <summary>Eskiden hazır eklenen oyun profillerini, kullanıcı değiştirmediyse kaldırır.</summary>
    public static bool RemoveBuiltInGameProfiles(AppSettings settings)
    {
        var removed = false;
        Remove("Blue Lock Rivals · Akıcı", quality: 11, texture: 2);
        Remove("Jujutsu Shenanigans · Akıcı", quality: 6, texture: 1);
        return removed;

        void Remove(string name, long quality, long texture)
        {
            if (settings.FastFlagProfiles.Count <= 1 ||
                !settings.FastFlagProfiles.TryGetValue(name, out var flags)) return;
            var builtIn = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["DFIntDebugFRMQualityLevelOverride"] = quality.ToString(),
                ["DFFlagTextureQualityOverrideEnabled"] = bool.TrueString,
                ["DFIntTextureQualityOverride"] = texture.ToString(),
                ["FIntDebugForceMSAASamples"] = "0",
                ["FIntFRMMinGrassDistance"] = "0",
                ["FIntFRMMaxGrassDistance"] = "0",
            };
            if (flags.Count != builtIn.Count ||
                !flags.All(f => builtIn.TryGetValue(f.Key, out var v) && v == f.Value?.ToString())) return;

            settings.FastFlagProfiles.Remove(name);
            settings.DisabledFastFlagProfiles?.Remove(name);
            foreach (var game in settings.GameFastFlagProfiles.Where(g => g.Value == name).Select(g => g.Key).ToList())
                settings.GameFastFlagProfiles.Remove(game);
            if (settings.ActiveFastFlagProfile == name)
            {
                settings.ActiveFastFlagProfile = settings.FastFlagProfiles.Keys.First();
                settings.FastFlags = new(settings.FastFlagProfiles[settings.ActiveFastFlagProfile]);
            }
            removed = true;
        }
    }

    /// <summary>Düzenleyicideki "Etiketler" sütunu için.</summary>
    public static string[] TagsFor(string name) => name switch
    {
        _ when name.StartsWith("DFIntCSGLevelOfDetail", StringComparison.Ordinal) => new[] { "Grafik", "LOD" },
        "FFlagHandleAltEnterFullscreenManually" or "DFFlagDisableDPIScale" => new[] { "Ekran" },
        "DFFlagTextureQualityOverrideEnabled" or "DFIntTextureQualityOverride" => new[] { "Grafik", "Doku" },
        "FIntDebugForceMSAASamples" => new[] { "Grafik", "MSAA" },
        "FFlagDebugGraphicsPreferD3D11" or "FFlagDebugGraphicsPreferVulkan" or "FFlagDebugGraphicsPreferOpenGL"
            => new[] { "Grafik", "API" },
        "FFlagDebugSkyGray" => new[] { "Hata ayıklama" },
        "DFFlagDebugPauseVoxelizer" => new[] { "Hata ayıklama", "Grafik" },
        "DFIntDebugFRMQualityLevelOverride" => new[] { "Grafik", "Performans" },
        "FIntFRMMaxGrassDistance" or "FIntFRMMinGrassDistance" => new[] { "Grafik", "Çim" },
        "FIntGrassMovementReducedMotionFactor" => new[] { "Arayüz", "Çim" },
        _ => new[] { "Bilinmiyor" },
    };

    /// <summary>Düzenleyicide yazılan metni bool / tamsayı / ondalık / metin olarak yorumlar.</summary>
    public static object ParseValue(string text)
    {
        var t = text.Trim();
        if (bool.TryParse(t, out var b)) return b;
        if (long.TryParse(t, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var l)) return l;
        if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) return d;
        return t;
    }

    public static string FormatValue(object value) => value switch
    {
        bool b => b ? "true" : "false",
        double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>settings.json'dan gelen JsonElement değerlerini bool/long/double/string'e çevirir.</summary>
    public Dictionary<string, object> Normalize(IDictionary<string, object> flags)
    {
        var result = new Dictionary<string, object>();
        foreach (var (key, value) in flags) result[key] = Typed(key, NormalizeValue(value));
        return result;
    }

    /// <summary>Başka başlatıcıların dosyalarında değerler yazıdır ("True", "0"). Çevrilmezse ayar kartları onları kapalı gösterir.</summary>
    private static object Typed(string name, object value)
    {
        if (value is not string text) return value;
        var kind = name.TrimStart('D', 'S');
        var parsed = ParseValue(text);
        return kind.StartsWith("FFlag", StringComparison.Ordinal) && parsed is bool ||
               (kind.StartsWith("FInt", StringComparison.Ordinal) || kind.StartsWith("FLog", StringComparison.Ordinal)) && parsed is long ? parsed : value;
    }


    private static object NormalizeValue(object value)
    {
        if (value is int i) return (long)i;
        if (value is not JsonElement je) return value;
        switch (je.ValueKind)
        {
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            case JsonValueKind.Number: return je.TryGetInt64(out var l) ? (object)l : je.GetDouble();
            default: return je.ToString();
        }
    }
    /// <summary>Profiles supply the flags that are written at launch.</summary>
    public Dictionary<string, object> BuildEffectiveFlags(AppSettings settings)
    {
        return BuildEffectiveFlags(settings, settings.ActiveFastFlagProfile);
    }

    public string ResolveProfileForGame(AppSettings settings, string? placeId)
    {
        if (!string.IsNullOrWhiteSpace(placeId) && DesktopShortcutService.IsValidPlaceId(placeId) &&
            settings.GameFastFlagProfiles?.TryGetValue(placeId, out var mapped) == true &&
            settings.FastFlagProfiles.ContainsKey(mapped))
            return mapped;
        return settings.ActiveFastFlagProfile;
    }

    public Dictionary<string, object> BuildEffectiveFlags(AppSettings settings, string? profileName)
    {
        var selected = profileName is not null && settings.FastFlagProfiles.TryGetValue(profileName, out var flags)
            ? flags : settings.FastFlags;
        var disabled = profileName is not null && settings.DisabledFastFlagProfiles?.TryGetValue(profileName, out var disabledNames) == true
            ? new HashSet<string>(disabledNames, StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        return selected.Where(pair => !disabled.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    /// <summary>İzin listesindeki flag'leri döndürür; diğerlerinin adlarını rejected'a ekler.</summary>
    public Dictionary<string, object> Filter(Dictionary<string, object> flags, out List<string> rejected)
    {
        rejected = new List<string>();
        var accepted = new Dictionary<string, object>();
        foreach (var (key, value) in flags)
        {
            if (AllowedFlags.Contains(key)) accepted[key] = value;
            else rejected.Add(key);
        }
        return accepted;
    }

    /// <summary>
    /// ClientSettings\ClientAppSettings.json dosyasını yönetir; önceden var olan içeriği yedekler.
    /// İzinli flag yoksa FStrap'ın yönettiği dosyayı kaldırıp özgün içeriği geri yükler.
    /// </summary>
    public List<string> ApplyFlags(string executablePath, Dictionary<string, object> flags)
    {
        var exeDir = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrWhiteSpace(exeDir) || !Directory.Exists(exeDir))
            throw new DirectoryNotFoundException("Geçerli bir uygulama klasörü bulunamadı.");

        var accepted = Filter(flags, out var rejected);
        var clientSettingsDir = Path.Combine(exeDir, "ClientSettings");
        var flagFile = Path.Combine(clientSettingsDir, "ClientAppSettings.json");

        if (accepted.Count == 0)
        {
            RemoveFlags(executablePath);
            return rejected;
        }

        Directory.CreateDirectory(clientSettingsDir);
        var statePath = GetStatePath(flagFile);
        var state = LoadManagedState(statePath);
        if (File.Exists(flagFile) && !IsCurrentManagedFile(flagFile, state))
            AddBackup(flagFile, state);

        var content = JsonSerializer.Serialize(accepted, JsonOptions);
        WriteAtomically(flagFile, content);
        state.ManagedSha256 = ComputeSha256(File.ReadAllBytes(flagFile));
        WriteAtomically(statePath, JsonSerializer.Serialize(state, JsonOptions));
        return rejected;
    }

    /// <summary>FStrap'ın yönettiği FastFlag dosyasını kaldırır ve önceden yedeklenen içeriği geri yükler.</summary>
    public void RemoveFlags(string executablePath)
    {
        var exeDir = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrWhiteSpace(exeDir) || !Directory.Exists(exeDir))
            throw new DirectoryNotFoundException("Geçerli bir uygulama klasörü bulunamadı.");

        var flagFile = Path.Combine(exeDir, "ClientSettings", "ClientAppSettings.json");
        var statePath = GetStatePath(flagFile);
        if (!File.Exists(statePath)) return; // Sahipliği doğrulayamadığımız kullanıcı dosyasına dokunma.

        var state = LoadManagedState(statePath);
        if (state.ManagedSha256 is not null && File.Exists(flagFile) && !IsCurrentManagedFile(flagFile, state))
        {
            // Kullanıcı FStrap'ın yönettiği dosyayı sonradan düzenlemiş. Değişikliklerine dokunma.
            File.Delete(statePath);
            return;
        }

        var backupPath = FindLatestBackup(flagFile, state);
        if (backupPath is not null)
            WriteAtomically(flagFile, File.ReadAllBytes(backupPath));
        else if (File.Exists(flagFile) && state.ManagedSha256 is not null && IsCurrentManagedFile(flagFile, state))
            File.Delete(flagFile);

        File.Delete(statePath);
    }

    /// <summary>Dosyayı PieStrap yazdı ve sonradan kimse değiştirmedi mi?</summary>
    public static bool IsManagedFile(string flagFile) => IsCurrentManagedFile(flagFile, LoadManagedState(GetStatePath(flagFile)));

    private static string GetStatePath(string flagFile) => flagFile + ".fstrap-state.json";

    private static ManagedFlagFileState LoadManagedState(string statePath)
    {
        if (!File.Exists(statePath)) return new ManagedFlagFileState();
        try
        {
            var state = JsonSerializer.Deserialize<ManagedFlagFileState>(File.ReadAllText(statePath), JsonOptions);
            if (state is { Version: 1 })
            {
                state.BackupFiles ??= new List<string>();
                state.BackupFiles = state.BackupFiles.Where(IsSafeBackupName).Distinct(StringComparer.Ordinal).ToList();
                return state;
            }
        }
        catch (JsonException) { }
        catch (IOException) { }
        return new ManagedFlagFileState();
    }

    private static bool IsSafeBackupName(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) &&
        name.StartsWith("ClientAppSettings.json.fstrap-backup-", StringComparison.Ordinal);

    private static bool IsCurrentManagedFile(string flagFile, ManagedFlagFileState state)
    {
        if (state.ManagedSha256 is null || !File.Exists(flagFile)) return false;
        return string.Equals(state.ManagedSha256, ComputeSha256(File.ReadAllBytes(flagFile)), StringComparison.OrdinalIgnoreCase);
    }

    private static void AddBackup(string flagFile, ManagedFlagFileState state)
    {
        var backupName = $"ClientAppSettings.json.fstrap-backup-{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.json";
        var backupPath = Path.Combine(Path.GetDirectoryName(flagFile)!, backupName);
        File.Copy(flagFile, backupPath, overwrite: false);
        state.BackupFiles.Add(backupName);
    }

    private static string? FindLatestBackup(string flagFile, ManagedFlagFileState state)
    {
        for (var i = state.BackupFiles.Count - 1; i >= 0; i--)
        {
            var name = state.BackupFiles[i];
            if (!IsSafeBackupName(name)) continue;
            var path = Path.Combine(Path.GetDirectoryName(flagFile)!, name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static string ComputeSha256(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

    private static void WriteAtomically(string path, string content)
        => WriteAtomically(path, System.Text.Encoding.UTF8.GetBytes(content));

    private static void WriteAtomically(string path, byte[] content)
    {
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    public string FormatFlagsJson(Dictionary<string, object> flags) =>
        JsonSerializer.Serialize(flags, JsonOptions);

    public string FormatProfileJson(Dictionary<string, object> flags, IEnumerable<string> disabledFlags)
    {
        var format = "FStrap.FastFlagProfile";
        const int version = 1;
        var disabled = disabledFlags.Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        return JsonSerializer.Serialize(new { format, version, flags, disabled }, JsonOptions);
    }

    /// <summary>Reads the versioned FStrap profile format and legacy raw flag objects.</summary>
    public FastFlagProfileData ParseProfileJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("FastFlags JSON bir nesne ({ ... }) olmalıdır.");

        if (root.TryGetProperty("format", out var formatElement))
        {
            if (formatElement.GetString() != "FStrap.FastFlagProfile" ||
                !root.TryGetProperty("version", out var versionElement) || !versionElement.TryGetInt32(out var version) || version != 1 ||
                !root.TryGetProperty("flags", out var flagsElement))
                throw new InvalidDataException("Desteklenmeyen FStrap FastFlag profil dosyası.");

            var flags = ParseFlagObject(flagsElement);
            var disabled = root.TryGetProperty("disabled", out var disabledElement) && disabledElement.ValueKind == JsonValueKind.Array
                ? disabledElement.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!).Where(name => flags.ContainsKey(name))
                    .Distinct(StringComparer.Ordinal).ToList()
                : new List<string>();
            return new FastFlagProfileData(flags, disabled);
        }

        return new FastFlagProfileData(ParseFlagObject(root), new List<string>());
    }

    public Dictionary<string, object> ParseFlagsJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ParseFlagObject(doc.RootElement);
    }

    private static Dictionary<string, object> ParseFlagObject(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("FastFlags JSON bir nesne ({ ... }) olmalıdır.");
        var result = new Dictionary<string, object>();
        foreach (var prop in root.EnumerateObject())
        {
            result[prop.Name] = Typed(prop.Name, prop.Value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number when prop.Value.TryGetInt64(out var l) => l,
                JsonValueKind.Number => prop.Value.GetDouble(),
                _ => prop.Value.ToString()
            });
        }
        return result;
    }

    /// <summary>İzin listesinde olmayan (Roblox'un yok sayacağı) bayrakları sözlükten temizler.</summary>
    public static int RemoveIgnoredFlags(IDictionary<string, object> flags)
    {
        var ignored = flags.Keys.Where(k => !AllowedFlags.Contains(k)).ToList();
        foreach (var key in ignored) flags.Remove(key);
        return ignored.Count;
    }

    /// <summary>Bir FastFlag profilini doğrulayarak yeniden adlandırır; çakışma veya boş ad durumunda hata döndürür.</summary>
    public static bool TryRenameProfile(
        AppSettings settings,
        string oldName,
        string newName,
        out string normalizedNewName,
        out string error)
    {
        var trimmed = newName?.Trim() ?? string.Empty;
        normalizedNewName = trimmed;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            error = "Profil adı boş olamaz.";
            return false;
        }
        if (trimmed.Length > 50)
        {
            error = "Profil adı en fazla 50 karakter olabilir.";
            return false;
        }

        settings.FastFlagProfiles ??= new();
        if (!settings.FastFlagProfiles.ContainsKey(oldName))
        {
            if (string.Equals(settings.ActiveFastFlagProfile, oldName, StringComparison.Ordinal))
                settings.FastFlagProfiles[oldName] = new(settings.FastFlags);
            else
            {
                error = "Yeniden adlandırılacak profil bulunamadı.";
                return false;
            }
        }

        var duplicate = settings.FastFlagProfiles.Keys.Any(k =>
            !string.Equals(k, oldName, StringComparison.Ordinal) &&
            string.Equals(k, trimmed, StringComparison.OrdinalIgnoreCase));
        if (duplicate)
        {
            error = "Bu isimde bir profil zaten var.";
            return false;
        }

        if (!string.Equals(oldName, trimmed, StringComparison.Ordinal))
        {
            var flags = settings.FastFlagProfiles[oldName];
            settings.FastFlagProfiles.Remove(oldName);
            settings.FastFlagProfiles[trimmed] = flags;
            settings.DisabledFastFlagProfiles ??= new();
            if (settings.DisabledFastFlagProfiles.Remove(oldName, out var disabled))
                settings.DisabledFastFlagProfiles[trimmed] = disabled;
            if (settings.FlagsBeforePreset?.Remove(oldName, out var before) == true)
                settings.FlagsBeforePreset[trimmed] = before;
            if (string.Equals(settings.ActiveFastFlagProfile, oldName, StringComparison.Ordinal))
                settings.ActiveFastFlagProfile = trimmed;
            settings.GameFastFlagProfiles ??= new();
            foreach (var placeId in settings.GameFastFlagProfiles.Where(pair => pair.Value == oldName).Select(pair => pair.Key).ToList())
                settings.GameFastFlagProfiles[placeId] = trimmed;
        }

        error = string.Empty;
        return true;
    }

    public sealed record FastFlagPreset(
        string Id,
        string TitleKey,
        string DescriptionKey,
        IReadOnlyDictionary<string, object> Flags);

    public enum FastFlagDiffKind
    {
        Added,
        Removed,
        Changed
    }

    public sealed record FastFlagDiffEntry(
        string Key,
        string? LeftValue,
        bool LeftEnabled,
        string? RightValue,
        bool RightEnabled,
        FastFlagDiffKind Kind);

    public static readonly IReadOnlyList<FastFlagPreset> Presets = new List<FastFlagPreset>
    {
        new(
            "fps-max",
            "Preset_FpsMax_Title",
            "Preset_FpsMax_Desc",
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["DFIntDebugFRMQualityLevelOverride"] = 1L,
                ["DFFlagTextureQualityOverrideEnabled"] = true,
                ["DFIntTextureQualityOverride"] = 0L,
                ["FIntDebugForceMSAASamples"] = 0L,
                ["FIntFRMMinGrassDistance"] = 0L,
                ["FIntFRMMaxGrassDistance"] = 0L,
                ["FIntGrassMovementReducedMotionFactor"] = 0L,
                ["FFlagDebugSkyGray"] = true,
                ["DFIntCSGLevelOfDetailSwitchingDistance"] = 100L,
                ["DFIntCSGLevelOfDetailSwitchingDistanceL12"] = 200L,
                ["DFIntCSGLevelOfDetailSwitchingDistanceL23"] = 300L,
                ["DFIntCSGLevelOfDetailSwitchingDistanceL34"] = 400L,
            }),
        new(
            "balanced",
            "Preset_Balanced_Title",
            "Preset_Balanced_Desc",
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["DFIntDebugFRMQualityLevelOverride"] = 6L,
                ["DFFlagTextureQualityOverrideEnabled"] = true,
                ["DFIntTextureQualityOverride"] = 2L,
                ["FIntDebugForceMSAASamples"] = 0L,
                ["FIntFRMMinGrassDistance"] = 50L,
                ["FIntFRMMaxGrassDistance"] = 120L,
                ["FIntGrassMovementReducedMotionFactor"] = 2L,
                ["FFlagDebugSkyGray"] = false,
            }),
        new(
            "visual-quality",
            "Preset_Visual_Title",
            "Preset_Visual_Desc",
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["DFIntDebugFRMQualityLevelOverride"] = 21L,
                ["DFFlagTextureQualityOverrideEnabled"] = true,
                ["DFIntTextureQualityOverride"] = 3L,
                ["FIntDebugForceMSAASamples"] = 4L,
                ["FIntFRMMinGrassDistance"] = 100L,
                ["FIntFRMMaxGrassDistance"] = 290L,
                ["FIntGrassMovementReducedMotionFactor"] = 5L,
                ["FFlagDebugSkyGray"] = false,
                ["DFIntCSGLevelOfDetailSwitchingDistance"] = 500L,
                ["DFIntCSGLevelOfDetailSwitchingDistanceL12"] = 1000L,
                ["DFIntCSGLevelOfDetailSwitchingDistanceL23"] = 1500L,
                ["DFIntCSGLevelOfDetailSwitchingDistanceL34"] = 2000L,
            }),
        new(
            "roblox-defaults",
            "Preset_Defaults_Title",
            "Preset_Defaults_Desc",
            new Dictionary<string, object>(Defaults, StringComparer.Ordinal)),
    };

    /// <summary>Applies a built-in allowlist-only preset to the specified profile.</summary>
    public bool ApplyPreset(AppSettings settings, string profileName, string presetId)
    {
        var preset = Presets.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (preset is null) return false;

        settings.FastFlagProfiles ??= new();
        settings.DisabledFastFlagProfiles ??= new();

        var target = settings.FastFlagProfiles.TryGetValue(profileName, out var existing)
            ? Normalize(existing)
            : new Dictionary<string, object>(StringComparer.Ordinal);
        var disabled = settings.DisabledFastFlagProfiles.GetValueOrDefault(profileName, new()).ToHashSet(StringComparer.Ordinal);

        // Önceki paketten kalan değerler yenisine karışmasın: onların yerine kullanıcının kendi değerleri gelir.
        if (AppliedPreset(settings, profileName) is { } last && settings.FlagsBeforePreset?.GetValueOrDefault(profileName) is { } own)
        {
            var ownFlags = Normalize(own.Flags ?? new());
            foreach (var key in last.Id == "roblox-defaults" ? last.Flags.Keys.Union(ownFlags.Keys) : last.Flags.Keys)
            {
                disabled.Remove(key);
                if (!ownFlags.TryGetValue(key, out var value)) { target.Remove(key); continue; }
                target[key] = value;
                if (own.Disabled?.Contains(key) == true) disabled.Add(key);
            }
        }

        if (string.Equals(preset.Id, "roblox-defaults", StringComparison.OrdinalIgnoreCase))
        {
            target.Clear();
            disabled.Clear();
        }

        foreach (var (key, value) in preset.Flags)
        {
            target[key] = value;
            disabled.Remove(key);
        }

        // Paketler art arda denenirse geri dönülecek yer yine kullanıcının kendi ayarıdır, önceki paket değil.
        settings.FlagsBeforePreset ??= new();
        if (!settings.FlagsBeforePreset.ContainsKey(profileName) || AppliedPreset(settings, profileName) is null)
            settings.FlagsBeforePreset[profileName] = new FlagSnapshot
            {
                Flags = new(settings.FastFlagProfiles.GetValueOrDefault(profileName) ?? new()),
                Disabled = new(settings.DisabledFastFlagProfiles.GetValueOrDefault(profileName) ?? new()),
            };

        SetProfile(settings, profileName, target, disabled.ToList());
        return true;
    }

    /// <summary>Profili hazır paketten önceki haline döndürür; geri dönülecek bir şey yoksa false.</summary>
    public bool UndoPreset(AppSettings settings, string profileName)
    {
        if (settings.FlagsBeforePreset is null || !settings.FastFlagProfiles.ContainsKey(profileName) ||
            !settings.FlagsBeforePreset.Remove(profileName, out var before)) return false;
        SetProfile(settings, profileName, Normalize(before.Flags ?? new()), before.Disabled ?? new());
        return true;
    }

    /// <summary>Profilin değerleri hangi hazır paketle birebir aynı? Sonradan elle değiştirildiyse null.</summary>
    public FastFlagPreset? AppliedPreset(AppSettings settings, string profileName)
    {
        var flags = GetProfileFlags(settings, profileName, out var disabled);
        return Presets.FirstOrDefault(p => p.Flags.All(f =>
            flags.TryGetValue(f.Key, out var value) && !disabled.Contains(f.Key) && FormatValue(value) == FormatValue(f.Value)));
    }

    private static void SetProfile(AppSettings settings, string name, Dictionary<string, object> flags, List<string> disabled)
    {
        settings.FastFlagProfiles[name] = flags;
        settings.DisabledFastFlagProfiles[name] = disabled;
        if (string.Equals(settings.ActiveFastFlagProfile, name, StringComparison.Ordinal))
            settings.FastFlags = new Dictionary<string, object>(flags, StringComparer.Ordinal);
    }

    /// <summary>Compares two FastFlag profiles and returns all differing keys.</summary>
    public IReadOnlyList<FastFlagDiffEntry> CompareProfiles(AppSettings settings, string leftProfile, string rightProfile)
    {
        var leftFlags = GetProfileFlags(settings, leftProfile, out var leftDisabled);
        var rightFlags = GetProfileFlags(settings, rightProfile, out var rightDisabled);

        var allKeys = leftFlags.Keys.Union(rightFlags.Keys, StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal);

        var diffs = new List<FastFlagDiffEntry>();
        foreach (var key in allKeys)
        {
            var hasLeft = leftFlags.TryGetValue(key, out var leftRaw);
            var hasRight = rightFlags.TryGetValue(key, out var rightRaw);
            var leftVal = hasLeft ? FormatValue(leftRaw!) : null;
            var rightVal = hasRight ? FormatValue(rightRaw!) : null;
            var leftOn = hasLeft && !leftDisabled.Contains(key);
            var rightOn = hasRight && !rightDisabled.Contains(key);

            if (!hasLeft && hasRight)
                diffs.Add(new FastFlagDiffEntry(key, null, false, rightVal, rightOn, FastFlagDiffKind.Added));
            else if (hasLeft && !hasRight)
                diffs.Add(new FastFlagDiffEntry(key, leftVal, leftOn, null, false, FastFlagDiffKind.Removed));
            else if (!string.Equals(leftVal, rightVal, StringComparison.Ordinal) || leftOn != rightOn)
                diffs.Add(new FastFlagDiffEntry(key, leftVal, leftOn, rightVal, rightOn, FastFlagDiffKind.Changed));
        }
        return diffs;
    }

    private Dictionary<string, object> GetProfileFlags(AppSettings settings, string profileName, out HashSet<string> disabled)
    {
        disabled = (settings.DisabledFastFlagProfiles?.GetValueOrDefault(profileName) ?? new List<string>())
            .ToHashSet(StringComparer.Ordinal);

        if (settings.FastFlagProfiles is not null && settings.FastFlagProfiles.TryGetValue(profileName, out var flags))
            return Normalize(flags);

        if (string.Equals(profileName, settings.ActiveFastFlagProfile, StringComparison.Ordinal))
            return Normalize(settings.FastFlags ?? new());

        return new Dictionary<string, object>(StringComparer.Ordinal);
    }
}
