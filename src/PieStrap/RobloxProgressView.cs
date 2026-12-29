using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PieStrap.Services;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using W = System.Windows.Controls;

namespace PieStrap;

/// <summary>Roblox indirilirken, kurulurken ve açılırken görünen kart. Ana sayfa ve tarayıcıdan açılan küçük pencere kullanır.</summary>
internal sealed class RobloxProgressView : W.Border
{
    private readonly W.TextBlock _title = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly W.TextBlock _detail = new() { FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly W.TextBlock _percent = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
    private readonly W.Button _cancel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
    private readonly GlideBar _bar = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private DownloadSpeed _speed = new();
    private double _etaAt;
    private string _eta = "";
    private bool _closing, _studio;

    public event Action? CancelRequested;

    /// <summary>Bu işlemde gerçekten indirme veya kurulum yapıldı mı.</summary>
    public bool Installed { get; private set; }

    public RobloxProgressView()
    {
        MinHeight = 84;
        Padding = new Thickness(18, 12, 18, 14);
        SetResourceReference(BackgroundProperty, "CardBrush");
        SetResourceReference(BorderBrushProperty, "BorderBrushColor");
        SetResourceReference(BorderThicknessProperty, "CardBorder");
        SetResourceReference(CornerRadiusProperty, "CardRadius");
        _detail.SetResourceReference(W.TextBlock.ForegroundProperty, "TextMuted");
        _percent.SetResourceReference(W.TextBlock.ForegroundProperty, "AccentBrush");
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_title, System.Windows.Automation.AutomationLiveSetting.Polite);
        _cancel.Click += (_, _) => CancelRequested?.Invoke();
        _bar.PercentShown += percent => { if (!_closing) _percent.Text = UiLocalization.FormatKey("RobloxProgress_Percent", percent); };

        W.DockPanel.SetDock(_cancel, W.Dock.Right);
        W.DockPanel.SetDock(_percent, W.Dock.Right);
        var top = new W.DockPanel { Children = { _cancel, _percent, new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _detail } } } };
        Child = new W.StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { top, _bar } };
    }

    /// <param name="studio">Roblox yerine Roblox Studio indiriliyor.</param>
    public void Start(bool studio = false)
    {
        Installed = _closing = false;
        _studio = studio;
        _speed = new DownloadSpeed();
        _etaAt = 0;
        _eta = "";
        _clock.Restart();
        _percent.Text = "";
        _percent.FontFamily = FontFamily();
        _detail.TextWrapping = TextWrapping.NoWrap;
        _cancel.Content = UiLocalization.TranslateKey("UiText_72278748133A");
        _cancel.Visibility = _bar.Visibility = Visibility.Visible;
        _cancel.IsEnabled = true;
        Show("RobloxProgress_Checking", UiLocalization.TranslateKey("UiText_074E464DC790"));
        _bar.Start();
        Visibility = Visibility.Visible;
        if (SystemParameters.ClientAreaAnimation) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)));
    }

    public void Report(InstallProgress p)
    {
        if (_closing) return;
        switch (p.Phase)
        {
            case InstallPhase.Downloading:
                Installed = true;
                _bar.Report(p.Percent);
                Show("RobloxProgress_Downloading", p.TotalBytes > 0 ? DownloadDetail(p) : p.Status);
                break;
            case InstallPhase.Installing:
                Installed = true;
                _bar.Report(p.Percent);
                Show("RobloxProgress_Installing", UiLocalization.Translate(p.Status));
                break;
            default:
                _detail.Text = UiLocalization.Translate(p.Status);
                break;
        }
    }

    /// <summary>Çubuk dolduktan sonra Roblox penceresi beklenirken yeniden noktalara döner; başlatmayı bekletmez.</summary>
    public void Opening(string? detail = null)
    {
        if (_closing) return;
        Show("RobloxProgress_Opening", detail ?? UiLocalization.TranslateKey("RobloxProgress_OpeningHint"));
        if (!Installed) return;
        _ = WaitAsync();

        async Task WaitAsync()
        {
            await _bar.FillAsync();
            await Task.Delay(250);
            if (_closing || !IsVisible) return;
            _percent.Text = "";
            _bar.Start();
        }
    }

    public void SetDetail(string text) => _detail.Text = text;

    public void Stopping()
    {
        _cancel.IsEnabled = false;
        _title.Text = UiLocalization.Translate("Durduruluyor…");
        _detail.Text = "";
    }

    /// <summary>Yalnızca güncelleme istendiyse sonunda onay işareti gösterir.</summary>
    public async Task CompleteAsync()
    {
        if (!Installed || !IsVisible) return;
        Show("Status_RobloxReady", "");
        _cancel.IsEnabled = false;
        await _bar.FillAsync();
        _closing = true;
        _percent.FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        _percent.Text = "\uE73E";
        if (SystemParameters.ClientAreaAnimation)
        {
            var scale = new ScaleTransform(0, 0);
            _percent.RenderTransformOrigin = new(0.5, 0.5);
            _percent.RenderTransform = scale;
            var pop = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = new BackEase { Amplitude = 0.6 } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
        await Task.Delay(1100);
    }

    public void Fail(string title, string message)
    {
        _closing = true;
        _bar.Stop();
        _bar.Visibility = Visibility.Collapsed;
        _title.Text = title;
        _detail.Text = message;
        _detail.TextWrapping = TextWrapping.Wrap;
        _percent.Text = "";
        _cancel.Content = UiLocalization.Translate("Kapat");
        _cancel.IsEnabled = true;
    }

    public void Hide()
    {
        _closing = true;
        _bar.Stop();
        Visibility = Visibility.Collapsed;
    }

    private void Show(string titleKey, string detail)
    {
        _title.Text = UiLocalization.TranslateKey(_studio ? titleKey.Replace("RobloxProgress_", "StudioProgress_") : titleKey);
        _detail.Text = detail;
    }

    private System.Windows.Media.FontFamily FontFamily() => W.TextBlock.GetFontFamily(this);

    private string DownloadDetail(InstallProgress p)
    {
        var now = _clock.Elapsed.TotalSeconds;
        _speed.Add(now, p.DoneBytes);
        if (now - _etaAt >= 1) // saniyede birden sık değişen süre okunmaz
        {
            _etaAt = now;
            _eta = _speed.SecondsLeft(p.TotalBytes) switch
            {
                null => "",
                >= 90 and var s => "  •  " + UiLocalization.FormatKey("RobloxProgress_MinutesLeft", (int)Math.Round(s / 60)),
                { } s when s >= 5 || p.DoneBytes < p.TotalBytes * 0.9 => "  •  " + UiLocalization.FormatKey("RobloxProgress_SecondsLeft", Math.Max(5, (int)Math.Ceiling(s / 5) * 5)),
                _ => "  •  " + UiLocalization.TranslateKey("RobloxProgress_AlmostDone"),
            };
        }
        return UiLocalization.FormatKey("RobloxProgress_Size", p.DoneBytes / 1048576, p.TotalBytes / 1048576) + _eta;
    }
}

