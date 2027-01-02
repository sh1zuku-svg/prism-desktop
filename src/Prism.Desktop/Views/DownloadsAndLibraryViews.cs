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

    private readonly StackPanel _listPanel = new() { Spacing = 12 };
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

        var str = Prism.Core.I18n.L10n.Current;
        var pauseAllBtn = new Button { Content = Prism.Core.I18n.L10n.T("Пауза всем", "Пауза всім", "Pause all") };
        pauseAllBtn.Click += async (_, _) => await _container.DownloadManager.PauseAllAsync();

        var resumeAllBtn = new Button { Content = UiFactory.IconButtonContent(UiFactory.Icons.Play, Prism.Core.I18n.L10n.T("Возобновить", "Відновити", "Resume all")) };
        resumeAllBtn.Click += async (_, _) => await _container.DownloadManager.ResumeAllAsync();

        var folderBtn = new Button { Content = Prism.Core.I18n.L10n.T("Папка загрузок", "Папка завантажень", "Downloads folder") };
        folderBtn.Click += (_, _) => UiFactory.OpenInExplorer(_container.DownloadManager.DownloadsDir());

        var clearBtn = new Button { Content = UiFactory.IconButtonContent(UiFactory.Icons.Close, Prism.Core.I18n.L10n.T("Очистить готовые", "Очистити готові", "Clear completed")) };
        clearBtn.Click += async (_, _) => await _container.DownloadManager.ClearCompletedAsync(deleteFiles: false);

        var delWatchedBtn = new Button { Content = str.DeleteWatched };
        delWatchedBtn.Click += async (_, _) => await _container.DownloadManager.DeleteWatchedAsync(deleteFiles: true);

        var actionsRow = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { pauseAllBtn, resumeAllBtn, folderBtn, clearBtn, delWatchedBtn }
        };
        foreach (Control c in actionsRow.Children) c.Margin = new Thickness(0, 0, 8, 6);

        RenderFilterPills();

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = str.DownloadsTitle, FontSize = 24, FontWeight = FontWeight.Bold },
                    UiFactory.SurfaceCard(_storageTxt, padding: 14),
                    actionsRow,
                    new ScrollViewer
                    {
                        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
                        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                        Content = _filtersRow
                    },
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
        var items = new[]
        {
            ("ALL", Prism.Core.I18n.L10n.T("Все", "Усі", "All")),
            ("ACTIVE", Prism.Core.I18n.L10n.T("Активные", "Активні", "Active")),
            ("COMPLETED", Prism.Core.I18n.L10n.T("Готовые", "Готові", "Completed")),
            ("FAILED", Prism.Core.I18n.L10n.T("Ошибки", "Помилки", "Failed"))
        };
        foreach (var (key, label) in items)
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
            _storageTxt.Text = Prism.Core.I18n.L10n.T(
                $"Занято Prism: {TorrentTitleParser.FormatBytes(stats.UsedBytes)}  •  Свободно на диске: {TorrentTitleParser.FormatBytes(stats.AvailableBytes)}  •  Активных: {stats.ActiveCount}  •  Готово: {stats.CompletedCount}",
                $"Зайнято Prism: {TorrentTitleParser.FormatBytes(stats.UsedBytes)}  •  Вільно на диску: {TorrentTitleParser.FormatBytes(stats.AvailableBytes)}  •  Активних: {stats.ActiveCount}  •  Готово: {stats.CompletedCount}",
                $"Used by Prism: {TorrentTitleParser.FormatBytes(stats.UsedBytes)}  •  Disk free: {TorrentTitleParser.FormatBytes(stats.AvailableBytes)}  •  Active: {stats.ActiveCount}  •  Completed: {stats.CompletedCount}");
            _listPanel.Children.Clear();
            if (shown.Count == 0)
            {
                _listPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.Current.DownloadsEmpty, Opacity = 0.7 });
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
        var str = Prism.Core.I18n.L10n.Current;
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        var pct = d.TotalBytes > 0
            ? Math.Clamp((int)((d.BytesDownloaded * 100L) / d.TotalBytes), 0, 100)
            : (d.IsHls && d.HlsSegmentsTotal > 0 ? Math.Clamp((d.HlsSegmentsDone * 100) / d.HlsSegmentsTotal, 0, 100) : (int?)null);

        var eta = d.Status == DownloadStatus.Downloading && d.SpeedBytesPerSec > 0 && d.TotalBytes > d.BytesDownloaded
            ? FormatEta((d.TotalBytes - d.BytesDownloaded) / d.SpeedBytesPerSec)
            : "";

        var statusLabel = d.Status switch
        {
            DownloadStatus.Completed => str.DownloadDone,
            DownloadStatus.Paused => str.DownloadPaused,
            DownloadStatus.Queued => str.DownloadQueued,
            DownloadStatus.Failed => $"{str.DownloadFailed}: {d.ErrorMessage}",
            DownloadStatus.Cancelled => Prism.Core.I18n.L10n.T("Отменено", "Скасовано", "Cancelled"),
            _ => str.DownloadRunning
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
            parts.Add($"↓ {TorrentTitleParser.FormatBytes(d.SpeedBytesPerSec)}/{unitSec}");
        if (!string.IsNullOrWhiteSpace(eta)) parts.Add($"~{eta}");
        if (d.IsHls && d.HlsSegmentsTotal > 0 && d.Status == DownloadStatus.Downloading)
            parts.Add($"({d.HlsSegmentsDone}/{d.HlsSegmentsTotal})");

        var btnStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (d.Status is DownloadStatus.Downloading or DownloadStatus.Queued)
        {
            var b = new Button { Content = str.DownloadPaused };
            b.Click += async (_, _) => await _container.DownloadManager.PauseAsync(d.Id);
            btnStack.Children.Add(b);
        }
        else if (d.Status is DownloadStatus.Paused or DownloadStatus.Failed)
        {
            var b = new Button
            {
                Content = d.Status == DownloadStatus.Failed
                    ? str.Retry
                    : UiFactory.IconButtonContent(UiFactory.Icons.Play, Prism.Core.I18n.L10n.T("Продолжить", "Продовжити", "Resume")),
                Classes = { "accent" }
            };
            b.Click += async (_, _) => await _container.DownloadManager.ResumeAsync(d.Id);
            btnStack.Children.Add(b);
        }
        else if (d.Status == DownloadStatus.Completed)
        {
            var playBtn = new Button
            {
                Content = UiFactory.IconButtonContent(UiFactory.Icons.Play, Prism.Core.I18n.L10n.T("Смотреть", "Дивитися", "Watch")),
                Classes = { "accent" }
            };
            playBtn.Click += (_, _) => _onPlayLocal(
                d.FilePath,
                d.Title,
                new PlaybackQueueContext("", new[] { new PlaybackEpisodeItem(d.Title, d.FilePath, d.Season, d.Episode) }, 0, d.CardId, d.MediaType, d.PosterPath));
            var extBtn = new Button { Content = UiFactory.VectorIcon(UiFactory.Icons.External, 14) };
            ToolTip.SetTip(extBtn, Prism.Core.I18n.L10n.T("Открыть во внешнем плеере", "Відкрити у зовнішньому плеєрі", "Open in external player"));
            extBtn.Click += (_, _) => ExternalPlayerService.Launch(d.FilePath, d.Title, _container.SettingsRepo.CurrentSettings.ExternalPlayerPath);
            var expBtn = new Button { Content = Prism.Core.I18n.L10n.T("В папке", "У папці", "Open folder") };
            expBtn.Click += (_, _) => UiFactory.OpenInExplorer(d.FilePath);
            btnStack.Children.Add(playBtn);
            btnStack.Children.Add(extBtn);
            btnStack.Children.Add(expBtn);
        }

        if (d.CardId > 0)
        {
            var cardBtn = new Button { Content = Prism.Core.I18n.L10n.T("Карточка", "Картка", "Details") };
            cardBtn.Click += (_, _) => _onOpenDetail(d.MediaType, d.CardId);
            btnStack.Children.Add(cardBtn);
        }

        var delBtn = new Button { Content = UiFactory.VectorIcon(UiFactory.Icons.Close, 14) };
        ToolTip.SetTip(delBtn, str.Delete);
        delBtn.Click += async (_, _) => await _container.DownloadManager.DeleteAsync(d.Id, deleteFile: true);
        btnStack.Children.Add(delBtn);

        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(btnStack, Dock.Right);
        row.Children.Add(btnStack);

        var infoCol = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(0, 0, 12, 0),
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
        return UiFactory.SurfaceCard(row, padding: 14);
    }

    private static string FormatEta(long sec)
    {
        var h = Prism.Core.I18n.L10n.T("ч", "г", "h");
        var m = Prism.Core.I18n.L10n.T("м", "хв", "m");
        var s = Prism.Core.I18n.L10n.T("с", "с", "s");
        if (sec >= 3600) return $"{sec / 3600}{h} {(sec % 3600) / 60}{m}";
        if (sec >= 60) return $"{sec / 60}{m} {sec % 60}{s}";
        return $"{sec}{s}";
    }
}

