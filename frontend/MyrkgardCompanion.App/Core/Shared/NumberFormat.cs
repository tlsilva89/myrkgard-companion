using System.Globalization;

namespace MyrkgardCompanion.App.Core.Shared;

internal static class NumberFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>1234 → "1.2K", 1234567 → "1.23M" (mesmo estilo compacto do overlay original).</summary>
    public static string Compact(double v) => v switch
    {
        >= 1_000_000_000 => (v / 1_000_000_000).ToString("0.00", Inv) + "B",
        >= 1_000_000 => (v / 1_000_000).ToString("0.00", Inv) + "M",
        >= 10_000 => (v / 1_000).ToString("0.0", Inv) + "K",
        _ => v.ToString("0", Inv),
    };

    public static string Clock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", Inv) : t.ToString(@"mm\:ss", Inv);
    }
}
