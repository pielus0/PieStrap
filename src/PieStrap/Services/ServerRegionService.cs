using System.Net;
using System.Net.Http.Json;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PieStrap.Services;

public sealed record ServerInfo(string Ip, string? PlaceId, DateTime LogTime, string LogName, string? FallbackIp = null);
public sealed record RecentPlace(string PlaceId, DateTime PlayedAt);

/// <summary>
/// Roblox'un yazdığı günlük dosyasını pasif olarak okur; istemciye, belleğine veya sürecine dokunmaz.
/// Konum (şehir/ülke) yalnızca kullanıcı izin verirse ipinfo.io'dan sorulur.
/// </summary>
public static partial class ServerRegionService
{
    private static readonly object LatestLogLock = new();
    private static LatestLogCursor? _latestLogCursor;

    private sealed class LatestLogCursor(string path, DateTime creationTimeUtc)
    {
        public string Path { get; } = path;
        public DateTime CreationTimeUtc { get; } = creationTimeUtc;
        public long ProcessedOffset { get; set; }
        public string? Udmux { get; set; }
        public string? Fallback { get; set; }
        public string? PlaceId { get; set; }
    }

    // Örnek satırlar (Bloxstrap ve topluluk belgelerinden):
    //   [FLog::Network] UDMUX Address = 128.116.4.33, Port = 62570
    //   [FLog::Output] Connecting to UDMUX server 128.116.4.33:62570, and RCC server 10.x.x.x:62570
    //   [FLog::Output] ! Joining game '<jobId>' place 1818 at 128.116.x.x
    [GeneratedRegex(@"UDMUX Address = (?<ip>\d{1,3}(?:\.\d{1,3}){3}), Port = \d+")]
    private static partial Regex UdmuxAddress();

    [GeneratedRegex(@"Connecting to UDMUX server (?<ip>\d{1,3}(?:\.\d{1,3}){3}):\d+")]
    private static partial Regex ConnectingUdmux();

    [GeneratedRegex(@"! Joining game '(?<job>[0-9a-fA-F\-]{36})' place (?<place>\d+) at (?<ip>\d{1,3}(?:\.\d{1,3}){3})")]
    private static partial Regex JoiningGame();

    [GeneratedRegex(@"Connection accepted from (?<ip>\d{1,3}(?:\.\d{1,3}){3})\|\d+")]
    private static partial Regex ConnectionAccepted();

