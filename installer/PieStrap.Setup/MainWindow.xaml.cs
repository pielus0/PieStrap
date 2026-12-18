using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace PieStrap.Setup;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private bool _english;
    private int _page;
    private bool _transitioning;
    private string InstallDirectory => InstallPathBox.Text.Trim();

    [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    public MainWindow()
    {
        InitializeComponent();
        _english = true;
        InstallPathBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PieStrap");
        ApplyLanguage();
        ShowPage(0);
    }

    private void ApplyLanguage()
    {
        LanguageButton.Content = _english ? "Türkçe" : "English";
        if (_english)
        {
            Title = "PieStrap Setup";
            WelcomeStepText.Text = "Welcome";
            InstallStepText.Text = "Install";
            CompletionStepText.Text = "Completion";
            WelcomeTitle.Text = "Welcome";
            WelcomeDescription.Text = "Thank you for choosing PieStrap. Setup will take a moment. After installation, you can configure PieStrap and start Roblox.";
            InstallTitle.Text = "Install";
            InstallHeading.Text = "Choose where to install to";
            InstallDescription.Text = "PieStrap will be installed to this folder. Keep the recommended location or choose another folder.";
            BrowseButton.Content = "Browse";
            ResetButton.Content = "Reset";
            ShortcutsTitle.Text = "Shortcuts";
            ShortcutsDescription.Text = "Choose which shortcuts to create.";
            DesktopShortcutToggle.Content = "Desktop icon";
            StartMenuShortcutToggle.Content = "Start Menu icon";
            StudioInstallTitle.Text = "Roblox Studio (optional)";
            StudioInstallDescription.Text = "Open Roblox's official Studio download page after setup finishes.";
            ProgressTitle.Text = "Installing PieStrap";
            ProgressDescription.Text = "Copying files and preparing Roblox links…";
            CompletionTitle.Text = "PieStrap is ready!";
            CompletionDescription.Text = "PieStrap was installed. The official Roblox client will be installed the first time you start Roblox through PieStrap.";
            CompletionPrompt.Text = "What would you like to do next?";
            ConfigureActionTitle.Text = "Configure PieStrap's settings";
            ConfigureActionDescription.Text = "Adjust features and preferences";
            InstallRobloxActionTitle.Text = "Install and launch Roblox";
            InstallRobloxActionDescription.Text = "Start the official Roblox client through PieStrap";
            BackButton.Content = "Back";
            NextButton.Content = "Next";
            CancelButton.Content = "Cancel";
        }
        else
        {
            Title = "PieStrap Kurulumu";
            WelcomeStepText.Text = "Karşılama";
            InstallStepText.Text = "Kurulum";
            CompletionStepText.Text = "Tamamlandı";
            WelcomeTitle.Text = "Hoş geldin";
            WelcomeDescription.Text = "PieStrap'i seçtiğin için teşekkürler. Kurulum kısa sürecek; kurulumdan sonra PieStrap ayarlarını yapabilir ve Roblox'u başlatabilirsin.";
            InstallTitle.Text = "Kurulum";
            InstallHeading.Text = "PieStrap nereye kurulsun?";
            InstallDescription.Text = "PieStrap bu klasöre kurulacak. Varsayılan konumu kullanabilir veya farklı bir klasör seçebilirsin.";
            BrowseButton.Content = "Göz at";
            ResetButton.Content = "Varsayılan";
            ShortcutsTitle.Text = "Kısayollar";
            ShortcutsDescription.Text = "Oluşturulacak kısayolları seç.";
            DesktopShortcutToggle.Content = "Masaüstü kısayolu";
            StartMenuShortcutToggle.Content = "Başlat menüsü kısayolu";
            StudioInstallTitle.Text = "Roblox Studio (isteğe bağlı)";
            StudioInstallDescription.Text = "Kurulum bitince Roblox'un resmi Studio indirme sayfası açılır.";
            ProgressTitle.Text = "PieStrap kuruluyor";
            ProgressDescription.Text = "Dosyalar kopyalanıyor ve Roblox bağlantıları hazırlanıyor…";
            CompletionTitle.Text = "PieStrap hazır!";
            CompletionDescription.Text = "PieStrap başarıyla kuruldu. Roblox'u PieStrap üzerinden ilk kez açtığında resmi Roblox istemcisi kurulacak.";
            CompletionPrompt.Text = "Şimdi ne yapmak istersin?";
            ConfigureActionTitle.Text = "PieStrap ayarlarını aç";
            ConfigureActionDescription.Text = "Özellikleri ve tercihlerini düzenle";
            InstallRobloxActionTitle.Text = "Roblox'u kur ve başlat";
            InstallRobloxActionDescription.Text = "Resmi Roblox istemcisini PieStrap ile başlat";
            BackButton.Content = "Geri";
            CancelButton.Content = "İptal";
        }
        UpdatePageChrome(_page);
    }

    private void LanguageButton_Click(object sender, RoutedEventArgs e)
    {
        _english = !_english;
        ApplyLanguage();
    }

    private void ShowPage(int page)
    {
        _page = page;
        WelcomePage.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
        InstallPage.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
        ProgressPage.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
        CompletionPage.Visibility = page == 3 ? Visibility.Visible : Visibility.Collapsed;

        UpdatePageChrome(page);
    }

    private void UpdatePageChrome(int page)
    {

        SetStep(WelcomeStepBorder, WelcomeStepBar, WelcomeStepText, page == 0);
        SetStep(InstallStepBorder, InstallStepBar, InstallStepText, page == 1 || page == 2);
        SetStep(CompletionStepBorder, CompletionStepBar, CompletionStepText, page == 3);

        BackButton.IsEnabled = page == 1 && !_transitioning;
        BackButton.Visibility = page == 2 || page == 3 ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Visibility = page == 0 || page == 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.IsEnabled = !_transitioning;
        CancelButton.Visibility = page == 2 || page == 3 ? Visibility.Collapsed : Visibility.Visible;
        if (page == 0) NextButton.Content = _english ? "Next" : "İleri";
        if (page == 1) NextButton.Content = _english ? "Install" : "Kur";
    }

    private async Task TransitionToPageAsync(int page)
    {
        if (_transitioning || page == _page) return;

        var current = PageElement(_page);
        var next = PageElement(page);
        int direction = page > _page ? 1 : -1;
        var duration = new Duration(TimeSpan.FromMilliseconds(190));
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };

        _transitioning = true;
        next.Visibility = Visibility.Visible;
        next.Opacity = 0;
        next.RenderTransform = new TranslateTransform(direction * 12, 0);
        current.RenderTransform = new TranslateTransform(0, 0);
        System.Windows.Controls.Panel.SetZIndex(current, 0);
        System.Windows.Controls.Panel.SetZIndex(next, 1);
        _page = page;
        UpdatePageChrome(page);

        current.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, duration) { EasingFunction = easing });
        ((TranslateTransform)current.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(0, -direction * 6, duration) { EasingFunction = easing });
        next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        ((TranslateTransform)next.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(direction * 12, 0, duration) { EasingFunction = easing });

        await Task.Delay(duration.TimeSpan + TimeSpan.FromMilliseconds(20));

        current.BeginAnimation(OpacityProperty, null);
        current.Opacity = 1;
        current.RenderTransform = Transform.Identity;
        current.Visibility = Visibility.Collapsed;
        next.BeginAnimation(OpacityProperty, null);
        next.Opacity = 1;
        next.RenderTransform = Transform.Identity;
        System.Windows.Controls.Panel.SetZIndex(current, 0);
        System.Windows.Controls.Panel.SetZIndex(next, 0);
        _transitioning = false;
        UpdatePageChrome(page);
    }

    private System.Windows.FrameworkElement PageElement(int page) => page switch
    {
        0 => WelcomePage,
        1 => InstallPage,
        2 => ProgressPage,
        3 => CompletionPage,
        _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };

    private static void SetStep(System.Windows.Controls.Border border, System.Windows.Controls.Border bar,
        System.Windows.Controls.TextBlock text, bool active)
    {
        border.Background = active
            ? (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["CardHover"]
            : System.Windows.Media.Brushes.Transparent;
        bar.Background = active
            ? (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["Accent"]
            : System.Windows.Media.Brushes.Transparent;
        text.Foreground = active
            ? (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["PrimaryText"]
            : (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["MutedText"];
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        using (var dialog = new WinForms.FolderBrowserDialog())
        {
            dialog.Description = _english ? "Choose the PieStrap installation folder" : "PieStrap kurulum klasörünü seç";
            dialog.RootFolder = Environment.SpecialFolder.MyComputer;
            dialog.SelectedPath = Directory.Exists(InstallDirectory)
                ? InstallDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyComputer);
            dialog.ShowNewFolderButton = true;
            if (dialog.ShowDialog() == WinForms.DialogResult.OK)
                InstallPathBox.Text = dialog.SelectedPath;
        }
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        InstallPathBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PieStrap");
    }

    private async void NextButton_Click(object sender, RoutedEventArgs e)
    {
        if (_page == 0)
        {
            FooterStatusText.Text = string.Empty;
            await TransitionToPageAsync(1);
            return;
        }

        if (_page == 1)
            await InstallAsync();
    }

    private async void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_page == 1) await TransitionToPageAsync(0);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();

    private async Task InstallAsync()
    {
        if (string.IsNullOrWhiteSpace(InstallDirectory) || InstallDirectory.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || InstallDirectory.Contains('"') || !Path.IsPathRooted(InstallDirectory))
        {
            FooterStatusText.Text = _english ? "Choose a valid absolute folder path." : "Geçerli ve tam bir klasör yolu seç.";
            FooterStatusText.Foreground = System.Windows.Media.Brushes.Salmon;
            return;
        }

        string installRoot;
        try { installRoot = Path.GetPathRoot(Path.GetFullPath(InstallDirectory)) ?? string.Empty; }
        catch
        {
            FooterStatusText.Text = _english ? "Choose a valid folder path." : "Geçerli bir klasör yolu seç.";
            FooterStatusText.Foreground = System.Windows.Media.Brushes.Salmon;
            return;
        }
        if (string.IsNullOrEmpty(installRoot) || !Directory.Exists(installRoot))
        {
            FooterStatusText.Text = _english ? "The selected drive is unavailable." : "Seçilen sürücü kullanılamıyor.";
            FooterStatusText.Foreground = System.Windows.Media.Brushes.Salmon;
            return;
        }

        await TransitionToPageAsync(2);
        FooterStatusText.Text = _english ? "Installing…" : "Kuruluyor…";
        FooterStatusText.Foreground = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["MutedText"];
        await Task.Yield();

        string tempRoot = Path.Combine(Path.GetTempPath(), "PieStrapSetup", Guid.NewGuid().ToString("N"));
        string msiPath = Path.Combine(tempRoot, "PieStrap.msi");
        string logPath = Path.Combine(tempRoot, "install.log");
        bool keepInstallLog = false;
        bool studioPageOpened = false;
        try
        {
            Directory.CreateDirectory(tempRoot);
            using (Stream? payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("PieStrap.Setup.Payload.msi"))
            {
                if (payload is null) throw new InvalidOperationException("Setup payload is missing.");
                using (var output = File.Create(msiPath)) payload.CopyTo(output);
            }

            var desktop = DesktopShortcutToggle.IsChecked == true ? "1" : "0";
            var startMenu = StartMenuShortcutToggle.IsChecked == true ? "1" : "0";
            var args = $"/i \"{msiPath}\" /qn /norestart INSTALLFOLDER=\"{InstallDirectory}\" DESKTOPSHORTCUT={desktop} STARTMENUSHORTCUT={startMenu} /L*v \"{logPath}\"";
            using (var process = Process.Start(new ProcessStartInfo("msiexec.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            }) ?? throw new InvalidOperationException("Windows Installer could not be started."))
            {
                await Task.Run(() => process.WaitForExit());
                if (process.ExitCode != 0 && process.ExitCode != 3010)
                    throw new InvalidOperationException(string.Format(_english
                        ? "Windows Installer returned error code {0}. Log: {1}"
                        : "Windows Installer {0} hata kodunu döndürdü. Günlük: {1}", process.ExitCode, logPath));
            }

            string exePath = Path.Combine(InstallDirectory, "PieStrap.exe");
            if (!File.Exists(exePath))
                throw new FileNotFoundException(_english
                    ? $"Installation finished, but PieStrap.exe was not found at: {exePath}. Installer log: {logPath}"
                    : $"Kurulum tamamlandı ancak PieStrap.exe bulunamadı: {exePath}. Kurulum günlüğü: {logPath}");

            if (File.Exists(exePath))
            {
                using (var register = Process.Start(new ProcessStartInfo(exePath, "--register")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                }))
                {
                    if (register is not null)
                    {
                        await Task.Run(() => register.WaitForExit());
                        if (register.ExitCode != 0) throw new InvalidOperationException(_english
                            ? "PieStrap installed, but Roblox link registration failed."
                            : "PieStrap kuruldu ancak Roblox bağlantı kaydı yapılamadı.");
                    }
                }
            }

            if (StudioInstallToggle.IsChecked == true)
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo("https://www.roblox.com/download/studio")
                    {
                        UseShellExecute = true,
                    })) { }
                    studioPageOpened = true;
                }
                catch (Exception ex)
                {
                    FooterStatusText.Text = _english
                        ? $"PieStrap installed, but the Studio download page could not be opened: {ex.Message}"
                        : $"PieStrap kuruldu ancak Studio indirme sayfası açılamadı: {ex.Message}";
                    FooterStatusText.Foreground = System.Windows.Media.Brushes.Salmon;
                }
            }

            CompletionDescription.Text = _english
                ? "PieStrap was installed. The official Roblox client installs the first time you launch Roblox through PieStrap." +
                    (studioPageOpened ? " Roblox's official Studio download page was opened." : string.Empty)
                : "PieStrap başarıyla kuruldu. Roblox'u PieStrap üzerinden ilk kez açtığında resmi Roblox istemcisi kurulacak." +
                    (studioPageOpened ? " Roblox'un resmi Studio indirme sayfası açıldı." : string.Empty);
            if (studioPageOpened || StudioInstallToggle.IsChecked != true)
            {
                FooterStatusText.Text = string.Empty;
                FooterStatusText.Foreground = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["MutedText"];
            }
            await TransitionToPageAsync(3);
        }
        catch (Exception ex)
        {
            keepInstallLog = true;
            await TransitionToPageAsync(1);
            FooterStatusText.Text = ex.Message;
            FooterStatusText.Foreground = System.Windows.Media.Brushes.Salmon;
        }
        finally
        {
            try { if (!keepInstallLog && Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
    }

    private void ConfigureActionButton_Click(object sender, RoutedEventArgs e) => LaunchInstalledPieStrap(null);

    private void InstallRobloxActionButton_Click(object sender, RoutedEventArgs e) =>
        LaunchInstalledPieStrap("roblox-player:1+launchmode:app");

    private void LaunchInstalledPieStrap(string? argument)
    {
        string exePath = Path.Combine(InstallDirectory, "PieStrap.exe");
        try
        {
            Process.Start(new ProcessStartInfo(exePath, argument ?? string.Empty) { UseShellExecute = true });
            Close();
        }
        catch (Exception ex)
        {
            FooterStatusText.Text = ex.Message;
            FooterStatusText.Foreground = System.Windows.Media.Brushes.Salmon;
        }
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        int enabled = 1;
        DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
    }
}
