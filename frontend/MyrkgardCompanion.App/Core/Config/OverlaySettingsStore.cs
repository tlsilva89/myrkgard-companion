using System.Text.Json;

namespace MyrkgardCompanion.App.Core.Config;

/// <summary>Preferências do overlay (equivale ao "posição e tamanho salvos automaticamente" do original).</summary>
public sealed class OverlaySettings
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Width { get; set; } = 360;
    public double Height { get; set; } = 250;
    public bool Locked { get; set; }
    /// <summary>0,3 a 1,0 — mesma faixa do original (30% a 100%).</summary>
    public double Opacity { get; set; } = 1.0;
    public bool BossOnly { get; set; }
    /// <summary>Região do jogo para a agenda de eventos (TW/KR/NA/EU/NAW/LA/AS). Padrão LA (Global · América do Sul).</summary>
    public string Region { get; set; } = "LA";
    public bool RiftAlertEnabled { get; set; } = true;
    /// <summary>Minutos de antecedência do alerta de rift (1–60).</summary>
    public int RiftAlertMinutes { get; set; } = 10;
    /// <summary>Idioma dos nomes de skills e classes: English, Korean, Chinese.</summary>
    public string Language { get; set; } = "English";
    /// <summary>Esconder os overlays quando o jogo não está em foco (Alt+Tab).</summary>
    public bool HideWhenUnfocused { get; set; } = true;
}

/// <summary>Lê/grava ~/.config/myrkgard/overlay.json (XDG_CONFIG_HOME respeitado).</summary>
public sealed class OverlaySettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _path;

    public OverlaySettingsStore()
    {
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrEmpty(config))
            config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        _path = Path.Combine(config, "myrkgard", "overlay.json");
    }

    public OverlaySettings Current { get; private set; } = new();

    public OverlaySettings Load()
    {
        try
        {
            if (File.Exists(_path))
                Current = JsonSerializer.Deserialize<OverlaySettings>(File.ReadAllText(_path)) ?? new OverlaySettings();
        }
        catch
        {
            Current = new OverlaySettings(); // arquivo corrompido: volta ao padrão
        }
        Current.Opacity = Math.Clamp(Current.Opacity, 0.3, 1.0);
        return Current;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Json));
            File.Move(tmp, _path, overwrite: true);
        }
        catch
        {
            // preferências são best-effort; nunca derrubar o overlay por isso
        }
    }
}
