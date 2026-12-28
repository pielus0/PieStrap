using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Windows;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Roblox erişim testi ve engel aşma araçlarının kutucukları.</summary>
public partial class MainWindow
{
    private static readonly string[] AccessTargets =
        { "https://www.roblox.com", "https://apis.roblox.com", "https://setup.rbxcdn.com/version" };

    private static async Task<string> TestAccessAsync(HttpClient http, string url)
    {
        var host = new Uri(url).Host;
        try
        {
            // Herhangi bir HTTP yanıtı (hata kodu dahil) sunucuya ulaşıldığını gösterir.
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            return $"✓ {host}: {UiLocalization.TranslateKey("Conn_Ok")}";
        }
        catch (Exception ex)
        {
            var reason = ex switch
            {
                TaskCanceledException => "Conn_Timeout",
                HttpRequestException { InnerException: AuthenticationException } => "Conn_Certificate",
                HttpRequestException { InnerException: SocketException { SocketErrorCode: SocketError.HostNotFound } } => "Conn_Dns",
                _ => "Conn_Failed",
            };
            return $"✕ {host}: {UiLocalization.TranslateKey(reason)}";
        }
    }

    private void NavConnection_Click(object sender, RoutedEventArgs e)
    {
        var window = new Window
        {
            Title = UiLocalization.TranslateKey("Conn_Nav"), Owner = this, Width = 560, Height = 760,
            MaxHeight = SystemParameters.WorkArea.Height, Background = Background, Foreground = Foreground,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var (content, refresh) = CreateConnectionContent(
            (Style)FindResource("PrimaryButton"), _settings.WarpDnsOnly,
            dnsOnly => { _settings.WarpDnsOnly = dnsOnly; SaveSettingsNow(); });
        TitleBar.Attach(window);
        window.Content = content;
        window.Loaded += async (_, _) => await refresh();
        window.ShowDialog();
    }

    internal static (FrameworkElement Content, Func<Task> Refresh) CreateConnectionContent(
        Style? primary, bool warpDnsOnly, Action<bool> saveWarpMode)
    {
        static string T(string key) => UiLocalization.TranslateKey(key);
        static bool Confirm(string text, string title) => System.Windows.MessageBox.Show(
            text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

        var dpi = new ConnectionCard("GoodbyeDPI", UiLocalization.TranslateKey("Conn_DpiAbout"),
            GoodbyeDpiService.Presets.Select(p => T(p.NameKey)), primary);
        var warp = new ConnectionCard("Cloudflare WARP", UiLocalization.TranslateKey("Conn_WarpAbout"),
            new[] { UiLocalization.TranslateKey("Conn_WarpFull"), UiLocalization.TranslateKey("Conn_WarpDns") }, primary);
        var split = new ConnectionCard("SplitWire-Turkey", UiLocalization.TranslateKey("Conn_SplitAbout"),
            Array.Empty<string>(), primary);
        var zapret = new ConnectionCard("Zapret", UiLocalization.TranslateKey("Conn_ZapretAbout"),
            Array.Empty<string>(), primary);
        zapret.Remove.Visibility = Visibility.Collapsed; // kullanıcının kendi kurulumu
        split.Stop.Visibility = split.Remove.Visibility = Visibility.Collapsed;
        warp.Options.SelectedIndex = warpDnsOnly ? 1 : 0;
        warp.Remove.ToolTip = UiLocalization.TranslateKey("Conn_WarpRemoveTip");

        var dpiState = ToolState.Unknown;
        var warpState = ToolState.Unknown;
        var zapretState = ToolState.Unknown;
        var dpiOurs = false;
        var dpiPreset = -1;
        var warpMode = warp.Options.SelectedIndex;
        var busy = false;

        // Çalışan araçta Başlat yalnızca farklı bir seçenek seçilince açılır ve onu uygular.
        void UpdateButtons()
        {
            dpi.Options.IsEnabled = !busy && (dpiState == ToolState.NotInstalled || dpiOurs);
            dpi.Start.IsEnabled = !busy && dpiState switch
            {
                ToolState.NotInstalled or ToolState.Stopped => true,
                ToolState.Running => dpiOurs && dpi.Options.SelectedIndex != dpiPreset,
                _ => false,
            };
            dpi.Remove.Visibility = dpiOurs ? Visibility.Visible : Visibility.Collapsed;
            warp.Options.IsEnabled = !busy;
            warp.Start.IsEnabled = !busy && (warpState != ToolState.Running || warp.Options.SelectedIndex != warpMode);
            warp.Remove.Visibility = warpState == ToolState.NotInstalled ? Visibility.Collapsed : Visibility.Visible;
            zapret.Start.IsEnabled = !busy && zapretState != ToolState.Running;
            dpi.Stop.IsEnabled = zapret.Stop.IsEnabled = dpi.Remove.IsEnabled = warp.Stop.IsEnabled = warp.Remove.IsEnabled = !busy;
        }

        // İki araç aynı trafiği değiştirince bağlantı bozulabilir.
        bool OtherIsRunning(ConnectionCard card)
        {
            var other = card != dpi && dpiState == ToolState.Running ? "GoodbyeDPI"
                : card != warp && warpState == ToolState.Running ? "Cloudflare WARP"
                : card != zapret && zapretState == ToolState.Running ? "Zapret" : null;
            if (other is not null) card.ShowMessage(UiLocalization.FormatKey("Conn_StopOther", other));
            return other is not null;
        }

        async Task Refresh()
        {
            var states = await Task.WhenAll(GoodbyeDpiService.QueryAsync(), WarpService.QueryAsync(), ZapretService.QueryAsync());
            (dpiState, warpState, zapretState) = (states[0], states[1], states[2]);
            dpiOurs = dpiState != ToolState.NotInstalled && GoodbyeDpiService.IsOurs;
            dpiPreset = dpiState == ToolState.NotInstalled ? -1 : GoodbyeDpiService.InstalledPreset;
            if (dpiPreset >= 0) dpi.Options.SelectedIndex = dpiPreset;
            else if (dpiState != ToolState.NotInstalled) dpi.Options.SelectedIndex = -1; // tanınmayan ayar
            else if (dpi.Options.SelectedIndex < 0)
                dpi.Options.SelectedIndex = System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName == "TR" ? 1 : 0;
            dpi.ShowState(dpiState);
            warp.ShowState(warpState);
            zapret.ShowState(zapretState);
            zapret.Start.Content = zapretState is ToolState.Running or ToolState.Stopped
                ? UiLocalization.TranslateKey("Conn_Start") : UiLocalization.TranslateKey("Conn_DownloadPage");
            if (dpiState != ToolState.NotInstalled && !dpiOurs) dpi.ShowMessage(UiLocalization.TranslateKey("Conn_DpiForeign"));
            var installed = SplitWireService.IsInstalled;
            split.ShowStatus(installed ? UiLocalization.TranslateKey("Conn_Installed") : UiLocalization.TranslateKey("Conn_NotInstalled"), false);
            split.Start.Content = installed ? UiLocalization.TranslateKey("Conn_Start") : UiLocalization.TranslateKey("Conn_DownloadPage");
            UpdateButtons();
        }

        async Task Run(ConnectionCard card, Func<Task<bool>> action)
        {
            if (busy) return;
            busy = true;
            UpdateButtons();
            card.ShowMessage(UiLocalization.TranslateKey("Conn_Working"));
            var ok = false;
            try { ok = await action(); }
            catch (Exception ex) { AppLog.Write("Bağlantı aracı işlemi tamamlanamadı.", ex); }
            busy = false;
            await Refresh();
            card.ShowMessage(ok ? UiLocalization.TranslateKey("Conn_Done") : UiLocalization.TranslateKey("Conn_SetupFailed"));
        }

        Action<int> Progress(ConnectionCard card)
        {
            var progress = new Progress<int>(percent => card.ShowMessage(percent < 100
                ? UiLocalization.FormatKey("Conn_Downloading", percent) : UiLocalization.TranslateKey("Conn_Working")));
            return percent => ((IProgress<int>)progress).Report(percent);
        }

        dpi.Options.SelectionChanged += (_, _) => UpdateButtons();
        warp.Options.SelectionChanged += (_, _) => UpdateButtons();

        dpi.Start.Click += async (_, _) =>
        {
            if (OtherIsRunning(dpi)) return;
            var preset = dpi.Options.SelectedIndex;
            if (dpiState == ToolState.NotInstalled)
            {
                if (Confirm(UiLocalization.TranslateKey("Conn_Confirm"), "GoodbyeDPI"))
                    await Run(dpi, () => GoodbyeDpiService.InstallAsync(preset, Progress(dpi)));
            }
            else await Run(dpi, () => GoodbyeDpiService.StartAsync(dpiOurs && preset >= 0 && preset != dpiPreset ? preset : null));
        };
        dpi.Stop.Click += async (_, _) => await Run(dpi, GoodbyeDpiService.StopAsync);
        dpi.Remove.Click += async (_, _) => await Run(dpi, GoodbyeDpiService.RemoveAsync);

        warp.Start.Click += async (_, _) =>
        {
            if (busy || OtherIsRunning(warp)) return;
            var dnsOnly = warp.Options.SelectedIndex == 1;
            var accept = !await WarpService.IsRegisteredAsync();
            if (accept && !Confirm(UiLocalization.TranslateKey("Conn_WarpConfirm"), "Cloudflare WARP")) return;
            await Run(warp, async () =>
            {
                if (!WarpService.IsInstalled && !await WarpService.InstallAsync(Progress(warp))) return false;
                if (!await WarpService.StartAsync(dnsOnly, accept)) return false;
                warpMode = dnsOnly ? 1 : 0;
                saveWarpMode(dnsOnly);
                return true;
            });
        };
        warp.Stop.Click += async (_, _) => await Run(warp, WarpService.StopAsync);
        // WARP başka amaçla da kullanılıyor olabilir; kaldırma Windows'un kendi listesinden yapılır.
        warp.Remove.Click += (_, _) => System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true });
        zapret.Start.Click += async (_, _) =>
        {
            if (zapretState != ToolState.Stopped)
            {
                if (!BypassTools.Open(ZapretService.DownloadPage)) zapret.ShowMessage(UiLocalization.TranslateKey("Conn_SetupFailed"));
            }
            else if (!OtherIsRunning(zapret)) await Run(zapret, ZapretService.StartAsync);
        };
        zapret.Stop.Click += async (_, _) => await Run(zapret, ZapretService.StopAsync);
        split.Start.Click += (_, _) =>
        {
            if (!SplitWireService.Open()) split.ShowMessage(UiLocalization.TranslateKey("Conn_SetupFailed"));
        };

        var results = ProfileFpsPanel.Text("", 13, "TextPrimary");
        var test = new W.Button { Content = UiLocalization.TranslateKey("Conn_Test"), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        test.Click += async (_, _) =>
        {
            test.IsEnabled = false;
            results.Text = UiLocalization.TranslateKey("Conn_Testing");
            // Sistemin kendi DNS ve bağlantısı sınansın diye ayrı, sade bir istemci.
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            var lines = await Task.WhenAll(AccessTargets.Select(url => TestAccessAsync(http, url)));
            results.Text = string.Join(Environment.NewLine, lines);
            test.IsEnabled = true;
        };

        var panel = new W.StackPanel { Margin = new Thickness(20) };
        results.Margin = new Thickness(0, 8, 0, 0);
        foreach (var child in new UIElement[]
                 {
                     test, results, dpi.Root, warp.Root, split.Root, zapret.Root,
                     ProfileFpsPanel.Text(UiLocalization.TranslateKey("Conn_Hint")),
                 })
            panel.Children.Add(child);
        ((FrameworkElement)panel.Children[^1]).Margin = new Thickness(0, 14, 0, 0);
        UpdateButtons();
        return (new W.ScrollViewer { Content = panel, VerticalScrollBarVisibility = W.ScrollBarVisibility.Auto }, Refresh);
    }
}
