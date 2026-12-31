using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

/// <summary>0.9.4: yarıda kalan işler, kilitli dosyalar ve anlaşılır hatalar.</summary>
public sealed class RobustnessTests : IDisposable
{
    private const string Lobby = "990000000101", Match = "990000000102";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "PieStrapRobust_" + Guid.NewGuid().ToString("N"));
    private string Version => Path.Combine(_root, "Version");
    private string Mods => Path.Combine(_root, "Mods");
    private ModService Service => new(Mods, Path.Combine(_root, "cache"));
    private static AppSettings With(params string[] packs) => new() { EnabledModPacks = packs.ToList() };

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static string Put(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A ve B paketleri; her biri Roblox'un bir dosyasını değiştirir.</summary>
    private (string A, string B) TwoPacks()
    {
        Put(Mods, @"A\content\a.png", "mod-a");
        Put(Mods, @"B\content\b.png", "mod-b");
        return (Put(Version, @"content\a.png", "roblox-a"), Put(Version, @"content\b.png", "roblox-b"));
    }

    private static FileStream Lock(string path, FileShare share = FileShare.Read) => File.Open(path, FileMode.Open, FileAccess.Read, share);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LockedFile_KeepsItsBackupUntilItCanBeRestored(bool restoreAll)
    {
        var (a, b) = TwoPacks();
        Service.ApplyMods(Version, With("A", "B"));
        using (Lock(a))
            if (restoreAll) Service.RestoreAllMods(Version); else Service.ApplyMods(Version, With());
        Assert.Equal(("mod-a", "roblox-b"), (File.ReadAllText(a), File.ReadAllText(b)));

        Service.ApplyMods(Version, With());
        Assert.Equal(("roblox-a", "roblox-b"), (File.ReadAllText(a), File.ReadAllText(b)));
        Assert.Empty(Directory.GetFileSystemEntries(Version, ".piestrap*"));
    }

    [Fact]
    public void LockedFile_IsStillRestoredLaterWhileAnotherModIsOn()
    {
        var (a, b) = TwoPacks();
        Service.ApplyMods(Version, With("A"));
        using (Lock(a)) Service.ApplyMods(Version, With("B"));
        Service.ApplyMods(Version, With("B"));
        Assert.Equal(("roblox-a", "mod-b"), (File.ReadAllText(a), File.ReadAllText(b)));
    }

    [Fact]
    public void FailureAfterRestoring_DoesNotDeleteTheOriginal()
    {
        var (a, b) = TwoPacks();
        Service.ApplyMods(Version, With("A"));
        using (Lock(b, FileShare.None)) Assert.ThrowsAny<IOException>(() => Service.ApplyMods(Version, With("B"))); // a geri döndü, b yedeklenemedi
        Service.ApplyMods(Version, With());
        Assert.True(File.Exists(a), "Roblox'un kendi dosyası silindi");
        Assert.Equal("roblox-a", File.ReadAllText(a));
    }

    [Fact]
    public void UnreadableManifest_RestoresFromTheBackups()
    {
        var (a, _) = TwoPacks();
        Service.ApplyMods(Version, With("A"));
        File.WriteAllText(Path.Combine(Version, ".piestrap-mod-manifest.json"), "[\"content");
        Service.ApplyMods(Version, With());
        Assert.Equal("roblox-a", File.ReadAllText(a));
    }

    [Fact]
    public void FpsAndProfileWarning_CoverEveryPlaceOfTheGame()
    {
        foreach (var place in new[] { Lobby, Match }) GamePlaces.Learn(place, Lobby);
        var settings = new AppSettings { ApplyFastFlagsOnLaunch = true, GameFastFlagProfiles = new() { [Lobby] = "Özel" } };
        settings.FastFlagProfiles["Özel"] = new() { ["DFIntTaskSchedulerTargetFps"] = 144 };
        var signature = ProfileFpsService.Signature(new FastFlagService().BuildEffectiveFlags(settings, "Özel"));
        Assert.Equal("Özel", ProfileFpsService.FindUnappliedProfile(settings, Match, "başka"));
        settings.GameSessions = [new() { PlaceId = Match, FlagSignature = signature, FpsTotal = 60 * 100, FpsSampleCount = 100 }];
        Assert.Equal(1, ProfileFpsService.Compare(settings, Lobby).Sum(r => r.Sessions));
        Assert.Contains(ProfileFpsService.Compare(settings, Lobby, settings.GameSessions[0]), r => r.IsLive);

        // Başka bölümde kayıtlı seçim değiştirilebilir ve genel profile döndürülebilir.
        settings.FastFlagProfiles["Diğer"] = new();
        MainWindow.AssignGameProfile(settings, Match, "Diğer");
        Assert.Equal([new(Match, "Diğer")], settings.GameFastFlagProfiles);
        MainWindow.AssignGameProfile(settings, Lobby, settings.ActiveFastFlagProfile);
        Assert.Empty(settings.GameFastFlagProfiles);
    }

    // ---------- Öteki düzeltmeler ----------

    [Fact]
    public async Task SilentVersionServer_IsNotWaitedForLong()
    {
        using var http = new HttpClient(new Silent());
        var service = new RobloxVersionService(http, _root) { VersionTimeout = TimeSpan.FromMilliseconds(200) };
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.GetLatestVersionAsync()).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal("Error_Unreachable", ErrorReason.Key(error, online: true));
        using var cancel = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new RobloxVersionService(http, _root).GetLatestVersionAsync(cancel.Token)); // iptal hata sayılmaz
    }

    private sealed class Silent : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    [Fact]
    public void ErrorReason_NamesOnlyWhatTheUserCanFix()
    {
        static IOException Io(int code) => new("x", unchecked((int)0x80070000) | code);
        var unreachable = new HttpRequestException("x", new SocketException());
        Assert.Equal("Error_Unreachable", ErrorReason.Key(unreachable, true));
        Assert.Equal("Error_Offline", ErrorReason.Key(unreachable, false));
        Assert.Equal("Error_ServerRefused", ErrorReason.Key(new HttpRequestException("x", new HttpRequestException("y", null, HttpStatusCode.Forbidden)), true));
        Assert.Equal("Error_DiskFull", ErrorReason.Key(new InvalidOperationException("x", Io(112)), true));
        Assert.Equal("Error_FileInUse", ErrorReason.Key(Io(32), true));
        Assert.Equal("Error_NoAccess", ErrorReason.Key(new UnauthorizedAccessException(), true));
        Assert.Null(ErrorReason.Key(new TimeoutException("Başka bir kurulum sürüyor", Io(32)), true));
        Assert.Null(ErrorReason.Key(Io(2), true));
        Assert.Null(ErrorReason.Key(new NullReferenceException(), false));
    }

    [Fact]
    public void ReturningFromAGameLaunch_SeesTheOpenLauncherWithoutRaisingIt()
    {
        var scope = "robust-" + Guid.NewGuid().ToString("N");
        using var raised = new ManualResetEventSlim();
        using var open = new AppSingleInstanceService(scope);
        using var launch = new AppSingleInstanceService(scope);
        Assert.True(open.TryAcquireOrSignalExisting(raised.Set));
        Assert.False(launch.TryAcquireOrSignalExisting(() => { }, signal: false));
        Assert.False(raised.Wait(300));
    }
}
