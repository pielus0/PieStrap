using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PieStrap.Services;

/// <summary>
/// Kayıtlı hesapların avatar resmini Roblox'un herkese açık API'lerinden alır; giriş veya çerez kullanmaz.
/// Resimler hesap klasörünün yanında durur, böylece hesaplar silinince onlar da silinir.
/// </summary>
public static class AvatarService
{
    public static string FileFor(string name, string? root = null) =>
        Path.Combine(root ?? AccountSessions.Root, "avatar_" + name.ToLowerInvariant() + ".png");

    public static void Delete(string name, string? root = null)
    {
        try { File.Delete(FileFor(name, root)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Avatar resmi silinemedi.", ex); }
    }

    /// <summary>Resimleri yeniler ve alınabilenlerin adlarını döndürür. İnternet yoksa eski resimler kalır.</summary>
    /// <param name="stillSaved">İndirme sürerken silinen hesabın resmi diske yazılmasın diye sorulur.</param>
    public static async Task<List<string>> RefreshAsync(HttpClient http, IReadOnlyCollection<string> names, Func<string, bool> stillSaved, CancellationToken ct = default)
    {
        var done = new List<string>();
        if (names.Count == 0) return done;
        try
        {
            using var response = await http.PostAsJsonAsync("https://users.roblox.com/v1/usernames/users",
                new { usernames = names, excludeBannedUsers = false }, ct);
            response.EnsureSuccessStatusCode();
            var ids = ReadUserIds(JsonNode.Parse(await response.Content.ReadAsStringAsync(ct)));
            if (ids.Count == 0) return done;

            var thumbs = JsonNode.Parse(await http.GetStringAsync(
                $"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={string.Join(",", ids.Keys)}&size=150x150&format=Png&isCircular=false", ct));
            foreach (var (id, url) in ReadImageUrls(thumbs))
            {
                if (!ids.TryGetValue(id, out var name)) continue;
                try
                {
                    var bytes = await GameInfoService.DownloadIconAsync(new Uri(url), ct);
                    if (!stillSaved(name)) continue;
                    Directory.CreateDirectory(AccountSessions.Root);
                    await GameInfoService.WriteBytesAtomicallyAsync(FileFor(name), bytes, ct);
                    if (stillSaved(name)) done.Add(name); else Delete(name);
                }
                catch (Exception ex) when (IsExpected(ex)) { AppLog.Write("Avatar resmi indirilemedi.", ex); }
            }
        }
        catch (Exception ex) when (IsExpected(ex)) { AppLog.Write("Avatar bilgisi alınamadı.", ex); }
        return done;
    }

    /// <summary>Kullanıcı numarası → sorulan ad.</summary>
    public static Dictionary<long, string> ReadUserIds(JsonNode? json)
    {
        var ids = new Dictionary<long, string>();
        if (json?["data"] is not JsonArray users) return ids;
        foreach (var user in users)
            if ((long?)user?["id"] is long id && (string?)user?["requestedUsername"] is { Length: > 0 } name)
                ids[id] = name;
        return ids;
    }

    /// <summary>Yalnızca hazır olan ve Roblox'un resim sunucusundan gelen adresler.</summary>
    public static Dictionary<long, string> ReadImageUrls(JsonNode? json)
    {
        var urls = new Dictionary<long, string>();
        if (json?["data"] is not JsonArray images) return urls;
        foreach (var image in images)
            if ((long?)image?["targetId"] is long id && (string?)image?["state"] == "Completed" &&
                (string?)image?["imageUrl"] is { } url && GameInfoService.IsTrustedImageUrl(url))
                urls[id] = url;
        return urls;
    }

    private static bool IsExpected(Exception ex) =>
        ex is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidDataException
            or UnauthorizedAccessException or InvalidOperationException or FormatException;
}
