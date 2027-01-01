using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PieStrap.Services;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Sayfalar, menünün tasarıma göre yerleşimi ve ayar arama.</summary>
public partial class MainWindow
{
    /// <param name="Tab">Ana sayfada null.</param>
    /// <param name="Keywords">Sayfada geçmese de aramada bu sayfayı bulduran sözcükler.</param>
    private sealed record NavPage(W.TabItem? Tab, string TitleKey, string Glyph, string Keywords = "");

    private NavPage[][] _navGroups = [];
    private static readonly string[] NavGroupKeys = { "NavGroup_Play", "NavGroup_Roblox", "NavGroup_InGame", "NavGroup_PieStrap" };
    private readonly Dictionary<NavPage, (W.Button Button, W.TextBlock Label)> _navButtons = new();
    private NavPage _currentPage = null!;
    private Func<Task>? _refreshConnection;
    private DispatcherTimer? _pageTimer;

    private void InitNavigation()
    {
        _navGroups =
        [
            [new(null, "UiText_F463B54275F3", "\uE80F", "oyna play launch favori favorite"), new(PageServers, "Nav_Servers", "\uE774", "ping bölge region ülke country"),
                new(PageAccounts, "Nav_Accounts", "\uE77B", "alt hesap login giriş")],
            [new(PageFlags, "UiText_AF4A1944ED59", "\uE7C1", "fflag fps profil profile grafik graphics"), new(PageMods, "Nav_Mods", "\uE74C", "ses sound imleç cursor font yazı tipi skybox sky gökyüzü ölüm death oof nişangah nişangâh crosshair aim renk color parlaklık brightness gece night")],
            [new(PageOverlay, "Nav_Overlay", "\uE7F4", "fps ping gösterge"), new(PageMusic, "Nav_Music", "\uE8D6", "spotify youtube şarkı song"),
                new(PageClips, "Nav_Clips", "\uE714", "klip clip kayıt record recording video replay ekran screen mikrofon microphone"),
                new(PageAntiAfk, "Nav_AntiAfk", "\uE708", "anti-afk antiafk idle kick atılma hareketsiz uzakta away ses sessiz mute sound audio"),
                new(PageDiscord, "UiText_053BC65874AD", "\uE8BD", "rich presence rpc")],
            [new(PageStats, "Nav_Stats", "\uE9D2", "süre playtime fps mola break"), new(PageAppearance, "UiText_E1B0AF0C144D", "\uE790", "tema theme renk color duvar kağıdı wallpaper gif video anime"),
                new(PageConnection, "Conn_Nav", "\uE701", "goodbyedpi warp zapret dpi dns vpn engel"), new(PageSettings, "UiText_80AD54AD05FA", "\uE713", "dil language kaldır uninstall güncelleme update")],
        ];
        _currentPage = _navGroups[0][0];
        _pageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _pageTimer.Tick += (_, _) => _fillServersPing?.Invoke();
        Closed += (_, _) => { _pageTimer.Stop(); StopCountryLookup(); };
        PreviewKeyDown += (_, e) =>
        {
            if (_clipPickingKey) { PickClipKey(e); return; }
            if (e.Key is Key.F or Key.K && Keyboard.Modifiers == ModifierKeys.Control && NavRail.IsVisible && !AppUpdateScreen.IsVisible) { OpenSearch(); e.Handled = true; }
        };
        BuildConnectionPage();
        BuildMenu();
    }

    private IEnumerable<NavPage> Pages => _navGroups.SelectMany(g => g);

    // Otomatik testler sayfaları buradan dolaşır.
    internal IReadOnlyList<string> TestPages => Pages.Select(p => p.Tab?.Name ?? "Home").ToList();
    internal void TestShow(string page) => ShowPage(Pages.First(p => (p.Tab?.Name ?? "Home") == page));
    internal void TestDesign(string id) => SelectDesign(id);

    // ---------- Menü ----------

