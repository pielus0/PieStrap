using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Klibin tutulacak bölümünü iki tutamaçla seçtirir. Tutamaçlar ok tuşlarıyla da oynar.</summary>
internal sealed class ClipRange : W.Canvas
{
    private const double Handle = 14, Shortest = 1;
    private readonly W.Border _track = Bar("InputBgBrush"), _kept = Bar("AccentBrush"), _now = Bar("TextPrimary");
    private readonly Thumb _from = new(), _to = new();
    private IReadOnlyList<double> _starts = [0];
    private double _length = 1, _position;

    public double Start { get; private set; }
    public double End { get; private set; } = 1;

    /// <summary>Kullanıcı bir tutamacı oynattı; değer gösterilecek andır.</summary>
    public event Action<double>? Changed;

    public ClipRange()
    {
        Height = 34;
        _now.Width = 2;
        foreach (var part in new UIElement[] { _track, _kept, _now, _from, _to }) Children.Add(part);
        Dress(_from, "Clips_TrimStart");
        Dress(_to, "Clips_TrimEnd");
        _from.DragDelta += (_, _) => MoveStart(At(Mouse.GetPosition(this).X));
        _to.DragDelta += (_, _) => MoveEnd(At(Mouse.GetPosition(this).X));
        _from.KeyDown += (_, e) =>
        {
            var index = Nearest(Start);
            if (e.Key == Key.Left && index > 0) MoveStart(_starts[index - 1]);
            else if (e.Key == Key.Right && index < _starts.Count - 1) MoveStart(_starts[index + 1]);
            else return;
            e.Handled = true;
        };
        _to.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right)) return;
            MoveEnd(End + (e.Key == Key.Left ? -0.1 : 0.1));
            e.Handled = true;
        };
        SizeChanged += (_, _) => Place();
    }

    /// <param name="starts">Klibin başlayabileceği anlar, saniye.</param>
    public void Load(double length, IReadOnlyList<double> starts)
    {
        _length = Math.Max(length, 0.1);
        _starts = starts.Count == 0 ? [0] : starts;
        (Start, End, _position) = (_starts[0], _length, _starts[0]);
        Place();
    }

    public double Position { set { _position = value; Place(); } }

    internal void MoveStart(double seconds)
    {
        // Başlangıç, en az bir saniye kalacak şekilde en yakın kesilebilir yere oturur.
        var index = Nearest(seconds);
        while (index > 0 && _starts[index] > End - Shortest) index--;
        if (_starts[index] == Start) return;
        Start = _starts[index];
        _position = Start;
        Place();
        Changed?.Invoke(Start);
    }

    internal void MoveEnd(double seconds)
    {
        End = Math.Clamp(seconds, Math.Min(Start + Shortest, _length), _length);
        _position = End;
        Place();
        Changed?.Invoke(End);
    }

    private int Nearest(double seconds) => Enumerable.Range(0, _starts.Count).MinBy(i => Math.Abs(_starts[i] - seconds));

    private double Room => Math.Max(ActualWidth - 2 * Handle, 1);
    private double At(double x) => (x - Handle) / Room * _length;
    private double X(double seconds) => Handle + Math.Clamp(seconds / _length, 0, 1) * Room;

    private void Place()
    {
        if (ActualWidth <= 0) return;
        Put(_track, Handle, Room, 8);
        Put(_kept, X(Start), Math.Max(X(End) - X(Start), 0), 8);
        Put(_now, X(_position) - 1, 2, 22);
        Put(_from, X(Start) - Handle, Handle, 30);
        Put(_to, X(End), Handle, 30);
    }

    private void Put(FrameworkElement part, double x, double width, double height)
    {
        (part.Width, part.Height) = (width, height);
        SetLeft(part, x);
        SetTop(part, (Height - height) / 2);
    }

    private static W.Border Bar(string brush)
    {
        var bar = new W.Border { IsHitTestVisible = false };
        bar.SetResourceReference(W.Border.BackgroundProperty, brush);
        return bar;
    }

    private static void Dress(Thumb thumb, string name)
    {
        thumb.Cursor = System.Windows.Input.Cursors.SizeWE;
        thumb.Focusable = true;
        thumb.IsTabStop = true;
        thumb.PreviewMouseLeftButtonDown += (_, _) => thumb.Focus();
        thumb.SetResourceReference(AutomationProperties.NameProperty, name);
        thumb.SetResourceReference(ToolTipProperty, name);
        thumb.SetResourceReference(W.Control.BackgroundProperty, "AccentBrush");
        thumb.SetResourceReference(W.Control.ForegroundProperty, "AccentTextBrush");
        // Yuvarlatılmış tutamaç ve ortasında kavrama çizgisi.
        var line = new FrameworkElementFactory(typeof(W.Border));
        line.SetValue(WidthProperty, 2d);
        line.SetValue(HeightProperty, 12d);
        line.SetValue(W.Border.BackgroundProperty, new TemplateBindingExtension(W.Control.ForegroundProperty));
        var body = new FrameworkElementFactory(typeof(W.Border));
        body.SetValue(W.Border.CornerRadiusProperty, new CornerRadius(4));
        body.SetValue(W.Border.BackgroundProperty, new TemplateBindingExtension(W.Control.BackgroundProperty));
        body.AppendChild(line);
        thumb.Template = new W.ControlTemplate(typeof(Thumb)) { VisualTree = body };
    }
}
