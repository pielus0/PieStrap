using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PieStrap.Services;

namespace PieStrap;

public partial class MusicToastWindow : Window
{
    private readonly DispatcherTimer _dismissTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly Action? _onClick;

    public MusicToastWindow(NowPlayingTrackInfo track)
    {
        var settings = new PieStrap.Models.AppSettings();
        try { settings = new SettingsService().Load(); } catch (Exception ex) { AppLog.Write("Müzik bildirimi ayarları yüklenemedi.", ex); }
        UiLocalization.SetLanguage(settings.Language);
        InitializeComponent();

        HeaderText.Text = $"{track.SourceApp.ToUpperInvariant()} · {UiLocalization.Translate("ŞİMDİ ÇALIYOR")}";
        TitleText.Text = track.Title;
        ArtistText.Text = string.IsNullOrWhiteSpace(track.Artist) ? track.SourceApp : track.Artist;
        // Kapak resmi yoksa yerinde uygulamanın logosu durur; varsa logo başlığın yanına geçer.
        AppIcon.App = HeaderIcon.App = track.SourceApp;
        AppIcon.Visibility = Visibility.Visible;
        ArtworkPlaceholder.Visibility = Visibility.Collapsed;
        SetArtwork(track.Artwork);
        StartAutoDismiss();
    }

    /// <summary>Aynı görünümde genel amaçlı bildirim.</summary>
    public MusicToastWindow(string header, string title, string detail, Action? onClick = null)
    {
        _onClick = onClick;
        if (onClick is not null) _dismissTimer.Interval = TimeSpan.FromSeconds(12);
        InitializeComponent();
        HeaderText.Text = header;
        TitleText.Text = title;
        ArtistText.Text = detail;
        ArtworkPlaceholder.Text = "⇄";
        StartAutoDismiss();
    }

    private void StartAutoDismiss()
    {
        _dismissTimer.Tick += (_, _) => Close();
        Loaded += (_, _) =>
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Right - ActualWidth - 18;
            Top = workArea.Bottom - ActualHeight - 18;
            _dismissTimer.Start();
        };
        Closed += (_, _) => _dismissTimer.Stop();
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        Close();
        _onClick?.Invoke();
    }

    private void SetArtwork(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 }) return;

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 128;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            ArtworkImage.Source = bitmap;
            ArtworkImage.Visibility = Visibility.Visible;
            AppIcon.Visibility = Visibility.Collapsed;
            HeaderIcon.Visibility = Visibility.Visible;
        }
        catch
        {
            // Keep the app logo when artwork is not a supported image.
        }
    }
}
