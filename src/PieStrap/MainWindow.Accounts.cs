using System.Windows;
using PieStrap.Services;

namespace PieStrap;

public partial class MainWindow
{
    private AccountBrowserWindow? _accountWindow;

    private async void AddAccount_Click(object sender, RoutedEventArgs e)
    {
        if (!_settings.SaveAccountNames)
        {
            SetStatus("Önce kullanıcı adlarını kaydetme seçeneğini aç.");
            return;
        }
        if (_settings.SavedAccountNames.Count >= SavedAccountNames.Maximum)
        {
            SetStatus("En fazla beş kullanıcı adı kaydedebilirsin.");
            return;
        }

        var pendingDir = AccountSessions.PendingDirectory();
        try
        {
            _accountWindow?.Close();
            _accountWindow = AccountBrowserWindow.ForNewAccount(pendingDir, name => OnAccountDetectedAsync(name, pendingDir));
            await _accountWindow.OpenAsync();
        }
        catch (Exception ex)
        {
            _accountWindow?.Close();
            _accountWindow = null;
            _ = AccountSessions.DeleteAsync(pendingDir);
            ShowError("Roblox hesabı eklenemedi", "Hata", ex);
        }
    }

    private async Task OnAccountDetectedAsync(string detectedName, string pendingDir)
    {
        _accountWindow?.Close();
        _accountWindow = null;

        if (!SavedAccountNames.TryAdd(_settings.SavedAccountNames, detectedName, out var name, out var error))
        {
            SetStatus(error);
            await AccountSessions.DeleteAsync(pendingDir);
            return;
        }

        if (!await AccountSessions.MoveAsync(pendingDir, AccountSessions.DirectoryFor(name)))
        {
            _settings.SavedAccountNames.Remove(name);
            await AccountSessions.DeleteAsync(pendingDir);
            SetStatus("Hesap oturumu kaydedilemedi. PieStrap'i kapatıp tekrar dene.");
            return;
        }

        RefreshAccountProfilesUi();
        SaveSettingsNow();
        SetStatusKey("Status_AccountNameSaved", name);
    }

    private void SelectAccount(string name)
    {
        // Roblox'taki değişiklik henüz görülmediyse önce o işlensin; sonradan bu seçimi ezmesin.
        FollowRobloxAccount(RobloxAccount.ReadName(RobloxAccount.DefaultFile));
        _settings.SelectedAccountName = name;
        BuildAccountCards();
        ShowLaunchAccount();
        SaveSettingsNow();
    }

    /// <summary>Roblox uygulamasını, verilen oyunu veya oyunun belli bir sunucusunu bu hesapla açar.</summary>
    private async Task OpenAccountAsync(string name, string? placeId = null, string? jobId = null)
    {
        if (_operationCts is not null)
        {
            SetStatus("Başka bir işlem sürüyor; bitince tekrar Oyna'ya bas.");
            return;
        }
        SetStatusKey("Acc_Opening", name);
        try
        {
            _accountWindow?.Close();
            _accountWindow = AccountBrowserWindow.ForAccount(name, placeId, jobId, uri => LaunchFromAccount(name, uri), reason =>
                SetStatusKey(reason == AccountBrowserWindow.FallbackReason.SignedOut ? "Acc_SignedOut" : "Acc_UseSite", name));
            await _accountWindow.OpenAsync();
        }
        catch (Exception ex)
        {
            _accountWindow?.Close();
            _accountWindow = null;
            ShowError("Roblox hesabı açılamadı", "Hata", ex);
        }
    }

    private async void LaunchFromAccount(string name, string uri)
    {
        if (_operationCts is not null)
        {
            SetStatus("Başka bir işlem sürüyor; bitince tekrar Oyna'ya bas.");
            return;
        }
        _openedAccount = name;
        ShowFromTray();
        await LaunchAsync(uri, RobloxLauncher.TryGetPlaceId(uri, out var placeId) ? placeId : null);
    }

    private async Task DeleteAccountSessionAsync(string directory)
    {
        _accountWindow?.Close();
        _accountWindow = null;
        StopCountryLookup(); // aynı klasörü kullanıyor olabilir
        if (!await AccountSessions.DeleteAsync(directory))
            MessageBox.Show(this,
                UiLocalization.Translate("Oturum verisi silinemedi. PieStrap'i kapatıp bu klasörü elle sil:") + "\n" + directory);
    }
}
