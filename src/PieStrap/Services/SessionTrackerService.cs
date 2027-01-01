using System.Diagnostics;
using PieStrap.Models;

namespace PieStrap.Services;

public sealed record LiveSessionSnapshot(
    bool IsRunning,
    DateTime? StartedAtUtc,
    TimeSpan Elapsed,
    string? PlaceId,
    string? ServerIp,
    string? FallbackServerIp = null);

/// <summary>
/// Roblox işleminin çalışıp çalışmadığını ve oturum süresini pasif olarak izler.
/// İstemciye veya belleğine dokunmaz; günlükleri yalnızca TrackGameActivity açıksa okur.
/// </summary>
public static class SessionTrackerService
{
    public static void BackfillLifetimeGameTotals(AppSettings settings)
    {
        settings.GamePlaytimeSeconds ??= new(StringComparer.Ordinal);
        if (settings.GamePlaytimeSeconds.Count > 0) return;

        foreach (var group in (settings.GameSessions ?? new()).Where(s =>
                     DesktopShortcutService.IsValidPlaceId(s.PlaceId) && s.DurationSeconds > 0)
                 .GroupBy(s => s.PlaceId!, StringComparer.Ordinal))
            settings.GamePlaytimeSeconds[group.Key] = group.Sum(s => Math.Max(0, s.DurationSeconds));
    }

    public static DateTime? TryGetRunningRobloxStartUtc()
    {
        Process[] processes = Array.Empty<Process>();
        try
        {
            processes = Process.GetProcessesByName("RobloxPlayerBeta");
            DateTime? earliest = null;
            foreach (var proc in processes)
            {
                try
                {
                    if (proc.HasExited) continue;
                    var startUtc = proc.StartTime.ToUniversalTime();
                    if (earliest is null || startUtc < earliest.Value)
                        earliest = startUtc;
                }
                catch
                {
                    // İşlem kapanmış veya erişim reddedilmiş olabilir.
                }
            }
            return earliest;
        }
        catch
        {
            return null;
        }
        finally
        {
            foreach (var proc in processes) proc.Dispose();
        }
    }

    public static LiveSessionSnapshot ReadSnapshot(bool trackGameActivity, DateTime? nowUtc = null, bool includeServerIp = false)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var startedUtc = TryGetRunningRobloxStartUtc();
        if (startedUtc is null)
            return new LiveSessionSnapshot(false, null, TimeSpan.Zero, null, null);

        var elapsed = now > startedUtc.Value ? now - startedUtc.Value : TimeSpan.Zero;
        if (!trackGameActivity && !includeServerIp)
            return new LiveSessionSnapshot(true, startedUtc, elapsed, null, null);

        ServerInfo? server = null;
        try
        {
            server = ServerRegionService.ReadLatest(startedUtc.Value.AddSeconds(-5));
        }
        catch
        {
            // Günlük geçici olarak kilitliyse canlı durum yine de gösterilir.
        }

