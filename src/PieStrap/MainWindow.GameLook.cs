using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PieStrap.Models;
using PieStrap.Services;
using Orientation = System.Windows.Controls.Orientation;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Modlar sayfası: nişangâh, ekran rengi ve bunların oyuna göre ayarı.</summary>
public partial class MainWindow
{
    private const int PreviewWidth = 460, PreviewHeight = 190;

    private readonly DispatcherTimer _lookTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly InGameLog _inGameLog = new();
    private readonly List<Action<GameLook>> _lookSync = new();
    private CrosshairWindow? _crosshair;
    private int _lookFrontId;
    private bool _lookFrontIsRoblox;
    /// <summary>Düzenlenen oyun; null ise bütün oyunlar.</summary>
    private string? _lookPlace;
    private bool _lookSyncing;
    private byte[]? _previewPixels;

    private void InitGameLook()
    {
        _settings.Look = (_settings.Look ?? new()).Clean();
        _settings.GameLooks ??= new();
        foreach (var (place, look) in _settings.GameLooks.ToList())
            if (look is null || !DesktopShortcutService.IsValidPlaceId(place)) _settings.GameLooks.Remove(place); else look.Clean();
        _lookTimer.Tick += (_, _) => TickGameLook();
        BuildGameLook();
        ApplyGameLook();
    }

    // ---------- Oyunun üstünde ----------

    internal static GameLook LookFor(AppSettings settings, string? placeId) =>
        GamePlaces.Find(settings.GameLooks, placeId) ?? settings.Look;

    private void ApplyGameLook()
    {
        _lookTimer.IsEnabled = _settings.GameLooks.Values.Append(_settings.Look).Any(l => l.Crosshair || l.Colors);
        if (_lookTimer.IsEnabled) TickGameLook(); else StopGameLook();
    }

    private void StopGameLook()
    {
        _lookTimer.Stop();
        _crosshair?.Close();
        _crosshair = null;
        ScreenColor.Apply(null);
    }

    /// <summary>Yalnızca Roblox öndeyken ve bir oyunun içindeyken görünür; başka pencereye geçince ekran eski haline döner.</summary>
    private void TickGameLook()
    {
        try
        {
            var window = DesktopInput.ForegroundWindow();
            var id = DesktopInput.ForegroundProcessId();
            if (id != _lookFrontId) (_lookFrontId, _lookFrontIsRoblox) = (id, IsRoblox(id));
            var look = _lookFrontIsRoblox && (!_settings.TrackGameActivity || _inGameLog.IsInGame()) ? LookFor(_settings, _activePlaceId) : null;

            ScreenColor.Apply(look is { Colors: true } ? look : null);
            if (look is { Crosshair: true }) (_crosshair ??= new CrosshairWindow()).Follow(window, look);
            else if (_crosshair is { IsVisible: true }) _crosshair.Hide();
        }
        catch (Exception ex)
        {
            AppLog.Write("Nişangâh veya ekran rengi güncellenemedi.", ex);
            StopGameLook();
        }
    }

