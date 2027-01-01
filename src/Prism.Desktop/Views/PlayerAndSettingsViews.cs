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
using Prism.Desktop.Theming;

namespace Prism.Desktop.Views;

public sealed class PlayerView : UserControl, IDisposable
{
    private readonly PrismContainer _container;
    private readonly WindowsSmtcService _smtc;
    private readonly DiscordRpcService _discordRpc;
    private readonly Action _onClose;
    private readonly Action<bool> _onToggleFullscreen;

    private readonly MpvEngine _mpv = new();
    private readonly MpvVideoHost _videoHost = new();
    private readonly DispatcherTimer _tickTimer;

    private PlaybackQueueContext _queue;
    private string _activeUrl;
    private string _activeTitle;

    private readonly TextBlock _titleTxt = new() { FontWeight = FontWeight.SemiBold, FontSize = 16, Foreground = Brushes.White };
    private readonly TextBlock _timeTxt = new() { Text = "00:00 / 00:00", Foreground = Brushes.White, FontSize = 12 };
    private readonly TextBlock _telemetryTxt = new() { Foreground = Brushes.LightGray, FontSize = 12 };
    private readonly Slider _seekSlider = new() { Minimum = 0, Maximum = 100 };
    private readonly Slider _volumeSlider = new() { Minimum = 0, Maximum = 100, Value = 100, Width = 110 };
    private readonly Button _playPauseBtn = new() { Content = "⏸" };
    private readonly Button _nextBtn = new() { Content = "⏭ Следующая", IsVisible = false };
    private readonly Border _missingMpvBanner = new() { IsVisible = false };

    private bool _isDraggingSeek;
    private bool _isFullscreen;
    private bool _isMuted;
    private int _aspectMode;
    private float _boostDb;
    private double _speed = 1.0;
    private bool _autoAdvanced;
    private int _tickCount;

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
        PointerWheelChanged += OnPlayerWheel;

        var backBtn = new Button { Content = "← Закрыть плеер" };
        backBtn.Click += (_, _) => _onClose();

        var boostBox = new ComboBox
        {
            ItemsSource = new[] { "Усиление: Выкл", "+3 dB", "+6 dB", "+9 dB", "+12 dB" },
            SelectedIndex = 0,
            Width = 145
        };
        boostBox.SelectionChanged += (_, _) =>
        {
            _boostDb = boostBox.SelectedIndex switch { 1 => 3f, 2 => 6f, 3 => 9f, 4 => 12f, _ => 0f };
            _mpv.SetAudioBoostDb(_boostDb);
        };

        var speedBox = new ComboBox
        {
            ItemsSource = new[] { "0.5x", "0.75x", "1.0x", "1.25x", "1.5x", "2.0x" },
            SelectedIndex = 2,
            Width = 85
        };
        speedBox.SelectionChanged += (_, _) =>
        {
            _speed = speedBox.SelectedIndex switch { 0 => 0.5, 1 => 0.75, 2 => 1.0, 3 => 1.25, 4 => 1.5, _ => 2.0 };
            _mpv.SetSpeed(_speed);
        };

        var tracksBtn = new Button { Content = "Дорожки / Субтитры" };
        tracksBtn.Click += async (_, _) => await ShowTracksDialogAsync();

        var skipBtn = new Button { Content = "+85с" };
        skipBtn.Click += (_, _) => _mpv.SeekRelative(85);

        var aspectBtn = new Button { Content = "Масштаб" };
        aspectBtn.Click += (_, _) =>
        {
            _aspectMode = (_aspectMode + 1) % 4;
            _mpv.SetAspectMode(_aspectMode);
        };

        var extBtn = new Button { Content = "Внешний плеер" };
        extBtn.Click += (_, _) => OpenExternal();

        var dlBtn = new Button { Content = "⬇ Скачать" };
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

        var fsBtn = new Button { Content = "⛶" };
        fsBtn.Click += (_, _) => ToggleFullscreen();

