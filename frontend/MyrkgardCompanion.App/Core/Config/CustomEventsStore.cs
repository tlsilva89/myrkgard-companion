using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyrkgardCompanion.App.Core.Config;

/// <summary>
/// Um evento da agenda do Myrkgard. A agenda é NOSSA: o usuário cadastra os horários que conhece
/// (Shugo, chefe do Abismo, cubo oculto, cerco…). Horários em hora local.
/// </summary>
public sealed class CustomEvent
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    /// <summary>Cor/categoria: Shugo, AbyssBoss, Cube, Siege, Invasion, FieldBoss, Custom.</summary>
    public string Kind { get; set; } = "Custom";
    /// <summary>Dias da semana; vazio = todos os dias.</summary>
    public List<DayOfWeek> Days { get; set; } = new();
    /// <summary>Horários locais no formato HH:mm.</summary>
    public List<string> Times { get; set; } = new();
    /// <summary>Minutos de antecedência do aviso.</summary>
    public int LeadMinutes { get; set; } = 10;
    public bool Enabled { get; set; } = true;

    /// <summary>Próxima ocorrência a partir de agora, ou null se não houver horário válido.</summary>
    public DateTime? NextOccurrence(DateTime now)
    {
        DateTime? best = null;
        foreach (var raw in Times)
        {
            if (!TimeOnly.TryParseExact(raw.Trim(), "HH\\:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var time))
                continue;

            // Procura nos próximos 8 dias (cobre qualquer combinação de dias da semana)
            for (var d = 0; d <= 8; d++)
            {
                var day = now.Date.AddDays(d);
                if (Days.Count > 0 && !Days.Contains(day.DayOfWeek)) continue;
                var candidate = day.Add(time.ToTimeSpan());
                if (candidate <= now) continue;
                if (best is null || candidate < best) best = candidate;
                break;
            }
        }
        return best;
    }
}

/// <summary>Lê/grava ~/.config/myrkgard/events.json — a agenda própria do Myrkgard.</summary>
public sealed class CustomEventsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public CustomEventsStore()
    {
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrEmpty(config))
            config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        _path = Path.Combine(config, "myrkgard", "events.json");
        Load();
    }

    public List<CustomEvent> Events { get; private set; } = new();

    public void Load()
    {
        try
        {
            Events = File.Exists(_path)
                ? JsonSerializer.Deserialize<List<CustomEvent>>(File.ReadAllText(_path), Json) ?? new()
                : new();
        }
        catch
        {
            Events = new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Events, Json));
            File.Move(tmp, _path, overwrite: true);
        }
        catch
        {
            // best-effort: a agenda não pode derrubar o app
        }
    }

    /// <summary>Próximo evento a avisar (dentro da antecedência dele), com os minutos restantes.</summary>
    public (CustomEvent Event, DateTime At, TimeSpan In)? NextAlert(DateTime now)
    {
        (CustomEvent, DateTime, TimeSpan)? best = null;
        foreach (var e in Events.Where(e => e.Enabled))
        {
            if (e.NextOccurrence(now) is not { } at) continue;
            var left = at - now;
            if (left.TotalMinutes > e.LeadMinutes) continue;
            if (best is null || left < best.Value.Item3) best = (e, at, left);
        }
        return best;
    }

    /// <summary>Todas as próximas ocorrências, ordenadas (para a lista da janela de Eventos).</summary>
    public IReadOnlyList<(CustomEvent Event, DateTime At, TimeSpan In)> Upcoming(DateTime now, int max = 40) =>
        Events.Where(e => e.Enabled)
            .Select(e => (Event: e, At: e.NextOccurrence(now)))
            .Where(t => t.At is not null)
            .Select(t => (t.Event, At: t.At!.Value, In: t.At!.Value - now))
            .OrderBy(t => t.In)
            .Take(max)
            .ToList();
}
