using System.Collections.Concurrent;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AionFlex.Linux.App.Views;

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

/// <summary>Cor da barra por classe (paleta própria do port; tons sobre o fundo #0A0D14).</summary>
public sealed class ClassBarBrushConverter : IValueConverter
{
    private static readonly Dictionary<string, IBrush> Brushes = new()
    {
        ["Gladiator"] = Brush("#C8823C"),
        ["Templar"] = Brush("#5A8FD8"),
        ["Assassin"] = Brush("#A35BD1"),
        ["Ranger"] = Brush("#4FB06F"),
        ["Sorcerer"] = Brush("#4C7FE0"),
        ["Elementalist"] = Brush("#3BB7C4"),
        ["Cleric"] = Brush("#E0C25A"),
        ["Chanter"] = Brush("#7DC25A"),
        ["Fighter"] = Brush("#D0584A"),
    };

    private static readonly IBrush Fallback = Brush("#CBA135");

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string job && Brushes.TryGetValue(job, out var b) ? b : Fallback;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex), 0.55).ToImmutable();
}
