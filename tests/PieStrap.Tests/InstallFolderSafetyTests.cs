using System.Diagnostics;
using System.Net;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

/// <summary>Kurulum klasörü olarak başka bir programın klasörü (ör. resmi Roblox) seçilebilir; oradaki sürümlere dokunulmaz.</summary>
public sealed class InstallFolderSafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "piestrap-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Repair_KeepsVersionFoldersPieStrapDidNotInstall()
    {
        var studio = AddVersion("version-aaaa", "RobloxStudioBeta.exe", complete: false);
        var own = AddVersion("version-bbbb", "RobloxPlayerBeta.exe", complete: true);

        var removed = await new RobloxVersionService(new HttpClient(), _root).RemoveAllInstalledAsync();

        Assert.True(File.Exists(studio));
        Assert.Equal(!removed, File.Exists(own)); // Roblox açıkken hiçbir şey silinmez
    }

    [Fact]
    public async Task Launch_CleansUpOnlyOldVersionsPieStrapInstalled()
    {
        var studio = AddVersion("version-aaaa", "RobloxStudioBeta.exe", complete: false);
        var old = AddVersion("version-bbbb", "RobloxPlayerBeta.exe", complete: true);
        var current = AddVersion("version-cccc", "RobloxPlayerBeta.exe", complete: true);
        using var http = new HttpClient(new VersionHandler("version-cccc"));

        var exe = await new RobloxVersionService(http, _root).EnsureLatestInstalledAsync();

        Assert.Equal(current, exe);
        Assert.True(File.Exists(studio));
        if (Process.GetProcessesByName("RobloxPlayerBeta").Length == 0)
            Assert.False(File.Exists(old));
    }

    [Fact]
    public async Task Repair_RemovesInterruptedInstallsAndDownloadsButKeepsForeignFolders()
    {
        var foreign = AddVersion("version-aaaa", "RobloxPlayerBeta.exe", complete: false);
        var interrupted = AddVersion("version-bbbb", "RobloxPlayerBeta.exe", complete: false);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(interrupted)!, ".piestrap-install"), "");
        var download = AddVersion(".downloads", "RobloxApp.zip", complete: false);

        var removed = await new RobloxVersionService(new HttpClient(), _root).RemoveAllInstalledAsync();

        Assert.True(File.Exists(foreign));
        Assert.Equal(!removed, File.Exists(interrupted));
        Assert.Equal(!removed, File.Exists(download));
    }

    [Fact]
    public async Task Install_GoesNextToAnotherProgramsCopyOfTheSameVersion()
    {
        var official = AddVersion("version-cccc", "RobloxPlayerBeta.exe", complete: false);
        using var http = new HttpClient(new VersionHandler("version-cccc"));
        var service = new RobloxVersionService(http, _root);

        var exe = await service.EnsureLatestInstalledAsync();

        Assert.Equal("x", File.ReadAllText(official));
        Assert.NotEqual(official, exe);
        Assert.Equal("new", File.ReadAllText(exe));
        Assert.Equal(exe, service.GetInstalledExecutablePath());
        Assert.Equal(exe, await service.EnsureLatestInstalledAsync()); // ikinci açılışta yeniden indirilmez
        Assert.True(File.Exists(official));
    }

    private string AddVersion(string name, string exeName, bool complete)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "Versions", name)).FullName;
        if (complete) File.WriteAllText(Path.Combine(dir, ".complete"), "1.0");
        var exe = Path.Combine(dir, exeName);
        File.WriteAllText(exe, "x");
        return exe;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Launch_StopsBeforeDownloadingWhenTheDiskIsTooFull()
    {
        var current = AddVersion("version-bbbb", "RobloxPlayerBeta.exe", complete: true);
        using var http = new HttpClient(new VersionHandler("version-cccc"));

        var error = await Assert.ThrowsAsync<NotEnoughSpaceException>(() => new RobloxVersionService(http, _root) { FreeSpace = _ => 1000 }.EnsureLatestInstalledAsync());

        Assert.True(error.Needed > error.Free);
        Assert.Contains("201", ErrorReason.Text(error)); // 200 MB pay + paket
        Assert.True(File.Exists(current)); // kurulu sürüm durur
        Assert.False(Directory.Exists(Path.Combine(_root, "Versions", "version-cccc")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "Versions", ".downloads"), "*", SearchOption.AllDirectories));

        // Boş yer ölçülemiyorsa kurulum engellenmez.
        Assert.True(File.Exists(await new RobloxVersionService(http, _root) { FreeSpace = _ => null }.EnsureLatestInstalledAsync()));
    }

    private sealed class VersionHandler(string guid) : HttpMessageHandler
    {
        private readonly byte[] _package = CreatePackage();
        private int _downloads;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            HttpContent content;
            if (path.EndsWith("-RobloxApp.zip", StringComparison.Ordinal))
            {
                Assert.Equal(1, Interlocked.Increment(ref _downloads));
                content = new ByteArrayContent(_package);
            }
            else if (path.EndsWith("-rbxPkgManifest.txt", StringComparison.Ordinal))
            {
                var md5 = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(_package)).ToLowerInvariant();
                content = new StringContent($"v0\nRobloxApp.zip\n{md5}\n{_package.Length}\n3\n");
            }
            else
                content = new StringContent($$"""{"version":"1.0","clientVersionUpload":"{{guid}}"}""",
                    System.Text.Encoding.UTF8, "application/json");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }

        private static byte[] CreatePackage()
        {
            using var buffer = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create))
            using (var writer = new StreamWriter(zip.CreateEntry("RobloxPlayerBeta.exe").Open()))
                writer.Write("new");
            return buffer.ToArray();
        }
    }
}
