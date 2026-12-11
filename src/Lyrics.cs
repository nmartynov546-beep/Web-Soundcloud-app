using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
            if (!string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(t))
            {
                string escA = Regex.Escape(a);
                var pref = Regex.Match(t, @"^" + escA + @"\s*[-\u2013\u2014]\s*(.+)$", RegexOptions.IgnoreCase);
                if (pref.Success)
                {
                    string stripped = pref.Groups[1].Value.Trim();
                    if (!string.IsNullOrEmpty(stripped))
                    {
                        list.Add(new[] { a, stripped });
                    }
                }
            }
            list.Add(new[] { a, t });
            var m = Regex.Match(t, @"^(.+?)\s+[-\u2013\u2014]\s+(.+)$");
            if (m.Success)
            {
                string ma = m.Groups[1].Value.Trim();
                string mt = m.Groups[2].Value.Trim();
                if (!string.Equals(ma, a, StringComparison.OrdinalIgnoreCase) || !string.Equals(mt, t, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(new[] { ma, mt });
                }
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

        private enum ScriptKind
        {
            None,
            Latin,
            Cyrillic,
            KanaCjk,
            Hangul,
            Arabic
        }

        private static readonly string[] TranslationMarkers = new string[]
        {
            "translation", "translated", "\u043f\u0435\u0440\u0435\u0432\u043e\u0434", "traduction",
            "traducci\u00f3n", "tradu\u00e7\u00e3o", "\u00fcbersetzung", "romaji", "romanized",
            "english ver", "spanish ver", "russian ver", "sub espa\u00f1ol", "eng sub", "rus sub"
        };

        private static List<string> Tokenize(string s)
        {
            var tokens = new List<string>();
            if (string.IsNullOrWhiteSpace(s)) return tokens;
            var cur = new StringBuilder();
            string lower = s.ToLowerInvariant();
            for (int i = 0; i < lower.Length; i++)
            {
                char c = lower[i];
                if (char.IsLetterOrDigit(c))
                {
                    cur.Append(c);
                }
                else if (cur.Length > 0)
                {
                    tokens.Add(cur.ToString());
                    cur.Clear();
                }
            }
            if (cur.Length > 0) tokens.Add(cur.ToString());
            return tokens;
        }

        private static double TokenOverlap(string req, string cand)
        {
            List<string> rt = Tokenize(req);
            List<string> ct = Tokenize(cand);
            if (rt.Count == 0 || ct.Count == 0) return 0;
            string rJoined = string.Join(" ", rt.ToArray());
            string cJoined = string.Join(" ", ct.ToArray());
            if (cJoined.IndexOf(rJoined, StringComparison.Ordinal) >= 0 || rJoined.IndexOf(cJoined, StringComparison.Ordinal) >= 0)
            {
                return 1.0;
            }
            int hits = 0;
            for (int i = 0; i < rt.Count; i++)
            {
                if (ct.Contains(rt[i])) hits++;
            }
            return (double)hits / rt.Count;
        }

        private static bool ContainsMarkerNotInRequest(string text, string reqTitleLower)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string lower = text.ToLowerInvariant();
            for (int i = 0; i < TranslationMarkers.Length; i++)
            {
                string mk = TranslationMarkers[i];
                if (lower.IndexOf(mk, StringComparison.Ordinal) >= 0
                    && (string.IsNullOrEmpty(reqTitleLower) || reqTitleLower.IndexOf(mk, StringComparison.Ordinal) < 0))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsDualLanguageLrc(string synced)
        {
            if (string.IsNullOrWhiteSpace(synced)) return false;
            string[] lines = synced.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var seen = new HashSet<int>();
            int total = 0;
            int dups = 0;
            Regex re = new Regex(@"^\[(\d+):(\d+(?:[.:]\d+)?)\](.*)$");
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = re.Match(lines[i].Trim());
                if (!m.Success) continue;
                string body = m.Groups[3].Value.Trim();
                if (string.IsNullOrEmpty(body)) continue;
                int min;
                double sec;
                if (!int.TryParse(m.Groups[1].Value, out min)) continue;
                if (!double.TryParse(m.Groups[2].Value.Replace(':', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sec)) continue;
                int key = (int)Math.Round((min * 60.0 + sec) * 10.0);
                total++;
                if (!seen.Add(key)) dups++;
            }
            return total >= 6 && ((double)dups / total) > 0.35;
        }

        private static ScriptKind DetectDominantScript(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return ScriptKind.None;
            int latin = 0, cyr = 0, cjk = 0, hangul = 0, arabic = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '\u0400' && c <= '\u04FF') cyr++;
                else if ((c >= '\u3040' && c <= '\u30FF') || (c >= '\u4E00' && c <= '\u9FFF')) cjk++;
                else if ((c >= '\uAC00' && c <= '\uD7AF') || (c >= '\u1100' && c <= '\u11FF')) hangul++;
                else if (c >= '\u0600' && c <= '\u06FF') arabic++;
                else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F')) latin++;
            }
            int max = latin;
            ScriptKind kind = ScriptKind.Latin;
            if (cyr > max) { max = cyr; kind = ScriptKind.Cyrillic; }
            if (cjk > max) { max = cjk; kind = ScriptKind.KanaCjk; }
            if (hangul > max) { max = hangul; kind = ScriptKind.Hangul; }
            if (arabic > max) { max = arabic; kind = ScriptKind.Arabic; }
            return max >= 2 ? kind : ScriptKind.None;
        }

        private static bool HasWordSyncEntry(Dictionary<string, object> d)
        {
            if (d == null) return false;
            try
            {
                if (d.ContainsKey("hasWordSync") && d["hasWordSync"] != null && Convert.ToBoolean(d["hasWordSync"]))
                {
                    string lf = d.ContainsKey("lyricsfile") ? d["lyricsfile"] as string : null;
                    if (!string.IsNullOrWhiteSpace(lf)) return true;
                }
            }
            catch { }
            string synced = d.ContainsKey("syncedLyrics") ? d["syncedLyrics"] as string : null;
            return !string.IsNullOrEmpty(synced) && synced.IndexOf('<') >= 0 && synced.IndexOf('>') >= 0;
        }

        private static string FmtLrcMs(long ms)
        {
            if (ms < 0) ms = 0;
            long mins = ms / 60000L;
            long rem = ms % 60000L;
            long secs = rem / 1000L;
            long millis = rem % 1000L;
            return mins.ToString("00", CultureInfo.InvariantCulture) + ":"
                + secs.ToString("00", CultureInfo.InvariantCulture) + "."
                + millis.ToString("000", CultureInfo.InvariantCulture);
        }

        private static string ParseYamlScalar(string raw)
        {
            if (raw == null) return "";
            string s = raw.Trim();
            if (s.Length >= 2 && s[0] == '\'' && s[s.Length - 1] == '\'')
            {
                return s.Substring(1, s.Length - 2).Replace("''", "'");
            }
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
            {
                return s.Substring(1, s.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            }
            return s;
        }

        private sealed class YamlWordEntry
        {
            public string Text = "";
            public long? StartMs;
            public long? EndMs;
        }

        private sealed class YamlLineEntry
        {
            public string Text = "";
            public long? StartMs;
            public long? EndMs;
            public List<YamlWordEntry> Words = new List<YamlWordEntry>();
        }

        public static string ParseLyricsFileToElrc(string yaml)
        {
            if (string.IsNullOrWhiteSpace(yaml)) return null;
            string[] rawLines = yaml.Split(new char[] { '\n' });
            bool inLines = false;
            int linesIndent = 0;
            int? lineItemIndent = null;
            bool inWords = false;
            YamlLineEntry curLine = null;
            YamlWordEntry curWord = null;
            var parsedLines = new List<YamlLineEntry>();

            for (int i = 0; i < rawLines.Length; i++)
            {
                string noCr = rawLines[i].TrimEnd('\r');
                string trimmed = noCr.Trim();
                if (trimmed.Length == 0 || trimmed[0] == '#') continue;
                int indent = noCr.Length - noCr.TrimStart().Length;

                if (!inLines)
                {
                    if (trimmed == "lines:" || trimmed.StartsWith("lines:", StringComparison.Ordinal))
                    {
                        inLines = true;
                        linesIndent = indent;
                    }
                    continue;
                }

                if (indent <= linesIndent && !trimmed.StartsWith("-", StringComparison.Ordinal))
                {
                    break;
                }

                if (trimmed.StartsWith("-", StringComparison.Ordinal))
                {
                    string afterDash = trimmed.Substring(1).TrimStart();
                    bool isNewLine = !inWords || (lineItemIndent.HasValue && indent <= lineItemIndent.Value);
                    if (isNewLine)
                    {
                        if (!lineItemIndent.HasValue) lineItemIndent = indent;
                        if (curLine != null)
                        {
                            if (curWord != null) { curLine.Words.Add(curWord); curWord = null; }
                            parsedLines.Add(curLine);
                        }
                        inWords = false;
                        curLine = new YamlLineEntry();
                        if (afterDash.StartsWith("text:", StringComparison.Ordinal))
                        {
                            curLine.Text = ParseYamlScalar(afterDash.Substring(5));
                        }
                    }
                    else if (curLine != null)
                    {
                        if (curWord != null) curLine.Words.Add(curWord);
                        curWord = new YamlWordEntry();
                        if (afterDash.StartsWith("text:", StringComparison.Ordinal))
                        {
                            curWord.Text = ParseYamlScalar(afterDash.Substring(5));
                        }
                    }
                    continue;
                }

                int colonIdx = trimmed.IndexOf(':');
                if (colonIdx <= 0) continue;
                string k = trimmed.Substring(0, colonIdx).Trim();
                string v = trimmed.Substring(colonIdx + 1);
                string vTrim = v.Trim();
                long parsedMs;

                if (inWords && curWord != null)
                {
                    if (k == "text") curWord.Text = ParseYamlScalar(v);
                    else if (k == "start_ms" && long.TryParse(vTrim, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedMs)) curWord.StartMs = parsedMs;
                    else if (k == "end_ms" && long.TryParse(vTrim, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedMs)) curWord.EndMs = parsedMs;
                    continue;
                }
                if (curLine != null)
                {
                    if (k == "text") curLine.Text = ParseYamlScalar(v);
                    else if (k == "start_ms" && long.TryParse(vTrim, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedMs)) curLine.StartMs = parsedMs;
                    else if (k == "end_ms" && long.TryParse(vTrim, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedMs)) curLine.EndMs = parsedMs;
                    else if (k == "words") inWords = true;
                }
            }
            if (curLine != null)
            {
                if (curWord != null) curLine.Words.Add(curWord);
                parsedLines.Add(curLine);
            }

            var outLines = new List<string>();
            bool hasAnyWordTag = false;
            for (int li = 0; li < parsedLines.Count; li++)
            {
                YamlLineEntry line = parsedLines[li];
                var timedWords = new List<YamlWordEntry>();
                for (int wi = 0; wi < line.Words.Count; wi++)
                {
                    YamlWordEntry w = line.Words[wi];
                    if (w.StartMs.HasValue && !string.IsNullOrWhiteSpace(w.Text))
                    {
                        timedWords.Add(w);
                    }
                }
                long? lineStart = line.StartMs.HasValue
                    ? line.StartMs
                    : (timedWords.Count > 0 ? timedWords[0].StartMs : (long?)null);
                if (!lineStart.HasValue) continue;

                if (timedWords.Count > 0)
                {
                    hasAnyWordTag = true;
                    var sb = new StringBuilder();
                    sb.Append('[').Append(FmtLrcMs(lineStart.Value)).Append(']');
                    long lastWs = lineStart.Value;
                    long? lastEnd = null;
                    for (int wi = 0; wi < timedWords.Count; wi++)
                    {
                        YamlWordEntry w = timedWords[wi];
                        lastWs = w.StartMs.Value;
                        lastEnd = w.EndMs;
                        sb.Append('<').Append(FmtLrcMs(w.StartMs.Value)).Append('>');
                        if (wi + 1 < timedWords.Count)
                        {
                            sb.Append(w.Text);
                            if (!char.IsWhiteSpace(w.Text[w.Text.Length - 1])) sb.Append(' ');
                        }
                        else
                        {
                            sb.Append(w.Text.TrimEnd());
                        }
                    }
                    long? endMs = line.EndMs.HasValue ? line.EndMs : lastEnd;
                    if (endMs.HasValue && endMs.Value > lastWs)
                    {
                        sb.Append('<').Append(FmtLrcMs(endMs.Value)).Append('>');
                    }
                    outLines.Add(sb.ToString());
                }
                else if (!string.IsNullOrWhiteSpace(line.Text))
                {
                    outLines.Add("[" + FmtLrcMs(lineStart.Value) + "]" + line.Text.Trim());
                }
            }

            return (outLines.Count > 0 && hasAnyWordTag) ? string.Join("\n", outLines.ToArray()) : null;
        }

        private static string XmlUnescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">")
                .Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&#39;", "'");
        }

        private static string ExtractXmlAttr(string attrs, string key)
        {
            if (string.IsNullOrEmpty(attrs)) return null;
            Match m = Regex.Match(attrs, @"(?:^|\s)" + Regex.Escape(key) + @"\s*=\s*(['""])(.*?)\1");
            return m.Success ? XmlUnescape(m.Groups[2].Value) : null;
        }

        private static long? ParseTtmlTime(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string t = raw.Trim().TrimEnd('s').Trim();
            if (t.Length == 0) return null;
            string[] parts = t.Split(':');
            double totalSec;
            double p0, p1, p2;
            if (parts.Length == 1)
            {
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out p0)) return null;
                totalSec = p0;
            }
            else if (parts.Length == 2)
            {
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out p0)
                    || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out p1)) return null;
                totalSec = p0 * 60.0 + p1;
            }
            else if (parts.Length == 3)
            {
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out p0)
                    || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out p1)
                    || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out p2)) return null;
                totalSec = p0 * 3600.0 + p1 * 60.0 + p2;
            }
            else return null;
            if (double.IsNaN(totalSec) || double.IsInfinity(totalSec) || totalSec < 0) return null;
            return (long)Math.Round(totalSec * 1000.0);
        }

        private sealed class TtmlSpanEntry
        {
            public long BeginMs;
            public long? EndMs;
            public string Text;
            public bool TrailingSpace;
        }

        public static string ParseTtmlToElrc(string ttml)
        {
            if (string.IsNullOrWhiteSpace(ttml)) return null;
            var outLines = new List<string>();
            bool hasWordSpans = false;
            MatchCollection pMatches = Regex.Matches(ttml, @"<p(?:\s+([^>]*))?>([\s\S]*?)</p>", RegexOptions.IgnoreCase);
            foreach (Match pm in pMatches)
            {
                string pAttrs = pm.Groups[1].Value;
                string inner = pm.Groups[2].Value;
                long? pBegin = ParseTtmlTime(ExtractXmlAttr(pAttrs, "begin"));
                long? pEnd = ParseTtmlTime(ExtractXmlAttr(pAttrs, "end"));

                var spans = new List<TtmlSpanEntry>();
                int sc = 0;
                MatchCollection spMatches = Regex.Matches(inner, @"<span\s+([^>]*)>([\s\S]*?)</span>", RegexOptions.IgnoreCase);
                foreach (Match sm in spMatches)
                {
                    string between = inner.Substring(sc, sm.Index - sc);
                    if (spans.Count > 0 && !string.IsNullOrEmpty(between))
                    {
                        for (int bi = 0; bi < between.Length; bi++)
                        {
                            if (char.IsWhiteSpace(between[bi])) { spans[spans.Count - 1].TrailingSpace = true; break; }
                        }
                    }
                    sc = sm.Index + sm.Length;
                    string spAttrs = sm.Groups[1].Value;
                    if (spAttrs.IndexOf("x-bg", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    long? sBegin = ParseTtmlTime(ExtractXmlAttr(spAttrs, "begin"));
                    if (!sBegin.HasValue) continue;
                    long? sEnd = ParseTtmlTime(ExtractXmlAttr(spAttrs, "end"));
                    string rawText = XmlUnescape(Regex.Replace(sm.Groups[2].Value, @"<[^>]+>", ""));
                    if (string.IsNullOrWhiteSpace(rawText))
                    {
                        if (spans.Count > 0) spans[spans.Count - 1].TrailingSpace = true;
                        continue;
                    }
                    bool tailSp = char.IsWhiteSpace(rawText[rawText.Length - 1]);
                    spans.Add(new TtmlSpanEntry { BeginMs = sBegin.Value, EndMs = sEnd, Text = rawText.TrimStart(), TrailingSpace = tailSp });
                }

                if (spans.Count >= 2)
                {
                    hasWordSpans = true;
                    long lineStart = pBegin.HasValue ? pBegin.Value : spans[0].BeginMs;
                    var sb = new StringBuilder();
                    sb.Append('[').Append(FmtLrcMs(lineStart)).Append(']');
                    long lastStart = lineStart;
                    long? lastEnd = null;
                    for (int si = 0; si < spans.Count; si++)
                    {
                        TtmlSpanEntry sp = spans[si];
                        lastStart = sp.BeginMs;
                        lastEnd = sp.EndMs;
                        sb.Append('<').Append(FmtLrcMs(sp.BeginMs)).Append('>');
                        string core = sp.Text.TrimEnd();
                        sb.Append(core);
                        if (si + 1 < spans.Count && (sp.TrailingSpace || !core.EndsWith("-", StringComparison.Ordinal)))
                        {
                            sb.Append(' ');
                        }
                    }
                    long? endMs = pEnd.HasValue ? pEnd : lastEnd;
                    if (endMs.HasValue && endMs.Value > lastStart)
                    {
                        sb.Append('<').Append(FmtLrcMs(endMs.Value)).Append('>');
                    }
                    outLines.Add(sb.ToString());
                }
                else if (pBegin.HasValue)
                {
                    string plainLine = XmlUnescape(Regex.Replace(inner, @"<[^>]+>", "")).Trim();
                    if (!string.IsNullOrEmpty(plainLine))
                    {
                        string lineStr = "[" + FmtLrcMs(pBegin.Value) + "]" + plainLine;
                        if (pEnd.HasValue && pEnd.Value > pBegin.Value)
                        {
                            lineStr += "<" + FmtLrcMs(pEnd.Value) + ">";
                        }
                        outLines.Add(lineStr);
                    }
                }
            }

            return (outLines.Count > 0 && hasWordSpans) ? string.Join("\n", outLines.ToArray()) : null;
        }

        private static string FetchBoiduTtml(string artist, string title)
        {
            if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title)) return null;
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                string url = "https://lyrics-api.boidu.dev/getLyrics?a=" + Uri.EscapeDataString(artist.Trim())
                    + "&s=" + Uri.EscapeDataString(title.Trim());
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "SoundCloudDesktop/1.0";
                req.Timeout = 6000;
                req.ReadWriteTimeout = 6000;
                if (BypassProxy.IsBypassEnabled && !string.IsNullOrEmpty(BypassProxy.ActiveProxyUrl))
                {
                    req.Proxy = new WebProxy(BypassProxy.ActiveProxyUrl);
                }
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return null;
                    using (var sr = new System.IO.StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string json = sr.ReadToEnd();
                        var root = LyricsQueryHelper.Json.DeserializeObject(json) as Dictionary<string, object>;
                        string ttml = (root != null && root.ContainsKey("ttml")) ? root["ttml"] as string : null;
                        return ParseTtmlToElrc(ttml);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static double ScoreEntry(Dictionary<string, object> d, string reqArtist, string reqTitle, double duration)
        {
            if (d == null) return double.NegativeInfinity;
            string synced = d.ContainsKey("syncedLyrics") ? d["syncedLyrics"] as string : null;
            string plain = d.ContainsKey("plainLyrics") ? d["plainLyrics"] as string : null;
            bool hasSynced = !string.IsNullOrWhiteSpace(synced);
            bool hasPlain = !string.IsNullOrWhiteSpace(plain);
            if (!hasSynced && !hasPlain) return double.NegativeInfinity;

            double sc = hasSynced ? 100.0 : 50.0;
            if (HasWordSyncEntry(d)) sc += 250.0;

            if (duration > 0 && d.ContainsKey("duration") && d["duration"] != null)
            {
                try
                {
                    sc -= Math.Min(60.0, Math.Abs(Convert.ToDouble(d["duration"], CultureInfo.InvariantCulture) - duration));
                }
                catch { }
            }

            string candArtist = d.ContainsKey("artistName") ? (d["artistName"] as string ?? "") : "";
            string candTitle = d.ContainsKey("trackName") ? (d["trackName"] as string ?? "") : "";
            string candAlbum = d.ContainsKey("albumName") ? (d["albumName"] as string ?? "") : "";

            if (!string.IsNullOrWhiteSpace(reqArtist))
            {
                double aOv = TokenOverlap(reqArtist, candArtist);
                if (aOv <= 0.001) sc -= 120.0;
                else if (aOv >= 0.99) sc += 45.0;
                else sc += 35.0 * aOv;
            }

            if (!string.IsNullOrWhiteSpace(reqTitle))
            {
                double tOv = TokenOverlap(reqTitle, candTitle);
                if (tOv <= 0.001) sc -= 50.0;
                else if (tOv >= 0.99) sc += 35.0;
                else sc += 25.0 * tOv;
            }

            string reqTitleLower = (reqTitle ?? "").ToLowerInvariant();
            string lyricsText = hasSynced ? synced : plain;
            string lyrHeader = lyricsText.Length > 400 ? lyricsText.Substring(0, 400) : lyricsText;
            if (ContainsMarkerNotInRequest(candTitle, reqTitleLower)
                || ContainsMarkerNotInRequest(candAlbum, reqTitleLower)
                || ContainsMarkerNotInRequest(lyrHeader, reqTitleLower))
            {
                sc -= 220.0;
            }

            if (hasSynced && IsDualLanguageLrc(synced))
            {
                sc -= 120.0;
            }

            ScriptKind reqScript = DetectDominantScript((reqArtist ?? "") + " " + (reqTitle ?? ""));
            string cleanLyr = Regex.Replace(lyricsText, @"[\[<]\d+:\d+(?:[.:]\d+)?[\]>]", " ");
            ScriptKind lyrScript = DetectDominantScript(cleanLyr);
            if (reqScript != ScriptKind.None && lyrScript != ScriptKind.None)
            {
                sc += (reqScript == lyrScript) ? 80.0 : -95.0;
            }

            return sc;
        }

        private static Dictionary<string, object> TryEndpoint(string url, bool isArray, string artist, string title, double duration)
        {
            try
            {
                object o = LyricsQueryHelper.Json.DeserializeObject(LyricsQueryHelper.HttpGet(url));
                if (!isArray)
                {
                    var single = o as Dictionary<string, object>;
                    if (single == null) return null;
                    return ScoreEntry(single, artist, title, duration) >= 10.0 ? single : null;
                }
                object[] arr = LyricsQueryHelper.AsArray(o);
                if (arr == null) return null;

                Dictionary<string, object> best = null;
                double bestScore = 10.0;
                foreach (object it in arr)
                {
                    var d = it as Dictionary<string, object>;
                    double sc = ScoreEntry(d, artist, title, duration);
                    if (sc >= bestScore)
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
            string usedArtist = artist;
            string usedTitle = title;

            foreach (var c in cands)
            {
                string url = "https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(c[0]) + "&track_name=" + Uri.EscapeDataString(c[1]);
                if (duration > 0) url += "&duration=" + (int)Math.Round(duration);
                r = TryEndpoint(url, false, c[0], c[1], duration);
                if (r == null)
                {
                    r = TryEndpoint("https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(c[0]) + "&track_name=" + Uri.EscapeDataString(c[1]), false, c[0], c[1], duration);
                }
                if (r != null && !HasWordSyncEntry(r) && !string.IsNullOrEmpty(c[0]) && !string.IsNullOrEmpty(c[1]))
                {
                    var searchCand = TryEndpoint(
                        "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(c[1]) + "&artist_name=" + Uri.EscapeDataString(c[0]),
                        true, c[0], c[1], duration);
                    if (searchCand != null && ScoreEntry(searchCand, c[0], c[1], duration) > ScoreEntry(r, c[0], c[1], duration))
                    {
                        r = searchCand;
                    }
                }
                if (r != null && ((r.ContainsKey("syncedLyrics") && r["syncedLyrics"] != null) || (r.ContainsKey("plainLyrics") && r["plainLyrics"] != null)))
                {
                    usedArtist = c[0];
                    usedTitle = c[1];
                    break;
                }
                r = null;
            }

            if (r == null)
            {
                foreach (var c in cands)
                {
                    string q = string.IsNullOrEmpty(c[0]) ? c[1] : (c[0] + " " + c[1]);
                    r = TryEndpoint("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q), true, c[0], c[1], duration);
                    if (r != null) { usedArtist = c[0]; usedTitle = c[1]; break; }
                    r = TryEndpoint("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(c[1]), true, c[0], c[1], duration);
                    if (r != null) { usedArtist = c[0]; usedTitle = c[1]; break; }
                }
            }

            string synced = r != null && r.ContainsKey("syncedLyrics") ? r["syncedLyrics"] as string : null;
            string plain = r != null && r.ContainsKey("plainLyrics") ? r["plainLyrics"] as string : null;
            string sourceName = DisplayName;

            if (r != null)
            {
                bool hasWs = false;
                try { hasWs = r.ContainsKey("hasWordSync") && r["hasWordSync"] != null && Convert.ToBoolean(r["hasWordSync"]); } catch { }
                if (hasWs)
                {
                    string lf = r.ContainsKey("lyricsfile") ? r["lyricsfile"] as string : null;
                    string elrc = ParseLyricsFileToElrc(lf);
                    if (!string.IsNullOrWhiteSpace(elrc))
                    {
                        synced = elrc;
                        sourceName = "LRCLIB WordSync";
                    }
                }
                if (sourceName == DisplayName && !string.IsNullOrEmpty(synced) && synced.IndexOf('<') >= 0 && synced.IndexOf('>') >= 0)
                {
                    sourceName = "LRCLIB WordSync";
                }
            }

            if (sourceName != "LRCLIB WordSync" && !string.IsNullOrWhiteSpace(usedArtist) && !string.IsNullOrWhiteSpace(usedTitle))
            {
                string ttmlElrc = FetchBoiduTtml(usedArtist, usedTitle);
                if (!string.IsNullOrWhiteSpace(ttmlElrc))
                {
                    ScriptKind reqScript = DetectDominantScript((usedArtist ?? "") + " " + (usedTitle ?? ""));
                    string cleanTtml = Regex.Replace(ttmlElrc, @"[\[<]\d+:\d+(?:[.:]\d+)?[\]>]", " ");
                    ScriptKind ttmlScript = DetectDominantScript(cleanTtml);
                    if (reqScript == ScriptKind.None || ttmlScript == ScriptKind.None || reqScript == ttmlScript)
                    {
                        synced = ttmlElrc;
                        sourceName = "Apple TTML";
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain)) return null;

            return new LyricsResult
            {
                Found = true,
                Synced = string.IsNullOrWhiteSpace(synced) ? null : synced,
                Plain = string.IsNullOrWhiteSpace(plain) ? null : plain,
                Source = sourceName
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
    var savedOffset = 0;
    try { savedOffset = Math.max(-10, Math.min(10, Math.round((parseFloat(localStorage.getItem('aw_lyrics_offset') || '0') || 0) * 10) / 10)); } catch (_) {}
    var S = { on: false, pageOn: false, key: '', autoKey: '', manual: null, source: '', lines: null, plain: null, hasWordSync: false, state: 'idle', idx: -2, wIdx: -2, base: 0, t0: 0, pausedDt: 0, lastTxt: '', lastPos: 0, justSeeked: false, playing: false, lastToggle: 0, raf: 0, searchOpen: false, lastArt: '', syncOffset: savedOffset, activeAudio: null, audioEls: [], msState: null, timeObs: null, timeObsEl: null, popKey: '', lastPopPlay: null, mil50: false, mil85: false, lastPopIdx: -1, lastPopTs: 0, lastFlipBucket: -1, vibeMode: 0, uiPlaying: null, uiClock: '', uiTitle: '', uiArtist: '', uiIslT: '', uiEl: '', uiRm: '', uiPct: -1, uiSeekPct: '' };
    window.__scLyrics = S;

    function registerAudio(el) {
        if (!el) return;
        try {
            if (S.audioEls.indexOf(el) === -1) S.audioEls.push(el);
            S.activeAudio = el;
            if (!el.__scSeekHooked && typeof el.addEventListener === 'function') {
                el.__scSeekHooked = true;
                el.addEventListener('seeked', function () {
                    if (isFinite(el.currentTime)) {
                        S.base = el.currentTime;
                        S.t0 = performance.now();
                        S.pausedDt = 0;
                        S.lastPos = el.currentTime;
                        S.justSeeked = true;
                    }
                }, true);
            }
        } catch (_) {}
    }

    if (!window.__scLyrAudioHooked && window.HTMLMediaElement && HTMLMediaElement.prototype) {
        window.__scLyrAudioHooked = true;
        var origAudioPlay = HTMLMediaElement.prototype.play;
        HTMLMediaElement.prototype.play = function () {
            try {
                if (this && (this.tagName === 'AUDIO' || this.tagName === 'VIDEO')) registerAudio(this);
            } catch (_) {}
            return origAudioPlay.apply(this, arguments);
        };
    }
    if (!window.__scLyrCreateElHooked && document && document.createElement) {
        window.__scLyrCreateElHooked = true;
        var origCreateEl = document.createElement.bind(document);
        document.createElement = function (tag) {
            var el = origCreateEl.apply(document, arguments);
            try {
                var tn = String(tag || '').toLowerCase();
                if (tn === 'audio' || tn === 'video') registerAudio(el);
            } catch (_) {}
            return el;
        };
    }
    if (typeof window.Audio === 'function' && !window.Audio.__scAudioHooked) {
        var OrigAudio = window.Audio;
        var WrappedAudio = function () {
            var inst = new OrigAudio(arguments.length ? arguments[0] : undefined);
            registerAudio(inst);
            return inst;
        };
        WrappedAudio.prototype = OrigAudio.prototype;
        WrappedAudio.__scAudioHooked = true;
        try { window.Audio = WrappedAudio; } catch (_) {}
    }
    try {
        if (navigator.mediaSession && typeof navigator.mediaSession.setPositionState === 'function' && !navigator.mediaSession.__scPosHooked) {
            navigator.mediaSession.__scPosHooked = true;
            var origSetPos = navigator.mediaSession.setPositionState.bind(navigator.mediaSession);
            navigator.mediaSession.setPositionState = function (st) {
                try {
                    if (st && typeof st.position === 'number' && isFinite(st.position)) {
                        var now = performance.now();
                        var dur = (typeof st.duration === 'number' && isFinite(st.duration)) ? st.duration : 0;
                        var rate = (typeof st.playbackRate === 'number' && isFinite(st.playbackRate) && st.playbackRate > 0) ? st.playbackRate : 1;
                        S.msState = { pos: st.position, dur: dur, rate: rate, ts: now };
                        if (Math.abs(st.position - S.lastPos) > 0.6) {
                            S.justSeeked = true;
                            S.base = st.position;
                            S.t0 = now;
                            S.pausedDt = 0;
                            S.lastPos = st.position;
                        }
                    }
                } catch (_) {}
                return origSetPos(st);
            };
        }
    } catch (_) {}

    function upscaleArt(u) {
        if (!u) return '';
        return u.replace(/-(?:large|t200x200|t120x120|t50x50|badge|small|tiny)(\.[a-z0-9]+(?:\?.*)?)$/i, '-t500x500$1');
    }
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
    function fmtTc(s) {
        if (isNaN(s) || s < 0) return '00:00:00';
        var m = Math.floor(s / 60);
        var sec = Math.floor(s % 60);
        var cs = Math.floor((s % 1) * 100);
        return (m < 10 ? '0' : '') + m + ':' + (sec < 10 ? '0' : '') + sec + ':' + (cs < 10 ? '0' : '') + cs;
    }
    function getArtwork() {
        if (navigator.mediaSession && navigator.mediaSession.metadata && navigator.mediaSession.metadata.artwork && navigator.mediaSession.metadata.artwork.length) {
            var a = navigator.mediaSession.metadata.artwork;
            return upscaleArt(a[a.length - 1].src || '');
        }
        var img = $('.playbackSoundBadge img');
        if (img && img.src) return upscaleArt(img.src);
        var sp = $('.playbackSoundBadge .sc-artwork');
        if (sp) {
            var bg = (sp.style && sp.style.backgroundImage) || window.getComputedStyle(sp).backgroundImage || '';
            var m = bg.match(/url\(['\x22]?([^'\x22]+)['\x22]?\)/);
            if (m) return upscaleArt(m[1]);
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
    function ensureTimeObserver() {
        var el = $('.playbackTimeline__timePassed span[aria-hidden]') || $('.playbackTimeline__timePassed');
        if (!el || el === S.timeObsEl || typeof MutationObserver !== 'function') return;
        if (S.timeObs) { try { S.timeObs.disconnect(); } catch (_) {} }
        S.timeObsEl = el;
        S.timeObs = new MutationObserver(function () {
            var txt = el.textContent || '';
            var sec = parseT(txt);
            if (!isNaN(sec) && txt !== S.lastTxt) {
                S.lastTxt = txt;
                S.base = sec;
                S.t0 = performance.now();
                S.pausedDt = 0;
            }
        });
        try { S.timeObs.observe(el, { characterData: true, childList: true, subtree: true }); } catch (_) {}
    }
    function getActiveAudioPos(dur) {
        var list = [];
        if (S.activeAudio) list.push(S.activeAudio);
        for (var k = 0; k < S.audioEls.length; k++) {
            if (list.indexOf(S.audioEls[k]) === -1) list.push(S.audioEls[k]);
        }
        var domAudios = document.querySelectorAll('audio,video');
        for (var j = 0; j < domAudios.length; j++) {
            if (list.indexOf(domAudios[j]) === -1) list.push(domAudios[j]);
        }
        for (var i = 0; i < list.length; i++) {
            var a = list[i];
            if (!a || a.paused || !isFinite(a.currentTime)) continue;
            if (!(a.currentTime > 0 || a.readyState >= 2)) continue;
            var finDur = (isFinite(a.duration) && a.duration > 0) ? a.duration : 0;
            if (finDur > 0 && !isNaN(dur) && dur > 0 && Math.abs(finDur - dur) > 8) continue;
            S.activeAudio = a;
            return a.currentTime;
        }
        if (S.msState && S.playing) {
            var age = performance.now() - S.msState.ts;
            if (age >= 0 && age < 15000 && (isNaN(dur) || dur <= 0 || !S.msState.dur || Math.abs(S.msState.dur - dur) < 8)) {
                return S.msState.pos + (age / 1000) * (S.msState.rate || 1);
            }
        }
        return NaN;
    }
    function getProgressBarPos(dur) {
        if (isNaN(dur) || dur <= 0) return NaN;
        var wrap = $('.playbackTimeline__progressWrapper');
        var bar = $('.playbackTimeline__progressBar');
        if (!wrap || !bar) return NaN;
        var wStyle = bar.style && bar.style.width ? bar.style.width : '';
        if (wStyle.indexOf('%') !== -1) {
            var pct = parseFloat(wStyle);
            if (!isNaN(pct) && pct >= 0 && pct <= 100) return (pct / 100) * dur;
        }
        var wr = wrap.getBoundingClientRect(), br = bar.getBoundingClientRect();
        if (wr && br && wr.width > 0 && br.width >= 0) {
            return Math.max(0, Math.min(dur, (br.width / wr.width) * dur));
        }
        return NaN;
    }
    function pos() {
        ensureTimeObserver();
        var now = performance.now();
        var el = $('.playbackTimeline__timePassed span[aria-hidden]') || $('.playbackTimeline__timePassed');
        var txt = el ? el.textContent : '';
        var sec = parseT(txt);
        var pb = $('.playControl');
        var wasPlaying = S.playing;
        S.playing = !!(pb && pb.classList.contains('playing'));
        var dEl = $('.playbackTimeline__duration span[aria-hidden]') || $('.playbackTimeline__duration');
        var dur = dEl ? parseT((dEl.textContent || '').trim()) : NaN;
        var audioSec = getActiveAudioPos(dur);
        var est;
        if (!isNaN(audioSec)) {
            S.base = audioSec;
            S.t0 = now;
            S.pausedDt = 0;
            if (!isNaN(sec)) S.lastTxt = txt;
            est = audioSec;
        } else {
            if (txt !== S.lastTxt && !isNaN(sec)) {
                S.lastTxt = txt; S.base = sec; S.t0 = now; S.pausedDt = 0;
            } else if (wasPlaying && !S.playing) {
                S.pausedDt = Math.min(1, Math.max(0, (now - S.t0) / 1000));
            } else if (!wasPlaying && S.playing) {
                S.t0 = now - (S.pausedDt || 0) * 1000;
            }
            var dt = S.playing ? Math.min(1.05, Math.max(0, (now - S.t0) / 1000)) : (S.pausedDt || 0);
            est = S.base + dt;
            var barSec = getProgressBarPos(dur);
            if (!isNaN(barSec) && (isNaN(sec) || Math.abs(barSec - est) > 1.2)) {
                est = barSec;
            }
        }
        if (S.playing && !S.justSeeked && est < S.lastPos && (S.lastPos - est) < 1.2) {
            est = S.lastPos;
        }
        S.justSeeked = false;
        S.lastPos = est;
        return est;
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
        '@keyframes scEqBar{0%,100%{transform:scaleY(.35)}50%{transform:scaleY(1)}}' +
        '@keyframes scStripeSlide{0%{transform:translate3d(0,0,0)}100%{transform:translate3d(22.6274px,0,0)}}' +
        '@keyframes scPulseDot{0%,100%{opacity:1;transform:scale(1)}50%{opacity:.55;transform:scale(.82)}}' +
        '@keyframes scPopIn{0%{opacity:0;transform:translate3d(0,-22px,0) scale(.92)}100%{opacity:1;transform:translate3d(0,0,0) scale(1)}}' +
        '@keyframes scPopOut{0%{opacity:1;transform:translate3d(0,0,0) scale(1)}100%{opacity:0;transform:translate3d(0,-14px,0) scale(.95)}}' +
        '@keyframes scPopBar{0%{transform:scaleX(1)}100%{transform:scaleX(0)}}' +
        '@keyframes scCardFlip{0%{opacity:.42;transform:perspective(900px) rotateX(-12deg) rotateZ(-2deg) translate3d(0,10px,0) scale(.96)}100%{opacity:1;transform:perspective(900px) rotateX(0) rotateZ(0) translate3d(0,0,0) scale(1)}}' +
        '@keyframes scIslandPulse{0%{transform:scale(1)}45%{transform:scale(1.06,1.04);border-color:rgb(var(--sc-glow));box-shadow:0 10px 32px rgba(var(--sc-glow),.38)}100%{transform:scale(1)}}' +
        '@keyframes scSparkle{0%{opacity:0;transform:translate3d(0,2px,0) scale(.5)}25%{opacity:1;transform:translate3d(var(--sx,0px),-6px,0) scale(1.05)}100%{opacity:0;transform:translate3d(var(--sx,0px),-18px,0) scale(.65)}}' +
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
        '#sc-lyr .w,#sc-lyr-page .w{position:relative;display:inline-block;will-change:transform,opacity;transition:color .14s ease,opacity .14s ease,transform .16s cubic-bezier(.22,1,.36,1),filter .16s ease;transform-origin:center baseline}' +
        '#sc-lyr .l.cur .w{opacity:.42}' +
        '#sc-lyr .l.cur .w.done{color:var(--sc-accent,#ff5500);opacity:.88}' +
        '#sc-lyr .l.cur .w.now{opacity:1;color:var(--sc-accent,#ff5500);background-image:linear-gradient(90deg,var(--sc-accent,#ff5500) calc(var(--wp,0%) - 14%),#ffffff var(--wp,0%),rgba(255,255,255,.42) calc(var(--wp,0%) + 16%));-webkit-background-clip:text;background-clip:text;-webkit-text-fill-color:transparent;transform:translate3d(0,-1.5px,0) scale(1.045);filter:drop-shadow(0 0 10px rgba(var(--sc-accent-rgb,255,85,0),.48))}' +
        '#sc-lyr .p{font-size:15px;font-weight:500;opacity:.88;white-space:pre-wrap;line-height:1.6}' +
        '#sc-lyr .m{position:absolute;inset:40px 0 0 0;display:flex;align-items:center;justify-content:center;color:var(--sc-muted,rgba(255,255,255,.65));font-size:15px;pointer-events:none}' +
        '#sc-lyr .h .pg{cursor:pointer;font-size:11px;font-weight:600;line-height:1;padding:4px 8px;border-radius:10px;border:1px solid var(--sc-border,rgba(255,255,255,.18));background:var(--sc-surface-2,rgba(255,255,255,.06));color:var(--sc-text,#fff);flex-shrink:0;white-space:nowrap}' +
        '#sc-lyr .h .pg:hover{border-color:var(--sc-accent,#ff5500);color:var(--sc-accent,#ff5500)}' +
        '#sc-lyr-page{--sc-glow:var(--sc-accent-rgb,255,85,0);position:fixed;inset:0;width:100vw;height:100vh;z-index:2147483647;display:none;flex-direction:column;box-sizing:border-box;background:var(--sc-bg,#09090d);color:var(--sc-text,#fff);font-family:Segoe UI,-apple-system,Arial,sans-serif;overflow:hidden}' +
        '#sc-lyr-page.on{display:flex}' +
        '#sc-lyr-page .bg{position:absolute;inset:-44px;background-position:center;background-size:cover;filter:blur(54px) saturate(1.45) brightness(.44);transform:scale(1.12);transition:background-image .6s ease;pointer-events:none;z-index:0}' +
        '#sc-lyr-page .tint{position:absolute;inset:0;background:radial-gradient(ellipse at 18% 22%,rgba(var(--sc-glow),.28),transparent 54%),radial-gradient(ellipse at 82% 76%,rgba(var(--sc-glow),.18),transparent 58%),linear-gradient(180deg,rgba(var(--sc-bg-rgb,18,18,18),.45),rgba(var(--sc-bg-rgb,18,18,18),.84));transition:background .6s ease;pointer-events:none;z-index:0}' +
        '#sc-lyr-page .top{position:relative;z-index:2;display:grid;grid-template-columns:1fr auto 1fr;align-items:center;gap:12px;padding:14px 28px 10px}' +
        '#sc-lyr-page .tl,#sc-lyr-page .tr{display:flex;align-items:center;gap:8px;min-width:0}' +
        '#sc-lyr-page .tr{justify-content:flex-end}' +
        '#sc-lyr-page .clk{font:600 13px Consolas,monospace;letter-spacing:.4px;color:rgba(255,255,255,.78);padding:0 6px}' +
        '#sc-lyr-page .isl{display:inline-flex;align-items:center;gap:10px;background:#050507;border:1px solid rgba(255,255,255,.12);border-radius:999px;padding:5px 12px 5px 6px;box-shadow:0 10px 30px rgba(0,0,0,.55);max-width:min(360px,46vw);cursor:pointer;transition:transform .2s ease,border-color .2s ease}' +
        '#sc-lyr-page .isl:hover{transform:scale(1.02);border-color:rgba(var(--sc-glow),.55)}' +
        '#sc-lyr-page .isl.pulse{animation:scIslandPulse .52s cubic-bezier(.22,1.28,.36,1)}' +
        '#sc-lyr-page .isl-art{width:26px;height:26px;border-radius:50%;background:#1e1e26 center/cover no-repeat;flex-shrink:0;display:flex;align-items:center;justify-content:center;font-size:12px}' +
        '#sc-lyr-page .isl-t{font-size:12px;font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;color:#f4f4f6}' +
        '#sc-lyr-page .isl-eq{display:flex;align-items:flex-end;gap:2px;height:12px;flex-shrink:0}' +
        '#sc-lyr-page .isl-eq i{display:block;width:2.5px;height:100%;border-radius:2px;background:rgb(var(--sc-glow));transform-origin:bottom;animation:scEqBar .75s ease-in-out infinite}' +
        '#sc-lyr-page .isl-eq i:nth-child(2){animation-delay:.22s}' +
        '#sc-lyr-page .isl-eq i:nth-child(3){animation-delay:.44s}' +
        '#sc-lyr-page .isl-eq.paused i{animation-play-state:paused;transform:scaleY(.3)}' +
        '#sc-lyr-page .isl-on{font-size:9px;font-weight:800;letter-spacing:.6px;padding:2px 6px;border-radius:999px;background:rgba(46,213,115,.16);color:#4ade80;border:1px solid rgba(74,222,128,.35);flex-shrink:0}' +
        '#sc-lyr-page .pill{font-size:10px;font-weight:700;padding:4px 10px;border-radius:999px;background:rgba(var(--sc-glow),.22);color:#fff;border:1px solid rgba(var(--sc-glow),.55);letter-spacing:.4px;white-space:nowrap}' +
        '#sc-lyr-page .btn{font:600 12px Segoe UI,Arial,sans-serif;color:rgba(255,255,255,.92);background:rgba(255,255,255,.08);backdrop-filter:blur(12px);border:1px solid rgba(255,255,255,.14);border-radius:999px;padding:6px 12px;cursor:pointer;display:inline-flex;align-items:center;gap:6px;white-space:nowrap;transition:background .18s ease,border-color .18s ease}' +
        '#sc-lyr-page .btn:hover{background:rgba(255,255,255,.16);border-color:rgba(var(--sc-glow),.65)}' +
        '#sc-lyr-page .main{position:relative;z-index:2;flex:1;display:grid;grid-template-columns:minmax(310px,380px) minmax(0,1fr);gap:30px;padding:14px 40px 30px;width:100%;margin:0 auto;box-sizing:border-box;min-height:0;overflow:hidden}' +
        '#sc-lyr-page .hero{display:flex;flex-direction:column;gap:14px;min-height:0;overflow-y:auto;scrollbar-width:none}' +
        '#sc-lyr-page .hero::-webkit-scrollbar{display:none}' +
        '#sc-lyr-page .card{background:rgba(var(--sc-bg-rgb,18,18,18),.62);backdrop-filter:blur(26px) saturate(1.3);border:1px solid var(--sc-border,rgba(255,255,255,.13));border-radius:22px;padding:18px;box-shadow:0 16px 40px rgba(0,0,0,.38);box-sizing:border-box}' +
        '#sc-lyr-page .now-hd{display:flex;justify-content:space-between;align-items:center;margin-bottom:12px;font-size:11px;font-weight:700;letter-spacing:.4px}' +
        '#sc-lyr-page .now-badge{display:inline-flex;align-items:center;gap:6px;color:rgba(255,255,255,.88);background:rgba(255,255,255,.07);padding:3px 9px;border-radius:999px}' +
        '#sc-lyr-page .now-dot{width:7px;height:7px;border-radius:50%;background:#4ade80;box-shadow:0 0 8px #4ade80;animation:scPulseDot 1.6s ease-in-out infinite}' +
        '#sc-lyr-page .now-dot.paused{background:#94a3b8;box-shadow:none;animation:none}' +
        '#sc-lyr-page .meta-tag{font-size:10px;color:rgba(255,255,255,.45);letter-spacing:.7px}' +
        '#sc-lyr-page .art-row{display:flex;gap:14px;align-items:center}' +
        '#sc-lyr-page .art{width:88px;height:88px;border-radius:14px;flex-shrink:0;background:rgba(255,255,255,.06) center/cover no-repeat;border:1px solid rgba(255,255,255,.16);box-shadow:0 10px 24px rgba(0,0,0,.45);display:flex;align-items:center;justify-content:center;font-size:28px;color:rgba(255,255,255,.35)}' +
        '#sc-lyr-page .meta{min-width:0;flex:1}' +
        '#sc-lyr-page .tt{font-size:17px;font-weight:800;line-height:1.25;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}' +
        '#sc-lyr-page .ar{font-size:13px;color:rgba(255,255,255,.68);margin-top:4px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}' +
        '#sc-lyr-page .tc{margin-top:6px;font:700 12px Consolas,monospace;letter-spacing:.8px;color:rgb(var(--sc-glow))}' +
        '#sc-lyr-page .seek{position:relative;height:6px;border-radius:999px;background:rgba(255,255,255,.14);margin:14px 0 6px;cursor:pointer;overflow:hidden}' +
        '#sc-lyr-page .seek-f{height:100%;width:0%;border-radius:999px;background:linear-gradient(90deg,rgba(var(--sc-glow),.75),#fff)}' +
        '#sc-lyr-page .tm-row{display:flex;justify-content:space-between;font:600 11px Consolas,monospace;color:rgba(255,255,255,.55)}' +
        '#sc-lyr-page .ctrl{display:flex;justify-content:center;align-items:center;gap:18px;margin-top:12px}' +
        '#sc-lyr-page .cbtn{width:38px;height:38px;border-radius:50%;border:1px solid rgba(255,255,255,.14);background:rgba(255,255,255,.07);color:#fff;display:flex;align-items:center;justify-content:center;cursor:pointer;transition:transform .15s ease,background .15s ease}' +
        '#sc-lyr-page .cbtn svg{pointer-events:none}' +
        '#sc-lyr-page .cbtn:hover{background:rgba(255,255,255,.16);transform:scale(1.06)}' +
        '#sc-lyr-page .cbtn.pp{width:46px;height:46px;background:rgb(var(--sc-glow));border-color:transparent;box-shadow:0 6px 20px rgba(var(--sc-glow),.45)}' +
        '#sc-lyr-page .vibe{position:relative;overflow:hidden;background:radial-gradient(circle at 85% 20%,rgba(var(--sc-glow),.26),rgba(var(--sc-bg-rgb,18,18,18),.62) 65%)}' +
        '#sc-lyr-page .card.vibe.flip{animation:scCardFlip .52s cubic-bezier(.22,1,.36,1) both}' +
        '#sc-lyr-page .vibe-hd{display:flex;align-items:center;justify-content:space-between;gap:10px;margin-bottom:10px}' +
        '#sc-lyr-page .vibe-lbl{display:inline-flex;align-items:center;gap:6px;font-size:10px;font-weight:800;letter-spacing:.8px;color:rgba(255,255,255,.68);text-transform:uppercase}' +
        '#sc-lyr-page .vibe-dot{width:6px;height:6px;border-radius:50%;background:rgb(var(--sc-glow));box-shadow:0 0 8px rgba(var(--sc-glow),.8)}' +
        '#sc-lyr-page .vibe-cnt{font:700 11px Consolas,monospace;color:rgba(255,255,255,.65)}' +
        '#sc-lyr-page .vibe-stripe{position:relative;width:100%;height:8px;border-radius:999px;background:rgba(255,255,255,.08);overflow:hidden}' +
        '#sc-lyr-page .vibe-stripe-f{position:relative;height:100%;width:100%;border-radius:999px;overflow:hidden}' +
        '#sc-lyr-page .vibe-stripe-in{position:absolute;top:0;bottom:0;left:-48px;right:-48px;background:repeating-linear-gradient(-45deg,rgb(var(--sc-glow)) 0px 8px,rgba(0,0,0,.32) 8px 16px);will-change:transform;animation:scStripeSlide 1s linear infinite}' +
        '#sc-lyr-page .vibe-stripe-f.paused .vibe-stripe-in{animation-play-state:paused}' +
        '#sc-lyr-page .vibe-body{display:flex;align-items:center;gap:14px;margin-top:12px}' +
        '#sc-lyr-page .vibe-ico{width:44px;height:44px;border-radius:14px;flex-shrink:0;display:flex;align-items:center;justify-content:center;font-size:19px;background:rgba(var(--sc-glow),.20);border:1px solid rgba(var(--sc-glow),.45);color:rgb(var(--sc-glow));box-shadow:0 8px 20px rgba(var(--sc-glow),.24)}' +
        '#sc-lyr-page .vibe-mode-stripe .ring-wrap,#sc-lyr-page .vibe-mode-focus .ring-wrap{display:none}' +
        '#sc-lyr-page .vibe-mode-ring .vibe-ico{display:none}' +
        '#sc-lyr-page .vibe-mode-focus .vibe-ico{background:linear-gradient(135deg,rgba(var(--sc-glow),.38),rgba(var(--sc-glow),.14));color:#fff}' +
        '#sc-lyr-page .vibe-mode-stripe .vibe-cur{text-transform:uppercase;letter-spacing:.4px}' +
        '#sc-lyr-page .vibe-lines{flex:1;min-width:0}' +
        '#sc-lyr-page .ring-wrap{position:relative;width:54px;height:54px;flex-shrink:0;display:flex;align-items:center;justify-content:center}' +
        '#sc-lyr-page .ring-wrap svg{transform:rotate(-90deg)}' +
        '#sc-lyr-page .ring-pct{position:absolute;font:700 11px Consolas,monospace;color:#fff}' +
        '#sc-lyr-page .vibe-cur{font-size:14px;font-weight:700;line-height:1.35;color:#fff;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}' +
        '#sc-lyr-page .vibe-nxt{margin-top:4px;font-size:12px;line-height:1.35;color:rgba(255,255,255,.55);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}' +
        '#sc-lyr-page .ms{display:none;flex-direction:column;gap:8px}' +
        '#sc-lyr-page .ms.on{display:flex}' +
        '#sc-lyr-page .vibe-view.off{display:none}' +
        '#sc-lyr-page .ms label{font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:.5px;color:rgba(255,255,255,.65)}' +
        '#sc-lyr-page .ms input{width:100%;box-sizing:border-box;padding:8px 10px;border-radius:10px;border:1px solid rgba(255,255,255,.16);background:rgba(0,0,0,.35);color:#fff;font:13px Segoe UI,Arial,sans-serif}' +
        '#sc-lyr-page .ms-row{display:flex;gap:8px}' +
        '#sc-lyr-page .stage{position:relative;display:flex;flex-direction:column;min-width:0;min-height:0;background:rgba(var(--sc-bg-rgb,18,18,18),.42);border:1px solid var(--sc-border,rgba(255,255,255,.08));border-radius:24px;backdrop-filter:blur(18px);overflow:hidden}' +
        '#sc-lyr-page .stg-hd{display:flex;align-items:center;gap:10px;padding:14px 28px 10px;border-bottom:1px solid var(--sc-border,rgba(255,255,255,.06))}' +
        '#sc-lyr-page .stg-t{font-size:16px;font-weight:800;letter-spacing:.3px}' +
        '#sc-lyr-page .live-b{font-size:10px;font-weight:800;letter-spacing:.8px;padding:3px 8px;border-radius:999px;background:rgba(var(--sc-glow),.22);color:rgb(var(--sc-glow));border:1px solid rgba(var(--sc-glow),.45)}' +
        '#sc-lyr-page .sync-box{margin-left:auto;display:inline-flex;align-items:center;gap:4px;padding:3px 6px;border-radius:999px;background:rgba(255,255,255,.06);border:1px solid rgba(255,255,255,.12);font-size:11px}' +
        '#sc-lyr-page .sync-lbl{font-size:10px;font-weight:700;opacity:.65;padding:0 4px}' +
        '#sc-lyr-page .sync-b{width:22px;height:22px;border-radius:50%;border:0;background:rgba(255,255,255,.09);color:inherit;font:700 13px Consolas,monospace;cursor:pointer;display:inline-flex;align-items:center;justify-content:center;padding:0}' +
        '#sc-lyr-page .sync-b:hover{background:rgba(var(--sc-glow),.32)}' +
        '#sc-lyr-page .sync-v{font:700 11px Consolas,monospace;padding:2px 6px;cursor:pointer;border-radius:6px;min-width:42px;text-align:center}' +
        '#sc-lyr-page .sync-v:hover{background:rgba(255,255,255,.1)}' +
        '#sc-popups{position:absolute;top:14px;right:20px;z-index:20;display:flex;flex-direction:column;gap:10px;width:min(340px,86vw);pointer-events:none}' +
        '#sc-lyr-page .pop{position:relative;pointer-events:auto;overflow:hidden;border-radius:16px;padding:11px 13px 13px;background:rgba(var(--sc-bg-rgb,18,18,18),.84);backdrop-filter:blur(22px) saturate(1.4);border:1px solid rgba(var(--sc-glow),.42);box-shadow:0 16px 38px rgba(0,0,0,.45);color:var(--sc-text,#fff);display:flex;align-items:center;gap:11px;animation:scPopIn .38s cubic-bezier(.22,1.28,.36,1) both;will-change:transform,opacity}' +
        '#sc-lyr-page .pop.out{animation:scPopOut .24s ease forwards}' +
        '#sc-lyr-page .pop-ico{width:38px;height:38px;border-radius:11px;flex-shrink:0;background:rgba(var(--sc-glow),.22) center/cover no-repeat;border:1px solid rgba(var(--sc-glow),.45);box-shadow:0 6px 18px rgba(var(--sc-glow),.28);display:flex;align-items:center;justify-content:center;font-size:15px}' +
        '#sc-lyr-page .pop-tx{flex:1;min-width:0}' +
        '#sc-lyr-page .pop-top{display:flex;align-items:center;justify-content:space-between;gap:8px;margin-bottom:2px}' +
        '#sc-lyr-page .pop-tag{font-size:9px;font-weight:800;letter-spacing:.7px;text-transform:uppercase;color:rgb(var(--sc-glow))}' +
        '#sc-lyr-page .pop-ts{font-size:10px;opacity:.55}' +
        '#sc-lyr-page .pop-t{font-size:12px;font-weight:800;line-height:1.25;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}' +
        '#sc-lyr-page .pop-sub{font-size:11px;opacity:.75;margin-top:2px;line-height:1.3;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}' +
        '#sc-lyr-page .pop-act{font:700 11px Segoe UI,Arial,sans-serif;padding:5px 10px;border-radius:999px;border:0;background:rgb(var(--sc-glow));color:#fff;cursor:pointer;flex-shrink:0;white-space:nowrap}' +
        '#sc-lyr-page .pop-x{cursor:pointer;opacity:.65;font-size:15px;padding:2px 4px;flex-shrink:0;line-height:1}' +
        '#sc-lyr-page .pop-x:hover{opacity:1}' +
        '#sc-lyr-page .pop-bar{position:absolute;left:0;right:0;bottom:0;height:2.5px;background:rgb(var(--sc-glow));transform-origin:left center}' +
        '#sc-lyr-page .spk{position:absolute;pointer-events:none;font-size:11px;line-height:1;color:rgb(var(--sc-glow));-webkit-text-fill-color:rgb(var(--sc-glow));text-shadow:0 0 10px rgba(var(--sc-glow),.85);animation:scSparkle .65s ease-out forwards}' +
        '#sc-lyr-page .pb{position:relative;flex:1;overflow-y:auto;padding:28vh 9% 34vh 8%;scroll-behavior:smooth;scrollbar-width:none;-webkit-mask-image:linear-gradient(transparent,#000 14%,#000 84%,transparent)}' +
        '#sc-lyr-page .pb::-webkit-scrollbar{display:none}' +
        '#sc-lyr-page .l{font-size:clamp(24px,3.1vw,40px);font-weight:800;line-height:1.28;margin:20px 0;color:rgba(255,255,255,.36);filter:none;will-change:transform,opacity;transition:opacity .28s ease,transform .28s ease,filter .28s ease,color .28s ease;cursor:pointer;transform-origin:left center}' +
        '#sc-lyr-page .l:hover{color:rgba(255,255,255,.78);filter:none}' +
        '#sc-lyr-page .l.past{opacity:.28;filter:blur(1.2px)}' +
        '#sc-lyr-page .l.next{opacity:.56;filter:blur(.4px)}' +
        '#sc-lyr-page .l.cur{opacity:1;color:#fff;filter:none;transform:translate3d(0,0,0) scale(1.03)}' +
        '#sc-lyr-page .l.cur .w{opacity:.44;color:rgba(255,255,255,.55)}' +
        '#sc-lyr-page .l.cur .w.done{color:#fff;opacity:.98}' +
        '#sc-lyr-page .l.cur .w.now{opacity:1;color:#fff;background-image:linear-gradient(90deg,#ffffff calc(var(--wp,0%) - 14%),rgb(var(--sc-glow)) var(--wp,0%),rgba(255,255,255,.44) calc(var(--wp,0%) + 16%));-webkit-background-clip:text;background-clip:text;-webkit-text-fill-color:transparent;transform:translate3d(0,-2px,0) scale(1.045);filter:drop-shadow(0 0 16px rgba(var(--sc-glow),.62))}' +
        '#sc-lyr-page .p{font-size:19px;font-weight:500;line-height:1.8;white-space:pre-wrap;opacity:.92;max-width:740px}' +
        '#sc-lyr-page .pm{position:absolute;inset:56px 0 0 0;display:flex;align-items:center;justify-content:center;color:rgba(255,255,255,.65);font-size:18px;pointer-events:none}' +
        'html.sc-theme-light #sc-lyr-page{background:var(--sc-bg,#ffffff);color:var(--sc-text,#1a1a1d)}' +
        'html.sc-theme-light #sc-lyr-page .bg{filter:blur(54px) saturate(1.25) brightness(1.08);opacity:.34}' +
        'html.sc-theme-light #sc-lyr-page .tint{background:radial-gradient(ellipse at 18% 22%,rgba(var(--sc-glow),.20),transparent 54%),radial-gradient(ellipse at 82% 76%,rgba(var(--sc-glow),.14),transparent 58%),linear-gradient(180deg,rgba(255,255,255,.58),rgba(244,244,246,.86))}' +
        'html.sc-theme-light #sc-lyr-page .clk,html.sc-theme-light #sc-lyr-page .ar,html.sc-theme-light #sc-lyr-page .tm-row,html.sc-theme-light #sc-lyr-page .meta-tag,html.sc-theme-light #sc-lyr-page .vibe-lbl,html.sc-theme-light #sc-lyr-page .vibe-cnt,html.sc-theme-light #sc-lyr-page .vibe-nxt,html.sc-theme-light #sc-lyr-page .pm{color:rgba(26,26,29,.65)}' +
        'html.sc-theme-light #sc-lyr-page .card{background:rgba(255,255,255,.72);border-color:rgba(26,26,29,.12);box-shadow:0 12px 32px rgba(0,0,0,.10)}' +
        'html.sc-theme-light #sc-lyr-page .vibe{background:radial-gradient(circle at 85% 20%,rgba(var(--sc-glow),.18),rgba(255,255,255,.76) 65%)}' +
        'html.sc-theme-light #sc-lyr-page .stage{background:rgba(255,255,255,.68);border-color:rgba(26,26,29,.12)}' +
        'html.sc-theme-light #sc-lyr-page .stg-hd{border-bottom-color:rgba(26,26,29,.09)}' +
        'html.sc-theme-light #sc-lyr-page .sync-box{background:rgba(26,26,29,.05);border-color:rgba(26,26,29,.12)}' +
        'html.sc-theme-light #sc-lyr-page .sync-b{background:rgba(26,26,29,.09)}' +
        'html.sc-theme-light #sc-lyr-page .btn,html.sc-theme-light #sc-lyr-page .cbtn:not(.pp){color:#1a1a1d;background:rgba(26,26,29,.06);border-color:rgba(26,26,29,.14)}' +
        'html.sc-theme-light #sc-lyr-page .btn:hover,html.sc-theme-light #sc-lyr-page .cbtn:not(.pp):hover{background:rgba(26,26,29,.12)}' +
        'html.sc-theme-light #sc-lyr-page .pill{color:#1a1a1d}' +
        'html.sc-theme-light #sc-lyr-page .now-badge{color:#1a1a1d;background:rgba(26,26,29,.07)}' +
        'html.sc-theme-light #sc-lyr-page .seek{background:rgba(26,26,29,.14)}' +
        'html.sc-theme-light #sc-lyr-page .seek-f{background:linear-gradient(90deg,rgba(var(--sc-glow),.75),rgb(var(--sc-glow)))}' +
        'html.sc-theme-light #sc-lyr-page .vibe-stripe{background:rgba(26,26,29,.10)}' +
        'html.sc-theme-light #sc-lyr-page .vibe-cur,html.sc-theme-light #sc-lyr-page .ring-pct{color:#1a1a1d}' +
        'html.sc-theme-light #sc-lyr-page .ms label{color:rgba(26,26,29,.65)}' +
        'html.sc-theme-light #sc-lyr-page .ms input{background:rgba(255,255,255,.88);color:#1a1a1d;border-color:rgba(26,26,29,.18)}' +
        'html.sc-theme-light #sc-lyr-page .l{color:rgba(26,26,29,.34)}' +
        'html.sc-theme-light #sc-lyr-page .l:hover{color:rgba(26,26,29,.82)}' +
        'html.sc-theme-light #sc-lyr-page .l.past{opacity:.28;color:rgba(26,26,29,.25)}' +
        'html.sc-theme-light #sc-lyr-page .l.next{opacity:.56;color:rgba(26,26,29,.52)}' +
        'html.sc-theme-light #sc-lyr-page .l.cur{color:#1a1a1d}' +
        'html.sc-theme-light #sc-lyr-page .l.cur .w{color:rgba(26,26,29,.50)}' +
        'html.sc-theme-light #sc-lyr-page .l.cur .w.done{color:#1a1a1d}' +
        'html.sc-theme-light #sc-lyr-page .l.cur .w.now{opacity:1;color:rgb(var(--sc-glow));background-image:linear-gradient(90deg,#1a1a1d calc(var(--wp,0%) - 14%),rgb(var(--sc-glow)) var(--wp,0%),rgba(26,26,29,.38) calc(var(--wp,0%) + 16%));-webkit-background-clip:text;background-clip:text;-webkit-text-fill-color:transparent;transform:translate3d(0,-2px,0) scale(1.045);filter:drop-shadow(0 0 12px rgba(var(--sc-glow),.40))}' +
        'html.sc-theme-light #sc-lyr-page .pop{background:rgba(255,255,255,.88);color:#1a1a1d;box-shadow:0 12px 32px rgba(0,0,0,.14)}' +
        '@media(max-width:860px){#sc-lyr-page .main{grid-template-columns:1fr;padding:10px 18px 20px}#sc-lyr-page .hero{overflow:visible}}' +
        'html.sc-desktop-mini #sc-lyr,html.sc-desktop-mini #sc-lyr-page{display:none!important}';
        }
        target.appendChild(cssEl);
        return true;
    }

    var panel, body, head, msg, page, pbody, pmsg, pBg, pClk, pIsl, pIslArt, pIslT, pIslEq, pArt, pTt, pAr, pTc, pSeek, pSeekF, pEl, pRm, pPp, pDot, pCardVibe, pStripeF, pVibeCnt, pVibeIco, pRingFg, pRingPct, pVibeCur, pVibeNxt, pVibeView, pMsView, pPill, pLiveBadge, pAi, pTi, pPopups, pSyncVal;
    function el(tag, cls, parent, txt) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (txt) e.textContent = txt;
        if (parent) parent.appendChild(e);
        return e;
    }
    function fmtOffset(v) {
        var n = Math.round((v || 0) * 10) / 10;
        return (n > 0 ? '+' : '') + n.toFixed(1) + 's';
    }
    function pulseIsland() {
        if (!pIsl || !S.pageOn) return;
        pIsl.classList.remove('pulse');
        void pIsl.offsetWidth;
        pIsl.classList.add('pulse');
    }
    function spawnSparkles(wordEl) {
        if (!wordEl || !S.pageOn) return;
        var xs = ['-4px', '72%'];
        var sx = ['-6px', '6px'];
        for (var q = 0; q < 2; q++) {
            var sp = document.createElement('span');
            sp.className = 'spk';
            sp.textContent = '\u2726';
            sp.style.left = xs[q];
            sp.style.top = '-6px';
            sp.style.setProperty('--sx', sx[q]);
            wordEl.appendChild(sp);
            (function (node) {
                var clean = function () { if (node.parentNode) node.parentNode.removeChild(node); };
                node.addEventListener('animationend', clean);
                setTimeout(clean, 700);
            })(sp);
        }
    }
    function setSyncOffset(v, announce) {
        var clamped = Math.max(-10, Math.min(10, Math.round(v * 10) / 10));
        S.syncOffset = clamped;
        try { localStorage.setItem('aw_lyrics_offset', clamped.toFixed(1)); } catch (_) {}
        if (pSyncVal) pSyncVal.textContent = fmtOffset(clamped);
        highlight(pos() + S.syncOffset, true);
        if (announce) {
            showPopup('Sync Offset', clamped === 0 ? 'Reset to 0.0s' : ('Adjusted to ' + fmtOffset(clamped)), '\u23F1', '', null, null, 2400, 'SYNC');
        }
    }
    function dismissPopup(card) {
        if (!card || !card.parentNode) return;
        card.classList.add('out');
        setTimeout(function () { if (card.parentNode) card.parentNode.removeChild(card); }, 250);
    }
    function showPopup(title, subtitle, iconText, imgUrl, actionLabel, onAction, autoHideMs, tag) {
        build(); if (!pPopups) return;
        while (pPopups.children.length >= 3) {
            pPopups.removeChild(pPopups.firstChild);
        }
        var card = el('div', 'pop', pPopups);
        var ico = el('div', 'pop-ico', card, imgUrl ? '' : (iconText || '\u266B'));
        if (imgUrl) ico.style.backgroundImage = 'url(\'' + imgUrl.replace(/'/g, '%27') + '\')';
        var tx = el('div', 'pop-tx', card);
        var topRow = el('div', 'pop-top', tx);
        el('span', 'pop-tag', topRow, tag || 'VIBE');
        el('span', 'pop-ts', topRow, 'now');
        el('div', 'pop-t', tx, title || '');
        if (subtitle) el('div', 'pop-sub', tx, subtitle);
        if (actionLabel && onAction) {
            var act = el('button', 'pop-act', card, actionLabel);
            act.type = 'button';
            act.onclick = function () { onAction(); dismissPopup(card); };
        }
        var x = el('span', 'pop-x', card, '\u00d7');
        x.onclick = function () { dismissPopup(card); };
        pulseIsland();
        var ms = (typeof autoHideMs === 'number') ? autoHideMs : 3600;
        if (ms > 0) {
            var bar = el('div', 'pop-bar', card);
            bar.style.animation = 'scPopBar ' + (ms / 1000).toFixed(2) + 's linear forwards';
            setTimeout(function () { dismissPopup(card); }, ms);
        }
    }
    function doTogglePlay() {
        var b = document.querySelector('.playControls__play, .playControl, .playControls button[title*=\x27Play\x27 i], .playControls button[title*=\x27Pause\x27 i]');
        if (b) { b.click(); return; }
        if (window.__scDesktop && typeof window.__scDesktop.togglePlay === 'function') {
            window.__scDesktop.togglePlay();
            return;
        }
        var list = [];
        if (S.activeAudio) list.push(S.activeAudio);
        for (var i = 0; i < S.audioEls.length; i++) {
            if (list.indexOf(S.audioEls[i]) === -1) list.push(S.audioEls[i]);
        }
        var dom = document.querySelectorAll('audio');
        for (var j = 0; j < dom.length; j++) {
            if (list.indexOf(dom[j]) === -1) list.push(dom[j]);
        }
        for (var k = 0; k < list.length; k++) {
            var a = list[k];
            if (!a) continue;
            try {
                if (a.paused) { a.play(); } else { a.pause(); }
                return;
            } catch (_) {}
        }
    }
    function doPrevTrack() {
        var b = $('.skipControl__previous');
        if (b) { b.click(); return; }
        if (window.__scDesktop && typeof window.__scDesktop.prev === 'function') window.__scDesktop.prev();
    }
    function doNextTrack() {
        var b = $('.skipControl__next');
        if (b) { b.click(); return; }
        if (window.__scDesktop && typeof window.__scDesktop.next === 'function') window.__scDesktop.next();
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
        S.lastPos = S.base;
        S.justSeeked = true;
        highlight(S.base + S.syncOffset, true);
    }
    function toggleSearch(v) {
        S.searchOpen = (typeof v === 'boolean') ? v : !S.searchOpen;
        if (pVibeView) pVibeView.classList.toggle('off', S.searchOpen);
        if (pMsView) pMsView.classList.toggle('on', S.searchOpen);
    }
    function build() {
        ensureCss();
        if (!document.body) return;
        if (panel && panel.isConnected) return;
        panel = document.createElement('div'); panel.id = 'sc-lyr'; panel.setAttribute('translate', 'no'); panel.classList.add('notranslate');
        head = document.createElement('div'); head.className = 'h';
        var ht = document.createElement('span'); ht.id = 'sc-lyr-t'; head.appendChild(ht);
        var pg = el('button', 'pg', head, '\u0421\u0442\u0440\u0430\u043d\u0438\u0446\u0430 \u0442\u0435\u043a\u0441\u0442\u0430');
        pg.type = 'button'; pg.title = '\u041e\u0442\u043a\u0440\u044b\u0442\u044c \u0441\u0442\u0440\u0430\u043d\u0438\u0446\u0443 \u0442\u0435\u043a\u0441\u0442\u0430 \u043f\u0435\u0441\u043d\u0438';
        pg.onclick = function () { openPage(true); };
        var x = document.createElement('b'); x.textContent = '\u00d7'; x.onclick = function () { toggle(false); }; head.appendChild(x);
        body = document.createElement('div'); body.className = 'b';
        msg = document.createElement('div'); msg.className = 'm';
        panel.appendChild(head); panel.appendChild(body); panel.appendChild(msg);

        page = document.createElement('div'); page.id = 'sc-lyr-page'; page.setAttribute('translate', 'no'); page.classList.add('notranslate');
        pBg = el('div', 'bg', page);
        el('div', 'tint', page);
        pPopups = document.createElement('div'); pPopups.id = 'sc-popups'; pPopups.className = 'popups'; page.appendChild(pPopups);

        var top = el('div', 'top', page);
        var tl = el('div', 'tl', top);
        var back = el('button', 'btn', tl, '\u2190 SoundCloud'); back.type = 'button';
        back.onclick = function () { openPage(false); };
        pClk = el('span', 'clk', tl, '00:00');

        var isl = el('div', 'isl', top);
        pIsl = isl;
        isl.title = 'Play / Pause';
        isl.onclick = function () { doTogglePlay(); };
        pIslArt = el('div', 'isl-art', isl, '\u266B');
        pIslT = el('div', 'isl-t', isl, 'AuraWave');
        pIslEq = el('div', 'isl-eq paused', isl);
        el('i', '', pIslEq); el('i', '', pIslEq); el('i', '', pIslEq);
        el('span', 'isl-on', isl, 'ON');

        var tr = el('div', 'tr', top);
        pPill = el('span', 'pill', tr, 'LRCLIB'); pPill.style.display = 'none';
        var bSrch = el('button', 'btn', tr, '\uD83D\uDD0D'); bSrch.type = 'button'; bSrch.title = '\u041f\u043e\u0438\u0441\u043a \u0442\u0435\u043a\u0441\u0442\u0430';
        bSrch.onclick = function () { toggleSearch(); };
        var bReg = el('button', 'btn', tr, '\uD83C\uDF10 \u0420\u0435\u0433\u0438\u043e\u043d'); bReg.type = 'button'; bReg.title = 'Region Proxy / All-Regions';
        bReg.onclick = function () { send({ type: 'openRegionSettings' }); };
        var gen = el('button', 'btn', tr, 'Genius'); gen.type = 'button';
        gen.onclick = function () {
            var i = info();
            var q = ((pAi && pAi.value.trim()) || i.artist || '') + ' ' + ((pTi && pTi.value.trim()) || i.title || '');
            send({ type: 'openExternal', url: 'https://genius.com/search?q=' + encodeURIComponent(q.trim() || 'SoundCloud') });
        };
        var cfg = el('button', 'btn', tr, '\u2699'); cfg.type = 'button'; cfg.title = '\u041d\u0430\u0441\u0442\u0440\u043e\u0439\u043a\u0438 \u0442\u0435\u043a\u0441\u0442\u0430';
        cfg.onclick = function () { send({ type: 'openLyricsSettings' }); };

        var main = el('div', 'main', page);
        var hero = el('div', 'hero', main);

        var cardNow = el('div', 'card', hero);
        var nowHd = el('div', 'now-hd', cardNow);
        var nowBadge = el('span', 'now-badge', nowHd);
        pDot = el('span', 'now-dot paused', nowBadge);
        el('span', '', nowBadge, 'Now playing');
        el('span', 'meta-tag', nowHd, 'SOUNDCLOUD');
        var artRow = el('div', 'art-row', cardNow);
        pArt = el('div', 'art', artRow, '\u266B');
        var meta = el('div', 'meta', artRow);
        pTt = el('div', 'tt', meta, '\u041d\u0435\u0442 \u0430\u043a\u0442\u0438\u0432\u043d\u043e\u0433\u043e \u0442\u0440\u0435\u043a\u0430');
        pAr = el('div', 'ar', meta, 'SoundCloud');
        pTc = el('div', 'tc', meta, '00:00:00');
        pSeek = el('div', 'seek', cardNow);
        pSeekF = el('div', 'seek-f', pSeek);
        pSeek.onclick = function (ev) {
            var i = info();
            if (!i.duration || isNaN(i.duration) || i.duration <= 0) return;
            var r = pSeek.getBoundingClientRect();
            if (!r || r.width <= 0) return;
            var ratio = Math.max(0, Math.min(1, (ev.clientX - r.left) / r.width));
            seekTo(ratio * i.duration);
        };
        var tmRow = el('div', 'tm-row', cardNow);
        pEl = el('span', '', tmRow, '0:00');
        pRm = el('span', '', tmRow, '-0:00');
        var ctrl = el('div', 'ctrl', cardNow);
        var bPrev = el('button', 'cbtn', ctrl); bPrev.type = 'button'; bPrev.title = 'Previous';
        bPrev.innerHTML = '<svg width=\'16\' height=\'16\' viewBox=\'0 0 24 24\' fill=\'currentColor\'><path d=\'M6 6h2v12H6zm3.5 6 8.5 6V6z\'/></svg>';
        bPrev.onclick = function (ev) { ev.stopPropagation(); doPrevTrack(); };
        pPp = el('button', 'cbtn pp', ctrl); pPp.type = 'button'; pPp.title = 'Play / Pause';
        pPp.innerHTML = '<svg width=\'18\' height=\'18\' viewBox=\'0 0 24 24\' fill=\'currentColor\'><path d=\'M8 5v14l11-7z\'/></svg>';
        pPp.onclick = function (ev) { ev.stopPropagation(); doTogglePlay(); };
        var bNext = el('button', 'cbtn', ctrl); bNext.type = 'button'; bNext.title = 'Next';
        bNext.innerHTML = '<svg width=\'16\' height=\'16\' viewBox=\'0 0 24 24\' fill=\'currentColor\'><path d=\'M6 18l8.5-6L6 6v12zM16 6v12h2V6h-2z\'/></svg>';
        bNext.onclick = function (ev) { ev.stopPropagation(); doNextTrack(); };

        var cardVibe = el('div', 'card vibe', hero);
        pCardVibe = cardVibe;
        pVibeView = el('div', 'vibe-view vibe-mode-stripe', cardVibe);
        var vHd = el('div', 'vibe-hd', pVibeView);
        var vLbl = el('span', 'vibe-lbl', vHd);
        el('i', 'vibe-dot', vLbl);
        el('span', '', vLbl, 'LIVE PROGRESS');
        pVibeCnt = el('span', 'vibe-cnt', vHd, '0 / 0');
        var vSt = el('div', 'vibe-stripe', pVibeView);
        pStripeF = el('div', 'vibe-stripe-f paused', vSt);
        el('div', 'vibe-stripe-in', pStripeF);
        var vBody = el('div', 'vibe-body', pVibeView);
        pVibeIco = el('div', 'vibe-ico', vBody, '\u266B');
        var rw = el('div', 'ring-wrap', vBody);
        rw.innerHTML = '<svg width=\'54\' height=\'54\' viewBox=\'0 0 54 54\'><circle cx=\'27\' cy=\'27\' r=\'22\' fill=\'none\' stroke=\'rgba(255,255,255,.14)\' stroke-width=\'4.5\'/><circle id=\'sc-ring-fg\' cx=\'27\' cy=\'27\' r=\'22\' fill=\'none\' stroke=\'rgb(var(--sc-glow))\' stroke-width=\'4.5\' stroke-linecap=\'round\' stroke-dasharray=\'138.23\' stroke-dashoffset=\'138.23\'/></svg>';
        pRingFg = rw.querySelector('#sc-ring-fg');
        pRingPct = el('span', 'ring-pct', rw, '0%');
        var vLines = el('div', 'vibe-lines', vBody);
        pVibeCur = el('div', 'vibe-cur', vLines, '\u266A');
        pVibeNxt = el('div', 'vibe-nxt', vLines, '');

        pMsView = el('div', 'ms', cardVibe);
        el('label', '', pMsView, '\u0412\u0440\u0443\u0447\u043d\u0443\u044e \u043d\u0430\u0439\u0442\u0438 \u0442\u0435\u043a\u0441\u0442');
        pAi = el('input', '', pMsView); pAi.placeholder = '\u0418\u0441\u043f\u043e\u043b\u043d\u0438\u0442\u0435\u043b\u044c';
        pTi = el('input', '', pMsView); pTi.placeholder = '\u041d\u0430\u0437\u0432\u0430\u043d\u0438\u0435 \u0442\u0440\u0435\u043a\u0430';
        var msRow = el('div', 'ms-row', pMsView);
        var mgo = el('button', 'btn', msRow, '\u041d\u0430\u0439\u0442\u0438 \u0442\u0435\u043a\u0441\u0442'); mgo.type = 'button';
        mgo.onclick = function () {
            var a = (pAi.value || '').trim(), t = (pTi.value || '').trim();
            if (!t) return;
            var i = info();
            S.manual = { artist: a, title: t, forKey: i.artist + '|' + i.title };
            S.key = ''; toggleSearch(false); tick();
        };
        var mback = el('button', 'btn', msRow, '\u041e\u0442\u043c\u0435\u043d\u0430'); mback.type = 'button';
        mback.onclick = function () { toggleSearch(false); };

        var stg = el('div', 'stage', main);
        var stgHd = el('div', 'stg-hd', stg);
        el('span', 'stg-t', stgHd, 'Lyrics');
        pLiveBadge = el('span', 'live-b', stgHd, 'LIVE');
        var syncBox = el('div', 'sync-box', stgHd);
        el('span', 'sync-lbl', syncBox, 'Sync');
        var bSyncM = el('button', 'sync-b', syncBox, '-'); bSyncM.type = 'button'; bSyncM.title = 'Delay lyrics -0.1s';
        bSyncM.onclick = function () { setSyncOffset(S.syncOffset - 0.1, true); };
        pSyncVal = el('span', 'sync-v', syncBox, fmtOffset(S.syncOffset));
        pSyncVal.title = 'Click to reset sync offset';
        pSyncVal.onclick = function () { setSyncOffset(0, true); };
        var bSyncP = el('button', 'sync-b', syncBox, '+'); bSyncP.type = 'button'; bSyncP.title = 'Advance lyrics +0.1s';
        bSyncP.onclick = function () { setSyncOffset(S.syncOffset + 0.1, true); };
        pbody = el('div', 'pb', stg);
        pmsg = el('div', 'pm', stg);
        document.body.appendChild(panel); document.body.appendChild(page);
        notifyState();
    }
    function notifyState() {
        send({ type: 'lyricsState', open: !!(S.on || S.pageOn), pageOpen: !!S.pageOn });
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
        if (S.on) { if (!S.lines && !S.plain) S.key = ''; tick(); highlight(pos() + S.syncOffset, true); }
    }
    function openPage(v) {
        build(); if (!page) return;
        var wasOpen = S.pageOn;
        S.pageOn = (typeof v === 'boolean') ? v : !S.pageOn;
        if (S.pageOn) { S.on = false; if (panel) panel.classList.remove('on'); }
        page.classList.toggle('on', S.pageOn);
        notifyState();
        if (S.pageOn) {
            if (!wasOpen) {
                var curInfo = info();
                if (curInfo.title) {
                    S.popKey = curInfo.artist + '|' + curInfo.title;
                    showPopup(curInfo.title, curInfo.artist || 'SoundCloud', '\u266B', curInfo.artwork, null, null, 3400, 'NOW');
                }
            }
            if (!S.lines && !S.plain) S.key = '';
            tick();
            highlight(pos() + S.syncOffset, true);
        }
    }
    window.__scLyricsToggle = function (v) { toggle(v); };
    window.__scLyricsOpenPage = function (v) { openPage(typeof v === 'boolean' ? v : true); };
    S.reload = function () { if (S.on || S.pageOn) { S.key = ''; tick(); } };
    function setMsg(t) { if (msg) msg.textContent = t || ''; if (pmsg) pmsg.textContent = t || ''; }
    function clear() {
        if (body) body.innerHTML = ''; if (pbody) pbody.innerHTML = '';
        S.lines = null; S.plain = null; S.idx = -2; S.wIdx = -2;
        if (pVibeCur) pVibeCur.textContent = '\u266A';
        if (pVibeNxt) pVibeNxt.textContent = '';
        if (pVibeCnt) pVibeCnt.textContent = '0 / 0';
    }

    function tokenizeLine(raw, lineT, shiftSec) {
        var tagRe = /<(\d+):(\d+(?:[.:]\d+)?)>/g;
        var hasTags = tagRe.test(raw);
        tagRe.lastIndex = 0;
        var tokens = [], words = [], cleanText = '', delta = shiftSec || 0;
        if (hasTags) {
            var segs = [], lastIdx = 0, curT = lineT, lastTagT = null, tm;
            while ((tm = tagRe.exec(raw)) !== null) {
                if (tm.index > lastIdx) segs.push({ t: curT, s: raw.slice(lastIdx, tm.index) });
                curT = parseInt(tm[1], 10) * 60 + parseFloat(tm[2].replace(':', '.')) + delta;
                lastTagT = curT;
                lastIdx = tagRe.lastIndex;
            }
            var trailingEndT = null;
            if (lastIdx < raw.length) segs.push({ t: curT, s: raw.slice(lastIdx) });
            else if (lastTagT !== null && lastTagT > lineT + 0.05) trailingEndT = lastTagT;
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
            var trailingEndT = null;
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
        return { s: cleanText, hasTags: hasTags, endT: trailingEndT, tokens: tokens, words: words };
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
                out.push({ t: t, s: tk.s, hasTags: tk.hasTags, endT: tk.endT, tokens: tk.tokens, words: tk.words });
            });
        });
        out.sort(function (a, b) { return a.t - b.t; });
        for (var i = 0; i < out.length; i++) {
            var l = out[i], nextT = l.t + 4.0;
            for (var n = i + 1; n < out.length; n++) {
                if (out[n].t > l.t + 0.05) { nextT = out[n].t; break; }
            }
            var lineEndLimit = (typeof l.endT === 'number' && !isNaN(l.endT) && l.endT > l.t + 0.05) ? l.endT : nextT;
            var rawDur = Math.max(0.35, lineEndLimit - l.t), W = l.words;
            if (!W || !W.length) continue;
            if (l.hasTags) {
                var gStart = 0;
                while (gStart < W.length) {
                    var gEnd = gStart;
                    var baseT = (typeof W[gStart].wt === 'number' && !isNaN(W[gStart].wt)) ? W[gStart].wt : l.t;
                    while (gEnd + 1 < W.length && Math.abs(((W[gEnd + 1].wt !== null ? W[gEnd + 1].wt : baseT) - baseT)) < 0.01) gEnd++;
                    var limitT = (gEnd + 1 < W.length && W[gEnd + 1].wt > baseT) ? W[gEnd + 1].wt : Math.max(baseT + 0.15, lineEndLimit);
                    var span = Math.max(0.12, limitT - baseT), tw = 0;
                    for (var q = gStart; q <= gEnd; q++) {
                        W[q].weight = countWordWeight(W[q].s);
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
                    W[k].weight = countWordWeight(W[k].s);
                    totalWeight += W[k].weight;
                }
                var singDur = Math.min(rawDur * 0.90, Math.max(0.45, Math.min(rawDur - 0.06, rawDur <= 5.0 ? Math.max(rawDur * 0.72, charLen * 0.085 + W.length * 0.065) : charLen * 0.085 + W.length * 0.065)));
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
    function countWordWeight(word) {
        var core = word.replace(/[.,!?;:'\x22()\[\]{}\u2014\-]/g, '');
        var lat = core.match(/[aeiouy\u00e0-\u00f6\u00f8-\u00ff]+/gi);
        var cyr = core.match(/[\u0430\u0435\u0451\u0438\u043e\u0443\u044b\u044d\u044e\u044f]+/gi);
        var cjk = core.match(/[\u3040-\u30ff\u4e00-\u9fff\uac00-\ud7af]/g);
        var syl = (lat ? lat.length : 0) + (cyr ? cyr.length : 0) + (cjk ? cjk.length : 0);
        var base = Math.max(1, syl || Math.ceil(core.length / 3));
        var punct = /[,;:.!?]$/.test(word) ? 0.25 : 0;
        return base + punct;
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
            if (pVibeCur) pVibeCur.textContent = S.plain.split('\n')[0] || '';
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
        S.hasWordSync = !!(S.lines && S.lines.some(function (x) { return !!x.hasTags; }));
        if (pLiveBadge) pLiveBadge.textContent = S.hasWordSync ? 'WORD SYNC' : 'LIVE';
        if (r.source) {
            S.source = r.source;
            var ht = document.getElementById('sc-lyr-t');
            if (ht && ht.textContent.indexOf(' \u2022 ') === -1) ht.textContent += ' \u2022 ' + r.source;
            if (pPill) { pPill.textContent = r.source; pPill.style.display = ''; }
            if (S.pageOn) {
                var cntSub = S.lines ? (S.lines.length + ' synced lines') : 'Plain lyrics loaded';
                showPopup('Lyrics Loaded (' + r.source + ')', cntSub, '\u2728', S.lastArt, null, null, 3000, 'VIBE');
            }
        } else if (pPill) {
            pPill.style.display = 'none';
        }
        render();
        highlight(pos() + S.syncOffset, true);
        ensureRaf();
    };
    function highlight(p, force) {
        if (S.state !== 'synced' || !S.lines) return;
        var idx = -1, L = S.lines;
        for (var i = 0; i < L.length; i++) { if (L[i].t <= p + 0.02) idx = i; else break; }
        var lineChanged = (idx !== S.idx);
        if (lineChanged || force) {
            if ((force || idx < S.idx) && S.idx >= 0 && S.idx < L.length && L[S.idx].words) {
                var oldW = L[S.idx].words;
                for (var r = 0; r < oldW.length; r++) {
                    if (oldW[r].el) oldW[r].el.className = 'w';
                    if (oldW[r].pel) oldW[r].pel.className = 'w';
                }
            }
            if (force) {
                for (var f = 0; f < L.length; f++) {
                    if (f >= idx && L[f].words) {
                        for (var fw = 0; fw < L[f].words.length; fw++) {
                            if (L[f].words[fw].el) L[f].words[fw].el.className = 'w';
                            if (L[f].words[fw].pel) L[f].words[fw].pel.className = 'w';
                        }
                    }
                }
            }
            S.idx = idx;
            S.wIdx = -2;
            for (var j = 0; j < L.length; j++) {
                var cls = 'l' + (j < idx ? ' past' : (j === idx ? ' cur' : (j === idx + 1 ? ' next' : '')));
                if (L[j].el) L[j].el.className = cls;
                if (L[j].pel) L[j].pel.className = cls;
            }
            if (pVibeCnt) pVibeCnt.textContent = (idx >= 0 ? (idx + 1) : 0) + ' / ' + L.length;
            if (pVibeCur) pVibeCur.textContent = (idx >= 0 && L[idx]) ? (L[idx].s || '\u266A') : '\u266A';
            if (pVibeNxt) pVibeNxt.textContent = (idx + 1 >= 0 && idx + 1 < L.length && L[idx + 1]) ? (L[idx + 1].s || '') : '';
            if (S.pageOn && idx >= 0 && !S.searchOpen && pCardVibe && pVibeView) {
                var bucket = Math.floor(idx / 4);
                if (bucket !== S.lastFlipBucket) {
                    S.lastFlipBucket = bucket;
                    S.vibeMode = bucket % 3;
                    var modeCls = S.vibeMode === 0 ? 'vibe-mode-stripe' : (S.vibeMode === 1 ? 'vibe-mode-ring' : 'vibe-mode-focus');
                    pVibeView.className = 'vibe-view ' + modeCls;
                    if (pVibeIco) pVibeIco.textContent = S.vibeMode === 2 ? '\u2726' : '\u266B';
                    pCardVibe.classList.remove('flip');
                    void pCardVibe.offsetWidth;
                    pCardVibe.classList.add('flip');
                    pulseIsland();
                }
            }
            if (S.pageOn && idx > 0 && idx % 4 === 0 && idx !== S.lastPopIdx) {
                var nowMs = Date.now();
                if (nowMs - S.lastPopTs >= 6500) {
                    S.lastPopIdx = idx;
                    S.lastPopTs = nowMs;
                    var hook = (L[idx] && L[idx].s) ? L[idx].s : '';
                    var nextSub = (idx + 1 < L.length && L[idx + 1] && L[idx + 1].s) ? L[idx + 1].s : (S.uiTitle || 'SoundCloud');
                    if (hook) showPopup(hook, nextSub, '\u2726', S.lastArt, null, null, 3400, 'LYRIC');
                }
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
                if (p >= W[k].t - 0.01) wIdx = k; else break;
            }
            if (wIdx === W.length - 1 && p > W[wIdx].end) {
                wIdx = W.length;
            }
            if (wIdx !== S.wIdx || lineChanged || force) {
                var prevW = S.wIdx;
                S.wIdx = wIdx;
                for (var m = 0; m < W.length; m++) {
                    var wCls = 'w' + (m < wIdx ? ' done' : (m === wIdx ? ' now' : ''));
                    if (W[m].el) {
                        W[m].el.className = wCls;
                        if (m !== wIdx) W[m].el.style.removeProperty('--wp');
                    }
                    if (W[m].pel) {
                        W[m].pel.className = wCls;
                        if (m !== wIdx) W[m].pel.style.removeProperty('--wp');
                    }
                }
                if (!force && wIdx >= 0 && wIdx < W.length && wIdx !== prevW && W[wIdx].pel && S.playing) {
                    if (wIdx === 0 || (W[wIdx].s && W[wIdx].s.length >= 4)) {
                        spawnSparkles(W[wIdx].pel);
                    }
                }
            }
            if (wIdx >= 0 && wIdx < W.length) {
                var cw = W[wIdx];
                var span = Math.max(0.06, (cw.end || (cw.t + 0.35)) - cw.t);
                var pct = Math.max(0, Math.min(100, ((p - cw.t) / span) * 100)).toFixed(1) + '%';
                if (cw.el) cw.el.style.setProperty('--wp', pct);
                if (cw.pel) cw.pel.style.setProperty('--wp', pct);
            }
        }
    }
    function updatePageHud(i, p) {
        if (!S.pageOn) return;
        var dt = new Date();
        var clkStr = (dt.getHours() < 10 ? '0' : '') + dt.getHours() + ':' + (dt.getMinutes() < 10 ? '0' : '') + dt.getMinutes();
        if (pClk && clkStr !== S.uiClock) { S.uiClock = clkStr; pClk.textContent = clkStr; }
        var ttStr = i.title || '\u041d\u0435\u0442 \u0430\u043a\u0442\u0438\u0432\u043d\u043e\u0433\u043e \u0442\u0440\u0435\u043a\u0430';
        if (pTt && ttStr !== S.uiTitle) { S.uiTitle = ttStr; pTt.textContent = ttStr; }
        var arStr = i.artist || 'SoundCloud';
        if (pAr && arStr !== S.uiArtist) { S.uiArtist = arStr; pAr.textContent = arStr; }
        var islStr = i.title ? (i.artist ? i.artist + ' \u2014 ' + i.title : i.title) : 'AuraWave';
        if (pIslT && islStr !== S.uiIslT) { S.uiIslT = islStr; pIslT.textContent = islStr; }
        if (S.playing !== S.uiPlaying) {
            S.uiPlaying = S.playing;
            if (pIslEq) pIslEq.className = 'isl-eq' + (S.playing ? '' : ' paused');
            if (pDot) pDot.className = 'now-dot' + (S.playing ? '' : ' paused');
            if (pStripeF) pStripeF.className = 'vibe-stripe-f' + (S.playing ? '' : ' paused');
            if (pPp) {
                pPp.innerHTML = S.playing
                    ? '<svg width=\'18\' height=\'18\' viewBox=\'0 0 24 24\' fill=\'currentColor\'><path d=\'M6 19h4V5H6v14zm8-14v14h4V5h-4z\'/></svg>'
                    : '<svg width=\'18\' height=\'18\' viewBox=\'0 0 24 24\' fill=\'currentColor\'><path d=\'M8 5v14l11-7z\'/></svg>';
            }
        }
        if (i.artwork !== S.lastArt) {
            S.lastArt = i.artwork;
            if (i.artwork) {
                var cssUrl = 'url(\'' + i.artwork.replace(/'/g, '%27') + '\')';
                if (pBg) pBg.style.backgroundImage = cssUrl;
                if (pArt) { pArt.style.backgroundImage = cssUrl; pArt.textContent = ''; }
                if (pIslArt) { pIslArt.style.backgroundImage = cssUrl; pIslArt.textContent = ''; }
            } else {
                if (pBg) pBg.style.backgroundImage = 'none';
                if (pArt) { pArt.style.backgroundImage = 'none'; pArt.textContent = '\u266B'; }
                if (pIslArt) { pIslArt.style.backgroundImage = 'none'; pIslArt.textContent = '\u266B'; }
            }
        }
        var curTrackKey = i.artist + '|' + i.title;
        if (i.title && curTrackKey !== S.popKey) {
            S.popKey = curTrackKey;
            S.lastPos = 0;
            S.mil50 = false;
            S.mil85 = false;
            S.lastPopIdx = -1;
            S.lastFlipBucket = -1;
            showPopup(i.title, i.artist || 'SoundCloud', '\u266B', i.artwork, null, null, 3400, 'NOW');
        }
        if (S.lastPopPlay !== null && S.lastPopPlay !== S.playing) {
            showPopup(S.playing ? 'Playing' : 'Paused', i.title || 'SoundCloud', S.playing ? '\u25B6' : '\u275A\u275A', i.artwork, null, null, 1800, 'VIBE');
        }
        S.lastPopPlay = S.playing;
        var dur = (!isNaN(i.duration) && i.duration > 0) ? i.duration : 0;
        var pct = dur > 0 ? Math.max(0, Math.min(100, (p / dur) * 100)) : 0;
        if (dur > 0 && S.playing) {
            if (!S.mil50 && pct >= 50 && pct < 85) {
                S.mil50 = true;
                showPopup('Halfway There (50%)', i.title || 'Track progress', '\uD83C\uDFB5', i.artwork, null, null, 2400, 'NEXT');
            }
            if (!S.mil85 && pct >= 85) {
                S.mil85 = true;
                showPopup('Final Stretch (85%)', i.title || 'Wrapping up soon', '\uD83D\uDD25', i.artwork, null, null, 2400, 'NEXT');
            }
        }
        if (pTc) pTc.textContent = fmtTc(p);
        var elStr = fmtT(p);
        if (pEl && elStr !== S.uiEl) { S.uiEl = elStr; pEl.textContent = elStr; }
        var rmStr = dur > 0 ? ('-' + fmtT(Math.max(0, dur - p))) : '-0:00';
        if (pRm && rmStr !== S.uiRm) { S.uiRm = rmStr; pRm.textContent = rmStr; }
        var seekPct = pct.toFixed(1) + '%';
        if (pSeekF && seekPct !== S.uiSeekPct) { S.uiSeekPct = seekPct; pSeekF.style.width = seekPct; }
        var pctRound = Math.round(pct);
        if (pctRound !== S.uiPct) {
            S.uiPct = pctRound;
            if (pRingFg) pRingFg.style.strokeDashoffset = (138.23 * (1 - pctRound / 100)).toFixed(2);
            if (pRingPct) pRingPct.textContent = pctRound + '%';
        }
    }
    function rafStep() {
        S.raf = 0;
        if ((!S.on && !S.pageOn) || (!S.playing)) return;
        var p = pos();
        if (S.pageOn) updatePageHud(info(), p);
        if (S.state === 'synced' && S.lines) highlight(p + S.syncOffset, false);
        if (S.playing) {
            S.raf = window.requestAnimationFrame(rafStep);
        }
    }
    function ensureRaf() {
        if (!S.raf && (S.on || S.pageOn) && S.playing && (S.pageOn || (S.state === 'synced' && S.lines))) {
            S.raf = window.requestAnimationFrame(rafStep);
        }
    }
    function tick() {
        if (!S.on && !S.pageOn) return;
        var i = info(), p = pos();
        var autoKey = i.artist + '|' + i.title;
        if (S.manual && S.manual.forKey !== autoKey) S.manual = null;
        if (S.pageOn) updatePageHud(i, p);
        var qArtist = S.manual ? S.manual.artist : i.artist;
        var qTitle = S.manual ? S.manual.title : i.title;
        if (!qTitle) { if (S.key !== '') { S.key = ''; clear(); } setMsg('Play a track to see lyrics'); return; }
        var key = (S.manual ? 'm:' : '') + qArtist + '|' + qTitle;
        if (key !== S.key) {
            S.key = key; S.autoKey = autoKey; S.lastPos = 0; S.lastPopIdx = -1; S.lastFlipBucket = -1; clear(); S.state = 'loading'; setMsg('Loading lyrics\u2026');
            if (pPill) pPill.style.display = 'none';
            if (pAi && document.activeElement !== pAi) pAi.value = qArtist || '';
            if (pTi && document.activeElement !== pTi) pTi.value = qTitle || '';
            var ht = document.getElementById('sc-lyr-t'); if (ht) ht.textContent = (qArtist ? qArtist + ' \u2014 ' : '') + qTitle;
            send({ type: 'lyricsRequest', key: key, artist: qArtist, title: qTitle, duration: isNaN(i.duration) ? 0 : i.duration });
        }
        highlight(p + S.syncOffset, false);
        ensureRaf();
    }
    setInterval(tick, 120);

    window.addEventListener('aurawave-geoblock', function (ev) {
        var det = (ev && ev.detail) ? ev.detail : {};
        var name = det.title ? ('\u00ab' + det.title + '\u00bb ') : '';
        showPopup(
            'Region Restricted Track',
            '\u0422\u0440\u0435\u043a ' + name + '\u043e\u0433\u0440\u0430\u043d\u0438\u0447\u0435\u043d \u043f\u043e \u0440\u0435\u0433\u0438\u043e\u043d\u0443 SoundCloud. \u0412\u043a\u043b\u044e\u0447\u0438\u0442\u0435 Region Proxy (WARP / V2Ray / Clash).',
            '\uD83C\uDF10',
            '',
            '\u041d\u0430\u0441\u0442\u0440\u043e\u0438\u0442\u044c',
            function () { send({ type: 'openRegionSettings' }); },
            0,
            'ALERT'
        );
    });

    window.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && S.pageOn) {
            e.preventDefault(); openPage(false); return;
        }
        if (S.pageOn && (e.code === 'Space' || e.key === ' ') && !e.ctrlKey && !e.metaKey && !e.altKey) {
            var tgt = e.target;
            var tag = tgt && tgt.tagName ? tgt.tagName.toUpperCase() : '';
            if (tag !== 'INPUT' && tag !== 'TEXTAREA' && tag !== 'SELECT' && !(tgt && tgt.isContentEditable)) {
                e.preventDefault(); e.stopPropagation(); doTogglePlay(); return;
            }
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
