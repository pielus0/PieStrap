using Vortice.MediaFoundation;

namespace PieStrap.Services;

/// <summary>
/// Klibin bir bölümünü yeni dosyaya kopyalar. Görüntü ve ses yeniden kodlanmaz: kalite aynı kalır, ekran kartı yorulmaz.
/// Bu yüzden bölüm yalnızca bir anahtar karede başlayabilir.
/// </summary>
internal static class ClipTrimmer
{
    private const int AnyStream = unchecked((int)0xFFFFFFFE), AllStreams = unchecked((int)0xFFFFFFFE), FirstVideo = unchecked((int)0xFFFFFFFC);

    /// <summary>Klibin başlayabileceği yerler, baştan sona.</summary>
    public static List<TimeSpan> Starts(string file)
    {
        var starts = new List<TimeSpan>();
        MediaFactory.MFStartup(false).CheckError();
        try
        {
            using var reader = MediaFactory.MFCreateSourceReaderFromURL(file, null!);
            reader.SetStreamSelection(AllStreams, false);
            reader.SetStreamSelection(FirstVideo, true);
            while (Read(reader, FirstVideo, out _) is { } sample)
                using (sample)
                    if (IsKey(sample)) starts.Add(TimeSpan.FromTicks(sample.SampleTime));
        }
        finally { MediaFactory.MFShutdown(); }
        return starts;
    }

    /// <param name="start"><see cref="Starts"/> sonucundan bir an.</param>
    public static void Save(string source, string target, TimeSpan start, TimeSpan end)
    {
        var partial = Path.ChangeExtension(target, ".part.mp4");
        MediaFactory.MFStartup(false).CheckError();
        try
        {
            Copy(source, partial, start.Ticks, end.Ticks);
            File.Move(partial, target);
        }
        catch
        {
            try { File.Delete(partial); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        finally { MediaFactory.MFShutdown(); }
    }

    private static void Copy(string source, string target, long start, long end)
    {
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(source, null!);
        using var options = MediaFactory.MFCreateAttributes(1);
        options.Set(SinkWriterAttributeKeys.DisableThrottling, 1u);
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(target, null!, options);
        var streams = new Dictionary<int, (int Target, bool Video)>();
        for (var i = 0; i < 8; i++)
        {
            IMFMediaType type;
            try { type = reader.GetNativeMediaType(i, 0); }
            catch (SharpGen.Runtime.SharpGenException) { break; } // başka akış yok
            using (type)
            {
                reader.SetStreamSelection(i, true);
                reader.SetCurrentMediaType(i, type);
                var stream = writer.AddStream(type);
                writer.SetInputMediaType(stream, type, null!);
                streams[i] = (stream, type.MajorType == MediaTypeGuids.Video);
            }
        }
        writer.BeginWriting();
        var frames = 0;
        while (Read(reader, AnyStream, out var index) is { } sample)
        {
            using (sample)
            {
                var time = sample.SampleTime;
                if (time < start || time >= end) continue;
                var (stream, video) = streams[index];
                if (video && frames++ == 0 && !IsKey(sample)) throw new InvalidDataException("Bölüm anahtar kareyle başlamıyor.");
                sample.SampleTime = time - start;
                if (time + sample.SampleDuration > end) sample.SampleDuration = end - time;
                writer.WriteSample(stream, sample);
            }
        }
        if (frames == 0) throw new InvalidDataException("Seçilen bölümde görüntü yok.");
        writer.Finalize();
    }

    private static bool IsKey(IMFSample sample) => sample.GetUInt32(SampleAttributeKeys.CleanPoint, out var clean).Success && clean != 0;

    /// <summary>Sıradaki örnek; dosya bitince null.</summary>
    private static IMFSample? Read(IMFSourceReader reader, int stream, out int index)
    {
        while (true)
        {
            var sample = reader.ReadSample(stream, SourceReaderControlFlag.None, out index, out var flags, out _);
            if (sample is not null) return sample;
            if (flags.HasFlag(SourceReaderFlag.EndOfStream)) return null;
        }
    }
}
