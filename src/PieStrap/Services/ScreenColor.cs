using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PieStrap.Models;

namespace PieStrap.Services;

/// <summary>
/// Windows Büyüteç'in renk dönüşümüyle bütün ekranın parlaklığını, canlılığını ve sıcaklığını değiştirir.
/// Dönüşümü PieStrap kapanırken kendisi geri alır.
/// </summary>
internal static class ScreenColor
{
    private static readonly float[] Identity = Matrix(new GameLook());
    private static float[]? _applied;
    private static bool _ready;
    /// <summary>Uygulanamadıysa her yoklamada yeniden denenmez.</summary>
    private static DateTime _retryUtc;

    /// <summary>Satırlar girdi (kırmızı, yeşil, mavi, saydamlık, sabit), sütunlar çıktı kanallarıdır.</summary>
    internal static float[] Matrix(GameLook look)
    {
        double[] weight = { 0.2126, 0.7152, 0.0722 };
        double vivid = look.Vividness / 100.0, light = look.Brightness / 100.0, warm = look.Warmth / 100.0;
        double[] tint = { light, light * (1 - 0.22 * warm), light * (1 - 0.6 * warm) };
        var matrix = new float[25];
        for (var from = 0; from < 3; from++)
            for (var to = 0; to < 3; to++)
                matrix[from * 5 + to] = (float)((weight[from] * (1 - vivid) + (from == to ? vivid : 0)) * tint[to]);
        matrix[18] = matrix[24] = 1;
        return matrix;
    }

    /// <summary>Kullanıcının erişilebilirlik için açtığı renk filtresi veya Büyüteç bozulmasın.</summary>
    public static bool Blocked()
    {
        try
        {
            using var filter = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\ColorFiltering");
            if (filter?.GetValue("Active") is 1) return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { }
        var magnifiers = Process.GetProcessesByName("Magnify");
        foreach (var process in magnifiers) process.Dispose();
        return magnifiers.Length > 0;
    }

    /// <param name="look">null ise ekran eski haline döner.</param>
    public static void Apply(GameLook? look)
    {
        var wanted = look is null ? null : Matrix(look);
        if (wanted is not null && wanted.AsSpan().SequenceEqual(Identity)) wanted = null;
        if (wanted is null ? _applied is null : _applied is not null && wanted.AsSpan().SequenceEqual(_applied)) return;
        if (wanted is not null && _applied is null)
        {
            if (DateTime.UtcNow < _retryUtc) return;
            _retryUtc = DateTime.UtcNow.AddSeconds(5);
            if (Blocked()) return;
        }
        try
        {
            if (!_ready && !(_ready = MagInitialize())) { _retryUtc = DateTime.UtcNow.AddMinutes(5); AppLog.Write("Ekran rengi değiştirilemiyor: Windows izin vermedi."); return; }
            if (!MagSetFullscreenColorEffect(wanted ?? Identity)) AppLog.Write("Ekran rengi uygulanamadı.");
            _applied = wanted;
            if (wanted is not null) _retryUtc = default; // pencere değiştirip dönünce hemen uygulansın
            else { MagUninitialize(); _ready = false; }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { _retryUtc = DateTime.MaxValue; AppLog.Write("Ekran rengi bu Windows'ta kullanılamıyor.", ex); }
    }

    [DllImport("Magnification.dll")] private static extern bool MagInitialize();
    [DllImport("Magnification.dll")] private static extern bool MagUninitialize();
    [DllImport("Magnification.dll")] private static extern bool MagSetFullscreenColorEffect(float[] effect);
}
