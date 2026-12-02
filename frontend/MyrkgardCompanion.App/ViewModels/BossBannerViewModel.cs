using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MyrkgardCompanion.Application.DTOs;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.App.ViewModels;

/// <summary>Uma mecânica que está por vir (nome + "em Xs").</summary>
public sealed partial class UpcomingMechanicViewModel : ObservableObject
{
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _etaText = string.Empty;
    [ObservableProperty] private bool _isWipe;
}

/// <summary>
/// Banner de guia de chefe + timer de enrage sobre o overlay. Porta do BossGuideBannerView/EnrageTimer
/// originais. O guia é livre; o enrage aparece bloqueado ("Enrage timer · Pro") sem entitlement.
/// Atualizado a cada tick pelo OverlayViewModel a partir do <see cref="BossEncounterService"/>.
/// </summary>
public sealed partial class BossBannerViewModel : ObservableObject
{
    private const int MaxUpcoming = 3;

    public ObservableCollection<UpcomingMechanicViewModel> Upcoming { get; } = new();

    [ObservableProperty] private bool _isVisible;
    [ObservableProperty] private bool _hasNow;
    [ObservableProperty] private string _nowTitle = string.Empty;
    [ObservableProperty] private string _nowAction = string.Empty;
    [ObservableProperty] private bool _nowIsWipe;

    [ObservableProperty] private bool _needsIdentity;
    [ObservableProperty] private bool _eventVisible;
    [ObservableProperty] private string _eventText = string.Empty;
    [ObservableProperty] private string _eventCountdown = string.Empty;
    [ObservableProperty] private string _eventKind = "Custom";
    [ObservableProperty] private bool _riftVisible;
    [ObservableProperty] private bool _riftOpen;
    [ObservableProperty] private string _riftText = string.Empty;
    [ObservableProperty] private string _riftCountdown = string.Empty;

    [ObservableProperty] private bool _enrageVisible;
    [ObservableProperty] private bool _enrageLocked;
    [ObservableProperty] private string _enrageText = string.Empty;
    [ObservableProperty] private string _enrageTone = "Neutral";

    [ObservableProperty] private bool _pbVisible;
    [ObservableProperty] private string _pbText = string.Empty;

    public void Apply(BossEncounter encounter, RiftAlert rift, bool needsIdentity,
        (string Name, string Kind, string Countdown)? scheduled, PersonalBestRecord? pb = null)
    {
        NeedsIdentity = needsIdentity;
        EventVisible = scheduled is not null;
        if (scheduled is { } sc) { EventText = sc.Name; EventKind = sc.Kind; EventCountdown = sc.Countdown; }
        PbVisible = pb is not null;
        if (pb is not null) PbText = $"Novo recorde pessoal em {pb.TargetName}: {Core.Shared.NumberFormat.Compact(pb.BestDps)} DPS!";
        ApplyGuide(encounter.Guide);
        ApplyEnrage(encounter.Enrage);
        RiftVisible = rift.Visible;
        RiftOpen = rift.IsOpen;
        RiftText = rift.Text;
        RiftCountdown = rift.Countdown;
        IsVisible = HasNow || Upcoming.Count > 0 || EnrageVisible || RiftVisible || NeedsIdentity || EventVisible || PbVisible;
    }

    private void ApplyGuide(BossGuideView guide)
    {
        if (guide.Now is { } now)
        {
            HasNow = true;
            NowTitle = now.Title;
            NowAction = now.Action;
            NowIsWipe = now.Severity == BossGuideSeverity.Wipe;
        }
        else
        {
            HasNow = false;
        }

        var next = guide.Next;
        var count = Math.Min(MaxUpcoming, next.Count);
        while (Upcoming.Count < count) Upcoming.Add(new UpcomingMechanicViewModel());
        while (Upcoming.Count > count) Upcoming.RemoveAt(Upcoming.Count - 1);
        for (var i = 0; i < count; i++)
        {
            var u = next[i];
            var row = Upcoming[i];
            row.Title = u.Mechanic.Title;
            row.EtaText = u.EtaMs <= 0 ? "agora" : $"em {(u.EtaMs + 999) / 1000}s";
            row.IsWipe = u.Mechanic.Severity == BossGuideSeverity.Wipe;
        }
    }

    private void ApplyEnrage(EnrageTimerView enrage)
    {
        EnrageVisible = enrage.Visible;
        EnrageLocked = enrage.IsLocked;
        EnrageText = enrage.Text;
        EnrageTone = enrage.Tone.ToString();
    }
}
