using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using PieStrap.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>PieStrap güncellenirken pencereyi kaplayan ekran: temanın rengi, logo, dönen noktalar ve indirme çubuğu.</summary>
internal sealed class UpdateView : W.Grid
{
    private readonly UpdateProgressRing _ring = new();
    private readonly System.Windows.Shapes.Rectangle _glow;
    private readonly W.Image _logo;
    private readonly W.TextBlock _status;
    private readonly W.Button _cancel;
    private readonly FrameworkElement _below;
    private bool _opening;

    public event Action? CancelRequested;

    public UpdateView()
    {
        Visibility = Visibility.Collapsed;
        Focusable = true;
        FocusVisualStyle = null;
        SetResourceReference(BackgroundProperty, "BgBrush");
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(this, System.Windows.Input.KeyboardNavigationMode.Cycle);

        // Logonun arkasında vurgu renginden hafif bir ışık.
        var glow = new System.Windows.Shapes.Rectangle
        {
            IsHitTestVisible = false,
        };
        Children.Add(_glow = glow);

        _logo = new W.Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/PieStrap-Logo.png")), Width = 104, Height = 104, Margin = new Thickness(0, 0, 0, 20), RenderTransformOrigin = new(0.5, 0.5) };
        RenderOptions.SetBitmapScalingMode(_logo, BitmapScalingMode.HighQuality);
        _status = new W.TextBlock { FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_status, System.Windows.Automation.AutomationLiveSetting.Polite);
        _below = new W.StackPanel { Children = { _ring, _status } };
        Children.Add(new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 70), Children = { _logo, _below } });

        _cancel = new W.Button { IsCancel = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 34), MinWidth = 110 };
        _cancel.Click += (_, _) => CancelRequested?.Invoke();
        Children.Add(_cancel);
        _ring.PercentShown += percent => { if (!_opening) _status.Text = UiLocalization.FormatKey("AppUpdate_DownloadingPct", percent); };
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    /// <summary>Ekran yavaşça temanın rengine geçer, ardından logo ve dönen noktalar gelir.</summary>
    public async Task ShowAsync()
    {
        _opening = false;
        _status.Text = UiLocalization.TranslateKey("AppUpdate_Preparing");
        _cancel.Content = UiLocalization.TranslateKey("AppUpdate_Cancel");
        _cancel.Visibility = Visibility.Visible;
        if (FindResource("AccentBrush") is SolidColorBrush { Color: var accent })
        {
            var glow = new RadialGradientBrush(System.Windows.Media.Color.FromArgb(40, accent.R, accent.G, accent.B), System.Windows.Media.Color.FromArgb(0, accent.R, accent.G, accent.B))
            { Center = new(0.5, 0.4), GradientOrigin = new(0.5, 0.4), RadiusX = 0.42, RadiusY = 0.55 };
            glow.Freeze();
            _glow.Fill = glow;
        }
        _ring.Start(Animated);
        Visibility = Visibility.Visible;
        Focus();
        if (!Animated) { Opacity = _logo.Opacity = _below.Opacity = _cancel.Opacity = 1; return; }

        Fade(this, 0, 1, 750, 0);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var scale = new ScaleTransform(1, 1);
        var move = new TranslateTransform();
        _logo.RenderTransform = new TransformGroup { Children = { scale, move } };
        var grow = new DoubleAnimation(0.82, 1, Ms(750)) { BeginTime = At(450), EasingFunction = ease };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(34, 0, Ms(750)) { BeginTime = At(450), EasingFunction = ease });
        Fade(_logo, 0, 1, 550, 450);
        Fade(_below, 0, 1, 450, 950);
        Fade(_cancel, 0, 1, 450, 1300);
        await Task.Delay(1500);
    }

    /// <summary>İlk çağrıda halka açılıp çubuğa dönüşür.</summary>
    public void Report(double percent) => _ring.Report(percent);

    /// <summary>Çubuk dolana kadar bekler; hızlı bağlantıda da animasyon yarıda kesilmez.</summary>
    public async Task FillAsync()
    {
        await _ring.FillAsync();
        _opening = true;
        _cancel.Visibility = Visibility.Collapsed;
        _status.Text = UiLocalization.TranslateKey("AppUpdate_Opening");
    }

    public async Task HideAsync()
    {
        if (Animated)
        {
            Fade(this, 1, 0, 350, 0);
            await Task.Delay(360);
        }
        Visibility = Visibility.Collapsed;
        _ring.Stop();
    }

    private static Duration Ms(double value) => new(TimeSpan.FromMilliseconds(value));
    private static TimeSpan At(double value) => TimeSpan.FromMilliseconds(value);

    private static void Fade(UIElement element, double from, double to, double length, double delay)
    {
        element.Opacity = from; // gecikme boyunca görünmesin
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(from, to, Ms(length)) { BeginTime = At(delay) });
    }
}

