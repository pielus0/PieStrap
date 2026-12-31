using System.Windows;
using System.Windows.Automation;
using PieStrap.Models;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Oyun penceresinin üstündeki "Bu oyunun ayarları" kartı: profil, hesap, nişangâh, ekran rengi, Anti-AFK ve Discord.</summary>
public partial class MainWindow
{
    internal static void AssignGameAccount(AppSettings settings, string placeId, string? name)
    {
        foreach (var place in settings.GameAccounts.Keys.Where(p => GamePlaces.SameGame(p, placeId)).ToList()) settings.GameAccounts.Remove(place);
        if (name is not null) settings.GameAccounts[placeId] = name;
    }

    internal static void SetAntiAfkFor(AppSettings settings, string placeId, bool on)
    {
        settings.AntiAfkOffPlaceIds.RemoveAll(p => GamePlaces.SameGame(p, placeId));
        if (!on) settings.AntiAfkOffPlaceIds.Add(placeId);
    }

    /// <summary>Oyunun genel ayardan ayrılan yanları; hepsi genel ayardaysa boş.</summary>
    internal static string OwnSettingsText(AppSettings settings, string placeId)
    {
        var parts = new List<string>();
        if (GamePlaces.Find(settings.GameFastFlagProfiles, placeId) is { } profile && profile != settings.ActiveFastFlagProfile && settings.FastFlagProfiles.ContainsKey(profile))
            parts.Add(UiLocalization.ProfileName(profile));
        if (settings.SaveAccountNames && RobloxAccount.ForGame(settings.GameAccounts, placeId, settings.SavedAccountNames, null) is { } account) parts.Add(account);
        if (GamePlaces.Find(settings.GameLooks, placeId) is not null) parts.Add(UiLocalization.TranslateKey("Game_OwnLook"));
        if (settings.AntiAfkEnabled && AntiAfkOffFor(settings, placeId)) parts.Add(UiLocalization.TranslateKey("Game_AfkOff"));
        if (settings.EnableDiscordRpc && DiscordStatus.IsHidden(settings, placeId)) parts.Add(UiLocalization.TranslateKey("Game_DiscordOff"));
        return string.Join("  •  ", parts);
    }

    private UIElement BuildGameSettings(string placeId, Action profileChanged, Action editLook)
    {
        var panel = new W.StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        panel.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey("Game_SettingsTitle"), 20, null, true));
        panel.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey("Game_SettingsHint")));
        var rows = new W.StackPanel();

        var profile = new W.ComboBox { Tag = placeId, Width = 220 };
        GameProfileBox_Loaded(profile, new RoutedEventArgs());
        profile.SelectionChanged += (_, _) => profileChanged();
        rows.Children.Add(GameRow("Game_Profile", "Game_ProfileHint", profile));

        if (_settings.SaveAccountNames && _settings.SavedAccountNames.Count > 0)
        {
            var account = new W.ComboBox { Tag = placeId, Width = 220 };
            GameAccountBox_Loaded(account, new RoutedEventArgs());
            rows.Children.Add(GameRow("Game_Account", "Acc_GameHint", account));
        }

        var look = new W.ContentControl { Focusable = false };
        void FillLook()
        {
            var own = GamePlaces.Find(_settings.GameLooks, placeId) is not null;
            var shown = LookFor(_settings, placeId);
            string State(bool on) => UiLocalization.TranslateKey(on ? "Game_On" : "Game_Off");
            var buttons = new W.StackPanel();
            var edit = new W.Button { Content = UiLocalization.TranslateKey("Game_EditLook") };
            edit.Click += (_, _) => editLook();
            buttons.Children.Add(edit);
            if (own)
            {
                var reset = new W.Button { Content = UiLocalization.TranslateKey("Game_UseGeneral"), Margin = new Thickness(0, 6, 0, 0) };
                reset.Click += (_, _) =>
                {
                    foreach (var place in _settings.GameLooks.Keys.Where(p => GamePlaces.SameGame(p, placeId)).ToList()) _settings.GameLooks.Remove(place);
                    SaveSettingsNow();
                    SyncGameLook();
                    ApplyGameLook();
                    FillLook();
                };
                buttons.Children.Add(reset);
            }
            look.Content = GameRow("Game_Look", own ? "Game_LookOwn" : "Game_LookGeneral", buttons,
                UiLocalization.FormatKey("Game_LookState", State(shown.Crosshair), State(shown.Colors)));
        }
        FillLook();
        rows.Children.Add(look);

        var afk = new W.CheckBox { IsChecked = !AntiAfkOffFor(_settings, placeId), IsEnabled = _settings.AntiAfkEnabled, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        afk.Click += (_, _) =>
        {
            SetAntiAfkFor(_settings, placeId, afk.IsChecked == true);
            SaveSettingsNow();
            ShowAntiAfkStatus();
        };
        rows.Children.Add(GameRow("Game_Afk", _settings.AntiAfkEnabled ? "Game_AfkHint" : "Game_AfkGeneralOff", afk));

        var discord = new W.CheckBox { IsChecked = !DiscordStatus.IsHidden(_settings, placeId), IsEnabled = _settings.EnableDiscordRpc, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        discord.Click += async (_, _) =>
        {
            DiscordStatus.SetHidden(_settings, placeId, discord.IsChecked != true);
            await SaveDiscordAsync();
        };
        rows.Children.Add(GameRow("Game_Discord", _settings.EnableDiscordRpc ? "Game_DiscordHint" : "Game_DiscordGeneralOff", discord));

        panel.Children.Add(ProfileFpsPanel.Card(rows, false));
        return panel;
    }

    private static UIElement GameRow(string titleKey, string hintKey, FrameworkElement control, string? state = null)
    {
        var title = UiLocalization.TranslateKey(titleKey);
        AutomationProperties.SetName(control, title);
        var text = new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(ProfileFpsPanel.Text(title, 14, null, true));
        if (state is not null) text.Children.Add(ProfileFpsPanel.Text(state));
        text.Children.Add(ProfileFpsPanel.Text(UiLocalization.TranslateKey(hintKey)));
        control.VerticalAlignment = VerticalAlignment.Center;
        W.Grid.SetColumn(control, 1);
        return new W.Grid
        {
            Margin = new Thickness(0, 7, 0, 7), Children = { text, control },
            ColumnDefinitions = { new(), new() { Width = GridLength.Auto } },
        };
    }

    /// <summary>Modlar sayfasını nişangâh ve ekran rengi bu oyuna göre ayarlanacak şekilde açar.</summary>
    private void OpenLookFor(string placeId)
    {
        _lookPlace = placeId;
        for (DependencyObject? parent = GameLookHost; parent is not null; parent = LogicalTreeHelper.GetParent(parent))
            if (parent is W.TabItem tab && tab != PageMods) tab.IsSelected = true;
        ShowPage(PageMods);
    }
}
