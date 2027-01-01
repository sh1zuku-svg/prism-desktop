namespace Prism.Core.Models;

public record ParsedTorrentInfo
{
    public string Quality { get; init; } = "";
    public bool Hdr { get; init; }
    public string DolbyVision { get; init; } = "";
    public bool Is3d { get; init; }
    public bool HasSubtitles { get; init; }
    public IReadOnlyList<string> Voices { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Languages { get; init; } = Array.Empty<string>();
    public IReadOnlyList<int> Seasons { get; init; } = Array.Empty<int>();
    public string Year { get; init; } = "";
    public bool IsCamRip { get; init; }
}

public record TorrentResult
{
    public string Title { get; init; } = "";
    public string Tracker { get; init; } = "";
    public long SizeBytes { get; init; }
    public string SizeFormatted { get; init; } = "";
    public int Seeders { get; init; }
    public int Peers { get; init; }
    public string MagnetUri { get; init; } = "";
    public string Link { get; init; } = "";
    public long PublishTimeMillis { get; init; }
    public string PublishDateText { get; init; } = "";
    public string Hash { get; init; } = "";
    public bool Viewed { get; init; }
    public ParsedTorrentInfo Parsed { get; init; } = new();
}

public enum TorrentSort
{
    Popular,
    Seeders,
    Size,
    Name,
    Tracker,
    Date,
    Viewed
}

public record TorrentFilterState
{
    public IReadOnlySet<string> Quality { get; init; } = new HashSet<string>();
    public bool? Hdr { get; init; }
    public string? DolbyVision { get; init; }
    public bool? Subtitles { get; init; }
    public IReadOnlySet<string> Voices { get; init; } = new HashSet<string>();
    public IReadOnlySet<string> Trackers { get; init; } = new HashSet<string>();
    public IReadOnlySet<int> Seasons { get; init; } = new HashSet<int>();
    public IReadOnlySet<string> Languages { get; init; } = new HashSet<string>();
    public bool? Is3d { get; init; }
    public bool HideCamRip { get; init; }
    public TorrentSort Sort { get; init; } = TorrentSort.Popular;
}

public record TorrServerFileStat(
    int Id,
    string Path,
    long LengthBytes,
    bool Viewed = false,
    int? Season = null,
    int? Episode = null,
    string DisplayTitle = "");

public record TorrServerTorrent
{
    public string Hash { get; init; } = "";
    public string Title { get; init; } = "";
    public string Poster { get; init; } = "";
    public string Category { get; init; } = "";
    public long TorrentSize { get; init; }
    public long Timestamp { get; init; }
    public IReadOnlyList<TorrServerFileStat> Files { get; init; } = Array.Empty<TorrServerFileStat>();
}

public record TorrServerStatus(
    bool Connected,
    long CacheSizeBytes = 0,
    bool GstreamerAvailable = false,
    string ErrorMessage = "");

public record TorrServerLiveStats(
    long DownloadSpeedBytesPerSec = 0,
    int ActivePeers = 0,
    int TotalPeers = 0,
    int ConnectedSeeders = 0,
    long PreloadedBytes = 0,
    long PreloadSize = 0,
    string StatString = "",
    int StatCode = 0)
{
    public float PreloadFraction => PreloadSize > 0
        ? Math.Clamp((float)PreloadedBytes / PreloadSize, 0f, 1f)
        : 0f;

    public int PreloadPercent => Math.Clamp((int)(PreloadFraction * 100f), 0, 100);
}

public record TorrentPreset(
    string Id,
    string Name,
    string Description,
    string PrimaryUrl,
    string PrimaryKey,
    string SecondaryUrl = "",
    string SecondaryKey = "",
    LinkUseMode LinkMode = LinkUseMode.One);
