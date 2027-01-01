using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;

namespace Prism.Desktop.Views;

public sealed class HomeView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly PluginBridgeDesktop _plugins;
    private readonly Action<MediaItem> _onOpenDetail;
    private readonly Action<ContentRow> _onOpenRowMore;
    private readonly Action<MediaItem> _onQuickDownload;
    private readonly Action<MediaItem> _onHeroTorrents;

    private readonly StackPanel _rowsPanel = new() { Spacing = 22, Margin = new Thickness(24, 16, 24, 32) };
    private readonly ProgressBar _loadingBar = new() { IsIndeterminate = true, Height = 4 };
    private readonly Border _heroHost = new();

    public HomeView(
        PrismContainer container,
        AsyncImageService images,
        PluginBridgeDesktop plugins,
        Action<MediaItem> onOpenDetail,
        Action<ContentRow> onOpenRowMore,
        Action<MediaItem> onQuickDownload,
        Action<MediaItem> onHeroTorrents)
    {
        _container = container;
        _images = images;
        _plugins = plugins;
        _onOpenDetail = onOpenDetail;
        _onOpenRowMore = onOpenRowMore;
        _onQuickDownload = onQuickDownload;
        _onHeroTorrents = onHeroTorrents;

        var contentStack = new StackPanel
        {
            Spacing = 14,
            Children = { _loadingBar, _heroHost, _rowsPanel }
        };
        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = contentStack
        };

        _plugins.StateChanged += () => Dispatcher.UIThread.Post(ReloadPluginRows);
        _ = LoadAsync();
    }

    private IReadOnlyList<ContentRow> _coreRows = Array.Empty<ContentRow>();

    public async Task LoadAsync()
    {
        _loadingBar.IsVisible = true;
        try
        {
            var s = _container.SettingsRepo.CurrentSettings;
            var isChild = _container.SettingsRepo.CurrentAccount.Profile.Child;
            var rows = s.CatalogSource == "cub"
                ? await _container.Cub.LoadCubHomeRowsAsync()
                : await _container.Tmdb.LoadHomeRowsAsync(isChild);

            var history = (await _container.Database.GetBookmarksAsync(BookmarkTypes.History))
                .Select(b => b.ToMediaItem())
                .Take(16)
                .ToList();

            var merged = new List<ContentRow>();
            if (history.Count > 0)
                merged.Add(new ContentRow("continue", "Продолжить просмотр", history, HasMore: false));
            merged.AddRange(rows);
            _coreRows = merged;

            Dispatcher.UIThread.Post(() =>
            {
                BuildHero(rows.FirstOrDefault()?.Items.FirstOrDefault());
                RenderAllRows();
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => _loadingBar.IsVisible = false);
        }
    }

    private void ReloadPluginRows()
    {
        if (_coreRows.Count > 0) RenderAllRows();
    }

    private void BuildHero(MediaItem? hero)
    {
        if (hero is null)
        {
            _heroHost.Child = null;
            return;
        }
        var s = _container.SettingsRepo.CurrentSettings;
        var backdropUrl = TmdbApi.ImageUrl(hero.BackdropPath ?? hero.PosterPath, "w1280", s);
        var bgImg = new Image { Height = 300, Stretch = Stretch.UniformToFill, Opacity = 0.55 };
        _images.Bind(bgImg, backdropUrl, 1280);

        var openBtn = new Button { Content = "Подробнее / Смотреть", Classes = { "accent" } };
        openBtn.Click += (_, _) => _onOpenDetail(hero);

        var torrBtn = new Button { Content = "Торренты" };
        torrBtn.Click += (_, _) => _onHeroTorrents(hero);

        var dlBtn = new Button { Content = "Скачать" };
        dlBtn.Click += (_, _) => _onQuickDownload(hero);

        var infoStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(28, 20),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = hero.Title, FontSize = 28, FontWeight = FontWeight.Bold },
                new TextBlock
                {
                    Text = hero.Overview,
                    MaxLines = 3,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 680,
                    Opacity = 0.85
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 10,
                    Margin = new Thickness(0, 6, 0, 0),
                    Children = { openBtn, torrBtn, dlBtn }
                }
            }
        };

        var grad = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#220E1016"), 0.0),
                    new GradientStop(Color.Parse("#E60E1016"), 1.0)
                }
            }
        };

        _heroHost.Child = new Border
        {
            Margin = new Thickness(24, 8, 24, 0),
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Height = 300,
            Background = new SolidColorBrush(Color.Parse("#141720")),
            Child = new Grid { Children = { bgImg, grad, infoStack } }
        };
    }

    private void RenderAllRows()
    {
        _rowsPanel.Children.Clear();
        var s = _container.SettingsRepo.CurrentSettings;
        var combined = _coreRows.Concat(_plugins.PluginHomeRows);
        foreach (var r in combined)
        {
            if (r.Items.Count == 0) continue;
            var ctrl = UiFactory.BuildCarousel(
                r.Title,
                r.Items,
                s,
                _images,
                _onOpenDetail,
                r.HasMore ? () => _onOpenRowMore(r) : null);
            _rowsPanel.Children.Add(ctrl);
        }
    }
}

