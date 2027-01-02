using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Prism.Core.I18n;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;

namespace Prism.Desktop.Views;

/// <summary>
/// Cross-platform translucent vector-icon player HUD.
/// Hosted directly inside PlayerView on Linux (over OpenGL libmpv) or inside a transparent DWM window on Windows.
/// </summary>
public sealed class PlayerHudContent : UserControl
{
    private static string[] AspectLabels => new[]
    {
        Prism.Core.I18n.L10n.T("Вписать", "Вписати", "Fit"),
        Prism.Core.I18n.L10n.T("Обрезать", "Обрізати", "Crop"),
        Prism.Core.I18n.L10n.T("Растянуть", "Розтягнути", "Stretch"),
        "16:9"
    };

    // Material/Fluent 24x24 vector SVG paths
    private const string PathBack = "M20 11H7.83l5.59-5.59L12 4l-8 8 8 8 1.41-1.41L7.83 13H20v-2z";
    private const string PathPlay = "M8 5v14l11-7z";
    private const string PathPause = "M6 19h4V5H6v14zm8-14v14h4V5h-4z";
    private const string PathReplay = "M12 5V1L7 6l5 5V7c3.31 0 6 2.69 6 6s-2.69 6-6 6-6-2.69-6-6H4c0 4.42 3.58 8 8 8s8-3.58 8-8-3.58-8-8-8z";
    private const string PathForward = "M12 5V1l5 5-5 5V7c-3.31 0-6 2.69-6 6s2.69 6 6 6 6-2.69 6-6h2c0 4.42-3.58 8-8 8s-8-3.58-8-8 3.58-8 8-8z";
    private const string PathSkipNext = "M6 18l8.5-6L6 6v12zM16 6v12h2V6h-2z";
    private const string PathFastForward = "M4 18l8.5-6L4 6v12zm9-12v12l8.5-6L13 6z";
    private const string PathVolumeHigh = "M3 9v6h4l5 5V4L7 9H3zm13.5 3c0-1.77-1.02-3.29-2.5-4.03v8.05c1.48-.73 2.5-2.25 2.5-4.02zM14 3.23v2.06c2.89.86 5 3.54 5 6.71s-2.11 5.85-5 6.71v2.06c4.01-.91 7-4.49 7-8.77s-2.99-7.86-7-8.77z";
    private const string PathVolumeMute = "M16.5 12c0-1.77-1.02-3.29-2.5-4.03v2.21l2.45 2.45c.03-.2.05-.41.05-.63zm2.5 0c0 .94-.2 1.82-.54 2.64l1.51 1.51C20.63 14.91 21 13.5 21 12c0-4.28-2.99-7.86-7-8.77v2.06c2.89.86 5 3.54 5 6.71zM4.27 3L3 4.27 7.73 9H3v6h4l5 5v-6.73l4.25 4.25c-.67.52-1.42.93-2.25 1.18v2.06c1.38-.31 2.63-.95 3.69-1.81L19.73 21 21 19.73l-9-9L4.27 3zM12 4L9.91 6.09 12 8.18V4z";
    private const string PathFullscreen = "M7 14H5v5h5v-2H7v-3zm-2-4h2V7h3V5H5v5zm12 7h-3v2h5v-5h-2v3zM14 5v2h3v3h2V5h-5z";
    private const string PathFullscreenExit = "M5 16h3v3h2v-5H5v2zm3-8H5v2h5V5H8v3zm6 11h2v-3h3v-2h-5v5zm2-11V5h-2v5h5V8h-3z";
    private static readonly StreamGeometry GeomPlay = StreamGeometry.Parse(PathPlay);
    private static readonly StreamGeometry GeomPause = StreamGeometry.Parse(PathPause);
    private static readonly StreamGeometry GeomFullscreen = StreamGeometry.Parse(PathFullscreen);
    private static readonly StreamGeometry GeomFullscreenExit = StreamGeometry.Parse(PathFullscreenExit);
    private static readonly StreamGeometry GeomVolumeHigh = StreamGeometry.Parse(PathVolumeHigh);
    private static readonly StreamGeometry GeomVolumeMute = StreamGeometry.Parse(PathVolumeMute);
    private const string PathPlaylist = "M3 10h11v2H3v-2zm0-4h11v2H3V6zm0 8h7v2H3v-2zm13-1v8l6-4-6-4z";
    private const string PathAudio = "M12 3v10.55c-.59-.34-1.27-.55-2-.55-2.21 0-4 1.79-4 4s1.79 4 4 4 4-1.79 4-4V7h4V3h-6z";
    private const string PathSubtitles = "M20 4H4c-1.1 0-2 .9-2 2v12c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2zM4 12h4v2H4v-2zm10 6H4v-2h10v2zm6 0h-4v-2h4v2zm0-4H10v-2h10v2z";
    private const string PathSpeed = "M20.38 8.57l-1.23 1.85a8 8 0 0 1-.22 7.58H5.07A8 8 0 0 1 15.58 6.85l1.85-1.23A10 10 0 0 0 3.35 19a2 2 0 0 0 1.72 1h13.85a2 2 0 0 0 1.74-1 10 10 0 0 0-.27-10.44zm-9.79 6.84a2 2 0 0 0 2.83 0l5.66-8.49-8.49 5.66a2 2 0 0 0 0 2.83z";
    private const string PathAspect = "M19 12h-2v3h-3v2h5v-5zM7 9h3V7H5v5h2V9zm14-6H3c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h18c1.1 0 2-.9 2-2V5c0-1.1-.9-2-2-2zm0 16.01H3V4.99h18v14.02z";
    private const string PathTune = "M3 17v2h6v-2H3zM3 5v2h10V5H3zm10 16v-2h8v-2h-8v-2h-2v6h2zM7 9v2H3v2h4v2h2V9H7zm14 4v-2H11v2h10zm-6-4h2V7h4V5h-4V3h-2v6z";
    private const string PathDownload = "M5 20h14v-2H5v2zM19 9h-4V3H9v6H5l7 7 7-7z";
    private const string PathLock = "M18 8h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zm-6 9c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2zm3.1-9H8.9V6c0-1.71 1.39-3.1 3.1-3.1 1.71 0 3.1 1.39 3.1 3.1v2z";
    private const string PathLockOpen = "M12 17c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm6-9h-1V6c0-2.76-2.24-5-5-5-2.28 0-4.27 1.54-4.84 3.75-.14.54.18 1.08.72 1.22.53.14 1.08-.18 1.22-.72C9.44 3.93 10.63 3 12 3c1.65 0 3 1.35 3 3v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2z";
    private const string PathOpenInNew = "M19 19H5V5h7V3H5c-1.11 0-2 .9-2 2v14c0 1.1.89 2 2 2h14c1.1 0 2-.9 2-2v-7h-2v7zM14 3v2h3.59l-9.83 9.83 1.41 1.41L19 6.41V10h2V3h-7z";
    private const string PathClose = "M19 6.41L17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z";
    private const string PathCheck = "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z";
    private const string PathFolder = "M10 4H4c-1.1 0-1.99.9-1.99 2L2 18c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V8c0-1.1-.9-2-2-2h-8l-2-2z";
    private const string PathCamera = "M12 15.2a3.2 3.2 0 1 0 0-6.4 3.2 3.2 0 0 0 0 6.4zM9 2L7.17 4H4c-1.1 0-2 .9-2 2v12c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2h-3.17L15 2H9zm3 15c-2.76 0-5-2.24-5-5s2.24-5 5-5 5 2.24 5 5-2.24 5-5 5z";
    private const string PathPip = "M19 7h-8v6h8V7zm2-4H3c-1.1 0-2 .9-2 2v14c0 1.1.9 1.98 2 1.98h18c1.1 0 2-.88 2-1.98V5c0-1.1-.9-2-2-2zm0 16.01H3V4.98h18v14.03z";
    private const string PathSearch = "M15.5 14h-.79l-.28-.27A6.47 6.47 0 0 0 16 9.5 6.5 6.5 0 1 0 9.5 16c1.61 0 3.09-.59 4.23-1.57l.27.28v.79l5 4.99L20.49 19l-4.99-5zm-6 0C7.01 14 5 11.99 5 9.5S7.01 5 9.5 5 14 7.01 14 9.5 11.99 14 9.5 14z";
    private const string PathHelp = "M11 18h2v-2h-2v2zm1-16C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm0 18c-4.41 0-8-3.59-8-8s3.59-8 8-8 8 3.59 8 8-3.59 8-8 8zm0-14c-2.21 0-4 1.79-4 4h2c0-1.1.9-2 2-2s2 .9 2 2c0 2-3 1.75-3 5h2c0-2.25 3-2.5 3-5 0-2.21-1.79-4-4-4z";
    private const string PathTimer = "M15 1H9v2h6V1zm-4 13h2V8h-2v6zm8.03-6.61l1.42-1.42c-.43-.51-.9-.99-1.41-1.41l-1.42 1.42C16.07 4.74 14.12 4 12 4c-4.97 0-9 4.03-9 9s4.02 9 9 9 9-4.03 9-9c0-2.12-.74-4.07-1.97-5.61zM12 20c-3.87 0-7-3.13-7-7s3.13-7 7-7 7 3.13 7 7-3.13 7-7 7z";

