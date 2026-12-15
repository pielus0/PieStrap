using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Storage.Streams;
using Windows.Media.Control;

namespace FStrap.Services;

public sealed record SpotifyTrackInfo(string Title, string Artist, bool IsPlaying, byte[]? Artwork = null)
{
    public string TrackKey => $"{Artist}\n{Title}";
    public string DisplayText => string.IsNullOrWhiteSpace(Artist) ? Title : $"{Artist} — {Title}";
}

/// <summary>Reads the currently playing Spotify track and sends media controls via Windows SMTC.</summary>
public static class SpotifyNowPlayingService
{
    private const int MaxArtworkBytes = 8 * 1024 * 1024;
    private static string? _cachedArtworkTrackKey;
    private static byte[]? _cachedArtwork;

    private const byte VkMediaNextTrack = 0xB0;
    private const byte VkMediaPrevTrack = 0xB1;
    private const byte VkMediaPlayPause = 0xB3;
    private const uint KeyeventfExtendedKey = 0x0001;
    private const uint KeyeventfKeyUp = 0x0002;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    public static async Task<SpotifyTrackInfo?> GetCurrentTrackAsync(bool includeArtwork = false)
    {
        try
        {
            var spotifySession = await FindSpotifySessionAsync();
            if (spotifySession is not null)
            {
                var playback = spotifySession.GetPlaybackInfo();
                var isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                var media = await spotifySession.TryGetMediaPropertiesAsync();
                var title = media?.Title?.Trim() ?? string.Empty;
                var artist = media?.Artist?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(title))
                {
                    byte[]? artwork = null;
                    var trackKey = $"{artist}\n{title}";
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

                    return new SpotifyTrackInfo(title, artist, isPlaying, artwork);
                }
            }
        }
        catch
        {
            // Fall back to Spotify window title if SMTC is unavailable.
        }

        return TryReadFromSpotifyWindow();
    }

    public static async Task SkipPreviousAsync()
    {
        try
        {
            var session = await FindSpotifySessionAsync();
            if (session is not null && await session.TrySkipPreviousAsync()) return;
        }
        catch { }
        SendMediaKey(VkMediaPrevTrack);
    }

    public static async Task TogglePlayPauseAsync()
    {
        try
        {
            var session = await FindSpotifySessionAsync();
            if (session is not null && await session.TryTogglePlayPauseAsync()) return;
        }
        catch { }
        SendMediaKey(VkMediaPlayPause);
    }

    public static async Task SkipNextAsync()
    {
        try
        {
            var session = await FindSpotifySessionAsync();
            if (session is not null && await session.TrySkipNextAsync()) return;
        }
        catch { }
        SendMediaKey(VkMediaNextTrack);
    }

    private static async Task<GlobalSystemMediaTransportControlsSession?> FindSpotifySessionAsync()
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        foreach (var session in manager.GetSessions())
        {
            if (session.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase))
                return session;
        }
        return null;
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
            // Album art is optional; missing or unreadable artwork must not hide track metadata.
            return null;
        }
    }

    private static void SendMediaKey(byte vk)
    {
        keybd_event(vk, 0, KeyeventfExtendedKey, UIntPtr.Zero);
        keybd_event(vk, 0, KeyeventfExtendedKey | KeyeventfKeyUp, UIntPtr.Zero);
    }

    private static SpotifyTrackInfo? TryReadFromSpotifyWindow()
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
                        return new SpotifyTrackInfo(song, artist, true);
                }
                return new SpotifyTrackInfo(title, string.Empty, true);
            }
            catch { }
            finally { process.Dispose(); }
        }
        return null;
    }
}
