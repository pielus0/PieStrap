using System.Windows;
using System.Windows.Media;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>
/// Kodla çizilen hareketli arka plan. Kurulum penceresi de bu dosyaları derler (.NET Framework 4.8). Duran parçalar bir kez çizilip önbelleğe alınır; her karede yalnızca hareketli
/// küçük parçaların konumu değişir.
/// </summary>
internal abstract class Scene
{
    public const double Width = 1600, Height = 1000;

    public static readonly string[] Names = { "karasu", "torii", "sakura", "rain", "newyear", "puzzle" };

    public ContainerVisual Root { get; } = new();
    /// <summary>Sahnedeki bütün önbellekli parçalar bunu paylaşır; çözünürlüğü sahnenin ekrandaki boyutuna uyar.</summary>
    protected BitmapCache Cache { get; } = new(1.25);

    /// <param name="scale">Sahnenin bir biriminin ekranda kapladığı piksel. Küçük pencerede tam boy resim tutmak belleği boşuna doldurur.</param>
    public void FitCache(double scale)
    {
        var fit = Math.Max(0.25, Math.Min(1.5, Math.Ceiling(scale * 4) / 4)); // boyutlandırırken her pikselde yeniden çizilmesin
        if (Cache.RenderAtScale != fit) Cache.RenderAtScale = fit;
    }

    protected Random Rng { get; } = new(7); // aynı sahne her açılışta aynı görünür
    private readonly List<Action<double>> _updates = new();

    public static Scene Create(string name) => name switch
    {
        "karasu" => new KarasuScene(),
        "torii" => new ToriiScene(),
        "sakura" => new SakuraScene(),
        "rain" => new RainScene(),
        "newyear" => new NewYearScene(),
        "puzzle" => new PuzzleScene(),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    /// <param name="time">Sahne başladığından beri geçen saniye.</param>
    public void Update(double time) { foreach (var update in _updates) update(time); }

    protected void Animate(Action<double> update) => _updates.Add(update);

    protected ContainerVisual Still(Action<DrawingContext> draw, bool cached = true)
    {
        var visual = Moving(draw);
        if (cached) visual.CacheMode = Cache;
        return visual;
    }

    /// <summary>
    /// Çizim, yeri değişen kabın içinde durur. Yeri doğrudan çizimin kendisinde değişseydi WPF her karede bütün şeklin sınırlarını yeniden hesaplardı.
    /// </summary>
    protected ContainerVisual Moving(Action<DrawingContext> draw, ContainerVisual? parent = null)
    {
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen()) draw(dc);
        var visual = new ContainerVisual { Children = { drawing } };
        (parent ?? Root).Children.Add(visual);
        return visual;
    }

    protected double Range(double min, double max) => min + Rng.NextDouble() * (max - min);

    // ---------- Çizim yardımcıları ----------

