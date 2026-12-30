using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class ShareTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "piestrap-share-" + Guid.NewGuid().ToString("N"))).FullName;
    private string Themes => Path.Combine(_root, "Themes");
    private string At(string name) => Path.Combine(_root, name);
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string MakeDesign(string name, string json, string? media = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Themes, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "theme.json"), json);
        if (media is not null) File.WriteAllText(Path.Combine(folder, media), "picture");
        return folder;
    }

    private string Zip(string name, params (string Path, string Text)[] files)
    {
        using var zip = ZipFile.Open(At(name), ZipArchiveMode.Create);
        foreach (var (path, text) in files)
            using (var stream = zip.CreateEntry(path).Open()) stream.Write(Encoding.UTF8.GetBytes(text));
        return At(name);
    }

    private int TempCount() => Directory.Exists(At("temp")) ? Directory.GetFileSystemEntries(At("temp")).Length : 0;

    [Fact]
    public void Design_TravelsWithItsBackgroundOnly()
    {
        var folder = MakeDesign("Night", "{ // not\n \"name\": \"Night\", \"window\": { \"image\": \"sky.png\" } }", "sky.png");
        File.WriteAllText(Path.Combine(folder, "private.txt"), "x");
        DesignPackage.Export(folder, At("night.piestraptheme"));
        using (var zip = ZipFile.OpenRead(At("night.piestraptheme")))
            Assert.Equal(new[] { "sky.png", "theme.json" }, zip.Entries.Select(e => e.FullName).Order());

        var design = DesignPackage.Unpack(At("night.piestraptheme"), At("temp"));
        Assert.Equal("user:Night 2", DesignPackage.Install(design, Themes)); // eskisinin üzerine yazmaz
        Assert.Equal("picture", File.ReadAllText(Path.Combine(Themes, "Night 2", "sky.png")));
        Assert.Contains("// not", File.ReadAllText(Path.Combine(Themes, "Night 2", "theme.json")));
        Assert.Equal(0, TempCount());
    }

    [Fact]
    public void Design_IgnoresEverythingItDoesNotNeed()
    {
        var file = Zip("bad.piestraptheme", ("theme.json", "{\"name\":\"..\\\\..\\\\evil\",\"window\":{\"image\":\"run.exe\"}}"), ("run.exe", "MZ"), ("../out.png", "x"), ("extra.png", "x"));
        var design = DesignPackage.Unpack(file, At("temp"));
        Assert.Equal("theme.json", Path.GetFileName(Assert.Single(Directory.GetFiles(design.Folder))));
        Assert.Equal("", design.Design.Image);
        Assert.Contains(design.Problems, p => p.Kind == ThemeProblemKind.ImageMissing);
        Assert.False(File.Exists(At("out.png")));
        var id = DesignPackage.Install(design, Themes);
        Assert.Equal(Themes, Path.GetDirectoryName(ThemeService.UserFolder(id, Themes)));
    }

    [Theory]
    [InlineData("theme.json", "{ broken")]
    [InlineData("other.json", "{}")]
    public void Design_RejectsBrokenFiles(string name, string text)
    {
        Assert.Equal(PackageProblem.NotAPackage, Assert.Throws<PackageException>(() => DesignPackage.Unpack(Zip("x.zip", (name, text)), At("temp"))).Problem);
        Assert.Equal(0, TempCount());
    }

    [Fact]
    public void Design_StopsAtTheSizeLimit()
    {
        var big = Zip("big.zip", ("theme.json", new string(' ', DesignPackage.MaxThemeBytes + 1)));
        Assert.Equal(PackageProblem.TooBig, Assert.Throws<PackageException>(() => DesignPackage.Unpack(big, At("temp"))).Problem);
        File.WriteAllText(At("text.zip"), "not a zip");
        Assert.Equal(PackageProblem.NotAPackage, Assert.Throws<PackageException>(() => DesignPackage.Unpack(At("text.zip"), At("temp"))).Problem);
        Assert.Equal(0, TempCount());
    }

    [Theory]
    [InlineData("a:b*c", "a b c")]
    [InlineData("con", "_con")]
    [InlineData("COM1.x", "_COM1.x")]
    [InlineData("Comet", "Comet")]
    [InlineData(" .. ", "file")]
    public void Design_NameIsAValidFolder(string name, string expected) => Assert.Equal(expected, DesignPackage.SafeName(name, "file"));

    private static AppSettings Mine() => new()
    {
        SaveAccountNames = true, SavedAccountNames = new() { "SecretUser" }, SelectedAccountName = "SecretUser", GameAccounts = new() { ["1818"] = "SecretUser" }, LastRobloxAccount = "SecretUser",
        InstallDir = @"D:\Games", ShowCountryBeforeJoin = true, Design = "user:Night", FavoritePlaceIds = new() { "1", "2" }, TotalTrackedSeconds = 77,
        FastFlagProfiles = new() { ["Varsayılan"] = new() { ["FFlagX"] = true } },
        ServerHistory = new() { new() { JobId = "keep", Blocked = true }, new() { JobId = "drop" } },
        EnableCustomCursor = true, CustomCursorPath = @"C:\nowhere\cursor.png",
    };

    [Fact]
    public void Backup_LeavesAccountsOut()
    {
        MakeDesign("Night", "{}", "sky.png");
        Directory.CreateDirectory(At("Accounts"));
        File.WriteAllText(Path.Combine(At("Accounts"), "Cookies"), "SecretUser");
        SettingsBackup.Create(Mine(), At("b.piestrapbackup"), Themes);
        using var zip = ZipFile.OpenRead(At("b.piestrapbackup"));
        Assert.Equal(new[] { "Themes/Night/sky.png", "Themes/Night/theme.json", "backup.json", "settings.json" }, zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            Assert.DoesNotContain("SecretUser", reader.ReadToEnd());
        }
    }

    [Fact]
    public void Backup_RestoresSettingsAndDesignsButKeepsThisComputersAccounts()
    {
        var folder = MakeDesign("Night", "{\"name\":\"old\"}", "sky.png");
        SettingsBackup.Create(Mine(), At("b.piestrapbackup"), Themes);
        File.WriteAllText(Path.Combine(folder, "theme.json"), "{\"name\":\"new\"}");
        MakeDesign("Other", "{}");

        var backup = SettingsBackup.Read(At("b.piestrapbackup"));
        Assert.Equal("Night", Assert.Single(backup.Designs));
        SettingsBackup.RestoreDesigns(At("b.piestrapbackup"), Themes);
        Assert.Contains("old", File.ReadAllText(Path.Combine(folder, "theme.json")));
        Assert.True(File.Exists(Path.Combine(folder, "sky.png")));
        Assert.Equal(2, Directory.GetDirectories(Themes).Length);
        Assert.Empty(Directory.GetDirectories(_root, "restore-*"));

        var here = new AppSettings { SaveAccountNames = true, SavedAccountNames = new() { "Local" }, SelectedAccountName = "Local", InstallDir = @"E:\R" };
        var merged = SettingsBackup.Merge(backup.Settings, here);
        Assert.Equal(("Local", @"E:\R", false, true), (merged.SelectedAccountName, merged.InstallDir, merged.ShowCountryBeforeJoin, merged.SaveAccountNames));
        Assert.Equal((77L, 2, "user:Night", "keep"), (merged.TotalTrackedSeconds, merged.FavoritePlaceIds.Count, merged.Design, Assert.Single(merged.ServerHistory).JobId));
        Assert.True(merged.FastFlagProfiles["Varsayılan"].ContainsKey("FFlagX"));
        Assert.Equal((false, (string?)null), (merged.EnableCustomCursor, merged.CustomCursorPath)); // dosya bu bilgisayarda yok
    }

    [Fact]
    public void Backup_NeverWritesOutsideTheThemesFolder()
    {
        var file = Zip("evil.piestrapbackup", ("backup.json", "{\"Format\":1}"), ("settings.json", "{}"), ("Themes/../../evil.png", "x"), ("Themes/../evil.png", "x"),
            ("Themes/a/run.exe", "x"), ("Themes/a\\..\\..\\b/theme.json", "{}"), ("Themes/ok/theme.json", "{}"));
        Assert.Equal("ok", Assert.Single(SettingsBackup.Read(file).Designs));
        SettingsBackup.RestoreDesigns(file, Themes);
        Assert.Equal("ok", Path.GetFileName(Assert.Single(Directory.GetDirectories(Themes))));
        Assert.Empty(Directory.GetFiles(_root, "evil.png", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("{\"Format\":2}", "{}", (int)PackageProblem.NewerVersion)]
    [InlineData("{\"Format\":1}", "{\"FavoritePlaceIds\":5}", (int)PackageProblem.NotAPackage)]
    [InlineData("{\"Format\":1}", "null", (int)PackageProblem.NotAPackage)]
    public void Backup_RejectsWhatItCannotRead(string info, string settings, int problem) =>
        Assert.Equal((PackageProblem)problem, Assert.Throws<PackageException>(() => SettingsBackup.Read(Zip("x.piestrapbackup", ("backup.json", info), ("settings.json", settings)))).Problem);

    [Fact]
    public void Backup_KeepsThreeAutomaticCopies()
    {
        Directory.CreateDirectory(At("Backups"));
        for (var i = 1; i <= 4; i++) File.WriteAllText(Path.Combine(At("Backups"), $"before-restore-2020010{i}-000000.piestrapbackup"), "");
        File.WriteAllText(Path.Combine(At("Backups"), "mine.piestrapbackup"), "");
        var made = SettingsBackup.CreateAutomatic(new AppSettings(), At("Backups"), Themes);
        Assert.True(File.Exists(made));
        Assert.Equal(4, Directory.GetFiles(At("Backups")).Length); // üç otomatik + kullanıcınınki
    }

    private sealed class Reply(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    [Fact]
    public async Task Studio_DeletesAnInstallerRobloxDidNotSign()
    {
        var http = new HttpClient(new Reply(Encoding.ASCII.GetBytes("MZ fake")));
        await Assert.ThrowsAsync<InvalidDataException>(() => StudioInstaller.DownloadAsync(http, _root, null, default));
        Assert.Empty(Directory.GetFiles(_root));
        Assert.True(File.Exists(await StudioInstaller.DownloadAsync(http, _root, null, default, _ => { })));
    }

    [Theory]
    [InlineData("CN=Roblox Corporation, O=Roblox Corporation, C=US", true)]
    [InlineData("CN=Roblox Corporation Fake, C=US", false)]
    [InlineData("CN=Evil, O=\"CN=Roblox\", C=US", false)]
    [InlineData(null, false)]
    public void Studio_SignerMustBeRoblox(string? subject, bool expected) => Assert.Equal(expected, AuthenticodeVerifier.IsRobloxSubject(subject));

    [Fact]
    public void PuzzlePieces_FitTogetherWithoutGaps()
    {
        // Yan yana iki parça ortak kenarda ne boşluk bırakır ne de üst üste biner.
        foreach (var tab in new[] { 1, -1 })
        {
            var left = PieStrap.Scenes.Jigsaw.Piece(0, 0, 100, 0, tab, 0, 0);
            var right = PieStrap.Scenes.Jigsaw.Piece(100, 0, 100, 0, 0, 0, -tab);
            Assert.Equal(20000, left.GetArea() + right.GetArea(), 1.0);
            Assert.InRange(System.Windows.Media.Geometry.Combine(left, right, System.Windows.Media.GeometryCombineMode.Intersect, null).GetArea(), 0, 5);
            Assert.Equal(tab > 0, left.GetArea() > 10000);
        }
    }

    [Theory]
    [InlineData("#1B1D24", true)]
    [InlineData("#FFFFFF", false)]
    public void StateColors_StayReadableOnLightCards(string card, bool unchanged)
    {
        static System.Windows.Media.Color Hex(string text) => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(text);
        foreach (var color in new[] { "#4ADE80", "#FBBF24", "#F87171" })
        {
            var shown = ThemeService.Readable(Hex(color), Hex(card));
            Assert.True(ThemeService.Contrast(shown, Hex(card)) >= 4.5);
            Assert.Equal(unchanged, shown == Hex(color));
        }
    }

    [Fact]
    public void Signer_IsReadFromASignedProgram()
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Assert.True(AuthenticodeVerifier.IsTrusted(explorer));
        Assert.Contains("CN=Microsoft Windows", AuthenticodeVerifier.SignerSubject(explorer));
        Assert.Throws<InvalidDataException>(() => AuthenticodeVerifier.EnsureRobloxSigned(explorer));
    }
}
