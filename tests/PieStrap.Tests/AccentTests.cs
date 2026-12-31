using System.Windows;
using System.Windows.Media;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class AccentTests
{
    private static readonly Color Card = Color.FromRgb(0x1B, 0x1D, 0x24);

    [Theory]
    [InlineData("Mavi", "#3B9EFF")]
    [InlineData("Mor", "#7565FF")]
    [InlineData("#FFD24A", "#FFD24A")]
    [InlineData("?", "#7565FF")]
    [InlineData(null, "#7565FF")]
    public void Accent_AcceptsOldNamesAndAnyColor(string? saved, string shown) => Assert.Equal(shown, App.AccentHex(saved));

    [Fact]
    public void Accent_StaysVisibleAndItsTextReadable()
    {
        foreach (var name in new[] { "Mor", "Mavi", "Yeşil", "Turuncu" }) // eski renkler aynen kalır
        {
            Assert.Equal(App.ParseAccent(name), ThemeService.VisibleAccent(App.ParseAccent(name), Card));
            Assert.Equal(Colors.White, TextOn(App.ParseAccent(name)));
        }
        Assert.True(ThemeService.Contrast(ThemeService.VisibleAccent(Colors.Black, Card), Card) >= 2.6);
        Assert.NotEqual(Colors.White, TextOn(Color.FromRgb(0xFF, 0xD2, 0x4A)));
        Assert.NotEqual(Colors.White, TextOn(Colors.White));
    }

    private static Color TextOn(Color accent)
    {
        var resources = new ResourceDictionary { ["AccentBrush"] = new SolidColorBrush(accent) };
        foreach (var key in new[] { "BgBrush", "CardBrush", "SubCardBrush", "InputBgBrush", "ButtonBrush", "ButtonHoverBrush", "BorderBrushColor", "ButtonBorderBrush", "TextPrimary", "TextMuted" })
            resources[key] = new SolidColorBrush(Card);
        ThemeService.Apply(resources, new ThemeDesign());
        return ((SolidColorBrush)resources["AccentTextBrush"]).Color;
    }
}
