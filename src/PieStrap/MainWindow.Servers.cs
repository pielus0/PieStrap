using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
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

    private sealed record PublicServer(string Id, int Playing, int MaxPlayers);
    private sealed record PublicServerPage(List<PublicServer>? Data, string? NextPageCursor);

    private void StartServerTracking()
    {
        _serverTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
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
                if (current is not null) await FillCountryAsync(current, join.Value.Ip);
                return;
            }
            var (jobId, placeId, ip, key) = join.Value;
            _lastJoinKey = key;

            var entry = _settings.ServerHistory.Find(s => s.JobId == jobId);
            if (entry?.Blocked == true) { await LeaveBlockedServerAsync(placeId); return; }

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

    private async Task LeaveBlockedServerAsync(string placeId)
    {
        var processes = Process.GetProcessesByName("RobloxPlayerBeta");
        // Sayaç süreyle sıfırlanır: art arda döngü olmaz, sonraki denemeler yine çalışır.
        if (DateTime.UtcNow - _lastRedirectUtc > TimeSpan.FromMinutes(2)) _redirects = 0;
        // Çoklu istemcide yanlış pencereyi kapatmamak için yalnızca uyar; 2 dakikada en fazla 3 kez yönlendir.
        if (processes.Length != 1 || _redirects >= 3)
        {
            SetStatus(UiLocalization.TranslateKey("Servers_NoSwitch"));
            return;
        }
        var blocked = _settings.ServerHistory.Where(s => s.Blocked).Select(s => s.JobId).ToHashSet();
        var options = (await GetPublicServersAsync(placeId, 1))
            .Where(s => s.Playing < s.MaxPlayers && !blocked.Contains(s.Id)).ToList();
        if (options.Count == 0)
        {
            SetStatus(UiLocalization.TranslateKey("Servers_NoOther"));
            _lastJoinKey = null; // Liste alınamadıysa sonraki turda tekrar dene.
            await Task.Delay(TimeSpan.FromSeconds(10));
            return;
        }
        _redirects++;
        _lastRedirectUtc = DateTime.UtcNow;
        // Kapatmadan önce işaretle: çökme bildirimi ve yeniden başlatma tetiklenmesin.
        _intentionalRobloxShutdowns.TryAdd(processes[0].Id, 0);
        RobloxLauncher.MarkIntentionalExit(processes[0].Id);
        new MusicToastWindow("PIESTRAP", UiLocalization.TranslateKey("Servers_Switching"), UiLocalization.TranslateKey("Servers_Leaving")).Show();
        processes[0].Kill();
        await processes[0].WaitForExitAsync();
        SetStatus(UiLocalization.TranslateKey("Servers_StatusSwitch"));
        await JoinServerAsync(placeId, options[Random.Shared.Next(options.Count)].Id);
    }

    private Task JoinServerAsync(string placeId, string jobId) =>
        LaunchAsync($"roblox://experiences/start?placeId={placeId}&gameInstanceId={jobId}", placeId);

    private readonly HashSet<string> _triedIps = new();

    private async Task FillCountryAsync(ServerEntry entry, string ip)
    {
        if (!_settings.LookupServerLocation || entry.Country is not null ||
            !ServerRegionService.IsPublic(ip) || !_triedIps.Add(ip)) return;
        try
        {
            entry.Country = ServerRegionService.GetCountryCode(await ServerRegionService.LookupAsync(ip, AppHttp.Shared));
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

    private void ShowServers(string placeId)
    {
        var list = new W.StackPanel { Margin = new System.Windows.Thickness(18) };
        var window = new System.Windows.Window
        {
            Title = new GameInfoService(AppHttp.Shared).GetCached(placeId)?.Name ?? placeId,
            Owner = this, Width = 660, Height = 560, Background = Background, Foreground = Foreground,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Content = new W.ScrollViewer { Content = list, VerticalScrollBarVisibility = W.ScrollBarVisibility.Auto },
        };

        void Fill()
        {
            list.Children.Clear();
            var servers = _settings.ServerHistory.Where(s => s.PlaceId == placeId)
                .OrderByDescending(s => s.LastJoinedUtc).ToList();
            list.Children.Add(Label(UiLocalization.TranslateKey("Servers_Title"), 20, "", true));
            list.Children.Add(Label(UiLocalization.FormatKey("Servers_Count", servers.Count), 12));
            if (!_settings.LookupServerLocation)
            {
                var enable = new W.Button
                {
                    Content = UiLocalization.TranslateKey("Servers_ShowCountries"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Margin = new System.Windows.Thickness(0, 10, 0, 0),
                };
                enable.Click += async (_, _) => { LookupLocationCheck.IsChecked = true; Fill(); await BackfillAsync(); };
                list.Children.Add(enable);
            }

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

                if (server.Country is { Length: 2 } code)
                    grid.Children.Add(new W.Image
                    {
                        // Windows bayrak emojisi göstermediği için resim kullanılır.
                        Source = new BitmapImage(new Uri($"https://flagcdn.com/w80/{code.ToLowerInvariant()}.png")),
                        Width = 40, VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    });
                else
                {
                    var unknown = Label("🌐", 24);
                    unknown.VerticalAlignment = System.Windows.VerticalAlignment.Center;
                    grid.Children.Add(unknown);
                }

                var info = new W.StackPanel();
                var country = ServerRegionService.GetCountryName(server.Country) ?? UiLocalization.TranslateKey("Servers_Unknown");
                if (UiLocalization.IsEnglish && server.Country is { Length: 2 } iso)
                    country = new System.Globalization.RegionInfo(iso).EnglishName;
                info.Children.Add(Label(server == servers[0] ? country + "   •   " + UiLocalization.TranslateKey("Servers_Latest") : country,
                    14, server == servers[0] ? "AccentBrush" : "", true));
                info.Children.Add(Label(UiLocalization.FormatKey("Servers_Last", $"{server.LastJoinedUtc.ToLocalTime():dd.MM.yyyy HH:mm}", Ago(server.LastJoinedUtc))));
                info.Children.Add(Label(UiLocalization.FormatKey("Servers_First", $"{(server.FirstJoinedUtc ?? server.LastJoinedUtc).ToLocalTime():dd.MM.yyyy HH:mm}", server.JoinCount)));
                info.Children.Add(Label(server.Players is int n ? UiLocalization.FormatKey("Servers_Players", n) : UiLocalization.TranslateKey("Servers_NoPlayers")));
                W.Grid.SetColumn(info, 1);
                grid.Children.Add(info);

                var buttons = new W.StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
                var join = new W.Button { Content = UiLocalization.TranslateKey("Servers_Join"), IsEnabled = !server.Blocked };
                join.Click += async (_, _) => { window.Close(); await JoinServerAsync(placeId, server.JobId); };
                var block = new W.Button { Content = server.Blocked ? UiLocalization.TranslateKey("Servers_Unblock") : UiLocalization.TranslateKey("Servers_Block"), Margin = new System.Windows.Thickness(0, 6, 0, 0) };
                block.Click += (_, _) => { server.Blocked = !server.Blocked; SaveSettingsNow(); Fill(); };
                buttons.Children.Add(join);
                buttons.Children.Add(block);
                W.Grid.SetColumn(buttons, 2);
                grid.Children.Add(buttons);

                var card = new W.Border
                {
                    Child = grid, Padding = new System.Windows.Thickness(16, 12, 12, 12),
                    Margin = new System.Windows.Thickness(0, 10, 0, 0),
                    CornerRadius = new System.Windows.CornerRadius(12),
                    BorderThickness = new System.Windows.Thickness(1),
                };
                card.SetResourceReference(W.Border.BackgroundProperty, "CardBrush");
                card.SetResourceReference(W.Border.BorderBrushProperty, server == servers[0] ? "AccentBrush" : "BorderBrushColor");
                list.Children.Add(card);
            }
            if (servers.Count == 0) list.Children.Add(Label(UiLocalization.TranslateKey("Servers_Empty")));
        }

        // Eski kayıtların ülkesini Roblox günlüklerinden tamamlar.
        async Task BackfillAsync()
        {
            if (!_settings.LookupServerLocation) return;
            var missing = _settings.ServerHistory.Where(s => s.PlaceId == placeId && s.Country is null).ToList();
            if (missing.Count == 0) return;
            var ips = await Task.Run(ServerRegionService.ReadServerIps);
            foreach (var server in missing)
            {
                if (!ips.TryGetValue(server.JobId, out var ip)) continue;
                // Aynı IP daha önce sorulduysa sonucu yeniden kullan.
                _triedIps.Remove(ip);
                await FillCountryAsync(server, ip);
                Fill();
            }
        }

        Fill();
        window.Loaded += async (_, _) => await BackfillAsync();
        window.ShowDialog();
    }
}
