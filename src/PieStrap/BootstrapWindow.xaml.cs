using System.Windows;
using System.Windows.Input;
using System.Diagnostics;
using System.Runtime.InteropServices;
using PieStrap.Models;
using PieStrap.Services;

namespace PieStrap;

public partial class BootstrapWindow : Window
{
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    private readonly string _uri;
    private readonly CancellationTokenSource _cts = new();
    private readonly AppSettings _settings;
    private readonly string? _settingsWarning;
    private bool _failed;

    public BootstrapWindow(string uri)
    {
        var settingsService = new SettingsService();
        _settings = settingsService.Load();
        UiLocalization.SetLanguage(_settings.Language);
        _settingsWarning = settingsService.LoadWarning is null ? null
            : settingsService.LoadWarningBackupFailed
                ? UiLocalization.Translate("Ayar dosyası okunamadı. Özgün dosyanın üzerine yazılmadı; yedek oluşturulamadı.")
                : UiLocalization.FormatKey("Status_SettingsBackupCreated", settingsService.LoadWarningBackupPath ?? string.Empty);
        App.ApplyAppearance(_settings.Theme, _settings.AccentColor);
        InitializeComponent();
        _uri = uri;
        if (_settingsWarning is not null) { ErrorText.Text = _settingsWarning; ErrorText.Visibility = Visibility.Visible; }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_failed) { Close(); return; }
        StatusText.Text = UiLocalization.Translate("Durduruluyor…");
        CancelButton.IsEnabled = false;
        _cts.Cancel();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = _settings;

            var service = new RobloxVersionService(AppHttp.Shared, AppPaths.ResolveInstallRoot(settings.InstallDir));
            var progress = new Progress<InstallProgress>(p =>
            {
                StatusText.Text = UiLocalization.Translate(p.Status);
                Bar.Value = p.Percent;
            });

            var robloxExe = await service.EnsureLatestInstalledAsync(progress, _cts.Token);
            await using var launchLock = await RobloxLaunchLockService.AcquireAsync(_cts.Token);

            if (settings.ApplyFastFlagsOnLaunch)
            {
                var flagService = new FastFlagService();
                var profileName = RobloxLauncher.TryGetPlaceId(_uri, out var placeId)
                    ? flagService.ResolveProfileForGame(settings, placeId)
                    : settings.ActiveFastFlagProfile;
                flagService.ApplyFlags(robloxExe, flagService.BuildEffectiveFlags(settings, profileName));
            }
            else
            {
                new FastFlagService().RemoveFlags(robloxExe);
            }

            var versionDir = Path.GetDirectoryName(robloxExe);
            if (!string.IsNullOrEmpty(versionDir) && Process.GetProcessesByName("RobloxPlayerBeta").Length == 0)
                new ModService().ApplyMods(versionDir, settings);

            if (settings.AutoRestartOnCrash)
            {
                StatusText.Text = UiLocalization.Translate("Roblox açılıyor; ilk 30 saniye çökme kontrolü yapılacak...");
                await RobloxLauncher.StartWithCrashRecoveryAsync(robloxExe, _uri, status => StatusText.Text = UiLocalization.Translate(status), _cts.Token);
            }
            else
            {
                StatusText.Text = UiLocalization.Translate("Roblox açılıyor...");
                await RobloxLauncher.StartAndWaitForMainWindowAsync(robloxExe, _uri, _cts.Token);
            }
            ReturnToLauncher();
        }
        catch (OperationCanceledException)
        {
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            AppLog.Write("Bootstrap launch failed", ex);
            _failed = true;
            StatusText.Text = UiLocalization.Translate("Roblox başlatılamadı.");
            ErrorText.Text = UiLocalization.Translate(ex.Message);
            ErrorText.Visibility = Visibility.Visible;
            CancelButton.Content = UiLocalization.Translate("Kapat");
            CancelButton.IsEnabled = true;
        }
    }

    private void ReturnToLauncher()
    {
        var launcherAlreadyOpen = false;
        foreach (var process in Process.GetProcessesByName("PieStrap").Concat(Process.GetProcessesByName("FStrap")))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId) continue;
                try
                {
                    var hwnd = process.MainWindowHandle;
                    if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect) &&
                        rect.Right - rect.Left >= 800 && rect.Bottom - rect.Top >= 550)
                    {
                        launcherAlreadyOpen = true;
                        break;
                    }
                }
                catch (Exception ex) { AppLog.Write("Açık PieStrap penceresi kontrol edilemedi.", ex); }
            }
        }

        if (launcherAlreadyOpen)
        {
            Application.Current.Shutdown(0);
            return;
        }

        var mainWindow = new MainWindow();
        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }
}
