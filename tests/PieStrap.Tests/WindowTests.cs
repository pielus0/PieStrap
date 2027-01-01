using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PieStrap.Models;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

[CollectionDefinition("Window", DisableParallelization = true)]
public sealed class WindowCollection;

/// <summary>Gerçek pencereyi ekran dışında açıp bütün sayfaları dolaşır. Birim testlerinin göremediği hataları arar: açılmayan sayfa, eksik yazı, kırık bağlama.</summary>
[Collection("Window")]
public class WindowTests
{
    [Fact]
    public void EveryPageOpensInEveryDesignAndBothLanguages()
    {
        var problems = new List<string>();
        var visited = 0;
        var thread = new Thread(() =>
        {
            try { Run(problems, ref visited); }
            catch (Exception ex) { problems.Add(ex.ToString()); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(3)), "Pencere üç dakikada bitmedi.");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Distinct().Take(20)));
        Assert.True(visited >= 2 * 12 + 10, $"Yalnızca {visited} ekran açıldı.");
    }

    private static void Run(List<string> problems, ref int visited)
    {
        // Gerçek açılışta WPF kurar; yoksa beklenen işler başka iş parçacığında sürer.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var folder = Path.Combine(TestData.Folder, "PieStrap");
        Directory.CreateDirectory(folder);
        var now = DateTime.UtcNow;
        File.WriteAllText(Path.Combine(folder, "settings.json"), JsonSerializer.Serialize(new AppSettings
        {
            Language = "tr", FirstRunCompleted = true, FetchGameInfo = false, CheckForUpdates = false, ShareUsage = false, EnableNotifications = false, WeeklySummary = false,
            FavoritePlaceIds = ["1818"], GamePlaytimeSeconds = new() { ["1818"] = 3600 }, TotalTrackedSeconds = 3600, TotalSessionCount = 1,
            GameSessions = [new() { PlaceId = "1818", StartedAtUtc = now.AddHours(-2), EndedAtUtc = now.AddHours(-1), DurationSeconds = 3600, FpsTotal = 1200, FpsSampleCount = 10 }],
            ServerHistory =
            [
                new() { JobId = "new", PlaceId = "1818", LastJoinedUtc = now.AddDays(-1) }, new() { JobId = "old", PlaceId = "1818", LastJoinedUtc = now.AddDays(-30) },
                new() { JobId = "blocked", PlaceId = "1818", LastJoinedUtc = now.AddDays(-30), Blocked = true },
            ],
        }));

        var bindings = new BindingErrors();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var app = new App();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.DispatcherUnhandledException += (_, e) => { problems.Add("Yakalanmayan: " + e.Exception); e.Handled = true; };
        var settings = new SettingsService().Load();
        UiLocalization.SetLanguage(settings.Language);
        App.ApplyAppearance(settings);
        var window = new MainWindow { Left = -4000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        Wait(400);

        foreach (var language in new[] { "tr", "en" })
        {
            window.LanguageBox.SelectedItem = window.LanguageBox.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == language);
            Wait(150);
            foreach (var page in window.TestPages)
            {
                window.TestShow(page);
                Wait(80);
                Look(window, $"{language} sayfa {page}", problems);
                visited++;
            }
        }
        foreach (var design in ThemeService.List().Where(t => t.BuiltIn).Select(t => t.Id))
        {
            window.TestDesign(design);
            window.TestShow(window.TestPages[visited % window.TestPages.Count]);
            Wait(80);
            Look(window, $"tasarım {design}", problems);
            visited++;
        }

        // Köşe ve düğmeler açıkken pencere boyutu ve içerik bozulmamalı.
        foreach (var buttons in new[] { "dots", "windows" })
        {
            window.WindowButtonsBox.SelectedValue = buttons;
            window.WindowFrameCheck.IsChecked = true;
            Wait(80);
            if (window.WindowStrip.ActualHeight < 20) problems.Add($"Üst çubuk görünmüyor ({buttons}).");
            Look(window, $"çerçeve {buttons}", problems);
        }
        window.WindowFrameCheck.IsChecked = false;
        Wait(80);
        if (window.WindowStrip.IsVisible) problems.Add("Çerçeve kapatılınca üst çubuk kaldı.");

        var saved = new SettingsService().Load().ServerHistory.Select(s => s.JobId).Order().ToList();
        if (!saved.SequenceEqual(["blocked", "new"])) problems.Add("Sunucu geçmişi: " + string.Join(", ", saved));
        problems.AddRange(bindings.Lines);
        var log = Path.Combine(folder, "logs", "fstrap.log");
        if (File.Exists(log)) problems.AddRange(File.ReadAllLines(log).Where(l => l.Contains("Yakalanmayan") || l.Contains("arayüz hatası")));
        PresentationTraceSources.DataBindingSource.Listeners.Remove(bindings);
        window.Close();
        Wait(300);
        app.Shutdown();
        Dispatcher.CurrentDispatcher.InvokeShutdown();
    }

    /// <summary>Görünen yazılar arasında çeviri anahtarı ya da boş başlık kalmış mı.</summary>
    private static void Look(Window window, string where, List<string> problems)
    {
        window.UpdateLayout();
        var texts = Visible<TextBlock>(window).Select(t => t.Text).Where(t => t.Length > 0).ToList();
        if (texts.Count < 15) problems.Add($"{where}: yalnızca {texts.Count} yazı görünüyor.");
        problems.AddRange(texts.Where(t => Regex.IsMatch(t, @"^[A-Z][A-Za-z]+_[A-Za-z0-9_]+$")).Select(t => $"{where}: çevrilmemiş anahtar {t}"));
        problems.AddRange(texts.Where(t => Regex.IsMatch(t, @"\{\d\}")).Select(t => $"{where}: doldurulmamış yer {t}"));
    }

    private static IEnumerable<T> Visible<T>(DependencyObject parent) where T : UIElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is T match) yield return match;
            foreach (var inner in Visible<T>(child)) yield return inner;
        }
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Lines { get; } = new();
        public override void Write(string? message) { }
        public override void WriteLine(string? message) { if (message is not null) Lines.Add("Bağlama: " + message); }
    }
}
