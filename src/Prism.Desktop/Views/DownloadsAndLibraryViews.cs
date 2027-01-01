using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;

namespace Prism.Desktop.Views;

public sealed class DownloadsView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly Action<MediaType, int> _onOpenDetail;
    private readonly Action<string, string, PlaybackQueueContext> _onPlayLocal;

    private readonly StackPanel _listPanel = new() { Spacing = 10 };
    private readonly StackPanel _filtersRow = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly TextBlock _storageTxt = new() { FontWeight = FontWeight.SemiBold };
    private readonly Action _downloadsChangedHandler;
    private string _filter = "ALL"; // ALL | ACTIVE | COMPLETED | FAILED

    public DownloadsView(
        PrismContainer container,
        AsyncImageService images,
        Action<MediaType, int> onOpenDetail,
        Action<string, string, PlaybackQueueContext> onPlayLocal)
    {
        _container = container;
        _images = images;
        _onOpenDetail = onOpenDetail;
        _onPlayLocal = onPlayLocal;

        var pauseAllBtn = new Button { Content = "⏸ Пауза всем" };
        pauseAllBtn.Click += async (_, _) => await _container.DownloadManager.PauseAllAsync();

        var resumeAllBtn = new Button { Content = "▶ Возобновить" };
        resumeAllBtn.Click += async (_, _) => await _container.DownloadManager.ResumeAllAsync();

        var folderBtn = new Button { Content = "📁 Папка загрузок" };
        folderBtn.Click += (_, _) => UiFactory.OpenInExplorer(_container.DownloadManager.DownloadsDir());

        var clearBtn = new Button { Content = "🗑 Очистить готовые" };
        clearBtn.Click += async (_, _) => await _container.DownloadManager.ClearCompletedAsync(deleteFiles: false);

        var actionsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { pauseAllBtn, resumeAllBtn, folderBtn, clearBtn }
        };

        RenderFilterPills();

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Менеджер загрузок", FontSize = 24, FontWeight = FontWeight.Bold },
                    UiFactory.SurfaceCard(_storageTxt, padding: 14),
                    actionsRow,
                    _filtersRow,
                    _listPanel
                }
            }
        };

        _downloadsChangedHandler = () => Dispatcher.UIThread.Post(() => _ = RefreshAsync());
        _container.DownloadManager.DownloadsChanged += _downloadsChangedHandler;
        DetachedFromVisualTree += (_, _) => _container.DownloadManager.DownloadsChanged -= _downloadsChangedHandler;
        _ = RefreshAsync();
    }

    private void RenderFilterPills()
    {
        _filtersRow.Children.Clear();
        foreach (var (key, label) in new[] { ("ALL", "Все"), ("ACTIVE", "Активные"), ("COMPLETED", "Готовые"), ("FAILED", "Ошибки") })
        {
            var b = new Button { Content = label, Classes = { "pill-tab" } };
            if (_filter == key) b.Classes.Add("accent");
            var k = key;
            b.Click += (_, _) => { _filter = k; RenderFilterPills(); _ = RefreshAsync(); };
            _filtersRow.Children.Add(b);
        }
    }

    public async Task RefreshAsync()
    {
        var all = await _container.DownloadManager.GetDownloadsAsync();
        var stats = _container.DownloadManager.ComputeStorageStats(all);
        var shown = _filter switch
        {
            "ACTIVE" => all.Where(x => x.Status is DownloadStatus.Downloading or DownloadStatus.Queued or DownloadStatus.Paused).ToList(),
            "COMPLETED" => all.Where(x => x.Status == DownloadStatus.Completed).ToList(),
            "FAILED" => all.Where(x => x.Status is DownloadStatus.Failed or DownloadStatus.Cancelled).ToList(),
            _ => all
        };

        Dispatcher.UIThread.Post(() =>
        {
            _storageTxt.Text = $"Занято Prism: {TorrentTitleParser.FormatBytes(stats.UsedBytes)}  •  Свободно на диске: {TorrentTitleParser.FormatBytes(stats.AvailableBytes)}  •  Активных: {stats.ActiveCount}  •  Готово: {stats.CompletedCount}";
            _listPanel.Children.Clear();
            if (shown.Count == 0)
            {
                _listPanel.Children.Add(new TextBlock { Text = "Список загрузок пуст.", Opacity = 0.7 });
                return;
            }

            var s = _container.SettingsRepo.CurrentSettings;
            foreach (var d in shown)
            {
                _listPanel.Children.Add(BuildDownloadCard(d, s));
            }
        });
    }

    private Control BuildDownloadCard(DownloadEntity d, AppSettings s)
    {
        var pct = d.TotalBytes > 0
            ? Math.Clamp((int)((d.BytesDownloaded * 100L) / d.TotalBytes), 0, 100)
            : (d.IsHls && d.HlsSegmentsTotal > 0 ? Math.Clamp((d.HlsSegmentsDone * 100) / d.HlsSegmentsTotal, 0, 100) : (int?)null);

        var eta = d.Status == DownloadStatus.Downloading && d.SpeedBytesPerSec > 0 && d.TotalBytes > d.BytesDownloaded
            ? FormatEta((d.TotalBytes - d.BytesDownloaded) / d.SpeedBytesPerSec)
            : "";

        var statusLabel = d.Status switch
        {
            DownloadStatus.Completed => "Готово",
            DownloadStatus.Paused => "Пауза",
            DownloadStatus.Queued => "В очереди",
            DownloadStatus.Failed => $"Ошибка: {d.ErrorMessage}",
            DownloadStatus.Cancelled => "Отменено",
            _ => "Загружается"
        };

        var parts = new List<string> { statusLabel };
        if (pct is not null && d.Status != DownloadStatus.Completed) parts.Add($"{pct}%");
        if (d.BytesDownloaded > 0 || d.TotalBytes > 0)
        {
            parts.Add(d.Status == DownloadStatus.Completed
                ? TorrentTitleParser.FormatBytes(d.TotalBytes > 0 ? d.TotalBytes : d.BytesDownloaded)
                : $"{TorrentTitleParser.FormatBytes(d.BytesDownloaded)} / {TorrentTitleParser.FormatBytes(d.TotalBytes)}");
        }
        if (d.Status == DownloadStatus.Downloading && d.SpeedBytesPerSec > 0)
            parts.Add($"↓ {TorrentTitleParser.FormatBytes(d.SpeedBytesPerSec)}/с");
        if (!string.IsNullOrWhiteSpace(eta)) parts.Add($"~{eta}");
        if (d.IsHls && d.HlsSegmentsTotal > 0 && d.Status == DownloadStatus.Downloading)
            parts.Add($"({d.HlsSegmentsDone}/{d.HlsSegmentsTotal})");

        var btnStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (d.Status is DownloadStatus.Downloading or DownloadStatus.Queued)
        {
            var b = new Button { Content = "⏸ Пауза" };
            b.Click += async (_, _) => await _container.DownloadManager.PauseAsync(d.Id);
            btnStack.Children.Add(b);
        }
        else if (d.Status is DownloadStatus.Paused or DownloadStatus.Failed)
        {
            var b = new Button { Content = d.Status == DownloadStatus.Failed ? "↻ Повтор" : "▶ Продолжить", Classes = { "accent" } };
            b.Click += async (_, _) => await _container.DownloadManager.ResumeAsync(d.Id);
            btnStack.Children.Add(b);
        }
        else if (d.Status == DownloadStatus.Completed)
        {
            var playBtn = new Button { Content = "▶ Смотреть", Classes = { "accent" } };
            playBtn.Click += (_, _) => _onPlayLocal(
                d.FilePath,
                d.Title,
                new PlaybackQueueContext("", new[] { new PlaybackEpisodeItem(d.Title, d.FilePath, d.Season, d.Episode) }, 0, d.CardId, d.MediaType, d.PosterPath));
            var extBtn = new Button { Content = "↗" };
            ToolTip.SetTip(extBtn, "Открыть во внешнем плеере");
            extBtn.Click += (_, _) => ExternalPlayerService.Launch(d.FilePath, d.Title, _container.SettingsRepo.CurrentSettings.ExternalPlayerPath);
            var expBtn = new Button { Content = "📁 В папке" };
            expBtn.Click += (_, _) => UiFactory.OpenInExplorer(d.FilePath);
            btnStack.Children.Add(playBtn);
            btnStack.Children.Add(extBtn);
            btnStack.Children.Add(expBtn);
        }

        if (d.CardId > 0)
        {
            var cardBtn = new Button { Content = "Карточка" };
            cardBtn.Click += (_, _) => _onOpenDetail(d.MediaType, d.CardId);
            btnStack.Children.Add(cardBtn);
        }

        var delBtn = new Button { Content = "🗑" };
        delBtn.Click += async (_, _) => await _container.DownloadManager.DeleteAsync(d.Id, deleteFile: true);
        btnStack.Children.Add(delBtn);

        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(btnStack, Dock.Right);
        row.Children.Add(btnStack);

        var infoCol = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = d.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = string.Join("  •  ", parts), FontSize = 12, Opacity = 0.8 }
            }
        };

        if (d.Status is DownloadStatus.Downloading or DownloadStatus.Paused or DownloadStatus.Queued)
        {
            infoCol.Children.Add(new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                IsIndeterminate = pct is null,
                Value = pct ?? 0,
                Height = 5,
                Margin = new Thickness(0, 4, 12, 0)
            });
        }
        row.Children.Add(infoCol);
        return UiFactory.SurfaceCard(row, padding: 12);
    }

    private static string FormatEta(long sec)
    {
        if (sec >= 3600) return $"{sec / 3600}ч {(sec % 3600) / 60}м";
        if (sec >= 60) return $"{sec / 60}м {sec % 60}с";
        return $"{sec}с";
    }
}

