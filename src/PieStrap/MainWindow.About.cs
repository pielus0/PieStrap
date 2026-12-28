using System.Diagnostics;
using PieStrap.Services;

namespace PieStrap;

public partial class MainWindow
{
    private void AboutVersion_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBlock text)
            text.Text = "v" + typeof(App).Assembly.GetName().Version?.ToString(3);
    }

    private void AboutLink_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is not System.Windows.FrameworkElement { Tag: string url }) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { AppLog.Write("Bağlantı açılamadı.", ex); }
    }
}
