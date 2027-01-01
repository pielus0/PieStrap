using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class WeeklySummaryTests
{
    private static readonly DateTime Monday = new(2027, 1, 4);

    private static GameSessionRecord Session(DateTime startLocal, int minutes, string? place = "1818", long fps = 0, int samples = 0)
    {
        var start = startLocal.ToUniversalTime();
        return new() { PlaceId = place, StartedAtUtc = start, EndedAtUtc = start.AddMinutes(minutes), DurationSeconds = minutes * 60, FpsTotal = fps * samples, FpsSampleCount = samples };
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(10)] // pazar
    public void WeekStartsOnMonday(int day) => Assert.Equal(Monday, MainWindow.WeekOf(new DateTime(2027, 1, day, 15, 30, 0)));

    [Fact]
    public void SummaryComesOncePerWeekAndNotOnFirstUse()
    {
        var settings = new AppSettings();
        Assert.Null(MainWindow.WeekToSummarize(settings, Monday.AddDays(-2)));
        Assert.Null(MainWindow.WeekToSummarize(settings, Monday.AddMinutes(-1)));
        Assert.Equal(Monday.AddDays(-7), MainWindow.WeekToSummarize(settings, Monday.AddHours(9)));
        Assert.Null(MainWindow.WeekToSummarize(settings, Monday.AddDays(3)));
        settings.WeeklySummary = false;
        Assert.Null(MainWindow.WeekToSummarize(settings, Monday.AddDays(7)));
        settings.WeeklySummary = true;
        Assert.Null(MainWindow.WeekToSummarize(settings, Monday.AddDays(8))); // açınca geçmiş hafta için bildirim çıkmaz
    }

    [Fact]
    public void AverageIsWeightedAndStaysInsideTheWeek()
    {
        var settings = new AppSettings
        {
            GameSessions =
            [
                Session(Monday.AddDays(-9), 60, fps: 30, samples: 100), // önceki hafta
                Session(Monday.AddDays(-5), 60, fps: 100, samples: 30),
                Session(Monday.AddDays(-4), 30, "920587237", 200, 10),
                Session(Monday.AddDays(-3), 20),                        // ölçülmemiş
                Session(Monday.AddHours(1), 20, fps: 10, samples: 50),  // bu hafta
            ],
        };
        var (from, until) = MainWindow.WeekRangeUtc(Monday.AddDays(-7));
        Assert.Equal(125, SessionTrackerService.GetAverageFps(settings, from, until));
        Assert.Equal(200, SessionTrackerService.GetAverageFps(settings, from, until, "920587237"));
        Assert.Null(SessionTrackerService.GetAverageFps(settings, from, until, "42"));

        var text = MainWindow.WeeklySummaryText(settings, Monday.AddDays(-7), place => place == "1818" ? "Crossroads" : null)!;
        Assert.Contains("Crossroads", text);
        Assert.Contains("125", text);
        Assert.Equal(3, text.Split(Environment.NewLine).Length);
    }

    [Fact]
    public void AlmostEmptyWeekHasNoSummary()
    {
        var settings = new AppSettings { GameSessions = [Session(Monday.AddDays(-3), 5)] };
        Assert.Null(MainWindow.WeeklySummaryText(settings, Monday.AddDays(-7), _ => null));
    }
}
