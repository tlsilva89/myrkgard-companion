using System.Net.Http.Json;
using System.Text.Json.Serialization;
using AionFlex.Core.Models;
using Microsoft.Extensions.Logging;

namespace AionFlex.Linux.Hosting;

/// <summary>Um evento da agenda pública (Shugo, chefes do Abismo, cerco, Fenda, resets…).</summary>
public sealed record KiskTimer(string Name, string? Details, DateTimeOffset At, string Kind)
{
    public TimeSpan In => At - DateTimeOffset.Now;

    /// <summary>Categoria para cor/ícone, deduzida do nome.</summary>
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

/// <summary>
/// Agenda de eventos do AION 2 vinda do proxy público do próprio usuário
/// (projeto Myrkgard-Aion2 → Cloudflare Worker → kisk.app).
///
/// Fonte escolhida de propósito: é um serviço nosso/público, com horários absolutos em ISO, e não depende
/// de nenhum recurso pago de outro app. Cobre Shugo, chefes do Abismo, cerco, Fenda, resets e arena.
/// Endpoint: {base}/api/v1/timers/{região}, com região em la | nae | naw | eu | as.
/// </summary>
public sealed class KiskTimersService : IDisposable
{
    public const string DefaultBaseUrl = "https://myrkgard-kisk-proxy.tlsilva89.workers.dev";
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(90);

    private readonly HttpClient _http;
    private readonly ILogger<KiskTimersService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (KiskTimers Data, DateTimeOffset At)> _cache = new();

    public KiskTimersService(ILogger<KiskTimersService> logger, HttpClient? http = null)
    {
        _logger = logger;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        if (!_http.DefaultRequestHeaders.Contains("User-Agent"))
            _http.DefaultRequestHeaders.Add("User-Agent", "Myrkgard/1.0");
        BaseUrl = Environment.GetEnvironmentVariable("MYRKGARD_TIMERS_URL") ?? DefaultBaseUrl;
    }

    public string BaseUrl { get; }

    /// <summary>Região do jogo → código da agenda. Null quando a agenda não cobre (TW/KR).</summary>
    public static string? RegionCode(GameRegion region) => region switch
    {
        GameRegion.LA => "la",
        GameRegion.NA => "nae",
        GameRegion.NAW => "naw",
        GameRegion.EU => "eu",
        GameRegion.AS => "as",
        _ => null,
    };

    /// <summary>Último resultado em cache, sem rede. Para quem roda em laço curto (overlay).</summary>
    public KiskTimers Latest(GameRegion region)
    {
        var code = RegionCode(region);
        if (code is null) return KiskTimers.Empty;
        lock (_cache) return _cache.TryGetValue(code, out var hit) ? hit.Data : KiskTimers.Empty;
    }

    /// <summary>Dispara uma atualização em segundo plano se o cache estiver velho.</summary>
    public void RefreshInBackground(GameRegion region)
    {
        var code = RegionCode(region);
        if (code is null) return;
        lock (_cache)
        {
            if (_cache.TryGetValue(code, out var hit) && DateTimeOffset.UtcNow - hit.At < CacheFor) return;
        }
        _ = Task.Run(() => GetAsync(region));
    }

    /// <summary>Busca (com cache). Nunca lança: em falha devolve o último bom, ou vazio.</summary>
    public async Task<KiskTimers> GetAsync(GameRegion region, CancellationToken ct = default)
    {
        var code = RegionCode(region);
        if (code is null) return KiskTimers.Empty;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_cache)
            {
                if (_cache.TryGetValue(code, out var hit) && DateTimeOffset.UtcNow - hit.At < CacheFor)
                    return hit.Data;
            }

            var dto = await _http.GetFromJsonAsync<TimersDto>($"{BaseUrl}/api/v1/timers/{code}", ct)
                .ConfigureAwait(false);

            var data = dto is null ? KiskTimers.Empty : new KiskTimers(
                code, Map(dto.OnNow, "active"), Map(dto.Upcoming, "upcoming"), Map(dto.Weekly, "weekly"),
                DateTimeOffset.UtcNow);

            lock (_cache) _cache[code] = (data, DateTimeOffset.UtcNow);
            return data;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Agenda de eventos indisponível ({Region})", code);
            lock (_cache) return _cache.TryGetValue(code, out var old) ? old.Data : KiskTimers.Empty;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static IReadOnlyList<KiskTimer> Map(List<TimerItemDto>? items, string kind) =>
        items is null
            ? Array.Empty<KiskTimer>()
            : items.Where(i => !string.IsNullOrWhiteSpace(i.Name) && i.AtIso is not null)
                .Select(i => new KiskTimer(i.Name!, i.Details,
                    DateTimeOffset.TryParse(i.AtIso, out var at) ? at.ToLocalTime() : DateTimeOffset.Now, kind))
                .OrderBy(i => i.At)
                .ToList();

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }

    private sealed class TimersDto
    {
        [JsonPropertyName("onNow")] public List<TimerItemDto>? OnNow { get; set; }
        [JsonPropertyName("upcoming")] public List<TimerItemDto>? Upcoming { get; set; }
        [JsonPropertyName("weekly")] public List<TimerItemDto>? Weekly { get; set; }
    }

    private sealed class TimerItemDto
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("details")] public string? Details { get; set; }
        [JsonPropertyName("atIso")] public string? AtIso { get; set; }
    }
}
