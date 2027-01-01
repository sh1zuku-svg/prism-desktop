using Microsoft.Data.Sqlite;
using Prism.Core.Models;

namespace Prism.Core.Data;

public sealed class PrismDatabase : IDisposable
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public string DatabasePath { get; }

    public PrismDatabase(string? dbPath = null)
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PrismDesktop");
        Directory.CreateDirectory(baseDir);
        DatabasePath = string.IsNullOrWhiteSpace(dbPath)
            ? Path.Combine(baseDir, "prism_desktop.db")
            : dbPath;

        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void InitializeSchema()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS bookmarks (
                cardId INTEGER NOT NULL,
                bookmarkType TEXT NOT NULL,
                mediaType TEXT NOT NULL,
                title TEXT NOT NULL,
                originalTitle TEXT NOT NULL,
                overview TEXT NOT NULL,
                posterPath TEXT,
                backdropPath TEXT,
                releaseDate TEXT NOT NULL,
                voteAverage REAL NOT NULL,
                source TEXT NOT NULL,
                imdbId TEXT,
                updatedAt INTEGER NOT NULL,
                PRIMARY KEY (cardId, bookmarkType)
            );
            CREATE TABLE IF NOT EXISTS timelines (
                timelineKey TEXT PRIMARY KEY,
                cardId INTEGER NOT NULL,
                mediaType TEXT NOT NULL,
                season INTEGER NOT NULL DEFAULT 0,
                episode INTEGER NOT NULL DEFAULT 0,
                positionMs INTEGER NOT NULL DEFAULT 0,
                durationMs INTEGER NOT NULL DEFAULT 0,
                percent INTEGER NOT NULL DEFAULT 0,
                updatedAt INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS search_history (
                query TEXT PRIMARY KEY,
                timestamp INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS plugins (
                url TEXT PRIMARY KEY,
                name TEXT NOT NULL DEFAULT '',
                enabled INTEGER NOT NULL DEFAULT 1,
                isFromCub INTEGER NOT NULL DEFAULT 0,
                addedAt INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS timetable (
                uniqueKey TEXT PRIMARY KEY,
                cardId INTEGER NOT NULL,
                seriesName TEXT NOT NULL,
                posterPath TEXT,
                seasonNumber INTEGER NOT NULL,
                episodeNumber INTEGER NOT NULL,
                episodeName TEXT NOT NULL,
                airDate TEXT NOT NULL,
                stillPath TEXT
            );
            CREATE TABLE IF NOT EXISTS viewed_torrents (
                hash TEXT PRIMARY KEY,
                viewedAt INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS downloads (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                title TEXT NOT NULL,
                url TEXT NOT NULL,
                headersJson TEXT NOT NULL DEFAULT '{}',
                sourceType TEXT NOT NULL DEFAULT 'DIRECT',
                cardId INTEGER NOT NULL DEFAULT 0,
                mediaType TEXT NOT NULL DEFAULT 'movie',
                season INTEGER NOT NULL DEFAULT 0,
                episode INTEGER NOT NULL DEFAULT 0,
                posterPath TEXT,
                torrHash TEXT NOT NULL DEFAULT '',
                torrFileId INTEGER NOT NULL DEFAULT -1,
                filePath TEXT NOT NULL DEFAULT '',
                fileName TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL DEFAULT 'QUEUED',
                bytesDownloaded INTEGER NOT NULL DEFAULT 0,
                totalBytes INTEGER NOT NULL DEFAULT -1,
                speedBytesPerSec INTEGER NOT NULL DEFAULT 0,
                isHls INTEGER NOT NULL DEFAULT 0,
                hlsSegmentsDone INTEGER NOT NULL DEFAULT 0,
                hlsSegmentsTotal INTEGER NOT NULL DEFAULT 0,
                errorMessage TEXT,
                createdAt INTEGER NOT NULL,
                updatedAt INTEGER NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    // ---- Bookmarks ----
    public async Task<List<BookmarkEntry>> GetBookmarksAsync(string? type = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = type is null
            ? "SELECT * FROM bookmarks ORDER BY updatedAt DESC"
            : "SELECT * FROM bookmarks WHERE bookmarkType = $t ORDER BY updatedAt DESC";
        if (type is not null) cmd.Parameters.AddWithValue("$t", type);

        var list = new List<BookmarkEntry>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new BookmarkEntry
            {
                CardId = r.GetInt32(0),
                BookmarkType = r.GetString(1),
                MediaType = MediaTypeExtensions.FromApiValue(r.GetString(2)),
                Title = r.GetString(3),
                OriginalTitle = r.GetString(4),
                Overview = r.GetString(5),
                PosterPath = r.IsDBNull(6) ? null : r.GetString(6),
                BackdropPath = r.IsDBNull(7) ? null : r.GetString(7),
                ReleaseDate = r.GetString(8),
                VoteAverage = r.GetDouble(9),
                Source = r.GetString(10),
                ImdbId = r.IsDBNull(11) ? null : r.GetString(11),
                UpdatedAt = r.GetInt64(12)
            });
        }
        return list;
    }

    public async Task<HashSet<string>> GetCardBookmarkTypesAsync(int cardId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT bookmarkType FROM bookmarks WHERE cardId = $id";
        cmd.Parameters.AddWithValue("$id", cardId);
        var set = new HashSet<string>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) set.Add(r.GetString(0));
        return set;
    }

    public async Task UpsertBookmarkAsync(BookmarkEntry e)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT OR REPLACE INTO bookmarks
                (cardId, bookmarkType, mediaType, title, originalTitle, overview, posterPath, backdropPath, releaseDate, voteAverage, source, imdbId, updatedAt)
                VALUES ($cid, $bt, $mt, $t, $ot, $ov, $pp, $bp, $rd, $va, $src, $imdb, $ua)
                """;
            cmd.Parameters.AddWithValue("$cid", e.CardId);
            cmd.Parameters.AddWithValue("$bt", e.BookmarkType);
            cmd.Parameters.AddWithValue("$mt", e.MediaType.ApiValue());
            cmd.Parameters.AddWithValue("$t", e.Title);
            cmd.Parameters.AddWithValue("$ot", e.OriginalTitle);
            cmd.Parameters.AddWithValue("$ov", e.Overview);
            cmd.Parameters.AddWithValue("$pp", (object?)e.PosterPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$bp", (object?)e.BackdropPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$rd", e.ReleaseDate);
            cmd.Parameters.AddWithValue("$va", e.VoteAverage);
            cmd.Parameters.AddWithValue("$src", e.Source);
            cmd.Parameters.AddWithValue("$imdb", (object?)e.ImdbId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$ua", e.UpdatedAt);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task DeleteBookmarkAsync(int cardId, string type)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM bookmarks WHERE cardId = $cid AND bookmarkType = $bt";
            cmd.Parameters.AddWithValue("$cid", cardId);
            cmd.Parameters.AddWithValue("$bt", type);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task ClearBookmarksByTypeAsync(string type)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM bookmarks WHERE bookmarkType = $bt";
            cmd.Parameters.AddWithValue("$bt", type);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    // ---- Timelines ----
    public async Task<List<TimelineEntry>> GetAllTimelinesAsync()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM timelines ORDER BY updatedAt DESC";
        var list = new List<TimelineEntry>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadTimeline(r));
        return list;
    }

    public async Task<List<TimelineEntry>> GetTimelinesForCardAsync(int cardId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM timelines WHERE cardId = $id ORDER BY season ASC, episode ASC";
        cmd.Parameters.AddWithValue("$id", cardId);
        var list = new List<TimelineEntry>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadTimeline(r));
        return list;
    }

    public async Task<TimelineEntry?> GetTimelineAsync(string key)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM timelines WHERE timelineKey = $k LIMIT 1";
        cmd.Parameters.AddWithValue("$k", key);
        using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadTimeline(r) : null;
    }

    public async Task UpsertTimelineAsync(TimelineEntry t)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT OR REPLACE INTO timelines (timelineKey, cardId, mediaType, season, episode, positionMs, durationMs, percent, updatedAt)
                VALUES ($k, $cid, $mt, $s, $e, $pos, $dur, $pct, $ua)
                """;
            cmd.Parameters.AddWithValue("$k", t.TimelineKey);
            cmd.Parameters.AddWithValue("$cid", t.CardId);
            cmd.Parameters.AddWithValue("$mt", t.MediaType.ApiValue());
            cmd.Parameters.AddWithValue("$s", t.Season);
            cmd.Parameters.AddWithValue("$e", t.Episode);
            cmd.Parameters.AddWithValue("$pos", t.PositionMs);
            cmd.Parameters.AddWithValue("$dur", t.DurationMs);
            cmd.Parameters.AddWithValue("$pct", t.Percent);
            cmd.Parameters.AddWithValue("$ua", t.UpdatedAt);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    private static TimelineEntry ReadTimeline(SqliteDataReader r) => new()
    {
        TimelineKey = r.GetString(0),
        CardId = r.GetInt32(1),
        MediaType = MediaTypeExtensions.FromApiValue(r.GetString(2)),
        Season = r.GetInt32(3),
        Episode = r.GetInt32(4),
        PositionMs = r.GetInt64(5),
        DurationMs = r.GetInt64(6),
        Percent = r.GetInt32(7),
        UpdatedAt = r.GetInt64(8)
    };

    // ---- Search History ----
    public async Task<List<string>> GetSearchHistoryAsync(int limit = 20)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT query FROM search_history ORDER BY timestamp DESC LIMIT $lim";
        cmd.Parameters.AddWithValue("$lim", limit);
        var list = new List<string>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(r.GetString(0));
        return list;
    }

    public async Task AddSearchQueryAsync(string query)
    {
        var clean = query.Trim();
        if (string.IsNullOrWhiteSpace(clean)) return;
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR REPLACE INTO search_history (query, timestamp) VALUES ($q, $ts)";
            cmd.Parameters.AddWithValue("$q", clean);
            cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task ClearSearchHistoryAsync()
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM search_history";
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    // ---- Plugins ----
    public async Task<List<InstalledPlugin>> GetPluginsAsync()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT url, name, enabled, isFromCub, addedAt FROM plugins ORDER BY addedAt DESC";
        var list = new List<InstalledPlugin>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new InstalledPlugin(
                Url: r.GetString(0),
                Name: r.GetString(1),
                Enabled: r.GetInt32(2) != 0,
                IsFromCub: r.GetInt32(3) != 0,
                AddedAt: r.GetInt64(4)));
        }
        return list;
    }

    public async Task UpsertPluginAsync(InstalledPlugin p)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT OR REPLACE INTO plugins (url, name, enabled, isFromCub, addedAt)
                VALUES ($u, $n, $e, $c, $a)
                """;
            cmd.Parameters.AddWithValue("$u", p.Url);
            cmd.Parameters.AddWithValue("$n", p.Name);
            cmd.Parameters.AddWithValue("$e", p.Enabled ? 1 : 0);
            cmd.Parameters.AddWithValue("$c", p.IsFromCub ? 1 : 0);
            cmd.Parameters.AddWithValue("$a", p.AddedAt > 0 ? p.AddedAt : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task SetPluginEnabledAsync(string url, bool enabled)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE plugins SET enabled = $e WHERE url = $u";
            cmd.Parameters.AddWithValue("$e", enabled ? 1 : 0);
            cmd.Parameters.AddWithValue("$u", url);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task DeletePluginAsync(string url)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM plugins WHERE url = $u";
            cmd.Parameters.AddWithValue("$u", url);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    // ---- Timetable ----
    public async Task<List<TimetableEntry>> GetUpcomingTimetableAsync(string fromDate)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM timetable WHERE airDate >= $d ORDER BY airDate ASC, seasonNumber ASC, episodeNumber ASC";
        cmd.Parameters.AddWithValue("$d", fromDate);
        var list = new List<TimetableEntry>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadTimetable(r));
        return list;
    }

    public async Task<List<TimetableEntry>> GetReleasedInRangeAsync(string fromDate, string toDate)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM timetable WHERE airDate >= $f AND airDate <= $t ORDER BY airDate DESC";
        cmd.Parameters.AddWithValue("$f", fromDate);
        cmd.Parameters.AddWithValue("$t", toDate);
        var list = new List<TimetableEntry>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadTimetable(r));
        return list;
    }

    public async Task UpsertTimetableAsync(IEnumerable<TimetableEntry> entries)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            foreach (var e in entries)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT OR REPLACE INTO timetable (uniqueKey, cardId, seriesName, posterPath, seasonNumber, episodeNumber, episodeName, airDate, stillPath)
                    VALUES ($uk, $cid, $sn, $pp, $s, $ep, $en, $ad, $sp)
                    """;
                cmd.Parameters.AddWithValue("$uk", e.UniqueKey);
                cmd.Parameters.AddWithValue("$cid", e.CardId);
                cmd.Parameters.AddWithValue("$sn", e.SeriesName);
                cmd.Parameters.AddWithValue("$pp", (object?)e.PosterPath ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$s", e.SeasonNumber);
                cmd.Parameters.AddWithValue("$ep", e.EpisodeNumber);
                cmd.Parameters.AddWithValue("$en", e.EpisodeName);
                cmd.Parameters.AddWithValue("$ad", e.AirDate);
                cmd.Parameters.AddWithValue("$sp", (object?)e.StillPath ?? DBNull.Value);
                await cmd.ExecuteNonQueryAsync();
            }
            tx.Commit();
        }
        finally { _writeLock.Release(); }
    }

    private static TimetableEntry ReadTimetable(SqliteDataReader r) => new(
        UniqueKey: r.GetString(0),
        CardId: r.GetInt32(1),
        SeriesName: r.GetString(2),
        PosterPath: r.IsDBNull(3) ? null : r.GetString(3),
        SeasonNumber: r.GetInt32(4),
        EpisodeNumber: r.GetInt32(5),
        EpisodeName: r.GetString(6),
        AirDate: r.GetString(7),
        StillPath: r.IsDBNull(8) ? null : r.GetString(8));

    // ---- Viewed Torrents ----
    public async Task<HashSet<string>> GetViewedTorrentHashesAsync()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT hash FROM viewed_torrents";
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) set.Add(r.GetString(0));
        return set;
    }

    public async Task MarkTorrentViewedAsync(string hash)
    {
        if (string.IsNullOrWhiteSpace(hash)) return;
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR REPLACE INTO viewed_torrents (hash, viewedAt) VALUES ($h, $ts)";
            cmd.Parameters.AddWithValue("$h", hash);
            cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    // ---- Downloads ----
    public async Task<List<DownloadEntity>> GetDownloadsAsync(int? cardId = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = cardId is null
            ? "SELECT * FROM downloads ORDER BY createdAt DESC"
            : "SELECT * FROM downloads WHERE cardId = $cid ORDER BY season ASC, episode ASC, createdAt DESC";
        if (cardId is not null) cmd.Parameters.AddWithValue("$cid", cardId.Value);
        var list = new List<DownloadEntity>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadDownload(r));
        return list;
    }

    public async Task<DownloadEntity?> GetDownloadByIdAsync(long id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM downloads WHERE id = $id LIMIT 1";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadDownload(r) : null;
    }

    public async Task<DownloadEntity?> FindDownloadByUrlAsync(string url)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM downloads WHERE url = $u AND status != 'CANCELLED' LIMIT 1";
        cmd.Parameters.AddWithValue("$u", url);
        using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadDownload(r) : null;
    }

    public async Task<long> InsertDownloadAsync(DownloadEntity d)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO downloads
                (title, url, headersJson, sourceType, cardId, mediaType, season, episode, posterPath, torrHash, torrFileId, filePath, fileName, status, bytesDownloaded, totalBytes, speedBytesPerSec, isHls, hlsSegmentsDone, hlsSegmentsTotal, errorMessage, createdAt, updatedAt)
                VALUES ($title, $url, $hdr, $st, $cid, $mt, $s, $e, $pp, $th, $tfid, $fp, $fn, $status, $bd, $tb, $spd, $hls, $hsd, $hst, $err, $ca, $ua);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$title", d.Title);
            cmd.Parameters.AddWithValue("$url", d.Url);
            cmd.Parameters.AddWithValue("$hdr", d.HeadersJson);
            cmd.Parameters.AddWithValue("$st", d.SourceType);
            cmd.Parameters.AddWithValue("$cid", d.CardId);
            cmd.Parameters.AddWithValue("$mt", d.MediaType.ApiValue());
            cmd.Parameters.AddWithValue("$s", d.Season);
            cmd.Parameters.AddWithValue("$e", d.Episode);
            cmd.Parameters.AddWithValue("$pp", (object?)d.PosterPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$th", d.TorrHash);
            cmd.Parameters.AddWithValue("$tfid", d.TorrFileId);
            cmd.Parameters.AddWithValue("$fp", d.FilePath);
            cmd.Parameters.AddWithValue("$fn", d.FileName);
            cmd.Parameters.AddWithValue("$status", d.Status);
            cmd.Parameters.AddWithValue("$bd", d.BytesDownloaded);
            cmd.Parameters.AddWithValue("$tb", d.TotalBytes);
            cmd.Parameters.AddWithValue("$spd", d.SpeedBytesPerSec);
            cmd.Parameters.AddWithValue("$hls", d.IsHls ? 1 : 0);
            cmd.Parameters.AddWithValue("$hsd", d.HlsSegmentsDone);
            cmd.Parameters.AddWithValue("$hst", d.HlsSegmentsTotal);
            cmd.Parameters.AddWithValue("$err", (object?)d.ErrorMessage ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$ca", d.CreatedAt);
            cmd.Parameters.AddWithValue("$ua", d.UpdatedAt);
            var idObj = await cmd.ExecuteScalarAsync();
            return Convert.ToInt64(idObj);
        }
        finally { _writeLock.Release(); }
    }

    public async Task UpdateDownloadStatusAsync(long id, string status, string? errorMessage)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE downloads SET status = $st, speedBytesPerSec = 0, errorMessage = $err, updatedAt = $ua WHERE id = $id";
            cmd.Parameters.AddWithValue("$st", status);
            cmd.Parameters.AddWithValue("$err", (object?)errorMessage ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$ua", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task UpdateDownloadProgressAsync(long id, long bytes, long total, long speed, int hlsDone = 0, int hlsTotal = 0)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE downloads
                SET bytesDownloaded = $bd, totalBytes = $tb, speedBytesPerSec = $spd,
                    hlsSegmentsDone = CASE WHEN $ht > 0 THEN $hd ELSE hlsSegmentsDone END,
                    hlsSegmentsTotal = CASE WHEN $ht > 0 THEN $ht ELSE hlsSegmentsTotal END,
                    updatedAt = $ua
                WHERE id = $id
                """;
            cmd.Parameters.AddWithValue("$bd", bytes);
            cmd.Parameters.AddWithValue("$tb", total);
            cmd.Parameters.AddWithValue("$spd", speed);
            cmd.Parameters.AddWithValue("$hd", hlsDone);
            cmd.Parameters.AddWithValue("$ht", hlsTotal);
            cmd.Parameters.AddWithValue("$ua", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task DeleteDownloadByIdAsync(long id)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM downloads WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    public async Task DeleteFinishedAndFailedDownloadsAsync()
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM downloads WHERE status IN ('COMPLETED', 'FAILED', 'CANCELLED')";
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _writeLock.Release(); }
    }

    private static DownloadEntity ReadDownload(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Title = r.GetString(1),
        Url = r.GetString(2),
        HeadersJson = r.GetString(3),
        SourceType = r.GetString(4),
        CardId = r.GetInt32(5),
        MediaType = MediaTypeExtensions.FromApiValue(r.GetString(6)),
        Season = r.GetInt32(7),
        Episode = r.GetInt32(8),
        PosterPath = r.IsDBNull(9) ? null : r.GetString(9),
        TorrHash = r.GetString(10),
        TorrFileId = r.GetInt32(11),
        FilePath = r.GetString(12),
        FileName = r.GetString(13),
        Status = r.GetString(14),
        BytesDownloaded = r.GetInt64(15),
        TotalBytes = r.GetInt64(16),
        SpeedBytesPerSec = r.GetInt64(17),
        IsHls = r.GetInt32(18) != 0,
        HlsSegmentsDone = r.GetInt32(19),
        HlsSegmentsTotal = r.GetInt32(20),
        ErrorMessage = r.IsDBNull(21) ? null : r.GetString(21),
        CreatedAt = r.GetInt64(22),
        UpdatedAt = r.GetInt64(23)
    };

    public void Dispose()
    {
        try
        {
            using var conn = new SqliteConnection(_connectionString);
            SqliteConnection.ClearPool(conn);
        }
        catch { /* ignore */ }
        _writeLock.Dispose();
    }
}
