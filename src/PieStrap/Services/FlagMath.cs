namespace PieStrap.Services;

/// <summary>"Model ayrıntısı" kaydırıcısının (varsayılanın yüzdesi) bayrak değerlerine dönüşümü; arayüzden bağımsız.</summary>
internal static class FlagMath
{
    public const double MinPercent = 25;
    public const double MaxPercent = 400;
    public const double Step = 5;

    public static long ScaleLod(long defaultValue, double percent) =>
        (long)Math.Round(defaultValue * Math.Clamp(percent, MinPercent, MaxPercent) / 100.0);

    public static double PercentFromLod(long value, long defaultValue)
    {
        if (defaultValue <= 0) return 100;
        return Math.Clamp(Math.Round(value * 100.0 / defaultValue / Step) * Step, MinPercent, MaxPercent);
    }
}
