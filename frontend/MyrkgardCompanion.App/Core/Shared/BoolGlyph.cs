using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MyrkgardCompanion.App.Core.Shared;

/// <summary>Conversores pequenos de bool usados pelas janelas.</summary>
public static class BoolGlyph
{
    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex)).ToImmutable();

    // Selo de modo: verde = ao vivo, azul = demonstração
    public static readonly IValueConverter ModeDot =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#FF5B9BFF") : B("#FF3DFF8A"));
    public static readonly IValueConverter ModePill =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#1F5B9BFF") : B("#1F3DFF8A"));
    public static readonly IValueConverter ModeStroke =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#665B9BFF") : B("#663DFF8A"));
    public static readonly IValueConverter ModeText =
        new FuncValueConverter<bool, IBrush>(demo => demo ? B("#FFB9D3FF") : B("#FFB8FFD2"));

    public static readonly IValueConverter StatusBrush =
        new FuncValueConverter<bool, IBrush>(error => error ? B("#FFE86A78") : B("#66E3C98C"));

    public static readonly IValueConverter DeltaBrush =
        new FuncValueConverter<bool, IBrush>(positive => positive ? B("#FF6BFFA8") : B("#FFFF8A92"));
}

/// <summary>Caminho de arquivo (ícone de skill) → Bitmap, com cache.</summary>
public sealed class PathToBitmapConverter : IValueConverter
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Avalonia.Media.Imaging.Bitmap?> Cache = new();

    public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        if (value is not string path || path.Length == 0) return null;
        return Cache.GetOrAdd(path, static p =>
        {
            try { return File.Exists(p) ? new Avalonia.Media.Imaging.Bitmap(p) : null; }
            catch { return null; }
        });
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Severidade da mecânica → cor do banner (Wipe = vermelho, Esquiva = âmbar).</summary>
public static class BannerBrush
{
    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex)).ToImmutable();

    public static readonly IValueConverter WipeFill =
        new FuncValueConverter<bool, IBrush>(wipe => wipe ? B("#33E23B4E") : B("#2EE9A23B"));
    public static readonly IValueConverter WipeStroke =
        new FuncValueConverter<bool, IBrush>(wipe => wipe ? B("#CCE23B4E") : B("#CCE9A23B"));
    public static readonly IValueConverter WipeText =
        new FuncValueConverter<bool, IBrush>(wipe => wipe ? B("#FFFF9AA6") : B("#FFF4C877"));

    /// <summary>Tom do enrage → cor (Neutral/Locked cinza, OnTrack verde, Tight âmbar, TooSlow/Enraged vermelho).</summary>
    public static readonly IValueConverter EnrageText =
        new FuncValueConverter<string, IBrush>(tone => tone switch
        {
            "OnTrack" => B("#FF6BFFA8"),
            "Tight" or "Warning" => B("#FFF4C877"),
            "TooSlow" or "Critical" => B("#FFFF8A92"),
            "Enraged" => B("#FFFF5A67"),
            "Locked" => B("#FF9A8F7A"),
            _ => B("#FFCBBDA0"),
        });
    /// <summary>Rift: aberta = azul brilhante, contagem = azul suave.</summary>
    public static readonly IValueConverter RiftText =
        new FuncValueConverter<bool, IBrush>(open => open ? B("#FF7FC3FF") : B("#FF9FCBFF"));
    public static readonly IValueConverter RiftFill =
        new FuncValueConverter<bool, IBrush>(open => open ? B("#2E5B9BFF") : B("#1A5B9BFF"));
    public static readonly IValueConverter RiftStroke =
        new FuncValueConverter<bool, IBrush>(open => open ? B("#CC5B9BFF") : B("#665B9BFF"));

    public static readonly IValueConverter EnrageFill =
        new FuncValueConverter<string, IBrush>(tone => tone switch
        {
            "OnTrack" => B("#2229FF6F"),
            "Tight" or "Warning" => B("#22E9A23B"),
            "TooSlow" or "Critical" or "Enraged" => B("#22E23B4E"),
            _ => B("#18FFFFFF"),
        });
}

/// <summary>Cor por tipo de evento (Rift/Siege/AbyssBoss/FieldBoss/ShugoFesta/Invasion).</summary>
public sealed class EventKindBrushConverter : IValueConverter
{
    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex)).ToImmutable();

    public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        (value as string) switch
        {
            "Rift" => B("#FF5B9BFF"),
            "Siege" => B("#FFE23B4E"),
            "AbyssBoss" => B("#FFB06BDB"),
            "FieldBoss" => B("#FFE9C46A"),
            "ShugoFesta" => B("#FF6BD4A4"),
            "Invasion" => B("#FFE9A23B"),
            _ => B("#FF8B949E"),
        };

    public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Pets: o que você não tem aparece apagado.</summary>
public static class PetOpacity
{
    public static readonly IValueConverter ByOwned = new FuncValueConverter<bool, double>(owned => owned ? 1.0 : 0.35);
    public static readonly IValueConverter NameBrush = new FuncValueConverter<bool, IBrush>(owned =>
        new SolidColorBrush(Color.Parse(owned ? "#FFFFF6DA" : "#80E3C98C")).ToImmutable());
}
