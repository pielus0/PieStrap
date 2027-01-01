using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PieStrap.Services;

/// <summary>Reads Roblox frame presentations from Windows ETW through PresentMon.</summary>
public sealed class RobloxEtwFpsService : IDisposable
{
    private const string SessionName = "PieStrap_Roblox";
    private const uint EventTraceControlStop = 1;
    private const int MaxTraceSessions = 64;
    private const int NameBufferBytes = 2048;

    [StructLayout(LayoutKind.Sequential)]
    private struct WnodeHeader
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTraceProperties
    {
        public WnodeHeader Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTraceW(ulong traceHandle, string instanceName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint QueryAllTracesW([In, Out] IntPtr[] propertyArray, uint propertyArrayCount, out uint sessionCount);

    private readonly Process _process;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _framesLock = new();
    private readonly Queue<(DateTime TimestampUtc, double FrameMs)> _frames = new();
    private Task _readerTask = Task.CompletedTask;
    private int _disposeStarted;
    private int _fps = -1;
    private long _total;
    private long _lastFrameTicks;
    private string? _error;

    public int? Fps
    {
        get
        {
            var value = Volatile.Read(ref _fps);
            if (value < 0) return null;
            var lastTicks = Volatile.Read(ref _lastFrameTicks);
            if (lastTicks == 0 || DateTime.UtcNow.Ticks - lastTicks > TimeSpan.FromSeconds(5).Ticks) return null;
            return value;
        }
    }

    public string? Error => Volatile.Read(ref _error);
    public int ProcessId { get; }
    /// <summary>Başladığından beri görülen kare sayısı; kesik kesik gelen karelerde iki okuma arasındaki farktan doğru ortalama çıkar.</summary>
    public long Frames => Interlocked.Read(ref _total);

    public RobloxEtwFpsService(int processId)
    {
        ProcessId = processId;
        StopStaleFStrapSessions();
        var exePath = EnsurePresentMon();
        _process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--process_id {processId} --session_name {SessionName} --stop_existing_session --output_stdout --no_console_stats --no_track_gpu --exclude_dropped --v1_metrics --terminate_on_proc_exit",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
            EnableRaisingEvents = true,
        };
        _process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                var trimmed = e.Data.TrimStart();
                if (trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
                {
                    Volatile.Write(ref _error, e.Data);
                    AppLog.Write($"PresentMon ETW: {e.Data}");
                }
            }
        };
        if (!_process.Start()) throw new InvalidOperationException("PresentMon could not be started.");
        _process.BeginErrorReadLine();
        _readerTask = ReadFramesAsync(_stop.Token);
    }

    private async Task ReadFramesAsync(CancellationToken cancellationToken)
    {
        int pidColumn = -1, frameTimeColumn = -1;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await _process.StandardOutput.ReadLineAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                if (line is null) break;
                var fields = ParseCsvLine(line);
                if (pidColumn < 0)
                {
                    pidColumn = fields.FindIndex(x => x.Equals("ProcessID", StringComparison.OrdinalIgnoreCase));
                    frameTimeColumn = fields.FindIndex(x => x.Equals("MsBetweenPresents", StringComparison.OrdinalIgnoreCase));
                    continue;
                }
                if (pidColumn >= fields.Count || frameTimeColumn < 0 || frameTimeColumn >= fields.Count ||
                    !double.TryParse(fields[frameTimeColumn], NumberStyles.Float, CultureInfo.InvariantCulture, out var frameMs) ||
                    frameMs <= 0 || frameMs > 10000)
                    continue;

                Interlocked.Increment(ref _total);
                var now = DateTime.UtcNow;
                lock (_framesLock)
                {
                    _frames.Enqueue((now, frameMs));
                    while (_frames.Count > 0 && now - _frames.Peek().TimestampUtc > TimeSpan.FromSeconds(1))
                        _frames.Dequeue();

                    double sumMs = 0;
                    foreach (var item in _frames) sumMs += item.FrameMs;
                    var computedFps = sumMs > 0 ? (int)Math.Round(_frames.Count * 1000.0 / sumMs) : 0;
                    Volatile.Write(ref _fps, Math.Max(0, computedFps));
                    Volatile.Write(ref _lastFrameTicks, now.Ticks);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            Volatile.Write(ref _error, ex.Message);
            AppLog.Write("Roblox FPS ETW akışı okunamadı.", ex);
        }

        if (!_stop.IsCancellationRequested && _process.HasExited)
        {
            var message = string.IsNullOrWhiteSpace(Error)
                ? $"PresentMon exited with code {_process.ExitCode} before producing frame data."
                : Error;
            Volatile.Write(ref _error, message);
            AppLog.Write($"Roblox FPS ETW yakalama durdu: {message}");
        }
    }