    /// <summary>Menüyü tasarımın istediği yere ve biçime göre baştan kurar.</summary>
    private void BuildMenu()
    {
        var design = App.Design;
        var vertical = design.MenuPosition is "left" or "right";
        var full = vertical && design.MenuLabels;
        W.DockPanel.SetDock(NavRail, design.MenuPosition switch { "right" => W.Dock.Right, "top" => W.Dock.Top, "bottom" => W.Dock.Bottom, _ => W.Dock.Left });
        NavItems.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        NavScroll.VerticalScrollBarVisibility = vertical ? W.ScrollBarVisibility.Auto : W.ScrollBarVisibility.Disabled;
        NavScroll.HorizontalScrollBarVisibility = vertical ? W.ScrollBarVisibility.Disabled : W.ScrollBarVisibility.Auto;
        NavRail.Width = full ? 204 : double.NaN;
        NavRail.Padding = full ? new Thickness(12, 18, 12, 12) : new Thickness(7);
        NavRail.HorizontalAlignment = !vertical && design.MenuFloating ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        NavRail.VerticalAlignment = vertical && design.MenuFloating && !full ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        NavItems.HorizontalAlignment = vertical ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        NavRail.SetResourceReference(W.Border.BorderBrushProperty, "BorderBrushColor");
        if (design.MenuFloating)
        {
            NavRail.Margin = design.MenuPosition switch
            {
                "right" => new Thickness(0, 14, 14, 14), "top" => new Thickness(14, 14, 14, 0),
                "bottom" => new Thickness(14, 0, 14, 14), _ => new Thickness(14, 14, 0, 14),
            };
            NavRail.BorderThickness = new Thickness(1);
            NavRail.SetResourceReference(W.Border.CornerRadiusProperty, "CardRadius");
            NavRail.SetResourceReference(W.Border.BackgroundProperty, "CardBrush");
        }
        else
        {
            NavRail.Margin = default;
            NavRail.BorderThickness = design.MenuPosition switch
            {
                "right" => new Thickness(1, 0, 0, 0), "top" => new Thickness(0, 0, 0, 1),
                "bottom" => new Thickness(0, 1, 0, 0), _ => new Thickness(0, 0, 1, 0),
            };
            NavRail.CornerRadius = default;
            NavRail.SetResourceReference(W.Border.BackgroundProperty, "NavBrush");
        }

        NavItems.Children.Clear();
        _navButtons.Clear();
        if (full) NavItems.Children.Add(MenuHeader());
        NavItems.Children.Add(SearchButton(full));
        for (var i = 0; i < _navGroups.Length; i++)
        {
            if (full)
            {
                var title = new W.TextBlock { FontSize = 11, Margin = new Thickness(12, 13, 0, 3) };
                title.SetResourceReference(W.TextBlock.TextProperty, NavGroupKeys[i]);
                title.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
                NavItems.Children.Add(title);
            }
            else NavItems.Children.Add(MenuSeparator(vertical));
            foreach (var page in _navGroups[i]) NavItems.Children.Add(MenuButton(page, full, vertical));
        }
        SelectNav(_currentPage);
    }

