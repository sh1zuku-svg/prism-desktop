using System.Text.Json.Nodes;
using Prism.Core.Data;

namespace Prism.Core.Services;

public sealed record GitHubReleaseInfo(
    string TagName,
    string VersionName,
    string HtmlUrl,
    string Body,
    string? InstallerDownloadUrl,
    string? InstallerName,
    long InstallerSizeBytes);

public sealed record UpdateCheckResult(
    string CurrentVersion,
    bool IsUpdateAvailable,
    GitHubReleaseInfo? LatestRelease);

public sealed class AppUpdater
{
    public const string RepoOwner = "sh1zuku-svg";
    public const string RepoName = "prism-desktop";

    private readonly HttpClient _http;
    public string CurrentVersion { get; }

    public AppUpdater(HttpClient http, string currentVersion = "1.0.0")
    {
        _http = http;
        CurrentVersion = currentVersion;
    }

    public async Task<(UpdateCheckResult? Result, string? Error)> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest");
            req.Headers.UserAgent.ParseAdd($"PrismDesktop/{CurrentVersion}");
            req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return (null, $"GitHub HTTP {(int)resp.StatusCode}");

            var root = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (root is null) return (null, "Пустой ответ GitHub");

            var tag = root.Str("tag_name") ?? "";
            var version = tag.TrimStart('v', 'V');
            var assets = root.Arr("assets");
            JsonNode? chosen = null;
            if (assets is not null)
            {
                if (OperatingSystem.IsWindows())
                {
                    chosen = assets.FirstOrDefault(a => (a?.Str("name") ?? "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                          ?? assets.FirstOrDefault(a => (a?.Str("name") ?? "").EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    chosen = assets.FirstOrDefault(a => (a?.Str("name") ?? "").EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase))
                          ?? assets.FirstOrDefault(a => (a?.Str("name") ?? "").EndsWith(".deb", StringComparison.OrdinalIgnoreCase))
                          ?? assets.FirstOrDefault(a => (a?.Str("name") ?? "").EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase));
                }
            }

            var rel = new GitHubReleaseInfo(
                TagName: tag,
                VersionName: version,
                HtmlUrl: root.Str("html_url") ?? $"https://github.com/{RepoOwner}/{RepoName}/releases",
                Body: root.Str("body") ?? "",
                InstallerDownloadUrl: chosen?.Str("browser_download_url"),
                InstallerName: chosen?.Str("name"),
                InstallerSizeBytes: chosen?.Long("size") ?? 0L);

            var newer = CompareSemVer(version, CurrentVersion) > 0;
            return (new UpdateCheckResult(CurrentVersion, newer, rel), null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public async Task<string?> DownloadUpdateAsync(GitHubReleaseInfo release, Action<int>? onPercent = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(release.InstallerDownloadUrl)) return null;
        var dir = Path.Combine(Path.GetTempPath(), "PrismDesktopUpdates");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, release.InstallerName ?? $"prism-desktop-{release.TagName}.exe");

        using var resp = await _http.GetAsync(release.InstallerDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? release.InstallerSizeBytes;

        await using var input = await resp.Content.ReadAsStreamAsync(ct);
        await using var output = File.Create(file);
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
        return file;
    }

    public static int CompareSemVer(string a, string b)
    {
        var pa = ParseParts(a);
        var pb = ParseParts(b);
        for (var i = 0; i < 3; i++)
        {
            if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
        }
        return 0;
    }

    private static int[] ParseParts(string v)
    {
        var clean = v.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        var parts = clean.Split('.');
        var res = new int[3];
        for (var i = 0; i < Math.Min(3, parts.Length); i++)
        {
            if (int.TryParse(parts[i], out var val)) res[i] = val;
        }
        return res;
    }
}
