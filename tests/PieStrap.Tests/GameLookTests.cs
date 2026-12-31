using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class GameLookTests
{
    [Fact]
    public void Look_FallsBackToAllGamesAndSurvivesBadValues()
    {
        var settings = new AppSettings { Look = new GameLook { Size = 9 }, GameLooks = { ["123"] = new GameLook { Size = 20 } } };
        Assert.Equal((20, 9, 9), (MainWindow.LookFor(settings, "123").Size, MainWindow.LookFor(settings, "456").Size, MainWindow.LookFor(settings, null).Size));

        var bad = new GameLook { Shape = "?", Color = null!, Size = 9999, Thickness = 0, Gap = -5, Brightness = 0, Vividness = 900, Warmth = -1 }.Clean();
        Assert.Equal(("cross", "#3DFF6E", 40, 1, 0), (bad.Shape, bad.Color, bad.Size, bad.Thickness, bad.Gap));
        Assert.Equal((60, 200, 0), (bad.Brightness, bad.Vividness, bad.Warmth)); // ekran tamamen kararamaz
    }

    [Fact]
    public void ColorMatrix_KeepsNeutralColorsAndOnlyChangesWhatWasAsked()
    {
        static (double R, double G, double B) Run(GameLook look, double r, double g, double b)
        {
            var m = ScreenColor.Matrix(look);
            double Out(int c) => Math.Round(r * m[c] + g * m[5 + c] + b * m[10 + c], 3);
            return (Out(0), Out(1), Out(2));
        }
        Assert.Equal((0.2, 0.5, 0.8), Run(new GameLook(), 0.2, 0.5, 0.8));
        Assert.Equal((0.5, 0.5, 0.5), Run(new GameLook { Vividness = 180 }, 0.5, 0.5, 0.5)); // gri gri kalır
        var gray = Run(new GameLook { Vividness = 0 }, 1, 0, 0);
        Assert.True(gray.R == gray.G && gray.G == gray.B);
        var warm = Run(new GameLook { Warmth = 100 }, 0.5, 0.5, 0.5);
        Assert.True(warm.R > warm.G && warm.G > warm.B && warm.B > 0.1);
    }

    [Fact]
    public void InGameLog_FollowsNewLinesOnly()
    {
        var path = Path.GetTempFileName();
        try
        {
            var log = new InGameLog(() => path);
            Assert.False(log.Read());
            File.AppendAllText(path, "x ! Joining game 'a'\n");
            Assert.True(log.Read());
            File.AppendAllText(path, "x [FLog] returnToLua"); // yarım satır
            Assert.True(log.Read());
            File.AppendAllText(path, "App: done\n");
            Assert.False(log.Read());
            File.WriteAllText(path, "! Joining game\n"); // yeni ve daha kısa günlük
            Assert.True(log.Read());
        }
        finally { File.Delete(path); }
    }
}
