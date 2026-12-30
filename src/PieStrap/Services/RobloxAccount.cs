using System.Text.Json;

namespace PieStrap.Services;

/// <summary>Roblox uygulamasında oturumu açık olan hesabın adı. Yalnızca "Username" okunur.</summary>
internal static class RobloxAccount
{
    public static string DefaultFile { get; } = Path.Combine(AppPaths.LocalAppData, "Roblox", "LocalStorage", "appStorage.json");

    /// <summary>
    /// Kartlardaki seçim. Son yapılan geçerlidir: hesap Roblox'un içinden veya siteden değiştirildiyse seçim ona uyar,
    /// değişmediyse kullanıcının karttan seçtiği kalır.
    /// </summary>
    /// <param name="signedIn">Roblox'ta oturumu açık olan hesap; bilinmiyorsa null.</param>
    /// <param name="lastSeen">Bir önceki bakışta oturumu açık olan hesap.</param>
    /// <param name="opened">PieStrap'in açtığı ama Roblox'un dosyaya henüz yazmadığı hesap. Dosya geç yazıldığı için bu değişiklik kullanıcının yeni seçimini ezmemelidir.</param>
    public static string? Selection(string? selected, IEnumerable<string> saved, string? signedIn, string? lastSeen, string? opened = null) =>
        signedIn is null || lastSeen is null || Same(signedIn, lastSeen) || Same(signedIn, opened) ? selected : saved.FirstOrDefault(n => Same(n, signedIn));

    /// <summary>Seçili hesap Roblox'ta oturumu açık olandan farklıysa onu, geçiş gerekmiyorsa null döner.</summary>
    public static string? NeedsSwitch(string? selected, IEnumerable<string> saved, string? signedIn) =>
        selected is not null && !Same(selected, signedIn) ? saved.FirstOrDefault(n => Same(n, selected)) : null;

    /// <summary>Oyun hangi hesapla açılmalı: oyuna atanan kayıtlı hesap, yoksa seçili hesap.</summary>
    public static string? ForGame(IReadOnlyDictionary<string, string>? games, string? placeId, IEnumerable<string> saved, string? selected) =>
        placeId is not null && games?.GetValueOrDefault(placeId) is { } assigned && saved.FirstOrDefault(n => Same(n, assigned)) is { } name ? name : selected;

    public static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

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
