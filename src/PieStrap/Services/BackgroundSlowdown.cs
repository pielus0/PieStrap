using System.ComponentModel;
using System.Diagnostics;

namespace PieStrap.Services;

/// <summary>
/// Roblox arkadayken ona ayrılan işlemci payını, kare sayısı hedefe inene kadar azaltır. Önde olduğu an sınır kalkar.
/// Kareler sayılamıyorsa pay yalnızca tahminle ayarlanır.
/// </summary>
internal sealed class BackgroundSlowdown : IDisposable
{
    internal static readonly TimeSpan AwayBefore = TimeSpan.FromSeconds(5), LoadingTime = TimeSpan.FromSeconds(45);
    /// <summary>Bütün işlemcinin yüzdesi. Daha azı, çok çekirdekli bilgisayarda oyunun bağlantısını koparabilecek kadar küçük kalır.</summary>
    internal const double SmallestShare = 1;
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

    private sealed class Client
    {
        public TimeSpan? Cpu;
        public DateTime MeasuredUtc;
        /// <summary>Öndeyken kullandığı işlemci yüzdesi (bütün çekirdekler üzerinden).</summary>
        public double? Usual;
        public DateTime? AwaySince, InGameSince;
        public ProcessSlowdown? Slowdown;
        public bool Refused;
        public double ShareNow;
        public long? Frames;
        public DateTime FramesUtc;
        /// <summary>Son ölçülen ortalama; öndeyken normal hız, arkadayken düşürülmüş hız.</summary>
        public double? Fps;
    }

    private readonly Dictionary<int, Client> _clients = new();

    /// <param name="Fps">Yavaşlatılan Roblox'un ölçülen FPS'i; henüz ölçülmediyse null.</param>
    /// <param name="Away">Karelerini saymaya değer, arkada bekleyen işlem.</param>
    public sealed record Status(bool Active, bool Refused, double? Fps, int? Away);

    private volatile Status _status = new(false, false, null, null);
    /// <summary>Son güncellemenin özeti. İstemci listesi başka iş parçacığında değişirken arayüz yalnızca bunu okur.</summary>
    public Status Now => _status;

    private void Publish(DateTime now)
    {
        var slowed = _clients.Values.FirstOrDefault(c => c.Slowdown is not null);
        _status = new(slowed is not null, _clients.Values.Any(c => c.Refused), slowed?.Fps,
            _clients.Where(c => c.Value.AwaySince is { } since && now - since >= AwayBefore && !c.Value.Refused).Select(c => (int?)c.Key).FirstOrDefault());
    }

    internal static bool ShouldSlow(double? usual, TimeSpan away, TimeSpan inGame) => usual is > 0 && away >= AwayBefore && inGame >= LoadingTime;

    /// <summary>İlk pay; öndeki FPS bilinmiyorsa 60 sayılır.</summary>
    internal static double FirstShare(double usual, double? usualFps, int target) =>
        Math.Clamp(usual * target / Math.Max(usualFps ?? 60, target), SmallestShare, 100);

    /// <summary>Ölçülen FPS'e göre yeni pay. Kareler kesik kesik geldiği için her adım sınırlıdır.</summary>
    internal static double NextShare(double share, double fps, int target)
    {
        if (fps > target * 0.8 && fps < target * 1.2) return share;
        return Math.Clamp(share * Math.Clamp(target / Math.Max(fps, 0.5), 0.4, 1.5), SmallestShare, 100);
    }

