using System.Text;
using System.Windows;
using System.Windows.Media;
using PieStrap.Scenes;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class LogoTests
{
    private static ThemeLoadResult Parse(string json) => ThemeService.Parse(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void EveryBuiltInDesignHasItsOwnLogo()
    {
        var used = ThemeService.List(themesDir: "none").Select(entry => ThemeService.Load(entry.Id).Design!.LogoName).ToList();
        Assert.Equal(Logo.Names.Order(), used.Order());
        foreach (var name in Logo.Names)
        {
            var image = Logo.Image(name, Colors.Teal);
            Assert.True(image.IsFrozen);
            Assert.Equal((512, 512), (image.Width, image.Height)); // taşan çizim logoyu küçültürdü
        }
    }

    [Theory]
    [InlineData("{ }", "classic")]
    [InlineData("""{ "window": { "scene": "rain" } }""", "glass")]
    [InlineData("""{ "window": { "scene": "sakura" } }""", "sakura")]
    [InlineData("""{ "window": { "scene": "sakura", "image": "me.png" } }""", "classic")]
    [InlineData("""{ "logo": "torii", "window": { "scene": "sakura" } }""", "torii")]
    public void OlderDesignsGetTheLogoOfTheirScene(string json, string logo)
    {
        var (design, problems) = Parse(json);
        Assert.Empty(problems);
        Assert.Equal(logo, design!.LogoName);
    }

    [Fact]
    public void UnknownLogoIsReportedAndTheDefaultStays()
    {
        var (design, problems) = Parse("""{ "logo": "http://example.com/x.png" }""");
        Assert.Equal("logo", Assert.Single(problems).Setting);
        Assert.Equal(Logo.Classic, design!.LogoName);
    }

    [Fact]
    public void OnlyLogosWithoutTheirOwnColorsFollowTheAccent()
    {
        Assert.Same(Logo.Image("sakura", Colors.Red), Logo.Image("sakura", Colors.Blue));
        Assert.NotSame(Logo.Image("soft", Colors.Red), Logo.Image("soft", Colors.Blue));
        Assert.Same(Logo.Image("soft", Colors.Red), Logo.Image("soft", Colors.Red));
    }
}
