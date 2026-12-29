namespace PieStrap.Services;

/// <summary>New Year sahnesi büyük gösteriyi buradan sorar: uygulamada gece yarısı, kurulumda kutlama anlarında.</summary>
internal static class NewYear
{
    public static bool Celebrating { get; set; }
    public static DateTime Now() => DateTime.Now;
    public static bool IsShowTime(DateTime _) => Celebrating;
}
