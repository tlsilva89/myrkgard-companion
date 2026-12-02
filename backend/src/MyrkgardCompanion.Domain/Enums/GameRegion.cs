namespace MyrkgardCompanion.Domain.Enums;

public enum GameRegion
{
    LA,
    NA,
    NAW,
    EU,
    AS,
    KR,
    TW,
}

public static class GameRegionExtensions
{
    public static IReadOnlyList<GameRegion> All { get; } =
    [
        GameRegion.LA,
        GameRegion.NA,
        GameRegion.NAW,
        GameRegion.EU,
        GameRegion.AS,
        GameRegion.KR,
        GameRegion.TW,
    ];

    public static string DisplayName(this GameRegion region) => region switch
    {
        GameRegion.LA => "América Latina (SA)",
        GameRegion.NA => "América do Norte Leste (NAE)",
        GameRegion.NAW => "América do Norte Oeste (NAW)",
        GameRegion.EU => "Europa (EU)",
        GameRegion.AS => "Ásia (AS)",
        GameRegion.KR => "Coreia (KR)",
        GameRegion.TW => "Taiwan (TW)",
        _ => region.ToString(),
    };

    public static TimeSpan DefaultUtcOffset(this GameRegion region) => region switch
    {
        GameRegion.LA => TimeSpan.FromHours(-3),
        GameRegion.NA => TimeSpan.FromHours(-5),
        GameRegion.NAW => TimeSpan.FromHours(-8),
        GameRegion.EU => TimeSpan.FromHours(1),
        GameRegion.AS => TimeSpan.FromHours(8),
        GameRegion.KR => TimeSpan.FromHours(9),
        GameRegion.TW => TimeSpan.FromHours(8),
        _ => TimeSpan.Zero,
    };
}
