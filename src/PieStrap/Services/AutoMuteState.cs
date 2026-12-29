namespace PieStrap.Services;

/// <summary>
/// Hangi Roblox'u bizim susturduğumuzu tutar; kullanıcının kendi kapattığı ses açılmaz.
/// Windows sessizliği uygulama başına hatırlar: Roblox sessizken kapanırsa bir sonraki açılışta da sessiz başlar.
/// <see cref="Pending"/> bu yüzden ayarlara yazılır ve borç yeni açılan Roblox'ta kapatılır.
/// </summary>
internal sealed class AutoMuteState(bool pending)
{
    private sealed class Client { public bool Ours, Away; }

    private readonly Dictionary<int, Client> _clients = new();
    private bool _leftover = pending;

    /// <summary>Bizim susturduğumuz ve henüz açmadığımız bir ses var.</summary>
    public bool Pending => _leftover || _clients.Values.Any(c => c.Ours);

    /// <param name="running">Çalışan Roblox işlemleri.</param>
    /// <param name="muted">Ses oturumu olan işlemler ve şu an sessiz olup olmadıkları.</param>
    /// <param name="isAway">Bu Roblox şu an sessiz olmalı mı.</param>
    /// <returns>Değişmesi gereken işlemler; true: sustur, false: sesi aç.</returns>
    public Dictionary<int, bool> Next(IReadOnlySet<int> running, IReadOnlyDictionary<int, bool> muted, Func<int, bool> isAway)
    {
        foreach (var gone in _clients.Keys.Where(id => !running.Contains(id)).ToList())
        {
            _leftover |= _clients[gone].Ours;
            _clients.Remove(gone);
        }

        var changes = new Dictionary<int, bool>();
        var leftover = _leftover;
        foreach (var (id, isMuted) in muted)
        {
            var away = isAway(id);
            if (!_clients.TryGetValue(id, out var client))
            {
                _clients[id] = client = new Client { Ours = isMuted && leftover };
                _leftover = false;
            }
            if (away && !client.Away && !isMuted) { client.Ours = true; changes[id] = true; }
            else if (!away && client.Ours)
            {
                client.Ours = false;
                if (isMuted) changes[id] = false;
            }
            client.Away = away;
        }
        return changes;
    }
}
