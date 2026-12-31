using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PieStrap.Services;

/// <summary>Kullanıcının kendisinin çözebileceği hataları ayırır; geri kalanı "beklenmeyen hata" diye gösterilir.</summary>
internal static class ErrorReason
{
    /// <summary>Kullanıcıya gösterilecek açıklama; bilinmeyen hatada null.</summary>
    public static string? Text(Exception ex)
    {
        if (ex is NotEnoughSpaceException space)
            return UiLocalization.FormatKey("Error_NotEnoughSpace", space.Drive, Math.Ceiling(space.Needed / 1048576d), space.Free / 1048576);
        return Key(ex) is { } key ? UiLocalization.TranslateKey(key) : null;
    }

    private static string? Key(Exception ex) => Key(ex, NetworkInterface.GetIsNetworkAvailable());

    internal static string? Key(Exception? ex, bool online)
    {
        for (var inner = ex; inner is not null; inner = inner.InnerException)
            if (inner is HttpRequestException { StatusCode: not null }) return "Error_ServerRefused";
        // TimeoutException PieStrap'in kendi beklemesidir ve ne beklediğini kendisi söyler.
        for (; ex is not null and not TimeoutException; ex = ex.InnerException)
        {
            // HttpIOException da IOException'dır; ağ hataları önce ayrılır.
            if (ex is HttpRequestException or HttpIOException or SocketException or TaskCanceledException { InnerException: TimeoutException })
                return DiskFull(ex.InnerException) ? "Error_DiskFull" : online ? "Error_Unreachable" : "Error_Offline";
            if (DiskFull(ex)) return "Error_DiskFull";
            if (ex is IOException && (ex.HResult & 0xFFFF) is 32 or 33) return "Error_FileInUse";
            if (ex is UnauthorizedAccessException) return "Error_NoAccess";
        }
        return null;
    }

    private static bool DiskFull(Exception? ex) => ex is IOException && (ex.HResult & 0xFFFF) is 39 or 112;
}
