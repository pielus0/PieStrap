using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Oynarken son saniyeleri bellekte tutar, kısayola basınca klip olarak kaydeder; klipleri listeler ve oynatır.</summary>
public partial class MainWindow
{
    private const int ClipHotkeyId = 0x5043;
    private readonly DispatcherTimer _clipTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _clipPosition = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly SemaphoreSlim _clipGate = new(1, 1);
    private ClipRecorder? _clip;
    private DateTime _clipRetryUtc;
    private IntPtr _clipHotkeyWindow, _clipFrontHook;
    private WinEventHandler? _clipFrontChanged; // Windows kullandığı sürece bellekte kalmalı
    private bool _clipHotkeyTaken, _clipUnsupported, _clipPickingKey, _clipSeeking, _clipPlaying, _clipSaving;
    private string? _openClip, _clipMessage, _clipKeyHint;
    private int _clipListVersion;

    private void InitClips()
    {
        if (_settings.ClipSeconds is not (15 or 30 or 60)) _settings.ClipSeconds = 30;
        if (_settings.ClipFps is not (30 or 45 or 60)) _settings.ClipFps = 60;
        ClipsCheck.IsChecked = _settings.ClipsEnabled;
        ClipMicCheck.IsChecked = _settings.ClipMicrophone;
        InitClipSound();
        ClipSecondsBox.SelectedValue = _settings.ClipSeconds.ToString(CultureInfo.InvariantCulture);
        ClipFpsBox.SelectedValue = _settings.ClipFps.ToString(CultureInfo.InvariantCulture);
        ClipBorderHint.Visibility = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? Visibility.Collapsed : Visibility.Visible;
        _clipTimer.Tick += async (_, _) => await TickClipsAsync();
        ClipTrimRange.Changed += ClipTrimRange_Changed;
        _clipPosition.Tick += (_, _) => ShowClipPosition();
        _clipTimer.IsEnabled = _settings.ClipsEnabled;
        PreviewMouseDown += (_, _) => { if (!ClipHotkeyButton.IsMouseOver) EndClipKeyPicking(); };
        Deactivated += (_, _) => EndClipKeyPicking();
        ShowClipState();
    }

    // ---------- Kayıt ----------

    private async Task TickClipsAsync()
    {
        // Kaydetme sürerken kaydedici değiştirilmez.
        if (!_clipGate.Wait(0)) return;
        try
        {
            var windows = _settings.ClipsEnabled ? await Task.Run(FindRobloxWindows) : [];
            var front = DesktopInput.ForegroundProcessId();
            var target = windows.FirstOrDefault(w => w.ProcessId == front) ??
                         windows.FirstOrDefault(w => w.ProcessId == _clip?.ProcessId) ?? windows.FirstOrDefault();
            if (_clip is { } current)
            {
                if (target is not null && target.Handle == current.Window && !current.NeedsRestart) { await UpdateClipAppsAsync(current); ShowClipState(); return; }
                _clip = null;
                ReleaseClipHotkey();
                await Task.Run(current.Dispose);
            }
            if (target is not null && _settings.ClipsEnabled && DateTime.UtcNow >= _clipRetryUtc && IsRecordable(target.Handle))
            {
                var (fps, length, microphone, microphoneId) = (_settings.ClipFps, TimeSpan.FromSeconds(_settings.ClipSeconds), _settings.ClipMicrophone, _settings.ClipMicrophoneId);
                try
                {
                    _clip = await Task.Run(() => new ClipRecorder(target.Handle, target.ProcessId, fps, length, microphone, microphoneId));
                    _clipUnsupported = false;
                    _clipAppsUtc = default;
                    await UpdateClipAppsAsync(_clip);
                    if (!_clipPickingKey) RegisterClipHotkey();
                }
                catch (Exception ex)
                {
                    _clipUnsupported = ex is NotSupportedException;
                    _clipRetryUtc = DateTime.UtcNow.AddMinutes(_clipUnsupported ? 10 : 0.25);
                    AppLog.Write("Klip kaydı başlatılamadı.", ex);
                }
            }
            ShowClipState();
        }
        catch (Exception ex) { AppLog.Write("Klip kaydı güncellenemedi.", ex); }
        finally { _clipGate.Release(); }
    }

