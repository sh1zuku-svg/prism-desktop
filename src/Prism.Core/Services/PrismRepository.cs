using System.Text.Json;
using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed class PrismRepository
{
    private readonly PrismDatabase _db;
    private readonly SettingsRepository _settingsRepo;
    private readonly TmdbApi _tmdb;
    private readonly CubApi _cub;

    public event Action? BookmarksChanged;
    public event Action? TimelinesChanged;
    public event Action? PluginsChanged;

    public PrismRepository(PrismDatabase db, SettingsRepository settingsRepo, TmdbApi tmdb, CubApi cub)
    {
        _db = db;
        _settingsRepo = settingsRepo;
        _tmdb = tmdb;
        _cub = cub;
    }

    public static string TimelineKey(int cardId, MediaType mt, int season = 0, int episode = 0) =>
        mt == MediaType.Tv && season > 0 && episode > 0
            ? $"tv_{cardId}_s{season}_e{episode}"
            : $"{mt.ApiValue()}_{cardId}";

    public async Task AddToHistoryAsync(MediaItem item)
    {
        await _db.UpsertBookmarkAsync(new BookmarkEntry
        {
            CardId = item.Id,
            BookmarkType = BookmarkTypes.History,
            MediaType = item.MediaType,
            Title = item.Title,
            OriginalTitle = item.OriginalTitle,
            Overview = item.Overview,
            PosterPath = item.PosterPath,
            BackdropPath = item.BackdropPath,
            ReleaseDate = item.ReleaseDate,
            VoteAverage = item.VoteAverage,
            Source = item.Source,
            ImdbId = item.ImdbId
        });
        BookmarksChanged?.Invoke();
    }

    public async Task ToggleBookmarkAsync(MediaItem item, string bookmarkType)
    {
        var active = await _db.GetCardBookmarkTypesAsync(item.Id);
        var exists = active.Contains(bookmarkType);
        if (exists)
        {
            await _db.DeleteBookmarkAsync(item.Id, bookmarkType);
        }
        else
        {
            await _db.UpsertBookmarkAsync(new BookmarkEntry
            {
                CardId = item.Id,
                BookmarkType = bookmarkType,
                MediaType = item.MediaType,
                Title = item.Title,
                OriginalTitle = item.OriginalTitle,
                Overview = item.Overview,
                PosterPath = item.PosterPath,
                BackdropPath = item.BackdropPath,
                ReleaseDate = item.ReleaseDate,
                VoteAverage = item.VoteAverage,
                Source = item.Source,
                ImdbId = item.ImdbId
            });
        }
        BookmarksChanged?.Invoke();

        if (_settingsRepo.CurrentAccount.IsLoggedIn && _settingsRepo.CurrentSettings.AccountSyncEnabled)
        {
            _ = _cub.PushBookmarkAsync(exists ? "remove" : "add", bookmarkType, item);
        }
    }

    public async Task SyncBookmarksFromCubAsync()
    {
        if (!_settingsRepo.CurrentAccount.IsLoggedIn) return;
        var remote = await _cub.PullBookmarksAsync();
        foreach (var b in remote) await _db.UpsertBookmarkAsync(b);
        BookmarksChanged?.Invoke();
    }

    public async Task SaveTimelineAsync(int cardId, MediaType mt, int season, int episode, long posMs, long durMs)
    {
        if (cardId <= 0 || durMs <= 0) return;
        var pct = (int)Math.Clamp((posMs * 100L) / durMs, 0, 100);
        var entry = new TimelineEntry
        {
            TimelineKey = TimelineKey(cardId, mt, season, episode),
            CardId = cardId,
            MediaType = mt,
            Season = season,
            Episode = episode,
            PositionMs = posMs,
            DurationMs = durMs,
            Percent = pct
        };
        await _db.UpsertTimelineAsync(entry);
        TimelinesChanged?.Invoke();
    }

    public async Task ToggleEpisodeWatchedAsync(int cardId, int season, int episode)
    {
        var key = TimelineKey(cardId, MediaType.Tv, season, episode);
        var existing = await _db.GetTimelineAsync(key);
        var nextPct = existing?.Percent >= 85 ? 0 : 100;
        await _db.UpsertTimelineAsync(new TimelineEntry
        {
            TimelineKey = key,
            CardId = cardId,
            MediaType = MediaType.Tv,
            Season = season,
            Episode = episode,
            PositionMs = 0,
            DurationMs = 1000,
            Percent = nextPct
        });
        TimelinesChanged?.Invoke();
    }

    public async Task RefreshTimetableAsync(CancellationToken ct = default)
    {
        var tracked = (await _db.GetBookmarksAsync())
            .Where(b => b.MediaType == MediaType.Tv && b.BookmarkType is BookmarkTypes.Continued or BookmarkTypes.Scheduled or BookmarkTypes.Favorite)
            .DistinctBy(b => b.CardId)
            .Take(12)
            .ToList();

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var entries = new List<TimetableEntry>();
        foreach (var show in tracked)
        {
            var det = await _tmdb.LoadMediaDetailAsync(show.CardId, MediaType.Tv, ct);
            var lastSeason = det?.Seasons.LastOrDefault();
            if (lastSeason is null) continue;
            var eps = await _tmdb.LoadSeasonEpisodesAsync(show.CardId, lastSeason.SeasonNumber, ct);
            foreach (var ep in eps.Where(e => string.CompareOrdinal(e.AirDate, today) >= 0 || e.IsUpcoming))
            {
                entries.Add(new TimetableEntry(
                    UniqueKey: $"{show.CardId}_s{ep.SeasonNumber}_e{ep.EpisodeNumber}",
                    CardId: show.CardId,
                    SeriesName: show.Title,
                    PosterPath: show.PosterPath,
                    SeasonNumber: ep.SeasonNumber,
                    EpisodeNumber: ep.EpisodeNumber,
                    EpisodeName: ep.Name,
                    AirDate: ep.AirDate,
                    StillPath: ep.StillPath));
            }
        }
        if (entries.Count > 0) await _db.UpsertTimetableAsync(entries);
    }

    public async Task<string> ExportBackupJsonAsync()
    {
        var plugins = (await _db.GetPluginsAsync()).Select(p => p.Url).ToList();
        var bookmarks = await _db.GetBookmarksAsync();
        var timelines = await _db.GetAllTimelinesAsync();
        var payload = new PrismBackupPayload(1, _settingsRepo.CurrentSettings, plugins, bookmarks, timelines);
        return JsonSerializer.Serialize(payload, JsonHelpers.JsonOptions);
    }

    public async Task ImportBackupJsonAsync(string jsonText)
    {
        var payload = JsonSerializer.Deserialize<PrismBackupPayload>(jsonText, JsonHelpers.JsonOptions)
            ?? throw new InvalidOperationException("Неверный формат резервной копии");
        _settingsRepo.UpdateSettings(_ => payload.Settings);
        foreach (var url in payload.Plugins) await _db.UpsertPluginAsync(new InstalledPlugin(url));
        foreach (var b in payload.Bookmarks) await _db.UpsertBookmarkAsync(b);
        foreach (var t in payload.Timelines) await _db.UpsertTimelineAsync(t);
        BookmarksChanged?.Invoke();
        TimelinesChanged?.Invoke();
        PluginsChanged?.Invoke();
    }

    public async Task<List<(MediaItem Item, TimelineEntry Timeline)>> GetContinueWatchingAsync(int limit = 15)
    {
        var timelines = await _db.GetAllTimelinesAsync();
        var bookmarks = await _db.GetBookmarksAsync();
        var byCard = bookmarks
            .GroupBy(b => b.CardId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt).First().ToMediaItem());

        var result = new List<(MediaItem, TimelineEntry)>();
        var seenCards = new HashSet<int>();
        foreach (var t in timelines)
        {
            if (t.Percent < 1 || t.Percent >= 95) continue;
            if (!seenCards.Add(t.CardId)) continue;
            if (byCard.TryGetValue(t.CardId, out var item))
            {
                result.Add((item, t));
                if (result.Count >= limit) break;
            }
        }
        return result;
    }

    public async Task<WatchStatsSummary> GetWatchStatsAsync()
    {
        var bookmarks = await _db.GetBookmarksAsync();
        var timelines = await _db.GetAllTimelinesAsync();
        long totalMs = 0;
        int completedMovies = 0, completedEpisodes = 0, active = 0;
        foreach (var t in timelines)
        {
            var pos = t.PositionMs > 0
                ? t.PositionMs
                : (t.DurationMs > 0 && t.Percent > 0 ? (t.DurationMs * t.Percent) / 100L : 0L);
            totalMs += pos;
            if (t.Percent >= 88)
            {
                if (t.MediaType == MediaType.Tv || t.Season > 0 || t.Episode > 0) completedEpisodes++;
                else completedMovies++;
            }
            else if (t.Percent is >= 3 and <= 87)
            {
                active++;
            }
        }
        var histCount = bookmarks.Count(b => b.BookmarkType == BookmarkTypes.History);
        var bmCount = bookmarks.Count(b => b.BookmarkType != BookmarkTypes.History);
        return new WatchStatsSummary(totalMs, completedMovies, completedEpisodes, active, bmCount, histCount);
    }

    public async Task ImportExternalBookmarksAsync(IEnumerable<BookmarkEntry> items)
    {
        var any = false;
        foreach (var item in items)
        {
            await _db.UpsertBookmarkAsync(item);
            any = true;
        }
        if (any) BookmarksChanged?.Invoke();
    }
}

public sealed record WatchStatsSummary(
    long TotalWatchedMs,
    int CompletedMovies,
    int CompletedEpisodes,
    int ActiveInProgress,
    int BookmarksCount,
    int HistoryCount);
