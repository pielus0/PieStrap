using System.Windows;
using System.Windows.Media.Imaging;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Ülke bayrağı; Windows bayrak emojisi göstermediği için resim kullanılır.</summary>
internal static class CountryFlag
{
    private static readonly Dictionary<string, BitmapImage> Loaded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Ülke bilinmiyorsa veya bayrak indirilemezse dünya simgesi görünür.</summary>
    public static FrameworkElement Create(string? country)
    {
        var globe = new W.TextBlock { Text = "🌐", FontSize = 24, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        globe.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
        var host = new W.Grid { Width = 40, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center, Children = { globe } };
        if (country is not { Length: 2 } || !country.All(char.IsAsciiLetter)) return host;

        if (!Loaded.TryGetValue(country, out var source))
        {
            source = new BitmapImage(new Uri($"https://flagcdn.com/w80/{country.ToLowerInvariant()}.png"));
            Loaded[country] = source;
            source.DownloadFailed += (_, _) => Loaded.Remove(country); // sonraki açılışta yeniden denensin
        }
        var flag = new W.Image { Source = source, Width = 40 };
        host.Children.Add(flag);
        globe.Visibility = Visibility.Collapsed;
        if (source.IsDownloading)
            source.DownloadFailed += (_, _) => { flag.Visibility = Visibility.Collapsed; globe.Visibility = Visibility.Visible; };
        return host;
    }
}
