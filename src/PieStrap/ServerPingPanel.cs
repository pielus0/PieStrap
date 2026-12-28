using System.Windows;
using System.Windows.Media.Imaging;
using PieStrap.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Oyun penceresindeki "Hangi ülke sana daha yakın?" bölümü.</summary>
public static class ServerPingPanel
{
    public static FrameworkElement Create(
        IReadOnlyList<CountryPing> results, bool lookupEnabled, bool measuring, string? suggestedRegion,
        Action enableLookup, Action<string> preferRegion)
    {
        var panel = new W.StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        panel.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey("ServerPing_Title"), 20, null, true));
        panel.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey(
            !lookupEnabled ? "ServerPing_NeedsLookup" : results.Count > 0 ? "ServerPing_Hint"
            : measuring ? "ServerPing_Empty" : "ServerPing_NeedsMeasuring")));
        if (!lookupEnabled) panel.Children.Add(ActionButton(UiLocalization.TranslateKey("Servers_ShowCountries"), enableLookup));

        if (suggestedRegion is not null)
        {
            var name = UiLocalization.TranslateKey(suggestedRegion switch
            {
                "europe" => "Servers_RegionEurope", "asia" => "Servers_RegionAsia", _ => "Servers_RegionAmerica",
            });
            panel.Children.Add(ActionButton(UiLocalization.FormatKey("ServerPing_Prefer", name), () => preferRegion(suggestedRegion)));
        }

        foreach (var result in results)
        {
            var row = new W.DockPanel();
            var flag = new W.Image
            {
                Source = new BitmapImage(new Uri($"https://flagcdn.com/w80/{result.Country.ToLowerInvariant()}.png")),
                Width = 40, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            W.DockPanel.SetDock(flag, W.Dock.Left);
            row.Children.Add(flag);

            var info = new W.StackPanel();
            var title = ServerRegionService.GetCountryName(result.Country) ?? result.Country;
            if (result.IsBest) title += "   •   " + UiLocalization.TranslateKey("ServerPing_Best");
            info.Children.Add(ProfileFpsPanel.Text(title, 14, result.IsBest ? "AccentBrush" : null, true));
            var detail = UiLocalization.FormatKey("ServerPing_Result", Math.Round(result.Ms), result.Servers);
            if (result.Unstable) detail += "  •  " + UiLocalization.TranslateKey("ServerPing_Unstable");
            info.Children.Add(ProfileFpsPanel.Text(detail));
            if (result.IsLive)
                info.Children.Add(ProfileFpsPanel.Text("●  " + UiLocalization.TranslateKey("ProfileFps_Live"), 12, "AccentBrush", true));
            row.Children.Add(info);
            panel.Children.Add(ProfileFpsPanel.Card(row, result.IsBest));
        }
        return panel;
    }

    private static W.Button ActionButton(string text, Action click)
    {
        var button = new W.Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        button.Click += (_, _) => click();
        return button;
    }
}
