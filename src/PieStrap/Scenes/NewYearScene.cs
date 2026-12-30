using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>Yılbaşı gecesi: karlı kasaba, ışıklı çam, havai fişekler ve yağan kar.</summary>
internal sealed class NewYearScene : Scene
{
    private static readonly string[] Bulbs = { "#FFC857", "#FF6B5E", "#5FD6A4", "#6FB8FF", "#F58BC8" };
    private const double TreeX = 1240, TreeTop = 270, TreeBottom = 850;

    public NewYearScene()
    {
        Still(dc =>
        {
            dc.DrawRectangle(Vertical(("#060D24", 1, 0), ("#12234A", 1, 0.45), ("#34467A", 1, 0.75), ("#6C6E9E", 1, 1)), null, Full);
            for (var i = 0; i < 150; i++)
            {
                var r = Range(0.6, 1.6);
                dc.DrawEllipse(Solid("#F4F7FF", Range(0.25, 0.85)), null, new Point(Range(0, Width), Range(0, 560)), r, r);
            }
        });

        for (var i = 0; i < 14; i++) Firework(i, midnightOnly: i >= 5);

        Still(dc =>
        {
            Mountains(dc);
            dc.DrawGeometry(Vertical(("#2C4274", 1, 0), ("#4E6496", 1, 1)), null, Ridge(770, 60, 150, 1000));
            for (var i = 0; i < 60; i++) Pine(dc, Range(-20, Width + 20), Range(748, 782), Range(34, 74), "#1B2E57");
            dc.DrawGeometry(Vertical(("#8FA3CF", 1, 0), ("#5D73A8", 1, 1)), null, Curve(true, (-60, 1000), (-60, 1000), (-60, 806), (-60, 806),
                (240, 780), (620, 800), (1000, 778), (1340, 800), (1660, 782), (1660, 782), (1660, 1000), (1660, 1000)));
        });
        (double X, double Y, double Size, string Wall)[] houses =
        {
            (110, 836, 1.0, "#6B3140"), (290, 822, 0.8, "#3F4B78"), (455, 846, 1.12, "#7A4A35"), (660, 826, 0.84, "#4F3A66"), (830, 842, 0.98, "#6B3140"), (1500, 840, 1.05, "#3F4B78"),
        };
        Still(dc => { foreach (var (x, y, size, wall) in houses) House(dc, x, y, size, wall); });
        foreach (var (x, y, size, _) in houses.Where((_, i) => i % 2 == 0)) Smoke(x + 34 * size, y - 150 * size);

        Still(DrawTree);
        TreeLights();
        Still(dc =>
        {
            dc.DrawGeometry(Vertical(("#DCE6FA", 1, 0), ("#8DA2D0", 1, 1)), null, Curve(true, (-60, 1000), (-60, 1000), (-60, 884), (-60, 884),
                (200, 896), (520, 868), (860, 900), (1200, 862), (1460, 882), (1660, 858), (1660, 858), (1660, 1000), (1660, 1000)));
            dc.DrawEllipse(Glow("#FFD58A", 0.45), null, new Point(TreeX, 884), 330, 42);
        });
        StringLights();
        for (var i = 0; i < 60; i++) Flake();
    }

    private static void Mountains(DrawingContext dc)
    {
        var rock = Vertical(("#33487F", 1, 0), ("#53679C", 1, 1));
        var snow = Vertical(("#EDF3FF", 0.95, 0), ("#A9BBE2", 0.85, 1));
        foreach (var (x, y, half) in new[] { (180.0, 520.0, 330.0), (560, 450, 400), (980, 540, 340), (1420, 470, 400) })
        {
            dc.DrawGeometry(rock, null, Polygon((x - half, 800), (x, y), (x + half, 800)));
            var slope = half / (800 - y);
            double At(double drop) => drop * slope;
            dc.DrawGeometry(snow, null, Polygon((x, y), (x + At(110), y + 110), (x + At(66), y + 92), (x + At(40), y + 134), (x + At(4), y + 98),
                (x - At(34), y + 142), (x - At(62), y + 96), (x - At(118), y + 118)));
        }
    }

    private static void Pine(DrawingContext dc, double x, double y, double height, string color)
    {
        for (var i = 0; i < 3; i++)
        {
            var (top, half) = (y - height + i * height * 0.24, height * (0.15 + i * 0.07));
            dc.DrawGeometry(Solid(color), null, Polygon((x, top), (x + half, top + height * 0.5), (x - half, top + height * 0.5)));
        }
    }

