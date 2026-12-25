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
            CustomDeathSoundCheck.IsChecked = _settings.EnableCustomDeathSound;
            CustomCursorCheck.IsChecked = _settings.EnableCustomCursor;
            CustomFontCheck.IsChecked = _settings.EnableCustomFont;
            UpdateModPathLabels();
            RefreshModPacksList();
        }
        finally
        {
            _loading = prev;
        }
    }

    private void UpdateModPathLabels()
    {
        CustomDeathSoundPathText.Text = string.IsNullOrWhiteSpace(_settings.CustomDeathSoundPath)
            ? UiLocalization.TranslateKey("Mods_NoFileSelected")
            : Path.GetFileName(_settings.CustomDeathSoundPath);
        CustomCursorPathText.Text = string.IsNullOrWhiteSpace(_settings.CustomCursorPath)
            ? UiLocalization.TranslateKey("Mods_NoFileSelected")
            : Path.GetFileName(_settings.CustomCursorPath);
        CustomFontPathText.Text = string.IsNullOrWhiteSpace(_settings.CustomFontPath)
            ? UiLocalization.TranslateKey("Mods_NoFileSelected")
            : Path.GetFileName(_settings.CustomFontPath);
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

    private void ModSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.EnableCustomDeathSound = CustomDeathSoundCheck.IsChecked == true;
        _settings.EnableCustomCursor = CustomCursorCheck.IsChecked == true;
        _settings.EnableCustomFont = CustomFontCheck.IsChecked == true;
        SaveSettingsNow();
    }

    private void PickDeathSound_Click(object sender, RoutedEventArgs e)
    {
        var path = PickAssetFile(UiLocalization.TranslateKey("Mods_PickDeathSound"), "Ogg Vorbis (*.ogg)|*.ogg");
        if (path is null) return;
        _settings.CustomDeathSoundPath = path;
        _settings.EnableCustomDeathSound = true;
        CustomDeathSoundCheck.IsChecked = true;
        UpdateModPathLabels();
        SaveSettingsNow();
    }

    private void PickCursor_Click(object sender, RoutedEventArgs e)
    {
        var path = PickAssetFile(UiLocalization.TranslateKey("Mods_PickCursor"), "PNG (*.png)|*.png");
        if (path is null) return;
        _settings.CustomCursorPath = path;
        _settings.EnableCustomCursor = true;
        CustomCursorCheck.IsChecked = true;
        UpdateModPathLabels();
        SaveSettingsNow();
    }

    private void PickFont_Click(object sender, RoutedEventArgs e)
    {
        var path = PickAssetFile(UiLocalization.TranslateKey("Mods_PickFont"), "Font (*.ttf;*.otf)|*.ttf;*.otf");
        if (path is null) return;
        _settings.CustomFontPath = path;
        _settings.EnableCustomFont = true;
        CustomFontCheck.IsChecked = true;
        UpdateModPathLabels();
        SaveSettingsNow();
    }

    private void ClearDeathSound_Click(object sender, RoutedEventArgs e)
    {
        _settings.CustomDeathSoundPath = null;
        _settings.EnableCustomDeathSound = false;
        CustomDeathSoundCheck.IsChecked = false;
        UpdateModPathLabels();
        SaveSettingsNow();
    }

    private void ClearCursor_Click(object sender, RoutedEventArgs e)
    {
        _settings.CustomCursorPath = null;
        _settings.EnableCustomCursor = false;
        CustomCursorCheck.IsChecked = false;
        UpdateModPathLabels();
        SaveSettingsNow();
    }

    private void ClearFont_Click(object sender, RoutedEventArgs e)
    {
        _settings.CustomFontPath = null;
        _settings.EnableCustomFont = false;
        CustomFontCheck.IsChecked = false;
        UpdateModPathLabels();
        SaveSettingsNow();
    }

    private void ModPackCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not System.Windows.Controls.CheckBox { Tag: string packName } cb)
            return;

        _settings.EnabledModPacks ??= new();
        _settings.EnabledModPacks.RemoveAll(x => string.Equals(x, packName, StringComparison.OrdinalIgnoreCase));
        if (cb.IsChecked == true)
            _settings.EnabledModPacks.Add(packName);
        SaveSettingsNow();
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

    private void RestoreModsNow_Click(object sender, RoutedEventArgs e)
    {
        if (Process.GetProcessesByName("RobloxPlayerBeta").Length > 0)
        {
            SetStatusKey("Status_ModsCloseRobloxFirst");
            return;
        }

        var exe = new RobloxVersionService(AppHttp.Shared, InstallRoot).GetInstalledExecutablePath();
        if (exe is null)
        {
            SetStatusKey("Status_ModsNoInstall");
            return;
        }

        _modService.RestoreAllMods(Path.GetDirectoryName(exe)!);
        SetStatusKey("Status_ModsRestored");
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
