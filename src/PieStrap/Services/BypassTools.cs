using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PieStrap.Services;

public enum ToolState { NotInstalled, Stopped, Running, Unknown }

/// <summary>Bağlantı penceresindeki araçların ortak parçaları.</summary>
internal static class BypassTools
{
    internal static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

    /// <summary>Betiği yönetici olarak çalıştırır; onay yalnızca bu işlem için istenir, PieStrap yükseltilmez.</summary>
    internal static async Task<bool> RunElevatedAsync(string script)
    {
        // Betik dosyaya yazılmaz: yönetici olarak çalışmadan önce değiştirilemesin.
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(
            "$ErrorActionPreference='Stop'\ntry {\n" + script + "\nexit 0 } catch { exit 1 }"));
        try
        {
            using var process = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -EncodedCommand " + encoded)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            })!;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (Win32Exception) { return false; } // yönetici onayı reddedildi
    }

    /// <summary>Komutu görünmeden çalıştırır. Süre dolarsa ya da başlatılamazsa çıkış kodu -1 olur.</summary>
    internal static async Task<(int Code, string Output)> RunHiddenAsync(string exe, string arguments)
    {
        Process? process = null;
        try
        {
            process = Process.Start(new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            process.StandardInput.Close(); // soru sorarsa beklemesin
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output + await error);
        }
        catch (Exception ex) when (ex is Win32Exception or OperationCanceledException or IOException)
        {
            try { process?.Kill(); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            AppLog.Write($"{Path.GetFileName(exe)} çalıştırılamadı.", ex);
            return (-1, "");
        }
        finally { process?.Dispose(); }
    }

    internal static async Task DownloadAsync(string url, string path, Action<int> progress)
    {
        using var response = await AppHttp.Shared.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        await using var source = await response.Content.ReadAsStreamAsync();
        await using var target = File.Create(path);
        var buffer = new byte[81920];
        long done = 0;
        var shown = -1;
        for (int read; (read = await source.ReadAsync(buffer)) > 0;)
        {
            await target.WriteAsync(buffer.AsMemory(0, read));
            done += read;
            var percent = total > 0 ? (int)(done * 100 / total) : 0;
            if (percent != shown) progress(shown = percent);
        }
    }

    internal static async Task<bool> HasHashAsync(string path, string sha256)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); return true; }
        catch (Win32Exception) { return false; } // onay reddedildi
    }

    internal static string NewTempFile(string extension) =>
        Path.Combine(Path.GetTempPath(), "piestrap-" + Guid.NewGuid().ToString("N") + extension);

    internal static void DeleteQuietly(string path)
    {
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>GoodbyeDPI Windows servisi. Yalnızca PieStrap'in kurduğu servis değiştirilir veya kaldırılır.</summary>
internal static class GoodbyeDpiService
{
    // Resmi ValdikSS sürümü. Hash sabittir: dosya değişirse kurulum durur.
    private const string Url =
        "https://github.com/ValdikSS/GoodbyeDPI/releases/download/0.2.3rc3/goodbyedpi-0.2.3rc3-2.zip";
    private const string Sha256 = "37f96b32d050dadcc930a639eba68e1ccd57ed5c04a5f77dfca908f01905a4c5";
    private const string Dns = " --dns-addr 77.88.8.8 --dns-port 1253 --dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253";

    /// <summary>Türkiye seçenekleri GoodbyeDPI-Turkey projesinin ayarlarıdır.</summary>
    internal static readonly (string NameKey, string Arguments)[] Presets =
    {
        ("Conn_General", "-9" + Dns),
        ("Conn_Turkey", "-5 --set-ttl 5" + Dns),
        ("Conn_TurkeyAlt1", "--set-ttl 3" + Dns),
        ("Conn_TurkeyAlt2", "-5" + Dns),
    };

    private static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PieStrap-GoodbyeDPI");

    private static string ExePath => Path.Combine(
        InstallDir, "goodbyedpi-0.2.3rc3-2", Environment.Is64BitOperatingSystem ? "x86_64" : "x86", "goodbyedpi.exe");

    private static string? ImagePath
    {
        get
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\GoodbyeDPI");
            return key?.GetValue("ImagePath") as string;
        }
    }

    internal static bool IsOurs => IsOurPath(ImagePath);

    internal static bool IsOurPath(string? imagePath) =>
        imagePath?.TrimStart('"').StartsWith(InstallDir + "\\", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Servisin şu an kullandığı seçenek; tanınmıyorsa -1.</summary>
    internal static int InstalledPreset => FindPreset(ImagePath);

    internal static int FindPreset(string? imagePath)
    {
        const string exe = "goodbyedpi.exe";
        var at = imagePath?.LastIndexOf(exe, StringComparison.OrdinalIgnoreCase) ?? -1;
        if (at < 0) return -1;
        var arguments = imagePath![(at + exe.Length)..].TrimStart('"').Trim();
        return Array.FindIndex(Presets, p => p.Arguments == arguments);
    }

    internal static Task<ToolState> QueryAsync() => QueryAsync("GoodbyeDPI");

    internal static async Task<ToolState> QueryAsync(string service)
    {
        var (code, output) = await BypassTools.RunHiddenAsync(Path.Combine(Environment.SystemDirectory, "sc.exe"), "query " + service);
        return ParseQuery(code, output);
    }

    internal static ToolState ParseQuery(int code, string output) =>
        code == 1060 ? ToolState.NotInstalled // servis yok
        // Durum numarası Windows dilinden bağımsızdır: 1 = durdu, 4 = çalışıyor.
        : Regex.IsMatch(output, @":\s*4\s+RUNNING") ? ToolState.Running
        : Regex.IsMatch(output, @":\s*1\s+STOPPED") ? ToolState.Stopped
        : ToolState.Unknown;

    private static string BinaryPath(int preset) => $"\"{ExePath}\" {Presets[preset].Arguments}";

    internal static async Task<bool> InstallAsync(int preset, Action<int> progress)
    {
        var temp = BypassTools.NewTempFile(".zip");
        try
        {
            await BypassTools.DownloadAsync(Url, temp, progress);
            // Önce yönetici klasörüne kopyalanır, hash oradaki kopyada doğrulanır.
            return await BypassTools.RunElevatedAsync($$"""
                if (Get-Service GoodbyeDPI -ErrorAction SilentlyContinue) { throw 'exists' }
                $dir = {{BypassTools.Quote(InstallDir)}}
                New-Item -ItemType Directory -Force $dir | Out-Null
                Copy-Item -LiteralPath {{BypassTools.Quote(temp)}} "$dir\dpi.zip" -Force
                if ((Get-FileHash "$dir\dpi.zip" -Algorithm SHA256).Hash -ne '{{Sha256}}') { throw 'hash' }
                Expand-Archive "$dir\dpi.zip" $dir -Force
                New-Service -Name GoodbyeDPI -BinaryPathName {{BypassTools.Quote(BinaryPath(preset))}} -StartupType Automatic | Out-Null
                Start-Service GoodbyeDPI
                """);
        }
        catch (Exception ex) { AppLog.Write("GoodbyeDPI kurulamadı.", ex); return false; }
        finally { BypassTools.DeleteQuietly(temp); }
    }

    /// <summary>Servisi başlatır. Seçenek verilirse (yalnızca bizim servis) önce ayarı değiştirir.</summary>
    internal static Task<bool> StartAsync(int? preset) => BypassTools.RunElevatedAsync(StartScript(preset));

    internal static string StartScript(int? preset) => preset is not int index ? "Start-Service GoodbyeDPI" : $$"""
        $path = {{BypassTools.Quote(BinaryPath(index))}}
        $service = Get-CimInstance Win32_Service -Filter "Name='GoodbyeDPI'"
        if ($service.PathName.TrimStart('"') -notlike ({{BypassTools.Quote(InstallDir)}} + '\*')) { throw 'foreign' }
        Stop-Service GoodbyeDPI -Force
        $result = Invoke-CimMethod -InputObject $service -MethodName Change -Arguments @{ PathName = $path }
        if ($result.ReturnValue -ne 0) { throw 'change' }
        Start-Service GoodbyeDPI
        """;

    internal static Task<bool> StopAsync() => BypassTools.RunElevatedAsync("Stop-Service GoodbyeDPI -Force");

    internal static Task<bool> RemoveAsync() => BypassTools.RunElevatedAsync($$"""
        Stop-Service GoodbyeDPI -Force -ErrorAction SilentlyContinue
        & sc.exe delete GoodbyeDPI | Out-Null
        & sc.exe stop WinDivert | Out-Null
        Start-Sleep -Seconds 2
        Remove-Item -LiteralPath {{BypassTools.Quote(InstallDir)}} -Recurse -Force
        """);
}

/// <summary>Cloudflare WARP; Cloudflare'in kendi komut satırı aracıyla yönetilir.</summary>
internal static class WarpService
{
    // Resmi Cloudflare paketi. Sonraki sürümlere WARP'ın kendi güncelleyicisi geçirir.
    private const string Url = "https://downloads.cloudflareclient.com/v1/download/windows/version/2026.9.4083.0";
    private const string Sha256 = "886a97433afffe0233ea61cff18d6893ebe1586df5a67db5d8075385db1e2c5e";

    private static string CliPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Cloudflare", "Cloudflare WARP", "warp-cli.exe");

    internal static bool IsInstalled => File.Exists(CliPath);

    private static Task<(int Code, string Output)> RunAsync(string arguments) => BypassTools.RunHiddenAsync(CliPath, arguments);

    internal static async Task<ToolState> QueryAsync()
    {
        if (!IsInstalled) return ToolState.NotInstalled;
        var (code, output) = await RunAsync("status");
        return ParseStatus(code, output);
    }

    internal static ToolState ParseStatus(int code, string output)
    {
        if (code != 0) return ToolState.Unknown;
        var match = Regex.Match(output, @"Status update:\s*(\w+)");
        return match.Groups[1].Value switch
        {
            "Connected" => ToolState.Running,
            "" => ToolState.Unknown,
            _ => ToolState.Stopped, // Disconnected, Connecting, Unable
        };
    }

    /// <summary>Kayıt yoksa ilk bağlantıdan önce Cloudflare koşullarının kabulü gerekir.</summary>
    internal static async Task<bool> IsRegisteredAsync() => IsInstalled && (await RunAsync("registration show")).Code == 0;

    internal static async Task<bool> InstallAsync(Action<int> progress)
    {
        var temp = BypassTools.NewTempFile(".msi");
        try
        {
            await BypassTools.DownloadAsync(Url, temp, progress);
            if (!await BypassTools.HasHashAsync(temp, Sha256)) throw new InvalidDataException("WARP paketinin özeti uyuşmuyor.");
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "PieStrap-Warp-" + Guid.NewGuid().ToString("N"));
            // Yönetici klasöründeki kopya yeniden doğrulanır: arada değiştirilen dosya kurulamasın.
            if (!await BypassTools.RunElevatedAsync($$"""
                $dir = {{BypassTools.Quote(dir)}}
                New-Item -ItemType Directory $dir | Out-Null
                try {
                    Copy-Item -LiteralPath {{BypassTools.Quote(temp)}} "$dir\warp.msi"
                    if ((Get-FileHash "$dir\warp.msi" -Algorithm SHA256).Hash -ne '{{Sha256}}') { throw 'hash' }
                    $setup = Start-Process "$env:SystemRoot\System32\msiexec.exe" -ArgumentList "/i `"$dir\warp.msi`" /qn /norestart" -Wait -PassThru
                    if ($setup.ExitCode -notin 0, 3010) { throw 'msi' }
                } finally { Remove-Item -LiteralPath $dir -Recurse -Force }
                """)) return false;
            // Servis kurulumdan hemen sonra yanıt vermeyebilir.
            for (var i = 0; i < 20; i++)
            {
                if ((await RunAsync("--accept-tos status")).Code == 0) return true;
                await Task.Delay(1000);
            }
            return false;
        }
        catch (Exception ex) { AppLog.Write("Cloudflare WARP kurulamadı.", ex); return false; }
        finally { BypassTools.DeleteQuietly(temp); }
    }

    /// <summary><paramref name="acceptTerms"/> yalnızca kullanıcı koşulları onayladıysa true olmalıdır.</summary>
    internal static async Task<bool> StartAsync(bool dnsOnly, bool acceptTerms)
    {
        var tos = acceptTerms ? "--accept-tos " : "";
        if (acceptTerms && (await RunAsync(tos + "registration show")).Code != 0 &&
            (await RunAsync(tos + "registration new")).Code != 0) return false;
        if ((await RunAsync(tos + "mode " + (dnsOnly ? "doh" : "warp"))).Code != 0) return false;
        if ((await RunAsync(tos + "connect")).Code != 0) return false;
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(1000);
            if (await QueryAsync() == ToolState.Running) return true;
        }
        return false;
    }

    internal static async Task<bool> StopAsync() => (await RunAsync("disconnect")).Code == 0;
}

