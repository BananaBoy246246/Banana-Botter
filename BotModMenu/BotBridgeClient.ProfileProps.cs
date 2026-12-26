using System;
using System.Collections.Generic;
using System.Reflection;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace YellowBotMenu
{
    public sealed partial class BotBridgeClient : IDisposable
    {
        public static readonly KeyValuePair<string, string>[] KnownModEntries =
        {
            new KeyValuePair<string, string>("GrateVersion", "Grate"),
            new KeyValuePair<string, string>("BANANAOS", "Banana OS"),
            new KeyValuePair<string, string>("InfoWatch", "Gorilla Info Watch"),
            new KeyValuePair<string, string>("GorillaWatch", "Gorilla Watch"),
            new KeyValuePair<string, string>("BananaPhone", "Banana Phone"),
            new KeyValuePair<string, string>("shirtversion", "Gorilla Shirts"),
            new KeyValuePair<string, string>("pmversion", "Player Models"),
            new KeyValuePair<string, string>("monkephone", "Monke Phone"),
            new KeyValuePair<string, string>("GC", "Gorilla Craft"),
            new KeyValuePair<string, string>("CarName", "Gorilla Vehicles"),
            new KeyValuePair<string, string>("RGBA", "Custom Cosmetics"),
            new KeyValuePair<string, string>("gpronouns", "Gorilla Pronouns"),
            new KeyValuePair<string, string>("gfaces", "Gorilla Faces"),
            new KeyValuePair<string, string>("gtrials", "Gorilla Trials"),
            new KeyValuePair<string, string>("gorillastats", "Gorilla Stats"),
            new KeyValuePair<string, string>("using gorilladrift", "Gorilla Drift"),
            new KeyValuePair<string, string>("monkehavocversion", "Monke Havoc"),
            new KeyValuePair<string, string>("tictactoe", "Tic Tac Toe"),
            new KeyValuePair<string, string>("imposter", "Gorilla Among Us"),
            new KeyValuePair<string, string>("spectapeversion", "Spec Tape"),
            new KeyValuePair<string, string>("cats", "Cats"),
            new KeyValuePair<string, string>("genesis", "Genesis"),
            new KeyValuePair<string, string>("HP_Left", "Holdable Pad"),
            new KeyValuePair<string, string>("void", "Void"),
            new KeyValuePair<string, string>("cronos", "Cronos"),
            new KeyValuePair<string, string>("ORBIT", "Orbit"),
            new KeyValuePair<string, string>("Vivid", "Vivid"),
            new KeyValuePair<string, string>("ccolor", "Index"),
            new KeyValuePair<string, string>("msp", "Monke Smartphone"),
            new KeyValuePair<string, string>("FPS-Nametags for Zlothy", "FPS Tags"),
            new KeyValuePair<string, string>("6p72ly3j85pau2g9mda6ib8px", "CCM V2"),
            new KeyValuePair<string, string>("Violet On Top", "Violet"),
            new KeyValuePair<string, string>("MP25", "Monke Phone 25"),
            new KeyValuePair<string, string>("cheese is gouda", "Whos Icheating"),
            new KeyValuePair<string, string>("made by biotest05 :3", "Dogs"),
            new KeyValuePair<string, string>("media", "Media Control"),
            new KeyValuePair<string, string>("iisStupidMenu", "ii's Stupid Menu"),
            new KeyValuePair<string, string>("hamburbur", "Hamburbur"),
            new KeyValuePair<string, string>("LegsNotArms", "Hamburbur"),
            new KeyValuePair<string, string>("iiReborn", "ii Reborn"),
            new KeyValuePair<string, string>("BarkVersion", "Bark"),
            new KeyValuePair<string, string>("Utilla", "Utilla"),
            new KeyValuePair<string, string>("Seralyth", "Seralyth"),
            new KeyValuePair<string, string>("Colossal", "Colossal"),
            new KeyValuePair<string, string>("YellowBotMenu", "Banana Botter"),
            new KeyValuePair<string, string>("WalkSimulator", "WalkSimulator"),
            new KeyValuePair<string, string>("ZlothY Nametag", "ZlothY Nametag"),
            new KeyValuePair<string, string>("ZlothYNametag", "ZlothY Nametag"),
            new KeyValuePair<string, string>("ZlothY Dances", "ZlothY Dances"),
            new KeyValuePair<string, string>("ZlothYDances", "ZlothY Dances"),
            new KeyValuePair<string, string>("DTASLOI", "DTASLOI"),
            new KeyValuePair<string, string>("DamnThatsAlotOfInfo", "DTASLOI"),
            new KeyValuePair<string, string>("Gemstone", "Gemstone"),
            new KeyValuePair<string, string>("Pixelyth", "Pixelyth"),
            new KeyValuePair<string, string>("PixelythMenu", "Pixelyth"),
            new KeyValuePair<string, string>("PixelCatttConsole", "PixelCattt Console"),
            new KeyValuePair<string, string>("SeralythMenu", "Seralyth"),
            new KeyValuePair<string, string>("CxS", "Console-X-Stone"),
            new KeyValuePair<string, string>("RagdollMod", "RagdollMod"),
            new KeyValuePair<string, string>("Azurite", "Azurite"),
            new KeyValuePair<string, string>("Qubit_legal", "Qubit"),
            new KeyValuePair<string, string>("Cortex", "Cortex"),
            new KeyValuePair<string, string>("Signal", "Signal Menu"),
            new KeyValuePair<string, string>("Nova", "Nova"),
            new KeyValuePair<string, string>("Eclipse", "Eclipse"),
            new KeyValuePair<string, string>("Console-Continued", "Console-Continued"),
            new KeyValuePair<string, string>("Symex", "Symex"),
            new KeyValuePair<string, string>("Untitled", "Untitled"),
            new KeyValuePair<string, string>("Resurgence", "Resurgence"),
            new KeyValuePair<string, string>("Sodium", "Sodium"),
            new KeyValuePair<string, string>("Spectral", "Spectral")
        };

        private static readonly object sKnownModsLock = new object();

        // Seeded from DTASLOI-Free public mod database (https://api.tline.space/data)
        public static readonly Dictionary<string, string> KnownFlaggedModEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ObsidianMC", "Obsidian" },
            { "genesis", "Genesis" },
            { "elux", "Elux" },
            { "VioletFreeUser", "Violet Free" },
            { "VioletPaidUser", "Violet Paid" },
            { "Violet On Top", "Violet" },
            { "Hidden Menu", "Hidden" },
            { "void", "Void" },
            { "void_menu_open", "Void" },
            { "6XpyykmrCthKhFeUfkYGxv7xnXpoe2", "CCM V2" },
            { "6p72ly3j85pau2g9mda6ib8px", "CCM V2" },
            { "cronos", "Cronos" },
            { "ORBIT", "Orbit" },
            { "\u00D8\u01A6\u0181\u0196\u01AC", "Orbit" },
            { "ElixirMenu", "Elixir" },
            { "Elixir", "Elixir" },
            { "EmoteWheel", "Emotes" },
            { "MistUser", "Mist" },
            { "Untitled", "Untitled" },
            { "dark", "ShibaGT Dark" },
            { "oblivionuser", "Oblivion" },
            { "eyerock reborn", "EyeRock" },
            { "asteroidlite", "Asteroid Lite" },
            { "Atlas", "Atlas" },
            { "Euphoric", "Euphoria" },
            { "CurrentEmote", "Vortex Emotes" },
            { "Explicit", "Explicit Menu" },
            { "iisStupidMenu", "ii's Stupid Menu" },
            { "hamburbur", "Hamburbur" },
            { "LegsNotArms", "Hamburbur" },
            { "iiReborn", "ii Reborn" },
            { "Seralyth", "Seralyth" },
            { "Colossal", "Colossal" },
            { "Symex", "Symex" },
            { "Resurgence", "Resurgence" },
            { "Sodium", "Sodium" },
            { "Spectral", "Spectral" },
            { "Pixelyth", "Pixelyth" },
            { "PixelythMenu", "Pixelyth" },
            { "PixelCatttConsole", "PixelCattt Console" },
            { "SeralythMenu", "Seralyth" },
            { "ZlothYNametag", "ZlothY Nametag" },
            { "ZlothYDances", "ZlothY Dances" },
            { "CxS", "Console-X-Stone" },
            { "Azurite", "Azurite" },
            { "Nova", "Nova" },
            { "Eclipse", "Eclipse" },
            { "Signal", "Signal Menu" },
            { "Console-Continued", "Console-Continued" }
        };

        public static readonly Dictionary<string, string> KnownUtilityModEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void MergeLiveKnownMods(IDictionary<string, string> flagged, IDictionary<string, string> utility)
        {
            lock (sKnownModsLock)
            {
                if (flagged != null)
                {
                    foreach (var kv in flagged)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                            KnownFlaggedModEntries[kv.Key.Trim()] = kv.Value.Trim();
                    }
                }
                if (utility != null)
                {
                    foreach (var kv in utility)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                            KnownUtilityModEntries[kv.Key.Trim()] = kv.Value.Trim();
                    }
                }
            }
        }

        public static bool IsIgnoredVanillaPropKey(string ks)
        {
            if (string.IsNullOrEmpty(ks)) return true;
            return string.Equals(ks, "didTutorial", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ks, "platform", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ks, "mothershipId", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ks, "gtfcExpirationTime", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsFlaggedModKeyOrName(string keyOrName)
        {
            if (string.IsNullOrWhiteSpace(keyOrName)) return false;
            string clean = keyOrName.Trim();
            lock (sKnownModsLock)
            {
                if (KnownFlaggedModEntries.ContainsKey(clean)) return true;
                foreach (var val in KnownFlaggedModEntries.Values)
                {
                    if (string.Equals(val, clean, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            string low = clean.ToLowerInvariant();
            return low == "flagged" || low == "stupid" || low == "hamburbur" || low == "reborn"
                || low == "seralyth" || low == "pixelyth" || low == "cxs" || low == "azurite"
                || low == "colossal" || low == "symex" || low == "untitled" || low == "genesis"
                || low == "resurgence" || low == "sodium" || low == "spectral" || low == "nova"
                || low == "signal" || low.Contains("ii's stupid") || low.Contains("ii stupid")
                || low.Contains("ii reborn") || low.Contains("hamburbur") || low.Contains("obsidian")
                || low.Contains("violet") || low.Contains("elixir") || low.Contains("void")
                || low.Contains("cronos") || low.Contains("orbit") || low.Contains("oblivion")
                || low.Contains("explicit") || low.Contains("euphoria") || low.Contains("atlas");
        }

        public static readonly string[] PlatformTagLabels = { "Original", "Quest", "Steam", "Oculus" };
        public static readonly string[] BotPlatformLabels = { "Default", "Quest", "Steam", "Oculus" };
        public static readonly int[] CustomFpsPresets = { 30, 60, 72, 90, 120, 144, 240 };
        public static readonly int[] CustomTargetFpsPresets = { 60, 72, 90, 120, 144 };
        public static readonly int[] CustomPingPresets = { 0, 12, 25, 45, 80, 150, 300, 999 };
        public static readonly int[] RankedEloPresets = { 0, 500, 1000, 1500, 2000, 2500, 3000, 3500, 4000 };

        // Static flags read safely by Harmony prefixes
        internal static bool sCleanVanillaPropsGuard;
        internal static bool sBypassPropsGuard;
        internal static bool sCustomFpsEnabled;
        internal static short sCustomFpsValue = 90;
        internal static bool sCustomTargetFpsEnabled;
        internal static short sCustomTargetFpsValue = 90;
        internal static bool sCustomPingEnabled;
        internal static short sCustomPingValue = 32;
        internal static bool sSpazStatsEnabled;

        private static MethodInfo sSetFpsMethod;
        private static MethodInfo sSetTargetFpsMethod;
        private static MethodInfo sSetPingMethod;
        private static MethodInfo sSetRankedInfoMethod;
        private static int sSpazStep;

        // Public UI-bound state (#1 - #12)
        public bool CleanVanillaPropsGuard;
        public readonly HashSet<string> SelectedModKeys = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> CustomTypedModKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> appliedLocalModKeys = new HashSet<string>(StringComparer.Ordinal);
        public bool AllModsShowcaseOn;
        public bool BotSyncModTags;
        public int BotPlatformIndex;
        public bool LobbyModInspectorOn = true;
        public int LocalPlatformIndex;
        private string savedOriginalPlatform;
        private bool hasSavedOriginalPlatform;

        public bool LocalRankedBadgeOn;
        public int LocalRankedTier = 17;
        public int LocalRankedElo = 4000;
        private float lastLocalRankedSentAt = -10f;

        public bool CustomFpsEnabled;
        public int CustomFpsValue = 90;
        public bool CustomTargetFpsEnabled;
        public int CustomTargetFpsValue = 90;
        public bool CustomPingEnabled;
        public int CustomPingValue = 32;
        public bool SpazStatsEnabled;
        public bool BotCustomStatsSync;

        private int botCustomPropsSeq;
        private bool needsStartupProfilePropsApply;
        private string lastProfileAppliedContext = "";

        private void OnProfilePropsLoadedFromConfig()
        {
            SyncProfileStatFlags();
            needsStartupProfilePropsApply = CleanVanillaPropsGuard || AllModsShowcaseOn
                || SelectedModKeys.Count > 0 || CustomTypedModKeys.Count > 0
                || LocalPlatformIndex > 0 || LocalRankedBadgeOn
                || BotSyncModTags || BotPlatformIndex > 0 || BotCustomStatsSync;
            lastProfileAppliedContext = "";
        }

        private void ApplyLocalPlatformPropOnly()
        {
            try
            {
                var lp = PhotonNetwork.LocalPlayer;
                if (lp == null) return;
                if (!hasSavedOriginalPlatform && lp.CustomProperties != null && lp.CustomProperties.TryGetValue("platform", out object orig))
                {
                    savedOriginalPlatform = orig?.ToString();
                    hasSavedOriginalPlatform = true;
                }
                sBypassPropsGuard = true;
                try
                {
                    if (LocalPlatformIndex == 0)
                        lp.SetCustomProperties(new Hashtable { { "platform", hasSavedOriginalPlatform ? (object)savedOriginalPlatform : null } });
                    else
                        lp.SetCustomProperties(new Hashtable { { "platform", PlatformTagLabels[LocalPlatformIndex] } });
                }
                finally { sBypassPropsGuard = false; }
            }
            catch { }
        }

        private static void InstallProfilePropsPatches(Harmony h)
        {
            if (h == null) return;
            try
            {
                MethodInfo mSetProps = AccessTools.Method(
                    typeof(Player),
                    nameof(Player.SetCustomProperties),
                    new[] { typeof(Hashtable), typeof(Hashtable), typeof(WebFlags) });
                if (mSetProps != null)
                {
                    MethodInfo preProps = typeof(ProfilePropsPatches).GetMethod(
                        nameof(ProfilePropsPatches.SetCustomPropertiesPrefix),
                        BindingFlags.Static | BindingFlags.Public);
                    h.Patch(mSetProps, prefix: new HarmonyMethod(preProps));
                }
            }
            catch { }

            try
            {
                Type tStats = AccessTools.TypeByName("GTPlayerStats");
                if (tStats != null)
                {
                    sSetFpsMethod = AccessTools.Property(tStats, "FPS")?.GetSetMethod(true);
                    sSetTargetFpsMethod = AccessTools.Property(tStats, "TargetFPS")?.GetSetMethod(true);
                    sSetPingMethod = AccessTools.Property(tStats, "Ping")?.GetSetMethod(true);

                    MethodInfo mDelayed = AccessTools.Method(tStats, "DelayedUpdate");
                    if (mDelayed != null)
                    {
                        MethodInfo preStats = typeof(ProfilePropsPatches).GetMethod(
                            nameof(ProfilePropsPatches.StatsDelayedUpdatePrefix),
                            BindingFlags.Static | BindingFlags.Public);
                        h.Patch(mDelayed, prefix: new HarmonyMethod(preStats));
                    }
                }
            }
            catch { }

            try
            {
                sSetRankedInfoMethod = AccessTools.Method(
                    typeof(VRRig),
                    "SetRankedInfo",
                    new[] { typeof(float), typeof(int), typeof(int), typeof(bool) });
            }
            catch { }
        }

        private static class ProfilePropsPatches
        {
            public static bool SetCustomPropertiesPrefix(Player __instance, ref Hashtable propertiesToSet)
            {
                if (!sCleanVanillaPropsGuard || sBypassPropsGuard || __instance == null || !__instance.IsLocal || propertiesToSet == null)
                    return true;

                var clean = new Hashtable();
                foreach (var key in propertiesToSet.Keys)
                {
                    if (key == null) continue;
                    if (key is byte)
                    {
                        clean[key] = propertiesToSet[key];
                        continue;
                    }
                    string ks = key.ToString();
                    if (ks == "didTutorial" || ks == "platform")
                        clean[key] = propertiesToSet[key];
                }
                if (clean.Count == 0) return false;
                propertiesToSet = clean;
                return true;
            }

            public static bool StatsDelayedUpdatePrefix()
            {
                if (!sSpazStatsEnabled && !sCustomFpsEnabled && !sCustomTargetFpsEnabled && !sCustomPingEnabled)
                    return true;

                try
                {
                    if (sSpazStatsEnabled)
                    {
                        sSpazStep++;
                        short p = (short)((sSpazStep * 37) % 1000);
                        short f = (short)(1 + ((sSpazStep * 29) % 240));
                        short tf = (short)CustomTargetFpsPresets[sSpazStep % CustomTargetFpsPresets.Length];
                        sSetPingMethod?.Invoke(null, new object[] { p });
                        sSetFpsMethod?.Invoke(null, new object[] { f });
                        sSetTargetFpsMethod?.Invoke(null, new object[] { tf });
                        return false;
                    }
                    if (sCustomFpsEnabled)
                        sSetFpsMethod?.Invoke(null, new object[] { sCustomFpsValue });
                    if (sCustomTargetFpsEnabled)
                        sSetTargetFpsMethod?.Invoke(null, new object[] { sCustomTargetFpsValue });
                    if (sCustomPingEnabled)
                        sSetPingMethod?.Invoke(null, new object[] { sCustomPingValue });
                }
                catch { }
                return false;
            }
        }

        private void SyncProfileStatFlags()
        {
            sCleanVanillaPropsGuard = CleanVanillaPropsGuard;
            sCustomFpsEnabled = CustomFpsEnabled;
            sCustomFpsValue = (short)Mathf.Clamp(CustomFpsValue, 1, 240);
            sCustomTargetFpsEnabled = CustomTargetFpsEnabled;
            sCustomTargetFpsValue = (short)Mathf.Clamp(CustomTargetFpsValue, 1, 240);
            sCustomPingEnabled = CustomPingEnabled;
            sCustomPingValue = (short)Mathf.Clamp(CustomPingValue, 0, 999);
            sSpazStatsEnabled = SpazStatsEnabled;
        }

        // #1 Clean Vanilla Properties Guard
        public void SetCleanVanillaPropsGuard(bool on)
        {
            CleanVanillaPropsGuard = on;
            sCleanVanillaPropsGuard = on;
            if (on) ClearNonVanillaLocalProps();
            StatusMessage = on ? "Vanilla Props Guard ON (non-vanilla stripped)" : "Vanilla Props Guard OFF";
        }

        public void ClearNonVanillaLocalProps()
        {
            try
            {
                var lp = PhotonNetwork.LocalPlayer;
                if (lp == null || lp.CustomProperties == null) return;
                var rem = new Hashtable();
                foreach (var key in lp.CustomProperties.Keys)
                {
                    if (key == null || key is byte) continue;
                    string ks = key.ToString();
                    if (IsIgnoredVanillaPropKey(ks)) continue;
                    rem[ks] = null;
                }
                appliedLocalModKeys.Clear();
                if (rem.Count > 0)
                {
                    sBypassPropsGuard = true;
                    try { lp.SetCustomProperties(rem); }
                    finally { sBypassPropsGuard = false; }
                }
            }
            catch { }
        }

        // #2, #3, #4 Custom Mod Keys Management
        public string[] GetModPickerDropdownOptions()
        {
            var opts = new string[KnownModEntries.Length];
            for (int i = 0; i < KnownModEntries.Length; i++)
            {
                var kv = KnownModEntries[i];
                bool on = AllModsShowcaseOn || SelectedModKeys.Contains(kv.Key);
                opts[i] = on ? $"[ON] {kv.Value}" : $"[OFF] {kv.Value}";
            }
            return opts;
        }

        public int GetActiveCustomModCount()
        {
            if (AllModsShowcaseOn) return KnownModEntries.Length + CustomTypedModKeys.Count;
            return SelectedModKeys.Count + CustomTypedModKeys.Count;
        }

        public void ToggleModKeyAtIndex(int idx)
        {
            if (idx < 0 || idx >= KnownModEntries.Length) return;
            string key = KnownModEntries[idx].Key;
            string label = KnownModEntries[idx].Value;
            if (SelectedModKeys.Contains(key))
            {
                SelectedModKeys.Remove(key);
                StatusMessage = $"Mod tag removed: {label}";
            }
            else
            {
                SelectedModKeys.Add(key);
                StatusMessage = $"Mod tag enabled: {label}";
            }
            ApplyLocalCustomModProps();
            NotifyBotCustomPropsChanged();
        }

        public void ApplyCustomModKeysCsv(string csv)
        {
            CustomTypedModKeys.Clear();
            if (!string.IsNullOrWhiteSpace(csv))
            {
                string[] parts = csv.Split(',');
                for (int i = 0; i < parts.Length && CustomTypedModKeys.Count < 20; i++)
                {
                    string k = parts[i].Trim();
                    if (k.Length == 0 || k == "didTutorial" || k == "platform") continue;
                    if (k.Length > 48) k = k.Substring(0, 48);
                    CustomTypedModKeys.Add(k);
                }
            }
            ApplyLocalCustomModProps();
            NotifyBotCustomPropsChanged();
            StatusMessage = CustomTypedModKeys.Count > 0
                ? $"Applied {CustomTypedModKeys.Count} custom mod key(s)"
                : "Cleared custom typed mod keys";
        }

        public void ClearAllCustomModKeys()
        {
            SelectedModKeys.Clear();
            CustomTypedModKeys.Clear();
            AllModsShowcaseOn = false;
            ApplyLocalCustomModProps();
            NotifyBotCustomPropsChanged();
            StatusMessage = "Cleared all custom mod tags";
        }

        public void SetAllModsShowcase(bool on)
        {
            AllModsShowcaseOn = on;
            ApplyLocalCustomModProps();
            NotifyBotCustomPropsChanged();
            StatusMessage = on
                ? $"All-Mods Showcase ON ({KnownModEntries.Length} tags)"
                : "All-Mods Showcase OFF";
        }

        private HashSet<string> CollectDesiredLocalModKeys()
        {
            var next = new HashSet<string>(StringComparer.Ordinal);
            if (AllModsShowcaseOn)
            {
                for (int i = 0; i < KnownModEntries.Length; i++)
                    next.Add(KnownModEntries[i].Key);
            }
            else
            {
                foreach (var k in SelectedModKeys) next.Add(k);
            }
            foreach (var k in CustomTypedModKeys) next.Add(k);
            return next;
        }

        private void ApplyLocalCustomModProps()
        {
            try
            {
                var lp = PhotonNetwork.LocalPlayer;
                if (lp == null) return;
                var next = CollectDesiredLocalModKeys();
                var diff = new Hashtable();
                foreach (var oldKey in appliedLocalModKeys)
                {
                    if (!next.Contains(oldKey))
                        diff[oldKey] = null;
                }
                foreach (var nk in next)
                    diff[nk] = true;
                appliedLocalModKeys.Clear();
                foreach (var nk in next) appliedLocalModKeys.Add(nk);
                if (diff.Count > 0)
                {
                    sBypassPropsGuard = true;
                    try { lp.SetCustomProperties(diff); }
                    finally { sBypassPropsGuard = false; }
                }
            }
            catch { }
        }

        // #5 Bot Sync Mod Tags & Platform
        private string[] GetBotSyncedModKeys()
        {
            if (!BotSyncModTags) return Array.Empty<string>();
            var set = CollectDesiredLocalModKeys();
            int n = Math.Min(40, set.Count);
            var arr = new string[n];
            int idx = 0;
            foreach (var k in set)
            {
                if (idx >= n) break;
                arr[idx++] = k;
            }
            return arr;
        }

        private string GetBotSyncedPlatformTag()
        {
            if (BotPlatformIndex <= 0 || BotPlatformIndex >= BotPlatformLabels.Length) return "";
            return BotPlatformLabels[BotPlatformIndex];
        }

        public void SetBotSyncModTags(bool on)
        {
            BotSyncModTags = on;
            NotifyBotCustomPropsChanged();
            StatusMessage = on ? "Bots syncing custom mod tags" : "Bot mod tags cleared";
        }

        public void SetBotPlatformIndex(int idx)
        {
            BotPlatformIndex = Mathf.Clamp(idx, 0, BotPlatformLabels.Length - 1);
            NotifyBotCustomPropsChanged();
            StatusMessage = $"Bot platform tag -> {BotPlatformLabels[BotPlatformIndex]}";
        }

        private void NotifyBotCustomPropsChanged()
        {
            botCustomPropsSeq++;
            PushStateImmediate();
        }

        public static string SanitizeShortModKey(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string clean = raw.Replace("<", "").Replace(">", "").Replace("\n", " ").Replace("\r", "").Trim();
            if (clean.Length > 14) clean = clean.Substring(0, 14);
            return clean;
        }

        // #6 Live Lobby Mod Checker Inspector
        public string FormatLobbyPlayerInspector(int actorNr)
        {
            if (!LobbyModInspectorOn) return $"Actor #{actorNr}";
            try
            {
                var room = PhotonNetwork.CurrentRoom;
                Player p = room != null ? room.GetPlayer(actorNr) : null;
                if (p == null) return $"Actor #{actorNr}";

                string plat = "";
                if (p.CustomProperties != null && p.CustomProperties.TryGetValue("platform", out object pObj) && pObj != null)
                    plat = pObj.ToString();

                var mods = new List<string>(8);
                var seenModNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string uid = p.UserId ?? "";
                if (!string.IsNullOrEmpty(uid) && BananaConsole.MenuUsers.TryGetValue(uid, out var mu) && mu != null && !string.IsNullOrEmpty(mu.MenuName))
                {
                    string ver = (!string.IsNullOrEmpty(mu.Version) && mu.Version != "ConsoleU" && !mu.Version.StartsWith("Ev", StringComparison.OrdinalIgnoreCase)) ? $" v{mu.Version}" : "";
                    string col = IsFlaggedModKeyOrName(mu.MenuName) ? "#FF5555" : "#55FF88";
                    if (seenModNames.Add(mu.MenuName))
                        mods.Add($"<color={col}>{SanitizeShortModKey(mu.MenuName)}{ver}</color>");
                }

                if (p.CustomProperties != null)
                {
                    lock (sKnownModsLock)
                    {
                        foreach (var kv in KnownFlaggedModEntries)
                        {
                            if (p.CustomProperties.ContainsKey(kv.Key) && seenModNames.Add(kv.Value) && mods.Count < 6)
                                mods.Add($"<color=#FF5555>{kv.Value}</color>");
                        }
                        foreach (var kv in KnownUtilityModEntries)
                        {
                            if (p.CustomProperties.ContainsKey(kv.Key) && seenModNames.Add(kv.Value) && mods.Count < 6)
                                mods.Add($"<color=#55FF88>{kv.Value}</color>");
                        }
                    }
                    for (int i = 0; i < KnownModEntries.Length; i++)
                    {
                        if (p.CustomProperties.ContainsKey(KnownModEntries[i].Key))
                        {
                            string lbl = KnownModEntries[i].Value;
                            if (seenModNames.Add(lbl) && mods.Count < 6)
                            {
                                string col = IsFlaggedModKeyOrName(KnownModEntries[i].Key) || IsFlaggedModKeyOrName(lbl) ? "#FF5555" : "#55FF88";
                                mods.Add($"<color={col}>{lbl}</color>");
                            }
                        }
                    }
                    int unknownCount = 0;
                    foreach (var kObj in p.CustomProperties.Keys)
                    {
                        if (kObj == null || kObj is byte) continue;
                        string ks = kObj.ToString();
                        if (IsIgnoredVanillaPropKey(ks)) continue;
                        bool known = false;
                        lock (sKnownModsLock)
                        {
                            if (KnownFlaggedModEntries.ContainsKey(ks) || KnownUtilityModEntries.ContainsKey(ks))
                                known = true;
                        }
                        if (!known)
                        {
                            for (int i = 0; i < KnownModEntries.Length; i++)
                                if (KnownModEntries[i].Key == ks) { known = true; break; }
                        }
                        if (!known)
                        {
                            string clean = SanitizeShortModKey(ks);
                            if (unknownCount < 3 && !string.IsNullOrEmpty(clean) && seenModNames.Add(clean))
                            {
                                mods.Add($"<color=#7CE8FF>{clean}</color>");
                                unknownCount++;
                            }
                        }
                    }
                }

                try
                {
                    VRRig rig = BananaConsole.Instance?.FindRigByActorPublic(actorNr);
                    if (rig != null && DetectOfficialGtBadge(rig, out _, out string badgeLabel, out Color badgeCol))
                    {
                        string hex = ColorUtility.ToHtmlStringRGB(badgeCol);
                        mods.Add($"<color=#{hex}>[{badgeLabel}]</color>");
                    }
                }
                catch { }

                string platLabel = string.IsNullOrEmpty(plat) ? "?" : plat;
                if (mods.Count == 0)
                    return $"#{actorNr} | {platLabel} | Vanilla";
                return $"#{actorNr} | {platLabel} | {string.Join(", ", mods)}";
            }
            catch { return $"Actor #{actorNr}"; }
        }

        // #7 Custom Platform Tag (LocalPlayer)
        public void SetLocalPlatformIndex(int idx)
        {
            LocalPlatformIndex = Mathf.Clamp(idx, 0, PlatformTagLabels.Length - 1);
            try
            {
                var lp = PhotonNetwork.LocalPlayer;
                if (lp != null)
                {
                    if (!hasSavedOriginalPlatform && lp.CustomProperties != null && lp.CustomProperties.TryGetValue("platform", out object orig))
                    {
                        savedOriginalPlatform = orig?.ToString();
                        hasSavedOriginalPlatform = true;
                    }
                    sBypassPropsGuard = true;
                    try
                    {
                        if (LocalPlatformIndex == 0)
                            lp.SetCustomProperties(new Hashtable { { "platform", hasSavedOriginalPlatform ? (object)savedOriginalPlatform : null } });
                        else
                            lp.SetCustomProperties(new Hashtable { { "platform", PlatformTagLabels[LocalPlatformIndex] } });
                    }
                    finally { sBypassPropsGuard = false; }
                }
            }
            catch { }
            StatusMessage = $"My platform tag -> {PlatformTagLabels[LocalPlatformIndex]}";
        }

        // #8 Local Ranked Badge & ELO Picker
        public void SetLocalRankedBadgeOn(bool on)
        {
            LocalRankedBadgeOn = on;
            if (on) PushLocalRankedInfo(force: true);
            StatusMessage = on ? $"Local Ranked Badge ON (Tier {LocalRankedTier}, {LocalRankedElo} ELO)" : "Local Ranked Badge OFF";
        }

        public void SetLocalRankedTier(int tier)
        {
            LocalRankedTier = Mathf.Clamp(tier, 0, 17);
            if (LocalRankedBadgeOn) PushLocalRankedInfo(force: true);
            StatusMessage = $"My Ranked Tier -> {LocalRankedTier}";
        }

        public void SetLocalRankedElo(int elo)
        {
            LocalRankedElo = Mathf.Clamp(elo, 0, 4000);
            if (LocalRankedBadgeOn) PushLocalRankedInfo(force: true);
            StatusMessage = $"My Ranked ELO -> {LocalRankedElo}";
        }

        private void PushLocalRankedInfo(bool force = false)
        {
            float now = Time.realtimeSinceStartup;
            if (!force && now - lastLocalRankedSentAt < 2.5f) return;
            lastLocalRankedSentAt = now;
            try
            {
                if (!PhotonNetwork.InRoom || sSetRankedInfoMethod == null) return;
                var gt = WsFindType("GorillaTagger");
                object inst = gt != null ? WsProp(gt, "Instance")?.GetValue(null, null) : null;
                object rig = inst != null ? WsGetMember(inst, "offlineVRRig") : null;
                if (rig != null)
                    sSetRankedInfoMethod.Invoke(rig, new object[] { (float)LocalRankedElo, LocalRankedTier, LocalRankedTier, true });
            }
            catch { }
        }

        private void TickProfileProps(float now)
        {
            SyncProfileStatFlags();
            bool hasPropSpoofs = CleanVanillaPropsGuard || AllModsShowcaseOn || SelectedModKeys.Count > 0 || CustomTypedModKeys.Count > 0 || LocalPlatformIndex > 0 || LocalRankedBadgeOn;
            bool hasBotSpoofs = BotSyncModTags || BotPlatformIndex > 0 || BotCustomStatsSync;
            if (PhotonNetwork.LocalPlayer != null && (needsStartupProfilePropsApply || hasPropSpoofs))
            {
                string ctx = PhotonNetwork.InRoom ? ("R:" + (PhotonNetwork.CurrentRoom?.Name ?? "")) : "L";
                if (needsStartupProfilePropsApply || !string.Equals(ctx, lastProfileAppliedContext, StringComparison.Ordinal))
                {
                    lastProfileAppliedContext = ctx;
                    bool wasStartup = needsStartupProfilePropsApply;
                    needsStartupProfilePropsApply = false;
                    if (CleanVanillaPropsGuard)
                        ClearNonVanillaLocalProps();
                    if (AllModsShowcaseOn || SelectedModKeys.Count > 0 || CustomTypedModKeys.Count > 0)
                        ApplyLocalCustomModProps();
                    if (LocalPlatformIndex > 0)
                        ApplyLocalPlatformPropOnly();
                    if (LocalRankedBadgeOn && PhotonNetwork.InRoom)
                        PushLocalRankedInfo(force: true);
                    if (wasStartup && hasBotSpoofs)
                        NotifyBotCustomPropsChanged();
                }
            }
            if (LocalRankedBadgeOn && PhotonNetwork.InRoom && now - lastLocalRankedSentAt >= 2.5f)
                PushLocalRankedInfo(force: false);
        }

        private void ResetProfileProps()
        {
            CleanVanillaPropsGuard = false;
            AllModsShowcaseOn = false;
            SelectedModKeys.Clear();
            CustomTypedModKeys.Clear();
            ApplyLocalCustomModProps();
            BotSyncModTags = false;
            BotPlatformIndex = 0;
            LocalPlatformIndex = 0;
            LocalRankedBadgeOn = false;
            CustomFpsEnabled = false;
            CustomTargetFpsEnabled = false;
            CustomPingEnabled = false;
            SpazStatsEnabled = false;
            BotCustomStatsSync = false;
            SyncProfileStatFlags();
            NotifyBotCustomPropsChanged();
        }

        public static string NormalizeMenuKey(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "mod";
            string low = raw.ToLowerInvariant();
            if (low.Contains("hamburbur") || low.Contains("legsnotarms")) return "hamburbur";
            if (low.Contains("stupid")) return "stupid";
            if (low.Contains("reborn")) return "reborn";
            if (low.Contains("yellowbotmenu") || low.Contains("banana bot") || low.Contains("bananabot")) return "yellowbotmenu";
            if (low.Contains("seralyth")) return "seralyth";
            if (low.Contains("pixelyth")) return "pixelyth";
            if (low.Contains("cxs") || low.Contains("console-x-stone")) return "cxs";
            if (low.Contains("azurite")) return "azurite";
            if (low.Contains("dtasloi") || low.Contains("damnthatsalotofinfo")) return "dtasloi";
            if (low.Contains("gemstone")) return "gemstone";
            if (low.Contains("zlothy") || low.Contains("walksimulator")) return "zlothy";
            if (low.Contains("ragdoll")) return "ragdollmod";
            if (low.Contains("qubit") || low.Contains("cortex")) return "qubit";
            if (low.Contains("signal") || low.Contains("console-continued")) return "signal";
            if (low.Contains("nova") || low.Contains("eclipse")) return "nova";
            if (low.Contains("symex")) return "symex";
            if (low.Contains("untitled")) return "untitled";
            if (low.Contains("genesis")) return "genesis";
            if (low.Contains("resurgence")) return "resurgence";
            if (low.Contains("sodium")) return "sodium";
            if (low.Contains("spectral")) return "spectral";
            if (low.Contains("colossal") || low.Contains("ccm")) return "colossal";
            if (low.Contains("grate")) return "grate";
            if (low.Contains("bark")) return "bark";
            if (low.Contains("bananaos") || low.Contains("banana os")) return "bananaos";
            if (low.Contains("shirt")) return "gorillashirts";
            if (low.Contains("utilla")) return "utilla";
            if (low.Contains("infowatch")) return "infowatch";
            if (IsFlaggedModKeyOrName(raw)) return "flagged";
            return "mod";
        }

        public static string FormatMenuBadgeLabel(string modKey, string fallbackName = "")
        {
            switch (modKey)
            {
                case "hamburbur": return "HAMBURBUR";
                case "stupid": return "ii STUPID";
                case "reborn": return "ii REBORN";
                case "yellowbotmenu": return "BANANA";
                case "seralyth": return "SERALYTH";
                case "pixelyth": return "PIXELYTH";
                case "cxs": return "CxS";
                case "azurite": return "AZURITE";
                case "zlothy": return "ZLOTHY";
                case "dtasloi": return "DTASLOI";
                case "gemstone": return "GEMSTONE";
                case "flagged":
                    return !string.IsNullOrWhiteSpace(fallbackName) ? fallbackName.Trim().ToUpperInvariant() : "FLAGGED";
                case "ragdollmod": return "RAGDOLL";
                case "qubit": return "QUBIT";
                case "signal": return "SIGNAL";
                case "nova": return "NOVA";
                case "symex": return "SYMEX";
                case "untitled": return "UNTITLED";
                case "genesis": return "GENESIS";
                case "resurgence": return "RESURGENCE";
                case "sodium": return "SODIUM";
                case "spectral": return "SPECTRAL";
                case "colossal": return "CCM";
                case "grate": return "GRATE";
                case "bark": return "BARK";
                case "bananaos": return "BANANA OS";
                case "gorillashirts": return "SHIRTS";
                case "utilla": return "UTILLA";
                case "infowatch": return "INFO WATCH";
                default:
                    if (!string.IsNullOrWhiteSpace(fallbackName))
                        return fallbackName.Trim().ToUpperInvariant();
                    return "MOD";
            }
        }

        public static bool DetectPlayerPrimaryMod(Player p, string userId, out string modKey, out string modLabel, out Color badgeColor)
        {
            modKey = "";
            modLabel = "";
            badgeColor = MenuConfig.NeonYellow;

            if (!string.IsNullOrEmpty(userId) && BananaConsole.MenuUsers.TryGetValue(userId, out var mu) && mu != null)
            {
                modKey = NormalizeMenuKey(mu.MenuName);
                modLabel = FormatMenuBadgeLabel(modKey, mu.MenuName);
                if (!string.IsNullOrEmpty(mu.Version) && mu.Version.Length <= 10)
                    modLabel = $"{modLabel} v{mu.Version}";
                badgeColor = BananaConsole.GetMenuColor(string.IsNullOrEmpty(mu.MenuName) ? modKey : mu.MenuName);
                return true;
            }

            if (p?.CustomProperties == null || p.CustomProperties.Count == 0)
                return false;

            if (p.CustomProperties.ContainsKey("hamburbur") || p.CustomProperties.ContainsKey("LegsNotArms"))
            {
                modKey = "hamburbur";
                modLabel = "HAMBURBUR";
                badgeColor = BananaConsole.GetMenuColor("hamburbur");
                return true;
            }
            if (p.CustomProperties.ContainsKey("iisStupidMenu"))
            {
                modKey = "stupid";
                modLabel = "ii STUPID";
                badgeColor = BananaConsole.GetMenuColor("stupid");
                return true;
            }
            if (p.CustomProperties.ContainsKey("iiReborn"))
            {
                modKey = "reborn";
                modLabel = "ii REBORN";
                badgeColor = new Color32(216, 69, 255, 255);
                return true;
            }
            if (p.CustomProperties.ContainsKey("YellowBotMenu") || p.CustomProperties.ContainsKey("YellowBotMenu.ShrinkAnywhere"))
            {
                modKey = "yellowbotmenu";
                modLabel = "BANANA";
                badgeColor = MenuConfig.NeonYellow;
                return true;
            }
            if (p.CustomProperties.ContainsKey("GrateVersion"))
            {
                modKey = "grate";
                modLabel = "GRATE";
                badgeColor = BananaConsole.GetMenuColor("grate");
                return true;
            }
            if (p.CustomProperties.ContainsKey("BarkVersion"))
            {
                modKey = "bark";
                modLabel = "BARK";
                badgeColor = new Color32(195, 145, 110, 255);
                return true;
            }
            if (p.CustomProperties.ContainsKey("BANANAOS"))
            {
                modKey = "bananaos";
                modLabel = "BANANA OS";
                badgeColor = new Color32(255, 224, 30, 255);
                return true;
            }
            if (p.CustomProperties.ContainsKey("shirtversion"))
            {
                modKey = "gorillashirts";
                modLabel = "SHIRTS";
                badgeColor = new Color32(45, 212, 191, 255);
                return true;
            }
            if (p.CustomProperties.ContainsKey("Utilla"))
            {
                modKey = "utilla";
                modLabel = "UTILLA";
                badgeColor = new Color32(110, 185, 255, 255);
                return true;
            }
            if (p.CustomProperties.ContainsKey("6p72ly3j85pau2g9mda6ib8px"))
            {
                modKey = "colossal";
                modLabel = "CCM V2";
                badgeColor = BananaConsole.GetMenuColor("colossal");
                return true;
            }
            if (p.CustomProperties.ContainsKey("InfoWatch"))
            {
                modKey = "infowatch";
                modLabel = "INFO WATCH";
                badgeColor = new Color32(110, 200, 255, 255);
                return true;
            }
            if (p.CustomProperties.ContainsKey("DTASLOI") || p.CustomProperties.ContainsKey("DamnThatsAlotOfInfo"))
            {
                modKey = "dtasloi";
                modLabel = "DTASLOI";
                badgeColor = BananaConsole.GetMenuColor("dtasloi");
                return true;
            }
            if (p.CustomProperties.ContainsKey("Gemstone"))
            {
                modKey = "gemstone";
                modLabel = "GEMSTONE";
                badgeColor = BananaConsole.GetMenuColor("gemstone");
                return true;
            }

            lock (sKnownModsLock)
            {
                foreach (var kv in KnownFlaggedModEntries)
                {
                    if (p.CustomProperties.ContainsKey(kv.Key))
                    {
                        modKey = NormalizeMenuKey(kv.Value);
                        if (modKey == "mod") modKey = "flagged";
                        modLabel = FormatMenuBadgeLabel(modKey, kv.Value);
                        badgeColor = modKey == "flagged" ? new Color32(255, 72, 72, 255) : BananaConsole.GetMenuColor(modKey);
                        return true;
                    }
                }
            }

            for (int i = 0; i < KnownModEntries.Length; i++)
            {
                if (p.CustomProperties.ContainsKey(KnownModEntries[i].Key))
                {
                    modKey = NormalizeMenuKey(KnownModEntries[i].Value);
                    modLabel = FormatMenuBadgeLabel(modKey, KnownModEntries[i].Value);
                    badgeColor = modKey == "mod" ? new Color32(139, 66, 255, 255) : BananaConsole.GetMenuColor(modKey);
                    return true;
                }
            }

            foreach (var kObj in p.CustomProperties.Keys)
            {
                if (kObj == null || kObj is byte) continue;
                string ks = kObj.ToString();
                if (IsIgnoredVanillaPropKey(ks)) continue;
                string clean = SanitizeShortModKey(ks);
                if (!string.IsNullOrEmpty(clean))
                {
                    modKey = "mod";
                    modLabel = clean.ToUpperInvariant();
                    badgeColor = new Color32(139, 66, 255, 255);
                    return true;
                }
            }

            return false;
        }

        public static bool DetectOfficialGtBadge(VRRig rig, out string badgeKey, out string badgeLabel, out Color badgeColor)
        {
            badgeKey = "";
            badgeLabel = "";
            badgeColor = Color.white;
            if (rig == null) return false;
            try
            {
                string cosm = WsGetMember(rig, "concatStringOfCosmeticsAllowed") as string;
                if (string.IsNullOrEmpty(cosm)) return false;

                if (cosm.IndexOf("LBAAD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cosm.IndexOf("AdministratorBadge", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    badgeKey = "gt_admin";
                    badgeLabel = "GT ADMIN";
                    badgeColor = new Color32(255, 215, 0, 255);
                    return true;
                }
                if (cosm.IndexOf("LBAAK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cosm.IndexOf("MOD STICK", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    badgeKey = "mod_stick";
                    badgeLabel = "MOD STICK";
                    badgeColor = new Color32(255, 72, 52, 255);
                    return true;
                }
                if (cosm.IndexOf("LMAPY", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cosm.IndexOf("FOREST GUIDE", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    badgeKey = "forest_guide";
                    badgeLabel = "FOREST GUIDE";
                    badgeColor = new Color32(52, 224, 122, 255);
                    return true;
                }
                if (cosm.IndexOf("LBADE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cosm.IndexOf("FingerPainterBadge", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    badgeKey = "finger_painter";
                    badgeLabel = "FINGER PAINTER";
                    badgeColor = new Color32(52, 228, 255, 255);
                    return true;
                }
                if (cosm.IndexOf("LBANI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cosm.IndexOf("AaCreatorBadge", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    badgeKey = "aa_creator";
                    badgeLabel = "AA CREATOR";
                    badgeColor = new Color32(255, 92, 208, 255);
                    return true;
                }
                if (cosm.IndexOf("LBAGS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cosm.IndexOf("IllustratorBadge", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    badgeKey = "illustrator";
                    badgeLabel = "ILLUSTRATOR";
                    badgeColor = new Color32(174, 108, 255, 255);
                    return true;
                }
                if (cosm.IndexOf("LBAAE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cosm.IndexOf("earlyaccess", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    badgeKey = "early_access";
                    badgeLabel = "EARLY ACCESS";
                    badgeColor = new Color32(255, 175, 55, 255);
                    return true;
                }
            }
            catch { }
            return false;
        }
    }
}
