using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed class PrismContainer : IDisposable
{
    public HttpClient Http { get; }
    public PrismDatabase Database { get; }
    public SettingsRepository SettingsRepo { get; }
    public LampaMirrors Mirrors { get; }
    public TmdbApi Tmdb { get; }
    public CubApi Cub { get; }
    public RatingsApi Ratings { get; }
    public TorrentParserClient TorrentParser { get; }
    public TorrServerClient TorrServer { get; }
    public TorrServerProcessManager TorrServerProcess { get; }
    public PrismDownloadManager DownloadManager { get; }
    public PrismRepository Repository { get; }
    public AppUpdater Updater { get; }
    public OnlineSubtitleService OnlineSubtitles { get; }
    public SyncBackupService SyncBackup { get; }
    public TrackerSyncService TrackerSync { get; }

    public PlaybackQueueContext? ActivePlaybackQueue { get; set; }

    public PrismContainer(string? appDataDir = null, string? currentVersion = "1.0.0")
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            MaxConnectionsPerServer = 16
        };
        Http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };

        Database = new PrismDatabase(appDataDir is null ? null : Path.Combine(appDataDir, "prism_desktop.db"));
        SettingsRepo = new SettingsRepository(appDataDir);
        Mirrors = new LampaMirrors(Http, SettingsRepo);
        Tmdb = new TmdbApi(Http, SettingsRepo);
        Cub = new CubApi(Http, SettingsRepo, Mirrors, Tmdb);
        Ratings = new RatingsApi(Http);
        TorrentParser = new TorrentParserClient(Http, SettingsRepo, Database);
        TorrServer = new TorrServerClient(Http, SettingsRepo);
        TorrServerProcess = new TorrServerProcessManager(Http, SettingsRepo);
        DownloadManager = new PrismDownloadManager(Http, Database, SettingsRepo);
        Repository = new PrismRepository(Database, SettingsRepo, Tmdb, Cub);
        Updater = new AppUpdater(Http, currentVersion ?? "1.0.0");
        OnlineSubtitles = new OnlineSubtitleService(Http);
        SyncBackup = new SyncBackupService(Database, SettingsRepo);
        TrackerSync = new TrackerSyncService(Http);
    }

    public void Dispose()
    {
        TorrServerProcess.Dispose();
        Database.Dispose();
        Http.Dispose();
    }
}
