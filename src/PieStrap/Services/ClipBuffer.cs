namespace PieStrap.Services;

/// <summary>Kodlanmış tek bir video karesi. Zamanlar 100 ns'liktir ve bütün kaynaklarda aynı saatten gelir.</summary>
internal sealed record ClipFrame(byte[] Data, long Time, bool Key);

/// <summary>Hoparlörden veya mikrofondan gelen 48 kHz, stereo, 16 bit ses parçası.</summary>
internal sealed record ClipSound(short[] Samples, long Time);

/// <summary>Son birkaç saniyeyi bellekte tutar; diske yalnızca klip kaydedilince yazılır.</summary>
internal sealed class ClipBuffer(TimeSpan length)
{
    public const int SampleRate = 48000;
    public const long Second = 10_000_000;

    private readonly object _gate = new();
    private readonly Queue<ClipFrame> _frames = new();
    private readonly Dictionary<int, Queue<ClipSound>> _sounds = new();

    /// <summary>Ses izleri; bunların dışındaki numaralar seçilen uygulamaların işlem kimlikleridir.</summary>
    public const int Game = 0, Microphone = 1;

    public void Add(ClipFrame frame)
    {
        lock (_gate)
        {
            _frames.Enqueue(frame);
            // Video ancak anahtar kareden başlayabilir: baştaki grup, sonraki anahtar kare de yeterince eskiyse atılır.
            while (_frames.Skip(1).FirstOrDefault(f => f.Key) is { } next && frame.Time - next.Time >= length.Ticks)
                while (_frames.Peek() != next) _frames.Dequeue();
        }
    }

    public void Add(ClipSound sound, int track)
    {
        lock (_gate)
        {
            if (!_sounds.TryGetValue(track, out var queue)) _sounds[track] = queue = new();
            queue.Enqueue(sound);
            // Kapanan uygulamanın sesi de zamanı geçince atılır.
            foreach (var (id, old) in _sounds)
            {
                while (old.Count > 0 && sound.Time - old.Peek().Time > length.Ticks + 4 * Second) old.Dequeue();
                if (old.Count == 0) _sounds.Remove(id);
            }
        }
    }

    /// <summary>Anahtar kareyle başlayan görüntüyü ve ona denk gelen, karıştırılmış sesi verir.</summary>
    /// <param name="gameVolume">1 sesi olduğu gibi bırakır.</param>
    public (IReadOnlyList<ClipFrame> Frames, short[]? Sound) Snapshot(double gameVolume = 1, double microphoneVolume = 1, double appVolume = 1)
    {
        lock (_gate)
        {
            var frames = _frames.SkipWhile(f => !f.Key).ToList();
            if (frames.Count < 2) return ([], null);
            return (frames, _sounds.Count == 0 ? null : Mix(_sounds.Values, frames[0].Time, frames[^1].Time,
                _sounds.Keys.Select(id => id switch { Game => gameVolume, Microphone => microphoneVolume, _ => appVolume }).ToArray()));
        }
    }

    public static int Peak(short[] samples)
    {
        var peak = 0;
        foreach (var sample in samples) peak = Math.Max(peak, Math.Abs((int)sample));
        return peak;
    }

    /// <summary>Tepe değerini göstergede 0-1 arasına çevirir. Kulak gibi desibelle ölçülür: -50 dB boş, 0 dB dolu.</summary>
    public static double Level(double peak) => peak <= 0 ? 0 : Math.Clamp(1 + 20 * Math.Log10(peak / short.MaxValue) / 50, 0, 1);

    /// <summary>Parçaları zamanlarına göre yerleştirir; Roblox susunca gelmeyen kısımlar sessiz kalır.</summary>
    internal static short[] Mix(IEnumerable<IEnumerable<ClipSound>> tracks, long from, long to, params double[] volumes)
    {
        var output = new short[Math.Max(0, (to - from) * SampleRate / Second) * 2];
        var number = 0;
        foreach (var track in tracks)
        {
            var volume = number < volumes.Length ? volumes[number] : 1;
            number++;
            long? expected = null;
            foreach (var sound in track)
            {
                var position = (long)Math.Round((sound.Time - from) * (double)SampleRate / Second);
                // Zaman damgaları birkaç ms oynar; küçük farklarda parçalar uç uca eklenir, yoksa çıtırtı olur.
                if (expected is { } end && Math.Abs(position - end) < SampleRate / 25) position = end;
                expected = position + sound.Samples.Length / 2;
                for (var i = 0; i < sound.Samples.Length; i++)
                {
                    var target = position * 2 + i;
                    if (target < 0 || target >= output.Length) continue;
                    output[target] = (short)Math.Clamp(output[target] + (int)Math.Round(sound.Samples[i] * volume), short.MinValue, short.MaxValue);
                }
            }
        }
        return output;
    }
}
