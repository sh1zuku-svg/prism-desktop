using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Prism.Core.Data;
using Prism.Core.I18n;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed partial class TorrentParserClient
{
    public const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    public static IReadOnlyList<TorrentPreset> JackettPresets => new TorrentPreset[]
    {
        new("jacred_combo", L10n.T("JacRed Комбо", "JacRed Комбо", "JacRed Combo"), L10n.T("jac-red.ru + jac.red (без ключа)", "jac-red.ru + jac.red (без ключа)", "jac-red.ru + jac.red (no key)"), "https://jac-red.ru", "", "https://jac.red", "", LinkUseMode.Both),
        new("jac_red_ru", "jac-red.ru", L10n.T("Популярный публичный JacRed", "Популярний публічний JacRed", "Popular public JacRed"), "https://jac-red.ru", ""),
        new("jac_red", "jac.red", L10n.T("Зеркало JacRed", "Дзеркало JacRed", "JacRed mirror"), "https://jac.red", ""),
        new("viewbox", "ViewBox JacRed", L10n.T("Требует ключ viewbox", "Потребує ключ viewbox", "Requires viewbox key"), "https://jacred.viewbox.dev", "viewbox"),
        new("jacred_pro", "jacred.pro", L10n.T("Резервный JacRed", "Резервний JacRed", "Backup JacRed"), "https://jacred.pro", ""),
        new("local_jackett", L10n.T("Локальный Jackett", "Локальний Jackett", "Local Jackett"), "http://192.168.1.100:9117", "http://192.168.1.100:9117", "")
    };

    private readonly HttpClient _http;
    private readonly SettingsRepository _settingsRepo;
    private readonly PrismDatabase _db;

    public abstract record SearchOutcome
    {
        public sealed record Success(IReadOnlyList<TorrentResult> Results) : SearchOutcome;
        public sealed record Error(string Message) : SearchOutcome;
    }

    public TorrentParserClient(HttpClient http, SettingsRepository settingsRepo, PrismDatabase db)
    {
        _http = http;
        _settingsRepo = settingsRepo;
        _db = db;
    }

    public async Task<SearchOutcome> SearchAsync(string query, MediaItem? movie = null, bool clarification = false, CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var viewed = await _db.GetViewedTorrentHashesAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(s.ParserTimeoutSeconds, 10)));

        return s.ParserType switch
        {
            ParserType.Jackett => await SearchJackettAsync(query, movie, clarification, s, viewed, cts.Token),
            ParserType.Prowlarr => await SearchProwlarrAsync(query, movie, clarification, s, viewed, cts.Token),
            ParserType.TorrServer => await SearchTorrServerAsync(query, s, viewed, cts.Token),
            _ => new SearchOutcome.Error(L10n.T("Неизвестный парсер", "Невідомий парсер", "Unknown parser"))
        };
    }

    private async Task<SearchOutcome> SearchJackettAsync(
        string query, MediaItem? movie, bool clarification, AppSettings s, HashSet<string> viewed, CancellationToken ct)
    {
        var endpoints = CollectLinks(s.JackettUrl, s.JackettKey, s.JackettUrlTwo, s.JackettKeyTwo, s.ParserUseLink);
        if (endpoints.Count == 0) return new SearchOutcome.Error(L10n.T("Укажите URL Jackett/JacRed в настройках", "Вкажіть URL Jackett/JacRed у налаштуваннях", "Specify Jackett/JacRed URL in Settings"));

        var all = new List<TorrentResult>();
        string? lastErr = null;
        foreach (var (baseUrl, key) in endpoints)
        {
            var res = await QueryJackettEndpointAsync(baseUrl, key, query, movie, clarification, s.JackettHealthyOnly, viewed, ct);
            if (res is SearchOutcome.Success ok) all.AddRange(ok.Results);
            else if (res is SearchOutcome.Error err) lastErr = err.Message;
        }

        if (all.Count > 0) return new SearchOutcome.Success(all.DistinctBy(x => x.Hash).ToList());
        return lastErr is not null ? new SearchOutcome.Error(lastErr) : new SearchOutcome.Success(Array.Empty<TorrentResult>());
    }

    private async Task<SearchOutcome> QueryJackettEndpointAsync(
        string baseUrl, string apiKey, string query, MediaItem? movie, bool clarification, bool healthyOnly, HashSet<string> viewed, CancellationToken ct)
    {
        async Task<SearchOutcome> DoRequest(string urlBase, string indexer)
        {
            var sb = new StringBuilder($"{urlBase}/api/v2.0/indexers/{indexer}/results?apikey={Uri.EscapeDataString(apiKey)}&Query={Uri.EscapeDataString(query.Trim())}");
            if (movie is not null)
            {
                if (!clarification)
                {
                    sb.Append($"&title={Uri.EscapeDataString(movie.Title)}");
                    if (!string.IsNullOrWhiteSpace(movie.OriginalTitle))
                        sb.Append($"&title_original={Uri.EscapeDataString(movie.OriginalTitle)}");
                }
                if (movie.Year.Length == 4) sb.Append($"&year={movie.Year}");
                sb.Append($"&is_serial={(movie.MediaType == MediaType.Tv ? 2 : 1)}");
                if (!clarification) sb.Append($"&Category[]={(movie.MediaType == MediaType.Tv ? 5000 : 2000)}");
            }

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, sb.ToString());
                req.Headers.UserAgent.ParseAdd(BrowserUserAgent);
                req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                req.Headers.TryAddWithoutValidation("Accept-Language", "ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7");
                using var resp = await _http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode) return new SearchOutcome.Error($"Jackett HTTP {(int)resp.StatusCode}");
                var json = await resp.Content.ReadAsStringAsync(ct);
                var arr = JsonNode.Parse(json)?.Arr("Results");
                if (arr is null) return new SearchOutcome.Success(Array.Empty<TorrentResult>());

                var results = new List<TorrentResult>();
                foreach (var r in arr)
                {
                    if (r is null) continue;
                    var title = r.Str("Title") ?? "";
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    var magnet = r.Str("MagnetUri") ?? "";
                    var link = r.Str("Link") ?? "";
                    var size = r.Long("Size") ?? 0L;
                    var tracker = r.Str("Tracker") ?? "";
                    var hash = ExtractOrBuildHash(magnet, link, title, size, tracker);
                    var date = (r.Str("PublishDate") ?? "");
                    if (date.Length > 10) date = date[..10];
                    results.Add(new TorrentResult
                    {
                        Title = title,
                        Tracker = tracker,
                        SizeBytes = size,
                        SizeFormatted = TorrentTitleParser.FormatBytes(size),
                        Seeders = r.Int("Seeders") ?? 0,
                        Peers = r.Int("Peers") ?? 0,
                        MagnetUri = magnet,
                        Link = link,
                        PublishDateText = date,
                        Hash = hash,
                        Viewed = viewed.Contains(hash),
                        Parsed = TorrentTitleParser.Parse(title)
                    });
                }
                return new SearchOutcome.Success(results);
            }
            catch (Exception ex)
            {
                return new SearchOutcome.Error(ex.Message);
            }
        }

        var idx = healthyOnly ? "status:healthy" : "all";
        var outcome = await DoRequest(baseUrl, idx);
        if (healthyOnly && (outcome is SearchOutcome.Error || (outcome is SearchOutcome.Success s0 && s0.Results.Count == 0)))
        {
            outcome = await DoRequest(baseUrl, "all");
        }

        if (outcome is SearchOutcome.Error && !IsLocalHost(baseUrl))
        {
            var alt = baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? "http://" + baseUrl["https://".Length..]
                : "https://" + baseUrl["http://".Length..];
            var altOutcome = await DoRequest(alt, idx);
            if (altOutcome is SearchOutcome.Success) return altOutcome;
        }
        return outcome;
    }

    private async Task<SearchOutcome> SearchProwlarrAsync(
        string query, MediaItem? movie, bool clarification, AppSettings s, HashSet<string> viewed, CancellationToken ct)
    {
        var endpoints = CollectLinks(s.ProwlarrUrl, s.ProwlarrKey, s.ProwlarrUrlTwo, s.ProwlarrKeyTwo, s.ParserUseLink);
        if (endpoints.Count == 0) return new SearchOutcome.Error(L10n.T("Укажите URL Prowlarr в настройках", "Вкажіть URL Prowlarr у налаштуваннях", "Specify Prowlarr URL in Settings"));

        var all = new List<TorrentResult>();
        string? lastErr = null;
        var type = !clarification && movie?.MediaType == MediaType.Tv ? "tvsearch" : "search";
        var cat = !clarification && movie is not null ? $"&categories={(movie.MediaType == MediaType.Tv ? 5000 : 2000)}" : "";

        foreach (var (baseUrl, key) in endpoints)
        {
            var url = $"{baseUrl}/api/v1/search?apikey={Uri.EscapeDataString(key)}&query={Uri.EscapeDataString(query.Trim())}&type={type}{cat}";
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.UserAgent.ParseAdd(BrowserUserAgent);
                req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                req.Headers.TryAddWithoutValidation("Accept-Language", "ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7");
                using var resp = await _http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode) { lastErr = $"Prowlarr HTTP {(int)resp.StatusCode}"; continue; }
                var arr = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonArray;
                if (arr is null) continue;
                foreach (var r in arr)
                {
                    if (r is null || !string.Equals(r.Str("protocol"), "torrent", StringComparison.OrdinalIgnoreCase)) continue;
                    var title = r.Str("title") ?? "";
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    var link = r.Str("downloadUrl") ?? "";
                    var magnet = r.Str("magnetUrl") ?? link;
                    var size = r.Long("size") ?? 0L;
                    var tracker = r.Str("indexer") ?? "";
                    var hash = ExtractOrBuildHash(magnet, link, title, size, tracker);
                    var date = r.Str("publishDate") ?? "";
                    if (date.Length > 10) date = date[..10];
                    all.Add(new TorrentResult
                    {
                        Title = title,
                        Tracker = tracker,
                        SizeBytes = size,
                        SizeFormatted = TorrentTitleParser.FormatBytes(size),
                        Seeders = r.Int("seeders") ?? 0,
                        Peers = r.Int("leechers") ?? 0,
                        MagnetUri = magnet,
                        Link = link,
                        PublishDateText = date,
                        Hash = hash,
                        Viewed = viewed.Contains(hash),
                        Parsed = TorrentTitleParser.Parse(title)
                    });
                }
            }
            catch (Exception ex) { lastErr = ex.Message; }
        }

        if (all.Count > 0) return new SearchOutcome.Success(all.DistinctBy(x => x.Hash).ToList());
        return lastErr is not null ? new SearchOutcome.Error(lastErr) : new SearchOutcome.Success(Array.Empty<TorrentResult>());
    }

    private async Task<SearchOutcome> SearchTorrServerAsync(
        string query, AppSettings s, HashSet<string> viewed, CancellationToken ct)
    {
        var baseUrl = JsonHelpers.NormalizeBaseUrl(s.ActiveTorrServerUrl);
        if (string.IsNullOrWhiteSpace(baseUrl)) return new SearchOutcome.Error(L10n.T("TorrServer не настроен", "TorrServer не налаштований", "TorrServer is not configured"));

        var paths = s.TorrserverSearchType switch
        {
            "rutor" => new[] { "/search/" },
            "torznab" => new[] { "/torznab/search/" },
            _ => new[] { "/search/", "/torznab/search/" }
        };

        var all = new List<TorrentResult>();
        string? lastErr = null;
        foreach (var path in paths)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}{path}?query={Uri.EscapeDataString(query.Trim())}");
                req.Headers.UserAgent.ParseAdd(BrowserUserAgent);
                TorrServerClient.ApplyAuthHeader(req, s);
                using var resp = await _http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode) { lastErr = $"TorrServer Search HTTP {(int)resp.StatusCode}"; continue; }
                var arr = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonArray;
                if (arr is null) continue;
                foreach (var r in arr)
                {
                    if (r is null) continue;
                    var title = r.Str("Title") ?? "";
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    var link = r.Str("Link") ?? "";
                    var magnet = r.Str("Magnet") ?? (link.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase) ? link : "");
                    var size = TorrentTitleParser.ParseSizeToBytes(r.Str("Size"));
                    var tracker = r.Str("Tracker") ?? "";
                    var hash = ExtractOrBuildHash(magnet, link, title, size, tracker);
                    var date = r.Str("CreateDate") ?? "";
                    if (date.Length > 10) date = date[..10];
                    all.Add(new TorrentResult
                    {
                        Title = title,
                        Tracker = tracker,
                        SizeBytes = size,
                        SizeFormatted = TorrentTitleParser.FormatBytes(size),
                        Seeders = r.Int("Seed") ?? 0,
                        Peers = r.Int("Peer") ?? 0,
                        MagnetUri = magnet,
                        Link = link,
                        PublishDateText = date,
                        Hash = hash,
                        Viewed = viewed.Contains(hash),
                        Parsed = TorrentTitleParser.Parse(title)
                    });
                }
            }
            catch (Exception ex) { lastErr = ex.Message; }
        }

        if (all.Count > 0) return new SearchOutcome.Success(all.DistinctBy(x => x.Hash).ToList());
        return lastErr is not null ? new SearchOutcome.Error(lastErr) : new SearchOutcome.Success(Array.Empty<TorrentResult>());
    }

    private static List<(string Url, string Key)> CollectLinks(string u1, string k1, string u2, string k2, LinkUseMode mode)
    {
        var list = new List<(string, string)>();
        var n1 = JsonHelpers.NormalizeBaseUrl(u1);
        var n2 = JsonHelpers.NormalizeBaseUrl(u2);
        if (mode is LinkUseMode.One or LinkUseMode.Both && !string.IsNullOrWhiteSpace(n1)) list.Add((n1, k1.Trim()));
        if (mode is LinkUseMode.Two or LinkUseMode.Both && !string.IsNullOrWhiteSpace(n2)) list.Add((n2, k2.Trim()));
        if (list.Count == 0 && !string.IsNullOrWhiteSpace(n1)) list.Add((n1, k1.Trim()));
        return list;
    }

    private static bool IsLocalHost(string url) =>
        url.Contains("localhost", StringComparison.OrdinalIgnoreCase) ||
        url.Contains("127.", StringComparison.Ordinal) ||
        url.Contains("192.168.", StringComparison.Ordinal) ||
        url.Contains("://10.", StringComparison.Ordinal);

    public static string ExtractOrBuildHash(string magnet, string link, string title, long sizeBytes, string tracker)
    {
        var m = BtihRegex().Match(magnet);
        if (m.Success) return m.Groups[1].Value.ToLowerInvariant();
        var input = $"{title}|{sizeBytes}|{tracker}|{(string.IsNullOrWhiteSpace(link) ? magnet : link)}";
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes.AsSpan(0, 10)).ToLowerInvariant();
    }

    [GeneratedRegex(@"btih:([a-fA-F0-9]{40}|[A-Za-z2-7]{32})", RegexOptions.IgnoreCase)]
    private static partial Regex BtihRegex();
}