        return new LiveSessionSnapshot(
            true,
            startedUtc,
            elapsed,
            trackGameActivity ? server?.PlaceId : null,
            server?.Ip,
            server?.FallbackIp);
    }

    public static bool RecordCompletedSession(
        AppSettings settings,
        TimeSpan elapsed,
        string? placeId,
        DateTime endedAtUtc,
        long fpsTotal = 0,
        int fpsSampleCount = 0,
        string? flagSignature = null)
    {
        var seconds = (long)Math.Round(elapsed.TotalSeconds);
        if (seconds < 5) return false;

        settings.TotalTrackedSeconds += seconds;
        settings.TotalSessionCount += 1;
        settings.LastSessionSeconds = seconds;
        if (DesktopShortcutService.IsValidPlaceId(placeId))
            settings.LastSessionPlaceId = placeId;
        settings.LastSessionEndedUtc = endedAtUtc;
        settings.GameSessions ??= new();
        settings.GameSessions.Add(new GameSessionRecord
        {
            PlaceId = DesktopShortcutService.IsValidPlaceId(placeId) ? placeId : null,
            StartedAtUtc = endedAtUtc - TimeSpan.FromSeconds(seconds),
            EndedAtUtc = endedAtUtc,
            DurationSeconds = seconds,
            FpsTotal = Math.Max(0, fpsTotal),
            FpsSampleCount = Math.Max(0, fpsSampleCount),
            FlagSignature = flagSignature,
        });
        if (DesktopShortcutService.IsValidPlaceId(placeId))
        {
            settings.GamePlaytimeSeconds ??= new(StringComparer.Ordinal);
            settings.GamePlaytimeSeconds[placeId!] = Math.Max(0, settings.GamePlaytimeSeconds.GetValueOrDefault(placeId!)) + seconds;
        }
        if (settings.GameSessions.Count > 2000)
            settings.GameSessions.RemoveRange(0, settings.GameSessions.Count - 2000);
        return true;
    }

    public static void ResetHistory(AppSettings settings)
    {
        settings.TotalTrackedSeconds = 0;
        settings.TotalSessionCount = 0;
        settings.LastSessionSeconds = 0;
        settings.LastSessionPlaceId = null;
        settings.LastSessionEndedUtc = null;
        settings.GameSessions = new();
        settings.ServerPings = new();
        settings.GamePlaytimeSeconds = new(StringComparer.Ordinal);
    }

    public static (long Seconds, int Sessions) GetPeriodTotals(AppSettings settings, DateTime fromUtc, DateTime untilUtc)
    {
        var sessions = (settings.GameSessions ?? new()).Select(s => (Record: s, Seconds: OverlapSeconds(s, fromUtc, untilUtc)))
            .Where(x => x.Seconds > 0).ToList();
        return (sessions.Sum(s => s.Seconds), sessions.Count);
    }

    public static IEnumerable<(string? PlaceId, long Seconds, int Sessions)> GetGameTotals(AppSettings settings, DateTime fromUtc, DateTime untilUtc) =>
        (settings.GameSessions ?? new()).Select(s => (Record: s, Seconds: OverlapSeconds(s, fromUtc, untilUtc)))
            .Where(x => x.Seconds > 0).GroupBy(x => x.Record.PlaceId is { } place ? GamePlaces.Root(place) : null)
            .Select(g => (g.Key, g.Sum(s => s.Seconds), g.Count()))
            .OrderByDescending(g => g.Item2);

    /// <summary>Bu aralıkta biten oturumların ağırlıklı FPS ortalaması; hiç ölçüm yoksa null.</summary>
    public static double? GetAverageFps(AppSettings settings, DateTime fromUtc, DateTime untilUtc, string? placeId = null)
    {
        long total = 0, samples = 0;
        foreach (var s in settings.GameSessions ?? new())
        {
            if (s.FpsSampleCount <= 0 || s.FpsTotal <= 0 || s.EndedAtUtc < fromUtc || s.EndedAtUtc >= untilUtc ||
                placeId is not null && !GamePlaces.SameGame(s.PlaceId, placeId)) continue;
            total += s.FpsTotal;
            samples += s.FpsSampleCount;
        }
        return samples > 0 ? (double)total / samples : null;
    }

    public static IEnumerable<(string PlaceId, long Seconds)> GetLifetimeGameTotals(AppSettings settings) =>
        (settings.GamePlaytimeSeconds ?? new Dictionary<string, long>())
            .Where(pair => DesktopShortcutService.IsValidPlaceId(pair.Key) && pair.Value > 0)
            .GroupBy(pair => GamePlaces.Root(pair.Key))
            .Select(game => (PlaceId: game.Key, Seconds: game.Sum(pair => pair.Value)))
            .OrderByDescending(game => game.Seconds);

    private static long OverlapSeconds(GameSessionRecord session, DateTime fromUtc, DateTime untilUtc)
    {
        var start = session.StartedAtUtc > fromUtc ? session.StartedAtUtc : fromUtc;
        var end = session.EndedAtUtc < untilUtc ? session.EndedAtUtc : untilUtc;
        return end > start ? (long)(end - start).TotalSeconds : 0;
    }

    public static string FormatElapsedClock(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        var totalHours = (int)elapsed.TotalHours;
        return $"{totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
    }

    public static string FormatDurationShort(long totalSeconds)
    {
        if (totalSeconds < 60) return UiLocalization.FormatKey("Time_Seconds", Math.Max(0, totalSeconds));
        var ts = TimeSpan.FromSeconds(totalSeconds);
        if (ts.TotalHours >= 1)
        {
            var hours = (int)ts.TotalHours;
            return ts.Minutes > 0
                ? UiLocalization.FormatKey("Time_HoursMinutes", hours, ts.Minutes)
                : UiLocalization.FormatKey("Time_Hours", hours);
        }
        return UiLocalization.FormatKey("Time_Minutes", ts.Minutes);
    }

    public static string? FormatSessionSummary(AppSettings settings, string? lastGameTitle)
    {
        if (settings.TotalSessionCount <= 0) return null;

        var lastDuration = FormatDurationShort(settings.LastSessionSeconds);
        var totalDuration = FormatDurationShort(settings.TotalTrackedSeconds);
        var gamePart = !string.IsNullOrWhiteSpace(lastGameTitle) ? $"{lastGameTitle} ({lastDuration})" : lastDuration;
        return UiLocalization.FormatKey("Status_SessionSummary", gamePart, totalDuration, settings.TotalSessionCount);
    }

    public sealed record DailyPlaytimePoint(DateTime LocalDate, long Seconds, double? AverageFps);

    /// <summary>Returns daily playtime and weighted average FPS for the last N local calendar days (oldest to newest).</summary>
    public static IReadOnlyList<DailyPlaytimePoint> GetDailySeries(
        AppSettings settings,
        int days = 7,
        DateTime? nowLocal = null)
    {
        if (days <= 0) return Array.Empty<DailyPlaytimePoint>();

        var today = (nowLocal ?? DateTime.Now).Date;
        var sessions = settings.GameSessions ?? new();
        var points = new List<DailyPlaytimePoint>(days);

        for (var offset = days - 1; offset >= 0; offset--)
        {
            var dayStartLocal = today.AddDays(-offset);
            var dayEndLocal = dayStartLocal.AddDays(1);
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(dayStartLocal, TimeZoneInfo.Local);
            var untilUtc = TimeZoneInfo.ConvertTimeToUtc(dayEndLocal, TimeZoneInfo.Local);

            long totalSeconds = 0;
            long fpsTotal = 0;
            int fpsSamples = 0;

            foreach (var s in sessions)
            {
                var overlap = OverlapSeconds(s, fromUtc, untilUtc);
                if (overlap > 0)
                    totalSeconds += overlap;

                var endedLocalDate = s.EndedAtUtc.ToLocalTime().Date;
                if (endedLocalDate == dayStartLocal && s.FpsSampleCount > 0 && s.FpsTotal > 0)
                {
                    fpsTotal += s.FpsTotal;
                    fpsSamples += s.FpsSampleCount;
                }
            }

            double? avgFps = fpsSamples > 0 ? Math.Round((double)fpsTotal / fpsSamples, 1) : null;
            points.Add(new DailyPlaytimePoint(dayStartLocal, totalSeconds, avgFps));
        }

        return points;
    }
}
