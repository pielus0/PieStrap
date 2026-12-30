using System.Windows.Input;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class ClipTests
{
    private const long Second = ClipBuffer.Second;

    private static ClipBuffer Filled(int seconds, int keep)
    {
        var buffer = new ClipBuffer(TimeSpan.FromSeconds(keep));
        for (var i = 0; i < seconds * 10; i++) buffer.Add(new ClipFrame([1], i * Second / 10, i % 10 == 0));
        return buffer;
    }

    [Theory]
    [InlineData(100, 30)]
    [InlineData(31, 15)]
    public void Buffer_keeps_the_requested_length_and_starts_with_a_key_frame(int seconds, int keep)
    {
        var frames = Filled(seconds, keep).Snapshot().Frames;
        Assert.True(frames[0].Key);
        Assert.InRange((frames[^1].Time - frames[0].Time) / (double)Second, keep, keep + 1);
    }

    [Fact]
    public void Short_recording_is_kept_whole_and_empty_one_gives_nothing()
    {
        Assert.Equal(50, Filled(5, 30).Snapshot().Frames.Count);
        Assert.Empty(new ClipBuffer(TimeSpan.FromSeconds(30)).Snapshot().Frames);
    }

    [Fact]
    public void Frames_before_the_first_key_frame_are_left_out()
    {
        var buffer = new ClipBuffer(TimeSpan.FromSeconds(30));
        for (var i = 0; i < 6; i++) buffer.Add(new ClipFrame([1], i * Second, i == 2));
        Assert.Equal(2 * Second, buffer.Snapshot().Frames[0].Time);
    }

    [Fact]
    public void Clip_without_sound_has_no_sound_track() => Assert.Null(Filled(5, 30).Snapshot().Sound);

    [Fact]
    public void Sound_is_placed_by_time_and_gaps_stay_silent()
    {
        var part = Enumerable.Repeat((short)100, 9600).ToArray(); // 0,1 sn
        var mix = ClipBuffer.Mix([[new(part, 5 * Second), new(part, 5 * Second + Second / 2)]], 5 * Second, 6 * Second);
        Assert.Equal(96000, mix.Length);
        Assert.Equal(100, mix[0]);
        Assert.Equal(0, mix[20000]);
        Assert.Equal(100, mix[48000]);
        Assert.Equal(19200, mix.Count(s => s == 100));
    }

    [Fact]
    public void Small_timing_wobble_leaves_no_holes()
    {
        var part = Enumerable.Repeat((short)100, 960).ToArray(); // 10 ms
        var track = Enumerable.Range(0, 100).Select(i => new ClipSound(part, i * Second / 100 + (i % 2) * 20_000));
        Assert.All(ClipBuffer.Mix([track], 0, Second), s => Assert.Equal(100, s));
    }

    [Fact]
    public void Game_and_microphone_are_mixed_without_overflow()
    {
        var loud = Enumerable.Repeat((short)30000, 960).ToArray();
        Assert.Equal(short.MaxValue, ClipBuffer.Mix([[new(loud, 0)], [new(loud, 0)]], 0, Second)[0]);
    }

    [Fact]
    public void Each_track_has_its_own_volume()
    {
        var part = Enumerable.Repeat((short)1000, 960).ToArray();
        var mix = (double game, double mic) => (int)ClipBuffer.Mix([[new(part, 0)], [new(part, 0)]], 0, Second, game, mic)[0];
        Assert.Equal(2000, mix(1, 1));
        Assert.Equal(2500, mix(0.5, 2));
        Assert.Equal(1000, mix(0, 1));
        // Oyundan hiç ses gelmese de mikrofon kendi düzeyini korur.
        Assert.Equal(2000, ClipBuffer.Mix([[], [new(part, 0)]], 0, Second, 0, 2)[0]);
    }

    [Fact]
    public void Meter_is_empty_in_silence_and_full_at_the_limit()
    {
        Assert.Equal(0, ClipBuffer.Level(0));
        Assert.Equal(0, ClipBuffer.Level(10));
        Assert.Equal(1, ClipBuffer.Level(short.MaxValue));
        Assert.Equal(1, ClipBuffer.Level(60000));
        Assert.InRange(ClipBuffer.Level(3277), 0.59, 0.61); // -20 dB
        Assert.Equal(32768, ClipBuffer.Peak([5, short.MinValue, 7]));
    }

    [Fact]
    public void Sound_that_started_before_the_clip_is_cut()
    {
        var part = Enumerable.Range(0, 96000).Select(i => (short)(i / 2 / 100)).ToArray(); // 1 sn
        Assert.Equal(240, ClipBuffer.Mix([[new(part, 0)]], Second / 2, Second)[0]);
    }

    [Theory]
    [InlineData(1920, 1080, 1920, 1080)]
    [InlineData(2560, 1440, 1920, 1080)]
    [InlineData(3440, 1440, 2580, 1080)]
    [InlineData(801, 451, 800, 450)]
    public void Video_size_is_even_and_at_most_1080p(int width, int height, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), ClipRecorder.OutputSize(width, height));

    [Fact]
    public void Bitrate_stays_in_bounds()
    {
        Assert.Equal(16_000_000u, ClipRecorder.Bitrate(1920, 1080, 60));
        Assert.Equal(3_000_000u, ClipRecorder.Bitrate(320, 240, 30));
        Assert.True(ClipRecorder.Bitrate(5120, 1080, 60) <= 24_000_000);
    }

    [Theory]
    [InlineData("Ctrl+F8", ModifierKeys.Control, Key.F8)]
    [InlineData("Ctrl+Alt+Shift+K", ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.K)]
    [InlineData("Alt+5", ModifierKeys.Alt, Key.D5)]
    [InlineData("F9", ModifierKeys.None, Key.F9)]
    [InlineData("Insert", ModifierKeys.None, Key.Insert)]
    [InlineData("K", ModifierKeys.None, Key.K)]
    [InlineData("Shift+5", ModifierKeys.Shift, Key.D5)]
    [InlineData("Space", ModifierKeys.None, Key.Space)]
    public void Hotkey_survives_saving(string text, ModifierKeys modifiers, Key key)
    {
        var hotkey = ClipHotkey.Parse(text);
        Assert.Equal((modifiers, key), (hotkey.Modifiers, hotkey.Key));
        Assert.Equal(text, hotkey.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Escape")]
    [InlineData("LeftCtrl")]
    [InlineData("Alt+F4")]
    [InlineData("F12")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Nope")]
    [InlineData("Ctrl+999")]
    public void Unusable_hotkey_falls_back_to_the_default(string? text) => Assert.Equal(ClipHotkey.Default, ClipHotkey.Parse(text));

    [Fact]
    public void Typing_keys_work_only_in_game_and_every_valid_key_survives_saving()
    {
        Assert.True(ClipHotkey.Parse("K").OnlyInGame);
        Assert.True(ClipHotkey.Parse("Shift+K").OnlyInGame);
        Assert.False(ClipHotkey.Parse("Ctrl+K").OnlyInGame);
        Assert.False(ClipHotkey.Parse("F9").OnlyInGame);
        foreach (var key in Enum.GetValues<Key>().Distinct())
            foreach (var modifiers in new[] { ModifierKeys.None, ModifierKeys.Control, ModifierKeys.Alt | ModifierKeys.Shift })
                if (new ClipHotkey(modifiers, key) is { IsValid: true } hotkey) Assert.Equal(hotkey, ClipHotkey.Parse(hotkey.ToString()));
        Assert.Equal("Ctrl + Page Down", new ClipHotkey(ModifierKeys.Control, Key.PageDown).Display);
        Assert.Equal("Page Up", new ClipHotkey(ModifierKeys.None, Key.PageUp).Display);
    }

    [Fact]
    public void Chimes_are_short_audible_and_do_not_clip_or_click()
    {
        foreach (var sound in new[] { ClipChime.Saved(), ClipChime.Failed() })
        {
            Assert.InRange(sound.Length / 48000d, 0.2, 0.8);
            Assert.InRange(sound.Max(s => Math.Abs((int)s)), 4000, 20000);
            Assert.Equal(0, sound[0]);
            Assert.InRange((int)sound[^1], -20, 20);
            var wave = ClipChime.Wave(sound);
            Assert.Equal(44 + sound.Length * 2, wave.Length);
            using var player = new System.Media.SoundPlayer(new MemoryStream(wave));
            player.Load();
            Assert.True(player.IsLoadCompleted);
            Assert.Equal(192000, BitConverter.ToInt32(ClipChime.Wave(sound, 2), 28)); // stereo: saniyedeki bayt
        }
    }

    [Fact]
    public void Library_names_and_lists_clips()
    {
        var folder = Directory.CreateTempSubdirectory("piestrap-").FullName;
        try
        {
            var now = new DateTime(2026, 12, 31, 14, 5, 33);
            var first = ClipLibrary.NewFile(folder, "Doors: \"Hotel\" / 2?", now);
            Assert.Equal("Doors Hotel  2 2026-12-31 14-05-33.mp4", Path.GetFileName(first));
            File.WriteAllText(first, "x");
            var second = ClipLibrary.NewFile(folder, "Doors: \"Hotel\" / 2?", now);
            Assert.NotEqual(first, second);
            File.WriteAllText(second, "x");
            File.WriteAllText(Path.Combine(folder, "half.part.mp4"), "x");
            Assert.Equal(["Doors Hotel  2", "Doors Hotel  2"], ClipLibrary.List(folder).Select(c => c.Title));
            Assert.StartsWith("Roblox 2026", Path.GetFileName(ClipLibrary.NewFile(folder, "???", now)));
            Assert.Equal("My video", ClipLibrary.Title("My video.mp4"));
            Assert.Empty(ClipLibrary.List(Path.Combine(folder, "none")));
        }
        finally { Directory.Delete(folder, true); }
    }
}
