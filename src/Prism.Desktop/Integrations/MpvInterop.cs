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
    private static IntPtr _libHandle = IntPtr.Zero;

    public static bool EnsureLoaded()
    {
        if (_libHandle != IntPtr.Zero) return true;
        var path = MpvLibraryLocator.FindMpvDll();
        if (path is not null && NativeLibrary.TryLoad(path, out _libHandle)) return true;

        var fallbacks = OperatingSystem.IsWindows()
            ? new[] { "libmpv-2.dll", "mpv-2.dll" }
            : new[] { "libmpv.so.2", "libmpv.so", "libmpv.so.1" };
        foreach (var fb in fallbacks)
        {
            if (NativeLibrary.TryLoad(fb, out _libHandle)) return true;
        }
        return false;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate IntPtr CreateFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int InitializeFn(IntPtr ctx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void TerminateDestroyFn(IntPtr ctx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int SetOptionStringFn(IntPtr ctx, byte* name, byte* data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int SetPropertyStringFn(IntPtr ctx, byte* name, byte* data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate IntPtr GetPropertyStringFn(IntPtr ctx, byte* name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int CommandFn(IntPtr ctx, byte** args);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void FreeFn(IntPtr data);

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

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate IntPtr GetProcAddressCallback(IntPtr ctx, byte* name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void RenderUpdateCallback(IntPtr ctx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int RenderContextCreateFn(out IntPtr res, IntPtr mpv, MpvRenderParam* paramList);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void RenderContextSetUpdateCallbackFn(IntPtr ctx, IntPtr callback, IntPtr callbackCtx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate ulong RenderContextUpdateFn(IntPtr ctx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int RenderContextRenderFn(IntPtr ctx, MpvRenderParam* paramList);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void RenderContextFreeFn(IntPtr ctx);

    private static T GetExport<T>(string name) where T : Delegate
    {
        EnsureLoaded();
        return Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_libHandle, name));
    }

    public static IntPtr Create() => GetExport<CreateFn>("mpv_create")();
    public static int Initialize(IntPtr ctx) => GetExport<InitializeFn>("mpv_initialize")(ctx);
    public static void TerminateDestroy(IntPtr ctx) => GetExport<TerminateDestroyFn>("mpv_terminate_destroy")(ctx);
    public static void Free(IntPtr ptr) => GetExport<FreeFn>("mpv_free")(ptr);

    public static int RenderContextCreate(out IntPtr res, IntPtr mpv, MpvRenderParam* paramList) =>
        GetExport<RenderContextCreateFn>("mpv_render_context_create")(out res, mpv, paramList);
    public static void RenderContextSetUpdateCallback(IntPtr ctx, IntPtr callback, IntPtr callbackCtx) =>
        GetExport<RenderContextSetUpdateCallbackFn>("mpv_render_context_set_update_callback")(ctx, callback, callbackCtx);
    public static ulong RenderContextUpdate(IntPtr ctx) =>
        GetExport<RenderContextUpdateFn>("mpv_render_context_update")(ctx);
    public static int RenderContextRender(IntPtr ctx, MpvRenderParam* paramList) =>
        GetExport<RenderContextRenderFn>("mpv_render_context_render")(ctx, paramList);
    public static void RenderContextFree(IntPtr ctx) =>
        GetExport<RenderContextFreeFn>("mpv_render_context_free")(ctx);

    public static int SetOption(IntPtr ctx, string name, string value)
    {
        var nBytes = Encoding.UTF8.GetBytes(name + "\0");
        var vBytes = Encoding.UTF8.GetBytes(value + "\0");
        fixed (byte* pn = nBytes)
        fixed (byte* pv = vBytes)
            return GetExport<SetOptionStringFn>("mpv_set_option_string")(ctx, pn, pv);
    }

    public static int SetProperty(IntPtr ctx, string name, string value)
    {
        var nBytes = Encoding.UTF8.GetBytes(name + "\0");
        var vBytes = Encoding.UTF8.GetBytes(value + "\0");
        fixed (byte* pn = nBytes)
        fixed (byte* pv = vBytes)
            return GetExport<SetPropertyStringFn>("mpv_set_property_string")(ctx, pn, pv);
    }

    public static string? GetProperty(IntPtr ctx, string name)
    {
        var nBytes = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* pn = nBytes)
        {
            var ptr = GetExport<GetPropertyStringFn>("mpv_get_property_string")(ctx, pn);
            if (ptr == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUTF8(ptr); }
            finally { Free(ptr); }
        }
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
            return GetExport<CommandFn>("mpv_command")(ctx, ptrs);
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
    private readonly object _lock = new();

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
        lock (_lock)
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
                MpvNative.SetOption(_ctx, "demuxer-max-bytes", "150M");
                MpvNative.SetOption(_ctx, "demuxer-readahead-secs", "25");
                MpvNative.SetOption(_ctx, "network-timeout", "20");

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
    }

    public bool CreateRenderContext(Func<string, IntPtr> getProcAddress, Action onFrameAvailable)
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return false;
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

                    var err = MpvNative.RenderContextCreate(out _renderCtx, _ctx, prms);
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
        var rctx = _renderCtx;
        if (rctx == IntPtr.Zero || width <= 0 || height <= 0) return;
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

    public void DestroyRenderContext()
    {
        lock (_lock)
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
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.Command(_ctx, "loadfile", url, "replace");
            MpvNative.SetProperty(_ctx, "pause", "no");
        }
    }

    public void SetPaused(bool paused)
    {
        lock (_lock) { if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "pause", paused ? "yes" : "no"); }
    }

    public void TogglePause()
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return;
            var cur = MpvNative.GetProperty(_ctx, "pause") == "yes";
            MpvNative.SetProperty(_ctx, "pause", cur ? "no" : "yes");
        }
    }

    public void SeekRelative(double seconds)
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.Command(_ctx, "seek", seconds.ToString("0.###", CultureInfo.InvariantCulture), "relative");
        }
    }

    public void SeekAbsolute(double seconds)
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.Command(_ctx, "seek", Math.Max(0, seconds).ToString("0.###", CultureInfo.InvariantCulture), "absolute");
        }
    }

    public void SetSpeed(double speed)
    {
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "speed", speed.ToString("0.00", CultureInfo.InvariantCulture));
        }
    }

    public void SetVolume(int vol0To100)
    {
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "volume", Math.Clamp(vol0To100, 0, 100).ToString(CultureInfo.InvariantCulture));
        }
    }

    public void SetMute(bool muted)
    {
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "mute", muted ? "yes" : "no");
        }
    }

    public void SetAudioBoostDb(float boostDb)
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return;
            if (boostDb <= 0.1f)
            {
                MpvNative.SetProperty(_ctx, "af", "");
            }
            else
            {
                var dbStr = boostDb.ToString("0.0", CultureInfo.InvariantCulture);
                MpvNative.SetProperty(_ctx, "af", $"lavfi=[volume={dbStr}dB:precision=float,alimiter=limit=0.92]");
            }
        }
    }

    public void SetPictureValues(int brightness, int contrast, int saturation, int gamma)
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.SetProperty(_ctx, "brightness", Math.Clamp(brightness, -50, 50).ToString(CultureInfo.InvariantCulture));
            MpvNative.SetProperty(_ctx, "contrast", Math.Clamp(contrast, -50, 50).ToString(CultureInfo.InvariantCulture));
            MpvNative.SetProperty(_ctx, "saturation", Math.Clamp(saturation, -50, 50).ToString(CultureInfo.InvariantCulture));
            MpvNative.SetProperty(_ctx, "gamma", Math.Clamp(gamma, -50, 50).ToString(CultureInfo.InvariantCulture));
        }
    }

    public void SetAspectMode(int mode)
    {
        lock (_lock)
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
    }

    public void SetAudioTrack(int id)
    {
        lock (_lock) { if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "aid", id.ToString(CultureInfo.InvariantCulture)); }
    }

    public void SetSubtitleTrack(int id)
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return;
            MpvNative.SetProperty(_ctx, "sid", id <= 0 ? "no" : id.ToString(CultureInfo.InvariantCulture));
        }
    }

    public void AddExternalSubtitle(string filePath)
    {
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero) MpvNative.Command(_ctx, "sub-add", filePath, "select");
        }
    }

    public void SetAudioDelay(double seconds)
    {
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "audio-delay", seconds.ToString("0.###", CultureInfo.InvariantCulture));
        }
    }

    public void SetSubtitleDelay(double seconds)
    {
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "sub-delay", seconds.ToString("0.###", CultureInfo.InvariantCulture));
        }
    }

    public void SetSubtitleScale(double scale)
    {
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero) MpvNative.SetProperty(_ctx, "sub-scale", Math.Clamp(scale, 0.5, 2.5).ToString("0.00", CultureInfo.InvariantCulture));
        }
    }

    public bool TakeScreenshot(string outputPath)
    {
        lock (_lock)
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
    }

    public (double PositionSec, double DurationSec, bool Paused, bool Buffering, bool EofReached) ReadState()
    {
        lock (_lock)
        {
            if (_ctx == IntPtr.Zero) return (0, 0, true, false, false);
            double.TryParse(MpvNative.GetProperty(_ctx, "time-pos"), NumberStyles.Any, CultureInfo.InvariantCulture, out var pos);
            double.TryParse(MpvNative.GetProperty(_ctx, "duration"), NumberStyles.Any, CultureInfo.InvariantCulture, out var dur);
            var paused = MpvNative.GetProperty(_ctx, "pause") == "yes";
            var buffering = MpvNative.GetProperty(_ctx, "paused-for-cache") == "yes";
            var eof = MpvNative.GetProperty(_ctx, "eof-reached") == "yes";
            return (pos, dur, paused, buffering, eof);
        }
    }

    public IReadOnlyList<MpvTrackInfo> GetTracks()
    {
        lock (_lock)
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
    }

    public void Dispose()
    {
        DestroyRenderContext();
        lock (_lock)
        {
            if (_ctx != IntPtr.Zero)
            {
                try { MpvNative.TerminateDestroy(_ctx); } catch { }
                _ctx = IntPtr.Zero;
            }
        }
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

        _renderCtxCreated = _engine.CreateRenderContext(
            gl.GetProcAddress,
            () => Dispatcher.UIThread.Post(RequestNextFrameRendering, DispatcherPriority.Render));
        Ready?.Invoke(_renderCtxCreated);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (!_renderCtxCreated || _engine is null) return;
        var scaling = VisualRoot?.RenderScaling ?? 1.0;
        var w = Math.Max(1, (int)(Bounds.Width * scaling));
        var h = Math.Max(1, (int)(Bounds.Height * scaling));
        _engine.RenderToFbo(fb, w, h);
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        _renderCtxCreated = false;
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
