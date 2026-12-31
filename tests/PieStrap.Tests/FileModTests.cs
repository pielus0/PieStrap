using System.Buffers.Binary;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class FileModTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "PieStrapFileMods_" + Guid.NewGuid().ToString("N"));
    private string Version => Path.Combine(_root, "Version");
    private string Cache => Path.Combine(_root, "cache");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string Put(string relative, string text)
    {
        var path = Path.Combine(Version, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    // Kenarlar Roblox'un kendi gökyüzü dosyalarından ölçüldü: (yüz, u, v) aynı noktayı gösterir.
    [Theory]
    [InlineData("bk", "rt")]
    [InlineData("rt", "ft")]
    [InlineData("ft", "lf")]
    [InlineData("lf", "bk")]
    public void SideFaces_ContinueToTheRight(string left, string right)
    {
        foreach (var v in new[] { -1, -0.4, 0.3, 1 }) Same(SkyMaker.Direction(left, 1, v), SkyMaker.Direction(right, -1, v));
    }

    [Fact]
    public void TopAndBottom_MeetTheSides()
    {
        foreach (var t in new[] { -1, -0.4, 0.3, 1 })
        {
            Same(SkyMaker.Direction("up", t, 1), SkyMaker.Direction("rt", t, -1));
            Same(SkyMaker.Direction("up", -1, t), SkyMaker.Direction("bk", t, -1));
            Same(SkyMaker.Direction("up", 1, t), SkyMaker.Direction("ft", -t, -1));
            Same(SkyMaker.Direction("up", t, -1), SkyMaker.Direction("lf", -t, -1));
            Same(SkyMaker.Direction("dn", t, -1), SkyMaker.Direction("rt", t, 1));
            Same(SkyMaker.Direction("dn", -1, t), SkyMaker.Direction("bk", -t, 1));
            Same(SkyMaker.Direction("dn", 1, t), SkyMaker.Direction("ft", t, 1));
            Same(SkyMaker.Direction("dn", t, 1), SkyMaker.Direction("lf", -t, 1));
        }
    }

    private static void Same((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        Assert.True(Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) < 1e-9, $"{a} != {b}");

    [Fact]
    public void Dds_MatchesRobloxFormatAndKeepsColors()
    {
        const int size = 1024;
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (40, 120, 230, 255);
        var dds = SkyMaker.Dds(pixels, size);
        int At(int offset) => BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(offset));
        Assert.Equal(699192, dds.Length);
        Assert.Equal((0x20534444, 124, 0xA1007, 1024, 1024, 524288, 11), (At(0), At(4), At(8), At(12), At(16), At(20), At(28)));
        Assert.Equal((32, 4, 0x31545844, 0x401008), (At(76), At(80), At(84), At(108)));
        var color = BinaryPrimitives.ReadUInt16LittleEndian(dds.AsSpan(128));
        Assert.InRange((color >> 11) * 255 / 31, 222, 238);
        Assert.InRange((color >> 5 & 63) * 255 / 63, 115, 125);
        Assert.InRange((color & 31) * 255 / 31, 32, 48);
    }

    [Fact]
    public void Dds_KeepsColorsThatMoveInOppositeDirections()
    {
        // Yeşil sabitken kırmızı artıp mavi azalır; yanlış köşegen iki ucu da mora çevirir.
        var pixels = new byte[4 * 4 * 4];
        for (var i = 0; i < 16; i++) (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = (i % 4 < 2 ? (byte)255 : (byte)0, 100, i % 4 < 2 ? (byte)0 : (byte)255, 255);
        var dds = SkyMaker.Dds(pixels, 4);
        var ends = new[] { BinaryPrimitives.ReadUInt16LittleEndian(dds.AsSpan(128)), BinaryPrimitives.ReadUInt16LittleEndian(dds.AsSpan(130)) }.Select(c => (c >> 11, c & 31)).Order();
        Assert.Equal(new[] { (0, 31), (31, 0) }, ends);
    }

    [Fact]
    public void Sky_RedrawsDamagedCacheAndCleansOldPictures()
    {
        string cache = Path.Combine(Cache, "sky"), left = Path.Combine(cache, "new-old"), old = Path.Combine(cache, "own-old");
        var file = SkyMaker.Files("night", null, cache, 16)[0].Source;
        File.WriteAllBytes(file, []);
        Directory.CreateDirectory(left);
        Directory.SetLastWriteTimeUtc(left, DateTime.UtcNow.AddHours(-2));
        Directory.CreateDirectory(old);
        Assert.Equal(file, SkyMaker.Files("night", null, cache, 16)[0].Source);
        Assert.True(new FileInfo(file).Length > 128);
        Assert.Equal((false, true), (Directory.Exists(left), Directory.Exists(old))); // resim yalnızca yeni resim gelince silinir
        Assert.Empty(SkyMaker.Files("?", null, cache));
        Assert.Empty(SkyMaker.Files(SkyMaker.Own, Path.Combine(_root, "none.png"), cache));
    }

    [Fact]
    public void InterruptedApply_CanStillBeRestored()
    {
        string oof = Put(@"content\sounds\oof.ogg", "oof"), ouch = Put(@"content\sounds\ouch.ogg", "ouch"), own = Path.Combine(_root, "own.ogg");
        File.WriteAllText(own, "own");
        var service = new ModService(Path.Combine(_root, "Mods"), Cache);
        using (File.Open(ouch, FileMode.Open, FileAccess.Read, FileShare.Read)) // ikinci dosyaya yazılamaz
            Assert.ThrowsAny<IOException>(() => service.ApplyMods(Version, new AppSettings { EnableCustomDeathSound = true, CustomDeathSoundPath = own }));
        Assert.Equal("own", File.ReadAllText(oof));
        service.RestoreAllMods(Version);
        Assert.Equal(("oof", "ouch"), (File.ReadAllText(oof), File.ReadAllText(ouch)));
    }

    [Fact]
    public void OwnPicture_HasNoSeamBehindAndIsNotMirrored()
    {
        Directory.CreateDirectory(_root);
        foreach (var (width, height) in new[] { (160, 90), (200, 100) })
        {
            var pixels = new byte[width * height * 4];
            for (var i = 0; i < pixels.Length; i += 4) { pixels[i + 2] = (byte)(i / 4 % width * 255 / width); pixels[i + 3] = 255; }
            var path = Path.Combine(_root, $"{width}.png");
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
            using (var file = File.Create(path)) png.Save(file);
            var paint = SkyMaker.Wrap(path);
            var (left, right) = (SkyMaker.Direction("rt", -0.6, -0.2), SkyMaker.Direction("rt", 0.6, -0.2));
            Assert.True(paint(left.X, left.Y, left.Z).R < paint(right.X, right.Y, right.Z).R);
            if (width == 160) // panoramada bu düz geçişin kendisi arkada kesilir
                Assert.InRange(Math.Abs(paint(-1, 0.1, 0.001).R - paint(-1, 0.1, -0.001).R), 0, 0.02);
        }
    }

    [Fact]
    public void SkyAndCursor_ApplyAndRestore()
    {
        var sky = Put(@"PlatformContent\pc\textures\sky\sky512_up.tex", "roblox-sky");
        var arrow = Put(@"content\textures\Cursors\KeyboardMouse\ArrowCursor.png", "roblox-arrow");
        foreach (var id in SkyMaker.Ready) Assert.Equal(6, SkyMaker.Files(id, null, Path.Combine(Cache, "sky"), 16).Count); // önbellekte hazır olsun
        var service = new ModService(Path.Combine(_root, "Mods"), Cache);
        var settings = new AppSettings { SkyDesign = "night", EnableCustomCursor = true, CursorDesign = "heart", CursorColor = "#FF0000" };

        Assert.Equal(8, service.ApplyMods(Version, settings));
        Assert.Equal("DDS ", File.ReadAllText(sky)[..4]);
        using (var stream = File.OpenRead(arrow))
        {
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var pixel = new byte[4];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect(32, 32, 1, 1), pixel, 4, 0);
            Assert.Equal((64, 64), (frame.PixelWidth, frame.PixelHeight));
            Assert.Equal(new byte[] { 0, 0, 255, 255 }, pixel);
        }

        (settings.SkyDesign, settings.EnableCustomCursor) = (SkyMaker.Own, false); // resmi seçilmemiş
        Assert.Equal(0, service.ApplyMods(Version, settings));
        Assert.Equal(("roblox-sky", "roblox-arrow"), (File.ReadAllText(sky), File.ReadAllText(arrow)));
    }

    [Fact]
    public void BuiltInDeathSound_CopiesTheOriginalOverTheOther()
    {
        string oof = Put(@"content\sounds\oof.ogg", "oof"), ouch = Put(@"content\sounds\ouch.ogg", "ouch"), own = Path.Combine(_root, "own.ogg");
        File.WriteAllText(own, "own");
        var service = new ModService(Path.Combine(_root, "Mods"), Cache);
        (string, string) Apply(bool on, string? preset)
        {
            service.ApplyMods(Version, new AppSettings { EnableCustomDeathSound = on, DeathSoundPreset = preset, CustomDeathSoundPath = own });
            Assert.Equal("oof", File.ReadAllText(ModService.OriginalDeathSound(Version, "oof")));
            Assert.Equal("ouch", File.ReadAllText(ModService.OriginalDeathSound(Version, "ouch")));
            return (File.ReadAllText(oof), File.ReadAllText(ouch));
        }
        Assert.Equal(("oof", "oof"), Apply(true, "oof"));
        Assert.Equal(("oof", "oof"), Apply(true, "oof"));
        Assert.Equal(("ouch", "ouch"), Apply(true, "ouch"));
        Assert.Equal(("own", "own"), Apply(true, null));
        Assert.Equal(("oof", "oof"), Apply(true, "oof"));
        Assert.Equal(("oof", "ouch"), Apply(false, "oof"));
    }

    [Theory]
    [InlineData(@"PlatformContent\pc\textures\sky\sky512_up.tex", true)]
    [InlineData(@"PlatformContent\pc\shaders\x.pack", false)]
    [InlineData(@"PlatformContent\pc\textures\..\..\x.tex", false)]
    [InlineData(@"PlatformContent\pc\textures\x.dll", false)]
    public void Packs_MayOnlyTouchTextures(string path, bool allowed) => Assert.Equal(allowed, ModService.IsAllowedContentRelativePath(path));

    [Fact]
    public void Backup_KeepsReadyModsButDropsMissingFiles()
    {
        var merged = SettingsBackup.Merge(new AppSettings
        {
            EnableCustomCursor = true, CursorDesign = "neon", CustomCursorPath = @"C:\nowhere\a.png", SkyDesign = SkyMaker.Own, CustomSkyPath = @"C:\nowhere\b.png",
            EnableCustomDeathSound = true, DeathSoundPreset = "oof",
        }, new AppSettings());
        Assert.Equal((true, "neon", (string?)null), (merged.EnableCustomCursor, merged.CursorDesign, merged.CustomCursorPath));
        Assert.Equal(((string?)null, (string?)null, true), (merged.SkyDesign, merged.CustomSkyPath, merged.EnableCustomDeathSound));
    }
}
