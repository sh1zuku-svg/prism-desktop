using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Prism.Desktop.Services;

public sealed class AsyncImageService
{
    private readonly HttpClient _http;
    private readonly string _cacheDir;
    private readonly ConcurrentDictionary<string, Bitmap?> _memCache = new();
    private readonly ConcurrentDictionary<string, Task<Bitmap?>> _inflight = new();

    public AsyncImageService(HttpClient http)
    {
        _http = http;
        _cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PrismDesktop", "img_cache");
        Directory.CreateDirectory(_cacheDir);
    }

    public long GetDiskCacheBytes()
    {
        try
        {
            if (!Directory.Exists(_cacheDir)) return 0;
            return Directory.EnumerateFiles(_cacheDir).Sum(f => new FileInfo(f).Length);
        }
        catch { return 0; }
    }

    public void ClearCache()
    {
        _memCache.Clear();
        try
        {
            if (!Directory.Exists(_cacheDir)) return;
            foreach (var f in Directory.EnumerateFiles(_cacheDir))
            {
                try { File.Delete(f); } catch { }
            }
        }
        catch { }
    }

    public void Bind(Image target, string? url, int decodeWidth = 360)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            target.Source = null;
            return;
        }
        target.Tag = url;
        if (_memCache.TryGetValue($"{decodeWidth}|{url}", out var cached) && cached is not null)
        {
            target.Source = cached;
            return;
        }

        _ = LoadAsync(url, decodeWidth).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully && t.Result is not null)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (Equals(target.Tag, url))
                    {
                        target.Opacity = 0;
                        target.Source = t.Result;
                        target.Transitions ??= new Avalonia.Animation.Transitions
                        {
                            new Avalonia.Animation.DoubleTransition
                            {
                                Property = Avalonia.Visual.OpacityProperty,
                                Duration = TimeSpan.FromMilliseconds(240),
                                Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                            }
                        };
                        target.Opacity = 1;
                    }
                });
            }
        });
    }

    public Task<Bitmap?> LoadAsync(string url, int decodeWidth = 360)
    {
        var key = $"{decodeWidth}|{url}";
        if (_memCache.TryGetValue(key, out var hit)) return Task.FromResult(hit);

        return _inflight.GetOrAdd(key, async k =>
        {
            try
            {
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(k)));
                var diskPath = Path.Combine(_cacheDir, hash + ".img");
                byte[] bytes;
                if (File.Exists(diskPath))
                {
                    bytes = await File.ReadAllBytesAsync(diskPath);
                }
                else
                {
                    using var resp = await _http.GetAsync(url);
                    if (!resp.IsSuccessStatusCode) return null;
                    bytes = await resp.Content.ReadAsByteArrayAsync();
                    try { await File.WriteAllBytesAsync(diskPath, bytes); } catch { /* ignore cache write error */ }
                }

                using var ms = new MemoryStream(bytes);
                var bmp = decodeWidth > 0 ? Bitmap.DecodeToWidth(ms, decodeWidth) : new Bitmap(ms);
                if (_memCache.Count > 240) _memCache.Clear();
                _memCache[k] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
            finally
            {
                _inflight.TryRemove(k, out _);
            }
        });
    }
}
