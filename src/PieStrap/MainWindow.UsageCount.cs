using System.Windows;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Kaç kişinin PieStrap kullandığını sayma izni; bir kez sorulur.</summary>
public partial class MainWindow
{
    private bool _usageBusy;

    private async Task CountUsageAsync()
    {
        if (_usageBusy || !_settings.FirstRunCompleted) return;
        _usageBusy = true;
        try
        {
            // Oyunun önüne pencere çıkmasın; soru bir sonraki açılışa kalır.
            if (UsageCount.ShouldAsk(_settings) && IsVisible && WindowState != WindowState.Minimized && !IsRobloxProcessRunning())
            {
                _settings.ShareUsage = MessageBox.Show(this, UiLocalization.TranslateKey("Usage_Ask"), UiLocalization.TranslateKey("Usage_Title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, "Dlg_CountMe", "Dlg_No", UsagePromise()) == MessageBoxResult.Yes;
                SaveSettingsNow();
                ShowUsageCard();
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            if (await UsageCount.SendAsync(_settings, AppHttp.Shared, DateTime.UtcNow, ct: timeout.Token)) SaveSettingsNow();
        }
        catch (Exception ex) { AppLog.Write("Kullanım sayısı gönderilemedi.", ex); }
        finally { _usageBusy = false; }
    }

    /// <summary>"Hiçbir kullanıcı bilgisi alınmaz" kutusu; metnin arasında kaybolmasın diye ayrı durur.</summary>
    private static UIElement UsagePromise()
    {
        var shield = Glyph("\uEA18");
        shield.SetResourceReference(W.TextBlock.ForegroundProperty, "GoodBrush");
        shield.Margin = new Thickness(0, 0, 12, 0);
        W.DockPanel.SetDock(shield, W.Dock.Left);
        var text = new W.StackPanel
        {
            Children = { ProfileFpsPanel.Text(UiLocalization.TranslateKey("Usage_NoData"), 14, null, true), ProfileFpsPanel.Text(UiLocalization.TranslateKey("Usage_NoDataDetail")) },
        };
        var box = new W.Border { Padding = new Thickness(14, 10, 14, 10), BorderThickness = new Thickness(1), Child = new W.DockPanel { Children = { shield, text } } };
        box.SetResourceReference(W.Border.CornerRadiusProperty, "InnerRadius");
        box.SetResourceReference(W.Border.BackgroundProperty, "SubCardBrush");
        box.SetResourceReference(W.Border.BorderBrushProperty, "GoodBrush");
        return box;
    }

    /// <summary>Yalnızca "Hayır" diyenler görür; fikrini değiştiren buradan katılır.</summary>
    private void ShowUsageCard() => UsageCard.Visibility = UsageCount.CanJoinLater(_settings) ? Visibility.Visible : Visibility.Collapsed;

    private void CountMe_Click(object sender, RoutedEventArgs e)
    {
        _settings.ShareUsage = true;
        SaveSettingsNow();
        ShowUsageCard();
        SetStatus(UiLocalization.TranslateKey("Usage_Thanks"));
        _ = CountUsageAsync();
    }
}
