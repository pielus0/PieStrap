using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PieStrap.Services;

/// <summary>
/// Bir işlemin alabileceği işlemci payını Windows'un iş nesnesiyle sınırlar. İşlemin belleğine, dosyalarına ya da koduna dokunmaz.
/// İşlem nesneden çıkarılamaz ama sınır istendiği an kalkar. Nesnenin adı sabittir: PieStrap çökerse sonraki açılış aynı nesneyi bulup sınırı kaldırır.
/// </summary>
internal sealed class ProcessSlowdown : IDisposable
{
    private nint _job;
    public int ProcessId { get; }

    private ProcessSlowdown(int processId, nint job) => (ProcessId, _job) = (processId, job);

    private static string Name(int processId) => $"Local\\PieStrap-Slowdown-{processId}";

    /// <exception cref="Win32Exception">Windows izin vermedi.</exception>
    public static ProcessSlowdown Attach(int processId)
    {
        const uint setQuota = 0x0100, terminate = 0x0001, limited = 0x1000;
        var job = CreateJobObjectW(0, Name(processId));
        if (job == 0) throw new Win32Exception();
        var process = OpenProcess(setQuota | terminate | limited, false, processId); // iş nesnesine eklemek için Windows'un istediği izinler
        try
        {
            if (process == 0) throw new Win32Exception();
            if ((!IsProcessInJob(process, job, out var inside) || !inside) && !AssignProcessToJobObject(job, process)) throw new Win32Exception();
            return new ProcessSlowdown(processId, job);
        }
        catch { CloseHandle(job); throw; }
        finally { if (process != 0) CloseHandle(process); }
    }

    /// <summary>Önceki PieStrap'ten kalan sınırı kaldırır.</summary>
    public static void Recover(int processId)
    {
        var job = OpenJobObjectW(0x0002, false, Name(processId)); // JOB_OBJECT_SET_ATTRIBUTES
        if (job == 0) return;
        new ProcessSlowdown(processId, job).Dispose();
    }

    /// <param name="share">Bütün işlemcinin yüzdesi; null sınırı kaldırır.</param>
    public void Limit(double? share)
    {
        const int cpuRateControl = 15;
        const uint enable = 1, hardCap = 4;
        var info = new CpuRate { Flags = share is null ? 0 : enable | hardCap, Rate = share is null ? 0 : (uint)Math.Clamp(share.Value * 100, 1, 10000) };
        if (!SetInformationJobObject(_job, cpuRateControl, ref info, (uint)Marshal.SizeOf<CpuRate>())) throw new Win32Exception();
    }

    public void Dispose()
    {
        if (_job == 0) return;
        try { Limit(null); }
        catch (Win32Exception ex) { AppLog.Write("Roblox'un işlemci sınırı kaldırılamadı.", ex); }
        CloseHandle(_job);
        _job = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CpuRate { public uint Flags, Rate; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateJobObjectW(nint security, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint OpenJobObjectW(uint access, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(nint job, nint process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool IsProcessInJob(nint process, nint job, out bool result);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(nint job, int kind, ref CpuRate info, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
}
