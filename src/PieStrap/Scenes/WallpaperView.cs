using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PieStrap.Services;
using W = System.Windows.Controls;

namespace PieStrap.Scenes;

/// <summary>Pencerenin arka planı: çizilen sahne, resim, GIF veya sessiz ve sürekli dönen video.</summary>
internal sealed class WallpaperView : W.Grid
{
    private const double FrameSeconds = 1 / 30.0;
    private static readonly string[] VideoTypes = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm" };
    /// <summary>Dosya seçme penceresinde gösterilen türler.</summary>
    internal const string FileTypes = "*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm";

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(FrameSeconds) };
    private string? _shown;
    private SceneView? _scene;
    private GifPlayer? _gif;
    private W.MediaElement? _video;
    private bool _playing;
    private ThemeProblem? _videoProblem;

    /// <summary>Video açılamazsa çağrılır; bu, oynatma başladıktan sonra anlaşılır.</summary>
    public event Action<ThemeProblem>? VideoFailed;

    /// <summary>Çizilen sahne bir kare ilerledi.</summary>
    public event Action<double>? SceneAdvanced;

    public bool HasScene => _scene is not null;
    /// <summary>Gösterilen resim veya GIF; videoda ve sahnede null.</summary>
    public ImageSource? StillImage => Children.Count > 0 ? (Children[0] as W.Image)?.Source : null;
    public bool Animated => _scene is not null || _gif is not null || _video is not null;

    public WallpaperView()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        _timer.Tick += (_, _) => { _scene?.Advance(FrameSeconds); SceneAdvanced?.Invoke(FrameSeconds); };
    }

    /// <summary>Kapalıyken son görüntü durur; işlemci ve ekran kartı kullanılmaz.</summary>
    public bool Playing
    {
        get => _playing;
        set
        {
            _playing = value;
            _timer.IsEnabled = value && _scene is not null;
            if (value) { _gif?.Play(); _video?.Play(); }
            else { _gif?.Pause(); _video?.Pause(); }
        }
    }

    public ThemeProblem? Show(ThemeDesign design, string? folder)
    {
        var path = folder is not null && design.Image.Length > 0 ? Path.Combine(folder, design.Image) : null;
        var file = path is null ? null : new FileInfo(path);
        var source = file is not null ? $"{path}|{(file.Exists ? file.LastWriteTimeUtc.Ticks : 0)}" : design.Scene;
        var problem = source == _shown ? _videoProblem : null; // yenilemede video uyarısı kaybolmasın
        if (source != _shown) // yalnızca renk veya karartma değiştiyse video baştan başlamaz
        {
            Clear();
            _shown = source;
            try
            {
                if (path is not null) Children.Add(Open(path));
                else if (design.Scene.Length > 0) Children.Add(_scene = new SceneView(design.Scene));
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException
                                           or FormatException or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException)
            {
                AppLog.Write("Tema arka planı açılamadı.", ex);
                problem = new ThemeProblem(ThemeProblemKind.ImageMissing, Setting: "window.image", Detail: design.Image);
                _shown = null; // dosya düzeltilince yeniden denensin
            }
        }
        // Bulanıklık kenarları içeri çeker; taşan pay bunu gizler.
        Margin = new Thickness(design.ImageBlur > 0 ? -design.ImageBlur : 0);
        Effect = design.ImageBlur > 0 ? new BlurEffect { Radius = design.ImageBlur, RenderingBias = RenderingBias.Performance } : null;
        Playing = _playing;
        return problem;
    }

    private UIElement Open(string path)
    {
        var type = Path.GetExtension(path).ToLowerInvariant();
        if (VideoTypes.Contains(type))
        {
            var video = new W.MediaElement
            {
                LoadedBehavior = W.MediaState.Manual, UnloadedBehavior = W.MediaState.Manual, IsMuted = true, ScrubbingEnabled = true,
                Stretch = Stretch.UniformToFill, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Source = new Uri(path),
            };
            video.MediaEnded += (_, _) => { video.Position = TimeSpan.Zero; if (_playing) video.Play(); };
            video.MediaFailed += (_, e) =>
            {
                AppLog.Write("Tema videosu oynatılamadı.", e.ErrorException);
                if (_video != video) return; // bu arada başka arka plan seçildi
                _videoProblem = new ThemeProblem(ThemeProblemKind.VideoFailed, Setting: "window.image", Detail: Path.GetFileName(path));
                VideoFailed?.Invoke(_videoProblem);
            };
            _video = video;
            video.Play(); // duraklatılmış olsa da ilk kare açılsın
            return video;
        }
        if (type == ".gif" && (_gif = GifPlayer.Open(path)) is not null) return Picture(_gif.Image);
        return Picture(LoadPicture(path));
    }

    private static W.Image Picture(ImageSource source)
    {
        var image = new W.Image { Source = source, Stretch = Stretch.UniformToFill, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, source is WriteableBitmap ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality);
        return image;
    }

    internal static BitmapSource LoadPicture(string path, int width = 1920)
    {
        using var stream = File.OpenRead(path);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad; // dosya kilitli kalmasın
        image.DecodePixelWidth = width; // büyük fotoğraf belleği şişirmesin
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    internal static bool IsVideo(string path) => VideoTypes.Contains(Path.GetExtension(path).ToLowerInvariant());

    public void Clear()
    {
        _gif?.Dispose();
        _video?.Close();
        (_gif, _video, _scene, _shown, _videoProblem) = (null, null, null, null, null);
        _timer.Stop();
        Children.Clear();
    }
}
