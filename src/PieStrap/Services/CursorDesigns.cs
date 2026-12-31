using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace PieStrap.Services;

/// <summary>Hazır imleçler. Roblox 64x64 resmin tam ortasını tıklama noktası sayar; okların ucu bu yüzden ortadadır.</summary>
internal static class CursorDesigns
{
    public const int Size = 64;
    public static readonly string[] Ids = { "arrow", "neon", "pixel", "dot", "ring", "cross", "star", "heart" };

    private static readonly string[] Pixels =
    {
        "#", "##", "#o#", "#oo#", "#ooo#", "#oooo#", "#ooooo#", "#oooooo#", "#ooooo###", "#oo#oo#", "#o# #oo#", "##  #oo#", "#    ##",
    };

    private static BitmapSource Render(string id, Color color, int scale = 1)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(Size / 2, Size / 2));
            Draw(dc, id, color);
        }
        var bitmap = new RenderTargetBitmap(Size * scale, Size * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public static Color ParseColor(string? value) => ColorPicker.TryParse(value ?? "", out var color) ? color : Colors.White;

    /// <summary>İmlecin boş kenarları kırpılmış büyük hali.</summary>
    public static BitmapSource Preview(string id, Color color)
    {
        const int scale = 3;
        var (x, y) = id is "arrow" or "neon" or "pixel" ? (24, 28) : (16, 16);
        var result = new CroppedBitmap(Render(id, color, scale), new Int32Rect(x * scale, y * scale, 32 * scale, 32 * scale));
        result.Freeze();
        return result;
    }

    /// <summary>Çizilmiş dosya; ad tanınmıyorsa null.</summary>
    public static string? File(string id, string? color, string folder)
    {
        if (!Ids.Contains(id)) return null;
        var ink = ParseColor(color);
        var path = Path.Combine(folder, $"{id}-{ink.R:X2}{ink.G:X2}{ink.B:X2}.png");
        Directory.CreateDirectory(folder);
        if (!System.IO.File.Exists(path)) System.IO.File.WriteAllBytes(path, Png(id, ink));
        return path;
    }

    private static byte[] Png(string id, Color color)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Render(id, color)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void Draw(DrawingContext dc, string id, Color color)
    {
        var fill = new SolidColorBrush(color);
        // Koyu renkte kenarlık açık olsun ki imleç koyu yerde kaybolmasın.
        var edge = new SolidColorBrush(color.R * 0.3 + color.G * 0.59 + color.B * 0.11 < 90 ? Colors.White : Color.FromRgb(0x16, 0x17, 0x1D));
        var arrow = Geometry.Parse("M0,0 L0,21 L5,16.6 L8.6,24.4 L12.4,22.7 L8.9,15 L15.4,15 Z");
        Pen Line(Brush brush, double width) => new(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        void Shape(Geometry shape) { dc.DrawGeometry(edge, Line(edge, 3.4), shape); dc.DrawGeometry(fill, null, shape); }

        switch (id)
        {
            case "neon":
                foreach (var (width, alpha) in new[] { (11.0, 34), (7.5, 60), (4.6, 110) })
                    dc.DrawGeometry(null, Line(new SolidColorBrush(Color.FromArgb((byte)alpha, color.R, color.G, color.B)), width), arrow);
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x18)), Line(fill, 2), arrow);
                break;
            case "pixel":
                for (var y = 0; y < Pixels.Length; y++)
                    for (var x = 0; x < Pixels[y].Length; x++)
                        if (Pixels[y][x] != ' ') dc.DrawRectangle(Pixels[y][x] == '#' ? edge : fill, null, new Rect(x * 2, y * 2, 2, 2));
                break;
            case "dot":
                dc.DrawEllipse(edge, null, new Point(), 6, 6);
                dc.DrawEllipse(fill, null, new Point(), 4.4, 4.4);
                break;
            case "ring":
                dc.DrawEllipse(null, new Pen(edge, 5.4), new Point(), 10, 10);
                dc.DrawEllipse(null, new Pen(fill, 2.6), new Point(), 10, 10);
                dc.DrawEllipse(edge, null, new Point(), 3, 3);
                dc.DrawEllipse(fill, null, new Point(), 1.8, 1.8);
                break;
            case "cross":
                foreach (var (brush, grow) in new[] { (edge, 1.0), (fill, 0.0) })
                    foreach (var bar in new Rect[] { new(-13, -1, 9, 2), new(4, -1, 9, 2), new(-1, -13, 2, 9), new(-1, 4, 2, 9) })
                        dc.DrawRectangle(brush, null, Rect.Inflate(bar, grow, grow));
                break;
            case "star":
                var points = Enumerable.Range(0, 10).Select(i => (Angle: i * Math.PI / 5 - Math.PI / 2, Reach: i % 2 == 0 ? 12.0 : 5.4))
                    .Select(p => new Point(Math.Cos(p.Angle) * p.Reach, Math.Sin(p.Angle) * p.Reach)).ToArray();
                var star = new StreamGeometry();
                using (var g = star.Open()) { g.BeginFigure(points[0], true, true); g.PolyLineTo(points[1..], true, true); }
                Shape(star);
                break;
            case "heart":
                Shape(Geometry.Parse("M0,10 C-14,0 -11,-10 -5,-9.6 C-2,-9.4 -0.6,-7.4 0,-5.6 C0.6,-7.4 2,-9.4 5,-9.6 C11,-10 14,0 0,10 Z"));
                break;
            default: Shape(arrow); break;
        }
    }
}
