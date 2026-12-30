using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace PieStrap.Scenes;

/// <summary>Bir düğmenin üstünde veya içinde oynayan hareket. Kurulum penceresi de bu dosyayı derler.</summary>
internal abstract class ButtonMotion : FrameworkElement
{
    private const double FrameSeconds = 1 / 30.0;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(FrameSeconds) };
    private bool _playing, _shown, _follows;
    private double _strength = 1;

    protected ButtonMotion()
    {
        IsHitTestVisible = false;
        AddVisualChild(Root);
        _timer.Tick += (_, _) => Advance(FrameSeconds);
        SizeChanged += (_, _) => { if (_shown) Build(); };
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    protected ContainerVisual Root { get; } = new();
    protected double Time { get; private set; } = 4;
    protected bool Moving => _playing && _shown && IsVisible;

    /// <summary>1 olağan hızdır.</summary>
    public double Speed { get; set; } = 1;

    /// <summary>1 olağan miktardır.</summary>
    public double Strength
    {
        get => _strength;
        set
        {
            if (_strength.Equals(value)) return;
            _strength = value;
            if (_shown) Build();
        }
    }

    /// <summary>Kapalıyken parçalar oldukları yerde durur.</summary>
    public bool Playing { get => _playing; set { _playing = value; UpdateTimer(); } }

    /// <summary>Tasarım bu hareketi kullanmıyorsa düğme olduğu gibi kalır.</summary>
    public bool Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value) Build(); else Clear();
            UpdateTimer();
        }
    }

    /// <summary>Arka plan sahnesi varken kareleri o yürütür: ikisi aynı anda çizilir, pencere iki kez yenilenmez.</summary>
    public bool FollowsScene { get => _follows; set { _follows = value; UpdateTimer(); } }

    private void UpdateTimer() => _timer.IsEnabled = Moving && !_follows;

    public void Advance(double seconds)
    {
        if (!_shown || !IsVisible) return;
        Time += seconds * Speed;
        Step(seconds);
    }

    protected abstract void Build();
    protected abstract void Step(double seconds);
    protected virtual void Clear() => Root.Children.Clear();

    protected static DrawingVisual Draw(ContainerVisual parent, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) draw(dc);
        parent.Children.Add(visual);
        return visual;
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => Root;
}
