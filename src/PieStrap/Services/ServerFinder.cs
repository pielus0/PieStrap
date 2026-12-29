using System.Net;
using System.Net.Http.Json;

namespace PieStrap.Services;

// Roblox'un listesindeki "ping" bilerek okunmaz: sunucudaki oyuncuların ortalamasıdır. Herkesin Brezilyalı olduğu
// Brezilya sunucusunda 23 ms yazar, Türkiye'den giren 280 ms alır.
/// <param name="Fps">Sunucunun kendi hızı; sağlıklı bir sunucuda 60'a yakındır.</param>
public sealed record PublicServer(string Id, int Playing, int MaxPlayers, double? Fps = null);

internal enum ServerSort { Most, Fewest, Closest }

internal enum ServerListState { Ready, SlowDown, Failed }

/// <summary>Bir oyunun herkese açık sunucularını Roblox'un kendi listesinden okur.</summary>
internal static class ServerFinder
{
    /// <summary>Bunun altında oyun gözle görülür biçimde takılır.</summary>
    public const double SlowFps = 45;

    private sealed record Page(List<PublicServer>? Data, string? NextPageCursor);

    /// <summary>
    /// En dolu ve en boş 100'er sunucuyu getirir. Büyük oyunlarda on binlerce sunucu olabilir ve Roblox art arda
    /// istekleri keser; bu iki uç, bütün sıralamalara yetecek çeşitliliği iki istekle verir.
    /// </summary>
    public static async Task<(ServerListState State, List<PublicServer> Servers)> FetchAsync(HttpClient http, string placeId, CancellationToken ct = default)
    {
        var servers = new Dictionary<string, PublicServer>(StringComparer.Ordinal);
        var state = ServerListState.Ready;
        foreach (var order in new[] { "Desc", "Asc" })
        {
            try
            {
                using var response = await http.GetAsync(
                    $"https://games.roblox.com/v1/games/{placeId}/servers/Public?sortOrder={order}&excludeFullGames=true&limit=100", ct);
                if (!response.IsSuccessStatusCode)
                {
                    state = response.StatusCode == HttpStatusCode.TooManyRequests ? ServerListState.SlowDown : ServerListState.Failed;
                    break;
                }
                var page = await response.Content.ReadFromJsonAsync<Page>(ct);
                foreach (var server in page?.Data ?? new())
                    if (Guid.TryParse(server.Id, out _) && server.MaxPlayers > 0 && server.Playing < server.MaxPlayers) servers.TryAdd(server.Id, server);
                if (page?.NextPageCursor is null) break; // hepsi tek sayfaya sığdı
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
            {
                AppLog.Write("Sunucu listesi alınamadı.", ex);
                state = ServerListState.Failed;
                break;
            }
        }
        // Yarısı geldiyse eldekini göstermek hata göstermekten iyidir.
        return (servers.Count > 0 ? ServerListState.Ready : state, servers.Values.ToList());
    }

    public static IEnumerable<PublicServer> Sort(IEnumerable<PublicServer> servers, ServerSort sort, Func<PublicServer, double>? distance = null) => (sort switch
    {
        ServerSort.Fewest => servers.OrderBy(s => s.Playing),
        ServerSort.Closest when distance is not null => servers.OrderBy(distance).ThenByDescending(s => s.Playing),
        _ => servers.OrderByDescending(s => s.Playing),
    }).ThenByDescending(s => s.Fps ?? 0);
}