        _playPauseBtn.Click += (_, _) => _mpv.TogglePause();
        _nextBtn.Click += (_, _) => SwitchToEpisode(_queue.CurrentIndex + 1);
        _volumeSlider.ValueChanged += (_, e) => _mpv.SetVolume((int)e.NewValue);
        _seekSlider.AddHandler(PointerPressedEvent, (_, _) => _isDraggingSeek = true, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _seekSlider.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _isDraggingSeek = false;
            _mpv.SeekAbsolute(_seekSlider.Value);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // Missing libmpv-2.dll helper banner (lets user open in PotPlayer/VLC or point to folder)
        var openExtFallbackBtn = new Button { Content = "Открыть во внешнем плеере", Classes = { "accent" } };
        openExtFallbackBtn.Click += (_, _) => OpenExternal();
        _missingMpvBanner.Background = new SolidColorBrush(Color.Parse("#CC161922"));
        _missingMpvBanner.CornerRadius = new CornerRadius(12);
        _missingMpvBanner.Padding = new Thickness(20);
        _missingMpvBanner.HorizontalAlignment = HorizontalAlignment.Center;
        _missingMpvBanner.VerticalAlignment = VerticalAlignment.Center;
        _missingMpvBanner.Child = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 480,
            Children =
            {
                new TextBlock { Text = "Не найден встроенный модуль libmpv-2.dll", FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                new TextBlock
                {
                    Text = $"Поместите libmpv-2.dll рядом с PrismDesktop.exe или в {MpvLibraryLocator.LocalBinDir}, либо используйте внешний плеер (VLC / PotPlayer / MPC-HC).",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brushes.LightGray
                },
                openExtFallbackBtn
            }
        };

        var topBar = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#AA0B0D12")),
            Padding = new Thickness(16, 10),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new DockPanel
            {
                LastChildFill = true,
                Children =
                {
                    backBtn,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        [DockPanel.DockProperty] = Dock.Right,
                        Children = { tracksBtn, boostBox, speedBox, aspectBtn, dlBtn, extBtn, fsBtn }
                    },
                    new StackPanel
                    {
                        Margin = new Thickness(14, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { _titleTxt, _telemetryTxt }
                    }
                }
            }
        };

