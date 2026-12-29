using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using PieStrap.Services;

namespace PieStrap;

/// <summary>
/// Kayıtlı hesabın kendi oturumuyla roblox.com'u ekran dışında açar ve sunucuların adresini sorar.
/// Roblox bu bilgiyi yalnızca giriş yapmış hesaba verir. PieStrap çerezi okumaz; isteği sayfanın kendisi gönderir.
/// </summary>
internal sealed class ServerAddressWindow : Window
{
    private const string Endpoint = "https://gamejoin.roblox.com/v1/join-game-instance";

    // Cevapta tek kullanımlık giriş bilgileri de bulunur; sayfadan yalnızca adres ve durum çıkar.
    private const string AskScript = """
        (async body => {
          const meta = document.querySelector('meta[name="csrf-token"]');
          const send = token => fetch('ENDPOINT', {
            method: 'POST', credentials: 'include', body: JSON.stringify(body),
            headers: token ? { 'content-type': 'application/json', 'x-csrf-token': token } : { 'content-type': 'application/json' },
          });
          try {
            let reply = await send(meta && meta.dataset.token);
            const token = reply.status === 403 && reply.headers.get('x-csrf-token');
            if (token) reply = await send(token);
            let data = {};
            try { data = await reply.json(); } catch (e) { }
            const join = data.joinScript || {};
            const udmux = join.UdmuxEndpoints && join.UdmuxEndpoints[0];
            return JSON.stringify({ http: reply.status, status: data.status, address: (udmux && udmux.Address) || join.MachineAddress || null });
          } catch (e) { return JSON.stringify({ http: 0 }); }
        })
        """;

    private readonly WebView2 _view = new();
    private readonly string _profileDir;
    private bool _closed;

    public ServerAddressWindow(string profileDir)
    {
        _profileDir = profileDir;
        // WebView2 çalışmak için açık bir pencere ister.
        WindowStartupLocation = WindowStartupLocation.Manual;
        WindowStyle = WindowStyle.None;
        Left = Top = -32000;
        (Width, Height, ShowActivated, ShowInTaskbar) = (800, 600, false, false);
        Content = _view;
        Closed += (_, _) => { _closed = true; _view.Dispose(); };
    }

    /// <summary>Hesabın oturumu açıksa true, kapalıysa false, sayfa açılamadıysa null.</summary>
    public async Task<bool?> OpenAsync(CancellationToken ct)
    {
        Show();
        _view.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = _profileDir };
        await _view.EnsureCoreWebView2Async();
        ct.ThrowIfCancellationRequested();
        var core = _view.CoreWebView2;
        // Roblox bu soruyu yalnızca kendi uygulamasının adıyla gelince cevaplıyor; ad yalnızca bu adreste değişir.
        core.AddWebResourceRequestedFilter(Endpoint, CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) => e.Request.Headers.SetHeader("User-Agent", "Roblox/WinInet");
        core.Navigate("https://www.roblox.com/home");

        var (deadline, signedOut) = (DateTime.UtcNow.AddSeconds(30), 0);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(300, ct);
            if (_closed) return null;
            if (!core.Source.StartsWith("https://www.roblox.com/", StringComparison.OrdinalIgnoreCase)) continue;
            string? state = null;
            try { state = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(AccountBrowserWindow.SignedInScript)); }
            catch (Exception ex) when (!_closed && ex is JsonException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            if (state == "in") return true;
            // Sayfa bir an girişsiz görünebilir.
            signedOut = state == "out" ? signedOut + 1 : 0;
            if (signedOut >= 6) return false;
        }
        return null;
    }

    public async Task<ServerAddressReply> AskAsync(string placeId, string jobId, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new { placeId = long.Parse(placeId), gameId = jobId, gameJoinAttemptId = Guid.NewGuid().ToString() });
        var request = _view.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(
            new { expression = AskScript.Replace("ENDPOINT", Endpoint) + "(" + body + ")", awaitPromise = true, returnByValue = true }));
        if (await Task.WhenAny(request, Task.Delay(TimeSpan.FromSeconds(12), ct)) != request)
        {
            ct.ThrowIfCancellationRequested();
            return new(ServerAddressState.Failed, null, "timeout");
        }
        using var json = JsonDocument.Parse(await request);
        return ServerAddressReply.Parse(json.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null);
    }
}