public sealed class LibraryHubView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly Action<MediaType, int> _onOpenDetail;
    private readonly StackPanel _tabBar = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly Border _contentHost = new();
    private string _activeTab;

    public LibraryHubView(
        PrismContainer container,
        AsyncImageService images,
        Action<MediaType, int> onOpenDetail,
        string initialTab = "bookmarks")
    {
        _container = container;
        _images = images;
        _onOpenDetail = onOpenDetail;
        _activeTab = initialTab?.Trim().ToLowerInvariant() switch
        {
            "history" => "history",
            "timetable" => "timetable",
            _ => "bookmarks"
        };

        var tabScroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Margin = new Thickness(24, 16, 24, 2),
            Content = _tabBar
        };

        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        Grid.SetRow(tabScroller, 0);
        Grid.SetRow(_contentHost, 1);
        layout.Children.Add(tabScroller);
        layout.Children.Add(_contentHost);
        Content = layout;

        SwitchTab(_activeTab);
    }

    private void SwitchTab(string tabKey)
    {
        _activeTab = tabKey;
        RenderTabs();
        _contentHost.Child = _activeTab switch
        {
            "history" => new BookmarksView(_container, _images, m => _onOpenDetail(m.MediaType, m.Id), BookmarkTypes.History),
            "timetable" => new TimetableView(_container, _images, _onOpenDetail),
            _ => new BookmarksView(_container, _images, m => _onOpenDetail(m.MediaType, m.Id), BookmarkTypes.Favorite)
        };
    }

    private void RenderTabs()
    {
        _tabBar.Children.Clear();
        var str = Prism.Core.I18n.L10n.Current;
        var tabs = new[]
        {
            ("bookmarks", str.NavBookmarks),
            ("history", Prism.Core.I18n.L10n.T("История", "Історія", "History")),
            ("timetable", str.NavTimetable)
        };
        foreach (var (key, label) in tabs)
        {
            var btn = new Button { Content = label, Classes = { "pill-tab" } };
            if (_activeTab == key) btn.Classes.Add("accent");
            var k = key;
            btn.Click += (_, _) => SwitchTab(k);
            _tabBar.Children.Add(btn);
        }
    }
}

