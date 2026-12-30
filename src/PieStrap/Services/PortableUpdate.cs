using System.Diagnostics;

namespace PieStrap.Services;

/// <summary>
/// Kurulmadan kullanılan tek dosyalık PieStrap'in güncellemesi. Çalışan exe kendi üstüne yazamaz; indirilen yeni sürüm
/// "--replace" ile açılır, eskisi kapanınca onun yerine geçer ve oradan başlar.
/// </summary>
internal static class PortableUpdate
{
    public const string Argument = "--replace";

    /// <summary>Kurulu kopyanın dosyaları yanındadır, tek dosyalık kopyanın değildir.</summary>
    public static bool CanReplace(string? exe)
    {
        if (string.IsNullOrEmpty(exe) || Path.GetDirectoryName(exe) is not { } folder || File.Exists(Path.Combine(folder, "PieStrap.dll"))) return false;
        try
        {
            using (new FileStream(exe + ".new", FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static async Task<Process?> RunAsync(string source, string target)
    {
        try { await ReplaceAsync(source, target, TimeSpan.FromSeconds(20)); }
        catch (Exception ex) { AppLog.Write("PieStrap.exe yenilenemedi; eski sürüm açılıyor.", ex); }
        return Process.Start(new ProcessStartInfo(target) { UseShellExecute = false });
    }

    internal static async Task ReplaceAsync(string source, string target, TimeSpan timeout)
    {
        var next = target + ".new";
        try
        {
            await Task.Run(() => File.Copy(source, next, overwrite: true));
            for (var until = DateTime.UtcNow + timeout; ;)
            {
                try { File.Move(next, target, overwrite: true); return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && DateTime.UtcNow < until) { await Task.Delay(100); }
            }
        }
        finally { File.Delete(next); }
    }
}
