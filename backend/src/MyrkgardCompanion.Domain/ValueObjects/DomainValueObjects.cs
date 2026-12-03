using MyrkgardCompanion.Domain.Enums;

namespace MyrkgardCompanion.Domain.ValueObjects;

/// <summary>Payload TCP reassembled capturado da placa de rede.</summary>
public readonly record struct CapturedPayload(ushort SourcePort, ushort DestinationPort, byte[] Payload, string DeviceName);

/// <summary>Janela temporal usada para calcular cura de um encontro ou alvo específico.</summary>
public readonly record struct HealingFightWindow(bool BossOnly, int? TargetId, long StartMs, long EndMs)
{
    public static readonly HealingFightWindow Unbounded = new(false, null, long.MinValue, long.MaxValue);

    public static HealingFightWindow For(bool bossOnly, int targetId, long startMs, long endMs) =>
        new(bossOnly, targetId, startMs, endMs);
}

/// <summary>Relógio do servidor do jogo para uma região.</summary>
public sealed record ServerClockInfo(GameRegion Region, TimeSpan Offset, bool IsLive)
{
    public string Label =>
        $"UTC{(Offset >= TimeSpan.Zero ? "+" : "-")}{Math.Abs((int)Offset.TotalHours):D2}:{Math.Abs(Offset.Minutes):D2}";
}

/// <summary>Estado do timer de enrage de um chefe.</summary>
public readonly record struct EnrageTimerView(bool Visible, bool IsLocked, string Text, EnrageTimerTone Tone)
{
    public static readonly EnrageTimerView Hidden = new(false, false, string.Empty, EnrageTimerTone.Neutral);
}

/// <summary>Ocorrência de um evento agendado (Cerco, Abismo, Shugo, etc.).</summary>
public sealed record EventOccurrence(
    string Id,
    string Name,
    string Kind,
    string Location,
    DateTime LocalStart,
    DateTime LocalEnd)
{
    public bool IsActive => DateTime.Now >= LocalStart && DateTime.Now <= LocalEnd;
    public bool IsPast => DateTime.Now > LocalEnd;
    public TimeSpan TimeUntilStart => LocalStart - DateTime.Now;
}

/// <summary>Ocorrência de uma Fenda Espaço-Temporal (Rift).</summary>
/// <summary>
/// Uma ocorrência da Fenda Espaço-Temporal. O evento dura uma hora (<see cref="LocalEnd"/>), mas o
/// <b>portal de entrada fecha bem antes</b> (<see cref="LocalEntryEnd"/>, 10 minutos): quem está de fora
/// só se importa com esse prazo, e é ele que o aviso mostra.
/// </summary>
public sealed record RiftOccurrence(DateTime LocalStart, DateTime LocalEnd, DateTime LocalEntryEnd)
{
    public bool IsActive => DateTime.Now >= LocalStart && DateTime.Now <= LocalEnd;

    /// <summary>Ainda dá para entrar: o portal está aberto.</summary>
    public bool IsEntryOpen => DateTime.Now >= LocalStart && DateTime.Now <= LocalEntryEnd;

    public bool IsPast => DateTime.Now > LocalEnd;
    public TimeSpan TimeUntilStart => LocalStart - DateTime.Now;

    /// <summary>Quanto falta para o portal fechar (zero depois de fechado).</summary>
    public TimeSpan TimeUntilEntryClose
    {
        get
        {
            var left = LocalEntryEnd - DateTime.Now;
            return left < TimeSpan.Zero ? TimeSpan.Zero : left;
        }
    }
}
