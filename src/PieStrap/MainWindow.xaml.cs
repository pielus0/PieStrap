using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using PieStrap.Models;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using PieStrap.Services;
using Microsoft.Win32;

namespace PieStrap;

public partial class MainWindow : Window
{
    private const int TabGeneral = 0, TabFlags = 1, TabTroubleshoot = 2, TabAppearance = 3, TabAbout = 4, TabIntegrations = 5, TabDiscord = 6, TabMods = 7;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwaBorderColor = 34;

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
    private int _appUpdateCheckStarted;
    private Uri? _appUpdateReleaseUri;
    private AppUpdate? _availableAppUpdate;
    private bool _appUpdateDownloading;

    private string InstallRoot => AppPaths.ResolveInstallRoot(_settings.InstallDir);

    public MainWindow()
    {
        _loading = true; // XAML başlatılırken tetiklenen olaylar ayarları ezmesin
        _settings = _settingsService.Load();
        _settings.Language ??= "tr";
        UiLocalization.SetLanguage(_settings.Language);
        App.ApplyAppearance(_settings.Theme, _settings.AccentColor);
        InitializeComponent();
        StartServerTracking();
        _windowsNotifications.ConfigureTrayActions(
            () => Dispatcher.BeginInvoke(new Action(ShowFromTray)),
            () => Dispatcher.BeginInvoke(new Action(() => KillRoblox_Click(KillRobloxButton, new RoutedEventArgs()))));
        _windowsNotifications.UpdateTrayState(false, null, TimeSpan.Zero,
            TimeSpan.FromSeconds(Math.Max(0, _settings.TotalTrackedSeconds)), _settings.FastFlags?.Count ?? 0);
        SourceInitialized += (_, _) => ApplyNativeTitleBarAppearance();
        SelectNav(NavHome);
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
        AccentBox.SelectedItem = AccentBox.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == _settings.AccentColor);
        LanguageBox.SelectedItem = LanguageBox.Items.OfType<System.Windows.Controls.ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == _settings.Language);
        RefreshLanguageQuickButton();
        LookupLocationCheck.IsChecked = _settings.LookupServerLocation;
        AutoRestartCheck.IsChecked = _settings.AutoRestartOnCrash;
        MultiInstanceCheck.IsChecked = _settings.AllowMultipleInstances;
        MultiInstanceAccountsCheck.IsChecked = _settings.AllowMultipleInstances;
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
        InitFlagsUi();
        InitModsUi();
        RefreshSessionStatsUi();
        _loading = false;
        RefreshDiscordPreview();

        UpdateInstallDirText();
        RefreshRegistration();
        RefreshInstalledVersion();
        InitLiveTracking();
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
    }

    // Ana ekranda alt çubuk gizli olduğundan, işlem bitince son durum mesajı kartın altında gösterilir.
    private void RefreshHomeStatus(string? renderedStatus = null)
    {
        var show = (!string.IsNullOrWhiteSpace(_lastStatus) || _lastStatusKey is not null) &&
                   _lastStatus != "Hazır." && _lastStatusKey != UiLocalization.ResourceKey("Hazır.") &&
                   OperationPanel.Visibility != Visibility.Visible;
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

    private void ShowProgress(double percent)
    {
        OperationPanel.Visibility = Visibility.Visible;
        LaunchButton.Visibility = Visibility.Collapsed;
        LaunchOptionsButton.Visibility = Visibility.Collapsed;
        RefreshHomeStatus();
        ProgressPercentText.Text = $"{Math.Clamp((int)percent, 0, 100)}%";
        HomeProgressBar.Value = Math.Clamp(percent, 0, 100);
    }

    private void HideProgress()
    {
        OperationPanel.Visibility = Visibility.Collapsed;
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

    private void SetBusy(bool busy)
    {
        LaunchButton.IsEnabled = !busy;
        LaunchOptionsButton.IsEnabled = !busy;
        UpdateButton.IsEnabled = !busy;
        InstallButton.IsEnabled = !busy;
        RepairButton.IsEnabled = !busy;
        CancelOperationButton.IsEnabled = busy;
        if (busy)
        {
            OperationPanel.Visibility = Visibility.Visible;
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
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            _loading = true;
            SaveAccountNamesCheck.IsChecked = true;
            _loading = false;
            return;
        }

        _settings.SaveAccountNames = enableSaving;
        if (!_settings.SaveAccountNames)
            _settings.SavedAccountNames.Clear();
        RefreshAccountProfilesUi();
        SaveSettingsNow();
        if (!enableSaving) await DeleteAccountSessionAsync(AccountSessions.Root);
    }

    private void RefreshAccountProfilesUi()
    {
        AccountProfilesPanel.Visibility = _settings.SaveAccountNames ? Visibility.Visible : Visibility.Collapsed;
        AccountNamesBox.Items.Clear();
        foreach (var name in _settings.SavedAccountNames)
            AccountNamesBox.Items.Add(name);
        if (AccountNamesBox.Items.Count > 0 && AccountNamesBox.SelectedIndex < 0)
            AccountNamesBox.SelectedIndex = 0;
    }

    private async void RemoveAccountName_Click(object sender, RoutedEventArgs e)
    {
        if (AccountNamesBox.SelectedItem is not string name) return;
        _settings.SavedAccountNames.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
        RefreshAccountProfilesUi();
        SaveSettingsNow();
        SetStatusKey("Status_AccountNameRemoved", name);
        await DeleteAccountSessionAsync(AccountSessions.DirectoryFor(name));
    }

    private void ShowSettings(int tab = TabGeneral)
    {
        WelcomeView.Visibility = Visibility.Collapsed;
        HomeView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Visible;
        StatusBar.Visibility = tab is TabGeneral or TabFlags or TabTroubleshoot or TabAppearance or TabIntegrations or TabDiscord or TabMods ? Visibility.Visible : Visibility.Collapsed;
        SettingsTabs.SelectedIndex = tab;
        AnimatePageTransition(SettingsView);
        SelectNav(tab == TabAbout ? null : tab == TabFlags ? NavFlags : tab == TabMods ? NavMods : tab == TabTroubleshoot ? NavTroubleshoot : tab == TabDiscord ? NavDiscord : NavSettings);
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

    private void SelectNav(System.Windows.Controls.Button? selected)
    {
        foreach (var button in new[] { NavHome, NavFlags, NavMods, NavDiscord, NavSettings, NavTroubleshoot })
            button.Tag = button == selected ? "Selected" : null;
    }

    private void Home_Click(object sender, RoutedEventArgs e)
    {
        SettingsView.Visibility = Visibility.Collapsed;
        HomeView.Visibility = Visibility.Visible;
        AnimatePageTransition(HomeView);
        StatusBar.Visibility = Visibility.Collapsed;
        SelectNav(NavHome);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings(TabGeneral);

    private void Troubleshoot_Click(object sender, RoutedEventArgs e) => ShowSettings(TabTroubleshoot);

    private void Flags_Click(object sender, RoutedEventArgs e) => ShowSettings(TabFlags);

    private void Mods_Click(object sender, RoutedEventArgs e) => ShowSettings(TabMods);

    private void Discord_Click(object sender, RoutedEventArgs e) => ShowSettings(TabDiscord);

    private void Appearance_Click(object sender, RoutedEventArgs e) => ShowSettings(TabAppearance);

    private void Integrations_Click(object sender, RoutedEventArgs e) => ShowSettings(TabIntegrations);

    private void Appearance_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ThemeBox.SelectedItem is System.Windows.Controls.ComboBoxItem theme) _settings.Theme = theme.Tag?.ToString() ?? "Gece";
        if (AccentBox.SelectedItem is System.Windows.Controls.ComboBoxItem accent) _settings.AccentColor = accent.Tag?.ToString() ?? "Mor";
        App.ApplyAppearance(_settings.Theme, _settings.AccentColor);
        ApplyNativeTitleBarAppearance();
        SaveSettingsNow();
    }

    private async void Language_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _settings.Language = (LanguageBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() == "en" ? "en" : "tr";
        UiLocalization.SetLanguage(_settings.Language);
        RefreshLanguageQuickButton();
        RefreshDiscordPreview();
        RefreshSessionStatsUi();
        RefreshFlagPresetsList();
        RefreshProfileDiff();
        UpdateModPathLabels();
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

    private void ApplyNativeTitleBarAppearance()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        try
        {
            SetDwmAttribute(hwnd, DwmwaUseImmersiveDarkMode, 1);
            SetDwmAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, 1);

            if (TryGetThemeColor("BgBrush", out var background))
                SetDwmAttribute(hwnd, DwmwaCaptionColor, ToColorRef(background));
            if (TryGetThemeColor("TextPrimary", out var foreground))
                SetDwmAttribute(hwnd, DwmwaTextColor, ToColorRef(foreground));
            if (TryGetThemeColor("BorderBrushColor", out var border))
                SetDwmAttribute(hwnd, DwmwaBorderColor, ToColorRef(border));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private static void SetDwmAttribute(IntPtr hwnd, int attribute, int value) =>
        _ = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));

    private bool TryGetThemeColor(string key, out System.Windows.Media.Color color)
    {
        if (TryFindResource(key) is System.Windows.Media.SolidColorBrush brush)
        {
            color = brush.Color;
            return true;
        }
        color = default;
        return false;
    }

    private static int ToColorRef(System.Windows.Media.Color color) =>
        color.R | (color.G << 8) | (color.B << 16);
    private void About_Click(object sender, RoutedEventArgs e) => ShowSettings(TabAbout);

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
            ? "Bu taşınabilir PieStrap kopyası Windows'a kurulu değil. Devam edersen uygulama kapanıp yalnızca bu PieStrap.exe silinecek; kişisel ayarların korunacak."
            : "PieStrap'i bu bilgisayardan kaldırmak istiyor musun?\n\nPieStrap ve oluşturduğu kısayollar kaldırılacak. Kişisel ayar dosyaların korunacak.";
        if (MessageBox.Show(this, UiLocalization.Translate(prompt),
                UiLocalization.Translate("PieStrap'i kaldır"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try
        {
            if (productCode is Guid installedProductCode)
                Process.Start(new ProcessStartInfo("msiexec.exe", $"/x {{{installedProductCode:D}}}") { UseShellExecute = true });
            else
            {
                ProtocolRegistrar.Unregister();
                SchedulePortableExecutableRemoval();
            }
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, UiLocalization.Translate("Kaldırma başlatılamadı"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void SchedulePortableExecutableRemoval()
    {
        string executablePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Could not locate the running PieStrap executable.");
        string escapedPath = executablePath.Replace("'", "''");
        string script = $"$targetProcessId = {Environment.ProcessId}; while (Get-Process -Id $targetProcessId -ErrorAction SilentlyContinue) {{ Start-Sleep -Milliseconds 400 }}; Remove-Item -LiteralPath '{escapedPath}' -Force -ErrorAction SilentlyContinue";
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
        NavColumn.Width = new GridLength(0);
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
        WelcomeView.Visibility = Visibility.Collapsed;
        NavRail.Visibility = Visibility.Visible;
        NavColumn.Width = new GridLength(190);
        HomeView.Visibility = Visibility.Visible;
        StatusBar.Visibility = Visibility.Collapsed;
        SelectNav(NavHome);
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
            Title = "Roblox istemcisinin kurulacağı klasörü seç",
            InitialDirectory = Directory.Exists(initial) ? initial : AppPaths.BaseDir,
        };
        return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
    }

    private static bool TryPrepareInstallDir(string dir, out string error)
    {
        error = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) throw new ArgumentException("Klasör yolu boş olamaz.");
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
        await LaunchAsync(RobloxLauncher.DesktopAppUri);
    }

    private void LaunchOptions_Click(object sender, RoutedEventArgs e)
    {
        LaunchOptionsPopup.IsOpen = true;
    }

    private void DownloadStudio_Click(object sender, RoutedEventArgs e) => OpenRobloxStudioDownloadPage();

    private void LaunchStudio_Click(object sender, RoutedEventArgs e)
    {
        LaunchOptionsPopup.IsOpen = false;
        try
        {
            var studioExe = FindRobloxStudioExecutable();
            if (studioExe is null)
            {
                SetStatus(UiLocalization.Translate("Roblox Studio kurulu değil; resmi indirme sayfası açılıyor."));
                OpenRobloxStudioDownloadPage();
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
        await LaunchAsync($"roblox://experiences/start?placeId={placeId}", placeId);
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
                ProgressStatusText.Text = UiLocalization.Translate("Roblox açılıyor; ilk 30 saniye çökme kontrolü yapılıyor...");
                ProgressPercentText.Text = UiLocalization.Translate("İzleniyor");
                HomeProgressBar.Value = 100;
                await RobloxLauncher.StartWithCrashRecoveryAsync(
                    robloxExe,
                    uri,
                    status =>
                    {
                        ProgressStatusText.Text = UiLocalization.Translate(status);
                        SetStatus(status);
                    },
                    _operationCts.Token);
                SetInstallResult("Status_RobloxLaunched");
            }
            else
            {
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

            var items = RecentGameItem.MergePlaces(favorites, places);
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

            var games = new GameInfoService(AppHttp.Shared);
            foreach (var item in items)
                ApplyGameInfo(item, games.GetCached(item.PlaceId));

            if (!_settings.FetchGameInfo) return;

            var toRefresh = items.Where(i => games.NeedsRefresh(i.PlaceId)).Select(i => i.PlaceId).ToList();
            if (toRefresh.Count == 0) return;

            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var fetched = await games.FetchManyAsync(toRefresh, timeoutCts.Token);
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
            if (!string.Equals(session.PlaceId, item.PlaceId, StringComparison.Ordinal) ||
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

    private async Task CheckForAppUpdateAsync()
    {
        if (Interlocked.Exchange(ref _appUpdateCheckStarted, 1) != 0) return;

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var update = await new AppUpdateService(AppHttp.Shared)
                .GetAvailableUpdateAsync(AppInfo.Version, timeout.Token);
            if (update is null || !IsLoaded) return;

            _availableAppUpdate = update;
            _appUpdateReleaseUri = update.ReleaseUri;
            AppUpdateText.Text = UiLocalization.FormatKey(
                "AppUpdate_Available", update.Version);
            if (update.CanSelfUpdate)
                AppUpdateDownloadButton.Content = UiLocalization.TranslateKey("AppUpdate_InstallNow");
            AppUpdatePanel.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            AppLog.Write("PieStrap güncelleme bilgisi alınamadı.", ex);
        }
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
        if (_appUpdateDownloading) return;

        if (_availableAppUpdate is { CanSelfUpdate: true } update)
        {
            _appUpdateDownloading = true;
            AppUpdateDownloadButton.IsEnabled = false;
            try
            {
                var updatesDir = Path.Combine(AppPaths.BaseDir, "updates");
                var progress = new Progress<double>(pct =>
                {
                    AppUpdateDownloadButton.Content = UiLocalization.FormatKey("AppUpdate_DownloadingPct", (int)Math.Round(pct));
                });
                var setupPath = await new AppUpdateService(AppHttp.Shared)
                    .DownloadVerifiedSetupAsync(update, updatesDir, progress);

                Process.Start(new ProcessStartInfo(setupPath) { UseShellExecute = true });
                Close();
                return;
            }
            catch (Exception ex)
            {
                AppLog.Write("PieStrap otomatik güncellemesi başarısız oldu.", ex);
                SetStatusKey("Status_AppUpdateFailed");
                AppUpdateDownloadButton.Content = UiLocalization.TranslateKey("AppUpdate_InstallNow");
                AppUpdateDownloadButton.IsEnabled = true;
            }
            finally
            {
                _appUpdateDownloading = false;
            }
            return;
        }

        AppUpdateReleaseNotes_Click(sender, e);
    }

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
            InstalledVersionText.Content = v is null ? UiLocalization.Translate("Roblox kurulmamış") : UiLocalization.FormatKey("Status_InstalledVersion", v);
            LaunchButtonText.Text = UiLocalization.Translate(v is null ? "Kur ve başlat" : "Roblox'u başlat");
            UpdateButton.Visibility = Visibility.Collapsed;
            if (v is null) return;

            var latest = await service.GetLatestVersionAsync(timeoutCts.Token);
            if (refreshId != Volatile.Read(ref _versionRefreshId)) return; // daha yeni bir yenileme başladı

            var newer = VersionCompare.IsNewer(latest, v);
            InstalledVersionText.Content = UiLocalization.FormatKey(newer ? "Status_UpdateAvailable" : "Status_InstalledCurrent", v);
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
        var enabled = sender is System.Windows.Controls.CheckBox cb && cb.IsChecked == true;
        _loading = true;
        try
        {
            MultiInstanceCheck.IsChecked = enabled;
            MultiInstanceAccountsCheck.IsChecked = enabled;
        }
        finally
        {
            _loading = false;
        }
        _settings.AllowMultipleInstances = enabled;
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
                UiLocalization.Translate("Onar / yeniden kur"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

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
            SetInstallResult("Status_RobloxReady");
            NotifyRobloxInstalled();
            RefreshInstalledVersion();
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
        }
    }

    private async Task<string> EnsureLatestRobloxAsync(CancellationToken cancellationToken = default)
    {
        var service = new RobloxVersionService(AppHttp.Shared, InstallRoot);
        var progress = new Progress<InstallProgress>(p =>
        {
            ProgressStatusText.Text = UiLocalization.Translate(p.Status);
            SetStatus(p.Status);
            ShowProgress(p.Percent);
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
            _discordProgressTrackingAllowed = false;
            await FinishDiscordInstallPresenceAsync();
        }
    }

    private void CancelOperation_Click(object sender, RoutedEventArgs e)
    {
        if (_operationCts is null) return;
        ProgressStatusText.Text = UiLocalization.Translate("Durduruluyor…");
        CancelOperationButton.IsEnabled = false;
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





