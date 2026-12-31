using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PieStrap.Services;

/// <summary>
/// Roblox'un varsayılan gökyüzünün altı yüzünü üretir. Hazır gökyüzleri formülle çizilir, kullanıcının resmi kürenin içine sarılır.
/// Yüzlerin sırası ve yönü Roblox'un kendi dosyalarının birbirine değen kenarlarından çıkarıldı.
/// </summary>
internal static class SkyMaker
{
    public const string Own = "own";
    public static string CacheRoot => Path.Combine(AppPaths.BaseDir, "cache", "sky");
    private static readonly object Making = new();
    public static readonly string[] Ready = { "sunset", "night", "candy", "storm", "space" };
    internal static readonly string[] Faces = { "bk", "rt", "ft", "lf", "up", "dn" };
    private const int FaceSize = 1024;
    private const string Version = "1"; // çizim değişirse önbellek yenilensin

    internal delegate (double R, double G, double B) Paint(double x, double y, double z);

    /// <summary>Dosyalar yoksa üretilir; sonraki açılışlarda önbellekten gelir.</summary>
    /// <returns>Roblox klasörüne göre yol ve kaynak dosya; gökyüzü hazırlanamıyorsa boş.</returns>
    public static IReadOnlyList<(string Target, string Source)> Files(string id, string? picture, string cacheRoot, int size = FaceSize)
    {
        var own = id == Own;
        if (own ? !File.Exists(picture) : !Ready.Contains(id)) return [];
        var key = own ? "own-" + Key(picture!) : $"{id}-{Version}";
        var folder = Path.Combine(cacheRoot, key);
        bool Complete() => Faces.All(f => new FileInfo(Path.Combine(folder, FileName(f))) is { Exists: true, Length: > 128 });
        lock (Making)
        if (!Complete())
        {
            var paint = own ? Wrap(picture!) : Painter(id);
            var temp = Path.Combine(cacheRoot, "new-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                foreach (var face in Faces) File.WriteAllBytes(Path.Combine(temp, FileName(face)), Dds(Render(paint, face, size), size));
                try
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                    Directory.Move(temp, folder);
                }
                // Aynı anda açılan ikinci bir PieStrap aynı gökyüzünü bizden önce bitirmiş olabilir.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && Complete()) { }
            }
            finally { TryDelete(temp); }
            // Önceki resimlerden ve yarıda kesilmiş çizimlerden kalanlar yer tutmasın.
            foreach (var old in new DirectoryInfo(cacheRoot).GetDirectories())
                if (own && old.Name.StartsWith("own-") && old.Name != key || old.Name.StartsWith("new-") && DateTime.UtcNow - old.LastWriteTimeUtc > TimeSpan.FromHours(1))
                    TryDelete(old.FullName);
        }
        return Faces.Select(f => ($@"PlatformContent\pc\textures\sky\{FileName(f)}", Path.Combine(folder, FileName(f)))).ToList();
    }

    private static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string FileName(string face) => $"sky512_{face}.tex";

    private static string Key(string picture)
    {
        var info = new FileInfo(picture);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Version}|{info.FullName.ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}")))[..16];
    }

    /// <summary>Ufka bakan küçük bir görünüş.</summary>
    public static BitmapSource Thumbnail(string id, string? picture, int width, int height)
    {
        var paint = id == Own ? Wrap(picture!) : Painter(id);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                double u = (x + 0.5 - width / 2.0) / height * 1.1, v = 0.92 - (y + 0.5) / height * 1.1, length = Math.Sqrt(1 + u * u + v * v);
                Store(pixels, (y * width + x) * 4, paint(1 / length, v / length, -u / length));
            }
        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        result.Freeze();
        return result;
    }

    // ---------- Yüzler ----------

    /// <summary>İçeriden bakınca yan yüzler sağa doğru bk, rt, ft, lf diye gider; üst ve alt yüzler rt yüzüne göre durur.</summary>
    internal static (double X, double Y, double Z) Direction(string face, double u, double v)
    {
        var (x, y, z) = face switch
        {
            "bk" => (u, -v, 1.0), "rt" => (1.0, -v, -u), "ft" => (-u, -v, -1.0), "lf" => (-1.0, -v, u),
            "up" => (v, 1.0, -u), _ => (-v, -1.0, -u),
        };
        var length = Math.Sqrt(x * x + y * y + z * z);
        return (x / length, y / length, z / length);
    }

    internal static byte[] Render(Paint paint, string face, int size)
    {
        var pixels = new byte[size * size * 4];
        Parallel.For(0, size, y =>
        {
            for (var x = 0; x < size; x++)
            {
                var d = Direction(face, (x + 0.5) / size * 2 - 1, (y + 0.5) / size * 2 - 1);
                var color = paint(d.X, d.Y, d.Z);
                // Sıkıştırma yumuşak geçişlerde bant bırakır; çok küçük bir gürültü bunu gizler.
                var grain = (Hash(x, y, size) - 0.5) * 0.012;
                Store(pixels, (y * size + x) * 4, (color.R + grain, color.G + grain, color.B + grain));
            }
        });
        return pixels;
    }

    private static void Store(byte[] pixels, int at, (double R, double G, double B) color)
    {
        pixels[at] = Channel(color.B);
        pixels[at + 1] = Channel(color.G);
        pixels[at + 2] = Channel(color.R);
        pixels[at + 3] = 255;
        static byte Channel(double v) => (byte)Math.Clamp(v * 255 + 0.5, 0, 255);
    }

    // ---------- Hazır gökyüzleri ----------

    private static Paint Painter(string id) => id switch
    {
        "night" => Night, "candy" => Candy, "storm" => Storm, "space" => Space, _ => Sunset,
    };

    private static (double, double, double) Sunset(double x, double y, double z)
    {
        var up = Math.Abs(y);
        var c = Ramp(up, (0, 0xFFC98A), (0.09, 0xF78F63), (0.24, 0xC45C7C), (0.5, 0x5E4386), (1, 0x25265A));
        var sun = x * 0.958 + y * 0.17 + z * -0.23;
        c = Mix(c, Rgb(0xFFE3A8), Math.Exp((sun - 1) * 14) * 0.8);
        c = Mix(c, Rgb(0xFFF6DC), Smooth(0.9968, 0.9976, sun) * Smooth(0, 0.02, y + 0.01));
        c = Mix(c, Mix(Rgb(0x6D3F6E), Rgb(0xFFB08A), Smooth(-0.2, 0.9, sun)), Clouds(x, up, z, 1.3, 0.52) * 0.8);
        return y < 0 ? Mix(c, Rgb(0x3A2A4E), Smooth(0, 0.7, up) * 0.8) : c;
    }

    private static (double, double, double) Night(double x, double y, double z)
    {
        var up = Math.Abs(y);
        var c = Ramp(up, (0, 0x24406B), (0.12, 0x152A52), (0.45, 0x0A1433), (1, 0x050919));
        var band = Math.Exp(-Math.Pow((x * 0.55 + y * 0.45 + z * 0.7) * 4.2, 2)) * (0.35 + 0.9 * Fbm(x * 5 + 3, y * 5, z * 5));
        c = Mix(c, Rgb(0x7F8FC9), Math.Clamp(band * 0.42, 0, 1));
        var stars = Stars(x, y, z) * Smooth(0.0, 0.25, up);
        c = (c.R + stars, c.G + stars, c.B + stars);
        return y < 0 ? Mix(c, Rgb(0x070C1C), Smooth(0, 0.4, up) * 0.9) : c;
    }

    private static (double, double, double) Candy(double x, double y, double z)
    {
        var up = Math.Abs(y);
        var c = Ramp(up, (0, 0xFFE0EC), (0.15, 0xFFB9D9), (0.4, 0xC9A9F2), (1, 0x84B6F7));
        c = Mix(c, Rgb(0xFFF7FB), Clouds(x, up, z, 1.0, 0.46) * 0.9);
        return y < 0 ? Mix(c, Rgb(0xE6B7DB), Smooth(0, 0.6, up) * 0.7) : c;
    }

    private static (double, double, double) Storm(double x, double y, double z)
    {
        var up = Math.Abs(y);
        var c = Ramp(up, (0, 0x98A4AE), (0.1, 0x73808C), (0.4, 0x4A5561), (1, 0x343D48));
        var cover = Clouds(x, up, z, 1.1, 0.34);
        c = Mix(c, Mix(Rgb(0x262D36), Rgb(0x8994A0), Fbm(x * 6, y * 6 + 9, z * 6)), cover * 0.85);
        return y < 0 ? Mix(c, Rgb(0x2B323B), Smooth(0, 0.6, up) * 0.8) : c;
    }

    private static (double, double, double) Space(double x, double y, double z)
    {
        double a = Fbm(x * 2.2 + 7, y * 2.2, z * 2.2), b = Fbm(x * 2.8, y * 2.8 + 4, z * 2.8 + 2), fine = Fbm(x * 9, y * 9, z * 9 + 5);
        var c = Rgb(0x05040F);
        c = Mix(c, Rgb(0x5B2A9E), Smooth(0.46, 0.82, a) * (0.5 + 0.5 * fine));
        c = Mix(c, Rgb(0x1E7FB8), Smooth(0.52, 0.85, b) * 0.65 * (0.4 + 0.6 * fine));
        c = Mix(c, Rgb(0xE86AA8), Smooth(0.6, 0.85, a * 0.6 + b * 0.5) * 0.55);
        var stars = Stars(x, y, z);
        return (c.R + stars, c.G + stars, c.B + stars);
    }

    private static double Clouds(double x, double up, double z, double scale, double cover)
    {
        var flat = scale / (up + 0.12);
        var noise = Fbm(x * flat + 11, z * flat + 5, 1.7);
        return Smooth(cover, cover + 0.26, noise) * Smooth(0.02, 0.16, up);
    }

    /// <summary>Göğü küçük hücrelere böler; hücrelerin azında rastgele parlaklıkta bir yıldız vardır.</summary>
    private static double Stars(double x, double y, double z)
    {
        const double cells = 85;
        double px = x * cells, py = y * cells, pz = z * cells;
        int cx = (int)Math.Floor(px), cy = (int)Math.Floor(py), cz = (int)Math.Floor(pz);
        var pick = Hash(cx, cy, cz);
        if (pick < 0.972) return 0;
        double dx = px - cx - 0.5, dy = py - cy - 0.5, dz = pz - cz - 0.5;
        // Yıldız kürenin yüzeyine düşsün diye yalnızca bakış yönüne dik uzaklık sayılır.
        var along = dx * x + dy * y + dz * z;
        var distance = Math.Sqrt(Math.Max(0, dx * dx + dy * dy + dz * dz - along * along));
        var bright = (pick - 0.972) / 0.028;
        return Smooth(0.16 + bright * 0.16, 0, distance) * (0.35 + bright * 0.75) * Smooth(0.5, 0.3, Math.Abs(along));
    }

    // ---------- Kullanıcının resmi ----------

    /// <summary>İkiye bir en-boydaki resim 360° panorama sayılır. Ötekiler ufka iki kez, ikincisi aynalı sarılır; böylece ek yeri görünmez.</summary>
    internal static Paint Wrap(string picture)
    {
        var (pixels, width, height) = Load(picture);
        (double R, double G, double B) At(int px, int py)
        {
            var i = (Math.Clamp(py, 0, height - 1) * width + px) * 4;
            return (pixels[i + 2] / 255.0, pixels[i + 1] / 255.0, pixels[i] / 255.0);
        }
        (double R, double G, double B) Sample(double sx, double sy, bool repeat)
        {
            double fx = sx * width - 0.5, fy = sy * height - 0.5;
            int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
            int Column(int c) => repeat ? ((c % width) + width) % width : Math.Clamp(c, 0, width - 1);
            return Mix(Mix(At(Column(x0), y0), At(Column(x0 + 1), y0), fx - x0), Mix(At(Column(x0), y0 + 1), At(Column(x0 + 1), y0 + 1), fx - x0), fy - y0);
        }

        var ratio = width / (double)height;
        if (ratio is > 1.95 and < 2.05)
            return (x, y, z) => Sample(Math.Atan2(-z, x) / (2 * Math.PI) + 0.5, Math.Acos(Math.Clamp(y, -1, 1)) / Math.PI, repeat: true);

        (double R, double G, double B) Row(int row)
        {
            double r = 0, g = 0, b = 0;
            for (var x = 0; x < width; x++) { var c = At(x, row); r += c.R; g += c.G; b += c.B; }
            return (r / width, g / width, b / width);
        }
        (double R, double G, double B) top = Row(0), bottom = Row(height - 1);
        const double low = -20;
        var span = Math.Min(95, 180 / ratio);
        return (x, y, z) =>
        {
            var turn = Math.Atan2(-z, x) / Math.PI; // -1..1, 0 rt yönü
            var degrees = Math.Asin(Math.Clamp(y, -1, 1)) * 180 / Math.PI;
            var across = Math.Abs(turn) <= 0.5 ? turn + 0.5 : 1.5 - Math.Abs(turn);
            if (turn < -0.5) across = -0.5 - turn;
            var color = Sample(across, 1 - (degrees - low) / span, repeat: false);
            color = Mix(color, top, Smooth(low + span - 18, low + span, degrees));
            return Mix(color, bottom, Smooth(low + 10, low, degrees));
        };
    }

    private static (byte[] Pixels, int Width, int Height) Load(string picture)
    {
        using var stream = File.OpenRead(picture);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
        BitmapSource image = frame;
        var shrink = 4096.0 / Math.Max(image.PixelWidth, image.PixelHeight);
        if (shrink < 1) image = new TransformedBitmap(image, new ScaleTransform(shrink, shrink));
        // Telefonlar yan çekilen fotoğrafı döndürmez, yalnızca yönünü yazar.
        if (Turn(frame) is var turn and not 0) image = new TransformedBitmap(image, new RotateTransform(turn));
        image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        return (pixels, image.PixelWidth, image.PixelHeight);
    }

    private static int Turn(BitmapFrame frame)
    {
        try
        {
            return (frame.Metadata as BitmapMetadata)?.GetQuery("/app1/ifd/{ushort=274}") switch { (ushort)3 => 180, (ushort)6 => 90, (ushort)8 => 270, _ => 0 };
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException or IOException or System.Runtime.InteropServices.COMException) { return 0; }
    }

    // ---------- Renk ve gürültü ----------

    private static (double R, double G, double B) Rgb(int hex) => ((hex >> 16) / 255.0, (hex >> 8 & 255) / 255.0, (hex & 255) / 255.0);

    private static (double R, double G, double B) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t) =>
        (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    private static (double R, double G, double B) Ramp(double at, params (double At, int Color)[] stops)
    {
        for (var i = 1; i < stops.Length; i++)
            if (at <= stops[i].At) return Mix(Rgb(stops[i - 1].Color), Rgb(stops[i].Color), Smooth(stops[i - 1].At, stops[i].At, at));
        return Rgb(stops[^1].Color);
    }

    private static double Smooth(double from, double to, double value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static double Hash(int x, int y, int z)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 * 13 + z * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177;
            h = (h ^ (h >> 16)) * 2246822519;
            return (h ^ (h >> 15)) / (double)uint.MaxValue;
        }
    }

    private static double Fbm(double x, double y, double z)
    {
        double sum = 0, part = 0.5;
        for (var i = 0; i < 5; i++, part /= 2, x = x * 2.03 + 1.7, y = y * 2.03 + 9.2, z = z * 2.03 + 3.1) sum += Noise(x, y, z) * part;
        return sum / 0.96875;
    }

    private static double Noise(double x, double y, double z)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y), iz = (int)Math.Floor(z);
        double fx = Smooth(0, 1, x - ix), fy = Smooth(0, 1, y - iy), fz = Smooth(0, 1, z - iz);
        double Line(int dy, int dz) => Hash(ix, iy + dy, iz + dz) + (Hash(ix + 1, iy + dy, iz + dz) - Hash(ix, iy + dy, iz + dz)) * fx;
        double Side(int dz) => Line(0, dz) + (Line(1, dz) - Line(0, dz)) * fy;
        return Side(0) + (Side(1) - Side(0)) * fz;
    }

    // ---------- Dosya ----------

    /// <summary>Roblox'un kendi dosyalarıyla aynı biçim: DXT1 sıkıştırmalı DDS, bütün küçük boyutlarıyla.</summary>
    internal static byte[] Dds(byte[] pixels, int size)
    {
        var levels = System.Numerics.BitOperations.Log2((uint)size) + 1;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("DDS "u8);
        foreach (var value in new[] { 124, 0xA1007, size, size, size * size / 2, 0, levels }) writer.Write(value);
        writer.Write(new byte[44]);
        writer.Write(32);
        writer.Write(4); // sıkıştırma türü adıyla verilir
        writer.Write("DXT1"u8);
        writer.Write(new byte[20]);
        writer.Write(0x401008);
        writer.Write(new byte[16]);
        for (var level = 0; level < levels; level++)
        {
            writer.Write(Dxt1(pixels, size));
            if (size == 1) break;
            pixels = Half(pixels, size);
            size /= 2;
        }
        return stream.ToArray();
    }

    private static byte[] Half(byte[] pixels, int size)
    {
        var half = size / 2;
        var result = new byte[half * half * 4];
        for (var y = 0; y < half; y++)
            for (var x = 0; x < half; x++)
                for (var c = 0; c < 4; c++)
                {
                    int i = (y * 2 * size + x * 2) * 4 + c, below = i + size * 4;
                    result[(y * half + x) * 4 + c] = (byte)((pixels[i] + pixels[i + 4] + pixels[below] + pixels[below + 4] + 2) / 4);
                }
        return result;
    }

    private static byte[] Dxt1(byte[] pixels, int size)
    {
        var blocks = Math.Max(1, size / 4);
        var result = new byte[blocks * blocks * 8];
        Parallel.For(0, blocks, by =>
        {
            Span<int> r = stackalloc int[16], g = stackalloc int[16], b = stackalloc int[16];
            for (var bx = 0; bx < blocks; bx++)
            {
                int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
                for (var i = 0; i < 16; i++)
                {
                    var at = (Math.Min(by * 4 + i / 4, size - 1) * size + Math.Min(bx * 4 + i % 4, size - 1)) * 4;
                    (b[i], g[i], r[i]) = (pixels[at], pixels[at + 1], pixels[at + 2]);
                    (minR, minG, minB) = (Math.Min(minR, r[i]), Math.Min(minG, g[i]), Math.Min(minB, b[i]));
                    (maxR, maxG, maxB) = (Math.Max(maxR, r[i]), Math.Max(maxG, g[i]), Math.Max(maxB, b[i]));
                }
                // Bir renk artarken öteki azalıyorsa uçlar kutunun öteki köşegenindedir. Ölçü, blokta en çok değişen renktir.
                int rangeR = maxR - minR, rangeG = maxG - minG, rangeB = maxB - minB;
                var lead = rangeG >= rangeR && rangeG >= rangeB ? g : rangeR >= rangeB ? r : b;
                var middle = lead == g ? minG + maxG : lead == r ? minR + maxR : minB + maxB;
                long red = 0, green = 0, blue = 0;
                for (var i = 0; i < 16; i++)
                {
                    var offset = lead[i] * 2 - middle;
                    red += (r[i] * 2 - minR - maxR) * offset;
                    green += (g[i] * 2 - minG - maxG) * offset;
                    blue += (b[i] * 2 - minB - maxB) * offset;
                }
                if (red < 0) (minR, maxR) = (maxR, minR);
                if (green < 0) (minG, maxG) = (maxG, minG);
                if (blue < 0) (minB, maxB) = (maxB, minB);
                int first = Pack(maxR, maxG, maxB), second = Pack(minR, minG, minB);
                if (first < second) (first, second) = (second, first); // büyük olan önce: dört renkli kip
                uint indexes = 0;
                if (first != second)
                {
                    var (r0, g0, b0) = Unpack(first);
                    var (r1, g1, b1) = Unpack(second);
                    int dr = r1 - r0, dg = g1 - g0, db = b1 - b0, length = dr * dr + dg * dg + db * db;
                    for (var i = 0; i < 16; i++)
                    {
                        var along = ((r[i] - r0) * dr + (g[i] - g0) * dg + (b[i] - b0) * db) / (double)length;
                        var step = (int)Math.Clamp(Math.Round(along * 3), 0, 3);
                        indexes |= (uint)(step switch { 0 => 0, 1 => 2, 2 => 3, _ => 1 }) << (i * 2);
                    }
                }
                var to = result.AsSpan((by * blocks + bx) * 8, 8);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(to, (ushort)first);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(to[2..], (ushort)second);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(to[4..], indexes);
            }
        });
        return result;

        static int Pack(int r, int g, int b) => (r * 31 + 127) / 255 << 11 | (g * 63 + 127) / 255 << 5 | (b * 31 + 127) / 255;
        static (int, int, int) Unpack(int c) => ((c >> 11) * 255 / 31, (c >> 5 & 63) * 255 / 63, (c & 31) * 255 / 31);
    }
}
