using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace PieStrap.Setup;

/// <summary>Uygulamanın indirdiği güncelleme: soru sormadan aynı klasöre kurar ve yeni sürümü açar.</summary>
public partial class MainWindow
{
    private const string ProductComponent = "{3F64A1EC-96F4-44F0-B3D8-65F09A93EAB1}"; // PieStrap.Product.wxs, PieStrapExecutable
    private const int InstalledLocally = 3;

    /// <summary>Güncelleme sırasında güncellenen PieStrap.exe; normal kurulumda null.</summary>
    private string? _updating;

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern int MsiLocateComponent(string component, StringBuilder path, ref int length);

    /// <summary>
    /// PieStrap kurulumu yalnızca güncellerken kendi "updates" klasörüne indirir. Eski sürümler de oraya indirip
    /// parametresiz açtığı için güncelleme olduğu buradan anlaşılır.
    /// </summary>
    private void InitUpdate()
    {
        var updates = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PieStrap", "updates");
        var here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        if (!string.Equals(here, updates, StringComparison.OrdinalIgnoreCase) || InstalledExe() is not { } exe) return;

        _updating = exe;
        InstallPathBox.Text = Path.GetDirectoryName(exe);
        DesktopShortcutToggle.IsChecked = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PieStrap.lnk"));
        StartMenuShortcutToggle.IsChecked = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PieStrap", "PieStrap.lnk"));

        Steps.Visibility = Visibility.Collapsed;
        OpenBackdrop();
        BackdropDim.Opacity = 0.68;
        SwapPage(2);
        ContentRendered += async (_, _) => await InstallAsync();
    }

    /// <summary>Windows Installer'ın kurduğu PieStrap.exe; kurulu değilse null.</summary>
    private static string? InstalledExe()
    {
        var length = 1024;
        var path = new StringBuilder(length);
        return MsiLocateComponent(ProductComponent, path, ref length) == InstalledLocally && File.Exists(path.ToString()) ? path.ToString() : null;
    }

    /// <summary>Çalışan exe yazmaya açılamaz; eski sürüm kapanınca açılır. Kapanmazsa Windows Installer kapatır.</summary>
    private static async Task WaitUntilClosedAsync(string exe)
    {
        for (var i = 0; i < 100; i++)
        {
            try { using (File.Open(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return; }
            catch (FileNotFoundException) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
        }
    }

    /// <summary>Yeni sürümün penceresi gelene kadar bekler; arada boş masaüstü kalmaz.</summary>
    private static async Task OpenUpdatedAsync(string exe)
    {
        using (var process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }))
            for (var i = 0; process is not null && i < 100; i++)
            {
                process.Refresh();
                if (process.HasExited || process.MainWindowHandle != IntPtr.Zero) break;
                await Task.Delay(100);
            }
    }
}
