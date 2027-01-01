using System.Text.Json;
using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public sealed record PrismSyncBackup
{
    public int Version { get; init; } = 1;
    public long ExportedAtMs { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public string SourcePlatform { get; init; } = "desktop";
    public List<BookmarkEntry> Bookmarks { get; init; } = new();
    public List<TimelineEntry> Timelines { get; init; } = new();
    public List<InstalledPlugin> Plugins { get; init; } = new();
    public List<string> SearchHistory { get; init; } = new();
    public AppSettings? Settings { get; init; }
}

/// <summary>
/// Cross-device JSON backup & sync compatible between Prism Desktop (Windows) and Prism Android.
/// </summary>
public sealed class SyncBackupService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly PrismDatabase _db;
    private readonly SettingsRepository _settings;

    public SyncBackupService(PrismDatabase db, SettingsRepository settings)
    {
        _db = db;
        _settings = settings;
    }

    public async Task<string> ExportJsonAsync(bool includeSettings = true)
    {
        var backup = new PrismSyncBackup
        {
            Version = 1,
            ExportedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            SourcePlatform = "desktop",
            Bookmarks = await _db.GetBookmarksAsync(),
            Timelines = await _db.GetAllTimelinesAsync(),
            Plugins = await _db.GetPluginsAsync(),
            SearchHistory = await _db.GetSearchHistoryAsync(100),
            Settings = includeSettings ? _settings.CurrentSettings : null
        };
        return JsonSerializer.Serialize(backup, JsonOpts);
    }

    public async Task<(int Bookmarks, int Timelines, int Plugins)> ImportJsonAsync(string json, bool importSettings = false)
    {
        var backup = JsonSerializer.Deserialize<PrismSyncBackup>(json, JsonOpts)
                     ?? throw new InvalidDataException("Некорректный формат резервной копии Prism.");

        var bCount = 0;
        foreach (var b in backup.Bookmarks)
        {
            await _db.UpsertBookmarkAsync(b);
            bCount++;
        }

        var tCount = 0;
        var existingTimelines = (await _db.GetAllTimelinesAsync()).ToDictionary(x => x.TimelineKey);
        foreach (var t in backup.Timelines)
        {
            if (!existingTimelines.TryGetValue(t.TimelineKey, out var cur) || t.UpdatedAt >= cur.UpdatedAt)
            {
                await _db.UpsertTimelineAsync(t);
                tCount++;
            }
        }

        var pCount = 0;
        foreach (var p in backup.Plugins)
        {
            if (!string.IsNullOrWhiteSpace(p.Url))
            {
                await _db.UpsertPluginAsync(p);
                pCount++;
            }
        }

        foreach (var q in backup.SearchHistory.AsEnumerable().Reverse())
        {
            if (!string.IsNullOrWhiteSpace(q))
                await _db.AddSearchQueryAsync(q);
        }

        if (importSettings && backup.Settings is not null)
        {
            _settings.UpdateSettings(_ => backup.Settings);
        }

        return (bCount, tCount, pCount);
    }
}
