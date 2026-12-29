using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>Yapboz parçası çizer. Kurulum penceresi de bu dosyayı derler (.NET Framework 4.8).</summary>
internal static class Jigsaw
{
    /// <summary>Kenar değerleri: 1 dışarı çıkıntı, -1 içeri girinti, 0 düz. Komşu iki parça aynı kenarı ters işaretle çizer ve boşluksuz oturur.</summary>
    public static Geometry Piece(double x, double y, double size, int top, int right, int bottom, int left)
    {
        var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = geometry.Open())
        {
            Point a = new(x, y), b = new(x + size, y), c = new(x + size, y + size), d = new(x, y + size);
            ctx.BeginFigure(a, true, true);
            Edge(ctx, a, b, top);
            Edge(ctx, b, c, right);
            Edge(ctx, c, d, bottom);
            Edge(ctx, d, a, left);
        }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>Saat yönünde ilerleyen kenar; çıkıntının boynu dar, başı yuvarlaktır.</summary>
    private static void Edge(StreamGeometryContext ctx, Point from, Point to, int sign)
    {
        if (sign != 0)
        {
            var along = to - from;
            var outward = new Vector(along.Y, -along.X) * sign;
            Point At(double u, double v) => from + along * u + outward * v;
            ctx.QuadraticBezierTo(At(0.25, -0.02), At(0.4, -0.005), true, true);
            ctx.QuadraticBezierTo(At(0.445, 0.015), At(0.425, 0.065), true, true);
            ctx.ArcTo(At(0.575, 0.065), new System.Windows.Size(0.125 * along.Length, 0.125 * along.Length), 0, true,
                sign > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
            ctx.QuadraticBezierTo(At(0.555, 0.015), At(0.6, -0.005), true, true);
            ctx.QuadraticBezierTo(At(0.75, -0.02), to, true, true);
        }
        else ctx.LineTo(to, true, true);
    }

    public static double Smooth(double x)
    {
        x = Math.Max(0, Math.Min(1, x));
        return x * x * (3 - 2 * x);
    }
}
