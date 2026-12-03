using System.Text.Json;

namespace MyrkgardCompanion.App.Core.Config;

/// <summary>Preferências do overlay (equivale ao "posição e tamanho salvos automaticamente" do original).</summary>
public sealed class OverlaySettings
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Width { get; set; } = 360;
    public double Height { get; set; } = 250;
    public bool Locked { get; set; }
    /// <summary>0,3 a 1,0 — mesma faixa do original (30% a 100%).</summary>
    public double Opacity { get; set; } = 1.0;
    public bool BossOnly { get; set; }
    /// <summary>Overlay mostrando cura (HPS) em vez de dano (DPS).</summary>
    public bool HealingView { get; set; }
    /// <summary>Região do jogo para a agenda de eventos (TW/KR/NA/EU/NAW/LA/AS). Padrão LA (Global · América do Sul).</summary>
    public string Region { get; set; } = "LA";
    public bool RiftAlertEnabled { get; set; } = true;
    /// <summary>Minutos de antecedência do alerta de rift (1–60). Padrão 5, como no QuestLog.</summary>
    public int RiftAlertMinutes { get; set; } = 5;
    /// <summary>Idioma dos nomes de skills e classes: English, Korean, Chinese.</summary>
    public string Language { get; set; } = "English";

    /// <summary>
    /// Só lista quem o jogo confirmou ser jogador. Desligado, qualquer entidade que bata no alvo vira uma
    /// linha "#1234" no medidor (invocação alheia, NPC aliado, jogador de quem nunca veio a identidade).
    /// </summary>
    public bool MeterConfirmedPlayersOnly { get; set; } = true;

    /// <summary>
    /// Conta só as lutas das quais o jogador participa. Desligado, o medidor soma qualquer combate que
    /// aconteça por perto (gente desconhecida com dano ínfimo enquanto você nem está lutando).
    /// </summary>
    public bool MeterMyFightsOnly { get; set; } = true;

    /// <summary>
    /// Overlay sob demanda (formato antigo, só para migração): virou <see cref="OverlayAppearance"/>.
    /// </summary>
    public bool OverlayOnlyWhenActive { get; set; }

    /// <summary>Quando o overlay aparece: always, combat-or-alert, combat, boss, alert.</summary>
    public string OverlayAppearance { get; set; } = "";

    /// <summary>Segundos que o overlay continua à mostra depois que o combate para (3 a 120).</summary>
    public int OverlayHideDelaySeconds { get; set; } = 12;

    /// <summary>Teto de linhas do medidor; 0 = quantas couberem na altura da janela.</summary>
    public int OverlayMaxRows { get; set; }

    /// <summary>Exibição de GS / CP nas linhas do medidor: cp, gs, both, off.</summary>
    public string MeterPowerDisplay { get; set; } = "cp";

    /// <summary>Mostra automaticamente o painel da sala (GS / CP) no overlay ao entrar em uma sala.</summary>
    public bool ShowRoomInOverlay { get; set; } = true;
}

/// <summary>Lê/grava overlay.json na pasta de configuração do usuário (ver <see cref="ConfigPaths"/>).</summary>
public sealed class OverlaySettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _path = ConfigPaths.File("overlay.json");

    public OverlaySettings Current { get; private set; } = new();

    public OverlaySettings Load()
    {
        try
        {
            if (File.Exists(_path))
                Current = JsonSerializer.Deserialize<OverlaySettings>(File.ReadAllText(_path)) ?? new OverlaySettings();
        }
        catch
        {
            Current = new OverlaySettings(); // arquivo corrompido: volta ao padrão
        }
        Current.Opacity = Math.Clamp(Current.Opacity, 0.3, 1.0);
        Current.OverlayHideDelaySeconds = Math.Clamp(Current.OverlayHideDelaySeconds, 3, 120);
        Current.OverlayMaxRows = Math.Clamp(Current.OverlayMaxRows, 0, 24);
        if (Current.MeterPowerDisplay is not ("cp" or "gs" or "both" or "off"))
            Current.MeterPowerDisplay = "cp";

        // Migração do formato antigo (um sim/não) para o modo de apresentação. Grava na hora: assim o
        // arquivo passa a mostrar o modo escolhido, em vez de só o sim/não que não existe mais na tela.
        if (string.IsNullOrEmpty(Current.OverlayAppearance))
        {
            Current.OverlayAppearance = Current.OverlayOnlyWhenActive
                ? Config.OverlayAppearance.CombatOrAlert.ToKey()
                : Config.OverlayAppearance.Always.ToKey();
            Save();
        }

        return Current;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Json));
            File.Move(tmp, _path, overwrite: true);
        }
        catch
        {
            // preferências são best-effort; nunca derrubar o overlay por isso
        }
    }
}
