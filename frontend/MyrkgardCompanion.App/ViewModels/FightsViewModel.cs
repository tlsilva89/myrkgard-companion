using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyrkgardCompanion.App.Core.Services;
using MyrkgardCompanion.App.Core.Shared;
using MyrkgardCompanion.Application.Services;
using MyrkgardCompanion.Domain.Entities;

namespace MyrkgardCompanion.App.ViewModels;

public sealed partial class PersonalBestRowViewModel : ObservableObject
{
    [ObservableProperty] private string _targetName = "";
    [ObservableProperty] private string _job = "";
    [ObservableProperty] private string _bestDpsText = "";
    [ObservableProperty] private string _durationText = "";
    [ObservableProperty] private string _dateText = "";
}

public sealed partial class FightRowViewModel : ObservableObject
{
    public FightRecord Record { get; init; } = null!;
    public string Id => Record.Id;
    public string TargetName => Record.TargetName;
    public string DateText => Record.StartedAtUtc.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture);
    public string DurationText => NumberFormat.Clock(Record.DurationMs);
    public string GroupDpsText => NumberFormat.Compact(Record.GroupDps);
    public string LocalDpsText => NumberFormat.Compact(Record.LocalPlayerDps);
    public string PlayersSummary => string.Join(" · ",
        Record.Participants.Take(4).Select(p => $"{p.Nickname} {NumberFormat.Compact(p.Dps)}"));
    public bool IsNewPersonalBest => Record.IsNewPersonalBest;
    public bool IsDemo => Record.IsDemo;
}

/// <summary>Aba Lutas no Dashboard: histórico persistido no SQLite, Recordes Pessoais (PB), cópia e exclusão.</summary>
public sealed partial class FightsViewModel : ObservableObject
{
    private readonly CombatSessionManager _sessions;
    private readonly OverlayViewModel _overlay;
    private readonly ClipboardService _clipboard;

    public FightsViewModel(CombatSessionManager sessions, OverlayViewModel overlay, ClipboardService clipboard)
    {
        _sessions = sessions;
        _overlay = overlay;
        _clipboard = clipboard;
        _sessions.FightSaved += (_, _) => Refresh();
        Refresh();
    }

    public ObservableCollection<PersonalBestRowViewModel> PersonalBests { get; } = new();
    public ObservableCollection<FightRowViewModel> Fights { get; } = new();

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _feedback = "";
    [ObservableProperty] private bool _hasFights;
    [ObservableProperty] private bool _hasPersonalBests;

    partial void OnSearchChanged(string value) => Refresh();

    [RelayCommand]
    private void SaveCurrent()
    {
        var saved = _sessions.CommitCurrentFight(_overlay.IsDemo);
        Feedback = saved is null
            ? "Nenhuma luta ativa (mínimo 2s de combate)."
            : saved.IsNewPersonalBest
                ? $"Salva! Novo recorde pessoal em {saved.TargetName}: {NumberFormat.Compact(saved.LocalPlayerDps)} DPS"
                : $"Luta salva: {saved.TargetName} ({NumberFormat.Compact(saved.GroupDps)} DPS)";
        Refresh();
    }

    [RelayCommand]
    private async Task CopyFight(FightRowViewModel? row)
    {
        if (row is null) return;
        var summary = CombatSummaryFormatter.FormatFightRecord(row.Record);
        var ok = await _clipboard.CopyTextAsync(summary);
        Feedback = ok ? "Resumo copiado para a área de transferência." : summary;
    }

    [RelayCommand]
    private void DeleteFight(FightRowViewModel? row)
    {
        if (row is null) return;
        _sessions.DeleteFight(row.Id);
        Feedback = "Luta removida.";
        Refresh();
    }

    public void Refresh()
    {
        var pbs = _sessions.GetPersonalBests();
        PersonalBests.Clear();
        foreach (var pb in pbs.Take(10))
        {
            PersonalBests.Add(new PersonalBestRowViewModel
            {
                TargetName = pb.TargetName,
                Job = pb.Job.ToString(),
                BestDpsText = NumberFormat.Compact(pb.BestDps),
                DurationText = NumberFormat.Clock(pb.DurationMs),
                DateText = pb.AchievedAtUtc.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture),
            });
        }
        HasPersonalBests = PersonalBests.Count > 0;

        var fights = _sessions.GetHistory(80, Search);
        Fights.Clear();
        foreach (var f in fights) Fights.Add(new FightRowViewModel { Record = f });
        HasFights = Fights.Count > 0;
    }
}
