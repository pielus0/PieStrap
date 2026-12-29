using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using PieStrap.Models;

namespace PieStrap.Services;

public static class DiagnosticsService
{
    /// <summary>Destek için paylaşılabilecek bir zip hazırlar. GitHub'da herkes okuyabilsin diye rapor İngilizcedir. Kullanıcı adı yollardan ve günlüklerden maskelenir.</summary>
    public static void Export(string zipPath, AppSettings settings, string installRoot,
        string exePath, bool includeRobloxLog)
    {
        if (File.Exists(zipPath)) File.Delete(zipPath);

        using var fs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        AddText(zip, "report.txt", BuildReport(settings, installRoot, exePath, includeRobloxLog));

        if (File.Exists(AppLog.FilePath))
            AddText(zip, "fstrap.log", Redact(ReadTail(AppLog.FilePath, 256 * 1024)));

        if (includeRobloxLog && Directory.Exists(AppPaths.RobloxLogsDir))
        {
            var latest = new DirectoryInfo(AppPaths.RobloxLogsDir).GetFiles("*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (latest is not null)
                AddText(zip, "roblox-latest.log", Redact(ReadTail(latest.FullName, 512 * 1024)));
        }
    }

    private static string BuildReport(AppSettings settings, string installRoot, string exePath, bool includeRobloxLog)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PieStrap diagnostic report");
        sb.AppendLine($"Created: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine();
        sb.AppendLine($"PieStrap version : {AppInfo.Version}");
        sb.AppendLine($"Running exe      : {exePath}");
        sb.AppendLine($"Operating system : {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($".NET runtime     : {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"Culture          : {System.Globalization.CultureInfo.CurrentUICulture.Name}");
        sb.AppendLine();
        sb.AppendLine($"Install root     : {installRoot}");
        sb.AppendLine($"Custom install folder: {(string.IsNullOrWhiteSpace(settings.InstallDir) ? "no" : "yes")}");
        sb.AppendLine($"Protocol routing active: {SafeIsRegistered()}");
        sb.AppendLine($"FastFlags applied on launch: {settings.ApplyFastFlagsOnLaunch}");
        sb.AppendLine($"Server location lookup on: {settings.LookupServerLocation}");
        sb.AppendLine($"Game name/icon lookup on: {settings.FetchGameInfo}");
        sb.AppendLine($"Roblox log included: {includeRobloxLog}");
        sb.AppendLine();

        sb.AppendLine("Installed Roblox versions:");
        var versions = Path.Combine(installRoot, "Versions");
        try
        {
            if (!Directory.Exists(versions))
            {
                sb.AppendLine("  (no Versions folder)");
            }
            else
            {
                foreach (var d in Directory.GetDirectories(versions))
                {
                    var marker = Path.Combine(d, ".complete");
                    var done = File.Exists(marker) ? File.ReadAllText(marker).Trim() : "INCOMPLETE";
                    var exe = File.Exists(Path.Combine(d, "RobloxPlayerBeta.exe")) ? "yes" : "no";
                    var flags = File.Exists(Path.Combine(d, "ClientSettings", "ClientAppSettings.json")) ? "yes" : "no";
                    sb.AppendLine($"  {Path.GetFileName(d)} | version: {done} | RobloxPlayerBeta.exe: {exe} | FastFlag file: {flags}");
                }
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"  (unreadable: {ex.Message})");
        }

        sb.AppendLine();
        sb.AppendLine("Saved FastFlags (settings.json):");
        foreach (var kv in settings.FastFlags) sb.AppendLine($"  {kv.Key} = {kv.Value}");

        return Redact(sb.ToString());
    }

    private static bool SafeIsRegistered()
    {
        try { return ProtocolRegistrar.IsRegistered(); }
        catch { return false; }
    }

    private static string Redact(string text) =>
        Redact(text, Environment.UserName, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    internal static string Redact(string text, string? userName, string? userProfilePath = null)
    {
        if (string.IsNullOrWhiteSpace(userName)) return text;

        var escaped = Regex.Escape(userName);
        var result = Regex.Replace(
            text,
            $@"(?<=\\Users\\|/Users/|/home/){escaped}(?=\\|/|\s|""|'|$)",
            "<kullanici>",
            RegexOptions.IgnoreCase);

        result = Regex.Replace(
            result,
            $@"(?<=\\){escaped}(?=\\)",
            "<kullanici>",
            RegexOptions.IgnoreCase);

        if (!string.IsNullOrWhiteSpace(userProfilePath))
        {
            var parent = Path.GetDirectoryName(userProfilePath);
            var leaf = Path.GetFileName(userProfilePath);
            if (!string.IsNullOrWhiteSpace(parent) && string.Equals(leaf, userName, StringComparison.OrdinalIgnoreCase))
            {
                var maskedProfile = Path.Combine(parent, "<kullanici>");
                result = result.Replace(userProfilePath, maskedProfile, StringComparison.OrdinalIgnoreCase);
            }
        }

        return result;
    }

    private static string ReadTail(string path, int maxBytes)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var start = Math.Max(0, fs.Length - maxBytes);
        fs.Seek(start, SeekOrigin.Begin);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void AddText(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
