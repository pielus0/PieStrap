using System.Text.Json;

namespace PieStrap.Services;

/// <summary>Roblox uygulamasında oturumu açık olan hesabın adı. Yalnızca "Username" okunur.</summary>
internal static class RobloxAccount
{
    public static string DefaultFile { get; } = Path.Combine(AppPaths.LocalAppData, "Roblox", "LocalStorage", "appStorage.json");

    public static string? ReadName(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("Username", out var name) &&
                   name.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(name.GetString()) ? name.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