    private static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var field = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted) { fields.Add(field.ToString()); field.Clear(); }
            else field.Append(c);
        }
        fields.Add(field.ToString());
        return fields;
    }

    private static string EnsurePresentMon()
    {
        var directory = Path.Combine(AppPaths.BaseDir, "PresentMon", "2.6.1");
        Directory.CreateDirectory(directory);
        var exePath = Path.Combine(directory, "PresentMon.exe");
        var assembly = Assembly.GetExecutingAssembly();
        using var resource = assembly.GetManifestResourceStream("PieStrap.PresentMon.exe")
            ?? throw new FileNotFoundException("The bundled PresentMon executable is missing.");
        if (File.Exists(exePath) && new FileInfo(exePath).Length == resource.Length) return exePath;
        var temporaryPath = exePath + ".tmp";
        using (var output = File.Create(temporaryPath)) resource.CopyTo(output);
        File.Move(temporaryPath, exePath, true);
        return exePath;
    }

    private static void StopStaleFStrapSessions()
    {
        var propsSize = Marshal.SizeOf<EventTraceProperties>();
        var totalSize = (uint)(propsSize + NameBufferBytes);
        var buffers = new IntPtr[MaxTraceSessions];
        try
        {
            for (int i = 0; i < MaxTraceSessions; i++)
            {
                var ptr = Marshal.AllocHGlobal((int)totalSize);
                buffers[i] = ptr;
                Marshal.Copy(new byte[totalSize], 0, ptr, (int)totalSize);
                var props = new EventTraceProperties
                {
                    Wnode = new WnodeHeader { BufferSize = totalSize },
                    LoggerNameOffset = (uint)propsSize,
                    LogFileNameOffset = (uint)(propsSize + 1024),
                };
                Marshal.StructureToPtr(props, ptr, false);
            }

            if (QueryAllTracesW(buffers, (uint)MaxTraceSessions, out var count) != 0)
            {
                StopSession(SessionName);
                return;
            }

            var limit = Math.Min((int)count, MaxTraceSessions);
            for (int i = 0; i < limit; i++)
            {
                var ptr = buffers[i];
                var props = Marshal.PtrToStructure<EventTraceProperties>(ptr);
                if (props.LoggerNameOffset == 0 || props.LoggerNameOffset >= totalSize) continue;
                var name = Marshal.PtrToStringUni(IntPtr.Add(ptr, (int)props.LoggerNameOffset));
                if (!string.IsNullOrEmpty(name) &&
                    (name.StartsWith("PieStrap_Roblox", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("FStrap_Roblox", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("FStrapDiag", StringComparison.OrdinalIgnoreCase)))
                {
                    ControlTraceW(0, name, ptr, EventTraceControlStop);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Eski ETW oturumları temizlenemedi.", ex);
        }
        finally
        {
            for (int i = 0; i < buffers.Length; i++)
            {
                if (buffers[i] != IntPtr.Zero) Marshal.FreeHGlobal(buffers[i]);
            }
        }
    }

    private static void StopSession(string sessionName)
    {
        var propsSize = Marshal.SizeOf<EventTraceProperties>();
        var totalSize = (uint)(propsSize + NameBufferBytes);
        var ptr = Marshal.AllocHGlobal((int)totalSize);
        try
        {
            Marshal.Copy(new byte[totalSize], 0, ptr, (int)totalSize);
            var props = new EventTraceProperties
            {
                Wnode = new WnodeHeader { BufferSize = totalSize },
                LoggerNameOffset = (uint)propsSize,
                LogFileNameOffset = (uint)(propsSize + 1024),
            };
            Marshal.StructureToPtr(props, ptr, false);
            ControlTraceW(0, sessionName, ptr, EventTraceControlStop);
        }
        catch (Exception ex) { AppLog.Write("ETW oturumu durdurulamadı.", ex); }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0) return;
        try { _stop.Cancel(); } catch (ObjectDisposedException) { }
        try { if (!_process.HasExited) _process.Kill(true); } catch { }
        StopSession(SessionName);
        _ = FinishDisposeAsync();
    }

    private async Task FinishDisposeAsync()
    {
        try { await _readerTask.ConfigureAwait(false); }
        catch (Exception ex) { AppLog.Write("PresentMon okuma görevi kapanırken hata verdi.", ex); }
        try { await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
        _process.Dispose();
        _stop.Dispose();
    }
}