    /// <summary>Küçültülmüş veya henüz açılış boyundaki pencereden kayıt başlatılmaz.</summary>
    private static bool IsRecordable(IntPtr window) =>
        !IsIconic(window) && GetClientRect(window, out var area) && area.Right >= 320 && area.Bottom >= 240;

    private async Task RestartClipsAsync()
    {
        await _clipGate.WaitAsync();
        try
        {
            var old = _clip;
            _clip = null;
            _clipRetryUtc = default;
            _clipUnsupported = false;
            ReleaseClipHotkey();
            if (old is not null) await Task.Run(old.Dispose);
        }
        finally { _clipGate.Release(); }
        _clipTimer.IsEnabled = _settings.ClipsEnabled;
        if (_settings.ClipsEnabled) await TickClipsAsync(); else ShowClipState();
    }

    private void StopClips()
    {
        _clipTimer.Stop();
        StopMicMeter();
        CloseClipPlayer();
        ReleaseClipHotkey();
        if (_clipFrontHook != IntPtr.Zero) UnhookWinEvent(_clipFrontHook);
        _clipFrontHook = IntPtr.Zero;
        // Kaydedilen klip yarım kalmasın.
        if (!_clipGate.Wait(TimeSpan.FromSeconds(5))) return;
        var old = _clip;
        _clip = null;
        if (old is not null) Task.Run(old.Dispose).Wait(TimeSpan.FromSeconds(4));
    }

    private async Task SaveClipAsync()
    {
        if (_clipSaving) return;
        _clipSaving = true;
        await _clipGate.WaitAsync();
        try
        {
            if (_clip is not { } recorder) return;
            var game = _activePlaceId is null ? null : _lastResolvedGameTitle;
            var file = ClipLibrary.NewFile(ClipLibrary.Folder, game, DateTime.Now);
            var (gameVolume, microphoneVolume, appVolume) = (_settings.ClipGameVolume / 100d, _settings.ClipMicrophoneVolume / 100d, _settings.ClipAppsVolume / 100d);
            var length = await Task.Run(() => { Directory.CreateDirectory(ClipLibrary.Folder); return recorder.Save(file, gameVolume, microphoneVolume, appVolume); });
            if (length is not { } saved) return;
            // Oyun tam ekranken bildirim görünmeyebilir; ses her zaman duyulur ve klibe girmez.
            ClipChime.PlaySaved();
            _clipMessage = UiLocalization.FormatKey(recorder.SoundFailed ? "Clips_SavedSilent" : "Clips_Saved", Math.Round(saved.TotalSeconds));
            if (_currentPage.Tab == PageClips) RefreshClips();
        }
        catch (Exception ex)
        {
            AppLog.Write("Klip kaydedilemedi.", ex);
            ClipChime.PlayFailed();
            _clipMessage = UiLocalization.TranslateKey("Clips_SaveFailed");
            if (_settings.EnableNotifications) _windowsNotifications.Show("PieStrap", _clipMessage);
        }
        finally
        {
            _clipGate.Release();
            _clipSaving = false;
            ShowClipState();
        }
    }

    // ---------- Kısayol ----------

    private void RegisterClipHotkey()
    {
        ReleaseClipHotkey();
        if (_clipHotkeyWindow == IntPtr.Zero)
        {
            _clipHotkeyWindow = new WindowInteropHelper(this).EnsureHandle();
            HwndSource.FromHwnd(_clipHotkeyWindow)?.AddHook((IntPtr _, int message, IntPtr id, IntPtr _, ref bool handled) =>
            {
                if (message != ClipHotkey.Message || id != ClipHotkeyId) return IntPtr.Zero;
                handled = true;
                _ = SaveClipAsync();
                return IntPtr.Zero;
            });
        }
        if (_clipFrontHook == IntPtr.Zero)
        {
            _clipFrontChanged = (_, _, _, _, _, _, _) => { if (_clip is not null && !_clipPickingKey) RegisterClipHotkey(); };
            _clipFrontHook = SetWinEventHook(3, 3, IntPtr.Zero, _clipFrontChanged, 0, 0, 0); // öndeki pencere değişti
        }
        var hotkey = ClipHotkey.Parse(_settings.ClipHotkey);
        if (hotkey.OnlyInGame && DesktopInput.ForegroundProcessId() != _clip?.ProcessId) return;
        _clipHotkeyTaken = !hotkey.Register(_clipHotkeyWindow, ClipHotkeyId);
    }

