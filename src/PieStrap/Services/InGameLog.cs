namespace PieStrap.Services;

/// <summary>Öndeki Roblox bir oyunun içinde mi. Sık sorulduğu için günlüğün yalnızca yeni satırları okunur.</summary>
internal sealed class InGameLog(Func<string?>? newestLog = null)
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    private readonly Func<string?> _newestLog = newestLog ?? ServerRegionService.NewestPlayerLog;
    private string? _path;
    private long _position;
    private bool _inGame;
    private DateTime _checkedUtc;

    public bool IsInGame()
    {
        if (DateTime.UtcNow - _checkedUtc < CheckEvery) return _inGame;
        _checkedUtc = DateTime.UtcNow;
        return Read();
    }

    internal bool Read()
    {
        try
        {
            var path = _newestLog();
            if (path != _path) (_path, _position, _inGame) = (path, 0, false);
            if (path is null) return _inGame;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < _position) (_position, _inGame) = (0, false);
            stream.Position = _position;
            var bytes = new byte[stream.Length - _position];
            stream.ReadExactly(bytes);
            // Yarım kalmış son satır bir sonraki okumada tamamlanır.
            var end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            _position += end;
            using var lines = new StringReader(System.Text.Encoding.UTF8.GetString(bytes, 0, end));
            _inGame = ServerRegionService.EndsInGame(lines, _inGame);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* okunamadıysa son bilinen durum kalır */ }
        return _inGame;
    }
}
