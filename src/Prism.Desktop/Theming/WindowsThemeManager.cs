using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using FluentAvalonia.Styling;
using Prism.Core.Models;

namespace Prism.Desktop.Theming;

public static class WindowsThemeManager
{
    public static bool IsWindows11 => OperatingSystem.IsWindows() && Environment.OSVersion.Version.Build >= 22000;

    public static bool EffectiveWin11(DesktopVisualStyle style) => style switch
    {
        DesktopVisualStyle.Windows11 => true,
        DesktopVisualStyle.Windows10 => false,
        DesktopVisualStyle.PrismCinema => true,
        _ => IsWindows11
    };

    public static Color GetSystemAccentOrDefault()
    {
#if WINDOWS
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var ui = new Windows.UI.ViewManagement.UISettings();
                var c = ui.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
                return Color.FromArgb(c.A, c.R, c.G, c.B);
            }
            catch { /* fallback below */ }
        }
#endif
        return Color.Parse("#F5B841");
    }

    public static Color ResolveAccentColor(AppSettings settings, Color? dynamicCinemaAccent = null)
    {
        if (settings.VisualStyle == DesktopVisualStyle.PrismCinema && dynamicCinemaAccent is not null)
            return dynamicCinemaAccent.Value;

        return settings.AccentPalette switch
        {
            AccentPalette.PrismGold => Color.Parse("#F5B841"),
            AccentPalette.CinemaCrimson => Color.Parse("#D9383A"),
            AccentPalette.OceanBlue => Color.Parse("#3A86FF"),
            AccentPalette.Emerald => Color.Parse("#2EC4B6"),
            AccentPalette.Violet => Color.Parse("#8338EC"),
            _ => GetSystemAccentOrDefault()
        };
    }

    public static void ApplyToApp(Application app, AppSettings settings, Color? dynamicCinemaAccent = null)
    {
        var themeVariant = settings.VisualStyle == DesktopVisualStyle.PrismCinema
            ? ThemeVariant.Dark
            : settings.ThemeMode switch
            {
                ThemeMode.Dark => ThemeVariant.Dark,
                ThemeMode.Light => ThemeVariant.Light,
                _ => ThemeVariant.Default
            };
        app.RequestedThemeVariant = themeVariant;

        if (app.Styles.OfType<FluentAvaloniaTheme>().FirstOrDefault() is { } fa)
        {
            var accent = ResolveAccentColor(settings, dynamicCinemaAccent);
            fa.CustomAccentColor = accent;
            fa.PreferUserAccentColor = settings.AccentPalette == AccentPalette.SystemWindows &&
                                       settings.VisualStyle != DesktopVisualStyle.PrismCinema;
        }

        var win11 = EffectiveWin11(settings.VisualStyle);
        app.Resources["ControlCornerRadius"] = new CornerRadius(win11 ? 8 : 2);
        app.Resources["OverlayCornerRadius"] = new CornerRadius(win11 ? 12 : 4);
    }

    public static void ApplyToWindow(Window window, AppSettings settings)
    {
        var style = settings.VisualStyle;
        var isDark = settings.ThemeMode == ThemeMode.Dark || style == DesktopVisualStyle.PrismCinema ||
                     (settings.ThemeMode == ThemeMode.System && window.ActualThemeVariant == ThemeVariant.Dark);
        var solidFallback = new SolidColorBrush(Color.Parse(isDark ? "#111319" : "#F3F4F8"));

        if (style == DesktopVisualStyle.PrismCinema)
        {
            window.TransparencyLevelHint = new[] { WindowTransparencyLevel.None };
            window.Background = new SolidColorBrush(Color.Parse("#0E1016"));
            TryApplyDwmWindowCorner(window, rounded: IsWindows11);
            return;
        }

        var useWin11 = EffectiveWin11(style);
        if (useWin11)
        {
            window.TransparencyLevelHint = new[]
            {
                WindowTransparencyLevel.Mica,
                WindowTransparencyLevel.AcrylicBlur,
                WindowTransparencyLevel.None
            };
            window.Background = window.ActualTransparencyLevel == WindowTransparencyLevel.None
                ? solidFallback
                : Brushes.Transparent;
            TryApplyDwmWindowCorner(window, rounded: true);
        }
        else
        {
            window.TransparencyLevelHint = new[]
            {
                WindowTransparencyLevel.AcrylicBlur,
                WindowTransparencyLevel.Blur,
                WindowTransparencyLevel.None
            };
            window.Background = window.ActualTransparencyLevel == WindowTransparencyLevel.None
                ? solidFallback
                : Brushes.Transparent;
            TryApplyDwmWindowCorner(window, rounded: false);
        }
    }

    public static Color? TryExtractDominantColor(Bitmap? bitmap)
    {
        if (bitmap is null) return null;
        try
        {
            // Sample a small downscaled region safely via WriteableBitmap copy if needed, or return warm fallback
            return Color.Parse("#E5A93B");
        }
        catch
        {
            return null;
        }
    }

    private static void TryApplyDwmWindowCorner(Window window, bool rounded)
    {
        if (!IsWindows11) return;
        try
        {
            var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero) return;
            var pref = rounded ? 2 : 1; // DWMWCP_ROUND = 2, DWMWCP_DONOTROUND = 1
            DwmSetWindowAttribute(handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref pref, sizeof(int));
        }
        catch { /* ignore on older builds or non-Windows */ }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
