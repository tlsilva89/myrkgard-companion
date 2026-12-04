using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Infrastructure.Localization;

public sealed class LocalizationService : ILocalizationService
{
    private Language _current = Language.English;

    public Language CurrentLanguage => _current;

    public event EventHandler<Language>? LanguageChanged;

    public void SetLanguage(Language language)
    {
        if (_current == language) return;
        _current = language;
        LanguageChanged?.Invoke(this, language);
    }

    public static string LanguageKey(Language language) => language switch
    {
        Language.Korean => "ko",
        Language.Chinese => "zh",
        _ => "en",
    };
}
