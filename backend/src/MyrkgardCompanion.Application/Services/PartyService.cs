using MyrkgardCompanion.Domain.Events;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Application.Services;

/// <summary>
/// Composição do grupo com poder de combate (CP) e nível de equipamento (GS) de cada membro.
///
/// O jogo manda isso só quando o grupo se forma ou muda (<c>PartyInfo_NT</c>, <c>PartyAddMember_NT</c>,
/// <c>PartyReconnectMember_NT</c>) — quem abre o app já dentro de uma sala não recebe nada até a próxima
/// mudança. Por isso a lista é guardada enquanto durar, e trocada por inteiro quando vem completa.
/// </summary>
public sealed class PartyService
{
    private readonly object _gate = new();
    private readonly Dictionary<int, PartyMemberEvent> _members = new();

    public PartyService(IPacketParser parser)
    {
        parser.PartyRosterReceived += (_, e) =>
        {
            lock (_gate)
            {
                if (e.Complete) _members.Clear();
                foreach (var m in e.Members) _members[m.EntityId] = m;
            }
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Membros conhecidos, do maior poder de combate para o menor.</summary>
    public IReadOnlyList<PartyMemberEvent> Members
    {
        get { lock (_gate) return _members.Values.OrderByDescending(m => m.CombatPower).ToList(); }
    }

    public event EventHandler? Changed;
}
