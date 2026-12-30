using System.Windows;
using System.Windows.Media;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>Düğmenin içinde, yazının arkasında oynayan hareketler. Yazı rengini kullanır; böylece her tasarıma uyar.</summary>
internal sealed class ButtonEffect : ButtonMotion
{
    /// <summary>Tema dosyasındaki adlar. "puzzle" düğmenin kendisini kestiği için PuzzleEdge ile çizilir.</summary>
    public const string None = "none", Puzzle = "puzzle";
    public static readonly string[] Names = { None, Puzzle, "shine", "glow", "petals", "snow", "stars" };

    public static readonly DependencyProperty TintProperty = DependencyProperty.Register(nameof(Tint), typeof(Brush), typeof(ButtonEffect),
        new FrameworkPropertyMetadata(null, (d, _) => { if (((ButtonEffect)d).Shown) ((ButtonEffect)d).Build(); }));

    private readonly List<Action<double>> _updates = new();
    private string _kind = None;
    private double _corner;

    public Brush? Tint { get => (Brush?)GetValue(TintProperty); set => SetValue(TintProperty, value); }

    public void Use(string kind, double corner)
    {
        if (Shown && kind == _kind && corner.Equals(_corner)) return;
        (_kind, _corner) = (kind, corner);
        Shown = kind is not (None or Puzzle);
    }

    protected override void Step(double seconds) { foreach (var update in _updates) update(Time); }

    protected override void Clear()
    {
        _updates.Clear();
        base.Clear();
    }

    protected override void Build()
    {
        Clear();
        if (Tint is not SolidColorBrush { Color: var color } || ActualWidth < 1 || ActualHeight < 1) return;
        switch (_kind)
        {
            case "shine": Shine(color); break;
            case "glow": Glow(color); break;
            default: Fall(color); break;
        }
        Step(0);
    }

    private static Color Fade(Color color, double alpha) => Color.FromArgb((byte)(Math.Clamp(alpha, 0, 1) * 255), color.R, color.G, color.B);

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    /// <summary>Ara sıra soldan sağa geçen eğik ışık.</summary>
    private void Shine(Color color)
    {
        double height = ActualHeight, band = Math.Max(90, ActualWidth * 0.2), lean = height * 0.5;
        var light = Frozen(new LinearGradientBrush(new GradientStopCollection { new(Fade(color, 0), 0), new(Fade(color, 0.38 * Strength), 0.5), new(Fade(color, 0), 1) }, 0));
        var move = new TranslateTransform();
        var holder = new ContainerVisual { Transform = move };
        Draw(holder, dc =>
        {
            dc.PushTransform(new SkewTransform(-26, 0));
            dc.DrawRectangle(light, null, new Rect(0, 0, band, height));
        });
        Root.Children.Add(holder);
        _updates.Add(t =>
        {
            var part = Math.Min(1, t % 4 / 1.5); // 1,5 saniyede geçer, sonra bekler
            move.X = -band + (ActualWidth + band + lean) * (part * part * (3 - 2 * part));
        });
    }

    /// <summary>Kenardan içeri yumuşakça parlayıp sönen ışık.</summary>
    private void Glow(Color color)
    {
        const int rings = 7;
        var light = new ContainerVisual();
        for (var i = 0; i < rings; i++)
        {
            var inset = i * 2.0 + 1;
            var pen = Frozen(new Pen(new SolidColorBrush(Fade(color, 0.5 * Strength * Math.Pow(1 - i / (double)rings, 2))), 2));
            var radius = Math.Max(0, _corner - inset);
            if (ActualWidth > inset * 2 && ActualHeight > inset * 2)
                Draw(light, dc => dc.DrawRoundedRectangle(null, pen, new Rect(inset, inset, ActualWidth - inset * 2, ActualHeight - inset * 2), radius, radius));
        }
        Root.Children.Add(light);
        _updates.Add(t => light.Opacity = 0.15 + 0.85 * (0.5 + 0.5 * Math.Sin(t * 2)));
    }

    /// <summary>Yaprak ve kar yukarıdan süzülür, yıldızlar olduğu yerde yanıp söner.</summary>
    private void Fall(Color color)
    {
        var random = new Random(11);
        double Range(double from, double to) => from + random.NextDouble() * (to - from);
        var count = (int)Math.Clamp(ActualWidth / 700 * Strength * (_kind == "snow" ? 34 : 20), 3, 90);
        for (var i = 0; i < count; i++)
        {
            var fill = Frozen(new SolidColorBrush(Fade(color, Range(0.28, 0.62))));
            double size = _kind == "snow" ? Range(1.2, 3.2) : Range(4, 8), x = Range(0, ActualWidth), y = Range(0, ActualHeight);
            double phase = random.NextDouble(), life = Range(5, 10), spin = Range(20, 80) * (i % 2 * 2 - 1);
            var place = new MatrixTransform();
            var holder = new ContainerVisual { Transform = place };
            Draw(holder, dc => dc.DrawGeometry(fill, null, Shape(size)));
            Root.Children.Add(holder);
            if (_kind == "stars")
                _updates.Add(t =>
                {
                    var shine = Math.Pow(0.5 + 0.5 * Math.Sin(t * (0.8 + phase) + phase * 20), 2);
                    holder.Opacity = shine;
                    place.Matrix = new Matrix(0.5 + shine * 0.5, 0, 0, 0.5 + shine * 0.5, x, y);
                });
            else
                _updates.Add(t =>
                {
                    var way = (t / life + phase) % 1;
                    var matrix = Matrix.Identity;
                    if (_kind == "petals") { matrix.Rotate(t * spin + phase * 360); matrix.Scale(1, 0.55 + 0.45 * Math.Sin(t * 1.6 + phase * 9)); }
                    var drift = _kind == "petals" ? 60 * (way - 0.5) : 0;
                    matrix.Translate(x + drift + Math.Sin(t * 0.9 + phase * 12) * 9, -10 + way * (ActualHeight + 20));
                    place.Matrix = matrix;
                });
        }
    }

    private Geometry Shape(double size)
    {
        if (_kind == "snow") return Frozen(new EllipseGeometry(new Point(), size, size));
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            if (_kind == "petals")
            {
                ctx.BeginFigure(new Point(-size, 0), true, true);
                ctx.QuadraticBezierTo(new Point(0, -size * 0.95), new Point(size, 0), true, true);
                ctx.QuadraticBezierTo(new Point(0, size * 0.95), new Point(-size, 0), true, true);
            }
            else
            {
                Point At(int i) => new(Math.Cos(i * Math.PI / 4) * (i % 2 == 0 ? size : size * 0.24), Math.Sin(i * Math.PI / 4) * (i % 2 == 0 ? size : size * 0.24));
                ctx.BeginFigure(At(0), true, true);
                for (var i = 1; i < 8; i++) ctx.LineTo(At(i), true, true);
            }
        }
        return Frozen(geometry);
    }
}
