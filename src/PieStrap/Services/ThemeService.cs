using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using PieStrap.Scenes;
using FontFamily = System.Windows.Media.FontFamily;

namespace PieStrap.Services;

public enum ThemeProblemKind { Syntax, UnknownSetting, WrongValue, OutOfRange, FontMissing, ImageMissing, VideoFailed, Unreadable }

/// <param name="Line">Dosyadaki satır; bilinmiyorsa 0.</param>
public sealed record ThemeProblem(ThemeProblemKind Kind, int Line = 0, string Setting = "", string Detail = "");

/// <summary>Bir tasarımın değerleri. Varsayılanlar Classic tasarımıdır.</summary>
public sealed class ThemeDesign
{
    public string Name { get; set; } = "Classic";
    public string Author { get; set; } = "";
    public string Font { get; set; } = "Segoe UI";
    public double Spacing { get; set; } = 1;
    internal string? OwnLogo { get; set; }
    /// <summary><see cref="Logo.Names"/> içinden biri. Dosyada yazmıyorsa sahneye uyar.</summary>
    public string LogoName => OwnLogo ?? Logo.ForScene(Image.Length > 0 ? "" : Scene);
    public double CardRadius { get; set; } = 10;
    public double CardBorder { get; set; } = 1;
    public double CardOpacity { get; set; } = 1;
    public double ButtonRadius { get; set; } = 7;
    public double ButtonBorder { get; set; } = 1;
    /// <summary>0.8.3'te yapbozu açan ayar; eski dosyalar çalışmaya devam etsin.</summary>
    internal bool LegacyPieces { get; set; }
    internal string? OwnLaunchEffect { get; set; }
    /// <summary>Başlat düğmesinin hareketi: <see cref="ButtonEffect.Names"/> içinden biri.</summary>
    public string LaunchEffect => OwnLaunchEffect ?? (LegacyPieces ? ButtonEffect.Puzzle : ButtonEffect.None);
    public double LaunchStrength { get; set; } = 1;
    public double LaunchSpeed { get; set; } = 1;
    /// <summary>Boşsa PieStrap'in kendi yazısı görünür.</summary>
    public string LaunchText { get; set; } = "";
    public double LaunchTextSize { get; set; } = 20;
    public double LaunchHeight { get; set; } = 84;
    /// <summary>Yazılmamışsa öteki düğmelerle aynıdır.</summary>
    public double? LaunchRadius { get; set; }
    /// <summary>Düğmenin içindeki resim, GIF veya video.</summary>
    public string LaunchImage { get; set; } = "";
    public double LaunchDim { get; set; } = 0.35;
    /// <summary>Yazının altında Roblox'un hangi hesapla açılacağı görünür.</summary>
    public bool LaunchAccount { get; set; } = true;
    public double InputRadius { get; set; } = 6;
    public double InputBorder { get; set; } = 1;
    /// <summary>Resim, GIF veya video dosyasının adı. Doluysa sahnenin yerine geçer.</summary>
    public string Image { get; set; } = "";
    /// <summary>PieStrap'in çizdiği hareketli sahnenin adı.</summary>
    public string Scene { get; set; } = "";
    public double ImageDim { get; set; } = 0.6;
    public double ImageBlur { get; set; }
    public string MenuPosition { get; set; } = "left";
    public bool MenuLabels { get; set; } = true;
    public bool MenuFloating { get; set; }
    /// <summary>Tasarımın klasöründe bulunması gereken dosyalar.</summary>
    public IReadOnlyList<string> MediaFiles => new[] { Image, LaunchImage }.Where(i => i.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    public bool HasWallpaper => Image.Length > 0 || Scene.Length > 0;
    /// <summary>Uygulama fırçası adı → renk; yalnızca dosyada yazılı olanlar.</summary>
    public Dictionary<string, Color> Colors { get; } = new(StringComparer.Ordinal);
}

public sealed record ThemeEntry(string Id, string Name, bool BuiltIn);

/// <param name="Design">Dosya okunamadıysa veya yazımı bozuksa null.</param>
public sealed record ThemeLoadResult(ThemeDesign? Design, IReadOnlyList<ThemeProblem> Problems);

/// <summary>
/// Tasarım dosyalarını okur ve uygular. Dosya yalnızca bilinen ayarları ve sınırlı değerleri taşır; XAML veya kod
/// yüklenmez, ağ adresi ve klasör dışı yol kabul edilmez. Böylece indirilen bir tema güvenle açılabilir.
/// </summary>
public static class ThemeService
{
    public const string DefaultId = "Classic";
    private const string UserPrefix = "user:";
    private const string FileName = "theme.json";
    private const int MaxFileBytes = 256 * 1024;
    private static readonly string[] BuiltIn = { "Classic", "Soft", "Terminal", "Dock", "Glass", "Karasu", "Torii", "Sakura", "New Year", "Puzzle" };

