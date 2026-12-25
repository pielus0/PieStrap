using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Storage.Streams;
using Windows.Media.Control;

namespace PieStrap.Services;

public sealed record NowPlayingTrackInfo(string SourceApp, string Title, string Artist, bool IsPlaying, byte[]? Artwork = null)
{
    public string TrackKey => $"{SourceApp}\n{Artist}\n{Title}";
    public string DisplayText => string.IsNullOrWhiteSpace(Artist) ? Title : $"{Artist} — {Title}";
}

/// <summary>Reads music metadata and sends playback commands through the selected Windows media session.</summary>
public static class MusicNowPlayingService
{
    private const int MaxArtworkBytes = 8 * 1024 * 1024;
    private const byte VkMediaNextTrack = 0xB0;
    private const byte VkMediaPrevTrack = 0xB1;
    private const byte VkMediaPlayPause = 0xB3;
    private const uint KeyeventfExtendedKey = 0x0001;
    private const uint KeyeventfKeyUp = 0x0002;
    private static string? _cachedArtworkTrackKey;
    private static byte[]? _cachedArtwork;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    public static async Task<NowPlayingTrackInfo?> GetCurrentTrackAsync(string sourceApp, bool includeArtwork = false)
    {
        try
        {
            var session = await FindSessionAsync(sourceApp);
            if (session is not null)
            {
                var playback = session.GetPlaybackInfo();
                var isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                var media = await session.TryGetMediaPropertiesAsync();
                var title = media?.Title?.Trim() ?? string.Empty;
                var artist = media?.Artist?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(title))
                {
                    byte[]? artwork = null;
                    var trackKey = $"{sourceApp}\n{artist}\n{title}";
                    if (includeArtwork)
                    {
                        if (string.Equals(_cachedArtworkTrackKey, trackKey, StringComparison.Ordinal))
                        {
                            artwork = _cachedArtwork;
                        }
                        else
                        {
                            artwork = await ReadArtworkAsync(media?.Thumbnail);
                            _cachedArtworkTrackKey = trackKey;
                            _cachedArtwork = artwork;
                        }
                    }

                    return new NowPlayingTrackInfo(DisplaySourceName(sourceApp), title, artist, isPlaying, artwork);
                }
            }
        }
        catch
        {
            // Media metadata is optional; a missing or unavailable session should not affect the launcher.
        }

