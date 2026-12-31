using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace PieStrap;

/// <summary>Windows'un çizdiği üst çubuğu uygulamanın temasına uydurur.</summary>
internal static class TitleBar
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    private const int UseImmersiveDarkModeBefore20H1 = 19;
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;

    /// <summary>Temanın yazı tipini ve üst çubuğunu bağlar; pencere görünmeden uygulanır, beyaz çubuk hiç görünmez.</summary>
    internal static void Attach(Window window)
    {
        window.SetResourceReference(System.Windows.Controls.Control.FontFamilyProperty, "UiFont");
        window.SourceInitialized += (_, _) => Apply(window);
    }

    /// <summary>Kendi çubuğu olmayan pencerenin köşelerini Windows 11'de yuvarlatır.</summary>
    internal static void AttachBorderless(Window window) => window.SourceInitialized += (_, _) =>
    {
        const int cornerPreference = 33, round = 2;
        try { Set(new WindowInteropHelper(window).Handle, cornerPreference, round); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    };

    /// <summary>Tema değişince açık olan bütün pencereleri yeniler.</summary>
    internal static void RefreshAll()
    {
        foreach (Window window in Application.Current.Windows)
            if (window.WindowStyle != WindowStyle.None) Apply(window);
    }

    private static void Apply(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        try
        {
            // Açık renkli tasarımda küçült ve kapat simgeleri de koyu olsun.
            var dark = window.TryFindResource("BgBrush") is not SolidColorBrush back || Services.ThemeService.Contrast(back.Color, Colors.White) > Services.ThemeService.Contrast(back.Color, Colors.Black) ? 1 : 0;
            Set(hwnd, UseImmersiveDarkMode, dark);
            Set(hwnd, UseImmersiveDarkModeBefore20H1, dark);
            // Renkler Windows 11'de geçerlidir; Windows 10'da yalnızca koyu veya açık çubuk uygulanır.
            SetBrush(window, hwnd, CaptionColor, "BgBrush");
            SetBrush(window, hwnd, TextColor, "TextPrimary");
            SetBrush(window, hwnd, BorderColor, "BorderBrushColor");
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private static void SetBrush(Window window, IntPtr hwnd, int attribute, string key)
    {
        if (window.TryFindResource(key) is SolidColorBrush { Color: var c })
            Set(hwnd, attribute, c.R | (c.G << 8) | (c.B << 16));
    }

    internal static void Set(IntPtr hwnd, int attribute, int value) =>
        _ = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
}
