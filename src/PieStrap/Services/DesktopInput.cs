using System.Runtime.InteropServices;

namespace PieStrap.Services;

/// <summary>
/// Kullanıcının en son ne zaman bir şeye dokunduğunu okur ve bir pencereye kısaca kamera tuşu basar.
/// Tuşlar normal Windows girdisidir; başka bir işlemin belleğine veya dosyasına dokunulmaz.
/// </summary>
internal static class DesktopInput
{
    private const ushort ScanLeft = 0x4B, ScanRight = 0x4D;
    private const uint KeyExtended = 0x1, KeyUp = 0x2, KeyScanCode = 0x8;
    private const int ShowRestore = 9, ShowMinimize = 6;
    private static readonly int[] HeldKeys = { 0x01, 0x02, 0x04, 0x05, 0x06, 0x10, 0x11, 0x12, 0x5B, 0x5C };
    private static readonly uint[] PadPackets = new uint[4];
    private static bool _padsUnavailable;

    /// <summary>Son klavye/fare girdisinin zaman damgası; değişmesi yeni girdi demektir.</summary>
    public static uint LastInputTick()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info) ? info.Time : 0;
    }

    /// <summary>Oyun kolu klavye/fare girdisi sayılmaz; kolla oynayan da oyunda sayılsın.</summary>
    public static bool GamepadMoved()
    {
        if (_padsUnavailable) return false;
        var moved = false;
        try
        {
            for (uint i = 0; i < PadPackets.Length; i++)
            {
                if (XInputGetState(i, out var state) != 0 || state.Packet == PadPackets[i]) continue;
                PadPackets[i] = state.Packet;
                moved = true;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { _padsUnavailable = true; }
        return moved;
    }

    public static IntPtr ForegroundWindow() => GetForegroundWindow();

    public static int ForegroundProcessId()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        return (int)id;
    }

    /// <summary>
    /// Pencereyi öne alır, kamerayı hafifçe sola ve geri sağa çevirir, sonra önceki pencereye döner.
    /// Kullanıcı bir şeyi basılı tutuyorsa veya tam ekran başka bir uygulamadaysa hiçbir şey yapmaz.
    /// </summary>
    public static bool NudgeCamera(IntPtr window)
    {
        if (!IsWindow(window) || HeldKeys.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0)) return false;
        var previous = GetForegroundWindow();
        var switching = previous != window;
        // 3: tam ekran Direct3D, 4: sunum. Oradaki uygulama küçülmesin.
        if (switching && SHQueryUserNotificationState(out var state) == 0 && state is 3 or 4) return false;

        var minimized = IsIconic(window);
        try
        {
            if (minimized) { ShowWindow(window, ShowRestore); Thread.Sleep(350); }
            if (!Focus(window)) return false;
            if (switching) Thread.Sleep(120);
            return Tap(window, ScanLeft) && Tap(window, ScanRight);
        }
        finally
        {
            if (minimized) ShowWindow(window, ShowMinimize);
            if (switching && previous != IntPtr.Zero && IsWindow(previous)) Focus(previous);
        }
    }

    // Tuş yalnızca hedef pencere öndeyken basılır; yanlış pencereye gitmesin.
    private static bool Tap(IntPtr window, ushort scanCode)
    {
        if (GetForegroundWindow() != window) return false;
        if (!Send(scanCode, KeyScanCode | KeyExtended)) return false;
        Thread.Sleep(70);
        Send(scanCode, KeyScanCode | KeyExtended | KeyUp);
        Thread.Sleep(50);
        return true;
    }

    private static bool Send(ushort scanCode, uint flags)
    {
        var input = new Input { Type = 1, Data = { Key = new KeyboardInput { ScanCode = scanCode, Flags = flags } } };
        return SendInput(1, new[] { input }, Marshal.SizeOf<Input>()) == 1;
    }

    private static bool Focus(IntPtr window)
    {
        if (GetForegroundWindow() == window) return true;
        // Windows arka plandaki uygulamanın pencere öne almasına izin vermez; boş bir fare girdisi bunu açar.
        SendInput(1, new[] { new Input() }, Marshal.SizeOf<Input>());
        SetForegroundWindow(window);
        if (WaitForeground(window)) return true;

        var target = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var mine = GetCurrentThreadId();
        var attached = target != 0 && target != mine && AttachThreadInput(mine, target, true);
        try { SetForegroundWindow(window); }
        finally { if (attached) AttachThreadInput(mine, target, false); }
        return WaitForeground(window);
    }

    private static bool WaitForeground(IntPtr window)
    {
        for (var i = 0; i < 10; i++)
        {
            if (GetForegroundWindow() == window) return true;
            Thread.Sleep(15);
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PadState { public uint Packet; public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LeftX, LeftY, RightX, RightY; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }

    // Boyutu en büyük üye olan fare girdisi belirler; Windows yanlış boyutu reddeder.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyboardInput Key; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort Key, ScanCode; public uint Flags, Time; public IntPtr Extra; }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint index, out PadState state);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
}
