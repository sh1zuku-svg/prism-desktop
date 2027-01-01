using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
#if WINDOWS
using Microsoft.Web.WebView2.Core;
#endif
using Prism.Core.Data;
using Prism.Core.Models;
using Prism.Core.Services;

namespace Prism.Desktop.Integrations;

public sealed class PluginBridgeDesktop : IDisposable
{
    public static bool IsSupported => OperatingSystem.IsWindows();

    private readonly HttpClient _http;
    private readonly string _storagePath;
    private readonly Dictionary<string, string> _pluginStorage;
    private readonly object _storageLock = new();

#if WINDOWS
    private CoreWebView2Environment? _env;
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _webView;
    private bool _shimReady;
    private MediaItem? _lastCard;
#endif
    private List<string> _loadedUrls = new();

    public IReadOnlyDictionary<string, IReadOnlyList<PluginActionItem>> CardActionsByKey { get; private set; }
        = new Dictionary<string, IReadOnlyList<PluginActionItem>>();
    public PluginUiModal? ActiveModal { get; private set; }
    public IReadOnlyList<PluginSettingComponent> PluginSettings { get; private set; }
        = Array.Empty<PluginSettingComponent>();
    public IReadOnlyList<ContentRow> PluginHomeRows { get; private set; }
        = Array.Empty<ContentRow>();
    public List<string> Logs { get; } = new();

    public Func<PluginPlayRequest, bool>? InterceptNextPlayForDownload { get; set; }

    public event Action? StateChanged;
    public event Action<PluginPlayRequest>? PlayRequested;
    public event Action<string>? NotificationRequested;

    public PluginBridgeDesktop(HttpClient http)
    {
        _http = http;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PrismDesktop");
        Directory.CreateDirectory(dir);
        _storagePath = Path.Combine(dir, "plugin_storage.json");
        _pluginStorage = LoadStorage();
    }

    public async Task SyncPluginsAsync(IntPtr parentHwnd, IReadOnlyList<string> enabledUrls)
    {
#if !WINDOWS
        _loadedUrls.Clear();
        CardActionsByKey = new Dictionary<string, IReadOnlyList<PluginActionItem>>();
        PluginSettings = Array.Empty<PluginSettingComponent>();
        PluginHomeRows = Array.Empty<ContentRow>();
        ActiveModal = null;
        AppendLog(Prism.Core.I18n.L10n.T("JS-плагины (WebView2) отключены в Linux-версии.", "JS-плагіни (WebView2) вимкнені у Linux-версії.", "JS plugins (WebView2) are disabled on Linux."));
        await Task.CompletedTask;
        return;
#else
        var distinct = enabledUrls.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct().ToList();
        if (distinct.SequenceEqual(_loadedUrls) && _webView is not null) return;
        _loadedUrls = distinct;

        if (distinct.Count == 0)
        {
            CardActionsByKey = new Dictionary<string, IReadOnlyList<PluginActionItem>>();
            PluginSettings = Array.Empty<PluginSettingComponent>();
            PluginHomeRows = Array.Empty<ContentRow>();
            ActiveModal = null;
            StateChanged?.Invoke();
            return;
        }

        var scripts = new List<(string Url, string Code)>();
        foreach (var url in distinct)
        {
            try
            {
                var code = await _http.GetStringAsync(url);
                if (!string.IsNullOrWhiteSpace(code)) scripts.Add((url, code));
            }
            catch (Exception ex)
            {
                AppendLog($"Fetch failed {url}: {ex.Message}");
            }
        }

        if (!OperatingSystem.IsWindows() || parentHwnd == IntPtr.Zero) return;

        await EnsureWebViewAsync(parentHwnd, scripts);
#endif
    }

#if WINDOWS
    private async Task EnsureWebViewAsync(IntPtr parentHwnd, List<(string Url, string Code)> scripts)
    {
        try
        {
            var userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PrismDesktop", "webview2");
            Directory.CreateDirectory(userData);
            _env ??= await CoreWebView2Environment.CreateAsync(null, userData);

            if (_controller is null)
            {
                _controller = await _env.CreateCoreWebView2ControllerAsync(parentHwnd);
                _controller.IsVisible = false;
                _controller.Bounds = new System.Drawing.Rectangle(0, 0, 1, 1);
                _webView = _controller.CoreWebView2;
                _webView.WebMessageReceived += OnWebMessageReceived;
            }

            _shimReady = false;
            var html = BuildRuntimeHtml(scripts);
            _webView!.NavigationCompleted += OnNavCompleted;
            _webView.NavigateToString(html);
        }
        catch (Exception ex)
        {
            AppendLog($"WebView2 init error: {ex.Message}");
        }
    }

