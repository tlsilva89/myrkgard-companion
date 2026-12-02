using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace MyrkgardCompanion.App.Core.Shared;

/// <summary>"Ranger" → Bitmap de data/textures/classes/Ranger.png (textura original, extraída do instalador).</summary>
public sealed class ClassIconConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<string, Bitmap?> Cache = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string job || job == "Unknown") return null;
        return Cache.GetOrAdd(job, static j =>
        {
            var path = Path.Combine(AppContext.BaseDirectory, "data", "textures", "classes", j + ".png");
            try { return File.Exists(path) ? new Bitmap(path) : null; }
            catch { return null; }
        });
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Cores por classe (paleta do port, harmonizada com o fundo escuro e o dourado do tema).</summary>
internal static class ClassPalette
{
    private static readonly Dictionary<string, Color> Colors = new()
    {
        ["Gladiator"] = Color.Parse("#D98C45"),
        ["Templar"] = Color.Parse("#6F9BE0"),
        ["Assassin"] = Color.Parse("#B06BDB"),
        ["Ranger"] = Color.Parse("#5DBE7E"),
        ["Sorcerer"] = Color.Parse("#5A86F0"),
        ["Elementalist"] = Color.Parse("#C077E8"),
        ["Cleric"] = Color.Parse("#E8C766"),
        ["Chanter"] = Color.Parse("#8CCB63"),
        ["Fighter"] = Color.Parse("#E0675A"),
    };

    public static readonly Color Fallback = Color.Parse("#CBA135");

    public static Color Of(object? job) => job is string j && Colors.TryGetValue(j, out var c) ? c : Fallback;

    public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}

/// <summary>Preenchimento da barra: gradiente horizontal da cor da classe (forte → suave).</summary>
public sealed class ClassBarBrushConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<Color, IBrush> Cache = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var c = ClassPalette.Of(value);
        return Cache.GetOrAdd(c, static k => new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(ClassPalette.WithAlpha(k, 0xB0), 0),
                new GradientStop(ClassPalette.WithAlpha(k, 0x70), 0.6),
                new GradientStop(ClassPalette.WithAlpha(k, 0x38), 1),
            },
        }.ToImmutable());
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Anel do ícone de classe.</summary>
public sealed class ClassRingBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        new SolidColorBrush(ClassPalette.WithAlpha(ClassPalette.Of(value), 0xCC)).ToImmutable();

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
