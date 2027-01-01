using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YellowBotMenu
{
    /// <summary>
    /// Toggleable Larry-style AI Logging & Monitoring GUI (hotkey F7) plus the explicit
    /// AI Mode Warning confirmation modal shown before starting the local LLM / voice agent.
    /// Modeled after the compact amber-bordered dark overlay from Gorilla Motion / Larry.
    /// </summary>
    public static class AiLoggingGui
    {
        public sealed class AiLogEntry
        {
            public string TimeStr;
            public string Kind;    // "heard", "reply", "status", "memory"
            public string Speaker;
            public string Text;
            public string Model;
            public int LatencyMs;
        }

        private static readonly object logLock = new object();
        private static readonly List<AiLogEntry> entries = new List<AiLogEntry>(512);
        private static readonly List<AiLogEntry> memoryEntries = new List<AiLogEntry>(128);
        private static bool logLoaded;
        private static string logFilePath;
        private static bool sessionWarningAccepted;

        private static MenuConfig boundConfig;
        private static BotBridgeClient boundBridge;
        private static BananaConsole boundConsole;

        // Pending warning modal state
        private static bool warningModalOpen;
        private static string warningActionTitle = "AI Mode";
        private static Action pendingEnableCallback;

        // Overlay window layout & state
        private static bool hasWindowRect;
        private static Rect windowRect;
        private static bool draggingWindow;
        private static Vector2 dragOffset;
        private static bool minimized;
        private static bool followNewest = true;
        private static bool showOlder;
        private static Vector2 chatScroll;
        private static Vector2 browserScroll;
        private static int activeBrowserTab; // 0=Logs, 1=Pathing, 2=Players, 3=Memory, 4=Model
        private static string inputText = "";
        private static bool inputFocused;
        private static int lastEntryCountRendered;

        // Cached flat textures & procedural mood avatars
        private static Texture2D whiteTex;
        private static Texture2D avatarHappyTex;
        private static Texture2D avatarThinkingTex;
        private static Texture2D avatarAmazedTex;
        private static Texture2D avatarHuntingTex;
        private static GUIStyle titleStyle;
        private static GUIStyle smallStyle;
        private static GUIStyle smallBoldStyle;
        private static GUIStyle smallItalicStyle;
        private static GUIStyle smallCenterStyle;
        private static GUIStyle tabStyle;
        private static GUIStyle btnStyle;
        private static GUIStyle inputStyle;
        private static GUIStyle pillStyle;
        private static GUIStyle warnTitleStyle;
        private static GUIStyle warnBodyStyle;
        private static bool stylesReady;

        // Live bot POV camera ("what BananaBot sees")
        private static Camera povCam;
        private static RenderTexture povRt;
        private static float nextPovRenderAt;
        private const int PovW = 256;
        private const int PovH = 144;

        // Palette matching the reference dark navy/amber monitor GUI
        private static readonly Color ColBgWindow = new Color(0.045f, 0.055f, 0.080f, 0.94f);
        private static readonly Color ColBgPane = new Color(0.032f, 0.038f, 0.055f, 0.96f);
        private static readonly Color ColTitleBar = new Color(0.106f, 0.145f, 0.227f, 0.98f);
        private static readonly Color ColBorderAmber = new Color(0.898f, 0.580f, 0.149f, 1.0f);
        private static readonly Color ColBorderYellow = new Color(1.000f, 0.800f, 0.000f, 1.0f);
        private static readonly Color ColBorderSlate = new Color(0.255f, 0.314f, 0.427f, 1.0f);
        private static readonly Color ColTabActive = new Color(0.200f, 0.345f, 0.620f, 1.0f);
        private static readonly Color ColTabIdle = new Color(0.118f, 0.145f, 0.210f, 1.0f);
        private static readonly Color ColTextWhite = new Color(0.94f, 0.95f, 0.97f, 1f);
        private static readonly Color ColTextGray = new Color(0.58f, 0.63f, 0.72f, 1f);
        private static readonly Color ColTextGold = new Color(0.96f, 0.67f, 0.18f, 1f);
        private static readonly Color ColTextGreen = new Color(0.24f, 0.86f, 0.34f, 1f);
        private static readonly Color ColCyanPath = new Color(0.12f, 0.92f, 0.96f, 0.95f);
        private static readonly Color ColWarnBg = new Color(0.051f, 0.067f, 0.102f, 0.97f);
        private static readonly Color ColDotBlue = new Color(0.26f, 0.62f, 0.98f, 1f);
        private static readonly Color ColDotGreen = new Color(0.25f, 0.88f, 0.38f, 1f);
        private static readonly Color ColDotYellow = new Color(0.98f, 0.80f, 0.18f, 1f);
        private static readonly Color ColDotOff = new Color(0.35f, 0.38f, 0.44f, 1f);

        private static readonly string[] BrowserTabs = { "Logs", "Pathing", "Players", "Memory", "Model" };

        public static bool IsWarningModalOpen => warningModalOpen;
        public static bool IsInputFocused => inputFocused;

        public static void Bind(MenuConfig cfg, BotBridgeClient bridge, BananaConsole console)
        {
            boundConfig = cfg;
            boundBridge = bridge;
            boundConsole = console;
            EnsureLogLoaded();
        }

        private static void EnsureLogLoaded()
        {
            if (logLoaded) return;
            logLoaded = true;
            try
            {
                string dir = Path.Combine(BepInEx.Paths.ConfigPath, "BananaBotMenu");
                Directory.CreateDirectory(dir);
                logFilePath = Path.Combine(dir, "ai_chat_log.txt");
                if (File.Exists(logFilePath))
                {
                    string[] lines = File.ReadAllLines(logFilePath);
                    int start = Math.Max(0, lines.Length - 200);
                    lock (logLock)
                    {
                        for (int i = start; i < lines.Length; i++)
                        {
                            string ln = lines[i];
                            if (string.IsNullOrWhiteSpace(ln)) continue;
                            entries.Add(ParsePersistedLine(ln));
                        }
                    }
                }
            }
            catch { }
        }

        private static AiLogEntry ParsePersistedLine(string line)
        {
            string time = DateTime.Now.ToString("MM/dd HH:mm");
            string rest = line;
            if (line.Length > 13 && line[2] == '/' && line[5] == ' ' && line[8] == ':')
            {
                time = line.Substring(0, 11);
                rest = line.Substring(12).TrimStart();
            }
            if (rest.StartsWith("AI:"))
                return new AiLogEntry { TimeStr = time, Kind = "reply", Speaker = "AI", Text = rest.Substring(3).Trim() };
            if (rest.StartsWith("*"))
                return new AiLogEntry { TimeStr = time, Kind = "memory", Speaker = "System", Text = rest.Substring(1).Trim() };
            int saidIdx = rest.IndexOf(" said:", StringComparison.OrdinalIgnoreCase);
            if (saidIdx > 0)
                return new AiLogEntry { TimeStr = time, Kind = "heard", Speaker = rest.Substring(0, saidIdx), Text = rest.Substring(saidIdx + 6).Trim() };
            return new AiLogEntry { TimeStr = time, Kind = "status", Speaker = "System", Text = rest };
        }

        public static void AddSystemLog(string text)
        {
            RecordEngineAiEvent("status", "System", text, boundBridge?.AiActiveModel ?? "", 0);
        }

        public static void RecordEngineAiEvent(string kind, string speaker, string text, string model, int latencyMs)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            EnsureLogLoaded();
            string cleanKind = string.IsNullOrWhiteSpace(kind) ? "status" : kind.ToLowerInvariant();
            string time = DateTime.Now.ToString("MM/dd HH:mm");
            var entry = new AiLogEntry
            {
                TimeStr = time,
                Kind = cleanKind,
                Speaker = string.IsNullOrWhiteSpace(speaker) ? "System" : speaker.Trim(),
                Text = text.Trim(),
                Model = model ?? "",
                LatencyMs = latencyMs
            };

            lock (logLock)
            {
                entries.Add(entry);
                if (entries.Count > 2000)
                    entries.RemoveRange(0, entries.Count - 2000);
                if (cleanKind == "memory" || cleanKind == "reply")
                {
                    memoryEntries.Add(entry);
                    if (memoryEntries.Count > 200)
                        memoryEntries.RemoveRange(0, memoryEntries.Count - 200);
                }
            }

            try
            {
                if (!string.IsNullOrEmpty(logFilePath))
                {
                    string formatted = cleanKind switch
                    {
                        "heard" => $"{time} {entry.Speaker} said: {entry.Text}",
                        "reply" => $"{time} AI: {entry.Text}",
                        "memory" => $"{time} * {entry.Text}",
                        _ => $"{time} {entry.Text}"
                    };
                    File.AppendAllText(logFilePath, formatted + Environment.NewLine);
                }
            }
            catch { }
        }

        public static void RequestEnableAiWithWarning(
            string actionTitle,
            MenuConfig cfg,
            BotBridgeClient bridge,
            BananaConsole console,
            Action onConfirmed)
        {
            boundConfig = cfg ?? boundConfig;
            boundBridge = bridge ?? boundBridge;
            boundConsole = console ?? boundConsole;

            if (sessionWarningAccepted)
            {
                onConfirmed?.Invoke();
                return;
            }

            warningActionTitle = string.IsNullOrWhiteSpace(actionTitle) ? "AI Mode" : actionTitle;
            pendingEnableCallback = onConfirmed;
            warningModalOpen = true;
            try
            {
                boundConsole?.ShowToast($"[AI Warning] Confirm '{warningActionTitle}' in overlay before running local model.", 3.5f);
            }
            catch { }
        }

        public static void Tick(BotBridgeClient bridge, MenuConfig cfg, BananaConsole console)
        {
            boundBridge = bridge ?? boundBridge;
            boundConfig = cfg ?? boundConfig;
            boundConsole = console ?? boundConsole;

            // F7 toggles the Larry-style AI Logging GUI (when not typing in a text field)
            var kb = Keyboard.current;
            if (kb != null && !inputFocused && GUIUtility.keyboardControl == 0)
            {
                if (kb.f7Key.wasPressedThisFrame && boundConfig != null)
                {
                    boundConfig.AiLoggingGuiEnabled = !boundConfig.AiLoggingGuiEnabled;
                    try { YellowBotPlugin.SaveAllConfigNow(); } catch { }
                    if (!boundConfig.AiLoggingGuiEnabled)
                        DestroyPovCamera();
                    boundConsole?.ShowToast(boundConfig.AiLoggingGuiEnabled ? "AI Logging GUI ON (F7)" : "AI Logging GUI OFF (F7)", 1.5f);
                }
            }

            if (warningModalOpen && kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                warningModalOpen = false;
                pendingEnableCallback = null;
            }

            // Update bot POV RenderTexture at ~15 FPS only when GUI is visible & expanded
            bool guiVisible = boundConfig != null && boundConfig.AiLoggingGuiEnabled && !minimized && !BananaEmoteWheel.IsOpen;
            if (guiVisible && Time.unscaledTime >= nextPovRenderAt)
            {
                nextPovRenderAt = Time.unscaledTime + (1f / 15f);
                RenderBotPovFrame();
            }
            else if (!guiVisible && povCam != null)
            {
                DestroyPovCamera();
            }
        }

        private static void RenderBotPovFrame()
        {
            try
            {
                if (boundBridge == null) return;
                if (povRt == null)
                {
                    povRt = new RenderTexture(PovW, PovH, 16, RenderTextureFormat.ARGB32);
                    povRt.filterMode = FilterMode.Bilinear;
                    povRt.Create();
                }
                if (povCam == null)
                {
                    var go = new GameObject("BananaBotAiPovCam");
                    go.hideFlags = HideFlags.HideAndDontSave;
                    povCam = go.AddComponent<Camera>();
                    povCam.enabled = false;
                    povCam.fieldOfView = 78f;
                    povCam.nearClipPlane = 0.08f;
                    povCam.farClipPlane = 120f;
                    povCam.targetTexture = povRt;
                    povCam.allowHDR = false;
                    povCam.allowMSAA = false;
                    if (Camera.main != null)
                        povCam.cullingMask = Camera.main.cullingMask;
                }

                Vector3 pos;
                Vector3 fwd;
                if (boundBridge.AiNavDebug.HasLeadBot)
                {
                    pos = boundBridge.AiNavDebug.LeadBotPos + Vector3.up * 0.24f;
                    fwd = boundBridge.AiNavDebug.LeadBotForward;
                }
                else if (Camera.main != null)
                {
                    pos = Camera.main.transform.position;
                    fwd = Camera.main.transform.forward;
                }
                else return;

                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                povCam.transform.position = pos + fwd.normalized * 0.14f;
                povCam.transform.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                povCam.Render();
            }
            catch { }
        }

        private static void DestroyPovCamera()
        {
            try { if (povCam != null) UnityEngine.Object.Destroy(povCam.gameObject); } catch { }
            try { if (povRt != null) { povRt.Release(); UnityEngine.Object.Destroy(povRt); } } catch { }
            povCam = null;
            povRt = null;
        }

        public static void Dispose()
        {
            DestroyPovCamera();
            warningModalOpen = false;
            pendingEnableCallback = null;
            try { if (whiteTex != null) UnityEngine.Object.Destroy(whiteTex); } catch { }
            try { if (avatarHappyTex != null) UnityEngine.Object.Destroy(avatarHappyTex); } catch { }
            try { if (avatarThinkingTex != null) UnityEngine.Object.Destroy(avatarThinkingTex); } catch { }
            try { if (avatarAmazedTex != null) UnityEngine.Object.Destroy(avatarAmazedTex); } catch { }
            try { if (avatarHuntingTex != null) UnityEngine.Object.Destroy(avatarHuntingTex); } catch { }
            whiteTex = avatarHappyTex = avatarThinkingTex = avatarAmazedTex = avatarHuntingTex = null;
            stylesReady = false;
        }

        private static void EnsureStyles()
        {
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                whiteTex.SetPixel(0, 0, Color.white);
                whiteTex.Apply();
            }
            if (avatarHappyTex == null) avatarHappyTex = BuildMoodAvatar(0);
            if (avatarThinkingTex == null) avatarThinkingTex = BuildMoodAvatar(1);
            if (avatarAmazedTex == null) avatarAmazedTex = BuildMoodAvatar(2);
            if (avatarHuntingTex == null) avatarHuntingTex = BuildMoodAvatar(3);

            if (stylesReady) return;
            stylesReady = true;

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip
            };
            titleStyle.normal.textColor = ColTextWhite;

            smallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                richText = false,
                padding = new RectOffset(2, 2, 1, 1)
            };
            smallStyle.normal.textColor = ColTextWhite;

            smallBoldStyle = new GUIStyle(smallStyle) { fontStyle = FontStyle.Bold };
            smallItalicStyle = new GUIStyle(smallStyle) { fontStyle = FontStyle.Italic };
            smallItalicStyle.normal.textColor = ColTextGray;
            smallCenterStyle = new GUIStyle(smallStyle) { alignment = TextAnchor.MiddleCenter };

            tabStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 2, 2)
            };
            tabStyle.normal.background = whiteTex;
            tabStyle.hover.background = whiteTex;
            tabStyle.active.background = whiteTex;
            tabStyle.normal.textColor = ColTextWhite;

            btnStyle = new GUIStyle(tabStyle) { fontSize = 10 };

            inputStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(6, 6, 2, 2)
            };
            inputStyle.normal.background = whiteTex;
            inputStyle.focused.background = whiteTex;
            inputStyle.normal.textColor = ColTextWhite;
            inputStyle.focused.textColor = ColTextWhite;

            pillStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            pillStyle.normal.textColor = ColTextWhite;

            warnTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            warnTitleStyle.normal.textColor = ColBorderAmber;

            warnBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true,
                richText = true,
                alignment = TextAnchor.UpperLeft
            };
            warnBodyStyle.normal.textColor = ColTextWhite;
        }

        private static Texture2D BuildMoodAvatar(int mood)
        {
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var clear = new Color(0f, 0f, 0f, 0f);
            Color face = mood == 3 ? new Color(0.82f, 0.30f, 0.22f, 1f) : new Color(0.45f, 0.54f, 0.62f, 1f);
            Color faceDark = mood == 3 ? new Color(0.55f, 0.16f, 0.12f, 1f) : new Color(0.30f, 0.38f, 0.45f, 1f);
            Color hat = new Color(0.08f, 0.09f, 0.12f, 1f);
            Color band = new Color(0.95f, 0.72f, 0.18f, 1f);

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    Color c = clear;
                    float dx = x - 32f;
                    float dy = y - 24f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r < 20f)
                        c = r > 17.5f ? faceDark : face;

                    // Top hat brim (y 40..44) & crown (y 44..58)
                    if (y >= 40 && y <= 44 && Mathf.Abs(dx) <= 22f) c = hat;
                    else if (y >= 45 && y <= 58 && Mathf.Abs(dx) <= 13f) c = y <= 48 ? band : hat;

                    // Eyes
                    bool lEye = Mathf.Abs(x - 24f) <= (mood == 2 ? 4f : 3f) && Mathf.Abs(y - 28f) <= (mood == 2 ? 4f : 3f);
                    bool rEye = Mathf.Abs(x - 40f) <= (mood == 2 ? 4f : 3f) && Mathf.Abs(y - 28f) <= (mood == 2 ? 4f : 3f);
                    if (lEye || rEye)
                    {
                        float ex = x < 32 ? x - 24f : x - 40f;
                        float ey = y - 28f;
                        c = (Mathf.Abs(ex) <= 1.2f && Mathf.Abs(ey) <= 1.2f) ? Color.black : Color.white;
                    }

                    // Mouth
                    if (mood == 0 && y >= 14 && y <= 18 && Mathf.Abs(dx) <= 8f)
                    {
                        float curve = 14f + (dx * dx) * 0.055f;
                        if (Mathf.Abs(y - curve) <= 1.4f) c = Color.black;
                    }
                    else if (mood == 1 && y >= 15 && y <= 17 && Mathf.Abs(dx) <= 6f)
                    {
                        c = Color.black;
                    }
                    else if (mood == 2 && Mathf.Sqrt(dx * dx + (y - 16f) * (y - 16f)) <= 4.2f)
                    {
                        c = Color.black;
                    }
                    else if (mood == 3 && y >= 14 && y <= 18 && Mathf.Abs(dx) <= 9f)
                    {
                        float curve = 18f - (dx * dx) * 0.045f;
                        if (Mathf.Abs(y - curve) <= 1.4f) c = Color.black;
                    }

                    tex.SetPixel(x, y, c);
                }
            }
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            return tex;
        }

        private static void FillRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, whiteTex);
            GUI.color = prev;
        }

        private static void DrawBorder(Rect r, Color c, float t = 1f)
        {
            FillRect(new Rect(r.x, r.y, r.width, t), c);
            FillRect(new Rect(r.x, r.yMax - t, r.width, t), c);
            FillRect(new Rect(r.x, r.y, t, r.height), c);
            FillRect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        private static void DrawLine(Vector2 a, Vector2 b, Color c, float width)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Matrix4x4 prevM = GUI.matrix;
            Color prevC = GUI.color;
            GUI.color = c;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), whiteTex);
            GUI.matrix = prevM;
            GUI.color = prevC;
        }

        public static void DrawOnGui(BotBridgeClient bridge)
        {
            if (bridge == null || Event.current == null) return;
            boundBridge = bridge;
            bool showLogGui = boundConfig != null && boundConfig.AiLoggingGuiEnabled;
            if (!showLogGui && !warningModalOpen) return;

            EnsureStyles();

            if (showLogGui)
            {
                if (Event.current.type == EventType.Repaint && (boundConfig == null || boundConfig.AiWorldDebugOverlay))
                    DrawWorldPathAndTags(bridge);

                DrawTopStatusPills(bridge);
                DrawMainLoggingWindow(bridge);
            }

            if (warningModalOpen)
                DrawWarningModal();
        }

        private static void DrawWorldPathAndTags(BotBridgeClient bridge)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            var nav = bridge.AiNavDebug;
            if (!nav.HasLeadBot) return;

            // Thick cyan projected A* path beam
            if (nav.Waypoints.Count >= 1)
            {
                Vector3 prevW = nav.LeadBotPos + Vector3.up * 0.08f;
                for (int i = 0; i < nav.Waypoints.Count; i++)
                {
                    Vector3 curW = nav.Waypoints[i] + Vector3.up * 0.14f;
                    Vector3 s0 = cam.WorldToScreenPoint(prevW);
                    Vector3 s1 = cam.WorldToScreenPoint(curW);
                    if (s0.z > 0.2f && s1.z > 0.2f)
                    {
                        Vector2 p0 = new Vector2(s0.x, Screen.height - s0.y);
                        Vector2 p1 = new Vector2(s1.x, Screen.height - s1.y);
                        DrawLine(p0, p1, ColCyanPath, 3.0f);
                    }
                    prevW = curW;
                }
            }

            // World-space floating state tag above lead bot
            Vector3 headScreen = cam.WorldToScreenPoint(nav.LeadBotPos + Vector3.up * 0.65f);
            if (headScreen.z > 0.3f)
            {
                string tag = bridge.AiIsSpeaking && !string.IsNullOrEmpty(bridge.AiLastReply)
                    ? $"says: {Truncate(bridge.AiLastReply, 56)}"
                    : nav.StateLabel;
                float w = Mathf.Clamp(tag.Length * 6.8f + 16f, 80f, 320f);
                Rect tr = new Rect(headScreen.x - w * 0.5f, Screen.height - headScreen.y - 22f, w, 20f);
                FillRect(tr, new Color(0.05f, 0.06f, 0.09f, 0.88f));
                DrawBorder(tr, bridge.AiIsSpeaking ? ColTextGreen : ColBorderSlate, 1f);
                GUI.Label(tr, tag, smallCenterStyle);
            }
        }

        private static void DrawTopStatusPills(BotBridgeClient bridge)
        {
            string room = string.IsNullOrEmpty(bridge.EngineRoom) ? "OFFLINE" : bridge.EngineRoom;
            int pCount = bridge.AiNavDebug.NearbyPlayers.Count + (bridge.AiNavDebug.HasLeadBot ? 1 : 0);
            string mdl = string.IsNullOrEmpty(bridge.AiActiveModel) ? "auto" : bridge.AiActiveModel;
            string line1 = $"BananaBot: {bridge.AiNavDebug.StateLabel}";
            string line2 = $"code {room}: {pCount} players  |  {mdl} ({bridge.AiLastLatencyMs}ms)";

            float w1 = Mathf.Max(220f, line1.Length * 7.2f + 22f);
            float w2 = Mathf.Max(260f, line2.Length * 6.8f + 22f);
            Rect r1 = new Rect((Screen.width - w1) * 0.5f, 8f, w1, 20f);
            Rect r2 = new Rect((Screen.width - w2) * 0.5f, 30f, w2, 20f);

            FillRect(r1, new Color(0.05f, 0.06f, 0.09f, 0.90f));
            DrawBorder(r1, ColBorderSlate, 1f);
            GUI.Label(r1, line1, pillStyle);

            FillRect(r2, new Color(0.05f, 0.06f, 0.09f, 0.90f));
            DrawBorder(r2, ColBorderSlate, 1f);
            GUI.Label(r2, line2, pillStyle);
        }

        private static void DrawMainLoggingWindow(BotBridgeClient bridge)
        {
            if (!hasWindowRect)
            {
                hasWindowRect = true;
                float ww = Mathf.Clamp(Screen.width * 0.45f, 540f, 780f);
                float wh = Mathf.Clamp(Screen.height * 0.72f, 440f, 680f);
                windowRect = new Rect(Screen.width - ww - 16f, Screen.height - wh - 16f, ww, wh);
            }

            if (minimized)
            {
                Rect minR = new Rect(windowRect.x, windowRect.y, 260f, 26f);
                FillRect(minR, ColTitleBar);
                DrawBorder(minR, ColBorderAmber, 1.5f);
                FillRect(new Rect(minR.x + 8f, minR.y + 8f, 10f, 10f), ColBorderAmber);
                GUI.Label(new Rect(minR.x + 24f, minR.y, 175f, 26f), "BANANABOT  [F7]", titleStyle);
                if (GUI.Button(new Rect(minR.xMax - 52f, minR.y + 3f, 22f, 20f), "+", btnStyle)) minimized = false;
                if (GUI.Button(new Rect(minR.xMax - 26f, minR.y + 3f, 22f, 20f), "X", btnStyle))
                {
                    if (boundConfig != null) boundConfig.AiLoggingGuiEnabled = false;
                    DestroyPovCamera();
                }
                return;
            }

            // Clamp inside screen bounds
            windowRect.x = Mathf.Clamp(windowRect.x, 4f, Mathf.Max(4f, Screen.width - windowRect.width - 4f));
            windowRect.y = Mathf.Clamp(windowRect.y, 4f, Mathf.Max(4f, Screen.height - windowRect.height - 4f));

            // Drag window by title bar
            Rect titleRect = new Rect(windowRect.x, windowRect.y, windowRect.width, 24f);
            Event ev = Event.current;
            if (ev.type == EventType.MouseDown && ev.button == 0 && titleRect.Contains(ev.mousePosition) && ev.mousePosition.x < titleRect.xMax - 56f)
            {
                draggingWindow = true;
                dragOffset = ev.mousePosition - new Vector2(windowRect.x, windowRect.y);
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && draggingWindow)
            {
                windowRect.x = ev.mousePosition.x - dragOffset.x;
                windowRect.y = ev.mousePosition.y - dragOffset.y;
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && draggingWindow)
            {
                draggingWindow = false;
            }

            FillRect(windowRect, ColBgWindow);
            DrawBorder(windowRect, ColBorderAmber, 1.5f);

            // Title bar
            FillRect(titleRect, ColTitleBar);
            DrawBorder(new Rect(titleRect.x, titleRect.yMax - 1f, titleRect.width, 1f), ColBorderSlate, 1f);
            FillRect(new Rect(titleRect.x + 8f, titleRect.y + 7f, 10f, 10f), ColBorderAmber);

            string room = string.IsNullOrEmpty(bridge.EngineRoom) ? "OFFLINE" : bridge.EngineRoom;
            int pCnt = bridge.AiNavDebug.NearbyPlayers.Count + (bridge.AiNavDebug.HasLeadBot ? 1 : 0);
            GUI.Label(new Rect(titleRect.x + 24f, titleRect.y, titleRect.width - 250f, 24f),
                $"BANANABOT · CODE {room}: {pCnt} PLAYERS", titleStyle);

            // EARS / AI / VOICE indicator dots on right of title bar
            float dotX = titleRect.xMax - 220f;
            DrawStatusBadge(new Rect(dotX, titleRect.y + 4f, 52f, 16f), "EARS", bridge.AiListenEnabled ? ColDotBlue : ColDotOff);
            DrawStatusBadge(new Rect(dotX + 54f, titleRect.y + 4f, 40f, 16f), "AI", bridge.AiIsThinking ? ColDotYellow : (bridge.AiModelWarm ? ColDotGreen : ColDotOff));
            DrawStatusBadge(new Rect(dotX + 96f, titleRect.y + 4f, 56f, 16f), "VOICE", bridge.AiIsSpeaking ? ColDotGreen : (bridge.AiListenEnabled ? ColDotBlue : ColDotOff));

            FillRect(new Rect(titleRect.xMax - 50f, titleRect.y + 3f, 21f, 18f), ColTabIdle);
            if (GUI.Button(new Rect(titleRect.xMax - 50f, titleRect.y + 3f, 21f, 18f), "_", btnStyle)) minimized = true;
            FillRect(new Rect(titleRect.xMax - 25f, titleRect.y + 3f, 21f, 18f), new Color(0.45f, 0.14f, 0.14f, 1f));
            if (GUI.Button(new Rect(titleRect.xMax - 25f, titleRect.y + 3f, 21f, 18f), "X", btnStyle))
            {
                if (boundConfig != null) boundConfig.AiLoggingGuiEnabled = false;
                DestroyPovCamera();
                try { YellowBotPlugin.SaveAllConfigNow(); } catch { }
            }

            // Inner columns
            float pad = 6f;
            float bodyY = titleRect.yMax + pad;
            float bodyH = windowRect.yMax - bodyY - pad;
            float leftW = Mathf.Floor((windowRect.width - pad * 3f) * 0.37f);
            float rightX = windowRect.x + pad * 2f + leftW;
            float rightW = windowRect.xMax - rightX - pad;

            DrawLeftColumn(new Rect(windowRect.x + pad, bodyY, leftW, bodyH), bridge);
            DrawRightColumn(new Rect(rightX, bodyY, rightW, bodyH), bridge);
        }

        private static void DrawStatusBadge(Rect r, string label, Color dotColor)
        {
            FillRect(new Rect(r.x, r.y + 4f, 7f, 7f), dotColor);
            GUI.Label(new Rect(r.x + 10f, r.y, r.width - 10f, r.height), label, smallStyle);
        }

        private static void DrawLeftColumn(Rect r, BotBridgeClient bridge)
        {
            float gap = 6f;
            float topH = 92f;
            float povH = Mathf.Floor((r.height - topH - gap * 2f) * 0.50f);
            float mapY = r.y + topH + povH + gap * 2f;
            float mapH = r.yMax - mapY;

            // 1) Top split: "his ears" LED matrix + procedural top-hat mood avatar
            float splitW = (r.width - gap) * 0.52f;
            Rect eqRect = new Rect(r.x, r.y, splitW, topH);
            FillRect(eqRect, ColBgPane);
            DrawBorder(eqRect, ColBorderSlate, 1f);

            int cols = 14, rows = 4;
            float cellPad = 2f;
            float cellW = (eqRect.width - 12f - cellPad * (cols - 1)) / cols;
            float cellH = 9f;
            float lvl = Mathf.Clamp01(bridge.AiAudioLevel * (bridge.AiIsSpeaking ? 2.8f : 2.0f));
            float tNow = Time.unscaledTime;
            for (int c = 0; c < cols; c++)
            {
                float wave = 0.25f + 0.75f * Mathf.Abs(Mathf.Sin(tNow * 6.5f + c * 0.55f));
                float bar = Mathf.Clamp01(lvl * wave + (bridge.AiIsThinking ? 0.22f * wave : 0.06f));
                int lit = Mathf.RoundToInt(bar * rows);
                for (int row = 0; row < rows; row++)
                {
                    float cx = eqRect.x + 6f + c * (cellW + cellPad);
                    float cy = eqRect.y + 10f + (rows - 1 - row) * (cellH + 3f);
                    Color col = row >= lit
                        ? new Color(0.10f, 0.12f, 0.16f, 1f)
                        : (row == 3 ? new Color(0.92f, 0.24f, 0.20f, 1f)
                           : row == 2 ? new Color(0.96f, 0.62f, 0.14f, 1f)
                           : row == 1 ? new Color(0.95f, 0.86f, 0.22f, 1f)
                           : new Color(0.24f, 0.86f, 0.34f, 1f));
                    FillRect(new Rect(cx, cy, cellW, cellH), col);
                }
            }
            GUI.Label(new Rect(eqRect.x, eqRect.yMax - 22f, eqRect.width, 18f), "his ears", smallCenterStyle);

            Rect moodRect = new Rect(eqRect.xMax + gap, r.y, r.width - splitW - gap, topH);
            FillRect(moodRect, ColBgPane);
            DrawBorder(moodRect, ColBorderSlate, 1f);
            bool hunting = bridge.AiNavDebug.StateLabel.StartsWith("chasing");
            bool amazed = !hunting && !string.IsNullOrEmpty(bridge.AiLastSpeaker) && (Time.realtimeSinceStartup - bridge.AiLastSpeakerAt) < 8f;
            Texture2D face = hunting ? avatarHuntingTex : (bridge.AiIsThinking ? avatarThinkingTex : (amazed ? avatarAmazedTex : avatarHappyTex));
            string moodWord = hunting ? "hunting" : (bridge.AiIsThinking ? "thinking" : (amazed ? "amazed" : "happy"));
            if (face != null)
                GUI.DrawTexture(new Rect(moodRect.x + (moodRect.width - 48f) * 0.5f, moodRect.y + 4f, 48f, 48f), face);
            GUI.Label(new Rect(moodRect.x, moodRect.y + 52f, moodRect.width, 16f), moodWord, smallCenterStyle);
            Color prevC = GUI.color;
            GUI.color = ColTextGold;
            GUI.Label(new Rect(moodRect.x + 2f, moodRect.y + 68f, moodRect.width - 4f, 20f),
                Truncate(bridge.AiNavDebug.StateLabel, 24), smallCenterStyle);
            GUI.color = prevC;

            // 2) Middle: "what BananaBot sees" live POV + proximity lines
            Rect povBox = new Rect(r.x, eqRect.yMax + gap, r.width, povH);
            FillRect(povBox, ColBgPane);
            DrawBorder(povBox, ColBorderSlate, 1f);
            GUI.Label(new Rect(povBox.x + 5f, povBox.y + 2f, povBox.width - 10f, 16f), "what BananaBot sees", smallBoldStyle);

            float proxH = 54f;
            Rect feedR = new Rect(povBox.x + 4f, povBox.y + 19f, povBox.width - 8f, Mathf.Max(40f, povBox.height - proxH - 22f));
            if (povRt != null)
                GUI.DrawTexture(feedR, povRt, ScaleMode.ScaleAndCrop);
            else
                FillRect(feedR, new Color(0.08f, 0.09f, 0.12f, 1f));

            float py = feedR.yMax + 2f;
            var near = bridge.AiNavDebug.NearbyPlayers;
            if (near.Count == 0)
            {
                GUI.Label(new Rect(povBox.x + 5f, py, povBox.width - 10f, 16f), "No nearby players detected", smallItalicStyle);
            }
            else
            {
                int maxLines = Math.Min(3, near.Count);
                for (int i = 0; i < maxLines; i++)
                {
                    var np = near[i];
                    string ltxt = $"{np.Name}{(np.IsLava ? " (lava)" : "")} {np.RelativeDesc}";
                    GUI.Label(new Rect(povBox.x + 5f, py + i * 16f, povBox.width - 10f, 16f), Truncate(ltxt, 40), smallStyle);
                }
            }

            // 3) Bottom: "mini map: <zone>" with cyan A* path & player dots + yellow alert strip
            Rect mapBox = new Rect(r.x, mapY, r.width, mapH);
            FillRect(mapBox, ColBgPane);
            DrawBorder(mapBox, ColBorderSlate, 1f);
            GUI.Label(new Rect(mapBox.x + 5f, mapBox.y + 2f, mapBox.width - 10f, 16f), "mini map: live", smallBoldStyle);

            Rect mapCanvas = new Rect(mapBox.x + 4f, mapBox.y + 20f, mapBox.width - 8f, Mathf.Max(40f, mapBox.height - 24f));
            FillRect(mapCanvas, new Color(0.06f, 0.08f, 0.11f, 1f));

            // Grid crosshairs
            FillRect(new Rect(mapCanvas.center.x, mapCanvas.y, 1f, mapCanvas.height), new Color(0.14f, 0.18f, 0.24f, 1f));
            FillRect(new Rect(mapCanvas.x, mapCanvas.center.y, mapCanvas.width, 1f), new Color(0.14f, 0.18f, 0.24f, 1f));

            Vector3 origin = bridge.AiNavDebug.LeadBotPos;
            const float mapScale = 5.5f; // pixels per meter
            Vector2 ToMap(Vector3 worldPos)
            {
                float mx = mapCanvas.center.x + (worldPos.x - origin.x) * mapScale;
                float my = mapCanvas.center.y - (worldPos.z - origin.z) * mapScale;
                return new Vector2(
                    Mathf.Clamp(mx, mapCanvas.x + 3f, mapCanvas.xMax - 3f),
                    Mathf.Clamp(my, mapCanvas.y + 3f, mapCanvas.yMax - 3f));
            }

            // Cyan A* path polyline
            if (bridge.AiNavDebug.Waypoints.Count > 0)
            {
                Vector2 pPrev = ToMap(origin);
                for (int i = 0; i < bridge.AiNavDebug.Waypoints.Count; i++)
                {
                    Vector2 pCur = ToMap(bridge.AiNavDebug.Waypoints[i]);
                    DrawLine(pPrev, pCur, ColCyanPath, 2f);
                    pPrev = pCur;
                }
            }
            if (bridge.AiNavDebug.HasGoal)
            {
                Vector2 gp = ToMap(bridge.AiNavDebug.GoalPos);
                FillRect(new Rect(gp.x - 3f, gp.y - 3f, 6f, 6f), ColBorderYellow);
            }

            // Player dots
            for (int i = 0; i < near.Count && i < 12; i++)
            {
                var np = near[i];
                Vector2 pp = ToMap(np.Position);
                FillRect(new Rect(pp.x - 3f, pp.y - 3f, 6f, 6f), np.IsLava ? new Color(0.95f, 0.30f, 0.16f, 1f) : new Color(0.32f, 0.72f, 0.98f, 1f));
                GUI.Label(new Rect(pp.x + 5f, pp.y - 8f, 90f, 16f), Truncate(np.Name, 12), smallStyle);
            }

            // Lead bot center dot
            FillRect(new Rect(mapCanvas.center.x - 4f, mapCanvas.center.y - 4f, 8f, 8f), ColTextGreen);

            if (!string.IsNullOrEmpty(bridge.AiNavDebug.MapAlertText))
            {
                Rect alertR = new Rect(mapCanvas.x + 4f, mapCanvas.y + 4f, mapCanvas.width - 8f, 18f);
                FillRect(alertR, new Color(0.08f, 0.08f, 0.04f, 0.92f));
                DrawBorder(alertR, ColBorderYellow, 1f);
                Color pc = GUI.color;
                GUI.color = ColBorderYellow;
                GUI.Label(alertR, Truncate(bridge.AiNavDebug.MapAlertText, 38), smallCenterStyle);
                GUI.color = pc;
            }
        }

        private static void DrawRightColumn(Rect r, BotBridgeClient bridge)
        {
            float gap = 6f;
            float chatH = Mathf.Floor((r.height - gap) * 0.62f);
            Rect chatBox = new Rect(r.x, r.y, r.width, chatH);
            Rect browserBox = new Rect(r.x, chatBox.yMax + gap, r.width, r.height - chatH - gap);

            // --- TOP RIGHT: AI chat log ---
            FillRect(chatBox, ColBgPane);
            DrawBorder(chatBox, ColBorderSlate, 1f);

            GUI.Label(new Rect(chatBox.x + 6f, chatBox.y + 3f, 120f, 18f), "AI chat log", smallBoldStyle);
            int totalLines;
            lock (logLock) totalLines = entries.Count;

            FillRect(new Rect(chatBox.xMax - 122f, chatBox.y + 3f, 70f, 17f), ColTabIdle);
            if (GUI.Button(new Rect(chatBox.xMax - 122f, chatBox.y + 3f, 70f, 17f), showOlder ? "Latest" : $"Older ({totalLines})", btnStyle))
                showOlder = !showOlder;
            FillRect(new Rect(chatBox.xMax - 48f, chatBox.y + 3f, 44f, 17f), ColTabIdle);
            if (GUI.Button(new Rect(chatBox.xMax - 48f, chatBox.y + 3f, 44f, 17f), "Clear", btnStyle))
            {
                lock (logLock) entries.Clear();
            }

            Rect scrollOuter = new Rect(chatBox.x + 4f, chatBox.y + 22f, chatBox.width - 8f, chatBox.height - 76f);
            List<AiLogEntry> snap;
            lock (logLock)
            {
                if (showOlder || entries.Count <= 80) snap = new List<AiLogEntry>(entries);
                else snap = entries.GetRange(entries.Count - 80, 80);
            }

            if (followNewest && snap.Count != lastEntryCountRendered)
            {
                lastEntryCountRendered = snap.Count;
                chatScroll.y = 999999f;
            }

            float lineH = 17f;
            float contentH = Mathf.Max(scrollOuter.height, snap.Count * lineH + 8f);
            chatScroll = GUI.BeginScrollView(scrollOuter, chatScroll, new Rect(0, 0, scrollOuter.width - 18f, contentH));
            float cy = 2f;
            for (int i = 0; i < snap.Count; i++)
            {
                var e = snap[i];
                float rowW = scrollOuter.width - 22f;
                Color prev = GUI.color;
                GUI.color = ColTextGray;
                GUI.Label(new Rect(2f, cy, 78f, lineH), e.TimeStr, smallStyle);

                if (e.Kind == "heard")
                {
                    GUI.color = ColTextGold;
                    float nw = Mathf.Min(110f, e.Speaker.Length * 7f + 8f);
                    GUI.Label(new Rect(82f, cy, nw, lineH), $"{e.Speaker} said:", smallBoldStyle);
                    GUI.color = ColTextWhite;
                    GUI.Label(new Rect(82f + nw, cy, rowW - 82f - nw, lineH), e.Text, smallStyle);
                }
                else if (e.Kind == "reply")
                {
                    GUI.color = ColTextGreen;
                    string msTag = e.LatencyMs > 0 ? $" ({e.LatencyMs}ms)" : "";
                    GUI.Label(new Rect(82f, cy, rowW - 82f, lineH), $"AI{msTag}: {e.Text}", smallStyle);
                }
                else if (e.Kind == "memory")
                {
                    GUI.color = ColTextGold;
                    GUI.Label(new Rect(82f, cy, rowW - 82f, lineH), $"* {e.Text}", smallStyle);
                }
                else
                {
                    GUI.color = ColTextGray;
                    GUI.Label(new Rect(82f, cy, rowW - 82f, lineH), $"({e.Text})", smallItalicStyle);
                }
                GUI.color = prev;
                cy += lineH;
            }
            GUI.EndScrollView();

            // Input bar ("Text AI:" / yellow "TEXTING AI (Enter = send, Esc = stop)")
            float barY = scrollOuter.yMax + 4f;
            Color lblCol = inputFocused ? ColBorderYellow : ColTextGray;
            Color pLbl = GUI.color;
            GUI.color = lblCol;
            GUI.Label(new Rect(chatBox.x + 6f, barY, chatBox.width - 12f, 15f),
                inputFocused ? "TEXTING AI  (Enter = send, Esc = stop)" : "Text AI:", smallBoldStyle);
            GUI.color = pLbl;

            Rect tfRect = new Rect(chatBox.x + 6f, barY + 15f, chatBox.width - 134f, 20f);
            FillRect(tfRect, new Color(0.08f, 0.10f, 0.14f, 1f));
            GUI.SetNextControlName("BananaBotAiInput");
            inputText = GUI.TextField(tfRect, inputText ?? "", 200, inputStyle);
            DrawBorder(tfRect, inputFocused ? ColBorderYellow : ColBorderSlate, inputFocused ? 1.5f : 1f);
            inputFocused = GUI.GetNameOfFocusedControl() == "BananaBotAiInput";

            if (inputFocused && Event.current.type == EventType.KeyDown)
            {
                if (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                {
                    SubmitChatInput(bridge, announceOnly: false);
                    Event.current.Use();
                }
                else if (Event.current.keyCode == KeyCode.Escape)
                {
                    GUI.FocusControl(null);
                    inputFocused = false;
                    Event.current.Use();
                }
            }

            FillRect(new Rect(tfRect.xMax + 4f, barY + 15f, 64f, 20f), ColTabIdle);
            if (GUI.Button(new Rect(tfRect.xMax + 4f, barY + 15f, 64f, 20f), "Announce", btnStyle))
                SubmitChatInput(bridge, announceOnly: true);
            FillRect(new Rect(tfRect.xMax + 72f, barY + 15f, 50f, 20f), ColTabActive);
            if (GUI.Button(new Rect(tfRect.xMax + 72f, barY + 15f, 50f, 20f), "Send", btnStyle))
                SubmitChatInput(bridge, announceOnly: false);

            // Footer: [x] Follow newest  + line count
            float footY = chatBox.yMax - 17f;
            followNewest = GUI.Toggle(new Rect(chatBox.x + 6f, footY, 120f, 16f), followNewest, " Follow newest");
            Color pf = GUI.color;
            GUI.color = ColTextGray;
            GUI.Label(new Rect(chatBox.xMax - 175f, footY, 170f, 16f), $"{totalLines} lines (kept forever)", smallStyle);
            GUI.color = pf;

            // --- BOTTOM RIGHT: 5-tab browser (Logs / Pathing / Players / Memory / Model) ---
            FillRect(browserBox, ColBgPane);
            DrawBorder(browserBox, ColBorderSlate, 1f);
            float tabW = (browserBox.width - 8f) / BrowserTabs.Length;
            for (int t = 0; t < BrowserTabs.Length; t++)
            {
                Rect tr = new Rect(browserBox.x + 4f + t * tabW, browserBox.y + 4f, tabW - 2f, 20f);
                FillRect(tr, activeBrowserTab == t ? ColTabActive : ColTabIdle);
                if (GUI.Button(tr, BrowserTabs[t], tabStyle)) activeBrowserTab = t;
            }

            Rect brInner = new Rect(browserBox.x + 6f, browserBox.y + 28f, browserBox.width - 12f, browserBox.height - 32f);
            browserScroll = GUI.BeginScrollView(brInner, browserScroll, new Rect(0, 0, brInner.width - 18f, Mathf.Max(brInner.height, 210f)));
            DrawBrowserTabContent(activeBrowserTab, brInner.width - 22f, bridge);
            GUI.EndScrollView();
        }

        private static void DrawBrowserTabContent(int tab, float w, BotBridgeClient bridge)
        {
            float y = 2f;
            if (tab == 0) // Logs
            {
                if (boundConfig != null)
                {
                    bool nextOverlay = GUI.Toggle(new Rect(2f, y, w, 18f), boundConfig.AiWorldDebugOverlay, " Show 3D path beam & world state tags");
                    if (nextOverlay != boundConfig.AiWorldDebugOverlay)
                    {
                        boundConfig.AiWorldDebugOverlay = nextOverlay;
                        try { YellowBotPlugin.SaveAllConfigNow(); } catch { }
                    }
                    y += 22f;
                }
                GUI.Label(new Rect(2f, y, w, 18f), $"Log file: ai_chat_log.txt", smallItalicStyle); y += 18f;
                GUI.Label(new Rect(2f, y, w, 18f), $"Latest engine: {Truncate(bridge.LatestLogLine, 60)}", smallStyle); y += 18f;
                GUI.Label(new Rect(2f, y, w, 18f), $"Backend: {bridge.AiActiveBackend} | Model: {(string.IsNullOrEmpty(bridge.AiActiveModel) ? "Auto" : bridge.AiActiveModel)}", smallStyle); y += 18f;
                GUI.Label(new Rect(2f, y, w, 18f), $"Warm: {(bridge.AiModelWarm ? "YES" : "NO")} | Last Latency: {bridge.AiLastLatencyMs}ms", smallStyle);
            }
            else if (tab == 1) // Pathing
            {
                var nav = bridge.AiNavDebug;
                GUI.Label(new Rect(2f, y, w, 18f), $"State: {nav.StateLabel}", smallBoldStyle); y += 18f;
                GUI.Label(new Rect(2f, y, w, 18f), $"Goal Distance: {nav.GoalDistMeters:0.0} m | Waypoints: {nav.PathCount}", smallStyle); y += 18f;
                GUI.Label(new Rect(2f, y, w, 18f), $"A* Plan Time: {nav.LastPlanMs:0.00} ms | Stuck Timer: {nav.StuckTimer:0.00}s", smallStyle); y += 22f;
                FillRect(new Rect(2f, y, 130f, 20f), ColTabIdle);
                if (GUI.Button(new Rect(2f, y, 130f, 20f), "Clear Target / Roam", btnStyle))
                    bridge.SetAiManualWalkTarget(-1, "");
            }
            else if (tab == 2) // Players
            {
                var near = bridge.AiNavDebug.NearbyPlayers;
                if (near.Count == 0)
                {
                    GUI.Label(new Rect(2f, y, w, 18f), "No other players in room.", smallItalicStyle);
                    return;
                }
                for (int i = 0; i < near.Count && i < 12; i++)
                {
                    var np = near[i];
                    GUI.Label(new Rect(2f, y, w - 68f, 18f), Truncate($"{np.Name}{(np.IsLava ? " [LAVA]" : "")} — {np.RelativeDesc}", 42), smallStyle);
                    FillRect(new Rect(w - 64f, y, 60f, 18f), ColTabActive);
                    if (GUI.Button(new Rect(w - 64f, y, 60f, 18f), "Walk To", btnStyle))
                        bridge.SetAiManualWalkTarget(np.ActorNr, np.Name);
                    y += 22f;
                }
            }
            else if (tab == 3) // Memory
            {
                List<AiLogEntry> mem;
                lock (logLock) mem = new List<AiLogEntry>(memoryEntries);
                if (mem.Count == 0)
                {
                    GUI.Label(new Rect(2f, y, w, 18f), "No AI memories saved yet.", smallItalicStyle);
                    return;
                }
                for (int i = mem.Count - 1; i >= Math.Max(0, mem.Count - 15); i--)
                {
                    GUI.Label(new Rect(2f, y, w, 18f), Truncate($"{mem[i].TimeStr}  {mem[i].Text}", 58), smallStyle);
                    y += 18f;
                }
            }
            else if (tab == 4) // Model
            {
                GUI.Label(new Rect(2f, y, w, 18f), $"Active Model: {(string.IsNullOrEmpty(bridge.AiActiveModel) ? "auto-detecting..." : bridge.AiActiveModel)}", smallBoldStyle); y += 18f;
                GUI.Label(new Rect(2f, y, w, 18f), $"Status: {(bridge.AiIsPulling ? bridge.AiPullStatus : (bridge.AiModelWarm ? $"Warm ({bridge.AiLastLatencyMs}ms)" : "Cold (warming on enable)"))}", smallStyle); y += 22f;

                string[] picks = { "Auto Fastest", "qwen2.5:0.5b", "llama3.2:1b", "llama3.2:latest" };
                float bx = 2f;
                for (int i = 0; i < picks.Length; i++)
                {
                    float bw = 90f;
                    string val = i == 0 ? "" : picks[i];
                    bool active = string.Equals(boundConfig?.AiLocalModelName ?? "", val, StringComparison.OrdinalIgnoreCase);
                    FillRect(new Rect(bx, y, bw, 20f), active ? ColTabActive : ColTabIdle);
                    if (GUI.Button(new Rect(bx, y, bw, 20f), picks[i], btnStyle))
                    {
                        if (boundConfig != null) boundConfig.AiLocalModelName = val;
                        bridge.SetAiLocalModel(val);
                        try { YellowBotPlugin.SaveAllConfigNow(); } catch { }
                    }
                    bx += bw + 4f;
                }
                y += 26f;

                FillRect(new Rect(2f, y, 185f, 20f), new Color(0.18f, 0.42f, 0.24f, 1f));
                if (GUI.Button(new Rect(2f, y, 185f, 20f), "Download qwen2.5:0.5b (Fast)", btnStyle))
                    bridge.PullFastAiModel("qwen2.5:0.5b");
                FillRect(new Rect(193f, y, 90f, 20f), ColTabIdle);
                if (GUI.Button(new Rect(193f, y, 90f, 20f), "Warm Model", btnStyle))
                    bridge.WarmupAiModel();
                y += 24f;
                if (bridge.AiInstalledModels != null && bridge.AiInstalledModels.Length > 0)
                    GUI.Label(new Rect(2f, y, w, 34f), "Installed: " + string.Join(", ", bridge.AiInstalledModels), smallItalicStyle);
            }
        }

        private static void SubmitChatInput(BotBridgeClient bridge, bool announceOnly)
        {
            string txt = (inputText ?? "").Trim();
            if (txt.Length == 0) return;
            inputText = "";
            if (announceOnly)
            {
                bridge.SpeakTtsFromMenu(txt);
                AddSystemLog($"Announced via TTS: {txt}");
            }
            else
            {
                RequestEnableAiWithWarning("Ask AI", boundConfig, bridge, boundConsole, () => bridge.AskAiFromMenu(txt));
            }
        }

        private static void DrawWarningModal()
        {
            FillRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.58f));
            float w = Mathf.Min(500f, Screen.width - 40f);
            float h = 250f;
            Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

            FillRect(box, ColWarnBg);
            DrawBorder(box, ColBorderAmber, 2f);
            FillRect(new Rect(box.x, box.y, box.width, 34f), ColTitleBar);
            GUI.Label(new Rect(box.x + 14f, box.y + 4f, box.width - 28f, 26f), "AI MODE WARNING — LOCAL LLM & VOICE", warnTitleStyle);

            string body =
                $"You are about to start <b>{warningActionTitle}</b>.\n\n" +
                "• Runs a <b>small local Ollama model</b> on your PC (uses extra RAM, VRAM & CPU).\n" +
                "• Listens to lobby voice chat and replies out loud using local TTS.\n" +
                "• Bots will autonomously roam and pathfind across the map around real players.\n\n" +
                "Tip: Press <b>F7</b> anytime to toggle the AI Logging GUI. Turn off AI Mode if you notice FPS drops.";
            GUI.Label(new Rect(box.x + 16f, box.y + 46f, box.width - 32f, 146f), body, warnBodyStyle);

            Rect btnCancel = new Rect(box.x + 16f, box.yMax - 44f, 130f, 28f);
            Rect btnEnable = new Rect(box.xMax - 176f, box.yMax - 44f, 160f, 28f);
            FillRect(btnCancel, ColTabIdle);
            if (GUI.Button(btnCancel, "Cancel", tabStyle))
            {
                warningModalOpen = false;
                pendingEnableCallback = null;
            }
            FillRect(btnEnable, new Color(0.76f, 0.45f, 0.08f, 1f));
            if (GUI.Button(btnEnable, "Enable AI Mode", tabStyle))
            {
                sessionWarningAccepted = true;
                if (boundConfig != null) boundConfig.AiWarningAccepted = true;
                warningModalOpen = false;
                var cb = pendingEnableCallback;
                pendingEnableCallback = null;
                cb?.Invoke();
                try { YellowBotPlugin.SaveAllConfigNow(); } catch { }
            }
        }

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }
}