public sealed class CatalogFilterView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly Action<MediaItem> _onOpenDetail;

    private readonly ComboBox _catBox = new() { ItemsSource = new[] { "movie:Фильмы", "tv:Сериалы", "multmovie:Мультфильмы", "anime:Аниме", "releases:Релизы CUB" }, SelectedIndex = 0, Width = 170 };
    private readonly ComboBox _sortBox = new() { ItemsSource = new[] { "popularity.desc:Популярные", "vote_average.desc:По рейтингу", "primary_release_date.desc:По дате" }, SelectedIndex = 0, Width = 160 };
    private readonly ComboBox _genreBox = new() { Width = 160 };
    private readonly TextBox _yearFromBox = new() { Watermark = "Год от", Width = 80 };
    private readonly TextBox _yearToBox = new() { Watermark = "Год до", Width = 80 };
    private readonly WrapPanel _grid = new() { Orientation = Orientation.Horizontal };
    private readonly Button _loadMoreBtn = new() { Content = "Загрузить ещё", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 24) };
    private readonly ProgressBar _loading = new() { IsIndeterminate = true, Height = 4, IsVisible = false };

    private int _page = 1;

    public CatalogFilterView(
        PrismContainer container,
        AsyncImageService images,
        Action<MediaItem> onOpenDetail,
        ContentRow? initialRow = null)
    {
        _container = container;
        _images = images;
        _onOpenDetail = onOpenDetail;

        PopulateGenres(false);

        var applyBtn = new Button { Content = "Применить", Classes = { "accent" } };
        applyBtn.Click += (_, _) => _ = LoadPageAsync(reset: true);
        _catBox.SelectionChanged += (_, _) =>
        {
            var cat = SelectedKey(_catBox);
            PopulateGenres(cat is "tv" or "anime");
            _ = LoadPageAsync(reset: true);
        };
        _loadMoreBtn.Click += (_, _) => _ = LoadPageAsync(reset: false);

        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(24, 16, 24, 8),
            Children = { _catBox, _genreBox, _sortBox, _yearFromBox, _yearToBox, applyBtn }
        };

        var root = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                bar,
                _loading,
                new Border { Margin = new Thickness(20, 4, 20, 0), Child = _grid },
                _loadMoreBtn
            }
        };

        Content = new ScrollViewer { Content = root };

        if (initialRow is not null)
        {
            AppendItems(initialRow.Items);
        }
        else
        {
            _ = LoadPageAsync(reset: true);
        }
    }

    private void PopulateGenres(bool isTv)
    {
        var items = new List<string> { "0:Все жанры" };
        items.AddRange((isTv ? TmdbApi.TvGenres : TmdbApi.MovieGenres).Select(g => $"{g.Id}:{g.Name}"));
        _genreBox.ItemsSource = items;
        _genreBox.SelectedIndex = 0;
    }

    private static string SelectedKey(ComboBox cb)
    {
        var raw = cb.SelectedItem as string ?? "";
        var idx = raw.IndexOf(':');
        return idx > 0 ? raw[..idx] : raw;
    }

    private async Task LoadPageAsync(bool reset)
    {
        if (reset)
        {
            _page = 1;
            _grid.Children.Clear();
        }
        else
        {
            _page++;
        }

        _loading.IsVisible = true;
        try
        {
            var cat = SelectedKey(_catBox);
            IReadOnlyList<MediaItem> list;
            if (cat == "releases")
            {
                list = await _container.Cub.LoadReleasesAsync(_page);
            }
            else
            {
                var gid = int.TryParse(SelectedKey(_genreBox), out var g) && g > 0 ? new[] { g } : Array.Empty<int>();
                list = await _container.Tmdb.DiscoverAsync(new DiscoverFilter
                {
                    Category = cat,
                    GenreIds = gid,
                    SortBy = SelectedKey(_sortBox),
                    YearFrom = _yearFromBox.Text?.Trim() ?? "",
                    YearTo = _yearToBox.Text?.Trim() ?? ""
                }, _page);
            }
            Dispatcher.UIThread.Post(() => AppendItems(list));
        }
        finally
        {
            Dispatcher.UIThread.Post(() => _loading.IsVisible = false);
        }
    }

    private void AppendItems(IReadOnlyList<MediaItem> items)
    {
        var s = _container.SettingsRepo.CurrentSettings;
        foreach (var item in items)
        {
            var card = UiFactory.CreateMediaCard(item, s, _images, _onOpenDetail);
            card.Margin = new Thickness(6);
            _grid.Children.Add(card);
        }
    }
}

