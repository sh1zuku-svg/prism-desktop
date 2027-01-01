using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Prism.Desktop.Integrations;

public sealed record MpvTrackInfo(int Id, string Type, string Title, string Lang, string Codec, bool Selected);

public static class MpvLibraryLocator
{
    public static string LocalBinDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PrismDesktop", "bin");

    public static string? FindMpvDll()
    {
        if (OperatingSystem.IsWindows())
        {
            var names = new[] { "libmpv-2.dll", "mpv-2.dll", "mpv-1.dll" };
            var dirs = new[] { AppContext.BaseDirectory, LocalBinDir };
            foreach (var dir in dirs)
            {
                foreach (var n in names)
                {
                    var p = Path.Combine(dir, n);
                    if (File.Exists(p)) return p;
                }
            }
            return null;
        }

        var unixNames = new[] { "libmpv.so.2", "libmpv.so", "libmpv.so.1" };
        var unixDirs = new[]
        {
            AppContext.BaseDirectory,
            LocalBinDir,
            "/usr/lib/x86_64-linux-gnu",
            "/usr/lib/aarch64-linux-gnu",
            "/usr/lib64",
            "/usr/lib",
            "/usr/local/lib"
        };
        foreach (var dir in unixDirs)
        {
            foreach (var n in unixNames)
            {
                var p = Path.Combine(dir, n);
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }

    public static bool IsAvailable => MpvNative.EnsureLoaded();
}

internal static unsafe class MpvNative
{
    private static readonly object InitLock = new();
    private static IntPtr _libHandle = IntPtr.Zero;
    private static bool _exportsLoaded;

    private static delegate* unmanaged[Cdecl]<IntPtr> _mpvCreate;
    private static delegate* unmanaged[Cdecl]<IntPtr, int> _mpvInitialize;
    private static delegate* unmanaged[Cdecl]<IntPtr, void> _mpvTerminateDestroy;
    private static delegate* unmanaged[Cdecl]<IntPtr, void> _mpvFree;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, int> _mpvSetOptionString;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, int> _mpvSetPropertyString;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr> _mpvGetPropertyString;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, int, void*, int> _mpvGetProperty;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte**, int> _mpvCommand;
    private static delegate* unmanaged[Cdecl]<IntPtr*, IntPtr, MpvRenderParam*, int> _mpvRenderContextCreate;
    private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void> _mpvRenderContextSetUpdateCallback;
    private static delegate* unmanaged[Cdecl]<IntPtr, ulong> _mpvRenderContextUpdate;
    private static delegate* unmanaged[Cdecl]<IntPtr, MpvRenderParam*, int> _mpvRenderContextRender;
    private static delegate* unmanaged[Cdecl]<IntPtr, void> _mpvRenderContextFree;

    private const int MpvFormatFlag = 3;
    private const int MpvFormatDouble = 5;

    public static bool EnsureLoaded()
    {
        if (_libHandle != IntPtr.Zero && _exportsLoaded) return true;
        lock (InitLock)
        {
            if (_libHandle == IntPtr.Zero)
            {
                var path = MpvLibraryLocator.FindMpvDll();
                if (path is null || !NativeLibrary.TryLoad(path, out _libHandle))
                {
                    var fallbacks = OperatingSystem.IsWindows()
                        ? new[] { "libmpv-2.dll", "mpv-2.dll" }
                        : new[] { "libmpv.so.2", "libmpv.so", "libmpv.so.1" };
                    foreach (var fb in fallbacks)
                    {
                        if (NativeLibrary.TryLoad(fb, out _libHandle)) break;
                    }
                }
            }
            if (_libHandle == IntPtr.Zero) return false;
            if (!_exportsLoaded)
            {
                _mpvCreate = (delegate* unmanaged[Cdecl]<IntPtr>)GetExportPtr("mpv_create");
                _mpvInitialize = (delegate* unmanaged[Cdecl]<IntPtr, int>)GetExportPtr("mpv_initialize");
                _mpvTerminateDestroy = (delegate* unmanaged[Cdecl]<IntPtr, void>)GetExportPtr("mpv_terminate_destroy");
                _mpvFree = (delegate* unmanaged[Cdecl]<IntPtr, void>)GetExportPtr("mpv_free");
                _mpvSetOptionString = (delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, int>)GetExportPtr("mpv_set_option_string");
                _mpvSetPropertyString = (delegate* unmanaged[Cdecl]<IntPtr, byte*, byte*, int>)GetExportPtr("mpv_set_property_string");
                _mpvGetPropertyString = (delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr>)GetExportPtr("mpv_get_property_string");
                NativeLibrary.TryGetExport(_libHandle, "mpv_get_property", out var getPropPtr);
                _mpvGetProperty = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int, void*, int>)getPropPtr;
                _mpvCommand = (delegate* unmanaged[Cdecl]<IntPtr, byte**, int>)GetExportPtr("mpv_command");
                _mpvRenderContextCreate = (delegate* unmanaged[Cdecl]<IntPtr*, IntPtr, MpvRenderParam*, int>)GetExportPtr("mpv_render_context_create");
                _mpvRenderContextSetUpdateCallback = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)GetExportPtr("mpv_render_context_set_update_callback");
                _mpvRenderContextUpdate = (delegate* unmanaged[Cdecl]<IntPtr, ulong>)GetExportPtr("mpv_render_context_update");
                _mpvRenderContextRender = (delegate* unmanaged[Cdecl]<IntPtr, MpvRenderParam*, int>)GetExportPtr("mpv_render_context_render");
                _mpvRenderContextFree = (delegate* unmanaged[Cdecl]<IntPtr, void>)GetExportPtr("mpv_render_context_free");
                _exportsLoaded = true;
            }
            return true;
        }
    }

