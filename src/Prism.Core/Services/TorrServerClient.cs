using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed partial class TorrServerClient
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "asf", "wmv", "divx", "avi", "mp4", "m4v", "mov", "3gp", "3g2",
        "mkv", "trp", "tp", "mts", "mpg", "mpeg", "dat", "vob", "rm",
        "rmvb", "m2ts", "ts"
    };

    private readonly HttpClient _http;
    private readonly SettingsRepository _settingsRepo;

    public TorrServerClient(HttpClient http, SettingsRepository settingsRepo)
    {
        _http = http;
        _settingsRepo = settingsRepo;
    }

    public static void ApplyAuthHeader(HttpRequestMessage req, AppSettings settings)
    {
        if (settings.TorrserverAuthEnabled && !string.IsNullOrWhiteSpace(settings.TorrserverLogin))
        {
            var raw = $"{settings.TorrserverLogin}:{settings.TorrserverPassword}";
            var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
        }
    }

    private async Task<string?> PostJsonAsync(string path, string jsonBody, int timeoutSec = 10, CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var baseUrl = JsonHelpers.NormalizeBaseUrl(s.ActiveTorrServerUrl);
        if (string.IsNullOrWhiteSpace(baseUrl)) return null;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}{path}")
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };
            ApplyAuthHeader(req, s);
            using var resp = await _http.SendAsync(req, cts.Token);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsStringAsync(cts.Token);
        }
        catch
        {
            return null;
        }
    }

    public async Task<TorrServerStatus> CheckStatusAsync(CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var baseUrl = JsonHelpers.NormalizeBaseUrl(s.ActiveTorrServerUrl);
        if (string.IsNullOrWhiteSpace(baseUrl))
            return new TorrServerStatus(false, ErrorMessage: Prism.Core.I18n.L10n.T("Адрес TorrServer не указан", "Адресу TorrServer не вказано", "TorrServer URL not specified"));

        var settingsResp = await PostJsonAsync("/settings", """{"action":"get"}""", 5, ct);
        if (settingsResp is null)
            return new TorrServerStatus(false, ErrorMessage: Prism.Core.I18n.L10n.T($"Нет подключения к {baseUrl}", $"Немає підключення до {baseUrl}", $"Cannot connect to {baseUrl}"));

        var obj = JsonNode.Parse(settingsResp);
        var cacheSize = obj?.Long("CacheSize");
        if (cacheSize is null)
            return new TorrServerStatus(false, ErrorMessage: Prism.Core.I18n.L10n.T("Требуется TorrServer MatriX", "Потрібен TorrServer MatriX", "TorrServer MatriX required"));

        var gstOk = false;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/gst/echo");
            ApplyAuthHeader(req, s);
            using var resp = await _http.SendAsync(req, cts.Token);
            gstOk = resp.IsSuccessStatusCode;
        }
        catch { /* ignore */ }

        return new TorrServerStatus(true, cacheSize.Value, gstOk);
    }

    public async Task<IReadOnlyList<TorrServerTorrent>> ListTorrentsAsync(CancellationToken ct = default)
    {
        var raw = await PostJsonAsync("/torrents", """{"action":"list"}""", 10, ct);
        if (raw is null) return Array.Empty<TorrServerTorrent>();
        var arr = JsonNode.Parse(raw) as JsonArray;
        if (arr is null) return Array.Empty<TorrServerTorrent>();
        return arr.OfType<JsonObject>()
            .Select(o => ParseTorrentObject(o, new HashSet<int>()))
            .Where(t => t is not null)
            .Cast<TorrServerTorrent>()
            .ToList();
    }

    public async Task<(TorrServerTorrent? Torrent, string? Error)> AddAndWaitForFilesAsync(
        string title,
        string magnetOrLink,
        string posterUrl,
        MediaItem? movie,
        Action<TorrServerLiveStats>? onProgress = null,
        CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var category = movie?.MediaType == MediaType.Tv ? "tv" : "movie";
        var cleanTitle = $"[LAMPA] {title.Replace("??", "?")}";
        var payload = new JsonObject
        {
            ["action"] = "add",
            ["link"] = magnetOrLink,
            ["title"] = cleanTitle,
            ["poster"] = posterUrl,
            ["save_to_db"] = s.TorrserverSaveToDb,
            ["category"] = category
        }.ToJsonString();

        var addRaw = await PostJsonAsync("/torrents", payload, 12, ct);
        if (addRaw is null) return (null, Prism.Core.I18n.L10n.T("Не удалось добавить торрент в TorrServer", "Не вдалося додати торент до TorrServer", "Failed to add torrent to TorrServer"));

        var addObj = JsonNode.Parse(addRaw) as JsonObject;
        var hash = addObj?.Str("hash");
        if (string.IsNullOrWhiteSpace(hash)) return (null, Prism.Core.I18n.L10n.T("TorrServer не вернул hash торрента", "TorrServer не повернув hash торента", "TorrServer did not return torrent hash"));

        onProgress?.Invoke(ParseLiveStats(addObj!));
        return await WaitForFilesAsync(hash, 55, onProgress, ct);
    }

    public async Task<(TorrServerTorrent? Torrent, string? Error)> WaitForFilesAsync(
        string hash,
        int maxAttempts = 55,
        Action<TorrServerLiveStats>? onProgress = null,
        CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var viewedIds = s.TorrserverTrackTimecode ? await FetchViewedIdsAsync(hash, ct) : new HashSet<int>();
        var body = new JsonObject { ["action"] = "get", ["hash"] = hash }.ToJsonString();

        for (var i = 0; i < maxAttempts; i++)
        {
            ct.ThrowIfCancellationRequested();
            var raw = await PostJsonAsync("/torrents", body, 8, ct);
            if (raw is not null && JsonNode.Parse(raw) is JsonObject obj)
            {
                onProgress?.Invoke(ParseLiveStats(obj));
                if (obj.Arr("file_stats") is not null)
                {
                    var parsed = ParseTorrentObject(obj, viewedIds);
                    if (parsed is not null && parsed.Files.Count > 0)
                        return (parsed, null);
                }
            }
            await Task.Delay(750, ct);
        }
        return (null, Prism.Core.I18n.L10n.T("Превышено время ожидания метаданных торрента", "Перевищено час очікування метаданих торента", "Timed out waiting for torrent metadata"));
    }

    public async Task DropTorrentAsync(string hash, CancellationToken ct = default)
    {
        var body = new JsonObject { ["action"] = "rem", ["hash"] = hash }.ToJsonString();
        await PostJsonAsync("/torrents", body, 8, ct);
    }

    public async Task MarkViewedAsync(string hash, int fileIndex, CancellationToken ct = default)
    {
        var body = new JsonObject { ["action"] = "set", ["hash"] = hash, ["file_index"] = fileIndex }.ToJsonString();
        await PostJsonAsync("/viewed", body, 8, ct);
    }

    public async Task PreloadAsync(string hash, int fileId, CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        if (!s.TorrserverPreload) return;
        var baseUrl = JsonHelpers.NormalizeBaseUrl(s.ActiveTorrServerUrl);
        if (string.IsNullOrWhiteSpace(baseUrl)) return;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(25));
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/stream?link={hash}&index={fileId}&preload");
            ApplyAuthHeader(req, s);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        }
        catch { /* best-effort preload */ }
    }

    public async Task<TorrServerLiveStats?> GetLiveStatsAsync(string hash, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(hash)) return null;
        var body = new JsonObject { ["action"] = "get", ["hash"] = hash }.ToJsonString();
        var raw = await PostJsonAsync("/torrents", body, 5, ct);
        if (raw is null || JsonNode.Parse(raw) is not JsonObject obj) return null;
        return ParseLiveStats(obj);
    }

    public string BuildStreamUrl(string hash, TorrServerFileStat file)
    {
        var baseUrl = JsonHelpers.NormalizeBaseUrl(_settingsRepo.CurrentSettings.ActiveTorrServerUrl);
        var fileName = Path.GetFileName(file.Path.Replace('\\', '/'));
        var encodedPath = Uri.EscapeDataString(fileName);
        return $"{baseUrl}/stream/{encodedPath}?link={hash}&index={file.Id}&play";
    }

    public static TorrServerLiveStats ParseLiveStats(JsonObject obj) => new(
        DownloadSpeedBytesPerSec: obj.Long("download_speed") ?? (long)(obj.Double("download_speed") ?? 0),
        ActivePeers: obj.Int("active_peers") ?? 0,
        TotalPeers: obj.Int("total_peers") ?? 0,
        ConnectedSeeders: obj.Int("connected_seeders") ?? 0,
        PreloadedBytes: obj.Long("preloaded_bytes") ?? 0L,
        PreloadSize: obj.Long("preload_size") ?? 0L,
        StatString: obj.Str("stat_string") ?? "",
        StatCode: obj.Int("stat") ?? 0);

    private async Task<HashSet<int>> FetchViewedIdsAsync(string hash, CancellationToken ct)
    {
        var body = new JsonObject { ["action"] = "list", ["hash"] = hash }.ToJsonString();
        var raw = await PostJsonAsync("/viewed", body, 5, ct);
        var set = new HashSet<int>();
        if (raw is null || JsonNode.Parse(raw) is not JsonArray arr) return set;
        foreach (var el in arr)
        {
            var id = el?.Int("file_index");
            if (id is not null) set.Add(id.Value);
        }
        return set;
    }

    private static TorrServerTorrent? ParseTorrentObject(JsonObject obj, HashSet<int> viewedIds)
    {
        var hash = obj.Str("hash");
        if (string.IsNullOrWhiteSpace(hash)) return null;
        var files = new List<TorrServerFileStat>();
        var statsArr = obj.Arr("file_stats");
        if (statsArr is not null)
        {
            foreach (var el in statsArr)
            {
                if (el is not JsonObject f) continue;
                var id = f.Int("id");
                var path = f.Str("path");
                if (id is null || string.IsNullOrWhiteSpace(path)) continue;
                var ext = Path.GetExtension(path).TrimStart('.');
                if (!VideoExtensions.Contains(ext)) continue;
                var (s, e) = ParseSeasonEpisode(path);
                var cleanName = Path.GetFileName(path.Replace('\\', '/'));
                files.Add(new TorrServerFileStat(
                    Id: id.Value,
                    Path: path,
                    LengthBytes: f.Long("length") ?? 0L,
                    Viewed: viewedIds.Contains(id.Value),
                    Season: s,
                    Episode: e,
                    DisplayTitle: cleanName));
            }
        }

        var sortedFiles = files.OrderBy(f => NaturalSortKey(f.Path), StringComparer.Ordinal).ToList();
        var rawTitle = obj.Str("title") ?? hash;
        if (rawTitle.StartsWith("[LAMPA] ", StringComparison.Ordinal)) rawTitle = rawTitle["[LAMPA] ".Length..].Trim();

        return new TorrServerTorrent
        {
            Hash = hash,
            Title = rawTitle,
            Poster = obj.Str("poster") ?? "",
            Category = obj.Str("category") ?? "",
            TorrentSize = obj.Long("torrent_size") ?? sortedFiles.Sum(f => f.LengthBytes),
            Timestamp = obj.Long("timestamp") ?? 0L,
            Files = sortedFiles
        };
    }

    private static (int? Season, int? Episode) ParseSeasonEpisode(string path)
    {
        var m = SeRegex1().Match(path);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var s1) && int.TryParse(m.Groups[2].Value, out var e1))
            return (s1, e1);
        var m2 = SeRegex2().Match(path);
        if (m2.Success && int.TryParse(m2.Groups[1].Value, out var s2) && int.TryParse(m2.Groups[2].Value, out var e2))
            return (s2, e2);
        return (null, null);
    }

    private static string NaturalSortKey(string input) =>
        DigitsRegex().Replace(input, m => m.Value.PadLeft(5, '0'));

    [GeneratedRegex(@"[Ss](\d{1,2})[Ee](\d{1,3})")]
    private static partial Regex SeRegex1();

    [GeneratedRegex(@"(\d{1,2})x(\d{1,3})")]
    private static partial Regex SeRegex2();

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();
}
