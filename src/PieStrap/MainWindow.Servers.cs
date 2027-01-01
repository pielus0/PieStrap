using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using PieStrap.Models;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

public partial class MainWindow
{
    private DispatcherTimer? _serverTimer;
    private string? _lastJoinKey;
    private DateTime _lastRedirectUtc;
    private bool _serverBusy;
    private int _redirects;
    private string? _manualJobId;

    private static readonly string[] Regions = { "", "europe", "asia", "america" };
    private bool OutOfRegion(string? country) =>
        country is not null && ServerPingService.RegionCountries.TryGetValue(_settings.PreferredRegion ?? "", out var set) && !set.Contains(country);

    private async Task<bool> EnforceRegionAsync(ServerEntry entry, string placeId, string key)
    {
        // Yalnızca Roblox açıldıktan sonraki ilk katılım: oyun içi ışınlanmalar bozulmasın.
        if (!key.EndsWith(":1", StringComparison.Ordinal) || entry.JobId == _manualJobId || !OutOfRegion(entry.Country))
            return false;
        await LeaveServerAsync(placeId, "Servers_WrongRegion");
        return true;
    }

    private void RegionBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || RegionBox.SelectedIndex < 0) return;
        _settings.PreferredRegion = Regions[RegionBox.SelectedIndex];
        // Ülkeyi bilmeden filtre çalışamaz.
        if (RegionBox.SelectedIndex > 0) LookupLocationCheck.IsChecked = true;
        SaveSettingsNow();
    }

    private sealed record PublicServerPage(List<PublicServer>? Data, string? NextPageCursor);

    private void StartServerTracking()
    {
        _serverTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _serverTimer.Tick += async (_, _) => await TrackServerAsync();
        _serverTimer.Start();
    }

    private async Task TrackServerAsync()
    {
        if (_serverBusy || !_settings.TrackGameActivity) return;
        _serverBusy = true;
        try
        {
            var started = SessionTrackerService.TryGetRunningRobloxStartUtc();
            if (started is null) { _lastJoinKey = null; return; }
            var join = await Task.Run(() => ServerRegionService.ReadLatestJoin(started.Value.AddSeconds(-5)));
            if (join is null) return;
            if (join.Value.Key == _lastJoinKey)
            {
                // Genel IP günlüğe sonradan yazılabilir; ülke boşsa tekrar dene.
                var current = _settings.ServerHistory.Find(s => s.JobId == join.Value.JobId);
                if (current is not null)
                {
                    await FillCountryAsync(current, join.Value.Ip);
                    await EnforceRegionAsync(current, join.Value.PlaceId, join.Value.Key);
                }
                return;
            }
            var (jobId, placeId, ip, key) = join.Value;
            _lastJoinKey = key;

            var entry = _settings.ServerHistory.Find(s => s.JobId == jobId);
            if (entry?.Blocked == true) { await LeaveServerAsync(placeId, "Servers_Leaving"); return; }

            if (entry is null) entry = new ServerEntry { JobId = jobId, PlaceId = placeId };
            else
            {
                _settings.ServerHistory.Remove(entry);
                entry.JoinCount++;
            }
            entry.FirstJoinedUtc ??= entry.JoinCount > 1 ? entry.LastJoinedUtc : DateTime.UtcNow;
            entry.LastJoinedUtc = DateTime.UtcNow;
            _settings.ServerHistory.Insert(0, entry);
            // Kara listedekiler korunur, diğerlerinden en yeni 100 tanesi tutulur.
            foreach (var old in _settings.ServerHistory.Where(s => !s.Blocked).Skip(100).ToList())
                _settings.ServerHistory.Remove(old);
            SaveSettingsNow();

            await FillCountryAsync(entry, ip);
            if (await EnforceRegionAsync(entry, placeId, key)) return;
            var server = (await GetPublicServersAsync(placeId, 3, jobId)).Find(s => s.Id == jobId);
            entry.Players = server?.Playing;
            SaveSettingsNow();
        }
        catch (Exception ex) { AppLog.Write("Sunucu takibi başarısız.", ex); }
        finally { _serverBusy = false; }
    }

    private static async Task<List<PublicServer>> GetPublicServersAsync(string placeId, int pages, string? until = null)
    {
        var result = new List<PublicServer>();
        string? cursor = null;
        try
        {
            do
            {
                var url = $"https://games.roblox.com/v1/games/{placeId}/servers/Public?sortOrder=Desc&limit=100" +
                          (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
                var page = await AppHttp.Shared.GetFromJsonAsync<PublicServerPage>(url);
                result.AddRange(page?.Data ?? new());
                cursor = page?.NextPageCursor;
            } while (--pages > 0 && cursor is not null && !result.Exists(s => s.Id == until));
        }
        catch (Exception ex) { AppLog.Write("Sunucu listesi alınamadı.", ex); }
        return result;
    }

    private async Task LeaveServerAsync(string placeId, string reasonKey, string? avoidJobId = null)
    {
        var processes = Process.GetProcessesByName("RobloxPlayerBeta");
        // Sayaç süreyle sıfırlanır: art arda döngü olmaz, sonraki denemeler yine çalışır.
        if (DateTime.UtcNow - _lastRedirectUtc > TimeSpan.FromMinutes(2)) _redirects = 0;
        // Çoklu istemcide yanlış pencereyi kapatmamak için yalnızca uyar; 2 dakikada en fazla 3 kez yönlendir.
        if (processes.Length != 1 || _redirects >= 3)
        {
            SetStatus(UiLocalization.TranslateKey(reasonKey switch
            {
                "Servers_WrongRegion" => "Servers_NoSwitchRegion", "ServerPing_Leaving" => "Servers_NoSwitchPing", _ => "Servers_NoSwitch",
            }));
            return;
        }
        var blocked = _settings.ServerHistory.Where(s => s.Blocked || OutOfRegion(s.Country)).Select(s => s.JobId).ToHashSet();
        var options = (await GetPublicServersAsync(placeId, 1))
            .Where(s => s.Playing < s.MaxPlayers && !blocked.Contains(s.Id) && s.Id != avoidJobId).ToList();
        if (options.Count == 0)
        {
            SetStatus(UiLocalization.TranslateKey(reasonKey switch
            {
                "Servers_WrongRegion" => "Servers_NoOtherRegion", "ServerPing_Leaving" => "Servers_NoOtherPing", _ => "Servers_NoOther",
            }));
            _lastJoinKey = null; // Liste alınamadıysa sonraki turda tekrar dene.
            await Task.Delay(TimeSpan.FromSeconds(10));
            return;
        }
        _redirects++;
        _lastRedirectUtc = DateTime.UtcNow;
        new MusicToastWindow("PIESTRAP", UiLocalization.TranslateKey("Servers_Switching"), UiLocalization.TranslateKey(reasonKey)).Show();
        await CloseRobloxAsync(processes[0]);
        SetStatus(UiLocalization.TranslateKey(reasonKey));
        await JoinServerAsync(placeId, PickServer(options).Id);
    }

    /// <summary>Kullanıcı yüksek ping bildirimine tıklayınca başka bir sunucuya geçer.</summary>
    private async Task LeaveHighPingServerAsync(string placeId)
    {
        try
        {
            if (MessageBox.Show(this, UiLocalization.TranslateKey("ServerPing_SwitchConfirm"),
                    UiLocalization.TranslateKey("Servers_Switching"), System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Question, "Dlg_Switch") != System.Windows.MessageBoxResult.Yes) return;
            var current = _settings.ServerHistory.Where(s => s.PlaceId == placeId).MaxBy(s => s.LastJoinedUtc)?.JobId;
            await LeaveServerAsync(placeId, "ServerPing_Leaving", current);
        }
        catch (Exception ex) { ShowError("Başlatma başarısız", "Başlatma hatası", ex); }
    }

    private async Task CloseRobloxAsync(Process process)
    {
        // Kapatmadan önce işaretle: çökme bildirimi ve yeniden başlatma tetiklenmesin.
        _intentionalRobloxShutdowns.TryAdd(process.Id, 0);
        RobloxLauncher.MarkIntentionalExit(process.Id);
        process.Kill();
        await process.WaitForExitAsync();
    }

    /// <summary>Roblox'u kapatıp aynı oyuna, oyun için seçilen profille yeniden girer.</summary>
    private async Task RejoinWithProfileAsync(string placeId)
    {
        try
        {
            var title = UiLocalization.TranslateKey("ProfileFps_ApplyNow");
            if (MessageBox.Show(this, UiLocalization.TranslateKey("ProfileFps_ApplyConfirm"), title,
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question, "Dlg_Rejoin") != System.Windows.MessageBoxResult.Yes) return;

            var processes = Process.GetProcessesByName("RobloxPlayerBeta");
            if (processes.Length > 1)
            {
                MessageBox.Show(this, UiLocalization.TranslateKey("ProfileFps_ManyClients"), title);
                return;
            }
            var jobId = _settings.ServerHistory.Where(s => s.PlaceId == placeId && !s.Blocked)
                .OrderByDescending(s => s.LastJoinedUtc).FirstOrDefault()?.JobId;
            if (processes.Length == 1) await CloseRobloxAsync(processes[0]);
            _manualJobId = jobId;
            await (jobId is null
                ? LaunchAsync($"roblox://experiences/start?placeId={placeId}", placeId)
                : JoinServerAsync(placeId, jobId));
        }
        catch (Exception ex) { ShowError("Başlatma başarısız", "Başlatma hatası", ex); }
    }

    /// <summary>
    /// Önce pingi en düşük ölçülen (ölçüm yoksa en sık oynanan) ülkede daha önce girilmiş bir sunucuyu, yoksa rastgele birini seçer.
    /// Roblox'un listesindeki ping kullanılmaz: oradaki oyuncuların ortalamasıdır, uzak bir ülkede de düşük görünür.
    /// </summary>
    private PublicServer PickServer(List<PublicServer> options)
    {
        var known = _settings.ServerHistory.Where(s => !s.Blocked && s.Country is not null && !OutOfRegion(s.Country)).ToList();
        var home = ServerPingService.Compare(_settings).FirstOrDefault(p => known.Any(s => s.Country == p.Country))?.Country
            ?? known.GroupBy(s => s.Country).OrderByDescending(g => g.Sum(s => s.JoinCount)).FirstOrDefault()?.Key;
        var ids = known.Where(s => s.Country == home).Select(s => s.JobId).ToHashSet();
        var familiar = options.Where(o => ids.Contains(o.Id)).ToList();
        var pool = familiar.Count > 0 ? familiar : options;
        return pool[Random.Shared.Next(pool.Count)];
    }

    private Task JoinServerAsync(string placeId, string jobId) =>
        LaunchAsync($"roblox://experiences/start?placeId={placeId}&gameInstanceId={jobId}", placeId);

    // IP → ülke. Aynı IP'de birden çok sunucu olabilir; boş sonuç da saklanır ki tekrar tekrar sorulmasın.
    private readonly Dictionary<string, string?> _countryByIp = new();

    private async Task FillCountryAsync(ServerEntry entry, string ip)
    {
        if (!_settings.LookupServerLocation || entry.Country is not null || !ServerRegionService.IsPublic(ip)) return;
        try
        {
            if (!_countryByIp.TryGetValue(ip, out var country))
                _countryByIp[ip] = country = ServerRegionService.GetCountryCode(await ServerRegionService.LookupAsync(ip, AppHttp.Shared));
            entry.Country = country;
            SaveSettingsNow();
        }
        catch (Exception ex) { AppLog.Write("Sunucu konumu alınamadı.", ex); }
    }

    private static W.TextBlock Label(string text, double size = 12, string color = "TextMuted", bool bold = false)
    {
        var block = new W.TextBlock { Text = text, FontSize = size, Margin = new System.Windows.Thickness(0, 1, 0, 1) };
        if (bold) block.FontWeight = System.Windows.FontWeights.SemiBold;
        if (color.Length > 0) block.SetResourceReference(W.TextBlock.ForegroundProperty, color);
        return block;
    }

    private static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        return span.TotalMinutes < 1 ? UiLocalization.TranslateKey("Servers_Now")
            : span.TotalHours < 1 ? UiLocalization.FormatKey("Servers_Minutes", (int)span.TotalMinutes)
            : span.TotalDays < 1 ? UiLocalization.FormatKey("Servers_Hours", (int)span.TotalHours)
            : UiLocalization.FormatKey("Servers_Days", (int)span.TotalDays);
    }

    private void GameCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is System.Windows.FrameworkElement { Tag: string id }) ShowServers(id);
    }

    private void ServersButton_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is System.Windows.FrameworkElement { Tag: string id }) ShowServers(id);
    }

    private Action? _fillServersPing;

    /// <summary>Ülke karşılaştırmasını kutuya çizen işlevi verir; yalnızca görünen bir değer değişince yeniler.</summary>
    private Action PingFiller(W.ContentControl host, Action lookupEnabled)
    {
        string? shown = null;
        void Fill()
        {
            var results = ServerPingService.Compare(_settings, LiveServerPing());
            var lookup = _settings.LookupServerLocation;
            var measuring = _settings.ShowPingOverlay && _settings.TrackGameActivity;
            var suggested = ServerPingService.SuggestRegion(results);
            if (suggested == _settings.PreferredRegion) suggested = null;
            var state = $"{_settings.Language}{lookup}{measuring}{suggested}" + string.Join('|', results.Select(r =>
                $"{r.Country};{r.Ms:F0};{r.Unstable};{r.Servers};{r.IsBest};{r.IsLive}"));
            if (state == shown) return;
            shown = state;
            host.Content = ServerPingPanel.Create(results, lookup, measuring, suggested,
                () => { LookupLocationCheck.IsChecked = true; Fill(); lookupEnabled(); },
                region => { RegionBox.SelectedIndex = Array.IndexOf(Regions, region); Fill(); });
        }
        return Fill;
    }

    private void RefreshServersPage()
    {
        _fillServersPing ??= PingFiller(ServerPingHost, () => { });
        _fillServersPing();
        FillServerFinder();

        BlockedServersPanel.Children.Clear();
        var blocked = _settings.ServerHistory.Where(s => s.Blocked).OrderByDescending(s => s.LastJoinedUtc).ToList();
        if (blocked.Count == 0) BlockedServersPanel.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey("Servers_NoBlocked")));
        foreach (var server in blocked)
        {
            var row = new W.DockPanel();
            var unblock = new W.Button { Content = UiLocalization.TranslateKey("Servers_Unblock"), VerticalAlignment = System.Windows.VerticalAlignment.Center };
            unblock.Click += (_, _) => { server.Blocked = false; SaveSettingsNow(); RefreshServersPage(); };
            W.DockPanel.SetDock(unblock, W.Dock.Right);
            row.Children.Add(unblock);
            var flag = CountryFlag.Create(server.Country);
            W.DockPanel.SetDock(flag, W.Dock.Left);
            row.Children.Add(flag);
            var info = new W.StackPanel();
            info.Children.Add(ProfileFpsPanel.Text(new GameInfoService(AppHttp.Shared).GetCached(server.PlaceId)?.Name ?? server.PlaceId, 14, null, true));
            info.Children.Add(ProfileFpsPanel.Text((ServerRegionService.GetCountryName(server.Country) ?? UiLocalization.TranslateKey("Servers_Unknown")) +
                "  •  " + UiLocalization.FormatKey("Servers_Last", $"{server.LastJoinedUtc.ToLocalTime():dd.MM.yyyy HH:mm}", Ago(server.LastJoinedUtc))));
            row.Children.Add(info);
            BlockedServersPanel.Children.Add(ProfileFpsPanel.Card(row, false));
        }
    }

    private void ShowServers(string placeId)
    {
        var list = new W.StackPanel { Margin = new System.Windows.Thickness(18) };
        var window = new System.Windows.Window
        {
            Title = new GameInfoService(AppHttp.Shared).GetCached(placeId)?.Name ?? placeId,
            Owner = this, Width = 660, Height = 680, Background = Background, Foreground = Foreground,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Content = new W.ScrollViewer { Content = list, VerticalScrollBarVisibility = W.ScrollBarVisibility.Auto },
        };

        TitleBar.Attach(window);
        var fpsHost = new W.ContentControl { Focusable = false };
        string? shownFps = null;
        string? lookToEdit = null;
        var settingsHost = new W.ContentControl { Focusable = false };
        void FillSettings() => settingsHost.Content = BuildGameSettings(placeId, FillFps, () => { lookToEdit = placeId; window.Close(); });

        void FillFps()
        {
            var results = ProfileFpsService.Compare(_settings, placeId, LiveFpsSession());
            var measuring = _settings.ShowPingOverlay && _settings.TrackGameActivity;
            // Yalnızca görünen bir değer değişince yenilenir; düğmeler tıklanırken yerinden oynamaz.
            var state = measuring + string.Join('|', results.Select(r =>
                $"{string.Join('=', r.Names)};{r.IsCurrent};{r.IsLive};{r.IsBest};{r.Sessions};{r.MeasuredSeconds / 60};{r.AverageFps:F0}"));
            if (state == shownFps) return;
            shownFps = state;
            fpsHost.Content = ProfileFpsPanel.Create(results, measuring,
                () => { ShowPingOverlayCheck.IsChecked = true; TrackGameActivityCheck.IsChecked = true; FillFps(); },
                profile => { AssignGameProfile(placeId, profile); FillFps(); FillSettings(); },
                async () => await RejoinWithProfileAsync(placeId));
        }

        var pingHost = new W.ContentControl { Focusable = false };
        var FillPing = PingFiller(pingHost, async () => await BackfillAsync());

        void Fill()
        {
            list.Children.Clear();
            list.Children.Add(settingsHost);
            list.Children.Add(fpsHost);
            list.Children.Add(pingHost);
            var servers = _settings.ServerHistory.Where(s => GamePlaces.SameGame(s.PlaceId, placeId))
                .OrderByDescending(s => s.LastJoinedUtc).ToList();
            list.Children.Add(Label(UiLocalization.TranslateKey("Servers_Title"), 20, "", true));
            list.Children.Add(Label(UiLocalization.FormatKey("Servers_Count", servers.Count) + "  •  " + UiLocalization.TranslateKey("Servers_Kept"), 12));

            foreach (var server in servers)
            {
                var grid = new W.Grid();
                foreach (var width in new[] { 56.0, 0, -1 })
                    grid.ColumnDefinitions.Add(new W.ColumnDefinition
                    {
                        Width = width > 0 ? new System.Windows.GridLength(width)
                            : width == 0 ? new System.Windows.GridLength(1, System.Windows.GridUnitType.Star)
                            : System.Windows.GridLength.Auto,
                    });

                grid.Children.Add(CountryFlag.Create(server.Country));

                var info = new W.StackPanel();
                var country = ServerRegionService.GetCountryName(server.Country) ?? UiLocalization.TranslateKey("Servers_Unknown");
                info.Children.Add(Label(server == servers[0] ? country + "   •   " + UiLocalization.TranslateKey("Servers_Latest") : country,
                    14, server == servers[0] ? "AccentBrush" : "", true));
                info.Children.Add(Label(UiLocalization.FormatKey("Servers_Last", $"{server.LastJoinedUtc.ToLocalTime():dd.MM.yyyy HH:mm}", Ago(server.LastJoinedUtc))));
                info.Children.Add(Label(UiLocalization.FormatKey("Servers_First", $"{(server.FirstJoinedUtc ?? server.LastJoinedUtc).ToLocalTime():dd.MM.yyyy HH:mm}", server.JoinCount)));
                info.Children.Add(Label(server.Players is int n ? UiLocalization.FormatKey("Servers_Players", n) : UiLocalization.TranslateKey("Servers_NoPlayers")));
                W.Grid.SetColumn(info, 1);
                grid.Children.Add(info);

                var buttons = new W.StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
                var join = new W.Button { Content = UiLocalization.TranslateKey("Servers_Join"), IsEnabled = !server.Blocked };
                join.Click += async (_, _) => { window.Close(); await JoinChosenServerAsync(server.PlaceId, server.JobId); };
                var block = new W.Button { Content = server.Blocked ? UiLocalization.TranslateKey("Servers_Unblock") : UiLocalization.TranslateKey("Servers_Block"), Margin = new System.Windows.Thickness(0, 6, 0, 0) };
                block.Click += (_, _) => { server.Blocked = !server.Blocked; SaveSettingsNow(); Fill(); };
                buttons.Children.Add(join);
                buttons.Children.Add(block);
                W.Grid.SetColumn(buttons, 2);
                grid.Children.Add(buttons);

                var card = ProfileFpsPanel.Card(grid, server == servers[0]);
                list.Children.Add(card);
            }
            if (servers.Count == 0) list.Children.Add(Label(UiLocalization.TranslateKey("Servers_Empty")));
        }

        // Eski kayıtların ülkesini Roblox günlüklerinden tamamlar.
        async Task BackfillAsync()
        {
            if (!_settings.LookupServerLocation) return;
            var missing = _settings.ServerHistory.Where(s => GamePlaces.SameGame(s.PlaceId, placeId) && s.Country is null).ToList();
            if (missing.Count == 0) return;
            var ips = await Task.Run(ServerRegionService.ReadServerIps);
            foreach (var server in missing)
            {
                if (!ips.TryGetValue(server.JobId, out var ip)) continue;
                await FillCountryAsync(server, ip);
                Fill();
            }
        }

        FillSettings();
        FillFps();
        FillPing();
        Fill();
        var fpsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        fpsTimer.Tick += (_, _) => { FillFps(); FillPing(); };
        fpsTimer.Start();
        window.Closed += (_, _) => fpsTimer.Stop();
        window.Loaded += async (_, _) => await BackfillAsync();
        window.ShowDialog();
        _ = LoadRecentPlacesAsync(); // kartlardaki "kendi ayarı" satırı yenilensin
        if (lookToEdit is not null) OpenLookFor(lookToEdit);
        if (_currentPage.Tab == PageServers) RefreshServersPage();
    }
}