/// <summary>Windows'taki gibi dönen noktalar; indirme başlayınca halka olur, tepesinden açılıp düz bir çubuğa uzanır.</summary>
internal sealed class UpdateProgressRing : FrameworkElement
{
    private const double Radius = 25, LineWidth = 420, Thickness = 6, MinSpin = 1.6, CloseSeconds = 0.45, OpenSeconds = 0.95;
    private const int Dots = 6, Points = 72;

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(UpdateProgressRing));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(UpdateProgressRing));

    private readonly System.Diagnostics.Stopwatch _clock = new();
    private double _last, _target, _shown, _drawn = -1;
    private double? _openedAt;
    private int _percent = -1;
    private bool _animated;
    private TaskCompletionSource? _filled;

    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public event Action<int>? PercentShown;

    public UpdateProgressRing()
    {
        Width = LineWidth + Thickness * 2;
        Height = 92;
        SetResourceReference(AccentProperty, "AccentBrush");
        SetResourceReference(TrackProperty, "ButtonHoverBrush");
    }

    public void Start(bool animated)
    {
        _animated = animated;
        _last = _target = _shown = 0;
        _openedAt = null;
        _percent = -1;
        _filled = null;
        _clock.Restart();
        CompositionTarget.Rendering -= OnFrame;
        CompositionTarget.Rendering += OnFrame;
        InvalidateVisual();
    }

    public void Stop()
    {
        CompositionTarget.Rendering -= OnFrame;
        _filled?.TrySetResult();
    }

    public void Report(double percent)
    {
        _target = Math.Clamp(percent / 100, _target, 1);
        // Noktalar en az birkaç tur dönsün.
        _openedAt ??= Math.Max(_clock.Elapsed.TotalSeconds, _animated ? MinSpin : 0);
    }

    public Task FillAsync()
    {
        Report(100);
        _filled ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _filled.Task;
    }

    private double Now => _clock.Elapsed.TotalSeconds;
    /// <summary>0: noktalar, 1: tam halka.</summary>
    private double Closed => _openedAt is { } at ? _animated ? Math.Clamp((Now - at) / CloseSeconds, 0, 1) : 1 : 0;
    /// <summary>0: halka, 1: düz çizgi.</summary>
    private double Opened => _openedAt is { } at ? _animated ? Math.Clamp((Now - at - CloseSeconds) / OpenSeconds, 0, 1) : 1 : 0;

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = Now;
        var passed = Math.Min(now - _last, 0.1);
        _last = now;
        if (Opened >= 1)
        {
            // Çubuk gelen değere yumuşakça yetişir, saniyede en çok 1,4 çubuk boyu ilerler.
            _shown = Math.Min(_target, _shown + Math.Min(1.4 * passed, Math.Max(0.004, (_target - _shown) * passed * 7)));
            var percent = (int)Math.Floor(_shown * 100 + 0.001);
            if (percent != _percent) PercentShown?.Invoke(_percent = percent);
            if (_shown >= 1) _filled?.TrySetResult();
        }
        if (Opened < 1 || _shown != _drawn) InvalidateVisual(); // indirme beklerken yeniden çizilmez
    }

    protected override void OnRender(DrawingContext dc)
    {
        double closed = Closed, opened = Opened;
        _drawn = opened < 1 ? -1 : _shown;
        if (closed < 1) DrawDots(dc, 1 - closed);
        if (closed <= 0) return;
        dc.PushOpacity(closed);
        dc.DrawGeometry(null, Pen(Track), Curve(opened, 0, 1));
        if (opened < 1)
        {
            // Halka noktaların renginde kapanır, açılırken boş çubuğun rengine döner.
            dc.PushOpacity(1 - opened);
            dc.DrawGeometry(null, Pen(Accent), Curve(opened, 0, 1));
            dc.Pop();
        }
        if (_shown > 0.001) dc.DrawGeometry(null, Pen(Accent), Curve(opened, 0, _shown));
        dc.Pop();
    }

    private void DrawDots(DrawingContext dc, double opacity)
    {
        const double turn = 1.75, gap = 0.16, cycle = turn * 2 + 0.55;
        for (var i = 0; i < Dots; i++)
        {
            var local = (_animated ? Now : 1.2) - i * gap;
            if (local < 0) continue;
            local %= cycle;
            if (local > turn * 2) continue; // iki turdan sonra kısa bir ara
            var part = local / turn;
            // Altta yavaşlayıp toplanır, üstte hızlanıp açılır.
            var angle = 2 * Math.PI * (part - 0.72 * Math.Sin(2 * Math.PI * part) / (2 * Math.PI));
            var edge = Math.Min(1, Math.Min(local, turn * 2 - local) / 0.14);
            dc.PushOpacity(opacity * edge);
            dc.DrawEllipse(Accent, null, new(ActualWidth / 2 - Math.Sin(angle) * Radius, Bottom(0) - Radius + Math.Cos(angle) * Radius), 3.4, 3.4);
            dc.Pop();
        }
    }

    private double Bottom(double opened) => 74 - 24 * opened;

    /// <summary>
    /// Halkanın altı sabit kalır, tepesindeki kesikten iki yana açılır: açı azalırken boy uzar, sonunda düz çizgi olur.
    /// </summary>
    private Geometry Curve(double opened, double from, double to)
    {
        var p = opened * opened * (3 - 2 * opened);
        var angle = 2 * Math.PI * (1 - p);
        var reach = Math.Pow(p, 2.2); // boy sonradan uzar; uçlar logoya değmez
        var length = 2 * Math.PI * Radius * (1 - reach) + LineWidth * reach;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
            for (var i = 0; i <= Points; i++)
            {
                var s = from + (to - from) * i / Points - 0.5;
                var x = angle < 0.001 ? length * s : length / angle * Math.Sin(angle * s);
                var y = angle < 0.001 ? 0 : length / angle * (1 - Math.Cos(angle * s));
                var point = new System.Windows.Point(ActualWidth / 2 + x, Bottom(reach) - y);
                if (i == 0) ctx.BeginFigure(point, false, false); else ctx.LineTo(point, true, true);
            }
        geometry.Freeze();
        return geometry;
    }

    private static System.Windows.Media.Pen Pen(Brush brush)
    {
        // Köşesiz tasarımlarda (Terminal) çubuğun uçları da düz olur.
        var cap = App.Design.ButtonRadius < 1 ? PenLineCap.Flat : PenLineCap.Round;
        return new(brush, Thickness) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
    }
}
