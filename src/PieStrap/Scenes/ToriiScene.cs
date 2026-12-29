using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>Gün batımında denizin içinde duran torii kapısı ve suya düşen yansıması.</summary>
internal sealed class ToriiScene : Scene
{
    private const double Horizon = 640;
    private static readonly Point Sun = new(1010, 560);

    public ToriiScene()
    {
        Still(dc =>
        {
            dc.DrawRectangle(Vertical(("#141B38", 1, 0), ("#3C2F5C", 1, 0.3), ("#93465F", 1, 0.52), ("#E0785A", 1, 0.62), ("#F6B47A", 1, 0.66)), null, Full);
            dc.DrawEllipse(Glow("#FFD9A0", 0.75, 0.12), null, Sun, 620, 430);
            dc.DrawEllipse(Vertical(("#FFF0CB", 1, 0), ("#FFC98C", 1, 1)), null, Sun, 158, 158);
        });

        Streak(420, 210, 760, 13, "#E58A72", 0.55, 90);
        Streak(1180, 300, 620, 10, "#F2A27C", 0.5, 70);
        Streak(820, 400, 900, 12, "#F7BE8C", 0.45, 110);
        Streak(240, 470, 520, 9, "#F7BE8C", 0.4, 80);

        Still(dc =>
        {
            dc.DrawGeometry(Vertical(("#7A4766", 1, 0), ("#C66E66", 0.9, 1)), null, Ridge(610, 150, 210, Horizon));
            dc.DrawGeometry(Vertical(("#4B3359", 1, 0), ("#8E5264", 0.95, 1)), null, Ridge(632, 95, 130, Horizon));
            // Deniz
            dc.DrawRectangle(Vertical(("#EFA478", 1, 0), ("#A9566A", 1, 0.16), ("#4A2F5C", 1, 0.5), ("#141B38", 1, 1)), null, new Rect(0, Horizon, Width, Height - Horizon));
            dc.DrawRectangle(Solid("#FFD9A0", 0.5), null, new Rect(0, Horizon, Width, 1.5));
            dc.DrawEllipse(Glow("#FFDFA8", 0.6), null, new Point(Sun.X, Horizon + 70), 210, 300);
            // Yansıma: kapının ayaklarından aşağı doğru sönen ters kopyası
            dc.PushClip(Frozen(new RectangleGeometry(new Rect(0, Waterline, Width, Height - Waterline))));
            dc.PushOpacityMask(Vertical(("#000000", 0.62, 0), ("#000000", 0.05, 1)));
            dc.PushTransform(new MatrixTransform(1, 0, 0, -0.62, 0, Waterline * 1.62));
            DrawGate(dc, "#7E2430", "#4A1B30");
            dc.Pop(); dc.Pop(); dc.Pop();
        });

        for (var i = 0; i < 46; i++) Shimmer();
        for (var i = 0; i < 7; i++) FlyCrow(Solid("#2B1B36", 0.9), Range(0.16, 0.34), Range(190, 420), Range(44, 74), 0.32 + i * 0.035, sway: 10);
        FlyCrow(Solid("#1B1228"), 0.7, 300, 31, 0.72, -1);

        Still(dc => DrawGate(dc, "#D8432F", "#8C1F2A"));
        for (var i = 0; i < 3; i++) Ripple(i / 3.0);
    }

    private const double Waterline = 836;

