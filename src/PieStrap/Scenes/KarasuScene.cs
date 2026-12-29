using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>Mürekkep resmi: kızıl ay, çam dalındaki karga ve geçen sürü.</summary>
internal sealed class KarasuScene : Scene
{
    private static readonly Brush Ink = Solid("#08090B");

    public KarasuScene()
    {
        Still(dc =>
        {
            dc.DrawRectangle(Vertical(("#0C0E12", 1, 0), ("#191C22", 1, 0.45), ("#3B3C44", 1, 0.8), ("#23252B", 1, 1)), null, Full);
            for (var i = 0; i < 14; i++) // kâğıda dağılmış mürekkep
                dc.DrawEllipse(Glow("#07080A", Range(0.2, 0.45)), null, new Point(Range(0, Width), Range(0, 520)), Range(180, 460), Range(60, 170));
            dc.DrawEllipse(Glow("#D0303A", 0.42, 0.3), null, new Point(1080, 390), 620, 620);
            var moon = new Point(1080, 390);
            dc.DrawEllipse(Frozen(new RadialGradientBrush(new GradientStopCollection
            {
                new(Hex("#E2474B"), 0), new(Hex("#CF3339"), 0.6), new(Hex("#A81F29"), 1),
            }) { GradientOrigin = new Point(0.4, 0.35) }), null, moon, 268, 268);
            dc.PushClip(Frozen(new EllipseGeometry(moon, 268, 268)));
            foreach (var (x, y, r, a) in new[] { (980.0, 300.0, 90.0, 0.3), (1150, 330, 120, 0.22), (1040, 480, 130, 0.26), (1220, 480, 80, 0.24), (900, 430, 70, 0.2) })
                dc.DrawEllipse(Glow("#7C121C", a), null, new Point(x, y), r, r * 0.8);
            dc.Pop();
        });

        Cloud(1010, 470, 520, 26, 46);
        Cloud(1210, 300, 420, 18, 61);

        for (var i = 0; i < 5; i++) FlyCrow(Solid("#101116", 0.85), Range(0.22, 0.42), Range(150, 420), Range(38, 60), Range(0, 1));

        Still(dc =>
        {
            dc.DrawGeometry(Vertical(("#2A2C33", 0.95, 0), ("#4A4A52", 0.5, 1)), null, Ridge(800, 150, 170, 1000));
            dc.DrawEllipse(Glow("#8B8790", 0.35), null, new Point(620, 830), 900, 90);
            dc.DrawGeometry(Vertical(("#14161A", 1, 0), ("#2B2D33", 0.9, 1)), null, Ridge(900, 130, 120, 1000));
            dc.DrawEllipse(Glow("#8B8790", 0.28), null, new Point(1100, 930), 900, 80);
        });

        Still(DrawPine);
        PerchedCrow(new Point(1000, 611));

        FlyCrow(Ink, 1.05, 330, 21, 0.35, sway: 30);
        FlyCrow(Ink, 0.72, 220, 27, 0.8, -1, 26);
        for (var i = 0; i < 6; i++) Feather(Range(0, 1), Range(14, 24));
    }

    private void Cloud(double x, double y, double width, double height, double seconds)
    {
        var cloud = Moving(dc =>
        {
            for (var i = 0; i < 6; i++)
                dc.DrawEllipse(Glow("#15171C", 0.75), null, new Point(Range(-width / 2, width / 2), Range(-height, height)), Range(width * 0.25, width * 0.5), height * Range(0.6, 1.2));
        });
        var move = new TranslateTransform(x, y);
        cloud.Transform = move;
        Animate(t => move.X = x + Math.Sin(t * 2 * Math.PI / seconds) * 130);
    }

    private void DrawPine(DrawingContext dc)
    {
        // Ana dal sağdan girer, ayın önünde incelir.
        dc.DrawGeometry(Ink, null, Branch((1680, 760, 74), (1530, 716, 56), (1400, 700, 42), (1290, 655, 34), (1160, 640, 26), (1040, 622, 19), (930, 628, 11), (850, 606, 4)));
        dc.DrawGeometry(Ink, null, Branch((1420, 700, 26), (1360, 622, 19), (1330, 540, 13), (1270, 490, 6), (1230, 480, 3)));
        dc.DrawGeometry(Ink, null, Branch((1240, 650, 18), (1190, 712, 12), (1120, 742, 7), (1060, 744, 3)));
        dc.DrawGeometry(Ink, null, Branch((1560, 722, 30), (1530, 610, 22), (1560, 510, 14), (1520, 430, 6)));
        dc.DrawGeometry(Ink, null, Branch((1330, 545, 9), (1370, 470, 6), (1350, 420, 3)));
        foreach (var (x, y, size) in new[]
                 {
                     (852.0, 604.0, 46.0), (905, 618, 40), (1228, 478, 56), (1290, 498, 48), (1350, 420, 52), (1385, 470, 42), (1060, 744, 48),
                     (1125, 742, 54), (1180, 726, 40), (1520, 430, 66), (1572, 500, 60), (1540, 590, 52), (1420, 655, 44), (1600, 640, 70),
                 })
            Needles(dc, x, y, size);
    }

