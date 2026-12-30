using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PieStrap.Services;

/// <summary>Öndeki pencere Roblox değilken Roblox'un sesini Windows ses karıştırıcısından kapatır. Oyuna dokunmaz.</summary>
internal sealed class AutoMuter(bool pending)
{
    private readonly object _gate = new();
    private readonly AutoMuteState _state = new(pending);

    /// <returns>Bizim kapattığımız bir ses hâlâ kapalıysa true.</returns>
    public bool Run(bool enabled, int foregroundProcessId)
    {
        lock (_gate)
        {
            var running = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
                using (process) running.Add(process.Id);

            var sessions = running.Count == 0 ? new() : FindSessions(running);
            try
            {
                var muted = sessions.ToDictionary(s => s.Key, s => s.Value.All(IsMuted));
                foreach (var (id, mute) in _state.Next(running, muted, id => enabled && id != foregroundProcessId))
                    foreach (var volume in sessions[id])
                    {
                        var context = Guid.Empty;
                        volume.SetMute(mute, ref context);
                    }
            }
            finally
            {
                foreach (var volume in sessions.Values.SelectMany(v => v)) Marshal.ReleaseComObject(volume);
            }
            return _state.Pending;
        }
    }

    /// <summary>Windows ses karıştırıcısında yeri olan işlemler.</summary>
    internal static HashSet<int> ProcessesWithSound()
    {
        var sessions = FindSessions(null);
        foreach (var volume in sessions.Values.SelectMany(v => v)) Marshal.ReleaseComObject(volume);
        return sessions.Keys.ToHashSet();
    }

    private static bool IsMuted(ISimpleAudioVolume volume) => volume.GetMute(out var muted) == 0 && muted;

    /// <summary>Roblox varsayılan dışındaki bir hoparlöre de çalabilir; bütün etkin çıkışlara bakılır.</summary>
    private static Dictionary<int, List<ISimpleAudioVolume>> FindSessions(HashSet<int>? processes)
    {
        var found = new Dictionary<int, List<ISimpleAudioVolume>>();
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDeviceCollection? devices = null;
        try
        {
            if (enumerator.EnumAudioEndpoints(0, 1, out devices) != 0 || devices.GetCount(out var deviceCount) != 0) return found;
            for (uint d = 0; d < deviceCount; d++)
            {
                if (devices.Item(d, out var device) != 0) continue;
                object? manager = null;
                IAudioSessionEnumerator? list = null;
                try
                {
                    var id = typeof(IAudioSessionManager2).GUID;
                    if (device.Activate(ref id, 23, IntPtr.Zero, out manager) != 0 ||
                        ((IAudioSessionManager2)manager).GetSessionEnumerator(out list) != 0 || list.GetCount(out var count) != 0) continue;
                    for (var s = 0; s < count; s++)
                    {
                        if (list.GetSession(s, out var session) != 0) continue;
                        if (session is IAudioSessionControl2 control && control.GetProcessId(out var process) == 0 &&
                            (processes is null || processes.Contains((int)process)) && session is ISimpleAudioVolume volume)
                        {
                            if (!found.TryGetValue((int)process, out var volumes)) found[(int)process] = volumes = new();
                            volumes.Add(volume);
                        }
                        else Marshal.ReleaseComObject(session);
                    }
                }
                finally
                {
                    if (list is not null) Marshal.ReleaseComObject(list);
                    if (manager is not null) Marshal.ReleaseComObject(manager);
                    Marshal.ReleaseComObject(device);
                }
            }
        }
        finally
        {
            if (devices is not null) Marshal.ReleaseComObject(devices);
            Marshal.ReleaseComObject(enumerator);
        }
        return found;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    // Kullanılmayan yöntemler yalnızca sırayı korumak için var.
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        void GetState();
        void GetDisplayName();
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        void RegisterAudioSessionNotification();
        void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();
        void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint processId);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume();
        void GetMasterVolume();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
