using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PieStrap.Services;
using WinForms = System.Windows.Forms;

namespace PieStrap.Setup;

public partial class MainWindow : Window
{
    private bool _english = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "tr";
    private int _page;
    private bool _transitioning;
    private bool _studioPageOpened;
    private string InstallDirectory => InstallPathBox.Text.Trim();

    public MainWindow()
    {
        InitializeComponent();
        InstallPathBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PieStrap");
        InitDesigns();
        InitUpdate();
        InitNewerSetup();
        ApplyLanguage();
        // Dosyalar kopyalanırken pencere kapanırsa kurulum sahipsiz kalır.
        Closing += (_, e) => e.Cancel = StopDownload() || _page == 2;
    }

    private string T(string english, string turkish) => _english ? english : turkish;

    private void ApplyLanguage()
    {
        Title = T("PieStrap Setup", "PieStrap Kurulumu");
        LanguageButton.Content = _english ? "Türkçe" : "English";
        PickStep.Text = T("Design", "Tasarım");
        InstallStep.Text = T("Install", "Kurulum");
        DoneStep.Text = T("Ready", "Hazır");
        InstallTitle.Text = T("Where should PieStrap go?", "PieStrap nereye kurulsun?");
        FolderTitle.Text = T("Folder", "Klasör");
        BrowseButton.Content = T("Browse", "Göz at");
        ResetButton.Content = T("Reset", "Varsayılan");
        DesktopShortcutText.Text = T("Desktop icon", "Masaüstü kısayolu");
        StartMenuShortcutText.Text = T("Start Menu icon", "Başlat menüsü kısayolu");
        StudioInstallTitle.Text = T("Roblox Studio (optional)", "Roblox Studio (isteğe bağlı)");
        StudioInstallDescription.Text = T("Open Roblox's official Studio download page after setup finishes.", "Kurulum bitince Roblox'un resmi Studio indirme sayfası açılır.");
        PrivacyText.Text = T("PieStrap asks GitHub for its own new versions, and Roblox for the client, game names and pictures. You can turn off the GitHub check and the names and pictures in Settings.",
            "PieStrap kendi yeni sürümlerini GitHub'dan, istemciyi, oyun adlarını ve resimlerini Roblox'tan ister. GitHub denetimini, adları ve resimleri Ayarlar'dan kapatabilirsin.") + " ";
        PrivacyLinkText.Text = T("Privacy policy", "Gizlilik politikası");
        ProgressTitle.Text = _updating is null ? T("Installing PieStrap", "PieStrap kuruluyor") : T("Updating PieStrap", "PieStrap güncelleniyor");
        CompletionTitle.Text = T("PieStrap is ready!", "PieStrap hazır!");
        UpdateCompletionText();
        ConfigureActionButton.Content = T("Open PieStrap", "PieStrap'i aç");
        InstallRobloxActionButton.Content = T("Launch Roblox now", "Hemen Roblox'u başlat");
        CancelButton.Content = T("Cancel", "İptal");
        BackButton.Content = T("Back", "Geri");
        UpdatePickTexts();
        UpdatePageChrome();
        ShowNewer();
    }

    private void UpdateCompletionText() => CompletionDescription.Text =
        T("If Roblox isn't installed yet, PieStrap installs the official client the first time you launch it.",
          "Roblox kurulu değilse, ilk başlatışında PieStrap resmi istemciyi kurar.") +
        (_studioPageOpened ? T(" Roblox's official Studio download page was opened.", " Roblox'un resmi Studio indirme sayfası açıldı.") : string.Empty);

    private void LanguageButton_Click(object sender, RoutedEventArgs e)
    {
        _english = !_english;
        _demo.Show(_design, _english);
        ApplyLanguage();
    }

    // ---------- Sayfalar ----------

    private FrameworkElement[] PageElements => new FrameworkElement[] { PickPage, InstallPage, ProgressPage, CompletionPage };

