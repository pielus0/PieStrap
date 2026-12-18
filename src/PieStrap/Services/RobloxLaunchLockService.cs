namespace PieStrap.Services;

/// <summary>Serializes FastFlag file changes and Roblox startup across PieStrap processes.</summary>
public static class RobloxLaunchLockService
{
    public static async Task<FileStream> AcquireAsync(CancellationToken cancellationToken = default)
    {
        var lockDirectory = Path.Combine(AppPaths.BaseDir, "locks");
        Directory.CreateDirectory(lockDirectory);
        var lockPath = Path.Combine(lockDirectory, "roblox-launch.lock");
        var deadline = DateTimeOffset.UtcNow.AddMinutes(5);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
            {
                if (DateTimeOffset.UtcNow >= deadline)
                    throw new TimeoutException("Another PieStrap instance is still starting Roblox; the wait limit was reached.", ex);
                await Task.Delay(200, cancellationToken);
            }
        }
    }
}
