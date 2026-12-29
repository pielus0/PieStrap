using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PieStrap.Models;
using PieStrap.Services;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Başlat düğmesinin yanındaki menü: son oynanan oyunlar ve Roblox Studio.</summary>
public partial class MainWindow
{
    private const int LaunchMenuGames = 3;
    private DateTime _launchMenuClosedAt;
    private bool _launchMenuWasOpen;

    private void InitLaunchMenu()
    {
        LaunchOptionsPopup.Closed += (_, _) => { _launchMenuClosedAt = DateTime.UtcNow; TurnLaunchArrow(0); };
        // Menü açıkken düğmeye basınca önce menü kapanır; aynı tıklama onu yeniden açmasın.
        LaunchOptionsButton.PreviewMouseLeftButtonDown += (_, _) =>
            _launchMenuWasOpen = LaunchOptionsPopup.IsOpen || DateTime.UtcNow - _launchMenuClosedAt < TimeSpan.FromMilliseconds(100);
        LaunchMenuCard.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            LaunchOptionsPopup.IsOpen = false;
            LaunchOptionsButton.Focus();
            e.Handled = true;
        };
    }

    private void LaunchOptions_Click(object sender, RoutedEventArgs e)
    {
        var wasOpen = _launchMenuWasOpen;
        _launchMenuWasOpen = false;
        if (wasOpen) { LaunchOptionsPopup.IsOpen = false; return; }
        BuildLaunchMenu();
        LaunchOptionsPopup.IsOpen = true;
        TurnLaunchArrow(180);
        if (SystemParameters.ClientAreaAnimation) AnimateLaunchMenu();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => LaunchMenuItems.Children.OfType<W.Button>().FirstOrDefault()?.Focus());
    }

    private void BuildLaunchMenu()
    {
        LaunchMenuItems.Children.Clear();
        var games = new[] { FavoriteGamesList.ItemsSource, RecentGamesList.ItemsSource }.OfType<IEnumerable<RecentGameItem>>()
            .SelectMany(g => g).Where(g => g.PlayedAt is not null).OrderByDescending(g => g.PlayedAt).Take(LaunchMenuGames).ToList();
        if (games.Count > 0)
        {
            LaunchMenuItems.Children.Add(MenuHeading("LaunchMenu_Recent"));
            foreach (var game in games)
            {
                var played = new RecentGameItem(game.PlaceId, game.PlayedAt).RelativeTime; // "Sabitlendi" ön eki olmadan
                var row = MenuRow(GameTile(game), game.Title, played, "\uE768");
                row.Tag = game.PlaceId;
                row.Click += (s, e) => { LaunchOptionsPopup.IsOpen = false; JoinPlace_Click(s, e); };
                LaunchMenuItems.Children.Add(row);
            }
            var line = new W.Border { Height = 1, Margin = new Thickness(10, 8, 10, 8) };
            line.SetResourceReference(BackgroundProperty, "BorderBrushColor");
            LaunchMenuItems.Children.Add(line);
        }

        var installed = FindRobloxStudioExecutable() is not null;
        LaunchMenuItems.Children.Add(MenuHeading("LaunchMenu_Create"));
        var studio = MenuRow(IconTile("\uE70F"), UiLocalization.TranslateKey(installed ? "LaunchMenu_Studio" : "LaunchMenu_StudioGet"),
            UiLocalization.TranslateKey(installed ? "LaunchMenu_StudioHint" : "LaunchMenu_StudioGetHint"), installed ? "\uE768" : "\uE896");
        studio.Click += installed ? LaunchStudio_Click : DownloadStudio_Click;
        LaunchMenuItems.Children.Add(studio);
        if (!installed) return;
        var update = MenuRow(IconTile("\uE896"), UiLocalization.TranslateKey("LaunchMenu_StudioUpdate"), UiLocalization.TranslateKey("LaunchMenu_StudioUpdateHint"), "\uE896");
        update.Click += DownloadStudio_Click;
        LaunchMenuItems.Children.Add(update);
    }

    private static W.TextBlock MenuHeading(string key)
    {
        var text = new W.TextBlock { Text = UiLocalization.TranslateKey(key), FontSize = 11.5, Margin = new Thickness(10, 4, 10, 5) };
        text.SetResourceReference(ForegroundProperty, "TextMuted");
        return text;
    }

    /// <param name="action">Üzerine gelince veya klavyeyle seçilince sağda beliren simge.</param>
    private W.Button MenuRow(UIElement tile, string title, string hint, string action)
    {
        var name = new W.TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var detail = new W.TextBlock { Text = hint, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        detail.SetResourceReference(ForegroundProperty, "TextMuted");
        var glyph = MenuGlyph(action, 14);
        glyph.Margin = new Thickness(10, 0, 4, 0);
        glyph.Opacity = 0;
        W.DockPanel.SetDock(glyph, W.Dock.Right);
        W.DockPanel.SetDock(tile, W.Dock.Left);
        var row = new W.Button
        {
            Style = (Style)FindResource("LinkButton"), Padding = new Thickness(8), Margin = new Thickness(0, 1, 0, 1), FocusVisualStyle = null,
            Content = new W.DockPanel { Children = { tile, glyph, new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { name, detail } } } },
        };
        System.Windows.Automation.AutomationProperties.SetName(row, title);
        void Mark()
        {
            var active = row.IsMouseOver || row.IsKeyboardFocused;
            glyph.BeginAnimation(OpacityProperty, new DoubleAnimation(active ? 1 : 0, TimeSpan.FromMilliseconds(120)));
            if (row.IsKeyboardFocused) row.SetResourceReference(BackgroundProperty, "ButtonBrush"); else row.ClearValue(BackgroundProperty);
        }
        row.MouseEnter += (_, _) => Mark();
        row.MouseLeave += (_, _) => Mark();
        row.IsKeyboardFocusedChanged += (_, _) => Mark();
        return row;
    }

    private static W.TextBlock MenuGlyph(string glyph, double size)
    {
        var text = new W.TextBlock
        {
            Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, FontWeight = FontWeights.Normal,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        text.SetResourceReference(ForegroundProperty, "AccentBrush");
        return text;
    }

    private static W.Border MenuTile() =>
        new() { Width = 42, Height = 42, CornerRadius = new CornerRadius(Math.Min(App.Design.ButtonRadius, 12)), VerticalAlignment = VerticalAlignment.Center };

    private static W.Border IconTile(string glyph)
    {
        var tile = MenuTile();
        tile.SetResourceReference(BackgroundProperty, "TagBrush");
        tile.Child = MenuGlyph(glyph, 18);
        return tile;
    }

    private static W.Border GameTile(RecentGameItem game)
    {
        var tile = MenuTile();
        if (game.Icon is not null)
        {
            tile.Background = new ImageBrush(game.Icon) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(tile, BitmapScalingMode.HighQuality);
            return tile;
        }
        tile.SetResourceReference(BackgroundProperty, "TagBrush");
        tile.Child = new W.TextBlock { Text = game.Initial, FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        return tile;
    }

    private void TurnLaunchArrow(double angle)
    {
        var length = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 220 : 0);
        LaunchArrowTurn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(angle, length) { EasingFunction = new CubicEase() });
    }

    /// <summary>Kart düğmeden aşağı açılır, satırlar sırayla yerine oturur.</summary>
    private void AnimateLaunchMenu()
    {
        var ease = new CubicEase();
        static Duration Ms(double value) => new(TimeSpan.FromMilliseconds(value));
        LaunchMenuCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(140)));
        LaunchMenuScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, Ms(200)) { EasingFunction = ease });
        LaunchMenuScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, Ms(200)) { EasingFunction = ease });
        for (var i = 0; i < LaunchMenuItems.Children.Count; i++)
        {
            var item = LaunchMenuItems.Children[i];
            var move = new TranslateTransform(0, -8);
            var delay = TimeSpan.FromMilliseconds(40 + i * 28);
            item.RenderTransform = move;
            item.Opacity = 0;
            item.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(180)) { BeginTime = delay });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8, 0, Ms(220)) { BeginTime = delay, EasingFunction = ease });
        }
    }
}
