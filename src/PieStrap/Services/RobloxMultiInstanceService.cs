namespace PieStrap.Services;

/// <summary>
/// Manages a named Windows mutex on a dedicated owning thread so multiple Roblox client
/// instances can run concurrently when opted in by the user.
/// </summary>
public sealed class RobloxMultiInstanceService : IDisposable
{
    public const string DefaultMutexName = "ROBLOX_singletonMutex";

    private readonly string _mutexName;
    private readonly object _gate = new();
    private Thread? _ownerThread;
    private ManualResetEventSlim? _releaseSignal;
    private bool _disposed;

    public RobloxMultiInstanceService(string mutexName = DefaultMutexName)
    {
        if (string.IsNullOrWhiteSpace(mutexName))
            throw new ArgumentException("Mutex name cannot be empty.", nameof(mutexName));
        _mutexName = mutexName;
    }

    public bool IsEnabled { get; private set; }
    public bool IsMutexHeld { get; private set; }

    public bool SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            IsEnabled = enabled;
            return enabled ? AcquireLocked() : ReleaseLocked();
        }
    }

    private bool AcquireLocked()
    {
        if (_ownerThread is not null)
            return IsMutexHeld;

        using var ready = new ManualResetEventSlim(false);
        var releaseSignal = new ManualResetEventSlim(false);
        var acquired = false;

        var thread = new Thread(() =>
        {
            Mutex? mutex = null;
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

                acquired = ownsMutex;
                ready.Set();

                if (ownsMutex)
                    releaseSignal.Wait();
            }
            catch (Exception ex)
            {
                AppLog.Write("Multi-instance mutex acquisition failed.", ex);
                acquired = false;
                ready.Set();
            }
            finally
            {
                if (mutex is not null)
                {
                    if (ownsMutex)
                    {
                        try { mutex.ReleaseMutex(); }
                        catch (ApplicationException) { }
                    }
                    mutex.Dispose();
                }
                releaseSignal.Dispose();
            }
        })
        {
            IsBackground = true,
            Name = "PieStrap.MultiInstanceMutex"
        };

        thread.Start();
        ready.Wait();

        if (!acquired)
        {
            releaseSignal.Set();
            thread.Join(TimeSpan.FromSeconds(2));
            IsMutexHeld = false;
            return false;
        }

        _ownerThread = thread;
        _releaseSignal = releaseSignal;
        IsMutexHeld = true;
        return true;
    }

    private bool ReleaseLocked()
    {
        if (_ownerThread is null)
        {
            IsMutexHeld = false;
            return true;
        }

        try
        {
            _releaseSignal?.Set();
            _ownerThread.Join(TimeSpan.FromSeconds(2));
        }
        finally
        {
            _ownerThread = null;
            _releaseSignal = null;
            IsMutexHeld = false;
        }

        return true;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            IsEnabled = false;
            ReleaseLocked();
        }
    }
}
