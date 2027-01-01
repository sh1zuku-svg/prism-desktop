namespace Prism.Core.I18n;

public static class L10n
{
    public static string CurrentLanguage { get; private set; } = "ru";
    public static PrismStrings Current { get; private set; } = PrismStrings.Ru;
    public static event Action? LanguageChanged;

    public static void SetLanguage(string? lang)
    {
        var norm = Normalize(lang);
        if (CurrentLanguage == norm) return;
        CurrentLanguage = norm;
        Current = PrismStrings.ForLanguage(norm);
        LanguageChanged?.Invoke();
    }

    public static string Normalize(string? lang) => lang?.Trim().ToLowerInvariant() switch
    {
        "uk" or "ua" => "uk",
        "en" or "en-us" or "en-gb" => "en",
        _ => "ru"
    };

    public static string T(string ru, string uk, string en) => CurrentLanguage switch
    {
        "uk" => uk,
        "en" => en,
        _ => ru
    };
}
