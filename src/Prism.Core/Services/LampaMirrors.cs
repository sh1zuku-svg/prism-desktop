using Prism.Core.Data;

namespace Prism.Core.Services;

public sealed record MirrorCheckResult(string Domain, int Score, long LatencyMs);

public sealed class LampaMirrors
{
    public static readonly string[] DefaultMirrors =
    {
        "cub.best", "cub.black", "durex.monster", "cubnotrip.top"
    };

    private readonly HttpClient _http;
    private readonly SettingsRepository _settingsRepo;

    public LampaMirrors(HttpClient http, SettingsRepository settingsRepo)
    {
        _http = http;
        _settingsRepo = settingsRepo;
    }

    public string ActiveDomain()
    {
        var d = _settingsRepo.CurrentSettings.CubDomain.Trim()
            .Replace("https://", "", StringComparison.OrdinalIgnoreCase)
            .Replace("http://", "", StringComparison.OrdinalIgnoreCase)
            .TrimEnd('/');
        return string.IsNullOrWhiteSpace(d) ? "cub.best" : d;
    }

    public IReadOnlyList<string> AllCandidateDomains()
    {
        return DefaultMirrors
            .Concat(_settingsRepo.CurrentSettings.CustomCubMirrors.Select(m =>
                m.Trim()
                    .Replace("https://", "", StringComparison.OrdinalIgnoreCase)
                    .Replace("http://", "", StringComparison.OrdinalIgnoreCase)
                    .TrimEnd('/')))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<MirrorCheckResult> CheckMirrorAsync(string domain, CancellationToken ct = default)
    {
        var start = Environment.TickCount64;
        var score = 0;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(7));

            var token16 = RandomAlphaNum(16);
            using var content1 = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", token16) });
            using var resp1 = await _http.PostAsync($"https://{domain}/api/checker", content1, cts.Token);
            var body1 = await resp1.Content.ReadAsStringAsync(cts.Token);
            if (!resp1.IsSuccessStatusCode || !body1.Contains(token16, StringComparison.Ordinal))
                return new MirrorCheckResult(domain, 0, Environment.TickCount64 - start);
            score += 1;

            var token32k = RandomAlphaNum(32000);
            using var content2 = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", token32k) });
            using var resp2 = await _http.PostAsync($"https://{domain}/api/checker", content2, cts.Token);
            var body2 = await resp2.Content.ReadAsStringAsync(cts.Token);
            if (resp2.IsSuccessStatusCode && body2.Contains(token32k, StringComparison.Ordinal)) score += 2;

            using var resp3 = await _http.GetAsync($"https://tmdb.{domain}/?sort=releases&results=5&page=1", cts.Token);
            var body3 = await resp3.Content.ReadAsStringAsync(cts.Token);
            if (resp3.IsSuccessStatusCode && body3.Contains("\"results\"", StringComparison.Ordinal)) score += 1;
        }
        catch
        {
            score = 0;
        }

        return new MirrorCheckResult(domain, score, Environment.TickCount64 - start);
    }

    private static string RandomAlphaNum(int len)
    {
        const string chars = "abcdefghijklmnopqrstuvwxyz0123456789";
        var arr = new char[len];
        for (var i = 0; i < len; i++) arr[i] = chars[Random.Shared.Next(chars.Length)];
        return new string(arr);
    }
}
