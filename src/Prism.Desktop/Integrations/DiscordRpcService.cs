using DiscordRPC;

namespace Prism.Desktop.Integrations;

public sealed class DiscordRpcService : IDisposable
{
    private const string DefaultAppId = "1325000000000000000";
    private DiscordRpcClient? _client;
    private bool _enabled;

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
        {
            Clear();
            DisposeClient();
        }
        else if (_client is null)
        {
            try
            {
                _client = new DiscordRpcClient(DefaultAppId);
                _client.Initialize();
            }
            catch
            {
                _client = null;
            }
        }
    }

    public void SetBrowsing(string? section = null)
    {
        if (!_enabled) return;
        SetEnabled(true);
        try
        {
            var state = string.IsNullOrWhiteSpace(section)
                ? Prism.Core.I18n.L10n.T("Выбирает что посмотреть", "Обирає що подивитися", "Choosing what to watch")
                : section;
            _client?.SetPresence(new RichPresence
            {
                Details = "Prism Desktop",
                State = state,
                Assets = new Assets { LargeImageKey = "prism_logo", LargeImageText = "Prism Desktop" }
            });
        }
        catch { /* ignore */ }
    }

    public void SetWatching(string title, string episodeLabel = "")
    {
        if (!_enabled) return;
        SetEnabled(true);
        try
        {
            _client?.SetPresence(new RichPresence
            {
                Details = title,
                State = string.IsNullOrWhiteSpace(episodeLabel)
                    ? Prism.Core.I18n.L10n.T("Смотрит в Prism Desktop", "Дивиться у Prism Desktop", "Watching in Prism Desktop")
                    : episodeLabel,
                Timestamps = Timestamps.Now,
                Assets = new Assets { LargeImageKey = "prism_logo", LargeImageText = "Prism Desktop" }
            });
        }
        catch { /* ignore */ }
    }

    public void Clear()
    {
        try { _client?.ClearPresence(); } catch { /* ignore */ }
    }

    private void DisposeClient()
    {
        try { _client?.Dispose(); } catch { /* ignore */ }
        _client = null;
    }

    public void Dispose() => DisposeClient();
}
