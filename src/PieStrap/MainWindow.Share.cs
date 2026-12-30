using System.Diagnostics;
using System.Windows;
using PieStrap.Services;

namespace PieStrap;

/// <summary>Tasarım paylaşma, ayar yedekleme ve bu dosyaları pencereye sürükleme.</summary>
public partial class MainWindow
{
    private static string TempDesigns => Path.Combine(AppPaths.BaseDir, "cache", "designs");
    private bool _sharing;

    private void InitSharing()
    {
        AllowDrop = true;
        PreviewDragOver += (_, e) =>
        {
            if (DroppedFile(e) is null) return;
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        };
        PreviewDrop += (_, e) =>
        {
            if (DroppedFile(e) is not { } file) return;
            e.Handled = true;
            // Bırakma işlemi bitmeden pencere açmak Gezgin'i bekletir.
            Dispatcher.BeginInvoke(async () =>
            {
                Activate();
                if (HasExtension(file, DesignPackage.Extension)) await ImportDesignAsync(file); else await RestoreBackupAsync(file);
            });
        };
    }

    private static bool HasExtension(string file, string extension) => Path.GetExtension(file).Equals(extension, StringComparison.OrdinalIgnoreCase);

    private static string? DroppedFile(System.Windows.DragEventArgs e) =>
        e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] { Length: 1 } files &&
        (HasExtension(files[0], DesignPackage.Extension) || HasExtension(files[0], SettingsBackup.Extension)) ? files[0] : null;

    // ---------- Tasarım ----------

    private async void ShareDesign_Click(object sender, RoutedEventArgs e)
    {
        if (ThemeService.UserFolder(_settings.Design) is not { } folder) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = UiLocalization.TranslateKey("Theme_Share"), FileName = Path.GetFileName(folder) + DesignPackage.Extension, DefaultExt = DesignPackage.Extension,
            Filter = $"{UiLocalization.TranslateKey("Theme_PackageType")}|*{DesignPackage.Extension}",
        };
        if (dialog.ShowDialog(this) != true) return;
        await ShareAsync(async () =>
        {
            await Task.Run(() => DesignPackage.Export(folder, dialog.FileName));
            SetStatusKey("Theme_Shared", Path.GetFileName(dialog.FileName));
            ShowInFolder(dialog.FileName);
        });
    }

    private async void ImportDesign_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiLocalization.TranslateKey("Theme_Import"), Filter = $"{UiLocalization.TranslateKey("Theme_PackageType")}|*{DesignPackage.Extension}",
        };
        if (dialog.ShowDialog(this) == true) await ImportDesignAsync(dialog.FileName);
    }

    private Task ImportDesignAsync(string file) => ShareAsync(async () =>
    {
        var design = await Task.Run(() => DesignPackage.Unpack(file, TempDesigns));
        try
        {
            if (!AskToAdd(design)) return;
            var id = await Task.Run(() => DesignPackage.Install(design));
            WatchThemes();
            SelectDesign(id);
            ShowPage(PageAppearance);
            SetStatusKey("Theme_Imported", design.Name);
        }
        finally { DesignPackage.Discard(design.Folder); }
    });

    private bool AskToAdd(UnpackedDesign design)
    {
        var text = design.Design.Author.Length > 0 ? UiLocalization.FormatKey("Theme_ImportBy", design.Design.Author) : "";
        if (design.Problems.FirstOrDefault(p => p.Kind == ThemeProblemKind.FontMissing) is { } font) text += "\n" + UiLocalization.FormatKey("Theme_Font", font.Detail);
        if (design.Problems.FirstOrDefault(p => p.Kind == ThemeProblemKind.ImageMissing) is { } image) text += "\n" + UiLocalization.FormatKey("Theme_Image", image.Detail);
        if (design.Design.MediaFiles.Any(Scenes.WallpaperView.IsVideo)) text += "\n" + UiLocalization.TranslateKey("Theme_ImportVideo");
        var preview = new System.Windows.Controls.Viewbox { Width = 312, Child = DesignPreview.Window(design.Design, design.Folder), HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        return MessageBox.Show(this, text.Trim() + "\n\n" + UiLocalization.TranslateKey("Theme_ImportAsk"), design.Name, MessageBoxButton.YesNo, MessageBoxImage.Question, "Dlg_Add", content: preview) == MessageBoxResult.Yes;
    }

    // ---------- Yedek ----------

    private async void CreateBackup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = UiLocalization.TranslateKey("Backup_Create"), FileName = $"PieStrap {DateTime.Now:yyyy-MM-dd}{SettingsBackup.Extension}", DefaultExt = SettingsBackup.Extension,
            Filter = $"{UiLocalization.TranslateKey("Backup_Type")}|*{SettingsBackup.Extension}",
        };
        if (dialog.ShowDialog(this) != true) return;
        await ShareAsync(async () =>
        {
            var copy = SettingsBackup.Portable(_settings); // arka planda yazılırken ayarlar değişebilir
            await Task.Run(() => SettingsBackup.Create(copy, dialog.FileName));
            SetStatusKey("Backup_Created", Path.GetFileName(dialog.FileName));
            ShowInFolder(dialog.FileName);
        });
    }

    private async void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiLocalization.TranslateKey("Backup_Restore"), Filter = $"{UiLocalization.TranslateKey("Backup_Type")}|*{SettingsBackup.Extension}",
        };
        if (dialog.ShowDialog(this) == true) await RestoreBackupAsync(dialog.FileName);
    }

    private Task RestoreBackupAsync(string file) => ShareAsync(async () =>
    {
        var title = UiLocalization.TranslateKey("Backup_Restore");
        // Açık oyunun süresi ve sürmekte olan kurulum yarıda kalmasın: uygulama yeniden açılacak.
        if (_robloxRunning || _operationCts is not null)
        {
            MessageBox.Show(this, UiLocalization.TranslateKey("Backup_CloseRoblox"), title);
            return;
        }
        var backup = await Task.Run(() => SettingsBackup.Read(file));
        var text = UiLocalization.FormatKey("Backup_Summary", $"{backup.CreatedUtc.ToLocalTime():dd.MM.yyyy HH:mm}", backup.AppVersion,
            backup.Settings.FastFlagProfiles?.Count ?? 0, backup.Settings.FavoritePlaceIds?.Count ?? 0, backup.Designs.Count) + "\n\n" + UiLocalization.TranslateKey("Backup_RestoreAsk");
        if (MessageBox.Show(this, text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Restore") != MessageBoxResult.Yes) return;

        var before = SettingsBackup.Portable(_settings);
        await Task.Run(() => SettingsBackup.CreateAutomatic(before, Path.Combine(AppPaths.BaseDir, "Backups")));
        var design = _settings.Design;
        if (backup.Designs.Count > 0)
        {
            // Kullanılan arka plan dosyası bırakılsın.
            _settings.Design = ThemeService.DefaultId;
            ApplyAppearance();
            _themeWatcher?.Dispose();
            _themeWatcher = null;
            await Task.Delay(300);
            try { await Task.Run(() => SettingsBackup.RestoreDesigns(file)); }
            catch
            {
                _settings.Design = design;
                WatchThemes();
                ApplyAppearance();
                throw;
            }
        }
        _settingsSaveDebounce.Stop();
        _settingsService.SaveLast(SettingsBackup.Merge(backup.Settings, _settings));
        ((App)Application.Current).Restart();
    });

    // ---------- Ortak ----------

    private async Task ShareAsync(Func<Task> work)
    {
        if (_sharing) return;
        _sharing = true;
        try { await work(); }
        catch (PackageException ex)
        {
            MessageBox.Show(this, ex.Problem switch
            {
                PackageProblem.TooBig => UiLocalization.TranslateKey("Share_TooBig"),
                PackageProblem.NewerVersion => UiLocalization.TranslateKey("Share_Newer"),
                _ => UiLocalization.TranslateKey("Share_NotAPackage"),
            }, UiLocalization.TranslateKey("Share_Failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex) { ShowError("Dosya işlenemedi", "Hata", ex); }
        finally { _sharing = false; }
    }

    private static void ShowInFolder(string file)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { AppLog.Write("Klasör açılamadı.", ex); }
    }
}
