using System.Diagnostics;
using System.Runtime.Versioning;
#if WINDOWS
using Microsoft.Win32;
#endif

namespace Prism.Desktop.Integrations;

public static class WindowsUriAssociation
{
    public static bool IsMagnetRegistered()
    {
        if (OperatingSystem.IsLinux())
        {
            var desktopFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "applications", "prism-desktop.desktop");
            return File.Exists(desktopFile);
        }

#if WINDOWS
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\magnet\shell\open\command");
            var val = key?.GetValue("")?.ToString() ?? "";
            return val.Contains("PrismDesktop", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
#else
        return false;
#endif
    }

    public static bool RegisterMagnetAndTorrent()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return false;

        if (OperatingSystem.IsLinux())
            return RegisterLinuxDesktopAndMime(exe);

#if WINDOWS
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            RegisterProtocol(exe);
            RegisterTorrentFile(exe);
            return true;
        }
        catch
        {
            return false;
        }
#else
        return false;
#endif
    }

    private static bool RegisterLinuxDesktopAndMime(string exe)
    {
        try
        {
            var appsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "applications");
            Directory.CreateDirectory(appsDir);
            var desktopPath = Path.Combine(appsDir, "prism-desktop.desktop");
            var content = $"""
                [Desktop Entry]
                Type=Application
                Name=Prism Desktop
                Comment=Cinema, Torrents & TorrServer Player
                Exec="{exe}" %u
                Terminal=false
                Categories=AudioVideo;Video;Player;
                MimeType=x-scheme-handler/magnet;application/x-bittorrent;
                StartupWMClass=PrismDesktop
                """;
            File.WriteAllText(desktopPath, content);

            Process.Start(new ProcessStartInfo("xdg-mime", "default prism-desktop.desktop x-scheme-handler/magnet") { UseShellExecute = false });
            Process.Start(new ProcessStartInfo("xdg-mime", "default prism-desktop.desktop application/x-bittorrent") { UseShellExecute = false });
            return true;
        }
        catch
        {
            return false;
        }
    }

#if WINDOWS
    [SupportedOSPlatform("windows")]
    private static void RegisterProtocol(string exe)
    {
        using var root = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet");
        root.SetValue("", "URL:Magnet Link");
        root.SetValue("URL Protocol", "");
        using var icon = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet\DefaultIcon");
        icon.SetValue("", $"\"{exe}\",0");
        using var cmd = Registry.CurrentUser.CreateSubKey(@"Software\Classes\magnet\shell\open\command");
        cmd.SetValue("", $"\"{exe}\" \"%1\"");
    }

    [SupportedOSPlatform("windows")]
    private static void RegisterTorrentFile(string exe)
    {
        using var ext = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.torrent");
        ext.SetValue("", "PrismDesktop.Torrent");
        using var progId = Registry.CurrentUser.CreateSubKey(@"Software\Classes\PrismDesktop.Torrent");
        progId.SetValue("", "Torrent File (Prism)");
        using var icon = Registry.CurrentUser.CreateSubKey(@"Software\Classes\PrismDesktop.Torrent\DefaultIcon");
        icon.SetValue("", $"\"{exe}\",0");
        using var cmd = Registry.CurrentUser.CreateSubKey(@"Software\Classes\PrismDesktop.Torrent\shell\open\command");
        cmd.SetValue("", $"\"{exe}\" \"%1\"");
    }
#endif
}
