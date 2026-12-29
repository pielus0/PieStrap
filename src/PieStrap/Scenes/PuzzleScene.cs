using System.Windows;
using System.Windows.Media;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>
/// Manga kâğıdında yarım kalmış bir yapboz: parçalar gelip gece manzarasını tamamlar, son parça oturunca bütün kâğıt dalgalanır,
/// sonra manzara yeniden dağılır.
/// </summary>
internal sealed class PuzzleScene : Scene
{
    private const double Cell = 110, Left = -30, Top = -40;
    private const int Columns = 15, Rows = 10;
    // Manzaranın kapladığı hücreler
    private const int PictureColumn = 9, PictureRow = 5, PictureColumns = 5, PictureRows = 4;
    private const double Loop = 26, Snap = 12.6, Scatter = 18;
    private const string Ink = "#141414", Paper = "#FBFBF8";
    private static readonly Point Moon = new(Left + Cell * 11.5, Top + Cell * 6.75);

    private readonly int[,] _tabUp = new int[Rows + 1, Columns], _tabLeft = new int[Rows, Columns + 1];
    private readonly Brush _hatch = Stripes("#8C8C88", 9, 1.5), _tone = Stripes("#5A5A58", 5, 1.7, "#BDBDB9");
    private readonly Pen _outline = Line(Ink, 2.4);

    public PuzzleScene()
    {
        for (var r = 0; r <= Rows; r++) for (var c = 0; c < Columns; c++) _tabUp[r, c] = Rng.Next(2) * 2 - 1;
        for (var r = 0; r < Rows; r++) for (var c = 0; c <= Columns; c++) _tabLeft[r, c] = Rng.Next(2) * 2 - 1;

        Still(DrawPaper);
        SpeedLines(0);
        SpeedLines(1);
        LoosePaper();
        Picture();
        Shock();
        for (var i = 0; i < 24; i++) Drifter(i);
    }

    /// <summary>Dönen parça her karede yeniden hesaplanmasın diye bir kez resme çevrilir; ekran kartı yalnızca yerini değiştirir.</summary>
    private DrawingVisual Cached(Action<DrawingContext> draw)
    {
        var visual = Moving(draw);
        visual.CacheMode = new BitmapCache(1.5);
        return visual;
    }

    private static void Place(MatrixTransform transform, Matrix matrix)
    {
        if (transform.Matrix != matrix) transform.Matrix = matrix; // duran parça ekranı yeniden çizdirmesin
    }

    private static bool InPicture(int row, int column) =>
        row >= PictureRow && row < PictureRow + PictureRows && column >= PictureColumn && column < PictureColumn + PictureColumns;

    /// <summary>Ana sayfanın kartsız yazıları solda durur; orada büyük hareket olmaz.</summary>
    private static bool Quiet(double x, double y) => x < 900 && y is > 330 and < 800;

    private static Point Center(int row, int column) => new(Left + (column + 0.5) * Cell, Top + (row + 0.5) * Cell);

    private Geometry PieceAt(int row, int column) => Jigsaw.Piece(Left + column * Cell, Top + row * Cell, Cell,
        _tabUp[row, column], -_tabLeft[row, column + 1], -_tabUp[row + 1, column], _tabLeft[row, column]);

    private static Brush Stripes(string line, double step, double width, string? back = null)
    {
        var (dark, light) = (Hex(line), back is null ? Color.FromArgb(0, 255, 255, 255) : Hex(back));
        var edge = width / step;
        return Frozen(new LinearGradientBrush(new GradientStopCollection { new(dark, 0), new(dark, edge), new(light, edge + 0.08), new(light, 0.92), new(dark, 1) },
            new Point(0, 0), new Point(step * 0.7071, step * 0.7071)) { MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat });
    }

    // ---------- Kâğıt ----------

