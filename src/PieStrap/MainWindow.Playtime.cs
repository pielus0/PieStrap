using System.Windows;
using System.Windows.Media;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>İstatistikler sayfasındaki oyun süreleri: özet kutuları ve en çok oynanan oyunlar.</summary>
public partial class MainWindow
{
    private const int TopGames = 5;
    private bool _playtimeAll, _playtimeNamesBusy;

    private void RefreshSessionStatsUi()
    {
        if (PlaytimeHost is null) return;
        PlaytimeHost.Children.Clear();
        var lifetime = SessionTrackerService.GetLifetimeGameTotals(_settings).ToList();
        var empty = _settings.TotalTrackedSeconds <= 0 && (_settings.GameSessions?.Count ?? 0) == 0 && lifetime.Count == 0;
        SessionStatsText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        PlaytimeChartsPanel.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        if (empty) return;

        var (weekStart, now) = (WeekStartUtc(), DateTime.UtcNow.AddTicks(1));
        var week = SessionTrackerService.GetPeriodTotals(_settings, weekStart, now);
        var names = new GameInfoService(AppHttp.Shared);
        var tiles = new W.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 12, -10, 0) };
        tiles.Children.Add(PlaytimeTile("Stats_ThisWeek", week.Seconds, UiLocalization.FormatKey("Stats_Sessions", week.Sessions)));
        tiles.Children.Add(PlaytimeTile("Stats_Total", _settings.TotalTrackedSeconds, UiLocalization.FormatKey("Stats_Sessions", _settings.TotalSessionCount)));
        if (_settings.GameSessions?.MaxBy(s => s.DurationSeconds) is { } longest)
            tiles.Children.Add(PlaytimeTile("Stats_Longest", longest.DurationSeconds,
                (longest.PlaceId is { } place ? names.GetCached(GamePlaces.Root(place)).Name : null) ?? longest.StartedAtUtc.ToLocalTime().ToString("d", UiLocalization.Culture)));
        PlaytimeHost.Children.Add(tiles);

        var games = _playtimeAll ? lifetime
            : SessionTrackerService.GetGameTotals(_settings, weekStart, now).Where(g => g.PlaceId is not null).Select(g => (PlaceId: g.PlaceId!, g.Seconds)).ToList();
        PlaytimeHost.Children.Add(PlaytimeHeader());
        if (games.Count == 0) PlaytimeHost.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey("Stats_NoGamesThisWeek")));
        foreach (var (place, seconds) in games.Take(TopGames))
            PlaytimeHost.Children.Add(PlaytimeRow(names.GetCached(place), place, seconds, games[0].Seconds));
        if (games.Count > TopGames)
            PlaytimeHost.Children.Add(ProfileFpsPanel.Text(UiLocalization.FormatKey("Stats_OtherGames", games.Count - TopGames,
                SessionTrackerService.FormatDurationShort(games.Skip(TopGames).Sum(g => g.Seconds)))));
        RefreshPlaytimeChartsUi();
    }

    private static DateTime WeekStartUtc()
    {
        var today = DateTime.Now.Date;
        return TimeZoneInfo.ConvertTimeToUtc(today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), TimeZoneInfo.Local);
    }

    /// <summary>Hangi oyunun bölümü olduğu bilinmeyen kayıtları ve eksik simgeleri tamamlar; aynı oyun listede iki kez görünmesin.</summary>
    private async Task CompletePlaytimeNamesAsync()
    {
        if (!_settings.FetchGameInfo || _playtimeNamesBusy) return;
        _playtimeNamesBusy = true;
        try
        {
            var info = new GameInfoService(AppHttp.Shared);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var unknown = (_settings.GamePlaytimeSeconds ?? new()).OrderByDescending(p => p.Value).Select(p => p.Key)
                .Where(p => !GamePlaces.Knows(p)).Take(30).ToList();
            if (unknown.Count > 0) await info.FetchManyAsync(unknown, timeout.Token);
            var shown = SessionTrackerService.GetLifetimeGameTotals(_settings).Take(TopGames).Select(g => g.PlaceId)
                .Concat(SessionTrackerService.GetGameTotals(_settings, WeekStartUtc(), DateTime.UtcNow).Select(g => g.PlaceId).OfType<string>().Take(TopGames))
                .Distinct().Where(info.NeedsRefresh).ToList();
            if (shown.Count > 0) await info.FetchManyAsync(shown, timeout.Token);
            if (unknown.Count + shown.Count > 0) RefreshSessionStatsUi();
        }
        catch (Exception ex) { AppLog.Write("İstatistiklerdeki oyun adları tamamlanamadı.", ex); }
        finally { _playtimeNamesBusy = false; }
    }

    private static W.Border PlaytimeTile(string titleKey, long seconds, string detail)
    {
        var value = ProfileFpsPanel.Text(SessionTrackerService.FormatDurationShort(seconds), 22, null, true);
        var note = ProfileFpsPanel.Text(detail);
        (note.TextWrapping, note.TextTrimming, note.ToolTip) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, detail);
        var tile = new W.Border
        {
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 10, 0),
            Child = new W.StackPanel { Children = { ProfileFpsPanel.Text(UiLocalization.TranslateKey(titleKey)), value, note } },
        };
        tile.SetResourceReference(W.Border.BackgroundProperty, "SubCardBrush");
        tile.SetResourceReference(W.Border.BorderBrushProperty, "BorderBrushColor");
        tile.SetResourceReference(W.Border.BorderThicknessProperty, "CardBorder");
        tile.SetResourceReference(W.Border.CornerRadiusProperty, "InnerRadius");
        return tile;
    }

    private UIElement PlaytimeHeader()
    {
        var choices = new W.StackPanel { Orientation = W.Orientation.Horizontal };
        foreach (var all in new[] { false, true })
        {
            var choice = new W.Button
            {
                Style = (Style)FindResource("TileButton"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 0, 0),
                Content = UiLocalization.TranslateKey(all ? "Stats_AllTime" : "Stats_ThisWeek"),
            };
            MarkTile(choice, all == _playtimeAll);
            choice.Click += (_, _) => { _playtimeAll = all; RefreshSessionStatsUi(); };
            choices.Children.Add(choice);
        }
        W.DockPanel.SetDock(choices, W.Dock.Right);
        var title = ProfileFpsPanel.Text(UiLocalization.TranslateKey("Stats_TopGames"), 14, null, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        return new W.DockPanel { Margin = new Thickness(0, 18, 0, 6), Children = { choices, title } };
    }

    private static UIElement PlaytimeRow(GameInfo game, string place, long seconds, long most)
    {
        var name = game.Name ?? place;
        var icon = new W.Border { Width = 44, Height = 44, Margin = new Thickness(0, 0, 12, 0) };
        icon.SetResourceReference(W.Border.CornerRadiusProperty, "InnerRadius");
        if (LoadIcon(game.IconPath) is { } picture) icon.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
        else
        {
            icon.SetResourceReference(W.Border.BackgroundProperty, "SubCardBrush");
            var letter = ProfileFpsPanel.Text(name[..1].ToUpper(UiLocalization.Culture), 18, "TextMuted", true);
            (letter.HorizontalAlignment, letter.VerticalAlignment) = (System.Windows.HorizontalAlignment.Center, VerticalAlignment.Center);
            icon.Child = letter;
        }

        var time = ProfileFpsPanel.Text(SessionTrackerService.FormatDurationShort(seconds), 13, null, true);
        time.Margin = new Thickness(12, 0, 0, 0);
        W.DockPanel.SetDock(time, W.Dock.Right);
        var title = ProfileFpsPanel.Text(name, 14, null);
        (title.TextWrapping, title.TextTrimming, title.ToolTip) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, name);

        // Çubuk en çok oynanan oyuna göre uzar.
        var share = Math.Clamp(seconds / (double)Math.Max(most, 1), 0.01, 1);
        var bar = new W.Border { CornerRadius = new CornerRadius(3) };
        bar.SetResourceReference(W.Border.BackgroundProperty, "AccentBrush");
        var track = new W.Border { CornerRadius = new CornerRadius(3) };
        track.SetResourceReference(W.Border.BackgroundProperty, "InputBgBrush");
        W.Grid.SetColumnSpan(track, 2);
        var line = new W.Grid
        {
            Height = 6, Margin = new Thickness(0, 6, 0, 0), Children = { track, bar },
            ColumnDefinitions = { new() { Width = new GridLength(share, GridUnitType.Star) }, new() { Width = new GridLength(1 - share, GridUnitType.Star) } },
        };
        var text = new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new W.DockPanel { Children = { time, title } }, line } };
        return new W.DockPanel { Margin = new Thickness(0, 6, 0, 6), Children = { icon, text } };
    }
}
