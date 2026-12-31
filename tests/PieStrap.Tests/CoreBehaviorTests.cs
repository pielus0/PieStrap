using System.IO.Compression;
using System.Net;
using System.Text;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class CoreBehaviorTests
{
    [Fact]
    public void PackageMap_IncludesSharedCompressionDictionaries()
    {
        Assert.Equal(
            @"PlatformContent\pc\shared_compression_dictionaries\",
            RobloxVersionService.PackageMap["content-platform-dictionaries.zip"]);
    }

    [Fact]
    public async Task DeletePendingAsync_RemovesOnlyPendingSessions()
    {
        var root = Path.Combine(Path.GetTempPath(), "piestrap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var pending = Directory.CreateDirectory(Path.Combine(root, "pending_abc")).FullName;
            var saved = Directory.CreateDirectory(Path.Combine(root, "u_eymen")).FullName;
            File.WriteAllText(Path.Combine(pending, "Cookies"), "x");

            await AccountSessions.DeletePendingAsync(root);

            Assert.False(Directory.Exists(pending));
            Assert.True(Directory.Exists(saved));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SavedAccountNames_AreOptInAndEmptyByDefault()
    {
        var settings = new PieStrap.Models.AppSettings();

        Assert.False(settings.SaveAccountNames);
        Assert.Empty(settings.SavedAccountNames);
        Assert.True(settings.TrackGameActivity);
    }

    [Fact]
    public void SavedAccountNames_TrimsAndRejectsDuplicatesWithoutCaseSensitivity()
    {
        var names = new List<string>();

        Assert.True(SavedAccountNames.TryAdd(names, "  Eymen_2 ", out var added, out _));
        Assert.Equal("Eymen_2", added);
        Assert.False(SavedAccountNames.TryAdd(names, "eymen_2", out _, out var error));
        Assert.Contains("zaten kayıtlı", error);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("has space")]
    [InlineData("ğüşi")]
    [InlineData("abcdefghijklmnopqrstu")]
    public void SavedAccountNames_RejectsInvalidUsernames(string username)
    {
        Assert.False(SavedAccountNames.TryAdd(new List<string>(), username, out _, out _));
    }

    [Fact]
    public void SavedAccountNames_LimitsSavedNamesToFive()
    {
        var names = new List<string> { "Alpha", "Bravo", "Charlie", "Delta", "Echo" };

        Assert.False(SavedAccountNames.TryAdd(names, "Foxtrot", out _, out var error));
        Assert.Equal(5, names.Count);
        Assert.Contains("beş", error);
    }

    [Fact]
    public void ParseManifest_PreservesInstallerEntryForNonZipSkipLogic()
    {
        const string manifest = "v0\ncontent-platform-dictionaries.zip\n0123456789abcdef0123456789abcdef\n1024\n2048\nRobloxPlayerInstaller.exe\nnot-a-hash\n0\n0";

        var packages = RobloxVersionService.ParseManifest(manifest);

        Assert.Equal(2, packages.Count);
        var package = packages[0];
        Assert.Equal("content-platform-dictionaries.zip", package.Name);
        Assert.Equal("0123456789abcdef0123456789abcdef", package.Md5);
        Assert.Equal(1024L, package.Size);
        Assert.Equal("RobloxPlayerInstaller.exe", packages[1].Name);
        Assert.False(RobloxVersionService.PackageMap.ContainsKey("RobloxPlayerInstaller.exe"));
    }

    [Fact]
    public void ExtractZip_RejectsPathTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "PieStrap.Tests", Guid.NewGuid().ToString("N"));
        var archivePath = Path.Combine(root, "payload.zip");
        var targetDir = Path.Combine(root, "safe");
        var escapedPath = Path.Combine(root, "escaped.txt");
        Directory.CreateDirectory(root);

        try
        {
            using (var file = new FileStream(archivePath, FileMode.CreateNew))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("../escaped.txt").Open()))
                writer.Write("not allowed");

            Assert.Throws<InvalidDataException>(() => RobloxVersionService.ExtractZip(archivePath, targetDir));
            Assert.False(File.Exists(escapedPath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void FastFlagFilter_RejectsKeysOutsideAllowlist()
    {
        var flags = new Dictionary<string, object>
        {
            ["FFlagDebugGraphicsPreferD3D11"] = true,
            ["DFIntUnknownFlag"] = 60L,
        };

        var accepted = new FastFlagService().Filter(flags, out var rejected);

        Assert.Single(accepted);
        Assert.Contains("FFlagDebugGraphicsPreferD3D11", accepted.Keys);
        Assert.Equal(new[] { "DFIntUnknownFlag" }, rejected);
    }

    [Fact]
    public void RecentPlaces_OrdersLatestJoinFirstAndRemovesEarlierDuplicates()
    {
        var ordered = ServerRegionService.MostRecentUniqueFirst(new[] { "place-a", "place-b", "place-a", "place-c" });

        Assert.Equal(new[] { "place-c", "place-a", "place-b" }, ordered);
    }

    [Fact]
    public void ProtocolOwnership_RequiresExactExecutablePathAndArguments()
    {
        var currentExe = Path.Combine(Path.GetTempPath(), "PieStrap.exe");
        var otherExe = Path.Combine(Path.GetTempPath(), "Other", "FStrap.exe");

        Assert.True(ProtocolRegistrar.IsCommandFor($"\"{currentExe}\" \"%1\"", currentExe));
        Assert.False(ProtocolRegistrar.IsCommandFor($"\"{otherExe}\" \"%1\"", currentExe));
        Assert.False(ProtocolRegistrar.IsCommandFor($"\"{currentExe}\" --other \"%1\"", currentExe));
    }

    [Theory]
    [InlineData("0.650.0.6500707", "0.649.0.6490000", true)]
    [InlineData("0.650.0.6500707", "0.650.0.6500707", false)]
    [InlineData("0.649.0.1", "0.650.0.1", false)]
    [InlineData("0.650.0.6500707", "version-abc123", true)]   // ayrıştırılamayan etiket: "güncel" sayılmaz
    [InlineData("v0.3.0", "0.2.0", true)]
    [InlineData("v0.2.0", "0.2.0", false)]
    [InlineData("V0.3.0", "v0.2.0", true)]
    public void VersionCompare_DecidesWhetherAnUpdateExists(string latest, string installed, bool expected)
    {
        Assert.Equal(expected, VersionCompare.IsNewer(latest, installed));
    }

    [Fact]
    public async Task AppUpdateService_ReturnsTheGitHubReleasePageForAVersionWithVPrefix()
    {
        const string releaseUrl = "https://github.com/pielus0/PieStrap/releases/tag/v0.3.0";
        var handler = new StaticHttpMessageHandler(
            "{\"tag_name\":\"v0.3.0\",\"html_url\":\"" + releaseUrl + "\"}");
        using var http = new HttpClient(handler);
        var service = new AppUpdateService(http);

        var update = await service.GetAvailableUpdateAsync("0.2.0");

        Assert.NotNull(update);
        Assert.Equal("v0.3.0", update.Version);
        Assert.Equal(releaseUrl, update.ReleaseUri.AbsoluteUri);
        Assert.Equal("https://api.github.com/repos/pielus0/PieStrap/releases/latest", handler.RequestUri?.AbsoluteUri);
        Assert.Equal("application/vnd.github+json", handler.AcceptHeader);
    }

    [Fact]
    public async Task AppUpdateService_DoesNotReturnTheInstalledReleaseOrOpenAnUntrustedUrl()
    {
        using var sameVersionHttp = new HttpClient(new StaticHttpMessageHandler(
            "{\"tag_name\":\"v0.2.0\",\"html_url\":\"https://github.com/pielus0/PieStrap/releases/tag/v0.2.0\"}"));
        var sameVersion = await new AppUpdateService(sameVersionHttp).GetAvailableUpdateAsync("0.2.0");

        using var untrustedUrlHttp = new HttpClient(new StaticHttpMessageHandler(
            "{\"tag_name\":\"v0.3.0\",\"html_url\":\"https://example.com/download\"}"));
        var untrustedUrl = await new AppUpdateService(untrustedUrlHttp).GetAvailableUpdateAsync("0.2.0");

        Assert.Null(sameVersion);
        Assert.Null(untrustedUrl);
    }

    [Theory]
    [InlineData("128.116.4.33", true)]
    [InlineData("10.0.0.5", false)]
    [InlineData("192.168.1.10", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("not-an-ip", false)]
    public void ServerRegion_OnlyPublicAddressesAreLookedUp(string ip, bool expected)
    {
        Assert.Equal(expected, ServerRegionService.IsPublic(ip));
    }

    [Theory]
    [InlineData("RobloxApp.zip", RobloxVersionService.PackageKind.Known)]
    [InlineData("robloxapp.ZIP", RobloxVersionService.PackageKind.Known)]
    [InlineData("content-brand-new.zip", RobloxVersionService.PackageKind.UnknownArchive)]
    [InlineData("RobloxPlayerInstaller.exe", RobloxVersionService.PackageKind.NonArchive)]
    public void ClassifyPackage_SkipsUnknownPackagesInsteadOfAbortingTheInstall(string name, RobloxVersionService.PackageKind expected)
    {
        Assert.Equal(expected, RobloxVersionService.ClassifyPackage(name));
    }

    // ---------- WebView2 kurucusu imza doğrulaması ----------

    [Theory]
    [InlineData("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US", true)]
    [InlineData("O=Microsoft Corporation, CN=Microsoft Corporation", true)]
    [InlineData("CN=\"Microsoft Corporation\", O=Microsoft Corporation", true)]
    [InlineData("CN=Microsoft Corporation Fake, O=Evil", false)]
    [InlineData("CN=Not Microsoft Corporation", false)]
    [InlineData("O=Microsoft Corporation, CN=Someone Else", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsMicrosoftSubject_RequiresExactCommonName(string? subject, bool expected)
    {
        Assert.Equal(expected, AuthenticodeVerifier.IsMicrosoftSubject(subject));
    }

    [Fact]
    public void Authenticode_RejectsUnsignedFilesAndMissingFiles()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fstrap-unsigned-{Guid.NewGuid():N}.exe");
        File.WriteAllText(path, "MZ not really an executable");
        try
        {
            Assert.False(AuthenticodeVerifier.IsTrusted(path));
            Assert.Throws<InvalidDataException>(() => AuthenticodeVerifier.EnsureMicrosoftSigned(path));
        }
        finally { File.Delete(path); }

        Assert.False(AuthenticodeVerifier.IsTrusted(Path.Combine(Path.GetTempPath(), "does-not-exist.exe")));
    }

    // ---------- Model ayrıntısı kaydırıcısı ----------

    [Theory]
    [InlineData(250, 100, 250)]
    [InlineData(250, 400, 1000)]
    [InlineData(1000, 25, 250)]
    [InlineData(1000, 5, 250)]      // sınırın altı %25'e sıkıştırılır
    [InlineData(1000, 900, 4000)]   // sınırın üstü %400'e sıkıştırılır
    public void FlagMath_ScalesLodDistancesAndClampsPercent(long def, double percent, long expected)
    {
        Assert.Equal(expected, FlagMath.ScaleLod(def, percent));
    }

    [Fact]
    public void FlagMath_PercentRoundTripsForEverySliderStep()
    {
        for (var percent = FlagMath.MinPercent; percent <= FlagMath.MaxPercent; percent += FlagMath.Step)
        {
            var value = FlagMath.ScaleLod(1000, percent);
            Assert.Equal(percent, FlagMath.PercentFromLod(value, 1000));
        }
        Assert.Equal(100, FlagMath.PercentFromLod(123, 0)); // geçersiz varsayılan: %100
    }

    // ---------- FastFlag verisi ----------

    [Fact]
    public void FastFlagDefaults_MatchTheAllowlistAndEveryFlagHasTags()
    {
        Assert.Equal(FastFlagService.Defaults.Keys.OrderBy(x => x), FastFlagService.AllowedFlags.OrderBy(x => x));
        foreach (var name in FastFlagService.AllowedFlags)
            Assert.DoesNotContain("Bilinmiyor", FastFlagService.TagsFor(name));
        Assert.Equal(new[] { "Bilinmiyor" }, FastFlagService.TagsFor("SomethingElse"));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("FALSE", false)]
    [InlineData("144", 144L)]
    [InlineData(" -5 ", -5L)]
    [InlineData("1.5", 1.5)]
    [InlineData("abc", "abc")]
    public void ParseValue_InterpretsBoolIntegerDecimalAndText(string text, object expected)
    {
        Assert.Equal(expected, FastFlagService.ParseValue(text));
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    [InlineData(250L, "250")]
    [InlineData(1.5, "1.5")]
    public void FormatValue_UsesInvariantLowercaseRepresentation(object value, string expected)
    {
        Assert.Equal(expected, FastFlagService.FormatValue(value));
    }

    [Fact]
    public void Normalize_ConvertsJsonElementsLoadedFromSettingsToPlainValues()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(
            "{\"a\":true,\"b\":false,\"c\":250,\"d\":1.5,\"e\":\"text\"}");
        var raw = doc.RootElement.EnumerateObject()
            .ToDictionary(p => p.Name, p => (object)p.Value.Clone());

        var flags = new FastFlagService().Normalize(raw);

        Assert.Equal(true, flags["a"]);
        Assert.Equal(false, flags["b"]);
        Assert.Equal(250L, flags["c"]);
        Assert.Equal(1.5, flags["d"]);
        Assert.Equal("text", flags["e"]);
    }

    // ---------- Düzenleyici satırı ----------

    [Fact]
    public void FlagRow_EditParsesValueAndNotifiesOnlyOnRealChanges()
    {
        var edits = new List<string>();
        var row = new PieStrap.Models.FlagRow("FIntDebugForceMSAASamples", 0L, true, r => edits.Add(r.Name));

        row.ValueText = "4";
        Assert.Equal(4L, row.Value);
        Assert.Equal("4", row.ValueText);

        row.ValueText = "4";    // aynı değer: bildirim yok
        row.ValueText = "   ";  // boş: reddedilir, değer korunur
        Assert.Equal(4L, row.Value);
        Assert.Single(edits);

        row.ValueText = "true";
        Assert.Equal(true, row.Value);
        Assert.Equal(2, edits.Count);
    }

    [Fact]
    public void FlagRow_ReportsWhetherRobloxWillReadTheFlag()
    {
        var known = new PieStrap.Models.FlagRow("DFFlagDisableDPIScale", true, true, _ => { });
        var unknown = new PieStrap.Models.FlagRow("DFIntTaskSchedulerTargetFps", 144L, true, _ => { });

        Assert.True(known.Allowed);
        Assert.Equal("✓", known.AllowedMark);
        Assert.False(unknown.Allowed);
        Assert.Equal("✕", unknown.AllowedMark);
        Assert.Equal(new[] { "Bilinmiyor" }, unknown.Tags);
    }

    // ---------- Tanılama maskelemesi ----------

    [Fact]
    public void DiagnosticsRedact_MasksUserProfileWithoutCorruptingFlagsOrLogTerms()
    {
        const string input = @"Exe: C:\Users\app\AppData\Local\FStrap\FStrap.exe | Flag: ClientAppSettings.json | RobloxApp.zip";

        var redacted = DiagnosticsService.Redact(input, "app", @"C:\Users\app");

        Assert.Equal(
            @"Exe: C:\Users\<kullanici>\AppData\Local\FStrap\FStrap.exe | Flag: ClientAppSettings.json | RobloxApp.zip",
            redacted);
    }

    [Fact]
    public void UriForTicket_EscapesTicketAndRejectsInjectedArguments()
    {
        var now = DateTimeOffset.FromUnixTimeMilliseconds(1234);
        var uri = RobloxLauncher.UriForTicket("ab+c/=", now);
        Assert.Equal("roblox-player:1+launchmode:app+gameinfo:ab%2Bc%2F%3D+launchtime:1234", uri);
        Assert.True(RobloxLauncher.IsRobloxUri(uri!));
        Assert.Null(RobloxLauncher.UriForTicket("a b", now));
        Assert.Null(RobloxLauncher.UriForTicket("a\"--x", now));
        Assert.Null(RobloxLauncher.UriForTicket("", now));
        Assert.Null(RobloxLauncher.UriForTicket(null, now));

        var game = RobloxLauncher.UriForTicket("ab", now, "123")!;
        Assert.StartsWith("roblox-player:1+launchmode:play+gameinfo:ab+launchtime:1234+placelauncherurl:https%3A%2F%2Fwww.roblox.com%2F", game);
        Assert.True(RobloxLauncher.TryGetPlaceId(game, out var place));
        Assert.Equal("123", place);
        Assert.Null(RobloxLauncher.UriForTicket("ab", now, "1&x=2"));

        const string job = "0f8fad5b-d9cb-469f-a165-70867728950e";
        var server = Uri.UnescapeDataString(RobloxLauncher.UriForTicket("ab", now, "123", job)!);
        Assert.Contains("request=RequestGameJob&placeId=123&gameId=" + job, server);
        Assert.Null(RobloxLauncher.UriForTicket("ab", now, "123", "x&y=1"));
    }

    [Fact]
    public void AvatarService_MatchesNamesAndAcceptsOnlyFinishedRobloxImages()
    {
        var ids = AvatarService.ReadUserIds(System.Text.Json.Nodes.JsonNode.Parse(
            """{"data":[{"requestedUsername":"Alpha","id":7,"name":"Alpha"},{"id":8,"name":"NoRequest"}]}"""));
        Assert.Equal("Alpha", Assert.Single(ids).Value);

        var urls = AvatarService.ReadImageUrls(System.Text.Json.Nodes.JsonNode.Parse("""
            {"data":[{"targetId":7,"state":"Completed","imageUrl":"https://tr.rbxcdn.com/a.png"},
                     {"targetId":8,"state":"Pending","imageUrl":"https://tr.rbxcdn.com/b.png"},
                     {"targetId":9,"state":"Completed","imageUrl":"https://example.com/c.png"},
                     {"targetId":10,"state":"Completed","imageUrl":null}]}
            """));
        Assert.Equal(7, Assert.Single(urls).Key);
        Assert.Empty(AvatarService.ReadImageUrls(null));
    }

    [Fact]
    public void GameInfoService_ReadsLegacyNameCacheAndFlagsStaleRefresh()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "PieStrap.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        try
        {
            File.WriteAllText(Path.Combine(cacheDir, "game-names.json"), "{\"1818\":\"Crossroads\"}");
            using var http = new HttpClient();
            var service = new GameInfoService(http, cacheDir);

            var cached = service.GetCached("1818");
            Assert.Equal("Crossroads", cached.Name);
            Assert.Null(cached.IconPath);
            Assert.True(service.NeedsRefresh("1818"));
        }
        finally
        {
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true);
        }
    }

    // ---------- FastFlag profil yeniden adlandırma & yok sayılanları temizleme ----------

    [Fact]
    public void TryRenameProfile_RenamesActiveProfileAndPreservesFlags()
    {
        var settings = new PieStrap.Models.AppSettings
        {
            ActiveFastFlagProfile = "Varsayılan",
            FastFlags = new Dictionary<string, object> { ["FFlagDebugGraphicsPreferD3D11"] = true },
            FastFlagProfiles = new Dictionary<string, Dictionary<string, object>>
            {
                ["Varsayılan"] = new() { ["FFlagDebugGraphicsPreferD3D11"] = true }
            }
        };

        var ok = FastFlagService.TryRenameProfile(settings, "Varsayılan", "  Oyun  ", out var renamed, out var error);

        Assert.True(ok);
        Assert.Equal(string.Empty, error);
        Assert.Equal("Oyun", renamed);
        Assert.Equal("Oyun", settings.ActiveFastFlagProfile);
        Assert.False(settings.FastFlagProfiles.ContainsKey("Varsayılan"));
        Assert.True(settings.FastFlagProfiles.ContainsKey("Oyun"));
        Assert.Equal(true, settings.FastFlagProfiles["Oyun"]["FFlagDebugGraphicsPreferD3D11"]);
    }

    [Fact]
    public void TryRenameProfile_RejectsEmptyAndDuplicateNamesCaseInsensitively()
    {
        var settings = new PieStrap.Models.AppSettings
        {
            ActiveFastFlagProfile = "Varsayılan",
            FastFlagProfiles = new Dictionary<string, Dictionary<string, object>>
            {
                ["Varsayılan"] = new() { ["FFlagDebugGraphicsPreferD3D11"] = true },
                ["Profil 1"] = new()
            }
        };

        Assert.False(FastFlagService.TryRenameProfile(settings, "Varsayılan", "   ", out _, out _));
        Assert.False(FastFlagService.TryRenameProfile(settings, "Varsayılan", new string('a', 51), out _, out _));
        Assert.False(FastFlagService.TryRenameProfile(settings, "Varsayılan", "profil 1", out _, out var dupError));
        Assert.Contains("zaten var", dupError);
        Assert.Equal("Varsayılan", settings.ActiveFastFlagProfile);
        Assert.True(settings.FastFlagProfiles.ContainsKey("Varsayılan"));
    }

    [Fact]
    public void RemoveIgnoredFlags_RemovesOnlyKeysOutsideAllowlist()
    {
        var flags = new Dictionary<string, object>
        {
            ["FFlagDebugGraphicsPreferD3D11"] = true,
            ["FIntDebugForceMSAASamples"] = 4L,
            ["DFIntTaskSchedulerTargetFps"] = 144L,
            ["FFlagCustomIgnoredFlag"] = false
        };

        var removed = FastFlagService.RemoveIgnoredFlags(flags);

        Assert.Equal(2, removed);
        Assert.Equal(2, flags.Count);
        Assert.True(flags.ContainsKey("FFlagDebugGraphicsPreferD3D11"));
        Assert.True(flags.ContainsKey("FIntDebugForceMSAASamples"));
        Assert.False(flags.ContainsKey("DFIntTaskSchedulerTargetFps"));
        Assert.False(flags.ContainsKey("FFlagCustomIgnoredFlag"));
    }

    // ---------- Favoriler, masaüstü kısayolu, oturum özeti ve Discord IPC ----------

    [Fact]
    public void DesktopShortcut_SanitizesFileNameAndGuardsReservedNames()
    {
        Assert.Equal("Brookhaven RP", DesktopShortcutService.SanitizeFileName("Brookhaven: RP? / *", "4924922222"));
        Assert.Equal("Roblox 1818", DesktopShortcutService.SanitizeFileName("Roblox oyunu", "1818"));
        Assert.Equal("Roblox CON", DesktopShortcutService.SanitizeFileName("CON", "1818"));
        Assert.True(DesktopShortcutService.SanitizeFileName(new string('X', 100), "1818").Length <= 64);
    }

    [Fact]
    public void DesktopShortcut_BuildsValidLaunchSpecAndRejectsBadPlaceId()
    {
        var spec = DesktopShortcutService.BuildShortcutSpec(
            "1818",
            "Crossroads",
            @"C:\Apps\FStrap.exe",
            @"C:\Users\Test\Desktop");

        Assert.Equal(@"C:\Users\Test\Desktop\Crossroads.lnk", spec.ShortcutPath);
        Assert.Equal(@"C:\Apps\FStrap.exe", spec.TargetPath);
        Assert.Equal("roblox://experiences/start?placeId=1818", spec.Arguments);
        Assert.Equal(@"C:\Apps\FStrap.exe,0", spec.IconLocation);
        Assert.Throws<ArgumentException>(() =>
            DesktopShortcutService.BuildShortcutSpec("1818&evil=1", "Bad", @"C:\Apps\FStrap.exe", @"C:\Desktop"));
    }

    [Fact]
    public void RecentGameItem_MergePlacesPinsFavoritesFirstAndDeduplicates()
    {
        var now = DateTime.Now;
        var merged = PieStrap.Models.RecentGameItem.MergePlaces(
            new[] { "999", "1818", "invalid-id", "999" },
            new[]
            {
                new RecentPlace("1818", now.AddMinutes(-10)),
                new RecentPlace("2222", now.AddHours(-2)),
            });

        Assert.Equal(3, merged.Count);
        Assert.Equal("999", merged[0].PlaceId);
        Assert.True(merged[0].IsPinned);
        Assert.Equal("Sabitlenen oyun", merged[0].RelativeTime);

        Assert.Equal("1818", merged[1].PlaceId);
        Assert.True(merged[1].IsPinned);
        Assert.NotNull(merged[1].PlayedAt);

        Assert.Equal("2222", merged[2].PlaceId);
        Assert.False(merged[2].IsPinned);
    }

    [Fact]
    public void SessionTracker_RecordsAndResetsHistoryIgnoringBriefRuns()
    {
        var settings = new PieStrap.Models.AppSettings();

        Assert.False(SessionTrackerService.RecordCompletedSession(settings, TimeSpan.FromSeconds(3), "1818", DateTime.UtcNow));
        Assert.Equal(0, settings.TotalSessionCount);

        Assert.True(SessionTrackerService.RecordCompletedSession(settings, TimeSpan.FromMinutes(12), "1818", DateTime.UtcNow));
        Assert.True(SessionTrackerService.RecordCompletedSession(settings, TimeSpan.FromMinutes(63), "2222", DateTime.UtcNow));

        Assert.Equal(2, settings.TotalSessionCount);
        Assert.Equal(4500, settings.TotalTrackedSeconds);
        Assert.Equal("2222", settings.LastSessionPlaceId);

        var summary = SessionTrackerService.FormatSessionSummary(settings, "Crossroads");
        Assert.NotNull(summary);
        Assert.Contains("Crossroads (1 sa 3 dk)", summary);
        Assert.Contains("Toplam: 1 sa 15 dk (2 oturum)", summary);

        SessionTrackerService.ResetHistory(settings);
        Assert.Equal(0, settings.TotalSessionCount);
        Assert.Equal(0, settings.TotalTrackedSeconds);
        Assert.Null(SessionTrackerService.FormatSessionSummary(settings, "Crossroads"));
    }

    [Fact]
    public void SessionTracker_FormatsClockAndShortDurations()
    {
        Assert.Equal("01:05:09", SessionTrackerService.FormatElapsedClock(new TimeSpan(1, 5, 9)));
        Assert.Equal("45 sn", SessionTrackerService.FormatDurationShort(45));
        Assert.Equal("12 dk", SessionTrackerService.FormatDurationShort(720));
        Assert.Equal("2 sa", SessionTrackerService.FormatDurationShort(7200));
    }

    [Fact]
    public void FastFlagProfiles_ResolvePerGameAndFallBackWhenMappingIsMissing()
    {
        var settings = new PieStrap.Models.AppSettings
        {
            ActiveFastFlagProfile = "Genel",
            FastFlagProfiles = new()
            {
                ["Genel"] = new() { ["FFlagDebugGraphicsPreferD3D11"] = true },
                ["Akıcı"] = new() { ["FFlagDebugGraphicsPreferD3D11"] = false },
            },
            GameFastFlagProfiles = new() { ["12345"] = "Akıcı" },
        };
        var service = new FastFlagService();

        Assert.Equal("Akıcı", service.ResolveProfileForGame(settings, "12345"));
        Assert.False((bool)service.BuildEffectiveFlags(settings,
            service.ResolveProfileForGame(settings, "12345"))["FFlagDebugGraphicsPreferD3D11"]);
        Assert.Equal("Genel", service.ResolveProfileForGame(settings, "67890"));
        Assert.Equal("Genel", service.ResolveProfileForGame(settings, "invalid"));
    }

    [Fact]
    public void SessionTracker_PeriodTotalsClipSessionsAtPeriodBoundary()
    {
        var monday = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc);
        var settings = new PieStrap.Models.AppSettings
        {
            GameSessions = new()
            {
                new PieStrap.Models.GameSessionRecord
                {
                    PlaceId = "1818",
                    StartedAtUtc = monday.AddDays(6).AddMinutes(-5),
                    EndedAtUtc = monday.AddDays(7).AddMinutes(5),
                    DurationSeconds = 600,
                },
            },
        };

        var totals = SessionTrackerService.GetPeriodTotals(settings, monday.AddDays(7), monday.AddDays(8));
        var game = Assert.Single(SessionTrackerService.GetGameTotals(settings, monday.AddDays(7), monday.AddDays(8)));
        Assert.Equal((300L, 1), totals);
        Assert.Equal("1818", game.PlaceId);
        Assert.Equal(300, game.Seconds);
    }

    [Fact]
    public void DiscordIpc_ValidatesClientIdAndFramesPayloadRoundTrip()
    {
        Assert.True(DiscordIpcCodec.IsValidClientId("123456789012345678"));
        Assert.False(DiscordIpcCodec.IsValidClientId("12345"));
        Assert.False(DiscordIpcCodec.IsValidClientId("12345678901234567a"));

        var json = DiscordIpcCodec.BuildSetActivityJson(42, "Crossroads", "Roblox'ta oynuyor", 1700000000L, "n1");
        var frame = DiscordIpcCodec.EncodeFrame(DiscordIpcCodec.OpFrame, json);

        Assert.True(DiscordIpcCodec.TryDecodeHeader(frame.AsSpan(0, 8), out var op, out var len));
        Assert.Equal(DiscordIpcCodec.OpFrame, op);
        Assert.Equal(frame.Length - 8, len);

        var decoded = System.Text.Encoding.UTF8.GetString(frame, 8, len);
        Assert.Contains("\"cmd\":\"SET_ACTIVITY\"", decoded);
        Assert.Contains("\"details\":\"Crossroads\"", decoded);

        var clearJson = DiscordIpcCodec.BuildSetActivityJson(42, null, null, null, "n2");
        Assert.Contains("\"activity\":null", clearJson);
    }

    [Fact]
    public void AppSettings_OptInDefaultsForDiscordAndSession()
    {
        var settings = new PieStrap.Models.AppSettings();
        Assert.False(settings.EnableDiscordRpc);
        Assert.False(settings.AllowMultipleInstances);
        Assert.True(settings.ShowLiveStatus);
        Assert.Empty(settings.FavoritePlaceIds);
    }

    [Fact]
    public void MultiInstanceService_AcquiresReleasesAndDetectsExistingOwner()
    {
        var mutexName = "PieStrap_Test_MultiInstance_" + Guid.NewGuid().ToString("N");
        using var primary = new PieStrap.Services.RobloxMultiInstanceService(mutexName);
        using var secondary = new PieStrap.Services.RobloxMultiInstanceService(mutexName);

        Assert.True(primary.SetEnabled(true));
        Assert.True(primary.IsEnabled);
        Assert.True(primary.IsMutexHeld);

        // Another service cannot acquire the same mutex while primary holds it.
        Assert.False(secondary.SetEnabled(true));
        Assert.False(secondary.IsMutexHeld);

        // Releasing primary allows secondary to acquire cleanly.
        Assert.True(primary.SetEnabled(false));
        Assert.False(primary.IsMutexHeld);
        Assert.True(secondary.SetEnabled(true));
        Assert.True(secondary.IsMutexHeld);
    }

    [Fact]
    public void FastFlagPresets_UseOnlyAllowlistedFlagsAndApplyToActiveProfile()
    {
        var service = new PieStrap.Services.FastFlagService();
        var settings = new PieStrap.Models.AppSettings
        {
            ActiveFastFlagProfile = "Perf",
            FastFlagProfiles = new() { ["Perf"] = new() },
            DisabledFastFlagProfiles = new() { ["Perf"] = new() { "DFIntDebugFRMQualityLevelOverride" } }
        };

        foreach (var preset in PieStrap.Services.FastFlagService.Presets)
            Assert.All(preset.Flags.Keys, key => Assert.Contains(key, PieStrap.Services.FastFlagService.AllowedFlags));

        Assert.True(service.ApplyPreset(settings, "Perf", "fps-max"));
        Assert.Equal(1L, settings.FastFlags["DFIntDebugFRMQualityLevelOverride"]);
        Assert.DoesNotContain("DFIntDebugFRMQualityLevelOverride", settings.DisabledFastFlagProfiles["Perf"]);
        Assert.False(service.ApplyPreset(settings, "Perf", "does-not-exist"));
    }

    [Fact]
    public void FastFlagsWrittenAsTextAreReadAsTheirRealType()
    {
        const string json = """{ "FFlagDebugSkyGray": "True", "DFFlagDebugPauseVoxelizer": "False", "DFIntDebugFRMQualityLevelOverride": "1", "FStringSomething": "12", "FIntOdd": "abc", "FFlagOdd": "1" }""";
        var service = new PieStrap.Services.FastFlagService();
        var imported = service.ParseProfileJson(json).Flags;
        var saved = service.Normalize(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(json)!); // eski sürümde içe aktarılmış profil
        foreach (var flags in new[] { imported, saved })
            Assert.Equal(new object[] { true, false, 1L, "12", "abc", "1" }, flags.Values);
    }

    [Theory]
    [InlineData("fps-max")]
    [InlineData("visual-quality")]
    [InlineData("roblox-defaults")]
    public void FastFlagPresets_DoNotMixWithTheOneTriedBefore(string first)
    {
        static Dictionary<string, string> Apply(params string[] presets)
        {
            var settings = new PieStrap.Models.AppSettings { ActiveFastFlagProfile = "Own" };
            settings.FastFlags = new() { ["DFIntCSGLevelOfDetailSwitchingDistance"] = 7L, ["FFlagMine"] = true, ["FIntOff"] = 3L };
            settings.FastFlagProfiles["Own"] = new(settings.FastFlags);
            settings.DisabledFastFlagProfiles["Own"] = new() { "FIntOff" };
            var service = new PieStrap.Services.FastFlagService();
            foreach (var preset in presets) Assert.True(service.ApplyPreset(settings, "Own", preset));
            Assert.Equal(presets[^1], service.AppliedPreset(settings, "Own")?.Id);
            return settings.FastFlags.OrderBy(f => f.Key, StringComparer.Ordinal).ToDictionary(f => f.Key,
                f => PieStrap.Services.FastFlagService.FormatValue(f.Value) + (settings.DisabledFastFlagProfiles["Own"].Contains(f.Key) ? " off" : ""));
        }
        Assert.Equal(Apply("balanced"), Apply(first, "balanced"));
    }

    [Fact]
    public void FastFlagPresets_ShowWhichIsAppliedAndGoBackToOwnSettings()
    {
        const string quality = "DFIntDebugFRMQualityLevelOverride", scale = "DFFlagDisableDPIScale";
        var service = new PieStrap.Services.FastFlagService();
        var settings = new PieStrap.Models.AppSettings
        {
            ActiveFastFlagProfile = "Own", FastFlags = new() { [quality] = 9L, [scale] = true },
            FastFlagProfiles = new() { ["Own"] = new() { [quality] = 9L, [scale] = true }, ["Other"] = new() },
            DisabledFastFlagProfiles = new() { ["Own"] = new() { scale } },
        };
        Assert.Null(service.AppliedPreset(settings, "Own"));
        Assert.False(service.UndoPreset(settings, "Own"));

        foreach (var preset in PieStrap.Services.FastFlagService.Presets)
        {
            Assert.True(service.ApplyPreset(settings, "Own", preset.Id));
            Assert.Equal(preset.Id, service.AppliedPreset(settings, "Own")?.Id);
        }
        Assert.Null(service.AppliedPreset(settings, "Other"));

        // Ayarlar kaydedilip yeniden okunsa ve profilin adı değişse de paketlerden önceki kendi ayarına dönülür.
        settings = System.Text.Json.JsonSerializer.Deserialize<PieStrap.Models.AppSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
        Assert.Equal("roblox-defaults", service.AppliedPreset(settings, "Own")?.Id);
        Assert.True(service.UndoPreset(settings, "Own"));
        Assert.Equal(9L, settings.FastFlags[quality]);
        Assert.Equal(2, settings.FastFlagProfiles["Own"].Count);
        Assert.Equal(new[] { scale }, settings.DisabledFastFlagProfiles["Own"]);
        Assert.False(service.UndoPreset(settings, "Own"));

        // Paketten sonra elle değiştirilen profil yeni "kendi ayarı" olur.
        service.ApplyPreset(settings, "Own", "balanced");
        settings.FastFlagProfiles["Own"][quality] = 12L;
        Assert.Null(service.AppliedPreset(settings, "Own"));
        service.ApplyPreset(settings, "Own", "fps-max");
        service.UndoPreset(settings, "Own");
        Assert.Equal(12L, settings.FastFlags[quality]);
    }

    [Fact]
    public void FastFlagCompareProfiles_DetectsAddedRemovedAndChangedFlags()
    {
        var service = new PieStrap.Services.FastFlagService();
        var settings = new PieStrap.Models.AppSettings
        {
            FastFlagProfiles = new()
            {
                ["Left"] = new()
                {
                    ["DFIntDebugFRMQualityLevelOverride"] = 1L,
                    ["FFlagDebugSkyGray"] = true,
                    ["FIntDebugForceMSAASamples"] = 0L,
                },
                ["Right"] = new()
                {
                    ["DFIntDebugFRMQualityLevelOverride"] = 10L,
                    ["FFlagDebugSkyGray"] = true,
                    ["DFFlagDisableDPIScale"] = true,
                }
            }
        };

        var diffs = service.CompareProfiles(settings, "Left", "Right");
        Assert.Equal(3, diffs.Count);
        Assert.Contains(diffs, d => d.Key == "DFFlagDisableDPIScale" && d.Kind == PieStrap.Services.FastFlagService.FastFlagDiffKind.Added);
        Assert.Contains(diffs, d => d.Key == "FIntDebugForceMSAASamples" && d.Kind == PieStrap.Services.FastFlagService.FastFlagDiffKind.Removed);
        Assert.Contains(diffs, d => d.Key == "DFIntDebugFRMQualityLevelOverride" && d.Kind == PieStrap.Services.FastFlagService.FastFlagDiffKind.Changed);
    }

    [Fact]
    public void SessionTracker_GetDailySeriesAggregatesPlaytimeAndWeightedFps()
    {
        var nowLocal = new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Local);
        var todayEndUtc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Local), TimeZoneInfo.Local);
        var yesterdayEndUtc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 12, 24, 18, 0, 0, DateTimeKind.Local), TimeZoneInfo.Local);

        var settings = new PieStrap.Models.AppSettings
        {
            GameSessions = new()
            {
                new PieStrap.Models.GameSessionRecord
                {
                    PlaceId = "12345",
                    StartedAtUtc = todayEndUtc.AddMinutes(-30),
                    EndedAtUtc = todayEndUtc,
                    DurationSeconds = 1800,
                    FpsTotal = 12000,
                    FpsSampleCount = 100
                },
                new PieStrap.Models.GameSessionRecord
                {
                    PlaceId = "12345",
                    StartedAtUtc = yesterdayEndUtc.AddMinutes(-10),
                    EndedAtUtc = yesterdayEndUtc,
                    DurationSeconds = 600,
                    FpsTotal = 3000,
                    FpsSampleCount = 50
                }
            }
        };

        var series = PieStrap.Services.SessionTrackerService.GetDailySeries(settings, days: 7, nowLocal: nowLocal);
        Assert.Equal(7, series.Count);
        Assert.Equal(600, series[5].Seconds);
        Assert.Equal(60.0, series[5].AverageFps);
        Assert.Equal(1800, series[6].Seconds);
        Assert.Equal(120.0, series[6].AverageFps);
    }

    [Fact]
    public void UiLocalization_ResourceFileHasCompleteEntriesAndCoversAllCodeKeyLookups()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PieStrap.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        var srcDir = Path.Combine(dir!.FullName, "src", "PieStrap");
        var jsonPath = Path.Combine(srcDir, "Assets", "ui.en.json");
        Assert.True(File.Exists(jsonPath));

        var entries = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, PieStrap.Services.UiLocalization.LocalizedText>>(
            File.ReadAllText(jsonPath),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(entries);
        Assert.NotEmpty(entries!);

        foreach (var (key, value) in entries!)
        {
            Assert.False(string.IsNullOrWhiteSpace(value.Tr), $"Missing TR text for {key}");
            Assert.False(string.IsNullOrWhiteSpace(value.En), $"Missing EN text for {key}");
        }

        var keyRegex = new System.Text.RegularExpressions.Regex(
            @"(?:TranslateKey|FormatKey|SetStatusKey)\(\s*""([^""]+)""",
            System.Text.RegularExpressions.RegexOptions.Compiled);
        foreach (var csFile in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(csFile);
            foreach (System.Text.RegularExpressions.Match match in keyRegex.Matches(text))
            {
                var key = match.Groups[1].Value;
                Assert.True(entries.ContainsKey(key), $"Missing ui.en.json key '{key}' referenced in {Path.GetFileName(csFile)}");
            }
        }
    }

    /// <summary>Çevirisi unutulan Türkçe metin İngilizce arayüzde görünmesin.</summary>
    [Fact]
    public void UiLocalization_EveryTurkishTextShownHasAnEnglishTranslation()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PieStrap.sln"))) dir = dir.Parent;
        var srcDir = Path.Combine(dir!.FullName, "src", "PieStrap");
        var known = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, PieStrap.Services.UiLocalization.LocalizedText>>(
            File.ReadAllText(Path.Combine(srcDir, "Assets", "ui.en.json")),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Values.SelectMany(v => new[] { v.Tr, v.En }).ToHashSet();
        var turkish = new System.Text.RegularExpressions.Regex("[çğıöşüÇĞİÖŞÜ]");
        var missing = new List<string>();

        // Yalnızca günlüğe yazılanlar ve arama sözcükleri çeviri istemez. Bu dosyalardaki hatalar kullanıcıya olduğu gibi gösterilir.
        string[] shownErrors = ["RobloxLauncher.cs", "RobloxVersionService.cs", "AuthenticodeVerifier.cs", "MainWindow.xaml.cs"];
        var logOnly = new System.Text.RegularExpressions.Regex(@"^\s*//|AppLog\.Write|ShowError\(|^\s*Remove\(|new\(null, ""|new\(Page");
        var literal = new System.Text.RegularExpressions.Regex(@"""((?:[^""\\]|\\.)*)""");
        foreach (var file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && !f.EndsWith("SettingsService.cs")))
        foreach (var line in File.ReadLines(file))
        {
            if (logOnly.IsMatch(line) || line.Contains("throw new") && !shownErrors.Contains(Path.GetFileName(file))) continue;
            foreach (System.Text.RegularExpressions.Match match in literal.Matches(line))
            {
                var text = match.Groups[1].Value.Replace("\\n", "\n").Replace("\\\"", "\"");
                if (turkish.IsMatch(text) && !known.Contains(text)) missing.Add($"{Path.GetFileName(file)}: {text}");
            }
        }

        var attribute = new System.Text.RegularExpressions.Regex(@"(?<!Tag)=""([^""{]*)""");
        foreach (var file in Directory.EnumerateFiles(srcDir, "*.xaml", SearchOption.AllDirectories))
            missing.AddRange(attribute.Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value)
                .Where(t => t != "Türkçe" && turkish.IsMatch(t)).Select(t => $"{Path.GetFileName(file)}: {t}"));

        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void AppSingleInstance_SignalsPrimaryAndBlocksSecondaryUntilDisposed()
    {
        var scope = Guid.NewGuid().ToString("N");
        using var activated = new ManualResetEventSlim(false);
        using var primary = new PieStrap.Services.AppSingleInstanceService(scope);
        using var secondary = new PieStrap.Services.AppSingleInstanceService(scope);

        Assert.True(primary.TryAcquireOrSignalExisting(() => activated.Set()));
        Assert.True(primary.IsPrimaryInstance);

        Assert.False(secondary.TryAcquireOrSignalExisting(() => { }));
        Assert.False(secondary.IsPrimaryInstance);
        Assert.True(activated.Wait(TimeSpan.FromSeconds(3)));

        primary.Dispose();
        using var replacement = new PieStrap.Services.AppSingleInstanceService(scope);
        Assert.True(replacement.TryAcquireOrSignalExisting(() => { }));
    }

    [Fact]
    public void AppUpdateService_ParsesSha256AndVerifiesDownloadedSetup()
    {
        var payload = Encoding.UTF8.GetBytes("fake-installer-binary-content");
        var expectedHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();
        var checksums = $"{expectedHash}  PieStrap-Setup.exe\n";

        Assert.Equal(expectedHash, PieStrap.Services.AppUpdateService.ParseSha256ForFile(checksums, "PieStrap-Setup.exe"));
        Assert.Null(PieStrap.Services.AppUpdateService.ParseSha256ForFile("invalid-line", "PieStrap-Setup.exe"));
    }

    [Fact]
    public async Task PortableUpdate_ReplacesTheAppOnceItCloses()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "PieStrapUpdateTest_" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string source = Path.Combine(dir, "download.exe"), target = Path.Combine(dir, "PieStrap.exe");
            File.WriteAllText(source, "new");
            File.WriteAllText(target, "old");
            Assert.True(PieStrap.Services.PortableUpdate.CanReplace(target));

            var running = File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read);
            await Assert.ThrowsAnyAsync<Exception>(() => PieStrap.Services.PortableUpdate.ReplaceAsync(source, target, TimeSpan.FromMilliseconds(200)));
            Assert.Equal((2, 3L), (Directory.GetFiles(dir).Length, running.Length)); // eski sürüm yerinde, yarım dosya yok

            var replacing = PieStrap.Services.PortableUpdate.ReplaceAsync(source, target, TimeSpan.FromSeconds(10));
            await Task.Delay(300);
            Assert.False(replacing.IsCompleted);
            running.Dispose();
            await replacing;
            Assert.Equal("new", File.ReadAllText(target));

            File.WriteAllText(Path.Combine(dir, "PieStrap.dll"), ""); // kurulu kopya
            Assert.False(PieStrap.Services.PortableUpdate.CanReplace(target));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task AppUpdateService_DownloadsAndVerifiesSetupAndRejectsCorruptedHash()
    {
        var payload = Encoding.UTF8.GetBytes("verified-setup-bytes");
        var goodHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();
        var badHash = new string('0', 64);

        var tempDir = Path.Combine(Path.GetTempPath(), "PieStrapUpdateTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var setupUri = new Uri("https://github.com/pielus0/PieStrap/releases/download/v0.4.0/PieStrap-Setup.exe");
            var sumUri = new Uri("https://github.com/pielus0/PieStrap/releases/download/v0.4.0/SHA256SUMS.txt");
            var releaseUri = new Uri("https://github.com/pielus0/PieStrap/releases/tag/v0.4.0");

            var goodHandler = new RouteHttpMessageHandler(new Dictionary<string, byte[]>
            {
                [sumUri.AbsoluteUri] = Encoding.UTF8.GetBytes($"{goodHash}  PieStrap-Setup.exe"),
                [setupUri.AbsoluteUri] = payload
            });
            var service = new PieStrap.Services.AppUpdateService(new HttpClient(goodHandler));
            var update = new PieStrap.Services.AppUpdate("v0.4.0", releaseUri, setupUri, sumUri);
            var downloaded = await service.DownloadVerifiedAsync(update, tempDir);
            Assert.True(File.Exists(downloaded));
            Assert.Equal(payload, await File.ReadAllBytesAsync(downloaded));

            var portableUri = new Uri("https://github.com/pielus0/PieStrap/releases/download/v0.4.0/PieStrap.exe");
            var app = Encoding.UTF8.GetBytes("portable-app-bytes");
            var bothHandler = new RouteHttpMessageHandler(new Dictionary<string, byte[]>
            {
                [sumUri.AbsoluteUri] = Encoding.UTF8.GetBytes($"{goodHash}  PieStrap-Setup.exe\r\n{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(app))}  PieStrap.exe"),
                [portableUri.AbsoluteUri] = app
            });
            var portable = await new PieStrap.Services.AppUpdateService(new HttpClient(bothHandler))
                .DownloadVerifiedAsync(update with { PortableAssetUri = portableUri }, tempDir, portable: true);
            Assert.Equal(("PieStrap-Portable-v0.4.0.exe", "portable-app-bytes"), (Path.GetFileName(portable), await File.ReadAllTextAsync(portable)));

            var badHandler = new RouteHttpMessageHandler(new Dictionary<string, byte[]>
            {
                [sumUri.AbsoluteUri] = Encoding.UTF8.GetBytes($"{badHash}  PieStrap-Setup.exe"),
                [setupUri.AbsoluteUri] = payload
            });
            var badService = new PieStrap.Services.AppUpdateService(new HttpClient(badHandler));
            await Assert.ThrowsAsync<InvalidDataException>(() => badService.DownloadVerifiedAsync(update, tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    private sealed class RouteHttpMessageHandler(IReadOnlyDictionary<string, byte[]> routes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
            if (!routes.TryGetValue(url, out var body))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(body)
            });
        }
    }

    [Fact]
    public void ModService_BlocksUnsafePathsAndAppliesAndRestoresContentOverrides()
    {
        Assert.True(PieStrap.Services.ModService.IsAllowedContentRelativePath(@"content\sounds\ouch.ogg"));
        Assert.False(PieStrap.Services.ModService.IsAllowedContentRelativePath(@"RobloxPlayerBeta.exe"));
        Assert.False(PieStrap.Services.ModService.IsAllowedContentRelativePath(@"content\..\..\evil.png"));
        Assert.False(PieStrap.Services.ModService.IsAllowedContentRelativePath(@"content\payload.dll"));

        var tempRoot = Path.Combine(Path.GetTempPath(), "PieStrapModTest_" + Guid.NewGuid().ToString("N"));
        var modsRoot = Path.Combine(tempRoot, "Mods");
        var versionDir = Path.Combine(tempRoot, "Version");
        try
        {
            var originalSound = Path.Combine(versionDir, "content", "sounds", "ouch.ogg");
            Directory.CreateDirectory(Path.GetDirectoryName(originalSound)!);
            File.WriteAllText(originalSound, "original-ouch");

            var customSound = Path.Combine(tempRoot, "custom-oof.ogg");
            File.WriteAllText(customSound, "custom-oof");

            var packDir = Path.Combine(modsRoot, "NeonPack", "content", "textures");
            Directory.CreateDirectory(packDir);
            File.WriteAllText(Path.Combine(packDir, "ui.png"), "neon-ui");
            // Unsafe .dll inside pack must be ignored.
            File.WriteAllText(Path.Combine(packDir, "ignored.dll"), "nope");

            var service = new PieStrap.Services.ModService(modsRoot);
            var settings = new PieStrap.Models.AppSettings
            {
                EnableCustomDeathSound = true,
                CustomDeathSoundPath = customSound,
                EnabledModPacks = new() { "NeonPack" }
            };

            var packs = service.ListModPacks(settings);
            Assert.Single(packs);
            Assert.Equal("NeonPack", packs[0].Name);
            Assert.Equal(1, packs[0].FileCount);
            Assert.True(packs[0].Enabled);

            var appliedCount = service.ApplyMods(versionDir, settings);
            Assert.Equal(3, appliedCount);
            Assert.Equal("custom-oof", File.ReadAllText(originalSound));
            Assert.Equal("custom-oof", File.ReadAllText(Path.Combine(versionDir, "content", "sounds", "oof.ogg")));
            Assert.Equal("neon-ui", File.ReadAllText(Path.Combine(versionDir, "content", "textures", "ui.png")));
            Assert.False(File.Exists(Path.Combine(versionDir, "content", "textures", "ignored.dll")));

            // Disable mods and re-apply -> original file restored, added pack file removed.
            settings.EnableCustomDeathSound = false;
            settings.EnabledModPacks.Clear();
            Assert.Equal(0, service.ApplyMods(versionDir, settings));
            Assert.Equal("original-ouch", File.ReadAllText(originalSound));
            Assert.False(File.Exists(Path.Combine(versionDir, "content", "textures", "ui.png")));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    private sealed class StaticHttpMessageHandler(string responseJson) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public string? AcceptHeader { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            AcceptHeader = request.Headers.Accept.FirstOrDefault()?.MediaType;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json"),
            });
        }
    }

    private static PieStrap.Models.GameSessionRecord FpsSession(string? signature, int fps, int samples, string place = "1818") =>
        new() { PlaceId = place, FpsTotal = (long)fps * samples, FpsSampleCount = samples, FlagSignature = signature };

    private static PieStrap.Models.AppSettings TwoProfiles() => new()
    {
        ActiveFastFlagProfile = "Genel",
        FastFlagProfiles = new()
        {
            ["Genel"] = new() { ["FIntDebugForceMSAASamples"] = 4 },
            ["Akıcı"] = new() { ["FIntDebugForceMSAASamples"] = 1 },
        },
    };

    [Fact]
    public void ProfileFps_PicksFastestAndIgnoresOtherGamesAndOldSettings()
    {
        var settings = TwoProfiles();
        var general = ProfileFpsService.Signature(settings.FastFlagProfiles["Genel"]);
        var smooth = ProfileFpsService.Signature(settings.FastFlagProfiles["Akıcı"]);
        settings.GameSessions = new()
        {
            FpsSession(general, 100, 60), FpsSession(smooth, 140, 40), FpsSession(smooth, 110, 20),
            FpsSession(general, 900, 60, "2222"), FpsSession(null, 900, 60), FpsSession("ESKI", 900, 60),
        };

        var results = ProfileFpsService.Compare(settings, "1818");

        Assert.Equal("Akıcı", results[0].Names[0]);
        Assert.Equal(130, results[0].AverageFps);
        Assert.Equal(2, results[0].Sessions);
        Assert.True(results[0].IsBest);
        Assert.True(results[1].IsCurrent);
        Assert.Equal(100, results[1].AverageFps);

        settings.FastFlagProfiles["Akıcı"]["FIntDebugForceMSAASamples"] = 2;
        var edited = ProfileFpsService.Compare(settings, "1818").Single(r => r.Names[0] == "Akıcı");
        Assert.Null(edited.AverageFps);
        Assert.Equal(0, edited.MeasuredSeconds);
    }

    [Theory]
    [InlineData(104, 60, false)] // fark gürültü kadar
    [InlineData(105, 60, true)]
    [InlineData(200, 59, false)] // 5 dakikadan az ölçüm
    public void ProfileFps_NeedsClearLeadAndEnoughData(int fps, int samples, bool best)
    {
        var settings = TwoProfiles();
        settings.GameSessions = new()
        {
            FpsSession(ProfileFpsService.Signature(settings.FastFlagProfiles["Genel"]), 100, 60),
            FpsSession(ProfileFpsService.Signature(settings.FastFlagProfiles["Akıcı"]), fps, samples),
        };
        Assert.Equal(best, ProfileFpsService.Compare(settings, "1818").Any(r => r.IsBest));
    }

    [Fact]
    public void ProfileFps_AddsLiveSessionOnlyToTheProfileAndGameBeingPlayed()
    {
        var settings = TwoProfiles();
        var smooth = ProfileFpsService.Signature(settings.FastFlagProfiles["Akıcı"]);
        settings.GameSessions = new() { FpsSession(smooth, 100, 30) };
        var live = FpsSession(smooth, 140, 30);

        var results = ProfileFpsService.Compare(settings, "1818", live);
        Assert.Equal("Akıcı", results[0].Names[0]);
        Assert.True(results[0].IsLive);
        Assert.Equal(120, results[0].AverageFps);
        Assert.False(results[1].IsLive);
        Assert.Single(settings.GameSessions);

        Assert.DoesNotContain(ProfileFpsService.Compare(settings, "2222", live), r => r.IsLive);
        Assert.True(ProfileFpsService.Compare(settings, "1818", FpsSession(smooth, 0, 0))[0].IsLive);
    }

    private static PieStrap.Models.ServerPingRecord Ping(string country, int ms, int spread = 1) => new() { Country = country, Ms = ms, SpreadMs = spread };

    [Fact]
    public void ServerPing_ComparesCountriesAndSuggestsRegion()
    {
        var settings = new PieStrap.Models.AppSettings
        {
            ServerPings = new() { Ping("FR", 76), Ping("FR", 78), Ping("DE", 63, 30), Ping("US", 150) },
        };

        var results = ServerPingService.Compare(settings, Ping("FR", 77));
        Assert.Equal(new[] { "DE", "FR", "US" }, results.Select(r => r.Country));
        Assert.True(results[0].IsBest);
        Assert.True(results[0].Unstable);
        Assert.Equal((77d, 3, true, false), (results[1].Ms, results[1].Servers, results[1].IsLive, results[1].Unstable));
        Assert.Equal(4, settings.ServerPings.Count);
        Assert.Equal("europe", ServerPingService.SuggestRegion(results));
        Assert.Null(ServerPingService.SuggestRegion(results.Take(2).ToList())); // tek bölge ölçülmüş

        settings.ServerPings = new() { Ping("DE", 63), Ping("GB", 66) };
        Assert.DoesNotContain(ServerPingService.Compare(settings), r => r.IsBest); // fark ölçüm payı içinde
    }

    [Fact]
    public void ServerPing_SummarizesOnlyEnoughSamplesFromKnownCountry()
    {
        var samples = Enumerable.Repeat(60, 8).Concat(Enumerable.Repeat(90, 4)).ToList();
        var record = ServerPingService.Summarize(samples, "DE", DateTime.UtcNow)!;
        Assert.Equal((60, 30), (record.Ms, record.SpreadMs));
        var spikes = Enumerable.Repeat(63, 13).Concat(new[] { 71, 84, 85 }).ToList(); // yönlendiricinin tek tük geç cevabı
        Assert.Equal(0, ServerPingService.Summarize(spikes, "DE", DateTime.UtcNow)!.SpreadMs);
        Assert.Null(ServerPingService.Summarize(samples.Take(11).ToList(), "DE", DateTime.UtcNow));
        Assert.Null(ServerPingService.Summarize(samples, null, DateTime.UtcNow));

        var settings = new PieStrap.Models.AppSettings();
        for (var i = 0; i < 205; i++) ServerPingService.Add(settings, Ping("DE", i));
        Assert.Equal((200, 5), (settings.ServerPings.Count, settings.ServerPings[0].Ms));
        SessionTrackerService.ResetHistory(settings);
        Assert.Empty(settings.ServerPings);
    }

    [Theory]
    [InlineData(150, 12, 70)]
    [InlineData(150, 11, null)] // bir dakikadan az
    [InlineData(105, 12, null)] // 40 ms'den az fark
    public void ServerPing_WarnsOnlyFarAboveUsual(int current, int samples, int? usual)
    {
        var settings = new PieStrap.Models.AppSettings { ServerPings = new() { Ping("DE", 65), Ping("FR", 70), Ping("GB", 75) } };
        Assert.Equal(usual, ServerPingService.FindUsualPingIfBad(settings, Enumerable.Repeat(current, samples).ToList()));
        settings.ServerPings.RemoveAt(0);
        Assert.Null(ServerPingService.FindUsualPingIfBad(settings, Enumerable.Repeat(500, 20).ToList()));
    }

    [Theory]
    [InlineData("Frankfurt am Main, Hesse, DE", "Almanya")]
    [InlineData("FR", "Fransa")]
    [InlineData("Paris", null)]
    public void CountryName_IsLocalized(string location, string? expected) =>
        Assert.Equal(expected, ServerRegionService.GetCountryName(location));

    [Fact]
    public void RoutePing_TriesFarthestPublicHopsFirstAndSkipsDistantOnes()
    {
        Assert.Equal(new[] { 13, 12 }, RoutePingService.PickHops(new[]
        {
            (2, "10.0.0.1"), (9, "62.115.38.34"), (12, "62.115.140.105"), (12, "62.115.140.105"),
            (13, "62.115.140.101"), (15, "192.168.1.1"),
        }));
        Assert.Empty(RoutePingService.PickHops(new[] { (1, "192.168.1.1") }));
    }

    [Fact]
    public void ProfileFps_FindsGameProfileThatWasNotApplied()
    {
        var settings = TwoProfiles();
        var general = ProfileFpsService.Signature(settings.FastFlagProfiles["Genel"]);
        var smooth = ProfileFpsService.Signature(settings.FastFlagProfiles["Akıcı"]);
        Assert.Null(ProfileFpsService.FindUnappliedProfile(settings, "1818", smooth)); // oyuna özel seçim yok

        settings.GameFastFlagProfiles["1818"] = "Akıcı";
        Assert.Equal("Akıcı", ProfileFpsService.FindUnappliedProfile(settings, "1818", general));
        Assert.Null(ProfileFpsService.FindUnappliedProfile(settings, "1818", smooth));
        Assert.Null(ProfileFpsService.FindUnappliedProfile(settings, "2222", general));
        Assert.Null(ProfileFpsService.FindUnappliedProfile(settings, "1818", null));
        Assert.Null(ProfileFpsService.FindUnappliedProfile(settings, null, general));
        settings.ApplyFastFlagsOnLaunch = false;
        Assert.Null(ProfileFpsService.FindUnappliedProfile(settings, "1818", general));
    }

    [Fact]
    public void ProfileFps_ReadsSignatureOfFlagsActuallyApplied()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "piestrap-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var exe = Path.Combine(root, "RobloxPlayerBeta.exe");
            var flags = new Dictionary<string, object> { ["FIntDebugForceMSAASamples"] = 4, ["FFlagDebugSkyGray"] = true, ["Izinsiz"] = 1 };
            Assert.Equal(ProfileFpsService.Signature(new Dictionary<string, object>()), ProfileFpsService.ReadAppliedSignature(exe));

            new FastFlagService().ApplyFlags(exe, flags);
            Assert.Equal(ProfileFpsService.Signature(flags), ProfileFpsService.ReadAppliedSignature(exe));

            File.WriteAllText(Path.Combine(root, "ClientSettings", "ClientAppSettings.json"), "{}");
            Assert.Null(ProfileFpsService.ReadAppliedSignature(exe));
            Assert.Null(ProfileFpsService.ReadAppliedSignature(null));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Connection_ReadsToolStates()
    {
        Assert.Equal(ToolState.NotInstalled, GoodbyeDpiService.ParseQuery(1060, ""));
        Assert.Equal(ToolState.Running, GoodbyeDpiService.ParseQuery(0, "        DURUM              : 4  RUNNING"));
        Assert.Equal(ToolState.Stopped, GoodbyeDpiService.ParseQuery(0, "        STATE              : 1  STOPPED"));
        Assert.Equal(ToolState.Unknown, GoodbyeDpiService.ParseQuery(-1, ""));

        Assert.Equal(ToolState.Running, WarpService.ParseStatus(0, "Status update: Connected\nNetwork: healthy"));
        Assert.Equal(ToolState.Stopped, WarpService.ParseStatus(0, "Status update: Disconnected"));
        Assert.Equal(ToolState.Stopped, WarpService.ParseStatus(0, "Status update: Connecting"));
        Assert.Equal(ToolState.Unknown, WarpService.ParseStatus(1, "Unable to connect to the CloudflareWARP daemon"));
        Assert.Equal(ToolState.Unknown, WarpService.ParseStatus(0, ""));

        Assert.Equal(ToolState.NotInstalled, ZapretService.Combine(new[] { ToolState.NotInstalled, ToolState.NotInstalled }));
        Assert.Equal(ToolState.Stopped, ZapretService.Combine(new[] { ToolState.NotInstalled, ToolState.Stopped }));
        Assert.Equal(ToolState.Running, ZapretService.Combine(new[] { ToolState.Stopped, ToolState.Running }));
    }

    [Fact]
    public void Connection_RecognizesOnlyItsOwnGoodbyeDpi()
    {
        var ours = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PieStrap-GoodbyeDPI");
        const string dns = " --dns-addr 77.88.8.8 --dns-port 1253 --dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253";
        // 0.5.x sürümlerinin kurduğu servisler de tanınmalı.
        Assert.Equal(0, GoodbyeDpiService.FindPreset($"\"{ours}\\goodbyedpi-0.2.3rc3-2\\x86_64\\goodbyedpi.exe\" -9{dns}"));
        Assert.Equal(1, GoodbyeDpiService.FindPreset($"\"{ours}\\goodbyedpi-0.2.3rc3-2\\x86_64\\goodbyedpi.exe\" -5 --set-ttl 5{dns}"));
        Assert.Equal(-1, GoodbyeDpiService.FindPreset("\"C:\\x\\goodbyedpi.exe\" -1"));
        Assert.Equal(-1, GoodbyeDpiService.FindPreset(null));

        Assert.True(GoodbyeDpiService.IsOurPath($"\"{ours}\\a\\goodbyedpi.exe\" -9"));
        Assert.False(GoodbyeDpiService.IsOurPath("\"C:\\Users\\me\\goodbyedpi.exe\" -9"));
        Assert.False(GoodbyeDpiService.IsOurPath($"\"{ours}-other\\goodbyedpi.exe\" -9"));
        Assert.False(GoodbyeDpiService.IsOurPath(null));
        Assert.Equal("Start-Service GoodbyeDPI", GoodbyeDpiService.StartScript(null));
        Assert.Contains("throw 'foreign'", GoodbyeDpiService.StartScript(2));
    }

    [Theory]
    [InlineData("Classic")]
    [InlineData("Soft")]
    [InlineData("Terminal")]
    [InlineData("Dock")]
    [InlineData("Glass")]
    [InlineData("Karasu")]
    [InlineData("Torii")]
    [InlineData("Sakura")]
    [InlineData("New Year")]
    [InlineData("Puzzle")]
    public void Theme_BuiltInDesignsHaveNoProblems(string id)
    {
        var (design, problems) = ThemeService.Load(id);
        Assert.Empty(problems);
        Assert.Equal(id, design!.Name);
    }

    [Fact]
    public void Theme_SkipsBadValuesAndReportsTheirLines()
    {
        const string json = """
            {
              // comment
              "spacing": 9,
              "card": { "radius": 20, "border": "x" },
              "window": { "image": "..\\secret.png" },
              "colors": { "accent": "#12AB34", "text": "red" },
              "extra": { "a": { "b": 1 } },
              "button": { "radius": [1, 2] },
              "font": "No Such Font 123",
              "menu": { "position": "middle", "labels": 1, "floating": true },
              "window": { "scene": "torii", "dim": 0.1 },
            }
            """;
        var (design, problems) = ThemeService.Parse(Encoding.UTF8.GetBytes(json));
        Assert.Equal(20, design!.CardRadius);
        Assert.Equal(1, design.Spacing);
        Assert.Equal("", design.Image);
        Assert.Equal("Segoe UI", design.Font);
        Assert.Equal(("left", true, true, "torii"), (design.MenuPosition, design.MenuLabels, design.MenuFloating, design.Scene));
        Assert.Equal(0x12, design.Colors["AccentBrush"].R);
        Assert.Equal(
            new[]
            {
                (ThemeProblemKind.OutOfRange, 3, "spacing"), (ThemeProblemKind.WrongValue, 4, "card.border"),
                (ThemeProblemKind.WrongValue, 5, "window.image"), (ThemeProblemKind.WrongValue, 6, "colors.text"),
                (ThemeProblemKind.UnknownSetting, 7, "extra"), (ThemeProblemKind.WrongValue, 8, "button.radius"),
                (ThemeProblemKind.FontMissing, 9, "font"),
                (ThemeProblemKind.OutOfRange, 10, "menu.position"), (ThemeProblemKind.WrongValue, 10, "menu.labels"),
            },
            problems.Select(p => (p.Kind, p.Line, p.Setting)));
    }

    [Theory]
    [InlineData("{\n \"spacing\": 1\n \"font\": \"Arial\"\n}", 3)]
    [InlineData("", 1)]
    [InlineData("{", 1)]
    public void Theme_RejectsBrokenFile(string json, int line)
    {
        var (design, problems) = ThemeService.Parse(Encoding.UTF8.GetBytes(json));
        Assert.Null(design);
        Assert.Equal(new ThemeProblem(ThemeProblemKind.Syntax, line), Assert.Single(problems));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("5")]
    [InlineData("null")]
    public void Theme_SurvivesUnexpectedRoot(string json) =>
        Assert.NotEmpty(ThemeService.Parse(Encoding.UTF8.GetBytes(json)).Problems);

    [Fact]
    public void Theme_CopiesDesignWithItsPicture()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "piestrap-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var first = ThemeService.Copy("Soft", root);
            Assert.Equal("user:My Soft", first);
            Assert.Equal("user:My Soft 2", ThemeService.Copy("Soft", root));
            var (design, problems) = ThemeService.Load(first, root);
            Assert.Empty(problems);
            Assert.Equal("My Soft", design!.Name);
            Assert.Equal(22, design.CardRadius);

            var file = ThemeService.UserFile(first, root)!;
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"image\": \"\"", "\"image\": \"a.png\""));
            Assert.Equal(new[] { "window.image", "launch.image" }, ThemeService.Load(first, root).Problems.Where(p => p.Kind == ThemeProblemKind.ImageMissing).Select(p => p.Setting));
            File.WriteAllBytes(Path.Combine(root, "My Soft", "a.png"), [1]);
            Assert.Empty(ThemeService.Load(first, root).Problems);
            var copy = ThemeService.Copy(first, root);
            Assert.True(File.Exists(Path.Combine(ThemeService.UserFolder(copy, root)!, "a.png")));
            Assert.Equal(13, ThemeService.List(root).Count);

            Assert.Null(ThemeService.UserFolder("user:..", root));
            Assert.Null(ThemeService.UserFolder("user:a\\b", root));
            Assert.Null(ThemeService.Load("user:missing", root).Design);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Theme_SetWallpaperKeepsTheRestOfTheFile()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "piestrap-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var id = ThemeService.Copy("Karasu", root);
            var file = ThemeService.UserFile(id, root)!;
            var before = File.ReadAllText(file);
            var source = Path.Combine(root, "gece manzarası.mp4");
            File.WriteAllBytes(source, [1, 2, 3]);

            ThemeService.SetWallpaper(id, source, root);
            var (design, problems) = ThemeService.Load(id, root);
            Assert.Empty(problems);
            Assert.Equal("gece manzarası.mp4", design!.Image);
            Assert.Equal("karasu", design.Scene);
            File.WriteAllBytes(source, [4]);
            ThemeService.SetWallpaper(id, source, root); // aynı adlı eski dosyanın üstüne yazılmaz
            Assert.Equal("gece manzarası 2.mp4", ThemeService.Load(id, root).Design!.Image);

            ThemeService.SetWallpaper(id, null, root);
            Assert.Equal(before, File.ReadAllText(file));
            Assert.Throws<IOException>(() => ThemeService.SetWallpaper("Karasu", source, root));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Theory]
    [InlineData("{}", "{\n  \"window\": { \"image\": \"a\" }}")]
    [InlineData("{ \"name\": \"x\" }", "{\n  \"window\": { \"image\": \"a\" }, \"name\": \"x\" }")]
    [InlineData("{ \"window\": {} }", "{ \"window\": { \"image\": \"a\"} }")]
    [InlineData("{ \"window\": { \"dim\": 1 } }", "{ \"window\": { \"image\": \"a\", \"dim\": 1 } }")]
    [InlineData("{ \"card\": { \"image\": 1 }, \"window\": { /* ö */ \"image\": 5, } }", "{ \"card\": { \"image\": 1 }, \"window\": { /* ö */ \"image\": \"a\", } }")]
    public void Theme_WithTextReplacesOrAddsOneValue(string json, string expected)
    {
        var result = ThemeService.WithText(Encoding.UTF8.GetBytes(json), "window", "image", "a");
        Assert.Equal(expected, Encoding.UTF8.GetString(result));
        Assert.Equal("a", ThemeService.Parse(result).Design!.Image);
    }

    [Theory]
    [InlineData("{}", "{\n  \"spacing\": 1.2}")]
    [InlineData("{ \"card\": { \"spacing\": 3 } }", "{\n  \"spacing\": 1.2, \"card\": { \"spacing\": 3 } }")]
    [InlineData("{ \"card\": { \"spacing\": 3 }, // ö\n \"spacing\": 1 }", "{ \"card\": { \"spacing\": 3 }, // ö\n \"spacing\": 1.2 }")]
    public void Theme_WithValueChangesOnlyTheTopLevelSetting(string json, string expected) =>
        Assert.Equal(expected, Encoding.UTF8.GetString(ThemeService.WithValue(Encoding.UTF8.GetBytes(json), null, "spacing", "1.2")));

    [Fact]
    public void Theme_EditorKeepsEveryBuiltInDesignValid()
    {
        var root = Path.Combine(Path.GetTempPath(), "piestrap-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var entry in ThemeService.List(root).Where(t => t.BuiltIn).ToList())
            {
                var json = File.ReadAllBytes(ThemeService.UserFile(ThemeService.Copy(entry.Id, root), root)!);
                foreach (var name in new[] { "accent", "background", "card", "button", "text" })
                    foreach (var (color, value) in ThemeService.WithRelatedColors(name, System.Windows.Media.Colors.Teal, _ => System.Windows.Media.Colors.White))
                        json = ThemeService.WithValue(json, "colors", color, $"\"#{value.R:X2}{value.G:X2}{value.B:X2}\"");
                json = ThemeService.WithValue(json, "menu", "labels", "false");
                var (design, problems) = ThemeService.Parse(json);
                Assert.Empty(problems);
                Assert.Equal(System.Windows.Media.Colors.Teal, design!.Colors["CardBrush"]);
                Assert.Equal(12, design.Colors.Count);
                Assert.False(design.MenuLabels);
                Assert.Contains("// radius: 0 (sharp)", Encoding.UTF8.GetString(json));
                Assert.Empty(ThemeService.Parse(ThemeService.WithValue(json, null, "colors", "{}")).Design!.Colors);
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("#7565FF")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#13A08C")]
    [InlineData("#F39ABF")]
    public void ColorPicker_KeepsTheColorItWasGiven(string hex)
    {
        Assert.True(ColorPicker.TryParse(hex, out var color));
        var (hue, saturation, value) = ColorPicker.ToHsv(color);
        Assert.Equal(color, ColorPicker.FromHsv(hue, saturation, value));
        Assert.False(ColorPicker.TryParse("#12345", out _));
        Assert.False(ColorPicker.TryParse("+12345", out _));
    }

    [Theory]
    [InlineData("2026-12-30T23:59:59", null, false)]
    [InlineData("2026-12-31T00:00:00", "24:00:00", false)]
    [InlineData("2026-12-31T23:59:59.5", "00:00:01", false)]
    [InlineData("2027-01-01T00:00:00", "2027", true)]
    [InlineData("2027-01-01T00:10:00", "2027", false)]
    [InlineData("2027-01-02T00:00:00", null, false)]
    public void NewYear_CountsDownOnlyAroundMidnight(string time, string? shown, bool show)
    {
        var now = DateTime.Parse(time, System.Globalization.CultureInfo.InvariantCulture);
        var message = NewYear.Message(now);
        if (shown is null) Assert.Null(message);
        else Assert.Contains(shown, message);
        Assert.Equal(show, NewYear.IsShowTime(now));
    }

    [Fact]
    public void Scenes_DrawAtAnyMoment() => OnUiThread(() =>
    {
        foreach (var name in PieStrap.Scenes.Scene.Names)
        {
            var view = new PieStrap.Scenes.SceneView(name, 0);
            for (var i = 0; i < 600; i++) view.Advance(0.37);
            Assert.True(Paint(view).Distinct().Count() > 50, name);
        }
    });

    [Fact]
    public void Gif_ComposesPartialTransparentFrames() => OnUiThread(() =>
    {
        // 2x1 GIF: önce iki nokta kırmızı, sonra yalnızca sağdaki yeşil. Soldaki nokta önceki kareden kalmalı.
        byte[] Frame(byte left, byte width, params byte[] data) =>
            [0x21, 0xF9, 4, 4, 5, 0, 0, 0, 0x2C, left, 0, 0, 0, width, 0, 1, 0, 0, 2, (byte)data.Length, .. data, 0];
        byte[] gif = [.. "GIF89a"u8, 2, 0, 1, 0, 0x80, 0, 0, 255, 0, 0, 0, 255, 0, .. Frame(0, 2, 0x04, 0x0A), .. Frame(1, 1, 0x4C, 0x01), 0x3B];
        var decoder = new System.Windows.Media.Imaging.GifBitmapDecoder(new MemoryStream(gif),
            System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.None);
        var composer = new PieStrap.Scenes.GifComposer(decoder, 2, 1);
        for (var round = 0; round < 2; round++)
        {
            Assert.Equal(50, composer.Draw(0));
            Assert.Equal(new byte[] { 0, 0, 255, 255, 0, 0, 255, 255 }, composer.Canvas);
            composer.Draw(1);
            Assert.Equal(new byte[] { 0, 0, 255, 255, 0, 255, 0, 255 }, composer.Canvas);
        }
    });

    [Theory]
    [InlineData("Müzik uygulamasını takip et", "muzik", true)]
    [InlineData("Show FPS and ping", "PING", true)]
    [InlineData("Kısayol oluştur", "kisayol", true)]
    [InlineData("İstatistikler", "istat", true)]
    [InlineData("Show FPS and ping", "ping show", true)]
    [InlineData("Show FPS and ping", "ping music", false)]
    [InlineData("Show FPS and ping", "", false)]
    public void Search_IgnoresCaseAndAccents(string text, string query, bool found) =>
        Assert.Equal(found, PieStrap.MainWindow.SearchScore(text, query) > 0);

    private static byte[] Paint(System.Windows.FrameworkElement element)
    {
        element.Measure(new System.Windows.Size(320, 200));
        element.Arrange(new System.Windows.Rect(0, 0, 320, 200));
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(320, 200, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(element);
        var pixels = new byte[320 * 200 * 4];
        bitmap.CopyPixels(pixels, 320 * 4, 0);
        return pixels;
    }

    private static void OnUiThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void DownloadSpeed_EstimatesFromRecentSamplesAndIgnoresRestartedPackages()
    {
        var speed = new DownloadSpeed();
        speed.Add(0, 50_000_000); // önceden indirilmiş kısım hıza sayılmaz
        Assert.Null(speed.SecondsLeft(100_000_000));
        speed.Add(1, 51_000_000);
        Assert.Null(speed.SecondsLeft(100_000_000));
        speed.Add(4, 60_000_000);
        Assert.Equal(16, speed.SecondsLeft(100_000_000)!.Value, 3);
        speed.Add(5, 55_000_000);
        Assert.Null(speed.SecondsLeft(100_000_000));
        speed.Add(8, 55_000_000);
        Assert.Null(speed.SecondsLeft(100_000_000)); // durmuş indirme için süre uydurulmaz
    }

    [Fact]
    public void SetupChoices_SetDesignAndKeepLanguageOnUpdate()
    {
        var fresh = new PieStrap.Models.AppSettings();
        Assert.True(PieStrap.Services.SetupChoices.Apply(fresh, ["--register", "--design", "New Year", "--language", "en"]));
        Assert.Equal("New Year", fresh.Design);
        Assert.Equal("en", fresh.Language);

        var used = new PieStrap.Models.AppSettings { FirstRunCompleted = true, Language = "tr", Design = "user:Mine" };
        Assert.False(PieStrap.Services.SetupChoices.Apply(used, ["--register", "--language", "en"]));
        Assert.False(PieStrap.Services.SetupChoices.Apply(used, ["--register", "--design", "..\\evil", "--language"]));
        Assert.Equal(("tr", "user:Mine"), (used.Language, used.Design));
    }
}
