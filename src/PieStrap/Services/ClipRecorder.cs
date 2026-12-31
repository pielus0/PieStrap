using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace PieStrap.Services;

/// <summary>
/// Roblox penceresinin son saniyelerini kaydeder. Görüntüyü Windows'un pencere yakalamasından alır, ekran kartının
/// kendi video kodlayıcısına verir; oyunun içine girmez ve kareleri işlemciye indirmez.
/// </summary>
internal sealed unsafe class ClipRecorder : IDisposable
{
    private const int MaxHeight = 1080, MaxWaiting = 3, Surfaces = 8 + MaxWaiting;
    private readonly object _gate = new();
    private readonly int _fps;
    private readonly ClipBuffer _buffer;
    // Kodlayıcı meşgulken gelen kareler atılmaz, burada kısa süre sıra bekler. İkisine de _waiting kilidiyle dokunulur.
    private readonly Queue<IMFSample> _waiting = new();
    private int _encoderFree;
    private readonly Dictionary<nint, (ID3D11Texture2D Texture, ID3D11VideoProcessorInputView View)> _inputs = new();
    private readonly ID3D11Texture2D[] _surfaces = new ID3D11Texture2D[Surfaces];
    private readonly ID3D11VideoProcessorOutputView[] _outputs = new ID3D11VideoProcessorOutputView[Surfaces];
    private readonly List<IDisposable> _owned = new();

    private ID3D11Device _device = null!;
    private ID3D11VideoDevice _videoDevice = null!;
    private ID3D11VideoContext _videoContext = null!;
    private ID3D11VideoProcessorEnumerator _converterInfo = null!;
    private ID3D11VideoProcessor _converter = null!;
    private IMFActivate? _activate;
    private IMFTransform _encoder = null!;
    private IMFMediaEventGenerator _events = null!;
    private Thread? _encoderThread;
    private Direct3D11CaptureFramePool? _pool;
    private GraphicsCaptureSession? _session;
    private GraphicsCaptureItem? _item;
    private Windows.Graphics.SizeInt32 _size;
    private ClipAudio? _gameSound, _microphone;
    private readonly Dictionary<int, ClipAudio> _apps = new();
    private long _nextFrame, _resizedAt;
    private int _surface;
    private bool _started;
    private volatile bool _stopped;

