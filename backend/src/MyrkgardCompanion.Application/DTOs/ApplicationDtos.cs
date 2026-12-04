using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.ValueObjects;

namespace MyrkgardCompanion.Application.DTOs;

public readonly record struct BossEncounter(BossGuideView Guide, EnrageTimerView Enrage);

public readonly record struct RiftAlert(bool Visible, bool IsOpen, string Text, string Countdown);

public sealed record EventsSnapshot(
    GameRegion Region,
    string RegionName,
    bool ServerClockKnown,
    string? ServerClockLabel,
    string? UnavailableReason,
    IReadOnlyList<EventOccurrence> Upcoming,
    IReadOnlyList<RiftOccurrence> Rifts,
    RiftAlert Rift);

public sealed record KiskTimer(string Name, string? Details, DateTimeOffset At, string Kind)
{
    public TimeSpan In => At - DateTimeOffset.Now;

    public string Category => Name.ToLowerInvariant() switch
    {
        var n when n.Contains("rift") || n.Contains("fenda") => "Rift",
        var n when n.Contains("siege") || n.Contains("cerco") => "Siege",
        var n when n.Contains("shugo") => "ShugoFesta",
        var n when n.Contains("invasion") || n.Contains("invas") => "Invasion",
        var n when n.Contains("reset") => "Reset",
        var n when n.Contains("arena") => "Arena",
        _ => "AbyssBoss",
    };
}

public sealed record KiskTimers(
    string Region,
    IReadOnlyList<KiskTimer> OnNow,
    IReadOnlyList<KiskTimer> Upcoming,
    IReadOnlyList<KiskTimer> Weekly,
    DateTimeOffset FetchedAt)
{
    public static readonly KiskTimers Empty =
        new("", Array.Empty<KiskTimer>(), Array.Empty<KiskTimer>(), Array.Empty<KiskTimer>(), DateTimeOffset.MinValue);

    public bool IsEmpty => OnNow.Count == 0 && Upcoming.Count == 0 && Weekly.Count == 0;
}
