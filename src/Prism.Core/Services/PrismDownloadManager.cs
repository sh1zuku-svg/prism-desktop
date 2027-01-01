using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Prism.Core.Data;
using Prism.Core.Models;

namespace Prism.Core.Services;

public static partial class HlsPlaylistParser
{
    public sealed record Segment(string Url, string? KeyMethod = null, string? KeyUri = null, string? IvHex = null);

    public static bool IsM3u8Url(string url)
    {
        var clean = url.Split('?', '#')[0].ToLowerInvariant();
        return clean.EndsWith(".m3u8", StringComparison.Ordinal) || clean.Contains(".m3u8", StringComparison.Ordinal);
    }

    public static string ResolveUrl(string baseUrl, string relative)
    {
        var clean = relative.Trim();
        if (clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return clean;
        return Uri.TryCreate(new Uri(baseUrl), clean, out var resolved) ? resolved.ToString() : clean;
    }

    public static string? PickHighestBandwidthVariant(string masterText, string baseUrl)
    {
        var lines = masterText.Split('\n');
        string? bestUrl = null;
        var bestBw = -1L;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (!line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.Ordinal)) continue;
            var m = BandwidthRegex().Match(line);
            var bw = m.Success && long.TryParse(m.Groups[1].Value, out var parsed) ? parsed : 0L;
            var next = i + 1;
            while (next < lines.Length && (string.IsNullOrWhiteSpace(lines[next]) || lines[next].TrimStart().StartsWith('#')))
                next++;
            if (next < lines.Length)
            {
                var cand = ResolveUrl(baseUrl, lines[next]);
                if (bw >= bestBw) { bestBw = bw; bestUrl = cand; }
            }
            i = next;
        }
        return bestUrl;
    }

    public static List<Segment> ParseSegments(string mediaText, string baseUrl)
    {
        var segments = new List<Segment>();
        string? method = null;
        string? keyUri = null;
        string? ivHex = null;

        foreach (var raw in mediaText.Split('\n'))
        {
            var line = raw.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.StartsWith("#EXT-X-KEY:", StringComparison.Ordinal))
            {
                var mMethod = KeyMethodRegex().Match(line);
                method = mMethod.Success ? mMethod.Groups[1].Value.Trim() : null;
                var mUri = KeyUriRegex().Match(line);
                keyUri = mUri.Success ? ResolveUrl(baseUrl, mUri.Groups[1].Value) : null;
                var mIv = KeyIvRegex().Match(line);
                ivHex = mIv.Success ? mIv.Groups[1].Value : null;
            }
            else if (line.StartsWith("#EXT-X-MAP:", StringComparison.Ordinal))
            {
                var mMap = KeyUriRegex().Match(line);
                if (mMap.Success) segments.Add(new Segment(ResolveUrl(baseUrl, mMap.Groups[1].Value), method, keyUri, ivHex));
            }
            else if (!line.StartsWith('#'))
            {
                segments.Add(new Segment(ResolveUrl(baseUrl, line), method, keyUri, ivHex));
            }
        }
        return segments;
    }

    public static long? ParseContentRangeTotal(string? contentRange)
    {
        if (string.IsNullOrWhiteSpace(contentRange)) return null;
        var total = contentRange.Split('/').LastOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(total) || total == "*") return null;
        return long.TryParse(total, out var v) ? v : null;
    }

    [GeneratedRegex(@"BANDWIDTH=(\d+)")]
    private static partial Regex BandwidthRegex();

    [GeneratedRegex(@"METHOD=([^,]+)")]
    private static partial Regex KeyMethodRegex();

    [GeneratedRegex("URI=\"([^\"]+)\"")]
    private static partial Regex KeyUriRegex();

    [GeneratedRegex(@"IV=0x([0-9a-fA-F]+)")]
    private static partial Regex KeyIvRegex();
}

