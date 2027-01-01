using System.Runtime.CompilerServices;

namespace PieStrap.Tests;

/// <summary>Bütün testler ayrı bir klasörde çalışır; kullanıcının ayarlarına, günlüğüne ve kliplerine dokunulmaz.</summary>
internal static class TestData
{
    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "PieStrap.Tests", "data-" + Environment.ProcessId);

    [ModuleInitializer]
    internal static void Use()
    {
        Directory.CreateDirectory(Folder);
        Environment.SetEnvironmentVariable("PIESTRAP_TEST_DATA", Folder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Folder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } };
    }
}
