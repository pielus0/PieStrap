using System.Windows;
using PieStrap.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Oyun penceresindeki "Hangi profil daha hızlı?" bölümü.</summary>
public static class ProfileFpsPanel
{
    public static FrameworkElement Create(
        IReadOnlyList<ProfileFpsResult> results, bool measuring, Action enableMeasuring, Action<string> useProfile,
        Action applyNow)
    {
        var panel = new W.StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        panel.Children.Add(Text(UiLocalization.TranslateKey("ProfileFps_Title"), 20, null, true));
        panel.Children.Add(Text(UiLocalization.TranslateKey(
            !measuring ? "ProfileFps_Off" : results.Count < 2 ? "ProfileFps_OneProfile" : "ProfileFps_Hint")));
        if (!measuring)
        {
            var enable = new W.Button
            {
                Content = UiLocalization.TranslateKey("ProfileFps_Enable"),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
            };
            enable.Click += (_, _) => enableMeasuring();
            panel.Children.Add(enable);
        }

        var playing = results.Any(r => r.IsLive);
        var top = results.Max(r => r.AverageFps) ?? 0;
        foreach (var result in results)
        {
            var grid = new W.Grid();
            grid.ColumnDefinitions.Add(new W.ColumnDefinition());
            grid.ColumnDefinitions.Add(new W.ColumnDefinition { Width = new GridLength(150) });

            var info = new W.StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            var name = string.Join(" = ", result.Names.Select(UiLocalization.ProfileName));
            if (result.IsBest) name += "   •   " + UiLocalization.TranslateKey("ProfileFps_Best");
            info.Children.Add(Text(name, 14, result.IsBest ? "AccentBrush" : null, true));
            info.Children.Add(Text(result.AverageFps is double fps
                ? UiLocalization.FormatKey("ProfileFps_Result", Math.Round(fps), result.Sessions,
                    SessionTrackerService.FormatDurationShort(result.MeasuredSeconds))
                : UiLocalization.FormatKey("ProfileFps_NotEnough", result.MeasuredSeconds / 60,
                    ProfileFpsService.MinimumSeconds / 60)));
            if (result.IsLive) info.Children.Add(Text("●  " + UiLocalization.TranslateKey("ProfileFps_Live"), 12, "AccentBrush", true));
            if (result.AverageFps is double value && top > 0)
            {
                var bar = new W.ProgressBar { Maximum = top, Value = value, Height = 6, Margin = new Thickness(0, 6, 0, 0), Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0) };
                bar.SetResourceReference(W.Control.ForegroundProperty, result.IsBest ? "AccentBrush" : "TextMuted");
                info.Children.Add(bar);
            }
            grid.Children.Add(info);

            FrameworkElement action;
            if (result.IsCurrent && playing && !result.IsLive)
            {
                info.Children.Add(Text(UiLocalization.TranslateKey("ProfileFps_NotApplied"), 12, "AccentBrush", true));
                var apply = new W.Button { Content = UiLocalization.TranslateKey("ProfileFps_ApplyNow") };
                apply.Click += (_, _) => applyNow();
                action = apply;
            }
            else if (result.IsCurrent) action = Text(UiLocalization.TranslateKey("ProfileFps_InUse"));
            else
            {
                var use = new W.Button { Content = UiLocalization.TranslateKey("ProfileFps_Use") };
                use.Click += (_, _) => useProfile(result.Names[0]);
                action = use;
            }
            action.VerticalAlignment = VerticalAlignment.Center;
            action.HorizontalAlignment = HorizontalAlignment.Right;
            W.Grid.SetColumn(action, 1);
            grid.Children.Add(action);

            panel.Children.Add(Card(grid, result.IsBest));
        }
        return panel;
    }

    internal static W.Border Card(UIElement child, bool highlighted)
    {
        var card = new W.Border
        {
            Child = child, Padding = new Thickness(16, 12, 12, 12), Margin = new Thickness(0, 10, 0, 0),
        };
        card.SetResourceReference(W.Border.CornerRadiusProperty, "CardRadius");
        card.SetResourceReference(W.Border.BorderThicknessProperty, "CardBorder");
        card.SetResourceReference(W.Border.BackgroundProperty, "CardBrush");
        card.SetResourceReference(W.Border.BorderBrushProperty, highlighted ? "AccentBrush" : "BorderBrushColor");
        return card;
    }

    internal static W.TextBlock Text(string text, double size = 12, string? brush = "TextMuted", bool bold = false)
    {
        var block = new W.TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
        if (bold) block.FontWeight = FontWeights.SemiBold;
        if (brush is not null) block.SetResourceReference(W.TextBlock.ForegroundProperty, brush);
        return block;
    }
}