    private static UIElement MenuHeader()
    {
        var header = new W.StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 14) };
        var logo = new W.Image { Width = 27, Height = 27 };
        logo.SetResourceReference(W.Image.SourceProperty, "LogoImage");
        header.Children.Add(logo);
        header.Children.Add(new W.TextBlock { Text = "PieStrap", FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return header;
    }

    private static UIElement MenuSeparator(bool vertical)
    {
        var line = new W.Border { Margin = vertical ? new Thickness(9, 5, 9, 5) : new Thickness(5, 9, 5, 9), Opacity = 0.8 };
        if (vertical) line.Height = 1; else line.Width = 1;
        line.SetResourceReference(W.Border.BackgroundProperty, "BorderBrushColor");
        return line;
    }

    private static W.TextBlock Glyph(string glyph) => new()
    {
        Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, FontWeight = FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center, Width = 20, TextAlignment = TextAlignment.Center,
    };

    private W.Button SearchButton(bool full)
    {
        var button = new W.Button { Style = (Style)FindResource("NavButton") };
        button.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Search_Hint");
        button.Click += (_, _) => OpenSearch();
        if (!full)
        {
            button.Content = Glyph("\uE721");
            button.Padding = new Thickness(10);
            button.ToolTip = MenuTip("Search_Hint");
            return button;
        }
        var row = new W.DockPanel();
        var shortcut = new W.TextBlock { Text = "Ctrl F", FontSize = 11, FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        shortcut.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
        W.DockPanel.SetDock(shortcut, W.Dock.Right);
        row.Children.Add(shortcut);
        var glyph = Glyph("\uE721");
        glyph.FontSize = 13;
        row.Children.Add(glyph);
        var text = new W.TextBlock { Margin = new Thickness(9, 0, 0, 0), FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(W.TextBlock.TextProperty, "Search_Button");
        text.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
        row.Children.Add(text);
        button.Content = row;
        button.SetResourceReference(BackgroundProperty, "InputBgBrush");
        button.SetResourceReference(BorderBrushProperty, "BorderBrushColor");
        return button;
    }

    private static W.ToolTip MenuTip(string key)
    {
        var tip = new W.ToolTip();
        tip.SetResourceReference(ContentProperty, key);
        return tip;
    }

    private W.Button MenuButton(NavPage page, bool full, bool vertical)
    {
        var button = new W.Button { Style = (Style)FindResource("NavButton") };
        var label = new W.TextBlock { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        label.SetResourceReference(W.TextBlock.TextProperty, page.TitleKey);
        var row = new W.StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Glyph(page.Glyph));
        row.Children.Add(label);
        button.Content = row;
        button.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, page.TitleKey);
        button.Click += (_, _) => ShowPage(page);
        if (!full)
        {
            button.Padding = new Thickness(10);
            button.Margin = vertical ? new Thickness(0, 1, 0, 1) : new Thickness(1, 0, 1, 0);
            button.ToolTip = MenuTip(page.TitleKey);
        }
        _navButtons[page] = (button, label);
        return button;
    }

    private void SelectNav(NavPage selected)
    {
        var vertical = App.Design.MenuPosition is "left" or "right";
        foreach (var (page, (button, label)) in _navButtons)
        {
            button.Tag = page == selected ? "Selected" : null;
            // Yatay menüde yer dardır: adı yalnızca açık olan sayfa gösterir.
            label.Visibility = App.Design.MenuLabels && (vertical || page == selected) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // ---------- Sayfalar ----------

    private void ShowPage(W.TabItem tab) => ShowPage(Pages.First(p => p.Tab == tab));

    private void ShowPage(NavPage page)
    {
        _currentPage = page;
        if (page.Tab != PageClips) { CloseClipPlayer(); EndClipKeyPicking(); }
        var home = page.Tab is null;
        WelcomeView.Visibility = Visibility.Collapsed;
        HomeView.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        if (page.Tab is not null) SettingsTabs.SelectedItem = page.Tab;
        AnimatePageTransition(home ? HomeView : SettingsView);
        WallpaperPageDim.BeginAnimation(OpacityProperty, new DoubleAnimation(home ? 0 : 1, TimeSpan.FromMilliseconds(260)));
        UpdateStatusBar();
        SelectNav(page);

        _pageTimer!.IsEnabled = page.Tab == PageServers;
        if (home) ShowLaunchAccount();
        if (page.Tab == PageServers) { RefreshServersPage(); _ = LookUpFinderCountriesAsync(); }
        else if (page.Tab == PageAccounts) _ = RefreshAvatarsAsync();
        else if (page.Tab == PageAntiAfk) FillAntiAfkGames();
        else if (page.Tab == PageMods) { BuildGameLook(); BuildFileMods(); }
        else if (page.Tab == PageClips) { RefreshClips(); _ = FillMicrophonesAsync(); _ = FillClipAppsAsync(); }
        else if (page.Tab == PageSettings) ShowUsageCard();
        else if (page.Tab == PageStats) { RefreshSessionStatsUi(); _ = CompletePlaytimeNamesAsync(); }
        else if (page.Tab == PageAppearance) RefreshDesigns();
        else if (page.Tab == PageConnection) _ = _refreshConnection?.Invoke();
        UpdateMicMeter();
    }

    /// <summary>Söylenecek bir şey yokken alt çubuk yer kaplamaz; ana sayfa mesajı kendi kartının altında gösterir.</summary>
    private void UpdateStatusBar() =>
        StatusBar.Visibility = _currentPage?.Tab is not null && HasStatusMessage ? Visibility.Visible : Visibility.Collapsed;

    private void BuildConnectionPage()
    {
        var (content, refresh) = CreateConnectionContent(
            (Style)FindResource("PrimaryButton"), _settings.WarpDnsOnly,
            dnsOnly => { _settings.WarpDnsOnly = dnsOnly; SaveSettingsNow(); });
        var panel = (W.StackPanel)content.Content;
        panel.Style = (Style)FindResource("Page");
        panel.Children.Insert(0, new W.TextBlock { Text = UiLocalization.TranslateKey("Conn_Nav"), Style = (Style)FindResource("PageTitle") });
        panel.Children.Insert(1, new W.TextBlock { Text = UiLocalization.TranslateKey("Page_Connection"), Style = (Style)FindResource("PageHint") });
        PageConnection.Content = content;
        _refreshConnection = refresh;
        if (_currentPage?.Tab == PageConnection) _ = refresh();
    }

    // ---------- Arama ----------

    private sealed record SearchHit(string Text, string PageTitle, NavPage Page, FrameworkElement? Target);

    private List<SearchHit> _searchIndex = new();

    private void OpenSearch()
    {
        if (DesignTiles.Children.Count == 0) RefreshDesigns(); // tasarım adları da aransın
        _searchIndex = BuildSearchIndex();
        SearchOverlay.Visibility = Visibility.Visible;
        SearchBox.Text = "";
        RunSearch();
        SearchBox.Focus();
    }

    private void CloseSearch()
    {
        SearchOverlay.Visibility = Visibility.Collapsed;
        SearchResults.ItemsSource = null;
        _searchIndex = new();
    }

    /// <summary>Dizin sayfaların kendi başlık, seçenek ve düğmelerinden çıkar; yeni bir ayar eklenince aramada kendiliğinden bulunur.</summary>
    private List<SearchHit> BuildSearchIndex()
    {
        var hits = new List<SearchHit>();
        foreach (var page in Pages)
        {
            var title = UiLocalization.TranslateKey(page.TitleKey);
            hits.Add(new SearchHit(title, "", page, null));
            if (page.Tab?.Content is DependencyObject content) Collect(content, page, title, hits);
        }
        return hits.DistinctBy(h => (h.Text, h.Page)).ToList();
    }

    private static void Collect(DependencyObject parent, NavPage page, string title, List<SearchHit> hits)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>())
        {
            if (child.Visibility != Visibility.Visible) continue;
            var text = child switch
            {
                W.TextBlock block when block.FontWeight == FontWeights.SemiBold => block.Text,
                W.CheckBox { Content: string check } => check,
                W.Button { Content: string button } => button,
                _ => null,
            };
            if (text?.Length > 2 && text != title) hits.Add(new SearchHit(text, title, page, child));
            if (child is not (W.TextBlock or W.ComboBox)) Collect(child, page, title, hits);
        }
    }

    /// <summary>Büyük/küçük harf ve aksan ayırmaz; "muzik" yazınca "Müzik", "ISI" yazınca "ısı" bulunur.</summary>
    internal static int SearchScore(string text, string query)
    {
        static string Plain(string value) => value.Replace('ı', 'i').Replace('İ', 'I');
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return 0;
        var (score, plain) = (0, Plain(text));
        foreach (var word in words)
        {
            var at = compare.IndexOf(plain, Plain(word), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
            if (at < 0) return 0;
            score += at == 0 ? 3 : !char.IsLetterOrDigit(plain[at - 1]) ? 2 : 1;
        }
        return score;
    }

    /// <summary>Sorgu sayfanın konusuysa o sayfanın ayarları, başka yerde geçen aynı sözcükten önce gelir.</summary>
    private static int ScoreHit(SearchHit hit, string query)
    {
        var own = SearchScore(hit.Text, query) * 2;
        var topic = SearchScore(hit.Page.Keywords, query) > 0;
        return hit.Target is null ? own * 2 + (topic ? 2 : 0) : own == 0 ? 0 : own + (topic ? 1 : 0);
    }

    private void RunSearch()
    {
        var query = SearchBox.Text.Trim();
        var results = query.Length == 0
            ? new List<SearchHit>()
            : _searchIndex.Select(h => (Hit: h, Score: ScoreHit(h, query)))
                .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ThenBy(x => x.Hit.Text.Length).Take(8).Select(x => x.Hit).ToList();
        SearchResults.ItemsSource = results;
        SearchResults.SelectedIndex = results.Count > 0 ? 0 : -1;
        SearchHintText.Text = UiLocalization.TranslateKey(query.Length == 0 ? "Search_Hint" : "Search_Empty");
        SearchHintText.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenHit(SearchHit? hit)
    {
        if (hit is null) return;
        CloseSearch();
        for (DependencyObject? parent = hit.Target; parent is not null; parent = LogicalTreeHelper.GetParent(parent))
            if (parent is W.TabItem inner && inner != hit.Page.Tab) inner.IsSelected = true; // sayfanın içindeki sekme
        ShowPage(hit.Page);
        if (hit.Target is not { } target) return;
        Dispatcher.BeginInvoke(() =>
        {
            target.BringIntoView();
            // Bulunan ayar kısa süre yanıp söner; gözle aramak gerekmez.
            target.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(260))
            {
                AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop,
            });
        }, DispatcherPriority.Loaded);
    }

    private void SearchBox_TextChanged(object sender, W.TextChangedEventArgs e) => RunSearch();

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var count = SearchResults.Items.Count;
        switch (e.Key)
        {
            case Key.Escape: CloseSearch(); break;
            case Key.Enter: OpenHit(SearchResults.SelectedItem as SearchHit); break;
            case Key.Down when count > 0: SearchResults.SelectedIndex = (SearchResults.SelectedIndex + 1) % count; break;
            case Key.Up when count > 0: SearchResults.SelectedIndex = (SearchResults.SelectedIndex + count - 1) % count; break;
            default: return;
        }
        e.Handled = true;
    }

    private void SearchResults_Click(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is SearchHit hit) OpenHit(hit);
    }

    private void SearchOverlay_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == SearchOverlay) CloseSearch();
    }
}
