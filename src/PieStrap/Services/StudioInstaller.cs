using System.Net.Http;

namespace PieStrap.Services;

/// <summary>Roblox Studio'nun resmi kurucusunu Roblox'un kendi sunucusundan indirir; imzası Roblox'a ait değilse dosyayı siler.</summary>
internal static class StudioInstaller
{
    public const string Url = "https://setup.rbxcdn.com/RobloxStudioInstaller.exe";
    // Kurucu yaklaşık 14 MB'dir; beklenmedik büyüklükte bir dosya diski doldurmasın.
    private const long MaxBytes = 200L * 1024 * 1024;

    public static async Task<string> DownloadAsync(HttpClient http, string folder, IProgress<InstallProgress>? progress, CancellationToken ct, Action<string>? verify = null)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "RobloxStudioInstaller.exe");
        try
        {
            using (var response = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = File.Create(path);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    if ((done += read) > MaxBytes) throw new InvalidDataException("Studio kurucusu beklenenden büyük.");
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    progress?.Report(new InstallProgress("", total > 0 ? 100.0 * done / total : 0, InstallPhase.Downloading, done, total));
                }
            }
            await Task.Run(() => (verify ?? AuthenticodeVerifier.EnsureRobloxSigned)(path), ct);
            return path;
        }
        catch
        {
            Delete(path);
            throw;
        }
    }

    public static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Studio kurucusu silinemedi.", ex); }
    }
}
