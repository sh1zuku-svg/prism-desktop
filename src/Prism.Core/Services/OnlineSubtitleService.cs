using System.Text.Json.Nodes;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed record OnlineSubtitleItem(
    string Id,
    string DisplayName,
    string Language,
    string Format,
    string DownloadUrl,
    bool IsHearingImpaired);

/// <summary>
/// Searches and downloads external subtitles by TMDB ID via public Wyzie Subs API (no API key required).
/// </summary>
public sealed class OnlineSubtitleService
{
    private readonly HttpClient _http;

    public OnlineSubtitleService(HttpClient http) => _http = http;

    public async Task<IReadOnlyList<OnlineSubtitleItem>> SearchAsync(
        int tmdbId,
        MediaType mediaType,
        int season = 0,
        int episode = 0,
        CancellationToken ct = default)
    {
        if (tmdbId <= 0) return Array.Empty<OnlineSubtitleItem>();

        var url = mediaType == MediaType.Tv && season > 0 && episode > 0
            ? $"https://sub.wyzie.ru/search?id={tmdbId}&season={season}&episode={episode}"
            : $"https://sub.wyzie.ru/search?id={tmdbId}";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "Prism/1.1");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return Array.Empty<OnlineSubtitleItem>();

            var json = await resp.Content.ReadAsStringAsync(ct);
            var arr = JsonNode.Parse(json) as JsonArray;
            if (arr is null) return Array.Empty<OnlineSubtitleItem>();

            var results = new List<OnlineSubtitleItem>(arr.Count);
            foreach (var node in arr)
            {
                if (node is not JsonObject obj) continue;
                var subUrl = obj["url"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(subUrl)) continue;
                var lang = obj["language"]?.GetValue<string>() ?? "";
                var display = obj["display"]?.GetValue<string>() ?? lang;
                var format = obj["format"]?.GetValue<string>() ?? "srt";
                var id = obj["id"]?.ToString() ?? subUrl.GetHashCode().ToString();
                var hi = obj["isHearingImpaired"]?.GetValue<bool>() ?? false;

                results.Add(new OnlineSubtitleItem(id, display, lang, format, subUrl, hi));
            }

            // Prioritize Russian, Ukrainian, English
            return results
                .OrderBy(r => LangPriority(r.Language))
                .ThenBy(r => r.IsHearingImpaired ? 1 : 0)
                .ToList();
        }
        catch
        {
            return Array.Empty<OnlineSubtitleItem>();
        }
    }

    public async Task<string?> DownloadToTempAsync(OnlineSubtitleItem sub, CancellationToken ct = default)
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "prism_subs");
            Directory.CreateDirectory(dir);
            var ext = string.IsNullOrWhiteSpace(sub.Format) ? "srt" : sub.Format.TrimStart('.');
            var safeId = new string(sub.Id.Where(char.IsLetterOrDigit).ToArray());
            if (string.IsNullOrEmpty(safeId)) safeId = Guid.NewGuid().ToString("N")[..8];
            var path = Path.Combine(dir, $"sub_{safeId}.{ext}");

            var bytes = await _http.GetByteArrayAsync(sub.DownloadUrl, ct);
            await File.WriteAllBytesAsync(path, bytes, ct);
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static int LangPriority(string lang) => lang.ToLowerInvariant() switch
    {
        "ru" or "rus" => 0,
        "uk" or "ukr" => 1,
        "en" or "eng" => 2,
        _ => 3
    };
}
