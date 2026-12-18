namespace PieStrap.Services;

/// <summary>Her hesabın WebView2 profil klasörü. PieStrap içindeki çerezleri okumaz.</summary>
public static class AccountSessions
{
    public static string Root => Path.Combine(AppPaths.BaseDir, "Accounts");

    // "u_" öneki CON, NUL gibi ayrılmış Windows adlarını önler.
    public static string DirectoryFor(string name) => Path.Combine(Root, "u_" + name.ToLowerInvariant());

    /// <summary>Giriş tamamlanana kadar kullanılan geçici, adı henüz bilinmeyen profil klasörü.</summary>
    public static string PendingDirectory() => Path.Combine(Root, "pending_" + Guid.NewGuid().ToString("N"));

    /// <summary>WebView2 süreci dosyaları geç bırakabildiği için birkaç kez dener.</summary>
    public static async Task<bool> MoveAsync(string from, string to)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            await Task.Delay(500);
        }
        return false;
    }

    /// <summary>WebView2 süreci dosyaları geç bırakabildiği için birkaç kez dener.</summary>
    public static async Task<bool> DeleteAsync(string directory)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                return true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            await Task.Delay(500);
        }
        return false;
    }
}
