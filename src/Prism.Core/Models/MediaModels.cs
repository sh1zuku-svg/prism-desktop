using System.Text.Json.Serialization;

namespace Prism.Core.Models;

public enum MediaType
{
    Movie,
    Tv
}

public static class MediaTypeExtensions
{
    public static string ApiValue(this MediaType mt) => mt == MediaType.Tv ? "tv" : "movie";
    public static MediaType FromApiValue(string? value) =>
        string.Equals(value, "tv", StringComparison.OrdinalIgnoreCase) ? MediaType.Tv : MediaType.Movie;
}

public record MediaItem
{
    public int Id { get; init; }
    public string Title { get; init; } = "";
    public string OriginalTitle { get; init; } = "";
    public string Overview { get; init; } = "";
    public string? PosterPath { get; init; }
    public string? BackdropPath { get; init; }
    public string ReleaseDate { get; init; } = "";
    public double VoteAverage { get; init; }
    public int VoteCount { get; init; }
    public IReadOnlyList<int> GenreIds { get; init; } = Array.Empty<int>();
    public string OriginalLanguage { get; init; } = "";
    public double Popularity { get; init; }
    public bool Adult { get; init; }
    public MediaType MediaType { get; init; } = MediaType.Movie;
    public string Source { get; init; } = "tmdb";
    public string? ImdbId { get; init; }
    public string? ImdbRating { get; init; }
    public string? KpRating { get; init; }
    public string? ReleaseQuality { get; init; }

    public string Year => ReleaseDate.Length >= 4 ? ReleaseDate[..4] : "";
}

public record ContentRow(
    string Id,
    string Title,
    IReadOnlyList<MediaItem> Items,
    bool IsWide = false,
    bool HasMore = true,
    string Source = "tmdb",
    string ApiPath = "",
    MediaType MediaType = MediaType.Movie);

public record GenreInfo(int Id, string Name);

public record PersonSummary(int Id, string Name, string CharacterOrRole = "", string? ProfilePath = null);

public record TrailerItem(string Key, string Name, string Site = "YouTube", string Type = "Trailer");

public record SeasonSummary(int SeasonNumber, string Name, int EpisodeCount, string AirDate = "", string? PosterPath = null);

public record EpisodeInfo(
    int Id,
    int SeasonNumber,
    int EpisodeNumber,
    string Name,
    string Overview = "",
    string AirDate = "",
    string? StillPath = null,
    int RuntimeMinutes = 0,
    double VoteAverage = 0.0,
    bool IsUpcoming = false);

public record CollectionSummary(int Id, string Name, IReadOnlyList<MediaItem> Parts);

public record MediaDetail
{
    public MediaItem Item { get; init; } = new();
    public string Tagline { get; init; } = "";
    public int RuntimeMinutes { get; init; }
    public string ReleaseDateFull { get; init; } = "";
    public string Status { get; init; } = "";
    public long Budget { get; init; }
    public long Revenue { get; init; }
    public int SeasonsCount { get; init; }
    public int EpisodesCount { get; init; }
    public IReadOnlyList<string> Studios { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Genres { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Countries { get; init; } = Array.Empty<string>();
    public string PgRating { get; init; } = "";
    public IReadOnlyList<PersonSummary> Cast { get; init; } = Array.Empty<PersonSummary>();
    public IReadOnlyList<PersonSummary> Directors { get; init; } = Array.Empty<PersonSummary>();
    public IReadOnlyList<TrailerItem> Trailers { get; init; } = Array.Empty<TrailerItem>();
    public IReadOnlyList<SeasonSummary> Seasons { get; init; } = Array.Empty<SeasonSummary>();
    public IReadOnlyList<MediaItem> Recommendations { get; init; } = Array.Empty<MediaItem>();
    public IReadOnlyList<MediaItem> Similar { get; init; } = Array.Empty<MediaItem>();
    public CollectionSummary? Collection { get; init; }
}

public record PersonDetail(
    int Id,
    string Name,
    string KnownForDepartment = "",
    string Biography = "",
    string Birthday = "",
    string PlaceOfBirth = "",
    string? ProfilePath = null,
    IReadOnlyList<MediaItem>? MovieCredits = null,
    IReadOnlyList<MediaItem>? TvCredits = null);

public record ReactionItem(string Type, int Counter);

public record CommentItem(
    string Id,
    string Author,
    string AvatarUrl,
    string Text,
    string Date,
    int Likes = 0);

public record ExternalRatings(string? KpRating, string? ImdbRating);

public record DiscoverFilter
{
    public string Category { get; init; } = "movie"; // movie | tv | multmovie | multtv | anime
    public IReadOnlyList<int> GenreIds { get; init; } = Array.Empty<int>();
    public string SortBy { get; init; } = "popularity.desc";
    public string YearFrom { get; init; } = "";
    public string YearTo { get; init; } = "";
    public double? RatingFrom { get; init; }
    public double? RatingTo { get; init; }
    public string Language { get; init; } = "";
    public string Country { get; init; } = "";
    public string PgRating { get; init; } = "";
}

public record PlaybackEpisodeItem(
    string Title,
    string StreamUrl,
    int Season = 0,
    int Episode = 0,
    int FileIndex = -1);

public record PlaybackQueueContext(
    string TorrHash = "",
    IReadOnlyList<PlaybackEpisodeItem>? Items = null,
    int CurrentIndex = 0,
    int CardId = 0,
    MediaType MediaType = MediaType.Movie,
    string? PosterPath = null,
    string? MediaTitle = null,
    string? Year = null,
    double VoteAverage = 0,
    string? PgRating = null,
    int RuntimeMinutes = 0,
    string? ExternalRatingSummary = null);
