using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PieStrap.Models;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Discord sayfası ve profilde görünen kart.</summary>
public partial class MainWindow
{
    private (string Path, DateTime Changed, ImageSource? Picture)? _discordPicture;

    private (W.CheckBox Box, Func<AppSettings, bool> Get, Action<AppSettings, bool> Set)[] DiscordOptions() =>
    [
        (EnableDiscordRpcCheck, s => s.EnableDiscordRpc, (s, on) => s.EnableDiscordRpc = on),
        (DiscordCustomTextCheck, s => s.DiscordCustomText, (s, on) => s.DiscordCustomText = on),
        (DiscordShowGameNameCheck, s => s.DiscordShowGameName, (s, on) => s.DiscordShowGameName = on),
        (DiscordShowServerRegionCheck, s => s.DiscordShowServerRegion, (s, on) => s.DiscordShowServerRegion = on),
        (DiscordShowSpotifyCheck, s => s.DiscordShowSpotify, (s, on) => s.DiscordShowSpotify = on),
        (DiscordShowProfileCheck, s => s.DiscordShowProfile, (s, on) => s.DiscordShowProfile = on),
        (DiscordShowPerfCheck, s => s.DiscordShowPerf, (s, on) => s.DiscordShowPerf = on),
        (DiscordShowElapsedCheck, s => s.DiscordShowElapsed, (s, on) => s.DiscordShowElapsed = on),
        (DiscordShowIconCheck, s => s.DiscordShowIcon, (s, on) => s.DiscordShowIcon = on),
        (DiscordGameButtonCheck, s => s.DiscordGameButton, (s, on) => s.DiscordGameButton = on),
        (DiscordDownloadButtonCheck, s => s.DiscordDownloadButton, (s, on) => s.DiscordDownloadButton = on),
        (DiscordHideIdleCheck, s => s.DiscordHideIdle, (s, on) => s.DiscordHideIdle = on),
    ];

    /// <summary>Ayarları sayfaya yazar; _loading açıkken çağrılır.</summary>
    private void InitDiscord()
    {
        _settings.DiscordHiddenPlaceIds ??= new();
        foreach (var (box, get, _) in DiscordOptions()) box.IsChecked = get(_settings);
        DiscordLine1Box.Text = _settings.DiscordLine1 ?? "";
        DiscordLine2Box.Text = _settings.DiscordLine2 ?? "";
    }

    private async Task SyncDiscordPresenceAsync(bool isRunning, string? gameTitle)
    {
        const string id = AppInfo.DiscordApplicationId;
        if (!_settings.EnableDiscordRpc) await _discordRpc.DisableAsync("Devre dışı.");
        else if (_discordInstallPresenceActive) return;
        else if (!isRunning && _settings.DiscordHideIdle) await _discordRpc.ClearPresenceAsync("Roblox kapalı, Discord'da bir şey görünmüyor.");
        else if (!isRunning) await _discordRpc.UpdatePresenceAsync(id, IdleDiscordCard());
        else if (DiscordStatus.IsHidden(_settings, _activePlaceId)) await _discordRpc.ClearPresenceAsync("Bu oyun Discord'da gizli.");
        else await _discordRpc.UpdatePresenceAsync(id, DiscordStatus.Build(_settings, LiveDiscordFacts(gameTitle)));
        ShowDiscordStatus();
        if (DiscordPreview.IsVisible) RefreshDiscordPreview();
    }

    private DiscordCard IdleDiscordCard()
    {
        var installed = new RobloxVersionService(AppHttp.Shared, InstallRoot).GetInstalledVersion() is not null;
        return DiscordStatus.OutsideGame(_settings, "PieStrap", !installed ? "PieStrap launcher is open"
            : !_settings.ApplyFastFlagsOnLaunch ? "Roblox installed · FastFlags disabled"
            : $"Roblox installed · {_fastFlagService.BuildEffectiveFlags(_settings).Keys.Count(FastFlagService.AllowedFlags.Contains)} active FastFlags");
    }

