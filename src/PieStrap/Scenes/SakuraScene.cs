using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>Gece pagodası, sallanan fenerler ve dökülen kiraz çiçekleri.</summary>
internal sealed class SakuraScene : Scene
{
    private static readonly string[] Pinks = { "#F6B7CF", "#EE93B6", "#FAD3E0", "#D9709B" };

    public SakuraScene()
    {
        Still(dc =>
        {
            dc.DrawRectangle(Vertical(("#0B0E2A", 1, 0), ("#231C4C", 1, 0.4), ("#5A3470", 1, 0.7), ("#B7608A", 1, 0.92), ("#7A4170", 1, 1)), null, Full);
            for (var i = 0; i < 130; i++)
            {
                var r = Range(0.6, 1.7);
                dc.DrawEllipse(Solid("#FFF3EA", Range(0.25, 0.85)), null, new Point(Range(0, Width), Range(0, 520)), r, r);
            }
            dc.DrawEllipse(Glow("#FFE9D6", 0.4, 0.1), null, new Point(640, 250), 360, 360);
            dc.DrawEllipse(Vertical(("#FFF8EC", 1, 0), ("#F7DCCB", 1, 1)), null, new Point(640, 250), 86, 86);
            foreach (var (x, y, r) in new[] { (612.0, 232.0, 24.0), (668, 268, 30), (640, 300, 18) })
                dc.DrawEllipse(Glow("#D9AFA8", 0.55), null, new Point(x, y), r, r);
            DrawFuji(dc);
            dc.DrawGeometry(Vertical(("#2E2052", 1, 0), ("#6E3E72", 0.9, 1)), null, Ridge(850, 90, 120, 1000));
            dc.DrawEllipse(Glow("#F0A2BE", 0.4), null, new Point(800, 880), 1000, 110);
        });

        for (var i = 0; i < 14; i++) Twinkle();

        Still(DrawPagoda);
        var windows = Still(DrawWindows);
        Animate(t => windows.Opacity = 0.9 + Math.Sin(t * 2.3) * 0.05 + Math.Sin(t * 5.1) * 0.04);

        Still(dc =>
        {
            dc.DrawGeometry(Vertical(("#1A1238", 1, 0), ("#120C28", 1, 1)), null, Ridge(945, 40, 90, 1000));
            for (var i = 0; i < 420; i++) // yerdeki ağaçların çiçekleri
            {
                var x = Range(-20, Width + 20);
                Blossom(dc, x, 940 - Math.Abs(Math.Sin(x / 130)) * 52 + Range(-26, 26), Range(8, 20), 0.55);
            }
        });

        var tree = new ContainerVisual();
        var sway = new RotateTransform(0, 0, 0);
        tree.Transform = sway;
        Root.Children.Add(tree);
        Moving(DrawCherry, tree).CacheMode = new BitmapCache(1.25);
        Animate(t => sway.Angle = Math.Sin(t * 0.5) * 0.45 + Math.Sin(t * 1.3) * 0.15);
        Lantern(tree, 236, 214, 118, 1, 0);
        Lantern(tree, 408, 176, 92, 0.82, 1.4);
        Lantern(tree, 560, 122, 70, 0.66, 2.6);

        for (var i = 0; i < 54; i++) Petal();
    }

    private static void DrawFuji(DrawingContext dc)
    {
        dc.DrawGeometry(Vertical(("#4B3A78", 1, 0), ("#8B5488", 0.85, 1)), null, Curve(true, (-80, 900), (-80, 900), (90, 760), (230, 610), (318, 520), (318, 520),
            (392, 520), (392, 520), (480, 612), (620, 760), (800, 900), (800, 900)));
        dc.DrawGeometry(Vertical(("#F3E3F0", 0.95, 0), ("#D8B4D4", 0.8, 1)), null, Polygon((318, 520), (392, 520), (446, 578), (424, 604), (404, 584), (384, 622), (360, 590), (338, 628), (316, 588), (290, 606), (262, 578)));
    }

    // Kat genişlikleri ve yükseklikleri: yukarı çıktıkça daralır.
    private static IEnumerable<(double Half, double Top, double Bottom)> Floors()
    {
        double bottom = 930;
        for (var i = 0; i < 5; i++)
        {
            var height = 104 - i * 7.0;
            yield return (112 - i * 13.0, bottom - height, bottom);
            bottom -= height;
        }
    }

    private const double PagodaX = 1180;