public sealed class BookmarksView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly Action<MediaItem> _onOpenDetail;

    private readonly WrapPanel _grid = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 14) };
    private readonly Action _bookmarksChangedHandler;
    private string _activeType = BookmarkTypes.Favorite;

    public BookmarksView(PrismContainer container, AsyncImageService images, Action<MediaItem> onOpenDetail)
    {
        _container = container;
        _images = images;
        _onOpenDetail = onOpenDetail;

        RenderCategoryTabs();

        var clearHistBtn = new Button { Content = "Очистить категорию" };
        clearHistBtn.Click += async (_, _) =>
        {
            await _container.Database.ClearBookmarksByTypeAsync(_activeType);
            await LoadAsync();
        };

        var headerDock = new DockPanel { LastChildFill = false };
        var titleBlock = new TextBlock { Text = "Закладки и История", FontSize = 24, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(titleBlock, Dock.Left);
        DockPanel.SetDock(clearHistBtn, Dock.Right);
        headerDock.Children.Add(titleBlock);
        headerDock.Children.Add(clearHistBtn);

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 12,
                Children =
                {
                    headerDock,
                    new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = _tabs },
                    _grid
                }
            }
        };

        _bookmarksChangedHandler = () => Dispatcher.UIThread.Post(() => _ = LoadAsync());
        _container.Repository.BookmarksChanged += _bookmarksChangedHandler;
        DetachedFromVisualTree += (_, _) => _container.Repository.BookmarksChanged -= _bookmarksChangedHandler;
        _ = LoadAsync();
    }

    private void RenderCategoryTabs()
    {
        _tabs.Children.Clear();
        foreach (var (key, label) in BookmarkTypes.UserCategories.Append((BookmarkTypes.History, "История")))
        {
            var btn = new Button { Content = label, Classes = { "pill-tab" } };
            if (_activeType == key) btn.Classes.Add("accent");
            var k = key;
            btn.Click += (_, _) => { _activeType = k; RenderCategoryTabs(); _ = LoadAsync(); };
            _tabs.Children.Add(btn);
        }
    }

    private async Task LoadAsync()
    {
        var items = (await _container.Database.GetBookmarksAsync(_activeType)).Select(b => b.ToMediaItem()).ToList();
        var s = _container.SettingsRepo.CurrentSettings;
        Dispatcher.UIThread.Post(() =>
        {
            _grid.Children.Clear();
            if (items.Count == 0)
            {
                _grid.Children.Add(new TextBlock { Text = "Пусто", Opacity = 0.7 });
                return;
            }
            foreach (var it in items)
            {
                var card = UiFactory.CreateMediaCard(it, s, _images, _onOpenDetail);
                card.Margin = new Thickness(6);
                _grid.Children.Add(card);
            }
        });
    }
}

