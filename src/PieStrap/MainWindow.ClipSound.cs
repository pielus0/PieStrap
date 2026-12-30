using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using PieStrap.Services;
using Windows.Devices.Enumeration;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Klibin mikrofonu, ses düzeyleri ve canlı mikrofon göstergesi.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _micMeterTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly DispatcherTimer _clipVolumeSave = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private ClipAudio? _micMeter;
    private string? _micMeterId;
    private int _micPeak;
    private double _micLevel;
    private long _micDrawn;
    private bool _fillingMics;
    private const int MicTestSeconds = 5;
    private readonly List<ClipSound> _micTest = new();
    private volatile bool _micTestRecording;
    private int _micTestRun;
    private System.Media.SoundPlayer? _micTestPlayer;

    private void InitClipSound()
    {
        _settings.ClipGameVolume = Math.Clamp(_settings.ClipGameVolume, 0, 200);
        _settings.ClipMicrophoneVolume = Math.Clamp(_settings.ClipMicrophoneVolume, 0, 200);
        _settings.ClipAppsVolume = Math.Clamp(_settings.ClipAppsVolume, 0, 200);
        _settings.ClipApps ??= new();
        ClipAppsVolume.Value = _settings.ClipAppsVolume;
        ClipGameVolume.Value = _settings.ClipGameVolume;
        ClipMicVolume.Value = _settings.ClipMicrophoneVolume;
        ShowClipVolumes();
        _micMeterTimer.Tick += (_, _) => ShowMicLevel();
        _clipVolumeSave.Tick += (_, _) => { _clipVolumeSave.Stop(); SaveSettingsNow(); };
        IsVisibleChanged += (_, _) => UpdateMicMeter();
        StateChanged += (_, _) => UpdateMicMeter();
    }

    // ---------- Mikrofon seçimi ----------

    private async Task FillMicrophonesAsync()
    {
        List<(string Id, string Name)> found = new();
        try
        {
            foreach (var device in await DeviceInformation.FindAllAsync(DeviceClass.AudioCapture))
                if (device.IsEnabled) found.Add((device.Id, device.Name));
        }
        catch (Exception ex) { AppLog.Write("Mikrofonlar listelenemedi.", ex); }

        var selected = _settings.ClipMicrophoneId ?? "";
        // Çıkarılmış mikrofonun yerine sessizce başkası kaydedilmez; seçim görünür kalır.
        if (selected.Length > 0 && found.All(d => d.Id != selected)) found.Add((selected, UiLocalization.TranslateKey("Clips_MicMissing")));
        found.Insert(0, ("", UiLocalization.TranslateKey("Clips_MicDefault")));
        _fillingMics = true;
        ClipMicBox.Items.Clear();
        foreach (var (id, name) in found) ClipMicBox.Items.Add(new W.ComboBoxItem { Tag = id, Content = name });
        ClipMicBox.SelectedValue = selected;
        _fillingMics = false;
    }

    private void ClipMic_Changed(object sender, W.SelectionChangedEventArgs e)
    {
        if (_loading || _fillingMics || ClipMicBox.SelectedValue is not string id) return;
        _settings.ClipMicrophoneId = id.Length == 0 ? null : id;
        SaveSettingsNow();
        UpdateMicMeter();
        _ = RestartClipsAsync();
    }

    // ---------- Öteki uygulamalar ----------

    private DateTime _clipAppsUtc;
    private string _clipAppsBlocked = "";

    /// <summary>Seçilen uygulama sonradan açılırsa veya ses çıkarmaya başlarsa birkaç saniye içinde kayda katılır.</summary>
    private async Task UpdateClipAppsAsync(ClipRecorder recorder)
    {
        var names = _settings.ClipApps.ToArray();
        if (DateTime.UtcNow - _clipAppsUtc < TimeSpan.FromSeconds(2)) return;
        _clipAppsUtc = DateTime.UtcNow;
        try
        {
            var blocked = await Task.Run(() =>
            {
                var (processes, stuck) = names.Length == 0 ? (new HashSet<int>(), new List<string>())
                    : ClipApps.Choose(names, ClipApps.Running(), AutoMuter.ProcessesWithSound(), recorder.ProcessId);
                recorder.SetApps(processes);
                return string.Join(", ", stuck.Distinct());
            });
            if (blocked == _clipAppsBlocked) return;
            _clipAppsBlocked = blocked;
            ShowClipAppsHint();
        }
        catch (Exception ex) { AppLog.Write("Klip için uygulama sesleri güncellenemedi.", ex); }
    }

    private async Task FillClipAppsAsync()
    {
        var selected = _settings.ClipApps.ToArray();
        List<ClipApp> apps;
        try { apps = await Task.Run(() => ClipApps.List(selected)); }
        catch (Exception ex) { AppLog.Write("Açık uygulamalar listelenemedi.", ex); apps = new(); }
        ClipAppList.Children.Clear();
        foreach (var app in apps)
        {
            var row = new W.StackPanel { Orientation = W.Orientation.Horizontal };
            if (app.Icon is not null) row.Children.Add(new W.Image { Source = app.Icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) });
            row.Children.Add(new W.TextBlock { Text = app.Title, MaxWidth = 160, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var box = new W.CheckBox
            {
                Content = row, Width = 232, Margin = new Thickness(0, 0, 0, 8), ToolTip = app.Title,
                IsChecked = _settings.ClipApps.Contains(app.Name, StringComparer.OrdinalIgnoreCase),
            };
            System.Windows.Automation.AutomationProperties.SetName(box, app.Title);
            box.Click += (_, _) =>
            {
                _settings.ClipApps.RemoveAll(n => n.Equals(app.Name, StringComparison.OrdinalIgnoreCase));
                if (box.IsChecked == true) _settings.ClipApps.Add(app.Name);
                SaveSettingsNow();
                _clipAppsUtc = default;
                ShowClipVolumes();
                ShowClipAppsHint();
            };
            ClipAppList.Children.Add(box);
        }
        ShowClipAppsHint();
    }

    private void ShowClipAppsHint() => ClipAppsHint.Text = _settings.ClipApps.Count > 0 && _clipAppsBlocked.Length > 0
        ? UiLocalization.FormatKey("Clips_AppsBlocked", _clipAppsBlocked)
        : UiLocalization.TranslateKey(_settings.ClipApps.Count == 0 ? "Clips_AppsNone" : "Clips_AppsChosen");

    private void ClipAppsRefresh_Click(object sender, RoutedEventArgs e) => _ = FillClipAppsAsync();

    // ---------- Ses düzeyi ----------

    /// <summary>Düzeyler klip kaydedilirken uygulanır; kaydı baştan başlatmak gerekmez.</summary>
    private void ClipVolume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.ClipGameVolume = (int)ClipGameVolume.Value;
        _settings.ClipMicrophoneVolume = (int)ClipMicVolume.Value;
        _settings.ClipAppsVolume = (int)ClipAppsVolume.Value;
        ShowClipVolumes();
        _clipVolumeSave.Stop();
        _clipVolumeSave.Start();
    }

    private void ShowClipVolumes()
    {
        ClipAppsVolumeRow.Visibility = _settings.ClipApps.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ClipAppsVolumeText.Text = UiLocalization.FormatKey("Clips_Percent", _settings.ClipAppsVolume);
        ClipGameVolumeText.Text = UiLocalization.FormatKey("Clips_Percent", _settings.ClipGameVolume);
        ClipMicVolumeText.Text = UiLocalization.FormatKey("Clips_Percent", _settings.ClipMicrophoneVolume);
    }

    // ---------- Gösterge ----------

    /// <summary>Gösterge için mikrofon yalnızca bu sayfa açık ve görünürken dinlenir; hiçbir şey saklanmaz.</summary>
    private void UpdateMicMeter()
    {
        ClipMicPanel.Visibility = _settings.ClipMicrophone ? Visibility.Visible : Visibility.Collapsed;
        var show = _settings.ClipsEnabled && _settings.ClipMicrophone && _currentPage?.Tab == PageClips && IsVisible && WindowState != WindowState.Minimized;
        if (show && _micMeter is { Failed: false } && _micMeterId == _settings.ClipMicrophoneId) return;
        StopMicMeter();
        if (!show) return;
        _micMeterId = _settings.ClipMicrophoneId;
        _micMeter = new ClipAudio(null, HearMicrophone, _micMeterId);
        _micMeterTimer.Start();
    }

    private void HearMicrophone(ClipSound sound)
    {
        _micPeak = Math.Max(_micPeak, ClipBuffer.Peak(sound.Samples));
        if (_micTestRecording) lock (_micTest) _micTest.Add(sound);
    }

    private void StopMicMeter()
    {
        ClearMicTest();
        _micMeterTimer.Stop();
        if (_micMeter is { } old) Task.Run(old.Dispose);
        _micMeter = null;
        _micPeak = 0;
        _micLevel = 0;
        DrawMicLevel(false);
    }

    // ---------- Sesimi dene ----------

    private async void MicTest_Click(object sender, RoutedEventArgs e)
    {
        if (_micMeter is null or { Failed: true }) { ShowMicTest("Clips_MicFailed"); return; }
        ClearMicTest();
        var run = _micTestRun;
        ClipMicTestButton.IsEnabled = false;
        _micTestRecording = true;
        for (var left = MicTestSeconds; left > 0; left--)
        {
            ShowMicTest("Clips_TestSpeak", left);
            await Task.Delay(1000);
            if (run != _micTestRun) return; // sayfadan çıkıldı veya mikrofon değişti
        }
        _micTestRecording = false;
        ClipMicTestButton.IsEnabled = true;
        await PlayMicTestAsync();
    }

    private async void MicReplay_Click(object sender, RoutedEventArgs e) => await PlayMicTestAsync();

    /// <summary>Denemeyi klipte duyulacağı düzeyde çalar; düzey değişince yeniden konuşmak gerekmez.</summary>
    private async Task PlayMicTestAsync()
    {
        StopMicTestPlayer();
        var run = ++_micTestRun;
        ClipSound[] parts;
        lock (_micTest) parts = _micTest.ToArray();
        if (parts.Length == 0 || parts.Max(p => ClipBuffer.Peak(p.Samples)) < 60)
        {
            ClipMicReplayButton.Visibility = Visibility.Collapsed;
            ShowMicTest("Clips_TestSilent");
            return;
        }
        ClipMicReplayButton.Visibility = Visibility.Visible;
        var end = parts[^1].Time + parts[^1].Samples.Length / 2 * ClipBuffer.Second / ClipBuffer.SampleRate;
        var samples = ClipBuffer.Mix([parts], parts[0].Time, end, _settings.ClipMicrophoneVolume / 100d);
        try
        {
            _micTestPlayer = new System.Media.SoundPlayer(new MemoryStream(ClipChime.Wave(samples, 2)));
            _micTestPlayer.Play();
        }
        catch (Exception ex) { AppLog.Write("Mikrofon denemesi çalınamadı.", ex); ShowMicTest("Clips_PlayFailed"); return; }
        ShowMicTest("Clips_TestPlaying");
        await Task.Delay(TimeSpan.FromTicks(end - parts[0].Time));
        if (run == _micTestRun) ShowMicTest("Clips_TestDone");
    }

    private void ShowMicTest(string key, params object?[] arguments) => ClipMicTestText.Text = UiLocalization.FormatKey(key, arguments);

    private void StopMicTestPlayer()
    {
        _micTestPlayer?.Stop();
        _micTestPlayer?.Dispose();
        _micTestPlayer = null;
    }

    /// <summary>Deneme yalnızca bellekte durur ve sayfadan çıkınca silinir.</summary>
    private void ClearMicTest()
    {
        _micTestRun++;
        _micTestRecording = false;
        StopMicTestPlayer();
        lock (_micTest) _micTest.Clear();
        ClipMicTestButton.IsEnabled = true;
        ClipMicReplayButton.Visibility = Visibility.Collapsed;
        ClipMicTestText.Text = "";
    }

    private void ShowMicLevel()
    {
        var level = ClipBuffer.Level(Interlocked.Exchange(ref _micPeak, 0) * _settings.ClipMicrophoneVolume / 100d);
        // Hızlı yükselir, yaklaşık bir saniyede iner; bilgisayar yavaşsa da aynı sürede.
        var fall = Stopwatch.GetElapsedTime(_micDrawn).TotalSeconds;
        _micDrawn = Stopwatch.GetTimestamp();
        _micLevel = Math.Max(level, _micLevel - fall);
        DrawMicLevel(_micMeter?.Failed == true);
    }

    private void DrawMicLevel(bool failed)
    {
        ClipMicLevelScale.ScaleX = _micLevel;
        ClipMicLevel.SetResourceReference(W.Border.BackgroundProperty, _micLevel >= 0.99 ? "BadBrush" : _micLevel > 0.88 ? "WarnBrush" : "GoodBrush");
        ClipMicHint.Text = UiLocalization.TranslateKey(failed ? "Clips_MicFailed" : _micLevel >= 0.99 ? "Clips_MicLoud" : "Clips_MicHint");
    }
}