        return string.Equals(sourceApp, "Spotify", StringComparison.OrdinalIgnoreCase)
            ? TryReadFromSpotifyWindow()
            : null;
    }

    public static async Task SkipPreviousAsync(string sourceApp)
    {
        var session = await FindSessionAsync(sourceApp);
        if (session is not null)
        {
            await session.TrySkipPreviousAsync();
            return;
        }
        SendSpotifyFallback(sourceApp, VkMediaPrevTrack);
    }

    public static async Task TogglePlayPauseAsync(string sourceApp)
    {
        var session = await FindSessionAsync(sourceApp);
        if (session is not null)
        {
            await session.TryTogglePlayPauseAsync();
            return;
        }
        SendSpotifyFallback(sourceApp, VkMediaPlayPause);
    }

    public static async Task SkipNextAsync(string sourceApp)
    {
        var session = await FindSessionAsync(sourceApp);
        if (session is not null)
        {
            await session.TrySkipNextAsync();
            return;
        }
        SendSpotifyFallback(sourceApp, VkMediaNextTrack);
    }

    private static async Task<GlobalSystemMediaTransportControlsSession?> FindSessionAsync(string sourceApp)
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var sessions = manager.GetSessions();
        foreach (var session in sessions)
        {
            if (MatchesSourceApp(session.SourceAppUserModelId, sourceApp)) return session;
        }

        if (string.Equals(sourceApp, "YouTubeMusic", StringComparison.OrdinalIgnoreCase) &&
            HasYouTubeMusicBrowserWindow())
        {
            var currentSession = manager.GetCurrentSession();
            if (currentSession is not null && IsBrowserSourceApp(currentSession.SourceAppUserModelId))
                return currentSession;

            foreach (var session in sessions)
            {
                if (IsBrowserSourceApp(session.SourceAppUserModelId)) return session;
            }
        }

        return null;
    }

    private static bool MatchesSourceApp(string appUserModelId, string sourceApp)
    {
        var id = appUserModelId ?? string.Empty;
        return sourceApp switch
        {
            "Spotify" => id.Contains("spotify", StringComparison.OrdinalIgnoreCase),
            "AppleMusic" => id.Contains("applemusic", StringComparison.OrdinalIgnoreCase)
                || id.Contains("apple.music", StringComparison.OrdinalIgnoreCase),
            "SoundCloud" => id.Contains("soundcloud", StringComparison.OrdinalIgnoreCase),
            "YouTubeMusic" => id.Contains("youtubemusic", StringComparison.OrdinalIgnoreCase)
                || id.Contains("youtube music", StringComparison.OrdinalIgnoreCase)
                || id.Contains("ytmusic", StringComparison.OrdinalIgnoreCase)
                // YouTube Music's Chrome PWA uses this app ID suffix; Edge PWA installs retain it too.
                || id.Contains("_crx_cinhimbnkkghhklpknlkffjgod", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static bool IsBrowserSourceApp(string appUserModelId)
    {
        var id = appUserModelId ?? string.Empty;
        return id.Contains("brave", StringComparison.OrdinalIgnoreCase)
            || id.Contains("chrome", StringComparison.OrdinalIgnoreCase)
            || id.Contains("msedge", StringComparison.OrdinalIgnoreCase)
            || id.Contains("microsoftedge", StringComparison.OrdinalIgnoreCase)
            || id.Contains("firefox", StringComparison.OrdinalIgnoreCase)
            || id.Contains("vivaldi", StringComparison.OrdinalIgnoreCase)
            || id.Contains("opera", StringComparison.OrdinalIgnoreCase)
            || id.Contains("chromium", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasYouTubeMusicBrowserWindow()
    {
        var found = false;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            GetWindowThreadProcessId(hWnd, out var processId);
            if (processId == 0) return true;

            try
            {
                using var process = Process.GetProcessById((int)processId);
                if (!IsBrowserProcess(process.ProcessName)) return true;

                var title = new StringBuilder(512);
                _ = GetWindowText(hWnd, title, title.Capacity);
                found = title.ToString().Contains("YouTube Music", StringComparison.OrdinalIgnoreCase)
                    || title.ToString().Contains("music.youtube.com", StringComparison.OrdinalIgnoreCase);
                return !found;
            }
            catch
            {
                return true;
            }
        }, IntPtr.Zero);
        return found;
    }

    private static bool IsBrowserProcess(string processName) => processName.Equals("brave", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("chrome", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("msedge", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("firefox", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("vivaldi", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("opera", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("chromium", StringComparison.OrdinalIgnoreCase);

    private static string DisplaySourceName(string sourceApp) => sourceApp switch
    {
        "AppleMusic" => "Apple Music",
        "SoundCloud" => "SoundCloud",
        "YouTubeMusic" => "YouTube Music",
        _ => "Spotify",
    };

    private static void SendSpotifyFallback(string sourceApp, byte mediaKey)
    {
        if (!string.Equals(sourceApp, "Spotify", StringComparison.OrdinalIgnoreCase) ||
            TryReadFromSpotifyWindow() is null)
            return;

        keybd_event(mediaKey, 0, KeyeventfExtendedKey, UIntPtr.Zero);
        keybd_event(mediaKey, 0, KeyeventfExtendedKey | KeyeventfKeyUp, UIntPtr.Zero);
    }

    private static async Task<byte[]?> ReadArtworkAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;

        try
        {
            using var stream = await thumbnail.OpenReadAsync();
            if (stream.Size is 0 or > MaxArtworkBytes) return null;

            using var reader = new DataReader(stream.GetInputStreamAt(0));
            var loaded = await reader.LoadAsync((uint)stream.Size);
            if (loaded == 0) return null;

            var bytes = new byte[loaded];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch
        {
            // Artwork is optional; missing or unreadable artwork must not hide track metadata.
            return null;
        }
    }

    private static NowPlayingTrackInfo? TryReadFromSpotifyWindow()
    {
        foreach (var process in Process.GetProcessesByName("Spotify"))
        {
            try
            {
                if (process.HasExited) continue;
                var title = process.MainWindowTitle?.Trim();
                if (string.IsNullOrWhiteSpace(title) ||
                    title.Equals("Spotify", StringComparison.OrdinalIgnoreCase) ||
                    title.Equals("Spotify Free", StringComparison.OrdinalIgnoreCase) ||
                    title.Equals("Spotify Premium", StringComparison.OrdinalIgnoreCase))
                    continue;

                var separator = title.IndexOf(" - ", StringComparison.Ordinal);
                if (separator > 0)
                {
                    var artist = title[..separator].Trim();
                    var song = title[(separator + 3)..].Trim();
                    if (!string.IsNullOrWhiteSpace(song))
                        return new NowPlayingTrackInfo("Spotify", song, artist, true);
                }
                return new NowPlayingTrackInfo("Spotify", title, string.Empty, true);
            }
            catch (Exception ex) { AppLog.Write("Spotify pencere başlığı okunamadı.", ex); }
            finally { process.Dispose(); }
        }
        return null;
    }
}