/// <summary>Son birkaç saniyenin hızından kalan süreyi tahmin eder.</summary>
internal sealed class DownloadSpeed
{
    private const double Window = 8, Minimum = 2;
    private readonly Queue<(double At, long Bytes)> _samples = new();
    private (double At, long Bytes) _last;

    public void Add(double seconds, long bytes)
    {
        if (bytes < _last.Bytes) _samples.Clear(); // yarım kalan paket baştan indiriliyor
        _samples.Enqueue(_last = (seconds, bytes));
        while (seconds - _samples.Peek().At > Window) _samples.Dequeue();
    }

    /// <summary>Ölçüm yetersizse veya indirme durduysa null.</summary>
    public double? SecondsLeft(long total)
    {
        if (_samples.Count < 2) return null;
        var first = _samples.Peek();
        var passed = _last.At - first.At;
        return passed < Minimum || _last.Bytes <= first.Bytes ? null : Math.Max(0, total - _last.Bytes) * passed / (_last.Bytes - first.Bytes);
    }
}

/// <summary>Beklerken soldan sağa kayan noktalar, değer gelince üzerinden ışık geçen dolu çubuk.</summary>
internal sealed class GlideBar : FrameworkElement
{
    private const int Dots = 5;
    private const double Size = 6, GlideSeconds = 2.3, DotGap = 0.13, SweepSeconds = 2.4, FrameSeconds = 0.028;

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(GlideBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(GlideBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Brush Shine = MakeShine();

    private readonly System.Diagnostics.Stopwatch _clock = new();
    private double _last, _target, _shown;
    private double? _startedAt;
    private int _percent = -1;
    private bool _running, _hooked;
    private TaskCompletionSource? _filled;

    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public event Action<int>? PercentShown;

    public GlideBar()
    {
        Height = Size;
        SetResourceReference(AccentProperty, "AccentBrush");
        SetResourceReference(TrackProperty, "ButtonHoverBrush");
        IsVisibleChanged += (_, _) => Hook(); // başka sayfa açıkken boşuna çizilmez
        Unloaded += (_, _) => Stop();
    }

    public void Start()
    {
        _filled?.TrySetResult();
        _filled = null;
        _last = _target = _shown = 0;
        _startedAt = null;
        _percent = -1;
        _clock.Restart();
        _running = true;
        Hook();
        InvalidateVisual();
    }

    public void Stop()
    {
        _running = false;
        Hook();
        _filled?.TrySetResult();
    }

    public void Report(double percent)
    {
        _target = Math.Clamp(percent / 100, _target, 1);
        _startedAt ??= _clock.Elapsed.TotalSeconds;
    }

    /// <summary>Çubuk ekranda dolunca tamamlanır; görünmüyorsa hemen.</summary>
    public Task FillAsync()
    {
        if (!_running || !IsVisible) return Task.CompletedTask;
        Report(100);
        _filled ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _filled.Task;
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    private void Hook()
    {
        var wanted = _running && IsVisible;
        if (!wanted) _filled?.TrySetResult();
        if (wanted == _hooked) return;
        _hooked = wanted;
        if (wanted) CompositionTarget.Rendering += OnFrame; else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (now - _last < FrameSeconds) return; // saniyede 30 kare yeter; işlemciyi yormaz
        var passed = Math.Min(now - _last, 0.1);
        _last = now;
        var before = _shown;
        if (_startedAt is not null)
        {
            // Gelen değere yumuşakça yetişir; büyük sıçramada da kaydığı görülür.
            _shown = Animated ? Math.Min(_target, _shown + Math.Min(1.6 * passed, Math.Max(0.0008, (_target - _shown) * passed * 6))) : _target;
            var percent = (int)Math.Floor(_shown * 100 + 0.001);
            if (percent != _percent) PercentShown?.Invoke(_percent = percent);
            if (_shown >= 1) _filled?.TrySetResult();
        }
        if (Animated || _shown != before) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, now = Animated ? _clock.Elapsed.TotalSeconds : 1.1;
        var radius = App.Design.ButtonRadius < 1 ? 0 : Size / 2; // köşesiz tasarımda çubuk da köşeli
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, width, Size), radius, radius);
        var full = _startedAt is { } at ? Animated ? Math.Clamp((now - at) / 0.35, 0, 1) : 1 : 0;
        if (full < 1)
        {
            dc.PushOpacity(1 - full);
            for (var i = 0; i < Dots; i++)
            {
                var t = (now - i * DotGap) % GlideSeconds / (GlideSeconds - Dots * DotGap);
                if (t is <= 0 or >= 1) continue;
                // Kenarlarda hızlı, ortada yavaş: noktalar ortada bir araya gelir.
                var u = 2 * t - 1;
                var x = (0.5 + 0.5 * (0.22 * u + 0.78 * u * u * u)) * width;
                dc.DrawRoundedRectangle(Accent, null, new Rect(x - Size / 2, 0, Size, Size), radius, radius);
            }
            dc.Pop();
        }
        if (_shown <= 0) return;
        var fill = new Rect(0, 0, Math.Max(Size, width * _shown), Size);
        dc.DrawRoundedRectangle(Accent, null, fill, radius, radius);
        if (!Animated) return;
        var clip = new RectangleGeometry(fill, radius, radius);
        clip.Freeze();
        dc.PushClip(clip);
        const double band = 110;
        dc.DrawRectangle(Shine, null, new Rect(now % SweepSeconds / SweepSeconds * (fill.Width + band) - band, 0, band, Size));
        dc.Pop();
    }

    private static Brush MakeShine()
    {
        var white = System.Windows.Media.Colors.White;
        var clear = System.Windows.Media.Color.FromArgb(0, 255, 255, 255);
        var brush = new LinearGradientBrush { EndPoint = new(1, 0), GradientStops = { new(clear, 0), new(System.Windows.Media.Color.FromArgb(120, white.R, white.G, white.B), 0.5), new(clear, 1) } };
        brush.Freeze();
        return brush;
    }
}
