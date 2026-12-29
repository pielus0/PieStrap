using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using PieStrap.Scenes;

namespace PieStrap.Setup;

/// <summary>Kurulmadan önce gezilebilen küçük PieStrap: menüsü çalışır, sayfalarında örnek veriler vardır.</summary>
internal sealed class DemoView : Grid
{
    public const double DemoWidth = 592, DemoHeight = 372;

    private static readonly (string Glyph, string En, string Tr)[] Pages =
    {
        ("\uE80F", "Home", "Ana sayfa"), ("\uE774", "Servers", "Sunucular"), ("\uE7C1", "FastFlags", "FastFlags"),
        ("\uE7F4", "Overlay", "Gösterge"), ("\uE701", "Connection", "Bağlantı"),
    };

    private readonly bool _still;
    private SetupDesign _design = null!;
    private bool _english = true;
    private SceneView? _scene;
    private Border _content = new();
    private Border? _dim;
    private PuzzleEdge? _pieces;
    private readonly List<(Button Button, TextBlock Icon, TextBlock Label)> _menu = new();

    /// <param name="still">Kutucuk resmi için: animasyonsuz.</param>
    public DemoView(bool still = false)
    {
        _still = still;
        Width = DemoWidth;
        Height = DemoHeight;
        Clip = new RectangleGeometry(new Rect(0, 0, DemoWidth, DemoHeight), 10, 10);
    }

    public static int PageCount => Pages.Length;
    public int Page { get; private set; }
    /// <summary>Sahnenin bulunduğu an; pencereyi kaplayan arka plan aynı yerden devam eder.</summary>
    public double SceneTime { get; private set; } = 9;
    public event Action? PageChanged;
    /// <summary>Kullanıcı menüye kendisi bastı.</summary>
    public event Action? Explored;

    public string PageTitle => T(Pages[Page].En, Pages[Page].Tr);

    public string PageDescription => Page switch
    {
        0 => T("Start Roblox and jump back into your last games.", "Roblox'u başlat, son oynadığın oyunlara tek tıkla dön."),
        1 => T("See which countries give you the lowest ping.", "Hangi ülkede pingin daha düşük, gör."),
        2 => T("Make a profile for each game and compare their FPS.", "Her oyuna ayrı profil yap, FPS'lerini karşılaştır."),
        3 => T("FPS, ping and the song you're playing, on top of the game.", "FPS, ping ve çalan şarkı oyunun üstünde."),
        _ => T("Tools for when Roblox won't connect.", "Roblox bağlanmadığında kullanabileceğin araçlar."),
    };

    public void Advance(double seconds)
    {
        SceneTime += seconds;
        _scene?.Advance(seconds);
        if (Page == 0) _pieces?.Advance(seconds);
    }