    private static IntPtr GetExportPtr(string name) => NativeLibrary.GetExport(_libHandle, name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate IntPtr GetProcAddressCallback(IntPtr ctx, byte* name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void RenderUpdateCallback(IntPtr ctx);

    // mpv render_gl API
    internal const int MpvRenderParamInvalid = 0;
    internal const int MpvRenderParamApiType = 1;
    internal const int MpvRenderParamOpenglInitParams = 2;
    internal const int MpvRenderParamOpenglFbo = 3;
    internal const int MpvRenderParamFlipY = 4;

    [StructLayout(LayoutKind.Sequential)]
    internal struct MpvRenderParam
    {
        public int Type;
        public IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MpvOpenGlInitParams
    {
        public IntPtr GetProcAddress;
        public IntPtr GetProcAddressCtx;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MpvOpenGlFbo
    {
        public int Fbo;
        public int W;
        public int H;
        public int InternalFormat;
    }

    public static IntPtr Create()
    {
        EnsureLoaded();
        return _mpvCreate();
    }

    public static int Initialize(IntPtr ctx) => _mpvInitialize(ctx);
    public static void TerminateDestroy(IntPtr ctx) => _mpvTerminateDestroy(ctx);
    public static void Free(IntPtr ptr) => _mpvFree(ptr);

    public static int RenderContextCreate(out IntPtr res, IntPtr mpv, MpvRenderParam* paramList)
    {
        IntPtr local = IntPtr.Zero;
        var rc = _mpvRenderContextCreate(&local, mpv, paramList);
        res = local;
        return rc;
    }

    public static void RenderContextSetUpdateCallback(IntPtr ctx, IntPtr callback, IntPtr callbackCtx) =>
        _mpvRenderContextSetUpdateCallback(ctx, callback, callbackCtx);

    public static ulong RenderContextUpdate(IntPtr ctx) => _mpvRenderContextUpdate(ctx);
    public static int RenderContextRender(IntPtr ctx, MpvRenderParam* paramList) => _mpvRenderContextRender(ctx, paramList);
    public static void RenderContextFree(IntPtr ctx) => _mpvRenderContextFree(ctx);

    private static int WithNullTerminatedUtf8(string s, Span<byte> stackBuf, out byte[]? rented, out int len)
    {
        var maxBytes = Encoding.UTF8.GetMaxByteCount(s.Length) + 1;
        if (maxBytes <= stackBuf.Length)
        {
            len = Encoding.UTF8.GetBytes(s, stackBuf);
            stackBuf[len] = 0;
            rented = null;
            return len;
        }
        rented = new byte[maxBytes];
        len = Encoding.UTF8.GetBytes(s, rented);
        rented[len] = 0;
        return len;
    }

    public static int SetOption(IntPtr ctx, string name, string value)
    {
        Span<byte> nStack = stackalloc byte[128];
        Span<byte> vStack = stackalloc byte[256];
        WithNullTerminatedUtf8(name, nStack, out var nHeap, out _);
        WithNullTerminatedUtf8(value, vStack, out var vHeap, out _);
        fixed (byte* pn = nHeap is null ? nStack : nHeap)
        fixed (byte* pv = vHeap is null ? vStack : vHeap)
            return _mpvSetOptionString(ctx, pn, pv);
    }

    public static int SetProperty(IntPtr ctx, string name, string value)
    {
        Span<byte> nStack = stackalloc byte[128];
        Span<byte> vStack = stackalloc byte[256];
        WithNullTerminatedUtf8(name, nStack, out var nHeap, out _);
        WithNullTerminatedUtf8(value, vStack, out var vHeap, out _);
        fixed (byte* pn = nHeap is null ? nStack : nHeap)
        fixed (byte* pv = vHeap is null ? vStack : vHeap)
            return _mpvSetPropertyString(ctx, pn, pv);
    }

    public static string? GetProperty(IntPtr ctx, string name)
    {
        Span<byte> nStack = stackalloc byte[128];
        WithNullTerminatedUtf8(name, nStack, out var nHeap, out _);
        fixed (byte* pn = nHeap is null ? nStack : nHeap)
        {
            var ptr = _mpvGetPropertyString(ctx, pn);
            if (ptr == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUTF8(ptr); }
            finally { _mpvFree(ptr); }
        }
    }

    public static double GetPropertyDouble(IntPtr ctx, string name, double fallback = 0)
    {
        if (_mpvGetProperty != null)
        {
            Span<byte> nStack = stackalloc byte[64];
            WithNullTerminatedUtf8(name, nStack, out var nHeap, out _);
            double val = fallback;
            fixed (byte* pn = nHeap is null ? nStack : nHeap)
            {
                if (_mpvGetProperty(ctx, pn, MpvFormatDouble, &val) >= 0)
                    return double.IsNaN(val) || double.IsInfinity(val) ? fallback : val;
            }
            return fallback;
        }
        return double.TryParse(GetProperty(ctx, name), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;
    }

    public static bool GetPropertyFlag(IntPtr ctx, string name, bool fallback = false)
    {
        if (_mpvGetProperty != null)
        {
            Span<byte> nStack = stackalloc byte[64];
            WithNullTerminatedUtf8(name, nStack, out var nHeap, out _);
            int val = fallback ? 1 : 0;
            fixed (byte* pn = nHeap is null ? nStack : nHeap)
            {
                if (_mpvGetProperty(ctx, pn, MpvFormatFlag, &val) >= 0)
                    return val != 0;
            }
            return fallback;
        }
        return GetProperty(ctx, name) == "yes";
    }

    public static int Command(IntPtr ctx, params string[] args)
    {
        var utf8 = args.Select(a => Encoding.UTF8.GetBytes(a + "\0")).ToArray();
        var ptrs = stackalloc byte*[utf8.Length + 1];
        var handles = new GCHandle[utf8.Length];
        try
        {
            for (var i = 0; i < utf8.Length; i++)
            {
                handles[i] = GCHandle.Alloc(utf8[i], GCHandleType.Pinned);
                ptrs[i] = (byte*)handles[i].AddrOfPinnedObject();
            }
            ptrs[utf8.Length] = null;
            return _mpvCommand(ctx, ptrs);
        }
        finally
        {
            foreach (var h in handles) if (h.IsAllocated) h.Free();
        }
    }
}

public sealed unsafe class MpvEngine : IDisposable
{
    private IntPtr _ctx = IntPtr.Zero;
    private IntPtr _renderCtx = IntPtr.Zero;
    private readonly ReaderWriterLockSlim _rwLock = new(LockRecursionPolicy.NoRecursion);
    private readonly object _renderLock = new();

    private MpvNative.GetProcAddressCallback? _procDelegate;
    private MpvNative.RenderUpdateCallback? _updateDelegate;

    public bool IsInitialized => _ctx != IntPtr.Zero;

    public bool Initialize(IntPtr windowHandle, bool hardwareDecoding = true)
    {
        return InitializeCore(windowHandle, useOpenGl: false, hardwareDecoding);
    }

    public bool InitializeOpenGl(bool hardwareDecoding = true)
    {
        return InitializeCore(IntPtr.Zero, useOpenGl: true, hardwareDecoding);
    }

    private bool InitializeCore(IntPtr windowHandle, bool useOpenGl, bool hardwareDecoding)
    {
        _rwLock.EnterWriteLock();
        try
        {
            if (_ctx != IntPtr.Zero) return true;
            if (!MpvNative.EnsureLoaded()) return false;

            try
            {
                _ctx = MpvNative.Create();
                if (_ctx == IntPtr.Zero) return false;

                if (useOpenGl)
                {
                    MpvNative.SetOption(_ctx, "vo", "libmpv");
                }
                else
                {
                    MpvNative.SetOption(_ctx, "wid", windowHandle.ToInt64().ToString(CultureInfo.InvariantCulture));
                    MpvNative.SetOption(_ctx, "vo", "gpu");
                }

                MpvNative.SetOption(_ctx, "hwdec", hardwareDecoding ? "auto-safe" : "no");
                MpvNative.SetOption(_ctx, "framedrop", "vo");
                MpvNative.SetOption(_ctx, "hr-seek", "yes");
                MpvNative.SetOption(_ctx, "keep-open", "yes");
                MpvNative.SetOption(_ctx, "idle", "yes");
                MpvNative.SetOption(_ctx, "osc", "no");
                MpvNative.SetOption(_ctx, "osd-level", "0");
                MpvNative.SetOption(_ctx, "ytdl", "no");
                MpvNative.SetOption(_ctx, "input-default-bindings", "no");
                MpvNative.SetOption(_ctx, "input-vo-keyboard", "no");
                MpvNative.SetOption(_ctx, "input-cursor", "no");
                MpvNative.SetOption(_ctx, "cursor-autohide", "no");
                MpvNative.SetOption(_ctx, "sub-auto", "fuzzy");
                MpvNative.SetOption(_ctx, "cache", "yes");
                MpvNative.SetOption(_ctx, "cache-secs", "60");
                MpvNative.SetOption(_ctx, "cache-pause-initial", "yes");
                MpvNative.SetOption(_ctx, "cache-pause-wait", "1");
                MpvNative.SetOption(_ctx, "demuxer-max-bytes", "256M");
                MpvNative.SetOption(_ctx, "demuxer-max-back-bytes", "64M");
                MpvNative.SetOption(_ctx, "demuxer-readahead-secs", "45");
                MpvNative.SetOption(_ctx, "network-timeout", "20");
                MpvNative.SetOption(_ctx, "stream-lavf-o", "reconnect=1,reconnect_streamed=1,reconnect_delay_max=5");

                if (MpvNative.Initialize(_ctx) < 0)
                {
                    MpvNative.TerminateDestroy(_ctx);
                    _ctx = IntPtr.Zero;
                    return false;
                }
                return true;
            }
            catch
            {
                if (_ctx != IntPtr.Zero)
                {
                    try { MpvNative.TerminateDestroy(_ctx); } catch { }
                    _ctx = IntPtr.Zero;
                }
                return false;
            }
        }
        finally
        {
            _rwLock.ExitWriteLock();
        }
    }

    public bool CreateRenderContext(Func<string, IntPtr> getProcAddress, Action onFrameAvailable)
    {
        lock (_renderLock)
        {
            var ctx = _ctx;
            if (ctx == IntPtr.Zero) return false;
            if (_renderCtx != IntPtr.Zero) return true;

            try
            {
                _procDelegate = (_, namePtr) =>
                {
                    var name = Marshal.PtrToStringUTF8((IntPtr)namePtr);
                    return string.IsNullOrEmpty(name) ? IntPtr.Zero : getProcAddress(name);
                };
                _updateDelegate = _ => onFrameAvailable();

                var apiBytes = Encoding.UTF8.GetBytes("opengl\0");
                var initParams = new MpvNative.MpvOpenGlInitParams
                {
                    GetProcAddress = Marshal.GetFunctionPointerForDelegate(_procDelegate),
                    GetProcAddressCtx = IntPtr.Zero
                };

                fixed (byte* pApi = apiBytes)
                {
                    var prms = stackalloc MpvNative.MpvRenderParam[3];
                    prms[0] = new MpvNative.MpvRenderParam { Type = MpvNative.MpvRenderParamApiType, Data = (IntPtr)pApi };
                    prms[1] = new MpvNative.MpvRenderParam { Type = MpvNative.MpvRenderParamOpenglInitParams, Data = (IntPtr)(&initParams) };
                    prms[2] = new MpvNative.MpvRenderParam { Type = MpvNative.MpvRenderParamInvalid, Data = IntPtr.Zero };

                    var err = MpvNative.RenderContextCreate(out _renderCtx, ctx, prms);
                    if (err < 0 || _renderCtx == IntPtr.Zero)
                    {
                        _renderCtx = IntPtr.Zero;
                        return false;
                    }
                }

                MpvNative.RenderContextSetUpdateCallback(
                    _renderCtx,
                    Marshal.GetFunctionPointerForDelegate(_updateDelegate),
                    IntPtr.Zero);
                return true;
            }
            catch
            {
                _renderCtx = IntPtr.Zero;
                return false;
            }
        }
    }

    public void RenderToFbo(int fbo, int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        lock (_renderLock)
        {
            var rctx = _renderCtx;
            if (rctx == IntPtr.Zero) return;
            try
            {
                MpvNative.RenderContextUpdate(rctx);
                var fboParam = new MpvNative.MpvOpenGlFbo { Fbo = fbo, W = width, H = height, InternalFormat = 0 };
                int flipY = 1;
                var prms = stackalloc MpvNative.MpvRenderParam[3];
                prms[0] = new MpvNative.MpvRenderParam { Type = MpvNative.MpvRenderParamOpenglFbo, Data = (IntPtr)(&fboParam) };
                prms[1] = new MpvNative.MpvRenderParam { Type = MpvNative.MpvRenderParamFlipY, Data = (IntPtr)(&flipY) };
                prms[2] = new MpvNative.MpvRenderParam { Type = MpvNative.MpvRenderParamInvalid, Data = IntPtr.Zero };
                MpvNative.RenderContextRender(rctx, prms);
            }
            catch { /* ignore transient teardown */ }
        }
    }

    public void DestroyRenderContext()
    {
        lock (_renderLock)
        {
            if (_renderCtx != IntPtr.Zero)
            {
                try { MpvNative.RenderContextSetUpdateCallback(_renderCtx, IntPtr.Zero, IntPtr.Zero); } catch { }
                try { MpvNative.RenderContextFree(_renderCtx); } catch { }
                _renderCtx = IntPtr.Zero;
            }
            _procDelegate = null;
            _updateDelegate = null;
        }
    }

    public void LoadFile(string url)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.Command(_ctx, "loadfile", url, "replace");
            MpvNative.SetProperty(_ctx, "pause", "no");
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetPaused(bool paused)
    {
        _rwLock.EnterReadLock();
        try { if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "pause", paused ? "yes" : "no"); }
        finally { _rwLock.ExitReadLock(); }
    }

    public void TogglePause()
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            var cur = MpvNative.GetPropertyFlag(_ctx, "pause");
            MpvNative.SetProperty(_ctx, "pause", cur ? "no" : "yes");
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SeekRelative(double seconds)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.Command(_ctx, "seek", seconds.ToString("0.###", CultureInfo.InvariantCulture), "relative");
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SeekAbsolute(double seconds)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.Command(_ctx, "seek", Math.Max(0, seconds).ToString("0.###", CultureInfo.InvariantCulture), "absolute");
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetSpeed(double speed)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "speed", speed.ToString("0.00", CultureInfo.InvariantCulture));
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetVolume(int vol0To100)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "volume", Math.Clamp(vol0To100, 0, 100).ToString(CultureInfo.InvariantCulture));
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetMute(bool muted)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "mute", muted ? "yes" : "no");
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetAudioBoostDb(float boostDb) => SetAudioFilters(boostDb, false);

    public void SetAudioFilters(float boostDb, bool nightMode)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            var filters = new List<string>();
            if (nightMode)
                filters.Add("dynaudnorm=f=150:g=15:p=0.90:m=6.0");
            if (boostDb > 0.1f)
            {
                var dbStr = boostDb.ToString("0.0", CultureInfo.InvariantCulture);
                filters.Add($"volume={dbStr}dB:precision=float");
                filters.Add("alimiter=limit=0.92");
            }

            if (filters.Count == 0)
                MpvNative.SetProperty(_ctx, "af", "");
            else
                MpvNative.SetProperty(_ctx, "af", $"lavfi=[{string.Join(",", filters)}]");
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetPictureValues(int brightness, int contrast, int saturation, int gamma)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.SetProperty(_ctx, "brightness", Math.Clamp(brightness, -50, 50).ToString(CultureInfo.InvariantCulture));
            MpvNative.SetProperty(_ctx, "contrast", Math.Clamp(contrast, -50, 50).ToString(CultureInfo.InvariantCulture));
            MpvNative.SetProperty(_ctx, "saturation", Math.Clamp(saturation, -50, 50).ToString(CultureInfo.InvariantCulture));
            MpvNative.SetProperty(_ctx, "gamma", Math.Clamp(gamma, -50, 50).ToString(CultureInfo.InvariantCulture));
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetAspectMode(int mode)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            switch (mode % 4)
            {
                case 0:
                    MpvNative.SetProperty(_ctx, "panscan", "0.0");
                    MpvNative.SetProperty(_ctx, "keepaspect", "yes");
                    MpvNative.SetProperty(_ctx, "video-aspect-override", "-1");
                    break;
                case 1:
                    MpvNative.SetProperty(_ctx, "keepaspect", "yes");
                    MpvNative.SetProperty(_ctx, "panscan", "1.0");
                    MpvNative.SetProperty(_ctx, "video-aspect-override", "-1");
                    break;
                case 2:
                    MpvNative.SetProperty(_ctx, "panscan", "0.0");
                    MpvNative.SetProperty(_ctx, "keepaspect", "no");
                    break;
                default:
                    MpvNative.SetProperty(_ctx, "panscan", "0.0");
                    MpvNative.SetProperty(_ctx, "keepaspect", "yes");
                    MpvNative.SetProperty(_ctx, "video-aspect-override", "1.7777");
                    break;
            }
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetAudioTrack(int id)
    {
        _rwLock.EnterReadLock();
        try { if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "aid", id.ToString(CultureInfo.InvariantCulture)); }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetSubtitleTrack(int id)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.SetProperty(_ctx, "sid", id <= 0 ? "no" : id.ToString(CultureInfo.InvariantCulture));
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void AddExternalSubtitle(string filePath)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx != IntPtr.Zero) MpvNative.Command(_ctx, "sub-add", filePath, "select");
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetAudioDelay(double seconds)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "audio-delay", seconds.ToString("0.###", CultureInfo.InvariantCulture));
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetSubtitleDelay(double seconds)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "sub-delay", seconds.ToString("0.###", CultureInfo.InvariantCulture));
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void SetSubtitleScale(double scale)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "sub-scale", Math.Clamp(scale, 0.5, 2.5).ToString("0.00", CultureInfo.InvariantCulture));
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public bool TakeScreenshot(string outputPath)
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
                return MpvNative.Command(_ctx, "screenshot-to-file", outputPath, "subtitles") >= 0;
            }
            catch
            {
                return false;
            }
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public (double PositionSec, double DurationSec, bool Paused, bool Buffering, bool EofReached) ReadState()
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return (0, 0, true, false, false);
            var pos = MpvNative.GetPropertyDouble(_ctx, "time-pos");
            var dur = MpvNative.GetPropertyDouble(_ctx, "duration");
            var paused = MpvNative.GetPropertyFlag(_ctx, "pause");
            var buffering = MpvNative.GetPropertyFlag(_ctx, "paused-for-cache");
            var eof = MpvNative.GetPropertyFlag(_ctx, "eof-reached");
            return (pos, dur, paused, buffering, eof);
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public IReadOnlyList<MpvTrackInfo> GetTracks()
    {
        _rwLock.EnterReadLock();
        try
        {
            if (_ctx == IntPtr.Zero) return Array.Empty<MpvTrackInfo>();
            var json = MpvNative.GetProperty(_ctx, "track-list");
            if (string.IsNullOrWhiteSpace(json) || JsonNode.Parse(json) is not JsonArray arr)
                return Array.Empty<MpvTrackInfo>();

            var list = new List<MpvTrackInfo>();
            foreach (var t in arr)
            {
                if (t is null) continue;
                var type = t["type"]?.GetValue<string>() ?? "";
                if (type is not ("audio" or "sub")) continue;
                list.Add(new MpvTrackInfo(
                    Id: t["id"]?.GetValue<int>() ?? 0,
                    Type: type,
                    Title: t["title"]?.GetValue<string>() ?? "",
                    Lang: t["lang"]?.GetValue<string>() ?? "",
                    Codec: t["codec"]?.GetValue<string>() ?? "",
                    Selected: t["selected"]?.GetValue<bool>() ?? false));
            }
            return list;
        }
        finally { _rwLock.ExitReadLock(); }
    }

    public void Dispose()
    {
        DestroyRenderContext();
        _rwLock.EnterWriteLock();
        try
        {
            if (_ctx != IntPtr.Zero)
            {
                try { MpvNative.TerminateDestroy(_ctx); } catch { }
                _ctx = IntPtr.Zero;
            }
        }
        finally
        {
            _rwLock.ExitWriteLock();
        }
        _rwLock.Dispose();
    }
}

