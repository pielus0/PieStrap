using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using PieStrap.Services;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using SystemColors = System.Windows.SystemColors;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>
/// Ana pencerenin çerçevesini Windows yerine PieStrap çizer: istenen kadar oval köşe ve isteğe bağlı renkli düğmeler.
/// Pencere katmanlı (AllowsTransparency) yapılmaz; köşelerin saydamlığı DWM'den gelir, çizim ekran kartında kalır.
/// Taşıma, boyutlandırma ve kenara yaslama yine Windows'undur.
/// </summary>
internal sealed class WindowFrame
{
    public const int MaxRadius = 36, DefaultRadius = 20;
    private const double StripHeight = 38, ResizeEdge = 6;

    private readonly Window _window;
    private readonly W.Grid _root;
    private readonly W.Border _strip, _shade;
    private readonly W.Border _line = new() { IsHitTestVisible = false, BorderThickness = new Thickness(1) };
    private HwndSource? _source;
    private W.Button? _maximize;
    private bool _on, _dots;
    private double _radius;

    /// <param name="root">Pencerenin bütün içeriği.</param>
    /// <param name="strip">Üst çubuğun yeri; çerçeve kapalıyken yer kaplamaz.</param>
    /// <param name="shade">Pencerenin arkasındaki gölge dolgusu.</param>
    public WindowFrame(Window window, W.Grid root, W.Border strip, W.Border shade)
    {
        (_window, _root, _strip, _shade) = (window, root, strip, shade);
        window.Activated += (_, _) => Shade();
        window.Deactivated += (_, _) => Shade();
        _line.SetResourceReference(W.Border.BorderBrushProperty, "BorderBrushColor");
        W.Grid.SetRowSpan(_line, 100);
        window.SourceInitialized += (_, _) =>
        {
            _source = (HwndSource)PresentationSource.FromVisual(window);
            _source.AddHook(Hook);
            if (_on) Update();
        };
        window.StateChanged += (_, _) => { if (_on) { BuildStrip(); Shape(); } };
        root.SizeChanged += (_, _) => Shape();
    }

    /// <summary>Köşeyi ayarlar; on kapalıysa Windows'un kendi çerçevesine döner.</summary>
    public void Set(bool on, double radius, bool dots)
    {
        var rebuild = on != _on || dots != _dots;
        (_on, _dots, _radius) = (on, dots, Math.Clamp(radius, 0, MaxRadius));
        if (rebuild) Update(); else { RefreshColors(); Shape(); }
    }

    private void Update()
    {
        if (_source is null || _source.IsDisposed) return;
        _strip.Visibility = _on ? Visibility.Visible : Visibility.Collapsed;
        if (_on)
        {
            _window.Background = Brushes.Transparent;
            _root.SetResourceReference(W.Panel.BackgroundProperty, "BgBrush");
            if (!_root.Children.Contains(_line)) _root.Children.Add(_line);
            BuildStrip();
        }
        else
        {
            _window.SetResourceReference(W.Control.BackgroundProperty, "BgBrush");
            _root.ClearValue(W.Panel.BackgroundProperty);
            _root.Children.Remove(_line);
            _strip.Child = _maximize = null;
        }
        _source.CompositionTarget.BackgroundColor = _on ? Colors.Transparent : SystemColors.WindowColor;
        Glass(_source.Handle, _on);
        RefreshColors();
        // Çerçevenin değiştiğini Windows'a bildirir.
        const uint keepSizeAndPlace = 0x0001 | 0x0002 | 0x0004 | 0x0010, frameChanged = 0x0020;
        SetWindowPos(_source.Handle, IntPtr.Zero, 0, 0, 0, 0, keepSizeAndPlace | frameChanged);
        Shape();
    }

    /// <summary>Tema değişince üst çubuk kodu kendi çizgisini geri getirir; burada yeniden kaldırılır.</summary>
    public void RefreshColors()
    {
        if (_source is null || _source.IsDisposed) return;
        const int cornerPreference = 33, borderColor = 34, square = 1, round = 2, systemDefault = 0, noBorder = unchecked((int)0xFFFFFFFE);
        TitleBar.Set(_source.Handle, cornerPreference, !_on ? systemDefault : _radius < 8 ? square : round);
        if (_on) TitleBar.Set(_source.Handle, borderColor, noBorder);
    }

    private void Shape()
    {
        Shade();
        if (!_on) { _root.Clip = null; return; }
        var radius = _window.WindowState == WindowState.Maximized ? 0 : _radius;
        var clip = new RectangleGeometry(new Rect(_root.RenderSize), radius, radius);
        clip.Freeze();
        _root.Clip = clip;
        _line.CornerRadius = new CornerRadius(radius);
        _line.Visibility = _window.WindowState == WindowState.Maximized ? Visibility.Collapsed : Visibility.Visible;
        // Geniş köşe, düğmeleri ve başlığı kesmesin.
        _strip.Padding = new Thickness(Math.Max(14, radius * 0.6 + 4), 0, _dots ? 14 : Math.Max(4, radius * 0.45), 0);
    }

