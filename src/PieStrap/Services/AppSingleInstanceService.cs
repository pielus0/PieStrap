namespace PieStrap.Services;

/// <summary>
/// Ensures only one interactive PieStrap launcher window runs at a time and signals
/// the existing instance to come to the foreground when a second launch occurs.
/// </summary>
public sealed class AppSingleInstanceService : IDisposable
{
    private readonly string _mutexName;
    private readonly string _activateEventName;
    private readonly object _gate = new();
    private Thread? _listenerThread;
    private ManualResetEventSlim? _stopSignal;
    private bool _disposed;

    public AppSingleInstanceService(string? scopeId = null)
    {
        var suffix = string.IsNullOrWhiteSpace(scopeId)
            ? Environment.UserName.ToLowerInvariant()
            : scopeId.Trim();
        _mutexName = $"PieStrap_SingleInstance_{suffix}";
        _activateEventName = $"PieStrap_Activate_{suffix}";
    }

    public bool IsPrimaryInstance { get; private set; }

    /// <param name="signal">false ise açık olan pencere öne getirilmez.</param>
    public bool TryAcquireOrSignalExisting(Action onActivateRequested, bool signal = true)
    {
        ArgumentNullException.ThrowIfNull(onActivateRequested);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_listenerThread is not null)
                return IsPrimaryInstance;

            using var ready = new ManualResetEventSlim(false);
            var stopSignal = new ManualResetEventSlim(false);
            var acquired = false;

            var thread = new Thread(() =>
            {
                Mutex? mutex = null;
                EventWaitHandle? activateEvent = null;
                var ownsMutex = false;
                try
                {
                    mutex = new Mutex(initiallyOwned: false, _mutexName);
                    try
                    {
                        ownsMutex = mutex.WaitOne(0);
                    }
                    catch (AbandonedMutexException)
                    {
                        ownsMutex = true;
                    }

                    if (!ownsMutex)
                    {
                        if (signal) SignalExistingInstance();
                        acquired = false;
                        ready.Set();
                        return;
                    }

                    activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, _activateEventName);
                    acquired = true;
                    ready.Set();

                    var handles = new WaitHandle[] { activateEvent, stopSignal.WaitHandle };
                    while (!stopSignal.IsSet)
                    {
                        var index = WaitHandle.WaitAny(handles);
                        if (index == 0 && !stopSignal.IsSet)
                        {
                            try { onActivateRequested(); }
                            catch (Exception ex) { AppLog.Write("Tek-örnek pencere öne getirme hatası.", ex); }
                        }
                        else
                        {
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Write("Tek-örnek kilidi başlatılamadı.", ex);
                    acquired = false;
                    ready.Set();
                }
                finally
                {
                    activateEvent?.Dispose();
                    if (mutex is not null)
                    {
                        if (ownsMutex)
                        {
                            try { mutex.ReleaseMutex(); }
                            catch (ApplicationException) { }
                        }
                        mutex.Dispose();
                    }
                    stopSignal.Dispose();
                }
            })
            {
                IsBackground = true,
                Name = "PieStrap.SingleInstance"
            };

            thread.Start();
            ready.Wait();

            if (!acquired)
            {
                stopSignal.Set();
                thread.Join(TimeSpan.FromSeconds(2));
                IsPrimaryInstance = false;
                return false;
            }

            _listenerThread = thread;
            _stopSignal = stopSignal;
            IsPrimaryInstance = true;
            return true;
        }
    }

    private void SignalExistingInstance()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(_activateEventName, out var existing))
            {
                using (existing)
                    existing.Set();
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Mevcut PieStrap örneği uyarılamadı.", ex);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            IsPrimaryInstance = false;
            if (_listenerThread is null) return;

            try
            {
                _stopSignal?.Set();
                _listenerThread.Join(TimeSpan.FromSeconds(2));
            }
            finally
            {
                _listenerThread = null;
                _stopSignal = null;
            }
        }
    }
}