/// <summary>
/// Cross-platform OpenGL libmpv video surface (works on Linux X11, Wayland, SteamOS, and fallback OpenGL).
/// Allows Avalonia controls to overlay directly above the video frame without separate transparent windows.
/// </summary>
public sealed class MpvOpenGlHost : OpenGlControlBase
{
    private MpvEngine? _engine;
    private bool _hwDecoding = true;
    private bool _renderCtxCreated;
    private int _frameQueued;

    public event Action<bool>? Ready;

    public void BindEngine(MpvEngine engine, bool hardwareDecoding)
    {
        _engine = engine;
        _hwDecoding = hardwareDecoding;
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        base.OnOpenGlInit(gl);
        if (_engine is null)
        {
            Ready?.Invoke(false);
            return;
        }

        if (!_engine.InitializeOpenGl(_hwDecoding))
        {
            Ready?.Invoke(false);
            return;
        }

        _frameQueued = 0;
        _renderCtxCreated = _engine.CreateRenderContext(
            gl.GetProcAddress,
            () =>
            {
                if (Interlocked.Exchange(ref _frameQueued, 1) == 0)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        Volatile.Write(ref _frameQueued, 0);
                        RequestNextFrameRendering();
                    }, DispatcherPriority.Render);
                }
            });
        Ready?.Invoke(_renderCtxCreated);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        Volatile.Write(ref _frameQueued, 0);
        if (!_renderCtxCreated || _engine is null) return;
        var scaling = VisualRoot?.RenderScaling ?? 1.0;
        var w = Math.Max(1, (int)(Bounds.Width * scaling));
        var h = Math.Max(1, (int)(Bounds.Height * scaling));
        _engine.RenderToFbo(fb, w, h);
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        _renderCtxCreated = false;
        Volatile.Write(ref _frameQueued, 0);
        _engine?.DestroyRenderContext();
        base.OnOpenGlDeinit(gl);
    }
}

