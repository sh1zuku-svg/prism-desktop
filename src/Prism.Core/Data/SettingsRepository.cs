using System.Text.Json;
using Prism.Core.Models;

namespace Prism.Core.Data;

public sealed record PrismBackupPayload(
    int Version,
    AppSettings Settings,
    IReadOnlyList<string> Plugins,
    IReadOnlyList<BookmarkEntry> Bookmarks,
    IReadOnlyList<TimelineEntry> Timelines);

public sealed class SettingsRepository
{
    private readonly string _settingsPath;
    private readonly string _accountPath;
    private readonly string _uidPath;
    private readonly object _lock = new();

    private AppSettings _currentSettings;
    private CubAccount _currentAccount;
    private string _uid;

    public event Action<AppSettings>? SettingsChanged;
    public event Action<CubAccount>? AccountChanged;

    public SettingsRepository(string? appDataDir = null)
    {
        var dir = string.IsNullOrWhiteSpace(appDataDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PrismDesktop")
            : appDataDir;
        Directory.CreateDirectory(dir);
        _settingsPath = Path.Combine(dir, "settings.json");
        _accountPath = Path.Combine(dir, "account.json");
        _uidPath = Path.Combine(dir, "device_uid.txt");

        _currentSettings = LoadOrDefault(_settingsPath, new AppSettings());
        _currentAccount = LoadOrDefault(_accountPath, new CubAccount());
        _uid = LoadOrCreateUid();
    }

    public AppSettings CurrentSettings
    {
        get { lock (_lock) return _currentSettings; }
    }

    public CubAccount CurrentAccount
    {
        get { lock (_lock) return _currentAccount; }
    }

    public string DeviceUid
    {
        get { lock (_lock) return _uid; }
    }

    public void UpdateSettings(Func<AppSettings, AppSettings> transform)
    {
        AppSettings updated;
        lock (_lock)
        {
            updated = transform(_currentSettings);
            _currentSettings = updated;
            Save(_settingsPath, updated);
        }
        SettingsChanged?.Invoke(updated);
    }

    public void UpdateAccount(CubAccount account)
    {
        lock (_lock)
        {
            _currentAccount = account;
            Save(_accountPath, account);
        }
        AccountChanged?.Invoke(account);
    }

    private string LoadOrCreateUid()
    {
        try
        {
            if (File.Exists(_uidPath))
            {
                var existing = File.ReadAllText(_uidPath).Trim();
                if (!string.IsNullOrWhiteSpace(existing)) return existing;
            }
            var generated = Guid.NewGuid().ToString("N")[..12];
            File.WriteAllText(_uidPath, generated);
            return generated;
        }
        catch
        {
            return Guid.NewGuid().ToString("N")[..12];
        }
    }

    private static T LoadOrDefault<T>(string path, T fallback)
    {
        try
        {
            if (!File.Exists(path)) return fallback;
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, JsonHelpers.JsonOptions) ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static void Save<T>(string path, T value)
    {
        try
        {
            var json = JsonSerializer.Serialize(value, JsonHelpers.JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore IO errors on shutdown races
        }
    }
}
