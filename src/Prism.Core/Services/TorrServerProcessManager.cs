using System.Diagnostics;
using System.Text.Json.Nodes;
using Prism.Core.Data;

namespace Prism.Core.Services;

public sealed class TorrServerProcessManager : IDisposable
{
    private readonly HttpClient _http;
    private readonly SettingsRepository _settingsRepo;
    private Process? _process;

    public string BinaryPath { get; }
    public bool IsRunning => _process is { HasExited: false };
    public bool IsBinaryInstalled => File.Exists(BinaryPath) && new FileInfo(BinaryPath).Length > 1024 * 1024;

    public event Action? StateChanged;

    public TorrServerProcessManager(HttpClient http, SettingsRepository settingsRepo, string? binDir = null)
    {
        _http = http;
        _settingsRepo = settingsRepo;
        var root = string.IsNullOrWhiteSpace(binDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrismDesktop", "bin")
            : binDir;
        Directory.CreateDirectory(root);
        BinaryPath = Path.Combine(root, OperatingSystem.IsWindows() ? "TorrServer-windows-amd64.exe" : "TorrServer-linux-amd64");
    }

    public async Task<(bool Ok, string Message)> InstallAndStartAsync(Action<int>? onDownloadPercent = null, CancellationToken ct = default)
    {
        if (!IsBinaryInstalled)
        {
            var dl = await DownloadLatestBinaryAsync(onDownloadPercent, ct);
            if (!dl.Ok) return dl;
        }
        return await StartAsync(ct);
    }

    public async Task<(bool Ok, string Message)> DownloadLatestBinaryAsync(Action<int>? onPercent = null, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/YouROK/TorrServer/releases/latest");
            req.Headers.UserAgent.ParseAdd("PrismDesktop/1.0.0");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return (false, $"GitHub HTTP {(int)resp.StatusCode}");

            var root = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
            var assets = root?.Arr("assets");
            var targetAssetName = OperatingSystem.IsWindows() ? "TorrServer-windows-amd64.exe" : "TorrServer-linux-amd64";
            var asset = assets?.FirstOrDefault(a => string.Equals(a?.Str("name"), targetAssetName, StringComparison.OrdinalIgnoreCase));
            var dlUrl = asset?.Str("browser_download_url");
            if (string.IsNullOrWhiteSpace(dlUrl)) return (false, Prism.Core.I18n.L10n.T($"Бинарник {targetAssetName} не найден в релизе YouROK/TorrServer", $"Бінарник {targetAssetName} не знайдено у релізі YouROK/TorrServer", $"Binary {targetAssetName} not found in YouROK/TorrServer release"));

            var total = asset?.Long("size") ?? 0L;
            using var binResp = await _http.GetAsync(dlUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            binResp.EnsureSuccessStatusCode();
            if (total <= 0) total = binResp.Content.Headers.ContentLength ?? 0L;

            var tmpPath = BinaryPath + ".tmp";
            await using (var input = await binResp.Content.ReadAsStreamAsync(ct))
            await using (var output = File.Create(tmpPath))
            {
                var buf = new byte[65536];
                long done = 0;
                while (true)
                {
                    var r = await input.ReadAsync(buf, ct);
                    if (r == 0) break;
                    await output.WriteAsync(buf.AsMemory(0, r), ct);
                    done += r;
                    if (total > 0) onPercent?.Invoke((int)Math.Clamp((done * 100L) / total, 0, 100));
                }
            }
            if (File.Exists(BinaryPath)) File.Delete(BinaryPath);
            File.Move(tmpPath, BinaryPath);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(BinaryPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                    UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                    UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }
            StateChanged?.Invoke();
            return (true, Prism.Core.I18n.L10n.T("TorrServer установлен", "TorrServer встановлено", "TorrServer installed"));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Ok, string Message)> StartAsync(CancellationToken ct = default)
    {
        if (IsRunning) return (true, Prism.Core.I18n.L10n.T("Уже запущен", "Вже запущено", "Already running"));
        if (!IsBinaryInstalled) return (false, Prism.Core.I18n.L10n.T("TorrServer ещё не установлен", "TorrServer ще не встановлено", "TorrServer is not installed yet"));

        try
        {
            var s = _settingsRepo.CurrentSettings;
            var port = s.EmbeddedTorrServerPort is > 1024 and < 65535 ? s.EmbeddedTorrServerPort : 8090;
            var dataDir = Path.Combine(Path.GetDirectoryName(BinaryPath)!, "torrserver_data");
            Directory.CreateDirectory(dataDir);

            var psi = new ProcessStartInfo
            {
                FileName = BinaryPath,
                Arguments = $"--port {port} --path \"{dataDir}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = false,
                RedirectStandardError = false
            };

            _process = Process.Start(psi);
            if (_process is null) return (false, Prism.Core.I18n.L10n.T("Не удалось запустить процесс TorrServer", "Не вдалося запустити процес TorrServer", "Failed to start TorrServer process"));
            _process.EnableRaisingEvents = true;
            _process.Exited += (_, _) => StateChanged?.Invoke();

            // Wait briefly for HTTP port readiness
            for (var i = 0; i < 12; i++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var ping = await _http.GetAsync($"http://127.0.0.1:{port}/echo", ct);
                    if (ping.IsSuccessStatusCode)
                    {
                        StateChanged?.Invoke();
                        return (true, Prism.Core.I18n.L10n.T($"Запущен на порту {port}", $"Запущено на порту {port}", $"Running on port {port}"));
                    }
                }
                catch { /* keep polling */ }
                await Task.Delay(250, ct);
            }

            StateChanged?.Invoke();
            return (true, Prism.Core.I18n.L10n.T($"Процесс запущен (порт {port})", $"Процес запущено (порт {port})", $"Process started (port {port})"));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public void Stop()
    {
        try
        {
            if (_process is { HasExited: false })
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(2000);
            }
        }
        catch { /* ignore */ }
        finally
        {
            _process?.Dispose();
            _process = null;
            StateChanged?.Invoke();
        }
    }

    public void Dispose() => Stop();
}
