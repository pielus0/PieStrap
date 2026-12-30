using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public sealed class PerformanceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("piestrap-perf-test-").FullName;
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string JobA = "11111111-1111-1111-1111-111111111111", JobB = "22222222-2222-2222-2222-222222222222";

    [Fact]
    public void JoinLog_ReadsOnlyNewLinesAndGivesTheSameResultAsReadingAtOnce()
    {
        var file = Path.Combine(_dir, "a.log");
        var log = new ServerRegionService.JoinLog(file);
        log.ReadNew(); // dosya henüz yok
        Assert.Empty(log.Joins);

        File.WriteAllText(file, $"x\n[FLog::Output] ! Joining game '{JobA}' place 1818 at 10.0.0.1\r\n[FLog::Network] UDMUX Addr");
        log.ReadNew();
        Assert.Equal((JobA, "1818", "10.0.0.1"), Assert.Single(log.Joins));

        File.AppendAllText(file, "ess = 128.116.4.33, Port = 62570\r\n"); // yarım kalan satır tamamlandı
        log.ReadNew();
        log.ReadNew();
        Assert.Equal((JobA, "1818", "128.116.4.33"), Assert.Single(log.Joins));

        File.AppendAllText(file, new string('z', 300_000) + "\n" + string.Concat(Enumerable.Repeat("dolgu satırı\n", 40_000)) +
            $"[FLog::Output] ! Joining game '{JobB}' place 42 at 10.0.0.2\n[FLog::Output] Connecting to UDMUX server 128.116.4.44:1, and RCC\n");
        log.ReadNew();
        var whole = new ServerRegionService.JoinLog(file);
        whole.ReadNew();
        Assert.Equal(new[] { (JobA, "1818", "128.116.4.33"), (JobB, "42", "128.116.4.44") }, log.Joins);
        Assert.Equal(whole.Joins, log.Joins);

        File.WriteAllText(file, "yeni\n"); // baştan yazıldı
        log.ReadNew();
        Assert.Empty(log.Joins);
    }

    [Fact]
    public async Task RemovingUserData_DeletesTheFolderButNotWhatItLinksTo()
    {
        string data = Path.Combine(_dir, "data"), clips = Path.Combine(_dir, "clips");
        Directory.CreateDirectory(Path.Combine(data, "Accounts", "u_1"));
        Directory.CreateDirectory(clips);
        var clip = Path.Combine(clips, "clip.mp4");
        File.WriteAllText(clip, "x");
        File.SetAttributes(clip, FileAttributes.ReadOnly);
        var settings = Path.Combine(data, "settings.json");
        File.WriteAllText(settings, "{}");
        File.SetAttributes(settings, FileAttributes.ReadOnly);
        using (var link = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(data, "link")}\" \"{clips}\"") { CreateNoWindow = true })!)
            await link.WaitForExitAsync();
        Assert.True(File.Exists(Path.Combine(data, "link", "clip.mp4")));

        using (File.Open(Path.Combine(data, "Accounts", "u_1", "locked"), FileMode.Create, FileAccess.Write, FileShare.None))
            Assert.False(await UserData.DeleteAsync(data, TimeSpan.FromMilliseconds(100)));
        Assert.True(await UserData.DeleteAsync(data, TimeSpan.FromSeconds(3)));

        Assert.False(Directory.Exists(data));
        Assert.True(File.Exists(clip));
        Assert.True(File.GetAttributes(clip).HasFlag(FileAttributes.ReadOnly));
        File.SetAttributes(clip, FileAttributes.Normal);
    }

    [Fact]
    public void Cleanup_KeepsRunningVersionRecentAndLockedFilesAndSignIns()
    {
        string Make(string path, DateTime? written = null)
        {
            path = Path.Combine(_dir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[1000]);
            if (written is { } time) File.SetLastWriteTimeUtc(path, time);
            return path;
        }
        var now = DateTime.UtcNow;
        var old = now.AddDays(-2);

        var oldSetup = Make(@"updates\PieStrap-Setup-v1.exe", old);
        var newSetup = Make(@"updates\PieStrap-Setup-v2.exe");
        var other = Make(@"updates\mine.txt", old);
        Assert.Equal(1000, StorageCleanup.CleanUpdates(Path.Combine(_dir, "updates"), now));
        Assert.Equal((false, true, true), (File.Exists(oldSetup), File.Exists(newSetup), File.Exists(other)));

        foreach (var name in new[] { "current", "stale", "locked", "fresh" }) Make($@"net\{name}\native.dll");
        foreach (var name in new[] { "current", "stale", "locked" }) Directory.SetLastWriteTimeUtc(Path.Combine(_dir, "net", name), old);
        // Çalışan bir programın yüklediği gerçek kitaplık
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Path.Combine(_dir, @"net\locked\native.dll"), overwrite: true);
        Directory.SetLastWriteTimeUtc(Path.Combine(_dir, @"net\locked"), old);
        var library = System.Runtime.InteropServices.NativeLibrary.Load(Path.Combine(_dir, @"net\locked\native.dll"));
        try { Assert.Equal(1000, StorageCleanup.CleanExtracted(Path.Combine(_dir, "net"), Path.Combine(_dir, @"net\current"), now)); }
        finally { System.Runtime.InteropServices.NativeLibrary.Free(library); }
        Assert.Equal(new[] { "current", "fresh", "locked" }, Directory.GetDirectories(Path.Combine(_dir, "net")).Select(Path.GetFileName).Order());
        Assert.True(StorageCleanup.CleanExtracted(Path.Combine(_dir, "net"), null, now) > 1000); // kurulu kopya hiçbirini kullanmaz
        Assert.Equal("fresh", Path.GetFileName(Assert.Single(Directory.GetDirectories(Path.Combine(_dir, "net")))));

        var cookies = Make(@"Accounts\u_a\EBWebView\Default\Network\Cookies");
        var cache = Make(@"Accounts\u_a\EBWebView\Default\Cache\f_1");
        var accounts = Path.Combine(_dir, "Accounts");
        Assert.Equal(0, StorageCleanup.CleanBrowserCaches(accounts));
        Assert.Equal(1000, StorageCleanup.CleanBrowserCaches(accounts, limit: 500));
        Assert.Equal((true, false), (File.Exists(cookies), File.Exists(cache)));
    }

    [Fact]
    public void WindowCover_NeedsTheWholeWindowBehind()
    {
        static WindowCover.Bounds B(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };
        Assert.True(WindowCover.Contains(B(0, 0, 1920, 1040), B(100, 100, 900, 700)));
        Assert.True(WindowCover.Contains(B(0, 0, 10, 10), B(0, 0, 10, 10)));
        Assert.False(WindowCover.Contains(B(0, 0, 1920, 1040), B(-1, 100, 900, 700)));
        Assert.False(WindowCover.IsCovered(IntPtr.Zero));
    }

    [Fact]
    public void ScenePreviews_CanBeDrawnOutsideTheUiThread()
    {
        foreach (var name in Scenes.Scene.Names)
        {
            BitmapSource? picture = null;
            var thread = new Thread(() => picture = DesignPreview.DrawScene(name));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.True(picture!.IsFrozen);
            var pixels = new int[picture.PixelWidth * picture.PixelHeight];
            picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
            Assert.True(pixels.Distinct().Count() > 20, name);
        }
    }

    [Theory]
    [InlineData("1", "alt")]
    [InlineData("2", "main")]    // silinmiş hesap: seçili olan
    [InlineData("3", "main")]
    [InlineData(null, "main")]
    public void GameAccount_IsUsedOnlyForItsGameAndOnlyWhileSaved(string? placeId, string expected)
    {
        var games = new Dictionary<string, string> { ["1"] = "ALT", ["2"] = "removed" };
        Assert.Equal(expected, RobloxAccount.ForGame(games, placeId, new[] { "main", "alt" }, "main"));
        Assert.Equal("main", RobloxAccount.ForGame(null, placeId, new[] { "main", "alt" }, "main"));
    }
}
