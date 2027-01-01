using System.Windows;
using PieStrap.Models;
using PieStrap.Services;

namespace PieStrap;

/// <summary>Yeni hafta başlayınca geçen haftanın kısa özeti; haftada bir kez, oyun dışında gösterilir.</summary>
public partial class MainWindow
{
    /// <summary>Haftanın pazartesisi (yerel).</summary>
    internal static DateTime WeekOf(DateTime local) => local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7));

    /// <summary>Özet gösterilecekse geçen hafta başı. İlk kez çalışırken yalnızca hafta not edilir, eski hafta için bildirim çıkmaz.</summary>
    internal static DateTime? WeekToSummarize(AppSettings settings, DateTime nowLocal)
    {
        var week = WeekOf(nowLocal);
        if (settings.WeeklySummarySeen is { } seen && seen.Date >= week) return null;
        var first = settings.WeeklySummarySeen is null;
        settings.WeeklySummarySeen = week;
        return first || !settings.WeeklySummary ? null : week.AddDays(-7);
    }

    /// <summary>Özet metni; o hafta on dakikadan az oynandıysa null.</summary>
    internal static string? WeeklySummaryText(AppSettings settings, DateTime weekLocal, Func<string, string?> nameOf)
    {
        var (from, until) = WeekRangeUtc(weekLocal);
        var total = SessionTrackerService.GetPeriodTotals(settings, from, until);
        if (total.Seconds < 600) return null;
        var lines = new List<string> { UiLocalization.FormatKey("Week_Played", SessionTrackerService.FormatDurationShort(total.Seconds), total.Sessions) };
        var top = SessionTrackerService.GetGameTotals(settings, from, until).FirstOrDefault(g => g.PlaceId is not null);
        if (top.PlaceId is { } place && nameOf(place) is { } name)
            lines.Add(UiLocalization.FormatKey("Week_Top", name, SessionTrackerService.FormatDurationShort(top.Seconds)));
        if (SessionTrackerService.GetAverageFps(settings, from, until) is { } fps) lines.Add(UiLocalization.FormatKey("Week_Fps", Math.Round(fps)));
        return string.Join(Environment.NewLine, lines);
    }

    internal static (DateTime From, DateTime Until) WeekRangeUtc(DateTime weekLocal) =>
        (TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(weekLocal, DateTimeKind.Unspecified), TimeZoneInfo.Local),
         TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(weekLocal.AddDays(7), DateTimeKind.Unspecified), TimeZoneInfo.Local));

    private void ShowWeeklySummaryIfDue()
    {
        var before = _settings.WeeklySummarySeen;
        var week = WeekToSummarize(_settings, DateTime.Now);
        if (_settings.WeeklySummarySeen != before) SaveSettingsNow();
        if (week is null || !_settings.EnableNotifications) return;
        var names = new GameInfoService(AppHttp.Shared);
        if (WeeklySummaryText(_settings, week.Value, place => names.GetCached(place).Name) is { } text)
            _windowsNotifications.Show(UiLocalization.TranslateKey("Week_Title"), text);
    }

    private void WeeklySummary_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.WeeklySummary = WeeklySummaryCheck.IsChecked == true;
        SaveSettingsNow();
    }
}
