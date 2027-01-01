using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;
using Prism.Desktop.Theming;

namespace Prism.Desktop.Views;

public sealed class PlayerView : UserControl, IDisposable
{
    private static readonly string[] AspectLabels = { "Вписать", "Обрезать", "Растянуть", "16:9" };

    private readonly PrismContainer _container;
    private readonly WindowsSmtcService _smtc;
    private readonly DiscordRpcService _discordRpc;
    private readonly Action _onClose;
    private readonly Action<bool> _onToggleFullscreen;

    private readonly MpvEngine _mpv = new();
    private readonly MpvVideoHost _videoHost = new();
    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _hideControlsTimer;
    private readonly DispatcherTimer _singleClickTimer;

    private PlaybackQueueContext _queue;
    private string _activeUrl;
    private string _activeTitle;

    private readonly Border _topBar;
    private readonly Border _bottomDock;
    private readonly TextBlock _titleTxt = new() { FontWeight = FontWeight.SemiBold, FontSize = 14, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _epBadgeTxt = new() { FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#F5B841")) };
    private readonly Border _epBadge = new() { IsVisible = false, Background = new SolidColorBrush(Color.Parse("#26F5B841")), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _telemetryTxt = new() { Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _posTxt = new() { Text = "00:00", Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MinWidth = 44 };
    private readonly TextBlock _durTxt = new() { Text = "00:00", Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MinWidth = 44, TextAlignment = TextAlignment.Right };
    private readonly TextBlock _volPctTxt = new() { Text = "100%", Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), FontSize = 11, Width = 34, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _statusBadgeTxt = new() { Text = "Загрузка потока...", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#FBBF24")), IsVisible = true, VerticalAlignment = VerticalAlignment.Center };

    private readonly Slider _seekSlider = new() { Minimum = 0, Maximum = 100 };
    private readonly Slider _volumeSlider = new() { Minimum = 0, Maximum = 100, Value = 100, Width = 96 };
    private readonly Button _playPauseBtn = new()
    {
        Content = "⏸",
        Width = 44,
        Height = 44,
        CornerRadius = new CornerRadius(22),
        Padding = new Thickness(0),
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        Focusable = false,
        Classes = { "accent" },
        FontSize = 16
    };
    private readonly Button _muteBtn = new() { Content = "🔊", Focusable = false, Padding = new Thickness(8, 6), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private readonly Button _nextBtn = new() { Content = "⏭", IsVisible = false, Focusable = false, Width = 34, Height = 34, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private readonly Button _prevBtn = new() { Content = "⏮", IsVisible = false, Focusable = false, Width = 34, Height = 34, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private readonly Button _fsBtn = new() { Content = "⛶", Focusable = false, Width = 34, Height = 34, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private readonly Border _missingMpvBanner = new() { IsVisible = false };

    private readonly Action _smtcPlayHandler;
    private readonly Action _smtcPauseHandler;
    private readonly Action _smtcNextHandler;
    private readonly Action _smtcPrevHandler;

    private bool _isDraggingSeek;
    private bool _updatingSliderFromTick;
    private long _seekCooldownUntilMs;
    private bool _isFullscreen;
    private bool _isMuted;
    private int _aspectMode;
    private float _boostDb;
    private double _speed = 1.0;
    private bool _autoAdvanced;
    private int _tickCount;
    private bool _tickBusy;
    private bool _disposed;

    public PlayerView(
        PrismContainer container,
        WindowsSmtcService smtc,
        DiscordRpcService discordRpc,
        string streamUrl,
        string title,
        PlaybackQueueContext queue,
        Action onClose,
        Action<bool> onToggleFullscreen)
    {
        _container = container;
        _smtc = smtc;
        _discordRpc = discordRpc;
        _activeUrl = streamUrl;
        _activeTitle = title;
        _queue = queue;
        _onClose = onClose;
        _onToggleFullscreen = onToggleFullscreen;

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnFileDrop);

        Focusable = true;
        KeyDown += OnPlayerKeyDown;
        PointerMoved += (_, _) => WakeControls();
        AttachedToVisualTree += (_, _) => Focus();

        _seekSlider.Classes.Add("player-seek");
        _epBadge.Child = _epBadgeTxt;
        ToolTip.SetTip(_fsBtn, "Полный экран (F)");

        var rewindStep = Math.Max(5, _container.SettingsRepo.CurrentSettings.RewindSeconds);

        // ---- Top Minimal WMP Header ----
        var backBtn = new Button
        {
            Content = "←  Назад",
            Focusable = false,
            Padding = new Thickness(12, 6),
            Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8)
        };
        backBtn.Click += (_, _) => _onClose();

        var topRightInfo = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _statusBadgeTxt, _telemetryTxt }
        };
        var topLeftInfo = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { backBtn, _epBadge, _titleTxt }
        };
        var topGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(topLeftInfo, 0);
        Grid.SetColumn(topRightInfo, 1);
        topGrid.Children.Add(topLeftInfo);
        topGrid.Children.Add(topRightInfo);

        _topBar = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#0E1017")),
            BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF")),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 7),
            Child = topGrid
        };

        // ---- Left Transport Zone: Flyouts (Tracks, Speed/Boost/Aspect, Download, External) ----
        var tracksBtn = new Button
        {
            Content = "💬 Дорожки",
            Focusable = false,
            Padding = new Thickness(10, 6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8)
        };
        ToolTip.SetTip(tracksBtn, "Аудиодорожки и субтитры");
        tracksBtn.Click += (_, _) => OpenTracksFlyout(tracksBtn);

        var effectsBtn = new Button
        {
            Content = "🎛 Эффекты",
            Focusable = false,
            Padding = new Thickness(10, 6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8)
        };
        ToolTip.SetTip(effectsBtn, "Скорость, усиление звука и формат кадра");
        effectsBtn.Click += (_, _) => OpenEffectsFlyout(effectsBtn);

        var dlBtn = new Button
        {
            Content = "⬇",
            Focusable = false,
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8)
        };
        ToolTip.SetTip(dlBtn, "Скачать в менеджер загрузок");
        dlBtn.Click += async (_, _) =>
        {
            var cur = CurrentItem();
            await _container.DownloadManager.EnqueueAsync(new DownloadRequest(
                cur.StreamUrl,
                cur.Title,
                SourceType: string.IsNullOrWhiteSpace(_queue.TorrHash) ? "ONLINE" : "TORRENT",
                CardId: _queue.CardId,
                MediaType: _queue.MediaType,
                Season: cur.Season,
                Episode: cur.Episode,
                PosterPath: _queue.PosterPath,
                TorrHash: _queue.TorrHash,
                TorrFileId: cur.FileIndex));
            await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Загрузки", $"Добавлено: {cur.Title}");
        };

        var extBtn = new Button
        {
            Content = "↗",
            Focusable = false,
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8)
        };
        ToolTip.SetTip(extBtn, "Открыть во внешнем плеере");
        extBtn.Click += (_, _) => OpenExternal();

        // ---- Center Transport Zone (Windows 11 Media Player Hero Cluster) ----
        var rwBtn = new Button
        {
            Content = $"↺{rewindStep}",
            Focusable = false,
            Padding = new Thickness(8, 6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            FontSize = 12
        };
        rwBtn.Click += (_, _) => SeekWithCooldown(-rewindStep, relative: true);

        var ffBtn = new Button
        {
            Content = $"{rewindStep}↻",
            Focusable = false,
            Padding = new Thickness(8, 6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            FontSize = 12
        };
        ffBtn.Click += (_, _) => SeekWithCooldown(rewindStep, relative: true);

        var skipBtn = new Button
        {
            Content = "+85с",
            Focusable = false,
            Padding = new Thickness(9, 5),
            Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            FontSize = 11
        };
        ToolTip.SetTip(skipBtn, "Пропустить заставку (+85с)");
        skipBtn.Click += (_, _) => SeekWithCooldown(85, relative: true);

        _playPauseBtn.Click += (_, _) => _mpv.TogglePause();
        _prevBtn.Click += (_, _) => SwitchToEpisode(_queue.CurrentIndex - 1);
        _nextBtn.Click += (_, _) => SwitchToEpisode(_queue.CurrentIndex + 1);
        _fsBtn.Click += (_, _) => ToggleFullscreen();

        _muteBtn.Click += (_, _) =>
        {
            _isMuted = !_isMuted;
            _mpv.SetMute(_isMuted);
            _muteBtn.Content = _isMuted ? "🔇" : "🔊";
        };
        _volumeSlider.ValueChanged += (_, e) =>
        {
            var vol = (int)e.NewValue;
            _mpv.SetVolume(vol);
            _volPctTxt.Text = $"{vol}%";
        };

        // Seek slider interaction: supports both dragging and track-clicking reliably without snap-back
        _seekSlider.AddHandler(PointerPressedEvent, (_, _) => _isDraggingSeek = true, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _seekSlider.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _isDraggingSeek = false;
            SeekWithCooldown(_seekSlider.Value, relative: false);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _seekSlider.ValueChanged += (_, e) =>
        {
            if (_updatingSliderFromTick) return;
            _posTxt.Text = Fmt(e.NewValue);
            if (!_isDraggingSeek)
                SeekWithCooldown(e.NewValue, relative: false);
        };

        // Missing libmpv-2.dll helper banner
        var openExtFallbackBtn = new Button { Content = "Открыть во внешнем плеере", Classes = { "accent" } };
        openExtFallbackBtn.Click += (_, _) => OpenExternal();
        var openBinBtn = new Button { Content = "Открыть папку модуля" };
        openBinBtn.Click += (_, _) =>
        {
            Directory.CreateDirectory(MpvLibraryLocator.LocalBinDir);
            UiFactory.OpenInExplorer(MpvLibraryLocator.LocalBinDir);
        };
        _missingMpvBanner.Background = new SolidColorBrush(Color.Parse("#EE161922"));
        _missingMpvBanner.BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF"));
        _missingMpvBanner.BorderThickness = new Thickness(1);
        _missingMpvBanner.CornerRadius = new CornerRadius(12);
        _missingMpvBanner.Padding = new Thickness(24);
        _missingMpvBanner.HorizontalAlignment = HorizontalAlignment.Center;
        _missingMpvBanner.VerticalAlignment = VerticalAlignment.Center;
        _missingMpvBanner.Child = new StackPanel
        {
            Spacing = 12,
            MaxWidth = 500,
            Children =
            {
                new TextBlock { Text = "Не найден встроенный модуль libmpv-2.dll", FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                new TextBlock
                {
                    Text = $"Поместите libmpv-2.dll рядом с PrismDesktop.exe или в {MpvLibraryLocator.LocalBinDir}, либо используйте внешний плеер (VLC / PotPlayer / MPC-HC).",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brushes.LightGray
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { openExtFallbackBtn, openBinBtn } }
            }
        };

        // ---- Windows 11 Media Player Bottom Dock ----
        var seekRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };
        Grid.SetColumn(_posTxt, 0);
        Grid.SetColumn(_seekSlider, 1);
        Grid.SetColumn(_durTxt, 2);
        _seekSlider.Margin = new Thickness(12, 0);
        seekRow.Children.Add(_posTxt);
        seekRow.Children.Add(_seekSlider);
        seekRow.Children.Add(_durTxt);

        var leftZone = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { tracksBtn, effectsBtn, dlBtn, extBtn }
        };
        var centerZone = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { _prevBtn, rwBtn, _playPauseBtn, ffBtn, _nextBtn, skipBtn }
        };
        var rightZone = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _muteBtn, _volumeSlider, _volPctTxt, _fsBtn }
        };

        var transportGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,*")
        };
        Grid.SetColumn(leftZone, 0);
        Grid.SetColumn(centerZone, 1);
        Grid.SetColumn(rightZone, 2);
        transportGrid.Children.Add(leftZone);
        transportGrid.Children.Add(centerZone);
        transportGrid.Children.Add(rightZone);

