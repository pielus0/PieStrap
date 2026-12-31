using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class GameSettingsTests
{
    [Fact]
    public void ChoicesBelongToTheWholeGame()
    {
        GamePlaces.Learn("990000002", "990000001"); // aynı oyunun ikinci bölümü
        var settings = new AppSettings();
        MainWindow.AssignGameAccount(settings, "990000001", "Ada");
        MainWindow.AssignGameAccount(settings, "990000002", "Can");
        Assert.Equal("Can", Assert.Single(settings.GameAccounts).Value);
        MainWindow.AssignGameAccount(settings, "990000001", null);
        Assert.Empty(settings.GameAccounts);

        MainWindow.SetAntiAfkFor(settings, "990000001", false);
        MainWindow.SetAntiAfkFor(settings, "990000002", false);
        Assert.Single(settings.AntiAfkOffPlaceIds);
        MainWindow.SetAntiAfkFor(settings, "990000001", true);
        Assert.Empty(settings.AntiAfkOffPlaceIds);
    }

    [Fact]
    public void CardOnlyListsWhatDiffers()
    {
        const string place = "990000011";
        var settings = new AppSettings { SaveAccountNames = true, SavedAccountNames = ["Ada"], ActiveFastFlagProfile = "A" };
        settings.FastFlagProfiles["B"] = new();
        Assert.Equal("", MainWindow.OwnSettingsText(settings, place));

        settings.AntiAfkOffPlaceIds.Add(place); // Anti-AFK zaten kapalıyken söylenmez
        Assert.Equal("", MainWindow.OwnSettingsText(settings, place));

        settings.AntiAfkEnabled = true;
        settings.GameFastFlagProfiles[place] = "B";
        settings.GameAccounts[place] = "Ada";
        settings.GameLooks[place] = new();
        Assert.Equal(4, MainWindow.OwnSettingsText(settings, place).Split('•').Length);

        settings.GameFastFlagProfiles[place] = "deleted";
        Assert.DoesNotContain("deleted", MainWindow.OwnSettingsText(settings, place));
    }
}
