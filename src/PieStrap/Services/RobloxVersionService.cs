using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PieStrap.Services;

namespace PieStrap.Services;

public enum InstallPhase { Checking, Downloading, Installing }

public sealed record InstallProgress(string Status, double Percent, InstallPhase Phase = InstallPhase.Checking, long DoneBytes = 0, long TotalBytes = 0);

/// <summary>İndirmeye başlamadan anlaşılan yer darlığı; <see cref="ErrorReason"/> ne kadar yer gerektiğini söyler.</summary>
internal sealed class NotEnoughSpaceException(string drive, long needed, long free) : IOException($"{drive}: {needed} > {free}")
{
    public string Drive => drive;
    public long Needed => needed;
    public long Free => free;
}

/// <summary>
/// Resmi Roblox istemcisini yalnızca Roblox'un kendi sunucularından indirir ve doğrular.
/// İstemci dosyalarını değiştirmez.
/// </summary>
public sealed class RobloxVersionService
{
    private const string VersionApi = "https://clientsettings.roblox.com/v2/client-version/WindowsPlayer";
    private const string CdnBase = "https://setup.rbxcdn.com";

    // Paket adı -> kurulum alt klasörü.
    // 15 Aralık 2026'da WindowsPlayer üretim manifestindeki tüm ZIP paketleriyle
    // ve Bloxstrap'in güncel paket klasörleriyle karşılaştırıldı. Roblox bu listeyi
    // değiştirebilir; bilinmeyen ZIP paketleri uyarıyla atlanır.
    internal static readonly Dictionary<string, string> PackageMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RobloxApp.zip"] = "",
        ["shaders.zip"] = @"shaders\",
        ["ssl.zip"] = @"ssl\",
        ["WebView2.zip"] = "",
        ["WebView2RuntimeInstaller.zip"] = @"WebView2RuntimeInstaller\",
        ["content-avatar.zip"] = @"content\avatar\",
        ["content-configs.zip"] = @"content\configs\",
        ["content-fonts.zip"] = @"content\fonts\",
        ["content-sky.zip"] = @"content\sky\",
        ["content-sounds.zip"] = @"content\sounds\",
        ["content-textures2.zip"] = @"content\textures\",
        ["content-models.zip"] = @"content\models\",
        ["content-textures3.zip"] = @"PlatformContent\pc\textures\",
        ["content-terrain.zip"] = @"PlatformContent\pc\terrain\",
        ["content-platform-fonts.zip"] = @"PlatformContent\pc\fonts\",
        ["content-platform-dictionaries.zip"] = @"PlatformContent\pc\shared_compression_dictionaries\",
        ["extracontent-luapackages.zip"] = @"ExtraContent\LuaPackages\",
        ["extracontent-translations.zip"] = @"ExtraContent\translations\",
        ["extracontent-models.zip"] = @"ExtraContent\models\",
        ["extracontent-textures.zip"] = @"ExtraContent\textures\",
        ["extracontent-places.zip"] = @"ExtraContent\places\",
    };

    private const string AppSettingsXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n" +
        "<Settings>\r\n" +
        "\t<ContentFolder>content</ContentFolder>\r\n" +
        "\t<BaseUrl>http://www.roblox.com</BaseUrl>\r\n" +
        "</Settings>\r\n";

    private static readonly Regex VersionGuidPattern = new(@"^version-[0-9a-fA-F]+$", RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly string _versionsRoot;

    /// <summary>Son kurulumda tanınmadığı için atlanan zip paketlerinin adları.</summary>
    public List<string> Warnings { get; } = new();

    public enum PackageKind { Known, NonArchive, UnknownArchive }

    internal static PackageKind ClassifyPackage(string name) =>
        PackageMap.ContainsKey(name) ? PackageKind.Known
        : name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? PackageKind.UnknownArchive
        : PackageKind.NonArchive;

    /// <summary>İlerlemenin indirmeye ayrılan payı; kalanı paketlerin açılmasıdır.</summary>
    private const double DownloadShare = 90;

    private const string SkippedFileName = ".skipped-packages";
    private const string CompleteFileName = ".complete";
    /// <summary>Kurulum başlarken yazılır; yarıda kesilen kurulumun da PieStrap'e ait olduğunu gösterir.</summary>
    private const string OwnerFileName = ".piestrap-install";
    private readonly string _installLockPath;

    public RobloxVersionService(HttpClient http, string baseDir)
    {
        _http = http;
        _versionsRoot = Path.Combine(baseDir, "Versions");
        Directory.CreateDirectory(_versionsRoot);
        _installLockPath = Path.Combine(_versionsRoot, ".fstrap-install.lock");
    }

    /// <summary>Kurulum biterken de disk tamamen dolmasın.</summary>
    private const long SpareBytes = 200L << 20;

    /// <summary>Diskteki boş yer; ağ klasörü gibi ölçülemeyen yerlerde null.</summary>
    internal Func<string, long?> FreeSpace { get; init; } = drive =>
    {
        try { return new DriveInfo(drive).AvailableFreeSpace; }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return null; }
    };

    private void EnsureSpace(IEnumerable<(string Name, long Size, long Unpacked)> packages, string downloads)
    {
        // Önceki denemeden kalan paketler yeniden inmez. Paketler, hepsi açılana kadar diskte durur.
        var needed = SpareBytes + packages.Sum(p => p.Unpacked + (File.Exists(Path.Combine(downloads, p.Name)) ? 0 : p.Size));
        var drive = Path.GetPathRoot(Path.GetFullPath(_versionsRoot)) ?? "";
        if (FreeSpace(drive) is { } free && free < needed) throw new NotEnoughSpaceException(drive.TrimEnd('\\'), needed, free);
    }

    private sealed record ClientVersion(
        [property: JsonPropertyName("version")] string Version,
        [property: JsonPropertyName("clientVersionUpload")] string ClientVersionUpload);

    /// <summary>Paylaşılan istemcinin sınırı büyük indirmeler için 10 dakikadır; küçük bir soru o kadar beklemesin.</summary>
    internal TimeSpan VersionTimeout { get; init; } = TimeSpan.FromSeconds(12);

    private async Task<ClientVersion?> GetClientVersionAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(VersionTimeout);
        try { return await _http.GetFromJsonAsync<ClientVersion>(VersionApi, limit.Token); }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested) { throw new HttpRequestException(ex.Message, ex); }
    }

    /// <summary>Gerekirse indirir/kurar ve RobloxPlayerBeta.exe yolunu döndürür.</summary>
    public async Task<string> EnsureLatestInstalledAsync(
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default)
    {
        await using var installLock = await AcquireInstallLockAsync(ct);
        // Paketleri açmak ve doğrulamak arayüzü dondurmasın.
        return await Task.Run(() => EnsureLatestInstalledCoreAsync(progress, ct), ct);
    }

    private async Task<FileStream> AcquireInstallLockAsync(CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddMinutes(5);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(_installLockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
            {
                if (DateTimeOffset.UtcNow >= deadline)
                    throw new TimeoutException("Başka bir Roblox kurulumu kilidi bırakmadı; süre sınırına ulaşıldı.", ex);
                await Task.Delay(250, ct);
            }
        }
    }

    private async Task<string> EnsureLatestInstalledCoreAsync(
        IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        Warnings.Clear();
        progress?.Report(new InstallProgress("Sürüm bilgisi alınıyor...", 0));

        ClientVersion? info;
        try
        {
            info = await GetClientVersionAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or IOException)
        {
            var installedExe = FindInstalledExe();
            if (installedExe is null)
                throw new HttpRequestException("Roblox sürüm sunucusuna ulaşılamadı ve kullanılabilecek kurulu bir sürüm bulunamadı.", ex);

            var installedDir = Path.GetDirectoryName(installedExe)!;
            var skippedFile = Path.Combine(installedDir, SkippedFileName);
            if (File.Exists(skippedFile))
                Warnings.AddRange((await File.ReadAllLinesAsync(skippedFile, ct)).Where(l => l.Length > 0));
            AppLog.Write("Roblox sürüm sunucusuna ulaşılamadı; kurulu sürümle başlatılıyor.", ex);
            progress?.Report(new InstallProgress("Sunucuya ulaşılamadı; kurulu Roblox sürümü kullanılıyor.", 100));
            await EnsureWebView2RuntimeAsync(installedDir, progress, ct);
            return installedExe;
        }

        if (info is null) throw new InvalidOperationException("Sürüm bilgisi alınamadı.");

        var guid = info.ClientVersionUpload; // "version-xxxxxxxxxxxxxxxx"
        if (!VersionGuidPattern.IsMatch(guid))
            throw new InvalidDataException("Beklenmeyen sürüm kimliği alındı.");

        var dir = Path.Combine(_versionsRoot, guid);
        // Aynı sürümü bu klasöre başka bir program (ör. resmi Roblox) kurmuşsa üzerine yazmak yerine yanına kurulur.
        if (Directory.Exists(dir) && !IsInstalledByPieStrap(dir)) dir += "-piestrap";
        CleanupStaleDownloadCaches(guid);
        var marker = Path.Combine(dir, CompleteFileName);
        var exe = Path.Combine(dir, "RobloxPlayerBeta.exe");

        if (File.Exists(marker) && File.Exists(exe))
        {
            var skippedFile = Path.Combine(dir, SkippedFileName);
            if (File.Exists(skippedFile))
                Warnings.AddRange((await File.ReadAllLinesAsync(skippedFile, ct)).Where(l => l.Length > 0));
            await EnsureWebView2RuntimeAsync(dir, progress, ct);
            progress?.Report(new InstallProgress(UiLocalization.TranslateKey("Status_InstalledCurrent"), 100));
            CleanupOldVersions(Path.GetFileName(dir));
            return exe;
        }

        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, OwnerFileName), "", ct);

        var manifest = await _http.GetStringAsync($"{CdnBase}/{guid}-rbxPkgManifest.txt", ct);
        var packages = ParseManifest(manifest);

        // Keep verified package archives across cancellation or a failed install so a retry can reuse them.
        var tmp = Path.Combine(_versionsRoot, ".downloads", guid);
        Directory.CreateDirectory(tmp);

        var knownPackages = new List<(string Name, string Md5, long Size, long Unpacked, string SubDir)>();
        foreach (var (name, md5, size, unpacked) in packages)
        {
            var kind = ClassifyPackage(name);
            if (kind == PackageKind.NonArchive)
            {
                AppLog.Write($"Manifestte arşiv olmayan paket atlandı: {name}");
                continue; // RobloxPlayerInstaller.exe gibi yürütülebilir paketler arşiv değildir.
            }
            if (kind == PackageKind.UnknownArchive)
            {
                // Roblox yeni bir paket eklemiş olabilir. Kurulumu durdurmak yerine paketi indirmeden atla,
                // kullanıcıyı uyar; istemci dosyası (RobloxPlayerBeta.exe) yoksa kurulum zaten aşağıda başarısız olur.
                AppLog.Write($"Manifestte tanınmayan zip paketi atlandı: {name}");
                Warnings.Add(name);
                continue;
            }
            knownPackages.Add((name, md5, size, unpacked, PackageMap[name]));
        }

        // Gerçek ilerleme: yalnızca kurulacak (PackageMap'te olan) paketlerin sıkıştırılmış boyutu toplanır.
        long totalBytes = knownPackages.Sum(p => p.Size);
        long downloaded = 0;
        int completed = 0;
        var clock = Stopwatch.StartNew();
        var progressLock = new object();
        try
        {
            EnsureSpace(knownPackages.Select(p => (p.Name, p.Size, p.Unpacked)), tmp);
            await Parallel.ForEachAsync(
                knownPackages,
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
                async (pkg, token) =>
                {
                    var zipPath = Path.Combine(tmp, pkg.Name);
                    if (File.Exists(zipPath))
                    {
                        try { VerifyMd5(zipPath, pkg.Md5, pkg.Name); }
                        catch (InvalidDataException) { File.Delete(zipPath); }
                    }

                    if (!File.Exists(zipPath))
                    {
                        var partialPath = zipPath + ".partial";
                        await DownloadWithRetriesAsync($"{CdnBase}/{guid}-{pkg.Name}", partialPath, zipPath, pkg.Md5,
                            pkg.Name, token, n =>
                        {
                            var currentBytes = Interlocked.Add(ref downloaded, n);
                            lock (progressLock)
                            {
                                if (clock.ElapsedMilliseconds < 100) return;
                                clock.Restart();
                                var doneCount = Volatile.Read(ref completed);
                                var pct = totalBytes > 0
                                    ? Math.Min(DownloadShare, currentBytes * DownloadShare / totalBytes)
                                    : doneCount * DownloadShare / Math.Max(1, knownPackages.Count);
                                var text = totalBytes > 0
                                    ? UiLocalization.FormatKey("Status_DownloadPackageWithSize", currentBytes / 1048576, totalBytes / 1048576)
                                    : UiLocalization.FormatKey("Status_DownloadPackage", doneCount, knownPackages.Count);
                                progress?.Report(new InstallProgress(text, pct, InstallPhase.Downloading, currentBytes, totalBytes));
                            }
                        }, progress, () => totalBytes > 0
                            ? Math.Min(DownloadShare, Interlocked.Read(ref downloaded) * DownloadShare / totalBytes)
                            : Volatile.Read(ref completed) * DownloadShare / Math.Max(1, knownPackages.Count));
                    }
                    else
                    {
                        Interlocked.Add(ref downloaded, pkg.Size);
                    }

                    Interlocked.Increment(ref completed);
                });

            // All archives are now complete and MD5-verified. If extraction fails, keep them for the next attempt.
            completed = 0;
            foreach (var pkg in knownPackages)
            {
                ct.ThrowIfCancellationRequested();
                var zipPath = Path.Combine(tmp, pkg.Name);
                var pct = DownloadShare + (99 - DownloadShare) * completed / Math.Max(1, knownPackages.Count);
                progress?.Report(new InstallProgress(UiLocalization.TranslateKey("Status_ExtractPackage"), pct, InstallPhase.Installing));
                ExtractZip(zipPath, Path.Combine(dir, pkg.SubDir.Replace('\\', Path.DirectorySeparatorChar)));
                Interlocked.Increment(ref completed);
            }

            await File.WriteAllTextAsync(Path.Combine(dir, "AppSettings.xml"), AppSettingsXml, ct);

            if (!File.Exists(exe))
                throw new FileNotFoundException("Kurulum tamamlandı ama RobloxPlayerBeta.exe bulunamadı.", exe);

            if (Warnings.Count > 0)
                await File.WriteAllLinesAsync(Path.Combine(dir, SkippedFileName), Warnings, ct);
            await File.WriteAllTextAsync(marker, info.Version, ct);
        }
        catch
        {
            // Yarım kalan kurulumu temizle, bir sonraki açılışta baştan denensin.
            try { Directory.Delete(dir, recursive: true); } catch { /* yoksay */ }
            throw;
        }
        // WebView2 kurulumu başarısız olursa indirilen istemci silinmez; bir sonraki başlatmada yalnızca bu adım yeniden denenir.
        await EnsureWebView2RuntimeAsync(dir, progress, ct);

        progress?.Report(new InstallProgress(UiLocalization.FormatKey("Status_InstallComplete", info.Version), 100, InstallPhase.Installing));
        try { Directory.Delete(tmp, recursive: true); } catch { /* cache cleanup is best-effort */ }
        CleanupOldVersions(Path.GetFileName(dir));
        return exe;
    }

    private static async Task EnsureWebView2RuntimeAsync(
        string versionDir, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        if (IsWebView2RuntimeInstalled()) return;

        var installer = Path.Combine(versionDir, "WebView2RuntimeInstaller", "MicrosoftEdgeWebview2Setup.exe");
        if (!File.Exists(installer))
            throw new FileNotFoundException("WebView2 Runtime bulunamadı ve Roblox paketindeki kurucu eksik.", installer);

        // MD5 yalnızca indirmenin bozulmadığını gösterir; çalıştırmadan önce Microsoft imzası da doğrulanır.
        AuthenticodeVerifier.EnsureMicrosoftSigned(installer);

        progress?.Report(new InstallProgress("WebView2 Runtime kuruluyor…", 99, InstallPhase.Installing));
        var startInfo = new ProcessStartInfo(installer)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(installer)!,
        };
        startInfo.ArgumentList.Add("/silent");
        startInfo.ArgumentList.Add("/install");

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("WebView2 Runtime kurucusu başlatılamadı.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("WebView2 Runtime kurulumu 5 dakika içinde tamamlanmadı.");
        }

        if (process.ExitCode is not (0 or 3010) || !IsWebView2RuntimeInstalled())
            throw new InvalidOperationException(UiLocalization.FormatKey("Error_WebView2Exit", process.ExitCode));
    }

    private static bool IsWebView2RuntimeInstalled()
    {
        const string clientKey = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        var machinePaths = new[]
        {
            $@"SOFTWARE\WOW6432Node\{clientKey}",
            $@"SOFTWARE\{clientKey}",
        };
        foreach (var path in machinePaths)
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path);
            if (HasInstalledVersion(key?.GetValue("pv") as string)) return true;
        }

        using var userKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\{clientKey}");
        return HasInstalledVersion(userKey?.GetValue("pv") as string);
    }

    private static bool HasInstalledVersion(string? value) =>
        Version.TryParse(value, out var version) && version > new Version(0, 0, 0, 0);

    // Kullanıcı kurulum klasörü olarak resmi Roblox'un klasörünü de seçebilir; oradaki istemci ve Studio silinmemeli.
    private static bool IsInstalledByPieStrap(string versionDir) =>
        File.Exists(Path.Combine(versionDir, CompleteFileName)) || File.Exists(Path.Combine(versionDir, OwnerFileName));

    // Çalışan bir Roblox istemcisi varsa hiçbir şey silinmez.
    private void CleanupOldVersions(string keepFolder)
    {
        try
        {
            if (Process.GetProcessesByName("RobloxPlayerBeta").Length > 0) return;

            foreach (var d in Directory.GetDirectories(_versionsRoot).Where(IsInstalledByPieStrap))
            {
                if (Path.GetFileName(d).Equals(keepFolder, StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(d, recursive: true); } catch { /* yoksay */ }
            }
        }
        catch { /* temizlik başarısız olursa sorun değil */ }
    }

    private void CleanupStaleDownloadCaches(string keepGuid)
    {
        var cacheRoot = Path.Combine(_versionsRoot, ".downloads");
        if (!Directory.Exists(cacheRoot)) return;
        foreach (var cacheDir in Directory.GetDirectories(cacheRoot))
        {
            if (Path.GetFileName(cacheDir).Equals(keepGuid, StringComparison.OrdinalIgnoreCase)) continue;
            try { Directory.Delete(cacheDir, recursive: true); }
            catch (Exception ex) { AppLog.Write("Eski Roblox indirme önbelleği temizlenemedi.", ex); }
        }
    }

    // Manifest biçimi: ilk satır "v0", sonra her paket için 4 satır:
    // ad, md5, sıkıştırılmış boyut, açılmış boyut
    internal static List<(string Name, string Md5, long Size, long Unpacked)> ParseManifest(string text)
    {
        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        var result = new List<(string, string, long, long)>();
        for (int i = 1; i + 3 < lines.Length; i += 4)
        {
            long.TryParse(lines[i + 2].Trim(), out var size);
            long.TryParse(lines[i + 3].Trim(), out var unpacked);
            result.Add((lines[i].Trim(), lines[i + 1].Trim(), size, unpacked));
        }
        return result;
    }

    private async Task DownloadAsync(string url, string path, CancellationToken ct, Action<int>? onBytes = null)
    {
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(path);

        var buffer = new byte[81920];
        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            onBytes?.Invoke(read);
        }
    }

    private async Task DownloadWithRetriesAsync(
        string url, string partialPath, string finalPath, string expectedMd5, string packageName,
        CancellationToken ct, Action<int>? onBytes = null,
        IProgress<InstallProgress>? progress = null, Func<double>? currentPercent = null)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            long attemptBytes = 0;
            try
            {
                if (File.Exists(partialPath)) File.Delete(partialPath);
                await DownloadAsync(url, partialPath, ct, bytes =>
                {
                    attemptBytes += bytes;
                    onBytes?.Invoke(bytes);
                });
                VerifyMd5(partialPath, expectedMd5, packageName);
                File.Move(partialPath, finalPath, overwrite: true);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                if (File.Exists(partialPath)) File.Delete(partialPath);
                throw;
            }
            catch (Exception ex) when (attempt < maxAttempts && ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
            {
                if (attemptBytes > 0) onBytes?.Invoke(-(int)Math.Min(int.MaxValue, attemptBytes));
                if (File.Exists(partialPath)) File.Delete(partialPath);
                AppLog.Write($"Paket indirme denemesi {attempt}/{maxAttempts} başarısız: {packageName}", ex);
                progress?.Report(new InstallProgress(
                    UiLocalization.FormatKey("Status_RetryingPackage", attempt + 1, maxAttempts),
                    currentPercent?.Invoke() ?? 0, InstallPhase.Downloading));
                await Task.Delay(TimeSpan.FromMilliseconds(500 * Math.Pow(2, attempt - 1)), ct);
            }
            catch
            {
                if (File.Exists(partialPath)) File.Delete(partialPath);
                throw;
            }
        }
    }

    /// <summary>Kurulu sürümün etiketini (ör. "version-abc...") yerel olarak okur; kurulu değilse null.</summary>
    public string? GetInstalledVersion()
    {
        try
        {
            var dir = new DirectoryInfo(_versionsRoot).GetDirectories()
                .Where(d => File.Exists(Path.Combine(d.FullName, CompleteFileName)) &&
                            File.Exists(Path.Combine(d.FullName, "RobloxPlayerBeta.exe")))
                .OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault();
            if (dir is null) return null;
            var v = File.ReadAllText(Path.Combine(dir.FullName, CompleteFileName)).Trim();
            return string.IsNullOrEmpty(v) ? dir.Name : v;
        }
        catch { return null; }
    }

    public string? GetInstalledExecutablePath() => FindInstalledExe();

    private string? FindInstalledExe()
    {
        try
        {
            return new DirectoryInfo(_versionsRoot).GetDirectories()
                .Where(d => File.Exists(Path.Combine(d.FullName, CompleteFileName)) &&
                            File.Exists(Path.Combine(d.FullName, "RobloxPlayerBeta.exe")))
                .OrderByDescending(d => d.LastWriteTimeUtc)
                .Select(d => Path.Combine(d.FullName, "RobloxPlayerBeta.exe"))
                .FirstOrDefault();
        }
        catch { return null; }
    }

    public async Task<string> GetLatestVersionAsync(CancellationToken ct = default)
    {
        var info = await GetClientVersionAsync(ct)
                   ?? throw new InvalidOperationException("Roblox sürüm bilgisi alınamadı.");
        return info.Version;
    }

    /// <summary>Kurulu tüm sürümleri kilit altında siler (Onar). Roblox çalışıyorsa false döner.</summary>
    public async Task<bool> RemoveAllInstalledAsync(CancellationToken ct = default)
    {
        await using var installLock = await AcquireInstallLockAsync(ct);
        return await Task.Run(() =>
        {
            if (Process.GetProcessesByName("RobloxPlayerBeta").Length > 0) return false;
            foreach (var d in Directory.GetDirectories(_versionsRoot).Where(IsInstalledByPieStrap))
                Directory.Delete(d, recursive: true);
            var downloads = Path.Combine(_versionsRoot, ".downloads");
            if (Directory.Exists(downloads)) Directory.Delete(downloads, recursive: true);
            return true;
        }, ct);
    }

    private static void VerifyMd5(string path, string expected, string name)
    {
        using var md5 = MD5.Create();
        using var fs = File.OpenRead(path);
        var actual = Convert.ToHexString(md5.ComputeHash(fs));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(UiLocalization.FormatKey("Error_PackageHash", name));
    }

    internal static void ExtractZip(string zipPath, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        var root = Path.GetFullPath(targetDir);

        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            var rel = entry.FullName.Replace('\\', '/');
            if (rel.EndsWith('/')) continue; // klasör girişi

            var dest = Path.GetFullPath(Path.Combine(targetDir, rel));

            // Zip-slip koruması: hedef klasörün dışına yazmayı engelle.
            var relativeDest = Path.GetRelativePath(root, dest);
            if (Path.IsPathRooted(relativeDest) || relativeDest == ".." ||
                relativeDest.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                relativeDest.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException(UiLocalization.FormatKey("Error_UnsafeZip", entry.FullName));

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
        }
    }
}