    private static void House(DrawingContext dc, double x, double y, double size, string wall)
    {
        dc.PushTransform(new MatrixTransform(size, 0, 0, size, x, y));
        dc.DrawEllipse(Glow("#FFB95E", 0.4), null, new Point(0, -20), 130, 80);
        dc.DrawRectangle(Solid("#3A2636"), null, new Rect(24, -146, 20, 52));
        dc.DrawRectangle(Solid("#EDF3FF"), null, new Rect(21, -151, 26, 8));
        dc.DrawRectangle(Solid(wall), null, new Rect(-62, -78, 124, 92));
        dc.DrawGeometry(Solid(wall), null, Polygon((-62, -77), (0, -132), (62, -77)));
        dc.DrawGeometry(Vertical(("#F6FAFF", 1, 0), ("#B9C9EA", 1, 1)), null, Curve(true, (-82, -68), (-82, -68), (-40, -108), (0, -148), (0, -148),
            (40, -108), (82, -68), (82, -68), (70, -56), (52, -72), (0, -122), (0, -122), (-52, -72), (-70, -56)));
        var light = Vertical(("#FFE9B0", 1, 0), ("#FFA94F", 1, 1));
        foreach (var left in new[] { -46.0, 18 })
        {
            dc.DrawRectangle(light, null, new Rect(left, -58, 28, 28));
            dc.DrawRectangle(Solid("#3A2636"), null, new Rect(left + 13, -58, 2, 28));
            dc.DrawRectangle(Solid("#3A2636"), null, new Rect(left, -45, 28, 2));
            dc.DrawRectangle(Solid("#EDF3FF"), null, new Rect(left - 3, -30, 34, 5));
        }
        dc.DrawRoundedRectangle(Solid("#3A2636"), null, new Rect(-12, -34, 24, 48), 10, 10);
        dc.DrawEllipse(null, Line("#4E9A63", 4), new Point(0, -16), 6, 6);
        dc.Pop();
    }

    private void Smoke(double x, double y)
    {
        for (var i = 0; i < 4; i++)
        {
            var puff = Moving(dc => dc.DrawEllipse(Glow("#D5DFF5", 0.4), null, new Point(), 26, 22));
            var (scale, move, phase) = (new ScaleTransform(), new TranslateTransform(), i / 4.0);
            puff.Transform = new TransformGroup { Children = { scale, move } };
            Animate(t =>
            {
                var way = (t / 9 + phase) % 1;
                scale.ScaleX = scale.ScaleY = 0.35 + way * 1.3;
                move.X = x + Math.Sin(way * 4 + phase * 6) * 12 + way * 34;
                move.Y = y - way * 120;
                puff.Opacity = Math.Min(way * 6, 1) * (1 - way);
            });
        }
    }

    // ---------- Çam ----------

    private const int Tiers = 6;
    private static (double Top, double Bottom, double Half) Tier(int i)
    {
        var step = (TreeBottom - TreeTop) / (Tiers + 0.9);
        return (TreeTop + i * step, TreeTop + i * step + step * 1.75, 74 + i * 33);
    }

