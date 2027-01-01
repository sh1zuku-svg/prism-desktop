using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed partial class TmdbApi
{
    public const string ApiKey = "4ef0d7355d9ffb5151e987764708ce96";

    public static readonly IReadOnlyList<GenreInfo> MovieGenres = new GenreInfo[]
    {
        new(28, "Боевик"), new(12, "Приключения"), new(16, "Мультфильм"), new(35, "Комедия"),
        new(80, "Криминал"), new(99, "Документальный"), new(18, "Драма"), new(10751, "Семейный"),
        new(14, "Фэнтези"), new(36, "История"), new(27, "Ужасы"), new(10402, "Музыка"),
        new(9648, "Детектив"), new(10749, "Мелодрама"), new(878, "Фантастика"), new(10770, "ТВ-фильм"),
        new(53, "Триллер"), new(10752, "Военный"), new(37, "Вестерн")
    };

    public static readonly IReadOnlyList<GenreInfo> TvGenres = new GenreInfo[]
    {
        new(10759, "Боевик и Приключения"), new(16, "Мультфильм"), new(35, "Комедия"), new(80, "Криминал"),
        new(99, "Документальный"), new(18, "Драма"), new(10751, "Семейный"), new(10762, "Детский"),
        new(9648, "Детектив"), new(10763, "Новости"), new(10764, "Реалити-шоу"), new(10765, "Фантастика и Фэнтези"),
        new(10766, "Мыльная опера"), new(10767, "Ток-шоу"), new(10768, "Война и Политика"), new(37, "Вестерн")
    };

    private static readonly string[] TitleFilterWords =
    {
        "путин", "россия", "putin", "russia", "лукашенко", "lukashenko",
        "навальный", "navalny", "буча", "мариуполь", "гомосекс", "homosex", "кремль"
    };

    private static readonly HashSet<string> LgbtKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "lgbt", "queer", "gay", "lesbian", "bisexual", "bisexuality", "homosexual", "homosexuality",
        "transgender", "boys' love", "boys love", "gay romance", "gay love", "lesbian romance",
        "lesbian love", "queer romance"
    };

    private readonly HttpClient _http;
    private readonly SettingsRepository _settingsRepo;

    public TmdbApi(HttpClient http, SettingsRepository settingsRepo)
    {
        _http = http;
        _settingsRepo = settingsRepo;
    }

    public static string ImageUrl(string? path, string size, AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return path;

        var clean = path.StartsWith('/') ? path : "/" + path;
        var raw = $"https://image.tmdb.org/t/p/{size}{clean}";
        if (settings.UseTmdbProxy && !string.IsNullOrWhiteSpace(settings.TmdbProxyImage))
        {
            var proxy = JsonHelpers.NormalizeBaseUrl(settings.TmdbProxyImage, "https");
            if (!string.IsNullOrWhiteSpace(proxy)) return $"{proxy}/{raw}";
        }
        return raw;
    }

    private string BuildApiUrl(string path, string? overrideLang = null)
    {
        var s = _settingsRepo.CurrentSettings;
        var lang = !string.IsNullOrWhiteSpace(overrideLang)
            ? overrideLang
            : (string.IsNullOrWhiteSpace(s.TmdbLanguage) ? "ru" : s.TmdbLanguage);
        var sep = path.Contains('?') ? '&' : '?';
        var raw = $"https://api.themoviedb.org/3/{path.TrimStart('/')}{sep}api_key={ApiKey}&language={Uri.EscapeDataString(lang)}";
        if (s.UseTmdbProxy && !string.IsNullOrWhiteSpace(s.TmdbProxyApi))
        {
            var proxy = JsonHelpers.NormalizeBaseUrl(s.TmdbProxyApi, "https");
            if (!string.IsNullOrWhiteSpace(proxy)) return $"{proxy}/{raw}";
        }
        return raw;
    }

    private async Task<JsonNode?> FetchJsonAsync(string path, string? overrideLang = null, CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync(BuildApiUrl(path, overrideLang), ct);
        if (!resp.IsSuccessStatusCode) return null;
        var str = await resp.Content.ReadAsStringAsync(ct);
        return string.IsNullOrWhiteSpace(str) ? null : JsonNode.Parse(str);
    }

    public async Task<IReadOnlyList<ContentRow>> LoadHomeRowsAsync(bool isChildProfile, CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var ninetyDaysAgo = DateTime.UtcNow.AddDays(-90).ToString("yyyy-MM-dd");
        var nowPlayingPath = s.OnlyReleased
            ? $"discover/movie?with_release_type=4|5|6&release_date.lte={today}&release_date.gte={ninetyDaysAgo}&sort_by=popularity.desc"
            : "movie/now_playing";

        var specs = new List<(string Id, string Title, string Path, MediaType Type, bool IsWide)>
        {
            ("now_playing", "Сейчас смотрят", nowPlayingPath, MediaType.Movie, false),
            ("trending_day", "Тренды дня", "trending/movie/day", MediaType.Movie, false),
            ("trending_week", "В тренде за неделю", "trending/movie/week", MediaType.Movie, false),
            ("upcoming", "Скоро в кино", "movie/upcoming", MediaType.Movie, true),
            ("popular_movie", "Популярные фильмы", "movie/popular", MediaType.Movie, false),
            ("trending_tv", "Популярные сериалы", "trending/tv/week", MediaType.Tv, false),
            ("top_movie", "Топ фильмов", "movie/top_rated", MediaType.Movie, false),
            ("top_tv", "Топ сериалов", "tv/top_rated", MediaType.Tv, false)
        };

        if (!isChildProfile)
        {
            specs.Add(("action", "Боевики", "discover/movie?with_genres=28", MediaType.Movie, false));
            specs.Add(("comedy", "Комедии", "discover/movie?with_genres=35", MediaType.Movie, false));
            specs.Add(("scifi", "Фантастика", "discover/movie?with_genres=878", MediaType.Movie, false));
            specs.Add(("space", "Космос", "discover/movie?with_keywords=9882", MediaType.Movie, false));
        }

        var tasks = specs.Select(async sp =>
        {
            var p = isChildProfile && sp.Path.Contains("discover/")
                ? sp.Path + "&with_genres=16"
                : sp.Path;
            var items = await FetchListAsync(p, sp.Type, ct);
            return new ContentRow(sp.Id, sp.Title, items, sp.IsWide, true, "tmdb", p, sp.Type);
        });

        var rows = await Task.WhenAll(tasks);
        return rows.Where(r => r.Items.Count > 0).ToList();
    }

    public async Task<IReadOnlyList<ContentRow>> LoadCategoryRowsAsync(string category, int? genreId = null, CancellationToken ct = default)
    {
        var isTv = category is "tv" or "multtv" or "anime";
        var mt = isTv ? MediaType.Tv : MediaType.Movie;
        var baseType = isTv ? "tv" : "movie";
        var genres = new List<int>();
        if (category is "cartoon" or "multmovie" or "multtv" or "anime") genres.Add(16);
        if (genreId is > 0 && !genres.Contains(genreId.Value)) genres.Add(genreId.Value);

        var extra = (genres.Count > 0 ? $"&with_genres={string.Join(",", genres)}" : "") +
                    (category == "anime" ? "&with_original_language=ja" : "");

        var dateField = isTv ? "first_air_date" : "primary_release_date";
        var yearField = isTv ? "first_air_date_year" : "primary_release_year";
        var y = DateTime.UtcNow.Year;

        var specs = new (string Id, string Title, string Path)[]
        {
            ($"{category}_pop", "Популярное", $"discover/{baseType}?sort_by=popularity.desc{extra}"),
            ($"{category}_y0", $"Новинки {y}", $"discover/{baseType}?{yearField}={y}&sort_by=popularity.desc{extra}"),
            ($"{category}_y1", $"Лучшее за {y - 1}", $"discover/{baseType}?{yearField}={y - 1}&sort_by=popularity.desc{extra}"),
            ($"{category}_high", "Высокий рейтинг (8+)", $"discover/{baseType}?{dateField}.lte={y - 2}-12-31&{dateField}.gte={y - 7}-01-01&vote_average.gte=8&vote_average.lte=9&vote_count.gte=100{extra}"),
            ($"{category}_votes", "Выбор зрителей", $"discover/{baseType}?{dateField}.lte={y - 2}-12-31&{dateField}.gte={y - 7}-01-01&sort_by=vote_count.desc{extra}")
        };

        var rows = await Task.WhenAll(specs.Select(async sp =>
        {
            var items = await FetchListAsync(sp.Path, mt, ct);
            return new ContentRow(sp.Id, sp.Title, items, false, true, "tmdb", sp.Path, mt);
        }));
        return rows.Where(r => r.Items.Count > 0).ToList();
    }

    public async Task<IReadOnlyList<MediaItem>> DiscoverAsync(DiscoverFilter filter, int page = 1, CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var isTv = filter.Category is "tv" or "multtv" or "anime";
        var mt = isTv ? MediaType.Tv : MediaType.Movie;
        var baseType = isTv ? "tv" : "movie";
        var dateField = isTv ? "first_air_date" : "primary_release_date";
        var sortParam = isTv && filter.SortBy == "primary_release_date.desc"
            ? "first_air_date.desc"
            : filter.SortBy;

        var genres = filter.GenreIds.ToList();
        if (filter.Category is "multmovie" or "multtv" or "anime" && !genres.Contains(16))
            genres.Insert(0, 16);

        var sb = new System.Text.StringBuilder($"discover/{baseType}?sort_by={Uri.EscapeDataString(sortParam)}&page={page}");
        if (genres.Count > 0) sb.Append($"&with_genres={string.Join(",", genres)}");
        if (filter.Category == "anime") sb.Append("&with_original_language=ja");
        else if (!string.IsNullOrWhiteSpace(filter.Language)) sb.Append($"&with_original_language={Uri.EscapeDataString(filter.Language)}");
        if (!string.IsNullOrWhiteSpace(filter.YearFrom)) sb.Append($"&{dateField}.gte={filter.YearFrom}-01-01");
        if (!string.IsNullOrWhiteSpace(filter.YearTo)) sb.Append($"&{dateField}.lte={filter.YearTo}-12-31");
        if (filter.RatingFrom is not null) sb.Append(CultureInfo.InvariantCulture, $"&vote_average.gte={filter.RatingFrom:0.0}");
        if (filter.RatingTo is not null) sb.Append(CultureInfo.InvariantCulture, $"&vote_average.lte={filter.RatingTo:0.0}");
        if (!string.IsNullOrWhiteSpace(filter.Country)) sb.Append($"&with_origin_country={Uri.EscapeDataString(filter.Country)}");
        if (!string.IsNullOrWhiteSpace(filter.PgRating)) sb.Append($"&certification_country=US&certification={Uri.EscapeDataString(filter.PgRating)}");
        if (s.OnlyReleased) sb.Append($"&{dateField}.lte={DateTime.UtcNow:yyyy-MM-dd}");

        return await FetchListAsync(sb.ToString(), mt, ct);
    }

    public Task<IReadOnlyList<MediaItem>> FetchListAsync(string path, MediaType defaultType, CancellationToken ct = default)
        => FetchListPageAsync(path, 1, defaultType, ct);

    public async Task<IReadOnlyList<MediaItem>> FetchListPageAsync(string path, int page, MediaType defaultType, CancellationToken ct = default)
    {
        var fullPath = path.Contains("page=") ? path : $"{path}{(path.Contains('?') ? '&' : '?')}page={page}";
        var root = await FetchJsonAsync(fullPath, null, ct);
        return ParseMediaList(root, defaultType, _settingsRepo.CurrentSettings);
    }

    public async Task<IReadOnlyList<MediaItem>> SearchMoviesAndTvAsync(string query, int page = 1, CancellationToken ct = default)
    {
        var enc = Uri.EscapeDataString(query.Trim());
        var t1 = FetchListAsync($"search/movie?query={enc}&page={page}", MediaType.Movie, ct);
        var t2 = FetchListAsync($"search/tv?query={enc}&page={page}", MediaType.Tv, ct);
        await Task.WhenAll(t1, t2);
        return t1.Result.Concat(t2.Result)
            .OrderByDescending(x => x.Popularity)
            .ToList();
    }

    public async Task<IReadOnlyList<PersonSummary>> SearchPersonsAsync(string query, int page = 1, CancellationToken ct = default)
    {
        var enc = Uri.EscapeDataString(query.Trim());
        var root = await FetchJsonAsync($"search/person?query={enc}&page={page}", null, ct);
        return ParsePersons(root);
    }

    public async Task<IReadOnlyList<PersonSummary>> PopularPersonsAsync(int page = 1, CancellationToken ct = default)
    {
        var root = await FetchJsonAsync($"person/popular?page={page}", null, ct);
        return ParsePersons(root);
    }

    public async Task<PersonDetail?> LoadPersonDetailAsync(int personId, CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var pTask = FetchJsonAsync($"person/{personId}", null, ct);
        var mTask = FetchJsonAsync($"person/{personId}/movie_credits", null, ct);
        var tTask = FetchJsonAsync($"person/{personId}/tv_credits", null, ct);
        await Task.WhenAll(pTask, mTask, tTask);

        var p = pTask.Result;
        if (p is null) return null;
        var bio = p.Str("biography") ?? "";
        if (string.IsNullOrWhiteSpace(bio) && !s.TmdbLanguage.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            bio = (await FetchJsonAsync($"person/{personId}", "en", ct))?.Str("biography") ?? "";
        }

        var movies = ParseMediaArray(mTask.Result?.Arr("cast"), MediaType.Movie, s);
        var tvs = ParseMediaArray(tTask.Result?.Arr("cast"), MediaType.Tv, s);

        return new PersonDetail(
            Id: p.Int("id") ?? personId,
            Name: p.Str("name") ?? "",
            KnownForDepartment: p.Str("known_for_department") ?? "",
            Biography: bio,
            Birthday: p.Str("birthday") ?? "",
            PlaceOfBirth: p.Str("place_of_birth") ?? "",
            ProfilePath: p.Str("profile_path"),
            MovieCredits: movies,
            TvCredits: tvs);
    }

    public async Task<MediaItem?> FindByImdbIdAsync(string imdbId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(imdbId)) return null;
        var root = await FetchJsonAsync($"find/{Uri.EscapeDataString(imdbId)}?external_source=imdb_id", null, ct);
        var s = _settingsRepo.CurrentSettings;
        var m = ParseMediaArray(root?.Arr("movie_results"), MediaType.Movie, s).FirstOrDefault();
        if (m is not null) return m;
        return ParseMediaArray(root?.Arr("tv_results"), MediaType.Tv, s).FirstOrDefault();
    }

    public async Task<MediaDetail?> LoadMediaDetailAsync(int id, MediaType mediaType, CancellationToken ct = default)
    {
        var s = _settingsRepo.CurrentSettings;
        var type = mediaType.ApiValue();
        var primaryLang = (string.IsNullOrWhiteSpace(s.TmdbLanguage) ? "en" : s.TmdbLanguage).Split('-')[0];
        var imgLangs = new[] { primaryLang, "en", "null" }.Distinct();
        var detailPath = $"{type}/{id}?append_to_response=content_ratings,release_dates,external_ids,keywords,alternative_titles,images&include_image_language={string.Join(",", imgLangs)}";

        var dTask = FetchJsonAsync(detailPath, null, ct);
        var cTask = FetchJsonAsync($"{type}/{id}/credits", null, ct);
        var vTask = FetchJsonAsync($"{type}/{id}/videos", null, ct);
        var rTask = FetchJsonAsync($"{type}/{id}/recommendations", null, ct);
        var simTask = FetchJsonAsync($"{type}/{id}/similar", null, ct);
        await Task.WhenAll(dTask, cTask, vTask, rTask, simTask);

        var obj = dTask.Result;
        if (obj is null) return null;

        var overview = obj.Str("overview") ?? "";
        if (string.IsNullOrWhiteSpace(overview) && !s.TmdbLanguage.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            overview = (await FetchJsonAsync($"{type}/{id}", "en", ct))?.Str("overview") ?? "";
        }

        var item = ParseMediaItem(obj, mediaType, s);
        if (item is null) return null;
        item = item with { Overview = overview, ImdbId = obj.Obj("external_ids")?.Str("imdb_id") ?? item.ImdbId };

        var genres = obj.Arr("genres")?.Select(g => g?.Str("name")).Where(n => !string.IsNullOrWhiteSpace(n)).Cast<string>().ToList() ?? new List<string>();
        var countries = obj.Arr("production_countries")?.Select(c => c?.Str("name")).Where(n => !string.IsNullOrWhiteSpace(n)).Cast<string>().ToList() ?? new List<string>();
        var pg = ExtractPgRating(obj, mediaType);
        var runtime = obj.Int("runtime") ?? obj.Arr("episode_run_time")?.FirstOrDefault()?.GetValue<int?>() ?? 0;

        var crew = cTask.Result?.Arr("crew");
        var directors = crew?.Where(c => string.Equals(c?.Str("job"), "Director", StringComparison.OrdinalIgnoreCase))
            .Select(c => new PersonSummary(c?.Int("id") ?? 0, c?.Str("name") ?? "", "Режиссёр", c?.Str("profile_path")))
            .Where(p => p.Id > 0).ToList() ?? new List<PersonSummary>();

        var cast = cTask.Result?.Arr("cast")?.Take(30)
            .Select(c => new PersonSummary(c?.Int("id") ?? 0, c?.Str("name") ?? "", c?.Str("character") ?? "", c?.Str("profile_path")))
            .Where(p => p.Id > 0).ToList() ?? new List<PersonSummary>();

        var trailers = ParseYoutubeVideos(vTask.Result);
        if (trailers.Count == 0 && !s.TmdbLanguage.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            trailers = ParseYoutubeVideos(await FetchJsonAsync($"{type}/{id}/videos", "en", ct));
        }

        var seasons = obj.Arr("seasons")?
            .Select(sn => new SeasonSummary(
                sn?.Int("season_number") ?? 0,
                sn?.Str("name") ?? "",
                sn?.Int("episode_count") ?? 0,
                sn?.Str("air_date") ?? "",
                sn?.Str("poster_path")))
            .Where(sn => sn.SeasonNumber > 0)
            .ToList() ?? new List<SeasonSummary>();

        CollectionSummary? collection = null;
        var colId = obj.Obj("belongs_to_collection")?.Int("id");
        if (colId is > 0)
        {
            var colJson = await FetchJsonAsync($"collection/{colId}", null, ct);
            if (colJson is not null)
            {
                var parts = ParseMediaArray(colJson.Arr("parts"), MediaType.Movie, s)
                    .OrderBy(p => p.ReleaseDate)
                    .ToList();
                collection = new CollectionSummary(colId.Value, colJson.Str("name") ?? "", parts);
            }
        }

        return new MediaDetail
        {
            Item = item,
            Tagline = obj.Str("tagline") ?? "",
            RuntimeMinutes = runtime,
            Genres = genres,
            Countries = countries,
            PgRating = pg,
            Cast = cast,
            Directors = directors,
            Trailers = trailers,
            Seasons = seasons,
            Recommendations = ParseMediaList(rTask.Result, mediaType, s),
            Similar = ParseMediaList(simTask.Result, mediaType, s),
            Collection = collection
        };
    }

    public async Task<IReadOnlyList<EpisodeInfo>> LoadSeasonEpisodesAsync(int tvId, int seasonNumber, CancellationToken ct = default)
    {
        var root = await FetchJsonAsync($"tv/{tvId}/season/{seasonNumber}", null, ct);
        var eps = root?.Arr("episodes");
        if (eps is null) return Array.Empty<EpisodeInfo>();

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var list = new List<EpisodeInfo>();
        foreach (var node in eps)
        {
            if (node is null) continue;
            var air = node.Str("air_date") ?? "";
            list.Add(new EpisodeInfo(
                Id: node.Int("id") ?? 0,
                SeasonNumber: node.Int("season_number") ?? seasonNumber,
                EpisodeNumber: node.Int("episode_number") ?? 0,
                Name: node.Str("name") ?? "",
                Overview: node.Str("overview") ?? "",
                AirDate: air,
                StillPath: node.Str("still_path"),
                RuntimeMinutes: node.Int("runtime") ?? 0,
                VoteAverage: node.Double("vote_average") ?? 0.0,
                IsUpcoming: !string.IsNullOrWhiteSpace(air) && string.CompareOrdinal(air, today) > 0));
        }
        return list;
    }

    public static IReadOnlyList<MediaItem> ParseMediaList(JsonNode? root, MediaType defaultType, AppSettings settings)
        => ParseMediaArray(root?.Arr("results"), defaultType, settings);

    public static IReadOnlyList<MediaItem> ParseMediaArray(JsonArray? arr, MediaType defaultType, AppSettings settings)
    {
        if (arr is null) return Array.Empty<MediaItem>();
        var list = new List<MediaItem>();
        foreach (var el in arr)
        {
            var item = ParseMediaItem(el, defaultType, settings);
            if (item is not null && !ShouldFilter(item, el, settings)) list.Add(item);
        }
        return list;
    }

    public static MediaItem? ParseMediaItem(JsonNode? node, MediaType defaultType, AppSettings settings)
    {
        if (node is not JsonObject obj) return null;
        var id = obj.Int("id") ?? 0;
        if (id <= 0) return null;

        var mtStr = obj.Str("media_type");
        var mt = mtStr is not null ? MediaTypeExtensions.FromApiValue(mtStr) : defaultType;
        if (mtStr is null && obj.Str("first_air_date") is not null && obj.Str("release_date") is null)
            mt = MediaType.Tv;

        var title = obj.Str("title") ?? obj.Str("name") ?? "";
        if (string.IsNullOrWhiteSpace(title)) return null;

        var genreIds = obj.Arr("genre_ids")?
            .Select(x => x?.GetValue<int?>())
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .ToList()
            ?? obj.Arr("genres")?
                .Select(x => x?.Int("id"))
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .ToList()
            ?? new List<int>();

        return new MediaItem
        {
            Id = id,
            MediaType = mt,
            Title = title,
            OriginalTitle = obj.Str("original_title") ?? obj.Str("original_name") ?? title,
            Overview = obj.Str("overview") ?? "",
            PosterPath = obj.Str("poster_path"),
            BackdropPath = obj.Str("backdrop_path"),
            ReleaseDate = obj.Str("release_date") ?? obj.Str("first_air_date") ?? "",
            VoteAverage = obj.Double("vote_average") ?? 0.0,
            VoteCount = obj.Int("vote_count") ?? 0,
            GenreIds = genreIds,
            OriginalLanguage = obj.Str("original_language") ?? "",
            Popularity = obj.Double("popularity") ?? 0.0,
            Adult = obj.Bool("adult") ?? false,
            Source = obj.Str("source") ?? "tmdb",
            ImdbId = obj.Str("imdb_id"),
            ImdbRating = obj.Str("imdb_rating"),
            KpRating = obj.Str("kp_rating"),
            ReleaseQuality = obj.Str("release_quality")
        };
    }

    private static bool ShouldFilter(MediaItem item, JsonNode? raw, AppSettings settings)
    {
        var combined = $"{item.Title} {item.OriginalTitle}".ToLowerInvariant();
        if (TitleFilterWords.Any(w => combined.Contains(w, StringComparison.Ordinal)))
            return true;

        if (!settings.ShowAdultContent)
        {
            if (item.Adult || AdultRegex().IsMatch($"{combined} {item.Overview}"))
                return true;
        }

        if (settings.BlockLgbtContent)
        {
            var kwArr = raw?.Obj("keywords")?.Arr("keywords") ?? raw?.Obj("keywords")?.Arr("results");
            if (kwArr is not null)
            {
                foreach (var k in kwArr)
                {
                    var name = k?.Str("name")?.ToLowerInvariant();
                    if (!string.IsNullOrWhiteSpace(name) && LgbtKeywords.Contains(name))
                        return true;
                }
            }
        }
        return false;
    }

    private static string ExtractPgRating(JsonNode obj, MediaType mediaType)
    {
        var priorities = new[] { "RU", "UA", "US" };
        if (mediaType == MediaType.Tv)
        {
            var res = obj.Obj("content_ratings")?.Arr("results");
            if (res is null) return "";
            foreach (var iso in priorities)
            {
                var found = res.FirstOrDefault(x => string.Equals(x?.Str("iso_3166_1"), iso, StringComparison.OrdinalIgnoreCase));
                var r = found?.Str("rating");
                if (!string.IsNullOrWhiteSpace(r)) return r;
            }
        }
        else
        {
            var res = obj.Obj("release_dates")?.Arr("results");
            if (res is null) return "";
            foreach (var iso in priorities)
            {
                var found = res.FirstOrDefault(x => string.Equals(x?.Str("iso_3166_1"), iso, StringComparison.OrdinalIgnoreCase));
                var cert = found?.Arr("release_dates")?.Select(d => d?.Str("certification")).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
                if (!string.IsNullOrWhiteSpace(cert)) return cert!;
            }
        }
        return "";
    }

    private static List<TrailerItem> ParseYoutubeVideos(JsonNode? root)
    {
        var arr = root?.Arr("results");
        if (arr is null) return new List<TrailerItem>();
        return arr
            .Where(v => string.Equals(v?.Str("site"), "YouTube", StringComparison.OrdinalIgnoreCase))
            .Select(v => new TrailerItem(
                Key: v?.Str("key") ?? "",
                Name: v?.Str("name") ?? "",
                Site: v?.Str("site") ?? "YouTube",
                Type: v?.Str("type") ?? "Trailer"))
            .Where(t => !string.IsNullOrWhiteSpace(t.Key))
            .ToList();
    }

    private static IReadOnlyList<PersonSummary> ParsePersons(JsonNode? root)
    {
        var arr = root?.Arr("results");
        if (arr is null) return Array.Empty<PersonSummary>();
        return arr.Select(p => new PersonSummary(
                Id: p?.Int("id") ?? 0,
                Name: p?.Str("name") ?? "",
                CharacterOrRole: p?.Str("known_for_department") ?? "",
                ProfilePath: p?.Str("profile_path")))
            .Where(p => p.Id > 0 && !string.IsNullOrWhiteSpace(p.Name))
            .ToList();
    }

    [GeneratedRegex(@"\b(porn\w*|sex|sexploitation|xxx|erotic\w*|fetish\w*|bdsm|bondage|sado\w*|masochism|voyeurism|exhibitionism|incest\w*|softcore|nude|nudity|nudism|naked|pink film)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AdultRegex();
}
