using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Prism.Desktop.Integrations;

public static class WindowsUriAssociation
{
    public static bool IsMagnetRegistered()
    {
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
    }

    public static bool RegisterMagnetAndTorrent()
    {
        if (!OperatingSystem.IsWindows()) return false;
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return false;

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
    }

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
}
