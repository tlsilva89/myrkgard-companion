using System.Globalization;
using System.Text;
using MyrkgardCompanion.Domain.Entities;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Formata resumos de combate (DPS/HPS ou luta salva) prontos para colar no chat ou Discord.</summary>
public static class CombatSummaryFormatter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string FormatLiveSnapshot(DpsSnapshot snapshot, bool isHealing, int maxPlayers = 8)
    {
        if (snapshot.PlayerStats.Count == 0) return string.Empty;

        var label = isHealing ? "HPS" : "DPS";
        var ordered = snapshot.PlayerStats.Values
            .Select(p => (Player: p, Amount: isHealing ? Math.Max(p.HealAmount, p.TotalDamage) : p.TotalDamage))
            .Where(x => x.Amount > 0)
            .OrderByDescending(x => x.Amount)
            .Take(maxPlayers)
            .ToList();

        if (ordered.Count == 0) return string.Empty;

        var seconds = Math.Max(1.0, snapshot.BattleTimeMs / 1000.0);
        var groupRate = ordered.Sum(x => x.Amount / seconds);
        var totalAmount = Math.Max(1, ordered.Sum(x => x.Amount));
        var target = string.IsNullOrWhiteSpace(snapshot.TargetName) ? "Combate" : snapshot.TargetName;

        var sb = new StringBuilder();
        sb.Append($"[Myrkgard] {target} ({FormatClock(snapshot.BattleTimeMs)}) · Total {FormatCompact(groupRate)} {label}");
        for (var i = 0; i < ordered.Count; i++)
        {
            var (p, amt) = ordered[i];
            var name = string.IsNullOrWhiteSpace(p.Nickname) ? $"#{p.PlayerId}" : p.Nickname;
            var rate = amt / seconds;
            var share = 100.0 * amt / totalAmount;
            sb.Append($" | {i + 1}. {name} {FormatCompact(rate)} ({share.ToString("0.0", Inv)}%)");
        }
        return sb.ToString();
    }

    public static string FormatFightRecord(FightRecord fight, int maxPlayers = 8)
    {
        var sb = new StringBuilder();
        var pbTag = fight.IsNewPersonalBest ? " ★PB" : "";
        sb.Append($"[Myrkgard] {fight.TargetName} ({FormatClock(fight.DurationMs)}){pbTag} · Grupo {FormatCompact(fight.GroupDps)} DPS");

        var list = fight.Participants.OrderByDescending(p => p.TotalDamage).Take(maxPlayers).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var p = list[i];
            sb.Append($" | {i + 1}. {p.Nickname} {FormatCompact(p.Dps)} ({p.DamageContribution.ToString("0.0", Inv)}%)");
        }
        return sb.ToString();
    }

    public static string FormatCompact(double value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000.0).ToString("0.00", Inv) + "M",
        >= 10_000 => (value / 1_000.0).ToString("0.0", Inv) + "k",
        >= 1_000 => (value / 1_000.0).ToString("0.00", Inv) + "k",
        _ => Math.Round(value).ToString("0", Inv),
    };

    public static string FormatClock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}" : $"{t.Minutes:D2}:{t.Seconds:D2}";
    }
}
