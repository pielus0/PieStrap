namespace PieStrap.Services;

public enum AntiAfkStep { Wait, Press, Stop }

/// <summary>
/// Bir Roblox penceresi için ne zaman tuşa basılacağını söyler. Roblox 20 dakika girdi almayan oyuncuyu çıkarır.
/// Kullanıcı bilgisayarı kullanırken araya girmemek için kısa bir duraklama beklenir.
/// </summary>
public sealed class AntiAfkClock
{
    public static readonly TimeSpan PressAfter = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan HurryAfter = TimeSpan.FromMinutes(18);
    private static readonly TimeSpan CalmPause = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShortPause = TimeSpan.FromSeconds(1.5);

    private DateTime _userActiveUtc;
    private DateTime _retryAtUtc;

    /// <param name="startedUtc">Roblox'un açıldığı an. Sonradan izlenmeye başlandıysa ne kadardır beklediği bilinmez;
    /// geç kalmamak için neredeyse süresi dolmuş sayılır.</param>
    public AntiAfkClock(DateTime nowUtc, DateTime startedUtc)
    {
        var assumed = nowUtc - PressAfter + TimeSpan.FromMinutes(2);
        _userActiveUtc = startedUtc > assumed && startedUtc <= nowUtc ? startedUtc : assumed;
    }

    public DateTime? LastPressUtc { get; private set; }
    public int Presses { get; private set; }
    /// <summary>Süre sınırı kullanıcıya bir kez söylenir.</summary>
    public bool StopAnnounced { get; set; }

    /// <summary>Kullanıcı Roblox'ta gerçekten bir şey yaptı; süre sınırı da baştan başlar.</summary>
    public void UserActive(DateTime nowUtc)
    {
        _userActiveUtc = nowUtc;
        LastPressUtc = null;
        Presses = 0;
        StopAnnounced = false;
    }

    public void Pressed(DateTime nowUtc)
    {
        LastPressUtc = nowUtc;
        Presses++;
    }

    public void RetryLater(DateTime nowUtc) => _retryAtUtc = nowUtc.AddSeconds(10);

    /// <param name="userPause">Bilgisayara en son dokunulmasından beri geçen süre.</param>
    /// <param name="limit">Kullanıcı Roblox'a dönmeden en fazla ne kadar oyunda tutulacağı.</param>
    public AntiAfkStep Next(DateTime nowUtc, TimeSpan userPause, TimeSpan limit)
    {
        if (nowUtc - _userActiveUtc >= limit) return AntiAfkStep.Stop;
        if (nowUtc < _retryAtUtc) return AntiAfkStep.Wait;
        var quiet = nowUtc - (LastPressUtc ?? _userActiveUtc);
        if (quiet < PressAfter) return AntiAfkStep.Wait;
        return userPause >= (quiet < HurryAfter ? CalmPause : ShortPause) ? AntiAfkStep.Press : AntiAfkStep.Wait;
    }
}