    /// <param name="front">Öndeki pencerenin işlemi.</param>
    /// <param name="inGame">İstemci bir oyunun içinde mi; ana ekranda ve yüklenirken yavaşlatılmaz.</param>
    public void Update(DateTime now, int front, int target, Func<DateTime, bool> inGame, (int ProcessId, long Frames)? counted = null)
    {
        var running = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
            using (process)
                try
                {
                    running.Add(process.Id);
                    if (!_clients.TryGetValue(process.Id, out var client)) _clients[process.Id] = client = new Client();
                    Follow(client, process, now, front, target, inGame, counted is { } c && c.ProcessId == process.Id ? c.Frames : null);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { } // bu arada kapandı
        foreach (var gone in _clients.Keys.Where(id => !running.Contains(id)).ToList())
        {
            _clients[gone].Slowdown?.Dispose();
            _clients.Remove(gone);
        }
        Publish(now);
    }

    private static void Follow(Client client, Process process, DateTime now, int front, int target, Func<DateTime, bool> inGame, long? frames)
    {
        if (process.Id == front)
        {
            if (client.Slowdown is not null) { Release(client); client.Frames = null; client.Fps = null; }
            client.AwaySince = null;
            if (Measure(client, now, frames) is { } usualFps) client.Fps = usualFps;
            var cpu = process.TotalProcessorTime;
            if (client.Cpu is { } before && (now - client.MeasuredUtc).TotalSeconds is > 0.5 and < 10 and var seconds)
            {
                var share = (cpu - before).TotalSeconds / seconds / Environment.ProcessorCount * 100;
                client.Usual = client.Usual is { } usual ? usual * 0.8 + share * 0.2 : share;
            }
            (client.Cpu, client.MeasuredUtc) = (cpu, now);
            if (inGame(process.StartTime.ToUniversalTime())) client.InGameSince ??= now; else client.InGameSince = null;
            return;
        }

        client.Cpu = null;
        client.AwaySince ??= now;
        if (inGame(process.StartTime.ToUniversalTime())) client.InGameSince ??= now; else client.InGameSince = null;
        if (client.Refused || !ShouldSlow(client.Usual, now - client.AwaySince.Value, client.InGameSince is { } since ? now - since : TimeSpan.Zero)) { Release(client); return; }
        try
        {
            if (client.Slowdown is null)
            {
                client.Slowdown = ProcessSlowdown.Attach(process.Id);
                client.ShareNow = FirstShare(client.Usual!.Value, client.Fps, target);
                client.Slowdown.Limit(client.ShareNow);
                (client.Frames, client.FramesUtc, client.Fps) = (frames, now, null);
            }
            else if (Measure(client, now, frames) is { } fps)
            {
                client.Fps = fps;
                client.ShareNow = NextShare(client.ShareNow, fps, target);
                client.Slowdown.Limit(client.ShareNow);
            }
        }
        catch (Win32Exception ex)
        {
            Release(client);
            client.Refused = true; // aynı istemcide yeniden denenmez
            AppLog.Write("Roblox arkadayken yavaşlatılamadı.", ex);
        }
    }

    /// <summary>Son okumadan bu yana ortalama FPS; yeterince zaman geçmediyse null.</summary>
    private static double? Measure(Client client, DateTime now, long? frames)
    {
        if (frames is null) { client.Frames = null; return null; }
        var since = now - client.FramesUtc;
        if (client.Frames is not { } before || frames < before || since > TimeSpan.FromSeconds(15)) { (client.Frames, client.FramesUtc) = (frames, now); return null; }
        if (since < Settle) return null;
        (client.Frames, client.FramesUtc) = (frames, now);
        return (frames.Value - before) / since.TotalSeconds;
    }

    private static void Release(Client client)
    {
        client.Slowdown?.Dispose();
        client.Slowdown = null;
    }

    /// <summary>Bütün sınırları hemen kaldırır; ölçülenler kalır.</summary>
    public void ReleaseAll()
    {
        foreach (var client in _clients.Values) { Release(client); client.AwaySince = null; }
        Publish(DateTime.UtcNow);
    }

    public void Dispose() => ReleaseAll();

    /// <summary>PieStrap beklenmedik kapandıysa Roblox yavaş kalmış olabilir.</summary>
    public static void RecoverAll()
    {
        foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
            using (process) ProcessSlowdown.Recover(process.Id);
    }
}
