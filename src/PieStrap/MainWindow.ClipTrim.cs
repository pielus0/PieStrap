using System.Globalization;
using System.Windows;
using PieStrap.Services;

namespace PieStrap;

/// <summary>Açık klibin bir bölümünü yeni klip olarak kaydeder; eski klibe dokunulmaz.</summary>
public partial class MainWindow
{
    private bool _clipTrimming, _clipTrimBusy;

    private async void ClipTrim_Click(object sender, RoutedEventArgs e)
    {
        if (_clipTrimming) { EndClipTrim(); return; }
        if (_openClip is not { } file || _clipTrimBusy || !ClipVideo.NaturalDuration.HasTimeSpan) return;
        _clipTrimBusy = true;
        try
        {
            var starts = await Task.Run(() => ClipTrimmer.Starts(file));
            if (_openClip != file) return;
            PlayClip(false);
            ClipTrimRange.Load(ClipVideo.NaturalDuration.TimeSpan.TotalSeconds, starts.Select(s => s.TotalSeconds).ToList());
            _clipTrimming = true;
            ShowClipTrim();
            ClipVideo.Position = TimeSpan.FromSeconds(ClipTrimRange.Start);
        }
        catch (Exception ex) { ClipTrimFailed(ex); }
        finally { _clipTrimBusy = false; }
    }

    private void ClipTrimRange_Changed(double seconds)
    {
        if (_clipPlaying) PlayClip(false);
        ClipVideo.Position = TimeSpan.FromSeconds(seconds);
        ShowClipTrim();
    }

    private void ShowClipTrim()
    {
        ClipTrimPanel.Visibility = ClipTrimRange.Visibility = _clipTrimming ? Visibility.Visible : Visibility.Collapsed;
        ClipSeek.Visibility = ClipPosition.Visibility = _clipTrimming ? Visibility.Collapsed : Visibility.Visible;
        if (!_clipTrimming) return;
        var culture = CultureInfo.GetCultureInfo(_settings.Language == "tr" ? "tr-TR" : "en-US");
        string Text(double seconds) => $"{(int)seconds / 60}:{(seconds % 60).ToString("00.0", culture)}";
        ClipTrimText.Text = UiLocalization.FormatKey("Clips_TrimRange", Text(ClipTrimRange.Start), Text(ClipTrimRange.End), (ClipTrimRange.End - ClipTrimRange.Start).ToString("0.0", culture));
    }

    private void EndClipTrim()
    {
        _clipTrimming = false;
        ShowClipTrim();
    }

    /// <summary>Kırparken oynatınca yalnızca tutulacak bölüm oynar.</summary>
    private void FollowClipTrim()
    {
        var now = ClipVideo.Position.TotalSeconds;
        if (now >= ClipTrimRange.End)
        {
            PlayClip(false);
            ClipVideo.Position = TimeSpan.FromSeconds(ClipTrimRange.Start);
            now = ClipTrimRange.Start;
        }
        ClipTrimRange.Position = now;
    }

    private async void ClipTrimSave_Click(object sender, RoutedEventArgs e)
    {
        if (_openClip is not { } file || !_clipTrimming || _clipTrimBusy) return;
        _clipTrimBusy = true;
        ClipTrimSaveButton.IsEnabled = false;
        try
        {
            PlayClip(false);
            var (start, end) = (TimeSpan.FromSeconds(ClipTrimRange.Start), TimeSpan.FromSeconds(ClipTrimRange.End));
            var target = ClipLibrary.NewFile(ClipLibrary.Folder, ClipLibrary.Title(Path.GetFileName(file)), DateTime.Now);
            await Task.Run(() => ClipTrimmer.Save(file, target, start, end));
            _clipMessage = UiLocalization.FormatKey("Clips_TrimSaved", Math.Round((end - start).TotalSeconds));
            if (_openClip == file) CloseClipPlayer();
            RefreshClips();
            ShowClipState();
        }
        catch (Exception ex) { ClipTrimFailed(ex); }
        finally
        {
            _clipTrimBusy = false;
            ClipTrimSaveButton.IsEnabled = true;
        }
    }

    private void ClipTrimCancel_Click(object sender, RoutedEventArgs e) => EndClipTrim();

    private void ClipTrimFailed(Exception ex)
    {
        AppLog.Write("Klip kırpılamadı.", ex);
        _clipMessage = UiLocalization.TranslateKey("Clips_TrimFailed");
        ShowClipState();
    }
}
