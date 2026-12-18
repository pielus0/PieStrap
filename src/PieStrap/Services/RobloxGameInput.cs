namespace PieStrap.Services;

public static class RobloxGameInput
{
    /// <summary>Accepts a numeric place id or a standard HTTPS roblox.com/games/{placeId} URL.</summary>
    public static bool TryParsePlaceId(string? input, out string placeId)
    {
        placeId = string.Empty;
        var value = input?.Trim();
        if (string.IsNullOrWhiteSpace(value)) return false;

        if (DesktopShortcutService.IsValidPlaceId(value))
        {
            placeId = value;
            return true;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host is not ("roblox.com" or "www.roblox.com"))
            return false;

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !string.Equals(segments[0], "games", StringComparison.OrdinalIgnoreCase) ||
            !DesktopShortcutService.IsValidPlaceId(segments[1]))
            return false;

        placeId = segments[1];
        return true;
    }
}
