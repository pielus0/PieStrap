using System.Globalization;
using System.Text.RegularExpressions;

namespace PieStrap.Services;

internal sealed record Clip(string File, string Title, DateTime Created, long Bytes);

/// <summary>Videolar\PieStrap klasöründeki klipler.</summary>
internal static partial class ClipLibrary
{
    private const string Partial = ".part.mp4", Stamp = "yyyy-MM-dd HH-mm-ss";

    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "PieStrap");

    /// <summary>"Oyun adı 2026-12-31 14-05-33.mp4"; aynı ad varsa sonuna numara eklenir.</summary>
    public static string NewFile(string folder, string? game, DateTime now)
    {
        var bad = Path.GetInvalidFileNameChars();
        var name = new string((game ?? "").Where(c => !bad.Contains(c) && !char.IsControl(c)).ToArray()).Trim(' ', '.');
        if (name.Length > 60) name = name[..(char.IsHighSurrogate(name[59]) ? 59 : 60)].TrimEnd(' ', '.');
        if (name.Length == 0) name = "Roblox";
        var start = Path.Combine(folder, $"{name} {now.ToString(Stamp, CultureInfo.InvariantCulture)}");
        var file = start + ".mp4";
        for (var i = 2; File.Exists(file); i++) file = $"{start} ({i}).mp4";
        return file;
    }

    /// <summary>En yeni klip başta. Yarım kalmış dosyalar gösterilmez.</summary>
    public static List<Clip> List(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        return new DirectoryInfo(folder).EnumerateFiles("*.mp4")
            .Where(f => !f.Name.EndsWith(Partial, StringComparison.OrdinalIgnoreCase))
            .Select(f => new Clip(f.FullName, Title(f.Name), f.CreationTime, f.Length))
            .OrderByDescending(c => c.Created).ToList();
    }

    internal static string Title(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var title = StampPattern().Replace(name, "");
        return title.Length == 0 ? name : title;
    }

    [GeneratedRegex(@" \d{4}-\d\d-\d\d \d\d-\d\d-\d\d( \(\d+\))?$")]
    private static partial Regex StampPattern();
}
