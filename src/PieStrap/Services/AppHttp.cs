using System.Net.Http.Headers;

namespace PieStrap.Services;

/// <summary>Paylaşılan HttpClient örnekleri (soket tükenmesini ve gereksiz TLS el sıkışmasını önler).</summary>
internal static class AppHttp
{
    public static HttpClient Shared { get; } = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(10),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        return client;
    }
}