    private void ReleaseClipHotkey()
    {
        if (_clipHotkeyWindow != IntPtr.Zero) ClipHotkey.UnregisterHotKey(_clipHotkeyWindow, ClipHotkeyId);
    }

    private void ClipHotkey_Click(object sender, RoutedEventArgs e)
    {
        _clipPickingKey = true;
        _clipKeyHint = null;
        ReleaseClipHotkey(); // aynı tuşa basınca klip kaydedilmesin
        ClipHotkeyButton.Focus();
        ShowClipState();
    }

    /// <summary>Tuş seçilirken bütün tuşlar buraya gelir; odağın nerede olduğu ve arama kısayolu karışmaz.</summary>
    private void PickClipKey(KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        if (key == Key.Escape) { EndClipKeyPicking(); return; }
        var modifiers = Keyboard.Modifiers & ~ModifierKeys.Windows;
        if (ClipHotkey.IsModifier(key)) return;
        var picked = new ClipHotkey(modifiers, key);
        if (!picked.IsValid)
        {
            _clipKeyHint = UiLocalization.TranslateKey("Clips_KeyBad");
            ShowClipState();
            return;
        }
        _settings.ClipHotkey = picked.ToString();
        _clipHotkeyTaken = false;
        SaveSettingsNow();
        EndClipKeyPicking();
    }

    private void EndClipKeyPicking()
    {
        if (!_clipPickingKey) return;
        _clipPickingKey = false;
        _clipKeyHint = null;
        if (_clip is not null) RegisterClipHotkey();
        ShowClipState();
    }

    // ---------- Ayarlar ----------

    private void ShowClipState()
    {
        var hotkey = ClipHotkey.Parse(_settings.ClipHotkey).Display;
        ClipHotkeyText.Text = _clipPickingKey ? UiLocalization.TranslateKey("Clips_PressKeys") : hotkey;
        ClipKeyHint.Text = !_clipPickingKey ? "" : _clipKeyHint ?? UiLocalization.TranslateKey("Clips_KeyHelp");
        ClipKeyHint.Visibility = _clipPickingKey ? Visibility.Visible : Visibility.Collapsed;
        ClipOptions.IsEnabled = _settings.ClipsEnabled;
        ClipStatus.Text = !_settings.ClipsEnabled ? ""
            : _clipUnsupported ? UiLocalization.TranslateKey("Clips_Unsupported")
            : _clip is null ? UiLocalization.TranslateKey("Clips_Waiting")
            : _clipHotkeyTaken ? UiLocalization.FormatKey("Clips_KeyTaken", hotkey)
            : UiLocalization.FormatKey(_clip.SoundFailed ? "Clips_RecordingSilent" : _clip.MicrophoneFailed ? "Clips_RecordingNoMic" : "Clips_Recording", hotkey, _settings.ClipSeconds);
        ClipStatus.Visibility = ClipStatus.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ClipMessage.Text = _clipMessage ?? "";
        ClipMessage.Visibility = _clipMessage is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ClipOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ClipsEnabled = ClipsCheck.IsChecked == true;
        _settings.ClipMicrophone = ClipMicCheck.IsChecked == true;
        if (int.TryParse(ClipSecondsBox.SelectedValue as string, out var seconds)) _settings.ClipSeconds = seconds;
        if (int.TryParse(ClipFpsBox.SelectedValue as string, out var fps)) _settings.ClipFps = fps;
        SaveSettingsNow();
        UpdateMicMeter();
        _ = RestartClipsAsync();
    }

    // ---------- Klipler ----------