    private void DrawPaper(DrawingContext dc)
    {
        dc.DrawRectangle(Solid(Paper), null, Full);
        // Köşelerden içeri küçülen nokta tramı
        const double step = 13;
        var dot = Solid("#8E8E8A");
        for (var row = 0; row * step * 0.5 < Height; row++)
            for (var x = row % 2 * step / 2; x < Width; x += step)
            {
                var y = row * step * 0.5;
                var corner = Math.Max(1.1 - Length(x / 700, (Height - y) / 420), 1.05 - Length((Width - x) / 760, y / 430));
                var radius = Jigsaw.Smooth(corner) * step * 0.42;
                if (radius > 0.7) dc.DrawEllipse(dot, null, new Point(x, y), radius, radius);
            }
        // Bütün kâğıt yapbozdur; manzaraya yakın bazı parçalar gridir.
        var seam = Line(Ink, 1.6, 0.26);
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++)
            {
                var at = Center(r, c);
                var near = Math.Exp(-Math.Pow(Length((at.X - Moon.X) / 520, (at.Y - Moon.Y) / 420), 2));
                var pick = Rng.NextDouble();
                var fill = InPicture(r, c) || Quiet(at.X, at.Y) || pick > near * 0.75 + 0.05 ? null : pick < near * 0.3 ? _tone : Solid("#D3D3CF");
                dc.DrawGeometry(fill, seam, PieceAt(r, c));
            }
    }

    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

    /// <summary>Kenarlardan manzaraya yönelen odak çizgileri; iki takım sırayla belirip söner.</summary>
    private void SpeedLines(int set)
    {
        var lines = Still(dc =>
        {
            for (var i = 0; i < 74; i++)
            {
                var angle = Range(0, 2 * Math.PI);
                double dx = Math.Cos(angle), dy = Math.Sin(angle);
                var reach = Math.Min(dx > 0 ? (Width - Moon.X) / dx : dx < 0 ? -Moon.X / dx : 1e9, dy > 0 ? (Height - Moon.Y) / dy : dy < 0 ? -Moon.Y / dy : 1e9) + 20;
                double length = Range(0.08, 0.3) * reach, half = Range(1.2, 4.2);
                double x = Moon.X + dx * reach, y = Moon.Y + dy * reach;
                if (Quiet(x + 60, y)) length *= 0.45;
                dc.DrawGeometry(Solid(Ink, 0.72), null, Polygon((x - dy * half, y + dx * half), (x + dy * half, y - dx * half), (x - dx * length, y - dy * length)));
            }
        });
        Animate(t => lines.Opacity = 0.25 + 0.75 * (0.5 + 0.5 * Math.Sin(t * 0.8 + set * Math.PI)));
    }

    /// <summary>Kâğıdın gevşek parçaları: ara sıra kalkar, son parça oturunca dalga gibi sırayla zıplar.</summary>
    private void LoosePaper()
    {
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++)
            {
                var center = Center(r, c);
                if (InPicture(r, c) || Quiet(center.X, center.Y) || Rng.NextDouble() > 0.42) continue;
                var shape = PieceAt(r, c);
                var fill = Rng.NextDouble() switch { < 0.18 => _tone, < 0.4 => Solid("#D3D3CF"), _ => Solid("#FFFFFF") };
                var hole = Cached(dc => { dc.DrawGeometry(Solid(Paper), null, shape); dc.DrawGeometry(_hatch, Line(Ink, 1.6), shape); });
                var shadow = Cached(dc => dc.DrawGeometry(Solid(Ink, 0.3), null, shape));
                var face = Cached(dc => dc.DrawGeometry(fill, _outline, shape));
                var pose = new MatrixTransform();
                var cast = new MatrixTransform();
                face.Transform = pose;
                shadow.Transform = cast;
                double phase = Range(0, 6.28), speed = Range(0.28, 0.42), turn = Range(-16, 16), way = Range(0, 6.28), far = Range(14, 42);
                var delay = Length(center.X - Moon.X, center.Y - Moon.Y) / 720;
                Animate(t =>
                {
                    var wave = (t % Loop - Snap - delay) / 0.34;
                    var lift = Math.Max(Jigsaw.Smooth((Math.Sin(t * speed + phase) - 0.1) / 0.8), 0.7 * Math.Exp(-wave * wave));
                    hole.Opacity = shadow.Opacity = face.Opacity = Math.Min(1, lift * 8);
                    if (lift < 0.002) return;
                    double x = Math.Cos(way) * far * lift, y = Math.Sin(way) * far * lift;
                    Place(pose, Pose(center, 1 + 0.14 * lift, turn * lift, x, y));
                    Place(cast, Pose(center, 1 + 0.14 * lift, turn * lift, x + 12 * lift, y + 17 * lift));
                });
            }
    }

    private static Matrix Pose(Point center, double scale, double degrees, double dx, double dy)
    {
        var matrix = Matrix.Identity;
        matrix.Translate(-center.X, -center.Y);
        matrix.Scale(scale, scale);
        matrix.Rotate(degrees);
        matrix.Translate(center.X + dx, center.Y + dy);
        return matrix;
    }

    // ---------- Manzara ----------

    private void Picture()
    {
        var cells = new List<(int Row, int Column, Geometry Shape, Point Center)>();
        for (var r = PictureRow; r < PictureRow + PictureRows; r++)
            for (var c = PictureColumn; c < PictureColumn + PictureColumns; c++) cells.Add((r, c, PieceAt(r, c), Center(r, c)));

        Still(dc =>
        {
            foreach (var cell in cells) dc.DrawGeometry(Solid("#EDEDE8"), null, cell.Shape);
            foreach (var cell in cells) dc.DrawGeometry(_hatch, Line(Ink, 1.8, 0.55), cell.Shape);
        });

        var night = Night();
        // Kenardakiler önce, ayın ortası en son gelir.
        var order = cells.OrderByDescending(p => Length(p.Center.X - Moon.X, p.Center.Y - Moon.Y) + Range(0, 90)).ToList();
        var last = order.OrderBy(p => Length(p.Center.X - Moon.X, p.Center.Y - Moon.Y)).First();
        order.Remove(last);
        order.Add(last);
        for (var i = 0; i < order.Count; i++)
        {
            var (_, _, shape, center) = order[i];
            var final = i == order.Count - 1;
            var shadow = Cached(dc => dc.DrawGeometry(Solid(Ink, 0.34), null, shape));
            var face = Cached(dc =>
            {
                dc.PushClip(shape);
                dc.DrawDrawing(night);
                dc.Pop();
                dc.DrawGeometry(null, Line("#FFFFFF", 1.6, 0.8), shape);
                dc.DrawGeometry(null, Line(Ink, 0.9), shape);
            });
            var pose = new MatrixTransform();
            var cast = new MatrixTransform();
            face.Transform = pose;
            shadow.Transform = cast;

            Point away;
            do away = new Point(Range(1010, 1560), Range(500, 960));
            while (Length(away.X - center.X, away.Y - center.Y) is < 110 or > 380);
            if (final) away = new Point(center.X - 120, center.Y - 190);
            double turn = final ? -24 : Range(-65, 65), phase = Range(0, 6.28);
            double arrive = final ? Snap - 2.6 : 0.2 + i * 0.44, takes = final ? 2.6 : 1.7, leave = Scatter + (order.Count - i) * 0.17;
            Animate(t =>
            {
                var now = t % Loop;
                var apart = 1 - Jigsaw.Smooth((now - arrive) / takes) + Jigsaw.Smooth((now - leave) / 2.8);
                var bump = (now - Snap - Length(center.X - Moon.X, center.Y - Moon.Y) / 720) / 0.2;
                var pop = Math.Abs(bump) > 3 ? 0 : 0.09 * Math.Exp(-bump * bump);
                double x = (away.X - center.X) * apart + Math.Cos(t * 0.7 + phase) * 9 * apart, y = (away.Y - center.Y) * apart + Math.Sin(t * 0.9 + phase) * 12 * apart;
                var scale = 1 + pop + (final ? 0.34 : 0.05) * apart;
                Place(pose, Pose(center, scale, turn * apart, x, y));
                shadow.Opacity = Math.Min(1, (apart + pop) * 6);
                Place(cast, Pose(center, scale, turn * apart, x + 16 * apart + 60 * pop, y + 22 * apart + 80 * pop));
            });
        }
    }

    /// <summary>Tamamlanan resim: dağların üstünde trama boyanmış dolunay ve kargalar.</summary>
    private Drawing Night()
    {
        var picture = new DrawingGroup();
        using (var dc = picture.Open())
        {
            var frame = new Rect(Left + PictureColumn * Cell - 40, Top + PictureRow * Cell - 40, PictureColumns * Cell + 80, PictureRows * Cell + 80);
            dc.DrawRectangle(Solid(Ink), null, frame);
            for (var i = 0; i < 90; i++)
            {
                double angle = Range(0, 2 * Math.PI), from = Range(190, 260), to = from + Range(40, 260), half = Range(0.6, 2);
                double dx = Math.Cos(angle), dy = Math.Sin(angle);
                dc.DrawGeometry(Solid("#FFFFFF", 0.5), null, Polygon((Moon.X + dx * from, Moon.Y + dy * from), (Moon.X + dx * to - dy * half, Moon.Y + dy * to + dx * half), (Moon.X + dx * to + dy * half, Moon.Y + dy * to - dx * half)));
            }
            const double radius = 158;
            dc.DrawEllipse(Solid("#FFFFFF"), null, Moon, radius + 9, radius + 9);
            dc.DrawEllipse(Solid(Ink), null, Moon, radius + 4, radius + 4);
            dc.DrawEllipse(Solid("#FFFFFF"), null, Moon, radius, radius);
            dc.PushClip(Frozen(new EllipseGeometry(Moon, radius, radius)));
            foreach (var (x, y, size) in new[] { (-70.0, -56.0, 34.0), (46.0, -92.0, 20.0), (72.0, 8.0, 40.0), (-24.0, 44.0, 24.0), (-104.0, 26.0, 18.0), (6.0, -30.0, 13.0) })
                dc.DrawEllipse(_tone, null, new Point(Moon.X + x, Moon.Y + y), size, size * 0.92);
            for (var row = 0; row * 5 < radius * 2; row++)
                for (var x = -radius + row % 2 * 5; x < radius; x += 10)
                {
                    var y = row * 5 - radius;
                    var size = Jigsaw.Smooth((x + y) / 260 + 0.1) * 4.6;
                    if (size > 0.6) dc.DrawEllipse(Solid(Ink), null, new Point(Moon.X + x, Moon.Y + y), size, size);
                }
            dc.Pop();
            foreach (var (x, y, size, wing) in new[] { (-60.0, -40.0, 0.95, 3), (118.0, -112.0, 0.42, 13), (168.0, -66.0, 0.3, 1), (-190.0, -110.0, 0.34, 5) })
            {
                dc.PushTransform(new MatrixTransform(size, 0, 0, size, Moon.X + x, Moon.Y + y));
                dc.DrawGeometry(Solid(Ink), Line("#FFFFFF", 3 / size, 0.95), CrowFrames[wing]);
                dc.DrawGeometry(Solid(Ink), null, CrowFrames[wing]);
                dc.Pop();
            }
            double floor = frame.Bottom, foot = Top + (PictureRow + PictureRows) * Cell;
            dc.DrawGeometry(_tone, Line("#FFFFFF", 2.5), Hills(foot - 78, 96, 74, floor, frame));
            dc.DrawGeometry(Solid(Ink), Line("#FFFFFF", 2.5), Hills(foot - 22, 54, 104, floor, frame));
        }
        return Frozen(picture);
    }

    private Geometry Hills(double baseY, double height, double step, double floor, Rect frame)
    {
        var points = new List<(double, double)> { (frame.Left - 20, floor + 10), (frame.Left - 20, floor + 10), (frame.Left - 20, baseY), (frame.Left - 20, baseY) };
        for (var x = frame.Left + step * 0.4; x < frame.Right + 10; x += step * Range(0.55, 1.45)) points.Add((x, baseY - Math.Pow(Rng.NextDouble(), 1.4) * height));
        points.AddRange([(frame.Right + 20, baseY), (frame.Right + 20, baseY), (frame.Right + 20, floor + 10), (frame.Right + 20, floor + 10)]);
        return Curve(true, [.. points]);
    }

    /// <summary>Son parça oturduğu anda yayılan halka ve manga patlaması.</summary>
    private void Shock()
    {
        var ring = Moving(dc => dc.DrawEllipse(null, Line(Ink, 5), Moon, 100, 100));
        var burst = Moving(dc =>
        {
            for (var i = 0; i < 44; i++)
            {
                double angle = i * 2 * Math.PI / 44 + Range(-0.05, 0.05), from = Range(82, 96), to = Range(120, 190), half = Range(2, 5);
                double dx = Math.Cos(angle), dy = Math.Sin(angle);
                dc.DrawGeometry(Solid("#FFFFFF"), Line(Ink, 1.2), Polygon((Moon.X + dx * to, Moon.Y + dy * to), (Moon.X + dx * from - dy * half, Moon.Y + dy * from + dx * half), (Moon.X + dx * from + dy * half, Moon.Y + dy * from - dx * half)));
            }
        });
        ScaleTransform wide = new(1, 1, Moon.X, Moon.Y), spread = new(1, 1, Moon.X, Moon.Y);
        ring.Transform = wide;
        burst.Transform = spread;
        Animate(t =>
        {
            var passed = t % Loop - Snap;
            ring.Opacity = passed is > 0 and < 1.5 ? 0.55 * (1 - passed / 1.5) : 0;
            burst.Opacity = passed is > 0 and < 0.7 ? 1 - passed / 0.7 : 0;
            if (passed is <= 0 or >= 1.5) return;
            wide.ScaleX = wide.ScaleY = 0.8 + passed * 7.2;
            spread.ScaleX = spread.ScaleY = 0.7 + 1.5 * Math.Sqrt(passed);
        });
    }

    // ---------- Uçuşan parçalar ----------

    private void Drifter(int index)
    {
        double size = index % 9 == 0 ? Range(58, 72) : Range(26, 46);
        double x, y;
        do (x, y) = (Range(20, Width - 20), Range(20, Height - 10));
        while (x < 990 && y is > 190 and < 900); // yolu boyunca da soldaki yazılara girmesin
        int Tab() => Rng.Next(2) * 2 - 1;
        var shape = Jigsaw.Piece(-size / 2, -size / 2, size, Tab(), Tab(), Tab(), Tab());
        var black = index % 5 == 1;
        var fill = black ? Solid(Ink) : index % 5 is 2 or 4 ? Solid("#FFFFFF") : _tone;
        var side = Cached(dc => dc.DrawGeometry(Solid(Ink), Line(Ink, 2.2), shape));
        var face = Cached(dc => dc.DrawGeometry(fill, Line(black ? "#FFFFFF" : Ink, 1.8), shape));
        var pose = new MatrixTransform();
        var under = new MatrixTransform();
        face.Transform = pose;
        side.Transform = under;
        double life = Range(16, 28), phase = Rng.NextDouble(), spin = Range(8, 22) * Tab(), tilt = Range(0.35, 0.8), start = Range(0, 360), lean = Range(20, 50);
        double dx = Range(40, 170), dy = -Range(110, 260), thick = 2 + size * 0.07;
        Animate(t =>
        {
            var way = (t / life + phase) % 1;
            var grow = Jigsaw.Smooth(way / 0.14) * (1 - Jigsaw.Smooth((way - 0.86) / 0.14));
            // Karton gibi döner: ince kalır ama hiç kaybolmaz.
            var flat = Math.Cos(t * tilt + phase * 9);
            flat = Math.Abs(flat) < 0.14 ? (flat < 0 ? -0.14 : 0.14) : flat;
            var matrix = Matrix.Identity;
            matrix.Rotate(start + t * spin);
            matrix.Scale(grow, grow * flat);
            matrix.Rotate(lean);
            matrix.Translate(x + dx * (way - 0.5), y + dy * (way - 0.5));
            pose.Matrix = matrix;
            matrix.Translate(thick * 0.4 * grow, thick * grow);
            under.Matrix = matrix;
        });
    }
}
