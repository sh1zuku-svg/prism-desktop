using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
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

    private readonly StackPanel _rowsPanel = new() { Spacing = 22, Margin = new Thickness(24, 16, 24, 36) };
    private readonly ProgressBar _loadingBar = new() { IsIndeterminate = true, Height = 3, Margin = new Thickness(24, 8, 24, 4) };
    private readonly Border _heroHost = new();
    private readonly Action _pluginChangedHandler;

    private IReadOnlyList<ContentRow> _coreRows = Array.Empty<ContentRow>();
    private List<(MediaItem Item, int ProgressPercent)> _continueItems = new();
    private List<MediaItem> _heroItems = new();
    private int _heroIndex;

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
            Spacing = 0,
            Children = { _loadingBar, _heroHost, _rowsPanel }
        };
        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = contentStack
        };

        _pluginChangedHandler = () => Dispatcher.UIThread.Post(ReloadPluginRows);
        _plugins.StateChanged += _pluginChangedHandler;
        DetachedFromVisualTree += (_, _) => _plugins.StateChanged -= _pluginChangedHandler;

        _ = LoadAsync();
    }

    private Button BuildMoodTriggerButton()
    {
        var btn = new Button
        {
            Content = UiFactory.IconButtonContent(UiFactory.Icons.Sparkles, Prism.Core.I18n.L10n.Current.MoodPickerTitle),
            Background = new SolidColorBrush(Color.Parse("#22F5B841")),
            BorderBrush = new SolidColorBrush(Color.Parse("#66F5B841")),
            BorderThickness = new Thickness(1),
            Foreground = new SolidColorBrush(Color.Parse("#F5B841")),
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(18)
        };
        btn.Click += (_, _) => _ = ShowMoodPickerAsync();
        return btn;
    }

    private async Task ShowMoodPickerAsync()
    {
        var owner = TopLevel.GetTopLevel(this);
        var str = Prism.Core.I18n.L10n.Current;
        var selectedPreset = MoodPreset.Adrenaline;
        var selectedTarget = MoodMediaTarget.Any;
        double selectedMinRating = 0;
        var useBookmarks = false;
        var seenIds = new HashSet<int>();
        MediaItem? picked = null;
        var isSpinning = false;

        var presetsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        var typeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var ratingRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var sourceRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var resultHost = new Border();

        var spinBtn = new Button
        {
            Content = UiFactory.IconButtonContent(UiFactory.Icons.Sparkles, str.MoodSpin),
            Classes = { "accent" },
            Padding = new Thickness(16, 8)
        };
        var openBtn = new Button
        {
            Content = Prism.Core.I18n.L10n.T("Открыть", "Відкрити", "Open"),
            Padding = new Thickness(16, 8),
            IsVisible = false
        };

        var dialog = new ContentDialog
        {
            Title = str.MoodPickerTitle,
            CloseButtonText = str.Close
        };

        void RenderControls()
        {
            presetsWrap.Children.Clear();
            foreach (var preset in Enum.GetValues<MoodPreset>())
            {
                var p = preset;
                var btn = new Button
                {
                    Content = MoodPickerService.GetPresetLabel(p),
                    Margin = new Thickness(0, 0, 6, 6),
                    Classes = { "pill-tab" },
                    IsEnabled = !useBookmarks
                };
                if (!useBookmarks && selectedPreset == p) btn.Classes.Add("accent");
                btn.Click += (_, _) =>
                {
                    selectedPreset = p;
                    RenderControls();
                };
                presetsWrap.Children.Add(btn);
            }

            typeRow.Children.Clear();
            var types = new[]
            {
                (MoodMediaTarget.Any, Prism.Core.I18n.L10n.T("Любое", "Будь-яке", "Any")),
                (MoodMediaTarget.Movie, Prism.Core.I18n.L10n.T("Фильмы", "Фільми", "Movies")),
                (MoodMediaTarget.Tv, Prism.Core.I18n.L10n.T("Сериалы", "Серіали", "Series"))
            };
            foreach (var (target, label) in types)
            {
                var t = target;
                var btn = new Button { Content = label, Classes = { "pill-tab" } };
                if (selectedTarget == t) btn.Classes.Add("accent");
                btn.Click += (_, _) =>
                {
                    selectedTarget = t;
                    RenderControls();
                };
                typeRow.Children.Add(btn);
            }

            ratingRow.Children.Clear();
            var ratings = new[]
            {
                (0.0, Prism.Core.I18n.L10n.T("Все", "Усі", "All")),
                (7.0, "7.0+"),
                (7.5, "7.5+"),
                (8.0, "8.0+")
            };
            foreach (var (val, label) in ratings)
            {
                var r = val;
                var btn = new Button
                {
                    Content = label,
                    Classes = { "pill-tab" },
                    IsEnabled = !useBookmarks
                };
                if (!useBookmarks && Math.Abs(selectedMinRating - r) < 0.01) btn.Classes.Add("accent");
                btn.Click += (_, _) =>
                {
                    selectedMinRating = r;
                    RenderControls();
                };
                ratingRow.Children.Add(btn);
            }

            sourceRow.Children.Clear();
            var sources = new[]
            {
                (false, "TMDB"),
                (true, Prism.Core.I18n.L10n.T("Закладки", "Закладки", "Bookmarks"))
            };
            foreach (var (isBm, label) in sources)
            {
                var bm = isBm;
                var btn = new Button { Content = label, Classes = { "pill-tab" } };
                if (useBookmarks == bm) btn.Classes.Add("accent");
                btn.Click += (_, _) =>
                {
                    useBookmarks = bm;
                    RenderControls();
                };
                sourceRow.Children.Add(btn);
            }
        }

        void RenderResult(MediaItem? item, string? message = null)
        {
            if (!string.IsNullOrWhiteSpace(message))
            {
                resultHost.Child = UiFactory.SurfaceCard(new TextBlock
                {
                    Text = message,
                    Opacity = 0.78,
                    TextWrapping = TextWrapping.Wrap
                }, padding: 14);
                openBtn.IsVisible = false;
                return;
            }

            if (item is null)
            {
                resultHost.Child = null;
                openBtn.IsVisible = false;
                return;
            }

            var settings = _container.SettingsRepo.CurrentSettings;
            var posterUrl = TmdbApi.ImageUrl(item.PosterPath, settings.PosterSize, settings);
            var posterImg = new Image
            {
                Width = 104,
                Height = 156,
                Stretch = Stretch.UniformToFill
            };
            _images.Bind(posterImg, posterUrl, 240);

            var posterFrame = new Border
            {
                Width = 104,
                Height = 156,
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Background = new SolidColorBrush(Color.Parse("#181B24")),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = posterImg
            };

            var badges = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    UiFactory.Badge(
                        item.MediaType == MediaType.Tv
                            ? Prism.Core.I18n.L10n.T("СЕРИАЛ", "СЕРІАЛ", "SERIES")
                            : Prism.Core.I18n.L10n.T("ФИЛЬМ", "ФІЛЬМ", "MOVIE"),
                        "#33FFFFFF",
                        "#FFFFFF")
                }
            };
            if (item.VoteAverage > 0.1)
                badges.Children.Add(UiFactory.Badge($"★ {item.VoteAverage:0.0}", "#D911131A", "#F5B841"));
            if (!string.IsNullOrWhiteSpace(item.Year))
                badges.Children.Add(UiFactory.Badge(item.Year, "#28FFFFFF", "#E2E8F0"));

            var details = new StackPanel
            {
                Spacing = 6,
                Margin = new Thickness(14, 0, 0, 0),
                Children =
                {
                    badges,
                    new TextBlock
                    {
                        Text = item.Title,
                        FontSize = 17,
                        FontWeight = FontWeight.Bold,
                        TextWrapping = TextWrapping.Wrap
                    },
                    new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(item.Overview)
                            ? Prism.Core.I18n.L10n.T("Описание отсутствует.", "Опис відсутній.", "No overview available.")
                            : item.Overview,
                        FontSize = 12,
                        Opacity = 0.82,
                        MaxLines = 4,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextWrapping = TextWrapping.Wrap
                    }
                }
            };

            var cardGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            Grid.SetColumn(posterFrame, 0);
            Grid.SetColumn(details, 1);
            cardGrid.Children.Add(posterFrame);
            cardGrid.Children.Add(details);

            resultHost.Child = UiFactory.SurfaceCard(cardGrid, cornerRadius: 12, padding: 12);
            openBtn.IsVisible = true;
        }

        async Task SpinAsync()
        {
            if (isSpinning) return;
            isSpinning = true;
            spinBtn.IsEnabled = false;
            RenderResult(null, Prism.Core.I18n.L10n.T("Подбираем вариант...", "Підбираємо варіант...", "Picking something for you..."));

            try
            {
                MediaItem? next = useBookmarks
                    ? await MoodPickerService.PickRandomFromWatchlistAsync(_container.Database, selectedTarget, seenIds)
                    : await MoodPickerService.PickRandomFromTmdbAsync(_container.Tmdb, selectedPreset, selectedTarget, selectedMinRating, MoodEra.Any, seenIds);

                if (next is null && seenIds.Count > 0)
                {
                    seenIds.Clear();
                    next = useBookmarks
                        ? await MoodPickerService.PickRandomFromWatchlistAsync(_container.Database, selectedTarget)
                        : await MoodPickerService.PickRandomFromTmdbAsync(_container.Tmdb, selectedPreset, selectedTarget, selectedMinRating, MoodEra.Any);
                }

                picked = next;
                if (picked is not null)
                {
                    seenIds.Add(picked.Id);
                    spinBtn.Content = UiFactory.IconButtonContent(UiFactory.Icons.Sparkles, str.MoodSpinAgain);
                    RenderResult(picked);
                }
                else
                {
                    RenderResult(null, Prism.Core.I18n.L10n.T(
                        "Ничего не найдено по заданным критериям. Попробуйте смягчить фильтры.",
                        "Нічого не знайдено за заданими критеріями. Спробуйте змінити фільтри.",
                        "Nothing matched your filters. Try adjusting them."));
                }
            }
            catch
            {
                RenderResult(null, Prism.Core.I18n.L10n.T(
                    "Не удалось загрузить подборку. Проверьте подключение.",
                    "Не вдалося завантажити добірку. Перевірте підключення.",
                    "Failed to load recommendation. Check your connection."));
            }
            finally
            {
                isSpinning = false;
                spinBtn.IsEnabled = true;
            }
        }

        spinBtn.Click += (_, _) => _ = SpinAsync();
        openBtn.Click += (_, _) =>
        {
            if (picked is null) return;
            var item = picked;
            dialog.Hide();
            _onOpenDetail(item);
        };

        RenderControls();

        TextBlock SectionLabel(string text) => new()
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Opacity = 0.72
        };

        var dialogContent = new ScrollViewer
        {
            MaxHeight = 560,
            Content = new StackPanel
            {
                Width = 540,
                Spacing = 10,
                Children =
                {
                    SectionLabel(Prism.Core.I18n.L10n.T("Настроение", "Настрій", "Mood")),
                    presetsWrap,
                    SectionLabel(Prism.Core.I18n.L10n.T("Тип", "Тип", "Type")),
                    typeRow,
                    SectionLabel(Prism.Core.I18n.L10n.T("Минимальный рейтинг", "Мінімальний рейтинг", "Minimum rating")),
                    ratingRow,
                    SectionLabel(Prism.Core.I18n.L10n.T("Источник", "Джерело", "Source")),
                    sourceRow,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Margin = new Thickness(0, 4, 0, 2),
                        Children = { spinBtn, openBtn }
                    },
                    resultHost
                }
            }
        };

        dialog.Content = dialogContent;
        await dialog.ShowAsync(owner);
    }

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

            var continueItems = (await _container.Repository.GetContinueWatchingAsync(12))
                .Select(x => (x.Item, ProgressPercent: Math.Clamp(x.Timeline.Percent, 0, 100)));
            var history = (await _container.Database.GetBookmarksAsync(BookmarkTypes.History))
                .Select(b => (Item: b.ToMediaItem(), ProgressPercent: 0))
                .Take(16);
            _continueItems = continueItems
                .Concat(history)
                .DistinctBy(x => x.Item.Id)
                .Take(16)
                .ToList();
            var continueRow = _continueItems.Select(x => x.Item).ToList();

            var merged = new List<ContentRow>();
            if (continueRow.Count > 0)
                merged.Add(new ContentRow("continue", Prism.Core.I18n.L10n.T("Продолжить просмотр", "Продовжити перегляд", "Continue Watching"), continueRow, HasMore: false));
            merged.AddRange(rows);
            _coreRows = merged;

            _heroItems = rows
                .SelectMany(r => r.Items)
                .Where(m => !string.IsNullOrWhiteSpace(m.BackdropPath) && !string.IsNullOrWhiteSpace(m.Overview))
                .DistinctBy(m => m.Id)
                .Take(6)
                .ToList();
            if (_heroItems.Count == 0)
            {
                var first = rows.FirstOrDefault()?.Items.FirstOrDefault();
                if (first is not null) _heroItems.Add(first);
            }
            _heroIndex = 0;

            Dispatcher.UIThread.Post(() =>
            {
                BuildHero(_heroItems.Count > 0 ? _heroItems[_heroIndex] : null);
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
            _heroHost.Child = new Border
            {
                Margin = new Thickness(24, 14, 24, 0),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 10,
                    Children = { BuildMoodTriggerButton() }
                }
            };
            return;
        }
        var s = _container.SettingsRepo.CurrentSettings;
        var backdropUrl = TmdbApi.ImageUrl(hero.BackdropPath ?? hero.PosterPath, "w1280", s);
        var bgImg = new Image { Height = 368, Stretch = Stretch.UniformToFill, Opacity = 0.85 };
        _images.Bind(bgImg, backdropUrl, 1280);

        var posterUrl = TmdbApi.ImageUrl(hero.PosterPath, "w342", s);
        var posterImg = new Image { Width = 148, Height = 222, Stretch = Stretch.UniformToFill };
        _images.Bind(posterImg, posterUrl, 320);
        var posterCard = new Border
        {
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = new BoxShadows(new BoxShadow
            {
                Blur = 24,
                Spread = 2,
                OffsetX = 0,
                OffsetY = 8,
                Color = Color.FromArgb(145, 0, 0, 0)
            }),
            Child = posterImg
        };

        var openBtn = new Button
        {
            Content = UiFactory.IconButtonContent(
                UiFactory.Icons.Play,
                Prism.Core.I18n.L10n.T("Подробнее / Смотреть", "Докладніше / Дивитися", "Details / Watch")),
            Classes = { "accent" },
            Padding = new Thickness(16, 8)
        };
        openBtn.Click += (_, _) => _onOpenDetail(hero);

        var torrBtn = new Button { Content = Prism.Core.I18n.L10n.Current.WatchTorrents, Padding = new Thickness(14, 8) };
        torrBtn.Click += (_, _) => _onHeroTorrents(hero);

        var dlBtn = new Button
        {
            Content = UiFactory.IconButtonContent(UiFactory.Icons.Download, Prism.Core.I18n.L10n.Current.DownloadSelected),
            Padding = new Thickness(14, 8)
        };
        dlBtn.Click += (_, _) => _onQuickDownload(hero);

        var moodBtn = BuildMoodTriggerButton();

        var badgesRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                UiFactory.Badge(hero.MediaType == MediaType.Tv ? Prism.Core.I18n.L10n.T("СЕРИАЛ", "СЕРІАЛ", "SERIES") : Prism.Core.I18n.L10n.T("ФИЛЬМ", "ФІЛЬМ", "MOVIE"), "#33FFFFFF", "#FFFFFF")
            }
        };
        if (hero.VoteAverage > 0.1)
            badgesRow.Children.Add(UiFactory.Badge($"★ {hero.VoteAverage:0.0}", "#D912141A", "#F5B841"));
        if (!string.IsNullOrWhiteSpace(hero.Year))
            badgesRow.Children.Add(UiFactory.Badge(hero.Year, "#28FFFFFF", "#E2E8F0"));

        var actionButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { openBtn, torrBtn, dlBtn, moodBtn }
        };

        if (_heroItems.Count > 1)
        {
            var prevHero = new Button { Content = UiFactory.VectorIcon(UiFactory.Icons.ChevronLeft, 13), Width = 32, Height = 32, Padding = new Thickness(0) };
            var nextHero = new Button { Content = UiFactory.VectorIcon(UiFactory.Icons.ChevronRight, 13), Width = 32, Height = 32, Padding = new Thickness(0) };
            prevHero.Click += (_, _) =>
            {
                _heroIndex = (_heroIndex - 1 + _heroItems.Count) % _heroItems.Count;
                BuildHero(_heroItems[_heroIndex]);
            };
            nextHero.Click += (_, _) =>
            {
                _heroIndex = (_heroIndex + 1) % _heroItems.Count;
                BuildHero(_heroItems[_heroIndex]);
            };
            actionButtons.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(12, 0, 0, 0), Children = { prevHero, nextHero } });
        }

        var infoStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 10,
            Children =
            {
                badgesRow,
                new TextBlock { Text = hero.Title, FontSize = 28, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2 },
                new TextBlock
                {
                    Text = hero.Overview,
                    MaxLines = 3,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 680,
                    Foreground = new SolidColorBrush(Color.Parse("#DCE3F0")),
                    TextWrapping = TextWrapping.Wrap
                },
                actionButtons
            }
        };

        var fgGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(28, 22),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(posterCard, 0);
        Grid.SetColumn(infoStack, 1);
        infoStack.Margin = new Thickness(24, 0, 0, 0);
        fgGrid.Children.Add(posterCard);
        fgGrid.Children.Add(infoStack);

        var leftScrim = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#F50B0C10"), 0.0),
                    new GradientStop(Color.Parse("#B80B0C10"), 0.48),
                    new GradientStop(Color.Parse("#280B0C10"), 1.0)
                }
            }
        };
        var bottomScrim = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#000B0C10"), 0.0),
                    new GradientStop(Color.Parse("#880B0C10"), 0.62),
                    new GradientStop(Color.Parse("#FF0B0C10"), 1.0)
                }
            }
        };

        _heroHost.Child = new Border
        {
            Margin = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            BorderThickness = new Thickness(0),
            ClipToBounds = true,
            Height = 368,
            Background = new SolidColorBrush(Color.Parse("#0B0C10")),
            Child = new Grid { Children = { bgImg, leftScrim, bottomScrim, fgGrid } }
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
            var ctrl = r.Id == "continue" && _continueItems.Count > 0
                ? UiFactory.BuildWideCarousel(r.Title, _continueItems, s, _images, _onOpenDetail)
                : UiFactory.BuildCarousel(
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

    private readonly ComboBox _catBox = new()
    {
        ItemsSource = new[]
        {
            new LabeledOption<string>("movie", Prism.Core.I18n.L10n.T("Фильмы", "Фільми", "Movies")),
            new LabeledOption<string>("tv", Prism.Core.I18n.L10n.T("Сериалы", "Серіали", "Series")),
            new LabeledOption<string>("multmovie", Prism.Core.I18n.L10n.T("Мультфильмы", "Мультфільми", "Cartoons")),
            new LabeledOption<string>("anime", Prism.Core.I18n.L10n.T("Аниме", "Аніме", "Anime")),
            new LabeledOption<string>("releases", Prism.Core.I18n.L10n.T("Новые релизы CUB", "Нові релізи CUB", "CUB Releases"))
        },
        SelectedIndex = 0,
        Width = 185
    };
    private readonly ComboBox _sortBox = new()
    {
        ItemsSource = new[]
        {
            new LabeledOption<string>("popularity.desc", Prism.Core.I18n.L10n.T("По популярности", "За популярністю", "Most Popular")),
            new LabeledOption<string>("vote_average.desc", Prism.Core.I18n.L10n.T("По рейтингу", "За рейтингом", "Top Rated")),
            new LabeledOption<string>("primary_release_date.desc", Prism.Core.I18n.L10n.T("По дате выхода", "За датою виходу", "Release Date"))
        },
        SelectedIndex = 0,
        Width = 180
    };
    private readonly ComboBox _genreBox = new() { Width = 180 };
    private readonly TextBox _yearFromBox = new() { Watermark = Prism.Core.I18n.L10n.T("Год от", "Рік від", "Year from"), Width = 86 };
    private readonly TextBox _yearToBox = new() { Watermark = Prism.Core.I18n.L10n.T("Год до", "Рік до", "Year to"), Width = 86 };
    private readonly WrapPanel _grid = new() { Orientation = Orientation.Horizontal };
    private readonly Button _loadMoreBtn = new() { Content = Prism.Core.I18n.L10n.T("Загрузить ещё", "Завантажити ще", "Load more"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 28) };
    private readonly ProgressBar _loading = new() { IsIndeterminate = true, Height = 3, IsVisible = false };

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

        var applyBtn = new Button { Content = Prism.Core.I18n.L10n.T("Применить", "Застосувати", "Apply"), Classes = { "accent" } };
        applyBtn.Click += (_, _) => _ = LoadPageAsync(reset: true);
        _catBox.SelectionChanged += (_, _) =>
        {
            var cat = SelectedString(_catBox, "movie");
            PopulateGenres(cat is "tv" or "anime");
            _ = LoadPageAsync(reset: true);
        };
        _sortBox.SelectionChanged += (_, _) => _ = LoadPageAsync(reset: true);
        _genreBox.SelectionChanged += (_, _) => _ = LoadPageAsync(reset: true);
        _loadMoreBtn.Click += (_, _) => _ = LoadPageAsync(reset: false);

        var bar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(24, 16, 24, 6)
        };
        foreach (Control c in new Control[] { _catBox, _genreBox, _sortBox, _yearFromBox, _yearToBox, applyBtn })
        {
            c.Margin = new Thickness(0, 0, 10, 8);
            bar.Children.Add(c);
        }

        var root = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = initialRow?.Title ?? Prism.Core.I18n.L10n.Current.NavCatalog, FontSize = 24, FontWeight = FontWeight.Bold, Margin = new Thickness(24, 18, 24, 0) },
                bar,
                _loading,
                new Border { Margin = new Thickness(20, 4, 20, 0), Child = _grid },
                _loadMoreBtn
            }
        };

        Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = root };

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
        var items = new List<LabeledOption<int>> { new(0, Prism.Core.I18n.L10n.T("Все жанры", "Усі жанри", "All genres")) };
        items.AddRange((isTv ? TmdbApi.TvGenres : TmdbApi.MovieGenres).Select(g => new LabeledOption<int>(g.Id, g.Name)));
        _genreBox.ItemsSource = items;
        _genreBox.SelectedIndex = 0;
    }

    private static string SelectedString(ComboBox cb, string fallback) =>
        (cb.SelectedItem as LabeledOption<string>)?.Value ?? fallback;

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
            var cat = SelectedString(_catBox, "movie");
            IReadOnlyList<MediaItem> list;
            if (cat == "releases")
            {
                list = await _container.Cub.LoadReleasesAsync(_page);
            }
            else
            {
                var gidVal = (_genreBox.SelectedItem as LabeledOption<int>)?.Value ?? 0;
                var gid = gidVal > 0 ? new[] { gidVal } : Array.Empty<int>();
                list = await _container.Tmdb.DiscoverAsync(new DiscoverFilter
                {
                    Category = cat,
                    GenreIds = gid,
                    SortBy = SelectedString(_sortBox, "popularity.desc"),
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
            card.Margin = new Thickness(7);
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

    private readonly TextBox _queryBox = new() { Watermark = Prism.Core.I18n.L10n.T("Название фильма, сериала или актёра...", "Назва фільму, серіалу або актора...", "Movie, series, or actor name..."), Width = 440 };
    private readonly StackPanel _historyPanel = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 14) };
    private readonly WrapPanel _resultsGrid = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _statusTxt = new() { Opacity = 0.78 };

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

        var searchBtn = new Button { Content = Prism.Core.I18n.L10n.T("Найти", "Знайти", "Search"), Classes = { "accent" } };
        searchBtn.Click += (_, _) => _ = RunSearchAsync(_queryBox.Text ?? "");
        _queryBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = RunSearchAsync(_queryBox.Text ?? ""); };

        var torrSearchBtn = new Button { Content = Prism.Core.I18n.L10n.T("Искать на трекерах", "Шукати на трекерах", "Search trackers") };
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
            Margin = new Thickness(24, 18, 24, 32),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = Prism.Core.I18n.L10n.Current.NavSearch, FontSize = 24, FontWeight = FontWeight.Bold },
                topRow,
                new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _historyPanel },
                _statusTxt,
                _resultsGrid
            }
        };

        Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = root };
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
                var chip = new Button { Content = h, Classes = { "pill-tab" } };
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
        _statusTxt.Text = Prism.Core.I18n.L10n.T("Ищем в TMDB...", "Шукаємо в TMDB...", "Searching TMDB...");
        await _container.Database.AddSearchQueryAsync(clean);
        _ = LoadHistoryAsync();

        var items = await _container.Tmdb.SearchMoviesAndTvAsync(clean);
        var s = _container.SettingsRepo.CurrentSettings;
        Dispatcher.UIThread.Post(() =>
        {
            _resultsGrid.Children.Clear();
            _statusTxt.Text = items.Count == 0
                ? Prism.Core.I18n.L10n.T("Ничего не найдено", "Нічого не знайдено", "Nothing found")
                : Prism.Core.I18n.L10n.T($"Найдено: {items.Count}", $"Знайдено: {items.Count}", $"Found: {items.Count}");
            foreach (var it in items)
            {
                var c = UiFactory.CreateMediaCard(it, s, _images, _onOpenDetail);
                c.Margin = new Thickness(7);
                _resultsGrid.Children.Add(c);
            }
        });
    }
}
