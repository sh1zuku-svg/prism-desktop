using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Prism.Core.I18n;
using Prism.Core.Models;

namespace Prism.Desktop.Integrations;

public sealed record DiscordWatchInfo(
    string Title,
    string? OriginalTitle = null,
    string? Year = null,
    string? EpisodeLabel = null,
    string? PosterUrl = null,
    double VoteAverage = 0,
    string? ExternalRatingSummary = null,
    string? PgRating = null,
    int RuntimeMinutes = 0,
    int CardId = 0,
    MediaType MediaType = MediaType.Movie,
    double PositionSec = 0,
    double DurationSec = 0,
    bool Paused = false);

/// <summary>
/// Native cross-platform Discord IPC Rich Presence client (Windows Named Pipes + Linux Unix Domain Sockets including Flatpak/Snap).
/// Supports ActivityType 3 (Watching), external TMDB cover art, ratings, age rating, and live playback progress bar.
/// </summary>
public sealed class DiscordRpcService : IDisposable
{
    private const string PrismLogoUrl = "https://raw.githubusercontent.com/sh1zuku-svg/prism-desktop/main/src/Prism.Desktop/Assets/prism.png";

    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private Stream? _stream;
    private string _appId = "";
    private bool _enabled;
    private bool _disposed;
    private bool _isWatching;
    private DiscordWatchInfo? _lastWatch;
    private string? _lastBrowsingSection;
    private DateTime _lastConnectAttemptUtc = DateTime.MinValue;
    private DateTime _lastActivitySentUtc = DateTime.MinValue;
    private double _lastSentPosSec;
    private bool _lastSentPaused;
    private string _lastSentTitle = "";
    private string _lastSentPoster = "";
    private string _lastSentRating = "";

    public string? ConnectedUser { get; private set; }
    public string StatusText { get; private set; } = "";
    public event Action? StatusChanged;

    public void Configure(bool enabled, string? applicationId)
    {
        var cleanId = (applicationId ?? "").Trim();
        var changed = _enabled != enabled || !string.Equals(_appId, cleanId, StringComparison.Ordinal);
        _enabled = enabled;
        _appId = cleanId;

        if (!enabled)
        {
            ConnectedUser = null;
            UpdateStatus(L10n.T("Отключено", "Вимкнено", "Disabled"));
            _ = Task.Run(DisconnectInternalAsync);
            return;
        }

        if (string.IsNullOrWhiteSpace(_appId) || !IsValidSnowflake(_appId))
        {
            ConnectedUser = null;
            UpdateStatus(L10n.T(
                "Укажите свой Discord Application ID в настройках (создаётся за 15 сек на discord.com/developers)",
                "Вкажіть свій Discord Application ID у налаштуваннях (створюється за 15 сек на discord.com/developers)",
                "Set your Discord Application ID in Settings (create a free app at discord.com/developers)"));
            _ = Task.Run(DisconnectInternalAsync);
            return;
        }

        if (changed)
        {
            _lastConnectAttemptUtc = DateTime.MinValue;
            _ = Task.Run(async () =>
            {
                await DisconnectInternalAsync();
                await EnsureConnectedAndResendAsync();
            });
        }
    }

    public void SetEnabled(bool enabled) => Configure(enabled, _appId);

    public void SetBrowsing(string? section = null)
    {
        _isWatching = false;
        _lastWatch = null;
        _lastBrowsingSection = section;
        if (!_enabled || string.IsNullOrWhiteSpace(_appId) || !IsValidSnowflake(_appId)) return;

        var state = string.IsNullOrWhiteSpace(section)
            ? L10n.T("Выбирает что посмотреть", "Обирає що подивитися", "Choosing what to watch")
            : section;

        var payload = BuildBrowsingPayload(state);
        _ = Task.Run(() => SendActivityAsync(payload));
    }