    private static void DrawGate(DrawingContext dc, string lit, string shade)
    {
        const double x = 1010;
        var pillar = Gradient(0, (shade, 1, 0), (lit, 1, 0.45), (shade, 1, 1));
        var beam = Vertical((lit, 1, 0), (shade, 1, 1));
        var roof = Vertical(("#3A2230", 1, 0), ("#1D1220", 1, 1));
        // Arkadaki destek ayakları
        foreach (var side in new[] { -1, 1 })
        {
            foreach (var offset in new[] { -62.0, 62.0 })
                dc.DrawGeometry(Solid(shade), null, Polygon((x + side * 215 + offset - 9, 640), (x + side * 215 + offset + 9, 640),
                    (x + side * 218 + offset + 11, Waterline), (x + side * 218 + offset - 11, Waterline)));
            dc.DrawRectangle(Solid(shade), null, new Rect(x + side * 215 - 82, 690, 164, 13));
            dc.DrawGeometry(roof, null, Polygon((x + side * 215 - 76, 640), (x + side * 215 - 48, 640), (x + side * 215 - 44, 630), (x + side * 215 - 80, 630)));
            dc.DrawGeometry(roof, null, Polygon((x + side * 215 + 48, 640), (x + side * 215 + 76, 640), (x + side * 215 + 80, 630), (x + side * 215 + 44, 630)));
        }
        foreach (var side in new[] { -1, 1 })
            dc.DrawGeometry(pillar, null, Polygon((x + side * 186 - 21, 372), (x + side * 186 + 21, 372), (x + side * 216 + 27, Waterline), (x + side * 216 - 27, Waterline)));
        dc.DrawRectangle(beam, null, new Rect(x - 288, 470, 576, 32)); // nuki
        dc.DrawRectangle(beam, null, new Rect(x - 25, 392, 50, 80)); // ortadaki levha
        dc.DrawRectangle(Solid("#2A1626"), null, new Rect(x - 17, 400, 34, 62));
        dc.DrawRectangle(Solid("#F0C27B", 0.85), null, new Rect(x - 3, 410, 6, 42));
        // Üst kirişler: uçları yukarı kıvrık
        dc.DrawGeometry(beam, null, Curve(true, (x - 320, 330), (x - 320, 330), (x - 160, 356), (x, 362), (x + 160, 356), (x + 320, 330), (x + 320, 330),
            (x + 312, 372), (x + 312, 372), (x + 160, 390), (x, 393), (x - 160, 390), (x - 312, 372), (x - 312, 372)));
        dc.DrawGeometry(roof, null, Curve(true, (x - 366, 282), (x - 366, 282), (x - 180, 322), (x, 330), (x + 180, 322), (x + 366, 282), (x + 366, 282),
            (x + 346, 332), (x + 346, 332), (x + 170, 358), (x, 364), (x - 170, 358), (x - 346, 332), (x - 346, 332)));
        dc.DrawGeometry(null, Line(lit, 3, 0.7), Curve(false, (x - 342, 330), (x - 170, 356), (x, 362), (x + 170, 356), (x + 342, 330)));
    }

    private void Streak(double x, double y, double width, double height, string color, double alpha, double seconds)
    {
        var cloud = Moving(dc =>
        {
            for (var i = 0; i < 5; i++)
                dc.DrawEllipse(Glow(color, alpha), null, new Point(Range(-width / 3, width / 3), Range(-height, height)), Range(width * 0.25, width * 0.5), height * Range(0.7, 1.4));
        });
        var move = new TranslateTransform(x, y);
        cloud.Transform = move;
        Animate(t => move.X = x + Math.Sin(t * 2 * Math.PI / seconds + y) * 90);
    }

    private void Shimmer()
    {
        // Işık yolu ufka yakın sık ve ince, izleyene yakın seyrek ve kalındır.
        var depth = Math.Pow(Rng.NextDouble(), 1.4);
        var y = Horizon + 8 + depth * (Height - Horizon - 20);
        var x = Sun.X + Range(-1, 1) * (110 + depth * 330);
        var length = Range(30, 90) * (0.5 + depth * 1.4);
        var line = Moving(dc => dc.DrawEllipse(Glow("#FFE2B4", 0.85, 0.2), null, new Point(), length, 1.6 + depth * 3.2));
        var move = new TranslateTransform(x, y);
        line.Transform = move;
        double phase = Range(0, 6.28), speed = Range(0.7, 1.8);
        Animate(t =>
        {
            line.Opacity = 0.18 + 0.82 * Math.Pow(0.5 + 0.5 * Math.Sin(t * speed + phase), 2);
            move.X = x + Math.Sin(t * speed * 0.5 + phase) * (8 + depth * 18);
        });
    }

    private void Ripple(double phase)
    {
        foreach (var side in new[] { -216, 216 })
        {
            var ring = Moving(dc => dc.DrawEllipse(null, Line("#FFD2A0", 1.6), new Point(), 46, 8));
            var scale = new ScaleTransform();
            ring.Transform = new TransformGroup { Children = { scale, new TranslateTransform(1010 + side, Waterline) } };
            Animate(t =>
            {
                var way = (t / 5.5 + phase) % 1;
                scale.ScaleX = scale.ScaleY = 0.7 + way * 2.2;
                ring.Opacity = (1 - way) * 0.6;
            });
        }
    }
}
