using System.Diagnostics;
using System.Text;
using System.Windows;
using PieStrap.Models;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using PieStrap.Services;
using Microsoft.Win32;

namespace PieStrap;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly FastFlagService _fastFlagService = new();
    private readonly RobloxMultiInstanceService _multiInstanceService = new();
    private readonly AppSettings _settings;
    private readonly System.Windows.Threading.DispatcherTimer _settingsSaveDebounce = new()
    {
        Interval = TimeSpan.FromMilliseconds(400),
    };
    private readonly string _exePath = Environment.ProcessPath ?? string.Empty;
    private bool _loading;
    private CancellationTokenSource? _operationCts;
    // Açma, güncelleme ve onarma sırayla çalışır: biten işlem, sıradakinin _operationCts'ini silmesin.
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private string _lastStatus = string.Empty;
    private string? _lastStatusKey;
    private object?[] _lastStatusArguments = Array.Empty<object?>();
    private string? _installWarningPackages;

    private string InstallRoot => AppPaths.ResolveInstallRoot(_settings.InstallDir);

    public MainWindow()
    {
        _loading = true; // XAML başlatılırken tetiklenen olaylar ayarları ezmesin
        _settings = _settingsService.Load();
        _settings.Language ??= "tr";
        UiLocalization.SetLanguage(_settings.Language);
        App.ApplyAppearance(_settings);
        InitializeComponent();
        OperationPanel.CancelRequested += CancelOperation;
        InitLaunchMenu();
        StartServerTracking();
        _windowsNotifications.ConfigureTrayActions(
            () => Dispatcher.BeginInvoke(new Action(ShowFromTray)),
            () => Dispatcher.BeginInvoke(new Action(() => KillRoblox_Click(KillRobloxButton, new RoutedEventArgs()))));
        _windowsNotifications.UpdateTrayState(false, null, TimeSpan.Zero,
            TimeSpan.FromSeconds(Math.Max(0, _settings.TotalTrackedSeconds)), _settings.FastFlags?.Count ?? 0);
        TitleBar.Attach(this);
        InitNavigation();
        InitSharing();
        StatusBar.Visibility = Visibility.Collapsed;
        _settingsSaveDebounce.Tick += (_, _) => SaveSettingsNow();
        Loaded += (_, _) =>
        {
            if (_settingsService.LoadWarning is not null)
            {
                var message = _settingsService.LoadWarningBackupFailed
                    ? UiLocalization.Translate("Ayar dosyası okunamadı. Özgün dosyanın üzerine yazılmadı; yedek oluşturulamadı.")
                    : UiLocalization.FormatKey("Status_SettingsBackupCreated", _settingsService.LoadWarningBackupPath ?? string.Empty);
                MessageBox.Show(this, message, UiLocalization.Translate("PieStrap ayarları"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        Closed += async (_, _) =>
        {
            _multiInstanceService.Dispose();
            await CleanupLiveServicesAsync();
            Application.Current.Shutdown();
        };

        _loading = true;
        ApplyFlagsCheck.IsChecked = _settings.ApplyFastFlagsOnLaunch;
        ThemeBox.SelectedItem = ThemeBox.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == _settings.Theme);
        LanguageBox.SelectedItem = LanguageBox.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == _settings.Language);
        InitAppearance();
        RefreshLanguageQuickButton();
        LookupLocationCheck.IsChecked = _settings.LookupServerLocation;
        FinderCountriesCheck.IsChecked = _settings.ShowCountryBeforeJoin;
        AutoRestartCheck.IsChecked = _settings.AutoRestartOnCrash;
        MultiInstanceCheck.IsChecked = _settings.AllowMultipleInstances;
        ApplyMultiInstanceSetting(showWarningIfBlocked: false);
        FetchGameInfoCheck.IsChecked = _settings.FetchGameInfo;
        TrackGameActivityCheck.IsChecked = _settings.TrackGameActivity;
        ShowLiveStatusCheck.IsChecked = _settings.ShowLiveStatus;
        ShowPingOverlayCheck.IsChecked = _settings.ShowPingOverlay;
        PingOverlayPositionBox.SelectedValue = string.IsNullOrWhiteSpace(_settings.PingOverlayPosition) ? "BottomLeft" : _settings.PingOverlayPosition;
        PingOverlayPositionBox.IsEnabled = _settings.ShowPingOverlay;
        var musicSourceItem = MusicSourceBox.Items.OfType<System.Windows.Controls.ComboBoxItem>()
            .FirstOrDefault(i => (string?)i.Tag == _settings.MusicSourceApp)
            ?? MusicSourceBox.Items.OfType<System.Windows.Controls.ComboBoxItem>()
                .FirstOrDefault(i => (string?)i.Tag == "Spotify");
        MusicSourceBox.SelectedItem = musicSourceItem;
        _settings.MusicSourceApp = musicSourceItem?.Tag?.ToString() ?? "Spotify";
        ShowSpotifyToastCheck.IsChecked = _settings.ShowSpotifySongToast;
        ShowSpotifyOverlayCheck.IsChecked = _settings.ShowSpotifyOverlay;
        SpotifyOverlayPositionBox.SelectedValue = string.IsNullOrWhiteSpace(_settings.SpotifyOverlayPosition) ? "TopLeft" : _settings.SpotifyOverlayPosition;
        SpotifyOverlayPositionBox.IsEnabled = _settings.ShowSpotifyOverlay;
        SpotifyOverlayControlsCheck.IsChecked = _settings.SpotifyOverlayControls;
        SpotifyOverlayControlsCheck.IsEnabled = _settings.ShowSpotifyOverlay;
        EnableNotificationsCheck.IsChecked = _settings.EnableNotifications;
        EnableDiscordRpcCheck.IsChecked = _settings.EnableDiscordRpc;
        DiscordShowGameNameCheck.IsChecked = _settings.DiscordShowGameName;
        DiscordShowElapsedCheck.IsChecked = _settings.DiscordShowElapsed;
        DiscordShowServerRegionCheck.IsChecked = _settings.DiscordShowServerRegion;
        DiscordShowSpotifyCheck.IsChecked = _settings.DiscordShowSpotify;
        DiscordShowProfileCheck.IsChecked = _settings.DiscordShowProfile;
        DiscordShowPerfCheck.IsChecked = _settings.DiscordShowPerf;
        _settings.SavedAccountNames ??= new();
        _settings.FavoritePlaceIds ??= new();
        _settings.GameFastFlagProfiles ??= new();
        _settings.GameAccounts ??= new();
        _settings.GameSessions ??= new();
        _settings.ServerHistory ??= new();
        RegionBox.SelectedIndex = Math.Max(0, Array.IndexOf(Regions, _settings.PreferredRegion ?? ""));
        // Geçmiş her açılışta yenilenir; kara listedeki sunucular korunur.
        _settings.ServerHistory.RemoveAll(s => !s.Blocked);
        _settings.GamePlaytimeSeconds ??= new(StringComparer.Ordinal);
        _settings.BreakReminderMinutes = _settings.BreakReminderMinutes is 60 or 90 or 120 or 180
            ? _settings.BreakReminderMinutes : 120;
        SessionTrackerService.BackfillLifetimeGameTotals(_settings);
        BreakReminderCheck.IsChecked = _settings.BreakReminderEnabled;
        BreakReminderIntervalBox.SelectedValue = _settings.BreakReminderMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        BreakReminderIntervalBox.IsEnabled = _settings.BreakReminderEnabled;
        SaveAccountNamesCheck.IsChecked = _settings.SaveAccountNames;
        RefreshAccountProfilesUi();
        InitAntiAfk();
        InitAutoMute();
        InitClips();
        InitFlagsUi();
        InitModsUi();
        InitGameLook();
        RefreshSessionStatsUi();
        _loading = false;
        RefreshDiscordPreview();

        UpdateInstallDirText();
        RefreshRegistration();
        RefreshInstalledVersion();
        InitLiveTracking();
        InitNewYear();
        Loaded += async (_, _) => await LoadRecentPlacesAsync();
        Loaded += (_, _) => _ = CheckForAppUpdateAsync();

        if (!_settings.FirstRunCompleted) ShowWelcome();
    }

    internal void BringToFront() => ShowFromTray();

    private void ShowFromTray()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    // ---------- Ortak durum çubuğu ----------

    private void SetStatus(string text)
    {
        _lastStatusKey = null;
        _lastStatusArguments = Array.Empty<object?>();
        _lastStatus = text;
        RenderLastStatus();
    }

    private void SetStatusKey(string key, params object?[] arguments)
    {
        _lastStatusKey = key;
        _lastStatusArguments = arguments;
        _lastStatus = string.Empty;
        RenderLastStatus();
    }

    private void RenderLastStatus()
    {
        var rendered = _lastStatusKey is null
            ? UiLocalization.Translate(_lastStatus)
            : UiLocalization.FormatKey(_lastStatusKey, _lastStatusArguments);
        StatusText.Text = rendered;
        RefreshHomeStatus(rendered);
        UpdateStatusBar();
    }

    private bool HasStatusMessage => (!string.IsNullOrWhiteSpace(_lastStatus) || _lastStatusKey is not null) &&
        _lastStatus != "Hazır." && _lastStatusKey != UiLocalization.ResourceKey("Hazır.");

    // Ana ekranda alt çubuk gizli olduğundan, işlem bitince son durum mesajı kartın altında gösterilir.
    private void RefreshHomeStatus(string? renderedStatus = null)
    {
        var show = HasStatusMessage && OperationPanel.Visibility != Visibility.Visible;
        HomeStatusText.Text = renderedStatus ?? (_lastStatusKey is null
            ? UiLocalization.Translate(_lastStatus)
            : UiLocalization.FormatKey(_lastStatusKey, _lastStatusArguments));
        HomeStatusText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetInstallResult(string statusKey)
    {
        if (_installWarningPackages is null) SetStatusKey(statusKey);
        else SetStatusKey(statusKey == "Status_RobloxReady" ? "Status_RobloxReadyWithWarning" : "Status_RobloxLaunchedWithWarning", _installWarningPackages);
    }

    private void QueueSettingsSave()
    {
        _settingsSaveDebounce.Stop();
        _settingsSaveDebounce.Start();
    }

    private void SaveSettingsNow()
    {
        _settingsSaveDebounce.Stop();
        try { _settingsService.Save(_settings); }
        catch (Exception ex) { ShowError("Ayarlar kaydedilemedi", "Ayar kaydı", ex); }
    }

    private void HideProgress()
    {
        OperationPanel.Hide();
        LaunchButton.Visibility = Visibility.Visible;
        LaunchOptionsButton.Visibility = Visibility.Visible;
        RefreshHomeStatus();
    }

    private void ShowError(string status, string title, Exception ex)
    {
        AppLog.Write($"{title}: {status}", ex);
        var message = UiLocalization.TranslateKey(UiLocalization.ResourceKey("Beklenmeyen bir hata oluştu. Ayrıntılar günlük dosyasına yazıldı."));
        SetStatus(message);
        MessageBox.Show(this, message, UiLocalization.Translate(title), MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void SetBusy(bool busy, bool studio = false)
    {
        LaunchButton.IsEnabled = !busy;
        LaunchOptionsButton.IsEnabled = !busy;
        if (busy) UpdateButton.Visibility = Visibility.Collapsed; // bitince RefreshInstalledVersion gerekirse geri getirir
        InstallButton.IsEnabled = !busy;
        RepairButton.IsEnabled = !busy;
        if (busy)
        {
            OperationPanel.Start(studio);
            LaunchButton.Visibility = Visibility.Collapsed;
            LaunchOptionsButton.Visibility = Visibility.Collapsed;
            RefreshHomeStatus();
        }
    }

    // ---------- Gezinme ----------

    private void RefreshRegistration()
    {
        var status = ProtocolRegistrar.IsRegistered()
            ? "Aktif: tarayıcıdaki \"Oyna\" bağlantıları PieStrap üzerinden açılıyor."
            : "Pasif: Roblox bağlantıları şu an PieStrap'e yönlendirilmiyor.";
        RegStatusText.Content = UiLocalization.Translate(ProtocolRegistrar.IsRegistered() ? "Tarayıcı yönlendirmesi açık" : "Tarayıcı yönlendirmesi kapalı");
        SettingsRegStatusText.Text = UiLocalization.Translate(status);
    }

    private void UpdateInstallDirText() => InstallDirText.Text = InstallRoot;

    private async void SaveAccountNames_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var enableSaving = SaveAccountNamesCheck.IsChecked == true;
        if (!enableSaving && _settings.SavedAccountNames.Count > 0 &&
                MessageBox.Show(this, UiLocalization.Translate("Kaydedilmiş kullanıcı adları ve oturumlar bu cihazdan silinsin mi?"), UiLocalization.Translate("Kayıtlı hesap adları"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Delete") != MessageBoxResult.Yes)
        {
            _loading = true;
            SaveAccountNamesCheck.IsChecked = true;
            _loading = false;
            return;
        }

        _settings.SaveAccountNames = enableSaving;
        if (!_settings.SaveAccountNames)
        {
            _settings.SavedAccountNames.Clear();
            _settings.SelectedAccountName = null;
            _settings.GameAccounts.Clear();
            _avatarTried.Clear();
        }
        RefreshAccountProfilesUi();
        SaveSettingsNow();
        if (!enableSaving) await DeleteAccountSessionAsync(AccountSessions.Root);
    }

    private void RefreshAccountProfilesUi()
    {
        AccountProfilesPanel.Visibility = _settings.SaveAccountNames ? Visibility.Visible : Visibility.Collapsed;
        BuildAccountCards();
        ShowLaunchAccount();
        if (PageAccounts.IsSelected) _ = RefreshAvatarsAsync();
    }

    private async Task RemoveAccountAsync(string name)
    {
        if (MessageBox.Show(this, UiLocalization.FormatKey("Acc_RemoveAsk", name), UiLocalization.TranslateKey("Nav_Accounts"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, "Conn_Remove") != MessageBoxResult.Yes) return;
        _settings.SavedAccountNames.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(_settings.SelectedAccountName, name, StringComparison.OrdinalIgnoreCase)) _settings.SelectedAccountName = null;
        foreach (var game in _settings.GameAccounts.Where(g => RobloxAccount.Same(g.Value, name)).ToList()) _settings.GameAccounts.Remove(game.Key);
        _avatarTried.Remove(name);
        AvatarService.Delete(name);
        RefreshAccountProfilesUi();
        SaveSettingsNow();
        SetStatusKey("Status_AccountNameRemoved", name);
        await DeleteAccountSessionAsync(AccountSessions.DirectoryFor(name));
    }

    private static void AnimatePageTransition(UIElement view)
    {
        var translate = new TranslateTransform(10, 0);
        view.RenderTransform = translate;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(210);
        view.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.78, 1, duration) { EasingFunction = ease });
        translate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(10, 0, duration) { EasingFunction = ease });
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => ShowPage(PageSettings);

    private void Appearance_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ThemeBox.SelectedItem is System.Windows.Controls.ComboBoxItem theme) _settings.Theme = theme.Tag?.ToString() ?? "Gece";
        ApplyAppearance();
        SaveSettingsNow();
    }

    private async void Language_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _settings.Language = (LanguageBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() == "en" ? "en" : "tr";
        UiLocalization.SetLanguage(_settings.Language);
        RefreshLanguageQuickButton();
        BuildAccountCards();
        ShowAntiAfkStatus();
        BuildGameLook();
        BuildFileMods();
        BuildConnectionPage();
        RefreshServersPage();
        RefreshNewYear();
        RefreshDesigns();
        ShowThemeProblems();
        RefreshDiscordPreview();
        RefreshSessionStatsUi();
        RefreshFlagTexts();
        RefreshProfileDiff();
        ShowAppUpdate();
        DiscordRpcStatusText.Text = UiLocalization.Translate(_discordRpc.StatusText);
        ServerInfoText.Text = string.Empty; // eski dilde kalmasın; düğmeyle yeniden okunur
        RefreshModPacksList();
        SaveSettingsNow();
        RefreshRegistration();
        RefreshInstalledVersion();
        RenderLastStatus();
        UpdateFlagCount();
        await LoadRecentPlacesAsync();
        await PollLiveStateAsync();
    }

    private void RefreshLanguageQuickButton() => LanguageQuickText.Text = _settings.Language == "en" ? "Türkçe" : "English";

    private void LanguageQuickButton_Click(object sender, RoutedEventArgs e)
    {
        var targetLanguage = _settings.Language == "en" ? "tr" : "en";
        LanguageBox.SelectedItem = LanguageBox.Items.OfType<System.Windows.Controls.ComboBoxItem>()
            .FirstOrDefault(item => (string?)item.Tag == targetLanguage);
    }

    private static Guid? FindInstalledProductCode()
    {
        const string uninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        using var uninstallRoot = Registry.CurrentUser.OpenSubKey(uninstallPath);
        if (uninstallRoot is null) return null;
        Guid? legacyProductCode = null;

        foreach (var name in uninstallRoot.GetSubKeyNames())
        {
            if (!Guid.TryParse(name, out var productCode)) continue;
            using var product = uninstallRoot.OpenSubKey(name);
            if (product?.GetValue("WindowsInstaller") is not int isMsi || isMsi != 1) continue;
            var displayName = product.GetValue("DisplayName") as string;
            if (string.Equals(displayName, "PieStrap", StringComparison.OrdinalIgnoreCase)) return productCode;
            if (string.Equals(displayName, "FStrap", StringComparison.OrdinalIgnoreCase)) legacyProductCode = productCode;
        }
        return legacyProductCode;
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        var productCode = FindInstalledProductCode();
        string prompt = productCode is null
            ? "Bu taşınabilir PieStrap kopyası Windows'a kurulu değil. Devam edersen uygulama kapanıp bu PieStrap.exe silinecek. Ayarların kalsın mı, sonraki adımda seçersin."
            : "PieStrap'i bu bilgisayardan kaldırmak istiyor musun?\n\nPieStrap ve oluşturduğu kısayollar kaldırılacak. Ayarların kalsın mı, sonraki adımda seçersin.";
        if (MessageBox.Show(this, UiLocalization.Translate(prompt),
                UiLocalization.Translate("PieStrap'i kaldır"), MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Uninstall") != MessageBoxResult.Yes)
            return;
        var data = UserData.Ask(this) ? UserData.Delete : UserData.Keep;

        try
        {
            if (productCode is Guid installedProductCode)
                Process.Start(new ProcessStartInfo("msiexec.exe", $"/x {{{installedProductCode:D}}} USERDATA={data}") { UseShellExecute = true });
            else
            {
                ProtocolRegistrar.Unregister();
                SchedulePortableExecutableRemoval(data);
            }
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, UiLocalization.Translate("Kaldırma başlatılamadı"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void SchedulePortableExecutableRemoval(string data)
    {
        string executablePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Could not locate the running PieStrap executable.");
        string escapedPath = executablePath.Replace("'", "''");
        string script = $"$targetProcessId = {Environment.ProcessId}; while (Get-Process -Id $targetProcessId -ErrorAction SilentlyContinue) {{ Start-Sleep -Milliseconds 400 }}; Start-Process -FilePath '{escapedPath}' -ArgumentList '{UserData.Argument} {data}' -Wait; Remove-Item -LiteralPath '{escapedPath}' -Force -ErrorAction SilentlyContinue";
        string encodedScript = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        string windowsPowerShell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        Process.Start(new ProcessStartInfo(windowsPowerShell, $"-NoProfile -WindowStyle Hidden -EncodedCommand {encodedScript}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
    }

    // ---------- İlk açılış ----------

    private void ShowWelcome()
    {
        HomeView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Collapsed;
        NavRail.Visibility = Visibility.Collapsed;
        StatusBar.Visibility = Visibility.Collapsed;
        WelcomeView.Visibility = Visibility.Visible;
        WelcomeRegisterCheck.IsChecked = true;
        WelcomeInstallDirBox.Text = InstallRoot;
    }

    private void WelcomeBrowse_Click(object sender, RoutedEventArgs e)
    {
        var chosen = PickFolder(WelcomeInstallDirBox.Text);
        if (chosen is not null) WelcomeInstallDirBox.Text = chosen;
    }

    private void WelcomeStart_Click(object sender, RoutedEventArgs e)
    {
        var dir = WelcomeInstallDirBox.Text.Trim();
        if (!TryPrepareInstallDir(dir, out var error))
        {
            MessageBox.Show(this, UiLocalization.FormatKey("Status_FolderNotWritable", error), UiLocalization.Translate("Kurulum klasörü"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            if (WelcomeRegisterCheck.IsChecked == true)
                ProtocolRegistrar.Register(_exePath);
            else if (ProtocolRegistrar.IsRegistered())
                ProtocolRegistrar.Unregister();
        }
        catch (Exception ex)
        {
            ShowError("Bağlantı yönlendirme ayarlanamadı", "Hata", ex);
            return;
        }

        _settings.InstallDir = AppPaths.SameDirectory(dir, AppPaths.BaseDir) ? null : dir;
        _settings.FirstRunCompleted = true;
        SaveSettingsNow();

        UpdateInstallDirText();
        RefreshRegistration();
        NavRail.Visibility = Visibility.Visible;
        ShowPage(Pages.First());
        SetStatus("Hazır.");
    }

    // ---------- Kurulum klasörü ----------

    private void ChangeInstallDir_Click(object sender, RoutedEventArgs e)
    {
        var chosen = PickFolder(InstallRoot);
        if (chosen is null) return;

        if (!TryPrepareInstallDir(chosen, out var error))
        {
            MessageBox.Show(this, UiLocalization.FormatKey("Status_FolderNotWritable", error), UiLocalization.Translate("Kurulum klasörü"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.InstallDir = AppPaths.SameDirectory(chosen, AppPaths.BaseDir) ? null : chosen;
        SaveSettingsNow();
        UpdateInstallDirText();
        RefreshInstalledVersion();
        SetStatus("Kurulum klasörü değişti. Roblox, bir sonraki başlatmada yeni klasöre indirilir; eskisi silinmez.");
    }

    private string? PickFolder(string initial)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = UiLocalization.Translate("Roblox istemcisinin kurulacağı klasörü seç"),
            InitialDirectory = Directory.Exists(initial) ? initial : AppPaths.BaseDir,
        };
        return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
    }

    private static bool TryPrepareInstallDir(string dir, out string error)
    {
        error = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) throw new ArgumentException(UiLocalization.Translate("Klasör yolu boş olamaz."));
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".fstrap-write-test");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // ---------- Başlat / güncelle ----------

    private async void Launch_Click(object sender, RoutedEventArgs e)
    {
        LaunchOptionsPopup.IsOpen = false;
        await LaunchAsSelectedAsync();
    }

    private async void DownloadStudio_Click(object sender, RoutedEventArgs e) => await InstallStudioAsync();

    /// <summary>Resmi kurucuyu indirip açar; kalanını Roblox'un kendi penceresi yapar. Olmazsa Roblox'un sayfası önerilir.</summary>
    private async Task InstallStudioAsync()
    {
        LaunchOptionsPopup.IsOpen = false;
        if (_operationCts is not null) return;
        var failed = false;
        await _operationGate.WaitAsync();
        _operationCts = new CancellationTokenSource();
        SetBusy(true, studio: true);
        try
        {
            var finished = false;
            var progress = new Progress<InstallProgress>(p => { if (!finished) OperationPanel.Report(p); });
            var installer = await StudioInstaller.DownloadAsync(AppHttp.Shared, Path.Combine(AppPaths.BaseDir, "cache", "studio"), progress, _operationCts.Token);
            finished = true;
            OperationPanel.Opening(UiLocalization.TranslateKey("StudioProgress_OpeningHint"));
            var process = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = false });
            await WaitForWindowAsync(process);
            SetStatusKey("Studio_InstallerOpen");
            _ = FinishStudioInstallAsync(process, installer);
        }
        catch (OperationCanceledException) when (_operationCts.IsCancellationRequested) { SetStatus("İşlem iptal edildi."); }
        catch (Exception ex)
        {
            AppLog.Write("Roblox Studio indirilemedi.", ex);
            failed = true;
        }
        finally
        {
            HideProgress();
            SetBusy(false);
            _operationCts?.Dispose();
            _operationCts = null;
            _operationGate.Release();
            RefreshInstalledVersion();
        }
        if (failed && MessageBox.Show(this, UiLocalization.TranslateKey("Studio_Failed"), "Roblox Studio", MessageBoxButton.YesNo, MessageBoxImage.Warning, "Studio_OpenPage") == MessageBoxResult.Yes)
            OpenRobloxStudioDownloadPage();
    }

    private async Task FinishStudioInstallAsync(Process? process, string installer)
    {
        using (process)
        {
            try { if (process is not null) await process.WaitForExitAsync(); }
            catch (Exception ex) { AppLog.Write("Studio kurucusu izlenemedi.", ex); }
        }
        StudioInstaller.Delete(installer);
        if (FindRobloxStudioExecutable() is not null) SetStatusKey("Studio_Ready");
        RefreshRegistration(); // Roblox'un kurucusu bağlantıları kendine almış olabilir
    }

    private async void LaunchStudio_Click(object sender, RoutedEventArgs e)
    {
        LaunchOptionsPopup.IsOpen = false;
        try
        {
            var studioExe = FindRobloxStudioExecutable();
            if (studioExe is null)
            {
                await InstallStudioAsync();
                return;
            }

            Process.Start(new ProcessStartInfo(studioExe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(studioExe)!,
            });
            SetStatus(UiLocalization.Translate("Roblox Studio açılıyor."));
        }
        catch (Exception ex) { ShowError("Roblox Studio açılamadı", "Roblox Studio", ex); }
    }

    private void OpenRobloxStudioDownloadPage()
    {
        LaunchOptionsPopup.IsOpen = false;
        try
        {
            Process.Start(new ProcessStartInfo("https://www.roblox.com/download/studio") { UseShellExecute = true });
        }
        catch (Exception ex) { ShowError("Roblox Studio indirme sayfası açılamadı", "Roblox Studio", ex); }
    }

    private static string? FindRobloxStudioExecutable()
    {
        var versionsRoot = Path.Combine(AppPaths.LocalAppData, "Roblox", "Versions");
        if (!Directory.Exists(versionsRoot)) return null;

        return Directory.EnumerateDirectories(versionsRoot, "version-*", SearchOption.TopDirectoryOnly)
            .SelectMany(directory => new[]
            {
                Path.Combine(directory, "RobloxStudioBeta.exe"),
                Path.Combine(directory, "RobloxStudio.exe"),
            })
            .Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    private async void JoinPlace_Click(object sender, RoutedEventArgs e)
    {
        // Yalnızca rakamlardan oluşan bir place numarası kabul edilir; bağlantı Roblox'un resmi biçimindedir.
        if (sender is not System.Windows.Controls.Button { Tag: string placeId } ||
            !DesktopShortcutService.IsValidPlaceId(placeId)) return;
        await LaunchAsSelectedAsync(placeId);
    }

    private void GameProfileBox_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.ComboBox box || box.Tag is not string placeId) return;
        box.SelectionChanged -= GameProfileBox_SelectionChanged;
        box.ItemTemplate = ProfileNameTemplate();
        box.Items.Clear();
        foreach (var name in _settings.FastFlagProfiles.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            box.Items.Add(name);
        var selected = _settings.GameFastFlagProfiles.GetValueOrDefault(placeId);
        box.SelectedItem = selected is not null && box.Items.Contains(selected)
            ? selected : _settings.ActiveFastFlagProfile;
        box.SelectionChanged += GameProfileBox_SelectionChanged;
    }

    private void GameProfileBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.ComboBox { Tag: string placeId, SelectedItem: string profile } || _loading) return;
        AssignGameProfile(placeId, profile);
    }

    private void AssignGameProfile(string placeId, string profile)
    {
        _settings.GameFastFlagProfiles ??= new();
        if (profile == _settings.ActiveFastFlagProfile) _settings.GameFastFlagProfiles.Remove(placeId);
        else _settings.GameFastFlagProfiles[placeId] = profile;
        SaveSettingsNow();
    }

    private async void TogglePinPlace_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string placeId } ||
            !DesktopShortcutService.IsValidPlaceId(placeId)) return;

        var favorites = _settings.FavoritePlaceIds;
        var existingIndex = favorites.FindIndex(id => string.Equals(id, placeId, StringComparison.Ordinal));
        if (existingIndex >= 0)
        {
            favorites.RemoveAt(existingIndex);
            SetStatus("Oyun sabitlenenlerden kaldırıldı.");
        }
        else
        {
            favorites.Insert(0, placeId);
            SetStatus("Oyun listenin üstüne sabitlendi.");
        }

        SaveSettingsNow();
        await LoadRecentPlacesAsync();
    }

    private async void AddFavoriteGame_Click(object sender, RoutedEventArgs e)
    {
        if (!RobloxGameInput.TryParsePlaceId(FavoriteGameInputBox.Text, out var placeId))
        {
            SetStatus("Roblox oyun sayfası bağlantısı (/games/PlaceID) veya yalnızca rakamlardan oluşan Place ID gir.");
            return;
        }

        if (_settings.FavoritePlaceIds.Any(id => string.Equals(id, placeId, StringComparison.Ordinal)))
        {
            SetStatus("Bu oyun zaten favorilerinde.");
            return;
        }

        _settings.FavoritePlaceIds.Insert(0, placeId);
        FavoriteGameInputBox.Clear();
        SaveSettingsNow();
        await LoadRecentPlacesAsync();
        SetStatus("Oyun favorilerine eklendi.");
    }

    private void CreateShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: RecentGameItem item } ||
            !DesktopShortcutService.IsValidPlaceId(item.PlaceId)) return;

        try
        {
            var path = DesktopShortcutService.CreateGameShortcut(item.PlaceId, item.Title, _exePath);
            SetStatusKey("Status_ShortcutCreated", Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            ShowError("Masaüstü kısayolu oluşturulamadı", "Kısayol hatası", ex);
        }
    }

    private async Task LaunchAsync(string uri, string? placeId = null)
    {
        await _operationGate.WaitAsync();
        _operationCts = new CancellationTokenSource();
        SetBusy(true);
        try
        {
            var robloxExe = await EnsureLatestRobloxAsync(_operationCts.Token);
            await using var launchLock = await RobloxLaunchLockService.AcquireAsync(_operationCts.Token);
            if (_settings.ApplyFastFlagsOnLaunch)
            {
                var profileName = placeId is not null ? _fastFlagService.ResolveProfileForGame(_settings, placeId) : _settings.ActiveFastFlagProfile;
                _fastFlagService.ApplyFlags(robloxExe, _fastFlagService.Normalize(_fastFlagService.BuildEffectiveFlags(_settings, profileName)));
            }
            else
                _fastFlagService.RemoveFlags(robloxExe);

            var versionDir = Path.GetDirectoryName(robloxExe);
            if (!string.IsNullOrEmpty(versionDir) && Process.GetProcessesByName("RobloxPlayerBeta").Length == 0)
                _modService.ApplyMods(versionDir, _settings);

            if (_settings.AutoRestartOnCrash)
            {
                OperationPanel.Opening(UiLocalization.Translate("Roblox açılıyor; ilk 30 saniye çökme kontrolü yapılıyor..."));
                await RobloxLauncher.StartWithCrashRecoveryAsync(
                    robloxExe,
                    uri,
                    status =>
                    {
                        OperationPanel.SetDetail(UiLocalization.Translate(status));
                        SetStatus(status);
                    },
                    _operationCts.Token);
                SetInstallResult("Status_RobloxLaunched");
            }
            else
            {
                OperationPanel.Opening();
                await RobloxLauncher.StartAndWaitForMainWindowAsync(robloxExe, uri, _operationCts.Token);
                SetInstallResult("Status_RobloxLaunched");
            }
        }
        catch (OperationCanceledException)
        {
            SetStatus("İşlem iptal edildi.");
        }
        catch (Exception ex)
        {
            ShowError("Başlatma başarısız", "Başlatma hatası", ex);
        }
        finally
        {
            HideProgress();
            SetBusy(false);
            _operationCts?.Dispose();
            _operationCts = null;
            _operationGate.Release();
            RefreshInstalledVersion();
        }
    }

    private async Task LoadRecentPlacesAsync()
    {
        var favorites = _settings.FavoritePlaceIds ?? new List<string>();
        try
        {
            IReadOnlyList<RecentPlace> places = _settings.TrackGameActivity
                ? await Task.Run(() => ServerRegionService.ReadRecentPlaces())
                : Array.Empty<RecentPlace>();

            // Bölümlerin hangi oyuna ait olduğu önbellekten gelir, bu yüzden listeden önce okunur.
            var games = new GameInfoService(AppHttp.Shared);
            var merged = GamePlaces.Merge(places, favorites);
            var items = RecentGameItem.MergePlaces(favorites, merged);
            foreach (var item in items)
                ApplyAverageFps(item);
            var favoriteItems = items.Where(item => item.IsPinned).ToList();
            var recentItems = items.Where(item => !item.IsPinned).ToList();
            FavoriteGamesList.ItemsSource = favoriteItems;
            RecentGamesList.ItemsSource = recentItems;
            FavoriteGamesEmptyText.Visibility = favoriteItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (recentItems.Count == 0)
            {
                RecentGamesEmptyText.Text = UiLocalization.Translate(_settings.TrackGameActivity
                    ? "Oyunlar günlük oluşunca burada görünür. Tarayıcıdan Oyna'ya bastığında da listeye eklenir."
                    : "Etkinlik takibi kapalı. Roblox günlükleri okunmuyor.");
                RecentGamesEmptyText.Visibility = Visibility.Visible;
            }
            else RecentGamesEmptyText.Visibility = Visibility.Collapsed;

            if (items.Count == 0) return;

            foreach (var item in items)
                ApplyGameInfo(item, games.GetCached(item.PlaceId));

            if (!_settings.FetchGameInfo) return;

            var toRefresh = items.Where(i => games.NeedsRefresh(i.PlaceId)).Select(i => i.PlaceId).ToList();
            if (toRefresh.Count == 0) return;

            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var fetched = await games.FetchManyAsync(toRefresh, timeoutCts.Token);
            // Yeni bir bölümün oyunu şimdi öğrenildiyse liste birleşmiş haliyle yeniden kurulur.
            if (!GamePlaces.Merge(places, favorites).SequenceEqual(merged))
            {
                await LoadRecentPlacesAsync();
                return;
            }
            foreach (var item in items)
            {
                if (fetched.TryGetValue(item.PlaceId, out var fresh))
                    ApplyGameInfo(item, fresh);
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Son oyunlar okunamadı", ex);
        }
    }

    private static void ApplyGameInfo(RecentGameItem item, GameInfo info)
    {
        if (!string.IsNullOrWhiteSpace(info.Name)) item.Title = info.Name;
        var icon = LoadIcon(info.IconPath);
        if (icon is not null) item.Icon = icon;
    }

    private void ApplyAverageFps(RecentGameItem item)
    {
        long fpsTotal = 0;
        long sampleCount = 0;
        foreach (var session in _settings.GameSessions ?? new List<GameSessionRecord>())
        {
            if (!GamePlaces.SameGame(session.PlaceId, item.PlaceId) ||
                session.FpsSampleCount <= 0 || session.FpsTotal < 0)
                continue;

            fpsTotal += session.FpsTotal;
            sampleCount += session.FpsSampleCount;
        }

        item.AverageFps = sampleCount > 0
            ? (int)Math.Round(fpsTotal / (double)sampleCount, MidpointRounding.AwayFromZero)
            : null;
    }

    private static ImageSource? LoadIcon(string? path)
    {
        if (path is null || !File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad; // dosyayı kilitleme
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null; // bozuk dosya: simgesiz göster
        }
    }

    private async void FetchGameInfoCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.FetchGameInfo = FetchGameInfoCheck.IsChecked == true;
        SaveSettingsNow();
        await LoadRecentPlacesAsync();
    }

    private async void TrackGameActivityCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.TrackGameActivity = TrackGameActivityCheck.IsChecked == true;
        SaveSettingsNow();
        await LoadRecentPlacesAsync();
    }

    private void EnableNotificationsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.EnableNotifications = EnableNotificationsCheck.IsChecked == true;
        SaveSettingsNow();
    }

    private int _versionRefreshId;

    /// <summary>Çağıranların beklemesi gerekmeyen yerlerde kullanılır; hata içeride yakalanır, yutulmaz.</summary>
    private void RefreshInstalledVersion() => _ = RefreshInstalledVersionAsync();

    private async Task RefreshInstalledVersionAsync()
    {
        // Art arda çağrılarda (ör. klasör değişimi + kurulum bitişi) eski bir yanıtın yenisini ezmesini önler.
        var refreshId = Interlocked.Increment(ref _versionRefreshId);
        try
        {
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var service = new RobloxVersionService(AppHttp.Shared, InstallRoot);
            var v = service.GetInstalledVersion();
            InstalledVersionText.Content = v is null ? UiLocalization.Translate("Roblox kurulmamış") : UiLocalization.TranslateKey("Status_InstalledVersion");
            InstalledVersionText.ToolTip = v; // sürüm numarası üzerine gelince görünür
            _robloxInstalled = v is not null;
            ShowLaunchText();
            UpdateButton.Visibility = Visibility.Collapsed;
            if (v is null) return;

            var latest = await service.GetLatestVersionAsync(timeoutCts.Token);
            if (refreshId != Volatile.Read(ref _versionRefreshId)) return; // daha yeni bir yenileme başladı

            var newer = VersionCompare.IsNewer(latest, v);
            InstalledVersionText.Content = newer
                ? UiLocalization.TranslateKey("Status_UpdateAvailable") : UiLocalization.TranslateKey("Status_InstalledCurrent");
            UpdateButton.Visibility = newer ? Visibility.Visible : Visibility.Collapsed;
            if (newer && _notifiedUpdateVersion != latest)
            {
                _notifiedUpdateVersion = latest;
                if (_settings.EnableNotifications)
                    _windowsNotifications.Show(UiLocalization.Translate("Roblox güncellemesi var"),
                        UiLocalization.Translate("Yeni Roblox sürümü kullanılabilir. Güncellemek için PieStrap'i aç."));
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("En yeni Roblox sürümü denetlenemedi", ex);
        }
    }

    private void AutoRestartCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.AutoRestartOnCrash = AutoRestartCheck.IsChecked == true;
        SaveSettingsNow();
    }

    private void MultiInstanceCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.AllowMultipleInstances = MultiInstanceCheck.IsChecked == true;
        SaveSettingsNow();
        ApplyMultiInstanceSetting(showWarningIfBlocked: true);
    }

    private void ApplyMultiInstanceSetting(bool showWarningIfBlocked)
    {
        var acquired = _multiInstanceService.SetEnabled(_settings.AllowMultipleInstances);
        if (_settings.AllowMultipleInstances && !acquired && showWarningIfBlocked)
            SetStatusKey("Status_MultiInstanceNeedsRestart");
    }

    private async void Repair_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this,
                UiLocalization.Translate("Kurulu Roblox istemcisi silinip resmi sunuculardan baştan indirilecek. Ayarların ve FastFlag'lerin korunur.\n\nDevam edilsin mi?"),
                UiLocalization.Translate("Onar / yeniden kur"), MessageBoxButton.YesNo, MessageBoxImage.Question, "Dlg_Reinstall") != MessageBoxResult.Yes) return;

        await _operationGate.WaitAsync();
        _operationCts = new CancellationTokenSource();
        SetBusy(true);
        try
        {
            var service = new RobloxVersionService(AppHttp.Shared, InstallRoot);
            if (!await service.RemoveAllInstalledAsync(_operationCts.Token))
            {
                SetStatus("Roblox çalışıyor. Önce kapat, sonra tekrar dene.");
                return;
            }
            AppLog.Write("Kullanıcı isteğiyle istemci silindi (Onar).");
            await EnsureLatestRobloxAsync(_operationCts.Token);
            await OperationPanel.CompleteAsync();
            SetStatus("Roblox yeniden kuruldu.");
            NotifyRobloxInstalled();
        }
        catch (OperationCanceledException)
        {
            SetStatus("İşlem iptal edildi.");
        }
        catch (Exception ex)
        {
            ShowError("Onarım başarısız", "Onarım hatası", ex);
        }
        finally
        {
            HideProgress();
            SetBusy(false);
            _operationCts?.Dispose();
            _operationCts = null;
            _operationGate.Release();
            RefreshInstalledVersion();
        }
    }

    private async void Update_Click(object sender, RoutedEventArgs e) => await RunInstallAsync();

    private async void InstallNow_Click(object sender, RoutedEventArgs e) => await RunInstallAsync();

    private async Task RunInstallAsync()
    {
        await _operationGate.WaitAsync();
        _operationCts = new CancellationTokenSource();
        SetBusy(true);
        try
        {
            await EnsureLatestRobloxAsync(_operationCts.Token);
            await OperationPanel.CompleteAsync();
            SetInstallResult("Status_RobloxReady");
            NotifyRobloxInstalled();
        }
        catch (OperationCanceledException)
        {
            SetStatus("İşlem iptal edildi.");
        }
        catch (Exception ex)
        {
            ShowError("Kurulum/güncelleme başarısız", "Kurulum hatası", ex);
        }
        finally
        {
            HideProgress();
            SetBusy(false);
            _operationCts?.Dispose();
            _operationCts = null;
            _operationGate.Release();
            RefreshInstalledVersion();
        }
    }

    private async Task<string> EnsureLatestRobloxAsync(CancellationToken cancellationToken = default)
    {
        var service = new RobloxVersionService(AppHttp.Shared, InstallRoot);
        var finished = false;
        var progress = new Progress<InstallProgress>(p =>
        {
            if (finished) return; // sırada kalan bildirim, bitmiş işlemi yeniden göstermesin
            SetStatus(p.Status);
            OperationPanel.Report(p);
            _ = UpdateDiscordInstallPresenceAsync(p);
        });
        _discordProgressTrackingAllowed = true;
        try
        {
            var exe = await service.EnsureLatestInstalledAsync(progress, cancellationToken);
            _installWarningPackages = service.Warnings.Count == 0 ? null : string.Join(", ", service.Warnings);
            return exe;
        }
        finally
        {
            finished = true;
            _discordProgressTrackingAllowed = false;
            await FinishDiscordInstallPresenceAsync();
        }
    }

    private void CancelOperation()
    {
        if (_operationCts is null) return;
        OperationPanel.Stopping();
        _operationCts.Cancel();
    }

    // ---------- Bağlantı yönlendirme ----------

    private void Register_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ProtocolRegistrar.Register(_exePath);
            RefreshRegistration();
            SetStatus("Bağlantılar PieStrap'e yönlendirildi.");
        }
        catch (Exception ex)
        {
            ShowError("Bağlantı kaydı yapılamadı", "Hata", ex);
        }
    }

    private void Unregister_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ProtocolRegistrar.Unregister();
            RefreshRegistration();
            SetStatus("Önceki bağlantı işleyicisi geri yüklendi.");
        }
        catch (Exception ex)
        {
            ShowError("Bağlantı kaydı geri alınamadı", "Hata", ex);
        }
    }

    // ---------- FastFlags ----------

    private void ApplyFlagsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ApplyFastFlagsOnLaunch = ApplyFlagsCheck.IsChecked == true;
        SaveSettingsNow();
    }

    // ---------- Sorun giderme ----------

    private void OpenRobloxLogs_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(AppPaths.RobloxLogsDir))
        {
            SetStatus("Roblox günlük klasörü bulunamadı. Roblox henüz çalıştırılmamış olabilir.");
            return;
        }
        OpenFolder(AppPaths.RobloxLogsDir);
    }

    private void OpenPieStrapFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppPaths.BaseDir);
        OpenFolder(AppPaths.BaseDir);
    }

    private void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError("Klasör açılamadı", "Hata", ex);
        }
    }

    private void ExportDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var reportsDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PieStrap Reports");
            Directory.CreateDirectory(reportsDirectory);
            var reportPath = Path.Combine(reportsDirectory,
                $"PieStrap-diagnosis-{DateTime.Now:yyyyMMdd-HHmmss-fff}.zip");
            var includeRoblox = IncludeRobloxLogCheck.IsChecked == true;
            DiagnosticsService.Export(reportPath, _settings, InstallRoot, _exePath, includeRoblox);
            SetStatusKey("Status_DiagnosticSaved", reportPath);
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{reportPath}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            ShowError("Tanılama raporu hazırlanamadı", "Hata", ex);
        }
    }

    private void LookupLocationCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.LookupServerLocation = LookupLocationCheck.IsChecked == true;
        SaveSettingsNow();
        _fillServersPing?.Invoke();
    }

    private async void ShowServer_Click(object sender, RoutedEventArgs e)
    {
        ServerInfoText.Text = UiLocalization.Translate("Günlük okunuyor...");
        try
        {
            var info = await Task.Run(ServerRegionService.ReadLatest);
            if (info is null)
            {
                ServerInfoText.Text = UiLocalization.Translate("Sunucu bilgisi bulunamadı. Roblox günlüğü yok ya da henüz bir oyuna bağlanılmamış.");
                return;
            }

            var text = UiLocalization.FormatKey("Status_ServerIp", info.Ip) +
                       (info.PlaceId is null ? "" : "\n" + UiLocalization.FormatKey("Status_GamePlaceId", info.PlaceId)) +
                       "\n" + UiLocalization.FormatKey("Status_LogInfo", info.LogName, info.LogTime);

            if (!_settings.LookupServerLocation)
            {
                ServerInfoText.Text = text + "\n" + UiLocalization.Translate("Konum için yukarıdaki kutuyu işaretle.");
                return;
            }

            ServerInfoText.Text = text + "\n" + UiLocalization.Translate("Konum sorgulanıyor...");
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            string? location = null;
            try
            {
                location = await ServerRegionService.LookupAsync(info.Ip, AppHttp.Shared, timeoutCts.Token);
            }
            catch (Exception ex)
            {
                AppLog.Write("Sunucu konumu sorgulanamadı", ex);
            }

            ServerInfoText.Text = text + "\n" + UiLocalization.FormatKey("Status_ServerLocation", location ?? UiLocalization.Translate("alınamadı")) +
                                  "\n" + UiLocalization.Translate("Konum yaklaşıktır; IP tabanlı sorgular yanılabilir.");
        }
        catch (Exception ex)
        {
            AppLog.Write("Sunucu bilgisi okunamadı.", ex);
            ServerInfoText.Text = UiLocalization.TranslateKey(UiLocalization.ResourceKey("Sunucu bilgisi okunamadı. Ayrıntılar günlük dosyasına yazıldı."));
        }
    }
}





