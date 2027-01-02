using Prism.Core.Data;
using Prism.Core.I18n;
using Prism.Core.Models;

namespace Prism.Core.Services;

public enum MoodPreset
{
    Adrenaline,
    Comedy,
    Mystery,
    SciFi,
    Drama,
    Anime,
    Family
}

public enum MoodMediaTarget
{
    Any,
    Movie,
    Tv
}

public enum MoodEra
{
    Any,
    Fresh,
    Modern,
    Classic
}

public static class MoodPickerService
{
    public static string GetPresetLabel(MoodPreset p) => p switch
    {
        MoodPreset.Adrenaline => L10n.T("Драйв и экшен", "Драйв та екшн", "Action & Adrenaline"),
        MoodPreset.Comedy => L10n.T("Комедия", "Комедія", "Comedy"),
        MoodPreset.Mystery => L10n.T("Детектив и триллер", "Детектив і трилер", "Mystery & Thriller"),
        MoodPreset.SciFi => L10n.T("Фантастика", "Фантастика", "Sci-Fi & Fantasy"),
        MoodPreset.Drama => L10n.T("Драма", "Драма", "Drama"),
        MoodPreset.Anime => L10n.T("Аниме", "Аніме", "Anime"),
        MoodPreset.Family => L10n.T("Семейное", "Сімейне", "Family"),
        _ => p.ToString()
    };

    public static DiscoverFilter BuildDiscoverFilter(
        MoodPreset preset,
        MoodMediaTarget target,
        double minRating,
        MoodEra era,
        int page = 1)
    {
        string category;
        bool isTv;

        if (preset == MoodPreset.Anime)
        {
            if (target == MoodMediaTarget.Movie)
            {
                category = "multmovie";
                isTv = false;
            }
            else
            {
                category = "anime";
                isTv = true;
            }
        }
        else
        {
            isTv = target switch
            {
                MoodMediaTarget.Tv => true,
                MoodMediaTarget.Movie => false,
                _ => page % 2 == 0
            };
            category = isTv ? "tv" : "movie";
        }

        IReadOnlyList<int> genres = preset switch
        {
            MoodPreset.Adrenaline => new[] { isTv ? 10759 : 28 },
            MoodPreset.Comedy => new[] { 35 },
            MoodPreset.Mystery => new[] { 9648 },
            MoodPreset.SciFi => new[] { isTv ? 10765 : 878 },
            MoodPreset.Drama => new[] { 18 },
            MoodPreset.Anime => new[] { 16 },
            MoodPreset.Family => new[] { 10751 },
            _ => Array.Empty<int>()
        };

        var currentYear = DateTime.UtcNow.Year;
        var (yearFrom, yearTo) = era switch
        {
            MoodEra.Fresh => ((currentYear - 3).ToString(), ""),
            MoodEra.Modern => ("2010", (currentYear - 4).ToString()),
            MoodEra.Classic => ("", "2009"),
            _ => ("", "")
        };

        double? ratingFrom = minRating > 0
            ? Math.Clamp(minRating, 0.0, 10.0)
            : null;

        return new DiscoverFilter
        {
            Category = category,
            GenreIds = genres,
            SortBy = "popularity.desc",
            YearFrom = yearFrom,
            YearTo = yearTo,
            RatingFrom = ratingFrom,
            Language = preset == MoodPreset.Anime ? "ja" : ""
        };
    }

    public static async Task<MediaItem?> PickRandomFromTmdbAsync(
        TmdbApi tmdb,
        MoodPreset preset,
        MoodMediaTarget target,
        double minRating,
        MoodEra era,
        IReadOnlySet<int>? excludeIds = null,
        CancellationToken ct = default)
    {
        var page = Random.Shared.Next(1, 6);
        var filter = BuildDiscoverFilter(preset, target, minRating, era, page);
        var items = await tmdb.DiscoverAsync(filter, page, ct);

        var candidates = FilterCandidates(items, excludeIds);
        if (candidates.Count == 0 && page != 1)
        {
            var fallbackFilter = BuildDiscoverFilter(preset, target, minRating, era, 1);
            items = await tmdb.DiscoverAsync(fallbackFilter, 1, ct);
            candidates = FilterCandidates(items, excludeIds);
        }

        if (candidates.Count == 0) return null;
        return candidates[Random.Shared.Next(candidates.Count)];
    }

    public static async Task<MediaItem?> PickRandomFromWatchlistAsync(
        PrismDatabase db,
        MoodMediaTarget target,
        IReadOnlySet<int>? excludeIds = null)
    {
        var tWatchLater = db.GetBookmarksAsync(BookmarkTypes.WatchLater);
        var tLook = db.GetBookmarksAsync(BookmarkTypes.Viewed);
        var tScheduled = db.GetBookmarksAsync(BookmarkTypes.Scheduled);
        await Task.WhenAll(tWatchLater, tLook, tScheduled);

        var candidates = tWatchLater.Result
            .Concat(tLook.Result)
            .Concat(tScheduled.Result)
            .DistinctBy(b => b.CardId)
            .Where(b => target switch
            {
                MoodMediaTarget.Movie => b.MediaType == MediaType.Movie,
                MoodMediaTarget.Tv => b.MediaType == MediaType.Tv,
                _ => true
            })
            .Where(b => excludeIds is null || !excludeIds.Contains(b.CardId))
            .ToList();

        if (candidates.Count == 0) return null;
        return candidates[Random.Shared.Next(candidates.Count)].ToMediaItem();
    }

    private static List<MediaItem> FilterCandidates(IReadOnlyList<MediaItem> items, IReadOnlySet<int>? excludeIds) =>
        items
            .Where(i => !string.IsNullOrWhiteSpace(i.Title))
            .Where(i => excludeIds is null || !excludeIds.Contains(i.Id))
            .ToList();
}
