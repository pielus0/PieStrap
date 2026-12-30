using System.Media;

namespace PieStrap.Services;

/// <summary>Klip sesleri. Dosyadan okunmaz, burada üretilir: kaydedilince yükselen iki çan, kaydedilemeyince alçalan iki kalın nota.</summary>
internal static class ClipChime
{
    private const int Rate = 48000;
    private static readonly Lazy<SoundPlayer> SavedPlayer = new(() => Load(Saved()));
    private static readonly Lazy<SoundPlayer> FailedPlayer = new(() => Load(Failed()));

    public static void PlaySaved() => Play(SavedPlayer);
    public static void PlayFailed() => Play(FailedPlayer);

    internal static short[] Saved() => Render(0.55, (0, 1318.5, 0.16), (0.085, 1975.5, 0.2)); // mi, si
    internal static short[] Failed() => Render(0.55, (0, 440, 0.24), (0.13, 329.6, 0.28)); // la, mi

    private static short[] Render(double seconds, params (double Start, double Pitch, double Volume)[] notes)
    {
        var samples = new short[(int)(seconds * Rate)];
        for (var i = 0; i < samples.Length; i++)
        {
            var now = i / (double)Rate;
            var sum = 0d;
            foreach (var (start, pitch, volume) in notes)
            {
                var t = now - start;
                if (t < 0) continue;
                var wave = Math.Tau * pitch * t;
                // Üst sesler daha çabuk söner; çana benzeten budur.
                var tone = Math.Sin(wave) * Math.Exp(-t * 9) + 0.3 * Math.Sin(2 * wave) * Math.Exp(-t * 16) + 0.12 * Math.Sin(3 * wave) * Math.Exp(-t * 28);
                sum += tone * volume * Math.Min(1, t / 0.004);
            }
            var fade = Math.Min(1, (seconds - now) / 0.08); // sonda çıtırtı olmasın
            samples[i] = (short)(Math.Clamp(sum * fade, -1, 1) * short.MaxValue);
        }
        return samples;
    }

    internal static byte[] Wave(short[] samples, short channels = 1)
    {
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        var bytes = samples.Length * 2;
        writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write(channels); writer.Write(Rate); writer.Write(Rate * 2 * channels); writer.Write((short)(2 * channels)); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(bytes);
        foreach (var sample in samples) writer.Write(sample);
        return memory.ToArray();
    }

    private static SoundPlayer Load(short[] samples)
    {
        var player = new SoundPlayer(new MemoryStream(Wave(samples)));
        player.Load();
        return player;
    }

    private static void Play(Lazy<SoundPlayer> player)
    {
        try { player.Value.Play(); }
        catch (Exception ex) { AppLog.Write("Klip sesi çalınamadı.", ex); }
    }
}
