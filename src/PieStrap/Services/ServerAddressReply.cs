using System.Net;
using System.Text.Json;

namespace PieStrap.Services;

internal enum ServerAddressState { Found, Unavailable, SlowDown, SignedOut, Failed }

/// <summary>"Bu sunucunun adresi ne?" sorusuna Roblox'un cevabı. Cevaptaki giriş bilgileri hiç alınmaz, yalnızca adres okunur.</summary>
internal readonly record struct ServerAddressReply(ServerAddressState State, string? Ip = null, string Detail = "")
{
    /// <param name="json">Sayfadaki betiğin döndürdüğü {"http":200,"status":2,"address":"..."}.</param>
    public static ServerAddressReply Parse(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(json ?? "");
            var root = document.RootElement;
            int? Number(string name) => root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;
            var (http, status) = (Number("http"), Number("status"));
            var detail = $"http {http?.ToString() ?? "-"}, status {status?.ToString() ?? "-"}";
            if (http == (int)HttpStatusCode.TooManyRequests) return new(ServerAddressState.SlowDown, null, detail);
            if (http == (int)HttpStatusCode.Unauthorized) return new(ServerAddressState.SignedOut, null, detail);
            if (http != (int)HttpStatusCode.OK) return new(ServerAddressState.Failed, null, detail);
            var ip = root.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.String ? address.GetString() : null;
            // 200 ama adres yok: sunucu dolmuş, kapanmış veya hesaba kapalı.
            return IPAddress.TryParse(ip, out var parsed) && ServerRegionService.IsPublic(parsed.ToString())
                ? new(ServerAddressState.Found, parsed.ToString(), detail) : new(ServerAddressState.Unavailable, null, detail);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return new(ServerAddressState.Failed, null, "unreadable reply"); }
    }
}
