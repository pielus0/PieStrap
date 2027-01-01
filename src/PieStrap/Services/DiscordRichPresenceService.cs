using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PieStrap.Services;

/// <summary>Discord yerel IPC çerçeve kodlaması ve doğrulama yardımcıları.</summary>
public static class DiscordIpcCodec
{
    public const int OpHandshake = 0;
    public const int OpFrame = 1;
    public const int OpClose = 2;
    public const int OpPing = 3;
    public const int OpPong = 4;
    public const int MaxPayloadBytes = 1_048_576;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static bool IsValidClientId(string? clientId) =>
        !string.IsNullOrWhiteSpace(clientId) &&
        clientId.Trim().Length is >= 17 and <= 20 &&
        clientId.Trim().All(char.IsAsciiDigit);

    public static byte[] EncodeFrame(int opcode, string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var payload = Encoding.UTF8.GetBytes(json);
        var frame = new byte[8 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(0, 4), opcode);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4, 4), payload.Length);
        payload.CopyTo(frame, 8);
        return frame;
    }

    public static bool TryDecodeHeader(ReadOnlySpan<byte> header, out int opcode, out int length)
    {
        opcode = 0;
        length = 0;
        if (header.Length < 8) return false;
        opcode = BinaryPrimitives.ReadInt32LittleEndian(header[..4]);
        length = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(4, 4));
        return length >= 0 && length <= MaxPayloadBytes;
    }

    public static string BuildHandshakeJson(string clientId) =>
        JsonSerializer.Serialize(new { v = 1, client_id = clientId.Trim() }, JsonOptions);

    public static string BuildSetActivityJson(
        int pid,
        string? details,
        string? state,
        long? startUnixSeconds,
        string? nonce = null,
        string? largeText = null,
        string? imageUrl = null,
        IReadOnlyList<DiscordButton>? buttons = null,
        bool detailsInMemberList = false)
    {
        var actualNonce = nonce ?? Guid.NewGuid().ToString("N");
        if (details is null && state is null)
        {
            return JsonSerializer.Serialize(new
            {
                cmd = "SET_ACTIVITY",
                args = new { pid, activity = (object?)null },
                nonce = actualNonce,
            });
        }

        object activity = new
        {
            details,
            state,
            timestamps = startUnixSeconds is long ts ? new { start = ts } : null,
            // Oyunun resmi varsa PieStrap logosu köşede durur.
            assets = new
            {
                large_image = imageUrl ?? "fstrap_icon", large_text = string.IsNullOrWhiteSpace(largeText) ? "PieStrap" : largeText,
                small_image = imageUrl is null ? null : "fstrap_icon", small_text = imageUrl is null ? null : "PieStrap",
            },
            buttons = buttons is { Count: > 0 } ? buttons.Take(2).Select(b => new { label = b.Label, url = b.Url }).ToArray() : null,
            // Üye listesinde "PieStrap" yerine oyunun adı yazar.
            status_display_type = detailsInMemberList ? 2 : (int?)null,
        };

        return JsonSerializer.Serialize(new
        {
            cmd = "SET_ACTIVITY",
            args = new { pid, activity },
            nonce = actualNonce,
        }, JsonOptions);
    }

    /// <summary>Discord isteği reddettiyse nedeni (İngilizce); kabul ettiyse null.</summary>
    public static string? ReadRefusal(string json)
    {
        try
        {
            using var reply = JsonDocument.Parse(json);
            if (reply.RootElement.ValueKind != JsonValueKind.Object ||
                !reply.RootElement.TryGetProperty("evt", out var evt) || evt.ValueKind != JsonValueKind.String || evt.GetString() != "ERROR") return null;
            return reply.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
                   data.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String && message.GetString() is { Length: > 0 } text
                ? text : "?";
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>
/// Harici bağımlılık kullanmadan Windows named pipe (discord-ipc-0..9) üzerinden Discord Rich Presence yönetir.
/// Yalnızca kullanıcı açıkça etkinleştirirse bağlanır.
/// </summary>
public sealed class DiscordRichPresenceService : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _shutdownCts = new();
    private int _disposed;
    private NamedPipeClientStream? _pipe;
    private string? _connectedClientId;
    private string? _lastActivityKey;
    private bool _hasActivePresence;
    private string? _refusedKey;

    /// <summary>Discord son kartı kabul etmediyse nedeni.</summary>
    public string? Refusal { get; private set; }
    /// <summary>Son gönderilen kart şu an profilde duruyor.</summary>
    public bool IsShown => _hasActivePresence && Refusal is null;

    public string StatusText { get; private set; } = "Devre dışı.";

    public async Task<bool> UpdatePresenceAsync(
        string clientId,
        DiscordCard card,
        CancellationToken ct = default)
    {
        if (Volatile.Read(ref _disposed) != 0) return false;
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdownCts.Token);
        ct = linkedCts.Token;
        if (!DiscordIpcCodec.IsValidClientId(clientId))
        {
            StatusText = "Geçerli bir Discord Application ID (17-20 haneli sayı) gerekli.";
            return false;
        }

        var normalizedId = clientId.Trim();
        long? startUnix = card.StartedUtc is DateTime dt
            ? new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)).ToUnixTimeSeconds()
            : null;
        var activityKey = string.Join('\u001f', normalizedId, card.Details, card.State, startUnix, card.LargeText, card.ImageUrl, card.GameInMemberList,
            string.Join('\u001f', (card.Buttons ?? []).Select(b => b.Label + b.Url)));

        try { await _gate.WaitAsync(ct); }
        catch (OperationCanceledException) when (_shutdownCts.IsCancellationRequested) { return false; }
        try
        {
            if (_pipe is { IsConnected: true } &&
                string.Equals(_connectedClientId, normalizedId, StringComparison.Ordinal) &&
                _hasActivePresence &&
                string.Equals(_lastActivityKey, activityKey, StringComparison.Ordinal))
            {
                StatusText = "Bağlı (durum Discord'da gösteriliyor).";
                return true;
            }
            // Reddedilen kart değişene kadar yeniden gönderilmez.
            if (_pipe is { IsConnected: true } && _refusedKey == activityKey) return false;

            Refusal = null;
            _refusedKey = null;
            if (!await EnsureConnectedLockedAsync(normalizedId, ct))
                return false;

            var json = DiscordIpcCodec.BuildSetActivityJson(
                Environment.ProcessId,
                card.Details,
                card.State,
                startUnix,
                largeText: card.LargeText,
                imageUrl: card.ImageUrl,
                buttons: card.Buttons,
                detailsInMemberList: card.GameInMemberList);
            if (DiscordIpcCodec.ReadRefusal(await SendAndDrainAsync(DiscordIpcCodec.OpFrame, json, ct)) is { } refusal)
            {
                AppLog.Write($"Discord durumu kabul etmedi: {refusal}");
                Refusal = refusal;
                _refusedKey = activityKey;
                return false;
            }

            _lastActivityKey = activityKey;
            _hasActivePresence = true;
            StatusText = "Bağlı (durum Discord'da gösteriliyor).";
            return true;
        }
        catch (OperationCanceledException)
        {
            if (_shutdownCts.IsCancellationRequested) return false;
            throw;
        }
        catch (Exception ex)
        {
            DisconnectLocked();
            AppLog.Write("Discord bağlantısı kesildi.", ex);
            StatusText = "Discord bağlantısı kesildi. Ayrıntılar günlük dosyasına yazıldı.";
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> TestConnectionAsync(string clientId, CancellationToken ct = default)
    {
        if (Volatile.Read(ref _disposed) != 0) return false;
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdownCts.Token);
        ct = linkedCts.Token;
        if (!DiscordIpcCodec.IsValidClientId(clientId))
        {
            StatusText = "Geçerli bir Discord Application ID (17-20 haneli sayı) gir.";
            return false;
        }

        try { await _gate.WaitAsync(ct); }
        catch (OperationCanceledException) when (_shutdownCts.IsCancellationRequested) { return false; }
        try
        {
            var ok = await EnsureConnectedLockedAsync(clientId.Trim(), ct);
            if (ok) StatusText = "Discord istemcisine bağlanıldı.";
            return ok;
        }
        catch (OperationCanceledException)
        {
            if (_shutdownCts.IsCancellationRequested) return false;
            throw;
        }
        catch (Exception ex)
        {
            DisconnectLocked();
            AppLog.Write("Discord'a bağlanılamadı.", ex);
            StatusText = "Discord'a bağlanılamadı. Ayrıntılar günlük dosyasına yazıldı.";
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearPresenceAsync(string? status = null, CancellationToken ct = default)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdownCts.Token);
        ct = linkedCts.Token;
        try { await _gate.WaitAsync(ct); }
        catch (OperationCanceledException) when (_shutdownCts.IsCancellationRequested) { return; }
        try
        {
            if (_pipe is { IsConnected: true } && _hasActivePresence)
            {
                try
                {
                    var clearJson = DiscordIpcCodec.BuildSetActivityJson(Environment.ProcessId, null, null, null);
                    await SendAndDrainAsync(DiscordIpcCodec.OpFrame, clearJson, ct);
                }
                catch
                {
                    DisconnectLocked();
                }
            }

            _hasActivePresence = false;
            _lastActivityKey = null;
            Refusal = null;
            _refusedKey = null;
            if (status is not null) StatusText = status;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DisableAsync(string status = "Devre dışı.")
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        await _gate.WaitAsync();
        try
        {
            if (_pipe is { IsConnected: true } && _hasActivePresence)
            {
                try
                {
                    var clearJson = DiscordIpcCodec.BuildSetActivityJson(Environment.ProcessId, null, null, null);
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await SendAndDrainAsync(DiscordIpcCodec.OpFrame, clearJson, cts.Token);
                }
                catch (Exception ex) { AppLog.Write("Discord RPC temizleme çerçevesi gönderilemedi.", ex); }
            }
            DisconnectLocked();
            StatusText = status;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<bool> EnsureConnectedLockedAsync(string clientId, CancellationToken ct)
    {
        if (_pipe is { IsConnected: true } && string.Equals(_connectedClientId, clientId, StringComparison.Ordinal))
            return true;

        DisconnectLocked();

        for (var i = 0; i < 10; i++)
        {
            ct.ThrowIfCancellationRequested();
            NamedPipeClientStream? candidate = null;
            try
            {
                candidate = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
                await candidate.ConnectAsync(250, ct);
                _pipe = candidate;
                candidate = null;

                var handshake = DiscordIpcCodec.BuildHandshakeJson(clientId);
                await SendAndDrainAsync(DiscordIpcCodec.OpHandshake, handshake, ct);
                _connectedClientId = clientId;
                return true;
            }
            catch (OperationCanceledException)
            {
                candidate?.Dispose();
                throw;
            }
            catch
            {
                candidate?.Dispose();
                DisconnectLocked();
            }
        }

        StatusText = "Açık bir Discord masaüstü istemcisi bulunamadı.";
        return false;
    }

    /// <summary>Çerçeveyi gönderir ve Discord'un cevabını döndürür.</summary>
    private async Task<string> SendAndDrainAsync(int opcode, string json, CancellationToken ct)
    {
        try { return await ExchangeAsync(opcode, json, ct); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Zaman aşımı iptal değildir: geç gelen cevap bir sonrakiyle karışmasın diye bağlantı yenilenir.
            throw new IOException("Discord zamanında cevap vermedi.");
        }
    }

    private async Task<string> ExchangeAsync(int opcode, string json, CancellationToken ct)
    {
        if (_pipe is null || !_pipe.IsConnected)
            throw new IOException("Discord IPC borusu bağlı değil.");

        var frame = DiscordIpcCodec.EncodeFrame(opcode, json);
        // Donmuş bir Discord gönderirken de bekletebilir; süre ikisini birden kapsar.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        await _pipe.WriteAsync(frame, timeout.Token);
        await _pipe.FlushAsync(timeout.Token);

        while (true)
        {
            var header = new byte[8];
            if (!await ReadExactAsync(_pipe, header, timeout.Token))
                throw new IOException("Discord IPC yanıtı alınamadı.");

            if (!DiscordIpcCodec.TryDecodeHeader(header, out var replyOp, out var replyLen))
                throw new InvalidDataException("Geçersiz Discord IPC çerçeve başlığı.");

            var body = new byte[replyLen];
            if (replyLen > 0 && !await ReadExactAsync(_pipe, body, timeout.Token))
                throw new IOException("Discord IPC yanıt gövdesi eksik.");

            if (replyOp == DiscordIpcCodec.OpClose)
                throw new IOException("Discord bağlantıyı kapattı (Application ID geçersiz olabilir).");
            if (replyOp != DiscordIpcCodec.OpPing) return Encoding.UTF8.GetString(body);

            // Araya giren ping cevaplanır, asıl cevap beklenmeye devam eder.
            var pong = DiscordIpcCodec.EncodeFrame(DiscordIpcCodec.OpPong, Encoding.UTF8.GetString(body));
            await _pipe.WriteAsync(pong, timeout.Token);
            await _pipe.FlushAsync(timeout.Token);
        }
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read == 0) return false;
            offset += read;
        }
        return true;
    }

    private void DisconnectLocked()
    {
        _hasActivePresence = false;
        _lastActivityKey = null;
        _connectedClientId = null;
        Refusal = null;
        _refusedKey = null;
        try { _pipe?.Dispose(); } catch (Exception ex) { AppLog.Write("Discord RPC pipe kapatılamadı.", ex); }
        _pipe = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _shutdownCts.Cancel();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_pipe is { IsConnected: true } && _hasActivePresence)
            {
                try
                {
                    var clearJson = DiscordIpcCodec.BuildSetActivityJson(Environment.ProcessId, null, null, null);
                    var frame = DiscordIpcCodec.EncodeFrame(DiscordIpcCodec.OpFrame, clearJson);
                    _pipe.Write(frame, 0, frame.Length);
                    _pipe.Flush();
                }
                catch (Exception ex) { AppLog.Write("Discord RPC kapanış temizlemesi başarısız.", ex); }
            }
            DisconnectLocked();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
            _shutdownCts.Dispose();
        }
    }
}
