using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PieStrap.Services;

namespace PieStrap;

public partial class ServerLocationToastWindow : Window
{
    private readonly DispatcherTimer _dismissTimer = new() { Interval = TimeSpan.FromSeconds(7) };

    public ServerLocationToastWindow(string country, string? countryCode, string? gameTitle)
    {
        var settings = new PieStrap.Models.AppSettings();
        try { settings = new SettingsService().Load(); } catch (Exception ex) { AppLog.Write("Sunucu bildirimi ayarları yüklenemedi.", ex); }
        UiLocalization.SetLanguage(settings.Language);
        InitializeComponent();
        CountryText.Text = UiLocalization.Translate("Tahmini sunucu: ") + country;
        GameText.Text = string.IsNullOrWhiteSpace(gameTitle) ? UiLocalization.Translate("Tahmini konum · Roblox") : gameTitle;
        _dismissTimer.Tick += (_, _) => Close();
        Loaded += (_, _) =>
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Right - ActualWidth - 18;
            Top = workArea.Bottom - ActualHeight - 18;
            _dismissTimer.Start();
        };
        Loaded += async (_, _) => await LoadCountryFlagAsync(countryCode);
        Closed += (_, _) => _dismissTimer.Stop();
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => Close();

    private async Task LoadCountryFlagAsync(string? countryCode)
    {
        if (countryCode is not { Length: 2 } || !countryCode.All(char.IsAsciiLetter)) return;
        var code = countryCode.ToLowerInvariant();
        var cacheDir = Path.Combine(AppPaths.BaseDir, "cache", "flags");
        var imagePath = Path.Combine(cacheDir, code + ".png");
        try
        {
            if (!File.Exists(imagePath))
            {
                Directory.CreateDirectory(cacheDir);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var bytes = await AppHttp.Shared.GetByteArrayAsync($"https://flagcdn.com/w80/{code}.png", timeout.Token);
                var temporary = imagePath + ".tmp";
                await File.WriteAllBytesAsync(temporary, bytes, timeout.Token);
                File.Move(temporary, imagePath, overwrite: true);
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(imagePath, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            CountryFlagImage.Source = bitmap;
            CountryFlagImage.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            AppLog.Write($"Sunucu bayrağı yüklenemedi ({code}).", ex);
        }
    }
}