    public void SetWatching(DiscordWatchInfo info, bool force = false)
    {
        _isWatching = true;
        _lastWatch = info;
        if (!_enabled || string.IsNullOrWhiteSpace(_appId) || !IsValidSnowflake(_appId)) return;

        var now = DateTime.UtcNow;
        var ratingSig = $"{info.VoteAverage:0.0}|{info.ExternalRatingSummary}|{info.PgRating}|{info.RuntimeMinutes}";
        var significantChange = force
            || !string.Equals(_lastSentTitle, $"{info.Title}|{info.EpisodeLabel}", StringComparison.Ordinal)
            || !string.Equals(_lastSentPoster, info.PosterUrl ?? "", StringComparison.Ordinal)
            || !string.Equals(_lastSentRating, ratingSig, StringComparison.Ordinal)
            || _lastSentPaused != info.Paused;

        if (!significantChange && info.DurationSec > 0 && !info.Paused)
        {
            // Resync only if playback jumped (seek) relative to wall clock since last RPC send
            var elapsedWall = (now - _lastActivitySentUtc).TotalSeconds;
            var expectedPos = _lastSentPosSec + elapsedWall;
            if (Math.Abs(info.PositionSec - expectedPos) >= 4.0)
                significantChange = true;
        }

        if (!significantChange) return;
        if (!force && (now - _lastActivitySentUtc).TotalSeconds < 1.5) return;

        _lastActivitySentUtc = now;
        _lastSentPosSec = info.PositionSec;
        _lastSentPaused = info.Paused;
        _lastSentTitle = $"{info.Title}|{info.EpisodeLabel}";
        _lastSentPoster = info.PosterUrl ?? "";
        _lastSentRating = ratingSig;

        var payload = BuildWatchingPayload(info);
        _ = Task.Run(() => SendActivityAsync(payload));
    }

    public void Clear()
    {
        _isWatching = false;
        _lastWatch = null;
        if (!_enabled) return;
        _ = Task.Run(ClearActivityAsync);
    }

    private async Task EnsureConnectedAndResendAsync()
    {
        if (!await EnsureConnectedAsync()) return;
        if (_isWatching && _lastWatch is not null)
            await SendActivityAsync(BuildWatchingPayload(_lastWatch));
        else if (_lastBrowsingSection is not null)
            await SendActivityAsync(BuildBrowsingPayload(_lastBrowsingSection));
    }

