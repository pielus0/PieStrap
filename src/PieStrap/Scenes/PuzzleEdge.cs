using System.Windows;
using System.Windows.Media;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>
/// Bir düğmenin sağ ucunu yapboza çevirir: parçalar yerinden çıkmaya başlar, fare düğmenin üstüne gelince geri oturur.
/// Düğmeden kopan yerler gerçekten boştur; arkası görünür. Kurulum penceresi de bu dosyayı derler.
/// </summary>
internal sealed class PuzzleEdge : ButtonMotion
{
    private const int Rows = 3, MostColumns = 7;

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(PuzzleEdge), new FrameworkPropertyMetadata(null, (d, _) => ((PuzzleEdge)d).Build()));
    public static readonly DependencyProperty SeamProperty = DependencyProperty.Register(nameof(Seam), typeof(Brush), typeof(PuzzleEdge), new FrameworkPropertyMetadata(null, (d, _) => ((PuzzleEdge)d).Build()));

    private sealed class Part
    {
        public DrawingVisual Edge = new(), Rim = new();
        public MatrixTransform Place = new();
        public Point Center;
        public double Reach, X, Y, Turn, Phase, Speed;
    }

    private readonly List<Part> _parts = new();
    private readonly FrameworkElement _target;
    private double _joined;

    /// <param name="target">Ucu dağılacak düğme; bu öğe onunla aynı yerde ve üstünde durmalıdır.</param>
    public PuzzleEdge(FrameworkElement target)
    {
        _target = target;
        target.MouseEnter += (_, _) => Hover();
        target.MouseLeave += (_, _) => Hover();
    }

    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Seam { get => (Brush?)GetValue(SeamProperty); set => SetValue(SeamProperty, value); }

    private void Hover()
    {
        if (Moving) return; // kareler yumuşakça geçirir
        _joined = _target.IsMouseOver ? 1 : 0;
        Pose();
    }

    protected override void Step(double seconds)
    {
        var goal = _target.IsMouseOver ? 1 : 0;
        _joined += (goal - _joined) * Math.Min(1, seconds * 9);
        if (Math.Abs(goal - _joined) < 0.002) _joined = goal;
        Pose();
    }

    protected override void Clear() => Cut(null);

    protected override void Build()
    {
        _parts.Clear();
        Root.Children.Clear();
        if (!Shown || Fill is null || Seam is null || ActualWidth < 1 || ActualHeight < 1) return;
        var size = ActualHeight / Rows;
        var columns = Math.Min(MostColumns, (int)(ActualWidth * 0.3 / size)); // dar pencerede yazıya değmesin
        var random = new Random(5);
        int Tab() => random.Next(2) * 2 - 1;
        var up = new int[Rows + 1, MostColumns];
        var left = new int[Rows, MostColumns + 1];
        for (var r = 1; r < Rows; r++) for (var c = 0; c < MostColumns; c++) up[r, c] = Tab();
        for (var r = 0; r < Rows; r++) for (var c = 0; c < MostColumns; c++) left[r, c] = Tab();

        Geometry holes = Geometry.Empty;
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < MostColumns; c++)
            {
                double roll = random.NextDouble(), turn = random.NextDouble() * 2 - 1, slide = random.NextDouble(), phase = random.NextDouble() * 6.28, speed = 0.7 + random.NextDouble() * 0.6;
                var fromEnd = MostColumns - 1 - c;
                if (fromEnd >= columns) continue;
                double x = ActualWidth - (fromEnd + 1) * size, y = r * size;
                var shape = Jigsaw.Piece(x, y, size, up[r, c], -left[r, c + 1], -up[r + 1, c], left[r, c]);
                var near = 1 - fromEnd / (double)MostColumns; // uca yaklaştıkça 1
                if (roll > Math.Pow(near, 1.7) * 1.25 * Strength) 
                {
                    Draw(Root, dc => dc.DrawGeometry(null, Line(Seam, 1), shape)).Opacity = 0.08 + near * 0.42;
                    continue;
                }
                var part = new Part
                {
                    Center = new Point(x + size / 2, y + size / 2), Reach = Math.Pow(near, 2) * Strength,
                    X = (0.1 + slide * 0.4) * size, Y = (r == 0 ? -0.75 : r == 2 ? 0.7 : turn > 0 ? 0.35 : -0.35) * size, Turn = turn * 42, Phase = phase, Speed = speed,
                };
                var piece = Draw(Root, _ => { });
                part.Edge = Draw(piece, dc => dc.DrawGeometry(null, Line(Fill, 3.4), shape)); // ince dış çizgi: açık zeminde de, koyu düğmenin üstünde de seçilsin
                Draw(piece, dc => dc.DrawGeometry(Fill, null, shape));
                part.Rim = Draw(piece, dc => dc.DrawGeometry(null, Line(Seam, 1.3), shape));
                piece.Transform = part.Place;
                piece.CacheMode = new BitmapCache(1.5); // her karede yeniden çizilmez, yalnızca yeri değişir
                _parts.Add(part);
                holes = Geometry.Combine(holes, shape, GeometryCombineMode.Union, null);
            }
        var clip = Geometry.Combine(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)), holes, GeometryCombineMode.Exclude, null);
        clip.Freeze();
        Cut(clip);
        Pose();
    }

    /// <summary>Düğmenin içi kesilir ve sonucu önbellekte durur; yoksa üstündeki her harekette kesik yeniden hesaplanır.</summary>
    private void Cut(Geometry? clip)
    {
        if (_target is System.Windows.Controls.Button && VisualTreeHelper.GetChildrenCount(_target) > 0 && VisualTreeHelper.GetChild(_target, 0) is UIElement inside)
        {
            inside.Clip = clip;
            _target.CacheMode = clip is null ? null : new BitmapCache(VisualTreeHelper.GetDpi(_target).DpiScaleX) { SnapsToDevicePixels = true };
        }
        else _target.Clip = clip;
    }

    private static Pen Line(Brush brush, double width) => new(brush, width);

    private void Pose()
    {
        var loose = 1 - _joined;
        foreach (var part in _parts)
        {
            var breath = 0.55 + 0.45 * Math.Sin(Time * part.Speed + part.Phase);
            var away = part.Reach * loose * (0.3 + 0.7 * breath);
            var matrix = Matrix.Identity;
            matrix.Translate(-part.Center.X, -part.Center.Y);
            matrix.Scale(1 - 0.16 * Math.Min(1.5, away), 1 - 0.16 * Math.Min(1.5, away));
            matrix.Rotate(part.Turn * away);
            matrix.Translate(part.Center.X + part.X * away, part.Center.Y + part.Y * away);
            if (part.Place.Matrix != matrix) part.Place.Matrix = matrix;
            var rim = 1 - 0.5 * _joined; // yerine oturunca çizgisi komşularınınki kadar silikleşir
            if (part.Rim.Opacity != rim) (part.Rim.Opacity, part.Edge.Opacity) = (rim, loose);
        }
    }
}