public sealed class BookmarksView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly Action<MediaItem> _onOpenDetail;

    private readonly WrapPanel _grid = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 6) };
    private readonly Action _bookmarksChangedHandler;
    private string _activeType;

    public BookmarksView(
        PrismContainer container,
        AsyncImageService images,
        Action<MediaItem> onOpenDetail,
        string initialCategory = BookmarkTypes.Favorite)
    {
        _container = container;
        _images = images;
        _onOpenDetail = onOpenDetail;
        _activeType = string.IsNullOrWhiteSpace(initialCategory) ? BookmarkTypes.Favorite : initialCategory;

        RenderCategoryTabs();

        var clearHistBtn = new Button
        {
            Content = UiFactory.IconButtonContent(
                UiFactory.Icons.Close,
                Prism.Core.I18n.L10n.T("Очистить категорию", "Очистити категорію", "Clear category"))
        };
        clearHistBtn.Click += async (_, _) =>
        {
            await _container.Database.ClearBookmarksByTypeAsync(_activeType);
            await LoadAsync();
        };

        var headerDock = new DockPanel { LastChildFill = false };
        var titleBlock = new TextBlock { Text = Prism.Core.I18n.L10n.T("Закладки и История", "Закладки та Історія", "Bookmarks & History"), FontSize = 24, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(titleBlock, Dock.Left);
        DockPanel.SetDock(clearHistBtn, Dock.Right);
        headerDock.Children.Add(titleBlock);
        headerDock.Children.Add(clearHistBtn);

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 14,
                Children =
                {
                    headerDock,
                    new ScrollViewer
                    {
                        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
                        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                        Content = _tabs
                    },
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
        foreach (var (key, label) in BookmarkTypes.UserCategories.Append((BookmarkTypes.History, Prism.Core.I18n.L10n.T("История", "Історія", "History"))))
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
                _grid.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Пусто", "Порожньо", "Empty"), Opacity = 0.7 });
                return;
            }
            foreach (var it in items)
            {
                var card = UiFactory.CreateMediaCard(it, s, _images, _onOpenDetail);
                card.Margin = new Thickness(7);
                _grid.Children.Add(card);
            }
        });
    }
}

public sealed class MyTorrentsView : UserControl
{
    private readonly PrismContainer _container;
    private readonly Action<string, string, PlaybackQueueContext> _onPlay;
    private readonly StackPanel _list = new() { Spacing = 10 };
    private readonly TextBlock _status = new() { Opacity = 0.8 };

