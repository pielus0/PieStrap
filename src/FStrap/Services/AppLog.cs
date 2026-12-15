namespace FStrap.Services;

/// <summary>Hataları %LOCALAPPDATA%\FStrap\logs\fstrap.log dosyasına yazar (tanılama raporuna eklenir).</summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private const long MaxBytes = 512 * 1024;

    public static string Dir { get; } = Path.Combine(AppPaths.BaseDir, "logs");
    public static string FilePath { get; } = Path.Combine(Dir, "fstrap.log");

    public static void Write(string message, Exception? ex = null)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > MaxBytes)
                    File.Move(FilePath, Path.Combine(Dir, "fstrap.old.log"), overwrite: true);

                var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}";
                if (ex is not null) text += ex + Environment.NewLine;
                File.AppendAllText(FilePath, text);
            }
        }
        catch
        {
            // Günlük yazılamıyorsa uygulamayı bozma.
        }
    }
}