    private void SwapPage(int page)
    {
        _page = page;
        for (var i = 0; i < PageElements.Length; i++) PageElements[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
        InstallProgress.IsIndeterminate = page == 2;
        if (page == 2) { ShowTip(); _tips.Start(); } else _tips.Stop();
        NewYear.Celebrating = page == 3;
        UpdatePageChrome();
        ShowNewer();
    }

    private void UpdatePageChrome()
    {
        SetStep(PickStep, _page == 0);
        SetStep(InstallStep, _page is 1 or 2);
        SetStep(DoneStep, _page == 3);
        LanguageButton.Visibility = _page == 2 ? Visibility.Collapsed : Visibility.Visible;
        BackButton.Visibility = _page == 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Visibility = CancelButton.Visibility = _page < 2 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Content = _page != 0 ? T("Install", "Kur") : _chosen is null ? T("Keep mine", "Benimki kalsın") : T("Use this design", "Bunu seç");
        Shell.IsHitTestVisible = !_transitioning;
    }

    private static void SetStep(TextBlock text, bool active)
    {
        text.SetResourceReference(TextBlock.ForegroundProperty, active ? "PrimaryText" : "MutedText");
        text.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private async Task TransitionToPageAsync(int page)
    {
        if (_transitioning || page == _page) return;
        _transitioning = true;
        UpdatePageChrome();
        Fade(PageElements[_page], 1, 0, 150);
        await Task.Delay(150);
        PageElements[_page].BeginAnimation(OpacityProperty, null);
        if (page == 0) CloseBackdrop();
        var next = PageElements[page];
        var move = new TranslateTransform();
        next.RenderTransform = move;
        var forward = page > _page;
        SwapPage(page);
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(forward ? 14 : -14, 0, Ms(220)) { EasingFunction = new CubicEase() });
        Fade(next, 0, 1, 220);
        await Task.Delay(230);
        next.BeginAnimation(OpacityProperty, null);
        _transitioning = false;
        UpdatePageChrome();
    }

    private bool _footerMessage;

    private void SetFooter(string text, bool error = false)
    {
        _footerMessage = text.Length > 0;
        FooterStatusText.Text = text;
        if (error) FooterStatusText.Foreground = Brushes.Salmon;
        else FooterStatusText.SetResourceReference(TextBlock.ForegroundProperty, "MutedText");
        ShowNewer();
    }

    private void PrivacyLink_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://piestrap.pages.dev/privacy") { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { SetFooter("https://piestrap.pages.dev/privacy"); } // tarayıcı yoksa adres görünsün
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
        if (_transitioning) return; // Enter ile ikinci kez basılabilir
        SetFooter(string.Empty);
        if (_page == 0) await (_chosen is null ? TransitionToPageAsync(1) : CelebrateAsync(_chosen));
        else if (_page == 1) await InstallAsync();
    }

    private async void BackButton_Click(object sender, RoutedEventArgs e)
    {
        SetFooter(string.Empty);
        if (_page == 1) await TransitionToPageAsync(0);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();

    private async Task InstallAsync()
    {
        if (FolderProblem() is { } problem)
        {
            await TransitionToPageAsync(1);
            SetFooter(problem, error: true);
            return;
        }

        await TransitionToPageAsync(2);
        await RunInstallerAsync();
        // Geçici dosyalar silindikten sonra: pencere kapanınca program da biter ve kalan adımlar çalışmaz.
        if (_updating is null) return;
        _page = 3; // kopyalama bitti, pencere kapanabilir
        Close();
    }

    private string? FolderProblem()
    {
        if (string.IsNullOrWhiteSpace(InstallDirectory) || InstallDirectory.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || InstallDirectory.Contains('"') || !Path.IsPathRooted(InstallDirectory))
            return _english ? "Choose a valid absolute folder path." : "Geçerli ve tam bir klasör yolu seç.";

        string installRoot;
        try { installRoot = Path.GetPathRoot(Path.GetFullPath(InstallDirectory)) ?? string.Empty; }
        catch { return _english ? "Choose a valid folder path." : "Geçerli bir klasör yolu seç."; }
        return string.IsNullOrEmpty(installRoot) || !Directory.Exists(installRoot)
            ? _english ? "The selected drive is unavailable." : "Seçilen sürücü kullanılamıyor."
            : null;
    }

    private async Task RunInstallerAsync()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "PieStrapSetup", Guid.NewGuid().ToString("N"));
        string msiPath = Path.Combine(tempRoot, "PieStrap.msi");
        string logPath = Path.Combine(tempRoot, "install.log");
        bool keepInstallLog = false;
        _studioPageOpened = false;
        try
        {
            Directory.CreateDirectory(tempRoot);
            using (Stream? payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("PieStrap.Setup.Payload.msi"))
            {
                if (payload is null) throw new InvalidOperationException("Setup payload is missing.");
                using (var output = File.Create(msiPath)) await payload.CopyToAsync(output);
            }

            if (_updating is not null) await WaitUntilClosedAsync(_updating);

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

            if (_updating is null) // güncellemede bağlantı kaydı olduğu gibi kalır
            {
                using (var register = Process.Start(new ProcessStartInfo(exePath, RegisterArguments())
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

            if (_updating is not null)
            {
                await OpenUpdatedAsync(exePath);
                return;
            }

            if (StudioInstallToggle.IsChecked == true)
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo("https://www.roblox.com/download/studio")
                    {
                        UseShellExecute = true,
                    })) { }
                    _studioPageOpened = true;
                }
                catch (Exception ex)
                {
                    SetFooter(_english
                        ? $"PieStrap installed, but the Studio download page could not be opened: {ex.Message}"
                        : $"PieStrap kuruldu ancak Studio indirme sayfası açılamadı: {ex.Message}", error: true);
                }
            }

            UpdateCompletionText();
            await TransitionToPageAsync(3);
        }
        catch (Exception ex)
        {
            keepInstallLog = true;
            // Kullanıcı buradan normal kurulum gibi yeniden deneyebilir; Windows Installer eski sürümü geri getirmiştir.
            _updating = null;
            Steps.Visibility = Visibility.Visible;
            ApplyLanguage();
            await TransitionToPageAsync(1);
            SetFooter(ex.Message, error: true);
        }
        finally
        {
            try { if (!keepInstallLog && Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
    }

    /// <summary>Bağlantı kaydıyla birlikte seçilen tasarım ve dil de uygulamaya verilir.</summary>
    private string RegisterArguments() =>
        "--register" + (_chosen is null ? string.Empty : $" --design \"{_chosen}\"") + " --language " + (_english ? "en" : "tr");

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
            SetFooter(ex.Message, error: true);
        }
    }
}