public sealed class MyTorrentsView : UserControl
{
    private readonly PrismContainer _container;
    private readonly Action<string, string, PlaybackQueueContext> _onPlay;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly TextBlock _status = new() { Opacity = 0.8 };

    public MyTorrentsView(PrismContainer container, Action<string, string, PlaybackQueueContext> onPlay)
    {
        _container = container;
        _onPlay = onPlay;

        var refreshBtn = new Button { Content = "↻ Обновить" };
        refreshBtn.Click += (_, _) => _ = LoadAsync();

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(24, 16),
                Spacing = 12,
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { new TextBlock { Text = "Мои торренты (TorrServer)", FontSize = 22, FontWeight = FontWeight.SemiBold }, refreshBtn } },
                    _status,
                    _list
                }
            }
        };

        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _status.Text = "Загружаем список с TorrServer...";
        var items = await _container.TorrServer.ListTorrentsAsync();
        Dispatcher.UIThread.Post(() =>
        {
            _list.Children.Clear();
            _status.Text = items.Count == 0 ? "Список пуст или TorrServer не запущен" : $"Раздач в TorrServer: {items.Count}";
            foreach (var torr in items)
            {
                var playBtn = new Button { Content = "Файлы / Смотреть", Classes = { "accent" } };
                var dropBtn = new Button { Content = "Удалить" };
                var t = torr;
                playBtn.Click += async (_, _) =>
                {
                    var owner = TopLevel.GetTopLevel(this);
                    var (det, _) = await _container.TorrServer.WaitForFilesAsync(t.Hash, 4);
                    var full = det ?? t;
                    if (full.Files.Count > 0)
                        await UiFactory.LaunchTorrentPreloadAsync(owner, _container, full, 0, 0, MediaType.Movie, null, _onPlay);
                };
                dropBtn.Click += async (_, _) => { await _container.TorrServer.DropTorrentAsync(t.Hash); await LoadAsync(); };

                var row = new DockPanel { LastChildFill = true };
                var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { playBtn, dropBtn } };
                DockPanel.SetDock(right, Dock.Right);
                row.Children.Add(right);
                row.Children.Add(new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = t.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = $"{TorrentTitleParser.FormatBytes(t.TorrentSize)} • Файлов: {t.Files.Count}", FontSize = 12, Opacity = 0.7 }
                    }
                });
                _list.Children.Add(UiFactory.SurfaceCard(row, padding: 12));
            }
        });
    }
}

