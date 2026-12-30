using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using PieStrap.Models;
using PieStrap.Services;

namespace PieStrap;

// FastFlag sekmesi: kartlı "Ayarlar" sayfası + tablolu "Düzenleyici".
// Tek veri kaynağı _settings.FastFlags'tir; kartlar ve tablo aynı sözlüğü okur/yazar, bu yüzden hep tutarlıdır.
public partial class MainWindow
{
    private readonly ObservableCollection<FlagRow> _flagRows = new();
    private ICollectionView? _flagView;
    private bool _isEditingFlagCell;
    private static readonly Regex FlagNameRegex = new(@"^[A-Za-z][A-Za-z0-9_]{2,127}$");

    private const string GrassKey = "FIntGrassMovementReducedMotionFactor";
    private const string FrmKey = "DFIntDebugFRMQualityLevelOverride";
    private const string MsaaKey = "FIntDebugForceMSAASamples";
    private const string TextureOnKey = "DFFlagTextureQualityOverrideEnabled";
    private const string TextureLevelKey = "DFIntTextureQualityOverride";
    private const string DpiKey = "DFFlagDisableDPIScale";
    private const string AltEnterKey = "FFlagHandleAltEnterFullscreenManually";
    private const string SkyGrayKey = "FFlagDebugSkyGray";
    private const string VoxelizerKey = "DFFlagDebugPauseVoxelizer";
    private const string D3D11Key = "FFlagDebugGraphicsPreferD3D11";
    private const string VulkanKey = "FFlagDebugGraphicsPreferVulkan";
    private const string OpenGlKey = "FFlagDebugGraphicsPreferOpenGL";
    private static readonly string[] CsgKeys =
    {
        "DFIntCSGLevelOfDetailSwitchingDistance",
        "DFIntCSGLevelOfDetailSwitchingDistanceL12",
        "DFIntCSGLevelOfDetailSwitchingDistanceL23",
        "DFIntCSGLevelOfDetailSwitchingDistanceL34",
    };
    private static readonly long[] MsaaValues = { 1, 2, 4, 8 };

    // ---------- Başlatma ----------

