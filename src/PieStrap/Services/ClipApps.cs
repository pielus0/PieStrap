using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace PieStrap.Services;

internal sealed record RunningProcess(int Id, int ParentId, string Name);

/// <param name="Name">Ayarlarda saklanan program adı, ör. "Discord".</param>
internal sealed record ClipApp(string Name, string Title, BitmapSource? Icon);

/// <summary>Sesi klibe eklenebilecek uygulamalar.</summary>
internal static class ClipApps
{
    private const string Game = "RobloxPlayerBeta";
    private static readonly HashSet<string> Hidden = new(StringComparer.OrdinalIgnoreCase)
        { Game, "PieStrap", "explorer", "ApplicationFrameHost", "TextInputHost", "SystemSettings", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "svchost", "audiodg", "Idle", "System" };
    /// <summary>Saatin yanında çalışırken penceresi görünmeyen uygulamalar da listede olsun.</summary>
    private static readonly HashSet<string> OftenInTray = new(StringComparer.OrdinalIgnoreCase)
        { "Discord", "DiscordPTB", "DiscordCanary", "Spotify", "ts3client_win64", "TeamSpeak", "Steam" };

    /// <summary>Seçilen uygulamaların ses çıkaran işlemleri.</summary>
    /// <param name="Blocked">Roblox'u kendisi başlatmış uygulamalar: Windows onların sesini Roblox'unkinden ayıramaz, oyun iki kez duyulurdu.</param>
    public static (HashSet<int> Processes, List<string> Blocked) Choose(IEnumerable<string> names, IReadOnlyList<RunningProcess> running, IReadOnlySet<int> withSound, int game)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var parents = running.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().ParentId);
        var gameParents = Ancestors(game, parents);
        var chosen = new HashSet<int>();
        var blocked = new List<string>();
        foreach (var process in running)
        {
            if (!withSound.Contains(process.Id) || !wanted.Contains(process.Name) || Hidden.Contains(process.Name) || process.Id == game) continue;
            if (gameParents.Contains(process.Id)) blocked.Add(process.Name); else chosen.Add(process.Id);
        }
        // Bir işlem dinlenince alt işlemleri de duyulur; aynı ses iki kez eklenmesin.
        chosen.RemoveWhere(id => Ancestors(id, parents).Overlaps(chosen));
        return (chosen, blocked);
    }

    private static HashSet<int> Ancestors(int id, Dictionary<int, int> parents)
    {
        var found = new HashSet<int>();
        while (parents.TryGetValue(id, out var parent) && parent != 0 && found.Add(parent)) id = parent;
        return found;
    }

    /// <summary>Penceresi olan, ses çıkaran veya daha önce seçilmiş uygulamalar.</summary>
    public static List<ClipApp> List(IEnumerable<string> selected)
    {
        var sound = AutoMuter.ProcessesWithSound();
        var apps = new Dictionary<string, ClipApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
                try
                {
                    var name = process.ProcessName;
                    if (Hidden.Contains(name) || apps.ContainsKey(name)) continue;
                    if (!sound.Contains(process.Id) && !OftenInTray.Contains(name) && process.MainWindowHandle == IntPtr.Zero) continue;
                    var path = PathOf(process.Id);
                    var title = path is null ? null : FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
                    apps[name] = new ClipApp(name, string.IsNullOrEmpty(title) ? name : title, path is null ? null : IconOf(path));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or ArgumentException) { }
        // Şu an kapalı olan seçimler de görünür; yoksa kaldırılamazdı.
        foreach (var name in selected) if (!Hidden.Contains(name)) apps.TryAdd(name, new ClipApp(name, name, null));
        return apps.Values.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static List<RunningProcess> Running()
    {
        var list = new List<RunningProcess>();
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == -1) return list;
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (var more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
                list.Add(new((int)entry.Id, (int)entry.ParentId, Path.GetFileNameWithoutExtension(entry.File)));
        }
        finally { CloseHandle(snapshot); }
        return list;
    }

    private static string? PathOf(int id)
    {
        var process = OpenProcess(0x1000, false, id); // yalnızca adını sormaya yeten izin
        if (process == 0) return null;
        try
        {
            var text = new char[1024];
            var length = text.Length;
            return QueryFullProcessImageNameW(process, 0, text, ref length) ? new string(text, 0, length) : null;
        }
        finally { CloseHandle(process); }
    }

    private static BitmapSource? IconOf(string path)
    {
        using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
        if (icon is null) return null;
        var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        image.Freeze();
        return image;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Id;
        public nint Heap;
        public uint Module, Threads, ParentId;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
    }

    [DllImport("kernel32.dll")] private static extern nint CreateToolhelp32Snapshot(uint flags, uint process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] name, ref int length);
}