    public MyTorrentsView(PrismContainer container, Action<string, string, PlaybackQueueContext> onPlay)
    {
        _container = container;
        _onPlay = onPlay;

        var refreshBtn = new Button { Content = Prism.Core.I18n.L10n.T("Обновить", "Оновити", "Refresh") };
        refreshBtn.Click += (_, _) => _ = LoadAsync();

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 14,
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { new TextBlock { Text = Prism.Core.I18n.L10n.T("Мои торренты (TorrServer)", "Мої торенти (TorrServer)", "My Torrents (TorrServer)"), FontSize = 22, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }, refreshBtn } },
                    _status,
                    _list
                }
            }
        };

        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _status.Text = Prism.Core.I18n.L10n.T("Загружаем список с TorrServer...", "Завантажуємо список з TorrServer...", "Loading list from TorrServer...");
        var items = await _container.TorrServer.ListTorrentsAsync();
        Dispatcher.UIThread.Post(() =>
        {
            _list.Children.Clear();
            _status.Text = items.Count == 0
                ? Prism.Core.I18n.L10n.T("Список пуст или TorrServer не запущен", "Список порожній або TorrServer не запущено", "List is empty or TorrServer is not running")
                : Prism.Core.I18n.L10n.T($"Раздач в TorrServer: {items.Count}", $"Роздач у TorrServer: {items.Count}", $"Torrents in TorrServer: {items.Count}");
            foreach (var torr in items)
            {
                var playBtn = new Button
                {
                    Content = UiFactory.IconButtonContent(UiFactory.Icons.Play, Prism.Core.I18n.L10n.T("Файлы / Смотреть", "Файли / Дивитися", "Files / Watch")),
                    Classes = { "accent" }
                };
                var dropBtn = new Button { Content = UiFactory.IconButtonContent(UiFactory.Icons.Close, Prism.Core.I18n.L10n.Current.Delete) };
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
                var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { playBtn, dropBtn } };
                DockPanel.SetDock(right, Dock.Right);
                row.Children.Add(right);
                row.Children.Add(new StackPanel
                {
                    Margin = new Thickness(0, 0, 12, 0),
                    Children =
                    {
                        new TextBlock { Text = t.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = Prism.Core.I18n.L10n.T($"{TorrentTitleParser.FormatBytes(t.TorrentSize)} • Файлов: {t.Files.Count}", $"{TorrentTitleParser.FormatBytes(t.TorrentSize)} • Файлів: {t.Files.Count}", $"{TorrentTitleParser.FormatBytes(t.TorrentSize)} • Files: {t.Files.Count}"), FontSize = 12, Opacity = 0.7 }
                    }
                });
                _list.Children.Add(UiFactory.SurfaceCard(row, padding: 14));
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
                    new TextBlock { Text = Prism.Core.I18n.L10n.T("Аккаунт, Статистика и Трекеры", "Акаунт, Статистика та Трекери", "Account, Watch Stats & Trackers"), FontSize = 22, FontWeight = FontWeight.SemiBold },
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
            var childTag = acc.Profile.Child ? Prism.Core.I18n.L10n.T("(Детский)", "(Дитячий)", "(Kids)") : "";
            _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new TextBlock { Text = Prism.Core.I18n.L10n.T($"Вы вошли как: {acc.Email}", $"Ви увійшли як: {acc.Email}", $"Signed in as: {acc.Email}"), FontWeight = FontWeight.SemiBold, FontSize = 16 },
                    new TextBlock { Text = Prism.Core.I18n.L10n.T($"Профиль: {acc.Profile.Name} {childTag}", $"Профіль: {acc.Profile.Name} {childTag}", $"Profile: {acc.Profile.Name} {childTag}"), Opacity = 0.8 }
                }
            }));

            var syncBtn = new Button { Content = Prism.Core.I18n.L10n.T("Синхронизировать закладки с CUB", "Синхронізувати закладки з CUB", "Sync bookmarks with CUB"), Classes = { "accent" } };
            syncBtn.Click += async (_, _) =>
            {
                await _container.Repository.SyncBookmarksFromCubAsync();
                await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "CUB", Prism.Core.I18n.L10n.T("Закладки синхронизированы.", "Закладки синхронізовано.", "Bookmarks synced."));
            };

            var outBtn = new Button { Content = Prism.Core.I18n.L10n.T("Выйти из аккаунта", "Вийти з акаунта", "Sign out") };
            outBtn.Click += async (_, _) => { await _container.Cub.SignOutAsync(); await RenderAsync(); };

            _body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { syncBtn, outBtn } });

            var profiles = await _container.Cub.LoadProfilesAsync();
            if (profiles.Count > 0)
            {
                _body.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Профили:", "Профілі:", "Profiles:"), FontWeight = FontWeight.SemiBold });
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
            var pinBox = new TextBox { Watermark = Prism.Core.I18n.L10n.T("6-значный код с cub.best/add", "6-значний код з cub.best/add", "6-digit code from cub.best/add"), Width = 240 };
            var pinBtn = new Button { Content = Prism.Core.I18n.L10n.T("Войти по коду", "Увійти за кодом", "Sign in with PIN"), Classes = { "accent" } };
            pinBtn.Click += async (_, _) =>
            {
                var (newAcc, err) = await _container.Cub.SignInWithPinAsync(pinBox.Text ?? "");
                if (newAcc is not null) { _container.SettingsRepo.UpdateAccount(newAcc); await RenderAsync(); }
                else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), Prism.Core.I18n.L10n.T("Ошибка входа", "Помилка входу", "Sign-in error"), err ?? Prism.Core.I18n.L10n.T("Ошибка", "Помилка", "Error"));
            };

            var emailBox = new TextBox { Watermark = "Email", Width = 260 };
            var passBox = new TextBox { Watermark = Prism.Core.I18n.L10n.T("Пароль", "Пароль", "Password"), PasswordChar = '•', Width = 260 };
            var loginBtn = new Button { Content = Prism.Core.I18n.L10n.T("Войти по Email", "Увійти за Email", "Sign in with Email") };
            loginBtn.Click += async (_, _) =>
            {
                var (newAcc, err) = await _container.Cub.SignInWithEmailAsync(emailBox.Text ?? "", passBox.Text ?? "");
                if (newAcc is not null) { _container.SettingsRepo.UpdateAccount(newAcc); await RenderAsync(); }
                else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), Prism.Core.I18n.L10n.T("Ошибка входа", "Помилка входу", "Sign-in error"), err ?? Prism.Core.I18n.L10n.T("Ошибка", "Помилка", "Error"));
            };

            _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = Prism.Core.I18n.L10n.T("Быстрый вход по коду (Device PIN):", "Швидкий вхід за кодом (Device PIN):", "Quick Sign-in (Device PIN):"), FontWeight = FontWeight.SemiBold },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pinBox, pinBtn } }
                }
            }));
            _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = Prism.Core.I18n.L10n.T("Вход по Email и паролю:", "Вхід за Email та паролем:", "Sign in with Email & Password:"), FontWeight = FontWeight.SemiBold },
                    emailBox, passBox, loginBtn
                }
            }));
        }

        // ---- Watch Statistics Card ----
        var stats = await _container.Repository.GetWatchStatsAsync();
        var totalMin = (int)(stats.TotalWatchedMs / 60_000);
        var hrs = totalMin / 60;
        var mins = totalMin % 60;
        var timeFormatted = hrs > 0
            ? Prism.Core.I18n.L10n.T($"{hrs} ч {mins} м", $"{hrs} год {mins} хв", $"{hrs}h {mins}m")
            : Prism.Core.I18n.L10n.T($"{mins} мин", $"{mins} хв", $"{mins}m");

        Border StatTile(string value, string label) => new()
        {
            Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10),
            MinWidth = 130,
            Margin = new Thickness(0, 0, 8, 8),
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = value, FontSize = 20, FontWeight = FontWeight.Bold },
                    new TextBlock { Text = label, FontSize = 12, Opacity = 0.72 }
                }
            }
        };

        var statsTiles = new WrapPanel
        {
            Children =
            {
                StatTile(timeFormatted, Prism.Core.I18n.L10n.T("Время просмотра", "Час перегляду", "Watch time")),
                StatTile(stats.CompletedMovies.ToString(), Prism.Core.I18n.L10n.T("Фильмов досмотрено", "Фільмів додивлено", "Movies completed")),
                StatTile(stats.CompletedEpisodes.ToString(), Prism.Core.I18n.L10n.T("Серий просмотрено", "Серій переглянуто", "Episodes completed")),
                StatTile(stats.ActiveInProgress.ToString(), Prism.Core.I18n.L10n.T("В процессе", "У процесі", "In progress")),
                StatTile(stats.BookmarksCount.ToString(), Prism.Core.I18n.L10n.Current.NavBookmarks)
            }
        };
        _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = $"📊 {Prism.Core.I18n.L10n.Current.WatchStatsTitle}", FontSize = 16, FontWeight = FontWeight.SemiBold },
                statsTiles
            }
        }));

        // ---- Trakt.tv Tracking & Watchlist Card ----
        var s = _container.SettingsRepo.CurrentSettings;
        var traktIdBox = new TextBox { Watermark = "Trakt Client ID", Text = s.TraktClientId, Width = 280 };
        var traktSecretBox = new TextBox { Watermark = "Trakt Client Secret", Text = s.TraktClientSecret, PasswordChar = '•', Width = 280 };
        traktIdBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TraktClientId = (traktIdBox.Text ?? "").Trim() });
        traktSecretBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TraktClientSecret = (traktSecretBox.Text ?? "").Trim() });

        var traktAutoSw = new ToggleSwitch
        {
            IsChecked = s.TraktAutoScrobble,
            OnContent = Prism.Core.I18n.L10n.T("Авто-скробблинг вкл", "Авто-скробблінг увімкн", "Auto-scrobble ON"),
            OffContent = Prism.Core.I18n.L10n.T("Авто-скробблинг выкл", "Авто-скробблінг вимкн", "Auto-scrobble OFF")
        };
        traktAutoSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TraktAutoScrobble = traktAutoSw.IsChecked == true });

        var traktPanel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "🎬 Trakt.tv", FontSize = 16, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = Prism.Core.I18n.L10n.T("Создайте своё OAuth-приложение на trakt.tv/oauth/applications и вставьте ключи ниже", "Створіть власний OAuth-додаток на trakt.tv/oauth/applications і вставте ключі нижче", "Create your own OAuth app at trakt.tv/oauth/applications and paste keys below"), FontSize = 12, Opacity = 0.72 },
                new WrapPanel
                {
                    Children =
                    {
                        new Border { Margin = new Thickness(0, 0, 8, 6), Child = traktIdBox },
                        new Border { Margin = new Thickness(0, 0, 8, 6), Child = traktSecretBox }
                    }
                },
                traktAutoSw
            }
        };

        if (string.IsNullOrWhiteSpace(s.TraktAccessToken))
        {
            var traktStatus = new TextBlock { FontSize = 12, Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
            var traktLoginBtn = new Button { Content = Prism.Core.I18n.L10n.T("Войти через Trakt (Device Code)", "Увійти через Trakt (Device Code)", "Sign in with Trakt (Device Code)"), Classes = { "accent" } };
            traktLoginBtn.Click += async (_, _) =>
            {
                var cur = _container.SettingsRepo.CurrentSettings;
                var (session, err) = await _container.TrackerSync.RequestTraktDeviceCodeAsync(cur.TraktClientId);
                if (session is null)
                {
                    traktStatus.Text = err ?? "Error";
                    return;
                }
                traktStatus.Text = Prism.Core.I18n.L10n.T($"Откройте {session.VerificationUrl} и введите код: {session.UserCode}", $"Відкрийте {session.VerificationUrl} і введіть код: {session.UserCode}", $"Open {session.VerificationUrl} and enter code: {session.UserCode}");
                try { Process.Start(new ProcessStartInfo(session.VerificationUrl) { UseShellExecute = true }); } catch { /* ignore */ }

                var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Min(180, session.ExpiresInSec));
                var intervalMs = Math.Max(3000, session.IntervalSec * 1000);
                while (DateTimeOffset.UtcNow < deadline)
                {
                    await Task.Delay(intervalMs);
                    var tok = await _container.TrackerSync.PollTraktDeviceTokenAsync(cur.TraktClientId, cur.TraktClientSecret, session.DeviceCode);
                    if (tok is not null)
                    {
                        var uname = await _container.TrackerSync.FetchTraktUsernameAsync(cur.TraktClientId, tok.AccessToken);
                        _container.SettingsRepo.UpdateSettings(x => x with
                        {
                            TraktAccessToken = tok.AccessToken,
                            TraktRefreshToken = tok.RefreshToken,
                            TraktUsername = uname ?? ""
                        });
                        await RenderAsync();
                        return;
                    }
                }
                traktStatus.Text = Prism.Core.I18n.L10n.T("Время действия кода истекло", "Час дії коду вичерпано", "Device code expired");
            };
            traktPanel.Children.Add(traktLoginBtn);
            traktPanel.Children.Add(traktStatus);
        }
        else
        {
            var userLabel = string.IsNullOrWhiteSpace(s.TraktUsername) ? "Trakt.tv" : $"@{s.TraktUsername}";
            traktPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T($"✓ Подключено: {userLabel}", $"✓ Підключено: {userLabel}", $"✓ Connected: {userLabel}"), Foreground = new SolidColorBrush(Color.Parse("#34D399")), FontWeight = FontWeight.SemiBold });

            var importTraktBtn = new Button { Content = Prism.Core.I18n.L10n.T("Импорт Watchlist в Закладки", "Імпорт Watchlist у Закладки", "Import Watchlist to Bookmarks"), Classes = { "accent" } };
            importTraktBtn.Click += async (_, _) =>
            {
                var (items, err) = await _container.TrackerSync.FetchTraktWatchlistAsync(s.TraktClientId, s.TraktAccessToken);
                if (err is not null)
                    await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Trakt.tv", err);
                else
                {
                    await _container.Repository.ImportExternalBookmarksAsync(items);
                    await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Trakt.tv", Prism.Core.I18n.L10n.T($"Импортировано закладок: {items.Count}", $"Імпортовано закладок: {items.Count}", $"Imported bookmarks: {items.Count}"));
                }
            };
            var disTraktBtn = new Button { Content = Prism.Core.I18n.L10n.T("Отключить", "Відключити", "Disconnect") };
            disTraktBtn.Click += async (_, _) =>
            {
                _container.SettingsRepo.UpdateSettings(x => x with { TraktAccessToken = "", TraktRefreshToken = "", TraktUsername = "" });
                await RenderAsync();
            };
            traktPanel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { importTraktBtn, disTraktBtn } });
        }
        _body.Children.Add(UiFactory.SurfaceCard(traktPanel));

        // ---- Shikimori Tracking Card ----
        var shikiTokenBox = new TextBox { Watermark = "Shikimori Access Token (Bearer)", Text = s.ShikimoriAccessToken, PasswordChar = '•', Width = 320 };
        shikiTokenBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ShikimoriAccessToken = (shikiTokenBox.Text ?? "").Trim() });
        var shikiAutoSw = new ToggleSwitch
        {
            IsChecked = s.ShikimoriAutoScrobble,
            OnContent = Prism.Core.I18n.L10n.T("Отмечать серии при ≥88%", "Відмічати серії при ≥88%", "Mark episodes at ≥88%"),
            OffContent = Prism.Core.I18n.L10n.T("Авто-отметка выкл", "Авто-відмітка вимкн", "Auto-mark OFF")
        };
        shikiAutoSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ShikimoriAutoScrobble = shikiAutoSw.IsChecked == true });

        _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "⛩ Shikimori", FontSize = 16, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = Prism.Core.I18n.L10n.T("Оценки аниме загружаются автоматически; токен нужен для автоотметки просмотренных серий", "Оцінки аніме завантажуються автоматично; токен потрібен для автовідмітки переглянутих серій", "Anime ratings load automatically; OAuth token enables auto-marking watched episodes"), FontSize = 12, Opacity = 0.72 },
                shikiTokenBox,
                shikiAutoSw
            }
        }));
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

        var str = Prism.Core.I18n.L10n.Current;
        var urlBox = new TextBox { Watermark = "https://.../plugin.js", Width = 460 };
        var addBtn = new Button { Content = Prism.Core.I18n.L10n.T("+ Установить", "+ Встановити", "+ Install"), Classes = { "accent" } };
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
                new TabItem { Header = Prism.Core.I18n.L10n.T("Установленные", "Встановлені", "Installed"), Content = new ScrollViewer { Content = _installedPanel } },
                new TabItem { Header = str.CubStoreTitle, Content = new ScrollViewer { Content = _storePanel } },
                new TabItem { Header = str.PluginSettingsTitle, Content = new ScrollViewer { Content = _settingsPanel } },
                new TabItem { Header = Prism.Core.I18n.L10n.T("Журнал JS", "Журнал JS", "JS Log"), Content = _logsBox }
            }
        };

        var header = new TextBlock { Text = str.ExtensionsTitle, FontSize = 24, FontWeight = FontWeight.Bold };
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
            var str = Prism.Core.I18n.L10n.Current;
            var onTxt = Prism.Core.I18n.L10n.T("Вкл", "Увімк", "On");
            var offTxt = Prism.Core.I18n.L10n.T("Выкл", "Вимк", "Off");
            _installedPanel.Children.Clear();
            if (list.Count == 0)
            {
                _installedPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Нет установленных плагинов.", "Немає встановлених плагінів.", "No plugins installed."), Opacity = 0.7 });
            }
            foreach (var p in list)
            {
                var sw = new ToggleSwitch { IsChecked = p.Enabled, OnContent = onTxt, OffContent = offTxt };
                var plugin = p;
                sw.IsCheckedChanged += async (_, _) =>
                {
                    await _container.Database.SetPluginEnabledAsync(plugin.Url, sw.IsChecked == true);
                    await SyncAndRefreshAsync();
                };
                var delBtn = new Button { Content = str.Delete };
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
                    var instBtn = new Button { Content = Prism.Core.I18n.L10n.T("Установить", "Встановити", "Install"), Classes = { "accent" } };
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
            _settingsPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Активные плагины не зарегистрировали настроек.", "Активні плагіни не зареєстрували налаштувань.", "Active plugins have not registered any settings."), Opacity = 0.7 });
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

public sealed class TimetableView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly Action<MediaType, int> _onOpenDetail;

    private readonly StackPanel _listPanel = new() { Spacing = 14 };
    private readonly ProgressBar _loading = new() { IsIndeterminate = true, Height = 3, IsVisible = false };
    private readonly TextBlock _statusTxt = new() { Opacity = 0.72, FontSize = 12, IsVisible = false };

    public TimetableView(PrismContainer container, AsyncImageService images, Action<MediaType, int> onOpenDetail)
    {
        _container = container;
        _images = images;
        _onOpenDetail = onOpenDetail;

        var titleBlock = new TextBlock
        {
            Text = Prism.Core.I18n.L10n.Current.NavTimetable,
            FontSize = 24,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };

        var refreshBtn = new Button
        {
            Content = Prism.Core.I18n.L10n.T("Обновить", "Оновити", "Refresh"),
            Classes = { "accent" }
        };
        refreshBtn.Click += (_, _) => _ = LoadAsync(forceRefresh: true);

        var headerDock = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(titleBlock, Dock.Left);
        DockPanel.SetDock(refreshBtn, Dock.Right);
        headerDock.Children.Add(titleBlock);
        headerDock.Children.Add(refreshBtn);

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 14,
                Children =
                {
                    headerDock,
                    _loading,
                    _statusTxt,
                    _listPanel
                }
            }
        };

        _ = LoadAsync(forceRefresh: true);
    }

    private async Task LoadAsync(bool forceRefresh)
    {
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var tomorrow = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");

        Dispatcher.UIThread.Post(() =>
        {
            _loading.IsVisible = true;
            _statusTxt.IsVisible = false;
        });

        // Show cached entries immediately while refreshing from TMDB
        var cached = await _container.Database.GetUpcomingTimetableAsync(today);
        if (cached.Count > 0)
        {
            RenderEntries(cached, today, tomorrow);
        }

        if (forceRefresh)
        {
            try
            {
                await _container.Repository.RefreshTimetableAsync();
            }
            catch
            {
                // Fall back gracefully to cached entries
            }
        }

        var entries = await _container.Database.GetUpcomingTimetableAsync(today);
        RenderEntries(entries, today, tomorrow);
        Dispatcher.UIThread.Post(() => _loading.IsVisible = false);
    }

    private void RenderEntries(IReadOnlyList<TimetableEntry> entries, string today, string tomorrow)
    {
        var s = _container.SettingsRepo.CurrentSettings;
        Dispatcher.UIThread.Post(() =>
        {
            _listPanel.Children.Clear();
            if (entries.Count == 0)
            {
                _listPanel.Children.Add(UiFactory.SurfaceCard(new TextBlock
                {
                    Text = Prism.Core.I18n.L10n.T(
                        "Нет предстоящих серий. Добавьте сериалы в «Смотрю», «Запланировано» или «Избранное».",
                        "Немає майбутніх серій. Додайте серіали до «Дивлюся», «Заплановано» або «Вибране».",
                        "No upcoming episodes. Add series to Watching, Planned, or Favorites."),
                    Opacity = 0.72,
                    TextWrapping = TextWrapping.Wrap
                }, padding: 16));
                return;
            }

            foreach (var group in entries.GroupBy(e => e.AirDate))
            {
                var dateLabel = group.Key == today
                    ? Prism.Core.I18n.L10n.T("Сегодня", "Сьогодні", "Today")
                    : group.Key == tomorrow
                        ? Prism.Core.I18n.L10n.T("Завтра", "Завтра", "Tomorrow")
                        : group.Key;

                var groupHeader = new TextBlock
                {
                    Text = dateLabel,
                    FontSize = 17,
                    FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(0, 4, 0, 2)
                };

                var cardsStack = new StackPanel { Spacing = 10 };
                foreach (var entry in group)
                {
                    cardsStack.Children.Add(BuildEpisodeCard(entry, s));
                }

                _listPanel.Children.Add(new StackPanel
                {
                    Spacing = 8,
                    Children = { groupHeader, cardsStack }
                });
            }
        });
    }

    private Control BuildEpisodeCard(TimetableEntry entry, AppSettings s)
    {
        var thumbUrl = TmdbApi.ImageUrl(entry.StillPath ?? entry.PosterPath, "w300", s);
        var thumbImg = new Image
        {
            Width = 144,
            Height = 81,
            Stretch = Stretch.UniformToFill
        };
        _images.Bind(thumbImg, thumbUrl, 300);

        var thumbFrame = new Border
        {
            Width = 144,
            Height = 81,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Background = new SolidColorBrush(Color.Parse("#181B24")),
            BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = thumbImg
        };
        thumbFrame.Classes.Add("card-frame");

        var epCode = $"S{entry.SeasonNumber:00}E{entry.EpisodeNumber:00}";
        var epLine = string.IsNullOrWhiteSpace(entry.EpisodeName)
            ? epCode
            : $"{epCode} • {entry.EpisodeName}";

        var infoStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 4,
            Margin = new Thickness(14, 0, 12, 0),
            Children =
            {
                new TextBlock
                {
                    Text = entry.SeriesName,
                    FontSize = 15,
                    FontWeight = FontWeight.SemiBold,
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = epLine,
                    FontSize = 13,
                    Opacity = 0.85,
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };

        var dateBadge = UiFactory.Badge(entry.AirDate, "#28FFFFFF", "#E2E8F0");
        dateBadge.VerticalAlignment = VerticalAlignment.Center;

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };
        Grid.SetColumn(thumbFrame, 0);
        Grid.SetColumn(infoStack, 1);
        Grid.SetColumn(dateBadge, 2);
        row.Children.Add(thumbFrame);
        row.Children.Add(infoStack);
        row.Children.Add(dateBadge);

        var card = UiFactory.SurfaceCard(row, cornerRadius: 12, padding: 12);
        var e = entry;
        var btn = new Button
        {
            Content = card,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
        };
        btn.Classes.Add("accent-card");
        btn.Click += (_, _) => _onOpenDetail(MediaType.Tv, e.CardId);
        return btn;
    }
}

