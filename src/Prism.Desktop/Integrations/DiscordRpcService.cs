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

    public void SetBrowsing(string section = "Выбирает что посмотреть")
    {
        if (!_enabled) return;
        SetEnabled(true);
        try
        {
            _client?.SetPresence(new RichPresence
            {
                Details = "Prism Desktop",
                State = section,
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
                State = string.IsNullOrWhiteSpace(episodeLabel) ? "Смотрит в Prism Desktop" : episodeLabel,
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
