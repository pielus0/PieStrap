using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PieStrap.Models;
using Point = System.Windows.Point;

namespace PieStrap;

/// <summary>Nişangâhı ekran pikselleriyle çizer; ekran ölçeklemesi kalınlığı değiştirmez.</summary>
internal sealed class CrosshairView : FrameworkElement
{
    private GameLook _look = new();

    public CrosshairView() => IsHitTestVisible = false;

    public GameLook Look { get => _look; set { _look = value.Copy(); InvalidateVisual(); } }

    /// <summary>Ortadan en uç noktaya kadar piksel.</summary>
    internal static int Reach(GameLook look) => look.Gap + look.Size + look.Thickness + 3;

    protected override void OnRender(DrawingContext dc)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var center = new Point(Math.Round(ActualWidth * dpi.DpiScaleX / 2), Math.Round(ActualHeight * dpi.DpiScaleY / 2));
        dc.PushTransform(new ScaleTransform(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY));
        Draw(dc, center, _look);
        dc.Pop();
    }

    private static void Draw(DrawingContext dc, Point c, GameLook look)
    {
        ColorPicker.TryParse(look.Color, out var color);
        var brush = new SolidColorBrush(color);
        var edge = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0));
        double t = look.Thickness, half = Math.Floor(t / 2), gap = look.Gap, size = look.Size;

        if (look.Shape == "circle")
        {
            var radius = gap + size;
            if (look.Outline) dc.DrawEllipse(null, new System.Windows.Media.Pen(edge, t + 2), c, radius, radius);
            dc.DrawEllipse(null, new System.Windows.Media.Pen(brush, t), c, radius, radius);
            return;
        }
        if (look.Shape == "dot")
        {
            var radius = t + 1;
            if (look.Outline) dc.DrawEllipse(edge, null, c, radius + 1, radius + 1);
            dc.DrawEllipse(brush, null, c, radius, radius);
            return;
        }

        var bars = new List<Rect>
        {
            new(c.X - half - gap - size, c.Y - half, size, t), new(c.X - half + t + gap, c.Y - half, size, t),
            new(c.X - half, c.Y - half + t + gap, t, size),
        };
        if (look.Shape != "t") bars.Add(new(c.X - half, c.Y - half - gap - size, t, size));
        if (look.Shape == "crossdot") bars.Add(new(c.X - half, c.Y - half, t, t));

        if (look.Shape == "x") dc.PushTransform(new RotateTransform(45, c.X - half + t / 2, c.Y - half + t / 2));
        if (look.Outline) foreach (var bar in bars) dc.DrawRectangle(edge, null, Rect.Inflate(bar, 1, 1));
        foreach (var bar in bars) dc.DrawRectangle(brush, null, bar);
        if (look.Shape == "x") dc.Pop();
    }
}

/// <summary>Roblox penceresinin ortasında duran, tıklamaları geçiren nişangâh.</summary>
internal sealed class CrosshairWindow : Window
{
    private const int GwlExStyle = -20;
    private const long ClickThroughToolNoActivate = 0x20 | 0x80 | 0x08000000;
    private const uint NoActivate = 0x0010;
    private static readonly IntPtr Topmost_ = new(-1);

    private readonly CrosshairView _view = new();

    public CrosshairWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top, Width, Height) = (-32000, -32000, 40, 40);
        Content = _view;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() | ClickThroughToolNoActivate));
        };
    }

    /// <returns>Oyunun görünen alanı yoksa (küçültülmüşse) false.</returns>
    public bool Follow(IntPtr game, GameLook look)
    {
        // Çerçeve ve başlık çubuğu sayılmaz; oyunun kendi ortası içeride kalan alanındır.
        var origin = new NativePoint();
        if (!GetClientRect(game, out var area) || area.Right < 100 || area.Bottom < 100 || !ClientToScreen(game, ref origin))
        {
            if (IsVisible) Hide();
            return false;
        }
        _view.Look = look;
        if (!IsVisible) Show();
        var reach = CrosshairView.Reach(look);
        SetWindowPos(new WindowInteropHelper(this).Handle, Topmost_, origin.X + area.Right / 2 - reach, origin.Y + area.Bottom / 2 - reach, reach * 2, reach * 2, NoActivate);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);
}
