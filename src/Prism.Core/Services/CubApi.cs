using System.Text.Json.Nodes;
using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed class CubApi
{
    private readonly HttpClient _http;
    private readonly SettingsRepository _settingsRepo;
    private readonly LampaMirrors _mirrors;
    private readonly TmdbApi _tmdbApi;

    public CubApi(HttpClient http, SettingsRepository settingsRepo, LampaMirrors mirrors, TmdbApi tmdbApi)
    {
        _http = http;
        _settingsRepo = settingsRepo;
        _mirrors = mirrors;
        _tmdbApi = tmdbApi;
    }

    private string Domain() => _mirrors.ActiveDomain();

    private async Task<(int StatusCode, string Body)> SendAsync(
        HttpMethod method,
        string url,
        Dictionary<string, string>? form = null,
        bool withAuth = false,
        CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(method, url);
            if (withAuth)
            {
                var acc = _settingsRepo.CurrentAccount;
                if (!string.IsNullOrWhiteSpace(acc.Token))
                {
                    req.Headers.TryAddWithoutValidation("token", acc.Token);
                    if (!string.IsNullOrWhiteSpace(acc.Profile.Id))
                        req.Headers.TryAddWithoutValidation("profile", acc.Profile.Id);
                }
            }
            if (form is not null)
                req.Content = new FormUrlEncodedContent(form);

            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            return ((int)resp.StatusCode, body);
        }
        catch
        {
            return (0, "");
        }
    }

    public async Task<IReadOnlyList<ContentRow>> LoadCubHomeRowsAsync(CancellationToken ct = default)
    {
        var dom = Domain();
        var acc = _settingsRepo.CurrentAccount;
        var email = Uri.EscapeDataString(acc.Email);
        var specs = new (string Id, string Title, string Url, MediaType Mt, bool Wide)[]
        {
            ("cub_now", Prism.Core.I18n.L10n.T("CUB: Сейчас смотрят", "CUB: Зараз дивляться", "CUB: Now Playing"), $"https://tmdb.{dom}/?sort=now_playing&email={email}", MediaType.Movie, false),
            ("cub_rel", Prism.Core.I18n.L10n.T("CUB: Свежие релизы", "CUB: Свіжі релізи", "CUB: Fresh Releases"), $"https://tmdb.{dom}/?sort=latest&email={email}", MediaType.Movie, false),
            ("cub_fire", Prism.Core.I18n.L10n.T("CUB: Популярные в мире", "CUB: Популярні у світі", "CUB: Trending Worldwide"), $"https://tmdb.{dom}/top/fire/movie?email={email}", MediaType.Movie, false),
            ("cub_uhd", Prism.Core.I18n.L10n.T("CUB: Новинки 4K UHD", "CUB: Новинки 4K UHD", "CUB: New in 4K UHD"), $"https://tmdb.{dom}/?sort=latest&uhd=true&email={email}", MediaType.Movie, true),
            ("cub_top_m", Prism.Core.I18n.L10n.T("CUB: Топ 100 фильмов", "CUB: Топ 100 фільмів", "CUB: Top 100 Movies"), $"https://tmdb.{dom}/top/hundred/movie?email={email}", MediaType.Movie, false),
            ("cub_top_t", Prism.Core.I18n.L10n.T("CUB: Топ 100 сериалов", "CUB: Топ 100 серіалів", "CUB: Top 100 Series"), $"https://tmdb.{dom}/top/hundred/tv?email={email}", MediaType.Tv, false)
        };

        var rows = await Task.WhenAll(specs.Select(async sp =>
        {
            var (_, body) = await SendAsync(HttpMethod.Get, sp.Url, ct: ct);
            var root = string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);
            var items = TmdbApi.ParseMediaList(root, sp.Mt, _settingsRepo.CurrentSettings);
            return new ContentRow(sp.Id, sp.Title, items, sp.Wide, true, "cub", sp.Url, sp.Mt);
        }));
        return rows.Where(r => r.Items.Count > 0).ToList();
    }

    public async Task<IReadOnlyList<MediaItem>> LoadReleasesAsync(int page = 1, CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://tmdb.{Domain()}/?sort=releases&results=20&page={page}", ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<MediaItem>();
        var items = TmdbApi.ParseMediaList(JsonNode.Parse(body), MediaType.Movie, _settingsRepo.CurrentSettings);
        var enriched = await Task.WhenAll(items.Select(async it =>
        {
            if (string.IsNullOrWhiteSpace(it.ImdbId)) return it;
            var found = await _tmdbApi.FindByImdbIdAsync(it.ImdbId, ct);
            return found is null ? it : found with
            {
                ImdbId = it.ImdbId,
                ImdbRating = it.ImdbRating,
                KpRating = it.KpRating,
                ReleaseQuality = it.ReleaseQuality
            };
        }));
        return enriched.ToList();
    }

    public async Task<IReadOnlyList<MediaItem>> LoadCollectionItemsAsync(string collectionId, int page = 1, CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://tmdb.{Domain()}/collections/{collectionId}?page={page}", ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<MediaItem>();
        return TmdbApi.ParseMediaList(JsonNode.Parse(body), MediaType.Movie, _settingsRepo.CurrentSettings);
    }

    public async Task<IReadOnlyList<(string Id, string Title, string PosterPath, string BackdropPath)>> LoadCollectionsListAsync(string category = "new", CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/collections/list?category={Uri.EscapeDataString(category)}", ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<(string, string, string, string)>();
        var arr = JsonNode.Parse(body)?.Arr("results");
        if (arr is null) return Array.Empty<(string, string, string, string)>();
        return arr.Select(x => (
                x?.Str("id") ?? "",
                x?.Str("title") ?? "",
                x?.Str("poster_path") ?? "",
                x?.Str("backdrop_path") ?? ""))
            .Where(t => !string.IsNullOrWhiteSpace(t.Item1))
            .ToList();
    }

    public async Task<IReadOnlyList<ReactionItem>> LoadReactionsAsync(MediaType mediaType, int cardId, CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/reactions/get/{mediaType.ApiValue()}_{cardId}", ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<ReactionItem>();
        var arr = JsonNode.Parse(body)?.Arr("result");
        if (arr is null) return Array.Empty<ReactionItem>();
        return arr.Select(r => new ReactionItem(r?.Str("type") ?? "", r?.Int("counter") ?? 0))
            .Where(r => !string.IsNullOrWhiteSpace(r.Type))
            .ToList();
    }

    public async Task<bool> AddReactionAsync(MediaType mediaType, int cardId, string reactionType, CancellationToken ct = default)
    {
        var uid = Uri.EscapeDataString(_settingsRepo.DeviceUid);
        var (code, body) = await SendAsync(HttpMethod.Get,
            $"https://{Domain()}/api/reactions/add/{mediaType.ApiValue()}_{cardId}/{Uri.EscapeDataString(reactionType)}?uid={uid}", ct: ct);
        if (code is < 200 or >= 300 || string.IsNullOrWhiteSpace(body)) return false;
        var obj = JsonNode.Parse(body) as JsonObject;
        return obj is not null && obj["error"] is null;
    }

    public async Task<IReadOnlyList<CommentItem>> LoadCommentsAsync(MediaType mediaType, int cardId, int page = 1, CancellationToken ct = default)
    {
        var lang = _settingsRepo.CurrentSettings.AppLanguage;
        if (string.IsNullOrWhiteSpace(lang)) lang = "ru";
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/discuss/get/{mediaType.ApiValue()}_{cardId}/{page}/{lang}", ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<CommentItem>();
        var arr = JsonNode.Parse(body)?.Arr("result");
        if (arr is null) return Array.Empty<CommentItem>();
        return arr.Select(c =>
        {
            var user = c?.Obj("user");
            return new CommentItem(
                Id: c?.Str("id") ?? "",
                Author: user?.Str("name") ?? c?.Str("name") ?? "Пользователь",
                AvatarUrl: user?.Str("avatar") ?? "",
                Text: c?.Str("comment") ?? c?.Str("text") ?? "",
                Date: c?.Str("date") ?? "",
                Likes: c?.Int("likes") ?? 0);
        }).Where(c => !string.IsNullOrWhiteSpace(c.Text)).ToList();
    }

    public async Task<bool> AddCommentAsync(MediaType mediaType, int cardId, string text, CancellationToken ct = default)
    {
        var (code, body) = await SendAsync(
            HttpMethod.Post,
            $"https://{Domain()}/api/discuss/add",
            new Dictionary<string, string>
            {
                ["card_id"] = $"{mediaType.ApiValue()}_{cardId}",
                ["comment"] = text
            },
            withAuth: true,
            ct: ct);
        if (code is < 200 or >= 300 || string.IsNullOrWhiteSpace(body)) return false;
        var obj = JsonNode.Parse(body);
        return obj is not null && obj["error"] is null && obj.Bool("secuses") != false;
    }

    // ---- Auth / Account ----
    public async Task<CubDeviceAuth?> RequestDeviceCodeAsync(CancellationToken ct = default)
    {
        var dom = Domain();
        var (code, body) = await SendAsync(HttpMethod.Post, $"https://{dom}/api/device/code",
            new Dictionary<string, string> { ["client"] = "lampa" }, ct: ct);
        if (code is < 200 or >= 300 || string.IsNullOrWhiteSpace(body)) return null;
        var obj = JsonNode.Parse(body);
        var userCode = obj?.Str("user_code") ?? "";
        var deviceCode = obj?.Str("device_code") ?? "";
        if (string.IsNullOrWhiteSpace(userCode) || string.IsNullOrWhiteSpace(deviceCode)) return null;
        return new CubDeviceAuth(
            UserCode: userCode,
            DeviceCode: deviceCode,
            VerificationUrl: $"https://{dom}/activate?code={userCode}",
            ExpiresInSeconds: obj?.Int("expires_in") ?? 600,
            IntervalSeconds: obj?.Int("interval") ?? 5);
    }

    public async Task<CubAccount?> PollDeviceTokenAsync(string deviceCode, CancellationToken ct = default)
    {
        var (code, body) = await SendAsync(HttpMethod.Post, $"https://{Domain()}/api/device/token",
            new Dictionary<string, string> { ["device_code"] = deviceCode }, ct: ct);
        if (code is < 200 or >= 300 || string.IsNullOrWhiteSpace(body)) return null;
        var obj = JsonNode.Parse(body);
        if (!string.Equals(obj?.Str("status"), "approved", StringComparison.OrdinalIgnoreCase)) return null;
        return ParseAccount(obj);
    }

    public async Task<(CubAccount? Account, string? Error)> SignInWithPinAsync(string sixDigitCode, CancellationToken ct = default)
    {
        var (code, body) = await SendAsync(HttpMethod.Post, $"https://{Domain()}/api/device/add",
            new Dictionary<string, string> { ["code"] = sixDigitCode.Trim() }, ct: ct);
        if (code is < 200 or >= 300 || string.IsNullOrWhiteSpace(body))
            return (null, Prism.Core.I18n.L10n.T("Неверный или устаревший код", "Невірний або застарілий код", "Invalid or expired code"));
        var obj = JsonNode.Parse(body);
        var acc = ParseAccount(obj);
        return acc is not null ? (acc, null) : (null, obj?.Str("text") ?? Prism.Core.I18n.L10n.T("Ошибка входа", "Помилка входу", "Sign-in failed"));
    }

    public async Task<(CubAccount? Account, string? Error)> SignInWithEmailAsync(string email, string password, CancellationToken ct = default)
    {
        var (code, body) = await SendAsync(HttpMethod.Post, $"https://{Domain()}/api/users/signin",
            new Dictionary<string, string> { ["email"] = email.Trim(), ["password"] = password }, ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return (null, Prism.Core.I18n.L10n.T("Нет ответа от сервера", "Немає відповіді від сервера", "No response from server"));
        var obj = JsonNode.Parse(body);
        var acc = ParseAccount(obj);
        if (code is >= 200 and < 300 && acc is not null) return (acc, null);
        return (null, obj?.Str("text") ?? Prism.Core.I18n.L10n.T("Неверный email или пароль", "Невірний email або пароль", "Invalid email or password"));
    }

    public async Task SignOutAsync(CancellationToken ct = default)
    {
        await SendAsync(HttpMethod.Post, $"https://{Domain()}/api/users/logout", new Dictionary<string, string>(), withAuth: true, ct: ct);
        _settingsRepo.UpdateAccount(new CubAccount());
    }

    public async Task<IReadOnlyList<CubProfile>> LoadProfilesAsync(CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/profiles/all", withAuth: true, ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<CubProfile>();
        var arr = JsonNode.Parse(body)?.Arr("profiles");
        if (arr is null) return Array.Empty<CubProfile>();
        return arr.Select(ParseProfile).Where(p => !string.IsNullOrWhiteSpace(p.Id)).ToList();
    }

    public async Task<IReadOnlyList<CubNotice>> LoadNoticesAsync(CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/notice/all?with=friend_recommend,person_movie", withAuth: true, ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<CubNotice>();
        var arr = JsonNode.Parse(body)?.Arr("notice");
        if (arr is null) return Array.Empty<CubNotice>();
        return arr.Select(n =>
        {
            var data = n?.Obj("data");
            var card = data?.Obj("card");
            return new CubNotice(
                Id: n?.Str("id") ?? Guid.NewGuid().ToString("N"),
                Date: n?.Str("date") ?? "",
                Title: n?.Str("title") ?? data?.Str("title") ?? "",
                Text: n?.Str("text") ?? data?.Str("text") ?? "",
                Card: card is not null ? TmdbApi.ParseMediaItem(card, MediaType.Movie, _settingsRepo.CurrentSettings) : null,
                Season: data?.Int("season") ?? 0,
                Episode: data?.Int("episode") ?? 0,
                Voice: data?.Str("voice") ?? "");
        }).ToList();
    }

    public async Task<IReadOnlyList<CubSubscribeItem>> LoadSubscribesAsync(CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/notifications/all", withAuth: true, ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<CubSubscribeItem>();
        var arr = JsonNode.Parse(body)?.Arr("notifications");
        if (arr is null) return Array.Empty<CubSubscribeItem>();
        var list = new List<CubSubscribeItem>();
        foreach (var el in arr)
        {
            var cardRaw = el?.Str("card");
            if (string.IsNullOrWhiteSpace(cardRaw)) continue;
            var cardNode = JsonNode.Parse(cardRaw);
            var item = TmdbApi.ParseMediaItem(cardNode, MediaType.Tv, _settingsRepo.CurrentSettings);
            if (item is not null) list.Add(new CubSubscribeItem(item, el?.Str("voice") ?? "", el?.Str("date") ?? ""));
        }
        return list;
    }

    public async Task<IReadOnlyList<CubAchievement>> LoadAchievementsAsync(CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/achievements/all", withAuth: true, ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<CubAchievement>();
        var arr = JsonNode.Parse(body)?.Arr("achievements");
        if (arr is null) return Array.Empty<CubAchievement>();
        return arr.Select(a => new CubAchievement(
            Id: a?.Str("id") ?? "",
            Name: a?.Str("name") ?? "",
            Description: a?.Str("descr") ?? "",
            IconUrl: a?.Str("icon") ?? "",
            Unlocked: a?.Bool("unlocked") ?? false,
            Progress: a?.Int("progress") ?? 0,
            Target: a?.Int("target") ?? 0)).ToList();
    }

    public async Task<IReadOnlyList<BookmarkEntry>> PullBookmarksAsync(CancellationToken ct = default)
    {
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{Domain()}/api/bookmarks/all", withAuth: true, ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<BookmarkEntry>();
        var arr = JsonNode.Parse(body)?.Arr("bookmarks");
        if (arr is null) return Array.Empty<BookmarkEntry>();
        var list = new List<BookmarkEntry>();
        foreach (var b in arr)
        {
            var type = b?.Str("type") ?? BookmarkTypes.Favorite;
            var dataStr = b?.Str("data");
            if (string.IsNullOrWhiteSpace(dataStr)) continue;
            var card = TmdbApi.ParseMediaItem(JsonNode.Parse(dataStr), MediaType.Movie, _settingsRepo.CurrentSettings);
            if (card is null) continue;
            list.Add(new BookmarkEntry
            {
                CardId = card.Id,
                BookmarkType = type,
                MediaType = card.MediaType,
                Title = card.Title,
                OriginalTitle = card.OriginalTitle,
                Overview = card.Overview,
                PosterPath = card.PosterPath,
                BackdropPath = card.BackdropPath,
                ReleaseDate = card.ReleaseDate,
                VoteAverage = card.VoteAverage,
                Source = card.Source,
                ImdbId = card.ImdbId
            });
        }
        return list;
    }

    public async Task PushBookmarkAsync(string method, string type, MediaItem card, CancellationToken ct = default)
    {
        var payload = new JsonObject
        {
            ["id"] = card.Id,
            [card.MediaType == MediaType.Tv ? "name" : "title"] = card.Title,
            ["poster_path"] = card.PosterPath,
            ["backdrop_path"] = card.BackdropPath,
            ["release_date"] = card.ReleaseDate,
            ["vote_average"] = card.VoteAverage
        }.ToJsonString();

        await SendAsync(
            HttpMethod.Post,
            $"https://{Domain()}/api/bookmarks/{method}",
            new Dictionary<string, string>
            {
                ["type"] = type,
                ["card_id"] = card.Id.ToString(),
                ["data"] = payload
            },
            withAuth: true,
            ct: ct);
    }

    public async Task<IReadOnlyList<CubExtensionGroup>> LoadStoreExtensionsAsync(CancellationToken ct = default)
    {
        var dom = Domain();
        var (_, body) = await SendAsync(HttpMethod.Get, $"https://{dom}/api/extensions/list", withAuth: true, ct: ct);
        if (string.IsNullOrWhiteSpace(body)) return Array.Empty<CubExtensionGroup>();
        var root = JsonNode.Parse(body);
        if (root is null) return Array.Empty<CubExtensionGroup>();

        List<CubExtensionItem> MapItems(JsonArray? arr) =>
            arr?.Select(e =>
            {
                var icon = e?.Str("icon") ?? "";
                var fullIcon = string.IsNullOrWhiteSpace(icon) || icon.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? icon
                    : $"https://{dom}/img/extensions/icons/{icon.TrimStart('/')}";
                return new CubExtensionItem(
                    Id: e?.Str("id") ?? "",
                    Url: e?.Str("link") ?? e?.Str("url") ?? "",
                    Name: e?.Str("name") ?? "",
                    Description: e?.Str("descr") ?? "",
                    Instruction: e?.Str("instruction") ?? "",
                    Author: e?.Str("author") ?? "",
                    IconUrl: fullIcon,
                    Color: e?.Str("color") ?? "",
                    Installs: e?.Int("installs") ?? 0,
                    Price: e?.Str("price") ?? "");
            }).Where(x => !string.IsNullOrWhiteSpace(x.Url)).ToList() ?? new List<CubExtensionItem>();

        var results = root.Arr("results");
        if (results is { Count: > 0 })
        {
            return results.Select(g => new CubExtensionGroup(g?.Str("title") ?? Prism.Core.I18n.L10n.T("Расширения", "Розширення", "Extensions"), MapItems(g?.Arr("results"))))
                .Where(g => g.Items.Count > 0).ToList();
        }

        var groups = new List<CubExtensionGroup>();
        var best = MapItems(root.Arr("best"));
        if (best.Count > 0) groups.Add(new CubExtensionGroup(Prism.Core.I18n.L10n.T("Популярные", "Популярні", "Popular"), best));
        var plugins = MapItems(root.Arr("plugins"));
        if (plugins.Count > 0) groups.Add(new CubExtensionGroup(Prism.Core.I18n.L10n.T("Все плагины", "Усі плагіни", "All plugins"), plugins));
        return groups;
    }

    private static CubAccount? ParseAccount(JsonNode? obj)
    {
        var token = obj?.Str("token");
        if (string.IsNullOrWhiteSpace(token)) return null;
        return new CubAccount
        {
            Token = token,
            Email = obj?.Str("email") ?? "",
            UserId = obj?.Str("id") ?? "",
            Profile = ParseProfile(obj?.Obj("profile"))
        };
    }

    private static CubProfile ParseProfile(JsonNode? obj) => new()
    {
        Id = obj?.Str("id") ?? "",
        Name = obj?.Str("name") ?? "",
        Icon = obj?.Str("icon") ?? "",
        Child = obj?.Bool("child") ?? false,
        Age = obj?.Int("age") ?? 0
    };
}
