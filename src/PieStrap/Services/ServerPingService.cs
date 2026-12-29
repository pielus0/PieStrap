using PieStrap.Models;

namespace PieStrap.Services;

public sealed record CountryPing(string Country, double Ms, bool Unstable, int Servers, bool IsBest, bool IsLive);

/// <summary>Girilen sunucularda ölçülen pingleri ülkelere göre karşılaştırır. Ping oyuna bağlı değildir; tüm oyunlar sayılır.</summary>
public static class ServerPingService
{
    /// <summary>Örnekler 5 saniyede bir alınır: en az bir dakikalık ölçüm.</summary>
    public const int MinimumSamples = 12;
    private const int MaxRecords = 200;
    /// <summary>Yol üzerinden ölçümün payı; bundan küçük fark kazanan sayılmaz.</summary>
    private const double CountryLeadMs = 10;
    private const double RegionLeadMs = 20;
    private const double UnstableMs = 25;

    public static readonly IReadOnlyDictionary<string, HashSet<string>> RegionCountries = new Dictionary<string, HashSet<string>>
    {
        ["europe"] = "AL AT BA BE BG BY CH CY CZ DE DK EE ES FI FR GB GR HR HU IE IS IT LT LU LV MD ME MK MT NL NO PL PT RO RS RU SE SI SK TR UA".Split(' ').ToHashSet(),
        ["asia"] = "AE AM AZ BD BH CN GE HK ID IL IN IQ IR JO JP KG KH KR KW KZ LA LB LK MM MN MO MY NP OM PH PK QA SA SG TH TJ TM TW UZ VN".Split(' ').ToHashSet(),
        ["america"] = "AR BO BR CA CL CO CR CU DO EC GT HN JM MX NI PA PE PR PY SV TT US UY VE".Split(' ').ToHashSet(),
    };

    public static string? RegionOf(string? country) =>
        country is null ? null : RegionCountries.FirstOrDefault(r => r.Value.Contains(country)).Key;

    /// <summary>Bir sunucudaki örnekleri tek kayda indirir; ölçüm yetersizse veya ülke bilinmiyorsa null.</summary>
    public static ServerPingRecord? Summarize(IReadOnlyCollection<int> samples, string? country, DateTime nowUtc)
    {
        if (samples.Count < MinimumSamples || country is null) return null;
        var sorted = samples.Order().ToList();
        var median = sorted[sorted.Count / 2];
        return new ServerPingRecord
        {
            Country = country, Ms = median, SpreadMs = sorted[(int)(sorted.Count * 0.75)] - median, MeasuredUtc = nowUtc,
        };
    }

    public static void Add(AppSettings settings, ServerPingRecord? record)
    {
        if (record is null) return;
        settings.ServerPings ??= new();
        settings.ServerPings.Add(record);
        if (settings.ServerPings.Count > MaxRecords)
            settings.ServerPings.RemoveRange(0, settings.ServerPings.Count - MaxRecords);
    }

    public static IReadOnlyList<CountryPing> Compare(AppSettings settings, ServerPingRecord? live = null)
    {
        var results = (settings.ServerPings ?? new()).Concat(live is null ? [] : [live])
            .Where(r => r.Country is { Length: 2 } && r.Ms >= 0)
            .GroupBy(r => r.Country, StringComparer.Ordinal)
            .Select(g => new CountryPing(g.Key, Median(g.Select(r => r.Ms)), Median(g.Select(r => r.SpreadMs)) >= UnstableMs,
                g.Count(), false, g.Key == live?.Country))
            .OrderBy(r => r.Ms).ThenByDescending(r => r.Servers).ToList();
        if (results.Count > 1 && results[1].Ms - results[0].Ms >= CountryLeadMs) results[0] = results[0] with { IsBest = true };
        return results;
    }

    /// <summary>En az iki bölge ölçüldüyse ve biri açıkça daha yakınsa onu önerir.</summary>
    public static string? SuggestRegion(IReadOnlyList<CountryPing> results)
    {
        var regions = results.Where(r => RegionOf(r.Country) is not null)
            .GroupBy(r => RegionOf(r.Country)!).Select(g => (Region: g.Key, Ms: g.Min(r => r.Ms))).OrderBy(r => r.Ms).ToList();
        return regions.Count > 1 && regions[1].Ms - regions[0].Ms >= RegionLeadMs ? regions[0].Region : null;
    }

    /// <summary>Bu sunucu, kullanıcının alıştığı pingin çok üstündeyse alışılmış değeri döndürür.</summary>
    public static int? FindUsualPingIfBad(AppSettings settings, IReadOnlyCollection<int> samples)
    {
        var known = settings.ServerPings ?? new();
        if (known.Count < 3 || samples.Count < MinimumSamples) return null;
        var usual = Median(known.Select(r => r.Ms));
        var current = Median(samples);
        return current >= usual * 1.5 && current >= usual + 40 ? (int)Math.Round(usual) : null;
    }

    /// <summary>Kullanıcının bu ülkedeki alışılmış pingi. Ölçümler birbirini tutmuyorsa (büyük ülkelerde şehirler çok uzaktır) null.</summary>
    public static double? Typical(AppSettings settings, string country)
    {
        var known = (settings.ServerPings ?? new()).Where(r => r.Country == country).Select(r => r.Ms).ToList();
        return known.Count > 0 && known.Max() - known.Min() <= 40 ? Median(known) : null;
    }

    private static double Median(IEnumerable<int> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2.0;
    }
}
