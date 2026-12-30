using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using PieStrap.Scenes;
using PieStrap.Services;

namespace PieStrap.Setup;

/// <summary>Tasarım seçimi, canlı önizleme ve "İyi seçim!" geçişi.</summary>
public partial class MainWindow
{
    private const double FrameSeconds = 1 / 30.0, TourSeconds = 4, TipSeconds = 4.5;

    private readonly Dictionary<string, SetupDesign> _designs = SetupDesign.Ids.ToDictionary(id => id, SetupDesign.Load);
    private readonly DemoView _demo = new();
    private readonly DispatcherTimer _frames = new(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(FrameSeconds) };
    private readonly DispatcherTimer _tour = new() { Interval = TimeSpan.FromSeconds(TourSeconds) };
    private readonly DispatcherTimer _tips = new() { Interval = TimeSpan.FromSeconds(TipSeconds) };
    private SetupDesign _design = null!;
    private SceneView? _scene;
    private int _tip;

    /// <summary>Uygulamaya yazılacak tasarım; kullanıcının kendi teması varsa o seçilene kadar null kalır.</summary>
    private string? _chosen = SetupDesign.Ids[0];

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    private void InitDesigns()
    {
        if (ReadSettings() is { } saved)
        {
            if (saved.TryGetValue("Language", out var language) && language is string code) _english = code == "en";
            if (saved.TryGetValue("Design", out var design) && design is string id) _chosen = _designs.ContainsKey(id) ? id : null;
        }

        foreach (var id in SetupDesign.Ids)
        {
            var picture = new Image { Width = 61, Height = 38.3 };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            var name = new TextBlock { Text = id, FontSize = 11, Margin = new Thickness(1, 4, 0, 1), FontFamily = new FontFamily("Segoe UI") };
            var tile = new RadioButton
            {
                Style = (Style)FindResource("DesignTile"), Tag = id, IsChecked = id == _chosen,
                Content = new StackPanel { Children = { new Border { Child = picture, Width = 61, Height = 38.3 }, name } },
            };
            System.Windows.Automation.AutomationProperties.SetName(tile, id);
            tile.Checked += (_, _) => Choose(id);
            Tiles.Children.Add(tile);
            // Pencere hemen açılsın; küçük resimler arkasından tek tek gelir.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => picture.Source = Thumbnail(_designs[id]));
        }

        DemoHost.Child = _demo;
        _demo.PageChanged += ShowDemoCaption;
        _demo.Explored += () => _tour.Stop();
        _frames.Tick += (_, _) =>
        {
            if (WindowState == WindowState.Minimized) return;
            if (Backdrop.Visibility == Visibility.Visible) _scene?.Advance(FrameSeconds);
            else _demo.Advance(FrameSeconds);
        };
        _tour.Tick += (_, _) => { if (_page == 0 && !_transitioning && !_demo.IsMouseOver && WindowState != WindowState.Minimized) _demo.GoTo((_demo.Page + 1) % DemoView.PageCount); };
        _tips.Tick += (_, _) => { _tip++; ShowTip(); };
        SourceInitialized += (_, _) => PaintTitleBar();
        Loaded += (_, _) =>
        {
            if (!SystemParameters.ClientAreaAnimation) return; // Windows'ta animasyonlar kapatılmış
            _frames.Start();
            _tour.Start();
        };
        Closed += (_, _) => { _frames.Stop(); _tour.Stop(); _tips.Stop(); };
        ShowDesign(_designs[_chosen ?? SetupDesign.Ids[0]]);
    }

    private void Choose(string id)
    {
        _chosen = id;
        ShowDesign(_designs[id]);
        UpdatePickTexts();
        UpdatePageChrome(); // düğme "Benimki kalsın" demeyi bıraksın
        _tour.Stop();
        if (SystemParameters.ClientAreaAnimation) _tour.Start(); // yeni tasarımın ilk sayfası hemen geçmesin
    }

    private void ShowDesign(SetupDesign design)
    {
        _design = design;
        design.Apply(Application.Current.Resources);
        _demo.Show(design, _english);
        PaintTitleBar();
    }

