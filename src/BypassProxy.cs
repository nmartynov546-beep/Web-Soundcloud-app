using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace SoundCloudDesktop
{
    internal enum BypassMode
    {
        Auto,
        TlsRecordSplit,
        TlsMultiFragment,
        TcpSplit,
        Off
    }

    internal enum BypassStrategy
    {
        TlsRecordSplitSni,
        TlsMultiFragment,
        TcpSplitSni,
        Direct
    }

    internal sealed class BypassConfig
    {
        public bool Enabled { get; set; }
        public BypassMode Mode { get; set; }
        public bool DohEnabled { get; set; }
        public string CustomProxy { get; set; }
        public string ProxyScope { get; set; }

        public BypassConfig()
        {
            Enabled = true;
            Mode = BypassMode.Auto;
            DohEnabled = true;
            CustomProxy = "";
            ProxyScope = "soundcloud";
        }

        public static BypassConfig FromSettings(AppSettings settings)
        {
            if (settings == null)
            {
                return new BypassConfig();
            }

            BypassConfig cfg = new BypassConfig();
            cfg.Enabled = settings.DpiBypassEnabled;
            cfg.Mode = ParseMode(settings.DpiBypassMode);
            cfg.DohEnabled = settings.DohEnabled;
            cfg.CustomProxy = (settings.CustomProxy ?? "").Trim();
            cfg.ProxyScope = AppSettings.NormalizeProxyScope(settings.ProxyScope);
            return cfg;
        }

        public static BypassMode ParseMode(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return BypassMode.Auto;
            }
            string norm = raw.Trim().ToLowerInvariant();
            if (norm == "auto") return BypassMode.Auto;
            if (norm == "tls_split" || norm == "tlssplit") return BypassMode.TlsRecordSplit;
            if (norm == "tls_multi" || norm == "tlsmulti") return BypassMode.TlsMultiFragment;
            if (norm == "tcp_split" || norm == "tcpsplit") return BypassMode.TcpSplit;
            if (norm == "off" || norm == "direct") return BypassMode.Off;
            return BypassMode.Auto;
        }

        public static string NormalizeMode(string raw)
        {
            return ModeToString(ParseMode(raw));
        }

        public static string ModeToString(BypassMode mode)
        {
            switch (mode)
            {
                case BypassMode.TlsRecordSplit: return "tls_split";
                case BypassMode.TlsMultiFragment: return "tls_multi";
                case BypassMode.TcpSplit: return "tcp_split";
                case BypassMode.Off: return "off";
                default: return "auto";
            }
        }

        internal bool IsActiveForExternal()
        {
            return Enabled && (Mode != BypassMode.Off || DohEnabled || !string.IsNullOrEmpty(CustomProxy));
        }

        internal BypassConfig Clone()
        {
            BypassConfig copy = new BypassConfig();
            copy.Enabled = Enabled;
            copy.Mode = Mode;
            copy.DohEnabled = DohEnabled;
            copy.CustomProxy = (CustomProxy ?? "").Trim();
            copy.ProxyScope = AppSettings.NormalizeProxyScope(ProxyScope);
            return copy;
        }
    }

    internal sealed class BypassProxy : IDisposable
    {
        private const int MaxHeaderBytes = 16 * 1024;
        private const int MaxTlsRecordPayload = 16 * 1024;
        private const int ConnectTimeoutMs = 4000;
        private const int ReadTimeoutMs = 4000;
        private const int FallbackAttemptTimeoutMs = 2500;
        private const int DohTimeoutMs = 3000;
        private const int DohFreshMinSecs = 300;
        private const int DohFreshMaxSecs = 900;
        private const int DohStaleSecs = 1800;

        private static readonly string[] PrewarmHosts = new string[]
        {
            "soundcloud.com",
            "api-v2.soundcloud.com",
            "a-v2.sndcdn.com",
            "cf-hls-media.sndcdn.com",
            "cf-hls-opus-media.sndcdn.com",
            "cf-media.sndcdn.com",
            "i1.sndcdn.com",
            "wave.sndcdn.com",
            "playback.media-streaming.soundcloud.cloud"
        };

        private static readonly string[] DohEndpoints = new string[]
        {
            "https://1.1.1.1/dns-query",
            "https://1.0.0.1/dns-query",
            "https://8.8.8.8/resolve",
            "https://8.8.4.4/resolve",
            "https://cloudflare-dns.com/dns-query",
            "https://dns.google/resolve"
        };

        private static volatile string _activeProxyUrl = "";
        private static volatile int _activePort = 0;
        private static volatile bool _proxyRunning = false;
        private static volatile bool _bypassEnabled = false;

        public static string ActiveProxyUrl
        {
            get { return _proxyRunning ? _activeProxyUrl : null; }
        }

        public static bool IsBypassEnabled
        {
            get { return _proxyRunning && _bypassEnabled; }
        }

        private sealed class DohCacheEntry
        {
            public List<IPAddress> Addresses;
            public DateTime FreshUntilUtc;
            public DateTime StaleUntilUtc;
        }

        internal sealed class ParsedProxyUrl
        {
            public bool IsSocks5;
            public string Host;
            public int Port;
            public string Username;
            public string Password;
            public bool HasAuth;
        }

        private readonly int _port;
        private readonly TcpListener _listener;
        private readonly object _configLock = new object();
        private readonly ReaderWriterLockSlim _dohCacheLock = new ReaderWriterLockSlim();
        private readonly Dictionary<string, DohCacheEntry> _dohCache = new Dictionary<string, DohCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly object _dohInFlightLock = new object();
        private readonly HashSet<string> _dohInFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly ReaderWriterLockSlim _strategyCacheLock = new ReaderWriterLockSlim();
        private readonly Dictionary<string, BypassStrategy> _strategyCache = new Dictionary<string, BypassStrategy>(StringComparer.OrdinalIgnoreCase);

        private BypassConfig _config;
        private int _dohServerIdx;
        private volatile bool _stop;
        private int _disposed;

        private BypassProxy(TcpListener listener, int port, BypassConfig config)
        {
            _listener = listener;
            _port = port;
            _config = config.Clone();
        }

        public int Port
        {
            get { return _port; }
        }

        public string HttpProxyUrl
        {
            get { return "http://127.0.0.1:" + _port.ToString(CultureInfo.InvariantCulture); }
        }

        public static BypassProxy Start(BypassConfig config)
        {
            BypassConfig initial = (config != null) ? config.Clone() : new BypassConfig();

            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                if (ServicePointManager.DefaultConnectionLimit < 32)
                {
                    ServicePointManager.DefaultConnectionLimit = 32;
                }
                int minWorker, minIo;
                ThreadPool.GetMinThreads(out minWorker, out minIo);
                if (minWorker < 64 || minIo < 64)
                {
                    ThreadPool.SetMinThreads(Math.Max(minWorker, 64), Math.Max(minIo, 64));
                }
            }
            catch
            {
            }

            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start(128);
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            BypassProxy proxy = new BypassProxy(listener, port, initial);
            _activeProxyUrl = proxy.HttpProxyUrl;
            _activePort = port;
            _bypassEnabled = initial.IsActiveForExternal();
            _proxyRunning = true;

            Thread acceptThread = new Thread(proxy.AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Priority = ThreadPriority.AboveNormal;
            acceptThread.Name = "SoundCloudDesktop-BypassAccept";
            acceptThread.Start();

            if (initial.DohEnabled && string.IsNullOrEmpty(initial.CustomProxy))
            {
                ThreadPool.QueueUserWorkItem(delegate(object state)
                {
                    for (int i = 0; i < PrewarmHosts.Length; i++)
                    {
                        if (proxy._stop) break;
                        try
                        {
                            proxy.ResolveHost(PrewarmHosts[i], 443, true);
                        }
                        catch
                        {
                        }
                    }
                });
            }

            return proxy;
        }

        public void UpdateConfig(BypassConfig cfg)
        {
            if (cfg == null) return;
            BypassConfig next = cfg.Clone();
            bool modeChanged;

            lock (_configLock)
            {
                modeChanged = (_config.Mode != next.Mode) || (_config.Enabled != next.Enabled);
                _config = next;
            }

            if (modeChanged)
            {
                _strategyCacheLock.EnterWriteLock();
                try
                {
                    _strategyCache.Clear();
                }
                finally
                {
                    _strategyCacheLock.ExitWriteLock();
                }
            }

            if (!_stop)
            {
                _bypassEnabled = next.IsActiveForExternal();
            }
        }

        public string GetWebView2BrowserArgs()
        {
            return "--disable-features=CalculateNativeWinOcclusion,IntensiveWakeUpThrottling,UseEcoQoSForBackgroundProcess,Translate --disable-background-timer-throttling --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --autoplay-policy=no-user-gesture-required --disable-quic --proxy-server=http://127.0.0.1:"
                + _port.ToString(CultureInfo.InvariantCulture)
                + " --proxy-bypass-list=\"localhost;127.0.0.1;[::1]\"";
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _proxyRunning = false;
            _activePort = 0;
            _bypassEnabled = false;
            _stop = true;

            try
            {
                _listener.Stop();
            }
            catch
            {
            }
        }

        private BypassConfig GetConfigSnapshot()
        {
            lock (_configLock)
            {
                return _config.Clone();
            }
        }

        private void AcceptLoop()
        {
            while (!_stop)
            {
                Socket client = null;
                try
                {
                    client = _listener.AcceptSocket();
                }
                catch (SocketException)
                {
                    if (_stop) break;
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    if (_stop) break;
                    continue;
                }

                if (_stop || client == null)
                {
                    CloseQuiet(client);
                    break;
                }

                Socket accepted = client;
                ThreadPool.QueueUserWorkItem(delegate(object state)
                {
                    Thread cur = Thread.CurrentThread;
                    ThreadPriority prev = cur.Priority;
                    try
                    {
                        cur.Priority = ThreadPriority.AboveNormal;
                        HandleClient(accepted);
                    }
                    finally
                    {
                        try { cur.Priority = prev; } catch { }
                    }
                });
            }
        }

        private static bool IsValidHostname(string host)
        {
            if (string.IsNullOrEmpty(host) || host.Length > 253)
            {
                return false;
            }
            for (int i = 0; i < host.Length; i++)
            {
                char c = host[i];
                bool ok = (c >= 'A' && c <= 'Z')
                    || (c >= 'a' && c <= 'z')
                    || (c >= '0' && c <= '9')
                    || c == '.'
                    || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        private static string StripIpBrackets(string host)
        {
            if (string.IsNullOrEmpty(host)) return "";
            string t = host.Trim();
            if (t.Length >= 2 && t[0] == '[' && t[t.Length - 1] == ']')
            {
                return t.Substring(1, t.Length - 2);
            }
            return t;
        }

        private static bool TryParseIpLiteral(string bare, out IPAddress ip)
        {
            ip = null;
            if (string.IsNullOrEmpty(bare)) return false;
            UriHostNameType hostType = Uri.CheckHostName(bare);
            if (hostType != UriHostNameType.IPv4 && hostType != UriHostNameType.IPv6)
            {
                return false;
            }
            return IPAddress.TryParse(bare, out ip);
        }

        private static bool IsLocalHost(string host)
        {
            string bare = StripIpBrackets(host);
            if (string.Equals(bare, "localhost", StringComparison.OrdinalIgnoreCase)
                || bare.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            IPAddress ip;
            if (TryParseIpLiteral(bare, out ip))
            {
                return IPAddress.IsLoopback(ip)
                    || ip.Equals(IPAddress.Any)
                    || ip.Equals(IPAddress.IPv6Any);
            }
            return false;
        }

        internal List<IPAddress> ResolveHost(string host, int port, bool dohEnabled)
        {
            string bare = StripIpBrackets(host);
            IPAddress literalIp;
            if (TryParseIpLiteral(bare, out literalIp))
            {
                return new List<IPAddress> { literalIp };
            }
            if (string.Equals(bare, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                return new List<IPAddress> { IPAddress.Loopback };
            }
            if (!IsValidHostname(bare))
            {
                throw new ArgumentException("Invalid target hostname");
            }

            string key = bare.ToLowerInvariant();
            if (dohEnabled)
            {
                List<IPAddress> staleHit = null;
                _dohCacheLock.EnterReadLock();
                try
                {
                    DohCacheEntry cached;
                    if (_dohCache.TryGetValue(key, out cached)
                        && cached.Addresses != null
                        && cached.Addresses.Count > 0)
                    {
                        DateTime now = DateTime.UtcNow;
                        if (now < cached.FreshUntilUtc)
                        {
                            return new List<IPAddress>(cached.Addresses);
                        }
                        if (now < cached.StaleUntilUtc)
                        {
                            staleHit = new List<IPAddress>(cached.Addresses);
                        }
                    }
                }
                finally
                {
                    _dohCacheLock.ExitReadLock();
                }

                if (staleHit != null)
                {
                    EnqueueDohRefresh(key);
                    return staleHit;
                }

                int ttlSecs;
                List<IPAddress> dohIps = QueryDoh(key, out ttlSecs);
                if (dohIps != null && dohIps.Count > 0)
                {
                    StoreDohEntry(key, dohIps, ttlSecs);
                    return dohIps;
                }
            }

            IPAddress[] sysAddrs = Dns.GetHostAddresses(bare);
            List<IPAddress> v4 = new List<IPAddress>();
            List<IPAddress> v6 = new List<IPAddress>();
            for (int i = 0; i < sysAddrs.Length; i++)
            {
                IPAddress ip = sysAddrs[i];
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    if (!v4.Contains(ip)) v4.Add(ip);
                }
                else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    if (!v6.Contains(ip)) v6.Add(ip);
                }
            }
            v4.AddRange(v6);
            if (v4.Count == 0)
            {
                throw new SocketException((int)SocketError.HostNotFound);
            }
            return v4;
        }

        private List<IPAddress> QueryDoh(string hostLower, out int ttlSecs)
        {
            ttlSecs = 60;
            int count = DohEndpoints.Length;
            int start = Math.Abs(Interlocked.CompareExchange(ref _dohServerIdx, 0, 0)) % count;

            for (int offset = 0; offset < count; offset++)
            {
                int idx = (start + offset) % count;
                string url = DohEndpoints[idx] + "?name=" + Uri.EscapeDataString(hostLower) + "&type=A";
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "GET";
                    req.Proxy = null;
                    req.Timeout = DohTimeoutMs;
                    req.ReadWriteTimeout = DohTimeoutMs;
                    req.Accept = "application/dns-json";
                    req.UserAgent = "SoundCloudDesktop/1.0";

                    string body;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream stream = resp.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        body = reader.ReadToEnd();
                    }

                    JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    Dictionary<string, object> root = json.DeserializeObject(body) as Dictionary<string, object>;
                    if (root == null || !root.ContainsKey("Answer")) continue;

                    object answerObj = root["Answer"];
                    object[] answers = answerObj as object[];
                    if (answers == null)
                    {
                        ArrayList list = answerObj as ArrayList;
                        if (list != null) answers = list.ToArray();
                    }
                    if (answers == null || answers.Length == 0) continue;

                    List<IPAddress> ips = new List<IPAddress>();
                    int? minTtl = null;
                    for (int i = 0; i < answers.Length; i++)
                    {
                        Dictionary<string, object> ans = answers[i] as Dictionary<string, object>;
                        if (ans == null) continue;

                        object typeObj;
                        if (!ans.TryGetValue("type", out typeObj) || typeObj == null) continue;
                        int rrType;
                        try { rrType = Convert.ToInt32(typeObj, CultureInfo.InvariantCulture); }
                        catch { continue; }
                        if (rrType != 1) continue;

                        object dataObj;
                        if (!ans.TryGetValue("data", out dataObj) || dataObj == null) continue;
                        string dataStr = Convert.ToString(dataObj, CultureInfo.InvariantCulture);
                        if (string.IsNullOrWhiteSpace(dataStr)) continue;

                        IPAddress parsedIp;
                        if (IPAddress.TryParse(dataStr.Trim(), out parsedIp)
                            && parsedIp.AddressFamily == AddressFamily.InterNetwork)
                        {
                            if (!ips.Contains(parsedIp))
                            {
                                ips.Add(parsedIp);
                            }

                            object ttlObj;
                            if (ans.TryGetValue("TTL", out ttlObj) && ttlObj != null)
                            {
                                try
                                {
                                    int t = Convert.ToInt32(ttlObj, CultureInfo.InvariantCulture);
                                    if (!minTtl.HasValue || t < minTtl.Value)
                                    {
                                        minTtl = t;
                                    }
                                }
                                catch
                                {
                                }
                            }
                        }
                    }

                    if (ips.Count > 0)
                    {
                        Interlocked.Exchange(ref _dohServerIdx, idx);
                        ttlSecs = minTtl.HasValue ? minTtl.Value : 60;
                        return ips;
                    }
                }
                catch
                {
                    // Try next DoH endpoint
                }
            }

            return null;
        }

        internal static bool FindTlsSni(byte[] payload, out int sniStart, out int sniEnd)
        {
            sniStart = 0;
            sniEnd = 0;
            if (payload == null || payload.Length < 4 || payload[0] != 0x01)
            {
                return false;
            }

            int hsLen = (payload[1] << 16) | (payload[2] << 8) | payload[3];
            int end = Math.Min(payload.Length, 4 + hsLen);

            // ClientHello: legacy_version (2) + random (32)
            int pos = 4 + 34;
            if (pos >= end)
            {
                return false;
            }

            // legacy_session_id
            int sidLen = payload[pos];
            pos += 1 + sidLen;
            if (pos + 2 > end)
            {
                return false;
            }

            // cipher_suites
            int csLen = (payload[pos] << 8) | payload[pos + 1];
            pos += 2 + csLen;
            if (pos >= end)
            {
                return false;
            }

            // compression_methods
            int compLen = payload[pos];
            pos += 1 + compLen;
            if (pos + 2 > end)
            {
                return false;
            }

            // extensions
            int extTotalLen = (payload[pos] << 8) | payload[pos + 1];
            pos += 2;
            int extEnd = Math.Min(end, pos + extTotalLen);

            while (pos + 4 <= extEnd)
            {
                int extType = (payload[pos] << 8) | payload[pos + 1];
                int extLen = (payload[pos + 2] << 8) | payload[pos + 3];
                pos += 4;
                int thisExtEnd = pos + extLen;
                if (thisExtEnd > extEnd)
                {
                    return false;
                }

                if (extType == 0x0000)
                {
                    if (pos + 2 > thisExtEnd)
                    {
                        return false;
                    }
                    int listLen = (payload[pos] << 8) | payload[pos + 1];
                    int sPos = pos + 2;
                    int listEnd = Math.Min(thisExtEnd, sPos + listLen);
                    while (sPos + 3 <= listEnd)
                    {
                        byte nameType = payload[sPos];
                        int nameLen = (payload[sPos + 1] << 8) | payload[sPos + 2];
                        sPos += 3;
                        int nameEnd = sPos + nameLen;
                        if (nameEnd > listEnd)
                        {
                            return false;
                        }
                        if (nameType == 0x00 && nameLen > 0)
                        {
                            sniStart = sPos;
                            sniEnd = nameEnd;
                            return true;
                        }
                        sPos = nameEnd;
                    }
                    return false;
                }

                pos = thisExtEnd;
            }

            return false;
        }

        internal static List<byte[]> BuildTlsRecords(byte verHi, byte verLo, byte[] payload, int[] splitPoints)
        {
            List<byte[]> result = new List<byte[]>();
            if (payload == null || payload.Length == 0)
            {
                result.Add(new byte[] { 0x16, verHi, verLo, 0, 0 });
                return result;
            }

            List<int> pts = NormalizeSplitPoints(splitPoints, payload.Length);
            pts.Add(payload.Length);

            int prev = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                int pt = pts[i];
                int cursor = prev;
                while (cursor < pt)
                {
                    int chunkEnd = Math.Min(cursor + MaxTlsRecordPayload, pt);
                    int chunkLen = chunkEnd - cursor;
                    byte[] rec = new byte[5 + chunkLen];
                    rec[0] = 0x16;
                    rec[1] = verHi;
                    rec[2] = verLo;
                    rec[3] = (byte)((chunkLen >> 8) & 0xFF);
                    rec[4] = (byte)(chunkLen & 0xFF);
                    Buffer.BlockCopy(payload, cursor, rec, 5, chunkLen);
                    result.Add(rec);
                    cursor = chunkEnd;
                }
                prev = pt;
            }

            return result;
        }

        private static List<byte[]> SliceRawChunks(byte[] data, int offset, int length, int[] splitPoints)
        {
            List<byte[]> result = new List<byte[]>();
            if (data == null || length <= 0)
            {
                return result;
            }

            List<int> pts = NormalizeSplitPoints(splitPoints, length);
            pts.Add(length);

            int prev = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                int pt = pts[i];
                int chunkLen = pt - prev;
                byte[] chunk = new byte[chunkLen];
                Buffer.BlockCopy(data, offset + prev, chunk, 0, chunkLen);
                result.Add(chunk);
                prev = pt;
            }
            return result;
        }

        private static List<int> NormalizeSplitPoints(int[] splitPoints, int totalLen)
        {
            List<int> pts = new List<int>();
            if (splitPoints != null)
            {
                for (int i = 0; i < splitPoints.Length; i++)
                {
                    int p = splitPoints[i];
                    if (p > 0 && p < totalLen)
                    {
                        pts.Add(p);
                    }
                }
            }
            pts.Sort();
            List<int> dedup = new List<int>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                if (i == 0 || pts[i] != pts[i - 1])
                {
                    dedup.Add(pts[i]);
                }
            }
            return dedup;
        }

        internal static List<byte[]> FragmentClientHello(byte[] record, BypassStrategy strategy)
        {
            if (strategy == BypassStrategy.Direct
                || record == null
                || record.Length < 6
                || record[0] != 0x16
                || record[1] != 0x03)
            {
                byte[] copy = new byte[record != null ? record.Length : 0];
                if (copy.Length > 0) Buffer.BlockCopy(record, 0, copy, 0, copy.Length);
                return new List<byte[]> { copy };
            }

            int recLen = (record[3] << 8) | record[4];
            if (record.Length < 5 + recLen || record[5] != 0x01)
            {
                byte[] copy = new byte[record.Length];
                Buffer.BlockCopy(record, 0, copy, 0, copy.Length);
                return new List<byte[]> { copy };
            }

            byte verHi = record[1];
            byte verLo = record[2];
            byte[] payload = new byte[recLen];
            Buffer.BlockCopy(record, 5, payload, 0, recLen);

            int trailingLen = record.Length - (5 + recLen);
            int sniStart;
            int sniEnd;
            bool hasSni = FindTlsSni(payload, out sniStart, out sniEnd);

            List<byte[]> chunks;
            if (strategy == BypassStrategy.TlsRecordSplitSni)
            {
                if (hasSni)
                {
                    int mid = Math.Min(sniEnd, sniStart + Math.Max(2, (sniEnd - sniStart) / 2));
                    chunks = BuildTlsRecords(verHi, verLo, payload, new int[] { Math.Min(sniStart + 1, sniEnd), mid });
                }
                else
                {
                    chunks = BuildTlsRecords(verHi, verLo, payload, new int[] { payload.Length / 2 });
                }
            }
            else if (strategy == BypassStrategy.TlsMultiFragment)
            {
                if (hasSni)
                {
                    int step = Math.Max(3, (sniEnd - sniStart) / 4);
                    List<int> pts = new List<int>(6);
                    for (int p = sniStart; p < sniEnd; p += step)
                    {
                        pts.Add(p);
                    }
                    pts.Add(sniEnd);
                    chunks = BuildTlsRecords(verHi, verLo, payload, pts.ToArray());
                }
                else
                {
                    chunks = BuildTlsRecords(verHi, verLo, payload, new int[] { payload.Length / 2 });
                }
            }
            else if (strategy == BypassStrategy.TcpSplitSni)
            {
                int recTotal = 5 + recLen;
                if (hasSni)
                {
                    int mid = Math.Min(sniEnd, sniStart + Math.Max(2, (sniEnd - sniStart) / 2));
                    chunks = SliceRawChunks(record, 0, recTotal, new int[] { 5 + Math.Min(sniStart + 1, sniEnd), 5 + mid });
                }
                else
                {
                    chunks = SliceRawChunks(record, 0, recTotal, new int[] { recTotal / 2 });
                }
            }
            else
            {
                byte[] recSlice = new byte[5 + recLen];
                Buffer.BlockCopy(record, 0, recSlice, 0, 5 + recLen);
                chunks = new List<byte[]> { recSlice };
            }

            if (trailingLen > 0)
            {
                byte[] trailing = new byte[trailingLen];
                Buffer.BlockCopy(record, 5 + recLen, trailing, 0, trailingLen);
                chunks.Add(trailing);
            }

            return chunks;
        }

        private static bool TryParseHostPort(string authority, int defaultPort, out string host, out int port)
        {
            host = "";
            port = 0;
            if (string.IsNullOrWhiteSpace(authority)) return false;
            string trimmed = authority.Trim();

            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                int endBracket = trimmed.IndexOf(']');
                if (endBracket <= 1) return false;
                host = trimmed.Substring(1, endBracket - 1);
                string after = trimmed.Substring(endBracket + 1);
                if (after.Length == 0)
                {
                    port = defaultPort;
                }
                else if (after.StartsWith(":", StringComparison.Ordinal))
                {
                    int parsed;
                    if (!int.TryParse(after.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
                        || parsed <= 0 || parsed > 65535)
                    {
                        return false;
                    }
                    port = parsed;
                }
                else
                {
                    return false;
                }
                return !string.IsNullOrEmpty(host) && port > 0;
            }

            int colon = trimmed.LastIndexOf(':');
            if (colon > 0 && trimmed.IndexOf(':') == colon)
            {
                string h = trimmed.Substring(0, colon);
                string pStr = trimmed.Substring(colon + 1);
                int parsed;
                if (!int.TryParse(pStr, NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
                    || parsed <= 0 || parsed > 65535 || string.IsNullOrEmpty(h))
                {
                    return false;
                }
                host = h;
                port = parsed;
                return true;
            }

            host = trimmed;
            port = defaultPort;
            return port > 0;
        }

        internal static bool TryParseCustomProxyUrl(string raw, out ParsedProxyUrl parsed, out string error)
        {
            parsed = null;
            error = null;
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "Proxy URL is empty";
                return false;
            }

            string trimmed = raw.Trim();
            string lower = trimmed.ToLowerInvariant();
            bool isSocks5;
            int defaultPort;
            string rest;

            if (lower.StartsWith("http://", StringComparison.Ordinal))
            {
                isSocks5 = false;
                defaultPort = 8080;
                rest = trimmed.Substring(7);
            }
            else if (lower.StartsWith("https://", StringComparison.Ordinal))
            {
                isSocks5 = false;
                defaultPort = 443;
                rest = trimmed.Substring(8);
            }
            else if (lower.StartsWith("socks5://", StringComparison.Ordinal))
            {
                isSocks5 = true;
                defaultPort = 1080;
                rest = trimmed.Substring(9);
            }
            else if (lower.StartsWith("socks5h://", StringComparison.Ordinal))
            {
                isSocks5 = true;
                defaultPort = 1080;
                rest = trimmed.Substring(10);
            }
            else
            {
                error = "Unsupported proxy scheme (expected http://, https://, socks5://, or socks5h://)";
                return false;
            }

            int slashIdx = rest.IndexOf('/');
            string authorityPart = (slashIdx >= 0) ? rest.Substring(0, slashIdx) : rest;

            bool hasAuth = false;
            string user = "";
            string pass = "";
            string hostPort = authorityPart;

            int atIdx = authorityPart.LastIndexOf('@');
            if (atIdx >= 0)
            {
                string creds = authorityPart.Substring(0, atIdx);
                hostPort = authorityPart.Substring(atIdx + 1);
                int colonIdx = creds.IndexOf(':');
                if (colonIdx >= 0)
                {
                    user = creds.Substring(0, colonIdx);
                    pass = creds.Substring(colonIdx + 1);
                }
                else
                {
                    user = creds;
                    pass = "";
                }
                hasAuth = true;
            }

            string host;
            int port;
            if (!TryParseHostPort(hostPort, defaultPort, out host, out port))
            {
                error = "Invalid proxy host:port";
                return false;
            }

            parsed = new ParsedProxyUrl
            {
                IsSocks5 = isSocks5,
                Host = host,
                Port = port,
                Username = user,
                Password = pass,
                HasAuth = hasAuth
            };
            return true;
        }

        internal sealed class DetectedLocalProxy
        {
            public string Url;
            public string Label;
        }

        internal sealed class RegionCheckResult
        {
            public bool Ok;
            public bool Unrestricted;
            public string Country;
            public string Ip;
            public string Error;
            public string AutoProxy;
        }

        internal sealed class AutoUnlockResult
        {
            public bool Found;
            public string ProxyUrl;
            public string Label;
            public string Country;
            public string Ip;
            public string Source;
            public string Error;
        }

        internal static bool IsRestrictedCountry(string country)
        {
            if (string.IsNullOrWhiteSpace(country)) return false;
            string c = country.Trim().ToUpperInvariant();
            return c == "RU" || c == "BY" || c == "CN" || c == "IR" || c == "KP";
        }

        private static readonly int[] LocalProxyPorts = new int[] { 40000, 10808, 10809, 12334, 12335, 2080, 2081, 7890, 7891, 1080, 9050, 9150 };
        private static readonly string[] LocalProxyUrls = new string[]
        {
            "socks5h://127.0.0.1:40000",
            "socks5h://127.0.0.1:10808",
            "http://127.0.0.1:10809",
            "socks5h://127.0.0.1:12334",
            "http://127.0.0.1:12335",
            "socks5h://127.0.0.1:2080",
            "http://127.0.0.1:2081",
            "http://127.0.0.1:7890",
            "socks5h://127.0.0.1:7891",
            "socks5h://127.0.0.1:1080",
            "socks5h://127.0.0.1:9050",
            "socks5h://127.0.0.1:9150"
        };
        private static readonly string[] LocalProxyLabels = new string[]
        {
            "Cloudflare WARP (40000)",
            "v2rayN / Hiddify SOCKS5 (10808)",
            "v2rayN / Hiddify HTTP (10809)",
            "Hiddify SOCKS5 (12334)",
            "Hiddify HTTP (12335)",
            "Nekoray / NekoBox SOCKS5 (2080)",
            "Nekoray / NekoBox HTTP (2081)",
            "Clash / Mihomo HTTP (7890)",
            "Clash / Mihomo SOCKS5 (7891)",
            "Local SOCKS5 (1080)",
            "Tor SOCKS5 (9050)",
            "Tor Browser SOCKS5 (9150)"
        };

        private static bool MatchesDomainSuffix(string hostLower, string suffix)
        {
            return string.Equals(hostLower, suffix, StringComparison.OrdinalIgnoreCase)
                || hostLower.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool ShouldUseCustomProxy(string host, string proxyScope)
        {
            if (string.IsNullOrWhiteSpace(host) || IsLocalHost(host))
            {
                return false;
            }
            string scope = AppSettings.NormalizeProxyScope(proxyScope);
            if (scope == "all")
            {
                return true;
            }
            string h = StripIpBrackets(host).Trim().TrimEnd('.').ToLowerInvariant();
            if (MatchesDomainSuffix(h, "soundcloud.com")) return true;
            if (MatchesDomainSuffix(h, "sndcdn.com")) return true;
            if (MatchesDomainSuffix(h, "soundcloud.cloud")) return true;
            if (MatchesDomainSuffix(h, "lrclib.net")) return true;
            if (MatchesDomainSuffix(h, "genius.com")) return true;
            if (h == "1.1.1.1" || h == "1.0.0.1") return true;
            return false;
        }

        internal static DetectedLocalProxy AutoDetectLocalProxy(int excludePort)
        {
            for (int i = 0; i < LocalProxyPorts.Length; i++)
            {
                int port = LocalProxyPorts[i];
                if (port == excludePort) continue;
                try
                {
                    using (Socket s = ConnectIpWithTimeout(IPAddress.Loopback, port, 180))
                    {
                        if (s != null && s.Connected)
                        {
                            DetectedLocalProxy res = new DetectedLocalProxy();
                            res.Url = LocalProxyUrls[i];
                            res.Label = LocalProxyLabels[i];
                            return res;
                        }
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        internal static AutoUnlockResult AutoDetectAndApplyLocalProxy()
        {
            return AutoDetectAndApplyLocalProxy(_activePort > 0 ? _activePort : -1);
        }

        internal static AutoUnlockResult AutoDetectAndApplyLocalProxy(int excludePort)
        {
            AutoUnlockResult fallback = new AutoUnlockResult();
            fallback.Found = false;
            fallback.Error = "No unrestricted local proxy found";

            for (int i = 0; i < LocalProxyPorts.Length; i++)
            {
                int port = LocalProxyPorts[i];
                if (port == excludePort) continue;
                try
                {
                    using (Socket s = ConnectIpWithTimeout(IPAddress.Loopback, port, 180))
                    {
                        if (s == null || !s.Connected) continue;
                    }
                }
                catch
                {
                    continue;
                }

                RegionCheckResult probe = ProbeProxyCandidate(LocalProxyUrls[i], true, 2800);
                if (probe.Ok && probe.Unrestricted)
                {
                    AutoUnlockResult hit = new AutoUnlockResult();
                    hit.Found = true;
                    hit.ProxyUrl = LocalProxyUrls[i];
                    hit.Label = LocalProxyLabels[i];
                    hit.Country = probe.Country;
                    hit.Ip = probe.Ip;
                    hit.Source = "local";
                    hit.Error = "";
                    return hit;
                }
            }
            return fallback;
        }

        internal static string ParseCdnTraceCountry(string traceBody)
        {
            if (string.IsNullOrEmpty(traceBody)) return "";
            string[] lines = traceBody.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("loc=", StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring(4).Trim().ToUpperInvariant();
                }
            }
            return "";
        }

        internal static string ParseCdnTraceIp(string traceBody)
        {
            if (string.IsNullOrEmpty(traceBody)) return "";
            string[] lines = traceBody.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("ip=", StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring(3).Trim();
                }
            }
            return "";
        }

        internal static RegionCheckResult CheckExitRegion(string proxyUrlOverride)
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            RegionCheckResult res = new RegionCheckResult();
            res.Country = "";
            res.Ip = "";
            res.Error = "";
            res.AutoProxy = "";

            if (!string.IsNullOrWhiteSpace(proxyUrlOverride))
            {
                string trimmed = proxyUrlOverride.Trim();
                if (trimmed.StartsWith("socks5", StringComparison.OrdinalIgnoreCase))
                {
                    return ProbeProxyCandidate(trimmed, false, 6000);
                }
            }

            try
            {
                string proxyToUse = !string.IsNullOrWhiteSpace(proxyUrlOverride)
                    ? proxyUrlOverride.Trim()
                    : ActiveProxyUrl;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://1.1.1.1/cdn-cgi/trace");
                req.Method = "GET";
                req.Timeout = 6000;
                req.ReadWriteTimeout = 6000;
                req.UserAgent = "AuraWave/1.0";
                req.Proxy = !string.IsNullOrWhiteSpace(proxyToUse)
                    ? (IWebProxy)new WebProxy(proxyToUse)
                    : null;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream st = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                {
                    string body = sr.ReadToEnd();
                    res.Country = ParseCdnTraceCountry(body);
                    res.Ip = ParseCdnTraceIp(body);
                    res.Ok = !string.IsNullOrEmpty(res.Country);
                    res.Unrestricted = res.Ok && !IsRestrictedCountry(res.Country);
                    if (!res.Ok) res.Error = "No loc field in trace";
                }
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Unrestricted = false;
                res.Error = ex.Message;
            }
            return res;
        }

        private static RegionCheckResult ProbeProxyCandidate(string proxyUrl, bool verifySoundCloud, int timeoutMs)
        {
            RegionCheckResult res = new RegionCheckResult();
            res.Country = "";
            res.Ip = "";
            res.Error = "";
            res.AutoProxy = "";

            Socket traceSock = null;
            try
            {
                traceSock = ConnectViaCustomProxyWithTimeout(proxyUrl, "1.1.1.1", 443, timeoutMs);
                traceSock.ReceiveTimeout = timeoutMs;
                traceSock.SendTimeout = timeoutMs;

                using (NetworkStream ns = new NetworkStream(traceSock, true))
                {
                    traceSock = null;
                    using (SslStream ssl = new SslStream(ns, false))
                    {
                        ssl.AuthenticateAsClient("1.1.1.1", null, (SslProtocols)3072 | SslProtocols.Tls, false);
                        byte[] reqBytes = Encoding.ASCII.GetBytes("GET /cdn-cgi/trace HTTP/1.1\r\nHost: 1.1.1.1\r\nUser-Agent: AuraWave/1.0\r\nConnection: close\r\n\r\n");
                        ssl.Write(reqBytes, 0, reqBytes.Length);
                        ssl.Flush();

                        using (MemoryStream ms = new MemoryStream())
                        {
                            byte[] buf = new byte[2048];
                            int total = 0;
                            while (total < 16384)
                            {
                                int n = ssl.Read(buf, 0, buf.Length);
                                if (n <= 0) break;
                                ms.Write(buf, 0, n);
                                total += n;
                            }
                            string raw = Encoding.UTF8.GetString(ms.ToArray());
                            int sep = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            string body = (sep >= 0) ? raw.Substring(sep + 4) : raw;
                            res.Country = ParseCdnTraceCountry(body);
                            res.Ip = ParseCdnTraceIp(body);
                            res.Ok = !string.IsNullOrEmpty(res.Country);
                            res.Unrestricted = res.Ok && !IsRestrictedCountry(res.Country);
                            if (!res.Ok)
                            {
                                res.Error = "No loc field in trace";
                                return res;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CloseQuiet(traceSock);
                res.Ok = false;
                res.Unrestricted = false;
                res.Error = ex.Message;
                return res;
            }

            if (verifySoundCloud && res.Unrestricted)
            {
                Socket scSock = null;
                try
                {
                    scSock = ConnectViaCustomProxyWithTimeout(proxyUrl, "api-v2.soundcloud.com", 443, timeoutMs);
                    scSock.ReceiveTimeout = timeoutMs;
                    scSock.SendTimeout = timeoutMs;
                    using (NetworkStream scNs = new NetworkStream(scSock, true))
                    {
                        scSock = null;
                        using (SslStream scSsl = new SslStream(scNs, false))
                        {
                            scSsl.AuthenticateAsClient("api-v2.soundcloud.com", null, (SslProtocols)3072 | SslProtocols.Tls, false);
                        }
                    }
                }
                catch (Exception ex)
                {
                    CloseQuiet(scSock);
                    res.Unrestricted = false;
                    res.Error = "SoundCloud unreachable: " + ex.Message;
                }
            }
            return res;
        }

        internal static AutoUnlockResult ProbeForeignProxies()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }

            AutoUnlockResult noResult = new AutoUnlockResult();
            noResult.Found = false;
            noResult.Error = "No responsive foreign proxy found";

            List<string> candidates = FetchForeignProxyCandidates();
            if (candidates.Count == 0)
            {
                noResult.Error = "Could not fetch foreign proxy lists";
                return noResult;
            }

            int total = Math.Min(candidates.Count, 28);
            int workerCount = Math.Min(8, total);
            int nextIndex = -1;
            int activeWorkers = workerCount;
            int foundFlag = 0;
            object winnerLock = new object();
            AutoUnlockResult winner = null;
            ManualResetEvent doneEvent = new ManualResetEvent(false);

            for (int w = 0; w < workerCount; w++)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        while (Thread.VolatileRead(ref foundFlag) == 0)
                        {
                            int idx = Interlocked.Increment(ref nextIndex);
                            if (idx >= total) break;
                            string candidateUrl = candidates[idx];
                            RegionCheckResult r = ProbeProxyCandidate(candidateUrl, true, 2400);
                            if (r.Ok && r.Unrestricted)
                            {
                                lock (winnerLock)
                                {
                                    if (winner == null)
                                    {
                                        winner = new AutoUnlockResult();
                                        winner.Found = true;
                                        winner.ProxyUrl = candidateUrl;
                                        winner.Country = r.Country;
                                        winner.Ip = r.Ip;
                                        winner.Label = "Foreign Node (" + r.Country + ")";
                                        winner.Source = "foreign_probe";
                                        winner.Error = "";
                                        Interlocked.Exchange(ref foundFlag, 1);
                                        try { doneEvent.Set(); } catch { }
                                    }
                                }
                                break;
                            }
                        }
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref activeWorkers) == 0)
                        {
                            try { doneEvent.Set(); } catch { }
                        }
                    }
                });
            }

            doneEvent.WaitOne(8500);
            try { doneEvent.Close(); } catch { }

            lock (winnerLock)
            {
                if (winner != null) return winner;
            }
            return noResult;
        }

        private static List<string> FetchForeignProxyCandidates()
        {
            string[] feedUrls = new string[]
            {
                "https://api.proxyscrape.com/v2/?request=displayproxies&protocol=socks5&timeout=2500&country=NL,DE,US,FI,PL,GB,SE&ssl=all&anonymity=elite,anonymous",
                "https://api.proxyscrape.com/v2/?request=displayproxies&protocol=http&timeout=2500&country=NL,DE,US,FI,PL,GB,SE&ssl=yes&anonymity=elite,anonymous",
                "https://cdn.jsdelivr.net/gh/proxifly/free-proxy-list@main/proxies/countries/DE/data.txt",
                "https://cdn.jsdelivr.net/gh/proxifly/free-proxy-list@main/proxies/countries/NL/data.txt",
                "https://cdn.jsdelivr.net/gh/proxifly/free-proxy-list@main/proxies/countries/US/data.txt",
                "https://cdn.jsdelivr.net/gh/proxifly/free-proxy-list@main/proxies/countries/FI/data.txt"
            };
            bool[] defaultSocks = new bool[] { true, false, true, true, true, true };
            List<string>[] buckets = new List<string>[feedUrls.Length];
            int[] remaining = new int[] { feedUrls.Length };
            ManualResetEvent allFetched = new ManualResetEvent(false);

            for (int i = 0; i < feedUrls.Length; i++)
            {
                int slot = i;
                string feedUrl = feedUrls[i];
                bool preferSocks = defaultSocks[i];
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<string> parsedList = new List<string>();
                    try
                    {
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(feedUrl);
                        req.Method = "GET";
                        req.Timeout = 3000;
                        req.ReadWriteTimeout = 3000;
                        req.UserAgent = "AuraWave/1.0";
                        string proxyToUse = ActiveProxyUrl;
                        req.Proxy = !string.IsNullOrEmpty(proxyToUse) ? (IWebProxy)new WebProxy(proxyToUse) : null;
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        using (Stream st = resp.GetResponseStream())
                        using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                        {
                            string text = sr.ReadToEnd();
                            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int j = 0; j < lines.Length && parsedList.Count < 25; j++)
                            {
                                string normalized = NormalizeProxyCandidateLine(lines[j], preferSocks);
                                if (!string.IsNullOrEmpty(normalized))
                                {
                                    parsedList.Add(normalized);
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                    buckets[slot] = parsedList;
                    if (Interlocked.Decrement(ref remaining[0]) == 0)
                    {
                        try { allFetched.Set(); } catch { }
                    }
                });
            }

            allFetched.WaitOne(4000);
            try { allFetched.Close(); } catch { }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> merged = new List<string>();
            int maxRows = 0;
            for (int b = 0; b < buckets.Length; b++)
            {
                if (buckets[b] != null && buckets[b].Count > maxRows) maxRows = buckets[b].Count;
            }
            int limitRows = Math.Min(maxRows, 20);
            for (int r = 0; r < limitRows; r++)
            {
                for (int b = 0; b < buckets.Length; b++)
                {
                    List<string> list = buckets[b];
                    if (list != null && r < list.Count)
                    {
                        string u = list[r];
                        if (seen.Add(u))
                        {
                            merged.Add(u);
                            if (merged.Count >= 32) return merged;
                        }
                    }
                }
            }
            return merged;
        }

        private static string NormalizeProxyCandidateLine(string rawLine, bool preferSocks)
        {
            if (string.IsNullOrWhiteSpace(rawLine)) return "";
            string s = rawLine.Trim();
            if (s.StartsWith("#") || s.StartsWith("//")) return "";
            if (s.StartsWith("socks4://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("socks4a://", StringComparison.OrdinalIgnoreCase))
            {
                return "";
            }

            if (s.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                s = (preferSocks ? "socks5h://" : "http://") + s;
            }
            else if (s.StartsWith("socks5://", StringComparison.OrdinalIgnoreCase))
            {
                s = "socks5h://" + s.Substring(9);
            }

            ParsedProxyUrl parsed;
            string err;
            if (!TryParseCustomProxyUrl(s, out parsed, out err))
            {
                return "";
            }
            return s;
        }

        internal static string SearchUnblockedScTrack(string artist, string title, string clientId)
        {
            Dictionary<string, object> dict = SearchUnblockedScTrackObject(artist, title, clientId);
            return new JavaScriptSerializer().Serialize(dict);
        }

        private static string HttpGetTextFast(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Accept = "application/json";
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";
            string proxyToUse = ActiveProxyUrl;
            req.Proxy = !string.IsNullOrEmpty(proxyToUse) ? (IWebProxy)new WebProxy(proxyToUse) : null;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        private static string ResolveScTranscodingUrl(string tcUrl, string clientId)
        {
            if (string.IsNullOrEmpty(tcUrl)) return "";
            try
            {
                string sep = tcUrl.IndexOf('?') >= 0 ? "&" : "?";
                string fullUrl = string.IsNullOrEmpty(clientId)
                    ? tcUrl
                    : (tcUrl + sep + "client_id=" + Uri.EscapeDataString(clientId.Trim()));
                string json = HttpGetTextFast(fullUrl, 5000);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> obj = ser.Deserialize<Dictionary<string, object>>(json);
                string resolved = GetDictString(obj, "url");
                if (!string.IsNullOrWhiteSpace(resolved)) return resolved;
            }
            catch
            {
            }
            return tcUrl;
        }

        private static string ExtractVideoId(string rawUrl)
        {
            if (string.IsNullOrEmpty(rawUrl)) return "";
            int idx = rawUrl.IndexOf("v=", StringComparison.Ordinal);
            if (idx < 0) return "";
            int start = idx + 2;
            int end = start;
            while (end < rawUrl.Length)
            {
                char ch = rawUrl[end];
                if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_') end++;
                else break;
            }
            return (end > start) ? rawUrl.Substring(start, end - start) : "";
        }

        private static double GetDictDouble(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                try { return Convert.ToDouble(val, CultureInfo.InvariantCulture); }
                catch { }
            }
            return 0;
        }

        private static Dictionary<string, object> SearchPipedOrInvidiousObject(string cleanArtist, string cleanTitle)
        {
            string q = (!string.IsNullOrEmpty(cleanArtist) ? (cleanArtist + " " + cleanTitle + " audio") : (cleanTitle + " audio")).Trim();
            if (string.IsNullOrEmpty(q)) return null;

            string normTitle = NormalizeTrackText(cleanTitle);
            string normArtist = NormalizeTrackText(cleanArtist);
            string reqLow = cleanTitle.ToLowerInvariant();
            string[] noise = new string[] { "nightcore", "8d", "bass boosted", "sped up", "slowed", "reverb", "karaoke" };
            JavaScriptSerializer ser = new JavaScriptSerializer();

            string[] pipedHosts = new string[]
            {
                "https://pipedapi.kavin.rocks",
                "https://api.piped.private.coffee",
                "https://pipedapi.adminforge.de"
            };
            for (int h = 0; h < pipedHosts.Length; h++)
            {
                string host = pipedHosts[h];
                try
                {
                    string searchBody = HttpGetTextFast(host + "/search?q=" + Uri.EscapeDataString(q) + "&filter=music_songs", 4000);
                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(searchBody);
                    if (root == null || !root.ContainsKey("items")) continue;
                    IEnumerable items = root["items"] as IEnumerable;
                    if (items == null) continue;

                    string bestVid = "";
                    string bestTitle = "";
                    string bestUploader = "";
                    string bestThumb = "";
                    double bestDur = 0;
                    double bestScore = -1e9;
                    int checkedCount = 0;

                    foreach (object obj in items)
                    {
                        if (checkedCount++ >= 10) break;
                        Dictionary<string, object> item = obj as Dictionary<string, object>;
                        if (item == null) continue;
                        string vid = ExtractVideoId(GetDictString(item, "url"));
                        if (string.IsNullOrEmpty(vid)) continue;
                        string ct = GetDictString(item, "title");
                        string cu = GetDictString(item, "uploaderName");
                        double dur = GetDictDouble(item, "duration");
                        if (dur > 0 && dur < 20) continue;

                        string normCandT = NormalizeTrackText(ct);
                        if (!string.IsNullOrEmpty(normTitle) && !normCandT.Contains(normTitle) && !normTitle.Contains(normCandT) && ComputeTokenOverlap(normTitle, normCandT) <= 0.0)
                        {
                            continue;
                        }
                        double sc = ComputeTokenOverlap(normTitle, normCandT) * 65.0;
                        if (!string.IsNullOrEmpty(normArtist))
                        {
                            double ar = Math.Max(ComputeTokenOverlap(normArtist, NormalizeTrackText(cu)), ComputeTokenOverlap(normArtist, normCandT));
                            sc += ar * 30.0;
                        }
                        string cl = ct.ToLowerInvariant();
                        for (int n = 0; n < noise.Length; n++)
                        {
                            if (cl.Contains(noise[n]) && !reqLow.Contains(noise[n])) sc -= 30.0;
                        }
                        if (sc > bestScore)
                        {
                            bestScore = sc;
                            bestVid = vid;
                            bestTitle = ct;
                            bestUploader = cu;
                            bestThumb = GetDictString(item, "thumbnail");
                            bestDur = dur;
                        }
                    }

                    if (string.IsNullOrEmpty(bestVid)) continue;
                    string sBody = HttpGetTextFast(host + "/streams/" + Uri.EscapeDataString(bestVid), 4000);
                    Dictionary<string, object> sRoot = ser.Deserialize<Dictionary<string, object>>(sBody);
                    if (sRoot == null || !sRoot.ContainsKey("audioStreams")) continue;
                    IEnumerable streams = sRoot["audioStreams"] as IEnumerable;
                    if (streams == null) continue;

                    string audioUrl = "";
                    double bestRank = -1;
                    foreach (object stObj in streams)
                    {
                        Dictionary<string, object> st = stObj as Dictionary<string, object>;
                        if (st == null) continue;
                        string u = GetDictString(st, "url");
                        if (string.IsNullOrEmpty(u)) continue;
                        string mime = GetDictString(st, "mimeType").ToLowerInvariant();
                        double br = GetDictDouble(st, "bitrate") + (mime.Contains("audio/mp4") ? 500000.0 : 0.0);
                        if (br > bestRank)
                        {
                            bestRank = br;
                            audioUrl = u;
                        }
                    }

                    if (!string.IsNullOrEmpty(audioUrl))
                    {
                        double sd = GetDictDouble(sRoot, "duration");
                        if (sd > 0) bestDur = sd;
                        string sThumb = GetDictString(sRoot, "thumbnailUrl");
                        Dictionary<string, object> found = new Dictionary<string, object>();
                        found["found"] = true;
                        found["title"] = !string.IsNullOrEmpty(bestTitle) ? bestTitle : cleanTitle;
                        found["artist"] = !string.IsNullOrEmpty(bestUploader) ? bestUploader : cleanArtist;
                        found["artwork"] = !string.IsNullOrEmpty(sThumb) ? sThumb : bestThumb;
                        found["duration"] = Math.Round(bestDur * 1000.0, 0);
                        found["transcodingUrl"] = audioUrl;
                        found["permalink"] = "https://www.youtube.com/watch?v=" + bestVid;
                        return found;
                    }
                }
                catch
                {
                }
            }

            string[] invHosts = new string[] { "https://inv.nadeko.net", "https://invidious.nerdvpn.de" };
            for (int h = 0; h < invHosts.Length; h++)
            {
                string host = invHosts[h];
                try
                {
                    string searchBody = HttpGetTextFast(host + "/api/v1/search?q=" + Uri.EscapeDataString(q) + "&type=video", 4000);
                    ArrayList items = ser.Deserialize<ArrayList>(searchBody);
                    if (items == null) continue;

                    string bestVid = "";
                    string bestTitle = "";
                    string bestAuthor = "";
                    double bestDur = 0;
                    double bestScore = -1e9;
                    for (int i = 0; i < items.Count && i < 10; i++)
                    {
                        Dictionary<string, object> item = items[i] as Dictionary<string, object>;
                        if (item == null) continue;
                        string vid = GetDictString(item, "videoId");
                        if (string.IsNullOrEmpty(vid)) continue;
                        string ct = GetDictString(item, "title");
                        string cu = GetDictString(item, "author");
                        double dur = GetDictDouble(item, "lengthSeconds");
                        if (dur > 0 && dur < 20) continue;
                        string normCandT = NormalizeTrackText(ct);
                        if (!string.IsNullOrEmpty(normTitle) && !normCandT.Contains(normTitle) && !normTitle.Contains(normCandT) && ComputeTokenOverlap(normTitle, normCandT) <= 0.0)
                        {
                            continue;
                        }
                        double sc = ComputeTokenOverlap(normTitle, normCandT) * 65.0;
                        if (!string.IsNullOrEmpty(normArtist))
                        {
                            sc += Math.Max(ComputeTokenOverlap(normArtist, NormalizeTrackText(cu)), ComputeTokenOverlap(normArtist, normCandT)) * 30.0;
                        }
                        if (sc > bestScore)
                        {
                            bestScore = sc;
                            bestVid = vid;
                            bestTitle = ct;
                            bestAuthor = cu;
                            bestDur = dur;
                        }
                    }

                    if (string.IsNullOrEmpty(bestVid)) continue;
                    string vBody = HttpGetTextFast(host + "/api/v1/videos/" + Uri.EscapeDataString(bestVid), 4000);
                    Dictionary<string, object> vRoot = ser.Deserialize<Dictionary<string, object>>(vBody);
                    if (vRoot == null || !vRoot.ContainsKey("adaptiveFormats")) continue;
                    IEnumerable fmts = vRoot["adaptiveFormats"] as IEnumerable;
                    if (fmts == null) continue;

                    string audioUrl = "";
                    double bestRank = -1;
                    foreach (object fObj in fmts)
                    {
                        Dictionary<string, object> fmt = fObj as Dictionary<string, object>;
                        if (fmt == null) continue;
                        string typ = GetDictString(fmt, "type").ToLowerInvariant();
                        if (!typ.StartsWith("audio/", StringComparison.Ordinal)) continue;
                        string u = GetDictString(fmt, "url");
                        if (string.IsNullOrEmpty(u)) continue;
                        double br = GetDictDouble(fmt, "bitrate") + (typ.Contains("audio/mp4") ? 500000.0 : 0.0);
                        if (br > bestRank)
                        {
                            bestRank = br;
                            audioUrl = u;
                        }
                    }
                    if (!string.IsNullOrEmpty(audioUrl))
                    {
                        Dictionary<string, object> found = new Dictionary<string, object>();
                        found["found"] = true;
                        found["title"] = !string.IsNullOrEmpty(bestTitle) ? bestTitle : cleanTitle;
                        found["artist"] = !string.IsNullOrEmpty(bestAuthor) ? bestAuthor : cleanArtist;
                        found["artwork"] = "";
                        found["duration"] = Math.Round(bestDur * 1000.0, 0);
                        found["transcodingUrl"] = audioUrl;
                        found["permalink"] = "https://www.youtube.com/watch?v=" + bestVid;
                        return found;
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        internal static Dictionary<string, object> SearchUnblockedScTrackObject(string artist, string title, string clientId)
        {
            Dictionary<string, object> empty = new Dictionary<string, object>();
            empty["found"] = false;

            string cleanTitle = (title ?? "").Trim();
            string cleanArtist = (artist ?? "").Trim();
            string q1 = (cleanArtist + " " + cleanTitle).Trim();
            string q2 = cleanTitle;
            if (string.IsNullOrEmpty(q1) && string.IsNullOrEmpty(q2))
            {
                return empty;
            }

            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }

            if (!string.IsNullOrWhiteSpace(clientId))
            {
                string[] queries = (!string.IsNullOrEmpty(q2) && !string.Equals(q1, q2, StringComparison.OrdinalIgnoreCase))
                    ? new string[] { q1, q2 }
                    : new string[] { q1 };

                string normTargetTitle = NormalizeTrackText(cleanTitle);
                string normTargetArtist = NormalizeTrackText(cleanArtist);
                string reqLow = cleanTitle.ToLowerInvariant();
                string[] noise = new string[] { "nightcore", "8d", "bass boosted", "sped up", "slowed", "reverb", "karaoke" };
                JavaScriptSerializer serializer = new JavaScriptSerializer();

                for (int qi = 0; qi < queries.Length; qi++)
                {
                    string q = queries[qi];
                    if (string.IsNullOrEmpty(q)) continue;
                    try
                    {
                        string url = "https://api-v2.soundcloud.com/search/tracks?q="
                            + Uri.EscapeDataString(q)
                            + "&client_id=" + Uri.EscapeDataString(clientId.Trim())
                            + "&limit=15&linked_partitioning=1";

                        string body = HttpGetTextFast(url, 6000);
                        Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(body);
                        if (root == null || !root.ContainsKey("collection") || root["collection"] == null) continue;
                        IEnumerable items = root["collection"] as IEnumerable;
                        if (items == null) continue;

                        Dictionary<string, object> bestTrack = null;
                        int bestScore = -1;
                        string bestTranscoding = "";
                        string bestArtist = "";

                        foreach (object itemObj in items)
                        {
                            Dictionary<string, object> t = itemObj as Dictionary<string, object>;
                            if (t == null) continue;

                            string policy = GetDictString(t, "policy");
                            if (string.Equals(policy, "BLOCK", StringComparison.OrdinalIgnoreCase)) continue;
                            if (GetDictBool(t, "snipped")) continue;
                            object streamableObj;
                            if (t.TryGetValue("streamable", out streamableObj) && streamableObj is bool && !((bool)streamableObj))
                            {
                                continue;
                            }

                            string candTitle = GetDictString(t, "title");
                            if (string.IsNullOrWhiteSpace(candTitle)) continue;
                            string normCandTitle = NormalizeTrackText(candTitle);
                            if (!string.IsNullOrEmpty(normTargetTitle))
                            {
                                bool titleMatched = normCandTitle.Contains(normTargetTitle)
                                    || normTargetTitle.Contains(normCandTitle)
                                    || ComputeTokenOverlap(normTargetTitle, normCandTitle) >= 0.5;
                                if (!titleMatched) continue;
                            }

                            string transcodingUrl = PickPlayableTranscodingUrl(t);
                            if (string.IsNullOrEmpty(transcodingUrl)) continue;

                            string candArtist = "";
                            object userObj;
                            if (t.TryGetValue("user", out userObj))
                            {
                                Dictionary<string, object> u = userObj as Dictionary<string, object>;
                                if (u != null) candArtist = GetDictString(u, "username");
                            }

                            int score = 0;
                            if (string.Equals(policy, "ALLOW", StringComparison.OrdinalIgnoreCase)) score += 3;
                            if (normCandTitle == normTargetTitle) score += 4;
                            else if (normCandTitle.Contains(normTargetTitle)) score += 2;

                            if (!string.IsNullOrEmpty(normTargetArtist) && !string.IsNullOrEmpty(candArtist))
                            {
                                string normCandArtist = NormalizeTrackText(candArtist);
                                if (normCandArtist.Contains(normTargetArtist) || normTargetArtist.Contains(normCandArtist))
                                {
                                    score += 4;
                                }
                            }

                            string cl = candTitle.ToLowerInvariant();
                            for (int ni = 0; ni < noise.Length; ni++)
                            {
                                if (cl.Contains(noise[ni]) && !reqLow.Contains(noise[ni])) score -= 4;
                            }

                            if (transcodingUrl.IndexOf("progressive", StringComparison.OrdinalIgnoreCase) >= 0) score += 1;

                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestTrack = t;
                                bestTranscoding = transcodingUrl;
                                bestArtist = candArtist;
                            }
                        }

                        if (bestTrack != null)
                        {
                            string artwork = GetDictString(bestTrack, "artwork_url");
                            if (string.IsNullOrEmpty(artwork))
                            {
                                object userObj;
                                if (bestTrack.TryGetValue("user", out userObj))
                                {
                                    Dictionary<string, object> u = userObj as Dictionary<string, object>;
                                    if (u != null) artwork = GetDictString(u, "avatar_url");
                                }
                            }
                            if (!string.IsNullOrEmpty(artwork))
                            {
                                artwork = artwork.Replace("-large.", "-t500x500.");
                            }

                            double durationMs = GetDictDouble(bestTrack, "duration");
                            string resolvedUrl = ResolveScTranscodingUrl(bestTranscoding, clientId);

                            Dictionary<string, object> found = new Dictionary<string, object>();
                            found["found"] = true;
                            found["title"] = GetDictString(bestTrack, "title");
                            found["artist"] = !string.IsNullOrEmpty(bestArtist) ? bestArtist : cleanArtist;
                            found["artwork"] = artwork ?? "";
                            found["duration"] = Math.Round(durationMs, 0);
                            found["transcodingUrl"] = resolvedUrl;
                            found["permalink"] = GetDictString(bestTrack, "permalink_url");
                            return found;
                        }
                    }
                    catch
                    {
                    }
                }
            }

            Dictionary<string, object> alt = SearchPipedOrInvidiousObject(cleanArtist, cleanTitle);
            if (alt != null) return alt;

            return empty;
        }

        private static string PickPlayableTranscodingUrl(Dictionary<string, object> track)
        {
            object mediaObj;
            if (track == null || !track.TryGetValue("media", out mediaObj)) return "";
            Dictionary<string, object> media = mediaObj as Dictionary<string, object>;
            if (media == null || !media.ContainsKey("transcodings") || media["transcodings"] == null) return "";

            IEnumerable list = media["transcodings"] as IEnumerable;
            if (list == null) return "";

            string progressiveUrl = "";
            string hlsUrl = "";
            string fallbackUrl = "";

            foreach (object tcObj in list)
            {
                Dictionary<string, object> tc = tcObj as Dictionary<string, object>;
                if (tc == null) continue;
                if (GetDictBool(tc, "snipped")) continue;
                string url = GetDictString(tc, "url");
                if (string.IsNullOrEmpty(url)) continue;

                string proto = "";
                object fmtObj;
                if (tc.TryGetValue("format", out fmtObj))
                {
                    Dictionary<string, object> fmt = fmtObj as Dictionary<string, object>;
                    if (fmt != null) proto = GetDictString(fmt, "protocol");
                }

                if (string.Equals(proto, "progressive", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(progressiveUrl)) progressiveUrl = url;
                }
                else if (string.Equals(proto, "hls", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(hlsUrl)) hlsUrl = url;
                }
                else if (string.IsNullOrEmpty(fallbackUrl))
                {
                    fallbackUrl = url;
                }
            }

            if (!string.IsNullOrEmpty(progressiveUrl)) return progressiveUrl;
            if (!string.IsNullOrEmpty(hlsUrl)) return hlsUrl;
            return fallbackUrl;
        }

        private static string NormalizeTrackText(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            bool lastSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = char.ToLowerInvariant(s[i]);
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                    lastSpace = false;
                }
                else if (!lastSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    lastSpace = true;
                }
            }
            return sb.ToString().Trim();
        }

        private static double ComputeTokenOverlap(string a, string b)
        {
            string[] ta = a.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string[] tb = b.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (ta.Length == 0 || tb.Length == 0) return 0.0;

            HashSet<string> setB = new HashSet<string>(tb, StringComparer.OrdinalIgnoreCase);
            int matched = 0;
            for (int i = 0; i < ta.Length; i++)
            {
                if (setB.Contains(ta[i])) matched++;
            }
            return (double)matched / (double)Math.Min(ta.Length, tb.Length);
        }

        private static string GetDictString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val, CultureInfo.InvariantCulture);
            }
            return "";
        }

        private static bool GetDictBool(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                if (val is bool) return (bool)val;
                bool parsed;
                if (bool.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out parsed)) return parsed;
            }
            return false;
        }

        private static Socket ConnectTcpWithTimeout(string host, int port, int timeoutMs)
        {
            string bare = StripIpBrackets(host);
            IPAddress literal;
            IPAddress[] addrs;
            if (TryParseIpLiteral(bare, out literal))
            {
                addrs = new IPAddress[] { literal };
            }
            else
            {
                addrs = Dns.GetHostAddresses(bare);
            }

            Exception lastErr = null;
            for (int i = 0; i < addrs.Length; i++)
            {
                try
                {
                    return ConnectIpWithTimeout(addrs[i], port, timeoutMs);
                }
                catch (Exception ex)
                {
                    lastErr = ex;
                }
            }
            if (lastErr != null) throw lastErr;
            throw new SocketException((int)SocketError.HostNotFound);
        }

        private static Socket ConnectIpWithTimeout(IPAddress ip, int port, int timeoutMs)
        {
            Socket sock = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                IAsyncResult ar = sock.BeginConnect(ip, port, null, null);
                bool signaled = ar.AsyncWaitHandle.WaitOne(timeoutMs, false);
                if (!signaled)
                {
                    try { sock.Close(); } catch { }
                    try { ar.AsyncWaitHandle.Close(); } catch { }
                    throw new SocketException((int)SocketError.TimedOut);
                }
                sock.EndConnect(ar);
                sock.NoDelay = true;
                return sock;
            }
            catch
            {
                CloseQuiet(sock);
                throw;
            }
        }

        private static void SendAll(Socket sock, byte[] data, int offset, int count)
        {
            int sent = 0;
            while (sent < count)
            {
                int n = sock.Send(data, offset + sent, count - sent, SocketFlags.None);
                if (n <= 0)
                {
                    throw new IOException("Socket send failed");
                }
                sent += n;
            }
        }

        private static void SendAll(Socket sock, byte[] data)
        {
            if (data == null || data.Length == 0) return;
            SendAll(sock, data, 0, data.Length);
        }

        private static void ReadExact(Socket sock, byte[] buf, int offset, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = sock.Receive(buf, offset + read, count - read, SocketFlags.None);
                if (n <= 0)
                {
                    throw new EndOfStreamException("Unexpected EOF");
                }
                read += n;
            }
        }

        private static Socket ConnectViaCustomProxy(string proxyUrl, string targetHost, int targetPort)
        {
            return ConnectViaCustomProxyWithTimeout(proxyUrl, targetHost, targetPort, ConnectTimeoutMs);
        }

        private static Socket ConnectViaCustomProxyWithTimeout(string proxyUrl, string targetHost, int targetPort, int timeoutMs)
        {
            ParsedProxyUrl parsed;
            string err;
            if (!TryParseCustomProxyUrl(proxyUrl, out parsed, out err))
            {
                throw new ArgumentException(err);
            }

            Socket sock = ConnectTcpWithTimeout(parsed.Host, parsed.Port, timeoutMs);
            try
            {
                sock.NoDelay = true;
                sock.ReceiveTimeout = timeoutMs;
                sock.SendTimeout = timeoutMs;

                if (parsed.IsSocks5)
                {
                    if (parsed.HasAuth)
                    {
                        SendAll(sock, new byte[] { 0x05, 0x02, 0x00, 0x02 });
                    }
                    else
                    {
                        SendAll(sock, new byte[] { 0x05, 0x01, 0x00 });
                    }

                    byte[] choice = new byte[2];
                    ReadExact(sock, choice, 0, 2);
                    if (choice[0] != 0x05)
                    {
                        throw new IOException("Invalid SOCKS5 greeting");
                    }

                    if (choice[1] == 0x02)
                    {
                        if (!parsed.HasAuth)
                        {
                            throw new UnauthorizedAccessException("SOCKS5 auth required");
                        }
                        byte[] ub = Encoding.UTF8.GetBytes(parsed.Username ?? "");
                        byte[] pb = Encoding.UTF8.GetBytes(parsed.Password ?? "");
                        if (ub.Length > 255 || pb.Length > 255)
                        {
                            throw new ArgumentException("SOCKS5 credentials too long");
                        }
                        byte[] authReq = new byte[3 + ub.Length + pb.Length];
                        authReq[0] = 0x01;
                        authReq[1] = (byte)ub.Length;
                        Buffer.BlockCopy(ub, 0, authReq, 2, ub.Length);
                        authReq[2 + ub.Length] = (byte)pb.Length;
                        Buffer.BlockCopy(pb, 0, authReq, 3 + ub.Length, pb.Length);
                        SendAll(sock, authReq);

                        byte[] authResp = new byte[2];
                        ReadExact(sock, authResp, 0, 2);
                        if (authResp[1] != 0x00)
                        {
                            throw new UnauthorizedAccessException("SOCKS5 auth rejected");
                        }
                    }
                    else if (choice[1] != 0x00)
                    {
                        throw new UnauthorizedAccessException("SOCKS5 auth method unsupported");
                    }

                    // CONNECT with ATYP=0x03 (remote DNS)
                    byte[] hb = Encoding.UTF8.GetBytes(targetHost);
                    if (hb.Length == 0 || hb.Length > 255)
                    {
                        throw new ArgumentException("Invalid target host length");
                    }
                    byte[] req = new byte[7 + hb.Length];
                    req[0] = 0x05;
                    req[1] = 0x01;
                    req[2] = 0x00;
                    req[3] = 0x03;
                    req[4] = (byte)hb.Length;
                    Buffer.BlockCopy(hb, 0, req, 5, hb.Length);
                    req[5 + hb.Length] = (byte)((targetPort >> 8) & 0xFF);
                    req[6 + hb.Length] = (byte)(targetPort & 0xFF);
                    SendAll(sock, req);

                    byte[] hdr = new byte[4];
                    ReadExact(sock, hdr, 0, 4);
                    if (hdr[0] != 0x05 || hdr[1] != 0x00)
                    {
                        throw new IOException("SOCKS5 connect failed with code " + hdr[1].ToString(CultureInfo.InvariantCulture));
                    }

                    if (hdr[3] == 0x01)
                    {
                        byte[] skip = new byte[6];
                        ReadExact(sock, skip, 0, 6);
                    }
                    else if (hdr[3] == 0x03)
                    {
                        byte[] lenBuf = new byte[1];
                        ReadExact(sock, lenBuf, 0, 1);
                        byte[] skip = new byte[lenBuf[0] + 2];
                        ReadExact(sock, skip, 0, skip.Length);
                    }
                    else if (hdr[3] == 0x04)
                    {
                        byte[] skip = new byte[18];
                        ReadExact(sock, skip, 0, 18);
                    }
                    else
                    {
                        throw new IOException("Invalid SOCKS5 ATYP");
                    }
                }
                else
                {
                    string authority = (targetHost.IndexOf(':') >= 0)
                        ? ("[" + targetHost + "]:" + targetPort.ToString(CultureInfo.InvariantCulture))
                        : (targetHost + ":" + targetPort.ToString(CultureInfo.InvariantCulture));

                    StringBuilder sb = new StringBuilder();
                    sb.Append("CONNECT ").Append(authority).Append(" HTTP/1.1\r\n");
                    sb.Append("Host: ").Append(authority).Append("\r\n");
                    sb.Append("Proxy-Connection: Keep-Alive\r\n");
                    if (parsed.HasAuth)
                    {
                        string rawCreds = (parsed.Username ?? "") + ":" + (parsed.Password ?? "");
                        string token = Convert.ToBase64String(Encoding.UTF8.GetBytes(rawCreds));
                        sb.Append("Proxy-Authorization: Basic ").Append(token).Append("\r\n");
                    }
                    sb.Append("\r\n");
                    SendAll(sock, Encoding.ASCII.GetBytes(sb.ToString()));

                    byte[] hdrBytes;
                    byte[] ignoredLeftover;
                    if (!ReadHttpHeader(sock, out hdrBytes, out ignoredLeftover))
                    {
                        throw new IOException("Upstream HTTP proxy closed during CONNECT");
                    }

                    string hdrText = Encoding.ASCII.GetString(hdrBytes);
                    int lineEnd = hdrText.IndexOf('\n');
                    string statusLine = (lineEnd >= 0 ? hdrText.Substring(0, lineEnd) : hdrText).TrimEnd('\r');
                    string[] statusParts = statusLine.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    int code;
                    bool ok = statusParts.Length >= 2
                        && int.TryParse(statusParts[1], NumberStyles.None, CultureInfo.InvariantCulture, out code)
                        && code >= 200 && code < 300;
                    if (!ok)
                    {
                        throw new IOException("Upstream HTTP proxy rejected CONNECT");
                    }
                }

                sock.ReceiveTimeout = 0;
                sock.SendTimeout = 0;
                return sock;
            }
            catch
            {
                CloseQuiet(sock);
                throw;
            }
        }

        private static int FindHeaderEnd(List<byte> buf)
        {
            for (int i = 0; i <= buf.Count - 4; i++)
            {
                if (buf[i] == 0x0D && buf[i + 1] == 0x0A && buf[i + 2] == 0x0D && buf[i + 3] == 0x0A)
                {
                    return i + 4;
                }
            }
            return -1;
        }

        private static bool ReadHttpHeader(Socket sock, out byte[] headerBytes, out byte[] leftover)
        {
            headerBytes = null;
            leftover = null;
            List<byte> buf = new List<byte>(1024);
            byte[] tmp = new byte[2048];

            while (true)
            {
                int end = FindHeaderEnd(buf);
                if (end >= 0)
                {
                    headerBytes = buf.GetRange(0, end).ToArray();
                    leftover = (buf.Count > end) ? buf.GetRange(end, buf.Count - end).ToArray() : new byte[0];
                    return true;
                }
                if (buf.Count >= MaxHeaderBytes)
                {
                    return false;
                }

                int maxRead = Math.Min(MaxHeaderBytes - buf.Count, tmp.Length);
                int n = sock.Receive(tmp, 0, maxRead, SocketFlags.None);
                if (n <= 0)
                {
                    return false;
                }
                for (int i = 0; i < n; i++)
                {
                    buf.Add(tmp[i]);
                }
            }
        }

        private static bool ReadInitialPayload(Socket client, byte[] leftover, out byte[] initialRecord, out byte[] extraTrailing)
        {
            initialRecord = null;
            extraTrailing = new byte[0];

            List<byte> buf = new List<byte>(leftover != null ? leftover.Length : 512);
            if (leftover != null && leftover.Length > 0)
            {
                buf.AddRange(leftover);
            }

            byte[] tmp = new byte[4096];
            while (buf.Count < 5)
            {
                int n;
                try
                {
                    n = client.Receive(tmp, 0, tmp.Length, SocketFlags.None);
                }
                catch
                {
                    if (buf.Count == 0) return false;
                    break;
                }
                if (n <= 0) break;
                for (int i = 0; i < n; i++)
                {
                    buf.Add(tmp[i]);
                }
            }

            if (buf.Count == 0)
            {
                return false;
            }

            if (buf.Count >= 5 && buf[0] == 0x16 && buf[1] == 0x03)
            {
                int recLen = (buf[3] << 8) | buf[4];
                if (recLen <= MaxTlsRecordPayload)
                {
                    int total = 5 + recLen;
                    while (buf.Count < total)
                    {
                        int need = Math.Min(total - buf.Count, tmp.Length);
                        int n = client.Receive(tmp, 0, need, SocketFlags.None);
                        if (n <= 0)
                        {
                            return false;
                        }
                        for (int i = 0; i < n; i++)
                        {
                            buf.Add(tmp[i]);
                        }
                    }

                    initialRecord = buf.GetRange(0, total).ToArray();
                    if (buf.Count > total)
                    {
                        extraTrailing = buf.GetRange(total, buf.Count - total).ToArray();
                    }
                    return true;
                }
            }

            initialRecord = buf.ToArray();
            return true;
        }

        private static string GetParentDomainKey(string hostLower)
        {
            if (string.IsNullOrEmpty(hostLower)) return null;
            if (hostLower == "sndcdn.com" || hostLower.EndsWith(".sndcdn.com", StringComparison.Ordinal))
                return "sndcdn.com";
            if (hostLower == "soundcloud.com" || hostLower.EndsWith(".soundcloud.com", StringComparison.Ordinal))
                return "soundcloud.com";
            if (hostLower == "soundcloud.cloud" || hostLower.EndsWith(".soundcloud.cloud", StringComparison.Ordinal))
                return "soundcloud.cloud";
            return null;
        }

        private void StoreDohEntry(string key, List<IPAddress> dohIps, int ttlSecs)
        {
            int clampedFresh = Math.Max(DohFreshMinSecs, Math.Min(DohFreshMaxSecs, ttlSecs));
            DateTime now = DateTime.UtcNow;
            DateTime freshUntil = now.AddSeconds(clampedFresh);
            DateTime staleUntil = now.AddSeconds(DohStaleSecs);

            _dohCacheLock.EnterWriteLock();
            try
            {
                if (_dohCache.Count > 512)
                {
                    List<string> expiredKeys = new List<string>();
                    foreach (KeyValuePair<string, DohCacheEntry> kv in _dohCache)
                    {
                        if (kv.Value.StaleUntilUtc <= now)
                        {
                            expiredKeys.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < expiredKeys.Count; i++)
                    {
                        _dohCache.Remove(expiredKeys[i]);
                    }
                    if (_dohCache.Count > 512)
                    {
                        _dohCache.Clear();
                    }
                }
                _dohCache[key] = new DohCacheEntry
                {
                    Addresses = new List<IPAddress>(dohIps),
                    FreshUntilUtc = freshUntil,
                    StaleUntilUtc = staleUntil
                };
            }
            finally
            {
                _dohCacheLock.ExitWriteLock();
            }
        }

        private void EnqueueDohRefresh(string key)
        {
            lock (_dohInFlightLock)
            {
                if (!_dohInFlight.Add(key))
                {
                    return;
                }
            }

            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    int ttlSecs;
                    List<IPAddress> dohIps = QueryDoh(key, out ttlSecs);
                    if (dohIps != null && dohIps.Count > 0)
                    {
                        StoreDohEntry(key, dohIps, ttlSecs);
                    }
                }
                catch
                {
                }
                finally
                {
                    lock (_dohInFlightLock)
                    {
                        _dohInFlight.Remove(key);
                    }
                }
            });
        }

        private List<BypassStrategy> BuildStrategyOrder(BypassConfig cfg, string hostLower)
        {
            List<BypassStrategy> order = new List<BypassStrategy>(5);
            if (!cfg.Enabled || cfg.Mode == BypassMode.Off || IsLocalHost(hostLower))
            {
                order.Add(BypassStrategy.Direct);
                return order;
            }

            if (cfg.Mode == BypassMode.Auto)
            {
                _strategyCacheLock.EnterReadLock();
                try
                {
                    BypassStrategy cached;
                    if (_strategyCache.TryGetValue(hostLower, out cached))
                    {
                        PushUnique(order, cached);
                    }
                    else
                    {
                        string parent = GetParentDomainKey(hostLower);
                        if (parent != null && _strategyCache.TryGetValue(parent, out cached))
                        {
                            PushUnique(order, cached);
                        }
                    }
                }
                finally
                {
                    _strategyCacheLock.ExitReadLock();
                }

                PushUnique(order, BypassStrategy.TlsRecordSplitSni);
                PushUnique(order, BypassStrategy.TlsMultiFragment);
                PushUnique(order, BypassStrategy.TcpSplitSni);
                PushUnique(order, BypassStrategy.Direct);
            }
            else if (cfg.Mode == BypassMode.TlsRecordSplit)
            {
                PushUnique(order, BypassStrategy.TlsRecordSplitSni);
                PushUnique(order, BypassStrategy.Direct);
            }
            else if (cfg.Mode == BypassMode.TlsMultiFragment)
            {
                PushUnique(order, BypassStrategy.TlsMultiFragment);
                PushUnique(order, BypassStrategy.Direct);
            }
            else if (cfg.Mode == BypassMode.TcpSplit)
            {
                PushUnique(order, BypassStrategy.TcpSplitSni);
                PushUnique(order, BypassStrategy.Direct);
            }
            else
            {
                PushUnique(order, BypassStrategy.Direct);
            }

            return order;
        }

        private static void PushUnique(List<BypassStrategy> list, BypassStrategy strategy)
        {
            if (!list.Contains(strategy))
            {
                list.Add(strategy);
            }
        }

        private void HandleClient(Socket client)
        {
            bool handedOff = false;
            try
            {
                client.NoDelay = true;
                client.ReceiveTimeout = 10000;

                byte[] hdrBytes;
                byte[] leftover;
                if (!ReadHttpHeader(client, out hdrBytes, out leftover))
                {
                    return;
                }

                string hdrStr = Encoding.UTF8.GetString(hdrBytes);
                int nl = hdrStr.IndexOf('\n');
                string firstLine = (nl >= 0 ? hdrStr.Substring(0, nl) : hdrStr).TrimEnd('\r');
                string[] parts = firstLine.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3)
                {
                    TrySendAscii(client, "HTTP/1.1 400 Bad Request\r\n\r\n");
                    return;
                }

                string method = parts[0];
                string target = parts[1];
                string version = parts[2];

                if (string.Equals(method, "CONNECT", StringComparison.OrdinalIgnoreCase))
                {
                    string host;
                    int port;
                    if (!TryParseHostPort(target, 443, out host, out port))
                    {
                        TrySendAscii(client, "HTTP/1.1 400 Bad Request\r\n\r\n");
                        return;
                    }
                    handedOff = HandleConnect(client, host, port, leftover);
                }
                else
                {
                    handedOff = HandlePlainHttp(client, method, target, version, hdrStr, leftover);
                }
            }
            catch
            {
            }
            finally
            {
                if (!handedOff)
                {
                    CloseQuiet(client);
                }
            }
        }

        private bool HandleConnect(Socket client, string host, int port, byte[] leftover)
        {
            BypassConfig cfg = GetConfigSnapshot();

            if (!string.IsNullOrEmpty(cfg.CustomProxy) && ShouldUseCustomProxy(host, cfg.ProxyScope))
            {
                Socket customUpstream = null;
                bool sent200 = false;
                try
                {
                    customUpstream = ConnectViaCustomProxy(cfg.CustomProxy, host, port);
                    SendAll(client, Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"));
                    sent200 = true;
                    client.ReceiveTimeout = 0;
                    client.SendTimeout = 0;
                    if (leftover != null && leftover.Length > 0)
                    {
                        SendAll(customUpstream, leftover);
                    }
                    Relay(client, customUpstream);
                    return true;
                }
                catch
                {
                    CloseQuiet(customUpstream);
                    if (sent200)
                    {
                        return false;
                    }
                }
            }

            try
            {
                SendAll(client, Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"));
            }
            catch
            {
                return false;
            }

            client.ReceiveTimeout = 5000;
            byte[] initialRecord;
            byte[] extraTrailing;
            try
            {
                if (!ReadInitialPayload(client, leftover, out initialRecord, out extraTrailing))
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }

            List<IPAddress> ips;
            try
            {
                ips = ResolveHost(host, port, cfg.DohEnabled);
            }
            catch
            {
                return false;
            }
            if (ips == null || ips.Count == 0)
            {
                return false;
            }

            string hostLower = StripIpBrackets(host).ToLowerInvariant();
            List<BypassStrategy> strategies = BuildStrategyOrder(cfg, hostLower);
            int totalStrats = strategies.Count;
            byte[] serverBuf = new byte[4096];

            for (int sIdx = 0; sIdx < totalStrats; sIdx++)
            {
                BypassStrategy strategy = strategies[sIdx];
                List<byte[]> chunks = FragmentClientHello(initialRecord, strategy);

                int paceMs = (strategy == BypassStrategy.Direct) ? 0 : 1;

                bool hasFallback = (sIdx + 1 < totalStrats) && (strategy != BypassStrategy.Direct);
                int ipLimit = hasFallback ? 1 : 2;
                int attemptTimeoutMs = hasFallback ? FallbackAttemptTimeoutMs : ReadTimeoutMs;

                for (int ipIdx = 0; ipIdx < ips.Count && ipIdx < ipLimit; ipIdx++)
                {
                    Socket upstream = null;
                    try
                    {
                        upstream = ConnectIpWithTimeout(ips[ipIdx], port, attemptTimeoutMs);
                        upstream.NoDelay = true;
                        upstream.SendTimeout = attemptTimeoutMs;
                        upstream.ReceiveTimeout = attemptTimeoutMs;

                        for (int cIdx = 0; cIdx < chunks.Count; cIdx++)
                        {
                            SendAll(upstream, chunks[cIdx]);
                            if (paceMs > 0 && cIdx + 1 < chunks.Count)
                            {
                                Thread.Sleep(paceMs);
                            }
                        }

                        int n = upstream.Receive(serverBuf, 0, serverBuf.Length, SocketFlags.None);
                        if (n <= 0)
                        {
                            CloseQuiet(upstream);
                            continue;
                        }

                        // TLS Alert (0x15) on fragmented ClientHello -> fail over to next strategy
                        if (initialRecord[0] == 0x16 && serverBuf[0] == 0x15 && strategy != BypassStrategy.Direct)
                        {
                            CloseQuiet(upstream);
                            continue;
                        }

                        if (cfg.Enabled && cfg.Mode != BypassMode.Off && !IsLocalHost(hostLower))
                        {
                            _strategyCacheLock.EnterWriteLock();
                            try
                            {
                                if (_strategyCache.Count > 512)
                                {
                                    _strategyCache.Clear();
                                }
                                string parent = GetParentDomainKey(hostLower);
                                if (parent != null)
                                {
                                    _strategyCache[parent] = strategy;
                                }
                                _strategyCache[hostLower] = strategy;
                            }
                            finally
                            {
                                _strategyCacheLock.ExitWriteLock();
                            }
                        }

                        client.ReceiveTimeout = 0;
                        client.SendTimeout = 0;
                        upstream.ReceiveTimeout = 0;
                        upstream.SendTimeout = 0;

                        SendAll(client, serverBuf, 0, n);
                        if (extraTrailing != null && extraTrailing.Length > 0)
                        {
                            SendAll(upstream, extraTrailing);
                        }

                        Relay(client, upstream);
                        return true;
                    }
                    catch
                    {
                        CloseQuiet(upstream);
                    }
                }
            }

            return false;
        }

        private static bool TryParseAbsoluteHttpUri(string target, out string host, out int port, out string originPath)
        {
            host = "";
            port = 80;
            originPath = "/";
            if (string.IsNullOrEmpty(target)) return false;

            if (!target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string rest = target.Substring(7);
            int splitIdx = rest.IndexOfAny(new char[] { '/', '?' });
            string authority;
            if (splitIdx >= 0)
            {
                authority = rest.Substring(0, splitIdx);
                originPath = (rest[splitIdx] == '/') ? rest.Substring(splitIdx) : ("/" + rest.Substring(splitIdx));
            }
            else
            {
                authority = rest;
                originPath = "/";
            }

            return TryParseHostPort(authority, 80, out host, out port);
        }

        private bool HandlePlainHttp(Socket client, string method, string target, string version, string hdrStr, byte[] leftover)
        {
            string host;
            int port;
            string originPath;
            if (!TryParseAbsoluteHttpUri(target, out host, out port, out originPath))
            {
                TrySendAscii(client, "HTTP/1.1 400 Bad Request\r\n\r\n");
                return false;
            }

            BypassConfig cfg = GetConfigSnapshot();

            StringBuilder rewritten = new StringBuilder(hdrStr.Length);
            rewritten.Append(method).Append(' ').Append(originPath).Append(' ').Append(version).Append("\r\n");

            string[] lines = hdrStr.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) continue;
                int colon = line.IndexOf(':');
                if (colon > 0)
                {
                    string key = line.Substring(0, colon).Trim();
                    if (string.Equals(key, "proxy-connection", StringComparison.OrdinalIgnoreCase))
                    {
                        rewritten.Append("Connection:").Append(line.Substring(colon + 1)).Append("\r\n");
                        continue;
                    }
                }
                rewritten.Append(line).Append("\r\n");
            }
            rewritten.Append("\r\n");

            bool useCustom = !string.IsNullOrEmpty(cfg.CustomProxy) && ShouldUseCustomProxy(host, cfg.ProxyScope);
            Socket upstream = null;
            try
            {
                if (useCustom)
                {
                    try
                    {
                        upstream = ConnectViaCustomProxy(cfg.CustomProxy, host, port);
                    }
                    catch
                    {
                        CloseQuiet(upstream);
                        upstream = null;
                        useCustom = false;
                    }
                }
                if (upstream == null)
                {
                    List<IPAddress> ips = ResolveHost(host, port, cfg.DohEnabled);
                    for (int i = 0; i < ips.Count && i < 2; i++)
                    {
                        try
                        {
                            upstream = ConnectIpWithTimeout(ips[i], port, ConnectTimeoutMs);
                            break;
                        }
                        catch
                        {
                            upstream = null;
                        }
                    }
                    if (upstream == null)
                    {
                        TrySendAscii(client, "HTTP/1.1 502 Bad Gateway\r\n\r\n");
                        return false;
                    }
                }
            }
            catch
            {
                CloseQuiet(upstream);
                TrySendAscii(client, "HTTP/1.1 502 Bad Gateway\r\n\r\n");
                return false;
            }

            try
            {
                upstream.NoDelay = true;
                client.ReceiveTimeout = 0;
                client.SendTimeout = 0;
                upstream.ReceiveTimeout = 0;
                upstream.SendTimeout = 0;

                string rewrittenStr = rewritten.ToString();
                byte[] rawReq = Encoding.UTF8.GetBytes(rewrittenStr);
                bool splitHttp = cfg.Enabled
                    && cfg.Mode != BypassMode.Off
                    && !useCustom
                    && !IsLocalHost(host);

                if (splitHttp)
                {
                    int hostPos = rewrittenStr.IndexOf("\r\nhost:", StringComparison.OrdinalIgnoreCase);
                    if (hostPos >= 0)
                    {
                        int splitAt = Encoding.UTF8.GetByteCount(rewrittenStr.Substring(0, hostPos + 4));
                        if (splitAt > 0 && splitAt < rawReq.Length)
                        {
                            SendAll(upstream, rawReq, 0, splitAt);
                            Thread.Sleep(1);
                            SendAll(upstream, rawReq, splitAt, rawReq.Length - splitAt);
                        }
                        else
                        {
                            SendAll(upstream, rawReq);
                        }
                    }
                    else
                    {
                        SendAll(upstream, rawReq);
                    }
                }
                else
                {
                    SendAll(upstream, rawReq);
                }

                if (leftover != null && leftover.Length > 0)
                {
                    SendAll(upstream, leftover);
                }

                Relay(client, upstream);
                return true;
            }
            catch
            {
                CloseQuiet(upstream);
                return false;
            }
        }

        private static void CopyAndShutdown(Socket src, Socket dst)
        {
            byte[] buf = new byte[64 * 1024];
            try
            {
                while (true)
                {
                    int n = src.Receive(buf, 0, buf.Length, SocketFlags.None);
                    if (n <= 0) break;
                    SendAll(dst, buf, 0, n);
                }
            }
            catch
            {
            }
            try
            {
                dst.Shutdown(SocketShutdown.Send);
            }
            catch
            {
            }
        }

        private static void Relay(Socket client, Socket upstream)
        {
            ManualResetEvent done = new ManualResetEvent(false);
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                Thread cur = Thread.CurrentThread;
                ThreadPriority prev = cur.Priority;
                try
                {
                    cur.Priority = ThreadPriority.AboveNormal;
                    CopyAndShutdown(client, upstream);
                }
                finally
                {
                    try { cur.Priority = prev; } catch { }
                    try { done.Set(); } catch { }
                }
            });

            CopyAndShutdown(upstream, client);
            try
            {
                done.WaitOne();
                done.Close();
            }
            catch
            {
            }

            CloseQuiet(client);
            CloseQuiet(upstream);
        }

        private static void TrySendAscii(Socket sock, string text)
        {
            try
            {
                SendAll(sock, Encoding.ASCII.GetBytes(text));
            }
            catch
            {
            }
        }

        private static void CloseQuiet(Socket sock)
        {
            if (sock == null) return;
            try { sock.Close(); } catch { }
        }
    }
}
