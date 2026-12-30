using System.Windows;
using System.Windows.Media;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace PieStrap.Scenes;

/// <summary>
/// PieStrap logosunun tasarımlara uyan çizimleri. Hepsinde aynı elmas durur; malzemesi ve çevresi değişir.
/// Vektör olduğu için pencere simgesinde de büyük ekranda da nettir. Kurulum penceresi de bu dosyayı derler (.NET Framework 4.8).
/// </summary>
internal abstract class Logo : Scene
{
    public const string Classic = "classic";

    public new static readonly string[] Names = { Classic, "soft", "terminal", "dock", "glass", "karasu", "torii", "sakura", "newyear", "puzzle" };

    private const double Size = 512, Middle = Size / 2;
    private static readonly Dictionary<(string, Color), ImageSource> Drawn = new();

    /// <summary>Dosyasında logo yazmayan tasarım sahnesininkini kullanır.</summary>
    public static string ForScene(string scene) => scene == "rain" ? "glass" : Names.Contains(scene) ? scene : Classic;

    /// <summary>Aynı logo için hep aynı resmi döndürür.</summary>
    /// <param name="accent">Kendi rengi olmayan logolar (soft, terminal, dock) bunu kullanır.</param>
    public static ImageSource Image(string name, Color accent)
    {
        if (name is not ("soft" or "terminal" or "dock")) accent = default;
        lock (Drawn)
        {
            if (Drawn.TryGetValue((name, accent), out var image)) return image;
            if (Drawn.Count > 40) Drawn.Clear(); // renk seçicide sürüklerken birikmesin
            return Drawn[(name, accent)] = Paint(name, accent);
        }
    }