        var bottomBar = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#CC0B0D12")),
            Padding = new Thickness(16, 10),
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    _seekSlider,
                    new DockPanel
                    {
                        LastChildFill = false,
                        Children =
                        {
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                [DockPanel.DockProperty] = Dock.Left,
                                Children = { _playPauseBtn, _timeTxt, _nextBtn, skipBtn }
                            },
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 6,
                                [DockPanel.DockProperty] = Dock.Right,
                                VerticalAlignment = VerticalAlignment.Center,
                                Children = { new TextBlock { Text = "🔊", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center }, _volumeSlider }
                            }
                        }
                    }
                }
            }
        };

        _videoHost.HandleCreated += hwnd =>
        {
            var hw = _container.SettingsRepo.CurrentSettings.HardwareDecoding;
            if (_mpv.Initialize(hwnd, hw))
            {
                LoadCurrentEpisode();
            }
            else
            {
                Dispatcher.UIThread.Post(() => _missingMpvBanner.IsVisible = true);
            }
        };

        Content = new Grid
        {
            Background = Brushes.Black,
            Children = { _videoHost, _missingMpvBanner, topBar, bottomBar }
        };

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _tickTimer.Tick += OnTick;
        _tickTimer.Start();

        _smtc.PlayRequested += () => Dispatcher.UIThread.Post(() => _mpv.SetPaused(false));
        _smtc.PauseRequested += () => Dispatcher.UIThread.Post(() => _mpv.SetPaused(true));
        _smtc.NextRequested += () => Dispatcher.UIThread.Post(() => SwitchToEpisode(_queue.CurrentIndex + 1));
        _smtc.PreviousRequested += () => Dispatcher.UIThread.Post(() => SwitchToEpisode(_queue.CurrentIndex - 1));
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
        _nextBtn.IsVisible = _queue.Items is { Count: > 1 } && _queue.CurrentIndex + 1 < _queue.Items.Count;

        _mpv.LoadFile(cur.StreamUrl);
        _mpv.SetAudioBoostDb(_boostDb);
        _mpv.SetSpeed(_speed);

        var epLabel = cur.Season > 0 && cur.Episode > 0 ? $"S{cur.Season:00}E{cur.Episode:00}" : "";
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
            Dispatcher.UIThread.Post(() => _mpv.SeekAbsolute(saved.PositionMs / 1000.0));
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
        if (!_mpv.IsInitialized) return;
        var (pos, dur, paused, buffering, eof) = _mpv.ReadState();
        _playPauseBtn.Content = paused ? "▶" : "⏸";
        if (dur > 0)
        {
            _seekSlider.Maximum = dur;
            if (!_isDraggingSeek) _seekSlider.Value = Math.Clamp(pos, 0, dur);
            _timeTxt.Text = $"{Fmt(pos)} / {Fmt(dur)}";
        }

        _tickCount++;
        if (_tickCount % 10 == 0 && dur > 0) SaveCurrentTimeline(pos, dur);

        if (!string.IsNullOrWhiteSpace(_queue.TorrHash) && (buffering || _tickCount % 4 == 0))
        {
            var st = await _container.TorrServer.GetLiveStatsAsync(_queue.TorrHash);
            if (st is not null)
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

    private async Task ShowTracksDialogAsync()
    {
        var tracks = _mpv.GetTracks();
        var panel = new StackPanel { Spacing = 8, Width = 440 };

        panel.Children.Add(new TextBlock { Text = "Аудиодорожки:", FontWeight = FontWeight.SemiBold });
        foreach (var a in tracks.Where(t => t.Type == "audio"))
        {
            var b = new Button { Content = $"{(a.Selected ? "✓ " : "")}#{a.Id} {a.Title} [{a.Lang} {a.Codec}]", HorizontalAlignment = HorizontalAlignment.Stretch };
            var id = a.Id;
            b.Click += (_, _) => _mpv.SetAudioTrack(id);
            panel.Children.Add(b);
        }

        panel.Children.Add(new TextBlock { Text = "Субтитры:", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
        var offSub = new Button { Content = "Отключить субтитры", HorizontalAlignment = HorizontalAlignment.Stretch };
        offSub.Click += (_, _) => _mpv.SetSubtitleTrack(0);
        panel.Children.Add(offSub);
        foreach (var sub in tracks.Where(t => t.Type == "sub"))
        {
            var b = new Button { Content = $"{(sub.Selected ? "✓ " : "")}#{sub.Id} {sub.Title} [{sub.Lang} {sub.Codec}]", HorizontalAlignment = HorizontalAlignment.Stretch };
            var id = sub.Id;
            b.Click += (_, _) => _mpv.SetSubtitleTrack(id);
            panel.Children.Add(b);
        }

        var loadSubBtn = new Button { Content = "Загрузить файл субтитров (.srt / .ass / .vtt)" };
        loadSubBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Выберите файл субтитров" });
            if (picked.Count > 0) _mpv.AddExternalSubtitle(picked[0].Path.LocalPath);
        };
        panel.Children.Add(loadSubBtn);

        await new FluentAvalonia.UI.Controls.ContentDialog
        {
            Title = "Дорожки и субтитры",
            Content = new ScrollViewer { MaxHeight = 420, Content = panel },
            CloseButtonText = "Закрыть"
        }.ShowAsync(TopLevel.GetTopLevel(this));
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
        var step = Math.Max(5, _container.SettingsRepo.CurrentSettings.RewindSeconds);
        switch (e.Key)
        {
            case Key.Space: _mpv.TogglePause(); e.Handled = true; break;
            case Key.Left: _mpv.SeekRelative(-step); e.Handled = true; break;
            case Key.Right: _mpv.SeekRelative(step); e.Handled = true; break;
            case Key.Up: _volumeSlider.Value = Math.Min(100, _volumeSlider.Value + 5); e.Handled = true; break;
            case Key.Down: _volumeSlider.Value = Math.Max(0, _volumeSlider.Value - 5); e.Handled = true; break;
            case Key.M: _isMuted = !_isMuted; _mpv.SetMute(_isMuted); e.Handled = true; break;
            case Key.F: case Key.F11: ToggleFullscreen(); e.Handled = true; break;
            case Key.N: SwitchToEpisode(_queue.CurrentIndex + 1); e.Handled = true; break;
            case Key.Escape:
                if (_isFullscreen) ToggleFullscreen(); else _onClose();
                e.Handled = true;
                break;
        }
    }

    private void OnPlayerWheel(object? sender, PointerWheelEventArgs e)
    {
        _volumeSlider.Value = Math.Clamp(_volumeSlider.Value + e.Delta.Y * 5, 0, 100);
    }

    private void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        _onToggleFullscreen(_isFullscreen);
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
        _tickTimer.Stop();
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

    public SettingsView(
        PrismContainer container,
        Action onThemeChanged,
        Action<UpdateCheckResult> onShowUpdateDialog)
    {
        _container = container;
        _onThemeChanged = onThemeChanged;
        _onShowUpdateDialog = onShowUpdateDialog;

        var s = _container.SettingsRepo.CurrentSettings;
        var root = new StackPanel { Margin = new Thickness(24, 16), Spacing = 16, MaxWidth = 860 };

        // ---- 1. Style & OS Theme ----
        var styleBox = new ComboBox { ItemsSource = Enum.GetValues<DesktopVisualStyle>(), SelectedItem = s.VisualStyle, Width = 220 };
        var themeBox = new ComboBox { ItemsSource = Enum.GetValues<ThemeMode>(), SelectedItem = s.ThemeMode, Width = 180 };
        var accentBox = new ComboBox { ItemsSource = Enum.GetValues<AccentPalette>(), SelectedItem = s.AccentPalette, Width = 180 };
        var langBox = new ComboBox { ItemsSource = new[] { "ru", "uk", "en" }, SelectedItem = s.AppLanguage, Width = 100 };

        styleBox.SelectionChanged += (_, _) =>
        {
            if (styleBox.SelectedItem is DesktopVisualStyle v)
            {
                _container.SettingsRepo.UpdateSettings(x => x with { VisualStyle = v });
                _onThemeChanged();
            }
        };
        themeBox.SelectionChanged += (_, _) =>
        {
            if (themeBox.SelectedItem is ThemeMode m)
            {
                _container.SettingsRepo.UpdateSettings(x => x with { ThemeMode = m });
                _onThemeChanged();
            }
        };
        accentBox.SelectionChanged += (_, _) =>
        {
            if (accentBox.SelectedItem is AccentPalette p)
            {
                _container.SettingsRepo.UpdateSettings(x => x with { AccentPalette = p });
                _onThemeChanged();
            }
        };
        langBox.SelectionChanged += (_, _) =>
        {
            if (langBox.SelectedItem is string l)
                _container.SettingsRepo.UpdateSettings(x => x with { AppLanguage = l, TmdbLanguage = l });
        };

        var osInfo = WindowsThemeManager.IsWindows11 ? "Обнаружена Windows 11 (Mica + скругления)" : "Обнаружена Windows 10 (Acrylic Fluent)";
        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Внешний вид и система", FontSize = 18, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = osInfo, FontSize = 12, Opacity = 0.75 },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { styleBox, themeBox, accentBox, langBox } }
            }
        }));

        // ---- 2. Embedded TorrServer.exe & External TorrServer ----
        var embeddedSw = new ToggleSwitch { IsChecked = s.UseEmbeddedTorrServer, Content = "Встроенный TorrServer.exe (авто на ПК)" };
        var torrStatusTxt = new TextBlock { Text = _container.TorrServerProcess.IsRunning ? "● Запущен" : (_container.TorrServerProcess.IsBinaryInstalled ? "Установлен (остановлен)" : "Не установлен"), Opacity = 0.85 };
        var installTorrBtn = new Button { Content = _container.TorrServerProcess.IsRunning ? "Остановить TorrServer" : "Установить / Запустить TorrServer", Classes = { "accent" } };
        var extTorrBox = new TextBox { Watermark = "Внешний TorrServer URL (если встроенный выкл)", Text = s.TorrserverUrl, Width = 380 };

        embeddedSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { UseEmbeddedTorrServer = embeddedSw.IsChecked == true });
        extTorrBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { TorrserverUrl = extTorrBox.Text ?? "" });
        installTorrBtn.Click += async (_, _) =>
        {
            if (_container.TorrServerProcess.IsRunning)
            {
                _container.TorrServerProcess.Stop();
                torrStatusTxt.Text = "Остановлен";
                installTorrBtn.Content = "Запустить TorrServer";
            }
            else
            {
                torrStatusTxt.Text = "Скачивание / запуск...";
                var (ok, msg) = await _container.TorrServerProcess.InstallAndStartAsync(pct =>
                    Dispatcher.UIThread.Post(() => torrStatusTxt.Text = $"Скачивание TorrServer: {pct}%"));
                torrStatusTxt.Text = ok ? $"● {msg}" : $"Ошибка: {msg}";
                installTorrBtn.Content = ok ? "Остановить TorrServer" : "Установить / Запустить TorrServer";
            }
        };

        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "TorrServer", FontSize = 18, FontWeight = FontWeight.SemiBold },
                embeddedSw,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { installTorrBtn, torrStatusTxt } },
                extTorrBox
            }
        }));

        // ---- 3. Torrent Parser & Presets ----
        var parserBox = new ComboBox { ItemsSource = Enum.GetValues<ParserType>(), SelectedItem = s.ParserType, Width = 150 };
        var jackUrlBox = new TextBox { Watermark = "Jackett / JacRed URL", Text = s.JackettUrl, Width = 300 };
        var jackKeyBox = new TextBox { Watermark = "API Key", Text = s.JackettKey, Width = 160 };
        var presetCombo = new ComboBox { PlaceholderText = "Выбрать пресет трекеров...", ItemsSource = TorrentParserClient.JackettPresets.Select(p => p.Name).ToList(), Width = 240 };

        parserBox.SelectionChanged += (_, _) => { if (parserBox.SelectedItem is ParserType pt) _container.SettingsRepo.UpdateSettings(x => x with { ParserType = pt }); };
        jackUrlBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { JackettUrl = jackUrlBox.Text ?? "" });
        jackKeyBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { JackettKey = jackKeyBox.Text ?? "" });
        presetCombo.SelectionChanged += (_, _) =>
        {
            if (presetCombo.SelectedIndex >= 0 && presetCombo.SelectedIndex < TorrentParserClient.JackettPresets.Count)
            {
                var p = TorrentParserClient.JackettPresets[presetCombo.SelectedIndex];
                jackUrlBox.Text = p.PrimaryUrl;
                jackKeyBox.Text = p.PrimaryKey;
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

        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Парсер торрентов (Jackett / Prowlarr / TorrServer)", FontSize = 18, FontWeight = FontWeight.SemiBold },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { parserBox, presetCombo } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { jackUrlBox, jackKeyBox } }
            }
        }));

        // ---- 4. Desktop Player, Tray, SMTC, Discord RPC, Backups & Updates ----
        var hwSw = new ToggleSwitch { IsChecked = s.HardwareDecoding, Content = "Аппаратное декодирование (D3D11 / DXVA2)" };
        var rpcSw = new ToggleSwitch { IsChecked = s.DiscordRichPresenceEnabled, Content = "Discord Rich Presence" };
        var smtcSw = new ToggleSwitch { IsChecked = s.WindowsSmtcEnabled, Content = "Медиа-клавиши Windows (SMTC)" };
        var traySw = new ToggleSwitch { IsChecked = s.MinimizeToTrayOnClose, Content = "Сворачивать в трей при закрытии (фоновые загрузки)" };
        var extPlayerBox = new TextBox { Watermark = "Путь к внешнему плееру (PotPlayer / VLC, опц.)", Text = s.ExternalPlayerPath, Width = 380 };

        hwSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { HardwareDecoding = hwSw.IsChecked == true });
        rpcSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { DiscordRichPresenceEnabled = rpcSw.IsChecked == true });
        smtcSw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { WindowsSmtcEnabled = smtcSw.IsChecked == true });
        traySw.IsCheckedChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { MinimizeToTrayOnClose = traySw.IsChecked == true });
        extPlayerBox.TextChanged += (_, _) => _container.SettingsRepo.UpdateSettings(x => x with { ExternalPlayerPath = extPlayerBox.Text ?? "" });

        var exportBtn = new Button { Content = "Экспорт бэкапа (.json)" };
        exportBtn.Click += async (_, _) =>
        {
            var top = TopLevel.GetTopLevel(this);
            if (top is null) return;
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "prism-backup.json" });
            if (file is not null) File.WriteAllText(file.Path.LocalPath, await _container.Repository.ExportBackupJsonAsync());
        };

        var importBtn = new Button { Content = "Импорт бэкапа (.json)" };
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

        var checkUpdateBtn = new Button { Content = "Проверить обновления GitHub", Classes = { "accent" } };
        checkUpdateBtn.Click += async (_, _) =>
        {
            var (res, err) = await _container.Updater.CheckForUpdatesAsync();
            if (res is not null && res.IsUpdateAvailable) _onShowUpdateDialog(res);
            else await UiFactory.ShowMessageAsync(TopLevel.GetTopLevel(this), "Обновления", err ?? $"У вас последняя версия v{_container.Updater.CurrentVersion}");
        };

        root.Children.Add(UiFactory.SurfaceCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Плеер, Интеграции и Обновления", FontSize = 18, FontWeight = FontWeight.SemiBold },
                hwSw, rpcSw, smtcSw, traySw, extPlayerBox,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { exportBtn, importBtn, checkUpdateBtn } }
            }
        }));

        Content = new ScrollViewer { Content = root };
    }
}
