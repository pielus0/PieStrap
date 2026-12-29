using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PieStrap.Scenes;

/// <summary>
/// GIF'i ayrı bir iş parçacığında kare kare çözer. Kareler bellekte biriktirilmez; uzun GIF'ler belleği doldurmaz.
/// </summary>
internal sealed class GifPlayer : IDisposable
{
    private const int MaxPixels = 3840 * 2160;

    private readonly byte[] _file;
    private readonly ManualResetEventSlim _running = new(false);
    private readonly CancellationTokenSource _stop = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    public WriteableBitmap Image { get; }
    public int FrameCount { get; }

    private GifPlayer(byte[] file, int width, int height, int frames)
    {
        _file = file;
        FrameCount = frames;
        Image = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
    }

    /// <summary>Tek kareli veya aşırı büyük GIF'te null döner; o dosya düz resim gibi gösterilir.</summary>
    public static GifPlayer? Open(string path)
    {
        var file = File.ReadAllBytes(path);
        var decoder = Decoder(file);
        var (width, height) = ScreenSize(file);
        if (decoder.Frames.Count < 2 || width == 0 || height == 0 || (long)width * height > MaxPixels) return null;
        var player = new GifPlayer(file, width, height, decoder.Frames.Count);
        var first = new GifComposer(decoder, width, height);
        first.Draw(0);
        player.Show(first.Canvas);
        new Thread(player.Run) { IsBackground = true, Name = "GIF", Priority = ThreadPriority.BelowNormal }.Start();
        return player;
    }

    public void Play() => _running.Set();
    public void Pause() => _running.Reset();
    public void Dispose() => _stop.Cancel();

    private void Run()
    {
        try
        {
            var (width, height) = ScreenSize(_file);
            var composer = new GifComposer(Decoder(_file), width, height); // çözücü yalnızca onu açan iş parçacığında kullanılabilir
            var clock = new System.Diagnostics.Stopwatch();
            for (var i = 0; ; i = (i + 1) % FrameCount)
            {
                _running.Wait(_stop.Token);
                clock.Restart();
                var delay = composer.Draw(i);
                _dispatcher.Invoke(() => Show(composer.Canvas), DispatcherPriority.Render, _stop.Token);
                var rest = delay - (int)clock.ElapsedMilliseconds;
                if (_stop.Token.WaitHandle.WaitOne(Math.Max(rest, 5))) return;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Services.AppLog.Write("GIF oynatılamadı.", ex); } // bozuk kare: son görüntü ekranda kalır
    }

    private void Show(byte[] canvas)
    {
        if (_stop.IsCancellationRequested) return;
        Image.WritePixels(new System.Windows.Int32Rect(0, 0, Image.PixelWidth, Image.PixelHeight), canvas, Image.PixelWidth * 4, 0);
    }

    private static BitmapDecoder Decoder(byte[] file) => new GifBitmapDecoder(
        new MemoryStream(file, false), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);

    private static (int Width, int Height) ScreenSize(byte[] file) =>
        file.Length < 10 ? (0, 0) : (file[6] | file[7] << 8, file[8] | file[9] << 8);
}

/// <summary>GIF kareleri çoğunlukla yalnızca değişen dikdörtgeni taşır; bunları tam görüntüye birleştirir.</summary>
internal sealed class GifComposer(BitmapDecoder decoder, int width, int height)
{
    private byte[]? _saved;
    private (int X, int Y, int W, int H, int Disposal) _previous;

    public byte[] Canvas { get; } = new byte[width * height * 4];

    /// <summary>Kareyi çizer ve ekranda kalacağı süreyi (ms) döner. Kareler sırayla istenmelidir.</summary>
    public int Draw(int index)
    {
        if (index == 0) { Array.Clear(Canvas); _previous = default; }
        else if (_previous.Disposal == 2) ClearArea(_previous.X, _previous.Y, _previous.W, _previous.H);
        else if (_previous.Disposal == 3 && _saved is not null) _saved.CopyTo(Canvas, 0);

        var frame = decoder.Frames[index];
        var meta = frame.Metadata as BitmapMetadata;
        int Read(string query, int fallback) { try { return meta?.GetQuery(query) is { } v ? Convert.ToInt32(v) : fallback; } catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException) { return fallback; } }
        int left = Read("/imgdesc/Left", 0), top = Read("/imgdesc/Top", 0), disposal = Read("/grctlext/Disposal", 0), delay = Read("/grctlext/Delay", 10) * 10;

        if (disposal == 3) { _saved ??= new byte[Canvas.Length]; Canvas.CopyTo(_saved, 0); }
        var pixels = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int w = pixels.PixelWidth, h = pixels.PixelHeight;
        var patch = System.Buffers.ArrayPool<byte>.Shared.Rent(w * h * 4);
        try
        {
            pixels.CopyPixels(patch, w * 4, 0);
            for (var y = Math.Max(0, -top); y < h && y + top < height; y++)
                for (var x = Math.Max(0, -left); x < w && x + left < width; x++)
                {
                    var from = (y * w + x) * 4;
                    if (patch[from + 3] == 0) continue; // saydam nokta önceki kareyi korur
                    patch.AsSpan(from, 4).CopyTo(Canvas.AsSpan(((y + top) * width + x + left) * 4));
                }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(patch); }
        _previous = (left, top, w, h, disposal);
        return delay < 20 ? 100 : delay; // tarayıcılar da çok kısa süreleri 100 ms sayar
    }

    private void ClearArea(int left, int top, int w, int h)
    {
        int from = Math.Clamp(left, 0, width), to = Math.Clamp(left + w, 0, width);
        for (var y = Math.Max(top, 0); y < Math.Min(top + h, height); y++) Canvas.AsSpan((y * width + from) * 4, (to - from) * 4).Clear();
    }
}
