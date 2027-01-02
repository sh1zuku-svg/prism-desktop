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
    public static class Icons
    {
        public const string Play = "M8 5.5C8 4.68 8.9 4.18 9.6 4.62L19.8 11.12C20.45 11.53 20.45 12.47 19.8 12.88L9.6 19.38C8.9 19.82 8 19.32 8 18.5V5.5Z";
        public const string Download = "M12 3C12.55 3 13 3.45 13 4V12.59L15.79 9.8C16.18 9.41 16.82 9.41 17.21 9.8C17.6 10.19 17.6 10.82 17.21 11.21L12.71 15.71C12.32 16.1 11.68 16.1 11.29 15.71L6.79 11.21C6.4 10.82 6.4 10.19 6.79 9.8C7.18 9.41 7.82 9.41 8.21 9.8L11 12.59V4C11 3.45 11.45 3 12 3ZM5 18C4.45 18 4 18.45 4 19C4 19.55 4.45 20 5 20H19C19.55 20 20 19.55 20 19C20 18.45 19.55 18 19 18H5Z";
        public const string Sparkles = "M12 2L14.2 8.2L20.5 10.5L14.2 12.8L12 19L9.8 12.8L3.5 10.5L9.8 8.2L12 2ZM19 15L20 17.5L22.5 18.5L20 19.5L19 22L18 19.5L15.5 18.5L18 17.5L19 15ZM5 2L5.8 4.2L8 5L5.8 5.8L5 8L4.2 5.8L2 5L4.2 4.2L5 2Z";
        public const string Back = "M19 11H7.83L12.71 6.12C13.1 5.73 13.1 5.1 12.71 4.71C12.32 4.32 11.69 4.32 11.3 4.71L4.71 11.3C4.32 11.69 4.32 12.32 4.71 12.71L11.3 19.3C11.69 19.69 12.32 19.69 12.71 19.3C13.1 18.91 13.1 18.28 12.71 17.89L7.83 13H19C19.55 13 20 12.55 20 12C20 11.45 19.55 11 19 11Z";
        public const string ChevronLeft = "M15.41 6.41C15.8 6.02 15.8 5.39 15.41 5C15.02 4.61 14.39 4.61 14 5L7.71 11.29C7.32 11.68 7.32 12.31 7.71 12.7L14 19C14.39 19.39 15.02 19.39 15.41 19C15.8 18.61 15.8 17.98 15.41 17.59L9.83 12L15.41 6.41Z";
        public const string ChevronRight = "M8.59 6.41C8.2 6.02 8.2 5.39 8.59 5C8.98 4.61 9.61 4.61 10 5L16.29 11.29C16.68 11.68 16.68 12.31 16.29 12.7L10 19C9.61 19.39 8.98 19.39 8.59 19C8.2 18.61 8.2 17.98 8.59 17.59L14.17 12L8.59 6.41Z";
        public const string Check = "M9.29 16.29L4.7 11.7C4.31 11.31 4.31 10.68 4.7 10.29C5.09 9.9 5.72 9.9 6.11 10.29L10 14.17L17.88 6.29C18.27 5.9 18.9 5.9 19.29 6.29C19.68 6.68 19.68 7.31 19.29 7.7L10.7 16.29C10.32 16.68 9.68 16.68 9.29 16.29Z";
        public const string External = "M14 3C13.45 3 13 3.45 13 4C13 4.55 13.45 5 14 5H17.59L9.29 13.29C8.9 13.68 8.9 14.31 9.29 14.7C9.68 15.09 10.31 15.09 10.7 14.7L19 6.41V10C19 10.55 19.45 11 20 11C20.55 11 21 10.55 21 10V4C21 3.45 20.55 3 20 3H14ZM5 5C3.9 5 3 5.9 3 7V19C3 20.1 3.9 21 5 21H17C18.1 21 19 20.1 19 19V14C19 13.45 18.55 13 18 13C17.45 13 17 13.45 17 14V19H5V7H10C10.55 7 11 6.55 11 6C11 5.45 10.55 5 10 5H5Z";
        public const string Bookmark = "M6 3C4.9 3 4 3.9 4 5V20.2C4 20.99 4.88 21.46 5.54 21.02L12 16.7L18.46 21.02C19.12 21.46 20 20.99 20 20.2V5C20 3.9 19.1 3 18 3H6Z";
        public const string Tv = "M4 4C2.9 4 2 4.9 2 6V16C2 17.1 2.9 18 4 18H9V20H7C6.45 20 6 20.45 6 21C6 21.55 6.45 22 7 22H17C17.55 22 18 21.55 18 21C18 20.45 17.55 20 17 20H15V18H20C21.1 18 22 17.1 22 16V6C22 4.9 21.1 4 20 4H4ZM4 6H20V16H4V6Z";
        public const string Movie = "M4 4C2.9 4 2 4.9 2 6V18C2 19.1 2.9 20 4 20H20C21.1 20 22 19.1 22 18V6C22 4.9 21.1 4 20 4H18L19.5 7H16.5L15 4H13L14.5 7H11.5L10 4H8L9.5 7H6.5L5 4H4ZM4 9H20V18H4V9Z";
        public const string Close = "M18.3 5.71C17.91 5.32 17.28 5.32 16.89 5.71L12 10.59L7.11 5.7C6.72 5.31 6.09 5.31 5.7 5.7C5.31 6.09 5.31 6.72 5.7 7.11L10.59 12L5.7 16.89C5.31 17.28 5.31 17.91 5.7 18.3C6.09 18.69 6.72 18.69 7.11 18.3L12 13.41L16.89 18.3C17.28 18.69 17.91 18.69 18.3 18.3C18.69 17.91 18.69 17.28 18.3 16.89L13.41 12L18.3 7.11C18.68 6.73 18.68 6.09 18.3 5.71Z";
    }

    public static PathIcon VectorIcon(string pathData, double size = 15, IBrush? brush = null)
    {
        var icon = new PathIcon
        {
            Data = Geometry.Parse(pathData),
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (brush is not null)
        {
            icon.Foreground = brush;
        }
        return icon;
    }

    public static StackPanel IconButtonContent(string pathData, string label, double iconSize = 14, double spacing = 7) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = spacing,
        VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            VectorIcon(pathData, iconSize),
            new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center
            }
        }
    };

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

    public static Button CreateWideMediaCard(
        MediaItem item,
        int progressPercent,
        AppSettings settings,
        AsyncImageService images,
        Action<MediaItem> onClick,
        int width = 268)
    {
        var height = Math.Round(width * 9.0 / 16.0);
        var clampedPct = Math.Clamp(progressPercent, 0, 100);

        var img = new Image
        {
            Width = width,
            Height = height,
            Stretch = Stretch.UniformToFill
        };
        var thumbUrl = TmdbApi.ImageUrl(item.BackdropPath ?? item.PosterPath, "w500", settings);
        images.Bind(img, thumbUrl, 500);

        var bottomScrim = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0.25, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#000B0C10"), 0.0),
                    new GradientStop(Color.Parse("#D90B0C10"), 1.0)
                }
            }
        };

        var imgBox = new Grid
        {
            Width = width,
            Height = height,
            ClipToBounds = true,
            Children = { img, bottomScrim }
        };

        if (clampedPct > 0)
        {
            imgBox.Children.Add(new Border
            {
                Child = Badge($"{clampedPct}%", "#D911131A", "#F5B841"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8)
            });
        }
        else if (item.VoteAverage > 0.1)
        {
            imgBox.Children.Add(new Border
            {
                Child = Badge($"★ {item.VoteAverage:0.0}", "#D911131A", "#F5B841"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8)
            });
        }

        imgBox.Children.Add(new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.Parse("#CC0B0C10")),
            BorderBrush = new SolidColorBrush(Color.Parse("#44FFFFFF")),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8, 0, 0, clampedPct > 0 ? 11 : 8),
            Child = VectorIcon(Icons.Play, 11, Brushes.White)
        });

        if (clampedPct > 0)
        {
            var fillWidth = width * (clampedPct / 100.0);
            var track = new Grid
            {
                Height = 3.5,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.Parse("#38FFFFFF")),
                Children =
                {
                    new Border
                    {
                        Height = 3.5,
                        Width = fillWidth,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Background = new SolidColorBrush(Color.Parse("#F5B841"))
                    }
                }
            };
            imgBox.Children.Add(track);
        }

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
            FontSize = 13.5,
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var kindLabel = item.MediaType == MediaType.Tv
            ? Prism.Core.I18n.L10n.T("Сериал", "Серіал", "TV")
            : Prism.Core.I18n.L10n.T("Фильм", "Фільм", "Movie");
        var subText = string.IsNullOrWhiteSpace(item.Year)
            ? kindLabel
            : $"{item.Year} • {kindLabel}";
        if (clampedPct > 0)
            subText = $"{subText} • {clampedPct}%";

        var subBlock = new TextBlock
        {
            Text = subText,
            FontSize = 11.5,
            Opacity = 0.65,
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis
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
        btn.Classes.Add("wide-card");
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
            Margin = new Thickness(0, 2, 0, 10)
        };
        foreach (var item in items)
        {
            rowPanel.Children.Add(CreateMediaCard(item, settings, images, onClick));
        }

        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = rowPanel
        };

        var navChromeBg = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
        var prevBtn = new Button
        {
            Content = VectorIcon(Icons.ChevronLeft, 13),
            Width = 30,
            Height = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Background = navChromeBg
        };
        var nextBtn = new Button
        {
            Content = VectorIcon(Icons.ChevronRight, 13),
            Width = 30,
            Height = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Background = navChromeBg
        };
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

    public static Control BuildWideCarousel(
        string title,
        IReadOnlyList<(MediaItem Item, int ProgressPercent)> items,
        AppSettings settings,
        AsyncImageService images,
        Action<MediaItem> onClick,
        Action? onMore = null)
    {
        var rowPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Margin = new Thickness(0, 2, 0, 10)
        };
        foreach (var (item, progress) in items)
        {
            rowPanel.Children.Add(CreateWideMediaCard(item, progress, settings, images, onClick));
        }

        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = rowPanel
        };

        var navChromeBg = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
        var prevBtn = new Button
        {
            Content = VectorIcon(Icons.ChevronLeft, 13),
            Width = 30,
            Height = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Background = navChromeBg
        };
        var nextBtn = new Button
        {
            Content = VectorIcon(Icons.ChevronRight, 13),
            Width = 30,
            Height = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Background = navChromeBg
        };
        prevBtn.Click += (_, _) => SmoothScrollHorizontal(scroller, Math.Max(0, scroller.Offset.X - 580));
        nextBtn.Click += (_, _) => SmoothScrollHorizontal(scroller, scroller.Offset.X + 580);

        var rightActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { prevBtn, nextBtn }
        };
        if (onMore is not null)
        {
            var moreBtn = new Button { Content = Prism.Core.I18n.L10n.T("Ещё →", "Ще →", "More →"), Padding = new Thickness(12, 4) };
            moreBtn.Click += (_, _) => onMore();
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