public sealed class AccountView : UserControl
{
    private readonly PrismContainer _container;
    private readonly StackPanel _body = new() { Spacing = 14 };

    public AccountView(PrismContainer container)
    {
        _container = container;
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(24, 16),
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = "Аккаунт CUB и Профили", FontSize = 22, FontWeight = FontWeight.SemiBold },
                    _body
                }
            }
        };
        _ = RenderAsync();
    }

    private async Task RenderAsync()
    {
        var acc = _container.SettingsRepo.CurrentAccount;
        _body.Children.Clear();
        if (acc.IsLoggedIn)
        {
            _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new TextBlock { Text = $"Вы вошли как: {acc.Email}", FontWeight = FontWeight.SemiBold, FontSize = 16 },
                    new TextBlock { Text = $"Профиль: {acc.Profile.Name} {(acc.Profile.Child ? "(Детский)" : "")}", Opacity = 0.8 }
                }
            }));

            var syncBtn = new Button { Content = "Синхронизировать закладки с CUB", Classes = { "accent" } };
            syncBtn.Click += async (_, _) =>
            {
                await _container.Repository.SyncBookmarksFromCubAsync();
                await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "CUB", "Закладки синхронизированы.");
            };

            var outBtn = new Button { Content = "Выйти из аккаунта" };
            outBtn.Click += async (_, _) => { await _container.Cub.SignOutAsync(); await RenderAsync(); };

            _body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { syncBtn, outBtn } });

            var profiles = await _container.Cub.LoadProfilesAsync();
            if (profiles.Count > 0)
            {
                _body.Children.Add(new TextBlock { Text = "Профили:", FontWeight = FontWeight.SemiBold });
                var pWrap = new WrapPanel();
                foreach (var p in profiles)
                {
                    var pb = new Button { Content = p.Name, Margin = new Thickness(0, 0, 8, 8) };
                    if (p.Id == acc.Profile.Id) pb.Classes.Add("accent");
                    var prof = p;
                    pb.Click += async (_, _) =>
                    {
                        _container.SettingsRepo.UpdateAccount(acc with { Profile = prof });
                        await RenderAsync();
                    };
                    pWrap.Children.Add(pb);
                }
                _body.Children.Add(pWrap);
            }
        }
        else
        {
            var pinBox = new TextBox { Watermark = "6-значный код с cub.best/add", Width = 240 };
            var pinBtn = new Button { Content = "Войти по коду", Classes = { "accent" } };
            pinBtn.Click += async (_, _) =>
            {
                var (newAcc, err) = await _container.Cub.SignInWithPinAsync(pinBox.Text ?? "");
                if (newAcc is not null) { _container.SettingsRepo.UpdateAccount(newAcc); await RenderAsync(); }
                else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Ошибка входа", err ?? "Ошибка");
            };

            var emailBox = new TextBox { Watermark = "Email", Width = 260 };
            var passBox = new TextBox { Watermark = "Пароль", PasswordChar = '•', Width = 260 };
            var loginBtn = new Button { Content = "Войти по Email" };
            loginBtn.Click += async (_, _) =>
            {
                var (newAcc, err) = await _container.Cub.SignInWithEmailAsync(emailBox.Text ?? "", passBox.Text ?? "");
                if (newAcc is not null) { _container.SettingsRepo.UpdateAccount(newAcc); await RenderAsync(); }
                else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Ошибка входа", err ?? "Ошибка");
            };

            _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = "Быстрый вход по коду (Device PIN):", FontWeight = FontWeight.SemiBold },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pinBox, pinBtn } }
                }
            }));
            _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = "Вход по Email и паролю:", FontWeight = FontWeight.SemiBold },
                    emailBox, passBox, loginBtn
                }
            }));
        }
    }
}

