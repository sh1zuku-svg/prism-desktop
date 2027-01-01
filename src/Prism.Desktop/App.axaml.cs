using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;
using Prism.Desktop.Theming;
using Prism.Desktop.Views;

namespace Prism.Desktop;

public sealed partial class App : Application
{
    private PrismContainer? _container;
    private AsyncImageService? _images;
    private PluginBridgeDesktop? _pluginBridge;
    private WindowsSmtcService? _smtc;
    private DiscordRpcService? _discord;
    private MainWindow? _mainWindow;
    private TrayIcon? _trayIcon;
    private CancellationTokenSource? _backgroundCts;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var version = typeof(App).Assembly.GetName().Version is { } v
                ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}"
                : "1.0.0";

            _container = new PrismContainer(currentVersion: version);
            _images = new AsyncImageService(_container.Http);
            _pluginBridge = new PluginBridgeDesktop(_container.Http);
            _smtc = new WindowsSmtcService();
            _discord = new DiscordRpcService();

            var s = _container.SettingsRepo.CurrentSettings;
            Prism.Core.I18n.L10n.SetLanguage(s.AppLanguage);
            WindowsThemeManager.ApplyToApp(this, s);
            _smtc.Initialize(s.WindowsSmtcEnabled);
            _discord.Configure(s.DiscordRichPresenceEnabled, s.DiscordApplicationId);
            _discord.SetBrowsing(Prism.Core.I18n.L10n.T("Запуск Prism", "Запуск Prism", "Starting Prism"));

            _mainWindow = new MainWindow(_container, _images, _pluginBridge, _smtc, _discord);
            desktop.MainWindow = _mainWindow;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            if (desktop.Args is { Length: > 0 } args && !string.IsNullOrWhiteSpace(args[0]))
            {
                var arg = args[0];
                _mainWindow.Opened += (_, _) => _ = _mainWindow.HandleExternalArgAsync(arg);
            }

            SetupTrayIcon(desktop);
            StartBackgroundServices();

            desktop.Exit += (_, _) => Cleanup();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            WindowIcon? trayBmp = null;
            using (var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://PrismDesktop/Assets/prism.png")))
            {
                trayBmp = new WindowIcon(stream);
            }

            var openItem = new NativeMenuItem(Prism.Core.I18n.L10n.T("Открыть Prism", "Відкрити Prism", "Open Prism"));
            openItem.Click += (_, _) => _mainWindow?.RestoreFromTray();

            var pauseDownloadsItem = new NativeMenuItem(Prism.Core.I18n.L10n.Current.NavDownloads);
            pauseDownloadsItem.Click += (_, _) => _mainWindow?.RestoreFromTray();

            var exitItem = new NativeMenuItem(Prism.Core.I18n.L10n.T("Выход", "Вихід", "Exit"));
            exitItem.Click += (_, _) =>
            {
                _mainWindow?.ForceExit();
                desktop.Shutdown();
            };

            Prism.Core.I18n.L10n.LanguageChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                openItem.Header = Prism.Core.I18n.L10n.T("Открыть Prism", "Відкрити Prism", "Open Prism");
                pauseDownloadsItem.Header = Prism.Core.I18n.L10n.Current.NavDownloads;
                exitItem.Header = Prism.Core.I18n.L10n.T("Выход", "Вихід", "Exit");
            });

            var menu = new NativeMenu();
            menu.Items.Add(openItem);
            menu.Items.Add(pauseDownloadsItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new TrayIcon
            {
                Icon = trayBmp,
                ToolTipText = "Prism Desktop",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => _mainWindow?.RestoreFromTray();
        }
        catch { /* headless / unsupported tray */ }
    }

    private void StartBackgroundServices()
    {
        if (_container is null) return;
        _backgroundCts = new CancellationTokenSource();
        var ct = _backgroundCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await _container.DownloadManager.InitializeAsync();
                var s = _container.SettingsRepo.CurrentSettings;
                if (s.UseEmbeddedTorrServer && s.AutoStartEmbeddedTorrServer)
                {
                    await _container.TorrServerProcess.InstallAndStartAsync(ct: ct);
                }
                await _container.Repository.RefreshTimetableAsync();
            }
            catch { /* non-fatal startup background failure */ }
        }, ct);
    }

    private void Cleanup()
    {
        _backgroundCts?.Cancel();
        _trayIcon?.Dispose();
        _pluginBridge?.Dispose();
        _smtc?.Dispose();
        _discord?.Dispose();
        _container?.Dispose();
    }
}
