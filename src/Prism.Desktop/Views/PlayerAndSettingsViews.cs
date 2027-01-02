using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Prism.Core.I18n;
using Prism.Core.Models;
using Prism.Core.Services;
using Prism.Desktop.Integrations;
using Prism.Desktop.Services;
using Prism.Desktop.Theming;

namespace Prism.Desktop.Views;

public sealed class PlayerView : UserControl, IDisposable
{
    private readonly PrismContainer _container;
    private readonly WindowsSmtcService _smtc;
    private readonly DiscordRpcService _discordRpc;
    private readonly Action _onClose;
    private readonly Action<bool> _onToggleFullscreen;
    private readonly Action<bool>? _onTogglePip;

    private readonly MpvEngine _mpv = new();
    private readonly MpvVideoHost _videoHost = new();
    private readonly MpvOpenGlHost _glHost = new();
    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _countdownTimer;

    private PlayerHudWindow? _hudWindow;
    private PlayerHudContent? _hud;
    private Window? _ownerWindow;

    private PlaybackQueueContext _queue;
    private string _activeUrl;
    private string _activeTitle;

    private readonly Border _missingMpvBanner = new() { IsVisible = false };

    private readonly Action _smtcPlayHandler;
    private readonly Action _smtcPauseHandler;
    private readonly Action _smtcNextHandler;
    private readonly Action _smtcPrevHandler;

    private long _seekCooldownUntilMs;
    private bool _isFullscreen;
    private bool _isPip;
    private bool _isMuted;
    private int _volume = 100;
    private int _aspectMode;
    private float _boostDb;
    private double _speed = 1.0;
    private double _audioDelaySec;
    private double _subDelaySec;
    private bool _autoAdvanced;
    private int? _nextCountdownSec;
    private int _tickCount;
    private bool _tickBusy;
    private bool _disposed;
    private double _lastPos;
    private double _lastDur;
    private bool _lastPaused = true;
    private bool _lastBuffering;
    private TorrServerLiveStats? _lastStats;
    private PixelPoint? _lastHudTopLeft;
    private Size _lastHudSize;
    private bool _nightModeAudio;
    private long? _sleepTargetUtcMs;
    private bool _sleepEndOfEpisode;
    private string? _lastSleepBadge;
    private List<AniSkipInterval> _aniSkipIntervals = new();
    private AniSkipInterval? _lastDisplayedAniSkip;
    private string? _lastAutoSkippedId;
    private int _resolvedMalId;
    private bool _smartNextEnqueued;
    private bool _traktStarted;
    private bool _traktScrobbled;
    private bool _shikiScrobbled;
    private double? _pendingResumeSec;
    private CancellationTokenSource? _resumePromptCts;

