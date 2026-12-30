using System.Diagnostics;
using System.Windows;

namespace PieStrap.Services;

/// <summary>PieStrap kaldırılırken ayarların da silinmesi. Yalnızca PieStrap'in kendi veri klasörüne dokunur; klipler ve elle seçilen Roblox klasörü kalır.</summary>
internal static class UserData
{
    public const string Argument = "--remove-data";
    public const string Delete = "delete", Keep = "keep";

    /// <summary>Pencere kapatılırsa veya Enter'a yanlışlıkla basılırsa hiçbir şey silinmez.</summary>
    public static bool Ask(Window? owner = null) =>
        Directory.Exists(AppPaths.BaseDir) &&
        AppDialog.Show(owner, UiLocalization.TranslateKey("Uninstall_DataPrompt"), UiLocalization.TranslateKey("Uninstall_DataTitle"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Delete", "Dlg_Keep") == MessageBoxResult.Yes;

    /// <summary>Kaldırma sırasında çağrılır. Seçim uygulamada yapıldıysa bir daha sorulmaz.</summary>
    public static async Task RunAsync(string? choice)
    {
        if (choice == Keep || !Directory.Exists(AppPaths.BaseDir)) return;
        if (choice != Delete && !Ask()) return;
        await CloseOthersAsync();
        if (!await DeleteAsync(AppPaths.BaseDir, TimeSpan.FromSeconds(8)))
            AppDialog.Show(null, UiLocalization.FormatKey("Uninstall_DataLeft", AppPaths.BaseDir), UiLocalization.TranslateKey("Uninstall_DataTitle"));
    }

    /// <returns>Klasör tamamen silindiyse true. Kapanmakta olan bir program dosyaları kısa süre daha tutabilir.</returns>
    internal static async Task<bool> DeleteAsync(string folder, TimeSpan timeout)
    {
        for (var until = DateTime.UtcNow + timeout; ;)
        {
            try
            {
                await Task.Run(() =>
                {
                    foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                        if (file.IsReadOnly) file.IsReadOnly = false;
                    Directory.Delete(folder, recursive: true);
                });
                return true;
            }
            catch (DirectoryNotFoundException) { return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow >= until) return false;
                await Task.Delay(300);
            }
        }
    }

    /// <summary>Açık kalan PieStrap kapanırken ayarları yeniden yazar; önce kapanması beklenir.</summary>
    private static async Task CloseOthersAsync()
    {
        foreach (var process in Process.GetProcessesByName("PieStrap"))
            using (process)
            {
                if (process.Id == Environment.ProcessId) continue;
                try
                {
                    if (!string.Equals(process.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try { await process.WaitForExitAsync(timeout.Token); }
                    catch (OperationCanceledException) { process.Kill(); await process.WaitForExitAsync(); }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { /* bu arada kapandı */ }
            }
    }
}
