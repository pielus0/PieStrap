using System.Windows;
using System.Windows.Threading;
using PieStrap.Services;

namespace PieStrap;

/// <summary>Roblox arkadayken FPS'ini düşürür, öne gelince geri verir.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _slowTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly BackgroundSlowdown _slowdown = new();
    private readonly object _slowGate = new();
    private int _slowFront = -1;
    private DateTime _slowCheckedUtc;
    private bool _slowBusy;
    /// <summary>Gösterge kapalıyken arkadaki kareleri sayan ölçüm; yalnızca Roblox arkadayken çalışır.</summary>
    private RobloxEtwFpsService? _slowCounter;

    private void InitSlowdown()
    {
        if (_settings.BackgroundFps is not (5 or 15 or 30)) _settings.BackgroundFps = 15;
        SlowdownCheck.IsChecked = _settings.SlowInBackground;
        SlowdownBox.SelectedValue = _settings.BackgroundFps.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _slowTimer.Tick += async (_, _) => await TickSlowdownAsync();
        _ = Task.Run(() =>
        {
            try { lock (_slowGate) BackgroundSlowdown.RecoverAll(); }
            catch (Exception ex) { AppLog.Write("Roblox'un önceki işlemci sınırı denetlenemedi.", ex); }
        });
        _slowTimer.IsEnabled = _settings.SlowInBackground;
        ShowSlowdown();
    }

    private async Task TickSlowdownAsync()
    {
        if (_slowBusy || _afkBusy) return;
        var front = DesktopInput.ForegroundProcessId();
        var now = DateTime.UtcNow;
        // Roblox'a dönünce hemen hızlansın; pencere değişmediyse seyrek bakmak yeter.
        if (front == 0 || front == _slowFront && now - _slowCheckedUtc < TimeSpan.FromSeconds(2)) return;
        _slowBusy = true;
        try
        {
            (_slowFront, _slowCheckedUtc) = (front, now);
            var (target, track) = (_settings.BackgroundFps, _settings.TrackGameActivity);
            CountFramesFor(_slowdown.Now.Away);
            var counted = _pingOverlay?.FrameCount ?? (_slowCounter is { Error: null } own ? (own.ProcessId, own.Frames) : null);
            await Task.Run(() =>
            {
                lock (_slowGate)
                    if (_settings.SlowInBackground)
                        _slowdown.Update(now, front, target, started => !track || InGameSince(started.AddSeconds(-5)), counted);
            });
            ShowSlowdown();
        }
        catch (Exception ex) { AppLog.Write("Roblox'un arka plan hızı ayarlanamadı.", ex); }
        finally { _slowBusy = false; }
    }

    private InGameLog? _slowLog;
    private DateTime _slowLogSince;

    /// <summary>Yalnızca _slowGate içinde çağrılır. İki saniyede bir sorulduğu için günlük baştan okunmaz.</summary>
    private bool InGameSince(DateTime startedUtc)
    {
        if (_slowLog is null || _slowLogSince != startedUtc) (_slowLog, _slowLogSince) = (new InGameLog(() => ServerRegionService.NewestPlayerLog(startedUtc)), startedUtc);
        return _slowLog.IsInGame();
    }

    /// <summary>Gösterge açıksa kareleri zaten sayar; ikinci ölçüm onu durdururdu.</summary>
    private void CountFramesFor(int? processId)
    {
        if (_settings.ShowPingOverlay) processId = null;
        if (_slowCounter?.ProcessId == processId) return;
        _slowCounter?.Dispose();
        _slowCounter = null;
        if (processId is null) return;
        try { _slowCounter = new RobloxEtwFpsService(processId.Value); }
        catch (Exception ex) { AppLog.Write("Arkadaki Roblox'un kareleri sayılamıyor.", ex); }
    }

    private void ShowSlowdown()
    {
        SlowdownOptions.IsEnabled = _settings.SlowInBackground;
        SlowdownStatus.Text = !_settings.SlowInBackground ? ""
            : _slowdown.Now.Active ? _slowdown.Now.Fps is { } fps ? UiLocalization.FormatKey("Slow_ActiveFps", Math.Round(fps)) : UiLocalization.TranslateKey("Slow_Active")
            : _slowdown.Now.Refused ? UiLocalization.TranslateKey("Slow_Refused") : "";
        SlowdownStatus.Visibility = SlowdownStatus.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Roblox'a tuş gönderilmeden ve PieStrap kapanmadan önce sınır kalkar.</summary>
    private void ReleaseSlowdown()
    {
        lock (_slowGate) _slowdown.ReleaseAll();
    }

    private void StopSlowdown()
    {
        _slowTimer.Stop();
        ReleaseSlowdown();
        CountFramesFor(null);
    }

    private void Slowdown_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.SlowInBackground = SlowdownCheck.IsChecked == true;
        if (SlowdownBox.SelectedValue is string value && int.TryParse(value, out var fps)) _settings.BackgroundFps = fps;
        SaveSettingsNow();
        _slowFront = -1;
        if (_settings.SlowInBackground) _slowTimer.Start(); else StopSlowdown();
        ShowSlowdown();
    }
}
