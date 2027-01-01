using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace YellowBotMenu
{
    public static class BananaEdgeStreamer
    {
        public const int StreamWidth = 854;
        public const int StreamHeight = 480;
        private const int FrameByteLen = StreamWidth * StreamHeight * 4;

        private static readonly object stateLock = new object();
        private static readonly ConcurrentQueue<Action> mainThreadQueue = new ConcurrentQueue<Action>();

        private static TcpListener httpListener;
        private static CancellationTokenSource httpCts;
        private static int apiPort;

        private static Process edgeProc;
        private static IntPtr edgeHwnd = IntPtr.Zero;
        private static int cdpPort;
        private static int captureSessionSeq;
        private static Thread captureThread;
        private static volatile bool captureRunning;

        private static Process urlPopupProc;
        private static Process ctrlPopupProc;
        private static string cachedScriptPath;

        private static readonly byte[] captureScratch = new byte[FrameByteLen];
        private static readonly byte[] sharedFrameBuf = new byte[FrameByteLen];
        private static readonly byte[] uploadFrameBuf = new byte[FrameByteLen];
        private static volatile bool frameReady;
        private static readonly object frameLock = new object();

        private static Texture2D streamTexture;
        private static BananaConsole activeConsole;

        private static Func<bool> getLoopbackHook;
        private static Action<bool> setLoopbackHook;

        public static bool IsStreaming { get; private set; }
        public static string CurrentUrl { get; private set; } = "";
        public static string CurrentStatus { get; private set; } = "Idle";
        public static string CurrentTargetSpec { get; private set; } = "";
        public static string CurrentLabel { get; private set; } = "Cinema Screen";
        public static bool CurrentEquipHeldItem { get; private set; }
        public static float CaptureFps { get; private set; }

        public static void RegisterAudioLoopbackHooks(Func<bool> getLoopback, Action<bool> setLoopback)
        {
            getLoopbackHook = getLoopback;
            setLoopbackHook = setLoopback;
        }

        public static Texture2D EnsureStreamTexture()
        {
            if (streamTexture == null)
            {
                streamTexture = new Texture2D(StreamWidth, StreamHeight, TextureFormat.BGRA32, false)
                {
                    name = "YellowBotMenu_EdgeStreamTex",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                UnityEngine.Object.DontDestroyOnLoad(streamTexture);
                // Initialize dark frame so the screen never flashes garbage before first Edge capture
                var blank = new byte[FrameByteLen];
                for (int i = 0; i < FrameByteLen; i += 4)
                {
                    blank[i + 0] = 22;
                    blank[i + 1] = 18;
                    blank[i + 2] = 18;
                    blank[i + 3] = 255;
                }
                streamTexture.LoadRawTextureData(blank);
                streamTexture.Apply(false, false);
            }
            return streamTexture;
        }

        public static void TickMainThread(BananaConsole console)
        {
            if (console != null) activeConsole = console;

            while (mainThreadQueue.TryDequeue(out var act))
            {
                try { act?.Invoke(); } catch { }
            }

            if (frameReady && streamTexture != null)
            {
                lock (frameLock)
                {
                    Buffer.BlockCopy(sharedFrameBuf, 0, uploadFrameBuf, 0, FrameByteLen);
                    frameReady = false;
                }
                try
                {
                    streamTexture.LoadRawTextureData(uploadFrameBuf);
                    streamTexture.Apply(false, false);
                }
                catch { }
            }
        }

        public static void OpenDesktopUrlPopup(BananaConsole console, string targetSpec, string label, bool equipHeldItem, string initialUrl)
        {
            if (console != null) activeConsole = console;
            EnsureHttpServerStarted();
            string scriptPath = EnsurePopupScriptWritten();
            if (string.IsNullOrEmpty(scriptPath))
            {
                console?.ShowToast("Failed to create desktop popup script.", 3.0f);
                return;
            }

            CurrentTargetSpec = targetSpec ?? "";
            CurrentLabel = string.IsNullOrWhiteSpace(label) ? (equipHeldItem ? "Phone / Screen" : "Cinema Screen") : label;
            CurrentEquipHeldItem = equipHeldItem;

            KillProcessQuietly(ref urlPopupProc);
            string init = string.IsNullOrWhiteSpace(initialUrl) ? CurrentUrl : initialUrl;
            urlPopupProc = LaunchPopupScript(
                scriptPath,
                "url",
                apiPort,
                CurrentTargetSpec,
                CurrentLabel,
                equipHeldItem,
                init ?? "");
        }

        public static void OpenDesktopControllerPopup(BananaConsole console)
        {
            if (console != null) activeConsole = console;
            EnsureHttpServerStarted();
            string scriptPath = EnsurePopupScriptWritten();
            if (string.IsNullOrEmpty(scriptPath)) return;

            if (ctrlPopupProc != null)
            {
                try
                {
                    if (!ctrlPopupProc.HasExited)
                    {
                        return;
                    }
                }
                catch { }
                ctrlPopupProc = null;
            }

            ctrlPopupProc = LaunchPopupScript(
                scriptPath,
                "ctrl",
                apiPort,
                CurrentTargetSpec,
                CurrentLabel,
                CurrentEquipHeldItem,
                CurrentUrl ?? "");
        }

        public static void StopStream(bool closeEdge)
        {
            int seq;
            IntPtr hwndToClose;
            lock (stateLock)
            {
                seq = ++captureSessionSeq;
                captureRunning = false;
                IsStreaming = false;
                CurrentStatus = "Stopped";
                CaptureFps = 0f;
                hwndToClose = edgeHwnd;
                if (closeEdge) edgeHwnd = IntPtr.Zero;
            }

            if (closeEdge)
            {
                CloseEdgeWindow(hwndToClose);
                KillProcessQuietly(ref ctrlPopupProc);
            }
            frameReady = false;
            _ = seq;
        }

        public static void Shutdown()
        {
            StopStream(closeEdge: true);
            KillProcessQuietly(ref urlPopupProc);
            KillProcessQuietly(ref ctrlPopupProc);
            try { httpCts?.Cancel(); } catch { }
            try { httpCts?.Dispose(); } catch { }
            httpCts = null;
            try { httpListener?.Stop(); } catch { }
            httpListener = null;
            apiPort = 0;
            if (streamTexture != null)
            {
                try { UnityEngine.Object.Destroy(streamTexture); } catch { }
                streamTexture = null;
            }
        }

        private static void CloseEdgeWindow(IntPtr hwnd)
        {
            try
            {
                if (hwnd != IntPtr.Zero && IsWindow(hwnd))
                    PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
            try
            {
                if (edgeProc != null)
                {
                    if (!edgeProc.HasExited)
                    {
                        if (!edgeProc.WaitForExit(200))
                            edgeProc.Kill();
                    }
                    edgeProc.Dispose();
                }
            }
            catch { }
            edgeProc = null;
            cdpPort = 0;
        }

        private static void KillProcessQuietly(ref Process proc)
        {
            if (proc == null) return;
            try
            {
                if (!proc.HasExited)
                    proc.Kill();
            }
            catch { }
            try { proc.Dispose(); } catch { }
            proc = null;
        }

        public static string NormalizeUrlOrSearch(string raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return "https://www.youtube.com";
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return s;
            // Domain-like input without spaces (e.g. youtube.com, hulu.com/watch/...)
            if (!s.Contains(" ") && s.Contains(".") && !s.StartsWith("."))
                return "https://" + s;
            return "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(s);
        }

        private static string FindEdgeExecutable()
        {
            string[] candidates =
            {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\Application\msedge.exe")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            return "msedge.exe";
        }

        private static int FindFreeCdpPort()
        {
            var used = new HashSet<int>();
            try
            {
                var props = IPGlobalProperties.GetIPGlobalProperties();
                foreach (var ep in props.GetActiveTcpListeners()) used.Add(ep.Port);
            }
            catch { }
            for (int p = 19222; p <= 19299; p++)
            {
                if (!used.Contains(p)) return p;
            }
            return 19222;
        }

        private static HashSet<IntPtr> SnapshotEdgeWindows()
        {
            var set = new HashSet<IntPtr>();
            var sb = new StringBuilder(64);
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd)) return true;
                sb.Length = 0;
                if (GetClassNameW(hwnd, sb, sb.Capacity) > 0 && sb.ToString() == "Chrome_WidgetWin_1")
                    set.Add(hwnd);
                return true;
            }, IntPtr.Zero);
            return set;
        }

        private static IntPtr FindNewEdgeWindow(HashSet<IntPtr> before)
        {
            IntPtr found = IntPtr.Zero;
            var sb = new StringBuilder(64);
            EnumWindows((hwnd, _) =>
            {
                if (before.Contains(hwnd) || !IsWindowVisible(hwnd)) return true;
                sb.Length = 0;
                if (GetClassNameW(hwnd, sb, sb.Capacity) <= 0 || sb.ToString() != "Chrome_WidgetWin_1")
                    return true;
                if (GetWindowRect(hwnd, out RECT r))
                {
                    int w = r.Right - r.Left;
                    int h = r.Bottom - r.Top;
                    if (w >= 200 && h >= 150)
                    {
                        found = hwnd;
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static void StartOrNavigateEdge(string url, string targetSpec, string label, bool equipHeldItem)
        {
            string normUrl = NormalizeUrlOrSearch(url);
            CurrentUrl = normUrl;
            CurrentTargetSpec = targetSpec ?? "";
            CurrentLabel = string.IsNullOrWhiteSpace(label) ? (equipHeldItem ? "Phone / Screen" : "Cinema Screen") : label;
            CurrentEquipHeldItem = equipHeldItem;
            CurrentStatus = "Launching Microsoft Edge...";

            bool hasLiveEdge;
            int activeCdp;
            lock (stateLock)
            {
                hasLiveEdge = edgeHwnd != IntPtr.Zero && IsWindow(edgeHwnd) && cdpPort > 0;
                activeCdp = cdpPort;
            }

            mainThreadQueue.Enqueue(() =>
            {
                activeConsole?.StartEdgeStreamSession(CurrentTargetSpec, CurrentLabel, normUrl, equipHeldItem);
                OpenDesktopControllerPopup(activeConsole);
            });

            if (hasLiveEdge)
            {
                CurrentStatus = "Navigating...";
                string navParams = "{\"url\":\"" + EscapeJson(normUrl) + "\"}";
                Task.Run(async () =>
                {
                    bool ok = await SendCdpCommandAsync(activeCdp, "Page.navigate", navParams);
                    if (ok)
                    {
                        CurrentStatus = "Streaming Edge";
                    }
                    else
                    {
                        LaunchFreshEdgeProcess(normUrl);
                    }
                });
                return;
            }

            Task.Run(() => LaunchFreshEdgeProcess(normUrl));
        }

        private static void LaunchFreshEdgeProcess(string normUrl)
        {
            try
            {
                int mySeq;
                lock (stateLock)
                {
                    mySeq = ++captureSessionSeq;
                    captureRunning = false;
                }

                string edgeExe = FindEdgeExecutable();
                string profileDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BananaBotEdgeStream");
                try { Directory.CreateDirectory(profileDir); } catch { }

                int port = FindFreeCdpPort();
                var before = SnapshotEdgeWindows();

                string args =
                    $"--user-data-dir=\"{profileDir}\" " +
                    $"--remote-debugging-port={port} " +
                    $"--app=\"{normUrl}\" " +
                    $"--window-size=960,572 " +
                    $"--disable-gpu " +
                    $"--no-first-run " +
                    $"--no-default-browser-check " +
                    $"--autoplay-policy=no-user-gesture-required";

                var psi = new ProcessStartInfo
                {
                    FileName = edgeExe,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = false
                };

                CloseEdgeWindow(IntPtr.Zero);
                var p = Process.Start(psi);
                if (p == null)
                {
                    CurrentStatus = "Failed to start Microsoft Edge";
                    return;
                }

                lock (stateLock)
                {
                    edgeProc = p;
                    cdpPort = port;
                    edgeHwnd = IntPtr.Zero;
                }

                IntPtr hwnd = IntPtr.Zero;
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 10000)
                {
                    if (mySeq != captureSessionSeq) return;
                    hwnd = FindNewEdgeWindow(before);
                    if (hwnd != IntPtr.Zero) break;
                    Thread.Sleep(150);
                }

                if (hwnd == IntPtr.Zero)
                {
                    CurrentStatus = "Edge window not detected";
                    CloseEdgeWindow(IntPtr.Zero);
                    return;
                }

                lock (stateLock)
                {
                    if (mySeq != captureSessionSeq) return;
                    edgeHwnd = hwnd;
                    IsStreaming = true;
                    CurrentStatus = "Streaming Edge";
                    captureRunning = true;
                }

                captureThread = new Thread(() => CaptureLoop(mySeq, hwnd))
                {
                    IsBackground = true,
                    Name = "BananaEdgeCapture"
                };
                captureThread.Start();
            }
            catch (Exception ex)
            {
                CurrentStatus = "Edge launch error: " + ex.Message;
            }
        }

        private static unsafe void CaptureLoop(int mySeq, IntPtr hwnd)
        {
            IntPtr screenDc = IntPtr.Zero;
            IntPtr winDc = IntPtr.Zero;
            IntPtr winBmp = IntPtr.Zero;
            IntPtr oldWinBmp = IntPtr.Zero;
            int cachedWinW = 0, cachedWinH = 0;

            IntPtr dstDc = IntPtr.Zero;
            IntPtr dstBmp = IntPtr.Zero;
            IntPtr oldDstBmp = IntPtr.Zero;
            IntPtr dstBits = IntPtr.Zero;

            try
            {
                screenDc = GetWindowDC(IntPtr.Zero);
                winDc = CreateCompatibleDC(screenDc);
                dstDc = CreateCompatibleDC(screenDc);

                var bmi = new BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>();
                bmi.bmiHeader.biWidth = StreamWidth;
                bmi.bmiHeader.biHeight = StreamHeight; // positive = bottom-up, matches Unity BGRA32 with zero flip!
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = BI_RGB;

                dstBmp = CreateDIBSection(dstDc, ref bmi, DIB_RGB_COLORS, out dstBits, IntPtr.Zero, 0);
                if (dstBmp == IntPtr.Zero || dstBits == IntPtr.Zero)
                {
                    CurrentStatus = "GDI DIB init failed";
                    return;
                }
                oldDstBmp = SelectObject(dstDc, dstBmp);
                SetStretchBltMode(dstDc, HALFTONE);

                var fpsWatch = Stopwatch.StartNew();
                var frameWatch = Stopwatch.StartNew();
                int frameCount = 0;

                while (captureRunning && mySeq == captureSessionSeq)
                {
                    frameWatch.Restart();

                    if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
                    {
                        CurrentStatus = "Edge closed";
                        IsStreaming = false;
                        CaptureFps = 0f;
                        break;
                    }

                    if (!IsIconic(hwnd) && GetWindowRect(hwnd, out RECT wr) && GetClientRect(hwnd, out RECT cr))
                    {
                        int winW = wr.Right - wr.Left;
                        int winH = wr.Bottom - wr.Top;
                        int clientW = cr.Right - cr.Left;
                        int clientH = cr.Bottom - cr.Top;

                        if (winW >= 64 && winH >= 64 && clientW >= 64 && clientH >= 64)
                        {
                            if (winW != cachedWinW || winH != cachedWinH || winBmp == IntPtr.Zero)
                            {
                                if (oldWinBmp != IntPtr.Zero) { SelectObject(winDc, oldWinBmp); oldWinBmp = IntPtr.Zero; }
                                if (winBmp != IntPtr.Zero) { DeleteObject(winBmp); winBmp = IntPtr.Zero; }
                                winBmp = CreateCompatibleBitmap(screenDc, winW, winH);
                                if (winBmp != IntPtr.Zero)
                                {
                                    oldWinBmp = SelectObject(winDc, winBmp);
                                    cachedWinW = winW;
                                    cachedWinH = winH;
                                }
                            }

                            if (winBmp != IntPtr.Zero)
                            {
                                bool grabbed = PrintWindow(hwnd, winDc, PW_RENDERFULLCONTENT);
                                if (!grabbed)
                                {
                                    IntPtr srcHwndDc = GetWindowDC(hwnd);
                                    if (srcHwndDc != IntPtr.Zero)
                                    {
                                        grabbed = BitBlt(winDc, 0, 0, winW, winH, srcHwndDc, 0, 0, SRCCOPY);
                                        ReleaseDC(hwnd, srcHwndDc);
                                    }
                                }

                                if (grabbed)
                                {
                                    POINT pt = new POINT { X = 0, Y = 0 };
                                    ClientToScreen(hwnd, ref pt);
                                    int cropX = Math.Max(0, Math.Min(winW - 1, pt.X - wr.Left));
                                    int cropY = Math.Max(0, Math.Min(winH - 1, pt.Y - wr.Top));
                                    int copyW = Math.Max(1, Math.Min(clientW, winW - cropX));
                                    int copyH = Math.Max(1, Math.Min(clientH, winH - cropY));

                                    SetStretchBltMode(dstDc, HALFTONE);
                                    SetBrushOrgEx(dstDc, 0, 0, IntPtr.Zero);
                                    StretchBlt(dstDc, 0, 0, StreamWidth, StreamHeight, winDc, cropX, cropY, copyW, copyH, SRCCOPY);

                                    Marshal.Copy(dstBits, captureScratch, 0, FrameByteLen);
                                    fixed (byte* ptr = captureScratch)
                                    {
                                        for (int i = 3; i < FrameByteLen; i += 4)
                                            ptr[i] = 255;
                                    }

                                    lock (frameLock)
                                    {
                                        Buffer.BlockCopy(captureScratch, 0, sharedFrameBuf, 0, FrameByteLen);
                                        frameReady = true;
                                    }

                                    frameCount++;
                                    if (fpsWatch.ElapsedMilliseconds >= 1000)
                                    {
                                        CaptureFps = frameCount * 1000f / Math.Max(1f, fpsWatch.ElapsedMilliseconds);
                                        frameCount = 0;
                                        fpsWatch.Restart();
                                    }
                                }
                            }
                        }
                    }

                    int sleepMs = 50 - (int)frameWatch.ElapsedMilliseconds;
                    if (sleepMs > 2) Thread.Sleep(sleepMs);
                }
            }
            catch { }
            finally
            {
                if (oldWinBmp != IntPtr.Zero && winDc != IntPtr.Zero) SelectObject(winDc, oldWinBmp);
                if (winBmp != IntPtr.Zero) DeleteObject(winBmp);
                if (winDc != IntPtr.Zero) DeleteDC(winDc);
                if (oldDstBmp != IntPtr.Zero && dstDc != IntPtr.Zero) SelectObject(dstDc, oldDstBmp);
                if (dstBmp != IntPtr.Zero) DeleteObject(dstBmp);
                if (dstDc != IntPtr.Zero) DeleteDC(dstDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static void EnsureHttpServerStarted()
        {
            lock (stateLock)
            {
                if (httpListener != null && apiPort > 0) return;
                httpCts = new CancellationTokenSource();
                httpListener = new TcpListener(IPAddress.Loopback, 0);
                httpListener.Start();
                apiPort = ((IPEndPoint)httpListener.LocalEndpoint).Port;
                var ct = httpCts.Token;
                Task.Run(() => HttpAcceptLoop(httpListener, ct));
            }
        }

        private static async Task HttpAcceptLoop(TcpListener listener, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client = null;
                try
                {
                    client = await listener.AcceptTcpClientAsync();
                    _ = Task.Run(() => HandleHttpClient(client));
                }
                catch
                {
                    client?.Dispose();
                    if (ct.IsCancellationRequested) break;
                    await Task.Delay(50);
                }
            }
        }

        private static async Task HandleHttpClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 4000;
                    client.SendTimeout = 4000;
                    using var stream = client.GetStream();
                    var headerBytes = new MemoryStream();
                    var buf = new byte[4096];
                    int headerEnd = -1;
                    while (headerEnd < 0 && headerBytes.Length < 16384)
                    {
                        int n = await stream.ReadAsync(buf, 0, buf.Length);
                        if (n <= 0) break;
                        headerBytes.Write(buf, 0, n);
                        headerEnd = FindHeaderEnd(headerBytes.GetBuffer(), (int)headerBytes.Length);
                    }
                    if (headerEnd < 0) return;

                    byte[] all = headerBytes.ToArray();
                    string headerStr = Encoding.ASCII.GetString(all, 0, headerEnd);
                    string[] lines = headerStr.Split(new[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] reqLine = lines[0].Split(' ');
                    if (reqLine.Length < 2) return;
                    string method = reqLine[0].ToUpperInvariant();
                    string path = reqLine[1].Split('?')[0];

                    int contentLength = 0;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                            int.TryParse(lines[i].Substring(15).Trim(), out contentLength);
                    }

                    int bodyStart = headerEnd + 4;
                    int alreadyRead = all.Length - bodyStart;
                    var bodyMs = new MemoryStream();
                    if (alreadyRead > 0) bodyMs.Write(all, bodyStart, Math.Min(alreadyRead, Math.Max(0, contentLength)));
                    while (bodyMs.Length < contentLength && bodyMs.Length < 65536)
                    {
                        int need = Math.Min(buf.Length, contentLength - (int)bodyMs.Length);
                        int n = await stream.ReadAsync(buf, 0, need);
                        if (n <= 0) break;
                        bodyMs.Write(buf, 0, n);
                    }
                    string bodyStr = Encoding.UTF8.GetString(bodyMs.ToArray());

                    string respJson = "{\"ok\":true}";
                    if (method == "GET" && path == "/status")
                    {
                        bool lb = false;
                        try { if (getLoopbackHook != null) lb = getLoopbackHook(); } catch { }
                        var statusObj = new JObject
                        {
                            ["active"] = IsStreaming,
                            ["url"] = CurrentUrl ?? "",
                            ["status"] = CurrentStatus ?? "Idle",
                            ["fps"] = Math.Round(CaptureFps, 1),
                            ["target"] = CurrentLabel ?? "Cinema Screen",
                            ["loopback"] = lb,
                            ["width"] = StreamWidth,
                            ["height"] = StreamHeight
                        };
                        respJson = statusObj.ToString(Newtonsoft.Json.Formatting.None);
                    }
                    else if (method == "POST" && path == "/launch")
                    {
                        var j = string.IsNullOrWhiteSpace(bodyStr) ? new JObject() : JObject.Parse(bodyStr);
                        string url = j.Value<string>("url") ?? "";
                        string spec = j.Value<string>("targetSpec") ?? CurrentTargetSpec;
                        string lbl = j.Value<string>("label") ?? CurrentLabel;
                        bool held = j.Value<bool?>("equipHeldItem") ?? CurrentEquipHeldItem;
                        StartOrNavigateEdge(url, spec, lbl, held);
                    }
                    else if (method == "POST" && path == "/nav")
                    {
                        var j = string.IsNullOrWhiteSpace(bodyStr) ? new JObject() : JObject.Parse(bodyStr);
                        string url = j.Value<string>("url") ?? "";
                        StartOrNavigateEdge(url, CurrentTargetSpec, CurrentLabel, CurrentEquipHeldItem);
                    }
                    else if (method == "POST" && path == "/cmd")
                    {
                        var j = string.IsNullOrWhiteSpace(bodyStr) ? new JObject() : JObject.Parse(bodyStr);
                        string op = (j.Value<string>("op") ?? "").ToLowerInvariant();
                        string arg = j.Value<string>("arg") ?? "";
                        DispatchControllerCommand(op, arg);
                    }

                    byte[] respBytes = Encoding.UTF8.GetBytes(respJson);
                    string httpResp =
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: application/json; charset=utf-8\r\n" +
                        "Content-Length: " + respBytes.Length + "\r\n" +
                        "Connection: close\r\n\r\n";
                    byte[] hdrBytes = Encoding.ASCII.GetBytes(httpResp);
                    await stream.WriteAsync(hdrBytes, 0, hdrBytes.Length);
                    await stream.WriteAsync(respBytes, 0, respBytes.Length);
                }
                catch { }
            }
        }

        private static int FindHeaderEnd(byte[] data, int len)
        {
            for (int i = 0; i <= len - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                    return i;
            }
            return -1;
        }

        private static void DispatchControllerCommand(string op, string arg)
        {
            int activeCdp;
            IntPtr hwnd;
            lock (stateLock)
            {
                activeCdp = cdpPort;
                hwnd = edgeHwnd;
            }

            switch (op)
            {
                case "playpause":
                    RunJs(activeCdp, "(function(){var v=document.querySelector('video');if(v){if(v.paused)v.play();else v.pause();}})();");
                    break;
                case "seek":
                    double.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double delta);
                    RunJs(activeCdp, $"(function(){{var v=document.querySelector('video');if(v)v.currentTime=Math.max(0,v.currentTime+({delta.ToString(System.Globalization.CultureInfo.InvariantCulture)}));}})();");
                    break;
                case "restart":
                    RunJs(activeCdp, "(function(){var v=document.querySelector('video');if(v){v.currentTime=0;v.play();}})();");
                    break;
                case "mute":
                    RunJs(activeCdp, "(function(){var v=document.querySelector('video');if(v)v.muted=!v.muted;})();");
                    break;
                case "vol":
                    double.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double dv);
                    RunJs(activeCdp, $"(function(){{var v=document.querySelector('video');if(v){{v.muted=false;v.volume=Math.min(1,Math.max(0,v.volume+({dv.ToString(System.Globalization.CultureInfo.InvariantCulture)})));}}}})();");
                    break;
                case "back":
                    RunJs(activeCdp, "history.back();");
                    break;
                case "forward":
                    RunJs(activeCdp, "history.forward();");
                    break;
                case "reload":
                    if (activeCdp > 0) _ = SendCdpCommandAsync(activeCdp, "Page.reload", "{}");
                    break;
                case "fillvideo":
                    RunJs(activeCdp, "(function(){var v=document.querySelector('video');if(!v)return;var s=document.getElementById('__bb_fill');if(s){s.remove();return;}s=document.createElement('style');s.id='__bb_fill';s.textContent='html,body{margin:0!important;padding:0!important;overflow:hidden!important;background:#000!important;}video{position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;object-fit:contain!important;z-index:2147483647!important;background:#000!important;}';document.head.appendChild(s);})();");
                    break;
                case "focus":
                    if (hwnd != IntPtr.Zero && IsWindow(hwnd))
                    {
                        ShowWindow(hwnd, SW_RESTORE);
                        SetForegroundWindow(hwnd);
                    }
                    break;
                case "open_url_popup":
                    mainThreadQueue.Enqueue(() =>
                    {
                        OpenDesktopUrlPopup(activeConsole, CurrentTargetSpec, CurrentLabel, CurrentEquipHeldItem, CurrentUrl);
                    });
                    break;
                case "scale":
                    float.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ds);
                    mainThreadQueue.Enqueue(() => activeConsole?.VideoCtrlAdjustScale(ds));
                    break;
                case "movetome":
                    mainThreadQueue.Enqueue(() => activeConsole?.VideoCtrlMoveToMe());
                    break;
                case "loopback":
                    mainThreadQueue.Enqueue(() =>
                    {
                        if (getLoopbackHook != null && setLoopbackHook != null)
                            setLoopbackHook(!getLoopbackHook());
                    });
                    break;
                case "stop":
                    mainThreadQueue.Enqueue(() => activeConsole?.VideoCtrlStopAll());
                    break;
            }
        }

        private static void RunJs(int port, string expression)
        {
            if (port <= 0) return;
            string json = "{\"expression\":\"" + EscapeJson(expression) + "\"}";
            _ = SendCdpCommandAsync(port, "Runtime.evaluate", json);
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static async Task<bool> SendCdpCommandAsync(int port, string method, string paramsJson)
        {
            try
            {
                string wsPath = await FetchCdpWsPathAsync(port);
                if (string.IsNullOrEmpty(wsPath)) return false;

                using var tcp = new TcpClient();
                tcp.ReceiveTimeout = 2500;
                tcp.SendTimeout = 2500;
                await tcp.ConnectAsync(IPAddress.Loopback, port);
                using var stream = tcp.GetStream();

                byte[] keyRaw = new byte[16];
                RandomNumberGenerator.Fill(keyRaw);
                string wsKey = Convert.ToBase64String(keyRaw);
                string handshake =
                    $"GET {wsPath} HTTP/1.1\r\n" +
                    $"Host: 127.0.0.1:{port}\r\n" +
                    "Upgrade: websocket\r\n" +
                    "Connection: Upgrade\r\n" +
                    $"Sec-WebSocket-Key: {wsKey}\r\n" +
                    "Sec-WebSocket-Version: 13\r\n\r\n";
                byte[] hsBytes = Encoding.ASCII.GetBytes(handshake);
                await stream.WriteAsync(hsBytes, 0, hsBytes.Length);

                var respBuf = new byte[1024];
                int rn = await stream.ReadAsync(respBuf, 0, respBuf.Length);
                if (rn <= 0 || !Encoding.ASCII.GetString(respBuf, 0, rn).Contains("101"))
                    return false;

                string payload = $"{{\"id\":1,\"method\":\"{method}\",\"params\":{paramsJson}}}";
                byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
                byte[] mask = new byte[4];
                RandomNumberGenerator.Fill(mask);

                var frame = new MemoryStream();
                frame.WriteByte(0x81); // FIN + text opcode
                if (payloadBytes.Length < 126)
                {
                    frame.WriteByte((byte)(0x80 | payloadBytes.Length));
                }
                else if (payloadBytes.Length <= 65535)
                {
                    frame.WriteByte(0x80 | 126);
                    frame.WriteByte((byte)((payloadBytes.Length >> 8) & 0xFF));
                    frame.WriteByte((byte)(payloadBytes.Length & 0xFF));
                }
                else
                {
                    return false;
                }
                frame.Write(mask, 0, 4);
                for (int i = 0; i < payloadBytes.Length; i++)
                    frame.WriteByte((byte)(payloadBytes[i] ^ mask[i & 3]));

                byte[] frameBytes = frame.ToArray();
                await stream.WriteAsync(frameBytes, 0, frameBytes.Length);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<string> FetchCdpWsPathAsync(int port)
        {
            using var tcp = new TcpClient();
            tcp.ReceiveTimeout = 2000;
            tcp.SendTimeout = 2000;
            await tcp.ConnectAsync(IPAddress.Loopback, port);
            using var stream = tcp.GetStream();
            byte[] req = Encoding.ASCII.GetBytes($"GET /json HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(req, 0, req.Length);

            using var ms = new MemoryStream();
            var buf = new byte[4096];
            int n;
            while ((n = await stream.ReadAsync(buf, 0, buf.Length)) > 0)
                ms.Write(buf, 0, n);
            string raw = Encoding.UTF8.GetString(ms.ToArray());
            int idx = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (idx < 0) return null;
            string body = raw.Substring(idx + 4);
            var arr = JArray.Parse(body);
            foreach (var token in arr)
            {
                if (token is JObject o && string.Equals(o.Value<string>("type"), "page", StringComparison.OrdinalIgnoreCase))
                {
                    string ws = o.Value<string>("webSocketDebuggerUrl");
                    if (!string.IsNullOrEmpty(ws) && Uri.TryCreate(ws, UriKind.Absolute, out var uri))
                        return uri.PathAndQuery;
                }
            }
            return null;
        }

        private static Process LaunchPopupScript(string scriptPath, string mode, int port, string targetSpec, string label, bool equipHeld, string initialUrl)
        {
            try
            {
                string esc(string v) => (v ?? "").Replace("\"", "\\\"");
                string args =
                    $"-NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File \"{scriptPath}\" " +
                    $"-Mode \"{mode}\" -Port {port} -TargetSpec \"{esc(targetSpec)}\" -Label \"{esc(label)}\" -Held {(equipHeld ? 1 : 0)} -InitialUrl \"{esc(initialUrl)}\"";
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                return Process.Start(psi);
            }
            catch
            {
                return null;
            }
        }

        public static string BuildPopupScriptSource() => PopupScriptTemplate;

        private static string EnsurePopupScriptWritten()
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "BananaBotEdgeUi");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "EdgePopup.ps1");
                if (!File.Exists(path) || cachedScriptPath != path || File.ReadAllText(path, Encoding.UTF8) != PopupScriptTemplate)
                {
                    File.WriteAllText(path, PopupScriptTemplate, new UTF8Encoding(false));
                    cachedScriptPath = path;
                }
                return path;
            }
            catch
            {
                return null;
            }
        }

        private const string PopupScriptTemplate = @"param(
    [string]$Mode = 'url',
    [int]$Port = 0,
    [string]$TargetSpec = '',
    [string]$Label = 'Cinema Screen',
    [int]$Held = 0,
    [string]$InitialUrl = ''
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$bg = [System.Drawing.Color]::FromArgb(20, 20, 25)
$panelBg = [System.Drawing.Color]::FromArgb(30, 30, 38)
$gold = [System.Drawing.Color]::FromArgb(255, 215, 51)
$txtCol = [System.Drawing.Color]::FromArgb(238, 238, 245)
$muted = [System.Drawing.Color]::FromArgb(165, 165, 180)
$btnDark = [System.Drawing.Color]::FromArgb(46, 46, 58)
$btnBlue = [System.Drawing.Color]::FromArgb(42, 92, 160)
$btnGreen = [System.Drawing.Color]::FromArgb(48, 128, 66)
$btnRed = [System.Drawing.Color]::FromArgb(165, 42, 42)
$baseUrl = 'http://127.0.0.1:' + $Port

function Send-ApiPost([string]$path, [hashtable]$payload) {
    try {
        $json = $payload | ConvertTo-Json -Compress
        Invoke-RestMethod -Uri ($baseUrl + $path) -Method Post -ContentType 'application/json; charset=utf-8' -Body $json -TimeoutSec 4 | Out-Null
        return $true
    } catch {
        return $false
    }
}

function Send-ApiGet([string]$path) {
    try {
        return Invoke-RestMethod -Uri ($baseUrl + $path) -Method Get -TimeoutSec 2
    } catch {
        return $null
    }
}

function Make-Button([string]$text, [int]$x, [int]$y, [int]$w, [int]$h, $color) {
    $b = New-Object System.Windows.Forms.Button
    $b.Text = $text
    $b.Location = New-Object System.Drawing.Point($x, $y)
    $b.Size = New-Object System.Drawing.Size($w, $h)
    $b.FlatStyle = 'Flat'
    $b.FlatAppearance.BorderSize = 0
    $b.BackColor = $color
    $b.ForeColor = [System.Drawing.Color]::White
    $b.Font = New-Object System.Drawing.Font('Segoe UI', 9, [System.Drawing.FontStyle]::Bold)
    return $b
}

if ($Mode -eq 'url') {
    $form = New-Object System.Windows.Forms.Form
    $form.Text = 'Banana Botter - Microsoft Edge Stream Launcher'
    $form.Size = New-Object System.Drawing.Size(560, 225)
    $form.StartPosition = 'CenterScreen'
    $form.FormBorderStyle = 'FixedDialog'
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false
    $form.TopMost = $true
    $form.BackColor = $bg
    $form.ForeColor = $txtCol

    $hdr = New-Object System.Windows.Forms.Label
    $hdr.Text = 'Streaming to: ' + $Label + '  (Microsoft Edge Live Capture)'
    $hdr.Location = New-Object System.Drawing.Point(16, 12)
    $hdr.Size = New-Object System.Drawing.Size(520, 22)
    $hdr.ForeColor = $gold
    $hdr.Font = New-Object System.Drawing.Font('Segoe UI', 10, [System.Drawing.FontStyle]::Bold)
    $form.Controls.Add($hdr)

    $sub = New-Object System.Windows.Forms.Label
    $sub.Text = 'Enter a website URL or search query (opens in Microsoft Edge and streams into Gorilla Tag):'
    $sub.Location = New-Object System.Drawing.Point(16, 36)
    $sub.Size = New-Object System.Drawing.Size(520, 18)
    $sub.ForeColor = $muted
    $sub.Font = New-Object System.Drawing.Font('Segoe UI', 8.5)
    $form.Controls.Add($sub)

    $tb = New-Object System.Windows.Forms.TextBox
    $tb.Location = New-Object System.Drawing.Point(16, 60)
    $tb.Size = New-Object System.Drawing.Size(512, 28)
    $tb.BackColor = $panelBg
    $tb.ForeColor = $txtCol
    $tb.BorderStyle = 'FixedSingle'
    $tb.Font = New-Object System.Drawing.Font('Segoe UI', 10.5)
    $tb.Text = $InitialUrl
    $form.Controls.Add($tb)

    $quickSites = @(
        @{ Name = 'YouTube'; Url = 'https://www.youtube.com' },
        @{ Name = 'Hulu'; Url = 'https://www.hulu.com' },
        @{ Name = 'Netflix'; Url = 'https://www.netflix.com' },
        @{ Name = 'Twitch'; Url = 'https://www.twitch.tv' },
        @{ Name = 'Google'; Url = 'https://www.google.com' }
    )
    $qx = 16
    foreach ($qs in $quickSites) {
        $qb = Make-Button $qs.Name $qx 98 96 28 $btnDark
        $qUrl = $qs.Url
        $qb.Add_Click({
            $tb.Text = $qUrl
            $tb.Focus()
            $tb.SelectAll()
        }.GetNewClosure())
        $form.Controls.Add($qb)
        $qx += 104
    }

    $launchBtn = Make-Button 'Launch in Microsoft Edge && Stream' 16 140 370 36 $btnGreen
    $cancelBtn = Make-Button 'Cancel' 398 140 130 36 $btnRed
    $form.Controls.Add($launchBtn)
    $form.Controls.Add($cancelBtn)

    $doLaunch = {
        $val = $tb.Text.Trim()
        if ([string]::IsNullOrWhiteSpace($val)) { $val = 'https://www.youtube.com' }
        Send-ApiPost '/launch' @{
            url = $val
            targetSpec = $TargetSpec
            label = $Label
            equipHeldItem = ($Held -eq 1)
        } | Out-Null
        $form.Close()
    }

    $launchBtn.Add_Click($doLaunch)
    $cancelBtn.Add_Click({ $form.Close() })
    $form.AcceptButton = $launchBtn
    $form.CancelButton = $cancelBtn
    $form.Add_Shown({
        $form.Activate()
        $tb.Focus()
        $tb.SelectAll()
    })

    [void]$form.ShowDialog()
} else {
    $form = New-Object System.Windows.Forms.Form
    $form.Text = 'Banana Botter - Edge Stream Controller'
    $form.Size = New-Object System.Drawing.Size(576, 308)
    $form.StartPosition = 'Manual'
    $wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $form.Location = New-Object System.Drawing.Point(($wa.Right - 592), ($wa.Bottom - 324))
    $form.FormBorderStyle = 'FixedDialog'
    $form.MaximizeBox = $false
    $form.TopMost = $true
    $form.BackColor = $bg
    $form.ForeColor = $txtCol

    $statusLbl = New-Object System.Windows.Forms.Label
    $statusLbl.Text = 'Status: Connecting... | Target: ' + $Label
    $statusLbl.Location = New-Object System.Drawing.Point(14, 10)
    $statusLbl.Size = New-Object System.Drawing.Size(440, 20)
    $statusLbl.ForeColor = $gold
    $statusLbl.Font = New-Object System.Drawing.Font('Segoe UI', 9.5, [System.Drawing.FontStyle]::Bold)
    $form.Controls.Add($statusLbl)

    $topChk = New-Object System.Windows.Forms.CheckBox
    $topChk.Text = 'On Top'
    $topChk.Checked = $true
    $topChk.Location = New-Object System.Drawing.Point(470, 9)
    $topChk.Size = New-Object System.Drawing.Size(80, 20)
    $topChk.ForeColor = $muted
    $topChk.Add_CheckedChanged({ $form.TopMost = $topChk.Checked })
    $form.Controls.Add($topChk)

    $addr = New-Object System.Windows.Forms.TextBox
    $addr.Location = New-Object System.Drawing.Point(14, 36)
    $addr.Size = New-Object System.Drawing.Size(348, 25)
    $addr.BackColor = $panelBg
    $addr.ForeColor = $txtCol
    $addr.BorderStyle = 'FixedSingle'
    $addr.Font = New-Object System.Drawing.Font('Segoe UI', 9.5)
    $addr.Text = $InitialUrl
    $form.Controls.Add($addr)

    $goBtn = Make-Button 'Go' 368 35 56 26 $btnBlue
    $newBtn = Make-Button 'URL Popup' 430 35 68 26 $btnDark
    $focBtn = Make-Button 'Focus' 504 35 48 26 $btnDark
    $goBtn.Add_Click({
        $u = $addr.Text.Trim()
        if ($u.Length -gt 0) { Send-ApiPost '/nav' @{ url = $u } | Out-Null }
    })
    $newBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'open_url_popup'; arg = '' } | Out-Null })
    $focBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'focus'; arg = '' } | Out-Null })
    $form.Controls.Add($goBtn)
    $form.Controls.Add($newBtn)
    $form.Controls.Add($focBtn)

    # Browser row
    $bLbl = New-Object System.Windows.Forms.Label
    $bLbl.Text = 'BROWSER'
    $bLbl.Location = New-Object System.Drawing.Point(14, 72)
    $bLbl.Size = New-Object System.Drawing.Size(120, 14)
    $bLbl.ForeColor = $muted
    $bLbl.Font = New-Object System.Drawing.Font('Segoe UI', 7.5, [System.Drawing.FontStyle]::Bold)
    $form.Controls.Add($bLbl)

    $backBtn = Make-Button 'Back' 14 88 128 30 $btnDark
    $fwdBtn = Make-Button 'Forward' 148 88 128 30 $btnDark
    $relBtn = Make-Button 'Reload' 282 88 128 30 $btnDark
    $fillBtn = Make-Button 'Fill Video' 416 88 136 30 $btnBlue
    $backBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'back'; arg = '' } | Out-Null })
    $fwdBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'forward'; arg = '' } | Out-Null })
    $relBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'reload'; arg = '' } | Out-Null })
    $fillBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'fillvideo'; arg = '' } | Out-Null })
    $form.Controls.AddRange(@($backBtn, $fwdBtn, $relBtn, $fillBtn))

    # Playback row
    $pLbl = New-Object System.Windows.Forms.Label
    $pLbl.Text = 'MEDIA PLAYBACK (EDGE VIDEO)'
    $pLbl.Location = New-Object System.Drawing.Point(14, 128)
    $pLbl.Size = New-Object System.Drawing.Size(260, 14)
    $pLbl.ForeColor = $muted
    $pLbl.Font = New-Object System.Drawing.Font('Segoe UI', 7.5, [System.Drawing.FontStyle]::Bold)
    $form.Controls.Add($pLbl)

    $ppBtn = Make-Button 'Play/Pause' 14 144 96 30 $btnGreen
    $bk10Btn = Make-Button '-10s' 116 144 62 30 $btnDark
    $fw10Btn = Make-Button '+10s' 184 144 62 30 $btnDark
    $rstBtn = Make-Button 'Restart' 252 144 74 30 $btnDark
    $mutBtn = Make-Button 'Mute' 332 144 68 30 $btnDark
    $vDnBtn = Make-Button 'Vol -' 406 144 70 30 $btnDark
    $vUpBtn = Make-Button 'Vol +' 482 144 70 30 $btnDark
    $ppBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'playpause'; arg = '' } | Out-Null })
    $bk10Btn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'seek'; arg = '-10' } | Out-Null })
    $fw10Btn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'seek'; arg = '10' } | Out-Null })
    $rstBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'restart'; arg = '' } | Out-Null })
    $mutBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'mute'; arg = '' } | Out-Null })
    $vDnBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'vol'; arg = '-0.1' } | Out-Null })
    $vUpBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'vol'; arg = '0.1' } | Out-Null })
    $form.Controls.AddRange(@($ppBtn, $bk10Btn, $fw10Btn, $rstBtn, $mutBtn, $vDnBtn, $vUpBtn))

    # Game screen row
    $gLbl = New-Object System.Windows.Forms.Label
    $gLbl.Text = 'IN-GAME SCREEN'
    $gLbl.Location = New-Object System.Drawing.Point(14, 184)
    $gLbl.Size = New-Object System.Drawing.Size(200, 14)
    $gLbl.ForeColor = $muted
    $gLbl.Font = New-Object System.Drawing.Font('Segoe UI', 7.5, [System.Drawing.FontStyle]::Bold)
    $form.Controls.Add($gLbl)

    $szDnBtn = Make-Button 'Size -' 14 200 78 32 $btnDark
    $szUpBtn = Make-Button 'Size +' 98 200 78 32 $btnDark
    $mvBtn = Make-Button 'Move To Me' 182 200 100 32 $btnBlue
    $lbBtn = Make-Button 'Audio -> Bots: OFF' 288 200 144 32 $btnDark
    $stpBtn = Make-Button 'Stop && Close' 438 200 114 32 $btnRed
    $szDnBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'scale'; arg = '-0.2' } | Out-Null })
    $szUpBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'scale'; arg = '0.2' } | Out-Null })
    $mvBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'movetome'; arg = '' } | Out-Null })
    $lbBtn.Add_Click({ Send-ApiPost '/cmd' @{ op = 'loopback'; arg = '' } | Out-Null })
    $stpBtn.Add_Click({
        Send-ApiPost '/cmd' @{ op = 'stop'; arg = '' } | Out-Null
        $form.Close()
    })
    $form.Controls.AddRange(@($szDnBtn, $szUpBtn, $mvBtn, $lbBtn, $stpBtn))

    $footLbl = New-Object System.Windows.Forms.Label
    $footLbl.Text = 'Tip: Click Fill Video after starting a YouTube/Hulu video to fill the whole in-game screen.'
    $footLbl.Location = New-Object System.Drawing.Point(14, 244)
    $footLbl.Size = New-Object System.Drawing.Size(538, 18)
    $footLbl.ForeColor = $muted
    $footLbl.Font = New-Object System.Drawing.Font('Segoe UI', 8)
    $form.Controls.Add($footLbl)

    $form.AcceptButton = $goBtn

    $missCount = 0
    $timer = New-Object System.Windows.Forms.Timer
    $timer.Interval = 1000
    $timer.Add_Tick({
        $st = Send-ApiGet '/status'
        if ($null -eq $st) {
            $script:missCount++
            if ($script:missCount -ge 4) { $timer.Stop(); $form.Close() }
            return
        }
        $script:missCount = 0
        $statusLbl.Text = $st.status + ' | ' + $st.fps + ' FPS | ' + $st.target
        if ($st.loopback) {
            $lbBtn.Text = 'Audio -> Bots: ON'
            $lbBtn.BackColor = $btnGreen
        } else {
            $lbBtn.Text = 'Audio -> Bots: OFF'
            $lbBtn.BackColor = $btnDark
        }
        if (-not $addr.Focused -and $st.url -and $addr.Text -ne $st.url) {
            $addr.Text = $st.url
        }
    })
    $form.Add_FormClosed({ $timer.Stop(); $timer.Dispose() })
    $timer.Start()

    [void]$form.ShowDialog()
}
";

        #region Win32 Interop
        private const int WM_CLOSE = 0x0010;
        private const int SW_RESTORE = 9;
        private const uint PW_RENDERFULLCONTENT = 0x00000002;
        private const int SRCCOPY = 0x00CC0020;
        private const int HALFTONE = 4;
        private const uint BI_RGB = 0;
        private const uint DIB_RGB_COLORS = 0;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessageW(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern int SetStretchBltMode(IntPtr hdc, int iStretchMode);

        [DllImport("gdi32.dll")]
        private static extern bool SetBrushOrgEx(IntPtr hdc, int nXOrg, int nYOrg, IntPtr lppt);

        [DllImport("gdi32.dll")]
        private static extern bool StretchBlt(IntPtr hdcDest, int nXOriginDest, int nYOriginDest, int nWidthDest, int nHeightDest, IntPtr hdcSrc, int nXOriginSrc, int nYOriginSrc, int nWidthSrc, int nHeightSrc, int dwRop);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);
        #endregion
    }
}
