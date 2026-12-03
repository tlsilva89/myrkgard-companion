namespace MyrkgardCompanion.App.Core.Config;

/// <summary>Quando o overlay deve aparecer, com o AION 2 em foco.</summary>
public enum OverlayAppearance
{
    /// <summary>Sempre que o jogo estiver em foco.</summary>
    Always,

    /// <summary>Quando há combate (qualquer luta do jogador) ou um aviso na tela.</summary>
    CombatOrAlert,

    /// <summary>Só em combate; avisos de evento sozinhos não trazem o overlay.</summary>
    Combat,

    /// <summary>Só em luta de chefe.</summary>
    BossCombat,

    /// <summary>Só quando há aviso de evento (Fenda, agenda): fora disso, fica escondido mesmo lutando.</summary>
    Alert,
}

public static class OverlayAppearanceText
{
    /// <summary>Texto guardado no arquivo de configuração (estável, independente do nome do enum).</summary>
    public static string ToKey(this OverlayAppearance value) => value switch
    {
        OverlayAppearance.Always => "always",
        OverlayAppearance.Combat => "combat",
        OverlayAppearance.BossCombat => "boss",
        OverlayAppearance.Alert => "alert",
        _ => "combat-or-alert",
    };

    public static OverlayAppearance Parse(string? key) => key switch
    {
        "always" => OverlayAppearance.Always,
        "combat" => OverlayAppearance.Combat,
        "boss" => OverlayAppearance.BossCombat,
        "alert" => OverlayAppearance.Alert,
        _ => OverlayAppearance.CombatOrAlert,
    };

    public static string Label(this OverlayAppearance value) => value switch
    {
        OverlayAppearance.Always => "Sempre visível",
        OverlayAppearance.Combat => "Só em combate",
        OverlayAppearance.BossCombat => "Só em luta de chefe",
        OverlayAppearance.Alert => "Só com aviso de evento",
        _ => "Em combate ou com aviso",
    };

    public static string Hint(this OverlayAppearance value) => value switch
    {
        OverlayAppearance.Always => "Fica na tela o tempo todo enquanto o AION 2 estiver em foco.",
        OverlayAppearance.Combat => "Aparece quando a luta começa e some depois do tempo escolhido abaixo.",
        OverlayAppearance.BossCombat => "Só aparece quando o alvo é um chefe reconhecido.",
        OverlayAppearance.Alert => "Só aparece com aviso de Fenda ou da agenda; combate não traz o overlay.",
        _ => "Aparece na luta e também com aviso de evento na tela.",
    };
}