    private readonly Grid _root;
    private readonly Grid _hudContainer;
    private readonly TextBlock _titleTxt = new() { FontWeight = FontWeight.SemiBold, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _epBadgeTxt = new() { FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.Black };
    private readonly Border _epBadge = new() { IsVisible = false, Background = new SolidColorBrush(Color.Parse("#F5B841")), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center };

    private readonly Button _episodesBtn;
    private readonly Button _speedBtn;
    private readonly TextBlock _speedLabel;
    private readonly Button _sleepBtn;
    private readonly TextBlock _sleepLabel;
    private readonly Button _aspectBtn;
    private readonly TextBlock _aspectLabel;
    private readonly Button _fsBtn;
    private readonly PathIcon _fsIcon;
    private readonly Button _playPauseBtn;
    private readonly PathIcon _playPauseIcon;
    private readonly Button _muteBtn;
    private readonly PathIcon _muteIcon;
    private readonly Button _skipChip;
    private readonly TextBlock _skipChipLabel;
    private readonly Button _nextEpChip;
    private readonly Slider _seekSlider = new() { Minimum = 0, Maximum = 100 };
    private readonly Border _seekHoverPill;
    private readonly TextBlock _seekHoverTxt = new() { FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White };
    private readonly Slider _volumeSlider = new() { Minimum = 0, Maximum = 100, Value = 100, Width = 105 };
    private readonly TextBlock _posTxt = new() { Text = "00:00", Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _statsCenterTxt = new() { Text = "", Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _durTxt = new() { Text = "00:00", Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _volPctTxt = new() { Text = "100%", Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")), FontSize = 12, Width = 36, VerticalAlignment = VerticalAlignment.Center };

    private readonly StackPanel _bufferingCenter = new() { IsVisible = false, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressBar _preloadProgress = new() { Minimum = 0, Maximum = 100, Height = 5, IsIndeterminate = true, Width = 240 };
    private readonly TextBlock _preloadInfoTxt = new() { Text = L10n.T("Загрузка потока...", "Завантаження потоку...", "Loading stream..."), Foreground = Brushes.White, FontSize = 12, TextAlignment = TextAlignment.Center };
    private readonly Border _feedbackPill;
    private readonly TextBlock _feedbackTxt = new() { Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, FontSize = 13 };
    private readonly Border _lockedPill;
    private readonly Border _countdownCard;
    private readonly TextBlock _countdownTitleTxt = new() { FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _countdownSubTxt = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _resumeCard;
    private readonly TextBlock _resumeTimeTxt = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#F5B841")), HorizontalAlignment = HorizontalAlignment.Left };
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
    private bool? _appliedPaused;
    private bool? _appliedFullscreen;
    private bool _isPausedState;
    private double _lastRenderedPos = -1;
    private double _lastRenderedDur = -1;
    private string _lastStatsStr = "";
    private readonly int _fallbackSkipSec;
    private AniSkipInterval? _activeAniSkip;
    private string? _sleepBadgeText;

    private int _picBrightness;
    private int _picContrast;
    private int _picSaturation;
    private int _picGamma;

    public bool IsDraggingSeek => _isDraggingSeek;
    public bool IsHudVisible => _hudVisible || _isModalOpen || _countdownCard.IsVisible || _resumeCard.IsVisible;

    public event Action? HudWoken;
    public event Action? ClosePlayerRequested;
    public event Action? PlayPauseRequested;
    public event Action<double>? SeekRelativeRequested;
    public event Action<double>? SeekAbsoluteRequested;
    public event Action<int>? VolumeChangedRequested;
    public event Action? MuteToggleRequested;
    public event Action? FullscreenToggleRequested;
    public event Action? PipToggleRequested;
    public event Action? ScreenshotRequested;
    public event Action<int>? SwitchEpisodeRequested;
    public event Action<int>? SetAudioTrackRequested;
    public event Action<int>? SetSubtitleTrackRequested;
    public event Action<string>? AddSubtitleFileRequested;
    public event Action<double>? SetSpeedRequested;
    public event Action<float>? SetBoostRequested;
    public event Action<bool>? SetNightModeRequested;
    public event Action<int>? SetSleepTimerMinutesRequested;
    public event Action<bool>? SetSleepEndOfEpisodeRequested;
    public event Action<double>? AdjustAudioDelayRequested;
    public event Action<double>? AdjustSubtitleDelayRequested;
    public event Action<double>? SetSubtitleScaleRequested;
    public event Action<int, int, int, int>? SetPictureValuesRequested;
    public event Action? CycleAspectRequested;
    public event Action? DownloadRequested;
    public event Action<string?>? OpenExternalRequested;
    public event Action<KeyEventArgs>? ForwardKeyDown;
    public event Action<Cursor>? CursorChanged;
    public event Action? ResumeConfirmed;
    public event Action? ResumeDismissed;

    public PlayerHudContent(int rewindSeconds, int introSkipSeconds = 85)
    {
        Focusable = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDropSubtitle);
        _fallbackSkipSec = Math.Max(15, introSkipSeconds);

        _epBadge.Child = _epBadgeTxt;
        _seekSlider.Classes.Add("player-seek");

        var str = Prism.Core.I18n.L10n.Current;
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        var backBtn = GlassIconButton(PathBack, Prism.Core.I18n.L10n.T("Закрыть плеер (Esc)", "Закрити плеєр (Esc)", "Close player (Esc)"), 18);
        backBtn.Click += (_, _) => ClosePlayerRequested?.Invoke();

        _episodesBtn = GlassPillButton(PathPlaylist, Prism.Core.I18n.L10n.T("Серии", "Серії", "Episodes"), out _);
        _episodesBtn.IsVisible = false;
        ToolTip.SetTip(_episodesBtn, Prism.Core.I18n.L10n.T("Список серий", "Список серій", "Episode list"));
        _episodesBtn.Click += (_, _) => OpenEpisodesModal();

        var audioBtn = GlassPillButton(PathAudio, Prism.Core.I18n.L10n.T("Аудио", "Аудіо", "Audio"), out _);
        ToolTip.SetTip(audioBtn, Prism.Core.I18n.L10n.T("Выбор аудиодорожки", "Вибір аудіодоріжки", "Select audio track"));
        audioBtn.Click += (_, _) => OpenTracksModal(audioOnly: true);

        var subBtn = GlassPillButton(PathSubtitles, str.Subtitles, out _);
        ToolTip.SetTip(subBtn, Prism.Core.I18n.L10n.T("Субтитры и онлайн-поиск", "Субтитри та онлайн-пошук", "Subtitles & online search"));
        subBtn.Click += (_, _) => OpenTracksModal(audioOnly: false);

        _speedBtn = GlassPillButton(PathSpeed, "1.0x", out _speedLabel);
        ToolTip.SetTip(_speedBtn, Prism.Core.I18n.L10n.T("Скорость, усиление и задержка", "Швидкість, підсилення та затримка", "Speed, boost & delay"));
        _speedBtn.Click += (_, _) => OpenSpeedAndBoostModal();

        _sleepBtn = GlassPillButton(PathTimer, "", out _sleepLabel);
        _sleepLabel.IsVisible = false;
        ToolTip.SetTip(_sleepBtn, str.SleepTimerTitle);
        _sleepBtn.Click += (_, _) => OpenSleepTimerModal();

        _aspectBtn = GlassPillButton(PathAspect, Prism.Core.I18n.L10n.T("Вписать", "Вписати", "Fit"), out _aspectLabel);
        ToolTip.SetTip(_aspectBtn, Prism.Core.I18n.L10n.T("Соотношение сторон", "Співвідношення сторін", "Aspect ratio"));
        _aspectBtn.Click += (_, _) => CycleAspectRequested?.Invoke();

        var tuneBtn = GlassIconButton(PathTune, Prism.Core.I18n.L10n.T("Картинка (яркость / контраст / цвет)", "Картинка (яскравість / контраст / колір)", "Picture (brightness / contrast / color)"), 17);
        tuneBtn.Click += (_, _) => OpenPictureModal();

        var shotBtn = GlassIconButton(PathCamera, Prism.Core.I18n.L10n.T("Скриншот кадра (S)", "Скріншот кадру (S)", "Capture screenshot (S)"), 17);
        shotBtn.Click += (_, _) => ScreenshotRequested?.Invoke();

        var pipBtn = GlassIconButton(PathPip, Prism.Core.I18n.L10n.T("Мини-плеер поверх окон (I)", "Міні-плеєр поверх вікон (I)", "Picture-in-Picture (I)"), 17);
        pipBtn.Click += (_, _) => PipToggleRequested?.Invoke();

        var dlBtn = GlassIconButton(PathDownload, Prism.Core.I18n.L10n.T("Скачать в менеджер загрузок", "Завантажити до менеджера завантажень", "Add to Download Manager"), 17);
        dlBtn.Click += (_, _) => DownloadRequested?.Invoke();

        var lockBtn = GlassIconButton(PathLockOpen, Prism.Core.I18n.L10n.T("Заблокировать управление", "Заблокувати керування", "Lock controls"), 17);
        lockBtn.Click += (_, _) => SetLocked(true);

        var helpBtn = GlassIconButton(PathHelp, Prism.Core.I18n.L10n.T("Горячие клавиши (F1)", "Гарячі клавіші (F1)", "Keyboard shortcuts (F1)"), 17);
        helpBtn.Click += (_, _) => OpenShortcutsModal();

        var extBtn = GlassPillButton(PathOpenInNew, Prism.Core.I18n.L10n.T("Внешний", "Зовнішній", "External"), out _);
        ToolTip.SetTip(extBtn, Prism.Core.I18n.L10n.T("Открыть во внешнем плеере", "Відкрити у зовнішньому плеєрі", "Open in external player"));
        extBtn.Click += (_, _) => OpenExternalPlayersModal();

        _fsIcon = MakeIcon(PathFullscreen, 18);
        _fsBtn = GlassIconButton(_fsIcon, Prism.Core.I18n.L10n.T("Полный экран (F)", "Повний екран (F)", "Fullscreen (F)"));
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
            Children = { _episodesBtn, audioBtn, subBtn, _speedBtn, _sleepBtn, _aspectBtn, tuneBtn, shotBtn, pipBtn, dlBtn, lockBtn, helpBtn, extBtn, _fsBtn }
        };
        var topBar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(20, 16),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(topLeft, 0);
        Grid.SetColumn(topRight, 1);
        topBar.Children.Add(topLeft);
        topBar.Children.Add(topRight);

        var rwBtn = CenterSeekButton(PathReplay, rewindSeconds, $"-{rewindSeconds}{unitSec} (←)");
        rwBtn.Click += (_, _) => SeekRelativeRequested?.Invoke(-rewindSeconds);

        _playPauseIcon = MakeIcon(PathPause, 32, Brushes.Black);
        _playPauseBtn = new Button
        {
            Content = _playPauseIcon,
            Width = 72,
            Height = 72,
            CornerRadius = new CornerRadius(36),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { "accent", "hud-play" },
            Focusable = false
        };
        ToolTip.SetTip(_playPauseBtn, Prism.Core.I18n.L10n.T("Пауза / Воспроизведение (Пробел)", "Пауза / Відтворення (Пробіл)", "Play / Pause (Space)"));
        _playPauseBtn.Click += (_, _) => PlayPauseRequested?.Invoke();

        var ffBtn = CenterSeekButton(PathForward, rewindSeconds, $"+{rewindSeconds}{unitSec} (→)");
        ffBtn.Click += (_, _) => SeekRelativeRequested?.Invoke(rewindSeconds);

        var centerTransport = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 28,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { rwBtn, _playPauseBtn, ffBtn }
        };

        _skipChip = GlassPillButton(PathFastForward, Prism.Core.I18n.L10n.T($"Пропустить +{_fallbackSkipSec}с", $"Пропустити +{_fallbackSkipSec}с", $"Skip +{_fallbackSkipSec}s"), out _skipChipLabel);
        _skipChip.Click += (_, _) =>
        {
            if (_activeAniSkip is { } ani)
                SeekAbsoluteRequested?.Invoke(ani.EndMs / 1000.0);
            else
                SeekRelativeRequested?.Invoke(_fallbackSkipSec);
        };

        _nextEpChip = GlassPillButton(PathSkipNext, Prism.Core.I18n.L10n.T("Следующая серия", "Наступна серія", "Next episode"), out _);
        _nextEpChip.IsVisible = false;
        _nextEpChip.Click += (_, _) => SwitchEpisodeRequested?.Invoke(1);

        _seekHoverPill = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(9, 4),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(220, 14, 16, 24)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = _seekHoverTxt
        };

        var rightChips = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _skipChip, _nextEpChip }
        };
        var chipsRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(_seekHoverPill, 0);
        Grid.SetColumn(rightChips, 1);
        chipsRow.Children.Add(_seekHoverPill);
        chipsRow.Children.Add(rightChips);

        _muteIcon = MakeIcon(PathVolumeHigh, 18);
        _muteBtn = new Button
        {
            Content = _muteIcon,
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brushes.White,
            Focusable = false
        };
        ToolTip.SetTip(_muteBtn, L10n.T("Звук (M)", "Звук (M)", "Mute (M)"));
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
        _seekSlider.PointerMoved += (_, e) =>
        {
            if (_seekSlider.Maximum <= 0 || _seekSlider.Bounds.Width <= 0) return;
            var x = Math.Clamp(e.GetPosition(_seekSlider).X, 0, _seekSlider.Bounds.Width);
            var ratio = x / _seekSlider.Bounds.Width;
            _seekHoverTxt.Text = Fmt(ratio * _seekSlider.Maximum);
            _seekHoverPill.Margin = new Thickness(Math.Max(0, x - 24), 0, 0, 0);
            _seekHoverPill.IsVisible = true;
        };
        _seekSlider.PointerExited += (_, _) => _seekHoverPill.IsVisible = false;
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
            Children =
            {
                _posTxt,
                new TextBlock { Text = "/", Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                _durTxt,
                _statsCenterTxt
            }
        };
        var rightVol = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _muteBtn, _volumeSlider, _volPctTxt }
        };
        var bottomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(leftInfo, 0);
        Grid.SetColumn(rightVol, 1);
        bottomRow.Children.Add(leftInfo);
        bottomRow.Children.Add(rightVol);

