using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Collections.Concurrent;
using PieStrap.Services;

namespace PieStrap;

public partial class MainWindow
{
    private readonly WindowsNotificationService _windowsNotifications = new();
    private string? _notifiedUpdateVersion;
    private readonly Dictionary<int, Process> _observedRobloxProcesses = new();
    private readonly ConcurrentDictionary<int, byte> _intentionalRobloxShutdowns = new();
    private readonly System.Windows.Threading.DispatcherTimer _livePollTimer = new()
    {
        Interval = TimeSpan.FromSeconds(5),
    };
    private readonly System.Windows.Threading.DispatcherTimer _spotifyPollTimer = new()
    {
        Interval = TimeSpan.FromSeconds(2),
    };

    private readonly DiscordRichPresenceService _discordRpc = new();
    private bool _livePolling;
    private bool _discordInstallPresenceActive;
    private bool _discordProgressTrackingAllowed;
    private DateTime _discordInstallStartedUtc;
    private DateTime _lastDiscordInstallPresenceUpdateUtc;
    private string? _lastDiscordInstallPhase;
    private int _lastDiscordInstallProgressBucket = -1;
    private bool _wasRobloxRunning;
    private DateTime? _activeSessionStartUtc;
    private string? _activePlaceId;
    private long _breakReminderThresholdShown;
    private long _activeFpsTotal;
    private int _activeFpsSampleCount;
    private string? _activeFlagSignature;
    private string? _profileWarningPlaceId;
    private readonly List<int> _pingSamples = new();
    private string? _pingSamplesIp;
    private string? _pingSamplesJoinKey, _pingSamplesJobId;
    private DateTime _lastPingSampleUtc;
    private bool _highPingWarned;
    private DateTime _lastRecordedFpsSampleUtc;
    private string? _lastResolvedPlaceId;
    private string? _lastResolvedGameTitle;
    private string? _lastGeoIp;
    private string? _lastGeoRegion;
    private string? _lastNotifiedServerIp;
    private ServerLocationToastWindow? _serverLocationToast;
    private PingOverlayWindow? _pingOverlay;
    private MusicToastWindow? _spotifyToast;
    private MusicOverlayWindow? _spotifyOverlay;
    private NowPlayingTrackInfo? _latestSpotifyTrack;
    private bool _spotifyPolling;
    private string? _lastSpotifyTrackKey;
    private int _musicSelectionVersion;
    private bool _geoLookupInFlight;

    private static readonly Brush LiveDotBrush = CreateFrozenBrush(0x4A, 0xDE, 0x80);
    private static readonly Brush IdleDotBrush = CreateFrozenBrush(0x9C, 0xA3, 0xAF);

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private void InitLiveTracking()
    {
        _livePollTimer.Tick += async (_, _) =>
        {
            UpdateMemoryIndicator();
            await PollLiveStateAsync();
        };
        _livePollTimer.Start();
        _spotifyPollTimer.Tick += async (_, _) => await PollSpotifyAsync();
        _spotifyPollTimer.Start();
        Loaded += async (_, _) =>
        {
            UpdateMemoryIndicator();
            await PollLiveStateAsync();
            await PollSpotifyAsync();
        };
    }

