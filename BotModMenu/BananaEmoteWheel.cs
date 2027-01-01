/*
 * FortniteEmoteWheel integration for Banana Botter Menu (PC-only full-screen overlay).
 * Uses the authentic Fortnite Emote Wheel AssetBundle (`fn`), UI icons,
 * Burbank font, sounds (`nav`, `play`), and local KyleRobot rig animation.
 *
 * Original FortniteEmoteWheel Copyright (C) 2026 Software
 * https://tianjo.cc/emote/cosmetic module * Licensed under GNU GPL v3.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Photon.Voice.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

namespace YellowBotMenu
{
    public static class BananaEmoteWheel
    {
        private const int BuiltInPageCount = 8;
        private const int PerPage = 8;
        private const int WheelLayer = 30;
        private const int WheelRtSize = 1024;
        private const float StageY = -9000f;

        private struct FortniteSlotDef
        {
            public bool Valid;
            public int CatalogIndex;
            public string Title;
            public string ClipName;
            public string SoundName;
            public bool Loop;
            public int FingerPreset; // 0=none, 1=takeTheL, 2=index+mid both, 3=mid both
        }

        private struct ExtraEmoteEntry
        {
            public int Index;
            public string Name;
            public string Category;
        }

        private struct WheelEntry
        {
            public int CatalogIndex;
            public string Name;
            public string Category;
            public bool IsBuiltIn;
            public FortniteSlotDef BuiltInDef;
        }

        private enum ResolvedTarget
        {
            LocalSolo,
            MeAndMyLegs,
            MeAndOrbitBots,
            BotsOnly
        }

        private static readonly string[] BuiltInPageTitles =
        {
            "ORIGINAL 1",
            "ORIGINAL 2",
            "NEW",
            "COMMISSIONS 1",
            "COMMISSIONS 2",
            "COMMISSIONS 3",
            "COMMISSIONS 4",
            "COMMISSIONS 5"
        };

        // emote wheel index mapping
        private static readonly FortniteSlotDef[,] BuiltInSlots = BuildBuiltInSlots();

        private static readonly List<ExtraEmoteEntry> extraEntries = new List<ExtraEmoteEntry>(400);
        private static readonly List<WheelEntry> allEntries = new List<WheelEntry>(500);
        private static readonly List<WheelEntry> activeFilteredEntries = new List<WheelEntry>(500);
        private static string searchQuery = "";
        private static bool searchFocused;
        private static bool wheelLockedOpen;
        private static BotBridgeClient activeBridgeRef;
        private static BananaConsole activeConsoleRef;
        private static MenuConfig activeConfigRef;
        private static bool activeMenuOverlayOpenRef;
        private static Texture2D wheelWhiteTex;
        private static GUIStyle wgTitleStyle;
        private static GUIStyle wgInputStyle;
        private static GUIStyle wgRowStyle;
        private static bool pendingCloseFromGui;
        private static WheelEntry pendingExecuteFromGui;
        private static bool hasPendingExecuteFromGui;
        private static bool pendingFilterRefresh;
        private static readonly Dictionary<string, AudioClip> audioPool = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<GameObject> portedCosmetics = new List<GameObject>(16);

        private static AssetBundle fnBundle;
        private static bool fnBundleLoadAttempted;

        // Isolated RenderTexture stage for crisp full-screen PC rendering of the authentic `fn` Wheel prefab
        private static RenderTexture wheelRT;
        private static GameObject wheelCamObj;
        private static Camera wheelCam;
        private static GameObject wheelRoot;
        private static GameObject wheelBase;
        private static GameObject wheelSelector;
        private static GameObject wheelPages;
        private static Transform wheelCanvas;
        private static Text pageNameText;
        private static Text emoteNameText;
        private static Font burbankFont;
        private static GameObject extraPageGroup;
        private static readonly Text[] extraSlotTexts = new Text[PerPage];
        private static readonly Text[] extraSlotSubTexts = new Text[PerPage];

        // Full-screen PC overlay canvas
        private static GameObject overlayCanvasObj;
        private static Text topBannerText;
        private static Text bottomHintText;

        private static GameObject audioMgr;
        private static AudioSource uiAudioSrc;
        private static AudioSource musicAudioSrc;

        private static bool isOpen;
        private static bool canceledUntilRelease;
        private static int currentPage;
        private static int selectedSlot; // 0..7 clockwise from 12 o'clock
        private static int prevSlot = -1;
        private static int lastKnownTotalEmotes = -1;
        private static int lastKnownCatalogVersion = -1;
        private static bool prevNKey;

        private static bool cursorSaved;
        private static CursorLockMode savedLockMode = CursorLockMode.Locked;
        private static bool savedCursorVisible;

        // Local solo KyleRobot playback state
        private static GameObject kyleObj;
        private static Transform kyleSpine2;
        private static Transform kyleLeftHand;
        private static Transform kyleRightHand;
        private static Transform kyleHead;
        private static Transform kyleHips;
        private static Transform kyleLeftFoot;
        private static Transform kyleRightFoot;
        private static Quaternion kyleSpine2RestRot = Quaternion.Euler(0f, 0f, -90f);
        private static float kyleInitialHipsY;
        private static float kyleHumanLegLen = 0.87f;
        private static bool kyleFullBodyAcrobatic;
        private static bool loggedKyleBones;
        private static float soloEmoteUntil = -100f;
        private static Vector3 archivePosition;
        private static bool soloEmoteInWalkSim;
        private static bool soloAppliedTurn;
        private static bool hijackedLocalRecorder;
        private static bool checkedStartupRecorder;
        private static Recorder.InputSourceType savedRecSourceType = Recorder.InputSourceType.Microphone;
        private static bool savedRecTransmit = true;
        private static bool soloPatched;
        private static Harmony soloHarmony;

        public static bool IsOpen => isOpen;
        public static bool IsSearchFocused => isOpen && searchFocused;
        public static bool IsLocalSoloEmoteActive => kyleObj != null && Time.time < soloEmoteUntil;

        private static bool IsCustomListMode => !string.IsNullOrEmpty(searchQuery);
        private static int TotalPages => IsCustomListMode
            ? Mathf.Max(1, (activeFilteredEntries.Count + PerPage - 1) / PerPage)
            : BuiltInPageCount + ((extraEntries.Count + PerPage - 1) / PerPage);

        private static FortniteSlotDef[,] BuildBuiltInSlots()
        {
            var s = new FortniteSlotDef[BuiltInPageCount, PerPage];
            void Set(int p, int slot, int idx, string title, string clip, string sound, bool loop = true, int fingers = 0)
            {
                s[p, slot] = new FortniteSlotDef
                {
                    Valid = true,
                    CatalogIndex = idx,
                    Title = title,
                    ClipName = clip,
                    SoundName = sound,
                    Loop = loop,
                    FingerPreset = fingers
                };
            }

            // Page 0: ORIGINAL 1
            Set(0, 0, 0, "DANCE MOVES", "Dance Moves", "default", false, 0);
            Set(0, 1, 1, "TAKE THE L", "TakeTheL", "takethel", true, 1);
            Set(0, 2, 2, "REANIMATED", "Reanimated", "reanimated", true, 0);
            Set(0, 3, 3, "ELECTRO SHUFFLE", "ElectroShuffle", "electroshuffle", true, 0);
            Set(0, 4, 4, "ORANGE JUSTICE", "OrangeJustice", "oj", true, 0);
            Set(0, 5, 5, "RIDE THE PONY", "RideThePony", "ridethepony", true, 0);
            Set(0, 6, 6, "FRESH", "Emote_Fresh", "fresh", true, 0);
            Set(0, 7, 7, "ELECTRO SWING", "ElectroSwing", "swing", true, 0);

            // Page 1: ORIGINAL 2
            Set(1, 0, 8, "FLOSS", "Emote_FlossDance_CMM", "floss", true, 2);
            Set(1, 1, 9, "DISCO FEVER", "DiscoFever", "discofever", true, 3);
            Set(1, 2, 10, "BOOGIE DOWN", "BoogieDownLoop", "boogiedown", true, 2);
            Set(1, 3, 11, "THE ROBOT", "Emote_RobotDance", "therobot", true, 0);
            Set(1, 4, 12, "BEST MATES", "BestMates", "bestmates", true, 2);

            // Page 2: NEW
            Set(2, 0, 13, "PAWS & CLAWS", "Paws&Claws", "pawsclaws", true, 0);
            Set(2, 1, 14, "GET GRIDDY", "Get Griddy", "Emote_Griddles_Music_Loop_01", true, 0);
            Set(2, 2, 15, "PULL UP", "Pull Up", "Gas_Station_Loop", true, 0);
            Set(2, 3, 16, "POPULAR VIBE", "Popular Vibe", "Emote_SpeedDial_Loop", true, 0);
            Set(2, 4, 17, "LUCID DREAMS", "Lucid DreamsLoop", "Emote_KelpLinen_Music_Loop", true, 0);
            Set(2, 5, 18, "EMPTY OUT YOUR POCKETS", "Empty Out Your PocketsLoop", "eoyp", true, 0);
            Set(2, 6, 19, "WHAT YOU WANT", "WhatYouWant", "whatyouwant", true, 0);
            Set(2, 7, 20, "THE RENEGADE", "The Renegade", "Emote_Just_Home_Music_Loop", true, 0);

            // Page 3: COMMISSIONS 1
            Set(3, 0, 21, "JABBA SWITCHWAY", "Jabba Switchway Loop", "Emote_January_Bop_Loop", true, 0);
            Set(3, 1, 22, "INFINITE DAB", "InfinidabLoop", "infinitedab", true, 0);
            Set(3, 2, 23, "CELEBRATE ME", "Celebrate Me", "IP_Emote_Cottontail_Loop", true, 0);
            Set(3, 3, 24, "BILLY BOUNCE", "BillyBounce", "billybounce", true, 0);
            Set(3, 4, 25, "WINDMILL FLOSS", "WindmillFloss", "whirlfloss", true, 0);
            Set(3, 5, 26, "HYPE", "Hype", "hype", true, 0);
            Set(3, 6, 27, "ENTRANCED", "Entranced", "entranced", true, 0);
            Set(3, 7, 28, "LAUGH IT UP", "LaughItUp", "Emote_Laugh_01", false, 0);

            // Page 4: COMMISSIONS 2
            Set(4, 0, 29, "SNOOP WALK", "SnoopWalk", "snoopwalk", true, 0);
            Set(4, 1, 30, "SCENARIO", "Scenario", "scenario", true, 0);
            Set(4, 2, 31, "NIGHT OUT", "Night Out", "nightout", true, 0);
            Set(4, 3, 32, "POINT AND STRUT", "pointandstrut", "pointandstrut", true, 0);
            Set(4, 4, 33, "MOONGAZER", "moongazer", "moongazer", true, 0);
            Set(4, 5, 34, "ROLLIE", "Rollie", "Emote_Twist_Daytona_Music_Loop_01", true, 0);
            Set(4, 6, 35, "HEEL CLICK BREAKDOWN", "HEEL", "heelclickbreakdown", true, 0);
            Set(4, 7, 36, "SWITCHSTEP", "SwitchStep", "switchstep", true, 0);

            // Page 5: COMMISSIONS 3
            Set(5, 0, 37, "FREESTYLIN'", "Freestylin'", "freestylin", true, 0);
            Set(5, 1, 38, "GO MUFASA", "Go Mufasa", "Emote_Sandwich_Bop_Loop", true, 0);
            Set(5, 2, 39, "JUBI SLIDE", "jubislide", "Emote_GoodbyeUpbeat_Loop", true, 0);
            Set(5, 3, 40, "RUNNING MAN", "RunningMan", "Athena_Emote_Music_RunningMan", true, 0);
            Set(5, 4, 41, "ZANY", "Zany", "zany", true, 0);
            Set(5, 5, 42, "PUMPERNICKEL", "pumpernickel2", "Athena_Emotes_Music_PumpDance", true, 0);
            Set(5, 6, 43, "PONY UP", "RideThePony", "ponyup", true, 0);
            Set(5, 7, 44, "HULA", "HULA", "emote_hula_01", true, 0);

            // Page 6: COMMISSIONS 4
            Set(6, 0, 45, "NEVER GONNA'", "Never Gonna Loop", "Emote_NeverGonna_Loop_01", true, 2);
            Set(6, 1, 46, "SAY SO", "Say So", "Emote_HotPink_Loop_258", true, 0);
            Set(6, 2, 47, "TAKE IT SLOW", "Takeitslow", "takeitslow", true, 0);
            Set(6, 3, 48, "MACARENA", "Macarena", "Emote_Macaroon_Music_Loop_01", true, 0);
            Set(6, 4, 49, "CUPID'S ARROW", "cupid", "cupid", true, 0);
            Set(6, 5, 50, "GANGNAM STYLE", "gangnam", "gangnam", true, 0);
            Set(6, 6, 51, "REAL SLIM SHADY", "realslimshady", "slim", true, 0);
            Set(6, 7, 52, "PARTY HIPS", "partyhips", "partyhips", true, 0);

            // Page 7: COMMISSIONS 5
            Set(7, 0, 53, "OUT WEST", "outwest", "outwest", true, 0);
            Set(7, 1, 54, "MY WORLD", "myworld", "Myworld", true, 0);
            Set(7, 2, 55, "JAKE BUG DANCE", "Jake", "jake", true, 0);
            Set(7, 3, 56, "MIKU MIKU BEAM", "miku", "miku", true, 0);

            return s;
        }

        public static void EnsurePatched()
        {
            if (soloPatched) return;
            soloPatched = true;
            try
            {
                soloHarmony = new Harmony("com.bananabot.yellowbotmenu.fnemotewheel");
                soloHarmony.CreateClassProcessor(typeof(FnSoloRigDisablePatch)).Patch();
                soloHarmony.CreateClassProcessor(typeof(FnSoloRigPostTickPatch)).Patch();
            }
            catch { }
        }

        private static bool wasInRoomForSoloEmote;
        public static void Tick(BotBridgeClient bridge, BananaConsole console, MenuConfig config, bool suppressInput, bool menuPcOverlayOpen)
        {
            bool inRoomNow = Photon.Pun.PhotonNetwork.InRoom;
            if (IsLocalSoloEmoteActive && ((wasInRoomForSoloEmote && !inRoomNow) || (config != null && !config.PcEmoteWheelEnabled)))
            {
                StopLocalSoloEmote();
            }
            wasInRoomForSoloEmote = inRoomNow;

            if (!checkedStartupRecorder && GorillaTagger.Instance != null && GorillaTagger.Instance.myRecorder != null)
            {
                checkedStartupRecorder = true;
                if (!IsLocalSoloEmoteActive && !hijackedLocalRecorder &&
                    GorillaTagger.Instance.myRecorder.SourceType == Recorder.InputSourceType.AudioClip)
                {
                    RestoreLocalRecorder();
                }
            }

            // Emote wheel is PC-only
            if (IsVrModeActive())
            {
                if (isOpen) CloseWheel(menuPcOverlayOpen);
                prevNKey = false;
                return;
            }

            bool enabled = config == null || config.PcEmoteWheelEnabled;
            activeBridgeRef = bridge;
            activeConsoleRef = console;
            activeConfigRef = config;
            activeMenuOverlayOpenRef = menuPcOverlayOpen;

            if (hasPendingExecuteFromGui)
            {
                hasPendingExecuteFromGui = false;
                WheelEntry toRun = pendingExecuteFromGui;
                CloseWheel(menuPcOverlayOpen);
                ExecuteWheelEntry(toRun, bridge, console, config);
                return;
            }
            if (pendingCloseFromGui)
            {
                pendingCloseFromGui = false;
                CloseWheel(menuPcOverlayOpen);
                return;
            }

            // N key stops ALL emotes (never fires while typing inside wheel search)
            bool nHeld = !suppressInput && !searchFocused && IsNHeld();
            bool nRising = nHeld && !prevNKey;
            prevNKey = nHeld;

            if (nRising)
            {
                StopAllEmotes(bridge, console);
                if (isOpen)
                {
                    canceledUntilRelease = true;
                    CloseWheel(menuPcOverlayOpen);
                    return;
                }
            }

            bool bHeld = !suppressInput && IsBHeld();

            if (canceledUntilRelease)
            {
                if (!bHeld) canceledUntilRelease = false;
                if (isOpen) CloseWheel(menuPcOverlayOpen);
                return;
            }

            if (!isOpen)
            {
                if (enabled && bHeld)
                {
                    searchQuery = "";
                    searchFocused = false;
                    wheelLockedOpen = false;
                    OpenWheel(bridge, config, menuPcOverlayOpen);
                }
                else
                {
                    return;
                }
            }

            if (!enabled)
            {
                CloseWheel(menuPcOverlayOpen);
                return;
            }

            if (!searchFocused && suppressInput)
            {
                CloseWheel(menuPcOverlayOpen);
                return;
            }

            if (WasEscPressed())
            {
                if (searchFocused && !string.IsNullOrEmpty(searchQuery))
                {
                    searchQuery = "";
                    searchFocused = false;
                    wheelLockedOpen = false;
                    currentPage = 0;
                    RebuildFilteredEntries(config);
                    ApplyPageVisibility();
                    return;
                }
                canceledUntilRelease = true;
                CloseWheel(menuPcOverlayOpen);
                return;
            }

            if (wheelRoot == null || wheelBase == null || wheelCam == null || overlayCanvasObj == null)
            {
                CloseWheel(menuPcOverlayOpen);
                return;
            }

            // Refresh extra emote list when BotEngine syncs new emotes
            int totalEmotes = bridge != null ? bridge.GetTotalEmoteCount() : 0;
            int catalogVer = bridge != null ? bridge.EmoteCatalogVersion : -1;
            if (totalEmotes != lastKnownTotalEmotes || catalogVer != lastKnownCatalogVersion)
            {
                RebuildExtraEntries(bridge);
                RebuildFilteredEntries(config);
                ApplyPageVisibility();
            }
            if (pendingFilterRefresh)
            {
                pendingFilterRefresh = false;
                currentPage = 0;
                RebuildFilteredEntries(config);
                ApplyPageVisibility();
            }

            // Pressing "/" focuses the top-right search bar immediately
            if (!searchFocused && WasSlashPressed())
            {
                searchFocused = true;
                wheelLockedOpen = true;
            }

            // Read live typing characters when search bar is focused
            if (searchFocused)
            {
                HandleSearchTyping(bridge, console, config, menuPcOverlayOpen);
                if (!isOpen) return;
            }

            // Keep cursor unlocked while wheel is open
            try
            {
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
            catch { }

            Vector2 mouse = GetMouseScreenPos();
            bool overPanel = IsMouseOverTopRightPanel(mouse);

            // Page switching (RMB / scroll down = Next, LMB / scroll up = Prev) - ignore clicks on top-right panel
            bool nextPage = false;
            bool prevPage = false;
            if (!overPanel)
            {
                float scrollY = GetScrollDeltaY();
                if (WasRightClickPressed() || scrollY < -0.1f) nextPage = true;
                else if (WasLeftClickPressed() || scrollY > 0.1f) prevPage = true;
            }

            if (nextPage || prevPage)
            {
                int pages = TotalPages;
                currentPage = nextPage
                    ? (currentPage + 1) % pages
                    : (currentPage - 1 + pages) % pages;
                PlayUiSound("nav", 0.50f, 1.0f);
                ApplyPageVisibility();
            }

            // Radial selector rotation & slice detection from mouse position around screen center
            if (!overPanel)
            {
                Vector2 delta = new Vector2(mouse.x - Screen.width * 0.5f, mouse.y - Screen.height * 0.5f);
                bool hasDir = delta.magnitude >= 18f;
                Vector2 dir = hasDir ? delta.normalized : Vector2.up;

                float angle = hasDir ? (Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg) : 90f;
                int rawSteps = Mathf.RoundToInt((angle - 90f) / 45f);
                int clockwise = ((-rawSteps) % PerPage + PerPage) % PerPage;

                if (wheelSelector != null)
                    wheelSelector.transform.localRotation = Quaternion.Euler(0f, 0f, rawSteps * 45f);

                if (clockwise != prevSlot)
                {
                    if (prevSlot != -1)
                        PlayUiSound("nav", 0.50f, 1.0f);
                    prevSlot = clockwise;
                }
                selectedSlot = clockwise;
            }

            UpdateWheelLabels(bridge, config);

            // Render isolated full-res wheel frame into the full-screen overlay RenderTexture
            try { wheelCam.Render(); } catch { }

            // Release B -> execute selected emote (unless locked open for top-right search)
            if (!bHeld && !wheelLockedOpen)
            {
                int pageAtRelease = currentPage;
                int slotAtRelease = selectedSlot;
                CloseWheel(menuPcOverlayOpen);
                if (TryGetEntryAt(pageAtRelease, slotAtRelease, out WheelEntry chosen))
                    ExecuteWheelEntry(chosen, bridge, console, config);
            }
        }

        private static void StopAllEmotes(BotBridgeClient bridge, BananaConsole console)
        {
            bool hadEmote = IsLocalSoloEmoteActive || BananaLegsWalkSim.IsLocalEmotePlaying || (bridge != null && (bridge.ActiveEmote >= 0 || bridge.EmoteMedleyPlaying));
            StopLocalSoloEmote();
            BananaLegsWalkSim.ClearLocalEmoteFrame();
            if (bridge != null)
            {
                if (bridge.EmoteMedleyPlaying) bridge.StopEmoteMedley();
                bridge.StopEmote();
            }
            if (hadEmote)
                PlayUiSound("nav", 0.45f, 0.78f);
            console?.ShowToast("Stopped all emotes", 1.3f);
        }

        private static void OpenWheel(BotBridgeClient bridge, MenuConfig config, bool menuPcOverlayOpen)
        {
            if (!EnsureWheelInstantiated()) return;

            RebuildExtraEntries(bridge);
            RebuildFilteredEntries(config);
            currentPage = Mathf.Clamp(currentPage, 0, TotalPages - 1);
            prevSlot = -1;
            selectedSlot = 0;

            if (!menuPcOverlayOpen && !cursorSaved)
            {
                try
                {
                    savedLockMode = Cursor.lockState;
                    savedCursorVisible = Cursor.visible;
                    cursorSaved = true;
                }
                catch { }
            }
            try
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            catch { }

            wheelBase.SetActive(true);
            overlayCanvasObj.SetActive(true);
            isOpen = true;
            PlayUiSound("nav", 0.45f, 1.0f);
            ApplyPageVisibility();
            UpdateWheelLabels(bridge, config);
            try { wheelCam?.Render(); } catch { }
        }

        private static void CloseWheel(bool menuPcOverlayOpen)
        {
            isOpen = false;
            prevSlot = -1;
            searchFocused = false;
            wheelLockedOpen = false;
            if (overlayCanvasObj != null) overlayCanvasObj.SetActive(false);
            if (wheelBase != null) wheelBase.SetActive(false);
            RestoreCursorIfSaved(menuPcOverlayOpen);
        }

        private static void RestoreCursorIfSaved(bool menuPcOverlayOpen)
        {
            if (!cursorSaved) return;
            try
            {
                if (!menuPcOverlayOpen)
                {
                    if (!BananaLegsWalkSim.WalkSimLegsEnabled && !BananaLegsWalkSim.IsPuppetWalkSimActive && savedLockMode == CursorLockMode.Locked)
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                    else if (BananaLegsWalkSim.IsPuppetWalkSimActive)
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                    else
                    {
                        Cursor.lockState = savedLockMode;
                        Cursor.visible = savedCursorVisible;
                    }
                }
            }
            catch { }
            cursorSaved = false;
        }

        private static bool EnsureFnBundleLoaded()
        {
            if (fnBundle != null) return true;
            if (fnBundleLoadAttempted) return false;
            fnBundleLoadAttempted = true;

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                Stream stream = asm.GetManifestResourceStream("YellowBotMenu.Resources.fn");
                if (stream != null)
                {
                    using (stream)
                    {
                        fnBundle = AssetBundle.LoadFromStream(stream);
                    }
                }
            }
            catch { }

            if (fnBundle == null)
            {
                try
                {
                    string gameRoot = MenuPaths.GetGameRoot("");
                    string[] candidates =
                    {
                        Path.Combine(gameRoot, "BotEngine", "fn"),
                        Path.Combine(MenuPaths.GetHiddenAssetsFolder("", "events"), "fn"),
                        Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? ".", "fn")
                    };
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        if (File.Exists(candidates[i]))
                        {
                            fnBundle = AssetBundle.LoadFromFile(candidates[i]);
                            if (fnBundle != null) break;
                        }
                    }
                }
                catch { }
            }

            return fnBundle != null;
        }

        private static bool EnsureWheelInstantiated()
        {
            if (wheelRoot != null && wheelBase != null && wheelCam != null && overlayCanvasObj != null) return true;
            if (!EnsureFnBundleLoaded()) return false;

            try
            {
                GameObject prefab = fnBundle.LoadAsset<GameObject>("Wheel");
                if (prefab == null) return false;

                // Isolated 1024x1024 transparent RenderTexture stage
                wheelRT = new RenderTexture(WheelRtSize, WheelRtSize, 24, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Bilinear,
                    antiAliasing = 1,
                    name = "BananaFnWheelRT"
                };
                wheelRT.Create();

                wheelCamObj = new GameObject("BananaFnWheelCam");
                UnityEngine.Object.DontDestroyOnLoad(wheelCamObj);
                wheelCamObj.transform.position = new Vector3(0f, StageY, 0f);
                wheelCamObj.transform.rotation = Quaternion.identity;

                wheelCam = wheelCamObj.AddComponent<Camera>();
                wheelCam.enabled = false;
                wheelCam.targetTexture = wheelRT;
                wheelCam.stereoTargetEye = StereoTargetEyeMask.None;
                wheelCam.orthographic = true;
                wheelCam.orthographicSize = 1.0f;
                wheelCam.nearClipPlane = 0.1f;
                wheelCam.farClipPlane = 10f;
                wheelCam.clearFlags = CameraClearFlags.SolidColor;
                wheelCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                wheelCam.cullingMask = 1 << WheelLayer;

                GameObject lightObj = new GameObject("BananaFnWheelLight");
                lightObj.transform.SetParent(wheelCamObj.transform, false);
                Light lt = lightObj.AddComponent<Light>();
                lt.type = LightType.Directional;
                lt.intensity = 1.15f;
                lt.color = Color.white;
                lt.cullingMask = 1 << WheelLayer;

                wheelRoot = UnityEngine.Object.Instantiate(prefab);
                wheelRoot.name = "BananaFortniteEmoteWheel";
                UnityEngine.Object.DontDestroyOnLoad(wheelRoot);
                wheelRoot.transform.position = new Vector3(0f, StageY, 0f);
                wheelRoot.transform.rotation = Quaternion.identity;
                wheelRoot.transform.localScale = Vector3.one;

                Transform baseT = wheelRoot.transform.Find("Base");
                if (baseT == null) return false;
                wheelBase = baseT.gameObject;
                wheelSelector = baseT.Find("Selected")?.gameObject;
                wheelPages = baseT.Find("Pages")?.gameObject;
                wheelCanvas = baseT.Find("Canvas");

                if (wheelCanvas != null)
                {
                    Canvas wc = wheelCanvas.GetComponent<Canvas>();
                    if (wc != null) wc.worldCamera = wheelCam;

                    Transform pnt = wheelCanvas.Find("PageName");
                    Transform ent = wheelCanvas.Find("EmoteName");
                    if (pnt != null) pageNameText = pnt.GetComponent<Text>();
                    if (ent != null) emoteNameText = ent.GetComponent<Text>();
                    burbankFont = emoteNameText != null ? emoteNameText.font : (pageNameText != null ? pageNameText.font : null);
                    if (burbankFont == null)
                    {
                        try { burbankFont = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
                    }

                    BuildExtraPageGroup();
                }

                // Frame the authentic wheel dead-center so it fills ~92% of the 1024x1024 RenderTexture
                wheelBase.transform.position = new Vector3(0f, StageY, 2.0f);
                wheelBase.transform.rotation = Quaternion.Euler(0f, 0f, 180f);
                wheelBase.transform.localScale = Vector3.one;
                wheelBase.SetActive(true);
                if (wheelPages != null)
                {
                    for (int i = 0; i < wheelPages.transform.childCount; i++)
                    {
                        Transform ch = wheelPages.transform.GetChild(i);
                        ch.gameObject.SetActive(ch.name == "0");
                    }
                }

                Bounds b1 = ComputeRendererBounds(wheelBase);
                float maxDim = Mathf.Max(b1.size.x, b1.size.y);
                float fitScale = maxDim > 0.01f ? (1.84f / maxDim) : 3.0f;
                wheelBase.transform.localScale = Vector3.one * fitScale;
                Bounds b2 = ComputeRendererBounds(wheelBase);
                wheelBase.transform.position += new Vector3(0f - b2.center.x, StageY - b2.center.y, 0f);

                SetLayerRecursive(wheelRoot, WheelLayer);
                wheelBase.SetActive(false);

                // Full-screen PC overlay Canvas (covers entire screen cleanly)
                BuildFullScreenOverlay();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static Bounds ComputeRendererBounds(GameObject root)
        {
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds combined = new Bounds(root.transform.position, Vector3.zero);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }
            return combined;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        private static void BuildFullScreenOverlay()
        {
            if (overlayCanvasObj != null) return;

            overlayCanvasObj = new GameObject("BananaFnWheelOverlay");
            UnityEngine.Object.DontDestroyOnLoad(overlayCanvasObj);

            Canvas cv = overlayCanvasObj.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = 9600;
            cv.pixelPerfect = false;

            CanvasScaler scaler = overlayCanvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Full-screen dark dim backdrop covering 100% of screen
            GameObject dimObj = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            dimObj.transform.SetParent(overlayCanvasObj.transform, false);
            RectTransform dimRt = dimObj.GetComponent<RectTransform>();
            dimRt.anchorMin = Vector2.zero;
            dimRt.anchorMax = Vector2.one;
            dimRt.offsetMin = Vector2.zero;
            dimRt.offsetMax = Vector2.zero;
            Image dimImg = dimObj.GetComponent<Image>();
            dimImg.color = new Color(5f / 255f, 8f / 255f, 16f / 255f, 0.68f);
            dimImg.raycastTarget = false;

            // Massive centered Fortnite Emote Wheel (940x940 on 1080p reference)
            GameObject wheelImgObj = new GameObject("WheelView", typeof(RectTransform), typeof(RawImage));
            wheelImgObj.transform.SetParent(overlayCanvasObj.transform, false);
            RectTransform wRt = wheelImgObj.GetComponent<RectTransform>();
            wRt.anchorMin = new Vector2(0.5f, 0.5f);
            wRt.anchorMax = new Vector2(0.5f, 0.5f);
            wRt.pivot = new Vector2(0.5f, 0.5f);
            wRt.anchoredPosition = Vector2.zero;
            wRt.sizeDelta = new Vector2(940f, 940f);
            RawImage wImg = wheelImgObj.GetComponent<RawImage>();
            wImg.texture = wheelRT;
            wImg.raycastTarget = false;

            // Top status banner (Auto target mode + page counter)
            GameObject topBgObj = new GameObject("TopBanner", typeof(RectTransform), typeof(Image));
            topBgObj.transform.SetParent(overlayCanvasObj.transform, false);
            RectTransform topRt = topBgObj.GetComponent<RectTransform>();
            topRt.anchorMin = new Vector2(0.5f, 0.5f);
            topRt.anchorMax = new Vector2(0.5f, 0.5f);
            topRt.pivot = new Vector2(0.5f, 0.5f);
            topRt.anchoredPosition = new Vector2(0f, 494f);
            topRt.sizeDelta = new Vector2(760f, 44f);
            Image topBg = topBgObj.GetComponent<Image>();
            topBg.color = new Color(8f / 255f, 12f / 255f, 22f / 255f, 0.88f);
            topBg.raycastTarget = false;
            topBannerText = CreateUiText(
                topBgObj.transform,
                "TopBannerText",
                Vector2.zero,
                new Vector2(740f, 40f),
                22,
                new Color(0.98f, 0.84f, 0.28f, 1f),
                "AUTO");

            // Bottom controls hint bar
            GameObject botBgObj = new GameObject("BottomHint", typeof(RectTransform), typeof(Image));
            botBgObj.transform.SetParent(overlayCanvasObj.transform, false);
            RectTransform botRt = botBgObj.GetComponent<RectTransform>();
            botRt.anchorMin = new Vector2(0.5f, 0.5f);
            botRt.anchorMax = new Vector2(0.5f, 0.5f);
            botRt.pivot = new Vector2(0.5f, 0.5f);
            botRt.anchoredPosition = new Vector2(0f, -494f);
            botRt.sizeDelta = new Vector2(1120f, 44f);
            Image botBg = botBgObj.GetComponent<Image>();
            botBg.color = new Color(8f / 255f, 12f / 255f, 22f / 255f, 0.88f);
            botBg.raycastTarget = false;
            bottomHintText = CreateUiText(
                botBgObj.transform,
                "BottomHintText",
                Vector2.zero,
                new Vector2(1090f, 40f),
                17,
                new Color(0.95f, 0.96f, 0.99f, 1f),
                "RELEASE B: PLAY  |  LMB / RMB / SCROLL: PAGE  |  TOP-RIGHT / SLASH: SEARCH  |  ESC: CANCEL  |  N: STOP");

            if (overlayCanvasObj.GetComponent<BananaEmoteWheelGui>() == null)
                overlayCanvasObj.AddComponent<BananaEmoteWheelGui>();

            overlayCanvasObj.SetActive(false);
        }

        private static void BuildExtraPageGroup()
        {
            if (wheelCanvas == null || extraPageGroup != null) return;

            extraPageGroup = new GameObject("ExtraEmotePageGroup", typeof(RectTransform));
            extraPageGroup.transform.SetParent(wheelCanvas, false);
            RectTransform grpRt = extraPageGroup.GetComponent<RectTransform>();
            grpRt.anchorMin = new Vector2(0.5f, 0.5f);
            grpRt.anchorMax = new Vector2(0.5f, 0.5f);
            grpRt.pivot = new Vector2(0.5f, 0.5f);
            grpRt.anchoredPosition = Vector2.zero;
            grpRt.sizeDelta = new Vector2(100f, 100f);

            RectTransform canvasRt = wheelCanvas.GetComponent<RectTransform>();
            float span = canvasRt != null ? Mathf.Min(canvasRt.rect.width, canvasRt.rect.height) : 0f;
            float ringRadius = span > 50f ? span * 0.34f : 155f;
            float slotW = span > 50f ? span * 0.22f : 105f;
            float slotH = span > 50f ? span * 0.11f : 48f;
            int nameSize = emoteNameText != null ? Mathf.Max(8, Mathf.RoundToInt(emoteNameText.fontSize * 0.56f)) : 12;
            int subSize = Mathf.Max(6, Mathf.RoundToInt(nameSize * 0.72f));

            for (int i = 0; i < PerPage; i++)
            {
                float rad = i * 45f * Mathf.Deg2Rad;
                Vector2 pos = new Vector2(Mathf.Sin(rad) * ringRadius, Mathf.Cos(rad) * ringRadius);
                Text tName = CreateUiText(extraPageGroup.transform, $"ExtraName_{i}", pos + new Vector2(0f, subSize * 0.65f), new Vector2(slotW, slotH), nameSize, Color.white, "");
                tName.horizontalOverflow = HorizontalWrapMode.Wrap;
                tName.verticalOverflow = VerticalWrapMode.Truncate;
                Text tSub = CreateUiText(extraPageGroup.transform, $"ExtraSub_{i}", pos + new Vector2(0f, -subSize * 1.15f), new Vector2(slotW, subSize * 1.6f), subSize, new Color(0.95f, 0.80f, 0.28f, 0.92f), "");
                extraSlotTexts[i] = tName;
                extraSlotSubTexts[i] = tSub;
            }

            SetLayerRecursive(extraPageGroup, WheelLayer);
            extraPageGroup.SetActive(false);
        }

        private static Text CreateUiText(Transform parent, string name, Vector2 pos, Vector2 size, int fontSize, Color color, string text)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Text t = go.GetComponent<Text>();
            t.font = burbankFont;
            t.fontSize = fontSize;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.text = text;
            t.raycastTarget = false;

            Shadow sh = go.GetComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.82f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }

        private static void RebuildExtraEntries(BotBridgeClient bridge)
        {
            extraEntries.Clear();
            allEntries.Clear();
            for (int p = 0; p < BuiltInPageCount; p++)
            {
                for (int s = 0; s < PerPage; s++)
                {
                    FortniteSlotDef def = BuiltInSlots[p, s];
                    if (!def.Valid) continue;
                    allEntries.Add(new WheelEntry
                    {
                        CatalogIndex = def.CatalogIndex,
                        Name = def.Title,
                        Category = BuiltInPageTitles[p],
                        IsBuiltIn = true,
                        BuiltInDef = def
                    });
                }
            }
            if (bridge == null)
            {
                lastKnownTotalEmotes = 0;
                lastKnownCatalogVersion = -1;
                return;
            }

            string[] names = bridge.GetAllEmoteNamesSnapshot(out int[] indices, out string[] cats);
            lastKnownTotalEmotes = bridge.GetTotalEmoteCount();
            lastKnownCatalogVersion = bridge.EmoteCatalogVersion;
            if (names == null || indices == null || cats == null) return;

            int n = Mathf.Min(names.Length, Mathf.Min(indices.Length, cats.Length));
            for (int i = 0; i < n; i++)
            {
                if (indices[i] < 57) continue;
                if (string.Equals(cats[i], "COLOSSAL", StringComparison.OrdinalIgnoreCase))
                {
                    string nm = (names[i] ?? "EMOTE").ToUpperInvariant();
                    string ct = (cats[i] ?? "EXTRA").ToUpperInvariant();
                    extraEntries.Add(new ExtraEmoteEntry { Index = indices[i], Name = nm, Category = ct });
                    allEntries.Add(new WheelEntry { CatalogIndex = indices[i], Name = nm, Category = ct, IsBuiltIn = false });
                }
            }
            for (int i = 0; i < n; i++)
            {
                if (indices[i] < 57) continue;
                if (!string.Equals(cats[i], "COLOSSAL", StringComparison.OrdinalIgnoreCase))
                {
                    string nm = (names[i] ?? "EMOTE").ToUpperInvariant();
                    string ct = (cats[i] ?? "EXTRA").ToUpperInvariant();
                    extraEntries.Add(new ExtraEmoteEntry { Index = indices[i], Name = nm, Category = ct });
                    allEntries.Add(new WheelEntry { CatalogIndex = indices[i], Name = nm, Category = ct, IsBuiltIn = false });
                }
            }

            currentPage = Mathf.Clamp(currentPage, 0, TotalPages - 1);
        }

        private static void RebuildFilteredEntries(MenuConfig config)
        {
            _ = config;
            activeFilteredEntries.Clear();
            string q = (searchQuery ?? "").Trim().ToUpperInvariant();
            bool hasQ = q.Length > 0;
            for (int i = 0; i < allEntries.Count; i++)
            {
                WheelEntry e = allEntries[i];
                if (hasQ && !e.Name.Contains(q) && !e.Category.Contains(q))
                    continue;
                activeFilteredEntries.Add(e);
            }
            currentPage = Mathf.Clamp(currentPage, 0, TotalPages - 1);
        }

        private static bool TryGetEntryAt(int page, int slot, out WheelEntry entry)
        {
            entry = default;
            int s = Mathf.Clamp(slot, 0, PerPage - 1);
            if (IsCustomListMode)
            {
                int idx = page * PerPage + s;
                if (idx >= 0 && idx < activeFilteredEntries.Count)
                {
                    entry = activeFilteredEntries[idx];
                    return true;
                }
                return false;
            }
            if (page < BuiltInPageCount)
            {
                FortniteSlotDef def = BuiltInSlots[page, s];
                if (!def.Valid) return false;
                entry = new WheelEntry
                {
                    CatalogIndex = def.CatalogIndex,
                    Name = def.Title,
                    Category = BuiltInPageTitles[page],
                    IsBuiltIn = true,
                    BuiltInDef = def
                };
                return true;
            }
            int extraIdx = (page - BuiltInPageCount) * PerPage + s;
            if (extraIdx >= 0 && extraIdx < extraEntries.Count)
            {
                ExtraEmoteEntry ex = extraEntries[extraIdx];
                entry = new WheelEntry { CatalogIndex = ex.Index, Name = ex.Name, Category = ex.Category, IsBuiltIn = false };
                return true;
            }
            return false;
        }

        private static void HandleSearchTyping(BotBridgeClient bridge, BananaConsole console, MenuConfig config, bool menuPcOverlayOpen)
        {
            string typed = "";
            try { typed = Input.inputString ?? ""; } catch { }
            if (typed.Length == 0) return;

            bool changed = false;
            for (int i = 0; i < typed.Length; i++)
            {
                char ch = typed[i];
                if (ch == '\b')
                {
                    if (searchQuery.Length > 0)
                    {
                        searchQuery = searchQuery.Substring(0, searchQuery.Length - 1);
                        changed = true;
                    }
                }
                else if (ch == '\n' || ch == '\r')
                {
                    if (activeFilteredEntries.Count > 0)
                    {
                        WheelEntry top = activeFilteredEntries[0];
                        CloseWheel(menuPcOverlayOpen);
                        ExecuteWheelEntry(top, bridge, console, config);
                        return;
                    }
                    searchFocused = false;
                    return;
                }
                else if (ch >= 32 && ch < 127 && searchQuery.Length < 36)
                {
                    searchQuery += ch;
                    changed = true;
                }
            }
            if (changed)
            {
                currentPage = 0;
                RebuildFilteredEntries(config);
                ApplyPageVisibility();
            }
        }

        private static void ApplyPageVisibility()
        {
            if (wheelPages == null) return;

            bool customMode = IsCustomListMode;
            bool isBuiltIn = !customMode && currentPage < BuiltInPageCount;
            for (int i = 0; i < wheelPages.transform.childCount; i++)
            {
                Transform child = wheelPages.transform.GetChild(i);
                bool show = false;
                if (isBuiltIn && int.TryParse(child.name, out int pIdx))
                    show = pIdx == currentPage;
                child.gameObject.SetActive(show);
            }

            if (extraPageGroup != null)
            {
                extraPageGroup.SetActive(!isBuiltIn);
                if (customMode)
                {
                    int start = currentPage * PerPage;
                    for (int i = 0; i < PerPage; i++)
                    {
                        int idx = start + i;
                        if (idx >= 0 && idx < activeFilteredEntries.Count)
                        {
                            WheelEntry e = activeFilteredEntries[idx];
                            if (extraSlotTexts[i] != null) extraSlotTexts[i].text = Truncate(e.Name, 20);
                            if (extraSlotSubTexts[i] != null) extraSlotSubTexts[i].text = e.Category;
                        }
                        else
                        {
                            if (extraSlotTexts[i] != null) extraSlotTexts[i].text = "";
                            if (extraSlotSubTexts[i] != null) extraSlotSubTexts[i].text = "";
                        }
                    }
                }
                else if (!isBuiltIn)
                {
                    int start = (currentPage - BuiltInPageCount) * PerPage;
                    for (int i = 0; i < PerPage; i++)
                    {
                        int idx = start + i;
                        if (idx >= 0 && idx < extraEntries.Count)
                        {
                            ExtraEmoteEntry e = extraEntries[idx];
                            if (extraSlotTexts[i] != null) extraSlotTexts[i].text = Truncate(e.Name, 20);
                            if (extraSlotSubTexts[i] != null) extraSlotSubTexts[i].text = e.Category;
                        }
                        else
                        {
                            if (extraSlotTexts[i] != null) extraSlotTexts[i].text = "";
                            if (extraSlotSubTexts[i] != null) extraSlotSubTexts[i].text = "";
                        }
                    }
                }
            }
        }

        private static void UpdateWheelLabels(BotBridgeClient bridge, MenuConfig config)
        {
            string pageTitle;
            string emoteTitle = "";

            if (IsCustomListMode)
            {
                pageTitle = $"SEARCH ({activeFilteredEntries.Count})";
                if (TryGetEntryAt(currentPage, selectedSlot, out WheelEntry e))
                    emoteTitle = e.Name;
                else if (activeFilteredEntries.Count == 0)
                    emoteTitle = "NO MATCHES FOUND";
            }
            else if (currentPage < BuiltInPageCount)
            {
                pageTitle = BuiltInPageTitles[currentPage];
                FortniteSlotDef def = BuiltInSlots[currentPage, Mathf.Clamp(selectedSlot, 0, PerPage - 1)];
                if (def.Valid)
                    emoteTitle = def.Title;
            }
            else
            {
                int extraPageIdx = currentPage - BuiltInPageCount;
                int start = extraPageIdx * PerPage;
                int entryIdx = start + selectedSlot;
                if (entryIdx >= 0 && entryIdx < extraEntries.Count)
                {
                    pageTitle = extraEntries[entryIdx].Category;
                    emoteTitle = extraEntries[entryIdx].Name;
                }
                else
                {
                    pageTitle = $"EXTRA {extraPageIdx + 1}";
                    emoteTitle = "";
                }
            }

            if (pageNameText != null) pageNameText.text = pageTitle;
            if (emoteNameText != null) emoteNameText.text = emoteTitle;

            if (topBannerText != null)
            {
                ResolvedTarget tgt = ResolveTarget(bridge, config);
                string env = BananaLegsWalkSim.WalkSimLegsEnabled ? "PC + WALKSIM" : "PC";
                string tgtStr = tgt == ResolvedTarget.LocalSolo ? "LOCAL SOLO"
                    : tgt == ResolvedTarget.MeAndMyLegs ? "ME + MY LEGS"
                    : tgt == ResolvedTarget.MeAndOrbitBots ? "ME + BOTS"
                    : "BOTS ONLY";
                bool isAuto = config == null || config.EmoteWheelTargetMode == 0;
                string prefix = isAuto ? "AUTO" : "MODE";
                topBannerText.text = $"{prefix}: {env} | {tgtStr}   |   PAGE {currentPage + 1} / {TotalPages}";
            }
            if (bottomHintText != null)
            {
                bottomHintText.text = "RELEASE B: PLAY  |  LMB / RMB / SCROLL: PAGE  |  TOP-RIGHT / SLASH: SEARCH  |  ESC: CANCEL  |  N: STOP";
            }
        }

        private static ResolvedTarget ResolveTarget(BotBridgeClient bridge, MenuConfig config)
        {
            int pref = config != null ? config.EmoteWheelTargetMode : 0;
            bool botsJoined = InProcessPhotonBot.IsJoined || (bridge != null && bridge.EngineJoinedCount > 0);
            if (pref == 1) return ResolvedTarget.BotsOnly;
            if (pref == 2) return ResolvedTarget.MeAndMyLegs;
            if (pref == 3) return ResolvedTarget.LocalSolo;

            if (!botsJoined) return ResolvedTarget.LocalSolo;
            if (bridge != null && bridge.Mode == 124 && (bridge.NemesisPuppetRide || BananaLegsWalkSim.IsPuppetWalkSimActive)) return ResolvedTarget.BotsOnly;
            if (bridge != null && bridge.Mode == 120) return ResolvedTarget.MeAndMyLegs;
            if (BananaLegsWalkSim.WalkSimLegsEnabled) return ResolvedTarget.MeAndOrbitBots;
            return ResolvedTarget.BotsOnly;
        }

        private static void ExecuteWheelEntry(WheelEntry entry, BotBridgeClient bridge, BananaConsole console, MenuConfig config)
        {
            bool hasBuiltIn = entry.IsBuiltIn;
            FortniteSlotDef fnDef = entry.BuiltInDef;
            ResolvedTarget target = ResolveTarget(bridge, config);
            string label = entry.Name;
            int catalogIndex = entry.CatalogIndex;

            if (bridge != null && (bridge.ShouldAnchorEmoteAtSpawn(catalogIndex) || bridge.Mode == 124))
            {
                StopLocalSoloEmote();
                BananaLegsWalkSim.ClearLocalEmoteFrame();
                bridge.LocalPlayerEmote = false;
                PlayUiSound("play", 0.50f, 1.0f);
                bridge.PlayEmoteByIndex(catalogIndex);
                console?.ShowToast($"Emote (Bots): {label}", 1.8f);
                return;
            }

            if (hasBuiltIn && !BananaLegsWalkSim.IsPuppetWalkSimActive && (target == ResolvedTarget.LocalSolo || target == ResolvedTarget.MeAndMyLegs || target == ResolvedTarget.MeAndOrbitBots))
            {
                bool anyBotJoined = InProcessPhotonBot.IsJoined || (bridge != null && bridge.EngineJoinedCount > 0);
                bool sendToBots = target != ResolvedTarget.LocalSolo && anyBotJoined;
                StartLocalSoloFortniteEmote(fnDef, playLocalAudio: !sendToBots);
                if (bridge != null)
                {
                    if (sendToBots)
                    {
                        bridge.LocalPlayerEmote = false;
                        bridge.PlayEmoteByIndex(catalogIndex);
                    }
                    else
                    {
                        bridge.LocalPlayerEmote = false;
                        if (target != ResolvedTarget.LocalSolo && bridge.ActiveEmote >= 0) bridge.StopEmote();
                    }
                }
                string sTag = target == ResolvedTarget.MeAndMyLegs ? "Me + Legs"
                    : target == ResolvedTarget.MeAndOrbitBots ? "Me + Bots"
                    : "Solo";
                console?.ShowToast($"Emote ({sTag}): {label}", 1.8f);
                return;
            }

            StopLocalSoloEmote();
            PlayUiSound("play", 0.50f, 1.0f);

            if (bridge == null) return;

            if (target == ResolvedTarget.MeAndMyLegs || target == ResolvedTarget.MeAndOrbitBots || (target == ResolvedTarget.LocalSolo && !hasBuiltIn))
            {
                if (!bridge.LocalPlayerEmote)
                    bridge.LocalPlayerEmote = true;
            }
            bridge.PlayEmoteByIndex(catalogIndex);
            string tag = target == ResolvedTarget.MeAndMyLegs ? "Me + Legs"
                : target == ResolvedTarget.MeAndOrbitBots ? "Me + Bots"
                : "Bots";
            console?.ShowToast($"Emote ({tag}): {label}", 1.8f);
        }

        public static void LateTick()
        {
            TickLocalSoloEmote();
        }

        private static bool IsAcrobaticBuiltInEmote(string clipName, string title)
        {
            string s = ((clipName ?? "") + " " + (title ?? "")).ToLowerInvariant();
            string[] keys =
            {
                "worm", "break", "pushup", "flip", "backflip", "windmill", "headspin",
                "cartwheel", "handstand", "caper", "somersault", "sit", "lay", "floor"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                if (s.Contains(keys[i])) return true;
            }
            return false;
        }

        public static bool TryStartBuiltInByCatalogIndex(int catalogIndex, BotBridgeClient bridge, BananaConsole console = null)
        {
            if (IsVrModeActive() || catalogIndex < 0 || catalogIndex >= 57) return false;
            FortniteSlotDef found = default;
            bool ok = false;
            for (int p = 0; p < BuiltInPageCount && !ok; p++)
            {
                for (int s = 0; s < PerPage; s++)
                {
                    var d = BuiltInSlots[p, s];
                    if (d.Valid && d.CatalogIndex == catalogIndex)
                    {
                        found = d;
                        ok = true;
                        break;
                    }
                }
            }
            if (!ok) return false;

            EnsurePatched();
            bool anyBotJoined = InProcessPhotonBot.IsJoined || (bridge != null && bridge.EngineJoinedCount > 0);
            StartLocalSoloFortniteEmote(found, playLocalAudio: !anyBotJoined);
            if (bridge != null)
            {
                if (anyBotJoined)
                {
                    bridge.LocalPlayerEmote = false;
                    bridge.PlayEmoteByIndex(catalogIndex);
                }
                else
                {
                    bridge.LocalPlayerEmote = false;
                    if (bridge.ActiveEmote >= 0) bridge.StopEmote();
                }
            }
            console?.ShowToast($"Emote: {found.Title}", 1.8f);
            return true;
        }

        private static void StartLocalSoloFortniteEmote(FortniteSlotDef def, bool playLocalAudio = true)
        {
            StopLocalSoloEmote();
            if (!EnsureFnBundleLoaded()) return;

            try
            {
                GameObject rigPrefab = fnBundle.LoadAsset<GameObject>("Rig");
                if (rigPrefab == null) return;

                PlayUiSound("play", 0.50f, 1.0f);
                ApplyFingerPreset(def.FingerPreset);
                BananaLegsWalkSim.MarkLocalHeadDirtyByEmote();

                soloEmoteInWalkSim = BananaLegsWalkSim.WalkSimLegsEnabled;
                soloAppliedTurn = false;
                archivePosition = GorillaTagger.Instance != null ? GorillaTagger.Instance.transform.position : Vector3.zero;
                kyleFullBodyAcrobatic = IsAcrobaticBuiltInEmote(def.ClipName, def.Title);

                Vector3 anchorLocalRigPos = VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : archivePosition;
                float scale = (VRRig.LocalRig != null && VRRig.LocalRig.scaleFactor > 0.01f) ? VRRig.LocalRig.scaleFactor : 1f;
                Vector3 startFwd = BananaLegsWalkSim.GetWalkSimForward(VRRig.LocalRig);
                float startYaw = Mathf.Atan2(startFwd.x, startFwd.z) * Mathf.Rad2Deg;

                if (!soloEmoteInWalkSim)
                {
                    if (VRRig.LocalRig != null) VRRig.LocalRig.enabled = false;
                    DisableCosmetics();
                    if (GorillaLocomotion.GTPlayer.Instance != null)
                    {
                        Transform parent = GorillaLocomotion.GTPlayer.Instance.GetControllerTransform(false)?.parent;
                        if (parent != null)
                        {
                            parent.rotation *= Quaternion.Euler(0f, 180f, 0f);
                            soloAppliedTurn = true;
                        }
                    }
                }
                else
                {
                    BananaLegsWalkSim.FreezeWalkSimBodyForSoloEmote(true);
                    if (VRRig.LocalRig != null) VRRig.LocalRig.enabled = false;
                }

                kyleObj = UnityEngine.Object.Instantiate(rigPrefab);
                kyleObj.name = "BananaFnSoloKyle";
                kyleObj.transform.rotation = Quaternion.Euler(0f, startYaw, 0f);
                kyleObj.transform.position = anchorLocalRigPos - new Vector3(0f, 1.53f * scale, 0f);

                Transform meshT = kyleObj.transform.Find("KyleRobot/RobotKile");
                if (meshT != null)
                {
                    Renderer rend = meshT.GetComponent<Renderer>();
                    if (rend != null) rend.renderingLayerMask = 0;
                }

                Transform kyleRoot = kyleObj.transform.Find("KyleRobot");
                Animator anim = (kyleRoot != null ? kyleRoot.GetComponent<Animator>() : null) ?? kyleObj.GetComponentInChildren<Animator>(true);
                float clipLen = 10f;
                AnimationClip targetClip = null;
                if (anim != null)
                {
                    anim.enabled = true;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    if (anim.runtimeAnimatorController != null)
                    {
                        foreach (AnimationClip c in anim.runtimeAnimatorController.animationClips)
                        {
                            if (c != null && c.name == def.ClipName)
                            {
                                targetClip = c;
                                break;
                            }
                        }
                    }
                }

                Transform GetHum(HumanBodyBones bone)
                {
                    if (anim == null || !anim.isHuman) return null;
                    try { return anim.GetBoneTransform(bone); } catch { return null; }
                }

                kyleHips = GetHum(HumanBodyBones.Hips)
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips")
                    ?? FindDeepChild(kyleObj.transform, "Hips");
                kyleSpine2 = kyleObj.transform.Find("KyleRobot/ROOT/Hips/Spine1/Spine2")
                    ?? FindDeepChild(kyleObj.transform, "Spine2")
                    ?? GetHum(HumanBodyBones.UpperChest)
                    ?? GetHum(HumanBodyBones.Chest)
                    ?? GetHum(HumanBodyBones.Spine);
                kyleHead = GetHum(HumanBodyBones.Head)
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips/Spine1/Spine2/Neck/Head")
                    ?? FindDeepChild(kyleObj.transform, "Head");
                kyleLeftHand = GetHum(HumanBodyBones.LeftHand)
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips/Spine1/Spine2/LeftShoulder/LeftUpperArm/LeftArm/LeftHand")
                    ?? FindDeepChild(kyleObj.transform, "LeftHand");
                kyleRightHand = GetHum(HumanBodyBones.RightHand)
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips/Spine1/Spine2/RightShoulder/RightUpperArm/RightArm/RightHand")
                    ?? FindDeepChild(kyleObj.transform, "RightHand");
                kyleLeftFoot = GetHum(HumanBodyBones.LeftFoot)
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips/LeftUpLeg/LeftLeg/LeftFoot")
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips/LeftUpperLeg/LeftLowerLeg/LeftFoot")
                    ?? FindDeepChild(kyleObj.transform, "LeftFoot");
                kyleRightFoot = GetHum(HumanBodyBones.RightFoot)
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips/RightUpLeg/RightLeg/RightFoot")
                    ?? kyleObj.transform.Find("KyleRobot/ROOT/Hips/RightUpperLeg/RightLowerLeg/RightFoot")
                    ?? FindDeepChild(kyleObj.transform, "RightFoot");

                if (!loggedKyleBones)
                {
                    loggedKyleBones = true;
                    Debug.Log($"[BananaEmoteWheel] Kyle bones resolved: hips={kyleHips?.name} spine={kyleSpine2?.name} head={kyleHead?.name} lH={kyleLeftHand?.name} rH={kyleRightHand?.name} lF={kyleLeftFoot?.name} rF={kyleRightFoot?.name}");
                }

                kyleSpine2RestRot = kyleSpine2 != null
                    ? Quaternion.Inverse(kyleObj.transform.rotation) * kyleSpine2.rotation
                    : Quaternion.Euler(0f, 0f, -90f);

                if (anim != null && targetClip != null)
                {
                    targetClip.wrapMode = def.Loop ? WrapMode.Loop : WrapMode.Default;
                    clipLen = targetClip.length;
                    anim.Play(targetClip.name, 0, 0f);
                    anim.Update(0f);
                }

                Vector3 initialRigPos = kyleSpine2 != null
                    ? (kyleSpine2.position - kyleSpine2.right * 0.4f)
                    : (kyleObj.transform.position + Vector3.up * 1.53f);
                kyleObj.transform.position += (anchorLocalRigPos - initialRigPos);

                kyleInitialHipsY = kyleHips != null ? kyleHips.position.y : (anchorLocalRigPos.y - 0.53f);
                kyleHumanLegLen = (kyleHips != null && kyleLeftFoot != null && kyleRightFoot != null)
                    ? Mathf.Clamp(kyleHips.position.y - Mathf.Min(kyleLeftFoot.position.y, kyleRightFoot.position.y), 0.55f, 1.25f)
                    : 0.87f;

                if (playLocalAudio)
                {
                    AudioClip sound = LoadSound(def.SoundName);
                    if (sound != null)
                    {
                        PlayMusicAudio(sound, 0.50f, def.Loop);
                        try
                        {
                            var rec = GorillaTagger.Instance != null ? GorillaTagger.Instance.myRecorder : null;
                            if (rec != null)
                            {
                                if (!hijackedLocalRecorder)
                                {
                                    savedRecSourceType = rec.SourceType;
                                    savedRecTransmit = rec.TransmitEnabled;
                                    hijackedLocalRecorder = true;
                                }
                                rec.SourceType = Recorder.InputSourceType.AudioClip;
                                rec.AudioClip = sound;
                                rec.RestartRecording(true);
                            }
                        }
                        catch { }
                    }
                }

                soloEmoteUntil = Time.time + (def.Loop ? 9999999f : Mathf.Max(0.5f, clipLen));
            }
            catch
            {
                StopLocalSoloEmote();
            }
        }

        private static void TickLocalSoloEmote()
        {
            if (kyleObj == null) return;

            if (Time.time >= soloEmoteUntil)
            {
                StopLocalSoloEmote();
                return;
            }

            try
            {
                if (soloEmoteInWalkSim)
                    BananaLegsWalkSim.FreezeWalkSimBodyForSoloEmote(false);

                if (VRRig.LocalRig != null) VRRig.LocalRig.enabled = false;

                if (GorillaTagger.Instance != null && !soloEmoteInWalkSim)
                {
                    Vector3 bodyWorld = kyleObj.transform.position + (kyleObj.transform.forward * 1.5f) + new Vector3(0f, 1.15f, 0f);
                    Vector3 bodyDelta = bodyWorld - GorillaTagger.Instance.bodyCollider.transform.position;
                    GorillaTagger.Instance.transform.position = bodyDelta + GorillaTagger.Instance.transform.position + new Vector3(0f, 0.5f, 0f);
                    GorillaTagger.Instance.leftHandTransform.position = GorillaTagger.Instance.bodyCollider.transform.position;
                    GorillaTagger.Instance.rightHandTransform.position = GorillaTagger.Instance.bodyCollider.transform.position;
                    if (GorillaTagger.Instance.rigidbody != null)
                        GorillaTagger.Instance.rigidbody.linearVelocity = Vector3.zero;
                }

                if (VRRig.LocalRig != null && kyleSpine2 != null)
                {
                    Quaternion full3DRot = Quaternion.Normalize(kyleSpine2.rotation * Quaternion.Inverse(kyleSpine2RestRot));
                    Vector3 spineFwd = full3DRot * Vector3.forward;
                    spineFwd.y = 0f;
                    float spineYaw = spineFwd.sqrMagnitude > 0.0004f
                        ? Mathf.Atan2(spineFwd.x, spineFwd.z) * Mathf.Rad2Deg
                        : kyleObj.transform.eulerAngles.y;
                    Quaternion uprightYaw = Quaternion.Euler(0f, spineYaw, 0f);
                    Quaternion relGroove = Quaternion.Inverse(uprightYaw) * full3DRot;
                    Vector3 relE = relGroove.eulerAngles;
                    float rawPitch = relE.x > 180f ? relE.x - 360f : relE.x;
                    float rawRoll = relE.z > 180f ? relE.z - 360f : relE.z;
                    float gPitch = Mathf.Clamp(rawPitch * 0.35f, -6f, 6f);
                    float gRoll = Mathf.Clamp(rawRoll * 0.35f, -6f, 6f);
                    Quaternion groovedRot = Quaternion.Normalize(uprightYaw * Quaternion.Euler(gPitch, 0f, gRoll));
                    Quaternion rigBodyRot = kyleFullBodyAcrobatic ? full3DRot : groovedRot;

                    Vector3 rigWorldPos = kyleSpine2.position - kyleSpine2.right * 0.4f;
                    VRRig.LocalRig.transform.SetPositionAndRotation(rigWorldPos, rigBodyRot);

                    if (kyleLeftHand != null && VRRig.LocalRig.leftHand?.rigTarget != null)
                    {
                        VRRig.LocalRig.leftHand.rigTarget.SetPositionAndRotation(kyleLeftHand.position, kyleLeftHand.rotation * Quaternion.Euler(0f, 0f, 75f));
                    }
                    if (kyleRightHand != null && VRRig.LocalRig.rightHand?.rigTarget != null)
                    {
                        VRRig.LocalRig.rightHand.rigTarget.SetPositionAndRotation(kyleRightHand.position, kyleRightHand.rotation * Quaternion.Euler(180f, 0f, -75f));
                    }
                    if (kyleHead != null && VRRig.LocalRig.head?.rigTarget != null)
                    {
                        BananaLegsWalkSim.MarkLocalHeadDirtyByEmote();
                        VRRig.LocalRig.head.rigTarget.rotation = kyleHead.rotation * Quaternion.Euler(0f, 0f, 90f);
                    }
                    if ((BananaLegsWalkSim.ActiveLegBotActorNr > 0 || InProcessPhotonBot.IsJoined) && kyleHips != null && kyleLeftFoot != null && kyleRightFoot != null)
                    {
                        // Project feet against upright yaw (not tilted torso) so Billy Bounce lean-back never skews legs.
                        Quaternion invRef = Quaternion.Inverse(kyleFullBodyAcrobatic ? full3DRot : uprightYaw);
                        float legScale = 0.82f / Mathf.Max(0.55f, kyleHumanLegLen);
                        Vector3 dL = invRef * (kyleLeftFoot.position - kyleHips.position) * legScale;
                        Vector3 dR = invRef * (kyleRightFoot.position - kyleHips.position) * legScale;
                        // Map upright local (+X=right, +Y=up, +Z=fwd) directly into Rz(180°) space (+X=left, +Y=down, +Z=fwd)
                        Vector3 lPos = new Vector3(Mathf.Clamp(-dL.x, -0.62f, 0.62f), Mathf.Clamp(-dL.y, 0.06f, 0.88f), Mathf.Clamp(dL.z, -0.62f, 0.68f));
                        Vector3 rPos = new Vector3(Mathf.Clamp(-dR.x, -0.62f, 0.62f), Mathf.Clamp(-dR.y, 0.06f, 0.88f), Mathf.Clamp(dR.z, -0.62f, 0.68f));
                        float lPitch = Mathf.Clamp((0.62f - lPos.y) * 58f + Mathf.Max(0f, lPos.z - 0.10f) * 65f, -30f, 52f);
                        float rPitch = Mathf.Clamp((0.62f - rPos.y) * 58f + Mathf.Max(0f, rPos.z - 0.10f) * 65f, -30f, 52f);
                        float hipRoll = Mathf.Clamp((dL.y - dR.y) * 35f, -18f, 18f);
                        float hipYaw = Mathf.Clamp((dL.z - dR.z) * 28f, -24f, 24f);
                        BananaLegsWalkSim.SetLocalSoloEmoteLegs(lPos, rPos, lPitch, rPitch, hipRoll, hipYaw, rigBodyRot, kyleFullBodyAcrobatic, 0f);
                    }
                }
            }
            catch { }
        }

        public static void StopLocalSoloEmote()
        {
            if (kyleObj == null && soloEmoteUntil < 0f) return;

            soloEmoteUntil = -100f;
            if (musicAudioSrc != null)
            {
                try { musicAudioSrc.Stop(); musicAudioSrc.clip = null; } catch { }
            }

            if (kyleObj != null)
            {
                try { UnityEngine.Object.Destroy(kyleObj); } catch { }
                kyleObj = null;
            }
            kyleSpine2 = null;
            kyleLeftHand = null;
            kyleRightHand = null;
            kyleHead = null;
            kyleHips = null;
            kyleLeftFoot = null;
            kyleRightFoot = null;
            BananaLegsWalkSim.ClearLocalSoloEmoteLegs();

            try
            {
                if (VRRig.LocalRig != null) VRRig.LocalRig.enabled = true;
            }
            catch { }

            if (!soloEmoteInWalkSim)
                EnableCosmetics();

            RestoreLocalRecorder();

            if (!soloEmoteInWalkSim && GorillaTagger.Instance != null)
            {
                try { GorillaTagger.Instance.transform.position = archivePosition; } catch { }
            }
            if (soloAppliedTurn && GorillaLocomotion.GTPlayer.Instance != null)
            {
                try
                {
                    Transform parent = GorillaLocomotion.GTPlayer.Instance.GetControllerTransform(false)?.parent;
                    if (parent != null)
                    {
                        Vector3 e = parent.eulerAngles;
                        float p = e.x > 180f ? e.x - 360f : e.x;
                        parent.rotation = Quaternion.Euler(Mathf.Clamp(p, -75f, 75f), e.y + 180f, 0f);
                    }
                }
                catch { }
            }
            soloAppliedTurn = false;
            soloEmoteInWalkSim = false;
            BananaLegsWalkSim.ResetLocalHeadRigRotation();
        }

        private static void ApplyFingerPreset(int preset)
        {
            try
            {
                if (preset == 0 || VRRig.LocalRig == null) return;
                if (preset == 1)
                {
                    VRRig.LocalRig.rightMiddle.calcT = 1f;
                    VRRig.LocalRig.rightMiddle.LerpFinger(1f, false);
                }
                else if (preset == 2)
                {
                    VRRig.LocalRig.leftIndex.calcT = 1f;
                    VRRig.LocalRig.leftMiddle.calcT = 1f;
                    VRRig.LocalRig.rightIndex.calcT = 1f;
                    VRRig.LocalRig.rightMiddle.calcT = 1f;
                    VRRig.LocalRig.rightIndex.LerpFinger(1f, false);
                    VRRig.LocalRig.rightMiddle.LerpFinger(1f, false);
                    VRRig.LocalRig.leftIndex.LerpFinger(1f, false);
                    VRRig.LocalRig.leftMiddle.LerpFinger(1f, false);
                }
                else if (preset == 3)
                {
                    VRRig.LocalRig.leftMiddle.calcT = 1f;
                    VRRig.LocalRig.rightMiddle.calcT = 1f;
                    VRRig.LocalRig.rightMiddle.LerpFinger(1f, false);
                    VRRig.LocalRig.leftMiddle.LerpFinger(1f, false);
                }
            }
            catch { }
        }

        private static void DisableCosmetics()
        {
            try
            {
                if (VRRig.LocalRig == null) return;
                Transform face = VRRig.LocalRig.transform.Find("rig/body/head/gorillaface") ?? VRRig.LocalRig.transform.Find("rig/head/gorillaface");
                if (face != null) face.gameObject.layer = LayerMask.NameToLayer("Default");
                Transform headCos = VRRig.LocalRig.mainCamera != null ? VRRig.LocalRig.mainCamera.transform.Find("HeadCosmetics") : null;
                if (headCos == null || VRRig.LocalRig.cosmetics == null || VRRig.LocalRig.headMesh == null) return;
                foreach (GameObject c in VRRig.LocalRig.cosmetics)
                {
                    if (c != null && c.activeSelf && c.transform.parent == headCos)
                    {
                        portedCosmetics.Add(c);
                        c.transform.SetParent(VRRig.LocalRig.headMesh.transform, false);
                        c.transform.localPosition += new Vector3(0f, 0.1333f, 0.1f);
                    }
                }
            }
            catch { }
        }

        private static void EnableCosmetics()
        {
            try
            {
                if (VRRig.LocalRig != null)
                {
                    Transform face = VRRig.LocalRig.transform.Find("rig/body/head/gorillaface") ?? VRRig.LocalRig.transform.Find("rig/head/gorillaface");
                    if (face != null) face.gameObject.layer = LayerMask.NameToLayer("MirrorOnly");
                    Transform headCos = VRRig.LocalRig.mainCamera != null ? VRRig.LocalRig.mainCamera.transform.Find("HeadCosmetics") : null;
                    if (headCos != null)
                    {
                        for (int i = 0; i < portedCosmetics.Count; i++)
                        {
                            GameObject c = portedCosmetics[i];
                            if (c == null) continue;
                            c.transform.SetParent(headCos, false);
                            c.transform.localPosition -= new Vector3(0f, 0.1333f, 0.1f);
                        }
                    }
                }
            }
            catch { }
            portedCosmetics.Clear();
        }

        private static void EnsureAudioSources()
        {
            if (audioMgr != null && uiAudioSrc != null && musicAudioSrc != null) return;
            audioMgr = new GameObject("BananaFnWheelAudio");
            UnityEngine.Object.DontDestroyOnLoad(audioMgr);
            uiAudioSrc = audioMgr.AddComponent<AudioSource>();
            uiAudioSrc.spatialBlend = 0f;
            uiAudioSrc.playOnAwake = false;
            musicAudioSrc = audioMgr.AddComponent<AudioSource>();
            musicAudioSrc.spatialBlend = 0f;
            musicAudioSrc.playOnAwake = false;
        }

        private static AudioClip LoadSound(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (audioPool.TryGetValue(name, out AudioClip cached)) return cached;
            if (!EnsureFnBundleLoaded()) return null;
            try
            {
                AudioClip clip = fnBundle.LoadAsset<AudioClip>(name);
                if (clip != null) audioPool[name] = clip;
                return clip;
            }
            catch { return null; }
        }

        private static void PlayUiSound(string name, float volume, float pitch)
        {
            try
            {
                AudioClip clip = LoadSound(name);
                if (clip == null) return;
                EnsureAudioSources();
                uiAudioSrc.pitch = pitch;
                uiAudioSrc.PlayOneShot(clip, volume);
            }
            catch { }
        }

        private static void PlayMusicAudio(AudioClip clip, float volume, bool loop)
        {
            try
            {
                if (clip == null) return;
                EnsureAudioSources();
                musicAudioSrc.Stop();
                musicAudioSrc.clip = clip;
                musicAudioSrc.volume = volume;
                musicAudioSrc.loop = loop;
                musicAudioSrc.Play();
            }
            catch { }
        }

        private static void RestoreLocalRecorder()
        {
            try
            {
                var rec = GorillaTagger.Instance != null ? GorillaTagger.Instance.myRecorder : null;
                if (rec != null && (hijackedLocalRecorder || rec.SourceType == Recorder.InputSourceType.AudioClip))
                {
                    rec.SourceType = hijackedLocalRecorder ? savedRecSourceType : Recorder.InputSourceType.Microphone;
                    if (rec.SourceType == Recorder.InputSourceType.AudioClip)
                        rec.SourceType = Recorder.InputSourceType.Microphone;
                    rec.AudioClip = null;
                    rec.TransmitEnabled = BananaLegsWalkSim.IsPuppetRideActive ? false : (hijackedLocalRecorder ? savedRecTransmit : true);
                    rec.RestartRecording(true);
                }
            }
            catch { }
            hijackedLocalRecorder = false;
        }

        public static void Dispose()
        {
            StopLocalSoloEmote();
            RestoreLocalRecorder();
            CloseWheel(false);
            audioPool.Clear();

            if (overlayCanvasObj != null)
            {
                try { UnityEngine.Object.Destroy(overlayCanvasObj); } catch { }
                overlayCanvasObj = null;
            }
            topBannerText = null;
            bottomHintText = null;

            if (wheelRoot != null)
            {
                try { UnityEngine.Object.Destroy(wheelRoot); } catch { }
                wheelRoot = null;
            }
            wheelBase = null;
            wheelSelector = null;
            wheelPages = null;
            wheelCanvas = null;
            pageNameText = null;
            emoteNameText = null;
            extraPageGroup = null;
            for (int i = 0; i < PerPage; i++)
            {
                extraSlotTexts[i] = null;
                extraSlotSubTexts[i] = null;
            }

            if (wheelCamObj != null)
            {
                try { UnityEngine.Object.Destroy(wheelCamObj); } catch { }
                wheelCamObj = null;
                wheelCam = null;
            }

            if (wheelRT != null)
            {
                try { wheelRT.Release(); UnityEngine.Object.Destroy(wheelRT); } catch { }
                wheelRT = null;
            }

            if (audioMgr != null)
            {
                try { UnityEngine.Object.Destroy(audioMgr); } catch { }
                audioMgr = null;
                uiAudioSrc = null;
                musicAudioSrc = null;
            }

            if (fnBundle != null)
            {
                try { fnBundle.Unload(true); } catch { }
                fnBundle = null;
                fnBundleLoadAttempted = false;
            }
        }

        private static bool IsVrModeActive()
        {
            try { return XRSettings.isDeviceActive; }
            catch { return false; }
        }

        private static bool IsBHeld() => BananaKeybinds.IsHeld(BindAction.EmoteWheelHold);

        private static bool IsNHeld() => BananaKeybinds.IsHeld(BindAction.EmoteStop);

        private static bool WasEscPressed()
        {
            try
            {
                if (Keyboard.current != null) return Keyboard.current.escapeKey.wasPressedThisFrame;
                return Input.GetKeyDown(KeyCode.Escape);
            }
            catch { return false; }
        }

        private static bool WasRightClickPressed()
        {
            try
            {
                if (Mouse.current != null) return Mouse.current.rightButton.wasPressedThisFrame;
                return Input.GetMouseButtonDown(1);
            }
            catch { return false; }
        }

        private static bool WasLeftClickPressed()
        {
            try
            {
                if (Mouse.current != null) return Mouse.current.leftButton.wasPressedThisFrame;
                return Input.GetMouseButtonDown(0);
            }
            catch { return false; }
        }

        private static Vector2 GetMouseScreenPos()
        {
            try
            {
                if (Mouse.current != null) return Mouse.current.position.ReadValue();
                return (Vector2)Input.mousePosition;
            }
            catch { return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f); }
        }

        private static float GetScrollDeltaY()
        {
            try
            {
                if (Mouse.current != null) return Mouse.current.scroll.ReadValue().y;
                return Input.mouseScrollDelta.y;
            }
            catch { return 0f; }
        }

        private static bool WasSlashPressed() => BananaKeybinds.IsDown(BindAction.EmoteWheelSearch);

        private static Rect GetTopRightPanelRect()
        {
            int rows = !string.IsNullOrEmpty(searchQuery) ? Mathf.Min(8, activeFilteredEntries.Count) : 0;
            float h = 44f + (rows > 0 ? (rows * 30f + 6f) : 0f);
            return new Rect(Screen.width - 356f, 18f, 340f, h);
        }

        private static bool IsMouseOverTopRightPanel(Vector2 mouseBottomLeft)
        {
            if (!isOpen) return false;
            Vector2 guiPos = new Vector2(mouseBottomLeft.x, Screen.height - mouseBottomLeft.y);
            Rect r = GetTopRightPanelRect();
            r.x -= 6f; r.y -= 6f; r.width += 12f; r.height += 12f;
            return r.Contains(guiPos);
        }

        private static Texture2D GetWheelWhiteTex()
        {
            if (wheelWhiteTex != null) return wheelWhiteTex;
            wheelWhiteTex = new Texture2D(1, 1);
            wheelWhiteTex.SetPixel(0, 0, Color.white);
            wheelWhiteTex.Apply();
            return wheelWhiteTex;
        }

        private static void DrawSolid(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, GetWheelWhiteTex());
            GUI.color = prev;
        }

        private static void DrawBorder(Rect r, float t, Color c)
        {
            DrawSolid(new Rect(r.x, r.y, r.width, t), c);
            DrawSolid(new Rect(r.x, r.yMax - t, r.width, t), c);
            DrawSolid(new Rect(r.x, r.y, t, r.height), c);
            DrawSolid(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        private static void DrawTopRightSearchGui()
        {
            if (!isOpen) return;
            if (wgTitleStyle == null)
            {
                wgTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                wgInputStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleLeft, normal = { textColor = Color.white } };
                wgRowStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.92f, 0.92f, 0.96f, 1f) } };
            }

            Color accent = activeConfigRef != null ? activeConfigRef.GetAccentColor() : new Color(0.718f, 0.580f, 0.957f, 1f);
            Color bg = new Color(0.055f, 0.045f, 0.095f, 0.92f);
            Color border = new Color(accent.r * 0.85f, accent.g * 0.85f, accent.b * 0.85f, 0.72f);

            Rect panel = GetTopRightPanelRect();
            DrawSolid(panel, bg);
            DrawBorder(panel, 1.4f, border);

            // Row 1: Search Bar
            Rect searchRect = new Rect(panel.x + 6f, panel.y + 6f, panel.width - 42f, 32f);
            Rect clearBtn = new Rect(searchRect.xMax + 4f, panel.y + 6f, 26f, 32f);
            DrawSolid(searchRect, new Color(0.11f, 0.09f, 0.16f, 0.96f));
            DrawBorder(searchRect, 1.2f, searchFocused ? accent : new Color(1f, 1f, 1f, 0.18f));
            bool caret = searchFocused && ((Mathf.FloorToInt(Time.realtimeSinceStartup * 2.2f) % 2) == 0);
            if (string.IsNullOrEmpty(searchQuery))
            {
                wgInputStyle.normal.textColor = new Color(0.68f, 0.66f, 0.78f, 0.85f);
                GUI.Label(new Rect(searchRect.x + 9f, searchRect.y, searchRect.width - 14f, searchRect.height), caret ? "|" : "SEARCH EMOTES... (/)", wgInputStyle);
            }
            else
            {
                wgInputStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(searchRect.x + 9f, searchRect.y, searchRect.width - 14f, searchRect.height), searchQuery + (caret ? "|" : ""), wgInputStyle);
            }
            DrawSolid(clearBtn, new Color(1f, 1f, 1f, 0.08f));
            wgTitleStyle.normal.textColor = Color.white;
            GUI.Label(clearBtn, "×", wgTitleStyle);

            if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Vector2 mp = Event.current.mousePosition;
                if (searchRect.Contains(mp))
                {
                    searchFocused = true;
                    wheelLockedOpen = true;
                    Event.current.Use();
                }
                else if (clearBtn.Contains(mp))
                {
                    if (string.IsNullOrEmpty(searchQuery))
                    {
                        pendingCloseFromGui = true;
                        PlayUiSound("nav", 0.45f, 0.85f);
                    }
                    else
                    {
                        searchQuery = "";
                        searchFocused = false;
                        wheelLockedOpen = false;
                        pendingFilterRefresh = true;
                        PlayUiSound("nav", 0.45f, 0.85f);
                    }
                    Event.current.Use();
                }
            }

            // Row 2: Live Instant Search Results (up to 8 clickable rows)
            if (!string.IsNullOrEmpty(searchQuery))
            {
                int count = Mathf.Min(8, activeFilteredEntries.Count);
                float ry = panel.y + 44f;
                for (int i = 0; i < count; i++)
                {
                    WheelEntry item = activeFilteredEntries[i];
                    Rect rowR = new Rect(panel.x + 6f, ry, panel.width - 12f, 28f);
                    bool hovered = rowR.Contains(Event.current.mousePosition);

                    DrawSolid(rowR, hovered ? new Color(accent.r, accent.g, accent.b, 0.35f) : new Color(1f, 1f, 1f, 0.045f));
                    GUI.Label(new Rect(rowR.x + 8f, rowR.y, rowR.width - 12f, rowR.height), Truncate(item.Name, 30), wgRowStyle);

                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                    {
                        Vector2 mp = Event.current.mousePosition;
                        if (rowR.Contains(mp))
                        {
                            pendingExecuteFromGui = item;
                            hasPendingExecuteFromGui = true;
                            Event.current.Use();
                        }
                    }
                    ry += 30f;
                }
            }
        }

        private sealed class BananaEmoteWheelGui : MonoBehaviour
        {
            private void OnGUI()
            {
                if (!isOpen) return;
                GUI.depth = -1000;
                DrawTopRightSearchGui();
            }
        }

        private static Transform FindDeepChild(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform ch = root.GetChild(i);
                if (ch == null) continue;
                if (string.Equals(ch.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return ch;
                Transform found = FindDeepChild(ch, targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length <= maxLen) return s;
            return s.Substring(0, Mathf.Max(1, maxLen - 2)) + "..";
        }
    }

    [HarmonyPatch(typeof(VRRig), "OnDisable")]
    internal static class FnSoloRigDisablePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(VRRig __instance)
        {
            if (!BananaEmoteWheel.IsLocalSoloEmoteActive && !BananaLegsWalkSim.IsStreamedLocalEmoteActive) return true;
            return !(__instance == VRRig.LocalRig);
        }
    }

    [HarmonyPatch(typeof(VRRig), "PostTick")]
    internal static class FnSoloRigPostTickPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(VRRig __instance)
        {
            if (!BananaEmoteWheel.IsLocalSoloEmoteActive && !BananaLegsWalkSim.IsStreamedLocalEmoteActive) return true;
            return !__instance.isLocal || __instance.enabled;
        }
    }
}
