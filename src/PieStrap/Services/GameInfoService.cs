using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Net;
using System.Net.Sockets;
using System.Collections.Concurrent;
using System.Net.Http.Json;

namespace PieStrap.Services;

public sealed record GameInfo(string? Name, string? IconPath);

/// <summary>
/// Oyun adı ve simgesini Roblox'un herkese açık API'lerinden (çerez/hesap gerekmez) alır ve diske önbelleğe yazar.
/// Varsayılan olarak ağa çıkar; ayardan kapatılabilir. CDN adresleri DNS-over-HTTPS ile çözülür; önbellek her zaman okunur.
/// Adresler: apis.roblox.com, games.roblox.com, thumbnails.roblox.com ve simgenin kendisi için *.rbxcdn.com.
/// </summary>
public sealed class GameInfoService
{
    private const int MaxIconBytes = 2_000_000;
    // Güncellemelerde ad ve simge sık değişir: her açılışta ve saatte bir yenilenir.
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(1);
    private static readonly DateTimeOffset StartedAtUtc = DateTimeOffset.UtcNow;

    private static bool IsFresh(DateTimeOffset cachedAt) =>
        cachedAt >= StartedAtUtc.AddSeconds(-5) && DateTimeOffset.UtcNow - cachedAt < CacheTtl;
    private static readonly ConcurrentDictionary<string, (IPAddress[] Addresses, DateTimeOffset Expires)> DnsCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HttpClient DnsOverHttpsClient = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly HttpClient CdnClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        ConnectCallback = ConnectCdnViaDohAsync,
    }) { Timeout = TimeSpan.FromSeconds(15) };

    private readonly HttpClient _http;
    private readonly string _cacheDir;
    private readonly string _namesFile;
    // Servis birçok yerde kısa ömürlü kurulur; adlar her seferinde diskten okunmasın ve biri ötekinin yazdığını ezmesin diye klasör başına tek liste vardır.
    private static readonly ConcurrentDictionary<string, Lazy<Dictionary<string, CachedNameEntry>>> Stores = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CachedNameEntry> _names;
    private object _namesLock => _names;

    private sealed record CachedNameEntry(string Name, DateTimeOffset CachedAtUtc, string? Root = null);

    private sealed record DnsResponse(
        [property: JsonPropertyName("Status")] int Status,
        [property: JsonPropertyName("Answer")] DnsAnswer[]? Answers);

    private sealed record DnsAnswer(
        [property: JsonPropertyName("type")] int Type,
        [property: JsonPropertyName("TTL")] int Ttl,
        [property: JsonPropertyName("data")] string Data);

    public GameInfoService(HttpClient http, string? cacheDir = null)
    {
        _http = http;
        _cacheDir = cacheDir ?? Path.Combine(AppPaths.BaseDir, "cache");
        _namesFile = Path.Combine(_cacheDir, "game-names.json");
        _names = Stores.GetOrAdd(Path.GetFullPath(_namesFile), file => new(() => LoadNames(file))).Value;
        lock (_namesLock)
            foreach (var (place, entry) in _names) GamePlaces.Learn(place, entry.Root);
    }

    private string IconFile(string placeId) => Path.Combine(_cacheDir, $"icon-{placeId}.png");

    public GameInfo GetCached(string placeId)
    {
        if (!IsValidPlaceId(placeId)) return new GameInfo(null, null);
        string? name;
        lock (_namesLock)
        {
            name = _names.TryGetValue(placeId, out var entry) ? entry.Name : null;
        }
        var icon = IconFile(placeId);
        return new GameInfo(name, File.Exists(icon) ? icon : null);
    }

    public bool NeedsRefresh(string placeId)
    {
        if (!IsValidPlaceId(placeId)) return false;
        bool nameFresh;
        lock (_namesLock)
        {
            nameFresh = _names.TryGetValue(placeId, out var entry) && IsFresh(entry.CachedAtUtc);
        }
        var icon = IconFile(placeId);
        var iconFresh = File.Exists(icon) && IsFresh(File.GetLastWriteTimeUtc(icon));
        return !nameFresh || !iconFresh;
    }

    /// <summary>Önbellekte eksik veya süresi dolmuş olanı Roblox'tan alır. Başarısızlık sessizdir (günlüğe yazılır, uygulama bozulmaz).</summary>
    public async Task<GameInfo> FetchAsync(string placeId, CancellationToken ct = default)
    {
        if (!IsValidPlaceId(placeId)) return new GameInfo(null, null);
        var results = await FetchManyAsync(new[] { placeId }, ct);
        return results.TryGetValue(placeId, out var info) ? info : GetCached(placeId);
    }

    /// <summary>Birden fazla place numarası için oyun adı ve simgelerini toplu/paralel biçimde getirir.</summary>
    public async Task<Dictionary<string, GameInfo>> FetchManyAsync(IEnumerable<string> placeIds, CancellationToken ct = default)
    {
        var ids = placeIds.Where(IsValidPlaceId).Distinct(StringComparer.Ordinal).ToList();
        var result = new Dictionary<string, GameInfo>(StringComparer.Ordinal);
        if (ids.Count == 0) return result;

        var needName = new List<string>();
        var needIcon = new List<string>();

        foreach (var id in ids)
        {
            bool nameFresh;
            lock (_namesLock)
            {
                nameFresh = _names.TryGetValue(id, out var entry) && IsFresh(entry.CachedAtUtc);
            }
            if (!nameFresh) needName.Add(id);

            var icon = IconFile(id);
            if (!File.Exists(icon) || !IsFresh(File.GetLastWriteTimeUtc(icon)))
                needIcon.Add(id);
        }

        await Task.WhenAll(
            FetchNamesBatchAsync(needName, ct),
            FetchIconsBatchAsync(needIcon, ct));

        foreach (var id in ids)
            result[id] = GetCached(id);

        return result;
    }

    private async Task FetchNamesBatchAsync(List<string> placeIds, CancellationToken ct)
    {
        if (placeIds.Count == 0) return;

        var placeToUniverse = new ConcurrentDictionary<string, long>(StringComparer.Ordinal);
        await Parallel.ForEachAsync(
            placeIds,
            new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = ct },
            async (placeId, token) =>
            {
                try
                {
                    var uni = await GetJsonAsync($"https://apis.roblox.com/universes/v1/places/{placeId}/universe", token);
                    var universeId = (long?)(uni?["universeId"] ?? uni?["UniverseId"]);
                    if (universeId is long u) placeToUniverse[placeId] = u;
                }
                catch (Exception ex) when (IsNetworkOrParse(ex))
                {
                    AppLog.Write($"Oyun universe bilgisi alınamadı (place {placeId})", ex);
                }
            });

        if (placeToUniverse.IsEmpty) return;

        try
        {
            var universeIds = placeToUniverse.Values.Distinct().ToList();
            var games = await GetJsonAsync($"https://games.roblox.com/v1/games?universeIds={string.Join(",", universeIds)}", ct);
            if (games?["data"] is not JsonArray arr) return;

            var namesByUniverse = new Dictionary<long, (string Name, string? Root)>();
            foreach (var item in arr)
            {
                var uid = (long?)item?["id"];
                var name = (string?)item?["name"];
                if (uid is long u && !string.IsNullOrWhiteSpace(name))
                    namesByUniverse[u] = (name.Trim(), item?["rootPlaceId"]?.ToString());
            }

            if (namesByUniverse.Count == 0) return;

            var now = DateTimeOffset.UtcNow;
            var changed = false;
            lock (_namesLock)
            {
                foreach (var (placeId, uid) in placeToUniverse)
                {
                    if (!namesByUniverse.TryGetValue(uid, out var game)) continue;
                    _names[placeId] = new CachedNameEntry(game.Name, now, game.Root);
                    GamePlaces.Learn(placeId, game.Root);
                    // Listede giriş bölümü görünür; adı hemen hazır olsun.
                    if (game.Root is { } root && IsValidPlaceId(root)) _names[root] = new CachedNameEntry(game.Name, now, root);
                    changed = true;
                }
            }
            if (changed) SaveNames();
        }
        catch (Exception ex) when (IsNetworkOrParse(ex))
        {
            AppLog.Write("Oyun adları toplu alınamadı", ex);
        }
    }

    private async Task FetchIconsBatchAsync(List<string> placeIds, CancellationToken ct)
    {
        if (placeIds.Count == 0) return;

        var urlsByPlace = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var thumbs = await GetJsonAsync(
                $"https://thumbnails.roblox.com/v1/places/gameicons?placeIds={string.Join(",", placeIds)}&returnPolicy=PlaceHolder&size=128x128&format=Png&isCircular=false", ct);
            if (thumbs?["data"] is JsonArray arr)
            {
                foreach (var item in arr)
                {
                    var targetId = item?["targetId"]?.ToString();
                    var url = (string?)item?["imageUrl"];
                    if (targetId is not null && IsValidPlaceId(targetId) && url is not null && IsTrustedImageUrl(url))
                        urlsByPlace[targetId] = url;
                }
            }
        }
        catch (Exception ex) when (IsNetworkOrParse(ex))
        {
            AppLog.Write("Oyun simge adresleri toplu alınamadı", ex);
            return;
        }

        if (urlsByPlace.Count == 0) return;

        Directory.CreateDirectory(_cacheDir);
        await Parallel.ForEachAsync(
            urlsByPlace,
            new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = ct },
            async (kv, token) =>
            {
                try
                {
                    var bytes = await DownloadIconAsync(new Uri(kv.Value), token);
                    if (bytes.Length > 0)
                        await WriteBytesAtomicallyAsync(IconFile(kv.Key), bytes, token);
                }
                catch (Exception ex) when (IsNetworkOrParse(ex))
                {
                    AppLog.Write($"Oyun simgesi alınamadı (place {kv.Key})", ex);
                }
            });
    }

    private static readonly ConcurrentDictionary<string, (string? Url, DateTimeOffset Until)> IconUrls = new(StringComparer.Ordinal);

    /// <summary>Oyun simgesinin herkese açık adresi; Discord resmi bu adresten kendisi alır. Bulunamazsa beş dakika sonra yeniden sorulur.</summary>
    public async Task<string?> GetIconUrlAsync(string placeId, CancellationToken ct = default)
    {
        if (!IsValidPlaceId(placeId)) return null;
        if (IconUrls.TryGetValue(placeId, out var known) && known.Until > DateTimeOffset.UtcNow) return known.Url;
        string? url = null;
        try
        {
            var reply = await GetJsonAsync(
                $"https://thumbnails.roblox.com/v1/places/gameicons?placeIds={placeId}&returnPolicy=PlaceHolder&size=512x512&format=Png&isCircular=false", ct);
            url = (string?)(reply?["data"] as JsonArray)?.FirstOrDefault()?["imageUrl"];
            if (url is not null && !IsTrustedImageUrl(url)) url = null;
        }
        catch (Exception ex) when (IsNetworkOrParse(ex)) { AppLog.Write($"Oyun simgesinin adresi alınamadı (place {placeId})", ex); }
        IconUrls[placeId] = (url, DateTimeOffset.UtcNow + (url is null ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(6)));
        return url;
    }

    private static bool IsValidPlaceId(string id) =>
        id.Length is > 0 and <= 20 && id.All(char.IsAsciiDigit);

    // Simge adresi yalnızca Roblox'un CDN alan adlarından kabul edilir.
    internal static bool IsTrustedImageUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        u.Scheme == Uri.UriSchemeHttps &&
        u.Host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase);

    internal static async Task<byte[]> DownloadIconAsync(Uri uri, CancellationToken ct)
    {
        using var response = await CdnClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length > MaxIconBytes)
            throw new InvalidDataException("Oyun simgesi beklenenden büyük.");

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxIconBytes)
                throw new InvalidDataException("Oyun simgesi beklenenden büyük.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        var bytes = buffer.ToArray();
        byte[] pngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        if (bytes.Length < pngSignature.Length || !bytes.AsSpan(0, pngSignature.Length).SequenceEqual(pngSignature))
            throw new InvalidDataException("Roblox CDN geçerli bir PNG simgesi döndürmedi.");
        return bytes;
    }

    private static async ValueTask<Stream> ConnectCdnViaDohAsync(
        SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var host = context.DnsEndPoint.Host;
        if (!host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("Görsel isteği beklenmeyen bir sunucuya yönlendirildi.");

        var addresses = await ResolveCdnAddressesAsync(host, ct);
        Exception? lastError = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException)
            {
                socket.Dispose();
                lastError = ex;
                ct.ThrowIfCancellationRequested();
            }
        }

        throw new HttpRequestException($"{host} için CDN bağlantısı kurulamadı.", lastError);
    }

    private static async Task<IPAddress[]> ResolveCdnAddressesAsync(string host, CancellationToken ct)
    {
        if (DnsCache.TryGetValue(host, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
            return cached.Addresses;

        Exception? lastError = null;
        foreach (var url in new[]
                 {
                     $"https://dns.google/resolve?name={Uri.EscapeDataString(host)}&type=A",
                     $"https://cloudflare-dns.com/dns-query?name={Uri.EscapeDataString(host)}&type=A",
                 })
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Accept.ParseAdd("application/dns-json");
                using var response = await DnsOverHttpsClient.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                var result = await response.Content.ReadFromJsonAsync<DnsResponse>(cancellationToken: ct);
                var answers = result?.Answers ?? Array.Empty<DnsAnswer>();
                var addresses = answers
                    .Where(a => a.Type == 1 && IPAddress.TryParse(a.Data, out _))
                    .Select(a => IPAddress.Parse(a.Data))
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && ServerRegionService.IsPublic(a.ToString()))
                    .Distinct()
                    .ToArray();
                if (result?.Status != 0 || addresses.Length == 0)
                    throw new InvalidDataException("DNS-over-HTTPS yanıtında kullanılabilir CDN adresi yok.");

                var ttl = answers.Where(a => a.Type == 1).Select(a => a.Ttl).DefaultIfEmpty(30).Min();
                DnsCache[host] = (addresses, DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(ttl, 5, 300)));
                return addresses;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException)
            {
                lastError = ex;
                if (ct.IsCancellationRequested) ct.ThrowIfCancellationRequested();
            }
        }

        throw new HttpRequestException("CDN adresi Google/Cloudflare DNS-over-HTTPS ile çözümlenemedi.", lastError);
    }

    internal static async Task WriteBytesAtomicallyAsync(string path, byte[] bytes, CancellationToken ct)
    {
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(tempPath, bytes, ct);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private static void WriteTextAtomically(string path, string content)
    {
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tempPath, content);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private static bool IsNetworkOrParse(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or JsonException or InvalidCastException
            or FormatException or IOException or InvalidOperationException;

    private async Task<JsonNode?> GetJsonAsync(string url, CancellationToken ct)
    {
        var text = await _http.GetStringAsync(url, ct);
        return JsonNode.Parse(text);
    }

    private static Dictionary<string, CachedNameEntry> LoadNames(string file)
    {
        var result = new Dictionary<string, CachedNameEntry>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(file)) return result;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    var legacyName = prop.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(legacyName))
                        result[prop.Name] = new CachedNameEntry(legacyName, DateTimeOffset.MinValue);
                }
                else if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    var name = prop.Value.TryGetProperty("Name", out var n) ? n.GetString() : null;
                    var cachedAt = prop.Value.TryGetProperty("CachedAtUtc", out var c) && c.TryGetDateTimeOffset(out var dt)
                        ? dt
                        : DateTimeOffset.MinValue;
                    if (!string.IsNullOrWhiteSpace(name))
                        result[prop.Name] = new CachedNameEntry(name, cachedAt, prop.Value.TryGetProperty("Root", out var r) ? r.GetString() : null);
                }
            }
        }
        catch { /* bozuk önbellek: yok say */ }
        return result;
    }

    private void SaveNames()
    {
        try
        {
            Directory.CreateDirectory(_cacheDir);
            string json;
            lock (_namesLock)
            {
                json = JsonSerializer.Serialize(_names);
            }
            WriteTextAtomically(_namesFile, json);
        }
        catch { /* önbellek yazılamazsa sorun değil */ }
    }
}