    private static readonly Dictionary<string, string> ColorBrushes = new(StringComparer.Ordinal)
    {
        ["background"] = "BgBrush", ["card"] = "CardBrush", ["panel"] = "SubCardBrush", ["input"] = "InputBgBrush",
        ["border"] = "BorderBrushColor", ["button"] = "ButtonBrush", ["buttonHover"] = "ButtonHoverBrush",
        ["buttonBorder"] = "ButtonBorderBrush", ["text"] = "TextPrimary", ["textMuted"] = "TextMuted",
        ["accent"] = "AccentBrush", ["accentText"] = "AccentTextBrush",
        ["launch"] = "LaunchBrush", ["launchText"] = "LaunchTextBrush",
    };

    private static readonly Dictionary<string, (double Min, double Max, Action<ThemeDesign, double> Set)> Numbers = new(StringComparer.Ordinal)
    {
        ["spacing"] = (0.6, 1.6, (d, v) => d.Spacing = v),
        ["card.radius"] = (0, 32, (d, v) => d.CardRadius = v),
        ["card.border"] = (0, 4, (d, v) => d.CardBorder = v),
        ["card.opacity"] = (0.2, 1, (d, v) => d.CardOpacity = v),
        ["button.radius"] = (0, 32, (d, v) => d.ButtonRadius = v),
        ["button.border"] = (0, 4, (d, v) => d.ButtonBorder = v),
        ["input.radius"] = (0, 20, (d, v) => d.InputRadius = v),
        ["input.border"] = (0, 4, (d, v) => d.InputBorder = v),
        ["window.dim"] = (0, 1, (d, v) => d.ImageDim = v),
        ["window.blur"] = (0, 60, (d, v) => d.ImageBlur = v),
        ["launch.strength"] = (0.2, 2, (d, v) => d.LaunchStrength = v),
        ["launch.speed"] = (0.2, 3, (d, v) => d.LaunchSpeed = v),
        ["launch.textSize"] = (12, 30, (d, v) => d.LaunchTextSize = v),
        ["launch.height"] = (64, 140, (d, v) => d.LaunchHeight = v),
        ["launch.radius"] = (0, 70, (d, v) => d.LaunchRadius = v),
        ["launch.dim"] = (0, 1, (d, v) => d.LaunchDim = v),
    };

    private static readonly Dictionary<string, Action<ThemeDesign, string>> Texts = new(StringComparer.Ordinal)
    {
        ["name"] = (d, v) => d.Name = v, ["author"] = (d, v) => d.Author = v,
        ["font"] = (d, v) => d.Font = v, ["window.image"] = (d, v) => d.Image = v,
        ["launch.image"] = (d, v) => d.LaunchImage = v, ["launch.text"] = (d, v) => d.LaunchText = OneLine(v),
    };

    private static readonly Dictionary<string, (string[] Allowed, Action<ThemeDesign, string> Set)> Choices = new(StringComparer.Ordinal)
    {
        ["logo"] = (Logo.Names, (d, v) => d.OwnLogo = v),
        ["menu.position"] = (["left", "right", "top", "bottom"], (d, v) => d.MenuPosition = v),
        ["window.scene"] = (["", .. Scene.Names], (d, v) => d.Scene = v),
        ["launch.effect"] = (ButtonEffect.Names, (d, v) => d.OwnLaunchEffect = v),
    };

    private static readonly Dictionary<string, Action<ThemeDesign, bool>> Switches = new(StringComparer.Ordinal)
    {
        ["menu.labels"] = (d, v) => d.MenuLabels = v, ["menu.floating"] = (d, v) => d.MenuFloating = v,
        ["button.pieces"] = (d, v) => d.LegacyPieces = v, ["launch.account"] = (d, v) => d.LaunchAccount = v,
    };

    private static readonly string[] Sections = { "card", "button", "input", "menu", "launch", "window", "colors" };

    public const int MaxLaunchText = 40;

