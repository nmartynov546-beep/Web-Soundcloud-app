using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace SoundCloudDesktop
{
    internal sealed class DiscordRpcClient : IDisposable
    {
        private const string ClientId = "802958833214423081";

        private readonly object _lock = new object();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        private NamedPipeClientStream _pipe;
        private Thread _worker;
        private AutoResetEvent _wake = new AutoResetEvent(false);
        private volatile bool _stop;
        private volatile bool _enabled;
        private volatile bool _dirty;

        private string _title = "";
        private string _artist = "";
        private string _artworkUrl = "";
        private bool _playing;
        private long _startEpoch;
        private long _endEpoch;

        private string _lastSentKey = null;
        private long _lastSentStart;
        private long _lastSentEnd;
        private bool _hasConnected;

        public DiscordRpcClient(bool enabled)
        {
            _enabled = enabled;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = "DiscordRpcWorker";
            _worker.Start();
        }

        public void SetEnabled(bool enabled)
        {
            lock (_lock)
            {
                if (_enabled == enabled) return;
                _enabled = enabled;
                _dirty = true;
            }
            try { _wake.Set(); } catch { }
        }

        public void Update(string title, string artist, string artworkUrl, bool playing, double positionSec = 0, double durationSec = 0)
        {
            string normTitle = (title ?? "").Trim();
            string normArtist = (artist ?? "").Trim();
            string normArt = (artworkUrl ?? "").Trim();
            if (double.IsNaN(positionSec) || double.IsInfinity(positionSec) || positionSec < 0) positionSec = 0;
            if (double.IsNaN(durationSec) || double.IsInfinity(durationSec) || durationSec < 0) durationSec = 0;

            long nowSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long newStart = 0;
            long newEnd = 0;
            if (playing)
            {
                newStart = nowSec - (long)Math.Round(Math.Max(0.0, positionSec));
                newEnd = (durationSec > 1.0 && positionSec <= durationSec + 2.0)
                    ? newStart + (long)Math.Round(durationSec)
                    : 0;
            }

            lock (_lock)
            {
                bool metaChanged = !string.Equals(_title, normTitle, StringComparison.Ordinal) ||
                                   !string.Equals(_artist, normArtist, StringComparison.Ordinal) ||
                                   !string.Equals(_artworkUrl, normArt, StringComparison.Ordinal) ||
                                   _playing != playing;
                bool timeChanged = playing && (
                    Math.Abs(newStart - _lastSentStart) > 2 ||
                    Math.Abs(newEnd - _lastSentEnd) > 2);

                if (!metaChanged && !timeChanged) return;

                _title = normTitle;
                _artist = normArtist;
                _artworkUrl = normArt;
                _playing = playing;
                _startEpoch = newStart;
                _endEpoch = newEnd;
                _dirty = true;
            }

            try { _wake.Set(); } catch { }
        }

        private void WorkerLoop()
        {
            while (!_stop)
            {
                try
                {
                    _wake.WaitOne(2500);
                    if (_stop) break;

                    bool enabled;
                    bool dirty;
                    string title;
                    string artist;
                    string art;
                    bool playing;
                    long startEpoch;
                    long endEpoch;

                    lock (_lock)
                    {
                        enabled = _enabled;
                        dirty = _dirty;
                        title = _title;
                        artist = _artist;
                        art = _artworkUrl;
                        playing = _playing;
                        startEpoch = _startEpoch;
                        endEpoch = _endEpoch;
                    }

                    if (!enabled)
                    {
                        if (_hasConnected && _pipe != null)
                        {
                            try { SendClearActivity(); } catch { }
                            ClosePipe();
                            _lastSentKey = null;
                            lock (_lock) { _lastSentStart = 0; _lastSentEnd = 0; }
                        }
                        lock (_lock) { _dirty = false; }
                        continue;
                    }

                    string key = playing
                        ? ("1|" + title + "|" + artist + "|" + art + "|" + startEpoch + "|" + endEpoch)
                        : ("0|" + title + "|" + artist);

                    if (!dirty && _hasConnected && string.Equals(_lastSentKey, key, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!EnsureConnected())
                    {
                        continue;
                    }

                    if (string.IsNullOrEmpty(title))
                    {
                        if (!string.Equals(_lastSentKey, "CLEAR", StringComparison.Ordinal))
                        {
                            SendClearActivity();
                            _lastSentKey = "CLEAR";
                        }
                        lock (_lock) { _lastSentStart = 0; _lastSentEnd = 0; }
                    }
                    else
                    {
                        SendSetActivity(title, artist, art, playing, startEpoch, endEpoch);
                        _lastSentKey = key;
                        lock (_lock)
                        {
                            _lastSentStart = playing ? startEpoch : 0;
                            _lastSentEnd = playing ? endEpoch : 0;
                        }
                    }

                    lock (_lock) { _dirty = false; }
                }
                catch
                {
                    ClosePipe();
                    _lastSentKey = null;
                    lock (_lock) { _lastSentStart = 0; _lastSentEnd = 0; }
                }
            }

            try
            {
                if (_hasConnected && _pipe != null)
                {
                    SendClearActivity();
                }
            }
            catch { }
            ClosePipe();
        }

        private bool EnsureConnected()
        {
            if (_pipe != null && _pipe.IsConnected && _hasConnected)
            {
                return true;
            }

            ClosePipe();

            for (int i = 0; i < 10; i++)
            {
                if (_stop) return false;
                NamedPipeClientStream candidate = null;
                try
                {
                    candidate = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.None);
                    candidate.Connect(150);
                    _pipe = candidate;
                    candidate = null;

                    Dictionary<string, object> handshake = new Dictionary<string, object>();
                    handshake["v"] = 1;
                    handshake["client_id"] = ClientId;
                    WriteFrame(0, _json.Serialize(handshake));
                    int op;
                    string hsResp = ReadFrame(out op);
                    if (op != 1 || hsResp.IndexOf("READY", StringComparison.Ordinal) < 0)
                    {
                        throw new IOException("Unexpected Discord handshake reply.");
                    }
                    _hasConnected = true;
                    return true;
                }
                catch
                {
                    if (candidate != null)
                    {
                        try { candidate.Dispose(); } catch { }
                    }
                    ClosePipe();
                }
            }

            return false;
        }

        private void SendSetActivity(string title, string artist, string artUrl, bool playing, long startEpoch, long endEpoch)
        {
            Dictionary<string, object> activity = new Dictionary<string, object>();
            activity["type"] = 2; // Listening
            activity["details"] = TruncateUtf8(title, 128);
            activity["state"] = string.IsNullOrEmpty(artist)
                ? (playing ? "SoundCloud" : "Paused")
                : TruncateUtf8((playing ? "by " : "Paused \u2022 ") + artist, 128);

            if (playing && startEpoch > 0)
            {
                Dictionary<string, object> ts = new Dictionary<string, object>();
                ts["start"] = startEpoch;
                if (endEpoch > startEpoch)
                {
                    ts["end"] = endEpoch;
                }
                activity["timestamps"] = ts;
            }

            Dictionary<string, object> assets = new Dictionary<string, object>();
            assets["large_image"] = (!string.IsNullOrEmpty(artUrl) &&
                (artUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                 artUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                ? artUrl
                : "soundcloud";
            assets["large_text"] = TruncateUtf8(
                string.IsNullOrEmpty(artist) ? title : (artist + " - " + title), 128);
            assets["small_image"] = playing ? "play" : "pause";
            assets["small_text"] = playing ? "AuraWave SoundCloud" : "Paused";
            activity["assets"] = assets;

            Dictionary<string, object> args = new Dictionary<string, object>();
            args["pid"] = Process.GetCurrentProcess().Id;
            args["activity"] = activity;

            SendFrameCommand("SET_ACTIVITY", args);
        }

        private void SendClearActivity()
        {
            Dictionary<string, object> args = new Dictionary<string, object>();
            args["pid"] = Process.GetCurrentProcess().Id;
            args["activity"] = null;
            SendFrameCommand("SET_ACTIVITY", args);
        }

        private void SendFrameCommand(string cmd, Dictionary<string, object> args)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["cmd"] = cmd;
            payload["args"] = args;
            payload["nonce"] = Guid.NewGuid().ToString();
            WriteFrame(1, _json.Serialize(payload));
            int op;
            string resp = ReadFrame(out op);
            if (op == 2 || resp.IndexOf("\"evt\":\"ERROR\"", StringComparison.Ordinal) >= 0)
            {
                throw new IOException("Discord RPC rejected command: " + resp);
            }
        }

        private void WriteFrame(int op, string json)
        {
            if (_pipe == null || !_pipe.IsConnected)
            {
                throw new IOException("Discord pipe not connected.");
            }
            byte[] data = Encoding.UTF8.GetBytes(json);
            byte[] packet = new byte[8 + data.Length];
            BitConverter.GetBytes(op).CopyTo(packet, 0);
            BitConverter.GetBytes(data.Length).CopyTo(packet, 4);
            Buffer.BlockCopy(data, 0, packet, 8, data.Length);
            _pipe.Write(packet, 0, packet.Length);
            _pipe.Flush();
        }

        private string ReadFrame(out int op)
        {
            if (_pipe == null || !_pipe.IsConnected)
            {
                throw new IOException("Discord pipe not connected.");
            }
            byte[] hdr = ReadExact(8);
            op = BitConverter.ToInt32(hdr, 0);
            int len = BitConverter.ToInt32(hdr, 4);
            if (len < 0 || len > 131072)
            {
                throw new IOException("Invalid Discord IPC frame length.");
            }
            if (len == 0) return "";
            byte[] body = ReadExact(len);
            return Encoding.UTF8.GetString(body);
        }

        private byte[] ReadExact(int count)
        {
            byte[] buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int n = _pipe.Read(buf, offset, count - offset);
                if (n <= 0)
                {
                    throw new EndOfStreamException("Discord IPC pipe closed.");
                }
                offset += n;
            }
            return buf;
        }

        private void ClosePipe()
        {
            _hasConnected = false;
            if (_pipe != null)
            {
                try { _pipe.Dispose(); } catch { }
                _pipe = null;
            }
        }

        private static string TruncateUtf8(string s, int maxChars)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length <= maxChars) return s;
            return s.Substring(0, maxChars - 3) + "...";
        }

        public void Dispose()
        {
            _stop = true;
            try { _wake.Set(); } catch { }
            try
            {
                if (_worker != null && _worker.IsAlive)
                {
                    _worker.Join(500);
                }
            }
            catch { }
            try { _wake.Dispose(); } catch { }
            ClosePipe();
        }
    }
}
