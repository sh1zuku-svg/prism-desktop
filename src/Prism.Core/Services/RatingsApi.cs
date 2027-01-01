using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed partial class RatingsApi
{
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, ExternalRatings> _cache = new();
    private long _kpBlockedUntilMs;

    private const string WikidataUa = "PrismDesktop/1.0.0 (https://github.com/sh1zuku-svg/prism-desktop)";

    public RatingsApi(HttpClient http)
    {
        _http = http;
    }

    public async Task<ExternalRatings> FetchRatingsAsync(
        int cardId,
        MediaType mediaType,
        string? imdbId,
        string? initialImdbRating,
        string? initialKpRating,
        CancellationToken ct = default)
    {
        var cacheKey = $"{mediaType.ApiValue()}_{cardId}";
        if (_cache.TryGetValue(cacheKey, out var cached)) return cached;

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (now < Interlocked.Read(ref _kpBlockedUntilMs))
        {
            return new ExternalRatings(initialKpRating, initialImdbRating);
        }

        var kpRating = initialKpRating;
        var imdbRating = initialImdbRating;

        try
        {
            var statement = !string.IsNullOrWhiteSpace(imdbId)
                ? $"haswbstatement:P345={imdbId}"
                : mediaType == MediaType.Tv
                    ? $"haswbstatement:P4983={cardId}"
                    : $"haswbstatement:P4947={cardId}";

            var qId = await LookupWikidataEntityIdAsync(statement, ct);
            if (!string.IsNullOrWhiteSpace(qId))
            {
                var (foundKp, foundImdb) = await ExtractWikidataIdsAsync(qId, ct);
                if (!string.IsNullOrWhiteSpace(foundKp) && string.IsNullOrWhiteSpace(kpRating))
                {
                    using var kpCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    kpCts.CancelAfter(TimeSpan.FromMilliseconds(3000));
                    try
                    {
                        var xml = await _http.GetStringAsync($"https://rating.kinopoisk.ru/{foundKp}.xml", kpCts.Token);
                        var (xmlKp, xmlImdb) = ParseKinopoiskRatingXml(xml);
                        if (!string.IsNullOrWhiteSpace(xmlKp)) kpRating = xmlKp;
                        if (string.IsNullOrWhiteSpace(imdbRating) && !string.IsNullOrWhiteSpace(xmlImdb)) imdbRating = xmlImdb;
                    }
                    catch
                    {
                        Interlocked.Exchange(ref _kpBlockedUntilMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 5 * 60_000L);
                    }
                }
            }
        }
        catch
        {
            // Swallow background rating lookup failure
        }

        var res = new ExternalRatings(kpRating, imdbRating);
        _cache[cacheKey] = res;
        return res;
    }

    private async Task<string?> LookupWikidataEntityIdAsync(string statement, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(3500));
        var url = $"https://www.wikidata.org/w/api.php?action=query&list=search&srsearch={Uri.EscapeDataString(statement)}&srlimit=1&format=json";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(WikidataUa);
        using var resp = await _http.SendAsync(req, cts.Token);
        if (!resp.IsSuccessStatusCode) return null;
        var root = JsonNode.Parse(await resp.Content.ReadAsStringAsync(cts.Token));
        var arr = root?.Obj("query")?.Arr("search");
        return arr is { Count: > 0 } ? arr[0].Str("title") : null;
    }

    private async Task<(string? KpId, string? ImdbId)> ExtractWikidataIdsAsync(string qId, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(3500));
        var url = $"https://www.wikidata.org/w/api.php?action=wbgetentities&ids={Uri.EscapeDataString(qId)}&props=claims&format=json";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(WikidataUa);
        using var resp = await _http.SendAsync(req, cts.Token);
        if (!resp.IsSuccessStatusCode) return (null, null);
        return ParseWikidataIdsFromJson(await resp.Content.ReadAsStringAsync(cts.Token), qId);
    }

    public static (string? KpId, string? ImdbId) ParseWikidataIdsFromJson(string json, string qId)
    {
        try
        {
            var root = JsonNode.Parse(json);
            var claims = root?.Obj("entities")?.Obj(qId)?.Obj("claims");
            var kpId = claims?.Arr("P2603")?.FirstOrDefault()?.Obj("mainsnak")?.Obj("datavalue")?.Str("value");
            var imdbId = claims?.Arr("P345")?.FirstOrDefault()?.Obj("mainsnak")?.Obj("datavalue")?.Str("value");
            return (kpId, imdbId);
        }
        catch
        {
            return (null, null);
        }
    }

    public static (string? KpRating, string? ImdbRating) ParseKinopoiskRatingXml(string xml)
    {
        string? ParseTag(Regex re)
        {
            var m = re.Match(xml);
            if (!m.Success) return null;
            if (double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var val) && val > 0.0)
                return val.ToString("0.0", CultureInfo.InvariantCulture);
            return null;
        }

        return (ParseTag(KpTagRegex()), ParseTag(ImdbTagRegex()));
    }

    [GeneratedRegex(@"<kp_rating[^>]*>([0-9]+(?:\.[0-9]+)?)</kp_rating>")]
    private static partial Regex KpTagRegex();

    [GeneratedRegex(@"<imdb_rating[^>]*>([0-9]+(?:\.[0-9]+)?)</imdb_rating>")]
    private static partial Regex ImdbTagRegex();
}