public sealed class ExtensionsView : UserControl
{
    private readonly PrismContainer _container;
    private readonly PluginBridgeDesktop _plugins;
    private readonly Func<IntPtr> _hwndProvider;
    private readonly StackPanel _installedPanel = new() { Spacing = 8 };
    private readonly StackPanel _storePanel = new() { Spacing = 8 };
    private readonly StackPanel _settingsPanel = new() { Spacing = 8 };
    private readonly TextBox _logsBox = new() { IsReadOnly = true, AcceptsReturn = true };
    private readonly Action _stateChangedHandler;

    public ExtensionsView(PrismContainer container, PluginBridgeDesktop plugins, Func<IntPtr> hwndProvider)
    {
        _container = container;
        _plugins = plugins;
        _hwndProvider = hwndProvider;

        var urlBox = new TextBox { Watermark = "https://.../plugin.js", Width = 460 };
        var addBtn = new Button { Content = "+ Установить", Classes = { "accent" } };
        addBtn.Click += async (_, _) =>
        {
            var u = urlBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(u)) return;
            await _container.Database.UpsertPluginAsync(new InstalledPlugin(u, Path.GetFileName(u), true));
            urlBox.Text = "";
            await SyncAndRefreshAsync();
        };

        var tabs = new TabControl
        {
            Margin = new Thickness(0, 4, 0, 0),
            Items =
            {
                new TabItem { Header = "Установленные", Content = new ScrollViewer { Content = _installedPanel } },
                new TabItem { Header = "Магазин CUB", Content = new ScrollViewer { Content = _storePanel } },
                new TabItem { Header = "Настройки плагинов", Content = new ScrollViewer { Content = _settingsPanel } },
                new TabItem { Header = "Журнал JS", Content = _logsBox }
            }
        };

