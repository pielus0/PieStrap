using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using PieStrap.Services;

namespace PieStrap;

/// <summary>
/// Bir hesabın kendi WebView2 profiliyle Roblox'u açar.
/// "Hesap aç" modunda (ForAccount) pencere görünmeden Roblox'tan tek kullanımlık giriş bileti ister ve uygulamayı
/// o hesapla açar. Olmazsa pencere görünür; roblox.com'daki Oyna bağlantısı da PieStrap'e verilir.
/// "Hesap ekle" modunda (ForNewAccount) kullanıcı giriş yapınca Roblox'un herkese açık
/// "giriş yapan kullanıcı kim" uç noktasından yalnızca kullanıcı adını okur.
/// PieStrap şifreyi ya da çerezi hiçbir zaman kendisi okumaz.
/// </summary>
public sealed class AccountBrowserWindow : Window
{
    // Roblox, mobileapi/userinfo adresini kaldırdı. Kimliği güncel authenticated endpoint'inden
    // alıyoruz; Roblox bu istekte www.roblox.com kaynağına credential'lı CORS erişimi tanıyor.
    private const string DetectScript =
        "(()=>{" +
        "try{" +
        "const c=window.Roblox&&window.Roblox.CurrentUser;" +
        "const m=document.querySelector('meta[name=\"user-data\"]');" +
        "const n=m&&(m.dataset.name||m.getAttribute('data-name'));" +
        "const name=c&&c.isAuthenticated&&typeof c.name==='string'&&c.name?c.name:n;" +
        "const x={currentUser:!!c,authenticated:c?String(c.isAuthenticated):'missing'," +
        "currentName:!!(c&&c.name),meta:!!m,metaName:!!n,metaId:!!(m&&m.dataset.userid)};" +
        "return {name:name||null,diagnostic:JSON.stringify(x)};" +
        "}catch(e){return {name:null,diagnostic:'script error: '+String(e)}}" +
        "})()";

    internal const string SignedInScript =
        "(()=>{try{" +
        "const c=window.Roblox&&window.Roblox.CurrentUser;" +
        "const m=document.querySelector('meta[name=\"user-data\"]');" +
        "if((c&&c.isAuthenticated===true)||(m&&m.dataset.name))return window.CoreUtilities||document.readyState==='complete'?'in':'wait';" +
        "return document.readyState==='complete'?'out':'wait';" +
        "}catch(e){return 'wait'}})()";

    // Roblox'un sitesi de oyun başlatırken bileti böyle alır. Önce sitenin kendi istek kodu kullanılır.
    private const string TicketScript = """
        (async () => {
          const base = 'https://auth.roblox.com/v1/';
          const http = window.CoreUtilities && window.CoreUtilities.httpService;
          if (http) {
            try {
              let body = {};
              try { body = (await http.get({ url: base + 'client-assertion/', withCredentials: true })).data || {}; } catch (e) { }
              const reply = await http.post({ url: base + 'authentication-ticket/', withCredentials: true }, body);
              const ticket = reply && reply.headers && reply.headers['rbx-authentication-ticket'];
              if (ticket) return ticket;
            } catch (e) { }
          }
          let body = {};
          try { const r = await fetch(base + 'client-assertion/', { credentials: 'include' }); if (r.ok) body = await r.json(); } catch (e) { }
          const send = token => fetch(base + 'authentication-ticket/', {
            method: 'POST', credentials: 'include', body: JSON.stringify(body),
            headers: token ? { 'content-type': 'application/json', 'x-csrf-token': token } : { 'content-type': 'application/json' },
          });
          let reply = await send();
          const token = reply.status === 403 && reply.headers.get('x-csrf-token');
          if (token) reply = await send(token);
          return reply.headers.get('rbx-authentication-ticket') || '';
        })()
        """;

    /// <summary>Hesap penceresinin neden göründüğü.</summary>
    public enum FallbackReason { SignedOut, NoTicket }

    private readonly WebView2 _view = new();
    private readonly TextBox _address = new() { IsReadOnly = true, Margin = new Thickness(6) };
    private readonly System.Windows.Controls.Button? _saveButton;
    private readonly TextBlock? _hint;
    private readonly string _profileDir;
    private readonly string? _accountName;
    private readonly Action<string>? _launch;
    private readonly Action<FallbackReason>? _onFallback;
    private readonly Func<string, Task>? _onDetectedName;
    private readonly DispatcherTimer? _pollTimer;
    private string? _placeId, _jobId;
    private bool _handled;
    private bool _closed;
    private bool _detecting;
    private bool _forceRequested;

