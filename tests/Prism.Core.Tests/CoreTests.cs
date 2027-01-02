using System.Text.Json.Nodes;
using Prism.Core.Data;
using Prism.Core.Models;
using Prism.Core.Services;
using Xunit;

namespace Prism.Core.Tests;

public class CoreTests
{
    [Fact]
    public void TorrentTitleParser_ExtractsQualityHdrDvVoicesAndSeasons()
    {
        var title = "The.Last.of.Us.S01-S02.2023.2160p.UHD.HDR10+.Dolby.Vision.MP4.LostFilm.HDRezka";
        var parsed = TorrentTitleParser.Parse(title);
        Assert.Equal("4k", parsed.Quality);
        Assert.True(parsed.Hdr);
        Assert.Equal("Dolby Vision TV", parsed.DolbyVision);
        Assert.Contains("LostFilm", parsed.Voices);
        Assert.Contains("HDRezka", parsed.Voices);
        Assert.Equal(new[] { 1, 2 }, parsed.Seasons);
        Assert.Equal("2023", parsed.Year);
    }

    [Fact]
    public void TorrentTitleParser_ParsesSizesCorrectly()
    {
        Assert.Equal(1024L * 1024L * 1024L * 4L, TorrentTitleParser.ParseSizeToBytes("4.0 GiB"));
        Assert.Equal(512L * 1024L * 1024L, TorrentTitleParser.ParseSizeToBytes("512 МБ"));
        Assert.Equal("2.00 ГБ", TorrentTitleParser.FormatBytes(2L * 1024L * 1024L * 1024L));
    }

    [Fact]
    public void HlsPlaylistParser_PicksBestVariantAndParsesAes128Segments()
    {
        var master = """
            #EXTM3U
            #EXT-X-STREAM-INF:BANDWIDTH=900000
            low/index.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=5500000
            high/index.m3u8
            """;
        Assert.Equal(
            "https://cdn.example/show/high/index.m3u8",
            HlsPlaylistParser.PickHighestBandwidthVariant(master, "https://cdn.example/show/master.m3u8"));

        var media = """
            #EXTM3U
            #EXT-X-KEY:METHOD=AES-128,URI="/k/1.key",IV=0x00000000000000000000000000000002
            #EXTINF:4.0,
            seg0.ts
            #EXTINF:4.0,
            seg1.ts
            """;
        var segs = HlsPlaylistParser.ParseSegments(media, "https://cdn.example/show/high/index.m3u8");
        Assert.Equal(2, segs.Count);
        Assert.Equal("https://cdn.example/show/high/seg0.ts", segs[0].Url);
        Assert.Equal("https://cdn.example/k/1.key", segs[0].KeyUri);
        Assert.Equal("AES-128", segs[0].KeyMethod);
        Assert.Equal(1048576L, HlsPlaylistParser.ParseContentRangeTotal("bytes 0-524287/1048576"));
    }

    [Fact]
    public void RatingsApi_ExtractsXmlAndWikidataClaims()
    {
        var xml = "<rating><kp_rating num_vote=\"100\">8.76</kp_rating><imdb_rating>8.5</imdb_rating></rating>";
        var (kp, imdb) = RatingsApi.ParseKinopoiskRatingXml(xml);
        Assert.Equal("8.8", kp);
        Assert.Equal("8.5", imdb);

        var wd = """
            {"entities":{"Q1":{"claims":{"P2603":[{"mainsnak":{"datavalue":{"value":"435"}}}],"P345":[{"mainsnak":{"datavalue":{"value":"tt0120689"}}}]}}}}
            """;
        var (kId, iId) = RatingsApi.ParseWikidataIdsFromJson(wd, "Q1");
        Assert.Equal("435", kId);
        Assert.Equal("tt0120689", iId);
    }

    [Fact]
    public void TorrServerClient_ParsesLiveStatsAndSemVer()
    {
        var obj = JsonNode.Parse("""
            {"download_speed":10485760.0,"active_peers":12,"total_peers":30,"connected_seeders":6,"preloaded_bytes":8388608,"preload_size":33554432,"stat_string":"Torrent preload","stat":2}
            """) as JsonObject;
        var st = TorrServerClient.ParseLiveStats(obj!);
        Assert.Equal(10485760L, st.DownloadSpeedBytesPerSec);
        Assert.Equal(25, st.PreloadPercent);
        Assert.Equal("Torrent preload", st.StatString);

        Assert.True(AppUpdater.CompareSemVer("1.2.0", "1.1.9") > 0);
        Assert.Equal(0, AppUpdater.CompareSemVer("v1.0.0", "1.0.0"));
    }

