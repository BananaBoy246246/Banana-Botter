using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BotEngine;

public static class BotDeckHttpServer
{
    public const int DefaultPort = 17323;
    public const int DefaultLanPort = 17324;

    public sealed class DeckBotInfo
    {
        public int slot { get; set; }
        public string name { get; set; }
        public bool joined { get; set; }
        public int actorNr { get; set; }
        public float x { get; set; }
        public float z { get; set; }
    }

    public sealed class DeckClipInfo
    {
        public int idx { get; set; }
        public string name { get; set; }
    }

    [Serializable]
    public sealed class DeckLinkedMenuInfo
    {
        public bool linked { get; set; }
        public string clientId { get; set; } = "";
        public string displayName { get; set; } = "";
        public string role { get; set; } = "user";
        public bool isAdmin { get; set; }
        public bool inRoom { get; set; }
        public string roomCode { get; set; } = "";
        public string roomHash { get; set; } = "";
        public string region { get; set; } = "";
        public int playerCount { get; set; }
        public int maxPlayers { get; set; }
        public bool isPublic { get; set; }
        public string gameMode { get; set; } = "";
        public bool isMaster { get; set; }
        public int botCount { get; set; }
        public int modCount { get; set; }
        public int pingMs { get; set; }
        public string menuVersion { get; set; } = "";
        public int updatedSecAgo { get; set; }
    }

    public sealed class DeckStatus
    {
        public bool ok { get; set; } = true;
        public bool engineOnline { get; set; } = true;
        public bool menuLinked { get; set; }
        public DeckLinkedMenuInfo linkedMenu { get; set; }
        public string room { get; set; } = "";
        public int mode { get; set; }
        public int botCount { get; set; }
        public int joinedCount { get; set; }
        public int radius { get; set; } = 3;
        public float orbitYOffset { get; set; }
        public int visualizer { get; set; }
        public int visualizerStrength { get; set; } = 5;
        public bool aiListenEnabled { get; set; }
        public int voiceFilter { get; set; }
        public string soundboardNowPlaying { get; set; } = "";
        public int emoteCount { get; set; }
        public int soundboardCount { get; set; }
        public string djNowPlaying { get; set; } = "";
        public bool djPlaying { get; set; }
        public string activeEmoteName { get; set; } = "";
        public bool hasBotSnapshots { get; set; }
        public double botSnapshotAgeSec { get; set; } = -1;
        public int botSnapshotCount { get; set; }
        public bool pcAudioLoopback { get; set; }
        public bool djPaused { get; set; }
        public bool djAutoDance { get; set; }
        public List<string> djQueue { get; set; } = new();
        public int ghostPersona { get; set; }
        public int ghostStage { get; set; }
        public bool lanEnabled { get; set; }
        public string lanUrl { get; set; } = "";
        public float anchorX { get; set; }
        public float anchorZ { get; set; }
        public string modeLabel { get; set; } = "";
        public bool trainShrink { get; set; }
        public List<DeckBotInfo> bots { get; set; } = new();
        public List<DeckClipInfo> soundboard { get; set; } = new();
        public List<DeckClipInfo> emotesSample { get; set; } = new();
        public List<string> recentLogs { get; set; } = new();
    }

    private static readonly object gate = new();
    private static readonly object snapGate = new();
    private static readonly object menuCatGate = new();
    private static string latestMenuCatalogJson = "{\"t\":\"menu_catalog\",\"features\":[]}";
    private static byte[] latestBotSnapshotPng;
    private static DateTime latestBotSnapshotUtc = DateTime.MinValue;
    private static int latestBotSnapshotCount;
    private static HttpListener listener;