public sealed class SearchView : UserControl
{
    private readonly PrismContainer _container;
    private readonly AsyncImageService _images;
    private readonly Action<MediaItem> _onOpenDetail;
    private readonly Action<string> _onOpenTorrentSearch;

    private readonly TextBox _queryBox = new() { Watermark = "Название фильма, сериала или актёра...", Width = 420 };
    private readonly StackPanel _historyPanel = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly WrapPanel _resultsGrid = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _statusTxt = new() { Opacity = 0.75 };

    public SearchView(
        PrismContainer container,
        AsyncImageService images,
        Action<MediaItem> onOpenDetail,
        Action<string> onOpenTorrentSearch,
        string? initialQuery = null)
    {
        _container = container;
        _images = images;
        _onOpenDetail = onOpenDetail;
        _onOpenTorrentSearch = onOpenTorrentSearch;

        var searchBtn = new Button { Content = "Найти", Classes = { "accent" } };
        searchBtn.Click += (_, _) => _ = RunSearchAsync(_queryBox.Text ?? "");
        _queryBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = RunSearchAsync(_queryBox.Text ?? ""); };

        var torrSearchBtn = new Button { Content = "Искать на трекерах" };
        torrSearchBtn.Click += (_, _) =>
        {
            var q = _queryBox.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(q)) _onOpenTorrentSearch(q);
        };

        var topRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { _queryBox, searchBtn, torrSearchBtn }
        };

        var root = new StackPanel
        {
            Margin = new Thickness(24, 16),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Поиск", FontSize = 22, FontWeight = FontWeight.SemiBold },
                topRow,
                new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _historyPanel },
                _statusTxt,
                _resultsGrid
            }
        };

        Content = new ScrollViewer { Content = root };
        _ = LoadHistoryAsync();
        if (!string.IsNullOrWhiteSpace(initialQuery))
        {
            _queryBox.Text = initialQuery;
            _ = RunSearchAsync(initialQuery);
        }
    }

    private async Task LoadHistoryAsync()
    {
        var hist = await _container.Database.GetSearchHistoryAsync();
        Dispatcher.UIThread.Post(() =>
        {
            _historyPanel.Children.Clear();
            foreach (var h in hist)
            {
                var chip = new Button { Content = h, Padding = new Thickness(10, 4) };
                chip.Click += (_, _) =>
                {
                    _queryBox.Text = h;
                    _ = RunSearchAsync(h);
                };
                _historyPanel.Children.Add(chip);
            }
        });
    }

    public async Task RunSearchAsync(string query)
    {
        var clean = query.Trim();
        if (string.IsNullOrWhiteSpace(clean)) return;
        _statusTxt.Text = "Ищем в TMDB...";
        await _container.Database.AddSearchQueryAsync(clean);
        _ = LoadHistoryAsync();

        var items = await _container.Tmdb.SearchMoviesAndTvAsync(clean);
        var s = _container.SettingsRepo.CurrentSettings;
        Dispatcher.UIThread.Post(() =>
        {
            _resultsGrid.Children.Clear();
            _statusTxt.Text = items.Count == 0 ? "Ничего не найдено" : $"Найдено: {items.Count}";
            foreach (var it in items)
            {
                var c = UiFactory.CreateMediaCard(it, s, _images, _onOpenDetail);
                c.Margin = new Thickness(6);
                _resultsGrid.Children.Add(c);
            }
        });
    }
}
