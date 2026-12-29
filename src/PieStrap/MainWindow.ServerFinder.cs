using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Sunucular sayfasındaki "Sunucu bul": bir oyunun açık sunucularını listeler, seçilene seçili hesapla girer.</summary>
public partial class MainWindow
{
    private const int FinderStep = 8, FinderGames = 6;
    // Roblox sık istekte listeyi bir süre kapatır.
    private static readonly TimeSpan FinderCooldown = TimeSpan.FromSeconds(15);
    private string? _finderPlace;
    private List<PublicServer> _finderServers = new();
    private ServerListState _finderState;
    private ServerSort? _finderSort;
    private ServerSort FinderSort => _finderSort is { } chosen && (FinderCountriesOn || chosen != ServerSort.Closest) ? chosen : FinderCountriesOn ? ServerSort.Closest : ServerSort.Most;
    private readonly Dictionary<string, W.ContentControl> _finderRows = new(StringComparer.Ordinal);
    private W.TextBlock? _finderProgress;
    private W.Button? _finderRefresh;
    private DateTime _finderLoadedUtc;
    private bool _finderLoading;
    private int _finderShown = FinderStep, _finderRequest;

    private async void FindServers_Click(object sender, RoutedEventArgs e) => await FindServersFromInputAsync();

    private async void ServerFinderInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        await FindServersFromInputAsync();
    }

    private async Task FindServersFromInputAsync()
    {
        if (RobloxGameInput.TryParsePlaceId(ServerFinderInput.Text, out var placeId)) await FindServersAsync(placeId);
        else SetStatus("Roblox oyun sayfası bağlantısı (/games/PlaceID) veya yalnızca rakamlardan oluşan Place ID gir.");
    }

    private async Task FindServersAsync(string placeId)
    {
        if (placeId == _finderPlace && (_finderLoading || DateTime.UtcNow - _finderLoadedUtc < FinderCooldown)) return;
        var request = ++_finderRequest;
        if (placeId != _finderPlace) (_finderPlace, _finderServers, _finderShown) = (placeId, new(), FinderStep);
        _finderFrozen = null;
        _finderLoading = true;
        FillServerFinder();
        try
        {
            var list = ServerFinder.FetchAsync(AppHttp.Shared, placeId);
            if (_settings.FetchGameInfo) await new GameInfoService(AppHttp.Shared).FetchAsync(placeId);
            var (state, servers) = await list;
            if (request != _finderRequest) return; // bu arada başka oyun seçildi
            _finderState = state;
            // Yenileme başarısızsa eski liste kaybolmasın.
            if (state == ServerListState.Ready || _finderServers.Count == 0) _finderServers = servers;
        }
        catch (Exception ex)
        {
            AppLog.Write("Sunucu listesi gösterilemedi.", ex);
            if (request == _finderRequest) _finderState = ServerListState.Failed;
        }
        finally
        {
            if (request == _finderRequest)
            {
                _finderLoading = false;
                _finderLoadedUtc = DateTime.UtcNow;
                FillServerFinder();
                _ = EnableFinderRefreshAsync(request);
                _ = LookUpFinderCountriesAsync();
            }
        }
    }

    private async Task EnableFinderRefreshAsync(int request)
    {
        await Task.Delay(FinderCooldown);
        if (request == _finderRequest && _finderRefresh is not null) _finderRefresh.IsEnabled = true;
    }

    private void FillServerFinder()
    {
        FillFinderGames();
        ServerFinderResults.Children.Clear();
        _finderRows.Clear();
        (_finderProgress, _finderRefresh) = (null, null);
        if (_finderPlace is not { } place) return;

        ServerFinderResults.Children.Add(FinderGameRow(place));
        var history = FinderHistory();
        var blocked = _finderServers.Count(s => history.TryGetValue(s.Id, out var known) && known.Blocked);
        var servers = FinderOrder(history);

        if (_finderState != ServerListState.Ready && !_finderLoading)
            ServerFinderResults.Children.Add(FinderNote(_finderState == ServerListState.SlowDown ? UiLocalization.TranslateKey("Finder_SlowDown") : UiLocalization.TranslateKey("Finder_Failed"), "#F0C25A"));
        if (servers.Count == 0)
        {
            if (_finderLoading) ServerFinderResults.Children.Add(FinderNote(UiLocalization.TranslateKey("Finder_Loading")));
            else if (_finderState == ServerListState.Ready) ServerFinderResults.Children.Add(FinderNote(UiLocalization.TranslateKey("Finder_Empty")));
            return;
        }

        ServerFinderResults.Children.Add(FinderSortRow());
        _finderProgress = FinderNote(_countryNote ?? "", _countryNote is null ? null : "#F0C25A");
        ServerFinderResults.Children.Add(_finderProgress);
        ShowCountryProgress(_countryNote ?? (_countryLookup is null ? null : UiLocalization.TranslateKey("Finder_CountryAsking")));
        var list = new W.StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        ServerFinderResults.Children.Add(list);
        foreach (var server in servers.Take(_finderShown))
        {
            var row = new W.ContentControl { Focusable = false, Content = FinderServerRow(place, server, history.GetValueOrDefault(server.Id)) };
            _finderRows[server.Id] = row;
            list.Children.Add(row);
        }

        var shown = Math.Min(_finderShown, servers.Count);
        var footer = new W.DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (shown < servers.Count)
        {
            var more = new W.Button { Content = UiLocalization.TranslateKey("Finder_More"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            more.Click += (_, _) => { _finderShown += FinderStep; ReorderFinder(); };
            W.DockPanel.SetDock(more, W.Dock.Right);
            footer.Children.Add(more);
        }
        var note = UiLocalization.FormatKey("Finder_Count", shown, servers.Count) + " " + UiLocalization.TranslateKey("Finder_PingNote");
        if (blocked > 0) note += " " + UiLocalization.FormatKey("Finder_Hidden", blocked);
        footer.Children.Add(ProfileFpsPanel.Text(note));
        ServerFinderResults.Children.Add(footer);
    }

    private Dictionary<string, Models.ServerEntry> FinderHistory() =>
        _settings.ServerHistory.Where(s => s.PlaceId == _finderPlace).GroupBy(s => s.JobId).ToDictionary(g => g.Key, g => g.First());

    /// <summary>Engellenenler dışındaki sunucular; ülkeler sorulurken sıra değişmez ki satırlar tıklanırken kaymasın.</summary>
    private List<PublicServer> FinderOrder(Dictionary<string, Models.ServerEntry> history)
    {
        var servers = _finderServers.Where(s => !(history.TryGetValue(s.Id, out var known) && known.Blocked));
        if (_countryLookup is not null && _finderFrozen is not null)
        {
            var place = _finderFrozen.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
            return servers.OrderBy(s => place.GetValueOrDefault(s.Id, int.MaxValue)).ToList();
        }
        var home = FinderHomeRegion();
        return ServerFinder.Sort(servers, FinderSort, s => FinderDistance(s, history.GetValueOrDefault(s.Id), home)).ToList();
    }

    private void ReorderFinder()
    {
        _finderFrozen = null;
        FillServerFinder();
        _ = LookUpFinderCountriesAsync();
    }

    private void UpdateFinderRow(PublicServer server)
    {
        if (_finderPlace is { } place && _finderRows.TryGetValue(server.Id, out var row))
            row.Content = FinderServerRow(place, server, FinderHistory().GetValueOrDefault(server.Id));
    }

    private void ShowCountryProgress(string? text)
    {
        if (_finderProgress is null) return;
        _finderProgress.Text = text ?? "";
        _finderProgress.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static W.TextBlock FinderNote(string text, string? color = null)
    {
        var note = ProfileFpsPanel.Text(text, 13);
        note.Margin = new Thickness(0, 12, 0, 0);
        if (color is not null) note.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        return note;
    }

    /// <summary>Favoriler ve son oyunlar: bağlantı yapıştırmadan tek tıkla arama.</summary>
    private void FillFinderGames()
    {
        ServerFinderGames.Children.Clear();
        var games = new[] { FavoriteGamesList.ItemsSource, RecentGamesList.ItemsSource }.OfType<IEnumerable<Models.RecentGameItem>>()
            .SelectMany(g => g).Where(g => DesktopShortcutService.IsValidPlaceId(g.PlaceId)).DistinctBy(g => g.PlaceId).DistinctBy(g => g.Title).Take(FinderGames);
        foreach (var game in games)
        {
            var button = new W.Button
            {
                Style = (Style)FindResource("TileButton"), Padding = new Thickness(6, 5, 12, 5), Margin = new Thickness(0, 0, 8, 8), MaxWidth = 220, ToolTip = game.Title,
                Content = new W.StackPanel
                {
                    Orientation = W.Orientation.Horizontal,
                    Children = { FinderIcon(game.Icon, 24), new W.TextBlock { Text = game.Title, FontSize = 12, MaxWidth = 160, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } },
                },
            };
            button.SetResourceReference(BorderBrushProperty, game.PlaceId == _finderPlace ? "AccentBrush" : "BorderBrushColor");
            AutomationProperties.SetName(button, game.Title);
            button.Click += async (_, _) => await FindServersAsync(game.PlaceId);
            ServerFinderGames.Children.Add(button);
        }
    }

    private static W.Border FinderIcon(ImageSource? icon, double size)
    {
        var border = new W.Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 5), Margin = new Thickness(0, 0, size / 3, 0), VerticalAlignment = VerticalAlignment.Center };
        if (icon is null) border.SetResourceReference(W.Border.BackgroundProperty, "TagBrush");
        else
        {
            border.Background = new ImageBrush(icon) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(border, BitmapScalingMode.HighQuality);
        }
        return border;
    }

    private W.Border FinderGameRow(string place)
    {
        var info = new GameInfoService(AppHttp.Shared).GetCached(place);
        var play = new W.Button { Content = UiLocalization.TranslateKey("Finder_Any"), VerticalAlignment = VerticalAlignment.Center, ToolTip = UiLocalization.TranslateKey("Finder_AnyHint") };
        play.Click += async (_, _) => await LaunchAsSelectedAsync(place);
        W.DockPanel.SetDock(play, W.Dock.Right);
        var icon = FinderIcon(LoadIcon(info.IconPath), 40);
        W.DockPanel.SetDock(icon, W.Dock.Left);
        var title = ProfileFpsPanel.Text(info.Name ?? place, 16, null, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        return new W.Border { Margin = new Thickness(0, 8, 0, 0), Child = new W.DockPanel { Children = { play, icon, title } } };
    }

    private W.DockPanel FinderSortRow()
    {
        var row = new W.DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var wait = _finderLoading || DateTime.UtcNow - _finderLoadedUtc < FinderCooldown;
        var refresh = new W.Button { Content = UiLocalization.TranslateKey("Finder_Refresh"), IsEnabled = !wait, VerticalAlignment = VerticalAlignment.Top };
        refresh.Click += async (_, _) => { if (_finderPlace is { } place) await FindServersAsync(place); };
        W.DockPanel.SetDock(refresh, W.Dock.Right);
        row.Children.Add(refresh);
        _finderRefresh = refresh;
        var choices = new W.WrapPanel();
        foreach (var sort in FinderCountriesOn ? new[] { ServerSort.Closest, ServerSort.Most, ServerSort.Fewest } : [ServerSort.Most, ServerSort.Fewest])
        {
            var text = UiLocalization.TranslateKey(sort switch { ServerSort.Closest => "Finder_Closest", ServerSort.Fewest => "Finder_Fewest", _ => "Finder_Most" });
            var button = new W.Button { Content = text, Margin = new Thickness(0, 0, 8, 0) };
            if (sort == FinderSort)
            {
                button.SetResourceReference(BorderBrushProperty, "AccentBrush");
                button.SetResourceReference(BackgroundProperty, "TagBrush");
            }
            AutomationProperties.SetItemStatus(button, sort == FinderSort ? "✓" : "");
            button.Click += (_, _) => { (_finderSort, _finderShown) = (sort, FinderStep); ReorderFinder(); };
            choices.Children.Add(button);
        }
        if (!FinderCountriesOn)
        {
            var countries = new W.Button { Content = UiLocalization.TranslateKey("Finder_ShowCountries"), ToolTip = UiLocalization.TranslateKey("Finder_ShowCountriesHint") };
            countries.Click += (_, _) => AskForFinderCountries();
            choices.Children.Add(countries);
        }
        row.Children.Add(choices);
        return row;
    }

    /// <summary>Tek satır: bayrak, ülke ve oyuncular, ping, Katıl. Yalnızca bilinen veya sorunlu olan yazılır.</summary>
    private W.Border FinderServerRow(string place, PublicServer server, Models.ServerEntry? known)
    {
        var country = FinderCountry(server, known);
        var players = UiLocalization.FormatKey("Finder_Players", server.Playing, server.MaxPlayers);
        var where = ServerRegionService.GetCountryName(country) ??
            (!FinderCountriesOn ? null : _finderCountries.ContainsKey(server.Id) ? UiLocalization.TranslateKey("Servers_Unknown") : UiLocalization.TranslateKey("Finder_CountryLater"));
        var info = new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { ProfileFpsPanel.Text(where ?? players, 14, country is null && where is not null ? "TextMuted" : null, true) } };
        var details = new List<string>();
        if (where is not null) details.Add(players);
        if (known is not null) details.Add(UiLocalization.FormatKey("Finder_Joined", Ago(known.LastJoinedUtc)));
        if (details.Count > 0) info.Children.Add(ProfileFpsPanel.Text(string.Join("  •  ", details), 12, known is null ? "TextMuted" : "AccentBrush"));
        if (server.Fps < ServerFinder.SlowFps) info.Children.Add(FinderColored(UiLocalization.TranslateKey("Finder_Slow"), 12, "#EF7278"));

        var join = new W.Button { Content = UiLocalization.TranslateKey("Servers_Join"), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(join, $"{join.Content}: {where} {server.Playing}/{server.MaxPlayers}");
        join.Click += async (_, _) => await JoinChosenServerAsync(place, server.Id);
        W.DockPanel.SetDock(join, W.Dock.Right);
        var row = new W.DockPanel { Children = { join } };

        if ((known?.PingMs ?? (country is null ? null : ServerPingService.Typical(_settings, country))) is { } ping)
        {
            var value = FinderColored($"~{ping:F0} ms", 14, ping switch { < 100 => "#58D692", < 180 => "#F0C25A", _ => "#EF7278" });
            var label = ProfileFpsPanel.Text(UiLocalization.TranslateKey(known?.PingMs is null ? "Finder_ExpectedPing" : "Finder_YourPing"), 11);
            value.TextAlignment = label.TextAlignment = TextAlignment.Right;
            var panel = new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 18, 0), Children = { value, label } };
            W.DockPanel.SetDock(panel, W.Dock.Right);
            row.Children.Add(panel);
        }
        if (where is not null)
        {
            var flag = CountryFlag.Create(country);
            W.DockPanel.SetDock(flag, W.Dock.Left);
            row.Children.Add(flag);
        }
        row.Children.Add(info);
        var line = new W.Border { Child = row, MinHeight = 58, Padding = new Thickness(0, 8, 0, 8), BorderThickness = new Thickness(0, 1, 0, 0) };
        line.SetResourceReference(W.Border.BorderBrushProperty, "BorderBrushColor");
        return line;
    }

    private static W.TextBlock FinderColored(string text, double size, string? color)
    {
        var block = ProfileFpsPanel.Text(text, size, null, size > 12);
        if (color is not null) block.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        return block;
    }

    /// <summary>Kullanıcının kendi seçtiği sunucuya seçili hesapla girer; bölge filtresi onu oradan çıkarmaz.</summary>
    private Task JoinChosenServerAsync(string placeId, string jobId)
    {
        StopCountryLookup();
        _manualJobId = jobId;
        ShowLaunchAccount();
        return AccountToSwitchTo(RobloxAccount.ReadName(RobloxAccount.DefaultFile)) is { } name
            ? OpenAccountAsync(name, placeId, jobId)
            : JoinServerAsync(placeId, jobId);
    }
}
