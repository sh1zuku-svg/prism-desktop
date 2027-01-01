using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Prism.Core.Models;

namespace Prism.Desktop.Integrations;

public sealed record LanPlayRequest(
    string Url,
    string Title,
    int CardId,
    MediaType MediaType,
    int Season,
    int Episode,
    string TorrHash);

public sealed record LanRemoteStatusDto(
    bool Active,
    bool Playing,
    bool Paused,
    string Title,
    long PositionMs,
    long DurationMs,
    int Volume);

/// <summary>
/// Zero-admin-rights LAN HTTP + UDP discovery server so Prism Android on the same Wi-Fi
/// can discover this PC automatically, send streams, control playback remotely, and sync backups.
/// </summary>
public sealed class LanCastServer : IDisposable
{
    public const int DiscoveryPort = 8196;

    private TcpListener? _tcp;
    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private int _httpPort = 8195;

    public event Action<LanPlayRequest>? PlayRequested;
    public event Action<string, long>? RemoteRequested;
    public Func<LanRemoteStatusDto>? StatusProvider { get; set; }
    public Func<Task<string>>? SyncExportProvider { get; set; }
    public Func<string, Task<(int Bookmarks, int Timelines, int Plugins)>>? SyncImportHandler { get; set; }

    public bool IsRunning => _tcp is not null;

    public void Start(int httpPort = 8195)
    {
        Stop();
        _httpPort = httpPort;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            _tcp = new TcpListener(IPAddress.Any, httpPort);
            _tcp.Start();
            _ = Task.Run(() => AcceptHttpLoopAsync(_tcp, ct), ct);
        }
        catch
        {
            _tcp = null;
        }

