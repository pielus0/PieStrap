using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class AntiAfkTests
{
    private static readonly DateTime Start = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Away = TimeSpan.FromMinutes(10), Limit = TimeSpan.FromHours(2);

    [Fact]
    public void Clock_PressesEvery15MinutesAndStopsAtTheLimitUntilTheUserReturns()
    {
        var clock = new AntiAfkClock(Start, Start);
        var presses = new List<double>();
        for (var t = Start; t < Start.AddHours(4); t = t.AddSeconds(1))
            if (clock.Next(t, Away, Limit) == AntiAfkStep.Press) { clock.Pressed(t); presses.Add((t - Start).TotalMinutes); }

        Assert.Equal(new double[] { 15, 30, 45, 60, 75, 90, 105 }, presses);
        Assert.Equal(AntiAfkStep.Stop, clock.Next(Start.AddHours(4), Away, Limit));

        clock.UserActive(Start.AddHours(4));
        Assert.Equal(AntiAfkStep.Wait, clock.Next(Start.AddHours(4).AddMinutes(14), Away, Limit));
        Assert.Equal(AntiAfkStep.Press, clock.Next(Start.AddHours(4).AddMinutes(15), Away, Limit));
    }

    [Fact]
    public void Clock_WaitsForAPauseWhileTheComputerIsInUse()
    {
        var clock = new AntiAfkClock(Start, Start);
        Assert.Equal(AntiAfkStep.Wait, clock.Next(Start.AddMinutes(16), TimeSpan.FromSeconds(3), Limit));
        Assert.Equal(AntiAfkStep.Press, clock.Next(Start.AddMinutes(16), TimeSpan.FromSeconds(5), Limit));
        // Süre dolmaya yaklaşınca daha kısa bir ara yeter, ama yazarken yine araya girilmez.
        Assert.Equal(AntiAfkStep.Press, clock.Next(Start.AddMinutes(18), TimeSpan.FromSeconds(2), Limit));
        Assert.Equal(AntiAfkStep.Wait, clock.Next(Start.AddMinutes(19), TimeSpan.Zero, Limit));
        clock.RetryLater(Start.AddMinutes(16));
        Assert.Equal(AntiAfkStep.Wait, clock.Next(Start.AddMinutes(16).AddSeconds(9), Away, Limit));
    }

    [Fact]
    public void Clock_AssumesTimeAlreadyPassedWhenTurnedOnDuringAGame()
    {
        var clock = new AntiAfkClock(Start, Start.AddHours(-1));
        Assert.Equal(AntiAfkStep.Wait, clock.Next(Start.AddSeconds(90), Away, Limit));
        Assert.Equal(AntiAfkStep.Press, clock.Next(Start.AddMinutes(2), Away, Limit));
    }

    [Theory]
    [InlineData("home", false)]
    [InlineData("home,join", true)]
    [InlineData("home,join,home", false)]
    [InlineData("home,join,home,join", true)]
    public void IsInGame_FollowsJoinAndLeaveLines(string events, bool expected)
    {
        var log = string.Join("\n", events.Split(',').Select(e => e == "join"
            ? "2026-12-29T12:20:02.151Z,1462.1,3a20,6 [FLog::Output] ! Joining game '00000000-0000-0000-0000-000000000000' place 1818 at 10.0.0.1"
            : "2026-12-29T12:22:05.784Z,1585.7,392c,6 [FLog::SingleSurfaceApp] returnToLuaApp: (stage:UGCGame)."));
        Assert.Equal(expected, ServerRegionService.EndsInGame(new StringReader(log)));
    }
}