public sealed class PrismDownloadManager
{
    private static readonly HashSet<string> SupportedExts = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp4", "mkv", "avi", "mov", "ts", "m4v", "webm"
    };

    private readonly HttpClient _http;
    private readonly PrismDatabase _db;
    private readonly SettingsRepository _settingsRepo;
    private readonly ConcurrentDictionary<long, CancellationTokenSource> _activeJobs = new();
    private readonly SemaphoreSlim _scheduleLock = new(1, 1);

    public event Action? DownloadsChanged;
    public event Action<DownloadEntity>? DownloadCompleted;

    public PrismDownloadManager(HttpClient http, PrismDatabase db, SettingsRepository settingsRepo)
    {
        _http = http;
        _db = db;
        _settingsRepo = settingsRepo;
    }

    public string DownloadsDir()
    {
        var custom = _settingsRepo.CurrentSettings.DownloadsDirectory;
        var dir = !string.IsNullOrWhiteSpace(custom)
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Prism");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public async Task InitializeAsync()
    {
        var all = await _db.GetDownloadsAsync();
        foreach (var stale in all.Where(x => x.Status == DownloadStatus.Downloading))
        {
            await _db.UpdateDownloadStatusAsync(stale.Id, DownloadStatus.Paused, null);
        }
        await ScheduleQueueAsync();
    }

    public Task<List<DownloadEntity>> GetDownloadsAsync(int? cardId = null) => _db.GetDownloadsAsync(cardId);

    public async Task<long> EnqueueAsync(DownloadRequest req)
    {
        var cleanUrl = req.Url.Trim();
        if (!cleanUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !cleanUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Prism.Core.I18n.L10n.T("Скачивание поддерживает только HTTP/HTTPS ссылки", "Завантаження підтримує лише HTTP/HTTPS посилання", "Download only supports HTTP/HTTPS links"));

        var existing = await _db.FindDownloadByUrlAsync(cleanUrl);
        if (existing is not null)
        {
            if (existing.Status == DownloadStatus.Completed && File.Exists(existing.FilePath))
                return existing.Id;
            if (existing.Status is DownloadStatus.Paused or DownloadStatus.Failed)
            {
                await _db.UpdateDownloadStatusAsync(existing.Id, DownloadStatus.Queued, null);
                NotifyChanged();
                await ScheduleQueueAsync();
                return existing.Id;
            }
            return existing.Id;
        }

        var isHls = HlsPlaylistParser.IsM3u8Url(cleanUrl);
        var ext = isHls ? "ts" : ExtractExt(cleanUrl);
        var fileName = BuildUniqueFileName(req.Title, ext);
        var targetPath = Path.Combine(DownloadsDir(), fileName);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var headersJson = req.Headers is { Count: > 0 }
            ? JsonSerializer.Serialize(req.Headers, JsonHelpers.JsonOptions)
            : "{}";

        var entity = new DownloadEntity
        {
            Title = string.IsNullOrWhiteSpace(req.Title) ? fileName : req.Title,
            Url = cleanUrl,
            HeadersJson = headersJson,
            SourceType = req.SourceType,
            CardId = req.CardId,
            MediaType = req.MediaType,
            Season = req.Season,
            Episode = req.Episode,
            PosterPath = req.PosterPath,
            TorrHash = req.TorrHash,
            TorrFileId = req.TorrFileId,
            FilePath = targetPath,
            FileName = fileName,
            Status = DownloadStatus.Queued,
            IsHls = isHls,
            CreatedAt = now,
            UpdatedAt = now
        };
        var id = await _db.InsertDownloadAsync(entity);
        NotifyChanged();
        await ScheduleQueueAsync();
        return id;
    }

    public async Task<IReadOnlyList<long>> EnqueueBatchAsync(IEnumerable<DownloadRequest> requests)
    {
        var ids = new List<long>();
        foreach (var r in requests) ids.Add(await EnqueueAsync(r));
        return ids;
    }

    public async Task<bool> EnqueueSmartNextIfEligibleAsync(DownloadRequest req)
    {
        var s = _settingsRepo.CurrentSettings;
        if (!s.SmartDownloadsEnabled) return false;
        var cleanUrl = req.Url.Trim();
        if (string.IsNullOrWhiteSpace(cleanUrl)) return false;
        var existing = await _db.FindDownloadByUrlAsync(cleanUrl);
        if (existing is not null) return false;
        await EnqueueAsync(req);
        return true;
    }

    public async Task PauseAsync(long id)
    {
        if (_activeJobs.TryRemove(id, out var cts)) cts.Cancel();
        await _db.UpdateDownloadStatusAsync(id, DownloadStatus.Paused, null);
        NotifyChanged();
    }

    public async Task ResumeAsync(long id)
    {
        await _db.UpdateDownloadStatusAsync(id, DownloadStatus.Queued, null);
        NotifyChanged();
        await ScheduleQueueAsync();
    }

    public async Task PauseAllAsync()
    {
        var all = await _db.GetDownloadsAsync();
        foreach (var item in all.Where(x => x.Status is DownloadStatus.Downloading or DownloadStatus.Queued))
        {
            if (_activeJobs.TryRemove(item.Id, out var cts)) cts.Cancel();
            await _db.UpdateDownloadStatusAsync(item.Id, DownloadStatus.Paused, null);
        }
        NotifyChanged();
    }

    public async Task ResumeAllAsync()
    {
        var all = await _db.GetDownloadsAsync();
        foreach (var item in all.Where(x => x.Status is DownloadStatus.Paused or DownloadStatus.Failed))
        {
            await _db.UpdateDownloadStatusAsync(item.Id, DownloadStatus.Queued, null);
        }
        NotifyChanged();
        await ScheduleQueueAsync();
    }

    public async Task DeleteAsync(long id, bool deleteFile = true)
    {
        if (_activeJobs.TryRemove(id, out var cts)) cts.Cancel();
        var item = await _db.GetDownloadByIdAsync(id);
        if (deleteFile && item is not null && !string.IsNullOrWhiteSpace(item.FilePath))
        {
            try { if (File.Exists(item.FilePath)) File.Delete(item.FilePath); } catch { /* ignore */ }
        }
        await _db.DeleteDownloadByIdAsync(id);
        NotifyChanged();
        await ScheduleQueueAsync();
    }

    public async Task ClearCompletedAsync(bool deleteFiles = false)
    {
        if (deleteFiles)
        {
            var all = await _db.GetDownloadsAsync();
            foreach (var item in all.Where(x => x.Status is DownloadStatus.Completed or DownloadStatus.Failed or DownloadStatus.Cancelled))
            {
                try { if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath)) File.Delete(item.FilePath); }
                catch { /* ignore */ }
            }
        }
        await _db.DeleteFinishedAndFailedDownloadsAsync();
        NotifyChanged();
    }

    public async Task<int> DeleteWatchedAsync(bool deleteFiles = true)
    {
        var all = await _db.GetDownloadsAsync();
        var removed = 0;
        foreach (var item in all.Where(x => x.Status == DownloadStatus.Completed && x.CardId > 0))
        {
            var key = PrismRepository.TimelineKey(item.CardId, item.MediaType, item.Season, item.Episode);
            var tl = await _db.GetTimelineAsync(key);
            if (tl is not null && tl.Percent >= 90)
            {
                if (deleteFiles && !string.IsNullOrWhiteSpace(item.FilePath))
                {
                    try { if (File.Exists(item.FilePath)) File.Delete(item.FilePath); } catch { /* ignore */ }
                }
                await _db.DeleteDownloadByIdAsync(item.Id);
                removed++;
            }
        }
        if (removed > 0) NotifyChanged();
        return removed;
    }

    public DownloadStorageStats ComputeStorageStats(IReadOnlyList<DownloadEntity> items)
    {
        var dir = DownloadsDir();
        long used = 0;
        long available = 0;
        try
        {
            used = Directory.EnumerateFiles(dir).Sum(f => new FileInfo(f).Length);
            available = new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace;
        }
        catch { /* ignore */ }
        return new DownloadStorageStats(
            UsedBytes: used,
            AvailableBytes: available,
            CompletedCount: items.Count(x => x.Status == DownloadStatus.Completed),
            ActiveCount: items.Count(x => x.Status is DownloadStatus.Downloading or DownloadStatus.Queued));
    }

    private async Task ScheduleQueueAsync()
    {
        await _scheduleLock.WaitAsync();
        try
        {
            var maxConc = Math.Clamp(_settingsRepo.CurrentSettings.MaxConcurrentDownloads, 1, 4);
            var running = _activeJobs.Count;
            var slots = Math.Max(0, maxConc - running);
            if (slots == 0) return;

            var all = await _db.GetDownloadsAsync();
            var candidates = all
                .Where(x => x.Status == DownloadStatus.Queued && !_activeJobs.ContainsKey(x.Id))
                .OrderBy(x => x.CreatedAt)
                .Take(slots)
                .ToList();

            foreach (var item in candidates)
            {
                var cts = new CancellationTokenSource();
                if (_activeJobs.TryAdd(item.Id, cts))
                {
                    _ = Task.Run(async () =>
                    {
                        try { await ExecuteDownloadAsync(item.Id, cts.Token); }
                        finally
                        {
                            _activeJobs.TryRemove(item.Id, out _);
                            cts.Dispose();
                            await ScheduleQueueAsync();
                        }
                    });
                }
            }
        }
        finally { _scheduleLock.Release(); }
    }

    private async Task ExecuteDownloadAsync(long id, CancellationToken ct)
    {
        var item = await _db.GetDownloadByIdAsync(id);
        if (item is null || item.Status != DownloadStatus.Queued) return;
        await _db.UpdateDownloadStatusAsync(id, DownloadStatus.Downloading, null);
        NotifyChanged();

        try
        {
            var settings = _settingsRepo.CurrentSettings;
            var headers = JsonSerializer.Deserialize<Dictionary<string, string>>(item.HeadersJson, JsonHelpers.JsonOptions) ?? new();

            if (item.IsHls || HlsPlaylistParser.IsM3u8Url(item.Url))
                await DownloadHlsAsync(item, settings, headers, ct);
            else
                await DownloadHttpAsync(item, settings, headers, ct);

            var latest = await _db.GetDownloadByIdAsync(id);
            if (latest?.Status == DownloadStatus.Downloading)
            {
                await _db.UpdateDownloadStatusAsync(id, DownloadStatus.Completed, null);
                NotifyChanged();
                DownloadCompleted?.Invoke(latest with { Status = DownloadStatus.Completed });
            }
        }
        catch (OperationCanceledException)
        {
            // Paused or deleted
        }
        catch (Exception ex)
        {
            var latest = await _db.GetDownloadByIdAsync(id);
            if (latest?.Status == DownloadStatus.Downloading)
            {
                await _db.UpdateDownloadStatusAsync(id, DownloadStatus.Failed, ex.Message);
                NotifyChanged();
            }
        }
    }

    private async Task DownloadHttpAsync(DownloadEntity item, AppSettings s, Dictionary<string, string> headers, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(item.FilePath)!);
        var existing = File.Exists(item.FilePath) ? new FileInfo(item.FilePath).Length : 0L;

        using var req = BuildRequest(item.Url, s, headers);
        if (existing > 0) req.Headers.Range = new RangeHeaderValue(existing, null);

        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if ((int)resp.StatusCode == 416 && existing > 0)
        {
            var remoteTotal = HlsPlaylistParser.ParseContentRangeTotal(resp.Content.Headers.ContentRange?.ToString());
            if (remoteTotal is not null && existing >= remoteTotal)
            {
                await _db.UpdateDownloadProgressAsync(item.Id, existing, remoteTotal.Value, 0);
                return;
            }
            File.Delete(item.FilePath);
            using var cleanReq = BuildRequest(item.Url, s, headers);
            using var cleanResp = await _http.SendAsync(cleanReq, HttpCompletionOption.ResponseHeadersRead, ct);
            cleanResp.EnsureSuccessStatusCode();
            await StreamToFileAsync(item, cleanResp, append: false, startOffset: 0, ct);
            return;
        }

        resp.EnsureSuccessStatusCode();
        var ctHeader = resp.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
        if (ctHeader.Contains("mpegurl", StringComparison.Ordinal))
        {
            var text = await resp.Content.ReadAsStringAsync(ct);
            await DownloadHlsFromTextAsync(item, item.Url, text, s, headers, ct);
            return;
        }

        var isPartial = (int)resp.StatusCode == 206;
        await StreamToFileAsync(item, resp, append: isPartial, startOffset: isPartial ? existing : 0L, ct);
    }

    private async Task StreamToFileAsync(DownloadEntity item, HttpResponseMessage resp, bool append, long startOffset, CancellationToken ct)
    {
        var contentLen = resp.Content.Headers.ContentLength ?? -1L;
        var total = append
            ? HlsPlaylistParser.ParseContentRangeTotal(resp.Content.Headers.ContentRange?.ToString()) ?? (contentLen > 0 ? startOffset + contentLen : -1L)
            : contentLen;

        long downloaded = startOffset;
        var lastTick = Environment.TickCount64;
        var lastBytes = downloaded;
        long speed = 0;

        await using var input = await resp.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(item.FilePath, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 65536, true);

        var buf = new byte[65536];
        while (true)
        {
            var read = await input.ReadAsync(buf, ct);
            if (read == 0) break;
            await output.WriteAsync(buf.AsMemory(0, read), ct);
            downloaded += read;

            var now = Environment.TickCount64;
            var dt = now - lastTick;
            if (dt >= 450)
            {
                var inst = ((downloaded - lastBytes) * 1000L) / Math.Max(dt, 1);
                speed = speed == 0 ? inst : ((speed * 3 + inst) / 4);
                lastTick = now;
                lastBytes = downloaded;
                await _db.UpdateDownloadProgressAsync(item.Id, downloaded, total, speed);
                NotifyChanged();
            }
        }
        await output.FlushAsync(ct);
        await _db.UpdateDownloadProgressAsync(item.Id, downloaded, total > 0 ? total : downloaded, 0);
        NotifyChanged();
    }

    private async Task DownloadHlsAsync(DownloadEntity item, AppSettings s, Dictionary<string, string> headers, CancellationToken ct)
    {
        using var req = BuildRequest(item.Url, s, headers);
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync(ct);
        await DownloadHlsFromTextAsync(item, item.Url, text, s, headers, ct);
    }

    private async Task DownloadHlsFromTextAsync(DownloadEntity item, string playlistUrl, string initialText, AppSettings s, Dictionary<string, string> headers, CancellationToken ct)
    {
        var resolvedUrl = playlistUrl;
        var mediaText = initialText;
        if (mediaText.Contains("#EXT-X-STREAM-INF", StringComparison.Ordinal))
        {
            resolvedUrl = HlsPlaylistParser.PickHighestBandwidthVariant(mediaText, playlistUrl)
                ?? throw new InvalidOperationException(Prism.Core.I18n.L10n.T("Не найден поток в HLS-плейлисте", "Не знайдено потік у HLS-плейлисті", "No stream found in HLS playlist"));
            using var vReq = BuildRequest(resolvedUrl, s, headers);
            using var vResp = await _http.SendAsync(vReq, ct);
            vResp.EnsureSuccessStatusCode();
            mediaText = await vResp.Content.ReadAsStringAsync(ct);
        }

        var segments = HlsPlaylistParser.ParseSegments(mediaText, resolvedUrl);
        if (segments.Count == 0) throw new InvalidOperationException(Prism.Core.I18n.L10n.T("HLS-плейлист пуст", "HLS-плейлист порожній", "HLS playlist is empty"));

        Directory.CreateDirectory(Path.GetDirectoryName(item.FilePath)!);
        var resumeIdx = File.Exists(item.FilePath) && item.HlsSegmentsDone > 0 && item.HlsSegmentsDone < segments.Count
            ? item.HlsSegmentsDone
            : 0;
        if (resumeIdx == 0 && File.Exists(item.FilePath)) File.Delete(item.FilePath);

        var written = resumeIdx > 0 && File.Exists(item.FilePath) ? new FileInfo(item.FilePath).Length : 0L;
        var lastTick = Environment.TickCount64;
        var lastBytes = written;
        long speed = 0;
        var keyCache = new Dictionary<string, byte[]>();

        await using var output = new FileStream(item.FilePath, resumeIdx > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 65536, true);
        for (var idx = resumeIdx; idx < segments.Count; idx++)
        {
            ct.ThrowIfCancellationRequested();
            var seg = segments[idx];
            using var sReq = BuildRequest(seg.Url, s, headers);
            using var sResp = await _http.SendAsync(sReq, ct);
            sResp.EnsureSuccessStatusCode();
            var segBytes = await sResp.Content.ReadAsByteArrayAsync(ct);

            byte[] plain;
            if (string.IsNullOrWhiteSpace(seg.KeyMethod) || seg.KeyMethod.Equals("NONE", StringComparison.OrdinalIgnoreCase))
            {
                plain = segBytes;
            }
            else if (seg.KeyMethod.Equals("AES-128", StringComparison.OrdinalIgnoreCase))
            {
                var keyUri = seg.KeyUri ?? throw new InvalidOperationException(Prism.Core.I18n.L10n.T("HLS AES-128 без URI ключа", "HLS AES-128 без URI ключа", "HLS AES-128 missing key URI"));
                if (!keyCache.TryGetValue(keyUri, out var keyBytes))
                {
                    using var kReq = BuildRequest(keyUri, s, headers);
                    using var kResp = await _http.SendAsync(kReq, ct);
                    kResp.EnsureSuccessStatusCode();
                    keyBytes = await kResp.Content.ReadAsByteArrayAsync(ct);
                    keyCache[keyUri] = keyBytes;
                }
                plain = DecryptAes128(segBytes, keyBytes, seg.IvHex, idx);
            }
            else
            {
                throw new InvalidOperationException(Prism.Core.I18n.L10n.T($"DRM ({seg.KeyMethod}) не поддерживается для скачивания", $"DRM ({seg.KeyMethod}) не підтримується для завантаження", $"DRM ({seg.KeyMethod}) is not supported for download"));
            }

            await output.WriteAsync(plain, ct);
            written += plain.Length;
            var done = idx + 1;
            var estTotal = (long)((written / (double)done) * segments.Count);

            var now = Environment.TickCount64;
            var dt = now - lastTick;
            if (dt >= 400 || done == segments.Count)
            {
                var inst = dt > 0 ? ((written - lastBytes) * 1000L) / dt : 0;
                speed = speed == 0 ? inst : ((speed * 3 + inst) / 4);
                lastTick = now;
                lastBytes = written;
                await _db.UpdateDownloadProgressAsync(item.Id, written, estTotal, speed, done, segments.Count);
                NotifyChanged();
            }
        }
        await output.FlushAsync(ct);
        await _db.UpdateDownloadProgressAsync(item.Id, written, written, 0, segments.Count, segments.Count);
        NotifyChanged();
    }

    private static byte[] DecryptAes128(byte[] data, byte[] key, string? ivHex, int seqIndex)
    {
        var iv = new byte[16];
        if (!string.IsNullOrWhiteSpace(ivHex))
        {
            var hex = ivHex.PadLeft(32, '0')[^32..];
            for (var i = 0; i < 16; i++) iv[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        }
        else
        {
            iv[12] = (byte)((seqIndex >> 24) & 0xFF);
            iv[13] = (byte)((seqIndex >> 16) & 0xFF);
            iv[14] = (byte)((seqIndex >> 8) & 0xFF);
            iv[15] = (byte)(seqIndex & 0xFF);
        }

        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        using var dec = aes.CreateDecryptor();
        return dec.TransformFinalBlock(data, 0, data.Length);
    }

    private static HttpRequestMessage BuildRequest(string url, AppSettings s, Dictionary<string, string> headers)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        var hasUa = false;
        foreach (var kv in headers)
        {
            if (kv.Key.Equals("User-Agent", StringComparison.OrdinalIgnoreCase)) hasUa = true;
            req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
        }
        if (!hasUa) req.Headers.UserAgent.ParseAdd(TorrentParserClient.BrowserUserAgent);

        var torrBase = JsonHelpers.NormalizeBaseUrl(s.ActiveTorrServerUrl);
        if (!string.IsNullOrWhiteSpace(torrBase) && url.StartsWith(torrBase, StringComparison.OrdinalIgnoreCase))
            TorrServerClient.ApplyAuthHeader(req, s);
        return req;
    }

    private string BuildUniqueFileName(string title, string ext)
    {
        var clean = Regex.Replace(title, @"[\\/:*?""<>|]", " ");
        clean = Regex.Replace(clean, @"\s+", " ").Trim();
        if (string.IsNullOrWhiteSpace(clean)) clean = "PrismVideo";
        if (clean.Length > 80) clean = clean[..80];

        var dir = DownloadsDir();
        var candidate = clean.EndsWith($".{ext}", StringComparison.OrdinalIgnoreCase) ? clean : $"{clean}.{ext}";
        var idx = 1;
        while (File.Exists(Path.Combine(dir, candidate)))
        {
            var stem = clean.EndsWith($".{ext}", StringComparison.OrdinalIgnoreCase)
                ? clean[..^(ext.Length + 1)]
                : clean;
            candidate = $"{stem} ({idx++}).{ext}";
        }
        return candidate;
    }

    private static string ExtractExt(string url)
    {
        var path = url.Split('?', '#')[0];
        var ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return SupportedExts.Contains(ext) ? ext : "mp4";
    }

    private void NotifyChanged() => DownloadsChanged?.Invoke();
}
