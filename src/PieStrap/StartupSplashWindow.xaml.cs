using System.Windows;
using System.Windows.Media.Animation;
using PieStrap.Services;

namespace PieStrap;

public partial class StartupSplashWindow : Window
{
    private bool _started;

    private readonly bool _updating;

    /// <param name="updating">Tek dosyalık sürüm yenilenirken ekranda kalır, ana pencereyi açmaz.</param>
    public StartupSplashWindow(bool updating = false)
    {
        InitializeComponent();
        _updating = ShowInTaskbar = updating;
        if (updating)
        {
            UpdateText.Text = UiLocalization.TranslateKey("AppUpdate_Opening");
            UpdateText.Visibility = Visibility.Visible;
        }
        Loaded += async (_, _) => await PlayIntroAsync();
    }

    private async Task PlayIntroAsync()
    {
        if (_started) return;
        _started = true;

        try
        {
            LogoMark.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            LogoScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.78, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            LogoScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.78, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

            await Task.Delay(230);
            LogoTranslate.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                new DoubleAnimation(0, -150, TimeSpan.FromMilliseconds(460)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
            TitlePanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(360))
            {
                BeginTime = TimeSpan.FromMilliseconds(110),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            TitleTranslate.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(360))
                {
                    BeginTime = TimeSpan.FromMilliseconds(110),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });

            if (_updating) return;
            await Task.Delay(620);
            var mainWindow = new MainWindow();
            Application.Current.MainWindow = mainWindow;
            mainWindow.Show();

            BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(150)));
            await Task.Delay(160);
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Write("Açılış animasyonu tamamlanamadı.", ex);
            if (_updating) return;
            var mainWindow = new MainWindow();
            Application.Current.MainWindow = mainWindow;
            mainWindow.Show();
            Close();
        }
    }
}
