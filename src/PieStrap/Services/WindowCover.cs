using System.Runtime.InteropServices;

namespace PieStrap.Services;

/// <summary>Bir pencerenin tamamı, önündeki tek bir pencerenin arkasında mı kalıyor?</summary>
internal static class WindowCover
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Bounds { public int Left, Top, Right, Bottom; }

    private const int Previous = 3, ExtendedStyle = -20, Layered = 0x80000, ExtendedFrame = 9, Cloaked = 14;

    public static bool IsCovered(IntPtr window)
    {
        if (window == IntPtr.Zero || !TryBounds(window, out var own)) return false;
        var above = window;
        for (var i = 0; i < 1000 && (above = GetWindow(above, Previous)) != IntPtr.Zero; i++)
        {
            if (!IsWindowVisible(above) || IsIconic(above)) continue;
            // Saydam olabilen pencereler (oyun içi göstergeler gibi) arkasını göstermeye devam eder.
            if ((GetWindowLong(above, ExtendedStyle) & Layered) != 0) continue;
            if (DwmGetWindowAttribute(above, Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue; // başka masaüstünde
            if (TryBounds(above, out var other) && Contains(other, own)) return true;
        }
        return false;
    }

    internal static bool Contains(Bounds outer, Bounds inner) =>
        outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

    private static bool TryBounds(IntPtr window, out Bounds bounds) =>
        DwmGetWindowAttribute(window, ExtendedFrame, out bounds, Marshal.SizeOf<Bounds>()) == 0 && bounds.Right > bounds.Left && bounds.Bottom > bounds.Top;

    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Bounds value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}
