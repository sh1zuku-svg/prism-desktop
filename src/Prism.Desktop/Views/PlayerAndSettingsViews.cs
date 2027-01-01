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
        _onClose = onClose;
        _onToggleFullscreen = onToggleFullscreen;
        _onTogglePip = onTogglePip;

        Focusable = true;
        KeyDown += OnPlayerKeyDown;

        var openExtFallbackBtn = new Button { Content = "Открыть во внешнем плеере", Classes = { "accent" } };
        openExtFallbackBtn.Click += (_, _) => LaunchExternal(null);
        var openBinBtn = new Button { Content = "Открыть папку модуля" };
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
                    Text = OperatingSystem.IsWindows() ? "Не найден встроенный модуль libmpv-2.dll" : "Не найдена библиотека libmpv.so.2",
                    FontSize = 18,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White
                },
                new TextBlock
                {
                    Text = OperatingSystem.IsWindows()
                        ? $"Поместите libmpv-2.dll рядом с PrismDesktop.exe или в {MpvLibraryLocator.LocalBinDir}, либо выберите внешний плеер."
                        : "Установите системный пакет libmpv (например: sudo apt install libmpv2 или pacman -S mpv) либо выберите внешний плеер.",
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
            sub => _container.OnlineSubtitles.DownloadToTempAsync(sub));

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
        hud.SetAudioTrackRequested += id =>
        {
            _mpv.SetAudioTrack(id);
            _hud?.ShowFeedback($"Аудиодорожка #{id}");
        };
        hud.SetSubtitleTrackRequested += id =>
        {
            _mpv.SetSubtitleTrack(id);
            _hud?.ShowFeedback(id <= 0 ? "Субтитры выкл" : $"Субтитры #{id}");
        };
        hud.AddSubtitleFileRequested += path =>
        {
            _mpv.AddExternalSubtitle(path);
            _hud?.ShowFeedback($"Загружены субтитры: {Path.GetFileName(path)}");
        };
        hud.SetSpeedRequested += spd =>
        {
            _speed = spd;
            _mpv.SetSpeed(spd);
            _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
            _hud?.ShowFeedback($"Скорость {spd:0.##}x");
        };
        hud.SetBoostRequested += db =>
        {
            _boostDb = db;
            _mpv.SetAudioBoostDb(db);
            _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
            _hud?.ShowFeedback(db <= 0.1f ? "Усиление выкл" : $"Усиление +{db:0} dB");
        };
        hud.AdjustAudioDelayRequested += delta =>
        {
            _audioDelaySec = Math.Abs(delta) < 0.001 ? 0 : Math.Round(_audioDelaySec + delta, 2);
            _mpv.SetAudioDelay(_audioDelaySec);
            _hud?.ShowFeedback($"Задержка аудио: {_audioDelaySec:+0.0;-0.0;0}с");
        };
        hud.AdjustSubtitleDelayRequested += delta =>
        {
            _subDelaySec = Math.Abs(delta) < 0.001 ? 0 : Math.Round(_subDelaySec + delta, 2);
            _mpv.SetSubtitleDelay(_subDelaySec);
            _hud?.ShowFeedback($"Задержка субтитров: {_subDelaySec:+0.0;-0.0;0}с");
        };
        hud.SetSubtitleScaleRequested += scale =>
        {
            _mpv.SetSubtitleScale(scale);
            _hud?.ShowFeedback($"Размер субтитров: {(int)(scale * 100)}%");
        };
        hud.SetPictureValuesRequested += (b, c, sat, g) => _mpv.SetPictureValues(b, c, sat, g);
        hud.CycleAspectRequested += () =>
        {
            _aspectMode = (_aspectMode + 1) % 4;
            _mpv.SetAspectMode(_aspectMode);
            _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
            var label = _aspectMode switch { 1 => "Обрезать", 2 => "Растянуть", 3 => "16:9", _ => "Вписать" };
            _hud?.ShowFeedback($"Масштаб: {label}");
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
            _hud?.ShowFeedback($"Добавлено в загрузки: {cur.Title}");
        };
        hud.OpenExternalRequested += exe => LaunchExternal(exe);
        hud.ForwardKeyDown += ke => OnPlayerKeyDown(this, ke);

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
        LayoutUpdated += OnStageLayoutUpdated;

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

    private void OnStageLayoutUpdated(object? sender, EventArgs e) => SyncHudBounds();

    private void SyncHudBounds()
    {
        if (_disposed || _hudWindow is null || _ownerWindow is null) return;
        if (!_ownerWindow.IsVisible || _ownerWindow.WindowState == WindowState.Minimized || Bounds.Width < 20 || Bounds.Height < 20)
        {
            if (_hudWindow.IsVisible) _hudWindow.Hide();
            return;
        }

        try
        {
            var topLeft = this.PointToScreen(new Point(0, 0));
            if (!_hudWindow.IsVisible) _hudWindow.Show(_ownerWindow);
            if (_hudWindow.Position != topLeft) _hudWindow.Position = topLeft;
            if (Math.Abs(_hudWindow.Width - Bounds.Width) > 0.5) _hudWindow.Width = Bounds.Width;
            if (Math.Abs(_hudWindow.Height - Bounds.Height) > 0.5) _hudWindow.Height = Bounds.Height;
        }
        catch { /* ignore during teardown */ }
    }

    private void DestroyHudOverlay()
    {
        LayoutUpdated -= OnStageLayoutUpdated;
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
            _hud?.ShowFeedback($"{sign}{(int)seconds}с");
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

    private void LoadCurrentEpisode()
    {
        var cur = CurrentItem();
        _activeUrl = cur.StreamUrl;
        _activeTitle = cur.Title;
        _autoAdvanced = false;
        _nextCountdownSec = null;
        _countdownTimer.Stop();
        _hud?.UpdateCountdown(null, null);

        var epLabel = cur.Season > 0 && cur.Episode > 0 ? $"S{cur.Season:00}E{cur.Episode:00}" : "";
        _hud?.UpdateMetadata(
            cur.Title,
            epLabel,
            _queue.Items is { Count: > 1 },
            _queue.Items is not null && _queue.CurrentIndex + 1 < _queue.Items.Count);

        _ = Task.Run(() =>
        {
            _mpv.LoadFile(cur.StreamUrl);
            _mpv.SetAudioBoostDb(_boostDb);
            _mpv.SetSpeed(_speed);
            _mpv.SetVolume(_volume);
            _mpv.SetMute(_isMuted);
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
            TorrServerLiveStats? stats = null;

            _tickCount++;
            if (_tickCount % 10 == 0 && dur > 0) SaveCurrentTimeline(pos, dur);

            if (!string.IsNullOrWhiteSpace(_queue.TorrHash) && (buffering || dur <= 0 || _tickCount % 4 == 0))
            {
                stats = await _container.TorrServer.GetLiveStatsAsync(_queue.TorrHash);
            }

            if (_disposed) return;
            _hud?.UpdatePlaybackState(pos, dur, paused, buffering || dur <= 0, _seekCooldownUntilMs, stats, _isFullscreen);

            if (eof && !_autoAdvanced && _container.SettingsRepo.CurrentSettings.AutoPlayNextEpisode &&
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
        _hud?.ShowFeedback(_isMuted ? "Звук выкл" : $"Громкость {_volume}%");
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
                _hud?.ShowFeedback($"Громкость {_volume}%");
                e.Handled = true;
                break;
            case Key.Down:
                _volume = Math.Max(0, _volume - 5);
                _mpv.SetVolume(_volume);
                _hud?.SetVolumeVisual(_volume, _isMuted);
                _hud?.ShowFeedback($"Громкость {_volume}%");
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
                _hud?.ShowFeedback($"Скорость {_speed:0.##}x");
                e.Handled = true;
                break;
            case Key.OemCloseBrackets:
                _speed = Math.Min(3.0, Math.Round(_speed + 0.25, 2));
                _mpv.SetSpeed(_speed);
                _hud?.UpdateEffectLabels(_speed, _boostDb, _aspectMode);
                _hud?.ShowFeedback($"Скорость {_speed:0.##}x");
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
        _hud?.ShowFeedback(_isPip ? "Мини-плеер (поверх окон)" : "Обычный режим");
        Dispatcher.UIThread.Post(SyncHudBounds, DispatcherPriority.Render);
        Dispatcher.UIThread.Post(SyncHudBounds, DispatcherPriority.Background);
    }

    private void CaptureScreenshot()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var dir = Path.Combine(string.IsNullOrWhiteSpace(pictures) ? Path.GetTempPath() : pictures, "Prism");
        var file = Path.Combine(dir, $"Prism_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        if (_mpv.TakeScreenshot(file))
            _hud?.ShowFeedback($"Скриншот сохранён: {Path.GetFileName(file)}");
        else
            _hud?.ShowFeedback("Не удалось сохранить скриншот");
    }

    private void LaunchExternal(string? explicitExePath)
    {
        _mpv.SetPaused(true);
        var path = explicitExePath ?? _container.SettingsRepo.CurrentSettings.ExternalPlayerPath;
        if (ExternalPlayerService.Launch(_activeUrl, _activeTitle, path))
        {
            _hud?.ShowFeedback("Запущено во внешнем плеере");
        }
        else
        {
            _hud?.ShowFeedback("Не удалось запустить внешний плеер");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tickTimer.Stop();
        _countdownTimer.Stop();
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
                    Text = OperatingSystem.IsLinux()
                        ? "Linux Desktop (Fluent UI / Prism Cinema + OpenGL libmpv)"
                        : (WindowsThemeManager.IsWindows11
                            ? "Обнаружена Windows 11 (поддерживается Mica и скруглённые углы)"
                            : "Обнаружена Windows 10 (используется Acrylic Fluent)"),
                    FontSize = 12,
                    Opacity = 0.72
                }
            }
        });

        // ---- 1. Appearance & Catalog ----
        var styleOpts = new[]
        {
            new LabeledOption<DesktopVisualStyle>(DesktopVisualStyle.AutoOs, OperatingSystem.IsLinux() ? "Авто (под систему)" : "Авто (под стиль Windows)"),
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
            new LabeledOption<ThemeMode>(ThemeMode.System, "Системная"),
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
            new LabeledOption<AccentPalette>(AccentPalette.SystemWindows, OperatingSystem.IsLinux() ? "Системный / Золотой" : "Системный цвет Windows"),
            new LabeledOption<AccentPalette>(AccentPalette.PrismGold, "Золотой Prism"),
            new LabeledOption<AccentPalette>(AccentPalette.CinemaCrimson, "Кино-красный"),
            new LabeledOption<AccentPalette>(AccentPalette.OceanBlue, "Океанский синий"),
            new LabeledOption<AccentPalette>(AccentPalette.Emerald, "Изумрудный"),
            new LabeledOption<AccentPalette>(AccentPalette.Violet, "Фиолетовый")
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
                UiFactory.SettingRow("Встроенный TorrServer", "Автоматически запускать локальный сервер для стриминга торрентов", embeddedSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Автозапуск при старте Prism", "Поднимать локальный сервер сразу при открытии приложения", autoTorrSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Управление процессом", $"Скачивание актуального {(OperatingSystem.IsWindows() ? "TorrServer-windows-amd64.exe" : "TorrServer-linux-amd64")} с GitHub", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { torrStatusTxt, installTorrBtn } }),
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
        var useExtSw = new ToggleSwitch { IsChecked = s.UseExternalPlayer, OnContent = "Вкл", OffContent = "Выкл" };
        var rewindOpts = new[] { 5, 10, 15, 30 }.Select(v => new LabeledOption<int>(v, $"{v} секунд")).ToList();
        var rewindBox = MakeCombo(rewindOpts, x => x.Value == s.RewindSeconds, 150);
        var skipIntroOpts = new[] { 30, 60, 85, 90, 120 }.Select(v => new LabeledOption<int>(v, $"{v} секунд")).ToList();
        var skipIntroBox = MakeCombo(skipIntroOpts, x => x.Value == s.IntroSkipSeconds, 150);
        var resumeOpts = new[]
        {
            new LabeledOption<ResumeMode>(ResumeMode.Continue, "Продолжать автоматически"),
            new LabeledOption<ResumeMode>(ResumeMode.Ask, "Помнить позицию"),
            new LabeledOption<ResumeMode>(ResumeMode.Again, "Всегда сначала")
        };
        var resumeBox = MakeCombo(resumeOpts, x => x.Value == s.ResumeMode, 220);

        var detectedPlayers = ExternalPlayerService.DetectInstalledPlayers();
        var extOpts = new List<LabeledOption<string>> { new("", OperatingSystem.IsWindows() ? "Автопоиск / По умолчанию в Windows" : "Автопоиск / По умолчанию (xdg-open)") };
        extOpts.AddRange(detectedPlayers.Select(p => new LabeledOption<string>(p.ExePath, $"Найден: {p.Name}")));
        var detectedBox = MakeCombo(extOpts, x => string.Equals(x.Value, s.ExternalPlayerPath, StringComparison.OrdinalIgnoreCase), 280);

        var extPlayerBox = new TextBox
        {
            Watermark = OperatingSystem.IsWindows() ? @"C:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe" : "/usr/bin/mpv",
            Text = s.ExternalPlayerPath,
            Width = 280
        };
        var browsePlayerBtn = new Button { Content = "Обзор..." };
        browsePlayerBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Выберите внешний видеоплеер" });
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

        var rpcSw = new ToggleSwitch { IsChecked = s.DiscordRichPresenceEnabled, OnContent = "Вкл", OffContent = "Выкл" };
        var smtcSw = new ToggleSwitch { IsChecked = s.WindowsSmtcEnabled, OnContent = "Вкл", OffContent = "Выкл", IsEnabled = OperatingSystem.IsWindows() };
        var traySw = new ToggleSwitch { IsChecked = s.MinimizeToTrayOnClose, OnContent = "Вкл", OffContent = "Выкл" };

        hwSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { HardwareDecoding = hwSw.IsChecked == true });
        autoNextSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { AutoPlayNextEpisode = autoNextSw.IsChecked == true });
        useExtSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { UseExternalPlayer = useExtSw.IsChecked == true });
        rewindBox.SelectionChanged += (_, _) => { if (rewindBox.SelectedItem is LabeledOption<int> r) _container.SettingsRepo.UpdateSettings(x => x with { RewindSeconds = r.Value }); };
        skipIntroBox.SelectionChanged += (_, _) => { if (skipIntroBox.SelectedItem is LabeledOption<int> si) _container.SettingsRepo.UpdateSettings(x => x with { IntroSkipSeconds = si.Value }); };
        resumeBox.SelectionChanged += (_, _) => { if (resumeBox.SelectedItem is LabeledOption<ResumeMode> rm) _container.SettingsRepo.UpdateSettings(x => x with { ResumeMode = rm.Value }); };
        extPlayerBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ExternalPlayerPath = extPlayerBox.Text ?? "" });
        rpcSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { DiscordRichPresenceEnabled = rpcSw.IsChecked == true });
        smtcSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { WindowsSmtcEnabled = smtcSw.IsChecked == true });
        traySw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { MinimizeToTrayOnClose = traySw.IsChecked == true });

        root.Children.Add(SectionHeader("🎬", OperatingSystem.IsWindows() ? "Плеер и интеграция с Windows" : "Плеер и интеграция с системой"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow("Аппаратное декодирование", OperatingSystem.IsWindows() ? "D3D11 / DXVA2 GPU-ускорение для плавного 4K HDR" : "VA-API / NVDEC / Vulkan GPU-ускорение через libmpv OpenGL", hwSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Шаг перемотки стрелками", "Интервал перемотки клавишами ← / →", rewindBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Кнопка пропуска заставки", "Длительность скачка кнопкой «Пропустить» в плеере", skipIntroBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Таймкоды и продолжение", "Автоматически возобновлять просмотр с места остановки", resumeBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Автопереключение серий", "Запускать следующий эпизод после завершения текущего", autoNextSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Внешний плеер по умолчанию", "Открывать видео во внешнем плеере (mpv / VLC / PotPlayer) вместо встроенного", useExtSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Обнаруженные плееры", detectedPlayers.Count > 0 ? $"Найдено программ: {string.Join(", ", detectedPlayers.Select(p => p.Name))}" : "Установите mpv / VLC / Celluloid либо укажите путь ниже", detectedBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Путь ко внешнему плееру", "Можно выбрать вручную или оставить автопоиск", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { extPlayerBox, browsePlayerBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow("Медиа-клавиши Windows (SMTC)", OperatingSystem.IsWindows() ? "Управление паузой с клавиатуры и оверлея громкости Windows" : "Доступно только в Windows", smtcSw),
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

        var lanCastSw = new ToggleSwitch { IsChecked = s.LanReceiverEnabled, OnContent = "Вкл", OffContent = "Выкл" };
        lanCastSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { LanReceiverEnabled = lanCastSw.IsChecked == true });

        var magnetBtn = new Button
        {
            Content = WindowsUriAssociation.IsMagnetRegistered() ? "Зарегистрировано ✓" : (OperatingSystem.IsWindows() ? "Привязать magnet: и .torrent" : "Создать .desktop и привязать magnet:")
        };
        magnetBtn.Click += (_, _) =>
        {
            var ok = WindowsUriAssociation.RegisterMagnetAndTorrent();
            magnetBtn.Content = ok ? "Зарегистрировано ✓" : "Ошибка регистрации";
        };

        var checkUpdateBtn = new Button { Content = "Проверить обновления", Classes = { "accent" } };
        checkUpdateBtn.Click += async (_, _) =>
        {
            var (res, err) = await _container.Updater.CheckForUpdatesAsync();
            if (res is not null && res.IsUpdateAvailable) _onShowUpdateDialog(res);
            else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Обновления", err ?? $"Установлена актуальная версия v{_container.Updater.CurrentVersion}");
        };

        root.Children.Add(SectionHeader("💾", "Загрузки, синхронизация и система"));
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                UiFactory.SettingRow("Папка загрузок", "Куда сохраняются офлайн-фильмы и сериалы", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { dlDirBox, pickDirBtn, openDirBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow("Параллельных загрузок", "Максимум одновременных скачиваний", concBox),
                UiFactory.Divider(),
                UiFactory.SettingRow("Приём видео с телефона (LAN Cast)", $"Адрес ПК в локальной сети: {LanCastServer.GetLocalIpHint()}:{s.LanReceiverPort} (перезапуск при смене)", lanCastSw),
                UiFactory.Divider(),
                UiFactory.SettingRow("Ссылки magnet: и файлы .torrent", OperatingSystem.IsWindows() ? "Открывать торрент-ссылки из браузера напрямую в Prism Desktop" : "Устанавливает ~/.local/share/applications/prism-desktop.desktop", magnetBtn),
                UiFactory.Divider(),
                UiFactory.SettingRow("Кэш постеров", "Временные изображения TMDB на диске", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { cacheTxt, clearCacheBtn } }),
                UiFactory.Divider(),
                UiFactory.SettingRow("Резервная копия (ПК ↔ Телефон)", "Экспорт и импорт закладок, таймкодов, истории и плагинов", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { exportBtn, importBtn } }),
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
