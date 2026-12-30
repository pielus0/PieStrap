using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace PieStrap.Services;

public sealed record AppUpdate(
    string Version,
    Uri ReleaseUri,
    Uri? SetupAssetUri = null,
    Uri? ChecksumsAssetUri = null,
    Uri? PortableAssetUri = null)
{
    public bool CanSelfUpdate => SetupAssetUri is not null && ChecksumsAssetUri is not null;
}

/// <summary>Checks PieStrap's latest stable GitHub release and downloads SHA-256 verified installers.</summary>
public sealed class AppUpdateService(HttpClient http)
{
    private static readonly Uri LatestReleaseApi = new("https://api.github.com/repos/pielus0/PieStrap/releases/latest");
    public const string SetupFileName = "PieStrap-Setup.exe";
    public const string PortableFileName = "PieStrap.exe";
    public const string ChecksumsFileName = "SHA256SUMS.txt";

    private sealed record GitHubAsset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("browser_download_url")] string? BrowserDownloadUrl);

    private sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("html_url")] string? HtmlUrl,
        [property: JsonPropertyName("assets")] List<GitHubAsset>? Assets);

    public async Task<AppUpdate?> GetAvailableUpdateAsync(string installedVersion, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken: cancellationToken);
        if (string.IsNullOrWhiteSpace(release?.TagName) ||
            !Uri.TryCreate(release.HtmlUrl, UriKind.Absolute, out var releaseUri) ||
            !IsPieStrapReleaseUri(releaseUri) ||
            !VersionCompare.IsNewer(release.TagName, installedVersion))
            return null;

        var setupUri = FindTrustedAssetUri(release.Assets, SetupFileName);
        var checksumsUri = FindTrustedAssetUri(release.Assets, ChecksumsFileName);

        return new AppUpdate(release.TagName.Trim(), releaseUri, setupUri, checksumsUri, FindTrustedAssetUri(release.Assets, PortableFileName));
    }

    /// <param name="portable">Kurulum yerine tek dosyalık PieStrap.exe'yi indirir.</param>
    public async Task<string> DownloadVerifiedAsync(
        AppUpdate update,
        string destinationDir,
        bool portable = false,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var (fileName, label, assetUri) = portable
            ? (PortableFileName, "Portable", update.PortableAssetUri)
            : (SetupFileName, "Setup", update.SetupAssetUri);
        if (assetUri is null || update.ChecksumsAssetUri is null)
            throw new InvalidOperationException($"Release does not include both {fileName} and {ChecksumsFileName}.");
        if (!IsPieStrapAssetUri(assetUri) || !IsPieStrapAssetUri(update.ChecksumsAssetUri))
            throw new InvalidOperationException("Untrusted update download URL.");

        Directory.CreateDirectory(destinationDir);
        var checksumsText = await http.GetStringAsync(update.ChecksumsAssetUri, cancellationToken);
        var expectedHash = ParseSha256ForFile(checksumsText, fileName)
            ?? throw new InvalidDataException($"SHA-256 entry for {fileName} was not found in {ChecksumsFileName}.");

        var safeVersion = string.Concat(update.Version.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'));
        if (string.IsNullOrWhiteSpace(safeVersion)) safeVersion = "latest";

        var finalPath = Path.Combine(destinationDir, $"PieStrap-{label}-{safeVersion}.exe");
        var partPath = finalPath + ".part";
        try
        {
            using (var response = await http.GetAsync(assetUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                var totalBytes = response.Content.Headers.ContentLength;

                await using var netStream = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

                var buffer = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await netStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    sha.AppendData(buffer, 0, read);
                    totalRead += read;
                    if (totalBytes is > 0)
                        progress?.Report(Math.Clamp((double)totalRead / totalBytes.Value * 100.0, 0, 100));
                }

                var actualHash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"SHA-256 mismatch for {fileName}. Expected {expectedHash}, got {actualHash}.");
            }

            File.Move(partPath, finalPath, overwrite: true);
            progress?.Report(100);
            return finalPath;
        }
        catch
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); }
            catch (Exception ex) { AppLog.Write("Yarım kalan güncelleme dosyası silinemedi.", ex); }
            throw;
        }
    }

    public static string? ParseSha256ForFile(string checksumsText, string fileName)
    {
        if (string.IsNullOrWhiteSpace(checksumsText) || string.IsNullOrWhiteSpace(fileName))
            return null;

        foreach (var rawLine in checksumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length < 66) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;

            var hash = parts[0].Trim();
            var target = parts[^1].Trim().TrimStart('*');
            if (hash.Length == 64 && hash.All(Uri.IsHexDigit) &&
                string.Equals(Path.GetFileName(target), fileName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToLowerInvariant();
            }
        }
        return null;
    }

    private static Uri? FindTrustedAssetUri(IEnumerable<GitHubAsset>? assets, string fileName)
    {
        if (assets is null) return null;
        foreach (var asset in assets)
        {
            if (string.Equals(asset.Name, fileName, StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(asset.BrowserDownloadUrl, UriKind.Absolute, out var uri) &&
                IsPieStrapAssetUri(uri))
            {
                return uri;
            }
        }
        return null;
    }

    private static bool IsPieStrapReleaseUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.StartsWith("/pielus0/PieStrap/releases/tag/", StringComparison.OrdinalIgnoreCase);

    private static bool IsPieStrapAssetUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
         uri.AbsolutePath.StartsWith("/pielus0/PieStrap/releases/download/", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));
}
