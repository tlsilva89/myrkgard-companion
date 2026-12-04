using System.Collections.Concurrent;
using MyrkgardCompanion.Domain.Events;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Rastreia vida atual/máxima das entidades e detecta reset de chefe (volta para 100% HP).</summary>
public sealed class HpTrackerService
{
    private readonly ConcurrentDictionary<int, (long Current, long Max, double LowestPct)> _state = new();

    public event EventHandler<int>? BossHpReset;

    public void ProcessHpUpdate(HpUpdateEvent e)
    {
        if (e.MaxHp <= 0) return;
        var pct = Math.Clamp((double)e.CurrentHp / e.MaxHp * 100.0, 0, 100);

        if (_state.TryGetValue(e.EntityId, out var prev))
        {
            var lowest = Math.Min(prev.LowestPct, pct);
            if (prev.LowestPct < 95.0 && pct >= 99.5)
            {
                _state[e.EntityId] = (e.CurrentHp, e.MaxHp, pct);
                BossHpReset?.Invoke(this, e.EntityId);
                return;
            }
            _state[e.EntityId] = (e.CurrentHp, e.MaxHp, lowest);
        }
        else
        {
            _state[e.EntityId] = (e.CurrentHp, e.MaxHp, pct);
        }
    }

    public double? GetHpPercent(int entityId) =>
        _state.TryGetValue(entityId, out var s) && s.Max > 0
            ? Math.Clamp((double)s.Current / s.Max * 100.0, 0, 100)
            : null;

    public void ResetEntity(int entityId) => _state.TryRemove(entityId, out _);
}