    public IntPtr Window { get; }
    public int ProcessId { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Dropped { get; private set; }

    /// <summary>Pencere boyu değişti veya kayıt koptu: kaydedici yeniden kurulmalı.</summary>
    public bool NeedsRestart { get; private set; }

    public bool SoundFailed => _gameSound?.Failed == true;
    public bool MicrophoneFailed => _microphone?.Failed == true;

    /// <summary>Uygun donanım kodlayıcısı yoksa <see cref="NotSupportedException"/> atar.</summary>
    public ClipRecorder(IntPtr window, int processId, int fps, TimeSpan length, bool microphone, string? microphoneId = null)
    {
        Window = window;
        ProcessId = processId;
        _fps = fps;
        _buffer = new ClipBuffer(length);
        try
        {
            Start();
            _gameSound = new ClipAudio(processId, s => _buffer.Add(s, ClipBuffer.Game));
            if (microphone) _microphone = new ClipAudio(null, s => _buffer.Add(s, ClipBuffer.Microphone), microphoneId);
        }
        catch { Dispose(); throw; }
    }

    private T Own<T>(T item) where T : IDisposable { _owned.Add(item); return item; }

    // ---------- Kurulum ----------

    private void Start()
    {
        if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("Windows Graphics Capture");
        MediaFactory.MFStartup(false).CheckError();
        _started = true;

        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport,
            [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out ID3D11Device device, out ID3D11DeviceContext context).CheckError();
        _device = Own(device);
        Own(context);
        using (var threads = _device.QueryInterface<ID3D11Multithread>()) threads.SetMultithreadProtected(true);
        _videoDevice = Own(_device.QueryInterface<ID3D11VideoDevice>());
        _videoContext = Own(context.QueryInterface<ID3D11VideoContext>());

        _item = CaptureInterop.ItemForWindow(Window);
        _size = _item.Size;
        (Width, Height) = OutputSize(_size.Width, _size.Height);
        CreateConverter();
        CreateEncoder();

        using var dxgi = _device.QueryInterface<IDXGIDevice>();
        var captureDevice = CaptureInterop.Device(dxgi.NativePointer);
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(captureDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _size);
        _session = _pool.CreateCaptureSession(_item);
        _session.IsCursorCaptureEnabled = false;
        // Windows 10 yakalanan pencerenin çevresindeki sarı çizgiyi kapatmaya izin vermiyor.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) _session.IsBorderRequired = false;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
            // 45 FPS ekranın hızına tam bölünmez: daha sık kare istenir, fazlası Encode içinde atlanır.
            _session.MinUpdateInterval = TimeSpan.FromSeconds((_fps == 45 ? 0.45 : 0.9) / _fps);
        _item.Closed += (_, _) => NeedsRestart = true;
        _pool.FrameArrived += FrameArrived;
        _session.StartCapture();
    }

    /// <summary>1080p'yi aşan pencere oranı korunarak küçültülür; kodlayıcı çift sayı ister.</summary>
    internal static (int Width, int Height) OutputSize(int width, int height)
    {
        if (height > MaxHeight) (width, height) = ((int)Math.Round(width * (double)MaxHeight / height), MaxHeight);
        return (Math.Max(2, width & ~1), Math.Max(2, height & ~1));
    }

    /// <summary>1080p60 için saniyede 16 Mbit; küçük pencere ve düşük FPS daha az ister.</summary>
    internal static uint Bitrate(int width, int height, int fps) =>
        (uint)Math.Clamp(16_000_000d * width * height / (1920 * 1080) * (fps >= 60 ? 1 : fps >= 45 ? 0.8 : 0.6), 3_000_000, 24_000_000);

    private void CreateConverter()
    {
        _converterInfo = Own(_videoDevice.CreateVideoProcessorEnumerator(new VideoProcessorContentDescription
        {
            InputFrameFormat = VideoFrameFormat.Progressive,
            InputWidth = (uint)_size.Width, InputHeight = (uint)_size.Height, InputFrameRate = new((uint)_fps, 1),
            OutputWidth = (uint)Width, OutputHeight = (uint)Height, OutputFrameRate = new((uint)_fps, 1),
            Usage = VideoUsage.OptimalSpeed,
        }));
        _converter = Own(_videoDevice.CreateVideoProcessor(_converterInfo, 0));
        _videoContext.VideoProcessorSetStreamColorSpace(_converter, 0, new VideoProcessorColorSpace());
        _videoContext.VideoProcessorSetOutputColorSpace(_converter, new VideoProcessorColorSpace { YCbCr_Matrix = 1, Nominal_Range = 1 });
        for (var i = 0; i < Surfaces; i++)
        {
            _surfaces[i] = Own(_device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)Width, Height = (uint)Height, ArraySize = 1, MipLevels = 1, Format = Format.NV12,
                SampleDescription = new(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.VideoEncoder,
            }));
            _outputs[i] = Own(_videoDevice.CreateVideoProcessorOutputView(_surfaces[i], _converterInfo,
                new VideoProcessorOutputViewDescription { ViewDimension = VideoProcessorOutputViewDimension.Texture2D }));
        }
    }

    private void CreateEncoder()
    {
        MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder, (uint)(EnumFlag.EnumFlagHardware | EnumFlag.EnumFlagSortandfilter),
            new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.NV12 },
            new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.H264 }, out var list, out var count);
        var found = new List<IMFActivate>();
        for (var i = 0; i < count; i++) found.Add(new IMFActivate(((nint*)list)[i]));
        Marshal.FreeCoTaskMem(list);

        Exception? last = null;
        // İki ekran kartlı bilgisayarlarda kodlayıcı öteki karta ait olabilir; çalışan ilki kullanılır.
        foreach (var candidate in found)
        {
            if (_activate is not null) { candidate.Dispose(); continue; }
            IMFTransform? encoder = null;
            try
            {
                encoder = candidate.ActivateObject<IMFTransform>();
                Configure(encoder);
                _encoder = encoder;
                _activate = candidate;
            }
            catch (Exception ex)
            {
                last = ex;
                encoder?.Dispose();
                candidate.ShutdownObject();
                candidate.Dispose();
            }
        }
        if (_activate is null) throw new NotSupportedException("H.264", last);

        _events = _encoder.QueryInterface<IMFMediaEventGenerator>();
        _encoder.ProcessMessage(TMessageType.MessageNotifyBeginStreaming, 0);
        _encoder.ProcessMessage(TMessageType.MessageNotifyStartOfStream, 0);
        _encoderThread = new Thread(ReadEncoder) { IsBackground = true, Name = "Clip encoder" };
        _encoderThread.Start();
    }

    private void Configure(IMFTransform encoder)
    {
        encoder.Attributes.Set(TransformAttributeKeys.TransformAsyncUnlock, 1u);
        var manager = Own(MediaFactory.MFCreateDXGIDeviceManager());
        manager.ResetDevice(_device).CheckError();
        encoder.ProcessMessage(TMessageType.MessageSetD3DManager, (nuint)manager.NativePointer);

        var bitrate = Bitrate(Width, Height, _fps);
        // Bazı sürücüler bu ayarların bir kısmını tanımaz; o zaman kendi varsayılanı kalır.
        var codecObject = Marshal.GetObjectForIUnknown(encoder.NativePointer);
        if (codecObject is ICodecApiNative codec)
        {
            void Set(string setting, object value) { var id = new Guid(setting); codec.SetValue(ref id, ref value); }
            Set("1c0608e9-370c-4710-8a58-cb6181c42423", 0u); // sabit bit hızı: bellek kullanımı belli kalır
            Set("f7222374-2144-4815-b550-a37f8e12ee52", bitrate);
            Set("95f31b26-95a4-41aa-9303-246a7fc6eef1", (uint)_fps / 2); // yarım saniyede bir anahtar kare: klip buralardan kırpılabilir
            Set("8d390aac-dc5c-4200-b57f-814d04babab2", 0u); // B karesi yok: kareler sırayla çıkar
            Set("9c27891a-ed7a-40e1-88e8-b22727a024ee", true); // düşük gecikme: RX 580'de kodlayıcının yükünü üçte bir azaltıyor
        }
        Marshal.ReleaseComObject(codecObject);

        using var output = VideoType(VideoFormatGuids.H264);
        output.Set(MediaTypeAttributeKeys.AvgBitrate, bitrate);
        output.Set(MediaTypeAttributeKeys.MaxKeyframeSpacing, (uint)_fps / 2);
        output.Set(MediaTypeAttributeKeys.Mpeg2Profile, 100u);
        encoder.SetOutputType(0, output, 0);
        using var input = VideoType(VideoFormatGuids.NV12);
        encoder.SetInputType(0, input, 0);
    }

    private IMFMediaType VideoType(Guid format)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        type.Set(MediaTypeAttributeKeys.Subtype, format);
        type.Set(MediaTypeAttributeKeys.FrameSize, ((ulong)Width << 32) | (uint)Height);
        type.Set(MediaTypeAttributeKeys.FrameRate, ((ulong)_fps << 32) | 1u);
        type.Set(MediaTypeAttributeKeys.PixelAspectRatio, (1ul << 32) | 1u);
        type.Set(MediaTypeAttributeKeys.InterlaceMode, 2u);
        type.Set(MediaTypeAttributeKeys.VideoPrimaries, 2u);
        type.Set(MediaTypeAttributeKeys.TransferFunction, 5u);
        type.Set(MediaTypeAttributeKeys.YuvMatrix, 1u);
        type.Set(MediaTypeAttributeKeys.VideoNominalRange, 2u);
        return type;
    }

    // ---------- Kayıt ----------

    private void FrameArrived(Direct3D11CaptureFramePool pool, object _)
    {
        lock (_gate)
        {
            if (_stopped) return;
            try
            {
                using var frame = pool.TryGetNextFrame();
                if (frame is not null) Encode(frame);
            }
            catch (Exception ex)
            {
                if (!NeedsRestart) AppLog.Write("Klip karesi alınamadı.", ex);
                NeedsRestart = true;
            }
        }
    }

    private void Encode(Direct3D11CaptureFrame frame)
    {
        var time = frame.SystemRelativeTime.Ticks;
        if (frame.ContentSize != _size)
        {
            // Pencere sürüklenerek boyutlandırılırken sürekli baştan başlanmaz.
            if (_resizedAt == 0) _resizedAt = time;
            else if (time - _resizedAt > ClipBuffer.Second) NeedsRestart = true;
        }
        else _resizedAt = 0;

        var step = ClipBuffer.Second / _fps;
        if (time < _nextFrame - step / 4) return;
        _nextFrame = Math.Max(_nextFrame + step, time - step);
        lock (_waiting)
            if (_encoderFree == 0 && _waiting.Count >= MaxWaiting) { Dropped++; return; }

        using var surface = frame.Surface;
        var pointer = CaptureInterop.Texture(surface);
        if (_inputs.TryGetValue(pointer, out var input)) Marshal.Release(pointer);
        else
        {
            var texture = Own(new ID3D11Texture2D(pointer));
            input = (texture, Own(_videoDevice.CreateVideoProcessorInputView(texture, _converterInfo,
                new VideoProcessorInputViewDescription { ViewDimension = VideoProcessorInputViewDimension.Texture2D })));
            _inputs[pointer] = input;
        }
        var index = _surface++ % Surfaces;
        _videoContext.VideoProcessorBlt(_converter, _outputs[index], 0, 1, [new VideoProcessorStream { Enable = true, InputSurface = input.View }]);

        using var buffer = MediaFactory.MFCreateDXGISurfaceBuffer(typeof(ID3D11Texture2D).GUID, _surfaces[index], 0, false);
        buffer.CurrentLength = Width * Height * 3 / 2;
        var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = time;
        sample.SampleDuration = step;
        lock (_waiting)
        {
            if (_encoderFree == 0) { _waiting.Enqueue(sample); return; }
            _encoderFree--;
        }
        using (sample) _encoder.ProcessInput(0, sample, 0);
    }

    /// <summary>Kodlayıcı yeni kare istedi: sırada bekleyen varsa hemen verilir.</summary>
    private void FeedEncoder()
    {
        IMFSample? sample;
        lock (_waiting)
            if (!_waiting.TryDequeue(out sample)) { _encoderFree++; return; }
        using (sample) _encoder.ProcessInput(0, sample, 0);
    }

    private void ReadEncoder()
    {
        try
        {
            while (!_stopped)
            {
                using var item = _events.GetEvent(0);
                if (item.EventType == MediaEventTypes.TransformNeedInput) FeedEncoder();
                else if (item.EventType == MediaEventTypes.TransformHaveOutput) ReadFrame();
            }
        }
        catch (Exception ex)
        {
            if (_stopped) return;
            AppLog.Write("Klip kodlayıcısı durdu.", ex);
            NeedsRestart = true;
        }
    }

    private void ReadFrame()
    {
        var output = new OutputDataBuffer();
        var result = _encoder.ProcessOutput(ProcessOutputFlags.None, 1, ref output, out _);
        if ((uint)result.Code == 0xC00D6D61) // akış biçimi değişti
        {
            using var type = _encoder.GetOutputAvailableType(0, 0);
            _encoder.SetOutputType(0, type, 0);
            return;
        }
        result.CheckError();
        using var sample = output.Sample;
        output.Events?.Dispose();
        using var buffer = sample.ConvertToContiguousBuffer();
        buffer.Lock(out var data, out _, out var length);
        var bytes = new byte[length];
        Marshal.Copy(data, bytes, 0, length);
        buffer.Unlock();
        var key = sample.GetUInt32(SampleAttributeKeys.CleanPoint, out var clean).Success && clean != 0;
        _buffer.Add(new ClipFrame(bytes, sample.SampleTime, key));
    }

    // ---------- Kaydetme ----------

    /// <summary>Bellekteki son saniyeleri MP4 olarak yazar. Görüntü yeniden kodlanmaz, bu yüzden kısa sürer.</summary>
    /// <returns>Klibin süresi; henüz kaydedilecek bir şey yoksa null.</returns>
    public TimeSpan? Save(string file, double gameVolume = 1, double microphoneVolume = 1, double appVolume = 1)
    {
        var (frames, sound) = _buffer.Snapshot(gameVolume, microphoneVolume, appVolume);
        if (frames.Count == 0) return null;
        var partial = Path.ChangeExtension(file, ".part.mp4");
        try
        {
            Write(partial, frames, sound);
            File.Move(partial, file);
        }
        catch
        {
            try { File.Delete(partial); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return TimeSpan.FromTicks(frames[^1].Time - frames[0].Time);
    }

    private void Write(string file, IReadOnlyList<ClipFrame> frames, short[]? sound)
    {
        using var options = MediaFactory.MFCreateAttributes(1);
        options.Set(SinkWriterAttributeKeys.DisableThrottling, 1u);
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(file, null!, options);
        using var video = _encoder.GetOutputCurrentType(0);
        var videoStream = writer.AddStream(video);
        writer.SetInputMediaType(videoStream, video, null!);
        var soundStream = -1;
        if (sound is not null)
        {
            using var aac = SoundType(AudioFormatGuids.Aac);
            aac.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, 24000u);
            soundStream = writer.AddStream(aac);
            using var pcm = SoundType(AudioFormatGuids.Pcm);
            pcm.Set(MediaTypeAttributeKeys.AudioBlockAlignment, 4u);
            pcm.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, ClipBuffer.SampleRate * 4u);
            writer.SetInputMediaType(soundStream, pcm, null!);
        }
        writer.BeginWriting();

        var start = frames[0].Time;
        var written = 0; // ses örneği (sol + sağ)
        const int chunk = ClipBuffer.SampleRate / 10 * 2;
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var time = frame.Time - start;
            while (sound is not null && written < sound.Length && (long)written / 2 * ClipBuffer.Second / ClipBuffer.SampleRate <= time)
            {
                var count = Math.Min(chunk, sound.Length - written);
                WriteSample(writer, soundStream, MemoryMarshal.AsBytes(sound.AsSpan(written, count)),
                    (long)written / 2 * ClipBuffer.Second / ClipBuffer.SampleRate, (long)count / 2 * ClipBuffer.Second / ClipBuffer.SampleRate, false);
                written += count;
            }
            var duration = i + 1 < frames.Count ? frames[i + 1].Time - frame.Time : ClipBuffer.Second / _fps;
            WriteSample(writer, videoStream, frame.Data, time, duration, frame.Key);
        }
        writer.Finalize();
    }

    private static IMFMediaType SoundType(Guid format)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
        type.Set(MediaTypeAttributeKeys.Subtype, format);
        type.Set(MediaTypeAttributeKeys.AudioNumChannels, 2u);
        type.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)ClipBuffer.SampleRate);
        type.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
        return type;
    }

    private static void WriteSample(IMFSinkWriter writer, int stream, ReadOnlySpan<byte> data, long time, long duration, bool key)
    {
        using var buffer = MediaFactory.MFCreateMemoryBuffer(data.Length);
        buffer.Lock(out var target, out _, out _);
        data.CopyTo(new Span<byte>((void*)target, data.Length));
        buffer.Unlock();
        buffer.CurrentLength = data.Length;
        using var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = time;
        sample.SampleDuration = duration;
        if (key) sample.Set(SampleAttributeKeys.CleanPoint, 1u);
        writer.WriteSample(stream, sample);
    }

    /// <summary>Dinlenen uygulamaları günceller; kaydı baştan başlatmaz. <see cref="Dispose"/> ile aynı anda çağrılmamalı.</summary>
    public void SetApps(IReadOnlySet<int> processes)
    {
        foreach (var id in _apps.Keys.Where(id => !processes.Contains(id)).ToList())
        {
            _apps[id].Dispose();
            _apps.Remove(id);
        }
        foreach (var id in processes)
            if (!_apps.ContainsKey(id)) _apps[id] = new ClipAudio(id, s => _buffer.Add(s, id));
    }

    /// <summary><see cref="Save"/> sürerken çağrılmamalı.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_stopped) return;
            _stopped = true;
        }
        _gameSound?.Dispose();
        _microphone?.Dispose();
        foreach (var app in _apps.Values) app.Dispose();
        _apps.Clear();
        _session?.Dispose();
        _pool?.Dispose();
        _activate?.ShutdownObject(); // bekleyen kodlayıcı iş parçacığını da uyandırır
        _encoderThread?.Join(TimeSpan.FromSeconds(3));
        lock (_waiting) while (_waiting.TryDequeue(out var sample)) sample.Dispose();
        if (_activate is not null)
        {
            _events?.Dispose();
            _encoder.Dispose();
            _activate.Dispose();
        }
        for (var i = _owned.Count - 1; i >= 0; i--) _owned[i].Dispose();
        _owned.Clear();
        if (_started) MediaFactory.MFShutdown();
    }

    [ComImport, Guid("901db4c7-31ce-41a2-85dc-8fa0bf41b8da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICodecApiNative
    {
        void IsSupported();
        void IsModifiable();
        void GetParameterRange();
        void GetParameterValues();
        void GetDefaultValue();
        void GetValue();
        [PreserveSig] int SetValue(ref Guid setting, ref object value);
    }
}

/// <summary>Pencere yakalamasının .NET'te hazır gelmeyen COM çağrıları.</summary>
internal static unsafe class CaptureInterop
{
    public static GraphicsCaptureItem ItemForWindow(IntPtr window)
    {
        const string name = "Windows.Graphics.Capture.GraphicsCaptureItem";
        WindowsCreateString(name, name.Length, out var text);
        nint factory = 0, item = 0;
        try
        {
            RoGetActivationFactory(text, new Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), out factory);
            var id = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)(*(void***)factory)[3])(factory, window, &id, &item));
            return GraphicsCaptureItem.FromAbi(item);
        }
        finally
        {
            if (item != 0) Marshal.Release(item);
            if (factory != 0) Marshal.Release(factory);
            WindowsDeleteString(text);
        }
    }

    public static IDirect3DDevice Device(nint dxgiDevice)
    {
        CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out var device);
        try { return WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(device); }
        finally { Marshal.Release(device); }
    }

    /// <summary>Dönen adresin sahipliği çağırandadır.</summary>
    public static nint Texture(IDirect3DSurface surface)
    {
        var unknown = WinRT.MarshalInterface<IDirect3DSurface>.FromManaged(surface);
        nint access = 0, texture = 0;
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, new Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), out access));
            var id = typeof(ID3D11Texture2D).GUID;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, Guid*, nint*, int>)(*(void***)access)[3])(access, &id, &texture));
            return texture;
        }
        finally
        {
            if (access != 0) Marshal.Release(access);
            Marshal.Release(unknown);
        }
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void WindowsCreateString(string text, int length, out nint result);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint text);
    [DllImport("combase.dll", PreserveSig = false)] private static extern void RoGetActivationFactory(nint name, in Guid id, out nint factory);
    [DllImport("d3d11.dll", PreserveSig = false)] private static extern void CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint device);
}