    private DiscordFacts LiveDiscordFacts(string? gameTitle)
    {
        var game = _settings.TrackGameActivity && !string.IsNullOrWhiteSpace(gameTitle) ? gameTitle : null;
        var profile = !string.IsNullOrWhiteSpace(_activePlaceId)
            ? _fastFlagService.ResolveProfileForGame(_settings, _activePlaceId) : _settings.ActiveFastFlagProfile;
        return new DiscordFacts(game, _activePlaceId, _lastGeoRegion,
            _pingOverlay?.CurrentFpsSample is { } fps ? $"{fps.Fps} FPS" : null,
            _pingOverlay?.CurrentPingSample is { } ping ? $"{(ping.Reading.Approximate ? "~" : "")}{ping.Reading.Ms} ms" : null,
            profile == "Varsayılan" ? "Default" : profile,
            _latestSpotifyTrack is { IsPlaying: true } track ? track.DisplayText : null,
            game is null ? null : DiscordIconUrl(_activePlaceId), _activeSessionStartUtc);
    }

    /// <summary>Adres henüz bilinmiyorsa arka planda sorulur; kart bekletilmez, resim bir sonraki yenilemede gelir.</summary>
    private string? DiscordIconUrl(string? placeId)
    {
        if (!_settings.DiscordShowIcon || !_settings.FetchGameInfo || placeId is null || !DiscordStatus.ShowsGame(_settings)) return null;
        var url = new GameInfoService(AppHttp.Shared).GetIconUrlAsync(placeId);
        return url.IsCompletedSuccessfully ? url.Result : null;
    }

