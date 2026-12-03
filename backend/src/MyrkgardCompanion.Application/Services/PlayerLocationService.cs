using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Onde o jogador está: mapa atual e última posição conhecida, em cm do mundo.</summary>
public sealed record PlayerLocation(int MapId, float X, float Y, float Z, DateTimeOffset At, bool FromMapEntry);

/// <summary>
/// Acompanha a posição do jogador local para marcar "você está aqui" no mapa de pets.
///
/// O servidor **não** reenvia o movimento de quem está jogando (o cliente simula o próprio
/// personagem; os CharMove* só falam das outras entidades). Então a posição vem de duas fontes:
///  * <c>PrepareEnterMap_NT</c> — mapa + posição exatos no login, em teleportes e trocas de mapa;
///  * o <c>rangeBase</c> dos efeitos que o jogador lança (<c>AbnormalAdd_NT</c>) — atualiza a cada
///    skill usada, que é o que acontece o tempo todo caçando pets.
/// Entre uma e outra a posição fica parada: é sempre a <b>última conhecida</b>, com a hora em que foi
/// vista. Ver achados/05 §posição e achados/11.
/// </summary>
public sealed class PlayerLocationService
{
    private readonly object _gate = new();
    private int _localEntityId;

    public PlayerLocationService(IPacketParser parser)
    {
        parser.LocalPlayerDiscovered += (_, e) =>
        {
            lock (_gate) _localEntityId = e.EntityId;
        };

        parser.MapEntered += (_, e) =>
        {
            lock (_gate) Current = new PlayerLocation(e.MapId, e.X, e.Y, e.Z, DateTimeOffset.UtcNow, FromMapEntry: true);
            Changed?.Invoke(this, EventArgs.Empty);
        };

        parser.EntityPositionUpdated += (_, e) =>
        {
            lock (_gate)
            {
                // Sem saber quem é o jogador local (o MyCharAppear_NT só vem no login/troca de mapa),
                // não dá para dizer que a posição é dele: melhor não marcar nada do que marcar errado.
                if (_localEntityId == 0 || e.EntityId != _localEntityId || Current is not { } cur) return;
                Current = cur with { X = e.X, Y = e.Y, Z = e.Z, At = DateTimeOffset.UtcNow, FromMapEntry = false };
            }
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Última posição conhecida, ou null enquanto o jogo não disser onde o jogador está.</summary>
    public PlayerLocation? Current { get; private set; }

    public event EventHandler? Changed;
}