    private void UpdateMemoryIndicator()
    {
        if (RamUsageText is null || RamUsagePill is null) return;

        var memory = SystemMemoryService.GetPhysicalMemoryStatus();
        if (memory is null || memory.Value.TotalBytes == 0)
        {
            RamUsageText.Text = UiLocalization.Translate("RAM bilgisi alınamadı");
            RamUsagePill.ToolTip = null;
            return;
        }

        const double bytesPerGigabyte = 1024d * 1024d * 1024d;
        var totalBytes = memory.Value.TotalBytes;
        var availableBytes = Math.Min(memory.Value.AvailableBytes, totalBytes);
        var usedBytes = totalBytes - availableBytes;
        var freeFraction = availableBytes / (double)totalBytes;
        var numberCulture = System.Globalization.CultureInfo.GetCultureInfo(
            string.Equals(_settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "tr-TR");
        var totalText = (totalBytes / bytesPerGigabyte).ToString("N1", numberCulture);
        var usedText = (usedBytes / bytesPerGigabyte).ToString("N1", numberCulture);
        var freeText = (availableBytes / bytesPerGigabyte).ToString("N1", numberCulture);
        var freePercentText = Math.Round(freeFraction * 100).ToString(numberCulture);

        var state = availableBytes < 2UL * 1024 * 1024 * 1024 || freeFraction < 0.08
            ? "BadBrush"
            : availableBytes < 4UL * 1024 * 1024 * 1024 || freeFraction < 0.18
                ? "WarnBrush"
                : "GoodBrush";

        var foreground = (SolidColorBrush)FindResource(state);
        // Arka plan resminin üstünde de okunsun diye kart rengiyle karıştırılır.
        var background = new SolidColorBrush(ThemeService.Mix(((SolidColorBrush)FindResource("CardSolidBrush")).Color, foreground.Color, 0.12));
        background.Freeze();

        RamUsageText.Text = UiLocalization.FormatKey("UiText_099E67DEDC26", usedText, freeText);
        RamUsagePill.ToolTip = UiLocalization.FormatKey(
            "UiText_FD5AE8E3A679",
            totalText, usedText, freeText, freePercentText);
        RamUsageText.Foreground = foreground;
        RamUsagePill.BorderBrush = foreground;
        RamUsagePill.Background = background;
    }

    private async Task CleanupLiveServicesAsync()
    {
        _livePollTimer.Stop();
        _spotifyPollTimer.Stop();
        _afkTimer.Stop();
        StopAutoMute();
        StopClips();
        StopGameLook();
        FinishServerPing();
        ClosePingOverlay();
        CloseSpotifyOverlay();
        _spotifyToast?.Close();
        _spotifyToast = null;
        foreach (var process in _observedRobloxProcesses.Values) process.Dispose();
        _observedRobloxProcesses.Clear();
        _windowsNotifications.Dispose();
        await _discordRpc.DisposeAsync();
    }

    private void NotifyRobloxInstalled()
    {
        if (_settings.EnableNotifications)
            _windowsNotifications.Show(UiLocalization.Translate("Roblox kuruldu"),
                UiLocalization.Translate("Roblox başarıyla kuruldu ve başlatılmaya hazır."));
    }

    private async Task PollLiveStateAsync()
    {
        if (_livePolling) return;
        _livePolling = true;
        try
        {
            var snapshot = await Task.Run(() => SessionTrackerService.ReadSnapshot(
                _settings.TrackGameActivity,
                includeServerIp: _settings.ShowPingOverlay));
            ObserveRobloxProcesses();
            KillRobloxButton.IsEnabled = IsRobloxProcessRunning();
            var nowUtc = DateTime.UtcNow;

            // Roblox iki yoklama arasında kapanıp yeniden açıldıysa eski oturumu bitir; ölçümler karışmasın.
            if (snapshot.IsRunning && _wasRobloxRunning && snapshot.StartedAtUtc != _activeSessionStartUtc)
                await FinishSessionAsync(nowUtc);

            if (snapshot.IsRunning)
            {
                if (!_wasRobloxRunning)
                {
                    ResetActiveFpsSamples();
                    _activeFlagSignature = ProfileFpsService.ReadAppliedSignature(
                        new RobloxVersionService(AppHttp.Shared, InstallRoot).GetInstalledExecutablePath());
                }
                if (!_wasRobloxRunning) _breakReminderThresholdShown = 0;
                _wasRobloxRunning = true;
                _activeSessionStartUtc ??= snapshot.StartedAtUtc ?? nowUtc;
                if (!string.IsNullOrWhiteSpace(snapshot.PlaceId))
                {
                    // Oturum son oyuna yazılır; önceki oyunun FPS'i ona karışmasın.
                    if (_activePlaceId is not null && !GamePlaces.SameGame(_activePlaceId, snapshot.PlaceId)) ResetActiveFpsSamples();
                    _activePlaceId = snapshot.PlaceId;
                }

                if (_settings.ShowPingOverlay)
                {
                    UpdatePingOverlay(snapshot.ServerIp, snapshot.FallbackServerIp);
                }
                else
                {
                    ClosePingOverlay();
                }
                AccumulateActiveGameFps();
                AccumulateServerPing(snapshot.ServerIp);
                CheckBreakReminder(snapshot.Elapsed);

                WarnIfProfileNotApplied();

                var gameTitle = await ResolveGameTitleAsync(_activePlaceId);
                var region = await ResolveRegionIfAllowedAsync(snapshot.ServerIp);

                TryShowServerLocationNotification(snapshot.ServerIp, region, gameTitle);

                UpdateLiveStatusCardRunning(snapshot.Elapsed, _activePlaceId, gameTitle, snapshot.ServerIp, region);
                UpdateTrayState(true, gameTitle, snapshot.Elapsed, ServerRegionService.GetCountryName(region));
                await SyncDiscordPresenceAsync(isRunning: true, gameTitle);
            }
            else
            {
                ClosePingOverlay();
                await FinishSessionAsync(nowUtc);

                await UpdateLiveStatusCardIdleAsync();
                UpdateTrayState(false, null, TimeSpan.Zero);
                await SyncDiscordPresenceAsync(isRunning: false, gameTitle: null);
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Canlı durum yoklaması başarısız", ex);
        }
        finally
        {
            _livePolling = false;
        }
    }

    private void AccumulateServerPing(string? serverIp)
    {
        // Aynı şehirdeki sunucular tek adresi paylaşabilir; yeni giriş de yeni sunucu sayılır.
        if (serverIp != _pingSamplesIp || _lastJoinKey != _pingSamplesJoinKey)
        {
            FinishServerPing();
            _pingSamplesIp = serverIp;
            _pingSamplesJoinKey = _lastJoinKey;
            _pingSamplesJobId = _lastJoinKey is null ? null : _settings.ServerHistory.FirstOrDefault()?.JobId; // en son girilen en baştadır
        }
        if (serverIp is null || !_settings.TrackGameActivity || !_settings.ShowPingOverlay ||
            _pingOverlay?.CurrentPingSample is not { } sample || sample.SampledAtUtc <= _lastPingSampleUtc) return;

        _lastPingSampleUtc = sample.SampledAtUtc;
        _pingSamples.Add(sample.Reading.Ms);
        if (_pingSamples.Count > 2000) _pingSamples.RemoveAt(0);
        WarnIfPingIsHigh();
    }

    /// <summary>Süren sunucunun ölçümü; ülke bilinmiyorsa veya bir dakikadan az ölçüldüyse null.</summary>
    private Models.ServerPingRecord? LiveServerPing() => ServerPingService.Summarize(_pingSamples,
        _pingSamplesIp is null ? null
        : _pingSamplesIp == _lastGeoIp && ServerRegionService.GetCountryCode(_lastGeoRegion) is { } country ? country
        : _countryByIp.GetValueOrDefault(_pingSamplesIp), DateTime.UtcNow);

    private void FinishServerPing()
    {
        var record = LiveServerPing();
        if (_pingSamples.Count >= ServerPingService.MinimumSamples && _settings.ServerHistory.Find(s => s.JobId == _pingSamplesJobId) is { } server)
            server.PingMs = _pingSamples.Order().ElementAt(_pingSamples.Count / 2);
        _pingSamples.Clear();
        _pingSamplesIp = null;
        _highPingWarned = false;
        if (record is null) return;
        ServerPingService.Add(_settings, record);
        SaveSettingsNow();
    }

    /// <summary>Ping alışılmışın çok üstündeyse sunucu başına bir kez haber verir; kendiliğinden sunucu değiştirmez.</summary>
    private void WarnIfPingIsHigh()
    {
        if (_highPingWarned || !_settings.EnableNotifications || _activePlaceId is not { } placeId ||
            ServerPingService.FindUsualPingIfBad(_settings, _pingSamples) is not int usual) return;
        _highPingWarned = true;
        var current = _pingSamples.Order().ElementAt(_pingSamples.Count / 2);
        new MusicToastWindow("PIESTRAP",
            UiLocalization.FormatKey("ServerPing_HighTitle", current, usual),
            UiLocalization.TranslateKey("ServerPing_HighDetail"),
            async () => await LeaveHighPingServerAsync(placeId)).Show();
    }

    private async Task FinishSessionAsync(DateTime nowUtc)
    {
        FinishServerPing();
        var recorded = false;
        if (_wasRobloxRunning && _activeSessionStartUtc is DateTime startedUtc)
        {
            var elapsed = nowUtc > startedUtc ? nowUtc - startedUtc : TimeSpan.Zero;
            recorded = _settings.TrackGameActivity && SessionTrackerService.RecordCompletedSession(
                _settings, elapsed, _activePlaceId, nowUtc, _activeFpsTotal, _activeFpsSampleCount, _activeFlagSignature);
        }

        ResetActiveFpsSamples();
        _activeFlagSignature = null;
        _profileWarningPlaceId = null;
        _breakReminderThresholdShown = 0;
        _wasRobloxRunning = false;
        _activeSessionStartUtc = null;
        _activePlaceId = null;
        _lastGeoIp = null;
        _lastGeoRegion = null;
        _lastNotifiedServerIp = null;

        if (!recorded) return;
        SaveSettingsNow();
        RefreshSessionStatsUi();
        await LoadRecentPlacesAsync();
    }

    /// <summary>Oyuna Roblox ana sayfasından girildiyse seçili profil uygulanmamıştır; oyun başına bir kez haber ver.</summary>
    private void WarnIfProfileNotApplied()
    {
        if (!_settings.EnableNotifications || _activePlaceId is not { } placeId || GamePlaces.SameGame(_profileWarningPlaceId, placeId)) return;
        var profile = ProfileFpsService.FindUnappliedProfile(_settings, placeId, _activeFlagSignature);
        if (profile is null) return;
        _profileWarningPlaceId = placeId;
        new MusicToastWindow("PIESTRAP",
            UiLocalization.FormatKey("ProfileFps_ToastTitle", profile),
            UiLocalization.TranslateKey("ProfileFps_ToastDetail"),
            async () => await RejoinWithProfileAsync(placeId)).Show();
    }

    private void AccumulateActiveGameFps()
    {
        if (!_settings.TrackGameActivity || !_settings.ShowPingOverlay ||
            !DesktopShortcutService.IsValidPlaceId(_activePlaceId))
            return;

        var sample = _pingOverlay?.CurrentFpsSample;
        if (sample is null || sample.Value.SampledAtUtc <= _lastRecordedFpsSampleUtc) return;

        _activeFpsTotal += sample.Value.Fps;
        _activeFpsSampleCount++;
        _lastRecordedFpsSampleUtc = sample.Value.SampledAtUtc;
    }

    /// <summary>Süren oturumun henüz kaydedilmemiş ölçümü; "Hangi profil daha hızlı?" ekranı canlı gösterir.</summary>
    private Models.GameSessionRecord? LiveFpsSession() =>
        !_wasRobloxRunning || !_settings.TrackGameActivity || !_settings.ShowPingOverlay ? null : new()
        {
            PlaceId = _activePlaceId,
            FpsTotal = _activeFpsTotal,
            FpsSampleCount = _activeFpsSampleCount,
            FlagSignature = _activeFlagSignature,
        };

    private void ResetActiveFpsSamples()
    {
        _activeFpsTotal = 0;
        _activeFpsSampleCount = 0;
        _lastRecordedFpsSampleUtc = DateTime.MinValue;
    }

    private void CheckBreakReminder(TimeSpan elapsed)
    {
        if (!_settings.EnableNotifications || !_settings.BreakReminderEnabled || _settings.BreakReminderMinutes <= 0) return;
        var threshold = (long)Math.Floor(elapsed.TotalMinutes / _settings.BreakReminderMinutes);
        if (threshold <= _breakReminderThresholdShown) return;

        _breakReminderThresholdShown = threshold;
        _windowsNotifications.Show(
            UiLocalization.TranslateKey("BreakReminder_Title"),
            UiLocalization.FormatKey("BreakReminder_Message", _settings.BreakReminderMinutes));
    }

    private void BreakReminder_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.BreakReminderEnabled = BreakReminderCheck.IsChecked == true;
        BreakReminderIntervalBox.IsEnabled = _settings.BreakReminderEnabled;
        SaveSettingsNow();
    }

    private void BreakReminderInterval_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || BreakReminderIntervalBox.SelectedValue is not string value ||
            !int.TryParse(value, out var minutes)) return;
        _settings.BreakReminderMinutes = minutes;
        SaveSettingsNow();
    }

    private void UpdateTrayState(bool isRunning, string? gameTitle, TimeSpan sessionElapsed, string? serverCountry = null)
    {
        _robloxRunning = isRunning;
        UpdateWallpaperPlayback();
        var memory = SystemMemoryService.GetPhysicalMemoryStatus();
        var usedMemoryGb = memory is { TotalBytes: > 0 }
            ? (memory.Value.TotalBytes - Math.Min(memory.Value.AvailableBytes, memory.Value.TotalBytes)) / (1024d * 1024d * 1024d)
            : (double?)null;
        var totalPlayTime = TimeSpan.FromSeconds(Math.Max(0, _settings.TotalTrackedSeconds));
        _windowsNotifications.UpdateTrayState(isRunning, gameTitle, sessionElapsed, totalPlayTime,
            _settings.FastFlags?.Count ?? 0, usedMemoryGb, serverCountry);
    }

    private void UpdatePingOverlay(string? serverIp, string? fallbackServerIp = null)
    {
        try
        {
            IntPtr targetHandle = IntPtr.Zero;
            foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
            {
                try
                {
                    if (!process.HasExited && process.MainWindowHandle != IntPtr.Zero)
                        targetHandle = process.MainWindowHandle;
                }
                catch (Exception ex) { AppLog.Write("Roblox pencere tutamacı okunamadı.", ex); }
                finally { process.Dispose(); }
            }

            if (targetHandle == IntPtr.Zero) { ClosePingOverlay(); return; }

            _pingOverlay ??= new PingOverlayWindow();
            _pingOverlay.SetTarget(targetHandle);
            _pingOverlay.SetPosition(_settings.PingOverlayPosition);
            _pingOverlay.SetServerIp(serverIp, fallbackServerIp);
            if (!_pingOverlay.IsVisible) _pingOverlay.Show();
        }
        catch (Exception ex)
        {
            AppLog.Write("Ping göstergesi güncellenemedi.", ex);
        }
    }

    private void ClosePingOverlay()
    {
        _pingOverlay?.Close();
        _pingOverlay = null;
    }

    private async void ShowPingOverlayCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ShowPingOverlay = ShowPingOverlayCheck.IsChecked == true;
        PingOverlayPositionBox.IsEnabled = _settings.ShowPingOverlay;
        SaveSettingsNow();
        await PollLiveStateAsync();
    }

    private void PingOverlayPositionBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || PingOverlayPositionBox.SelectedValue is not string position) return;
        _settings.PingOverlayPosition = position;
        _pingOverlay?.SetPosition(position);
        SaveSettingsNow();
    }

    private async void ShowSpotifyToastCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ShowSpotifySongToast = ShowSpotifyToastCheck.IsChecked == true;
        SaveSettingsNow();
        await PollSpotifyAsync();
    }

    private async void ShowSpotifyOverlayCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ShowSpotifyOverlay = ShowSpotifyOverlayCheck.IsChecked == true;
        SpotifyOverlayPositionBox.IsEnabled = _settings.ShowSpotifyOverlay;
        SpotifyOverlayControlsCheck.IsEnabled = _settings.ShowSpotifyOverlay;
        SaveSettingsNow();
        await PollSpotifyAsync();
    }

    private void SpotifyOverlayControlsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.SpotifyOverlayControls = SpotifyOverlayControlsCheck.IsChecked == true;
        _spotifyOverlay?.SetControlsEnabled(_settings.SpotifyOverlayControls);
        SaveSettingsNow();
    }

    private void SpotifyOverlayPositionBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || SpotifyOverlayPositionBox.SelectedValue is not string position) return;
        _settings.SpotifyOverlayPosition = position;
        _spotifyOverlay?.SetPosition(position);
        SaveSettingsNow();
    }

    private async void MusicSourceBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || MusicSourceBox.SelectedValue is not string sourceApp) return;

        _settings.MusicSourceApp = sourceApp;
        _musicSelectionVersion++;
        _lastSpotifyTrackKey = null;
        _latestSpotifyTrack = null;
        _spotifyToast?.Close();
        _spotifyToast = null;
        CloseSpotifyOverlay();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        MusicSourceSelectorFrame.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.68, 1, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
        if (MusicSourceSelectorFrame.RenderTransform is TranslateTransform translate)
        {
            translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(5, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
        }

        SaveSettingsNow();
        await PollSpotifyAsync();
    }

    private async Task PollSpotifyAsync()
    {
        if (_spotifyPolling) return;
        var needForDiscord = _settings.EnableDiscordRpc && _settings.DiscordShowSpotify;
        if (!_settings.ShowSpotifySongToast && !_settings.ShowSpotifyOverlay && !needForDiscord)
        {
            CloseSpotifyOverlay();
            _lastSpotifyTrackKey = null;
            _latestSpotifyTrack = null;
            return;
        }

        _spotifyPolling = true;
        var selectedSource = _settings.MusicSourceApp;
        var selectionVersion = _musicSelectionVersion;
        try
        {
            var track = await MusicNowPlayingService.GetCurrentTrackAsync(
                selectedSource, includeArtwork: _settings.ShowSpotifySongToast);
            if (selectionVersion != _musicSelectionVersion) return;
            _latestSpotifyTrack = track;
            if (track is null)
            {
                CloseSpotifyOverlay();
                _lastSpotifyTrackKey = null;
                return;
            }

            if (track.IsPlaying && !string.Equals(track.TrackKey, _lastSpotifyTrackKey, StringComparison.Ordinal))
            {
                _lastSpotifyTrackKey = track.TrackKey;
                if (_settings.ShowSpotifySongToast)
                {
                    _spotifyToast?.Close();
                    _spotifyToast = new MusicToastWindow(track) { Owner = this };
                    _spotifyToast.Show();
                }
            }

            if (_settings.ShowSpotifyOverlay)
            {
                if (_spotifyOverlay is null)
                {
                    _spotifyOverlay = new MusicOverlayWindow();
                    _spotifyOverlay.PlaybackActionRequested += async () =>
                    {
                        await Task.Delay(250);
                        await PollSpotifyAsync();
                    };
                }
                _spotifyOverlay.MusicSourceApp = selectedSource;
                _spotifyOverlay.SetPosition(_settings.SpotifyOverlayPosition);
                _spotifyOverlay.SetControlsEnabled(_settings.SpotifyOverlayControls);
                _spotifyOverlay.UpdateTrack(track);
                if (!_spotifyOverlay.IsVisible) _spotifyOverlay.Show();
            }
            else
            {
                CloseSpotifyOverlay();
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Seçili müzik uygulamasının bilgisi okunamadı.", ex);
        }
        finally
        {
            _spotifyPolling = false;
        }
    }

    private void CloseSpotifyOverlay()
    {
        _spotifyOverlay?.Close();
        _spotifyOverlay = null;
    }

    private void RefreshSessionStatsUi()
    {
        if (SessionStatsText is null) return;
        var nowLocal = DateTime.Now;
        var monday = nowLocal.Date.AddDays(-(((int)nowLocal.DayOfWeek + 6) % 7));
        var weekStartUtc = TimeZoneInfo.ConvertTimeToUtc(monday, TimeZoneInfo.Local);
        var nowUtc = DateTime.UtcNow;
        var week = SessionTrackerService.GetPeriodTotals(_settings, weekStartUtc, nowUtc.AddTicks(1));
        if (_settings.TotalTrackedSeconds <= 0 && (_settings.GameSessions?.Count ?? 0) == 0 &&
            !SessionTrackerService.GetLifetimeGameTotals(_settings).Any())
        {
            SessionStatsText.Text = UiLocalization.Translate("No playtime has been recorded yet.");
            if (PlaytimeChartsPanel is not null) PlaytimeChartsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        var lines = new List<string>
        {
            UiLocalization.FormatKey("SessionStats_TotalTime", SessionTrackerService.FormatDurationShort(_settings.TotalTrackedSeconds)),
            UiLocalization.FormatKey("UiText_WeekStats", SessionTrackerService.FormatDurationShort(week.Seconds), week.Sessions),
            UiLocalization.TranslateKey("SessionStats_ThisWeekGames")
        };
        foreach (var game in SessionTrackerService.GetGameTotals(_settings, weekStartUtc, nowUtc.AddTicks(1)).Take(5))
        {
            if (string.IsNullOrWhiteSpace(game.PlaceId)) continue;
            var title = new GameInfoService(AppHttp.Shared).GetCached(game.PlaceId)?.Name ?? game.PlaceId;
            lines.Add($"• {title} — {SessionTrackerService.FormatDurationShort(game.Seconds)}");
        }

        lines.Add(UiLocalization.TranslateKey("SessionStats_LifetimeGames"));
        foreach (var game in SessionTrackerService.GetLifetimeGameTotals(_settings).Take(5))
        {
            var title = new GameInfoService(AppHttp.Shared).GetCached(game.PlaceId)?.Name ?? game.PlaceId;
            lines.Add($"• {title} — {SessionTrackerService.FormatDurationShort(game.Seconds)}");
        }
        SessionStatsText.Text = string.Join(Environment.NewLine, lines);
        RefreshPlaytimeChartsUi();
    }

    private sealed record ChartBarItem(string DayLabel, string ValueLabel, double BarHeight, string Tooltip);

    private void RefreshPlaytimeChartsUi()
    {
        if (PlaytimeChartsPanel is null || PlaytimeChartItems is null || FpsChartItems is null || FpsChartEmptyText is null)
            return;

        var series = SessionTrackerService.GetDailySeries(_settings, days: 7);
        var maxSeconds = Math.Max(60L, series.Max(p => p.Seconds));
        const double maxBarHeight = 64.0;
        var culture = UiLocalization.Culture;

        PlaytimeChartItems.ItemsSource = series.Select(p =>
        {
            var height = p.Seconds > 0 ? Math.Max(4.0, (double)p.Seconds / maxSeconds * maxBarHeight) : 2.0;
            var label = p.Seconds <= 0 ? "0" : SessionTrackerService.FormatDurationShort(p.Seconds);
            var day = p.LocalDate.ToString("ddd", culture);
            var tip = p.LocalDate.ToString("d", culture) + ": " + SessionTrackerService.FormatDurationShort(p.Seconds);
            return new ChartBarItem(day, label, height, tip);
        }).ToList();

        var fpsValues = series.Where(p => p.AverageFps.HasValue).Select(p => p.AverageFps!.Value).ToList();
        if (fpsValues.Count == 0)
        {
            FpsChartItems.Visibility = Visibility.Collapsed;
            FpsChartEmptyText.Visibility = Visibility.Visible;
        }
        else
        {
            FpsChartItems.Visibility = Visibility.Visible;
            FpsChartEmptyText.Visibility = Visibility.Collapsed;
            var maxFps = Math.Max(60.0, fpsValues.Max());
            FpsChartItems.ItemsSource = series.Select(p =>
            {
                var fps = p.AverageFps;
                var height = fps.HasValue ? Math.Max(4.0, fps.Value / maxFps * maxBarHeight) : 2.0;
                var label = fps.HasValue ? $"{Math.Round(fps.Value):0}" : "—";
                var day = p.LocalDate.ToString("ddd", culture);
                var tip = p.LocalDate.ToString("d", culture) + (fps.HasValue ? $": {Math.Round(fps.Value):0} FPS" : ": —");
                return new ChartBarItem(day, label, height, tip);
            }).ToList();
        }

        PlaytimeChartsPanel.Visibility = Visibility.Visible;
    }

    private void ObserveRobloxProcesses()
    {
        foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
        {
            int processId;
            try
            {
                processId = process.Id;
            }
            catch
            {
                process.Dispose();
                continue;
            }

            if (_observedRobloxProcesses.ContainsKey(processId)) { process.Dispose(); continue; }
            _observedRobloxProcesses[processId] = process;
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                try
                {
                    var exitCode = process.ExitCode;
                    if (exitCode != 0 && !_intentionalRobloxShutdowns.ContainsKey(processId) && _settings.EnableNotifications)
                        Dispatcher.BeginInvoke(() => _windowsNotifications.Show(
                            UiLocalization.Translate("Roblox beklenmedik şekilde kapandı"),
                            UiLocalization.FormatKey("Status_RobloxExitCode", exitCode)));
                }
                catch (InvalidOperationException) { }
                finally
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (_observedRobloxProcesses.Remove(processId, out var exited)) exited.Dispose();
                        _intentionalRobloxShutdowns.TryRemove(processId, out _);
                    });
                }
            };
        }
    }

    private async void KillRoblox_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            this,
            UiLocalization.Translate("Roblox Player ve başlatıcı işlemleri zorla kapatılacak. Devam eden oyundaki ilerlemen kaybolabilir. Devam edilsin mi?"),
            UiLocalization.Translate("Roblox'u tamamen kapat"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning, "Dlg_CloseRoblox");
        if (answer != MessageBoxResult.Yes) return;

        foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
        {
            _intentionalRobloxShutdowns.TryAdd(process.Id, 0);
            process.Dispose();
        }
        KillRobloxButton.IsEnabled = false;
        try
        {
            var summary = await Task.Run(KillRobloxProcesses);
            await PollLiveStateAsync();

            if (summary.Killed == 0 && summary.Failed == 0)
                SetStatus("Çalışan Roblox işlemi bulunamadı.");
            else if (summary.Failed == 0)
                SetStatus("Roblox tamamen kapatıldı.");
            else
                SetStatusKey("Status_RobloxProcessesClosed", summary.Killed, summary.Failed);
        }
        catch (Exception ex)
        {
            ShowError("Roblox kapatılamadı", "Hata", ex);
        }
        finally
        {
            KillRobloxButton.IsEnabled = IsRobloxProcessRunning();
        }
    }

    private static (int Killed, int Failed) KillRobloxProcesses()
    {
        var killed = 0;
        var failed = 0;
        foreach (var name in new[] { "RobloxPlayerBeta", "RobloxPlayerLauncher" })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        if (process.HasExited) continue;
                        // İlk 30 saniyede kapatılınca çökme sanılıp yeniden açılmasın.
                        if (name == "RobloxPlayerBeta") RobloxLauncher.MarkIntentionalExit(process.Id);
                        process.Kill(entireProcessTree: true);
                        if (process.WaitForExit(5000)) killed++;
                        else failed++;
                    }
                    catch
                    {
                        failed++;
                    }
                }
            }
        }
        return (killed, failed);
    }

    private static bool IsRobloxProcessRunning()
    {
        foreach (var name in new[] { "RobloxPlayerBeta", "RobloxPlayerLauncher" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Any(process =>
                {
                    try { return !process.HasExited; }
                    catch { return false; }
                })) return true;
            }
            finally
            {
                foreach (var process in processes) process.Dispose();
            }
        }
        return false;
    }

    private void TryShowServerLocationNotification(string? ip, string? location, string? gameTitle)
    {
        if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(location) ||
            string.Equals(_lastNotifiedServerIp, ip, StringComparison.Ordinal))
            return;

        var country = ServerRegionService.GetCountryName(location);
        if (string.IsNullOrWhiteSpace(country)) return;

        _lastNotifiedServerIp = ip;
        try
        {
            _serverLocationToast?.Close();
            var countryCode = ServerRegionService.GetCountryCode(location);
            _serverLocationToast = new ServerLocationToastWindow(country, countryCode, gameTitle) { Owner = this };
            _serverLocationToast.Show();
        }
        catch (InvalidOperationException ex)
        {
            AppLog.Write("Sunucu konumu bildirimi gösterilemedi.", ex);
        }
    }

    private async Task<string?> ResolveGameTitleAsync(string? placeId)
    {
        if (!_settings.TrackGameActivity || !DesktopShortcutService.IsValidPlaceId(placeId))
            return null;

        if (string.Equals(_lastResolvedPlaceId, placeId, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(_lastResolvedGameTitle))
            return _lastResolvedGameTitle;

        var games = new GameInfoService(AppHttp.Shared);
        var cached = games.GetCached(placeId!);
        if (!string.IsNullOrWhiteSpace(cached.Name))
        {
            _lastResolvedPlaceId = placeId;
            _lastResolvedGameTitle = cached.Name;
            return cached.Name;
        }

        if (!_settings.FetchGameInfo) return null;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var fresh = await games.FetchAsync(placeId!, cts.Token);
            if (!string.IsNullOrWhiteSpace(fresh.Name))
            {
                _lastResolvedPlaceId = placeId;
                _lastResolvedGameTitle = fresh.Name;
                return fresh.Name;
            }
        }
        catch
        {
            // Oyun adı alınamazsa place numarası ile devam edilir.
        }
        return null;
    }

    private async Task<string?> ResolveRegionIfAllowedAsync(string? ip)
    {
        if (!_settings.TrackGameActivity || !_settings.LookupServerLocation || string.IsNullOrWhiteSpace(ip))
            return null;

        if (string.Equals(_lastGeoIp, ip, StringComparison.Ordinal))
            return _lastGeoRegion;

        if (_geoLookupInFlight) return _lastGeoRegion;
        _geoLookupInFlight = true;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var region = await ServerRegionService.LookupAsync(ip, AppHttp.Shared, cts.Token);
            _lastGeoIp = ip;
            _lastGeoRegion = region;
            return region;
        }
        catch
        {
            _lastGeoIp = ip;
            _lastGeoRegion = null;
            return null;
        }
        finally
        {
            _geoLookupInFlight = false;
        }
    }

    private void UpdateLiveStatusCardRunning(
        TimeSpan elapsed,
        string? placeId,
        string? gameTitle,
        string? serverIp,
        string? region)
    {
        if (!_settings.ShowLiveStatus)
        {
            LiveStatusCard.Visibility = Visibility.Collapsed;
            return;
        }

        LiveStatusCard.Visibility = Visibility.Visible;
        LiveStatusDot.Fill = LiveDotBrush;

        var titlePart = !string.IsNullOrWhiteSpace(gameTitle) ? gameTitle
            : DesktopShortcutService.IsValidPlaceId(placeId) ? $"Place {placeId}"
            : null;
        LiveStatusTitleText.Text = titlePart is null ? UiLocalization.Translate("Roblox çalışıyor")
            : UiLocalization.FormatKey("Status_RobloxPlaying", titlePart);

        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(region))
            details.Add(UiLocalization.FormatKey("Status_EstimatedRegion", region));
        else if (!string.IsNullOrWhiteSpace(serverIp))
            details.Add(_settings.LookupServerLocation ? UiLocalization.Translate("Sunucu: ") + serverIp : UiLocalization.Translate("Konum gizli (Sunucular sayfasından açılabilir)"));
        else
            details.Add(UiLocalization.Translate(_settings.TrackGameActivity ? "Aktif oturum izleniyor" : "Etkinlik takibi kapalı"));

        LiveStatusDetailText.Text = string.Join(" · ", details);
        LiveStatusElapsedText.Text = SessionTrackerService.FormatElapsedClock(elapsed);
        LiveStatusElapsedText.Visibility = Visibility.Visible;
    }

    private async Task UpdateLiveStatusCardIdleAsync()
    {
        if (!_settings.ShowLiveStatus || _settings.TotalSessionCount <= 0)
        {
            LiveStatusCard.Visibility = Visibility.Collapsed;
            return;
        }

        var lastTitle = await ResolveGameTitleAsync(_settings.LastSessionPlaceId);
        var summary = SessionTrackerService.FormatSessionSummary(_settings, lastTitle);
        if (string.IsNullOrWhiteSpace(summary))
        {
            LiveStatusCard.Visibility = Visibility.Collapsed;
            return;
        }

        LiveStatusCard.Visibility = Visibility.Visible;
        LiveStatusDot.Fill = IdleDotBrush;
        LiveStatusTitleText.Text = UiLocalization.Translate("Oturum özeti");
        LiveStatusDetailText.Text = UiLocalization.Translate(summary);
        LiveStatusElapsedText.Visibility = Visibility.Collapsed;
    }

    private async void ShowLiveStatusCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ShowLiveStatus = ShowLiveStatusCheck.IsChecked == true;
        SaveSettingsNow();
        await PollLiveStateAsync();
    }

    private async void ResetSessionHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.TotalSessionCount == 0 && _settings.TotalTrackedSeconds == 0 && (_settings.GameSessions?.Count ?? 0) == 0)
        {
            SetStatus("Kayıtlı oturum geçmişi zaten boş.");
            return;
        }
        SessionTrackerService.ResetHistory(_settings);
        SaveSettingsNow();
        RefreshSessionStatsUi();
        await PollLiveStateAsync();
        SetStatus("Oturum geçmişi sıfırlandı.");
    }

    private async Task SyncDiscordPresenceAsync(bool isRunning, string? gameTitle)
    {
        if (!_settings.EnableDiscordRpc)
        {
            await _discordRpc.DisableAsync("Devre dışı.");
            DiscordRpcStatusText.Text = UiLocalization.Translate(_discordRpc.StatusText);
            return;
        }

        if (!DiscordIpcCodec.IsValidClientId(AppInfo.DiscordApplicationId))
        {
            await _discordRpc.DisableAsync("PieStrap Discord Application ID geçersiz.");
            DiscordRpcStatusText.Text = UiLocalization.Translate(_discordRpc.StatusText);
            return;
        }

        if (_discordInstallPresenceActive) return;

        if (!isRunning)
        {
            var installed = new RobloxVersionService(AppHttp.Shared, InstallRoot).GetInstalledVersion() is not null;
            var idleState = !installed
                ? "PieStrap launcher is open"
                : !_settings.ApplyFastFlagsOnLaunch
                    ? "Roblox installed · FastFlags disabled"
                    : $"Roblox installed · {_fastFlagService.BuildEffectiveFlags(_settings).Keys.Count(FastFlagService.AllowedFlags.Contains)} active FastFlags";
            await _discordRpc.UpdatePresenceAsync(
                AppInfo.DiscordApplicationId,
                "PieStrap",
                idleState,
                startedAtUtc: null);
            DiscordRpcStatusText.Text = UiLocalization.Translate(_discordRpc.StatusText);
            return;
        }

        var showTitle = _settings.DiscordShowGameName && _settings.TrackGameActivity && !string.IsNullOrWhiteSpace(gameTitle);
        var gameBase = showTitle ? gameTitle! : "Roblox";
        var (details, state, largeText) = BuildDiscordRunningLines(gameBase, showTitle);
        var started = _settings.DiscordShowElapsed ? _activeSessionStartUtc : null;

        await _discordRpc.UpdatePresenceAsync(AppInfo.DiscordApplicationId, details, state, started, largeText: largeText);
        DiscordRpcStatusText.Text = UiLocalization.Translate(_discordRpc.StatusText);
    }

    private (string Details, string State, string LargeText) BuildDiscordRunningLines(string gameBase, bool showTitle)
    {
        var detailsText = _settings.DiscordShowServerRegion && !string.IsNullOrWhiteSpace(_lastGeoRegion)
            ? $"{gameBase} · {_lastGeoRegion}"
            : gameBase;

        var hoverParts = new List<string>();
        if (_settings.DiscordShowProfile)
        {
            var profile = !string.IsNullOrWhiteSpace(_activePlaceId)
                ? _fastFlagService.ResolveProfileForGame(_settings, _activePlaceId)
                : _settings.ActiveFastFlagProfile;
            if (!string.IsNullOrWhiteSpace(profile))
                hoverParts.Add($"Profile: {(profile == "Varsayılan" ? "Default" : profile)}") /* Discord metinleri her dilde İngilizce */;
        }
        if (_settings.DiscordShowPerf && _pingOverlay?.CurrentPerfSummary is string perf)
            hoverParts.Add(perf);

        var largeText = hoverParts.Count > 0
            ? TruncateDiscordField($"PieStrap · {string.Join(" · ", hoverParts)}")
            : "PieStrap";

        string stateText;
        if (_settings.DiscordShowSpotify && _latestSpotifyTrack is { IsPlaying: true } track)
        {
            stateText = $"♫ {track.DisplayText}";
        }
        else if (hoverParts.Count > 0)
        {
            stateText = string.Join(" · ", hoverParts);
        }
        else
        {
            stateText = showTitle ? "Playing Roblox" : "Game session is active";
        }

        return (TruncateDiscordField(detailsText), TruncateDiscordField(stateText), largeText);
    }

    private static string TruncateDiscordField(string value) =>
        value.Length > 128 ? value[..125] + "..." : value;

    private async Task UpdateDiscordInstallPresenceAsync(InstallProgress progress)
    {
        if (!_discordProgressTrackingAllowed || !_settings.EnableDiscordRpc || !DiscordIpcCodec.IsValidClientId(AppInfo.DiscordApplicationId) ||
            progress.Percent <= 0 || progress.Percent >= 100)
            return;

        var phase = progress.Phase == InstallPhase.Downloading ? "download" : "install";
        var percentBucket = Math.Clamp((int)progress.Percent / 10, 0, 9);
        var now = DateTime.UtcNow;
        var phaseChanged = !string.Equals(_lastDiscordInstallPhase, phase, StringComparison.Ordinal);
        if (_discordInstallPresenceActive && !phaseChanged &&
            (percentBucket == _lastDiscordInstallProgressBucket ||
             now - _lastDiscordInstallPresenceUpdateUtc < TimeSpan.FromSeconds(15)))
            return;

        if (!_discordInstallPresenceActive)
        {
            _discordInstallPresenceActive = true;
            _discordInstallStartedUtc = now;
            _lastDiscordInstallPresenceUpdateUtc = DateTime.MinValue;
            _lastDiscordInstallPhase = null;
            _lastDiscordInstallProgressBucket = -1;
            phaseChanged = true;
        }

        _lastDiscordInstallPhase = phase;
        _lastDiscordInstallProgressBucket = percentBucket;
        _lastDiscordInstallPresenceUpdateUtc = now;
        var percent = Math.Clamp((int)Math.Round(progress.Percent), 0, 99);
        var details = phase == "download" ? "Downloading Roblox" : "Installing Roblox";
        var state = phase == "download" ? $"Downloading · {percent}%" : $"Installing · {percent}%";
        try
        {
            await _discordRpc.UpdatePresenceAsync(AppInfo.DiscordApplicationId, details, state,
                _settings.DiscordShowElapsed ? _discordInstallStartedUtc : null);
            DiscordRpcStatusText.Text = UiLocalization.Translate(_discordRpc.StatusText);
        }
        catch (Exception ex) { AppLog.Write("Discord indirme durumu güncellenemedi.", ex); }
    }

    private async Task FinishDiscordInstallPresenceAsync()
    {
        if (!_discordInstallPresenceActive) return;
        _discordInstallPresenceActive = false;
        _lastDiscordInstallPhase = null;
        _lastDiscordInstallProgressBucket = -1;
        try
        {
            await SyncDiscordPresenceAsync(IsRobloxProcessRunning(), _lastResolvedGameTitle);
        }
        catch (Exception ex) { AppLog.Write("Discord kurulum sonrası durumu güncellenemedi.", ex); }
    }

    private async void DiscordRpcSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.EnableDiscordRpc = EnableDiscordRpcCheck.IsChecked == true;
        _settings.DiscordShowGameName = DiscordShowGameNameCheck.IsChecked == true;
        _settings.DiscordShowElapsed = DiscordShowElapsedCheck.IsChecked == true;
        _settings.DiscordShowServerRegion = DiscordShowServerRegionCheck.IsChecked == true;
        _settings.DiscordShowSpotify = DiscordShowSpotifyCheck.IsChecked == true;
        _settings.DiscordShowProfile = DiscordShowProfileCheck.IsChecked == true;
        _settings.DiscordShowPerf = DiscordShowPerfCheck.IsChecked == true;
        RefreshDiscordPreview();
        SaveSettingsNow();

        if (_settings.EnableDiscordRpc && !DiscordIpcCodec.IsValidClientId(AppInfo.DiscordApplicationId))
        {
            SetStatus("PieStrap Discord Application ID geçersiz.");
        }
        await PollLiveStateAsync();
    }

    private void RefreshDiscordPreview()
    {
        var showGameName = DiscordShowGameNameCheck.IsChecked == true;
        var details = showGameName
            ? UiLocalization.Translate("Örnek Roblox oyunu")
            : "Roblox";
        if (DiscordShowServerRegionCheck.IsChecked == true)
            details += " · " + UiLocalization.Translate("Sunucu bölgesi");

        DiscordPreviewDetailsText.Text = details;

        if (DiscordShowSpotifyCheck.IsChecked == true)
        {
            DiscordPreviewStateText.Text = "♫ " + UiLocalization.Translate("Müzik parçası (çalarken)");
        }
        else
        {
            var extraLines = new List<string>();
            if (DiscordShowProfileCheck.IsChecked == true)
                extraLines.Add(UiLocalization.Translate("Aktif FastFlag profili"));
            if (DiscordShowPerfCheck.IsChecked == true)
                extraLines.Add(UiLocalization.Translate("FPS ve ping"));

            DiscordPreviewStateText.Text = extraLines.Count > 0
                ? string.Join(" · ", extraLines)
                : UiLocalization.Translate(showGameName ? "Roblox oynanıyor" : "Oyun oturumu etkin");
        }

        var showElapsed = DiscordShowElapsedCheck.IsChecked == true;
        DiscordPreviewElapsedText.Text = UiLocalization.Translate("00:42 geçti");
        DiscordPreviewElapsedText.Visibility = showElapsed ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void TestDiscordRpc_Click(object sender, RoutedEventArgs e)
    {
        var id = AppInfo.DiscordApplicationId;

        if (!DiscordIpcCodec.IsValidClientId(id))
        {
            DiscordRpcStatusText.Text = UiLocalization.Translate("PieStrap Discord Application ID geçersiz.");
            SetStatus(DiscordRpcStatusText.Text);
            return;
        }

        DiscordRpcStatusText.Text = UiLocalization.Translate("Discord istemcisine bağlanılıyor...");
        var ok = await _discordRpc.TestConnectionAsync(id);
        DiscordRpcStatusText.Text = UiLocalization.Translate(_discordRpc.StatusText);
        SetStatus(_discordRpc.StatusText);

        if (ok && _wasRobloxRunning)
            await PollLiveStateAsync();
    }
}
