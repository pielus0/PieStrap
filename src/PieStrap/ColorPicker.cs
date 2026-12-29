using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Doygunluk/parlaklık alanı, renk şeridi ve #RRGGBB kutusu. Windows'un eski renk penceresinin yerine geçer.</summary>
internal sealed class ColorPicker : W.StackPanel
{
    private const double AreaWidth = 260, AreaHeight = 140;
    private readonly GradientStop _hueStop = new(Colors.Red, 1);
    private readonly W.Border _areaMark = Mark(), _hueMark = Mark();
    private readonly TextBox _hex = new() { Width = 100, MaxLength = 7 };
    // Fare çok sık olay üretir; tasarım her olayda değil, saniyede en çok ~15 kez uygulanır.
    private readonly DispatcherTimer _notify = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private double _hue, _saturation, _value;
    private bool _writingHex;

    public event Action<Color>? Changed;

    public ColorPicker()
    {
        _notify.Tick += (_, _) => { _notify.Stop(); Changed?.Invoke(Current); };
        Unloaded += (_, _) => Flush();

        var area = Surface(AreaHeight, _areaMark,
            new LinearGradientBrush(new GradientStopCollection { new(Colors.White, 0), _hueStop }, new System.Windows.Point(0, 0), new System.Windows.Point(1, 0)),
            new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90));
        Drag(area, p => { _saturation = p.X / AreaWidth; _value = 1 - p.Y / AreaHeight; });

        var rainbow = new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(FromHsv(i * 60, 1, 1), i / 6.0)));
        var hue = Surface(16, _hueMark, new LinearGradientBrush(rainbow, 0));
        hue.Margin = new Thickness(0, 10, 0, 10);
        Drag(hue, p => _hue = p.X / AreaWidth * 359.9);

        AutomationProperties.SetName(_hex, "#RRGGBB");
        _hex.TextChanged += (_, _) =>
        {
            if (_writingHex || !TryParse(_hex.Text, out var color)) return;
            SetHsv(color);
            Draw();
            Queue();
        };
        HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        _hex.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        Children.Add(area);
        Children.Add(hue);
        Children.Add(_hex);
    }

    public Color Current => FromHsv(_hue, _saturation, _value);

    /// <summary>Rengi gösterir; <see cref="Changed"/> tetiklenmez.</summary>
    public void Show(Color color)
    {
        _notify.Stop();
        // Aynı renkte işaretler yerinde kalsın: siyahta ve gride renk tonu geri hesaplanamaz.
        if (color != Current) SetHsv(color);
        Draw();
        WriteHex();
    }

    /// <summary>Bekleyen son değişikliği hemen bildirir.</summary>
    public void Flush()
    {
        if (!_notify.IsEnabled) return;
        _notify.Stop();
        Changed?.Invoke(Current);
    }

    internal static bool TryParse(string text, out Color color)
    {
        text = text.Trim().TrimStart('#');
        color = default;
        if (text.Length != 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb)) return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    internal static Color FromHsv(double hue, double saturation, double value)
    {
        byte Channel(double n)
        {
            var k = (n + hue / 60) % 6;
            return (byte)Math.Round(255 * (value - value * saturation * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1))));
        }
        return Color.FromRgb(Channel(5), Channel(3), Channel(1));
    }

    internal static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), range = max - Math.Min(r, Math.Min(g, b));
        var hue = range == 0 ? 0 : max == r ? 60 * ((g - b) / range) : max == g ? 60 * ((b - r) / range + 2) : 60 * ((r - g) / range + 4);
        return (hue < 0 ? hue + 360 : hue, max == 0 ? 0 : range / max, max);
    }

    private void SetHsv(Color color)
    {
        var (hue, saturation, value) = ToHsv(color);
        if (saturation > 0) _hue = hue;
        (_saturation, _value) = (saturation, value);
    }

    private void Drag(W.Grid surface, Action<System.Windows.Point> move)
    {
        void Move(System.Windows.Input.MouseEventArgs e)
        {
            var at = e.GetPosition(surface);
            move(new(Math.Clamp(at.X, 0, AreaWidth), Math.Clamp(at.Y, 0, surface.Height)));
            Draw();
            WriteHex();
            Queue();
        }
        surface.MouseLeftButtonDown += (_, e) => { surface.CaptureMouse(); Move(e); e.Handled = true; };
        surface.MouseMove += (_, e) => { if (surface.IsMouseCaptured) Move(e); };
        surface.MouseLeftButtonUp += (_, _) => { surface.ReleaseMouseCapture(); Flush(); };
    }

    private void Queue()
    {
        if (!_notify.IsEnabled) _notify.Start();
    }

    private void Draw()
    {
        _hueStop.Color = FromHsv(_hue, 1, 1);
        _areaMark.Margin = new Thickness(_saturation * AreaWidth - 8, (1 - _value) * AreaHeight - 8, -8, -8);
        _areaMark.Background = new SolidColorBrush(Current);
        _hueMark.Margin = new Thickness(_hue / 359.9 * AreaWidth - 8, 0, -8, 0);
        _hueMark.Background = new SolidColorBrush(_hueStop.Color);
    }

    private void WriteHex()
    {
        _writingHex = true;
        _hex.Text = $"#{Current.R:X2}{Current.G:X2}{Current.B:X2}";
        _writingHex = false;
    }

    private static W.Grid Surface(double height, W.Border mark, params Brush[] layers)
    {
        var grid = new W.Grid { Width = AreaWidth, Height = height, Cursor = System.Windows.Input.Cursors.Cross, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        foreach (var layer in layers) grid.Children.Add(new W.Border { Background = layer, CornerRadius = new CornerRadius(6) });
        grid.Children.Add(mark);
        return grid;
    }

    private static W.Border Mark() => new()
    {
        Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderBrush = System.Windows.Media.Brushes.White, BorderThickness = new Thickness(2),
        HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.7 },
    };
}