    public void Show(SetupDesign design, bool english)
    {
        var old = _still || !IsLoaded ? null : Snapshot();
        if (_design?.Scene != design.Scene || _scene is null)
            _scene = design.Scene.Length > 0 ? new SceneView(design.Scene, SceneTime) : null;
        _design = design;
        _english = english;
        Build();
        if (old is null) return;
        // Eski tasarım yenisinin üstünde söner.
        var cover = new Image { Source = old, Stretch = Stretch.Fill, IsHitTestVisible = false };
        Children.Add(cover);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(320));
        fade.Completed += (_, _) => Children.Remove(cover);
        cover.BeginAnimation(OpacityProperty, fade);
    }

    public void GoTo(int page)
    {
        Page = page;
        MarkMenu();
        ShowContent();
        PageChanged?.Invoke();
    }

    public ImageSource Snapshot(double scale = 0)
    {
        if (scale <= 0) scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var bitmap = new RenderTargetBitmap((int)Math.Round(DemoWidth * scale), (int)Math.Round(DemoHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        // Görsel kendi yerinde değil, resmin sol üstünde çizilsin.
        var copy = new DrawingVisual();
        using (var dc = copy.RenderOpen())
            dc.DrawRectangle(new VisualBrush(this) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, DemoWidth, DemoHeight) }, null, new Rect(0, 0, DemoWidth, DemoHeight));
        bitmap.Render(copy);
        bitmap.Freeze();
        return bitmap;
    }

    private string T(string english, string turkish) => _english ? english : turkish;

    // ---------- Pencere ve menü ----------

    private void Build()
    {
        if (_scene?.Parent is Panel parent) parent.Children.Remove(_scene);
        Children.Clear();
        _menu.Clear();
        Background = _design.Brush("background");
        if (_scene is not null)
        {
            Children.Add(_scene);
            Children.Add(_dim = new Border { Background = _design.Brush("background"), IsHitTestVisible = false });
        }

        var root = new DockPanel();
        Children.Add(root);
        var bar = new DockPanel { Height = 26, Margin = new Thickness(11, 0, 10, 0) };
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        var signs = Icon("\uE921   \uE922   \uE8BB", 7.5, "textMuted");
        DockPanel.SetDock(signs, Dock.Right);
        bar.Children.Add(signs);
        bar.Children.Add(Text("PieStrap", 10.5));

        var side = _design.MenuPosition is "left" or "right";
        var items = new StackPanel { Orientation = side ? Orientation.Vertical : Orientation.Horizontal };
        for (var i = 0; i < Pages.Length; i++) items.Children.Add(MenuButton(i, side));
        var menu = new Border
        {
            Child = items, Padding = new Thickness(6), Background = _design.Brush("card", _design.CardOpacity),
            CornerRadius = new CornerRadius(_design.MenuFloating ? Math.Min(_design.CardRadius, 18) : 0),
            Margin = new Thickness(_design.MenuFloating ? 10 : 0),
        };
        if (side && _design.MenuLabels) menu.Width = 128;
        if (_design.MenuFloating)
        {
            if (!side) menu.HorizontalAlignment = HorizontalAlignment.Center;
            else if (!_design.MenuLabels) menu.VerticalAlignment = VerticalAlignment.Center;
        }
        DockPanel.SetDock(menu, _design.MenuPosition switch { "right" => Dock.Right, "top" => Dock.Top, "bottom" => Dock.Bottom, _ => Dock.Left });
        root.Children.Add(menu);

        _content = new Border { Padding = new Thickness(16, 8, 16, 8) };
        root.Children.Add(_content);
        MarkMenu();
        ShowContent();
    }

    private Button MenuButton(int page, bool side)
    {
        var icon = Icon(Pages[page].Glyph, 13);
        var label = Text(T(Pages[page].En, Pages[page].Tr), 11.5);
        label.Margin = new Thickness(9, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, label } };
        var button = new Button
        {
            Content = row, Style = (Style)Application.Current.Resources["BareButton"], Tag = new CornerRadius(Math.Min(_design.ButtonRadius, 12)),
            Padding = new Thickness(9, 7, 9, 7), HorizontalContentAlignment = side ? HorizontalAlignment.Left : HorizontalAlignment.Center,
            Focusable = !_still,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, label.Text);
        button.Click += (_, _) => { Explored?.Invoke(); GoTo(page); };
        _menu.Add((button, icon, label));
        return button;
    }

    private void MarkMenu()
    {
        var side = _design.MenuPosition is "left" or "right";
        for (var i = 0; i < _menu.Count; i++)
        {
            var (button, icon, label) = _menu[i];
            button.Background = i == Page ? _design.Brush("buttonHover") : Brushes.Transparent;
            icon.Foreground = _design.Brush(i == Page ? "accent" : "text");
            // Uygulamada olduğu gibi: yatay menüde yalnızca açık sayfanın adı yazar.
            label.Visibility = _design.MenuLabels && (side || i == Page) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // ---------- Sayfalar ----------

    private void ShowContent()
    {
        var page = Page switch { 0 => Home(), 1 => Servers(), 2 => Flags(), 3 => Overlay(), _ => Connection() };
        _content.Child = page;
        // Uygulamadaki gibi: ana sayfa dışında arka plan biraz daha koyulaşır.
        if (_dim is not null) _dim.Opacity = Page == 0 ? _design.Dim : _design.Dim + (1 - _design.Dim) * 0.45;
        if (_still || !IsLoaded) return;
        var move = new TranslateTransform();
        page.RenderTransform = move;
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase() });
    }

    private FrameworkElement Home()
    {
        var launch = new Border
        {
            Background = _design.Brush("accent"), CornerRadius = new CornerRadius(_design.ButtonRadius), Padding = new Thickness(18, 12, 18, 12), Margin = new Thickness(0, 0, 0, 10),
            Child = new StackPanel { Children = { Text(T("Launch Roblox", "Roblox'u başlat"), 16, "accentText", bold: true), Text(T("Roblox is up to date", "Roblox güncel"), 10.5, "accentText") } },
        };
        var games = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-4, 8, -4, 0) };
        (string Name, string Glyph, string From, string To)[] list =
        {
            (T("Racing", "Yarış"), "\uE804", "#F0694A", "#8E2F5C"), (T("Adventure", "Macera"), "\uE909", "#35B38A", "#1B5E7C"), (T("Obby", "Parkur"), "\uE7FC", "#7D6BFF", "#3A2C8F"),
        };
        foreach (var game in list)
        {
            var art = new Border
            {
                Height = 66, CornerRadius = new CornerRadius(Math.Min(_design.CardRadius, 12) * 0.7), Child = Center(Icon(game.Glyph, 24, "text")),
                Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(game.From), (Color)ColorConverter.ConvertFromString(game.To), 60),
            };
            var name = Text(game.Name, 11);
            name.Margin = new Thickness(2, 5, 0, 0);
            games.Children.Add(new StackPanel { Margin = new Thickness(4, 0, 4, 0), Children = { art, name } });
        }
        return new StackPanel { Children = { Launch(launch), Card(new StackPanel { Children = { Text(T("Continue playing", "Oynamaya devam et"), 12.5, bold: true), games } }) } };
    }

    private FrameworkElement Launch(Border button)
    {
        _pieces = null;
        if (!_design.LaunchPieces) return button;
        _pieces = new PuzzleEdge(button) { Fill = _design.Brush("accent"), Seam = _design.Brush("accentText"), Margin = button.Margin, Shown = true };
        return new Grid { Children = { button, _pieces } };
    }

    private FrameworkElement Servers()
    {
        var rows = new StackPanel { Children = { Text(T("Your ping by country", "Ülkelere göre pingin"), 12.5, bold: true) } };
        (string Name, int Ping)[] list = { (T("Germany", "Almanya"), 48), (T("Poland", "Polonya"), 57), (T("Netherlands", "Hollanda"), 63), (T("France", "Fransa"), 74), (T("United States", "ABD"), 138) };
        for (var i = 0; i < list.Length; i++) rows.Children.Add(Bar(list[i].Name, $"{list[i].Ping} ms", list[i].Ping / 145.0, i == 0, i));
        return new StackPanel { Children = { Title(T("Servers", "Sunucular")), Card(rows) } };
    }

    private FrameworkElement Flags()
    {
        var compare = new StackPanel { Children = { Text(T("Which profile is faster?", "Hangi profil daha hızlı?"), 12.5, bold: true) } };
        compare.Children.Add(Bar(T("Low graphics", "Düşük grafik"), "144 FPS", 0.96, true, 0));
        compare.Children.Add(Bar(T("Balanced", "Dengeli"), "121 FPS", 0.8, false, 1));
        compare.Children.Add(Bar(T("Best looking", "En güzel görüntü"), "92 FPS", 0.61, false, 2));
        var second = Card(Switch(T("Use its own profile for each game", "Her oyunda kendi profilini kullan"), true));
        second.Margin = new Thickness(0, 9, 0, 0);
        return new StackPanel { Children = { Title("FastFlags"), Card(compare), second } };
    }

    private FrameworkElement Overlay()
    {
        // Oyun yerine basit bir manzara; üstünde uygulamanın göstergeleri.
        var game = new Grid { Height = 176, Clip = new RectangleGeometry(new Rect(0, 0, 1000, 176)) };
        game.Children.Add(new Border { Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#5DB4F0"), (Color)ColorConverter.ConvertFromString("#CBEBFF"), 90) });
        void Block(string color, double left, double top, double width, double height) => game.Children.Add(new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), Width = width, Height = height,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(left, top, 0, 0),
        });
        Block("#4FA65B", 0, 132, 1000, 60);
        Block("#E8894A", 118, 104, 60, 28);
        Block("#D8564F", 192, 76, 60, 56);
        Block("#7D6BFF", 266, 48, 60, 84);
        Block("#F2C14E", 142, 78, 12, 26);
        var stats = Chip(new StackPanel { Orientation = Orientation.Horizontal, Children = { Text("144 FPS", 11.5, "accent", true), Text("   48 ms", 11.5) } });
        stats.HorizontalAlignment = HorizontalAlignment.Left;
        stats.VerticalAlignment = VerticalAlignment.Bottom;
        var note = Icon("\uE8D6", 13, "accent");
        note.Margin = new Thickness(0, 0, 8, 0);
        var song = Chip(new StackPanel { Orientation = Orientation.Horizontal, Children = { note, Text(T("Now playing", "Şimdi çalıyor"), 11.5) } });
        song.HorizontalAlignment = HorizontalAlignment.Right;
        song.VerticalAlignment = VerticalAlignment.Top;
        game.Children.Add(stats);
        game.Children.Add(song);
        var card = Card(game);
        card.Padding = new Thickness(6);
        return new StackPanel { Children = { Title(T("Overlay", "Gösterge")), card } };
    }

    private FrameworkElement Connection()
    {
        var panel = new StackPanel { Children = { Title(T("Connection", "Bağlantı")) } };
        foreach (var (name, about) in new[]
        {
            ("Cloudflare WARP", T("Encrypted connection, free", "Şifreli bağlantı, ücretsiz")), ("GoodbyeDPI", T("With presets for Turkey", "Türkiye için hazır ayarlarla")),
            ("SplitWire-Turkey", T("Opens its own window", "Kendi penceresinde açılır")),
        })
        {
            var start = new Border { Background = _design.Brush("button"), CornerRadius = new CornerRadius(_design.ButtonRadius * 0.7), Padding = new Thickness(12, 5, 12, 5), VerticalAlignment = VerticalAlignment.Center, Child = Text(T("Start", "Başlat"), 11) };
            DockPanel.SetDock(start, Dock.Right);
            var card = Card(new DockPanel { Children = { start, new StackPanel { Children = { Text(name, 12.5, bold: true), Text(about, 10.5, "textMuted") } } } });
            card.Margin = new Thickness(0, 0, 0, 8);
            card.Padding = new Thickness(13, 8, 13, 8);
            panel.Children.Add(card);
        }
        return panel;
    }

    // ---------- Parçalar ----------

    private FrameworkElement Bar(string name, string value, double part, bool best, int order)
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        grid.Children.Add(Text(name, 11));
        var grow = new ScaleTransform(part, 1);
        var fill = new Border { Height = 8, CornerRadius = new CornerRadius(Math.Min(4, _design.ButtonRadius)), Background = _design.Brush(best ? "accent" : "buttonBorder"), RenderTransform = grow };
        SetColumn(fill, 1);
        grid.Children.Add(fill);
        var text = Text(value, 11, best ? "accent" : "text", best);
        text.HorizontalAlignment = HorizontalAlignment.Right;
        SetColumn(text, 2);
        grid.Children.Add(text);
        if (!_still && IsLoaded)
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, part, TimeSpan.FromMilliseconds(620))
            {
                BeginTime = TimeSpan.FromMilliseconds(80 + order * 70), EasingFunction = new CubicEase(), FillBehavior = FillBehavior.HoldEnd,
            });
        return grid;
    }

    private FrameworkElement Switch(string text, bool on)
    {
        var track = new Border
        {
            Width = 30, Height = 17, CornerRadius = new CornerRadius(8.5), Background = _design.Brush(on ? "accent" : "button"),
            Child = new System.Windows.Shapes.Ellipse { Width = 11, Height = 11, Fill = _design.Brush("accentText"), Margin = new Thickness(3), HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left },
        };
        DockPanel.SetDock(track, Dock.Right);
        return new DockPanel { Children = { track, Text(text, 11.5) } };
    }

    private Border Chip(UIElement child) => new()
    {
        Child = child, Margin = new Thickness(10), Padding = new Thickness(11, 7, 11, 7), Background = _design.Brush("background", 0.88), CornerRadius = new CornerRadius(Math.Min(_design.CardRadius, 12)),
    };

    private Border Card(UIElement child) => new()
    {
        Child = child, Padding = new Thickness(14, 11, 14, 12), CornerRadius = new CornerRadius(_design.CardRadius),
        Background = _design.Brush("card", _design.CardOpacity), BorderBrush = _design.Brush("border"), BorderThickness = new Thickness(_design.CardBorder),
    };

    private TextBlock Title(string text)
    {
        var title = Text(text, 17, bold: true);
        title.Margin = new Thickness(0, 0, 0, 9);
        return title;
    }

    private TextBlock Text(string text, double size, string color = "text", bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = _design.Brush(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        FontFamily = new FontFamily(_design.Font + ", Segoe UI"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private TextBlock Icon(string glyph, double size, string color = "text") => new()
    {
        Text = glyph, FontSize = size, Foreground = _design.Brush(color), FontFamily = new FontFamily("Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center,
    };

    private static TextBlock Center(TextBlock text) { text.HorizontalAlignment = HorizontalAlignment.Center; return text; }
}