    private static bool IsRoblox(int processId)
    {
        try { using var process = Process.GetProcessById(processId); return process.ProcessName == "RobloxPlayerBeta"; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    // ---------- Sayfa ----------

    private GameLook ShownLook => LookFor(_settings, _lookPlace);

    private void EditLook(Action<GameLook> change)
    {
        if (_lookSyncing) return;
        if (_lookPlace is not null && !_settings.GameLooks.ContainsKey(_lookPlace)) _settings.GameLooks[_lookPlace] = _settings.Look.Copy();
        change(ShownLook);
        QueueSettingsSave();
        SyncGameLook();
        ApplyGameLook();
    }

    private void SyncGameLook()
    {
        _lookSyncing = true;
        try { foreach (var sync in _lookSync) sync(ShownLook); }
        finally { _lookSyncing = false; }
    }

    private void BuildGameLook()
    {
        _lookSync.Clear();
        GameLookHost.Children.Clear();
        GameLookHost.Children.Add(BuildLookPreview());
        GameLookHost.Children.Add(BuildCrosshairCard());
        GameLookHost.Children.Add(BuildColorCard());
        SyncGameLook();
    }

    private W.Border LookCard(params UIElement[] children)
    {
        var panel = new W.StackPanel();
        foreach (var child in children) panel.Children.Add(child);
        return new W.Border { Style = (Style)FindResource("SettingCard"), Child = panel };
    }

    private W.TextBlock LookText(string key, string style) => new() { Text = UiLocalization.TranslateKey(key), Style = (Style)FindResource(style) };

    /// <summary>Seçili kutucuk kalın çerçeveli ve hafif renklidir; çerçeve hep aynı kalınlıkta durur ki kutucuklar oynamasın.</summary>
    private void MarkTile(W.Button tile, bool selected)
    {
        tile.BorderThickness = new Thickness(2);
        tile.SetResourceReference(BorderBrushProperty, selected ? "AccentBrush" : "BorderBrushColor");
        tile.SetResourceReference(BackgroundProperty, selected ? "RowSelectedBrush" : "CardBrush");
        AutomationProperties.SetItemStatus(tile, selected ? UiLocalization.TranslateKey("Mods_Selected") : "");
    }

    private UIElement BuildLookPreview()
    {
        var places = new W.ComboBox { Width = 260, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 8, 12, 0) };
        AutomationProperties.SetName(places, UiLocalization.TranslateKey("Look_GameTitle"));
        var names = new GameInfoService(AppHttp.Shared);
        var known = new[] { FavoriteGamesList.ItemsSource, RecentGamesList.ItemsSource }.OfType<IEnumerable<RecentGameItem>>().SelectMany(g => g).Select(g => g.PlaceId);
        if (_activePlaceId is { } active) known = known.Prepend(active);
        places.Items.Add(new W.ComboBoxItem { Content = UiLocalization.TranslateKey("Look_AllGames") });
        // Oyunun ayarı başka bir bölümünde kayıtlıysa liste o numarayı kullanır; ayar iki kez açılmasın.
        foreach (var place in known.Select(p => _settings.GameLooks.ContainsKey(p) ? p : _settings.GameLooks.Keys.FirstOrDefault(k => GamePlaces.SameGame(k, p)) ?? p)
            .Concat(_settings.GameLooks.Keys).Where(DesktopShortcutService.IsValidPlaceId).DistinctBy(GamePlaces.Root))
            places.Items.Add(new W.ComboBoxItem { Tag = place });
        places.SelectedItem = places.Items.OfType<W.ComboBoxItem>().FirstOrDefault(i => GamePlaces.SameGame(i.Tag as string, _lookPlace)) ?? places.Items[0];
        _lookPlace = (places.SelectedItem as W.ComboBoxItem)?.Tag as string;
        places.SelectionChanged += (_, _) =>
        {
            if (_lookSyncing) return;
            _lookPlace = (places.SelectedItem as W.ComboBoxItem)?.Tag as string;
            SyncGameLook();
        };
        var reset = new W.Button { Content = UiLocalization.TranslateKey("Look_UseGeneral"), Margin = new Thickness(0, 8, 0, 0) };
        reset.Click += (_, _) =>
        {
            if (_lookPlace is null || !_settings.GameLooks.Remove(_lookPlace)) return;
            QueueSettingsSave();
            SyncGameLook();
            ApplyGameLook();
        };
        var hint = LookText("Look_GameHint", "CardHint");

        var scene = new W.Image { Width = PreviewWidth, Height = PreviewHeight, Stretch = Stretch.Fill };
        var crosshair = new CrosshairView();
        var preview = new W.Border
        {
            Width = PreviewWidth, Height = PreviewHeight, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0),
            Clip = new RectangleGeometry(new Rect(0, 0, PreviewWidth, PreviewHeight), 8, 8), Child = new W.Grid { Children = { scene, crosshair } },
        };
        AutomationProperties.SetName(preview, UiLocalization.TranslateKey("Look_Preview"));

        _lookSync.Add(look =>
        {
            foreach (var item in places.Items.OfType<W.ComboBoxItem>())
                if (item.Tag is string place)
                    item.Content = (names.GetCached(place).Name ?? place) + (_settings.GameLooks.ContainsKey(place) ? " · " + UiLocalization.TranslateKey("Look_Own") : "");
            reset.Visibility = _lookPlace is not null && _settings.GameLooks.ContainsKey(_lookPlace) ? Visibility.Visible : Visibility.Collapsed;
            crosshair.Look = look;
            crosshair.Visibility = look.Crosshair ? Visibility.Visible : Visibility.Hidden;
            scene.Source = PreviewScene(look.Colors ? look : new GameLook());
        });
        return LookCard(LookText("Look_GameTitle", "CardTitle"), hint, new W.WrapPanel { Children = { places, reset } }, preview);
    }