        _bottomDock = new Border
        {
            Margin = new Thickness(14, 6, 14, 12),
            Padding = new Thickness(18, 10, 18, 12),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.Parse("#181B24")),
            BorderBrush = new SolidColorBrush(Color.Parse("#2BFFFFFF")),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { seekRow, transportGrid }
            }
        };

        // ---- Pure Black Video Stage (Avalonia receives 100% of clicks/double-clicks/wheel/drop!) ----
        var videoStage = new Grid
        {
            Background = Brushes.Black,
            Children = { _videoHost, _missingMpvBanner }
        };

        _singleClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _singleClickTimer.Tick += (_, _) =>
        {
            _singleClickTimer.Stop();
            _mpv.TogglePause();
        };
        videoStage.PointerPressed += (_, e) =>
        {
            Focus();
            WakeControls();
            if (!e.GetCurrentPoint(videoStage).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount >= 2)
            {
                _singleClickTimer.Stop();
                ToggleFullscreen();
            }
            else
            {
                _singleClickTimer.Stop();
                _singleClickTimer.Start();
            }
        };
        videoStage.PointerWheelChanged += OnPlayerWheel;

        _videoHost.HandleCreated += hwnd =>
        {
            var hw = _container.SettingsRepo.CurrentSettings.HardwareDecoding;
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                if (_mpv.Initialize(hwnd, hw))
                {
                    LoadCurrentEpisode();
                }
                else
                {
                    _statusBadgeTxt.Text = "libmpv не найден";
                    _missingMpvBanner.IsVisible = true;
                }
            });
        };

        var playerGrid = new Grid
        {
            Background = new SolidColorBrush(Color.Parse("#08090D")),
            RowDefinitions = new RowDefinitions("Auto,*,Auto")
        };
        Grid.SetRow(_topBar, 0);
        Grid.SetRow(videoStage, 1);
        Grid.SetRow(_bottomDock, 2);
        playerGrid.Children.Add(_topBar);
        playerGrid.Children.Add(videoStage);
        playerGrid.Children.Add(_bottomDock);

        Content = playerGrid;

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _tickTimer.Tick += OnTick;
        _tickTimer.Start();

        _hideControlsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _hideControlsTimer.Tick += (_, _) =>
        {
            if (_isFullscreen && !_isDraggingSeek)
            {
                _topBar.IsVisible = false;
                _bottomDock.IsVisible = false;
            }
            _hideControlsTimer.Stop();
        };

        _smtcPlayHandler = () => Dispatcher.UIThread.Post(() => _mpv.SetPaused(false));
        _smtcPauseHandler = () => Dispatcher.UIThread.Post(() => _mpv.SetPaused(true));
        _smtcNextHandler = () => Dispatcher.UIThread.Post(() => SwitchToEpisode(_queue.CurrentIndex + 1));
        _smtcPrevHandler = () => Dispatcher.UIThread.Post(() => SwitchToEpisode(_queue.CurrentIndex - 1));

        _smtc.PlayRequested += _smtcPlayHandler;
        _smtc.PauseRequested += _smtcPauseHandler;
        _smtc.NextRequested += _smtcNextHandler;
        _smtc.PreviousRequested += _smtcPrevHandler;
    }

    private void SeekWithCooldown(double seconds, bool relative)
    {
        _seekCooldownUntilMs = Environment.TickCount64 + 900;
        if (relative)
            _mpv.SeekRelative(seconds);
        else
            _mpv.SeekAbsolute(seconds);
    }

    private void OpenTracksFlyout(Control anchor)
    {
        var flyout = new Flyout { Placement = PlacementMode.Top };
        var panel = new StackPanel { Spacing = 8, Width = 340 };

        void Rebuild()
        {
            panel.Children.Clear();
            var tracks = _mpv.GetTracks();
            panel.Children.Add(new TextBlock { Text = "Аудиодорожки", FontWeight = FontWeight.SemiBold, FontSize = 13 });
            var audio = tracks.Where(t => t.Type == "audio").ToList();
            if (audio.Count == 0) panel.Children.Add(new TextBlock { Text = "Не обнаружено", Opacity = 0.65, FontSize = 12 });
            foreach (var a in audio)
            {
                var label = $"{(a.Selected ? "✓  " : "     ")}#{a.Id} {(string.IsNullOrWhiteSpace(a.Title) ? "Дорожка" : a.Title)} [{a.Lang} {a.Codec}]";
                var btn = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
                if (a.Selected) btn.Classes.Add("accent");
                var id = a.Id;
                btn.Click += (_, _) =>
                {
                    _mpv.SetAudioTrack(id);
                    flyout.Hide();
                };
                panel.Children.Add(btn);
            }

            panel.Children.Add(UiFactory.Divider());
            panel.Children.Add(new TextBlock { Text = "Субтитры", FontWeight = FontWeight.SemiBold, FontSize = 13 });
            var offBtn = new Button { Content = "Отключить субтитры", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
            offBtn.Click += (_, _) => { _mpv.SetSubtitleTrack(0); flyout.Hide(); };
            panel.Children.Add(offBtn);

            foreach (var sub in tracks.Where(t => t.Type == "sub"))
            {
                var label = $"{(sub.Selected ? "✓  " : "     ")}#{sub.Id} {(string.IsNullOrWhiteSpace(sub.Title) ? "Субтитры" : sub.Title)} [{sub.Lang} {sub.Codec}]";
                var btn = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
                if (sub.Selected) btn.Classes.Add("accent");
                var id = sub.Id;
                btn.Click += (_, _) => { _mpv.SetSubtitleTrack(id); flyout.Hide(); };
                panel.Children.Add(btn);
            }

            var loadSubBtn = new Button { Content = "📂 Загрузить .srt / .ass / .vtt...", HorizontalAlignment = HorizontalAlignment.Stretch, Classes = { "accent" }, Margin = new Thickness(0, 4, 0, 0) };
            loadSubBtn.Click += async (_, _) =>
            {
                flyout.Hide();
                var top = TopLevel.GetTopLevel(this);
                if (top is null) return;
                var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Выберите файл субтитров" });
                if (picked.Count > 0) _mpv.AddExternalSubtitle(picked[0].Path.LocalPath);
            };
            panel.Children.Add(loadSubBtn);
        }

        Rebuild();
        flyout.Content = new ScrollViewer { MaxHeight = 380, Content = panel };
        flyout.ShowAt(anchor);
    }

    private void OpenEffectsFlyout(Control anchor)
    {
        var flyout = new Flyout { Placement = PlacementMode.Top };
        var panel = new StackPanel { Spacing = 10, Width = 300 };

        panel.Children.Add(new TextBlock { Text = "Скорость воспроизведения", FontWeight = FontWeight.SemiBold, FontSize = 13 });
        var speedWrap = new WrapPanel();
        foreach (var sp in new[] { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 })
        {
            var b = new Button { Content = $"{sp:0.##}x", Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 5) };
            if (Math.Abs(_speed - sp) < 0.01) b.Classes.Add("accent");
            var val = sp;
            b.Click += (_, _) => { _speed = val; _mpv.SetSpeed(val); flyout.Hide(); };
            speedWrap.Children.Add(b);
        }
        panel.Children.Add(speedWrap);

        panel.Children.Add(UiFactory.Divider());
        panel.Children.Add(new TextBlock { Text = "Усиление звука (чистый PCM)", FontWeight = FontWeight.SemiBold, FontSize = 13 });
        var boostWrap = new WrapPanel();
        foreach (var (db, lbl) in new[] { (0f, "Выкл"), (3f, "+3 dB"), (6f, "+6 dB"), (9f, "+9 dB"), (12f, "+12 dB") })
        {
            var b = new Button { Content = lbl, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 5) };
            if (Math.Abs(_boostDb - db) < 0.1f) b.Classes.Add("accent");
            var v = db;
            b.Click += (_, _) => { _boostDb = v; _mpv.SetAudioBoostDb(v); flyout.Hide(); };
            boostWrap.Children.Add(b);
        }
        panel.Children.Add(boostWrap);

        panel.Children.Add(UiFactory.Divider());
        panel.Children.Add(new TextBlock { Text = "Масштаб кадра", FontWeight = FontWeight.SemiBold, FontSize = 13 });
        var aspWrap = new WrapPanel();
        for (var i = 0; i < AspectLabels.Length; i++)
        {
            var idx = i;
            var b = new Button { Content = AspectLabels[i], Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 5) };
            if (_aspectMode == idx) b.Classes.Add("accent");
            b.Click += (_, _) => { _aspectMode = idx; _mpv.SetAspectMode(idx); flyout.Hide(); };
            aspWrap.Children.Add(b);
        }
        panel.Children.Add(aspWrap);

        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }

    private void WakeControls()
    {
        if (!_topBar.IsVisible) _topBar.IsVisible = true;
        if (!_bottomDock.IsVisible) _bottomDock.IsVisible = true;
        if (_isFullscreen)
        {
            _hideControlsTimer.Stop();
            _hideControlsTimer.Start();
        }
    }

    private PlaybackEpisodeItem CurrentItem()
    {
        var list = _queue.Items;
        if (list is not null && _queue.CurrentIndex >= 0 && _queue.CurrentIndex < list.Count)
            return list[_queue.CurrentIndex];
        return new PlaybackEpisodeItem(_activeTitle, _activeUrl);
    }

    private void LoadCurrentEpisode()
    {
        var cur = CurrentItem();
        _activeUrl = cur.StreamUrl;
        _activeTitle = cur.Title;
        _autoAdvanced = false;
        _titleTxt.Text = cur.Title;
        _statusBadgeTxt.Text = "Буферизация...";
        _statusBadgeTxt.IsVisible = true;
        _prevBtn.IsVisible = _queue.Items is { Count: > 1 } && _queue.CurrentIndex > 0;
        _nextBtn.IsVisible = _queue.Items is { Count: > 1 } && _queue.CurrentIndex + 1 < _queue.Items.Count;

        var epLabel = cur.Season > 0 && cur.Episode > 0 ? $"S{cur.Season:00}E{cur.Episode:00}" : "";
        _epBadgeTxt.Text = epLabel;
        _epBadge.IsVisible = !string.IsNullOrWhiteSpace(epLabel);

        _ = Task.Run(() =>
        {
            _mpv.LoadFile(cur.StreamUrl);
            _mpv.SetAudioBoostDb(_boostDb);
            _mpv.SetSpeed(_speed);
        });

        _smtc.UpdateNowPlaying(cur.Title, epLabel, true);
        _discordRpc.SetWatching(cur.Title, epLabel);

        _ = RestoreTimelineIfSavedAsync(cur);
    }

    private async Task RestoreTimelineIfSavedAsync(PlaybackEpisodeItem cur)
    {
        if (_queue.CardId <= 0) return;
        var key = PrismRepository.TimelineKey(_queue.CardId, _queue.MediaType, cur.Season, cur.Episode);
        var saved = await _container.Database.GetTimelineAsync(key);
        if (saved is not null && saved.PositionMs > 10_000 && saved.Percent < 95 &&
            _container.SettingsRepo.CurrentSettings.ResumeMode == ResumeMode.Continue)
        {
            await Task.Delay(900);
            if (!_disposed) SeekWithCooldown(saved.PositionMs / 1000.0, relative: false);
        }
    }

    private void SwitchToEpisode(int newIndex)
    {
        var list = _queue.Items;
        if (list is null || newIndex < 0 || newIndex >= list.Count) return;
        SaveCurrentTimeline();
        _queue = _queue with { CurrentIndex = newIndex };
        LoadCurrentEpisode();
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_disposed || _tickBusy || !_mpv.IsInitialized) return;
        _tickBusy = true;
        try
        {
            var state = await Task.Run(() => _mpv.ReadState());
            if (_disposed) return;

            var (pos, dur, paused, buffering, eof) = state;
            _playPauseBtn.Content = paused ? "▶" : "⏸";

            if (dur > 0)
            {
                _statusBadgeTxt.IsVisible = buffering;
                if (buffering) _statusBadgeTxt.Text = "Буферизация...";

                _updatingSliderFromTick = true;
                try
                {
                    _seekSlider.Maximum = dur;
                    if (!_isDraggingSeek && Environment.TickCount64 > _seekCooldownUntilMs)
                    {
                        _seekSlider.Value = Math.Clamp(pos, 0, dur);
                        _posTxt.Text = Fmt(pos);
                    }
                    _durTxt.Text = Fmt(dur);
                }
                finally
                {
                    _updatingSliderFromTick = false;
                }
            }
            else if (buffering)
            {
                _statusBadgeTxt.IsVisible = true;
                _statusBadgeTxt.Text = "Открытие потока...";
            }

            _tickCount++;
            if (_tickCount % 10 == 0 && dur > 0) SaveCurrentTimeline(pos, dur);

            if (!string.IsNullOrWhiteSpace(_queue.TorrHash) && (buffering || _tickCount % 4 == 0))
            {
                var st = await _container.TorrServer.GetLiveStatsAsync(_queue.TorrHash);
                if (st is not null && !_disposed)
                {
                    _telemetryTxt.Text = $"↓ {TorrentTitleParser.FormatBytes(st.DownloadSpeedBytesPerSec)}/с • Буфер {st.PreloadPercent}% • Пиры {st.ActivePeers}/{st.TotalPeers}";
                }
            }

            if (eof && !_autoAdvanced && _container.SettingsRepo.CurrentSettings.AutoPlayNextEpisode &&
                _queue.Items is not null && _queue.CurrentIndex + 1 < _queue.Items.Count)
            {
                _autoAdvanced = true;
                SwitchToEpisode(_queue.CurrentIndex + 1);
            }
        }
        finally
        {
            _tickBusy = false;
        }
    }

    private void SaveCurrentTimeline(double? posOpt = null, double? durOpt = null)
    {
        if (_queue.CardId <= 0) return;
        var (p, d, _, _, _) = posOpt is not null && durOpt is not null
            ? (posOpt.Value, durOpt.Value, false, false, false)
            : _mpv.ReadState();
        if (d <= 0) return;
        var cur = CurrentItem();
        _ = _container.Repository.SaveTimelineAsync(_queue.CardId, _queue.MediaType, cur.Season, cur.Episode, (long)(p * 1000), (long)(d * 1000));
    }

    private void OnFileDrop(object? sender, DragEventArgs e)
    {
        var files = e.Data.GetFiles();
        if (files is null) return;
        foreach (var f in files)
        {
            var ext = Path.GetExtension(f.Name).ToLowerInvariant();
            if (ext is ".srt" or ".ass" or ".ssa" or ".vtt")
            {
                _mpv.AddExternalSubtitle(f.Path.LocalPath);
                break;
            }
        }
    }

    private void OnPlayerKeyDown(object? sender, KeyEventArgs e)
    {
        WakeControls();
        var step = Math.Max(5, _container.SettingsRepo.CurrentSettings.RewindSeconds);
        switch (e.Key)
        {
            case Key.Space: case Key.K: _mpv.TogglePause(); e.Handled = true; break;
            case Key.Left: SeekWithCooldown(-step, relative: true); e.Handled = true; break;
            case Key.Right: SeekWithCooldown(step, relative: true); e.Handled = true; break;
            case Key.Up: _volumeSlider.Value = Math.Min(100, _volumeSlider.Value + 5); e.Handled = true; break;
            case Key.Down: _volumeSlider.Value = Math.Max(0, _volumeSlider.Value - 5); e.Handled = true; break;
            case Key.M:
                _isMuted = !_isMuted;
                _mpv.SetMute(_isMuted);
                _muteBtn.Content = _isMuted ? "🔇" : "🔊";
                e.Handled = true;
                break;
            case Key.F: case Key.F11: ToggleFullscreen(); e.Handled = true; break;
            case Key.H:
                var vis = !_topBar.IsVisible;
                _topBar.IsVisible = vis;
                _bottomDock.IsVisible = vis;
                e.Handled = true;
                break;
            case Key.OemOpenBrackets:
                _speed = Math.Max(0.25, Math.Round(_speed - 0.25, 2));
                _mpv.SetSpeed(_speed);
                e.Handled = true;
                break;
            case Key.OemCloseBrackets:
                _speed = Math.Min(3.0, Math.Round(_speed + 0.25, 2));
                _mpv.SetSpeed(_speed);
                e.Handled = true;
                break;
            case Key.N: SwitchToEpisode(_queue.CurrentIndex + 1); e.Handled = true; break;
            case Key.P: SwitchToEpisode(_queue.CurrentIndex - 1); e.Handled = true; break;
            case Key.Escape:
                if (_isFullscreen) ToggleFullscreen(); else _onClose();
                e.Handled = true;
                break;
        }
    }

    private void OnPlayerWheel(object? sender, PointerWheelEventArgs e)
    {
        _volumeSlider.Value = Math.Clamp(_volumeSlider.Value + e.Delta.Y * 5, 0, 100);
        WakeControls();
    }

    private void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        _fsBtn.Content = _isFullscreen ? "🗗" : "⛶";
        ToolTip.SetTip(_fsBtn, _isFullscreen ? "Выйти из полного экрана (F)" : "Полный экран (F)");
        _onToggleFullscreen(_isFullscreen);
        if (_isFullscreen)
        {
            WakeControls();
        }
        else
        {
            _hideControlsTimer.Stop();
            _topBar.IsVisible = true;
            _bottomDock.IsVisible = true;
        }
    }

    private void OpenExternal()
    {
        var exe = _container.SettingsRepo.CurrentSettings.ExternalPlayerPath;
        try
        {
            if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
                Process.Start(new ProcessStartInfo(exe, $"\"{_activeUrl}\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo(_activeUrl) { UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private static string Fmt(double sec)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, sec));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tickTimer.Stop();
        _hideControlsTimer.Stop();
        _singleClickTimer.Stop();
        _smtc.PlayRequested -= _smtcPlayHandler;
        _smtc.PauseRequested -= _smtcPauseHandler;
        _smtc.NextRequested -= _smtcNextHandler;
        _smtc.PreviousRequested -= _smtcPrevHandler;
        SaveCurrentTimeline();
        if (_isFullscreen) _onToggleFullscreen(false);
        _smtc.Clear();
        _discordRpc.SetBrowsing();
        _mpv.Dispose();
    }
}

public sealed class SettingsView : UserControl
{
    private readonly PrismContainer _container;
    private readonly Action _onThemeChanged;
    private readonly Action<UpdateCheckResult> _onShowUpdateDialog;
    private readonly AsyncImageService? _images;

    public SettingsView(
        PrismContainer container,
        Action onThemeChanged,
        Action<UpdateCheckResult> onShowUpdateDialog,
        AsyncImageService? images = null)
    {
        _container = container;
        _onThemeChanged = onThemeChanged;
        _onShowUpdateDialog = onShowUpdateDialog;
        _images = images;

        var s = _container.SettingsRepo.CurrentSettings;
        var root = new StackPanel { Margin = new Thickness(28, 20, 28, 36), Spacing = 18, MaxWidth = 920 };

        root.Children.Add(new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Настройки", FontSize = 26, FontWeight = FontWeight.Bold },
                new TextBlock
                {
                    Text = WindowsThemeManager.IsWindows11
                        ? "Обнаружена Windows 11 (поддерживается Mica и скруглённые углы)"
                        : "Обнаружена Windows 10 (используется Acrylic Fluent)",
                    FontSize = 12,
                    Opacity = 0.72
                }
            }
        });

        // ---- 1. Appearance & Catalog ----
        var styleOpts = new[]
        {
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.AutoOs, "Авто (под стиль Windows)"),
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.Windows11, "Windows 11 (Mica)"),
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.Windows10, "Windows 10 (Acrylic)"),
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.PrismCinema, "Prism Cinema (Тёмная)")
        };
        var styleBox = MakeCombo(styleOpts, x => x.Value == s.VisualStyle, 250);
        styleBox.SelectionChanged += (_, _) =>
        {
            if (styleBox.SelectedItem is LabeledOption<DesktopVisualStyle> v)
            {
                _container.SettingsRepo.UpdateSettings(x => x with { VisualStyle = v.Value });
                _onThemeChanged();
            }
        };

        var themeOpts = new[]
        {
            new LabeledOption<ThemeMode>(ThemeMode.System, "Как в Windows"),
            new LabeledOption<ThemeMode>(ThemeMode.Dark, "Тёмная"),
            new LabeledOption<ThemeMode>(ThemeMode.Light, "Светлая")
        };
        var themeBox = MakeCombo(themeOpts, x => x.Value == s.ThemeMode, 200);
        themeBox.SelectionChanged += (_, _) =>
        {
            if (themeBox.SelectedItem is LabeledOption<ThemeMode> m)
            {
                _container.SettingsRepo.UpdateSettings(x => x with { ThemeMode = m.Value });
                _onThemeChanged();
            }
        };

        var accentOpts = new[]
        {
            new LabeledOption<AccentPalette>(AccentPalette.SystemWindows, "Системный цвет Windows"),
            new LabeledOption<AccentPalette>(AccentPalette.PrismGold, "Золотой Prism"),
            new LabeledOption<AccentPalette>(AccentPalette.CinemaCrimson, "Кино-красный"),
            new LabeledOption<AccentPalette>(AccentPalette.OceanBlue, "Океанский синий"),
            new LabeledOption<AccentPalette>(AccentPalette.Emerald, "Изумрудный"),
            new LabeledOption<AccentPalette>(AccentPalette.Violet, "Фиолетовый")
        };
        var accentBox = MakeCombo(accentOpts, x => x.Value == s.AccentPalette, 220);
        accentBox.SelectionChanged += (_, _) =>
        {
            if (accentBox.SelectedItem is LabeledOption<AccentPalette> a)
            {
                _container.SettingsRepo.UpdateSettings(x => x with { AccentPalette = a.Value });
                _onThemeChanged();
            }
        };

        var langOpts = new[]
        {
            new LabeledOption<string>("ru", "Русский"),
            new LabeledOption<string>("uk", "Українська"),
            new LabeledOption<string>("en", "English")
        };
        var langBox = MakeCombo(langOpts, x => x.Value == s.AppLanguage, 160);
        langBox.SelectionChanged += (_, _) =>
        {
            if (langBox.SelectedItem is LabeledOption<string> l)
                _container.SettingsRepo.UpdateSettings(x => x with { AppLanguage = l.Value, TmdbLanguage = l.Value });
        };

        var sourceOpts = new[]
        {
            new LabeledOption<string>("tmdb", "TMDB (основной)"),
            new LabeledOption<string>("cub", "CUB.watch")
        };
        var sourceBox = MakeCombo(sourceOpts, x => x.Value == s.CatalogSource, 180);
        sourceBox.SelectionChanged += (_, _) =>
        {
            if (sourceBox.SelectedItem is LabeledOption<string> src)
                _container.SettingsRepo.UpdateSettings(x => x with { CatalogSource = src.Value });
        };

        var qualitySw = new ToggleSwitch { IsChecked = s.ShowCardQuality, OnContent = "Вкл", OffContent = "Выкл" };
        qualitySw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ShowCardQuality = qualitySw.IsChecked == true });

        var reactSw = new ToggleSwitch { IsChecked = s.ShowCardReactions, OnContent = "Вкл", OffContent = "Выкл" };
        reactSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ShowCardReactions = reactSw.IsChecked == true });

        root.Children.Add(SectionHeader("🎨", "Оформление и каталог"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow("Стиль окна", "Переключение между Windows 11 Mica, Windows 10 Acrylic и Prism Cinema", styleBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Тема оформления", "Тёмная, светлая или следование системным настройкам", themeBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Цветовой акцент", "Цвет активных кнопок и выделений интерфейса", accentBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Язык каталога и описаний", "Влияет на названия фильмов и постеры TMDB", langBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Источник главной ленты", "Откуда загружать подборки на главном экране", sourceBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Бейджи качества на карточках", "Показывать 4K / HDR / BDRip поверх постеров", qualitySw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Реакции и комментарии CUB", "Блок отзывов пользователей на странице фильма", reactSw)
            }
        }));

        // ---- 2. TorrServer ----
        var embeddedSw = new ToggleSwitch { IsChecked = s.UseEmbeddedTorrServer, OnContent = "Вкл", OffContent = "Выкл" };
        var autoTorrSw = new ToggleSwitch { IsChecked = s.AutoStartEmbeddedTorrServer, OnContent = "Вкл", OffContent = "Выкл" };
        var preloadSw = new ToggleSwitch { IsChecked = s.TorrserverPreload, OnContent = "Вкл", OffContent = "Выкл" };
        var portBox = new TextBox { Text = s.EmbeddedTorrServerPort.ToString(), Width = 96 };
        var torrStatusTxt = new TextBlock
        {
            Text = _container.TorrServerProcess.IsRunning ? "● Работает" : (_container.TorrServerProcess.IsBinaryInstalled ? "Установлен (остановлен)" : "Не установлен"),
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.85
        };
        var installTorrBtn = new Button
        {
            Content = _container.TorrServerProcess.IsRunning ? "Остановить" : "Установить и запустить",
            Classes = { "accent" }
        };
        var extTorrBox = new TextBox { Watermark = "http://192.168.1.10:8090", Text = s.TorrserverUrl, Width = 280 };
        var torrLoginBox = new TextBox { Watermark = "Логин (опц.)", Text = s.TorrserverLogin, Width = 135 };
        var torrPassBox = new TextBox { Watermark = "Пароль", PasswordChar = '•', Text = s.TorrserverPassword, Width = 135 };

        embeddedSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { UseEmbeddedTorrServer = embeddedSw.IsChecked == true });
        autoTorrSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { AutoStartEmbeddedTorrServer = autoTorrSw.IsChecked == true });
        preloadSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TorrserverPreload = preloadSw.IsChecked == true });
        portBox.TextChanged += (_, _) =>
        {
            if (int.TryParse(portBox.Text, out var p) && p is >= 1024 and <= 65535)
                _container.SettingsRepo.UpdateSettings(x => x with { EmbeddedTorrServerPort = p });
        };
        extTorrBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TorrserverUrl = extTorrBox.Text ?? "" });
        torrLoginBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TorrserverLogin = torrLoginBox.Text ?? "", TorrserverAuthEnabled = !string.IsNullOrWhiteSpace(torrLoginBox.Text) });
        torrPassBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TorrserverPassword = torrPassBox.Text ?? "" });

        installTorrBtn.Click += async (_, _) =>
        {
            if (_container.TorrServerProcess.IsRunning)
            {
                _container.TorrServerProcess.Stop();
                torrStatusTxt.Text = "Остановлен";
                installTorrBtn.Content = "Установить и запустить";
            }
            else
            {
                torrStatusTxt.Text = "Подготовка...";
                var (ok, msg) = await _container.TorrServerProcess.InstallAndStartAsync(pct =>
                    Dispatcher.UIThread.Post(() => torrStatusTxt.Text = $"Скачивание: {pct}%"));
                torrStatusTxt.Text = ok ? $"● {msg}" : $"Ошибка: {msg}";
                installTorrBtn.Content = ok ? "Остановить" : "Установить и запустить";
            }
        };

        root.Children.Add(SectionHeader("🧲", "TorrServer"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow("Встроенный TorrServer.exe", "Автоматически запускать локальный сервер для стриминга торрентов", embeddedSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Автозапуск при старте Prism", "Поднимать локальный сервер сразу при открытии приложения", autoTorrSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Управление процессом", "Скачивание актуального TorrServer-windows-amd64.exe с GitHub", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { torrStatusTxt, installTorrBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow("Порт встроенного сервера", "По умолчанию 8090", portBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Предзагрузка буфера", "Показывать прогресс кэширования до старта видео", preloadSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Внешний TorrServer URL", "Используется, если встроенный сервер отключён", extTorrBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Авторизация внешнего сервера", "Basic Auth логин и пароль", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { torrLoginBox, torrPassBox } })
            }
        }));

        // ---- 3. Torrent Parser ----
        var parserOpts = new[]
        {
            new LabeledOption<ParserType>(ParserType.Jackett, "Jackett / JacRed"),
            new LabeledOption<ParserType>(ParserType.Prowlarr, "Prowlarr"),
            new LabeledOption<ParserType>(ParserType.TorrServer, "TorrServer (встроенный поиск)")
        };
        var parserBox = MakeCombo(parserOpts, x => x.Value == s.ParserType, 230);

        var presetItems = TorrentParserClient.JackettPresets
            .Select((p, idx) => new LabeledOption<int>(idx, p.Name))
            .ToList();
        var presetCombo = new ComboBox { PlaceholderText = "Выберите готовый пресет...", ItemsSource = presetItems, Width = 280 };
        var jackUrlBox = new TextBox { Watermark = "https://jac.red", Text = s.JackettUrl, Width = 280 };
        var jackKeyBox = new TextBox { Watermark = "API Key (если требуется)", Text = s.JackettKey, Width = 220 };
        var testParserBtn = new Button { Content = "Проверить поиск" };
        var testParserTxt = new TextBlock { FontSize = 12, Opacity = 0.78, VerticalAlignment = VerticalAlignment.Center };

        parserBox.SelectionChanged += (_, _) =>
        {
            if (parserBox.SelectedItem is LabeledOption<ParserType> pt)
                _container.SettingsRepo.UpdateSettings(x => x with { ParserType = pt.Value });
        };
        jackUrlBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { JackettUrl = jackUrlBox.Text ?? "" });
        jackKeyBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { JackettKey = jackKeyBox.Text ?? "" });
        presetCombo.SelectionChanged += (_, _) =>
        {
            if (presetCombo.SelectedItem is LabeledOption<int> chosen)
            {
                var p = TorrentParserClient.JackettPresets[chosen.Value];
                jackUrlBox.Text = p.PrimaryUrl;
                jackKeyBox.Text = p.PrimaryKey;
                parserBox.SelectedIndex = 0;
                _container.SettingsRepo.UpdateSettings(x => x with
                {
                    ParserType = ParserType.Jackett,
                    JackettUrl = p.PrimaryUrl,
                    JackettKey = p.PrimaryKey,
                    JackettUrlTwo = p.SecondaryUrl,
                    JackettKeyTwo = p.SecondaryKey,
                    ParserUseLink = p.LinkMode
                });
            }
        };
        testParserBtn.Click += async (_, _) =>
        {
            testParserTxt.Text = "Проверка...";
            var outcome = await _container.TorrentParser.SearchAsync("Matrix", null);
            testParserTxt.Text = outcome switch
            {
                TorrentParserClient.SearchOutcome.Success ok => $"✓ Найдено раздач: {ok.Results.Count}",
                TorrentParserClient.SearchOutcome.Error err => $"✗ {err.Message}",
                _ => ""
            };
        };

        root.Children.Add(SectionHeader("🔍", "Поиск торрентов (Парсер)"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow("Активный парсер", "Источник результатов на вкладке «Торренты»", parserBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Быстрые пресеты трекеров", "Готовые публичные зеркала JacRed / Jackett", presetCombo),
                UiFactory.Divider(),
                UiFactory.SettingRow("Адрес парсера (URL)", "Основной адрес Jackett, JacRed или Prowlarr", jackUrlBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("API Key", "Оставьте пустым для публичных зеркал JacRed", jackKeyBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Тест подключения", "Пробный запрос к индексатору", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { testParserTxt, testParserBtn } })
            }
        }));

        // ---- 4. Player & Windows Integrations ----
        var hwSw = new ToggleSwitch { IsChecked = s.HardwareDecoding, OnContent = "Вкл", OffContent = "Выкл" };
        var autoNextSw = new ToggleSwitch { IsChecked = s.AutoPlayNextEpisode, OnContent = "Вкл", OffContent = "Выкл" };
        var rewindOpts = new[] { 5, 10, 15, 30 }.Select(v => new LabeledOption<int>(v, $"{v} секунд")).ToList();
        var rewindBox = MakeCombo(rewindOpts, x => x.Value == s.RewindSeconds, 150);
        var resumeOpts = new[]
        {
            new LabeledOption<ResumeMode>(ResumeMode.Continue, "Продолжать автоматически"),
            new LabeledOption<ResumeMode>(ResumeMode.Ask, "Помнить позицию"),
            new LabeledOption<ResumeMode>(ResumeMode.Again, "Всегда сначала")
        };
        var resumeBox = MakeCombo(resumeOpts, x => x.Value == s.ResumeMode, 220);

        var extPlayerBox = new TextBox { Watermark = "C:\\Program Files\\DAUM\\PotPlayer\\PotPlayerMini64.exe", Text = s.ExternalPlayerPath, Width = 280 };
        var browsePlayerBtn = new Button { Content = "Обзор..." };
        browsePlayerBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Выберите .exe внешнего плеера" });
            if (picked.Count > 0) extPlayerBox.Text = picked[0].Path.LocalPath;
        };

        var rpcSw = new ToggleSwitch { IsChecked = s.DiscordRichPresenceEnabled, OnContent = "Вкл", OffContent = "Выкл" };
        var smtcSw = new ToggleSwitch { IsChecked = s.WindowsSmtcEnabled, OnContent = "Вкл", OffContent = "Выкл" };
        var traySw = new ToggleSwitch { IsChecked = s.MinimizeToTrayOnClose, OnContent = "Вкл", OffContent = "Выкл" };

        hwSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { HardwareDecoding = hwSw.IsChecked == true });
        autoNextSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { AutoPlayNextEpisode = autoNextSw.IsChecked == true });
        rewindBox.SelectionChanged += (_, _) => { if (rewindBox.SelectedItem is LabeledOption<int> r) _container.SettingsRepo.UpdateSettings(x => x with { RewindSeconds = r.Value }); };
        resumeBox.SelectionChanged += (_, _) => { if (resumeBox.SelectedItem is LabeledOption<ResumeMode> rm) _container.SettingsRepo.UpdateSettings(x => x with { ResumeMode = rm.Value }); };
        extPlayerBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ExternalPlayerPath = extPlayerBox.Text ?? "" });
        rpcSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { DiscordRichPresenceEnabled = rpcSw.IsChecked == true });
        smtcSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { WindowsSmtcEnabled = smtcSw.IsChecked == true });
        traySw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { MinimizeToTrayOnClose = traySw.IsChecked == true });

        root.Children.Add(SectionHeader("🎬", "Плеер и интеграция с Windows"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow("Аппаратное декодирование", "D3D11 / DXVA2 GPU-ускорение для плавного 4K HDR", hwSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Шаг перемотки стрелками", "Интервал перемотки клавишами ← / →", rewindBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Таймкоды и продолжение", "Автоматически возобновлять просмотр с места остановки", resumeBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Автопереключение серий", "Запускать следующий эпизод после завершения текущего", autoNextSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Внешний плеер", "PotPlayer, VLC или MPC-HC по кнопке «Внешний»", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { extPlayerBox, browsePlayerBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow("Медиа-клавиши Windows (SMTC)", "Управление паузой с клавиатуры и оверлея громкости Windows", smtcSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Discord Rich Presence", "Отображать статус просмотра фильма в профиле Discord", rpcSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Сворачивать в трей при закрытии", "Продолжать активные загрузки в фоне после нажатия ×", traySw)
            }
        }));

        // ---- 5. Downloads & Backups & Updates ----
        var dlDirBox = new TextBox { Text = _container.DownloadManager.DownloadsDir(), Width = 280, IsReadOnly = true };
        var pickDirBtn = new Button { Content = "Изменить..." };
        var openDirBtn = new Button { Content = "Открыть" };
        pickDirBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = "Папка для скачанных фильмов" });
            if (picked.Count > 0)
            {
                var p = picked[0].Path.LocalPath;
                dlDirBox.Text = p;
                _container.SettingsRepo.UpdateSettings(x => x with { DownloadsDirectory = p });
            }
        };
        openDirBtn.Click += (_, _) => UiFactory.OpenInExplorer(_container.DownloadManager.DownloadsDir());

        var concOpts = Enumerable.Range(1, 5).Select(n => new LabeledOption<int>(n, $"{n} {(n == 1 ? "поток" : n < 5 ? "потока" : "потоков")}")).ToList();
        var concBox = MakeCombo(concOpts, x => x.Value == s.MaxConcurrentDownloads, 150);
        concBox.SelectionChanged += (_, _) => { if (concBox.SelectedItem is LabeledOption<int> c) _container.SettingsRepo.UpdateSettings(x => x with { MaxConcurrentDownloads = c.Value }); };

        var cacheTxt = new TextBlock { Text = _images is not null ? $"Занято: {TorrentTitleParser.FormatBytes(_images.GetDiskCacheBytes())}" : "", Opacity = 0.78, VerticalAlignment = VerticalAlignment.Center };
        var clearCacheBtn = new Button { Content = "Очистить кэш" };
        clearCacheBtn.Click += (_, _) =>
        {
            _images?.ClearCache();
            cacheTxt.Text = "Кэш очищен (0 Б)";
        };

        var exportBtn = new Button { Content = "Экспорт (.json)" };
        exportBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "prism-backup.json" });
            if (file is not null) File.WriteAllText(file.Path.LocalPath, await _container.Repository.ExportBackupJsonAsync());
        };

        var importBtn = new Button { Content = "Импорт (.json)" };
        importBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false });
            if (files.Count > 0)
            {
                await _container.Repository.ImportBackupJsonAsync(File.ReadAllText(files[0].Path.LocalPath));
                _onThemeChanged();
            }
        };

        var checkUpdateBtn = new Button { Content = "Проверить обновления", Classes = { "accent" } };
        checkUpdateBtn.Click += async (_, _) =>
        {
            var (res, err) = await _container.Updater.CheckForUpdatesAsync();
            if (res is not null && res.IsUpdateAvailable) _onShowUpdateDialog(res);
            else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Обновления", err ?? $"Установлена актуальная версия v{_container.Updater.CurrentVersion}");
        };

        root.Children.Add(SectionHeader("💾", "Загрузки, кэш и обновления"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow("Папка загрузок", "Куда сохраняются офлайн-фильмы и сериалы", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { dlDirBox, pickDirBtn, openDirBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow("Параллельных загрузок", "Максимум одновременных скачиваний", concBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Кэш постеров", "Временные изображения TMDB на диске", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { cacheTxt, clearCacheBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow("Резервная копия", "Сохранение настроек, закладок, истории и списка плагинов", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { exportBtn, importBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow($"Prism Desktop v{_container.Updater.CurrentVersion}", "Проверка новых релизов на GitHub (sh1zuku-svg/prism-desktop)", checkUpdateBtn)
            }
        }));

        Content = new ScrollViewer { Content = root };
    }

    private static StackPanel SectionHeader(string icon, string title) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        Margin = new Thickness(2, 4, 0, -6),
        Children =
        {
            new TextBlock { Text = icon, FontSize = 16, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
        }
    };

    private static ComboBox MakeCombo<T>(IReadOnlyList<LabeledOption<T>> items, Func<LabeledOption<T>, bool> predicate, double width)
    {
        var idx = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (predicate(items[i])) { idx = i; break; }
        }
        return new ComboBox
        {
            ItemsSource = items,
            SelectedIndex = idx,
            Width = width
        };
    }
}
