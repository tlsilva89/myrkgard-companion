using MyrkgardCompanion.App.Core.Config;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Uma opção da lista "quando mostrar o overlay", com o texto que aparece na tela.</summary>
public sealed record OverlayAppearanceOption(OverlayAppearance Value)
{
    public string Name => Value.Label();
}
