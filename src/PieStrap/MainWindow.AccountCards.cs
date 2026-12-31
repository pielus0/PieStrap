using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using PieStrap.Services;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Hesaplar sayfasındaki kutucuklar: avatar, ad ve seçme düğmesi.</summary>
public partial class MainWindow
{
    private const double AccountCardWidth = 164;
    private static readonly TimeSpan AvatarMaxAge = TimeSpan.FromHours(1);
    private readonly Dictionary<string, DateTime> _avatarTried = new(StringComparer.OrdinalIgnoreCase);

    private void BuildAccountCards()
    {
        AccountCards.Children.Clear();
        foreach (var name in _settings.SavedAccountNames)
            AccountCards.Children.Add(AccountCard(name));
        if (_settings.SavedAccountNames.Count < SavedAccountNames.Maximum)
            AccountCards.Children.Add(AddAccountCard());
    }

    private bool IsSavedAccount(string name) =>
        _settings.SaveAccountNames && _settings.SavedAccountNames?.Contains(name, StringComparer.OrdinalIgnoreCase) == true;

    private W.Border AccountCard(string name)
    {
        var selected = string.Equals(name, _settings.SelectedAccountName, StringComparison.OrdinalIgnoreCase);

        var title = new W.TextBlock
        {
            Text = name, ToolTip = name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 12, 0, 0),
        };
        var state = new W.TextBlock
        {
            Text = selected ? UiLocalization.TranslateKey("Acc_Selected") : "", FontSize = 11.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 10),
        };
        state.SetResourceReference(ForegroundProperty, "TextMuted");

        var action = UiLocalization.TranslateKey(selected ? "Acc_Open" : "Acc_Select");
        var choose = new W.Button
        {
            Content = new W.TextBlock { Text = action, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
            HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0),
        };
        if (selected) choose.Style = (Style)FindResource("PrimaryButton");
        AutomationProperties.SetName(choose, $"{action}: {name}");
        choose.Click += async (_, _) => { if (selected) await OpenAccountAsync(name); else SelectAccount(name); };

        var remove = new W.Button
        {
            Style = (Style)FindResource("LinkButton"), Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -6, -6, 0), ToolTip = UiLocalization.TranslateKey("Conn_Remove"),
            Content = AccountGlyph("\uE711", 11, "TextMuted"),
        };
        AutomationProperties.SetName(remove, $"{remove.ToolTip}: {name}");
        remove.Click += async (_, _) => await RemoveAccountAsync(name);

        var card = AccountTile(new W.Grid { Children = { new W.StackPanel { Children = { AvatarCircle(name, selected), title, state, choose } }, remove } });
        if (selected) card.SetResourceReference(W.Border.BorderBrushProperty, "AccentBrush");
        return card;
    }

    private static W.Border AccountTile(UIElement content)
    {
        var card = new W.Border
        {
            Width = AccountCardWidth, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(14), BorderThickness = new Thickness(1.5), Child = content,
        };
        card.SetResourceReference(W.Border.BackgroundProperty, "SubCardBrush");
        card.SetResourceReference(W.Border.BorderBrushProperty, "BorderBrushColor");
        card.SetResourceReference(W.Border.CornerRadiusProperty, "CardRadius");
        return card;
    }

    /// <summary>Resim yoksa adın ilk harfi görünür.</summary>
    private static W.Border AvatarCircle(string name, bool selected)
    {
        var circle = new W.Border { Width = 88, Height = 88, CornerRadius = new CornerRadius(44), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        circle.SetResourceReference(W.Border.BackgroundProperty, "TagBrush");
        if (LoadIcon(AvatarService.FileFor(name)) is { } picture)
        {
            // Roblox'un resmi saydam: arkasında tasarımın rengi kalsın.
            var face = new W.Border { CornerRadius = new CornerRadius(selected ? 42 : 44), Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill } };
            RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
            circle.Child = face;
        }
        else
            circle.Child = new W.TextBlock { Text = name[..1].ToUpperInvariant(), FontSize = 34, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (!selected) return circle;
        circle.BorderThickness = new Thickness(2);
        circle.SetResourceReference(W.Border.BorderBrushProperty, "AccentBrush");
        return circle;
    }

    private W.Button AddAccountCard()
    {
        var circle = new W.Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), HorizontalAlignment = HorizontalAlignment.Center, Child = AccountGlyph("\uE710", 20, "AccentBrush") };
        circle.SetResourceReference(W.Border.BackgroundProperty, "TagBrush");
        var text = new W.TextBlock { Text = UiLocalization.TranslateKey("Acc_Add"), FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
        var add = new W.Button
        {
            Style = (Style)FindResource("TileButton"), Width = AccountCardWidth, MinHeight = 206, Margin = new Thickness(0, 0, 12, 12),
            Content = new W.StackPanel { Children = { circle, text } },
        };
        AutomationProperties.SetName(add, text.Text);
        add.Click += AddAccount_Click;
        return add;
    }

    private static W.TextBlock AccountGlyph(string glyph, double size, string brush)
    {
        var text = new W.TextBlock
        {
            Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, FontWeight = FontWeights.Normal,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        text.SetResourceReference(ForegroundProperty, brush);
        return text;
    }

    /// <summary>Başlat düğmesinde Roblox'un hangi hesapla açılacağını yazar: seçili hesap, yoksa Roblox'ta oturumu açık olan.</summary>
    private void ShowLaunchAccount()
    {
        string? name = null;
        if (_settings.SaveAccountNames)
        {
            var signedIn = RobloxAccount.ReadName(RobloxAccount.DefaultFile);
            if (!_loading) FollowRobloxAccount(signedIn);
            name = AccountToSwitchTo(signedIn) ?? signedIn;
        }
        var text = name is null ? _launchMessage : _launchMessage is null ? UiLocalization.FormatKey("Home_Account", name) : $"{_launchMessage} · {name}";
        if (text is null) LaunchSubtitle.SetResourceReference(W.TextBlock.TextProperty, "UiText_6F2791E2FAFD");
        else LaunchSubtitle.Text = text;

        var picture = name is not null && IsSavedAccount(name) ? LoadIcon(AvatarService.FileFor(name)) : null;
        LaunchAvatar.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
        LaunchAvatarImage.ImageSource = picture;
    }

    // PieStrap'in biletle açtığı hesap; Roblox adını dosyaya yazana kadar dosyadaki ad eskidir.
    private string? _openedAccount;

    private void FollowRobloxAccount(string? signedIn)
    {
        if (signedIn is null) return;
        var opened = _openedAccount;
        if (RobloxAccount.Same(signedIn, opened)) _openedAccount = null;
        if (signedIn == _settings.LastRobloxAccount) return;
        _settings.SelectedAccountName = RobloxAccount.Selection(_settings.SelectedAccountName, _settings.SavedAccountNames, signedIn, _settings.LastRobloxAccount, opened);
        _settings.LastRobloxAccount = signedIn;
        BuildAccountCards();
        SaveSettingsNow();
    }

    private string? AccountToSwitchTo(string? signedIn, string? placeId = null)
    {
        if (!_settings.SaveAccountNames) return null;
        var saved = _settings.SavedAccountNames ?? new();
        var wanted = RobloxAccount.ForGame(_settings.GameAccounts, placeId, saved, _settings.SelectedAccountName);
        return RobloxAccount.NeedsSwitch(wanted, saved, _openedAccount is null ? signedIn : null);
    }

    /// <summary>Oyun için geçilmesi gereken hesap. Hiç hesap seçilmemişse şu anki hesap seçili olur; öteki oyunlar yine onunla açılsın.</summary>
    private string? SwitchForGame(string? placeId)
    {
        ShowLaunchAccount(); // düğmede eski bir ad kaldıysa önce o düzelsin
        var signedIn = RobloxAccount.ReadName(RobloxAccount.DefaultFile);
        var name = AccountToSwitchTo(signedIn, placeId);
        if (name is not null && _settings.SelectedAccountName is null && _settings.SavedAccountNames.Find(n => RobloxAccount.Same(n, signedIn)) is { } current)
            SelectAccount(current);
        return name;
    }

    private void GameAccountBox_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not W.ComboBox { Tag: string placeId } box) return;
        box.SelectionChanged -= GameAccountBox_SelectionChanged;
        box.Items.Clear();
        box.Visibility = _settings.SaveAccountNames && _settings.SavedAccountNames.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        box.Items.Add(new W.ComboBoxItem { Content = UiLocalization.TranslateKey("Acc_GameDefault") });
        var assigned = RobloxAccount.ForGame(_settings.GameAccounts, placeId, _settings.SavedAccountNames, null);
        foreach (var name in _settings.SavedAccountNames)
            box.Items.Add(new W.ComboBoxItem { Content = UiLocalization.FormatKey("Acc_GameAs", name), Tag = name });
        box.SelectedIndex = assigned is null ? 0 : _settings.SavedAccountNames.IndexOf(assigned) + 1;
        box.SelectionChanged += GameAccountBox_SelectionChanged;
    }

    private void GameAccountBox_SelectionChanged(object sender, W.SelectionChangedEventArgs e)
    {
        if (sender is not W.ComboBox { Tag: string placeId, SelectedItem: W.ComboBoxItem item }) return;
        foreach (var place in _settings.GameAccounts.Keys.Where(p => GamePlaces.SameGame(p, placeId)).ToList()) _settings.GameAccounts.Remove(place);
        if (item.Tag is string name) _settings.GameAccounts[placeId] = name;
        SaveSettingsNow();
    }

    /// <summary>Roblox'u seçili hesapla, oyunu ona atanan (yoksa seçili) hesapla açar; Roblox'ta zaten o hesap açıksa doğrudan başlatır.</summary>
    private Task LaunchAsSelectedAsync(string? placeId = null) =>
        SwitchForGame(placeId) is { } name
            ? OpenAccountAsync(name, placeId)
            : LaunchAsync(placeId is null ? RobloxLauncher.DesktopAppUri : $"roblox://experiences/start?placeId={placeId}", placeId);

    /// <summary>Sayfa açılınca eksik veya eski avatarları yeniler.</summary>
    private async Task RefreshAvatarsAsync()
    {
        if (!_settings.FetchGameInfo || !_settings.SaveAccountNames) return;
        var now = DateTime.UtcNow;
        var names = _settings.SavedAccountNames.Where(n =>
        {
            if (!_avatarTried.TryGetValue(n, out var tried)) return true;
            // Resim hiç gelmediyse daha erken yeniden denenir.
            return now - tried > (File.Exists(AvatarService.FileFor(n)) ? AvatarMaxAge : TimeSpan.FromMinutes(1));
        }).ToList();
        if (names.Count == 0) return;
        foreach (var name in names) _avatarTried[name] = now;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        if ((await AvatarService.RefreshAsync(AppHttp.Shared, names, IsSavedAccount, timeout.Token)).Count > 0) BuildAccountCards();
    }
}
