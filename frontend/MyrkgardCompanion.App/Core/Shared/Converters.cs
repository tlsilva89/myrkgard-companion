using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MyrkgardCompanion.App.Core.Shared;

/// <summary>
/// Resolve o ícone da classe:
///  1. PNG customizado em data/textures/classes/{Job}.png (se existir);
///  2. Recurso embutido em Assets/Classes/{Job}.png (avares://MyrkgardCompanion/Assets/Classes/...);
///  3. Emblema vetorial de fallback.
/// </summary>
public sealed class ClassIconConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<string, IImage?> Cache = new();

    private static readonly Dictionary<string, string> ClassPaths = new()
    {
        ["Gladiator"] = "M6.92,5H5L14,14L15,13.06M19.96,19.12L19.12,19.96C18.73,20.35 18.1,20.35 17.71,19.96L14.59,16.84L11.91,19.5L10.5,18.09L11.92,16.67L3,7.75V3H7.75L16.67,11.92L18.09,10.5L19.5,11.91L16.83,14.58L19.95,17.7C20.35,18.1 20.35,18.73 19.96,19.12Z",
        ["Templar"] = "M12,2L4,5.5V11C4,16.1 7.4,20.8 12,22C16.6,20.8 20,16.1 20,11V5.5L12,2M12,5.1L17,7.3V11C17,14.6 14.8,17.9 12,19C9.2,17.9 7,14.6 7,11V7.3L12,5.1Z",
        ["Assassin"] = "M19.5,3.5L18,2L10,10L8.5,8.5L7,10L9.25,12.25L4,17.5V20H6.5L11.75,14.75L14,17L15.5,15.5L14,14L22,6L20.5,4.5L19.5,3.5Z",
        ["Ranger"] = "M17,3H21V7L19.5,5.5L13.5,11.5L15,13L13.6,14.4L12.1,12.9L6.5,18.5L5.5,17.5L11.1,11.9L9.6,10.4L11,9L12.5,10.5L18.5,4.5L17,3M4,12A8,8 0 0,1 12,4V6A6,6 0 0,0 6,12C6,13.6 6.6,15 7.6,16.1L6.2,17.5C4.8,16 4,14.1 4,12M12,20A8,8 0 0,0 20,12H18A6,6 0 0,1 12,18C10.4,18 9,17.4 7.9,16.4L6.5,17.8C8,19.2 9.9,20 12,20Z",
        ["Sorcerer"] = "M13.5,1.5C13.5,1.5 14.2,4 14.2,6C14.2,8 12.9,9.5 10.9,9.5C8.9,9.5 7.4,8 7.4,6L7.4,5.6C5.5,7.9 4.4,10.8 4.4,14A7.6,7.6 0 0,0 12,21.6A7.6,7.6 0 0,0 19.6,14C19.6,8.9 17.2,4.4 13.5,1.5M11.7,18.8C10.1,18.8 8.7,17.5 8.7,15.9C8.7,14.4 9.7,13.3 11.4,12.9C13,12.6 14.8,11.8 15.7,10.5C16.1,11.7 16.3,13 16.3,14.3C16.3,16.8 14.2,18.8 11.7,18.8Z",
        ["Spiritmaster"] = "M12,2L14.8,9.2L22,12L14.8,14.8L12,22L9.2,14.8L2,12L9.2,9.2L12,2Z",
        ["Elementalist"] = "M12,2L14.8,9.2L22,12L14.8,14.8L12,22L9.2,14.8L2,12L9.2,9.2L12,2Z",
        ["Cleric"] = "M10,3H14V9H20V13H14V21H10V13H4V9H10V3Z",
        ["Chanter"] = "M12,3A9,9 0 0,0 3,12A9,9 0 0,0 12,21A9,9 0 0,0 21,12A9,9 0 0,0 12,3M12,6A6,6 0 0,1 18,12A6,6 0 0,1 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6M12,9A3,3 0 0,0 9,12A3,3 0 0,0 12,15A3,3 0 0,0 15,12A3,3 0 0,0 12,9Z",
        ["Fighter"] = "M12,2L15,8H21L16.5,12L18.5,18.5L12,15L5.5,18.5L7.5,12L3,8H9L12,2Z",
    };

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var job = value as string;
        if (string.IsNullOrWhiteSpace(job)) return null;

        return Cache.GetOrAdd(job, static j =>
        {
            var customPath = TryFindCustomPng(j);
            if (customPath is not null)
            {
                try { return new Bitmap(customPath); }
                catch { }
            }

            var embedded = TryLoadEmbeddedPng(j);
            if (embedded is not null) return embedded;

            var pathData = ClassPaths.GetValueOrDefault(j) ?? "M12,4L20,12L12,20L4,12Z";
            var brush = new SolidColorBrush(ClassPalette.Of(j)).ToImmutable();
            var drawing = new GeometryDrawing
            {
                Brush = brush,
                Geometry = StreamGeometry.Parse(pathData),
            };
            return new DrawingImage(drawing);
        });
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static Bitmap? TryLoadEmbeddedPng(string job)
    {
        var names = job == "Spiritmaster" ? new[] { "Spiritmaster.png", "Elementalist.png" } : new[] { job + ".png" };
        foreach (var name in names)
        {
            var uri = new Uri($"avares://MyrkgardCompanion/Assets/Classes/{name}");
            if (!AssetLoader.Exists(uri)) continue;
            try
            {
                using var stream = AssetLoader.Open(uri);
                return new Bitmap(stream);
            }
            catch { }
        }
        return null;
    }

    private static string? TryFindCustomPng(string job)
    {
        var names = job == "Spiritmaster" ? new[] { "Spiritmaster.png", "Elementalist.png" } : new[] { job + ".png" };
        var dirs = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "data", "textures", "classes"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "myrkgard-companion", "data", "textures", "classes"),
        };

        foreach (var dir in dirs)
            foreach (var name in names)
            {
                var p = Path.Combine(dir, name);
                if (File.Exists(p)) return p;
            }
        return null;
    }
}

/// <summary>Cores por classe (paleta própria do Myrkgard, harmonizada com o fundo escuro e dourado).</summary>
internal static class ClassPalette
{
    private static readonly Dictionary<string, Color> Colors = new()
    {
        ["Gladiator"] = Color.Parse("#E3964A"),
        ["Templar"] = Color.Parse("#6FA0E8"),
        ["Assassin"] = Color.Parse("#BC78E6"),
        ["Ranger"] = Color.Parse("#5EC882"),
        ["Sorcerer"] = Color.Parse("#6592F5"),
        ["Spiritmaster"] = Color.Parse("#C980F0"),
        ["Elementalist"] = Color.Parse("#C980F0"),
        ["Cleric"] = Color.Parse("#F0D070"),
        ["Chanter"] = Color.Parse("#92D46A"),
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
