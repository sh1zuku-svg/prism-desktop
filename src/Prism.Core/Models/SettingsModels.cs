namespace Prism.Core.Models;

public enum DesktopVisualStyle
{
    AutoOs,      // Win11 Mica+Rounded, Win10 Acrylic+Sharp
    Windows11,   // Force Win11 Mica look
    Windows10,   // Force Win10 Acrylic Fluent look
    PrismCinema  // Signature dark cinema UI with dynamic poster accent
}

public enum ThemeMode
{
    System,
    Dark,
    Light
}

public enum AccentPalette
{
    SystemWindows,
    PrismGold,
    CinemaCrimson,
    OceanBlue,
    Emerald,
    Violet
}

public enum ParserType
{
    Jackett,
    Prowlarr,
    TorrServer
}

public enum LinkUseMode
{
    One,
    Two,
    Both
}

public enum ResumeMode
{
    Continue,
    Ask,
    Again
}

public enum StartPage
{
    Main,
    Feed,
    Bookmarks,
    History,
    MyTorrents
}

public sealed record TorrServerProfile(
    string Id,
    string Name,
    string Url,
    bool AuthEnabled = false,
    string Login = "",
    string Password = "");

public record AppSettings
{
    // Desktop Visual Style & Theme
    public DesktopVisualStyle VisualStyle { get; init; } = DesktopVisualStyle.AutoOs;
    public ThemeMode ThemeMode { get; init; } = ThemeMode.System;
    public AccentPalette AccentPalette { get; init; } = AccentPalette.SystemWindows;

    // Interface & Language
    public string AppLanguage { get; init; } = "ru";
    public string TmdbLanguage { get; init; } = "ru";
    public StartPage StartPage { get; init; } = StartPage.Main;
    public bool ShowCardQuality { get; init; } = true;
    public bool ShowCardEpisodes { get; init; } = true;
    public bool ShowCardReactions { get; init; } = true;
    public bool ShowAdultContent { get; init; } = false;
    public bool BlockLgbtContent { get; init; } = false;
    public bool OnlyReleased { get; init; } = false;

    // Source & Mirrors & Proxy
    public string CatalogSource { get; init; } = "tmdb";
    public string PosterSize { get; init; } = "w300";
    public string CubDomain { get; init; } = "cub.best";
    public IReadOnlyList<string> CustomCubMirrors { get; init; } = Array.Empty<string>();
    public bool UseTmdbProxy { get; init; } = false;
    public string TmdbProxyApi { get; init; } = "";
    public string TmdbProxyImage { get; init; } = "";

    // Desktop Player (libmpv + External)
    public bool UseExternalPlayer { get; init; } = false;
    public string ExternalPlayerPath { get; init; } = "";
    public string DefaultQuality { get; init; } = "1080";
    public int RewindSeconds { get; init; } = 15;
    public ResumeMode ResumeMode { get; init; } = ResumeMode.Ask;
    public bool AutoPlayNextEpisode { get; init; } = true;
    public int SubtitlesSize { get; init; } = 42;
    public bool HardwareDecoding { get; init; } = true;
    public bool NightModeAudio { get; init; } = false;
    public bool AutoSkipIntro { get; init; } = false;
    public bool AniSkipEnabled { get; init; } = true;
    public bool DiscordRichPresenceEnabled { get; init; } = true;
    public string DiscordApplicationId { get; init; } = "";
    public bool WindowsSmtcEnabled { get; init; } = true;
    public bool MinimizeToTrayOnClose { get; init; } = true;

    // Torrent Parser & Filters
    public ParserType ParserType { get; init; } = ParserType.Jackett;
    public LinkUseMode ParserUseLink { get; init; } = LinkUseMode.One;
    public int ParserTimeoutSeconds { get; init; } = 15;
    public bool ParseInGlobalSearch { get; init; } = true;
    public string JackettUrl { get; init; } = "https://jac-red.ru";
    public string JackettKey { get; init; } = "";
    public string JackettUrlTwo { get; init; } = "https://jac.red";
    public string JackettKeyTwo { get; init; } = "";
    public bool JackettHealthyOnly { get; init; } = false;
    public string ProwlarrUrl { get; init; } = "";
    public string ProwlarrKey { get; init; } = "";
    public string ProwlarrUrlTwo { get; init; } = "";
    public string ProwlarrKeyTwo { get; init; } = "";
    public string TorrserverSearchType { get; init; } = "both";
    public TorrentSort DefaultTorrentSort { get; init; } = TorrentSort.Popular;
    public IReadOnlyList<string> PreferredTorrentVoices { get; init; } = Array.Empty<string>();
    public bool HideCamRipTorrents { get; init; } = false;

