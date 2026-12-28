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
            var downloaded = await service.DownloadVerifiedSetupAsync(update, tempDir);
            Assert.True(File.Exists(downloaded));
            Assert.Equal(payload, await File.ReadAllBytesAsync(downloaded));

            var badHandler = new RouteHttpMessageHandler(new Dictionary<string, byte[]>
            {
                [sumUri.AbsoluteUri] = Encoding.UTF8.GetBytes($"{badHash}  PieStrap-Setup.exe"),
                [setupUri.AbsoluteUri] = payload
            });
            var badService = new PieStrap.Services.AppUpdateService(new HttpClient(badHandler));
            await Assert.ThrowsAsync<InvalidDataException>(() => badService.DownloadVerifiedSetupAsync(update, tempDir));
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
            Assert.Equal(2, appliedCount);
            Assert.Equal("custom-oof", File.ReadAllText(originalSound));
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
}