    private static void DrawPagoda(DrawingContext dc)
    {
        var body = Gradient(0, ("#2A1230", 1, 0), ("#6B2A3E", 1, 0.5), ("#2A1230", 1, 1));
        var roof = Vertical(("#3B3266", 1, 0), ("#171132", 1, 1));
        dc.DrawEllipse(Glow("#FFB46B", 0.3), null, new Point(PagodaX, 700), 420, 430);
        dc.DrawRectangle(Solid("#1A1236"), null, new Rect(PagodaX - 150, 926, 300, 40));
        foreach (var (half, top, bottom) in Floors())
        {
            dc.DrawRectangle(body, null, new Rect(PagodaX - half, top, half * 2, bottom - top));
            dc.DrawRectangle(Solid("#8E3A44"), null, new Rect(PagodaX - half - 12, bottom - 20, half * 2 + 24, 4)); // balkon korkuluğu
            for (var x = -half - 12; x <= half + 12; x += 12) dc.DrawRectangle(Solid("#8E3A44"), null, new Rect(PagodaX + x - 1, bottom - 20, 2.5, 18));
        }
        foreach (var (half, top, _) in Floors())
        {
            var w = half + 74;
            dc.DrawGeometry(roof, null, Curve(true, (PagodaX - w, top + 8), (PagodaX - w, top + 8), (PagodaX - w * 0.72, top + 4), (PagodaX - half * 0.8, top - 26), (PagodaX - half * 0.72, top - 32),
                (PagodaX - half * 0.72, top - 32), (PagodaX + half * 0.72, top - 32), (PagodaX + half * 0.72, top - 32), (PagodaX + half * 0.8, top - 26), (PagodaX + w * 0.72, top + 4),
                (PagodaX + w, top + 8), (PagodaX + w, top + 8), (PagodaX + w * 0.8, top + 22), (PagodaX, top + 26), (PagodaX - w * 0.8, top + 22)));
            dc.DrawGeometry(null, Line("#E8925E", 2, 0.65), Curve(false, (PagodaX - w * 0.94, top + 15), (PagodaX - w * 0.7, top + 23), (PagodaX, top + 27), (PagodaX + w * 0.7, top + 23), (PagodaX + w * 0.94, top + 15)));
        }
        // Tepedeki halkalı direk
        var peak = Floors().Last().Top - 30;
        dc.DrawGeometry(roof, null, Polygon((PagodaX - 42, peak + 2), (PagodaX, peak - 34), (PagodaX + 42, peak + 2)));
        dc.DrawLine(Line("#C9925A", 4), new Point(PagodaX, peak - 30), new Point(PagodaX, peak - 150));
        for (var i = 0; i < 7; i++) dc.DrawLine(Line("#C9925A", 3.4), new Point(PagodaX - 15 + i, peak - 56 - i * 11), new Point(PagodaX + 15 - i, peak - 56 - i * 11));
        dc.DrawEllipse(Solid("#F0C48A"), null, new Point(PagodaX, peak - 152), 5, 7);
    }

    private static void DrawWindows(DrawingContext dc)
    {
        foreach (var (half, top, bottom) in Floors())
        {
            var count = half > 90 ? 5 : half > 70 ? 4 : 3;
            var step = (half * 2 - 18) / count;
            for (var i = 0; i < count; i++)
            {
                var area = new Rect(PagodaX - half + 9 + i * step + 4, top + 34, step - 8, bottom - top - 60);
                dc.DrawRectangle(Vertical(("#FFE3A6", 1, 0), ("#FF9C4F", 1, 1)), null, area);
                dc.DrawRectangle(Solid("#3A1828"), null, new Rect(area.X + area.Width / 2 - 1, area.Y, 2, area.Height));
                dc.DrawRectangle(Solid("#3A1828"), null, new Rect(area.X, area.Y + area.Height / 2 - 1, area.Width, 2));
            }
            dc.DrawEllipse(Glow("#FFB66B", 0.4), null, new Point(PagodaX, (top + bottom) / 2 + 8), half + 60, 46);
        }
    }

    private void DrawCherry(DrawingContext dc)
    {
        var bark = Vertical(("#1B1030", 1, 0), ("#2A1838", 1, 1));
        dc.DrawGeometry(bark, null, Branch((-60, 300, 74), (60, 236, 52), (190, 196, 36), (330, 172, 25), (470, 128, 16), (600, 112, 9), (720, 70, 4)));
        dc.DrawGeometry(bark, null, Branch((120, 214, 30), (230, 130, 20), (330, 70, 12), (450, 20, 6)));
        dc.DrawGeometry(bark, null, Branch((20, 260, 28), (90, 340, 18), (190, 384, 10), (280, 388, 4)));
        dc.DrawGeometry(bark, null, Branch((400, 154, 12), (470, 196, 8), (550, 208, 3)));
        var spots = new[]
        {
            (30.0, 190.0, 90.0), (120, 150, 80), (230, 120, 84), (330, 62, 80), (450, 24, 70), (300, 176, 62), (400, 126, 66), (510, 98, 62), (610, 96, 54),
            (706, 70, 44), (546, 204, 46), (470, 186, 40), (100, 330, 58), (190, 376, 54), (276, 386, 40), (0, 60, 110), (150, 20, 100), (300, -6, 90),
        };
        foreach (var (x, y, size) in spots)
            for (var i = 0; i < size * 0.75; i++)
            {
                var (angle, distance) = (Range(0, 6.28), Math.Sqrt(Rng.NextDouble()) * size);
                Blossom(dc, x + Math.Cos(angle) * distance, y + Math.Sin(angle) * distance * 0.62, Range(7, 13), 0.95);
            }
    }

