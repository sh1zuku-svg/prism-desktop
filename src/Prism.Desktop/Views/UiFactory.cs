using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Prism.Core.Data;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;

namespace Prism.Desktop.Views;

public sealed record LabeledOption<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public static class UiFactory
{
    public static Button CreateMediaCard(
        MediaItem item,
        AppSettings settings,
        AsyncImageService images,
        Action<MediaItem> onClick,
        double width = 160)
    {
        var img = new Image
        {
            Width = width,
            Height = width * 1.48,
            Stretch = Stretch.UniformToFill
        };
        var posterUrl = TmdbApi.ImageUrl(item.PosterPath, settings.PosterSize, settings);
        images.Bind(img, posterUrl, 340);

        var imgBox = new Grid
        {
            Width = width,
            Height = width * 1.48,
            ClipToBounds = true,
            Children = { img }
        };

        var overlayStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(7),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };

        if (item.VoteAverage > 0.1)
        {
            overlayStack.Children.Add(Badge($"★ {item.VoteAverage:0.0}", "#D911131A", "#F5B841"));
        }
        if (settings.ShowCardQuality && !string.IsNullOrWhiteSpace(item.ReleaseQuality))
        {
            overlayStack.Children.Add(Badge(item.ReleaseQuality.ToUpperInvariant(), "#D91B3A57", "#90CAF9"));
        }
        if (item.MediaType == MediaType.Tv)
        {
            overlayStack.Children.Add(Badge("TV", "#D9331E54", "#D8B4FE"));
        }
        imgBox.Children.Add(overlayStack);