    private void Needles(DrawingContext dc, double x, double y, double size)
    {
        var pen = Line("#08090B", 1.9);
        for (var i = 0; i < 46; i++)
        {
            var angle = Range(Math.PI * 1.02, Math.PI * 1.98);
            var length = size * Range(0.65, 1.1);
            var from = new Point(x + Range(-size, size) * 0.5, y + Range(-4, 5));
            dc.DrawLine(pen, from, new Point(from.X + Math.Cos(angle) * length, from.Y + Math.Sin(angle) * length * 0.72));
        }
    }

    private void PerchedCrow(Point feet)
    {
        var bird = new ContainerVisual { Transform = new MatrixTransform(1.12, 0, 0, 1.12, feet.X, feet.Y) };
        Root.Children.Add(bird);
        Moving(dc =>
        {
            var leg = Line("#08090B", 4.5);
            dc.DrawLine(leg, new Point(2, -20), new Point(-4, 4));
            dc.DrawLine(leg, new Point(20, -20), new Point(16, 4));
            dc.DrawGeometry(Ink, null, Curve(true, (-50, -108), (-24, -130), (6, -124), (38, -98), (70, -58), (104, -18), (138, 30), (138, 30),
                (120, 34), (120, 34), (92, 12), (64, -6), (40, -12), (14, -12), (-14, -26), (-36, -56), (-48, -84)));
            // Ay ışığının kanat tüylerinde bıraktığı ince çizgiler
            var sheen = Line("#A32A33", 1.6, 0.55);
            dc.DrawGeometry(null, sheen, Curve(false, (6, -116), (42, -84), (74, -42), (112, 8)));
            dc.DrawGeometry(null, sheen, Curve(false, (-2, -96), (30, -64), (58, -34), (86, -8)));
            dc.DrawGeometry(null, sheen, Curve(false, (-4, -74), (18, -50), (42, -30)));
        }, bird);

        var headTurn = new RotateTransform(0, -26, -116);
        var head = new ContainerVisual { Transform = headTurn };
        bird.Children.Add(head);
        Moving(dc =>
        {
            dc.DrawGeometry(Ink, null, Curve(true, (-112, -136), (-112, -136), (-92, -152), (-66, -156), (-48, -170), (-24, -168), (-6, -150), (0, -124),
                (-10, -104), (-34, -96), (-52, -108), (-62, -130), (-86, -134)));
        }, head);
        var eye = Moving(dc => dc.DrawEllipse(Solid("#F2B8A8"), null, new Point(-45, -149), 3.4, 3.4), head);
        Animate(t =>
        {
            // Başını ani hareketlerle çevirir ve ara sıra gözünü kırpar.
            double[] poses = { 0, 0, -9, -9, 5, 0, 12, 12 };
            var beat = t / 1.9;
            var from = poses[(int)beat % poses.Length];
            var to = poses[((int)beat + 1) % poses.Length];
            var part = Math.Max(0, Math.Min((beat % 1 - 0.86) / 0.14, 1));
            headTurn.Angle = from + (to - from) * part * part * (3 - 2 * part);
            eye.Opacity = t % 4.3 is > 4.12 ? 0 : 1;
        });
    }

    private void Feather(double phase, double seconds)
    {
        var feather = Moving(dc =>
        {
            dc.DrawGeometry(Solid("#0A0B0E", 0.92), null, Curve(true, (-26, 0), (-26, 0), (-8, -7), (16, -5), (30, 0), (30, 0), (14, 5), (-8, 5)));
            dc.DrawLine(Line("#4A2A30", 1), new Point(-34, 1), new Point(24, 0));
        });
        var (x, scale) = (Range(80, Width - 80), Range(0.5, 1.05));
        var (turn, move) = (new RotateTransform(), new TranslateTransform());
        feather.Transform = new TransformGroup { Children = { new ScaleTransform(scale, scale), turn, move } };
        Animate(t =>
        {
            var way = (t / seconds + phase) % 1;
            var swing = t * 1.1 + phase * 20;
            move.X = x + Math.Sin(swing) * 70 - way * 120;
            move.Y = way * (Height + 120) - 60 - Math.Abs(Math.Cos(swing)) * 18;
            turn.Angle = Math.Cos(swing) * 38;
        });
    }
}