    /// <summary>Windows gölgeyi en fazla 8 piksellik köşeye göre çizer; daha oval köşede aradaki boşluk aydınlık kalmasın.</summary>
    private void Shade()
    {
        var show = _on && _radius > 8 && _window.WindowState != WindowState.Maximized;
        _shade.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        var (top, bottom) = _window.IsActive ? (0x20, 0x5C) : (0x10, 0x34); // gölge altta ve etkin pencerede koyudur
        _shade.Background = new LinearGradientBrush(Color.FromArgb((byte)top, 0, 0, 0), Color.FromArgb((byte)bottom, 0, 0, 0), 90);
    }

    private void BuildStrip()
    {
        var maximized = _window.WindowState == WindowState.Maximized;
        var buttons = new W.StackPanel { Orientation = W.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        W.Button Add(string key, string glyph, string color, Action click)
        {
            var button = _dots ? Dot(glyph, color, buttons) : Flat(glyph, color.Length > 0 && key == "Window_Close");
            AutomationProperties.SetName(button, UiLocalization.TranslateKey(key));
            button.Click += (_, _) => click();
            buttons.Children.Add(button);
            return button;
        }
        void Minimize() => SystemCommands.MinimizeWindow(_window);
        var (sizeKey, sizeGlyph) = maximized ? ("Window_Restore", "\uE923") : ("Window_Maximize", "\uE922");
        if (_dots)
        {
            Add("Window_Close", "\uE8BB", "#FF5F57", _window.Close);
            Add("Window_Minimize", "\uE921", "#FEBC2E", Minimize);
            _maximize = Add(sizeKey, sizeGlyph, "#28C840", ToggleSize);
        }
        else
        {
            Add("Window_Minimize", "\uE921", "", Minimize);
            _maximize = Add(sizeKey, sizeGlyph, "", ToggleSize);
            Add("Window_Close", "\uE8BB", "#C42B1C", _window.Close);
        }

        var title = new W.TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        title.SetBinding(W.TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Window.Title)) { Source = _window });
        var logo = new W.Image { Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), IsHitTestVisible = false };
        logo.SetResourceReference(W.Image.SourceProperty, "LogoImage");
        var name = new W.StackPanel { Orientation = W.Orientation.Horizontal, Children = { logo, title }, HorizontalAlignment = _dots ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left };
        buttons.HorizontalAlignment = _dots ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Right;
        _strip.Height = StripHeight;
        _strip.Child = new W.Grid { Children = { name, buttons } };
    }

    private void ToggleSize()
    {
        if (_window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(_window);
        else SystemCommands.MaximizeWindow(_window);
    }

    private static W.TextBlock Glyph(string glyph, double size) => new()
    {
        Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, FontWeight = FontWeights.Normal,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Windows'takine benzeyen düz düğme.</summary>
    private static W.Button Flat(string glyph, bool closes)
    {
        var face = new W.Border { Width = 44, Height = 28, CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, Child = Glyph(glyph, 10) };
        var button = Bare(face);
        button.IsMouseDirectlyOverChanged += (_, _) => Light();
        button.MouseEnter += (_, _) => Light();
        button.MouseLeave += (_, _) => Light();
        void Light() => LightFlat(button, button.IsMouseOver, closes);
        return button;
    }

    private static void LightFlat(W.Button button, bool over, bool closes)
    {
        if (button.Content is not W.Border { Child: W.TextBlock text } face) return;
        text.ClearValue(W.TextBlock.ForegroundProperty);
        if (!over) face.Background = Brushes.Transparent;
        else if (closes) { face.Background = new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)); text.Foreground = Brushes.White; }
        else face.SetResourceReference(W.Border.BackgroundProperty, "ButtonHoverBrush");
    }

    /// <summary>Renkli nokta; simgeler fare üç noktadan birinin üstündeyken görünür.</summary>
    private static W.Button Dot(string glyph, string color, UIElement group)
    {
        var mark = Glyph(glyph, 7);
        mark.Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0));
        mark.FontWeight = FontWeights.Bold;
        mark.Visibility = Visibility.Hidden;
        group.MouseEnter += (_, _) => mark.Visibility = Visibility.Visible;
        group.MouseLeave += (_, _) => mark.Visibility = Visibility.Hidden;
        var dot = new W.Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(6.5), Background = (Brush)new BrushConverter().ConvertFromString(color)!, Child = mark };
        // Nokta küçük, tıklanan alan geniştir.
        return Bare(new W.Border { Background = Brushes.Transparent, Padding = new Thickness(4, 8, 4, 8), Child = dot });
    }

    private static W.Button Bare(UIElement content)
    {
        var host = new FrameworkElementFactory(typeof(W.ContentPresenter));
        return new W.Button { Content = content, Focusable = false, Cursor = System.Windows.Input.Cursors.Arrow, Template = new W.ControlTemplate(typeof(W.Button)) { VisualTree = host } };
    }

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int calcSize = 0x0083, hitTest = 0x0084, activate = 0x0086, mouseMove = 0x00A0, leftDown = 0x00A1, leftUp = 0x00A2, mouseLeave = 0x02A2, maximizeButton = 9;
        if (!_on) return IntPtr.Zero;
        switch (message)
        {
            case calcSize when wParam != IntPtr.Zero:
                // İçerik pencerenin tamamını kaplar; büyütülmüş pencerede Windows'un ekran dışına taşırdığı kenar çıkarılır.
                if (IsZoomed(hwnd))
                {
                    var rect = Marshal.PtrToStructure<Rect32>(lParam);
                    var dpi = GetDpiForWindow(hwnd);
                    const int padded = 92;
                    var x = GetSystemMetricsForDpi(32, dpi) + GetSystemMetricsForDpi(padded, dpi);
                    var y = GetSystemMetricsForDpi(33, dpi) + GetSystemMetricsForDpi(padded, dpi);
                    rect = new Rect32 { Left = rect.Left + x, Top = rect.Top + y, Right = rect.Right - x, Bottom = rect.Bottom - y };
                    Marshal.StructureToPtr(rect, lParam, false);
                }
                handled = true;
                return IntPtr.Zero;
            case activate:
                handled = true; // Windows kendi başlık çubuğunu çizmesin
                return DefWindowProc(hwnd, message, wParam, new IntPtr(-1));
            case hitTest:
                handled = true;
                return HitTest(lParam);
            case mouseMove when !_dots && _maximize is not null:
                LightFlat(_maximize, wParam == maximizeButton, false);
                break;
            case mouseLeave when !_dots && _maximize is not null:
                LightFlat(_maximize, false, false);
                break;
            case leftDown when wParam == maximizeButton:
                handled = true;
                break;
            case leftUp when wParam == maximizeButton:
                handled = true;
                ToggleSize();
                break;
        }
        return IntPtr.Zero;
    }

    private IntPtr HitTest(IntPtr lParam)
    {
        const int client = 1, caption = 2, maximizeButton = 9;
        var packed = lParam.ToInt64();
        var point = _root.PointFromScreen(new System.Windows.Point((short)packed, (short)(packed >> 16)));
        if (_window.WindowState != WindowState.Maximized && _window.ResizeMode != ResizeMode.NoResize &&
            Edge(point, _root.RenderSize, _radius) is > 0 and var edge) return edge;
        if (point.Y > StripHeight || _strip.InputHitTest(_strip.PointFromScreen(new System.Windows.Point((short)packed, (short)(packed >> 16)))) is not DependencyObject hit) return client;
        for (var at = hit; at is not null && at != _strip; at = VisualTreeHelper.GetParent(at))
            if (at is W.Button button) return !_dots && button == _maximize ? maximizeButton : client; // Windows 11 yerleşim menüsü bu cevapla açılır
        return caption;
    }

    /// <summary>Noktanın denk geldiği boyutlandırma kenarı (HT değeri); içerideyse 0. Oval köşede tutulacak alan kavisi izler.</summary>
    internal static int Edge(System.Windows.Point at, System.Windows.Size size, double radius)
    {
        var corner = Math.Max(12, radius);
        bool left = at.X < corner, right = at.X > size.Width - corner, top = at.Y < corner, bottom = at.Y > size.Height - corner;
        if ((left || right) && (top || bottom))
        {
            var fromCurve = radius >= 12
                ? radius - Math.Sqrt(Math.Pow((left ? radius - at.X : at.X - size.Width + radius), 2) + Math.Pow((top ? radius - at.Y : at.Y - size.Height + radius), 2))
                : Math.Min(left ? at.X : size.Width - at.X, top ? at.Y : size.Height - at.Y);
            if (fromCurve > ResizeEdge) return 0;
            return top ? left ? 13 : 14 : left ? 16 : 17;
        }
        return at.X < ResizeEdge ? 10 : at.X > size.Width - ResizeEdge ? 11 : at.Y < ResizeEdge ? 12 : at.Y > size.Height - ResizeEdge ? 15 : 0;
    }

    /// <summary>Boş bir bulanıklık bölgesi verilince DWM pencerenin saydam piksellerini gerçekten saydam gösterir.</summary>
    private static void Glass(IntPtr hwnd, bool on)
    {
        var region = on ? CreateRectRgn(0, 0, -1, -1) : IntPtr.Zero;
        try
        {
            var blur = new BlurBehind { Flags = on ? 3u : 1u, Enable = on ? 1 : 0, Region = region };
            _ = DwmEnableBlurBehindWindow(hwnd, ref blur);
        }
        finally { if (region != IntPtr.Zero) DeleteObject(region); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32 { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlurBehind { public uint Flags; public int Enable; public IntPtr Region; public int OnMaximized; }

    [DllImport("dwmapi.dll")] private static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, ref BlurBehind blur);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
