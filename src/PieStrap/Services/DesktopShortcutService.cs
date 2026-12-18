using System.Reflection;
using System.Runtime.InteropServices;

namespace PieStrap.Services;

public sealed record ShortcutSpec(
    string ShortcutPath,
    string TargetPath,
    string Arguments,
    string WorkingDirectory,
    string Description,
    string IconLocation);

/// <summary>Seçili Roblox oyunu için PieStrap üzerinden açılan masaüstü (.lnk) kısayolu oluşturur.</summary>
public static class DesktopShortcutService
{
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static bool IsValidPlaceId(string? placeId) =>
        !string.IsNullOrEmpty(placeId) && placeId.Length <= 20 && placeId.All(char.IsAsciiDigit);

    public static string SanitizeFileName(string? title, string placeId)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var raw = string.IsNullOrWhiteSpace(title) || string.Equals(title.Trim(), "Roblox oyunu", StringComparison.OrdinalIgnoreCase)
            ? $"Roblox {placeId}"
            : title;

        var chars = raw.Select(c => invalid.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray();
        var cleaned = string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.');

        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = $"Roblox {placeId}";
        if (cleaned.Length > 64) cleaned = cleaned[..64].TrimEnd(' ', '.');
        if (ReservedDeviceNames.Contains(cleaned)) cleaned = $"Roblox {cleaned}";
        return cleaned;
    }

    public static ShortcutSpec BuildShortcutSpec(string placeId, string? title, string exePath, string desktopDir)
    {
        if (!IsValidPlaceId(placeId))
            throw new ArgumentException("Geçersiz oyun (place) numarası.", nameof(placeId));
        if (string.IsNullOrWhiteSpace(exePath))
            throw new ArgumentException("PieStrap yürütülebilir dosya yolu bulunamadı.", nameof(exePath));
        if (string.IsNullOrWhiteSpace(desktopDir))
            throw new ArgumentException("Masaüstü klasörü bulunamadı.", nameof(desktopDir));

        var fileName = SanitizeFileName(title, placeId);
        var shortcutPath = Path.Combine(desktopDir, $"{fileName}.lnk");
        var workDir = Path.GetDirectoryName(exePath) ?? desktopDir;
        var displayTitle = string.IsNullOrWhiteSpace(title) ? $"Roblox {placeId}" : title.Trim();

        return new ShortcutSpec(
            ShortcutPath: shortcutPath,
            TargetPath: exePath,
            Arguments: $"roblox://experiences/start?placeId={placeId}",
            WorkingDirectory: workDir,
            Description: $"{displayTitle} (PieStrap)",
            IconLocation: $"{exePath},0");
    }

    public static string CreateGameShortcut(string placeId, string? title, string exePath, string? desktopDir = null)
    {
        var targetDesktop = desktopDir ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var spec = BuildShortcutSpec(placeId, title, exePath, targetDesktop);
        Directory.CreateDirectory(targetDesktop);

        // Preserve any file already on the desktop with this game's display name.
        if (File.Exists(spec.ShortcutPath))
        {
            var stem = Path.GetFileNameWithoutExtension(spec.ShortcutPath);
            for (var suffix = 2; ; suffix++)
            {
                var candidate = Path.Combine(targetDesktop, $"{stem} ({suffix}).lnk");
                if (File.Exists(candidate)) continue;
                spec = spec with { ShortcutPath = candidate };
                break;
            }
        }

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new PlatformNotSupportedException("Windows kısayol bileşeni (WScript.Shell) bulunamadı.");

        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType)!;
            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { spec.ShortcutPath })!;
            var scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { spec.TargetPath });
            scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { spec.Arguments });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { spec.WorkingDirectory });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { spec.Description });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { spec.IconLocation });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            return spec.ShortcutPath;
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }
}