    private void DrawTree(DrawingContext dc)
    {
        dc.DrawEllipse(Glow("#FFCB6B", 0.34), null, new Point(TreeX, 610), 420, 420);
        dc.DrawRectangle(Solid("#3B2430"), null, new Rect(TreeX - 20, 820, 40, 70));
        for (var i = Tiers - 1; i >= 0; i--)
        {
            var (top, bottom, half) = Tier(i);
            var points = new List<(double, double)> { (TreeX, top), (TreeX, top), (TreeX + half * 0.42, top + (bottom - top) * 0.6), (TreeX + half, bottom), (TreeX + half, bottom) };
            for (var k = 1; k < 8; k++) points.Add((TreeX + half - k * half / 4, bottom + (k % 2 == 0 ? 0 : 17)));
            points.AddRange([(TreeX - half, bottom), (TreeX - half, bottom), (TreeX - half * 0.42, top + (bottom - top) * 0.6)]);
            dc.DrawGeometry(Vertical(("#2F7A5B", 1, 0), ("#12402F", 1, 1)), null, Curve(true, [.. points]));
            // Dalların ucuna tutunan kar
            for (var k = 0; k < 7; k++)
            {
                var at = Range(-0.86, 0.86);
                dc.DrawEllipse(Solid("#EAF1FF", 0.85), null, new Point(TreeX + at * half, bottom - (1 - Math.Abs(at)) * 14 + 2), Range(11, 22), Range(3.5, 6));
            }
            dc.DrawGeometry(null, Line("#F6D58A", 2.4, 0.8), Curve(false, (TreeX - half * 0.66, bottom - 34), (TreeX, bottom - 8), (TreeX + half * 0.66, bottom - 34)));
        }
        foreach (var (x, height, color, ribbon) in new[] { (-118.0, 46.0, "#C8443F", "#F6D58A"), (-66, 34, "#4C7FC4", "#EDF3FF"), (58, 52, "#E0A83E", "#C8443F"), (116, 36, "#4E9A63", "#F6D58A") })
        {
            var box = new Rect(TreeX + x - 26, 892 - height, 52, height);
            dc.DrawRectangle(Solid(color), null, box);
            dc.DrawRectangle(Solid(ribbon), null, new Rect(box.X + 22, box.Y, 8, height));
            dc.DrawEllipse(null, Line(ribbon, 3.5), new Point(box.X + 18, box.Y - 5), 8, 5);
            dc.DrawEllipse(null, Line(ribbon, 3.5), new Point(box.X + 34, box.Y - 5), 8, 5);
        }
    }

    private void TreeLights()
    {
        for (var i = 0; i < Tiers; i++)
        {
            var (_, bottom, half) = Tier(i);
            var count = 3 + i;
            for (var k = 0; k < count; k++)
            {
                var at = count == 1 ? 0 : k * 2.0 / (count - 1) - 1;
                Bulb(TreeX + at * half * 0.64, bottom - 10 - at * at * 22, 6.5, Bulbs[(i + k) % Bulbs.Length]);
            }
        }
        var star = new ContainerVisual();
        Root.Children.Add(star);
        var shine = Moving(dc => dc.DrawEllipse(Glow("#FFE08A", 0.95, 0.05), null, new Point(TreeX, TreeTop - 8), 120, 120), star);
        Moving(dc => dc.DrawGeometry(Vertical(("#FFF6CF", 1, 0), ("#FFC23E", 1, 1)), null, Polygon(Enumerable.Range(0, 10).Select(i =>
        {
            var (angle, radius) = (i * Math.PI / 5 - Math.PI / 2, i % 2 == 0 ? 34.0 : 14.5);
            return (TreeX + Math.Cos(angle) * radius, TreeTop - 8 + Math.Sin(angle) * radius);
        }).ToArray())), star);
        Animate(t => shine.Opacity = 0.7 + 0.3 * Math.Sin(t * 1.6));
    }

    /// <summary>Yanıp sönerken tamamen kararmaz; sönük hali de renkli kalır.</summary>
    private void Bulb(double x, double y, double radius, string color)
    {
        Moving(dc =>
        {
            dc.DrawEllipse(Solid(color), null, new Point(x, y), radius, radius);
            dc.DrawEllipse(Solid("#FFFFFF", 0.75), null, new Point(x - radius * 0.3, y - radius * 0.35), radius * 0.28, radius * 0.28);
        });
        var glow = Moving(dc => dc.DrawEllipse(Glow(color, 0.95, 0.12), null, new Point(x, y), radius * 4.2, radius * 4.2));
        double phase = Range(0, 6.28), speed = Range(1.1, 2.2);
        // Basamaklı değişir: değeri aynı kalan ampul o karede yeniden çizilmez.
        Animate(t => glow.Opacity = Math.Round((0.25 + 0.75 * Math.Pow(0.5 + 0.5 * Math.Sin(t * speed + phase), 1.5)) * 10) / 10);
    }

