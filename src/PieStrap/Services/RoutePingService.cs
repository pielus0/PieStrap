using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;

namespace PieStrap.Services;

/// <param name="Approximate">Sunucu yerine yoldaki son yönlendiriciden ölçüldü.</param>
public readonly record struct PingReading(int Ms, bool Approximate);

/// <summary>
/// Roblox'un sunucu adresleri çoğunlukla ICMP yankısına cevap vermez. O durumda paketin ömrü (TTL) kısaltılıp
/// sunucuya giden yolda cevap veren son yönlendiricinin süresi ölçülür; bu, gerçek değerin yaklaşığıdır.
/// </summary>
public sealed class RoutePingService
{
    private const int DirectTtl = 128;
    private const int MaxHops = 24;
    private const int Rounds = 3;
    private const int TimeoutMs = 1000;
    private static readonly byte[] Payload = new byte[32];

    private string? _ip;
    private readonly Queue<int> _ttls = new(); // en uzaktan yakına denenecek adımlar
    private int _misses;
    private DateTime _nextDiscoveryUtc;

    public async Task<PingReading?> MeasureAsync(string? ip)
    {
        if (ip is null || !IPAddress.TryParse(ip, out var address)) return null;
        if (_ip != ip) { _ip = ip; _ttls.Clear(); _misses = 0; _nextDiscoveryUtc = DateTime.MinValue; }

        if (_ttls.Count == 0)
        {
            if (DateTime.UtcNow < _nextDiscoveryUtc) return null;
            _nextDiscoveryUtc = DateTime.UtcNow.AddSeconds(30);
            var found = await SendAsync(address, DirectTtl) is not null ? [DirectTtl] : await FindLastHopsAsync(address);
            if (_ip != ip) return null; // Beklerken sunucu değişti.
            foreach (var hop in found) _ttls.Enqueue(hop);
            if (found.Count == 0) return null;
        }

        var ttl = _ttls.Peek();
        var ms = await SendAsync(address, ttl);
        if (_ip != ip) return null;
        if (ms is null)
        {
            // Adım sustuysa bir yakınına geç; hiçbiri kalmazsa yol yeniden aranır.
            if (++_misses >= 3) { _ttls.Dequeue(); _misses = 0; }
            return null;
        }
        _misses = 0;
        return new PingReading(ms.Value, ttl != DirectTtl);
    }

    /// <summary>
    /// Cevap veren yönlendiriciler, sunucuya en yakından başlayarak. En uzağın 3 adımdan gerisindekiler alınmaz:
    /// sunucudan uzaklaştıkça ölçüm gerçekte olduğundan düşük çıkar.
    /// </summary>
    internal static IReadOnlyList<int> PickHops(IEnumerable<(int Ttl, string Address)> replies)
    {
        var hops = replies.Where(r => ServerRegionService.IsPublic(r.Address)).Select(r => r.Ttl)
            .Distinct().OrderDescending().ToList();
        return hops.Where(ttl => ttl >= hops[0] - 3).ToList();
    }

    private static async Task<IReadOnlyList<int>> FindLastHopsAsync(IPAddress address)
    {
        var replies = await Task.WhenAll(Enumerable.Range(0, Rounds * MaxHops).Select(async i =>
        {
            var ttl = i % MaxHops + 1;
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(address, TimeoutMs, Payload, new PingOptions(ttl, true));
                return reply.Status == IPStatus.TtlExpired ? (Ttl: ttl, Address: reply.Address.ToString()) : (Ttl: 0, Address: "");
            }
            catch (PingException) { return (Ttl: 0, Address: ""); }
        }));
        return PickHops(replies.Where(r => r.Ttl > 0));
    }

    // .NET, TtlExpired cevabında süreyi 0 döndürür. Süre arka planda ölçülür ki arayüzün yükü sonuca eklenmesin.
    private static Task<int?> SendAsync(IPAddress address, int ttl) => Task.Run<int?>(() =>
    {
        try
        {
            using var ping = new Ping();
            var watch = Stopwatch.StartNew();
            var reply = ping.Send(address, TimeoutMs, Payload, new PingOptions(ttl, true));
            watch.Stop();
            var expected = ttl == DirectTtl ? IPStatus.Success : IPStatus.TtlExpired;
            return reply.Status == expected ? (int)Math.Round(watch.Elapsed.TotalMilliseconds) : null;
        }
        catch (PingException) { return null; }
    });
}
