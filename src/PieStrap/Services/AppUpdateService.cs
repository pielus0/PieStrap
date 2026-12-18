using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace PieStrap.Services;

public sealed record AppUpdate(string Version, Uri ReleaseUri);

/// <summary>Checks PieStrap's latest stable GitHub release and returns its release page when newer.</summary>
public sealed class AppUpdateService(HttpClient http)
{
    private static readonly Uri LatestReleaseApi = new("https://api.github.com/repos/pielus0/PieStrap/releases/latest");

    private sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("html_url")] string? HtmlUrl);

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

        return new AppUpdate(release.TagName.Trim(), releaseUri);
    }

    private static bool IsPieStrapReleaseUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.StartsWith("/pielus0/PieStrap/releases/tag/", StringComparison.OrdinalIgnoreCase);
}
