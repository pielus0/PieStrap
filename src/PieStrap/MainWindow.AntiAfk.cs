using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using PieStrap.Models;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Anti-AFK: kullanıcı kısa süre uzaktayken Roblox'un hareketsizlik yüzünden oyundan çıkarmasını önler.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _afkTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<int, AntiAfkClock> _afkClocks = new();
    private uint _afkInputTick;
    private DateTime _afkUserInputUtc = DateTime.UtcNow;
    private bool _afkBusy;

    private void InitAntiAfk()
    {
        if (_settings.AntiAfkHours is not (1 or 2 or 4)) _settings.AntiAfkHours = 2;
        _settings.AntiAfkOffPlaceIds ??= new();
        AntiAfkCheck.IsChecked = _settings.AntiAfkEnabled;
        AntiAfkHoursBox.SelectedValue = _settings.AntiAfkHours.ToString(System.Globalization.CultureInfo.InvariantCulture);
        AntiAfkHoursBox.IsEnabled = _settings.AntiAfkEnabled;
        _afkTimer.Tick += async (_, _) => await TickAntiAfkAsync();
        ApplyAntiAfk();
    }

    private void ApplyAntiAfk()
    {
        _afkClocks.Clear();
        _afkInputTick = DesktopInput.LastInputTick();
        _afkUserInputUtc = DateTime.UtcNow;
        _afkTimer.IsEnabled = _settings.AntiAfkEnabled;
        ShowAntiAfkStatus();
    }

    private sealed record RobloxWindow(int ProcessId, DateTime StartedUtc, IntPtr Handle);

    private static List<RobloxWindow> FindRobloxWindows()
    {
        var windows = new List<RobloxWindow>();
        foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
            using (process)
                try
                {
                    if (!process.HasExited && process.MainWindowHandle != IntPtr.Zero)
                        windows.Add(new(process.Id, process.StartTime.ToUniversalTime(), process.MainWindowHandle));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return windows;
    }

    private async Task TickAntiAfkAsync()
    {
        if (_afkBusy) return;
        _afkBusy = true;
        try
        {
            var windows = await Task.Run(FindRobloxWindows);
            var now = DateTime.UtcNow;
            var tick = DesktopInput.LastInputTick();
            var userInput = tick != _afkInputTick | DesktopInput.GamepadMoved();
            _afkInputTick = tick;
            if (userInput) _afkUserInputUtc = now;

            foreach (var gone in _afkClocks.Keys.Except(windows.Select(w => w.ProcessId)).ToList()) _afkClocks.Remove(gone);
            var front = userInput ? DesktopInput.ForegroundProcessId() : 0;
            foreach (var window in windows)
            {
                if (!_afkClocks.TryGetValue(window.ProcessId, out var clock))
                    _afkClocks[window.ProcessId] = clock = new AntiAfkClock(now, window.StartedUtc);
                if (front == window.ProcessId) clock.UserActive(now);
                if (AntiAfkOffFor(_settings, _activePlaceId)) continue;

                var step = clock.Next(DateTime.UtcNow, DateTime.UtcNow - _afkUserInputUtc, TimeSpan.FromHours(_settings.AntiAfkHours));
                if (step == AntiAfkStep.Stop) AnnounceAntiAfkStop(clock);
                if (step != AntiAfkStep.Press) continue;

                // Roblox'un ana ekranında hareketsizlik sınırı yok; oyunda değilken pencere öne gelmesin.
                var pressed = (!_settings.TrackGameActivity || await Task.Run(() => ServerRegionService.IsInGame(window.StartedUtc.AddSeconds(-5)))) &&
                              _settings.AntiAfkEnabled && await Task.Run(() => DesktopInput.NudgeCamera(window.Handle));
                if (pressed) clock.Pressed(DateTime.UtcNow); else clock.RetryLater(DateTime.UtcNow);
                // Kendi bastığımız tuş kullanıcının girdisi sayılmasın.
                _afkInputTick = DesktopInput.LastInputTick();
            }
            ShowAntiAfkStatus();
        }
        catch (Exception ex) { AppLog.Write("Anti-AFK çalışırken hata oluştu.", ex); }
        finally { _afkBusy = false; }
    }

    internal static bool AntiAfkOffFor(AppSettings settings, string? placeId) => settings.AntiAfkOffPlaceIds.Any(p => GamePlaces.SameGame(p, placeId));

    private void AnnounceAntiAfkStop(AntiAfkClock clock)
    {
        if (clock.StopAnnounced) return;
        clock.StopAnnounced = true;
        if (clock.Presses > 0 && _settings.EnableNotifications)
            _windowsNotifications.Show("Anti-AFK", UiLocalization.FormatKey("Afk_Stopped", _settings.AntiAfkHours));
    }

    private void ShowAntiAfkStatus()
    {
        var off = AntiAfkOffFor(_settings, _activePlaceId);
        var last = _afkClocks.Values.Where(c => c.LastPressUtc is not null).MaxBy(c => c.LastPressUtc);
        AntiAfkStatus.Text = !_settings.AntiAfkEnabled ? ""
            : _afkClocks.Count == 0 ? UiLocalization.TranslateKey("Afk_StatusNoRoblox")
            : off ? UiLocalization.TranslateKey("Afk_StatusOffHere")
            : _afkClocks.Values.All(c => c.StopAnnounced) ? UiLocalization.FormatKey("Afk_Stopped", _settings.AntiAfkHours)
            : last is null ? UiLocalization.TranslateKey("Afk_StatusWaiting")
            : UiLocalization.FormatKey("Afk_StatusPressed", last.LastPressUtc!.Value.ToLocalTime().ToString("t", UiLocalization.Culture), last.Presses);
        AntiAfkStatus.Visibility = AntiAfkStatus.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AntiAfkCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var enable = AntiAfkCheck.IsChecked == true;
        if (enable && MessageBox.Show(this, UiLocalization.TranslateKey("Afk_Confirm"), "Anti-AFK",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_TurnOn") != MessageBoxResult.Yes)
        {
            _loading = true;
            AntiAfkCheck.IsChecked = false;
            _loading = false;
            return;
        }
        _settings.AntiAfkEnabled = enable;
        AntiAfkHoursBox.IsEnabled = enable;
        SaveSettingsNow();
        ApplyAntiAfk();
    }

    private void AntiAfkHours_Changed(object sender, W.SelectionChangedEventArgs e)
    {
        if (_loading || AntiAfkHoursBox.SelectedValue is not string value || !int.TryParse(value, out var hours)) return;
        _settings.AntiAfkHours = hours;
        foreach (var clock in _afkClocks.Values) clock.StopAnnounced = false;
        SaveSettingsNow();
        ShowAntiAfkStatus();
    }

    /// <summary>Bazı oyunlar AFK kalmayı yasaklar; favori ve son oyunlar tek tek kapatılabilir.</summary>
    private void FillAntiAfkGames()
    {
        AntiAfkGames.Children.Clear();
        var names = new GameInfoService(AppHttp.Shared);
        var places = new[] { FavoriteGamesList.ItemsSource, RecentGamesList.ItemsSource }.OfType<IEnumerable<RecentGameItem>>()
            .SelectMany(g => g).Select(g => g.PlaceId);
        if (_activePlaceId is { } active) places = places.Prepend(active);
        foreach (var place in places.Concat(_settings.AntiAfkOffPlaceIds).Where(p => DesktopShortcutService.IsValidPlaceId(p)).DistinctBy(GamePlaces.Root).ToList())
        {
            var box = new W.CheckBox
            {
                Content = new W.TextBlock { Text = names.GetCached(place).Name ?? place, TextTrimming = TextTrimming.CharacterEllipsis },
                IsChecked = !AntiAfkOffFor(_settings, place),
            };
            box.Click += (_, _) =>
            {
                _settings.AntiAfkOffPlaceIds.RemoveAll(p => GamePlaces.SameGame(p, place));
                if (box.IsChecked != true) _settings.AntiAfkOffPlaceIds.Add(place);
                SaveSettingsNow();
                ShowAntiAfkStatus();
            };
            AntiAfkGames.Children.Add(box);
        }
        AntiAfkNoGames.Visibility = AntiAfkGames.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
