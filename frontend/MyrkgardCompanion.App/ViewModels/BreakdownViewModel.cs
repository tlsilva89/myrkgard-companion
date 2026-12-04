using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyrkgardCompanion.App.Core.Shared;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Uma skill no detalhamento (equivale ao SkillRowViewModel original / SharedSkillRowTemplate do App.xaml).</summary>
public sealed partial class SkillRowViewModel : ObservableObject
{
    [ObservableProperty] private int _skillCode;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string? _iconPath;
    [ObservableProperty] private string _hitsText = string.Empty;
    [ObservableProperty] private string _critText = string.Empty;
    [ObservableProperty] private string _dpsText = string.Empty;
    [ObservableProperty] private string _damageText = string.Empty;
    [ObservableProperty] private string _shareText = string.Empty;
    [ObservableProperty] private string _tooltip = string.Empty;
    [ObservableProperty] private double _barFraction;
}

/// <summary>
/// Detalhamento por skill de um jogador (porta do BreakdownWindow original, núcleo livre do plano gratuito).
/// Alimenta-se do snapshot publicado pelo OverlayViewModel (mesmo alvo/modo do overlay).
/// </summary>
public sealed partial class BreakdownViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly OverlayViewModel _overlay;
    private readonly ISkillIconService _icons;

    public BreakdownViewModel(OverlayViewModel overlay, ISkillIconService icons, PlayerRowViewModel player)
    {
        _overlay = overlay;
        _icons = icons;
        PlayerId = player.PlayerId;
        _name = player.Name;
        _job = player.Job;
        _overlay.SnapshotUpdated += OnSnapshot;
        if (_overlay.LastDamageSnapshot is { } snap) OnSnapshot(this, snap);
    }

    public int PlayerId { get; }
    public ObservableCollection<SkillRowViewModel> Skills { get; } = new();

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _job;
    [ObservableProperty] private string _targetName = string.Empty;
    [ObservableProperty] private string _dpsText = "0";
    [ObservableProperty] private string _damageText = "0";
    [ObservableProperty] private string _hitsText = "0";
    [ObservableProperty] private string _critText = "0%";
    [ObservableProperty] private string _backText = "0%";
    [ObservableProperty] private string _shareText = "0%";
    [ObservableProperty] private string _durationText = "00:00";
    [ObservableProperty] private bool _hasData;

    private void OnSnapshot(object? sender, DpsSnapshot snap)
    {
        TargetName = _overlay.TargetName;
        if (!snap.PlayerStats.TryGetValue(PlayerId, out var p) || p.TotalDamage <= 0)
        {
            HasData = false;
            return;
        }
        HasData = true;
        if (!string.IsNullOrWhiteSpace(p.Nickname)) Name = p.Nickname;
        Job = p.Job.ToString();

        var seconds = Math.Max(1, snap.BattleTimeMs) / 1000.0;
        DpsText = NumberFormat.Compact(p.Dps);
        DamageText = NumberFormat.Compact(p.TotalDamage);
        HitsText = p.TotalHits.ToString("N0", Inv);
        CritText = Pct(p.CritHits, p.TotalHits);
        BackText = Pct(p.BackHits, p.TotalHits);
        ShareText = p.DamageContribution.ToString("0.0", Inv) + "%";
        DurationText = NumberFormat.Clock(snap.BattleTimeMs);

        var skills = p.SkillBreakdown.Values
            .Where(s => s.DamageAmount + s.DotDamageAmount > 0)
            .OrderByDescending(s => s.DamageAmount + s.DotDamageAmount)
            .ToList();
        var top = Math.Max(1, skills.Count > 0 ? skills[0].DamageAmount + skills[0].DotDamageAmount : 1);
        var total = Math.Max(1, skills.Sum(s => s.DamageAmount + s.DotDamageAmount));

        while (Skills.Count < skills.Count) Skills.Add(new SkillRowViewModel());
        while (Skills.Count > skills.Count) Skills.RemoveAt(Skills.Count - 1);
        for (var i = 0; i < skills.Count; i++)
        {
            var s = skills[i];
            var dmg = s.DamageAmount + s.DotDamageAmount;
            var hits = s.Times + s.DotTimes;
            var row = Skills[i];
            if (row.SkillCode != s.SkillCode)
            {
                row.SkillCode = s.SkillCode;
                row.IconPath = _icons.GetIconPath(s.SkillCode);
            }
            row.Name = string.IsNullOrWhiteSpace(s.SkillName) ? $"Skill {s.SkillCode}" : s.SkillName;
            row.HitsText = hits.ToString("N0", Inv);
            row.CritText = Pct(s.CritTimes, s.Times);
            row.DpsText = NumberFormat.Compact(dmg / seconds);
            row.DamageText = NumberFormat.Compact(dmg);
            row.ShareText = (100.0 * dmg / total).ToString("0.0", Inv) + "%";
            row.BarFraction = (double)dmg / top;
            row.Tooltip = BuildTooltip(s);
        }
    }

    private static string BuildTooltip(SkillStatistics s)
    {
        var lines = new List<string> { s.SkillName };
        if (s.Times > 0 && s.MaxDamage > 0)
        {
            var min = s.MinDamage == long.MaxValue ? 0 : s.MinDamage;
            lines.Add($"Faixa: {NumberFormat.Compact(min)} – {NumberFormat.Compact(s.MaxDamage)}");
            lines.Add($"Média: {NumberFormat.Compact((double)s.DamageAmount / s.Times)}");
        }
        if (s.DotTimes > 0) lines.Add($"DoT: {NumberFormat.Compact(s.DotDamageAmount)} em {s.DotTimes} ticks");
        if (s.Times > 0)
        {
            lines.Add($"Crítico {Pct(s.CritTimes, s.Times)} · Costas {Pct(s.BackTimes, s.Times)}");
            lines.Add($"Perfeito {Pct(s.PerfectTimes, s.Times)} · Duplo {Pct(s.DoubleTimes, s.Times)}");
        }
        if (s.MultiHitCount > 0) lines.Add($"Multi-hit: {s.MultiHitCount}× ({NumberFormat.Compact(s.MultiHitDamage)})");
        return string.Join(Environment.NewLine, lines);
    }

    private static string Pct(int part, int whole) =>
        whole <= 0 ? "0%" : (100.0 * part / whole).ToString("0", Inv) + "%";

    public void Dispose() => _overlay.SnapshotUpdated -= OnSnapshot;
}
