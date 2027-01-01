#if WINDOWS
using Windows.Media;
using Windows.Media.Playback;
#endif

namespace Prism.Desktop.Integrations;

public sealed class WindowsSmtcService : IDisposable
{
#if WINDOWS
    private MediaPlayer? _dummyPlayer;
    private SystemMediaTransportControls? _smtc;
#endif

    public event Action? PlayRequested;
    public event Action? PauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;

    public void Initialize(bool enabled)
    {
#if WINDOWS
        if (!OperatingSystem.IsWindows() || !enabled) return;
        if (_smtc is not null) return;
        try
        {
            _dummyPlayer = new MediaPlayer();
            _smtc = _dummyPlayer.SystemMediaTransportControls;
            _dummyPlayer.CommandManager.IsEnabled = false;
            _smtc.IsEnabled = true;
            _smtc.IsPlayEnabled = true;
            _smtc.IsPauseEnabled = true;
            _smtc.IsNextEnabled = true;
            _smtc.IsPreviousEnabled = true;
            _smtc.ButtonPressed += OnButtonPressed;
        }
        catch
        {
            Dispose();
        }
#endif
    }

    public void UpdateNowPlaying(string title, string subtitle, bool isPlaying)
    {
#if WINDOWS
        if (_smtc is null) return;
        try
        {
            _smtc.PlaybackStatus = isPlaying
                ? MediaPlaybackStatus.Playing
                : MediaPlaybackStatus.Paused;
            var updater = _smtc.DisplayUpdater;
            updater.Type = MediaPlaybackType.Video;
            updater.VideoProperties.Title = title;
            updater.VideoProperties.Subtitle = subtitle;
            updater.Update();
        }
        catch { /* ignore */ }
#endif
    }

    public void Clear()
    {
#if WINDOWS
        if (_smtc is null) return;
        try
        {
            _smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
            _smtc.DisplayUpdater.ClearAll();
            _smtc.DisplayUpdater.Update();
        }
        catch { /* ignore */ }
#endif
    }

#if WINDOWS
    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        switch (args.Button)
        {
            case SystemMediaTransportControlsButton.Play:
                PlayRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Pause:
                PauseRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Next:
                NextRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Previous:
                PreviousRequested?.Invoke();
                break;
        }
    }
#endif

    public void Dispose()
    {
#if WINDOWS
        if (_smtc is not null)
        {
            try { _smtc.ButtonPressed -= OnButtonPressed; } catch { }
            _smtc = null;
        }
        try { _dummyPlayer?.Dispose(); } catch { }
        _dummyPlayer = null;
#else
        _ = PlayRequested;
        _ = PauseRequested;
        _ = NextRequested;
        _ = PreviousRequested;
#endif
    }
}
