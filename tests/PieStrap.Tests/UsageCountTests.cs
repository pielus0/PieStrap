using System.Net;
using System.Net.Http;
using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class UsageCountTests
{
    private const string Server = "https://count.example";

    private sealed class Recorder : HttpMessageHandler
    {
        public List<string> Sent { get; } = new();
        public HttpStatusCode Answer { get; set; } = HttpStatusCode.NoContent;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Null(request.Content); // istekte adresten başka bilgi yok
            Sent.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return Task.FromResult(new HttpResponseMessage(Answer));
        }
    }

    [Fact]
    public async Task CountsOncePerDayAndMarksTheFirstOfTheMonth()
    {
        var recorder = new Recorder();
        using var http = new HttpClient(recorder);
        var settings = new AppSettings { ShareUsage = true };
        var day = new DateTime(2027, 1, 30, 23, 0, 0, DateTimeKind.Utc);
        Assert.True(await UsageCount.SendAsync(settings, http, day, Server));
        Assert.False(await UsageCount.SendAsync(settings, http, day.AddMinutes(30), Server));
        Assert.True(await UsageCount.SendAsync(settings, http, day.AddDays(1), Server));
        Assert.True(await UsageCount.SendAsync(settings, http, day.AddDays(2), Server));
        Assert.Equal(["POST /open?month=1", "POST /open", "POST /open?month=1"], recorder.Sent);
    }

    [Fact]
    public void AnyAnswerCanBeChangedLater() =>
        Assert.Equal((false, true, true, false), (UsageCount.CanChange(new(), Server), UsageCount.CanChange(new() { ShareUsage = false }, Server),
            UsageCount.CanChange(new() { ShareUsage = true }, Server), UsageCount.CanChange(new() { ShareUsage = true }, "")));

    [Fact]
    public void UpdateCheckIsOnUntilTurnedOff() => Assert.True(new AppSettings().CheckForUpdates);

    [Fact]
    public async Task SendsNothingWithoutPermissionOrServer()
    {
        var recorder = new Recorder();
        using var http = new HttpClient(recorder);
        foreach (var (answer, server) in new[] { ((bool?)null, Server), (false, Server), (true, "") })
            Assert.False(await UsageCount.SendAsync(new AppSettings { ShareUsage = answer }, http, DateTime.UtcNow, server));
        Assert.Empty(recorder.Sent);
        Assert.Equal((true, false, false, false), (UsageCount.ShouldAsk(new(), Server), UsageCount.ShouldAsk(new(), ""),
            UsageCount.ShouldAsk(new() { ShareUsage = false }, Server), UsageCount.ShouldAsk(new() { ShareUsage = true }, Server)));
    }

    [Fact]
    public async Task FailedRequest_IsTriedAgainLater()
    {
        var recorder = new Recorder { Answer = HttpStatusCode.TooManyRequests };
        using var http = new HttpClient(recorder);
        var settings = new AppSettings { ShareUsage = true };
        await Assert.ThrowsAsync<HttpRequestException>(() => UsageCount.SendAsync(settings, http, DateTime.UtcNow, Server));
        Assert.Null(settings.LastCountedDay);
    }

    [Fact]
    public void RestoringABackup_DoesNotCarryThePermission()
    {
        var merged = SettingsBackup.Merge(new AppSettings { ShareUsage = true, LastCountedDay = "2027-01-01" }, new AppSettings { ShareUsage = false });
        Assert.Equal((false, null), (merged.ShareUsage, merged.LastCountedDay));
    }
}
