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
            var reqParts = firstLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var method = reqParts.Length > 0 ? reqParts[0].ToUpperInvariant() : "";
            var rawTarget = reqParts.Length > 1 ? reqParts[1] : "";
            var qIdx = rawTarget.IndexOf('?');
            var path = qIdx >= 0 ? rawTarget[..qIdx] : rawTarget;

            if (method == "GET" && (path == "/" || path.Equals("/index.html", StringComparison.OrdinalIgnoreCase)))
            {
                await WriteResponseAsync(stream, "200 OK", WebRemoteHtml, "text/html; charset=utf-8");
                return;
            }

            if (method == "GET" && path.Equals("/ping", StringComparison.OrdinalIgnoreCase))
            {
                var pingJson = JsonSerializer.Serialize(new { app = "PrismDesktop", name = Environment.MachineName, port = _httpPort });
                await WriteResponseAsync(stream, "200 OK", pingJson);
                return;
            }

            if (method == "GET" && path.Equals("/status", StringComparison.OrdinalIgnoreCase))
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

            if (method == "POST" && path.Equals("/remote", StringComparison.OrdinalIgnoreCase))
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

            if (method == "GET" && path.Equals("/sync/export", StringComparison.OrdinalIgnoreCase) && SyncExportProvider is not null)
            {
                var backupJson = await SyncExportProvider();
                await WriteResponseAsync(stream, "200 OK", backupJson);
                return;
            }

            if (method == "POST" && path.Equals("/sync/import", StringComparison.OrdinalIgnoreCase) && SyncImportHandler is not null)
            {
                var (b, t, p) = await SyncImportHandler(body);
                var resJson = JsonSerializer.Serialize(new { ok = true, bookmarks = b, timelines = t, plugins = p });
                await WriteResponseAsync(stream, "200 OK", resJson);
                return;
            }

            if (method == "POST" && path.Equals("/play", StringComparison.OrdinalIgnoreCase))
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

    private static async Task WriteResponseAsync(
        NetworkStream stream,
        string status,
        string body,
        string contentType = "application/json; charset=utf-8")
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var head = $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
        var headBytes = Encoding.ASCII.GetBytes(head);
        await stream.WriteAsync(headBytes);
        await stream.WriteAsync(bodyBytes);
    }

    private const string WebRemoteHtml = """
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no" />
  <title>Prism Web Remote</title>
  <style>
    :root {
      --bg: #0b0d14;
      --card: rgba(24, 28, 42, 0.88);
      --border: rgba(255, 255, 255, 0.1);
      --accent: #6c8cff;
      --accent-2: #8b5cf6;
      --danger: #ef4444;
      --ok: #34d399;
      --text: #f3f5fc;
      --muted: #94a0b8;
    }
    * { box-sizing: border-box; -webkit-tap-highlight-color: transparent; }
    body {
      margin: 0;
      min-height: 100vh;
      font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Inter, sans-serif;
      background: radial-gradient(circle at top, #181e34 0%, var(--bg) 62%);
      color: var(--text);
      display: flex;
      justify-content: center;
      padding: 16px;
    }
    .app {
      width: 100%;
      max-width: 460px;
      display: flex;
      flex-direction: column;
      gap: 14px;
    }
    .card {
      background: var(--card);
      border: 1px solid var(--border);
      border-radius: 18px;
      padding: 16px;
      backdrop-filter: blur(14px);
      box-shadow: 0 12px 32px rgba(0, 0, 0, 0.35);
    }
    .header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 10px;
    }
    .brand {
      display: flex;
      align-items: center;
      gap: 10px;
      font-weight: 700;
      font-size: 16px;
      letter-spacing: 0.2px;
    }
    .badge {
      font-size: 12px;
      padding: 4px 10px;
      border-radius: 999px;
      background: rgba(255, 255, 255, 0.08);
      color: var(--muted);
      display: inline-flex;
      align-items: center;
      gap: 6px;
    }
    .dot {
      width: 8px;
      height: 8px;
      border-radius: 50%;
      background: var(--muted);
    }
    .dot.live { background: var(--ok); box-shadow: 0 0 8px var(--ok); }
    .dot.idle { background: #f59e0b; }
    .now-title {
      font-size: 18px;
      font-weight: 600;
      line-height: 1.3;
      margin: 0 0 12px;
      word-break: break-word;
      min-height: 24px;
    }
    .muted { color: var(--muted); font-weight: 400; font-size: 14px; }
    .range-wrap { display: flex; flex-direction: column; gap: 6px; }
    input[type="range"] {
      width: 100%;
      height: 8px;
      border-radius: 999px;
      accent-color: var(--accent);
      cursor: pointer;
    }
    .time-row {
      display: flex;
      justify-content: space-between;
      font-size: 12px;
      color: var(--muted);
      font-variant-numeric: tabular-nums;
    }
    .controls {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 10px;
      margin-top: 14px;
    }
    button {
      appearance: none;
      border: 1px solid var(--border);
      background: rgba(255, 255, 255, 0.06);
      color: var(--text);
      border-radius: 14px;
      min-height: 48px;
      font-size: 15px;
      font-weight: 600;
      cursor: pointer;
      transition: transform 0.08s ease, background 0.15s ease;
    }
    button:active { transform: scale(0.96); background: rgba(255, 255, 255, 0.14); }
    button.primary {
      background: linear-gradient(135deg, var(--accent), var(--accent-2));
      border-color: transparent;
      color: #fff;
    }
    button.danger {
      background: rgba(239, 68, 68, 0.16);
      border-color: rgba(239, 68, 68, 0.35);
      color: #fca5a5;
    }
    .sub-controls {
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      gap: 8px;
      margin-top: 10px;
    }
    .sub-controls button { min-height: 44px; font-size: 13px; }
    .vol-row {
      display: flex;
      align-items: center;
      gap: 12px;
      margin-top: 14px;
    }
    .vol-label {
      min-width: 48px;
      text-align: right;
      font-size: 13px;
      color: var(--muted);
      font-variant-numeric: tabular-nums;
    }
    .section-title {
      font-size: 13px;
      font-weight: 600;
      color: var(--muted);
      text-transform: uppercase;
      letter-spacing: 0.6px;
      margin: 0 0 10px;
    }
    .play-form { display: flex; flex-direction: column; gap: 10px; }
    .field {
      width: 100%;
      padding: 12px 14px;
      border-radius: 12px;
      border: 1px solid var(--border);
      background: rgba(0, 0, 0, 0.28);
      color: var(--text);
      font-size: 14px;
      outline: none;
    }
    .field:focus { border-color: var(--accent); }
    .toast {
      text-align: center;
      font-size: 13px;
      color: var(--ok);
      min-height: 18px;
    }
  </style>
</head>
<body>
  <main class="app">
    <section class="card header">
      <div class="brand">Prism Web Remote</div>
      <div class="badge"><span id="connDot" class="dot"></span><span id="connText">Connecting...</span></div>
    </section>

    <section class="card">
      <div id="nowTitle" class="now-title"><span class="muted">Nothing playing</span></div>
      <div class="range-wrap">
        <input id="seekBar" type="range" min="0" max="100" value="0" />
        <div class="time-row">
          <span id="posText">00:00</span>
          <span id="durText">00:00</span>
        </div>
      </div>

      <div class="controls">
        <button type="button" onclick="sendRemote('seek', -15000)">-15s</button>
        <button id="playPauseBtn" class="primary" type="button" onclick="sendRemote('toggle', 0)">Play / Pause</button>
        <button type="button" onclick="sendRemote('seek', 15000)">+15s</button>
      </div>

      <div class="sub-controls">
        <button type="button" onclick="sendRemote('prev', 0)">Prev</button>
        <button type="button" onclick="sendRemote('next', 0)">Next</button>
        <button type="button" onclick="sendRemote('fullscreen', 0)">Fullscreen</button>
        <button class="danger" type="button" onclick="sendRemote('stop', 0)">Stop</button>
      </div>

      <div class="vol-row">
        <span class="muted">Vol</span>
        <input id="volBar" type="range" min="0" max="100" value="100" />
        <span id="volText" class="vol-label">100%</span>
      </div>
    </section>

    <section class="card">
      <h2 class="section-title">Cast URL / Magnet</h2>
      <form class="play-form" onsubmit="launchPlay(event)">
        <input id="playUrl" class="field" type="text" placeholder="https://... or magnet:?xt=..." autocomplete="off" required />
        <input id="playTitle" class="field" type="text" placeholder="Optional title" autocomplete="off" />
        <button class="primary" type="submit">Play on PC</button>
        <div id="toast" class="toast"></div>
      </form>
    </section>
  </main>

  <script>
    const seekBar = document.getElementById('seekBar');
    const volBar = document.getElementById('volBar');
    const volText = document.getElementById('volText');
    const posText = document.getElementById('posText');
    const durText = document.getElementById('durText');
    const nowTitle = document.getElementById('nowTitle');
    const playPauseBtn = document.getElementById('playPauseBtn');
    const connDot = document.getElementById('connDot');
    const connText = document.getElementById('connText');
    const toast = document.getElementById('toast');

    let draggingSeek = false;
    let draggingVol = false;
    let volTimer = null;

    seekBar.addEventListener('pointerdown', () => { draggingSeek = true; });
    seekBar.addEventListener('pointerup', () => { draggingSeek = false; });
    seekBar.addEventListener('change', () => {
      draggingSeek = false;
      sendRemote('seek_abs', Number(seekBar.value));
    });

    volBar.addEventListener('pointerdown', () => { draggingVol = true; });
    volBar.addEventListener('pointerup', () => { draggingVol = false; });
    volBar.addEventListener('input', () => {
      const v = Number(volBar.value);
      volText.textContent = v + '%';
      clearTimeout(volTimer);
      volTimer = setTimeout(() => sendRemote('volume', v), 90);
    });
    volBar.addEventListener('change', () => {
      draggingVol = false;
      sendRemote('volume', Number(volBar.value));
    });

    function fmtTime(ms) {
      if (!ms || ms < 0) return '00:00';
      const total = Math.floor(ms / 1000);
      const h = Math.floor(total / 3600);
      const m = Math.floor((total % 3600) / 60);
      const s = total % 60;
      const pad = n => String(n).padStart(2, '0');
      return h > 0 ? `${h}:${pad(m)}:${pad(s)}` : `${pad(m)}:${pad(s)}`;
    }

    async function sendRemote(action, value) {
      try {
        await fetch('/remote', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ action, value })
        });
        setTimeout(pollStatus, 120);
      } catch (_) {}
    }

    async function launchPlay(e) {
      e.preventDefault();
      const urlEl = document.getElementById('playUrl');
      const titleEl = document.getElementById('playTitle');
      const url = urlEl.value.trim();
      if (!url) return;
      toast.textContent = 'Sending...';
      try {
        const res = await fetch('/play', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ url, title: titleEl.value.trim() || 'Web Remote' })
        });
        if (res.ok) {
          toast.textContent = 'Sent to Prism Desktop!';
          urlEl.value = '';
          titleEl.value = '';
        } else {
          toast.textContent = 'Failed to send';
        }
      } catch (_) {
        toast.textContent = 'Connection error';
      }
      setTimeout(() => { toast.textContent = ''; }, 3000);
    }

    async function pollStatus() {
      try {
        const res = await fetch('/status', { cache: 'no-store' });
        if (!res.ok) throw new Error('status');
        const st = await res.json();
        connDot.className = 'dot ' + (st.active ? 'live' : 'idle');
        connText.textContent = st.active ? (st.paused ? 'Paused' : 'Playing') : 'Idle';
        if (st.active && st.title) {
          nowTitle.textContent = st.title;
        } else {
          nowTitle.innerHTML = '<span class="muted">Nothing playing</span>';
        }
        playPauseBtn.textContent = st.active ? (st.paused ? 'Play' : 'Pause') : 'Play / Pause';
        const dur = Math.max(0, st.durationMs || 0);
        const pos = Math.max(0, Math.min(st.positionMs || 0, dur || st.positionMs || 0));
        if (!draggingSeek) {
          seekBar.max = dur > 0 ? dur : 100;
          seekBar.value = dur > 0 ? pos : 0;
        }
        posText.textContent = fmtTime(pos);
        durText.textContent = fmtTime(dur);
        if (!draggingVol && typeof st.volume === 'number') {
          volBar.value = st.volume;
          volText.textContent = st.volume + '%';
        }
      } catch (_) {
        connDot.className = 'dot';
        connText.textContent = 'Offline';
      }
    }

    pollStatus();
    setInterval(pollStatus, 1000);
  </script>
</body>
</html>
""";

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
