using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PieStrap.Scenes;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>
/// Kullanıcının kendi tasarımını dosya açmadan değiştirdiği kart. Her değişiklik tasarımın dosyasına yazılır;
/// dosyayı elle düzenlemek de aynı anda çalışır, kart dosyadaki değeri gösterir.
/// </summary>
public partial class MainWindow
{
    private const int MaxUndo = 50;
    private static readonly string[] EditorColors = { "accent", "background", "card", "button", "text" };
    private readonly List<byte[]> _designUndo = new();
    private readonly List<Action<ThemeDesign>> _designSync = new();
    private bool _designEditorOpen, _designSyncing;
    private string? _designEditorFor, _designLastEdit, _pickedColor;
    private DateTime _designLastEditUtc;
    private W.Button? _designUndoButton;

    /// <summary>Kartı seçili tasarıma göre kurar, gizler veya yalnızca değerlerini yeniler.</summary>
    private void RefreshDesignEditor()
    {
        var editable = ThemeService.UserFile(_settings.Design) is not null &&
                       !App.ThemeProblems.Any(p => p.Kind is ThemeProblemKind.Syntax or ThemeProblemKind.Unreadable);
        DesignEditorCard.Visibility = _designEditorOpen && editable ? Visibility.Visible : Visibility.Collapsed;
        if (DesignEditorCard.Visibility != Visibility.Visible) { _designEditorFor = null; return; }

        var key = $"{_settings.Design}|{_settings.Language}";
        if (_designEditorFor != key)
        {
            if (_designEditorFor?.StartsWith(_settings.Design + "|", StringComparison.Ordinal) != true) _designUndo.Clear();
            _designEditorFor = key;
            BuildDesignEditor();
        }
        SyncDesignEditor();
    }

    private void SyncDesignEditor()
    {
        _designSyncing = true;
        try { foreach (var sync in _designSync) sync(App.Design); }
        finally { _designSyncing = false; }
        if (_designUndoButton is not null) _designUndoButton.IsEnabled = _designUndo.Count > 0;
    }

    // ---------- Değiştirme ----------