    public PlayerView(
        PrismContainer container,
        WindowsSmtcService smtc,
        DiscordRpcService discordRpc,
        string streamUrl,
        string title,
        PlaybackQueueContext queue,
        Action onClose,
        Action<bool> onToggleFullscreen,
        Action<bool>? onTogglePip = null)
    {
        _container = container;
        _smtc = smtc;
        _discordRpc = discordRpc;
        _activeUrl = streamUrl;
        _activeTitle = title;
        _queue = queue;
        _nightModeAudio = _container.SettingsRepo.CurrentSettings.NightModeAudio;
        _onClose = onClose;
        _onToggleFullscreen = onToggleFullscreen;
        _onTogglePip = onTogglePip;

        Focusable = true;
        KeyDown += OnPlayerKeyDown;

        var openExtFallbackBtn = new Button { Content = Prism.Core.I18n.L10n.T("Открыть во внешнем плеере", "Відкрити у зовнішньому плеєрі", "Open in external player"), Classes = { "accent" } };
        openExtFallbackBtn.Click += (_, _) => LaunchExternal(null);
        var openBinBtn = new Button { Content = Prism.Core.I18n.L10n.T("Открыть папку модуля", "Відкрити папку модуля", "Open module folder") };
        openBinBtn.Click += (_, _) =>
        {
            Directory.CreateDirectory(MpvLibraryLocator.LocalBinDir);
            UiFactory.OpenInExplorer(MpvLibraryLocator.LocalBinDir);
        };
        _missingMpvBanner.Background = new SolidColorBrush(Color.Parse("#EE141720"));
        _missingMpvBanner.BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF"));
        _missingMpvBanner.BorderThickness = new Thickness(1);
        _missingMpvBanner.CornerRadius = new CornerRadius(14);
        _missingMpvBanner.Padding = new Thickness(24);
        _missingMpvBanner.HorizontalAlignment = HorizontalAlignment.Center;
        _missingMpvBanner.VerticalAlignment = VerticalAlignment.Center;
        _missingMpvBanner.Child = new StackPanel
        {
            Spacing = 12,
            MaxWidth = 520,
            Children =
            {
                new TextBlock
                {
                    Text = OperatingSystem.IsWindows()
                        ? Prism.Core.I18n.L10n.T("Не найден встроенный модуль libmpv-2.dll", "Не знайдено вбудований модуль libmpv-2.dll", "Embedded module libmpv-2.dll not found")
                        : Prism.Core.I18n.L10n.T("Не найдена библиотека libmpv.so.2", "Не знайдено бібліотеку libmpv.so.2", "Library libmpv.so.2 not found"),
                    FontSize = 18,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White
                },
                new TextBlock
                {
                    Text = OperatingSystem.IsWindows()
                        ? Prism.Core.I18n.L10n.T($"Поместите libmpv-2.dll рядом с PrismDesktop.exe или в {MpvLibraryLocator.LocalBinDir}, либо выберите внешний плеер.", $"Помістіть libmpv-2.dll поруч із PrismDesktop.exe або в {MpvLibraryLocator.LocalBinDir}, або оберіть зовнішній плеєр.", $"Place libmpv-2.dll next to PrismDesktop.exe or in {MpvLibraryLocator.LocalBinDir}, or choose an external player.")
                        : Prism.Core.I18n.L10n.T("Установите системный пакет libmpv (например: sudo apt install libmpv2 или pacman -S mpv) либо выберите внешний плеер.", "Встановіть системний пакет libmpv (наприклад: sudo apt install libmpv2 або pacman -S mpv) або оберіть зовнішній плеєр.", "Install the system libmpv package (e.g., sudo apt install libmpv2 or pacman -S mpv) or select an external player."),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brushes.LightGray
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { openExtFallbackBtn, openBinBtn } }
            }
        };

        if (OperatingSystem.IsWindows())
        {
            Content = new Grid
            {
                Background = Brushes.Black,
                Children = { _videoHost, _missingMpvBanner }
            };

            _videoHost.HandleCreated += hwnd =>
            {
                var hw = _container.SettingsRepo.CurrentSettings.HardwareDecoding;
                Dispatcher.UIThread.Post(() =>
                {
                    if (_disposed) return;
                    if (_mpv.Initialize(hwnd, hw))
                        LoadCurrentEpisode();
                    else
                        _missingMpvBanner.IsVisible = true;
                });
            };
        }
        else
        {
            var s = _container.SettingsRepo.CurrentSettings;
            var step = Math.Max(5, s.RewindSeconds);
            var skipSec = Math.Max(15, s.IntroSkipSeconds);
            _hud = new PlayerHudContent(step, skipSec);
            _hud.CursorChanged += c => Cursor = c;
            WireHud(_hud);

            _glHost.BindEngine(_mpv, s.HardwareDecoding);
            _glHost.Ready += ok =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_disposed) return;
                    if (ok)
                        LoadCurrentEpisode();
                    else
                        _missingMpvBanner.IsVisible = true;
                });
            };

            Content = new Grid
            {
                Background = Brushes.Black,
                Children = { _glHost, _hud, _missingMpvBanner }
            };
        }

        AttachedToVisualTree += OnAttached;
        DetachedFromVisualTree += (_, _) => DestroyHudOverlay();

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _tickTimer.Tick += OnTick;
        _tickTimer.Start();

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += (_, _) =>
        {
            if (_nextCountdownSec is null) { _countdownTimer.Stop(); return; }
            var nextIdx = _queue.CurrentIndex + 1;
            if (_nextCountdownSec <= 1)
            {
                _nextCountdownSec = null;
                _countdownTimer.Stop();
                _hud?.UpdateCountdown(null, null);
                SwitchToEpisode(nextIdx);
            }
            else
            {
                _nextCountdownSec--;
                var nextTitle = _queue.Items is not null && nextIdx < _queue.Items.Count ? _queue.Items[nextIdx].Title : "";
                _hud?.UpdateCountdown(_nextCountdownSec, nextTitle);
            }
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

    private void WireHud(PlayerHudContent hud)
    {
        hud.AttachProviders(
            () => _mpv.GetTracks(),
            () => (_queue, _speed, _boostDb, _aspectMode),
            () =>
            {
                var item = CurrentItem();
                return _container.OnlineSubtitles.SearchAsync(_queue.CardId, _queue.MediaType, item.Season, item.Episode);
            },
            sub => _container.OnlineSubtitles.DownloadToTempAsync(sub),
            () => _nightModeAudio);

        hud.ClosePlayerRequested += () => _onClose();
        hud.PlayPauseRequested += () => _mpv.TogglePause();
        hud.SeekRelativeRequested += delta => SeekWithCooldown(delta, relative: true);
        hud.SeekAbsoluteRequested += sec => SeekWithCooldown(sec, relative: false);
        hud.VolumeChangedRequested += vol =>
        {
            _volume = Math.Clamp(vol, 0, 100);
            _mpv.SetVolume(_volume);
        };
        hud.MuteToggleRequested += ToggleMute;
        hud.FullscreenToggleRequested += ToggleFullscreen;
        hud.PipToggleRequested += TogglePip;
        hud.ScreenshotRequested += CaptureScreenshot;
        hud.SwitchEpisodeRequested += rel => SwitchToEpisode(_queue.CurrentIndex + rel);
        var unitSec = Prism.Core.I18n.L10n.T("с", "с", "s");
        hud.SetAudioTrackRequested += id =>
        {
            _mpv.SetAudioTrack(id);
            _hud?.ShowFeedback(Prism.Core.I18n.L10n.T($"Аудиодорожка #{id}", $"Аудіодоріжка #{id}", $"Audio track #{id}"));
        };
        hud.SetSubtitleTrackRequested += id =>
        {
            _mpv.SetSubtitleTrack(id);
            _hud?.ShowFeedback(id <= 0
                ? Prism.Core.I18n.L10n.T("Субтитры выкл", "Субтитри вимкн", "Subtitles off")
                : $"{Prism.Core.I18n.L10n.Current.Subtitles} #{id}");
        };
        hud.AddSubtitleFileRequested += path =>
        {
            _mpv.AddExternalSubtitle(path);
            _hud?.ShowFeedback(Prism.Core.I18n.L10n.T($"Загружены субтитры: {Path.GetFileName(path)}", $"Завантажено субтитри: {Path.GetFileName(path)}", $"Loaded subtitles: {Path.GetFileName(path)}"));
        };
        hud.SetSpeedRequested += spd =>
        {
            _speed = spd;
            _mpv.SetSpeed(spd);
            _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
            _hud?.ShowFeedback($"{Prism.Core.I18n.L10n.Current.Speed} {spd:0.##}x");
        };
        hud.SetBoostRequested += db =>
        {
            _boostDb = db;
            _mpv.SetAudioFilters(db, _nightModeAudio);
            _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
            _hud?.ShowFeedback(db <= 0.1f
                ? Prism.Core.I18n.L10n.T("Усиление выкл", "Підсилення вимкн", "Boost off")
                : Prism.Core.I18n.L10n.T($"Усиление +{db:0} dB", $"Підсилення +{db:0} dB", $"Boost +{db:0} dB"));
        };
        hud.SetNightModeRequested += enabled =>
        {
            _nightModeAudio = enabled;
            _container.SettingsRepo.UpdateSettings(s => s with { NightModeAudio = enabled });
            _mpv.SetAudioFilters(_boostDb, _nightModeAudio);
            _hud?.ShowFeedback($"{L10n.Current.NightModeDrc}: {(enabled ? L10n.T("Вкл", "Увімк", "On") : L10n.T("Выкл", "Вимк", "Off"))}");
        };
        hud.SetSleepTimerMinutesRequested += mins =>
        {
            _sleepEndOfEpisode = false;
            _sleepTargetUtcMs = mins > 0 ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + mins * 60_000L : null;
            _lastSleepBadge = null;
            UpdateSleepBadgeAndFeedback(mins > 0
                ? L10n.T($"Таймер сна: {mins} мин", $"Таймер сну: {mins} хв", $"Sleep timer: {mins}m")
                : L10n.T("Таймер сна выкл", "Таймер сну вимкн", "Sleep timer off"));
        };
        hud.SetSleepEndOfEpisodeRequested += enabled =>
        {
            _sleepTargetUtcMs = null;
            _sleepEndOfEpisode = enabled;
            _lastSleepBadge = null;
            UpdateSleepBadgeAndFeedback(enabled
                ? L10n.Current.SleepEndOfEpisode
                : L10n.T("Таймер сна выкл", "Таймер сну вимкн", "Sleep timer off"));
        };
        hud.AdjustAudioDelayRequested += delta =>
        {
            _audioDelaySec = Math.Abs(delta) < 0.001 ? 0 : Math.Round(_audioDelaySec + delta, 2);
            _mpv.SetAudioDelay(_audioDelaySec);
            _hud?.ShowFeedback(Prism.Core.I18n.L10n.T($"Задержка аудио: {_audioDelaySec:+0.0;-0.0;0}с", $"Затримка аудіо: {_audioDelaySec:+0.0;-0.0;0}с", $"Audio delay: {_audioDelaySec:+0.0;-0.0;0}s"));
        };
        hud.AdjustSubtitleDelayRequested += delta =>
        {
            _subDelaySec = Math.Abs(delta) < 0.001 ? 0 : Math.Round(_subDelaySec + delta, 2);
            _mpv.SetSubtitleDelay(_subDelaySec);
            _hud?.ShowFeedback(Prism.Core.I18n.L10n.T($"Задержка субтитров: {_subDelaySec:+0.0;-0.0;0}с", $"Затримка субтитрів: {_subDelaySec:+0.0;-0.0;0}с", $"Subtitle delay: {_subDelaySec:+0.0;-0.0;0}s"));
        };
        hud.SetSubtitleScaleRequested += scale =>
        {
            _mpv.SetSubtitleScale(scale);
            _hud?.ShowFeedback(Prism.Core.I18n.L10n.T($"Размер субтитров: {(int)(scale * 100)}%", $"Розмір субтитрів: {(int)(scale * 100)}%", $"Subtitle size: {(int)(scale * 100)}%"));
        };
        hud.SetPictureValuesRequested += (b, c, sat, g) => _mpv.SetPictureValues(b, c, sat, g);
        hud.CycleAspectRequested += () =>
        {
            _aspectMode = (_aspectMode + 1) % 4;
            _mpv.SetAspectMode(_aspectMode);
            _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
            var label = _aspectMode switch
            {
                1 => Prism.Core.I18n.L10n.T("Обрезать", "Обрізати", "Crop"),
                2 => Prism.Core.I18n.L10n.T("Растянуть", "Розтягнути", "Stretch"),
                3 => "16:9",
                _ => Prism.Core.I18n.L10n.T("Вписать", "Вписати", "Fit")
            };
            _hud?.ShowFeedback($"{Prism.Core.I18n.L10n.Current.AspectMode}: {label}");
        };
        hud.DownloadRequested += async () =>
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
            _hud?.ShowFeedback(Prism.Core.I18n.L10n.T($"Добавлено в загрузки: {cur.Title}", $"Додано до завантажень: {cur.Title}", $"Added to downloads: {cur.Title}"));
        };
        hud.OpenExternalRequested += exe => LaunchExternal(exe);
        hud.ForwardKeyDown += ke => OnPlayerKeyDown(this, ke);
        hud.HudWoken += () => hud.UpdatePlaybackState(_lastPos, _lastDur, _lastPaused, _lastBuffering, _seekCooldownUntilMs, _lastStats, _isFullscreen);
        hud.ResumeConfirmed += () =>
        {
            _resumePromptCts?.Cancel();
            _resumePromptCts = null;
            var sec = _pendingResumeSec;
            _pendingResumeSec = null;
            _hud?.HideResumePrompt();
            if (sec is > 0)
                SeekWithCooldown(sec.Value, relative: false);
        };
        hud.ResumeDismissed += () =>
        {
            _resumePromptCts?.Cancel();
            _resumePromptCts = null;
            _pendingResumeSec = null;
            _hud?.HideResumePrompt();
        };

        var cur = CurrentItem();
        var epLabel = cur.Season > 0 && cur.Episode > 0 ? $"S{cur.Season:00}E{cur.Episode:00}" : "";
        hud.UpdateMetadata(cur.Title, epLabel, _queue.Items is { Count: > 1 }, _queue.Items is not null && _queue.CurrentIndex + 1 < _queue.Items.Count);
        hud.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
        hud.SetVolumeVisual(_volume, _isMuted);
    }

    private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        Focus();
        if (_disposed) return;

        if (!OperatingSystem.IsWindows())
        {
            _hud?.Focus();
            return;
        }

        if (_hudWindow is not null) return;
        _ownerWindow = TopLevel.GetTopLevel(this) as Window;
        if (_ownerWindow is null) return;

        var s = _container.SettingsRepo.CurrentSettings;
        var step = Math.Max(5, s.RewindSeconds);
        var skipSec = Math.Max(15, s.IntroSkipSeconds);
        _hudWindow = new PlayerHudWindow(step, skipSec);
        _hud = _hudWindow.Hud;
        WireHud(_hud);

        _ownerWindow.PositionChanged += OnOwnerBoundsChanged;
        _ownerWindow.PropertyChanged += OnOwnerPropertyChanged;
        PropertyChanged += OnSelfPropertyChanged;

        SyncHudBounds();
        _hudWindow.Show(_ownerWindow);
        Dispatcher.UIThread.Post(SyncHudBounds, DispatcherPriority.Render);
    }

    private void OnOwnerBoundsChanged(object? sender, PixelPointEventArgs e) => SyncHudBounds();

    private void OnOwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty || e.Property == Visual.BoundsProperty || e.Property == Visual.IsVisibleProperty)
            SyncHudBounds();
    }

    private void OnSelfPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty)
            SyncHudBounds();
    }

    private void SyncHudBounds()
    {
        if (_disposed || _hudWindow is null || _ownerWindow is null) return;
        if (!_ownerWindow.IsVisible || _ownerWindow.WindowState == WindowState.Minimized || Bounds.Width < 20 || Bounds.Height < 20)
        {
            if (_hudWindow.IsVisible) _hudWindow.Hide();
            _lastHudTopLeft = null;
            return;
        }

        try
        {
            var topLeft = this.PointToScreen(new Point(0, 0));
            if (!_hudWindow.IsVisible) _hudWindow.Show(_ownerWindow);
            if (_lastHudTopLeft != topLeft && _hudWindow.Position != topLeft)
            {
                _hudWindow.Position = topLeft;
                _lastHudTopLeft = topLeft;
            }
            if (Math.Abs(_lastHudSize.Width - Bounds.Width) > 0.5 || Math.Abs(_hudWindow.Width - Bounds.Width) > 0.5)
                _hudWindow.Width = Bounds.Width;
            if (Math.Abs(_lastHudSize.Height - Bounds.Height) > 0.5 || Math.Abs(_hudWindow.Height - Bounds.Height) > 0.5)
                _hudWindow.Height = Bounds.Height;
            _lastHudSize = Bounds.Size;
        }
        catch { /* ignore during teardown */ }
    }

    private void DestroyHudOverlay()
    {
        PropertyChanged -= OnSelfPropertyChanged;
        if (_ownerWindow is not null)
        {
            _ownerWindow.PositionChanged -= OnOwnerBoundsChanged;
            _ownerWindow.PropertyChanged -= OnOwnerPropertyChanged;
            _ownerWindow = null;
        }
        if (_hudWindow is not null)
        {
            try { _hudWindow.Close(); } catch { }
            _hudWindow = null;
        }
        _hud = null;
    }

    private void SeekWithCooldown(double seconds, bool relative)
    {
        _seekCooldownUntilMs = Environment.TickCount64 + 900;
        if (relative)
        {
            _mpv.SeekRelative(seconds);
            var sign = seconds >= 0 ? "+" : "";
            var unitSec = L10n.T("с", "с", "s");
            _hud?.ShowFeedback($"{sign}{(int)seconds}{unitSec}");
        }
        else
        {
            _mpv.SeekAbsolute(seconds);
        }
    }

    private PlaybackEpisodeItem CurrentItem()
    {
        var list = _queue.Items;
        if (list is not null && _queue.CurrentIndex >= 0 && _queue.CurrentIndex < list.Count)
            return list[_queue.CurrentIndex];
        return new PlaybackEpisodeItem(_activeTitle, _activeUrl);
    }

    private bool _richMetaFetched;

    private async Task EnsureRichMetadataAsync()
    {
        if (_richMetaFetched || _queue.CardId <= 0) return;
        var needsEnrich = string.IsNullOrWhiteSpace(_queue.MediaTitle)
                          || string.IsNullOrWhiteSpace(_queue.PosterPath)
                          || string.IsNullOrWhiteSpace(_queue.PgRating)
                          || _queue.RuntimeMinutes <= 0
                          || string.IsNullOrWhiteSpace(_queue.ExternalRatingSummary);
        if (!needsEnrich)
        {
            _richMetaFetched = true;
            return;
        }
        _richMetaFetched = true;

        try
        {
            var detail = await _container.Tmdb.LoadMediaDetailAsync(_queue.CardId, _queue.MediaType);
            if (detail is null || _disposed) return;

            var ext = await _container.Ratings.FetchRatingsAsync(
                detail.Item.Id,
                detail.Item.MediaType,
                detail.Item.ImdbId,
                detail.Item.ImdbRating,
                detail.Item.KpRating);
            if (_disposed) return;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(ext.ImdbRating)) parts.Add($"IMDb {ext.ImdbRating}");
            if (!string.IsNullOrWhiteSpace(ext.KpRating)) parts.Add($"{L10n.T("КП", "КП", "KP")} {ext.KpRating}");
            var extSummary = parts.Count > 0 ? string.Join(" • ", parts) : _queue.ExternalRatingSummary;

            _queue = _queue with
            {
                PosterPath = string.IsNullOrWhiteSpace(_queue.PosterPath) ? detail.Item.PosterPath : _queue.PosterPath,
                MediaTitle = string.IsNullOrWhiteSpace(_queue.MediaTitle) ? detail.Item.Title : _queue.MediaTitle,
                Year = string.IsNullOrWhiteSpace(_queue.Year) ? detail.Item.Year : _queue.Year,
                VoteAverage = _queue.VoteAverage > 0.1 ? _queue.VoteAverage : detail.Item.VoteAverage,
                PgRating = string.IsNullOrWhiteSpace(_queue.PgRating) ? detail.PgRating : _queue.PgRating,
                RuntimeMinutes = _queue.RuntimeMinutes > 0 ? _queue.RuntimeMinutes : detail.RuntimeMinutes,
                ExternalRatingSummary = extSummary
            };

            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                var cur = CurrentItem();
                var epLabel = cur.Season > 0 && cur.Episode > 0 ? $"S{cur.Season:00}E{cur.Episode:00}" : "";
                var displayTitle = !string.IsNullOrWhiteSpace(_queue.MediaTitle) ? _queue.MediaTitle : cur.Title;
                _hud?.UpdateMetadata(
                    displayTitle,
                    epLabel,
                    _queue.Items is { Count: > 1 },
                    _queue.Items is not null && _queue.CurrentIndex + 1 < _queue.Items.Count);
                _smtc.UpdateNowPlaying(displayTitle, epLabel, !_lastPaused);
                _discordRpc.SetWatching(BuildDiscordWatchInfo(_lastPos, _lastDur, _lastPaused), force: true);
            });
        }
        catch { /* non-fatal enrichment */ }
    }

    private DiscordWatchInfo BuildDiscordWatchInfo(double posSec, double durSec, bool paused)
    {
        var cur = CurrentItem();
        var s = _container.SettingsRepo.CurrentSettings;
        var cleanTitle = !string.IsNullOrWhiteSpace(_queue.MediaTitle) ? _queue.MediaTitle! : cur.Title;
        var epLabel = cur.Season > 0 && cur.Episode > 0
            ? $"S{cur.Season:00}E{cur.Episode:00}"
            : null;
        var posterUrl = string.IsNullOrWhiteSpace(_queue.PosterPath)
            ? null
            : TmdbApi.ImageUrl(_queue.PosterPath, "w500", s);

        return new DiscordWatchInfo(
            Title: cleanTitle,
            Year: _queue.Year,
            EpisodeLabel: epLabel,
            PosterUrl: posterUrl,
            VoteAverage: _queue.VoteAverage,
            ExternalRatingSummary: _queue.ExternalRatingSummary,
            PgRating: _queue.PgRating,
            RuntimeMinutes: _queue.RuntimeMinutes,
            CardId: _queue.CardId,
            MediaType: _queue.MediaType,
            PositionSec: posSec,
            DurationSec: durSec,
            Paused: paused);
    }

    private void LoadCurrentEpisode()
    {
        var cur = CurrentItem();
        _activeUrl = cur.StreamUrl;
        _activeTitle = cur.Title;
        _lastPos = 0;
        _lastDur = 0;
        _lastBuffering = true;
        _lastStats = null;
        _autoAdvanced = false;
        _nextCountdownSec = null;
        _aniSkipIntervals = new();
        _lastDisplayedAniSkip = null;
        _lastAutoSkippedId = null;
        _smartNextEnqueued = false;
        _traktStarted = false;
        _traktScrobbled = false;
        _shikiScrobbled = false;
        _resumePromptCts?.Cancel();
        _resumePromptCts = null;
        _pendingResumeSec = null;
        _countdownTimer.Stop();
        _hud?.UpdateCountdown(null, null);
        _hud?.UpdateAniSkipState(null);
        _hud?.HideResumePrompt();

        var epLabel = cur.Season > 0 && cur.Episode > 0 ? $"S{cur.Season:00}E{cur.Episode:00}" : "";
        var displayTitle = !string.IsNullOrWhiteSpace(_queue.MediaTitle) ? _queue.MediaTitle! : cur.Title;
        _hud?.UpdateMetadata(
            displayTitle,
            epLabel,
            _queue.Items is { Count: > 1 },
            _queue.Items is not null && _queue.CurrentIndex + 1 < _queue.Items.Count);

        _ = Task.Run(() =>
        {
            _mpv.LoadFile(cur.StreamUrl);
            _mpv.SetAudioFilters(_boostDb, _nightModeAudio);
            _mpv.SetSpeed(_speed);
            _mpv.SetVolume(_volume);
            _mpv.SetMute(_isMuted);
        });

        _smtc.UpdateNowPlaying(displayTitle, epLabel, true);
        _discordRpc.SetWatching(BuildDiscordWatchInfo(0, _queue.RuntimeMinutes * 60.0, false), force: true);

        _ = EnsureRichMetadataAsync();
        _ = LoadAniSkipForEpisodeAsync(cur);
        _ = RestoreTimelineIfSavedAsync(cur);
    }

    private async Task RestoreTimelineIfSavedAsync(PlaybackEpisodeItem cur)
    {
        if (_queue.CardId <= 0) return;
        var key = PrismRepository.TimelineKey(_queue.CardId, _queue.MediaType, cur.Season, cur.Episode);
        var saved = await _container.Database.GetTimelineAsync(key);
        if (saved is null || saved.PositionMs <= 10_000 || saved.Percent >= 95 || _disposed) return;

        var mode = _container.SettingsRepo.CurrentSettings.ResumeMode;
        if (mode == ResumeMode.Continue)
        {
            await Task.Delay(900);
            if (!_disposed) SeekWithCooldown(saved.PositionMs / 1000.0, relative: false);
        }
        else if (mode == ResumeMode.Ask)
        {
            await Task.Delay(900);
            if (_disposed) return;
            var resumeSec = saved.PositionMs / 1000.0;
            _pendingResumeSec = resumeSec;
            _resumePromptCts?.Cancel();
            var cts = new CancellationTokenSource();
            _resumePromptCts = cts;
            var label = FormatTime(resumeSec);
            Dispatcher.UIThread.Post(() =>
            {
                if (!_disposed && !cts.IsCancellationRequested)
                    _hud?.ShowResumePrompt(label);
            });
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(12), cts.Token);
                if (!_disposed && !cts.IsCancellationRequested)
                {
                    _pendingResumeSec = null;
                    Dispatcher.UIThread.Post(() => _hud?.HideResumePrompt());
                }
            }
            catch (OperationCanceledException)
            {
                // user responded or episode changed
            }
        }
    }

    private static string FormatTime(double sec)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, sec));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }

    private void SwitchToEpisode(int newIndex)
    {
        var list = _queue.Items;
        if (list is null || newIndex < 0 || newIndex >= list.Count) return;
        if (_lastDur > 0) SaveCurrentTimeline(_lastPos, _lastDur);
        else SaveCurrentTimeline();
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
            var isBuffering = buffering || dur <= 0;
            var hudVisible = _hud?.IsHudVisible ?? false;

            _tickCount++;
            if (_tickCount % 10 == 0 && dur > 0) SaveCurrentTimeline(pos, dur);

            // Avoid polling TorrServer HTTP JSON repeatedly when HUD is hidden and playback is smooth.
            if (!string.IsNullOrWhiteSpace(_queue.TorrHash) && (isBuffering || (hudVisible && _tickCount % 6 == 0)))
            {
                _lastStats = await _container.TorrServer.GetLiveStatsAsync(_queue.TorrHash);
            }

            if (_disposed) return;

            var stateChanged = paused != _lastPaused || isBuffering != _lastBuffering;
            var durLoadedNow = _lastDur <= 0 && dur > 0;
            _lastPos = pos;
            _lastDur = dur;
            _lastPaused = paused;
            _lastBuffering = isBuffering;

            // Sleep timer countdown
            if (_sleepTargetUtcMs is { } sleepTarget)
            {
                var remMs = sleepTarget - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (remMs <= 0)
                {
                    _sleepTargetUtcMs = null;
                    _lastSleepBadge = null;
                    _hud?.UpdateSleepTimerBadge(null);
                    _mpv.SetPaused(true);
                    _hud?.ShowFeedback(L10n.Current.SleepTimerTitle);
                }
                else
                {
                    var remSec = (int)(remMs / 1000);
                    var badge = $"{remSec / 60:00}:{remSec % 60:00}";
                    if (badge != _lastSleepBadge)
                    {
                        _lastSleepBadge = badge;
                        _hud?.UpdateSleepTimerBadge(badge);
                    }
                }
            }

            // AniSkip & Smart Downloads & Tracker Auto-Scrobble
            if (dur > 0)
            {
                var settings = _container.SettingsRepo.CurrentSettings;
                var pct = (pos / dur) * 100.0;

                if (_aniSkipIntervals.Count > 0 && settings.AniSkipEnabled)
                {
                    var posMs = (long)(pos * 1000.0);
                    var hit = _aniSkipIntervals.FirstOrDefault(x => posMs >= x.StartMs && posMs < x.EndMs - 1500);
                    if (!Equals(hit, _lastDisplayedAniSkip))
                    {
                        _lastDisplayedAniSkip = hit;
                        _hud?.UpdateAniSkipState(hit);
                    }
                    if (hit is not null && settings.AutoSkipIntro)
                    {
                        var skipKey = $"{hit.SkipType}_{hit.StartMs}";
                        if (_lastAutoSkippedId != skipKey)
                        {
                            _lastAutoSkippedId = skipKey;
                            SeekWithCooldown(hit.EndMs / 1000.0, relative: false);
                            _hud?.ShowFeedback(L10n.T($"Автопропуск: {hit.Label}", $"Автопропуск: {hit.Label}", $"Auto-skipped: {hit.Label}"));
                        }
                    }
                }

                if (!_smartNextEnqueued && settings.SmartDownloadsEnabled && pct >= 35.0 &&
                    _queue.Items is { Count: > 0 } items && _queue.CurrentIndex + 1 < items.Count)
                {
                    _smartNextEnqueued = true;
                    var next = items[_queue.CurrentIndex + 1];
                    _ = _container.DownloadManager.EnqueueSmartNextIfEligibleAsync(new DownloadRequest(
                        next.StreamUrl,
                        next.Title,
                        SourceType: string.IsNullOrWhiteSpace(_queue.TorrHash) ? "ONLINE" : "TORRENT",
                        CardId: _queue.CardId,
                        MediaType: _queue.MediaType,
                        Season: next.Season,
                        Episode: next.Episode,
                        PosterPath: _queue.PosterPath,
                        TorrHash: _queue.TorrHash,
                        TorrFileId: next.FileIndex));
                }

                if (settings.TraktAutoScrobble)
                {
                    if (!_traktStarted)
                    {
                        _traktStarted = true;
                        _ = TryScrobbleTraktAsync("start", pct);
                    }
                    else if (paused != _lastPaused || stateChanged)
                    {
                        _ = TryScrobbleTraktAsync(paused ? "pause" : "start", pct);
                    }
                    if (!_traktScrobbled && pct >= 85.0)
                    {
                        _traktScrobbled = true;
                        _ = TryScrobbleTraktAsync("stop", pct);
                    }
                }

                if (!_shikiScrobbled && pct >= 88.0 && settings.ShikimoriAutoScrobble &&
                    !string.IsNullOrWhiteSpace(settings.ShikimoriAccessToken) && _resolvedMalId > 0)
                {
                    _shikiScrobbled = true;
                    var epNum = Math.Max(1, CurrentItem().Episode);
                    _ = _container.TrackerSync.ScrobbleShikimoriEpisodeAsync(settings.ShikimoriAccessToken, _resolvedMalId, epNum);
                }
            }

            if (hudVisible || isBuffering || stateChanged)
            {
                _hud?.UpdatePlaybackState(pos, dur, paused, isBuffering, _seekCooldownUntilMs, _lastStats, _isFullscreen);
            }

            if (dur > 0 || stateChanged)
            {
                _discordRpc.SetWatching(BuildDiscordWatchInfo(pos, dur, paused), force: durLoadedNow || stateChanged);
            }

            if (eof && _sleepEndOfEpisode)
            {
                _sleepEndOfEpisode = false;
                _lastSleepBadge = null;
                _hud?.UpdateSleepTimerBadge(null);
                _mpv.SetPaused(true);
                _hud?.ShowFeedback(L10n.Current.SleepEndOfEpisode);
            }
            else if (eof && !_autoAdvanced && _container.SettingsRepo.CurrentSettings.AutoPlayNextEpisode &&
                _queue.Items is not null && _queue.CurrentIndex + 1 < _queue.Items.Count)
            {
                _autoAdvanced = true;
                _nextCountdownSec = 5;
                var nextIdx = _queue.CurrentIndex + 1;
                _hud?.UpdateCountdown(5, _queue.Items[nextIdx].Title);
                _countdownTimer.Start();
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

    private void ToggleMute()
    {
        _isMuted = !_isMuted;
        _mpv.SetMute(_isMuted);
        _hud?.SetVolumeVisual(_volume, _isMuted);
        _hud?.ShowFeedback(_isMuted
            ? L10n.T("Звук выкл", "Звук вимкн", "Muted")
            : L10n.T($"Громкость {_volume}%", $"Гучність {_volume}%", $"Volume {_volume}%"));
    }

    private void OnPlayerKeyDown(object? sender, KeyEventArgs e)
    {
        _hud?.WakeHud();
        var step = Math.Max(5, _container.SettingsRepo.CurrentSettings.RewindSeconds);
        switch (e.Key)
        {
            case Key.Space: case Key.K: _mpv.TogglePause(); e.Handled = true; break;
            case Key.Left: SeekWithCooldown(-step, relative: true); e.Handled = true; break;
            case Key.Right: SeekWithCooldown(step, relative: true); e.Handled = true; break;
            case Key.Up:
                _volume = Math.Min(100, _volume + 5);
                _mpv.SetVolume(_volume);
                _hud?.SetVolumeVisual(_volume, _isMuted);
                _hud?.ShowFeedback(L10n.T($"Громкость {_volume}%", $"Гучність {_volume}%", $"Volume {_volume}%"));
                e.Handled = true;
                break;
            case Key.Down:
                _volume = Math.Max(0, _volume - 5);
                _mpv.SetVolume(_volume);
                _hud?.SetVolumeVisual(_volume, _isMuted);
                _hud?.ShowFeedback(L10n.T($"Громкость {_volume}%", $"Гучність {_volume}%", $"Volume {_volume}%"));
                e.Handled = true;
                break;
            case Key.M: ToggleMute(); e.Handled = true; break;
            case Key.F: case Key.F11: ToggleFullscreen(); e.Handled = true; break;
            case Key.I: TogglePip(); e.Handled = true; break;
            case Key.S: CaptureScreenshot(); e.Handled = true; break;
            case Key.H: _hud?.ToggleHudVisibility(); e.Handled = true; break;
            case Key.OemOpenBrackets:
                _speed = Math.Max(0.25, Math.Round(_speed - 0.25, 2));
                _mpv.SetSpeed(_speed);
                _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
                _hud?.ShowFeedback($"{L10n.Current.Speed} {_speed:0.##}x");
                e.Handled = true;
                break;
            case Key.OemCloseBrackets:
                _speed = Math.Min(3.0, Math.Round(_speed + 0.25, 2));
                _mpv.SetSpeed(_speed);
                _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
                _hud?.ShowFeedback($"{L10n.Current.Speed} {_speed:0.##}x");
                e.Handled = true;
                break;
            case Key.N: SwitchToEpisode(_queue.CurrentIndex + 1); e.Handled = true; break;
            case Key.P: SwitchToEpisode(_queue.CurrentIndex - 1); e.Handled = true; break;
            case Key.Escape:
                if (_isPip) TogglePip();
                else if (_isFullscreen) ToggleFullscreen();
                else _onClose();
                e.Handled = true;
                break;
        }
    }

    public LanRemoteStatusDto GetRemoteStatus()
    {
        var displayTitle = !string.IsNullOrWhiteSpace(_queue.MediaTitle) ? _queue.MediaTitle! : _activeTitle;
        return new LanRemoteStatusDto(
            Active: !_disposed,
            Playing: !_lastPaused,
            Paused: _lastPaused,
            Title: displayTitle,
            PositionMs: (long)(_lastPos * 1000.0),
            DurationMs: (long)(_lastDur * 1000.0),
            Volume: _volume);
    }

    public void ExecuteRemoteCommand(string action, long value)
    {
        if (_disposed) return;
        _hud?.WakeHud();
        switch (action.Trim().ToLowerInvariant())
        {
            case "toggle":
                _mpv.TogglePause();
                break;
            case "play":
                _mpv.SetPaused(false);
                break;
            case "pause":
                _mpv.SetPaused(true);
                break;
            case "seek":
                SeekWithCooldown(value / 1000.0, relative: true);
                break;
            case "seek_abs":
                SeekWithCooldown(Math.Max(0, value) / 1000.0, relative: false);
                break;
            case "volume":
                _volume = Math.Clamp((int)value, 0, 100);
                _mpv.SetVolume(_volume);
                _hud?.SetVolumeVisual(_volume, _isMuted);
                _hud?.ShowFeedback(L10n.T($"Громкость {_volume}%", $"Гучність {_volume}%", $"Volume {_volume}%"));
                break;
            case "next":
                SwitchToEpisode(_queue.CurrentIndex + 1);
                break;
            case "prev":
                SwitchToEpisode(_queue.CurrentIndex - 1);
                break;
            case "fullscreen":
                ToggleFullscreen();
                break;
            case "stop":
                _onClose();
                break;
        }
    }

    private void ToggleFullscreen()
    {
        if (_isPip)
        {
            _isPip = false;
            _onTogglePip?.Invoke(false);
        }
        _isFullscreen = !_isFullscreen;
        _onToggleFullscreen(_isFullscreen);
        _hud?.WakeHud();
        Dispatcher.UIThread.Post(SyncHudBounds, DispatcherPriority.Render);
        Dispatcher.UIThread.Post(SyncHudBounds, DispatcherPriority.Background);
    }

    private void TogglePip()
    {
        if (_onTogglePip is null) return;
        if (_isFullscreen)
        {
            _isFullscreen = false;
            _onToggleFullscreen(false);
        }
        _isPip = !_isPip;
        _onTogglePip(_isPip);
        _hud?.ShowFeedback(_isPip
            ? L10n.T("Мини-плеер (поверх окон)", "Міні-плеєр (поверх вікон)", "Mini player (always on top)")
            : L10n.T("Обычный режим", "Звичайний режим", "Normal mode"));
        Dispatcher.UIThread.Post(SyncHudBounds, DispatcherPriority.Render);
        Dispatcher.UIThread.Post(SyncHudBounds, DispatcherPriority.Background);
    }

    private void CaptureScreenshot()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var dir = Path.Combine(string.IsNullOrWhiteSpace(pictures) ? Path.GetTempPath() : pictures, "Prism");
        var file = Path.Combine(dir, $"Prism_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        if (_mpv.TakeScreenshot(file))
            _hud?.ShowFeedback(L10n.T($"Скриншот сохранён: {Path.GetFileName(file)}", $"Скріншот збережено: {Path.GetFileName(file)}", $"Screenshot saved: {Path.GetFileName(file)}"));
        else
            _hud?.ShowFeedback(L10n.T("Не удалось сохранить скриншот", "Не вдалося зберегти скріншот", "Failed to save screenshot"));
    }

    private void LaunchExternal(string? explicitExePath)
    {
        _mpv.SetPaused(true);
        var path = explicitExePath ?? _container.SettingsRepo.CurrentSettings.ExternalPlayerPath;
        if (ExternalPlayerService.Launch(_activeUrl, _activeTitle, path))
        {
            _hud?.ShowFeedback(L10n.T("Запущено во внешнем плеере", "Запущено у зовнішньому плеєрі", "Launched in external player"));
        }
        else
        {
            _hud?.ShowFeedback(L10n.T("Не удалось запустить внешний плеер", "Не вдалося запустити зовнішній плеєр", "Failed to launch external player"));
        }
    }

    private void UpdateSleepBadgeAndFeedback(string feedback)
    {
        if (_sleepEndOfEpisode)
            _hud?.UpdateSleepTimerBadge("EP");
        else if (_sleepTargetUtcMs is { } target)
        {
            var remSec = Math.Max(0, (int)((target - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 1000));
            _hud?.UpdateSleepTimerBadge($"{remSec / 60:00}:{remSec % 60:00}");
        }
        else
            _hud?.UpdateSleepTimerBadge(null);

        _hud?.ShowFeedback(feedback);
    }

    private async Task LoadAniSkipForEpisodeAsync(PlaybackEpisodeItem cur)
    {
        try
        {
            var s = _container.SettingsRepo.CurrentSettings;
            var needMal = s.AniSkipEnabled || s.ShikimoriAutoScrobble;
            if (!needMal) return;

            if (_resolvedMalId <= 0)
            {
                var queryTitle = !string.IsNullOrWhiteSpace(_queue.MediaTitle) ? _queue.MediaTitle! : cur.Title;
                if (string.IsNullOrWhiteSpace(queryTitle)) return;
                var match = await _container.TrackerSync.LookupShikimoriAnimeAsync(queryTitle, "");
                if (match is not null)
                    _resolvedMalId = match.MalId;
            }

            if (_disposed || _resolvedMalId <= 0 || !s.AniSkipEnabled) return;
            var epNum = cur.Episode > 0 ? cur.Episode : 1;
            var intervals = await _container.TrackerSync.FetchAniSkipIntervalsAsync(_resolvedMalId, epNum);
            if (!_disposed)
                Dispatcher.UIThread.Post(() => _aniSkipIntervals = intervals);
        }
        catch
        {
            // non-fatal
        }
    }

    private Task TryScrobbleTraktAsync(string action, double progressPercent)
    {
        var s = _container.SettingsRepo.CurrentSettings;
        if (!s.TraktAutoScrobble || string.IsNullOrWhiteSpace(s.TraktClientId) ||
            string.IsNullOrWhiteSpace(s.TraktAccessToken) || _queue.CardId <= 0)
            return Task.CompletedTask;

        var cur = CurrentItem();
        return _container.TrackerSync.ScrobbleTraktAsync(
            s.TraktClientId,
            s.TraktAccessToken,
            action,
            _queue.CardId,
            _queue.MediaType,
            cur.Season,
            cur.Episode,
            Math.Clamp(progressPercent, 0, 100));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _resumePromptCts?.Cancel();
        _resumePromptCts = null;
        _tickTimer.Stop();
        _countdownTimer.Stop();
        if (_traktStarted && !_traktScrobbled && _lastDur > 0)
            _ = TryScrobbleTraktAsync("pause", (_lastPos / _lastDur) * 100.0);
        DestroyHudOverlay();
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
    private readonly DiscordRpcService? _discord;

    public SettingsView(
        PrismContainer container,
        Action onThemeChanged,
        Action<UpdateCheckResult> onShowUpdateDialog,
        AsyncImageService? images = null,
        DiscordRpcService? discord = null)
    {
        _container = container;
        _onThemeChanged = onThemeChanged;
        _onShowUpdateDialog = onShowUpdateDialog;
        _images = images;
        _discord = discord;

        var s = _container.SettingsRepo.CurrentSettings;
        var str = L10n.Current;
        var onTxt = L10n.T("Вкл", "Увімк", "On");
        var offTxt = L10n.T("Выкл", "Вимк", "Off");
        var root = new StackPanel { Margin = new Thickness(28, 20, 28, 36), Spacing = 18, MaxWidth = 920 };

        root.Children.Add(new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = str.SettingsTitle, FontSize = 26, FontWeight = FontWeight.Bold },
                new TextBlock
                {
                    Text = OperatingSystem.IsLinux()
                        ? "Linux Desktop (Fluent UI / Prism Cinema + OpenGL libmpv)"
                        : (WindowsThemeManager.IsWindows11
                            ? L10n.T("Обнаружена Windows 11 (поддерживается Mica и скруглённые углы)", "Виявлено Windows 11 (підтримується Mica та заокруглені кути)", "Windows 11 detected (Mica & rounded corners supported)")
                            : L10n.T("Обнаружена Windows 10 (используется Acrylic Fluent)", "Виявлено Windows 10 (використовується Acrylic Fluent)", "Windows 10 detected (using Acrylic Fluent)")),
                    FontSize = 12,
                    Opacity = 0.72
                }
            }
        });

        // ---- 1. Appearance & Catalog ----
        var styleOpts = new[]
        {
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.AutoOs, OperatingSystem.IsLinux() ? L10n.T("Авто (под систему)", "Авто (під систему)", "Auto (system)") : L10n.T("Авто (под стиль Windows)", "Авто (під стиль Windows)", "Auto (Windows style)")),
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.Windows11, "Windows 11 (Mica)"),
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.Windows10, "Windows 10 (Acrylic)"),
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.PrismCinema, L10n.T("Prism Cinema (Тёмная)", "Prism Cinema (Темна)", "Prism Cinema (Dark)"))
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
            new LabeledOption<ThemeMode>(ThemeMode.System, L10n.T("Системная", "Системна", "System")),
            new LabeledOption<ThemeMode>(ThemeMode.Dark, L10n.T("Тёмная", "Темна", "Dark")),
            new LabeledOption<ThemeMode>(ThemeMode.Light, L10n.T("Светлая", "Світла", "Light"))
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
            new LabeledOption<AccentPalette>(AccentPalette.SystemWindows, OperatingSystem.IsLinux() ? L10n.T("Системный / Золотой", "Системний / Золотий", "System / Gold") : L10n.T("Системный цвет Windows", "Системний колір Windows", "Windows system accent")),
            new LabeledOption<AccentPalette>(AccentPalette.PrismGold, L10n.T("Золотой Prism", "Золотий Prism", "Prism Gold")),
            new LabeledOption<AccentPalette>(AccentPalette.CinemaCrimson, L10n.T("Кино-красный", "Кіно-червоний", "Cinema Crimson")),
            new LabeledOption<AccentPalette>(AccentPalette.OceanBlue, L10n.T("Океанский синий", "Океанський синій", "Ocean Blue")),
            new LabeledOption<AccentPalette>(AccentPalette.Emerald, L10n.T("Изумрудный", "Смарагдовий", "Emerald")),
            new LabeledOption<AccentPalette>(AccentPalette.Violet, L10n.T("Фиолетовый", "Фіолетовий", "Violet"))
        };
        var accentBox = MakeCombo(accentOpts, x => x.Value == s.AccentPalette, 250);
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
            {
                _container.SettingsRepo.UpdateSettings(x => x with { AppLanguage = l.Value, TmdbLanguage = l.Value });
                L10n.SetLanguage(l.Value);
            }
        };

        var sourceOpts = new[]
        {
            new LabeledOption<string>("tmdb", L10n.T("TMDB (основной)", "TMDB (основний)", "TMDB (primary)")),
            new LabeledOption<string>("cub", "CUB.watch")
        };
        var sourceBox = MakeCombo(sourceOpts, x => x.Value == s.CatalogSource, 180);
        sourceBox.SelectionChanged += (_, _) =>
        {
            if (sourceBox.SelectedItem is LabeledOption<string> src)
                _container.SettingsRepo.UpdateSettings(x => x with { CatalogSource = src.Value });
        };

        var qualitySw = new ToggleSwitch { IsChecked = s.ShowCardQuality, OnContent = onTxt, OffContent = offTxt };
        qualitySw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ShowCardQuality = qualitySw.IsChecked == true });

        var reactSw = new ToggleSwitch { IsChecked = s.ShowCardReactions, OnContent = onTxt, OffContent = offTxt };
        reactSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ShowCardReactions = reactSw.IsChecked == true });

        root.Children.Add(SectionHeader("🎨", L10n.T("Оформление и каталог", "Оформлення та каталог", "Appearance & Catalog")));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow(L10n.T("Стиль окна", "Стиль вікна", "Window style"), L10n.T("Переключение между Windows 11 Mica, Windows 10 Acrylic и Prism Cinema", "Перемикання між Windows 11 Mica, Windows 10 Acrylic і Prism Cinema", "Switch between Windows 11 Mica, Windows 10 Acrylic, and Prism Cinema"), styleBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Тема оформления", "Тема оформлення", "Theme"), L10n.T("Тёмная, светлая или следование системным настройкам", "Темна, світла або за системними налаштуваннями", "Dark, light, or follow system settings"), themeBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Цветовой акцент", "Колірний акцент", "Accent color"), L10n.T("Цвет активных кнопок и выделений интерфейса", "Колір активних кнопок і виділень інтерфейсу", "Color of active buttons and UI highlights"), accentBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Язык интерфейса и каталога", "Мова інтерфейсу та каталогу", "Interface & catalog language"), L10n.T("Влияет на интерфейс, названия фильмов и постеры TMDB", "Впливає на інтерфейс, назви фільмів і постери TMDB", "Affects UI language, movie titles, and TMDB posters"), langBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Источник главной ленты", "Джерело головної стрічки", "Home feed source"), L10n.T("Откуда загружать подборки на главном экране", "Звідки завантажувати добірки на головному екрані", "Where to load collections on the home screen"), sourceBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Бейджи качества на карточках", "Бейджі якості на картках", "Quality badges on cards"), L10n.T("Показывать 4K / HDR / BDRip поверх постеров", "Показувати 4K / HDR / BDRip поверх постерів", "Show 4K / HDR / BDRip badges over posters"), qualitySw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Реакции и комментарии CUB", "Реакції та коментарі CUB", "CUB reactions & comments"), L10n.T("Блок отзывов пользователей на странице фильма", "Блок відгуків користувачів на сторінці фільму", "User reviews section on the movie details page"), reactSw)
            }
        }));

        // ---- 2. TorrServer ----
        var embeddedSw = new ToggleSwitch { IsChecked = s.UseEmbeddedTorrServer, OnContent = onTxt, OffContent = offTxt };
        var autoTorrSw = new ToggleSwitch { IsChecked = s.AutoStartEmbeddedTorrServer, OnContent = onTxt, OffContent = offTxt };
        var preloadSw = new ToggleSwitch { IsChecked = s.TorrserverPreload, OnContent = onTxt, OffContent = offTxt };
        var portBox = new TextBox { Text = s.EmbeddedTorrServerPort.ToString(), Width = 96 };
        var torrStatusTxt = new TextBlock
        {
            Text = _container.TorrServerProcess.IsRunning
                ? L10n.T("● Работает", "● Працює", "● Running")
                : (_container.TorrServerProcess.IsBinaryInstalled
                    ? L10n.T("Установлен (остановлен)", "Встановлено (зупинено)", "Installed (stopped)")
                    : L10n.T("Не установлен", "Не встановлено", "Not installed")),
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.85
        };
        var installTorrBtn = new Button
        {
            Content = _container.TorrServerProcess.IsRunning
                ? L10n.T("Остановить", "Зупинити", "Stop")
                : L10n.T("Установить и запустить", "Встановити й запустити", "Install & Start"),
            Classes = { "accent" }
        };
        var extTorrBox = new TextBox { Watermark = "http://192.168.1.10:8090", Text = s.TorrserverUrl, Width = 280 };
        var torrLoginBox = new TextBox { Watermark = L10n.T("Логин (опц.)", "Логін (опц.)", "Login (opt.)"), Text = s.TorrserverLogin, Width = 135 };
        var torrPassBox = new TextBox { Watermark = L10n.T("Пароль", "Пароль", "Password"), PasswordChar = '•', Text = s.TorrserverPassword, Width = 135 };

        var profCombo = new ComboBox { Width = 240 };
        var profNameBox = new TextBox { Watermark = L10n.T("Имя профиля (напр. Дом NAS)", "Назва профілю (напр. Дім NAS)", "Profile name (e.g. Home NAS)"), Width = 180 };
        var addProfBtn = new Button { Content = L10n.T("Добавить", "Додати", "Add") };
        var delProfBtn = new Button { Content = L10n.T("Удалить", "Видалити", "Delete") };
        var profUpdating = false;

        void RefreshProfileCombo()
        {
            profUpdating = true;
            try
            {
                var cur = _container.SettingsRepo.CurrentSettings;
                var opts = new List<LabeledOption<string>>
                {
                    new("", L10n.T("По умолчанию (встроенный / ручной)", "За замовчуванням (вбудований / ручний)", "Default (embedded / manual)"))
                };
                foreach (var p in cur.TorrserverProfiles)
                    opts.Add(new LabeledOption<string>(p.Id, $"{p.Name} ({p.Url})"));
                profCombo.ItemsSource = opts;
                var idx = opts.FindIndex(o => o.Value == cur.ActiveTorrServerProfileId);
                profCombo.SelectedIndex = idx >= 0 ? idx : 0;
                delProfBtn.IsEnabled = !string.IsNullOrEmpty(cur.ActiveTorrServerProfileId) && cur.TorrserverProfiles.Any(p => p.Id == cur.ActiveTorrServerProfileId);
            }
            finally { profUpdating = false; }
        }
        RefreshProfileCombo();

        profCombo.SelectionChanged += (_, _) =>
        {
            if (profUpdating) return;
            if (profCombo.SelectedItem is LabeledOption<string> sel)
            {
                _container.SettingsRepo.UpdateSettings(x => x with { ActiveTorrServerProfileId = sel.Value });
                delProfBtn.IsEnabled = !string.IsNullOrEmpty(sel.Value);
            }
        };
        addProfBtn.Click += (_, _) =>
        {
            var url = (extTorrBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(url)) url = $"http://127.0.0.1:{_container.SettingsRepo.CurrentSettings.EmbeddedTorrServerPort}";
            var name = (profNameBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name)) name = url;
            var login = (torrLoginBox.Text ?? "").Trim();
            var pass = torrPassBox.Text ?? "";
            var prof = new TorrServerProfile(Guid.NewGuid().ToString("N")[..8], name, url, !string.IsNullOrWhiteSpace(login), login, pass);
            _container.SettingsRepo.UpdateSettings(x => x with
            {
                TorrserverProfiles = x.TorrserverProfiles.Append(prof).ToArray(),
                ActiveTorrServerProfileId = prof.Id
            });
            profNameBox.Text = "";
            RefreshProfileCombo();
        };
        delProfBtn.Click += (_, _) =>
        {
            var curId = _container.SettingsRepo.CurrentSettings.ActiveTorrServerProfileId;
            if (string.IsNullOrEmpty(curId)) return;
            _container.SettingsRepo.UpdateSettings(x => x with
            {
                TorrserverProfiles = x.TorrserverProfiles.Where(p => p.Id != curId).ToArray(),
                ActiveTorrServerProfileId = ""
            });
            RefreshProfileCombo();
        };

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
                torrStatusTxt.Text = L10n.T("Остановлен", "Зупинено", "Stopped");
                installTorrBtn.Content = L10n.T("Установить и запустить", "Встановити й запустити", "Install & Start");
            }
            else
            {
                torrStatusTxt.Text = L10n.T("Подготовка...", "Підготовка...", "Preparing...");
                var (ok, msg) = await _container.TorrServerProcess.InstallAndStartAsync(pct =>
                    Dispatcher.UIThread.Post(() => torrStatusTxt.Text = L10n.T($"Скачивание: {pct}%", $"Завантаження: {pct}%", $"Downloading: {pct}%")));
                torrStatusTxt.Text = ok ? $"● {msg}" : L10n.T($"Ошибка: {msg}", $"Помилка: {msg}", $"Error: {msg}");
                installTorrBtn.Content = ok
                    ? L10n.T("Остановить", "Зупинити", "Stop")
                    : L10n.T("Установить и запустить", "Встановити й запустити", "Install & Start");
            }
        };

        root.Children.Add(SectionHeader("🧲", "TorrServer"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow(L10n.T("Профиль сервера", "Профіль сервера", "Server profile"), L10n.T("Быстрое переключение между несколькими TorrServer", "Швидке перемикання між кількома TorrServer", "Quickly switch between multiple TorrServer instances"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { profCombo, delProfBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Сохранить профиль из полей ниже", "Зберегти профіль із полів нижче", "Save profile from fields below"), L10n.T("Берёт URL, логин и пароль из полей внешнего сервера", "Бере URL, логін і пароль із полів зовнішнього сервера", "Saves current external URL, username and password as a profile"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { profNameBox, addProfBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Встроенный TorrServer", "Вбудований TorrServer", "Embedded TorrServer"), L10n.T("Автоматически запускать локальный сервер для стриминга торрентов", "Автоматично запускати локальний сервер для стримінгу торентів", "Automatically run local server for torrent streaming"), embeddedSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Автозапуск при старте Prism", "Автозапуск під час старту Prism", "Auto-start with Prism"), L10n.T("Поднимать локальный сервер сразу при открытии приложения", "Запускати локальний сервер одразу при відкритті застосунку", "Start local server immediately on app launch"), autoTorrSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Управление процессом", "Керування процесом", "Process control"), L10n.T($"Скачивание актуального {(OperatingSystem.IsWindows() ? "TorrServer-windows-amd64.exe" : "TorrServer-linux-amd64")} с GitHub", $"Завантаження актуального {(OperatingSystem.IsWindows() ? "TorrServer-windows-amd64.exe" : "TorrServer-linux-amd64")} з GitHub", $"Download latest {(OperatingSystem.IsWindows() ? "TorrServer-windows-amd64.exe" : "TorrServer-linux-amd64")} from GitHub"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { torrStatusTxt, installTorrBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Порт встроенного сервера", "Порт вбудованого сервера", "Embedded server port"), L10n.T("По умолчанию 8090", "За замовчуванням 8090", "Default: 8090"), portBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Предзагрузка буфера", "Передзавантаження буфера", "Preload buffer"), L10n.T("Показывать прогресс кэширования до старта видео", "Показувати прогрес кешування до старту відео", "Show caching progress before playback starts"), preloadSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Внешний TorrServer URL", "Зовнішній TorrServer URL", "External TorrServer URL"), L10n.T("Используется, если встроенный сервер отключён", "Використовується, якщо вбудований сервер вимкнено", "Used when embedded server is disabled"), extTorrBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Авторизация внешнего сервера", "Авторизація зовнішнього сервера", "External server auth"), L10n.T("Basic Auth логин и пароль", "Basic Auth логін і пароль", "Basic Auth username & password"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { torrLoginBox, torrPassBox } })
            }
        }));

        // ---- 3. Torrent Parser ----
        var parserOpts = new[]
        {
            new LabeledOption<ParserType>(ParserType.Jackett, "Jackett / JacRed"),
            new LabeledOption<ParserType>(ParserType.Prowlarr, "Prowlarr"),
            new LabeledOption<ParserType>(ParserType.TorrServer, L10n.T("TorrServer (встроенный поиск)", "TorrServer (вбудований пошук)", "TorrServer (built-in search)"))
        };
        var parserBox = MakeCombo(parserOpts, x => x.Value == s.ParserType, 230);

        var presetItems = TorrentParserClient.JackettPresets
            .Select((p, idx) => new LabeledOption<int>(idx, p.Name))
            .ToList();
        var presetCombo = new ComboBox { PlaceholderText = L10n.T("Выберите готовый пресет...", "Оберіть готовий пресет...", "Select a preset..."), ItemsSource = presetItems, Width = 280 };
        var jackUrlBox = new TextBox { Watermark = "https://jac.red", Text = s.JackettUrl, Width = 280 };
        var jackKeyBox = new TextBox { Watermark = L10n.T("API Key (если требуется)", "API Key (якщо потрібен)", "API Key (if required)"), Text = s.JackettKey, Width = 220 };
        var testParserBtn = new Button { Content = L10n.T("Проверить поиск", "Перевірити пошук", "Test search") };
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
            testParserTxt.Text = L10n.T("Проверка...", "Перевірка...", "Testing...");
            var outcome = await _container.TorrentParser.SearchAsync("Matrix", null);
            testParserTxt.Text = outcome switch
            {
                TorrentParserClient.SearchOutcome.Success ok => L10n.T($"✓ Найдено раздач: {ok.Results.Count}", $"✓ Знайдено роздач: {ok.Results.Count}", $"✓ Torrents found: {ok.Results.Count}"),
                TorrentParserClient.SearchOutcome.Error err => $"✗ {err.Message}",
                _ => ""
            };
        };

        var defSortOpts = new[]
        {
            new LabeledOption<TorrentSort>(TorrentSort.Popular, L10n.T("По популярности", "За популярністю", "By popularity")),
            new LabeledOption<TorrentSort>(TorrentSort.Seeders, L10n.T("По сидам", "За сідами", "By seeders")),
            new LabeledOption<TorrentSort>(TorrentSort.Size, L10n.T("По размеру", "За розміром", "By size")),
            new LabeledOption<TorrentSort>(TorrentSort.Name, L10n.T("По названию", "За назвою", "By name")),
            new LabeledOption<TorrentSort>(TorrentSort.Tracker, L10n.T("По трекеру", "За трекером", "By tracker"))
        };
        var defSortBox = MakeCombo(defSortOpts, x => x.Value == s.DefaultTorrentSort, 200);
        defSortBox.SelectionChanged += (_, _) =>
        {
            if (defSortBox.SelectedItem is LabeledOption<TorrentSort> ds)
                _container.SettingsRepo.UpdateSettings(x => x with { DefaultTorrentSort = ds.Value });
        };

        var hideCamSw = new ToggleSwitch { IsChecked = s.HideCamRipTorrents, OnContent = onTxt, OffContent = offTxt };
        hideCamSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { HideCamRipTorrents = hideCamSw.IsChecked == true });

        var prefVoicesBox = new TextBox
        {
            Watermark = "LostFilm, HDRezka, AniDUB",
            Text = string.Join(", ", s.PreferredTorrentVoices),
            Width = 280
        };
        prefVoicesBox.TextChanged += (_, _) =>
        {
            var voices = (prefVoicesBox.Text ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            _container.SettingsRepo.UpdateSettings(x => x with { PreferredTorrentVoices = voices });
        };

        root.Children.Add(SectionHeader("🔍", L10n.T("Поиск торрентов (Парсер)", "Пошук торентів (Парсер)", "Torrent Search (Parser)")));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow(L10n.T("Активный парсер", "Активний парсер", "Active parser"), L10n.T("Источник результатов на вкладке «Торренты»", "Джерело результатів на вкладці «Торенти»", "Result source on the Torrents tab"), parserBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Быстрые пресеты трекеров", "Швидкі пресети трекерів", "Quick tracker presets"), L10n.T("Готовые публичные зеркала JacRed / Jackett", "Готові публічні дзеркала JacRed / Jackett", "Ready-to-use public JacRed / Jackett mirrors"), presetCombo),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Адрес парсера (URL)", "Адреса парсера (URL)", "Parser URL"), L10n.T("Основной адрес Jackett, JacRed или Prowlarr", "Основна адреса Jackett, JacRed або Prowlarr", "Primary URL for Jackett, JacRed, or Prowlarr"), jackUrlBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("API Key", L10n.T("Оставьте пустым для публичных зеркал JacRed", "Залиште порожнім для публічних дзеркал JacRed", "Leave empty for public JacRed mirrors"), jackKeyBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Сортировка торрентов по умолчанию", "Сортування торентів за замовчуванням", "Default torrent sort"), L10n.T("Применяется при открытии списка раздач", "Застосовується при відкритті списку роздач", "Applied when opening torrent search results"), defSortBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(str.HideCamRip, L10n.T("Фильтровать экранки (CAMRip, TS, TC, Screener)", "Фільтрувати екранки (CAMRip, TS, TC, Screener)", "Filter out CAMRip, TS, TC, and Screener releases"), hideCamSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Приоритетные озвучки", "Пріоритетні озвучки", "Preferred voiceovers"), L10n.T("Через запятую — поднимаются вверх при сортировке по популярности (★)", "Через кому — піднімаються вгору при сортуванні за популярністю (★)", "Comma-separated — boosted in Popular sort & marked ★"), prefVoicesBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Тест подключения", "Тест підключення", "Connection test"), L10n.T("Пробный запрос к индексатору", "Пробний запит до індексатора", "Sample query to the indexer"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { testParserTxt, testParserBtn } })
            }
        }));

        // ---- 4. Player & Windows Integrations ----
        var hwSw = new ToggleSwitch { IsChecked = s.HardwareDecoding, OnContent = onTxt, OffContent = offTxt };
        var autoNextSw = new ToggleSwitch { IsChecked = s.AutoPlayNextEpisode, OnContent = onTxt, OffContent = offTxt };
        var useExtSw = new ToggleSwitch { IsChecked = s.UseExternalPlayer, OnContent = onTxt, OffContent = offTxt };
        var rewindOpts = new[] { 5, 10, 15, 30 }.Select(v => new LabeledOption<int>(v, L10n.T($"{v} секунд", $"{v} секунд", $"{v} seconds"))).ToList();
        var rewindBox = MakeCombo(rewindOpts, x => x.Value == s.RewindSeconds, 150);
        var skipIntroOpts = new[] { 30, 60, 85, 90, 120 }.Select(v => new LabeledOption<int>(v, L10n.T($"{v} секунд", $"{v} секунд", $"{v} seconds"))).ToList();
        var skipIntroBox = MakeCombo(skipIntroOpts, x => x.Value == s.IntroSkipSeconds, 150);
        var resumeOpts = new[]
        {
            new LabeledOption<ResumeMode>(ResumeMode.Continue, L10n.T("Продолжать автоматически", "Продовжувати автоматично", "Resume automatically")),
            new LabeledOption<ResumeMode>(ResumeMode.Ask, L10n.T("Помнить позицию", "Пам'ятати позицію", "Remember position")),
            new LabeledOption<ResumeMode>(ResumeMode.Again, L10n.T("Всегда сначала", "Завжди спочатку", "Always from start"))
        };
        var resumeBox = MakeCombo(resumeOpts, x => x.Value == s.ResumeMode, 220);

        var detectedPlayers = ExternalPlayerService.DetectInstalledPlayers();
        var extOpts = new List<LabeledOption<string>> { new("", OperatingSystem.IsWindows() ? L10n.T("Автопоиск / По умолчанию в Windows", "Автопошук / За замовчуванням у Windows", "Auto-detect / Windows default") : L10n.T("Автопоиск / По умолчанию (xdg-open)", "Автопошук / За замовчуванням (xdg-open)", "Auto-detect / OS default (xdg-open)")) };
        extOpts.AddRange(detectedPlayers.Select(p => new LabeledOption<string>(p.ExePath, L10n.T($"Найден: {p.Name}", $"Знайдено: {p.Name}", $"Found: {p.Name}"))));
        var detectedBox = MakeCombo(extOpts, x => string.Equals(x.Value, s.ExternalPlayerPath, StringComparison.OrdinalIgnoreCase), 280);

        var extPlayerBox = new TextBox
        {
            Watermark = OperatingSystem.IsWindows() ? @"C:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe" : "/usr/bin/mpv",
            Text = s.ExternalPlayerPath,
            Width = 280
        };
        var browsePlayerBtn = new Button { Content = L10n.T("Обзор...", "Огляд...", "Browse...") };
        browsePlayerBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = L10n.T("Выберите внешний видеоплеер", "Оберіть зовнішній відеоплеєр", "Select external video player") });
            if (picked.Count > 0) extPlayerBox.Text = picked[0].Path.LocalPath;
        };
        detectedBox.SelectionChanged += (_, _) =>
        {
            if (detectedBox.SelectedItem is LabeledOption<string> opt && !string.IsNullOrWhiteSpace(opt.Value))
            {
                extPlayerBox.Text = opt.Value;
                _container.SettingsRepo.UpdateSettings(x => x with { ExternalPlayerPath = opt.Value });
            }
        };

        var rpcSw = new ToggleSwitch { IsChecked = s.DiscordRichPresenceEnabled, OnContent = onTxt, OffContent = offTxt };
        var discordAppIdBox = new TextBox
        {
            Text = s.DiscordApplicationId,
            Watermark = L10n.T("ID приложения Discord (17–20 цифр)", "ID додатка Discord (17–20 цифр)", "Discord Application ID (17–20 digits)"),
            Width = 260
        };
        var discordPortalBtn = new Button { Content = L10n.T("Портал ↗", "Портал ↗", "Portal ↗") };
        ToolTip.SetTip(discordPortalBtn, "https://discord.com/developers/applications");
        discordPortalBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("https://discord.com/developers/applications") { UseShellExecute = true }); } catch { }
        };
        var discordStatusTxt = new TextBlock
        {
            Text = _discord?.StatusText is { Length: > 0 } st ? st : L10n.T("Статус: не настроен", "Статус: не налаштовано", "Status: not configured"),
            FontSize = 12,
            Opacity = 0.78,
            TextWrapping = TextWrapping.Wrap
        };
        if (_discord is not null)
        {
            void UpdateDiscordLabel() => Dispatcher.UIThread.Post(() =>
                discordStatusTxt.Text = string.IsNullOrWhiteSpace(_discord.StatusText)
                    ? L10n.T("Ожидание...", "Очікування...", "Waiting...")
                    : _discord.StatusText);
            _discord.StatusChanged += UpdateDiscordLabel;
            DetachedFromVisualTree += (_, _) => _discord.StatusChanged -= UpdateDiscordLabel;
        }

        var smtcSw = new ToggleSwitch { IsChecked = s.WindowsSmtcEnabled, OnContent = onTxt, OffContent = offTxt, IsEnabled = OperatingSystem.IsWindows() };
        var traySw = new ToggleSwitch { IsChecked = s.MinimizeToTrayOnClose, OnContent = onTxt, OffContent = offTxt };
        var nightModeSw = new ToggleSwitch { IsChecked = s.NightModeAudio, OnContent = onTxt, OffContent = offTxt };
        var aniSkipSw = new ToggleSwitch { IsChecked = s.AniSkipEnabled, OnContent = onTxt, OffContent = offTxt };
        var autoSkipSw = new ToggleSwitch { IsChecked = s.AutoSkipIntro, OnContent = onTxt, OffContent = offTxt };

        hwSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { HardwareDecoding = hwSw.IsChecked == true });
        autoNextSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { AutoPlayNextEpisode = autoNextSw.IsChecked == true });
        useExtSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { UseExternalPlayer = useExtSw.IsChecked == true });
        rewindBox.SelectionChanged += (_, _) => { if (rewindBox.SelectedItem is LabeledOption<int> r) _container.SettingsRepo.UpdateSettings(x => x with { RewindSeconds = r.Value }); };
        skipIntroBox.SelectionChanged += (_, _) => { if (skipIntroBox.SelectedItem is LabeledOption<int> si) _container.SettingsRepo.UpdateSettings(x => x with { IntroSkipSeconds = si.Value }); };
        resumeBox.SelectionChanged += (_, _) => { if (resumeBox.SelectedItem is LabeledOption<ResumeMode> rm) _container.SettingsRepo.UpdateSettings(x => x with { ResumeMode = rm.Value }); };
        extPlayerBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ExternalPlayerPath = extPlayerBox.Text ?? "" });
        rpcSw.IsCheckedChanged += (_, _) =>
        {
            var enabled = rpcSw.IsChecked == true;
            _container.SettingsRepo.UpdateSettings(x => x with { DiscordRichPresenceEnabled = enabled });
            _discord?.Configure(enabled, _container.SettingsRepo.CurrentSettings.DiscordApplicationId);
        };
        discordAppIdBox.TextChanged += (_, _) =>
        {
            var id = (discordAppIdBox.Text ?? "").Trim();
            _container.SettingsRepo.UpdateSettings(x => x with { DiscordApplicationId = id });
            _discord?.Configure(_container.SettingsRepo.CurrentSettings.DiscordRichPresenceEnabled, id);
        };
        smtcSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { WindowsSmtcEnabled = smtcSw.IsChecked == true });
        traySw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { MinimizeToTrayOnClose = traySw.IsChecked == true });
        nightModeSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { NightModeAudio = nightModeSw.IsChecked == true });
        aniSkipSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { AniSkipEnabled = aniSkipSw.IsChecked == true });
        autoSkipSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { AutoSkipIntro = autoSkipSw.IsChecked == true });

        root.Children.Add(SectionHeader("🎬", OperatingSystem.IsWindows()
            ? L10n.T("Плеер и интеграция с Windows", "Плеєр та інтеграція з Windows", "Player & Windows Integration")
            : L10n.T("Плеер и интеграция с системой", "Плеєр та інтеграція з системою", "Player & System Integration")));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow(L10n.T("Аппаратное декодирование", "Апаратне декодування", "Hardware decoding"), OperatingSystem.IsWindows() ? L10n.T("D3D11 / DXVA2 GPU-ускорение для плавного 4K HDR", "D3D11 / DXVA2 GPU-прискорення для плавного 4K HDR", "D3D11 / DXVA2 GPU acceleration for smooth 4K HDR") : L10n.T("VA-API / NVDEC / Vulkan GPU-ускорение через libmpv OpenGL", "VA-API / NVDEC / Vulkan GPU-прискорення через libmpv OpenGL", "VA-API / NVDEC / Vulkan GPU acceleration via libmpv OpenGL"), hwSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(str.NightModeDrc, L10n.T("Выравнивать тихие диалоги и приглушать громкие взрывы (dynaudnorm)", "Вирівнювати тихі діалоги й приглушувати гучні вибухи (dynaudnorm)", "Balance quiet dialogue and tame loud explosions (dynaudnorm)"), nightModeSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Шаг перемотки стрелками", "Крок перемотування стрілками", "Arrow key seek step"), L10n.T("Интервал перемотки клавишами ← / →", "Інтервал перемотування клавішами ← / →", "Seek interval for ← / → keys"), rewindBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Кнопка пропуска заставки", "Кнопка пропуску заставки", "Skip intro button"), L10n.T("Длительность скачка кнопкой «Пропустить» в плеере", "Тривалість стрибка кнопкою «Пропустити» у плеєрі", "Jump duration for the Skip button in player"), skipIntroBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("AniSkip (таймкоды опенингов/эндингов)", "AniSkip (таймкоди опенінгів/ендингів)", "AniSkip (OP/ED markers)"), L10n.T("Автоматически определять вступления и концовки аниме по базе AniSkip", "Автоматично визначати вступи та кінцівки аніме за базою AniSkip", "Detect anime OP/ED timestamps via AniSkip"), aniSkipSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Автопропуск OP/ED", "Автопропуск OP/ED", "Auto-skip OP/ED"), L10n.T("Пропускать найденные AniSkip интервалы без нажатия кнопки", "Пропускати знайдені AniSkip інтервали без натискання кнопки", "Automatically jump past detected AniSkip intervals"), autoSkipSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Таймкоды и продолжение", "Таймкоди та продовження", "Timelines & resume"), L10n.T("Автоматически возобновлять просмотр с места остановки", "Автоматично відновлювати перегляд з місця зупинки", "Automatically resume playback from where you left off"), resumeBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Автопереключение серий", "Автоперемикання серій", "Auto-play next episode"), L10n.T("Запускать следующий эпизод после завершения текущего", "Запускати наступний епізод після завершення поточного", "Start next episode after the current one finishes"), autoNextSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Внешний плеер по умолчанию", "Зовнішній плеєр за замовчуванням", "Default external player"), L10n.T("Открывать видео во внешнем плеере (mpv / VLC / PotPlayer) вместо встроенного", "Відкривати відео у зовнішньому плеєрі (mpv / VLC / PotPlayer) замість вбудованого", "Open videos in an external player (mpv / VLC / PotPlayer) instead of built-in"), useExtSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Обнаруженные плееры", "Виявлені плеєри", "Detected players"), detectedPlayers.Count > 0 ? L10n.T($"Найдено программ: {string.Join(", ", detectedPlayers.Select(p => p.Name))}", $"Знайдено програм: {string.Join(", ", detectedPlayers.Select(p => p.Name))}", $"Found apps: {string.Join(", ", detectedPlayers.Select(p => p.Name))}") : L10n.T("Установите mpv / VLC / Celluloid либо укажите путь ниже", "Встановіть mpv / VLC / Celluloid або вкажіть шлях нижче", "Install mpv / VLC / Celluloid or specify a path below"), detectedBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Путь ко внешнему плееру", "Шлях до зовнішнього плеєра", "External player path"), L10n.T("Можно выбрать вручную или оставить автопоиск", "Можна обрати вручну або залишити автопошук", "Choose manually or leave on auto-detect"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { extPlayerBox, browsePlayerBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Медиа-клавиши Windows (SMTC)", "Медіа-клавіші Windows (SMTC)", "Windows media keys (SMTC)"), OperatingSystem.IsWindows() ? L10n.T("Управление паузой с клавиатуры и оверлея громкости Windows", "Керування паузою з клавіатури та оверлея гучності Windows", "Control playback from keyboard and Windows volume overlay") : L10n.T("Доступно только в Windows", "Доступно лише у Windows", "Available on Windows only"), smtcSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Discord Rich Presence", L10n.T("Обложка фильма, рейтинг, оценка и таймер просмотра в профиле Discord (Windows и Linux)", "Обкладинка фільму, рейтинг, оцінка та таймер перегляду в профілі Discord (Windows і Linux)", "Movie cover, ratings, age rating & live progress in Discord (Windows & Linux)"), rpcSw),
                UiFactory.SettingRow(L10n.T("Discord Application ID", "Discord Application ID", "Discord Application ID"), L10n.T("Создайте своё приложение на Discord Developer Portal и вставьте Application ID", "Створіть власний додаток на Discord Developer Portal та вставте Application ID", "Create your own app on Discord Developer Portal and paste its Application ID"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { discordAppIdBox, discordPortalBtn } }),
                discordStatusTxt,
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Сворачивать в трей при закрытии", "Згортати в трей при закритті", "Minimize to tray on close"), L10n.T("Продолжать активные загрузки в фоне после нажатия ×", "Продовжувати активні завантаження у фоні після натискання ×", "Keep active downloads running in background after clicking ×"), traySw)
            }
        }));

        // ---- 5. Downloads & Backups & Updates ----
        var dlDirBox = new TextBox { Text = _container.DownloadManager.DownloadsDir(), Width = 280, IsReadOnly = true };
        var pickDirBtn = new Button { Content = L10n.T("Изменить...", "Змінити...", "Change...") };
        var openDirBtn = new Button { Content = L10n.T("Открыть", "Відкрити", "Open") };
        pickDirBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = L10n.T("Папка для скачанных фильмов", "Папка для завантажених фільмів", "Downloads folder") });
            if (picked.Count > 0)
            {
                var p = picked[0].Path.LocalPath;
                dlDirBox.Text = p;
                _container.SettingsRepo.UpdateSettings(x => x with { DownloadsDirectory = p });
            }
        };
        openDirBtn.Click += (_, _) => UiFactory.OpenInExplorer(_container.DownloadManager.DownloadsDir());

        var concOpts = Enumerable.Range(1, 5).Select(n => new LabeledOption<int>(n, $"{n} {L10n.T(n == 1 ? "поток" : n < 5 ? "потока" : "потоков", n == 1 ? "потік" : n < 5 ? "потоки" : "потоків", n == 1 ? "stream" : "streams")}")).ToList();
        var concBox = MakeCombo(concOpts, x => x.Value == s.MaxConcurrentDownloads, 150);
        concBox.SelectionChanged += (_, _) => { if (concBox.SelectedItem is LabeledOption<int> c) _container.SettingsRepo.UpdateSettings(x => x with { MaxConcurrentDownloads = c.Value }); };

        var smartDlSw = new ToggleSwitch { IsChecked = s.SmartDownloadsEnabled, OnContent = onTxt, OffContent = offTxt };
        smartDlSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { SmartDownloadsEnabled = smartDlSw.IsChecked == true });

        var cacheTxt = new TextBlock { Text = _images is not null ? L10n.T($"Занято: {TorrentTitleParser.FormatBytes(_images.GetDiskCacheBytes())}", $"Зайнято: {TorrentTitleParser.FormatBytes(_images.GetDiskCacheBytes())}", $"Used: {TorrentTitleParser.FormatBytes(_images.GetDiskCacheBytes())}") : "", Opacity = 0.78, VerticalAlignment = VerticalAlignment.Center };
        var clearCacheBtn = new Button { Content = L10n.T("Очистить кэш", "Очистити кеш", "Clear cache") };
        clearCacheBtn.Click += (_, _) =>
        {
            _images?.ClearCache();
            cacheTxt.Text = L10n.T("Кэш очищен (0 Б)", "Кеш очищено (0 Б)", "Cache cleared (0 B)");
        };

        var exportBtn = new Button { Content = L10n.T("Экспорт (.json)", "Експорт (.json)", "Export (.json)") };
        exportBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "prism-backup.json" });
            if (file is not null) File.WriteAllText(file.Path.LocalPath, await _container.Repository.ExportBackupJsonAsync());
        };

        var importBtn = new Button { Content = L10n.T("Импорт (.json)", "Імпорт (.json)", "Import (.json)") };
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

        var lanCastSw = new ToggleSwitch { IsChecked = s.LanReceiverEnabled, OnContent = onTxt, OffContent = offTxt };
        lanCastSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { LanReceiverEnabled = lanCastSw.IsChecked == true });

        var localLanIp = GetLanIpv4Address();
        var remotePort = s.LanReceiverPort > 0 ? s.LanReceiverPort : 8195;
        var remoteUrl = $"http://{localLanIp}:{remotePort}";
        var remoteUrlTxt = new SelectableTextBlock
        {
            Text = remoteUrl,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        var openRemoteBtn = new Button
        {
            Content = L10n.T("Открыть ↗", "Відкрити ↗", "Open ↗")
        };
        ToolTip.SetTip(openRemoteBtn, remoteUrl);
        openRemoteBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(remoteUrl) { UseShellExecute = true }); } catch { }
        };

        var epNotifSw = new ToggleSwitch { IsChecked = s.EpisodeNotificationsEnabled, OnContent = onTxt, OffContent = offTxt };
        epNotifSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { EpisodeNotificationsEnabled = epNotifSw.IsChecked == true });

        var magnetBtn = new Button
        {
            Content = WindowsUriAssociation.IsMagnetRegistered()
                ? L10n.T("Зарегистрировано ✓", "Зареєстровано ✓", "Registered ✓")
                : (OperatingSystem.IsWindows()
                    ? L10n.T("Привязать magnet: и .torrent", "Прив'язати magnet: та .torrent", "Associate magnet: & .torrent")
                    : L10n.T("Создать .desktop и привязать magnet:", "Створити .desktop і прив'язати magnet:", "Create .desktop & associate magnet:"))
        };
        magnetBtn.Click += (_, _) =>
        {
            var ok = WindowsUriAssociation.RegisterMagnetAndTorrent();
            magnetBtn.Content = ok
                ? L10n.T("Зарегистрировано ✓", "Зареєстровано ✓", "Registered ✓")
                : L10n.T("Ошибка регистрации", "Помилка реєстрації", "Registration error");
        };

        var checkUpdateBtn = new Button { Content = L10n.T("Проверить обновления", "Перевірити оновлення", "Check for updates"), Classes = { "accent" } };
        checkUpdateBtn.Click += async (_, _) =>
        {
            var (res, err) = await _container.Updater.CheckForUpdatesAsync();
            if (res is not null && res.IsUpdateAvailable) _onShowUpdateDialog(res);
            else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), L10n.T("Обновления", "Оновлення", "Updates"), err ?? L10n.T($"Установлена актуальная версия v{_container.Updater.CurrentVersion}", $"Встановлено актуальну версію v{_container.Updater.CurrentVersion}", $"Up to date (v{_container.Updater.CurrentVersion})"));
        };

        root.Children.Add(SectionHeader("💾", L10n.T("Загрузки, синхронизация и система", "Завантаження, синхронізація та система", "Downloads, Sync & System")));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow(L10n.T("Папка загрузок", "Папка завантажень", "Downloads folder"), L10n.T("Куда сохраняются офлайн-фильмы и сериалы", "Куди зберігаються офлайн-фільми та серіали", "Where offline movies and series are saved"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { dlDirBox, pickDirBtn, openDirBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Параллельных загрузок", "Паралельних завантажень", "Concurrent downloads"), L10n.T("Максимум одновременных скачиваний", "Максимум одночасних завантажень", "Maximum simultaneous downloads"), concBox),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Умные загрузки (Smart Downloads)", "Розумні завантаження (Smart Downloads)", "Smart Downloads (next episode)"), L10n.T("Автоматически скачивать следующую серию после просмотра ≥35%", "Автоматично завантажувати наступну серію після перегляду ≥35%", "Auto-download the next episode once ≥35% watched"), smartDlSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Приём видео с телефона (LAN Cast)", "Прийом відео з телефону (LAN Cast)", "Receive video from phone (LAN Cast)"), L10n.T($"Адрес ПК в локальной сети: {localLanIp}:{remotePort} (перезапуск при смене)", $"Адреса ПК у локальній мережі: {localLanIp}:{remotePort} (перезапуск при зміні)", $"PC LAN address: {localLanIp}:{remotePort} (restart on change)"), lanCastSw),
                UiFactory.Divider(),
                UiFactory.SettingRow(str.BrowserRemoteHint, L10n.T("Откройте этот адрес на телефоне или планшете в той же Wi-Fi сети для управления плеером", "Відкрийте цю адресу на телефоні чи планшеті в тій самій Wi-Fi мережі для керування плеєром", "Open this URL on any phone or tablet on the same Wi-Fi network for Web Remote"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { remoteUrlTxt, openRemoteBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Ссылки magnet: и файлы .torrent", "Посилання magnet: та файли .torrent", "magnet: links & .torrent files"), OperatingSystem.IsWindows() ? L10n.T("Открывать торрент-ссылки из браузера напрямую в Prism Desktop", "Відкривати торент-посилання з браузера напряму в Prism Desktop", "Open browser torrent links directly in Prism Desktop") : L10n.T("Устанавливает ~/.local/share/applications/prism-desktop.desktop", "Встановлює ~/.local/share/applications/prism-desktop.desktop", "Installs ~/.local/share/applications/prism-desktop.desktop"), magnetBtn),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Кэш постеров", "Кеш постерів", "Poster cache"), L10n.T("Временные изображения TMDB на диске", "Тимчасові зображення TMDB на диску", "Temporary TMDB images on disk"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { cacheTxt, clearCacheBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Резервная копия (ПК ↔ Телефон)", "Резервна копія (ПК ↔ Телефон)", "Backup (PC ↔ Phone)"), L10n.T("Экспорт и импорт закладок, таймкодов, истории и плагинов", "Експорт та імпорт закладок, таймкодів, історії та плагінів", "Export & import bookmarks, timelines, history, and plugins"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { exportBtn, importBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow(L10n.T("Уведомления о новых сериях", "Сповіщення про нові серії", "New episode notifications"), L10n.T("Проверять выход новых эпизодов избранных сериалов и показывать уведомления", "Перевіряти вихід нових епізодів вибраних серіалів і показувати сповіщення", "Check for new episodes of bookmarked TV series and notify"), epNotifSw),
                UiFactory.Divider(),
                UiFactory.SettingRow($"Prism Desktop v{_container.Updater.CurrentVersion}", L10n.T("Проверка новых релизов на GitHub (sh1zuku-svg/prism-desktop)", "Перевірка нових релізів на GitHub (sh1zuku-svg/prism-desktop)", "Check new releases on GitHub (sh1zuku-svg/prism-desktop)"), checkUpdateBtn)
            }
        }));

        Content = new ScrollViewer { Content = root };
    }

    private static string GetLanIpv4Address()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        return ua.Address.ToString();
                }
            }
        }
        catch { }
        return LanCastServer.GetLocalIpHint();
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
