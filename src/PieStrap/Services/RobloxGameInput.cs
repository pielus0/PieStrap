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

        // Adres çubuğundan kopyalanan bağlantıda https:// olmayabilir.
        if (value.StartsWith("roblox.com/", StringComparison.OrdinalIgnoreCase) || value.StartsWith("www.roblox.com/", StringComparison.OrdinalIgnoreCase))
            value = "https://" + value;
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
