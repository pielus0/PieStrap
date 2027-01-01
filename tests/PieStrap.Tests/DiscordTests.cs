using System.Text.Json;
using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class DiscordTests
{
    private static readonly DiscordFacts Facts = new("Crossroads", "1818", "Frankfurt, DE", "120 FPS", "45 ms", "Default", "Song - Artist",
        "https://tr.rbxcdn.com/icon", new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void AutomaticCardShowsOnlyWhatIsTicked()
    {
        var card = DiscordStatus.Build(new AppSettings(), Facts);
        Assert.Equal("Crossroads", card.Details);
        Assert.Equal("Playing Roblox", card.State);
        Assert.Equal(Facts.ImageUrl, card.ImageUrl);
        Assert.True(card.GameInMemberList);
        Assert.Equal("https://www.roblox.com/games/1818", Assert.Single(card.Buttons!).Url); // indirme butonu kendiliğinden çıkmaz

        card = DiscordStatus.Build(new AppSettings { DiscordShowServerRegion = true, DiscordShowPerf = true, DiscordShowElapsed = false }, Facts);
        Assert.Equal("Crossroads · Frankfurt, DE", card.Details);
        Assert.Equal("120 FPS · 45 ms", card.State);
        Assert.Null(card.StartedUtc);

        card = DiscordStatus.Build(new AppSettings { DiscordShowSpotify = true, DiscordShowPerf = true }, Facts);
        Assert.Equal("♫ Song - Artist", card.State);
        Assert.Equal("PieStrap · 120 FPS · 45 ms", card.LargeText);
    }

    [Fact]
    public void HidingTheGameNameAlsoHidesPictureAndGameButton()
    {
        foreach (var settings in new[]
                 {
                     new AppSettings { DiscordShowGameName = false, DiscordDownloadButton = true },
                     new AppSettings { DiscordCustomText = true, DiscordLine1 = "Playing with friends", DiscordDownloadButton = true },
                 })
        {
            var card = DiscordStatus.Build(settings, Facts);
            Assert.Null(card.ImageUrl);
            Assert.False(card.GameInMemberList);
            Assert.Equal(DiscordStatus.DownloadUrl, Assert.Single(card.Buttons!).Url);
            Assert.DoesNotContain("Crossroads", card.Details + card.State + card.LargeText);
        }
    }

    [Fact]
    public void DownloadButtonAlsoShowsOutsideGames()
    {
        Assert.Empty(DiscordStatus.OutsideGame(new AppSettings(), "PieStrap", "Idle").Buttons!);
        var button = Assert.Single(DiscordStatus.OutsideGame(new AppSettings { DiscordDownloadButton = true }, "PieStrap", "Idle").Buttons!);
        Assert.Equal("https://piestrap.pages.dev", button.Url);
    }

    [Theory]
    [InlineData("{oyun} · {bölge}", "Crossroads · Frankfurt, DE")]
    [InlineData("{GAME} | {Region}", "Crossroads · Frankfurt, DE")]
    [InlineData("{ping} · {fps}", "45 ms · 120 FPS")]
    [InlineData("Merhaba {nedir} ", "Merhaba {nedir}")]
    [InlineData("  ", null)]
    public void OwnTextFillsPiecesInBothLanguages(string template, string? expected) => Assert.Equal(expected, DiscordStatus.Fill(template, Facts));

    [Fact]
    public void PartsWithoutInformationAreLeftOut()
    {
        var facts = Facts with { Region = null, Fps = null, Music = null };
        Assert.Equal("Crossroads · 45 ms", DiscordStatus.Fill("{game} · in {region} · {fps} · {ping}", facts));
        Assert.Null(DiscordStatus.Fill("{music}", facts));
        var card = DiscordStatus.Build(new AppSettings { DiscordCustomText = true, DiscordLine1 = "{region}", DiscordLine2 = "{music}" }, facts);
        Assert.Equal("Roblox", card.Details); // Discord boş kart kabul etmez
        Assert.Null(card.State);
    }

    [Fact]
    public void LinesStayWithinDiscordsLimits()
    {
        Assert.Null(DiscordStatus.Line("A"));
        Assert.Equal("AB", DiscordStatus.Line(" AB "));
        var cut = DiscordStatus.Line(new string('x', 126) + "😀😀😀")!;
        Assert.True(cut.Length <= DiscordStatus.MaxLine);
        Assert.EndsWith("x…", cut);
    }

    [Fact]
    public void ActivityCarriesPictureButtonsAndListName()
    {
        var json = DiscordIpcCodec.BuildSetActivityJson(1, "Crossroads", null, null, "n", imageUrl: "https://tr.rbxcdn.com/icon",
            buttons: [new("Game page", "https://www.roblox.com/games/1818")], detailsInMemberList: true);
        using var document = JsonDocument.Parse(json);
        var activity = document.RootElement.GetProperty("args").GetProperty("activity");
        Assert.Equal("https://tr.rbxcdn.com/icon", activity.GetProperty("assets").GetProperty("large_image").GetString());
        Assert.Equal("fstrap_icon", activity.GetProperty("assets").GetProperty("small_image").GetString());
        Assert.Equal("Game page", activity.GetProperty("buttons")[0].GetProperty("label").GetString());
        Assert.Equal(2, activity.GetProperty("status_display_type").GetInt32());
        Assert.False(activity.TryGetProperty("state", out _));

        using var plain = JsonDocument.Parse(DiscordIpcCodec.BuildSetActivityJson(1, "PieStrap", "Idle", null));
        activity = plain.RootElement.GetProperty("args").GetProperty("activity");
        Assert.Equal("fstrap_icon", activity.GetProperty("assets").GetProperty("large_image").GetString());
        Assert.False(activity.GetProperty("assets").TryGetProperty("small_image", out _));
        Assert.False(activity.TryGetProperty("buttons", out _));
    }

    [Fact]
    public void RefusalIsReadFromDiscordsAnswer()
    {
        Assert.Equal("too long", DiscordIpcCodec.ReadRefusal("""{"cmd":"SET_ACTIVITY","evt":"ERROR","data":{"code":4000,"message":"too long"}}"""));
        Assert.Null(DiscordIpcCodec.ReadRefusal("""{"cmd":"SET_ACTIVITY","evt":null,"data":{"name":"PieStrap"}}"""));
        Assert.Null(DiscordIpcCodec.ReadRefusal("""{"cmd":"DISPATCH","evt":"READY","data":{}}"""));
        Assert.Equal("?", DiscordIpcCodec.ReadRefusal("""{"evt":"ERROR"}"""));
        Assert.Null(DiscordIpcCodec.ReadRefusal("bozuk"));
    }

    [Fact]
    public void HiddenGameCoversAllItsPlaces()
    {
        GamePlaces.Learn("990001", "990000");
        GamePlaces.Learn("990000", "990000");
        var settings = new AppSettings();
        DiscordStatus.SetHidden(settings, "990001", true);
        Assert.True(DiscordStatus.IsHidden(settings, "990000"));
        Assert.False(DiscordStatus.IsHidden(settings, "1818"));
        Assert.False(DiscordStatus.IsHidden(settings, null));
        DiscordStatus.SetHidden(settings, "990000", true);
        Assert.Single(settings.DiscordHiddenPlaceIds);
        DiscordStatus.SetHidden(settings, "990001", false);
        Assert.Empty(settings.DiscordHiddenPlaceIds);
    }

    [Fact]
    public async Task SilentDiscordCountsAsDisconnectedInsteadOfStoppingTheCaller()
    {
        // Bu bilgisayarda gerçek Discord açıksa ilk boru ondadır; denemeye karışmamak için atlanır.
        System.IO.Pipes.NamedPipeServerStream server;
        try { server = new("discord-ipc-0", System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.FirstPipeInstance); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { return; }
        await using var _ = server;
        var answered = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync();
            await server.ReadAsync(new byte[4096]);
            await server.WriteAsync(DiscordIpcCodec.EncodeFrame(DiscordIpcCodec.OpFrame, """{"evt":"READY"}""")); // sonra susar
        });
        await using var service = new DiscordRichPresenceService();
        Assert.False(await service.UpdatePresenceAsync("123456789012345678", new DiscordCard("Crossroads")));
        Assert.False(service.IsShown);
        await answered;
    }
}