    protected static Color Hex(string hex, double alpha = 1)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        return Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);
    }

    protected static Brush Solid(string hex, double alpha = 1) => Frozen(new SolidColorBrush(Hex(hex, alpha)));

    protected static Pen Line(string hex, double width, double alpha = 1) => Frozen(new Pen(Solid(hex, alpha), width)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
    });

    protected static Brush Vertical(params (string Hex, double Alpha, double At)[] stops) => Gradient(90, stops);

    protected static Brush Gradient(double angle, params (string Hex, double Alpha, double At)[] stops) =>
        Frozen(new LinearGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(Hex(s.Hex, s.Alpha), s.At))), angle));

    /// <summary>Ortadan kenara doğru sönen ışık. Bulanıklık efektinden çok daha ucuzdur.</summary>
    protected static Brush Glow(string hex, double alpha, double core = 0) => Frozen(new RadialGradientBrush(new GradientStopCollection
    {
        new(Hex(hex, alpha), core), new(Hex(hex, alpha * 0.35), core + (1 - core) * 0.45), new(Hex(hex, 0), 1),
    }));

    protected static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    protected static Rect Full => new(0, 0, Width, Height);

    /// <summary>Noktalardan geçen yumuşak eğri (Catmull-Rom). Aynı nokta iki kez yazılırsa orada köşe olur.</summary>
    protected static Geometry Curve(bool closed, params (double X, double Y)[] points)
    {
        var p = points.Select(v => new Point(v.X, v.Y)).ToArray();
        Point At(int i) => closed ? p[(i % p.Length + p.Length) % p.Length] : p[Math.Max(0, Math.Min(i, p.Length - 1))];
        var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(p[0], closed, closed);
            for (var i = 0; i < (closed ? p.Length : p.Length - 1); i++)
            {
                Point a = At(i - 1), b = At(i), c = At(i + 1), d = At(i + 2);
                if (b == c) continue;
                ctx.BezierTo(b == a ? b : b + (c - a) / 6, c == d ? c : c - (d - b) / 6, c, true, true);
            }
        }
        return Frozen(geometry);
    }

    protected static Geometry Polygon(params (double X, double Y)[] points)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(points[0].X, points[0].Y), true, true);
            ctx.PolyLineTo(points.Skip(1).Select(v => new Point(v.X, v.Y)).ToList(), true, true);
        }
        return Frozen(geometry);
    }

    /// <summary>Ucu incelen dal: her noktadaki kalınlık, eğrinin iki yanına dağıtılır.</summary>
    protected static Geometry Branch(params (double X, double Y, double Thickness)[] points)
    {
        var left = new List<(double, double)>();
        var right = new List<(double, double)>();
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[Math.Max(i - 1, 0)];
            var b = points[Math.Min(i + 1, points.Length - 1)];
            var direction = new Vector(b.X - a.X, b.Y - a.Y);
            direction.Normalize();
            var half = points[i].Thickness / 2;
            left.Add((points[i].X - direction.Y * half, points[i].Y + direction.X * half));
            right.Add((points[i].X + direction.Y * half, points[i].Y - direction.X * half));
        }
        right.Reverse();
        return Curve(true, [.. left, .. right]);
    }

    /// <summary>Rastgele ama hep aynı çıkan dağ sırası.</summary>
    protected Geometry Ridge(double baseY, double height, double step, double floor)
    {
        var points = new List<(double, double)> { (-60, floor), (-60, floor), (-60, baseY), (-60, baseY) };
        for (var x = -60 + step; x < Width + 60; x += step * Range(0.6, 1.4)) points.Add((x, baseY - Range(0, height)));
        points.AddRange([(Width + 60, baseY), (Width + 60, baseY), (Width + 60, floor), (Width + 60, floor)]);
        return Curve(true, [.. points]);
    }

    // ---------- Ortak canlılar ----------

    private const int WingFrames = 16;

    // Kanat düzleminde çizilmiş dış hat: U gövdeden uca (0-1), V önden arkaya. Uçtaki girintiler parmak gibi açılan tüylerdir.
    private static readonly (double U, double V)[] WingOutline =
    {
        (0, -17), (0.22, -25), (0.46, -24), (0.74, -12), (1, 12), (1, 12), (0.88, 13), (0.88, 13), (0.95, 24), (0.95, 24), (0.82, 21), (0.82, 21),
        (0.86, 33), (0.86, 33), (0.72, 27), (0.72, 27), (0.73, 38), (0.73, 38), (0.58, 29), (0.36, 27), (0.16, 24), (0, 20),
    };

    /// <summary>Kanat çırpan karga; sola doğru uçar, merkezi (0,0), kanat açıklığı yaklaşık 200.</summary>
    protected static Geometry[] CrowFrames { get; } = Enumerable.Range(0, WingFrames).Select(i =>
    {
        var lift = Math.Sin(i * 2 * Math.PI / WingFrames);
        var tip = Math.Sin(i * 2 * Math.PI / WingFrames - 0.7); // kanat ucu gövdeden geç gelir
        var body = Curve(true, (-70, -1), (-70, -1), (-54, -8), (-42, -11), (-28, -9), (0, -10), (30, -5), (68, -5), (68, -5),
            (74, 2), (68, 9), (68, 9), (30, 7), (0, 11), (-28, 8), (-46, 3));
        // Üst üste binen parçalar tek dış hatta birleşir; yoksa kesişimleri boş kalır.
        var wings = Geometry.Combine(Wing(-1, lift, tip), Wing(1, lift, tip), GeometryCombineMode.Union, null);
        return (Geometry)Frozen(Geometry.Combine(body, wings, GeometryCombineMode.Union, null));
    }).ToArray();

    /// <param name="side">1: izleyene yakın kanat, -1: uzak kanat.</param>
    private static Geometry Wing(double side, double lift, double tip) => Curve(true, WingOutline.Select(p =>
    {
        var span = side > 0 ? 92 : 78;
        var rise = span * (lift * p.U * 0.62 + tip * p.U * p.U * 0.5);
        return (-6 + p.V + p.U * 14 - side * p.U * 10, -3 - rise + side * p.U * span * 0.34);
    }).ToArray());

    /// <summary>Kargayı bir uçtan diğerine uçurur; süzülme ve kanat çırpma dönüşümlüdür.</summary>
    protected void FlyCrow(Brush brush, double scale, double y, double seconds, double phase, double direction = 1, double sway = 18)
    {
        var visual = new DrawingVisual();
        Root.Children.Add(visual);
        var move = new TranslateTransform();
        var tilt = new RotateTransform();
        visual.Transform = new TransformGroup { Children = { new ScaleTransform(scale * direction, scale), tilt, move } };
        var shown = -1;
        Animate(t =>
        {
            var way = (t / seconds + phase) % 1;
            var span = Width + 400;
            move.X = direction > 0 ? Width + 200 - way * span : way * span - 200;
            move.Y = y + Math.Sin(t * 0.55 + phase * 9) * sway - way * 60;
            tilt.Angle = Math.Cos(t * 0.55 + phase * 9) * 3 * direction;
            var gliding = Math.Sin(t * 0.7 + phase * 23) > 0.45;
            var frame = gliding ? 2 : (int)((t * 1.7 + phase * 5) % 1 * WingFrames);
            if (frame == shown) return;
            shown = frame;
            using var dc = visual.RenderOpen();
            dc.DrawGeometry(brush, null, CrowFrames[frame]);
        });
    }
}
