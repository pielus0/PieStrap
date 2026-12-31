namespace PieStrap.Services;

/// <summary>PieStrap'in artık işe yaramayan kendi dosyalarını siler. Ayarlara, tasarımlara, oturumlara ve Roblox'a dokunmaz.</summary>
internal static class StorageCleanup
{
    /// <summary>Hesap başına tarayıcı önbelleği bunu geçince boşaltılır; altında kalması hesabın hızlı açılmasını sağlar.</summary>
    private const long MaxBrowserCache = 120L * 1024 * 1024;

    // Oturum çerezleri Default\Network içindedir, burada yer almaz.
    private static readonly string[] BrowserCaches =
        { @"Default\Cache", @"Default\Code Cache", @"Default\GPUCache", "GPUPersistentCache", "BrowserMetrics", "GrShaderCache", "ShaderCache" };

    public static void Run()
    {
        var now = DateTime.UtcNow;
        var freed = CleanUpdates(Path.Combine(AppPaths.BaseDir, "updates"), now)
            + CleanUpdates(Path.Combine(Path.GetTempPath(), "PieStrapSetup"), now) // kurulumun kendi indirdiği yeni kurulum
            + CleanExtracted(ExtractRoot, NativeFolder(), now)
            + CleanBrowserCaches(AccountSessions.Root);
        if (freed > 0) AppLog.Write($"Kullanılmayan dosyalar silindi: {freed / 1024 / 1024} MB.");
    }

    /// <summary>İndirilen dosyalar güncellemeden sonra gerekmez. Yeni inenler ve çalışan kurulum kalır.</summary>
    internal static long CleanUpdates(string folder, DateTime nowUtc)
    {
        if (!Directory.Exists(folder)) return 0;
        long freed = 0;
        foreach (var file in new DirectoryInfo(folder).GetFiles("PieStrap-*.exe"))
        {
            if (nowUtc - file.LastWriteTimeUtc < TimeSpan.FromHours(1)) continue;
            var size = file.Length;
            if (Try(file.Delete)) freed += size;
        }
        return freed;
    }

    /// <summary>.NET her sürümün yerel kitaplıklarını ayrı klasöre açar ve eskilerini silmez.</summary>
    /// <param name="current">Çalışan sürümün klasörü. Kurulu kopya tek dosya olmadığı için bunu kullanmaz ve null verir.</param>
    internal static long CleanExtracted(string root, string? current, DateTime nowUtc)
    {
        if (!Directory.Exists(root)) return 0;
        long freed = 0;
        foreach (var folder in new DirectoryInfo(root).GetDirectories())
            if (!string.Equals(folder.FullName, current, StringComparison.OrdinalIgnoreCase) && nowUtc - folder.LastWriteTimeUtc > TimeSpan.FromHours(1) && !InUse(folder))
                freed += Remove(folder.FullName);
        return freed;
    }

    /// <summary>Açık duran başka bir PieStrap'in yüklediği kitaplık yazmaya açılamaz; klasörün adı ise yine de değişebilir, ona güvenilmez.</summary>
    private static bool InUse(DirectoryInfo folder) => !Try(() =>
    {
        foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories))
            using (file.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
    });

    private static string ExtractRoot => Path.Combine(Path.GetTempPath(), ".net", "PieStrap");

    private static string? NativeFolder()
    {
        var root = ExtractRoot + Path.DirectorySeparatorChar;
        return (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string)?.Split(Path.PathSeparator)
            .Select(p => p.TrimEnd('\\', '/')).FirstOrDefault(p => p.StartsWith(root, StringComparison.OrdinalIgnoreCase));
    }

    internal static long CleanBrowserCaches(string accounts, long limit = MaxBrowserCache)
    {
        if (!Directory.Exists(accounts)) return 0;
        long freed = 0;
        foreach (var account in Directory.GetDirectories(accounts, "u_*"))
        {
            var caches = BrowserCaches.Select(c => Path.Combine(account, "EBWebView", c)).Where(Directory.Exists).ToList();
            if (caches.Sum(Size) > limit) freed += caches.Sum(Remove);
        }
        return freed;
    }

    private static long Size(string folder)
    {
        long size = 0;
        Try(() => size = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length));
        return size;
    }

    /// <summary>Önce adı değiştirilir: içindeki bir dosya kullanımdaysa bu olmaz ve klasör eksilmeden kalır.</summary>
    private static long Remove(string folder)
    {
        if (!Directory.Exists(folder)) return 0;
        var size = Size(folder);
        var trash = folder + ".old";
        if (!Directory.Exists(trash) && !Try(() => Directory.Move(folder, trash))) return 0;
        return Try(() => Directory.Delete(trash, recursive: true)) ? size : 0;
    }

    private static bool Try(Action action)
    {
        try { action(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