    private void Blossom(DrawingContext dc, double x, double y, double size, double alpha)
    {
        var brush = Solid(Pinks[Rng.Next(Pinks.Length)], alpha);
        var turn = Range(0, 6.28);
        for (var i = 0; i < 5; i++)
            dc.DrawEllipse(brush, null, new Point(x + Math.Cos(turn + i * 1.257) * size * 0.45, y + Math.Sin(turn + i * 1.257) * size * 0.45), size * 0.42, size * 0.42);
        dc.DrawEllipse(Solid("#B8487A", alpha * 0.8), null, new Point(x, y), size * 0.16, size * 0.16);
    }

    private void Lantern(ContainerVisual parent, double x, double y, double drop, double scale, double phase)
    {
        var turn = new RotateTransform();
        var lantern = new ContainerVisual
        {
            Transform = new TransformGroup { Children = { new ScaleTransform(scale, scale), turn, new TranslateTransform(x, y) } },
        };
        parent.Children.Add(lantern);
        var glow = Moving(dc => dc.DrawEllipse(Glow("#FF9A4D", 0.6), null, new Point(0, drop + 46), 150, 150), lantern);
        Moving(dc =>
        {
            dc.DrawLine(Line("#1B1030", 3), new Point(0, -14), new Point(0, drop));
            dc.DrawGeometry(Frozen(new RadialGradientBrush(Hex("#FFE0A0"), Hex("#DE4B35")) { RadiusX = 0.62, RadiusY = 0.62 }), null,
                Curve(true, (-22, drop + 6), (-42, drop + 28), (-44, drop + 50), (-38, drop + 74), (-20, drop + 92), (20, drop + 92), (38, drop + 74), (44, drop + 50), (42, drop + 28), (22, drop + 6)));
            for (var i = 0; i < 5; i++)
            {
                var half = 43 - Math.Abs(i - 2) * 4.5;
                dc.DrawGeometry(null, Line("#A32C2A", 1.4, 0.55), Curve(false, (-half, drop + 20 + i * 15), (0, drop + 25 + i * 15), (half, drop + 20 + i * 15)));
            }
            dc.DrawRectangle(Solid("#1B1030"), null, new Rect(-24, drop, 48, 9));
            dc.DrawRectangle(Solid("#1B1030"), null, new Rect(-22, drop + 89, 44, 9));
            dc.DrawLine(Line("#E8A24E", 2.4), new Point(0, drop + 98), new Point(0, drop + 132));
        }, lantern);
        Animate(t =>
        {
            turn.Angle = Math.Sin(t * 0.95 + phase) * 4.5;
            glow.Opacity = 0.8 + Math.Sin(t * 1.7 + phase * 3) * 0.2;
        });
    }

    private void Twinkle()
    {
        var star = Moving(dc => dc.DrawEllipse(Glow("#FFF6E8", 1, 0.12), null, new Point(), 6, 6));
        star.Transform = Frozen(new TranslateTransform(Range(0, Width), Range(0, 460)));
        double phase = Range(0, 6.28), speed = Range(0.8, 2);
        Animate(t => star.Opacity = 0.5 + 0.5 * Math.Sin(t * speed + phase));
    }

    private static readonly Geometry PetalShape = Curve(true, (-9, 0), (-9, 0), (-3, -6), (6, -5), (10, -2), (7, 0), (7, 0), (10, 2), (6, 5), (-3, 5));

    private void Petal()
    {
        var petal = Moving(dc => dc.DrawGeometry(Solid(Pinks[Rng.Next(Pinks.Length)], 0.95), null, PetalShape));
        double size = Range(0.55, 1.5), x = Range(-200, Width + 200), seconds = Range(11, 24) / (0.6 + size * 0.4), phase = Rng.NextDouble();
        double spin = Range(30, 110) * (Rng.Next(2) == 0 ? -1 : 1), swing = Range(30, 80);
        var (flip, turn, move) = (new ScaleTransform(size, size), new RotateTransform(), new TranslateTransform());
        petal.Transform = new TransformGroup { Children = { flip, turn, move } };
        Animate(t =>
        {
            var way = (t / seconds + phase) % 1;
            move.X = x + way * 260 + Math.Sin(t * 0.9 + phase * 30) * swing;
            move.Y = way * (Height + 80) - 40;
            turn.Angle = t * spin + phase * 360;
            flip.ScaleY = size * (0.35 + 0.65 * Math.Abs(Math.Sin(t * 1.6 + phase * 12))); // havada dönerken incelir
        });
    }
}