    private async void OnNavCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (_webView is null) return;
        _webView.NavigationCompleted -= OnNavCompleted;
        _shimReady = true;
        try
        {
            await _webView.ExecuteScriptAsync("window.__prismFinishBoot && window.__prismFinishBoot();");
            if (_lastCard is not null) DispatchCardOpened(_lastCard);
        }
        catch (Exception ex)
        {
            AppendLog($"WebView2 boot error: {ex.Message}");
        }
    }

    public async void DispatchCardOpened(MediaItem item)
    {
        _lastCard = item;
        if (_webView is null || !_shimReady) return;
        var cardJson = new JsonObject
        {
            ["id"] = item.Id,
            ["method"] = item.MediaType.ApiValue(),
            ["type"] = item.MediaType.ApiValue(),
            ["title"] = item.Title,
            ["name"] = item.Title,
            ["original_title"] = item.OriginalTitle,
            ["original_name"] = item.OriginalTitle,
            ["release_date"] = item.ReleaseDate,
            ["first_air_date"] = item.ReleaseDate,
            ["vote_average"] = item.VoteAverage,
            ["overview"] = item.Overview,
            ["poster_path"] = item.PosterPath ?? "",
            ["backdrop_path"] = item.BackdropPath ?? "",
            ["imdb_id"] = item.ImdbId ?? ""
        }.ToJsonString();

        try { await _webView.ExecuteScriptAsync($"window.__prismDispatchFull && window.__prismDispatchFull({cardJson});"); }
        catch { /* ignore */ }
    }

    public async void TriggerAction(string actionId)
    {
        if (_webView is null || !_shimReady) return;
        var q = JsonSerializer.Serialize(actionId);
        try { await _webView.ExecuteScriptAsync($"window.__prismTriggerAction && window.__prismTriggerAction({q});"); }
        catch { /* ignore */ }
    }

    public async void SelectModalItem(string modalId, int index)
    {
        if (_webView is null || !_shimReady) return;
        var q = JsonSerializer.Serialize(modalId);
        ActiveModal = null;
        StateChanged?.Invoke();
        try { await _webView.ExecuteScriptAsync($"window.__prismSelectModalItem && window.__prismSelectModalItem({q}, {index});"); }
        catch { /* ignore */ }
    }

    public async void DismissModal(string modalId)
    {
        ActiveModal = null;
        StateChanged?.Invoke();
        if (_webView is null || !_shimReady) return;
        var q = JsonSerializer.Serialize(modalId);
        try { await _webView.ExecuteScriptAsync($"window.__prismModalBack && window.__prismModalBack({q});"); }
        catch { /* ignore */ }
    }

    public async void UpdateSettingValue(string paramName, string newValue)
    {
        SetStorageValue(paramName, newValue);
        if (_webView is null || !_shimReady) return;
        var p = JsonSerializer.Serialize(paramName);
        var v = JsonSerializer.Serialize(newValue);
        try { await _webView.ExecuteScriptAsync($"window.__prismUpdateSetting && window.__prismUpdateSetting({p}, {v});"); }
        catch { /* ignore */ }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var msg = JsonNode.Parse(e.WebMessageAsJson);
            var type = msg?.Str("type") ?? "";
            switch (type)
            {
                case "http":
                {
                    var reqId = msg?.Str("reqId") ?? "";
                    var url = msg?.Str("url") ?? "";
                    var method = msg?.Str("method") ?? "GET";
                    var body = msg?.Str("body");
                    var result = await ExecuteCorsFreeHttpAsync(url, method, body);
                    var reply = JsonSerializer.Serialize(new { reqId, result.Status, result.Ok, result.Body });
                    if (_webView is not null)
                        await _webView.ExecuteScriptAsync($"window.__prismHttpResolve && window.__prismHttpResolve({reply});");
                    break;
                }
                case "storage_set":
                    SetStorageValue(msg?.Str("key") ?? "", msg?.Str("val") ?? "");
                    break;
                case "actions":
                {
                    var key = msg?.Str("cardKey") ?? "";
                    var list = ParseActions(key, msg?.Arr("items"));
                    var dict = new Dictionary<string, IReadOnlyList<PluginActionItem>>(CardActionsByKey) { [key] = list };
                    CardActionsByKey = dict;
                    StateChanged?.Invoke();
                    break;
                }
                case "modal":
                    ActiveModal = new PluginUiModal(
                        msg?.Str("modalId") ?? "",
                        msg?.Str("title") ?? "",
                        ParseModalOptions(msg?.Arr("options")),
                        msg?.Str("message") ?? "");
                    StateChanged?.Invoke();
                    break;
                case "play":
                {
                    var req = new PluginPlayRequest(
                        msg?.Str("title") ?? "",
                        msg?.Str("url") ?? "",
                        ParsePlaylist(msg?.Arr("playlist")));
                    if (InterceptNextPlayForDownload is { } hook && hook(req))
                    {
                        InterceptNextPlayForDownload = null;
                    }
                    else
                    {
                        PlayRequested?.Invoke(req);
                    }
                    break;
                }
                case "notify":
                    var nMsg = msg?.Str("msg") ?? "";
                    if (!string.IsNullOrWhiteSpace(nMsg)) NotificationRequested?.Invoke(nMsg);
                    break;
                case "log":
                    AppendLog(msg?.Str("msg") ?? "");
                    break;
                case "settings":
                    PluginSettings = ParseSettings(msg?.Arr("components"));
                    StateChanged?.Invoke();
                    break;
                case "rows":
                    PluginHomeRows = ParseContentRows(msg?.Arr("rows"));
                    StateChanged?.Invoke();
                    break;
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Bridge message error: {ex.Message}");
        }
    }

    private async Task<(int Status, bool Ok, string Body)> ExecuteCorsFreeHttpAsync(string url, string method, string? body)
    {
        try
        {
            var m = method.Equals("POST", StringComparison.OrdinalIgnoreCase) ? HttpMethod.Post : HttpMethod.Get;
            using var req = new HttpRequestMessage(m, url);
            req.Headers.UserAgent.ParseAdd(TorrentParserClient.BrowserUserAgent);
            if (m == HttpMethod.Post && body is not null)
                req.Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded");
            using var resp = await _http.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            return ((int)resp.StatusCode, resp.IsSuccessStatusCode, text);
        }
        catch (Exception ex)
        {
            AppendLog($"HTTP proxy error ({url}): {ex.Message}");
            return (0, false, "");
        }
    }

    private static List<PluginActionItem> ParseActions(string key, JsonArray? arr)
    {
        if (arr is null) return new List<PluginActionItem>();
        var list = new List<PluginActionItem>();
        var seen = new HashSet<string>();
        foreach (var el in arr)
        {
            var title = (el?.Str("title") ?? "").Trim();
            if (string.IsNullOrWhiteSpace(title) || !seen.Add(title)) continue;
            list.Add(new PluginActionItem(el?.Str("id") ?? "", title, el?.Str("subtitle") ?? "", key));
        }
        return list;
    }

    private static List<PluginModalOption> ParseModalOptions(JsonArray? arr) =>
        arr?.Select(o => new PluginModalOption(
            o?.Int("index") ?? 0,
            o?.Str("title") ?? "",
            o?.Str("subtitle") ?? "",
            o?.Bool("selected") ?? false,
            o?.Bool("separator") ?? false)).ToList() ?? new List<PluginModalOption>();

    private static List<PlaybackEpisodeItem> ParsePlaylist(JsonArray? arr) =>
        arr?.Select(p => new PlaybackEpisodeItem(
            p?.Str("title") ?? Prism.Core.I18n.L10n.T("Видео", "Відео", "Video"),
            p?.Str("url") ?? "",
            p?.Int("season") ?? 0,
            p?.Int("episode") ?? 0))
        .Where(x => !string.IsNullOrWhiteSpace(x.StreamUrl))
        .ToList() ?? new List<PlaybackEpisodeItem>();

    private List<PluginSettingComponent> ParseSettings(JsonArray? arr)
    {
        if (arr is null) return new List<PluginSettingComponent>();
        return arr.Select(c =>
        {
            var pList = c?.Arr("params")?.Select(p =>
            {
                var pName = p?.Str("name") ?? "";
                var val = GetStorageValue(pName, p?.Str("defaultVal") ?? "");
                var vals = new Dictionary<string, string>();
                if (p?.Obj("values") is { } vObj)
                {
                    foreach (var kv in vObj) vals[kv.Key] = kv.Value?.ToString() ?? "";
                }
                return new PluginSettingParam(pName, p?.Str("title") ?? pName, p?.Str("description") ?? "", p?.Str("type") ?? "toggle", val, vals);
            }).ToList() ?? new List<PluginSettingParam>();
            return new PluginSettingComponent(c?.Str("id") ?? "", c?.Str("name") ?? "", pList);
        }).ToList();
    }

    private static List<ContentRow> ParseContentRows(JsonArray? arr)
    {
        if (arr is null) return new List<ContentRow>();
        var list = new List<ContentRow>();
        foreach (var r in arr)
        {
            var id = r?.Str("id") ?? "";
            var title = r?.Str("title") ?? "";
            var items = r?.Arr("items")?.Select(it =>
            {
                var cid = it?.Int("id") ?? 0;
                var mTitle = it?.Str("title") ?? "";
                if (cid <= 0 || string.IsNullOrWhiteSpace(mTitle)) return null;
                return new MediaItem
                {
                    Id = cid,
                    Title = mTitle,
                    OriginalTitle = it?.Str("original_title") ?? mTitle,
                    Overview = it?.Str("overview") ?? "",
                    PosterPath = it?.Str("poster_path"),
                    BackdropPath = it?.Str("backdrop_path"),
                    ReleaseDate = it?.Str("release_date") ?? "",
                    VoteAverage = it?.Double("vote_average") ?? 0.0,
                    MediaType = MediaTypeExtensions.FromApiValue(it?.Str("type")),
                    Source = "plugin"
                };
            }).Where(x => x is not null).Cast<MediaItem>().ToList() ?? new List<MediaItem>();

            if (items.Count > 0)
                list.Add(new ContentRow($"plugin_{id}", title, items, false, false, "plugin"));
        }
        return list;
    }

    private string BuildRuntimeHtml(List<(string Url, string Code)> scripts)
    {
        Dictionary<string, string> storageCopy;
        lock (_storageLock) storageCopy = new Dictionary<string, string>(_pluginStorage);
        var seedJson = JsonSerializer.Serialize(storageCopy);

        var sb = new StringBuilder();
        sb.Append("""
        <!DOCTYPE html><html><head><meta charset="utf-8"></head><body>
        <div id="prism-full-root"><div class="full-start__buttons"></div></div>
        <script>
        (function(){
          var _store = 
        """).Append(seedJson).Append("""
        ;
          var _pendingHttp = {};
          var _seq = 1;
          function post(obj) { window.chrome.webview.postMessage(obj); }
          window.__prismHttpResolve = function(res) {
            var cb = _pendingHttp[res.reqId];
            if (cb) { delete _pendingHttp[res.reqId]; cb(res); }
          };
          function nativeHttp(url, method, body) {
            return new Promise(function(resolve) {
              var id = 'h_' + (_seq++);
              _pendingHttp[id] = resolve;
              post({ type: 'http', reqId: id, url: String(url), method: method || 'GET', body: body ? String(body) : null });
            });
          }
          function noop(){}
          function makeSafeProxy(target) {
            return new Proxy(target || {}, {
              get: function(t, p) { return (p in t) ? t[p] : noop; }
            });
          }
          function wrapEl(el) {
            var list = !el ? [] : (Array.isArray(el) ? el : (el instanceof NodeList ? Array.from(el) : [el]));
            return {
              length: list.length, 0: list[0],
              find: function(sel){ return wrapEl(list[0] ? list[0].querySelectorAll(sel) : []); },
              append: function(c){ var n = c && c[0] ? c[0] : (typeof c === 'string' ? document.createRange().createContextualFragment(c) : c); if(list[0] && n) list[0].appendChild(n); return this; },
              on: function(ev, fn){ list.forEach(function(node){ node.addEventListener(ev, fn); }); return this; },
              text: function(v){ if(v===undefined) return list[0] ? list[0].textContent : ''; list.forEach(function(n){ n.textContent=v; }); return this; },
              attr: function(k,v){ if(!list[0]) return ''; if(v===undefined) return list[0].getAttribute(k); list[0].setAttribute(k,v); return this; },
              addClass: function(c){ list.forEach(function(n){ n.classList.add(c); }); return this; },
              removeClass: function(c){ list.forEach(function(n){ n.classList.remove(c); }); return this; },
              remove: function(){ list.forEach(function(n){ n.remove(); }); return this; }
            };
          }
          window.$ = function(s){
            if (typeof s === 'string') {
              if (s.trim().startsWith('<')) {
                var d = document.createElement('div'); d.innerHTML = s.trim(); return wrapEl(d.firstElementChild || d);
              }
              return wrapEl(document.querySelectorAll(s));
            }
            return wrapEl(s);
          };
          window.$.ajax = function(o) {
            nativeHttp(o.url, o.type || 'GET', typeof o.data === 'string' ? o.data : null).then(function(r){
              if (r.ok) {
                var out = r.body;
                if (o.dataType === 'json') { try { out = JSON.parse(r.body); } catch(e){} }
                if (o.success) o.success(out);
              } else if (o.error) o.error(r);
            });
          };
          window.fetch = function(u, init) {
            return nativeHttp(u, (init && init.method) || 'GET', init && init.body).then(function(r){
              return { ok: r.ok, status: r.status, text: function(){ return Promise.resolve(r.body); }, json: function(){ return Promise.resolve(JSON.parse(r.body)); } };
            });
          };
          var _listeners = {}, _modals = {}, _comps = {}, _compOrder = [], _onChanges = {}, _rows = [], _actions = {}, _currentKey = '';
          window.Lampa = makeSafeProxy({
            Platform: makeSafeProxy({ is: function(p){ return p === 'windows' || p === 'desktop'; }, tv: function(){return false;}, desktop: function(){return true;} }),
            Manifest: { app_version: '1.0.0', app_digital: 300, cub_domain: 'cub.best' },
            Noty: { show: function(m){ post({ type: 'notify', msg: String(m) }); } },
            Storage: makeSafeProxy({
              get: function(k, f){ return (k in _store) ? JSON.parse(_store[k]) : f; },
              value: function(k, f){ return (k in _store) ? JSON.parse(_store[k]) : f; },
              set: function(k, v){ var raw = JSON.stringify(v); _store[k] = raw; post({ type: 'storage_set', key: String(k), val: raw }); }
            }),
            Reguest: function() {
              return makeSafeProxy({
                silent: function(u, ok, err, p, h){ nativeHttp(u, p ? 'POST' : 'GET', p ? JSON.stringify(p) : null).then(function(r){ if(r.ok && ok){ try{ ok(JSON.parse(r.body)); }catch(e){ ok(r.body); } } else if(err) err(r); }); },
                native: function(u, ok, err){ nativeHttp(u, 'GET', null).then(function(r){ if(r.ok && ok){ try{ ok(JSON.parse(r.body)); }catch(e){ ok(r.body); } } else if(err) err(r); }); }
              });
            },
            Listener: {
              follow: function(n, fn){ (_listeners[n] = _listeners[n] || []).push(fn); },
              send: function(n, data){ (_listeners[n] || []).forEach(function(fn){ try{ fn(data); }catch(e){ post({ type:'log', msg:'Listener('+n+'): '+e.message }); } }); }
            },
            Select: {
              show: function(cfg) {
                var mid = 'm_' + (_seq++);
                _modals[mid] = cfg;
                var opts = (cfg.items || []).map(function(it, idx){ return { index: idx, title: String(it.title||it.name||''), subtitle: String(it.subtitle||it.ghost||''), selected: !!it.selected, separator: !!it.separator }; });
                post({ type: 'modal', modalId: mid, title: String(cfg.title||''), options: opts });
              }
            },
            Modal: {
              open: function(cfg) {
                var mid = 'm_' + (_seq++);
                _modals[mid] = cfg;
                var text = cfg.html && cfg.html[0] ? cfg.html[0].textContent : String(cfg.html||'');
                post({ type: 'modal', modalId: mid, title: String(cfg.title||''), options: [], message: text });
              }
            },
            Player: makeSafeProxy({
              playlist: function(pl){ window.__lastPl = pl; },
              play: function(cfg){
                var pl = (cfg && cfg.playlist) || window.__lastPl || [];
                var mapped = pl.map(function(x){ return { title: String(x.title||''), url: String(x.url||''), season: Number(x.season||0), episode: Number(x.episode||0) }; });
                post({ type: 'play', title: String((cfg && cfg.title)||'Video'), url: String((cfg && cfg.url)||''), playlist: mapped });
              }
            }),
            SettingsApi: makeSafeProxy({
              addComponent: function(c){ if(c && c.component && !_comps[c.component]){ _comps[c.component]={id:c.component,name:c.name||c.component,params:[]}; _compOrder.push(c.component); post({type:'settings', components:_compOrder.map(function(k){return _comps[k];})}); } },
              addParam: function(o){
                if(!o||!o.param||!o.param.name) return;
                var cid = o.component || 'plugins';
                if(!_comps[cid]){ _comps[cid]={id:cid,name:cid,params:[]}; _compOrder.push(cid); }
                _comps[cid].params.push({ name: o.param.name, title: (o.field&&o.field.name)||o.param.name, description:(o.field&&o.field.description)||'', type:o.param.type||'toggle', defaultVal:o.param.default||'', values:o.param.values||{} });
                if(typeof o.onChange==='function') _onChanges[o.param.name]=o.onChange;
                post({type:'settings', components:_compOrder.map(function(k){return _comps[k];})});
              }
            }),
            ContentRows: makeSafeProxy({
              add: function(r){
                if(!r) return;
                var entry = { id: r.name||('r_'+(_seq++)), title: r.title||'', items: [] };
                _rows.push(entry);
                function pushRes(arr){
                  entry.items = (arr||[]).filter(function(x){return x&&x.id;}).map(function(x){ return { id:x.id, title:x.title||x.name||'', poster_path:x.poster_path||'', backdrop_path:x.backdrop_path||'', vote_average:x.vote_average||0, type:x.method||(x.name?'tv':'movie') }; });
                  post({ type:'rows', rows: _rows.filter(function(x){return x.items.length>0;}) });
                }
                if (Array.isArray(r.results)) pushRes(r.results);
                else if (typeof r.create === 'function') r.create(function(res){ pushRes(Array.isArray(res)?res:(res&&res.results)||[]); });
              }
            })
          });
          window.__prismFinishBoot = function(){ window.appready = true; Lampa.Listener.send('app', { type: 'ready' }); };
          window.__prismDispatchFull = function(card) {
            _currentKey = (card.method||'movie') + '_' + card.id;
            var box = document.querySelector('.full-start__buttons');
            if (box) box.innerHTML = '';
            var act = { render: function(){ return wrapEl(document.getElementById('prism-full-root')); }, card: card, movie: card };
            Lampa.Listener.send('full', { type: 'complite', data: { movie: card }, object: { movie: card, card: card, activity: act } });
            setTimeout(function(){
              var btns = Array.from(document.querySelectorAll('.full-start__buttons > *, .full-start-new__buttons > *'));
              var out = btns.map(function(b, i){ var aid = 'act_' + (_seq++); _actions[aid] = b; return { id: aid, title: (b.innerText||b.textContent||'Plugin').trim().slice(0,36) }; });
              post({ type: 'actions', cardKey: _currentKey, items: out });
            }, 150);
          };
          window.__prismTriggerAction = function(id){ var el = _actions[id]; if(el){ el.dispatchEvent(new Event('hover:enter')); el.click(); } };
          window.__prismSelectModalItem = function(mid, idx){ var m = _modals[mid]; if(m && m.items && m.onSelect) m.onSelect(m.items[idx]); };
          window.__prismModalBack = function(mid){ var m = _modals[mid]; if(m && m.onBack) m.onBack(); };
          window.__prismUpdateSetting = function(k, v){ _store[k] = JSON.stringify(v); post({type:'storage_set', key:k, val:JSON.stringify(v)}); if(_onChanges[k]) _onChanges[k](v); };
        })();
        </script>
        """);

        foreach (var (url, code) in scripts)
        {
            var safeCode = code.Replace("</script>", "<\\/script>", StringComparison.OrdinalIgnoreCase);
            sb.Append("<script>try{\n").Append(safeCode).Append("\n}catch(e){window.chrome.webview.postMessage({type:'log',msg:'Plugin ")
              .Append(url).Append(": '+e.message});}</script>\n");
        }
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private string GetStorageValue(string key, string fallback)
    {
        lock (_storageLock)
        {
            if (!_pluginStorage.TryGetValue(key, out var raw)) return fallback;
            try { return JsonSerializer.Deserialize<string>(raw) ?? raw.Trim('"'); }
            catch { return raw.Trim('"'); }
        }
    }

    private void SetStorageValue(string key, string val)
    {
        lock (_storageLock)
        {
            _pluginStorage[key] = val;
            try { File.WriteAllText(_storagePath, JsonSerializer.Serialize(_pluginStorage, JsonHelpers.JsonOptions)); }
            catch { /* ignore */ }
        }
    }

    private Dictionary<string, string> LoadStorage()
    {
        try
        {
            if (File.Exists(_storagePath))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_storagePath)) ?? new();
        }
        catch { /* ignore */ }
        return new Dictionary<string, string>();
    }

    private void AppendLog(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        Logs.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {line}");
        if (Logs.Count > 150) Logs.RemoveAt(Logs.Count - 1);
    }

    public void Dispose()
    {
        try { _controller?.Close(); } catch { }
        _controller = null;
        _webView = null;
    }
#else
    public void DispatchCardOpened(MediaItem item) { }
    public void TriggerAction(string actionId) { }
    public void SelectModalItem(string modalId, int index) { ActiveModal = null; StateChanged?.Invoke(); }
    public void DismissModal(string modalId) { ActiveModal = null; StateChanged?.Invoke(); }
    public void UpdateSettingValue(string paramName, string newValue) => SetStorageValue(paramName, newValue);

    private void SetStorageValue(string key, string val)
    {
        lock (_storageLock)
        {
            _pluginStorage[key] = val;
            try { File.WriteAllText(_storagePath, JsonSerializer.Serialize(_pluginStorage, JsonHelpers.JsonOptions)); }
            catch { /* ignore */ }
        }
    }

    private Dictionary<string, string> LoadStorage()
    {
        try
        {
            if (File.Exists(_storagePath))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_storagePath)) ?? new();
        }
        catch { /* ignore */ }
        return new Dictionary<string, string>();
    }

    private void AppendLog(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        Logs.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {line}");
        if (Logs.Count > 150) Logs.RemoveAt(Logs.Count - 1);
    }

    public void Dispose()
    {
        _ = PlayRequested;
        _ = NotificationRequested;
    }
#endif
}
