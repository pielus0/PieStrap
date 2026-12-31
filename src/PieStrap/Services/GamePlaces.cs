using System.Collections.Concurrent;

namespace PieStrap.Services;

/// <summary>
/// Bir oyunun lobisi, maçları ve öteki bölümleri Roblox'ta ayrı place numarası taşır. Listeler ve oyuna özel ayarlar
/// bunları tek oyun saysın diye hepsi oyunun giriş bölümünün numarasıyla eşlenir. Bilinmeyen numara kendisi sayılır.
/// </summary>
internal static class GamePlaces
{
    private static readonly ConcurrentDictionary<string, string> Roots = new(StringComparer.Ordinal);

    public static void Learn(string place, string? root)
    {
        if (DesktopShortcutService.IsValidPlaceId(root)) Roots[place] = root!;
    }

    public static bool Knows(string place) => Roots.ContainsKey(place);

    public static string Root(string place) => Roots.GetValueOrDefault(place, place);

    public static bool SameGame(string? a, string? b) => a is not null && b is not null && Root(a) == Root(b);

    /// <summary>Oyuna özel ayar: önce tam bu bölümünki, yoksa aynı oyunun başka bölümününki.</summary>
    public static T? Find<T>(IReadOnlyDictionary<string, T>? values, string? place) where T : class
    {
        if (values is null || place is null) return null;
        return values.TryGetValue(place, out var own) ? own : values.FirstOrDefault(v => SameGame(v.Key, place)).Value;
    }

    /// <summary>Son oynananlarda aynı oyunun bölümleri birleşir; oyun favorilerdeyse favorideki numarayla durur.</summary>
    public static List<RecentPlace> Merge(IEnumerable<RecentPlace> recent, IReadOnlyCollection<string> favorites) =>
        recent.Select(p => p with { PlaceId = favorites.Contains(p.PlaceId) ? p.PlaceId : favorites.FirstOrDefault(f => SameGame(f, p.PlaceId)) ?? Root(p.PlaceId) }).ToList();
}