    /// <summary>Son oynanan benzersiz oyunları Roblox'un yerel oturum günlüklerinden okur.</summary>
    public static IReadOnlyList<RecentPlace> ReadRecentPlaces(int limit = 5)
    {
        if (limit <= 0) return Array.Empty<RecentPlace>();
        var dir = AppPaths.RobloxLogsDir;
        if (!Directory.Exists(dir)) return Array.Empty<RecentPlace>();

        var result = new List<RecentPlace>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var files = new DirectoryInfo(dir).GetFiles("*.log")
            .Where(f => f.Name.Contains("_Player_", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.LastWriteTimeUtc).Take(30);

        foreach (var file in files)
        {
            var filePlaceIds = new List<string>();
            try
            {
                using var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs);
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    if (line.Length > 4000 || !line.Contains("! Joining game", StringComparison.Ordinal)) continue;
                    var match = JoiningGame().Match(line);
                    if (!match.Success) continue;
                    filePlaceIds.Add(match.Groups["place"].Value);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            // A log is read oldest-first; reverse its matches so a later teleport/join
            // in the same Roblox process appears ahead of the earlier place.
            foreach (var id in MostRecentUniqueFirst(filePlaceIds))
            {
                if (!seen.Add(id)) continue;
                result.Add(new RecentPlace(id, file.LastWriteTime));
                if (result.Count >= limit) return result;
            }
        }
        return result;
    }

    internal static IEnumerable<string> MostRecentUniqueFirst(IEnumerable<string> placeIds) =>
        placeIds.Reverse().Distinct(StringComparer.Ordinal);

    private static readonly object JoinLock = new();
    private static JoinLog? _joinLog;

    /// <summary>En son günlükteki son katılım. Genel IP henüz yazılmadıysa Ip özel adres olabilir.</summary>
    public static (string JobId, string PlaceId, string Ip, string Key)? ReadLatestJoin(DateTime minLogLastWriteUtc)
    {
        var file = PlayerLogs().FirstOrDefault();
        if (file is null || file.LastWriteTimeUtc < minLogLastWriteUtc) return null;
        lock (JoinLock)
        {
            // Oyun boyunca 2 saniyede bir bakılır; günlüğün yalnızca yeni satırları okunur.
            if (_joinLog?.Path != file.FullName) _joinLog = new JoinLog(file.FullName);
            _joinLog.ReadNew();
            var joins = _joinLog.Joins;
            if (joins.Count == 0) return null;
            // Key her katılımda değişir: aynı sunucuya tekrar giriş de yakalanır.
            var last = joins[^1];
            return (last.JobId, last.PlaceId, last.Ip, $"{file.Name}:{joins.Count}");
        }
    }

    /// <summary>Son 30 günlükten sunucu kimliği → genel IP eşlemesi (eski kayıtları tamamlamak için).</summary>
    public static Dictionary<string, string> ReadServerIps()
    {
        var result = new Dictionary<string, string>();
        foreach (var join in PlayerLogs().Take(30).SelectMany(f => { var log = new JoinLog(f.FullName); log.ReadNew(); return log.Joins; }))
            if (IsPublic(join.Ip)) result.TryAdd(join.JobId, join.Ip);
        return result;
    }

    /// <summary>Açık istemcilerden biri şu an bir oyunun içinde mi: son katılımdan sonra ana ekrana dönülmemişse evet.</summary>
    public static bool IsInGame(DateTime minLogLastWriteUtc)
    {
        foreach (var file in PlayerLogs().TakeWhile(f => f.LastWriteTimeUtc >= minLogLastWriteUtc))
        {
            try
            {
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                if (EndsInGame(reader)) return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; } // okunamıyorsa oyunda sayılır
        }
        return false;
    }

    internal static bool EndsInGame(TextReader log, bool inGame = false)
    {
        while (log.ReadLine() is { } line)
        {
            if (line.Length > 4000) continue;
            if (line.Contains("! Joining game", StringComparison.Ordinal)) inGame = true;
            else if (line.Contains("] returnToLuaApp:", StringComparison.Ordinal)) inGame = false;
        }
        return inGame;
    }

    internal static string? NewestPlayerLog() => PlayerLogs().FirstOrDefault()?.FullName;

    private static IEnumerable<FileInfo> PlayerLogs() => !Directory.Exists(AppPaths.RobloxLogsDir)
        ? Array.Empty<FileInfo>()
        : new DirectoryInfo(AppPaths.RobloxLogsDir).GetFiles("*_Player_*.log").OrderByDescending(f => f.LastWriteTimeUtc);

    /// <summary>Bir günlükteki katılımlar. Her okuma, öncekinin kaldığı satırdan sürer.</summary>
    internal sealed class JoinLog(string path)
    {
        private long _offset;

        public string Path { get; } = path;
        public List<(string JobId, string PlaceId, string Ip)> Joins { get; } = new();

        public void ReadNew()
        {
            try
            {
                using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length < _offset) { _offset = 0; Joins.Clear(); } // dosya baştan yazılmış
                if (stream.Length == _offset) return;
                stream.Position = _offset;
                var buffer = new byte[128 * 1024];
                var kept = 0; // önceki okumadan kalan yarım satır
                int read;
                while ((read = stream.Read(buffer, kept, buffer.Length - kept)) > 0)
                {
                    var data = buffer.AsSpan(0, kept + read);
                    int end, start = 0;
                    while ((end = data[start..].IndexOf((byte)'\n')) >= 0)
                    {
                        ReadLine(data.Slice(start, end));
                        start += end + 1;
                    }
                    _offset += start;
                    kept = data.Length - start;
                    if (kept == buffer.Length) { _offset += kept; kept = 0; } // satır olamayacak kadar uzun
                    else data[start..].CopyTo(buffer);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void ReadLine(ReadOnlySpan<byte> bytes)
        {
            // Satırların neredeyse hiçbiri bizi ilgilendirmez; onlar metne bile çevrilmez.
            if (bytes.Length > 4000 || bytes.IndexOf("! Joining game"u8) < 0 && bytes.IndexOf("UDMUX"u8) < 0) return;
            var line = Encoding.UTF8.GetString(bytes);
            var m = JoiningGame().Match(line);
            if (m.Success)
            {
                Joins.Add((m.Groups["job"].Value, m.Groups["place"].Value, m.Groups["ip"].Value));
                return;
            }
            // Genel sunucu adresi (UDMUX) katılım satırından sonra ayrı satırda gelir.
            var udmux = UdmuxAddress().Match(line);
            if (!udmux.Success) udmux = ConnectingUdmux().Match(line);
            if (udmux.Success && Joins.Count > 0 && IsPublic(udmux.Groups["ip"].Value))
                Joins[^1] = (Joins[^1].JobId, Joins[^1].PlaceId, udmux.Groups["ip"].Value);
        }
    }

    /// <summary>En son oyuncu günlüğündeki son sunucu bilgisini döndürür; yoksa null.</summary>
    public static ServerInfo? ReadLatest() => ReadLatest(null);

    /// <summary>Belirtilen saatten eski olmayan en son oyuncu günlüğündeki sunucu bilgisini döndürür; yoksa null.</summary>
    public static ServerInfo? ReadLatest(DateTime? minLogLastWriteUtc)
    {
        lock (LatestLogLock)
        {
            var dir = AppPaths.RobloxLogsDir;
            if (!Directory.Exists(dir))
            {
                _latestLogCursor = null;
                return null;
            }

            var file = new DirectoryInfo(dir).GetFiles("*.log")
                .Where(f => f.Name.Contains("_Player_", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            if (file is null)
            {
                _latestLogCursor = null;
                return null;
            }

            if (minLogLastWriteUtc is DateTime minUtc && file.LastWriteTimeUtc < minUtc) return null;

            var fullPath = Path.GetFullPath(file.FullName);
            if (_latestLogCursor is null ||
                !string.Equals(_latestLogCursor.Path, fullPath, StringComparison.OrdinalIgnoreCase) ||
                _latestLogCursor.CreationTimeUtc != file.CreationTimeUtc)
                _latestLogCursor = new LatestLogCursor(fullPath, file.CreationTimeUtc);

            using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < _latestLogCursor.ProcessedOffset)
                _latestLogCursor = new LatestLogCursor(fullPath, file.CreationTimeUtc);

            ReadAppendedLines(fs, _latestLogCursor);
            var chosen = _latestLogCursor.Udmux ?? _latestLogCursor.Fallback;
            var fallback = _latestLogCursor.Udmux is not null &&
                           !string.Equals(_latestLogCursor.Fallback, _latestLogCursor.Udmux, StringComparison.Ordinal)
                ? _latestLogCursor.Fallback
                : null;
            return chosen is null ? null : new ServerInfo(chosen, _latestLogCursor.PlaceId, file.LastWriteTime, file.Name, fallback);
        }
    }

    private static void ReadAppendedLines(FileStream stream, LatestLogCursor cursor)
    {
        stream.Position = cursor.ProcessedOffset;
        long bytePosition = cursor.ProcessedOffset;
        var lineBytes = new List<byte>(256);
        var discardLongLine = false;
        var buffer = new byte[8192];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                bytePosition++;
                if (buffer[i] == (byte)'\n')
                {
                    if (!discardLongLine)
                    {
                        if (lineBytes.Count > 0 && lineBytes[^1] == (byte)'\r') lineBytes.RemoveAt(lineBytes.Count - 1);
                        ProcessLatestLogLine(Encoding.UTF8.GetString(lineBytes.ToArray()), cursor);
                    }
                    lineBytes.Clear();
                    discardLongLine = false;
                    cursor.ProcessedOffset = bytePosition;
                }
                else if (!discardLongLine)
                {
                    if (lineBytes.Count >= 16_000)
                    {
                        lineBytes.Clear();
                        discardLongLine = true;
                    }
                    else lineBytes.Add(buffer[i]);
                }
            }
        }

        // Match StreamReader.ReadLine's EOF behavior for a complete final line without a newline.
        // Keep the offset at its start so later appended bytes can complete and reparse that line.
        if (!discardLongLine && lineBytes.Count > 0)
            ProcessLatestLogLine(Encoding.UTF8.GetString(lineBytes.ToArray()), cursor);
    }

    private static void ProcessLatestLogLine(string line, LatestLogCursor cursor)
    {
        if (line.Length > 4000) return;
        if (line.Contains("! Joining game", StringComparison.Ordinal))
        {
            var match = JoiningGame().Match(line);
            if (!match.Success) return;
            // New join: the previous server's UDMUX address is stale.
            cursor.Udmux = null;
            cursor.PlaceId = match.Groups["place"].Value;
            var ip = match.Groups["ip"].Value;
            cursor.Fallback = IsPublic(ip) ? ip : null;
        }
        else if (line.Contains("UDMUX", StringComparison.Ordinal))
        {
            var match = UdmuxAddress().Match(line);
            if (!match.Success) match = ConnectingUdmux().Match(line);
            if (match.Success && IsPublic(match.Groups["ip"].Value)) cursor.Udmux = match.Groups["ip"].Value;
        }
        else if (line.Contains("Connection accepted from", StringComparison.Ordinal))
        {
            var match = ConnectionAccepted().Match(line);
            if (match.Success && IsPublic(match.Groups["ip"].Value))
                cursor.Fallback ??= match.Groups["ip"].Value;
        }
    }

    /// <summary>İzin verilmişse IP'nin kabaca konumunu ipinfo.io'dan alır ("Şehir, Bölge, ÜLKE").</summary>
    public static async Task<string?> LookupAsync(string ip, HttpClient http, CancellationToken ct = default)
    {
        if (!IPAddress.TryParse(ip, out var parsed) || !IsPublic(parsed.ToString())) return null;

        var info = await http.GetFromJsonAsync<IpInfo>($"https://ipinfo.io/{parsed}/json", ct);
        if (info is null) return null;

        var parts = new[] { info.City, info.Region, info.Country }
            .Where(s => !string.IsNullOrWhiteSpace(s));
        var text = string.Join(", ", parts);
        return text.Length == 0 ? null : text;
    }

    /// <summary>Konum metninin sonundaki ISO ülke kodunu arayüz dilinde ülke adına çevirir.</summary>
    public static string? GetCountryName(string? location)
    {
        var code = GetCountryCode(location);
        if (code is null) return null;
        try { return UiLocalization.IsEnglish ? new RegionInfo(code).EnglishName : TurkishCountryName(code); }
        catch (ArgumentException) { return null; }
    }

    // RegionInfo.DisplayName Windows'ta ülkenin kendi dilindeki adını verir ("Deutschland").
    // Kültür adı ise yerelleşir: "Türkçe (Almanya)"; ülke parantezin içinden alınır.
    private static string TurkishCountryName(string code)
    {
        var region = new RegionInfo(code); // geçersiz kodda ArgumentException
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
            var name = new CultureInfo("tr-" + code).DisplayName;
            var open = name.IndexOf('(');
            return open >= 0 && name.EndsWith(')') ? name[(open + 1)..^1] : region.EnglishName;
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    public static string? GetCountryCode(string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return null;
        var code = location.Split(',').LastOrDefault()?.Trim();
        return code is { Length: 2 } && code.All(char.IsAsciiLetter) ? code.ToUpperInvariant() : null;
    }

    internal static bool IsPublic(string ip)
    {
        if (!IPAddress.TryParse(ip, out var addr)) return false;
        var b = addr.GetAddressBytes();
        if (b.Length != 4) return false;

        // Private, shared, loopback, link-local, documentation, benchmark,
        // multicast and other special-purpose IPv4 ranges are not geo-looked-up.
        return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224 ||
                 (b[0] == 100 && b[1] is >= 64 and <= 127) ||
                 (b[0] == 169 && b[1] == 254) ||
                 (b[0] == 172 && b[1] is >= 16 and <= 31) ||
                 (b[0] == 192 && b[1] == 168) ||
                 (b[0] == 192 && b[1] == 0 && b[2] == 0) ||
                 (b[0] == 192 && b[1] == 0 && b[2] == 2) ||
                 (b[0] == 192 && b[1] == 88 && b[2] == 99) ||
                 (b[0] == 198 && b[1] is 18 or 19) ||
                 (b[0] == 198 && b[1] == 51 && b[2] == 100) ||
                 (b[0] == 203 && b[1] == 0 && b[2] == 113));
    }

    private sealed record IpInfo(
        [property: JsonPropertyName("city")] string? City,
        [property: JsonPropertyName("region")] string? Region,
        [property: JsonPropertyName("country")] string? Country);
}
