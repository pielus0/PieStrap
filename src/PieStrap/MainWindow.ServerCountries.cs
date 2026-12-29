using System.Windows;
using PieStrap.Services;

namespace PieStrap;

/// <summary>Sunucu bulucudaki ülkeler: kullanıcı açtıysa görünen sunucuların yeri girmeden önce, tek tek ve aralıklı sorulur.</summary>
public partial class MainWindow
{
    // İlk aramada bu kadar sunucu sorulur; "Daha fazla göster" her seferinde bir adım ekler.
    private const int FinderFirstLookups = 12;
    // JobId → ülke; null: soruldu ama öğrenilemedi, yeniden sorulmaz.
    private readonly Dictionary<string, string?> _finderCountries = new(StringComparer.Ordinal);
    private CancellationTokenSource? _countryLookup;
    private ServerAddressWindow? _addressWindow;
    private List<string>? _finderFrozen; // sorulurken satırlar yer değiştirmesin
    private DateTime _countryPauseUntilUtc;
    private string? _countryNote;

    private bool FinderCountriesOn => _settings.ShowCountryBeforeJoin;

    private void FinderCountriesCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || FinderCountriesCheck.IsChecked == FinderCountriesOn) return;
        if (FinderCountriesCheck.IsChecked == true) { AskForFinderCountries(); return; }
        StopCountryLookup();
        _settings.ShowCountryBeforeJoin = false;
        SaveSettingsNow();
        FillServerFinder();
    }

    private void AskForFinderCountries()
    {
        if (LookupAccount() is not { } name)
        {
            FinderCountriesCheck.IsChecked = false;
            MessageBox.Show(this, UiLocalization.TranslateKey("Finder_CountryNeedsAccount"), UiLocalization.TranslateKey("Finder_ShowCountries"));
            return;
        }
        var agreed = MessageBox.Show(this, UiLocalization.FormatKey("Finder_CountryConsent", name), UiLocalization.TranslateKey("Finder_ShowCountries"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_TurnOn") == MessageBoxResult.Yes;
        if (agreed)
        {
            _settings.ShowCountryBeforeJoin = true;
            LookupLocationCheck.IsChecked = true; // adresin ülkesi de sorulabilsin
            SaveSettingsNow();
        }
        FinderCountriesCheck.IsChecked = agreed;
        if (!agreed) return;
        _finderSort = null; // yakınlar başa gelsin
        FillServerFinder();
        _ = LookUpFinderCountriesAsync();
    }

    private string? LookupAccount() => !_settings.SaveAccountNames ? null
        : _settings.SavedAccountNames.Find(n => string.Equals(n, _settings.SelectedAccountName, StringComparison.OrdinalIgnoreCase)) ?? _settings.SavedAccountNames.FirstOrDefault();

    private string? FinderCountry(PublicServer server, Models.ServerEntry? known) => known?.Country ?? (FinderCountriesOn ? _finderCountries.GetValueOrDefault(server.Id) : null);

    /// <summary>Küçük olan daha yakındır: ölçülmüş ping, sonra kullanıcının bölgesi, sonra uzaklar, en sonda henüz sorulmayanlar.</summary>
    private double FinderDistance(PublicServer server, Models.ServerEntry? known, string? homeRegion)
    {
        if (known?.PingMs is { } own) return own;
        if (FinderCountry(server, known) is not { } country) return _finderCountries.ContainsKey(server.Id) ? 30_000 : 40_000;
        return ServerPingService.Typical(_settings, country) ?? (homeRegion is not null && ServerPingService.RegionOf(country) == homeRegion ? 10_000 : 20_000);
    }

    private string? FinderHomeRegion() =>
        ServerPingService.RegionOf(ServerPingService.Compare(_settings).FirstOrDefault()?.Country) ?? (string.IsNullOrEmpty(_settings.PreferredRegion) ? null : _settings.PreferredRegion);

    private void StopCountryLookup()
    {
        _countryLookup?.Cancel();
        _addressWindow?.Close();
        _addressWindow = null;
    }

    /// <summary>Sıradaki sunucuların ülkesini sorar. Zaten sürüyorsa süren tur yeni satırları da alır.</summary>
    private async Task LookUpFinderCountriesAsync()
    {
        if (!FinderCountriesOn || _countryLookup is not null || _finderPlace is null || DateTime.UtcNow < _countryPauseUntilUtc) return;
        using var cts = new CancellationTokenSource();
        _countryLookup = cts;
        _countryNote = null;
        var (asked, failures) = (false, 0);
        try
        {
            while (!cts.IsCancellationRequested && _currentPage.Tab == PageServers && _finderPlace is { } place && NextToLookUp() is { } server)
            {
                ShowCountryProgress(UiLocalization.TranslateKey("Finder_CountryAsking"));
                if (_addressWindow is null)
                {
                    if (LookupAccount() is not { } name) { _countryNote = UiLocalization.TranslateKey("Finder_CountryNeedsAccount"); break; }
                    _addressWindow = new ServerAddressWindow(AccountSessions.DirectoryFor(name));
                    if (await _addressWindow.OpenAsync(cts.Token) is var signedIn && signedIn != true)
                    {
                        _countryNote = signedIn == false ? UiLocalization.FormatKey("Finder_CountrySignedOut", name) : UiLocalization.TranslateKey("Finder_CountryFailed");
                        break;
                    }
                }
                // Hesap sınırlanmasın diye istekler aralıklıdır.
                if (asked) await Task.Delay(Random.Shared.Next(1500, 2000), cts.Token);
                asked = true;
                var reply = await _addressWindow.AskAsync(place, server.Id, cts.Token);
                if (reply.State is ServerAddressState.SlowDown or ServerAddressState.SignedOut)
                {
                    AppLog.Write("Sunucu ülkesi sorulamadı: " + reply.Detail);
                    if (reply.State == ServerAddressState.SlowDown) _countryPauseUntilUtc = DateTime.UtcNow.AddMinutes(2);
                    _countryNote = reply.State == ServerAddressState.SlowDown ? UiLocalization.TranslateKey("Finder_SlowDown") : UiLocalization.FormatKey("Finder_CountrySignedOut", LookupAccount() ?? "");
                    break;
                }
                var country = reply.Ip is null ? null : await CountryOfIpAsync(reply.Ip);
                _finderCountries[server.Id] = country;
                UpdateFinderRow(server);
                if (reply.State == ServerAddressState.Failed || reply.Ip is not null && country is null)
                {
                    AppLog.Write("Sunucu ülkesi öğrenilemedi: " + reply.Detail);
                    if (++failures < 3) continue;
                    _countryPauseUntilUtc = DateTime.UtcNow.AddMinutes(1);
                    _countryNote = UiLocalization.TranslateKey("Finder_CountryFailed");
                    break;
                }
                failures = 0;
            }
        }
        catch (Exception) when (cts.IsCancellationRequested) { }
        catch (Exception ex)
        {
            AppLog.Write("Sunucu ülkeleri sorulamadı.", ex);
            _countryPauseUntilUtc = DateTime.UtcNow.AddMinutes(1);
            _countryNote = UiLocalization.TranslateKey("Finder_CountryFailed");
        }
        finally
        {
            _addressWindow?.Close();
            _addressWindow = null;
            _countryLookup = null;
            _finderFrozen = null;
            FillServerFinder();
        }
    }

    private PublicServer? NextToLookUp()
    {
        var history = FinderHistory();
        var servers = FinderOrder(history);
        _finderFrozen ??= servers.Select(s => s.Id).ToList();
        return servers.Take(FinderSort == ServerSort.Closest ? _finderShown + FinderFirstLookups - FinderStep : _finderShown)
            .FirstOrDefault(s => FinderCountry(s, history.GetValueOrDefault(s.Id)) is null && !_finderCountries.ContainsKey(s.Id));
    }

    private async Task<string?> CountryOfIpAsync(string ip)
    {
        if (_countryByIp.TryGetValue(ip, out var known)) return known;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            return _countryByIp[ip] = ServerRegionService.GetCountryCode(await ServerRegionService.LookupAsync(ip, AppHttp.Shared, timeout.Token));
        }
        catch (Exception ex) { AppLog.Write("Sunucu konumu alınamadı.", ex); return null; }
    }
}
