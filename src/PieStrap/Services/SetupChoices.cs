using PieStrap.Models;

namespace PieStrap.Services;

/// <summary>Kurulum penceresinde seçilenler: --register --design "Karasu" --language en.</summary>
internal static class SetupChoices
{
    /// <summary>Kaydedilemezse kurulum yine başarılı sayılır; tasarım uygulamadan da seçilebilir.</summary>
    public static void Save(string[] args)
    {
        try
        {
            var service = new SettingsService();
            var settings = service.Load();
            if (service.LoadWarning is null && Apply(settings, args)) service.Save(settings);
        }
        catch (Exception ex) { AppLog.Write("Kurulumda seçilen tasarım kaydedilemedi.", ex); }
    }

    /// <returns>Ayarlar değiştiyse true.</returns>
    internal static bool Apply(AppSettings settings, string[] args)
    {
        string design = Value(args, "--design"), language = Value(args, "--language");
        var changed = false;
        if (ThemeService.IsBuiltIn(design) && settings.Design != design) { settings.Design = design; changed = true; }
        // Güncellemede kullanıcının uygulamada seçtiği dil korunur.
        if (!settings.FirstRunCompleted && language is ("tr" or "en") && settings.Language != language) { settings.Language = language; changed = true; }
        return changed;
    }

    private static string Value(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : "";
    }
}
