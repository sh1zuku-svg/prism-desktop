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
    private readonly Action<string>? _onSearchPerson;
    private readonly Action<int>? _onOpenPerson;

    private readonly StackPanel _body = new() { Spacing = 18, Margin = new Thickness(0, 0, 0, 36) };
    private readonly ProgressBar _loading = new() { IsIndeterminate = true, Height = 4 };
    private MediaDetail? _detail;
    private int _selectedSeason = 1;

    private readonly Action _pluginChangedHandler;
    private readonly Action _downloadsChangedHandler;
    private ExternalRatings? _cachedRatings;
    private ShikimoriAnimeMatch? _cachedShikimori;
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
        Action onOpenDownloads,
        Action<string>? onSearchPerson = null,
        Action<int>? onOpenPerson = null)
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
        _onSearchPerson = onSearchPerson;
        _onOpenPerson = onOpenPerson;

        var backBtn = new Button
        {
            Content = UiFactory.IconButtonContent(UiFactory.Icons.Back, Prism.Core.I18n.L10n.Current.Back, 14, 6),
            Margin = new Thickness(24, 14, 0, 0),
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.Parse("#B80B0C10")),
            BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            ZIndex = 10
        };
        backBtn.Click += (_, _) => _onBack();

        _loading.VerticalAlignment = VerticalAlignment.Top;
        _loading.ZIndex = 11;

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Grid
            {
                Children = { _body, _loading, backBtn }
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
            var isAnime = d.Item.GenreIds.Contains(16) ||
                          string.Equals(d.Item.OriginalLanguage, "ja", StringComparison.OrdinalIgnoreCase) ||
                          d.Genres.Any(g => g.Contains("Аним", StringComparison.OrdinalIgnoreCase) || g.Contains("Anim", StringComparison.OrdinalIgnoreCase) || g.Contains("Мульт", StringComparison.OrdinalIgnoreCase));
            var tRatings = _container.Ratings.FetchRatingsAsync(d.Item.Id, d.Item.MediaType, d.Item.ImdbId, d.Item.ImdbRating, d.Item.KpRating);
            var tReact = _container.Cub.LoadReactionsAsync(d.Item.MediaType, d.Item.Id);
            var tComm = _container.Cub.LoadCommentsAsync(d.Item.MediaType, d.Item.Id);
            var tShiki = isAnime
                ? _container.TrackerSync.LookupShikimoriAnimeAsync(d.Item.Title, d.Item.OriginalTitle)
                : Task.FromResult<ShikimoriAnimeMatch?>(null);
            await Task.WhenAll(tRatings, tReact, tComm, tShiki);
            _cachedRatings = tRatings.Result;
            _cachedReactions = tReact.Result;
            _cachedComments = tComm.Result;
            _cachedShikimori = tShiki.Result;

            await RenderAsync();
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                _body.Children.Clear();
                _body.Children.Add(new TextBlock
                {
                    Text = Prism.Core.I18n.L10n.T("Не удалось загрузить информацию о карточке.", "Не вдалося завантажити інформацію про картку.", "Failed to load media details."),
                    Margin = new Thickness(24, 64, 24, 0)
                });
            });
        }
        Dispatcher.UIThread.Post(() => _loading.IsVisible = false);
    }

    private static string FormatRuntimeLong(int mins)
    {
        if (mins <= 0) return "";
        var h = mins / 60;
        var m = mins % 60;
        return h > 0
            ? Prism.Core.I18n.L10n.T($"{h} ч {m:00} мин ({mins} мин)", $"{h} год {m:00} хв ({mins} хв)", $"{h}h {m:00}m ({mins} min)")
            : Prism.Core.I18n.L10n.T($"{mins} мин", $"{mins} хв", $"{mins} min");
    }

    private static string FormatMoneyUsd(long amount)
    {
        if (amount <= 0) return "";
        if (amount >= 1_000_000_000) return $"${amount / 1_000_000_000.0:0.##}B";
        if (amount >= 1_000_000) return $"${amount / 1_000_000.0:0.#}M";
        if (amount >= 1_000) return $"${amount / 1_000.0:0.#}K";
        return $"${amount}";
    }

    private static string LocalizeStatus(string? status) => (status ?? "").Trim() switch
    {
        "Released" => Prism.Core.I18n.L10n.T("Вышел", "Вийшов", "Released"),
        "Returning Series" => Prism.Core.I18n.L10n.T("Продолжается", "Триває", "Returning Series"),
        "Ended" => Prism.Core.I18n.L10n.T("Завершён", "Завершено", "Ended"),
        "In Production" => Prism.Core.I18n.L10n.T("В производстве", "У виробництві", "In Production"),
        "Post Production" => Prism.Core.I18n.L10n.T("Постпродакшн", "Постпродакшн", "Post Production"),
        "Planned" => Prism.Core.I18n.L10n.T("Запланирован", "Заплановано", "Planned"),
        "Canceled" => Prism.Core.I18n.L10n.T("Отменён", "Скасовано", "Canceled"),
        var other => other
    };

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

        var extSummaryParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(ratings.ImdbRating)) extSummaryParts.Add($"IMDb {ratings.ImdbRating}");
        if (!string.IsNullOrWhiteSpace(ratings.KpRating)) extSummaryParts.Add($"{Prism.Core.I18n.L10n.T("КП", "КП", "KP")} {ratings.KpRating}");
        var extRatingSummary = extSummaryParts.Count > 0 ? string.Join(" • ", extSummaryParts) : null;

        Dispatcher.UIThread.Post(() =>
        {
            _body.Children.Clear();

            // Header section: Top-aligned Poster beside Title + Seamless Full-Bleed Backdrop
            var poster = new Image
            {
                Width = 188,
                Height = 282,
                Stretch = Stretch.UniformToFill,
                VerticalAlignment = VerticalAlignment.Top
            };
            _images.Bind(poster, TmdbApi.ImageUrl(d.Item.PosterPath, "w500", s), 380);
            var posterFrame = new Border
            {
                Width = 188,
                Height = 282,
                CornerRadius = new CornerRadius(12),
                ClipToBounds = true,
                BorderBrush = new SolidColorBrush(Color.FromArgb(75, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.Parse("#181B24")),
                VerticalAlignment = VerticalAlignment.Top,
                BoxShadow = new BoxShadows(new BoxShadow { Blur = 22, OffsetY = 8, Color = Color.FromArgb(140, 0, 0, 0) }),
                Child = poster
            };

            var badgesWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            void AddBadgePill(string txt, string bgHex, string fgHex = "#FFFFFF")
            {
                var b = UiFactory.Badge(txt, bgHex, fgHex);
                b.Margin = new Thickness(0, 0, 6, 6);
                badgesWrap.Children.Add(b);
            }

            if (d.Item.VoteAverage > 0.1)
            {
                var votes = d.Item.VoteCount > 0 ? $" ({d.Item.VoteCount:N0})" : "";
                AddBadgePill($"★ TMDB {d.Item.VoteAverage:0.0}{votes}", "#D911131A", "#F5B841");
            }
            if (!string.IsNullOrWhiteSpace(ratings.ImdbRating))
                AddBadgePill($"IMDb {ratings.ImdbRating}", "#D926200D", "#FBBF24");
            if (!string.IsNullOrWhiteSpace(ratings.KpRating))
                AddBadgePill($"{Prism.Core.I18n.L10n.T("КП", "КП", "KP")} {ratings.KpRating}", "#D9291910", "#FB923C");
            if (_cachedShikimori is { } shiki && !string.IsNullOrWhiteSpace(shiki.Score))
                AddBadgePill($"Shiki {shiki.Score}", "#D91C2233", "#60A5FA");
            if (!string.IsNullOrWhiteSpace(d.Item.Year))
                AddBadgePill(d.Item.Year, "#28FFFFFF", "#F1F5F9");
            if (!string.IsNullOrWhiteSpace(d.PgRating))
                AddBadgePill(d.PgRating, "#2EFFFFFF", "#FFFFFF");
            if (d.RuntimeMinutes > 0)
                AddBadgePill(FormatRuntimeLong(d.RuntimeMinutes), "#24FFFFFF", "#E2E8F0");
            if (d.Item.MediaType == MediaType.Tv && d.SeasonsCount > 0)
            {
                var tvBadge = d.EpisodesCount > 0
                    ? Prism.Core.I18n.L10n.T($"{d.SeasonsCount} сез. • {d.EpisodesCount} сер.", $"{d.SeasonsCount} сез. • {d.EpisodesCount} сер.", $"{d.SeasonsCount} seasons • {d.EpisodesCount} ep.")
                    : Prism.Core.I18n.L10n.T($"{d.SeasonsCount} сез.", $"{d.SeasonsCount} сез.", $"{d.SeasonsCount} seasons");
                AddBadgePill(tvBadge, "#2E3B82F6", "#BFDBFE");
            }
            var locStatus = LocalizeStatus(d.Status);
            if (!string.IsNullOrWhiteSpace(locStatus))
                AddBadgePill(locStatus, "#2434D399", "#A7F3D0");

            var genresWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var g in d.Genres)
            {
                var chip = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 3),
                    Margin = new Thickness(0, 0, 6, 4),
                    Child = new TextBlock { Text = g, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")) }
                };
                genresWrap.Children.Add(chip);
            }

            var str = Prism.Core.I18n.L10n.Current;
            var torrBtn = new Button
            {
                Content = UiFactory.IconButtonContent(UiFactory.Icons.Play, str.WatchTorrents, 14, 7),
                Classes = { "accent" },
                Padding = new Thickness(16, 8)
            };
            torrBtn.Click += (_, _) =>
            {
                _ = _container.Repository.AddToHistoryAsync(d.Item);
                _onOpenTorrents(d.Item);
            };

            var dlBtn = new Button
            {
                Content = UiFactory.IconButtonContent(UiFactory.Icons.Download, str.DownloadSelected, 14, 7),
                Padding = new Thickness(14, 8)
            };
            dlBtn.Click += async (_, _) => await OpenSourcePickerAsync(pluginActions, d.Item.MediaType == MediaType.Tv ? _selectedSeason : null, null);

            var hasUserBookmark = activeBookmarks.Any(b => b != BookmarkTypes.History);
            var bmBtn = new Button
            {
                Content = UiFactory.IconButtonContent(
                    hasUserBookmark ? UiFactory.Icons.Check : UiFactory.Icons.Bookmark,
                    hasUserBookmark ? Prism.Core.I18n.L10n.T("В закладках", "У закладках", "Bookmarked") : str.Bookmarks,
                    14,
                    7),
                Padding = new Thickness(14, 8),
                Margin = new Thickness(0, 0, 2, 8)
            };
            bmBtn.Click += async (_, _) =>
            {
                await _container.Repository.ToggleBookmarkAsync(d.Item, BookmarkTypes.Favorite);
                await RenderAsync();
            };

            var bmPickerFlyout = new MenuFlyout();
            foreach (var (bmKey, bmLabel) in BookmarkTypes.UserCategories)
            {
                var isActive = activeBookmarks.Contains(bmKey);
                var mi = new MenuItem
                {
                    Header = isActive ? $"✓  {bmLabel}" : $"     {bmLabel}"
                };
                var key = bmKey;
                mi.Click += async (_, _) =>
                {
                    await _container.Repository.ToggleBookmarkAsync(d.Item, key);
                    await RenderAsync();
                };
                bmPickerFlyout.Items.Add(mi);
            }
            var bmPickerBtn = new Button
            {
                Content = $"▾ {str.BookmarksPicker}",
                Padding = new Thickness(11, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Flyout = bmPickerFlyout
            };
            ToolTip.SetTip(bmPickerBtn, str.BookmarksPicker);

            var actionsRow = new WrapPanel { Orientation = Orientation.Horizontal };
            torrBtn.Margin = new Thickness(0, 0, 8, 8);
            dlBtn.Margin = new Thickness(0, 0, 8, 8);
            actionsRow.Children.Add(torrBtn);
            actionsRow.Children.Add(dlBtn);
            actionsRow.Children.Add(bmBtn);
            actionsRow.Children.Add(bmPickerBtn);

            if (d.Trailers.Count > 0)
            {
                var trName = d.Trailers[0].Name.Length > 34 ? d.Trailers[0].Name[..33] + "…" : d.Trailers[0].Name;
                var trBtn = new Button
                {
                    Content = UiFactory.IconButtonContent(UiFactory.Icons.Movie, $"{str.Trailers} ({trName})", 14, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    Padding = new Thickness(14, 8)
                };
                trBtn.Click += (_, _) =>
                {
                    var yt = $"https://www.youtube.com/watch?v={d.Trailers[0].Key}";
                    try { Process.Start(new ProcessStartInfo(yt) { UseShellExecute = true }); } catch { }
                };
                actionsRow.Children.Add(trBtn);
            }

            foreach (var act in pluginActions)
            {
                var pBtn = new Button
                {
                    Content = UiFactory.IconButtonContent(UiFactory.Icons.External, act.Title, 14, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    Padding = new Thickness(12, 8)
                };
                var aid = act.Id;
                pBtn.Click += (_, _) => _plugins.TriggerAction(aid);
                actionsRow.Children.Add(pBtn);
            }

            var rightCol = new StackPanel
            {
                Spacing = 9,
                Margin = new Thickness(24, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Children =
                {
                    new TextBlock { Text = d.Item.Title, FontSize = 28, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White },
                    new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(d.Tagline) ? d.Item.OriginalTitle : $"{d.Item.OriginalTitle}  •  «{d.Tagline}»",
                        FontSize = 13,
                        Opacity = 0.78,
                        Foreground = Brushes.White,
                        TextWrapping = TextWrapping.Wrap,
                        IsVisible = !string.IsNullOrWhiteSpace(d.Item.OriginalTitle) || !string.IsNullOrWhiteSpace(d.Tagline)
                    },
                    badgesWrap,
                    genresWrap,
                    new TextBlock
                    {
                        Text = d.Item.Overview,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 860,
                        LineHeight = 20,
                        FontSize = 13.5,
                        Opacity = 0.92,
                        Foreground = Brushes.White,
                        IsVisible = !string.IsNullOrWhiteSpace(d.Item.Overview)
                    },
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
                    Content = UiFactory.IconButtonContent(
                        UiFactory.Icons.Play,
                        Prism.Core.I18n.L10n.T("Смотреть офлайн (скачано)", "Дивитися офлайн (завантажено)", "Watch offline (downloaded)"),
                        14,
                        7),
                    Classes = { "accent" }
                };
                playOfflineBtn.Click += (_, _) => _onPlay(
                    movieDone.FilePath,
                    d.Item.Title,
                    new PlaybackQueueContext(
                        "",
                        new[] { new PlaybackEpisodeItem(movieDone.Title, movieDone.FilePath) },
                        0,
                        d.Item.Id,
                        d.Item.MediaType,
                        d.Item.PosterPath,
                        d.Item.Title,
                        d.Item.Year,
                        d.Item.VoteAverage,
                        d.PgRating,
                        d.RuntimeMinutes,
                        extRatingSummary));
                rightCol.Children.Add(playOfflineBtn);
            }
            else if (activeDl is not null)
            {
                var dlBannerBtn = new Button
                {
                    Content = UiFactory.IconButtonContent(
                        UiFactory.Icons.Download,
                        Prism.Core.I18n.L10n.T($"Загрузка в менеджере ({activeDl.Title}) → Открыть", $"Завантаження в менеджері ({activeDl.Title}) → Відкрити", $"Downloading ({activeDl.Title}) → Open"),
                        14,
                        7)
                };
                dlBannerBtn.Click += (_, _) => _onOpenDownloads();
                rightCol.Children.Add(dlBannerBtn);
            }

            var headerGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Margin = new Thickness(24, 58, 24, 24),
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumn(posterFrame, 0);
            Grid.SetColumn(rightCol, 1);
            headerGrid.Children.Add(posterFrame);
            headerGrid.Children.Add(rightCol);

            // Seamless full-bleed hero backdrop blending 100% into #0B0C10
            var bgUrl = TmdbApi.ImageUrl(d.Item.BackdropPath ?? d.Item.PosterPath, "w1280", s);
            var backdropImg = new Image
            {
                Stretch = Stretch.UniformToFill,
                Opacity = 0.42,
                Height = 380,
                VerticalAlignment = VerticalAlignment.Top
            };
            _images.Bind(backdropImg, bgUrl, 1280);

            var backdropSideScrim = new Border
            {
                Height = 380,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse("#EE0B0C10"), 0.0),
                        new GradientStop(Color.Parse("#990B0C10"), 0.48),
                        new GradientStop(Color.Parse("#550B0C10"), 1.0)
                    }
                }
            };
            var backdropBottomScrim = new Border
            {
                Height = 380,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse("#000B0C10"), 0.0),
                        new GradientStop(Color.Parse("#B00B0C10"), 0.62),
                        new GradientStop(Color.Parse("#FF0B0C10"), 1.0)
                    }
                }
            };

            _body.Children.Add(new Grid
            {
                MinHeight = 380,
                ClipToBounds = true,
                Background = new SolidColorBrush(Color.Parse("#0B0C10")),
                Children = { backdropImg, backdropSideScrim, backdropBottomScrim, headerGrid }
            });

            var contentSection = new StackPanel
            {
                Spacing = 18,
                Margin = new Thickness(24, 0)
            };

            // Detailed Title Facts Grid
            var facts = new List<(string Label, string Value)>();
            if (d.Directors.Count > 0)
                facts.Add((d.Item.MediaType == MediaType.Tv ? Prism.Core.I18n.L10n.T("Создатели", "Творці", "Creators") : Prism.Core.I18n.L10n.T("Режиссёр", "Режисер", "Director"), string.Join(", ", d.Directors.Select(x => x.Name).Take(4))));
            if (d.Countries.Count > 0)
                facts.Add((Prism.Core.I18n.L10n.T("Страна", "Країна", "Country"), string.Join(", ", d.Countries)));
            if (!string.IsNullOrWhiteSpace(d.ReleaseDateFull))
                facts.Add((Prism.Core.I18n.L10n.T("Дата выхода", "Дата виходу", "Release date"), d.ReleaseDateFull));
            if (d.Studios.Count > 0)
                facts.Add((Prism.Core.I18n.L10n.T("Студия", "Студія", "Studio"), string.Join(", ", d.Studios)));
            if (d.Budget > 0)
                facts.Add((Prism.Core.I18n.L10n.T("Бюджет", "Бюджет", "Budget"), FormatMoneyUsd(d.Budget)));
            if (d.Revenue > 0)
                facts.Add((Prism.Core.I18n.L10n.T("Сборы в мире", "Збори у світі", "Box office"), FormatMoneyUsd(d.Revenue)));
            if (!string.IsNullOrWhiteSpace(d.Item.OriginalTitle))
            {
                var langSuffix = string.IsNullOrWhiteSpace(d.Item.OriginalLanguage) ? "" : $" ({d.Item.OriginalLanguage.ToUpperInvariant()})";
                facts.Add((Prism.Core.I18n.L10n.T("Оригинал", "Оригінал", "Original title"), $"{d.Item.OriginalTitle}{langSuffix}"));
            }

            if (facts.Count > 0)
            {
                var factsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var (lbl, val) in facts)
                {
                    var cell = new StackPanel
                    {
                        Width = 240,
                        Margin = new Thickness(0, 0, 18, 10),
                        Spacing = 2,
                        Children =
                        {
                            new TextBlock { Text = lbl, FontSize = 11, Opacity = 0.62, FontWeight = FontWeight.SemiBold },
                            new TextBlock { Text = val, FontSize = 13, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Medium }
                        }
                    };
                    factsWrap.Children.Add(cell);
                }
                contentSection.Children.Add(UiFactory.SurfaceCard(new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        new TextBlock { Text = Prism.Core.I18n.L10n.T("Подробнее о тайтле", "Докладніше про тайтл", "About this title"), FontSize = 16, FontWeight = FontWeight.SemiBold },
                        factsWrap
                    }
                }, padding: 16));
            }

            // Cast horizontal strip
            if (d.Cast.Count > 0)
            {
                var castRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 2, 0, 4) };
                foreach (var actor in d.Cast.Take(18))
                {
                    var avatar = new Image { Width = 78, Height = 96, Stretch = Stretch.UniformToFill };
                    if (!string.IsNullOrWhiteSpace(actor.ProfilePath))
                        _images.Bind(avatar, TmdbApi.ImageUrl(actor.ProfilePath, "w185", s), 160);
                    var avatarFrame = new Border
                    {
                        Width = 78,
                        Height = 96,
                        CornerRadius = new CornerRadius(10),
                        ClipToBounds = true,
                        Background = new SolidColorBrush(Color.Parse("#181B24")),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Child = avatar
                    };
                    avatarFrame.Classes.Add("card-frame");

                    var cardContent = new StackPanel
                    {
                        Width = 96,
                        Spacing = 5,
                        Children =
                        {
                            avatarFrame,
                            new TextBlock { Text = actor.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { Text = actor.CharacterOrRole, FontSize = 10.5, Opacity = 0.65, TextAlignment = TextAlignment.Center, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis }
                        }
                    };
                    var actorBtn = new Button
                    {
                        Content = cardContent,
                        Padding = new Thickness(4),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                    };
                    actorBtn.Classes.Add("accent-card");
                    var actorId = actor.Id;
                    var actorName = actor.Name;
                    actorBtn.Click += (_, _) =>
                    {
                        if (_onOpenPerson is not null && actorId > 0)
                            _onOpenPerson(actorId);
                        else
                            _onSearchPerson?.Invoke(actorName);
                    };
                    castRow.Children.Add(actorBtn);
                }

                var castScroller = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = castRow
                };
                contentSection.Children.Add(new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = Prism.Core.I18n.L10n.T("Актёры", "Актори", "Cast"), FontSize = 18, FontWeight = FontWeight.SemiBold },
                        castScroller
                    }
                });
            }

            // Seasons & 16:9 Episodes
            if (d.Item.MediaType == MediaType.Tv && d.Seasons.Count > 0)
            {
                var seasonsHeader = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
                seasonsHeader.Children.Add(new TextBlock { Text = str.Episodes, FontSize = 20, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                var dlSeasonBtn = new Button
                {
                    Content = UiFactory.IconButtonContent(UiFactory.Icons.Download, $"{str.DownloadSeason} {_selectedSeason}", 14, 7)
                };
                dlSeasonBtn.Click += async (_, _) => await OpenSourcePickerAsync(pluginActions, _selectedSeason, null);
                seasonsHeader.Children.Add(dlSeasonBtn);
                contentSection.Children.Add(seasonsHeader);

                var seasonPills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                foreach (var sn in d.Seasons)
                {
                    var btn = new Button
                    {
                        Content = Prism.Core.I18n.L10n.T($"Сезон {sn.SeasonNumber}", $"Сезон {sn.SeasonNumber}", $"Season {sn.SeasonNumber}"),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(14, 7)
                    };
                    if (sn.SeasonNumber == _selectedSeason) btn.Classes.Add("accent");
                    var num = sn.SeasonNumber;
                    btn.Click += async (_, _) => { _selectedSeason = num; await RenderAsync(); };
                    seasonPills.Children.Add(btn);
                }
                contentSection.Children.Add(new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = seasonPills
                });

                var episodesList = new StackPanel { Spacing = 10 };
                foreach (var ep in episodes)
                {
                    var tl = timelines.FirstOrDefault(t => t.Season == ep.SeasonNumber && t.Episode == ep.EpisodeNumber);
                    var watched = tl?.Percent >= 85;
                    var epDl = cardDownloads.FirstOrDefault(x => x.Season == ep.SeasonNumber && x.Episode == ep.EpisodeNumber);

                    var stillImg = new Image
                    {
                        Width = 224,
                        Height = 126,
                        Stretch = Stretch.UniformToFill
                    };
                    var stillUrl = TmdbApi.ImageUrl(!string.IsNullOrWhiteSpace(ep.StillPath) ? ep.StillPath : d.Item.BackdropPath, "w500", s);
                    _images.Bind(stillImg, stillUrl, 450);

                    var stillOverlay = new Grid
                    {
                        Width = 224,
                        Height = 126,
                        Children = { stillImg }
                    };

                    var epCodeBadge = UiFactory.Badge($"S{ep.SeasonNumber:00}E{ep.EpisodeNumber:00}", "#D90B0C10", "#F5B841");
                    epCodeBadge.HorizontalAlignment = HorizontalAlignment.Left;
                    epCodeBadge.VerticalAlignment = VerticalAlignment.Top;
                    epCodeBadge.Margin = new Thickness(8);
                    stillOverlay.Children.Add(epCodeBadge);

                    if (watched)
                    {
                        stillOverlay.Children.Add(new Border
                        {
                            Background = new SolidColorBrush(Color.Parse("#D916A34A")),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(6, 4),
                            Margin = new Thickness(8),
                            HorizontalAlignment = HorizontalAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Top,
                            Child = UiFactory.VectorIcon(UiFactory.Icons.Check, 12, Brushes.White)
                        });
                    }

                    if (tl is not null && tl.Percent > 0)
                    {
                        var pctWidth = Math.Clamp(tl.Percent, 0, 100) * 224.0 / 100.0;
                        stillOverlay.Children.Add(new Border
                        {
                            Height = 3,
                            VerticalAlignment = VerticalAlignment.Bottom,
                            Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)),
                            Child = new Border
                            {
                                Width = pctWidth,
                                Height = 3,
                                HorizontalAlignment = HorizontalAlignment.Left,
                                Background = new SolidColorBrush(Color.Parse("#F5B841"))
                            }
                        });
                    }

                    var stillFrame = new Border
                    {
                        Width = 224,
                        Height = 126,
                        CornerRadius = new CornerRadius(8),
                        ClipToBounds = true,
                        Background = new SolidColorBrush(Color.Parse("#181B24")),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = stillOverlay
                    };

                    var epDlBtn = new Button
                    {
                        Padding = new Thickness(12, 7),
                        Content = epDl?.Status switch
                        {
                            DownloadStatus.Completed => UiFactory.IconButtonContent(UiFactory.Icons.Play, Prism.Core.I18n.L10n.T("Офлайн", "Офлайн", "Offline"), 13, 6),
                            DownloadStatus.Downloading or DownloadStatus.Queued => UiFactory.IconButtonContent(UiFactory.Icons.Download, Prism.Core.I18n.L10n.T("Загрузка...", "Завантаження...", "Downloading..."), 13, 6),
                            _ => UiFactory.IconButtonContent(UiFactory.Icons.Download, str.DownloadSelected, 13, 6)
                        }
                    };
                    if (epDl?.Status == DownloadStatus.Completed) epDlBtn.Classes.Add("accent");
                    epDlBtn.Click += async (_, _) =>
                    {
                        if (epDl?.Status == DownloadStatus.Completed)
                        {
                            _onPlay(
                                epDl.FilePath,
                                d.Item.Title,
                                new PlaybackQueueContext(
                                    "",
                                    new[] { new PlaybackEpisodeItem(epDl.Title, epDl.FilePath, ep.SeasonNumber, ep.EpisodeNumber) },
                                    0,
                                    d.Item.Id,
                                    MediaType.Tv,
                                    d.Item.PosterPath,
                                    d.Item.Title,
                                    d.Item.Year,
                                    d.Item.VoteAverage,
                                    d.PgRating,
                                    ep.RuntimeMinutes > 0 ? ep.RuntimeMinutes : d.RuntimeMinutes,
                                    extRatingSummary));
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

                    var watchBtn = new Button
                    {
                        Padding = new Thickness(12, 7),
                        Content = watched
                            ? UiFactory.IconButtonContent(UiFactory.Icons.Check, Prism.Core.I18n.L10n.T("Просмотрено", "Переглянуто", "Watched"), 13, 6)
                            : Prism.Core.I18n.L10n.T("Отметить", "Позначити", "Mark watched")
                    };
                    watchBtn.Click += async (_, _) =>
                    {
                        await _container.Repository.ToggleEpisodeWatchedAsync(d.Item.Id, ep.SeasonNumber, ep.EpisodeNumber);
                        await RenderAsync();
                    };

                    var epMetaRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                    if (ep.RuntimeMinutes > 0)
                    {
                        epMetaRow.Children.Add(UiFactory.Badge(
                            Prism.Core.I18n.L10n.T($"{ep.RuntimeMinutes} мин", $"{ep.RuntimeMinutes} хв", $"{ep.RuntimeMinutes} min"),
                            "#24FFFFFF",
                            "#CBD5E1"));
                    }
                    if (!string.IsNullOrWhiteSpace(ep.AirDate))
                    {
                        epMetaRow.Children.Add(new TextBlock
                        {
                            Text = ep.AirDate,
                            FontSize = 12,
                            Opacity = 0.65,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                    }
                    if (tl is not null && tl.Percent > 0)
                    {
                        epMetaRow.Children.Add(new TextBlock
                        {
                            Text = $"• {tl.Percent}%",
                            FontSize = 12,
                            Foreground = new SolidColorBrush(Color.Parse("#F5B841")),
                            FontWeight = FontWeight.SemiBold,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                    }

                    var epInfoCol = new StackPanel
                    {
                        Spacing = 5,
                        Margin = new Thickness(16, 2, 16, 2),
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = ep.Name,
                                FontSize = 15,
                                FontWeight = FontWeight.SemiBold,
                                MaxLines = 1,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            },
                            epMetaRow,
                            new TextBlock
                            {
                                Text = ep.Overview,
                                FontSize = 12.5,
                                Opacity = 0.72,
                                TextWrapping = TextWrapping.Wrap,
                                MaxLines = 2,
                                TextTrimming = TextTrimming.CharacterEllipsis,
                                IsVisible = !string.IsNullOrWhiteSpace(ep.Overview)
                            }
                        }
                    };

                    var rightBtns = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { epDlBtn, watchBtn }
                    };

                    var epGrid = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
                    };
                    Grid.SetColumn(stillFrame, 0);
                    Grid.SetColumn(epInfoCol, 1);
                    Grid.SetColumn(rightBtns, 2);
                    epGrid.Children.Add(stillFrame);
                    epGrid.Children.Add(epInfoCol);
                    epGrid.Children.Add(rightBtns);

                    episodesList.Children.Add(UiFactory.SurfaceCard(epGrid, cornerRadius: 12, padding: 12));
                }
                contentSection.Children.Add(episodesList);
            }

            // CUB Reactions & Comments
            if (s.ShowCardReactions)
            {
                var reactBar = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var rType in new[]
                {
                    ("fire", Prism.Core.I18n.L10n.T("🔥 Огонь", "🔥 Вогонь", "🔥 Fire")),
                    ("nice", Prism.Core.I18n.L10n.T("👍 Круто", "👍 Круто", "👍 Nice")),
                    ("think", Prism.Core.I18n.L10n.T("🤔 Задуматься", "🤔 Задуматися", "🤔 Think")),
                    ("bore", Prism.Core.I18n.L10n.T("😴 Скучно", "😴 Нудно", "😴 Boring"))
                })
                {
                    var count = reactions.FirstOrDefault(r => r.Type == rType.Item1)?.Counter ?? 0;
                    var rb = new Button
                    {
                        Content = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 6,
                            Children =
                            {
                                new TextBlock { Text = rType.Item2, FontSize = 12.5, FontWeight = FontWeight.Medium },
                                new TextBlock { Text = count.ToString(), FontSize = 12, Opacity = 0.72, FontWeight = FontWeight.SemiBold }
                            }
                        },
                        CornerRadius = new CornerRadius(16),
                        Padding = new Thickness(12, 6),
                        Margin = new Thickness(0, 0, 8, 6),
                        Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                    };
                    var rt = rType.Item1;
                    rb.Click += async (_, _) =>
                    {
                        await _container.Cub.AddReactionAsync(d.Item.MediaType, d.Item.Id, rt);
                        await RenderAsync(forceRefreshCub: true);
                    };
                    reactBar.Children.Add(rb);
                }
                contentSection.Children.Add(reactBar);

                if (comments.Count > 0)
                {
                    contentSection.Children.Add(new TextBlock { Text = str.Comments, FontSize = 18, FontWeight = FontWeight.SemiBold });
                    foreach (var cm in comments.Take(6))
                    {
                        contentSection.Children.Add(UiFactory.SurfaceCard(new StackPanel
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

            if (d.Collection is { Parts.Count: > 1 })
                contentSection.Children.Add(UiFactory.BuildCarousel(d.Collection.Name, d.Collection.Parts, s, _images, _onOpenDetail));
            if (d.Recommendations.Count > 0)
                contentSection.Children.Add(UiFactory.BuildCarousel(str.Recommendations, d.Recommendations, s, _images, _onOpenDetail));
            if (d.Similar.Count > 0)
                contentSection.Children.Add(UiFactory.BuildCarousel(str.Similar, d.Similar, s, _images, _onOpenDetail));

            _body.Children.Add(contentSection);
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

public sealed class PersonDetailView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly int _personId;
    private readonly Action<MediaType, int> _onOpenDetail;

    private readonly ProgressBar _loading = new() { IsIndeterminate = true, Height = 4 };
    private readonly StackPanel _body = new() { Spacing = 20, Margin = new Thickness(24, 14, 24, 36) };

    public PersonDetailView(
        PrismContainer container,
        AsyncImageService images,
        int personId,
        Action<MediaType, int> onOpenDetail)
    {
        _container = container;
        _images = images;
        _personId = personId;
        _onOpenDetail = onOpenDetail;

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel
            {
                Spacing = 6,
                Children = { _loading, _body }
            }
        };

        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _loading.IsVisible = true;
        var person = await _container.Tmdb.LoadPersonDetailAsync(_personId);
        var s = _container.SettingsRepo.CurrentSettings;
        var str = Prism.Core.I18n.L10n.Current;

        Dispatcher.UIThread.Post(() =>
        {
            _body.Children.Clear();
            _loading.IsVisible = false;

            if (person is null)
            {
                _body.Children.Add(new TextBlock
                {
                    Text = Prism.Core.I18n.L10n.T("Не удалось загрузить информацию о персоне.", "Не вдалося завантажити інформацію про персону.", "Failed to load person details."),
                    Opacity = 0.8
                });
                return;
            }

            var portrait = new Image
            {
                Width = 176,
                Height = 176,
                Stretch = Stretch.UniformToFill
            };
            if (!string.IsNullOrWhiteSpace(person.ProfilePath))
                _images.Bind(portrait, TmdbApi.ImageUrl(person.ProfilePath, "w342", s), 360);

            var portraitFrame = new Border
            {
                Width = 176,
                Height = 176,
                CornerRadius = new CornerRadius(88),
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.Parse("#181B24")),
                BorderBrush = new SolidColorBrush(Color.FromArgb(75, 255, 255, 255)),
                BorderThickness = new Thickness(1.5),
                BoxShadow = new BoxShadows(new BoxShadow { Blur = 20, OffsetY = 6, Color = Color.FromArgb(140, 0, 0, 0) }),
                Child = portrait
            };

            var metaWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            void AddPill(string text, string bgHex, string fgHex = "#FFFFFF")
            {
                var pill = UiFactory.Badge(text, bgHex, fgHex);
                pill.Margin = new Thickness(0, 0, 8, 6);
                metaWrap.Children.Add(pill);
            }

            if (!string.IsNullOrWhiteSpace(person.KnownForDepartment))
                AddPill(person.KnownForDepartment, "#2EF5B841", "#F5B841");
            if (!string.IsNullOrWhiteSpace(person.Birthday))
                AddPill($"🎂 {person.Birthday}", "#28FFFFFF", "#F1F5F9");
            if (!string.IsNullOrWhiteSpace(person.PlaceOfBirth))
                AddPill($"📍 {person.PlaceOfBirth}", "#24FFFFFF", "#E2E8F0");

            var infoCol = new StackPanel
            {
                Spacing = 10,
                Margin = new Thickness(24, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Children =
                {
                    new TextBlock
                    {
                        Text = person.Name,
                        FontSize = 28,
                        FontWeight = FontWeight.Bold,
                        Foreground = Brushes.White,
                        TextWrapping = TextWrapping.Wrap
                    },
                    metaWrap,
                    new TextBlock
                    {
                        Text = person.Biography,
                        FontSize = 13.5,
                        LineHeight = 20,
                        Opacity = 0.9,
                        Foreground = Brushes.White,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 860,
                        IsVisible = !string.IsNullOrWhiteSpace(person.Biography)
                    }
                }
            };

            var headerGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumn(portraitFrame, 0);
            Grid.SetColumn(infoCol, 1);
            headerGrid.Children.Add(portraitFrame);
            headerGrid.Children.Add(infoCol);

            _body.Children.Add(UiFactory.SurfaceCard(headerGrid, cornerRadius: 14, padding: 22));

            if (person.MovieCredits is { Count: > 0 } movies)
            {
                _body.Children.Add(UiFactory.BuildCarousel(
                    str.PersonCreditsMovies,
                    movies,
                    s,
                    _images,
                    item => _onOpenDetail(item.MediaType, item.Id)));
            }

            if (person.TvCredits is { Count: > 0 } tvShows)
            {
                _body.Children.Add(UiFactory.BuildCarousel(
                    str.PersonCreditsTv,
                    tvShows,
                    s,
                    _images,
                    item => _onOpenDetail(item.MediaType, item.Id)));
            }
        });
    }
}

public sealed class TorrentsView : UserControl
{
    private readonly PrismContainer _container;
    private readonly MediaItem? _movie;
    private readonly Action<string, string, PlaybackQueueContext> _onPlay;

    private readonly TextBox _queryBox = new() { Watermark = Prism.Core.I18n.L10n.T("Название фильма / сериала...", "Назва фільму / серіалу...", "Movie / series title..."), Width = 360 };
    private readonly ComboBox _qualityFilter = new() { ItemsSource = new[] { Prism.Core.I18n.L10n.T("Все качества", "Усі якості", "All qualities"), "4K", "1080p", "720p" }, SelectedIndex = 0, Width = 140 };
    private readonly ComboBox _langFilter = new() { ItemsSource = new[] { Prism.Core.I18n.L10n.T("Все языки", "Усі мови", "All languages"), "RU", "UK", "EN", "JA" }, SelectedIndex = 0, Width = 135 };
    private readonly CheckBox _hideCamChk = new() { Content = Prism.Core.I18n.L10n.Current.HideCamRip, VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox _sortBox = new()
    {
        ItemsSource = new[]
        {
            new LabeledOption<TorrentSort>(TorrentSort.Popular, Prism.Core.I18n.L10n.T("По популярности", "За популярністю", "By popularity")),
            new LabeledOption<TorrentSort>(TorrentSort.Seeders, Prism.Core.I18n.L10n.T("По сидам", "За сідами", "By seeders")),
            new LabeledOption<TorrentSort>(TorrentSort.Size, Prism.Core.I18n.L10n.T("По размеру", "За розміром", "By size")),
            new LabeledOption<TorrentSort>(TorrentSort.Name, Prism.Core.I18n.L10n.T("По названию", "За назвою", "By name")),
            new LabeledOption<TorrentSort>(TorrentSort.Tracker, Prism.Core.I18n.L10n.T("По трекеру", "За трекером", "By tracker"))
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

        var s = _container.SettingsRepo.CurrentSettings;
        _hideCamChk.IsChecked = s.HideCamRipTorrents;
        var sortItems = _sortBox.ItemsSource as IReadOnlyList<LabeledOption<TorrentSort>>;
        if (sortItems is not null)
        {
            for (var i = 0; i < sortItems.Count; i++)
            {
                if (sortItems[i].Value == s.DefaultTorrentSort)
                {
                    _sortBox.SelectedIndex = i;
                    break;
                }
            }
        }

        _queryBox.Text = initialQuery;
        var searchBtn = new Button { Content = Prism.Core.I18n.L10n.T("Найти", "Знайти", "Search"), Classes = { "accent" } };
        searchBtn.Click += (_, _) => _ = SearchAsync(_queryBox.Text ?? "");
        _queryBox.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) _ = SearchAsync(_queryBox.Text ?? ""); };
        _qualityFilter.SelectionChanged += (_, _) => RenderResults();
        _langFilter.SelectionChanged += (_, _) => RenderResults();
        _sortBox.SelectionChanged += (_, _) => RenderResults();
        _hideCamChk.IsCheckedChanged += (_, _) => RenderResults();

        var bar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { _queryBox, searchBtn, _qualityFilter, _langFilter, _sortBox, _hideCamChk }
        };
        foreach (Control c in bar.Children) c.Margin = new Thickness(0, 0, 10, 6);

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(24, 18, 24, 32),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = Prism.Core.I18n.L10n.T("Поиск торрентов", "Пошук торентів", "Torrent Search"), FontSize = 24, FontWeight = FontWeight.Bold },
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
        _statusTxt.Text = Prism.Core.I18n.L10n.T("Запрашиваем трекеры...", "Запитуємо трекери...", "Querying trackers...");
        _listPanel.Children.Clear();
        var outcome = await _container.TorrentParser.SearchAsync(query, _movie);
        switch (outcome)
        {
            case TorrentParserClient.SearchOutcome.Success ok:
                _rawResults = ok.Results.ToList();
                _statusTxt.Text = Prism.Core.I18n.L10n.T($"Найдено раздач: {_rawResults.Count}", $"Знайдено роздач: {_rawResults.Count}", $"Results found: {_rawResults.Count}");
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
        IEnumerable<TorrentResult> query = _rawResults;

        if (_hideCamChk.IsChecked == true)
            query = query.Where(r => !r.Parsed.IsCamRip);

        var qf = _qualityFilter.SelectedItem as string;
        var allQual = Prism.Core.I18n.L10n.T("Все качества", "Усі якості", "All qualities");
        if (!string.IsNullOrEmpty(qf) && qf != allQual)
            query = query.Where(r => r.Parsed.Quality.Equals(qf, StringComparison.OrdinalIgnoreCase));

        var lf = _langFilter.SelectedItem as string;
        var allLang = Prism.Core.I18n.L10n.T("Все языки", "Усі мови", "All languages");
        if (!string.IsNullOrEmpty(lf) && lf != allLang)
        {
            query = query.Where(r =>
                r.Parsed.Languages.Any(l => l.Equals(lf, StringComparison.OrdinalIgnoreCase)) ||
                (lf == "RU" && r.Parsed.Voices.Count > 0));
        }

        var prefVoices = _container.SettingsRepo.CurrentSettings.PreferredTorrentVoices;
        bool IsPreferredVoice(TorrentResult r) => prefVoices.Count > 0 && prefVoices.Any(pv =>
            r.Parsed.Voices.Any(v => v.Contains(pv, StringComparison.OrdinalIgnoreCase)) ||
            r.Title.Contains(pv, StringComparison.OrdinalIgnoreCase));

        var sort = (_sortBox.SelectedItem as LabeledOption<TorrentSort>)?.Value ?? TorrentSort.Popular;
        var filtered = sort switch
        {
            TorrentSort.Popular => query.OrderByDescending(IsPreferredVoice).ThenByDescending(x => x.Seeders).ToList(),
            TorrentSort.Seeders => query.OrderByDescending(x => x.Seeders).ToList(),
            TorrentSort.Size => query.OrderByDescending(x => x.SizeBytes).ToList(),
            TorrentSort.Name => query.OrderBy(x => x.Title).ToList(),
            TorrentSort.Tracker => query.OrderBy(x => x.Tracker).ToList(),
            _ => query.ToList()
        };

        foreach (var t in filtered)
        {
            var isPref = IsPreferredVoice(t);
            var pills = new WrapPanel { Orientation = Orientation.Horizontal };

            Border MakePill(Control child, string bgHex = "#1CFFFFFF", string? borderHex = null) => new()
            {
                Background = new SolidColorBrush(Color.Parse(bgHex)),
                BorderBrush = borderHex is not null ? new SolidColorBrush(Color.Parse(borderHex)) : null,
                BorderThickness = borderHex is not null ? new Thickness(1) : new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Child = child
            };

            Border MakeTextPill(string text, string bgHex = "#1CFFFFFF", string fgHex = "#E2E8F0", FontWeight? weight = null) =>
                MakePill(new TextBlock
                {
                    Text = text,
                    FontSize = 11.5,
                    FontWeight = weight ?? FontWeight.Medium,
                    Foreground = new SolidColorBrush(Color.Parse(fgHex))
                }, bgHex);

            if (isPref)
            {
                pills.Children.Add(MakePill(
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 4,
                        Children =
                        {
                            UiFactory.VectorIcon(UiFactory.Icons.Sparkles, 12, new SolidColorBrush(Color.Parse("#F5B841"))),
                            new TextBlock
                            {
                                Text = Prism.Core.I18n.L10n.T("Избр. озвучка", "Обр. озвучка", "Preferred"),
                                FontSize = 11.5,
                                FontWeight = FontWeight.SemiBold,
                                Foreground = new SolidColorBrush(Color.Parse("#F5B841"))
                            }
                        }
                    },
                    "#26F5B841",
                    "#66F5B841"));
            }

            var seedColor = t.Seeders >= 20 ? "#22C55E" : (t.Seeders >= 5 ? "#F59E0B" : "#EF4444");
            pills.Children.Add(MakePill(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new Border
                    {
                        Width = 7,
                        Height = 7,
                        CornerRadius = new CornerRadius(4),
                        Background = new SolidColorBrush(Color.Parse(seedColor)),
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    new TextBlock
                    {
                        Text = $"▲ {t.Seeders} / ▼ {t.Peers}",
                        FontSize = 11.5,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.Parse("#E2E8F0"))
                    }
                }
            }));

            if (t.Parsed.IsCamRip)
                pills.Children.Add(MakeTextPill("CAM", "#2AEF4444", "#FCA5A5", FontWeight.SemiBold));

            if (!string.IsNullOrWhiteSpace(t.Parsed.Quality))
            {
                var qUpper = t.Parsed.Quality.ToUpperInvariant();
                var (qBg, qFg) = qUpper switch
                {
                    "4K" or "2160P" => ("#26F5B841", "#F5B841"),
                    "1080P" => ("#2660A5FA", "#60A5FA"),
                    "720P" => ("#2664748B", "#CBD5E1"),
                    _ => ("#1CFFFFFF", "#E2E8F0")
                };
                pills.Children.Add(MakeTextPill(qUpper, qBg, qFg, FontWeight.SemiBold));
            }

            if (t.Parsed.Hdr)
                pills.Children.Add(MakeTextPill("HDR", "#1CFFFFFF", "#FDE68A", FontWeight.SemiBold));

            if (!string.IsNullOrWhiteSpace(t.Parsed.DolbyVision))
                pills.Children.Add(MakeTextPill(t.Parsed.DolbyVision, "#1CFFFFFF", "#C4B5FD", FontWeight.SemiBold));

            pills.Children.Add(MakeTextPill(t.SizeFormatted));

            foreach (var voice in t.Parsed.Voices.Take(2))
                pills.Children.Add(MakeTextPill(voice, "#1CFFFFFF", "#CBD5E1"));

            if (!string.IsNullOrWhiteSpace(t.Tracker))
                pills.Children.Add(MakeTextPill(t.Tracker, "#14FFFFFF", "#94A3B8"));

            var row = new DockPanel { LastChildFill = true };
            var selectBtn = new Button
            {
                Content = UiFactory.IconButtonContent(UiFactory.Icons.Play, Prism.Core.I18n.L10n.T("Открыть", "Відкрити", "Open"), 13, 6),
                Classes = { "accent" },
                Padding = new Thickness(14, 8),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(selectBtn, Dock.Right);
            var torrent = t;
            selectBtn.Click += (_, _) => _ = SelectTorrentAsync(torrent);
            row.Children.Add(selectBtn);
            row.Children.Add(new StackPanel
            {
                Spacing = 6,
                Margin = new Thickness(0, 0, 14, 0),
                Children =
                {
                    new TextBlock { Text = t.Title, FontWeight = FontWeight.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap },
                    pills
                }
            });

            var card = UiFactory.SurfaceCard(row, cornerRadius: 12, padding: 14);
            if (isPref)
            {
                card.Background = new SolidColorBrush(Color.Parse("#1AF5B841"));
                card.BorderBrush = new SolidColorBrush(Color.Parse("#88F5B841"));
                card.BorderThickness = new Thickness(3, 1, 1, 1);
            }
            _listPanel.Children.Add(card);
        }
    }

    private async Task SelectTorrentAsync(TorrentResult torrent)
    {
        var str = Prism.Core.I18n.L10n.Current;
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        var owner = TopLevel.GetTopLevel(this);
        await _container.Database.MarkTorrentViewedAsync(torrent.Hash);
        var s = _container.SettingsRepo.CurrentSettings;

        if (s.UseEmbeddedTorrServer && !_container.TorrServerProcess.IsRunning)
        {
            _statusTxt.Text = Prism.Core.I18n.L10n.T("Запуск встроенного TorrServer...", "Запуск вбудованого TorrServer...", "Starting embedded TorrServer...");
            var start = await _container.TorrServerProcess.InstallAndStartAsync();
            if (!start.Ok)
            {
                await UiFactory.ShowMessageAsync(owner, "TorrServer", start.Message);
                return;
            }
        }

        _statusTxt.Text = Prism.Core.I18n.L10n.T($"Добавляем в TorrServer: {torrent.Title}...", $"Додаємо до TorrServer: {torrent.Title}...", $"Adding to TorrServer: {torrent.Title}...");
        var (torr, err) = await _container.TorrServer.AddAndWaitForFilesAsync(
            torrent.Title,
            string.IsNullOrWhiteSpace(torrent.MagnetUri) ? torrent.Link : torrent.MagnetUri,
            TmdbApi.ImageUrl(_movie?.PosterPath, "w300", s),
            _movie,
            st => Dispatcher.UIThread.Post(() =>
                _statusTxt.Text = $"{st.StatString} • ↓ {TorrentTitleParser.FormatBytes(st.DownloadSpeedBytesPerSec)}/{unitSec} • {str.TorrentPeers} {st.ActivePeers}/{st.TotalPeers}"));

        if (torr is null)
        {
            await UiFactory.ShowMessageAsync(owner, Prism.Core.I18n.L10n.T("Ошибка TorrServer", "Помилка TorrServer", "TorrServer Error"), err ?? Prism.Core.I18n.L10n.T("Нет ответа от TorrServer", "Немає відповіді від TorrServer", "No response from TorrServer"));
            return;
        }
        _statusTxt.Text = Prism.Core.I18n.L10n.T($"Готово: {torr.Files.Count} файлов", $"Готово: {torr.Files.Count} файлів", $"Ready: {torr.Files.Count} files");

        var filesPanel = new StackPanel { Spacing = 8, Width = 540 };
        var dlAllBtn = new Button
        {
            Content = UiFactory.IconButtonContent(
                UiFactory.Icons.Download,
                Prism.Core.I18n.L10n.T($"Скачать все ({torr.Files.Count})", $"Завантажити всі ({torr.Files.Count})", $"Download all ({torr.Files.Count})"),
                14,
                7)
        };
        filesPanel.Children.Add(dlAllBtn);

        var sv = new ScrollViewer { MaxHeight = 380 };
        var list = new StackPanel { Spacing = 6 };
        var dlg = new FluentAvalonia.UI.Controls.ContentDialog
        {
            Title = torr.Title,
            Content = filesPanel,
            CloseButtonText = str.Close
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
            await UiFactory.ShowMessageAsync(owner, str.NavDownloads, Prism.Core.I18n.L10n.T($"Добавлено файлов: {reqs.Count}", $"Додано файлів: {reqs.Count}", $"Added files: {reqs.Count}"));
        };

        for (var i = 0; i < torr.Files.Count; i++)
        {
            var idx = i;
            var file = torr.Files[i];
            var playBtn = new Button
            {
                Content = UiFactory.IconButtonContent(UiFactory.Icons.Play, Prism.Core.I18n.L10n.T("Смотреть", "Дивитися", "Watch"), 13, 6),
                Classes = { "accent" },
                Padding = new Thickness(12, 6)
            };
            playBtn.Click += async (_, _) =>
            {
                dlg.Hide();
                await UiFactory.LaunchTorrentPreloadAsync(
                    owner,
                    _container,
                    torr,
                    idx,
                    _movie?.Id ?? 0,
                    _movie?.MediaType ?? MediaType.Movie,
                    _movie?.PosterPath,
                    _onPlay,
                    mediaTitle: _movie?.Title,
                    year: _movie?.Year,
                    voteAverage: _movie?.VoteAverage ?? 0);
            };
            var extPlayBtn = new Button
            {
                Content = UiFactory.VectorIcon(UiFactory.Icons.External, 14),
                Padding = new Thickness(9, 6)
            };
            ToolTip.SetTip(extPlayBtn, Prism.Core.I18n.L10n.T("Открыть во внешнем плеере", "Відкрити у зовнішньому плеєрі", "Open in external player"));
            extPlayBtn.Click += (_, _) =>
            {
                var url = _container.TorrServer.BuildStreamUrl(torr.Hash, file);
                ExternalPlayerService.Launch(url, file.DisplayTitle, _container.SettingsRepo.CurrentSettings.ExternalPlayerPath);
            };
            var dlBtn = new Button
            {
                Content = UiFactory.VectorIcon(UiFactory.Icons.Download, 14),
                Padding = new Thickness(9, 6)
            };
            ToolTip.SetTip(dlBtn, str.DownloadSelected);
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
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { dlBtn, extPlayBtn, playBtn } };
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);

            var fileMeta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (file.Season is > 0 || file.Episode is > 0)
            {
                var epBadgeText = file.Season is > 0 && file.Episode is > 0
                    ? $"S{file.Season.Value:00}E{file.Episode.Value:00}"
                    : (file.Episode is > 0 ? $"E{file.Episode.Value:00}" : $"S{file.Season!.Value:00}");
                fileMeta.Children.Add(UiFactory.Badge(epBadgeText, "#2EF5B841", "#F5B841"));
            }
            fileMeta.Children.Add(new TextBlock
            {
                Text = TorrentTitleParser.FormatBytes(file.LengthBytes),
                FontSize = 11.5,
                Opacity = 0.72,
                VerticalAlignment = VerticalAlignment.Center
            });

            row.Children.Add(new StackPanel
            {
                Spacing = 4,
                Margin = new Thickness(0, 0, 12, 0),
                Children =
                {
                    new TextBlock { Text = file.DisplayTitle, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Medium },
                    fileMeta
                }
            });
            list.Children.Add(UiFactory.SurfaceCard(row, padding: 10));
        }
        sv.Content = list;
        filesPanel.Children.Add(sv);
        await dlg.ShowAsync(owner);
    }
}
