using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>Yağmurlu gecede camın arkasından görünen şehir ışıkları.</summary>
internal sealed class RainScene : Scene
{
    private static readonly string[] Lights = { "#FF5D73", "#FFB35C", "#4FD3E8", "#5C7DFF", "#FF7AC2", "#FFE0A8" };

    public RainScene()
    {
        Still(dc =>
        {
            dc.DrawRectangle(Vertical(("#0A1020", 1, 0), ("#14233C", 1, 0.45), ("#2B2F55", 1, 0.75), ("#101626", 1, 1)), null, Full);
            for (var i = 0; i < 15; i++)
                dc.DrawEllipse(Glow(Lights[Rng.Next(Lights.Length)], 0.32), null, new Point(Range(0, Width), Range(430, 900)), Range(160, 340), Range(120, 260));
            for (var i = 0; i < 60; i++) Bokeh(dc, Range(0, Width), 360 + Math.Sqrt(Rng.NextDouble()) * 520, Range(14, 58), Range(0.12, 0.4));
        });

        for (var i = 0; i < 9; i++)
        {
            var light = Moving(dc => Bokeh(dc, 0, 0, Range(26, 60), 0.42));
            var (x, y, phase, speed) = (Range(60, Width - 60), Range(480, 860), Range(0, 6.28), Range(0.25, 0.8));
            var move = new TranslateTransform(x, y);
            light.Transform = move;
            Animate(t =>
            {
                light.Opacity = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * speed + phase));
                move.X = x + Math.Sin(t * 0.12 + phase) * 60;
            });
        }

        for (var i = 0; i < 40; i++) Streak();
        Still(dc => { for (var i = 0; i < 260; i++) Drop(dc, Range(0, Width), Range(0, Height), Math.Pow(Rng.NextDouble(), 2) * 8 + 1.6); });
        for (var i = 0; i < 16; i++) RunningDrop();
    }

    private void Bokeh(DrawingContext dc, double x, double y, double radius, double alpha)
    {
        var color = Lights[Rng.Next(Lights.Length)];
        dc.DrawEllipse(Frozen(new RadialGradientBrush(new GradientStopCollection
        {
            new(Hex(color, alpha * 0.75), 0), new(Hex(color, alpha), 0.86), new(Hex(color, 0), 1),
        })), null, new Point(x, y), radius, radius);
    }

    private static void Drop(DrawingContext dc, double x, double y, double radius)
    {
        dc.DrawEllipse(Vertical(("#0A1426", 0.55, 0), ("#C9E2F5", 0.5, 1)), null, new Point(x, y), radius, radius * 1.12);
        dc.DrawEllipse(Solid("#FFFFFF", 0.8), null, new Point(x - radius * 0.3, y - radius * 0.4), radius * 0.2, radius * 0.2);
    }

    private void Streak()
    {
        var length = Range(50, 130);
        var streak = Moving(dc => dc.DrawRectangle(Vertical(("#CFE4F5", 0, 0), ("#CFE4F5", 0.28, 1)), null, new Rect(0, 0, 1.4, length)));
        var (x, seconds, phase) = (Range(0, Width + 200), Range(0.7, 1.2), Rng.NextDouble());
        var move = new TranslateTransform();
        streak.Transform = new TransformGroup { Children = { Frozen(new RotateTransform(7)), move } };
        Animate(t =>
        {
            var way = (t / seconds + phase) % 1;
            move.Y = way * (Height + 260) - 200;
            move.X = x - way * 150;
        });
    }

    private void RunningDrop()
    {
        var radius = Range(4, 8.5);
        var drop = Moving(dc =>
        {
            dc.DrawRectangle(Vertical(("#CFE4F5", 0, 0), ("#CFE4F5", 0.26, 1)), null, new Rect(-radius * 0.35, -170, radius * 0.7, 168));
            Drop(dc, 0, 0, radius);
        });
        var (x, seconds, phase) = (Range(20, Width - 20), Range(9, 20), Rng.NextDouble());
        var move = new TranslateTransform();
        drop.Transform = move;
        Animate(t =>
        {
            // Damla durur, birikir ve birden kayar.
            var way = (t / seconds + phase) % 1;
            var stepped = way + Math.Sin(way * Math.PI * 10) / (Math.PI * 10);
            move.Y = stepped * (Height + 260) - 40;
            move.X = x + Math.Sin(way * 14 + phase * 9) * 6;
        });
    }
}