    /// <param name="step">Aynı adla art arda gelen değişiklikler (sürükleme) tek geri alma adımı sayılır.</param>
    private void EditDesign(string step, params (string? Section, string Name, string Json)[] values)
    {
        if (_designSyncing || ThemeService.UserFile(_settings.Design) is not { } file) return;
        try
        {
            var before = File.ReadAllBytes(file);
            var after = values.Aggregate(before, (json, v) => ThemeService.WithValue(json, v.Section, v.Name, v.Json));
            if (after.AsSpan().SequenceEqual(before)) return;
            var now = DateTime.UtcNow;
            if (step != _designLastEdit || now - _designLastEditUtc > TimeSpan.FromSeconds(1.5) || _designUndo.Count == 0)
            {
                _designUndo.Add(before);
                if (_designUndo.Count > MaxUndo) _designUndo.RemoveAt(0);
            }
            (_designLastEdit, _designLastEditUtc) = (step, now);
            File.WriteAllBytes(file, after);
            ApplyAppearance();
            // Kutucuklar, dosya izleyicisi kısa süre sonra haber verince yenilenir.
            SyncDesignEditor();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { ShowError("Tema düzenlenemedi", "Tema açılamadı", ex); }
    }

    private void UndoDesign()
    {
        if (_designUndo.Count == 0 || ThemeService.UserFile(_settings.Design) is not { } file) return;
        try
        {
            File.WriteAllBytes(file, _designUndo[^1]);
            _designUndo.RemoveAt(_designUndo.Count - 1);
            _designLastEdit = null;
            ApplyAppearance();
            SyncDesignEditor();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError("Tema düzenlenemedi", "Tema açılamadı", ex); }
    }

    private void EditDesignColor(string name, Color color) =>
        EditDesign("color." + name, ThemeService.WithRelatedColors(name, color, CurrentDesignColor)
            .Select(c => ((string?)"colors", c.Name, $"\"#{c.Color.R:X2}{c.Color.G:X2}{c.Color.B:X2}\"")).ToArray());

    private Color CurrentDesignColor(string name) => ((SolidColorBrush)FindResource(ThemeService.BrushFor(name))).Color;

    // ---------- Düğmeler ----------

    private void CustomizeDesign_Click(object sender, RoutedEventArgs e)
    {
        if (ThemeService.UserFile(_settings.Design) is not null)
        {
            _designEditorOpen = !_designEditorOpen;
            RefreshDesigns();
        }
        else
        {
            try
            {
                var id = ThemeService.Copy(_settings.Design);
                WatchThemes();
                _designEditorOpen = true;
                SelectDesign(id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError("Tema düzenlenemedi", "Tema açılamadı", ex); return; }
        }
        if (_designEditorOpen) Dispatcher.BeginInvoke(() => DesignEditorCard.BringIntoView(), System.Windows.Threading.DispatcherPriority.Background);
    }

    private async void DeleteDesign_Click(object sender, RoutedEventArgs e)
    {
        if (ThemeService.UserFolder(_settings.Design) is not { } folder) return;
        if (MessageBox.Show(this, UiLocalization.FormatKey("Theme_DeleteAsk", Path.GetFileName(folder)), UiLocalization.TranslateKey("Theme_Delete"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, "Dlg_Delete") != MessageBoxResult.Yes) return;
        SelectDesign(ThemeService.DefaultId);
        try
        {
            await Task.Delay(300); // arka plan videosu kapanıp dosyayı bıraksın
            await Task.Run(() => Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(folder,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException) { ShowError("Tasarım silinemedi", "Tasarımı sil", ex); }
        RefreshDesigns();
    }

    // ---------- Kart ----------

    private void BuildDesignEditor()
    {
        _designSync.Clear();
        _pickedColor = null;
        DesignEditorPanel.Children.Clear();

        _designUndoButton = new W.Button { Content = UiLocalization.TranslateKey("Edit_Undo"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 0, 0, 0) };
        _designUndoButton.Click += (_, _) => UndoDesign();
        W.DockPanel.SetDock(_designUndoButton, W.Dock.Right);
        DesignEditorPanel.Children.Add(new W.DockPanel
        {
            Children =
            {
                _designUndoButton,
                new W.StackPanel { Children = { EditorText(Path.GetFileName(ThemeService.UserFolder(_settings.Design))!, "CardTitle"), EditorText(UiLocalization.TranslateKey("Edit_Hint"), "CardHint") } },
            },
        });

        EditorTitle("Edit_Colors");
        BuildColorEditor();

        EditorTitle("Edit_Shape");
        EditorSlider("Edit_CardRadius", 0, 32, 1, d => d.CardRadius, v => [("card", "radius", v)]);
        // Yazı kutuları düğmelere uyar; ayrı bir ayar yalnızca dosyada var.
        EditorSlider("Edit_ButtonRadius", 0, 32, 1, d => d.ButtonRadius,
            v => [("button", "radius", v), ("input", "radius", Number(Math.Min(20, double.Parse(v, CultureInfo.InvariantCulture))))]);
        EditorSlider("Edit_Border", 0, 4, 1, d => d.CardBorder, v => [("card", "border", v), ("button", "border", v)], onRelease: true);
        EditorSlider("Edit_Spacing", 0.6, 1.6, 0.1, d => d.Spacing, v => [(null, "spacing", v)], onRelease: true, percent: true);
        EditorChoice("Edit_Font", Fonts.SystemFontFamilies.Select(f => f.Source).Order(StringComparer.CurrentCultureIgnoreCase).Select(f => (f, f)),
            d => d.Font, v => [(null, "font", JsonSerializer.Serialize(v))]);

        EditorCheck("Edit_LaunchPieces", d => d.LaunchPieces, v => ("button", "pieces", v));

        EditorTitle("Edit_Menu");
        EditorChoice("Edit_MenuPosition", new[] { "left", "right", "top", "bottom" }.Select(p => (p, UiLocalization.TranslateKey(p switch
        {
            "right" => "Edit_Right", "top" => "Edit_Top", "bottom" => "Edit_Bottom", _ => "Edit_Left",
        }))), d => d.MenuPosition, v => [("menu", "position", $"\"{v}\"")]);
        EditorCheck("Edit_MenuLabels", d => d.MenuLabels, v => ("menu", "labels", v));
        EditorCheck("Edit_MenuFloating", d => d.MenuFloating, v => ("menu", "floating", v));

        EditorTitle("Edit_SceneTitle");
        var scene = EditorChoice("Edit_Scene", Scene.Names.Prepend("").Select(s => (s, s switch
        {
            "karasu" => "Karasu", "torii" => "Torii", "sakura" => "Sakura", "newyear" => "New Year", "puzzle" => "Puzzle",
            "rain" => UiLocalization.TranslateKey("Edit_Rain"), _ => UiLocalization.TranslateKey("Edit_NoScene"),
        })), d => d.Scene, v => [("window", "scene", $"\"{v}\"")]);
        var ownImage = EditorText(UiLocalization.TranslateKey("Edit_OwnImage"), "CardHint");
        DesignEditorPanel.Children.Add(ownImage);
        var wallpaperOnly = new[]
        {
            EditorSlider("Edit_Dim", 0, 1, 0.02, d => d.ImageDim, v => [("window", "dim", v)], percent: true),
            EditorSlider("Edit_Blur", 0, 60, 2, d => d.ImageBlur, v => [("window", "blur", v)]),
            EditorSlider("Edit_Opacity", 0.2, 1, 0.02, d => d.CardOpacity, v => [("card", "opacity", v)], percent: true),
        };
        _designSync.Add(d =>
        {
            scene.IsEnabled = d.Image.Length == 0;
            ownImage.Visibility = d.Image.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var row in wallpaperOnly) row.Visibility = d.HasWallpaper ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    private void BuildColorEditor()
    {
        var swatches = new W.WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        var picker = new ColorPicker { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 10) };
        picker.Changed += color => { if (_pickedColor is { } name) EditDesignColor(name, color); };
        foreach (var name in EditorColors)
        {
            var label = UiLocalization.TranslateKey(name switch
            {
                "accent" => "Edit_ColorAccent", "background" => "Edit_ColorBackground", "card" => "Edit_ColorCard", "button" => "Edit_ColorButton", _ => "Edit_ColorText",
            });
            var circle = new W.Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(2), HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
            var button = new W.Button
            {
                Style = (Style)FindResource("TileButton"), Width = 92, Padding = new Thickness(6, 10, 6, 8), Margin = new Thickness(0, 0, 8, 8),
                Content = new W.StackPanel { Children = { circle, new W.TextBlock { Text = label, FontSize = 12, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) } } },
            };
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) =>
            {
                picker.Flush();
                _pickedColor = _pickedColor == name ? null : name;
                SyncDesignEditor();
            };
            _designSync.Add(_ =>
            {
                circle.Background = new SolidColorBrush(CurrentDesignColor(name));
                circle.SetResourceReference(W.Border.BorderBrushProperty, "ButtonBorderBrush");
                button.SetResourceReference(BorderBrushProperty, _pickedColor == name ? "AccentBrush" : "BorderBrushColor");
            });
            swatches.Children.Add(button);
        }

        var warning = EditorText(UiLocalization.TranslateKey("Edit_LowContrast"), "CardHint");
        warning.Margin = new Thickness(0, 0, 0, 8);
        warning.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xC2, 0x5A));
        var reset = new W.Button { Content = UiLocalization.TranslateKey("Edit_ResetColors"), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
        reset.Click += (_, _) => { _pickedColor = null; EditDesign("colors", (null, "colors", "{}")); RefreshDesigns(); };
        DesignEditorPanel.Children.Add(swatches);
        DesignEditorPanel.Children.Add(picker);
        DesignEditorPanel.Children.Add(warning);
        DesignEditorPanel.Children.Add(reset);
        _designSync.Add(d =>
        {
            picker.Visibility = _pickedColor is null ? Visibility.Collapsed : Visibility.Visible;
            if (_pickedColor is { } name && !picker.IsMouseCaptureWithin && !picker.IsKeyboardFocusWithin) picker.Show(CurrentDesignColor(name));
            var text = CurrentDesignColor("text");
            warning.Visibility = Math.Min(ThemeService.Contrast(text, CurrentDesignColor("card")), ThemeService.Contrast(text, CurrentDesignColor("background"))) < 4.5
                ? Visibility.Visible : Visibility.Collapsed;
            reset.Visibility = d.Colors.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    private static string Number(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

    private W.TextBlock EditorText(string text, string style) => new() { Text = text, Style = (Style)FindResource(style) };

    private void EditorTitle(string key)
    {
        var title = EditorText(UiLocalization.TranslateKey(key), "CardTitle");
        title.FontSize = 13.5;
        title.Margin = new Thickness(0, 18, 0, 8);
        DesignEditorPanel.Children.Add(title);
    }

    private W.Grid EditorRow(string key, FrameworkElement control)
    {
        var row = new W.Grid { Margin = new Thickness(0, 4, 0, 4), MinHeight = 28 };
        row.ColumnDefinitions.Add(new W.ColumnDefinition { Width = new GridLength(190) });
        row.ColumnDefinitions.Add(new W.ColumnDefinition { MaxWidth = 300 });
        row.ColumnDefinitions.Add(new W.ColumnDefinition { Width = new GridLength(56) });
        var label = UiLocalization.TranslateKey(key);
        AutomationProperties.SetName(control, label);
        control.VerticalAlignment = VerticalAlignment.Center;
        W.Grid.SetColumn(control, 1);
        row.Children.Add(new W.TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) });
        row.Children.Add(control);
        DesignEditorPanel.Children.Add(row);
        return row;
    }

    /// <param name="onRelease">Sayfanın yerleşimini değiştiren ayarlar bırakınca uygulanır; yoksa çubuk farenin altından kayar.</param>
    private W.Grid EditorSlider(string key, double min, double max, double step, Func<ThemeDesign, double> read,
        Func<string, (string? Section, string Name, string Json)[]> write, bool onRelease = false, bool percent = false)
    {
        var slider = new W.Slider { Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2 };
        var value = new W.TextBlock { TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        value.SetResourceReference(ForegroundProperty, "TextMuted");
        W.Grid.SetColumn(value, 2);
        var dragging = false;
        void Apply() => EditDesign(key, write(Number(slider.Value)));
        void ShowValue() => value.Text = percent ? $"{Math.Round(slider.Value * 100)}%" : Number(slider.Value);
        slider.ValueChanged += (_, _) =>
        {
            ShowValue();
            if (!_designSyncing && !(onRelease && dragging)) Apply();
        };
        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => dragging = true));
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { dragging = false; if (onRelease) Apply(); }));
        _designSync.Add(d => { if (!dragging) slider.Value = read(d); ShowValue(); });
        var row = EditorRow(key, slider);
        row.Children.Add(value);
        return row;
    }

    private W.ComboBox EditorChoice(string key, IEnumerable<(string Value, string Text)> choices, Func<ThemeDesign, string> read,
        Func<string, (string? Section, string Name, string Json)[]> write)
    {
        var box = new W.ComboBox { SelectedValuePath = "Tag", MaxDropDownHeight = 280 };
        foreach (var (value, text) in choices) box.Items.Add(new W.ComboBoxItem { Tag = value, Content = text });
        box.SelectionChanged += (_, _) => { if (!_designSyncing && box.SelectedValue is string value) EditDesign(key, write(value)); };
        _designSync.Add(d => box.SelectedItem = box.Items.Cast<W.ComboBoxItem>().FirstOrDefault(i => string.Equals((string)i.Tag, read(d), StringComparison.OrdinalIgnoreCase)));
        EditorRow(key, box);
        return box;
    }

    private void EditorCheck(string key, Func<ThemeDesign, bool> read, Func<string, (string? Section, string Name, string Json)> write)
    {
        var box = new W.CheckBox { Content = UiLocalization.TranslateKey(key), Margin = new Thickness(0, 4, 0, 4) };
        box.Click += (_, _) => EditDesign(key, write(box.IsChecked == true ? "true" : "false"));
        _designSync.Add(d => box.IsChecked = read(d));
        DesignEditorPanel.Children.Add(box);
    }
}
