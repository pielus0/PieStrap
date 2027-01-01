using System.Windows;
using System.Windows.Media;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>İstatistikler sayfasındaki oyun süreleri: özet kutuları ve en çok oynanan oyunlar.</summary>
public partial class MainWindow
{
    private const int TopGames = 5;
    private enum PlaytimePeriod { ThisWeek, LastWeek, AllTime }
    private PlaytimePeriod _playtimePeriod;
    private bool _playtimeNamesBusy;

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
        var (lastFrom, lastUntil) = WeekRangeUtc(WeekOf(DateTime.Now).AddDays(-7));
        var last = SessionTrackerService.GetPeriodTotals(_settings, lastFrom, lastUntil);
        tiles.Children.Add(PlaytimeTile("Stats_ThisWeek", week.Seconds, last.Seconds > 0
            ? UiLocalization.FormatKey("Stats_LastWeekWas", SessionTrackerService.FormatDurationShort(last.Seconds)) : UiLocalization.FormatKey("Stats_Sessions", week.Sessions)));
        var fps = SessionTrackerService.GetAverageFps(_settings, weekStart, now);
        tiles.Children.Add(StatTile("Stats_WeekFps", fps is null ? "–" : $"{Math.Round(fps.Value)} FPS",
            SessionTrackerService.GetAverageFps(_settings, lastFrom, lastUntil) is { } lastFps ? UiLocalization.FormatKey("Stats_LastWeekWas", $"{Math.Round(lastFps)} FPS")
            : fps is not null ? UiLocalization.TranslateKey("Stats_FpsMeasured") : UiLocalization.TranslateKey(_settings.ShowPingOverlay ? "Stats_FpsNone" : "Stats_FpsNeedsOverlay")));
        tiles.Children.Add(PlaytimeTile("Stats_Total", _settings.TotalTrackedSeconds, UiLocalization.FormatKey("Stats_Sessions", _settings.TotalSessionCount)));
        if (_settings.GameSessions?.MaxBy(s => s.DurationSeconds) is { } longest)
            tiles.Children.Add(PlaytimeTile("Stats_Longest", longest.DurationSeconds,
                (longest.PlaceId is { } place ? names.GetCached(GamePlaces.Root(place)).Name : null) ?? longest.StartedAtUtc.ToLocalTime().ToString("d", UiLocalization.Culture)));
        PlaytimeHost.Children.Add(tiles);

        var (from, until) = _playtimePeriod switch
        {
            PlaytimePeriod.ThisWeek => (weekStart, now), PlaytimePeriod.LastWeek => (lastFrom, lastUntil), _ => (DateTime.MinValue, now),
        };
        var games = _playtimePeriod == PlaytimePeriod.AllTime ? lifetime
            : SessionTrackerService.GetGameTotals(_settings, from, until).Where(g => g.PlaceId is not null).Select(g => (PlaceId: g.PlaceId!, g.Seconds)).ToList();
        PlaytimeHost.Children.Add(PlaytimeHeader());
        if (games.Count == 0) PlaytimeHost.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey(_playtimePeriod == PlaytimePeriod.LastWeek ? "Stats_NoGamesLastWeek" : "Stats_NoGamesThisWeek")));
        foreach (var (place, seconds) in games.Take(TopGames))
            PlaytimeHost.Children.Add(PlaytimeRow(names.GetCached(place), place, seconds, games[0].Seconds, SessionTrackerService.GetAverageFps(_settings, from, until, place)));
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

    private static W.Border PlaytimeTile(string titleKey, long seconds, string detail) => StatTile(titleKey, SessionTrackerService.FormatDurationShort(seconds), detail);

    private static W.Border StatTile(string titleKey, string shown, string detail)
    {
        var value = ProfileFpsPanel.Text(shown, 20, null, true);
        var note = ProfileFpsPanel.Text(detail);
        (note.MaxHeight, note.TextTrimming, note.ToolTip) = (34, TextTrimming.CharacterEllipsis, detail); // en fazla iki satır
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
        foreach (var period in Enum.GetValues<PlaytimePeriod>())
        {
            var choice = new W.Button
            {
                Style = (Style)FindResource("TileButton"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 0, 0),
                Content = period switch
                {
                    PlaytimePeriod.ThisWeek => UiLocalization.TranslateKey("Stats_ThisWeek"), PlaytimePeriod.LastWeek => UiLocalization.TranslateKey("Stats_LastWeek"),
                    _ => UiLocalization.TranslateKey("Stats_AllTime"),
                },
            };
            MarkTile(choice, period == _playtimePeriod);
            choice.Click += (_, _) => { _playtimePeriod = period; RefreshSessionStatsUi(); };
            choices.Children.Add(choice);
        }
        W.DockPanel.SetDock(choices, W.Dock.Right);
        var title = ProfileFpsPanel.Text(UiLocalization.TranslateKey("Stats_TopGames"), 14, null, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        return new W.DockPanel { Margin = new Thickness(0, 18, 0, 6), Children = { choices, title } };
    }

    private static UIElement PlaytimeRow(GameInfo game, string place, long seconds, long most, double? fps)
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

        var time = ProfileFpsPanel.Text((fps is null ? "" : $"{Math.Round(fps.Value)} FPS  •  ") + SessionTrackerService.FormatDurationShort(seconds), 13, null, true);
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
