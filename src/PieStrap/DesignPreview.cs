using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PieStrap.Scenes;
using PieStrap.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Görünüm sayfasındaki tasarım kutucuğu: arka plan, menü yeri, köşe ve renklerin küçük bir örneği.</summary>
internal static class DesignPreview
{
    private const double Width = 156, Height = 96;

    public static FrameworkElement Create(ThemeEntry entry)
    {
        var design = ThemeService.Load(entry.Id).Design;
        var panel = new W.StackPanel();
        panel.Children.Add(design is null ? Broken() : Window(design, ThemeService.UserFolder(entry.Id)));
        panel.Children.Add(new W.TextBlock
        {
            Text = entry.Name, Margin = new Thickness(4, 7, 4, 3), TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold,
        });
        return panel;
    }

    private static FrameworkElement Broken()
    {
        var text = new W.TextBlock { Text = "⚠", FontSize = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
        return new W.Grid { Width = Width, Height = Height, Children = { text } };
    }

    internal static FrameworkElement Window(ThemeDesign design, string? folder)
    {
        var root = new W.Grid { Width = Width, Height = Height, Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 6, 6) };
        root.Children.Add(Box(design, "BgBrush"));
        if (Backdrop(design, folder) is { } backdrop)
        {
            root.Children.Add(backdrop);
            root.Children.Add(Box(design, "BgBrush", design.ImageDim));
        }

        var layout = new W.DockPanel { Margin = new Thickness(design.MenuFloating ? 6 : 0) };
        root.Children.Add(layout);
        var vertical = design.MenuPosition is "left" or "right";
        var menu = Box(design, "CardBrush", design.CardOpacity, design.MenuFloating ? design.CardRadius * 0.3 : 0);
        if (vertical) menu.Width = design.MenuLabels ? 34 : 13; else menu.Height = 13;
        if (!vertical && design.MenuFloating) menu.Width = 84;
        if (vertical && design.MenuFloating && !design.MenuLabels) menu.Height = 58;
        W.DockPanel.SetDock(menu, design.MenuPosition switch { "right" => W.Dock.Right, "top" => W.Dock.Top, "bottom" => W.Dock.Bottom, _ => W.Dock.Left });
        layout.Children.Add(menu);

        var page = new W.StackPanel { Margin = new Thickness(9, 9, 9, 6) };
        layout.Children.Add(page);
        var play = Box(design, "AccentBrush", 1, design.ButtonRadius * 0.4);
        play.Height = 16;
        play.Margin = new Thickness(0, 0, 0, 5);
        page.Children.Add(play);
        for (var i = 0; i < (vertical ? 2 : 1); i++)
        {
            var card = Box(design, "CardBrush", design.CardOpacity, design.CardRadius * 0.4);
            card.Height = 18;
            card.Margin = new Thickness(0, 0, 0, 5);
            if (design.CardBorder > 0) { card.BorderThickness = new Thickness(1); card.BorderBrush = Color(design, "BorderBrushColor"); }
            card.Child = new W.Border { Height = 3, Width = 34, CornerRadius = new CornerRadius(1.5), Background = Color(design, "TextMuted"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 0) };
            page.Children.Add(card);
        }
        return root;
    }

    /// <summary>Kutucuklar hareket etmez; videonun önizlemesi yoktur, zemin rengi görünür.</summary>
    private static UIElement? Backdrop(ThemeDesign design, string? folder)
    {
        if (design.Image.Length > 0 && folder is not null)
        {
            if (WallpaperView.IsVideo(design.Image)) return null;
            try { return new W.Image { Source = WallpaperView.LoadPicture(Path.Combine(folder, design.Image), 320), Stretch = Stretch.UniformToFill }; }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException
                                           or FormatException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
        }
        return design.Scene.Length > 0 ? new W.Image { Source = ScenePicture(design.Scene) } : null;
    }

    private static readonly Dictionary<string, RenderTargetBitmap> Pictures = new();

    /// <summary>Sahnenin küçük resmi bir kez çizilir; kutucuklar gerçek boyutta sahne taşımaz.</summary>
    private static RenderTargetBitmap ScenePicture(string name)
    {
        if (Pictures.TryGetValue(name, out var picture)) return picture;
        var scene = new SceneView(name);
        scene.Measure(new System.Windows.Size(Width, Height));
        scene.Arrange(new Rect(0, 0, Width, Height));
        picture = new RenderTargetBitmap((int)Width * 2, (int)Height * 2, 192, 192, PixelFormats.Pbgra32);
        picture.Render(scene);
        picture.Freeze();
        return Pictures[name] = picture;
    }

    private static Brush Color(ThemeDesign design, string key) =>
        design.Colors.TryGetValue(key, out var color) ? new SolidColorBrush(color) : (Brush)App.BaseColors[key];

    private static W.Border Box(ThemeDesign design, string key, double opacity = 1, double radius = 0) =>
        new() { Background = Color(design, key), Opacity = opacity, CornerRadius = new CornerRadius(radius) };
}