        var header = new TextBlock { Text = "Расширения и JS-плагины", FontSize = 24, FontWeight = FontWeight.Bold };
        var addBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { urlBox, addBtn } };

        var grid = new Grid
        {
            Margin = new Thickness(24, 18, 24, 24),
            RowDefinitions = new RowDefinitions("Auto,Auto,*")
        };
        Grid.SetRow(header, 0);
        Grid.SetRow(addBar, 1);
        addBar.Margin = new Thickness(0, 12, 0, 8);
        Grid.SetRow(tabs, 2);
        grid.Children.Add(header);
        grid.Children.Add(addBar);
        grid.Children.Add(tabs);
        Content = grid;

        _stateChangedHandler = () => Dispatcher.UIThread.Post(RenderPluginSettingsAndLogs);
        _plugins.StateChanged += _stateChangedHandler;
        DetachedFromVisualTree += (_, _) => _plugins.StateChanged -= _stateChangedHandler;
        _ = RefreshAsync();
        _ = LoadStoreAsync();
    }

    private async Task SyncAndRefreshAsync()
    {
        var all = await _container.Database.GetPluginsAsync();
        await _plugins.SyncPluginsAsync(_hwndProvider(), all.Where(p => p.Enabled).Select(p => p.Url).ToList());
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        var list = await _container.Database.GetPluginsAsync();
        Dispatcher.UIThread.Post(() =>
        {
            _installedPanel.Children.Clear();
            if (list.Count == 0)
            {
                _installedPanel.Children.Add(new TextBlock { Text = "Нет установленных плагинов.", Opacity = 0.7 });
            }
            foreach (var p in list)
            {
                var sw = new ToggleSwitch { IsChecked = p.Enabled, OnContent = "Вкл", OffContent = "Выкл" };
                var plugin = p;
                sw.IsCheckedChanged += async (_, _) =>
                {
                    await _container.Database.SetPluginEnabledAsync(plugin.Url, sw.IsChecked == true);
                    await SyncAndRefreshAsync();
                };
                var delBtn = new Button { Content = "Удалить" };
                delBtn.Click += async (_, _) =>
                {
                    await _container.Database.DeletePluginAsync(plugin.Url);
                    await SyncAndRefreshAsync();
                };
                var row = new DockPanel { LastChildFill = true };
                var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { sw, delBtn } };
                DockPanel.SetDock(right, Dock.Right);
                row.Children.Add(right);
                row.Children.Add(new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = string.IsNullOrWhiteSpace(p.Name) ? p.Url : p.Name, FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = p.Url, FontSize = 11, Opacity = 0.7 }
                    }
                });
                _installedPanel.Children.Add(UiFactory.SurfaceCard(row, padding: 10));
            }
            RenderPluginSettingsAndLogs();
        });
    }

    private async Task LoadStoreAsync()
    {
        var groups = await _container.Cub.LoadStoreExtensionsAsync();
        Dispatcher.UIThread.Post(() =>
        {
            _storePanel.Children.Clear();
            foreach (var g in groups)
            {
                _storePanel.Children.Add(new TextBlock { Text = g.Title, FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
                foreach (var item in g.Items)
                {
                    var instBtn = new Button { Content = "Установить", Classes = { "accent" } };
                    var ext = item;
                    instBtn.Click += async (_, _) =>
                    {
                        await _container.Database.UpsertPluginAsync(new InstalledPlugin(ext.Url, ext.Name, true, IsFromCub: true));
                        await SyncAndRefreshAsync();
                    };
                    var row = new DockPanel { LastChildFill = true };
                    DockPanel.SetDock(instBtn, Dock.Right);
                    row.Children.Add(instBtn);
                    row.Children.Add(new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = $"{ext.Name}  •  {ext.Author}", FontWeight = FontWeight.SemiBold },
                            new TextBlock { Text = ext.Description, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap }
                        }
                    });
                    _storePanel.Children.Add(UiFactory.SurfaceCard(row, padding: 10));
                }
            }
        });
    }

    private void RenderPluginSettingsAndLogs()
    {
        _settingsPanel.Children.Clear();
        if (_plugins.PluginSettings.Count == 0)
        {
            _settingsPanel.Children.Add(new TextBlock { Text = "Активные плагины не зарегистрировали настроек.", Opacity = 0.7 });
        }
        foreach (var comp in _plugins.PluginSettings)
        {
            _settingsPanel.Children.Add(new TextBlock { Text = comp.Name, FontSize = 16, FontWeight = FontWeight.SemiBold });
            foreach (var p in comp.Params)
            {
                var param = p;
                var row = new DockPanel { LastChildFill = true };
                if (p.Type == "toggle")
                {
                    var sw = new ToggleSwitch { IsChecked = p.Value.Equals("true", StringComparison.OrdinalIgnoreCase) };
                    sw.IsCheckedChanged += (_, _) => _plugins.UpdateSettingValue(param.Name, sw.IsChecked == true ? "true" : "false");
                    DockPanel.SetDock(sw, Dock.Right);
                    row.Children.Add(sw);
                }
                else
                {
                    var tb = new TextBox { Text = p.Value, Width = 180 };
                    var saveBtn = new Button { Content = "OK" };
                    saveBtn.Click += (_, _) => _plugins.UpdateSettingValue(param.Name, tb.Text ?? "");
                    var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { tb, saveBtn } };
                    DockPanel.SetDock(right, Dock.Right);
                    row.Children.Add(right);
                }
                row.Children.Add(new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = p.Title, FontWeight = FontWeight.Medium },
                        new TextBlock { Text = p.Description, FontSize = 11, Opacity = 0.7 }
                    }
                });
                _settingsPanel.Children.Add(UiFactory.SurfaceCard(row, padding: 10));
            }
        }
        _logsBox.Text = string.Join(Environment.NewLine, _plugins.Logs);
    }
}
