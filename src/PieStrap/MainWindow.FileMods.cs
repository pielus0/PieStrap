using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PieStrap.Services;
using FontFamily = System.Windows.Media.FontFamily;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Modlar sayfası: gökyüzü, imleç, ölüm sesi ve yazı tipi. Hepsi Roblox'un dosyalarını değiştirir, bu yüzden açılırken onay ister.</summary>
public partial class MainWindow
{
    private static readonly Dictionary<string, ImageSource> SkyThumbnails = new();

    private readonly List<Action> _fileModSync = new();
    private Windows.Media.Playback.MediaPlayer? _soundPreview;

    private void BuildFileMods()
    {
        _fileModSync.Clear();
        FileModsHost.Children.Clear();
        FileModsHost.Children.Add(BuildSkyCard());
        FileModsHost.Children.Add(BuildCursorCard());
        FileModsHost.Children.Add(BuildDeathSoundCard());
        FileModsHost.Children.Add(BuildFontCard());
        SyncFileMods();
    }

    private void SyncFileMods()
    {
        foreach (var sync in _fileModSync) sync();
    }

    /// <summary>Roblox'un kendi dosyasına dönmek dışında her seçim önce riski kabul ettirir.</summary>
    private void EditFileMod(bool modifies, Action change)
    {
        if (modifies && !AcceptModRisk()) return;
        change();
        SaveSettingsNow();
        SyncFileMods();
        SetStatusKey("Status_ModsNextLaunch");
    }

