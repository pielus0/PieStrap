using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PieStrap.Services;

namespace PieStrap;

/// <summary>
/// Roblox penceresinin köşesinde FPS ve ping gösteren, tıklamaları geçiren şeffaf gösterge.
/// FPS: Windows ETW kare sunum olaylarından ölçülür. Ping: Roblox sunucu adresine ICMP gidiş-dönüş süresi.
/// </summary>
public partial class PingOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;
    private static readonly IntPtr HwndTopmost = new(-1);

    // Üç yazı 10 sn'den uzun süredir güncellenmiyorsa eski sayılır ve durum metnine dönülür.
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(10);
    private static readonly Brush GoodFpsBrush = CreateFrozenBrush(0x70, 0xE3, 0x9A);
    private static readonly Brush WarnFpsBrush = CreateFrozenBrush(0xFB, 0xBF, 0x24);
    private static readonly Brush LowFpsBrush = CreateFrozenBrush(0xF8, 0x71, 0x71);
    private static readonly Brush NeutralFpsBrush = CreateFrozenBrush(0x9C, 0xA3, 0xAF);

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    private readonly DispatcherTimer _positionTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private IntPtr _targetHwnd;
    private string? _serverIp;
    private string? _fallbackServerIp;
    private string _position = "BottomLeft";
    private bool _pingInFlight;
    private RobloxEtwFpsService? _etwFps;
    private uint _etwProcessId;
    private DateTime _lastEtwRestartUtc;
    private DateTime _lastPingErrorLoggedUtc;
    private DateTime _lastIcmpAttemptUtc;

    private int? _fps;
    private DateTime _fpsReadUtc;
    private int? _icmpPing;
    private DateTime _icmpPingUtc;
    private string _fpsStatusSource = "FPS: …";

    public PingOverlayWindow()
    {
        InitializeComponent();
        RenderText();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
            SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style | WsExTransparent | WsExToolWindow | WsExNoActivate));
        };
        _positionTimer.Tick += (_, _) => FollowTarget();
        _statsTimer.Tick += async (_, _) => await RefreshAllAsync();
        Loaded += async (_, _) =>
        {
            _positionTimer.Start();
            _statsTimer.Start();
            await RefreshAllAsync();
        };
        Closed += (_, _) => { _positionTimer.Stop(); _statsTimer.Stop(); _etwFps?.Dispose(); _etwFps = null; };
    }

    public string? CurrentPerfSummary
    {
        get
        {
            var now = DateTime.UtcNow;
            var parts = new List<string>(2);
            if (_fps is int fps && now - _fpsReadUtc <= StaleAfter) parts.Add($"{fps} FPS");
            if (_icmpPing is int icmp && now - _icmpPingUtc <= StaleAfter) parts.Add($"{icmp} ms");
            return parts.Count > 0 ? string.Join(" · ", parts) : null;
        }
    }

    public (int Fps, DateTime SampledAtUtc)? CurrentFpsSample
    {
        get
        {
            var now = DateTime.UtcNow;
            if (_fps is not int fps || now - _fpsReadUtc > StaleAfter) return null;
            return (fps, _fpsReadUtc);
        }
    }

    public void SetTarget(IntPtr hwnd)
    {
        _targetHwnd = hwnd;
        GetWindowThreadProcessId(hwnd, out var processId);
        if (processId != _etwProcessId)
        {
            _etwFps?.Dispose();
            _etwFps = null;
            _etwProcessId = processId;
            if (processId != 0)
            {
                try
                {
                    _etwFps = new RobloxEtwFpsService((int)processId);
                    _lastEtwRestartUtc = DateTime.UtcNow;
                }
                catch (Exception ex)
                {
                    _fpsStatusSource = "FPS: …";
                    AppLog.Write("Roblox FPS ETW başlatılamadı.", ex);
                }
            }
        }
        FollowTarget();
    }

    public void SetPosition(string? position)
    {
        _position = position is "TopLeft" or "TopRight" or "BottomRight" ? position : "BottomLeft";
        FollowTarget();
    }

    /// <summary>Günlükten okunan sunucu adresi; yoksa null (ICMP ping ölçülmez).</summary>
    public void SetServerIp(string? ip, string? fallbackIp = null)
    {
        if (string.Equals(_serverIp, ip, StringComparison.Ordinal) &&
            string.Equals(_fallbackServerIp, fallbackIp, StringComparison.Ordinal)) return;
        _serverIp = ip;
        _fallbackServerIp = fallbackIp;
        _icmpPing = null; // başka bir sunucunun süresini göstermeyelim
        _lastIcmpAttemptUtc = DateTime.MinValue;
        RenderText();
    }

    private void FollowTarget()
    {
        if (_targetHwnd == IntPtr.Zero || IsIconic(_targetHwnd) || !GetWindowRect(_targetHwnd, out var rect))
        {
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible) Show();

        // GetWindowRect fiziksel piksel verir; WPF'in Left/Top özellikleri ise cihazdan bağımsız birimdir.
        // %125-%150 ölçeklemede ya da farklı DPI'lı ikinci monitörde gösterge kayardı; bu yüzden doğrudan piksel konumlanır.
        var overlayHwnd = new WindowInteropHelper(this).EnsureHandle();
        var dpi = VisualTreeHelper.GetDpi(this);
        GetWindowRect(overlayHwnd, out var overlayRect);
        var overlayWidth = Math.Max(1, overlayRect.Right - overlayRect.Left);
        var overlayHeight = Math.Max(1, overlayRect.Bottom - overlayRect.Top);
        bool right = _position is "TopRight" or "BottomRight";
        bool bottom = _position is "BottomLeft" or "BottomRight";
        var x = right
            ? rect.Right - overlayWidth - (int)Math.Round(14 * dpi.DpiScaleX)
            : rect.Left + (int)Math.Round(14 * dpi.DpiScaleX);
        var y = bottom
            ? rect.Bottom - overlayHeight - (int)Math.Round(18 * dpi.DpiScaleY)
            : rect.Top + (int)Math.Round(90 * dpi.DpiScaleY);
        SetWindowPos(overlayHwnd, HwndTopmost, x, y, 0, 0, SwpNoSize | SwpNoActivate);
    }

    private Task RefreshAllAsync() => Task.WhenAll(RefreshFpsAsync(), RefreshIcmpPingAsync());

    private bool HasFreshFps => _fps is not null && DateTime.UtcNow - _fpsReadUtc <= StaleAfter;

    private Task RefreshFpsAsync()
    {
        if (_targetHwnd == IntPtr.Zero) return Task.CompletedTask;
        if (_etwProcessId != 0 && (_etwFps is null || _etwFps.Error is not null) &&
            DateTime.UtcNow - _lastEtwRestartUtc > TimeSpan.FromSeconds(5))
        {
            _lastEtwRestartUtc = DateTime.UtcNow;
            try
            {
                _etwFps?.Dispose();
                _etwFps = new RobloxEtwFpsService((int)_etwProcessId);
            }
            catch (Exception ex)
            {
                _etwFps = null;
                AppLog.Write("Roblox FPS ETW yeniden başlatılamadı.", ex);
            }
        }

        if (_etwFps?.Fps is int fps)
        {
            _fps = fps;
            _fpsReadUtc = DateTime.UtcNow;
        }
        else if (!HasFreshFps)
        {
            _fpsStatusSource = "FPS: …";
        }
        RenderText();
        return Task.CompletedTask;
    }

    private async Task RefreshIcmpPingAsync()
    {
        var ip = _serverIp;
        var fallbackIp = _fallbackServerIp;
        if (_pingInFlight || (ip is null && fallbackIp is null)) return;
        if (DateTime.UtcNow - _lastIcmpAttemptUtc < TimeSpan.FromSeconds(3)) return;
        _lastIcmpAttemptUtc = DateTime.UtcNow;

        _pingInFlight = true;
        try
        {
            using var ping = new Ping();
            var measured = await TryIcmpPingAsync(ping, ip);
            if (measured is null && !string.Equals(fallbackIp, ip, StringComparison.Ordinal))
                measured = await TryIcmpPingAsync(ping, fallbackIp);

            // Yanıt gelene kadar sunucu değiştiyse eski sunucunun süresini yazma.
            if (!string.Equals(ip, _serverIp, StringComparison.Ordinal) ||
                !string.Equals(fallbackIp, _fallbackServerIp, StringComparison.Ordinal)) return;

            if (measured is int rtt)
            {
                _icmpPing = rtt;
                _icmpPingUtc = DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            if (DateTime.UtcNow - _lastPingErrorLoggedUtc > TimeSpan.FromMinutes(1))
            {
                AppLog.Write("Sunucu ping süresi ölçülemedi.", ex);
                _lastPingErrorLoggedUtc = DateTime.UtcNow;
            }
        }
        finally
        {
            _pingInFlight = false;
            RenderText();
        }
    }

    private static async Task<int?> TryIcmpPingAsync(Ping ping, string? ip)
    {
        if (ip is null || !IPAddress.TryParse(ip, out var address)) return null;
        try
        {
            var reply = await ping.SendPingAsync(address, 1500);
            return reply.Status == IPStatus.Success ? (int)Math.Min(int.MaxValue, reply.RoundtripTime) : null;
        }
        catch (PingException)
        {
            return null;
        }
    }

    private void RenderText()
    {
        var now = DateTime.UtcNow;

        var hasFreshFps = _fps is int fps && now - _fpsReadUtc <= StaleAfter;
        var fpsText = hasFreshFps
            ? UiLocalization.FormatKey(UiLocalization.ResourceKey("FPS: {0}"), _fps!.Value)
            : UiLocalization.TranslateKey(UiLocalization.ResourceKey(_fpsStatusSource));

        StatusDot.Fill = !hasFreshFps ? NeutralFpsBrush
            : _fps!.Value >= 60 ? GoodFpsBrush
            : _fps!.Value >= 30 ? WarnFpsBrush
            : LowFpsBrush;

        int? ping = _icmpPing is int icmp && now - _icmpPingUtc <= StaleAfter ? icmp : null;

        var pingText = ping is int ms
            ? UiLocalization.FormatKey(UiLocalization.ResourceKey("Ping: {0} ms"), ms)
            : UiLocalization.TranslateKey(UiLocalization.ResourceKey("Ping: n/a"));

        PingText.Text = $"{fpsText}  ·  {pingText}";
    }
}
