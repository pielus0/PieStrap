using System.IO;
using System.Net;
using System.Net.Http;
using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class GamePlacesTests
{
    // Numaralar öteki testlerle çakışmaz: eşleme bütün uygulamada ortaktır.
    private const string Lobby = "990000000001", Match = "990000000002", Ranked = "990000000003", Other = "990000000009";

    private static void LearnGame()
    {
        foreach (var place in new[] { Lobby, Match, Ranked }) GamePlaces.Learn(place, Lobby);
    }

    [Fact]
    public void Recent_ListsAGameOnceWithItsLatestPlayTime()
    {
        LearnGame();
        var now = DateTime.UtcNow;
        RecentPlace[] recent = [new(Ranked, now), new(Other, now.AddHours(-1)), new(Match, now.AddHours(-2)), new(Lobby, now.AddHours(-3))];
        Assert.Equal(new[] { (Lobby, (DateTime?)now), (Other, now.AddHours(-1)) }, RecentGameItem.MergePlaces([], GamePlaces.Merge(recent, [])).Select(i => (i.PlaceId, i.PlayedAt)));
        // Favorideki numara değişmez ve oyun son oynananlarda bir daha çıkmaz.
        Assert.Equal(new[] { (Match, true), (Other, false) }, RecentGameItem.MergePlaces([Match], GamePlaces.Merge(recent, [Match])).Select(i => (i.PlaceId, i.IsPinned)));
    }

    [Fact]
    public void GameChoices_CoverEveryPlaceOfTheGame()
    {
        LearnGame();
        var settings = new AppSettings
        {
            AntiAfkOffPlaceIds = { Match }, GameLooks = { [Match] = new GameLook { Size = 33 } }, GameFastFlagProfiles = new() { [Lobby] = "Özel" },
            GamePlaytimeSeconds = new() { [Match] = 60, [Ranked] = 30, [Other] = 80 },
        };
        settings.FastFlagProfiles["Özel"] = new();
        Assert.Equal((true, true, false, false), (MainWindow.AntiAfkOffFor(settings, Ranked), MainWindow.AntiAfkOffFor(settings, Match), MainWindow.AntiAfkOffFor(settings, Other), MainWindow.AntiAfkOffFor(settings, null)));
        Assert.Equal((33, new GameLook().Size), (MainWindow.LookFor(settings, Ranked).Size, MainWindow.LookFor(settings, Other).Size));
        Assert.Equal("Özel", new FastFlagService().ResolveProfileForGame(settings, Match));
        Assert.Equal("Ece", RobloxAccount.ForGame(new Dictionary<string, string> { [Match] = "Ece" }, Lobby, ["Ece", "Can"], "Can"));
        Assert.Equal(new[] { (Lobby, 90L), (Other, 80L) }, SessionTrackerService.GetLifetimeGameTotals(settings));
    }

    [Fact]
    public async Task GameInfo_LearnsPlacesFromRobloxAndRemembersThem()
    {
        var cache = Path.Combine(Path.GetTempPath(), "PieStrap.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            using var http = new HttpClient(new Fake());
            var service = new GameInfoService(http, cache);
            await service.FetchManyAsync(["990000000011", "990000000012"]);
            Assert.True(GamePlaces.SameGame("990000000011", "990000000012"));
            Assert.Equal(("990000000010", "Ball"), (GamePlaces.Root("990000000012"), service.GetCached("990000000010").Name));
            Assert.Contains("\"Root\":\"990000000010\"", File.ReadAllText(Path.Combine(cache, "game-names.json")));
            GamePlaces.Learn("990000000012", "990000000012");
            _ = new GameInfoService(http, cache); // sonraki açılış
            Assert.Equal("990000000010", GamePlaces.Root("990000000012"));
        }
        finally { if (Directory.Exists(cache)) Directory.Delete(cache, recursive: true); }
    }

    private sealed class Fake : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.RequestUri!.AbsolutePath switch
            {
                var p when p.EndsWith("/universe") => "{\"universeId\":77}",
                "/v1/games" => "{\"data\":[{\"id\":77,\"rootPlaceId\":990000000010,\"name\":\"Ball\"}]}",
                _ => "{\"data\":[]}",
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
