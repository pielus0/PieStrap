using System.Reflection;

namespace PieStrap.Services;

public static class AppInfo
{
    public const string DiscordApplicationId = "1581777061922607275";

    /// <summary>Sürüm, csproj içindeki &lt;Version&gt; değerinden okunur (tek kaynak).</summary>
    public static string Version { get; } = Resolve();

    public static string UserAgent => $"PieStrap/{Version} (unofficial launcher)";

    private static string Resolve()
    {
        var v = typeof(AppInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(v)) return "0.0.0";
        var plus = v.IndexOf('+');
        return plus >= 0 ? v[..plus] : v;
    }
}