    public static AccountBrowserWindow ForAccount(string accountName, string? placeId, string? jobId, Action<string> launch, Action<FallbackReason> onFallback) =>
        new(AccountSessions.DirectoryFor(accountName), accountName, launch, null, onFallback) { _placeId = placeId, _jobId = jobId };

    public static AccountBrowserWindow ForNewAccount(string pendingDir, Func<string, Task> onDetectedName) =>
        new(pendingDir, null, null, onDetectedName);

    private AccountBrowserWindow(string profileDir, string? accountName, Action<string>? launch, Func<string, Task>? onDetectedName, Action<FallbackReason>? onFallback = null)
    {
        _profileDir = profileDir;
        _accountName = accountName;
        _launch = launch;
        _onFallback = onFallback;
        _onDetectedName = onDetectedName;
        Title = "PieStrap - " + (accountName ?? UiLocalization.Translate("Hesap ekle"));
        Width = 1100;
        Height = 760;
        TitleBar.Attach(this);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (onFallback is not null)
        {
            // WebView2 çalışmak için açık bir pencere ister; gerekene kadar ekranın dışında durur.
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -32000;
            ShowActivated = false;
            ShowInTaskbar = false;
        }

        var panel = new DockPanel();
        if (onDetectedName is not null)
        {
            var top = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            _hint = new TextBlock
            {
                Text = UiLocalization.Translate("Giriş yapınca hesap otomatik eklenir. Eklenmezse giriş yaptıktan sonra bu düğmeye bas:"),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 6, 6, 0),
            };
            _saveButton = new System.Windows.Controls.Button
            {
                Content = UiLocalization.Translate("Hesabı kaydet"),
                Margin = new Thickness(6, 6, 6, 0),
                Padding = new Thickness(10, 4, 10, 4),
            };
            _saveButton.Click += async (_, _) => await TryDetectAccountAsync(force: true);
            DockPanel.SetDock(_saveButton, Dock.Right);
            top.Children.Add(_saveButton);
            top.Children.Add(_hint);
            panel.Children.Add(top);
        }
        DockPanel.SetDock(_address, Dock.Top);
        panel.Children.Add(_address);
        panel.Children.Add(_view);
        Content = panel;

