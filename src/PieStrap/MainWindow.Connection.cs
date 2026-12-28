using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Roblox erişim testi ve kullanıcının önceden kurduğu GoodbyeDPI servisini başlatma/durdurma.</summary>
public partial class MainWindow
{
    private enum DpiState { NotInstalled, Stopped, Running, Unknown }

    private static readonly string[] AccessTargets =
        { "https://www.roblox.com", "https://apis.roblox.com", "https://setup.rbxcdn.com/version" };

    // Resmi ValdikSS sürümü. Hash sabittir: dosya değişirse kurulum durur.
    private const string DpiUrl =
        "https://github.com/ValdikSS/GoodbyeDPI/releases/download/0.2.3rc3/goodbyedpi-0.2.3rc3-2.zip";
    private const string DpiSha256 = "37f96b32d050dadcc930a639eba68e1ccd57ed5c04a5f77dfca908f01905a4c5";
    private const string DpiDns = "--dns-addr 77.88.8.8 --dns-port 1253 --dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253";

    private static string DpiInstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PieStrap-GoodbyeDPI");

    /// <summary>Yalnızca PieStrap'in kurduğu servis kaldırılabilir; kullanıcının kendi kurulumuna dokunulmaz.</summary>
    private static bool IsOurDpiService()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\GoodbyeDPI");
        return key?.GetValue("ImagePath") is string path &&
               path.Contains(DpiInstallDir + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> RunElevatedAsync(string script)
    {
        // Betik dosyaya yazılmaz: yönetici olarak çalışmadan önce değiştirilemesin.
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(
            "$ErrorActionPreference='Stop'\ntry {\n" + script + "\nexit 0 } catch { exit 1 }"));
        try
        {
            using var process = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -EncodedCommand " + encoded)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            })!;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (Win32Exception) { return false; } // yönetici onayı reddedildi
    }

    private static async Task<bool> InstallDpiAsync(bool turkey)
    {
        var temp = Path.Combine(Path.GetTempPath(), "piestrap-dpi-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            await File.WriteAllBytesAsync(temp, await AppHttp.Shared.GetByteArrayAsync(DpiUrl));
            var mode = turkey ? "-5 --set-ttl 5" : "-9";
            static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
            // Önce yönetici klasörüne kopyalanır, hash oradaki kopyada doğrulanır.
            return await RunElevatedAsync($$"""
                if (Get-Service GoodbyeDPI -ErrorAction SilentlyContinue) { throw 'exists' }
                $dir = {{Quote(DpiInstallDir)}}
                New-Item -ItemType Directory -Force $dir | Out-Null
                Copy-Item -LiteralPath {{Quote(temp)}} "$dir\dpi.zip" -Force
                if ((Get-FileHash "$dir\dpi.zip" -Algorithm SHA256).Hash -ne '{{DpiSha256}}') { throw 'hash' }
                Expand-Archive "$dir\dpi.zip" $dir -Force
                $arch = if ([Environment]::Is64BitOperatingSystem) { 'x86_64' } else { 'x86' }
                $exe = "$dir\goodbyedpi-0.2.3rc3-2\$arch\goodbyedpi.exe"
                New-Service -Name GoodbyeDPI -BinaryPathName "`"$exe`" {{mode}} {{DpiDns}}" -StartupType Automatic | Out-Null
                Start-Service GoodbyeDPI
                """);
        }
        catch (Exception ex) { AppLog.Write("GoodbyeDPI kurulamadı.", ex); return false; }
        finally { try { File.Delete(temp); } catch (IOException) { } }
    }

    private static Task<bool> RemoveDpiAsync() => RunElevatedAsync($$"""
        Stop-Service GoodbyeDPI -Force -ErrorAction SilentlyContinue
        & sc.exe delete GoodbyeDPI | Out-Null
        & sc.exe stop WinDivert | Out-Null
        Start-Sleep -Seconds 2
        Remove-Item -LiteralPath '{{DpiInstallDir.Replace("'", "''")}}' -Recurse -Force
        """);

    private static string ScPath => Path.Combine(Environment.SystemDirectory, "sc.exe");

    private static async Task<DpiState> QueryDpiAsync()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(ScPath, "query GoodbyeDPI")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            })!;
            var output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode == 1060) return DpiState.NotInstalled; // servis yok
            // Durum numarası Windows dilinden bağımsızdır: 1 = durdu, 4 = çalışıyor.
            if (System.Text.RegularExpressions.Regex.IsMatch(output, @":\s*4\s+RUNNING")) return DpiState.Running;
            if (System.Text.RegularExpressions.Regex.IsMatch(output, @":\s*1\s+STOPPED")) return DpiState.Stopped;
        }
        catch (Exception ex) { AppLog.Write("GoodbyeDPI durumu okunamadı.", ex); }
        return DpiState.Unknown;
    }

    private static async Task ControlDpiAsync(string action)
    {
        try
        {
            // Yönetici onayı yalnızca bu komut için istenir; PieStrap yükseltilmez.
            using var process = Process.Start(new ProcessStartInfo(ScPath, $"{action} GoodbyeDPI")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (process is not null) await process.WaitForExitAsync();
            await Task.Delay(1500);
        }
        catch (Win32Exception) { /* kullanıcı yönetici onayını reddetti */ }
    }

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

    private void NavConnection_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        static W.TextBlock Text(string value, double size = 13) => new()
        {
            Text = value, FontSize = size, TextWrapping = System.Windows.TextWrapping.Wrap,
            Margin = new System.Windows.Thickness(0, 4, 0, 4),
        };
        static W.Button Button(string key) => new()
        {
            Content = UiLocalization.TranslateKey(key), Padding = new System.Windows.Thickness(16, 8, 16, 8),
            Margin = new System.Windows.Thickness(0, 8, 8, 8),
        };

        var status = Text("...", 15);
        var results = Text("");
        var start = Button("Conn_Start");
        var stop = Button("Conn_Stop");
        var test = Button("Conn_Test");
        var buttons = new W.StackPanel { Orientation = W.Orientation.Horizontal };
        buttons.Children.Add(start);
        buttons.Children.Add(stop);
        var preset = new W.ComboBox { MinWidth = 220, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        preset.Items.Add(UiLocalization.TranslateKey("Conn_General"));
        preset.Items.Add(UiLocalization.TranslateKey("Conn_Turkey"));
        preset.SelectedIndex = System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName == "TR" ? 1 : 0;
        var install = Button("Conn_Install");
        var remove = Button("Conn_Remove");
        var setup = new W.StackPanel { Orientation = W.Orientation.Horizontal };
        setup.Children.Add(install);
        setup.Children.Add(remove);
        var panel = new W.StackPanel { Margin = new System.Windows.Thickness(20) };
        foreach (var child in new System.Windows.UIElement[]
                 { Text("GoodbyeDPI", 20), status, buttons, preset, setup, Text(UiLocalization.TranslateKey("Conn_Hint")), test, results })
            panel.Children.Add(child);
        test.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;

        async Task Refresh()
        {
            var state = await QueryDpiAsync();
            var key = state switch
            {
                DpiState.NotInstalled => "Conn_NotInstalled", DpiState.Running => "Conn_Running",
                DpiState.Stopped => "Conn_Stopped", _ => "Conn_Unknown",
            };
            status.Text = UiLocalization.TranslateKey(key);
            start.IsEnabled = state == DpiState.Stopped;
            stop.IsEnabled = state == DpiState.Running;
            install.IsEnabled = preset.IsEnabled = state == DpiState.NotInstalled;
            remove.IsEnabled = state != DpiState.NotInstalled && IsOurDpiService();
        }

        async Task Control(string action)
        {
            start.IsEnabled = stop.IsEnabled = false;
            await ControlDpiAsync(action);
            await Refresh();
        }

        async Task Setup(Func<Task<bool>> action)
        {
            start.IsEnabled = stop.IsEnabled = install.IsEnabled = remove.IsEnabled = false;
            results.Text = UiLocalization.TranslateKey("Conn_Working");
            var ok = await action();
            results.Text = ok ? UiLocalization.TranslateKey("Conn_Done") : UiLocalization.TranslateKey("Conn_SetupFailed");
            await Refresh();
        }

        install.Click += async (_, _) =>
        {
            var answer = System.Windows.MessageBox.Show(UiLocalization.TranslateKey("Conn_Confirm"), "GoodbyeDPI",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
            if (answer == System.Windows.MessageBoxResult.Yes)
                await Setup(() => InstallDpiAsync(preset.SelectedIndex == 1));
        };
        remove.Click += async (_, _) => await Setup(RemoveDpiAsync);
        start.Click += async (_, _) => await Control("start");
        stop.Click += async (_, _) => await Control("stop");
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

        var window = new System.Windows.Window
        {
            Title = UiLocalization.TranslateKey("Conn_Nav"), Owner = this, Width = 500, Height = 580,
            Background = Background, Foreground = Foreground, Content = new W.ScrollViewer { Content = panel },
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
        };
        window.Loaded += async (_, _) => await Refresh();
        window.ShowDialog();
    }
}