    private W.Button ModTile(W.Panel to, string name, UIElement content, Func<bool> selected, Action click, Func<bool>? shown = null)
    {
        var tile = new W.Button { Style = (Style)FindResource("TileButton"), Padding = new Thickness(8), Margin = new Thickness(0, 0, 8, 8) };
        AutomationProperties.SetName(tile, name);
        var check = new W.TextBlock { Text = "\uE73E", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        check.SetResourceReference(W.TextBlock.ForegroundProperty, "AccentTextBrush");
        var badge = new W.Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Child = check };
        badge.SetResourceReference(W.Border.BackgroundProperty, "AccentBrush");
        if (content is W.TextBlock text)
        {
            badge.Margin = new Thickness(0, 0, 8, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            tile.Content = new W.StackPanel { Orientation = W.Orientation.Horizontal, Children = { badge, text } };
        }
        else
        {
            badge.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
            badge.VerticalAlignment = VerticalAlignment.Top;
            badge.Margin = new Thickness(0, -3, -3, 0);
            tile.Content = new W.Grid { Children = { content, badge } };
        }
        tile.Click += (_, _) => click();
        to.Children.Add(tile);
        _fileModSync.Add(() =>
        {
            MarkTile(tile, selected());
            badge.Visibility = selected() ? Visibility.Visible : Visibility.Collapsed;
            tile.Visibility = shown?.Invoke() == false ? Visibility.Collapsed : Visibility.Visible;
        });
        return tile;
    }

    private static W.TextBlock ModLabel(string text) => new()
    {
        Text = text, FontSize = 12, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static UIElement Captioned(FrameworkElement picture, string caption, double width)
    {
        var label = ModLabel(caption);
        label.Margin = new Thickness(0, 6, 0, 0);
        return new W.StackPanel { Width = width, Children = { picture, label } };
    }

    /// <summary>Sıranın sonundaki, dosya seçtiren artı kutucuğu.</summary>
    private void PickTile(W.Panel to, string key, double width, double height, Action click)
    {
        var plus = new W.TextBlock { Text = "\uE710", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 18, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        plus.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
        var name = UiLocalization.TranslateKey(key);
        ModTile(to, name, Captioned(new W.Grid { Height = height, Children = { plus } }, name, width), () => false, click);
    }

    private W.Button ModButton(W.Panel to, string key, Action click)
    {
        var button = new W.Button { Content = UiLocalization.TranslateKey(key), Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => click();
        to.Children.Add(button);
        return button;
    }

    // ---------- Gökyüzü ----------

    private const int SkyWidth = 128, SkyHeight = 72;

    private UIElement BuildSkyCard()
    {
        var tiles = new W.WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        W.Border Frame(UIElement? child) => new() { Width = SkyWidth, Height = SkyHeight, CornerRadius = new CornerRadius(4), Child = child };

        var plain = Frame(null);
        plain.Background = new LinearGradientBrush(Color.FromRgb(0x4F, 0x8F, 0xD6), Color.FromRgb(0xD3, 0xE6, 0xF4), 90);
        ModTile(tiles, "Roblox", Captioned(plain, "Roblox", SkyWidth), () => string.IsNullOrEmpty(_settings.SkyDesign) || _settings.SkyDesign == SkyMaker.Own && !File.Exists(_settings.CustomSkyPath), () => EditFileMod(false, () => _settings.SkyDesign = null));

        foreach (var id in SkyMaker.Ready)
        {
            var name = UiLocalization.TranslateKey(id switch
            {
                "night" => "Sky_night", "candy" => "Sky_candy", "storm" => "Sky_storm", "space" => "Sky_space", _ => "Sky_sunset",
            });
            var frame = Frame(null);
            _ = ShowSkyAsync(frame, id, null);
            ModTile(tiles, name, Captioned(frame, name, SkyWidth), () => _settings.SkyDesign == id, () => EditFileMod(true, () =>
            {
                _settings.SkyDesign = id;
                _ = PrepareSkyAsync(id, null);
            }));
        }

        var own = Frame(null);
        string? shown = null;
        ModTile(tiles, UiLocalization.TranslateKey("Mods_Own"), Captioned(own, UiLocalization.TranslateKey("Mods_Own"), SkyWidth), () => _settings.SkyDesign == SkyMaker.Own, () => EditFileMod(true, () =>
        {
            _settings.SkyDesign = SkyMaker.Own;
            _ = PrepareSkyAsync(SkyMaker.Own, _settings.CustomSkyPath);
        }), () => File.Exists(_settings.CustomSkyPath));
        _fileModSync.Add(() =>
        {
            if (_settings.CustomSkyPath == shown || !File.Exists(_settings.CustomSkyPath)) return;
            _ = ShowSkyAsync(own, SkyMaker.Own, shown = _settings.CustomSkyPath);
        });
        PickTile(tiles, "Sky_Pick", SkyWidth, SkyHeight, async () =>
        {
            if (!AcceptModRisk()) return;
            if (PickAssetFile(UiLocalization.TranslateKey("Sky_PickTitle"), "PNG, JPEG (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg") is not { } path) return;
            // Bozuk bir resim seçilirse eski gökyüzü kalsın.
            if (!await PrepareSkyAsync(SkyMaker.Own, path)) return;
            EditFileMod(true, () => (_settings.SkyDesign, _settings.CustomSkyPath) = (SkyMaker.Own, path));
        });
        return LookCard(LookText("Sky_Title", "CardTitle"), LookText("Sky_Hint", "CardHint"), tiles);
    }

    private static async Task ShowSkyAsync(W.Border frame, string id, string? picture)
    {
        try
        {
            if (!SkyThumbnails.TryGetValue(id, out var image) || picture is not null)
                image = await Task.Run(() => SkyMaker.Thumbnail(id, picture, SkyWidth * 2, SkyHeight * 2));
            if (picture is null) SkyThumbnails[id] = image;
            frame.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        }
        catch (Exception ex) { AppLog.Write("Gökyüzü önizlemesi hazırlanamadı.", ex); }
    }

    /// <summary>Dosyalar oyunu açarken bekletmesin diye seçilir seçilmez hazırlanır.</summary>
    private async Task<bool> PrepareSkyAsync(string id, string? picture)
    {
        try
        {
            await Task.Run(() => SkyMaker.Files(id, picture, SkyMaker.CacheRoot));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("Gökyüzü hazırlanamadı.", ex);
            SetStatusKey("Status_SkyFailed");
            return false;
        }
    }

    // ---------- İmleç ----------

    private UIElement BuildCursorCard()
    {
        var tiles = new W.WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        static W.Image Picture() => new() { Width = 48, Height = 48, Stretch = Stretch.Uniform };
        bool Uses(string? id) => _settings.EnableCustomCursor && _settings.CursorDesign == id;

        ModTile(tiles, "Roblox", new W.Grid { Width = 72, Height = 70, Children = { Centered(ModLabel("Roblox")) } },
            () => !_settings.EnableCustomCursor || _settings.CursorDesign is null && !File.Exists(_settings.CustomCursorPath), () => EditFileMod(false, () => _settings.EnableCustomCursor = false));
        foreach (var id in CursorDesigns.Ids)
        {
            var name = UiLocalization.TranslateKey(id switch
            {
                "neon" => "Cursor_neon", "pixel" => "Cursor_pixel", "dot" => "Cursor_dot", "ring" => "Cursor_ring",
                "cross" => "Cursor_cross", "star" => "Cursor_star", "heart" => "Cursor_heart", _ => "Cursor_arrow",
            });
            var picture = Picture();
            ModTile(tiles, name, Captioned(picture, name, 72), () => Uses(id), () => EditFileMod(true, () => (_settings.EnableCustomCursor, _settings.CursorDesign) = (true, id)));
            string? drawn = null;
            _fileModSync.Add(() => { if (drawn != _settings.CursorColor) picture.Source = CursorDesigns.Preview(id, CursorDesigns.ParseColor(drawn = _settings.CursorColor)); });
        }

        var own = Picture();
        ModTile(tiles, UiLocalization.TranslateKey("Mods_Own"), Captioned(own, UiLocalization.TranslateKey("Mods_Own"), 72), () => Uses(null),
            () => EditFileMod(true, () => (_settings.EnableCustomCursor, _settings.CursorDesign) = (true, null)), () => File.Exists(_settings.CustomCursorPath));
        _fileModSync.Add(() => own.Source = LoadPicture(_settings.CustomCursorPath));
        PickTile(tiles, "Cursor_Pick", 72, 48, () =>
        {
            if (!AcceptModRisk() || PickAssetFile(UiLocalization.TranslateKey("Mods_PickCursor"), "PNG (*.png)|*.png") is not { } path) return;
            EditFileMod(true, () => (_settings.EnableCustomCursor, _settings.CursorDesign, _settings.CustomCursorPath) = (true, null, path));
        });

        var colors = new W.WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var picker = new ColorPicker { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6) };
        void Paint(string value)
        {
            if (value.Equals(_settings.CursorColor, StringComparison.OrdinalIgnoreCase)) return;
            _settings.CursorColor = value;
            QueueSettingsSave();
            SyncFileMods();
        }
        foreach (var value in new[] { "#FFFFFF", "#22242C", "#FF4D4D", "#FF8AC4", "#A879FF", "#33D6FF", "#3DFF6E", "#FFD84D" })
        {
            var swatch = LookSwatch(value);
            AutomationProperties.SetName(swatch, value);
            swatch.Click += (_, _) => Paint(value);
            colors.Children.Add(swatch);
            _fileModSync.Add(() => MarkTile(swatch, value.Equals(_settings.CursorColor, StringComparison.OrdinalIgnoreCase)));
        }
        ModButton(colors, "Look_OtherColor", () => picker.Visibility = picker.IsVisible ? Visibility.Collapsed : Visibility.Visible);
        picker.Changed += color => Paint($"#{color.R:X2}{color.G:X2}{color.B:X2}");
        _fileModSync.Add(() =>
        {
            var color = CursorDesigns.ParseColor(_settings.CursorColor);
            if (color != picker.Current) picker.Show(color);
            // Renk yalnızca hazır imleçleri boyar.
            var ready = _settings.EnableCustomCursor && _settings.CursorDesign is not null;
            colors.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
            if (!ready) picker.Visibility = Visibility.Collapsed;
        });
        return LookCard(LookText("Cursor_Title", "CardTitle"), LookText("Cursor_Hint", "CardHint"), tiles, colors, picker);
    }

    private static FrameworkElement Centered(FrameworkElement element)
    {
        element.VerticalAlignment = VerticalAlignment.Center;
        return element;
    }

    private static ImageSource? LoadPicture(string? path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
    }

    // ---------- Ölüm sesi ----------

    private UIElement BuildDeathSoundCard()
    {
        var tiles = new W.WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        bool Uses(string? preset) => _settings.EnableCustomDeathSound && _settings.DeathSoundPreset == preset;
        void Tile(string name, Func<bool> selected, Action change, bool modifies, Func<bool>? shown = null)
        {
            var tile = ModTile(tiles, name, ModLabel(name), selected, () => EditFileMod(modifies, change), shown);
            tile.Padding = new Thickness(14, 8, 14, 8);
        }
        Tile("Roblox", () => !_settings.EnableCustomDeathSound || _settings.DeathSoundPreset is null && !File.Exists(_settings.CustomDeathSoundPath), () => _settings.EnableCustomDeathSound = false, modifies: false);
        Tile(UiLocalization.TranslateKey("Death_Oof"), () => Uses("oof"), () => (_settings.EnableCustomDeathSound, _settings.DeathSoundPreset) = (true, "oof"), modifies: true);
        Tile(UiLocalization.TranslateKey("Death_Ouch"), () => Uses("ouch"), () => (_settings.EnableCustomDeathSound, _settings.DeathSoundPreset) = (true, "ouch"), modifies: true);
        Tile(UiLocalization.TranslateKey("Mods_Own"), () => Uses(null), () => (_settings.EnableCustomDeathSound, _settings.DeathSoundPreset) = (true, null), modifies: true, () => File.Exists(_settings.CustomDeathSoundPath));
        ModButton(tiles, "Death_Pick", () =>
        {
            if (!AcceptModRisk() || PickAssetFile(UiLocalization.TranslateKey("Mods_PickDeathSound"), "Ogg Vorbis (*.ogg)|*.ogg") is not { } path) return;
            EditFileMod(true, () => (_settings.EnableCustomDeathSound, _settings.DeathSoundPreset, _settings.CustomDeathSoundPath) = (true, null, path));
        });
        var listen = ModButton(tiles, "Death_Listen", PlayDeathSound);
        _fileModSync.Add(() => listen.Visibility = _settings.EnableCustomDeathSound ? Visibility.Visible : Visibility.Collapsed);
        return LookCard(LookText("Death_Title", "CardTitle"), LookText("Death_Hint", "CardHint"), tiles);
    }

    private void PlayDeathSound()
    {
        var file = _settings.CustomDeathSoundPath;
        if (_settings.DeathSoundPreset is { } preset)
        {
            var exe = new RobloxVersionService(AppHttp.Shared, InstallRoot).GetInstalledExecutablePath();
            if (exe is null) { SetStatusKey("Status_ModsNoInstall"); return; }
            file = ModService.OriginalDeathSound(Path.GetDirectoryName(exe)!, preset);
        }
        if (!File.Exists(file)) { SetStatusKey("Status_SoundFailed"); return; }
        try
        {
            if (_soundPreview is null)
            {
                _soundPreview = new() { Volume = 0.6 };
                _soundPreview.CommandManager.IsEnabled = false;
                _soundPreview.MediaFailed += (_, e) => Dispatcher.BeginInvoke(() =>
                {
                    AppLog.Write($"Ses çalınamadı: {e.Error} {e.ErrorMessage}");
                    SetStatusKey("Status_SoundFailed");
                });
            }
            _soundPreview.Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(file));
            _soundPreview.Play();
        }
        catch (Exception ex)
        {
            AppLog.Write("Ses çalınamadı.", ex);
            SetStatusKey("Status_SoundFailed");
        }
    }

    // ---------- Yazı tipi ----------

    private UIElement BuildFontCard()
    {
        var tiles = new W.WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var plain = ModTile(tiles, "Roblox", ModLabel("Roblox"), () => !_settings.EnableCustomFont || !File.Exists(_settings.CustomFontPath), () => EditFileMod(false, () => _settings.EnableCustomFont = false));
        var label = ModLabel("");
        label.MaxWidth = 260;
        var own = ModTile(tiles, UiLocalization.TranslateKey("Mods_Own"), label, () => _settings.EnableCustomFont, () => EditFileMod(true, () => _settings.EnableCustomFont = true), () => File.Exists(_settings.CustomFontPath));
        plain.Padding = own.Padding = new Thickness(14, 8, 14, 8);
        _fileModSync.Add(() => label.Text = Path.GetFileName(_settings.CustomFontPath) ?? "");
        ModButton(tiles, "Font_Pick", () =>
        {
            if (!AcceptModRisk() || PickAssetFile(UiLocalization.TranslateKey("Mods_PickFont"), "Font (*.ttf;*.otf)|*.ttf;*.otf") is not { } path) return;
            EditFileMod(true, () => (_settings.EnableCustomFont, _settings.CustomFontPath) = (true, path));
        });
        return LookCard(LookText("Font_Title", "CardTitle"), tiles);
    }
}