    private void UpdatePickTexts()
    {
        PickTitle.Text = T("What should PieStrap look like?", "PieStrap'in nasıl görünsün?");
        PickDescription.Text = _chosen is null
            ? T("You use a design of your own. It stays unless you pick another one here.", "Kendi tasarımını kullanıyorsun. Buradan başka birini seçmezsen aynen kalır.")
            : T("Pick a design and click around in the preview. You can change it later in Appearance.", "Bir tasarım seç, önizlemede gezin. Sonra Görünüm sayfasından değiştirebilirsin.");
        ShowDemoCaption();
    }

    private void ShowDemoCaption()
    {
        DemoPageTitle.Text = _demo.PageTitle;
        DemoPageDescription.Text = _demo.PageDescription + "\n" + T("The preview shows sample data.", "Önizlemedeki veriler örnektir.");
    }

    private static ImageSource Thumbnail(SetupDesign design)
    {
        var demo = new DemoView(still: true);
        demo.Show(design, true);
        demo.Measure(new Size(DemoView.DemoWidth, DemoView.DemoHeight));
        demo.Arrange(new Rect(0, 0, DemoView.DemoWidth, DemoView.DemoHeight));
        demo.UpdateLayout();
        return demo.Snapshot(0.6);
    }

    /// <summary>Yüklü PieStrap'in ayarları; ilk kurulumda veya okunamazsa null.</summary>
    private static Dictionary<string, object>? ReadSettings()
    {
        try
        {
            var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PieStrap", "settings.json");
            return File.Exists(path) ? new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { return null; }
    }

    // ---------- "İyi seçim!" ----------

    private string GoodChoiceText(string id) => id switch
    {
        "Classic" => T("Clean and simple.", "Sade ve net."),
        "Soft" => T("Round corners, easy on the eyes.", "Yumuşacık köşeler, göz yormaz."),
        "Terminal" => T("Straight to the point.", "Süs yok, iş var."),
        "Dock" => T("Everything within reach.", "Her şey elinin altında."),
        "Glass" => T("Sounds like a rainy night.", "Yağmurlu bir geceye yakışır."),
        "Karasu" => T("The crows are already on their way.", "Kargalar çoktan yola çıktı."),
        "Torii" => T("Enjoy the sunset.", "Gün batımının tadını çıkar."),
        "Sakura" => T("The blossoms are falling for you.", "Çiçekler senin için dökülüyor."),
        "Puzzle" => T("You just found the last piece.", "Son parçayı da buldun."),
        _ => T("Happy New Year!", "Mutlu yıllar!"),
    };

    /// <summary>Önizleme bulunduğu yerden bütün pencereye büyür, yazı görünür ve kurulum sayfasına geçilir.</summary>
    private async Task CelebrateAsync(string id)
    {
        _transitioning = true;
        UpdatePageChrome();
        NewYear.Celebrating = true;
        var from = _demo.TransformToVisual(Root).TransformBounds(new Rect(0, 0, DemoView.DemoWidth, DemoView.DemoHeight));
        var full = new Rect(0, 0, Root.ActualWidth, Root.ActualHeight);
        OpenBackdrop();
        var clip = new RectangleGeometry(from, 10, 10);
        Backdrop.Clip = clip;
        clip.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(from, full, Ms(620)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        BackdropDim.BeginAnimation(OpacityProperty, new DoubleAnimation(_design.Dim, 0.38, Ms(620)));
        Fade(Shell, 1, 0, 260);

        GoodChoiceTitle.Text = T("Good choice!", "İyi seçim!");
        GoodChoiceLine.Text = GoodChoiceText(id);
        GoodChoice.BeginAnimation(OpacityProperty, null);
        GoodChoice.Opacity = 1;
        GoodChoice.Visibility = Visibility.Visible;
        Pop();
        await Task.Delay(2100);

        Fade(GoodChoice, 1, 0, 240);
        BackdropDim.BeginAnimation(OpacityProperty, new DoubleAnimation(0.68, Ms(420)));
        Backdrop.Clip = null;
        SwapPage(1);
        await Task.Delay(180);
        Fade(Shell, 0, 1, 320);
        await Task.Delay(340);
        GoodChoice.Visibility = Visibility.Collapsed;
        NewYear.Celebrating = false;
        _transitioning = false;
        UpdatePageChrome();
        NextButton.Focus();
    }

    private void OpenBackdrop()
    {
        SceneHost.Children.Clear();
        _scene = null;
        if (_design.Scene.Length > 0) SceneHost.Children.Add(_scene = new SceneView(_design.Scene, _demo.SceneTime));
        else
        {
            // Sahnesi olmayan tasarımda vurgu renginden bir ışık.
            var glow = new RadialGradientBrush(_design.Color("accent", 0.5), _design.Color("accent", 0)) { Center = new Point(0.5, 0.42), GradientOrigin = new Point(0.5, 0.42), RadiusX = 0.75, RadiusY = 0.8 };
            SceneHost.Children.Add(new Border { Background = _design.Brush("background") });
            SceneHost.Children.Add(new Border { Background = glow });
        }
        Backdrop.Visibility = Visibility.Visible;
    }

    private void CloseBackdrop()
    {
        Backdrop.Visibility = Visibility.Collapsed;
        SceneHost.Children.Clear();
        _scene = null;
    }

    /// <summary>Onay işareti zıplayarak gelir, çizilir ve etrafa kıvılcım saçar.</summary>
    private void Pop()
    {
        var scale = new ScaleTransform(0, 0);
        Check.RenderTransform = scale;
        var grow = new DoubleAnimation(0, 1, Ms(480)) { BeginTime = TimeSpan.FromMilliseconds(260), EasingFunction = new BackEase { Amplitude = 0.55 } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        CheckMark.StrokeDashArray = new DoubleCollection { 12, 12 };
        CheckMark.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(12, 0, Ms(320)) { BeginTime = TimeSpan.FromMilliseconds(520) });

        var rise = new TranslateTransform();
        GoodChoiceTexts.RenderTransform = rise;
        GoodChoiceTexts.Opacity = 0;
        rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, Ms(420)) { BeginTime = TimeSpan.FromMilliseconds(480), EasingFunction = new CubicEase() });
        GoodChoiceTexts.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(320)) { BeginTime = TimeSpan.FromMilliseconds(480) });

        Sparks.Children.Clear();
        var random = new Random();
        for (var i = 0; i < 30; i++)
        {
            double angle = i * Math.PI / 15 + random.NextDouble() * 0.15, reach = 100 + random.NextDouble() * 130, size = 4 + random.NextDouble() * 6;
            var move = new TranslateTransform();
            var spark = new Ellipse { Width = size, Height = size, Fill = _design.Brush(i % 3 == 0 ? "text" : "accent"), RenderTransform = move, Opacity = 0, Margin = new Thickness(-size / 2, -size / 2, 0, 0) };
            Sparks.Children.Add(spark);
            var start = TimeSpan.FromMilliseconds(440);
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Math.Cos(angle) * reach, Ms(900)) { BeginTime = start, EasingFunction = new CubicEase() });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Math.Sin(angle) * reach, Ms(900)) { BeginTime = start, EasingFunction = new CubicEase() });
            spark.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, Ms(900)) { BeginTime = start });
        }
    }

    private static Duration Ms(double milliseconds) => new(TimeSpan.FromMilliseconds(milliseconds));

    private static void Fade(UIElement element, double from, double to, double milliseconds) =>
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(from, to, Ms(milliseconds)));

    // ---------- Kurulurken ipuçları ----------

    private void ShowTip()
    {
        string[] tips =
        {
            T("The overlay shows your FPS and ping while you play.", "Gösterge, oynarken FPS ve pingini gösterir."),
            T("Press Ctrl+F in PieStrap to find any setting.", "PieStrap'te Ctrl+F'ye basıp istediğin ayarı bulabilirsin."),
            T("You can use your own picture, GIF or video as the background.", "Kendi resmini, GIF'ini veya videonu arka plan yapabilirsin."),
            T("Each game can have its own FastFlag profile.", "Her oyunun kendi FastFlag profili olabilir."),
            T("PieStrap tells you when a server's ping is higher than usual.", "Bir sunucuda pingin her zamankinden yüksekse PieStrap haber verir."),
        };
        TipText.Text = tips[_tip % tips.Length];
        Fade(TipText, 0, 1, 350);
    }

    // ---------- Üst çubuk ----------

    private void PaintTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var back = _design.Color("background");
        Set(20, back.R * 0.3 + back.G * 0.59 + back.B * 0.11 < 128 ? 1 : 0); // koyu veya açık çubuk; renkler yalnızca Windows 11'de geçerli
        Set(35, Rgb("background"));
        Set(36, Rgb("text"));
        Set(34, Rgb("border"));

        void Set(int attribute, int value) => _ = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        int Rgb(string name) { var c = _design.Color(name); return c.R | (c.G << 8) | (c.B << 16); }
    }
}