    private UIElement BuildCrosshairCard()
    {
        var on = LookCheck("Look_Crosshair", l => l.Crosshair, (l, v) => l.Crosshair = v);
        var options = new W.StackPanel { Margin = new Thickness(26, 6, 0, 0) };

        var shapes = new W.WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var shape in GameLook.Shapes)
        {
            var icon = new CrosshairView { Width = 44, Height = 44, Look = new GameLook { Shape = shape, Color = "#FFFFFF", Size = shape == "circle" ? 6 : 8, Gap = shape == "circle" ? 6 : 4, Outline = false, Thickness = shape == "dot" ? 4 : 2 } };
            var tile = new W.Button { Style = (Style)FindResource("TileButton"), Padding = new Thickness(6), Margin = new Thickness(0, 0, 8, 8), Content = icon };
            var name = UiLocalization.TranslateKey(shape switch
            {
                "crossdot" => "Look_Shape_crossdot", "dot" => "Look_Shape_dot", "circle" => "Look_Shape_circle", "t" => "Look_Shape_t", "x" => "Look_Shape_x", _ => "Look_Shape_cross",
            });
            AutomationProperties.SetName(tile, name);
            tile.ToolTip = name;
            tile.Click += (_, _) => EditLook(l => l.Shape = shape);
            shapes.Children.Add(tile);
            _lookSync.Add(look =>
            {
                MarkTile(tile, look.Shape == shape);
                var ink = ((SolidColorBrush)FindResource("TextPrimary")).Color;
                icon.Look = new GameLook { Shape = shape, Color = $"#{ink.R:X2}{ink.G:X2}{ink.B:X2}", Size = icon.Look.Size, Gap = icon.Look.Gap, Thickness = icon.Look.Thickness, Outline = false };
            });
        }
        options.Children.Add(shapes);