    private void ShowDiscordStatus()
    {
        DiscordRpcStatusText.Text = _discordRpc.Refusal is { } refusal
            ? UiLocalization.FormatKey("Discord_Refused", refusal) : UiLocalization.Translate(_discordRpc.StatusText);
        DiscordStatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, _discordRpc.IsShown ? "GoodBrush" : _settings.EnableDiscordRpc && _discordRpc.Refusal is not null ? "BadBrush" : "TextMuted");
    }

    private async Task UpdateDiscordInstallPresenceAsync(InstallProgress progress)
    {
        if (!_discordProgressTrackingAllowed || !_settings.EnableDiscordRpc || _settings.DiscordHideIdle || !DiscordIpcCodec.IsValidClientId(AppInfo.DiscordApplicationId) ||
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
            await _discordRpc.UpdatePresenceAsync(AppInfo.DiscordApplicationId,
                DiscordStatus.OutsideGame(_settings, details, state, _settings.DiscordShowElapsed ? _discordInstallStartedUtc : null));
            ShowDiscordStatus();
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
        foreach (var (box, _, set) in DiscordOptions()) set(_settings, box.IsChecked == true);
        if (_settings.DiscordCustomText && DiscordLine1Box.Text.Length == 0 && DiscordLine2Box.Text.Length == 0)
        {
            // Boş kutuyla başlanmaz; örnek satırlar parçaların nasıl yazıldığını gösterir.
            DiscordLine1Box.Text = UiLocalization.TranslateKey("Discord_SampleLine1");
            DiscordLine2Box.Text = UiLocalization.TranslateKey("Discord_SampleLine2");
        }
        RefreshDiscordPreview();
        await SaveDiscordAsync();
    }

    private void DiscordLine_Changed(object sender, W.TextChangedEventArgs e)
    {
        if (_loading) return;
        _settings.DiscordLine1 = DiscordLine1Box.Text;
        _settings.DiscordLine2 = DiscordLine2Box.Text;
        RefreshDiscordPreview();
    }

    private async void DiscordLine_LostFocus(object sender, RoutedEventArgs e) => await SaveDiscordAsync();

    private async Task SaveDiscordAsync()
    {
        SaveSettingsNow();
        await PollLiveStateAsync();
    }

    private void DiscordPreview_VisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!_loading && DiscordPreview.IsVisible) RefreshDiscordPreview();
    }

    /// <summary>Oynarken gerçekten gönderilen kart, oynamıyorken örnek bir oyun gösterilir.</summary>
    private void RefreshDiscordPreview()
    {
        DiscordOptionsPanel.IsEnabled = _settings.EnableDiscordRpc;
        DiscordOptionsPanel.Opacity = _settings.EnableDiscordRpc ? 1 : 0.55;
        DiscordAutoPanel.Visibility = _settings.DiscordCustomText ? Visibility.Collapsed : Visibility.Visible;
        DiscordCustomPanel.Visibility = _settings.DiscordCustomText ? Visibility.Visible : Visibility.Collapsed;
        DiscordShowIconCheck.IsEnabled = DiscordGameButtonCheck.IsEnabled = DiscordStatus.ShowsGame(_settings);

        var live = _wasRobloxRunning && _settings.EnableDiscordRpc;
        var hidden = live && DiscordStatus.IsHidden(_settings, _activePlaceId);
        var facts = live ? LiveDiscordFacts(_lastResolvedGameTitle) : new DiscordFacts(UiLocalization.TranslateKey("Discord_SampleGame"), "1", "Frankfurt, DE",
            "120 FPS", "45 ms", _settings.ActiveFastFlagProfile == "Varsayılan" ? "Default" : _settings.ActiveFastFlagProfile,
            UiLocalization.TranslateKey("Discord_SampleTrack"), "sample", DateTime.UtcNow.AddMinutes(-42));
        var card = DiscordStatus.Build(_settings, facts);

        DiscordPreviewTitle.Text = UiLocalization.TranslateKey(hidden ? "Discord_PreviewHidden" : live ? "Discord_PreviewLive" : "Discord_PreviewSample");
        DiscordPreview.Opacity = hidden || !_settings.EnableDiscordRpc ? 0.5 : 1;
        DiscordPreviewDetailsText.Text = card.Details;
        SetOrHide(DiscordPreviewStateText, card.State);
        SetOrHide(DiscordPreviewElapsedText, card.StartedUtc is { } started ? UiLocalization.FormatKey("Discord_Elapsed", Elapsed(DateTime.UtcNow - started)) : null);
        SetOrHide(DiscordPreviewHoverText, card.LargeText == "PieStrap" ? null : UiLocalization.FormatKey("Discord_Hover", card.LargeText));

        DiscordPreviewPicture.Background = card.ImageUrl is null ? null : live ? DiscordGamePicture(facts.PlaceId!) : SamplePicture;
        var picture = DiscordPreviewPicture.Background is not null;
        DiscordPreviewGlyph.Visibility = picture && !live ? Visibility.Visible : Visibility.Collapsed;
        DiscordPreviewLogo.Visibility = picture ? Visibility.Collapsed : Visibility.Visible;
        DiscordPreviewBadge.Visibility = picture ? Visibility.Visible : Visibility.Collapsed;

        DiscordPreviewButtons.Children.Clear();
        foreach (var button in card.Buttons ?? [])
        {
            var text = ProfileFpsPanel.Text(button.Label, 13, "TextPrimary", true);
            text.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            var frame = new W.Border { Child = text, Padding = new Thickness(10, 6, 10, 7), Margin = new Thickness(0, 8, 0, 0), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
            frame.SetResourceReference(W.Border.BackgroundProperty, "ButtonBrush");
            frame.SetResourceReference(W.Border.BorderBrushProperty, "ButtonBorderBrush");
            DiscordPreviewButtons.Children.Add(frame);
        }

        SetOrHide(DiscordNeedsText, _settings.EnableDiscordRpc ? MissingForDiscord() : null);
        BuildDiscordTokens();
        BuildDiscordHidden();
        ShowDiscordStatus();
    }

    private static readonly Brush SamplePicture = new LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x75, 0x65, 0xFF), System.Windows.Media.Color.FromRgb(0x3B, 0x9E, 0xFF), 45);

    private static string Elapsed(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{time:mm\\:ss}";

    private static void SetOrHide(W.TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private ImageBrush? DiscordGamePicture(string placeId)
    {
        if (new GameInfoService(AppHttp.Shared).GetCached(placeId).IconPath is not { } path) return null;
        var changed = File.GetLastWriteTimeUtc(path);
        if (_discordPicture is not { } known || known.Path != path || known.Changed != changed) _discordPicture = (path, changed, LoadIcon(path));
        return _discordPicture.Value.Picture is { } picture ? new ImageBrush(picture) { Stretch = Stretch.UniformToFill } : null;
    }

    /// <summary>İşaretlenmiş ama başka bir ayar kapalı olduğu için boş kalacak bilgiler.</summary>
    private string? MissingForDiscord()
    {
        var missing = new List<string>();
        if (DiscordStatus.ShowsGame(_settings) && !_settings.TrackGameActivity) missing.Add(UiLocalization.TranslateKey("Discord_NeedsActivity"));
        if (DiscordStatus.ShowsGame(_settings) && _settings.DiscordShowIcon && !_settings.FetchGameInfo) missing.Add(UiLocalization.TranslateKey("Discord_NeedsInfo"));
        if (DiscordStatus.ShowsRegion(_settings) && !(_settings.TrackGameActivity && _settings.LookupServerLocation)) missing.Add(UiLocalization.TranslateKey("Discord_NeedsLocation"));
        if (DiscordStatus.ShowsPerf(_settings) && !_settings.ShowPingOverlay) missing.Add(UiLocalization.TranslateKey("Discord_NeedsOverlay"));
        return missing.Count == 0 ? null : string.Join(Environment.NewLine, missing);
    }

    /// <summary>Basınca imlecin olduğu yere eklenen parçalar.</summary>
    private void BuildDiscordTokens()
    {
        var language = UiLocalization.IsEnglish ? "en" : "tr";
        if (Equals(DiscordTokens.Tag, language)) return;
        DiscordTokens.Tag = language;
        DiscordTokens.Children.Clear();
        foreach (var (tr, en) in DiscordStatus.Tokens)
        {
            var token = "{" + (UiLocalization.IsEnglish ? en : tr) + "}";
            var chip = new W.Button { Content = token, Style = (Style)FindResource("TileButton"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 6), Focusable = false };
            chip.Click += (_, _) =>
            {
                var box = DiscordLine2Box.IsKeyboardFocusWithin ? DiscordLine2Box : DiscordLine1Box;
                var at = box.CaretIndex;
                if (box.Text.Length + token.Length > box.MaxLength) return;
                box.Text = box.Text.Insert(at, token);
                box.CaretIndex = at + token.Length;
                box.Focus();
            };
            DiscordTokens.Children.Add(chip);
        }
    }

    private void BuildDiscordHidden()
    {
        DiscordHiddenList.Children.Clear();
        DiscordHiddenPanel.Visibility = _settings.DiscordHiddenPlaceIds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var games = new GameInfoService(AppHttp.Shared);
        foreach (var place in _settings.DiscordHiddenPlaceIds)
        {
            var name = games.GetCached(place).Name ?? place;
            var show = new W.Button { Content = UiLocalization.TranslateKey("Discord_Unhide") };
            System.Windows.Automation.AutomationProperties.SetName(show, $"{name}: {show.Content}");
            show.Click += async (_, _) => { DiscordStatus.SetHidden(_settings, place, false); RefreshDiscordPreview(); await SaveDiscordAsync(); };
            var text = ProfileFpsPanel.Text(name, 14, "TextPrimary");
            text.VerticalAlignment = VerticalAlignment.Center;
            W.DockPanel.SetDock(show, W.Dock.Right);
            DiscordHiddenList.Children.Add(new W.DockPanel { Margin = new Thickness(0, 4, 0, 4), Children = { show, text } });
        }
    }

    private async void TestDiscordRpc_Click(object sender, RoutedEventArgs e)
    {
        DiscordRpcStatusText.Text = UiLocalization.Translate("Discord istemcisine bağlanılıyor...");
        var ok = await _discordRpc.TestConnectionAsync(AppInfo.DiscordApplicationId);
        ShowDiscordStatus();
        SetStatus(_discordRpc.StatusText);
        if (ok && _settings.EnableDiscordRpc) await PollLiveStateAsync();
    }
}
