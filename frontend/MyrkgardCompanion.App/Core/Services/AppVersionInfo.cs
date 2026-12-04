using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace MyrkgardCompanion.App.Core.Services;

/// <summary>Informações sobre a última release publicada no GitHub.</summary>
public sealed record GitHubReleaseInfo(string TagName, string HtmlUrl, bool IsNewerThanCurrent);

/// <summary>
/// Resolve a versão embutida no executável (injetada automaticamente a partir da tag de release no CI)
/// e consulta de forma assíncrona a última release oficial do repositório no GitHub.
/// </summary>
public static class AppVersionInfo
{
    public const string ReleasesPageUrl = "https://github.com/tlsilva89/myrkgard-companion/releases";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/tlsilva89/myrkgard-companion/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>Versão atual sem prefixo 'v' e sem metadados '+sha' (ex.: "1.0.0").</summary>
    public static string CurrentRaw { get; } = ReadEmbeddedVersion(typeof(AppVersionInfo).Assembly);

    /// <summary>Versão atual formatada para exibição na UI (ex.: "v1.0.0").</summary>
    public static string CurrentDisplay => FormatTag(CurrentRaw);

    public static string ReadEmbeddedVersion(Assembly assembly)
    {
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var clean = Normalize(info);
            if (!string.IsNullOrEmpty(clean)) return clean;
        }

        var v = assembly.GetName().Version;
        return v is not null ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "1.0.0";
    }

    public static string FormatTag(string raw)
    {
        var clean = Normalize(raw);
        return string.IsNullOrEmpty(clean) ? "v1.0.0" : $"v{clean}";
    }

    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        var plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        return s.Trim();
    }

    /// <summary>
    /// Compara duas versões semânticas (ex.: "1.0.0" vs "1.0.1" ou "1.0.0-beta.1").
    /// Retorna negativo se <paramref name="a"/> &lt; <paramref name="b"/>, 0 se iguais, positivo se maior.
    /// </summary>
    public static int CompareSemVer(string a, string b)
    {
        var (aNums, aPre) = SplitSemVer(Normalize(a));
        var (bNums, bPre) = SplitSemVer(Normalize(b));

        for (var i = 0; i < 3; i++)
        {
            var cmp = aNums[i].CompareTo(bNums[i]);
            if (cmp != 0) return cmp;
        }

        // Release estável (sem sufixo) > pré-release (com sufixo)
        if (string.IsNullOrEmpty(aPre) && !string.IsNullOrEmpty(bPre)) return 1;
        if (!string.IsNullOrEmpty(aPre) && string.IsNullOrEmpty(bPre)) return -1;
        return string.Compare(aPre, bPre, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Consulta a API pública de Releases do GitHub (melhor esforço, timeout curto, nunca lança exceção).
    /// </summary>
    public static async Task<GitHubReleaseInfo?> FetchLatestReleaseAsync(CancellationToken ct = default)
    {
        try
        {
            var url = Environment.GetEnvironmentVariable("MYRKGARD_RELEASES_API_URL");
            if (string.IsNullOrWhiteSpace(url)) url = LatestReleaseApiUrl;

            using var resp = await Http.GetAsync(url, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag)) return null;

            var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(htmlUrl)) htmlUrl = ReleasesPageUrl;

            var isNewer = CompareSemVer(CurrentRaw, tag) < 0;
            return new GitHubReleaseInfo(FormatTag(tag), htmlUrl, isNewer);
        }
        catch
        {
            return null;
        }
    }

    private static (int[] Numbers, string PreRelease) SplitSemVer(string version)
    {
        var dash = version.IndexOf('-');
        var core = dash >= 0 ? version[..dash] : version;
        var pre = dash >= 0 ? version[(dash + 1)..] : string.Empty;

        var parts = core.Split('.');
        var nums = new int[3];
        for (var i = 0; i < Math.Min(3, parts.Length); i++)
            int.TryParse(parts[i], out nums[i]);

        return (nums, pre);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MyrkgardCompanion", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