        try
        {
            _udp = new UdpClient(DiscoveryPort) { EnableBroadcast = true };
            _ = Task.Run(() => DiscoveryLoopAsync(_udp, ct), ct);
        }
        catch
        {
            _udp = null;
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _tcp?.Stop(); } catch { }
        try { _udp?.Close(); } catch { }
        _tcp = null;
        _udp = null;
        _cts = null;
    }

    private async Task DiscoveryLoopAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var res = await udp.ReceiveAsync(ct);
                var msg = Encoding.UTF8.GetString(res.Buffer).Trim();
                if (msg == "PRISM_DISCOVER")
                {
                    var payload = JsonSerializer.Serialize(new
                    {
                        app = "PrismDesktop",
                        name = Environment.MachineName,
                        port = _httpPort
                    });
                    var bytes = Encoding.UTF8.GetBytes(payload);
                    await udp.SendAsync(bytes, res.RemoteEndPoint, ct);
                }
            }
            catch (OperationCanceledException) { break; }
            catch { }
        }
    }

    private async Task AcceptHttpLoopAsync(TcpListener tcp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await tcp.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException) { break; }
            catch { }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        try
        {
            using var stream = client.GetStream();
            stream.ReadTimeout = 5000;
            using var ms = new MemoryStream();
            var chunk = new byte[16384];
            var headerEndIdx = -1;
            var contentLength = 0;

            while (ms.Length < 4 * 1024 * 1024)
            {
                var read = await stream.ReadAsync(chunk, ct);
                if (read <= 0) break;
                ms.Write(chunk, 0, read);

                var bytes = ms.GetBuffer();
                var len = (int)ms.Length;
                if (headerEndIdx < 0)
                {
                    headerEndIdx = FindHeaderEnd(bytes, len);
                    if (headerEndIdx >= 0)
                    {
                        var headerStr = Encoding.UTF8.GetString(bytes, 0, headerEndIdx);
                        contentLength = ParseContentLength(headerStr);
                    }
                }
                if (headerEndIdx >= 0)
                {
                    var bodyHave = len - (headerEndIdx + 4);
                    if (bodyHave >= contentLength) break;
                }
            }

            if (headerEndIdx < 0) return;
            var allBytes = ms.ToArray();
            var headers = Encoding.UTF8.GetString(allBytes, 0, headerEndIdx);
            var body = allBytes.Length > headerEndIdx + 4
                ? Encoding.UTF8.GetString(allBytes, headerEndIdx + 4, allBytes.Length - (headerEndIdx + 4))
                : "";
            var firstLine = headers.Split("\r\n")[0];

            if (firstLine.StartsWith("GET /ping", StringComparison.OrdinalIgnoreCase))
            {
                var pingJson = JsonSerializer.Serialize(new { app = "PrismDesktop", name = Environment.MachineName, port = _httpPort });
                await WriteResponseAsync(stream, "200 OK", pingJson);
                return;
            }

            if (firstLine.StartsWith("GET /status", StringComparison.OrdinalIgnoreCase))
            {
                var st = StatusProvider?.Invoke() ?? new LanRemoteStatusDto(false, false, true, "", 0, 0, 100);
                var stJson = JsonSerializer.Serialize(new
                {
                    active = st.Active,
                    playing = st.Playing,
                    paused = st.Paused,
                    title = st.Title,
                    positionMs = st.PositionMs,
                    durationMs = st.DurationMs,
                    volume = st.Volume
                });
                await WriteResponseAsync(stream, "200 OK", stJson);
                return;
            }

            if (firstLine.StartsWith("POST /remote", StringComparison.OrdinalIgnoreCase))
            {
                var node = JsonNode.Parse(body) as JsonObject;
                var action = node?["action"]?.GetValue<string>() ?? "";
                var val = node?["value"]?.GetValue<long>() ?? 0L;
                if (!string.IsNullOrWhiteSpace(action))
                {
                    RemoteRequested?.Invoke(action, val);
                    await WriteResponseAsync(stream, "200 OK", "{\"ok\":true}");
                    return;
                }
            }

            if (firstLine.StartsWith("GET /sync/export", StringComparison.OrdinalIgnoreCase) && SyncExportProvider is not null)
            {
                var backupJson = await SyncExportProvider();
                await WriteResponseAsync(stream, "200 OK", backupJson);
                return;
            }

            if (firstLine.StartsWith("POST /sync/import", StringComparison.OrdinalIgnoreCase) && SyncImportHandler is not null)
            {
                var (b, t, p) = await SyncImportHandler(body);
                var resJson = JsonSerializer.Serialize(new { ok = true, bookmarks = b, timelines = t, plugins = p });
                await WriteResponseAsync(stream, "200 OK", resJson);
                return;
            }

            if (firstLine.StartsWith("POST /play", StringComparison.OrdinalIgnoreCase))
            {
                var node = JsonNode.Parse(body) as JsonObject;
                var url = node?["url"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrWhiteSpace(url))
                {
                    var title = node?["title"]?.GetValue<string>() ?? Prism.Core.I18n.L10n.T("Видео с телефона", "Відео з телефону", "Video from phone");
                    var cardId = node?["cardId"]?.GetValue<int>() ?? 0;
                    var mt = MediaTypeExtensions.FromApiValue(node?["mediaType"]?.GetValue<string>() ?? "movie");
                    var season = node?["season"]?.GetValue<int>() ?? 0;
                    var ep = node?["episode"]?.GetValue<int>() ?? 0;
                    var hash = node?["torrHash"]?.GetValue<string>() ?? "";
                    PlayRequested?.Invoke(new LanPlayRequest(url, title, cardId, mt, season, ep, hash));
                    await WriteResponseAsync(stream, "200 OK", "{\"ok\":true}");
                    return;
                }
            }

            await WriteResponseAsync(stream, "404 Not Found", "{\"error\":\"not_found\"}");
        }
        catch { }
    }

    private static int FindHeaderEnd(byte[] buf, int len)
    {
        for (var i = 0; i <= len - 4; i++)
        {
            if (buf[i] == '\r' && buf[i + 1] == '\n' && buf[i + 2] == '\r' && buf[i + 3] == '\n')
                return i;
        }
        return -1;
    }

    private static int ParseContentLength(string headers)
    {
        foreach (var line in headers.Split("\r\n"))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(line["Content-Length:".Length..].Trim(), out var len))
                    return len;
            }
        }
        return 0;
    }

    private static async Task WriteResponseAsync(NetworkStream stream, string status, string json)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(json);
        var head = $"HTTP/1.1 {status}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
        var headBytes = Encoding.ASCII.GetBytes(head);
        await stream.WriteAsync(headBytes);
        await stream.WriteAsync(bodyBytes);
    }

    public static string GetLocalIpHint()
    {
        try
        {
            foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()))
            {
                if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                    return ip.ToString();
            }
        }
        catch { }
        return "127.0.0.1";
    }

    public void Dispose() => Stop();
}
