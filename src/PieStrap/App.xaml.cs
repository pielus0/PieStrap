using System.Windows;
using System.Windows.Media;
using PieStrap.Services;

namespace PieStrap;

public partial class App : Application
{
    private AppSingleInstanceService? _singleInstance;
    private static (string Id, ThemeDesign Design)? _lastDesign;

    /// <summary>Seçili tema dosyasındaki sorunlar; Görünüm sayfasında satırlarıyla gösterilir.</summary>
    internal static IReadOnlyList<ThemeProblem> ThemeProblems { get; set; } = [];

    /// <summary>Seçili renk teması; tasarımın kendi renkleri üstüne gelmeden önceki hali.</summary>
    internal static ResourceDictionary BaseColors { get; private set; } = new();

    /// <summary>Şu an uygulanan tasarım.</summary>
    internal static ThemeDesign Design { get; private set; } = new();

    /// <summary>Önce renk temasını, sonra tasarımı uygular. Bozuk dosyada son çalışan hali korunur.</summary>
    internal static void ApplyAppearance(PieStrap.Models.AppSettings settings)
    {
        BaseColors = new ResourceDictionary();
        ApplyColors(settings.Theme, settings.AccentColor);
        var next = new ResourceDictionary();
        foreach (var key in BaseColors.Keys) next[key] = BaseColors[key];
        var id = settings.Design ?? ThemeService.DefaultId;
        var (design, problems) = ThemeService.Load(id);
        if (design is not null) _lastDesign = (id, design);
        design ??= _lastDesign is { } last && last.Id == id ? last.Design : new ThemeDesign();
        ThemeService.Apply(next, design);
        // Değişen her kaynak bütün pencereleri yeniden çizdirir; düzenleyicide sürüklerken yalnızca değişenler yazılır.
        foreach (var key in next.Keys)
            if (!SameResource(Current.Resources[key], next[key])) Current.Resources[key] = next[key];
        ThemeProblems = problems;
        Design = design;
    }

    private static bool SameResource(object? a, object? b) =>
        a is SolidColorBrush x && b is SolidColorBrush y ? x.Color == y.Color && x.Opacity.Equals(y.Opacity) : Equals(a, b);

    private static void ApplyColors(string theme, string accent)
    {
        var (bg, card, subCard, inputBg, border, primary, muted, button, buttonHover, buttonBorder, tabSelected, tabHover, rowHover, rowSelected, rowAlt, tag) = theme switch
        {
            "Mor" => (
                "#170B20", "#21142B", "#1C1026", "#1B1024", "#32243E",
                "#F7F4FA", "#C0B7C9", "#24152F", "#2A1B36", "#3B2948",
                "#2A1B36", "#24182E", "#281A35", "#322047", "#1D1225", "#342249"),
            "OLED" => (
                "#000000", "#080808", "#0D0D0D", "#030303", "#202020",
                "#F5F5F5", "#A1A1A1", "#101010", "#1B1B1B", "#303030",
                "#151515", "#101010", "#171717", "#252525", "#050505", "#292929"),
            "Kömür" => (
                "#101010", "#1B1B1B", "#222222", "#0B0B0B", "#303030",
                "#F5F5F5", "#A0A0A0", "#292929", "#3A3A3A", "#4B4B4B",
                "#2B2B2B", "#222222", "#262626", "#333333", "#181818", "#343434"),
            "Gece mavisi" => (
                "#101721", "#192432", "#1F2C3D", "#0B1119", "#2B3A4D",
                "#F0F5FA", "#A5B4C5", "#243244", "#31445B", "#415671",
                "#27374B", "#202D3E", "#233245", "#2E435E", "#16202D", "#2B3F59"),
            _ => (
                "#121318", "#1B1D24", "#20222A", "#0E1015", "#2C303C",
                "#F3F4F6", "#9CA3AF", "#282B34", "#363A45", "#4A4F5D",
                "#292B34", "#22242B", "#23262F", "#2E3350", "#1A1C23", "#2F3550")
        };
        SetBrush("BgBrush", bg); SetBrush("CardBrush", card); SetBrush("SubCardBrush", subCard); SetBrush("InputBgBrush", inputBg);
        SetBrush("BorderBrushColor", border);
        SetBrush("ButtonBrush", button); SetBrush("ButtonHoverBrush", buttonHover); SetBrush("ButtonBorderBrush", buttonBorder);
        SetBrush("TabSelectedBrush", tabSelected); SetBrush("TabHoverBrush", tabHover);
        SetBrush("RowHoverBrush", rowHover); SetBrush("RowSelectedBrush", rowSelected); SetBrush("RowAltBrush", rowAlt); SetBrush("TagBrush", tag);
        SetBrush("TextPrimary", primary); SetBrush("TextMuted", muted);
        BaseColors["AccentBrush"] = new SolidColorBrush(ThemeService.VisibleAccent(ParseAccent(accent), (Color)ColorConverter.ConvertFromString(card)));
    }

