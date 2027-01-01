using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;

namespace Prism.Desktop.Views;

public sealed class DetailView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly PluginBridgeDesktop _plugins;
    private readonly MediaType _mediaType;
    private readonly int _cardId;
    private readonly Action _onBack;
    private readonly Action<MediaItem> _onOpenDetail;
    private readonly Action<MediaItem> _onOpenTorrents;
    private readonly Action<string, string, PlaybackQueueContext> _onPlay;
    private readonly Action _onOpenDownloads;

    private readonly StackPanel _body = new() { Spacing = 18, Margin = new Thickness(24, 16, 24, 36) };
    private readonly ProgressBar _loading = new() { IsIndeterminate = true, Height = 4 };
    private MediaDetail? _detail;
    private int _selectedSeason = 1;

    private readonly Action _pluginChangedHandler;
    private readonly Action _downloadsChangedHandler;
    private ExternalRatings? _cachedRatings;
    private IReadOnlyList<ReactionItem>? _cachedReactions;
    private IReadOnlyList<CommentItem>? _cachedComments;

    public DetailView(
        PrismContainer container,
        AsyncImageService images,
        PluginBridgeDesktop plugins,
        MediaType mediaType,
        int cardId,
        Action onBack,
        Action<MediaItem> onOpenDetail,
        Action<MediaItem> onOpenTorrents,
        Action<string, string, PlaybackQueueContext> onPlay,
        Action onOpenDownloads)
    {
        _container = container;
        _images = images;
        _plugins = plugins;
        _mediaType = mediaType;
        _cardId = cardId;
        _onBack = onBack;
        _onOpenDetail = onOpenDetail;
        _onOpenTorrents = onOpenTorrents;
        _onPlay = onPlay;
        _onOpenDownloads = onOpenDownloads;

        var backBtn = new Button { Content = "← Назад", Margin = new Thickness(24, 14, 0, 0) };
        backBtn.Click += (_, _) => _onBack();

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 8,
                Children = { backBtn, _loading, _body }
            }
        };

        _pluginChangedHandler = () => { if (_detail is not null) Dispatcher.UIThread.Post(() => _ = RenderAsync()); };
        _downloadsChangedHandler = () => { if (_detail is not null) Dispatcher.UIThread.Post(() => _ = RenderAsync()); };
        _plugins.StateChanged += _pluginChangedHandler;
        _container.DownloadManager.DownloadsChanged += _downloadsChangedHandler;
        DetachedFromVisualTree += (_, _) =>
        {
            _plugins.StateChanged -= _pluginChangedHandler;
            _container.DownloadManager.DownloadsChanged -= _downloadsChangedHandler;
        };
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _loading.IsVisible = true;
        _detail = await _container.Tmdb.LoadMediaDetailAsync(_cardId, _mediaType);
        if (_detail is not null)
        {
            _plugins.DispatchCardOpened(_detail.Item);
            if (_detail.Seasons.Count > 0) _selectedSeason = _detail.Seasons[0].SeasonNumber;

            var d = _detail;
            var tRatings = _container.Ratings.FetchRatingsAsync(d.Item.Id, d.Item.MediaType, d.Item.ImdbId, d.Item.ImdbRating, d.Item.KpRating);
            var tReact = _container.Cub.LoadReactionsAsync(d.Item.MediaType, d.Item.Id);
            var tComm = _container.Cub.LoadCommentsAsync(d.Item.MediaType, d.Item.Id);
            await Task.WhenAll(tRatings, tReact, tComm);
            _cachedRatings = tRatings.Result;
            _cachedReactions = tReact.Result;
            _cachedComments = tComm.Result;

            await RenderAsync();
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                _body.Children.Clear();
                _body.Children.Add(new TextBlock { Text = "Не удалось загрузить информацию о карточке." });
            });
        }
        Dispatcher.UIThread.Post(() => _loading.IsVisible = false);
    }

    private async Task RenderAsync(bool forceRefreshCub = false)
    {
        var d = _detail;
        if (d is null) return;
        var s = _container.SettingsRepo.CurrentSettings;
        var cardKey = $"{d.Item.MediaType.ApiValue()}_{d.Item.Id}";
        var pluginActions = _plugins.CardActionsByKey.TryGetValue(cardKey, out var acts) ? acts : Array.Empty<PluginActionItem>();

        var tDl = _container.DownloadManager.GetDownloadsAsync(d.Item.Id);
        var tBm = _container.Database.GetCardBookmarkTypesAsync(d.Item.Id);
        var tTl = _container.Database.GetTimelinesForCardAsync(d.Item.Id);
        var tEp = d.Item.MediaType == MediaType.Tv && d.Seasons.Count > 0
            ? _container.Tmdb.LoadSeasonEpisodesAsync(d.Item.Id, _selectedSeason)
            : Task.FromResult<IReadOnlyList<EpisodeInfo>>(Array.Empty<EpisodeInfo>());

        await Task.WhenAll(tDl, tBm, tTl, tEp);
        var cardDownloads = tDl.Result;
        var activeBookmarks = tBm.Result;
        var timelines = tTl.Result;
        var episodes = tEp.Result;

        if (forceRefreshCub || _cachedReactions is null)
        {
            _cachedReactions = await _container.Cub.LoadReactionsAsync(d.Item.MediaType, d.Item.Id);
        }
        var ratings = _cachedRatings ?? new ExternalRatings(null, null);
        var reactions = _cachedReactions ?? Array.Empty<ReactionItem>();
        var comments = _cachedComments ?? Array.Empty<CommentItem>();

        Dispatcher.UIThread.Post(() =>
        {
            _body.Children.Clear();

            // Header section: Poster + Info + Actions
            var poster = new Image { Width = 210, Height = 315, Stretch = Stretch.UniformToFill };
            _images.Bind(poster, TmdbApi.ImageUrl(d.Item.PosterPath, "w500", s), 420);
            var posterFrame = new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = poster };

            var ratingsLine = new List<string>();
            if (d.Item.VoteAverage > 0.1) ratingsLine.Add($"TMDB {d.Item.VoteAverage:0.0}");
            if (!string.IsNullOrWhiteSpace(ratings.ImdbRating)) ratingsLine.Add($"IMDb {ratings.ImdbRating}");
            if (!string.IsNullOrWhiteSpace(ratings.KpRating)) ratingsLine.Add($"КП {ratings.KpRating}");
            if (!string.IsNullOrWhiteSpace(d.PgRating)) ratingsLine.Add(d.PgRating);
            if (d.RuntimeMinutes > 0) ratingsLine.Add($"{d.RuntimeMinutes} мин");

            var torrBtn = new Button { Content = "Торренты", Classes = { "accent" } };
            torrBtn.Click += (_, _) =>
            {
                _ = _container.Repository.AddToHistoryAsync(d.Item);
                _onOpenTorrents(d.Item);
            };

            var dlBtn = new Button { Content = "Скачать" };
            dlBtn.Click += async (_, _) => await OpenSourcePickerAsync(pluginActions, d.Item.MediaType == MediaType.Tv ? _selectedSeason : null, null);

            var bmBtn = new Button { Content = activeBookmarks.Any(b => b != BookmarkTypes.History) ? "В закладках ✓" : "Закладки" };
            bmBtn.Click += async (_, _) =>
            {
                await _container.Repository.ToggleBookmarkAsync(d.Item, BookmarkTypes.Favorite);
                await RenderAsync();
            };

            var actionsRow = new WrapPanel { Orientation = Orientation.Horizontal };
            torrBtn.Margin = new Thickness(0, 0, 8, 8);
            dlBtn.Margin = new Thickness(0, 0, 8, 8);
            bmBtn.Margin = new Thickness(0, 0, 8, 8);
            actionsRow.Children.Add(torrBtn);
            actionsRow.Children.Add(dlBtn);
            actionsRow.Children.Add(bmBtn);

            if (d.Trailers.Count > 0)
            {
                var trBtn = new Button { Content = $"Трейлер ({d.Trailers[0].Name})", Margin = new Thickness(0, 0, 8, 8) };
                trBtn.Click += (_, _) =>
                {
                    var yt = $"https://www.youtube.com/watch?v={d.Trailers[0].Key}";
                    try { Process.Start(new ProcessStartInfo(yt) { UseShellExecute = true }); } catch { }
                };
                actionsRow.Children.Add(trBtn);
            }

            foreach (var act in pluginActions)
            {
                var pBtn = new Button { Content = $"🔌 {act.Title}", Margin = new Thickness(0, 0, 8, 8) };
                var aid = act.Id;
                pBtn.Click += (_, _) => _plugins.TriggerAction(aid);
                actionsRow.Children.Add(pBtn);
            }

            var rightCol = new StackPanel
            {
                Spacing = 10,
                Margin = new Thickness(24, 0, 0, 0),
                Children =
                {
                    new TextBlock { Text = d.Item.Title, FontSize = 30, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = string.IsNullOrWhiteSpace(d.Tagline) ? d.Item.OriginalTitle : $"{d.Item.OriginalTitle} • {d.Tagline}", Opacity = 0.72, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = string.Join("  •  ", ratingsLine), FontWeight = FontWeight.SemiBold, Opacity = 0.9 },
                    new TextBlock { Text = string.Join(" • ", d.Genres), Opacity = 0.8 },
                    new TextBlock { Text = d.Item.Overview, TextWrapping = TextWrapping.Wrap, MaxWidth = 760, Opacity = 0.9 },
                    actionsRow
                }
            };

            // Offline banner if movie completed or active download exists
            var movieDone = cardDownloads.FirstOrDefault(x => x.Status == DownloadStatus.Completed && d.Item.MediaType == MediaType.Movie);
            var activeDl = cardDownloads.FirstOrDefault(x => x.Status is DownloadStatus.Downloading or DownloadStatus.Queued);
            if (movieDone is not null)
            {
                var playOfflineBtn = new Button
                {
                    Content = "▶ Смотреть офлайн (скачано)",
                    Classes = { "accent" }
                };
                playOfflineBtn.Click += (_, _) => _onPlay(
                    movieDone.FilePath,
                    movieDone.Title,
                    new PlaybackQueueContext("", new[] { new PlaybackEpisodeItem(movieDone.Title, movieDone.FilePath) }, 0, d.Item.Id, d.Item.MediaType, d.Item.PosterPath));
                rightCol.Children.Add(playOfflineBtn);
            }
            else if (activeDl is not null)
            {
                var dlBannerBtn = new Button { Content = $"⬇ Загрузка в менеджере ({activeDl.Title}) → Открыть" };
                dlBannerBtn.Click += (_, _) => _onOpenDownloads();
                rightCol.Children.Add(dlBannerBtn);
            }

            var headerGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Margin = new Thickness(24)
            };
            Grid.SetColumn(posterFrame, 0);
            Grid.SetColumn(rightCol, 1);
            headerGrid.Children.Add(posterFrame);
            headerGrid.Children.Add(rightCol);

            var bgUrl = TmdbApi.ImageUrl(d.Item.BackdropPath ?? d.Item.PosterPath, "w1280", s);
            var backdropImg = new Image { Stretch = Stretch.UniformToFill, Opacity = 0.45 };
            _images.Bind(backdropImg, bgUrl, 1280);

            var backdropScrim = new Border
            {
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse("#F20E1118"), 0.0),
                        new GradientStop(Color.Parse("#CC0E1118"), 0.55),
                        new GradientStop(Color.Parse("#660E1118"), 1.0)
                    }
                }
            };

            _body.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(14),
                ClipToBounds = true,
                BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.Parse("#0E1118")),
                Child = new Grid { Children = { backdropImg, backdropScrim, headerGrid } }
            });

            // Seasons & Episodes
            if (d.Item.MediaType == MediaType.Tv && d.Seasons.Count > 0)
            {
                var seasonsHeader = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
                seasonsHeader.Children.Add(new TextBlock { Text = "Сезоны и серии", FontSize = 20, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                var dlSeasonBtn = new Button { Content = $"⬇ Скачать сезон {_selectedSeason}" };
                dlSeasonBtn.Click += async (_, _) => await OpenSourcePickerAsync(pluginActions, _selectedSeason, null);
                seasonsHeader.Children.Add(dlSeasonBtn);
                _body.Children.Add(seasonsHeader);

                var seasonPills = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var sn in d.Seasons)
                {
                    var btn = new Button
                    {
                        Content = $"Сезон {sn.SeasonNumber}",
                        Margin = new Thickness(0, 0, 8, 6),
                        Classes = { }
                    };
                    if (sn.SeasonNumber == _selectedSeason) btn.Classes.Add("accent");
                    var num = sn.SeasonNumber;
                    btn.Click += async (_, _) => { _selectedSeason = num; await RenderAsync(); };
                    seasonPills.Children.Add(btn);
                }
                _body.Children.Add(seasonPills);

                foreach (var ep in episodes)
                {
                    var tl = timelines.FirstOrDefault(t => t.Season == ep.SeasonNumber && t.Episode == ep.EpisodeNumber);
                    var watched = tl?.Percent >= 85;
                    var epDl = cardDownloads.FirstOrDefault(x => x.Season == ep.SeasonNumber && x.Episode == ep.EpisodeNumber);

                    var epDlBtn = new Button
                    {
                        Content = epDl?.Status switch
                        {
                            DownloadStatus.Completed => "▶ Офлайн",
                            DownloadStatus.Downloading or DownloadStatus.Queued => "⬇ Загрузка...",
                            _ => "⬇ Скачать"
                        }
                    };
                    epDlBtn.Click += async (_, _) =>
                    {
                        if (epDl?.Status == DownloadStatus.Completed)
                        {
                            _onPlay(epDl.FilePath, epDl.Title, new PlaybackQueueContext("", new[] { new PlaybackEpisodeItem(epDl.Title, epDl.FilePath, ep.SeasonNumber, ep.EpisodeNumber) }, 0, d.Item.Id, MediaType.Tv, d.Item.PosterPath));
                        }
                        else if (epDl?.Status is DownloadStatus.Downloading or DownloadStatus.Queued)
                        {
                            _onOpenDownloads();
                        }
                        else
                        {
                            await OpenSourcePickerAsync(pluginActions, ep.SeasonNumber, ep.EpisodeNumber);
                        }
                    };

                    var watchBtn = new Button { Content = watched ? "✓ Просмотрено" : "Отметить" };
                    watchBtn.Click += async (_, _) =>
                    {
                        await _container.Repository.ToggleEpisodeWatchedAsync(d.Item.Id, ep.SeasonNumber, ep.EpisodeNumber);
                        await RenderAsync();
                    };

                    var epRow = new DockPanel { LastChildFill = true };
                    var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { epDlBtn, watchBtn } };
                    DockPanel.SetDock(rightBtns, Dock.Right);
                    epRow.Children.Add(rightBtns);
                    epRow.Children.Add(new StackPanel
                    {
                        Spacing = 3,
                        Children =
                        {
                            new TextBlock { Text = $"S{ep.SeasonNumber:00}E{ep.EpisodeNumber:00} • {ep.Name}", FontWeight = FontWeight.SemiBold },
                            new TextBlock { Text = $"{ep.AirDate}  {(tl is not null && tl.Percent > 0 ? $"• {tl.Percent}%" : "")}", FontSize = 12, Opacity = 0.7 }
                        }
                    });
                    _body.Children.Add(UiFactory.SurfaceCard(epRow, padding: 10));
                }
            }

            // CUB Reactions & Comments
            if (s.ShowCardReactions)
            {
                var reactBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                foreach (var rType in new[] { ("fire", "🔥 Огонь"), ("nice", "👍 Круто"), ("think", "🤔 Задуматься"), ("bore", "😴 Скучно") })
                {
                    var count = reactions.FirstOrDefault(r => r.Type == rType.Item1)?.Counter ?? 0;
                    var rb = new Button { Content = $"{rType.Item2} ({count})" };
                    var rt = rType.Item1;
                    rb.Click += async (_, _) =>
                    {
                        await _container.Cub.AddReactionAsync(d.Item.MediaType, d.Item.Id, rt);
                        await RenderAsync(forceRefreshCub: true);
                    };
                    reactBar.Children.Add(rb);
                }
                _body.Children.Add(reactBar);

                if (comments.Count > 0)
                {
                    _body.Children.Add(new TextBlock { Text = "Комментарии", FontSize = 18, FontWeight = FontWeight.SemiBold });
                    foreach (var cm in comments.Take(6))
                    {
                        _body.Children.Add(UiFactory.SurfaceCard(new StackPanel
                        {
                            Spacing = 4,
                            Children =
                            {
                                new TextBlock { Text = $"{cm.Author} • {cm.Date}", FontWeight = FontWeight.SemiBold, FontSize = 12 },
                                new TextBlock { Text = cm.Text, TextWrapping = TextWrapping.Wrap }
                            }
                        }, padding: 10));
                    }
                }
            }

            if (d.Recommendations.Count > 0)
                _body.Children.Add(UiFactory.BuildCarousel("Рекомендации", d.Recommendations, s, _images, _onOpenDetail));
            if (d.Similar.Count > 0)
                _body.Children.Add(UiFactory.BuildCarousel("Похожие", d.Similar, s, _images, _onOpenDetail));
        });
    }

    private async Task OpenSourcePickerAsync(IReadOnlyList<PluginActionItem> pluginActions, int? season, int? episode)
    {
        if (_detail is null) return;
        var owner = TopLevel.GetTopLevel(this);
        await UiFactory.ShowDownloadSourcePickerAsync(
            owner,
            _container,
            _plugins,
            _detail.Item,
            pluginActions,
            season,
            episode,
            onRequestPluginPick: act =>
            {
                _plugins.InterceptNextPlayForDownload = req =>
                {
                    Dispatcher.UIThread.Post(async () =>
                    {
                        await UiFactory.ShowDownloadSourcePickerAsync(
                            owner, _container, _plugins, _detail.Item, pluginActions, season, episode,
                            preCapturedPluginPlay: req,
                            onQueued: () => _ = RenderAsync());
                    });
                    return true;
                };
                _plugins.TriggerAction(act.Id);
            },
            onQueued: () => _ = RenderAsync());
    }
}