    private async void RefreshClips()
    {
        var version = ++_clipListVersion;
        List<Clip> clips;
        try { clips = await Task.Run(() => ClipLibrary.List(ClipLibrary.Folder)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Klipler okunamadı.", ex); clips = []; }
        if (version != _clipListVersion) return;
        ClipList.Children.Clear();
        ClipsEmpty.Visibility = clips.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClipsFolderButton.Visibility = clips.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        var pictures = clips.Select(clip => (clip, card: AddClipCard(clip))).ToList();
        foreach (var (clip, (picture, details)) in pictures)
        {
            if (version != _clipListVersion) return;
            var (image, length) = await ReadClipAsync(clip.File);
            picture.Source = image;
            if (length > TimeSpan.Zero) details.Text = $"{ClipTime(length)} · {details.Text}";
        }
    }

    private (W.Image Picture, W.TextBlock Details) AddClipCard(Clip clip)
    {
        var picture = new W.Image { Stretch = System.Windows.Media.Stretch.UniformToFill, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var play = new W.TextBlock
        {
            Text = "\uE768", FontFamily = new("Segoe MDL2 Assets"), FontSize = 22, Foreground = System.Windows.Media.Brushes.White,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var circle = new W.Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = new System.Windows.Media.SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), Child = play };
        var open = new W.Button { Style = (Style)FindResource("LinkButton"), Padding = new Thickness(0), Height = 124, HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch };
        open.Content = new W.Grid { Height = 124, ClipToBounds = true, Children = { picture, circle } };
        open.SetResourceReference(BackgroundProperty, "SubCardBrush");
        System.Windows.Automation.AutomationProperties.SetName(open, UiLocalization.FormatKey("Clips_Play", clip.Title));
        open.Click += (_, _) => OpenClip(clip);

        var title = new W.TextBlock { Text = clip.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = clip.Title, Margin = new Thickness(0, 10, 0, 2) };
        var culture = CultureInfo.GetCultureInfo(_settings.Language == "tr" ? "tr-TR" : "en-US");
        var details = new W.TextBlock
        {
            Style = (Style)FindResource("CardHint"), Margin = new Thickness(0, 0, 0, 8),
            Text = $"{(clip.Bytes / 1048576d).ToString("0", culture)} MB · {clip.Created.ToString("d MMM HH:mm", culture)}",
        };
        var show = ClipCardButton("\uE838", "Clips_ShowFile");
        show.Click += (_, _) => ShowInFolder(clip.File);
        var delete = ClipCardButton("\uE74D", "Dlg_Delete");
        delete.Click += (_, _) => DeleteClip(clip);
        var card = new W.Border { Style = (Style)FindResource("SettingCard"), Width = 236, Padding = new Thickness(8), Margin = new Thickness(0, 0, 12, 12) };
        card.Child = new W.StackPanel
        {
            Children = { open, title, details, new W.StackPanel { Orientation = W.Orientation.Horizontal, Children = { show, delete } } },
        };
        ClipList.Children.Add(card);
        return (picture, details);
    }

    private W.Button ClipCardButton(string glyph, string textKey)
    {
        var text = UiLocalization.TranslateKey(textKey);
        var button = new W.Button
        {
            Style = (Style)FindResource("TileButton"), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 0), ToolTip = text,
            Content = new W.TextBlock { Text = glyph, FontFamily = new("Segoe MDL2 Assets"), FontSize = 13 },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        return button;
    }

    private static string ClipTime(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";

    /// <summary>Küçük resmi ve süreyi Windows'un kendisi verir.</summary>
    private static async Task<(BitmapSource?, TimeSpan)> ReadClipAsync(string file)
    {
        try
        {
            return await Task.Run(async () =>
            {
                var item = await Windows.Storage.StorageFile.GetFileFromPathAsync(file);
                var video = await item.Properties.GetVideoPropertiesAsync();
                using var thumbnail = await item.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.VideosView, 440);
                if (thumbnail is null || thumbnail.Type != Windows.Storage.FileProperties.ThumbnailType.Image) return ((BitmapSource?)null, video.Duration);
                using var stream = thumbnail.AsStreamForRead();
                BitmapSource image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                image.Freeze();
                return (image, video.Duration);
            });
        }
        catch (Exception ex) { AppLog.Write("Klibin küçük resmi okunamadı.", ex); return (null, TimeSpan.Zero); }
    }

    private void DeleteClip(Clip clip)
    {
        if (MessageBox.Show(this, UiLocalization.FormatKey("Clips_DeleteAsk", clip.Title), UiLocalization.TranslateKey("Clips_Delete"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Delete") != MessageBoxResult.Yes) return;
        if (_openClip == clip.File) CloseClipPlayer();
        _ = DeleteAsync();

        async Task DeleteAsync()
        {
            try
            {
                await Task.Delay(300); // oynatıcı dosyayı bıraksın
                await Task.Run(() => Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(clip.File,
                    Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                AppLog.Write("Klip silinemedi.", ex);
                _clipMessage = UiLocalization.TranslateKey("Clips_DeleteFailed");
                ShowClipState();
            }
            RefreshClips();
        }
    }

    private void ClipsFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(ClipLibrary.Folder) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { AppLog.Write("Klip klasörü açılamadı.", ex); }
    }

    // ---------- Oynatıcı ----------

    private void OpenClip(Clip clip)
    {
        EndClipTrim();
        _openClip = clip.File;
        ClipPlayerTitle.Text = clip.Title;
        ClipPlayer.Visibility = Visibility.Visible;
        ClipVideo.Source = new Uri(clip.File);
        PlayClip(true);
        Dispatcher.BeginInvoke(() => ClipPlayer.BringIntoView(), DispatcherPriority.Background);
    }

    private void PlayClip(bool play)
    {
        _clipPlaying = play;
        if (play && _clipTrimming && (ClipVideo.Position.TotalSeconds < ClipTrimRange.Start || ClipVideo.Position.TotalSeconds >= ClipTrimRange.End - 0.1))
            ClipVideo.Position = TimeSpan.FromSeconds(ClipTrimRange.Start);
        if (play) ClipVideo.Play(); else ClipVideo.Pause();
        _clipPosition.IsEnabled = play;
        ClipPlayGlyph.Text = play ? "\uE769" : "\uE768";
        System.Windows.Automation.AutomationProperties.SetName(ClipPlayButton, UiLocalization.TranslateKey(play ? "Clips_Pause" : "Clips_Resume"));
    }

    private void CloseClipPlayer()
    {
        if (_openClip is null) return;
        _openClip = null;
        EndClipTrim();
        _clipPosition.Stop();
        ClipVideo.Close();
        ClipVideo.Source = null;
        ClipPlayer.Visibility = Visibility.Collapsed;
    }

    private void ShowClipPosition()
    {
        if (!ClipVideo.NaturalDuration.HasTimeSpan) return;
        if (_clipTrimming) FollowClipTrim();
        _clipSeeking = true;
        ClipSeek.Maximum = ClipVideo.NaturalDuration.TimeSpan.TotalSeconds;
        ClipSeek.Value = ClipVideo.Position.TotalSeconds;
        _clipSeeking = false;
        ClipPosition.Text = $"{ClipTime(ClipVideo.Position)} / {ClipTime(ClipVideo.NaturalDuration.TimeSpan)}";
    }

    private void ClipSeek_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_clipSeeking) ClipVideo.Position = TimeSpan.FromSeconds(e.NewValue);
    }

    private void ClipPlay_Click(object sender, RoutedEventArgs e) => PlayClip(!_clipPlaying);
    private void ClipVideo_Click(object sender, MouseButtonEventArgs e) => PlayClip(!_clipPlaying);
    private void ClipClose_Click(object sender, RoutedEventArgs e) => CloseClipPlayer();
    private void ClipVideo_Opened(object sender, RoutedEventArgs e) => ShowClipPosition();

    private void ClipVideo_Ended(object sender, RoutedEventArgs e)
    {
        PlayClip(false);
        ClipVideo.Position = _clipTrimming ? TimeSpan.FromSeconds(ClipTrimRange.Start) : TimeSpan.Zero;
        ShowClipPosition();
    }

    private void ClipVideo_Failed(object sender, ExceptionRoutedEventArgs e)
    {
        AppLog.Write("Klip oynatılamadı.", e.ErrorException);
        CloseClipPlayer();
        _clipMessage = UiLocalization.TranslateKey("Clips_PlayFailed");
        ShowClipState();
    }

    private delegate void WinEventHandler(IntPtr hook, uint type, IntPtr window, int item, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventHandler handler, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [StructLayout(LayoutKind.Sequential)] private struct ClientArea { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out ClientArea area);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
}
