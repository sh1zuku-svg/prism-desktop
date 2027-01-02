using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed record TraktDeviceCodeSession(
    string DeviceCode,
    string UserCode,
    string VerificationUrl,
    int ExpiresInSec,
    int IntervalSec);

public sealed record TraktTokenResult(
    string AccessToken,
    string RefreshToken,
    string Username = "");

public sealed record ShikimoriAnimeMatch(
    int MalId,
    string Name,
    string Russian = "",
    string Score = "",
    int Episodes = 0);

public sealed record AniSkipInterval(
    string SkipType,
    long StartMs,
    long EndMs)
{
    public string Label => SkipType switch
    {
        "op" => "OP",
        "ed" => "ED",
        _ => SkipType.ToUpperInvariant()
    };
}

/// <summary>
/// Trakt.tv OAuth/Scrobble/Watchlist, Shikimori anime ratings & episode tracking,
/// and AniSkip OP/ED timestamp detection for Prism Desktop.
/// </summary>
public sealed class TrackerSyncService
{
    private const string UserAgent = "PrismDesktop/1.5.0 (https://github.com/sh1zuku-svg/prism-desktop)";
    private readonly HttpClient _http;

    public TrackerSyncService(HttpClient http) => _http = http;

    public async Task<(TraktDeviceCodeSession? Session, string? Error)> RequestTraktDeviceCodeAsync(string clientId, CancellationToken ct = default)
    {
        try
        {
            var cleanId = clientId.Trim();
            if (string.IsNullOrWhiteSpace(cleanId)) return (null, "Trakt Client ID required");
            var body = JsonSerializer.Serialize(new { client_id = cleanId });
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.trakt.tv/oauth/device/code")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return (null, $"Trakt HTTP {(int)resp.StatusCode}");
            var obj = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonObject;
            if (obj is null) return (null, "Invalid Trakt JSON");
            return (new TraktDeviceCodeSession(
                obj["device_code"]?.GetValue<string>() ?? "",
                obj["user_code"]?.GetValue<string>() ?? "",
                obj["verification_url"]?.GetValue<string>() ?? "https://trakt.tv/activate",
                obj["expires_in"]?.GetValue<int>() ?? 600,
                obj["interval"]?.GetValue<int>() ?? 5), null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public async Task<TraktTokenResult?> PollTraktDeviceTokenAsync(string clientId, string clientSecret, string deviceCode, CancellationToken ct = default)
    {
        try
        {
            var body = JsonSerializer.Serialize(new
            {
                code = deviceCode,
                client_id = clientId.Trim(),
                client_secret = clientSecret.Trim()
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.trakt.tv/oauth/device/token")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var obj = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonObject;
            var access = obj?["access_token"]?.GetValue<string>() ?? "";
            var refresh = obj?["refresh_token"]?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(access)) return null;
            var user = await FetchTraktUsernameAsync(clientId, access, ct) ?? "";
            return new TraktTokenResult(access, refresh, user);
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> FetchTraktUsernameAsync(string clientId, string accessToken, CancellationToken ct = default)
    {
        try
        {
            using var req = CreateTraktRequest(HttpMethod.Get, "https://api.trakt.tv/users/settings", clientId, accessToken);
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var obj = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonObject;
            return obj?["user"]?["username"]?.GetValue<string>();
        }
        catch { return null; }
    }

    public async Task<bool> ScrobbleTraktAsync(
        string clientId,
        string accessToken,
        string action,
        int tmdbId,
        MediaType mediaType,
        int season,
        int episode,
        double progressPercent,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(accessToken) || tmdbId <= 0)
            return false;
        try
        {
            var payload = new JsonObject
            {
                ["progress"] = Math.Clamp(progressPercent, 0.0, 100.0)
            };
            if (mediaType == MediaType.Movie)
            {
                payload["movie"] = new JsonObject { ["ids"] = new JsonObject { ["tmdb"] = tmdbId } };
            }
            else
            {
                payload["show"] = new JsonObject { ["ids"] = new JsonObject { ["tmdb"] = tmdbId } };
                if (season > 0 && episode > 0)
                    payload["episode"] = new JsonObject { ["season"] = season, ["number"] = episode };
            }

            using var req = CreateTraktRequest(HttpMethod.Post, $"https://api.trakt.tv/scrobble/{action}", clientId, accessToken);
            req.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            using var resp = await _http.SendAsync(req, ct);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<(List<BookmarkEntry> Items, string? Error)> FetchTraktWatchlistAsync(
        string clientId,
        string accessToken,
        CancellationToken ct = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(accessToken))
                return (new List<BookmarkEntry>(), "Trakt not connected");

            using var req = CreateTraktRequest(HttpMethod.Get, "https://api.trakt.tv/sync/watchlist", clientId, accessToken);
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return (new List<BookmarkEntry>(), $"Trakt HTTP {(int)resp.StatusCode}");

            var arr = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonArray;
            var list = new List<BookmarkEntry>();
            if (arr is null) return (list, null);

            foreach (var el in arr)
            {
                if (el is not JsonObject obj) continue;
                var type = obj["type"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(type) || obj[type] is not JsonObject mediaObj) continue;
                var ids = mediaObj["ids"] as JsonObject;
                var tmdbId = ids?["tmdb"]?.GetValue<int>() ?? 0;
                var title = mediaObj["title"]?.GetValue<string>() ?? "";
                if (tmdbId <= 0 || string.IsNullOrWhiteSpace(title)) continue;
                var year = ids?["year"]?.GetValue<int?>()?.ToString() ?? mediaObj["year"]?.GetValue<int?>()?.ToString() ?? "";
                var imdbId = ids?["imdb"]?.GetValue<string>();
                list.Add(new BookmarkEntry
                {
                    CardId = tmdbId,
                    BookmarkType = BookmarkTypes.Favorite,
                    MediaType = type == "show" ? MediaType.Tv : MediaType.Movie,
                    Title = title,
                    OriginalTitle = title,
                    ReleaseDate = string.IsNullOrWhiteSpace(year) ? "" : $"{year}-01-01",
                    ImdbId = imdbId,
                    Source = "tmdb"
                });
            }
            return (list, null);
        }
        catch (Exception ex)
        {
            return (new List<BookmarkEntry>(), ex.Message);
        }
    }

    public async Task<ShikimoriAnimeMatch?> LookupShikimoriAnimeAsync(string title, string originalTitle = "", CancellationToken ct = default)
    {
        foreach (var q in new[] { originalTitle.Trim(), title.Trim() }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct())
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"https://shikimori.one/api/animes?search={Uri.EscapeDataString(q)}&limit=3");
                req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                using var resp = await _http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode) continue;
                var arr = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonArray;
                if (arr?.FirstOrDefault() is not JsonObject first) continue;
                var malId = first["id"]?.GetValue<int>() ?? 0;
                if (malId <= 0) continue;
                return new ShikimoriAnimeMatch(
                    malId,
                    first["name"]?.GetValue<string>() ?? "",
                    first["russian"]?.GetValue<string>() ?? "",
                    first["score"]?.GetValue<string>() ?? "",
                    first["episodes"]?.GetValue<int>() ?? 0);
            }
            catch { }
        }
        return null;
    }

    public async Task<bool> ScrobbleShikimoriEpisodeAsync(string accessToken, int malId, int episode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken) || malId <= 0 || episode <= 0) return false;
        try
        {
            using var whoReq = new HttpRequestMessage(HttpMethod.Get, "https://shikimori.one/api/users/whoami");
            whoReq.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            whoReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Trim());
            using var whoResp = await _http.SendAsync(whoReq, ct);
            if (!whoResp.IsSuccessStatusCode) return false;
            var userId = (JsonNode.Parse(await whoResp.Content.ReadAsStringAsync(ct)) as JsonObject)?["id"]?.GetValue<int>() ?? 0;
            if (userId <= 0) return false;

