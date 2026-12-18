using Microsoft.Win32;

namespace PieStrap.Services;

/// <summary>
/// roblox-player: ve roblox: bağlantılarını PieStrap'e yönlendirir (yalnızca HKCU, yönetici izni gerekmez).
/// Kayıttan önceki işleyiciyi yedekler, kaldırırken geri yükler; böylece Roblox'un kendi kaydı bozulmaz.
/// </summary>
public static class ProtocolRegistrar
{
    private static readonly string[] Schemes = { "roblox-player", "roblox" };
    // Keep the registry backup location stable so existing Launchpad installs can restore handlers.
    private const string BackupKeyPath = @"Software\Launchpad\PreviousHandlers";

    private static string CommandKeyPath(string scheme) => $@"Software\Classes\{scheme}\shell\open\command";
    private static string SchemeKeyPath(string scheme) => $@"Software\Classes\{scheme}";
    private static string MetadataBackupPath(string scheme) => $@"{BackupKeyPath}\Metadata\{scheme}";

    internal static bool IsCommandFor(string? command, string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(command) || string.IsNullOrWhiteSpace(executablePath) || command[0] != '"') return false;
        var end = command.IndexOf('"', 1);
        if (end < 0) return false;
        try
        {
            var registeredExe = Path.GetFullPath(command[1..end]);
            var currentExe = Path.GetFullPath(executablePath);
            var arguments = command[(end + 1)..].Trim();
            return registeredExe.Equals(currentExe, StringComparison.OrdinalIgnoreCase)
                && arguments.Equals("\"%1\"", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static bool IsRegistered()
    {
        var executablePath = Environment.ProcessPath;
        foreach (var scheme in Schemes)
        {
            using var key = Registry.CurrentUser.OpenSubKey(CommandKeyPath(scheme));
            if (!IsCommandFor(key?.GetValue("") as string, executablePath)) return false;
        }
        return true;
    }

    public static void Register(string exePath)
    {
        var ours = $"\"{exePath}\" \"%1\"";

        foreach (var scheme in Schemes)
        {
            using var existingRoot = Registry.CurrentUser.OpenSubKey(SchemeKeyPath(scheme));
            using (var existing = Registry.CurrentUser.OpenSubKey(CommandKeyPath(scheme)))
            {
                var previous = existing?.GetValue("") as string;
                using var backup = Registry.CurrentUser.CreateSubKey(BackupKeyPath);
                var previouslyOwned = backup.GetValue($"Owned_{scheme}") as string;
                var isOwned = IsCommandFor(previous, exePath) ||
                              (!string.IsNullOrEmpty(previouslyOwned) &&
                               string.Equals(previous, previouslyOwned, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(previous) && !isOwned)
                {
                    backup.SetValue(scheme, previous);
                }

                using var existingMetadataBackup = Registry.CurrentUser.OpenSubKey(MetadataBackupPath(scheme));
                if (!isOwned && existingMetadataBackup is null)
                    SaveMetadata(scheme, existingRoot);

                backup.SetValue($"Owned_{scheme}", ours);
            }

            using var key = Registry.CurrentUser.CreateSubKey(SchemeKeyPath(scheme));
            key.SetValue("", $"URL: {scheme} Protocol (PieStrap)");
            key.SetValue("URL Protocol", "");

            using var cmd = key.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", ours);
        }
    }

    public static void Unregister()
    {
        using (var backup = Registry.CurrentUser.OpenSubKey(BackupKeyPath))
        {
            foreach (var scheme in Schemes)
            {
                var previous = backup?.GetValue(scheme) as string;
                var owned = backup?.GetValue($"Owned_{scheme}") as string;
                if (string.IsNullOrEmpty(owned)) owned = ExpectedCommand(Environment.ProcessPath);
                var commandPath = CommandKeyPath(scheme);
                using var current = Registry.CurrentUser.OpenSubKey(commandPath);
                if (!IsCommandFor(current?.GetValue("") as string, ExecutableFromCommand(owned))) continue;

                if (!string.IsNullOrEmpty(previous))
                {
                    using var cmd = Registry.CurrentUser.CreateSubKey(commandPath);
                    cmd.SetValue("", previous);
                }
                else
                {
                    Registry.CurrentUser.DeleteSubKeyTree(commandPath, throwOnMissingSubKey: false);
                    TryDeleteEmptyKey($@"Software\Classes\{scheme}\shell\open");
                    TryDeleteEmptyKey($@"Software\Classes\{scheme}\shell");
                }

                RestoreMetadata(scheme);
                if (string.IsNullOrEmpty(previous) && !HadSchemeKey(scheme))
                    TryDeleteEmptyKey(SchemeKeyPath(scheme));
            }
        }

        Registry.CurrentUser.DeleteSubKeyTree(BackupKeyPath, throwOnMissingSubKey: false);
    }

    private static void SaveMetadata(string scheme, RegistryKey? source)
    {
        using var backup = Registry.CurrentUser.CreateSubKey(MetadataBackupPath(scheme));
        backup.SetValue("HadSchemeKey", source is null ? 0 : 1, RegistryValueKind.DWord);
        foreach (var name in new[] { "", "URL Protocol" })
        {
            var label = name.Length == 0 ? "Default" : "UrlProtocol";
            var exists = source?.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase) == true;
            backup.SetValue($"Has{label}", exists ? 1 : 0, RegistryValueKind.DWord);
            if (!exists) continue;
            var kind = source!.GetValueKind(name);
            var value = source.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value is not null)
            {
                backup.SetValue($"Kind{label}", (int)kind, RegistryValueKind.DWord);
                backup.SetValue($"Value{label}", value, kind);
            }
        }
    }

    private static bool HadSchemeKey(string scheme)
    {
        using var backup = Registry.CurrentUser.OpenSubKey(MetadataBackupPath(scheme));
        return backup?.GetValue("HadSchemeKey") is int had && had == 1;
    }

    private static bool IsLauncherProtocolDescription(string? description, string scheme) =>
        string.Equals(description, $"URL: {scheme} Protocol (PieStrap)", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(description, $"URL: {scheme} Protocol (FStrap)", StringComparison.OrdinalIgnoreCase);

    private static string? ExpectedCommand(string? executablePath) =>
        string.IsNullOrWhiteSpace(executablePath) ? null : $"\"{executablePath}\" \"%1\"";

    private static string? ExecutableFromCommand(string? command)
    {
        if (string.IsNullOrWhiteSpace(command) || command[0] != '"') return null;
        var end = command.IndexOf('"', 1);
        return end > 1 ? command[1..end] : null;
    }

    private static void RestoreMetadata(string scheme)
    {
        using var backup = Registry.CurrentUser.OpenSubKey(MetadataBackupPath(scheme));
        using var target = Registry.CurrentUser.OpenSubKey(SchemeKeyPath(scheme), writable: true);
        if (target is null) return;

        foreach (var (name, label) in new[] { ("", "Default"), ("URL Protocol", "UrlProtocol") })
        {
            if (backup?.GetValue($"Has{label}") is int has && has == 1)
            {
                var value = backup.GetValue($"Value{label}", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                var kindValue = backup.GetValue($"Kind{label}");
                if (value is not null && kindValue is int kind)
                    target.SetValue(name, value, (RegistryValueKind)kind);
            }
            else if (backup is not null)
            {
                target.DeleteValue(name, throwOnMissingValue: false);
            }
            else if (name.Length == 0 && IsLauncherProtocolDescription(target.GetValue("") as string, scheme))
            {
                target.DeleteValue(name, throwOnMissingValue: false);
            }
            else if (name == "URL Protocol" && target.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)
                     && string.IsNullOrEmpty(target.GetValue(name) as string))
            {
                target.DeleteValue(name, throwOnMissingValue: false);
            }
        }
    }

    private static void TryDeleteEmptyKey(string path)
    {
        try { Registry.CurrentUser.DeleteSubKey(path, throwOnMissingSubKey: false); }
        catch (ArgumentException) { /* Contains other registrations; keep it. */ }
    }
}
