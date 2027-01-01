using System.Diagnostics;
using System.Windows;
using PieStrap.Services;

namespace PieStrap;

/// <summary>PieStrap'in kendi güncellemesi: haber verme, indirme ekranı ve yeni sürüme geçiş.</summary>
public partial class MainWindow
{
    private int _appUpdateCheckStarted;
    private readonly System.Windows.Threading.DispatcherTimer _appUpdateTimer = new() { Interval = TimeSpan.FromHours(4) };
    private Uri? _appUpdateReleaseUri;
    private AppUpdate? _availableAppUpdate;
    private bool _appUpdateDownloading;
    private CancellationTokenSource? _appUpdateCts;

    private async Task CheckForAppUpdateAsync()
    {
        if (!_settings.CheckForUpdates || Interlocked.Exchange(ref _appUpdateCheckStarted, 1) != 0) return;

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var update = await new AppUpdateService(AppHttp.Shared)
                .GetAvailableUpdateAsync(AppInfo.Version, timeout.Token);
            if (update is null || !IsLoaded || _appUpdateDownloading || update.Version == _availableAppUpdate?.Version) return;

            _availableAppUpdate = update;
            _appUpdateReleaseUri = update.ReleaseUri;
            ShowAppUpdate();
            AppUpdatePanel.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            AppLog.Write("PieStrap güncelleme bilgisi alınamadı.", ex);
        }
        finally { Volatile.Write(ref _appUpdateCheckStarted, 0); }
    }

    private void CheckForUpdates_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.CheckForUpdates = CheckForUpdatesCheck.IsChecked == true;
        SaveSettingsNow();
        _ = CheckForAppUpdateAsync();
    }

    private void ShowAppUpdate()
    {
        if (_availableAppUpdate is not { } update) return;
        AppUpdateText.Text = UiLocalization.FormatKey("AppUpdate_Available", update.Version);
        if (update.CanSelfUpdate) AppUpdateDownloadButton.Content = UiLocalization.TranslateKey("AppUpdate_InstallNow");
    }

    private void AppUpdateReleaseNotes_Click(object sender, RoutedEventArgs e)
    {
        if (_appUpdateReleaseUri is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(_appUpdateReleaseUri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Write("PieStrap sürüm sayfası açılamadı.", ex);
        }
    }

    private async void AppUpdateDownload_Click(object sender, RoutedEventArgs e)
    {
        if (_availableAppUpdate is not { CanSelfUpdate: true } update) { AppUpdateReleaseNotes_Click(sender, e); return; }
        var exe = Environment.ProcessPath;
        var portable = update.PortableAssetUri is not null && PortableUpdate.CanReplace(exe);
        await RunAppUpdateAsync(
            (progress, ct) => new AppUpdateService(AppHttp.Shared).DownloadVerifiedAsync(update, Path.Combine(AppPaths.BaseDir, "updates"), portable, progress, ct),
            async path =>
            {
                if (portable)
                {
                    using var next = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false, ArgumentList = { PortableUpdate.Argument, exe! } });
                    await WaitForWindowAsync(next);
                    Close();
                    return;
                }
                // Kurulum bu klasörden açıldığını görünce soru sormadan günceller ve yeni sürümü açar.
                using var setup = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                await WaitForWindowAsync(setup);
                Close();
            });
    }

    /// <param name="download">Doğrulanmış kurulum dosyasını indirir ve yolunu döndürür.</param>
    private async Task RunAppUpdateAsync(Func<IProgress<double>, CancellationToken, Task<string>> download, Func<string, Task> open)
    {
        if (_appUpdateDownloading) return;
        _appUpdateDownloading = true;
        using var cts = _appUpdateCts = new CancellationTokenSource();
        void Cancel() => cts.Cancel();
        Closed += CancelOnClose;
        AppUpdateScreen.CancelRequested += Cancel;
        try
        {
            // Geçiş sürerken indirme de başlar; bekletmez.
            var shown = AppUpdateScreen.ShowAsync();
            var downloading = download(new Progress<double>(AppUpdateScreen.Report), cts.Token);
            await Task.WhenAny(shown, downloading);
            if (!downloading.IsFaulted) await shown;
            UpdateWallpaperPlayback(); // görünmeyen arka plan boşuna oynamasın
            var setupPath = await downloading;
            await AppUpdateScreen.FillAsync();
            cts.Token.ThrowIfCancellationRequested();
            await open(setupPath);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            await AppUpdateScreen.HideAsync();
        }
        catch (Exception ex)
        {
            AppLog.Write("PieStrap otomatik güncellemesi başarısız oldu.", ex);
            SetStatusKey("Status_AppUpdateFailed");
            await AppUpdateScreen.HideAsync();
        }
        finally
        {
            Closed -= CancelOnClose;
            AppUpdateScreen.CancelRequested -= Cancel;
            _appUpdateCts = null;
            _appUpdateDownloading = false;
            UpdateWallpaperPlayback();
        }
    }

    private void CancelOnClose(object? sender, EventArgs e) => _appUpdateCts?.Cancel();

    /// <summary>Açılan programın penceresi görünene kadar bekler; arada boş masaüstü kalmaz.</summary>
    internal static async Task WaitForWindowAsync(Process? process, int tries = 60)
    {
        for (var i = 0; process is not null && i < tries; i++)
        {
            await Task.Delay(100);
            process.Refresh();
            if (process.HasExited || process.MainWindowHandle != IntPtr.Zero) return;
        }
    }
}