            var body = JsonSerializer.Serialize(new
            {
                user_rate = new
                {
                    user_id = userId,
                    target_id = malId,
                    target_type = "Anime",
                    episodes = episode,
                    status = "watching"
                }
            });
            using var postReq = new HttpRequestMessage(HttpMethod.Post, "https://shikimori.one/api/v2/user_rates")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            postReq.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Trim());
            using var postResp = await _http.SendAsync(postReq, ct);
            return postResp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<List<AniSkipInterval>> FetchAniSkipIntervalsAsync(int malId, int episodeNumber, CancellationToken ct = default)
    {
        if (malId <= 0 || episodeNumber <= 0) return new List<AniSkipInterval>();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.aniskip.com/v2/skip-times/{malId}/{episodeNumber}?types[]=op&types[]=ed&episodeLength=0");
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return new List<AniSkipInterval>();
            return ParseAniSkipJson(await resp.Content.ReadAsStringAsync(ct));
        }
        catch { return new List<AniSkipInterval>(); }
    }

    public static List<AniSkipInterval> ParseAniSkipJson(string rawJson)
    {
        var list = new List<AniSkipInterval>();
        try
        {
            if (JsonNode.Parse(rawJson) is not JsonObject obj) return list;
            if (obj["found"]?.GetValue<bool>() != true) return list;
            if (obj["results"] is not JsonArray arr) return list;
            foreach (var el in arr)
            {
                if (el is not JsonObject item) continue;
                var skipType = item["skipType"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(skipType) || item["interval"] is not JsonObject interval) continue;
                var startSec = interval["startTime"]?.GetValue<double>() ?? 0;
                var endSec = interval["endTime"]?.GetValue<double>() ?? 0;
                if (endSec <= startSec) continue;
                list.Add(new AniSkipInterval(skipType, (long)(startSec * 1000.0), (long)(endSec * 1000.0)));
            }
        }
        catch { }
        return list;
    }

    private static HttpRequestMessage CreateTraktRequest(HttpMethod method, string url, string clientId, string accessToken)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.TryAddWithoutValidation("trakt-api-version", "2");
        req.Headers.TryAddWithoutValidation("trakt-api-key", clientId.Trim());
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Trim());
        return req;
    }
}