public sealed class TorrentsView : UserControl
{
    private readonly PrismContainer _container;
    private readonly MediaItem? _movie;
    private readonly Action<string, string, PlaybackQueueContext> _onPlay;

    private readonly TextBox _queryBox = new() { Watermark = "Название фильма / сериала...", Width = 380 };
    private readonly ComboBox _qualityFilter = new() { ItemsSource = new[] { "Все качества", "4K", "1080p", "720p" }, SelectedIndex = 0, Width = 145 };
    private readonly ComboBox _sortBox = new()
    {
        ItemsSource = new[]
        {
            new LabeledOption<TorrentSort>(TorrentSort.Seeders, "По сидам"),
            new LabeledOption<TorrentSort>(TorrentSort.Popular, "По популярности"),
            new LabeledOption<TorrentSort>(TorrentSort.Size, "По размеру"),
            new LabeledOption<TorrentSort>(TorrentSort.Name, "По названию"),
            new LabeledOption<TorrentSort>(TorrentSort.Tracker, "По трекеру")
        },
        SelectedIndex = 0,
        Width = 175
    };
    private readonly StackPanel _listPanel = new() { Spacing = 8 };
    private readonly TextBlock _statusTxt = new() { Opacity = 0.8 };

    private List<TorrentResult> _rawResults = new();