/// <summary>
/// Zapret'in hazır ayarı yoktur ve antivirüsler engelleyebilir; PieStrap onu indirmez veya kurmaz.
/// Yalnızca resmî sayfayı açar ve kullanıcının kurduğu servisleri başlatıp durdurur.
/// </summary>
internal static class ZapretService
{
    internal const string DownloadPage = "https://github.com/bol-van/zapret-win-bundle";

    // Resmî paketin servisleri winws1 ve winws2, SplitWire-Turkey'inki zapret adını kullanır.
    private static readonly string[] ServiceNames = { "winws1", "winws2", "zapret" };

    internal static async Task<ToolState> QueryAsync() =>
        Combine(await Task.WhenAll(ServiceNames.Select(GoodbyeDpiService.QueryAsync)));

    internal static ToolState Combine(IReadOnlyCollection<ToolState> states) =>
        states.Contains(ToolState.Running) ? ToolState.Running
        : states.Contains(ToolState.Stopped) ? ToolState.Stopped
        : states.Contains(ToolState.Unknown) ? ToolState.Unknown
        : ToolState.NotInstalled;

    internal static Task<bool> StartAsync() => ForEachServiceAsync("Start-Service");

    internal static Task<bool> StopAsync() => ForEachServiceAsync("Stop-Service -Force");

    private static Task<bool> ForEachServiceAsync(string command) => BypassTools.RunElevatedAsync(
        $"Get-Service {string.Join(',', ServiceNames)} -ErrorAction SilentlyContinue | {command}");
}

/// <summary>SplitWire-Turkey kendi penceresiyle yönetilir; PieStrap yalnızca açar.</summary>
internal static class SplitWireService
{
    internal const string DownloadPage = "https://github.com/cagritaskn/SplitWire-Turkey/releases/latest";

    internal static string ExePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SplitWire-Turkey", "SplitWire-Turkey.exe");

    internal static bool IsInstalled => File.Exists(ExePath);

    internal static bool Open() => BypassTools.Open(IsInstalled ? ExePath : DownloadPage);
}
