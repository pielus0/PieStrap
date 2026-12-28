using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PieStrap.Services;

namespace PieStrap;

/// <summary>Ekranda seçili müzik uygulamasında çalan şarkıyı gösterir.</summary>
public partial class MusicOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private static readonly Brush PlayingBrush = CreateFrozenBrush(0x92, 0x75, 0xFF);
    private static readonly Brush PausedBrush = CreateFrozenBrush(0x9C, 0xA3, 0xAF);

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private string _position = "TopLeft";
    private bool _controlsEnabled = true;
    private bool _playbackActionInProgress;
    private readonly DispatcherTimer _hideControlsTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    public event Func<Task>? PlaybackActionRequested;

    public string MusicSourceApp { get; set; } = "Spotify";

    public MusicOverlayWindow()
    {
        InitializeComponent();
        _hideControlsTimer.Tick += (_, _) =>
        {
            _hideControlsTimer.Stop();
            ControlsPanel.Visibility = Visibility.Collapsed;
        };
        SourceInitialized += (_, _) => ApplyWindowStyles();
        SizeChanged += (_, _) => UpdatePlacement();
        Loaded += (_, _) => UpdatePlacement();
        Closed += (_, _) => _hideControlsTimer.Stop();
    }

    public void SetPosition(string? position)
    {
        _position = position is "TopLeft" or "TopRight" or "BottomLeft" or "BottomRight" ? position : "TopLeft";
        UpdatePlacement();
    }

    public void SetControlsEnabled(bool enabled)
    {
        if (_controlsEnabled == enabled) return;
        _controlsEnabled = enabled;
        if (!enabled)
        {
            _hideControlsTimer.Stop();
            ControlsPanel.Visibility = Visibility.Collapsed;
        }
        ApplyWindowStyles();
    }

    public void UpdateTrack(NowPlayingTrackInfo track)
    {
        TrackText.Text = track.DisplayText;
        MusicDot.Fill = track.IsPlaying ? PlayingBrush : PausedBrush;
        var platform = PlatformBrush(track.SourceApp);
        PlayPauseButton.Background = platform;
        PlayPauseButton.BorderBrush = platform;
        PlayPauseIcon.Data = Geometry.Parse(track.IsPlaying
            ? "M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z"
            : "M4,2 L14,8 L4,14 Z");
        UpdatePlacement();
    }

    private void ApplyWindowStyles()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        var updated = (style | WsExToolWindow | WsExNoActivate) & ~WsExTransparent;
        if (!_controlsEnabled) updated |= WsExTransparent;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(updated));
    }

    private void RootPanel_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _hideControlsTimer.Stop();
        if (_controlsEnabled) ControlsPanel.Visibility = Visibility.Visible;
    }

    private void RootPanel_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_controlsEnabled) _hideControlsTimer.Start();
    }

    private static System.Windows.Media.SolidColorBrush PlatformBrush(string sourceApp)
    {
        var (r, g, b) = sourceApp switch
        {
            "Apple Music" => (0xFA, 0x24, 0x3C),
            "SoundCloud" => (0xFF, 0x55, 0x00),
            "YouTube Music" => (0xFF, 0x00, 0x00),
            _ => (0x1D, 0xB9, 0x54), // Spotify
        };
        return new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb((byte)r, (byte)g, (byte)b));
    }

    private async void Prev_Click(object sender, RoutedEventArgs e)
    {
        await RunPlaybackActionAsync(() => MusicNowPlayingService.SkipPreviousAsync(MusicSourceApp));
    }

    private async void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        await RunPlaybackActionAsync(() => MusicNowPlayingService.TogglePlayPauseAsync(MusicSourceApp));
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        await RunPlaybackActionAsync(() => MusicNowPlayingService.SkipNextAsync(MusicSourceApp));
    }

    private async Task RunPlaybackActionAsync(Func<Task> action)
    {
        if (_playbackActionInProgress) return;
        _playbackActionInProgress = true;
        SetPlaybackButtonsEnabled(false);
        try
        {
            await action();
            await Task.Delay(250);
            if (PlaybackActionRequested is not null)
                await PlaybackActionRequested.Invoke();
        }
        catch (Exception ex)
        {
            AppLog.Write("Müzik kontrolü çalıştırılamadı.", ex);
        }
        finally
        {
            _playbackActionInProgress = false;
            SetPlaybackButtonsEnabled(true);
        }
    }

    private void SetPlaybackButtonsEnabled(bool enabled)
    {
        PrevButton.IsEnabled = enabled;
        PlayPauseButton.IsEnabled = enabled;
        NextButton.IsEnabled = enabled;
    }

    private void UpdatePlacement()
    {
        var workArea = SystemParameters.WorkArea;
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : Height;
        if (double.IsNaN(width) || width <= 0) width = 200;
        if (double.IsNaN(height) || height <= 0) height = 34;

        bool right = _position is "TopRight" or "BottomRight";
        bool bottom = _position is "BottomLeft" or "BottomRight";

        Left = right ? workArea.Right - width - 16 : workArea.Left + 16;
        Top = bottom ? workArea.Bottom - height - 16 : workArea.Top + 16;
    }
}