    public static void SetMenuCatalogJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        lock (menuCatGate)
            latestMenuCatalogJson = json;
    }

    public static string GetMenuCatalogJson()
    {
        lock (menuCatGate)
            return latestMenuCatalogJson;
    }

    public static void SetBotSnapshotPng(byte[] png, int botCount = 0)
    {
        if (png == null || png.Length == 0 || png.Length > 4 * 1024 * 1024) return;
        lock (snapGate)
        {
            latestBotSnapshotPng = png;
            latestBotSnapshotUtc = DateTime.UtcNow;
            latestBotSnapshotCount = Math.Max(0, botCount);
        }
    }

    public static (byte[] png, double ageSec, int count) GetBotSnapshotPng()
    {
        lock (snapGate)
        {
            if (latestBotSnapshotPng == null || latestBotSnapshotPng.Length == 0)
                return (null, -1, 0);
            double age = Math.Max(0, (DateTime.UtcNow - latestBotSnapshotUtc).TotalSeconds);
            return (latestBotSnapshotPng, age, latestBotSnapshotCount);
        }
    }
    private static CancellationTokenSource cts;
    private static TcpListener lanListener;
    private static CancellationTokenSource lanCts;
    private static Func<DeckStatus> statusProvider;
    private static Func<JsonElement, (bool ok, string msg)> commandHandler;

    public static int ActivePort { get; private set; }
    public static bool IsRunning => listener != null && listener.IsListening;
    public static bool LanEnabled { get; private set; }
    public static int LanPort { get; private set; }
    public static string LanPin { get; private set; } = "";
    public static string LanUrl => LanEnabled && LanPort > 0
        ? $"http://{DetectLocalLanIp()}:{LanPort}/?pin={LanPin}"
        : "";

    public static void Start(
        Func<DeckStatus> getStatus,
        Func<JsonElement, (bool ok, string msg)> onCommand,
        int port = DefaultPort)
    {
        lock (gate)
        {
            StopLoopbackLocked();
            statusProvider = getStatus;
            commandHandler = onCommand;
            try
            {
                var l = new HttpListener();
                l.Prefixes.Add($"http://127.0.0.1:{port}/");
                l.Start();
                listener = l;
                ActivePort = port;
                cts = new CancellationTokenSource();
                var token = cts.Token;
                Task.Run(() => AcceptLoopAsync(l, token));
                Log.Write($"[deck] HTTP Control Deck listening on http://127.0.0.1:{port}/");
            }
            catch (Exception ex)
            {
                listener = null;
                ActivePort = 0;
                Log.Write($"[deck] HTTP Control Deck disabled (port {port}): {ex.Message}");
            }
        }
    }

    public static bool StartLan(int port = DefaultLanPort)
    {
        lock (gate)
        {
            StopLanLocked();
            try
            {
                if (string.IsNullOrEmpty(LanPin))
                    LanPin = Random.Shared.Next(1000, 9999).ToString();
                var tl = new TcpListener(IPAddress.Any, port);
                tl.Start();
                lanListener = tl;
                LanPort = port;
                LanEnabled = true;
                lanCts = new CancellationTokenSource();
                var token = lanCts.Token;
                Task.Run(() => AcceptLanLoopAsync(tl, token));
                Log.Write($"[deck] Phone/LAN Web Remote listening at {LanUrl}");
                return true;
            }
            catch (Exception ex)
            {
                lanListener = null;
                LanEnabled = false;
                LanPort = 0;
                Log.Write($"[deck] Phone/LAN Web Remote failed (port {port}): {ex.Message}");
                return false;
            }
        }
    }

    public static void StopLan()
    {
        lock (gate) StopLanLocked();
    }

    public static void Stop()
    {
        lock (gate)
        {
            StopLoopbackLocked();
            StopLanLocked();
        }
    }

    private static void StopLoopbackLocked()
    {
        try { cts?.Cancel(); } catch { }
        try { listener?.Stop(); } catch { }
        try { listener?.Close(); } catch { }
        listener = null;
        cts = null;
        ActivePort = 0;
    }

    private static void StopLanLocked()
    {
        try { lanCts?.Cancel(); } catch { }
        try { lanListener?.Stop(); } catch { }
        lanListener = null;
        lanCts = null;
        LanEnabled = false;
        LanPort = 0;
    }

    private static async Task AcceptLoopAsync(HttpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && l.IsListening)
        {
            HttpListenerContext ctx = null;
            try
            {
                ctx = await l.GetContextAsync().ConfigureAwait(false);
            }
            catch
            {
                if (ct.IsCancellationRequested || !l.IsListening) break;
                continue;
            }
            _ = Task.Run(() => HandleContextAsync(ctx));
        }
    }

    private static async Task HandleContextAsync(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        try
        {
            res.Headers["Access-Control-Allow-Origin"] = "http://127.0.0.1:3000";
            res.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
            res.Headers["Access-Control-Allow-Headers"] = "Content-Type, X-Pin";
            res.Headers["Cache-Control"] = "no-store";

            if (req.HttpMethod == "OPTIONS")
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            string path = (req.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
            if (path.Length == 0) path = "/";

            if (req.HttpMethod == "GET" && (path == "/" || path == "/index.html"))
            {
                byte[] htmlBytes = Encoding.UTF8.GetBytes(BuildMobileRemoteHtml());
                res.StatusCode = 200;
                res.ContentType = "text/html; charset=utf-8";
                res.ContentLength64 = htmlBytes.Length;
                await res.OutputStream.WriteAsync(htmlBytes, 0, htmlBytes.Length).ConfigureAwait(false);
                res.Close();
                return;
            }

            if (req.HttpMethod == "GET" && (path == "/api/status" || path == "/status"))
            {
                var status = InvokeStatus();
                await WriteJsonAsync(res, 200, status).ConfigureAwait(false);
                return;
            }

            if (req.HttpMethod == "GET" && path == "/api/menu/features")
            {
                byte[] bytes = Encoding.UTF8.GetBytes(GetMenuCatalogJson());
                res.StatusCode = 200;
                res.ContentType = "application/json; charset=utf-8";
                res.ContentLength64 = bytes.Length;
                await res.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                res.Close();
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/bot-snapshots")
            {
                if (req.ContentLength64 > 4 * 1024 * 1024)
                {
                    await WriteJsonAsync(res, 413, new { ok = false, error = "Snapshot exceeds 4 MB limit." }).ConfigureAwait(false);
                    return;
                }
                using var ms = new MemoryStream();
                byte[] buf = new byte[16384];
                int total = 0;
                while (true)
                {
                    int r = await req.InputStream.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false);
                    if (r <= 0) break;
                    total += r;
                    if (total > 4 * 1024 * 1024)
                    {
                        await WriteJsonAsync(res, 413, new { ok = false, error = "Snapshot exceeds 4 MB limit." }).ConfigureAwait(false);
                        return;
                    }
                    ms.Write(buf, 0, r);
                }
                int cnt = 0;
                if (int.TryParse(req.Headers["X-Bot-Count"], out int hc)) cnt = hc;
                SetBotSnapshotPng(ms.ToArray(), cnt);
                await WriteJsonAsync(res, 200, new { ok = true, bytes = total }).ConfigureAwait(false);
                return;
            }

            if (req.HttpMethod == "GET" && path == "/api/bot-snapshots")
            {
                var (png, age, _) = GetBotSnapshotPng();
                if (png == null || age > 120.0)
                {
                    await WriteJsonAsync(res, 404, new { ok = false, error = "No fresh bot snapshots cached." }).ConfigureAwait(false);
                    return;
                }
                res.StatusCode = 200;
                res.ContentType = "image/png";
                res.ContentLength64 = png.Length;
                await res.OutputStream.WriteAsync(png, 0, png.Length).ConfigureAwait(false);
                res.Close();
                return;
            }

            if (req.HttpMethod == "POST" && (path == "/api/command" || path == "/command"))
            {
                string body;
                using (var sr = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8))
                    body = await sr.ReadToEndAsync().ConfigureAwait(false);

                var (code, payload) = InvokeCommandJson(body);
                await WriteJsonAsync(res, code, payload).ConfigureAwait(false);
                return;
            }

            await WriteJsonAsync(res, 404, new { ok = false, error = "Not found." }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            try { await WriteJsonAsync(res, 500, new { ok = false, error = ex.Message }).ConfigureAwait(false); } catch { }
        }
    }

    private static async Task AcceptLanLoopAsync(TcpListener tl, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client = null;
            try
            {
                client = await tl.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                if (ct.IsCancellationRequested) break;
                continue;
            }
            _ = Task.Run(() => HandleLanClientAsync(client));
        }
    }

    private static async Task HandleLanClientAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;
                var stream = client.GetStream();
                bool isLoopback = client.Client.RemoteEndPoint is IPEndPoint ep && IPAddress.IsLoopback(ep.Address);

                byte[] headerBuf = new byte[8192];
                int readTotal = 0;
                int headerEnd = -1;
                while (readTotal < headerBuf.Length)
                {
                    int r = await stream.ReadAsync(headerBuf, readTotal, headerBuf.Length - readTotal).ConfigureAwait(false);
                    if (r <= 0) break;
                    readTotal += r;
                    string soFar = Encoding.ASCII.GetString(headerBuf, 0, readTotal);
                    headerEnd = soFar.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (headerEnd >= 0) break;
                }
                if (headerEnd < 0) return;

                string headerText = Encoding.ASCII.GetString(headerBuf, 0, headerEnd);
                string[] lines = headerText.Split("\r\n");
                if (lines.Length == 0) return;
                string[] reqParts = lines[0].Split(' ');
                if (reqParts.Length < 2) return;
                string method = reqParts[0].ToUpperInvariant();
                string rawTarget = reqParts[1];

                int qIdx = rawTarget.IndexOf('?');
                string path = (qIdx >= 0 ? rawTarget.Substring(0, qIdx) : rawTarget).TrimEnd('/').ToLowerInvariant();
                if (path.Length == 0) path = "/";
                string query = qIdx >= 0 ? rawTarget.Substring(qIdx + 1) : "";

                int contentLen = 0;
                string pinHeader = "";
                for (int i = 1; i < lines.Length; i++)
                {
                    int colon = lines[i].IndexOf(':');
                    if (colon <= 0) continue;
                    string k = lines[i].Substring(0, colon).Trim();
                    string v = lines[i].Substring(colon + 1).Trim();
                    if (k.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(v, out contentLen);
                    else if (k.Equals("X-Pin", StringComparison.OrdinalIgnoreCase))
                        pinHeader = v;
                }

                if (method == "OPTIONS")
                {
                    await WriteRawHttpAsync(stream, 204, "No Content", "text/plain", Array.Empty<byte>()).ConfigureAwait(false);
                    return;
                }

                string queryPin = ExtractQueryParam(query, "pin");
                string suppliedPin = !string.IsNullOrEmpty(pinHeader) ? pinHeader : queryPin;
                bool authed = isLoopback || (!string.IsNullOrEmpty(LanPin) && string.Equals(suppliedPin, LanPin, StringComparison.Ordinal));

                if (method == "GET" && (path == "/" || path == "/index.html"))
                {
                    byte[] htmlBytes = Encoding.UTF8.GetBytes(BuildMobileRemoteHtml());
                    await WriteRawHttpAsync(stream, 200, "OK", "text/html; charset=utf-8", htmlBytes).ConfigureAwait(false);
                    return;
                }

                if (!authed)
                {
                    byte[] err = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Invalid or missing PIN.\"}");
                    await WriteRawHttpAsync(stream, 401, "Unauthorized", "application/json; charset=utf-8", err).ConfigureAwait(false);
                    return;
                }

                if (method == "GET" && (path == "/api/status" || path == "/status"))
                {
                    byte[] json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(InvokeStatus()));
                    await WriteRawHttpAsync(stream, 200, "OK", "application/json; charset=utf-8", json).ConfigureAwait(false);
                    return;
                }

                if (method == "POST" && (path == "/api/command" || path == "/command"))
                {
                    int bodyStart = headerEnd + 4;
                    int already = Math.Max(0, readTotal - bodyStart);
                    contentLen = Math.Clamp(contentLen, 0, 8192);
                    byte[] bodyBytes = new byte[contentLen];
                    int copied = Math.Min(already, contentLen);
                    if (copied > 0) Array.Copy(headerBuf, bodyStart, bodyBytes, 0, copied);
                    int pos = copied;
                    while (pos < contentLen)
                    {
                        int r = await stream.ReadAsync(bodyBytes, pos, contentLen - pos).ConfigureAwait(false);
                        if (r <= 0) break;
                        pos += r;
                    }
                    string body = Encoding.UTF8.GetString(bodyBytes, 0, pos);
                    var (code, payload) = InvokeCommandJson(body);
                    byte[] json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
                    await WriteRawHttpAsync(stream, code, code == 200 ? "OK" : "Bad Request", "application/json; charset=utf-8", json).ConfigureAwait(false);
                    return;
                }

                byte[] nf = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Not found.\"}");
                await WriteRawHttpAsync(stream, 404, "Not Found", "application/json; charset=utf-8", nf).ConfigureAwait(false);
            }
            catch { }
        }
    }

    private static string ExtractQueryParam(string query, string key)
    {
        if (string.IsNullOrEmpty(query)) return "";
        foreach (string part in query.Split('&'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            if (part.Substring(0, eq).Equals(key, StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(part.Substring(eq + 1));
        }
        return "";
    }

    private static async Task WriteRawHttpAsync(NetworkStream stream, int code, string reason, string contentType, byte[] body)
    {
        string hdr = $"HTTP/1.1 {code} {reason}\r\n" +
                     $"Content-Type: {contentType}\r\n" +
                     $"Content-Length: {body.Length}\r\n" +
                     "Access-Control-Allow-Origin: *\r\n" +
                     "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                     "Access-Control-Allow-Headers: Content-Type, X-Pin\r\n" +
                     "Cache-Control: no-store\r\n" +
                     "Connection: close\r\n\r\n";
        byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
        await stream.WriteAsync(hdrBytes, 0, hdrBytes.Length).ConfigureAwait(false);
        if (body.Length > 0)
            await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
    }

    private static DeckStatus InvokeStatus()
    {
        try
        {
            var s = statusProvider?.Invoke() ?? new DeckStatus { ok = true, engineOnline = true };
            s.lanEnabled = LanEnabled;
            s.lanUrl = LanUrl;
            var (snapPng, snapAge, snapCount) = GetBotSnapshotPng();
            s.hasBotSnapshots = snapPng != null && snapAge >= 0 && snapAge <= 120.0;
            s.botSnapshotAgeSec = snapAge;
            s.botSnapshotCount = snapCount;
            s.pcAudioLoopback = SystemAudioLoopback.IsRunning;
            return s;
        }
        catch (Exception ex)
        {
            return new DeckStatus { ok = false, engineOnline = true, room = ex.Message };
        }
    }

    private static (int code, object payload) InvokeCommandJson(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.Length > 8192)
            return (400, new { ok = false, error = "Invalid JSON payload." });
        using var doc = JsonDocument.Parse(body);
        var handler = commandHandler;
        if (handler == null)
            return (503, new { ok = false, error = "No command handler registered." });
        var (ok, msg) = handler(doc.RootElement);
        return (ok ? 200 : 400, new { ok, message = msg });
    }

    private static async Task WriteJsonAsync(HttpListenerResponse res, int statusCode, object payload)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        res.StatusCode = statusCode;
        res.ContentType = "application/json; charset=utf-8";
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
        res.Close();
    }

    public static string DetectLocalLanIp()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ip = ua.Address.ToString();
                    if (!ip.StartsWith("127.") && !ip.StartsWith("169.254."))
                        return ip;
                }
            }
        }
        catch { }
        return "127.0.0.1";
    }

    public static (bool ok, string msg) ApplyStandardCommand(
        JsonElement cmd,
        Func<BotState> getOrCreateState,
        Action<BotState> onStateUpdated = null,
        Action<int> onPlayEmote = null)
    {
        if (!cmd.TryGetProperty("action", out var actEl) || actEl.ValueKind != JsonValueKind.String)
            return (false, "Missing 'action' field.");

        string action = (actEl.GetString() ?? "").Trim().ToLowerInvariant();
        var s = getOrCreateState();
        if (s == null) return (false, "No active bot state.");

        switch (action)
        {
            case "mode":
                {
                    if (cmd.TryGetProperty("mode", out var mEl) && mEl.TryGetInt32(out int m))
                        s.mode = Math.Clamp(m, 0, 110);
                    else if (cmd.TryGetProperty("value", out var mvEl) && mvEl.TryGetInt32(out int mv))
                        s.mode = Math.Clamp(mv, 0, 110);
                    if (cmd.TryGetProperty("radius", out var rEl) && rEl.TryGetInt32(out int r))
                        s.radius = Math.Clamp(r, 1, 15);
                    if (cmd.TryGetProperty("orbitYOffset", out var yEl) && yEl.TryGetSingle(out float yOff))
                        s.orbitYOffset = Math.Clamp(yOff, -2f, 12f);
                    if (cmd.TryGetProperty("controlMode", out var cEl) && cEl.TryGetInt32(out int cm))
                        s.formationControlMode = Math.Clamp(cm, 0, 1);
                    if (cmd.TryGetProperty("ghostPersona", out var gpEl) && gpEl.TryGetInt32(out int gp))
                        s.ghostPersona = Math.Clamp(gp, 0, 4);
                    s.freezeBots = false;
                    s.copyMovement = false;
                    onStateUpdated?.Invoke(s);
                    return (true, $"Mode set to {s.mode}");
                }
            case "ghost":
                {
                    int p = cmd.TryGetProperty("persona", out var pEl) && pEl.TryGetInt32(out int pi) ? pi : 0;
                    s.ghostPersona = Math.Clamp(p, 0, 4);
                    s.mode = BotPartyCoordinator.ModeGhostPersona;
                    s.freezeBots = false;
                    s.copyMovement = false;
                    onStateUpdated?.Invoke(s);
                    return (true, $"Ghost Persona set to #{s.ghostPersona}");
                }
            case "ghost_seq":
                {
                    s.mode = BotPartyCoordinator.ModeGhostSequencer;
                    s.ghostSeqTrigger++;
                    s.freezeBots = false;
                    s.copyMovement = false;
                    onStateUpdated?.Invoke(s);
                    return (true, "Ghost Event Sequencer started");
                }
            case "recall":
                {
                    s.tpSeq++;
                    onStateUpdated?.Invoke(s);
                    return (true, "Recalling bots");
                }
            case "dj":
                {
                    string op = cmd.TryGetProperty("op", out var opEl) && opEl.ValueKind == JsonValueKind.String
                        ? (opEl.GetString() ?? "").Trim().ToLowerInvariant()
                        : "";
                    switch (op)
                    {
                        case "play":
                            int si = cmd.TryGetProperty("index", out var ix) && ix.TryGetInt32(out int v) ? v : -1;
                            return (BotMusicDj.Play(si), BotMusicDj.IsPlaying ? $"DJ playing: {BotMusicDj.NowPlayingTitle}" : "DJ queue empty");
                        case "pause":
                            BotMusicDj.Pause();
                            return (true, "DJ paused");
                        case "resume":
                            return (BotMusicDj.Resume(), "DJ resumed");
                        case "next":
                            return (BotMusicDj.Next(), $"DJ next: {BotMusicDj.NowPlayingTitle}");
                        case "prev":
                            return (BotMusicDj.Prev(), $"DJ prev: {BotMusicDj.NowPlayingTitle}");
                        case "stop":
                            BotMusicDj.Stop();
                            return (true, "DJ stopped");
                        case "clear":
                            BotMusicDj.Clear();
                            return (true, "DJ queue cleared");
                        case "enqueue_sb":
                            if (cmd.TryGetProperty("index", out var sbi) && sbi.TryGetInt32(out int sbIdx))
                                return (BotMusicDj.EnqueueSoundboardIndex(sbIdx), $"Queued soundboard #{sbIdx}");
                            int added = BotMusicDj.EnqueueAllSoundboard();
                            return (added > 0, $"Queued {added} soundboard tracks");
                        case "enqueue_url":
                            string url = cmd.TryGetProperty("url", out var uEl) && uEl.ValueKind == JsonValueKind.String ? (uEl.GetString() ?? "") : "";
                            if (string.IsNullOrWhiteSpace(url)) return (false, "Missing 'url'.");
                            _ = Task.Run(async () => await BotMusicDj.EnqueueUrlAsync(url).ConfigureAwait(false));
                            return (true, "Downloading audio URL to DJ queue...");
                        case "autodance":
                            BotMusicDj.AutoDance = cmd.TryGetProperty("flag", out var adEl) && adEl.ValueKind == JsonValueKind.True;
                            return (true, $"DJ Auto-Dance={(BotMusicDj.AutoDance ? "ON" : "OFF")}");
                        case "loop":
                            BotMusicDj.LoopPlaylist = cmd.TryGetProperty("flag", out var lpEl) && lpEl.ValueKind == JsonValueKind.True;
                            return (true, $"DJ Loop={(BotMusicDj.LoopPlaylist ? "ON" : "OFF")}");
                        default:
                            return (false, $"Unknown DJ op '{op}'.");
                    }
                }
            case "tts":
                {
                    string text = cmd.TryGetProperty("text", out var tEl) && tEl.ValueKind == JsonValueKind.String ? (tEl.GetString() ?? "").Trim() : "";
                    if (text.Length == 0) return (false, "Missing 'text'.");
                    bool wait = cmd.TryGetProperty("waitForTarget", out var wEl) && wEl.ValueKind == JsonValueKind.True;
                    _ = AiBotBrain.SpeakTextAsync(text, wait);
                    return (true, $"Speaking TTS ({text.Length} chars)");
                }
            case "tts_stop":
                {
                    AiBotBrain.StopSpeaking();
                    return (true, "TTS stopped");
                }
            case "summon":
                {
                    s.summonSeq++;
                    s.tpSeq++;
                    onStateUpdated?.Invoke(s);
                    return (true, "Summoning bots");
                }
            case "pc_audio_loopback":
                {
                    bool on = cmd.TryGetProperty("flag", out var fEl) ? (fEl.ValueKind == JsonValueKind.True) : !SystemAudioLoopback.IsRunning;
                    s.pcAudioLoopback = on;
                    if (on)
                    {
                        bool ok = SystemAudioLoopback.Start(out string err);
                        onStateUpdated?.Invoke(s);
                        return (ok, ok ? "PC Audio Loopback: ON" : $"Loopback error: {err}");
                    }
                    SystemAudioLoopback.Stop();
                    onStateUpdated?.Invoke(s);
                    return (true, "PC Audio Loopback: OFF");
                }
            case "stop_all":
                {
                    s.emote = -1;
                    s.emoteSeq++;
                    s.pcAudioLoopback = false;
                    EmoteAudioPlayer.Stop();
                    SoundboardLibrary.StopAll();
                    BotMusicDj.Stop();
                    AiBotBrain.StopSpeaking();
                    SystemAudioLoopback.Stop();
                    onStateUpdated?.Invoke(s);
                    return (true, "Stopped all audio, emotes, DJ, and loopback");
                }
            case "emote":
                {
                    if (cmd.TryGetProperty("stop", out var stEl) && stEl.ValueKind == JsonValueKind.True)
                    {
                        s.emote = -1;
                        s.emoteSeq++;
                        EmoteAudioPlayer.Stop();
                        onStateUpdated?.Invoke(s);
                        return (true, "Emote stopped");
                    }
                    string q = cmd.TryGetProperty("text", out var tEl) && tEl.ValueKind == JsonValueKind.String
                        ? (tEl.GetString() ?? "").Trim()
                        : "";
                    if (q.Equals("stop", StringComparison.OrdinalIgnoreCase) || q == "-1")
                    {
                        s.emote = -1;
                        s.emoteSeq++;
                        EmoteAudioPlayer.Stop();
                        onStateUpdated?.Invoke(s);
                        return (true, "Emote stopped");
                    }
                    int idx = -1;
                    if (cmd.TryGetProperty("index", out var iEl) && iEl.TryGetInt32(out int ii))
                        idx = ii;
                    else if (cmd.TryGetProperty("value", out var vEl) && vEl.TryGetInt32(out int vi))
                        idx = vi;
                    else if (!int.TryParse(q, out idx) && q.Length > 0)
                    {
                        var all = FortniteEmoteCatalog.All;
                        for (int i = 0; i < all.Count; i++)
                        {
                            if (all[i].Title != null && all[i].Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                idx = i;
                                break;
                            }
                        }
                    }
                    if (idx < 0)
                    {
                        s.emote = -1;
                        s.emoteSeq++;
                        EmoteAudioPlayer.Stop();
                        onStateUpdated?.Invoke(s);
                        return (true, "Emote stopped");
                    }
                    if (idx >= FortniteEmoteCatalog.All.Count)
                        return (false, $"Emote '{q}' not found.");
                    s.emote = idx;
                    s.emoteSeq++;
                    onStateUpdated?.Invoke(s);
                    if (onPlayEmote != null) onPlayEmote(s.emote);
                    else _ = Task.Run(() => EmoteAudioPlayer.PlaySynced(s.emoteSeq, s.emote, s.emoteAudio, Math.Clamp(s.emoteVolume / 10f, 0.1f, 1.5f), s.emoteSpeed > 0.05f ? s.emoteSpeed : 1f));
                    return (true, $"Playing emote #{idx}: {FortniteEmoteCatalog.All[idx].Title}");
                }
            case "trainshrink":
                {
                    if (!s.betaUnlocked)
                    {
                        s.trainShrink = false;
                        return (false, "Train Shrink requires Beta access");
                    }
                    bool next = cmd.TryGetProperty("enabled", out var enEl) && (enEl.ValueKind == JsonValueKind.True || enEl.ValueKind == JsonValueKind.False)
                        ? enEl.GetBoolean()
                        : !s.trainShrink;
                    s.trainShrink = next;
                    if (s.trainSizeLayerMask <= 0) s.trainSizeLayerMask = 2;
                    if (s.trainScale <= 0.05f) s.trainScale = 0.38f;
                    onStateUpdated?.Invoke(s);
                    return (true, s.trainShrink ? "Train Shrink: ON" : "Train Shrink: OFF");
                }
            case "panic":
                {
                    s.tpSeq++;
                    s.emote = -1;
                    s.emoteSeq++;
                    EmoteAudioPlayer.Stop();
                    SoundboardLibrary.StopAll();
                    AiBotBrain.StopSpeaking();
                    s.trainShrink = false;
                    s.freezeBots = false;
                    s.copyMovement = false;
                    s.mode = 5;
                    onStateUpdated?.Invoke(s);
                    return (true, "Panic reset complete");
                }
            case "voicefilter":
                {
                    int idx = cmd.TryGetProperty("index", out var vEl) && vEl.TryGetInt32(out int vi) ? vi : 0;
                    idx = Math.Clamp(idx, 0, MicPipeline.VoiceFilterLabels.Length - 1);
                    s.voiceFilter = idx;
                    MicPipeline.VoiceFilterMode = idx;
                    onStateUpdated?.Invoke(s);
                    return (true, $"Voice filter set to {MicPipeline.VoiceFilterLabels[idx]}");
                }
            case "preset":
                {
                    string name = cmd.TryGetProperty("name", out var nEl) && nEl.ValueKind == JsonValueKind.String ? (nEl.GetString() ?? "").Trim().ToLowerInvariant() : "";
                    s.freezeBots = false;
                    s.copyMovement = false;
                    switch (name)
                    {
                        case "helicopter": s.mode = 15; s.radius = 4; s.orbitYOffset = 0f; break;
                        case "mech": s.mode = 17; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "mechsuit": s.mode = 71; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "partybus": s.mode = 62; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "ufobeam": s.mode = 73; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "aidance": s.mode = 30; s.radius = 3; s.visualizer = 2; s.visualizerStrength = 3; s.aiListenEnabled = true; AiBotBrain.Enabled = true; break;
                        case "visualizer": s.mode = 2; s.radius = 3; s.visualizer = 2; s.visualizerStrength = 4; break;
                        case "clock": s.mode = 75; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "tagevader": s.mode = 77; s.radius = 4; s.orbitYOffset = 0f; break;
                        case "bipedal": s.mode = 78; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "aibipedal": s.mode = 79; s.radius = 3; s.orbitYOffset = 0f; s.aiListenEnabled = true; AiBotBrain.Enabled = true; break;
                        case "slenderman": s.mode = 80; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "centaur": s.mode = 81; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "bipedaldance": s.mode = 82; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "bipedalmirror": s.mode = 83; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "bipedaltag": s.mode = 84; s.radius = 4; s.orbitYOffset = 0f; s.bipedalGait = 2; break;
                        case "scaledbipedal":
                        case "megabipedal": s.mode = 85; s.radius = 4; s.orbitYOffset = 0f; break;
                        case "kingkong": s.mode = 86; s.radius = 4; s.orbitYOffset = 0f; break;
                        case "jetpack":
                        case "wings": s.mode = 87; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "scaledspider": s.mode = 88; s.radius = 4; s.orbitYOffset = 0f; break;
                        case "throne":
                        case "chariot": s.mode = 89; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "trampoline": s.mode = 90; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "fightclub": s.mode = 91; s.radius = 4; s.orbitYOffset = 0f; break;
                        case "bipedalsquad": s.mode = 92; s.radius = 4; s.orbitYOffset = 0f; break;
                        case "bipedalpuppet": s.mode = 93; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "bees": s.mode = 9; s.radius = 3; s.orbitYOffset = 0f; break;
                        case "boombox": s.mode = 94; s.radius = 3; s.visualizer = 2; s.visualizerStrength = 4; break;
                        case "ghost":
                        case "pbbv": s.mode = 95; s.ghostPersona = 0; break;
                        case "daisy09": s.mode = 95; s.ghostPersona = 1; break;
                        case "statue": s.mode = 95; s.ghostPersona = 2; break;
                        case "j3vu": s.mode = 95; s.ghostPersona = 3; break;
                        case "banshee": s.mode = 95; s.ghostPersona = 4; break;
                        case "echoghost": s.mode = 96; break;
                        case "ghostseq": s.mode = 97; s.ghostSeqTrigger++; break;
                        default: return (false, $"Unknown preset '{name}'.");
                    }
                    onStateUpdated?.Invoke(s);
                    return (true, $"Preset '{name}' activated (mode {s.mode})");
                }
            case "soundboard":
                {
                    if (cmd.TryGetProperty("stop", out var stEl) && stEl.ValueKind == JsonValueKind.True)
                    {
                        SoundboardLibrary.StopAll();
                        return (true, "Soundboard stopped");
                    }
                    if (!cmd.TryGetProperty("index", out var iEl) || !iEl.TryGetInt32(out int idx))
                        return (false, "Missing 'index'.");
                    bool ok = SoundboardLibrary.PlayIndex(idx);
                    return ok ? (true, $"Playing soundboard #{idx}") : (false, $"Soundboard #{idx} not found");
                }
            case "visualizer":
                {
                    if (cmd.TryGetProperty("visualizer", out var vEl) && vEl.TryGetInt32(out int v))
                        s.visualizer = Math.Clamp(v, 0, 2);
                    if (cmd.TryGetProperty("strength", out var stEl) && stEl.TryGetInt32(out int st))
                        s.visualizerStrength = Math.Clamp(st, 1, 10);
                    onStateUpdated?.Invoke(s);
                    return (true, $"Visualizer mode={s.visualizer} strength={s.visualizerStrength}");
                }
            case "ailisten":
                {
                    bool en = cmd.TryGetProperty("enabled", out var eEl) && eEl.ValueKind == JsonValueKind.True;
                    s.aiListenEnabled = en;
                    AiBotBrain.Enabled = en;
                    onStateUpdated?.Invoke(s);
                    return (true, $"AI listening={(en ? "ON" : "OFF")}");
                }
            case "stop":
                {
                    s.mode = 0;
                    s.emote = -1;
                    s.emoteSeq++;
                    s.freezeBots = false;
                    s.copyMovement = false;
                    EmoteAudioPlayer.Stop();
                    SoundboardLibrary.StopAll();
                    BotMusicDj.Stop();
                    AiBotBrain.StopSpeaking();
                    VoiceParrotRecorder.Enabled = false;
                    onStateUpdated?.Invoke(s);
                    return (true, "Stopped mode, emotes, music DJ, soundboard, and TTS");
                }
            default:
                return (false, $"Unknown action '{action}'.");
        }
    }

    public static List<DeckClipInfo> BuildSoundboardList()
    {
        var list = new List<DeckClipInfo>();
        try
        {
            var entries = SoundboardLibrary.GetEntriesSnapshot();
            for (int i = 0; i < entries.Count && i < 40; i++)
                list.Add(new DeckClipInfo { idx = entries[i].Index, name = entries[i].Name });
        }
        catch { }
        return list;
    }

    public static List<DeckClipInfo> BuildEmoteSampleList(int maxCount = 600)
    {
        var list = new List<DeckClipInfo>();
        try
        {
            var all = FortniteEmoteCatalog.All;
            var seen = new HashSet<int>();
            for (int i = 0; i < all.Count && list.Count < maxCount; i++)
            {
                if (string.Equals(all[i].Category, "COLOSSAL", StringComparison.OrdinalIgnoreCase) && seen.Add(all[i].Index))
                    list.Add(new DeckClipInfo { idx = all[i].Index, name = all[i].Title ?? $"Emote #{i}" });
            }
            for (int i = 0; i < all.Count && list.Count < maxCount; i++)
            {
                if (seen.Add(all[i].Index))
                    list.Add(new DeckClipInfo { idx = all[i].Index, name = all[i].Title ?? $"Emote #{i}" });
            }
        }
        catch { }
        return list;
    }

    // Phone Remote v2 - Unslopped Frameless HTML5 App w/ Theme Switcher & Radar

    public static string BuildMobileRemoteHtml() => """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no">
<title>Banana Botter Remote</title>
<style>
  :root{--bg:#191524;--panel:#231e33;--card:#2d2740;--recess:#14111d;--hair:rgba(242,240,247,.08);--acc:#f2c72e;--accTxt:#14111c;--txt:#f2f0f7;--sec:#c2bdd4;--mut:#948ea8;}
  body[data-theme="granite"]{--bg:#664035;--panel:#7f5143;--card:#6b4337;--recess:#52332a;--hair:rgba(250,242,236,.12);--acc:#f5cb68;--accTxt:#1c1410;--txt:#faf2ec;--sec:#e2cec2;--mut:#c2aa9c;}
  body[data-theme="deepslate"]{--bg:#21242b;--panel:#2b2e35;--card:#363a43;--recess:#191b21;--hair:rgba(239,242,247,.09);--acc:#58d8cc;--accTxt:#101b1a;--txt:#eff2f7;--sec:#b8c0ce;--mut:#8a93a4;}
  body[data-theme="quartz"]{--bg:#dfd9cf;--panel:#eae5dc;--card:#f5f1ea;--recess:#d5cec2;--hair:rgba(30,27,24,.12);--acc:#b57c0c;--accTxt:#fdfbf7;--txt:#1e1b18;--sec:#4e4841;--mut:#736b61;}
  *{box-sizing:border-box;font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;-webkit-tap-highlight-color:transparent;}
  body{margin:0;background:var(--bg);color:var(--txt);padding:12px 12px 32px;transition:background .15s ease,color .15s ease;}
  .hdr{display:flex;justify-content:space-between;align-items:center;gap:8px;padding:12px 16px;background:var(--panel);border-radius:16px;margin-bottom:12px;}
  .brand{font-weight:600;font-size:16px;color:var(--txt);}
  .sub{font-size:12px;color:var(--mut);margin-top:2px;}
  .dot{display:inline-block;width:8px;height:8px;border-radius:4px;background:var(--mut);margin-right:6px;vertical-align:middle;}
  .dot.on{background:var(--acc);}
  select.th{background:var(--card);color:var(--sec);border:0;border-radius:8px;padding:6px 8px;font-size:12px;}
  .tabs{display:grid;grid-template-columns:repeat(5,1fr);gap:6px;margin-bottom:12px;}
  .tab{padding:9px 4px;border-radius:8px;border:0;background:var(--panel);color:var(--sec);font-weight:500;font-size:12px;cursor:pointer;}
  .tab.on{color:var(--acc);background:var(--card);font-weight:600;}
  .sec{display:none;background:var(--panel);border-radius:16px;padding:12px;}
  .sec.on{display:block;}
  .grid{display:grid;grid-template-columns:repeat(2,1fr);gap:8px;margin-bottom:10px;}
  button.btn{padding:11px 10px;border-radius:8px;border:0;background:var(--card);color:var(--txt);font-weight:500;font-size:13px;cursor:pointer;}
  button.btn.primary{color:var(--accTxt);background:var(--acc);font-weight:600;}
  button.btn:active{transform:scale(0.98);}
  input[type=text]{width:100%;padding:10px 12px;border-radius:8px;border:1px solid var(--hair);background:var(--recess);color:var(--txt);font-size:14px;margin-bottom:8px;outline:none;}
  .lbl{font-size:12px;color:var(--mut);margin:10px 0 6px;font-weight:500;}
  .pill{font-size:12px;color:var(--sec);background:var(--recess);padding:8px 10px;border-radius:8px;margin-bottom:8px;}
  .radar-wrap{display:flex;justify-content:center;background:var(--recess);border:1px solid var(--hair);border-radius:12px;padding:8px;margin-bottom:10px;}
  canvas#radar{width:200px;height:200px;display:block;}
  #toast{position:fixed;bottom:16px;left:50%;transform:translateX(-50%);background:var(--card);color:var(--txt);padding:8px 16px;border-radius:8px;font-size:12px;display:none;}
</style>
</head>
<body>
<div class="hdr">
  <div>
    <div class="brand"><span class="dot" id="dot"></span>Banana Botter</div>
    <div class="sub" id="st">Connecting</div>
  </div>
  <select class="th" id="themeSel" onchange="setTheme(this.value)">
    <option value="">Plum Glass</option>
    <option value="granite">Polished Granite</option>
    <option value="deepslate">Polished Deepslate</option>
    <option value="quartz">Smooth Quartz</option>
  </select>
</div>
<div class="tabs">
  <button class="tab on" onclick="showTab(0)">Deck</button>
  <button class="tab" onclick="showTab(1)">Emotes</button>
  <button class="tab" onclick="showTab(2)">Ghosts</button>
  <button class="tab" onclick="showTab(3)">DJ</button>
  <button class="tab" onclick="showTab(4)">TTS</button>
</div>

<div class="sec on" id="t0">
  <div class="radar-wrap"><canvas id="radar" width="200" height="200"></canvas></div>
  <div class="grid">
    <button class="btn primary" onclick="cmd({action:'summon'})">Summon bots</button>
    <button class="btn" onclick="cmd({action:'recall'})">Recall</button>
    <button class="btn" onclick="cmd({action:'mode',mode:5})">Follow</button>
    <button class="btn" onclick="cmd({action:'mode',mode:2})">Orbit</button>
    <button class="btn" onclick="cmd({action:'mode',mode:101})">Wall-climb parkour</button>
    <button class="btn" onclick="cmd({action:'mode',mode:102})">Punch mod</button>
    <button class="btn" onclick="cmd({action:'preset',name:'bees'})">Bee swarm</button>
    <button class="btn" onclick="cmd({action:'preset',name:'boombox'})">Boombox ring</button>
    <button class="btn" onclick="cmd({action:'preset',name:'bipedal'})">Bipedal monke</button>
    <button class="btn" onclick="cmd({action:'preset',name:'helicopter'})">Helicopter</button>
    <button class="btn" id="btnTiny" onclick="cmd({action:'trainshrink'})">Train shrink</button>
    <button class="btn" onclick="cmd({action:'panic'})">Panic reset</button>
    <button class="btn" onclick="cmd({action:'stop'})">Stop all</button>
  </div>
</div>

<div class="sec" id="t1">
  <button class="btn" style="width:100%;margin-bottom:8px" onclick="cmd({action:'emote',index:-1})">Stop emote</button>
  <input id="emsearch" type="text" placeholder="Search emotes (birdbrain, teto, colossal...)" oninput="renderEmotes()">
  <div class="lbl">Quick emotes</div>
  <div class="grid" id="emgrid"></div>
</div>

<div class="sec" id="t2">
  <div class="lbl">Ghost personas (Mode 95)</div>
  <div class="grid">
    <button class="btn" onclick="cmd({action:'ghost',persona:0})">PBBV</button>
    <button class="btn" onclick="cmd({action:'ghost',persona:1})">Daisy09</button>
    <button class="btn" onclick="cmd({action:'ghost',persona:2})">Statue</button>
    <button class="btn" onclick="cmd({action:'ghost',persona:3})">J3VU</button>
    <button class="btn" onclick="cmd({action:'ghost',persona:4})">Banshee</button>
    <button class="btn" onclick="cmd({action:'preset',name:'echoghost'})">Echo Ghost</button>
  </div>
  <button class="btn primary" style="width:100%" onclick="cmd({action:'ghost_seq'})">Start ghost sequence</button>
  <div class="pill" id="gst" style="margin-top:8px">Stage: -</div>
</div>

<div class="sec" id="t3">
  <div class="pill" id="djst">DJ idle</div>
  <div class="grid">
    <button class="btn primary" onclick="cmd({action:'dj',op:'play'})">Play</button>
    <button class="btn" onclick="cmd({action:'dj',op:'pause'})">Pause</button>
    <button class="btn" onclick="cmd({action:'dj',op:'prev'})">Previous</button>
    <button class="btn" onclick="cmd({action:'dj',op:'next'})">Next</button>
    <button class="btn" onclick="cmd({action:'dj',op:'enqueue_sb'})">Queue soundboard</button>
    <button class="btn" onclick="cmd({action:'dj',op:'stop'})">Stop DJ</button>
  </div>
  <div class="lbl">Audio URL</div>
  <input id="djurl" type="text" placeholder="https://example.com/track.mp3">
  <button class="btn" style="width:100%" onclick="cmd({action:'dj',op:'enqueue_url',url:document.getElementById('djurl').value})">Add URL to queue</button>
</div>

<div class="sec" id="t4">
  <div class="lbl">Speak TTS</div>
  <input id="ttstxt" type="text" placeholder="Type a message">
  <div class="grid">
    <button class="btn primary" onclick="sendTts()">Send</button>
    <button class="btn" onclick="cmd({action:'tts_stop'})">Stop TTS</button>
  </div>
  <div class="lbl">Soundboard</div>
  <div class="grid" id="sbgrid"></div>
</div>
<div id="toast"></div>
<script>
const pin = new URLSearchParams(location.search).get('pin') || '';
function setTheme(t){document.body.dataset.theme=t||'';try{localStorage.setItem('bb_theme',t||'');}catch{}}
try{const st=localStorage.getItem('bb_theme');if(st){document.body.dataset.theme=st;document.getElementById('themeSel').value=st;}}catch{}
function showTab(i){document.querySelectorAll('.tab').forEach((b,k)=>b.classList.toggle('on',k===i));document.querySelectorAll('.sec').forEach((s,k)=>s.classList.toggle('on',k===i));}
function toast(m){const t=document.getElementById('toast');t.textContent=m;t.style.display='block';clearTimeout(window._tt);window._tt=setTimeout(()=>t.style.display='none',1600);}
async function cmd(body){
  const r = await fetch('/api/command'+(pin?('?pin='+encodeURIComponent(pin)):''),{method:'POST',headers:{'Content-Type':'application/json','X-Pin':pin},body:JSON.stringify(body)});
  const d = await r.json().catch(()=>({ok:false}));
  toast(d.message || d.error || (d.ok?'Done':'Error'));
  poll();
}
function sendTts(){const el=document.getElementById('ttstxt');if(!el.value.trim())return;cmd({action:'tts',text:el.value});el.value='';}
function drawRadar(d){
  const cv=document.getElementById('radar');if(!cv)return;
  const ctx=cv.getContext('2d');const w=cv.width,h=cv.height,cx=w/2,cy=h/2,R=88;
  ctx.clearRect(0,0,w,h);
  const cs=getComputedStyle(document.body);
  const acc=cs.getPropertyValue('--acc').trim()||'#f2c72e';
  const mut=cs.getPropertyValue('--mut').trim()||'#948ea8';
  ctx.strokeStyle=mut;ctx.globalAlpha=0.2;ctx.lineWidth=1;
  ctx.beginPath();ctx.arc(cx,cy,R,0,Math.PI*2);ctx.stroke();
  ctx.beginPath();ctx.arc(cx,cy,R*0.5,0,Math.PI*2);ctx.stroke();
  ctx.beginPath();ctx.moveTo(cx-R,cy);ctx.lineTo(cx+R,cy);ctx.moveTo(cx,cy-R);ctx.lineTo(cx,cy+R);ctx.stroke();
  ctx.globalAlpha=1;
  ctx.fillStyle='#3dd67a';ctx.beginPath();ctx.arc(cx,cy,4.5,0,Math.PI*2);ctx.fill();
  const ax=d.anchorX||0,az=d.anchorZ||0,range=18;
  (d.bots||[]).forEach(b=>{
    let dx=((b.x||0)-ax)/range,dz=((b.z||0)-az)/range;
    const len=Math.hypot(dx,dz);if(len>0.9){dx=dx/len*0.9;dz=dz/len*0.9;}
    ctx.fillStyle=b.joined?acc:mut;
    ctx.beginPath();ctx.arc(cx+dx*R,cy-dz*R,4.5,0,Math.PI*2);ctx.fill();
  });
}
function renderEmotes(){
  const eg=document.getElementById('emgrid');if(!eg)return;
  const q=(document.getElementById('emsearch')?.value||'').trim().toLowerCase();
  const list=(window._emotes||[]).filter(e=>!q||(e.name||'').toLowerCase().includes(q));
  eg.innerHTML='';
  list.slice(0,24).forEach(e=>{const b=document.createElement('button');b.className='btn';b.textContent=e.name;b.onclick=()=>cmd({action:'emote',index:e.idx});eg.appendChild(b);});
}
async function poll(){
  try{
    const r = await fetch('/api/status'+(pin?('?pin='+encodeURIComponent(pin)):''),{headers:{'X-Pin':pin}});
    const d = await r.json();
    if(!d.ok){document.getElementById('st').textContent=d.error||'Auth error';return;}
    const dot=document.getElementById('dot');dot.classList.toggle('on',d.joinedCount>0);
    const bt=document.getElementById('btnTiny');if(bt)bt.classList.toggle('primary',!!d.trainShrink);
    document.getElementById('st').textContent=(d.room||'No room')+' · '+d.joinedCount+'/'+d.botCount+' · Mode '+d.mode+(d.trainShrink?' · Tiny':'');
    document.getElementById('djst').textContent=d.djPlaying?((d.djPaused?'Paused: ':'Playing: ')+(d.djNowPlaying||'Track')):('Queue: '+(d.djQueue?d.djQueue.length:0)+' tracks');
    document.getElementById('gst').textContent='Stage '+d.ghostStage+' · Persona '+d.ghostPersona;
    drawRadar(d);
    const g=document.getElementById('sbgrid');
    if(g && d.soundboard && g.dataset.c!==String(d.soundboard.length)){
      g.dataset.c=String(d.soundboard.length);g.innerHTML='';
      d.soundboard.slice(0,12).forEach(c=>{const b=document.createElement('button');b.className='btn';b.textContent=c.name;b.onclick=()=>cmd({action:'soundboard',index:c.idx});g.appendChild(b);});
    }
    const eg=document.getElementById('emgrid');
    if(eg && d.emotesSample && eg.dataset.c!==String(d.emotesSample.length)){
      eg.dataset.c=String(d.emotesSample.length);
      window._emotes=d.emotesSample;
      renderEmotes();
    }
  }catch{document.getElementById('st').textContent='Offline';}
}
poll();setInterval(poll,1000);
</script>
</body>
</html>
""";

    // Pure-C# QR Code Matrix Generator (Byte mode, ECC Level L, Version 1..4)

    private static readonly int[] QrDataCodewordsL = { 0, 19, 34, 55, 80 };
    private static readonly int[] QrEccCodewordsL = { 0, 7, 10, 15, 20 };
    private static readonly int[][] QrAlignCenters =
    {
        Array.Empty<int>(),
        Array.Empty<int>(),
        new[] { 6, 18 },
        new[] { 6, 22 },
        new[] { 6, 26 }
    };

    public static bool[,] GenerateQrMatrix(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text ?? "");
        int version = 1;
        for (int v = 1; v <= 4; v++)
        {
            int maxBytes = QrDataCodewordsL[v] - 2; // 4-bit mode + 8-bit len + 4-bit term
            if (data.Length <= maxBytes) { version = v; break; }
            version = v;
        }
        int dataCw = QrDataCodewordsL[version];
        int eccCw = QrEccCodewordsL[version];
        int maxPayload = dataCw - 2;
        if (data.Length > maxPayload) data = data.Take(maxPayload).ToArray();

        // Bit stream: mode 0100 (Byte), 8-bit length, payload, terminator, pad bytes
        var bits = new List<bool>(dataCw * 8);
        AddBits(bits, 0b0100, 4);
        AddBits(bits, data.Length, 8);
        foreach (byte b in data) AddBits(bits, b, 8);
        int rem = dataCw * 8 - bits.Count;
        AddBits(bits, 0, Math.Min(4, rem));
        while (bits.Count % 8 != 0) bits.Add(false);

        byte[] codewords = new byte[dataCw];
        for (int i = 0; i < bits.Count / 8; i++)
        {
            int v = 0;
            for (int k = 0; k < 8; k++) v = (v << 1) | (bits[i * 8 + k] ? 1 : 0);
            codewords[i] = (byte)v;
        }
        byte[] pads = { 0xEC, 0x11 };
        int pi = 0;
        for (int i = bits.Count / 8; i < dataCw; i++)
            codewords[i] = pads[pi++ & 1];

        byte[] ecc = RsComputeRemainder(codewords, eccCw);
        byte[] allBytes = new byte[dataCw + eccCw];
        Array.Copy(codewords, 0, allBytes, 0, dataCw);
        Array.Copy(ecc, 0, allBytes, dataCw, eccCw);

        int size = 17 + version * 4;
        var mod = new bool[size, size];
        var isFunc = new bool[size, size];

        DrawFinder(mod, isFunc, 0, 0);
        DrawFinder(mod, isFunc, size - 7, 0);
        DrawFinder(mod, isFunc, 0, size - 7);

        // Separators
        for (int i = 0; i < 8; i++)
        {
            SetFunc(mod, isFunc, 7, i, false); SetFunc(mod, isFunc, i, 7, false);
            SetFunc(mod, isFunc, size - 8, i, false); SetFunc(mod, isFunc, size - 1 - i, 7, false);
            SetFunc(mod, isFunc, 7, size - 1 - i, false); SetFunc(mod, isFunc, i, size - 8, false);
        }

        // Timing patterns
        for (int i = 8; i < size - 8; i++)
        {
            bool dark = (i % 2) == 0;
            SetFunc(mod, isFunc, i, 6, dark);
            SetFunc(mod, isFunc, 6, i, dark);
        }

        // Alignment patterns
        var centers = QrAlignCenters[version];
        foreach (int cx in centers)
        {
            foreach (int cy in centers)
            {
                if ((cx == 6 && cy == 6) || (cx == 6 && cy == size - 7) || (cx == size - 7 && cy == 6)) continue;
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        bool dark = Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1;
                        SetFunc(mod, isFunc, cx + dx, cy + dy, dark);
                    }
                }
            }
        }

        // Reserve format areas + dark module
        for (int i = 0; i <= 8; i++)
        {
            if (i != 6) { isFunc[8, i] = true; isFunc[i, 8] = true; }
        }
        for (int i = 0; i < 8; i++)
        {
            isFunc[size - 1 - i, 8] = true;
            isFunc[8, size - 1 - i] = true;
        }
        SetFunc(mod, isFunc, 8, size - 8, true);

        // Zigzag data placement + mask 0 ((x + y) % 2 == 0)
        int bitIdx = 0;
        int totalBits = allBytes.Length * 8;
        bool upward = true;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int vert = 0; vert < size; vert++)
            {
                int y = upward ? (size - 1 - vert) : vert;
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    if (isFunc[x, y]) continue;
                    bool bit = false;
                    if (bitIdx < totalBits)
                    {
                        bit = ((allBytes[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                        bitIdx++;
                    }
                    if (((x + y) & 1) == 0) bit = !bit; // mask 0
                    mod[x, y] = bit;
                }
            }
            upward = !upward;
        }

        // Format info for ECC Level L (01) + Mask 0 (000) -> 0x77C4
        const int fmt = 0x77C4;
        for (int i = 0; i <= 5; i++) mod[8, i] = ((fmt >> i) & 1) != 0;
        mod[8, 7] = ((fmt >> 6) & 1) != 0;
        mod[8, 8] = ((fmt >> 7) & 1) != 0;
        mod[7, 8] = ((fmt >> 8) & 1) != 0;
        for (int i = 9; i < 15; i++) mod[14 - i, 8] = ((fmt >> i) & 1) != 0;
        for (int i = 0; i < 8; i++) mod[size - 1 - i, 8] = ((fmt >> i) & 1) != 0;
        for (int i = 8; i < 15; i++) mod[8, size - 15 + i] = ((fmt >> i) & 1) != 0;

        return mod;
    }

    public static Bitmap RenderQrBitmap(string text, int pixelsPerModule = 8)
    {
        bool[,] mat = GenerateQrMatrix(text);
        int n = mat.GetLength(0);
        int quiet = 3;
        int dim = (n + quiet * 2) * pixelsPerModule;
        var bmp = new Bitmap(dim, dim);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.Clear(Color.White);
        using var brush = new SolidBrush(Color.Black);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (mat[x, y])
                    g.FillRectangle(brush, (x + quiet) * pixelsPerModule, (y + quiet) * pixelsPerModule, pixelsPerModule, pixelsPerModule);
        return bmp;
    }

    private static void DrawFinder(bool[,] mod, bool[,] isFunc, int ox, int oy)
    {
        for (int dy = 0; dy < 7; dy++)
            for (int dx = 0; dx < 7; dx++)
            {
                bool border = dx == 0 || dx == 6 || dy == 0 || dy == 6;
                bool center = dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4;
                SetFunc(mod, isFunc, ox + dx, oy + dy, border || center);
            }
    }

    private static void SetFunc(bool[,] mod, bool[,] isFunc, int x, int y, bool dark)
    {
        mod[x, y] = dark;
        isFunc[x, y] = true;
    }

    private static void AddBits(List<bool> bits, int val, int len)
    {
        for (int i = len - 1; i >= 0; i--)
            bits.Add(((val >> i) & 1) != 0);
    }

    private static byte GfMul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    private static byte[] RsComputeRemainder(byte[] data, int degree)
    {
        byte[] div = new byte[degree];
        div[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                div[j] = GfMul(div[j], root);
                if (j + 1 < degree) div[j] ^= div[j + 1];
            }
            root = GfMul(root, 0x02);
        }

        byte[] rem = new byte[degree];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, degree - 1);
            rem[degree - 1] = 0;
            for (int i = 0; i < degree; i++)
                rem[i] ^= GfMul(div[i], factor);
        }
        return rem;
    }
}
