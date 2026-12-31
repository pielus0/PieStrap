using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>
/// Windows'un ileti kutusunun yerine geçen, tasarımın renklerini kullanan pencere. Çağrılar aynı kalır
/// (bkz. GlobalUsings.cs); düğmeler Windows'un değil uygulamanın dilindedir.
/// </summary>
public partial class AppDialog : Window
{
    private readonly bool _safeFirst;
    private MessageBoxResult _result;

    public static MessageBoxResult Show(string text, string title, MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, string? yes = null, string? no = null) =>
        Show(null, text, title, buttons, image, yes, no);

    /// <param name="yes">Onay düğmesinin metin anahtarı, ör. "Dlg_Delete". Ne olacağını söyleyen bir fiil olmalı.</param>
    /// <param name="content">Metnin üstünde gösterilecek örnek.</param>
    /// <param name="no">İkinci düğmenin metin anahtarı; verilmezse "Vazgeç".</param>
    public static MessageBoxResult Show(Window? owner, string text, string title = "PieStrap", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, string? yes = null, string? no = null, UIElement? content = null)
    {
        owner ??= Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;
        if (owner is not { IsVisible: true } || owner.WindowState == WindowState.Minimized) owner = null;

        var dialog = new AppDialog(text, title, buttons, image, yes, no);
        if (content is not null) dialog.Body.Children.Insert(1, new W.Border { Child = content, Margin = new Thickness(0, 18, 0, 0) });
        if (owner is null)
        {
            // PieStrap saatin yanındayken de pencere kaybolmasın.
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.ShowInTaskbar = dialog.Topmost = true;
            dialog.ShowDialog();
            return dialog._result;
        }

        dialog.Owner = owner;
        dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var behind = owner.Content as UIElement;
        var opacity = behind?.Opacity ?? 1;
        if (behind is not null) behind.Opacity = opacity * 0.45;
        try { dialog.ShowDialog(); }
        finally { if (behind is not null) behind.Opacity = opacity; }
        return dialog._result;
    }

    internal AppDialog(string text, string title, MessageBoxButton buttons, MessageBoxImage image, string? yes, string? no)
    {
        InitializeComponent();
        TitleBar.AttachBorderless(this);
        Title = Heading.Text = title;
        _safeFirst = image == MessageBoxImage.Warning;

        var (glyph, color) = image switch
        {
            MessageBoxImage.Error => ("\uEA39", "#EF7278"),
            MessageBoxImage.Warning => ("\uE7BA", "#F0C25A"),
            MessageBoxImage.Question => ("\uE9CE", null),
            _ => ("\uE946", (string?)null),
        };
        IconGlyph.Text = glyph;
        if (color is null)
        {
            IconGlyph.SetResourceReference(W.TextBlock.ForegroundProperty, "AccentBrush");
            IconBack.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentBrush");
        }
        else
            IconBack.Fill = IconGlyph.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

        // Son paragraf bir soruysa ayrı ve daha belirgin yazılır.
        var split = text.LastIndexOf("\n\n", StringComparison.Ordinal);
        if (split > 0 && text.EndsWith('?'))
        {
            Question.Text = text[(split + 2)..];
            Question.Visibility = Visibility.Visible;
            text = text[..split];
        }
        AddTextWithLinks(text);

        switch (buttons)
        {
            case MessageBoxButton.YesNo:
                AddButton(no ?? "Dlg_Cancel", MessageBoxResult.No, cancel: true);
                AddButton(yes ?? "Dlg_Continue", MessageBoxResult.Yes, main: true);
                break;
            case MessageBoxButton.YesNoCancel:
                AddButton("Dlg_Cancel", MessageBoxResult.Cancel, cancel: true);
                AddButton(no ?? "Dlg_No", MessageBoxResult.No);
                AddButton(yes ?? "Dlg_Continue", MessageBoxResult.Yes, main: true);
                break;
            default:
                AddButton("Dlg_Ok", MessageBoxResult.OK, main: true, cancel: true);
                break;
        }
    }

    private void AddTextWithLinks(string text)
    {
        var end = 0;
        foreach (Match match in Regex.Matches(text, @"https://\S+"))
        {
            AddWithHighlights(text[end..match.Index]);
            var link = new Hyperlink(new Run(match.Value));
            link.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
            link.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(match.Value) { UseShellExecute = true })?.Dispose(); }
                catch (Exception ex) { AppLog.Write("Bağlantı açılamadı.", ex); }
            };
            Message.Inlines.Add(link);
            end = match.Index + match.Length;
        }
        AddWithHighlights(text[end..]);
    }

    /// <summary>**İki yıldız** arasındaki uyarı, metnin geri kalanından parlak ve kalın yazılır.</summary>
    private void AddWithHighlights(string text)
    {
        var parts = text.Split("**");
        for (var i = 0; i < parts.Length; i++)
        {
            var run = new Run(parts[i]);
            if (i % 2 == 1)
            {
                run.FontWeight = FontWeights.Bold;
                run.SetResourceReference(TextElement.ForegroundProperty, "WarnBrush");
            }
            Message.Inlines.Add(run);
        }
    }

    private void AddButton(string key, MessageBoxResult result, bool main = false, bool cancel = false)
    {
        var button = new W.Button { Content = UiLocalization.TranslateKey(key), MinWidth = 104, IsDefault = main, IsCancel = cancel, Margin = new Thickness(Actions.Children.Count == 0 ? 0 : 10, 0, 0, 0) };
        if (main) button.Style = (Style)FindResource("MainAction");
        // Pencere başka yolla (Alt+F4) kapanırsa vazgeçilmiş sayılır.
        if (cancel) _result = result;
        button.Click += (_, _) => { _result = result; Close(); };
        // Uyarılarda Enter'a yanlışlıkla basmak silme gibi bir işi başlatmasın diye odak "Vazgeç"te başlar.
        if (_safeFirst ? cancel : main) Loaded += (_, _) => button.Focus();
        Actions.Children.Add(button);
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