    private void StringLights()
    {
        var posts = new[] { (-40.0, 26.0), (380, 10), (800, 18), (1220, 8), (1640, 28) };
        for (var i = 0; i < posts.Length - 1; i++)
        {
            var ((x1, y1), (x2, y2)) = (posts[i], posts[i + 1]);
            (double X, double Y) At(double p) => (x1 + (x2 - x1) * p, y1 + (y2 - y1) * p + Math.Sin(p * Math.PI) * 62);
            Moving(dc => dc.DrawGeometry(null, Line("#0A1226", 3), Curve(false, Enumerable.Range(0, 9).Select(k => At(k / 8.0)).ToArray())));
            for (var k = 1; k < 9; k++)
            {
                var (x, y) = At(k / 9.0);
                Moving(dc => dc.DrawRectangle(Solid("#0A1226"), null, new Rect(x - 3.5, y - 1, 7, 8)));
                Bulb(x, y + 14, 8, Bulbs[(i * 3 + k) % Bulbs.Length]);
            }
        }
    }

    // ---------- Havai fişek ----------

    private const double RiseSeconds = 1.3, BurstSeconds = 2.6;

    private void Firework(int slot, bool midnightOnly)
    {
        var visual = new DrawingVisual(); // her karede yeniden çizilir
        Root.Children.Add(visual);
        var cycle = 4.7 + slot % 5 * 0.7;
        var drawn = true;
        Animate(t =>
        {
            var local = (t + slot * 1.9) % cycle;
            if (local > RiseSeconds + BurstSeconds || midnightOnly && !Services.NewYear.IsShowTime(Services.NewYear.Now()))
            {
                if (drawn) { using (visual.RenderOpen()) { } drawn = false; } // sıradaki atışa kadar boş
                return;
            }
            drawn = true;
            // Atışın yeri ve rengi sırasından çıkar; aynı anda her zaman aynı görüntü oluşur.
            var shot = new Random(slot * 1000 + (int)((t + slot * 1.9) / cycle));
            double x = 90 + shot.NextDouble() * 1400, y = 110 + shot.NextDouble() * 270, reach = 140 + shot.NextDouble() * 110;
            string color = Bulbs[shot.Next(Bulbs.Length)], second = shot.Next(3) == 0 ? "#FFF3D0" : color;
            var count = 34 + shot.Next(14);
            using var dc = visual.RenderOpen();
            if (local < RiseSeconds)
            {
                var way = 1 - Math.Pow(1 - local / RiseSeconds, 2);
                var at = 800 + (y - 800) * way;
                dc.DrawLine(Line("#FFE3A6", 2.6, 0.9 - way * 0.4), new Point(x, at), new Point(x, at + 46 * (1 - way) + 8));
                return;
            }
            var age = (local - RiseSeconds) / BurstSeconds;
            var spread = 1 - Math.Pow(1 - age, 3.2);
            var tail = spread * (0.35 + 0.6 * age); // ışınlar uzun başlar, sönerken kısalır
            var fade = Math.Pow(1 - age, 0.75);
            dc.DrawEllipse(Glow(color, 0.5 * fade), null, new Point(x, y), reach * 1.9, reach * 1.9);
            var spark = Solid("#FFF6DC", fade);
            var pens = new[] { Line(color, 3, fade), Line(second, 2.2, fade) };
            for (var i = 0; i < count; i++)
            {
                var angle = i * 2 * Math.PI / count + shot.NextDouble() * 0.12;
                var length = reach * (i % 2 == 0 ? 1 : 0.62) * (0.9 + shot.NextDouble() * 0.2);
                Point At(double part, double fall) => new(x + Math.Cos(angle) * length * part, y + Math.Sin(angle) * length * part + fall * fall * 70);
                dc.DrawLine(pens[i % 2], At(tail, age * 0.8), At(spread, age));
                dc.DrawEllipse(spark, null, At(spread, age), 3.4, 3.4);
            }
        });
    }

    private void Flake()
    {
        var near = Math.Pow(Rng.NextDouble(), 2);
        var radius = 1.6 + near * 5;
        var flake = Moving(dc => dc.DrawEllipse(near > 0.45 ? Glow("#FFFFFF", 0.9, 0.2) : Solid("#F4F8FF", 0.85), null, new Point(), radius, radius));
        double x = Range(-100, Width + 60), seconds = 26 - near * 15, phase = Rng.NextDouble(), swing = Range(14, 46);
        var move = new TranslateTransform();
        flake.Transform = move;
        Animate(t =>
        {
            var way = (t / seconds + phase) % 1;
            move.X = x + way * 90 + Math.Sin(t * 0.6 + phase * 25) * swing;
            move.Y = way * (Height + 40) - 20;
        });
    }
}