    private void InitFlagsUi()
    {
        // settings.json'dan gelen JsonElement değerleri düz bool/long değerlere çevrilir.
        _settings.FastFlags = _fastFlagService.Normalize(_settings.FastFlags);
        _settings.FastFlagProfiles ??= new();
        _settings.DisabledFastFlagProfiles ??= new();
        if (_settings.FastFlagProfiles.Count == 0)
            _settings.FastFlagProfiles[_settings.ActiveFastFlagProfile] = new(_settings.FastFlags);
        foreach (var key in _settings.FastFlagProfiles.Keys.ToList())
        {
            _settings.FastFlagProfiles[key] = _fastFlagService.Normalize(_settings.FastFlagProfiles[key]);
            _settings.DisabledFastFlagProfiles[key] = _settings.DisabledFastFlagProfiles.GetValueOrDefault(key, new())
                .Where(_settings.FastFlagProfiles[key].ContainsKey).Distinct(StringComparer.Ordinal).ToList();
        }
        if (FastFlagService.RemoveBuiltInGameProfiles(_settings))
            SaveSettingsNow();

        _flagView = CollectionViewSource.GetDefaultView(_flagRows);
        _flagView.Filter = o => o is FlagRow r &&
            (string.IsNullOrWhiteSpace(FlagSearchBox.Text) ||
             r.Name.Contains(FlagSearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            (FlagFilterBox.SelectedIndex == 0 || FlagFilterBox.SelectedIndex < 0 ||
             (FlagFilterBox.SelectedIndex == 1 && r.Allowed) ||
             (FlagFilterBox.SelectedIndex == 2 && !r.Allowed));
        FlagsGrid.ItemsSource = _flagView;

        RefreshFlagProfileList();
        RefreshFlagPresetsList();

        foreach (var name in FastFlagService.AllowedFlags.OrderBy(x => x, StringComparer.Ordinal))
            AllowedFlagPicker.Items.Add(name);

        AllowedFlagsText.Text = string.Join(Environment.NewLine,
            FastFlagService.Defaults.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"{kv.Key} = {FastFlagService.FormatValue(kv.Value)}"));

        RefreshFlagRows();
        SyncFlagControls();
    }

    // ---------- Kayıt / tablo ----------

    private void PersistFlags(bool debounce = false)
    {
        _settings.DisabledFastFlagProfiles[_settings.ActiveFastFlagProfile] = new(GetActiveDisabledFlags());
        _settings.FastFlagProfiles[_settings.ActiveFastFlagProfile] = new(_settings.FastFlags);
        if (debounce) QueueSettingsSave(); else SaveSettingsNow();
        UpdateFlagCount();
        RefreshProfileDiff();
    }

    private sealed record FlagPresetItem(string Id, string Title, string Description, string FlagCountText, bool Applied);

    private sealed record FlagDiffRowItem(string Key, string LeftDisplay, string RightDisplay, string KindLabel, System.Windows.Media.Brush KindBrush);

    private (string? Applied, string Language) _shownPreset;

    private void RefreshFlagPresetsList()
    {
        if (FlagPresetsList is null) return;
        var applied = _fastFlagService.AppliedPreset(_settings, _settings.ActiveFastFlagProfile)?.Id;
        UndoPresetButton.Visibility = _settings.FlagsBeforePreset?.ContainsKey(_settings.ActiveFastFlagProfile) == true ? Visibility.Visible : Visibility.Collapsed;
        var shown = (applied, UiLocalization.Culture.Name);
        if (FlagPresetsList.ItemsSource is not null && shown == _shownPreset) return; // kaydırıcı sürüklenirken liste boşuna yenilenmesin
        _shownPreset = shown;
        FlagPresetsList.ItemsSource = FastFlagService.Presets
            .Select(p => new FlagPresetItem(
                p.Id,
                UiLocalization.TranslateKey(p.TitleKey),
                UiLocalization.TranslateKey(p.DescriptionKey),
                UiLocalization.FormatKey("FlagPreset_Count", p.Flags.Count), p.Id == applied))
            .ToList();
    }

    private void ApplyFlagPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string presetId }) return;
        var profile = _settings.ActiveFastFlagProfile;
        var before = new Dictionary<string, object>(_settings.FastFlags);
        if (!_fastFlagService.ApplyPreset(_settings, profile, presetId)) return;
        ShowChangedFlags();
        var titleKey = FastFlagService.Presets.FirstOrDefault(p => p.Id == presetId)?.TitleKey ?? presetId;
        SetStatusKey("Status_PresetApplied", UiLocalization.TranslateKey(titleKey), UiLocalization.ProfileName(profile), ChangedFlags(before));
        ShowPresetResult();
    }

    private void UndoFlagPreset_Click(object sender, RoutedEventArgs e)
    {
        var profile = _settings.ActiveFastFlagProfile;
        var before = new Dictionary<string, object>(_settings.FastFlags);
        if (!_fastFlagService.UndoPreset(_settings, profile)) return;
        ShowChangedFlags();
        SetStatusKey("Status_PresetUndone", UiLocalization.ProfileName(profile), ChangedFlags(before));
        ShowPresetResult();
    }

    private int ChangedFlags(Dictionary<string, object> before) => before.Keys.Union(_settings.FastFlags.Keys).Count(key =>
        !before.TryGetValue(key, out var was) || !_settings.FastFlags.TryGetValue(key, out var now) ||
        FastFlagService.FormatValue(was) != FastFlagService.FormatValue(now));

    /// <summary>Alttaki durum satırı kolay kaçırılır; sonuç düğmelerin yanında da yazar.</summary>
    private void ShowPresetResult()
    {
        FlagPresetResult.Text = StatusText.Text;
        FlagPresetResult.Visibility = Visibility.Visible;
    }

    private void ShowChangedFlags()
    {
        SaveSettingsNow();
        RefreshFlagRows();
        SyncFlagControls();
        RefreshProfileDiff();
    }

    private void CompareProfiles_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        RefreshProfileDiff();
    }

    private void RefreshProfileDiff()
    {
        if (CompareLeftProfileBox is null || CompareRightProfileBox is null || FlagDiffGrid is null || FlagDiffSummaryText is null)
            return;
        if (CompareLeftProfileBox.SelectedItem is not string left || CompareRightProfileBox.SelectedItem is not string right)
        {
            FlagDiffGrid.ItemsSource = null;
            FlagDiffSummaryText.Text = string.Empty;
            return;
        }

        var diffs = _fastFlagService.CompareProfiles(_settings, left, right);
        FlagDiffSummaryText.Text = diffs.Count == 0
            ? UiLocalization.TranslateKey("FlagCompare_Identical")
            : UiLocalization.FormatKey("FlagCompare_DiffCount", diffs.Count);

        FlagDiffGrid.ItemsSource = diffs.Select(d =>
        {
            var leftStr = d.LeftValue is null ? "—" : (d.LeftEnabled ? d.LeftValue : $"{d.LeftValue} ({UiLocalization.TranslateKey("FlagCompare_Disabled")})");
            var rightStr = d.RightValue is null ? "—" : (d.RightEnabled ? d.RightValue : $"{d.RightValue} ({UiLocalization.TranslateKey("FlagCompare_Disabled")})");
            var (kindLabel, brushKey) = d.Kind switch
            {
                FastFlagService.FastFlagDiffKind.Added => (UiLocalization.TranslateKey("FlagCompare_Added"), "GoodBrush"),
                FastFlagService.FastFlagDiffKind.Removed => (UiLocalization.TranslateKey("FlagCompare_Removed"), "BadBrush"),
                _ => (UiLocalization.TranslateKey("FlagCompare_Changed"), "WarnBrush"),
            };
            return new FlagDiffRowItem(d.Key, leftStr, rightStr, kindLabel, (System.Windows.Media.SolidColorBrush)FindResource(brushKey));
        }).ToList();
    }

    /// <summary>Dil değişince FastFlags sayfasında kendiliğinden çevrilmeyen yazılar.</summary>
    private void RefreshFlagTexts()
    {
        // Tablo sütunları arayüz ağacında olmadığı için kaynak değişikliğini duymaz.
        foreach (var column in FlagsGrid.Columns.Concat(FlagDiffGrid.Columns))
            if (column.Header is string { Length: > 0 } header) column.Header = UiLocalization.Translate(header);
        RenameProfilePanel.Visibility = Visibility.Collapsed;
        FlagPresetResult.Visibility = Visibility.Collapsed;
        RefreshFlagProfileList();
        RefreshFlagPresetsList();
        RefreshFlagRows();
    }

    private void RefreshFlagRows()
    {
        _flagRows.Clear();
        var disabled = GetActiveDisabledFlags();
        foreach (var kv in _settings.FastFlags.OrderBy(k => k.Key, StringComparer.Ordinal))
            _flagRows.Add(new FlagRow(kv.Key, kv.Value, !disabled.Contains(kv.Key, StringComparer.Ordinal), OnFlagRowEdited));
        UpdateFlagCount();
    }

    private List<string> GetActiveDisabledFlags()
    {
        _settings.DisabledFastFlagProfiles ??= new();
        if (!_settings.DisabledFastFlagProfiles.TryGetValue(_settings.ActiveFastFlagProfile, out var disabled) || disabled is null)
        {
            disabled = new();
            _settings.DisabledFastFlagProfiles[_settings.ActiveFastFlagProfile] = disabled;
        }
        return disabled;
    }

    private void UpdateFlagCount()
    {
        var total = _settings.FastFlags.Count;
        var effective = _settings.FastFlags.Keys.Count(k => FastFlagService.AllowedFlags.Contains(k));
        FlagCountText.Text = UiLocalization.FormatKey("Status_FlagCount", total, effective);
        ClearIgnoredFlagsButton.IsEnabled = total > effective;
        RefreshFlagPresetsList();
    }

    private void OnFlagRowEdited(FlagRow row)
    {
        _settings.FastFlags[row.Name] = row.Value;
        var disabled = GetActiveDisabledFlags();
        if (row.Enabled) disabled.RemoveAll(name => string.Equals(name, row.Name, StringComparison.Ordinal));
        else if (!disabled.Contains(row.Name, StringComparer.Ordinal)) disabled.Add(row.Name);
        PersistFlags();
        SyncFlagControls();
        if (!row.Allowed) SetStatusKey("Status_FlagIgnored", row.Name);
    }

    private void FlagSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        _flagView?.Refresh();

    private void FlagFilter_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        _flagView?.Refresh();

    // ---------- Kartlar <-> sözlük ----------

    private static long? AsLong(Dictionary<string, object> f, string key)
    {
        if (!f.TryGetValue(key, out var v)) return null;
        return v switch { long l => l, int i => (long)i, double d => (long)d, _ => (long?)null };
    }

    private static bool? AsBool(Dictionary<string, object> f, string key)
    {
        if (!f.TryGetValue(key, out var v)) return null;
        return v is bool b ? b : (bool?)null;
    }

    /// <summary>Sözlükteki mevcut değerleri kartlara yansıtır (olay döngüsü olmaması için _loading açılır).</summary>
    private void SyncFlagControls()
    {
        var previous = _loading;
        _loading = true;
        try
        {
            var f = _settings.FastFlags;

            var grass = AsLong(f, GrassKey);
            GrassCheck.IsChecked = grass is not null;
            GrassSlider.Value = Math.Clamp(grass ?? 5, 0, 20);

            var firstCsg = CsgKeys.Select(k => (Key: k, Value: AsLong(f, k))).FirstOrDefault(x => x.Value is not null);
            ModelDetailCheck.IsChecked = firstCsg.Key is not null;
            if (firstCsg.Key is not null)
            {
                ModelDetailSlider.Value = FlagMath.PercentFromLod(
                    firstCsg.Value!.Value, Convert.ToInt64(FastFlagService.Defaults[firstCsg.Key]));
            }
            else ModelDetailSlider.Value = 100;

            var frm = AsLong(f, FrmKey);
            FrmCheck.IsChecked = frm > 0; // 0: Roblox kendisi seçer
            FrmSlider.Value = frm > 0 ? Math.Min(frm.Value, 21) : 10;

            GraphicsApiBox.SelectedIndex =
                AsBool(f, D3D11Key) == true ? 1 : AsBool(f, VulkanKey) == true ? 2 : AsBool(f, OpenGlKey) == true ? 3 : 0;

            var msaa = AsLong(f, MsaaKey);
            MsaaBox.SelectedIndex = msaa is long m && Array.IndexOf(MsaaValues, m) >= 0 ? Array.IndexOf(MsaaValues, m) + 1 : 0;

            TextureCheck.IsChecked = AsBool(f, TextureOnKey) == true;
            TextureBox.SelectedIndex = (int)Math.Clamp(AsLong(f, TextureLevelKey) ?? 3, 0, 3);

            DpiCheck.IsChecked = AsBool(f, DpiKey) == true;
            AltEnterCheck.IsChecked = AsBool(f, AltEnterKey) != false; // varsayılan: açık
            SkyGrayCheck.IsChecked = AsBool(f, SkyGrayKey) == true;
            VoxelizerCheck.IsChecked = AsBool(f, VoxelizerKey) == true;

            UpdateFlagControlTexts();
        }
        finally
        {
            _loading = previous;
        }
    }

    private void UpdateFlagControlTexts()
    {
        if (GrassValueText is null || ModelDetailValueText is null || FrmValueText is null) return;
        GrassValueText.Text = ((int)Math.Round(GrassSlider.Value)).ToString();
        ModelDetailValueText.Text = (ModelDetailSlider.Value / 100).ToString("P0", UiLocalization.Culture);
        FrmValueText.Text = ((int)Math.Round(FrmSlider.Value)).ToString();
        GrassSlider.IsEnabled = GrassCheck.IsChecked == true;
        ModelDetailSlider.IsEnabled = ModelDetailCheck.IsChecked == true;
        FrmSlider.IsEnabled = FrmCheck.IsChecked == true;
        TextureBox.IsEnabled = TextureCheck.IsChecked == true;
    }

    private void FlagCheck_Changed(object sender, RoutedEventArgs e) => OnFlagControl(sender);

    private void FlagCombo_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        OnFlagControl(sender);

    private void FlagSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => OnFlagControl(sender);

    private void OnFlagControl(object sender)
    {
        // XAML yüklenirken veya SyncFlagControls içinde tetiklenen olaylar yok sayılır (alanlar henüz null olabilir).
        if (_loading || sender is not FrameworkElement fe) return;
        UpdateFlagControlTexts();

        WriteFlagGroup(fe.Name);
        PersistFlags(sender is System.Windows.Controls.Slider);
        RefreshFlagRows();
    }

    private static void SetOrRemove(Dictionary<string, object> f, string key, bool on, object value)
    {
        if (on) f[key] = value; else f.Remove(key);
    }

    /// <summary>Yalnızca değişen kartın ilgili bayraklarını günceller; tabloda elle girilen diğer değerlere dokunmaz.</summary>
    private void WriteFlagGroup(string controlName)
    {
        var f = _settings.FastFlags;
        switch (controlName)
        {
            case "GrassCheck":
            case "GrassSlider":
                SetOrRemove(f, GrassKey, GrassCheck.IsChecked == true, (long)Math.Round(GrassSlider.Value));
                break;

            case "ModelDetailCheck":
            case "ModelDetailSlider":
                foreach (var key in CsgKeys)
                {
                    var scaled = FlagMath.ScaleLod(Convert.ToInt64(FastFlagService.Defaults[key]), ModelDetailSlider.Value);
                    SetOrRemove(f, key, ModelDetailCheck.IsChecked == true, scaled);
                }
                break;

            case "FrmCheck":
            case "FrmSlider":
                SetOrRemove(f, FrmKey, FrmCheck.IsChecked == true, (long)Math.Round(FrmSlider.Value));
                break;

            case "GraphicsApiBox":
                var api = GraphicsApiBox.SelectedIndex;
                SetOrRemove(f, D3D11Key, api == 1, true);
                SetOrRemove(f, VulkanKey, api == 2, true);
                SetOrRemove(f, OpenGlKey, api == 3, true);
                break;

            case "MsaaBox":
                var idx = MsaaBox.SelectedIndex;
                SetOrRemove(f, MsaaKey, idx > 0, idx > 0 ? MsaaValues[idx - 1] : 0L);
                break;

            case "TextureCheck":
            case "TextureBox":
                var texOn = TextureCheck.IsChecked == true;
                SetOrRemove(f, TextureOnKey, texOn, true);
                SetOrRemove(f, TextureLevelKey, texOn, (long)Math.Max(0, TextureBox.SelectedIndex));
                break;

            case "DpiCheck":
                SetOrRemove(f, DpiKey, DpiCheck.IsChecked == true, true);
                break;

            case "AltEnterCheck":
                // Varsayılan açık: kutu işaretliyken bayrak yazılmaz, kapatılınca açıkça false yazılır.
                SetOrRemove(f, AltEnterKey, AltEnterCheck.IsChecked != true, false);
                break;

            case "SkyGrayCheck":
                SetOrRemove(f, SkyGrayKey, SkyGrayCheck.IsChecked == true, true);
                break;

            case "VoxelizerCheck":
                SetOrRemove(f, VoxelizerKey, VoxelizerCheck.IsChecked == true, true);
                break;
        }
    }

    // ---------- Profiller ----------

    // Profilin kayıtlı adı değişmez; yalnızca ekranda "Varsayılan" çevrilir.
    private static System.Windows.DataTemplate ProfileNameTemplate()
    {
        var text = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.TextBlock));
        text.SetBinding(System.Windows.Controls.TextBlock.TextProperty,
            new System.Windows.Data.Binding { Converter = new ProfileNameConverter() });
        return new System.Windows.DataTemplate { VisualTree = text };
    }

    private sealed class ProfileNameConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            value is string name ? UiLocalization.ProfileName(name) : value;

        public object ConvertBack(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
    }

    private void RefreshFlagProfileList()
    {
        var previous = _loading;
        _loading = true;
        try
        {
            var template = ProfileNameTemplate();
            foreach (var box in new[] { FlagProfileBox, FavoriteFlagProfileBox, CompareLeftProfileBox, CompareRightProfileBox })
                if (box is not null) box.ItemTemplate = template;
            FlagProfileBox.Items.Clear();
            FavoriteFlagProfileBox.Items.Clear();
            foreach (var profile in _settings.FastFlagProfiles.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                FlagProfileBox.Items.Add(profile);
                FavoriteFlagProfileBox.Items.Add(profile);
            }
            FlagProfileBox.SelectedItem = _settings.ActiveFastFlagProfile;
            FavoriteFlagProfileBox.SelectedItem = _settings.ActiveFastFlagProfile;
            DeleteFlagProfileButton.IsEnabled = _settings.FastFlagProfiles.Count > 1;

            if (CompareLeftProfileBox is not null && CompareRightProfileBox is not null)
            {
                var prevLeft = CompareLeftProfileBox.SelectedItem as string;
                var prevRight = CompareRightProfileBox.SelectedItem as string;
                var ordered = _settings.FastFlagProfiles.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                CompareLeftProfileBox.Items.Clear();
                CompareRightProfileBox.Items.Clear();
                foreach (var p in ordered)
                {
                    CompareLeftProfileBox.Items.Add(p);
                    CompareRightProfileBox.Items.Add(p);
                }
                CompareLeftProfileBox.SelectedItem = prevLeft is not null && ordered.Contains(prevLeft) ? prevLeft : _settings.ActiveFastFlagProfile;
                CompareRightProfileBox.SelectedItem = prevRight is not null && ordered.Contains(prevRight)
                    ? prevRight
                    : ordered.FirstOrDefault(p => !string.Equals(p, CompareLeftProfileBox.SelectedItem as string, StringComparison.Ordinal)) ?? _settings.ActiveFastFlagProfile;
            }
        }
        finally
        {
            _loading = previous;
        }
        RefreshProfileDiff();
    }

    private void FlagProfile_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || FlagProfileBox.SelectedItem is not string name ||
            !_settings.FastFlagProfiles.ContainsKey(name)) return;
        ActivateFastFlagProfile(name);
    }

    private void FavoriteFlagProfile_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || FavoriteFlagProfileBox.SelectedItem is not string name ||
            !_settings.FastFlagProfiles.ContainsKey(name)) return;
        ActivateFastFlagProfile(name);
    }

    private void ActivateFastFlagProfile(string name)
    {
        if (string.Equals(_settings.ActiveFastFlagProfile, name, StringComparison.Ordinal)) return;
        RenameProfilePanel.Visibility = Visibility.Collapsed;
        PersistFlags();
        _settings.ActiveFastFlagProfile = name;
        FlagPresetResult.Visibility = Visibility.Collapsed;
        _settings.FastFlags = new(_settings.FastFlagProfiles[name]);
        _ = GetActiveDisabledFlags();
        SaveSettingsNow();
        RefreshFlagProfileList();
        RefreshFlagPresetsList();
        RefreshFlagRows();
        SyncFlagControls();
        SetStatusKey("Status_ProfileSelected", name);
    }

    private void NewFlagProfile_Click(object sender, RoutedEventArgs e)
    {
        RenameProfilePanel.Visibility = Visibility.Collapsed;
        PersistFlags();
        var i = 1; string name;
        do name = UiLocalization.FormatKey("Profile_NewName", i++); while (_settings.FastFlagProfiles.ContainsKey(name));
        _settings.FastFlagProfiles[name] = new(_settings.FastFlags);
        _settings.DisabledFastFlagProfiles[name] = new(GetActiveDisabledFlags());
        _settings.ActiveFastFlagProfile = name;
        RefreshFlagProfileList();
        RefreshFlagPresetsList();
        SaveSettingsNow();
        SetStatusKey("Status_ProfileCreated", name);
    }

    private void RenameFlagProfileToggle_Click(object sender, RoutedEventArgs e)
    {
        if (RenameProfilePanel.Visibility == Visibility.Visible)
        {
            RenameProfilePanel.Visibility = Visibility.Collapsed;
            return;
        }
        RenameProfileBox.Text = UiLocalization.ProfileName(_settings.ActiveFastFlagProfile);
        RenameProfilePanel.Visibility = Visibility.Visible;
        RenameProfileBox.Focus();
        RenameProfileBox.SelectAll();
    }

    private void RenameProfileBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitRenameFlagProfile();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            RenameProfilePanel.Visibility = Visibility.Collapsed;
        }
    }

    private void ConfirmRenameFlagProfile_Click(object sender, RoutedEventArgs e) => CommitRenameFlagProfile();

    private void CancelRenameFlagProfile_Click(object sender, RoutedEventArgs e) =>
        RenameProfilePanel.Visibility = Visibility.Collapsed;

    private void CommitRenameFlagProfile()
    {
        var oldName = _settings.ActiveFastFlagProfile;
        // Kutuda çevrilmiş ad durur; değiştirilmediyse kayıtlı ad korunur.
        var requested = RenameProfileBox.Text.Trim() == UiLocalization.ProfileName(oldName) ? oldName : RenameProfileBox.Text;
        PersistFlags();
        if (!FastFlagService.TryRenameProfile(_settings, oldName, requested, out var newName, out var error))
        {
            SetStatus(error);
            RenameProfileBox.Focus();
            RenameProfileBox.SelectAll();
            return;
        }

        RenameProfilePanel.Visibility = Visibility.Collapsed;
        RefreshFlagProfileList();
        RefreshFlagPresetsList();
        SaveSettingsNow();
        if (string.Equals(oldName, newName, StringComparison.Ordinal)) SetStatusKey("Status_ProfileRenameNoop", newName);
        else SetStatusKey("Status_ProfileRenamed", oldName, newName);
    }

    private void DeleteFlagProfile_Click(object sender, RoutedEventArgs e)
    {
        if (FlagProfileBox.SelectedItem is not string name || _settings.FastFlagProfiles.Count <= 1) return;
        if (MessageBox.Show(this, UiLocalization.FormatKey("Prompt_DeleteProfile", name), UiLocalization.Translate("Profili sil"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Delete") != MessageBoxResult.Yes) return;
        RenameProfilePanel.Visibility = Visibility.Collapsed;
        PersistFlags();
        _settings.FastFlagProfiles.Remove(name);
        _settings.DisabledFastFlagProfiles.Remove(name);
        _settings.FlagsBeforePreset?.Remove(name);
        _settings.GameFastFlagProfiles = (_settings.GameFastFlagProfiles ?? new())
            .Where(pair => !string.Equals(pair.Value, name, StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var next = _settings.FastFlagProfiles.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).First();
        _settings.ActiveFastFlagProfile = next;
        _settings.FastFlags = new(_settings.FastFlagProfiles[next]);
        RefreshFlagProfileList();
        RefreshFlagPresetsList();
        SaveSettingsNow();
        RefreshFlagRows();
        SyncFlagControls();
        SetStatusKey("Status_ProfileDeleted", name);
    }

    // ---------- Düzenleyici düğmeleri ----------

    private void AddFlagToggle_Click(object sender, RoutedEventArgs e) =>
        NewFlagPanel.Visibility = NewFlagPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void AddFlag_Click(object sender, RoutedEventArgs e)
    {
        var name = NewFlagNameBox.Text.Trim();
        if (!FlagNameRegex.IsMatch(name))
        {
            SetStatus("Geçersiz bayrak adı. Harfle başlamalı; harf, rakam ve alt çizgi içerebilir.");
            return;
        }
        if (string.IsNullOrWhiteSpace(NewFlagValueBox.Text))
        {
            SetStatus("Bir değer gir (true, false, sayı veya metin).");
            return;
        }

        _settings.FastFlags[name] = FastFlagService.ParseValue(NewFlagValueBox.Text);
        GetActiveDisabledFlags().RemoveAll(disabled => string.Equals(disabled, name, StringComparison.Ordinal));
        PersistFlags();
        RefreshFlagRows();
        SyncFlagControls();
        NewFlagNameBox.Clear();
        NewFlagValueBox.Clear();
        if (FastFlagService.AllowedFlags.Contains(name)) SetStatusKey("Status_FlagAdded", name);
        else SetStatusKey("Status_FlagAddedIgnored", name);
    }

    private void AllowedFlagPicker_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || AllowedFlagPicker.SelectedItem is not string name) return;

        if (!_settings.FastFlags.ContainsKey(name))
        {
            _settings.FastFlags[name] = FastFlagService.Defaults[name];
            GetActiveDisabledFlags().RemoveAll(disabled => string.Equals(disabled, name, StringComparison.Ordinal));
            PersistFlags();
            RefreshFlagRows();
            SyncFlagControls();
            SetStatusKey("Status_FlagAddedDefault", name);
        }
        else SetStatusKey("Status_FlagAlreadyAdded", name);

        _loading = true; AllowedFlagPicker.SelectedIndex = -1; _loading = false;
    }

    private void DeleteSelectedFlags_Click(object sender, RoutedEventArgs e) => DeleteSelectedFlags();

    private void DeleteSelectedFlags()
    {
        var selected = FlagsGrid.SelectedItems.Cast<FlagRow>().ToList();
        if (selected.Count == 0) { SetStatus("Silmek için önce tablodan satır seç."); return; }
        foreach (var row in selected)
        {
            _settings.FastFlags.Remove(row.Name);
            GetActiveDisabledFlags().RemoveAll(name => string.Equals(name, row.Name, StringComparison.Ordinal));
        }
        PersistFlags();
        RefreshFlagRows();
        SyncFlagControls();
        SetStatusKey("Status_FlagsDeleted", selected.Count);
    }

    private void DeleteFlagRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FlagRow row }) return;
        _settings.FastFlags.Remove(row.Name);
        GetActiveDisabledFlags().RemoveAll(name => string.Equals(name, row.Name, StringComparison.Ordinal));
        PersistFlags();
        RefreshFlagRows();
        SyncFlagControls();
        SetStatusKey("Status_FlagsDeleted", 1);
    }

    private void FlagsGrid_BeginningEdit(object? sender, DataGridBeginningEditEventArgs e) =>
        _isEditingFlagCell = true;

    private void FlagsGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) =>
        _isEditingFlagCell = false;

    private void FlagsGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _isEditingFlagCell)
        {
            e.Handled = true;
            FlagsGrid.CommitEdit(DataGridEditingUnit.Cell, exitEditingMode: true);
            FlagsGrid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true);
            return;
        }

        if (e.Key == Key.Delete && !_isEditingFlagCell && Keyboard.FocusedElement is not TextBox && FlagsGrid.SelectedItems.Count > 0)
        {
            e.Handled = true;
            DeleteSelectedFlags();
        }
    }

    private void ClearIgnoredFlags_Click(object sender, RoutedEventArgs e)
    {
        var removed = FastFlagService.RemoveIgnoredFlags(_settings.FastFlags);
        if (removed == 0)
        {
            SetStatus("Yok sayılan (✕) bayrak yok.");
            return;
        }
        var remaining = _settings.FastFlags.Keys.ToHashSet(StringComparer.Ordinal);
        GetActiveDisabledFlags().RemoveAll(name => !remaining.Contains(name));
        PersistFlags();
        RefreshFlagRows();
        SyncFlagControls();
        SetStatusKey("Status_IgnoredFlagsCleared", removed);
    }

    private void DeleteAllFlags_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.FastFlags.Count == 0) return;
        if (MessageBox.Show(this, UiLocalization.FormatKey("Prompt_DeleteAllFlags", _settings.FastFlags.Count),
                UiLocalization.Translate("Tümünü sil"), MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Delete") != MessageBoxResult.Yes) return;
        _settings.FastFlags.Clear();
        GetActiveDisabledFlags().Clear();
        PersistFlags();
        RefreshFlagRows();
        SyncFlagControls();
        SetStatus("Tüm bayraklar silindi.");
    }

    private void ExportFlags_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = $"{UiLocalization.Translate("Profili dışa aktar")}: {UiLocalization.ProfileName(_settings.ActiveFastFlagProfile)}",
            Filter = $"{UiLocalization.TranslateKey("Files_Json")} (*.json)|*.json",
            FileName = $"{string.Join("_", UiLocalization.ProfileName(_settings.ActiveFastFlagProfile).Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries))}.json",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, _fastFlagService.FormatProfileJson(_settings.FastFlags, GetActiveDisabledFlags()));
            SetStatusKey("Status_FlagsExported", dlg.FileName);
        }
        catch (Exception ex)
        {
            ShowError("JSON dışa aktarılamadı", "Hata", ex);
        }
    }

    private void ImportFlags_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"{UiLocalization.Translate("Profile aktar")}: {UiLocalization.ProfileName(_settings.ActiveFastFlagProfile)}",
            Filter = $"{UiLocalization.TranslateKey("Files_Json")} (*.json)|*.json|{UiLocalization.TranslateKey("Files_All")} (*.*)|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var info = new FileInfo(dlg.FileName);
            if (info.Length > 1_000_000) throw new InvalidDataException("Dosya çok büyük (en çok 1 MB).");

            var importedProfile = _fastFlagService.ParseProfileJson(File.ReadAllText(dlg.FileName));
            var imported = importedProfile.Flags;
            var importedDisabled = importedProfile.DisabledFlags.ToHashSet(StringComparer.Ordinal);
            var choice = MessageBox.Show(this,
                UiLocalization.FormatKey("UiText_ProfileImportPrompt", _settings.ActiveFastFlagProfile),
                UiLocalization.Translate("Seçili profile içe aktar"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question, "Dlg_Add", "Dlg_Replace");
            if (choice == MessageBoxResult.Cancel) return;
            if (choice == MessageBoxResult.No)
            {
                _settings.FastFlags.Clear();
                GetActiveDisabledFlags().Clear();
            }
            foreach (var (key, value) in imported)
            {
                if (!FlagNameRegex.IsMatch(key)) continue;
                _settings.FastFlags[key] = value;
                var disabled = GetActiveDisabledFlags();
                disabled.RemoveAll(name => string.Equals(name, key, StringComparison.Ordinal));
                if (importedDisabled.Contains(key)) disabled.Add(key);
            }

            PersistFlags();
            RefreshFlagRows();
            SyncFlagControls();

            var ignored = imported.Keys.Count(k => !FastFlagService.AllowedFlags.Contains(k));
            if (ignored == 0) SetStatusKey("Status_FlagsImported", imported.Count);
            else SetStatusKey("Status_FlagsImportedWithIgnored", imported.Count, ignored);
        }
        catch (Exception ex)
        {
            AppLog.Write("FastFlags içe aktarılamadı.", ex);
            var message = UiLocalization.TranslateKey(UiLocalization.ResourceKey("FastFlags içe aktarılamadı. Ayrıntılar günlük dosyasına yazıldı."));
            SetStatus(message);
            MessageBox.Show(this, message, UiLocalization.Translate("Hata"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CopyFlags_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_fastFlagService.FormatProfileJson(_settings.FastFlags, GetActiveDisabledFlags()));
            SetStatus("Bayraklar panoya kopyalandı.");
        }
        catch (Exception ex)
        {
            ShowError("Panoya kopyalanamadı", "Hata", ex);
        }
    }

    private async void SaveAndLaunch_Click(object sender, RoutedEventArgs e) =>
        await LaunchAsSelectedAsync();
}
