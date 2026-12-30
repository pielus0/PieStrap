using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;

namespace PieStrap.Setup;

/// <summary>Uygulamanın hazır tasarımlarından biri; değerler uygulamadaki dosyadan okunur.</summary>
internal sealed class SetupDesign
{
    public static readonly string[] Ids = { "Classic", "Soft", "Terminal", "Dock", "Glass", "Karasu", "Torii", "Sakura", "New Year", "Puzzle" };

    // Kendi rengi olmayan tasarımlar uygulamanın varsayılan renkleriyle açılır (App.xaml).
    private static readonly Dictionary<string, string> BaseColors = new()
    {
        ["background"] = "#121318", ["card"] = "#1B1D24", ["panel"] = "#20222A", ["input"] = "#0E1015", ["border"] = "#2C303C",
        ["button"] = "#282B34", ["buttonHover"] = "#363A45", ["buttonBorder"] = "#4A4F5D", ["text"] = "#F3F4F6",
        ["textMuted"] = "#9CA3AF", ["accent"] = "#7565FF", ["accentText"] = "#FFFFFF",
    };

    private readonly Dictionary<string, object> _values;

    private SetupDesign(string id, Dictionary<string, object> values) { Id = id; _values = values; }

    public string Id { get; }
    public string Font => (string)_values["font"];
    public double CardRadius => Number("card", "radius");
    public double CardBorder => Number("card", "border");
    public double CardOpacity => Number("card", "opacity");
    public double ButtonRadius => Number("button", "radius");
    public bool LaunchPieces => (string)Section("launch")["effect"] == "puzzle";
    public string MenuPosition => (string)Section("menu")["position"];
    public bool MenuLabels => (bool)Section("menu")["labels"];
    public bool MenuFloating => (bool)Section("menu")["floating"];
    public string Scene => (string)Section("window")["scene"];
    public double Dim => Number("window", "dim");

    public Color Color(string name, double opacity = 1)
    {
        var color = (Color)ColorConverter.ConvertFromString(Section("colors").TryGetValue(name, out var own) ? (string)own : BaseColors[name]);
        color.A = (byte)Math.Round(opacity * 255);
        return color;
    }

    public SolidColorBrush Brush(string name, double opacity = 1)
    {
        var brush = new SolidColorBrush(Color(name, opacity));
        brush.Freeze();
        return brush;
    }

    public static SetupDesign Load(string id)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"PieStrap.Themes.{id}.json")
            ?? throw new InvalidOperationException($"Design is missing: {id}");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var json = Regex.Replace(reader.ReadToEnd(), @"^\s*//.*$", "", RegexOptions.Multiline);
        return new SetupDesign(id, new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json));
    }

    /// <summary>Kurulum penceresinin kendisini de bu tasarıma büründürür.</summary>
    public void Apply(ResourceDictionary resources)
    {
        resources["Bg"] = Brush("background");
        resources["Card"] = Brush("card", CardOpacity);
        resources["CardHover"] = Brush("buttonHover");
        resources["Stroke"] = Brush("border");
        resources["Input"] = Brush("input");
        resources["ButtonBg"] = Brush("button");
        resources["PrimaryText"] = Brush("text");
        resources["MutedText"] = Brush("textMuted");
        resources["Accent"] = Brush("accent");
        resources["AccentText"] = Brush("accentText");
        resources["LogoImage"] = PieStrap.Scenes.Logo.Image((string)_values["logo"], Color("accent"));
        resources["CardCorner"] = new CornerRadius(Math.Min(CardRadius, 18));
        resources["ButtonCorner"] = new CornerRadius(Math.Min(ButtonRadius, 18));
        resources["UiFont"] = new FontFamily(Font + ", Segoe UI");
    }

    private Dictionary<string, object> Section(string name) => (Dictionary<string, object>)_values[name];
    private double Number(string section, string name) => Convert.ToDouble(Section(section)[name]);
}