        var roundedImg = new Border
        {
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.Parse("#181B24")),
            Child = imgBox
        };
        roundedImg.Classes.Add("card-frame");

        var titleBlock = new TextBlock
        {
            Text = item.Title,
            FontWeight = FontWeight.SemiBold,
            FontSize = 13,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var subBlock = new TextBlock
        {
            Text = item.Year,
            FontSize = 11,
            Opacity = 0.65
        };

        var root = new StackPanel
        {
            Width = width,
            Spacing = 6,
            Children = { roundedImg, titleBlock, subBlock }
        };

        var btn = new Button
        {
            Content = root,
            Padding = new Thickness(4),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
        };
        btn.Classes.Add("accent-card");
        btn.Click += (_, _) => onClick(item);
        return btn;
    }

    public static Border Badge(string text, string bgHex, string fgHex = "#FFFFFF") => new()
    {
        Background = new SolidColorBrush(Color.Parse(bgHex)),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(7, 3),
        Child = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.Parse(fgHex))
        }
    };

    public static Border SurfaceCard(Control child, double cornerRadius = 12, double padding = 16) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(38, 120, 128, 148)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(cornerRadius),
        Padding = new Thickness(padding),
        Child = child
    };

    public static Control SettingRow(string title, string? subtitle, Control rightControl)
    {
        var left = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 16, 0),
            Children = { new TextBlock { Text = title, FontWeight = FontWeight.Medium, FontSize = 14 } }
        };
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            left.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 12,
                Opacity = 0.68,
                TextWrapping = TextWrapping.Wrap
            });
        }

        rightControl.VerticalAlignment = VerticalAlignment.Center;
        rightControl.HorizontalAlignment = HorizontalAlignment.Right;

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 6)
        };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(rightControl, 1);
        grid.Children.Add(left);
        grid.Children.Add(rightControl);
        return grid;
    }

    public static Border Divider() => new()
    {
        Height = 1,
        Margin = new Thickness(0, 4),
        Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255))
    };

    public static Control BuildCarousel(
        string title,
        IReadOnlyList<MediaItem> items,
        AppSettings settings,
        AsyncImageService images,
        Action<MediaItem> onClick,
        Action? onMoreClick = null)
    {
        var rowPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Margin = new Thickness(0, 2, 0, 18) // Reserve clearance so scrollbar never cuts card year text
        };
        foreach (var item in items)
        {
            rowPanel.Children.Add(CreateMediaCard(item, settings, images, onClick));
        }

        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = rowPanel
        };

        var prevBtn = new Button { Content = "‹", Width = 30, Height = 28, Padding = new Thickness(0), CornerRadius = new CornerRadius(6) };
        var nextBtn = new Button { Content = "›", Width = 30, Height = 28, Padding = new Thickness(0), CornerRadius = new CornerRadius(6) };
        prevBtn.Click += (_, _) => SmoothScrollHorizontal(scroller, Math.Max(0, scroller.Offset.X - 560));
        nextBtn.Click += (_, _) => SmoothScrollHorizontal(scroller, scroller.Offset.X + 560);

        var rightActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { prevBtn, nextBtn }
        };
        if (onMoreClick is not null)
        {
            var moreBtn = new Button { Content = Prism.Core.I18n.L10n.T("Ещё →", "Ще →", "More →"), Padding = new Thickness(12, 4) };
            moreBtn.Click += (_, _) => onMoreClick();
            rightActions.Children.Add(moreBtn);
        }

        var header = new DockPanel { LastChildFill = false };
        var titleTxt = new TextBlock
        {
            Text = title,
            FontSize = 19,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(titleTxt, Dock.Left);
        DockPanel.SetDock(rightActions, Dock.Right);
        header.Children.Add(titleTxt);
        header.Children.Add(rightActions);

        return new StackPanel
        {
            Spacing = 10,
            Children = { header, scroller }
        };
    }

    public static async Task<string?> ShowInputDialogAsync(TopLevel? owner, string title, string placeholder, string initial = "")
    {
        var box = new TextBox { Watermark = placeholder, Text = initial, Width = 420 };
        var dialog = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = "OK",
            CloseButtonText = Prism.Core.I18n.L10n.Current.Cancel,
            DefaultButton = ContentDialogButton.Primary
        };
        var res = await dialog.ShowAsync(owner);
        return res == ContentDialogResult.Primary ? box.Text?.Trim() : null;
    }

    public static async Task ShowMessageAsync(TopLevel? owner, string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            CloseButtonText = "OK"
        };
        await dialog.ShowAsync(owner);
    }

    private static void SmoothScrollHorizontal(ScrollViewer scroller, double targetX)
    {
        var startX = scroller.Offset.X;
        var delta = targetX - startX;
        if (Math.Abs(delta) < 1) return;

        var sw = Stopwatch.StartNew();
        const double durationMs = 240.0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            var t = Math.Clamp(sw.Elapsed.TotalMilliseconds / durationMs, 0.0, 1.0);
            var eased = 1.0 - Math.Pow(1.0 - t, 3); // CubicEaseOut
            scroller.Offset = new Vector(startX + delta * eased, scroller.Offset.Y);
            if (t >= 1.0) timer.Stop();
        };
        timer.Start();
    }

    public static async Task LaunchTorrentPreloadAsync(
        TopLevel? owner,
        PrismContainer container,
        TorrServerTorrent torr,
        int fileIndex,
        int cardId,
        MediaType mediaType,
        string? posterPath,
        Action<string, string, PlaybackQueueContext> onPlay,
        string? mediaTitle = null,
        string? year = null,
        double voteAverage = 0,
        string? pgRating = null,
        int runtimeMinutes = 0,
        string? externalRatingSummary = null)
    {
        var file = torr.Files[fileIndex];
        var queueItems = torr.Files.Select(f => new PlaybackEpisodeItem(
            Title: f.DisplayTitle,
            StreamUrl: container.TorrServer.BuildStreamUrl(torr.Hash, f),
            Season: f.Season ?? 0,
            Episode: f.Episode ?? 0,
            FileIndex: f.Id)).ToList();

        var queueCtx = new PlaybackQueueContext(
            torr.Hash,
            queueItems,
            fileIndex,
            cardId,
            mediaType,
            posterPath,
            mediaTitle,
            year,
            voteAverage,
            pgRating,
            runtimeMinutes,
            externalRatingSummary);
        var streamUrl = queueItems[fileIndex].StreamUrl;

        _ = container.TorrServer.MarkViewedAsync(torr.Hash, file.Id);

        if (!container.SettingsRepo.CurrentSettings.TorrserverPreload)
        {
            onPlay(streamUrl, file.DisplayTitle, queueCtx);
            return;
        }

        var str = Prism.Core.I18n.L10n.Current;
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        using var cts = new CancellationTokenSource();
        var titleTxt = new TextBlock { Text = file.DisplayTitle, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, IsIndeterminate = true, Height = 6 };
        var statsTxt = new TextBlock { Text = Prism.Core.I18n.L10n.T("Подготовка буфера TorrServer...", "Підготовка буфера TorrServer...", "Preparing TorrServer buffer..."), Opacity = 0.85, FontSize = 12 };

        var panel = new StackPanel
        {
            Spacing = 10,
            Width = 420,
            Children = { titleTxt, bar, statsTxt }
        };

        var dialog = new ContentDialog
        {
            Title = str.TorrentPreloadTitle,
            Content = panel,
            PrimaryButtonText = str.TorrentLaunchNow,
            CloseButtonText = str.Cancel,
            DefaultButton = ContentDialogButton.Primary
        };

        var launched = false;
        void DoLaunch()
        {
            if (launched) return;
            launched = true;
            cts.Cancel();
            dialog.Hide();
            onPlay(streamUrl, file.DisplayTitle, queueCtx);
        }

        dialog.PrimaryButtonClick += (_, _) => DoLaunch();
        dialog.Closing += (_, _) => cts.Cancel();

        var startTick = Environment.TickCount64;
        _ = Task.Run(async () =>
        {
            var preloadTask = container.TorrServer.PreloadAsync(torr.Hash, file.Id, cts.Token);
            while (!cts.IsCancellationRequested && !preloadTask.IsCompleted)
            {
                var st = await container.TorrServer.GetLiveStatsAsync(torr.Hash, cts.Token);
                var elapsed = (int)((Environment.TickCount64 - startTick) / 1000L);
                if (st is not null)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (st.PreloadSize > 0)
                        {
                            bar.IsIndeterminate = false;
                            bar.Value = st.PreloadPercent;
                            statsTxt.Text = $"{st.PreloadPercent}% • {TorrentTitleParser.FormatBytes(st.PreloadedBytes)} / {TorrentTitleParser.FormatBytes(st.PreloadSize)} • ↓ {TorrentTitleParser.FormatBytes(st.DownloadSpeedBytesPerSec)}/{unitSec} • {str.TorrentPeers} {st.ActivePeers}/{st.TotalPeers} • {str.TorrentSeeds} {st.ConnectedSeeders} ({elapsed}{unitSec})";
                        }
                        else
                        {
                            statsTxt.Text = $"{st.StatString} • ↓ {TorrentTitleParser.FormatBytes(st.DownloadSpeedBytesPerSec)}/{unitSec} • {str.TorrentPeers} {st.ActivePeers}/{st.TotalPeers} ({elapsed}{unitSec})";
                        }
                    });
                    if (st.PreloadSize > 0 && st.PreloadedBytes >= st.PreloadSize) break;
                }
                await Task.Delay(350, cts.Token);
            }
            if (!cts.IsCancellationRequested)
            {
                Dispatcher.UIThread.Post(DoLaunch);
            }
        }, cts.Token);

        await dialog.ShowAsync(owner);
    }

    public static async Task ShowDownloadSourcePickerAsync(
        TopLevel? owner,
        PrismContainer container,
        PluginBridgeDesktop pluginBridge,
        MediaItem item,
        IReadOnlyList<PluginActionItem> pluginActions,
        int? targetSeason = null,
        int? targetEpisode = null,
        PluginPlayRequest? preCapturedPluginPlay = null,
        Action<PluginActionItem>? onRequestPluginPick = null,
        Action? onQueued = null)
    {
        var str = Prism.Core.I18n.L10n.Current;
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        var allQuality = Prism.Core.I18n.L10n.T("Все", "Усі", "All");
        var queryBox = new TextBox { Text = string.IsNullOrWhiteSpace(item.Title) ? item.OriginalTitle : item.Title, Watermark = Prism.Core.I18n.L10n.T("Поиск торрентов...", "Пошук торентів...", "Search torrents...") };
        var searchBtn = new Button { Content = Prism.Core.I18n.L10n.T("Найти", "Знайти", "Search") };
        var resultsPanel = new StackPanel { Spacing = 6 };
        var myTorrPanel = new StackPanel { Spacing = 6 };
        var filesPanel = new StackPanel { Spacing = 6 };
        var statusTxt = new TextBlock { Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
        var qualityBox = new ComboBox
        {
            ItemsSource = new[] { allQuality, "4K", "1080p", "720p" },
            SelectedIndex = 0,
            Width = 100
        };

        TorrServerTorrent? activeTorr = null;
        var selectedFileIds = new HashSet<int>();
        List<TorrentResult> cachedResults = new();

        var tabControl = new TabControl();
        var contentHost = new StackPanel { Spacing = 10, Width = 580, MaxHeight = 520 };
        var queueSelectedBtn = new Button { Content = Prism.Core.I18n.L10n.T("Скачать выбранные", "Завантажити обрані", "Download selected"), Classes = { "accent" }, IsVisible = false };

        var seasonSuffix = targetSeason is > 0 ? Prism.Core.I18n.L10n.T($" (Сезон {targetSeason})", $" (Сезон {targetSeason})", $" (Season {targetSeason})") : "";
        var dialog = new ContentDialog
        {
            Title = $"{str.DownloadSourceTitle} • {item.Title}{seasonSuffix}",
            Content = contentHost,
            CloseButtonText = str.Close
        };

        void ShowFilesList(TorrServerTorrent torr)
        {
            activeTorr = torr;
            selectedFileIds.Clear();
            foreach (var f in torr.Files)
            {
                if (targetSeason is > 0 && targetEpisode is > 0 && f.Season == targetSeason && f.Episode == targetEpisode)
                    selectedFileIds.Add(f.Id);
                else if (targetSeason is > 0 && targetEpisode is null && f.Season == targetSeason)
                    selectedFileIds.Add(f.Id);
            }
            if (selectedFileIds.Count == 0 && torr.Files.Count == 1)
                selectedFileIds.Add(torr.Files[0].Id);

            filesPanel.Children.Clear();
            var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var backBtn = new Button { Content = $"← {str.Back}" };
            backBtn.Click += (_, _) =>
            {
                activeTorr = null;
                filesPanel.IsVisible = false;
                tabControl.IsVisible = true;
                queueSelectedBtn.IsVisible = false;
            };
            var allBtn = new Button { Content = Prism.Core.I18n.L10n.T($"Выбрать все ({torr.Files.Count})", $"Вибрати всі ({torr.Files.Count})", $"Select all ({torr.Files.Count})") };
            var noneBtn = new Button { Content = Prism.Core.I18n.L10n.T("Сброс", "Скинути", "Clear") };
            topRow.Children.Add(backBtn);
            topRow.Children.Add(allBtn);
            topRow.Children.Add(noneBtn);
            filesPanel.Children.Add(topRow);
            filesPanel.Children.Add(new TextBlock { Text = torr.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });

            var listScroll = new ScrollViewer { MaxHeight = 310 };
            var cbList = new StackPanel { Spacing = 4 };
            var checkboxes = new List<(CheckBox Cb, int Id)>();
            foreach (var f in torr.Files)
            {
                var se = f.Season is not null && f.Episode is not null ? $"S{f.Season}E{f.Episode} • " : "";
                var cb = new CheckBox
                {
                    Content = $"{f.DisplayTitle}  [{se}{TorrentTitleParser.FormatBytes(f.LengthBytes)}]",
                    IsChecked = selectedFileIds.Contains(f.Id)
                };
                var fid = f.Id;
                cb.IsCheckedChanged += (_, _) =>
                {
                    if (cb.IsChecked == true) selectedFileIds.Add(fid); else selectedFileIds.Remove(fid);
                    queueSelectedBtn.Content = Prism.Core.I18n.L10n.T($"Скачать выбранные ({selectedFileIds.Count})", $"Завантажити обрані ({selectedFileIds.Count})", $"Download selected ({selectedFileIds.Count})");
                    queueSelectedBtn.IsEnabled = selectedFileIds.Count > 0;
                };
                checkboxes.Add((cb, f.Id));
                cbList.Children.Add(cb);
            }
            allBtn.Click += (_, _) => { foreach (var (cb, _) in checkboxes) cb.IsChecked = true; };
            noneBtn.Click += (_, _) => { foreach (var (cb, _) in checkboxes) cb.IsChecked = false; };
            listScroll.Content = cbList;
            filesPanel.Children.Add(listScroll);

            queueSelectedBtn.Content = Prism.Core.I18n.L10n.T($"Скачать выбранные ({selectedFileIds.Count})", $"Завантажити обрані ({selectedFileIds.Count})", $"Download selected ({selectedFileIds.Count})");
            queueSelectedBtn.IsEnabled = selectedFileIds.Count > 0;
            queueSelectedBtn.IsVisible = true;
            tabControl.IsVisible = false;
            filesPanel.IsVisible = true;
        }

        async void OpenTorrentFiles(TorrentResult t)
        {
            var settings = container.SettingsRepo.CurrentSettings;
            if (settings.UseEmbeddedTorrServer && !container.TorrServerProcess.IsRunning)
            {
                statusTxt.Text = Prism.Core.I18n.L10n.T("Запуск встроенного TorrServer...", "Запуск вбудованого TorrServer...", "Starting embedded TorrServer...");
                var startRes = await container.TorrServerProcess.InstallAndStartAsync();
                if (!startRes.Ok)
                {
                    statusTxt.Text = $"TorrServer: {startRes.Message}";
                    return;
                }
            }
            statusTxt.Text = Prism.Core.I18n.L10n.T($"Получаем файлы торрента: {t.Title}...", $"Отримуємо файли торента: {t.Title}...", $"Fetching torrent files: {t.Title}...");
            var (torr, err) = await container.TorrServer.AddAndWaitForFilesAsync(
                t.Title,
                string.IsNullOrWhiteSpace(t.MagnetUri) ? t.Link : t.MagnetUri,
                TmdbApi.ImageUrl(item.PosterPath, "w300", settings),
                item,
                st => Dispatcher.UIThread.Post(() =>
                    statusTxt.Text = $"{st.StatString} • ↓ {TorrentTitleParser.FormatBytes(st.DownloadSpeedBytesPerSec)}/{unitSec} • {str.TorrentPeers} {st.ActivePeers}/{st.TotalPeers}"));

            if (torr is null)
            {
                statusTxt.Text = err ?? Prism.Core.I18n.L10n.T("Не удалось получить файлы", "Не вдалося отримати файли", "Failed to fetch files");
                return;
            }
            statusTxt.Text = "";
            ShowFilesList(torr);
        }

        void RenderTorrentResults()
        {
            resultsPanel.Children.Clear();
            var qf = qualityBox.SelectedItem as string;
            var filtered = qf is null || qf == allQuality
                ? cachedResults
                : cachedResults.Where(x => x.Parsed.Quality.Equals(qf, StringComparison.OrdinalIgnoreCase)).ToList();

            if (filtered.Count == 0)
            {
                resultsPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Ничего не найдено", "Нічого не знайдено", "Nothing found"), Opacity = 0.7 });
                return;
            }
            foreach (var t in filtered.Take(40))
            {
                var info = $"{t.SizeFormatted} • ▲{t.Seeders} • {t.Parsed.Quality.ToUpperInvariant()} • {string.Join(", ", t.Parsed.Voices.Take(2))} • {t.Tracker}";
                var b = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(10, 8),
                    Content = new StackPanel
                    {
                        Spacing = 2,
                        Children =
                        {
                            new TextBlock { Text = t.Title, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Medium },
                            new TextBlock { Text = info, FontSize = 11, Opacity = 0.75 }
                        }
                    }
                };
                b.Click += (_, _) => OpenTorrentFiles(t);
                resultsPanel.Children.Add(b);
            }
        }

        async void DoSearch()
        {
            statusTxt.Text = Prism.Core.I18n.L10n.T("Поиск на трекерах...", "Пошук на трекерах...", "Searching trackers...");
            var outcome = await container.TorrentParser.SearchAsync(queryBox.Text ?? item.Title, item);
            switch (outcome)
            {
                case TorrentParserClient.SearchOutcome.Success ok:
                    cachedResults = ok.Results.OrderByDescending(x => x.Seeders).ToList();
                    statusTxt.Text = "";
                    RenderTorrentResults();
                    break;
                case TorrentParserClient.SearchOutcome.Error err:
                    statusTxt.Text = err.Message;
                    cachedResults.Clear();
                    RenderTorrentResults();
                    break;
            }
        }

        searchBtn.Click += (_, _) => DoSearch();
        qualityBox.SelectionChanged += (_, _) => RenderTorrentResults();

        queueSelectedBtn.Click += async (_, _) =>
        {
            if (activeTorr is null) return;
            var picked = activeTorr.Files.Where(f => selectedFileIds.Contains(f.Id)).ToList();
            if (picked.Count == 0) return;
            var reqs = picked.Select(f => new DownloadRequest(
                Url: container.TorrServer.BuildStreamUrl(activeTorr.Hash, f),
                Title: f.DisplayTitle,
                SourceType: "TORRENT",
                CardId: item.Id,
                MediaType: item.MediaType,
                Season: f.Season ?? (targetSeason ?? 0),
                Episode: f.Episode ?? (targetEpisode ?? 0),
                PosterPath: item.PosterPath,
                TorrHash: activeTorr.Hash,
                TorrFileId: f.Id)).ToList();
            await container.DownloadManager.EnqueueBatchAsync(reqs);
            dialog.Hide();
            onQueued?.Invoke();
        };

        var searchRow = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(qualityBox, Dock.Right);
        DockPanel.SetDock(searchBtn, Dock.Right);
        searchRow.Children.Add(qualityBox);
        searchRow.Children.Add(searchBtn);
        searchRow.Children.Add(queryBox);

        var torrentTabContent = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                searchRow,
                new ScrollViewer { MaxHeight = 320, Content = resultsPanel }
            }
        };

        var myTorrTabContent = new ScrollViewer { MaxHeight = 350, Content = myTorrPanel };
        var pluginsPanel = new StackPanel { Spacing = 8 };
        if (pluginActions.Count == 0)
        {
            pluginsPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Нет онлайн-источников от плагинов для этой карточки.", "Немає онлайн-джерел від плагінів для цієї картки.", "No plugin online sources for this title."), Opacity = 0.75 });
        }
        else
        {
            pluginsPanel.Children.Add(new TextBlock
            {
                Text = Prism.Core.I18n.L10n.T("Выберите плагин — затем выберите озвучку/серию; поток попадёт в очередь загрузки:", "Оберіть плагін — потім оберіть озвучення/серію; потік потрапить до черги завантаження:", "Choose a plugin — then select a voiceover/episode to add to downloads:"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Opacity = 0.8
            });
            foreach (var act in pluginActions)
            {
                var pBtn = new Button { Content = act.Title, HorizontalAlignment = HorizontalAlignment.Stretch };
                pBtn.Click += (_, _) =>
                {
                    dialog.Hide();
                    onRequestPluginPick?.Invoke(act);
                };
                pluginsPanel.Children.Add(pBtn);
            }
        }

        tabControl.Items.Add(new TabItem { Header = str.WatchTorrents, Content = torrentTabContent });
        tabControl.Items.Add(new TabItem { Header = "TorrServer", Content = myTorrTabContent });
        tabControl.Items.Add(new TabItem { Header = Prism.Core.I18n.L10n.T("Плагины", "Плагіни", "Plugins"), Content = pluginsPanel });
        tabControl.SelectionChanged += async (_, _) =>
        {
            if (tabControl.SelectedIndex == 1)
            {
                myTorrPanel.Children.Clear();
                var list = await container.TorrServer.ListTorrentsAsync();
                if (list.Count == 0)
                    myTorrPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Список торрентов пуст", "Список торентів порожній", "Torrent list is empty"), Opacity = 0.7 });
                foreach (var torr in list)
                {
                    var b = new Button
                    {
                        Content = $"{torr.Title} ({TorrentTitleParser.FormatBytes(torr.TorrentSize)})",
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Left
                    };
                    b.Click += async (_, _) =>
                    {
                        var (det, _) = await container.TorrServer.WaitForFilesAsync(torr.Hash, 3);
                        ShowFilesList(det ?? torr);
                    };
                    myTorrPanel.Children.Add(b);
                }
            }
        };

        filesPanel.IsVisible = false;
        contentHost.Children.Add(statusTxt);
        contentHost.Children.Add(tabControl);
        contentHost.Children.Add(filesPanel);
        contentHost.Children.Add(queueSelectedBtn);

        if (preCapturedPluginPlay is not null)
        {
            tabControl.IsVisible = false;
            filesPanel.IsVisible = true;
            var epItems = preCapturedPluginPlay.Playlist.Count > 0
                ? preCapturedPluginPlay.Playlist
                : new[] { new PlaybackEpisodeItem(preCapturedPluginPlay.Title, preCapturedPluginPlay.Url, targetSeason ?? 0, targetEpisode ?? 0) };
            var pluginChecks = new List<(CheckBox Cb, PlaybackEpisodeItem Ep)>();
            filesPanel.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Выберите поток(и) плагина для скачивания:", "Оберіть потік(и) плагіна для завантаження:", "Select plugin stream(s) to download:"), FontWeight = FontWeight.SemiBold });
            var sv = new ScrollViewer { MaxHeight = 300 };
            var plStack = new StackPanel { Spacing = 4 };
            foreach (var ep in epItems)
            {
                var cb = new CheckBox { Content = ep.Title, IsChecked = epItems.Count == 1 || (targetSeason == ep.Season && targetEpisode == ep.Episode) };
                pluginChecks.Add((cb, ep));
                plStack.Children.Add(cb);
            }
            sv.Content = plStack;
            filesPanel.Children.Add(sv);
            var dlPluginBtn = new Button { Content = Prism.Core.I18n.L10n.T("Добавить в менеджер загрузок", "Додати до менеджера завантажень", "Add to Download Manager"), Classes = { "accent" } };
            dlPluginBtn.Click += async (_, _) =>
            {
                var reqs = pluginChecks.Where(x => x.Cb.IsChecked == true).Select(x => new DownloadRequest(
                    Url: x.Ep.StreamUrl,
                    Title: string.IsNullOrWhiteSpace(x.Ep.Title) ? item.Title : $"{item.Title} - {x.Ep.Title}",
                    SourceType: "ONLINE",
                    CardId: item.Id,
                    MediaType: item.MediaType,
                    Season: x.Ep.Season,
                    Episode: x.Ep.Episode,
                    PosterPath: item.PosterPath)).ToList();
                if (reqs.Count > 0) await container.DownloadManager.EnqueueBatchAsync(reqs);
                dialog.Hide();
                onQueued?.Invoke();
            };
            filesPanel.Children.Add(dlPluginBtn);
        }
        else
        {
            DoSearch();
        }

        await dialog.ShowAsync(owner);
    }

    public static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch { /* ignore */ }
    }
}
