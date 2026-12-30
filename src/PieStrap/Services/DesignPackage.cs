using System.IO.Compression;
using System.Text;

namespace PieStrap.Services;

/// <summary>Dosya açılamadıysa nedeni.</summary>
internal enum PackageProblem { NotAPackage, TooBig, NewerVersion }

internal sealed class PackageException(PackageProblem problem) : Exception(problem.ToString())
{
    public PackageProblem Problem { get; } = problem;
}

/// <summary>Açılmış ama henüz eklenmemiş tasarım; <see cref="Folder"/> geçici klasördür.</summary>
internal sealed record UnpackedDesign(string Folder, string Name, ThemeDesign Design, IReadOnlyList<ThemeProblem> Problems);

/// <summary>
/// Tek dosyada tasarım: ZIP içinde theme.json ve varsa arka planı ile başlat düğmesinin resmi. Dosya internetten gelmiş olabilir: yalnızca bunlar,
/// boyutu ve türü denetlenerek çıkarılır; arşivdeki klasör yolları hiç kullanılmaz.
/// </summary>
internal static class DesignPackage
{
    public const string Extension = ".piestraptheme";
    public const string ThemeFile = "theme.json";
    public const int MaxThemeBytes = 256 * 1024;
    public const long MaxMediaBytes = 1024L * 1024 * 1024;

    private static readonly string[] MediaTypes = Scenes.WallpaperView.FileTypes.Split(';').Select(t => t.TrimStart('*')).ToArray();

    public static bool IsMedia(string name) => MediaTypes.Contains(Path.GetExtension(name).ToLowerInvariant());

    public static void Export(string folder, string target)
    {
        var temp = target + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var json = File.ReadAllBytes(Path.Combine(folder, ThemeFile));
                using (var stream = zip.CreateEntry(ThemeFile).Open()) stream.Write(json);
                foreach (var media in ThemeService.Parse(json).Design?.MediaFiles ?? [])
                    if (IsMedia(media) && File.Exists(Path.Combine(folder, media)))
                        zip.CreateEntryFromFile(Path.Combine(folder, media), media, CompressionLevel.NoCompression); // resim ve video zaten sıkıştırılmıştır
            }
            File.Move(temp, target, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    /// <summary>Dosyayı <paramref name="tempRoot"/> altında yeni bir klasöre açar; tema klasörüne dokunmaz.</summary>
    public static UnpackedDesign Unpack(string file, string tempRoot)
    {
        var folder = Path.Combine(tempRoot, "design-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var zip = ZipFile.OpenRead(file);
            var theme = zip.GetEntry(ThemeFile) ?? throw new PackageException(PackageProblem.NotAPackage);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, ThemeFile);
            Extract(theme, path, MaxThemeBytes);
            var json = File.ReadAllBytes(path);
            var (design, problems) = ThemeService.Parse(json);
            if (design is null) throw new PackageException(PackageProblem.NotAPackage);
            // Parse, içinde klasör yolu olan resim adını kabul etmez.
            var missing = design.MediaFiles.Where(name =>
            {
                if (!IsMedia(name) || zip.GetEntry(name) is not { } media) return true;
                Extract(media, Path.Combine(folder, name), MaxMediaBytes);
                return false;
            }).ToList();
            void Forget(string section, string image)
            {
                problems = [.. problems, new ThemeProblem(ThemeProblemKind.ImageMissing, Setting: section + ".image", Detail: image)];
                json = ThemeService.WithText(json, section, "image", "");
                File.WriteAllBytes(path, json);
            }
            if (missing.Contains(design.Image, StringComparer.OrdinalIgnoreCase)) { Forget("window", design.Image); design.Image = ""; }
            if (missing.Contains(design.LaunchImage, StringComparer.OrdinalIgnoreCase)) { Forget("launch", design.LaunchImage); design.LaunchImage = ""; }
            return new UnpackedDesign(folder, SafeName(design.Name, Path.GetFileNameWithoutExtension(file)), design, problems);
        }
        catch (Exception ex)
        {
            Discard(folder);
            if (ex is InvalidDataException) throw new PackageException(PackageProblem.NotAPackage);
            throw;
        }
    }

    /// <summary>Önizlenen tasarımı ekler ve kimliğini döndürür. Aynı adda tasarım varsa üzerine yazmaz, yeni ad verir.</summary>
    public static string Install(UnpackedDesign design, string? themesDir = null)
    {
        var root = Directory.CreateDirectory(themesDir ?? ThemeService.ThemesDir).FullName;
        var name = design.Name;
        for (var i = 2; Directory.Exists(Path.Combine(root, name)); i++) name = $"{design.Name} {i}";
        Directory.Move(design.Folder, Path.Combine(root, name));
        return "user:" + name;
    }

    public static void Discard(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Geçici tasarım silinemedi.", ex); }
    }

    /// <summary>Arşivin yazdığı boyuta güvenmez; sınır aşılınca durur.</summary>
    public static long Extract(ZipArchiveEntry entry, string target, long limit)
    {
        using var source = entry.Open();
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        var buffer = new byte[81920];
        long done = 0;
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            if ((done += read) > limit) throw new PackageException(PackageProblem.TooBig);
            output.Write(buffer, 0, read);
        }
        return done;
    }

    /// <summary>Dosyadaki ad klasör adı olur: Windows'un kabul etmediği karakterler ve ayrılmış adlar temizlenir.</summary>
    internal static string SafeName(string name, string fallback)
    {
        static string Clean(string value)
        {
            var text = new StringBuilder();
            foreach (var c in value) text.Append(Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) ? ' ' : c);
            var clean = text.ToString().Trim(' ', '.');
            clean = (clean.Length > 40 ? clean[..40] : clean).Trim(' ', '.');
            var stem = clean.Split('.')[0].Trim().ToUpperInvariant();
            return stem is "CON" or "PRN" or "AUX" or "NUL" || (stem.Length == 4 && stem[..3] is ("COM" or "LPT") && char.IsDigit(stem[3])) ? "_" + clean : clean;
        }
        return Clean(name) is { Length: > 0 } own ? own : Clean(fallback) is { Length: > 0 } other ? other : "Design";
    }
}