        if (onDetectedName is not null)
            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        Closed += (_, _) =>
        {
            _closed = true;
            _pollTimer?.Stop();
            _view.Dispose();
            // Hesap algılanmadan kapatıldıysa geçici oturumu diskte bırakma.
            if (_onDetectedName is not null && !_handled)
                _ = AccountSessions.DeleteAsync(_profileDir);
        };
    }

    public async Task OpenAsync()
    {
        Show();
        try
        {
            _view.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = _profileDir };
            await _view.EnsureCoreWebView2Async();
            if (_closed) return;

            var core = _view.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.SourceChanged += (_, _) => _address.Text = core.Source;

            if (_launch is not null)
                core.LaunchingExternalUriScheme += OnExternalUri;

            if (_onDetectedName is not null)
            {
                core.SourceChanged += async (_, _) => await TryDetectAccountAsync();
                _pollTimer!.Tick += async (_, _) => await TryDetectAccountAsync();
                _pollTimer.Start();
            }

            core.Navigate(_accountName is not null ? "https://www.roblox.com/home" : "https://www.roblox.com/login");
            if (_onFallback is not null) await OpenAppAsync();
        }
        catch (Exception) when (_closed) { }
    }

    private async Task OpenAppAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(45);
        var signedOut = 0;
        while (!_closed)
        {
            await Task.Delay(300);
            if (_closed) return;
            var state = "wait";
            if (IsRobloxPage())
            {
                try { state = JsonSerializer.Deserialize<string>(await _view.CoreWebView2.ExecuteScriptAsync(SignedInScript)) ?? "wait"; }
                catch (Exception ex) when (!_closed && ex is JsonException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            }
            if (_closed) return;

            if (state == "in")
            {
                var uri = RobloxLauncher.UriForTicket(await RequestTicketAsync(), DateTimeOffset.UtcNow, _placeId, _jobId);
                if (_closed) return;
                if (uri is null) { Reveal(FallbackReason.NoTicket); return; }
                var launch = _launch!;
                Close();
                launch(uri);
                return;
            }

            // Sayfa bir an girişsiz görünebilir; üst üste birkaç kez öyleyse oturum gerçekten kapalıdır.
            signedOut = state == "out" ? signedOut + 1 : 0;
            if (ShowInTaskbar) continue; // pencere açık: kullanıcı giriş yapınca devam edilir
            if (signedOut >= 6) Reveal(FallbackReason.SignedOut);
            else if (DateTime.UtcNow > deadline) { Reveal(FallbackReason.NoTicket); return; }
        }
    }

    private bool IsRobloxPage() =>
        _view.CoreWebView2?.Source is { } source && source.StartsWith("https://www.roblox.com/", StringComparison.OrdinalIgnoreCase);

    private async Task<string?> RequestTicketAsync()
    {
        try
        {
            // ExecuteScriptAsync sözün (Promise) sonucunu beklemez; bu çağrı bekler.
            var request = _view.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                JsonSerializer.Serialize(new { expression = TicketScript, awaitPromise = true, returnByValue = true }));
            if (await Task.WhenAny(request, Task.Delay(TimeSpan.FromSeconds(15))) != request) return null;
            using var json = JsonDocument.Parse(await request);
            return json.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value) &&
                   value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (Exception ex) when (!_closed)
        {
            AppLog.Write("Roblox giriş bileti alınamadı: " + ex.GetType().Name);
            return null;
        }
    }

    private void Reveal(FallbackReason reason)
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + Math.Max(0, (area.Width - ActualWidth) / 2);
        Top = area.Top + Math.Max(0, (area.Height - ActualHeight) / 2);
        ShowInTaskbar = true;
        Activate();
        _onFallback!(reason);
    }

    private void OnExternalUri(object? sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        if (!RobloxLauncher.IsRobloxUri(e.Uri)) return;
        e.Cancel = true;

        // Yalnızca roblox.com'dan gelen bağlantı oyunu başlatabilir.
        if (!Uri.TryCreate(e.InitiatingOrigin, UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttps ||
            !(origin.Host == "roblox.com" || origin.Host.EndsWith(".roblox.com", StringComparison.Ordinal)))
            return;

        var uri = e.Uri;
        Dispatcher.BeginInvoke(() => _launch!(uri));
    }

    private async Task TryDetectAccountAsync(bool force = false)
    {
        if (_handled || _closed || _onDetectedName is null) return;
        if (_detecting)
        {
            _forceRequested |= force;
            return;
        }
        var source = _view.CoreWebView2?.Source;
        if (source is null || !source.StartsWith("https://www.roblox.com/", StringComparison.OrdinalIgnoreCase)) return;

        _detecting = true;
        try
        {
            AccountDetection detection;
            try { detection = await GetAuthenticatedUsernameAsync(); }
            catch (Exception ex) { detection = new AccountDetection(null, ex.GetType().Name); }

            if (_handled || _closed) return;
            if (string.IsNullOrWhiteSpace(detection.Name))
            {
                if ((force || _forceRequested) && _hint is not null)
                {
                    _forceRequested = false;
                    _hint.Text = UiLocalization.Translate("Hesap bulunamadı. Bu PieStrap penceresinde Roblox'a giriş yap; normal tarayıcıdaki oturum aktarılmaz. Sonra tekrar dene.") +
                        "\n" + UiLocalization.FormatKey("Account_Details", detection.Diagnostic);
                    _hint.Foreground = System.Windows.Media.Brushes.OrangeRed;
                }
                return;
            }

            _forceRequested = false;
            _handled = true;
            await _onDetectedName(detection.Name);
        }
        finally { _detecting = false; }
    }

    private async Task<AccountDetection> GetAuthenticatedUsernameAsync()
    {
        var raw = await _view.CoreWebView2.ExecuteScriptAsync(DetectScript);
        using var json = JsonDocument.Parse(raw);
        var root = json.RootElement;
        return new AccountDetection(
            root.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null,
            root.TryGetProperty("diagnostic", out var diagnostic) && diagnostic.ValueKind == JsonValueKind.String ? diagnostic.GetString() ?? "" : "unknown result");
    }

    private sealed record AccountDetection(string? Name, string Diagnostic);
}
