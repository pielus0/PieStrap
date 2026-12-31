using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PieStrap.Models;

namespace PieStrap.Services;

/// <param name="Names">Aynı ayarlara sahip profiller tek satırda toplanır.</param>
public sealed record ProfileFpsResult(
    IReadOnlyList<string> Names, bool IsCurrent, double? AverageFps, int Sessions, long MeasuredSeconds, bool IsBest,
    bool IsLive = false);

/// <summary>
/// Bir oyunda FastFlag profillerinin ölçülen FPS'ini karşılaştırır. Oturumlar profil adıyla değil, uygulanan
/// flag'lerin parmak iziyle eşleşir; profil düzenlenince eski ayarların ölçümleri yeni ayarlara sayılmaz.
/// </summary>
public static class ProfileFpsService
{
    /// <summary>FPS, canlı durum yoklamasıyla birlikte bu aralıkla örneklenir.</summary>
    public const int SampleSeconds = 5;
    public const int MinimumSeconds = 5 * 60;
    /// <summary>Bundan küçük fark ölçüm gürültüsü sayılır; kazanan gösterilmez.</summary>
    public const double MinimumLead = 1.05;

    public static string Signature(IDictionary<string, object> flags)
    {
        var service = new FastFlagService();
        var accepted = service.Filter(service.Normalize(flags), out _);
        var text = string.Join('\n', accepted.OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => f.Key + "=" + FastFlagService.FormatValue(f.Value)));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    /// <summary>Roblox'un okuduğu flag dosyasının parmak izi; dosya PieStrap'in değilse veya okunamazsa null.</summary>
    public static string? ReadAppliedSignature(string? robloxExe)
    {
        if (Path.GetDirectoryName(robloxExe) is not { Length: > 0 } dir) return null;
        var file = Path.Combine(dir, "ClientSettings", "ClientAppSettings.json");
        try
        {
            if (!File.Exists(file)) return Signature(new Dictionary<string, object>());
            if (!FastFlagService.IsManagedFile(file)) return null;
            var flags = JsonSerializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
            return flags is null ? null : Signature(flags);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Bu oyun için ayrıca seçilmiş profil, çalışan Roblox'a uygulanmamışsa adını döndürür. Roblox ana sayfasından
    /// girilen oyunlarda olur: PieStrap başlatırken hangi oyunun açılacağını bilemez.
    /// </summary>
    public static string? FindUnappliedProfile(AppSettings settings, string? placeId, string? appliedSignature)
    {
        if (!settings.ApplyFastFlagsOnLaunch || appliedSignature is null ||
            GamePlaces.Find(settings.GameFastFlagProfiles, placeId) is not { } profile ||
            !settings.FastFlagProfiles.ContainsKey(profile))
            return null;
        return Signature(new FastFlagService().BuildEffectiveFlags(settings, profile)) == appliedSignature ? null : profile;
    }

    public static IReadOnlyList<ProfileFpsResult> Compare(
        AppSettings settings, string placeId, GameSessionRecord? live = null)
    {
        var service = new FastFlagService();
        var current = service.ResolveProfileForGame(settings, placeId);
        var liveSignature = GamePlaces.SameGame(live?.PlaceId, placeId) ? live!.FlagSignature : null;
        var measured = (settings.GameSessions ?? new()).Concat(live is null ? [] : [live])
            .Where(s => GamePlaces.SameGame(s.PlaceId, placeId) && s.FlagSignature is not null && s.FpsSampleCount > 0 && s.FpsTotal > 0)
            .ToLookup(s => s.FlagSignature!, StringComparer.Ordinal);

        var results = settings.FastFlagProfiles.Keys
            .GroupBy(name => Signature(service.BuildEffectiveFlags(settings, name)), StringComparer.Ordinal)
            .Select(group =>
            {
                var sessions = measured[group.Key].ToList();
                var samples = sessions.Sum(s => (long)s.FpsSampleCount);
                var seconds = samples * SampleSeconds;
                return new ProfileFpsResult(
                    group.OrderByDescending(n => n == current).ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
                    group.Contains(current),
                    seconds >= MinimumSeconds ? sessions.Sum(s => s.FpsTotal) / (double)samples : null,
                    sessions.Count, seconds, false, group.Key == liveSignature);
            })
            .OrderByDescending(r => r.AverageFps ?? -1).ThenByDescending(r => r.MeasuredSeconds)
            .ThenBy(r => r.Names[0], StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (results.Count > 1 && results[1].AverageFps is double second && results[0].AverageFps >= second * MinimumLead)
            results[0] = results[0] with { IsBest = true };
        return results;
    }
}