    [Fact]
    public async Task PrismDatabase_RoundTripsBookmarksAndDownloads()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"prism_test_{Guid.NewGuid():N}.db");
        try
        {
            using (var db = new PrismDatabase(tempDb))
            {
                await db.UpsertBookmarkAsync(new BookmarkEntry
                {
                    CardId = 435,
                    BookmarkType = BookmarkTypes.Favorite,
                    MediaType = MediaType.Movie,
                    Title = "Зелёная миля"
                });
                var bm = await db.GetBookmarksAsync(BookmarkTypes.Favorite);
                Assert.Single(bm);
                Assert.Equal("Зелёная миля", bm[0].Title);

                var id = await db.InsertDownloadAsync(new DownloadEntity
                {
                    Title = "Film.mkv",
                    Url = "http://127.0.0.1:8090/stream/Film.mkv?link=abc&index=1&play",
                    CardId = 435,
                    Status = DownloadStatus.Queued
                });
                await db.UpdateDownloadProgressAsync(id, 500, 1000, 250);
                var loaded = await db.GetDownloadByIdAsync(id);
                Assert.NotNull(loaded);
                Assert.Equal(500L, loaded!.BytesDownloaded);
                Assert.Equal(1000L, loaded.TotalBytes);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var p = tempDb + suffix;
                try { if (File.Exists(p)) File.Delete(p); } catch { /* Windows temp cleanup best effort */ }
            }
        }
    }

    [Fact]
    public void NormalizeBaseUrl_HandlesLocalIpsAndJacredMigration()
    {
        Assert.Equal("http://192.168.1.50:8090", JsonHelpers.NormalizeBaseUrl("192.168.1.50:8090/"));
        Assert.Equal("https://jac.red", JsonHelpers.NormalizeBaseUrl("jacred.xyz"));
    }

    [Fact]
    public void L10n_SwitchesRuUkEnTranslationsAndFormatsBytes()
    {
        var prev = Prism.Core.I18n.L10n.CurrentLanguage;
        var events = 0;
        void Handler() => events++;
        Prism.Core.I18n.L10n.LanguageChanged += Handler;
        try
        {
            Prism.Core.I18n.L10n.SetLanguage("en");
            Assert.Equal("en", Prism.Core.I18n.L10n.CurrentLanguage);
            Assert.Equal("Home", Prism.Core.I18n.L10n.Current.NavHome);
            Assert.Equal("Settings", Prism.Core.I18n.L10n.Current.SettingsTitle);
            Assert.Equal("2.00 GB", TorrentTitleParser.FormatBytes(2L * 1024L * 1024L * 1024L));
            Assert.Equal("Favorites", BookmarkTypes.UserCategories[0].Label);
            Assert.Equal("Action", TmdbApi.MovieGenres[0].Name);

            Prism.Core.I18n.L10n.SetLanguage("uk");
            Assert.Equal("uk", Prism.Core.I18n.L10n.CurrentLanguage);
            Assert.Equal("Головна", Prism.Core.I18n.L10n.Current.NavHome);
            Assert.Equal("Налаштування", Prism.Core.I18n.L10n.Current.SettingsTitle);
            Assert.Equal("Вибране", BookmarkTypes.UserCategories[0].Label);

            Prism.Core.I18n.L10n.SetLanguage("ru");
            Assert.Equal("ru", Prism.Core.I18n.L10n.CurrentLanguage);
            Assert.Equal("Главная", Prism.Core.I18n.L10n.Current.NavHome);
            Assert.Equal("2.00 ГБ", TorrentTitleParser.FormatBytes(2L * 1024L * 1024L * 1024L));
            Assert.True(events >= 3);
        }
        finally
        {
            Prism.Core.I18n.L10n.LanguageChanged -= Handler;
            Prism.Core.I18n.L10n.SetLanguage(prev);
        }
    }

    [Fact]
    public void TorrentTitleParser_DetectsCamRipAndCleanReleases()
    {
        var cam = TorrentTitleParser.Parse("Dune.Part.Three.2026.HDCAMRip.Rus.mkv");
        Assert.True(cam.IsCamRip);

        var ts = TorrentTitleParser.Parse("Avatar.3.TS.720p.Line.avi");
        Assert.True(ts.IsCamRip);

        var clean = TorrentTitleParser.Parse("Dune.Part.Three.2026.2160p.WEB-DL.HDR.LostFilm.mkv");
        Assert.False(clean.IsCamRip);
    }

    [Fact]
    public void TrackerSync_ParsesAniSkipJsonIntervals()
    {
        const string json = """
        {
          "found": true,
          "results": [
            { "skipType": "op", "interval": { "startTime": 85.5, "endTime": 175.0 } },
            { "skipType": "ed", "interval": { "startTime": 1310.0, "endTime": 1400.0 } }
          ]
        }
        """;
        var intervals = TrackerSyncService.ParseAniSkipJson(json);
        Assert.Equal(2, intervals.Count);
        Assert.Equal("OP", intervals[0].Label);
        Assert.Equal(85500, intervals[0].StartMs);
        Assert.Equal(175000, intervals[0].EndMs);
        Assert.Equal("ED", intervals[1].Label);

        Assert.Empty(TrackerSyncService.ParseAniSkipJson("""{"found":false,"results":[]}"""));
    }

    [Fact]
    public void AppSettings_TorrServerProfile_OverridesUrlAndAuth()
    {
        var prof = new TorrServerProfile("nas1", "Home NAS", "http://10.0.0.50:8090/", AuthEnabled: true, Login: "admin", Password: "secret");
        var settings = new AppSettings
        {
            UseEmbeddedTorrServer = true,
            TorrserverProfiles = new[] { prof },
            ActiveTorrServerProfileId = "nas1"
        };

        Assert.Equal("http://10.0.0.50:8090", settings.ActiveTorrServerUrl);
        var (authEnabled, login, pass) = settings.EffectiveTorrServerAuth();
        Assert.True(authEnabled);
        Assert.Equal("admin", login);
        Assert.Equal("secret", pass);

        var fallback = settings with { ActiveTorrServerProfileId = "" };
        Assert.Equal("http://127.0.0.1:8090", fallback.ActiveTorrServerUrl);
    }

    [Fact]
    public void WatchStatsAndNewL10nKeys_AreConsistentAcrossLanguages()
    {
        var stats = new WatchStatsSummary(3_720_000, 4, 18, 2, 12, 30);
        Assert.Equal(4, stats.CompletedMovies);
        Assert.Equal(18, stats.CompletedEpisodes);

        var prev = Prism.Core.I18n.L10n.CurrentLanguage;
        try
        {
            foreach (var lang in new[] { "ru", "uk", "en" })
            {
                Prism.Core.I18n.L10n.SetLanguage(lang);
                var s = Prism.Core.I18n.L10n.Current;
                Assert.False(string.IsNullOrWhiteSpace(s.NightModeDrc));
                Assert.False(string.IsNullOrWhiteSpace(s.SleepTimerTitle));
                Assert.False(string.IsNullOrWhiteSpace(s.SleepEndOfEpisode));
                Assert.False(string.IsNullOrWhiteSpace(s.WatchStatsTitle));
                Assert.False(string.IsNullOrWhiteSpace(s.DeleteWatched));
                Assert.False(string.IsNullOrWhiteSpace(s.HideCamRip));
            }
        }
        finally
        {
            Prism.Core.I18n.L10n.SetLanguage(prev);
        }
    }

    [Fact]
    public void MoodPickerService_BuildDiscoverFilter_MapsPresetsTargetsEraAndRating()
    {
        var animeAny = MoodPickerService.BuildDiscoverFilter(MoodPreset.Anime, MoodMediaTarget.Any, 7.5, MoodEra.Modern, 1);
        Assert.Equal("anime", animeAny.Category);
        Assert.Equal("ja", animeAny.Language);
        Assert.Contains(16, animeAny.GenreIds);
        Assert.Equal(7.5, animeAny.RatingFrom);
        Assert.Equal("2010", animeAny.YearFrom);
        Assert.False(string.IsNullOrWhiteSpace(animeAny.YearTo));

        var animeMovie = MoodPickerService.BuildDiscoverFilter(MoodPreset.Anime, MoodMediaTarget.Movie, 0, MoodEra.Classic, 1);
        Assert.Equal("multmovie", animeMovie.Category);
        Assert.Equal("ja", animeMovie.Language);
        Assert.Contains(16, animeMovie.GenreIds);
        Assert.Null(animeMovie.RatingFrom);
        Assert.Equal("", animeMovie.YearFrom);
        Assert.Equal("2009", animeMovie.YearTo);

        var scifiTv = MoodPickerService.BuildDiscoverFilter(MoodPreset.SciFi, MoodMediaTarget.Tv, 8.0, MoodEra.Fresh, 2);
        Assert.Equal("tv", scifiTv.Category);
        Assert.Contains(10765, scifiTv.GenreIds);
        Assert.Equal(8.0, scifiTv.RatingFrom);
        Assert.False(string.IsNullOrWhiteSpace(scifiTv.YearFrom));
        Assert.Equal("", scifiTv.YearTo);

        var actionMovie = MoodPickerService.BuildDiscoverFilter(MoodPreset.Adrenaline, MoodMediaTarget.Movie, 6.0, MoodEra.Any, 1);
        Assert.Equal("movie", actionMovie.Category);
        Assert.Contains(28, actionMovie.GenreIds);
        Assert.Equal(6.0, actionMovie.RatingFrom);
        Assert.Equal("", actionMovie.YearFrom);
        Assert.Equal("", actionMovie.YearTo);
    }

    [Fact]
    public void MoodPickerService_GetPresetLabel_ReturnsNonBlankForAllLanguages()
    {
        var prev = Prism.Core.I18n.L10n.CurrentLanguage;
        try
        {
            foreach (var lang in new[] { "ru", "uk", "en" })
            {
                Prism.Core.I18n.L10n.SetLanguage(lang);
                foreach (var preset in Enum.GetValues<MoodPreset>())
                {
                    Assert.False(string.IsNullOrWhiteSpace(MoodPickerService.GetPresetLabel(preset)));
                }
            }
        }
        finally
        {
            Prism.Core.I18n.L10n.SetLanguage(prev);
        }
    }

    [Fact]
    public async Task MoodPickerService_PickRandomFromWatchlistAsync_RespectsTargetAndExclusions()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"prism_mood_test_{Guid.NewGuid():N}.db");
        try
        {
            using var db = new PrismDatabase(tempDb);
            await db.UpsertBookmarkAsync(new BookmarkEntry { CardId = 1, BookmarkType = BookmarkTypes.WatchLater, MediaType = MediaType.Movie, Title = "Later Movie" });
            await db.UpsertBookmarkAsync(new BookmarkEntry { CardId = 2, BookmarkType = BookmarkTypes.Viewed, MediaType = MediaType.Tv, Title = "Look TV" });
            await db.UpsertBookmarkAsync(new BookmarkEntry { CardId = 3, BookmarkType = BookmarkTypes.Scheduled, MediaType = MediaType.Movie, Title = "Scheduled Movie" });
            await db.UpsertBookmarkAsync(new BookmarkEntry { CardId = 4, BookmarkType = BookmarkTypes.Favorite, MediaType = MediaType.Movie, Title = "Favorite Only" });

            var tvPick = await MoodPickerService.PickRandomFromWatchlistAsync(db, MoodMediaTarget.Tv);
            Assert.NotNull(tvPick);
            Assert.Equal(2, tvPick!.Id);
            Assert.Equal(MediaType.Tv, tvPick.MediaType);

            var excludedMovie = await MoodPickerService.PickRandomFromWatchlistAsync(
                db,
                MoodMediaTarget.Movie,
                new HashSet<int> { 1 });
            Assert.NotNull(excludedMovie);
            Assert.Equal(3, excludedMovie!.Id);

            var noneLeft = await MoodPickerService.PickRandomFromWatchlistAsync(
                db,
                MoodMediaTarget.Movie,
                new HashSet<int> { 1, 3 });
            Assert.Null(noneLeft);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var p = tempDb + suffix;
                try { if (File.Exists(p)) File.Delete(p); } catch { }
            }
        }
    }

    [Fact]
    public void Wave1PrismStrings_AllThreeLanguagesHaveNonBlankValues()
    {
        foreach (var s in new[] { Prism.Core.I18n.PrismStrings.Ru, Prism.Core.I18n.PrismStrings.Uk, Prism.Core.I18n.PrismStrings.En })
        {
            Assert.False(string.IsNullOrWhiteSpace(s.NavTimetable));
            Assert.False(string.IsNullOrWhiteSpace(s.MoodPickerTitle));
            Assert.False(string.IsNullOrWhiteSpace(s.MoodSpin));
            Assert.False(string.IsNullOrWhiteSpace(s.MoodSpinAgain));
            Assert.False(string.IsNullOrWhiteSpace(s.BrowserRemoteHint));
            Assert.False(string.IsNullOrWhiteSpace(s.ResumeFromTitle));
            Assert.False(string.IsNullOrWhiteSpace(s.StartFromBeginning));
            Assert.False(string.IsNullOrWhiteSpace(s.BookmarksPicker));
            Assert.False(string.IsNullOrWhiteSpace(s.PersonCreditsMovies));
            Assert.False(string.IsNullOrWhiteSpace(s.PersonCreditsTv));
        }
    }
}