    // TorrServer (Embedded + External + Profiles)
    public bool UseEmbeddedTorrServer { get; init; } = true;
    public int EmbeddedTorrServerPort { get; init; } = 8090;
    public bool AutoStartEmbeddedTorrServer { get; init; } = true;
    public string TorrserverUrl { get; init; } = "";
    public string TorrserverUrlTwo { get; init; } = "";
    public LinkUseMode TorrserverUseLink { get; init; } = LinkUseMode.One;
    public bool TorrserverAuthEnabled { get; init; } = false;
    public string TorrserverLogin { get; init; } = "";
    public string TorrserverPassword { get; init; } = "";
    public bool TorrserverSaveToDb { get; init; } = false;
    public bool TorrserverPreload { get; init; } = true;
    public bool TorrserverTrackTimecode { get; init; } = true;
    public IReadOnlyList<TorrServerProfile> TorrserverProfiles { get; init; } = Array.Empty<TorrServerProfile>();
    public string ActiveTorrServerProfileId { get; init; } = "";

    // Downloads
    public string DownloadsDirectory { get; init; } = "";
    public int MaxConcurrentDownloads { get; init; } = 2;
    public bool SmartDownloadsEnabled { get; init; } = false;

    // Account, Trackers, Security & Updates
    public bool AccountSyncEnabled { get; init; } = true;
    public string ParentalPin { get; init; } = "";
    public bool LockSettingsWithPin { get; init; } = false;
    public bool LockExtensionsWithPin { get; init; } = false;
    public bool AutoCheckUpdates { get; init; } = true;
    public string SkippedUpdateTag { get; init; } = "";
    public bool EpisodeNotificationsEnabled { get; init; } = true;
    public bool LanReceiverEnabled { get; init; } = true;
    public int LanReceiverPort { get; init; } = 8195;
    public int IntroSkipSeconds { get; init; } = 85;
    public string TraktClientId { get; init; } = "";
    public string TraktClientSecret { get; init; } = "";
    public string TraktAccessToken { get; init; } = "";
    public string TraktRefreshToken { get; init; } = "";
    public string TraktUsername { get; init; } = "";
    public bool TraktAutoScrobble { get; init; } = true;
    public string ShikimoriAccessToken { get; init; } = "";
    public string ShikimoriUsername { get; init; } = "";
    public bool ShikimoriAutoScrobble { get; init; } = true;

    public TorrServerProfile? ActiveTorrServerProfile =>
        TorrserverProfiles.FirstOrDefault(p => p.Id == ActiveTorrServerProfileId && !string.IsNullOrWhiteSpace(p.Url));

    public string ActiveTorrServerUrl
    {
        get
        {
            var prof = ActiveTorrServerProfile;
            if (prof is not null)
                return prof.Url.Trim().TrimEnd('/');
            if (UseEmbeddedTorrServer)
                return $"http://127.0.0.1:{EmbeddedTorrServerPort}";
            var raw = TorrserverUseLink == LinkUseMode.Two
                ? (string.IsNullOrWhiteSpace(TorrserverUrlTwo) ? TorrserverUrl : TorrserverUrlTwo)
                : (string.IsNullOrWhiteSpace(TorrserverUrl) ? TorrserverUrlTwo : TorrserverUrl);
            return raw.Trim().TrimEnd('/');
        }
    }

    public (bool Enabled, string Login, string Password) EffectiveTorrServerAuth()
    {
        var prof = ActiveTorrServerProfile;
        return prof is not null
            ? (prof.AuthEnabled, prof.Login, prof.Password)
            : (TorrserverAuthEnabled, TorrserverLogin, TorrserverPassword);
    }
}

public static class DownloadStatus
{
    public const string Queued = "QUEUED";
    public const string Downloading = "DOWNLOADING";
    public const string Paused = "PAUSED";
    public const string Completed = "COMPLETED";
    public const string Failed = "FAILED";
    public const string Cancelled = "CANCELLED";
}

public record DownloadEntity
{
    public long Id { get; init; }
    public string Title { get; init; } = "";
    public string Url { get; init; } = "";
    public string HeadersJson { get; init; } = "{}";
    public string SourceType { get; init; } = "DIRECT";
    public int CardId { get; init; }
    public MediaType MediaType { get; init; } = MediaType.Movie;
    public int Season { get; init; }
    public int Episode { get; init; }
    public string? PosterPath { get; init; }
    public string TorrHash { get; init; } = "";
    public int TorrFileId { get; init; } = -1;
    public string FilePath { get; init; } = "";
    public string FileName { get; init; } = "";
    public string Status { get; init; } = DownloadStatus.Queued;
    public long BytesDownloaded { get; init; }
    public long TotalBytes { get; init; } = -1;
    public long SpeedBytesPerSec { get; init; }
    public bool IsHls { get; init; }
    public int HlsSegmentsDone { get; init; }
    public int HlsSegmentsTotal { get; init; }
    public string? ErrorMessage { get; init; }
    public long CreatedAt { get; init; }
    public long UpdatedAt { get; init; }
}

public record DownloadRequest(
    string Url,
    string Title,
    IReadOnlyDictionary<string, string>? Headers = null,
    string SourceType = "DIRECT",
    int CardId = 0,
    MediaType MediaType = MediaType.Movie,
    int Season = 0,
    int Episode = 0,
    string? PosterPath = null,
    string TorrHash = "",
    int TorrFileId = -1);

public record DownloadStorageStats(
    long UsedBytes,
    long AvailableBytes,
    int CompletedCount,
    int ActiveCount);
