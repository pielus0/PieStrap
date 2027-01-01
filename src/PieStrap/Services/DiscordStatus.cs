using System.Text.RegularExpressions;
using PieStrap.Models;

namespace PieStrap.Services;

/// <summary>Oyun sırasında bilinenler; bilinmeyen ya da izin verilmeyen bilgi null kalır.</summary>
internal sealed record DiscordFacts(string? Game = null, string? PlaceId = null, string? Region = null, string? Fps = null, string? Ping = null,
    string? Profile = null, string? Music = null, string? ImageUrl = null, DateTime? StartedUtc = null);

public sealed record DiscordButton(string Label, string Url);

/// <summary>Discord profilinde görünecek kart. ImageUrl yoksa PieStrap logosu gösterilir.</summary>
public sealed record DiscordCard(string Details, string? State = null, string LargeText = "PieStrap", string? ImageUrl = null,
    DateTime? StartedUtc = null, IReadOnlyList<DiscordButton>? Buttons = null, bool GameInMemberList = false);

/// <summary>Kartı ayarlardan ve bilinenlerden oluşturur. Önizleme ile Discord'a gönderilen aynı koddan çıkar.</summary>
internal static partial class DiscordStatus
{
    public const int MaxLine = 128;
    public const string DownloadUrl = "https://piestrap.pages.dev";
    /// <summary>Kendi metninde kullanılabilen parçalar; iki dildeki adları da her zaman geçerlidir.</summary>
    public static readonly (string Tr, string En)[] Tokens =
        [("oyun", "game"), ("bölge", "region"), ("fps", "fps"), ("ping", "ping"), ("profil", "profile"), ("müzik", "music")];

    [GeneratedRegex(@"\{(\p{L}+)\}")]
    private static partial Regex Token();

    public static DiscordCard Build(AppSettings settings, DiscordFacts facts)
    {
        var game = ShowsGame(settings) ? facts.Game : null;
        var (details, state, hover) = settings.DiscordCustomText
            ? (Fill(settings.DiscordLine1, facts), Fill(settings.DiscordLine2, facts), "PieStrap")
            : Automatic(settings, facts, game);
        var buttons = new List<DiscordButton>();
        if (settings.DiscordGameButton && game is not null && DesktopShortcutService.IsValidPlaceId(facts.PlaceId))
            buttons.Add(new("Game page", $"https://www.roblox.com/games/{GamePlaces.Root(facts.PlaceId!)}"));
        buttons.AddRange(AlwaysShown(settings));
        return new DiscordCard(Line(details) ?? "Roblox", Line(state), Line(hover) ?? "PieStrap",
            settings.DiscordShowIcon && game is not null ? facts.ImageUrl : null,
            settings.DiscordShowElapsed ? facts.StartedUtc : null, buttons, game is not null);
    }

    /// <summary>Oyuna bağlı olmayan butonlar; Roblox kapalıyken ve indirilirken de görünür.</summary>
    private static IEnumerable<DiscordButton> AlwaysShown(AppSettings settings) =>
        settings.DiscordDownloadButton ? [new("Get PieStrap", DownloadUrl)] : [];

    /// <summary>Oyun dışındaki kart.</summary>
    public static DiscordCard OutsideGame(AppSettings settings, string details, string state, DateTime? startedUtc = null) =>
        new(details, state, StartedUtc: startedUtc, Buttons: AlwaysShown(settings).ToList());

    // Discord metinleri her dilde İngilizce; kendi metnini yazan kendi dilini kullanır.
    private static (string? Details, string? State, string? Hover) Automatic(AppSettings settings, DiscordFacts facts, string? game)
    {
        var details = Join(game ?? "Roblox", settings.DiscordShowServerRegion ? facts.Region : null);
        var extra = Join(settings.DiscordShowProfile && facts.Profile is not null ? $"Profile: {facts.Profile}" : null,
            settings.DiscordShowPerf ? facts.Fps : null, settings.DiscordShowPerf ? facts.Ping : null);
        var music = settings.DiscordShowSpotify && facts.Music is not null ? $"♫ {facts.Music}" : null;
        return (details, music ?? extra ?? (game is null ? "In a game" : "Playing Roblox"), Join("PieStrap", extra));
    }

    private static string? Join(params string?[] parts)
    {
        var known = parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return known.Count == 0 ? null : string.Join(" · ", known);
    }

    /// <summary>Parçaları doldurur. Bilgisi olmayan parçanın bulunduğu bölüm yazılmaz; bölümler "·" ya da "|" ile ayrılır.</summary>
    public static string? Fill(string? template, DiscordFacts facts)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var parts = template.Split('·', '|').Select(part =>
        {
            var missing = false;
            var text = Token().Replace(part, match =>
            {
                if (Name(match.Groups[1].Value) is not { } token) return match.Value; // tanınmayan parça olduğu gibi kalır
                var value = token switch
                {
                    "game" => facts.Game, "region" => facts.Region, "fps" => facts.Fps, "ping" => facts.Ping,
                    "profile" => facts.Profile, _ => facts.Music,
                };
                missing |= string.IsNullOrWhiteSpace(value);
                return value ?? "";
            });
            return missing ? null : text.Trim();
        });
        return Join(parts.ToArray());
    }

    private static string? Name(string token)
    {
        foreach (var (tr, en) in Tokens)
            if (token.Equals(tr, StringComparison.OrdinalIgnoreCase) || token.Equals(en, StringComparison.OrdinalIgnoreCase)) return en;
        return null;
    }

    private static bool Written(AppSettings settings, string token) =>
        Token().Matches($"{settings.DiscordLine1} {settings.DiscordLine2}").Any(m => Name(m.Groups[1].Value) == token);

    /// <summary>Oyun adını göstermeyen birinin oyunu resimden ya da butondan da anlaşılmamalı.</summary>
    public static bool ShowsGame(AppSettings settings) => settings.DiscordCustomText ? Written(settings, "game") : settings.DiscordShowGameName;
    public static bool ShowsRegion(AppSettings settings) => settings.DiscordCustomText ? Written(settings, "region") : settings.DiscordShowServerRegion;
    public static bool ShowsMusic(AppSettings settings) => settings.DiscordCustomText ? Written(settings, "music") : settings.DiscordShowSpotify;
    public static bool ShowsPerf(AppSettings settings) =>
        settings.DiscordCustomText ? Written(settings, "fps") || Written(settings, "ping") : settings.DiscordShowPerf;

    public static bool IsHidden(AppSettings settings, string? placeId) => settings.DiscordHiddenPlaceIds.Exists(p => GamePlaces.SameGame(p, placeId));

    public static void SetHidden(AppSettings settings, string placeId, bool hidden)
    {
        settings.DiscordHiddenPlaceIds.RemoveAll(p => GamePlaces.SameGame(p, placeId));
        if (hidden) settings.DiscordHiddenPlaceIds.Add(placeId);
    }

    /// <summary>Discord 2 ile 128 karakter arasını kabul eder.</summary>
    internal static string? Line(string? text)
    {
        text = text?.Trim();
        if (text is null || text.Length < 2) return null;
        if (text.Length <= MaxLine) return text;
        var end = MaxLine - 1;
        if (char.IsHighSurrogate(text[end - 1])) end--; // emoji ortadan bölünmesin
        return text[..end].TrimEnd() + "…";
    }
}
