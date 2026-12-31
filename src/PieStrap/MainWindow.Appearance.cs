using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PieStrap.Scenes;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Tasarım seçimi, tema dosyasını düzenleme ve dosya kaydedilince anında yenileme.</summary>
public partial class MainWindow
{
    private FileSystemWatcher? _themeWatcher;
    private DispatcherTimer? _themeReload;
    private bool _robloxRunning;
    private readonly DispatcherTimer _coverTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private void InitAppearance()
    {
        _themeReload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _themeReload.Tick += (_, _) => { _themeReload.Stop(); ApplyAppearance(); RefreshDesigns(); };
        Closed += (_, _) => { _themeReload.Stop(); _themeWatcher?.Dispose(); Wallpaper.Clear(); };
        Wallpaper.VideoFailed += problem => { App.ThemeProblems = [.. App.ThemeProblems, problem]; ShowThemeProblems(); };
        IsVisibleChanged += (_, _) => UpdateWallpaperPlayback();
        Activated += (_, _) => UpdateWallpaperPlayback();
        Deactivated += (_, _) => UpdateWallpaperPlayback();
        _coverTimer.Tick += (_, _) => UpdateWallpaperPlayback();
        Closed += (_, _) => _coverTimer.Stop();
        StateChanged += (_, _) => UpdateWallpaperPlayback();
        WallpaperWhilePlayingCheck.IsChecked = _settings.WallpaperWhilePlaying;
        WatchThemes();
        _launchFace = new LaunchFace(LaunchButton, LaunchButtonText, LaunchAccountRow);
        _launchFace.VideoFailed += problem => { App.ThemeProblems = [.. App.ThemeProblems, problem]; ShowThemeProblems(); };
        Closed += (_, _) => _launchFace.Close();
        Wallpaper.SceneAdvanced += _launchFace.Advance;
        ShowWallpaper();
        ShowThemeProblems();
    }

    private WindowFrame? _frame;

    /// <summary>Pencere görünmeden çağrılır; _loading açıktır.</summary>
    private void InitWindowFrame()
    {
        WindowFrameCheck.IsChecked = _settings.OwnWindowFrame;
        WindowRadiusSlider.Value = Math.Clamp(_settings.WindowRadius, 0, WindowFrame.MaxRadius);
        WindowButtonsBox.SelectedValue = _settings.WindowButtons == "windows" ? "windows" : "dots";
        _frame = new WindowFrame(this, WindowRoot, WindowStrip, WindowShade);
        ShowWindowFrame();
    }

    private void ShowWindowFrame()
    {
        WindowFrameOptions.IsEnabled = _settings.OwnWindowFrame;
        WindowFrameOptions.Opacity = _settings.OwnWindowFrame ? 1 : 0.5;
        WindowRadiusText.Text = _settings.WindowRadius.ToString(UiLocalization.Culture);
        _frame?.Set(_settings.OwnWindowFrame, _settings.WindowRadius, _settings.WindowButtons != "windows");
    }