    /// <summary>Hazır rengin adı ya da #RRGGBB; tanınmayan değer mor sayılır.</summary>
    internal static string AccentHex(string? accent) => accent switch
    {
        "Mavi" => "#3B9EFF", "Yeşil" => "#32C48D", "Turuncu" => "#FF9F43",
        _ => ColorPicker.TryParse(accent ?? "", out _) ? accent! : "#7565FF",
    };

    internal static Color ParseAccent(string? accent) => ColorPicker.TryParse(AccentHex(accent), out var color) ? color : default;

    private static void SetBrush(string key, string hex) { BaseColors[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }

    

    protected override void OnStartup(StartupEventArgs e)
    {
        if (AppPaths.Testing) return; // pencereyi test açar; açık PieStrap'e haber gitmesin
        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Write("Yakalanmayan arayüz hatası.", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                AppLog.Write("Yakalanmayan uygulama hatası.", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Write("Gözlemlenmeyen görev hatası.", args.Exception);
            args.SetObserved();
        };

        base.OnStartup(e);

        var exePath = Environment.ProcessPath ?? string.Empty;
        var arg = e.Args.FirstOrDefault();

        // Kurulum/kaldırma betiklerinin kullandığı sessiz modlar.
        if (arg is "--register" or "--unregister")
        {
            try
            {
                if (arg == "--register")
                {
                    ProtocolRegistrar.Register(exePath);
                    SetupChoices.Save(e.Args);
                }
                else ProtocolRegistrar.Unregister();
                Shutdown(0);
            }
            catch
            {
                Shutdown(1);
            }
            return;
        }

        if (arg == UserData.Argument)
        {
            _ = RemoveUserDataAsync(e.Args.ElementAtOrDefault(1));
            return;
        }

        if (arg == PortableUpdate.Argument && e.Args.Length == 2)
        {
            _ = FinishPortableUpdateAsync(exePath, e.Args[1]);
            return;
        }

        // Tarayıcıdan gelen roblox-player: / roblox: bağlantısı -> başlatma modu.
        if (arg is not null && RobloxLauncher.IsRobloxUri(arg))
        {
            new BootstrapWindow(arg).Show();
            return;
        }

        if (!TryBecomeLauncher(signalExisting: true))
        {
            Shutdown(0);
            return;
        }
        _ = AccountSessions.DeletePendingAsync();
        // Açılışı yavaşlatmasın diye pencere geldikten sonra.
        _ = Task.Delay(TimeSpan.FromSeconds(8)).ContinueWith(_ =>
        {
            try { StorageCleanup.Run(); }
            catch (Exception ex) { AppLog.Write("Kullanılmayan dosyalar silinemedi.", ex); }
        }, TaskScheduler.Default);

        var startupSettings = new SettingsService().Load();
        ApplyAppearance(startupSettings);
        var splash = new StartupSplashWindow();
        MainWindow = splash;
        splash.Show();
    }

    /// <summary>
    /// Ana pencereyi açma hakkını alır. PieStrap zaten açıksa (simge durumunda veya tepside bile olsa) false döner.
    /// </summary>
    internal bool TryBecomeLauncher(bool signalExisting)
    {
        var singleInstance = new AppSingleInstanceService();
        if (!singleInstance.TryAcquireOrSignalExisting(() =>
                Dispatcher.BeginInvoke(() =>
                {
                    if (MainWindow is MainWindow main)
                        main.BringToFront();
                    else if (MainWindow is not null)
                    {
                        if (!MainWindow.IsVisible) MainWindow.Show();
                        MainWindow.Activate();
                    }
                }), signalExisting))
        {
            singleInstance.Dispose();
            return false;
        }
        _singleInstance = singleInstance;
        return true;
    }

    private async Task RemoveUserDataAsync(string? choice)
    {
        try
        {
            // Klasör yoksa ayarları okumak onu yeniden oluşturur.
            if (Directory.Exists(AppPaths.BaseDir))
            {
                LoadLook();
                await UserData.RunAsync(choice);
            }
        }
        catch (Exception ex) { AppLog.Write("Kaldırırken ayarlar silinemedi.", ex); }
        Shutdown(0);
    }

    /// <summary>Ana pencere açılmadan gösterilecek pencereler için kullanıcının dili ve tasarımı.</summary>
    private static void LoadLook()
    {
        var settings = new SettingsService().Load();
        UiLocalization.SetLanguage(settings.Language ?? "tr");
        ApplyAppearance(settings);
    }

    private async Task FinishPortableUpdateAsync(string source, string target)
    {
        try
        {
            LoadLook();
            new StartupSplashWindow(updating: true).Show();
            using var updated = await PortableUpdate.RunAsync(source, target);
            await PieStrap.MainWindow.WaitForWindowAsync(updated, 200);
        }
        catch (Exception ex) { AppLog.Write("Güncellenen PieStrap açılamadı.", ex); }
        Shutdown(0);
    }

    /// <summary>Uygulamayı kapatıp yeniden açar; yeni süreç bunu "zaten açık" sanmasın diye önce tek pencere kilidi bırakılır.</summary>
    internal void Restart()
    {
        _singleInstance?.Dispose();
        _singleInstance = null;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false })?.Dispose();
        Shutdown(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        _singleInstance = null;
        base.OnExit(e);
    }
}



