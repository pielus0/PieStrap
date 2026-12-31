using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

namespace PieStrap.Setup;

/// <summary>Kurulum dosyası eskiyse, daha hiçbir şey kurulmadan yenisini önerir. İnternet yoksa kurulum olduğu gibi sürer.</summary>
public partial class MainWindow
{
    private const string LatestRelease = "https://api.github.com/repos/pielus0/PieStrap/releases/latest";
    private const string Downloads = "https://github.com/pielus0/PieStrap/releases/download/";
    private const string SetupName = "PieStrap-Setup.exe", ChecksumsName = "SHA256SUMS.txt";

    private enum NewerCheck { Off, Checking, Newest, Failed, Found }

    private static readonly Version Own = Assembly.GetExecutingAssembly().GetName().Version;
    private readonly CancellationTokenSource _closing = new();
    private NewerCheck _check;
    private (Version Version, string Setup, string Checksums) _newer;
    private bool _downloading;

    private static string OwnFolder => Path.Combine(Path.GetTempPath(), "PieStrapSetup");

    private void InitNewerSetup()
    {
        Closed += (_, _) => _closing.Cancel();
        if (_updating is not null) return; // uygulama zaten en yenisini indirdi
        ContentRendered += async (_, _) => await CheckNewerAsync();
    }

