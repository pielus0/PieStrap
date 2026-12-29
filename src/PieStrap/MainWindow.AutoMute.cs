using System.Windows;
using System.Windows.Threading;
using PieStrap.Services;

namespace PieStrap;

/// <summary>Başka pencereye geçince Roblox'un sesini kapatır, dönünce açar.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _muteTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private AutoMuter _muter = null!;
    private int _muteFront = -1;
    private DateTime _muteCheckedUtc;
    private bool _muteBusy;

    private void InitAutoMute()
    {
        _muter = new AutoMuter(_settings.AutoMutePending);
        AutoMuteCheck.IsChecked = _settings.AutoMuteEnabled;
        _muteTimer.Tick += async (_, _) => await TickAutoMuteAsync();
        // Özellik kapalıyken de önceki açılıştan sessiz kalmış Roblox düzeltilir.
        _muteTimer.IsEnabled = _settings.AutoMuteEnabled || _settings.AutoMutePending;
    }

    private async Task TickAutoMuteAsync()
    {
        // Anti-AFK Roblox'u bir anlığına öne alırken ses açılıp kapanmasın.
        if (_muteBusy || _afkBusy) return;
        var front = DesktopInput.ForegroundProcessId();
        var now = DateTime.UtcNow;
        // Pencere değişmediyse yeni açılan Roblox'u görmek için seyrek bakmak yeter.
        if (front == 0 || front == _muteFront && now - _muteCheckedUtc < TimeSpan.FromSeconds(2)) return;
        _muteBusy = true;
        try
        {
            _muteFront = front;
            _muteCheckedUtc = now;
            var enabled = _settings.AutoMuteEnabled;
            SaveMutePending(await Task.Run(() => _muter.Run(enabled, front)));
            if (!_settings.AutoMuteEnabled && !_settings.AutoMutePending) _muteTimer.Stop();
        }
        catch (Exception ex) { AppLog.Write("Roblox'un sesi değiştirilemedi.", ex); }
        finally { _muteBusy = false; }
    }

    private void SaveMutePending(bool pending)
    {
        if (_settings.AutoMutePending == pending) return;
        _settings.AutoMutePending = pending;
        SaveSettingsNow();
    }

    /// <summary>PieStrap kapanırken Roblox sessiz bırakılmaz.</summary>
    private void StopAutoMute()
    {
        _muteTimer.Stop();
        if (!_settings.AutoMutePending) return;
        try
        {
            var restore = Task.Run(() => _muter.Run(false, 0));
            if (restore.Wait(TimeSpan.FromSeconds(2))) SaveMutePending(restore.Result);
        }
        catch (Exception ex) { AppLog.Write("Roblox'un sesi açılamadı.", ex); }
    }

    private void AutoMuteCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.AutoMuteEnabled = AutoMuteCheck.IsChecked == true;
        SaveSettingsNow();
        _muteFront = -1;
        _muteTimer.Start();
    }
}
