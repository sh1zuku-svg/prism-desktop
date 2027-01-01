using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;

namespace Prism.Desktop.Views;

/// <summary>
/// Owned transparent DWM overlay window rendered directly over the hardware-accelerated libmpv child HWND,
/// replicating the mobile Prism translucent HUD (top bar, center transport, bottom seekbar & chips) on Windows 10/11.
/// </summary>
public sealed class PlayerHudWindow : Window
{
    private static readonly string[] AspectLabels = { "Вписать", "Обрезать", "Растянуть", "16:9" };

    private readonly Grid _hudContainer;
    private readonly Border _backdropScrim;
    private readonly TextBlock _titleTxt = new() { FontWeight = FontWeight.SemiBold, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _epBadgeTxt = new() { FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.Black };
    private readonly Border _epBadge = new() { IsVisible = false, Background = new SolidColorBrush(Color.Parse("#F5B841")), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center };

    private readonly Button _episodesBtn;
    private readonly Button _speedBtn;
    private readonly Button _boostBtn;
    private readonly Button _aspectBtn;
    private readonly Button _fsBtn;
    private readonly Button _playPauseBtn;
    private readonly Button _muteBtn;
    private readonly Button _nextEpChip;
    private readonly Slider _seekSlider = new() { Minimum = 0, Maximum = 100 };
    private readonly Slider _volumeSlider = new() { Minimum = 0, Maximum = 100, Value = 100, Width = 105 };
    private readonly TextBlock _posTxt = new() { Text = "00:00", Foreground = Brushes.White, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _statsCenterTxt = new() { Text = "", Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _durTxt = new() { Text = "00:00", Foreground = Brushes.White, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _volPctTxt = new() { Text = "100%", Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")), FontSize = 12, Width = 36, VerticalAlignment = VerticalAlignment.Center };

    // Always-visible overlays (buffering card, action pill toast, lock pill, next-episode countdown, in-HUD drawer)
    private readonly StackPanel _bufferingCenter = new() { IsVisible = false, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressBar _preloadProgress = new() { Minimum = 0, Maximum = 100, Height = 5, IsIndeterminate = true, Width = 240 };
    private readonly TextBlock _preloadInfoTxt = new() { Text = "Загрузка потока...", Foreground = Brushes.White, FontSize = 12, TextAlignment = TextAlignment.Center };
    private readonly Border _feedbackPill;
    private readonly TextBlock _feedbackTxt = new() { Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, FontSize = 13 };
    private readonly Border _lockedPill;
    private readonly Border _countdownCard;
    private readonly TextBlock _countdownTitleTxt = new() { FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _countdownSubTxt = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _modalBackdrop;
    private readonly TextBlock _modalTitleTxt = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White };
    private readonly StackPanel _modalBody = new() { Spacing = 8 };

    private readonly DispatcherTimer _autoHideTimer;
    private readonly DispatcherTimer _feedbackTimer;
    private readonly DispatcherTimer _singleClickTimer;

    private bool _hudVisible = true;
    private bool _isLocked;
    private bool _isDraggingSeek;
    private bool _updatingFromTick;
    private bool _isModalOpen;

    public bool IsDraggingSeek => _isDraggingSeek;

    public event Action? ClosePlayerRequested;
    public event Action? PlayPauseRequested;
    public event Action<double>? SeekRelativeRequested;
    public event Action<double>? SeekAbsoluteRequested;
    public event Action<int>? VolumeChangedRequested;
    public event Action? MuteToggleRequested;
    public event Action? FullscreenToggleRequested;
    public event Action<int>? SwitchEpisodeRequested;
    public event Action<int>? SetAudioTrackRequested;
    public event Action<int>? SetSubtitleTrackRequested;
    public event Action<string>? AddSubtitleFileRequested;
    public event Action<double>? SetSpeedRequested;
    public event Action<float>? SetBoostRequested;
    public event Action? CycleAspectRequested;
    public event Action? DownloadRequested;
    public event Action<string?>? OpenExternalRequested;
    public event Action<KeyEventArgs>? ForwardKeyDown;

    public PlayerHudWindow(int rewindSeconds)
    {
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        CanResize = false;

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDropSubtitle);

        _epBadge.Child = _epBadgeTxt;
        _seekSlider.Classes.Add("player-seek");

        // ---- Top Transparent Bar ----
        var backBtn = GlassIconButton("←", "Закрыть плеер (Esc)");
        backBtn.Click += (_, _) => ClosePlayerRequested?.Invoke();

        _episodesBtn = GlassPillButton("📃 Серии");
        _episodesBtn.IsVisible = false;
        _episodesBtn.Click += (_, _) => OpenEpisodesModal();

        var audioBtn = GlassPillButton("🎧 Аудио");
        audioBtn.Click += (_, _) => OpenTracksModal(audioOnly: true);

        var subBtn = GlassPillButton("💬 Субтитры");
        subBtn.Click += (_, _) => OpenTracksModal(audioOnly: false);

        _speedBtn = GlassPillButton("1.0x");
        ToolTip.SetTip(_speedBtn, "Скорость воспроизведения");
        _speedBtn.Click += (_, _) => OpenSpeedAndBoostModal();

        _boostBtn = GlassPillButton("+0 dB");
        ToolTip.SetTip(_boostBtn, "Усиление звука");
        _boostBtn.Click += (_, _) => OpenSpeedAndBoostModal();

        _aspectBtn = GlassPillButton("Масштаб");
        _aspectBtn.Click += (_, _) => CycleAspectRequested?.Invoke();

        var dlBtn = GlassIconButton("⬇", "Скачать в менеджер загрузок");
        dlBtn.Click += (_, _) => DownloadRequested?.Invoke();

        var lockBtn = GlassIconButton("🔓", "Заблокировать кнопки");
        lockBtn.Click += (_, _) => SetLocked(true);

        var extBtn = GlassPillButton("↗ Внешний");
        ToolTip.SetTip(extBtn, "Открыть во внешнем плеере (PotPlayer / VLC / MPC-HC)");
        extBtn.Click += (_, _) => OpenExternalPlayersModal();

        _fsBtn = GlassIconButton("⛶", "Полный экран (F)");
        _fsBtn.Click += (_, _) => FullscreenToggleRequested?.Invoke();

        var topLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { backBtn, _epBadge, _titleTxt }
        };
        var topRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _episodesBtn, audioBtn, subBtn, _speedBtn, _boostBtn, _aspectBtn, dlBtn, lockBtn, extBtn, _fsBtn }
        };
        var topBar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(18, 14),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(topLeft, 0);
        Grid.SetColumn(topRight, 1);
        topBar.Children.Add(topLeft);
        topBar.Children.Add(topRight);

        // ---- Center Transport Controls (Mobile Prism Player Signature Cluster!) ----
        var rwBtn = new Button
        {
            Content = $"↺ {rewindSeconds}",
            Width = 54,
            Height = 54,
            CornerRadius = new CornerRadius(27),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            FontWeight = FontWeight.SemiBold,
            Focusable = false
        };
        rwBtn.Click += (_, _) => SeekRelativeRequested?.Invoke(-rewindSeconds);

        _playPauseBtn = new Button
        {
            Content = "⏸",
            Width = 72,
            Height = 72,
            CornerRadius = new CornerRadius(36),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { "accent" },
            FontSize = 26,
            Focusable = false
        };
        _playPauseBtn.Click += (_, _) => PlayPauseRequested?.Invoke();

        var ffBtn = new Button
        {
            Content = $"{rewindSeconds} ↻",
            Width = 54,
            Height = 54,
            CornerRadius = new CornerRadius(27),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            FontWeight = FontWeight.SemiBold,
            Focusable = false
        };
        ffBtn.Click += (_, _) => SeekRelativeRequested?.Invoke(rewindSeconds);

        var centerTransport = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 28,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { rwBtn, _playPauseBtn, ffBtn }
        };

        // ---- Bottom Translucent Gradient Controls (Seekbar + Chips + Volume) ----
        var skipChip = GlassPillButton("Пропустить +85с");
        skipChip.Click += (_, _) => SeekRelativeRequested?.Invoke(85);

        _nextEpChip = GlassPillButton("Следующая серия ⏭");
        _nextEpChip.IsVisible = false;
        _nextEpChip.Click += (_, _) => SwitchEpisodeRequested?.Invoke(1);

        var chipsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { skipChip, _nextEpChip }
        };

        _muteBtn = new Button
        {
            Content = "🔊",
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brushes.White,
            Focusable = false
        };
        _muteBtn.Click += (_, _) => MuteToggleRequested?.Invoke();

        _volumeSlider.ValueChanged += (_, e) =>
        {
            var vol = (int)e.NewValue;
            _volPctTxt.Text = $"{vol}%";
            VolumeChangedRequested?.Invoke(vol);
        };

        _seekSlider.AddHandler(PointerPressedEvent, (_, _) => _isDraggingSeek = true, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _seekSlider.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _isDraggingSeek = false;
            SeekAbsoluteRequested?.Invoke(_seekSlider.Value);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _seekSlider.ValueChanged += (_, e) =>
        {
            if (_updatingFromTick) return;
            _posTxt.Text = Fmt(e.NewValue);
            if (!_isDraggingSeek)
                SeekAbsoluteRequested?.Invoke(e.NewValue);
        };

        var leftInfo = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _posTxt, _statsCenterTxt }
        };
        var rightVol = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _muteBtn, _volumeSlider, _volPctTxt, new TextBlock { Text = "•", Foreground = Brushes.Gray, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) }, _durTxt }
        };
        var bottomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(leftInfo, 0);
        Grid.SetColumn(rightVol, 1);
        bottomRow.Children.Add(leftInfo);
        bottomRow.Children.Add(rightVol);

        var bottomStack = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(20, 0, 20, 16),
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { chipsRow, _seekSlider, bottomRow }
        };

        // Translucent full-screen vignette scrim (matches Android PlayerScreen 0.45f overlay)
        _backdropScrim = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#A6000000"), 0.0),
                    new GradientStop(Color.Parse("#54000000"), 0.25),
                    new GradientStop(Color.Parse("#4A000000"), 0.72),
                    new GradientStop(Color.Parse("#CC000000"), 1.0)
                }
            }
        };

        _hudContainer = new Grid
        {
            Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }
            },
            Children = { _backdropScrim, topBar, centerTransport, bottomStack }
        };

        // ---- Always-visible Buffering & Telemetry Pill ----
        _bufferingCenter.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(190, 10, 12, 18)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 12),
            Child = new StackPanel
            {
                Spacing = 8,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { _preloadProgress, _preloadInfoTxt }
            }
        });

        // ---- Gesture / Action Feedback Pill ----
        _feedbackPill = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 74, 0, 0),
            Padding = new Thickness(16, 8),
            CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(Color.FromArgb(195, 12, 14, 20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = _feedbackTxt
        };

        // ---- Locked Screen Unlock Pill ----
        var unlockBtn = new Button
        {
            Content = "🔒  Разблокировать",
            Background = new SolidColorBrush(Color.FromArgb(185, 12, 14, 20)),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(16, 10)
        };
        unlockBtn.Click += (_, _) => SetLocked(false);
        _lockedPill = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24, 0, 0, 0),
            Child = unlockBtn
        };

        // ---- Next Episode Auto-Countdown ----
        var watchNowBtn = new Button { Content = "Смотреть сейчас", Classes = { "accent" } };
        watchNowBtn.Click += (_, _) => SwitchEpisodeRequested?.Invoke(1);
        var cancelNextBtn = new Button { Content = "Отмена" };
        cancelNextBtn.Click += (_, _) => _countdownCard!.IsVisible = false;
        _countdownCard = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(24, 18),
            Background = new SolidColorBrush(Color.FromArgb(220, 14, 16, 24)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    _countdownTitleTxt,
                    _countdownSubTxt,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Children = { watchNowBtn, cancelNextBtn } }
                }
            }
        };

        // ---- In-HUD Translucent Glass Modal Drawer (Tracks / Subtitles / Episodes / Speed / External Players) ----
        var closeModalBtn = GlassIconButton("✕", "Закрыть");
        closeModalBtn.Click += (_, _) => CloseModal();
        var modalHeader = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(_modalTitleTxt, Dock.Left);
        DockPanel.SetDock(closeModalBtn, Dock.Right);
        modalHeader.Children.Add(_modalTitleTxt);
        modalHeader.Children.Add(closeModalBtn);

        var modalScroll = new ScrollViewer { Margin = new Thickness(0, 14, 0, 0), Content = _modalBody };
        Grid.SetRow(modalHeader, 0);
        Grid.SetRow(modalScroll, 1);

        var modalCard = new Border
        {
            Width = 440,
            MaxHeight = 520,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(240, 16, 19, 28)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*"),
                Children = { modalHeader, modalScroll }
            }
        };
        modalCard.PointerPressed += (_, e) => e.Handled = true; // Keep clicks inside card from closing

        _modalBackdrop = new Border
        {
            IsVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(145, 0, 0, 0)),
            Child = modalCard
        };
        _modalBackdrop.PointerPressed += (_, _) => CloseModal();

        // Invisible 1/255 alpha hit-target catches mouse movement, click, double-click, wheel anywhere over video!
        var root = new Grid
        {
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
            Children = { _hudContainer, _bufferingCenter, _feedbackPill, _lockedPill, _countdownCard, _modalBackdrop }
        };

        _singleClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _singleClickTimer.Tick += (_, _) =>
        {
            _singleClickTimer.Stop();
            if (!_isLocked && !_isModalOpen)
                PlayPauseRequested?.Invoke();
        };

        root.PointerMoved += (_, _) => WakeHud();
        root.PointerPressed += (_, e) =>
        {
            Focus();
            WakeHud();
            if (_isModalOpen) return;
            if (!e.GetCurrentPoint(root).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount >= 2)
            {
                _singleClickTimer.Stop();
                if (!_isLocked) FullscreenToggleRequested?.Invoke();
            }
            else if (!_isLocked)
            {
                _singleClickTimer.Stop();
                _singleClickTimer.Start();
            }
        };
        root.PointerWheelChanged += (_, e) =>
        {
            _volumeSlider.Value = Math.Clamp(_volumeSlider.Value + e.Delta.Y * 5, 0, 100);
            ShowFeedback($"🔊 Громкость {(int)_volumeSlider.Value}%");
            WakeHud();
        };

        Content = root;

        KeyDown += (_, e) =>
        {
            WakeHud();
            if (e.Key == Key.Escape && _isModalOpen)
            {
                CloseModal();
                e.Handled = true;
                return;
            }
            ForwardKeyDown?.Invoke(e);
        };

        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.8) };
        _autoHideTimer.Tick += (_, _) =>
        {
            if (!_isDraggingSeek && !_isModalOpen)
            {
                SetHudVisible(false);
            }
            _autoHideTimer.Stop();
        };
        _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackPill.IsVisible = false;
            _feedbackTimer.Stop();
        };
    }

    private Func<IReadOnlyList<MpvTrackInfo>>? _tracksProvider;
    private Func<(PlaybackQueueContext Queue, double Speed, float BoostDb, int Aspect)>? _stateProvider;

    public void AttachProviders(
        Func<IReadOnlyList<MpvTrackInfo>> tracksProvider,
        Func<(PlaybackQueueContext Queue, double Speed, float BoostDb, int Aspect)> stateProvider)
    {
        _tracksProvider = tracksProvider;
        _stateProvider = stateProvider;
    }

    public void UpdateCountdown(int? secondsLeft, string? nextEpisodeTitle)
    {
        if (secondsLeft is null)
        {
            _countdownCard.IsVisible = false;
            return;
        }
        _countdownTitleTxt.Text = $"Следующая серия через {secondsLeft} с";
        _countdownSubTxt.Text = nextEpisodeTitle ?? "";
        _countdownCard.IsVisible = true;
    }

    public void UpdateMetadata(string title, string epLabel, bool hasEpisodes, bool hasNext)
    {
        _titleTxt.Text = title;
        _epBadgeTxt.Text = epLabel;
        _epBadge.IsVisible = !string.IsNullOrWhiteSpace(epLabel);
        _episodesBtn.IsVisible = hasEpisodes;
        _nextEpChip.IsVisible = hasNext;
        WakeHud();
    }

    public void UpdatePlaybackState(double pos, double dur, bool paused, bool buffering, long seekCooldownUntilMs, TorrServerLiveStats? stats, bool fullscreen)
    {
        _playPauseBtn.Content = paused ? "▶" : "⏸";
        _fsBtn.Content = fullscreen ? "🗗" : "⛶";
        ToolTip.SetTip(_fsBtn, fullscreen ? "Выйти из полного экрана (F)" : "Полный экран (F)");

        if (dur > 0)
        {
            _updatingFromTick = true;
            try
            {
                _seekSlider.Maximum = dur;
                if (!_isDraggingSeek && Environment.TickCount64 > seekCooldownUntilMs)
                {
                    _seekSlider.Value = Math.Clamp(pos, 0, dur);
                    _posTxt.Text = Fmt(pos);
                }
                _durTxt.Text = Fmt(dur);
            }
            finally
            {
                _updatingFromTick = false;
            }
        }

        // Buffering & live TorrServer progress card
        _bufferingCenter.IsVisible = buffering;
        if (buffering)
        {
            if (stats is not null)
            {
                if (stats.PreloadSize > 0)
                {
                    _preloadProgress.IsIndeterminate = false;
                    _preloadProgress.Value = stats.PreloadPercent;
                    _preloadInfoTxt.Text = $"Буферизация {stats.PreloadPercent}% • {TorrentTitleParser.FormatBytes(stats.PreloadedBytes)} / {TorrentTitleParser.FormatBytes(stats.PreloadSize)} • ↓ {TorrentTitleParser.FormatBytes(stats.DownloadSpeedBytesPerSec)}/с • Пиры {stats.ActivePeers}/{stats.TotalPeers}";
                }
                else
                {
                    _preloadProgress.IsIndeterminate = true;
                    _preloadInfoTxt.Text = $"Открытие потока... ↓ {TorrentTitleParser.FormatBytes(stats.DownloadSpeedBytesPerSec)}/с • Пиры {stats.ActivePeers}/{stats.TotalPeers}";
                }
            }
            else
            {
                _preloadProgress.IsIndeterminate = true;
                _preloadInfoTxt.Text = "Буферизация потока...";
            }
        }

        if (stats is not null && (stats.DownloadSpeedBytesPerSec > 0 || stats.ActivePeers > 0))
        {
            _statsCenterTxt.Text = $" • ↓ {TorrentTitleParser.FormatBytes(stats.DownloadSpeedBytesPerSec)}/с • Пиры {stats.ActivePeers}/{stats.TotalPeers}";
        }
        else
        {
            _statsCenterTxt.Text = "";
        }

        if (paused && !_isLocked) WakeHud();
    }

    public void UpdateEffectLabels(double speed, float boostDb, int aspectMode)
    {
        _speedBtn.Content = $"⚡ {speed:0.##}x";
        _boostBtn.Content = boostDb > 0.1f ? $"🔊 +{boostDb:0} dB" : "🔊 +0 dB";
        _aspectBtn.Content = AspectLabels[aspectMode % AspectLabels.Length];
    }

    public void SetVolumeVisual(int vol, bool muted)
    {
        _volumeSlider.Value = Math.Clamp(vol, 0, 100);
        _volPctTxt.Text = $"{(int)_volumeSlider.Value}%";
        _muteBtn.Content = muted ? "🔇" : "🔊";
    }

    public void ShowFeedback(string text)
    {
        _feedbackTxt.Text = text;
        _feedbackPill.IsVisible = true;
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }

    public void ToggleHudVisibility() => SetHudVisible(!_hudVisible);

    public void WakeHud()
    {
        if (!_hudVisible) SetHudVisible(true);
        _autoHideTimer.Stop();
        _autoHideTimer.Start();
    }

    private void SetHudVisible(bool visible)
    {
        _hudVisible = visible;
        if (_isLocked)
        {
            _hudContainer.Opacity = 0;
            _hudContainer.IsHitTestVisible = false;
            _lockedPill.IsVisible = visible;
            return;
        }
        _lockedPill.IsVisible = false;
        _hudContainer.Opacity = visible ? 1.0 : 0.0;
        _hudContainer.IsHitTestVisible = visible;
    }

    private void SetLocked(bool locked)
    {
        _isLocked = locked;
        SetHudVisible(true);
        _autoHideTimer.Stop();
        _autoHideTimer.Start();
    }

    private void ShowModal(string title, Action<StackPanel> buildBody)
    {
        _isModalOpen = true;
        _autoHideTimer.Stop();
        _modalTitleTxt.Text = title;
        _modalBody.Children.Clear();
        buildBody(_modalBody);
        _modalBackdrop.IsVisible = true;
    }

    private void CloseModal()
    {
        _isModalOpen = false;
        _modalBackdrop.IsVisible = false;
        WakeHud();
    }

    private void OpenTracksModal(bool audioOnly)
    {
        var tracks = _tracksProvider?.Invoke() ?? Array.Empty<MpvTrackInfo>();
        ShowModal(audioOnly ? "Аудиодорожки" : "Субтитры", body =>
        {
            if (audioOnly)
            {
                var list = tracks.Where(t => t.Type == "audio").ToList();
                if (list.Count == 0) body.Children.Add(new TextBlock { Text = "Нет доступных аудиодорожек", Foreground = Brushes.Gray });
                foreach (var a in list)
                {
                    var label = $"{(a.Selected ? "✓  " : "")}#{a.Id} {(string.IsNullOrWhiteSpace(a.Title) ? "Дорожка" : a.Title)} [{a.Lang} {a.Codec}]";
                    var b = ModalItemButton(label, a.Selected);
                    var id = a.Id;
                    b.Click += (_, _) => { SetAudioTrackRequested?.Invoke(id); CloseModal(); };
                    body.Children.Add(b);
                }
            }
            else
            {
                var offBtn = ModalItemButton("Отключить субтитры", tracks.Where(t => t.Type == "sub").All(t => !t.Selected));
                offBtn.Click += (_, _) => { SetSubtitleTrackRequested?.Invoke(0); CloseModal(); };
                body.Children.Add(offBtn);

                foreach (var s in tracks.Where(t => t.Type == "sub"))
                {
                    var label = $"{(s.Selected ? "✓  " : "")}#{s.Id} {(string.IsNullOrWhiteSpace(s.Title) ? "Субтитры" : s.Title)} [{s.Lang} {s.Codec}]";
                    var b = ModalItemButton(label, s.Selected);
                    var id = s.Id;
                    b.Click += (_, _) => { SetSubtitleTrackRequested?.Invoke(id); CloseModal(); };
                    body.Children.Add(b);
                }

                var pickSubBtn = new Button { Content = "📂 Загрузить файл (.srt / .ass / .vtt)...", HorizontalAlignment = HorizontalAlignment.Stretch, Classes = { "accent" }, Margin = new Thickness(0, 6, 0, 0) };
                pickSubBtn.Click += async (_, _) =>
                {
                    CloseModal();
                    var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Выберите файл субтитров" });
                    if (picked.Count > 0) AddSubtitleFileRequested?.Invoke(picked[0].Path.LocalPath);
                };
                body.Children.Add(pickSubBtn);
            }
        });
    }

    private void OpenSpeedAndBoostModal()
    {
        var (_, curSpeed, curBoost, _) = _stateProvider?.Invoke() ?? (default!, 1.0, 0f, 0);
        ShowModal("Скорость и Усиление звука", body =>
        {
            body.Children.Add(new TextBlock { Text = "Скорость воспроизведения", FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var spWrap = new WrapPanel();
            foreach (var sp in new[] { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 })
            {
                var b = new Button { Content = $"{sp:0.##}x", Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6) };
                if (Math.Abs(curSpeed - sp) < 0.01) b.Classes.Add("accent");
                var val = sp;
                b.Click += (_, _) => { SetSpeedRequested?.Invoke(val); CloseModal(); };
                spWrap.Children.Add(b);
            }
            body.Children.Add(spWrap);

            body.Children.Add(UiFactory.Divider());
            body.Children.Add(new TextBlock { Text = "Усиление громкости (без искажений)", FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var bsWrap = new WrapPanel();
            foreach (var (db, lbl) in new[] { (0f, "Выкл"), (3f, "+3 dB"), (6f, "+6 dB"), (9f, "+9 dB"), (12f, "+12 dB") })
            {
                var b = new Button { Content = lbl, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6) };
                if (Math.Abs(curBoost - db) < 0.1f) b.Classes.Add("accent");
                var val = db;
                b.Click += (_, _) => { SetBoostRequested?.Invoke(val); CloseModal(); };
                bsWrap.Children.Add(b);
            }
            body.Children.Add(bsWrap);
        });
    }

    private void OpenEpisodesModal()
    {
        var (queue, _, _, _) = _stateProvider?.Invoke() ?? (default!, 1.0, 0f, 0);
        if (queue?.Items is null) return;

        ShowModal($"Серии ({queue.Items.Count})", body =>
        {
            for (var i = 0; i < queue.Items.Count; i++)
            {
                var idx = i;
                var ep = queue.Items[i];
                var active = idx == queue.CurrentIndex;
                var prefix = ep.Season > 0 && ep.Episode > 0 ? $"S{ep.Season:00}E{ep.Episode:00} • " : $"#{i + 1} • ";
                var b = ModalItemButton($"{(active ? "▶ " : "")}{prefix}{ep.Title}", active);
                b.Click += (_, _) =>
                {
                    SwitchEpisodeRequested?.Invoke(idx - queue.CurrentIndex);
                    CloseModal();
                };
                body.Children.Add(b);
            }
        });
    }

    private void OpenExternalPlayersModal()
    {
        var detected = ExternalPlayerService.DetectInstalledPlayers();
        ShowModal("Открыть во внешнем плеере", body =>
        {
            if (detected.Count == 0)
            {
                body.Children.Add(new TextBlock
                {
                    Text = "Популярные плееры (PotPlayer, VLC, MPC-HC, mpv) не обнаружены автоматически. Можно открыть через системную программу Windows или указать .exe вручную:",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")),
                    FontSize = 12
                });
            }
            foreach (var p in detected)
            {
                var path = p.ExePath;
                var b = ModalItemButton($"▶  {p.Name}", false);
                b.Click += (_, _) => { CloseModal(); OpenExternalRequested?.Invoke(path); };
                body.Children.Add(b);
            }

            var winDefaultBtn = ModalItemButton("↗  Открыть по умолчанию в Windows", false);
            winDefaultBtn.Click += (_, _) => { CloseModal(); OpenExternalRequested?.Invoke(null); };
            body.Children.Add(winDefaultBtn);

            var browseBtn = new Button { Content = "📂 Выбрать другой .exe плеер...", HorizontalAlignment = HorizontalAlignment.Stretch, Classes = { "accent" }, Margin = new Thickness(0, 6, 0, 0) };
            browseBtn.Click += async (_, _) =>
            {
                CloseModal();
                var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Выберите .exe видеоплеера" });
                if (picked.Count > 0) OpenExternalRequested?.Invoke(picked[0].Path.LocalPath);
            };
            body.Children.Add(browseBtn);
        });
    }

    private void OnDropSubtitle(object? sender, DragEventArgs e)
    {
        var files = e.Data.GetFiles();
        if (files is null) return;
        foreach (var f in files)
        {
            var ext = Path.GetExtension(f.Name).ToLowerInvariant();
            if (ext is ".srt" or ".ass" or ".ssa" or ".vtt")
            {
                AddSubtitleFileRequested?.Invoke(f.Path.LocalPath);
                ShowFeedback($"💬 Субтитры: {f.Name}");
                break;
            }
        }
    }

    private static Button GlassIconButton(string text, string tip)
    {
        var b = new Button
        {
            Content = text,
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Focusable = false
        };
        ToolTip.SetTip(b, tip);
        return b;
    }

    private static Button GlassPillButton(string text) => new()
    {
        Content = text,
        Height = 34,
        CornerRadius = new CornerRadius(17),
        Padding = new Thickness(12, 0),
        VerticalContentAlignment = VerticalAlignment.Center,
        Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)),
        Foreground = Brushes.White,
        BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
        BorderThickness = new Thickness(1),
        FontSize = 12,
        Focusable = false
    };

    private static Button ModalItemButton(string text, bool selected)
    {
        var b = new Button
        {
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(14, 10),
            CornerRadius = new CornerRadius(8),
            Focusable = false
        };
        if (selected) b.Classes.Add("accent");
        return b;
    }

    private static string Fmt(double sec)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, sec));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }
}