    private static string OneLine(string text)
    {
        text = Regex.Replace(text, @"[\s\p{Cc}]+", " ").Trim();
        return text.Length > MaxLaunchText ? text[..MaxLaunchText].Trim() : text;
    }

    public static bool IsBuiltIn(string? id) => BuiltIn.Contains(id);

    public static string ThemesDir => Path.Combine(AppPaths.BaseDir, "Themes");

    // ---------- Liste ve dosyalar ----------

    public static IReadOnlyList<ThemeEntry> List(string? themesDir = null)
    {
        var entries = BuiltIn.Select(name => new ThemeEntry(name, name, true)).ToList();
        try
        {
            var root = new DirectoryInfo(themesDir ?? ThemesDir);
            if (root.Exists)
                entries.AddRange(root.GetDirectories().Where(d => File.Exists(Path.Combine(d.FullName, FileName)))
                    .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(d => new ThemeEntry(UserPrefix + d.Name, d.Name, false)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Temalar listelenemedi.", ex); }
        return entries;
    }

    /// <summary>Kullanıcı temasının klasörü; hazır tasarımda veya geçersiz adda null.</summary>
    public static string? UserFolder(string? id, string? themesDir = null)
    {
        if (id?.StartsWith(UserPrefix, StringComparison.Ordinal) != true) return null;
        var name = id[UserPrefix.Length..];
        return IsPlainName(name) ? Path.Combine(themesDir ?? ThemesDir, name) : null;
    }

    public static string? UserFile(string? id, string? themesDir = null) =>
        UserFolder(id, themesDir) is { } folder ? Path.Combine(folder, FileName) : null;

    /// <summary>Seçili tasarımı, yanındaki resimle birlikte yeni bir kullanıcı temasına kopyalar.</summary>
    public static string Copy(string id, string? themesDir = null)
    {
        var root = themesDir ?? ThemesDir;
        var folder = UserFolder(id, root);
        var text = folder is null ? ReadBuiltIn(id) : File.ReadAllText(Path.Combine(folder, FileName));
        var baseName = "My " + (folder is null ? (BuiltIn.Contains(id) ? id : DefaultId) : Path.GetFileName(folder));
        var name = baseName;
        for (var i = 2; Directory.Exists(Path.Combine(root, name)); i++) name = $"{baseName} {i}";

        var target = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        File.WriteAllText(Path.Combine(target, FileName),
            new Regex("(\"name\"\\s*:\\s*)\"[^\"]*\"").Replace(text, m => m.Groups[1].Value + JsonSerializer.Serialize(name), 1));
        if (folder is not null)
            foreach (var media in Parse(Encoding.UTF8.GetBytes(text)).Design?.MediaFiles ?? [])
                if (File.Exists(Path.Combine(folder, media))) File.Copy(Path.Combine(folder, media), Path.Combine(target, media));
        return UserPrefix + name;
    }

    /// <summary>
    /// Resim, GIF veya videoyu temanın klasörüne kopyalayıp dosyaya yazar; <paramref name="source"/> null ise kaldırır.
    /// Dosyadaki açıklamalar ve diğer ayarlar olduğu gibi kalır.
    /// </summary>
    public static void SetWallpaper(string id, string? source, string? themesDir = null)
    {
        var folder = UserFolder(id, themesDir) ?? throw new IOException("Hazır tasarım değiştirilemez.");
        var file = Path.Combine(folder, FileName);
        var name = source is null ? "" : AddMedia(id, source, themesDir);
        // Kopyalama uzun sürebilir; bu arada kaydedilen bir değişiklik kaybolmasın diye metin en son okunur.
        File.WriteAllBytes(file, WithText(File.ReadAllBytes(file), "window", "image", name));
    }

    /// <summary>Resim, GIF veya videoyu temanın klasörüne kopyalar ve oradaki adını döndürür. Aynı adlı eski dosyanın üstüne yazmaz.</summary>
    public static string AddMedia(string id, string source, string? themesDir = null)
    {
        var folder = UserFolder(id, themesDir) ?? throw new IOException("Hazır tasarım değiştirilemez.");
        var (stem, extension) = (Path.GetFileNameWithoutExtension(source), Path.GetExtension(source));
        var name = stem + extension;
        if (string.Equals(Path.GetFullPath(source), Path.Combine(folder, name), StringComparison.OrdinalIgnoreCase)) return name;
        for (var i = 2; File.Exists(Path.Combine(folder, name)); i++) name = $"{stem} {i}{extension}";
        File.Copy(source, Path.Combine(folder, name));
        return name;
    }

    /// <summary>Tek bir metin değerini yerinde değiştirir; ayar veya bölüm yoksa ekler.</summary>
    internal static byte[] WithText(byte[] json, string section, string name, string value) =>
        WithValue(json, section, name, JsonSerializer.Serialize(value));

    /// <summary>Tek bir değeri yerinde değiştirir; ayar veya bölüm yoksa ekler. Açıklamalar ve diğer ayarlar olduğu gibi kalır.</summary>
    /// <param name="section">Ayar bir bölümün içinde değilse null.</param>
    internal static byte[] WithValue(byte[] json, string? section, string name, string text)
    {
        var skip = json.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var reader = new Utf8JsonReader(json.AsSpan(skip), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        int root = -1, inside = -1, start = -1, end = -1;
        string? property = null;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName) { property = reader.GetString(); continue; }
            var at = skip + (int)reader.TokenStartIndex;
            if (reader.TokenType == JsonTokenType.StartObject && reader.CurrentDepth == 0) root = at + 1;
            else if (section is null)
            {
                if (reader.CurrentDepth != 1 || property != name || reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray) continue;
                start = at;
                reader.Skip();
                end = skip + (int)reader.BytesConsumed;
                property = null;
            }
            else if (reader.TokenType == JsonTokenType.StartObject && reader.CurrentDepth == 1 && property == section) inside = at + 1;
            else if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == 1 && inside >= 0) break;
            else if (inside >= 0 && reader.CurrentDepth == 2 && property == name)
            {
                start = at;
                reader.Skip();
                end = skip + (int)reader.BytesConsumed;
            }
        }
        if (root < 0) throw new JsonException();
        var (from, to, insert) = start >= 0 ? (start, end, text)
            : inside >= 0 ? (inside, inside, $" \"{name}\": {text}{(IsEmptyObject(json, inside) ? "" : ",")}")
            : section is null ? (root, root, $"\n  \"{name}\": {text}{(IsEmptyObject(json, root) ? "" : ",")}")
            : (root, root, $"\n  \"{section}\": {{ \"{name}\": {text} }}{(IsEmptyObject(json, root) ? "" : ",")}");
        return [.. json.AsSpan(0, from), .. Encoding.UTF8.GetBytes(insert), .. json.AsSpan(to)];
    }

    private static bool IsEmptyObject(byte[] json, int inside)
    {
        var reader = new Utf8JsonReader(json.AsSpan(inside - 1), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return reader.Read() && reader.Read() && reader.TokenType == JsonTokenType.EndObject;
    }

    private static string ReadBuiltIn(string id)
    {
        var name = BuiltIn.Contains(id) ? id : DefaultId;
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"PieStrap.Themes.{name}.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static bool IsPlainName(string name) =>
        name.Length > 0 && name is not ("." or "..") && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    // ---------- Okuma ----------

    public static ThemeLoadResult Load(string? id, string? themesDir = null)
    {
        if (id?.StartsWith(UserPrefix, StringComparison.Ordinal) != true)
            return Parse(Encoding.UTF8.GetBytes(ReadBuiltIn(id ?? DefaultId)));
        try
        {
            var file = new FileInfo(UserFile(id, themesDir) ?? throw new IOException("Geçersiz tema adı."));
            if (file.Length > MaxFileBytes) throw new IOException("Tema dosyası çok büyük.");
            var result = Parse(File.ReadAllBytes(file.FullName));
            if (result.Design is not { } design) return result;
            bool Missing(string image) => image.Length > 0 && !File.Exists(Path.Combine(file.DirectoryName!, image));
            var problems = result.Problems.ToList();
            if (Missing(design.Image))
            {
                problems.Add(new ThemeProblem(ThemeProblemKind.ImageMissing, Setting: "window.image", Detail: design.Image));
                design.Image = "";
            }
            if (Missing(design.LaunchImage))
            {
                problems.Add(new ThemeProblem(ThemeProblemKind.ImageMissing, Setting: "launch.image", Detail: design.LaunchImage));
                design.LaunchImage = "";
            }
            return result with { Problems = problems };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write("Tema okunamadı.", ex);
            return new ThemeLoadResult(null, [new ThemeProblem(ThemeProblemKind.Unreadable)]);
        }
    }

    /// <summary>Hatalı değerler atlanıp satırıyla bildirilir; yalnızca yazımı bozuk dosya tamamen reddedilir.</summary>
    public static ThemeLoadResult Parse(byte[] json)
    {
        ReadOnlySpan<byte> data = json;
        if (data.StartsWith(Encoding.UTF8.Preamble)) data = data[Encoding.UTF8.Preamble.Length..];
        var design = new ThemeDesign();
        var problems = new List<ThemeProblem>();
        var reader = new Utf8JsonReader(data, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 8,
        });
        try
        {
            string? section = null, property = null;
            while (reader.Read())
            {
                var line = data[..(int)reader.TokenStartIndex].Count((byte)'\n') + 1;
                if (reader.TokenType == JsonTokenType.PropertyName) { property = reader.GetString(); continue; }
                if (reader.TokenType == JsonTokenType.EndObject) { section = null; continue; }
                var key = section is null ? property ?? "" : $"{section}.{property}";
                if (reader.TokenType == JsonTokenType.StartObject)
                {
                    if (reader.CurrentDepth == 0) continue;
                    if (section is null && Sections.Contains(property)) { section = property; continue; }
                    problems.Add(new(ThemeProblemKind.UnknownSetting, line, key));
                    reader.Skip();
                }
                else if (reader.TokenType == JsonTokenType.StartArray)
                {
                    problems.Add(new(IsKnown(key) ? ThemeProblemKind.WrongValue : ThemeProblemKind.UnknownSetting, line, key));
                    reader.Skip();
                }
                else if (ReadValue(ref reader, design, key, line) is { } problem) problems.Add(problem);
            }
        }
        catch (JsonException ex)
        {
            return new ThemeLoadResult(null, [new ThemeProblem(ThemeProblemKind.Syntax, (int)(ex.LineNumber ?? 0) + 1)]);
        }
        catch (InvalidOperationException) // geçersiz UTF-8 metin
        {
            return new ThemeLoadResult(null, [new ThemeProblem(ThemeProblemKind.Unreadable)]);
        }
        return new ThemeLoadResult(design, problems);
    }

    private static bool IsKnown(string key) => Numbers.ContainsKey(key) || Texts.ContainsKey(key) || Choices.ContainsKey(key) ||
        Switches.ContainsKey(key) || Sections.Contains(key) ||
        key.StartsWith("colors.", StringComparison.Ordinal) && ColorBrushes.ContainsKey(key["colors.".Length..]);

    private static ThemeProblem? ReadValue(ref Utf8JsonReader reader, ThemeDesign design, string key, int line)
    {
        if (!IsKnown(key)) return new(ThemeProblemKind.UnknownSetting, line, key);
        if (Numbers.TryGetValue(key, out var number))
        {
            if (reader.TokenType != JsonTokenType.Number || !reader.TryGetDouble(out var value))
                return new(ThemeProblemKind.WrongValue, line, key);
            if (!(value >= number.Min && value <= number.Max))
                return new(ThemeProblemKind.OutOfRange, line, key, FormattableString.Invariant($"{number.Min} - {number.Max}"));
            number.Set(design, value);
            return null;
        }
        if (Switches.TryGetValue(key, out var turn))
        {
            if (reader.TokenType is not (JsonTokenType.True or JsonTokenType.False)) return new(ThemeProblemKind.WrongValue, line, key);
            turn(design, reader.GetBoolean());
            return null;
        }
        if (reader.TokenType != JsonTokenType.String) return new(ThemeProblemKind.WrongValue, line, key);
        var text = reader.GetString()!.Trim();
        if (Choices.TryGetValue(key, out var choice))
        {
            if (!choice.Allowed.Contains(text)) return new(ThemeProblemKind.OutOfRange, line, key, string.Join(", ", choice.Allowed.Where(c => c.Length > 0)));
            choice.Set(design, text);
            return null;
        }
        if (Texts.TryGetValue(key, out var set))
        {
            if (key == "font" && !IsInstalledFont(text)) return new(ThemeProblemKind.FontMissing, line, key, text);
            // Yalnızca temanın kendi klasöründeki dosya: ağ adresi veya üst klasör olamaz.
            if ((key is "window.image" or "launch.image") && text.Length > 0 && !IsPlainName(text)) return new(ThemeProblemKind.WrongValue, line, key);
            set(design, text);
            return null;
        }
        if (!Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$")) return new(ThemeProblemKind.WrongValue, line, key);
        design.Colors[ColorBrushes[key["colors.".Length..]]] = (Color)ColorConverter.ConvertFromString(text);
        return null;
    }

    private static bool IsInstalledFont(string name) =>
        Fonts.SystemFontFamilies.Any(f => f.Source.Equals(name, StringComparison.OrdinalIgnoreCase));

    // ---------- Uygulama ----------

    /// <summary>
    /// Tasarımı kaynaklara yazar. Renk teması önce uygulanmış olmalıdır; dosyadaki renkler onun üstüne gelir.
    /// Arka plan resmini, videoyu ve sahneyi WallpaperView gösterir.
    /// </summary>
    public static void Apply(ResourceDictionary resources, ThemeDesign design)
    {
        // Sarı ve beyaz gibi çok açık bir vurgu renginde düğme yazısı koyu olur. Tasarımın kendi rengi varsa yazıyı da o belirler.
        var bright = !design.Colors.ContainsKey("AccentBrush") && resources["AccentBrush"] is SolidColorBrush own && Contrast(own.Color, System.Windows.Media.Colors.White) < 1.9;
        resources["AccentTextBrush"] = Brush(bright ? Color.FromRgb(0x16, 0x17, 0x1D) : System.Windows.Media.Colors.White);
        foreach (var (key, color) in design.Colors) resources[key] = Brush(color);
        if (design.Colors.Count > 0)
        {
            // Dosyada ayrı adı olmayan ara tonlar verilen renklerden türetilir; yoksa eski renk temasından kalırlardı.
            Color card0 = ColorOf(resources, "CardBrush"), text = ColorOf(resources, "TextPrimary"), accent = ColorOf(resources, "AccentBrush");
            resources["RowHoverBrush"] = resources["TabHoverBrush"] = Brush(Mix(card0, text, 0.06));
            resources["TabSelectedBrush"] = Brush(Mix(card0, text, 0.1));
            resources["RowSelectedBrush"] = resources["TagBrush"] = Brush(Mix(card0, accent, 0.3));
            resources["RowAltBrush"] = Brush(Mix(card0, ColorOf(resources, "BgBrush"), 0.3));
        }

        resources["LogoImage"] = Logo.Image(design.LogoName, ColorOf(resources, "AccentBrush"));

        // Başlat düğmesinin ayrı rengi yoksa vurgu rengini kullanır.
        if (!design.Colors.ContainsKey("LaunchBrush")) resources["LaunchBrush"] = Brush(ColorOf(resources, "AccentBrush"));
        if (!design.Colors.ContainsKey("LaunchTextBrush")) resources["LaunchTextBrush"] = Brush(ColorOf(resources, "AccentTextBrush"));

        resources["WallpaperShade"] = Brush(ColorOf(resources, "BgBrush"), design.HasWallpaper ? design.ImageDim : 1);
        // Ayar sayfalarında yazı çoktur: orada arka plan daha da koyulaşır, ana sayfada açıkta kalır.
        resources["WallpaperPageShade"] = Brush(ColorOf(resources, "BgBrush"), design.HasWallpaper ? 0.55 : 0);
        resources["NavBrush"] = design.HasWallpaper ? Brush(ColorOf(resources, "BgBrush"), 0.35) : Brush(ColorOf(resources, "BgBrush"));

        // Kendi başına duran pencereler (bildirim, tepsi menüsü) saydam kartta okunmaz olmasın diye opak renk ayrı tutulur.
        var card = ColorOf(resources, "CardBrush");
        resources["CardSolidBrush"] = Brush(card);
        foreach (var (key, color) in StateColors) resources[key] = Brush(Readable(color, card));
        resources["CardBrush"] = Brush(card, design.CardOpacity);
        resources["PanelBrush"] = Brush(ColorOf(resources, "SubCardBrush"), design.CardOpacity);

        resources["UiFont"] = new FontFamily(design.Font);
        resources["CardRadius"] = new CornerRadius(design.CardRadius);
        resources["InnerRadius"] = new CornerRadius(Math.Round(design.CardRadius * 0.7));
        resources["CardBorder"] = new Thickness(design.CardBorder);
        resources["ButtonRadius"] = new CornerRadius(design.ButtonRadius);
        resources["ButtonBorder"] = new Thickness(design.ButtonBorder);
        resources["TabRadius"] = new CornerRadius(Math.Min(design.ButtonRadius, 12), Math.Min(design.ButtonRadius, 12), 0, 0);
        resources["InputRadius"] = new CornerRadius(design.InputRadius);
        resources["InputBorder"] = new Thickness(design.InputBorder);
        resources["CheckRadius"] = new CornerRadius(Math.Min(Math.Round(design.InputRadius * 0.7), 6)); // tam yuvarlak kutu seçenek düğmesine benzer

        Thickness Space(double x, double y) => new(Math.Round(x * design.Spacing), Math.Round(y * design.Spacing),
            Math.Round(x * design.Spacing), Math.Round(y * design.Spacing));
        resources["CardPadding"] = Space(16, 12);
        resources["CardPaddingLarge"] = Space(18, 16);
        resources["ButtonPadding"] = Space(18, 10);
        resources["TilePadding"] = Space(16, 12);
        resources["NavPadding"] = new Thickness(11, 5, 11, 5); // on iki sayfa en küçük pencereye de sığsın
    }

    /// <summary>Dosyadaki renk adının uygulama fırçası, ör. "card" → "CardBrush".</summary>
    internal static string BrushFor(string color) => ColorBrushes[color];

    /// <summary>Düzenleyicide tek renk seçilir; ona bağlı ara tonlar da birlikte değişir ki eski renkten iz kalmasın.</summary>
    internal static IReadOnlyList<(string Name, Color Color)> WithRelatedColors(string name, Color color, Func<string, Color> current) => name switch
    {
        "accent" => [(name, color), ("accentText", TextOn(color))],
        "launch" => [(name, color), ("launchText", TextOn(color))],
        "background" => [(name, color), ("input", Mix(color, System.Windows.Media.Colors.Black, 0.2))],
        "card" => [(name, color), ("panel", Mix(color, current("text"), 0.03)), ("border", Mix(color, current("text"), 0.12))],
        "button" => [(name, color), ("buttonHover", Mix(color, current("text"), 0.08)), ("buttonBorder", Mix(color, current("text"), 0.18))],
        "text" => [(name, color), ("textMuted", Mix(color, current("card"), 0.35))],
        _ => [(name, color)],
    };

    private static Color TextOn(Color back) =>
        Contrast(back, System.Windows.Media.Colors.White) >= 3 ? System.Windows.Media.Colors.White : Color.FromRgb(0x14, 0x15, 0x1A);

    /// <summary>WCAG karşıtlık oranı (1-21); normal yazı için 4,5 ve üstü rahat okunur.</summary>
    /// <summary>Kullanıcının seçtiği çok koyu vurgu rengi, kartın üstünde seçilebilecek kadar açılır.</summary>
    internal static Color VisibleAccent(Color accent, Color card)
    {
        for (var part = 0.0; part < 1; part += 0.05)
            if (Mix(accent, System.Windows.Media.Colors.White, part) is var color && Contrast(color, card) >= 2.6) return color;
        return System.Windows.Media.Colors.White;
    }

    internal static double Contrast(Color a, Color b)
    {
        static double Light(Color c)
        {
            static double Channel(byte v) => v / 255.0 is var x && x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }
        var (x, y) = (Light(a), Light(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Durum renkleri koyu karta göre seçildi; açık renkli tasarımda okunana kadar koyulaşır.</summary>
    private static readonly (string Key, Color Color)[] StateColors =
    [
        ("GoodBrush", Color.FromRgb(0x4A, 0xDE, 0x80)), ("WarnBrush", Color.FromRgb(0xFB, 0xBF, 0x24)), ("BadBrush", Color.FromRgb(0xF8, 0x71, 0x71)),
    ];

    internal static Color Readable(Color color, Color back)
    {
        var target = Contrast(back, System.Windows.Media.Colors.White) > Contrast(back, System.Windows.Media.Colors.Black)
            ? System.Windows.Media.Colors.White : System.Windows.Media.Colors.Black;
        for (var part = 0.0; part < 1; part += 0.05)
            if (Mix(color, target, part) is var mixed && Contrast(mixed, back) >= 4.5) return mixed;
        return target;
    }

    internal static Color Mix(Color a, Color b, double part) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));

    private static Color ColorOf(ResourceDictionary resources, string key) => ((SolidColorBrush)resources[key]).Color;

    private static SolidColorBrush Brush(Color color, double opacity = 1)
    {
        var brush = new SolidColorBrush(color) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }
}