        var colors = new W.WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        var picker = new ColorPicker { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) };
        picker.Changed += color => EditLook(l => l.Color = $"#{color.R:X2}{color.G:X2}{color.B:X2}");
        foreach (var value in new[] { "#3DFF6E", "#FF4D4D", "#33D6FF", "#FFE14D", "#FF5CF0", "#FFFFFF" })
        {
            var swatch = LookSwatch(value);
            AutomationProperties.SetName(swatch, value);
            swatch.Click += (_, _) => EditLook(l => l.Color = value);
            colors.Children.Add(swatch);
            _lookSync.Add(look => MarkTile(swatch, look.Color.Equals(value, StringComparison.OrdinalIgnoreCase)));
        }
        var more = new W.Button { Content = UiLocalization.TranslateKey("Look_OtherColor"), Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Center };
        more.Click += (_, _) => picker.Visibility = picker.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        colors.Children.Add(more);
        options.Children.Add(colors);
        options.Children.Add(picker);
        _lookSync.Add(look => { if (ColorPicker.TryParse(look.Color, out var color) && color != picker.Current) picker.Show(color); });

        options.Children.Add(LookSlider("Look_Size", 2, 40, 1, " px", l => l.Size, (l, v) => l.Size = v, l => l.Shape != "dot"));
        options.Children.Add(LookSlider("Look_Thickness", 1, 10, 1, " px", l => l.Thickness, (l, v) => l.Thickness = v));
        options.Children.Add(LookSlider("Look_Gap", 0, 30, 1, " px", l => l.Gap, (l, v) => l.Gap = v, l => l.Shape is not ("dot" or "circle")));
        options.Children.Add(LookCheck("Look_Outline", l => l.Outline, (l, v) => l.Outline = v));
        _lookSync.Add(look => options.Visibility = look.Crosshair ? Visibility.Visible : Visibility.Collapsed);
        return LookCard(on, LookText("Look_CrosshairHint", "CheckHint"), options);
    }

    private UIElement BuildColorCard()
    {
        var on = LookCheck("Look_Colors", l => l.Colors, (l, v) => l.Colors = v);
        var options = new W.StackPanel { Margin = new Thickness(26, 6, 0, 0) };
        var presets = new W.WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (key, brightness, vividness, warmth) in new[] { ("Look_PresetNormal", 100, 100, 0), ("Look_PresetVivid", 105, 140, 0), ("Look_PresetBright", 125, 105, 0), ("Look_PresetNight", 85, 95, 55) })
        {
            var tile = new W.Button { Style = (Style)FindResource("TileButton"), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 8), Content = UiLocalization.TranslateKey(key) };
            tile.Click += (_, _) => EditLook(l => (l.Brightness, l.Vividness, l.Warmth) = (brightness, vividness, warmth));
            presets.Children.Add(tile);
            _lookSync.Add(l => MarkTile(tile, (l.Brightness, l.Vividness, l.Warmth) == (brightness, vividness, warmth)));
        }
        options.Children.Add(presets);
        options.Children.Add(LookSlider("Look_Brightness", 60, 150, 5, "%", l => l.Brightness, (l, v) => l.Brightness = v));
        options.Children.Add(LookSlider("Look_Vividness", 0, 200, 5, "%", l => l.Vividness, (l, v) => l.Vividness = v));
        options.Children.Add(LookSlider("Look_Warmth", 0, 100, 5, "%", l => l.Warmth, (l, v) => l.Warmth = v));
        var blocked = LookText("Look_ColorsBlocked", "CardHint");
        blocked.SetResourceReference(W.TextBlock.ForegroundProperty, "WarnBrush");
        options.Children.Add(blocked);
        _lookSync.Add(look =>
        {
            options.Visibility = look.Colors ? Visibility.Visible : Visibility.Collapsed;
            blocked.Visibility = look.Colors && ScreenColor.Blocked() ? Visibility.Visible : Visibility.Collapsed;
        });
        return LookCard(on, LookText("Look_ColorsHint", "CheckHint"), options);
    }

    private W.CheckBox LookCheck(string key, Func<GameLook, bool> read, Action<GameLook, bool> write)
    {
        var box = new W.CheckBox { Content = UiLocalization.TranslateKey(key) };
        box.Click += (_, _) => EditLook(l => write(l, box.IsChecked == true));
        _lookSync.Add(l => box.IsChecked = read(l));
        return box;
    }

    private UIElement LookSlider(string key, int min, int max, int step, string unit, Func<GameLook, int> read, Action<GameLook, int> write, Func<GameLook, bool>? shown = null)
    {
        var label = new W.TextBlock { Text = UiLocalization.TranslateKey(key), VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
        var slider = new W.Slider { Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 4, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(slider, label.Text);
        var value = new W.TextBlock { TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        W.Grid.SetColumn(slider, 1);
        W.Grid.SetColumn(value, 2);
        var row = new W.Grid
        {
            MaxWidth = 460, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Width = 460, Margin = new Thickness(0, 0, 0, 10),
            ColumnDefinitions = { new() { Width = new GridLength(110) }, new(), new() { Width = new GridLength(58) } }, Children = { label, slider, value },
        };
        slider.ValueChanged += (_, _) => EditLook(l => write(l, (int)Math.Round(slider.Value)));
        _lookSync.Add(l =>
        {
            slider.Value = read(l);
            value.Text = read(l).ToString(CultureInfo.InvariantCulture) + unit;
            row.Visibility = shown?.Invoke(l) == false ? Visibility.Collapsed : Visibility.Visible;
        });
        return row;
    }

    private W.Button LookSwatch(string value)
    {
        ColorPicker.TryParse(value, out var color);
        return new W.Button
        {
            Style = (Style)FindResource("TileButton"), Padding = new Thickness(5), Margin = new Thickness(0, 0, 8, 8),
            Content = new W.Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(color), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0x80, 0x80, 0x80)) },
        };
    }

    // ---------- Önizleme ----------

    /// <summary>Ekranda uygulanacak dönüşümün aynısı küçük bir sahneye uygulanır.</summary>
    private ImageSource PreviewScene(GameLook look)
    {
        const int stride = PreviewWidth * 4;
        if (_previewPixels is null)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) DrawPreviewScene(dc);
            var bitmap = new RenderTargetBitmap(PreviewWidth, PreviewHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.CopyPixels(_previewPixels = new byte[stride * PreviewHeight], stride, 0);
        }
        var m = ScreenColor.Matrix(look);
        var pixels = new byte[_previewPixels.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            float b = _previewPixels[i], g = _previewPixels[i + 1], r = _previewPixels[i + 2];
            pixels[i + 2] = (byte)Math.Clamp(r * m[0] + g * m[5] + b * m[10], 0, 255);
            pixels[i + 1] = (byte)Math.Clamp(r * m[1] + g * m[6] + b * m[11], 0, 255);
            pixels[i] = (byte)Math.Clamp(r * m[2] + g * m[7] + b * m[12], 0, 255);
            pixels[i + 3] = 255;
        }
        var result = BitmapSource.Create(PreviewWidth, PreviewHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    private static void DrawPreviewScene(DrawingContext dc)
    {
        static SolidColorBrush Ink(int rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        void Block(double x, double y, double w, double h, int front, int top, int side)
        {
            const double d = 16;
            dc.DrawRectangle(Ink(front), null, new Rect(x, y, w, h));
            Polygon(top, new(x, y), new(x + d, y - d), new(x + w + d, y - d), new(x + w, y));
            Polygon(side, new(x + w, y), new(x + w + d, y - d), new(x + w + d, y + h - d), new(x + w, y + h));
        }
        void Polygon(int color, params System.Windows.Point[] points)
        {
            var shape = new StreamGeometry();
            using (var g = shape.Open()) { g.BeginFigure(points[0], true, true); g.PolyLineTo(points[1..], false, false); }
            dc.DrawGeometry(Ink(color), null, shape);
        }

        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x5B, 0x9F, 0xE0), Color.FromRgb(0xC4, 0xE0, 0xF2), 90), null, new Rect(0, 0, PreviewWidth, 125));
        dc.DrawEllipse(Ink(0xFFF3C4), null, new(388, 34), 17, 17);
        Polygon(0x7C9DB8, new(0, 118), new(70, 62), new(128, 100), new(200, 48), new(290, 112), new(350, 78), new(460, 120), new(460, 130), new(0, 130));
        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x5E, 0xA8, 0x4F), Color.FromRgb(0x3B, 0x7A, 0x38), 90), null, new Rect(0, 118, PreviewWidth, 72));
        Polygon(0xB9A27C, new(205, 118), new(245, 118), new(330, 190), new(110, 190));
        Block(36, 92, 62, 58, 0xC0503F, 0xD9705E, 0x8C3529);
        Block(330, 100, 78, 46, 0x3D6FB8, 0x6293D4, 0x294F87);
        Block(352, 72, 34, 28, 0xE0B23C, 0xF2CC66, 0xAE8423);
        dc.DrawRectangle(Ink(0x6E4B2E), null, new Rect(142, 88, 9, 36));
        dc.DrawEllipse(Ink(0x2F7A3B), null, new(146, 78), 23, 20);
    }
}
