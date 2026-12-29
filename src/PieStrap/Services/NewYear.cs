namespace PieStrap.Services;

/// <summary>31 Aralık'ta geri sayım, 1 Ocak'ta kutlama. Bilgisayarın saatine bakar; başka günlerde hiçbir şey göstermez.</summary>
internal static class NewYear
{
    /// <summary>Testler gece yarısını beklemesin diye değiştirilebilir.</summary>
    internal static Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>O gün gösterilecek metin; sıradan günlerde null.</summary>
    public static string? Message(DateTime now)
    {
        if (now is { Month: 1, Day: 1 }) return UiLocalization.FormatKey("NewYear_Happy", now.Year);
        if (now is not { Month: 12, Day: 31 }) return null;
        // Yukarı yuvarlanır: gece yarısından önce 00:00:00 görünmez.
        var left = TimeSpan.FromSeconds(Math.Ceiling((now.Date.AddDays(1) - now).TotalSeconds));
        return UiLocalization.FormatKey("NewYear_Countdown", $"{(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}");
    }

    /// <summary>Yeni yılın ilk on dakikası: New Year sahnesinde büyük gösteri.</summary>
    public static bool IsShowTime(DateTime now) => now is { Month: 1, Day: 1, Hour: 0, Minute: < 10 };
}
