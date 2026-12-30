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
        var name = new W.DockPanel { Margin = new Thickness(4, 7, 4, 3) };
        if (design is not null)
        {
            var logo = new W.Image { Source = Logo.Image(design.LogoName, ((SolidColorBrush)Color(design, "AccentBrush")).Color), Width = 18, Height = 18, Margin = new Thickness(0, 0, 6, 0) };
            W.DockPanel.SetDock(logo, W.Dock.Left);
            name.Children.Add(logo);
        }
        name.Children.Add(new W.TextBlock { Text = entry.Name, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(name);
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
        var play = Box(design, design.Colors.ContainsKey("LaunchBrush") ? "LaunchBrush" : "AccentBrush", 1, (design.LaunchRadius ?? design.ButtonRadius) * 0.4);
        if (LaunchPicture(design, folder) is { } picture) play.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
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
            return SmallPicture(Path.Combine(folder, design.Image)) is { } picture ? new W.Image { Source = picture, Stretch = Stretch.UniformToFill } : null;
        }
        if (design.Scene.Length == 0) return null;
        var image = new W.Image();
        _ = ShowSceneAsync(image, design.Scene);
        return image;
    }

    private static BitmapSource? LaunchPicture(ThemeDesign design, string? folder) =>
        folder is null || design.LaunchImage.Length == 0 || WallpaperView.IsVideo(design.LaunchImage) ? null : SmallPicture(Path.Combine(folder, design.LaunchImage));

    private static BitmapSource? SmallPicture(string path)
    {
        try { return WallpaperView.LoadPicture(path, 320); }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException
                                       or FormatException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private static readonly Dictionary<string, Task<BitmapSource>> Pictures = new();

    private static async Task ShowSceneAsync(W.Image image, string name)
    {
        try { image.Source = await ScenePicture(name); }
        catch (Exception ex) { AppLog.Write("Tasarım önizlemesi çizilemedi.", ex); } // zemin rengi görünür
    }

    /// <summary>Sahnenin küçük resmi bir kez, ayrı bir iş parçacığında çizilir; sayfa beklemeden açılır.</summary>
    private static Task<BitmapSource> ScenePicture(string name)
    {
        if (Pictures.TryGetValue(name, out var picture)) return picture;
        var done = new TaskCompletionSource<BitmapSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(DrawScene(name)); }
            catch (Exception ex) { done.SetException(ex); }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true, Name = "Preview", Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return Pictures[name] = done.Task;
    }

    internal static BitmapSource DrawScene(string name)
    {
        var scene = new SceneView(name);
        scene.Measure(new System.Windows.Size(Width, Height));
        scene.Arrange(new Rect(0, 0, Width, Height));
        var picture = new RenderTargetBitmap((int)Width * 2, (int)Height * 2, 192, 192, PixelFormats.Pbgra32);
        picture.Render(scene);
        picture.Freeze();
        return picture;
    }

    private static Brush Color(ThemeDesign design, string key) =>
        design.Colors.TryGetValue(key, out var color) ? new SolidColorBrush(color) : (Brush)App.BaseColors[key];

    private static W.Border Box(ThemeDesign design, string key, double opacity = 1, double radius = 0) =>
        new() { Background = Color(design, key), Opacity = opacity, CornerRadius = new CornerRadius(radius) };
}
