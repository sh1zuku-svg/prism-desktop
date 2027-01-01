using System.Diagnostics;
#if WINDOWS
using Microsoft.Win32;
#endif

namespace Prism.Desktop.Integrations;

public sealed record DetectedPlayer(string Id, string Name, string ExePath);

public static class ExternalPlayerService
{
    private sealed record PlayerCandidate(string Id, string Name, string[] RelativePaths, string[] ExeNames);

    private static readonly PlayerCandidate[] WindowsCandidates =
    {
        new("potplayer", "PotPlayer",
            new[]
            {
                @"DAUM\PotPlayer\PotPlayerMini64.exe",
                @"DAUM\PotPlayer\PotPlayerMini.exe",
                @"PotPlayer\PotPlayerMini64.exe"
            },
            new[] { "PotPlayerMini64.exe", "PotPlayerMini.exe" }),
        new("vlc", "VLC Media Player",
            new[] { @"VideoLAN\VLC\vlc.exe" },
            new[] { "vlc.exe" }),
        new("mpchc", "MPC-HC",
            new[]
            {
                @"MPC-HC\mpc-hc64.exe",
                @"MPC-HC\mpc-hc.exe",
                @"K-Lite Codec Pack\MPC-HC64\mpc-hc64.exe",
                @"K-Lite Codec Pack\MPC-HC\mpc-hc.exe"
            },
            new[] { "mpc-hc64.exe", "mpc-hc.exe" }),
        new("mpcbe", "MPC-BE",
            new[] { @"MPC-BE x64\mpc-be64.exe", @"MPC-BE\mpc-be.exe" },
            new[] { "mpc-be64.exe", "mpc-be.exe" }),
        new("mpvnet", "mpv.net",
            new[] { @"mpv.net\mpvnet.exe" },
            new[] { "mpvnet.exe" }),
        new("mpv", "mpv",
            new[] { @"mpv\mpv.exe" },
            new[] { "mpv.exe" }),
        new("kmplayer", "KMPlayer",
            new[] { @"KMPlayer 64X\KMPlayer64.exe", @"The KMPlayer\KMPlayer.exe" },
            new[] { "KMPlayer64.exe", "KMPlayer.exe" })
    };

    private static readonly (string Id, string Name, string[] Bins)[] LinuxCandidates =
    {
        ("mpv", "mpv", new[] { "mpv" }),
        ("vlc", "VLC Media Player", new[] { "vlc" }),
        ("celluloid", "Celluloid", new[] { "celluloid" }),
        ("haruna", "Haruna", new[] { "haruna" }),
        ("smplayer", "SMPlayer", new[] { "smplayer" }),
        ("totem", "GNOME Videos", new[] { "totem" }),
        ("kodi", "Kodi", new[] { "kodi" })
    };

    public static IReadOnlyList<DetectedPlayer> DetectInstalledPlayers()
    {
        var found = new List<DetectedPlayer>();
        if (OperatingSystem.IsLinux())
        {
            foreach (var (id, name, bins) in LinuxCandidates)
            {
                var p = FindInPath(bins) ?? FindInLinuxBins(bins);
                if (!string.IsNullOrWhiteSpace(p) && File.Exists(p))
                    found.Add(new DetectedPlayer(id, name, p));
            }
            return found;
        }

        if (!OperatingSystem.IsWindows()) return found;

        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")
        }.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        foreach (var cand in WindowsCandidates)
        {
            string? matchedPath = null;

            foreach (var root in roots)
            {
                foreach (var rel in cand.RelativePaths)
                {
                    var p = Path.Combine(root, rel);
                    if (File.Exists(p)) { matchedPath = p; break; }
                }
                if (matchedPath is not null) break;
            }

            matchedPath ??= FindInAppPathsRegistry(cand.ExeNames);
            matchedPath ??= FindInPath(cand.ExeNames);

            if (!string.IsNullOrWhiteSpace(matchedPath) && File.Exists(matchedPath))
            {
                found.Add(new DetectedPlayer(cand.Id, cand.Name, matchedPath));
            }
        }

        return found;
    }

    public static bool Launch(string streamUrl, string title, string? exePath = null)
    {
        if (string.IsNullOrWhiteSpace(streamUrl)) return false;

        try
        {
            var resolved = !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath)
                ? exePath
                : DetectInstalledPlayers().FirstOrDefault()?.ExePath;

            if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
            {
                var exeName = Path.GetFileName(resolved).ToLowerInvariant();
                var safeTitle = title.Replace("\"", "'").Trim();

                if (OperatingSystem.IsWindows())
                {
                    var args = exeName switch
                    {
                        var n when n.Contains("vlc") => $"\"{streamUrl}\" --meta-title=\"{safeTitle}\"",
                        var n when n.Contains("mpv") => $"\"{streamUrl}\" --force-media-title=\"{safeTitle}\"",
                        _ => $"\"{streamUrl}\""
                    };
                    Process.Start(new ProcessStartInfo(resolved, args) { UseShellExecute = true });
                    return true;
                }

                var psi = new ProcessStartInfo(resolved) { UseShellExecute = false };
                psi.ArgumentList.Add(streamUrl);
                if (exeName.Contains("vlc") && !string.IsNullOrWhiteSpace(safeTitle))
                    psi.ArgumentList.Add($"--meta-title={safeTitle}");
                else if (exeName.Contains("mpv") && !string.IsNullOrWhiteSpace(safeTitle))
                    psi.ArgumentList.Add($"--force-media-title={safeTitle}");
                Process.Start(psi);
                return true;
            }

            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(streamUrl) { UseShellExecute = true });
            }
            else
            {
                Process.Start(new ProcessStartInfo("xdg-open", streamUrl) { UseShellExecute = false });
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? FindInLinuxBins(string[] bins)
    {
        foreach (var dir in new[] { "/usr/bin", "/usr/local/bin", "/snap/bin" })
        {
            foreach (var b in bins)
            {
                var full = Path.Combine(dir, b);
                if (File.Exists(full)) return full;
            }
        }
        return null;
    }

    private static string? FindInAppPathsRegistry(string[] exeNames)
    {
#if WINDOWS
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var exe in exeNames)
        {
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                try
                {
                    using var key = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
                    var val = key?.GetValue(null) as string;
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        val = val.Trim('"', ' ');
                        if (File.Exists(val)) return val;
                    }
                }
                catch { /* ignore registry permission errors */ }
            }
        }
#endif
        return null;
    }

    private static string? FindInPath(string[] exeNames)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var exe in exeNames)
            {
                try
                {
                    var full = Path.Combine(dir.Trim(), exe);
                    if (File.Exists(full)) return full;
                }
                catch { /* ignore malformed PATH entries */ }
            }
        }
        return null;
    }
}
