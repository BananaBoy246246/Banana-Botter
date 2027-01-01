using System;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YellowBotMenu
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class YellowBotPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.bananabot.yellowbotmenu";
        public const string PluginName = "Yellow Bot Menu";
        public const string PluginVersion = "1.1.0";

        private string baseDir;
        private MenuConfig config;
        private BananaConsole console;
        private BotBridgeClient bridge;
        private YellowGunLib gun;
        private FloatingMenuUI menuUi;

        private bool prevChordDown;
        private float lastToggleTime = -10f;
        private static YellowBotPlugin activeInstance;
        private static bool configDirty;
        private static float configDirtySince = -10f;
        private float nextConfigAutoCheckAt = 1.5f;
        private float nextUiErrLogAt = 0f;
        private float nextSaveLogAt = 0f;
        private int lastLoggedKeybindCount = -1;
        private string lastSavedConfigSnapshot = "";

        internal static void LogInfo(string msg) { try { activeInstance?.Logger.LogInfo(msg); } catch { } }
        internal static void LogError(string msg) { try { activeInstance?.Logger.LogError(msg); } catch { } }

        private static bool shutdownSaved;
        private static float nextSubErrLogAt = -10f;
        private static void LogSubError(string name, Exception ex)
        {
            if (Time.realtimeSinceStartup >= nextSubErrLogAt)
            {
                nextSubErrLogAt = Time.realtimeSinceStartup + 3f;
                try { activeInstance?.Logger.LogError($"{name} failed: {ex}"); } catch { }
            }
        }

        public static void MarkConfigDirty()
        {
            configDirty = true;
            configDirtySince = Time.realtimeSinceStartup;
        }

        public static bool SaveAllConfigNow() => activeInstance != null && activeInstance.SaveAllConfig();

        private void Awake()
        {
            activeInstance = this;
            try { Application.quitting += OnApplicationQuitting; } catch { }
            baseDir = Path.GetDirectoryName(Info.Location) ?? AppDomain.CurrentDomain.BaseDirectory;
            try { MenuPaths.EnsureDirectories(baseDir); } catch (Exception ex) { Logger.LogError($"EnsureDirectories failed: {ex}"); }
            try { config = MenuConfig.Load(baseDir) ?? new MenuConfig(); } catch (Exception ex) { Logger.LogError($"MenuConfig.Load failed: {ex}"); config = new MenuConfig(); }
            try { BananaKeybinds.LoadFromConfig(config); } catch (Exception ex) { Logger.LogError($"BananaKeybinds.LoadFromConfig failed: {ex}"); }
            try { BananaLegsWalkSim.LoadFromConfig(config); } catch (Exception ex) { Logger.LogError($"BananaLegsWalkSim.LoadFromConfig failed: {ex}"); }
            try { BananaPlayerModel.HideLocalHeadInFirstPerson = config.HideLocalHeadInFirstPerson; } catch { }
            try { console = BananaConsole.EnsureInitialized(config, baseDir); } catch (Exception ex) { Logger.LogError($"BananaConsole init failed: {ex}"); }
            try { ExternalConsoleBridge.EnsureConsoleUStarted(); } catch (Exception ex) { Logger.LogError($"EnsureConsoleUStarted failed: {ex}"); }
            try { AdminCosmetx.EnsurePatched(); } catch (Exception ex) { Logger.LogError($"AdminCosmetx.EnsurePatched failed: {ex}"); }
            try { BotBridgeClient.EnsureTrainShrinkPatchesInstalled(); } catch (Exception ex) { Logger.LogError($"TrainShrink patch failed: {ex}"); }
            try { BotBridgeClient.EnsureHandTapRingPatchInstalled(); } catch (Exception ex) { Logger.LogError($"HandTapRing patch failed: {ex}"); }
            try { BananaLegsWalkSim.EnsurePatched(); } catch (Exception ex) { Logger.LogError($"BananaLegsWalkSim patch failed: {ex}"); }
            try { BananaEmoteWheel.EnsurePatched(); } catch (Exception ex) { Logger.LogError($"BananaEmoteWheel patch failed: {ex}"); }
            try { AdminCosmetx.BindConfig(config); } catch (Exception ex) { Logger.LogError($"AdminCosmetx.BindConfig failed: {ex}"); }
            try { bridge = new BotBridgeClient(baseDir, config); } catch (Exception ex) { Logger.LogError($"BotBridgeClient init failed: {ex}"); }
            try { BananaConsole.BindBridge(bridge); } catch (Exception ex) { Logger.LogError($"BananaConsole.BindBridge failed: {ex}"); }
            try { gun = new YellowGunLib(config, bridge, console); } catch (Exception ex) { Logger.LogError($"YellowGunLib init failed: {ex}"); }
            try { menuUi = new FloatingMenuUI(baseDir, config, bridge, gun, console); } catch (Exception ex) { Logger.LogError($"FloatingMenuUI init failed: {ex}"); }
            try { AiLoggingGui.Bind(config, bridge, console); } catch (Exception ex) { Logger.LogError($"AiLoggingGui.Bind failed: {ex}"); }
            try
            {
                if (bridge != null && menuUi != null)
                    bridge.RegisterMenuRemoteHooks(
                        () => menuUi.BuildEngineFeatureCatalogJson(),
                        (fid, act, didx) => menuUi.ExecuteEngineFeatureAction(fid, act, didx));
            }
            catch (Exception ex) { Logger.LogError($"RegisterMenuRemoteHooks failed: {ex}"); }
            try { bridge?.StartHost(); } catch (Exception ex) { Logger.LogError($"bridge.StartHost failed: {ex}"); }
            if (config == null || config.AutoLaunchBotEngine)
            {
                try { bridge?.OpenEngineGuiNow(); }
                catch (Exception ex) { Logger.LogError($"AutoLaunchBotEngine failed: {ex}"); }
            }
            try { lastSavedConfigSnapshot = CaptureConfigSnapshot(); } catch { }
            Logger.LogInfo($"{PluginName} v{PluginVersion} initialized (press INSERT for PC overlay, A+B+X+Y, F8, or RightShift for VR floating menu).");
        }

        private void Update()
        {
            BananaKeybinds.TickCapture();

            var poller = ControllerInputPoller.instance;
            bool vrChord = false;
            try
            {
                vrChord = poller != null &&
                          poller.rightControllerPrimaryButton &&
                          poller.rightControllerSecondaryButton &&
                          poller.leftControllerPrimaryButton &&
                          poller.leftControllerSecondaryButton;
            }
            catch { }

            bool insertToggle = BananaKeybinds.IsDown(BindAction.OpenPcMenu);
            bool vrKeyToggle = BananaKeybinds.IsDown(BindAction.OpenVrMenuKey);
            bool keybindsPageToggle = !BananaKeybinds.IsCapturing &&
                                      !(menuUi != null && (menuUi.IsKeyboardOpen || menuUi.IsSearchFocused)) &&
                                      !BananaEmoteWheel.IsSearchFocused &&
                                      BananaKeybinds.IsDown(BindAction.OpenKeybindsPage);

            bool chordRising = vrChord && !prevChordDown;
            prevChordDown = vrChord;

            bool menuBlocked = BananaConsole.MenuLockedByAdmin && !BananaConsole.IsLocalSuperAdmin;
            if (!menuBlocked && keybindsPageToggle && Time.realtimeSinceStartup - lastToggleTime >= 0.25f)
            {
                lastToggleTime = Time.realtimeSinceStartup;
                try
                {
                    menuUi?.OpenKeybindsPage();
                    Logger.LogInfo($"Keybinds page toggle (Open={menuUi?.IsOpen})");
                }
                catch (Exception ex) { Logger.LogError($"OpenKeybindsPage failed: {ex}"); }
            }
            else if (!menuBlocked && insertToggle && Time.realtimeSinceStartup - lastToggleTime >= 0.25f)
            {
                lastToggleTime = Time.realtimeSinceStartup;
                try
                {
                    menuUi?.TogglePcOverlay();
                    Logger.LogInfo($"Menu toggle (PC={menuUi?.IsPcMode}, Open={menuUi?.IsOpen})");
                }
                catch (Exception ex) { Logger.LogError($"TogglePcOverlay failed: {ex}"); }
            }
            else if (!menuBlocked && (chordRising || vrKeyToggle) && Time.realtimeSinceStartup - lastToggleTime >= 0.40f)
            {
                lastToggleTime = Time.realtimeSinceStartup;
                try
                {
                    menuUi?.ToggleVrMenu();
                    Logger.LogInfo($"Menu toggle (PC={menuUi?.IsPcMode}, Open={menuUi?.IsOpen})");
                }
                catch (Exception ex) { Logger.LogError($"ToggleVrMenu failed: {ex}"); }
            }

            try { menuUi?.Tick(); }
            catch (Exception ex)
            {
                if (Time.realtimeSinceStartup >= nextUiErrLogAt)
                {
                    nextUiErrLogAt = Time.realtimeSinceStartup + 2f;
                    Logger.LogError($"menuUi.Tick failed: {ex}");
                }
            }
            bool textInputActive = BananaKeybinds.IsCapturing || (menuUi != null && (menuUi.IsKeyboardOpen || menuUi.IsSearchFocused)) || BananaEmoteWheel.IsSearchFocused || (bridge != null && bridge.IsQuickRoomJoinTyping);
            bool pcMenuOpen = menuUi != null && menuUi.IsOpen && menuUi.IsPcMode;
            try { BananaEmoteWheel.Tick(bridge, console, config, textInputActive, pcMenuOpen); } catch (Exception ex) { LogSubError("BananaEmoteWheel.Tick", ex); }
            bool wheelOpen = BananaEmoteWheel.IsOpen;
            bool isLegMode = bridge != null && (bridge.Mode == 120 || bridge.EngineMode == 120 || BananaLegsWalkSim.BotLegsModeRequested);
            bool hasBotLegs = BananaLegsWalkSim.BotLegsModeRequested || InProcessPhotonBot.IsJoined || (isLegMode && bridge != null && bridge.EngineJoinedCount > 0);
            int legBotActor = (isLegMode && bridge != null && !bridge.CopyMovement && !bridge.FreezeBots) ? bridge.GetLegBotActorNumber() : 0;
            bool vrMenuOrWheelOpen = (menuUi != null && menuUi.IsOpen && (!menuUi.IsPcMode || menuUi.IsDropdownOpen || menuUi.IsSearchFocused)) || wheelOpen;
            BananaLegsWalkSim.ActiveBridge = bridge;
            BananaLegsWalkSim.ActiveConsole = console;
            try { BananaLegsWalkSim.Tick(textInputActive || wheelOpen, hasBotLegs, legBotActor, pcMenuOpen || wheelOpen || textInputActive, vrMenuOrWheelOpen); } catch (Exception ex) { LogSubError("BananaLegsWalkSim.Tick", ex); }
            try { InProcessPhotonBot.Tick(); } catch (Exception ex) { LogSubError("InProcessPhotonBot.Tick", ex); }
            try { AiLoggingGui.Tick(bridge, config, console); } catch (Exception ex) { LogSubError("AiLoggingGui.Tick", ex); }
            try { gun?.Tick((menuUi != null && menuUi.IsOpen && menuUi.IsPointerOverMenu) || wheelOpen); } catch (Exception ex) { LogSubError("gun.Tick", ex); }
            bool gunActive = gun != null && gun.ActiveMode != GunMode.Off;
            if (bridge != null)
            {
                bridge.SetMenuGrabSuppression(
                    (menuUi != null && menuUi.IsDraggingLeft) || (gunActive && config != null && config.SwapGunHand),
                    (menuUi != null && menuUi.IsDraggingRight) || (gunActive && config != null && !config.SwapGunHand));
                bridge.SuppressJoystickDrive = menuUi != null && menuUi.IsOpen && (!menuUi.IsPcMode || menuUi.IsDropdownOpen || menuUi.IsSearchFocused);
                bridge.SuppressPcMouseDrive = (menuUi != null && menuUi.IsOpen && menuUi.IsPointerOverMenu) || gunActive || wheelOpen || BananaLegsWalkSim.WalkSimLegsEnabled;
                try { bridge.Tick(); } catch (Exception ex) { LogSubError("bridge.Tick", ex); }
            }

            float now = Time.realtimeSinceStartup;
            if (configDirty && now - configDirtySince >= 0.35f)
            {
                configDirty = false;
                nextConfigAutoCheckAt = now + 2.5f;
                AutoSaveConfigIfChanged();
            }
            else if (now >= nextConfigAutoCheckAt)
            {
                nextConfigAutoCheckAt = now + 5.0f;
            }
        }

        private void WriteAllSubsystemsToConfig()
        {
            if (config == null) return;
            try { bridge?.WriteToConfig(config); } catch (Exception ex) { Logger.LogError($"bridge.WriteToConfig failed: {ex}"); }
            try { gun?.WriteToConfig(config); } catch (Exception ex) { Logger.LogError($"gun.WriteToConfig failed: {ex}"); }
            try { console?.WriteToConfig(config); } catch (Exception ex) { Logger.LogError($"console.WriteToConfig failed: {ex}"); }
            try { BananaLegsWalkSim.WriteToConfig(config); } catch (Exception ex) { Logger.LogError($"BananaLegsWalkSim.WriteToConfig failed: {ex}"); }
            try { BananaKeybinds.WriteToConfig(config); } catch (Exception ex) { Logger.LogError($"BananaKeybinds.WriteToConfig failed: {ex}"); }
            try { config.HideLocalHeadInFirstPerson = BananaPlayerModel.HideLocalHeadInFirstPerson; } catch (Exception ex) { Logger.LogError($"PlayerModel write failed: {ex}"); }
        }

        private string CaptureConfigSnapshot()
        {
            if (config == null) return "";
            WriteAllSubsystemsToConfig();
            return JsonUtility.ToJson(config, false);
        }

        private void AutoSaveConfigIfChanged()
        {
            try
            {
                if (config == null) return;
                string snap = CaptureConfigSnapshot();
                if (!string.IsNullOrEmpty(snap) && !string.Equals(snap, lastSavedConfigSnapshot, StringComparison.Ordinal))
                {
                    if (config.Save(baseDir))
                    {
                        lastSavedConfigSnapshot = snap;
                        LogSaveSummaryIfNeeded();
                    }
                    else
                    {
                        Logger.LogError("AutoSaveConfigIfChanged: MenuConfig.Save returned false!");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"AutoSaveConfigIfChanged failed: {ex}");
            }
        }

        private void FixedUpdate()
        {
            try { bridge?.FixedTick(); } catch (Exception ex) { LogSubError("bridge.FixedTick", ex); }
            try { BananaLegsWalkSim.FixedTick(); } catch (Exception ex) { LogSubError("BananaLegsWalkSim.FixedTick", ex); }
        }

        private void LateUpdate()
        {
            try { BananaEmoteWheel.LateTick(); } catch (Exception ex) { LogSubError("BananaEmoteWheel.LateTick", ex); }
            try { BananaLegsWalkSim.LateTick(); } catch (Exception ex) { LogSubError("BananaLegsWalkSim.LateTick", ex); }
            try { InProcessPhotonBot.FlushLateUpdate(); } catch (Exception ex) { LogSubError("InProcessPhotonBot.FlushLateUpdate", ex); }
        }

        private bool SaveAllConfig()
        {
            try
            {
                if (config == null) return false;
                WriteAllSubsystemsToConfig();
                bool ok = config.Save(baseDir);
                if (ok)
                {
                    lastSavedConfigSnapshot = JsonUtility.ToJson(config, false);
                    configDirty = false;
                    LogSaveSummaryIfNeeded();
                }
                else
                {
                    Logger.LogError("SaveAllConfig: MenuConfig.Save returned false!");
                }
                return ok;
            }
            catch (Exception ex)
            {
                Logger.LogError($"SaveAllConfig failed: {ex}");
                return false;
            }
        }

        private void LogSaveSummaryIfNeeded()
        {
            if (config == null) return;
            int kbCount = config.CustomKeybinds != null ? config.CustomKeybinds.Count : 0;
            float now = Time.realtimeSinceStartup;
            if (kbCount != lastLoggedKeybindCount || now >= nextSaveLogAt)
            {
                lastLoggedKeybindCount = kbCount;
                nextSaveLogAt = now + 0.5f;
                Logger.LogInfo($"Saved config (CustomKeybinds={kbCount}, BotMode={config.BotMode}, WalkSim={config.WalkSimLegsEnabled}, BotLegs={config.BotLegsWalkSimEnabled})");
            }
        }

        private void OnApplicationQuitting()
        {
            if (!shutdownSaved || configDirty)
            {
                SaveAllConfig();
                shutdownSaved = true;
                configDirty = false;
            }
        }

        private void OnApplicationQuit()
        {
            if (!shutdownSaved || configDirty)
            {
                SaveAllConfig();
                shutdownSaved = true;
                configDirty = false;
            }
            try { BananaEdgeStreamer.Shutdown(); } catch { }
            try { AiLoggingGui.Dispose(); } catch { }
        }

        private void OnDestroy()
        {
            try { Application.quitting -= OnApplicationQuitting; } catch { }
            if (activeInstance == this) activeInstance = null;
            if (!shutdownSaved || configDirty)
            {
                SaveAllConfig();
                shutdownSaved = true;
                configDirty = false;
            }
            try { BananaEdgeStreamer.Shutdown(); } catch { }
            try { AiLoggingGui.Dispose(); } catch { }
            try { InProcessPhotonBot.StopImmediate(); } catch { }
            try { BananaEmoteWheel.Dispose(); } catch { }
            try { BananaLegsWalkSim.Dispose(); } catch { }
            try { gun?.Dispose(); } catch { }
            try { menuUi?.Dispose(); } catch { }
            try { bridge?.Dispose(); } catch { }
        }
    }
}
