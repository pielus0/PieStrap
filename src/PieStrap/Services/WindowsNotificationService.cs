using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace PieStrap.Services;

/// <summary>Owns PieStrap's notification-area icon, styled status popup, and Windows notifications.</summary>
public sealed class WindowsNotificationService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly DispatcherTimer _elapsedTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Action? _openApp;
    private Action? _closeRoblox;
    private TrayMenuWindow? _trayMenu;
    private bool _isRobloxRunning;
    private string? _gameTitle;
    private string? _serverCountry;
    private string _playTimeText = string.Empty;
    private string _flagsText = string.Empty;
    private string _memoryText = string.Empty;
    private TimeSpan _sessionElapsed;
    private TimeSpan _totalPlayTime;
    private bool _disposed;

    public WindowsNotificationService()
    {
        Icon appIcon;
        try
        {
            appIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? string.Empty) ?? SystemIcons.Application;
        }
        catch
        {
            appIcon = SystemIcons.Application;
        }

        _icon = new Forms.NotifyIcon
        {
            Icon = appIcon,
            Text = "PieStrap",
            Visible = true
        };
        _icon.MouseUp += (_, args) =>
        {
            if (args.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
                Application.Current?.Dispatcher.BeginInvoke(new Action(ShowTrayMenu));
        };
        _elapsedTimer.Tick += (_, _) =>
        {
            if (!_isRobloxRunning) return;
            _sessionElapsed += TimeSpan.FromSeconds(1);
            RefreshTrayText();
        };
        _elapsedTimer.Start();
    }

    public void ConfigureTrayActions(Action openApp, Action closeRoblox)
    {
        _openApp = openApp;
        _closeRoblox = closeRoblox;
    }

    public void UpdateTrayState(bool isRobloxRunning, string? gameTitle, TimeSpan sessionElapsed,
        TimeSpan totalPlayTime, int activeFlagCount, double? usedMemoryGb = null, string? serverCountry = null)
    {
        if (_disposed) return;

        _isRobloxRunning = isRobloxRunning;
        _gameTitle = gameTitle;
        _serverCountry = isRobloxRunning ? serverCountry : null;
        _sessionElapsed = sessionElapsed;
        _totalPlayTime = totalPlayTime;
        _flagsText = UiLocalization.FormatKey(UiLocalization.ResourceKey("Etkin FastFlags: {0}"), activeFlagCount);
        _memoryText = UiLocalization.FormatKey(
            UiLocalization.ResourceKey("Bellek kullanımı: {0} GB"),
            usedMemoryGb?.ToString("N1", System.Globalization.CultureInfo.CurrentCulture) ?? "—");

        RefreshTrayText();
    }

    private void RefreshTrayText()
    {
        var playTime = _isRobloxRunning ? _sessionElapsed : _totalPlayTime;
        _playTimeText = UiLocalization.FormatKey(
            UiLocalization.ResourceKey(_isRobloxRunning ? "Oturum süresi: {0}" : "Toplam oynama: {0}"),
            SessionTrackerService.FormatDurationShort(Math.Max(0L, (long)playTime.TotalSeconds)));

        var tooltip = _isRobloxRunning
            ? $"PieStrap · {_gameTitle ?? UiLocalization.Translate("Roblox")}"
            : "PieStrap · " + UiLocalization.Translate("Roblox kapalı");
        _icon.Text = tooltip.Length <= 63 ? tooltip : tooltip[..63];

        if (_trayMenu is { IsVisible: true })
        {
            var status = _isRobloxRunning
                ? UiLocalization.Translate("Roblox çalışıyor")
                : UiLocalization.Translate("Roblox kapalı");
            _trayMenu.UpdateState(_isRobloxRunning, status, _gameTitle, _serverCountry, _playTimeText, _flagsText, _memoryText,
                UiLocalization.Translate("PieStrap'i aç"), UiLocalization.Translate("Roblox'u tamamen kapat"));
        }
    }

    private void ShowTrayMenu()
    {
        if (_disposed) return;
        if (_trayMenu is { IsVisible: true })
        {
            _trayMenu.Close();
            return;
        }

        var status = _isRobloxRunning
            ? UiLocalization.Translate("Roblox çalışıyor")
            : UiLocalization.Translate("Roblox kapalı");
        _trayMenu = new TrayMenuWindow(
            _isRobloxRunning,
            status,
            _gameTitle,
            _serverCountry,
            _playTimeText,
            _flagsText,
            _memoryText,
            UiLocalization.Translate("PieStrap'i aç"),
            UiLocalization.Translate("Roblox'u tamamen kapat"),
            () => _openApp?.Invoke(),
            () => _closeRoblox?.Invoke());
        _trayMenu.Closed += (_, _) => _trayMenu = null;
        _trayMenu.Show();
    }

    public void Show(string title, string message)
    {
        if (_disposed) return;
        _icon.ShowBalloonTip(6000, title, message, Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _elapsedTimer.Stop();
        _trayMenu?.Close();
        _trayMenu = null;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
