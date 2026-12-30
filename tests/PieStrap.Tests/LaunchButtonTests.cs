using System.IO;
using System.Text;
using PieStrap.Scenes;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class LaunchButtonTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("piestrap-launch-test-").FullName;
    private string Themes => Path.Combine(_root, "Themes");
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static ThemeLoadResult Parse(string json) => ThemeService.Parse(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Settings_WorkInAnyDesignAndBadOnesAreReported()
    {
        var (design, problems) = Parse("""
            { "launch": { "effect": "snow", "strength": 2, "speed": 0.5, "text": "  Hadi\n oynayalım  ", "textSize": 26, "height": 120, "radius": 40, "image": "me.gif", "dim": 0.1, "account": false },
              "colors": { "launch": "#FF0000", "launchText": "#00FF00" } }
            """);
        Assert.Empty(problems);
        Assert.Equal(("snow", 2.0, 0.5, "Hadi oynayalım", 26.0, 120.0, (double?)40, "me.gif", 0.1, false),
            (design!.LaunchEffect, design.LaunchStrength, design.LaunchSpeed, design.LaunchText, design.LaunchTextSize, design.LaunchHeight, design.LaunchRadius, design.LaunchImage, design.LaunchDim, design.LaunchAccount));
        Assert.Equal(System.Windows.Media.Colors.Red, design.Colors["LaunchBrush"]);

        (design, problems) = Parse("""{ "launch": { "effect": "explode", "height": 5000, "image": "..\\x.png", "nope": 1 } }""");
        Assert.Equal(4, problems.Count);
        Assert.Equal(("none", 84.0, ""), (design!.LaunchEffect, design.LaunchHeight, design.LaunchImage));
        Assert.Equal(ThemeService.MaxLaunchText, Parse($$"""{ "launch": { "text": "{{new string('a', 500)}}" } }""").Design!.LaunchText.Length);
    }

    [Theory]
    [InlineData("""{ "button": { "pieces": true } }""", "puzzle")] // 0.8.3'te kaydedilen tasarım
    [InlineData("""{ "button": { "pieces": true }, "launch": { "effect": "none" } }""", "none")]
    [InlineData("""{ "launch": { "effect": "stars" }, "button": { "pieces": true } }""", "stars")]
    [InlineData("{}", "none")]
    public void Effect_KeepsTheOldPuzzleSetting(string json, string expected) => Assert.Equal(expected, Parse(json).Design!.LaunchEffect);

    [Fact]
    public void Colors_FollowTheAccentUntilTheButtonHasItsOwn()
    {
        static System.Windows.ResourceDictionary Apply(string json)
        {
            var resources = new System.Windows.ResourceDictionary();
            foreach (var key in new[] { "BgBrush", "CardBrush", "SubCardBrush", "TextPrimary", "AccentBrush" }) resources[key] = System.Windows.Media.Brushes.Navy;
            ThemeService.Apply(resources, Parse(json).Design!);
            return resources;
        }
        static string Color(System.Windows.ResourceDictionary r, string key) => ((System.Windows.Media.SolidColorBrush)r[key]).Color.ToString();
        Assert.Equal("#FF123456", Color(Apply("""{ "colors": { "accent": "#123456" } }"""), "LaunchBrush"));
        var own = Apply("""{ "colors": { "accent": "#123456", "launch": "#FF0000" } }""");
        Assert.Equal(("#FF123456", "#FFFF0000"), (Color(own, "AccentBrush"), Color(own, "LaunchBrush")));
    }

    [Fact]
    public void Picture_TravelsWithTheDesign()
    {
        var id = ThemeService.Copy("Sakura", Themes);
        var folder = ThemeService.UserFolder(id, Themes)!;
        var source = Path.Combine(_root, "button.gif");
        File.WriteAllText(source, "gif");
        var name = ThemeService.AddMedia(id, source, Themes);
        var file = ThemeService.UserFile(id, Themes)!;
        File.WriteAllBytes(file, ThemeService.WithText(File.ReadAllBytes(file), "launch", "image", name));
        Assert.Empty(ThemeService.Load(id, Themes).Problems);

        var copy = ThemeService.Copy(id, Themes);
        Assert.True(File.Exists(Path.Combine(ThemeService.UserFolder(copy, Themes)!, "button.gif")));

        var package = Path.Combine(_root, "x.piestraptheme");
        DesignPackage.Export(folder, package);
        var design = DesignPackage.Unpack(package, Path.Combine(_root, "temp"));
        Assert.Empty(design.Problems);
        Assert.True(File.Exists(Path.Combine(design.Folder, "button.gif")));

        File.Delete(Path.Combine(folder, "button.gif"));
        var (missing, problems) = ThemeService.Load(id, Themes);
        Assert.Equal("", missing!.LaunchImage);
        Assert.Equal("launch.image", Assert.Single(problems).Setting);
        File.Delete(package);
        DesignPackage.Export(folder, package);
        design = DesignPackage.Unpack(package, Path.Combine(_root, "temp"));
        Assert.Equal(("", "launch.image"), (design.Design.LaunchImage, Assert.Single(design.Problems).Setting));
    }

    [Fact]
    public void Editor_OffersEveryEffectTheFileAccepts()
    {
        foreach (var name in ButtonEffect.Names)
            Assert.Equal(name, Parse($$"""{ "launch": { "effect": "{{name}}" } }""").Design!.LaunchEffect);
    }
}
