using System.Diagnostics;
using System.Text.RegularExpressions;

namespace PieStrap.Services;

public static class RobloxLauncher
{
    private static readonly Regex PlaceIdInRobloxUri = new(
        @"(?:^|[?&+])placeId(?:=|:)(?<id>[0-9]{1,20})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    /// <summary>
    /// Oyuna girmeden masaüstü uygulamasını açan resmi başlatma bağlantısı. Roblox'un kendi başlatıcısı
    /// da bunu RobloxPlayerBeta.exe'ye ilk argüman olarak verir.
    /// </summary>
    public const string DesktopAppUri = "roblox-player:1+launchmode:app";

    /// <summary>
    /// Uygulamanın ana ekranını veya <paramref name="placeId"/> verildiyse oyunu belli bir hesapla açan, sitedekiyle aynı biçimde bağlantı. Bilet tek kullanımlıktır ve kısa sürede geçersiz olur;
    /// günlüğe veya diske yazılmamalıdır. Beklenmeyen karakter içeren bilet reddedilir.
    /// </summary>
    public static string? UriForTicket(string? ticket, DateTimeOffset now, string? placeId = null, string? jobId = null)
    {
        if (ticket is not { Length: > 0 and <= 6000 } || !ticket.All(c => char.IsAsciiLetterOrDigit(c) || "-_.+/=~:".Contains(c)) ||
            placeId is not null && !DesktopShortcutService.IsValidPlaceId(placeId) ||
            jobId is not null && !Guid.TryParseExact(jobId, "D", out _)) return null;
        var sign = $"+gameinfo:{Uri.EscapeDataString(ticket)}+launchtime:{now.ToUnixTimeMilliseconds()}";
        return placeId is null ? DesktopAppUri + sign : "roblox-player:1+launchmode:play" + sign + "+placelauncherurl:" +
            Uri.EscapeDataString($"https://www.roblox.com/Game/PlaceLauncher.ashx?request={(jobId is null ? "RequestGame" : "RequestGameJob")}&placeId={placeId}" +
                (jobId is null ? "" : $"&gameId={jobId}") + "&isPlayTogetherGame=false");
    }

    public static bool IsRobloxUri(string value) =>
        value.Length is > 0 and <= 8192 &&
        (value.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase) ||
         value.StartsWith("roblox:", StringComparison.OrdinalIgnoreCase));

    /// <summary>Extracts a placeId from Roblox's protocol launch URI, including nested launcher URLs.</summary>
    public static bool TryGetPlaceId(string uri, out string placeId)
    {
        placeId = string.Empty;
        if (!IsRobloxUri(uri)) return false;

        string decoded;
        try { decoded = Uri.UnescapeDataString(uri); }
        catch (UriFormatException) { decoded = uri; }
        var match = PlaceIdInRobloxUri.Match(decoded);
        if (!match.Success || !DesktopShortcutService.IsValidPlaceId(match.Groups["id"].Value)) return false;
        placeId = match.Groups["id"].Value;
        return true;
    }

    /// <summary>Resmi istemciyi, verilen bağlantıyı olduğu gibi argüman yaparak başlatır; beklemez (kabuk kullanılmaz).</summary>
    public static void Start(string robloxExe, string uri)
    {
        var psi = new ProcessStartInfo(robloxExe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(robloxExe)!,
        };
        psi.ArgumentList.Add(uri);
        Process.Start(psi)?.Dispose();
    }