    public TorrentsView(
        PrismContainer container,
        MediaItem? movie,
        string initialQuery,
        Action<string, string, PlaybackQueueContext> onPlay)
    {
        _container = container;
        _movie = movie;
        _onPlay = onPlay;

        _queryBox.Text = initialQuery;
        var searchBtn = new Button { Content = "Найти", Classes = { "accent" } };
        searchBtn.Click += (_, _) => _ = SearchAsync(_queryBox.Text ?? "");
        _queryBox.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) _ = SearchAsync(_queryBox.Text ?? ""); };
        _qualityFilter.SelectionChanged += (_, _) => RenderResults();
        _sortBox.SelectionChanged += (_, _) => RenderResults();

        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { _queryBox, searchBtn, _qualityFilter, _sortBox }
        };

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Поиск торрентов", FontSize = 24, FontWeight = FontWeight.Bold },
                    bar,
                    _statusTxt,
                    _listPanel
                }
            }
        };

        if (!string.IsNullOrWhiteSpace(initialQuery)) _ = SearchAsync(initialQuery);
    }

    private async Task SearchAsync(string query)
    {
        _statusTxt.Text = "Запрашиваем трекеры...";
        _listPanel.Children.Clear();
        var outcome = await _container.TorrentParser.SearchAsync(query, _movie);
        switch (outcome)
        {
            case TorrentParserClient.SearchOutcome.Success ok:
                _rawResults = ok.Results.ToList();
                _statusTxt.Text = $"Найдено раздач: {_rawResults.Count}";
                RenderResults();
                break;
            case TorrentParserClient.SearchOutcome.Error err:
                _statusTxt.Text = err.Message;
                break;
        }
    }

    private void RenderResults()
    {
        _listPanel.Children.Clear();
        var qf = _qualityFilter.SelectedItem as string;
        var filtered = qf is null or "Все качества"
            ? _rawResults
            : _rawResults.Where(r => r.Parsed.Quality.Equals(qf, StringComparison.OrdinalIgnoreCase)).ToList();

        var sort = (_sortBox.SelectedItem as LabeledOption<TorrentSort>)?.Value ?? TorrentSort.Seeders;
        filtered = sort switch
        {
            TorrentSort.Seeders => filtered.OrderByDescending(x => x.Seeders).ToList(),
            TorrentSort.Size => filtered.OrderByDescending(x => x.SizeBytes).ToList(),
            TorrentSort.Name => filtered.OrderBy(x => x.Title).ToList(),
            TorrentSort.Tracker => filtered.OrderBy(x => x.Tracker).ToList(),
            _ => filtered
        };

        foreach (var t in filtered)
        {
            var badges = new List<string> { t.SizeFormatted, $"▲ {t.Seeders}", $"▼ {t.Peers}" };
            if (!string.IsNullOrWhiteSpace(t.Parsed.Quality)) badges.Add(t.Parsed.Quality.ToUpperInvariant());
            if (t.Parsed.Hdr) badges.Add("HDR");
            if (!string.IsNullOrWhiteSpace(t.Parsed.DolbyVision)) badges.Add(t.Parsed.DolbyVision);
            badges.AddRange(t.Parsed.Voices.Take(2));
            if (!string.IsNullOrWhiteSpace(t.Tracker)) badges.Add(t.Tracker);

            var row = new DockPanel { LastChildFill = true };
            var selectBtn = new Button { Content = "Открыть", Classes = { "accent" } };
            DockPanel.SetDock(selectBtn, Dock.Right);
            var torrent = t;
            selectBtn.Click += (_, _) => _ = SelectTorrentAsync(torrent);
            row.Children.Add(selectBtn);
            row.Children.Add(new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = t.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = string.Join("  •  ", badges), FontSize = 12, Opacity = 0.78 }
                }
            });
            _listPanel.Children.Add(UiFactory.SurfaceCard(row, padding: 12));
        }
    }

    private async Task SelectTorrentAsync(TorrentResult torrent)
    {
        var owner = TopLevel.GetTopLevel(this);
        await _container.Database.MarkTorrentViewedAsync(torrent.Hash);
        var s = _container.SettingsRepo.CurrentSettings;

        if (s.UseEmbeddedTorrServer && !_container.TorrServerProcess.IsRunning)
        {
            _statusTxt.Text = "Запуск встроенного TorrServer...";
            var start = await _container.TorrServerProcess.InstallAndStartAsync();
            if (!start.Ok)
            {
                await UiFactory.ShowMessageAsync(owner, "TorrServer", start.Message);
                return;
            }
        }

        _statusTxt.Text = $"Добавляем в TorrServer: {torrent.Title}...";
        var (torr, err) = await _container.TorrServer.AddAndWaitForFilesAsync(
            torrent.Title,
            string.IsNullOrWhiteSpace(torrent.MagnetUri) ? torrent.Link : torrent.MagnetUri,
            TmdbApi.ImageUrl(_movie?.PosterPath, "w300", s),
            _movie,
            st => Dispatcher.UIThread.Post(() =>
                _statusTxt.Text = $"{st.StatString} • ↓ {TorrentTitleParser.FormatBytes(st.DownloadSpeedBytesPerSec)}/с • Пиры {st.ActivePeers}/{st.TotalPeers}"));

        if (torr is null)
        {
            await UiFactory.ShowMessageAsync(owner, "Ошибка TorrServer", err ?? "Нет ответа от TorrServer");
            return;
        }
        _statusTxt.Text = $"Готово: {torr.Files.Count} файлов";

        var filesPanel = new StackPanel { Spacing = 8, Width = 540 };
        var dlAllBtn = new Button { Content = $"⬇ Скачать все ({torr.Files.Count})" };
        filesPanel.Children.Add(dlAllBtn);

        var sv = new ScrollViewer { MaxHeight = 380 };
        var list = new StackPanel { Spacing = 6 };
        var dlg = new FluentAvalonia.UI.Controls.ContentDialog
        {
            Title = torr.Title,
            Content = filesPanel,
            CloseButtonText = "Закрыть"
        };

        dlAllBtn.Click += async (_, _) =>
        {
            var reqs = torr.Files.Select(f => new DownloadRequest(
                _container.TorrServer.BuildStreamUrl(torr.Hash, f),
                f.DisplayTitle,
                SourceType: "TORRENT",
                CardId: _movie?.Id ?? 0,
                MediaType: _movie?.MediaType ?? MediaType.Movie,
                Season: f.Season ?? 0,
                Episode: f.Episode ?? 0,
                PosterPath: _movie?.PosterPath,
                TorrHash: torr.Hash,
                TorrFileId: f.Id)).ToList();
            await _container.DownloadManager.EnqueueBatchAsync(reqs);
            dlg.Hide();
            await UiFactory.ShowMessageAsync(owner, "Загрузки", $"Добавлено файлов: {reqs.Count}");
        };

        for (var i = 0; i < torr.Files.Count; i++)
        {
            var idx = i;
            var file = torr.Files[i];
            var playBtn = new Button { Content = "▶ Смотреть", Classes = { "accent" } };
            playBtn.Click += async (_, _) =>
            {
                dlg.Hide();
                await UiFactory.LaunchTorrentPreloadAsync(owner, _container, torr, idx, _movie?.Id ?? 0, _movie?.MediaType ?? MediaType.Movie, _movie?.PosterPath, _onPlay);
            };
            var extPlayBtn = new Button { Content = "↗" };
            ToolTip.SetTip(extPlayBtn, "Открыть во внешнем плеере");
            extPlayBtn.Click += (_, _) =>
            {
                var url = _container.TorrServer.BuildStreamUrl(torr.Hash, file);
                ExternalPlayerService.Launch(url, file.DisplayTitle, _container.SettingsRepo.CurrentSettings.ExternalPlayerPath);
            };
            var dlBtn = new Button { Content = "⬇" };
            dlBtn.Click += async (_, _) =>
            {
                await _container.DownloadManager.EnqueueAsync(new DownloadRequest(
                    _container.TorrServer.BuildStreamUrl(torr.Hash, file),
                    file.DisplayTitle,
                    SourceType: "TORRENT",
                    CardId: _movie?.Id ?? 0,
                    MediaType: _movie?.MediaType ?? MediaType.Movie,
                    Season: file.Season ?? 0,
                    Episode: file.Episode ?? 0,
                    PosterPath: _movie?.PosterPath,
                    TorrHash: torr.Hash,
                    TorrFileId: file.Id));
            };
            var row = new DockPanel { LastChildFill = true };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { dlBtn, extPlayBtn, playBtn } };
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);
            row.Children.Add(new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = file.DisplayTitle, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Medium },
                    new TextBlock { Text = TorrentTitleParser.FormatBytes(file.LengthBytes), FontSize = 11, Opacity = 0.7 }
                }
            });
            list.Children.Add(UiFactory.SurfaceCard(row, padding: 8));
        }
        sv.Content = list;
        filesPanel.Children.Add(sv);
        await dlg.ShowAsync(owner);
    }
}
