using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using FluentAvalonia.UI.Windowing;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;
using Prism.Desktop.Theming;

namespace Prism.Desktop.Views;

public sealed class MainWindow : AppWindow
{
    private readonly PrismContainer _c;
    private readonly AsyncImageService _images;
    private readonly PluginBridgeDesktop _pluginBridge;
    private readonly WindowsSmtcService _smtc;
    private readonly DiscordRpcService _discord;

    private readonly NavigationView _nav;
    private readonly TransitioningContentControl _contentHost;
    private readonly Grid _titleBarRow;
    private readonly Button _backBtn;
    private readonly TextBlock _headerTitleTxt;
    private readonly Grid _playerOverlay;
    private readonly Border _toastBanner;
    private readonly TextBlock _toastText;
    private readonly InfoBadge _downloadsBadge;
    private readonly Border _torrDot;
    private readonly TextBlock _torrLabel;
    private readonly TextBox _titleSearchBox;

    private readonly Stack<Func<Control>> _backStack = new();
    private Func<Control>? _currentFactory;
    private PlayerView? _activePlayer;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;
    private bool _isPlayerFullscreen;
    private bool _isPlayerPip;
    private PixelPoint _posBeforePip;
    private Size _sizeBeforePip = new(1340, 860);
    private readonly LanCastServer _lanCast = new();
    private string? _lastModalShownId;
    private bool _forceClose;
    private DispatcherTimer? _toastTimer;
    private DispatcherTimer? _statusTimer;