    /// <summary>Starts the client and waits until its main window appears or startup ends, keeping launch coordination in effect.</summary>
    public static async Task StartAndWaitForMainWindowAsync(
        string robloxExe, string uri, CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo(robloxExe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(robloxExe)!,
        };
        psi.ArgumentList.Add(uri);
        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Roblox işlemi başlatılamadı.");

        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                process.Refresh();
                if (process.HasExited || process.MainWindowHandle != IntPtr.Zero) return;
            }
            catch (InvalidOperationException) { return; }
            await Task.Delay(100, cancellationToken);
        }
    }

    // Dosya kullanılır: başlatmayı izleyen ayrı bir PieStrap süreci de görebilsin.
    private static string IntentionalExitPath => Path.Combine(AppPaths.BaseDir, "intentional-exit");

    public static void MarkIntentionalExit(int processId)
    {
        try { File.WriteAllText(IntentionalExitPath, processId.ToString()); }
        catch (Exception ex) { AppLog.Write("Kasıtlı kapatma işaretlenemedi.", ex); }
    }

    private static bool IsIntentionalExit(int processId)
    {
        try { return File.Exists(IntentionalExitPath) && File.ReadAllText(IntentionalExitPath) == processId.ToString(); }
        catch (IOException) { return false; }
    }

    private const int MaxRetries = 5;

    /// <summary>
    /// Başlatır ve Roblox'un penceresi gelince döner. Dönen görev ilk 30 saniyeyi arka planda izler; hata koduyla kapanırsa yeniden dener.
    /// </summary>
    public static Task<Task> StartWithCrashRecoveryAsync(
        string robloxExe, string uri, Action<string>? report = null, CancellationToken cancellationToken = default) =>
        StartWatchedAsync(robloxExe, uri, 0, report, cancellationToken);

    private static async Task<Task> StartWatchedAsync(string robloxExe, string uri, int retries, Action<string>? report, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var psi = new ProcessStartInfo(robloxExe)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(robloxExe)!,
            };
            psi.ArgumentList.Add(uri);
            var process = Process.Start(psi)
                ?? throw new InvalidOperationException("Roblox işlemi başlatılamadı.");
            var deadline = DateTime.UtcNow.AddSeconds(30);
            var watched = false;
            try
            {
                report?.Invoke(retries == 0 ? UiLocalization.Translate("Roblox açılıyor...")
                    : UiLocalization.FormatKey("Status_RobloxRestarted", retries, MaxRetries));
                while (!process.HasExited && process.MainWindowHandle == IntPtr.Zero && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(100, cancellationToken);
                    process.Refresh();
                }
                if (!process.HasExited)
                {
                    watched = true;
                    return WatchAsync(process, deadline, robloxExe, uri, retries, report);
                }
                if (!Crashed(process)) return Task.CompletedTask;
            }
            finally { if (!watched) process.Dispose(); }

            if (retries >= MaxRetries)
                throw new InvalidOperationException("Roblox art arda 5 kez erken kapandı. Yeniden başlatma sınırına ulaşıldı.");
            report?.Invoke(UiLocalization.FormatKey("Status_RobloxRetryScheduled", ++retries, MaxRetries));
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }

    /// <summary>Pencere geldikten sonraki kısım; kimse beklemediği için hatayı kendisi yazar.</summary>
    private static async Task WatchAsync(Process process, DateTime deadline, string robloxExe, string uri, int retries, Action<string>? report)
    {
        try
        {
            using (process)
            {
                var left = deadline - DateTime.UtcNow;
                var exited = process.WaitForExitAsync();
                if (await Task.WhenAny(exited, Task.Delay(left > TimeSpan.Zero ? left : TimeSpan.Zero)) != exited || !Crashed(process)) return;
            }
            if (retries >= MaxRetries) return;
            report?.Invoke(UiLocalization.FormatKey("Status_RobloxRetryScheduled", ++retries, MaxRetries));
            await Task.Delay(TimeSpan.FromSeconds(2));

            Task next;
            await using (await RobloxLaunchLockService.AcquireAsync())
            {
                // Kullanıcı bu arada kendisi (ör. başka hesapla) açtıysa ona karışılmaz.
                if (Process.GetProcessesByName(Path.GetFileNameWithoutExtension(robloxExe)).Length > 0) return;
                next = await StartWatchedAsync(robloxExe, uri, retries, report, default);
            }
            await next;
        }
        catch (Exception ex) { AppLog.Write("Erken kapanan Roblox yeniden başlatılamadı.", ex); }
    }

    private static bool Crashed(Process process)
    {
        if (process.ExitCode == 0 || IsIntentionalExit(process.Id)) return false;
        AppLog.Write($"Roblox erken kapandı (çıkış kodu {process.ExitCode}).");
        return true;
    }
}
