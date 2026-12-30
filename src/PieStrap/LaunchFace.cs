using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PieStrap.Scenes;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>
/// Başlat düğmesinin tasarımdan gelen görünümü: resmi, hareketi, boyu, köşesi ve yazısının büyüklüğü.
/// Ana sayfadaki düğme ile düzenleyicideki önizleme aynı sınıfı kullanır.
/// </summary>
internal sealed class LaunchFace
{
    private readonly W.Button _button;
    private readonly W.TextBlock _title;
    private readonly FrameworkElement _account;
    private readonly W.Grid _inside;
    private readonly WallpaperView _picture = new();
    private readonly W.Border _shade = new() { IsHitTestVisible = false };
    private readonly ButtonEffect _effect = new();
    private readonly PuzzleEdge _edge;
    private ThemeDesign _design = new();
    private bool _playing;

    /// <param name="button">Bir Grid'in içinde durmalıdır; içeriği yazılarıdır.</param>
    /// <param name="account">Yazının altındaki hesap satırı.</param>
    public LaunchFace(W.Button button, W.TextBlock title, FrameworkElement account)
    {
        (_button, _title, _account) = (button, title, account);
        var texts = (UIElement)button.Content;
        button.Content = null;
        _inside = new W.Grid { Children = { _picture, _shade, _effect, texts } };
        button.Content = _inside;
        button.Padding = new Thickness(0);
        _shade.SetResourceReference(W.Border.BackgroundProperty, "LaunchBrush");
        _effect.SetResourceReference(ButtonEffect.TintProperty, "LaunchTextBrush");
        _inside.SizeChanged += (_, _) => Clip();

        // Yapboz düğmeyi kestiği için üstünde, onunla aynı yerde durur.
        _edge = new PuzzleEdge(button) { Margin = button.Margin };
        _edge.SetBinding(FrameworkElement.HeightProperty, new System.Windows.Data.Binding("Height") { Source = button });
        _edge.SetResourceReference(PuzzleEdge.SeamProperty, "LaunchTextBrush");
        W.Grid.SetColumn(_edge, W.Grid.GetColumn(button));
        W.Panel.SetZIndex(_edge, 1);
        ((W.Grid)button.Parent).Children.Add(_edge);
        button.SizeChanged += (_, _) => PaintEdge();
        button.IsVisibleChanged += (_, _) => { ShowEdge(); _picture.Playing = _playing && _button.IsVisible; };
        _picture.VideoFailed += p => VideoFailed?.Invoke(p with { Setting = "launch.image" });
    }

    public event Action<ThemeProblem>? VideoFailed;

    public bool Animated => _design.LaunchEffect != ButtonEffect.None || _picture.Animated;

    public bool FollowsScene { set => _edge.FollowsScene = _effect.FollowsScene = value; }

    public bool Playing
    {
        get => _playing;
        set
        {
            _playing = _edge.Playing = _effect.Playing = value;
            _picture.Playing = value && _button.IsVisible;
        }
    }

    public void Advance(double seconds)
    {
        _edge.Advance(seconds);
        _effect.Advance(seconds);
    }

    public ThemeProblem? Show(ThemeDesign design, string? folder)
    {
        _design = design;
        var radius = design.LaunchRadius ?? design.ButtonRadius;
        _button.Resources["ButtonRadius"] = new CornerRadius(radius);
        _button.Height = design.LaunchHeight;
        _inside.Height = Math.Max(0, design.LaunchHeight - design.ButtonBorder * 2);
        _title.FontSize = design.LaunchTextSize;
        _account.Visibility = design.LaunchAccount ? Visibility.Visible : Visibility.Collapsed;
        var problem = _picture.Show(new ThemeDesign { Image = design.LaunchImage }, folder);
        _shade.Opacity = design.LaunchDim;
        _shade.Visibility = design.LaunchImage.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _effect.Speed = _edge.Speed = design.LaunchSpeed;
        _effect.Strength = _edge.Strength = design.LaunchStrength;
        _effect.Use(design.LaunchEffect, radius);
        Clip();
        PaintEdge();
        ShowEdge();
        return problem is null ? null : problem with { Setting = "launch.image", Detail = design.LaunchImage };
    }

    public void Close()
    {
        Playing = false;
        _picture.Clear();
    }

    private void ShowEdge()
    {
        // Sayfa değişince düğme de görünmez olur; o zaman yalnızca hareket durur.
        var shown = _design.LaunchEffect == ButtonEffect.Puzzle && _button.Visibility == Visibility.Visible;
        if (_edge.Shown != shown) _edge.Shown = shown;
    }

    private void Clip()
    {
        var radius = Math.Max(0, (_design.LaunchRadius ?? _design.ButtonRadius) - _design.ButtonBorder);
        _inside.Clip = new RectangleGeometry(new Rect(0, 0, _inside.ActualWidth, _inside.ActualHeight), radius, radius);
    }

    /// <summary>Kopan parçalar düğmedeki resmin kendi yerlerine düşen bölümünü taşır. Video parçalara bölünemez, onda düğmenin rengi kullanılır.</summary>
    private void PaintEdge()
    {
        double width = _button.ActualWidth, height = _button.ActualHeight;
        if (_picture.StillImage is not { } source || width < 1 || height < 1)
        {
            _edge.SetResourceReference(PuzzleEdge.FillProperty, "LaunchBrush");
            return;
        }
        if (_design.LaunchEffect != ButtonEffect.Puzzle) return;
        var scale = Math.Max(width / source.Width, height / source.Height);
        var all = new Rect(0, 0, width, height);
        var drawing = new DrawingGroup { ClipGeometry = new RectangleGeometry(all) };
        drawing.Children.Add(new ImageDrawing(source, new Rect((width - source.Width * scale) / 2, (height - source.Height * scale) / 2, source.Width * scale, source.Height * scale)));
        var shade = ((SolidColorBrush)_button.FindResource("LaunchBrush")).Color;
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(shade) { Opacity = _design.LaunchDim }, null, new RectangleGeometry(all)));
        _edge.Fill = new DrawingBrush(drawing) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, ViewportUnits = BrushMappingMode.Absolute, Viewport = all, Stretch = Stretch.Fill };
    }
}
