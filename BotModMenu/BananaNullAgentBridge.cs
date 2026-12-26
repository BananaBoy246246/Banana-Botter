using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace YellowBotMenu
{
    public static class BananaNullAgentBridge
    {
        public const string CreditLine = "NullAgent by Toast (github.com/toasta-xx/AI-LIB)";

        public static readonly string[] QuickPrompts =
        {
            "List my menu mods",
            "Turn on WASD Legs WalkSim",
            "Turn off WASD Legs WalkSim",
            "Summon bots",
            "Set bot mode to My Legs",
            "Set bot mode to Orbit",
            "Set bot mode to Bees",
            "Stop all bots",
            "Play a hype song",
            "Pause music",
            "Who made Gorilla Tag?"
        };

        public static readonly string[] WakeWordPresets =
        {
            "Banana",
            "Jarvis",
            "Null",
            "Monke",
            "Assistant"
        };

        private static readonly Regex TagStripRegex = new Regex("<[^>]+>", RegexOptions.Compiled);

        private static MonoBehaviour boundOwner;
        private static FloatingMenuUI boundUi;
        private static BotBridgeClient boundBridge;
        private static BananaConsole boundConsole;
        private static MenuConfig boundConfig;

        public static bool IsAttached { get; private set; }
        public static bool IsReady => NullAgentLib.NullAgent.Running;
        public static bool IsVoiceListening => NullAgentLib.NullAgent.VoiceReady;
        public static string LastReply { get; private set; } = "Idle (Click Enable AI to start " + CreditLine + ")";
        public static string LastError => NullAgentLib.NullAgent.Fault ?? "";
        public static bool VoiceInputEnabled { get; set; } = true;
        public static bool HostControlEnabled { get; set; } = false;
        public static string CustomWakeWord { get; set; } = "Banana";

        public static string StatusSummary
        {
            get
            {
                if (!IsAttached)
                    return "Off (" + CreditLine + ")";
                string fault = LastError;
                if (!string.IsNullOrEmpty(fault))
                    return "Fault: " + fault;
                if (IsReady)
                    return IsVoiceListening
                        ? "Ready | Listening (" + CreditLine + ")"
                        : "Ready | Text Only (" + CreditLine + ")";
                return "Starting / Downloading (~2.1GB 1st run)...";
            }
        }

        public static void Bind(MonoBehaviour owner, FloatingMenuUI ui, BotBridgeClient bridge, BananaConsole console, MenuConfig cfg)
        {
            boundOwner = owner;
            boundUi = ui;
            boundBridge = bridge;
            boundConsole = console;
            boundConfig = cfg;

            if (cfg != null)
            {
                VoiceInputEnabled = cfg.NullAgentVoiceInput;
                HostControlEnabled = cfg.NullAgentHostControl;
                if (!string.IsNullOrWhiteSpace(cfg.NullAgentCustomWakeWord))
                    CustomWakeWord = cfg.NullAgentCustomWakeWord.Trim();
            }

            if (cfg != null && cfg.NullAgentAutoStart)
                SetEnabled(true);
        }

        public static void SetEnabled(bool enable)
        {
            if (enable)
            {
                if (IsAttached) return;
                if (boundOwner == null)
                {
                    LastReply = "Cannot attach NullAgent (owner missing).";
                    return;
                }

                string agentName = string.IsNullOrWhiteSpace(CustomWakeWord) ? "Banana" : CustomWakeWord.Trim();
                NullAgentLib.NullAgent.Configure(c =>
                {
                    c.AgentName = agentName;
                    c.SystemPrompt = "You are " + agentName + ", an in-game Gorilla Tag assistant powered by NullAgent by Toast. Use the available tools to toggle menu mods, control BananaBots, play music, or answer questions, then respond in one or two short sentences. Never claim you ran an action unless a tool succeeded.";
                    c.VoiceInput = VoiceInputEnabled;
                    c.HostControl = HostControlEnabled;
                    c.MenuProvider = () => boundUi != null
                        ? boundUi.BuildNullAgentMenuEntries()
                        : Array.Empty<NullAgentLib.MenuEntry>();
                    c.Notification = OnAgentNotification;
                });

                bool ok = NullAgentLib.NullAgent.Attach(boundOwner);
                if (!ok)
                {
                    LastReply = "Failed to start NullAgent by Toast.";
                    return;
                }

                NullAgentLib.NullAgent.AddWakeWord("Banana");
                NullAgentLib.NullAgent.AddWakeWord("BananaBot");
                if (!string.IsNullOrWhiteSpace(agentName))
                    NullAgentLib.NullAgent.AddWakeWord(agentName);

                RegisterBotTools();
                IsAttached = true;
                LastReply = "Starting " + CreditLine + "...";
                boundConsole?.ShowToast("[AI] Starting " + CreditLine + "...");
                boundBridge?.AddLocalLog("[NullAgent] Attached (" + CreditLine + ")");
            }
            else
            {
                if (!IsAttached) return;
                try { NullAgentLib.NullAgent.Detach(); } catch { }
                IsAttached = false;
                LastReply = "Stopped (" + CreditLine + ")";
                boundBridge?.AddLocalLog("[NullAgent] Stopped.");
            }
        }

        private static void RegisterBotTools()
        {
            NullAgentLib.NullAgent.AddTool(
                "summon_bots",
                "Summon BananaBots into the current Gorilla Tag room.",
                Array.Empty<string>(),
                args =>
                {
                    if (boundBridge == null) return "bridge unavailable";
                    NullAgentLib.NullAgent.Post(() => boundBridge.SummonBots());
                    return "summoning bots";
                });

            NullAgentLib.NullAgent.AddTool(
                "disconnect_bots",
                "Disconnect all BananaBots from the room.",
                Array.Empty<string>(),
                args =>
                {
                    if (boundBridge == null) return "bridge unavailable";
                    NullAgentLib.NullAgent.Post(() => boundBridge.DisconnectBots());
                    return "disconnecting bots";
                });

            NullAgentLib.NullAgent.AddTool(
                "set_bot_mode",
                "Change BananaBots formation or mode by name (my legs, bees, orbit, follow, boombox, ghost, freeze) or numeric ID.",
                new[] { "mode" },
                args =>
                {
                    if (boundBridge == null) return "bridge unavailable";
                    string raw = args.TryGetValue("mode", out string v) ? (v ?? "").Trim() : "";
                    int modeId = ResolveModeId(raw);
                    if (modeId < 0) return "unknown mode " + raw;
                    if (modeId == -2)
                    {
                        NullAgentLib.NullAgent.Post(() => boundBridge.FreezeBots = true);
                        return "bots frozen";
                    }
                    NullAgentLib.NullAgent.Post(() =>
                    {
                        if (boundUi != null) boundUi.SetModeFromAgent(modeId);
                        else { boundBridge.Mode = modeId; boundBridge.PushStateImmediate(); }
                    });
                    return "switched bot mode to " + modeId;
                });

            NullAgentLib.NullAgent.AddTool(
                "bot_tts",
                "Make BananaBots speak text aloud using TTS.",
                new[] { "text" },
                args =>
                {
                    if (boundBridge == null) return "bridge unavailable";
                    string txt = args.TryGetValue("text", out string v) ? (v ?? "").Trim() : "";
                    if (txt.Length == 0) return "text was empty";
                    NullAgentLib.NullAgent.Post(() => boundBridge.SpeakTtsFromMenu(txt));
                    return "speaking " + txt;
                });

            NullAgentLib.NullAgent.AddTool(
                "bot_stop",
                "Panic reset and stop all active BananaBot audio, TTS, and actions.",
                Array.Empty<string>(),
                args =>
                {
                    if (boundBridge == null) return "bridge unavailable";
                    NullAgentLib.NullAgent.Post(() => boundBridge.PanicResetAll());
                    return "all bots reset and stopped";
                });

            NullAgentLib.NullAgent.AddTool(
                "toggle_legs_walksim",
                "Turn WASD Legs WalkSim on, off, or toggle it. Pass state as on, off, or toggle.",
                new[] { "state" },
                args =>
                {
                    string raw = args.TryGetValue("state", out string v) ? (v ?? "").Trim().ToLowerInvariant() : "toggle";
                    bool next = raw == "on" || raw == "enable" || raw == "true"
                        ? true
                        : (raw == "off" || raw == "disable" || raw == "false" ? false : !BananaLegsWalkSim.WalkSimLegsEnabled);
                    NullAgentLib.NullAgent.Post(() => BananaLegsWalkSim.SetWalkSimLegs(next));
                    return next ? "WASD Legs WalkSim turned on" : "WASD Legs WalkSim turned off";
                });

            NullAgentLib.NullAgent.AddTool(
                "play_emote",
                "Play an emote/dance by name (e.g. griddy, floss, orange justice, default, birdbrain) or 'stop' to stop emoting.",
                new[] { "name" },
                args =>
                {
                    if (boundBridge == null) return "bridge unavailable";
                    string raw = args.TryGetValue("name", out string v) ? (v ?? "").Trim() : "";
                    if (string.IsNullOrEmpty(raw)) return "say an emote name";
                    if (raw.Equals("stop", StringComparison.OrdinalIgnoreCase) || raw.Equals("off", StringComparison.OrdinalIgnoreCase))
                    {
                        NullAgentLib.NullAgent.Post(() => boundBridge.StopEmote());
                        return "stopped emote";
                    }
                    string[] names = boundBridge.GetAllEmoteNamesSnapshot(out int[] ids, out _);
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (names[i] != null && names[i].IndexOf(raw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            int chosenId = ids[i];
                            string chosenName = names[i];
                            NullAgentLib.NullAgent.Post(() => boundBridge.PlayEmoteByIndex(chosenId));
                            return "playing emote " + chosenName;
                        }
                    }
                    return "emote not found: " + raw;
                });
        }

        private static int ResolveModeId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return -1;
            if (int.TryParse(raw, out int num) && num >= 0 && num <= 140) return num;
            string low = raw.ToLowerInvariant();
            if (low.Contains("freeze") || low.Contains("stop")) return -2;
            if (low.Contains("my legs") || low == "legs" || low.Contains("player legs")) return 120;
            if (low.Contains("bee")) return 9;
            if (low.Contains("boombox") || low.Contains("dj") || low.Contains("music")) return 94;
            if (low.Contains("ghost")) return 95;
            if (low.Contains("follow") || low.Contains("walk")) return 5;
            if (low.Contains("orbit") || low.Contains("circle") || low.Contains("ring")) return 1;
            if (low.Contains("conga")) return 31;
            if (low.Contains("parkour") || low.Contains("climb")) return 101;
            if (low.Contains("punch")) return 102;
            if (low.Contains("rope")) return 103;
            if (low.Contains("hand") || low.Contains("giant")) return 109;
            return -1;
        }

        private static void OnAgentNotification(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            string clean = TagStripRegex.Replace(line, "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (clean.Length > 220) clean = clean.Substring(0, 220) + "...";
            LastReply = clean;
            try { BananaConsole.Instance?.ShowToast("[AI] " + clean); } catch { }
            try { boundBridge?.AddLocalLog("[NullAgent] " + clean); } catch { }
        }

        public static void Ask(string prompt)
        {
            string clean = (prompt ?? "").Trim();
            if (clean.Length == 0) return;
            if (!IsAttached)
                SetEnabled(true);
            LastReply = "Thinking: " + clean;
            NullAgentLib.NullAgent.Ask(clean);
        }

        public static void SetVoiceInput(bool enable)
        {
            VoiceInputEnabled = enable;
            if (boundConfig != null) boundConfig.NullAgentVoiceInput = enable;
            if (IsAttached)
            {
                SetEnabled(false);
                SetEnabled(true);
                boundConsole?.ShowToast("[AI] Voice mic " + (enable ? "ON (Whisper)" : "OFF (Text Only)") + " - restarted NullAgent.");
            }
        }

        public static void SetHostControl(bool enable)
        {
            HostControlEnabled = enable;
            if (boundConfig != null) boundConfig.NullAgentHostControl = enable;
            NullAgentLib.NullAgent.AllowHostControl(enable);
        }

        public static void SetCustomWakeWord(string word)
        {
            string clean = (word ?? "").Trim();
            if (clean.Length < 2) return;
            CustomWakeWord = clean;
            if (boundConfig != null) boundConfig.NullAgentCustomWakeWord = clean;
            NullAgentLib.NullAgent.AddWakeWord(clean);
            boundConsole?.ShowToast("[AI] Wake word added: " + clean);
        }

        public static void Shutdown()
        {
            SetEnabled(false);
        }
    }
}
