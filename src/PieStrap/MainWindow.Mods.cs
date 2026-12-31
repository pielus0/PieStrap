using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using PieStrap.Services;

namespace PieStrap;

public partial class MainWindow
{
    private readonly ModService _modService = new();

    private sealed record ModPackRow(string Name, string FileCountText, bool Enabled);

    private void InitModsUi()
    {
        _settings.EnabledModPacks ??= new();
        var prev = _loading;
        _loading = true;
        try
        {
            RefreshModPacksList();
        }
        finally
        {
            _loading = prev;
        }
    }

    /// <summary>Dosya modları Roblox'un kurallarına aykırıdır; ilk açılışta sorulur. Vazgeçilirse kutular eski haline döner.</summary>
    private bool AcceptModRisk()
    {
        if (_settings.ModRiskAccepted) return true;
        if (MessageBox.Show(this, UiLocalization.TranslateKey("Mods_RiskConfirm"), UiLocalization.TranslateKey("Mods_FilesTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_TurnOn") == MessageBoxResult.Yes)
            return _settings.ModRiskAccepted = true;
        InitModsUi();
        return false;
    }

    private void RefreshModPacksList()
    {
        if (ModPacksList is null || ModPacksEmptyText is null) return;
        var packs = _modService.ListModPacks(_settings)
            .Select(p => new ModPackRow(
                p.Name,
                UiLocalization.FormatKey("Mods_FileCount", p.FileCount),
                p.Enabled))
            .ToList();
        ModPacksList.ItemsSource = packs;
        ModPacksEmptyText.Visibility = packs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ModPackCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not System.Windows.Controls.CheckBox { Tag: string packName } cb)
            return;

        if (cb.IsChecked == true && !AcceptModRisk()) return;
        _settings.EnabledModPacks ??= new();
        _settings.EnabledModPacks.RemoveAll(x => string.Equals(x, packName, StringComparison.OrdinalIgnoreCase));
        if (cb.IsChecked == true)
            _settings.EnabledModPacks.Add(packName);
        SaveSettingsNow();
        SetStatusKey("Status_ModsNextLaunch");
    }

    private void OpenModsFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_modService.ModsRoot);
            Process.Start(new ProcessStartInfo(_modService.ModsRoot) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError("Mod klasörü açılamadı", "Hata", ex);
        }
    }

    private void RefreshModPacks_Click(object sender, RoutedEventArgs e)
    {
        RefreshModPacksList();
        SetStatusKey("Status_ModsRefreshed");
    }

    /// <summary>Bütün dosya modlarını kapatır. Seçilmiş dosyalar unutulmaz, yeniden açmak tek tıktır.</summary>
    private void RestoreModsNow_Click(object sender, RoutedEventArgs e)
    {
        _settings.SkyDesign = null;
        _settings.EnableCustomCursor = _settings.EnableCustomDeathSound = _settings.EnableCustomFont = false;
        _settings.EnabledModPacks = new();
        SaveSettingsNow();
        InitModsUi();
        SyncFileMods();
        // Oyun açıkken dosyalara dokunulmaz; sonraki açılışta kendiliğinden aslına döner.
        if (Process.GetProcessesByName("RobloxPlayerBeta").Length > 0) { SetStatusKey("Status_ModsNextLaunch"); return; }
        var exe = new RobloxVersionService(AppHttp.Shared, InstallRoot).GetInstalledExecutablePath();
        var restored = exe is null || _modService.RestoreAllMods(Path.GetDirectoryName(exe)!);
        SetStatusKey(restored ? "Status_ModsRestored" : "Status_ModsRestoreLater");
    }

    private string? PickAssetFile(string title, string filter)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }
}
