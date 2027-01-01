using Prism.Core.I18n;

namespace Prism.Core.Models;

public record CubProfile
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Icon { get; init; } = "";
    public bool Child { get; init; }
    public int Age { get; init; }
}

public record CubAccount
{
    public string Token { get; init; } = "";
    public string Email { get; init; } = "";
    public string UserId { get; init; } = "";
    public CubProfile Profile { get; init; } = new();
    public bool IsLoggedIn => !string.IsNullOrWhiteSpace(Token);
}

public record CubDeviceAuth(
    string UserCode,
    string DeviceCode,
    string VerificationUrl,
    int ExpiresInSeconds = 600,
    int IntervalSeconds = 5);

public static class BookmarkTypes
{
    public const string Favorite = "book";
    public const string Like = "like";
    public const string WatchLater = "wath";
    public const string Viewed = "look";
    public const string Scheduled = "scheduled";
    public const string Continued = "continued";
    public const string Thrown = "thrown";
    public const string History = "history";

    public static (string Key, string Label)[] UserCategories => new[]
    {
        (Favorite, L10n.T("Избранное", "Вибране", "Favorites")),
        (WatchLater, L10n.T("Посмотреть позже", "Переглянути пізніше", "Watch Later")),
        (Like, L10n.T("Нравится", "Подобається", "Liked")),
        (Viewed, L10n.T("Просмотрено", "Переглянуто", "Watched")),
        (Scheduled, L10n.T("Запланировано", "Заплановано", "Planned")),
        (Continued, L10n.T("Смотрю", "Дивлюся", "Watching")),
        (Thrown, L10n.T("Брошено", "Кинуто", "Dropped"))
    };
}

public record BookmarkEntry
{
    public int CardId { get; init; }
    public string BookmarkType { get; init; } = BookmarkTypes.Favorite;
    public MediaType MediaType { get; init; } = MediaType.Movie;
    public string Title { get; init; } = "";
    public string OriginalTitle { get; init; } = "";
    public string Overview { get; init; } = "";
    public string? PosterPath { get; init; }
    public string? BackdropPath { get; init; }
    public string ReleaseDate { get; init; } = "";
    public double VoteAverage { get; init; }
    public string Source { get; init; } = "tmdb";
    public string? ImdbId { get; init; }
    public long UpdatedAt { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public MediaItem ToMediaItem() => new()
    {
        Id = CardId,
        MediaType = MediaType,
        Title = Title,
        OriginalTitle = OriginalTitle,
        Overview = Overview,
        PosterPath = PosterPath,
        BackdropPath = BackdropPath,
        ReleaseDate = ReleaseDate,
        VoteAverage = VoteAverage,
        Source = Source,
        ImdbId = ImdbId
    };
}

public record TimelineEntry
{
    public string TimelineKey { get; init; } = "";
    public int CardId { get; init; }
    public MediaType MediaType { get; init; } = MediaType.Movie;
    public int Season { get; init; }
    public int Episode { get; init; }
    public long PositionMs { get; init; }
    public long DurationMs { get; init; }
    public int Percent { get; init; }
    public long UpdatedAt { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}

public record CubNotice(
    string Id,
    string Date,
    string Title,
    string Text,
    MediaItem? Card = null,
    int Season = 0,
    int Episode = 0,
    string Voice = "");

public record CubSubscribeItem(MediaItem Card, string Voice = "", string Date = "");

public record CubAchievement(
    string Id,
    string Name,
    string Description,
    string IconUrl = "",
    bool Unlocked = false,
    int Progress = 0,
    int Target = 0);

public record CubExtensionItem(
    string Id,
    string Url,
    string Name,
    string Description = "",
    string Instruction = "",
    string Author = "",
    string IconUrl = "",
    string Color = "",
    int Installs = 0,
    string Price = "");

public record CubExtensionGroup(string Title, IReadOnlyList<CubExtensionItem> Items);

public record InstalledPlugin(
    string Url,
    string Name = "",
    bool Enabled = true,
    bool IsFromCub = false,
    long AddedAt = 0);

public record TimetableEntry(
    string UniqueKey,
    int CardId,
    string SeriesName,
    string? PosterPath,
    int SeasonNumber,
    int EpisodeNumber,
    string EpisodeName,
    string AirDate,
    string? StillPath = null);

public record PluginActionItem(string Id, string Title, string Subtitle = "", string CardKey = "");

public record PluginModalOption(
    int Index,
    string Title,
    string Subtitle = "",
    bool Selected = false,
    bool IsSeparator = false);

public record PluginUiModal(
    string ModalId,
    string Title,
    IReadOnlyList<PluginModalOption> Options,
    string Message = "");

public record PluginPlayRequest(
    string Title,
    string Url,
    IReadOnlyList<PlaybackEpisodeItem> Playlist);

public record PluginSettingParam(
    string Name,
    string Title,
    string Description = "",
    string Type = "toggle",
    string Value = "",
    IReadOnlyDictionary<string, string>? Values = null);

public record PluginSettingComponent(
    string Id,
    string Name,
    IReadOnlyList<PluginSettingParam> Params);
