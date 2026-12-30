using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PieStrap.Services;

/// <summary>Yalnızca Roblox'un sesini veya varsayılan mikrofonu Windows'un ses arayüzünden dinler. Oyuna dokunmaz.</summary>
internal sealed unsafe class ClipAudio : IDisposable
{
    private const string DefaultMicrophone = "{2EEF81BE-33FA-4800-9670-1CD474972C3F}";
    private readonly Thread _thread;
    private readonly int? _processId;
    private readonly string _microphone;
    private readonly Action<ClipSound> _sink;
    private readonly ManualResetEvent _stop = new(false);

    public volatile bool Failed;

    /// <param name="processId">Dinlenecek uygulama; null ise mikrofon.</param>
    /// <param name="microphone">Mikrofonun aygıt kimliği; boşsa Windows'un varsayılanı.</param>
    public ClipAudio(int? processId, Action<ClipSound> sink, string? microphone = null)
    {
        _microphone = string.IsNullOrEmpty(microphone) ? DefaultMicrophone : microphone;
        _processId = processId;
        _sink = sink;
        _thread = new Thread(Run) { IsBackground = true, Name = "Clip audio" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void Dispose()
    {
        _stop.Set();
        if (_thread.Join(TimeSpan.FromSeconds(3))) _stop.Dispose();
    }

    private void Run()
    {
        IAudioClient? client = null;
        object? service = null;
        try
        {
            client = Activate();
            var format = new WaveFormat { Tag = 1, Channels = 2, Rate = ClipBuffer.SampleRate, BytesPerSecond = ClipBuffer.SampleRate * 4, Align = 4, Bits = 16 };
            // Olay bildirimi + (uygulama sesi | mikrofonu istenen biçime çevir).
            var flags = 0x00040000u | (_processId is null ? 0x88000000u : 0x00020000u);
            Check(client.Initialize(0, flags, 2_000_000, 0, &format, null));
            using var ready = new AutoResetEvent(false);
            Check(client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()));
            var id = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref id, out service));
            var capture = (IAudioCaptureClient)service;
            Check(client.Start());
            var waits = new WaitHandle[] { _stop, ready };
            while (WaitHandle.WaitAny(waits, 500) != 0) Read(capture);
            client.Stop();
        }
        catch (Exception ex)
        {
            Failed = true;
            AppLog.Write(_processId is null ? "Klip için mikrofon dinlenemedi." : "Klip için Roblox'un sesi dinlenemedi.", ex);
        }
        finally
        {
            if (service is not null) Marshal.ReleaseComObject(service);
            if (client is not null) Marshal.ReleaseComObject(client);
        }
    }

    private void Read(IAudioCaptureClient capture)
    {
        while (true)
        {
            Check(capture.GetNextPacketSize(out var waiting));
            if (waiting == 0) return;
            Check(capture.GetBuffer(out var data, out var frames, out var flags, out _, out var time));
            var samples = new short[frames * 2];
            if ((flags & 2) == 0) Marshal.Copy(data, samples, 0, samples.Length);
            Check(capture.ReleaseBuffer(frames));
            if (frames == 0) continue;
            if (time == 0 || (flags & 4) != 0)
                time = (ulong)(Stopwatch.GetElapsedTime(0).Ticks - frames * ClipBuffer.Second / ClipBuffer.SampleRate);
            _sink(new ClipSound(samples, (long)time));
        }
    }

    private IAudioClient Activate()
    {
        var target = new ActivationParams { Type = 1, ProcessId = (uint)(_processId ?? 0), Mode = 0 };
        var options = new BlobVariant { Type = 65, Size = (uint)sizeof(ActivationParams), Data = &target };
        var id = typeof(IAudioClient).GUID;
        var done = new Completion();
        Check(ActivateAudioInterfaceAsync(_processId is null ? _microphone : @"VAD\Process_Loopback", ref id,
            _processId is null ? null : &options, done, out var operation));
        try
        {
            if (!done.Ready.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("ActivateAudioInterfaceAsync");
            Check(operation.GetActivateResult(out var result, out var client));
            Check(result);
            return (IAudioClient)client;
        }
        finally { Marshal.ReleaseComObject(operation); }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [ComVisible(true)]
    private sealed class Completion : IActivateAudioInterfaceCompletionHandler
    {
        public readonly ManualResetEventSlim Ready = new();
        public int ActivateCompleted(IntPtr operation) { Ready.Set(); return 0; }
    }

    [StructLayout(LayoutKind.Sequential)] private struct ActivationParams { public int Type; public uint ProcessId; public int Mode; }
    [StructLayout(LayoutKind.Sequential)] private struct BlobVariant { public ushort Type, R1, R2, R3; public uint Size; public void* Data; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct WaveFormat { public ushort Tag, Channels; public int Rate, BytesPerSecond; public ushort Align, Bits, Extra; }

    [DllImport("Mmdevapi.dll", ExactSpelling = true)]
    private static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string device, ref Guid id, BlobVariant* options,
        IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation operation);

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler { [PreserveSig] int ActivateCompleted(IntPtr operation); }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object client);
    }

    // Kullanılmayan yöntemler yalnızca sırayı korumak için var.
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long duration, long period, WaveFormat* format, Guid* session);
        void GetBufferSize();
        void GetStreamLatency();
        void GetCurrentPadding();
        void IsFormatSupported();
        void GetMixFormat();
        void GetDevicePeriod();
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        void Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong time);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