        var bottomStack = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(22, 0, 22, 18),
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { chipsRow, _seekSlider, bottomRow }
        };

        var backdropScrim = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#BF000000"), 0.0),
                    new GradientStop(Color.Parse("#33000000"), 0.20),
                    new GradientStop(Color.Parse("#00000000"), 0.50),
                    new GradientStop(Color.Parse("#33000000"), 0.78),
                    new GradientStop(Color.Parse("#D4000000"), 1.0)
                }
            }
        };

        _hudContainer = new Grid
        {
            Transitions = new Transitions
            {
                new DoubleTransition
                {
                    Property = OpacityProperty,
                    Duration = TimeSpan.FromMilliseconds(260),
                    Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                }
            },
            Children = { backdropScrim, topBar, centerTransport, bottomStack }
        };

        _bufferingCenter.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(200, 12, 14, 20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 14),
            Child = new StackPanel
            {
                Spacing = 8,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { _preloadProgress, _preloadInfoTxt }
            }
        });

        _feedbackPill = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 76, 0, 0),
            Padding = new Thickness(16, 8),
            CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(Color.FromArgb(205, 14, 16, 24)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = _feedbackTxt
        };

        var unlockBtn = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { MakeIcon(PathLock, 16), new TextBlock { Text = L10n.T("Разблокировать", "Розблокувати", "Unlock"), VerticalAlignment = VerticalAlignment.Center, FontSize = 13, FontWeight = FontWeight.Medium } }
            },
            Classes = { "hud-glass" },
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(16, 10),
            Focusable = false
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

        var watchNowBtn = new Button { Content = L10n.Current.WatchNow, Classes = { "accent" }, Focusable = false };
        watchNowBtn.Click += (_, _) => SwitchEpisodeRequested?.Invoke(1);
        var cancelNextBtn = new Button { Content = L10n.Current.Cancel, Classes = { "hud-glass" }, Focusable = false };
        cancelNextBtn.Click += (_, _) => _countdownCard!.IsVisible = false;
        _countdownCard = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(24, 18),
            Background = new SolidColorBrush(Color.FromArgb(225, 14, 16, 24)),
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

        var resumeConfirmBtn = new Button
        {
            Content = L10n.T("Продолжить", "Продовжити", "Continue"),
            Classes = { "accent" },
            Padding = new Thickness(14, 7),
            Focusable = false
        };
        resumeConfirmBtn.Click += (_, _) =>
        {
            HideResumePrompt();
            ResumeConfirmed?.Invoke();
        };
        var resumeDismissBtn = new Button
        {
            Content = str.StartFromBeginning,
            Classes = { "hud-glass" },
            Padding = new Thickness(14, 7),
            Focusable = false
        };
        resumeDismissBtn.Click += (_, _) =>
        {
            HideResumePrompt();
            ResumeDismissed?.Invoke();
        };
        _resumeCard = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 24, 114),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(20, 16),
            Background = new SolidColorBrush(Color.FromArgb(232, 14, 16, 24)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 20, OffsetY = 6, Color = Color.FromArgb(145, 0, 0, 0) }),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = str.ResumeFromTitle, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                    _resumeTimeTxt,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { resumeConfirmBtn, resumeDismissBtn } }
                }
            }
        };
        _resumeCard.PointerPressed += (_, e) => e.Handled = true;

        var closeModalBtn = GlassIconButton(PathClose, L10n.Current.Close, 16);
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
            Width = 460,
            MaxHeight = 540,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(242, 16, 19, 28)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*"),
                Children = { modalHeader, modalScroll }
            }
        };
        modalCard.PointerPressed += (_, e) => e.Handled = true;

        _modalBackdrop = new Border
        {
            IsVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(145, 0, 0, 0)),
            Child = modalCard
        };
        _modalBackdrop.PointerPressed += (_, _) => CloseModal();

        _root = new Grid
        {
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
            Children = { _hudContainer, _bufferingCenter, _feedbackPill, _lockedPill, _countdownCard, _resumeCard, _modalBackdrop }
        };

        _singleClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _singleClickTimer.Tick += (_, _) =>
        {
            _singleClickTimer.Stop();
            if (!_isLocked && !_isModalOpen)
                PlayPauseRequested?.Invoke();
        };

        _root.PointerMoved += (_, _) => WakeHud();
        _root.PointerPressed += (_, e) =>
        {
            Focus();
            WakeHud();
            if (_isModalOpen) return;
            if (!e.GetCurrentPoint(_root).Properties.IsLeftButtonPressed) return;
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
        _root.PointerWheelChanged += (_, e) =>
        {
            _volumeSlider.Value = Math.Clamp(_volumeSlider.Value + e.Delta.Y * 5, 0, 100);
            ShowFeedback(L10n.T($"Громкость {(int)_volumeSlider.Value}%", $"Гучність {(int)_volumeSlider.Value}%", $"Volume {(int)_volumeSlider.Value}%"));
            WakeHud();
        };

        Content = _root;

        KeyDown += (_, e) =>
        {
            WakeHud();
            if (e.Key == Key.F1)
            {
                if (_isModalOpen) CloseModal();
                else OpenShortcutsModal();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && _isModalOpen)
            {
                CloseModal();
                e.Handled = true;
                return;
            }
            ForwardKeyDown?.Invoke(e);
        };

        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.4) };
        _autoHideTimer.Tick += (_, _) =>
        {
            if (!_isDraggingSeek && !_isModalOpen && !_isPausedState)
                SetHudVisible(false);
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
    private Func<Task<IReadOnlyList<OnlineSubtitleItem>>>? _onlineSubSearchProvider;
    private Func<OnlineSubtitleItem, Task<string?>>? _onlineSubDownloadProvider;
    private Func<bool>? _nightModeProvider;

    public void AttachProviders(
        Func<IReadOnlyList<MpvTrackInfo>> tracksProvider,
        Func<(PlaybackQueueContext Queue, double Speed, float BoostDb, int Aspect)> stateProvider,
        Func<Task<IReadOnlyList<OnlineSubtitleItem>>>? onlineSubSearchProvider = null,
        Func<OnlineSubtitleItem, Task<string?>>? onlineSubDownloadProvider = null,
        Func<bool>? nightModeProvider = null)
    {
        _tracksProvider = tracksProvider;
        _stateProvider = stateProvider;
        _onlineSubSearchProvider = onlineSubSearchProvider;
        _onlineSubDownloadProvider = onlineSubDownloadProvider;
        _nightModeProvider = nightModeProvider;
    }

    public void UpdateSleepTimerBadge(string? text)
    {
        _sleepBadgeText = string.IsNullOrWhiteSpace(text) ? null : text;
        if (string.IsNullOrWhiteSpace(_sleepBadgeText))
        {
            _sleepLabel.Text = "";
            _sleepLabel.IsVisible = false;
        }
        else
        {
            _sleepLabel.Text = _sleepBadgeText;
            _sleepLabel.IsVisible = true;
        }
    }

    public void UpdateAniSkipState(AniSkipInterval? interval)
    {
        _activeAniSkip = interval;
        if (interval is not null)
        {
            _skipChipLabel.Text = L10n.T($"Пропустить {interval.Label}", $"Пропустити {interval.Label}", $"Skip {interval.Label}");
            if (!_skipChip.Classes.Contains("accent")) _skipChip.Classes.Add("accent");
        }
        else
        {
            _skipChipLabel.Text = L10n.T($"Пропустить +{_fallbackSkipSec}с", $"Пропустити +{_fallbackSkipSec}с", $"Skip +{_fallbackSkipSec}s");
            _skipChip.Classes.Remove("accent");
        }
    }

    public void UpdateCountdown(int? secondsLeft, string? nextEpisodeTitle)
    {
        if (secondsLeft is null)
        {
            _countdownCard.IsVisible = false;
            return;
        }
        _countdownTitleTxt.Text = L10n.T($"Следующая серия через {secondsLeft} с", $"Наступна серія через {secondsLeft} с", $"Next episode in {secondsLeft} s");
        _countdownSubTxt.Text = nextEpisodeTitle ?? "";
        _countdownCard.IsVisible = true;
    }

    public void ShowResumePrompt(string label)
    {
        _resumeTimeTxt.Text = label;
        _resumeCard.IsVisible = true;
        WakeHud();
    }

    public void HideResumePrompt()
    {
        _resumeCard.IsVisible = false;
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
        var wasPaused = _isPausedState;
        _isPausedState = paused;

        if (paused && !wasPaused && !_isLocked)
            WakeHud();

        if (_bufferingCenter.IsVisible != buffering)
            _bufferingCenter.IsVisible = buffering;

        var perSec = L10n.T("/с", "/с", "/s");
        var peersLbl = L10n.Current.TorrentPeers;

        if (buffering)
        {
            if (stats is not null)
            {
                if (stats.PreloadSize > 0)
                {
                    _preloadProgress.IsIndeterminate = false;
                    _preloadProgress.Value = stats.PreloadPercent;
                    _preloadInfoTxt.Text = $"{L10n.T("Буферизация", "Буферизація", "Buffering")} {stats.PreloadPercent}% • {TorrentTitleParser.FormatBytes(stats.PreloadedBytes)} / {TorrentTitleParser.FormatBytes(stats.PreloadSize)} • {TorrentTitleParser.FormatBytes(stats.DownloadSpeedBytesPerSec)}{perSec} • {peersLbl} {stats.ActivePeers}/{stats.TotalPeers}";
                }
                else
                {
                    _preloadProgress.IsIndeterminate = true;
                    _preloadInfoTxt.Text = $"{L10n.T("Открытие потока...", "Відкриття потоку...", "Opening stream...")} {TorrentTitleParser.FormatBytes(stats.DownloadSpeedBytesPerSec)}{perSec} • {peersLbl} {stats.ActivePeers}/{stats.TotalPeers}";
                }
            }
            else
            {
                _preloadProgress.IsIndeterminate = true;
                _preloadInfoTxt.Text = L10n.Current.TorrentBuffering;
            }
        }

        // Skip updating faded-out HUD controls so we don't trigger DWM / Skia compositor repaints every 450ms during smooth playback.
        if (!_hudVisible || _isLocked)
            return;

        if (_appliedPaused != paused)
        {
            _appliedPaused = paused;
            _playPauseIcon.Data = paused ? GeomPlay : GeomPause;
        }

        if (_appliedFullscreen != fullscreen)
        {
            _appliedFullscreen = fullscreen;
            _fsIcon.Data = fullscreen ? GeomFullscreenExit : GeomFullscreen;
            ToolTip.SetTip(_fsBtn, fullscreen
                ? L10n.T("Выйти из полного экрана (F)", "Вийти з повного екрана (F)", "Exit fullscreen (F)")
                : L10n.T("Полный экран (F)", "Повний екран (F)", "Fullscreen (F)"));
        }

        if (dur > 0)
        {
            _updatingFromTick = true;
            try
            {
                if (Math.Abs(_lastRenderedDur - dur) > 0.25)
                {
                    _lastRenderedDur = dur;
                    _seekSlider.Maximum = dur;
                    _durTxt.Text = Fmt(dur);
                }
                if (!_isDraggingSeek && Environment.TickCount64 > seekCooldownUntilMs)
                {
                    var clamped = Math.Clamp(pos, 0, dur);
                    if (Math.Abs(_lastRenderedPos - clamped) >= 0.25)
                    {
                        _lastRenderedPos = clamped;
                        _seekSlider.Value = clamped;
                        _posTxt.Text = Fmt(clamped);
                    }
                }
            }
            finally
            {
                _updatingFromTick = false;
            }
        }

        var nextStats = stats is not null && (stats.DownloadSpeedBytesPerSec > 0 || stats.ActivePeers > 0)
            ? $" • {TorrentTitleParser.FormatBytes(stats.DownloadSpeedBytesPerSec)}{perSec} • {peersLbl} {stats.ActivePeers}/{stats.TotalPeers}"
            : "";
        if (!string.Equals(_lastStatsStr, nextStats, StringComparison.Ordinal))
        {
            _lastStatsStr = nextStats;
            _statsCenterTxt.Text = nextStats;
        }
    }

    public void UpdateEffectLabels(double speed, float boostDb, int aspectMode)
    {
        _speedLabel.Text = boostDb > 0.1f ? $"{speed:0.##}x • +{boostDb:0} dB" : $"{speed:0.##}x";
        _aspectLabel.Text = AspectLabels[aspectMode % AspectLabels.Length];
    }

    public void SetVolumeVisual(int vol, bool muted)
    {
        _volumeSlider.Value = Math.Clamp(vol, 0, 100);
        _volPctTxt.Text = $"{(int)_volumeSlider.Value}%";
        _muteIcon.Data = muted || vol == 0 ? GeomVolumeMute : GeomVolumeHigh;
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
        var becameVisible = !_hudVisible;
        if (becameVisible) SetHudVisible(true);
        _autoHideTimer.Stop();
        if (!_isPausedState) _autoHideTimer.Start();
        if (becameVisible) HudWoken?.Invoke();
    }

    private void SetHudVisible(bool visible)
    {
        _hudVisible = visible;
        var cursor = visible ? Cursor.Default : new Cursor(StandardCursorType.None);
        Cursor = cursor;
        CursorChanged?.Invoke(cursor);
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
        Cursor = Cursor.Default;
        CursorChanged?.Invoke(Cursor.Default);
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
        var str = Prism.Core.I18n.L10n.Current;
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        var tracks = _tracksProvider?.Invoke() ?? Array.Empty<MpvTrackInfo>();
        ShowModal(audioOnly ? str.AudioTracks : str.Subtitles, body =>
        {
            if (audioOnly)
            {
                var list = tracks.Where(t => t.Type == "audio").ToList();
                if (list.Count == 0) body.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Нет доступных аудиодорожек", "Немає доступних аудіодоріжок", "No audio tracks available"), Foreground = Brushes.Gray });
                foreach (var a in list)
                {
                    var label = $"#{a.Id} {(string.IsNullOrWhiteSpace(a.Title) ? Prism.Core.I18n.L10n.T("Дорожка", "Доріжка", "Track") : a.Title)} [{a.Lang} {a.Codec}]";
                    var b = ModalItemButton(label, a.Selected, a.Selected ? PathCheck : null);
                    var id = a.Id;
                    b.Click += (_, _) => { SetAudioTrackRequested?.Invoke(id); CloseModal(); };
                    body.Children.Add(b);
                }
            }
            else
            {
                var allOff = tracks.Where(t => t.Type == "sub").All(t => !t.Selected);
                var offBtn = ModalItemButton(Prism.Core.I18n.L10n.T("Отключить субтитры", "Вимкнути субтитри", "Disable subtitles"), allOff, allOff ? PathCheck : null);
                offBtn.Click += (_, _) => { SetSubtitleTrackRequested?.Invoke(0); CloseModal(); };
                body.Children.Add(offBtn);

                foreach (var s in tracks.Where(t => t.Type == "sub"))
                {
                    var label = $"#{s.Id} {(string.IsNullOrWhiteSpace(s.Title) ? str.Subtitles : s.Title)} [{s.Lang} {s.Codec}]";
                    var b = ModalItemButton(label, s.Selected, s.Selected ? PathCheck : null);
                    var id = s.Id;
                    b.Click += (_, _) => { SetSubtitleTrackRequested?.Invoke(id); CloseModal(); };
                    body.Children.Add(b);
                }

                body.Children.Add(UiFactory.Divider());
                body.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Размер субтитров и задержка", "Розмір субтитрів і затримка", "Subtitle size & delay"), FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, FontSize = 13 });
                var subOpts = new WrapPanel();
                foreach (var (sc, lbl) in new[]
                {
                    (0.8, Prism.Core.I18n.L10n.T("Мелкие", "Дрібні", "Small")),
                    (1.0, Prism.Core.I18n.L10n.T("Обычные", "Звичайні", "Normal")),
                    (1.25, Prism.Core.I18n.L10n.T("Крупные", "Великі", "Large")),
                    (1.5, Prism.Core.I18n.L10n.T("Огромные", "Величезні", "Extra large"))
                })
                {
                    var sb = new Button { Content = lbl, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 5), Focusable = false };
                    var val = sc;
                    sb.Click += (_, _) => SetSubtitleScaleRequested?.Invoke(val);
                    subOpts.Children.Add(sb);
                }
                foreach (var (d, lbl) in new[] { (-0.5, $"-0.5{unitSec}"), (0.0, $"0{unitSec}"), (0.5, $"+0.5{unitSec}") })
                {
                    var db = new Button { Content = lbl, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 5), Focusable = false };
                    var val = d;
                    db.Click += (_, _) => AdjustSubtitleDelayRequested?.Invoke(val);
                    subOpts.Children.Add(db);
                }
                body.Children.Add(subOpts);

                if (_onlineSubSearchProvider is not null && _onlineSubDownloadProvider is not null)
                {
                    var searchOnlineBtn = new Button
                    {
                        Content = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 8,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Children = { MakeIcon(PathSearch, 16), new TextBlock { Text = Prism.Core.I18n.L10n.T("Найти субтитры онлайн", "Знайти субтитри онлайн", "Search subtitles online"), VerticalAlignment = VerticalAlignment.Center } }
                        },
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Classes = { "hud-glass" },
                        Margin = new Thickness(0, 4, 0, 0),
                        Focusable = false
                    };
                    searchOnlineBtn.Click += (_, _) => OpenOnlineSubtitlesModal();
                    body.Children.Add(searchOnlineBtn);
                }

                var pickSubBtn = new Button
                {
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children = { MakeIcon(PathFolder, 16, Brushes.Black), new TextBlock { Text = Prism.Core.I18n.L10n.T("Загрузить файл (.srt / .ass / .vtt)...", "Завантажити файл (.srt / .ass / .vtt)...", "Load file (.srt / .ass / .vtt)..."), VerticalAlignment = VerticalAlignment.Center } }
                    },
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Classes = { "accent" },
                    Margin = new Thickness(0, 4, 0, 0),
                    Focusable = false
                };
                pickSubBtn.Click += async (_, _) =>
                {
                    var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                    CloseModal();
                    if (storage is null) return;
                    var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = Prism.Core.I18n.L10n.T("Выберите файл субтитров", "Оберіть файл субтитрів", "Select subtitle file") });
                    if (picked.Count > 0) AddSubtitleFileRequested?.Invoke(picked[0].Path.LocalPath);
                };
                body.Children.Add(pickSubBtn);
            }
        });
    }

    private async void OpenOnlineSubtitlesModal()
    {
        if (_onlineSubSearchProvider is null || _onlineSubDownloadProvider is null) return;
        ShowModal(Prism.Core.I18n.L10n.T("Поиск субтитров онлайн", "Пошук субтитрів онлайн", "Online Subtitle Search"), body =>
        {
            body.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Поиск субтитров по базе TMDB...", "Пошук субтитрів по базі TMDB...", "Searching TMDB subtitles..."), Foreground = Brushes.LightGray });
        });

        var items = await _onlineSubSearchProvider();
        if (!_isModalOpen) return;

        _modalBody.Children.Clear();
        if (items.Count == 0)
        {
            _modalBody.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Субтитры не найдены.", "Субтитри не знайдено.", "No subtitles found."), Foreground = Brushes.Gray });
            return;
        }

        foreach (var sub in items.Take(25))
        {
            var label = $"[{sub.Language.ToUpperInvariant()}] {sub.DisplayName} ({sub.Format})";
            var b = ModalItemButton(label, false, PathDownload);
            var chosen = sub;
            b.Click += async (_, _) =>
            {
                CloseModal();
                ShowFeedback(Prism.Core.I18n.L10n.T($"Загрузка субтитров ({chosen.Language.ToUpperInvariant()})...", $"Завантаження субтитрів ({chosen.Language.ToUpperInvariant()})...", $"Downloading subtitles ({chosen.Language.ToUpperInvariant()})..."));
                var localPath = await _onlineSubDownloadProvider(chosen);
                if (!string.IsNullOrWhiteSpace(localPath))
                    AddSubtitleFileRequested?.Invoke(localPath);
                else
                    ShowFeedback(Prism.Core.I18n.L10n.T("Не удалось загрузить субтитры", "Не вдалося завантажити субтитри", "Failed to download subtitles"));
            };
            _modalBody.Children.Add(b);
        }
    }

    private void OpenSpeedAndBoostModal()
    {
        var str = Prism.Core.I18n.L10n.Current;
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        var (_, curSpeed, curBoost, _) = _stateProvider?.Invoke() ?? (default!, 1.0, 0f, 0);
        ShowModal(Prism.Core.I18n.L10n.T("Скорость и Звук", "Швидкість і Звук", "Speed & Audio"), body =>
        {
            body.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Скорость воспроизведения", "Швидкість відтворення", "Playback speed"), FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var spWrap = new WrapPanel();
            foreach (var sp in new[] { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 })
            {
                var b = new Button { Content = $"{sp:0.##}x", Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6), Focusable = false };
                if (Math.Abs(curSpeed - sp) < 0.01) b.Classes.Add("accent");
                var val = sp;
                b.Click += (_, _) => { SetSpeedRequested?.Invoke(val); CloseModal(); };
                spWrap.Children.Add(b);
            }
            body.Children.Add(spWrap);

            body.Children.Add(UiFactory.Divider());
            body.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Усиление громкости (без искажений)", "Підсилення гучності (без спотворень)", "Volume boost (clean limiter)"), FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var bsWrap = new WrapPanel();
            foreach (var (db, lbl) in new[] { (0f, str.AudioBoostOff), (3f, "+3 dB"), (6f, "+6 dB"), (9f, "+9 dB"), (12f, "+12 dB") })
            {
                var b = new Button { Content = lbl, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6), Focusable = false };
                if (Math.Abs(curBoost - db) < 0.1f) b.Classes.Add("accent");
                var val = db;
                b.Click += (_, _) => { SetBoostRequested?.Invoke(val); CloseModal(); };
                bsWrap.Children.Add(b);
            }
            body.Children.Add(bsWrap);

            body.Children.Add(UiFactory.Divider());
            body.Children.Add(new TextBlock { Text = str.NightModeDrc, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var curNight = _nightModeProvider?.Invoke() ?? false;
            var nmWrap = new WrapPanel();
            var nmOff = new Button { Content = str.AudioBoostOff, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6), Focusable = false };
            var nmOn = new Button { Content = Prism.Core.I18n.L10n.T("Вкл (DRC)", "Увімкн (DRC)", "On (DRC)"), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6), Focusable = false };
            if (!curNight) nmOff.Classes.Add("accent"); else nmOn.Classes.Add("accent");
            nmOff.Click += (_, _) => { SetNightModeRequested?.Invoke(false); CloseModal(); };
            nmOn.Click += (_, _) => { SetNightModeRequested?.Invoke(true); CloseModal(); };
            nmWrap.Children.Add(nmOff);
            nmWrap.Children.Add(nmOn);
            body.Children.Add(nmWrap);

            body.Children.Add(UiFactory.Divider());
            body.Children.Add(new TextBlock { Text = Prism.Core.I18n.L10n.T("Задержка аудио (рассинхрон)", "Затримка аудіо (розсинхрон)", "Audio delay (sync)"), FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            var adWrap = new WrapPanel();
            foreach (var (d, lbl) in new[] { (-0.5, $"-0.5{unitSec}"), (-0.1, $"-0.1{unitSec}"), (0.0, Prism.Core.I18n.L10n.T("Сброс 0с", "Скинути 0с", "Reset 0s")), (0.1, $"+0.1{unitSec}"), (0.5, $"+0.5{unitSec}") })
            {
                var b = new Button { Content = lbl, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 6), Focusable = false };
                var val = d;
                b.Click += (_, _) => AdjustAudioDelayRequested?.Invoke(val);
                adWrap.Children.Add(b);
            }
            body.Children.Add(adWrap);
        });
    }

    private void OpenSleepTimerModal()
    {
        var str = Prism.Core.I18n.L10n.Current;
        var unitMin = L10n.T("мин", "хв", "m");
        ShowModal(str.SleepTimerTitle, body =>
        {
            if (!string.IsNullOrWhiteSpace(_sleepBadgeText))
            {
                body.Children.Add(new TextBlock
                {
                    Text = L10n.T($"Активен таймер: {_sleepBadgeText}", $"Активний таймер: {_sleepBadgeText}", $"Active timer: {_sleepBadgeText}"),
                    Foreground = new SolidColorBrush(Color.Parse("#F5B841")),
                    FontWeight = FontWeight.SemiBold
                });
            }
            var wrap = new WrapPanel();
            var offBtn = new Button { Content = str.AudioBoostOff, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6), Focusable = false };
            if (string.IsNullOrWhiteSpace(_sleepBadgeText)) offBtn.Classes.Add("accent");
            offBtn.Click += (_, _) => { SetSleepTimerMinutesRequested?.Invoke(0); CloseModal(); };
            wrap.Children.Add(offBtn);

            foreach (var mins in new[] { 15, 30, 45, 60 })
            {
                var b = new Button { Content = $"{mins} {unitMin}", Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 6), Focusable = false };
                var v = mins;
                b.Click += (_, _) => { SetSleepTimerMinutesRequested?.Invoke(v); CloseModal(); };
                wrap.Children.Add(b);
            }
            body.Children.Add(wrap);

            var eoeBtn = new Button
            {
                Content = str.SleepEndOfEpisode,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12, 8),
                Margin = new Thickness(0, 4, 0, 0),
                Focusable = false
            };
            if (_sleepBadgeText == "EP") eoeBtn.Classes.Add("accent");
            eoeBtn.Click += (_, _) => { SetSleepEndOfEpisodeRequested?.Invoke(true); CloseModal(); };
            body.Children.Add(eoeBtn);
        });
    }

    private void OpenPictureModal()
    {
        ShowModal(Prism.Core.I18n.L10n.T("Настройка изображения", "Налаштування зображення", "Picture Adjustments"), body =>
        {
            Slider MakePicSlider(string label, int initial, Action<int> onUpdate)
            {
                var valTxt = new TextBlock { Text = initial.ToString(), Width = 36, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Brushes.LightGray };
                var sl = new Slider { Minimum = -35, Maximum = 35, Value = initial, TickFrequency = 1, IsSnapToTickEnabled = true };
                sl.ValueChanged += (_, e) =>
                {
                    var v = (int)e.NewValue;
                    valTxt.Text = v.ToString();
                    onUpdate(v);
                    SetPictureValuesRequested?.Invoke(_picBrightness, _picContrast, _picSaturation, _picGamma);
                };
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("125,*,Auto"), Margin = new Thickness(0, 2) };
                var lbl = new TextBlock { Text = label, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(lbl, 0);
                Grid.SetColumn(sl, 1);
                Grid.SetColumn(valTxt, 2);
                row.Children.Add(lbl);
                row.Children.Add(sl);
                row.Children.Add(valTxt);
                body.Children.Add(row);
                return sl;
            }

            var sBr = MakePicSlider(Prism.Core.I18n.L10n.T("Яркость", "Яскравість", "Brightness"), _picBrightness, v => _picBrightness = v);
            var sCo = MakePicSlider(Prism.Core.I18n.L10n.T("Контраст", "Контраст", "Contrast"), _picContrast, v => _picContrast = v);
            var sSa = MakePicSlider(Prism.Core.I18n.L10n.T("Насыщенность", "Насиченість", "Saturation"), _picSaturation, v => _picSaturation = v);
            var sGa = MakePicSlider(Prism.Core.I18n.L10n.T("Гамма", "Гамма", "Gamma"), _picGamma, v => _picGamma = v);

            var resetBtn = new Button { Content = Prism.Core.I18n.L10n.T("Сбросить по умолчанию", "Скинути за замовчуванням", "Reset to defaults"), Classes = { "accent" }, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Focusable = false };
            resetBtn.Click += (_, _) =>
            {
                _picBrightness = _picContrast = _picSaturation = _picGamma = 0;
                sBr.Value = sCo.Value = sSa.Value = sGa.Value = 0;
                SetPictureValuesRequested?.Invoke(0, 0, 0, 0);
                ShowFeedback(Prism.Core.I18n.L10n.T("Настройки изображения сброшены", "Налаштування зображення скинуто", "Picture settings reset"));
            };
            body.Children.Add(resetBtn);
        });
    }

    private void OpenShortcutsModal()
    {
        ShowModal(Prism.Core.I18n.L10n.T("Горячие клавиши плеера", "Гарячі клавіші плеєра", "Player Keyboard Shortcuts"), body =>
        {
            var items = new[]
            {
                (Prism.Core.I18n.L10n.T("Space / K / Клик", "Space / K / Клік", "Space / K / Click"), Prism.Core.I18n.L10n.T("Пауза / Воспроизведение", "Пауза / Відтворення", "Play / Pause")),
                (Prism.Core.I18n.L10n.T("F / F11 / Двойной клик", "F / F11 / Подвійний клік", "F / F11 / Double click"), Prism.Core.I18n.L10n.T("Полный экран", "Повний екран", "Fullscreen")),
                ("← / →", Prism.Core.I18n.L10n.T("Перемотка назад / вперёд", "Перемотка назад / вперед", "Seek backward / forward")),
                (Prism.Core.I18n.L10n.T("↑ / ↓ / Колесо мыши", "↑ / ↓ / Колесо миші", "↑ / ↓ / Mouse wheel"), Prism.Core.I18n.L10n.T("Громкость ±5%", "Гучність ±5%", "Volume ±5%")),
                ("M", Prism.Core.I18n.L10n.T("Выключить / включить звук", "Вимкнути / увімкнути звук", "Mute / unmute")),
                ("I", Prism.Core.I18n.L10n.T("Мини-плеер поверх окон (PiP)", "Міні-плеєр поверх вікон (PiP)", "Picture-in-Picture (PiP)")),
                ("S", Prism.Core.I18n.L10n.T("Сохранить скриншот кадра", "Зберегти скріншот кадру", "Save frame screenshot")),
                ("[ / ]", Prism.Core.I18n.L10n.T("Скорость −0.25x / +0.25x", "Швидкість −0.25x / +0.25x", "Playback speed −0.25x / +0.25x")),
                ("N / P", Prism.Core.I18n.L10n.T("Следующая / предыдущая серия", "Наступна / попередня серія", "Next / previous episode")),
                ("H", Prism.Core.I18n.L10n.T("Скрыть / показать интерфейс", "Приховати / показати інтерфейс", "Hide / show HUD controls")),
                ("F1", Prism.Core.I18n.L10n.T("Показать эту подсказку", "Показати цю підказку", "Show this shortcut guide")),
                ("Esc", Prism.Core.I18n.L10n.T("Выйти из режима / закрыть плеер", "Вийти з режиму / закрити плеєр", "Exit mode / close player"))
            };
            foreach (var (key, desc) in items)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*"), Margin = new Thickness(0, 3) };
                var kTxt = new TextBlock { Text = key, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#F5B841")), FontSize = 13 };
                var dTxt = new TextBlock { Text = desc, Foreground = Brushes.White, FontSize = 13 };
                Grid.SetColumn(kTxt, 0);
                Grid.SetColumn(dTxt, 1);
                row.Children.Add(kTxt);
                row.Children.Add(dTxt);
                body.Children.Add(row);
            }
        });
    }

    private void OpenEpisodesModal()
    {
        var (queue, _, _, _) = _stateProvider?.Invoke() ?? (default!, 1.0, 0f, 0);
        if (queue?.Items is null) return;

        ShowModal(Prism.Core.I18n.L10n.T($"Серии ({queue.Items.Count})", $"Серії ({queue.Items.Count})", $"Episodes ({queue.Items.Count})"), body =>
        {
            for (var i = 0; i < queue.Items.Count; i++)
            {
                var idx = i;
                var ep = queue.Items[i];
                var active = idx == queue.CurrentIndex;
                var prefix = ep.Season > 0 && ep.Episode > 0 ? $"S{ep.Season:00}E{ep.Episode:00} • " : $"#{i + 1} • ";
                var b = ModalItemButton($"{prefix}{ep.Title}", active, active ? PathPlay : null);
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
        ShowModal(Prism.Core.I18n.L10n.T("Открыть во внешнем плеере", "Відкрити у зовнішньому плеєрі", "Open in External Player"), body =>
        {
            if (detected.Count == 0)
            {
                body.Children.Add(new TextBlock
                {
                    Text = Prism.Core.I18n.L10n.T("Популярные внешние плееры не обнаружены автоматически. Можно открыть через системный обработчик ОС или выбрать файл вручную:", "Популярні зовнішні плеєри не виявлено автоматично. Можна відкрити через системний обробник ОС або вибрати файл вручну:", "No popular external players detected automatically. You can open via OS default handler or browse manually:"),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")),
                    FontSize = 12
                });
            }
            foreach (var p in detected)
            {
                var path = p.ExePath;
                var b = ModalItemButton(p.Name, false, PathPlay);
                b.Click += (_, _) => { CloseModal(); OpenExternalRequested?.Invoke(path); };
                body.Children.Add(b);
            }

            var winDefaultBtn = ModalItemButton(Prism.Core.I18n.L10n.T("Открыть по умолчанию в системе", "Відкрити за замовчуванням у системі", "Open with OS default"), false, PathOpenInNew);
            winDefaultBtn.Click += (_, _) => { CloseModal(); OpenExternalRequested?.Invoke(null); };
            body.Children.Add(winDefaultBtn);

            var browseBtn = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { MakeIcon(PathFolder, 16, Brushes.Black), new TextBlock { Text = Prism.Core.I18n.L10n.T("Выбрать другой видеоплеер...", "Обрати інший відеоплеєр...", "Browse video player..."), VerticalAlignment = VerticalAlignment.Center } }
                },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Classes = { "accent" },
                Margin = new Thickness(0, 6, 0, 0),
                Focusable = false
            };
            browseBtn.Click += async (_, _) =>
            {
                var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                CloseModal();
                if (storage is null) return;
                var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = Prism.Core.I18n.L10n.T("Выберите исполняемый файл видеоплеера", "Оберіть виконуваний файл відеоплеєра", "Select video player executable") });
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
                ShowFeedback($"{Prism.Core.I18n.L10n.Current.Subtitles}: {f.Name}");
                break;
            }
        }
    }

    private static PathIcon MakeIcon(string pathData, double size, IBrush? brush = null) => new()
    {
        Data = StreamGeometry.Parse(pathData),
        Width = size,
        Height = size,
        Foreground = brush ?? Brushes.White,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    private static Button GlassIconButton(string pathData, string tip, double iconSize = 18) =>
        GlassIconButton(MakeIcon(pathData, iconSize), tip);

    private static Button GlassIconButton(Control icon, string tip)
    {
        var b = new Button
        {
            Content = icon,
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { "hud-glass" },
            Focusable = false
        };
        ToolTip.SetTip(b, tip);
        return b;
    }

    private static Button GlassPillButton(string pathData, string text, out TextBlock label)
    {
        label = new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeight.Medium,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        };
        return new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { MakeIcon(pathData, 15), label }
            },
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Padding = new Thickness(12, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { "hud-glass" },
            Focusable = false
        };
    }

    private static Button CenterSeekButton(string pathData, int seconds, string tip)
    {
        var b = new Button
        {
            Content = new StackPanel
            {
                Spacing = 1,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    MakeIcon(pathData, 22),
                    new TextBlock { Text = $"{seconds}", FontSize = 10, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }
                }
            },
            Width = 54,
            Height = 54,
            CornerRadius = new CornerRadius(27),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { "hud-glass" },
            Focusable = false
        };
        ToolTip.SetTip(b, tip);
        return b;
    }

    private static Button ModalItemButton(string text, bool selected, string? iconPath)
    {
        var iconBrush = selected ? Brushes.Black : Brushes.White;
        Control content = string.IsNullOrWhiteSpace(iconPath)
            ? new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
            : new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { MakeIcon(iconPath, 15, iconBrush), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } }
            };

        var b = new Button
        {
            Content = content,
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

/// <summary>
/// Owned transparent DWM overlay window wrapping PlayerHudContent on Windows (over child HWND video).
/// </summary>
public sealed class PlayerHudWindow : Window
{
    public PlayerHudContent Hud { get; }

    public PlayerHudWindow(int rewindSeconds, int introSkipSeconds = 85)
    {
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        CanResize = false;

        Hud = new PlayerHudContent(rewindSeconds, introSkipSeconds);
        Hud.CursorChanged += c => Cursor = c;
        Content = Hud;
    }
}
