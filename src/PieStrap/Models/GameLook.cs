namespace PieStrap.Models;

/// <summary>Oyunun üstüne çizilen nişangâh ve oynarken uygulanan ekran rengi. Roblox'un dosyalarına dokunmaz.</summary>
public sealed class GameLook
{
    public static readonly string[] Shapes = { "cross", "crossdot", "dot", "circle", "t", "x" };

    public bool Crosshair { get; set; }
    public string Shape { get; set; } = "cross";
    public string Color { get; set; } = "#3DFF6E";
    /// <summary>Piksel.</summary>
    public int Size { get; set; } = 8;
    public int Thickness { get; set; } = 2;
    public int Gap { get; set; } = 4;
    public bool Outline { get; set; } = true;

    public bool Colors { get; set; }
    /// <summary>Yüzde; 100 değişiklik yok demektir.</summary>
    public int Brightness { get; set; } = 100;
    public int Vividness { get; set; } = 100;
    public int Warmth { get; set; }

    public GameLook Copy() => (GameLook)MemberwiseClone();

    /// <summary>Elle değiştirilmiş veya yedekten gelen ayarları geçerli sınırlara çeker.</summary>
    public GameLook Clean()
    {
        if (!Shapes.Contains(Shape)) Shape = "cross";
        if (!ColorPicker.TryParse(Color ?? "", out _)) Color = "#3DFF6E";
        Size = Math.Clamp(Size, 2, 40);
        Thickness = Math.Clamp(Thickness, 1, 10);
        Gap = Math.Clamp(Gap, 0, 30);
        Brightness = Math.Clamp(Brightness, 60, 150);
        Vividness = Math.Clamp(Vividness, 0, 200);
        Warmth = Math.Clamp(Warmth, 0, 100);
        return this;
    }
}