    private static ImageSource Paint(string name, Color accent)
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, Size, Size)); // hepsi aynı boyda dursun
            Draw(dc, name, accent);
        }
        return Frozen(new DrawingImage(drawing));
    }

    private static void Draw(DrawingContext dc, string name, Color accent)
    {
        switch (name)
        {
            case Classic: DrawClassic(dc); break;
            case "soft": DrawSoft(dc, accent); break;
            case "terminal": DrawTerminal(dc, accent); break;
            case "dock": DrawDock(dc, accent); break;
            case "glass": DrawGlass(dc); break;
            case "karasu": DrawKarasu(dc); break;
            case "torii": DrawTorii(dc); break;
            case "sakura": DrawSakura(dc); break;
            case "newyear": DrawNewYear(dc); break;
            case "puzzle": DrawPuzzle(dc); break;
            default: throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    // ---------- Ortak parçalar ----------

    private static void Tile(DrawingContext dc, Brush fill, double radius = 116, Pen? border = null) =>
        dc.DrawRoundedRectangle(fill, border, new Rect(28, 28, 456, 456), radius, radius);

    private static Geometry Tiled(double radius = 116) => Frozen(new RectangleGeometry(new Rect(28, 28, 456, 456), radius, radius));

    private static Geometry Diamond(double reach, double x = Middle, double y = Middle) => Polygon((x, y - reach), (x + reach, y), (x, y + reach), (x - reach, y));

    private static Geometry Ring(double outer = 191, double inner = 100, double x = Middle, double y = Middle) =>
        Frozen(Geometry.Combine(Diamond(outer, x, y), Diamond(inner, x, y), GeometryCombineMode.Exclude, null));

    private static Brush Slope(Color from, Color to) => Frozen(new LinearGradientBrush(from, to, 45));

    /// <summary>Elmasın sağ alt kenarından çıkan fırlatma oku; arkasındaki boşluk zeminin rengindedir.</summary>
    private static void Arrow(DrawingContext dc, Brush gap, Brush trail, Brush head)
    {
        static Pen Round(Brush brush, double width) => Frozen(new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        dc.DrawLine(Round(gap, 32), new Point(342, 342), new Point(378, 306));
        dc.DrawLine(Round(trail, 13), new Point(356, 367), new Point(407, 316));
        var tip = new StreamGeometry();
        using (var ctx = tip.Open())
        {
            ctx.BeginFigure(new Point(385, 316), false, false);
            ctx.LineTo(new Point(407, 316), true, true);
            ctx.LineTo(new Point(407, 338), true, true);
        }
        dc.DrawGeometry(null, Round(head, 10), Frozen(tip));
    }

    private static Color Toward(Color a, Color b, double part) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));

    private static Brush Paint(Color color) => Frozen(new SolidColorBrush(color));

    // ---------- Logolar ----------

    private static void DrawClassic(DrawingContext dc)
    {
        Tile(dc, Slope(Hex("#282044"), Hex("#11121A")));
        dc.DrawGeometry(Slope(Hex("#FFFFFF"), Hex("#CFC6FF")), null, Ring());
        Arrow(dc, Solid("#17151F"), Slope(Hex("#A89BFF"), Hex("#705BFF")), Solid("#A89BFF"));
    }

    /// <summary>Yumuşak: vurgu renginde, köşesi olmayan bir şeker.</summary>
    private static void DrawSoft(DrawingContext dc, Color accent)
    {
        var light = accent.R * 0.299 + accent.G * 0.587 + accent.B * 0.114 > 165;
        Tile(dc, Slope(Toward(accent, Colors.White, 0.28), Toward(accent, Colors.Black, 0.18)), 190);
        var ring = Paint(light ? Hex("#1B1D24") : Colors.White);
        dc.DrawGeometry(null, Frozen(new Pen(ring, 62) { LineJoin = PenLineJoin.Round }), Diamond(122));
    }

    /// <summary>Uçbirim: karelerden elmas, kenarında yanan imleç.</summary>
    private static void DrawTerminal(DrawingContext dc, Color accent)
    {
        Tile(dc, Solid("#0C0D11"), 0, Frozen(new Pen(Paint(accent), 14)));
        for (var y = -5; y <= 5; y++)
        for (var x = -5; x <= 5; x++)
        {
            var away = Math.Abs(x) + Math.Abs(y);
            if (away is not (4 or 5)) continue;
            dc.DrawRectangle(Solid(away == 5 ? "#F3F4F6" : "#B9BDC8"), null, new Rect(Middle + x * 36 - 16, Middle + y * 36 - 16, 32, 32));
        }
        dc.DrawRectangle(Paint(accent), null, new Rect(Middle - 34, Middle - 52, 68, 104));
    }

    /// <summary>Dock: elmas, altında yüzen menünün üstünde durur.</summary>
    private static void DrawDock(DrawingContext dc, Color accent)
    {
        Tile(dc, Slope(Hex("#2A2D3A"), Hex("#121318")));
        dc.DrawGeometry(Slope(Hex("#FFFFFF"), Toward(accent, Colors.White, 0.7)), null, Ring(142, 72, Middle, 200));
        dc.DrawRoundedRectangle(Solid("#3A3E4C"), null, new Rect(96, 366, 320, 76), 38, 38);
        dc.DrawRoundedRectangle(Paint(accent), null, new Rect(108, 378, 116, 52), 26, 26);
        foreach (var x in new[] { 275, 355 }) dc.DrawEllipse(Solid("#AEB4C2"), null, new Point(x, 404), 17, 17);
    }

    /// <summary>Cam: üst üste iki saydam elmas ve yağmur damlaları.</summary>
    private static void DrawGlass(DrawingContext dc)
    {
        Tile(dc, Slope(Hex("#2C5C82"), Hex("#0B1830")), 126);
        dc.PushClip(Tiled(126));
        dc.DrawEllipse(Glow("#7FE0F5", 0.5), null, new Point(150, 110), 260, 220);
        dc.Pop();
        dc.DrawGeometry(Slope(Hex("#5FC4E0", 0.75), Hex("#5FC4E0", 0.35)), null, Ring(168, 84, 284, 280));
        dc.DrawGeometry(Slope(Hex("#FFFFFF", 0.95), Hex("#BFEBF7", 0.55)), Line("#FFFFFF", 5, 0.8), Ring(172, 92, 236, 236));
        foreach (var (x, y, size) in new[] { (400.0, 128.0, 1.0), (122, 376, 0.72), (408, 398, 0.6) })
        {
            dc.PushTransform(new MatrixTransform(size, 0, 0, size, x, y));
            dc.DrawGeometry(Solid("#D9F6FD", 0.95), null, Curve(true, (0, -46), (0, -46), (18, -12), (25, 12), (0, 36), (-25, 12), (-18, -12)));
            dc.Pop();
        }
        dc.DrawRoundedRectangle(null, Line("#FFFFFF", 5, 0.28), new Rect(31, 31, 450, 450), 123, 123);
    }

    /// <summary>Karga: kızıl ay elmas olur, önünde dala konmuş karga durur.</summary>
    private static void DrawKarasu(DrawingContext dc)
    {
        Tile(dc, Slope(Hex("#30323A"), Hex("#0B0C10")), 60);
        dc.PushClip(Tiled(60));
        dc.DrawEllipse(Glow("#D0303A", 0.55, 0.3), null, new Point(Middle, Middle), 270, 270);
        dc.DrawGeometry(Slope(Hex("#F0565A"), Hex("#B3222C")), null, Diamond(200));
        var ink = Solid("#08090B");
        dc.DrawGeometry(ink, null, Branch((500, 408, 40), (400, 392, 30), (280, 374, 24), (160, 372, 17), (76, 352, 7)));
        dc.DrawGeometry(ink, null, Branch((180, 372, 14), (140, 410, 9), (112, 418, 3)));
        dc.PushTransform(new MatrixTransform(1.34, 0, 0, 1.34, 236, 374));
        dc.DrawLine(Line("#08090B", 7), new Point(2, -20), new Point(-4, 2));
        dc.DrawLine(Line("#08090B", 7), new Point(20, -20), new Point(16, 2));
        dc.DrawGeometry(ink, null, Curve(true, (-50, -108), (-24, -130), (6, -124), (38, -98), (70, -58), (104, -18), (138, 30), (138, 30),
            (120, 34), (120, 34), (92, 12), (64, -6), (40, -12), (14, -12), (-14, -26), (-36, -56), (-48, -84)));
        dc.DrawGeometry(ink, null, Curve(true, (-112, -136), (-112, -136), (-92, -152), (-66, -156), (-48, -170), (-24, -168), (-6, -150), (0, -124),
            (-10, -104), (-34, -96), (-52, -108), (-62, -130), (-86, -134)));
        dc.DrawEllipse(Solid("#FFD9CC"), null, new Point(-45, -148), 6, 6);
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Torii: batan güneş elmas olur, önünde kapı yükselir.</summary>
    private static void DrawTorii(DrawingContext dc)
    {
        Tile(dc, Vertical(("#2B2350", 1, 0), ("#7A3F6B", 1, 0.62), ("#C8606A", 1, 1)));
        dc.PushClip(Tiled());
        dc.DrawEllipse(Glow("#FFC98F", 0.6), null, new Point(Middle, 240), 270, 250);
        dc.DrawGeometry(Vertical(("#FFF0CF", 1, 0), ("#FFB980", 1, 1)), null, Diamond(196));
        dc.DrawRectangle(Vertical(("#4A2F5C", 1, 0), ("#1A1B3A", 1, 1)), null, new Rect(28, 410, 456, 80));
        var post = Gradient(0, ("#A82632", 1, 0), ("#E8492F", 1, 0.5), ("#A82632", 1, 1));
        foreach (var side in new[] { -1, 1 })
            dc.DrawGeometry(post, null, Polygon((Middle + side * 92 - 17, 180), (Middle + side * 92 + 17, 180), (Middle + side * 112 + 21, 424), (Middle + side * 112 - 21, 424)));
        dc.DrawRectangle(Solid("#D13A2D"), null, new Rect(Middle - 150, 246, 300, 30));
        dc.DrawRectangle(Solid("#D13A2D"), null, new Rect(Middle - 15, 190, 30, 62));
        dc.DrawGeometry(Solid("#E8492F"), null, Curve(true, (82, 160), (82, 160), (170, 176), (256, 180), (342, 176), (430, 160), (430, 160),
            (420, 194), (420, 194), (342, 206), (256, 209), (170, 206), (92, 194), (92, 194)));
        dc.DrawGeometry(Solid("#26162C"), null, Curve(true, (58, 122), (58, 122), (160, 148), (256, 154), (352, 148), (454, 122), (454, 122),
            (440, 162), (440, 162), (350, 180), (256, 185), (162, 180), (72, 162), (72, 162)));
        dc.Pop();
    }

    /// <summary>Sakura: pembe elmasın ortasında açan çiçek ve düşen yapraklar.</summary>
    private static void DrawSakura(DrawingContext dc)
    {
        Tile(dc, Slope(Hex("#4A3580"), Hex("#171132")), 150);
        dc.DrawGeometry(Slope(Hex("#FFD3E4"), Hex("#EE7FAE")), null, Diamond(196));
        // Ucu çentikli yaprak; yukarı bakar.
        var petal = Curve(true, (0, 0), (0, 0), (-42, -46), (-46, -92), (-18, -124), (-18, -124), (0, -104), (0, -104), (18, -124), (18, -124), (46, -92), (42, -46));
        var edge = Line("#2B2055", 9);
        for (var i = 0; i < 5; i++)
        {
            dc.PushTransform(new RotateTransform(i * 72, Middle, Middle));
            dc.PushTransform(new TranslateTransform(Middle, Middle));
            dc.DrawGeometry(Vertical(("#FFFFFF", 1, 0), ("#FFC2DA", 1, 1)), edge, petal);
            dc.Pop();
            dc.Pop();
        }
        for (var i = 0; i < 5; i++)
        {
            var angle = (i * 72 - 54) * Math.PI / 180;
            dc.DrawEllipse(Solid("#D6447F"), null, new Point(Middle + Math.Cos(angle) * 30, Middle + Math.Sin(angle) * 30), 7, 7);
        }
        dc.DrawEllipse(Solid("#D6447F"), null, new Point(Middle, Middle), 13, 13);
        foreach (var (x, y, size, angle) in new[] { (404.0, 420.0, 0.5, 60.0), (112, 150, 0.36, -40) })
        {
            dc.PushTransform(new TransformGroup { Children = { new ScaleTransform(size, size), new RotateTransform(angle), new TranslateTransform(x, y) } });
            dc.DrawGeometry(Solid("#FFC2DA"), null, petal);
            dc.Pop();
        }
    }

    /// <summary>Yılbaşı: elmas, karlı bir ağaç süsü olur.</summary>
    private static void DrawNewYear(DrawingContext dc)
    {
        Tile(dc, Vertical(("#0E1B42", 1, 0), ("#2C4C8E", 1, 1)));
        dc.PushClip(Tiled());
        foreach (var (x, y, r) in new[] { (94.0, 122.0, 9.0), (420, 112, 11), (440, 226, 7), (76, 330, 10), (128, 424, 8), (404, 396, 10), (350, 74, 6), (172, 70, 6) })
            dc.DrawEllipse(Solid("#FFFFFF", 0.85), null, new Point(x, y), r, r);
        dc.DrawLine(Line("#F5BE4B", 9), new Point(Middle, 20), new Point(Middle, 82));
        dc.Pop();
        dc.DrawRoundedRectangle(Solid("#FFE3A1"), null, new Rect(Middle - 27, 72, 54, 38), 9, 9);
        dc.DrawGeometry(Slope(Hex("#FFDD8A"), Hex("#DB9420")), null, Ring(178, 92, Middle, 274));
        dc.DrawGeometry(Solid("#FFF6DC"), null, Curve(true, (256, 208), (256, 208), (268, 262), (322, 274), (322, 274), (268, 286), (256, 340), (256, 340), (244, 286), (190, 274), (190, 274), (244, 262)));
        // Üst kenarlarda biriken kar
        dc.DrawGeometry(Solid("#FFFFFF"), null, Curve(true, (256, 86), (292, 116), (336, 160), (374, 198), (390, 228), (374, 236), (352, 220), (330, 226), (312, 198), (286, 190),
            (272, 158), (256, 148), (240, 170), (222, 172), (206, 206), (180, 206), (164, 232), (138, 238), (122, 228), (138, 198), (176, 160), (220, 116)));
    }

    /// <summary>Yapboz: elmas sekiz parçadan oluşur, biri yerinden çıkmıştır.</summary>
    private static void DrawPuzzle(DrawingContext dc)
    {
        Tile(dc, Solid("#FAFAF7"), 64, Frozen(new Pen(Solid("#0C0C0C"), 18)));
        const double side = 88;
        var pen = Frozen(new Pen(Solid("#FAFAF7"), 9) { LineJoin = PenLineJoin.Round });
        dc.PushTransform(new RotateTransform(45, Middle, Middle));
        // Sağa ve alta bakan kenarlar; komşusu aynı kenarı ters işaretle çizer. Ortadaki boşluğa bakanlar düzdür.
        int Right(int c, int r) => c is < 0 or > 1 || r == 1 ? 0 : (c + r) % 2 == 0 ? 1 : -1;
        int Below(int c, int r) => r is < 0 or > 1 || c == 1 ? 0 : (c + r) % 2 == 0 ? -1 : 1;
        for (var r = 0; r < 3; r++)
        for (var c = 0; c < 3; c++)
        {
            if (c == 1 && r == 1) continue;
            var loose = c == 2 && r == 1;
            var piece = Jigsaw.Piece(Middle + (c - 1.5) * side, Middle + (r - 1.5) * side, side, -Below(c, r - 1), Right(c, r), Below(c, r), -Right(c - 1, r));
            if (loose) dc.PushTransform(new TransformGroup { Children = { new RotateTransform(14, Middle + side, Middle), new TranslateTransform(62, 0) } });
            dc.DrawGeometry(Solid(loose ? "#8D8D88" : "#0C0C0C"), loose ? Frozen(new Pen(Solid("#0C0C0C"), 10) { LineJoin = PenLineJoin.Round }) : pen, piece);
            if (loose) dc.Pop();
        }
        dc.Pop();
    }
}
