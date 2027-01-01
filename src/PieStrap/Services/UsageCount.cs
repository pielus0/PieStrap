using System.Globalization;
using PieStrap.Models;

namespace PieStrap.Services;

/// <summary>
/// İzin verildiyse günde bir kez "açıldı" der; sunucu yalnızca günlük ve aylık toplamı artırır (bkz. server/usage-count).
/// Kimlik gönderilmez: aynı kişinin bir kez sayılmasını buradaki tarih sağlar.
/// </summary>
internal static class UsageCount
{
    /// <summary>Boş bırakılırsa özellik kapanır: soru sorulmaz ve istek gitmez.</summary>
    public const string Server = "https://piestrap-usage.usage-count.workers.dev";

    public static bool ShouldAsk(AppSettings settings, string server = Server) => server.Length > 0 && settings.ShareUsage is null;

    /// <summary>Soru cevaplanmış mı; cevap Ayarlar'dan değiştirilebilir.</summary>
    public static bool CanChange(AppSettings settings, string server = Server) => server.Length > 0 && settings.ShareUsage is not null;

    /// <summary>Sayılması gerekiyorsa gönderir. Sayıldıysa true döner ve ayarların kaydedilmesi gerekir.</summary>
    public static async Task<bool> SendAsync(AppSettings settings, HttpClient http, DateTime utcNow, string server = Server, CancellationToken ct = default)
    {
        var today = utcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (server.Length == 0 || settings.ShareUsage != true || settings.LastCountedDay == today) return false;
        var newMonth = settings.LastCountedDay is not { Length: 10 } last || last[..7] != today[..7];
        using var response = await http.PostAsync($"{server}/open{(newMonth ? "?month=1" : "")}", null, ct);
        response.EnsureSuccessStatusCode();
        settings.LastCountedDay = today;
        return true;
    }
}