    private static HttpClient Http()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) }; // yavaş bağlantıda indirme yarıda kesilmesin
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PieStrap-Setup/" + Own.ToString(3));
        return http;
    }

    private async Task CheckNewerAsync()
    {
        _check = NewerCheck.Checking;
        ShowNewer();
        try
        {
            using var http = Http();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
            limit.CancelAfter(TimeSpan.FromSeconds(10));
            using var response = await http.GetAsync(LatestRelease, limit.Token);
            response.EnsureSuccessStatusCode();
            var release = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(await response.Content.ReadAsStringAsync());
            var latest = Version.Parse(((string)release["tag_name"]).TrimStart('v', 'V'));
            string? Asset(string name) => ((System.Collections.IEnumerable)release["assets"]).OfType<Dictionary<string, object>>()
                .Where(a => a["name"] as string == name).Select(a => a["browser_download_url"] as string)
                .FirstOrDefault(url => url is not null && url.StartsWith(Downloads, StringComparison.Ordinal));
            _check = latest > Own ? NewerCheck.Failed : NewerCheck.Newest;
            if (latest > Own && Asset(SetupName) is { } setup && Asset(ChecksumsName) is { } checksums)
                (_newer, _check) = ((latest, setup, checksums), NewerCheck.Found);
        }
        catch (Exception) { _check = NewerCheck.Failed; } // çevrimdışı, GitHub sınırı ya da beklenmeyen yanıt
        ShowNewer();
    }

    /// <summary>Alt satırda başka bir mesaj yokken denetimin sonucu durur.</summary>
    private void ShowNewer()
    {
        var idle = _page < 2 && _check != NewerCheck.Off;
        NewerButton.Content = T("Get the new version", "Yeni sürümü indir");
        NewerButton.Visibility = idle && _check == NewerCheck.Found ? Visibility.Visible : Visibility.Collapsed;
        FooterStatusText.MaxWidth = NewerButton.Visibility == Visibility.Visible ? 400 : 560; // uzun bir hata düğmeyi dışarı itmesin
        if (_footerMessage) return;
        if (!idle) { FooterStatusText.Text = string.Empty; return; }
        FooterStatusText.Text = _check switch
        {
            NewerCheck.Checking => T("Checking for a newer version…", "Daha yeni sürüm var mı diye bakılıyor…"),
            NewerCheck.Newest => T($"PieStrap {Own.ToString(3)}, the newest version", $"PieStrap {Own.ToString(3)}, en yeni sürüm"),
            NewerCheck.Found => T($"PieStrap {_newer.Version} is out. This setup installs {Own.ToString(3)}.", $"PieStrap {_newer.Version} çıktı. Bu dosya {Own.ToString(3)} sürümünü kurar."),
            _ => T($"Couldn't check for a newer version. You can still install {Own.ToString(3)}.", $"Yeni sürüm var mı bakılamadı. {Own.ToString(3)} yine de kurulabilir."),
        };
        FooterStatusText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, _check == NewerCheck.Found ? "PrimaryText" : "MutedText");
    }

    private async void NewerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_transitioning || _downloading || _check != NewerCheck.Found) return;
        var from = _page;
        SetFooter(string.Empty);
        _downloading = true;
        ProgressTitle.Text = T($"Downloading PieStrap {_newer.Version}", $"PieStrap {_newer.Version} indiriliyor");
        await TransitionToPageAsync(2);
        InstallProgress.IsIndeterminate = false;
        InstallProgress.Value = 0;
        var file = Path.Combine(OwnFolder, $"PieStrap-Setup-{_newer.Version}.exe");
        try
        {
            await DownloadAsync(file);
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            FinishDownload();
        }
        catch (Exception) when (_closing.IsCancellationRequested)
        {
            TryDelete(file);
            FinishDownload();
        }
        catch (Exception ex)
        {
            TryDelete(file);
            _downloading = false;
            await TransitionToPageAsync(from);
            ApplyLanguage(); // ilerleme sayfasının başlığı kuruluma dönsün
            SetFooter(T($"The new version couldn't be downloaded: {ex.Message}", $"Yeni sürüm indirilemedi: {ex.Message}"), error: true);
        }
    }

    private void FinishDownload()
    {
        _downloading = false;
        _page = 3; // kurulum sürmüyor, pencere kapanabilir
        Close();
    }

    /// <summary>İndirirken kapatılırsa pencere hemen gider, program yarım dosyayı silip öyle biter.</summary>
    private bool StopDownload()
    {
        if (!_downloading) return false;
        Hide();
        _closing.Cancel();
        return true;
    }

    /// <summary>Dosya ancak yayındaki SHA-256 ile aynıysa kalır; değilse hiç çalıştırılmaz.</summary>
    private async Task DownloadAsync(string file)
    {
        Directory.CreateDirectory(OwnFolder);
        using var http = Http();
        using var sums = await http.GetAsync(_newer.Checksums, _closing.Token);
        sums.EnsureSuccessStatusCode();
        var expected = (await sums.Content.ReadAsStringAsync()).Split('\r', '\n').Select(l => l.Split(new[] { ' ', '*' }, StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(p => p.Length == 2 && p[0].Length == 64 && p[1] == SetupName)?[0] ?? throw new InvalidDataException(ChecksumsName);

        using var response = await http.GetAsync(_newer.Setup, HttpCompletionOption.ResponseHeadersRead, _closing.Token);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        using var sha = SHA256.Create();
        using (var input = await response.Content.ReadAsStreamAsync())
        using (_closing.Token.Register(input.Dispose)) // .NET Framework'te okuma iptali dinlemez
        using (var output = File.Create(file))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await ReadAsync(input, buffer)) > 0)
            {
                await output.WriteAsync(buffer, 0, read);
                sha.TransformBlock(buffer, 0, read, null, 0);
                done += read;
                if (total > 0) InstallProgress.Value = 100.0 * done / total;
            }
            sha.TransformFinalBlock(buffer, 0, 0);
        }
        if (!string.Equals(BitConverter.ToString(sha.Hash).Replace("-", ""), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(T("The downloaded file is damaged.", "İnen dosya bozuk."));
    }

    /// <summary>Bağlantı sessizce koparsa sonsuza kadar beklenmez.</summary>
    private async Task<int> ReadAsync(Stream input, byte[] buffer)
    {
        var read = input.ReadAsync(buffer, 0, buffer.Length);
        if (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(30), _closing.Token)) == read && !_closing.IsCancellationRequested) return await read;
        _ = read.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        _closing.Token.ThrowIfCancellationRequested();
        throw new TimeoutException(T("The connection stopped.", "Bağlantı durdu."));
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