public sealed class MpvVideoHost : NativeControlHost
{
    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private WndProcDelegate? _wndProcDelegate;
    private IntPtr _prevWndProc;

    public IntPtr NativeWindowHandle { get; private set; }
    public event Action<IntPtr>? HandleCreated;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (OperatingSystem.IsWindows())
        {
            var hwnd = CreateWin32Child(parent.Handle);
            NativeWindowHandle = hwnd;
            AttachSubclass(hwnd);
            HandleCreated?.Invoke(hwnd);
            return new PlatformHandle(hwnd, "HWND");
        }
        return base.CreateNativeControlCore(parent);
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (OperatingSystem.IsWindows() && control.Handle != IntPtr.Zero)
        {
            if (_prevWndProc != IntPtr.Zero)
            {
                try { SetWindowLongPtrW(control.Handle, -4, _prevWndProc); } catch { }
                _prevWndProc = IntPtr.Zero;
            }
            _wndProcDelegate = null;
            DestroyWindow(control.Handle);
        }
        NativeWindowHandle = IntPtr.Zero;
        base.DestroyNativeControlCore(control);
    }

    private void AttachSubclass(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            _wndProcDelegate = CustomWndProc;
            var ptr = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
            _prevWndProc = SetWindowLongPtrW(hwnd, -4 /* GWLP_WNDPROC */, ptr);
        }
        catch { /* fallback without subclass */ }
    }

    private IntPtr CustomWndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        const uint wmEraseBkgnd = 0x0014;
        const uint wmNcHitTest = 0x0084;

        switch (msg)
        {
            case wmNcHitTest:
                return new IntPtr(-1);

            case wmEraseBkgnd:
                if (GetClientRect(hwnd, out var rect))
                {
                    var blackBrush = GetStockObject(4 /* BLACK_BRUSH */);
                    FillRect(wParam, ref rect, blackBrush);
                    return (IntPtr)1;
                }
                break;
        }

        return _prevWndProc != IntPtr.Zero
            ? CallWindowProcW(_prevWndProc, hwnd, msg, wParam, lParam)
            : DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private static IntPtr CreateWin32Child(IntPtr parent)
    {
        const uint wsChild = 0x40000000;
        const uint wsVisible = 0x10000000;
        const uint wsDisabled = 0x08000000;
        const uint wsClipSiblings = 0x04000000;
        return CreateWindowExW(
            0,
            "Static",
            "",
            wsChild | wsVisible | wsDisabled | wsClipSiblings,
            0, 0, 640, 360,
            parent,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CallWindowProcW(IntPtr lpPrevWndFunc, IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);

    [DllImport("gdi32.dll")]
    private static extern IntPtr GetStockObject(int fnObject);
}