    private async Task<bool> EnsureConnectedAsync()
    {
        if (_disposed || !_enabled || string.IsNullOrWhiteSpace(_appId) || !IsValidSnowflake(_appId))
            return false;

        await _ioLock.WaitAsync();
        try
        {
            if (_stream is not null) return true;
            if ((DateTime.UtcNow - _lastConnectAttemptUtc).TotalSeconds < 6) return false;
            _lastConnectAttemptUtc = DateTime.UtcNow;

            var opened = await TryOpenPlatformIpcAsync();
            if (opened is null)
            {
                ConnectedUser = null;
                UpdateStatus(L10n.T(
                    "Ожидание запущенного клиента Discord...",
                    "Очікування запущеного клієнта Discord...",
                    "Waiting for Discord desktop client..."));
                return false;
            }

            try
            {
                var handshake = new JsonObject
                {
                    ["v"] = 1,
                    ["client_id"] = _appId
                }.ToJsonString();

                await WriteFrameAsync(opened, 0, handshake);
                var (op, body) = await ReadFrameAsync(opened, 2000);
                if (body is not null && JsonNode.Parse(body) is JsonObject resp)
                {
                    var evt = resp["evt"]?.GetValue<string>();
                    if (string.Equals(evt, "READY", StringComparison.OrdinalIgnoreCase))
                    {
                        var user = resp["data"]?["user"]?["username"]?.GetValue<string>();
                        _stream = opened;
                        ConnectedUser = user;
                        UpdateStatus(string.IsNullOrWhiteSpace(user)
                            ? L10n.T("Подключено к Discord", "Підключено до Discord", "Connected to Discord")
                            : L10n.T($"Подключено: @{user}", $"Підключено: @{user}", $"Connected: @{user}"));
                        return true;
                    }

                    var msg = resp["data"]?["message"]?.GetValue<string>() ?? evt ?? $"op={op}";
                    ConnectedUser = null;
                    UpdateStatus(L10n.T($"Discord отклонил подключение: {msg}", $"Discord відхилив підключення: {msg}", $"Discord rejected connection: {msg}"));
                    opened.Dispose();
                    return false;
                }

                opened.Dispose();
                UpdateStatus(L10n.T("Нет ответа от Discord IPC", "Немає відповіді від Discord IPC", "No response from Discord IPC"));
                return false;
            }
            catch (Exception ex)
            {
                try { opened.Dispose(); } catch { }
                ConnectedUser = null;
                UpdateStatus(L10n.T($"Ошибка подключения к Discord: {ex.Message}", $"Помилка підключення до Discord: {ex.Message}", $"Discord connection error: {ex.Message}"));
                return false;
            }
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task SendActivityAsync(string jsonPayload)
    {
        if (!await EnsureConnectedAsync()) return;
        await _ioLock.WaitAsync();
        try
        {
            if (_stream is null) return;
            await WriteFrameAsync(_stream, 1, jsonPayload);
            try { await ReadFrameAsync(_stream, 600); } catch { /* non-fatal ack timeout */ }
        }
        catch
        {
            try { _stream?.Dispose(); } catch { }
            _stream = null;
            ConnectedUser = null;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task ClearActivityAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (_stream is null) return;
            var payload = new JsonObject
            {
                ["cmd"] = "SET_ACTIVITY",
                ["args"] = new JsonObject
                {
                    ["pid"] = Environment.ProcessId
                },
                ["nonce"] = Guid.NewGuid().ToString("N")
            }.ToJsonString();
            await WriteFrameAsync(_stream, 1, payload);
        }
        catch
        {
            try { _stream?.Dispose(); } catch { }
            _stream = null;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task DisconnectInternalAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (_stream is not null)
            {
                try
                {
                    var payload = new JsonObject
                    {
                        ["cmd"] = "SET_ACTIVITY",
                        ["args"] = new JsonObject { ["pid"] = Environment.ProcessId },
                        ["nonce"] = Guid.NewGuid().ToString("N")
                    }.ToJsonString();
                    await WriteFrameAsync(_stream, 1, payload);
                    await WriteFrameAsync(_stream, 2, "{}");
                }
                catch { }
                try { _stream.Dispose(); } catch { }
                _stream = null;
            }
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private static string BuildBrowsingPayload(string state)
    {
        var activity = new JsonObject
        {
            ["type"] = 3, // Watching
            ["details"] = "Prism Desktop",
            ["state"] = Truncate(state, 120),
            ["assets"] = new JsonObject
            {
                ["large_image"] = PrismLogoUrl,
                ["large_text"] = "Prism Desktop"
            }
        };

        return new JsonObject
        {
            ["cmd"] = "SET_ACTIVITY",
            ["args"] = new JsonObject
            {
                ["pid"] = Environment.ProcessId,
                ["activity"] = activity
            },
            ["nonce"] = Guid.NewGuid().ToString("N")
        }.ToJsonString();
    }

    private static string BuildWatchingPayload(DiscordWatchInfo info)
    {
        var cleanTitle = string.IsNullOrWhiteSpace(info.Title) ? "Prism Desktop" : info.Title.Trim();
        var titleWithYear = !string.IsNullOrWhiteSpace(info.Year) && !cleanTitle.Contains(info.Year, StringComparison.Ordinal)
            ? $"{cleanTitle} ({info.Year})"
            : cleanTitle;
        var details = string.IsNullOrWhiteSpace(info.EpisodeLabel)
            ? titleWithYear
            : $"{titleWithYear} • {info.EpisodeLabel}";

        var stateParts = new List<string>();
        if (info.Paused)
            stateParts.Add(L10n.T("⏸ Пауза", "⏸ Пауза", "⏸ Paused"));

        if (info.VoteAverage > 0.1)
            stateParts.Add($"★ TMDB {info.VoteAverage:0.0}");

        if (!string.IsNullOrWhiteSpace(info.ExternalRatingSummary))
            stateParts.Add(info.ExternalRatingSummary);

        if (!string.IsNullOrWhiteSpace(info.PgRating))
            stateParts.Add(info.PgRating);

        var totalMinutes = info.DurationSec > 60
            ? (int)Math.Round(info.DurationSec / 60.0)
            : info.RuntimeMinutes;
        if (totalMinutes > 0)
        {
            var h = totalMinutes / 60;
            var m = totalMinutes % 60;
            var durStr = h > 0
                ? L10n.T($"{h} ч {m:00} м", $"{h} год {m:00} хв", $"{h}h {m:00}m")
                : L10n.T($"{m} мин", $"{m} хв", $"{m} min");
            stateParts.Add(durStr);
        }

        if (stateParts.Count == 0)
            stateParts.Add(L10n.T("Смотрит в Prism Desktop", "Дивиться у Prism Desktop", "Watching in Prism Desktop"));

        var largeTextParts = new List<string> { titleWithYear };
        if (info.VoteAverage > 0.1) largeTextParts.Add($"TMDB {info.VoteAverage:0.0}");
        if (!string.IsNullOrWhiteSpace(info.PgRating)) largeTextParts.Add(info.PgRating);

        var assets = new JsonObject
        {
            ["large_image"] = string.IsNullOrWhiteSpace(info.PosterUrl) ? PrismLogoUrl : info.PosterUrl,
            ["large_text"] = Truncate(string.Join(" • ", largeTextParts), 120),
            ["small_image"] = PrismLogoUrl,
            ["small_text"] = info.Paused
                ? L10n.T("Prism Desktop • Пауза", "Prism Desktop • Пауза", "Prism Desktop • Paused")
                : "Prism Desktop"
        };

        var activity = new JsonObject
        {
            ["type"] = 3, // Watching
            ["details"] = Truncate(details, 128),
            ["state"] = Truncate(string.Join(" • ", stateParts), 128),
            ["assets"] = assets
        };

        if (!info.Paused && info.DurationSec > 5)
        {
            var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var posMs = (long)(Math.Clamp(info.PositionSec, 0, info.DurationSec) * 1000);
            var remMs = (long)(Math.Max(1, info.DurationSec - Math.Max(0, info.PositionSec)) * 1000);
            activity["timestamps"] = new JsonObject
            {
                ["start"] = nowMs - posMs,
                ["end"] = nowMs + remMs
            };
        }

        if (info.CardId > 0)
        {
            var url = $"https://www.themoviedb.org/{info.MediaType.ApiValue()}/{info.CardId}";
            activity["buttons"] = new JsonArray
            {
                new JsonObject
                {
                    ["label"] = L10n.T("Открыть на TMDB", "Відкрити на TMDB", "View on TMDB"),
                    ["url"] = url
                }
            };
        }

        return new JsonObject
        {
            ["cmd"] = "SET_ACTIVITY",
            ["args"] = new JsonObject
            {
                ["pid"] = Environment.ProcessId,
                ["activity"] = activity
            },
            ["nonce"] = Guid.NewGuid().ToString("N")
        }.ToJsonString();
    }

    private static async Task<Stream?> TryOpenPlatformIpcAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            for (var i = 0; i <= 5; i++)
            {
                try
                {
                    var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
                    await pipe.ConnectAsync(150);
                    return pipe;
                }
                catch { }
            }
            return null;
        }

        // Linux / macOS: scan standard XDG_RUNTIME_DIR, Flatpak Discord/Vesktop, Snap Discord, and temp directories
        foreach (var path in GetUnixSocketCandidates())
        {
            try
            {
                if (!File.Exists(path)) continue;
                var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                using var cts = new CancellationTokenSource(250);
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cts.Token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch { }
        }
        return null;
    }

    private static IEnumerable<string> GetUnixSocketCandidates()
    {
        var dirs = new List<string>();
        var xdg = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (!string.IsNullOrWhiteSpace(xdg))
        {
            dirs.Add(xdg);
            dirs.Add(Path.Combine(xdg, "app", "com.discordapp.Discord"));
            dirs.Add(Path.Combine(xdg, "app", "com.discordapp.DiscordCanary"));
            dirs.Add(Path.Combine(xdg, "app", "dev.vencord.Vesktop"));
            dirs.Add(Path.Combine(xdg, "snap.discord"));
        }
        foreach (var env in new[] { "TMPDIR", "TMP", "TEMP" })
        {
            var val = Environment.GetEnvironmentVariable(env);
            if (!string.IsNullOrWhiteSpace(val)) dirs.Add(val);
        }
        dirs.Add("/tmp");

        foreach (var dir in dirs.Distinct())
        {
            for (var i = 0; i <= 5; i++)
                yield return Path.Combine(dir, $"discord-ipc-{i}");
        }
    }

    private static async Task WriteFrameAsync(Stream stream, uint opcode, string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var buf = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), opcode);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4, 4), (uint)body.Length);
        Buffer.BlockCopy(body, 0, buf, 8, body.Length);
        await stream.WriteAsync(buf);
        await stream.FlushAsync();
    }

    private static async Task<(uint Opcode, string? Body)> ReadFrameAsync(Stream stream, int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var header = new byte[8];
        if (!await ReadExactAsync(stream, header, cts.Token))
            return (0, null);

        var op = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0, 4));
        var len = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4, 4));
        if (len == 0 || len > 1024 * 512) return (op, null);

        var payload = new byte[len];
        if (!await ReadExactAsync(stream, payload, cts.Token))
            return (op, null);
        return (op, Encoding.UTF8.GetString(payload));
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(offset), ct);
            if (n <= 0) return false;
            offset += n;
        }
        return true;
    }

    private static bool IsValidSnowflake(string s) => s.Length is >= 17 and <= 20 && s.All(char.IsAsciiDigit);

    private static string Truncate(string s, int maxLen) =>
        s.Length <= maxLen ? s : s[..(maxLen - 1)] + "…";

    private void UpdateStatus(string text)
    {
        StatusText = text;
        StatusChanged?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { DisconnectInternalAsync().GetAwaiter().GetResult(); } catch { }
        _ioLock.Dispose();
    }
}
