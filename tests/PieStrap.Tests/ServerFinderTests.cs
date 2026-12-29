using System.Net;
using System.Net.Http;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class ServerFinderTests
{
    private static string Id(int n) => $"00000000-0000-0000-0000-{n:D12}";

    private sealed class Replies(params (HttpStatusCode Code, string Body)[] replies) : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var (code, body) = replies[Urls.Count];
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
        }
    }

    private static string Page(string? cursor, params string[] servers) =>
        $"{{\"nextPageCursor\":{(cursor is null ? "null" : $"\"{cursor}\"")},\"data\":[{string.Join(',', servers)}]}}";
    private static string Server(int id, int playing, int max = 30) => $"{{\"id\":\"{Id(id)}\",\"maxPlayers\":{max},\"playing\":{playing},\"fps\":59.98,\"ping\":77,\"players\":[]}}";

    [Fact]
    public async Task Fetch_JoinsBothEndsAndSkipsFullOrInvalidServers()
    {
        var web = new Replies((HttpStatusCode.OK, Page("a", Server(1, 29), Server(2, 30), "{\"id\":\"bad&x\",\"maxPlayers\":30,\"playing\":1}")),
            (HttpStatusCode.OK, Page("b", Server(1, 29), "{\"id\":\"" + Id(3) + "\",\"maxPlayers\":30,\"playing\":1}")));
        var (state, servers) = await ServerFinder.FetchAsync(new HttpClient(web), "123");
        Assert.Equal(ServerListState.Ready, state);
        Assert.Equal(new[] { Id(1), Id(3) }, servers.Select(s => s.Id));
        Assert.Equal(59.98, servers[0].Fps);
        Assert.Null(servers[1].Fps);
    }

    [Fact]
    public async Task Fetch_AsksOnceForSmallGamesAndReportsLimits()
    {
        var small = new Replies((HttpStatusCode.OK, Page(null, Server(1, 2))));
        Assert.Single((await ServerFinder.FetchAsync(new HttpClient(small), "123")).Servers);
        Assert.Single(small.Urls);

        var limited = new Replies((HttpStatusCode.TooManyRequests, "{}"));
        Assert.Equal(ServerListState.SlowDown, (await ServerFinder.FetchAsync(new HttpClient(limited), "123")).State);
        var broken = new Replies((HttpStatusCode.OK, "<html>"));
        Assert.Equal(ServerListState.Failed, (await ServerFinder.FetchAsync(new HttpClient(broken), "123")).State);
        var half = new Replies((HttpStatusCode.OK, Page("a", Server(1, 2))), (HttpStatusCode.TooManyRequests, "{}"));
        Assert.Equal(ServerListState.Ready, (await ServerFinder.FetchAsync(new HttpClient(half), "123")).State);
    }

    [Fact]
    public void Sort_ByPlayersThenServerSpeed()
    {
        var servers = new PublicServer[] { new("slow", 5, 30, 12), new("full", 20, 30, 60), new("fast", 5, 30, 60), new("empty", 1, 30) };
        string[] Order(ServerSort sort) => ServerFinder.Sort(servers, sort).Select(s => s.Id).ToArray();
        Assert.Equal(new[] { "full", "fast", "slow", "empty" }, Order(ServerSort.Most));
        Assert.Equal(new[] { "empty", "fast", "slow", "full" }, Order(ServerSort.Fewest));
        Assert.Equal(new[] { "slow", "full", "fast", "empty" }, ServerFinder.Sort(servers, ServerSort.Closest, s => s.Id == "slow" ? 60 : 200).Select(s => s.Id));
    }

    [Theory]
    [InlineData("{\"http\":200,\"status\":2,\"address\":\"128.116.86.33\"}", (int)ServerAddressState.Found, "128.116.86.33")]
    [InlineData("{\"http\":200,\"status\":2,\"address\":\"10.33.6.86\"}", (int)ServerAddressState.Unavailable, null)]
    [InlineData("{\"http\":200,\"status\":22,\"address\":null}", (int)ServerAddressState.Unavailable, null)]
    [InlineData("{\"http\":429}", (int)ServerAddressState.SlowDown, null)]
    [InlineData("{\"http\":401}", (int)ServerAddressState.SignedOut, null)]
    [InlineData("{\"http\":0}", (int)ServerAddressState.Failed, null)]
    [InlineData("[]", (int)ServerAddressState.Failed, null)]
    [InlineData(null, (int)ServerAddressState.Failed, null)]
    public void AddressReply(string? json, int state, string? ip)
    {
        var reply = ServerAddressReply.Parse(json);
        Assert.Equal(((ServerAddressState)state, ip), (reply.State, reply.Ip));
    }

    [Fact]
    public void TypicalPing_NeedsMeasurementsThatAgree()
    {
        var settings = new PieStrap.Models.AppSettings();
        foreach (var (country, ms) in new[] { ("DE", 63), ("DE", 57), ("US", 55), ("US", 151) })
            settings.ServerPings.Add(new() { Country = country, Ms = ms });
        Assert.Equal(60, ServerPingService.Typical(settings, "DE"));
        Assert.Null(ServerPingService.Typical(settings, "US"));
        Assert.Null(ServerPingService.Typical(settings, "BR"));
    }

    [Theory]
    [InlineData("roblox.com/games/920587237", true)]
    [InlineData("www.roblox.com/games/920587237/Adopt-Me", true)]
    [InlineData("roblox.com.evil.com/games/920587237", false)]
    public void GameLinkWorksWithoutScheme(string link, bool valid) => Assert.Equal(valid, RobloxGameInput.TryParsePlaceId(link, out _));
}
