using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace PieStrap.Services;

/// <summary>
/// İndirilen bir yürütülebilir dosyayı çalıştırmadan önce Windows'un Authenticode doğrulamasından (WinVerifyTrust)
/// geçirir ve yayıncının Microsoft olduğunu denetler. MD5 yalnızca indirmenin bozulmadığını gösterir; imza ise
/// dosyanın gerçekten Microsoft'tan geldiğini ve sonradan değiştirilmediğini gösterir.
/// </summary>
internal static class AuthenticodeVerifier
{
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    private const uint WtdUiNone = 2;
    private const uint WtdRevokeNone = 0;
    private const uint WtdChoiceFile = 1;
    private const uint WtdStateActionVerify = 1;
    private const uint WtdStateActionClose = 2;
    private const uint WtdRevocationCheckNone = 0x00000010;   // çevrimdışıyken de çalışsın; zincir yine doğrulanır
    private const uint WtdCacheOnlyUrlRetrieval = 0x00001000; // doğrulama sırasında ağa çıkma

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint cbStruct;
        public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid pgActionId, ref WinTrustData pWvtData);

    /// <summary>Dosyanın geçerli, güvenilen bir kökte biten gömülü Authenticode imzası var mı?</summary>
    public static bool IsTrusted(string path)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return false;

        var filePtr = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        var structCreated = false;
        try
        {
            var fileInfo = new WinTrustFileInfo
            {
                cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                pcwszFilePath = path,
            };
            Marshal.StructureToPtr(fileInfo, filePtr, false);
            structCreated = true;

            var data = new WinTrustData
            {
                cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
                dwUIChoice = WtdUiNone,
                fdwRevocationChecks = WtdRevokeNone,
                dwUnionChoice = WtdChoiceFile,
                pFile = filePtr,
                dwStateAction = WtdStateActionVerify,
                dwProvFlags = WtdRevocationCheckNone | WtdCacheOnlyUrlRetrieval,
            };

            var action = GenericVerifyV2;
            var noWindow = new IntPtr(-1);
            var result = WinVerifyTrust(noWindow, ref action, ref data);

            data.dwStateAction = WtdStateActionClose; // doğrulama durumunu serbest bırak
            WinVerifyTrust(noWindow, ref action, ref data);
            return result == 0;
        }
        finally
        {
            if (structCreated) Marshal.DestroyStructure<WinTrustFileInfo>(filePtr);
            Marshal.FreeHGlobal(filePtr);
        }
    }

    public static string? SignerSubject(string path)
    {
        // X509CertificateLoader yalnızca sertifika dosyası okur; imzalı bir EXE'nin imzalayanını bu eski çağrı verir.
#pragma warning disable SYSLIB0057
        try { using var signer = X509Certificate.CreateFromSignedFile(path); return signer.Subject; }
        catch { return null; }
#pragma warning restore SYSLIB0057
    }

    // Subject içinde CN alanı tam olarak "Microsoft Corporation" olmalı ("Microsoft Corporation Fake" geçmez).
    private static readonly Regex MicrosoftCn =
        new(@"(^|,\s*)CN=""?Microsoft Corporation""?(,|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsMicrosoftSubject(string? subject) =>
        !string.IsNullOrWhiteSpace(subject) && MicrosoftCn.IsMatch(subject);

    private static readonly Regex RobloxCn =
        new(@"(^|,\s*)CN=""?Roblox Corporation""?(,|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsRobloxSubject(string? subject) =>
        !string.IsNullOrWhiteSpace(subject) && RobloxCn.IsMatch(subject);

    public static void EnsureRobloxSigned(string path)
    {
        if (!IsTrusted(path) || !IsRobloxSubject(SignerSubject(path)))
            throw new InvalidDataException(UiLocalization.TranslateKey("Error_StudioSigner"));
    }

    /// <summary>İmza geçersizse veya yayıncı Microsoft değilse dosya çalıştırılmadan hata fırlatır.</summary>
    public static void EnsureMicrosoftSigned(string path)
    {
        if (!IsTrusted(path))
            throw new InvalidDataException(
                "WebView2 kurucusunun Authenticode imzası doğrulanamadı; çalıştırılmadı. WebView2 Runtime'ı Microsoft'un sayfasından elle kurup tekrar dene.");

        var subject = SignerSubject(path);
        if (!IsMicrosoftSubject(subject))
            throw new InvalidDataException(
                UiLocalization.FormatKey("Error_WebView2Signer", subject ?? "?"));
    }
}