    private void WindowFrame_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.OwnWindowFrame = WindowFrameCheck.IsChecked == true;
        _settings.WindowButtons = WindowButtonsBox.SelectedValue as string ?? "dots";
        ShowWindowFrame();
        QueueSettingsSave();
    }

    private void WindowRadius_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.WindowRadius = (int)Math.Round(e.NewValue);
        ShowWindowFrame();
        QueueSettingsSave();
    }

    private LaunchFace? _launchFace;
    private bool _robloxInstalled;

    private void ShowLaunchFace()
    {
        if (_launchFace is null) return;
        var design = App.Design;
        if (_launchFace.Show(design, ThemeService.UserFolder(_settings.Design)) is { } problem) App.ThemeProblems = [.. App.ThemeProblems, problem];
        LaunchOptionsButton.Height = design.LaunchHeight;
        // Dar düğme büyük köşeyle elips olur.
        LaunchOptionsButton.Resources["ButtonRadius"] = new CornerRadius(Math.Min(design.LaunchRadius ?? design.ButtonRadius, 16));
        OperationPanel.MinHeight = design.LaunchHeight; // indirme başlayınca sayfa kaymasın
        ShowLaunchText();
    }

    /// <summary>Roblox kurulu değilken düğme kurulumu başlatır; o zaman kullanıcının yazısı değil, ne olacağı yazar.</summary>
    private void ShowLaunchText() => LaunchButtonText.Text = !_robloxInstalled ? UiLocalization.Translate("Kur ve başlat")
        : App.Design.LaunchText is { Length: > 0 } own ? own : UiLocalization.Translate("Roblox'u başlat");

    private DispatcherTimer? _newYearTimer;
    private string? _launchMessage;

    private void InitNewYear()
    {
        _newYearTimer = new DispatcherTimer();
        _newYearTimer.Tick += (_, _) => RefreshNewYear();
        Closed += (_, _) => _newYearTimer.Stop();
        Activated += (_, _) => ShowLaunchAccount();
        RefreshNewYear();
        _newYearTimer.Start();
    }

    /// <summary>Başlat düğmesinin alt yazısını o güne özel değiştirir; ek yer kaplamaz.</summary>
    private void RefreshNewYear()
    {
        var message = NewYear.Message(NewYear.Now());
        _launchMessage = message;
        ShowLaunchAccount();
        // Uygulama günlerce açık kalabilir: sıradan günde dakikada bir bakmak yeter.
        _newYearTimer!.Interval = message is null ? TimeSpan.FromMinutes(1) : TimeSpan.FromSeconds(1);
    }

    private void ShowWallpaper()
    {
        if (Wallpaper.Show(App.Design, ThemeService.UserFolder(_settings.Design)) is { } problem)
            App.ThemeProblems = [.. App.ThemeProblems, problem];
        ShowLaunchFace();
        UpdateWallpaperPlayback();
    }

    /// <summary>
    /// Görünmeyen veya üstü tamamen kapalı pencerede ve, kullanıcı aksini seçmedikçe, oyun açıkken arka plan durur; oyundan FPS çalmaz. Windows'ta animasyonları kapatanlar ve
    /// ekran kartı hızlandırması olmayan bilgisayarlar sahnenin duran halini görür.
    /// </summary>
    private void UpdateWallpaperPlayback()
    {
        var wanted = IsVisible && !AppUpdateScreen.IsVisible && WindowState != WindowState.Minimized && (!_robloxRunning || _settings.WallpaperWhilePlaying) &&
            SystemParameters.ClientAreaAnimation && RenderCapability.Tier >> 16 > 0;
        // Başka pencereler yer değiştirince haber gelmez; öndeki pencere PieStrap değilken ara sıra bakılır.
        _coverTimer.IsEnabled = wanted && !IsActive && (Wallpaper.Animated || _launchFace?.Animated == true);
        var playing = wanted && !(_coverTimer.IsEnabled && WindowCover.IsCovered(new System.Windows.Interop.WindowInteropHelper(this).Handle));
        if (Wallpaper.Playing != playing) Wallpaper.Playing = playing;
        if (_previewFace is not null && _previewFace.Playing != playing) _previewFace.Playing = playing;
        if (_launchFace is null) return;
        _launchFace.FollowsScene = Wallpaper.HasScene;
        if (_launchFace.Playing != playing) _launchFace.Playing = playing;
    }

    /// <summary>Klasör henüz yoksa ilk tema oluşturulduğunda yeniden çağrılır.</summary>
    private void WatchThemes()
    {
        if (_themeWatcher is not null || !Directory.Exists(ThemeService.ThemesDir)) return;
        try
        {
            // Düzenleyiciler bir kayıtta birden çok olay üretir; son olaydan kısa süre sonra bir kez yenilenir.
            void Changed() => Dispatcher.BeginInvoke(() => { _themeReload!.Stop(); _themeReload.Start(); });
            _themeWatcher = new FileSystemWatcher(ThemeService.ThemesDir) { IncludeSubdirectories = true };
            _themeWatcher.Changed += (_, _) => Changed();
            _themeWatcher.Created += (_, _) => Changed();
            _themeWatcher.Deleted += (_, _) => Changed();
            _themeWatcher.Renamed += (_, _) => Changed();
            _themeWatcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException) { AppLog.Write("Tema klasörü izlenemiyor.", ex); }
    }

    private void RefreshDesigns()
    {
        DesignTiles.Children.Clear();
        foreach (var entry in ThemeService.List())
        {
            var selected = entry.Id == _settings.Design;
            var tile = new W.Button
            {
                Style = (Style)FindResource("TileButton"), Content = DesignPreview.Create(entry), Padding = new Thickness(6), Width = 172,
                Margin = new Thickness(0, 0, 12, 12), BorderThickness = new Thickness(selected ? 2 : 1),
            };
            tile.SetResourceReference(BorderBrushProperty, selected ? "AccentBrush" : "BorderBrushColor");
            System.Windows.Automation.AutomationProperties.SetName(tile, entry.Name);
            tile.Click += (_, _) => { if (entry.Id != _settings.Design) SelectDesign(entry.Id); };
            DesignTiles.Children.Add(tile);
        }
        var own = ThemeService.UserFile(_settings.Design) is not null;
        CustomizeDesignButton.Content = UiLocalization.TranslateKey(own && _designEditorOpen ? "Theme_CustomizeClose" : "Theme_Customize");
        EditDesignButton.Visibility = ShareDesignButton.Visibility = DeleteDesignButton.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        RemoveWallpaperButton.Visibility = own && App.Design.Image.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Tasarımın kendi rengi varken buradaki seçim bir şey değiştirmez; boşuna denenmesin.
        ThemeBox.IsEnabled = !App.Design.Colors.ContainsKey("BgBrush");
        AccentHost.IsEnabled = !App.Design.Colors.ContainsKey("AccentBrush");
        BuildAccentColors();
        ThemeBox.Opacity = ThemeBox.IsEnabled ? 1 : 0.5;
        AccentHost.Opacity = AccentHost.IsEnabled ? 1 : 0.5;
        OwnColorsText.Visibility = ThemeBox.IsEnabled && AccentHost.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
        RefreshDesignEditor();
    }

    // İlk dördü eski sürümlerdeki adlarıyla saklanır; ayar dosyası onlarda da çalışsın.
    private static readonly (string Value, string Key)[] AccentColors =
    {
        ("Mor", "UiText_748E3369A213"), ("#B983FF", "Accent_Lilac"), ("#FF6FB5", "Accent_Pink"), ("#FF5A5F", "Accent_Red"), ("Turuncu", "UiText_5A77365B2692"), ("#FFD24A", "Accent_Yellow"),
        ("#A3E048", "Accent_Lime"), ("Yeşil", "UiText_7C0BC10DD2E7"), ("#2DD4CF", "Accent_Turquoise"), ("Mavi", "UiText_BE17D3159785"), ("#5B7CFF", "Accent_Indigo"), ("#E5E7EB", "Accent_White"),
    };

    private void BuildAccentColors()
    {
        AccentHost.Children.Clear();
        var colors = new W.WrapPanel();
        var picker = new ColorPicker { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        var marks = new List<Action>();
        void Select(string value)
        {
            if (value == _settings.AccentColor) return;
            _settings.AccentColor = value;
            ApplyAppearance();
            QueueSettingsSave();
            foreach (var mark in marks) mark();
        }
        foreach (var (value, key) in AccentColors)
        {
            var swatch = LookSwatch(App.AccentHex(value));
            var name = UiLocalization.TranslateKey(key);
            swatch.ToolTip = name;
            System.Windows.Automation.AutomationProperties.SetName(swatch, name);
            swatch.Click += (_, _) => { Select(value); picker.Show(App.ParseAccent(value)); };
            marks.Add(() => MarkTile(swatch, App.ParseAccent(value) == App.ParseAccent(_settings.AccentColor)));
            colors.Children.Add(swatch);
        }
        ModButton(colors, "Look_OtherColor", () => picker.Visibility = picker.IsVisible ? Visibility.Collapsed : Visibility.Visible);
        picker.Show(App.ParseAccent(_settings.AccentColor));
        picker.Changed += color => Select($"#{color.R:X2}{color.G:X2}{color.B:X2}");
        foreach (var mark in marks) mark();
        AccentHost.Children.Add(colors);
        AccentHost.Children.Add(picker);
    }

    private void ApplyAppearance()
    {
        var before = App.Design;
        App.ApplyAppearance(_settings);
        TitleBar.RefreshAll();
        _frame?.RefreshColors();
        var now = App.Design;
        if (_navButtons.Count == 0 || (before.MenuPosition, before.MenuLabels, before.MenuFloating) !=
            (now.MenuPosition, now.MenuLabels, now.MenuFloating)) BuildMenu();
        ShowWallpaper();
        ShowThemeProblems();
    }

    private void ShowThemeProblems()
    {
        var lines = App.ThemeProblems.Take(6).Select(p =>
        {
            var text = p.Kind switch
            {
                ThemeProblemKind.Syntax => UiLocalization.TranslateKey("Theme_Syntax"),
                ThemeProblemKind.UnknownSetting => UiLocalization.FormatKey("Theme_Unknown", p.Setting),
                ThemeProblemKind.WrongValue => UiLocalization.FormatKey("Theme_WrongValue", p.Setting),
                ThemeProblemKind.OutOfRange => UiLocalization.FormatKey("Theme_Range", p.Setting, p.Detail),
                ThemeProblemKind.FontMissing => UiLocalization.FormatKey("Theme_Font", p.Detail),
                ThemeProblemKind.VideoFailed => UiLocalization.FormatKey("Theme_Video", p.Detail),
                ThemeProblemKind.ImageMissing => UiLocalization.FormatKey("Theme_Image", p.Detail),
                _ => UiLocalization.TranslateKey("Theme_Unreadable"),
            };
            return p.Line > 0 ? UiLocalization.FormatKey("Theme_Line", p.Line, text) : text;
        });
        ThemeProblemsText.Text = string.Join(Environment.NewLine, lines);
        ThemeProblemsText.Visibility = App.ThemeProblems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectDesign(string id)
    {
        _settings.Design = id;
        SaveSettingsNow();
        ApplyAppearance();
        RefreshDesigns();
    }

    private void EditDesign_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ThemeService.UserFile(_settings.Design) is not { } file) return;
            // .json dosyasına bağlı bir program olmayabilir; Not Defteri her Windows'ta vardır.
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{file}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { ShowError("Tema düzenlenemedi", "Tema açılamadı", ex); }
    }

    private async void ChooseWallpaper_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiLocalization.TranslateKey("Wallpaper_Choose"),
            Filter = $"{UiLocalization.TranslateKey("Wallpaper_Files")}|{WallpaperView.FileTypes}",
        };
        if (dialog.ShowDialog(this) == true) await SetWallpaperAsync(dialog.FileName);
    }

    private void WallpaperWhilePlaying_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.WallpaperWhilePlaying = WallpaperWhilePlayingCheck.IsChecked == true;
        SaveSettingsNow();
        UpdateWallpaperPlayback();
    }

    private async void RemoveWallpaper_Click(object sender, RoutedEventArgs e) => await SetWallpaperAsync(null);

    /// <summary>Hazır tasarım seçiliyse önce kullanıcının kendi kopyası açılır; hazır olanlar değişmez.</summary>
    private async Task SetWallpaperAsync(string? file)
    {
        ChooseWallpaperButton.IsEnabled = RemoveWallpaperButton.IsEnabled = false;
        try
        {
            var id = _settings.Design;
            if (ThemeService.UserFile(id) is null)
            {
                id = ThemeService.Copy(id);
                WatchThemes();
            }
            await Task.Run(() => ThemeService.SetWallpaper(id, file)); // video büyük olabilir
            SelectDesign(id);
        }
        catch (Exception ex) { ShowError("Arka plan değiştirilemedi", "Tema açılamadı", ex); }
        finally { ChooseWallpaperButton.IsEnabled = RemoveWallpaperButton.IsEnabled = true; }
    }

    private void OpenThemesFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(ThemeService.ThemesDir);
            WatchThemes();
            OpenFolder(ThemeService.ThemesDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError("Tema klasörü açılamadı", "Tema açılamadı", ex); }
    }
}
