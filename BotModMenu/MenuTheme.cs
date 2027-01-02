using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace YellowBotMenu
{
    public static class MenuPaths
    {
        public const string RootFolderName = "BananaBotMenu";
        public const string HiddenAssetsFolderName = ".assets";

        public static string GetGameRoot(string fallbackBaseDir)
        {
            try
            {
                string bepRoot = BepInEx.Paths.GameRootPath;
                if (!string.IsNullOrEmpty(bepRoot)) return bepRoot;
            }
            catch { }

            try
            {
                string dataPath = Application.dataPath;
                if (!string.IsNullOrEmpty(dataPath))
                {
                    string root = Path.GetDirectoryName(dataPath);
                    if (!string.IsNullOrEmpty(root)) return root;
                }
            }
            catch { }

            try
            {
                string appBase = AppContext.BaseDirectory;
                if (!string.IsNullOrEmpty(appBase)) return appBase.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch { }

            return string.IsNullOrEmpty(fallbackBaseDir) ? "." : fallbackBaseDir;
        }

        public static string GetMenuFolder(string fallbackBaseDir) =>
            Path.Combine(GetGameRoot(fallbackBaseDir), RootFolderName);

        public static string GetBackdropsFolder(string fallbackBaseDir)
        {
            string dir = Path.Combine(GetMenuFolder(fallbackBaseDir), "Backdrops");
            try
            {
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        public static void HidePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path))
                {
                    var attrs = File.GetAttributes(path);
                    File.SetAttributes(path, attrs | FileAttributes.Hidden | FileAttributes.System);
                }
                else if (Directory.Exists(path))
                {
                    var attrs = File.GetAttributes(path);
                    File.SetAttributes(path, attrs | FileAttributes.Hidden | FileAttributes.System);
                }
            }
            catch { }
        }

        public static string GetHiddenAssetsFolder(string fallbackBaseDir, string subFolder = null)
        {
            try
            {
                string root = Path.Combine(GetMenuFolder(fallbackBaseDir), HiddenAssetsFolderName);
                Directory.CreateDirectory(root);
                HidePath(root);
                if (!string.IsNullOrWhiteSpace(subFolder))
                {
                    string sub = Path.Combine(root, subFolder);
                    Directory.CreateDirectory(sub);
                    HidePath(sub);
                    return sub;
                }
                return root;
            }
            catch
            {
                return "";
            }
        }

        public static void EnsureDirectories(string fallbackBaseDir)
        {
            try
            {
                string menuRoot = GetMenuFolder(fallbackBaseDir);
                string[] subDirs = { "", "Backups", "Sounds", "Profiles", "Formations", "Themes", "Backdrops" };
                for (int i = 0; i < subDirs.Length; i++)
                {
                    string target = string.IsNullOrEmpty(subDirs[i]) ? menuRoot : Path.Combine(menuRoot, subDirs[i]);
                    if (!Directory.Exists(target))
                        Directory.CreateDirectory(target);
                }

                string consoleDir = GetHiddenAssetsFolder(fallbackBaseDir, "console");
                GetHiddenAssetsFolder(fallbackBaseDir, "media");
                string eventsDir = GetHiddenAssetsFolder(fallbackBaseDir, "events");

                // Migrate/clean up legacy visible cache folders inside plugin folder
                if (!string.IsNullOrEmpty(fallbackBaseDir))
                {
                    MigrateLegacyCacheDir(Path.Combine(fallbackBaseDir, "ConsoleAssets"), consoleDir, deleteJuiceWrld: false);
                    MigrateLegacyCacheDir(Path.Combine(fallbackBaseDir, "BananaConsoleCache"), eventsDir, deleteJuiceWrld: true);
                }
            }
            catch { }
        }

        private static void MigrateLegacyCacheDir(string legacyDir, string hiddenTargetDir, bool deleteJuiceWrld)
        {
            try
            {
                if (!Directory.Exists(legacyDir)) return;
                string[] files = Directory.GetFiles(legacyDir, "*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    string src = files[i];
                    string name = Path.GetFileName(src);
                    if (deleteJuiceWrld && string.Equals(name, "juicewrld", StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.SetAttributes(src, FileAttributes.Normal); File.Delete(src); } catch { }
                        continue;
                    }
                    if (!string.IsNullOrEmpty(hiddenTargetDir))
                    {
                        string rel = src.Substring(legacyDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        string dst = Path.Combine(hiddenTargetDir, rel);
                        try
                        {
                            string dstParent = Path.GetDirectoryName(dst);
                            if (!string.IsNullOrEmpty(dstParent))
                            {
                                Directory.CreateDirectory(dstParent);
                                HidePath(dstParent);
                            }
                            if (File.Exists(dst))
                            {
                                File.SetAttributes(src, FileAttributes.Normal);
                                File.Delete(src);
                            }
                            else
                            {
                                File.Move(src, dst);
                            }
                            HidePath(dst);
                        }
                        catch { }
                    }
                }
                try { Directory.Delete(legacyDir, true); }
                catch { HidePath(legacyDir); }
            }
            catch { }
        }
    }

    [Serializable]
    public sealed class ScenePreset
    {
        public string Name = "Preset";
        public int Mode = 0;
        public int ControlMode = 0;
        public float OrbitYOffset = 0f;
        public int Radius = 3;
        public int Emote = -1;
        public int ColorMode = 0;
        // Option 21 extended scene fields
        public int BotCount = 0;
        public float CustomColorR = 1f;
        public float CustomColorG = 1f;
        public float CustomColorB = 0f;
        public bool AiListenEnabled = false;
        public int AiListenMode = 0;
        public int Visualizer = 0;
        public int VisualizerStrength = 3;
    }

    [Serializable]
    public sealed class MenuConfig
    {
        public static readonly string[] ThemeNames =
        {
            "Frosted Glass", "Neon Yellow", "Cyber Gold", "Toxic Lime", "Electric Cyan",
            "Hot Pink", "Crimson Red", "Clean White", "Midnight Purple",
            "Polished Granite", "Polished Deepslate", "Polished Andesite", "Polished Blackstone",
            "Smooth Quartz", "Spruce Planks", "Prismarine Slate", "Gorilla Stump",
            "Smooth Sandstone", "Polished Diorite", "Oxidized Copper", "Cherry Planks",
            "End Stone", "Nether Brick",
            "Obsidian Gold", "Netherite Ember", "Prismarine Ocean", "Amethyst Crystal", "Bamboo Moss",
            "Custom Studio"
        };

        public static readonly string[] AiPersonaLabels =
        {
            "Chill Teammate", "Fast Roast", "Hype Announcer", "Whispering Ghost"
        };

        public static readonly string[] PanelOpacityNames =
        {
            "Glass (86%)", "Translucent (72%)", "Frosted (92%)", "Solid (100%)"
        };

        public static readonly string[] BorderColorNames =
        {
            "Neon Yellow", "Gold", "White", "Cyan", "Lime",
            "Orange", "Pink", "Red", "Purple", "Rainbow"
        };

        public static readonly string[] TextColorNames =
        {
            "Neon Yellow", "Gold", "White", "Cyan", "Lime", "Pink", "Orange"
        };

        public static readonly string[] BgColorNames =
        {
            "Dark Gray", "Medium Gray", "Charcoal", "Black", "Slate"
        };

        public static readonly string[] GunColorNames =
        {
            "Neon Yellow", "Gold", "Cyan", "Lime", "Red",
            "Pink", "White", "Purple", "Rainbow"
        };

        public static readonly string[] GunStyleNames = { "Straight", "Wave", "Lightning", "Helix" };
        public static readonly string[] GunShapeNames = { "Sphere", "Cube", "Cylinder" };
        public static readonly string[] CornerStyleNames = { "Rounded", "Sharp", "Extra Round" };
        public static readonly string[] BorderThicknessNames = { "Thin", "Normal", "Thick" };
        public static readonly string[] OutlineColorNames =
        {
            "Gray (Default)", "Charcoal", "Silver", "White", "Match Accent",
            "Neon Yellow", "Cyan", "Lime", "Purple", "Red", "Rainbow"
        };
        public static readonly string[] OutlineThicknessNames = { "Thin (1.0px)", "Normal (1.6px)", "Bold (2.4px)" };
        public static readonly string[] CornerRadiusLabels = { "Subtle (8px)", "Standard (16px)", "Extra Round (24px)" };
        public static readonly string[] BackdropBlurLabels = { "Off (Sharp)", "Soft", "Frosted", "Dreamy", "Heavy" };
        public static readonly string[] TextSizeLabels = { "Compact", "Normal", "Large" };
        public static readonly string[] MenuSizeNames = { "Small", "Normal", "Large" };
        public static readonly string[] MenuMountNames = { "Floating Locked", "Head Follow", "Left Wrist", "Right Wrist" };
        public static readonly string[] ArcCurveLabels = { "Flat (0 deg)", "Curved (22 deg)", "Steep (30 deg)", "Gentle (14 deg)" };
        public static readonly float[] ArcCurveAngles = { 0f, 22f, 30f, 14f };
        public static readonly string[] VoiceFilterLabels = { "Normal", "Deep Bass", "Radio / Walkie", "Robot", "Helium / Chipmunk", "Echo Hall" };
        public static readonly string[] BridgeSlopeLabels = { "Flat Bridge", "Gentle Stairs", "Steep Stairs" };
        public static readonly float[] BridgeSlopeValues = { 0f, 0.28f, 0.48f };
        public static readonly string[] BipedalGaitLabels = { "Walk", "Jog", "Sprint", "Stomp", "Crouch", "Sit", "Jump Hop" };
        public static readonly string[] WeatherLabels = { "Clear", "Rain", "Snow", "Lightning Storm", "Blood Moon", "Synthwave Grid" };
        public static readonly string[] HoldableScaleLabels = { "0.5x", "0.75x", "1.0x (Default)", "1.5x", "2.0x", "2.5x", "3.0x" };
        public static readonly float[] HoldableScaleValues = { 0.5f, 0.75f, 1.0f, 1.5f, 2.0f, 2.5f, 3.0f };
        public static readonly string[] HoldableSpinLabels = { "Off", "Idle Spin", "Fast Spin", "Orbit Hand" };
        public static readonly string[] ClickSoundNames = { "Wood (66)", "Metal (18)", "Crystal (213)", "Ding (244)", "Bass (68)", "Squeak (84)", "Silent" };
        public static readonly int[] ClickSoundIds = { 66, 18, 213, 244, 68, 84, 0 };
        public static readonly string[] QuickPresetNames = { "Yellow Classic", "Cyber Wrist", "Stream Cyan", "Midnight Compact" };
        public static readonly int[] BotRateValues = { 20, 30, 45, 60, 72, 90, 120, 144 };
        public static readonly string[] BotRateNames = { "20 Hz", "30 Hz", "45 Hz", "60 Hz", "72 Hz", "90 Hz", "120 Hz", "144 Hz (Max)" };
        public static readonly string[] BotColorPresetNames =
        {
            "Yellow", "Gold", "Red", "Orange", "Lime", "Cyan", "Blue", "Purple", "Pink", "White", "Black"
        };
        public static readonly Color[] BotColorPresetValues =
        {
            new Color(1.00f, 1.00f, 0.00f, 1f),
            new Color(1.00f, 0.78f, 0.08f, 1f),
            new Color(1.00f, 0.14f, 0.14f, 1f),
            new Color(1.00f, 0.50f, 0.05f, 1f),
            new Color(0.28f, 1.00f, 0.25f, 1f),
            new Color(0.05f, 0.90f, 1.00f, 1f),
            new Color(0.14f, 0.44f, 1.00f, 1f),
            new Color(0.72f, 0.28f, 1.00f, 1f),
            new Color(1.00f, 0.22f, 0.68f, 1f),
            new Color(0.96f, 0.96f, 0.98f, 1f),
            new Color(0.08f, 0.08f, 0.10f, 1f)
        };

        // Persistent Bot Settings
        public int BotCount = 4;
        public string BotNickname = "BananaBot";
        public int BotColorMode = 0;
        public int BotColorPresetIndex = 0;
        public float BotColorR = 1.0f;
        public float BotColorG = 1.0f;
        public float BotColorB = 0.0f;
        public bool CopyTargetName = false;
        public int BotRadius = 3;
        public int BotOrbitSpeed = 6;
        public int BotWalkSpeed = 6;
        public int BotOrbitStyle = 0;
        public float BotOrbitYOffset = 0f;
        public float BotFollowSpacing = 0.78f;
        public int BotMirrorDelayPreset = 0;
        public float BotThrowStrength = 1.5f;
        public float BotPunchStrength = 1.8f;
        public int GhostPersona = 0;
        public static readonly string[] GhostPersonaLabels = { "PBBV", "Daisy09", "Statue", "J3VU", "Banshee" };
        public static readonly float[] ThrowStrengthPresets = { 0.5f, 1.0f, 1.5f, 2.2f, 3.0f };
        public static readonly string[] ThrowStrengthLabels = { "0.5x Soft", "1.0x Normal", "1.5x Strong", "2.2x Super", "3.0x Yeet" };
        public static readonly float[] PunchStrengthPresets = { 0.75f, 1.25f, 1.8f, 2.8f, 4.5f, 7.0f, 10.0f };
        public static readonly string[] PunchStrengthLabels = { "0.75x Soft", "1.25x Normal", "1.8x Strong", "2.8x Super", "4.5x Mega", "7.0x Ultra", "10.0x Max" };
        public float BotRainbowSpeed = 1.0f;
        public int ProjectileColorMode = 2; // 0=Match Bot, 1=Custom RGB, 2=Rainbow,...
        public float ProjectileColorR = 1.0f;
        public float ProjectileColorG = 0.85f;
        public float ProjectileColorB = 0.1f;
        public int EmoteVolume = 5;
        public bool EmoteAudio = true;
        public bool RadarEnabled = false;
        public int RadarRangeIdx = 1;
        // VR Quick-Gesture Shortcuts
        public bool VrGesturesEnabled = false;
        // Live Audio Visualizer Ring
        public int VisualizerMode = 0; // 0=Off, 1=Classic Bounce, 2=Visualizer Ring
        public int VisualizerStrength = 3; // 1..5
        // Menu PiP Target / Bot Camera
        public int PipCameraMode = 0; // 0=Off, 1=Target Player POV, 2=Lead Bot (#0) POV, 3=Aerial Orbit Cam
        public bool AiListenEnabled = false;
        public int AiListenMode = 0;
        public int AiPersona = 0;
        public List<string> AiAllowedSpeakers = new List<string>();
        public bool AiVoiceCommands = true;
        public bool TtsWaitForTarget = true;
        public bool AiWarningAccepted = false;
        public bool AiLoggingGuiEnabled = false;
        public bool AiWorldDebugOverlay = true;
        public string AiLocalModelName = "";
        public bool AiRequireWakeWord = false;
        public bool MiniHudEnabled = true;
        public string CustomThemeName = "My Theme";
        public float CustomSurfaceR = 0.140f;
        public float CustomSurfaceG = 0.122f;
        public float CustomSurfaceB = 0.198f;
        public float CustomCardR = 0.200f;
        public float CustomCardG = 0.180f;
        public float CustomCardB = 0.265f;
        public float CustomTextR = 0.950f;
        public float CustomTextG = 0.940f;
        public float CustomTextB = 0.970f;
        public float LineUpSpacing = 0.58f;
        public int FormationIndex = 0;

        // Persistent Admin Console Preferences
        public int AdminGunModelIndex = 0;
        public bool DualWieldAdminGuns = false;
        public bool AdminSwordTrailFx = true;
        public bool AdminHammerSlam = true;
        public int AdminGunHitAction = 1;
        public int AdminMeleeHitAction = 1;
        public static readonly string[] AdminGunHitActionLabels = { "Visual Only", "Kick Menu User", "Close Menu User Game", "Lock User Menu" };
        public static readonly string[] AdminMeleeHitActionLabels = { "Launch / Visual Only", "Kick Menu User", "Close Menu User Game", "Lock User Menu" };
        public bool AdminScaleHotkey = true;
        public int SelectedAdminPropIndex = 0;
        public bool HideAdminCrown = false;
        public int AdminBadgeIconIndex = 0;
        public bool AdminCosmetxEnabled = false;
        public int EquippedAdminItemIndex = 0;
        public bool AdminItemLeftHand = false;
        public int AdminHoldableScaleIndex = 2;
        public int AdminHoldableSpinMode = 0;
        public float GetAdminHoldableScale() => HoldableScaleValues[Mathf.Clamp(AdminHoldableScaleIndex, 0, HoldableScaleValues.Length - 1)];
        public string AdminNotifyText = "Hello from Super Admin";

        public void ApplyBotColorPreset(int idx)
        {
            int ci = ((idx % BotColorPresetValues.Length) + BotColorPresetValues.Length) % BotColorPresetValues.Length;
            BotColorPresetIndex = ci;
            Color c = BotColorPresetValues[ci];
            BotColorR = c.r;
            BotColorG = c.g;
            BotColorB = c.b;
        }

        public Color GetCustomBotColor() =>
            new Color(Mathf.Clamp01(BotColorR), Mathf.Clamp01(BotColorG), Mathf.Clamp01(BotColorB), 1f);

        public int ThemeIndex = 0;
        public int PanelOpacityIndex = 0;
        public int BorderColorIndex = 0;
        public bool UseCustomAccentColor = false;
        public float CustomAccentR = 0.95f;
        public float CustomAccentG = 0.78f;
        public float CustomAccentB = 0.18f;
        public int TextColorIndex = 0;
        public int BgColorIndex = 0;
        public int GunColorIndex = 0;
        public bool UseCustomGunColor = false;
        public float CustomGunR = 0.95f;
        public float CustomGunG = 0.78f;
        public float CustomGunB = 0.18f;
        public int GunLineStyle = 0;
        public int GunPointerShape = 0;
        public bool SwapGunHand = false;
        public int CornerStyle = 0;
        public int BorderThickness = 1;
        public bool WindowOutlineEnabled = true;
        public int OutlineColorIndex = 0; // 0 = Gray (Default)
        public bool UseCustomOutlineColor = false;
        public float CustomOutlineR = 0.56f;
        public float CustomOutlineG = 0.55f;
        public float CustomOutlineB = 0.60f;
        public int OutlineThicknessIndex = 1; // 1 = Normal (1.6px)
        public bool RoundedCorners = true;
        public int CornerRadiusPreset = 1; // 1 = Standard (16px)
        public int TextSizeIndex = 1; // 1 = Normal
        public bool AccentPulseEnabled = false;
        public float BackgroundOpacity = 0.88f;
        public bool BackdropEnabled = false;
        public string BackdropFileName = "";
        public float BackdropOpacity = 0.45f;
        public float BackdropDim = 0.40f;
        public int BackdropBlur = 1;
        public bool BackdropOnWings = true;
        public bool DiscordBotCamSync = false;

        public Color GetBackdropTint()
        {
            float dimMul = Mathf.Clamp01(1f - Mathf.Clamp(BackdropDim, 0f, 0.85f));
            float alpha = Mathf.Clamp01(Mathf.Clamp(BackdropOpacity, 0.05f, 1.0f) * GetPanelAlpha());
            return new Color(dimMul, dimMul, dimMul, alpha);
        }
        public bool VrHapticsEnabled = true;
        public int MenuSizeIndex = 1;
        public int MenuMountMode = 0;
        public int ClickSoundIndex = 0;
        public int BotUpdateRateHz = 60;
        public bool FollowHead = false;
        public bool ShowPinMarkers = true;
        public bool Animated3DGun = true;
        public bool QuickWheelEnabled = true;
        public bool PcEmoteWheelEnabled = true;
        public int EmoteWheelTargetMode = 0; // 0=Auto, 1=Bots Only, 2=Me + My Legs, 3=Local Solo
        public static readonly string[] EmoteWheelTargetLabels =
        {
            "Auto (VR/WalkSim/Bots)",
            "Bots Only",
            "Me + My Legs (Full-Body)",
            "Local Solo (Fortnite)"
        };

        // Persistent Mod-Check Spoofs & Profile/Stats Spoofs
        public bool CleanVanillaPropsGuard = false;
        public List<string> SelectedModKeys = new List<string>();
        public List<string> CustomTypedModKeys = new List<string>();
        public bool AllModsShowcaseOn = false;
        public bool BotSyncModTags = false;
        public int BotPlatformIndex = 0;
        public bool LobbyModInspectorOn = true;
        public int LocalPlatformIndex = 0;
        public bool LocalRankedBadgeOn = false;
        public int LocalRankedTier = 17;
        public int LocalRankedElo = 4000;
        public bool CustomFpsEnabled = false;
        public int CustomFpsValue = 90;
        public bool CustomTargetFpsEnabled = false;
        public int CustomTargetFpsValue = 90;
        public bool CustomPingEnabled = false;
        public int CustomPingValue = 32;
        public bool SpazStatsEnabled = false;
        public bool BotCustomStatsSync = false;

        // Persistent Wireframe ESP & Minecraft Nametags
        public bool WireframeEspEnabled = false;
        public bool WireframeEspSelf = false;
        public bool MinecraftNametagsEnabled = false;
        public bool NametagShowMods = true;
        public bool NametagShowFpsPing = true;
        public bool NametagShowColorCode = true;
        public bool NametagShowSelf = false;
        public bool NametagThroughWalls = true;

        // Persistent Overhead Symbols, Rare Badges, Room HUD & Extra ESP
        public bool OverheadModSymbolsEnabled = true;
        public bool OverheadModSymbolsShowSelf = false;
        public bool OfficialGtBadgesEnabled = true;
        public bool OfficialGtBadgeJoinToast = true;
        public bool FlaggedModJoinToast = true;
        public bool RoomSummaryHudEnabled = false;
        public bool BoxEspEnabled = false;
        public bool TracersEspEnabled = false;
        public bool SkeletonEspEnabled = false;
        public bool GamesenseRingsEnabled = false;
        public bool GhostReactorEspEnabled = false;

        // Persistent custom Nametag Customizer
        public int NametagStylePreset = 0; // 0=custom Dark Glass, 1=Classic Minecraft, 2=Minimal Floating, 3=Compact Pill
        public int NametagAccentMode = 0;  // 0=custom Lavender, 1=Player Fur RGB, 2=Infection Status, 3=Rainbow, 4=Neon Yellow
        public float NametagScale = 1.0f;
        public float NametagHeightOffset = 0.56f;
        public float NametagBgOpacity = 0.82f;
        public bool NametagShowPlatform = true;
        public bool NametagShowDistance = true;
        public bool NametagShowBadges = true;
        public bool NametagShowAccentBar = true;
        public bool NametagDynamicScale = true;

        // Persistent custom Visual Mods Suite
        public bool VisualArrayListEnabled = false;
        public bool VisualArrayListLowercase = true;
        public bool VisualArrayListRightSide = false;
        public bool VisualWatermarkEnabled = false;
        public bool VisualChamsEnabled = false;
        public int VisualChamsColorMode = 0; // 0=Tag Status, 1=Player Fur RGB, 2=custom Lavender, 3=Rainbow
        public bool VisualCornerBoxEspEnabled = false;
        public bool VisualHandTrailsEnabled = false;
        public bool VisualHandTrailsAllPlayers = false;
        public int VisualHandTrailsColorMode = 0; // 0=custom Lavender, 1=Rainbow, 2=Player Fur RGB, 3=Neon Cyan
        public int VisualWorldTheme = 0; // 0=Default, 1=custom Midnight, 2=Night Mode, 3=Sunset Neon, 4=Fullbright, 5=Rainbow Ambient
        public bool VisualNoFog = false;
        public bool VisualFullbright = false;
        public bool VisualFootstepParticles = false;
        public bool VisualPcFovEnabled = false;
        public float VisualPcFov = 80f;
        public bool VisualThirdPersonCamEnabled = false;
        public float VisualThirdPersonDist = 2.6f;
        public int VisualCrosshairMode = 0; // 0=Off, 1=custom Dot, 2=Crisp Cross, 3=Dynamic Ring
        public bool VisualTargetHudEnabled = false;
        public bool VisualMiniRadarEnabled = false;

        // Persistent Console User Tracers, Nametags, Auto-Scan & Sky Beacons
        public bool MenuUserTracers = false;
        public bool MenuUserNametags = false;
        public bool AutoScanConsoleUsers = true;
        public bool ConsoleUserBeaconsEnabled = true;
        public bool ShowSpawnPreviewGhosts = true;
        public bool ShowLeftPlayersWing = true;
        public bool ShowRightPopoutWindow = true;
        public int RightPopoutTab = 5;
        public bool RightPopoutPinned = false;
        public int ArcCurvePresetIndex = 1;
        public int VoiceFilterMode = 0;
        public float BridgeSlope = 0.28f;
        public int BipedalGait = 0;
        public float LegHeadPosX = 0.00f;
        public float LegHeadPosY = -0.18f;
        public float LegHeadPosZ = 0.02f;
        public float LegHeadRotX = 165f;
        public float LegHeadRotY = 95f;
        public float LegHeadRotZ = -5f;
        public float LegTorsoGap = 0.34f;
        public float LegKneeBend = 0.00f;
        public float MainRigSyncBufferMs = 0f;
        public bool NemesisPuppetRide = false;
        public bool PuppetMechMode = false;
        public float TagAuraRadius = 4.5f;
        public bool TagNeverMe = true;
        public string HoloBannerText = "";
        public bool HoloBannerOnBots = false;
        public string ActiveProfileName = "Default";
        public List<Vector3> CustomFormationOffsets = new List<Vector3>();
        public string ConsoleServerUrl = "https://0xb4n4n4.org/gt-console/serverdata";
        public string BotEnginePath = "";
        public bool AutoLaunchBotEngine = true;
        public List<string> FavoriteIds = new List<string>();
        public List<string> CustomKeybinds = new List<string>();
        public List<ScenePreset> ScenePresets = new List<ScenePreset>();

        // Persistent Bot Modes, Movement, Bees, Tag, Poses, Physics & Soundboard
        public int BotMode = 5;
        public int TargetMode = 0;
        public int FormationControlMode = 0;
        public bool FormationColorTheme = false;
        public bool OrbitAutoDance = false;
        public float EmoteSpeed = 1.0f;
        public int BeeStyle = 0;
        public int BeeTeleportDelayIdx = 3;
        public int BeeTeleportHeightIdx = 2;
        public bool BeeSyncAll = false;
        public bool BeeIncludeMe = false;
        public int GhostBlinkSpeedIdx = 2;
        public int SkyShapeMode = 1;
        public int TourStopIndex = 0;
        public int AiConvoMode = 0;
        public int AiConvoTopic = 0;
        public int AiHandShapeMode = 0;
        public bool FreezeBots = false;
        public bool CopyMovement = false;
        public float CopyDelaySeconds = 0.0f;
        public float CopyStepSeconds = 0.25f;
        public bool CopyStagger = true;
        public bool GrabBots = true;
        public bool GrabHands = true;
        public bool GrabHead = true;
        public bool AllowOthersGrab = true;
        public bool ThrowPhysics = true;
        public bool GravityEnabled = true;
        public float GravityScale = 1.0f;
        public float BarkFlySpeed = 12f;
        public int BodyPoseMode = 0;
        public int HeadPoseMode = 0;
        public float HeadPitch = 0f;
        public float HeadYaw = 0f;
        public float HeadRoll = 0f;
        public int BodySpinSpeed = 8;
        public int HeadSpinSpeed = 12;
        public int RigPosePreset = 0;
        public int HandGesture = 0;
        public int OwlStareMode = 0;
        public int RigFxMode = 0;
        public int FlipStyle = 0;
        public bool RigRecStagger = true;
        public bool TagAll = false;
        public bool TagAura = false;
        public bool TagTarget = false;
        public bool FlickTag = false;
        public bool AutoInfectBots = false;
        public bool BetaEmoteWaveDelay = false;
        public bool BetaMirrorDancers = false;
        public bool BetaFreezeFrame = false;
        public bool DjAutoDance = false;
        public bool PcAudioLoopback = false;
        public bool SoundboardLoop = false;
        public bool SoundboardOverlap = false;
        public float SoundboardVolume = 1.0f;
        public float SoundboardSpeed = 1.0f;

        // Persistent Bot & Local Unmodded-Visible FX, Train Shrink, Native Size & Blocks Size
        public bool BotTrainShrink = false;
        public bool LocalTrainShrink = false;
        public bool BotTrainVanillaKeepSmall = false;
        public bool LocalTrainVanillaKeepSmall = false;
        public int BotHoverboardMode = 0;
        public int BotBraceletMode = 0;
        public bool BotBraceletLeft = false;
        public bool BotBuilderWatch = false;
        public int BotMonkeFaceMode = 0;
        public bool BotExpressiveIk = false;
        public int BotSnowballMode = 0;
        public bool BotStealthAutoFire = false;
        public bool BotSnowballAimTarget = true;
        public bool BotAutoSplash = false;
        public bool BotAutoSparkle = false;
        public bool BotSparkleLoop = false;
        public bool BotHighFiveFx = false;
        public int BotHandTapFxMode = 0;
        public bool BotGeodeFx = false;
        public int BotSnowBurstFx = 0;
        public bool BotSplashAura = false;
        public bool BotGtfxShow = false;
        public int BotFootstepTrailMode = 0;
        public bool BotWaterWalkTrail = false;
        public bool BotBeatSyncFx = false;
        public bool BotHoverboardRampDrop = false;
        public bool BotEmoteFreeze = false;
        public int BotStatusParticleAura = 0;
        public bool BotGoldWaveChoreo = false;
        public bool BotQuestChimeLoop = false;
        public bool LocalCauldronLoop = false;
        public int BotSelfInstrRiffMode = 0;
        public int LocalSelfInstrRiffMode = 0;
        public int BotHandTapBeatboxMode = 0;
        public int LocalHandTapBeatboxMode = 0;
        public bool BotStiltTapSparkles = false;
        public bool LocalStiltTapSparkles = false;
        public bool LocalVStumpVfxLoop = false;
        public bool LocalKioskVfxLoop = false;
        public bool LocalMaterialCyclerFlash = false;
        public bool BotNonCosmHandFlash = false;
        public bool LocalNonCosmHandFlash = false;
        public bool LocalSodaBubbleLoop = false;
        public bool LocalCrystalPulseLoop = false;
        public bool LocalFlagCycleLoop = false;
        public bool BotRainbowImpactBurst = false;
        public bool LocalRainbowImpactBurst = false;
        public float LocalNativeSize = 1.0f;
        public bool LocalSizeChangerControls = false;
        public bool SizeChangerAlsoScaleBots = false;
        public float BotNativeSize = 1.0f;
        public bool BotNativeSizeEnabled = false;
        public int BotScalePulseMode = 0;
        public bool LocalPlayerEffectWaveLoop = false;
        public bool LocalRopeOrchestraLoop = false;
        public bool LocalRopeSuperBoost = false;
        public bool LocalGiantSnowballs = false;
        public bool LocalSubCosmeticCycleLoop = false;
        public bool BotSubCosmeticCycle = false;
        public int LocalBlocksSizeMode = 0;
        public int BotBlocksSizeMode = 0;
        public bool LocalMapEffectsLoop = false;
        public bool LocalBalloonPopLoop = false;
        public bool LocalRcBumperLoop = false;
        public bool LocalGhostLabDoorsLoop = false;
        public int LocalBlocksPaintMode = 0;
        public int LocalHoverboardMode = 0;
        public int LocalBraceletMode = 0;
        public bool LocalBraceletLeft = false;
        public bool LocalBuilderWatch = false;
        public int LocalMonkeFaceMode = 0;
        public int LocalSnowballMode = 0;
        public bool LocalRapidSnowball = false;
        public int SnowballFireRate = 1;
        public float SnowballSpeed = 18f;
        public bool LocalAutoSplash = false;
        public bool LocalSparkleLoop = false;
        public int LocalHandTapFxMode = 0;
        public bool LocalGeodeFx = false;
        public bool LocalSnowBurstFx = false;
        public bool LocalSplashAura = false;
        public bool LocalGtfxShow = false;
        public int BotQuestScoreMode = 0;
        public int LocalQuestScoreMode = 0;
        public int BotRankedBadgeMode = 0;
        public int LocalRankedBadgeMode = 0;
        public bool LocalSnowBurstGun = false;
        public int LocalCrittersFxMode = 0;
        public bool LocalCrittersFxLoop = false;

        // Persistent Rig Modifiers (BotBridgeClient.RigModifiers.cs)
        public int GiantHandSide = 0;
        public float GiantHandScale = 1.0f;
        public float GiantHandHeight = 2.4f;
        public int ScannedSizePresetIndex = 0;
        public bool LocalScannedSizeEnabled = false;
        public bool BotScannedSizeEnabled = false;
        public bool SizeReactiveMovement = false;
        public int BotScaleOrchestraMode = 0;
        public int LocalGravityMode = 0;
        public int LocalSlipMode = 0;
        public bool BubbleGumLoop = false;
        public bool HandEffectsStickyLoop = false;
        public bool ParachuteBalloonLoop = false;
        public bool PropHuntMirrorLoop = false;

        // Persistent World Stage FX (BotBridgeClient.WorldStageFx.cs)
        public bool PaperPlaneSquadLoop = false;
        public bool ArtilleryBarrageLoop = false;
        public bool PhotoBoothLoop = false;
        public bool LckCameraDirectorOn = false;
        public bool ArcadeCabinetLoop = false;
        public bool GrFlashStrobeLoop = false;
        public bool GrLanternLoop = false;
        public bool GrShieldLoop = false;
        public bool SiGadgetShowLoop = false;
        public bool SpinnerTurboLoop = false;
        public bool MetroSpotlightLoop = false;
        public bool BubbleCloudLoop = false;
        public bool PartyWizardLoop = false;
        public int WearableLightshowMode = 0;
        public int JamBandMode = 0;
        public bool ToyCarFleetLoop = false;
        public bool FishingFlockLoop = false;
        public bool InsectSwarmLoop = false;
        public bool KitePinwheelLoop = false;
        public bool ShoppingCartLoop = false;
        public bool XRaySkeletonOn = false;
        public int XRayMaterialIndex = 0;
        public bool GhostPalLoop = false;
        public bool BatteryCrankLoop = false;
        public bool IdCardScannerLoop = false;
        public bool DashYoyoLoop = false;
        public bool AtmKioskSparkleLoop = false;
        public bool FlagCauldronLoop = false;
        public bool VotingCardLoop = false;
        public bool FingerFlagLoop = false;
        public bool WorldClockLoop = false;

        // Persistent Legs & WalkSim (BananaLegsWalkSim.cs)
        public bool LegsNotArmsEnabled = false;
        public bool WalkSimLegsEnabled = false;
        public bool BotLegsWalkSimEnabled = false;
        public bool PuppetWalkSimEnabled = false;
        public bool QuickRoomJoinExistingOnly = true;
        public int WalkSimSpeedPresetIndex = 1;
        public bool WalkSimFootstepSfx = true;
        public bool SpiderWallClimb = false;
        public bool SpiderSkitterSfx = true;
        public bool QuestFullBodyLegs = false;
        public int QuestFullBodySource = 0;
        public bool QuestFullBodyFloorClamp = true;
        public bool QuestFullBodyVrChatMove = true;
        public float QuestFullBodyHipOffset = 0.00f;
        public bool QuestFbtCalSaved = false;
        public string QuestFbtCalSource = "";
        public int QuestFbtCalTrackerCount = 0;
        public float QuestFbtCalUserHeight = 1.65f;
        public float QuestFbtCalArmSpan = 1.65f;
        public float QuestFbtCalRawFloorY = 0.08f;
        public float QuestFbtCalRawHipAboveFloor = 0.85f;
        public float QuestFbtCalRawHeadToHipY = 0.72f;
        public Quaternion QuestFbtCalChestRot = Quaternion.identity;
        public Quaternion QuestFbtCalHipRot = Quaternion.identity;
        public Quaternion QuestFbtCalLFootRot = Quaternion.identity;
        public Quaternion QuestFbtCalRFootRot = Quaternion.identity;
        public string QuestFbtCalHipId = "";
        public string QuestFbtCalLFootId = "";
        public string QuestFbtCalRFootId = "";
        public string QuestFbtCalLKneeId = "";
        public string QuestFbtCalRKneeId = "";
        public string QuestFbtCalChestId = "";
        public string QuestFbtCalLElbowId = "";
        public string QuestFbtCalRElbowId = "";
        public bool QuickRoomJoinHud = true;
        public bool LeggedEmotesAnchorAtSpawn = false;
        public bool LocalPlayerEmote = false;
        public bool EmoteMedleyLoop = false;
        public bool NoliStarEnabled = false;
        public bool NoliStarSilent = false;
        public bool DualConsoleCompatEnabled = true;
        public bool HideLocalHeadInFirstPerson = true;
        public bool DisableAutoConnectOnLaunch = false;

        // Persistent Admin & Console Toggles (BananaConsole.cs)
        public bool AdminHandLaser = false;
        public bool AdminHandLaserKick = false;
        public bool AdminHandLaserCloseGame = false;
        public bool AdminRainbowBeam = false;
        public bool LightningAura = false;
        public bool LightningAuraKick = false;
        public bool LightningAuraCloseGame = false;
        public bool AdminWeaponSwingKick = false;
        public bool AdminWeaponSwingCloseGame = false;
        public bool OrbitAllMenuUsers = false;
        public bool FlyAllMenuUsers = false;
        public bool SyncNetworkScale = false;
        public float AdminNetworkScale = 1.0f;
        public bool AdminJetpack = false;
        public bool AdminGlobalSpatialVoice = false;
        public int AdminMaterialIndex = 0;
        public int SelectedFlashTrailIndex = 0;
        public int SelectedAdminAudioIndex = 0;
        public int SelectedAdminVideoIndex = 0;
        public int SelectedTravisVariantIndex = 0;
        public int SelectedConcertSongIndex = 0;
        public int SelectedRepoEventIndex = 0;
        public int CrossMenuTargetFilter = 0;
        public int CrossMenuScaleIndex = 2;
        public int CrossMenuWeatherIndex = 0;
        public int CrossMenuTimeIndex = 1;
        public int CrossMenuFogIndex = 0;
        public int CrossMenuMaterialIndex = 0;
        public int CrossMenuAssetPresetIndex = 0;
        public int CrossMenuAssetAnchorIndex = 0;
        public string CrossMenuCustomAssetSpec = "";
        public int CrossMenuAssetScaleIndex = 1;
        public string CrossMenuSoundName = "Notif Sound.MP3";
        public bool JwHideWorld = true;
        public bool JwPlayerWings = true;
        public bool JwLowGravity = true;
        public float JwVolume = 0.9f;
        public float JwStageDistance = 52f;
        public float JwScale = 22f;

        // Persistent Gun State (YellowGunLib.cs)
        public int ActiveGunMode = 0;

        public void EnsureDefaultPresets()
        {
            if (ScenePresets == null) ScenePresets = new List<ScenePreset>();
            if (ScenePresets.Count == 0)
            {
                ScenePresets.Add(new ScenePreset { Name = "Helicopter Show", Mode = 15, ControlMode = 0, OrbitYOffset = 1.0f, Radius = 4, Emote = -1, ColorMode = 0 });
                ScenePresets.Add(new ScenePreset { Name = "Giant Mech Parade", Mode = 17, ControlMode = 0, OrbitYOffset = 0f, Radius = 3, Emote = -1, ColorMode = 0 });
                ScenePresets.Add(new ScenePreset { Name = "Party Bus Ride", Mode = 62, ControlMode = 0, OrbitYOffset = 0f, Radius = 3, Emote = -1, ColorMode = 1, CustomColorR = 1f, CustomColorG = 0.25f, CustomColorB = 0.7f });
                ScenePresets.Add(new ScenePreset { Name = "AI Dance Party", Mode = 30, ControlMode = 0, OrbitYOffset = 0f, Radius = 3, Emote = 14, ColorMode = 3, AiListenEnabled = true, AiListenMode = 0, Visualizer = 2, VisualizerStrength = 3 });
                ScenePresets.Add(new ScenePreset { Name = "Audio Visualizer Ring", Mode = 2, ControlMode = 0, OrbitYOffset = 0.3f, Radius = 3, Emote = 14, ColorMode = 3, Visualizer = 2, VisualizerStrength = 4 });
                ScenePresets.Add(new ScenePreset { Name = "Shadow Clone Squad", Mode = 6, ControlMode = 0, OrbitYOffset = 0f, Radius = 2, Emote = -1, ColorMode = 4 });
            }
        }

        public static readonly Color NeonYellow = new Color(0.95f, 0.78f, 0.18f, 1f);
        public static readonly Color CyberGold = new Color(1.00f, 0.78f, 0.08f, 1f);
        public static readonly Color ToxicLime = new Color(0.28f, 1.00f, 0.25f, 1f);
        public static readonly Color ElectricCyan = new Color(0.05f, 0.90f, 1.00f, 1f);
        public static readonly Color HotPink = new Color(1.00f, 0.20f, 0.65f, 1f);
        public static readonly Color CrimsonRed = new Color(1.00f, 0.20f, 0.20f, 1f);
        public static readonly Color NeonPurple = new Color(0.72f, 0.28f, 1.00f, 1f);
        public static readonly Color NeonOrange = new Color(1.00f, 0.55f, 0.05f, 1f);

        private static Color RainbowColor(float offset = 0f) =>
            Color.HSVToRGB(Mathf.Repeat(Time.time * 0.28f + offset, 1f), 0.95f, 1f);

        public void ApplyThemePreset(int idx)
        {
            ThemeIndex = ((idx % ThemeNames.Length) + ThemeNames.Length) % ThemeNames.Length;
            UseCustomAccentColor = false;
            UseCustomGunColor = false;
            switch (ThemeIndex)
            {
                case 0: // Frosted Glass background with Neon Yellow clicked/active hue & outlines
                    PanelOpacityIndex = 0; BgColorIndex = 0; BorderColorIndex = 0; TextColorIndex = 2; GunColorIndex = 0;
                    break;
                case 1: // Neon Yellow
                    PanelOpacityIndex = 3; BgColorIndex = 0; BorderColorIndex = 0; TextColorIndex = 0; GunColorIndex = 0;
                    break;
                case 2: // Cyber Gold
                    PanelOpacityIndex = 3; BgColorIndex = 2; BorderColorIndex = 1; TextColorIndex = 1; GunColorIndex = 1;
                    break;
                case 3: // Toxic Lime
                    PanelOpacityIndex = 3; BgColorIndex = 0; BorderColorIndex = 4; TextColorIndex = 4; GunColorIndex = 3;
                    break;
                case 4: // Electric Cyan
                    PanelOpacityIndex = 3; BgColorIndex = 4; BorderColorIndex = 3; TextColorIndex = 3; GunColorIndex = 2;
                    break;
                case 5: // Hot Pink
                    PanelOpacityIndex = 3; BgColorIndex = 2; BorderColorIndex = 6; TextColorIndex = 5; GunColorIndex = 5;
                    break;
                case 6: // Crimson Red
                    PanelOpacityIndex = 3; BgColorIndex = 3; BorderColorIndex = 7; TextColorIndex = 2; GunColorIndex = 4;
                    break;
                case 7: // Clean White
                    PanelOpacityIndex = 3; BgColorIndex = 0; BorderColorIndex = 2; TextColorIndex = 2; GunColorIndex = 6;
                    break;
                case 8: // Midnight Purple
                    PanelOpacityIndex = 2; BgColorIndex = 3; BorderColorIndex = 8; TextColorIndex = 2; GunColorIndex = 7;
                    break;
                case 9: // Polished Granite (warm terracotta stone + sand gold)
                    PanelOpacityIndex = 2; BgColorIndex = 0; BorderColorIndex = 1; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.96f; CustomAccentG = 0.80f; CustomAccentB = 0.41f;
                    UseCustomGunColor = true; CustomGunR = 0.96f; CustomGunG = 0.80f; CustomGunB = 0.41f;
                    break;
                case 10: // Polished Deepslate (layered dark basalt + diamond teal)
                    PanelOpacityIndex = 2; BgColorIndex = 2; BorderColorIndex = 3; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.35f; CustomAccentG = 0.85f; CustomAccentB = 0.80f;
                    UseCustomGunColor = true; CustomGunR = 0.35f; CustomGunG = 0.85f; CustomGunB = 0.80f;
                    break;
                case 11: // Polished Andesite (cool matte stone + banana gold)
                    PanelOpacityIndex = 2; BgColorIndex = 1; BorderColorIndex = 0; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.95f; CustomAccentG = 0.78f; CustomAccentB = 0.18f;
                    UseCustomGunColor = true; CustomGunR = 0.95f; CustomGunG = 0.78f; CustomGunB = 0.18f;
                    break;
                case 12: // Polished Blackstone (volcanic dark + gilded gold)
                    PanelOpacityIndex = 2; BgColorIndex = 3; BorderColorIndex = 1; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.95f; CustomAccentG = 0.77f; CustomAccentB = 0.24f;
                    UseCustomGunColor = true; CustomGunR = 0.95f; CustomGunG = 0.77f; CustomGunB = 0.24f;
                    break;
                case 13: // Smooth Quartz (light ivory marble + deep amber-gold)
                    PanelOpacityIndex = 2; BgColorIndex = 1; BorderColorIndex = 1; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.71f; CustomAccentG = 0.49f; CustomAccentB = 0.05f;
                    UseCustomGunColor = true; CustomGunR = 0.71f; CustomGunG = 0.49f; CustomGunB = 0.05f;
                    break;
                case 14: // Spruce Planks (warm timber + lantern gold)
                    PanelOpacityIndex = 2; BgColorIndex = 2; BorderColorIndex = 1; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.96f; CustomAccentG = 0.77f; CustomAccentB = 0.31f;
                    UseCustomGunColor = true; CustomGunR = 0.96f; CustomGunG = 0.77f; CustomGunB = 0.31f;
                    break;
                case 15: // Prismarine Slate (ocean stone + sea-lantern cyan)
                    PanelOpacityIndex = 2; BgColorIndex = 4; BorderColorIndex = 3; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.39f; CustomAccentG = 0.89f; CustomAccentB = 0.83f;
                    UseCustomGunColor = true; CustomGunR = 0.39f; CustomGunG = 0.89f; CustomGunB = 0.83f;
                    break;
                case 16: // Gorilla Stump (forest bark + banana gold)
                    PanelOpacityIndex = 2; BgColorIndex = 2; BorderColorIndex = 0; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.95f; CustomAccentG = 0.78f; CustomAccentB = 0.18f;
                    UseCustomGunColor = true; CustomGunR = 0.95f; CustomGunG = 0.78f; CustomGunB = 0.18f;
                    break;
                case 17: // Smooth Sandstone (warm desert stone + terracotta gold)
                    PanelOpacityIndex = 2; BgColorIndex = 1; BorderColorIndex = 5; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.651f; CustomAccentG = 0.369f; CustomAccentB = 0.094f;
                    UseCustomGunColor = true; CustomGunR = 0.651f; CustomGunG = 0.369f; CustomGunB = 0.094f;
                    break;
                case 18: // Polished Diorite (pale quartz stone + steel blue)
                    PanelOpacityIndex = 2; BgColorIndex = 1; BorderColorIndex = 3; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.180f; CustomAccentG = 0.400f; CustomAccentB = 0.659f;
                    UseCustomGunColor = true; CustomGunR = 0.180f; CustomGunG = 0.400f; CustomGunB = 0.659f;
                    break;
                case 19: // Oxidized Copper (verdigris patina + warm copper)
                    PanelOpacityIndex = 2; BgColorIndex = 4; BorderColorIndex = 5; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.910f; CustomAccentG = 0.545f; CustomAccentB = 0.306f;
                    UseCustomGunColor = true; CustomGunR = 0.910f; CustomGunG = 0.545f; CustomGunB = 0.306f;
                    break;
                case 20: // Cherry Planks (soft sakura wood + deep rose)
                    PanelOpacityIndex = 2; BgColorIndex = 1; BorderColorIndex = 6; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.620f; CustomAccentG = 0.184f; CustomAccentB = 0.278f;
                    UseCustomGunColor = true; CustomGunR = 0.620f; CustomGunG = 0.184f; CustomGunB = 0.278f;
                    break;
                case 21: // End Stone (pale bone cream + ender violet)
                    PanelOpacityIndex = 2; BgColorIndex = 1; BorderColorIndex = 8; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.427f; CustomAccentG = 0.220f; CustomAccentB = 0.659f;
                    UseCustomGunColor = true; CustomGunR = 0.427f; CustomGunG = 0.220f; CustomGunB = 0.659f;
                    break;
                case 22: // Nether Brick (dark crimson masonry + ember gold)
                    PanelOpacityIndex = 2; BgColorIndex = 3; BorderColorIndex = 5; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.957f; CustomAccentG = 0.635f; CustomAccentB = 0.212f;
                    UseCustomGunColor = true; CustomGunR = 0.957f; CustomGunG = 0.635f; CustomGunB = 0.212f;
                    break;
                case 23: // Obsidian Gold (volcanic obsidian glass + burnished gold)
                    PanelOpacityIndex = 2; BgColorIndex = 3; BorderColorIndex = 1; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.980f; CustomAccentG = 0.812f; CustomAccentB = 0.220f;
                    UseCustomGunColor = true; CustomGunR = 0.980f; CustomGunG = 0.812f; CustomGunB = 0.220f;
                    break;
                case 24: // Netherite Ember (forged dark alloy + molten ember)
                    PanelOpacityIndex = 2; BgColorIndex = 3; BorderColorIndex = 5; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.969f; CustomAccentG = 0.455f; CustomAccentB = 0.165f;
                    UseCustomGunColor = true; CustomGunR = 0.969f; CustomGunG = 0.455f; CustomGunB = 0.165f;
                    break;
                case 25: // Prismarine Ocean (deep sea teal + aqua lantern)
                    PanelOpacityIndex = 2; BgColorIndex = 4; BorderColorIndex = 3; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.220f; CustomAccentG = 0.902f; CustomAccentB = 0.863f;
                    UseCustomGunColor = true; CustomGunR = 0.220f; CustomGunG = 0.902f; CustomGunB = 0.863f;
                    break;
                case 26: // Amethyst Crystal (royal crystal + glowing lavender)
                    PanelOpacityIndex = 2; BgColorIndex = 3; BorderColorIndex = 8; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.788f; CustomAccentG = 0.451f; CustomAccentB = 0.980f;
                    UseCustomGunColor = true; CustomGunR = 0.788f; CustomGunG = 0.451f; CustomGunB = 0.980f;
                    break;
                case 27: // Bamboo Moss (forest olive moss + bright bamboo green)
                    PanelOpacityIndex = 2; BgColorIndex = 2; BorderColorIndex = 4; TextColorIndex = 2;
                    UseCustomAccentColor = true; CustomAccentR = 0.561f; CustomAccentG = 0.882f; CustomAccentB = 0.341f;
                    UseCustomGunColor = true; CustomGunR = 0.561f; CustomGunG = 0.882f; CustomGunB = 0.341f;
                    break;
                case 28: // Custom Studio (preserves user custom RGB slots)
                    PanelOpacityIndex = 0; BgColorIndex = 0; BorderColorIndex = 0; TextColorIndex = 2;
                    break;
            }
        }

        public void ResetDefaults()
        {
            ThemeIndex = 0;
            PanelOpacityIndex = 0;
            BorderColorIndex = 0;
            UseCustomAccentColor = false;
            CustomAccentR = 0.95f;
            CustomAccentG = 0.78f;
            CustomAccentB = 0.18f;
            TextColorIndex = 0;
            BgColorIndex = 0;
            GunColorIndex = 0;
            UseCustomGunColor = false;
            CustomGunR = 0.95f;
            CustomGunG = 0.78f;
            CustomGunB = 0.18f;
            GunLineStyle = 0;
            GunPointerShape = 0;
            SwapGunHand = false;
            CornerStyle = 0;
            BorderThickness = 1;
            WindowOutlineEnabled = true;
            OutlineColorIndex = 0;
            UseCustomOutlineColor = false;
            CustomOutlineR = 0.56f;
            CustomOutlineG = 0.55f;
            CustomOutlineB = 0.60f;
            OutlineThicknessIndex = 1;
            RoundedCorners = true;
            CornerRadiusPreset = 1;
            TextSizeIndex = 1;
            AccentPulseEnabled = false;
            BackgroundOpacity = 0.88f;
            VrHapticsEnabled = true;
            MenuSizeIndex = 1;
            MenuMountMode = 0;
            ClickSoundIndex = 0;
            BotUpdateRateHz = 60;
            FollowHead = false;
            ShowPinMarkers = true;
            ShowLeftPlayersWing = true;
            ShowRightPopoutWindow = true;
            RightPopoutTab = 5;
            RightPopoutPinned = false;
            ArcCurvePresetIndex = 1;
        }

        public float GetArcCurveAngle() => ArcCurveAngles[Mathf.Clamp(ArcCurvePresetIndex, 0, ArcCurveAngles.Length - 1)];

        public bool IsOutlineRainbowAnimated => WindowOutlineEnabled && !UseCustomOutlineColor && OutlineColorIndex == 10;

        public float GetOutlineThicknessPx() => OutlineThicknessIndex switch { 0 => 1.0f, 2 => 2.4f, _ => 1.6f };

        public int ResolveRadius(int baseRadius)
        {
            if (!RoundedCorners) return 0;
            float mult = CornerRadiusPreset switch { 0 => 0.55f, 2 => 1.45f, _ => 1.0f };
            return Mathf.Clamp(Mathf.RoundToInt(baseRadius * mult), 2, 32);
        }

        public int GetTextSizeDelta() => TextSizeIndex switch { 0 => -1, 2 => 2, _ => 0 };

        public Color GetWindowOutlineColor()
        {
            if (UseCustomOutlineColor)
                return new Color(Mathf.Clamp01(CustomOutlineR), Mathf.Clamp01(CustomOutlineG), Mathf.Clamp01(CustomOutlineB), 0.88f);
            switch (OutlineColorIndex)
            {
                case 0: return new Color(0.56f, 0.55f, 0.60f, 0.82f); // Gray (Default)
                case 1: return new Color(0.28f, 0.27f, 0.32f, 0.90f); // Charcoal
                case 2: return new Color(0.76f, 0.76f, 0.80f, 0.86f); // Silver
                case 3: return new Color(0.95f, 0.95f, 0.97f, 0.88f); // White
                case 4: { Color a = GetAccentColor(); return new Color(a.r, a.g, a.b, 0.86f); } // Match Accent
                case 5: return new Color(0.95f, 0.80f, 0.16f, 0.88f); // Neon Yellow
                case 6: return new Color(0.22f, 0.86f, 0.96f, 0.88f); // Cyan
                case 7: return new Color(0.42f, 0.92f, 0.34f, 0.88f); // Lime
                case 8: return new Color(0.70f, 0.48f, 0.98f, 0.88f); // Purple
                case 9: return new Color(0.94f, 0.30f, 0.34f, 0.88f); // Red
                case 10: { Color rb = Color.HSVToRGB((Time.realtimeSinceStartup * 0.25f) % 1f, 0.85f, 1f); rb.a = 0.90f; return rb; } // Rainbow
                default: return new Color(0.56f, 0.55f, 0.60f, 0.82f);
            }
        }

        public bool IsFrostedGlassTheme => ThemeIndex == 0;
        public bool IsMaterialTheme => ThemeIndex >= 9 && ThemeIndex <= 27;
        public bool IsCustomStudioTheme => ThemeIndex == 28;
        public bool IsLightTheme
        {
            get
            {
                if (ThemeIndex == 13 || ThemeIndex == 17 || ThemeIndex == 18 || ThemeIndex == 20 || ThemeIndex == 21)
                    return true;
                if (ThemeIndex == 28)
                    return (0.299f * CustomSurfaceR + 0.587f * CustomSurfaceG + 0.114f * CustomSurfaceB) > 0.58f;
                return false;
            }
        }

        public Color GetCustomSurfaceColor() =>
            new Color(Mathf.Clamp01(CustomSurfaceR), Mathf.Clamp01(CustomSurfaceG), Mathf.Clamp01(CustomSurfaceB), 1f);

        public Color GetCustomCardColor() =>
            new Color(Mathf.Clamp01(CustomCardR), Mathf.Clamp01(CustomCardG), Mathf.Clamp01(CustomCardB), 1f);

        public Color GetCustomTextColor() =>
            new Color(Mathf.Clamp01(CustomTextR), Mathf.Clamp01(CustomTextG), Mathf.Clamp01(CustomTextB), 1f);

        public void GetThemePreviewColors(int themeIdx, out Color surface, out Color accent)
        {
            switch (themeIdx)
            {
                case 0: surface = new Color(0.140f, 0.122f, 0.198f, 1f); accent = NeonYellow; return;
                case 1: surface = new Color(0.095f, 0.104f, 0.128f, 1f); accent = NeonYellow; return;
                case 2: surface = new Color(0.068f, 0.074f, 0.090f, 1f); accent = CyberGold; return;
                case 3: surface = new Color(0.095f, 0.104f, 0.128f, 1f); accent = ToxicLime; return;
                case 4: surface = new Color(0.090f, 0.112f, 0.148f, 1f); accent = ElectricCyan; return;
                case 5: surface = new Color(0.068f, 0.074f, 0.090f, 1f); accent = HotPink; return;
                case 6: surface = new Color(0.032f, 0.035f, 0.044f, 1f); accent = CrimsonRed; return;
                case 7: surface = new Color(0.095f, 0.104f, 0.128f, 1f); accent = Color.white; return;
                case 8: surface = new Color(0.032f, 0.035f, 0.044f, 1f); accent = NeonPurple; return;
                case 9: surface = new Color(0.510f, 0.322f, 0.267f, 1f); accent = new Color(0.96f, 0.80f, 0.41f, 1f); return;
                case 10: surface = new Color(0.169f, 0.180f, 0.208f, 1f); accent = new Color(0.35f, 0.85f, 0.80f, 1f); return;
                case 11: surface = new Color(0.314f, 0.329f, 0.353f, 1f); accent = new Color(0.95f, 0.78f, 0.18f, 1f); return;
                case 12: surface = new Color(0.110f, 0.098f, 0.129f, 1f); accent = new Color(0.95f, 0.77f, 0.24f, 1f); return;
                case 13: surface = new Color(0.910f, 0.890f, 0.855f, 1f); accent = new Color(0.71f, 0.49f, 0.05f, 1f); return;
                case 14: surface = new Color(0.286f, 0.196f, 0.125f, 1f); accent = new Color(0.96f, 0.77f, 0.31f, 1f); return;
                case 15: surface = new Color(0.118f, 0.251f, 0.235f, 1f); accent = new Color(0.39f, 0.89f, 0.83f, 1f); return;
                case 16: surface = new Color(0.196f, 0.133f, 0.098f, 1f); accent = new Color(0.95f, 0.78f, 0.18f, 1f); return;
                case 17: surface = new Color(0.875f, 0.784f, 0.620f, 1f); accent = new Color(0.651f, 0.369f, 0.094f, 1f); return;
                case 18: surface = new Color(0.867f, 0.867f, 0.878f, 1f); accent = new Color(0.180f, 0.400f, 0.659f, 1f); return;
                case 19: surface = new Color(0.169f, 0.384f, 0.353f, 1f); accent = new Color(0.910f, 0.545f, 0.306f, 1f); return;
                case 20: surface = new Color(0.894f, 0.714f, 0.729f, 1f); accent = new Color(0.620f, 0.184f, 0.278f, 1f); return;
                case 21: surface = new Color(0.863f, 0.847f, 0.659f, 1f); accent = new Color(0.427f, 0.220f, 0.659f, 1f); return;
                case 22: surface = new Color(0.176f, 0.086f, 0.102f, 1f); accent = new Color(0.957f, 0.635f, 0.212f, 1f); return;
                case 23: surface = new Color(0.082f, 0.067f, 0.110f, 1f); accent = new Color(0.980f, 0.812f, 0.220f, 1f); return;
                case 24: surface = new Color(0.141f, 0.129f, 0.133f, 1f); accent = new Color(0.969f, 0.455f, 0.165f, 1f); return;
                case 25: surface = new Color(0.067f, 0.204f, 0.227f, 1f); accent = new Color(0.220f, 0.902f, 0.863f, 1f); return;
                case 26: surface = new Color(0.169f, 0.098f, 0.251f, 1f); accent = new Color(0.788f, 0.451f, 0.980f, 1f); return;
                case 27: surface = new Color(0.125f, 0.184f, 0.118f, 1f); accent = new Color(0.561f, 0.882f, 0.341f, 1f); return;
                case 28: surface = GetCustomSurfaceColor(); accent = GetAccentColor(); return;
                default: surface = new Color(0.140f, 0.122f, 0.198f, 1f); accent = NeonYellow; return;
            }
        }

        [Serializable]
        private sealed class SavedCustomThemeData
        {
            public string Name;
            public float SurfaceR, SurfaceG, SurfaceB;
            public float CardR, CardG, CardB;
            public float TextR, TextG, TextB;
            public float AccentR, AccentG, AccentB;
        }

        private static string SanitizeThemeFileName(string name)
        {
            string s = string.IsNullOrWhiteSpace(name) ? "MyTheme" : name.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }

        public bool SaveCustomTheme(string name, string baseDir)
        {
            try
            {
                string safe = SanitizeThemeFileName(name);
                string dir = Path.Combine(MenuPaths.GetMenuFolder(baseDir), "Themes");
                Directory.CreateDirectory(dir);
                Color acc = GetAccentColor();
                var data = new SavedCustomThemeData
                {
                    Name = safe,
                    SurfaceR = CustomSurfaceR, SurfaceG = CustomSurfaceG, SurfaceB = CustomSurfaceB,
                    CardR = CustomCardR, CardG = CustomCardG, CardB = CustomCardB,
                    TextR = CustomTextR, TextG = CustomTextG, TextB = CustomTextB,
                    AccentR = acc.r, AccentG = acc.g, AccentB = acc.b
                };
                File.WriteAllText(Path.Combine(dir, safe + ".json"), JsonUtility.ToJson(data, true));
                CustomThemeName = safe;
                return true;
            }
            catch { return false; }
        }

        public bool LoadCustomTheme(string name, string baseDir)
        {
            try
            {
                string safe = SanitizeThemeFileName(name);
                string path = Path.Combine(MenuPaths.GetMenuFolder(baseDir), "Themes", safe + ".json");
                if (!File.Exists(path)) return false;
                var data = JsonUtility.FromJson<SavedCustomThemeData>(File.ReadAllText(path));
                if (data == null) return false;
                CustomSurfaceR = Mathf.Clamp01(data.SurfaceR); CustomSurfaceG = Mathf.Clamp01(data.SurfaceG); CustomSurfaceB = Mathf.Clamp01(data.SurfaceB);
                CustomCardR = Mathf.Clamp01(data.CardR); CustomCardG = Mathf.Clamp01(data.CardG); CustomCardB = Mathf.Clamp01(data.CardB);
                CustomTextR = Mathf.Clamp01(data.TextR); CustomTextG = Mathf.Clamp01(data.TextG); CustomTextB = Mathf.Clamp01(data.TextB);
                UseCustomAccentColor = true;
                CustomAccentR = Mathf.Clamp01(data.AccentR); CustomAccentG = Mathf.Clamp01(data.AccentG); CustomAccentB = Mathf.Clamp01(data.AccentB);
                CustomThemeName = string.IsNullOrWhiteSpace(data.Name) ? safe : data.Name;
                ThemeIndex = 28;
                return true;
            }
            catch { return false; }
        }

        public string[] ListCustomThemeNames(string baseDir)
        {
            try
            {
                string dir = Path.Combine(MenuPaths.GetMenuFolder(baseDir), "Themes");
                if (!Directory.Exists(dir)) return Array.Empty<string>();
                string[] files = Directory.GetFiles(dir, "*.json");
                string[] names = new string[files.Length];
                for (int i = 0; i < files.Length; i++)
                    names[i] = Path.GetFileNameWithoutExtension(files[i]);
                Array.Sort(names, StringComparer.OrdinalIgnoreCase);
                return names;
            }
            catch { return Array.Empty<string>(); }
        }

        public float GetPanelAlpha() =>
            Mathf.Clamp(BackgroundOpacity > 0.01f ? BackgroundOpacity : (Mathf.Clamp(PanelOpacityIndex, 0, 3) switch
            {
                1 => 0.72f,
                2 => 0.92f,
                3 => 1.00f,
                _ => 0.87f
            }), 0.25f, 1.00f);

        public Color GetWindowImageTint() =>
            IsMaterialTheme ? new Color(1f, 1f, 1f, GetPanelAlpha()) : GetWindowFillColor();

        public Color GetAccentContrastTextColor()
        {
            Color c = GetAccentColor();
            float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            return lum > 0.52f ? new Color(0.09f, 0.08f, 0.12f, 1f) : new Color(0.97f, 0.96f, 0.98f, 1f);
        }

        public Color GetWindowFillColor()
        {
            float a = GetPanelAlpha();
            if (IsFrostedGlassTheme)
                return new Color(0.140f, 0.122f, 0.198f, a);
            switch (ThemeIndex)
            {
                case 9:  return new Color(0.510f, 0.322f, 0.267f, a); // Polished Granite
                case 10: return new Color(0.169f, 0.180f, 0.208f, a); // Polished Deepslate
                case 11: return new Color(0.314f, 0.329f, 0.353f, a); // Polished Andesite
                case 12: return new Color(0.110f, 0.098f, 0.129f, a); // Polished Blackstone
                case 13: return new Color(0.910f, 0.890f, 0.855f, a); // Smooth Quartz
                case 14: return new Color(0.286f, 0.196f, 0.125f, a); // Spruce Planks
                case 15: return new Color(0.118f, 0.251f, 0.235f, a); // Prismarine Slate
                case 16: return new Color(0.196f, 0.133f, 0.098f, a); // Gorilla Stump
                case 17: return new Color(0.875f, 0.784f, 0.620f, a); // Smooth Sandstone
                case 18: return new Color(0.867f, 0.867f, 0.878f, a); // Polished Diorite
                case 19: return new Color(0.169f, 0.384f, 0.353f, a); // Oxidized Copper
                case 20: return new Color(0.894f, 0.714f, 0.729f, a); // Cherry Planks
                case 21: return new Color(0.863f, 0.847f, 0.659f, a); // End Stone
                case 22: return new Color(0.176f, 0.086f, 0.102f, a); // Nether Brick
                case 23: return new Color(0.082f, 0.067f, 0.110f, a); // Obsidian Gold
                case 24: return new Color(0.141f, 0.129f, 0.133f, a); // Netherite Ember
                case 25: return new Color(0.067f, 0.204f, 0.227f, a); // Prismarine Ocean
                case 26: return new Color(0.169f, 0.098f, 0.251f, a); // Amethyst Crystal
                case 27: return new Color(0.125f, 0.184f, 0.118f, a); // Bamboo Moss
                case 28: return new Color(Mathf.Clamp01(CustomSurfaceR), Mathf.Clamp01(CustomSurfaceG), Mathf.Clamp01(CustomSurfaceB), a);
            }
            Color p = GetPanelBgColor();
            return new Color(p.r, p.g, p.b, a);
        }

        public Color GetRecessedBgColor()
        {
            if (IsFrostedGlassTheme)
                return new Color(0.095f, 0.085f, 0.135f, 0.88f);
            switch (ThemeIndex)
            {
                case 9:  return new Color(0.329f, 0.204f, 0.169f, 0.90f);
                case 10: return new Color(0.114f, 0.125f, 0.149f, 0.90f);
                case 11: return new Color(0.220f, 0.231f, 0.251f, 0.90f);
                case 12: return new Color(0.071f, 0.063f, 0.086f, 0.92f);
                case 13: return new Color(0.839f, 0.812f, 0.765f, 0.92f);
                case 14: return new Color(0.196f, 0.129f, 0.078f, 0.92f);
                case 15: return new Color(0.075f, 0.169f, 0.157f, 0.92f);
                case 16: return new Color(0.129f, 0.086f, 0.063f, 0.92f);
                case 17: return new Color(0.796f, 0.698f, 0.525f, 0.92f);
                case 18: return new Color(0.784f, 0.788f, 0.808f, 0.92f);
                case 19: return new Color(0.110f, 0.259f, 0.235f, 0.92f);
                case 20: return new Color(0.824f, 0.627f, 0.643f, 0.92f);
                case 21: return new Color(0.780f, 0.761f, 0.569f, 0.92f);
                case 22: return new Color(0.118f, 0.055f, 0.067f, 0.92f);
                case 23: return new Color(0.051f, 0.043f, 0.071f, 0.92f);
                case 24: return new Color(0.094f, 0.086f, 0.090f, 0.92f);
                case 25: return new Color(0.039f, 0.137f, 0.157f, 0.92f);
                case 26: return new Color(0.114f, 0.063f, 0.173f, 0.92f);
                case 27: return new Color(0.082f, 0.122f, 0.078f, 0.92f);
                case 28:
                {
                    float d = IsLightTheme ? 0.90f : 0.72f;
                    return new Color(Mathf.Clamp01(CustomSurfaceR * d), Mathf.Clamp01(CustomSurfaceG * d), Mathf.Clamp01(CustomSurfaceB * d), 0.90f);
                }
            }
            Color p = GetPanelBgColor();
            return new Color(Mathf.Max(0.015f, p.r - 0.03f), Mathf.Max(0.015f, p.g - 0.03f), Mathf.Max(0.02f, p.b - 0.03f), 0.92f);
        }

        public Color GetRecessedHairlineColor(bool focused = false) =>
            IsLightTheme
                ? new Color(0.12f, 0.10f, 0.08f, focused ? 0.24f : 0.12f)
                : new Color(0.95f, 0.94f, 0.97f, focused ? 0.16f : 0.075f);

        public Color GetWindowBorderColor() => Color.clear;

        public Color GetAccentColor()
        {
            Color baseCol = GetBorderColor();
            if (!AccentPulseEnabled) return baseCol;
            float wave = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 2.1f);
            float mult = Mathf.Lerp(0.84f, 1.12f, wave);
            return new Color(
                Mathf.Clamp01(baseCol.r * mult),
                Mathf.Clamp01(baseCol.g * mult),
                Mathf.Clamp01(baseCol.b * mult),
                baseCol.a);
        }

        public Color GetCardBgColor(bool active, bool hovered)
        {
            if (IsFrostedGlassTheme)
            {
                if (active)
                    return hovered ? new Color(0.295f, 0.268f, 0.388f, 0.94f) : new Color(0.255f, 0.232f, 0.340f, 0.90f);
                if (hovered)
                    return new Color(0.235f, 0.214f, 0.310f, 0.86f);
                return new Color(0.180f, 0.164f, 0.240f, 0.78f);
            }
            switch (ThemeIndex)
            {
                case 9: // Polished Granite
                    return active ? new Color(0.561f, 0.357f, 0.298f, 0.95f) : (hovered ? new Color(0.478f, 0.302f, 0.251f, 0.90f) : new Color(0.416f, 0.259f, 0.216f, 0.84f));
                case 10: // Polished Deepslate
                    return active ? new Color(0.294f, 0.322f, 0.376f, 0.95f) : (hovered ? new Color(0.255f, 0.275f, 0.322f, 0.90f) : new Color(0.212f, 0.227f, 0.263f, 0.84f));
                case 11: // Polished Andesite
                    return active ? new Color(0.388f, 0.412f, 0.447f, 0.95f) : (hovered ? new Color(0.337f, 0.357f, 0.388f, 0.90f) : new Color(0.263f, 0.278f, 0.302f, 0.84f));
                case 12: // Polished Blackstone
                    return active ? new Color(0.235f, 0.208f, 0.282f, 0.96f) : (hovered ? new Color(0.192f, 0.173f, 0.231f, 0.92f) : new Color(0.149f, 0.133f, 0.180f, 0.86f));
                case 13: // Smooth Quartz (light)
                    return active ? new Color(0.886f, 0.855f, 0.796f, 0.98f) : (hovered ? new Color(0.980f, 0.969f, 0.949f, 0.96f) : new Color(0.953f, 0.937f, 0.910f, 0.92f));
                case 14: // Spruce Planks
                    return active ? new Color(0.482f, 0.341f, 0.231f, 0.96f) : (hovered ? new Color(0.420f, 0.294f, 0.196f, 0.92f) : new Color(0.353f, 0.243f, 0.161f, 0.86f));
                case 15: // Prismarine Slate
                    return active ? new Color(0.227f, 0.451f, 0.424f, 0.96f) : (hovered ? new Color(0.188f, 0.384f, 0.361f, 0.92f) : new Color(0.149f, 0.318f, 0.298f, 0.86f));
                case 16: // Gorilla Stump
                    return active ? new Color(0.380f, 0.271f, 0.208f, 0.96f) : (hovered ? new Color(0.322f, 0.227f, 0.173f, 0.92f) : new Color(0.259f, 0.180f, 0.137f, 0.86f));
                case 17: // Smooth Sandstone (light)
                    return active ? new Color(0.820f, 0.718f, 0.545f, 0.98f) : (hovered ? new Color(0.941f, 0.875f, 0.745f, 0.96f) : new Color(0.914f, 0.839f, 0.698f, 0.92f));
                case 18: // Polished Diorite (light)
                    return active ? new Color(0.812f, 0.816f, 0.839f, 0.98f) : (hovered ? new Color(0.953f, 0.953f, 0.961f, 0.96f) : new Color(0.918f, 0.922f, 0.929f, 0.92f));
                case 19: // Oxidized Copper
                    return active ? new Color(0.239f, 0.514f, 0.471f, 0.96f) : (hovered ? new Color(0.204f, 0.451f, 0.416f, 0.92f) : new Color(0.141f, 0.322f, 0.294f, 0.86f));
                case 20: // Cherry Planks (light)
                    return active ? new Color(0.835f, 0.643f, 0.663f, 0.98f) : (hovered ? new Color(0.953f, 0.835f, 0.847f, 0.96f) : new Color(0.925f, 0.780f, 0.792f, 0.92f));
                case 21: // End Stone (light)
                    return active ? new Color(0.808f, 0.788f, 0.588f, 0.98f) : (hovered ? new Color(0.937f, 0.925f, 0.780f, 0.96f) : new Color(0.906f, 0.890f, 0.729f, 0.92f));
                case 22: // Nether Brick
                    return active ? new Color(0.325f, 0.165f, 0.192f, 0.96f) : (hovered ? new Color(0.267f, 0.133f, 0.157f, 0.92f) : new Color(0.220f, 0.106f, 0.125f, 0.86f));
                case 23: // Obsidian Gold
                    return active ? new Color(0.180f, 0.145f, 0.235f, 0.96f) : (hovered ? new Color(0.145f, 0.118f, 0.192f, 0.92f) : new Color(0.114f, 0.094f, 0.149f, 0.86f));
                case 24: // Netherite Ember
                    return active ? new Color(0.255f, 0.220f, 0.212f, 0.96f) : (hovered ? new Color(0.212f, 0.188f, 0.188f, 0.92f) : new Color(0.176f, 0.161f, 0.165f, 0.86f));
                case 25: // Prismarine Ocean
                    return active ? new Color(0.133f, 0.365f, 0.400f, 0.96f) : (hovered ? new Color(0.106f, 0.310f, 0.341f, 0.92f) : new Color(0.086f, 0.255f, 0.282f, 0.86f));
                case 26: // Amethyst Crystal
                    return active ? new Color(0.322f, 0.196f, 0.451f, 0.96f) : (hovered ? new Color(0.267f, 0.161f, 0.380f, 0.92f) : new Color(0.220f, 0.129f, 0.318f, 0.86f));
                case 27: // Bamboo Moss
                    return active ? new Color(0.239f, 0.341f, 0.212f, 0.96f) : (hovered ? new Color(0.196f, 0.282f, 0.176f, 0.92f) : new Color(0.161f, 0.231f, 0.149f, 0.86f));
                case 28: // Custom Studio
                {
                    Color cc = GetCustomCardColor();
                    float s = active ? (hovered ? 1.24f : 1.15f) : (hovered ? 1.09f : 1.0f);
                    return new Color(Mathf.Clamp01(cc.r * s), Mathf.Clamp01(cc.g * s), Mathf.Clamp01(cc.b * s), active ? 0.94f : (hovered ? 0.90f : 0.84f));
                }
            }
            Color p = GetPanelBgColor();
            float lift = active ? (hovered ? 0.15f : 0.12f) : (hovered ? 0.09f : 0.055f);
            return new Color(Mathf.Min(1f, p.r + lift), Mathf.Min(1f, p.g + lift), Mathf.Min(1f, p.b + lift), hovered ? 0.94f : (active ? 0.90f : 0.80f));
        }

        public Color GetPillBgColor(bool active, bool hovered)
        {
            if (IsFrostedGlassTheme)
            {
                if (active)
                    return hovered ? new Color(0.310f, 0.282f, 0.405f, 0.95f) : new Color(0.270f, 0.245f, 0.358f, 0.92f);
                if (hovered)
                    return new Color(0.240f, 0.218f, 0.318f, 0.86f);
                return new Color(0.185f, 0.168f, 0.245f, 0.76f);
            }
            if (IsMaterialTheme)
            {
                Color c = GetCardBgColor(active, hovered);
                if (!IsLightTheme)
                    return new Color(Mathf.Min(1f, c.r + (active ? 0.03f : 0.01f)), Mathf.Min(1f, c.g + (active ? 0.03f : 0.01f)), Mathf.Min(1f, c.b + (active ? 0.03f : 0.01f)), c.a);
                return active ? new Color(0.84f, 0.80f, 0.73f, 0.98f) : (hovered ? new Color(0.99f, 0.98f, 0.96f, 0.96f) : new Color(0.92f, 0.90f, 0.86f, 0.92f));
            }
            Color p = GetPanelBgColor();
            float lift = active ? (hovered ? 0.17f : 0.13f) : (hovered ? 0.10f : 0.06f);
            return new Color(Mathf.Min(1f, p.r + lift), Mathf.Min(1f, p.g + lift), Mathf.Min(1f, p.b + lift), hovered ? 0.94f : (active ? 0.90f : 0.78f));
        }

        public Color GetPrimaryTextColor()
        {
            if (IsFrostedGlassTheme) return new Color(0.95f, 0.94f, 0.97f, 1f);
            return ThemeIndex switch
            {
                9 => new Color(0.980f, 0.949f, 0.925f, 1f),
                10 => new Color(0.937f, 0.949f, 0.969f, 1f),
                11 => new Color(0.961f, 0.965f, 0.973f, 1f),
                12 => new Color(0.953f, 0.941f, 0.969f, 1f),
                13 => new Color(0.118f, 0.106f, 0.094f, 1f),
                14 => new Color(0.969f, 0.941f, 0.906f, 1f),
                15 => new Color(0.929f, 0.969f, 0.961f, 1f),
                16 => new Color(0.969f, 0.941f, 0.910f, 1f),
                17 => new Color(0.145f, 0.114f, 0.075f, 1f),
                18 => new Color(0.118f, 0.125f, 0.145f, 1f),
                19 => new Color(0.937f, 0.973f, 0.965f, 1f),
                20 => new Color(0.165f, 0.090f, 0.102f, 1f),
                21 => new Color(0.110f, 0.102f, 0.086f, 1f),
                22 => new Color(0.969f, 0.929f, 0.918f, 1f),
                23 => new Color(0.980f, 0.961f, 0.910f, 1f),
                24 => new Color(0.965f, 0.941f, 0.925f, 1f),
                25 => new Color(0.918f, 0.976f, 0.976f, 1f),
                26 => new Color(0.961f, 0.933f, 0.988f, 1f),
                27 => new Color(0.941f, 0.973f, 0.925f, 1f),
                28 => GetCustomTextColor(),
                _ => GetTextColor()
            };
        }

        public Color GetSecondaryTextColor()
        {
            if (IsFrostedGlassTheme) return new Color(0.76f, 0.74f, 0.83f, 1f);
            return ThemeIndex switch
            {
                9 => new Color(0.878f, 0.800f, 0.753f, 1f),
                10 => new Color(0.722f, 0.753f, 0.808f, 1f),
                11 => new Color(0.804f, 0.824f, 0.855f, 1f),
                12 => new Color(0.745f, 0.722f, 0.792f, 1f),
                13 => new Color(0.306f, 0.282f, 0.255f, 1f),
                14 => new Color(0.855f, 0.780f, 0.698f, 1f),
                15 => new Color(0.718f, 0.851f, 0.831f, 1f),
                16 => new Color(0.835f, 0.757f, 0.690f, 1f),
                17 => new Color(0.345f, 0.278f, 0.188f, 1f),
                18 => new Color(0.294f, 0.314f, 0.349f, 1f),
                19 => new Color(0.741f, 0.875f, 0.851f, 1f),
                20 => new Color(0.365f, 0.212f, 0.235f, 1f),
                21 => new Color(0.302f, 0.282f, 0.220f, 1f),
                22 => new Color(0.824f, 0.722f, 0.706f, 1f),
                23 => new Color(0.835f, 0.796f, 0.690f, 1f),
                24 => new Color(0.808f, 0.753f, 0.722f, 1f),
                25 => new Color(0.686f, 0.859f, 0.871f, 1f),
                26 => new Color(0.820f, 0.733f, 0.902f, 1f),
                27 => new Color(0.757f, 0.839f, 0.729f, 1f),
                28 => Color.Lerp(GetCustomTextColor(), GetCustomSurfaceColor(), 0.26f),
                _ => new Color(0.78f, 0.80f, 0.86f, 1f)
            };
        }

        public Color GetMutedTextColor()
        {
            if (IsFrostedGlassTheme) return new Color(0.58f, 0.56f, 0.66f, 1f);
            return ThemeIndex switch
            {
                9 => new Color(0.737f, 0.643f, 0.588f, 1f),
                10 => new Color(0.541f, 0.576f, 0.643f, 1f),
                11 => new Color(0.635f, 0.663f, 0.706f, 1f),
                12 => new Color(0.553f, 0.525f, 0.612f, 1f),
                13 => new Color(0.451f, 0.420f, 0.380f, 1f),
                14 => new Color(0.702f, 0.604f, 0.510f, 1f),
                15 => new Color(0.518f, 0.694f, 0.667f, 1f),
                16 => new Color(0.667f, 0.573f, 0.494f, 1f),
                17 => new Color(0.486f, 0.404f, 0.294f, 1f),
                18 => new Color(0.443f, 0.467f, 0.506f, 1f),
                19 => new Color(0.561f, 0.745f, 0.714f, 1f),
                20 => new Color(0.494f, 0.314f, 0.341f, 1f),
                21 => new Color(0.447f, 0.424f, 0.341f, 1f),
                22 => new Color(0.643f, 0.522f, 0.506f, 1f),
                23 => new Color(0.635f, 0.592f, 0.502f, 1f),
                24 => new Color(0.620f, 0.569f, 0.545f, 1f),
                25 => new Color(0.494f, 0.702f, 0.722f, 1f),
                26 => new Color(0.651f, 0.549f, 0.745f, 1f),
                27 => new Color(0.565f, 0.663f, 0.533f, 1f),
                28 => Color.Lerp(GetCustomTextColor(), GetCustomSurfaceColor(), 0.46f),
                _ => new Color(0.60f, 0.62f, 0.69f, 1f)
            };
        }

        public Color GetCardAvatarColor(string category)
        {
            string c = (category ?? "").ToLowerInvariant();
            if (c.Contains("admin") || c.Contains("super") || c.Contains("server") ||
                c.Contains("world") || c.Contains("users") || c.Contains("fx"))
                return GetAccentColor();
            return GetRecessedBgColor();
        }

        public static Color GetAvatarColor(string category)
        {
            string c = (category ?? "").ToLowerInvariant();
            if (c.Contains("admin") || c.Contains("super") || c.Contains("server") ||
                c.Contains("world") || c.Contains("users") || c.Contains("fx"))
                return new Color(0.95f, 0.78f, 0.18f, 1f);
            return new Color(0.140f, 0.126f, 0.195f, 0.94f);
        }

        public bool IsFavorite(string id) =>
            !string.IsNullOrEmpty(id) && FavoriteIds != null && FavoriteIds.Contains(id);

        public void ToggleFavorite(string id, string baseDir)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (FavoriteIds == null) FavoriteIds = new List<string>();
            if (FavoriteIds.Contains(id)) FavoriteIds.Remove(id);
            else FavoriteIds.Add(id);
            Save(baseDir);
        }

        public int GetBotUpdateRateHz() =>
            Mathf.Clamp(BotUpdateRateHz <= 0 ? 60 : BotUpdateRateHz, 5, 144);

        public int GetBotRatePresetIndex()
        {
            int cur = GetBotUpdateRateHz();
            int bestIdx = 3; // 60 Hz default
            int bestDiff = int.MaxValue;
            for (int i = 0; i < BotRateValues.Length; i++)
            {
                int d = Mathf.Abs(BotRateValues[i] - cur);
                if (d < bestDiff) { bestDiff = d; bestIdx = i; }
            }
            return bestIdx;
        }

        public int GetEffectiveMountMode()
        {
            if (MenuMountMode > 0) return Mathf.Clamp(MenuMountMode, 0, MenuMountNames.Length - 1);
            return FollowHead ? 1 : 0;
        }

        public int GetClickSoundId() =>
            ClickSoundIds[Mathf.Clamp(ClickSoundIndex, 0, ClickSoundIds.Length - 1)];

        public void ApplyQuickPreset(int idx)
        {
            switch (Mathf.Clamp(idx, 0, QuickPresetNames.Length - 1))
            {
                case 0: // Yellow Classic
                    ApplyThemePreset(0);
                    CornerStyle = 0; BorderThickness = 1; MenuSizeIndex = 1;
                    MenuMountMode = 0; FollowHead = false; ClickSoundIndex = 0;
                    break;
                case 1: // Cyber Wrist
                    ApplyThemePreset(1);
                    CornerStyle = 1; BorderThickness = 1; MenuSizeIndex = 0;
                    MenuMountMode = 2; FollowHead = false; ClickSoundIndex = 2;
                    break;
                case 2: // Stream Cyan
                    ApplyThemePreset(3);
                    CornerStyle = 2; BorderThickness = 2; MenuSizeIndex = 1;
                    MenuMountMode = 1; FollowHead = true; ClickSoundIndex = 3;
                    break;
                case 3: // Midnight Compact
                    ApplyThemePreset(7);
                    CornerStyle = 1; BorderThickness = 0; MenuSizeIndex = 0;
                    MenuMountMode = 3; FollowHead = false; ClickSoundIndex = 1;
                    break;
            }
        }

        public Color GetPanelBgColor() => BgColorIndex switch
        {
            1 => new Color(0.168f, 0.178f, 0.208f, 1.0f), // Medium Gray (100% Opaque)
            2 => new Color(0.068f, 0.074f, 0.090f, 1.0f), // Charcoal (100% Opaque)
            3 => new Color(0.032f, 0.035f, 0.044f, 1.0f), // Obsidian OLED (100% Opaque)
            4 => new Color(0.090f, 0.112f, 0.148f, 1.0f), // Slate (100% Opaque)
            _ => new Color(0.095f, 0.104f, 0.128f, 1.0f)  // Deep Metallic Gray (100% Opaque)
        };

        public Color GetHeaderBgColor()
        {
            Color p = GetPanelBgColor();
            return new Color(Mathf.Max(0.012f, p.r - 0.052f), Mathf.Max(0.012f, p.g - 0.054f), Mathf.Max(0.018f, p.b - 0.062f), 1.0f);
        }

        public Color GetTrayBgColor()
        {
            Color p = GetPanelBgColor();
            return new Color(Mathf.Max(0.015f, p.r - 0.032f), Mathf.Max(0.016f, p.g - 0.034f), Mathf.Max(0.022f, p.b - 0.038f), 1.0f);
        }

        public Color GetLogBoxBgColor() => new Color(0.038f, 0.044f, 0.058f, 1.0f);

        public Color GetButtonBgColor(bool active, bool hovered = false)
        {
            Color p = GetPanelBgColor();
            Color normal = new Color(Mathf.Min(1f, p.r + 0.056f), Mathf.Min(1f, p.g + 0.060f), Mathf.Min(1f, p.b + 0.074f), 1.0f);
            Color b = GetBorderColor();
            if (active)
            {
                float mix = hovered ? 0.44f : 0.30f;
                return new Color(
                    Mathf.Lerp(p.r, b.r, mix),
                    Mathf.Lerp(p.g, b.g, mix),
                    Mathf.Lerp(p.b, b.b, mix),
                    1.0f);
            }
            if (hovered)
            {
                return new Color(
                    Mathf.Lerp(normal.r, b.r, 0.24f),
                    Mathf.Lerp(normal.g, b.g, 0.24f),
                    Mathf.Lerp(normal.b, b.b, 0.24f),
                    1.0f);
            }
            return normal;
        }

        public Color GetBorderPresetColor() => BorderColorIndex switch
        {
            1 => CyberGold,
            2 => Color.white,
            3 => ElectricCyan,
            4 => ToxicLime,
            5 => NeonOrange,
            6 => HotPink,
            7 => CrimsonRed,
            8 => NeonPurple,
            9 => RainbowColor(),
            _ => NeonYellow
        };

        public Color GetBorderColor() =>
            UseCustomAccentColor
                ? new Color(Mathf.Clamp01(CustomAccentR), Mathf.Clamp01(CustomAccentG), Mathf.Clamp01(CustomAccentB), 1f)
                : GetBorderPresetColor();

        public Color GetTextColor() => TextColorIndex switch
        {
            1 => CyberGold,
            2 => Color.white,
            3 => ElectricCyan,
            4 => ToxicLime,
            5 => HotPink,
            6 => NeonOrange,
            _ => NeonYellow
        };

        public Color GetGunPresetColor(float offset = 0f) => GunColorIndex switch
        {
            1 => CyberGold,
            2 => ElectricCyan,
            3 => ToxicLime,
            4 => CrimsonRed,
            5 => HotPink,
            6 => Color.white,
            7 => NeonPurple,
            8 => RainbowColor(offset),
            _ => NeonYellow
        };

        public Color GetGunColor(float offset = 0f) =>
            UseCustomGunColor
                ? new Color(Mathf.Clamp01(CustomGunR), Mathf.Clamp01(CustomGunG), Mathf.Clamp01(CustomGunB), 1f)
                : GetGunPresetColor(offset);

        public static string ToHexRgb(Color c)
        {
            Color32 c32 = c;
            return $"#{c32.r:X2}{c32.g:X2}{c32.b:X2}";
        }

        public bool IsRainbowAnimated => (!UseCustomAccentColor && BorderColorIndex == 9) || (!UseCustomGunColor && GunColorIndex == 8);

        public float GetMenuScale() => MenuSizeIndex switch
        {
            0 => 0.86f,
            2 => 1.22f,
            _ => 1.00f
        };

        public static string GetResolvedConfigPath(string baseDir)
        {
            try
            {
                string menuFolder = MenuPaths.GetMenuFolder(baseDir);
                if (!string.IsNullOrEmpty(menuFolder))
                    return Path.Combine(menuFolder, "YellowBotMenu_Config.json");
            }
            catch { }
            return Path.Combine(baseDir ?? "", "YellowBotMenu_Config.json");
        }

        private static string LegacyBepInExConfigPath()
        {
            try
            {
                string bepCfg = BepInEx.Paths.ConfigPath;
                if (!string.IsNullOrEmpty(bepCfg))
                    return Path.Combine(bepCfg, "YellowBotMenu_Config.json");
            }
            catch { }
            return "";
        }

        private static string LegacyConfigFilePath(string baseDir) =>
            Path.Combine(baseDir ?? "", "YellowBotMenu_Config.json");

        private static bool WriteJsonFileSafe(string target, string json, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(target))
            {
                error = "empty target path";
                return false;
            }
            try
            {
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                try
                {
                    string tmp = target + ".tmp";
                    File.WriteAllText(tmp, json);
                    if (File.Exists(target))
                    {
                        try { File.Replace(tmp, target, null); }
                        catch
                        {
                            File.Copy(tmp, target, true);
                            try { File.Delete(tmp); } catch { }
                        }
                    }
                    else
                    {
                        File.Move(tmp, target);
                    }
                    return true;
                }
                catch
                {
                    File.WriteAllText(target, json);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.ToString();
                return false;
            }
        }

        private void NormalizeLoadedConfig()
        {
            if (FavoriteIds == null) FavoriteIds = new List<string>();
            if (CustomKeybinds == null) CustomKeybinds = new List<string>();
            if (SelectedModKeys == null) SelectedModKeys = new List<string>();
            if (CustomTypedModKeys == null) CustomTypedModKeys = new List<string>();
            BackdropOpacity = Mathf.Clamp(BackdropOpacity <= 0.001f ? 0.45f : BackdropOpacity, 0.05f, 1.0f);
            LegHeadPosX = Mathf.Clamp(LegHeadPosX, -0.45f, 0.45f);
            LegHeadPosY = Mathf.Clamp(LegHeadPosY, -0.45f, 0.45f);
            LegHeadPosZ = Mathf.Clamp(LegHeadPosZ, -0.45f, 0.45f);
            LegHeadRotX = Mathf.Clamp(LegHeadRotX, -180f, 180f);
            LegHeadRotY = Mathf.Clamp(LegHeadRotY, -180f, 180f);
            LegHeadRotZ = Mathf.Clamp(LegHeadRotZ, -180f, 180f);
            LegTorsoGap = LegTorsoGap <= 0.05f ? 0.34f : Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f);
            LegKneeBend = Mathf.Clamp(LegKneeBend, 0.00f, 0.16f);
            QuestFullBodySource = Mathf.Clamp(QuestFullBodySource, 0, 3);
            QuestFullBodyHipOffset = Mathf.Clamp(QuestFullBodyHipOffset, -0.25f, 0.25f);
            QuestFbtCalUserHeight = Mathf.Clamp(QuestFbtCalUserHeight, 0.9f, 2.3f);
            QuestFbtCalArmSpan = Mathf.Clamp(QuestFbtCalArmSpan, 0.8f, 2.4f);
            QuestFbtCalRawHipAboveFloor = Mathf.Clamp(QuestFbtCalRawHipAboveFloor, 0.45f, 1.35f);
            QuestFbtCalRawHeadToHipY = Mathf.Clamp(QuestFbtCalRawHeadToHipY, 0.35f, 1.05f);
            QuestFbtCalChestRot = Quaternion.Dot(QuestFbtCalChestRot, QuestFbtCalChestRot) < 0.0001f ? Quaternion.identity : Quaternion.Normalize(QuestFbtCalChestRot);
            QuestFbtCalHipRot = Quaternion.Dot(QuestFbtCalHipRot, QuestFbtCalHipRot) < 0.0001f ? Quaternion.identity : Quaternion.Normalize(QuestFbtCalHipRot);
            QuestFbtCalLFootRot = Quaternion.Dot(QuestFbtCalLFootRot, QuestFbtCalLFootRot) < 0.0001f ? Quaternion.identity : Quaternion.Normalize(QuestFbtCalLFootRot);
            QuestFbtCalRFootRot = Quaternion.Dot(QuestFbtCalRFootRot, QuestFbtCalRFootRot) < 0.0001f ? Quaternion.identity : Quaternion.Normalize(QuestFbtCalRFootRot);
            MainRigSyncBufferMs = Mathf.Clamp(MainRigSyncBufferMs, 0f, 50f);
            BackdropDim = Mathf.Clamp(BackdropDim, 0f, 0.85f);
            BackdropBlur = Mathf.Clamp(BackdropBlur, 0, BackdropBlurLabels.Length - 1);
            if (BackdropFileName == null) BackdropFileName = "";
            EnsureDefaultPresets();
        }

        public static MenuConfig Load(string baseDir)
        {
            string primary = GetResolvedConfigPath(baseDir);
            string bepCfg = LegacyBepInExConfigPath();
            string legacyBase = LegacyConfigFilePath(baseDir);
            string backup = "";
            try { backup = Path.Combine(MenuPaths.GetMenuFolder(baseDir), "Backups", "YellowBotMenu_Config.bak.json"); } catch { }

            string[] allCandidates = { primary, bepCfg, legacyBase, backup };
            var existing = new List<string>(4);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < allCandidates.Length; i++)
            {
                string p = allCandidates[i];
                if (string.IsNullOrEmpty(p) || !seen.Add(p)) continue;
                try { if (File.Exists(p)) existing.Add(p); } catch { }
            }

            // Always prefer the newest saved config file across primary, BepInEx\config, legacy, and backup.
            existing.Sort((a, b) =>
            {
                try { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); }
                catch { return 0; }
            });

            for (int i = 0; i < existing.Count; i++)
            {
                string path = existing[i];
                try
                {
                    var cfg = JsonUtility.FromJson<MenuConfig>(File.ReadAllText(path));
                    if (cfg != null)
                    {
                        cfg.NormalizeLoadedConfig();
                        YellowBotPlugin.LogInfo($"Loaded config from {path} (CustomKeybinds={cfg.CustomKeybinds.Count}, BotMode={cfg.BotMode})");
                        return cfg;
                    }
                }
                catch (Exception ex)
                {
                    YellowBotPlugin.LogError($"MenuConfig.Load failed ({path}): {ex}");
                }
            }

            YellowBotPlugin.LogInfo($"No existing valid config found; creating defaults at {primary}");
            var def = new MenuConfig();
            def.EnsureDefaultPresets();
            def.Save(baseDir);
            return def;
        }

        public bool Save(string baseDir)
        {
            if (FavoriteIds == null) FavoriteIds = new List<string>();
            if (CustomKeybinds == null) CustomKeybinds = new List<string>();
            if (SelectedModKeys == null) SelectedModKeys = new List<string>();
            if (CustomTypedModKeys == null) CustomTypedModKeys = new List<string>();
            EnsureDefaultPresets();
            string json = JsonUtility.ToJson(this, true);

            string primary = GetResolvedConfigPath(baseDir);
            string bepCfg = LegacyBepInExConfigPath();

            bool wrotePrimary = WriteJsonFileSafe(primary, json, out string primaryErr);
            if (!wrotePrimary)
                YellowBotPlugin.LogError($"MenuConfig.Save failed ({primary}): {primaryErr}");

            bool wroteBepCfg = false;
            if (!string.IsNullOrEmpty(bepCfg) && !string.Equals(primary, bepCfg, StringComparison.OrdinalIgnoreCase))
            {
                wroteBepCfg = WriteJsonFileSafe(bepCfg, json, out string bepErr);
                if (!wroteBepCfg)
                    YellowBotPlugin.LogError($"MenuConfig.Save failed ({bepCfg}): {bepErr}");
            }

            if (wrotePrimary || wroteBepCfg)
            {
                try
                {
                    string backupPath = Path.Combine(MenuPaths.GetMenuFolder(baseDir), "Backups", "YellowBotMenu_Config.bak.json");
                    WriteJsonFileSafe(backupPath, json, out _);
                }
                catch { }
            }
            return wrotePrimary || wroteBepCfg;
        }

        [Serializable]
        private sealed class ShareCodePayload
        {
            public int v = 1;
            public int theme;
            public float opacity = 0.88f;
            public int borderColor;
            public bool useCustomAccent;
            public float accR, accG, accB;
            public int outlineColor;
            public bool outlineEnabled = true;
            public bool rounded = true;
            public int radiusPreset = 1;
            public bool accentPulse;
            public int textSize = 1;
            public int menuSize = 1;
            public int botColorMode;
            public float botR = 1f, botG = 1f, botB = 0f;
            public int botRadius = 3;
            public int orbitStyle;
            public int orbitSpeed = 6;
            public int walkSpeed = 6;
            public int arcCurve = 1;
            public string customThemeName = "";
            public float surfR, surfG, surfB;
            public float cardR, cardG, cardB;
            public float txtR, txtG, txtB;
        }

        public string ExportShareCode()
        {
            var payload = new ShareCodePayload
            {
                theme = ThemeIndex,
                opacity = Mathf.Clamp(BackgroundOpacity, 0.25f, 1f),
                borderColor = BorderColorIndex,
                useCustomAccent = UseCustomAccentColor,
                accR = CustomAccentR, accG = CustomAccentG, accB = CustomAccentB,
                outlineColor = OutlineColorIndex,
                outlineEnabled = WindowOutlineEnabled,
                rounded = RoundedCorners,
                radiusPreset = CornerRadiusPreset,
                accentPulse = AccentPulseEnabled,
                textSize = TextSizeIndex,
                menuSize = MenuSizeIndex,
                botColorMode = BotColorMode,
                botR = BotColorR, botG = BotColorG, botB = BotColorB,
                botRadius = BotRadius,
                orbitStyle = BotOrbitStyle,
                orbitSpeed = BotOrbitSpeed,
                walkSpeed = BotWalkSpeed,
                arcCurve = ArcCurvePresetIndex,
                customThemeName = CustomThemeName ?? "",
                surfR = CustomSurfaceR, surfG = CustomSurfaceG, surfB = CustomSurfaceB,
                cardR = CustomCardR, cardG = CustomCardG, cardB = CustomCardB,
                txtR = CustomTextR, txtG = CustomTextG, txtB = CustomTextB
            };
            byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
            using (var ms = new MemoryStream())
            {
                using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                    gz.Write(utf8, 0, utf8.Length);
                return "BNNA1:" + Convert.ToBase64String(ms.ToArray());
            }
        }

        public bool ImportShareCode(string code, out string summary)
        {
            summary = "Invalid share code";
            if (string.IsNullOrWhiteSpace(code)) return false;
            string trimmed = code.Trim();
            if (!trimmed.StartsWith("BNNA1:", StringComparison.OrdinalIgnoreCase))
            {
                summary = "Share code must start with BNNA1:";
                return false;
            }
            if (trimmed.Length > 32768)
            {
                summary = "Share code too large (32 KB max)";
                return false;
            }
            try
            {
                byte[] gzBytes = Convert.FromBase64String(trimmed.Substring(6));
                byte[] jsonBytes;
                using (var input = new MemoryStream(gzBytes))
                using (var gz = new System.IO.Compression.GZipStream(input, System.IO.Compression.CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    byte[] buf = new byte[4096];
                    int read;
                    int total = 0;
                    while ((read = gz.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += read;
                        if (total > 32768) { summary = "Decoded share payload exceeds 32 KB limit"; return false; }
                        output.Write(buf, 0, read);
                    }
                    jsonBytes = output.ToArray();
                }
                string json = System.Text.Encoding.UTF8.GetString(jsonBytes);
                var payload = JsonUtility.FromJson<ShareCodePayload>(json);
                if (payload == null) { summary = "Could not parse share code"; return false; }

                ThemeIndex = Mathf.Clamp(payload.theme, 0, ThemeNames.Length - 1);
                BackgroundOpacity = Mathf.Clamp(payload.opacity > 0.01f ? payload.opacity : 0.88f, 0.25f, 1f);
                BorderColorIndex = Mathf.Clamp(payload.borderColor, 0, BorderColorNames.Length - 1);
                UseCustomAccentColor = payload.useCustomAccent;
                CustomAccentR = Mathf.Clamp01(payload.accR); CustomAccentG = Mathf.Clamp01(payload.accG); CustomAccentB = Mathf.Clamp01(payload.accB);
                OutlineColorIndex = Mathf.Clamp(payload.outlineColor, 0, OutlineColorNames.Length - 1);
                WindowOutlineEnabled = payload.outlineEnabled;
                RoundedCorners = payload.rounded;
                CornerRadiusPreset = Mathf.Clamp(payload.radiusPreset, 0, 2);
                AccentPulseEnabled = payload.accentPulse;
                TextSizeIndex = Mathf.Clamp(payload.textSize, 0, 2);
                MenuSizeIndex = Mathf.Clamp(payload.menuSize, 0, 2);
                BotColorMode = Mathf.Clamp(payload.botColorMode, 0, 9);
                BotColorR = Mathf.Clamp01(payload.botR); BotColorG = Mathf.Clamp01(payload.botG); BotColorB = Mathf.Clamp01(payload.botB);
                BotRadius = Mathf.Clamp(payload.botRadius, 1, 12);
                BotOrbitStyle = Mathf.Clamp(payload.orbitStyle, 0, 3);
                BotOrbitSpeed = Mathf.Clamp(payload.orbitSpeed, 1, 20);
                BotWalkSpeed = Mathf.Clamp(payload.walkSpeed, 1, 20);
                ArcCurvePresetIndex = Mathf.Clamp(payload.arcCurve, 0, ArcCurveAngles.Length - 1);
                if (!string.IsNullOrEmpty(payload.customThemeName))
                    CustomThemeName = SanitizeThemeFileName(payload.customThemeName);
                CustomSurfaceR = Mathf.Clamp01(payload.surfR); CustomSurfaceG = Mathf.Clamp01(payload.surfG); CustomSurfaceB = Mathf.Clamp01(payload.surfB);
                CustomCardR = Mathf.Clamp01(payload.cardR); CustomCardG = Mathf.Clamp01(payload.cardG); CustomCardB = Mathf.Clamp01(payload.cardB);
                CustomTextR = Mathf.Clamp01(payload.txtR); CustomTextG = Mathf.Clamp01(payload.txtG); CustomTextB = Mathf.Clamp01(payload.txtB);

                string tName = ThemeNames[Mathf.Clamp(ThemeIndex, 0, ThemeNames.Length - 1)];
                summary = $"Imported '{tName}' ({Mathf.RoundToInt(BackgroundOpacity * 100f)}% opacity)";
                return true;
            }
            catch (Exception ex)
            {
                summary = $"Import failed: {ex.Message}";
                return false;
            }
        }
    }

    public static class MenuSprites
    {
        public sealed class StylePair
        {
            public Sprite Fill;
            public Sprite Ring;
        }

        private static readonly Dictionary<int, StylePair> cache = new Dictionary<int, StylePair>();
        private static readonly Dictionary<int, Sprite> glowCache = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> roundFillCache = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> roundBorderCache = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> themePanelCache = new Dictionary<int, Sprite>();
        private static Sprite whiteSprite;
        private static Sprite pillSprite;
        private static Sprite circleSprite;
        private static Sprite hueSpectrumSprite;

        public static Sprite Circle
        {
            get
            {
                if (circleSprite != null) return circleSprite;
                const int s = 64;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var px = new Color32[s * s];
                float half = s * 0.5f;
                float r = half - 1.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float dx = (x + 0.5f) - half;
                        float dy = (y + 0.5f) - half;
                        float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                        byte a = d < -0.5f ? (byte)255 : (byte)Mathf.RoundToInt(Mathf.Clamp01(0.65f - d) * 255f);
                        px[y * s + x] = new Color32(255, 255, 255, a);
                    }
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                circleSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
                return circleSprite;
            }
        }

        public static Sprite GetHueSpectrumSprite()
        {
            if (hueSpectrumSprite != null) return hueSpectrumSprite;
            const int w = 256;
            const int h = 8;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                Color c = Color.HSVToRGB(x / (float)(w - 1), 0.96f, 1f);
                Color32 c32 = c;
                for (int y = 0; y < h; y++)
                    px[y * w + x] = c32;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            hueSpectrumSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return hueSpectrumSprite;
        }

        public static Sprite GetRoundFill(int radiusPx)
        {
            if (radiusPx <= 0) return White;
            int r = Mathf.Clamp(radiusPx, 2, 56);
            if (roundFillCache.TryGetValue(r, out var existing) && existing != null) return existing;
            const int s = 128;
            int slice = Mathf.Clamp(r + 4, 8, 60);
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[s * s];
            float half = s * 0.5f;
            float boxHalf = half - 1.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d = SdRoundBox((x + 0.5f) - half, (y + 0.5f) - half, boxHalf, boxHalf, r);
                    byte a = d < -0.5f ? (byte)255 : (byte)Mathf.RoundToInt(Mathf.Clamp01(0.65f - d) * 255f);
                    px[y * s + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            roundFillCache[r] = sp;
            return sp;
        }

        public static Sprite GetRoundBorder(int radiusPx, float thickPx = 1.6f)
        {
            int r = Mathf.Clamp(radiusPx, 0, 56);
            int tKey = Mathf.Clamp(Mathf.RoundToInt(thickPx * 10f), 8, 80);
            int key = (r << 8) | tKey;
            if (roundBorderCache.TryGetValue(key, out var existing) && existing != null) return existing;
            const int s = 128;
            int slice = Mathf.Clamp(Mathf.Max(4, r + 4), 8, 60);
            float t = tKey / 10f;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[s * s];
            float half = s * 0.5f;
            float boxHalf = half - 1.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d = SdRoundBox((x + 0.5f) - half, (y + 0.5f) - half, boxHalf, boxHalf, r);
                    float outerA = Mathf.Clamp01(0.65f - d);
                    float innerA = Mathf.Clamp01(0.65f - (-t - d));
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(outerA * innerA) * 255f);
                    px[y * s + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            roundBorderCache[key] = sp;
            return sp;
        }

        public static Sprite White
        {
            get
            {
                if (whiteSprite != null) return whiteSprite;
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var px = new Color32[16];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                tex.Apply(false, true);
                whiteSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
                return whiteSprite;
            }
        }

        private static Sprite gearSprite;

        public static Sprite Gear
        {
            get
            {
                if (gearSprite != null) return gearSprite;
                const int s = 64;
                const float half = s * 0.5f;
                const float innerHoleR = 8.5f;
                const float bodyR = 19.5f;
                const float toothOuterR = 26.5f;
                const int teeth = 8;
                const float toothStep = (Mathf.PI * 2f) / teeth;

                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var px = new Color32[s * s];
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float dx = (x + 0.5f) - half;
                        float dy = (y + 0.5f) - half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float ang = Mathf.Atan2(dy, dx);
                        if (ang < 0f) ang += Mathf.PI * 2f;

                        // Distance to nearest tooth center ray
                        float localAng = Mathf.Repeat(ang + toothStep * 0.5f, toothStep) - toothStep * 0.5f;
                        // Trapezoidal tooth profile tapering gently outward
                        float toothHalfWidth = Mathf.Lerp(0.24f, 0.16f, Mathf.Clamp01((r - bodyR) / (toothOuterR - bodyR)));
                        float edgeAngDist = (Mathf.Abs(localAng) - toothHalfWidth) * Mathf.Max(r, bodyR);

                        float dOuterBody = r - bodyR;
                        float dTooth = Mathf.Max(r - toothOuterR, edgeAngDist);
                        float dSolid = Mathf.Min(dOuterBody, dTooth);
                        float dShape = Mathf.Max(dSolid, innerHoleR - r);

                        byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.65f - dShape) * 255f);
                        px[y * s + x] = new Color32(255, 255, 255, a);
                    }
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                gearSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
                return gearSprite;
            }
        }

        public static Sprite Pill
        {
            get
            {
                if (pillSprite != null) return pillSprite;
                const int s = 64;
                const float r = 20f;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var px = new Color32[s * s];
                float half = s * 0.5f;
                float boxHalf = half - 1.5f;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float d = SdRoundBox((x + 0.5f) - half, (y + 0.5f) - half, boxHalf, boxHalf, r);
                        byte a = d < -0.5f ? (byte)255 : (byte)Mathf.RoundToInt(Mathf.Clamp01(0.65f - d) * 255f);
                        px[y * s + x] = new Color32(255, 255, 255, a);
                    }
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                pillSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(22, 22, 22, 22));
                return pillSprite;
            }
        }

        public static StylePair Get(int cornerStyle, int borderThickness)
        {
            int cs = Mathf.Clamp(cornerStyle, 0, 2);
            int bt = Mathf.Clamp(borderThickness, 0, 2);
            int key = (cs << 4) | bt;
            if (cache.TryGetValue(key, out var existing) && existing.Fill != null && existing.Ring != null)
                return existing;

            float radius = cs switch { 1 => 4f, 2 => 44f, _ => 24f };
            float thick = bt switch { 0 => 3.8f, 2 => 10.0f, _ => 6.4f };

            const int size = 256;
            const int slice = 64;
            var fillTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var ringTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var fillPixels = new Color32[size * size];
            var ringPixels = new Color32[size * size];

            float half = size * 0.5f;
            float boxHalf = half - 2.0f;

            for (int y = 0; y < size; y++)
            {
                // Satin metallic vertical sheen + crisp top specular rim
                float vNorm = y / (float)(size - 1);
                byte sheen = (byte)Mathf.RoundToInt(Mathf.Lerp(208f, 255f, vNorm));

                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) - half;
                    float py = (y + 0.5f) - half;
                    float d = SdRoundBox(px, py, boxHalf, boxHalf, radius);

                    // 100% opaque interior with crisp edge anti-aliasing
                    float fillA = Mathf.Clamp01(0.65f - d);
                    byte fa = d < -0.5f ? (byte)255 : (byte)Mathf.RoundToInt(fillA * 255f);
                    float innerRim = (d <= -1.2f && d >= -4.5f && vNorm > 0.55f) ? 1.0f : 0f;
                    byte shade = innerRim > 0.5f ? (byte)Mathf.Min(255, sheen + 16) : sheen;
                    fillPixels[y * size + x] = new Color32(shade, shade, shade, fa);

                    // Crisp anti-aliased neon border ring (-thick <= d <= 0) + soft inner glow halo
                    float outerA = Mathf.Clamp01(0.65f - d);
                    float coreInnerA = Mathf.Clamp01(0.65f - (-thick - d));
                    float coreA = Mathf.Clamp01(outerA * coreInnerA);
                    float glowT = Mathf.Clamp01(1f - Mathf.Max(0f, -d - thick) / 4.2f);
                    float glowA = d < -thick ? outerA * glowT * 0.28f : 0f;
                    byte ra = (byte)Mathf.RoundToInt(Mathf.Clamp01(Mathf.Max(coreA, glowA)) * 255f);
                    ringPixels[y * size + x] = new Color32(255, 255, 255, ra);
                }
            }

            fillTex.SetPixels32(fillPixels);
            fillTex.Apply(false, true);
            ringTex.SetPixels32(ringPixels);
            ringTex.Apply(false, true);

            var rect = new Rect(0, 0, size, size);
            var border = new Vector4(slice, slice, slice, slice);
            var pair = new StylePair
            {
                Fill = Sprite.Create(fillTex, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border),
                Ring = Sprite.Create(ringTex, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border)
            };
            cache[key] = pair;
            return pair;
        }

        public static Sprite GetGlow(int cornerStyle)
        {
            int cs = Mathf.Clamp(cornerStyle, 0, 2);
            if (glowCache.TryGetValue(cs, out var existing) && existing != null)
                return existing;

            float radius = cs switch { 1 => 6f, 2 => 44f, _ => 24f };
            const int size = 256;
            const int slice = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[size * size];
            float half = size * 0.5f;
            float boxHalf = half - 20f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = SdRoundBox((x + 0.5f) - half, (y + 0.5f) - half, boxHalf, boxHalf, radius);
                    float a;
                    if (d <= -1.5f)
                        a = 0f;
                    else if (d <= 0f)
                        a = Mathf.Clamp01((d + 1.5f) / 1.5f) * 0.36f;
                    else
                        a = Mathf.Pow(Mathf.Clamp01(1f - d / 19f), 2.15f) * 0.42f;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            glowCache[cs] = sp;
            return sp;
        }

        public static Sprite GetThemePanelSprite(int themeIndex, int radiusPx = 16)
        {
            if (themeIndex < 9 || themeIndex > 27)
                return GetRoundFill(radiusPx);

            int r = Mathf.Clamp(radiusPx, 0, 48);
            int key = (themeIndex << 8) | r;
            if (themePanelCache.TryGetValue(key, out var existing) && existing != null) return existing;

            const int s = 256;
            int slice = Mathf.Clamp(Mathf.Max(6, r + 6), 12, 56);
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[s * s];
            float half = s * 0.5f;
            float boxHalf = half - 1.5f;

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d = SdRoundBox((x + 0.5f) - half, (y + 0.5f) - half, boxHalf, boxHalf, r);
                    float a = d < -0.5f ? 1f : Mathf.Clamp01(0.65f - d);
                    if (a <= 0.001f)
                    {
                        px[y * s + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color col = SampleMaterialPixel(themeIndex, x, y, s);

                    // Subtle polished-stone inner bevel (top-left +8%, bottom-right -8%)
                    if (d <= -0.5f && d >= -3.8f)
                    {
                        bool topOrLeft = (y > s - 12) || (x < 12) || ((y - x) > 0 && d >= -2.6f);
                        float shift = topOrLeft ? 1.07f : 0.92f;
                        col.r = Mathf.Clamp01(col.r * shift);
                        col.g = Mathf.Clamp01(col.g * shift);
                        col.b = Mathf.Clamp01(col.b * shift);
                    }

                    px[y * s + x] = new Color32(
                        (byte)Mathf.RoundToInt(col.r * 255f),
                        (byte)Mathf.RoundToInt(col.g * 255f),
                        (byte)Mathf.RoundToInt(col.b * 255f),
                        (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            themePanelCache[key] = sp;
            return sp;
        }

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h = h ^ (h >> 16);
                return (h & 0xFFFFFFu) / 16777215f;
            }
        }

        private static Color SampleMaterialPixel(int themeIndex, int x, int y, int size)
        {
            int cx = x >> 2;
            int cy = y >> 2;
            float n = Hash2D(cx, cy, themeIndex * 17 + 3);
            float fine = Hash2D(x >> 1, y >> 1, themeIndex * 31 + 11);

            switch (themeIndex)
            {
                case 9: // Polished Granite (warm terracotta stone + biotite/feldspar/quartz flecks)
                {
                    Color c = new Color(0.53f, 0.34f, 0.28f, 1f);
                    if (n < 0.20f) c = new Color(0.38f, 0.23f, 0.19f, 1f);
                    else if (n > 0.72f) c = new Color(0.66f, 0.45f, 0.38f, 1f);
                    if (fine > 0.90f && n > 0.48f) c = new Color(0.78f, 0.61f, 0.54f, 1f);
                    else if (fine < 0.08f) c = new Color(0.34f, 0.20f, 0.17f, 1f);
                    return c;
                }
                case 10: // Polished Deepslate (horizontal-layered dark basalt slate)
                {
                    float band = Hash2D(cx >> 1, cy >> 1, 107) * 0.06f - 0.03f;
                    float v = (n - 0.5f) * 0.07f + band + (fine - 0.5f) * 0.025f;
                    return new Color(Mathf.Clamp01(0.18f + v), Mathf.Clamp01(0.19f + v), Mathf.Clamp01(0.22f + v), 1f);
                }
                case 11: // Polished Andesite (cool matte salt-and-pepper stone)
                {
                    float v = 0f;
                    if (n < 0.22f) v = -0.065f;
                    else if (n > 0.78f) v = 0.070f;
                    v += (fine - 0.5f) * 0.035f;
                    return new Color(Mathf.Clamp01(0.35f + v), Mathf.Clamp01(0.37f + v), Mathf.Clamp01(0.39f + v), 1f);
                }
                case 12: // Polished Blackstone (volcanic obsidian + sparse pyrite glints)
                {
                    if (n > 0.975f && fine > 0.80f)
                        return new Color(0.48f, 0.38f, 0.16f, 1f);
                    float v = (n - 0.5f) * 0.055f + (fine - 0.5f) * 0.02f;
                    return new Color(Mathf.Clamp01(0.11f + v), Mathf.Clamp01(0.10f + v), Mathf.Clamp01(0.13f + v), 1f);
                }
                case 13: // Smooth Quartz (warm ivory stone + gentle diagonal marble veining)
                {
                    float wave = Mathf.Sin((x * 0.032f + y * 0.026f) + Hash2D(x >> 4, y >> 4, 211) * 1.4f);
                    float vein = Mathf.Clamp01(1f - Mathf.Abs(wave) * 3.5f) * 0.045f;
                    float speck = (fine - 0.5f) * 0.016f;
                    return new Color(
                        Mathf.Clamp01(0.91f - vein + speck),
                        Mathf.Clamp01(0.89f - vein * 1.05f + speck),
                        Mathf.Clamp01(0.85f - vein * 1.15f + speck), 1f);
                }
                case 14: // Spruce Planks (horizontal wood grain + plank seams every 64px)
                {
                    int plankRow = y / 64;
                    int localY = y % 64;
                    if (localY <= 1 || localY == 63)
                        return new Color(0.19f, 0.12f, 0.08f, 1f);
                    float rowShift = (Hash2D(0, plankRow, 303) - 0.5f) * 0.03f;
                    float fiber = (Hash2D(x >> 4, y >> 1, 317) - 0.5f) * 0.055f + (fine - 0.5f) * 0.018f;
                    float seamShade = (localY == 2) ? 0.025f : 0f;
                    return new Color(
                        Mathf.Clamp01(0.29f + rowShift + fiber + seamShade),
                        Mathf.Clamp01(0.20f + rowShift * 0.8f + fiber * 0.8f + seamShade * 0.7f),
                        Mathf.Clamp01(0.13f + rowShift * 0.6f + fiber * 0.6f + seamShade * 0.5f), 1f);
                }
                case 15: // Prismarine Slate (ocean stone + subtle woven sea-tile pattern)
                {
                    float weave = (((x >> 3) + (y >> 3)) & 1) == 0 ? 0.022f : -0.018f;
                    float v = (n - 0.5f) * 0.05f + weave + (fine - 0.5f) * 0.02f;
                    return new Color(Mathf.Clamp01(0.12f + v * 0.65f), Mathf.Clamp01(0.26f + v), Mathf.Clamp01(0.24f + v * 0.95f), 1f);
                }
                case 16: // Gorilla Stump (vertical forest bark grain)
                {
                    float ridge = (Hash2D(x >> 1, y >> 4, 409) - 0.5f) * 0.075f + (fine - 0.5f) * 0.02f;
                    return new Color(
                        Mathf.Clamp01(0.20f + ridge),
                        Mathf.Clamp01(0.14f + ridge * 0.75f),
                        Mathf.Clamp01(0.10f + ridge * 0.55f), 1f);
                }
                case 17: // Smooth Sandstone (horizontal warm sedimentary strata)
                {
                    float strata = Mathf.Sin(y * 0.09f + Hash2D(x >> 4, y >> 2, 503) * 0.7f) * 0.028f;
                    float grain = (fine - 0.5f) * 0.026f;
                    return new Color(
                        Mathf.Clamp01(0.875f + strata + grain),
                        Mathf.Clamp01(0.784f + strata * 0.9f + grain * 0.9f),
                        Mathf.Clamp01(0.620f + strata * 0.7f + grain * 0.7f), 1f);
                }
                case 18: // Polished Diorite (crisp salt-and-pepper pale stone)
                {
                    float v = 0f;
                    if (n < 0.14f) v = -0.14f;
                    else if (n < 0.28f) v = -0.06f;
                    else if (n > 0.80f) v = 0.06f;
                    v += (fine - 0.5f) * 0.025f;
                    return new Color(Mathf.Clamp01(0.867f + v), Mathf.Clamp01(0.867f + v), Mathf.Clamp01(0.878f + v), 1f);
                }
                case 19: // Oxidized Copper (verdigris patina + warm raw copper flecks)
                {
                    if (n > 0.93f && fine > 0.60f)
                        return new Color(0.72f, 0.42f, 0.24f, 1f);
                    float pat = (n - 0.5f) * 0.075f + (fine - 0.5f) * 0.025f;
                    return new Color(
                        Mathf.Clamp01(0.169f + pat * 0.55f),
                        Mathf.Clamp01(0.384f + pat),
                        Mathf.Clamp01(0.353f + pat * 0.9f), 1f);
                }
                case 20: // Cherry Planks (soft sakura wood grain + plank seams)
                {
                    int localY = y % 64;
                    if (localY <= 1 || localY == 63)
                        return new Color(0.72f, 0.53f, 0.55f, 1f);
                    float rowShift = (Hash2D(0, y / 64, 607) - 0.5f) * 0.028f;
                    float fiber = (Hash2D(x >> 4, y >> 1, 619) - 0.5f) * 0.040f + (fine - 0.5f) * 0.015f;
                    return new Color(
                        Mathf.Clamp01(0.894f + rowShift + fiber),
                        Mathf.Clamp01(0.714f + rowShift * 0.85f + fiber * 0.85f),
                        Mathf.Clamp01(0.729f + rowShift * 0.85f + fiber * 0.85f), 1f);
                }
                case 21: // End Stone (pale bone cream + crater dimples)
                {
                    float crater = Hash2D(x >> 3, y >> 3, 709);
                    float v = crater < 0.22f ? -0.085f : (crater > 0.82f ? 0.040f : 0f);
                    v += (fine - 0.5f) * 0.020f;
                    return new Color(
                        Mathf.Clamp01(0.863f + v),
                        Mathf.Clamp01(0.847f + v),
                        Mathf.Clamp01(0.659f + v * 0.8f), 1f);
                }
                case 22: // Nether Brick (dark crimson running-bond masonry)
                {
                    int row = y / 32;
                    int localY = y % 32;
                    int offX = (row & 1) == 0 ? 0 : 32;
                    int localX = (x + offX) % 64;
                    if (localY <= 1 || localX <= 1)
                        return new Color(0.095f, 0.048f, 0.058f, 1f);
                    float brickVar = (Hash2D((x + offX) / 64, row, 809) - 0.5f) * 0.036f;
                    float g = (fine - 0.5f) * 0.020f;
                    return new Color(
                        Mathf.Clamp01(0.176f + brickVar + g),
                        Mathf.Clamp01(0.086f + brickVar * 0.55f + g * 0.5f),
                        Mathf.Clamp01(0.102f + brickVar * 0.6f + g * 0.5f), 1f);
                }
                case 23: // Obsidian Gold (deep glossy volcanic glass + sparse gold leaf veins)
                {
                    float vein = Mathf.Abs(Mathf.Sin((x * 0.042f - y * 0.028f) + Hash2D(x >> 4, y >> 4, 901) * 2.1f));
                    if (vein < 0.035f && n > 0.35f)
                        return new Color(0.84f, 0.66f, 0.18f, 1f);
                    float v = (n - 0.5f) * 0.045f + (fine - 0.5f) * 0.015f;
                    return new Color(
                        Mathf.Clamp01(0.085f + v),
                        Mathf.Clamp01(0.068f + v),
                        Mathf.Clamp01(0.115f + v * 1.2f), 1f);
                }
                case 24: // Netherite Ember (dark forged alloy plates + glowing orange crack seams)
                {
                    int plateY = y % 48;
                    int plateX = (x + ((y / 48) & 1) * 32) % 64;
                    if (plateY <= 1 || plateX <= 1)
                        return n > 0.45f ? new Color(0.76f, 0.30f, 0.09f, 1f) : new Color(0.08f, 0.07f, 0.08f, 1f);
                    float v = (n - 0.5f) * 0.04f + (fine - 0.5f) * 0.02f;
                    return new Color(
                        Mathf.Clamp01(0.145f + v),
                        Mathf.Clamp01(0.132f + v),
                        Mathf.Clamp01(0.138f + v), 1f);
                }
                case 25: // Prismarine Ocean (layered sea-glass waves + shimmering cyan tiles)
                {
                    float wave = Mathf.Sin(x * 0.055f + y * 0.035f) * 0.032f;
                    float glint = (n > 0.92f && fine > 0.7f) ? 0.10f : 0f;
                    float v = (n - 0.5f) * 0.045f + wave + glint;
                    return new Color(
                        Mathf.Clamp01(0.068f + v * 0.5f),
                        Mathf.Clamp01(0.210f + v),
                        Mathf.Clamp01(0.235f + v * 1.1f), 1f);
                }
                case 26: // Amethyst Crystal (faceted crystalline shards + lavender highlights)
                {
                    float facet = Hash2D((x + y / 2) >> 3, (y - x / 3) >> 3, 977);
                    float v = (facet - 0.5f) * 0.11f + (fine - 0.5f) * 0.02f;
                    if (facet > 0.90f) v += 0.08f;
                    return new Color(
                        Mathf.Clamp01(0.185f + v * 0.9f),
                        Mathf.Clamp01(0.102f + v * 0.6f),
                        Mathf.Clamp01(0.270f + v * 1.1f), 1f);
                }
                default: // 27: Bamboo Moss (organic forest canopy moss + woven bamboo ribs)
                {
                    float rib = ((x % 24) <= 1) ? -0.028f : 0f;
                    float clump = (Hash2D(x >> 3, y >> 3, 1021) - 0.5f) * 0.065f;
                    float v = clump + rib + (fine - 0.5f) * 0.022f;
                    return new Color(
                        Mathf.Clamp01(0.125f + v * 0.7f),
                        Mathf.Clamp01(0.188f + v),
                        Mathf.Clamp01(0.118f + v * 0.6f), 1f);
                }
            }
        }

        internal static float SdRoundBoxPublic(float px, float py, float bx, float by, float r) =>
            SdRoundBox(px, py, bx, by, r);

        private static float SdRoundBox(float px, float py, float bx, float by, float r)
        {
            float qx = Mathf.Abs(px) - bx + r;
            float qy = Mathf.Abs(py) - by + r;
            float ox = Mathf.Max(qx, 0f);
            float oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }
    }

    public static class MenuBackdropManager
    {
        private const int MaxCachedBakedSprites = 12;
        private const int MaxCachedRawTextures = 4;

        private sealed class CachedBackdropEntry
        {
            public string Key;
            public Sprite Sprite;
            public Texture2D Texture;
        }

        private static readonly Dictionary<string, Texture2D> rawTexCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> rawTexOrder = new List<string>();
        private static readonly Dictionary<string, CachedBackdropEntry> bakedCache = new Dictionary<string, CachedBackdropEntry>(StringComparer.Ordinal);
        private static readonly List<string> bakedOrder = new List<string>();

        public static string[] ListBackdropFiles(string baseDir)
        {
            try
            {
                string dir = MenuPaths.GetBackdropsFolder(baseDir);
                if (!Directory.Exists(dir)) return Array.Empty<string>();
                string[] all = Directory.GetFiles(dir, "*.*", SearchOption.TopDirectoryOnly);
                var names = new List<string>(all.Length);
                for (int i = 0; i < all.Length; i++)
                {
                    string ext = Path.GetExtension(all[i]);
                    if (string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase))
                    {
                        string name = Path.GetFileName(all[i]);
                        if (!string.IsNullOrEmpty(name)) names.Add(name);
                    }
                }
                names.Sort(StringComparer.OrdinalIgnoreCase);
                return names.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public static void ClearCache()
        {
            foreach (var kv in bakedCache)
            {
                if (kv.Value != null)
                {
                    if (kv.Value.Sprite != null) UnityEngine.Object.Destroy(kv.Value.Sprite);
                    if (kv.Value.Texture != null) UnityEngine.Object.Destroy(kv.Value.Texture);
                }
            }
            bakedCache.Clear();
            bakedOrder.Clear();

            foreach (var kv in rawTexCache)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            rawTexCache.Clear();
            rawTexOrder.Clear();
        }

        private static Texture2D GetOrLoadRawTexture(string baseDir, string safeName)
        {
            if (rawTexCache.TryGetValue(safeName, out var existing) && existing != null)
                return existing;

            string dir = MenuPaths.GetBackdropsFolder(baseDir);
            string fullPath = Path.Combine(dir, safeName);
            if (!File.Exists(fullPath)) return null;

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(fullPath);
                if (bytes == null || bytes.Length < 16) return null;
            }
            catch
            {
                return null;
            }

            var rawTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            bool loaded = false;
            try
            {
                loaded = ImageConversion.LoadImage(rawTex, bytes, false);
            }
            catch
            {
                loaded = false;
            }

            if (!loaded || rawTex.width <= 0 || rawTex.height <= 0)
            {
                UnityEngine.Object.Destroy(rawTex);
                return null;
            }

            while (rawTexOrder.Count >= MaxCachedRawTextures)
            {
                string oldest = rawTexOrder[0];
                rawTexOrder.RemoveAt(0);
                if (rawTexCache.TryGetValue(oldest, out var oldTex))
                {
                    rawTexCache.Remove(oldest);
                    if (oldTex != null) UnityEngine.Object.Destroy(oldTex);
                }
            }

            rawTexCache[safeName] = rawTex;
            rawTexOrder.Add(safeName);
            return rawTex;
        }

        public static Sprite GetBackdropSprite(string baseDir, string fileName, int targetW, int targetH, int radiusPx, int blurLevel, string panelKey)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            if (fileName.Contains("..") || fileName.IndexOfAny(new[] { '/', '\\' }) >= 0)
                return null;
            string safeName = Path.GetFileName(fileName);
            if (string.IsNullOrEmpty(safeName)) return null;

            int r = Mathf.Clamp(radiusPx, 0, 48);
            int blur = Mathf.Clamp(blurLevel, 0, MenuConfig.BackdropBlurLabels.Length - 1);
            int tw = Mathf.Max(16, targetW);
            int th = Mathf.Max(16, targetH);
            string key = $"{safeName}|{panelKey ?? "main"}|{tw}x{th}|r{r}|b{blur}";

            if (bakedCache.TryGetValue(key, out var cached) && cached != null && cached.Sprite != null)
                return cached.Sprite;

            Texture2D src = GetOrLoadRawTexture(baseDir, safeName);
            if (src == null) return null;

            int srcW = src.width;
            int srcH = src.height;
            Color[] srcPx;
            try
            {
                srcPx = src.GetPixels();
            }
            catch
            {
                return null;
            }
            if (srcPx == null || srcPx.Length < srcW * srcH) return null;

            float scale = 512f / Mathf.Max(tw, th);
            if (scale > 1f) scale = 1f;
            int outW = Mathf.Max(16, Mathf.RoundToInt(tw * scale));
            int outH = Mathf.Max(16, Mathf.RoundToInt(th * scale));
            float scaledR = r * ((float)outW / Mathf.Max(1f, tw));

            // Aspect-fill (center-cover) crop so image fills panel without stretching
            float srcAspect = (float)srcW / Mathf.Max(1f, srcH);
            float dstAspect = (float)outW / Mathf.Max(1f, outH);
            float cropU0 = 0f, cropV0 = 0f, cropUSpan = 1f, cropVSpan = 1f;
            if (srcAspect > dstAspect)
            {
                cropUSpan = dstAspect / srcAspect;
                cropU0 = (1f - cropUSpan) * 0.5f;
            }
            else if (srcAspect < dstAspect)
            {
                cropVSpan = srcAspect / dstAspect;
                cropV0 = (1f - cropVSpan) * 0.5f;
            }

            int total = outW * outH;
            float[] buf = new float[total * 3];

            for (int y = 0; y < outH; y++)
            {
                float v = cropV0 + ((y + 0.5f) / outH) * cropVSpan;
                float sy = Mathf.Clamp(v * (srcH - 1), 0f, srcH - 1.001f);
                int y0 = (int)sy;
                int y1 = Mathf.Min(y0 + 1, srcH - 1);
                float fy = sy - y0;
                int row0 = y0 * srcW;
                int row1 = y1 * srcW;

                for (int x = 0; x < outW; x++)
                {
                    float u = cropU0 + ((x + 0.5f) / outW) * cropUSpan;
                    float sx = Mathf.Clamp(u * (srcW - 1), 0f, srcW - 1.001f);
                    int x0 = (int)sx;
                    int x1 = Mathf.Min(x0 + 1, srcW - 1);
                    float fx = sx - x0;

                    Color c00 = srcPx[row0 + x0];
                    Color c10 = srcPx[row0 + x1];
                    Color c01 = srcPx[row1 + x0];
                    Color c11 = srcPx[row1 + x1];

                    float invFx = 1f - fx;
                    float invFy = 1f - fy;
                    float w00 = invFx * invFy;
                    float w10 = fx * invFy;
                    float w01 = invFx * fy;
                    float w11 = fx * fy;

                    int di = (y * outW + x) * 3;
                    buf[di] = c00.r * w00 + c10.r * w10 + c01.r * w01 + c11.r * w11;
                    buf[di + 1] = c00.g * w00 + c10.g * w10 + c01.g * w01 + c11.g * w11;
                    buf[di + 2] = c00.b * w00 + c10.b * w10 + c01.b * w01 + c11.b * w11;
                }
            }

            if (blur > 0)
            {
                int br = blur switch { 1 => 3, 2 => 7, 3 => 13, _ => 21 };
                float[] tmp = new float[total * 3];
                for (int pass = 0; pass < 2; pass++)
                {
                    BoxBlurH(buf, tmp, outW, outH, br);
                    BoxBlurV(tmp, buf, outW, outH, br);
                }
            }

            var outPx = new Color32[total];
            float halfW = outW * 0.5f;
            float halfH = outH * 0.5f;
            float boxHalfW = halfW - 1.0f;
            float boxHalfH = halfH - 1.0f;

            for (int y = 0; y < outH; y++)
            {
                for (int x = 0; x < outW; x++)
                {
                    float d = MenuSprites.SdRoundBoxPublic((x + 0.5f) - halfW, (y + 0.5f) - halfH, boxHalfW, boxHalfH, scaledR);
                    float a = d < -0.5f ? 1f : Mathf.Clamp01(0.65f - d);
                    int pi = y * outW + x;
                    if (a <= 0.001f)
                    {
                        outPx[pi] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    int bi = pi * 3;
                    outPx[pi] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(buf[bi]) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(buf[bi + 1]) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(buf[bi + 2]) * 255f),
                        (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            var tex = new Texture2D(outW, outH, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            tex.SetPixels32(outPx);
            tex.Apply(false, true);

            var sp = Sprite.Create(tex, new Rect(0, 0, outW, outH), new Vector2(0.5f, 0.5f), 100f);

            while (bakedOrder.Count >= MaxCachedBakedSprites)
            {
                string oldest = bakedOrder[0];
                bakedOrder.RemoveAt(0);
                if (bakedCache.TryGetValue(oldest, out var oldEntry))
                {
                    bakedCache.Remove(oldest);
                    if (oldEntry != null)
                    {
                        if (oldEntry.Sprite != null) UnityEngine.Object.Destroy(oldEntry.Sprite);
                        if (oldEntry.Texture != null) UnityEngine.Object.Destroy(oldEntry.Texture);
                    }
                }
            }

            bakedCache[key] = new CachedBackdropEntry { Key = key, Sprite = sp, Texture = tex };
            bakedOrder.Add(key);
            return sp;
        }

        private static void BoxBlurH(float[] src, float[] dst, int w, int h, int r)
        {
            float inv = 1f / (r + r + 1);
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                float sr = 0f, sg = 0f, sb = 0f;
                int fIdx = row * 3;
                float firstR = src[fIdx], firstG = src[fIdx + 1], firstB = src[fIdx + 2];
                for (int i = -r; i <= r; i++)
                {
                    int xi = i < 0 ? 0 : (i >= w ? w - 1 : i);
                    int idx = (row + xi) * 3;
                    sr += src[idx];
                    sg += src[idx + 1];
                    sb += src[idx + 2];
                }
                for (int x = 0; x < w; x++)
                {
                    int outIdx = (row + x) * 3;
                    dst[outIdx] = sr * inv;
                    dst[outIdx + 1] = sg * inv;
                    dst[outIdx + 2] = sb * inv;

                    int remX = x - r;
                    int addX = x + r + 1;
                    int remIdx = (row + (remX < 0 ? 0 : remX)) * 3;
                    int addIdx = (row + (addX >= w ? w - 1 : addX)) * 3;
                    sr += src[addIdx] - (remX < 0 ? firstR : src[remIdx]);
                    sg += src[addIdx + 1] - (remX < 0 ? firstG : src[remIdx + 1]);
                    sb += src[addIdx + 2] - (remX < 0 ? firstB : src[remIdx + 2]);
                }
            }
        }

        private static void BoxBlurV(float[] src, float[] dst, int w, int h, int r)
        {
            float inv = 1f / (r + r + 1);
            int lastRow = h - 1;
            for (int x = 0; x < w; x++)
            {
                float sr = 0f, sg = 0f, sb = 0f;
                int topIdx = x * 3;
                float firstR = src[topIdx], firstG = src[topIdx + 1], firstB = src[topIdx + 2];
                for (int i = -r; i <= r; i++)
                {
                    int yi = i < 0 ? 0 : (i >= h ? lastRow : i);
                    int idx = (yi * w + x) * 3;
                    sr += src[idx];
                    sg += src[idx + 1];
                    sb += src[idx + 2];
                }
                for (int y = 0; y < h; y++)
                {
                    int outIdx = (y * w + x) * 3;
                    dst[outIdx] = sr * inv;
                    dst[outIdx + 1] = sg * inv;
                    dst[outIdx + 2] = sb * inv;

                    int remY = y - r;
                    int addY = y + r + 1;
                    int remIdx = ((remY < 0 ? 0 : remY) * w + x) * 3;
                    int addIdx = ((addY >= h ? lastRow : addY) * w + x) * 3;
                    sr += src[addIdx] - (remY < 0 ? firstR : src[remIdx]);
                    sg += src[addIdx + 1] - (remY < 0 ? firstG : src[remIdx + 1]);
                    sb += src[addIdx + 2] - (remY < 0 ? firstB : src[remIdx + 2]);
                }
            }
        }
    }
}
