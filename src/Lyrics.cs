using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SoundCloudDesktop
{
    internal sealed class LyricsResult
    {
        public bool Found;
        public string Synced;
        public string Plain;
        public string Source;
    }

    internal interface ILyricsProvider
    {
        string Id { get; }
        string DisplayName { get; }
        LyricsResult Fetch(string artist, string title, double duration);
    }

    internal static class LyricsQueryHelper
    {
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Regex.Replace(s, @"[\(\[][^\)\]]*(official|lyric|audio|video|visuali[sz]er|remaster|free download|out now|prod\.?)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+(ft\.?|feat\.?|featuring)\s+.*$", "", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        public static List<string[]> BuildCandidates(string artist, string title)
        {
            string a = Clean(artist);
            string t = Clean(title);
            var list = new List<string[]>();
            list.Add(new[] { a, t });
            var m = Regex.Match(t, @"^(.+?)\s+[-\u2013\u2014]\s+(.+)$");
            if (m.Success)
            {
                list.Add(new[] { m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim() });
            }
            return list;
        }

        public static string HttpGet(string url, Dictionary<string, string> headers = null)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            using (var wc = new WebClient())
            {
                if ((url ?? "").IndexOf("yandex", StringComparison.OrdinalIgnoreCase) < 0
                    && BypassProxy.IsBypassEnabled
                    && !string.IsNullOrEmpty(BypassProxy.ActiveProxyUrl))
                {
                    wc.Proxy = new WebProxy(BypassProxy.ActiveProxyUrl);
                }
                wc.Encoding = Encoding.UTF8;
                wc.Headers[HttpRequestHeader.UserAgent] = "SoundCloudDesktop/1.0";
                if (headers != null)
                {
                    foreach (var kv in headers)
                    {
                        wc.Headers[kv.Key] = kv.Value;
                    }
                }
                return wc.DownloadString(url);
            }
        }

        public static object[] AsArray(object o)
        {
            var arr = o as object[];
            if (arr != null) return arr;
            var al = o as ArrayList;
            return al != null ? al.ToArray() : null;
        }
    }

    internal sealed class LrclibLyricsProvider : ILyricsProvider
    {
        public string Id { get { return "lrclib"; } }
        public string DisplayName { get { return "LRCLIB"; } }

        private static Dictionary<string, object> TryEndpoint(string url, bool isArray, double duration)
        {
            try
            {
                object o = LyricsQueryHelper.Json.DeserializeObject(LyricsQueryHelper.HttpGet(url));
                if (!isArray) return o as Dictionary<string, object>;
                object[] arr = LyricsQueryHelper.AsArray(o);
                if (arr == null) return null;

                Dictionary<string, object> best = null;
                double bestScore = -1;
                foreach (object it in arr)
                {
                    var d = it as Dictionary<string, object>;
                    if (d == null) continue;
                    double sc = 0;
                    if (d.ContainsKey("syncedLyrics") && d["syncedLyrics"] != null) sc += 100;
                    else if (d.ContainsKey("plainLyrics") && d["plainLyrics"] != null) sc += 50;
                    else continue;

                    if (duration > 0 && d.ContainsKey("duration") && d["duration"] != null)
                    {
                        sc -= Math.Min(60, Math.Abs(Convert.ToDouble(d["duration"]) - duration));
                    }
                    if (sc > bestScore)
                    {
                        bestScore = sc;
                        best = d;
                    }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        public LyricsResult Fetch(string artist, string title, double duration)
        {
            var cands = LyricsQueryHelper.BuildCandidates(artist, title);
            Dictionary<string, object> r = null;

            foreach (var c in cands)
            {
                string url = "https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(c[0]) + "&track_name=" + Uri.EscapeDataString(c[1]);
                if (duration > 0) url += "&duration=" + (int)Math.Round(duration);
                r = TryEndpoint(url, false, duration);
                if (r == null)
                {
                    r = TryEndpoint("https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(c[0]) + "&track_name=" + Uri.EscapeDataString(c[1]), false, duration);
                }
                if (r != null && ((r.ContainsKey("syncedLyrics") && r["syncedLyrics"] != null) || (r.ContainsKey("plainLyrics") && r["plainLyrics"] != null)))
                {
                    break;
                }
                r = null;
            }

            if (r == null)
            {
                foreach (var c in cands)
                {
                    string q = string.IsNullOrEmpty(c[0]) ? c[1] : (c[0] + " " + c[1]);
                    r = TryEndpoint("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q), true, duration);
                    if (r != null) break;
                    r = TryEndpoint("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(c[1]), true, duration);
                    if (r != null) break;
                }
            }

            if (r == null) return null;
            string synced = r.ContainsKey("syncedLyrics") ? r["syncedLyrics"] as string : null;
            string plain = r.ContainsKey("plainLyrics") ? r["plainLyrics"] as string : null;
            if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain)) return null;

            return new LyricsResult
            {
                Found = true,
                Synced = string.IsNullOrWhiteSpace(synced) ? null : synced,
                Plain = string.IsNullOrWhiteSpace(plain) ? null : plain,
                Source = DisplayName
            };
        }
    }

    internal sealed class YandexMusicLyricsProvider : ILyricsProvider
    {
        private const string SignKey = "p93jhgh689SBReK6ghtw62";
        private readonly string _token;

        public YandexMusicLyricsProvider(string token)
        {
            _token = (token ?? "").Trim();
        }

        public string Id { get { return "yandex"; } }
        public string DisplayName { get { return "Yandex Music"; } }

        private Dictionary<string, string> AuthHeaders()
        {
            return new Dictionary<string, string>
            {
                { "Authorization", "OAuth " + _token },
                { "X-Yandex-Music-Client", "YandexMusicAndroid/24023621" }
            };
        }

        private static string ComputeSign(string trackId, long timestamp)
        {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(SignKey)))
            {
                byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(trackId + timestamp.ToString()));
                return Convert.ToBase64String(hash);
            }
        }

        private string SearchBestTrackId(string query, double durationSec)
        {
            try
            {
                string url = "https://api.music.yandex.net/search?text=" + Uri.EscapeDataString(query) + "&type=track&page=0";
                var root = LyricsQueryHelper.Json.DeserializeObject(LyricsQueryHelper.HttpGet(url, AuthHeaders())) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("result")) return null;
                var result = root["result"] as Dictionary<string, object>;
                if (result == null || !result.ContainsKey("tracks")) return null;
                var tracks = result["tracks"] as Dictionary<string, object>;
                if (tracks == null || !tracks.ContainsKey("results")) return null;
                object[] items = LyricsQueryHelper.AsArray(tracks["results"]);
                if (items == null || items.Length == 0) return null;

                string bestId = null;
                double bestScore = -1000;
                foreach (object it in items)
                {
                    var d = it as Dictionary<string, object>;
                    if (d == null || !d.ContainsKey("id") || d["id"] == null) continue;
                    double sc = 0;
                    var li = d.ContainsKey("lyricsInfo") ? d["lyricsInfo"] as Dictionary<string, object> : null;
                    if (li != null)
                    {
                        if (li.ContainsKey("hasAvailableSyncLyrics") && Convert.ToBoolean(li["hasAvailableSyncLyrics"])) sc += 100;
                        else if (li.ContainsKey("hasAvailableTextLyrics") && Convert.ToBoolean(li["hasAvailableTextLyrics"])) sc += 50;
                    }
                    if (durationSec > 0 && d.ContainsKey("durationMs") && d["durationMs"] != null)
                    {
                        double dSec = Convert.ToDouble(d["durationMs"]) / 1000.0;
                        sc -= Math.Min(60, Math.Abs(dSec - durationSec));
                    }
                    if (sc > bestScore)
                    {
                        bestScore = sc;
                        bestId = Convert.ToString(d["id"]);
                    }
                }
                return bestId;
            }
            catch
            {
                return null;
            }
        }

        private string FetchLyricsByFormat(string trackId, string format)
        {
            try
            {
                long ts = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                string sign = ComputeSign(trackId, ts);
                string url = "https://api.music.yandex.net/tracks/" + Uri.EscapeDataString(trackId)
                    + "/lyrics?format=" + Uri.EscapeDataString(format)
                    + "&timeStamp=" + ts.ToString()
                    + "&sign=" + Uri.EscapeDataString(sign);
                var root = LyricsQueryHelper.Json.DeserializeObject(LyricsQueryHelper.HttpGet(url, AuthHeaders())) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("result")) return null;
                var result = root["result"] as Dictionary<string, object>;
                if (result == null || !result.ContainsKey("downloadUrl")) return null;
                string dl = result["downloadUrl"] as string;
                if (string.IsNullOrWhiteSpace(dl)) return null;
                return LyricsQueryHelper.HttpGet(dl);
            }
            catch
            {
                return null;
            }
        }

        private string FetchSupplementLyrics(string trackId)
        {
            try
            {
                string url = "https://api.music.yandex.net/tracks/" + Uri.EscapeDataString(trackId) + "/supplement";
                var root = LyricsQueryHelper.Json.DeserializeObject(LyricsQueryHelper.HttpGet(url, AuthHeaders())) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("result")) return null;
                var result = root["result"] as Dictionary<string, object>;
                if (result == null || !result.ContainsKey("lyrics")) return null;
                var lyrics = result["lyrics"] as Dictionary<string, object>;
                if (lyrics == null || !lyrics.ContainsKey("fullLyrics")) return null;
                return lyrics["fullLyrics"] as string;
            }
            catch
            {
                return null;
            }
        }

        public LyricsResult Fetch(string artist, string title, double duration)
        {
            if (string.IsNullOrWhiteSpace(_token)) return null;

            var cands = LyricsQueryHelper.BuildCandidates(artist, title);
            foreach (var c in cands)
            {
                string query = string.IsNullOrEmpty(c[0]) ? c[1] : (c[0] + " - " + c[1]);
                if (string.IsNullOrWhiteSpace(query)) continue;
                string trackId = SearchBestTrackId(query, duration);
                if (string.IsNullOrEmpty(trackId)) continue;

                string lrc = FetchLyricsByFormat(trackId, "LRC");
                if (!string.IsNullOrWhiteSpace(lrc))
                {
                    return new LyricsResult { Found = true, Synced = lrc, Source = DisplayName };
                }

                string plain = FetchLyricsByFormat(trackId, "TEXT");
                if (string.IsNullOrWhiteSpace(plain))
                {
                    plain = FetchSupplementLyrics(trackId);
                }
                if (!string.IsNullOrWhiteSpace(plain))
                {
                    return new LyricsResult { Found = true, Plain = plain, Source = DisplayName };
                }
            }

            return null;
        }
    }

    // Pluggable lyrics service: defaults to LRCLIB, with Yandex Music as fallback/alternative.
    internal static class LyricsService
    {
        public static string ResolveYandexToken(string settingsToken)
        {
            if (!string.IsNullOrWhiteSpace(settingsToken)) return settingsToken.Trim();
            string env = Environment.GetEnvironmentVariable("YANDEX_MUSIC_TOKEN");
            return string.IsNullOrWhiteSpace(env) ? "" : env.Trim();
        }

        public static string Fetch(string artist, string title, double duration, string preferredProviderId, string settingsYandexToken)
        {
            string ymToken = ResolveYandexToken(settingsYandexToken);
            var providers = new List<ILyricsProvider>();

            var lrclib = new LrclibLyricsProvider();
            var yandex = new YandexMusicLyricsProvider(ymToken);

            if (string.Equals(preferredProviderId, "yandex", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(ymToken))
            {
                providers.Add(yandex);
                providers.Add(lrclib);
            }
            else
            {
                providers.Add(lrclib);
                if (!string.IsNullOrEmpty(ymToken))
                {
                    providers.Add(yandex);
                }
            }

            LyricsResult plainFallback = null;
            foreach (ILyricsProvider provider in providers)
            {
                LyricsResult r = provider.Fetch(artist, title, duration);
                if (r == null || !r.Found) continue;
                if (!string.IsNullOrWhiteSpace(r.Synced))
                {
                    return Serialize(r);
                }
                if (plainFallback == null && !string.IsNullOrWhiteSpace(r.Plain))
                {
                    plainFallback = r;
                }
            }

            return Serialize(plainFallback);
        }

        private static string Serialize(LyricsResult r)
        {
            var res = new Dictionary<string, object>();
            if (r == null || !r.Found)
            {
                res["found"] = false;
            }
            else
            {
                res["found"] = true;
                res["synced"] = r.Synced;
                res["plain"] = r.Plain;
                res["source"] = r.Source;
            }
            return LyricsQueryHelper.Json.Serialize(res);
        }
    }

    internal static class LyricsBridge
    {
        public static readonly string InitScript = @"
(function () {
    if (window.__scLyrics) return;
    var S = { on: false, pageOn: false, key: '', autoKey: '', manual: null, source: '', lines: null, plain: null, state: 'idle', idx: -2, wIdx: -2, base: 0, t0: 0, pausedDt: 0, lastTxt: '', playing: false, lastToggle: 0, raf: 0 };
    window.__scLyrics = S;

    function send(o) { try { window.chrome.webview.postMessage(JSON.stringify(o)); } catch (_) {} }
    function $(s) { return document.querySelector(s); }
    function parseT(t) {
        if (!t) return NaN;
        var p = t.replace(/[^0-9:]/g, '').split(':'), s = 0;
        if (!p.length || p[0] === '') return NaN;
        for (var i = 0; i < p.length; i++) s = s * 60 + (parseInt(p[i], 10) || 0);
        return s;
    }
    function fmtT(s) {
        if (isNaN(s) || s < 0) return '0:00';
        var m = Math.floor(s / 60), r = Math.floor(s % 60);
        return m + ':' + (r < 10 ? '0' : '') + r;
    }
    function getArtwork() {
        if (navigator.mediaSession && navigator.mediaSession.metadata && navigator.mediaSession.metadata.artwork && navigator.mediaSession.metadata.artwork.length) {
            var a = navigator.mediaSession.metadata.artwork;
            return a[a.length - 1].src || '';
        }
        var img = $('.playbackSoundBadge img');
        if (img && img.src) return img.src;
        var sp = $('.playbackSoundBadge .sc-artwork');
        if (sp) {
            var bg = (sp.style && sp.style.backgroundImage) || window.getComputedStyle(sp).backgroundImage || '';
            var m = bg.match(/url\(['\x22]?([^'\x22]+)['\x22]?\)/);
            if (m) return m[1];
        }
        return '';
    }
    function info() {
        var tEl = $('.playbackSoundBadge__titleLink'), aEl = $('.playbackSoundBadge__lightLink');
        var title = '', artist = '';
        if (navigator.mediaSession && navigator.mediaSession.metadata) {
            title = navigator.mediaSession.metadata.title || '';
            artist = navigator.mediaSession.metadata.artist || '';
        }
        if (!title && tEl) {
            var vis = tEl.querySelector('span[aria-hidden]');
            title = (tEl.getAttribute('title') || (vis && vis.textContent) || tEl.textContent || '').trim();
        }
        if (!artist && aEl) artist = (aEl.getAttribute('title') || aEl.textContent || '').trim();
        var d = $('.playbackTimeline__duration span[aria-hidden]') || $('.playbackTimeline__duration');
        var durTxt = d ? (d.textContent || '').trim() : '';
        return { title: title, artist: artist, duration: parseT(durTxt), durationText: durTxt, artwork: getArtwork() };
    }
    function pos() {
        var now = performance.now();
        var el = $('.playbackTimeline__timePassed span[aria-hidden]') || $('.playbackTimeline__timePassed');
        var txt = el ? el.textContent : '';
        var sec = parseT(txt);
        var pb = $('.playControl');
        var wasPlaying = S.playing;
        S.playing = !!(pb && pb.classList.contains('playing'));
        if (txt !== S.lastTxt && !isNaN(sec)) {
            S.lastTxt = txt; S.base = sec; S.t0 = now; S.pausedDt = 0;
        } else if (wasPlaying && !S.playing) {
            S.pausedDt = Math.min(1, Math.max(0, (now - S.t0) / 1000));
        } else if (!wasPlaying && S.playing) {
            S.t0 = now - (S.pausedDt || 0) * 1000;
        }
        var dt = S.playing ? Math.min(1.05, Math.max(0, (now - S.t0) / 1000)) : (S.pausedDt || 0);
        return S.base + dt;
    }

    var cssEl = null;
    function ensureCss() {
        var target = document.head || document.documentElement;
        if (!target) return false;
        if (cssEl && cssEl.isConnected) return true;
        if (!cssEl) {
            cssEl = document.createElement('style');
            cssEl.id = 'sc-lyr-style';
            cssEl.textContent =
        '#sc-lyr{position:fixed;left:16px;bottom:62px;width:min(380px,calc(100vw - 32px));height:min(54vh,calc(100vh - 82px));box-sizing:border-box;z-index:2147483000;display:none;flex-direction:column;background:var(--sc-surface,rgba(18,18,18,.94));backdrop-filter:blur(14px);border:1px solid var(--sc-border,rgba(255,255,255,.14));border-radius:14px;box-shadow:0 12px 40px rgba(0,0,0,.55);font-family:Segoe UI,Arial,sans-serif;color:var(--sc-text,#fff);overflow:hidden}' +
        '#sc-lyr.on{display:flex}' +
        '#sc-lyr .h{padding:10px 14px;font-size:12px;color:var(--sc-muted,rgba(255,255,255,.7));display:flex;justify-content:space-between;align-items:center;gap:8px;border-bottom:1px solid var(--sc-border,rgba(255,255,255,.08))}' +
        '#sc-lyr .h span{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}' +
        '#sc-lyr .h b{cursor:pointer;font-size:16px;line-height:1;padding:2px 4px;flex-shrink:0;color:var(--sc-text,#fff);opacity:.8}' +
        '#sc-lyr .h b:hover{opacity:1;color:var(--sc-accent,#ff5500)}' +
        '#sc-lyr .b{position:relative;flex:1;overflow-y:auto;padding:40% 18px;scroll-behavior:smooth;scrollbar-width:none;-webkit-mask-image:linear-gradient(transparent,#000 18%,#000 82%,transparent)}' +
        '#sc-lyr .b::-webkit-scrollbar{display:none}' +
        '#sc-lyr .l{font-size:20px;font-weight:700;line-height:1.35;margin:10px 0;opacity:.46;transition:opacity .28s ease,transform .28s ease;cursor:pointer;transform-origin:left center}' +
        '#sc-lyr .l.past{opacity:.26}' +
        '#sc-lyr .l.cur{opacity:1;color:var(--sc-text,#fff);transform:scale(1.04)}' +
        '#sc-lyr .w,#sc-lyr-page .w{display:inline-block;transition:opacity .12s ease,color .12s ease,transform .14s ease,text-shadow .14s ease;transform-origin:center baseline}' +
        '#sc-lyr .l.cur .w,#sc-lyr-page .l.cur .w{opacity:.38}' +
        '#sc-lyr .l.cur .w.done,#sc-lyr-page .l.cur .w.done{color:var(--sc-accent,#ff5500);opacity:.84}' +
        '#sc-lyr .l.cur .w.now,#sc-lyr-page .l.cur .w.now{color:var(--sc-accent,#ff5500);opacity:1;transform:translateY(-1px) scale(1.06);text-shadow:0 0 14px rgba(var(--sc-accent-rgb,255,85,0),.48)}' +
        '#sc-lyr .p{font-size:15px;font-weight:500;opacity:.88;white-space:pre-wrap;line-height:1.6}' +
        '#sc-lyr .m{position:absolute;inset:40px 0 0 0;display:flex;align-items:center;justify-content:center;color:var(--sc-muted,rgba(255,255,255,.65));font-size:15px;pointer-events:none}' +
        '#sc-lyr .h .pg{cursor:pointer;font-size:11px;font-weight:600;line-height:1;padding:4px 8px;border-radius:10px;border:1px solid var(--sc-border,rgba(255,255,255,.18));background:var(--sc-surface-2,rgba(255,255,255,.06));color:var(--sc-text,#fff);flex-shrink:0;white-space:nowrap}' +
        '#sc-lyr .h .pg:hover{border-color:var(--sc-accent,#ff5500);color:var(--sc-accent,#ff5500)}' +
        '#sc-lyr-page{position:fixed;inset:0;z-index:2147483647;display:none;flex-direction:column;box-sizing:border-box;background:radial-gradient(circle at 18% 20%,rgba(var(--sc-accent-rgb,255,85,0),.16),transparent 52%),var(--sc-bg,#111111);color:var(--sc-text,#ffffff);font-family:Segoe UI,Arial,sans-serif;overflow:hidden}' +
        '#sc-lyr-page.on{display:flex}' +
        '#sc-lyr-page .top{display:flex;align-items:center;gap:10px;padding:14px 24px;border-bottom:1px solid var(--sc-border,rgba(255,255,255,.12));background:var(--sc-surface,rgba(18,18,18,.88));backdrop-filter:blur(14px);flex-wrap:wrap}' +
        '#sc-lyr-page .sp{flex:1}' +
        '#sc-lyr-page .pill{font-size:11px;font-weight:700;padding:4px 10px;border-radius:999px;background:var(--sc-accent,#ff5500);color:var(--sc-accent-text,#fff);letter-spacing:.3px}' +
        '#sc-lyr-page .btn{font:600 12px Segoe UI,Arial,sans-serif;color:var(--sc-text,#fff);background:var(--sc-surface-2,rgba(255,255,255,.08));border:1px solid var(--sc-border,rgba(255,255,255,.18));border-radius:18px;padding:7px 14px;cursor:pointer;text-decoration:none;display:inline-flex;align-items:center;gap:6px;box-sizing:border-box;white-space:nowrap}' +
        '#sc-lyr-page .btn:hover{border-color:var(--sc-accent,#ff5500);color:var(--sc-accent,#ff5500)}' +
        '#sc-lyr-page .main{flex:1;display:flex;min-height:0;overflow:hidden}' +
        '#sc-lyr-page .hero{width:min(340px,35vw);padding:28px 24px;border-right:1px solid var(--sc-border,rgba(255,255,255,.08));display:flex;flex-direction:column;gap:12px;box-sizing:border-box;overflow-y:auto;background:var(--sc-surface,rgba(18,18,18,.55))}' +
        '#sc-lyr-page .art{width:100%;max-width:240px;aspect-ratio:1/1;border-radius:14px;background:var(--sc-surface-2,#222) center/cover no-repeat;border:1px solid var(--sc-border,rgba(255,255,255,.12));box-shadow:0 12px 32px rgba(0,0,0,.45);display:flex;align-items:center;justify-content:center;font-size:48px;color:var(--sc-muted,rgba(255,255,255,.35))}' +
        '#sc-lyr-page .tt{font-size:20px;font-weight:700;line-height:1.3;word-break:break-word}' +
        '#sc-lyr-page .ar{font-size:14px;color:var(--sc-muted,rgba(255,255,255,.72));word-break:break-word}' +
        '#sc-lyr-page .tm{font-size:12px;font-variant-numeric:tabular-nums;color:var(--sc-muted,rgba(255,255,255,.68))}' +
        '#sc-lyr-page .ms{margin-top:10px;padding-top:12px;border-top:1px solid var(--sc-border,rgba(255,255,255,.1));display:flex;flex-direction:column;gap:8px}' +
        '#sc-lyr-page .ms label{font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:.4px;color:var(--sc-muted,rgba(255,255,255,.65))}' +
        '#sc-lyr-page .ms input{width:100%;box-sizing:border-box;padding:7px 10px;border-radius:8px;border:1px solid var(--sc-border,rgba(255,255,255,.18));background:var(--sc-bg,rgba(0,0,0,.35));color:var(--sc-text,#fff);font:13px Segoe UI,Arial,sans-serif}' +
        '#sc-lyr-page .stage{position:relative;flex:1;display:flex;flex-direction:column;min-width:0;min-height:0}' +
        '#sc-lyr-page .pb{position:relative;flex:1;overflow-y:auto;padding:38vh 10% 38vh 8%;scroll-behavior:smooth;scrollbar-width:none;-webkit-mask-image:linear-gradient(transparent,#000 14%,#000 86%,transparent)}' +
        '#sc-lyr-page .pb::-webkit-scrollbar{display:none}' +
        '#sc-lyr-page .l{font-size:clamp(22px,3vw,36px);font-weight:800;line-height:1.35;margin:18px 0;opacity:.38;transition:opacity .28s ease,transform .28s ease;cursor:pointer;transform-origin:left center}' +
        '#sc-lyr-page .l:hover{opacity:.75}' +
        '#sc-lyr-page .l.past{opacity:.22}' +
        '#sc-lyr-page .l.cur{opacity:1;color:var(--sc-text,#fff);transform:scale(1.03)}' +
        '#sc-lyr-page .p{font-size:19px;font-weight:500;line-height:1.75;white-space:pre-wrap;opacity:.92;max-width:760px;margin:0 auto}' +
        '#sc-lyr-page .pm{position:absolute;inset:0;display:flex;align-items:center;justify-content:center;color:var(--sc-muted,rgba(255,255,255,.65));font-size:18px;pointer-events:none}' +
        'html.sc-desktop-mini #sc-lyr,html.sc-desktop-mini #sc-lyr-page{display:none!important}';
        }
        target.appendChild(cssEl);
        return true;
    }

    var panel, body, head, msg, page, pbody, pmsg, pArt, pTt, pAr, pTm, pPill, pAi, pTi, pPp;
    function el(tag, cls, parent, txt) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (txt) e.textContent = txt;
        if (parent) parent.appendChild(e);
        return e;
    }
    function seekTo(sec) {
        var i = info();
        if (!i.duration || isNaN(i.duration) || i.duration <= 0) return;
        var bar = $('.playbackTimeline__progressWrapper');
        if (!bar) return;
        var rect = bar.getBoundingClientRect();
        if (!rect || rect.width <= 0) return;
        var ratio = Math.max(0, Math.min(1, sec / i.duration));
        var x = rect.left + rect.width * ratio, y = rect.top + rect.height / 2;
        ['mousedown', 'mouseup', 'click'].forEach(function (ev) {
            bar.dispatchEvent(new MouseEvent(ev, { bubbles: true, cancelable: true, clientX: x, clientY: y }));
        });
        S.base = Math.max(0, Math.min(i.duration, sec));
        S.t0 = performance.now();
        S.pausedDt = 0;
        highlight(S.base, true);
    }
    function build() {
        ensureCss();
        if (!document.body) return;
        if (panel && panel.isConnected) return;
        panel = document.createElement('div'); panel.id = 'sc-lyr';
        head = document.createElement('div'); head.className = 'h';
        var ht = document.createElement('span'); ht.id = 'sc-lyr-t'; head.appendChild(ht);
        var pg = el('button', 'pg', head, '\u0421\u0442\u0440\u0430\u043d\u0438\u0446\u0430 \u0442\u0435\u043a\u0441\u0442\u0430');
        pg.type = 'button'; pg.title = '\u041e\u0442\u043a\u0440\u044b\u0442\u044c \u0441\u0442\u0440\u0430\u043d\u0438\u0446\u0443 \u0442\u0435\u043a\u0441\u0442\u0430 \u043f\u0435\u0441\u043d\u0438';
        pg.onclick = function () { openPage(true); };
        var x = document.createElement('b'); x.textContent = '\u00d7'; x.onclick = function () { toggle(false); }; head.appendChild(x);
        body = document.createElement('div'); body.className = 'b';
        msg = document.createElement('div'); msg.className = 'm';
        panel.appendChild(head); panel.appendChild(body); panel.appendChild(msg);
        page = document.createElement('div'); page.id = 'sc-lyr-page';
        var top = el('div', 'top', page);
        var back = el('button', 'btn', top, '\u2190 \u041d\u0430\u0437\u0430\u0434 \u043a SoundCloud'); back.type = 'button';
        back.onclick = function () { openPage(false); };
        pPill = el('span', 'pill', top, 'LRCLIB'); pPill.style.display = 'none';
        el('span', 'sp', top);
        var gen = el('button', 'btn', top, '\u041d\u0430\u0439\u0442\u0438 \u043d\u0430 Genius'); gen.type = 'button';
        gen.onclick = function () {
            var i = info();
            var q = ((pAi && pAi.value.trim()) || i.artist || '') + ' ' + ((pTi && pTi.value.trim()) || i.title || '');
            send({ type: 'openExternal', url: 'https://genius.com/search?q=' + encodeURIComponent(q.trim() || 'SoundCloud') });
        };
        var cfg = el('button', 'btn', top, '\u041d\u0430\u0441\u0442\u0440\u043e\u0439\u043a\u0438'); cfg.type = 'button';
        cfg.onclick = function () { send({ type: 'openLyricsSettings' }); };
        var main = el('div', 'main', page);
        var hero = el('div', 'hero', main);
        pArt = el('div', 'art', hero, '\u266B');
        pTt = el('div', 'tt', hero, '\u041d\u0435\u0442 \u0430\u043a\u0442\u0438\u0432\u043d\u043e\u0433\u043e \u0442\u0440\u0435\u043a\u0430');
        pAr = el('div', 'ar', hero, 'SoundCloud');
        pTm = el('div', 'tm', hero, '0:00 / 0:00');
        pPp = el('button', 'btn', hero, 'Play / Pause'); pPp.type = 'button';
        pPp.onclick = function () { var b = $('.playControl'); if (b) b.click(); };
        var ms = el('div', 'ms', hero);
        el('label', '', ms, '\u0412\u0440\u0443\u0447\u043d\u0443\u044e \u043d\u0430\u0439\u0442\u0438 \u0442\u0435\u043a\u0441\u0442');
        pAi = el('input', '', ms); pAi.placeholder = '\u0418\u0441\u043f\u043e\u043b\u043d\u0438\u0442\u0435\u043b\u044c';
        pTi = el('input', '', ms); pTi.placeholder = '\u041d\u0430\u0437\u0432\u0430\u043d\u0438\u0435 \u0442\u0440\u0435\u043a\u0430';
        var mgo = el('button', 'btn', ms, '\u041d\u0430\u0439\u0442\u0438 \u0442\u0435\u043a\u0441\u0442'); mgo.type = 'button';
        mgo.onclick = function () {
            var a = (pAi.value || '').trim(), t = (pTi.value || '').trim();
            if (!t) return;
            var i = info();
            S.manual = { artist: a, title: t, forKey: i.artist + '|' + i.title };
            S.key = ''; tick();
        };
        var stg = el('div', 'stage', main);
        pbody = el('div', 'pb', stg);
        pmsg = el('div', 'pm', stg);
        document.body.appendChild(panel); document.body.appendChild(page);
        notifyState();
    }
    function notifyState() {
        send({ type: 'lyricsState', open: !!(S.on || S.pageOn) });
    }
    function toggle(v) {
        build(); if (!panel) return;
        var now = Date.now();
        if (typeof v !== 'boolean') {
            if (now - S.lastToggle < 160) return;
            S.lastToggle = now;
            if (S.pageOn) {
                S.pageOn = false; if (page) page.classList.remove('on');
                S.on = false; panel.classList.remove('on');
                notifyState();
                return;
            }
        }
        S.on = (typeof v === 'boolean') ? v : !S.on;
        panel.classList.toggle('on', S.on);
        notifyState();
        if (S.on) { if (!S.lines && !S.plain) S.key = ''; tick(); highlight(pos(), true); }
    }
    function openPage(v) {
        build(); if (!page) return;
        S.pageOn = (typeof v === 'boolean') ? v : !S.pageOn;
        page.classList.toggle('on', S.pageOn);
        notifyState();
        if (S.pageOn) { if (!S.lines && !S.plain) S.key = ''; tick(); highlight(pos(), true); }
    }
    window.__scLyricsToggle = function (v) { toggle(v); };
    window.__scLyricsOpenPage = function () { openPage(true); };
    S.reload = function () { if (S.on || S.pageOn) { S.key = ''; tick(); } };
    function setMsg(t) { if (msg) msg.textContent = t || ''; if (pmsg) pmsg.textContent = t || ''; }
    function clear() { if (body) body.innerHTML = ''; if (pbody) pbody.innerHTML = ''; S.lines = null; S.plain = null; S.idx = -2; S.wIdx = -2; }

    function tokenizeLine(raw, lineT, shiftSec) {
        var tagRe = /<(\d+):(\d+(?:[.:]\d+)?)>/g;
        var hasTags = tagRe.test(raw);
        tagRe.lastIndex = 0;
        var tokens = [], words = [], cleanText = '', delta = shiftSec || 0;
        if (hasTags) {
            var segs = [], lastIdx = 0, curT = lineT, tm;
            while ((tm = tagRe.exec(raw)) !== null) {
                if (tm.index > lastIdx) segs.push({ t: curT, s: raw.slice(lastIdx, tm.index) });
                curT = parseInt(tm[1], 10) * 60 + parseFloat(tm[2].replace(':', '.')) + delta;
                lastIdx = tagRe.lastIndex;
            }
            if (lastIdx < raw.length) segs.push({ t: curT, s: raw.slice(lastIdx) });
            segs.forEach(function (seg) {
                seg.s.split(/(\s+)/).forEach(function (part) {
                    if (!part) return;
                    cleanText += part;
                    if (/^\s+$/.test(part)) {
                        tokens.push({ w: false, s: part });
                    } else {
                        var wObj = { s: part, wt: seg.t, t: seg.t, end: seg.t + 0.3, el: null, pel: null };
                        words.push(wObj);
                        tokens.push({ w: true, ref: wObj });
                    }
                });
            });
        } else {
            cleanText = raw;
            raw.split(/(\s+)/).forEach(function (part) {
                if (!part) return;
                if (/^\s+$/.test(part)) {
                    tokens.push({ w: false, s: part });
                } else {
                    var wObj = { s: part, wt: null, t: lineT, end: lineT + 0.3, el: null, pel: null };
                    words.push(wObj);
                    tokens.push({ w: true, ref: wObj });
                }
            });
        }
        cleanText = cleanText.trim();
        if (!words.length) {
            var note = { s: '\u266A', wt: hasTags ? lineT : null, t: lineT, end: lineT + 1.5, el: null, pel: null };
            words.push(note);
            tokens = [{ w: true, ref: note }];
        }
        return { s: cleanText, hasTags: hasTags, tokens: tokens, words: words };
    }
    function parseLrc(txt) {
        var out = [], re = /\[(\d+):(\d+(?:[.:]\d+)?)\]/g;
        txt.split(/\r?\n/).forEach(function (ln) {
            var times = [], m, last = 0;
            re.lastIndex = 0;
            while ((m = re.exec(ln)) !== null) { times.push(parseInt(m[1], 10) * 60 + parseFloat(m[2].replace(':', '.'))); last = re.lastIndex; }
            if (!times.length) return;
            var text = ln.slice(last).trim(), tBase = times[0];
            times.forEach(function (t) {
                var tk = tokenizeLine(text, t, t - tBase);
                out.push({ t: t, s: tk.s, hasTags: tk.hasTags, tokens: tk.tokens, words: tk.words });
            });
        });
        out.sort(function (a, b) { return a.t - b.t; });
        for (var i = 0; i < out.length; i++) {
            var l = out[i], nextT = l.t + 4.0;
            for (var n = i + 1; n < out.length; n++) {
                if (out[n].t > l.t + 0.05) { nextT = out[n].t; break; }
            }
            var rawDur = Math.max(0.35, nextT - l.t), W = l.words;
            if (!W || !W.length) continue;
            if (l.hasTags) {
                var gStart = 0;
                while (gStart < W.length) {
                    var gEnd = gStart;
                    var baseT = (typeof W[gStart].wt === 'number' && !isNaN(W[gStart].wt)) ? W[gStart].wt : l.t;
                    while (gEnd + 1 < W.length && Math.abs(((W[gEnd + 1].wt !== null ? W[gEnd + 1].wt : baseT) - baseT)) < 0.01) gEnd++;
                    var limitT = (gEnd + 1 < W.length && W[gEnd + 1].wt > baseT) ? W[gEnd + 1].wt : Math.min(nextT, baseT + Math.max(0.6, (gEnd - gStart + 1) * 0.45));
                    var span = Math.max(0.12, limitT - baseT), tw = 0;
                    for (var q = gStart; q <= gEnd; q++) {
                        var cl = W[q].s.replace(/[.,!?;:'\x22()\[\]{}\u2014\-]/g, '').length;
                        W[q].weight = Math.max(1, cl) + 0.8;
                        tw += W[q].weight;
                    }
                    var acc = 0;
                    for (var q2 = gStart; q2 <= gEnd; q2++) {
                        W[q2].t = baseT + span * (acc / tw);
                        acc += W[q2].weight;
                        W[q2].end = baseT + span * (acc / tw);
                    }
                    gStart = gEnd + 1;
                }
            } else {
                var charLen = 0, totalWeight = 0;
                for (var k = 0; k < W.length; k++) {
                    var cleanLen = W[k].s.replace(/[.,!?;:'\x22()\[\]{}\u2014\-]/g, '').length;
                    charLen += Math.max(1, cleanLen);
                    W[k].weight = Math.max(1, cleanLen) + 0.8;
                    totalWeight += W[k].weight;
                }
                var singDur = Math.min(rawDur, Math.max(1.2, charLen * 0.15 + W.length * 0.12));
                var accW = 0;
                for (var k2 = 0; k2 < W.length; k2++) {
                    W[k2].t = l.t + singDur * (accW / totalWeight);
                    accW += W[k2].weight;
                    W[k2].end = l.t + singDur * (accW / totalWeight);
                }
            }
        }
        return out;
    }
    function buildLineDom(l, isPage) {
        var d = document.createElement('div');
        d.className = 'l';
        d.onclick = function () { seekTo(l.t); };
        if (l.tokens && l.tokens.length) {
            l.tokens.forEach(function (tok) {
                if (!tok.w) {
                    d.appendChild(document.createTextNode(tok.s));
                } else {
                    var sp = document.createElement('span');
                    sp.className = 'w';
                    sp.textContent = tok.ref.s;
                    sp.onclick = function (ev) {
                        ev.stopPropagation();
                        seekTo(typeof tok.ref.t === 'number' ? tok.ref.t : l.t);
                    };
                    d.appendChild(sp);
                    if (isPage) tok.ref.pel = sp; else tok.ref.el = sp;
                }
            });
        } else {
            d.textContent = l.s || '\u266A';
        }
        return d;
    }
    function render() {
        body.innerHTML = '';
        if (pbody) pbody.innerHTML = '';
        if (S.lines && S.lines.length) {
            S.lines.forEach(function (l) {
                var d = buildLineDom(l, false);
                body.appendChild(d); l.el = d;
                if (pbody) {
                    var pd = buildLineDom(l, true);
                    pbody.appendChild(pd); l.pel = pd;
                }
            });
            setMsg('');
        } else if (S.plain) {
            var p = document.createElement('div'); p.className = 'p'; p.textContent = S.plain; body.appendChild(p);
            if (pbody) { var pp = document.createElement('div'); pp.className = 'p'; pp.textContent = S.plain; pbody.appendChild(pp); }
            setMsg('');
        }
    }
    S.onData = function (key, r) {
        if (key !== S.key) return;
        clear();
        if (!r || !r.found) { S.state = 'none'; if (pPill) pPill.style.display = 'none'; setMsg('No lyrics found'); return; }
        if (r.synced) { S.lines = parseLrc(r.synced); if (!S.lines.length) S.lines = null; }
        if (!S.lines && r.plain) S.plain = r.plain;
        if (!S.lines && !S.plain) { S.state = 'none'; if (pPill) pPill.style.display = 'none'; setMsg('No lyrics found'); return; }
        S.state = S.lines ? 'synced' : 'plain';
        if (r.source) {
            S.source = r.source;
            var ht = document.getElementById('sc-lyr-t');
            if (ht && ht.textContent.indexOf(' \u2022 ') === -1) ht.textContent += ' \u2022 ' + r.source;
            if (pPill) { pPill.textContent = r.source; pPill.style.display = ''; }
        } else if (pPill) {
            pPill.style.display = 'none';
        }
        render();
        highlight(pos(), true);
        ensureRaf();
    };
    function highlight(p, force) {
        if (S.state !== 'synced' || !S.lines) return;
        var idx = -1, L = S.lines;
        for (var i = 0; i < L.length; i++) { if (L[i].t <= p + 0.12) idx = i; else break; }
        var lineChanged = (idx !== S.idx);
        if (lineChanged || force) {
            if (S.idx >= 0 && S.idx < L.length && L[S.idx].words) {
                var oldW = L[S.idx].words;
                for (var r = 0; r < oldW.length; r++) {
                    if (oldW[r].el) oldW[r].el.className = 'w';
                    if (oldW[r].pel) oldW[r].pel.className = 'w';
                }
            }
            S.idx = idx;
            S.wIdx = -2;
            for (var j = 0; j < L.length; j++) {
                var cls = 'l' + (j < idx ? ' past' : (j === idx ? ' cur' : ''));
                if (L[j].el) L[j].el.className = cls;
                if (L[j].pel) L[j].pel.className = cls;
            }
            if (idx >= 0) {
                if (S.on && L[idx].el) {
                    var e = L[idx].el;
                    body.scrollTo({ top: e.offsetTop - body.clientHeight / 2 + e.clientHeight / 2, behavior: 'smooth' });
                }
                if (S.pageOn && pbody && L[idx].pel) {
                    var pe = L[idx].pel;
                    pbody.scrollTo({ top: pe.offsetTop - pbody.clientHeight / 2 + pe.clientHeight / 2, behavior: 'smooth' });
                }
            }
        }
        if (idx >= 0 && L[idx].words && L[idx].words.length) {
            var W = L[idx].words, wIdx = 0;
            for (var k = 0; k < W.length; k++) {
                if (p + 0.04 >= W[k].t) wIdx = k; else break;
            }
            if (wIdx === W.length - 1 && p > W[wIdx].end + 0.15) {
                wIdx = W.length;
            }
            if (wIdx !== S.wIdx || lineChanged || force) {
                S.wIdx = wIdx;
                for (var m = 0; m < W.length; m++) {
                    var wCls = 'w' + (m < wIdx ? ' done' : (m === wIdx ? ' now' : ''));
                    if (W[m].el) W[m].el.className = wCls;
                    if (W[m].pel) W[m].pel.className = wCls;
                }
            }
        }
    }
    function rafStep() {
        S.raf = 0;
        if ((!S.on && !S.pageOn) || S.state !== 'synced' || !S.lines) return;
        highlight(pos(), false);
        if (S.playing) {
            S.raf = window.requestAnimationFrame(rafStep);
        }
    }
    function ensureRaf() {
        if (!S.raf && (S.on || S.pageOn) && S.state === 'synced' && S.playing && S.lines) {
            S.raf = window.requestAnimationFrame(rafStep);
        }
    }
    function tick() {
        if (!S.on && !S.pageOn) return;
        var i = info(), p = pos();
        var autoKey = i.artist + '|' + i.title;
        if (S.manual && S.manual.forKey !== autoKey) S.manual = null;
        if (S.pageOn) {
            if (pTt) pTt.textContent = i.title || '\u041d\u0435\u0442 \u0430\u043a\u0442\u0438\u0432\u043d\u043e\u0433\u043e \u0442\u0440\u0435\u043a\u0430';
            if (pAr) pAr.textContent = i.artist || 'SoundCloud';
            if (pTm) pTm.textContent = fmtT(p) + ' / ' + (i.durationText || fmtT(i.duration));
            if (pPp) pPp.textContent = S.playing ? '\u23F8 Pause' : '\u25B6 Play';
            if (pArt) {
                if (i.artwork) { pArt.style.backgroundImage = 'url(\'' + i.artwork.replace(/'/g, '%27') + '\')'; pArt.textContent = ''; }
                else { pArt.style.backgroundImage = 'none'; pArt.textContent = '\u266B'; }
            }
        }
        var qArtist = S.manual ? S.manual.artist : i.artist;
        var qTitle = S.manual ? S.manual.title : i.title;
        if (!qTitle) { if (S.key !== '') { S.key = ''; clear(); } setMsg('Play a track to see lyrics'); return; }
        var key = (S.manual ? 'm:' : '') + qArtist + '|' + qTitle;
        if (key !== S.key) {
            S.key = key; S.autoKey = autoKey; clear(); S.state = 'loading'; setMsg('Loading lyrics\u2026');
            if (pPill) pPill.style.display = 'none';
            if (pAi && document.activeElement !== pAi) pAi.value = qArtist || '';
            if (pTi && document.activeElement !== pTi) pTi.value = qTitle || '';
            var ht = document.getElementById('sc-lyr-t'); if (ht) ht.textContent = (qArtist ? qArtist + ' \u2014 ' : '') + qTitle;
            send({ type: 'lyricsRequest', key: key, artist: qArtist, title: qTitle, duration: isNaN(i.duration) ? 0 : i.duration });
        }
        highlight(p, false);
        ensureRaf();
    }
    setInterval(tick, 120);

    window.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && S.pageOn) {
            e.preventDefault(); openPage(false); return;
        }
        if ((e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey && (e.key || '').toLowerCase() === 'y') {
            e.preventDefault(); toggle();
        }
    }, true);
    function init() { ensureCss(); build(); }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init); else init();
})();
";
    }
}
