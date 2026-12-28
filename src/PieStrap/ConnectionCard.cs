using System.Windows;
using PieStrap.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Bağlantı penceresindeki bir proje kutusu: ad, durum, açıklama, seçenek ve düğmeler.</summary>
internal sealed class ConnectionCard
{
    private readonly W.TextBlock _status = ProfileFpsPanel.Text("...", 12, "TextMuted", true);
    private readonly W.TextBlock _message = ProfileFpsPanel.Text("");

    internal W.Border Root { get; }
    internal W.ComboBox Options { get; } = new() { Margin = new Thickness(0, 12, 0, 0) };
    internal W.Button Start { get; }
    internal W.Button Stop { get; }
    internal W.Button Remove { get; }

    internal ConnectionCard(string name, string description, IEnumerable<string> options, Style? primaryStyle)
    {
        W.Button Button(string key, Style? style = null)
        {
            var button = new W.Button
            {
                Content = UiLocalization.TranslateKey(key), Padding = new Thickness(18, 9, 18, 9), Margin = new Thickness(0, 0, 8, 0),
            };
            if (style is not null) button.Style = style;
            return button;
        }

        Start = Button("Conn_Start", primaryStyle);
        Stop = Button("Conn_Stop");
        Remove = Button("Conn_Remove");
        var header = new W.DockPanel();
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.Margin = new Thickness(12, 0, 0, 0);
        W.DockPanel.SetDock(_status, W.Dock.Right);
        header.Children.Add(_status);
        header.Children.Add(ProfileFpsPanel.Text(name, 16, "TextPrimary", true));

        foreach (var option in options) Options.Items.Add(option);
        Options.Visibility = Options.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(Options, name);

        var buttons = new W.StackPanel { Orientation = W.Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var button in new[] { Start, Stop, Remove }) buttons.Children.Add(button);
        _message.Margin = new Thickness(0, 10, 0, 0);
        _message.Visibility = Visibility.Collapsed;

        var panel = new W.StackPanel();
        foreach (var child in new UIElement[] { header, ProfileFpsPanel.Text(description), Options, buttons, _message })
            panel.Children.Add(child);
        Root = ProfileFpsPanel.Card(panel, false);
        Root.Padding = new Thickness(16, 14, 16, 16);
        Root.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    internal void ShowState(ToolState state)
    {
        ShowStatus(state switch
        {
            ToolState.NotInstalled => UiLocalization.TranslateKey("Conn_NotInstalled"),
            ToolState.Running => UiLocalization.TranslateKey("Conn_Running"),
            ToolState.Stopped => UiLocalization.TranslateKey("Conn_Stopped"),
            _ => UiLocalization.TranslateKey("Conn_Unknown"),
        }, state == ToolState.Running);
        Stop.Visibility = state == ToolState.Running ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void ShowStatus(string text, bool active)
    {
        _status.Text = active ? "●  " + text : text;
        _status.SetResourceReference(W.TextBlock.ForegroundProperty, active ? "AccentBrush" : "TextMuted");
        Root.SetResourceReference(W.Border.BorderBrushProperty, active ? "AccentBrush" : "BorderBrushColor");
    }

    internal void ShowMessage(string text)
    {
        _message.Text = text;
        _message.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