    public MainWindow(
        PrismContainer container,
        AsyncImageService images,
        PluginBridgeDesktop pluginBridge,
        WindowsSmtcService smtc,
        DiscordRpcService discord)
    {
        _c = container;
        _images = images;
        _pluginBridge = pluginBridge;
        _smtc = smtc;
        _discord = discord;

        Title = "Prism";
        Width = 1340;
        Height = 860;
        MinWidth = 960;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        try
        {
            var iconUri = new Uri("avares://PrismDesktop/Assets/prism.png");
            using var iconStream = Avalonia.Platform.AssetLoader.Open(iconUri);
            Icon = new Avalonia.Media.Imaging.Bitmap(iconStream);
        }
        catch { /* fallback */ }

        TitleBar.ExtendsContentIntoTitleBar = true;
        TitleBar.TitleBarHitTestType = TitleBarHitTestType.Complex;
        TitleBar.Height = 46;

        _downloadsBadge = new InfoBadge { Value = 0, IsVisible = false };
        _torrDot = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.Parse("#888899")),
            VerticalAlignment = VerticalAlignment.Center
        };
        _torrLabel = new TextBlock
        {
            Text = "TorrServer",
            FontSize = 11,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center
        };

        _backBtn = new Button
        {
            Content = "←",
            Width = 34,
            Height = 30,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            IsEnabled = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(6)
        };
        _backBtn.Click += (_, _) => GoBack();

        _headerTitleTxt = new TextBlock
        {
            Text = "Prism",
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };

        _titleSearchBox = new TextBox
        {
            Watermark = Prism.Core.I18n.L10n.T("Поиск фильмов, сериалов, персон... (Ctrl+F)", "Пошук фільмів, серіалів, персон... (Ctrl+F)", "Search movies, series, people... (Ctrl+F)"),
            Width = 380,
            Height = 32,
            FontSize = 12,
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleSearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                var q = _titleSearchBox.Text?.Trim();
                NavigateTo(() => CreateSearchView(string.IsNullOrWhiteSpace(q) ? null : q), pushBack: true, navTag: "search");
            }
        };

        _contentHost = new TransitioningContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            PageTransition = new CrossFade(TimeSpan.FromMilliseconds(220))
        };

        var s0 = Prism.Core.I18n.L10n.Current;
        var navHome = new NavigationViewItem { Content = s0.NavHome, Tag = "home", IconSource = new SymbolIconSource { Symbol = Symbol.Home } };
        var navCatalog = new NavigationViewItem { Content = s0.NavCatalog, Tag = "catalog", IconSource = new SymbolIconSource { Symbol = Symbol.Library } };
        var navSearch = new NavigationViewItem { Content = s0.NavSearch, Tag = "search", IconSource = new SymbolIconSource { Symbol = Symbol.Find } };
        var navTorrents = new NavigationViewItem { Content = s0.WatchTorrents, Tag = "torrents", IconSource = new SymbolIconSource { Symbol = Symbol.Download } };
        var navBookmarks = new NavigationViewItem { Content = s0.NavBookmarks, Tag = "bookmarks", IconSource = new SymbolIconSource { Symbol = Symbol.Bookmark } };
        var navTimetable = new NavigationViewItem { Content = s0.NavTimetable, Tag = "timetable", IconSource = new SymbolIconSource { Symbol = Symbol.Calendar } };
        var navDownloads = new NavigationViewItem
        {
            Content = s0.NavDownloads,
            Tag = "downloads",
            IconSource = new SymbolIconSource { Symbol = Symbol.SaveLocal },
            InfoBadge = _downloadsBadge
        };
        var navMyTorrents = new NavigationViewItem { Content = "TorrServer", Tag = "mytorrents", IconSource = new SymbolIconSource { Symbol = Symbol.Globe } };
        var navPlugins = new NavigationViewItem { Content = Prism.Core.I18n.L10n.T("Плагины", "Плагіни", "Plugins"), Tag = "extensions", IconSource = new SymbolIconSource { Symbol = Symbol.AllApps }, IsVisible = OperatingSystem.IsWindows() };

        var navAccount = new NavigationViewItem { Content = s0.NavAccount, Tag = "account", IconSource = new SymbolIconSource { Symbol = Symbol.Contact } };
        var navSettings = new NavigationViewItem { Content = s0.NavSettings, Tag = "settings", IconSource = new SymbolIconSource { Symbol = Symbol.Settings } };

        Prism.Core.I18n.L10n.LanguageChanged += () => Dispatcher.UIThread.Post(() =>
        {
            var cur = Prism.Core.I18n.L10n.Current;
            _titleSearchBox.Watermark = Prism.Core.I18n.L10n.T("Поиск фильмов, сериалов, персон... (Ctrl+F)", "Пошук фільмів, серіалів, персон... (Ctrl+F)", "Search movies, series, people... (Ctrl+F)");
            navHome.Content = cur.NavHome;
            navCatalog.Content = cur.NavCatalog;
            navSearch.Content = cur.NavSearch;
            navTorrents.Content = cur.WatchTorrents;
            navBookmarks.Content = cur.NavBookmarks;
            navTimetable.Content = cur.NavTimetable;
            navDownloads.Content = cur.NavDownloads;
            navPlugins.Content = Prism.Core.I18n.L10n.T("Плагины", "Плагіни", "Plugins");
            navAccount.Content = cur.NavAccount;
            navSettings.Content = cur.NavSettings;
            _ = RefreshTorrStatusAsync();
            if (_activePlayer is null && _currentFactory is not null)
            {
                _contentHost.Content = _currentFactory();
            }
        });

        _nav = new NavigationView
        {
            IsBackButtonVisible = false,
            IsBackEnabled = false,
            IsSettingsVisible = false,
            PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
            OpenPaneLength = 212,
            CompactPaneLength = 52,
            Header = null,
            Content = _contentHost
        };
        _nav.MenuItems.Add(navHome);
        _nav.MenuItems.Add(navCatalog);
        _nav.MenuItems.Add(navSearch);
        _nav.MenuItems.Add(navTorrents);
        _nav.MenuItems.Add(navBookmarks);
        _nav.MenuItems.Add(navTimetable);
        _nav.MenuItems.Add(navDownloads);
        _nav.MenuItems.Add(navMyTorrents);
        _nav.MenuItems.Add(navPlugins);

        _nav.FooterMenuItems.Add(navAccount);
        _nav.FooterMenuItems.Add(navSettings);

        _nav.ItemInvoked += OnNavItemInvoked;
        _nav.SelectedItem = navHome;

        _titleBarRow = BuildTitleBarRow();

        _playerOverlay = new Grid
        {
            IsVisible = false,
            ZIndex = 50
        };

        _toastText = new TextBlock
        {
            FontSize = 13,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 360
        };
        _toastBanner = new Border
        {
            IsVisible = false,
            ZIndex = 80,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 24, 24),
            Padding = new Thickness(16, 10),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.Parse("#EB1E222D")),
            BorderBrush = new SolidColorBrush(Color.Parse("#44FFFFFF")),
            BorderThickness = new Thickness(1),
            Child = _toastText
        };

        var rootGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        Grid.SetRow(_titleBarRow, 0);
        Grid.SetRow(_nav, 1);
        Grid.SetRow(_playerOverlay, 1);
        Grid.SetRow(_toastBanner, 1);

        rootGrid.Children.Add(_titleBarRow);
        rootGrid.Children.Add(_nav);
        rootGrid.Children.Add(_playerOverlay);
        rootGrid.Children.Add(_toastBanner);

        Content = rootGrid;

        WireEvents();
        RefreshTheme();
        NavigateTo(() => CreateHomeView(), pushBack: false, navTag: "home");

        Opened += async (_, _) => await OnWindowOpenedAsync();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ActualTransparencyLevelProperty || e.Property == ActualThemeVariantProperty)
                ApplyBackdropAndStyle();
        };
        Closing += OnWindowClosing;
        KeyDown += OnGlobalKeyDown;
    }

    private Grid BuildTitleBarRow()
    {
        var logo = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.Parse("#F5B841")),
            Child = new TextBlock
            {
                Text = "P",
                FontWeight = FontWeight.Bold,
                FontSize = 13,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _backBtn, logo, _headerTitleTxt }
        };

        var torrPill = new Border
        {
            Padding = new Thickness(10, 5),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF")),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Children = { _torrDot, _torrLabel }
            }
        };

        // Leave 148px on the right strictly clear for native Windows caption buttons (- □ ×)
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Margin = new Thickness(10, 0, 148, 0),
            Height = 46,
            Background = Brushes.Transparent
        };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(_titleSearchBox, 1);
        Grid.SetColumn(torrPill, 2);

        _titleSearchBox.HorizontalAlignment = HorizontalAlignment.Center;
        row.Children.Add(left);
        row.Children.Add(_titleSearchBox);
        row.Children.Add(torrPill);

        return row;
    }

    private void WireEvents()
    {
        _pluginBridge.NotificationRequested += msg =>
            Dispatcher.UIThread.Post(() => ShowToast(msg));

        _pluginBridge.PlayRequested += req =>
            Dispatcher.UIThread.Post(() =>
            {
                var q = new PlaybackQueueContext("", req.Playlist.ToList(), 0, 0, MediaType.Movie, null);
                OpenPlayer(req.Url, req.Title, q);
            });

        _pluginBridge.StateChanged += () =>
            Dispatcher.UIThread.Post(async () =>
            {
                var modal = _pluginBridge.ActiveModal;
                if (modal is not null && modal.ModalId != _lastModalShownId)
                {
                    _lastModalShownId = modal.ModalId;
                    await ShowPluginModalAsync(modal);
                }
            });

        _c.DownloadManager.DownloadsChanged += () =>
            Dispatcher.UIThread.Post(async () => await UpdateBadgesAsync());

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _statusTimer.Tick += async (_, _) => await RefreshTorrStatusAsync();
        _statusTimer.Start();
    }

    private async Task OnWindowOpenedAsync()
    {
        ApplyBackdropAndStyle();
        await UpdateBadgesAsync();
        await RefreshTorrStatusAsync();

        var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        var plugins = await _c.Database.GetPluginsAsync();
        var enabledPlugins = plugins
            .Where(p => p.Enabled)
            .Select(p => p.Url)
            .ToList();
        if (enabledPlugins.Count > 0 && hwnd != IntPtr.Zero)
        {
            _ = _pluginBridge.SyncPluginsAsync(hwnd, enabledPlugins);
        }

        _lanCast.PlayRequested += req =>
            Dispatcher.UIThread.Post(() =>
            {
                RestoreFromTray();
                var q = new PlaybackQueueContext(
                    req.TorrHash,
                    new[] { new PlaybackEpisodeItem(req.Title, req.Url, req.Season, req.Episode) },
                    0,
                    req.CardId,
                    req.MediaType,
                    null);
                OpenPlayer(req.Url, req.Title, q);
                ShowToast(Prism.Core.I18n.L10n.T($"Принято с телефона: {req.Title}", $"Отримано з телефону: {req.Title}", $"Received from phone: {req.Title}"));
            });
        _lanCast.StatusProvider = () => _activePlayer?.GetRemoteStatus()
            ?? new LanRemoteStatusDto(false, false, true, "", 0, 0, 100);
        _lanCast.RemoteRequested += (action, val) =>
            Dispatcher.UIThread.Post(() => _activePlayer?.ExecuteRemoteCommand(action, val));
        _lanCast.SyncExportProvider = () => _c.SyncBackup.ExportJsonAsync(includeSettings: false);
        _lanCast.SyncImportHandler = async raw =>
        {
            var res = await _c.SyncBackup.ImportJsonAsync(raw, importSettings: false);
            Dispatcher.UIThread.Post(() =>
                ShowToast(Prism.Core.I18n.L10n.T(
                    $"Wi-Fi синхронизация: +{res.Bookmarks} закл., +{res.Timelines} прогр.",
                    $"Wi-Fi синхронізація: +{res.Bookmarks} закл., +{res.Timelines} прогр.",
                    $"Wi-Fi sync: +{res.Bookmarks} bookmarks, +{res.Timelines} timelines")));
            return res;
        };
        if (_c.SettingsRepo.CurrentSettings.LanReceiverEnabled)
        {
            _lanCast.Start(_c.SettingsRepo.CurrentSettings.LanReceiverPort);
        }

        _ = CheckUpdatesOnStartupAsync();
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        if (!_c.SettingsRepo.CurrentSettings.AutoCheckUpdates) return;
        var (res, _) = await _c.Updater.CheckForUpdatesAsync();
        if (res is { IsUpdateAvailable: true })
        {
            await Dispatcher.UIThread.InvokeAsync(() => ShowUpdateDialogAsync(res));
        }
    }

    private static readonly SolidColorBrush TorrOkBrush = new(Color.Parse("#34D399"));
    private static readonly SolidColorBrush TorrErrBrush = new(Color.Parse("#F87171"));

    private async Task RefreshTorrStatusAsync()
    {
        if (_activePlayer is not null) return;
        var status = await _c.TorrServer.CheckStatusAsync();
        if (_activePlayer is not null) return;
        var ok = status.Connected;
        _torrDot.Background = ok ? TorrOkBrush : TorrErrBrush;
        var mode = _c.SettingsRepo.CurrentSettings.UseEmbeddedTorrServer
            ? Prism.Core.I18n.L10n.T("Локальный", "Локальний", "Local")
            : Prism.Core.I18n.L10n.T("Внешний", "Зовнішній", "External");
        _torrLabel.Text = ok
            ? $"TorrServer • {mode}"
            : Prism.Core.I18n.L10n.T("TorrServer выкл", "TorrServer вимкн", "TorrServer off");
    }

    private async Task UpdateBadgesAsync()
    {
        var items = await _c.DownloadManager.GetDownloadsAsync();
        var activeCount = items.Count(d =>
            d.Status == DownloadStatus.Downloading ||
            d.Status == DownloadStatus.Queued);
        _downloadsBadge.Value = activeCount;
        _downloadsBadge.IsVisible = activeCount > 0;
    }

    private void OnNavItemInvoked(object? sender, NavigationViewItemInvokedEventArgs e)
    {
        var tag = (e.InvokedItemContainer as NavigationViewItem)?.Tag?.ToString();
        if (string.IsNullOrWhiteSpace(tag)) return;

        switch (tag)
        {
            case "home":
                NavigateTo(() => CreateHomeView(), pushBack: false, navTag: "home");
                break;
            case "catalog":
                NavigateTo(() => CreateCatalogView(null), pushBack: false, navTag: "catalog");
                break;
            case "search":
                NavigateTo(() => CreateSearchView(null), pushBack: false, navTag: "search");
                break;
            case "torrents":
                NavigateTo(() => CreateTorrentsView(null, ""), pushBack: false, navTag: "torrents");
                break;
            case "bookmarks":
                NavigateTo(() => new BookmarksView(_c, _images, OpenDetail), pushBack: false, navTag: "bookmarks");
                break;
            case "timetable":
                NavigateTo(() => new TimetableView(_c, _images, OpenDetailById), pushBack: false, navTag: "timetable");
                break;
            case "downloads":
                NavigateTo(() => new DownloadsView(_c, _images, OpenDetailById, OpenPlayer), pushBack: false, navTag: "downloads");
                break;
            case "mytorrents":
                NavigateTo(() => new MyTorrentsView(_c, OpenPlayer), pushBack: false, navTag: "mytorrents");
                break;
            case "extensions":
                NavigateTo(() => new ExtensionsView(_c, _pluginBridge, () => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero), pushBack: false, navTag: "extensions");
                break;
            case "account":
                NavigateTo(() => new AccountView(_c), pushBack: false, navTag: "account");
                break;
            case "settings":
                NavigateTo(() => new SettingsView(_c, RefreshTheme, res => _ = ShowUpdateDialogAsync(res), _images, _discord), pushBack: false, navTag: "settings");
                break;
        }
    }

    private Control CreateHomeView() =>
        new HomeView(
            _c,
            _images,
            _pluginBridge,
            onOpenDetail: OpenDetail,
            onOpenRowMore: row => NavigateTo(() => CreateCatalogView(row), pushBack: true, navTag: "catalog"),
            onQuickDownload: item => OpenTorrents(item, item.Title),
            onHeroTorrents: item => OpenTorrents(item, item.Title));

    private Control CreateCatalogView(ContentRow? initialRow) =>
        new CatalogFilterView(_c, _images, OpenDetail, initialRow);

    private Control CreateSearchView(string? query) =>
        new SearchView(_c, _images, OpenDetail, q => OpenTorrents(null, q), query);

    private Control CreateTorrentsView(MediaItem? movie, string query) =>
        new TorrentsView(_c, movie, query, OpenPlayer);

    private void OpenDetail(MediaItem item) => OpenDetailById(item.MediaType, item.Id);

    private void OpenDetailById(MediaType type, int cardId)
    {
        NavigateTo(
            () => new DetailView(
                _c,
                _images,
                _pluginBridge,
                type,
                cardId,
                onBack: GoBack,
                onOpenDetail: OpenDetail,
                onOpenTorrents: item => OpenTorrents(item, item.Title),
                onPlay: OpenPlayer,
                onOpenDownloads: () => NavigateTo(
                    () => new DownloadsView(_c, _images, OpenDetailById, OpenPlayer),
                    pushBack: true,
                    navTag: "downloads"),
                onSearchPerson: name => NavigateTo(() => CreateSearchView(name), pushBack: true, navTag: "search"),
                onOpenPerson: personId => NavigateTo(
                    () => new PersonDetailView(_c, _images, personId, (t, mId) => OpenDetailById(t, mId)),
                    pushBack: true)),
            pushBack: true);
    }

    private void OpenTorrents(MediaItem? movie, string query)
    {
        NavigateTo(() => CreateTorrentsView(movie, query), pushBack: true, navTag: "torrents");
    }

    private void NavigateTo(Func<Control> factory, bool pushBack, string? navTag = null)
    {
        if (pushBack && _currentFactory is not null)
        {
            _backStack.Push(_currentFactory);
        }
        else if (!pushBack)
        {
            _backStack.Clear();
        }

        _currentFactory = factory;
        _contentHost.Content = factory();
        _backBtn.IsEnabled = _backStack.Count > 0 || _activePlayer is not null;

        if (navTag is not null)
        {
            SelectNavTag(navTag);
        }
    }

    private void SelectNavTag(string tag)
    {
        foreach (var item in _nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (Equals(item.Tag, tag))
            {
                _nav.SelectedItem = item;
                return;
            }
        }
        foreach (var item in _nav.FooterMenuItems.OfType<NavigationViewItem>())
        {
            if (Equals(item.Tag, tag))
            {
                _nav.SelectedItem = item;
                return;
            }
        }
    }

    private void GoBack()
    {
        if (_activePlayer is not null)
        {
            ClosePlayer();
            return;
        }
        if (_backStack.Count == 0) return;
        _currentFactory = _backStack.Pop();
        _contentHost.Content = _currentFactory();
        _backBtn.IsEnabled = _backStack.Count > 0;
    }

    public void OpenPlayer(string url, string title, PlaybackQueueContext queue)
    {
        var s = _c.SettingsRepo.CurrentSettings;
        var displayTitle = !string.IsNullOrWhiteSpace(queue.MediaTitle) ? queue.MediaTitle! : title;
        if (s.UseExternalPlayer && ExternalPlayerService.Launch(url, displayTitle, s.ExternalPlayerPath))
        {
            ShowToast(Prism.Core.I18n.L10n.T($"Запуск во внешнем плеере: {displayTitle}", $"Запуск у зовнішньому плеєрі: {displayTitle}", $"Opening in external player: {displayTitle}"));
            var posterUrl = string.IsNullOrWhiteSpace(queue.PosterPath) ? null : TmdbApi.ImageUrl(queue.PosterPath, "w500", s);
            _discord.SetWatching(new DiscordWatchInfo(
                Title: displayTitle,
                Year: queue.Year,
                PosterUrl: posterUrl,
                VoteAverage: queue.VoteAverage,
                ExternalRatingSummary: queue.ExternalRatingSummary,
                PgRating: queue.PgRating,
                RuntimeMinutes: queue.RuntimeMinutes,
                CardId: queue.CardId,
                MediaType: queue.MediaType), force: true);
            return;
        }

        ClosePlayer();
        _c.ActivePlaybackQueue = queue;
        var player = new PlayerView(
            _c,
            _smtc,
            _discord,
            url,
            title,
            queue,
            onClose: ClosePlayer,
            onToggleFullscreen: SetFullscreen,
            onTogglePip: SetPipMode);
        _activePlayer = player;
        _playerOverlay.Children.Clear();
        _playerOverlay.Children.Add(player);
        _playerOverlay.IsVisible = true;
        _nav.IsVisible = false;
        _titleSearchBox.IsVisible = false;
        _headerTitleTxt.Text = $"Prism  •  {displayTitle}";
        _backBtn.IsEnabled = true;
    }

    private void ClosePlayer()
    {
        if (_activePlayer is null) return;
        SetPipMode(false);
        SetFullscreen(false);
        _playerOverlay.IsVisible = false;
        _playerOverlay.Children.Clear();
        _activePlayer.Dispose();
        _activePlayer = null;
        _titleBarRow.IsVisible = true;
        _nav.IsVisible = true;
        _titleSearchBox.IsVisible = true;
        _headerTitleTxt.Text = "Prism";
        _backBtn.IsEnabled = _backStack.Count > 0;
        _discord.SetBrowsing(Prism.Core.I18n.L10n.T("В каталоге Prism", "У каталозі Prism", "Browsing Prism catalog"));
    }

    private void SetPipMode(bool pip)
    {
        if (pip == _isPlayerPip) return;
        _isPlayerPip = pip;

        if (pip)
        {
            _posBeforePip = Position;
            _sizeBeforePip = new Size(Width, Height);
            _titleBarRow.IsVisible = false;
            _nav.IsVisible = false;
            _toastBanner.IsVisible = false;
            Grid.SetRow(_playerOverlay, 0);
            Grid.SetRowSpan(_playerOverlay, 2);

            TitleBar.Height = 0;
            TitleBar.ExtendsContentIntoTitleBar = false;
            SystemDecorations = SystemDecorations.None;
            WindowState = WindowState.Normal;
            Topmost = true;
            MinWidth = 320;
            MinHeight = 180;
            Width = 480;
            Height = 270;

            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen is not null)
            {
                var wa = screen.WorkingArea;
                Position = new PixelPoint(wa.Right - 500, wa.Bottom - 290);
            }
        }
        else
        {
            Topmost = false;
            MinWidth = 960;
            MinHeight = 640;
            SystemDecorations = SystemDecorations.Full;
            TitleBar.ExtendsContentIntoTitleBar = true;
            TitleBar.TitleBarHitTestType = TitleBarHitTestType.Complex;
            TitleBar.Height = 46;

            Width = Math.Max(960, _sizeBeforePip.Width);
            Height = Math.Max(640, _sizeBeforePip.Height);
            Position = _posBeforePip;

            Grid.SetRow(_playerOverlay, 1);
            Grid.SetRowSpan(_playerOverlay, 1);
            _titleBarRow.IsVisible = true;
            if (_activePlayer is null)
                _nav.IsVisible = true;
        }
    }

    public async Task HandleExternalArgAsync(string arg)
    {
        try
        {
            if (arg.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
            {
                ShowToast(Prism.Core.I18n.L10n.T("Добавление magnet-ссылки в TorrServer...", "Додавання magnet-посилання до TorrServer...", "Adding magnet link to TorrServer..."));
                var (torrent, _) = await _c.TorrServer.AddAndWaitForFilesAsync(arg, "Magnet", "", null);
                if (torrent is not null)
                {
                    NavigateTo(() => new MyTorrentsView(_c, OpenPlayer), pushBack: false, navTag: "mytorrents");
                    ShowToast(Prism.Core.I18n.L10n.T($"Торрент добавлен: {torrent.Title}", $"Торент додано: {torrent.Title}", $"Torrent added: {torrent.Title}"));
                }
            }
            else if (File.Exists(arg) && arg.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))
            {
                ShowToast(Prism.Core.I18n.L10n.T($"Открытие {Path.GetFileName(arg)}...", $"Відкриття {Path.GetFileName(arg)}...", $"Opening {Path.GetFileName(arg)}..."));
                NavigateTo(() => new MyTorrentsView(_c, OpenPlayer), pushBack: false, navTag: "mytorrents");
            }
        }
        catch { }
    }

    private void SetFullscreen(bool fullscreen)
    {
        if (fullscreen == _isPlayerFullscreen) return;
        _isPlayerFullscreen = fullscreen;

        if (fullscreen)
        {
            if (WindowState != WindowState.FullScreen)
                _stateBeforeFullscreen = WindowState;

            _titleBarRow.IsVisible = false;
            _nav.IsVisible = false;
            _toastBanner.IsVisible = false;
            Grid.SetRow(_playerOverlay, 0);
            Grid.SetRowSpan(_playerOverlay, 2);

            TitleBar.Height = 0;
            TitleBar.ExtendsContentIntoTitleBar = false;
            SystemDecorations = SystemDecorations.None;

            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
                Dispatcher.UIThread.Post(() =>
                {
                    if (_isPlayerFullscreen)
                    {
                        WindowState = WindowState.FullScreen;
                        _activePlayer?.Focus();
                    }
                }, DispatcherPriority.Render);
            }
            else
            {
                WindowState = WindowState.FullScreen;
            }
        }
        else
        {
            WindowState = _stateBeforeFullscreen == WindowState.FullScreen ? WindowState.Normal : _stateBeforeFullscreen;
            SystemDecorations = SystemDecorations.Full;
            TitleBar.ExtendsContentIntoTitleBar = true;
            TitleBar.TitleBarHitTestType = TitleBarHitTestType.Complex;
            TitleBar.Height = 46;

            Grid.SetRow(_playerOverlay, 1);
            Grid.SetRowSpan(_playerOverlay, 1);
            _titleBarRow.IsVisible = true;
            if (_activePlayer is null)
                _nav.IsVisible = true;
        }
    }

    private void RefreshTheme()
    {
        if (Application.Current is null) return;
        var s = _c.SettingsRepo.CurrentSettings;
        WindowsThemeManager.ApplyToApp(Application.Current, s);
        ApplyBackdropAndStyle();
    }

    private void ApplyBackdropAndStyle()
    {
        WindowsThemeManager.ApplyToWindow(this, _c.SettingsRepo.CurrentSettings);
    }

    private void ShowToast(string text)
    {
        _toastText.Text = text;
        _toastBanner.IsVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastBanner.IsVisible = false;
            _toastTimer.Stop();
        };
        _toastTimer.Start();
    }

    private async Task ShowPluginModalAsync(PluginUiModal modal)
    {
        var list = new ListBox
        {
            ItemsSource = modal.Options.Select(o =>
                o.IsSeparator
                    ? $"── {o.Title} ──"
                    : string.IsNullOrWhiteSpace(o.Subtitle) ? o.Title : $"{o.Title} — {o.Subtitle}").ToList(),
            MaxHeight = 400
        };

        var panel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = modal.Message, TextWrapping = TextWrapping.Wrap, IsVisible = !string.IsNullOrWhiteSpace(modal.Message) },
                list
            }
        };

        var dlg = new ContentDialog
        {
            Title = string.IsNullOrWhiteSpace(modal.Title) ? Prism.Core.I18n.L10n.T("Выбор", "Вибір", "Select") : modal.Title,
            Content = panel,
            PrimaryButtonText = Prism.Core.I18n.L10n.T("Выбрать", "Обрати", "Select"),
            CloseButtonText = Prism.Core.I18n.L10n.Current.Close
        };

        var result = await dlg.ShowAsync(this);
        if (result == ContentDialogResult.Primary && list.SelectedIndex >= 0 && list.SelectedIndex < modal.Options.Count)
        {
            var chosen = modal.Options[list.SelectedIndex];
            if (!chosen.IsSeparator)
            {
                _pluginBridge.SelectModalItem(modal.ModalId, chosen.Index);
                return;
            }
        }
        _pluginBridge.DismissModal(modal.ModalId);
    }

    private async Task ShowUpdateDialogAsync(UpdateCheckResult result)
    {
        var rel = result.LatestRelease;
        if (rel is null) return;

        var status = new TextBlock { Text = Prism.Core.I18n.L10n.T($"Доступна версия v{rel.VersionName} (текущая v{result.CurrentVersion})", $"Доступна версія v{rel.VersionName} (поточна v{result.CurrentVersion})", $"Version v{rel.VersionName} available (current v{result.CurrentVersion})"), FontWeight = FontWeight.SemiBold };
        var notes = new ScrollViewer
        {
            MaxHeight = 260,
            Content = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(rel.Body) ? Prism.Core.I18n.L10n.T("Исправления и улучшения производительности.", "Виправлення та покращення продуктивності.", "Bug fixes and performance improvements.") : rel.Body,
                TextWrapping = TextWrapping.Wrap
            }
        };

        var dlg = new ContentDialog
        {
            Title = Prism.Core.I18n.L10n.T($"Обновление Prism Desktop {rel.TagName}", $"Оновлення Prism Desktop {rel.TagName}", $"Prism Desktop Update {rel.TagName}"),
            Content = new StackPanel { Spacing = 10, Children = { status, notes } },
            PrimaryButtonText = rel.InstallerDownloadUrl is not null ? Prism.Core.I18n.L10n.T("Скачать и установить", "Завантажити та встановити", "Download & Install") : Prism.Core.I18n.L10n.T("Открыть GitHub", "Відкрити GitHub", "Open GitHub"),
            CloseButtonText = Prism.Core.I18n.L10n.T("Позже", "Пізніше", "Later")
        };

        var answer = await dlg.ShowAsync(this);
        if (answer != ContentDialogResult.Primary) return;

        if (string.IsNullOrWhiteSpace(rel.InstallerDownloadUrl))
        {
            Process.Start(new ProcessStartInfo(rel.HtmlUrl) { UseShellExecute = true });
            return;
        }

        ShowToast(Prism.Core.I18n.L10n.T($"Загрузка {rel.InstallerName ?? "обновления"}...", $"Завантаження {rel.InstallerName ?? "оновлення"}...", $"Downloading {rel.InstallerName ?? "update"}..."));
        var path = await _c.Updater.DownloadUpdateAsync(rel);
        if (string.IsNullOrWhiteSpace(path))
        {
            Process.Start(new ProcessStartInfo(rel.HtmlUrl) { UseShellExecute = true });
            return;
        }

        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            ForceExit();
        }
        else
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
        }
    }

    private void OnGlobalKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (_activePlayer is null)
            {
                _titleSearchBox.Focus();
                _titleSearchBox.SelectAll();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Escape && _activePlayer is not null)
        {
            if (_isPlayerFullscreen || WindowState == WindowState.FullScreen)
                SetFullscreen(false);
            else
                ClosePlayer();
            e.Handled = true;
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_forceClose && _c.SettingsRepo.CurrentSettings.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        ClosePlayer();
    }

    public void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    public void ForceExit()
    {
        _forceClose = true;
        _statusTimer?.Stop();
        _lanCast.Dispose();
        ClosePlayer();
        Close();
    }
}
