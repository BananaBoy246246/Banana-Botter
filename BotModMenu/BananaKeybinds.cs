using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YellowBotMenu
{
    public enum BindAction
    {
        OpenPcMenu = 0,
        OpenKeybindsPage = 1,
        OpenVrMenuKey = 2,
        EmoteWheelHold = 3,
        EmoteStop = 4,
        EmoteWheelSearch = 5,
        QuickWheelHold = 6,
        WalkSimFirstPerson = 7,
        PuppetSwitchMain = 8,
        WalkSimWave = 9,
        WalkSimPoint = 10,
        WalkSimSalute = 11,
        WalkSimClap = 12,
        WalkSimHandsUp = 13,
        WalkSimSit = 14,
        WalkSimLayDown = 15,
        WalkSimNodYes = 16,
        WalkSimShakeNo = 17,
        WalkSimFlip = 18,
        AdminLaserHold = 19,
        AdminItemUseHold = 20,
        WalkSimSpider = 21,
        WalkSimSpiderPounce = 22,
        WalkSimSnake = 23,
        WalkSimDog = 24,
        WalkSimBird = 25
    }

    public static class BananaKeybinds
    {
        public sealed class BindMeta
        {
            public BindAction Action;
            public string Title;
            public string Description;
            public string Initial;
            public string DefaultBind;
            public bool AllowUnbind;
            public bool AllowSoloModifier;
        }

        private sealed class KeyMapEntry
        {
            public Key InputKey;
            public KeyCode LegacyCode;
            public string Token;
            public string Display;
            public bool IsModifier;
        }

        private sealed class ParsedBind
        {
            public bool IsUnbound;
            public bool NeedLCtrl;
            public bool NeedRCtrl;
            public bool NeedLShift;
            public bool NeedRShift;
            public bool NeedLAlt;
            public bool NeedRAlt;
            public Key PrimaryKey = Key.None;
            public KeyCode PrimaryCode = KeyCode.None;
            public string Raw = "None";
            public string Display = "UNBOUND";
            public bool HasAnyModifier => NeedLCtrl || NeedRCtrl || NeedLShift || NeedRShift || NeedLAlt || NeedRAlt;
            public bool PrimaryIsModifier;
        }

        public static readonly BindMeta[] AllMeta =
        {
            new BindMeta { Action = BindAction.OpenPcMenu,         Title = "Open PC Menu Overlay",              Description = "Toggle PC menu overlay",                  Initial = "M", DefaultBind = "Insert",            AllowUnbind = false, AllowSoloModifier = true },
            new BindMeta { Action = BindAction.OpenKeybindsPage,   Title = "Open Keybinds Page",                Description = "Jump straight to Keybinds editor",        Initial = "K", DefaultBind = "LeftCtrl+K",        AllowUnbind = false, AllowSoloModifier = false },
            new BindMeta { Action = BindAction.OpenVrMenuKey,      Title = "Open VR Floating Menu (PC Key)",    Description = "Toggle VR tablet from keyboard",          Initial = "V", DefaultBind = "F8",                AllowUnbind = true,  AllowSoloModifier = true },
            new BindMeta { Action = BindAction.EmoteWheelHold,     Title = "Emote Wheel (Hold / Release)",      Description = "Hold to open, release to play emote",     Initial = "E", DefaultBind = "B",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.EmoteStop,          Title = "Stop All Emotes",                   Description = "Cancel active emote playback",            Initial = "S", DefaultBind = "N",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.EmoteWheelSearch,   Title = "Emote Wheel Search Focus",          Description = "Focus search box while wheel is open",    Initial = "/", DefaultBind = "Slash",             AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.QuickWheelHold,     Title = "Quick-Wheel Radial Menu (Hold)",    Description = "Hold for PC quick-action radial wheel",   Initial = "Q", DefaultBind = "Tab",               AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimFirstPerson, Title = "WalkSim 1st / 3rd Person",          Description = "Toggle camera perspective in WalkSim",    Initial = "1", DefaultBind = "V",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.PuppetSwitchMain,   Title = "Switch Main / Puppet Account",      Description = "Swap control between main & leg puppet",  Initial = "P", DefaultBind = "RightShift+Period", AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimWave,        Title = "WalkSim Gesture: Wave",             Description = "Toggle wave gesture",                     Initial = "W", DefaultBind = "R",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimPoint,       Title = "WalkSim Gesture: Point",            Description = "Toggle point gesture",                    Initial = "P", DefaultBind = "G",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimSalute,      Title = "WalkSim Gesture: Salute",           Description = "Toggle salute gesture",                   Initial = "S", DefaultBind = "F",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimClap,        Title = "WalkSim Gesture: Clap",             Description = "Toggle clap gesture",                     Initial = "C", DefaultBind = "C",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimHandsUp,     Title = "WalkSim Gesture: Hands Up",         Description = "Toggle hands-up gesture",                 Initial = "H", DefaultBind = "H",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimSit,         Title = "WalkSim Pose: Sit",                 Description = "Toggle sitting pose",                     Initial = "S", DefaultBind = "T",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimLayDown,     Title = "WalkSim Pose: Lay Down",            Description = "Toggle laying-down pose",                 Initial = "L", DefaultBind = "Z",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimNodYes,      Title = "WalkSim Head: Nod Yes",             Description = "Trigger head nod animation",              Initial = "Y", DefaultBind = "Digit1",            AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimShakeNo,     Title = "WalkSim Head: Shake No",            Description = "Trigger head shake animation",            Initial = "N", DefaultBind = "Digit2",            AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimFlip,        Title = "WalkSim Mid-Air 360 Flip",          Description = "Perform 360 flip while airborne",         Initial = "X", DefaultBind = "X",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.AdminLaserHold,     Title = "Admin Hand Laser (Hold)",           Description = "Hold to fire synced admin hand laser",    Initial = "Y", DefaultBind = "Y",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.AdminItemUseHold,   Title = "Admin Holdable / Noli Throw (Hold)",Description = "Hold to fire item or aim/throw Noli Star",Initial = "U", DefaultBind = "U",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimSpider,      Title = "WalkSim / Legs: Spider Mode",       Description = "Toggle spider drop & quadruped scurry",  Initial = "I", DefaultBind = "I",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimSpiderPounce, Title = "Spider Mode: Pounce / Lunge",      Description = "Crouch wind-up & lunge onto walls/ceilings", Initial = "P", DefaultBind = "LeftAlt",       AllowUnbind = true,  AllowSoloModifier = true },
            new BindMeta { Action = BindAction.WalkSimSnake,       Title = "WalkSim / Legs: Snake Mode",        Description = "Toggle prone slithering snake mode",       Initial = "L", DefaultBind = "L",                 AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimDog,         Title = "WalkSim / Legs: Dog (4-Leg) Mode",  Description = "Toggle 4-legged quadruped dog trot & gallop", Initial = "J", DefaultBind = "J",              AllowUnbind = true,  AllowSoloModifier = false },
            new BindMeta { Action = BindAction.WalkSimBird,        Title = "WalkSim / Legs: Bird Mode",         Description = "Toggle flapping bird & glide flight mode", Initial = "O", DefaultBind = "O",                 AllowUnbind = true,  AllowSoloModifier = false }
        };

        private static readonly KeyMapEntry[] KeyMap =
        {
            // Modifiers
            new KeyMapEntry { InputKey = Key.LeftCtrl,     LegacyCode = KeyCode.LeftControl,  Token = "LeftCtrl",     Display = "L-CTRL",   IsModifier = true },
            new KeyMapEntry { InputKey = Key.RightCtrl,    LegacyCode = KeyCode.RightControl, Token = "RightCtrl",    Display = "R-CTRL",   IsModifier = true },
            new KeyMapEntry { InputKey = Key.LeftShift,    LegacyCode = KeyCode.LeftShift,    Token = "LeftShift",    Display = "L-SHIFT",  IsModifier = true },
            new KeyMapEntry { InputKey = Key.RightShift,   LegacyCode = KeyCode.RightShift,   Token = "RightShift",   Display = "R-SHIFT",  IsModifier = true },
            new KeyMapEntry { InputKey = Key.LeftAlt,      LegacyCode = KeyCode.LeftAlt,      Token = "LeftAlt",      Display = "L-ALT",    IsModifier = true },
            new KeyMapEntry { InputKey = Key.RightAlt,     LegacyCode = KeyCode.RightAlt,     Token = "RightAlt",     Display = "R-ALT",    IsModifier = true },

            // Letters
            new KeyMapEntry { InputKey = Key.A, LegacyCode = KeyCode.A, Token = "A", Display = "A" },
            new KeyMapEntry { InputKey = Key.B, LegacyCode = KeyCode.B, Token = "B", Display = "B" },
            new KeyMapEntry { InputKey = Key.C, LegacyCode = KeyCode.C, Token = "C", Display = "C" },
            new KeyMapEntry { InputKey = Key.D, LegacyCode = KeyCode.D, Token = "D", Display = "D" },
            new KeyMapEntry { InputKey = Key.E, LegacyCode = KeyCode.E, Token = "E", Display = "E" },
            new KeyMapEntry { InputKey = Key.F, LegacyCode = KeyCode.F, Token = "F", Display = "F" },
            new KeyMapEntry { InputKey = Key.G, LegacyCode = KeyCode.G, Token = "G", Display = "G" },
            new KeyMapEntry { InputKey = Key.H, LegacyCode = KeyCode.H, Token = "H", Display = "H" },
            new KeyMapEntry { InputKey = Key.I, LegacyCode = KeyCode.I, Token = "I", Display = "I" },
            new KeyMapEntry { InputKey = Key.J, LegacyCode = KeyCode.J, Token = "J", Display = "J" },
            new KeyMapEntry { InputKey = Key.K, LegacyCode = KeyCode.K, Token = "K", Display = "K" },
            new KeyMapEntry { InputKey = Key.L, LegacyCode = KeyCode.L, Token = "L", Display = "L" },
            new KeyMapEntry { InputKey = Key.M, LegacyCode = KeyCode.M, Token = "M", Display = "M" },
            new KeyMapEntry { InputKey = Key.N, LegacyCode = KeyCode.N, Token = "N", Display = "N" },
            new KeyMapEntry { InputKey = Key.O, LegacyCode = KeyCode.O, Token = "O", Display = "O" },
            new KeyMapEntry { InputKey = Key.P, LegacyCode = KeyCode.P, Token = "P", Display = "P" },
            new KeyMapEntry { InputKey = Key.Q, LegacyCode = KeyCode.Q, Token = "Q", Display = "Q" },
            new KeyMapEntry { InputKey = Key.R, LegacyCode = KeyCode.R, Token = "R", Display = "R" },
            new KeyMapEntry { InputKey = Key.S, LegacyCode = KeyCode.S, Token = "S", Display = "S" },
            new KeyMapEntry { InputKey = Key.T, LegacyCode = KeyCode.T, Token = "T", Display = "T" },
            new KeyMapEntry { InputKey = Key.U, LegacyCode = KeyCode.U, Token = "U", Display = "U" },
            new KeyMapEntry { InputKey = Key.V, LegacyCode = KeyCode.V, Token = "V", Display = "V" },
            new KeyMapEntry { InputKey = Key.W, LegacyCode = KeyCode.W, Token = "W", Display = "W" },
            new KeyMapEntry { InputKey = Key.X, LegacyCode = KeyCode.X, Token = "X", Display = "X" },
            new KeyMapEntry { InputKey = Key.Y, LegacyCode = KeyCode.Y, Token = "Y", Display = "Y" },
            new KeyMapEntry { InputKey = Key.Z, LegacyCode = KeyCode.Z, Token = "Z", Display = "Z" },

            // Digits
            new KeyMapEntry { InputKey = Key.Digit0, LegacyCode = KeyCode.Alpha0, Token = "Digit0", Display = "0" },
            new KeyMapEntry { InputKey = Key.Digit1, LegacyCode = KeyCode.Alpha1, Token = "Digit1", Display = "1" },
            new KeyMapEntry { InputKey = Key.Digit2, LegacyCode = KeyCode.Alpha2, Token = "Digit2", Display = "2" },
            new KeyMapEntry { InputKey = Key.Digit3, LegacyCode = KeyCode.Alpha3, Token = "Digit3", Display = "3" },
            new KeyMapEntry { InputKey = Key.Digit4, LegacyCode = KeyCode.Alpha4, Token = "Digit4", Display = "4" },
            new KeyMapEntry { InputKey = Key.Digit5, LegacyCode = KeyCode.Alpha5, Token = "Digit5", Display = "5" },
            new KeyMapEntry { InputKey = Key.Digit6, LegacyCode = KeyCode.Alpha6, Token = "Digit6", Display = "6" },
            new KeyMapEntry { InputKey = Key.Digit7, LegacyCode = KeyCode.Alpha7, Token = "Digit7", Display = "7" },
            new KeyMapEntry { InputKey = Key.Digit8, LegacyCode = KeyCode.Alpha8, Token = "Digit8", Display = "8" },
            new KeyMapEntry { InputKey = Key.Digit9, LegacyCode = KeyCode.Alpha9, Token = "Digit9", Display = "9" },

            // Function keys
            new KeyMapEntry { InputKey = Key.F1,  LegacyCode = KeyCode.F1,  Token = "F1",  Display = "F1" },
            new KeyMapEntry { InputKey = Key.F2,  LegacyCode = KeyCode.F2,  Token = "F2",  Display = "F2" },
            new KeyMapEntry { InputKey = Key.F3,  LegacyCode = KeyCode.F3,  Token = "F3",  Display = "F3" },
            new KeyMapEntry { InputKey = Key.F4,  LegacyCode = KeyCode.F4,  Token = "F4",  Display = "F4" },
            new KeyMapEntry { InputKey = Key.F5,  LegacyCode = KeyCode.F5,  Token = "F5",  Display = "F5" },
            new KeyMapEntry { InputKey = Key.F6,  LegacyCode = KeyCode.F6,  Token = "F6",  Display = "F6" },
            new KeyMapEntry { InputKey = Key.F7,  LegacyCode = KeyCode.F7,  Token = "F7",  Display = "F7" },
            new KeyMapEntry { InputKey = Key.F8,  LegacyCode = KeyCode.F8,  Token = "F8",  Display = "F8" },
            new KeyMapEntry { InputKey = Key.F9,  LegacyCode = KeyCode.F9,  Token = "F9",  Display = "F9" },
            new KeyMapEntry { InputKey = Key.F10, LegacyCode = KeyCode.F10, Token = "F10", Display = "F10" },
            new KeyMapEntry { InputKey = Key.F11, LegacyCode = KeyCode.F11, Token = "F11", Display = "F11" },
            new KeyMapEntry { InputKey = Key.F12, LegacyCode = KeyCode.F12, Token = "F12", Display = "F12" },

            // Navigation & Punctuation
            new KeyMapEntry { InputKey = Key.Insert,       LegacyCode = KeyCode.Insert,       Token = "Insert",       Display = "INSERT" },
            new KeyMapEntry { InputKey = Key.Delete,       LegacyCode = KeyCode.Delete,       Token = "Delete",       Display = "DELETE" },
            new KeyMapEntry { InputKey = Key.NumpadPeriod, LegacyCode = KeyCode.KeypadPeriod, Token = "NumpadPeriod", Display = "NUM DEL" },
            new KeyMapEntry { InputKey = Key.Numpad0,      LegacyCode = KeyCode.Keypad0,      Token = "Numpad0",      Display = "NUM 0" },
            new KeyMapEntry { InputKey = Key.Numpad1,      LegacyCode = KeyCode.Keypad1,      Token = "Numpad1",      Display = "NUM 1" },
            new KeyMapEntry { InputKey = Key.Numpad2,      LegacyCode = KeyCode.Keypad2,      Token = "Numpad2",      Display = "NUM 2" },
            new KeyMapEntry { InputKey = Key.Numpad3,      LegacyCode = KeyCode.Keypad3,      Token = "Numpad3",      Display = "NUM 3" },
            new KeyMapEntry { InputKey = Key.Numpad4,      LegacyCode = KeyCode.Keypad4,      Token = "Numpad4",      Display = "NUM 4" },
            new KeyMapEntry { InputKey = Key.Numpad5,      LegacyCode = KeyCode.Keypad5,      Token = "Numpad5",      Display = "NUM 5" },
            new KeyMapEntry { InputKey = Key.Numpad6,      LegacyCode = KeyCode.Keypad6,      Token = "Numpad6",      Display = "NUM 6" },
            new KeyMapEntry { InputKey = Key.Numpad7,      LegacyCode = KeyCode.Keypad7,      Token = "Numpad7",      Display = "NUM 7" },
            new KeyMapEntry { InputKey = Key.Numpad8,      LegacyCode = KeyCode.Keypad8,      Token = "Numpad8",      Display = "NUM 8" },
            new KeyMapEntry { InputKey = Key.Numpad9,      LegacyCode = KeyCode.Keypad9,      Token = "Numpad9",      Display = "NUM 9" },
            new KeyMapEntry { InputKey = Key.Home,         LegacyCode = KeyCode.Home,         Token = "Home",         Display = "HOME" },
            new KeyMapEntry { InputKey = Key.End,          LegacyCode = KeyCode.End,          Token = "End",          Display = "END" },
            new KeyMapEntry { InputKey = Key.PageUp,       LegacyCode = KeyCode.PageUp,       Token = "PageUp",       Display = "PGUP" },
            new KeyMapEntry { InputKey = Key.PageDown,     LegacyCode = KeyCode.PageDown,     Token = "PageDown",     Display = "PGDN" },
            new KeyMapEntry { InputKey = Key.Tab,          LegacyCode = KeyCode.Tab,          Token = "Tab",          Display = "TAB" },
            new KeyMapEntry { InputKey = Key.Space,        LegacyCode = KeyCode.Space,        Token = "Space",        Display = "SPACE" },
            new KeyMapEntry { InputKey = Key.Enter,        LegacyCode = KeyCode.Return,       Token = "Enter",        Display = "ENTER" },
            new KeyMapEntry { InputKey = Key.Backquote,    LegacyCode = KeyCode.BackQuote,    Token = "Backquote",    Display = "`" },
            new KeyMapEntry { InputKey = Key.Minus,        LegacyCode = KeyCode.Minus,        Token = "Minus",        Display = "-" },
            new KeyMapEntry { InputKey = Key.Equals,       LegacyCode = KeyCode.Equals,       Token = "Equals",       Display = "=" },
            new KeyMapEntry { InputKey = Key.LeftBracket,  LegacyCode = KeyCode.LeftBracket,  Token = "LeftBracket",  Display = "[" },
            new KeyMapEntry { InputKey = Key.RightBracket, LegacyCode = KeyCode.RightBracket, Token = "RightBracket", Display = "]" },
            new KeyMapEntry { InputKey = Key.Backslash,    LegacyCode = KeyCode.Backslash,    Token = "Backslash",    Display = "\\" },
            new KeyMapEntry { InputKey = Key.Semicolon,    LegacyCode = KeyCode.Semicolon,    Token = "Semicolon",    Display = ";" },
            new KeyMapEntry { InputKey = Key.Quote,        LegacyCode = KeyCode.Quote,        Token = "Quote",        Display = "'" },
            new KeyMapEntry { InputKey = Key.Comma,        LegacyCode = KeyCode.Comma,        Token = "Comma",        Display = "," },
            new KeyMapEntry { InputKey = Key.Period,       LegacyCode = KeyCode.Period,       Token = "Period",       Display = "." },
            new KeyMapEntry { InputKey = Key.Slash,        LegacyCode = KeyCode.Slash,        Token = "Slash",        Display = "/" },
            new KeyMapEntry { InputKey = Key.UpArrow,      LegacyCode = KeyCode.UpArrow,      Token = "UpArrow",      Display = "UP" },
            new KeyMapEntry { InputKey = Key.DownArrow,    LegacyCode = KeyCode.DownArrow,    Token = "DownArrow",    Display = "DOWN" },
            new KeyMapEntry { InputKey = Key.LeftArrow,    LegacyCode = KeyCode.LeftArrow,    Token = "LeftArrow",    Display = "LEFT" },
            new KeyMapEntry { InputKey = Key.RightArrow,   LegacyCode = KeyCode.RightArrow,   Token = "RightArrow",   Display = "RIGHT" },
            new KeyMapEntry { InputKey = Key.CapsLock,     LegacyCode = KeyCode.CapsLock,     Token = "CapsLock",     Display = "CAPSLOCK" },
            new KeyMapEntry { InputKey = Key.Pause,        LegacyCode = KeyCode.Pause,        Token = "Pause",        Display = "PAUSE" },
            new KeyMapEntry { InputKey = Key.ScrollLock,   LegacyCode = KeyCode.ScrollLock,   Token = "ScrollLock",   Display = "SCROLL" }
        };

        private static readonly Dictionary<string, KeyMapEntry> tokenLookup = new Dictionary<string, KeyMapEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<Key, KeyMapEntry> keyLookup = new Dictionary<Key, KeyMapEntry>();
        private static readonly ParsedBind[] binds;
        private static readonly BindMeta[] metaByAction;

        private static bool isCapturing;
        private static BindAction capturingAction;
        private static Action<string> captureCallback;
        private static int captureStartFrame = -1;
        private static Key pendingSoloMod = Key.None;
        private static float suppressHotkeysUntil = -10f;
        private static bool legacyInputDisabled;

        public static bool IsCapturing => isCapturing;
        public static BindAction? CapturingAction => isCapturing ? capturingAction : (BindAction?)null;

        static BananaKeybinds()
        {
            for (int i = 0; i < KeyMap.Length; i++)
            {
                var e = KeyMap[i];
                tokenLookup[e.Token] = e;
                keyLookup[e.InputKey] = e;
            }
            binds = new ParsedBind[AllMeta.Length];
            metaByAction = new BindMeta[AllMeta.Length];
            for (int i = 0; i < AllMeta.Length; i++)
            {
                int idx = (int)AllMeta[i].Action;
                metaByAction[idx] = AllMeta[i];
                binds[idx] = Parse(AllMeta[i].DefaultBind);
            }
        }

        public static BindMeta GetMeta(BindAction action)
        {
            int idx = (int)action;
            return (idx >= 0 && idx < metaByAction.Length) ? metaByAction[idx] : AllMeta[0];
        }

        public static string GetRawBind(BindAction action)
        {
            int idx = (int)action;
            return (idx >= 0 && idx < binds.Length && binds[idx] != null) ? binds[idx].Raw : "None";
        }

        public static string GetDisplayLabel(BindAction action)
        {
            int idx = (int)action;
            return (idx >= 0 && idx < binds.Length && binds[idx] != null) ? binds[idx].Display : "UNBOUND";
        }

        public static string FormatDisplay(string rawBind) => Parse(rawBind).Display;

        public static void SetBind(BindAction action, string rawBind)
        {
            int idx = (int)action;
            if (idx < 0 || idx >= binds.Length) return;
            var meta = metaByAction[idx];
            var parsed = Parse(rawBind);
            if (parsed.IsUnbound && meta != null && !meta.AllowUnbind)
                parsed = Parse(meta.DefaultBind);
            binds[idx] = parsed;
        }

        public static void ResetAction(BindAction action, MenuConfig cfg = null)
        {
            var meta = GetMeta(action);
            SetBind(action, meta.DefaultBind);
            if (cfg != null) WriteToConfig(cfg);
        }

        public static void ResetAll(MenuConfig cfg = null)
        {
            for (int i = 0; i < AllMeta.Length; i++)
                binds[(int)AllMeta[i].Action] = Parse(AllMeta[i].DefaultBind);
            if (cfg != null) WriteToConfig(cfg);
        }

        public static void LoadFromConfig(MenuConfig cfg)
        {
            for (int i = 0; i < AllMeta.Length; i++)
                binds[(int)AllMeta[i].Action] = Parse(AllMeta[i].DefaultBind);

            if (cfg?.CustomKeybinds == null) return;
            for (int i = 0; i < cfg.CustomKeybinds.Count; i++)
            {
                string line = cfg.CustomKeybinds[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string actName = line.Substring(0, eq).Trim();
                string rawVal = line.Substring(eq + 1).Trim();
                if (Enum.TryParse(actName, ignoreCase: true, out BindAction act))
                {
                    if (act == BindAction.WalkSimSpider && string.Equals(rawVal, "LeftCtrl+S", StringComparison.OrdinalIgnoreCase))
                        rawVal = "I";
                    SetBind(act, rawVal);
                }
            }
            if (cfg.CustomKeybinds.Count > 0)
                YellowBotPlugin.LogInfo($"Loaded {cfg.CustomKeybinds.Count} custom keybind(s) from config.");
        }

        public static void WriteToConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            if (cfg.CustomKeybinds == null) cfg.CustomKeybinds = new List<string>();
            else cfg.CustomKeybinds.Clear();

            for (int i = 0; i < AllMeta.Length; i++)
            {
                var meta = AllMeta[i];
                var cur = binds[(int)meta.Action];
                if (cur != null && !string.Equals(cur.Raw, meta.DefaultBind, StringComparison.OrdinalIgnoreCase))
                    cfg.CustomKeybinds.Add($"{meta.Action}={cur.Raw}");
            }
        }

        public static string[] GetQuickPresetBinds(BindAction action)
        {
            var meta = GetMeta(action);
            var list = new List<string> { meta.DefaultBind };
            if (meta.AllowUnbind) list.Add("None");
            string[] common =
            {
                "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
                "RightShift", "F6", "F7", "F8", "F9", "F10", "F11",
                "Tab", "Backquote", "LeftCtrl+K", "LeftCtrl+M", "RightShift+Period",
                "B", "N", "V", "R", "T", "G", "F", "C", "H", "I", "X", "Z", "L", "Slash", "Digit1", "Digit2"
            };
            for (int i = 0; i < common.Length; i++)
            {
                if (!list.Exists(s => string.Equals(s, common[i], StringComparison.OrdinalIgnoreCase)))
                    list.Add(common[i]);
            }
            return list.ToArray();
        }

        public static void StartCapture(BindAction action, Action<string> onFinished = null)
        {
            isCapturing = true;
            capturingAction = action;
            captureCallback = onFinished;
            captureStartFrame = Time.frameCount;
            pendingSoloMod = Key.None;
        }

        public static void CancelCapture()
        {
            if (!isCapturing) return;
            isCapturing = false;
            captureCallback = null;
            pendingSoloMod = Key.None;
            suppressHotkeysUntil = Time.realtimeSinceStartup + 0.22f;
        }

        public static void TickCapture()
        {
            if (!isCapturing) return;
            if (Time.frameCount <= captureStartFrame) return;

            var kb = Keyboard.current;
            var meta = GetMeta(capturingAction);

            // Cancel on Escape
            if (IsRawKeyDown(Key.Escape, KeyCode.Escape))
            {
                var cb = captureCallback;
                isCapturing = false;
                captureCallback = null;
                pendingSoloMod = Key.None;
                suppressHotkeysUntil = Time.realtimeSinceStartup + 0.22f;
                cb?.Invoke("Keybind edit cancelled.");
                return;
            }

            // Unbind / reset on Backspace
            if (IsRawKeyDown(Key.Backspace, KeyCode.Backspace))
            {
                var cb = captureCallback;
                var act = capturingAction;
                isCapturing = false;
                captureCallback = null;
                pendingSoloMod = Key.None;
                suppressHotkeysUntil = Time.realtimeSinceStartup + 0.25f;
                if (meta.AllowUnbind)
                {
                    SetBind(act, "None");
                    YellowBotPlugin.LogInfo($"Keybind unbound: {act}");
                    cb?.Invoke($"Unbound {meta.Title}.");
                }
                else
                {
                    SetBind(act, meta.DefaultBind);
                    YellowBotPlugin.LogInfo($"Keybind reset: {act} = {GetRawBind(act)} ({GetDisplayLabel(act)})");
                    cb?.Invoke($"Reset {meta.Title} to {GetDisplayLabel(act)} (cannot unbind).");
                }
                YellowBotPlugin.SaveAllConfigNow();
                return;
            }

            // Track held modifiers
            bool lCtrl = IsRawKeyHeld(Key.LeftCtrl, KeyCode.LeftControl);
            bool rCtrl = IsRawKeyHeld(Key.RightCtrl, KeyCode.RightControl);
            bool lShift = IsRawKeyHeld(Key.LeftShift, KeyCode.LeftShift);
            bool rShift = IsRawKeyHeld(Key.RightShift, KeyCode.RightShift);
            bool lAlt = IsRawKeyHeld(Key.LeftAlt, KeyCode.LeftAlt);
            bool rAlt = IsRawKeyHeld(Key.RightAlt, KeyCode.RightAlt);

            // Check non-modifier keys pressed this frame
            for (int i = 0; i < KeyMap.Length; i++)
            {
                var e = KeyMap[i];
                if (e.IsModifier) continue;
                if (IsRawKeyDown(e.InputKey, e.LegacyCode))
                {
                    var parts = new List<string>(4);
                    if (lCtrl) parts.Add("LeftCtrl");
                    else if (rCtrl) parts.Add("RightCtrl");
                    if (lShift) parts.Add("LeftShift");
                    else if (rShift) parts.Add("RightShift");
                    if (lAlt) parts.Add("LeftAlt");
                    else if (rAlt) parts.Add("RightAlt");
                    parts.Add(e.Token);
                    string combo = string.Join("+", parts);

                    var cb = captureCallback;
                    var act = capturingAction;
                    isCapturing = false;
                    captureCallback = null;
                    pendingSoloMod = Key.None;
                    suppressHotkeysUntil = Time.realtimeSinceStartup + 0.28f;
                    SetBind(act, combo);
                    YellowBotPlugin.LogInfo($"Keybind captured: {act} = {GetRawBind(act)} ({GetDisplayLabel(act)})");
                if (cb != null) cb.Invoke($"Bound {meta.Title} to {GetDisplayLabel(act)}");
                else YellowBotPlugin.SaveAllConfigNow();
                return;
                }
            }

            // Support tapping a solo modifier (e.g. RightShift) for actions that allow it
            if (meta.AllowSoloModifier)
            {
                for (int i = 0; i < KeyMap.Length; i++)
                {
                    var e = KeyMap[i];
                    if (!e.IsModifier) continue;
                    if (IsRawKeyDown(e.InputKey, e.LegacyCode))
                        pendingSoloMod = e.InputKey;
                }
                if (pendingSoloMod != Key.None && keyLookup.TryGetValue(pendingSoloMod, out var modEntry))
                {
                    if (!IsRawKeyHeld(modEntry.InputKey, modEntry.LegacyCode))
                    {
                        var cb = captureCallback;
                        var act = capturingAction;
                        isCapturing = false;
                        captureCallback = null;
                        pendingSoloMod = Key.None;
                        suppressHotkeysUntil = Time.realtimeSinceStartup + 0.28f;
                        SetBind(act, modEntry.Token);
                        YellowBotPlugin.LogInfo($"Keybind captured: {act} = {GetRawBind(act)} ({GetDisplayLabel(act)})");
                        cb?.Invoke($"Bound {meta.Title} to {GetDisplayLabel(act)}");
                        YellowBotPlugin.SaveAllConfigNow();
                        return;
                    }
                }
            }
        }

        public static bool IsDown(BindAction action)
        {
            if (isCapturing || Time.realtimeSinceStartup < suppressHotkeysUntil) return false;
            int idx = (int)action;
            if (idx < 0 || idx >= binds.Length) return false;
            var b = binds[idx];
            if (b == null || b.IsUnbound) return false;
            if (!CheckModifiers(b)) return false;
            return IsRawKeyDown(b.PrimaryKey, b.PrimaryCode);
        }

        public static bool IsHeld(BindAction action)
        {
            if (isCapturing || Time.realtimeSinceStartup < suppressHotkeysUntil) return false;
            int idx = (int)action;
            if (idx < 0 || idx >= binds.Length) return false;
            var b = binds[idx];
            if (b == null || b.IsUnbound) return false;
            if (!CheckModifiers(b)) return false;
            return IsRawKeyHeld(b.PrimaryKey, b.PrimaryCode);
        }

        private static bool CheckModifiers(ParsedBind b)
        {
            bool lCtrl = IsRawKeyHeld(Key.LeftCtrl, KeyCode.LeftControl);
            bool rCtrl = IsRawKeyHeld(Key.RightCtrl, KeyCode.RightControl);
            bool lShift = IsRawKeyHeld(Key.LeftShift, KeyCode.LeftShift);
            bool rShift = IsRawKeyHeld(Key.RightShift, KeyCode.RightShift);
            bool lAlt = IsRawKeyHeld(Key.LeftAlt, KeyCode.LeftAlt);
            bool rAlt = IsRawKeyHeld(Key.RightAlt, KeyCode.RightAlt);

            if (b.HasAnyModifier)
            {
                if (b.NeedLCtrl != lCtrl) return false;
                if (b.NeedRCtrl != rCtrl) return false;
                if (b.NeedLShift != lShift) return false;
                if (b.NeedRShift != rShift) return false;
                if (b.NeedLAlt != lAlt) return false;
                if (b.NeedRAlt != rAlt) return false;
                return true;
            }

            // Single-key binds must NOT fire when Ctrl or Alt is held (so L-Ctrl+K never triggers a bare K bind)
            if (b.PrimaryIsModifier) return true;
            return !lCtrl && !rCtrl && !lAlt && !rAlt;
        }

        private static bool IsRawKeyDown(Key inputKey, KeyCode legacyCode)
        {
            var kb = Keyboard.current;
            if (kb != null && inputKey != Key.None)
            {
                try
                {
                    var ctrl = kb[inputKey];
                    return ctrl != null && ctrl.wasPressedThisFrame;
                }
                catch { return false; }
            }
            if (legacyCode != KeyCode.None && !legacyInputDisabled)
            {
                try { return Input.GetKeyDown(legacyCode); }
                catch (InvalidOperationException) { legacyInputDisabled = true; }
                catch { }
            }
            return false;
        }

        private static bool IsRawKeyHeld(Key inputKey, KeyCode legacyCode)
        {
            var kb = Keyboard.current;
            if (kb != null && inputKey != Key.None)
            {
                try
                {
                    var ctrl = kb[inputKey];
                    return ctrl != null && ctrl.isPressed;
                }
                catch { return false; }
            }
            if (legacyCode != KeyCode.None && !legacyInputDisabled)
            {
                try { return Input.GetKey(legacyCode); }
                catch (InvalidOperationException) { legacyInputDisabled = true; }
                catch { }
            }
            return false;
        }

        private static ParsedBind Parse(string raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s) || string.Equals(s, "None", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "Unbound", StringComparison.OrdinalIgnoreCase))
                return new ParsedBind { IsUnbound = true, Raw = "None", Display = "UNBOUND" };

            var pb = new ParsedBind();
            string[] parts = s.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            KeyMapEntry primary = null;
            var modDisplay = new List<string>(3);
            var modRaw = new List<string>(3);

            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                if (!tokenLookup.TryGetValue(tok, out var entry)) continue;
                bool isLast = (i == parts.Length - 1);
                if (entry.IsModifier && !isLast)
                {
                    if (entry.InputKey == Key.LeftCtrl) pb.NeedLCtrl = true;
                    else if (entry.InputKey == Key.RightCtrl) pb.NeedRCtrl = true;
                    else if (entry.InputKey == Key.LeftShift) pb.NeedLShift = true;
                    else if (entry.InputKey == Key.RightShift) pb.NeedRShift = true;
                    else if (entry.InputKey == Key.LeftAlt) pb.NeedLAlt = true;
                    else if (entry.InputKey == Key.RightAlt) pb.NeedRAlt = true;
                    modRaw.Add(entry.Token);
                    modDisplay.Add(entry.Display);
                }
                else
                {
                    primary = entry;
                }
            }

            if (primary == null)
                return new ParsedBind { IsUnbound = true, Raw = "None", Display = "UNBOUND" };

            pb.PrimaryKey = primary.InputKey;
            pb.PrimaryCode = primary.LegacyCode;
            pb.PrimaryIsModifier = primary.IsModifier;
            modRaw.Add(primary.Token);
            modDisplay.Add(primary.Display);
            pb.Raw = string.Join("+", modRaw);
            pb.Display = string.Join(" + ", modDisplay);
            return pb;
        }
    }
}
