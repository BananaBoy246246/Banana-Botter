using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using GorillaGameModes;
using GorillaLocomotion;
using GorillaNetworking;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using Valve.VR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace YellowBotMenu
{
    public sealed partial class BotBridgeClient : IDisposable
    {
        public const int Port = 17322;

        public static readonly string[] ModeLabels =
        {
            "Idle", "Follow", "Orbit", "Walk Towards", "Block Vision", "Walk Sim Follow",
            "Shadow Clones", "Weeping Angel", "Piggyback Totem", "Bees Swarm", "Jumpscare",
            "Joystick Fly", "Joystick WalkSim", "WalkSim Away",
            "Centipede (Stick)", "Helicopter", "Sky Dragon", "Giant Mech",
            "Fighter Jet", "Rolling Wheel", "Spider/Scorpion", "Tank Treads", "Spinning UFO", "Inchworm",
            "Human Pyramid", "Conveyor Belt", "Tornado Vortex", "Domino Chain", "Stadium Wave", "Boxing Spar",
            "AI Roam & Talk",
            "Conga Line", "Red Light Green Light", "High-Five / Fist-Bump", "VIP Bodyguards", "Cheerleader Squad",
            "Parkour 3D Trail", "Musical Freeze-Dance", "AI Tour Guide", "3D Sky Shapes", "Gesture Companion",
            "Wall-Cling Climb", "Trampoline Bounce", "Inverted Mirror", "Roller Coaster",
            "AI Stand Still & Talk", "AI Bot-to-Bot Chat", "AI Simon Says",
            "Pirate Ship", "Gorilla Train", "Cobra / Hydra", "Monster Truck", "Ferris Wheel",
            "AI Trivia Host", "AI Lobby Narrator", "Sync Hero Squad",
            "Rocket Ship", "Hot Air Balloon", "Submarine", "Speedboat", "Giant Tarantula",
            "Giant T-Rex", "Party Bus", "Giant Windmill", "Magic Carpet", "Boxing Godzilla",
            "Domino Wave", "Backflip Troupe", "Breakdance Crew", "Hand Conga Chain", "Zero-G Matrix",
            "Rideable Mech Suit", "Sky Bridge / Stairs", "UFO Tractor Beam", "Catapult / Trebuchet",
            "Giant Analog Clock", "Custom Formation", "Tag Evader AI",
            "Bipedal Monke", "AI Bipedal Monke", "Giant Slenderman", "4-Bot Centaur",
            "Bipedal Emote Dancer", "Bipedal Mirror Clone", "Linked Bipedal Tag Evader",
            "Scaled Bipedal Monke",
            "Rideable King Kong", "Flying Wing / Jet Pack", "Scaled Giant Spider / Hydra",
            "Monke Throne / Royal Chariot", "Bot Trampoline / Launch Pad",
            "Bipedal Fight Club", "Bipedal Squad Sync",
            "Grabbable Linked Bipedal",
            "Boombox Concert Circle", "Ghost Persona Pack", "Echo Ghost (Voice Parrot)", "Ghost Event Sequencer",
            "Cinematic Director [BETA]", "1v1 Dance Battle [BETA]", "Red Light Green Light [BETA]",
            "Wall-Climb Parkour",
            "Punch Mod (Ragdoll)",
            "Rope Swing Physics",
            "Moving Platform Ride",
            "High-Five Fireworks Ring",
            "Bot Escalator / Staircase",
            "3D Rotating Cube Cage",
            "Bot Swarm Wings",
            "Bot Giant Hand Puppet",
            "High-Five Greeters",
            "Rope Swing Orchestra",
            "Arcade Cabinet Squad",
            "Shield Phalanx",
            "Umbrella Parade",
            "Shopping Cart Convoy",
            "Cheer & Voting Squad",
            "Zero-G Orbital Sphere",
            "Parachute Drop Squad",
            "Prop Hunt Statues",
            "My Legs (Player Legs)",
            "Giant Gorilla Avatar",
            "Ghost Blink Teleport",
            "Head-Stack Totem (On Me)",
            "Legged Puppet (2 Bots)"
        };

        public static readonly string[] ConstructLabels =
        {
            "Centipede (Joystick)", "Combined Helicopter", "Sky Dragon (Joystick)", "Giant Mech / Voltron",
            "Fighter Jet", "Rolling Wheel", "Spider / Scorpion", "Tank Treads", "Spinning UFO", "Inchworm (Joystick)",
            "Human Pyramid", "Conveyor Belt", "Tornado Vortex", "Domino Chain", "Stadium Wave", "Boxing Spar",
            "Pirate Ship / Speedboat", "Giant Gorilla Train", "Cobra / Hydra", "Monster Truck / Race Car", "Ferris Wheel / Carousel",
            "Rideable Rocket Ship", "Rideable Hot Air Balloon", "Rideable Submarine", "Rideable Speedboat", "Giant Tarantula",
            "Giant T-Rex", "Double-Decker Party Bus", "Giant Spinning Windmill", "Rideable Magic Carpet", "Giant Boxing Godzilla",
            "Rideable Mech Suit", "Sky Bridge / Stairs", "UFO Tractor Beam", "Catapult / Trebuchet", "Giant Analog Clock", "Custom Formation",
            "Bipedal Monke", "AI Bipedal Monke", "Giant Slenderman", "4-Bot Centaur",
            "Bipedal Emote Dancer", "Bipedal Mirror Clone", "Linked Bipedal Tag Evader",
            "Scaled Bipedal Monke",
            "Rideable King Kong", "Flying Wing / Jet Pack", "Scaled Giant Spider / Hydra",
            "Monke Throne / Royal Chariot", "Bot Trampoline / Launch Pad",
            "Bipedal Fight Club", "Bipedal Squad Sync",
            "Grabbable Linked Bipedal"
        };

        public static readonly float[] EmoteSpeedPresets = { 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f };
        public static readonly string[] EmoteSpeedLabels =
        {
            "0.5x (Slow)", "0.75x", "1.0x (Normal)", "1.25x", "1.5x (Fast)", "2.0x (Turbo)"
        };
        public static readonly string[] EmoteVolumeLabels =
        {
            "10%", "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%"
        };
        public static readonly string[] MirrorDelayPresetLabels =
        {
            "0s Flat (Sync)", "+0.15s Tight", "+0.35s Medium", "+0.75s Wide", "0.1s-2.0s Wave", "Reverse Stagger"
        };

        public static readonly float[] FollowSpacingPresets = { 0.42f, 0.52f, 0.68f, 0.85f, 1.10f };
        public static readonly string[] FollowSpacingLabels =
        {
            "Very Tight (0.42m)", "Tight (0.52m)", "Shoulder (0.68m)", "Normal (0.85m)", "Wide (1.10m)"
        };

        public sealed class SoundboardEntry
        {
            public int Index;
            public string Category;
            public string Name;
        }

        public static readonly float[] SoundboardVolPresets = { 0.25f, 0.50f, 0.75f, 1.00f, 1.25f, 1.50f, 2.00f };
        public static readonly string[] SoundboardVolLabels = { "25%", "50%", "75%", "100%", "125%", "150%", "200%" };
        public static readonly float[] SoundboardSpdPresets = { 0.50f, 0.75f, 1.00f, 1.25f, 1.50f, 2.00f };
        public static readonly string[] SoundboardSpdLabels = { "0.5x", "0.75x", "1.0x", "1.25x", "1.5x", "2.0x" };

        private readonly object soundboardLock = new object();
        private List<SoundboardEntry> soundboardEntries = new List<SoundboardEntry>();
        public string SoundboardNowPlaying = "";
        public string SoundboardFolder = "";
        public bool SoundboardLoop = false;
        public bool SoundboardOverlap = false;
        public float SoundboardVolume = 1.0f;
        public float SoundboardSpeed = 1.0f;
        public int SoundboardCatalogVersion = 0;
        public int EmoteCatalogVersion = 0;

        public static readonly float[] HeightPresets = { -2f, -1f, 0f, 1f, 2f, 3f, 4f, 6f, 8f, 10f, 12f, 15f };
        public static readonly string[] HeightLabels =
        {
            "-2m (Low)", "-1m", "0m (Default)", "+1m", "+2m", "+3m", "+4m", "+6m", "+8m", "+10m", "+12m", "+15m (Sky)"
        };

        public static readonly string[] RigPoseLabels =
        {
            "None", "T-Pose", "Helicopter", "Beyblade", "Fan",
            "Spaz Arms", "Chicken Rig", "Paralyze", "Decapitate",
            "Spider Crawl", "Crawling Rig", "Bellydance", "Butt Head", "Minecraft Walk",
            "Rec Room Body", "Still Beyblade", "Auto-Griddy", "Pinch Climb", "Elevator Climb", "Funny Run"
        };

        public static readonly string[] GestureLabels =
        {
            "Open", "Fist / Grip", "Point", "Thumbs Up", "Finger Gun", "Wave"
        };

        public static readonly string[] OwlStareLabels =
        {
            "Off", "Stare Target", "Stare Nearest", "Eye Contact Only", "Stare At Gun", "Stare At All"
        };

        public static readonly string[] FlipStyleLabels =
        {
            "Backflip", "Frontflip", "Barrel Roll L", "Barrel Roll R"
        };

        public static readonly string[] RigRecLabels =
        {
            "Off", "Recording", "Playing Loop"
        };

        public static readonly string[] RigFxLabels =
        {
            "Normal", "Ghost Step", "Laggy 0.5s", "Snappy"
        };

        public static readonly string[] ColorModeLabels =
        {
            "Yellow", "Copy My Color", "Gradient", "Live Rainbow",
            "Flash Color", "Strobe Random", "Hard Rainbow", "Fade To Black",
            "RGB Wave Ripple"
        };

        public static readonly string[] PerBotActionLabels =
        {
            "Global", "Idle", "Follow", "Orbit", "Walk Towards", "Mirror Limbs",
            "Block Vision", "Frozen", "Walk Sim", "Shadow Clones", "Weeping Angel",
            "Piggyback", "Bees Swarm", "Jumpscare", "Joystick Fly", "Joystick WalkSim", "WalkSim Away",
            "Centipede", "Helicopter", "Sky Dragon", "Giant Mech",
            "Fighter Jet", "Rolling Wheel", "Spider/Scorpion", "Tank Treads", "Spinning UFO", "Inchworm",
            "Human Pyramid", "Conveyor Belt", "Tornado Vortex", "Domino Chain", "Stadium Wave", "Boxing Spar",
            "AI Roam & Talk",
            "Conga Line", "Red Light Green Light", "High-Five / Fist-Bump", "VIP Bodyguards", "Cheerleader Squad",
            "Parkour 3D Trail", "Musical Freeze-Dance", "AI Tour Guide", "3D Sky Shapes", "Gesture Companion",
            "Wall-Cling Climb", "Trampoline Bounce", "Inverted Mirror", "Roller Coaster",
            "AI Stand Still & Talk", "AI Bot-to-Bot Chat", "AI Simon Says",
            "Pirate Ship", "Gorilla Train", "Cobra / Hydra", "Monster Truck", "Ferris Wheel",
            "AI Trivia Host", "AI Lobby Narrator", "Sync Hero Squad",
            "Rocket Ship", "Hot Air Balloon", "Submarine", "Speedboat", "Giant Tarantula",
            "Giant T-Rex", "Party Bus", "Giant Windmill", "Magic Carpet", "Boxing Godzilla",
            "Domino Wave", "Backflip Troupe", "Breakdance Crew", "Hand Conga Chain", "Zero-G Matrix",
            "Rideable Mech Suit", "Sky Bridge / Stairs", "UFO Tractor Beam", "Catapult / Trebuchet",
            "Giant Analog Clock", "Custom Formation", "Tag Evader AI",
            "Bipedal Monke", "AI Bipedal Monke", "Giant Slenderman", "4-Bot Centaur",
            "Bipedal Emote Dancer", "Bipedal Mirror Clone", "Linked Bipedal Tag Evader",
            "Scaled Bipedal Monke",
            "Rideable King Kong", "Flying Wing / Jet Pack", "Scaled Giant Spider / Hydra",
            "Monke Throne / Royal Chariot", "Bot Trampoline / Launch Pad",
            "Bipedal Fight Club", "Bipedal Squad Sync",
            "Grabbable Linked Bipedal",
            "Boombox Concert Circle", "Ghost Persona Pack", "Echo Ghost (Voice Parrot)", "Ghost Event Sequencer",
            "Cinematic Director [BETA]", "1v1 Dance Battle [BETA]", "Red Light Green Light [BETA]",
            "Wall-Climb Parkour",
            "Punch Mod (Ragdoll)",
            "Rope Swing Physics",
            "Moving Platform Ride",
            "High-Five Fireworks Ring",
            "Bot Escalator / Staircase",
            "3D Rotating Cube Cage",
            "Bot Swarm Wings",
            "Bot Giant Hand Puppet",
            "High-Five Greeters",
            "Rope Swing Orchestra",
            "Arcade Cabinet Squad",
            "Shield Phalanx",
            "Umbrella Parade",
            "Shopping Cart Convoy",
            "Cheer & Voting Squad",
            "Zero-G Orbital Sphere",
            "Parachute Drop Squad",
            "Prop Hunt Statues",
            "My Legs (Player Legs)",
            "Giant Gorilla Avatar",
            "Ghost Blink Teleport",
            "Head-Stack Totem (On Me)",
            "Legged Puppet (2 Bots)"
        };

        public static readonly string[] BodyPoseLabels =
        {
            "Normal", "Upside Down", "Face Down", "Flat On Back",
            "Sideways L", "Sideways R", "Spaz Whole Body", "Spin X",
            "Spin Y", "Spin Z", "Upside Down Spin", "Twerk", "Joystick Tilt"
        };

        public static readonly string[] HeadPoseLabels =
        {
            "Normal", "Spaz Head All", "Random Spaz", "Spaz Head X",
            "Spaz Head Y", "Spaz Head Z", "Spin Head X", "Spin Head Y", "Spin Head Z"
        };

        public static readonly string[] OrbitStyleNames =
        {
            "Auto (By Count)", "Single Auto-Ring", "Multi-Ring", "Classic Fixed"
        };

        public sealed class EmoteEntry
        {
            public int Index;
            public string Category;
            public string Name;
        }

        public static readonly EmoteEntry[] DefaultEmotes =
        {
            new EmoteEntry { Index = 0, Category = "ORIGINAL 1", Name = "DANCE MOVES" },
            new EmoteEntry { Index = 1, Category = "ORIGINAL 1", Name = "TAKE THE L" },
            new EmoteEntry { Index = 2, Category = "ORIGINAL 1", Name = "REANIMATED" },
            new EmoteEntry { Index = 3, Category = "ORIGINAL 1", Name = "ELECTRO SHUFFLE" },
            new EmoteEntry { Index = 4, Category = "ORIGINAL 1", Name = "ORANGE JUSTICE" },
            new EmoteEntry { Index = 5, Category = "ORIGINAL 1", Name = "RIDE THE PONY" },
            new EmoteEntry { Index = 6, Category = "ORIGINAL 1", Name = "FRESH" },
            new EmoteEntry { Index = 7, Category = "ORIGINAL 1", Name = "ELECTRO SWING" },
            new EmoteEntry { Index = 8, Category = "ORIGINAL 2", Name = "FLOSS" },
            new EmoteEntry { Index = 9, Category = "ORIGINAL 2", Name = "DISCO FEVER" },
            new EmoteEntry { Index = 10, Category = "ORIGINAL 2", Name = "BOOGIE DOWN" },
            new EmoteEntry { Index = 11, Category = "ORIGINAL 2", Name = "THE ROBOT" },
            new EmoteEntry { Index = 12, Category = "ORIGINAL 2", Name = "BEST MATES" },
            new EmoteEntry { Index = 13, Category = "NEW", Name = "PAWS & CLAWS" },
            new EmoteEntry { Index = 14, Category = "NEW", Name = "GET GRIDDY" },
            new EmoteEntry { Index = 15, Category = "NEW", Name = "PULL UP" },
            new EmoteEntry { Index = 16, Category = "NEW", Name = "POPULAR VIBE" },
            new EmoteEntry { Index = 17, Category = "NEW", Name = "LUCID DREAMS" },
            new EmoteEntry { Index = 18, Category = "NEW", Name = "EMPTY OUT YOUR POCKETS" },
            new EmoteEntry { Index = 19, Category = "NEW", Name = "WHAT YOU WANT" },
            new EmoteEntry { Index = 20, Category = "NEW", Name = "THE RENEGADE" },
            new EmoteEntry { Index = 21, Category = "COMMISSIONS 1", Name = "JABBA SWITCHWAY" },
            new EmoteEntry { Index = 22, Category = "COMMISSIONS 1", Name = "INFINITE DAB" },
            new EmoteEntry { Index = 23, Category = "COMMISSIONS 1", Name = "CELEBRATE ME" },
            new EmoteEntry { Index = 24, Category = "COMMISSIONS 1", Name = "BILLY BOUNCE" },
            new EmoteEntry { Index = 25, Category = "COMMISSIONS 1", Name = "WINDMILL FLOSS" },
            new EmoteEntry { Index = 26, Category = "COMMISSIONS 1", Name = "HYPE" },
            new EmoteEntry { Index = 27, Category = "COMMISSIONS 1", Name = "ENTRANCED" },
            new EmoteEntry { Index = 28, Category = "COMMISSIONS 1", Name = "LAUGH IT UP" },
            new EmoteEntry { Index = 29, Category = "COMMISSIONS 2", Name = "SNOOP WALK" },
            new EmoteEntry { Index = 30, Category = "COMMISSIONS 2", Name = "SCENARIO" },
            new EmoteEntry { Index = 31, Category = "COMMISSIONS 2", Name = "NIGHT OUT" },
            new EmoteEntry { Index = 32, Category = "COMMISSIONS 2", Name = "POINT AND STRUT" },
            new EmoteEntry { Index = 33, Category = "COMMISSIONS 2", Name = "MOONGAZER" },
            new EmoteEntry { Index = 34, Category = "COMMISSIONS 2", Name = "ROLLIE" },
            new EmoteEntry { Index = 35, Category = "COMMISSIONS 2", Name = "HEEL CLICK BREAKDOWN" },
            new EmoteEntry { Index = 36, Category = "COMMISSIONS 2", Name = "SWITCHSTEP" },
            new EmoteEntry { Index = 37, Category = "COMMISSIONS 3", Name = "FREESTYLIN'" },
            new EmoteEntry { Index = 38, Category = "COMMISSIONS 3", Name = "GO MUFASA" },
            new EmoteEntry { Index = 39, Category = "COMMISSIONS 3", Name = "JUBI SLIDE" },
            new EmoteEntry { Index = 40, Category = "COMMISSIONS 3", Name = "RUNNING MAN" },
            new EmoteEntry { Index = 41, Category = "COMMISSIONS 3", Name = "ZANY" },
            new EmoteEntry { Index = 42, Category = "COMMISSIONS 3", Name = "PUMPERNICKEL" },
            new EmoteEntry { Index = 43, Category = "COMMISSIONS 3", Name = "PONY UP" },
            new EmoteEntry { Index = 44, Category = "COMMISSIONS 3", Name = "HULA" },
            new EmoteEntry { Index = 45, Category = "COMMISSIONS 4", Name = "NEVER GONNA'" },
            new EmoteEntry { Index = 46, Category = "COMMISSIONS 4", Name = "SAY SO" },
            new EmoteEntry { Index = 47, Category = "COMMISSIONS 4", Name = "TAKE IT SLOW" },
            new EmoteEntry { Index = 48, Category = "COMMISSIONS 4", Name = "MACARENA" },
            new EmoteEntry { Index = 49, Category = "COMMISSIONS 4", Name = "CUPID'S ARROW" },
            new EmoteEntry { Index = 50, Category = "COMMISSIONS 4", Name = "GANGNAM STYLE" },
            new EmoteEntry { Index = 51, Category = "COMMISSIONS 4", Name = "REAL SLIM SHADY" },
            new EmoteEntry { Index = 52, Category = "COMMISSIONS 4", Name = "PARTY HIPS" },
            new EmoteEntry { Index = 53, Category = "COMMISSIONS 5", Name = "OUT WEST" },
            new EmoteEntry { Index = 54, Category = "COMMISSIONS 5", Name = "MY WORLD" },
            new EmoteEntry { Index = 55, Category = "COMMISSIONS 5", Name = "JAKE BUG DANCE" },
            new EmoteEntry { Index = 56, Category = "COMMISSIONS 5", Name = "MIKU MIKU BEAM" }
        };

        private readonly object emoteCatalogLock = new object();
        private List<EmoteEntry> allEmotes = new List<EmoteEntry>(DefaultEmotes);
        private List<string> emoteCategories = BuildEmoteCategoryList(DefaultEmotes);
        public int SelectedEmoteCategoryIdx = 0;

        private static List<string> BuildEmoteCategoryList(IReadOnlyList<EmoteEntry> entries)
        {
            var cats = new List<string> { "ALL" };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Count; i++)
            {
                string c = string.IsNullOrEmpty(entries[i].Category) ? "EMOTES" : entries[i].Category;
                if (seen.Add(c)) cats.Add(c);
            }
            return cats;
        }

        private readonly string baseDir;
        private readonly MenuConfig config;
        private TcpListener listener;
        private CancellationTokenSource cts;
        private readonly List<TcpClient> clients = new List<TcpClient>();
        private Process launchedEngine;
        private float nextSendTime;
        private float summonLaunchedAt = -10f;
        private string cachedSteamAppId;
        private string[] cachedRegions;
        private string lastLoggedPhotonDiag = "";
        private static bool cachedNscResolved;
        private static PropertyInfo cachedNscAppVerProp;
        private EngineConfigPayload cachedEngineConfig;
        private float nextEngineConfigRefreshAt;
        private string cachedEngineConfigRoom = "";
        private bool cachedEngineConfigConnected;

        private Func<string> menuCatalogProvider;
        private Func<string, string, int, bool> menuFeatureExecutor;
        private readonly object menuRemoteLock = new object();
        private readonly Queue<(string fid, string act, int didx)> pendingMenuRemoteActions = new Queue<(string, string, int)>();
        private volatile bool pendingMenuCatalogPush;
        private float lastMenuCatalogPushAt = -10f;

        public void RegisterMenuRemoteHooks(Func<string> catalogProvider, Func<string, string, int, bool> executor)
        {
            menuCatalogProvider = catalogProvider;
            menuFeatureExecutor = executor;
            pendingMenuCatalogPush = true;
        }
        private int[] cachedRoomActorNrs = Array.Empty<int>();
        private float nextRoomActorsRefreshAt;
        private int cachedRoomActorsCount = -1;
        private bool cachedRoomActorsInRoom;
        private readonly float[] lastColRayX = new float[32];
        private readonly float[] lastColRayY = new float[32];
        private readonly float[] lastColRayZ = new float[32];
        private readonly bool[] lastColRayValid = new bool[32];

        // Customizable ii's Stupid Menu Bees (Mode 9) + Ghost Blink (Mode 122)
        public static readonly string[] BeeStyleLabels = { "ii's Stupid Bees (TP)", "Ghost BEES (Flight)", "Hybrid (TP + Buzz)" };
        public static readonly float[] BeeTeleportDelayValues = { 0.15f, 0.35f, 0.55f, 0.777f, 1.25f, 2.0f, 3.5f };
        public static readonly string[] BeeTeleportDelayLabels = { "0.15s (Chaos)", "0.35s (Fast)", "0.55s", "0.777s (ii Exact)", "1.25s", "2.0s", "3.5s (Slow)" };
        public static readonly float[] BeeTeleportHeightValues = { 0.0f, 0.5f, 1.0f, 1.5f, 2.2f };
        public static readonly string[] BeeTeleportHeightLabels = { "0.0m (Inside)", "0.5m (Tight)", "1.0m (ii Exact)", "1.5m (High)", "2.2m (Hover)" };
        public int BeeStyle = 0;
        public int BeeTeleportDelayIdx = 3;
        public int BeeTeleportHeightIdx = 2;
        public bool BeeSyncAll = false;
        public bool BeeIncludeMe = false;
        public static readonly float[] GhostBlinkSpeedValues = { 0.35f, 0.75f, 1.35f, 2.5f };
        public static readonly string[] GhostBlinkSpeedLabels = { "0.35s (Chaos)", "0.75s (Fast)", "1.35s (Creepy)", "2.5s (Slow Dread)" };
        public int GhostBlinkSpeedIdx = 2;
        private int cachedColorRpcIndex = -2;
        private int cachedReportTagRpcIndex = -2;
        private static FieldInfo activeNetHandlerField;
        private static bool activeNetHandlerFieldResolved;
        private static GameModeSerializer cachedGameModeSerializer;
        private static float nextGameModeScanAt;
        private static int[] cachedInfectedActors = Array.Empty<int>();
        private static float nextInfectedScanAt;

        // Cached map collision arrays (20 Hz throttle when no active physics proxies)
        private float nextMapColAt;
        private float cachedPlayerFloorY;
        private float cachedPlayerSurfaceY;
        private bool cachedHasPlayerFloor;
        private float[] cachedSlotFloorY;
        private float[] cachedSlotSurfaceY;
        private Vector3[] cachedSlotColPos;
        private Vector3[] cachedSlotColNorm;
        private Vector3[] cachedSlotGroundNorm;

        // Non-blocking outbound TCP writer queue
        private readonly object sendQueueLock = new object();
        private readonly Queue<byte[]> sendQueue = new Queue<byte[]>(8);
        private volatile byte[] latestFastLegPacket;
        private byte[] latestSyncLegPacket;
        private Vector3 lastFastLegSamplePos;
        private float lastFastLegSampleTime;
        private float lastFastLegPushAt = -10f;
        private bool hasLastFastLegSample;
        private readonly AutoResetEvent sendSignal = new AutoResetEvent(false);
        private Thread sendThread;
        private volatile bool sendThreadStop;
        private bool steamVrDriveUnavailable;
        private string lastRoom;
        private string lastRegion;

        private readonly object telemetryLock = new object();
        private readonly List<string> recentLogs = new List<string>();
        private string[] engineBotLines = Array.Empty<string>();
        private volatile bool helloPending;
        private string lastPresencePushSig = "";
        private float nextPresencePushAt = -10f;
        private volatile bool presencePushImmediate;
        private float nextAutoLaunchCheckAt = 4f;
        public bool AutoConnectOnLaunch = true;
        private bool manualDisconnectRequested;
        private bool autoSummonedOnce;

        // Live bot position/velocity/rotation cache from BotEngine for Gorilla Tag map floor & Unity RigPhysics proxies
        private int[] lastBotSlots = Array.Empty<int>();
        private int[] lastBotActors = Array.Empty<int>();
        private float[] lastBotPx = Array.Empty<float>();
        private float[] lastBotPy = Array.Empty<float>();
        private float[] lastBotPz = Array.Empty<float>();
        private float[] lastBotVx = Array.Empty<float>();
        private float[] lastBotVy = Array.Empty<float>();
        private float[] lastBotVz = Array.Empty<float>();
        private float[] lastBotRx = Array.Empty<float>();
        private float[] lastBotRy = Array.Empty<float>();
        private float[] lastBotRz = Array.Empty<float>();
        private float[] lastBotRw = Array.Empty<float>();
        private int[] lastBotPhys = Array.Empty<int>();
        private int[] lastBotPhysSeq = Array.Empty<int>();
        private bool anyBotPhysics;

        // Real Unity 6 Rigidbody + SphereCollider physics proxies)
        private sealed class BotPhysicsProxy
        {
            public GameObject Go;
            public SphereCollider Col;
            public Rigidbody Rb;
            public int Epoch;
            public bool Settled;
            public float SettleTimer;
            public Vector3 SettleAnchor;
            public float LastSeenRealtime;
        }

        private readonly Dictionary<int, BotPhysicsProxy> physicsProxies = new Dictionary<int, BotPhysicsProxy>();
        private readonly List<int> proxyRemoveScratch = new List<int>();
        private PhysicsMaterial sharedBotPhysMat;
        private static int cachedPhysicsLayer = -1;
        private float lastPlayerSurfaceY = 11.9f;
        private Vector3 lastPlayerBodyPos;
        private bool hasLastPlayerBodyPos;

        public bool Summoned { get; private set; }
        public string StatusMessage { get; private set; } = "Waiting for BotEngine.exe";
        public string LatestLogLine { get; private set; } = "No logs yet — open BotEngine.exe or Summon.";
        public int EngineAccounts { get; private set; }
        public int EngineReadyAccounts { get; private set; }
        public int EngineJoinedCount { get; private set; }
        public int EngineTotalBots { get; private set; }
        public string EngineRoom { get; private set; } = "";
        public int EngineProtoVer { get; private set; }
        public int EngineMode { get; private set; }
        private bool warnedOldEngineProto;
        private volatile string pendingRememberEnginePath;
        public int ConnectedClientCount
        {
            get { lock (clients) return clients.Count; }
        }

        // Mini-Map Bot Radar HUD (#10)
        public bool RadarEnabled = false;
        public int RadarRangeIdx = 1; // 0=12m, 1=25m, 2=45m
        public static readonly float[] RadarRangePresets = { 12f, 25f, 45f };
        public static readonly string[] RadarRangeLabels = { "12m (Close)", "25m (Medium)", "45m (Wide)" };
        public float GetRadarRangeMeters() => RadarRangePresets[Mathf.Clamp(RadarRangeIdx, 0, RadarRangePresets.Length - 1)];

        public sealed class BotInspectorEntry
        {
            public int Slot;
            public int ActorNr;
            public string Label;
            public Vector3 Position;
            public int ActionIdx;
            public bool HasCustomOverride;
        }

        public bool TryGetDetectedTrainBounds(out Bounds bounds)
        {
            bounds = detectedTrainOrigBounds;
            return detectedTrainBoundsValid;
        }

        public List<BotInspectorEntry> GetBotInspectorList()
        {
            var list = new List<BotInspectorEntry>();
            lock (telemetryLock)
            {
                int n = lastBotPx == null ? 0 : Math.Min(lastBotPx.Length, Math.Min(lastBotPy.Length, lastBotPz.Length));
                for (int i = 0; i < n; i++)
                {
                    int slot = (lastBotSlots != null && i < lastBotSlots.Length) ? lastBotSlots[i] : i;
                    int actor = (lastBotActors != null && i < lastBotActors.Length) ? lastBotActors[i] : 0;
                    string line = (engineBotLines != null && i < engineBotLines.Length) ? engineBotLines[i] : $"Bot #{slot}";
                    bool hasOvr = SlotOverrides.TryGetValue(slot, out var ov) && ov != null && ov.enabled;
                    int actionIdx = hasOvr ? ov.action : Mode;
                    list.Add(new BotInspectorEntry
                    {
                        Slot = slot,
                        ActorNr = actor,
                        Label = string.IsNullOrWhiteSpace(line) ? $"Bot #{slot}" : line,
                        Position = new Vector3(lastBotPx[i], lastBotPy[i], lastBotPz[i]),
                        ActionIdx = actionIdx,
                        HasCustomOverride = hasOvr
                    });
                }
            }
            return list;
        }

        internal struct LocalBotRenderPose
        {
            public int ActorNr;
            public int Slot;
            public Vector3 Pos;
            public Quaternion BodyRot;
            public Quaternion HeadRot;
            public Vector3 LHandPos;
            public Quaternion LHandRot;
            public Vector3 RHandPos;
            public Quaternion RHandRot;
            public int HandPosition;
            public bool UsingNewIK;
            public Quaternion TargetBodyRot;
            public Vector3 LeftElbowDir;
            public Vector3 RightElbowDir;
            public long ReceivedTicks;
        }

        private readonly Dictionary<int, LocalBotRenderPose> localBotRenderPoses = new Dictionary<int, LocalBotRenderPose>();

        internal bool TryGetLocalBotRenderPose(int actorNr, out LocalBotRenderPose pose)
        {
            pose = default;
            if (actorNr <= 0) return false;
            lock (telemetryLock)
            {
                if (!localBotRenderPoses.TryGetValue(actorNr, out var p)) return false;
                double ageSec = (double)(System.Diagnostics.Stopwatch.GetTimestamp() - p.ReceivedTicks) / System.Diagnostics.Stopwatch.Frequency;
                if (ageSec < 0.0 || ageSec > 0.35) return false;
                pose = p;
                return true;
            }
        }

        public Vector3[] GetBotPositionsSnapshot()
        {
            lock (telemetryLock)
            {
                if (lastBotPx == null || lastBotPy == null || lastBotPz == null)
                    return Array.Empty<Vector3>();
                int n = Math.Min(lastBotPx.Length, Math.Min(lastBotPy.Length, lastBotPz.Length));
                if (n <= 0) return Array.Empty<Vector3>();
                var copy = new Vector3[n];
                for (int i = 0; i < n; i++)
                    copy[i] = new Vector3(lastBotPx[i], lastBotPy[i], lastBotPz[i]);
                return copy;
            }
        }

        // Core bot settings
        public int BotCount = 4;
        public int Mode = 5; // Walk Sim Follow by default when moving
        public int Radius = 3;
        public int OrbitSpeed = 6;
        public int WalkSpeed = 8;
        public float OrbitYOffset = 0f;
        public int OrbitStyle = 0; // 0=Auto (By Bot Count), 1=Single Auto-Ring, 2=Multi-Ring, 3=Classic Fixed
        public int FormationControlMode = 0; // 0=Follow Target only, 1=Joystick Only
        public float FollowSpacing = 0.52f;
        public bool FormationColorTheme = false;
        public bool OrbitAutoDance = false;
        public float EmoteSpeed = 1.0f;
        public int EmoteVolume = 5; // 1..10 (10%..100%)
        public string Nickname = "BananaBot";

        // Targeting
        public int TargetMode = 0; // 0 = Me (LocalPlayer), 1 = Auto Other, 2 = Specific Actor
        public int TargetActor = 0;
        public string TargetLabel = "Me";

        // AI Mode (Voice Q&A + Male TTS + Autonomous WalkSim Pathfinding)
        public bool AiListenEnabled = false;
        public int AiListenMode = 0; // 0=All Players, 1=Target Only, 2=Selected People
        public int AiPersona = 0;    // 0=Chill Teammate, 1=Fast Roast, 2=Hype Announcer, 3=Whispering Ghost
        public int AiHandShapeMode = 0; // 0=Auto, 1=Circle, 2=Heart, 3=Triangle, 4=Square, 5=Star, 6=Infinity, 7=Arrow, 8=Big/Small, 9=Talk
        public int AiConvoMode = 0;     // 0=Auto Pairs, 1=Group Circle, 2=Custom Partner
        public int AiConvoTopic = 0;    // 0=Random Mix, 1=Gorilla Tag, 2=Comedy/Roasts, 3=Space/Science, 4=Debates, 5=Shapes
        public bool AiVoiceCommands = true;
        public readonly List<string> AiAllowedList = new List<string>();
        public int SkyShapeMode = 1; // 0=Auto Cycle, 1=Heart, 2=Star, 3=Crown, 4=Arrow
        public int TourStopIndex = 0;
        public int VoiceFilterMode = 0;
        public int CatapultSeq = 0;
        public float BridgeSlope = 0.28f;
        public int BipedalGait = 0;
        public bool NemesisPuppetRide = false;
        public List<Vector3> CustomFormationOffsets = new List<Vector3>();

        // Bot Tag Mods (ii's Stupid Menu-style automated tagging)
        public bool TagAll;
        public bool TagAura;
        public float TagAuraRadius = 4.5f;
        public bool TagTarget;
        public bool FlickTag;
        public bool AutoInfectBots;
        public bool TagNeverMe = true;
        public int TagGunActor;
        public int TagGunSeq;
        public string TagGunTargetName = "";

        // Ghost Persona Pack (Mode 95), Ghost Event Sequencer (Mode 97) & Music DJ
        public int GhostPersona = 0;
        public int GhostSeqTrigger = 0;
        public bool BetaEmoteWaveDelay = false;
        public bool BetaMirrorDancers = false;
        public bool BetaFreezeFrame = false;
        public bool DjAutoDance = false;

        public void TriggerGhostSequence()
        {
            Mode = 97;
            GhostSeqTrigger++;
            StatusMessage = "Ghost Event Sequencer started";
            PushStateImmediate();
        }

        public void SendDjCommand(string op, int index = -1, bool flag = false, string url = "")
        {
            string escOp = (op ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
            string escUrl = (url ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "");
            BroadcastLine($"{{\"t\":\"dj\",\"op\":\"{escOp}\",\"idx\":{index},\"flag\":{(flag ? "true" : "false")},\"url\":\"{escUrl}\"}}\n");
        }

        public void TriggerBotTagGun(int actorNr, string nick)
        {
            if (actorNr <= 0) return;
            TagGunActor = actorNr;
            TagGunTargetName = string.IsNullOrEmpty(nick) ? $"#{actorNr}" : nick;
            TagGunSeq++;
            StatusMessage = $"Tag Gun -> {TagGunTargetName}";
            PushStateImmediate();
        }

        public void FireCatapult()
        {
            CatapultSeq++;
            StatusMessage = "Catapult launched!";
            PushStateImmediate();
        }

        public void SendProfileSave(string name)
        {
            string clean = string.IsNullOrWhiteSpace(name) ? "Default" : name.Trim();
            string esc = clean.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
            BroadcastLine($"{{\"t\":\"profile_save\",\"name\":\"{esc}\"}}\n");
            AddLocalLog($"Saved profile '{clean}' on BotEngine.");
        }

        public void SendProfileLoad(string name)
        {
            string clean = string.IsNullOrWhiteSpace(name) ? "Default" : name.Trim();
            string esc = clean.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
            BroadcastLine($"{{\"t\":\"profile_load\",\"name\":\"{esc}\"}}\n");
            AddLocalLog($"Loading profile '{clean}' on BotEngine.");
        }

        public static readonly string[] AiListenModeLabels =
        {
            "All Players", "Target Only", "Selected People"
        };
        public static readonly string[] AiHandShapeLabels =
        {
            "Auto from Speech", "Circle", "Heart", "Triangle", "Square", "Star", "Infinity", "Arrow", "Big / Small", "Expressive Talk"
        };
        public static readonly string[] AiConvoModeLabels =
        {
            "Auto Pairs", "Group Circle", "Custom Partner"
        };
        public static readonly string[] AiConvoTopicLabels =
        {
            "Random Mix", "Gorilla Tag", "Comedy & Roasts", "Space & Science", "Gaming Debates", "Shapes Show-and-Tell"
        };

        public void SetSlotAiPartner(int slot, int partnerSlot)
        {
            if (slot < 0 || slot >= 10) return;
            if (!SlotOverrides.TryGetValue(slot, out var ov) || ov == null)
            {
                ov = new SlotOverridePayload();
                SlotOverrides[slot] = ov;
            }
            ov.enabled = true;
            ov.action = 48; // Mode 46: AI Bot-to-Bot Conversation
            ov.aiPartnerSlot = partnerSlot;
            AiConvoMode = 2; // Custom Partner
            StatusMessage = partnerSlot >= 0 ? $"Bot {slot} -> Bot {partnerSlot} (AI Chat)" : $"Bot {slot} -> Auto Pair";
            PushStateImmediate();
        }
        public static readonly string[] SkyShapeLabels =
        {
            "Auto Cycle", "Heart", "Star", "Crown", "Arrow"
        };
        public static readonly string[] TourStopLabels =
        {
            "Stump", "Stump Ramp", "Forest Gazebo", "Treehouse", "Slide", "Bridge"
        };
        private static readonly Vector3[] ForestTourLandmarks =
        {
            new Vector3(-67.9f, 11.9f, -84.2f), // Stump
            new Vector3(-64.2f, 8.2f, -72.0f),  // Stump Ramp
            new Vector3(-52.5f, 3.6f, -58.0f),  // Forest Gazebo
            new Vector3(-42.5f, 6.2f, -68.5f),  // Treehouse
            new Vector3(-56.0f, 3.7f, -45.5f),  // Slide
            new Vector3(-68.5f, 3.8f, -52.5f)   // Bridge
        };

        public string GetAiAllowedCsv() => string.Join(", ", AiAllowedList);

        public string ToggleTargetInAiWhitelist()
        {
            string token = (TargetMode == 2 && !string.IsNullOrEmpty(TargetLabel) && !string.Equals(TargetLabel, "Me", StringComparison.OrdinalIgnoreCase))
                ? TargetLabel
                : (TargetMode == 2 && TargetActor > 0 ? $"#{TargetActor}" : "Me");
            return ToggleAiAllowedToken(token);
        }

        public string ToggleAiAllowedToken(string token)
        {
            string clean = (token ?? "").Trim();
            if (clean.Length == 0) return "";
            int idx = AiAllowedList.FindIndex(x => string.Equals(x, clean, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                AiAllowedList.RemoveAt(idx);
                StatusMessage = $"AI muted {clean}";
                PushStateImmediate();
                return $"Muted {clean}";
            }
            AiAllowedList.Add(clean);
            AiListenMode = 2;
            AiListenEnabled = true;
            StatusMessage = $"AI listening to {clean}";
            PushStateImmediate();
            return $"Added {clean}";
        }

        public void ClearAiAllowedUsers()
        {
            AiAllowedList.Clear();
            StatusMessage = "AI whitelist cleared";
            PushStateImmediate();
        }

        public void GetAiUserPickerOptions(out string[] labels, out string[] tokens)
        {
            var lList = new List<string> { "Clear Selected Users" };
            var tList = new List<string> { "__CLEAR__" };

            bool meAllowed = AiAllowedList.Exists(x => string.Equals(x, "Me", StringComparison.OrdinalIgnoreCase) || string.Equals(x, "You", StringComparison.OrdinalIgnoreCase));
            lList.Add($"{(meAllowed ? "✓" : "○")} Me (Local Player)");
            tList.Add("Me");

            try
            {
                var others = PhotonNetwork.PlayerListOthers;
                if (others != null)
                {
                    for (int i = 0; i < others.Length; i++)
                    {
                        var p = others[i];
                        if (p == null) continue;
                        string nick = (p.NickName ?? "").Trim();
                        string actorTok = $"#{p.ActorNumber}";
                        string tok = nick.Length > 0 ? nick : actorTok;
                        bool allowed = AiAllowedList.Exists(x =>
                            string.Equals(x, tok, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(x, actorTok, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(x, p.ActorNumber.ToString(), StringComparison.OrdinalIgnoreCase));
                        string disp = nick.Length > 0 ? $"{nick} ({actorTok})" : $"Player {actorTok}";
                        lList.Add($"{(allowed ? "✓" : "○")} {disp}");
                        tList.Add(tok);
                    }
                }
            }
            catch { }

            labels = lList.ToArray();
            tokens = tList.ToArray();
        }

        public void NextTourStop()
        {
            TourStopIndex = (TourStopIndex + 1) % TourStopLabels.Length;
            StatusMessage = $"Tour Stop: {TourStopLabels[TourStopIndex]}";
            PushStateImmediate();
        }

        public static readonly string[] AiQuickQuestions =
        {
            "Hello! Who are you?",
            "Tell me a joke!",
            "What time is it?",
            "What is 12 plus 34?",
            "How do you Lucio run?",
            "Tell me a fun fact!",
            "Flip a coin!",
            "What is your favorite map?"
        };

        public static readonly string[] AiQuickPrompts =
        {
            "What's up? Who's near you?",
            "Tell me a quick joke!",
            "Roast me!",
            "How do you Lucio run?",
            "Tell me a fun fact!",
            "Flip a coin!",
            "What is your favorite map?"
        };

        public sealed class NearbyPlayerInfo
        {
            public int ActorNr;
            public string Name;
            public Vector3 Position;
            public float Distance;
            public string RelativeDesc;
            public bool IsLava;
        }

        public sealed class AiNavDebugSnapshot
        {
            public Vector3 LeadBotPos;
            public Vector3 LeadBotForward = Vector3.forward;
            public bool HasLeadBot;
            public Vector3 GoalPos;
            public bool HasGoal;
            public readonly List<Vector3> Waypoints = new List<Vector3>(32);
            public string StateLabel = "idle";
            public string MapAlertText = "";
            public float GoalDistMeters;
            public float StuckTimer;
            public int PathCount;
            public float LastPlanMs;
            public readonly List<NearbyPlayerInfo> NearbyPlayers = new List<NearbyPlayerInfo>(16);
        }

        public readonly AiNavDebugSnapshot AiNavDebug = new AiNavDebugSnapshot();
        public int ManualWalkToActorNr = -1;
        public string ManualWalkToName = "";
        public volatile bool AiEngineOnline;
        public volatile bool AiIsThinking;
        public volatile bool AiIsSpeaking;
        public volatile string AiActiveModel = "";
        public volatile string AiActiveBackend = "Local Ollama";
        public volatile int AiLastLatencyMs;
        public volatile bool AiModelWarm;
        public volatile bool AiIsPulling;
        public volatile string AiPullStatus = "";
        public volatile float AiAudioLevel;
        public volatile string AiLastSpeaker = "";
        public volatile string AiLastHeard = "";
        public volatile string AiLastReply = "";
        public volatile string AiSpatialContext = "";
        public float AiLastSpeakerAt = -999f;
        public string[] AiInstalledModels = Array.Empty<string>();
        private readonly object aiStatusLock = new object();

        public void SetAiLocalModel(string model)
        {
            string clean = (model ?? "").Trim();
            string esc = clean.Replace("\\", "\\\\").Replace("\"", "\\\"");
            BroadcastLine($"{{\"t\":\"ai_set_model\",\"model\":\"{esc}\"}}\n");
            AiLoggingGui.AddSystemLog(string.IsNullOrEmpty(clean) ? "Switched local model to Auto Fastest" : $"Selected local model: {clean}");
            PushStateImmediate();
        }

        public void PullFastAiModel(string model = "qwen2.5:0.5b")
        {
            string clean = string.IsNullOrWhiteSpace(model) ? "qwen2.5:0.5b" : model.Trim();
            string esc = clean.Replace("\\", "\\\\").Replace("\"", "\\\"");
            BroadcastLine($"{{\"t\":\"ai_pull_model\",\"model\":\"{esc}\"}}\n");
            AiLoggingGui.AddSystemLog($"Requested fast local model download: {clean}");
        }

        public void WarmupAiModel()
        {
            BroadcastLine("{\"t\":\"ai_warmup\"}\n");
        }

        public void SetAiWakeWord(string wake)
        {
            string clean = (wake ?? "").Trim();
            string esc = clean.Replace("\\", "\\\\").Replace("\"", "\\\"");
            BroadcastLine($"{{\"t\":\"ai_set_wake\",\"wake\":\"{esc}\"}}\n");
        }

        public void SetAiManualWalkTarget(int actorNr, string name)
        {
            ManualWalkToActorNr = actorNr;
            ManualWalkToName = name ?? "";
            if (actorNr > 0)
            {
                AiLoggingGui.AddSystemLog($"Pathfinding target locked: {ManualWalkToName}");
                if (Mode != 30 && Mode != 79 && Mode != 38)
                {
                    ClearConflictingMovementForModeSwitch();
                    Mode = 30;
                    PushStateImmediate();
                }
            }
            else
            {
                AiLoggingGui.AddSystemLog("Pathfinding target cleared — resuming free roam");
            }
        }

        private sealed class AiNavAgent
        {
            public Vector3 GoalPos;
            public Vector3 LastPlannedGoal;
            public bool HasGoal;
            public float NextGoalAt;
            public float NextPathAt;
            public readonly List<Vector3> Waypoints = new List<Vector3>();
            public int WpIndex;
            public Vector3 LastPos;
            public float StuckTimer;
            public string StateLabel = "wandering";
            public float LastPlanMs;
        }
        private readonly Dictionary<int, AiNavAgent> aiNavAgents = new Dictionary<int, AiNavAgent>();
        private static readonly int[] AiNbrDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] AiNbrDz = { 0, 0, 1, -1, 1, -1, 1, -1 };

        // Freeze & Mirror
        public bool FreezeBots = false;
        public bool CopyMovement = false;
        public int MirrorDelayPreset = 0; // 0=0s/+0.25s, 1=0s Flat, 2=0s/+0.50s, 3=0.1-2.0s Wave, 4=Reverse Stagger
        public float CopyDelaySeconds = 0.0f;
        public float CopyStepSeconds = 0.25f;
        public bool CopyStagger = true;

        // Pinned locations (bots stay stuck here while slotTargets contains valid entries)
        public readonly Dictionary<int, Vector3> SlotTargets = new Dictionary<int, Vector3>();
        public readonly Dictionary<int, Quaternion> SlotRotations = new Dictionary<int, Quaternion>();
        public int GrabMode = 0;
        public Vector3 GrabPos = Vector3.zero;

        // Pose & Physics
        public bool GrabBots = true;
        public bool GrabHands = true;
        public bool GrabHead = true;
        public bool AllowOthersGrab = true;
        public bool ThrowPhysics = true;
        public float ThrowStrength = 1.5f;
        public float PunchStrength = 1.8f;
        public bool GravityEnabled = true;
        public float GravityScale = 1.0f;
        public bool IsRidingConstruct = false;
        public float BarkFlySpeed = 12f;
        private float nextTrampolineBounceAt;
        private int lastCatapultSeqSeen;
        private float catapultLaunchAt = -1f;
        private bool prevMountGripDown;
        private bool prevDismountBtnDown;
        public int BodyPoseMode = 0;
        public int HeadPoseMode = 0;
        public float HeadPitch = 0f;
        public float HeadYaw = 0f;
        public float HeadRoll = 0f;
        public int BodySpinSpeed = 8;
        public int HeadSpinSpeed = 12;
        private volatile bool neckSnapSfxPending;

        // Emotes
        public int EmotePresetIdx = 0;
        public int ActiveEmote = -1;
        public bool LocalPlayerEmote;
        public int EmoteSeq = 0;
        public bool EmoteAudio = true;
        public bool ConcertAnchorActive = false;
        public bool LeggedEmotesAnchorAtSpawn = false;
        public bool LeggedPunchable = false;
        public bool PuppetMechMode = false;
        public Vector3 ConcertAnchorPos = Vector3.zero;
        public float ConcertAnchorYaw = 0f;
        public float ConcertAnchorGroundY = 0f;
        public int ConcertAnchorSeq = 0;

        // New Rig Poses, Gestures, Owl Stare, Rig FX, Live Appearance, Visualizer & Per-Bot Overrides
        public int RigPosePreset = 0;
        public int HandGesture = 0;
        public int OwlStareMode = 0; // 0=Off, 1=Target, 2=Nearest, 3=Eye Contact Only, 4=Stare At Gun, 5=Stare At All
        public Vector3 StarePoint = Vector3.zero;
        public int RigFxMode = 0;
        public int FlipStyle = 0;
        private int flipSeq;
        public int RigRecMode = 0;
        public bool RigRecStagger = true;
        private int rigRecSeq;
        private float rigRecStartTime;
        public int ColorMode = 0; // 0=Yellow/Custom, 1=Copy My Color, 2=Gradient, 3=Live Rainbow, 4..7=FX
        public Color CustomBotColor = new Color(1f, 1f, 0f, 1f);
        public float RainbowSpeed = 1.0f;
        public bool CopyTargetName = false;
        public bool VisualizerEnabled = false;
        public int VisualizerMode = 0; // 0=Off, 1=Classic Bounce, 2=Visualizer Ring
        public int VisualizerStrength = 3; // 1..5

        // Server-sided Forest Train Shrink & WearItAnyway-style expanded shrink boundary (ZERO teleporting)
        public bool BotTrainShrink = false;
        public bool LocalTrainShrink = false;
        public bool BotTrainVanillaKeepSmall = false;
        public bool LocalTrainVanillaKeepSmall = false;
        public int DetectedTrainMask { get; private set; } = 2;
        public float DetectedTrainScale { get; private set; } = 0.06f;
        public float DetectedTrainEase { get; private set; } = 0.33f;
        public bool DetectedTrainInstant { get; private set; }
        public bool HasDetectedTrainChanger { get; private set; }
        private Vector3 detectedTrainEnterPos;
        private bool detectedTrainEnterValid;
        private Bounds detectedTrainOrigBounds;
        private bool detectedTrainBoundsValid;
        private Component detectedTrainChanger;
        private float nextTrainScanAt;
        private float nextLocalMaskDirtyAt;
        private float localMaskReconfirmAt;
        private bool localShrinkApplied;
        private static FieldInfo fRigRemoteReplacementVoice;
        private static PropertyInfo pRigSpeakingLoudness;
        private static FieldInfo fSmMyType;
        private static FieldInfo fScMyTypeRef;
        private static Type tFreeHoverboardManager;
        private static PropertyInfo pFhmInstance;
        private static MethodInfo mFhmSendDrop;
        private static Type tRopeSwingManager;
        private static Type tGorillaRopeSwing;
        private static FieldInfo fRopeId;
        private static MethodInfo mRopeGetBone;
        private static Type tMovingSurface;
        private static MethodInfo mMsGetId;
        private static Type tRoomSystem;
        private static MethodInfo mRoomSendLaunch;
        private static Type tSnowballThrowable;
        private static Type tGrowingSnowball;
        private static FieldInfo fBdRightThrowables;
        private static MethodInfo mSnowballLaunchLocal;
        private static FieldInfo fProjCount;
        private static FieldInfo fRigBodyDock;
        private static FieldInfo fBdLeftThrowables;
        private static PropertyInfo pRigLeftThrowIdx;
        private static PropertyInfo pRigRightThrowIdx;
        private static MethodInfo mRigSetThrowColor;
        private static FieldInfo fRigLeftBracelet;
        private static FieldInfo fRigRightBracelet;
        private static MethodInfo mBraceletUpdateBeads;
        private static MethodInfo mBraceletPlayAppear;
        private static MethodInfo mRigEnableBuilderWatch;
        private static FieldInfo fRsBuilderWatch;
        private static FieldInfo fRsBraceletLeft;
        private static FieldInfo fRsBraceletBeads;
        private static FieldInfo fRsBraceletSelfIdx;
        private static FieldInfo fRsIsMicEnabled;
        private static FieldInfo fRigNonCosmLeft;
        private static FieldInfo fRigNonCosmRight;
        private static MethodInfo mNonCosmEnableItem;
        private static MethodInfo mRoomSendPlayerEffect;
        private static Type tPlayerEffectEnum;
        private static Type tStiltIdEnum;
        private static Type tRankedMgr;
        private static FieldInfo fRankedInstance;
        private static PropertyInfo pRankedInstance;
        private static PropertyInfo pRankedMaxRank;
        private static MethodInfo mRigIsInRankedMode;
        private static Type tCrittersMgr;
        private static FieldInfo fCrittersInstance;
        private static PropertyInfo pCrittersInstance;
        private static FieldInfo fCrittersLocalInZone;
        private static MethodInfo mCrittersLocalAuthority;
        private static MethodInfo mCrittersTriggerEvent;
        private static Type tCritterEventEnum;

        // Cached world RPC/view targets for BotEngine unmodded-visible features
        private int cachedFreeHbViewId;
        private int cachedDropBoardRpcIdx = -2;
        private int cachedNearRopeId = -1;
        private Vector3 cachedNearRopePos;
        private int cachedRopeSwingViewId;
        private int cachedRopeSetVelRpcIdx = -2;
        private int cachedNearSurfaceId = -1;
        private Vector3 cachedNearSurfacePos;
        private bool cachedNearSurfaceIsBlock;
        private int cachedPlaySplashRpcIdx = -2;
        private int cachedCosmeticTryonRpcIdx = -2;
        private int cachedPlayGeodeRpcIdx = -2;
        private int cachedOnHandTapRpcIdx = -2;
        private int cachedUpdateQuestScoreRpcIdx = -2;
        private int cachedUpdateRankedInfoRpcIdx = -2;
        private int cachedRankedMaxTier = 17;
        private readonly int[] cachedSurfaceMatIndices = new int[10];
        private bool surfaceMatIndicesInit;
        private int cachedThrowableIndex = -1;
        private float localTossArmUntil = 0f;
        private float nextWorldFxScanAt;
        private float lastLocalSplashAt = -10f;
        private float lastLocalSparkleAt = -10f;
        private float lastLocalTossAt = -10f;
        private float lastLocalDropBoardAt = -10f;
        private float lastLocalGeodeAt = -10f;
        private float lastLocalHandTapAt = -10f;
        private bool localHandTapLeftNext;
        private int localHandTapCycleCursor;
        private float lastLocalSnowBurstAt = -10f;
        private float lastLocalQuestScoreAt = -10f;
        private int localLastQuestScoreSent;
        private int lastLocalQuestScoreMode;
        private float lastLocalRankedBadgeAt = -10f;
        private int lastLocalRankedBadgeMode;
        private int localRankedCycleStep;
        private float lastLocalCrittersFxAt = -10f;
        private int localCrittersCycleCursor;
        private float lastLocalSnowBurstGunFireAt = -10f;
        private int activeSnowBurstGunActor;
        private GameObject snowBurstGunPointerGo;
        private LineRenderer snowBurstGunLine;
        private GameObject snowBurstGunReticle;
        private float lastLocalGtfxShowAt = -10f;
        private int localGtfxShowStep;
        private float lastLocalSplashAuraAt = -10f;
        private readonly HashSet<Renderer> stealthHiddenRenderers = new HashSet<Renderer>();
        private int cachedLocalHandFireMask;
        private Vector3 cachedLocalRHandFirePos;
        private Vector3 cachedLocalRHandFireDir = Vector3.forward;
        private Vector3 cachedLocalLHandFirePos;
        private Vector3 cachedLocalLHandFireDir = Vector3.forward;
        private bool wasLocalGrounded = true;
        private bool localFxBraceletDirty = true;
        private int lastLocalBraceletMode = -1;
        private bool lastLocalBraceletLeft;
        private bool lastLocalBuilderWatch;
        private int lastLocalSnowballMode = -1;
        private bool lastLocalHoverboardHeld;
        private float nextLocalBraceletRefreshAt;
        private bool localBraceletSpamLeft;
        private float nextLocalBraceletParticleAt;
        private float nextLocalHbColorAt;
        private int localProjCounter;
        private static bool localMonkeVoiceRestore;
        private static bool localMonkePrevRepl;
        private static float localMonkePrevLoud;
        private static bool localTrainPosRestore;
        private static Vector3 localTrainSavedPos;
        private static bool localTrainPulseActive;
        private static bool localTrainPrimed;
        private static float localTrainNextPhaseAt;
        private static bool localTrainWasEnabled;

        // Unmodded-visible Bot FX state
        public int BotHoverboardMode = 0; // 0=Off, 1=Hold Right, 2=Hold Left, 3=Surf Underfoot, 4=Spin Finger, 5=Rainbow Surf
        public int BotHoverboardSkinActor = 0;
        public int BotBraceletMode = 0;   // 0=Off, 1=Rainbow, 2=Gold Banana, 3=Squad Sync, 4=Sparkle Cycle
        public bool BotBraceletLeft = false;
        public bool BotBuilderWatch = false;
        public int BotMonkeFaceMode = 0;  // 0=Off, 1=Monke Chatter, 2=Shocked Eyes, 3=Auto Reactive
        public bool BotExpressiveIk = false;
        public int BotSnowballMode = 0;   // 0=Off, 1=Hold Right, 2=Hold Both, 3=Juggle & Toss, 4=Rapid Hand Fire, 5=Stealth From My Hand
        public bool BotStealthAutoFire = false;
        public bool BotAutoSplash = false;
        public bool BotAutoSparkle = false;
        public bool BotSparkleLoop = false;
        public bool BotHighFiveFx = false;
        public int BotHandTapFxMode = 0;  // 0=Off, 1..7=Surface, 8=Cycle All
        public bool BotGeodeFx = false;
        public int BotSnowBurstFx = 0;    // 0=Off, 1=On Bots, 2=On Me, 3=On Target
        public bool BotSplashAura = false;
        public bool BotGtfxShow = false;
        public int BotFootstepTrailMode = 0; // 0=Off, 1..10=Surface, 11=Cycle All
        public bool BotWaterWalkTrail = false;
        public bool BotBeatSyncFx = false;
        public bool BotHoverboardRampDrop = false;
        public bool BotEmoteFreeze = false;
        public bool PcAudioLoopback = false;

        // Custom Projectile Color (Bot-launched + Stealth From My Hand + Local, Beta)
        public int ProjectileColorMode = 2;
        public Color CustomProjectileColor = new Color(1f, 0.85f, 0.1f, 1f);
        public static readonly string[] ProjectileColorModeLabels =
        {
            "Match Bot Color", "Custom RGB", "Rainbow", "White (Classic)", "Banana Gold",
            "Crimson Fire", "Electric Cyan", "Toxic Lime", "Hot Pink", "Midnight Purple", "Strobe Random"
        };

        // 19 Approved Unmodded-Visible Beta FX Extensions (excluding #5 Drum Solo)
        public int BotStatusParticleAura = 0; // #1 0=Off, 1=Rock, 2=Lava, 3=Ice, 4=Snowflakes, 5=Cycle All
        public static readonly string[] StatusParticleAuraLabels = { "Off", "Rock", "Lava", "Ice", "Snowflakes", "Cycle All" };
        public bool BotGoldWaveChoreo = false; // #2
        private int questPointsChimeSeq;       // #3
        public bool BotQuestChimeLoop = false; // #3
        public bool LocalCauldronLoop = false; // #4
        public int BotSelfInstrRiffMode = 0;   // #6 0=Off, 1=Scale Up, 2=Chord Arp, 3=Random Riff
        public int LocalSelfInstrRiffMode = 0; // #6
        public static readonly string[] SelfInstrRiffLabels = { "Off", "Scale Up", "Chord Arp", "Random Riff" };
        public int BotHandTapBeatboxMode = 0;   // #7 0=Off, 1=Wood/Bongo, 2=Crystal Chimes, 3=Metal Tech, 4=Full Mix
        public int LocalHandTapBeatboxMode = 0; // #7
        public static readonly string[] HandTapBeatboxLabels = { "Off", "Wood & Bongo", "Crystal Chimes", "Metal Tech", "Full Mix" };
        public bool BotStiltTapSparkles = false;   // #8
        public bool LocalStiltTapSparkles = false; // #8
        public bool LocalVStumpVfxLoop = false;    // #9
        public bool LocalKioskVfxLoop = false;     // #10
        public bool LocalMaterialCyclerFlash = false; // #11
        public bool BotNonCosmHandFlash = false;   // #15
        public bool LocalNonCosmHandFlash = false; // #15
        public bool LocalSodaBubbleLoop = false;   // #17
        public bool LocalCrystalPulseLoop = false; // #18
        public bool LocalFlagCycleLoop = false;    // #19
        public bool BotRainbowImpactBurst = false; // #20
        public bool LocalRainbowImpactBurst = false; // #20

        private int cachedPlayHandTapRpcIdx = -2;
        private int cachedPlaySelfInstrRpcIdx = -2;
        private int cachedNonCosmHandRpcIdx = -2;
        private int cachedUpdateNativeSizeRpcIdx = -2;
        private int cachedSubCosmCycleRpcIdx = -2;
        private int cachedSubCosmSignalRpcIdx = -2;
        private int cachedPlayDrumRpcIdx = -2;

        // Approved Networked World & Rig Features (1,2,3,6,7,8,9,11,12,13,14,15,16) + VR Size Changer Controls
        public static readonly string[] BetaNativeSizeLabels =
        {
            "Normal (1.0x)", "Ant (0.15x)", "Tiny (0.35x)", "Mini (0.60x)", "Small (0.80x)"
        };
        public static readonly float[] BetaNativeSizeValues = { 1.0f, 0.15f, 0.35f, 0.60f, 0.80f };
        public static readonly string[] OwnerNativeSizeLabels =
        {
            "Normal (1.0x)", "Ant (0.15x)", "Tiny (0.35x)", "Mini (0.60x)", "Small (0.80x)",
            "Tall (1.5x) [OWNER]", "Big (2.0x) [OWNER]", "Giant (3.5x) [OWNER]", "Colossus (6.0x) [OWNER]", "Titan (10.0x) [OWNER]"
        };
        public static readonly float[] OwnerNativeSizeValues = { 1.0f, 0.15f, 0.35f, 0.60f, 0.80f, 1.5f, 2.0f, 3.5f, 6.0f, 10.0f };
        public static readonly string[] ScalePulseModeLabels = { "Off", "Breathing Wave", "Staggered Ripple", "Audio-Reactive" };
        public static readonly string[] BlocksPaintModeLabels = { "Off", "Rainbow Wave", "Random Palette" };

        public float LocalNativeSize = 1.0f;
        public bool LocalSizeChangerControls = false; // Right Trigger = Grow, Right Grip = Shrink, A Button = Reset
        public bool SizeChangerAlsoScaleBots = false;
        public float BotNativeSize = 1.0f;
        public bool BotNativeSizeEnabled = false;
        public int BotScalePulseMode = 0;

        public bool LocalPlayerEffectWaveLoop = false; // #3
        public bool LocalRopeOrchestraLoop = false;    // #6
        public bool LocalRopeSuperBoost = false;       // #7
        public bool LocalGiantSnowballs = false;       // #8
        public bool LocalSubCosmeticCycleLoop = false; // #11
        public bool BotSubCosmeticCycle = false;       // #11

        // Monke Blocks BuilderResizeWatch unmodded-visible sizeLayerMask (0=Off, 1=Shrink, 2=Grow)
        public static readonly string[] BlocksSizeModeLabels = { "Off (Normal)", "Shrink (Unmodded SS)", "Grow (Unmodded SS)" };
        public int LocalBlocksSizeMode = 0;
        public int BotBlocksSizeMode = 0;
        private int detectedBlocksShrinkMask = 2;
        private int detectedBlocksGrowMask = 1;
        private float lastBlocksSizeApplyAt = -10f;
        public bool LocalMapEffectsLoop = false;       // #12
        public bool LocalBalloonPopLoop = false;       // #13
        public bool LocalRcBumperLoop = false;         // #14
        public bool LocalGhostLabDoorsLoop = false;    // #15
        public int LocalBlocksPaintMode = 0;           // #16

        private int cachedSubCosmeticPackedId;
        private int localSubCosmStep;
        private bool localNativeSizeDirty;
        private float lastLocalNativeSizeRpcAt = -10f;
        private int lastNativeSizeRoomCount = -1;
        private string lastNativeSizeRoomName = "";
        private float lastLocalNativeSizePeriodicAt = -10f;
        private bool wasResetAButtonHeld;
        private float lastPlayerEffectAt = -10f;
        private int playerEffectWaveCursor;
        private float lastLocalRopeWhipAt = -10f;
        private float lastLocalRopeBoostAt = -10f;
        private float lastGiantSnowballAt = -10f;
        private float lastLocalSubCosmAt = -10f;
        private float lastMapEffectAt = -10f;
        private int mapEffectCursor;
        private float lastBalloonPopAt = -10f;
        private float lastRcBumpAt = -10f;
        private float lastGhostLabDoorAt = -10f;
        private int ghostLabDoorCursor;
        private float lastBlocksPaintAt = -10f;
        private int blocksPaintCursor;
        private int blocksPaintMatCursor;
        private float lastProjTintAt = -10f;
        private int lastProjTintMode = -1;
        private Color lastProjTintColor = Color.clear;
        private float lastStatusAuraAt = -10f;
        private int statusAuraStep;
        private float lastQuestChimeAt = -10f;
        private float lastCauldronAt = -10f;
        private int cauldronIngIdx;
        private float lastLocalSelfInstrAt = -10f;
        private int localSelfInstrStep;
        private float lastLocalBeatboxAt = -10f;
        private int localBeatboxStep;
        private int localStiltFanStep;
        private float lastVStumpAt = -10f;
        private bool vStumpReturning;
        private float lastKioskAt = -10f;
        private float lastMatCyclerAt = -10f;
        private int matCyclerStep;
        private float lastBallistaAt = -10f;
        private float lastBarrelAt = -10f;
        private float lastMoleAt = -10f;
        private float lastLocalNonCosmAt = -10f;
        private bool localNonCosmOn;
        private bool localNonCosmLeft;
        private float lastGuardianAt = -10f;
        private float lastSodaBubbleAt = -10f;
        private float lastCrystalPulseAt = -10f;
        private int crystalPulseStep;
        private float lastFlagCycleAt = -10f;
        private int flagCycleIdx;
        private int flagColorStep = 1;
        private float lastLocalImpactAt = -10f;
        private MethodInfo mRoomSendPointsRedeemed;
        private MethodInfo mRoomSendImpactEffect;
        private bool extraFxReflectInit;

        private int dropBoardSeq;
        private int tossSnowballSeq;
        private int splashSeq;
        private int sparkleSeq;
        private int geodeSeq;

        // Unmodded-visible Local Menu User (SS) FX state
        public int LocalHoverboardMode = 0;
        public int LocalBraceletMode = 0;
        public bool LocalBraceletLeft = false;
        public bool LocalBuilderWatch = false;
        public int LocalMonkeFaceMode = 0; // 0=Off, 1=Monke Chatter, 2=Shocked Eyes
        public int LocalSnowballMode = 0;  // 0=Off, 1=Hold Right, 2=Hold Both
        public bool LocalRapidSnowball = false;
        public int SnowballFireRate = 1;   // 0=Normal, 1=Fast, 2=Rapid
        public float SnowballSpeed = 18f;  // 12..28
        public bool BotSnowballAimTarget = true;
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
        private float lastLocalRapidLeftAt = -10f;
        private float lastLocalRapidRightAt = -10f;
        private bool localPcRapidLeftNext;
        private bool lastLocalRapidArmed;

        public static readonly string[] HoverboardModeLabels = { "Off", "Hold Right", "Hold Left", "Surf Underfoot", "Spin Finger", "Rainbow Surf" };
        public static readonly string[] BraceletModeLabels = { "Off", "Rainbow", "Gold Banana", "Squad Sync", "Particle Spam [BETA]" };
        public static readonly string[] SafeBraceletModeLabels = { "Off", "Rainbow", "Gold Banana", "Squad Sync" };
        public static readonly string[] MonkeFaceModeLabels = { "Off", "Monke Chatter", "Shocked Eyes", "Auto Reactive" };
        public static readonly string[] LocalMonkeFaceLabels = { "Off", "Monke Chatter", "Shocked Eyes" };
        public static readonly string[] SnowballModeLabels = { "Off", "Hold Right", "Hold Both", "Juggle & Toss", "Rapid Hand Fire", "Stealth From My Hand", "Snowball Fountain", "Snowball Fireworks" };
        public static readonly string[] LocalSnowballLabels = { "Off", "Hold Right", "Hold Both" };
        public static readonly string[] SnowballFireRateLabels = { "Normal", "Fast", "Rapid" };
        public static readonly string[] SnowballSpeedLabels = { "Lob (12)", "Fast (18)", "Laser (28)" };
        public static readonly float[] SnowballSpeedPresets = { 12f, 18f, 28f };
        public static readonly string[] HandTapFxModeLabels = { "Off", "Snow", "Ice", "Crystal", "Water", "Metal", "Wood", "Leaves", "Glass", "Trampoline", "Stone", "Cycle All" };
        public static readonly string[] BotSnowBurstLabels = { "Off", "On Bots", "On Me", "On Target", "Lobby Wave" };
        public static readonly string[] QuestScoreModeLabels = { "Off", "100", "999", "9999", "Live Counter" };
        public static readonly string[] RankedBadgeModeLabels = { "Off", "Bronze (Low)", "Gold (Mid)", "Diamond (High)", "Max (4000 ELO)", "Cycle Tiers" };
        public static readonly string[] CrittersFxModeLabels = { "Off", "Stun Explosion", "Noise Maker", "Sticky Deploy", "Sticky Pop", "Cycle All" };
        private static BotBridgeClient activeInstance;
        private static int detectedTrainMaskStatic = 2;
        private static float detectedTrainScaleStatic = 0.06f;
        private static Component detectedTrainChangerStatic;
        private static Component virtualTrainChanger;
        private static readonly HashSet<int> expandedTrainColliderIds = new HashSet<int>();
        private static readonly Dictionary<int, Bounds> originalTrainBoundsByColId = new Dictionary<int, Bounds>();
        private static readonly Dictionary<int, float> remoteTrainShrinkActors = new Dictionary<int, float>();
        private static readonly Dictionary<int, int[]> remoteBotShrinkOwners = new Dictionary<int, int[]>();
        private static readonly Dictionary<int, float> remoteNativeSizeActors = new Dictionary<int, float>();
        private static readonly Dictionary<int, int[]> remoteBotNativeSizeOwners = new Dictionary<int, int[]>();
        private static readonly Dictionary<int, float> remoteCustomScaleActors = new Dictionary<int, float>();
        private static readonly object sizeSyncLock = new object();
        private static bool trainReflectInit;
        private static bool localTrainWritePatched;
        private static Harmony localTrainHarmony;
        private static Type tSizeGrabable;
        private static FieldInfo fGrabChangesSizeLayer;
        private static FieldInfo fGrabbedSizeLayerMask;
        private static PropertyInfo pSizeLayerMaskMask;
        private static Type tSizeChanger;
        private static PropertyInfo pScSizeLayerMask;
        private static PropertyInfo pScMinScale;
        private static FieldInfo fScMyType;
        private static FieldInfo fScStaticEasing;
        private static FieldInfo fScMaxScale;
        private static FieldInfo fScMinScale;
        private static FieldInfo fScAlwaysControl;
        private static FieldInfo fScAffectLayerA;
        private static FieldInfo fScAffectLayerB;
        private static FieldInfo fScAffectLayerC;
        private static FieldInfo fScAffectLayerD;
        private static FieldInfo fScEnterTrigger;
        private static FieldInfo fScMyCollider;
        private static MethodInfo mScAcceptRig;
        private static Type tSizeLayerChanger;
        private static FieldInfo fTriggerMyCollider;
        private static MethodInfo mPlayerSetNativeScale;
        private static MethodInfo mPlayerSetScaleMult;
        private static FieldInfo fPlayerSizeLayerMask;
        private static PropertyInfo pRigScaleMultiplier;
        private static PropertyInfo pRigSizeLayerMask;
        private static FieldInfo fRigSizeManager;
        private static Type tSizeManager;
        private static FieldInfo fSmTargetRig;
        private static FieldInfo fSmTargetPlayer;
        private static FieldInfo fSmTouchingChangers;
        private static PropertyInfo pSmCurrentSizeLayerMask;
        private static PropertyInfo pSmCurrentScale;
        private static FieldInfo fRigReliableState;
        private static MethodInfo mReliableSetIsDirty;
        private static PropertyInfo pReliableIsDirty;

        public static void SetRemoteTrainShrink(int actorNr, bool enabled, float scale)
        {
            if (actorNr <= 0) return;
            lock (sizeSyncLock)
            {
                if (enabled)
                    remoteTrainShrinkActors[actorNr] = Mathf.Clamp(scale, 0.03f, 0.90f);
                else
                    remoteTrainShrinkActors.Remove(actorNr);
            }
        }

        public static void SetRemoteBotShrink(int senderActor, bool enabled, float scale, int[] botActors)
        {
            if (senderActor <= 0) return;
            lock (sizeSyncLock)
            {
                if (remoteBotShrinkOwners.TryGetValue(senderActor, out int[] prev) && prev != null)
                {
                    for (int i = 0; i < prev.Length; i++)
                    {
                        if (prev[i] > 0) remoteTrainShrinkActors.Remove(prev[i]);
                    }
                    remoteBotShrinkOwners.Remove(senderActor);
                }
                if (enabled && botActors != null && botActors.Length > 0)
                {
                    float clamped = Mathf.Clamp(scale, 0.03f, 0.90f);
                    var saved = new List<int>(botActors.Length);
                    for (int i = 0; i < botActors.Length; i++)
                    {
                        int a = botActors[i];
                        if (a <= 0) continue;
                        remoteTrainShrinkActors[a] = clamped;
                        saved.Add(a);
                    }
                    if (saved.Count > 0)
                        remoteBotShrinkOwners[senderActor] = saved.ToArray();
                }
            }
        }

        public int[] GetOwnBotActorsSnapshot()
        {
            lock (telemetryLock)
            {
                if (lastBotActors == null || lastBotActors.Length == 0)
                    return Array.Empty<int>();
                return (int[])lastBotActors.Clone();
            }
        }

        public int GetBotActorNumberForSlot(int slot)
        {
            lock (telemetryLock)
            {
                if (lastBotActors == null || lastBotActors.Length == 0) return 0;
                if (lastBotSlots != null && lastBotSlots.Length == lastBotActors.Length)
                {
                    for (int i = 0; i < lastBotSlots.Length; i++)
                    {
                        if (lastBotSlots[i] == slot && lastBotActors[i] > 0)
                            return lastBotActors[i];
                    }
                }
                return 0;
            }
        }

        public int GetFirstActiveBotActorNumber()
        {
            lock (telemetryLock)
            {
                if (lastBotActors == null || lastBotActors.Length == 0) return 0;
                int bestSlot = int.MaxValue;
                int bestActor = 0;
                for (int i = 0; i < lastBotActors.Length; i++)
                {
                    int a = lastBotActors[i];
                    if (a <= 0) continue;
                    int sl = (lastBotSlots != null && i < lastBotSlots.Length) ? lastBotSlots[i] : i;
                    if (sl < bestSlot)
                    {
                        bestSlot = sl;
                        bestActor = a;
                    }
                }
                return bestActor;
            }
        }

        public int GetLegBotActorNumber()
        {
            if (InProcessPhotonBot.IsJoined && InProcessPhotonBot.ActorNumber > 0)
                return InProcessPhotonBot.ActorNumber;
            lock (telemetryLock)
            {
                if (lastBotActors == null || lastBotActors.Length == 0) return 0;
                if (lastBotSlots != null && lastBotSlots.Length == lastBotActors.Length)
                {
                    for (int i = 0; i < lastBotSlots.Length; i++)
                    {
                        if (lastBotSlots[i] == 0 && lastBotActors[i] > 0)
                            return lastBotActors[i];
                    }
                }
                for (int i = 0; i < lastBotActors.Length; i++)
                    if (lastBotActors[i] > 0) return lastBotActors[i];
                return 0;
            }
        }

        public static void SetRemoteNetworkScale(int actorNr, float scale)
        {
            if (actorNr <= 0) return;
            lock (sizeSyncLock)
            {
                if (Mathf.Abs(scale - 1f) < 0.01f)
                    remoteCustomScaleActors.Remove(actorNr);
                else
                    remoteCustomScaleActors[actorNr] = Mathf.Clamp(scale, 0.25f, 4.0f);
            }
        }

        public static void SetRemoteNativeSize(int actorNr, float scale, bool allowGrow)
        {
            if (actorNr <= 0) return;
            lock (sizeSyncLock)
            {
                float maxAllowed = allowGrow ? 10.0f : 1.0f;
                float clamped = float.IsFinite(scale) ? Mathf.Clamp(scale, 0.10f, maxAllowed) : 1.0f;
                if (Mathf.Abs(clamped - 1.0f) < 0.015f)
                    remoteNativeSizeActors.Remove(actorNr);
                else
                    remoteNativeSizeActors[actorNr] = clamped;
            }
        }

        public static void SetRemoteBotNativeSize(int senderActor, float scale, bool allowGrow, int[] botActors)
        {
            if (senderActor <= 0) return;
            lock (sizeSyncLock)
            {
                if (remoteBotNativeSizeOwners.TryGetValue(senderActor, out int[] prev) && prev != null)
                {
                    for (int i = 0; i < prev.Length; i++)
                        if (prev[i] > 0) remoteNativeSizeActors.Remove(prev[i]);
                    remoteBotNativeSizeOwners.Remove(senderActor);
                }
                float maxAllowed = allowGrow ? 10.0f : 1.0f;
                float clamped = float.IsFinite(scale) ? Mathf.Clamp(scale, 0.10f, maxAllowed) : 1.0f;
                if (Mathf.Abs(clamped - 1.0f) >= 0.015f && botActors != null && botActors.Length > 0)
                {
                    var saved = new List<int>(botActors.Length);
                    for (int i = 0; i < botActors.Length; i++)
                    {
                        int a = botActors[i];
                        if (a <= 0) continue;
                        remoteNativeSizeActors[a] = clamped;
                        saved.Add(a);
                    }
                    if (saved.Count > 0)
                        remoteBotNativeSizeOwners[senderActor] = saved.ToArray();
                }
            }
        }

        public float GetEffectiveLocalBotNativeSize(int slot, float now)
        {
            if (!BananaConsole.IsLocalOwnerAdmin) return 1.0f;
            float maxAllowed = 10.0f;
            if (BotScalePulseMode > 0)
            {
                float wave;
                switch (BotScalePulseMode)
                {
                    case 1:
                        wave = 0.5f + 0.5f * Mathf.Sin(now * 1.15f);
                        break;
                    case 2:
                        wave = 0.5f + 0.5f * Mathf.Sin(now * 1.35f + slot * 0.85f);
                        break;
                    default:
                        wave = 0.5f + 0.5f * Mathf.Sin(now * 0.90f + slot * 0.50f);
                        break;
                }
                float lo = 0.28f;
                float baseTarget = float.IsFinite(BotNativeSize) ? BotNativeSize : 1.0f;
                float hi = BananaConsole.IsLocalOwnerAdmin ? Mathf.Clamp(Mathf.Max(1.8f, baseTarget), 1.0f, 5.0f) : 1.0f;
                return Mathf.Clamp(lo + (hi - lo) * wave, 0.10f, maxAllowed);
            }
            if (BotNativeSizeEnabled)
            {
                float raw = float.IsFinite(BotNativeSize) ? BotNativeSize : 1.0f;
                return Mathf.Clamp(raw, 0.10f, maxAllowed);
            }
            return 1.0f;
        }

        internal int GetOwnBotSlot(int actorNr)
        {
            if (actorNr <= 0) return -1;
            lock (telemetryLock)
            {
                if (lastBotActors == null) return -1;
                for (int i = 0; i < lastBotActors.Length; i++)
                    if (lastBotActors[i] == actorNr) return i;
            }
            return -1;
        }

        public static void ClearRemoteSizeSync()
        {
            lock (sizeSyncLock)
            {
                remoteTrainShrinkActors.Clear();
                remoteBotShrinkOwners.Clear();
                remoteNativeSizeActors.Clear();
                remoteBotNativeSizeOwners.Clear();
                remoteCustomScaleActors.Clear();
            }
        }

        private static bool IsTrainShrinkLayerMask(int mask)
        {
            int want = detectedTrainMaskStatic > 0 ? detectedTrainMaskStatic : 2;
            return mask > 0 && (mask & 1) == 0 && (mask & want) != 0;
        }

        private static bool IsLocalAdminNetworkShrinkActive()
        {
            return BananaConsole.IsLocalAdmin &&
                   BananaConsole.Instance != null &&
                   BananaConsole.Instance.SyncNetworkScale &&
                   BananaConsole.Instance.AdminNetworkScale < 0.95f;
        }

        private static bool IsSizeManagerLocal(object sizeManager, out VRRig targetRig, out GTPlayer targetPlayer)
        {
            targetRig = null;
            targetPlayer = null;
            if (sizeManager == null) return false;
            try
            {
                if (fSmTargetPlayer != null)
                    targetPlayer = fSmTargetPlayer.GetValue(sizeManager) as GTPlayer;
                if (fSmTargetRig != null)
                    targetRig = fSmTargetRig.GetValue(sizeManager) as VRRig;
            }
            catch { }
            if (targetPlayer != null) return true;
            if (targetRig != null && (targetRig == VRRig.LocalRig || targetRig.isOfflineVRRig || targetRig.isLocal))
                return true;
            return false;
        }

        private static bool ShouldForceTrainShrink(object sizeManager, out float overrideScale)
        {
            overrideScale = detectedTrainScaleStatic;
            if (sizeManager == null) return false;
            bool isLocal = IsSizeManagerLocal(sizeManager, out VRRig targetRig, out GTPlayer _);
            if (isLocal)
            {
                if (activeInstance != null && activeInstance.LocalTrainShrink && BananaConsole.IsLocalBetaUser)
                {
                    overrideScale = detectedTrainScaleStatic;
                    return true;
                }
                return false;
            }

            if (targetRig != null)
            {
                int actorNr = 0;
                try { actorNr = targetRig.creator != null ? targetRig.creator.ActorNumber : 0; } catch { }
                if (actorNr > 0)
                {
                    lock (sizeSyncLock)
                    {
                        if (remoteTrainShrinkActors.TryGetValue(actorNr, out float rs))
                        {
                            overrideScale = rs;
                            return true;
                        }
                    }
                    if (activeInstance != null && activeInstance.BotTrainShrink && BananaConsole.IsLocalBetaUser && activeInstance.IsBotActor(actorNr))
                    {
                        overrideScale = detectedTrainScaleStatic;
                        return true;
                    }
                }
            }

            try
            {
                if (pSmCurrentSizeLayerMask != null)
                {
                    int mask = (int)pSmCurrentSizeLayerMask.GetValue(sizeManager, null);
                    if (IsTrainShrinkLayerMask(mask))
                    {
                        overrideScale = detectedTrainScaleStatic;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool IsRigProtectedFromShrinkExit(VRRig rig)
        {
            if (rig == null) return false;
            if (rig == VRRig.LocalRig || rig.isOfflineVRRig || rig.isLocal)
                return (activeInstance != null && activeInstance.LocalTrainShrink && BananaConsole.IsLocalBetaUser) || IsLocalAdminNetworkShrinkActive();

            int actorNr = 0;
            try { actorNr = rig.creator != null ? rig.creator.ActorNumber : 0; } catch { }
            if (actorNr > 0)
            {
                lock (sizeSyncLock)
                {
                    if (remoteTrainShrinkActors.ContainsKey(actorNr) || remoteNativeSizeActors.ContainsKey(actorNr))
                        return true;
                }
                if (activeInstance != null && activeInstance.BotTrainShrink && BananaConsole.IsLocalBetaUser && activeInstance.IsBotActor(actorNr))
                    return true;
            }
            try
            {
                if (IsTrainShrinkLayerMask(rig.SizeLayerMask))
                    return true;
            }
            catch { }
            return false;
        }

        private static bool IsCustomGameModeActive()
        {
            try
            {
                var gm = GorillaGameManager.instance;
                return gm != null && string.Equals(gm.GetType().Name, "CustomGameMode", StringComparison.Ordinal);
            }
            catch { return false; }
        }

        private static bool TryGetCustomNetworkScale(object sizeManager, out float targetScale)
        {
            targetScale = 1f;
            if (sizeManager == null) return false;
            // Inside Virtual Stump Custom Maps, CustomGameMode.GetRigScale supplies the scale directly
            // to avoid squaring/double-applying scaleMultiplier.
            if (IsCustomGameModeActive()) return false;
            if (IsSizeManagerLocal(sizeManager, out VRRig targetRig, out GTPlayer _))
            {
                if (activeInstance != null && BananaConsole.IsLocalOwnerAdmin && Mathf.Abs(activeInstance.LocalNativeSize - 1f) > 0.015f)
                {
                    targetScale = Mathf.Clamp(activeInstance.LocalNativeSize, 0.10f, 10.0f);
                    return true;
                }
                if (BananaConsole.Instance != null && BananaConsole.Instance.SyncNetworkScale)
                {
                    float sc = Mathf.Clamp(BananaConsole.Instance.AdminNetworkScale, 0.25f, 4.0f);
                    if (Mathf.Abs(sc - 1f) > 0.01f)
                    {
                        targetScale = sc;
                        return true;
                    }
                }
                return false;
            }

            if (targetRig != null)
            {
                int actorNr = 0;
                try { actorNr = targetRig.creator != null ? targetRig.creator.ActorNumber : 0; } catch { }
                if (actorNr > 0)
                {
                    lock (sizeSyncLock)
                    {
                        if (remoteNativeSizeActors.TryGetValue(actorNr, out float ns) && Mathf.Abs(ns - 1f) > 0.015f)
                        {
                            targetScale = ns;
                            return true;
                        }
                        if (remoteCustomScaleActors.TryGetValue(actorNr, out float rs) && Mathf.Abs(rs - 1f) > 0.01f)
                        {
                            targetScale = rs;
                            return true;
                        }
                    }
                    if (activeInstance != null && BananaConsole.IsLocalOwnerAdmin && (activeInstance.BotNativeSizeEnabled || activeInstance.BotScalePulseMode > 0))
                    {
                        int slot = activeInstance.GetOwnBotSlot(actorNr);
                        if (slot >= 0)
                        {
                            float bs = activeInstance.GetEffectiveLocalBotNativeSize(slot, Time.realtimeSinceStartup);
                            if (Mathf.Abs(bs - 1f) > 0.015f)
                            {
                                targetScale = bs;
                                return true;
                            }
                        }
                    }
                }
            }
            return false;
        }

        private static void SyncVirtualTrainChanger(float scale)
        {
            EnsureTrainReflection();
            if (tSizeChanger == null) return;
            try
            {
                if (virtualTrainChanger == null)
                {
                    var go = new GameObject("YBM_VirtualTrainSizeChanger");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    virtualTrainChanger = go.AddComponent(tSizeChanger);
                }
                int mask = detectedTrainMaskStatic > 0 ? detectedTrainMaskStatic : 2;
                float clamped = Mathf.Clamp(scale, 0.03f, 0.90f);
                if (fScMyType != null)
                    fScMyType.SetValue(virtualTrainChanger, fScMyType.FieldType.IsEnum ? Enum.ToObject(fScMyType.FieldType, 0) : (object)0);
                fScMinScale?.SetValue(virtualTrainChanger, clamped);
                fScMaxScale?.SetValue(virtualTrainChanger, 1f);
                fScStaticEasing?.SetValue(virtualTrainChanger, 0.25f);
                fScAlwaysControl?.SetValue(virtualTrainChanger, true);
                fScAffectLayerA?.SetValue(virtualTrainChanger, (mask & 1) != 0);
                fScAffectLayerB?.SetValue(virtualTrainChanger, (mask & 2) != 0);
                fScAffectLayerC?.SetValue(virtualTrainChanger, (mask & 4) != 0);
                fScAffectLayerD?.SetValue(virtualTrainChanger, (mask & 8) != 0);
            }
            catch { }
        }

        private static object GetActiveTrainSizeChanger(float wantScale)
        {
            try
            {
                Component ch = detectedTrainChangerStatic;
                if (ch != null && ch.gameObject.activeInHierarchy && pScMinScale != null && fScAlwaysControl != null)
                {
                    float minS = (float)pScMinScale.GetValue(ch, null);
                    bool alwaysCtrl = (bool)fScAlwaysControl.GetValue(ch);
                    if (alwaysCtrl && Mathf.Abs(minS - wantScale) < 0.02f)
                        return ch;
                }
            }
            catch { }
            SyncVirtualTrainChanger(wantScale);
            return virtualTrainChanger;
        }

        private static void ExpandTrainShrinkBoundary(Component changer)
        {
            if (changer == null) return;
            try
            {
                int cm = pScSizeLayerMask != null ? (int)pScSizeLayerMask.GetValue(changer, null) : 0;
                if (cm <= 0 || (cm & 1) != 0) return;

                fScAlwaysControl?.SetValue(changer, true);

                Collider col = fScMyCollider != null ? fScMyCollider.GetValue(changer) as Collider : null;
                if (col == null) col = changer.GetComponent<Collider>();
                if (col == null) return;

                int id = col.GetInstanceID();
                if (!originalTrainBoundsByColId.ContainsKey(id))
                    originalTrainBoundsByColId[id] = col.bounds;
                if (!expandedTrainColliderIds.Add(id)) return;

                if (col is BoxCollider bc)
                    bc.size = new Vector3(4000f, 4000f, 4000f);
                else if (col is SphereCollider sc)
                    sc.radius = 2000f;
            }
            catch { }
        }

        [HarmonyPatch]
        private static class LocalTrainShrinkRigWritePatch
        {
            [HarmonyPrefix]
            public static void Prefix(VRRig __instance)
            {
                localMonkeVoiceRestore = false;
                localTrainPosRestore = false;
                if (__instance == null || __instance != VRRig.LocalRig) return;

                if (activeInstance != null)
                {
                    bool wantShrink = (activeInstance.LocalTrainShrink && BananaConsole.IsLocalBetaUser) || IsLocalAdminNetworkShrinkActive();
                    activeInstance.UpdateLocalTrainPulseState(wantShrink, Time.realtimeSinceStartup);
                    if (wantShrink && localTrainPulseActive && activeInstance.detectedTrainEnterValid)
                    {
                        try
                        {
                            localTrainSavedPos = __instance.transform.position;
                            __instance.transform.position = activeInstance.detectedTrainEnterPos;
                            localTrainPosRestore = true;
                        }
                        catch { }
                    }
                }

                if (activeInstance != null && activeInstance.LocalMonkeFaceMode > 0)
                {
                    try
                    {
                        if (fRigRemoteReplacementVoice != null)
                        {
                            localMonkePrevRepl = (bool)fRigRemoteReplacementVoice.GetValue(__instance);
                            fRigRemoteReplacementVoice.SetValue(__instance, activeInstance.LocalMonkeFaceMode == 1);
                        }
                        if (pRigSpeakingLoudness != null)
                        {
                            localMonkePrevLoud = (float)pRigSpeakingLoudness.GetValue(__instance, null);
                            float loud = activeInstance.LocalMonkeFaceMode == 2
                                ? 0.90f
                                : (0.30f + Mathf.Abs(Mathf.Sin(Time.realtimeSinceStartup * 7.5f)) * 0.62f);
                            pRigSpeakingLoudness.SetValue(__instance, loud, null);
                        }
                        localMonkeVoiceRestore = true;
                    }
                    catch { }
                }
            }

            [HarmonyPostfix]
            public static void Postfix(VRRig __instance)
            {
                if (__instance == null || __instance != VRRig.LocalRig) return;
                if (localTrainPosRestore)
                {
                    localTrainPosRestore = false;
                    try
                    {
                        __instance.transform.position = localTrainSavedPos;
                    }
                    catch { }
                }
                if (localMonkeVoiceRestore)
                {
                    localMonkeVoiceRestore = false;
                    try
                    {
                        fRigRemoteReplacementVoice?.SetValue(__instance, localMonkePrevRepl);
                        pRigSpeakingLoudness?.SetValue(__instance, localMonkePrevLoud, null);
                    }
                    catch { }
                }
            }

            [HarmonyPostfix]
            public static void InvokeFixedUpdatePostfix(object __instance)
            {
                if (__instance == null) return;
                try
                {
                    float targetScale;
                    if (!TryGetCustomNetworkScale(__instance, out targetScale) &&
                        !ShouldForceTrainShrink(__instance, out targetScale))
                    {
                        return;
                    }
                    float cur = pSmCurrentScale != null ? (float)pSmCurrentScale.GetValue(__instance, null) : 1f;
                    float next = Mathf.Abs(cur - targetScale) < 0.02f
                        ? targetScale
                        : Mathf.MoveTowards(cur, targetScale, Time.fixedDeltaTime / 0.25f);
                    GTPlayer tp = fSmTargetPlayer != null ? fSmTargetPlayer.GetValue(__instance) as GTPlayer : null;
                    if (tp != null && mPlayerSetScaleMult != null)
                    {
                        mPlayerSetScaleMult.Invoke(tp, new object[] { next });
                    }
                    else
                    {
                        VRRig tr = fSmTargetRig != null ? fSmTargetRig.GetValue(__instance) as VRRig : null;
                        if (tr != null && pRigScaleMultiplier != null)
                            pRigScaleMultiplier.SetValue(tr, next, null);
                    }
                }
                catch { }
            }

            [HarmonyPrefix]
            public static bool UpdateFriendshipBraceletPrefix(VRRig __instance)
            {
                if (__instance != null && __instance == VRRig.LocalRig && activeInstance != null && activeInstance.LocalBraceletMode > 0)
                    return false;
                return true;
            }

            [HarmonyPostfix]
            public static void ControllingChangerPostfix(object __instance, ref object __result)
            {
                try
                {
                    if (!ShouldForceTrainShrink(__instance, out float wantScale)) return;
                    if (__result != null && pScMinScale != null)
                    {
                        float curMin = (float)pScMinScale.GetValue(__result, null);
                        if (curMin < 0.99f) return;
                    }
                    object changer = GetActiveTrainSizeChanger(wantScale);
                    if (changer != null)
                        __result = changer;
                }
                catch { }
            }

            [HarmonyPostfix]
            public static void ScaleFromChangerPostfix(object __instance, float deltaTime, ref float __result)
            {
                try
                {
                    if (!TryGetCustomNetworkScale(__instance, out float targetScale)) return;
                    float cur = pSmCurrentScale != null ? (float)pSmCurrentScale.GetValue(__instance, null) : 1f;
                    float dt = Mathf.Max(0.005f, deltaTime);
                    __result = Mathf.Abs(cur - targetScale) < 0.02f
                        ? targetScale
                        : Mathf.MoveTowards(cur, targetScale, dt / 0.25f);
                }
                catch { }
            }

            [HarmonyPrefix]
            public static bool UnacceptRigPrefix(object __instance, VRRig rig)
            {
                if (__instance == null || rig == null) return true;
                try
                {
                    if (ReferenceEquals(__instance, detectedTrainChangerStatic) && IsRigProtectedFromShrinkExit(rig))
                        return false;
                }
                catch { }
                return true;
            }

            [HarmonyPrefix]
            public static bool SizeLayerChangerEnterPrefix(Collider other)
            {
                if (other == null) return true;
                try
                {
                    bool localHit = (GTPlayer.Instance != null && other == GTPlayer.Instance.bodyCollider) ||
                                    (other.attachedRigidbody != null && other.attachedRigidbody.GetComponent<VRRig>() == VRRig.LocalRig);
                    if (localHit && IsRigProtectedFromShrinkExit(VRRig.LocalRig))
                        return false;
                }
                catch { }
                return true;
            }

            [HarmonyPrefix]
            public static bool SizeLayerChangerExitPrefix(Collider other)
            {
                if (other == null) return true;
                try
                {
                    if (GTPlayer.Instance != null && other == GTPlayer.Instance.bodyCollider)
                    {
                        if (IsRigProtectedFromShrinkExit(VRRig.LocalRig))
                            return false;
                        return true;
                    }
                    if (other.attachedRigidbody != null)
                    {
                        VRRig rig = other.attachedRigidbody.GetComponent<VRRig>();
                        if (rig != null && IsRigProtectedFromShrinkExit(rig))
                            return false;
                    }
                }
                catch { }
                return true;
            }

            public static void OnVRRigSetCosmeticsActivePrefix(VRRig __instance, bool playfx)
            {
                if (!playfx || __instance == null) return;
                try
                {
                    ParticleSystem ps = ResolveCosmeticsSparklePs(__instance);
                    if (ps == null) return;
                    bool isLocal = __instance == VRRig.LocalRig || __instance.isOfflineVRRig || __instance.isLocal;
                    PrepareSparklePsForReplay(ps, fixMirrorLayer: isLocal);
                }
                catch { }
            }

            public static void CustomGameModeGetRigScalePostfix(VRRig rig, ref float __result)
            {
                if (rig == null) return;
                try
                {
                    if (rig == VRRig.LocalRig || rig.isOfflineVRRig || rig.isLocal)
                    {
                        if (activeInstance != null && BananaConsole.IsLocalOwnerAdmin && Mathf.Abs(activeInstance.LocalNativeSize - 1.0f) >= 0.015f)
                        {
                            __result = Mathf.Clamp(activeInstance.LocalNativeSize, 0.30f, 10.0f);
                            return;
                        }
                        return;
                    }

                    int actorNr = rig.creator != null ? rig.creator.ActorNumber : 0;
                    if (actorNr <= 0) return;

                    lock (sizeSyncLock)
                    {
                        if (remoteNativeSizeActors.TryGetValue(actorNr, out float ns) && Mathf.Abs(ns - 1.0f) >= 0.015f)
                        {
                            __result = Mathf.Clamp(ns, 0.30f, 10.0f);
                            return;
                        }
                    }

                    if (activeInstance != null && BananaConsole.IsLocalOwnerAdmin && (activeInstance.BotNativeSizeEnabled || activeInstance.BotScalePulseMode > 0))
                    {
                        int slot = activeInstance.GetOwnBotSlot(actorNr);
                        if (slot >= 0)
                        {
                            float bs = activeInstance.GetEffectiveLocalBotNativeSize(slot, Time.realtimeSinceStartup);
                            if (Mathf.Abs(bs - 1.0f) >= 0.015f)
                            {
                                __result = Mathf.Clamp(bs, 0.30f, 10.0f);
                                return;
                            }
                        }
                    }
                }
                catch { }
            }
        }

        public static void EnsureTrainShrinkPatchesInstalled()
        {
            if (localTrainWritePatched) return;
            localTrainWritePatched = true;
            EnsureTrainReflection();
            try
            {
                localTrainHarmony = new Harmony("com.bananabot.localtrainshrink");
                Type patchType = typeof(LocalTrainShrinkRigWritePatch);
                const BindingFlags sbf = BindingFlags.Public | BindingFlags.Static;

                MethodInfo mWrite = AccessTools.Method(typeof(VRRig), "SerializeWriteShared");
                if (mWrite != null)
                {
                    MethodInfo prefix = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.Prefix), sbf);
                    MethodInfo postfix = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.Postfix), sbf);
                    localTrainHarmony.Patch(mWrite, prefix: new HarmonyMethod(prefix), postfix: new HarmonyMethod(postfix));
                }

                MethodInfo mBracelet = AccessTools.Method(typeof(VRRig), "UpdateFriendshipBracelet");
                if (mBracelet != null)
                {
                    MethodInfo pre = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.UpdateFriendshipBraceletPrefix), sbf);
                    localTrainHarmony.Patch(mBracelet, prefix: new HarmonyMethod(pre));
                }

                if (tSizeManager != null)
                {
                    MethodInfo mInvokeFixed = AccessTools.Method(tSizeManager, "InvokeFixedUpdate");
                    if (mInvokeFixed != null)
                    {
                        MethodInfo post = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.InvokeFixedUpdatePostfix), sbf);
                        localTrainHarmony.Patch(mInvokeFixed, postfix: new HarmonyMethod(post));
                    }
                    MethodInfo mControlling = AccessTools.Method(tSizeManager, "ControllingChanger", new[] { typeof(Transform) });
                    if (mControlling != null)
                    {
                        MethodInfo post = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.ControllingChangerPostfix), sbf);
                        localTrainHarmony.Patch(mControlling, postfix: new HarmonyMethod(post));
                    }

                    if (tSizeChanger != null)
                    {
                        MethodInfo mScaleFrom = AccessTools.Method(tSizeManager, "ScaleFromChanger", new[] { tSizeChanger, typeof(Transform), typeof(float) });
                        if (mScaleFrom != null)
                        {
                            MethodInfo post = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.ScaleFromChangerPostfix), sbf);
                            localTrainHarmony.Patch(mScaleFrom, postfix: new HarmonyMethod(post));
                        }
                    }
                }

                if (tSizeChanger != null)
                {
                    MethodInfo mUnaccept = AccessTools.Method(tSizeChanger, "unacceptRig", new[] { typeof(VRRig) });
                    if (mUnaccept != null)
                    {
                        MethodInfo pre = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.UnacceptRigPrefix), sbf);
                        localTrainHarmony.Patch(mUnaccept, prefix: new HarmonyMethod(pre));
                    }
                }

                if (tSizeLayerChanger != null)
                {
                    MethodInfo mEnter = AccessTools.Method(tSizeLayerChanger, "OnTriggerEnter", new[] { typeof(Collider) });
                    if (mEnter != null)
                    {
                        MethodInfo pre = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.SizeLayerChangerEnterPrefix), sbf);
                        localTrainHarmony.Patch(mEnter, prefix: new HarmonyMethod(pre));
                    }
                    MethodInfo mExit = AccessTools.Method(tSizeLayerChanger, "OnTriggerExit", new[] { typeof(Collider) });
                    if (mExit != null)
                    {
                        MethodInfo pre = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.SizeLayerChangerExitPrefix), sbf);
                        localTrainHarmony.Patch(mExit, prefix: new HarmonyMethod(pre));
                    }
                }

                MethodInfo mSetCosmActive = AccessTools.Method(typeof(VRRig), "SetCosmeticsActive", new[] { typeof(bool) });
                if (mSetCosmActive != null)
                {
                    MethodInfo preCosm = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.OnVRRigSetCosmeticsActivePrefix), sbf);
                    localTrainHarmony.Patch(mSetCosmActive, prefix: new HarmonyMethod(preCosm));
                }

                Type tCustomGm = AccessTools.TypeByName("CustomGameMode");
                if (tCustomGm != null)
                {
                    MethodInfo mGetRigScale = AccessTools.Method(tCustomGm, "GetRigScale", new[] { typeof(VRRig) });
                    if (mGetRigScale != null)
                    {
                        MethodInfo postCgm = patchType.GetMethod(nameof(LocalTrainShrinkRigWritePatch.CustomGameModeGetRigScalePostfix), sbf);
                        localTrainHarmony.Patch(mGetRigScale, postfix: new HarmonyMethod(postCgm));
                    }
                }
                InstallProfilePropsPatches(localTrainHarmony);
            }
            catch { }
        }

        public static float GetLocalPlayerScale()
        {
            try
            {
                if (GTPlayer.Instance != null)
                {
                    float sc = GTPlayer.Instance.scale;
                    if (!float.IsNaN(sc) && !float.IsInfinity(sc) && sc > 0.02f)
                        return Mathf.Clamp(sc, 0.03f, 6.0f);
                }
            }
            catch { }
            try
            {
                if (VRRig.LocalRig != null)
                {
                    float sc = VRRig.LocalRig.scaleFactor;
                    if (!float.IsNaN(sc) && !float.IsInfinity(sc) && sc > 0.02f)
                        return Mathf.Clamp(sc, 0.03f, 6.0f);
                }
            }
            catch { }
            return 1f;
        }

        private static void EnsureTrainReflection()
        {
            if (trainReflectInit) return;
            trainReflectInit = true;
            try
            {
                Assembly asm = typeof(VRRig).Assembly;
                const BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                tSizeGrabable = asm.GetType("SizeLayerChangerGrabable");
                if (tSizeGrabable != null)
                {
                    fGrabChangesSizeLayer = tSizeGrabable.GetField("grabChangesSizeLayer", bf);
                    fGrabbedSizeLayerMask = tSizeGrabable.GetField("grabbedSizeLayerMask", bf);
                }
                Type tSlm = asm.GetType("SizeLayerMask");
                if (tSlm != null)
                    pSizeLayerMaskMask = tSlm.GetProperty("Mask", bf);

                tSizeChanger = asm.GetType("SizeChanger");
                if (tSizeChanger != null)
                {
                    pScSizeLayerMask = tSizeChanger.GetProperty("SizeLayerMask", bf);
                    pScMinScale = tSizeChanger.GetProperty("MinScale", bf);
                    fScMyType = tSizeChanger.GetField("myType", bf);
                    fScStaticEasing = tSizeChanger.GetField("staticEasing", bf);
                    fScMaxScale = tSizeChanger.GetField("maxScale", bf);
                    fScMinScale = tSizeChanger.GetField("minScale", bf);
                    fScAlwaysControl = tSizeChanger.GetField("alwaysControlWhenEntered", bf);
                    fScAffectLayerA = tSizeChanger.GetField("affectLayerA", bf);
                    fScAffectLayerB = tSizeChanger.GetField("affectLayerB", bf);
                    fScAffectLayerC = tSizeChanger.GetField("affectLayerC", bf);
                    fScAffectLayerD = tSizeChanger.GetField("affectLayerD", bf);
                    fScEnterTrigger = tSizeChanger.GetField("enterTrigger", bf);
                    fScMyCollider = tSizeChanger.GetField("myCollider", bf);
                    mScAcceptRig = tSizeChanger.GetMethod("acceptRig", bf);
                }
                tSizeLayerChanger = asm.GetType("SizeLayerChanger");
                Type tSizeChangerTrigger = asm.GetType("SizeChangerTrigger");
                if (tSizeChangerTrigger != null)
                    fTriggerMyCollider = tSizeChangerTrigger.GetField("myCollider", bf);

                Type tNativeSizeSettings = asm.GetType("NativeSizeChangerSettings");
                if (tNativeSizeSettings != null)
                    mPlayerSetNativeScale = typeof(GTPlayer).GetMethod("SetNativeScale", bf, null, new[] { tNativeSizeSettings }, null);

                mPlayerSetScaleMult = typeof(GTPlayer).GetMethod("SetScaleMultiplier", bf, null, new[] { typeof(float) }, null);
                fPlayerSizeLayerMask = typeof(GTPlayer).GetField("sizeLayerMask", bf);
                pRigScaleMultiplier = typeof(VRRig).GetProperty("ScaleMultiplier", bf);
                pRigSizeLayerMask = typeof(VRRig).GetProperty("SizeLayerMask", bf);
                fRigSizeManager = typeof(VRRig).GetField("sizeManager", bf);
                if (fRigSizeManager != null)
                {
                    tSizeManager = fRigSizeManager.FieldType;
                    fSmTargetRig = tSizeManager.GetField("targetRig", bf);
                    fSmTargetPlayer = tSizeManager.GetField("targetPlayer", bf);
                    pSmCurrentSizeLayerMask = tSizeManager.GetProperty("currentSizeLayerMaskValue", bf);
                    pSmCurrentScale = tSizeManager.GetProperty("currentScale", bf);
                    fSmTouchingChangers = tSizeManager.GetField("touchingChangers", bf);
                }
                fRigReliableState = typeof(VRRig).GetField("reliableState", bf);
                if (fRigReliableState != null)
                {
                    Type tRs = fRigReliableState.FieldType;
                    mReliableSetIsDirty = tRs.GetMethod("SetIsDirty", bf);
                    pReliableIsDirty = tRs.GetProperty("isDirty", bf);
                    fRsBuilderWatch = tRs.GetField("isBuilderWatchEnabled", bf);
                    fRsBraceletLeft = tRs.GetField("isBraceletLeftHanded", bf);
                    fRsBraceletBeads = tRs.GetField("braceletBeadColors", bf);
                    fRsBraceletSelfIdx = tRs.GetField("braceletSelfIndex", bf);
                    fRsIsMicEnabled = tRs.GetField("isMicEnabled", bf);
                }

                fRigRemoteReplacementVoice = typeof(VRRig).GetField("remoteUseReplacementVoice", bf);
                pRigSpeakingLoudness = typeof(VRRig).GetProperty("SpeakingLoudness", bf);
                fSmMyType = tSizeChanger != null ? tSizeChanger.GetField("myType", bf) : null;
                fScMyTypeRef = tSizeChanger != null ? tSizeChanger.GetField("staticEasing", bf) : null;

                fRigBodyDock = typeof(VRRig).GetField("myBodyDockPositions", bf);
                if (fRigBodyDock != null)
                {
                    fBdLeftThrowables = fRigBodyDock.FieldType.GetField("leftHandThrowables", bf);
                    fBdRightThrowables = fRigBodyDock.FieldType.GetField("rightHandThrowables", bf);
                }
                pRigLeftThrowIdx = typeof(VRRig).GetProperty("LeftThrowableProjectileIndex", bf);
                pRigRightThrowIdx = typeof(VRRig).GetProperty("RightThrowableProjectileIndex", bf);
                mRigSetThrowColor = typeof(VRRig).GetMethod("SetThrowableProjectileColor", bf, null, new[] { typeof(bool), typeof(Color32) }, null);
                fRigLeftBracelet = typeof(VRRig).GetField("friendshipBraceletLeftHand", bf);
                fRigRightBracelet = typeof(VRRig).GetField("friendshipBraceletRightHand", bf);
                if (fRigLeftBracelet != null)
                {
                    Type tBr = fRigLeftBracelet.FieldType;
                    mBraceletUpdateBeads = tBr.GetMethod("UpdateBeads", bf);
                    mBraceletPlayAppear = tBr.GetMethod("PlayAppearEffects", bf);
                }
                mRigEnableBuilderWatch = typeof(VRRig).GetMethod("EnableBuilderResizeWatch", bf, null, new[] { typeof(bool) }, null);
                fRigNonCosmLeft = typeof(VRRig).GetField("nonCosmeticLeftHandItem", bf);
                fRigNonCosmRight = typeof(VRRig).GetField("nonCosmeticRightHandItem", bf);
                if (fRigNonCosmLeft != null)
                    mNonCosmEnableItem = fRigNonCosmLeft.FieldType.GetMethod("EnableItem", bf, null, new[] { typeof(bool) }, null);

                tFreeHoverboardManager = asm.GetType("FreeHoverboardManager");
                if (tFreeHoverboardManager != null)
                {
                    pFhmInstance = tFreeHoverboardManager.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                    mFhmSendDrop = tFreeHoverboardManager.GetMethod("SendDropBoardRPC", bf);
                }
                tRopeSwingManager = asm.GetType("GorillaLocomotion.Gameplay.RopeSwingManager");
                tGorillaRopeSwing = asm.GetType("GorillaLocomotion.Gameplay.GorillaRopeSwing");
                if (tGorillaRopeSwing != null)
                {
                    fRopeId = tGorillaRopeSwing.GetField("ropeId", bf);
                    mRopeGetBone = tGorillaRopeSwing.GetMethod("GetBone", bf, null, new[] { typeof(int) }, null);
                }
                tMovingSurface = asm.GetType("MovingSurface");
                if (tMovingSurface != null)
                    mMsGetId = tMovingSurface.GetMethod("GetID", bf);
                tRoomSystem = asm.GetType("RoomSystem");
                if (tRoomSystem != null)
                {
                    foreach (var mi in tRoomSystem.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    {
                        if (mi.Name == "SendLaunchProjectile" && mi.GetParameters().Length == 9)
                        {
                            mRoomSendLaunch = mi;
                            break;
                        }
                    }
                }
                tSnowballThrowable = asm.GetType("SnowballThrowable");
                tGrowingSnowball = asm.GetType("GrowingSnowballThrowable");
                if (tSnowballThrowable != null)
                {
                    mSnowballLaunchLocal = tSnowballThrowable.GetMethod(
                        "LaunchSnowballLocal",
                        bf,
                        null,
                        new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(bool), typeof(Color) },
                        null);
                }
                Type tSlingshotProj = asm.GetType("SlingshotProjectile");
                if (tSlingshotProj != null)
                    fProjCount = tSlingshotProj.GetField("myProjectileCount", bf);

                tPlayerEffectEnum = asm.GetType("PlayerEffect");
                tStiltIdEnum = asm.GetType("GorillaLocomotion.StiltID") ?? asm.GetType("StiltID");
                if (tRoomSystem != null)
                {
                    foreach (var mi in tRoomSystem.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    {
                        if (mi.Name == "SendPlayerEffect" && mi.GetParameters().Length == 2)
                        {
                            mRoomSendPlayerEffect = mi;
                            break;
                        }
                    }
                }

                tRankedMgr = asm.GetType("RankedProgressionManager");
                if (tRankedMgr != null)
                {
                    const BindingFlags sbf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                    fRankedInstance = tRankedMgr.GetField("Instance", sbf) ?? tRankedMgr.GetField("instance", sbf);
                    pRankedInstance = tRankedMgr.GetProperty("Instance", sbf) ?? tRankedMgr.GetProperty("instance", sbf);
                    pRankedMaxRank = tRankedMgr.GetProperty("MaxRank", bf);
                }
                mRigIsInRankedMode = typeof(VRRig).GetMethod("IsInRankedMode", bf);

                tCrittersMgr = asm.GetType("CrittersManager");
                if (tCrittersMgr != null)
                {
                    const BindingFlags sbf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                    fCrittersInstance = tCrittersMgr.GetField("instance", sbf) ?? tCrittersMgr.GetField("Instance", sbf);
                    pCrittersInstance = tCrittersMgr.GetProperty("instance", sbf) ?? tCrittersMgr.GetProperty("Instance", sbf);
                    fCrittersLocalInZone = tCrittersMgr.GetField("localInZone", bf);
                    mCrittersLocalAuthority = tCrittersMgr.GetMethod("LocalAuthority", bf);
                    tCritterEventEnum = tCrittersMgr.GetNestedType("CritterEvent", BindingFlags.Public | BindingFlags.NonPublic);
                    if (tCritterEventEnum != null)
                        mCrittersTriggerEvent = tCrittersMgr.GetMethod("TriggerEvent", bf, null, new[] { tCritterEventEnum, typeof(int), typeof(Vector3), typeof(Quaternion) }, null);
                }
            }
            catch { }
        }

        private void RefreshTrainSizeChangerInfo()
        {
            float now = Time.realtimeSinceStartup;
            if (now < nextTrainScanAt) return;
            nextTrainScanAt = now + ((BotTrainShrink || LocalTrainShrink || IsLocalAdminNetworkShrinkActive()) ? 1.5f : 4.0f);
            EnsureTrainReflection();
            try
            {
                int foundMask = DetectedTrainMask > 0 ? DetectedTrainMask : 2;
                bool sawGrabable = false;
                if (tSizeGrabable != null && fGrabChangesSizeLayer != null && fGrabbedSizeLayerMask != null && pSizeLayerMaskMask != null)
                {
                    var grabables = UnityEngine.Object.FindObjectsByType(tSizeGrabable, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    if (grabables != null)
                    {
                        for (int i = 0; i < grabables.Length; i++)
                        {
                            var g = grabables[i];
                            if (g == null) continue;
                            bool changes = (bool)fGrabChangesSizeLayer.GetValue(g);
                            if (!changes) continue;
                            object slm = fGrabbedSizeLayerMask.GetValue(g);
                            if (slm == null) continue;
                            int m = (int)pSizeLayerMaskMask.GetValue(slm, null);
                            if (m > 0 && m != 1)
                            {
                                foundMask = m;
                                sawGrabable = true;
                                break;
                            }
                        }
                    }
                }

                bool foundChanger = false;
                Component bestChanger = null;
                int bestScore = int.MinValue;
                int bestChangerMask = foundMask;
                float bestScale = DetectedTrainScale;
                float bestEase = DetectedTrainEase;
                bool bestInstant = DetectedTrainInstant;
                Vector3 bestEnter = detectedTrainEnterPos;
                Bounds bestBounds = detectedTrainOrigBounds;
                bool bestEnterOk = false;
                bool bestBoundsOk = false;

                Vector3 refPos = Vector3.zero;
                try
                {
                    if (VRRig.LocalRig != null) refPos = VRRig.LocalRig.transform.position;
                    else if (GTPlayer.Instance != null) refPos = GTPlayer.Instance.transform.position;
                }
                catch { }

                if (tSizeChanger != null && pScSizeLayerMask != null && pScMinScale != null)
                {
                    var changers = UnityEngine.Object.FindObjectsByType(tSizeChanger, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    if (changers != null)
                    {
                        for (int i = 0; i < changers.Length; i++)
                        {
                            var c = changers[i] as Component;
                            if (c == null || !c.gameObject.activeInHierarchy || ReferenceEquals(c, virtualTrainChanger)) continue;
                            int cm = (int)pScSizeLayerMask.GetValue(c, null);
                            float minS = (float)pScMinScale.GetValue(c, null);
                            if (minS <= 0.02f || minS >= 0.95f) continue;

                            bool matchesMask = (cm & foundMask) != 0;
                            if (sawGrabable && !matchesMask && minS >= 0.80f) continue;

                            int cType = 0;
                            float cEase = 0.33f;
                            try
                            {
                                if (fSmMyType != null)
                                    cType = Convert.ToInt32(fSmMyType.GetValue(c));
                                if (fScMyTypeRef != null)
                                    cEase = (float)fScMyTypeRef.GetValue(c);
                            }
                            catch { }
                            bool isInstant = (cType == 1) || (cEase <= 0.05f);

                            // Resolve cached unexpanded collider bounds before expansion overwrites them
                            var trigComp = fScEnterTrigger != null ? fScEnterTrigger.GetValue(c) as Component : null;
                            Bounds origB = default(Bounds);
                            bool hasOrigB = false;
                            Vector3 candEnter = bestEnter;
                            bool candOk = false;
                            try
                            {
                                Collider col = null;
                                if (trigComp != null)
                                {
                                    col = fTriggerMyCollider != null ? fTriggerMyCollider.GetValue(trigComp) as Collider : null;
                                    if (col == null) col = trigComp.GetComponent<Collider>();
                                }
                                if (col == null)
                                {
                                    col = fScMyCollider != null ? fScMyCollider.GetValue(c) as Collider : null;
                                    if (col == null) col = c.GetComponent<Collider>();
                                }
                                if (col != null)
                                {
                                    int colId = col.GetInstanceID();
                                    if (originalTrainBoundsByColId.TryGetValue(colId, out Bounds cachedB))
                                    {
                                        origB = cachedB;
                                        hasOrigB = true;
                                    }
                                    else if (!expandedTrainColliderIds.Contains(colId))
                                    {
                                        origB = col.bounds;
                                        originalTrainBoundsByColId[colId] = origB;
                                        hasOrigB = true;
                                    }
                                }
                                if (hasOrigB)
                                {
                                    candEnter = origB.center;
                                    candOk = true;
                                }
                                else if (trigComp != null)
                                {
                                    candEnter = trigComp.transform.position;
                                    candOk = true;
                                }
                            }
                            catch { }

                            // Build up to 5-level hierarchy path so Forest Train always beats Monke Blocks in Forest/Stump
                            string pathLower = "";
                            try
                            {
                                Transform cur = c.transform;
                                for (int depth = 0; cur != null && depth < 5; depth++)
                                {
                                    pathLower += "/" + (cur.name ?? string.Empty).ToLowerInvariant();
                                    cur = cur.parent;
                                }
                            }
                            catch { }

                            int score = 0;
                            if (sawGrabable)
                                score += matchesMask ? 100 : -50;
                            else if (matchesMask)
                                score += 20;

                            if (cm > 0 && (cm & 1) == 0) score += 40;
                            if (isInstant && minS < 0.25f) score += 90;
                            else if (cEase <= 0.26f) score += 10;
                            bool alwaysCtrl = fScAlwaysControl != null && (bool)fScAlwaysControl.GetValue(c);
                            if (alwaysCtrl) score += 35;
                            if (trigComp != null) score += 25;
                            if (minS < 0.80f) score += 15;

                            if (pathLower.Contains("nctrain") || pathLower.Contains("train"))
                                score += 140;
                            else if (pathLower.Contains("forest"))
                                score += 60;
                            if (pathLower.Contains("monkeblocks") || pathLower.Contains("builder"))
                                score -= 20;

                            if (hasOrigB && refPos != Vector3.zero)
                            {
                                float dist = Vector3.Distance(refPos, origB.center);
                                if (dist < 60f) score += 80;
                                else if (dist < 130f) score += 40;
                                else if (dist > 200f) score -= 60;
                            }

                            if (score <= bestScore) continue;
                            bestScore = score;
                            foundChanger = true;
                            bestChanger = c;
                            if (!sawGrabable && cm > 0 && cm != 1)
                                bestChangerMask = cm;
                            else if (cm > 0 && matchesMask)
                                bestChangerMask = foundMask;
                            bestScale = Mathf.Clamp(minS, 0.03f, 0.90f);
                            bestEase = Mathf.Clamp(cEase, 0f, 1f);
                            bestInstant = isInstant;

                            if (candOk)
                            {
                                bestEnter = candEnter;
                                bestEnterOk = true;
                            }
                            if (hasOrigB)
                            {
                                bestBounds = origB;
                                bestBoundsOk = true;
                            }
                        }
                    }
                }

                if (sawGrabable)
                {
                    if (foundMask > 0 && foundMask != 1)
                        DetectedTrainMask = foundMask;
                }
                else if (foundChanger && bestChangerMask > 0 && bestChangerMask != 1)
                {
                    DetectedTrainMask = bestChangerMask;
                }
                detectedTrainMaskStatic = DetectedTrainMask > 0 ? DetectedTrainMask : 2;

                if (bestEnterOk)
                {
                    detectedTrainEnterPos = bestEnter;
                    detectedTrainEnterValid = true;
                }
                if (bestBoundsOk)
                {
                    detectedTrainOrigBounds = bestBounds;
                    detectedTrainBoundsValid = true;
                }

                if (foundChanger)
                {
                    DetectedTrainScale = Mathf.Clamp(bestScale, 0.03f, 0.90f);
                    DetectedTrainEase = bestEase;
                    DetectedTrainInstant = bestInstant;
                    detectedTrainScaleStatic = DetectedTrainScale;
                    HasDetectedTrainChanger = true;
                    if (bestChanger != null)
                    {
                        detectedTrainChanger = bestChanger;
                        detectedTrainChangerStatic = bestChanger;
                        ExpandTrainShrinkBoundary(bestChanger);
                    }
                    SyncVirtualTrainChanger(DetectedTrainScale);
                }
            }
            catch { }
        }

        private void AcceptLocalRigInTrainChanger()
        {
            Component changer = detectedTrainChanger != null ? detectedTrainChanger : virtualTrainChanger;
            if (changer == null || VRRig.LocalRig == null) return;
            try
            {
                if (mScAcceptRig != null)
                    mScAcceptRig.Invoke(changer, new object[] { VRRig.LocalRig });
            }
            catch { }
            try
            {
                if (GTPlayer.Instance != null && fRigSizeManager != null && fSmTouchingChangers != null)
                {
                    Component playerSm = GTPlayer.Instance.GetComponent(fRigSizeManager.FieldType);
                    if (playerSm != null)
                    {
                        var list = fSmTouchingChangers.GetValue(playerSm) as System.Collections.IList;
                        if (list != null && !list.Contains(changer))
                            list.Add(changer);
                    }
                }
            }
            catch { }
        }

        private void ApplyLocalSizeLayerMask(int mask, bool forceDirty)
        {
            try
            {
                if (GTPlayer.Instance != null && fPlayerSizeLayerMask != null)
                {
                    int curPlayerMask = (int)fPlayerSizeLayerMask.GetValue(GTPlayer.Instance);
                    if (curPlayerMask != mask)
                        fPlayerSizeLayerMask.SetValue(GTPlayer.Instance, mask);
                }
            }
            catch { }

            Action<VRRig> applyRig = rig =>
            {
                if (rig == null) return;
                try
                {
                    if (fRigSizeManager != null && pSmCurrentSizeLayerMask != null)
                    {
                        object sm = fRigSizeManager.GetValue(rig);
                        if (sm != null)
                            pSmCurrentSizeLayerMask.SetValue(sm, mask, null);
                    }
                }
                catch { }
                try
                {
                    if (pRigSizeLayerMask != null)
                    {
                        int curMask = (int)pRigSizeLayerMask.GetValue(rig, null);
                        if (curMask != mask)
                            pRigSizeLayerMask.SetValue(rig, mask, null);
                    }
                }
                catch { }
                if (forceDirty && fRigReliableState != null && mReliableSetIsDirty != null)
                {
                    try
                    {
                        object rs = fRigReliableState.GetValue(rig);
                        if (rs != null)
                            mReliableSetIsDirty.Invoke(rs, null);
                    }
                    catch { }
                }
            };

            applyRig(VRRig.LocalRig);
            try
            {
                if (VRRigCache.ActiveRigs != null)
                {
                    foreach (var r in VRRigCache.ActiveRigs)
                    {
                        if (r != null && r != VRRig.LocalRig && (r.isOfflineVRRig || (r.creator != null && r.creator.IsLocal)))
                            applyRig(r);
                    }
                }
            }
            catch { }
        }

        private bool IsPosInsideDetectedTrainBounds(Vector3 pos)
        {
            if (!detectedTrainBoundsValid) return false;
            Vector3 c = detectedTrainOrigBounds.center;
            Vector3 e = detectedTrainOrigBounds.extents;
            float margin = 0.35f;
            float ex = Mathf.Max(0.1f, e.x - margin);
            float ey = Mathf.Max(0.1f, e.y - margin);
            float ez = Mathf.Max(0.1f, e.z - margin);
            return Mathf.Abs(pos.x - c.x) <= ex &&
                   Mathf.Abs(pos.y - c.y) <= ey &&
                   Mathf.Abs(pos.z - c.z) <= ez;
        }

        private void UpdateLocalTrainPulseState(bool wantShrink, float now)
        {
            if (!wantShrink || !detectedTrainEnterValid)
            {
                localTrainPulseActive = false;
                localTrainPrimed = false;
                localTrainWasEnabled = false;
                localTrainNextPhaseAt = 0f;
                return;
            }
            if (VRRig.LocalRig != null && IsPosInsideDetectedTrainBounds(VRRig.LocalRig.transform.position))
            {
                localTrainPulseActive = false;
                localTrainPrimed = true;
                localTrainWasEnabled = true;
                localTrainNextPhaseAt = now + 0.12f;
                return;
            }
            float primeDur = (DetectedTrainInstant || DetectedTrainEase <= 0.05f) ? 0.10f : (DetectedTrainEase <= 0.26f ? 0.26f : 0.34f);
            float pulseDur = (DetectedTrainInstant || DetectedTrainEase <= 0.05f) ? 0.06f : (DetectedTrainEase <= 0.26f ? 0.12f : 0.14f);
            float stayDur = (DetectedTrainInstant || DetectedTrainEase <= 0.05f) ? 0.22f : (DetectedTrainEase <= 0.26f ? 0.13f : 0.12f);

            if (!localTrainWasEnabled)
            {
                localTrainWasEnabled = true;
                localTrainPrimed = false;
                localTrainPulseActive = true;
                localTrainNextPhaseAt = now + primeDur;
                return;
            }
            if (now >= localTrainNextPhaseAt)
            {
                if (localTrainPulseActive)
                {
                    localTrainPulseActive = false;
                    localTrainPrimed = true;
                    localTrainNextPhaseAt = now + stayDur;
                }
                else
                {
                    localTrainPulseActive = true;
                    localTrainNextPhaseAt = now + (localTrainPrimed ? pulseDur : primeDur);
                }
            }
        }

        private void TickTrainShrinkSystems()
        {
            if (!BananaConsole.IsLocalBetaUser)
            {
                BotTrainShrink = false;
                LocalTrainShrink = false;
            }
            BotTrainVanillaKeepSmall = BotTrainShrink;
            LocalTrainVanillaKeepSmall = LocalTrainShrink;
            EnsureTrainReflection();
            // Always scan periodically so all menu users expand the Forest train shrink boundary automatically
            RefreshTrainSizeChangerInfo();

            bool wantServerShrinkMask = (LocalTrainShrink && BananaConsole.IsLocalBetaUser) || IsLocalAdminNetworkShrinkActive();
            UpdateLocalTrainPulseState(wantServerShrinkMask, Time.realtimeSinceStartup);

            if (localMaskReconfirmAt > 0f && Time.realtimeSinceStartup >= localMaskReconfirmAt)
            {
                localMaskReconfirmAt = 0f;
                ApplyLocalSizeLayerMask(wantServerShrinkMask ? DetectedTrainMask : 1, true);
            }

            // Local player server-sided Forest Train shrink / shrinking Networked Scale (sizeLayerMask + acceptRig + SerializeWriteShared enter pulse)
            if (wantServerShrinkMask)
            {
                try
                {
                    if (GTPlayer.Instance != null && mPlayerSetNativeScale != null)
                        mPlayerSetNativeScale.Invoke(GTPlayer.Instance, new object[] { null });

                    if (LocalTrainShrink && BananaConsole.IsLocalBetaUser)
                        AcceptLocalRigInTrainChanger();

                    var localRig = VRRig.LocalRig;
                    bool maskMismatch = false;
                    if (GTPlayer.Instance != null && fPlayerSizeLayerMask != null)
                    {
                        int pm = (int)fPlayerSizeLayerMask.GetValue(GTPlayer.Instance);
                        if (pm != DetectedTrainMask) maskMismatch = true;
                    }
                    if (localRig != null && pRigSizeLayerMask != null)
                    {
                        int rm = (int)pRigSizeLayerMask.GetValue(localRig, null);
                        if (rm != DetectedTrainMask) maskMismatch = true;
                    }

                    if (!localShrinkApplied)
                    {
                        ApplyLocalSizeLayerMask(DetectedTrainMask, true);
                        localMaskReconfirmAt = Time.realtimeSinceStartup + 0.30f;
                        nextLocalMaskDirtyAt = Time.realtimeSinceStartup + 2.0f;
                    }
                    else
                    {
                        bool forceDirty = maskMismatch || Time.realtimeSinceStartup >= nextLocalMaskDirtyAt;
                        ApplyLocalSizeLayerMask(DetectedTrainMask, forceDirty);
                        if (forceDirty)
                            nextLocalMaskDirtyAt = Time.realtimeSinceStartup + 2.0f;
                    }
                    localShrinkApplied = true;
                }
                catch { }
            }
            else if (localShrinkApplied)
            {
                localShrinkApplied = false;
                nextLocalMaskDirtyAt = 0f;
                try
                {
                    ApplyLocalSizeLayerMask(1, true);
                    localMaskReconfirmAt = Time.realtimeSinceStartup + 0.28f;
                    if (GTPlayer.Instance != null && mPlayerSetNativeScale != null)
                        mPlayerSetNativeScale.Invoke(GTPlayer.Instance, new object[] { null });
                }
                catch { }
            }
        }

        public void ToggleBotTrainShrink()
        {
            if (!BananaConsole.IsLocalBetaUser)
            {
                BotTrainShrink = false;
                BotTrainVanillaKeepSmall = false;
                TickTrainShrinkSystems();
                StatusMessage = "Bot Train Shrink requires Beta access";
                PushStateImmediate();
                return;
            }
            BotTrainShrink = !BotTrainShrink;
            BotTrainVanillaKeepSmall = BotTrainShrink;
            nextTrainScanAt = 0f;
            TickTrainShrinkSystems();
            if (PhotonNetwork.InRoom)
                BananaConsole.ExecuteCommand("botshrink", Photon.Realtime.ReceiverGroup.Others, BotTrainShrink, DetectedTrainScale, GetOwnBotActorsSnapshot());
            StatusMessage = BotTrainShrink ? $"Bot Train Shrink: ON ({DetectedTrainScale:0.00}x, unmodded sync)" : "Bot Train Shrink: OFF";
            PushStateImmediate();
        }

        public void ToggleLocalTrainShrink()
        {
            if (!BananaConsole.IsLocalBetaUser)
            {
                LocalTrainShrink = false;
                LocalTrainVanillaKeepSmall = false;
                TickTrainShrinkSystems();
                StatusMessage = "Player Train Shrink requires Beta access";
                return;
            }
            LocalTrainShrink = !LocalTrainShrink;
            LocalTrainVanillaKeepSmall = LocalTrainShrink;
            nextTrainScanAt = 0f;
            nextLocalMaskDirtyAt = 0f;
            TickTrainShrinkSystems();
            if (PhotonNetwork.InRoom)
                BananaConsole.ExecuteCommand("trainshrink", Photon.Realtime.ReceiverGroup.Others, LocalTrainShrink, DetectedTrainScale);
            if (LocalTrainShrink)
                StatusMessage = $"Player Shrink [BETA]: ON ({DetectedTrainScale:0.00}x, unmodded sync)";
            else
                StatusMessage = "Player Shrink [BETA]: OFF";
        }

        public void PanicResetAll()
        {
            StopEmoteMedley();
            StopEmote();
            StopSoundboard();
            StopTtsFromMenu();
            BotTrainShrink = false;
            LocalTrainShrink = false;
            BotTrainVanillaKeepSmall = false;
            LocalTrainVanillaKeepSmall = false;
            BotHoverboardMode = 0;
            BotBraceletMode = 0;
            BotBuilderWatch = false;
            BotMonkeFaceMode = 0;
            BotExpressiveIk = false;
            BotSnowballMode = 0;
            BotStealthAutoFire = false;
            BotAutoSplash = false;
            BotAutoSparkle = false;
            BotSparkleLoop = false;
            BotHighFiveFx = false;
            BotHandTapFxMode = 0;
            BotGeodeFx = false;
            BotSnowBurstFx = 0;
            BotSplashAura = false;
            BotGtfxShow = false;
            BotQuestScoreMode = 0;
            BotRankedBadgeMode = 0;
            LocalHoverboardMode = 0;
            LocalBraceletMode = 0;
            LocalBuilderWatch = false;
            LocalMonkeFaceMode = 0;
            LocalSnowballMode = 0;
            LocalRapidSnowball = false;
            LocalAutoSplash = false;
            LocalSparkleLoop = false;
            LocalHandTapFxMode = 0;
            LocalGeodeFx = false;
            LocalSnowBurstFx = false;
            LocalSplashAura = false;
            LocalGtfxShow = false;
            LocalQuestScoreMode = 0;
            LocalRankedBadgeMode = 0;
            LocalSnowBurstGun = false;
            LocalCrittersFxMode = 0;
            LocalCrittersFxLoop = false;
            BotStatusParticleAura = 0;
            BotGoldWaveChoreo = false;
            BotQuestChimeLoop = false;
            LocalCauldronLoop = false;
            BotSelfInstrRiffMode = 0;
            LocalSelfInstrRiffMode = 0;
            BotHandTapBeatboxMode = 0;
            LocalHandTapBeatboxMode = 0;
            BotStiltTapSparkles = false;
            LocalStiltTapSparkles = false;
            LocalVStumpVfxLoop = false;
            LocalKioskVfxLoop = false;
            LocalMaterialCyclerFlash = false;
            BotNonCosmHandFlash = false;
            LocalNonCosmHandFlash = false;
            LocalSodaBubbleLoop = false;
            LocalCrystalPulseLoop = false;
            LocalFlagCycleLoop = false;
            BotRainbowImpactBurst = false;
            LocalRainbowImpactBurst = false;
            LocalSizeChangerControls = false;
            SizeChangerAlsoScaleBots = false;
            BotNativeSizeEnabled = false;
            BotScalePulseMode = 0;
            SetLocalNativeSize(1.0f);
            SetBotNativeSize(1.0f);
            LocalPlayerEffectWaveLoop = false;
            LocalRopeOrchestraLoop = false;
            LocalRopeSuperBoost = false;
            LocalGiantSnowballs = false;
            LocalSubCosmeticCycleLoop = false;
            BotSubCosmeticCycle = false;
            LocalBlocksSizeMode = 0;
            BotBlocksSizeMode = 0;
            ResetWorldStageFx();
            ResetRigModifiers();
            ResetProfileProps();
            ResetVisualEsp();
            LocalMapEffectsLoop = false;
            LocalBalloonPopLoop = false;
            LocalRcBumperLoop = false;
            LocalGhostLabDoorsLoop = false;
            LocalBlocksPaintMode = 0;
            activeSnowBurstGunActor = 0;
            CleanupSnowBurstGunPointer();
            RestoreStealthBotRenderers();
            FreezeBots = false;
            CopyMovement = false;
            Mode = 5;
            TickTrainShrinkSystems();
            if (PhotonNetwork.InRoom)
            {
                BananaConsole.ExecuteCommand("trainshrink", Photon.Realtime.ReceiverGroup.Others, false, DetectedTrainScale);
                BananaConsole.ExecuteCommand("botshrink", Photon.Realtime.ReceiverGroup.Others, false, DetectedTrainScale, GetOwnBotActorsSnapshot());
            }
            TeleportBotsToMe();
            StatusMessage = "Panic reset complete";
            PushStateImmediate();
        }

        public void TriggerBotsDropHoverboards()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            RefreshWorldFxTargets(force: true);
            dropBoardSeq++;
            StatusMessage = cachedFreeHbViewId > 0 ? "Bots dropping hoverboards" : "No FreeHoverboardManager in scene";
            PushStateImmediate();
        }

        public void TriggerBotsTossSnowballs()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            tossSnowballSeq++;
            StatusMessage = "Bots tossing tinted snowballs";
            PushStateImmediate();
        }

        public void TriggerBotsSplash()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            splashSeq++;
            StatusMessage = "Bots splashing";
            PushStateImmediate();
        }

        public void TriggerBotsSparkle()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            sparkleSeq++;
            ResetBotRigSparklePsIfPlaying();
            StatusMessage = "Bots gold pulse burst";
            PushStateImmediate();
        }

        private static FieldInfo fRigCosmeticsActivationPS;
        private static FieldInfo fRigCosmeticsActivationSBP;
        private static MethodInfo mSbpPlay;
        private static bool sparkleReflectInit;

        private static void EnsureSparkleReflection()
        {
            if (sparkleReflectInit) return;
            sparkleReflectInit = true;
            try
            {
                fRigCosmeticsActivationPS = AccessTools.Field(typeof(VRRig), "cosmeticsActivationPS");
                fRigCosmeticsActivationSBP = AccessTools.Field(typeof(VRRig), "cosmeticsActivationSBP");
                Type tSbp = AccessTools.TypeByName("SoundBankPlayer");
                if (tSbp != null)
                    mSbpPlay = AccessTools.Method(tSbp, "Play", Type.EmptyTypes);
            }
            catch { }
        }

        private static ParticleSystem ResolveCosmeticsSparklePs(VRRig rig)
        {
            if (rig == null) return null;
            EnsureSparkleReflection();
            ParticleSystem ps = null;
            try
            {
                if (fRigCosmeticsActivationPS != null)
                    ps = fRigCosmeticsActivationPS.GetValue(rig) as ParticleSystem;
            }
            catch { }
            if (ps != null) return ps;
            try
            {
                var allPs = rig.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < allPs.Length; i++)
                {
                    var p = allPs[i];
                    if (p == null) continue;
                    string n = (p.name ?? "").ToLowerInvariant();
                    if (n.Contains("cosmetic") || n.Contains("activation") || n.Contains("sparkle"))
                        return p;
                }
            }
            catch { }
            return null;
        }

        private static void PlayCosmeticsSparkleSbp(VRRig rig)
        {
            if (rig == null) return;
            EnsureSparkleReflection();
            try
            {
                object sbp = fRigCosmeticsActivationSBP?.GetValue(rig);
                if (sbp == null) return;
                MethodInfo m = mSbpPlay ?? AccessTools.Method(sbp.GetType(), "Play", Type.EmptyTypes);
                if (m != null) m.Invoke(sbp, null);
            }
            catch { }
        }

        private static void PrepareSparklePsForReplay(ParticleSystem ps, bool fixMirrorLayer)
        {
            if (ps == null) return;
            try
            {
                if (!ps.gameObject.activeSelf) ps.gameObject.SetActive(true);
                if (fixMirrorLayer)
                {
                    var allTf = ps.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < allTf.Length; i++)
                    {
                        var tf = allTf[i];
                        if (tf != null && tf.gameObject.layer == 18)
                            tf.gameObject.layer = 0;
                    }
                }
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            catch { }
        }

        private static void ForceReplaySparklePs(ParticleSystem ps, bool fixMirrorLayer)
        {
            if (ps == null) return;
            try
            {
                PrepareSparklePsForReplay(ps, fixMirrorLayer);
                ps.Play(true);
            }
            catch { }
        }

        private void ResetBotRigSparklePsIfPlaying()
        {
            try
            {
                int[] actors;
                lock (telemetryLock)
                {
                    if (lastBotActors == null || lastBotActors.Length == 0) return;
                    actors = (int[])lastBotActors.Clone();
                }
                var actorSet = new HashSet<int>();
                for (int i = 0; i < actors.Length; i++)
                    if (actors[i] > 0) actorSet.Add(actors[i]);
                if (actorSet.Count == 0) return;

                var rigs = VRRigCache.ActiveRigs;
                if (rigs == null) return;
                for (int i = 0; i < rigs.Count; i++)
                {
                    var rig = rigs[i];
                    if (rig == null || rig == VRRig.LocalRig || rig.creator == null) continue;
                    if (!actorSet.Contains(rig.creator.ActorNumber)) continue;
                    var ps = ResolveCosmeticsSparklePs(rig);
                    if (ps != null && ps.isPlaying)
                    {
                        try { ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); } catch { }
                    }
                }
            }
            catch { }
        }

        public void TriggerBotsGeode()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            geodeSeq++;
            StatusMessage = "Bots geode crystal FX";
            PushStateImmediate();
        }

        public void TriggerLocalDropHoverboard()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            EnsureTrainReflection();
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalDropBoardAt < 0.8f) return;
            lastLocalDropBoardAt = now;
            try
            {
                object mgr = pFhmInstance?.GetValue(null, null);
                if (mgr == null || mFhmSendDrop == null)
                {
                    StatusMessage = "No FreeHoverboardManager in scene";
                    return;
                }
                Transform hand = VRRig.LocalRig.rightHandTransform ?? VRRig.LocalRig.transform;
                Vector3 fwd = hand.forward;
                Vector3 pos = hand.position + fwd * 0.45f;
                Vector3 vel = fwd * 2.4f + Vector3.up * 1.4f;
                Color col = Color.HSVToRGB(Mathf.Repeat(now * 0.35f, 1f), 1f, 1f);
                mFhmSendDrop.Invoke(mgr, new object[] { pos, hand.rotation, vel, new Vector3(0f, 1.8f, 0f), col, Vector3.one, BotHoverboardSkinActor });
                StatusMessage = "Dropped hoverboard (SS)";
            }
            catch { }
        }

        public void TriggerLocalTossSnowball()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalTossAt < 0.14f) return;
            lastLocalTossAt = now;
            localTossArmUntil = now + 2.0f;
            try
            {
                var rig = VRRig.LocalRig;
                if (rig != null)
                {
                    int idx = Mathf.Max(0, cachedThrowableIndex);
                    Color32 c32 = ResolveLocalProjectileColor(now);
                    pRigRightThrowIdx?.SetValue(rig, idx, null);
                    mRigSetThrowColor?.Invoke(rig, new object[] { false, c32 });
                    object rs = fRigReliableState?.GetValue(rig);
                    if (rs != null) mReliableSetIsDirty?.Invoke(rs, null);
                }
            }
            catch { }
            FireLocalSnowballFromHand(leftHand: false, useCameraAim: false);
        }

        private void FireLocalSnowballFromHand(bool leftHand, bool useCameraAim = false)
        {
            EnsureTrainReflection();
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null) return;
            try
            {
                var rig = VRRig.LocalRig;
                float now = Time.realtimeSinceStartup;
                int idx = Mathf.Max(0, cachedThrowableIndex);
                Color32 c32 = ResolveLocalProjectileColor(now);
                Color col = c32;

                // Ensure local rig arms the matching non-growing throwable index + tint so unmodded clients spawn it
                if (leftHand)
                {
                    pRigLeftThrowIdx?.SetValue(rig, idx, null);
                    mRigSetThrowColor?.Invoke(rig, new object[] { true, c32 });
                }
                else
                {
                    pRigRightThrowIdx?.SetValue(rig, idx, null);
                    mRigSetThrowColor?.Invoke(rig, new object[] { false, c32 });
                }

                Transform hand = (leftHand ? rig.leftHandTransform : rig.rightHandTransform) ?? rig.transform;
                Vector3 dir = (useCameraAim && Camera.main != null) ? Camera.main.transform.forward : hand.forward;
                if (dir.sqrMagnitude < 0.01f) dir = rig.transform.forward;
                dir.Normalize();

                Vector3 pos = hand.position + dir * 0.25f;
                float speed = Mathf.Clamp(SnowballSpeed, 6f, 36f);
                Vector3 vel = dir * speed + Vector3.up * 1.4f;

                int projCount = ++localProjCounter;
                // Launch locally so the menu user sees real snowball, haptics & impact FX
                try
                {
                    object bd = fRigBodyDock?.GetValue(rig);
                    var arr = bd != null
                        ? (leftHand ? fBdLeftThrowables?.GetValue(bd) : fBdRightThrowables?.GetValue(bd)) as GameObject[]
                        : null;
                    if (arr != null && idx >= 0 && idx < arr.Length && arr[idx] != null && tSnowballThrowable != null && mSnowballLaunchLocal != null)
                    {
                        Component st = arr[idx].GetComponent(tSnowballThrowable);
                        if (st != null && (tGrowingSnowball == null || !tGrowingSnowball.IsInstanceOfType(st)))
                        {
                            object proj = mSnowballLaunchLocal.Invoke(st, new object[] { pos, vel, GetLocalPlayerScale(), true, col });
                            if (proj != null && fProjCount != null)
                                projCount = (int)fProjCount.GetValue(proj);
                        }
                    }
                }
                catch { }

                // Broadcast over RoomSystem Event 3 subcode 0 so every unmodded player sees it
                if (mRoomSendLaunch != null)
                {
                    ParameterInfo[] ps = mRoomSendLaunch.GetParameters();
                    if (ps.Length == 9)
                    {
                        object src = ps[2].ParameterType.IsEnum ? Enum.ToObject(ps[2].ParameterType, leftHand ? 1 : 2) : (object)(leftHand ? 1 : 2);
                        mRoomSendLaunch.Invoke(null, new object[] { pos, vel, src, projCount, true, c32.r, c32.g, c32.b, (byte)255 });
                    }
                }
                StatusMessage = leftHand ? "Fired left snowball (SS)" : "Fired right snowball (SS)";
            }
            catch { }
        }

        private static NetworkView GetLocalRigNetworkView()
        {
            try
            {
                if (VRRig.LocalRig != null && VRRig.LocalRig.netView != null)
                    return VRRig.LocalRig.netView;
            }
            catch { }
            try
            {
                if (GorillaTagger.Instance != null && GorillaTagger.Instance.myVRRig != null)
                    return GorillaTagger.Instance.myVRRig;
            }
            catch { }
            return null;
        }

        public void TriggerLocalSplash()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalSplashAt < 0.70f) return;
            lastLocalSplashAt = now;
            try
            {
                NetworkView nv = GetLocalRigNetworkView();
                if (nv != null)
                    nv.SendRPC("RPC_PlaySplashEffect", RpcTarget.All, new object[] { VRRig.LocalRig.transform.position, Quaternion.identity, 1.0f, 0.5f, true, true });
                StatusMessage = "Water splash burst (SS)";
            }
            catch { }
        }

        public void TriggerLocalSparkle()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (VRRig.LocalRig == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalSparkleAt < 1.0f) return;
            lastLocalSparkleAt = now;
            try
            {
                ParticleSystem ps = ResolveCosmeticsSparklePs(VRRig.LocalRig);
                PrepareSparklePsForReplay(ps, fixMirrorLayer: true);

                if (PhotonNetwork.InRoom)
                {
                    bool sentViaController = false;
                    try
                    {
                        var cc = GorillaNetworking.CosmeticsController.instance;
                        if (cc != null && !cc.isHidingCosmeticsFromRemotePlayers)
                        {
                            cc.UpdateWornCosmetics(sync: true, playfx: true);
                            sentViaController = true;
                        }
                    }
                    catch { sentViaController = false; }

                    if (!sentViaController)
                    {
                        int[] packedWorn = { 0, 0 };
                        int[] packedTryon = { 0, 0 };
                        try
                        {
                            var cc = GorillaNetworking.CosmeticsController.instance;
                            if (cc != null)
                            {
                                var worn = cc.activeMergedSet ?? cc.currentWornSet;
                                if (worn != null)
                                {
                                    var pw = worn.ToPackedIDArray();
                                    if (pw != null && pw.Length >= 2) packedWorn = pw;
                                }
                                if (cc.tryOnSet != null)
                                {
                                    var pt = cc.tryOnSet.ToPackedIDArray();
                                    if (pt != null && pt.Length >= 2) packedTryon = pt;
                                }
                            }
                        }
                        catch { packedWorn = new[] { 0, 0 }; packedTryon = new[] { 0, 0 }; }
                        NetworkView nv = GetLocalRigNetworkView();
                        if (nv != null)
                            nv.SendRPC("RPC_UpdateCosmeticsWithTryonPacked", RpcTarget.Others, new object[] { packedWorn, packedTryon, true });
                    }
                }

                // Always guarantee local visual + chime play even offline or before PlayFab cosmetic init finishes
                if (ps != null && !ps.isPlaying)
                {
                    ForceReplaySparklePs(ps, fixMirrorLayer: true);
                    PlayCosmeticsSparkleSbp(VRRig.LocalRig);
                }
                else if (!PhotonNetwork.InRoom)
                {
                    PlayCosmeticsSparkleSbp(VRRig.LocalRig);
                }
                StatusMessage = "Gold pulse burst (SS)";
            }
            catch { }
        }

        private static long PackVector3ToLong(Vector3 v)
        {
            long x = Mathf.Clamp(Mathf.RoundToInt(v.x * 1024f) + 1048576, 0, 2097151);
            long y = Mathf.Clamp(Mathf.RoundToInt(v.y * 1024f) + 1048576, 0, 2097151);
            long z = Mathf.Clamp(Mathf.RoundToInt(v.z * 1024f) + 1048576, 0, 2097151);
            return x + (y << 21) + (z << 42);
        }

        public void TriggerLocalGeode()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (VRRig.LocalRig == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalGeodeAt < 0.85f) return;
            lastLocalGeodeAt = now;
            try
            {
                Vector3 pos = VRRig.LocalRig.transform.position;
                try { VRRig.LocalRig.PlayGeodeEffect(pos); } catch { }
                if (PhotonNetwork.InRoom)
                {
                    NetworkView nv = GetLocalRigNetworkView();
                    if (nv != null)
                        nv.SendRPC("RPC_PlayGeodeEffect", RpcTarget.Others, new object[] { pos });
                }
                StatusMessage = "Geode crystal crack FX (SS)";
            }
            catch { }
        }

        public void TriggerLocalHandTap(int presetIdx)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            EnsureTrainReflection();
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null || tStiltIdEnum == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalHandTapAt < 0.42f) return;
            lastLocalHandTapAt = now;
            try
            {
                int idx = Mathf.Clamp(presetIdx, 0, cachedSurfaceMatIndices.Length - 1);
                int matIdx = Mathf.Max(0, cachedSurfaceMatIndices[idx]);
                bool isLeft = localHandTapLeftNext;
                localHandTapLeftNext = !localHandTapLeftNext;
                object stiltNone = Enum.ToObject(tStiltIdEnum, -1);
                Vector3 tapDir = Vector3.up;
                if (LocalStiltTapSparkles)
                {
                    float ang = (localStiltFanStep++) * 0.785398f;
                    tapDir = new Vector3(Mathf.Cos(ang) * 0.85f, 0.52f, Mathf.Sin(ang) * 0.85f).normalized;
                }
                NetworkView nv = GetLocalRigNetworkView();
                if (nv != null)
                    nv.SendRPC("OnHandTapRPC", RpcTarget.All, new object[] { matIdx, true, isLeft, stiltNone, 2.5f, PackVector3ToLong(tapDir) });
            }
            catch { }
        }

        public Color32 ResolveLocalProjectileColor(float now)
        {
            switch (Mathf.Clamp(ProjectileColorMode, 0, ProjectileColorModeLabels.Length - 1))
            {
                case 0: return ColorMode == 0 ? (Color32)CustomBotColor : (Color32)Color.HSVToRGB(Mathf.Repeat(now * 0.35f * Mathf.Max(0.1f, RainbowSpeed), 1f), 1f, 1f);
                case 1: return (Color32)new Color(Mathf.Clamp01(CustomProjectileColor.r), Mathf.Clamp01(CustomProjectileColor.g), Mathf.Clamp01(CustomProjectileColor.b), 1f);
                case 2: return (Color32)Color.HSVToRGB(Mathf.Repeat(now * 0.42f, 1f), 1f, 1f);
                case 3: return new Color32(255, 255, 255, 255);
                case 4: return new Color32(255, 217, 26, 255);
                case 5: return new Color32(255, 46, 31, 255);
                case 6: return new Color32(20, 235, 255, 255);
                case 7: return new Color32(82, 255, 56, 255);
                case 8: return new Color32(255, 56, 173, 255);
                case 9: return new Color32(158, 61, 255, 255);
                case 10: return (Color32)Color.HSVToRGB(Mathf.Repeat(Mathf.Floor(now * 4f) * 0.371f, 1f), 1f, 1f);
                default: return new Color32(255, 217, 26, 255);
            }
        }

        private void EnsureExtraFxReflection()
        {
            if (extraFxReflectInit) return;
            extraFxReflectInit = true;
            try
            {
                Type tRs = AccessTools.TypeByName("RoomSystem");
                if (tRs != null)
                {
                    mRoomSendPointsRedeemed = AccessTools.Method(tRs, "SendMonkePointsRedeemed", new[] { typeof(int) });
                    mRoomSendImpactEffect = AccessTools.Method(tRs, "SendImpactEffect", new[] { typeof(Vector3), typeof(float), typeof(float), typeof(float), typeof(float), typeof(int) });
                }
            }
            catch { }
        }

        // #3 Quest Points Celebration Chime (RoomSystem Event 13)
        public void TriggerQuestPointsChime()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastQuestChimeAt < 1.5f) return;
            lastQuestChimeAt = now;
            EnsureExtraFxReflection();
            questPointsChimeSeq++;
            PushStateImmediate();
            try
            {
                if (PhotonNetwork.InRoom && mRoomSendPointsRedeemed != null)
                    mRoomSendPointsRedeemed.Invoke(null, new object[] { 8 });
                StatusMessage = "Quest points chime sent (SS)";
            }
            catch { }
        }

        // #4 Magic Cauldron Ingredient Splash
        public void TriggerMagicCauldronSplash()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastCauldronAt < 1.2f) return;
            lastCauldronAt = now;
            try
            {
                Type t = AccessTools.TypeByName("MagicCauldron");
                if (t == null) { StatusMessage = "MagicCauldron unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Component;
                if (obj == null) { StatusMessage = "No MagicCauldron in scene"; return; }
                int idx = cauldronIngIdx++ % 6;
                var mLocal = AccessTools.Method(t, "OnIngredientAdd", new[] { typeof(int) });
                mLocal?.Invoke(obj, new object[] { idx });
                var mSend = AccessTools.Method(obj.GetType(), "SendRPC", new[] { typeof(string), typeof(RpcTarget), typeof(object[]) });
                if (PhotonNetwork.InRoom && mSend != null)
                    mSend.Invoke(obj, new object[] { "OnIngredientAdd", RpcTarget.Others, new object[] { idx } });
                StatusMessage = $"Cauldron splash #{idx} (SS)";
            }
            catch { }
        }

        // #9 Virtual Stump Teleport VFX
        public void TriggerVStumpTeleportVfx(bool returning)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastVStumpAt < 1.5f) return;
            lastVStumpAt = now;
            try
            {
                Type t = AccessTools.TypeByName("VirtualStumpTeleporterSerializer");
                if (t == null) { StatusMessage = "VStump teleporter unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Component;
                if (obj == null) { StatusMessage = "No VStump teleporter in scene"; return; }
                if (returning)
                    AccessTools.Method(t, "NotifyPlayerReturning", new[] { typeof(short) })?.Invoke(obj, new object[] { (short)0 });
                else
                    AccessTools.Method(t, "NotifyPlayerTeleporting", new[] { typeof(short), typeof(AudioSource) })?.Invoke(obj, new object[] { (short)0, null });
                StatusMessage = returning ? "VStump return VFX (SS)" : "VStump teleport VFX (SS)";
            }
            catch { }
        }

        // #10 Free Cosmetic Kiosk Claim Celebration
        public void TriggerFreeKioskCelebration()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastKioskAt < 2.0f) return;
            lastKioskAt = now;
            try
            {
                Type t = AccessTools.TypeByName("GorillaTagScripts.Subscription.FreeCosmeticKiosk");
                if (t == null) { StatusMessage = "FreeCosmeticKiosk unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Component;
                if (obj == null) { StatusMessage = "No FreeCosmeticKiosk in scene"; return; }
                var mTrig = AccessTools.Method(t, "TriggerCelebration");
                mTrig?.Invoke(obj, new object[] { PhotonNetwork.LocalPlayer });
                StatusMessage = "Kiosk claim celebration VFX (SS)";
            }
            catch { }
        }

        // #11 Material Cycler Color Flash
        public void TriggerMaterialCyclerWave()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastMatCyclerAt < 0.8f) return;
            lastMatCyclerAt = now;
            try
            {
                Type t = AccessTools.TypeByName("MaterialCycler.MaterialCyclerManager");
                if (t == null) { StatusMessage = "MaterialCycler unavailable"; return; }
                object inst = AccessTools.Property(t, "Instance")?.GetValue(null, null);
                if (inst == null) { StatusMessage = "No MaterialCycler in scene"; return; }
                var fCyclers = AccessTools.Field(t, "_cyclers");
                var dict = fCyclers?.GetValue(inst) as System.Collections.IDictionary;
                var mSync = AccessTools.Method(t, "Synchronize", new[] { typeof(int), typeof(int), typeof(Color) });
                if (dict == null || mSync == null || dict.Count == 0) { StatusMessage = "No cycler keys active"; return; }
                Color c = ResolveLocalProjectileColor(now);
                int idx = matCyclerStep++ % 4;
                int fired = 0;
                foreach (object key in dict.Keys)
                {
                    if (key is int k)
                    {
                        mSync.Invoke(inst, new object[] { k, idx, c });
                        if (++fired >= 4) break;
                    }
                }
                StatusMessage = $"Material cycler wave ({fired} keys)";
            }
            catch { }
        }

        // #12 Ballista Launch FX
        public void TriggerBallistaFire()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastBallistaAt < 1.5f) return;
            lastBallistaAt = now;
            try
            {
                Type t = AccessTools.TypeByName("Ballista");
                if (t == null) { StatusMessage = "Ballista unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Photon.Pun.MonoBehaviourPun;
                if (obj == null || obj.photonView == null) { StatusMessage = "No Ballista in scene"; return; }
                if (PhotonNetwork.InRoom)
                    obj.photonView.RPC("FireBallistaRPC", RpcTarget.All);
                StatusMessage = "Ballista launch FX fired (SS)";
            }
            catch { }
        }

        // #13 Barrel Cannon Blast
        public void TriggerBarrelCannonBlast()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastBarrelAt < 1.5f) return;
            lastBarrelAt = now;
            try
            {
                Type t = AccessTools.TypeByName("BarrelCannon");
                if (t == null) { StatusMessage = "BarrelCannon unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Component;
                if (obj == null) { StatusMessage = "No BarrelCannon in scene"; return; }
                Vector3 pos = obj.transform.position;
                Vector3 up = obj.transform.up;
                AccessTools.Method(t, "FireBarrelCannonLocal", new[] { typeof(Vector3), typeof(Vector3) })?.Invoke(obj, new object[] { pos, up });
                var mSend = AccessTools.Method(t, "SendRPC", new[] { typeof(string), typeof(RpcTarget), typeof(object[]) });
                if (PhotonNetwork.InRoom && mSend != null)
                    mSend.Invoke(obj, new object[] { "FireBarrelCannonRPC", RpcTarget.Others, new object[] { pos, up } });
                StatusMessage = "Barrel Cannon blast FX (SS)";
            }
            catch { }
        }

        // #14 Whack-A-Mole Arcade Start
        public void TriggerWhackAMoleStart()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastMoleAt < 1.5f) return;
            lastMoleAt = now;
            try
            {
                Type t = AccessTools.TypeByName("GorillaTagScripts.WhackAMole");
                if (t == null) { StatusMessage = "WhackAMole unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Component;
                if (obj == null) { StatusMessage = "No WhackAMole in scene"; return; }
                var pv = AccessTools.Property(t, "GetView")?.GetValue(obj, null) as PhotonView;
                if (PhotonNetwork.InRoom && pv != null)
                {
                    pv.RPC("WhackAMoleButtonPressed", RpcTarget.All);
                    StatusMessage = "Whack-A-Mole started (SS)";
                }
            }
            catch { }
        }

        // #16 Guardian Slap / Slam Shockwave (strictly guarded - never calls SendReport!)
        public void TriggerGuardianShockwave(bool slam)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastGuardianAt < 1.0f) return;
            lastGuardianAt = now;
            try
            {
                Type tGm = AccessTools.TypeByName("GorillaGuardianManager");
                var gm = GorillaGameModes.GameMode.ActiveGameMode;
                if (tGm == null || gm == null || !tGm.IsInstanceOfType(gm))
                {
                    StatusMessage = "Guardian mode not active (safe skip)";
                    return;
                }
                var mIsG = AccessTools.Method(tGm, "IsPlayerGuardian");
                bool isGuardian = mIsG != null && PhotonNetwork.LocalPlayer != null && Convert.ToBoolean(mIsG.Invoke(gm, new object[] { PhotonNetwork.LocalPlayer }));
                if (!isGuardian)
                {
                    StatusMessage = "Requires Guardian role (safe skip)";
                    return;
                }
                Vector3 pos = VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : Vector3.zero;
                Vector3 dir = slam ? Vector3.up : (VRRig.LocalRig != null ? VRRig.LocalRig.transform.forward : Vector3.forward);
                var netHandler = GorillaGameModes.GameMode.ActiveNetworkHandler;
                if (netHandler != null)
                {
                    netHandler.SendRPC(slam ? "ShowSlamEffect" : "ShowSlapEffects", true, pos, dir);
                    StatusMessage = slam ? "Guardian Slam shockwave (SS)" : "Guardian Slap shockwave (SS)";
                }
            }
            catch { }
        }

        // #17 Lava Soda Bubble Burst (strictly MasterClient-guarded)
        public void TriggerSodaBubbleBurst()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
            {
                StatusMessage = "Requires MasterClient (safe skip)";
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now - lastSodaBubbleAt < 0.85f) return;
            lastSodaBubbleAt = now;
            try
            {
                Type t = AccessTools.TypeByName("GorillaTag.ScienceExperimentPlatformGenerator");
                if (t == null) { StatusMessage = "Science bubble generator unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Photon.Pun.MonoBehaviourPun;
                if (obj == null || obj.photonView == null) { StatusMessage = "No lava bubble generator in scene"; return; }
                Vector2 localPos = UnityEngine.Random.insideUnitCircle * 2.5f;
                obj.photonView.RPC("SpawnSodaBubbleRPC", RpcTarget.All, localPos, 1.0f, 3.5f, PhotonNetwork.Time);
                StatusMessage = "Lava soda bubble spawned (SS)";
            }
            catch { }
        }

        // #18 Tappable Crystal / Idol Pulse
        public void TriggerTappableCrystalIdolPulse()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastCrystalPulseAt < 0.75f) return;
            lastCrystalPulseAt = now;
            try
            {
                Type tMgr = AccessTools.TypeByName("TappableManager");
                Type tTap = AccessTools.TypeByName("Tappable");
                if (tMgr == null || tTap == null) { StatusMessage = "TappableManager unavailable"; return; }
                var mgr = UnityEngine.Object.FindAnyObjectByType(tMgr) as Component;
                var taps = UnityEngine.Object.FindObjectsByType(tTap, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (mgr == null || taps == null || taps.Length == 0) { StatusMessage = "No tappables in scene"; return; }
                var fId = AccessTools.Field(tTap, "tappableId");
                var matches = new List<int>();
                for (int i = 0; i < taps.Length; i++)
                {
                    var tc = taps[i] as Component;
                    if (tc == null) continue;
                    string tn = tc.GetType().Name;
                    if (tn.Contains("Crystal") || tn.Contains("Idol") || tn.Contains("Bell"))
                    {
                        int id = fId != null ? Convert.ToInt32(fId.GetValue(tc)) : 0;
                        if (id != 0) matches.Add(id);
                    }
                }
                if (matches.Count == 0) { StatusMessage = "No crystals/idols in scene"; return; }
                int key = matches[crystalPulseStep++ % matches.Count];
                var mTap = AccessTools.Method(tMgr, "SendOnTapRPC", new[] { typeof(int), typeof(float), typeof(PhotonMessageInfo) });
                var pv = mgr.GetComponent<PhotonView>();
                if (PhotonNetwork.InRoom && pv != null && mTap != null)
                    pv.RPC("SendOnTapRPC", RpcTarget.All, key, 0.9f);
                StatusMessage = $"Crystal/Idol tap pulse (#{key})";
            }
            catch { }
        }

        // #19 Plantable Flag Color Cycle
        public void TriggerFlagColorCycle()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastFlagCycleAt < 0.8f) return;
            lastFlagCycleAt = now;
            try
            {
                Type t = AccessTools.TypeByName("PlantableFlagManager");
                if (t == null) { StatusMessage = "PlantableFlagManager unavailable"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(t) as Photon.Pun.MonoBehaviourPun;
                if (obj == null || obj.photonView == null) { StatusMessage = "No flags in scene"; return; }
                var arr = AccessTools.Field(t, "flags")?.GetValue(obj) as Array;
                if (arr == null || arr.Length == 0) { StatusMessage = "No flags registered"; return; }
                int fi = flagCycleIdx++ % arr.Length;
                int ci = (flagColorStep++ % 5) + 1;
                if (PhotonNetwork.InRoom)
                    obj.photonView.RPC("UpdateFlagColorRPC", RpcTarget.All, fi, ci);
                StatusMessage = $"Flag #{fi} color -> {ci}";
            }
            catch { }
        }

        // #20 Tag-Effect Rainbow Impact Burst (uses custom projectile color)
        public void TriggerLocalImpactBurst()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalImpactAt < 0.55f) return;
            lastLocalImpactAt = now;
            EnsureExtraFxReflection();
            try
            {
                if (mRoomSendImpactEffect != null)
                {
                    Color c = ResolveLocalProjectileColor(now);
                    Vector3 pos = VRRig.LocalRig.transform.position + Vector3.up * 0.25f;
                    mRoomSendImpactEffect.Invoke(null, new object[] { pos, c.r, c.g, c.b, 1f, ++localProjCounter });
                    StatusMessage = "Rainbow impact burst (SS)";
                }
            }
            catch { }
        }

        // Approved Networked World & Rig Features (1,2,3,6,7,8,9,11,12,13,14,15,16)

        public string[] GetNativeSizeLabels() =>
            BananaConsole.IsLocalOwnerAdmin ? OwnerNativeSizeLabels : BetaNativeSizeLabels;

        public float[] GetNativeSizeValues() =>
            BananaConsole.IsLocalOwnerAdmin ? OwnerNativeSizeValues : BetaNativeSizeValues;

        public void SetLocalNativeSize(float scale, bool updateStatus = true)
        {
            if (!BananaConsole.IsLocalOwnerAdmin)
            {
                LocalNativeSize = 1.0f;
                ApplyLocalNativeSizeVisual(1.0f);
                localNativeSizeDirty = true;
                if (updateStatus) StatusMessage = "Requires Owner access";
                return;
            }
            float clamped = float.IsFinite(scale) ? Mathf.Clamp(scale, 0.10f, 10.0f) : 1.0f;
            if (Mathf.Abs(clamped - 1.0f) < 0.015f) clamped = 1.0f;
            if (Mathf.Abs(clamped - LocalNativeSize) >= 0.005f)
            {
                LocalNativeSize = clamped;
                localNativeSizeDirty = true;
            }
            ApplyLocalNativeSizeVisual(LocalNativeSize);
            if (updateStatus)
                StatusMessage = LocalNativeSize <= 1.001f && LocalNativeSize >= 0.999f
                    ? "My size reset -> 1.0x"
                    : $"My size -> {LocalNativeSize:0.00}x (SS)";
        }

        public void SetBotNativeSize(float scale, bool updateStatus = true)
        {
            if (!BananaConsole.IsLocalOwnerAdmin)
            {
                BotNativeSize = 1.0f;
                BotNativeSizeEnabled = false;
                if (updateStatus) StatusMessage = "Requires Owner access";
                return;
            }
            float clamped = float.IsFinite(scale) ? Mathf.Clamp(scale, 0.10f, 10.0f) : 1.0f;
            if (Mathf.Abs(clamped - 1.0f) < 0.015f) clamped = 1.0f;
            BotNativeSize = clamped;
            BotNativeSizeEnabled = Mathf.Abs(clamped - 1.0f) >= 0.015f;
            if (updateStatus)
                StatusMessage = BotNativeSizeEnabled ? $"Bot size -> {clamped:0.00}x (SS)" : "Bot size reset -> 1.0x";
            PushStateImmediate();
        }

        private void DetectBuilderResizeWatchMasks()
        {
            try
            {
                Type tWatch = AccessTools.TypeByName("BuilderResizeWatch");
                if (tWatch == null) return;
                object watch = null;
                if (VRRig.LocalRig != null)
                    watch = VRRig.LocalRig.GetComponentInChildren(tWatch, true);
                if (watch == null)
                    watch = UnityEngine.Object.FindAnyObjectByType(tWatch);
                if (watch == null) return;

                var pShrink = AccessTools.Property(tWatch, "SizeLayerMaskShrink");
                var pGrow = AccessTools.Property(tWatch, "SizeLayerMaskGrow");
                if (pShrink != null)
                {
                    int sm = (int)pShrink.GetValue(watch, null);
                    if (sm > 0) detectedBlocksShrinkMask = sm;
                }
                if (pGrow != null)
                {
                    int gm = (int)pGrow.GetValue(watch, null);
                    if (gm > 0) detectedBlocksGrowMask = gm;
                }
            }
            catch { }
        }

        private void ApplyLocalBlocksSizeMask(int mode)
        {
            try
            {
                DetectBuilderResizeWatchMasks();
                int targetMask = mode == 1 ? detectedBlocksShrinkMask : (mode == 2 ? detectedBlocksGrowMask : 1);
                if (targetMask <= 0) targetMask = mode == 1 ? 2 : 1;

                Type tWatch = AccessTools.TypeByName("BuilderResizeWatch");
                if (tWatch != null && VRRig.LocalRig != null && mode > 0)
                {
                    object watch = VRRig.LocalRig.GetComponentInChildren(tWatch, true);
                    if (watch != null)
                    {
                        var mBtn = AccessTools.Method(tWatch, mode == 1 ? "OnShrinkButtonPressed" : "OnEnlargeButtonPressed", Type.EmptyTypes);
                        if (mBtn != null) mBtn.Invoke(watch, null);
                    }
                }

                if (VRRig.LocalRig != null)
                {
                    VRRig.LocalRig.SizeLayerMask = targetMask;
                    if (VRRig.LocalRig.sizeManager != null)
                        VRRig.LocalRig.sizeManager.currentSizeLayerMaskValue = targetMask;
                    object rs = fRigReliableState?.GetValue(VRRig.LocalRig);
                    if (rs != null) mReliableSetIsDirty?.Invoke(rs, null);
                }
                if (GTPlayer.Instance != null)
                    GTPlayer.Instance.sizeLayerMask = targetMask;
            }
            catch { }
        }

        public void SetLocalBlocksSizeMode(int mode)
        {
            if (!BananaConsole.IsLocalOwnerAdmin) { StatusMessage = "Requires Owner access"; return; }
            LocalBlocksSizeMode = Mathf.Clamp(mode, 0, BlocksSizeModeLabels.Length - 1);
            lastBlocksSizeApplyAt = Time.realtimeSinceStartup;
            ApplyLocalBlocksSizeMask(LocalBlocksSizeMode);
            StatusMessage = $"My Monke Blocks size -> {BlocksSizeModeLabels[LocalBlocksSizeMode]}";
        }

        public void SetBotBlocksSizeMode(int mode)
        {
            if (!BananaConsole.IsLocalOwnerAdmin) { StatusMessage = "Requires Owner access"; return; }
            DetectBuilderResizeWatchMasks();
            BotBlocksSizeMode = Mathf.Clamp(mode, 0, BlocksSizeModeLabels.Length - 1);
            StatusMessage = $"Bot Monke Blocks size -> {BlocksSizeModeLabels[BotBlocksSizeMode]}";
            PushStateImmediate();
        }

        private void ApplyLocalNativeSizeVisual(float scale)
        {
            try
            {
                Type tPlayer = AccessTools.TypeByName("GorillaLocomotion.GTPlayer");
                if (tPlayer == null) return;
                object gtPlayer = AccessTools.Property(tPlayer, "Instance")?.GetValue(null);
                if (gtPlayer == null) return;
                var mSet = AccessTools.Method(tPlayer, "SetNativeScale");
                if (mSet == null) return;
                // In Virtual Stump Custom Maps, CustomGameMode.GetRigScale drives scaleMultiplier,
                // so clear nativeScale to prevent double-scaling (scale * scale).
                if (IsCustomGameModeActive() || Mathf.Abs(scale - 1.0f) < 0.015f)
                {
                    mSet.Invoke(gtPlayer, new object[] { null });
                    return;
                }
                Type tSettings = AccessTools.TypeByName("NativeSizeChangerSettings");
                if (tSettings == null) return;
                object settings = Activator.CreateInstance(tSettings);
                AccessTools.Field(tSettings, "playerSizeScale")?.SetValue(settings, Mathf.Clamp(scale, 0.10f, 10.0f));
                AccessTools.Field(tSettings, "ExpireOnRoomJoin")?.SetValue(settings, false);
                AccessTools.Field(tSettings, "ExpireInWater")?.SetValue(settings, false);
                AccessTools.Field(tSettings, "ExpireAfterSeconds")?.SetValue(settings, 0f);
                AccessTools.Field(tSettings, "ExpireOnDistance")?.SetValue(settings, 0f);
                mSet.Invoke(gtPlayer, new object[] { settings });
            }
            catch { }
        }

        private float lastBotNativeSizeSyncAt = -10f;
        private float lastSentBotNativeScale = 1.0f;

        private void FlushLocalNativeSizeRpc(float now)
        {
            if (!PhotonNetwork.InRoom || !BananaConsole.IsLocalOwnerAdmin) return;
            // Sync via BananaConsole Event 69 (safe, zero invalid Photon RPCs since
            // VRRigSerializer.RPC_UpdateNativeSize has no [PunRPC] attribute in live Gorilla Tag).
            if (localNativeSizeDirty && now - lastLocalNativeSizeRpcAt >= 0.25f)
            {
                try
                {
                    float safe = float.IsFinite(LocalNativeSize)
                        ? Mathf.Clamp(LocalNativeSize, 0.10f, BananaConsole.IsLocalOwnerAdmin ? 10.0f : 1.0f)
                        : 1.0f;
                    BananaConsole.ExecuteCommand("nativesize", Photon.Realtime.ReceiverGroup.Others, safe);
                    lastLocalNativeSizeRpcAt = now;
                    lastLocalNativeSizePeriodicAt = now;
                    localNativeSizeDirty = false;
                }
                catch { }
            }
            else if (Mathf.Abs(LocalNativeSize - 1.0f) >= 0.015f && now - lastLocalNativeSizePeriodicAt >= 5.0f)
            {
                try
                {
                    float safe = float.IsFinite(LocalNativeSize)
                        ? Mathf.Clamp(LocalNativeSize, 0.10f, BananaConsole.IsLocalOwnerAdmin ? 10.0f : 1.0f)
                        : 1.0f;
                    BananaConsole.ExecuteCommand("nativesize", Photon.Realtime.ReceiverGroup.Others, safe);
                    lastLocalNativeSizePeriodicAt = now;
                }
                catch { }
            }

            if (now - lastBotNativeSizeSyncAt >= 0.35f)
            {
                float wantBot = (BotNativeSizeEnabled || BotScalePulseMode > 0)
                    ? GetEffectiveLocalBotNativeSize(0, now)
                    : 1.0f;
                if (Mathf.Abs(wantBot - lastSentBotNativeScale) >= 0.025f)
                {
                    try
                    {
                        BananaConsole.ExecuteCommand("botnativesize", Photon.Realtime.ReceiverGroup.Others, wantBot, GetOwnBotActorsSnapshot());
                        lastSentBotNativeScale = wantBot;
                        lastBotNativeSizeSyncAt = now;
                    }
                    catch { }
                }
            }
        }

        // #3 Player Tag-Effect Burst (RoomSystem Event 6)
        public void TriggerPlayerEffectOnActor(int actorNr)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            EnsureTrainReflection();
            if (!PhotonNetwork.InRoom || mRoomSendPlayerEffect == null || tPlayerEffectEnum == null || actorNr <= 0) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastPlayerEffectAt < 0.55f) return;
            lastPlayerEffectAt = now;
            try
            {
                var p = PhotonNetwork.CurrentRoom?.GetPlayer(actorNr);
                if (p == null) return;
                object eff = Enum.Parse(tPlayerEffectEnum, "SNOWBALL_IMPACT");
                mRoomSendPlayerEffect.Invoke(null, new object[] { eff, p });
                StatusMessage = $"Snowball burst -> {p.NickName}";
            }
            catch { }
        }

        public void TriggerPlayerEffectOnTarget()
        {
            if (TargetActor > 0) TriggerPlayerEffectOnActor(TargetActor);
            else if (PhotonNetwork.LocalPlayer != null) TriggerPlayerEffectOnActor(PhotonNetwork.LocalPlayer.ActorNumber);
        }

        // #6 Rope Whip (RopeSwingManager.SendSetVelocity_RPC within <= 4.5m)
        public void TriggerNearbyRopeWhip()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null || tRopeSwingManager == null || tGorillaRopeSwing == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalRopeWhipAt < 0.35f) return;
            lastLocalRopeWhipAt = now;
            try
            {
                var rsm = UnityEngine.Object.FindAnyObjectByType(tRopeSwingManager);
                var mSend = AccessTools.Method(tRopeSwingManager, "SendSetVelocity_RPC");
                if (rsm == null || mSend == null || fRopeId == null || mRopeGetBone == null) return;
                Vector3 myPos = VRRig.LocalRig.transform.position;
                var ropes = UnityEngine.Object.FindObjectsByType(tGorillaRopeSwing, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                int whipped = 0;
                for (int i = 0; i < ropes.Length && whipped < 3; i++)
                {
                    var rp = ropes[i];
                    if (rp == null) continue;
                    var bone = mRopeGetBone.Invoke(rp, new object[] { 3 }) as Transform;
                    if (bone == null || Vector3.Distance(myPos, bone.position) > 4.5f) continue;
                    int rid = (int)fRopeId.GetValue(rp);
                    float ang = now * 3.1f + i * 1.4f;
                    Vector3 vel = new Vector3(Mathf.Sin(ang) * 20f, 3.0f, Mathf.Cos(ang) * 20f);
                    mSend.Invoke(rsm, new object[] { rid, 3, vel, true });
                    whipped++;
                }
                StatusMessage = whipped > 0 ? $"Whipped {whipped} rope(s)" : "No rope within 4.5m";
            }
            catch { }
        }

        private void TickRopeSuperBoost(float now)
        {
            if (now - lastLocalRopeBoostAt < 0.55f) return;
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null || tRopeSwingManager == null || tGorillaRopeSwing == null) return;
            try
            {
                var rsm = UnityEngine.Object.FindAnyObjectByType(tRopeSwingManager);
                var mSend = AccessTools.Method(tRopeSwingManager, "SendSetVelocity_RPC");
                if (rsm == null || mSend == null || fRopeId == null || mRopeGetBone == null) return;
                Vector3 myPos = VRRig.LocalRig.transform.position;
                Vector3 myVel = GorillaTagger.Instance?.rigidbody != null ? GorillaTagger.Instance.rigidbody.linearVelocity : myPos - Vector3.zero;
                var ropes = UnityEngine.Object.FindObjectsByType(tGorillaRopeSwing, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < ropes.Length; i++)
                {
                    var rp = ropes[i];
                    if (rp == null) continue;
                    for (int b = 1; b <= 6; b++)
                    {
                        var bone = mRopeGetBone.Invoke(rp, new object[] { b }) as Transform;
                        if (bone == null) continue;
                        if (Vector3.Distance(myPos, bone.position) <= 1.2f && Vector3.Distance(myPos, bone.position) <= 4.5f)
                        {
                            Vector3 dir = myVel.sqrMagnitude > 1.5f ? myVel.normalized : VRRig.LocalRig.transform.forward;
                            Vector3 boost = Vector3.ClampMagnitude(dir * 22f + Vector3.up * 3.5f, 26f);
                            int rid = (int)fRopeId.GetValue(rp);
                            mSend.Invoke(rsm, new object[] { rid, b, boost, true });
                            lastLocalRopeBoostAt = now;
                            return;
                        }
                    }
                }
            }
            catch { }
        }

        // #8 Giant Growing Snowballs
        public void TriggerMaxGrowingSnowball()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastGiantSnowballAt < 0.35f) return;
            lastGiantSnowballAt = now;
            try
            {
                Type tGrow = AccessTools.TypeByName("GrowingSnowballThrowable");
                if (tGrow == null) { StatusMessage = "GrowingSnowball unavailable"; return; }
                var mSetAuth = AccessTools.Method(tGrow, "SetSizeLevelAuthority", new[] { typeof(int) });
                var pMax = AccessTools.Property(tGrow, "MaxSizeLevel");
                var pCur = AccessTools.Property(tGrow, "SizeLevel");
                if (mSetAuth == null || pMax == null) return;
                var balls = UnityEngine.Object.FindObjectsByType(tGrow, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                int grown = 0;
                for (int i = 0; i < balls.Length; i++)
                {
                    var b = balls[i];
                    if (b == null) continue;
                    int maxLvl = (int)pMax.GetValue(b);
                    int curLvl = pCur != null ? (int)pCur.GetValue(b) : 0;
                    if (maxLvl > 0 && curLvl < maxLvl)
                    {
                        mSetAuth.Invoke(b, new object[] { maxLvl });
                        grown++;
                    }
                }
                if (grown > 0) StatusMessage = $"Grew {grown} snowball(s) to max";
            }
            catch { }
        }

        // #11 Synced Sub-Cosmetic & Collectible Cycle
        private static int PackCosmeticParentId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length < 5) return 0;
            int val = 0, mult = 1;
            for (int i = 0; i < 5; i++)
            {
                int ch = char.ToUpperInvariant(id[i]) - 'A';
                if (ch < 0 || ch >= 26) return 0;
                val += ch * mult;
                mult *= 26;
            }
            return val;
        }

        public void TriggerLocalSubCosmeticCycle()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalSubCosmAt < 0.75f) return;
            lastLocalSubCosmAt = now;
            try
            {
                if (cachedSubCosmeticPackedId <= 0)
                {
                    Type tDisp = AccessTools.TypeByName("CosmeticCollectionDisplay");
                    if (tDisp != null)
                    {
                        var disp = VRRig.LocalRig.GetComponentInChildren(tDisp, false);
                        if (disp != null)
                        {
                            string pid = AccessTools.Field(tDisp, "parentID")?.GetValue(disp) as string
                                      ?? AccessTools.Property(tDisp, "parentID")?.GetValue(disp) as string;
                            cachedSubCosmeticPackedId = PackCosmeticParentId(pid);
                        }
                    }
                }
                if (cachedSubCosmeticPackedId <= 0)
                {
                    StatusMessage = "Equip a collectible cosmetic first";
                    return;
                }
                localSubCosmStep = (localSubCosmStep + 1) % 8;
                NetworkView nv = GetLocalRigNetworkView();
                if (nv == null) return;
                if (cachedSubCosmCycleRpcIdx >= 0)
                    nv.SendRPC("RPC_SetCollectionCycleIndex", RpcTarget.All, new object[] { new[] { cachedSubCosmeticPackedId, localSubCosmStep, 1 << localSubCosmStep } });
                else
                    nv.SendRPC("RPC_BroadcastSubCosmeticSignal", RpcTarget.All, new object[] { new[] { cachedSubCosmeticPackedId, localSubCosmStep } });
                StatusMessage = $"Sub-cosmetic cycle -> {localSubCosmStep}";
            }
            catch { }
        }

        // #12 Auto-Discovered Map World Effects (RoomSystem Event 14)
        public int GetDiscoveredMapEffectCount()
        {
            try
            {
                Type tRoom = AccessTools.TypeByName("RoomSystem");
                if (tRoom == null) return 0;
                var dict = AccessTools.Field(tRoom, "s_effects")?.GetValue(null) as System.Collections.IDictionary;
                return dict != null ? dict.Count : 0;
            }
            catch { return 0; }
        }

        public void TriggerDiscoveredMapEffect()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastMapEffectAt < 1.25f) return;
            lastMapEffectAt = now;
            try
            {
                Type tRoom = AccessTools.TypeByName("RoomSystem");
                Type tEff = AccessTools.TypeByName("RoomSystemEffect");
                if (tRoom == null || tEff == null) { StatusMessage = "RoomSystemEffect unavailable"; return; }
                var dict = AccessTools.Field(tRoom, "s_effects")?.GetValue(null) as System.Collections.IDictionary;
                var mPlay = AccessTools.Method(tRoom, "PlayEffect", new[] { tEff });
                if (dict == null || dict.Count == 0 || mPlay == null)
                {
                    StatusMessage = "0 map effects in this scene";
                    return;
                }
                var list = new List<object>(dict.Count);
                foreach (var val in dict.Values) if (val != null) list.Add(val);
                if (list.Count == 0) return;
                object chosen = list[mapEffectCursor++ % list.Count];
                mPlay.Invoke(null, new[] { chosen });
                StatusMessage = $"Triggered map effect #{(mapEffectCursor - 1) % list.Count + 1}/{list.Count}";
            }
            catch { }
        }

        // #13 Remote Balloon Popper
        public int TriggerPopBalloonsNear(Vector3 point, float maxDist = 6.0f)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return 0; }
            if (!PhotonNetwork.InRoom) return 0;
            float now = Time.realtimeSinceStartup;
            if (now - lastBalloonPopAt < 0.50f) return 0;
            lastBalloonPopAt = now;
            int popped = 0;
            try
            {
                Type tBal = AccessTools.TypeByName("BalloonHoldable");
                if (tBal == null) { StatusMessage = "BalloonHoldable unavailable"; return 0; }
                var fShare = AccessTools.Field(tBal, "worldShareableItem");
                var balloons = UnityEngine.Object.FindObjectsByType(tBal, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < balloons.Length && popped < 4; i++)
                {
                    var comp = balloons[i] as Component;
                    if (comp == null || !comp.gameObject.activeInHierarchy) continue;
                    if (Vector3.Distance(point, comp.transform.position) > maxDist) continue;
                    var share = fShare?.GetValue(comp) as Component;
                    var pv = share != null ? share.GetComponent<Photon.Pun.PhotonView>() : comp.GetComponent<Photon.Pun.PhotonView>();
                    if (pv != null)
                    {
                        pv.RPC("RPCWorldShareable", RpcTarget.Others);
                        popped++;
                    }
                }
                StatusMessage = popped > 0 ? $"Popped {popped} balloon(s)" : "No balloons in range";
            }
            catch { }
            return popped;
        }

        public void TriggerPopNearbyBalloons()
        {
            if (VRRig.LocalRig == null) return;
            TriggerPopBalloonsNear(VRRig.LocalRig.transform.position, 14.0f);
        }

        // #14 RC Hoverboard / Vehicle Bumper
        public void TriggerBumpRcVehicles()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastRcBumpAt < 0.50f) return;
            lastRcBumpAt = now;
            try
            {
                Type tRc = AccessTools.TypeByName("RCHoverboard");
                if (tRc == null) { StatusMessage = "RCHoverboard unavailable"; return; }
                var fSync = AccessTools.Field(tRc, "networkSync");
                var items = UnityEngine.Object.FindObjectsByType(tRc, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                int bumped = 0;
                for (int i = 0; i < items.Length; i++)
                {
                    var comp = items[i] as Component;
                    if (comp == null || !comp.gameObject.activeInHierarchy) continue;
                    var sync = fSync?.GetValue(comp) as Photon.Pun.MonoBehaviourPun;
                    if (sync != null && sync.photonView != null)
                    {
                        Vector3 vec = new Vector3(Mathf.Sin(now * 3.3f + i) * 7.5f, 5.5f, Mathf.Cos(now * 3.3f + i) * 7.5f);
                        sync.photonView.RPC("HitRCVehicleRPC", RpcTarget.Others, vec, true);
                        bumped++;
                    }
                }
                StatusMessage = bumped > 0 ? $"Bumped {bumped} RC hoverboard(s)" : "No RC hoverboards in scene";
            }
            catch { }
        }

        // #15 Ghost Lab Doors Remote Control
        public void TriggerGhostLabEntranceDoors()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastGhostLabDoorAt < 1.0f) return;
            lastGhostLabDoorAt = now;
            try
            {
                Type tGl = AccessTools.TypeByName("GhostLabReliableState");
                Type tEnum = AccessTools.TypeByName("GhostLab+EntranceDoorsState");
                if (tGl == null || tEnum == null) { StatusMessage = "Ghost Lab not loaded"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(tGl);
                var mUpd = AccessTools.Method(tGl, "UpdateEntranceDoorsState", new[] { tEnum });
                if (obj == null || mUpd == null) { StatusMessage = "Ghost Lab not in map"; return; }
                var vals = Enum.GetValues(tEnum);
                if (vals == null || vals.Length == 0) return;
                object next = vals.GetValue(ghostLabDoorCursor++ % vals.Length);
                mUpd.Invoke(obj, new[] { next });
                StatusMessage = $"Ghost Lab entrance -> {next}";
            }
            catch { }
        }

        public void TriggerGhostLabChamberDoors()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastGhostLabDoorAt < 1.0f) return;
            lastGhostLabDoorAt = now;
            try
            {
                Type tGl = AccessTools.TypeByName("GhostLabReliableState");
                if (tGl == null) { StatusMessage = "Ghost Lab not loaded"; return; }
                var obj = UnityEngine.Object.FindAnyObjectByType(tGl);
                var mUpd = AccessTools.Method(tGl, "UpdateSingleDoorState", new[] { typeof(int) });
                if (obj == null || mUpd == null) { StatusMessage = "Ghost Lab not in map"; return; }
                int idx = ghostLabDoorCursor++ % 6;
                mUpd.Invoke(obj, new object[] { idx });
                StatusMessage = $"Ghost Lab chamber door #{idx}";
            }
            catch { }
        }

        // #16 Monke Blocks Live Painter
        public void TriggerBlocksPaintBurst()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastBlocksPaintAt < 0.30f) return;
            lastBlocksPaintAt = now;
            try
            {
                Type tPiece = AccessTools.TypeByName("BuilderPiece");
                if (tPiece == null) { StatusMessage = "BuilderPiece unavailable"; return; }
                var fId = AccessTools.Field(tPiece, "pieceId");
                var mTable = AccessTools.Method(tPiece, "GetTable");
                Vector3 myPos = VRRig.LocalRig.transform.position;
                var pieces = UnityEngine.Object.FindObjectsByType(tPiece, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (pieces == null || pieces.Length == 0 || fId == null || mTable == null) return;
                for (int tries = 0; tries < Math.Min(12, pieces.Length); tries++)
                {
                    var comp = pieces[(blocksPaintCursor++) % pieces.Length] as Component;
                    if (comp == null || Vector3.Distance(myPos, comp.transform.position) > 8.0f) continue;
                    object tbl = mTable.Invoke(comp, null);
                    if (tbl == null) continue;
                    var mPaint = AccessTools.Method(tbl.GetType(), "RequestPaintPiece", new[] { typeof(int), typeof(int) });
                    if (mPaint == null) continue;
                    int pid = (int)fId.GetValue(comp);
                    int matIdx = LocalBlocksPaintMode == 2
                        ? UnityEngine.Random.Range(0, 8)
                        : (blocksPaintMatCursor++ % 8);
                    mPaint.Invoke(tbl, new object[] { pid, matIdx });
                    StatusMessage = $"Painted block #{pid} mat {matIdx}";
                    return;
                }
            }
            catch { }
        }

        public void TriggerLocalSnowBurst()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            EnsureTrainReflection();
            if (!PhotonNetwork.InRoom || VRRig.LocalRig == null || mRoomSendPlayerEffect == null || tPlayerEffectEnum == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalSnowBurstAt < 0.80f) return;
            lastLocalSnowBurstAt = now;
            try
            {
                NetPlayer localNp = VRRig.LocalRig.Creator;
                if (localNp == null) return;
                object fxEnum = Enum.ToObject(tPlayerEffectEnum, 0); // PlayerEffect.SNOWBALL_IMPACT
                mRoomSendPlayerEffect.Invoke(null, new object[] { fxEnum, localNp });
                StatusMessage = "Snow burst aura (SS)";
            }
            catch { }
        }

        private object GetCrittersManagerInstance()
        {
            try
            {
                if (fCrittersInstance != null) return fCrittersInstance.GetValue(null);
                if (pCrittersInstance != null) return pCrittersInstance.GetValue(null, null);
            }
            catch { }
            return null;
        }

        public bool HasCrittersAuthority()
        {
            EnsureTrainReflection();
            if (!PhotonNetwork.InRoom) return false;
            try
            {
                object inst = GetCrittersManagerInstance();
                if (inst == null || fCrittersLocalInZone == null || mCrittersLocalAuthority == null) return false;
                bool inZone = (bool)fCrittersLocalInZone.GetValue(inst);
                if (!inZone) return false;
                return (bool)mCrittersLocalAuthority.Invoke(inst, null);
            }
            catch { return false; }
        }

        public void TriggerLocalCrittersFx(int presetIdx = -1)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            EnsureTrainReflection();
            if (!HasCrittersAuthority())
            {
                StatusMessage = "Critters FX requires Critters zone authority";
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalCrittersFxAt < 1.10f) return;
            lastLocalCrittersFxAt = now;
            try
            {
                object inst = GetCrittersManagerInstance();
                if (inst == null || mCrittersTriggerEvent == null || tCritterEventEnum == null || VRRig.LocalRig == null || PhotonNetwork.LocalPlayer == null)
                    return;
                int evIdx;
                if (presetIdx >= 0) evIdx = Mathf.Clamp(presetIdx, 0, 3);
                else if (LocalCrittersFxMode == 5) evIdx = localCrittersCycleCursor++ % 4;
                else evIdx = Mathf.Clamp(LocalCrittersFxMode - 1, 0, 3);
                object evEnum = Enum.ToObject(tCritterEventEnum, evIdx);
                Vector3 pos = VRRig.LocalRig.transform.position + Vector3.up * 0.3f;
                mCrittersTriggerEvent.Invoke(inst, new object[] { evEnum, PhotonNetwork.LocalPlayer.ActorNumber, pos, Quaternion.identity });
                StatusMessage = $"Critters FX: {CrittersFxModeLabels[Mathf.Clamp(evIdx + 1, 1, 4)]}";
            }
            catch { }
        }

        private void CleanupSnowBurstGunPointer()
        {
            try
            {
                if (snowBurstGunPointerGo != null)
                    UnityEngine.Object.Destroy(snowBurstGunPointerGo);
            }
            catch { }
            snowBurstGunPointerGo = null;
            snowBurstGunLine = null;
            snowBurstGunReticle = null;
        }

        private void EnsureSnowBurstGunPointer()
        {
            if (snowBurstGunPointerGo != null && snowBurstGunLine != null && snowBurstGunReticle != null)
                return;
            CleanupSnowBurstGunPointer();
            try
            {
                snowBurstGunPointerGo = new GameObject("YBM_SnowBurstGunPointer");
                UnityEngine.Object.DontDestroyOnLoad(snowBurstGunPointerGo);

                snowBurstGunLine = snowBurstGunPointerGo.AddComponent<LineRenderer>();
                snowBurstGunLine.positionCount = 2;
                snowBurstGunLine.startWidth = 0.012f;
                snowBurstGunLine.endWidth = 0.008f;
                snowBurstGunLine.useWorldSpace = true;
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (sh != null)
                {
                    var mat = new Material(sh);
                    mat.color = new Color(0.55f, 0.92f, 1.0f, 0.85f);
                    snowBurstGunLine.material = mat;
                }
                snowBurstGunLine.startColor = new Color(0.65f, 0.95f, 1.0f, 0.9f);
                snowBurstGunLine.endColor = new Color(1.0f, 1.0f, 1.0f, 0.7f);

                snowBurstGunReticle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                snowBurstGunReticle.name = "YBM_SnowBurstReticle";
                snowBurstGunReticle.transform.SetParent(snowBurstGunPointerGo.transform, false);
                snowBurstGunReticle.transform.localScale = Vector3.one * 0.14f;
                var col = snowBurstGunReticle.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                var rend = snowBurstGunReticle.GetComponent<Renderer>();
                if (rend != null && sh != null)
                {
                    var rMat = new Material(sh);
                    rMat.color = new Color(0.75f, 0.96f, 1.0f, 0.85f);
                    rend.material = rMat;
                }
            }
            catch { }
        }

        private void TickLocalSnowBurstGun()
        {
            if (!LocalSnowBurstGun || !BananaConsole.IsLocalBetaUser || !PhotonNetwork.InRoom || VRRig.LocalRig == null)
            {
                if (activeSnowBurstGunActor != 0)
                {
                    activeSnowBurstGunActor = 0;
                    PushStateImmediate();
                }
                if (snowBurstGunPointerGo != null)
                    CleanupSnowBurstGunPointer();
                return;
            }

            EnsureTrainReflection();
            EnsureSnowBurstGunPointer();

            Transform originTr = VRRig.LocalRig.rightHandTransform;
            Vector3 origin;
            Vector3 dir;
            if (originTr != null)
            {
                origin = originTr.position;
                dir = originTr.forward;
            }
            else if (Camera.main != null)
            {
                origin = Camera.main.transform.position;
                dir = Camera.main.transform.forward;
            }
            else return;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            dir.Normalize();

            VRRig bestRig = null;
            float bestPerp = 1.5f;
            float bestDist = 45f;
            try
            {
                if (VRRigCache.ActiveRigs != null)
                {
                    foreach (var r in VRRigCache.ActiveRigs)
                    {
                        if (r == null || r == VRRig.LocalRig || r.isOfflineVRRig || r.creator == null) continue;
                        Vector3 to = r.transform.position - origin;
                        float along = Vector3.Dot(to, dir);
                        if (along < 0.5f || along > 45f) continue;
                        float perp = (to - dir * along).magnitude;
                        if (perp < bestPerp)
                        {
                            bestPerp = perp;
                            bestDist = along;
                            bestRig = r;
                        }
                    }
                }
            }
            catch { }

            Vector3 hitPos = bestRig != null ? bestRig.transform.position : (origin + dir * 20f);
            if (snowBurstGunLine != null)
            {
                snowBurstGunLine.SetPosition(0, origin);
                snowBurstGunLine.SetPosition(1, hitPos);
                Color lc = bestRig != null ? new Color(1.0f, 0.90f, 0.25f, 0.95f) : new Color(0.55f, 0.92f, 1.0f, 0.85f);
                snowBurstGunLine.startColor = lc;
                snowBurstGunLine.endColor = lc;
            }
            if (snowBurstGunReticle != null)
                snowBurstGunReticle.transform.position = hitPos;

            bool triggerHeld = false;
            try
            {
                var poller = ControllerInputPoller.instance;
                if (poller != null && poller.rightControllerIndexFloat >= 0.55f)
                    triggerHeld = true;
            }
            catch { }
            if (!triggerHeld && !SuppressPcMouseDrive)
            {
                try
                {
                    if (Mouse.current != null && Mouse.current.leftButton.isPressed)
                        triggerHeld = true;
                    else if (Input.GetMouseButton(0))
                        triggerHeld = true;
                }
                catch { }
            }

            int wantActor = (triggerHeld && bestRig != null && bestRig.creator != null) ? bestRig.creator.ActorNumber : 0;
            if (wantActor != activeSnowBurstGunActor)
            {
                activeSnowBurstGunActor = wantActor;
                PushStateImmediate();
            }

            float now = Time.realtimeSinceStartup;
            if (wantActor > 0 && bestRig != null && bestRig.Creator != null && mRoomSendPlayerEffect != null && tPlayerEffectEnum != null && now - lastLocalSnowBurstGunFireAt >= 0.85f)
            {
                lastLocalSnowBurstGunFireAt = now;
                try
                {
                    object fxEnum = Enum.ToObject(tPlayerEffectEnum, 0);
                    mRoomSendPlayerEffect.Invoke(null, new object[] { fxEnum, bestRig.Creator });
                }
                catch { }
            }
        }

        private void RestoreStealthBotRenderers()
        {
            if (stealthHiddenRenderers.Count == 0) return;
            foreach (var r in stealthHiddenRenderers)
            {
                try
                {
                    if (r != null) r.enabled = true;
                }
                catch { }
            }
            stealthHiddenRenderers.Clear();
        }

        private void UpdateStealthBotVisibility()
        {
            if (BotSnowballMode != 5 || !PhotonNetwork.InRoom)
            {
                if (stealthHiddenRenderers.Count > 0)
                    RestoreStealthBotRenderers();
                return;
            }
            try
            {
                int[] actors = GetOwnBotActorsSnapshot();
                if (actors == null || actors.Length == 0)
                {
                    RestoreStealthBotRenderers();
                    return;
                }
                var botSet = new HashSet<int>(actors);
                if (VRRigCache.ActiveRigs == null) return;
                foreach (var rig in VRRigCache.ActiveRigs)
                {
                    if (rig == null || rig == VRRig.LocalRig || rig.creator == null) continue;
                    if (!botSet.Contains(rig.creator.ActorNumber)) continue;
                    var rends = rig.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < rends.Length; i++)
                    {
                        var r = rends[i];
                        if (r != null && r.enabled)
                        {
                            r.enabled = false;
                            stealthHiddenRenderers.Add(r);
                        }
                    }
                }
            }
            catch { }
        }

        private void RefreshWorldFxTargets(bool force = false)
        {
            float now = Time.realtimeSinceStartup;
            if (!force && now < nextWorldFxScanAt) return;
            nextWorldFxScanAt = now + 1.5f;
            EnsureTrainReflection();

            try
            {
                var rpcList = PhotonNetwork.PhotonServerSettings?.RpcList;
                if (rpcList != null)
                {
                    if (cachedDropBoardRpcIdx == -2) cachedDropBoardRpcIdx = rpcList.IndexOf("DropBoard_RPC");
                    if (cachedRopeSetVelRpcIdx == -2) cachedRopeSetVelRpcIdx = rpcList.IndexOf("SetVelocity");
                    if (cachedPlaySplashRpcIdx == -2) cachedPlaySplashRpcIdx = rpcList.IndexOf("RPC_PlaySplashEffect");
                    if (cachedCosmeticTryonRpcIdx == -2) cachedCosmeticTryonRpcIdx = rpcList.IndexOf("RPC_UpdateCosmeticsWithTryonPacked");
                    if (cachedPlayGeodeRpcIdx == -2) cachedPlayGeodeRpcIdx = rpcList.IndexOf("RPC_PlayGeodeEffect");
                    if (cachedOnHandTapRpcIdx == -2) cachedOnHandTapRpcIdx = rpcList.IndexOf("OnHandTapRPC");
                    if (cachedUpdateQuestScoreRpcIdx == -2) cachedUpdateQuestScoreRpcIdx = rpcList.IndexOf("RPC_UpdateQuestScore");
                    if (cachedUpdateRankedInfoRpcIdx == -2) cachedUpdateRankedInfoRpcIdx = rpcList.IndexOf("RPC_UpdateRankedInfo");
                    if (cachedPlayHandTapRpcIdx == -2) cachedPlayHandTapRpcIdx = rpcList.IndexOf("RPC_PlayHandTap");
                    if (cachedPlaySelfInstrRpcIdx == -2) cachedPlaySelfInstrRpcIdx = rpcList.IndexOf("RPC_PlaySelfOnlyInstrument");
                    if (cachedNonCosmHandRpcIdx == -2) cachedNonCosmHandRpcIdx = rpcList.IndexOf("EnableNonCosmeticHandItemRPC");
                    if (cachedUpdateNativeSizeRpcIdx == -2) cachedUpdateNativeSizeRpcIdx = rpcList.IndexOf("RPC_UpdateNativeSize");
                    if (cachedSubCosmCycleRpcIdx == -2) cachedSubCosmCycleRpcIdx = rpcList.IndexOf("RPC_SetCollectionCycleIndex");
                    if (cachedSubCosmSignalRpcIdx == -2) cachedSubCosmSignalRpcIdx = rpcList.IndexOf("RPC_BroadcastSubCosmeticSignal");
                    if (cachedPlayDrumRpcIdx == -2) cachedPlayDrumRpcIdx = rpcList.IndexOf("RPC_PlayDrum");
                }
            }
            catch { }

            try
            {
                if (tRankedMgr != null && pRankedMaxRank != null)
                {
                    object rInst = fRankedInstance != null ? fRankedInstance.GetValue(null) : pRankedInstance?.GetValue(null, null);
                    if (rInst != null)
                    {
                        int mr = Convert.ToInt32(pRankedMaxRank.GetValue(rInst, null));
                        if (mr >= 1 && mr <= 64)
                            cachedRankedMaxTier = mr;
                    }
                }
            }
            catch { }

            try
            {
                if (!surfaceMatIndicesInit && GTPlayer.Instance != null && GTPlayer.Instance.materialData != null && GTPlayer.Instance.materialData.Count > 0)
                {
                    var mats = GTPlayer.Instance.materialData;
                    int count = mats.Count;
                    string[][] keywords =
                    {
                        new[] { "snow" },
                        new[] { "ice", "frost" },
                        new[] { "crystal", "gem", "glass", "diamond" },
                        new[] { "water", "puddle", "splash" },
                        new[] { "metal", "iron", "steel", "tin" },
                        new[] { "wood", "tree", "bark", "plank", "log" },
                        new[] { "leaf", "leaves", "grass", "bush", "vine" },
                        new[] { "glass", "window", "mirror" },
                        new[] { "trampoline", "bounce", "balloon", "rubber", "pillow" },
                        new[] { "stone", "rock", "concrete", "brick", "cliff" }
                    };
                    for (int k = 0; k < keywords.Length; k++)
                    {
                        int found = -1;
                        for (int i = 0; i < count; i++)
                        {
                            string mn = mats[i].matName ?? "";
                            string an = mats[i].audio != null ? mats[i].audio.name : "";
                            for (int w = 0; w < keywords[k].Length; w++)
                            {
                                if (mn.IndexOf(keywords[k][w], StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    an.IndexOf(keywords[k][w], StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    found = i;
                                    break;
                                }
                            }
                            if (found >= 0) break;
                        }
                        cachedSurfaceMatIndices[k] = found >= 0 ? found : Mathf.Clamp(k, 0, count - 1);
                    }
                    surfaceMatIndicesInit = true;
                }
            }
            catch { }

            try
            {
                if (tFreeHoverboardManager != null && pFhmInstance != null)
                {
                    var mgr = pFhmInstance.GetValue(null, null) as Component;
                    if (mgr != null)
                    {
                        var pv = mgr.GetComponent<PhotonView>();
                        cachedFreeHbViewId = pv != null ? pv.ViewID : 0;
                    }
                    else cachedFreeHbViewId = 0;
                }
            }
            catch { }

            try
            {
                if (tRopeSwingManager != null)
                {
                    var rsm = UnityEngine.Object.FindAnyObjectByType(tRopeSwingManager) as Component;
                    if (rsm != null)
                    {
                        var pv = rsm.GetComponent<PhotonView>();
                        cachedRopeSwingViewId = pv != null ? pv.ViewID : 0;
                    }
                    else cachedRopeSwingViewId = 0;
                }
                if (tGorillaRopeSwing != null && fRopeId != null && VRRig.LocalRig != null)
                {
                    var ropes = UnityEngine.Object.FindObjectsByType(tGorillaRopeSwing, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    Vector3 refPos = VRRig.LocalRig.transform.position;
                    float bestD = float.MaxValue;
                    int bestId = -1;
                    Vector3 bestPos = Vector3.zero;
                    for (int i = 0; i < ropes.Length; i++)
                    {
                        var rc = ropes[i] as Component;
                        if (rc == null) continue;
                        Transform bone = null;
                        try { bone = mRopeGetBone?.Invoke(rc, new object[] { 5 }) as Transform; } catch { }
                        Vector3 bp = bone != null ? bone.position : rc.transform.position;
                        float d = (bp - refPos).sqrMagnitude;
                        if (d < bestD)
                        {
                            bestD = d;
                            bestId = (int)fRopeId.GetValue(rc);
                            bestPos = bp;
                        }
                    }
                    cachedNearRopeId = bestId;
                    cachedNearRopePos = bestPos;
                }
            }
            catch { }

            try
            {
                if (tMovingSurface != null && mMsGetId != null && VRRig.LocalRig != null)
                {
                    var surfs = UnityEngine.Object.FindObjectsByType(tMovingSurface, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    Vector3 refPos = VRRig.LocalRig.transform.position;
                    float bestD = float.MaxValue;
                    int bestId = -1;
                    Vector3 bestPos = Vector3.zero;
                    for (int i = 0; i < surfs.Length; i++)
                    {
                        var sc = surfs[i] as Component;
                        if (sc == null || !sc.gameObject.activeInHierarchy) continue;
                        float d = (sc.transform.position - refPos).sqrMagnitude;
                        if (d < bestD)
                        {
                            bestD = d;
                            bestId = (int)mMsGetId.Invoke(sc, null);
                            bestPos = sc.transform.position;
                        }
                    }
                    cachedNearSurfaceId = bestId;
                    cachedNearSurfacePos = bestPos;
                    cachedNearSurfaceIsBlock = false;
                }
            }
            catch { }

            try
            {
                if (cachedThrowableIndex < 0 && VRRig.LocalRig != null && fRigBodyDock != null && fBdLeftThrowables != null && tSnowballThrowable != null)
                {
                    object bd = fRigBodyDock.GetValue(VRRig.LocalRig);
                    var leftArr = bd != null ? fBdLeftThrowables.GetValue(bd) as GameObject[] : null;
                    var rightArr = bd != null ? fBdRightThrowables?.GetValue(bd) as GameObject[] : null;
                    if (leftArr != null)
                    {
                        int bestDualSnowball = -1;
                        int bestDualAny = -1;
                        int bestLeftSnowball = -1;
                        int bestLeftAny = -1;
                        for (int i = 0; i < leftArr.Length; i++)
                        {
                            GameObject lgo = leftArr[i];
                            if (lgo == null) continue;
                            Component lst = lgo.GetComponent(tSnowballThrowable);
                            if (lst == null) continue;
                            if (tGrowingSnowball != null && tGrowingSnowball.IsInstanceOfType(lst)) continue;

                            bool isSnowName = !string.IsNullOrEmpty(lgo.name) && lgo.name.IndexOf("snowball", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool rightOk = rightArr == null || (i < rightArr.Length && rightArr[i] != null && rightArr[i].GetComponent(tSnowballThrowable) is Component rst && (tGrowingSnowball == null || !tGrowingSnowball.IsInstanceOfType(rst)));

                            if (bestLeftAny < 0) bestLeftAny = i;
                            if (isSnowName && bestLeftSnowball < 0) bestLeftSnowball = i;
                            if (rightOk)
                            {
                                if (bestDualAny < 0) bestDualAny = i;
                                if (isSnowName && bestDualSnowball < 0) { bestDualSnowball = i; break; }
                            }
                        }
                        int picked = bestDualSnowball >= 0 ? bestDualSnowball
                            : (bestDualAny >= 0 ? bestDualAny
                            : (bestLeftSnowball >= 0 ? bestLeftSnowball : bestLeftAny));
                        if (picked >= 0) cachedThrowableIndex = picked;
                    }
                }
            }
            catch { }
        }

        private void TickLocalVanillaFx()
        {
            RefreshWorldFxTargets(force: false);
            var rig = VRRig.LocalRig;
            if (rig == null) return;
            float now = Time.realtimeSinceStartup;
            bool beta = BananaConsole.IsLocalBetaUser;
            if (!beta)
            {
                LocalHoverboardMode = 0;
                LocalSnowballMode = 0;
                LocalRapidSnowball = false;
                LocalAutoSplash = false;
                LocalSparkleLoop = false;
                LocalHandTapFxMode = 0;
                LocalGeodeFx = false;
                LocalSnowBurstFx = false;
                LocalSplashAura = false;
                LocalGtfxShow = false;
                LocalQuestScoreMode = 0;
                LocalRankedBadgeMode = 0;
                LocalSnowBurstGun = false;
                LocalCrittersFxMode = 0;
                LocalCrittersFxLoop = false;
                activeSnowBurstGunActor = 0;
                CleanupSnowBurstGunPointer();
                if (Mode == 120) Mode = 0;
                if (LocalBraceletMode == 4) LocalBraceletMode = 0;
                if (BotBraceletMode == 4) BotBraceletMode = 0;
                BotHoverboardMode = 0;
                BotSnowballMode = 0;
                BotStealthAutoFire = false;
                BotAutoSplash = false;
                BotAutoSparkle = false;
                BotSparkleLoop = false;
                BotHighFiveFx = false;
                BotHandTapFxMode = 0;
                BotGeodeFx = false;
                BotSnowBurstFx = 0;
                BotSplashAura = false;
                BotGtfxShow = false;
                BotQuestScoreMode = 0;
                BotRankedBadgeMode = 0;
                localTossArmUntil = 0f;
            }

            // #1 Local Hoverboard (SS)
            try
            {
                if (LocalHoverboardMode > 0 && rig.hoverboardVisual != null)
                {
                    bool isLeft = LocalHoverboardMode == 2;
                    Vector3 lp;
                    Quaternion lr;
                    switch (LocalHoverboardMode)
                    {
                        case 1: lp = new Vector3(0.02f, -0.06f, 0.14f); lr = Quaternion.Euler(8f, 90f, 0f); break;
                        case 2: lp = new Vector3(-0.02f, -0.06f, 0.14f); lr = Quaternion.Euler(8f, -90f, 0f); break;
                        case 3:
                        case 5:
                            float tilt = Mathf.Sin(now * 2.6f) * 10f;
                            lp = new Vector3(-0.22f, -0.45f, -0.05f);
                            lr = Quaternion.Euler(tilt, 0f, -tilt * 0.8f);
                            break;
                        default:
                            lp = new Vector3(0f, 0.16f, 0f);
                            lr = Quaternion.Euler(0f, Mathf.Repeat(now * 320f, 360f), 0f);
                            break;
                    }
                    if (!lastLocalHoverboardHeld || now >= nextLocalHbColorAt)
                    {
                        nextLocalHbColorAt = now + 0.10f;
                        Color col = LocalHoverboardMode == 5 ? Color.HSVToRGB(Mathf.Repeat(now * 0.45f, 1f), 1f, 1f) : new Color(1f, 0.85f, 0.08f);
                        rig.hoverboardVisual.SetIsHeld(isLeft, lp, lr, col, BotHoverboardSkinActor);
                    }
                    lastLocalHoverboardHeld = true;
                }
                else if (lastLocalHoverboardHeld && rig.hoverboardVisual != null)
                {
                    lastLocalHoverboardHeld = false;
                    rig.hoverboardVisual.SetNotHeld();
                }
            }
            catch { }

            // #2 Local Friendship Bracelet (SS) - Mode 4 is Beta hyper alternating-hand particle spam
            try
            {
                if (LocalBraceletMode != lastLocalBraceletMode || LocalBraceletLeft != lastLocalBraceletLeft)
                {
                    lastLocalBraceletMode = LocalBraceletMode;
                    lastLocalBraceletLeft = LocalBraceletLeft;
                    localFxBraceletDirty = true;
                }
                if (LocalBraceletMode == 4 && beta)
                {
                    object rs = fRigReliableState?.GetValue(rig);
                    if (rs != null && fRsBraceletBeads != null)
                    {
                        bool dirty = false;
                        try { if (pReliableIsDirty != null) dirty = (bool)pReliableIsDirty.GetValue(rs, null); } catch { }
                        if (localFxBraceletDirty || !dirty || now >= nextLocalBraceletRefreshAt)
                        {
                            localFxBraceletDirty = false;
                            localBraceletSpamLeft = !localBraceletSpamLeft;
                            nextLocalBraceletRefreshAt = now + 0.030f;

                            var beads = fRsBraceletBeads.GetValue(rs) as List<Color>;
                            if (beads != null)
                            {
                                beads.Clear();
                                for (int i = 0; i < 10; i++)
                                    beads.Add(Color.HSVToRGB(Mathf.Repeat(i / 10f + now * 6.5f, 1f), 1f, 1f));
                                fRsBraceletLeft?.SetValue(rs, localBraceletSpamLeft);
                                fRsBraceletSelfIdx?.SetValue(rs, 0);
                                mReliableSetIsDirty?.Invoke(rs, null);
                            }
                        }

                        if (now >= nextLocalBraceletParticleAt)
                        {
                            nextLocalBraceletParticleAt = now + 0.016f;
                            var beads = fRsBraceletBeads.GetValue(rs) as List<Color>;
                            object ncL = fRigNonCosmLeft?.GetValue(rig);
                            object ncR = fRigNonCosmRight?.GetValue(rig);
                            if (ncL != null) mNonCosmEnableItem?.Invoke(ncL, new object[] { localBraceletSpamLeft });
                            if (ncR != null) mNonCosmEnableItem?.Invoke(ncR, new object[] { !localBraceletSpamLeft });
                            object brL = fRigLeftBracelet?.GetValue(rig);
                            object brR = fRigRightBracelet?.GetValue(rig);
                            if (brL != null)
                            {
                                if (beads != null) mBraceletUpdateBeads?.Invoke(brL, new object[] { beads, 0 });
                                mBraceletPlayAppear?.Invoke(brL, null);
                            }
                            if (brR != null)
                            {
                                if (beads != null) mBraceletUpdateBeads?.Invoke(brR, new object[] { beads, 0 });
                                mBraceletPlayAppear?.Invoke(brR, null);
                            }
                        }
                    }
                }
                else if (LocalBraceletMode > 0 && localFxBraceletDirty)
                {
                    localFxBraceletDirty = false;
                    object rs = fRigReliableState?.GetValue(rig);
                    if (rs != null && fRsBraceletBeads != null)
                    {
                        var beads = fRsBraceletBeads.GetValue(rs) as List<Color>;
                        if (beads != null)
                        {
                            beads.Clear();
                            if (LocalBraceletMode == 2)
                            {
                                beads.Add(new Color(1f, 0.88f, 0.05f));
                                beads.Add(new Color(1f, 0.96f, 0.35f));
                                beads.Add(new Color(0.42f, 0.24f, 0.06f));
                            }
                            else
                            {
                                int cnt = LocalBraceletMode == 3 ? 6 : 8;
                                for (int i = 0; i < cnt; i++)
                                    beads.Add(Color.HSVToRGB(Mathf.Repeat(i / (float)cnt + now * 0.1f, 1f), 1f, 1f));
                            }
                            fRsBraceletLeft?.SetValue(rs, LocalBraceletLeft);
                            fRsBraceletSelfIdx?.SetValue(rs, 0);
                            mReliableSetIsDirty?.Invoke(rs, null);

                            object ncL = fRigNonCosmLeft?.GetValue(rig);
                            object ncR = fRigNonCosmRight?.GetValue(rig);
                            if (ncL != null) mNonCosmEnableItem?.Invoke(ncL, new object[] { LocalBraceletLeft });
                            if (ncR != null) mNonCosmEnableItem?.Invoke(ncR, new object[] { !LocalBraceletLeft });
                            object br = LocalBraceletLeft ? fRigLeftBracelet?.GetValue(rig) : fRigRightBracelet?.GetValue(rig);
                            if (br != null)
                            {
                                mBraceletUpdateBeads?.Invoke(br, new object[] { beads, 0 });
                                mBraceletPlayAppear?.Invoke(br, null);
                            }
                        }
                    }
                }
                else if (LocalBraceletMode == 0 && localFxBraceletDirty)
                {
                    localFxBraceletDirty = false;
                    object rs = fRigReliableState?.GetValue(rig);
                    if (rs != null && fRsBraceletBeads != null)
                    {
                        var beads = fRsBraceletBeads.GetValue(rs) as List<Color>;
                        beads?.Clear();
                        mReliableSetIsDirty?.Invoke(rs, null);
                        object ncL = fRigNonCosmLeft?.GetValue(rig);
                        object ncR = fRigNonCosmRight?.GetValue(rig);
                        if (ncL != null) mNonCosmEnableItem?.Invoke(ncL, new object[] { false });
                        if (ncR != null) mNonCosmEnableItem?.Invoke(ncR, new object[] { false });
                    }
                }
            }
            catch { }

            // #3 Local Builder Resize Watch & Dual Arm Shelves (SS)
            try
            {
                if (LocalBuilderWatch != lastLocalBuilderWatch)
                {
                    lastLocalBuilderWatch = LocalBuilderWatch;
                    object rs = fRigReliableState?.GetValue(rig);
                    if (rs != null)
                    {
                        fRsBuilderWatch?.SetValue(rs, LocalBuilderWatch);
                        mReliableSetIsDirty?.Invoke(rs, null);
                    }
                    mRigEnableBuilderWatch?.Invoke(rig, new object[] { LocalBuilderWatch });
                }
            }
            catch { }

            // #4 Local Monke Face mic flag (SS)
            try
            {
                if (LocalMonkeFaceMode > 0)
                {
                    object rs = fRigReliableState?.GetValue(rig);
                    if (rs != null && fRsIsMicEnabled != null && !(bool)fRsIsMicEnabled.GetValue(rs))
                    {
                        fRsIsMicEnabled.SetValue(rs, true);
                        mReliableSetIsDirty?.Invoke(rs, null);
                    }
                }
            }
            catch { }

            // #7 Local Snowball Hold & Rapid Hand Fire (Beta only, SS)
            try
            {
                bool tossHold = beta && now < localTossArmUntil;
                bool wantHold = beta && (LocalSnowballMode > 0 || LocalRapidSnowball || tossHold);
                int desiredMode = beta ? LocalSnowballMode : 0;
                bool desiredRapid = beta && (LocalRapidSnowball || tossHold);
                if (desiredMode != lastLocalSnowballMode || desiredRapid != lastLocalRapidArmed)
                {
                    lastLocalSnowballMode = desiredMode;
                    lastLocalRapidArmed = desiredRapid;
                    int idx = Mathf.Max(0, cachedThrowableIndex);
                    if (!wantHold)
                    {
                        pRigLeftThrowIdx?.SetValue(rig, -1, null);
                        pRigRightThrowIdx?.SetValue(rig, -1, null);
                    }
                    else
                    {
                        Color32 c = ResolveLocalProjectileColor(now);
                        lastProjTintAt = now;
                        lastProjTintMode = ProjectileColorMode;
                        lastProjTintColor = CustomProjectileColor;
                        pRigRightThrowIdx?.SetValue(rig, idx, null);
                        mRigSetThrowColor?.Invoke(rig, new object[] { false, c });
                        if (LocalSnowballMode == 2 || LocalRapidSnowball)
                        {
                            pRigLeftThrowIdx?.SetValue(rig, idx, null);
                            mRigSetThrowColor?.Invoke(rig, new object[] { true, c });
                        }
                        else pRigLeftThrowIdx?.SetValue(rig, -1, null);
                    }
                }
                else if (wantHold)
                {
                    bool colorChanged = ProjectileColorMode != lastProjTintMode || CustomProjectileColor != lastProjTintColor;
                    bool animColor = ProjectileColorMode == 2 || ProjectileColorMode == 10 || ProjectileColorMode == 0;
                    if (colorChanged || (animColor && now - lastProjTintAt >= 0.22f))
                    {
                        Color32 c = ResolveLocalProjectileColor(now);
                        lastProjTintAt = now;
                        lastProjTintMode = ProjectileColorMode;
                        lastProjTintColor = CustomProjectileColor;
                        mRigSetThrowColor?.Invoke(rig, new object[] { false, c });
                        if (LocalSnowballMode == 2 || LocalRapidSnowball)
                            mRigSetThrowColor?.Invoke(rig, new object[] { true, c });
                    }
                }

                if (beta && LocalRapidSnowball && PhotonNetwork.InRoom)
                {
                    float cd = SnowballFireRate <= 0 ? 0.30f : (SnowballFireRate == 1 ? 0.14f : 0.095f);
                    var poller = ControllerInputPoller.instance;
                    bool vrRight = poller != null && poller.rightControllerIndexFloat > 0.55f;
                    bool vrLeft = poller != null && poller.leftControllerIndexFloat > 0.55f;
                    bool pcFire = false;
                    try
                    {
                        if (Keyboard.current != null && Keyboard.current.fKey.isPressed)
                            pcFire = true;
                        else if (Input.GetKey(KeyCode.F))
                            pcFire = true;
                    }
                    catch { }

                    if (vrRight && now - lastLocalRapidRightAt >= cd)
                    {
                        lastLocalRapidRightAt = now;
                        FireLocalSnowballFromHand(leftHand: false, useCameraAim: false);
                    }
                    if (vrLeft && now - lastLocalRapidLeftAt >= cd)
                    {
                        lastLocalRapidLeftAt = now;
                        FireLocalSnowballFromHand(leftHand: true, useCameraAim: false);
                    }
                    if (pcFire && !vrLeft && !vrRight)
                    {
                        if (localPcRapidLeftNext && now - lastLocalRapidLeftAt >= cd)
                        {
                            lastLocalRapidLeftAt = now;
                            localPcRapidLeftNext = false;
                            FireLocalSnowballFromHand(leftHand: true, useCameraAim: true);
                        }
                        else if (!localPcRapidLeftNext && now - lastLocalRapidRightAt >= cd)
                        {
                            lastLocalRapidRightAt = now;
                            localPcRapidLeftNext = true;
                            FireLocalSnowballFromHand(leftHand: false, useCameraAim: true);
                        }
                    }
                }
            }
            catch { }

            // #9 Local Auto-Splash on landing (Beta only)
            try
            {
                if (beta && LocalAutoSplash && GTPlayer.Instance != null)
                {
                    bool grounded = GTPlayer.Instance.IsGroundedHand || GTPlayer.Instance.IsGroundedButt;
                    if (!wasLocalGrounded && grounded)
                        TriggerLocalSplash();
                    wasLocalGrounded = grounded;
                }
            }
            catch { }

            // #7B Stealth Hand Blaster sampling (Beta only - VR triggers or PC F key) + local bot renderer hiding
            try
            {
                if (beta)
                {
                    int mask = 0;
                    var poller = ControllerInputPoller.instance;
                    bool vrR = poller != null && poller.rightControllerIndexFloat > 0.55f;
                    bool vrL = poller != null && poller.leftControllerIndexFloat > 0.55f;
                    bool pcF = false;
                    try
                    {
                        if (Keyboard.current != null && Keyboard.current.fKey.isPressed) pcF = true;
                        else if (Input.GetKey(KeyCode.F)) pcF = true;
                    }
                    catch { }

                    Transform rHand = rig.rightHandTransform;
                    Transform lHand = rig.leftHandTransform;
                    Transform cam = Camera.main != null ? Camera.main.transform : rig.transform;
                    if (rHand != null)
                    {
                        cachedLocalRHandFirePos = rHand.position;
                        cachedLocalRHandFireDir = rHand.forward.sqrMagnitude > 0.01f ? rHand.forward.normalized : cam.forward;
                    }
                    else
                    {
                        cachedLocalRHandFirePos = cam.position + cam.right * 0.25f - cam.up * 0.15f;
                        cachedLocalRHandFireDir = cam.forward;
                    }
                    if (lHand != null)
                    {
                        cachedLocalLHandFirePos = lHand.position;
                        cachedLocalLHandFireDir = lHand.forward.sqrMagnitude > 0.01f ? lHand.forward.normalized : cam.forward;
                    }
                    else
                    {
                        cachedLocalLHandFirePos = cam.position - cam.right * 0.25f - cam.up * 0.15f;
                        cachedLocalLHandFireDir = cam.forward;
                    }

                    if (vrR) mask |= 1;
                    if (vrL) mask |= 2;
                    if (pcF && !vrR && !vrL)
                    {
                        mask = 1;
                        cachedLocalRHandFireDir = cam.forward;
                    }
                    cachedLocalHandFireMask = mask;
                }
                else
                {
                    cachedLocalHandFireMask = 0;
                }
                UpdateStealthBotVisibility();
            }
            catch { }

            // #13..#16 Expanded Local GTFX loops (Beta only, SS)
            if (beta)
            try
            {
                if (LocalSparkleLoop && now - lastLocalSparkleAt >= 3.10f)
                    TriggerLocalSparkle();
                if (LocalGeodeFx && PhotonNetwork.InRoom && now - lastLocalGeodeAt >= 0.90f)
                    TriggerLocalGeode();
                if (LocalHandTapFxMode > 0 && PhotonNetwork.InRoom && now - lastLocalHandTapAt >= 0.48f)
                {
                    int preset = LocalHandTapFxMode == 11 ? (localHandTapCycleCursor++ % 10) : Mathf.Clamp(LocalHandTapFxMode - 1, 0, 9);
                    TriggerLocalHandTap(preset);
                }
                if (LocalSnowBurstFx && PhotonNetwork.InRoom && now - lastLocalSnowBurstAt >= 0.85f)
                    TriggerLocalSnowBurst();
                if (LocalSplashAura && PhotonNetwork.InRoom && now - lastLocalSplashAuraAt >= 0.85f)
                {
                    lastLocalSplashAuraAt = now;
                    TriggerLocalSplash();
                }
                if (beta && LocalQuestScoreMode > 0 && PhotonNetwork.InRoom)
                {
                    bool modeChanged = LocalQuestScoreMode != lastLocalQuestScoreMode;
                    float gap = LocalQuestScoreMode == 4 ? 1.6f : 8.0f;
                    if (modeChanged || now - lastLocalQuestScoreAt >= gap)
                    {
                        lastLocalQuestScoreMode = LocalQuestScoreMode;
                        int desired;
                        switch (LocalQuestScoreMode)
                        {
                            case 1: desired = 100; break;
                            case 2: desired = 999; break;
                            case 3: desired = 9999; break;
                            default: desired = Mathf.Max(100, localLastQuestScoreSent + 10); break;
                        }
                        int score = Mathf.Max(localLastQuestScoreSent, desired);
                        if (modeChanged || score > localLastQuestScoreSent || now - lastLocalQuestScoreAt >= 8.0f)
                        {
                            localLastQuestScoreSent = score;
                            lastLocalQuestScoreAt = now;
                            NetworkView nv = GetLocalRigNetworkView();
                            if (nv != null)
                                nv.SendRPC("RPC_UpdateQuestScore", RpcTarget.All, new object[] { score });
                        }
                    }
                }
                else
                {
                    lastLocalQuestScoreMode = 0;
                    if (!PhotonNetwork.InRoom)
                        localLastQuestScoreSent = 0;
                }
                if (beta && LocalRankedBadgeMode > 0 && PhotonNetwork.InRoom)
                {
                    bool inRanked = false;
                    try
                    {
                        if (mRigIsInRankedMode != null)
                            inRanked = (bool)mRigIsInRankedMode.Invoke(rig, null);
                    }
                    catch { inRanked = true; }
                    if (!inRanked)
                    {
                        bool modeChanged = LocalRankedBadgeMode != lastLocalRankedBadgeMode;
                        float gap = LocalRankedBadgeMode == 5 ? 2.2f : 10.0f;
                        if (modeChanged || now - lastLocalRankedBadgeAt >= gap)
                        {
                            lastLocalRankedBadgeMode = LocalRankedBadgeMode;
                            int mt = Mathf.Clamp(cachedRankedMaxTier, 1, 64);
                            int tier = 0;
                            float elo = 400f;
                            switch (LocalRankedBadgeMode)
                            {
                                case 1: tier = 1; elo = 400f; break;
                                case 2: tier = Mathf.Max(1, mt / 2); elo = 1500f; break;
                                case 3: tier = Mathf.Max(1, (mt * 3) / 4); elo = 2800f; break;
                                case 4: tier = mt; elo = 4000f; break;
                                case 5:
                                    tier = (localRankedCycleStep++) % (mt + 1);
                                    elo = 100f + (tier / (float)mt) * 3900f;
                                    break;
                            }
                            elo = Mathf.Clamp(elo, 100f, 4000f);
                            tier = Mathf.Clamp(tier, 0, mt);
                            lastLocalRankedBadgeAt = now;
                            NetworkView nv = GetLocalRigNetworkView();
                            if (nv != null)
                                nv.SendRPC("RPC_UpdateRankedInfo", RpcTarget.All, new object[] { elo, tier, tier });
                        }
                    }
                }
                else
                {
                    lastLocalRankedBadgeMode = 0;
                }
                if (beta && LocalCrittersFxLoop && LocalCrittersFxMode > 0 && now - lastLocalCrittersFxAt >= 1.25f && HasCrittersAuthority())
                {
                    TriggerLocalCrittersFx();
                }

                // #1 Bot Status Particle Aura (native VRRig body status particles: Rock=1, Lava=2, Ice=3, Snowflakes=14)
                if (beta && BotStatusParticleAura > 0 && now - lastStatusAuraAt >= 1.0f)
                {
                    lastStatusAuraAt = now;
                    int matIdx = BotStatusParticleAura switch
                    {
                        1 => 1,
                        2 => 2,
                        3 => 3,
                        4 => 14,
                        _ => (statusAuraStep++ % 4) switch { 0 => 1, 1 => 2, 2 => 3, _ => 14 }
                    };
                    var rigs = VRRigCache.ActiveRigs;
                    if (rigs != null)
                    {
                        int[] actors;
                        lock (telemetryLock) { actors = lastBotActors ?? Array.Empty<int>(); }
                        var botSet = new HashSet<int>();
                        for (int ai = 0; ai < actors.Length; ai++) if (actors[ai] > 0) botSet.Add(actors[ai]);
                        for (int ri = 0; ri < rigs.Count; ri++)
                        {
                            var r = rigs[ri];
                            if (r == null || r == VRRig.LocalRig || r.creator == null) continue;
                            if (!botSet.Contains(r.creator.ActorNumber)) continue;
                            try { r.UpdateMatParticles(matIdx); } catch { }
                        }
                    }
                }
                if (beta && BotQuestChimeLoop && PhotonNetwork.InRoom && now - lastQuestChimeAt >= 3.5f)
                    TriggerQuestPointsChime();
                if (beta && LocalCauldronLoop && now - lastCauldronAt >= 1.5f)
                    TriggerMagicCauldronSplash();
                if (beta && LocalSelfInstrRiffMode > 0 && PhotonNetwork.InRoom && now - lastLocalSelfInstrAt >= 0.45f)
                {
                    lastLocalSelfInstrAt = now;
                    int[] penta = { 0, 2, 4, 7, 9, 12, 9, 7, 4, 2 };
                    int[] arp = { 0, 4, 7, 11, 7, 4 };
                    int st = localSelfInstrStep++;
                    int note = LocalSelfInstrRiffMode switch { 1 => penta[st % penta.Length], 2 => arp[st % arp.Length], _ => Mathf.Abs((st * 7) % 12) };
                    NetworkView nv = GetLocalRigNetworkView();
                    if (nv != null) nv.SendRPC("RPC_PlaySelfOnlyInstrument", RpcTarget.All, new object[] { 0, note, 0.85f });
                }
                if (beta && LocalHandTapBeatboxMode > 0 && PhotonNetwork.InRoom && now - lastLocalBeatboxAt >= 0.36f)
                {
                    lastLocalBeatboxAt = now;
                    int st = localBeatboxStep++;
                    int presetIdx = LocalHandTapBeatboxMode switch { 1 => (st & 1) == 0 ? 5 : 6, 2 => (st % 3) == 0 ? 2 : 7, 3 => (st & 1) == 0 ? 4 : 9, _ => st % 10 };
                    int sIdx = (presetIdx < cachedSurfaceMatIndices.Length && cachedSurfaceMatIndices[presetIdx] >= 0) ? cachedSurfaceMatIndices[presetIdx] : presetIdx;
                    NetworkView nv = GetLocalRigNetworkView();
                    if (nv != null) nv.SendRPC("RPC_PlayHandTap", RpcTarget.All, new object[] { sIdx, (st & 1) == 1, 0.09f });
                }
                if (beta && LocalVStumpVfxLoop && now - lastVStumpAt >= 2.2f)
                {
                    vStumpReturning = !vStumpReturning;
                    TriggerVStumpTeleportVfx(vStumpReturning);
                }
                if (beta && LocalKioskVfxLoop && now - lastKioskAt >= 2.6f)
                    TriggerFreeKioskCelebration();
                if (beta && LocalMaterialCyclerFlash && now - lastMatCyclerAt >= 1.1f)
                    TriggerMaterialCyclerWave();
                if (beta && LocalNonCosmHandFlash && PhotonNetwork.InRoom && now - lastLocalNonCosmAt >= 0.65f)
                {
                    lastLocalNonCosmAt = now;
                    localNonCosmOn = !localNonCosmOn;
                    if (localNonCosmOn) localNonCosmLeft = !localNonCosmLeft;
                    NetworkView nv = GetLocalRigNetworkView();
                    if (nv != null) nv.SendRPC("EnableNonCosmeticHandItemRPC", RpcTarget.All, new object[] { localNonCosmOn, localNonCosmLeft });
                }
                if (beta && LocalSodaBubbleLoop && PhotonNetwork.IsMasterClient && PhotonNetwork.InRoom && now - lastSodaBubbleAt >= 0.95f)
                    TriggerSodaBubbleBurst();
                if (beta && LocalCrystalPulseLoop && PhotonNetwork.InRoom && now - lastCrystalPulseAt >= 0.90f)
                    TriggerTappableCrystalIdolPulse();
                if (beta && LocalFlagCycleLoop && PhotonNetwork.InRoom && now - lastFlagCycleAt >= 0.90f)
                    TriggerFlagColorCycle();
                if (beta && LocalRainbowImpactBurst && PhotonNetwork.InRoom && now - lastLocalImpactAt >= 0.65f)
                    TriggerLocalImpactBurst();

                // #1 VR Size Changer Controls [OWNER-ONLY] (Right Trigger = Grow, Right Grip = Shrink, Right A Button = Reset)
                if (BananaConsole.IsLocalOwnerAdmin && LocalSizeChangerControls && !SuppressJoystickDrive)
                {
                    var szPoller = ControllerInputPoller.instance;
                    bool growHeld = szPoller != null && szPoller.rightControllerIndexFloat >= 0.55f;
                    bool shrinkHeld = szPoller != null && szPoller.rightGrab;
                    bool resetDown = szPoller != null && szPoller.rightControllerPrimaryButton;
                    if (resetDown && !wasResetAButtonHeld)
                    {
                        SetLocalNativeSize(1.0f);
                        if (SizeChangerAlsoScaleBots) SetBotNativeSize(1.0f);
                    }
                    else if (growHeld && !shrinkHeld)
                    {
                        float maxAllowed = BananaConsole.IsLocalOwnerAdmin ? 10.0f : 1.0f;
                        float nextSz = Mathf.Clamp(LocalNativeSize * (1f + Time.deltaTime * 0.90f), 0.10f, maxAllowed);
                        SetLocalNativeSize(nextSz, updateStatus: false);
                        if (SizeChangerAlsoScaleBots)
                        {
                            BotNativeSize = nextSz;
                            BotNativeSizeEnabled = Mathf.Abs(nextSz - 1.0f) >= 0.015f;
                        }
                    }
                    else if (shrinkHeld && !growHeld)
                    {
                        float maxAllowed = BananaConsole.IsLocalOwnerAdmin ? 10.0f : 1.0f;
                        float nextSz = Mathf.Clamp(LocalNativeSize / (1f + Time.deltaTime * 0.90f), 0.10f, maxAllowed);
                        SetLocalNativeSize(nextSz, updateStatus: false);
                        if (SizeChangerAlsoScaleBots)
                        {
                            BotNativeSize = nextSz;
                            BotNativeSizeEnabled = Mathf.Abs(nextSz - 1.0f) >= 0.015f;
                        }
                    }
                    wasResetAButtonHeld = resetDown;
                }
                else
                {
                    wasResetAButtonHeld = false;
                }

                // #1 Late-joiner room count sync & rate-limited RPC_UpdateNativeSize flush (>= 1.50s gap)
                if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
                {
                    string rn = PhotonNetwork.CurrentRoom.Name ?? "";
                    int rc = PhotonNetwork.CurrentRoom.PlayerCount;
                    if (rn != lastNativeSizeRoomName || rc != lastNativeSizeRoomCount)
                    {
                        lastNativeSizeRoomName = rn;
                        lastNativeSizeRoomCount = rc;
                        if (Mathf.Abs(LocalNativeSize - 1.0f) >= 0.015f)
                        {
                            ApplyLocalNativeSizeVisual(LocalNativeSize);
                            localNativeSizeDirty = true;
                        }
                    }
                    FlushLocalNativeSizeRpc(now);
                }

                // #3, #6, #7, #8, #11, #12, #13, #14, #15, #16 Loops
                if (beta && LocalPlayerEffectWaveLoop && PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null && now - lastPlayerEffectAt >= 0.70f)
                {
                    var plist = PhotonNetwork.PlayerList;
                    if (plist != null && plist.Length > 0)
                        TriggerPlayerEffectOnActor(plist[playerEffectWaveCursor++ % plist.Length].ActorNumber);
                }
                if (beta && LocalRopeOrchestraLoop && PhotonNetwork.InRoom && now - lastLocalRopeWhipAt >= 0.55f)
                    TriggerNearbyRopeWhip();
                if (beta && LocalRopeSuperBoost && PhotonNetwork.InRoom)
                    TickRopeSuperBoost(now);
                if (beta && LocalGiantSnowballs && PhotonNetwork.InRoom && now - lastGiantSnowballAt >= 0.45f)
                    TriggerMaxGrowingSnowball();
                if (beta && LocalSubCosmeticCycleLoop && PhotonNetwork.InRoom && now - lastLocalSubCosmAt >= 0.85f)
                    TriggerLocalSubCosmeticCycle();
                if (beta && LocalMapEffectsLoop && PhotonNetwork.InRoom && now - lastMapEffectAt >= 1.50f)
                    TriggerDiscoveredMapEffect();
                if (beta && LocalBalloonPopLoop && PhotonNetwork.InRoom && now - lastBalloonPopAt >= 0.80f)
                    TriggerPopNearbyBalloons();
                if (beta && LocalRcBumperLoop && PhotonNetwork.InRoom && now - lastRcBumpAt >= 0.75f)
                    TriggerBumpRcVehicles();
                if (beta && LocalGhostLabDoorsLoop && PhotonNetwork.InRoom && now - lastGhostLabDoorAt >= 1.35f)
                {
                    if ((ghostLabDoorCursor & 1) == 0) TriggerGhostLabEntranceDoors();
                    else TriggerGhostLabChamberDoors();
                }
                if (beta && LocalBlocksPaintMode > 0 && PhotonNetwork.InRoom && now - lastBlocksPaintAt >= 0.35f)
                    TriggerBlocksPaintBurst();
                if (BananaConsole.IsLocalOwnerAdmin && LocalBlocksSizeMode > 0 && now - lastBlocksSizeApplyAt >= 1.0f)
                {
                    lastBlocksSizeApplyAt = now;
                    ApplyLocalBlocksSizeMask(LocalBlocksSizeMode);
                }
                if (beta) TickWorldStageFx(now);
                TickRigModifiers(now);
                TickProfileProps(now);
                TickVisualEsp(now);
                if (LocalGtfxShow && PhotonNetwork.InRoom && now - lastLocalGtfxShowAt >= 0.72f)
                {
                    lastLocalGtfxShowAt = now;
                    int step = localGtfxShowStep;
                    localGtfxShowStep = (localGtfxShowStep + 1) % 5;
                    switch (step)
                    {
                        case 0: TriggerLocalSparkle(); break;
                        case 1: TriggerLocalSplash(); break;
                        case 2: TriggerLocalGeode(); break;
                        case 3: TriggerLocalSnowBurst(); break;
                        default: TriggerLocalHandTap(2); break;
                    }
                }
            }
            catch { }

            try
            {
                TickLocalSnowBurstGun();
            }
            catch { }
        }
        public static readonly string[] VisualizerModeLabels = { "Off", "Classic Bounce", "Visualizer Ring" };
        public bool SuppressJoystickDrive = false;
        public bool SuppressPcMouseDrive = false;
        private float pcDriveYawOffset;
        private float pcMouseTurnX;
        private float pcMouseUpDown;
        private float pcWheelUpDown;
        private float pcWheelHoldUntil;
        public int SelectedBotSlot = -1; // -1 = ALL bots
        public readonly Dictionary<int, SlotOverridePayload> SlotOverrides = new Dictionary<int, SlotOverridePayload>();

        // Sequence triggers
        private int tpSeq;
        private int summonSeq;
        private int poseResetSeq;
        private int refreshSeq;
        private bool suppressLeftGrab;
        private bool suppressRightGrab;

        public void SetMenuGrabSuppression(bool left, bool right)
        {
            suppressLeftGrab = left;
            suppressRightGrab = right;
        }

        public BotBridgeClient(string baseDir, MenuConfig config)
        {
            this.baseDir = baseDir;
            this.config = config;
            activeInstance = this;
            EnsureTrainShrinkPatchesInstalled();
            LoadFromConfig(config);
        }

        public void LoadFromConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            AutoConnectOnLaunch = !cfg.DisableAutoConnectOnLaunch;
            BotCount = Mathf.Clamp(cfg.BotCount <= 0 ? 4 : cfg.BotCount, 1, 20);
            if (!string.IsNullOrWhiteSpace(cfg.BotNickname))
                Nickname = cfg.BotNickname.Trim();
            ColorMode = Mathf.Clamp(cfg.BotColorMode, 0, ColorModeLabels.Length - 1);
            CustomBotColor = cfg.GetCustomBotColor();
            CopyTargetName = cfg.CopyTargetName;
            Radius = Mathf.Clamp(cfg.BotRadius <= 0 ? 3 : cfg.BotRadius, 1, 15);
            OrbitSpeed = Mathf.Clamp(cfg.BotOrbitSpeed <= 0 ? 6 : cfg.BotOrbitSpeed, 1, 25);
            WalkSpeed = Mathf.Clamp(cfg.BotWalkSpeed <= 0 ? 6 : cfg.BotWalkSpeed, 1, 25);
            OrbitStyle = Mathf.Clamp(cfg.BotOrbitStyle, 0, OrbitStyleNames.Length - 1);
            OrbitYOffset = Mathf.Clamp(cfg.BotOrbitYOffset, -2f, 12f);
            FollowSpacing = Mathf.Clamp(cfg.BotFollowSpacing <= 0.05f ? 0.78f : cfg.BotFollowSpacing, 0.35f, 3.0f);
            MirrorDelayPreset = Mathf.Clamp(cfg.BotMirrorDelayPreset, 0, MirrorDelayPresetLabels.Length - 1);
            ThrowStrength = Mathf.Clamp(cfg.BotThrowStrength <= 0.1f ? 1.5f : cfg.BotThrowStrength, 0.5f, 3.0f);
            PunchStrength = Mathf.Clamp(cfg.BotPunchStrength <= 0.1f ? 1.8f : cfg.BotPunchStrength, 0.5f, 10.0f);
            GhostPersona = Mathf.Clamp(cfg.GhostPersona, 0, MenuConfig.GhostPersonaLabels.Length - 1);
            RainbowSpeed = Mathf.Clamp(cfg.BotRainbowSpeed <= 0.05f ? 1.0f : cfg.BotRainbowSpeed, 0.1f, 5.0f);
            ProjectileColorMode = Mathf.Clamp(cfg.ProjectileColorMode, 0, ProjectileColorModeLabels.Length - 1);
            CustomProjectileColor = new Color(Mathf.Clamp01(cfg.ProjectileColorR), Mathf.Clamp01(cfg.ProjectileColorG), Mathf.Clamp01(cfg.ProjectileColorB), 1f);
            EmoteVolume = Mathf.Clamp(cfg.EmoteVolume <= 0 ? 5 : cfg.EmoteVolume, 1, 10);
            EmoteAudio = cfg.EmoteAudio;
            LocalPlayerEmote = cfg.LocalPlayerEmote;
            EmoteMedleyLoop = cfg.EmoteMedleyLoop;
            RadarEnabled = cfg.RadarEnabled;
            RadarRangeIdx = Mathf.Clamp(cfg.RadarRangeIdx, 0, RadarRangeLabels.Length - 1);
            AiListenEnabled = cfg.AiListenEnabled;
            AiListenMode = Mathf.Clamp(cfg.AiListenMode, 0, AiListenModeLabels.Length - 1);
            AiPersona = Mathf.Clamp(cfg.AiPersona, 0, MenuConfig.AiPersonaLabels.Length - 1);
            AiAllowedList.Clear();
            if (cfg.AiAllowedSpeakers != null)
            {
                for (int i = 0; i < cfg.AiAllowedSpeakers.Count; i++)
                {
                    string s = (cfg.AiAllowedSpeakers[i] ?? "").Trim();
                    if (s.Length > 0 && !AiAllowedList.Exists(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)))
                        AiAllowedList.Add(s);
                }
            }
            AiVoiceCommands = cfg.AiVoiceCommands;
            TtsWaitForTarget = cfg.TtsWaitForTarget;
            VisualizerMode = Mathf.Clamp(cfg.VisualizerMode, 0, 2);
            VisualizerEnabled = VisualizerMode > 0;
            VisualizerStrength = Mathf.Clamp(cfg.VisualizerStrength <= 0 ? 3 : cfg.VisualizerStrength, 1, 5);
            VoiceFilterMode = Mathf.Clamp(cfg.VoiceFilterMode, 0, MenuConfig.VoiceFilterLabels.Length - 1);
            BridgeSlope = Mathf.Clamp(cfg.BridgeSlope, 0f, 0.75f);
            BipedalGait = Mathf.Clamp(cfg.BipedalGait, 0, MenuConfig.BipedalGaitLabels.Length - 1);
            BananaLegsWalkSim.LegHeadPosX = Mathf.Clamp(cfg.LegHeadPosX, -0.45f, 0.45f);
            BananaLegsWalkSim.LegHeadPosY = Mathf.Clamp(cfg.LegHeadPosY, -0.45f, 0.45f);
            BananaLegsWalkSim.LegHeadPosZ = Mathf.Clamp(cfg.LegHeadPosZ, -0.45f, 0.45f);
            BananaLegsWalkSim.NormalizeLegacyLegHeadRot(ref cfg.LegHeadRotX, ref cfg.LegHeadRotY, ref cfg.LegHeadRotZ);
            BananaLegsWalkSim.LegHeadRotX = Mathf.Clamp(cfg.LegHeadRotX, -180f, 180f);
            BananaLegsWalkSim.LegHeadRotY = Mathf.Clamp(cfg.LegHeadRotY, -180f, 180f);
            BananaLegsWalkSim.LegHeadRotZ = Mathf.Clamp(cfg.LegHeadRotZ, -180f, 180f);
            BananaLegsWalkSim.LegTorsoGap = cfg.LegTorsoGap <= 0.05f ? 0.34f : Mathf.Clamp(cfg.LegTorsoGap, 0.24f, 0.52f);
            BananaLegsWalkSim.LegKneeBend = Mathf.Clamp(cfg.LegKneeBend, 0.00f, 0.16f);
            BananaLegsWalkSim.MainRigSyncBufferMs = Mathf.Clamp(cfg.MainRigSyncBufferMs, 0f, 50f);
            // Always launch on the user's real main rig in Stump; never strand a launch pre-parked before spawn.
            NemesisPuppetRide = false;
            PuppetMechMode = cfg.PuppetMechMode;
            TagAuraRadius = Mathf.Clamp(cfg.TagAuraRadius <= 0f ? 4.5f : cfg.TagAuraRadius, 1.5f, 10f);
            TagNeverMe = cfg.TagNeverMe;
            CustomFormationOffsets = cfg.CustomFormationOffsets != null ? new List<Vector3>(cfg.CustomFormationOffsets) : new List<Vector3>();

            // Mod-Check Spoofs & Profile/Stats Spoofs
            CleanVanillaPropsGuard = cfg.CleanVanillaPropsGuard;
            SelectedModKeys.Clear();
            if (cfg.SelectedModKeys != null)
            {
                for (int i = 0; i < cfg.SelectedModKeys.Count; i++)
                {
                    string k = (cfg.SelectedModKeys[i] ?? "").Trim();
                    if (k.Length > 0) SelectedModKeys.Add(k);
                }
            }
            CustomTypedModKeys.Clear();
            if (cfg.CustomTypedModKeys != null)
            {
                for (int i = 0; i < cfg.CustomTypedModKeys.Count; i++)
                {
                    string k = (cfg.CustomTypedModKeys[i] ?? "").Trim();
                    if (k.Length > 0) CustomTypedModKeys.Add(k);
                }
            }
            AllModsShowcaseOn = cfg.AllModsShowcaseOn;
            BotSyncModTags = cfg.BotSyncModTags;
            BotPlatformIndex = Mathf.Clamp(cfg.BotPlatformIndex, 0, BotPlatformLabels.Length - 1);
            LobbyModInspectorOn = cfg.LobbyModInspectorOn;
            LocalPlatformIndex = Mathf.Clamp(cfg.LocalPlatformIndex, 0, PlatformTagLabels.Length - 1);
            LocalRankedBadgeOn = cfg.LocalRankedBadgeOn;
            LocalRankedTier = Mathf.Clamp(cfg.LocalRankedTier, 0, 17);
            LocalRankedElo = Mathf.Clamp(cfg.LocalRankedElo, 0, 4000);
            CustomFpsEnabled = cfg.CustomFpsEnabled;
            CustomFpsValue = cfg.CustomFpsValue <= 0 ? 90 : Mathf.Clamp(cfg.CustomFpsValue, 1, 240);
            CustomTargetFpsEnabled = cfg.CustomTargetFpsEnabled;
            CustomTargetFpsValue = cfg.CustomTargetFpsValue <= 0 ? 90 : Mathf.Clamp(cfg.CustomTargetFpsValue, 1, 240);
            CustomPingEnabled = cfg.CustomPingEnabled;
            CustomPingValue = Mathf.Clamp(cfg.CustomPingValue, 0, 999);
            SpazStatsEnabled = cfg.SpazStatsEnabled;
            BotCustomStatsSync = cfg.BotCustomStatsSync;

            // Wireframe ESP & Minecraft Nametags
            WireframeEspEnabled = cfg.WireframeEspEnabled;
            WireframeEspSelf = cfg.WireframeEspSelf;
            MinecraftNametagsEnabled = cfg.MinecraftNametagsEnabled;
            NametagShowMods = cfg.NametagShowMods;
            NametagShowFpsPing = cfg.NametagShowFpsPing;
            NametagShowColorCode = cfg.NametagShowColorCode;
            NametagShowSelf = cfg.NametagShowSelf;
            NametagThroughWalls = cfg.NametagThroughWalls;
            NametagStylePreset = Mathf.Clamp(cfg.NametagStylePreset, 0, NametagStyleLabels.Length - 1);
            NametagAccentMode = Mathf.Clamp(cfg.NametagAccentMode, 0, NametagAccentLabels.Length - 1);
            NametagScale = Mathf.Clamp(cfg.NametagScale <= 0.05f ? 1.0f : cfg.NametagScale, 0.5f, 2.0f);
            NametagHeightOffset = Mathf.Clamp(cfg.NametagHeightOffset <= 0.05f ? 0.56f : cfg.NametagHeightOffset, 0.30f, 1.40f);
            NametagBgOpacity = Mathf.Clamp01(cfg.NametagBgOpacity);
            NametagShowPlatform = cfg.NametagShowPlatform;
            NametagShowDistance = cfg.NametagShowDistance;
            NametagShowBadges = cfg.NametagShowBadges;
            NametagShowAccentBar = cfg.NametagShowAccentBar;
            NametagDynamicScale = cfg.NametagDynamicScale;

            // custom Visual Mods Suite
            VisualArrayListEnabled = cfg.VisualArrayListEnabled;
            QuickRoomJoinHudEnabled = cfg.QuickRoomJoinHud;
            QuickRoomJoinExistingOnly = cfg.QuickRoomJoinExistingOnly;
            LeggedEmotesAnchorAtSpawn = cfg.LeggedEmotesAnchorAtSpawn;
            VisualArrayListLowercase = cfg.VisualArrayListLowercase;
            VisualArrayListRightSide = cfg.VisualArrayListRightSide;
            VisualWatermarkEnabled = cfg.VisualWatermarkEnabled;
            VisualChamsEnabled = cfg.VisualChamsEnabled;
            VisualChamsColorMode = Mathf.Clamp(cfg.VisualChamsColorMode, 0, VisualChamsColorLabels.Length - 1);
            VisualCornerBoxEspEnabled = cfg.VisualCornerBoxEspEnabled;
            VisualHandTrailsEnabled = cfg.VisualHandTrailsEnabled;
            VisualHandTrailsAllPlayers = cfg.VisualHandTrailsAllPlayers;
            VisualHandTrailsColorMode = Mathf.Clamp(cfg.VisualHandTrailsColorMode, 0, VisualHandTrailColorLabels.Length - 1);
            VisualWorldTheme = Mathf.Clamp(cfg.VisualWorldTheme, 0, VisualWorldThemeLabels.Length - 1);
            VisualNoFog = cfg.VisualNoFog;
            VisualFullbright = cfg.VisualFullbright;
            VisualFootstepParticles = cfg.VisualFootstepParticles;
            VisualPcFovEnabled = cfg.VisualPcFovEnabled;
            VisualPcFov = Mathf.Clamp(cfg.VisualPcFov < 30f ? 80f : cfg.VisualPcFov, 60f, 120f);
            VisualThirdPersonCamEnabled = cfg.VisualThirdPersonCamEnabled;
            VisualThirdPersonDist = Mathf.Clamp(cfg.VisualThirdPersonDist < 0.5f ? 2.6f : cfg.VisualThirdPersonDist, 1.4f, 5.0f);
            VisualCrosshairMode = Mathf.Clamp(cfg.VisualCrosshairMode, 0, VisualCrosshairLabels.Length - 1);
            VisualTargetHudEnabled = cfg.VisualTargetHudEnabled;
            VisualMiniRadarEnabled = cfg.VisualMiniRadarEnabled;

            // Overhead Symbols, Rare Badges, Room HUD & Extra ESP
            OverheadModSymbolsEnabled = cfg.OverheadModSymbolsEnabled;
            OverheadModSymbolsShowSelf = cfg.OverheadModSymbolsShowSelf;
            OfficialGtBadgesEnabled = cfg.OfficialGtBadgesEnabled;
            OfficialGtBadgeJoinToast = cfg.OfficialGtBadgeJoinToast;
            FlaggedModJoinToast = cfg.FlaggedModJoinToast;
            RoomSummaryHudEnabled = cfg.RoomSummaryHudEnabled;
            BoxEspEnabled = cfg.BoxEspEnabled;
            TracersEspEnabled = cfg.TracersEspEnabled;
            SkeletonEspEnabled = cfg.SkeletonEspEnabled;
            GamesenseRingsEnabled = cfg.GamesenseRingsEnabled;
            sGamesenseRingsEnabledStatic = GamesenseRingsEnabled;
            GhostReactorEspEnabled = cfg.GhostReactorEspEnabled;

            // Bot Modes, Movement, Bees, Tag, Poses, Physics & Soundboard
            Mode = Mathf.Clamp(cfg.BotMode, 0, ModeLabels.Length - 1);
            TargetMode = Mathf.Clamp(cfg.TargetMode, 0, 2);
            FormationControlMode = Mathf.Clamp(cfg.FormationControlMode, 0, 1);
            FormationColorTheme = cfg.FormationColorTheme;
            OrbitAutoDance = cfg.OrbitAutoDance;
            EmoteSpeed = cfg.EmoteSpeed <= 0.05f ? 1.0f : Mathf.Clamp(cfg.EmoteSpeed, 0.25f, 3.0f);
            BeeStyle = Mathf.Clamp(cfg.BeeStyle, 0, BeeStyleLabels.Length - 1);
            BeeTeleportDelayIdx = Mathf.Clamp(cfg.BeeTeleportDelayIdx, 0, BeeTeleportDelayValues.Length - 1);
            BeeTeleportHeightIdx = Mathf.Clamp(cfg.BeeTeleportHeightIdx, 0, BeeTeleportHeightValues.Length - 1);
            BeeSyncAll = cfg.BeeSyncAll;
            BeeIncludeMe = cfg.BeeIncludeMe;
            GhostBlinkSpeedIdx = Mathf.Clamp(cfg.GhostBlinkSpeedIdx, 0, GhostBlinkSpeedValues.Length - 1);
            SkyShapeMode = Mathf.Clamp(cfg.SkyShapeMode, 0, SkyShapeLabels.Length - 1);
            TourStopIndex = Mathf.Clamp(cfg.TourStopIndex, 0, TourStopLabels.Length - 1);
            AiConvoMode = Mathf.Clamp(cfg.AiConvoMode, 0, AiConvoModeLabels.Length - 1);
            AiConvoTopic = Mathf.Clamp(cfg.AiConvoTopic, 0, AiConvoTopicLabels.Length - 1);
            AiHandShapeMode = Mathf.Clamp(cfg.AiHandShapeMode, 0, AiHandShapeLabels.Length - 1);
            FreezeBots = cfg.FreezeBots;
            CopyMovement = cfg.CopyMovement;
            CopyDelaySeconds = Mathf.Clamp(cfg.CopyDelaySeconds, 0f, 5f);
            CopyStepSeconds = cfg.CopyStepSeconds < 0f ? 0.25f : Mathf.Clamp(cfg.CopyStepSeconds, 0f, 2f);
            CopyStagger = cfg.CopyStagger;
            GrabBots = cfg.GrabBots;
            GrabHands = cfg.GrabHands;
            GrabHead = cfg.GrabHead;
            AllowOthersGrab = cfg.AllowOthersGrab;
            ThrowPhysics = cfg.ThrowPhysics;
            GravityEnabled = cfg.GravityEnabled;
            GravityScale = cfg.GravityScale <= 0.05f ? 1.0f : Mathf.Clamp(cfg.GravityScale, 0.1f, 3.0f);
            BarkFlySpeed = cfg.BarkFlySpeed <= 0.5f ? 12f : Mathf.Clamp(cfg.BarkFlySpeed, 1f, 40f);
            BodyPoseMode = Mathf.Max(0, cfg.BodyPoseMode);
            HeadPoseMode = Mathf.Max(0, cfg.HeadPoseMode);
            HeadPitch = Mathf.Clamp(cfg.HeadPitch, -180f, 180f);
            HeadYaw = Mathf.Clamp(cfg.HeadYaw, -180f, 180f);
            HeadRoll = Mathf.Clamp(cfg.HeadRoll, -180f, 180f);
            BodySpinSpeed = cfg.BodySpinSpeed <= 0 ? 8 : Mathf.Clamp(cfg.BodySpinSpeed, 1, 40);
            HeadSpinSpeed = cfg.HeadSpinSpeed <= 0 ? 12 : Mathf.Clamp(cfg.HeadSpinSpeed, 1, 40);
            RigPosePreset = Mathf.Max(0, cfg.RigPosePreset);
            HandGesture = Mathf.Max(0, cfg.HandGesture);
            OwlStareMode = Mathf.Clamp(cfg.OwlStareMode, 0, 5);
            RigFxMode = Mathf.Max(0, cfg.RigFxMode);
            FlipStyle = Mathf.Max(0, cfg.FlipStyle);
            RigRecStagger = cfg.RigRecStagger;
            TagAll = cfg.TagAll;
            TagAura = cfg.TagAura;
            TagTarget = cfg.TagTarget;
            FlickTag = cfg.FlickTag;
            AutoInfectBots = cfg.AutoInfectBots;
            BetaEmoteWaveDelay = cfg.BetaEmoteWaveDelay;
            BetaMirrorDancers = cfg.BetaMirrorDancers;
            BetaFreezeFrame = cfg.BetaFreezeFrame;
            DjAutoDance = cfg.DjAutoDance;
            PcAudioLoopback = cfg.PcAudioLoopback;
            SoundboardLoop = cfg.SoundboardLoop;
            SoundboardOverlap = cfg.SoundboardOverlap;
            SoundboardVolume = cfg.SoundboardVolume <= 0.01f ? 1.0f : Mathf.Clamp(cfg.SoundboardVolume, 0.05f, 2.5f);
            SoundboardSpeed = cfg.SoundboardSpeed <= 0.05f ? 1.0f : Mathf.Clamp(cfg.SoundboardSpeed, 0.4f, 2.5f);

            // Bot & Local Unmodded-Visible FX, Train Shrink, Native Size & Blocks Size
            BotTrainShrink = cfg.BotTrainShrink;
            LocalTrainShrink = cfg.LocalTrainShrink;
            BotTrainVanillaKeepSmall = cfg.BotTrainVanillaKeepSmall;
            LocalTrainVanillaKeepSmall = cfg.LocalTrainVanillaKeepSmall;
            BotHoverboardMode = Mathf.Clamp(cfg.BotHoverboardMode, 0, HoverboardModeLabels.Length - 1);
            BotBraceletMode = Mathf.Clamp(cfg.BotBraceletMode, 0, BraceletModeLabels.Length - 1);
            BotBraceletLeft = cfg.BotBraceletLeft;
            BotBuilderWatch = cfg.BotBuilderWatch;
            BotMonkeFaceMode = Mathf.Clamp(cfg.BotMonkeFaceMode, 0, MonkeFaceModeLabels.Length - 1);
            BotExpressiveIk = cfg.BotExpressiveIk;
            BotSnowballMode = Mathf.Clamp(cfg.BotSnowballMode, 0, SnowballModeLabels.Length - 1);
            BotStealthAutoFire = cfg.BotStealthAutoFire;
            BotSnowballAimTarget = cfg.BotSnowballAimTarget;
            BotAutoSplash = cfg.BotAutoSplash;
            BotAutoSparkle = cfg.BotAutoSparkle;
            BotSparkleLoop = cfg.BotSparkleLoop;
            BotHighFiveFx = cfg.BotHighFiveFx;
            BotHandTapFxMode = Mathf.Clamp(cfg.BotHandTapFxMode, 0, HandTapFxModeLabels.Length - 1);
            BotGeodeFx = cfg.BotGeodeFx;
            BotSnowBurstFx = Mathf.Clamp(cfg.BotSnowBurstFx, 0, BotSnowBurstLabels.Length - 1);
            BotSplashAura = cfg.BotSplashAura;
            BotGtfxShow = cfg.BotGtfxShow;
            BotFootstepTrailMode = Mathf.Clamp(cfg.BotFootstepTrailMode, 0, HandTapFxModeLabels.Length - 1);
            BotWaterWalkTrail = cfg.BotWaterWalkTrail;
            BotBeatSyncFx = cfg.BotBeatSyncFx;
            BotHoverboardRampDrop = cfg.BotHoverboardRampDrop;
            BotEmoteFreeze = cfg.BotEmoteFreeze;
            BotStatusParticleAura = Mathf.Clamp(cfg.BotStatusParticleAura, 0, StatusParticleAuraLabels.Length - 1);
            BotGoldWaveChoreo = cfg.BotGoldWaveChoreo;
            BotQuestChimeLoop = cfg.BotQuestChimeLoop;
            LocalCauldronLoop = cfg.LocalCauldronLoop;
            BotSelfInstrRiffMode = Mathf.Clamp(cfg.BotSelfInstrRiffMode, 0, SelfInstrRiffLabels.Length - 1);
            LocalSelfInstrRiffMode = Mathf.Clamp(cfg.LocalSelfInstrRiffMode, 0, SelfInstrRiffLabels.Length - 1);
            BotHandTapBeatboxMode = Mathf.Clamp(cfg.BotHandTapBeatboxMode, 0, HandTapBeatboxLabels.Length - 1);
            LocalHandTapBeatboxMode = Mathf.Clamp(cfg.LocalHandTapBeatboxMode, 0, HandTapBeatboxLabels.Length - 1);
            BotStiltTapSparkles = cfg.BotStiltTapSparkles;
            LocalStiltTapSparkles = cfg.LocalStiltTapSparkles;
            LocalVStumpVfxLoop = cfg.LocalVStumpVfxLoop;
            LocalKioskVfxLoop = cfg.LocalKioskVfxLoop;
            LocalMaterialCyclerFlash = cfg.LocalMaterialCyclerFlash;
            BotNonCosmHandFlash = cfg.BotNonCosmHandFlash;
            LocalNonCosmHandFlash = cfg.LocalNonCosmHandFlash;
            LocalSodaBubbleLoop = cfg.LocalSodaBubbleLoop;
            LocalCrystalPulseLoop = cfg.LocalCrystalPulseLoop;
            LocalFlagCycleLoop = cfg.LocalFlagCycleLoop;
            BotRainbowImpactBurst = cfg.BotRainbowImpactBurst;
            LocalRainbowImpactBurst = cfg.LocalRainbowImpactBurst;
            LocalNativeSize = cfg.LocalNativeSize <= 0.01f ? 1.0f : Mathf.Clamp(cfg.LocalNativeSize, 0.10f, 10.0f);
            LocalSizeChangerControls = cfg.LocalSizeChangerControls;
            SizeChangerAlsoScaleBots = cfg.SizeChangerAlsoScaleBots;
            BotNativeSize = cfg.BotNativeSize <= 0.01f ? 1.0f : Mathf.Clamp(cfg.BotNativeSize, 0.10f, 10.0f);
            BotNativeSizeEnabled = cfg.BotNativeSizeEnabled;
            BotScalePulseMode = Mathf.Clamp(cfg.BotScalePulseMode, 0, ScalePulseModeLabels.Length - 1);
            LocalPlayerEffectWaveLoop = cfg.LocalPlayerEffectWaveLoop;
            LocalRopeOrchestraLoop = cfg.LocalRopeOrchestraLoop;
            LocalRopeSuperBoost = cfg.LocalRopeSuperBoost;
            LocalGiantSnowballs = cfg.LocalGiantSnowballs;
            LocalSubCosmeticCycleLoop = cfg.LocalSubCosmeticCycleLoop;
            BotSubCosmeticCycle = cfg.BotSubCosmeticCycle;
            LocalBlocksSizeMode = Mathf.Clamp(cfg.LocalBlocksSizeMode, 0, BlocksSizeModeLabels.Length - 1);
            BotBlocksSizeMode = Mathf.Clamp(cfg.BotBlocksSizeMode, 0, BlocksSizeModeLabels.Length - 1);
            LocalMapEffectsLoop = cfg.LocalMapEffectsLoop;
            LocalBalloonPopLoop = cfg.LocalBalloonPopLoop;
            LocalRcBumperLoop = cfg.LocalRcBumperLoop;
            LocalGhostLabDoorsLoop = cfg.LocalGhostLabDoorsLoop;
            LocalBlocksPaintMode = Mathf.Clamp(cfg.LocalBlocksPaintMode, 0, BlocksPaintModeLabels.Length - 1);
            LocalHoverboardMode = Mathf.Clamp(cfg.LocalHoverboardMode, 0, HoverboardModeLabels.Length - 1);
            LocalBraceletMode = Mathf.Clamp(cfg.LocalBraceletMode, 0, BraceletModeLabels.Length - 1);
            LocalBraceletLeft = cfg.LocalBraceletLeft;
            LocalBuilderWatch = cfg.LocalBuilderWatch;
            LocalMonkeFaceMode = Mathf.Clamp(cfg.LocalMonkeFaceMode, 0, LocalMonkeFaceLabels.Length - 1);
            LocalSnowballMode = Mathf.Clamp(cfg.LocalSnowballMode, 0, LocalSnowballLabels.Length - 1);
            LocalRapidSnowball = cfg.LocalRapidSnowball;
            SnowballFireRate = Mathf.Clamp(cfg.SnowballFireRate, 0, SnowballFireRateLabels.Length - 1);
            SnowballSpeed = cfg.SnowballSpeed <= 1f ? 18f : Mathf.Clamp(cfg.SnowballSpeed, 12f, 28f);
            LocalAutoSplash = cfg.LocalAutoSplash;
            LocalSparkleLoop = cfg.LocalSparkleLoop;
            LocalHandTapFxMode = Mathf.Clamp(cfg.LocalHandTapFxMode, 0, HandTapFxModeLabels.Length - 1);
            LocalGeodeFx = cfg.LocalGeodeFx;
            LocalSnowBurstFx = cfg.LocalSnowBurstFx;
            LocalSplashAura = cfg.LocalSplashAura;
            LocalGtfxShow = cfg.LocalGtfxShow;
            BotQuestScoreMode = Mathf.Clamp(cfg.BotQuestScoreMode, 0, QuestScoreModeLabels.Length - 1);
            LocalQuestScoreMode = Mathf.Clamp(cfg.LocalQuestScoreMode, 0, QuestScoreModeLabels.Length - 1);
            BotRankedBadgeMode = Mathf.Clamp(cfg.BotRankedBadgeMode, 0, RankedBadgeModeLabels.Length - 1);
            LocalRankedBadgeMode = Mathf.Clamp(cfg.LocalRankedBadgeMode, 0, RankedBadgeModeLabels.Length - 1);
            LocalSnowBurstGun = cfg.LocalSnowBurstGun;
            LocalCrittersFxMode = Mathf.Clamp(cfg.LocalCrittersFxMode, 0, CrittersFxModeLabels.Length - 1);
            LocalCrittersFxLoop = cfg.LocalCrittersFxLoop;
            localFxBraceletDirty = true;

            // Rig Modifiers
            GiantHandSide = Mathf.Clamp(cfg.GiantHandSide, 0, GiantHandSideLabels.Length - 1);
            GiantHandScale = cfg.GiantHandScale <= 0.1f ? 1.0f : Mathf.Clamp(cfg.GiantHandScale, 0.5f, 2.5f);
            GiantHandHeight = cfg.GiantHandHeight <= 0.1f ? 2.4f : Mathf.Clamp(cfg.GiantHandHeight, 0.5f, 6.0f);
            ScannedSizePresetIndex = Mathf.Max(0, cfg.ScannedSizePresetIndex);
            LocalScannedSizeEnabled = cfg.LocalScannedSizeEnabled;
            BotScannedSizeEnabled = cfg.BotScannedSizeEnabled;
            SizeReactiveMovement = cfg.SizeReactiveMovement;
            BotScaleOrchestraMode = Mathf.Clamp(cfg.BotScaleOrchestraMode, 0, BotScaleOrchestraLabels.Length - 1);
            LocalGravityMode = Mathf.Clamp(cfg.LocalGravityMode, 0, LocalGravityModeLabels.Length - 1);
            LocalSlipMode = Mathf.Clamp(cfg.LocalSlipMode, 0, LocalSlipModeLabels.Length - 1);
            BubbleGumLoop = cfg.BubbleGumLoop;
            HandEffectsStickyLoop = cfg.HandEffectsStickyLoop;
            ParachuteBalloonLoop = cfg.ParachuteBalloonLoop;
            PropHuntMirrorLoop = cfg.PropHuntMirrorLoop;

            // World Stage FX
            PaperPlaneSquadLoop = cfg.PaperPlaneSquadLoop;
            ArtilleryBarrageLoop = cfg.ArtilleryBarrageLoop;
            PhotoBoothLoop = cfg.PhotoBoothLoop;
            LckCameraDirectorOn = cfg.LckCameraDirectorOn;
            ArcadeCabinetLoop = cfg.ArcadeCabinetLoop;
            GrFlashStrobeLoop = cfg.GrFlashStrobeLoop;
            GrLanternLoop = cfg.GrLanternLoop;
            GrShieldLoop = cfg.GrShieldLoop;
            SiGadgetShowLoop = cfg.SiGadgetShowLoop;
            SpinnerTurboLoop = cfg.SpinnerTurboLoop;
            MetroSpotlightLoop = cfg.MetroSpotlightLoop;
            BubbleCloudLoop = cfg.BubbleCloudLoop;
            PartyWizardLoop = cfg.PartyWizardLoop;
            WearableLightshowMode = Mathf.Clamp(cfg.WearableLightshowMode, 0, WearableLightshowLabels.Length - 1);
            JamBandMode = Mathf.Clamp(cfg.JamBandMode, 0, JamBandModeLabels.Length - 1);
            ToyCarFleetLoop = cfg.ToyCarFleetLoop;
            FishingFlockLoop = cfg.FishingFlockLoop;
            InsectSwarmLoop = cfg.InsectSwarmLoop;
            KitePinwheelLoop = cfg.KitePinwheelLoop;
            ShoppingCartLoop = cfg.ShoppingCartLoop;
            XRaySkeletonOn = cfg.XRaySkeletonOn;
            XRayMaterialIndex = Mathf.Clamp(cfg.XRayMaterialIndex, 0, 3);
            GhostPalLoop = cfg.GhostPalLoop;
            BatteryCrankLoop = cfg.BatteryCrankLoop;
            IdCardScannerLoop = cfg.IdCardScannerLoop;
            DashYoyoLoop = cfg.DashYoyoLoop;
            AtmKioskSparkleLoop = cfg.AtmKioskSparkleLoop;
            FlagCauldronLoop = cfg.FlagCauldronLoop;
            VotingCardLoop = cfg.VotingCardLoop;
            FingerFlagLoop = cfg.FingerFlagLoop;
            WorldClockLoop = cfg.WorldClockLoop;

            OnProfilePropsLoadedFromConfig();
            lastAppliedRigReady = false;
            lastAppliedBetaAuth = false;
            lastAppliedOwnerAuth = false;
            lastAppliedModsRoom = "";
        }

        public void WriteToConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            cfg.DisableAutoConnectOnLaunch = !AutoConnectOnLaunch;
            cfg.BotCount = Mathf.Clamp(BotCount, 1, 20);
            cfg.BotNickname = string.IsNullOrWhiteSpace(Nickname) ? "BananaBot" : Nickname.Trim();
            cfg.BotColorMode = Mathf.Clamp(ColorMode, 0, ColorModeLabels.Length - 1);
            cfg.BotColorR = CustomBotColor.r;
            cfg.BotColorG = CustomBotColor.g;
            cfg.BotColorB = CustomBotColor.b;
            cfg.CopyTargetName = CopyTargetName;
            cfg.BotRadius = Mathf.Clamp(Radius, 1, 15);
            cfg.BotOrbitSpeed = Mathf.Clamp(OrbitSpeed, 1, 25);
            cfg.BotWalkSpeed = Mathf.Clamp(WalkSpeed, 1, 25);
            cfg.BotOrbitStyle = Mathf.Clamp(OrbitStyle, 0, OrbitStyleNames.Length - 1);
            cfg.BotOrbitYOffset = Mathf.Clamp(OrbitYOffset, -2f, 12f);
            cfg.BotFollowSpacing = Mathf.Clamp(FollowSpacing, 0.35f, 3.0f);
            cfg.BotMirrorDelayPreset = Mathf.Clamp(MirrorDelayPreset, 0, MirrorDelayPresetLabels.Length - 1);
            cfg.BotThrowStrength = Mathf.Clamp(ThrowStrength, 0.5f, 3.0f);
            cfg.BotPunchStrength = Mathf.Clamp(PunchStrength, 0.5f, 10.0f);
            cfg.GhostPersona = Mathf.Clamp(GhostPersona, 0, MenuConfig.GhostPersonaLabels.Length - 1);
            cfg.BotRainbowSpeed = Mathf.Clamp(RainbowSpeed, 0.1f, 5.0f);
            cfg.ProjectileColorMode = Mathf.Clamp(ProjectileColorMode, 0, ProjectileColorModeLabels.Length - 1);
            cfg.ProjectileColorR = CustomProjectileColor.r;
            cfg.ProjectileColorG = CustomProjectileColor.g;
            cfg.ProjectileColorB = CustomProjectileColor.b;
            cfg.EmoteVolume = Mathf.Clamp(EmoteVolume, 1, 10);
            cfg.EmoteAudio = EmoteAudio;
            cfg.LocalPlayerEmote = LocalPlayerEmote;
            cfg.EmoteMedleyLoop = EmoteMedleyLoop;
            cfg.RadarEnabled = RadarEnabled;
            cfg.RadarRangeIdx = Mathf.Clamp(RadarRangeIdx, 0, RadarRangeLabels.Length - 1);
            cfg.VisualizerMode = Mathf.Clamp(VisualizerMode, 0, 2);
            cfg.VisualizerStrength = Mathf.Clamp(VisualizerStrength, 1, 5);
            cfg.AiListenEnabled = AiListenEnabled;
            cfg.AiListenMode = Mathf.Clamp(AiListenMode, 0, AiListenModeLabels.Length - 1);
            cfg.AiPersona = Mathf.Clamp(AiPersona, 0, MenuConfig.AiPersonaLabels.Length - 1);
            cfg.AiAllowedSpeakers = new List<string>(AiAllowedList);
            cfg.AiVoiceCommands = AiVoiceCommands;
            cfg.TtsWaitForTarget = TtsWaitForTarget;
            cfg.VoiceFilterMode = Mathf.Clamp(VoiceFilterMode, 0, MenuConfig.VoiceFilterLabels.Length - 1);
            cfg.BridgeSlope = Mathf.Clamp(BridgeSlope, 0f, 0.75f);
            cfg.BipedalGait = Mathf.Clamp(BipedalGait, 0, MenuConfig.BipedalGaitLabels.Length - 1);
            cfg.LegHeadPosX = Mathf.Clamp(BananaLegsWalkSim.LegHeadPosX, -0.45f, 0.45f);
            cfg.LegHeadPosY = Mathf.Clamp(BananaLegsWalkSim.LegHeadPosY, -0.45f, 0.45f);
            cfg.LegHeadPosZ = Mathf.Clamp(BananaLegsWalkSim.LegHeadPosZ, -0.45f, 0.45f);
            cfg.LegHeadRotX = Mathf.Clamp(BananaLegsWalkSim.LegHeadRotX, -180f, 180f);
            cfg.LegHeadRotY = Mathf.Clamp(BananaLegsWalkSim.LegHeadRotY, -180f, 180f);
            cfg.LegHeadRotZ = Mathf.Clamp(BananaLegsWalkSim.LegHeadRotZ, -180f, 180f);
            cfg.LegTorsoGap = Mathf.Clamp(BananaLegsWalkSim.LegTorsoGap, 0.24f, 0.52f);
            cfg.LegKneeBend = Mathf.Clamp(BananaLegsWalkSim.LegKneeBend, 0.00f, 0.16f);
            cfg.MainRigSyncBufferMs = Mathf.Clamp(BananaLegsWalkSim.MainRigSyncBufferMs, 0f, 50f);
            cfg.NemesisPuppetRide = false;
            cfg.PuppetMechMode = PuppetMechMode;
            cfg.TagAuraRadius = Mathf.Clamp(TagAuraRadius, 1.5f, 10f);
            cfg.TagNeverMe = TagNeverMe;
            cfg.CustomFormationOffsets = CustomFormationOffsets != null ? new List<Vector3>(CustomFormationOffsets) : new List<Vector3>();

            // Mod-Check Spoofs & Profile/Stats Spoofs
            cfg.CleanVanillaPropsGuard = CleanVanillaPropsGuard;
            cfg.SelectedModKeys = new List<string>(SelectedModKeys);
            cfg.CustomTypedModKeys = new List<string>(CustomTypedModKeys);
            cfg.AllModsShowcaseOn = AllModsShowcaseOn;
            cfg.BotSyncModTags = BotSyncModTags;
            cfg.BotPlatformIndex = Mathf.Clamp(BotPlatformIndex, 0, BotPlatformLabels.Length - 1);
            cfg.LobbyModInspectorOn = LobbyModInspectorOn;
            cfg.LocalPlatformIndex = Mathf.Clamp(LocalPlatformIndex, 0, PlatformTagLabels.Length - 1);
            cfg.LocalRankedBadgeOn = LocalRankedBadgeOn;
            cfg.LocalRankedTier = Mathf.Clamp(LocalRankedTier, 0, 17);
            cfg.LocalRankedElo = Mathf.Clamp(LocalRankedElo, 0, 4000);
            cfg.CustomFpsEnabled = CustomFpsEnabled;
            cfg.CustomFpsValue = CustomFpsValue <= 0 ? 90 : Mathf.Clamp(CustomFpsValue, 1, 240);
            cfg.CustomTargetFpsEnabled = CustomTargetFpsEnabled;
            cfg.CustomTargetFpsValue = CustomTargetFpsValue <= 0 ? 90 : Mathf.Clamp(CustomTargetFpsValue, 1, 240);
            cfg.CustomPingEnabled = CustomPingEnabled;
            cfg.CustomPingValue = Mathf.Clamp(CustomPingValue, 0, 999);
            cfg.SpazStatsEnabled = SpazStatsEnabled;
            cfg.BotCustomStatsSync = BotCustomStatsSync;

            // Wireframe ESP & Minecraft Nametags
            cfg.WireframeEspEnabled = WireframeEspEnabled;
            cfg.WireframeEspSelf = WireframeEspSelf;
            cfg.MinecraftNametagsEnabled = MinecraftNametagsEnabled;
            cfg.NametagShowMods = NametagShowMods;
            cfg.NametagShowFpsPing = NametagShowFpsPing;
            cfg.NametagShowColorCode = NametagShowColorCode;
            cfg.NametagShowSelf = NametagShowSelf;
            cfg.NametagThroughWalls = NametagThroughWalls;
            cfg.NametagStylePreset = Mathf.Clamp(NametagStylePreset, 0, NametagStyleLabels.Length - 1);
            cfg.NametagAccentMode = Mathf.Clamp(NametagAccentMode, 0, NametagAccentLabels.Length - 1);
            cfg.NametagScale = Mathf.Clamp(NametagScale, 0.5f, 2.0f);
            cfg.NametagHeightOffset = Mathf.Clamp(NametagHeightOffset, 0.30f, 1.40f);
            cfg.NametagBgOpacity = Mathf.Clamp01(NametagBgOpacity);
            cfg.NametagShowPlatform = NametagShowPlatform;
            cfg.NametagShowDistance = NametagShowDistance;
            cfg.NametagShowBadges = NametagShowBadges;
            cfg.NametagShowAccentBar = NametagShowAccentBar;
            cfg.NametagDynamicScale = NametagDynamicScale;

            // custom Visual Mods Suite
            cfg.VisualArrayListEnabled = VisualArrayListEnabled;
            cfg.QuickRoomJoinHud = QuickRoomJoinHudEnabled;
            cfg.QuickRoomJoinExistingOnly = QuickRoomJoinExistingOnly;
            cfg.LeggedEmotesAnchorAtSpawn = LeggedEmotesAnchorAtSpawn;
            cfg.VisualArrayListLowercase = VisualArrayListLowercase;
            cfg.VisualArrayListRightSide = VisualArrayListRightSide;
            cfg.VisualWatermarkEnabled = VisualWatermarkEnabled;
            cfg.VisualChamsEnabled = VisualChamsEnabled;
            cfg.VisualChamsColorMode = Mathf.Clamp(VisualChamsColorMode, 0, VisualChamsColorLabels.Length - 1);
            cfg.VisualCornerBoxEspEnabled = VisualCornerBoxEspEnabled;
            cfg.VisualHandTrailsEnabled = VisualHandTrailsEnabled;
            cfg.VisualHandTrailsAllPlayers = VisualHandTrailsAllPlayers;
            cfg.VisualHandTrailsColorMode = Mathf.Clamp(VisualHandTrailsColorMode, 0, VisualHandTrailColorLabels.Length - 1);
            cfg.VisualWorldTheme = Mathf.Clamp(VisualWorldTheme, 0, VisualWorldThemeLabels.Length - 1);
            cfg.VisualNoFog = VisualNoFog;
            cfg.VisualFullbright = VisualFullbright;
            cfg.VisualFootstepParticles = VisualFootstepParticles;
            cfg.VisualPcFovEnabled = VisualPcFovEnabled;
            cfg.VisualPcFov = Mathf.Clamp(VisualPcFov, 60f, 120f);
            cfg.VisualThirdPersonCamEnabled = VisualThirdPersonCamEnabled;
            cfg.VisualThirdPersonDist = Mathf.Clamp(VisualThirdPersonDist, 1.4f, 5.0f);
            cfg.VisualCrosshairMode = Mathf.Clamp(VisualCrosshairMode, 0, VisualCrosshairLabels.Length - 1);
            cfg.VisualTargetHudEnabled = VisualTargetHudEnabled;
            cfg.VisualMiniRadarEnabled = VisualMiniRadarEnabled;

            // Overhead Symbols, Rare Badges, Room HUD & Extra ESP
            cfg.OverheadModSymbolsEnabled = OverheadModSymbolsEnabled;
            cfg.OverheadModSymbolsShowSelf = OverheadModSymbolsShowSelf;
            cfg.OfficialGtBadgesEnabled = OfficialGtBadgesEnabled;
            cfg.OfficialGtBadgeJoinToast = OfficialGtBadgeJoinToast;
            cfg.FlaggedModJoinToast = FlaggedModJoinToast;
            cfg.RoomSummaryHudEnabled = RoomSummaryHudEnabled;
            cfg.BoxEspEnabled = BoxEspEnabled;
            cfg.TracersEspEnabled = TracersEspEnabled;
            cfg.SkeletonEspEnabled = SkeletonEspEnabled;
            cfg.GamesenseRingsEnabled = GamesenseRingsEnabled;
            cfg.GhostReactorEspEnabled = GhostReactorEspEnabled;

            // Bot Modes, Movement, Bees, Tag, Poses, Physics & Soundboard
            cfg.BotMode = Mathf.Clamp(Mode, 0, ModeLabels.Length - 1);
            cfg.TargetMode = Mathf.Clamp(TargetMode, 0, 2);
            cfg.FormationControlMode = Mathf.Clamp(FormationControlMode, 0, 1);
            cfg.FormationColorTheme = FormationColorTheme;
            cfg.OrbitAutoDance = OrbitAutoDance;
            cfg.EmoteSpeed = Mathf.Clamp(EmoteSpeed, 0.25f, 3.0f);
            cfg.BeeStyle = Mathf.Clamp(BeeStyle, 0, BeeStyleLabels.Length - 1);
            cfg.BeeTeleportDelayIdx = Mathf.Clamp(BeeTeleportDelayIdx, 0, BeeTeleportDelayValues.Length - 1);
            cfg.BeeTeleportHeightIdx = Mathf.Clamp(BeeTeleportHeightIdx, 0, BeeTeleportHeightValues.Length - 1);
            cfg.BeeSyncAll = BeeSyncAll;
            cfg.BeeIncludeMe = BeeIncludeMe;
            cfg.GhostBlinkSpeedIdx = Mathf.Clamp(GhostBlinkSpeedIdx, 0, GhostBlinkSpeedValues.Length - 1);
            cfg.SkyShapeMode = Mathf.Clamp(SkyShapeMode, 0, SkyShapeLabels.Length - 1);
            cfg.TourStopIndex = Mathf.Clamp(TourStopIndex, 0, TourStopLabels.Length - 1);
            cfg.AiConvoMode = Mathf.Clamp(AiConvoMode, 0, AiConvoModeLabels.Length - 1);
            cfg.AiConvoTopic = Mathf.Clamp(AiConvoTopic, 0, AiConvoTopicLabels.Length - 1);
            cfg.AiHandShapeMode = Mathf.Clamp(AiHandShapeMode, 0, AiHandShapeLabels.Length - 1);
            cfg.FreezeBots = FreezeBots;
            cfg.CopyMovement = CopyMovement;
            cfg.CopyDelaySeconds = Mathf.Clamp(CopyDelaySeconds, 0f, 5f);
            cfg.CopyStepSeconds = Mathf.Clamp(CopyStepSeconds, 0f, 2f);
            cfg.CopyStagger = CopyStagger;
            cfg.GrabBots = GrabBots;
            cfg.GrabHands = GrabHands;
            cfg.GrabHead = GrabHead;
            cfg.AllowOthersGrab = AllowOthersGrab;
            cfg.ThrowPhysics = ThrowPhysics;
            cfg.GravityEnabled = GravityEnabled;
            cfg.GravityScale = Mathf.Clamp(GravityScale, 0.1f, 3.0f);
            cfg.BarkFlySpeed = Mathf.Clamp(BarkFlySpeed, 1f, 40f);
            cfg.BodyPoseMode = Mathf.Max(0, BodyPoseMode);
            cfg.HeadPoseMode = Mathf.Max(0, HeadPoseMode);
            cfg.HeadPitch = Mathf.Clamp(HeadPitch, -180f, 180f);
            cfg.HeadYaw = Mathf.Clamp(HeadYaw, -180f, 180f);
            cfg.HeadRoll = Mathf.Clamp(HeadRoll, -180f, 180f);
            cfg.BodySpinSpeed = Mathf.Clamp(BodySpinSpeed, 1, 40);
            cfg.HeadSpinSpeed = Mathf.Clamp(HeadSpinSpeed, 1, 40);
            cfg.RigPosePreset = Mathf.Max(0, RigPosePreset);
            cfg.HandGesture = Mathf.Max(0, HandGesture);
            cfg.OwlStareMode = Mathf.Clamp(OwlStareMode, 0, 5);
            cfg.RigFxMode = Mathf.Max(0, RigFxMode);
            cfg.FlipStyle = Mathf.Max(0, FlipStyle);
            cfg.RigRecStagger = RigRecStagger;
            cfg.TagAll = TagAll;
            cfg.TagAura = TagAura;
            cfg.TagTarget = TagTarget;
            cfg.FlickTag = FlickTag;
            cfg.AutoInfectBots = AutoInfectBots;
            cfg.BetaEmoteWaveDelay = BetaEmoteWaveDelay;
            cfg.BetaMirrorDancers = BetaMirrorDancers;
            cfg.BetaFreezeFrame = BetaFreezeFrame;
            cfg.DjAutoDance = DjAutoDance;
            cfg.PcAudioLoopback = PcAudioLoopback;
            cfg.SoundboardLoop = SoundboardLoop;
            cfg.SoundboardOverlap = SoundboardOverlap;
            cfg.SoundboardVolume = Mathf.Clamp(SoundboardVolume, 0.05f, 2.5f);
            cfg.SoundboardSpeed = Mathf.Clamp(SoundboardSpeed, 0.4f, 2.5f);

            // Bot & Local Unmodded-Visible FX, Train Shrink, Native Size & Blocks Size
            cfg.BotTrainShrink = BotTrainShrink;
            cfg.LocalTrainShrink = LocalTrainShrink;
            cfg.BotTrainVanillaKeepSmall = BotTrainVanillaKeepSmall;
            cfg.LocalTrainVanillaKeepSmall = LocalTrainVanillaKeepSmall;
            cfg.BotHoverboardMode = Mathf.Clamp(BotHoverboardMode, 0, HoverboardModeLabels.Length - 1);
            cfg.BotBraceletMode = Mathf.Clamp(BotBraceletMode, 0, BraceletModeLabels.Length - 1);
            cfg.BotBraceletLeft = BotBraceletLeft;
            cfg.BotBuilderWatch = BotBuilderWatch;
            cfg.BotMonkeFaceMode = Mathf.Clamp(BotMonkeFaceMode, 0, MonkeFaceModeLabels.Length - 1);
            cfg.BotExpressiveIk = BotExpressiveIk;
            cfg.BotSnowballMode = Mathf.Clamp(BotSnowballMode, 0, SnowballModeLabels.Length - 1);
            cfg.BotStealthAutoFire = BotStealthAutoFire;
            cfg.BotSnowballAimTarget = BotSnowballAimTarget;
            cfg.BotAutoSplash = BotAutoSplash;
            cfg.BotAutoSparkle = BotAutoSparkle;
            cfg.BotSparkleLoop = BotSparkleLoop;
            cfg.BotHighFiveFx = BotHighFiveFx;
            cfg.BotHandTapFxMode = Mathf.Clamp(BotHandTapFxMode, 0, HandTapFxModeLabels.Length - 1);
            cfg.BotGeodeFx = BotGeodeFx;
            cfg.BotSnowBurstFx = Mathf.Clamp(BotSnowBurstFx, 0, BotSnowBurstLabels.Length - 1);
            cfg.BotSplashAura = BotSplashAura;
            cfg.BotGtfxShow = BotGtfxShow;
            cfg.BotFootstepTrailMode = Mathf.Clamp(BotFootstepTrailMode, 0, HandTapFxModeLabels.Length - 1);
            cfg.BotWaterWalkTrail = BotWaterWalkTrail;
            cfg.BotBeatSyncFx = BotBeatSyncFx;
            cfg.BotHoverboardRampDrop = BotHoverboardRampDrop;
            cfg.BotEmoteFreeze = BotEmoteFreeze;
            cfg.BotStatusParticleAura = Mathf.Clamp(BotStatusParticleAura, 0, StatusParticleAuraLabels.Length - 1);
            cfg.BotGoldWaveChoreo = BotGoldWaveChoreo;
            cfg.BotQuestChimeLoop = BotQuestChimeLoop;
            cfg.LocalCauldronLoop = LocalCauldronLoop;
            cfg.BotSelfInstrRiffMode = Mathf.Clamp(BotSelfInstrRiffMode, 0, SelfInstrRiffLabels.Length - 1);
            cfg.LocalSelfInstrRiffMode = Mathf.Clamp(LocalSelfInstrRiffMode, 0, SelfInstrRiffLabels.Length - 1);
            cfg.BotHandTapBeatboxMode = Mathf.Clamp(BotHandTapBeatboxMode, 0, HandTapBeatboxLabels.Length - 1);
            cfg.LocalHandTapBeatboxMode = Mathf.Clamp(LocalHandTapBeatboxMode, 0, HandTapBeatboxLabels.Length - 1);
            cfg.BotStiltTapSparkles = BotStiltTapSparkles;
            cfg.LocalStiltTapSparkles = LocalStiltTapSparkles;
            cfg.LocalVStumpVfxLoop = LocalVStumpVfxLoop;
            cfg.LocalKioskVfxLoop = LocalKioskVfxLoop;
            cfg.LocalMaterialCyclerFlash = LocalMaterialCyclerFlash;
            cfg.BotNonCosmHandFlash = BotNonCosmHandFlash;
            cfg.LocalNonCosmHandFlash = LocalNonCosmHandFlash;
            cfg.LocalSodaBubbleLoop = LocalSodaBubbleLoop;
            cfg.LocalCrystalPulseLoop = LocalCrystalPulseLoop;
            cfg.LocalFlagCycleLoop = LocalFlagCycleLoop;
            cfg.BotRainbowImpactBurst = BotRainbowImpactBurst;
            cfg.LocalRainbowImpactBurst = LocalRainbowImpactBurst;
            cfg.LocalNativeSize = Mathf.Clamp(LocalNativeSize, 0.10f, 10.0f);
            cfg.LocalSizeChangerControls = LocalSizeChangerControls;
            cfg.SizeChangerAlsoScaleBots = SizeChangerAlsoScaleBots;
            cfg.BotNativeSize = Mathf.Clamp(BotNativeSize, 0.10f, 10.0f);
            cfg.BotNativeSizeEnabled = BotNativeSizeEnabled;
            cfg.BotScalePulseMode = Mathf.Clamp(BotScalePulseMode, 0, ScalePulseModeLabels.Length - 1);
            cfg.LocalPlayerEffectWaveLoop = LocalPlayerEffectWaveLoop;
            cfg.LocalRopeOrchestraLoop = LocalRopeOrchestraLoop;
            cfg.LocalRopeSuperBoost = LocalRopeSuperBoost;
            cfg.LocalGiantSnowballs = LocalGiantSnowballs;
            cfg.LocalSubCosmeticCycleLoop = LocalSubCosmeticCycleLoop;
            cfg.BotSubCosmeticCycle = BotSubCosmeticCycle;
            cfg.LocalBlocksSizeMode = Mathf.Clamp(LocalBlocksSizeMode, 0, BlocksSizeModeLabels.Length - 1);
            cfg.BotBlocksSizeMode = Mathf.Clamp(BotBlocksSizeMode, 0, BlocksSizeModeLabels.Length - 1);
            cfg.LocalMapEffectsLoop = LocalMapEffectsLoop;
            cfg.LocalBalloonPopLoop = LocalBalloonPopLoop;
            cfg.LocalRcBumperLoop = LocalRcBumperLoop;
            cfg.LocalGhostLabDoorsLoop = LocalGhostLabDoorsLoop;
            cfg.LocalBlocksPaintMode = Mathf.Clamp(LocalBlocksPaintMode, 0, BlocksPaintModeLabels.Length - 1);
            cfg.LocalHoverboardMode = Mathf.Clamp(LocalHoverboardMode, 0, HoverboardModeLabels.Length - 1);
            cfg.LocalBraceletMode = Mathf.Clamp(LocalBraceletMode, 0, BraceletModeLabels.Length - 1);
            cfg.LocalBraceletLeft = LocalBraceletLeft;
            cfg.LocalBuilderWatch = LocalBuilderWatch;
            cfg.LocalMonkeFaceMode = Mathf.Clamp(LocalMonkeFaceMode, 0, LocalMonkeFaceLabels.Length - 1);
            cfg.LocalSnowballMode = Mathf.Clamp(LocalSnowballMode, 0, LocalSnowballLabels.Length - 1);
            cfg.LocalRapidSnowball = LocalRapidSnowball;
            cfg.SnowballFireRate = Mathf.Clamp(SnowballFireRate, 0, SnowballFireRateLabels.Length - 1);
            cfg.SnowballSpeed = Mathf.Clamp(SnowballSpeed, 12f, 28f);
            cfg.LocalAutoSplash = LocalAutoSplash;
            cfg.LocalSparkleLoop = LocalSparkleLoop;
            cfg.LocalHandTapFxMode = Mathf.Clamp(LocalHandTapFxMode, 0, HandTapFxModeLabels.Length - 1);
            cfg.LocalGeodeFx = LocalGeodeFx;
            cfg.LocalSnowBurstFx = LocalSnowBurstFx;
            cfg.LocalSplashAura = LocalSplashAura;
            cfg.LocalGtfxShow = LocalGtfxShow;
            cfg.BotQuestScoreMode = Mathf.Clamp(BotQuestScoreMode, 0, QuestScoreModeLabels.Length - 1);
            cfg.LocalQuestScoreMode = Mathf.Clamp(LocalQuestScoreMode, 0, QuestScoreModeLabels.Length - 1);
            cfg.BotRankedBadgeMode = Mathf.Clamp(BotRankedBadgeMode, 0, RankedBadgeModeLabels.Length - 1);
            cfg.LocalRankedBadgeMode = Mathf.Clamp(LocalRankedBadgeMode, 0, RankedBadgeModeLabels.Length - 1);
            cfg.LocalSnowBurstGun = LocalSnowBurstGun;
            cfg.LocalCrittersFxMode = Mathf.Clamp(LocalCrittersFxMode, 0, CrittersFxModeLabels.Length - 1);
            cfg.LocalCrittersFxLoop = LocalCrittersFxLoop;

            // Rig Modifiers
            cfg.GiantHandSide = Mathf.Clamp(GiantHandSide, 0, GiantHandSideLabels.Length - 1);
            cfg.GiantHandScale = Mathf.Clamp(GiantHandScale, 0.5f, 2.5f);
            cfg.GiantHandHeight = Mathf.Clamp(GiantHandHeight, 0.5f, 6.0f);
            cfg.ScannedSizePresetIndex = Mathf.Max(0, ScannedSizePresetIndex);
            cfg.LocalScannedSizeEnabled = LocalScannedSizeEnabled;
            cfg.BotScannedSizeEnabled = BotScannedSizeEnabled;
            cfg.SizeReactiveMovement = SizeReactiveMovement;
            cfg.BotScaleOrchestraMode = Mathf.Clamp(BotScaleOrchestraMode, 0, BotScaleOrchestraLabels.Length - 1);
            cfg.LocalGravityMode = Mathf.Clamp(LocalGravityMode, 0, LocalGravityModeLabels.Length - 1);
            cfg.LocalSlipMode = Mathf.Clamp(LocalSlipMode, 0, LocalSlipModeLabels.Length - 1);
            cfg.BubbleGumLoop = BubbleGumLoop;
            cfg.HandEffectsStickyLoop = HandEffectsStickyLoop;
            cfg.ParachuteBalloonLoop = ParachuteBalloonLoop;
            cfg.PropHuntMirrorLoop = PropHuntMirrorLoop;

            // World Stage FX
            cfg.PaperPlaneSquadLoop = PaperPlaneSquadLoop;
            cfg.ArtilleryBarrageLoop = ArtilleryBarrageLoop;
            cfg.PhotoBoothLoop = PhotoBoothLoop;
            cfg.LckCameraDirectorOn = LckCameraDirectorOn;
            cfg.ArcadeCabinetLoop = ArcadeCabinetLoop;
            cfg.GrFlashStrobeLoop = GrFlashStrobeLoop;
            cfg.GrLanternLoop = GrLanternLoop;
            cfg.GrShieldLoop = GrShieldLoop;
            cfg.SiGadgetShowLoop = SiGadgetShowLoop;
            cfg.SpinnerTurboLoop = SpinnerTurboLoop;
            cfg.MetroSpotlightLoop = MetroSpotlightLoop;
            cfg.BubbleCloudLoop = BubbleCloudLoop;
            cfg.PartyWizardLoop = PartyWizardLoop;
            cfg.WearableLightshowMode = Mathf.Clamp(WearableLightshowMode, 0, WearableLightshowLabels.Length - 1);
            cfg.JamBandMode = Mathf.Clamp(JamBandMode, 0, JamBandModeLabels.Length - 1);
            cfg.ToyCarFleetLoop = ToyCarFleetLoop;
            cfg.FishingFlockLoop = FishingFlockLoop;
            cfg.InsectSwarmLoop = InsectSwarmLoop;
            cfg.KitePinwheelLoop = KitePinwheelLoop;
            cfg.ShoppingCartLoop = ShoppingCartLoop;
            cfg.XRaySkeletonOn = XRaySkeletonOn;
            cfg.XRayMaterialIndex = Mathf.Clamp(XRayMaterialIndex, 0, 3);
            cfg.GhostPalLoop = GhostPalLoop;
            cfg.BatteryCrankLoop = BatteryCrankLoop;
            cfg.IdCardScannerLoop = IdCardScannerLoop;
            cfg.DashYoyoLoop = DashYoyoLoop;
            cfg.AtmKioskSparkleLoop = AtmKioskSparkleLoop;
            cfg.FlagCauldronLoop = FlagCauldronLoop;
            cfg.VotingCardLoop = VotingCardLoop;
            cfg.FingerFlagLoop = FingerFlagLoop;
            cfg.WorldClockLoop = WorldClockLoop;
        }

        public void StartHost()
        {
            if (listener != null) return;
            try
            {
                cts = new CancellationTokenSource();
                listener = new TcpListener(IPAddress.Loopback, Port);
                listener.Start();
                var token = cts.Token;
                var acceptThread = new Thread(() => AcceptLoop(token)) { IsBackground = true };
                acceptThread.Start();
                StatusMessage = $"Bridge listening :{Port}";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Port {Port} busy: {ex.Message}";
            }
        }

        private void AcceptLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested && listener != null)
            {
                try
                {
                    if (!listener.Pending())
                    {
                        Thread.Sleep(40);
                        continue;
                    }
                    var tcp = listener.AcceptTcpClient();
                    tcp.NoDelay = true;
                    lock (clients) clients.Add(tcp);
                    helloPending = true;
                    presencePushImmediate = true;
                    AddLocalLog("BotEngine.exe linked on port " + Port);
                    ThreadPool.QueueUserWorkItem(_ => ReadClientLoop(tcp, token));
                }
                catch
                {
                    if (token.IsCancellationRequested) break;
                    Thread.Sleep(100);
                }
            }
        }

        private void ReadClientLoop(TcpClient tcp, CancellationToken token)
        {
            try
            {
                var stream = tcp.GetStream();
                using (var reader = new StreamReader(stream, Encoding.UTF8, false, 32768, leaveOpen: true))
                {
                    while (!token.IsCancellationRequested && tcp.Connected)
                    {
                        string line = reader.ReadLine();
                        if (line == null) break;
                        line = line.Trim();
                        if (line.Length > 0) HandleEngineLine(line);
                    }
                }
            }
            catch { }
            finally
            {
                lock (clients) clients.Remove(tcp);
                lock (telemetryLock) localBotRenderPoses.Clear();
                InProcessPhotonBot.EnqueueStop();
                try { tcp.Close(); } catch { }
                AddLocalLog("BotEngine.exe unlinked.");
            }
        }

        private void HandleEngineLine(string line)
        {
            try
            {
                var msg = JsonUtility.FromJson<EngineInboundMsg>(line);
                if (msg == null || string.IsNullOrEmpty(msg.t)) return;

                if (msg.t == "log" && !string.IsNullOrEmpty(msg.msg))
                {
                    AddLocalLog(msg.msg);
                }
                else if (msg.t == "menu_catalog_req")
                {
                    pendingMenuCatalogPush = true;
                }
                else if (msg.t == "local_bot_spawn")
                {
                    InProcessPhotonBot.EnqueueStart(new LocalBotAuthConfig
                    {
                        slot = 0,
                        nick = msg.lbNick,
                        room = msg.lbRoom,
                        region = msg.lbRegion,
                        zone = msg.lbZone,
                        photonAppId = msg.lbAppId,
                        punVer = msg.lbPunVer,
                        authVer = msg.lbAuthVer,
                        playFabTitleId = msg.lbTitleId,
                        ticket = msg.lbTicket,
                        nonce = msg.lbNonce,
                        mothershipToken = msg.lbMsToken,
                        mothershipEnvId = msg.lbMsEnvId,
                        mothershipDeploymentId = msg.lbMsDepId,
                        colorRpcIndex = msg.lbColorRpc,
                        r = msg.lbR,
                        g = msg.lbG,
                        b = msg.lbB
                    });
                }
                else if (msg.t == "local_bot_stop")
                {
                    InProcessPhotonBot.EnqueueStop();
                }
                else if (msg.t == "local_emote")
                {
                    if (msg.on)
                    {
                        if (!LocalPlayerEmote || ShouldSuppressLocalPlayerEmote(ActiveEmote))
                        {
                            BananaLegsWalkSim.ClearLocalEmoteFrame();
                        }
                        else
                        {
                            bool hasLegPose = msg.lly > 0.05f || msg.rly > 0.05f;
                            BananaLegsWalkSim.SetLocalEmoteFrame(
                                new Vector3(msg.ox, msg.oy, msg.oz),
                                new Quaternion(msg.bx, msg.by, msg.bz, msg.bw),
                                new Quaternion(msg.hx, msg.hy, msg.hz, msg.hw),
                                new Vector3(msg.lx, msg.ly, msg.lz),
                                new Quaternion(msg.lrx, msg.lry, msg.lrz, msg.lrw),
                                new Vector3(msg.rpx, msg.rpy, msg.rpz),
                                new Quaternion(msg.rrx, msg.rry, msg.rrz, msg.rrw),
                                hasLegPose,
                                new Vector3(msg.llx, msg.lly, msg.llz),
                                new Vector3(msg.rlx, msg.rly, msg.rlz),
                                msg.llp, msg.rlp, msg.lhr, msg.lhy,
                                msg.hfb != 0);
                        }
                    }
                    else
                    {
                        BananaLegsWalkSim.ClearLocalEmoteFrame();
                    }
                }
                else if (msg.t == "menu_feat" && !string.IsNullOrEmpty(msg.fid))
                {
                    lock (menuRemoteLock)
                    {
                        if (pendingMenuRemoteActions.Count < 32)
                            pendingMenuRemoteActions.Enqueue((msg.fid, string.IsNullOrEmpty(msg.act) ? "primary" : msg.act, msg.didx));
                    }
                }
                else if (msg.t == "sfx" && msg.kind == "necksnap")
                {
                    // Grab/neck-snap sounds intentionally disabled per user preference.
                }
                else if (msg.t == "ai_event")
                {
                    string ek = msg.kind ?? "status";
                    string sp = msg.speaker ?? "";
                    string tx = msg.text ?? "";
                    if (!string.IsNullOrEmpty(msg.model)) AiActiveModel = msg.model;
                    if (msg.ms > 0) AiLastLatencyMs = msg.ms;
                    if (ek == "heard" && !string.IsNullOrWhiteSpace(sp))
                    {
                        AiLastSpeaker = sp;
                        AiLastHeard = tx;
                        AiLastSpeakerAt = Time.realtimeSinceStartup;
                    }
                    else if (ek == "reply")
                    {
                        AiLastReply = tx;
                    }
                    AiLoggingGui.RecordEngineAiEvent(ek, sp, tx, msg.model ?? "", msg.ms);
                }
                else if (msg.t == "ai_status")
                {
                    AiEngineOnline = msg.on;
                    AiIsThinking = msg.thinking;
                    AiIsSpeaking = msg.speaking;
                    if (!string.IsNullOrEmpty(msg.model)) AiActiveModel = msg.model;
                    if (!string.IsNullOrEmpty(msg.backend)) AiActiveBackend = msg.backend;
                    AiLastLatencyMs = msg.ms;
                    AiModelWarm = msg.warm;
                    AiIsPulling = msg.pulling;
                    AiPullStatus = msg.pullText ?? "";
                    AiAudioLevel = msg.lvl;
                    if (!string.IsNullOrEmpty(msg.lastSpeaker)) AiLastSpeaker = msg.lastSpeaker;
                    if (!string.IsNullOrEmpty(msg.lastHeard)) AiLastHeard = msg.lastHeard;
                    if (!string.IsNullOrEmpty(msg.lastReply)) AiLastReply = msg.lastReply;
                    if (msg.models != null)
                    {
                        lock (aiStatusLock) AiInstalledModels = msg.models;
                    }
                }
                else if (msg.t == "ai_cmd")
                {
                    if (msg.kind == "mode" && msg.mode >= 0 && msg.mode < ModeLabels.Length)
                    {
                        Mode = msg.mode;
                        CopyMovement = false;
                        FreezeBots = false;
                        PushStateImmediate();
                    }
                    else if (msg.kind == "freeze")
                    {
                        FreezeBots = msg.freeze;
                        PushStateImmediate();
                    }
                    else if (msg.kind == "tp")
                    {
                        TeleportBotsToMe();
                    }
                    else if (msg.kind == "emote")
                    {
                        if (msg.emote < 0) StopEmote();
                        else
                        {
                            ActiveEmote = msg.emote;
                            EmoteSeq++;
                            SyncSlotEmotes(msg.emote, EmoteSeq);
                            PushStateImmediate();
                        }
                    }
                }
                else if (msg.t == "status")
                {
                    EngineAccounts = msg.accounts;
                    EngineReadyAccounts = msg.ready;
                    EngineJoinedCount = msg.joined;
                    EngineTotalBots = msg.total;
                    EngineRoom = msg.room ?? "";
                    EngineProtoVer = msg.protoVer;
                    EngineMode = msg.engineMode;
                    if (msg.protoVer < ModeLabels.Length)
                    {
                        StatusMessage = "OLD BotEngine.exe — close & relaunch!";
                        if (!warnedOldEngineProto)
                        {
                            warnedOldEngineProto = true;
                            AddLocalLog($"WARNING: Connected BotEngine.exe is outdated (protoVer={msg.protoVer}, need >= {ModeLabels.Length}). Close & relaunch updated BotEngine.exe.");
                        }
                    }
                    else
                    {
                        warnedOldEngineProto = false;
                    }
                    if (!string.IsNullOrEmpty(msg.exePath))
                        pendingRememberEnginePath = msg.exePath;
                    lock (telemetryLock)
                        engineBotLines = msg.bots ?? Array.Empty<string>();
                }
                else if (msg.t == "emotes" && msg.eIdx != null && msg.eName != null && msg.eIdx.Length > 0 && msg.eIdx.Length == msg.eName.Length)
                {
                    var loaded = new List<EmoteEntry>(msg.eIdx.Length);
                    for (int i = 0; i < msg.eIdx.Length; i++)
                    {
                        loaded.Add(new EmoteEntry
                        {
                            Index = msg.eIdx[i],
                            Category = (msg.eCat != null && i < msg.eCat.Length && !string.IsNullOrEmpty(msg.eCat[i])) ? msg.eCat[i] : "EMOTES",
                            Name = string.IsNullOrEmpty(msg.eName[i]) ? $"Emote #{msg.eIdx[i]}" : msg.eName[i]
                        });
                    }
                    lock (emoteCatalogLock)
                    {
                        allEmotes = loaded;
                        emoteCategories = BuildEmoteCategoryList(loaded);
                        SelectedEmoteCategoryIdx = Mathf.Clamp(SelectedEmoteCategoryIdx, 0, Math.Max(0, emoteCategories.Count - 1));
                        if (ActiveEmote >= 0)
                        {
                            int found = loaded.FindIndex(e => e.Index == ActiveEmote);
                            if (found >= 0 && SelectedEmoteCategoryIdx == 0)
                                EmotePresetIdx = found;
                        }
                        else
                        {
                            EmotePresetIdx = Mathf.Clamp(EmotePresetIdx, 0, Math.Max(0, loaded.Count - 1));
                        }
                        EmoteCatalogVersion++;
                    }
                    AddLocalLog($"Synced {loaded.Count} emotes from BotEngine.");
                }
                else if (msg.t == "soundboard")
                {
                    var loaded = new List<SoundboardEntry>();
                    if (msg.sIdx != null && msg.sName != null && msg.sIdx.Length == msg.sName.Length)
                    {
                        for (int i = 0; i < msg.sIdx.Length; i++)
                        {
                            loaded.Add(new SoundboardEntry
                            {
                                Index = msg.sIdx[i],
                                Category = (msg.sCat != null && i < msg.sCat.Length && !string.IsNullOrEmpty(msg.sCat[i])) ? msg.sCat[i] : "Root",
                                Name = string.IsNullOrEmpty(msg.sName[i]) ? $"Sound #{msg.sIdx[i]}" : msg.sName[i]
                            });
                        }
                    }
                    lock (soundboardLock)
                    {
                        soundboardEntries = loaded;
                        SoundboardNowPlaying = msg.sPlaying ?? "";
                        SoundboardFolder = msg.sFolder ?? "";
                        SoundboardLoop = msg.sLoop;
                        SoundboardOverlap = msg.sOverlap;
                        if (msg.sVol > 0.01f) SoundboardVolume = Mathf.Clamp(msg.sVol, 0.05f, 2.5f);
                        if (msg.sSpd > 0.05f) SoundboardSpeed = Mathf.Clamp(msg.sSpd, 0.4f, 2.5f);
                        SoundboardCatalogVersion++;
                    }
                    if (loaded.Count > 0)
                        AddLocalLog($"Synced {loaded.Count} sounds from BotEngine.");
                }
                else if (msg.t == "botpos" && msg.slots != null)
                {
                    int n = msg.slots.Length;
                    bool hasPhys = false;
                    if (msg.phys != null)
                    {
                        for (int i = 0; i < msg.phys.Length; i++)
                        {
                            if (msg.phys[i] != 0) { hasPhys = true; break; }
                        }
                    }
                    lock (telemetryLock)
                    {
                        lastBotSlots = (int[])msg.slots.Clone();
                        lastBotActors = msg.actors != null && msg.actors.Length == n ? (int[])msg.actors.Clone() : Array.Empty<int>();
                        lastBotPx = msg.px != null && msg.px.Length == n ? (float[])msg.px.Clone() : new float[n];
                        lastBotPy = msg.py != null && msg.py.Length == n ? (float[])msg.py.Clone() : new float[n];
                        lastBotPz = msg.pz != null && msg.pz.Length == n ? (float[])msg.pz.Clone() : new float[n];
                        lastBotVx = msg.vx != null && msg.vx.Length == n ? (float[])msg.vx.Clone() : new float[n];
                        lastBotVy = msg.vy != null && msg.vy.Length == n ? (float[])msg.vy.Clone() : new float[n];
                        lastBotVz = msg.vz != null && msg.vz.Length == n ? (float[])msg.vz.Clone() : new float[n];
                        lastBotRx = msg.rx != null && msg.rx.Length == n ? (float[])msg.rx.Clone() : null;
                        lastBotRy = msg.ry != null && msg.ry.Length == n ? (float[])msg.ry.Clone() : null;
                        lastBotRz = msg.rz != null && msg.rz.Length == n ? (float[])msg.rz.Clone() : null;
                        lastBotRw = msg.rw != null && msg.rw.Length == n ? (float[])msg.rw.Clone() : null;
                        lastBotPhys = msg.phys != null && msg.phys.Length == n ? (int[])msg.phys.Clone() : new int[n];
                        lastBotPhysSeq = msg.physSeq != null && msg.physSeq.Length == n ? (int[])msg.physSeq.Clone() : null;
                        anyBotPhysics = hasPhys;

                        if (msg.actors != null && msg.actors.Length == n &&
                            msg.px != null && msg.px.Length == n &&
                            msg.py != null && msg.py.Length == n &&
                            msg.pz != null && msg.pz.Length == n &&
                            msg.rx != null && msg.rx.Length == n &&
                            msg.ry != null && msg.ry.Length == n &&
                            msg.rz != null && msg.rz.Length == n &&
                            msg.rw != null && msg.rw.Length == n &&
                            msg.hrx != null && msg.hrx.Length == n &&
                            msg.hry != null && msg.hry.Length == n &&
                            msg.hrz != null && msg.hrz.Length == n &&
                            msg.hrw != null && msg.hrw.Length == n &&
                            msg.blpx != null && msg.blpx.Length == n &&
                            msg.blpy != null && msg.blpy.Length == n &&
                            msg.blpz != null && msg.blpz.Length == n &&
                            msg.blrx != null && msg.blrx.Length == n &&
                            msg.blry != null && msg.blry.Length == n &&
                            msg.blrz != null && msg.blrz.Length == n &&
                            msg.blrw != null && msg.blrw.Length == n &&
                            msg.brpx != null && msg.brpx.Length == n &&
                            msg.brpy != null && msg.brpy.Length == n &&
                            msg.brpz != null && msg.brpz.Length == n &&
                            msg.brrx != null && msg.brrx.Length == n &&
                            msg.brry != null && msg.brry.Length == n &&
                            msg.brrz != null && msg.brrz.Length == n &&
                            msg.brrw != null && msg.brrw.Length == n)
                        {
                            long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                            localBotRenderPoses.Clear();
                            bool hasIkArr = msg.ik != null && msg.ik.Length == n &&
                                            msg.brx != null && msg.brx.Length == n &&
                                            msg.bry != null && msg.bry.Length == n &&
                                            msg.brz != null && msg.brz.Length == n &&
                                            msg.brw != null && msg.brw.Length == n &&
                                            msg.elx != null && msg.elx.Length == n &&
                                            msg.ely != null && msg.ely.Length == n &&
                                            msg.elz != null && msg.elz.Length == n &&
                                            msg.erx != null && msg.erx.Length == n &&
                                            msg.ery != null && msg.ery.Length == n &&
                                            msg.erz != null && msg.erz.Length == n;
                            for (int i = 0; i < n; i++)
                            {
                                int actorNr = msg.actors[i];
                                if (actorNr <= 0) continue;
                                bool useIk = hasIkArr && msg.ik[i] != 0;
                                Quaternion bRot = new Quaternion(msg.rx[i], msg.ry[i], msg.rz[i], msg.rw[i]);
                                Quaternion hRot = new Quaternion(msg.hrx[i], msg.hry[i], msg.hrz[i], msg.hrw[i]);
                                Quaternion lRot = new Quaternion(msg.blrx[i], msg.blry[i], msg.blrz[i], msg.blrw[i]);
                                Quaternion rRot = new Quaternion(msg.brrx[i], msg.brry[i], msg.brrz[i], msg.brrw[i]);
                                Quaternion ikRot = useIk ? new Quaternion(msg.brx[i], msg.bry[i], msg.brz[i], msg.brw[i]) : Quaternion.identity;
                                localBotRenderPoses[actorNr] = new LocalBotRenderPose
                                {
                                    ActorNr = actorNr,
                                    Slot = msg.slots[i],
                                    Pos = new Vector3(msg.px[i], msg.py[i], msg.pz[i]),
                                    BodyRot = (bRot.x * bRot.x + bRot.y * bRot.y + bRot.z * bRot.z + bRot.w * bRot.w > 1e-4f) ? bRot : Quaternion.identity,
                                    HeadRot = (hRot.x * hRot.x + hRot.y * hRot.y + hRot.z * hRot.z + hRot.w * hRot.w > 1e-4f) ? hRot : Quaternion.identity,
                                    LHandPos = new Vector3(msg.blpx[i], msg.blpy[i], msg.blpz[i]),
                                    LHandRot = (lRot.x * lRot.x + lRot.y * lRot.y + lRot.z * lRot.z + lRot.w * lRot.w > 1e-4f) ? lRot : Quaternion.identity,
                                    RHandPos = new Vector3(msg.brpx[i], msg.brpy[i], msg.brpz[i]),
                                    RHandRot = (rRot.x * rRot.x + rRot.y * rRot.y + rRot.z * rRot.z + rRot.w * rRot.w > 1e-4f) ? rRot : Quaternion.identity,
                                    HandPosition = (msg.hp != null && msg.hp.Length == n) ? msg.hp[i] : 0,
                                    UsingNewIK = useIk,
                                    TargetBodyRot = (useIk && (ikRot.x * ikRot.x + ikRot.y * ikRot.y + ikRot.z * ikRot.z + ikRot.w * ikRot.w > 1e-4f)) ? ikRot : Quaternion.identity,
                                    LeftElbowDir = useIk ? new Vector3(msg.elx[i], msg.ely[i], msg.elz[i]) : Vector3.zero,
                                    RightElbowDir = useIk ? new Vector3(msg.erx[i], msg.ery[i], msg.erz[i]) : Vector3.zero,
                                    ReceivedTicks = nowTicks
                                };
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (line != null && line.Contains("\"emotes\""))
                    AddLocalLog($"Emote sync parse error: {ex.Message}");
            }
        }

        public void AddLocalLog(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            lock (telemetryLock)
            {
                recentLogs.Add(line);
                if (recentLogs.Count > 24)
                    recentLogs.RemoveRange(0, recentLogs.Count - 24);
                LatestLogLine = line;
            }
        }

        public void ClearLogs()
        {
            lock (telemetryLock)
            {
                recentLogs.Clear();
                LatestLogLine = "Logs cleared.";
            }
        }

        public string[] GetRecentLogsSnapshot()
        {
            lock (telemetryLock) return recentLogs.ToArray();
        }

        public string[] GetBotStatusSnapshot()
        {
            lock (telemetryLock) return (string[])engineBotLines.Clone();
        }

        public void SummonBots()
        {
            StartHost();
            manualDisconnectRequested = false;
            Summoned = true;
            summonSeq++;
            if (!PhotonNetwork.InRoom)
            {
                StatusMessage = "Summoned (waiting for room...)";
            }
            else
            {
                StatusMessage = $"Summoning {BotCount} BananaBot -> {PhotonNetwork.CurrentRoom.Name}";
            }

            if (ConnectedClientCount == 0 && Time.realtimeSinceStartup - summonLaunchedAt > 2f)
            {
                OpenEngineGuiNow();
            }
        }

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        public void OpenEngineGuiNow()
        {
            StartHost();
            if (ConnectedClientCount > 0)
            {
                StatusMessage = "Already linked with BotEngine.exe";
                return;
            }

            try
            {
                var running = Process.GetProcessesByName("BotEngine");
                if (running != null && running.Length > 0)
                {
                    try
                    {
                        bool anyAlive = false;
                        for (int i = 0; i < running.Length; i++)
                        {
                            var proc = running[i];
                            if (proc == null) continue;
                            bool alive = false;
                            try { alive = !proc.HasExited; } catch { }
                            if (!alive) continue;
                            anyAlive = true;
                            IntPtr hWnd = IntPtr.Zero;
                            try { hWnd = proc.MainWindowHandle; } catch { }
                            if (hWnd != IntPtr.Zero)
                            {
                                try { ShowWindow(hWnd, 9 /* SW_RESTORE */); SetForegroundWindow(hWnd); } catch { }
                                try
                                {
                                    string fn = proc.MainModule?.FileName;
                                    if (!string.IsNullOrEmpty(fn))
                                        RememberEnginePath(fn);
                                }
                                catch { }
                                summonLaunchedAt = Time.realtimeSinceStartup;
                                StatusMessage = "Auto-linking open BotEngine.exe...";
                                AddLocalLog("Detected open BotEngine.exe — focusing & auto-linking...");
                                return;
                            }
                        }
                        if (anyAlive)
                        {
                            summonLaunchedAt = Time.realtimeSinceStartup;
                            StatusMessage = "Waiting for running BotEngine.exe to connect...";
                            return;
                        }
                    }
                    finally
                    {
                        for (int i = 0; i < running.Length; i++)
                        {
                            try { running[i]?.Dispose(); } catch { }
                        }
                    }
                }
            }
            catch { }

            LaunchExternalEngine();
        }

        public void CycleLobbyTarget()
        {
            try
            {
                var others = PhotonNetwork.PlayerListOthers;
                if (others == null || others.Length == 0)
                {
                    TargetMode = (TargetMode + 1) % 2;
                    TargetActor = 0;
                    TargetLabel = TargetMode == 0 ? "Me" : "Auto Other";
                    return;
                }

                if (TargetMode == 0)
                {
                    TargetMode = 1;
                    TargetActor = 0;
                    TargetLabel = "Auto Other";
                    return;
                }

                if (TargetMode == 1)
                {
                    TargetMode = 2;
                    TargetActor = others[0].ActorNumber;
                    TargetLabel = string.IsNullOrEmpty(others[0].NickName) ? $"#{others[0].ActorNumber}" : others[0].NickName;
                    return;
                }

                int curIdx = -1;
                for (int i = 0; i < others.Length; i++)
                {
                    if (others[i].ActorNumber == TargetActor) { curIdx = i; break; }
                }

                if (curIdx + 1 < others.Length)
                {
                    var np = others[curIdx + 1];
                    TargetMode = 2;
                    TargetActor = np.ActorNumber;
                    TargetLabel = string.IsNullOrEmpty(np.NickName) ? $"#{np.ActorNumber}" : np.NickName;
                }
                else
                {
                    TargetMode = 0;
                    TargetActor = 0;
                    TargetLabel = "Me";
                }
            }
            catch
            {
                TargetMode = (TargetMode + 1) % 2;
                TargetActor = 0;
                TargetLabel = TargetMode == 0 ? "Me" : "Auto Other";
            }
        }

        public string SanitizeNicknameForGorillaTag(string raw)
        {
            string src = string.IsNullOrEmpty(raw) ? "BananaBot" : raw;
            var sb = new StringBuilder(12);
            for (int i = 0; i < src.Length && sb.Length < 12; i++)
            {
                char c = src[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                    sb.Append(c);
            }
            string clean = sb.Length > 0 ? sb.ToString() : "BananaBot";
            try
            {
                if (GorillaComputer.instance != null && !GorillaComputer.instance.CheckAutoBanListForName(clean))
                {
                    AddLocalLog($"Nickname \"{clean}\" blocked by Gorilla Tag filter; using BananaBot.");
                    return "BananaBot";
                }
            }
            catch { }
            return clean;
        }

        public string[] GetLobbyTargetDropdownOptions(out int currentIdx)
        {
            var opts = new List<string> { "Me (Local Player)", "Auto Other" };
            currentIdx = TargetMode == 1 ? 1 : 0;
            try
            {
                var others = PhotonNetwork.PlayerListOthers;
                if (others != null)
                {
                    for (int i = 0; i < others.Length; i++)
                    {
                        var p = others[i];
                        string nm = string.IsNullOrEmpty(p.NickName) ? $"Player #{p.ActorNumber}" : p.NickName;
                        opts.Add($"#{p.ActorNumber}: {nm}");
                        if (TargetMode == 2 && p.ActorNumber == TargetActor)
                            currentIdx = opts.Count - 1;
                    }
                }
            }
            catch { }
            return opts.ToArray();
        }

        public void SetLobbyTargetByDropdownIndex(int idx)
        {
            if (idx <= 0)
            {
                TargetMode = 0;
                TargetActor = 0;
                TargetLabel = "Me";
                return;
            }
            if (idx == 1)
            {
                TargetMode = 1;
                TargetActor = 0;
                TargetLabel = "Auto Other";
                return;
            }
            try
            {
                var others = PhotonNetwork.PlayerListOthers;
                int pIdx = idx - 2;
                if (others != null && pIdx >= 0 && pIdx < others.Length)
                {
                    var np = others[pIdx];
                    TargetMode = 2;
                    TargetActor = np.ActorNumber;
                    TargetLabel = string.IsNullOrEmpty(np.NickName) ? $"#{np.ActorNumber}" : np.NickName;
                    return;
                }
            }
            catch { }
            TargetMode = 0;
            TargetActor = 0;
            TargetLabel = "Me";
        }

        public void SetSelectedBotByDropdownIndex(int idx)
        {
            int n = Math.Max(1, BotCount);
            SelectedBotSlot = idx <= 0 ? -1 : Mathf.Clamp(idx - 1, 0, n - 1);
        }

        public void ClearConflictingMovementForModeSwitch()
        {
            FreezeBots = false;
            CopyMovement = false;
            IsRidingConstruct = false;
            GrabMode = 0;
            RigRecMode = 0;
            BodyPoseMode = 0;
            RigPosePreset = 0;
            if (Mode != 124)
            {
                NemesisPuppetRide = false;
                if (BananaLegsWalkSim.PuppetWalkSimEnabled)
                    BananaLegsWalkSim.SetPuppetWalkSim(false);
            }
            if (Mode != 120 && !BananaLegsWalkSim.BotLegsModeRequested && InProcessPhotonBot.IsJoined)
                InProcessPhotonBot.EnqueueStop();
            SlotTargets.Clear();
            SlotRotations.Clear();

            var toRemove = new List<int>();
            foreach (var kv in SlotOverrides)
            {
                var ov = kv.Value;
                if (ov == null) { toRemove.Add(kv.Key); continue; }
                bool keepOther =
                    ov.colorMode >= 0 || ov.rigPosePreset >= 0 || ov.handGesture >= 0 ||
                    ov.emote >= 0 || !string.IsNullOrEmpty(ov.nickname) || !ov.useGlobalTarget ||
                    ov.aiPartnerSlot >= 0;
                if (keepOther)
                {
                    ov.action = -1;
                }
                else
                {
                    toRemove.Add(kv.Key);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
                SlotOverrides.Remove(toRemove[i]);
        }

        public void SetSelectedBotActionIdx(int idx)
        {
            if (SelectedBotSlot < 0)
            {
                ClearConflictingMovementForModeSwitch();
                Mode = Mathf.Clamp(idx, 0, ModeLabels.Length - 1);
                return;
            }
            int clamped = Mathf.Clamp(idx, 0, PerBotActionLabels.Length - 1);
            if (clamped == 0)
            {
                if (SlotOverrides.TryGetValue(SelectedBotSlot, out var existing) && existing != null &&
                    (existing.colorMode >= 0 || existing.rigPosePreset >= 0 || existing.handGesture >= 0 ||
                     existing.emote >= 0 || !string.IsNullOrEmpty(existing.nickname) || !existing.useGlobalTarget ||
                     existing.aiPartnerSlot >= 0))
                {
                    existing.action = -1;
                }
                else
                {
                    SlotOverrides.Remove(SelectedBotSlot);
                }
                return;
            }
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            ov.enabled = true;
            ov.action = clamped - 1;
        }

        public string[] GetSelectedBotPoseOptions(out int currentIdx)
        {
            if (SelectedBotSlot < 0)
            {
                currentIdx = Mathf.Clamp(RigPosePreset, 0, RigPoseLabels.Length - 1);
                return RigPoseLabels;
            }
            var list = new List<string>(RigPoseLabels.Length + 1) { "Inherit Global" };
            list.AddRange(RigPoseLabels);
            currentIdx = 0;
            if (SlotOverrides.TryGetValue(SelectedBotSlot, out var ov) && ov != null && ov.enabled && ov.rigPosePreset >= 0)
                currentIdx = Mathf.Clamp(ov.rigPosePreset + 1, 1, RigPoseLabels.Length);
            return list.ToArray();
        }

        public void SetSelectedBotPoseByDropdownIndex(int idx)
        {
            if (SelectedBotSlot < 0)
            {
                RigPosePreset = Mathf.Clamp(idx, 0, RigPoseLabels.Length - 1);
                return;
            }
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            EnsureOverrideEnabled(ov);
            ov.rigPosePreset = idx <= 0 ? -1 : Mathf.Clamp(idx - 1, 0, RigPoseLabels.Length - 1);
        }

        private void EnsureOverrideEnabled(SlotOverridePayload ov)
        {
            if (!ov.enabled)
            {
                ov.enabled = true;
                ov.action = -1; // inherit global mode
            }
        }

        public void SetSelectedBotColorPreset(int presetIdx)
        {
            if (SelectedBotSlot < 0)
            {
                ColorMode = 0;
                if (presetIdx >= 0 && presetIdx < MenuConfig.BotColorPresetValues.Length)
                    CustomBotColor = MenuConfig.BotColorPresetValues[presetIdx];
                RefreshAppearanceNow();
                return;
            }
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            EnsureOverrideEnabled(ov);
            if (presetIdx < 0)
            {
                ov.colorMode = -1;
            }
            else if (presetIdx < MenuConfig.BotColorPresetValues.Length)
            {
                Color c = MenuConfig.BotColorPresetValues[presetIdx];
                ov.colorMode = 1;
                ov.colorR = c.r;
                ov.colorG = c.g;
                ov.colorB = c.b;
            }
            RefreshAppearanceNow();
        }

        public void SetSelectedBotEmote(int emoteIdx)
        {
            if (SelectedBotSlot < 0)
            {
                EmotePresetIdx = emoteIdx;
                ActiveEmote = emoteIdx;
                EmoteSeq++;
                PushStateImmediate();
                return;
            }
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            EnsureOverrideEnabled(ov);
            ov.emote = emoteIdx;
            ov.emoteSeq++;
            PushStateImmediate();
        }

        public void SetSelectedBotTarget(int actorNr, string name, bool useGlobal)
        {
            if (SelectedBotSlot < 0) return;
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            EnsureOverrideEnabled(ov);
            ov.useGlobalTarget = useGlobal;
            ov.targetActor = actorNr;
            ov.targetName = name ?? "";
            ov.targetAuto = false;
            PushStateImmediate();
        }

        public void TeleportSelectedBotToMe()
        {
            if (SelectedBotSlot < 0) { TeleportBotsToMe(); return; }
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            EnsureOverrideEnabled(ov);
            ov.tpSeq++;
            PushStateImmediate();
        }

        public void ResetSelectedBotSlot()
        {
            if (SelectedBotSlot >= 0)
            {
                SlotOverrides.Remove(SelectedBotSlot);
                RefreshAppearanceNow();
                PushStateImmediate();
            }
        }

        public string GetSelectedBotColorLabel()
        {
            if (SelectedBotSlot < 0 || !SlotOverrides.TryGetValue(SelectedBotSlot, out var ov) || ov == null || !ov.enabled || ov.colorMode < 0)
                return "Inherit Global";
            for (int i = 0; i < MenuConfig.BotColorPresetValues.Length; i++)
            {
                var c = MenuConfig.BotColorPresetValues[i];
                if (Mathf.Abs(c.r - ov.colorR) < 0.05f && Mathf.Abs(c.g - ov.colorG) < 0.05f && Mathf.Abs(c.b - ov.colorB) < 0.05f)
                    return MenuConfig.BotColorPresetNames[i];
            }
            return $"RGB({ov.colorR:0.0},{ov.colorG:0.0},{ov.colorB:0.0})";
        }

        public void CycleTargetNextPlayer()
        {
            try
            {
                var others = PhotonNetwork.PlayerList;
                if (others == null || others.Length == 0)
                {
                    TargetMode = 0; TargetActor = 0; TargetLabel = "Me";
                    PushStateImmediate();
                    return;
                }
                int cur = -1;
                for (int i = 0; i < others.Length; i++)
                {
                    if (others[i] != null && TargetActor > 0 && others[i].ActorNumber == TargetActor)
                    { cur = i; break; }
                }
                var next = others[(cur + 1) % others.Length];
                if (next != null)
                {
                    if (PhotonNetwork.LocalPlayer != null && next.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber)
                    {
                        TargetMode = 0; TargetActor = next.ActorNumber; TargetLabel = "Me";
                    }
                    else
                    {
                        TargetMode = 2;
                        TargetActor = next.ActorNumber;
                        TargetLabel = string.IsNullOrEmpty(next.NickName) ? $"#{next.ActorNumber}" : next.NickName;
                    }
                    StatusMessage = $"Target -> {TargetLabel}";
                    PushStateImmediate();
                }
            }
            catch { }
        }

        public void DisconnectBots()
        {
            manualDisconnectRequested = true;
            Summoned = false;
            GrabMode = 0;
            SlotTargets.Clear(); SlotRotations.Clear();
            ClearPhysicsProxies();
            try { InProcessPhotonBot.EnqueueStop(); } catch { }
            BroadcastLine("{\"t\":\"disconnect\"}\n");
            StatusMessage = "Disconnected bots";
        }

        public void TeleportBotsToMe()
        {
            SlotTargets.Clear(); SlotRotations.Clear();
            tpSeq++;
            StatusMessage = "Teleporting bots to you";
        }

        public void UnpinAll()
        {
            SlotTargets.Clear(); SlotRotations.Clear();
            StatusMessage = "Unpinned all bots";
        }

        public void ResetAllPoses()
        {
            BodyPoseMode = 0;
            HeadPoseMode = 0;
            HeadPitch = 0f;
            HeadYaw = 0f;
            HeadRoll = 0f;
            RigPosePreset = 0;
            HandGesture = 0;
            OwlStareMode = 0;
            RigFxMode = 0;
            poseResetSeq++;
            StatusMessage = "Reset all poses & hands";
        }

        public bool NeckSnapped => Mathf.Abs(HeadYaw - 180f) < 1f && Mathf.Abs(HeadRoll) > 10f;

        public void ToggleSnapNeck()
        {
            if (NeckSnapped)
            {
                HeadPitch = 0f;
                HeadYaw = 0f;
                HeadRoll = 0f;
                StatusMessage = "Un-snapped bot neck";
            }
            else
            {
                HeadPitch = 18f;
                HeadYaw = 180f;
                HeadRoll = 34f;
                StatusMessage = "Snapped bot necks (180 deg)!";
            }
        }

        public void TriggerFlip(int style = -1)
        {
            if (style >= 0) FlipStyle = Mathf.Clamp(style, 0, FlipStyleLabels.Length - 1);
            flipSeq++;
            StatusMessage = $"Flip: {FlipStyleLabels[Mathf.Clamp(FlipStyle, 0, FlipStyleLabels.Length - 1)]}!";
            PushStateImmediate();
        }

        public void ToggleRigRecord()
        {
            if (RigRecMode == 1)
            {
                StopRigRecorder();
            }
            else
            {
                RigRecMode = 1;
                rigRecSeq++;
                rigRecStartTime = Time.realtimeSinceStartup;
                StatusMessage = "Recording rig animation (up to 30s)...";
                PushStateImmediate();
            }
        }

        public void ToggleRigPlayback()
        {
            if (RigRecMode == 2)
            {
                StopRigRecorder();
            }
            else
            {
                RigRecMode = 2;
                rigRecSeq++;
                StatusMessage = "Playing recorded rig loop";
                PushStateImmediate();
            }
        }

        public void StopRigRecorder()
        {
            RigRecMode = 0;
            rigRecSeq++;
            StatusMessage = "Rig recorder stopped";
            PushStateImmediate();
        }

        public string GetRigRecStatusText()
        {
            if (RigRecMode == 1)
                return $"REC {Mathf.Max(0f, Time.realtimeSinceStartup - rigRecStartTime):0.0}s";
            if (RigRecMode == 2)
                return RigRecStagger ? "Looping (Stagger)" : "Looping (Sync)";
            return "Idle";
        }

        public void RefreshAppearanceNow()
        {
            refreshSeq++;
            StatusMessage = "Pushed live color & nickname";
        }

        public void CycleSelectedBot()
        {
            int n = Math.Max(1, BotCount);
            if (SelectedBotSlot < 0) SelectedBotSlot = 0;
            else if (SelectedBotSlot + 1 < n) SelectedBotSlot++;
            else SelectedBotSlot = -1;
        }

        public string GetSelectedBotLabel()
        {
            if (SelectedBotSlot < 0) return "EDITING: ALL BOTS";
            bool hasOvr = SlotOverrides.TryGetValue(SelectedBotSlot, out var ov) && ov != null && ov.enabled;
            return hasOvr ? $"BOT #{SelectedBotSlot} (CUSTOM)" : $"BOT #{SelectedBotSlot} (GLOBAL)";
        }

        public int GetSelectedBotActionIdx()
        {
            if (SelectedBotSlot < 0) return 0;
            if (SlotOverrides.TryGetValue(SelectedBotSlot, out var ov) && ov != null && ov.enabled)
            {
                if (ov.action < 0) return 0;
                return Mathf.Clamp(ov.action + 1, 1, PerBotActionLabels.Length - 1);
            }
            return 0;
        }

        public void CycleSelectedBotAction()
        {
            if (SelectedBotSlot < 0)
            {
                FreezeBots = false;
                CopyMovement = false;
                SlotTargets.Clear(); SlotRotations.Clear();
                Mode = (Mode + 1) % ModeLabels.Length;
                return;
            }
            int next = (GetSelectedBotActionIdx() + 1) % PerBotActionLabels.Length;
            if (next == 0)
            {
                SlotOverrides.Remove(SelectedBotSlot);
                return;
            }
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            ov.enabled = true;
            ov.action = next - 1;
        }

        public string GetSelectedBotPoseText()
        {
            if (SelectedBotSlot < 0)
                return $"GLOBAL POSE: {RigPoseLabels[Mathf.Clamp(RigPosePreset, 0, RigPoseLabels.Length - 1)]}";
            if (SlotOverrides.TryGetValue(SelectedBotSlot, out var ov) && ov != null && ov.enabled && ov.rigPosePreset >= 0)
                return $"BOT #{SelectedBotSlot} POSE: {RigPoseLabels[Mathf.Clamp(ov.rigPosePreset, 0, RigPoseLabels.Length - 1)]}";
            return $"BOT #{SelectedBotSlot} POSE: INHERIT";
        }

        public void CycleSelectedBotPose()
        {
            if (SelectedBotSlot < 0)
            {
                RigPosePreset = (RigPosePreset + 1) % RigPoseLabels.Length;
                return;
            }
            var ov = GetOrCreateSlotOverride(SelectedBotSlot);
            EnsureOverrideEnabled(ov);
            ov.rigPosePreset = ov.rigPosePreset < 0 ? 1 : (ov.rigPosePreset + 1 >= RigPoseLabels.Length ? -1 : ov.rigPosePreset + 1);
        }

        public void ClearAllSlotOverrides()
        {
            SlotOverrides.Clear();
            SelectedBotSlot = -1;
            StatusMessage = "Cleared per-bot overrides";
        }

        private SlotOverridePayload GetOrCreateSlotOverride(int slot)
        {
            if (!SlotOverrides.TryGetValue(slot, out var ov) || ov == null)
            {
                ov = new SlotOverridePayload
                {
                    enabled = true,
                    action = 0,
                    useGlobalTarget = true,
                    orbitRadius = Radius,
                    orbitSpeed = OrbitSpeed,
                    orbitYOffset = OrbitYOffset,
                    copyDelaySeconds = CopyDelaySeconds,
                    emote = -1,
                    emoteSpeed = 1f,
                    spinSpeed = 3,
                    rigPosePreset = -1,
                    handGesture = -1
                };
                SlotOverrides[slot] = ov;
            }
            return ov;
        }

        private void SyncSlotEmotes(int emoteIndex, int seq)
        {
            foreach (var ov in SlotOverrides.Values)
            {
                if (ov != null && ov.enabled)
                {
                    ov.emote = emoteIndex;
                    ov.emoteSeq = seq;
                }
            }
        }

        private int LocalBotBlocksSizeModeForPayload() => BotBlocksSizeMode;

        public void PushStateImmediate()
        {
            nextSendTime = Time.realtimeSinceStartup + 0.01f;
            if (!Summoned || ConnectedClientCount == 0) return;
            string json = JsonUtility.ToJson(BuildState());
            BroadcastLine($"{{\"t\":\"state\",\"d\":{json}}}\n");
        }

        public bool TtsWaitForTarget = true;

        public void AskAiFromMenu(string question)
        {
            if (string.IsNullOrWhiteSpace(question)) return;
            string esc = question.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
            BroadcastLine($"{{\"t\":\"ai_ask\",\"q\":\"{esc}\"}}\n");
            StatusMessage = $"Asked AI: {question}";
            AddLocalLog($"Asked AI: {question}");
        }

        public void SpeakTtsFromMenu(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            string clean = text.Trim();
            string esc = clean.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
            string waitStr = TtsWaitForTarget ? "true" : "false";
            BroadcastLine($"{{\"t\":\"tts_speak\",\"text\":\"{esc}\",\"wait\":{waitStr}}}\n");
            StatusMessage = $"TTS{(TtsWaitForTarget ? " (wait)" : "")}: {clean}";
            AddLocalLog($"TTS say: {clean}");
        }

        public void StopTtsFromMenu()
        {
            BroadcastLine("{\"t\":\"tts_stop\"}\n");
            StatusMessage = "TTS stopped.";
            AddLocalLog("TTS stopped.");
        }

        public void ToggleEmoteAudio()
        {
            EmoteAudio = !EmoteAudio;
            PushStateImmediate();
        }

        public int GetHeightPresetIndex()
        {
            int best = 2;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < HeightPresets.Length; i++)
            {
                float d = Math.Abs(HeightPresets[i] - OrbitYOffset);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }

        public int GetEmoteSpeedPresetIndex()
        {
            int best = 2;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < EmoteSpeedPresets.Length; i++)
            {
                float d = Math.Abs(EmoteSpeedPresets[i] - EmoteSpeed);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }

        public int GetFollowSpacingPresetIndex()
        {
            int best = 1;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < FollowSpacingPresets.Length; i++)
            {
                float d = Math.Abs(FollowSpacingPresets[i] - FollowSpacing);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }

        public int GetSoundboardVolPresetIndex()
        {
            int best = 3;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < SoundboardVolPresets.Length; i++)
            {
                float d = Math.Abs(SoundboardVolPresets[i] - SoundboardVolume);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }

        public int GetSoundboardSpdPresetIndex()
        {
            int best = 2;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < SoundboardSpdPresets.Length; i++)
            {
                float d = Math.Abs(SoundboardSpdPresets[i] - SoundboardSpeed);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }

        public int GetSoundboardCount()
        {
            lock (soundboardLock) return soundboardEntries.Count;
        }

        public string[] GetSoundboardSnapshot(out int[] indices, out string[] categories)
        {
            lock (soundboardLock)
            {
                int n = soundboardEntries.Count;
                var names = new string[n];
                indices = new int[n];
                categories = new string[n];
                for (int i = 0; i < n; i++)
                {
                    names[i] = soundboardEntries[i].Name;
                    indices[i] = soundboardEntries[i].Index;
                    categories[i] = soundboardEntries[i].Category ?? "Root";
                }
                return names;
            }
        }

        public void PlaySoundboardClip(int index)
        {
            string loopStr = SoundboardLoop ? "true" : "false";
            string ovStr = SoundboardOverlap ? "true" : "false";
            string volStr = SoundboardVolume.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            string spdStr = SoundboardSpeed.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            BroadcastLine($"{{\"t\":\"sb_play\",\"id\":{index},\"vol\":{volStr},\"spd\":{spdStr},\"loop\":{loopStr},\"overlap\":{ovStr}}}\n");
            StatusMessage = $"Soundboard #{index}";
        }

        public void TogglePcAudioLoopback(bool enable)
        {
            PcAudioLoopback = enable;
            BroadcastLine($"{{\"t\":\"pc_audio_loopback\",\"on\":{(enable ? "true" : "false")}}}\n");
            StatusMessage = enable ? "PC Audio Loopback ON (Watch Together)" : "PC Audio Loopback OFF";
            PushStateImmediate();
        }

        public string ExportDiagnosticsZip(out string status)
        {
            try
            {
                string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string downloads = Path.Combine(userHome, "Downloads");
                if (!Directory.Exists(downloads)) downloads = userHome;
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string zipPath = Path.Combine(downloads, $"BananaBotter_Diagnostics_{stamp}.zip");

                string summary =
                    $"Banana Botter Diagnostics ({DateTime.UtcNow:O})\r\n" +
                    $"Engine Connected: {ConnectedClientCount > 0}\r\n" +
                    $"Bots Joined/Total: {EngineJoinedCount}/{EngineTotalBots}\r\n" +
                    $"Accounts Ready/Total: {EngineReadyAccounts}/{EngineAccounts}\r\n" +
                    $"Mode: {Mode} ({(Mode >= 0 && Mode < ModeLabels.Length ? ModeLabels[Mode] : "Custom")})\r\n" +
                    $"Active Emote: {ActiveEmote} ({GetEmoteDisplayName(ActiveEmote)})\r\n" +
                    $"Train Shrink Detected: {HasDetectedTrainChanger} (mask={DetectedTrainMask}, scale={DetectedTrainScale:0.00})\r\n" +
                    $"PC Audio Loopback: {PcAudioLoopback}\r\n";

                string ScrubPii(string raw)
                {
                    if (string.IsNullOrEmpty(raw)) return "";
                    string s = raw;
                    if (!string.IsNullOrEmpty(Environment.UserName))
                        s = System.Text.RegularExpressions.Regex.Replace(s, System.Text.RegularExpressions.Regex.Escape(Environment.UserName), "<USER>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    s = System.Text.RegularExpressions.Regex.Replace(s, @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", "<EMAIL>");
                    s = System.Text.RegularExpressions.Regex.Replace(s, @"[A-Za-z0-9_\-]{20,}\.[A-Za-z0-9_\-]{5,}\.[A-Za-z0-9_\-]{20,}", "<TOKEN>");
                    s = System.Text.RegularExpressions.Regex.Replace(s, @"C:\\Users\\[^\\""\s]+", @"C:\Users\<USER>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    s = System.Text.RegularExpressions.Regex.Replace(s, @"(SessionTicket|playfabToken|Authorization)([""']?\s*[:=]\s*[""']?)[^""'\r\n]+", "$1$2<REDACTED>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    return s;
                }

                using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write))
                using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
                {
                    void AddText(string entryName, string content)
                    {
                        var entry = zip.CreateEntry(entryName, System.IO.Compression.CompressionLevel.Optimal);
                        using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
                        sw.Write(content ?? "");
                    }

                    AddText("summary.txt", ScrubPii(summary));

                    string gameRoot = MenuPaths.GetGameRoot(baseDir);
                    string bepLog = Path.Combine(gameRoot, "BepInEx", "LogOutput.log");
                    if (File.Exists(bepLog))
                    {
                        try
                        {
                            using var rs = new FileStream(bepLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                            using var sr = new StreamReader(rs, Encoding.UTF8);
                            string text = sr.ReadToEnd();
                            if (text.Length > 262144) text = text.Substring(text.Length - 262144);
                            AddText("LogOutput_sanitized.log", ScrubPii(text));
                        }
                        catch { }
                    }

                    string playerLog = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "Low",
                        "Another Axiom", "Gorilla Tag", "Player.log");
                    if (File.Exists(playerLog))
                    {
                        try
                        {
                            using var rs = new FileStream(playerLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                            using var sr = new StreamReader(rs, Encoding.UTF8);
                            string text = sr.ReadToEnd();
                            if (text.Length > 262144) text = text.Substring(text.Length - 262144);
                            AddText("Player_sanitized.log", ScrubPii(text));
                        }
                        catch { }
                    }
                }

                status = $"Saved {Path.GetFileName(zipPath)} to Downloads";
                StatusMessage = status;
                return zipPath;
            }
            catch (Exception ex)
            {
                status = $"Diagnostics export failed: {ex.Message}";
                StatusMessage = status;
                return "";
            }
        }

        public void StopSoundboard()
        {
            SoundboardNowPlaying = "";
            BroadcastLine("{\"t\":\"sb_stop\"}\n");
            StatusMessage = "Soundboard stopped";
        }

        public void PushSoundboardConfig()
        {
            string loopStr = SoundboardLoop ? "true" : "false";
            string ovStr = SoundboardOverlap ? "true" : "false";
            string volStr = SoundboardVolume.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            string spdStr = SoundboardSpeed.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            BroadcastLine($"{{\"t\":\"sb_cfg\",\"vol\":{volStr},\"spd\":{spdStr},\"loop\":{loopStr},\"overlap\":{ovStr}}}\n");
        }

        public void RefreshSoundboard()
        {
            BroadcastLine("{\"t\":\"sb_refresh\"}\n");
        }

        public void RefreshEmotes()
        {
            BroadcastLine("{\"t\":\"req_emotes\"}\n");
        }

        public void ApplyMirrorDelayPreset(int idx)
        {
            MirrorDelayPreset = Mathf.Clamp(idx, 0, MirrorDelayPresetLabels.Length - 1);
            switch (MirrorDelayPreset)
            {
                case 0: // 0s Flat (Sync)
                    CopyDelaySeconds = 0f;
                    CopyStepSeconds = 0f;
                    CopyStagger = false;
                    break;
                case 1: // +0.15s Tight
                    CopyDelaySeconds = 0f;
                    CopyStepSeconds = 0.15f;
                    CopyStagger = true;
                    break;
                case 2: // +0.35s Medium
                    CopyDelaySeconds = 0f;
                    CopyStepSeconds = 0.35f;
                    CopyStagger = true;
                    break;
                case 3: // +0.75s Wide
                    CopyDelaySeconds = 0f;
                    CopyStepSeconds = 0.75f;
                    CopyStagger = true;
                    break;
                case 4: // 0.1s-2.0s Wave
                    CopyDelaySeconds = 0.10f;
                    CopyStepSeconds = 0f;
                    CopyStagger = false;
                    break;
                case 5: // Reverse Stagger
                    CopyDelaySeconds = 0f;
                    CopyStepSeconds = 0f;
                    CopyStagger = false;
                    break;
            }
            PushStateImmediate();
        }

        private float[] BuildMirrorDelaysArray()
        {
            if (MirrorDelayPreset == 4)
            {
                int n = Mathf.Clamp(BotCount, 1, 20);
                var arr = new float[n];
                for (int i = 0; i < n; i++)
                    arr[i] = n <= 1 ? 0.10f : 0.10f + 1.90f * (i / (float)(n - 1));
                return arr;
            }
            if (MirrorDelayPreset == 5)
            {
                int n = Mathf.Clamp(BotCount, 1, 20);
                var arr = new float[n];
                for (int i = 0; i < n; i++)
                    arr[i] = (n - 1 - i) * 0.25f;
                return arr;
            }
            return null;
        }

        public int GetTotalEmoteCount()
        {
            lock (emoteCatalogLock) return allEmotes.Count;
        }

        public string GetEmoteDisplayName(int emoteIndex)
        {
            if (emoteIndex < 0) return "";
            lock (emoteCatalogLock)
            {
                for (int i = 0; i < allEmotes.Count; i++)
                {
                    if (allEmotes[i].Index == emoteIndex)
                        return allEmotes[i].Name ?? "";
                }
            }
            return $"Emote #{emoteIndex}";
        }

        private List<EmoteEntry> GetFilteredEmoteListLocked()
        {
            int ci = Mathf.Clamp(SelectedEmoteCategoryIdx, 0, Math.Max(0, emoteCategories.Count - 1));
            if (ci == 0 || emoteCategories.Count == 0) return allEmotes;
            string cat = emoteCategories[ci];
            var res = new List<EmoteEntry>();
            for (int i = 0; i < allEmotes.Count; i++)
            {
                if (string.Equals(allEmotes[i].Category, cat, StringComparison.OrdinalIgnoreCase))
                    res.Add(allEmotes[i]);
            }
            return res.Count > 0 ? res : allEmotes;
        }

        public string[] GetEmoteCategoryOptions()
        {
            lock (emoteCatalogLock)
            {
                var arr = new string[emoteCategories.Count];
                for (int i = 0; i < emoteCategories.Count; i++)
                {
                    if (i == 0)
                    {
                        arr[i] = $"ALL ({allEmotes.Count})";
                    }
                    else
                    {
                        string cat = emoteCategories[i];
                        int cnt = 0;
                        for (int j = 0; j < allEmotes.Count; j++)
                        {
                            if (string.Equals(allEmotes[j].Category, cat, StringComparison.OrdinalIgnoreCase)) cnt++;
                        }
                        arr[i] = $"{cat} ({cnt})";
                    }
                }
                return arr;
            }
        }

        public string GetCurrentEmoteCategoryLabel()
        {
            lock (emoteCatalogLock)
            {
                int ci = Mathf.Clamp(SelectedEmoteCategoryIdx, 0, Math.Max(0, emoteCategories.Count - 1));
                if (ci == 0 || emoteCategories.Count == 0) return $"ALL ({allEmotes.Count})";
                return emoteCategories[ci];
            }
        }

        public void SelectEmoteCategory(int catIdx)
        {
            lock (emoteCatalogLock)
            {
                SelectedEmoteCategoryIdx = Mathf.Clamp(catIdx, 0, Math.Max(0, emoteCategories.Count - 1));
                var filtered = GetFilteredEmoteListLocked();
                EmotePresetIdx = 0;
                if (ActiveEmote >= 0)
                {
                    int found = filtered.FindIndex(e => e.Index == ActiveEmote);
                    if (found >= 0) EmotePresetIdx = found;
                }
            }
        }

        public string[] GetFilteredEmoteOptions(out int selectedIdx)
        {
            lock (emoteCatalogLock)
            {
                var filtered = GetFilteredEmoteListLocked();
                selectedIdx = Mathf.Clamp(EmotePresetIdx, 0, Math.Max(0, filtered.Count - 1));
                var arr = new string[filtered.Count];
                for (int i = 0; i < filtered.Count; i++)
                    arr[i] = filtered[i].Name;
                return arr;
            }
        }

        public string[] GetAllEmoteNamesSnapshot(out int[] indices, out string[] categories)
        {
            lock (emoteCatalogLock)
            {
                int n = allEmotes.Count;
                var names = new string[n];
                indices = new int[n];
                categories = new string[n];
                for (int i = 0; i < n; i++)
                {
                    names[i] = allEmotes[i].Name;
                    indices[i] = allEmotes[i].Index;
                    categories[i] = allEmotes[i].Category ?? "EMOTES";
                }
                return names;
            }
        }

        public string GetCurrentEmoteName()
        {
            lock (emoteCatalogLock)
            {
                var filtered = GetFilteredEmoteListLocked();
                if (filtered.Count == 0) return "NONE";
                int idx = Mathf.Clamp(EmotePresetIdx, 0, filtered.Count - 1);
                return filtered[idx].Name;
            }
        }

        public void SelectFilteredEmote(int filteredIdx, bool playNow = true)
        {
            lock (emoteCatalogLock)
            {
                var filtered = GetFilteredEmoteListLocked();
                if (filtered.Count == 0) return;
                EmotePresetIdx = Mathf.Clamp(filteredIdx, 0, filtered.Count - 1);
            }
            if (playNow)
                PlayCurrentEmote();
        }

        public void StepEmote(int delta)
        {
            lock (emoteCatalogLock)
            {
                var filtered = GetFilteredEmoteListLocked();
                if (filtered.Count == 0) return;
                EmotePresetIdx = (EmotePresetIdx + delta) % filtered.Count;
                if (EmotePresetIdx < 0) EmotePresetIdx += filtered.Count;
            }
            if (ActiveEmote >= 0)
                PlayCurrentEmote();
        }

        public bool IsConcertEmoteIndex(int emoteIndex)
        {
            if (emoteIndex < 0) return false;
            lock (emoteCatalogLock)
            {
                int found = allEmotes.FindIndex(e => e.Index == emoteIndex);
                if (found < 0) return false;
                string nm = allEmotes[found].Name;
                if (string.IsNullOrEmpty(nm)) return false;
                return nm.EndsWith(" EVENT", StringComparison.OrdinalIgnoreCase)
                    || nm.IndexOf("CONCERT", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        public void CaptureConcertAnchor()
        {
            Vector3 pos = lastPlayerBodyPos;
            bool hasPos = hasLastPlayerBodyPos;
            Vector3 fwd = Vector3.forward;
            bool hasFwd = false;
            try
            {
                if (BananaLegsWalkSim.IsPuppetWalkSimActive)
                {
                    pos = BananaLegsWalkSim.PuppetWalkSimPos;
                    fwd = BananaLegsWalkSim.PuppetWalkSimForward;
                    hasPos = true;
                    hasFwd = true;
                }
                else if (NemesisPuppetRide && BananaLegsWalkSim.HasLivePuppetPose)
                {
                    pos = BananaLegsWalkSim.LivePuppetBodyPos;
                    fwd = BananaLegsWalkSim.LivePuppetBodyRot * Vector3.forward;
                    hasPos = true;
                    hasFwd = true;
                }
                else if (VRRig.LocalRig != null && VRRig.LocalRig.transform != null)
                {
                    pos = VRRig.LocalRig.transform.position;
                    hasPos = true;
                }
                else if (GTPlayer.Instance != null && GTPlayer.Instance.bodyCollider != null)
                {
                    pos = GTPlayer.Instance.bodyCollider.transform.position;
                    hasPos = true;
                }
                else if (Camera.main != null)
                {
                    pos = Camera.main.transform.position;
                    hasPos = true;
                }
            }
            catch { }
            if (!hasPos) pos = Vector3.zero;

            if (!hasFwd)
            {
                try
                {
                    if (VRRig.LocalRig != null && VRRig.LocalRig.transform != null)
                        fwd = VRRig.LocalRig.transform.forward;
                    else if (Camera.main != null)
                        fwd = Camera.main.transform.forward;
                }
                catch { }
            }
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.0001f) fwd.Normalize();
            else fwd = Vector3.forward;
            float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;

            float groundY = hasLastPlayerBodyPos ? lastPlayerSurfaceY : (pos.y - 1.18f);
            try
            {
                int mask = MapCollisionMask();
                if (Physics.Raycast(pos + Vector3.up * 0.8f, Vector3.down, out RaycastHit hit, 8.0f, mask, QueryTriggerInteraction.Ignore))
                {
                    groundY = hit.point.y;
                }
            }
            catch { }

            ConcertAnchorActive = true;
            ConcertAnchorPos = pos;
            ConcertAnchorYaw = yaw;
            ConcertAnchorGroundY = groundY;
            ConcertAnchorSeq++;
        }

        public void ClearConcertAnchor()
        {
            ConcertAnchorActive = false;
        }

        public bool ShouldAnchorEmoteAtSpawn(int emoteIndex)
        {
            if (emoteIndex < 0) return false;
            return IsConcertEmoteIndex(emoteIndex) || LeggedEmotesAnchorAtSpawn;
        }

        public bool ShouldSuppressLocalPlayerEmote(int emoteIndex)
        {
            return ConcertAnchorActive || Mode == 124 || LeggedEmotesAnchorAtSpawn || IsConcertEmoteIndex(emoteIndex);
        }

        private void PrepareAnchoredLeggedModeForEmote(int emoteIndex)
        {
            if (ShouldAnchorEmoteAtSpawn(emoteIndex) || Mode == 124)
            {
                LocalPlayerEmote = false;
                BananaLegsWalkSim.ClearLocalEmoteFrame();
                BananaEmoteWheel.StopLocalSoloEmote();
            }
            if (!LeggedEmotesAnchorAtSpawn || IsConcertEmoteIndex(emoteIndex)) return;
            try
            {
                if (BananaLegsWalkSim.PuppetWalkSimEnabled)
                    BananaLegsWalkSim.SetPuppetWalkSim(false);
                if (BananaLegsWalkSim.BotLegsWalkSimEnabled)
                    BananaLegsWalkSim.SetBotLegsWalkSim(false);
                if (QuestFullBodyTracker.Enabled)
                {
                    QuestFullBodyTracker.Enabled = false;
                    QuestFullBodyTracker.OnDisabledCleanup();
                }
                NemesisPuppetRide = false;
                if (EngineJoinedCount >= 2 && Mode != 124)
                {
                    TargetMode = 0;
                    FormationControlMode = 0;
                    Mode = 124;
                }
                else if (EngineJoinedCount == 1 && Mode != 0)
                {
                    TargetMode = 0;
                    FormationControlMode = 0;
                    Mode = 0;
                }
            }
            catch { }
        }

        public void PlayCurrentEmote()
        {
            EmoteEntry p;
            lock (emoteCatalogLock)
            {
                var filtered = GetFilteredEmoteListLocked();
                if (filtered.Count == 0) return;
                p = filtered[Mathf.Clamp(EmotePresetIdx, 0, filtered.Count - 1)];
            }
            if (ShouldAnchorEmoteAtSpawn(p.Index))
            {
                LocalPlayerEmote = false;
                BananaLegsWalkSim.ClearLocalEmoteFrame();
                BananaEmoteWheel.StopLocalSoloEmote();
                PrepareAnchoredLeggedModeForEmote(p.Index);
                CaptureConcertAnchor();
            }
            else
            {
                if (Mode == 124)
                {
                    LocalPlayerEmote = false;
                    BananaLegsWalkSim.ClearLocalEmoteFrame();
                    BananaEmoteWheel.StopLocalSoloEmote();
                }
                ClearConcertAnchor();
            }
            ActiveEmote = p.Index;
            EmoteSeq++;
            SyncSlotEmotes(p.Index, EmoteSeq);
            StatusMessage = $"Emote: {p.Name}";
            PushStateImmediate();
        }

        public void PlayEmoteByIndex(int emoteIndex)
        {
            if (emoteIndex < 0) { StopEmote(); return; }
            string name = $"Emote #{emoteIndex}";
            lock (emoteCatalogLock)
            {
                SelectedEmoteCategoryIdx = 0;
                int found = allEmotes.FindIndex(e => e.Index == emoteIndex);
                if (found >= 0)
                {
                    EmotePresetIdx = found;
                    name = allEmotes[found].Name;
                }
            }
            if (ShouldAnchorEmoteAtSpawn(emoteIndex))
            {
                LocalPlayerEmote = false;
                BananaLegsWalkSim.ClearLocalEmoteFrame();
                BananaEmoteWheel.StopLocalSoloEmote();
                PrepareAnchoredLeggedModeForEmote(emoteIndex);
                CaptureConcertAnchor();
            }
            else
            {
                if (Mode == 124)
                {
                    LocalPlayerEmote = false;
                    BananaLegsWalkSim.ClearLocalEmoteFrame();
                    BananaEmoteWheel.StopLocalSoloEmote();
                }
                ClearConcertAnchor();
            }
            ActiveEmote = emoteIndex;
            EmoteSeq++;
            SyncSlotEmotes(emoteIndex, EmoteSeq);
            StatusMessage = $"Emote: {name}";
            PushStateImmediate();
        }

        public void StopEmote()
        {
            ClearConcertAnchor();
            ActiveEmote = -1;
            EmoteSeq++;
            SyncSlotEmotes(-1, EmoteSeq);
            BananaLegsWalkSim.ClearLocalEmoteFrame();
            BananaEmoteWheel.StopLocalSoloEmote();
            StatusMessage = "Stopped emote";
            PushStateImmediate();
        }

        private static string GetEnginePointerFilePath()
        {
            try
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localApp))
                    return Path.Combine(localApp, "BananaBotMenu", "botengine_path.txt");
            }
            catch { }
            return "";
        }

        private static string ResolveEngineExeCandidate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try
            {
                string p = raw.Trim().Trim('"');
                if (string.IsNullOrWhiteSpace(p)) return null;
                if (File.Exists(p) && p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return Path.GetFullPath(p);
                if (Directory.Exists(p))
                {
                    string nested = Path.Combine(p, "BotEngine.exe");
                    if (File.Exists(nested))
                        return Path.GetFullPath(nested);
                }
            }
            catch { }
            return null;
        }

        private static bool HasSavedAccountsNextTo(string exePath)
        {
            try
            {
                string dir = Path.GetDirectoryName(exePath);
                if (string.IsNullOrEmpty(dir)) return false;
                string accountsDir = Path.Combine(dir, "Accounts");
                if (!Directory.Exists(accountsDir)) return false;
                using (var e = Directory.EnumerateFiles(accountsDir).GetEnumerator())
                    return e.MoveNext();
            }
            catch { }
            return false;
        }

        private void RememberEnginePath(string rawPath)
        {
            string resolved = ResolveEngineExeCandidate(rawPath);
            if (string.IsNullOrEmpty(resolved)) return;
            try
            {
                if (!string.Equals(config.BotEnginePath, resolved, StringComparison.OrdinalIgnoreCase))
                {
                    config.BotEnginePath = resolved;
                    config.Save(baseDir);
                }
            }
            catch { }
            try
            {
                string ptr = GetEnginePointerFilePath();
                if (!string.IsNullOrEmpty(ptr))
                {
                    string parent = Path.GetDirectoryName(ptr);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);
                    File.WriteAllText(ptr, resolved);
                }
            }
            catch { }
        }

        public string GetDetectedEnginePath() => FindEngineExe(persistIfFound: false) ?? "";

        public bool SetCustomEnginePath(string rawPath)
        {
            string resolved = ResolveEngineExeCandidate(rawPath);
            if (string.IsNullOrEmpty(resolved))
            {
                StatusMessage = "Invalid BotEngine.exe path";
                AddLocalLog("Invalid BotEngine.exe path.");
                return false;
            }
            RememberEnginePath(resolved);
            StatusMessage = $"Saved: {Path.GetDirectoryName(resolved)}";
            AddLocalLog($"Saved BotEngine.exe path: {resolved}");
            return true;
        }

        public string RedetectEnginePath()
        {
            config.BotEnginePath = "";
            string found = FindEngineExe(persistIfFound: true);
            if (!string.IsNullOrEmpty(found))
            {
                StatusMessage = $"Found: {Path.GetDirectoryName(found)}";
                AddLocalLog($"Detected BotEngine.exe: {found}");
                return found;
            }
            StatusMessage = "BotEngine.exe not found";
            AddLocalLog("BotEngine.exe not found — place in BananaBotMenu\\ or set path.");
            return "";
        }

        private string FindEngineExe(bool persistIfFound = true)
        {
            string direct = ResolveEngineExeCandidate(config.BotEnginePath);
            if (!string.IsNullOrEmpty(direct))
                return direct;

            try
            {
                string ptr = GetEnginePointerFilePath();
                if (!string.IsNullOrEmpty(ptr) && File.Exists(ptr))
                {
                    string fromPtr = ResolveEngineExeCandidate(File.ReadAllText(ptr));
                    if (!string.IsNullOrEmpty(fromPtr))
                    {
                        if (persistIfFound) RememberEnginePath(fromPtr);
                        return fromPtr;
                    }
                }
            }
            catch { }

            string gameRoot = MenuPaths.GetGameRoot(baseDir);
            string menuRoot = MenuPaths.GetMenuFolder(baseDir);
            string bepRoot = "";
            try { bepRoot = Directory.GetParent(baseDir)?.FullName ?? ""; } catch { }

            var localCandidates = new[]
            {
                Path.Combine(menuRoot, "BotEngine.exe"),
                Path.Combine(menuRoot, "BotEngine", "BotEngine.exe"),
                Path.Combine(baseDir, "BotEngine.exe"),
                Path.Combine(baseDir, "BotEngine", "BotEngine.exe"),
                string.IsNullOrEmpty(bepRoot) ? "" : Path.Combine(bepRoot, "BotEngine.exe"),
                string.IsNullOrEmpty(bepRoot) ? "" : Path.Combine(bepRoot, "BotEngine", "BotEngine.exe"),
                Path.Combine(gameRoot, "BotEngine.exe"),
                Path.Combine(gameRoot, "BotEngine", "BotEngine.exe")
            };

            foreach (var c in localCandidates)
            {
                string resolved = ResolveEngineExeCandidate(c);
                if (!string.IsNullOrEmpty(resolved))
                {
                    if (persistIfFound) RememberEnginePath(resolved);
                    return resolved;
                }
            }

            // Bounded scan of standard user folders (zero hardcoded usernames/PII)
            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddIfExists(string candidate)
            {
                string resolved = ResolveEngineExeCandidate(candidate);
                if (!string.IsNullOrEmpty(resolved) && seen.Add(resolved))
                    found.Add(resolved);
            }

            string userProfile = "";
            try { userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } catch { }
            var scanRoots = new[]
            {
                string.IsNullOrEmpty(userProfile) ? "" : Path.Combine(userProfile, "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };

            for (int r = 0; r < scanRoots.Length; r++)
            {
                string root = scanRoots[r];
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                try
                {
                    AddIfExists(Path.Combine(root, "BotEngine.exe"));
                    int checkedDirs = 0;
                    foreach (var subDir in Directory.EnumerateDirectories(root))
                    {
                        if (++checkedDirs > 80) break;
                        AddIfExists(Path.Combine(subDir, "BotEngine.exe"));
                        AddIfExists(Path.Combine(subDir, "BotEngine", "BotEngine.exe"));
                        AddIfExists(Path.Combine(subDir, "Release", "BotEngine.exe"));
                        AddIfExists(Path.Combine(subDir, "Obfuscated Version", "BotEngine.exe"));
                        AddIfExists(Path.Combine(subDir, "GitHub Release", "BotEngine.exe"));
                    }
                }
                catch { }
            }

            if (found.Count > 0)
            {
                string best = null;
                bool bestHasAccounts = false;
                DateTime bestTime = DateTime.MinValue;
                for (int i = 0; i < found.Count; i++)
                {
                    string c = found[i];
                    bool hasAcc = HasSavedAccountsNextTo(c);
                    DateTime wt = DateTime.MinValue;
                    try { wt = File.GetLastWriteTimeUtc(c); } catch { }
                    if (best == null || (hasAcc && !bestHasAccounts) || (hasAcc == bestHasAccounts && wt > bestTime))
                    {
                        best = c;
                        bestHasAccounts = hasAcc;
                        bestTime = wt;
                    }
                }
                if (!string.IsNullOrEmpty(best))
                {
                    if (persistIfFound) RememberEnginePath(best);
                    return best;
                }
            }

            return null;
        }

        private void LaunchExternalEngine()
        {
            if (launchedEngine != null)
            {
                try
                {
                    if (!launchedEngine.HasExited && Time.realtimeSinceStartup - summonLaunchedAt < 8.0f)
                    {
                        StatusMessage = "Launching BotEngine.exe...";
                        return;
                    }
                }
                catch { }
            }

            string exe = FindEngineExe(persistIfFound: true);
            if (string.IsNullOrEmpty(exe))
            {
                StatusMessage = "BotEngine.exe not found — put in BananaBotMenu\\ or set path";
                AddLocalLog("BotEngine.exe not found — put in BananaBotMenu\\ or set path.");
                return;
            }

            try { DeleteFileW(exe + ":Zone.Identifier"); } catch { }

            string workDir = Path.GetDirectoryName(exe) ?? baseDir;
            string args = $"--gui --external {Port}";

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    WorkingDirectory = workDir,
                    UseShellExecute = false,
                    CreateNoWindow = false
                };
                launchedEngine = Process.Start(psi);
            }
            catch
            {
                launchedEngine = null;
            }

            if (launchedEngine == null)
            {
                try
                {
                    var psiFallback = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = args,
                        WorkingDirectory = workDir,
                        UseShellExecute = true,
                        CreateNoWindow = false,
                        WindowStyle = ProcessWindowStyle.Normal
                    };
                    launchedEngine = Process.Start(psiFallback);
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Engine launch failed: {ex.Message}";
                    AddLocalLog($"Engine launch failed: {ex.Message}");
                    return;
                }
            }

            summonLaunchedAt = Time.realtimeSinceStartup;
            StatusMessage = "Launched BotEngine.exe — linking...";
            AddLocalLog($"Launched BotEngine.exe ({workDir}) — linking...");
        }

        // Synced Emote Medley / Playlist Queue
        public static readonly string[] MedleyStepLabels = { "8 sec", "12 sec", "16 sec", "24 sec" };
        public static readonly float[] MedleyStepValues = { 8f, 12f, 16f, 24f };
        public static readonly string[] StarterMedleyLabels = { "Viral Mix", "Teto & Anime", "Hype Classics" };
        public readonly List<int> EmoteMedleyQueue = new List<int>();
        public bool EmoteMedleyPlaying;
        public bool EmoteMedleyLoop = true;
        public int EmoteMedleyStepIdx = 1;
        public int EmoteMedleyCursor;
        private float nextMedleyAdvanceAt;

        public void AddEmoteToMedley(int emoteIdx)
        {
            if (emoteIdx < 0 || EmoteMedleyQueue.Count >= 16) return;
            EmoteMedleyQueue.Add(emoteIdx);
        }

        public void StartEmoteMedley()
        {
            if (EmoteMedleyQueue.Count == 0) return;
            EmoteMedleyCursor = Mathf.Clamp(EmoteMedleyCursor, 0, EmoteMedleyQueue.Count - 1);
            EmoteMedleyPlaying = true;
            PlayEmoteByIndex(EmoteMedleyQueue[EmoteMedleyCursor]);
            nextMedleyAdvanceAt = Time.realtimeSinceStartup + MedleyStepValues[Mathf.Clamp(EmoteMedleyStepIdx, 0, MedleyStepValues.Length - 1)];
        }

        public void StopEmoteMedley()
        {
            EmoteMedleyPlaying = false;
            StopEmote();
        }

        public void NextEmoteMedley()
        {
            if (EmoteMedleyQueue.Count == 0) return;
            EmoteMedleyCursor++;
            if (EmoteMedleyCursor >= EmoteMedleyQueue.Count)
            {
                if (!EmoteMedleyLoop) { StopEmoteMedley(); return; }
                EmoteMedleyCursor = 0;
            }
            PlayEmoteByIndex(EmoteMedleyQueue[EmoteMedleyCursor]);
            nextMedleyAdvanceAt = Time.realtimeSinceStartup + MedleyStepValues[Mathf.Clamp(EmoteMedleyStepIdx, 0, MedleyStepValues.Length - 1)];
        }

        public void ClearEmoteMedley()
        {
            EmoteMedleyPlaying = false;
            EmoteMedleyCursor = 0;
            EmoteMedleyQueue.Clear();
        }

        public void LoadStarterMedley(int presetIdx)
        {
            string[] wanted = presetIdx switch
            {
                1 => new[] { "birdbrain", "teto", "caramelldansen", "popipo", "specialist", "california" },
                2 => new[] { "griddy", "floss", "orange justice", "take the l", "default", "electro" },
                _ => new[] { "griddy", "birdbrain", "take the l", "floss", "boogie", "default" }
            };
            string[] names = GetAllEmoteNamesSnapshot(out int[] indices, out _);
            EmoteMedleyQueue.Clear();
            EmoteMedleyCursor = 0;
            for (int w = 0; w < wanted.Length && EmoteMedleyQueue.Count < 10; w++)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (names[i] != null && names[i].IndexOf(wanted[w], StringComparison.OrdinalIgnoreCase) >= 0 && !EmoteMedleyQueue.Contains(indices[i]))
                    {
                        EmoteMedleyQueue.Add(indices[i]);
                        break;
                    }
                }
            }
            if (EmoteMedleyQueue.Count == 0)
            {
                for (int i = 0; i < Mathf.Min(6, indices.Length); i++)
                    EmoteMedleyQueue.Add(indices[i]);
            }
            StartEmoteMedley();
        }

        public string GetMedleyStatusText()
        {
            if (EmoteMedleyQueue.Count == 0) return "Empty queue (add emotes)";
            return EmoteMedleyPlaying
                ? $"Playing {EmoteMedleyCursor + 1}/{EmoteMedleyQueue.Count} · {MedleyStepLabels[Mathf.Clamp(EmoteMedleyStepIdx, 0, MedleyStepLabels.Length - 1)]}"
                : $"{EmoteMedleyQueue.Count} queued (paused)";
        }

        private void TickEmoteMedley()
        {
            if (!EmoteMedleyPlaying || EmoteMedleyQueue.Count == 0) return;
            if (Time.realtimeSinceStartup >= nextMedleyAdvanceAt)
                NextEmoteMedley();
        }

        private bool lastAppliedRigReady;
        private bool lastAppliedBetaAuth;
        private bool lastAppliedOwnerAuth;
        private string lastAppliedModsRoom = "";

        private void ApplySavedModsWhenReady()
        {
            bool rigReady = VRRig.LocalRig != null;
            if (!rigReady) return;
            bool isBeta = BananaConsole.IsLocalBetaUser;
            bool isOwner = BananaConsole.IsLocalOwnerAdmin;
            string roomKey = "";
            try { if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null) roomKey = PhotonNetwork.CurrentRoom.Name ?? ""; } catch { }

            bool transition = !lastAppliedRigReady
                || (isBeta && !lastAppliedBetaAuth)
                || (isOwner && !lastAppliedOwnerAuth)
                || (!string.IsNullOrEmpty(roomKey) && !string.Equals(roomKey, lastAppliedModsRoom, StringComparison.Ordinal));
            if (!transition) return;

            lastAppliedRigReady = true;
            lastAppliedBetaAuth = isBeta;
            lastAppliedOwnerAuth = isOwner;
            if (!string.IsNullOrEmpty(roomKey))
                lastAppliedModsRoom = roomKey;

            try
            {
                if (isOwner && Mathf.Abs(LocalNativeSize - 1.0f) >= 0.015f)
                    SetLocalNativeSize(LocalNativeSize, updateStatus: false);

                if (isBeta && LocalBlocksSizeMode > 0)
                    ApplyLocalBlocksSizeMask(LocalBlocksSizeMode);

                if (isBeta && LocalScannedSizeEnabled)
                {
                    if (ScannedSizePresets.Count == 0)
                        ScanMapSizeChangers();
                    if (ScannedSizePresets.Count > 0)
                        ApplyLocalScannedSizeMask(GetActiveScannedSizeMask());
                }

                if (isBeta && LocalSlipMode > 0)
                    ApplyLocalSlipMode();

                if (isBeta && SizeReactiveMovement)
                    ApplySizeReactiveMovement();

                if (isBeta && LckCameraDirectorOn)
                {
                    var mgrs = WsFindObjects("LckSocialCameraManager");
                    for (int i = 0; i < mgrs.Length; i++)
                    {
                        WsSetMember(mgrs[i], "cameraActive", true);
                        WsInvoke(mgrs[i], "SetForceHidden", false);
                    }
                }

                if (isBeta && XRaySkeletonOn)
                {
                    var objs = WsFindObjects("XRaySkeleton");
                    for (int i = 0; i < objs.Length; i++)
                    {
                        var c = objs[i] as Component;
                        if (c == null) continue;
                        WsInvoke(c, "SetMaterialIndex", XRayMaterialIndex);
                        WsInvoke(c, "SimpleWork");
                    }
                }

                if (LocalBraceletMode > 0 || LocalBuilderWatch)
                    localFxBraceletDirty = true;
            }
            catch { }
        }

        public void Tick()
        {
            ApplySavedModsWhenReady();
            TickEmoteMedley();
            TickTrainShrinkSystems();
            TickLocalVanillaFx();
            try { EnsureVisualModsOverlay(); } catch { }

            if (menuFeatureExecutor != null)
            {
                bool ranAny = false;
                while (true)
                {
                    (string fid, string act, int didx) req;
                    lock (menuRemoteLock)
                    {
                        if (pendingMenuRemoteActions.Count == 0) break;
                        req = pendingMenuRemoteActions.Dequeue();
                    }
                    try
                    {
                        if (menuFeatureExecutor(req.fid, req.act, req.didx))
                            ranAny = true;
                    }
                    catch { }
                }
                if (ranAny) pendingMenuCatalogPush = true;
            }
            if (ConnectedClientCount > 0 && menuCatalogProvider != null &&
                (pendingMenuCatalogPush || Time.realtimeSinceStartup - lastMenuCatalogPushAt >= 3.5f))
            {
                pendingMenuCatalogPush = false;
                lastMenuCatalogPushAt = Time.realtimeSinceStartup;
                try
                {
                    string catalogJson = menuCatalogProvider();
                    if (!string.IsNullOrEmpty(catalogJson))
                        BroadcastLine(catalogJson + "\n");
                }
                catch { }
            }
            string pendingPath = pendingRememberEnginePath;
            if (!string.IsNullOrEmpty(pendingPath))
            {
                pendingRememberEnginePath = null;
                RememberEnginePath(pendingPath);
            }

            SamplePcMouseDriveFrame();

            if (neckSnapSfxPending)
            {
                neckSnapSfxPending = false;
            }

            if (helloPending && ConnectedClientCount > 0)
            {
                helloPending = false;
                string pName = PhotonNetwork.LocalPlayer != null ? (PhotonNetwork.LocalPlayer.NickName ?? "Player") : "Player";
                string rName = (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null) ? PhotonNetwork.CurrentRoom.Name : "";
                var hello = new HelloOutboundMsg
                {
                    t = "hello",
                    menu = "BananaBotMenu",
                    version = YellowBotPlugin.PluginVersion,
                    player = pName,
                    room = rName
                };
                BroadcastLine(JsonUtility.ToJson(hello) + "\n");
                PushSoundboardConfig();
                if (AutoConnectOnLaunch && !Summoned && !manualDisconnectRequested && !autoSummonedOnce)
                {
                    Summoned = true;
                    summonSeq++;
                    autoSummonedOnce = true;
                    StatusMessage = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null
                        ? $"Auto-connecting {BotCount} BananaBot -> {PhotonNetwork.CurrentRoom.Name}"
                        : "Auto-connected (waiting for room...)";
                    AddLocalLog("Auto-connecting bots on link.");
                }
                string initStateJson = JsonUtility.ToJson(BuildState());
                BroadcastLine($"{{\"t\":\"state\",\"d\":{initStateJson}}}\n");
                RefreshSoundboard();
                RefreshEmotes();
            }

            TickLinkedMenuPresence();

            if (ConnectedClientCount == 0 && AutoConnectOnLaunch && (config == null || config.AutoLaunchBotEngine) && !manualDisconnectRequested && Time.realtimeSinceStartup >= nextAutoLaunchCheckAt)
            {
                nextAutoLaunchCheckAt = Time.realtimeSinceStartup + 10f;
                try { StartHost(); OpenEngineGuiNow(); } catch { }
            }

            if ((!Summoned && EngineJoinedCount <= 0) || ConnectedClientCount == 0) return;

            bool legZeroDelay = (Mode == 120 || EngineMode == 120 || Mode == 137 || EngineMode == 137 || BananaLegsWalkSim.BotLegsModeRequested || ((Mode == 124 || EngineMode == 124) && (NemesisPuppetRide || BananaLegsWalkSim.IsPuppetWalkSimActive || QuestFullBodyTracker.Enabled))) && !CopyMovement && !FreezeBots;
            float fastPushThreshold = (((Mode == 124 || EngineMode == 124) && (NemesisPuppetRide || BananaLegsWalkSim.IsPuppetWalkSimActive)) || Mode == 137 || EngineMode == 137) ? 0.016f : 0.035f;
            if (legZeroDelay && (Time.realtimeSinceStartup - lastFastLegPushAt) >= fastPushThreshold)
            {
                try { PushLegStatePostTick(networkSyncTick: false); } catch { }
            }
            if (Time.realtimeSinceStartup < nextSendTime) return;
            bool highRate = legZeroDelay || anyBotPhysics || physicsProxies.Count > 0 || (CopyMovement && CopyDelaySeconds <= 0.05f) || GrabMode != 0 || Mode == 102 || Mode == 109 || Mode == 121 || Mode == 123 || Mode == 124 || Mode == 137 || RigRecMode != 0;
            int targetHz = config != null ? config.GetBotUpdateRateHz() : 60;
            float streamHz = legZeroDelay
                ? 30f
                : Mathf.Clamp(highRate ? Mathf.Min(60, Mathf.Max(30, targetHz)) : Mathf.Min(30, Mathf.Max(20, targetHz)), 15, 60);
            nextSendTime = Time.realtimeSinceStartup + (1f / streamHz);

            string json = JsonUtility.ToJson(BuildState());
            BroadcastLine($"{{\"t\":\"state\",\"d\":{json}}}\n");
        }

        private float lastSyncLegPushAt = -10f;
        private static float SanF(float v, float fallback = 0f) => (float.IsNaN(v) || float.IsInfinity(v)) ? fallback : v;
        private static Vector3 SanV3(Vector3 v) => new Vector3(SanF(v.x), SanF(v.y), SanF(v.z));
        private static Quaternion SanQ(Quaternion q)
        {
            if (float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w) ||
                float.IsInfinity(q.x) || float.IsInfinity(q.y) || float.IsInfinity(q.z) || float.IsInfinity(q.w))
                return Quaternion.identity;
            float d = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (d < 1e-6f) return Quaternion.identity;
            float inv = 1f / Mathf.Sqrt(d);
            return new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
        }

        internal void PushLegStatePostTick(bool networkSyncTick = false)
        {
            if (ConnectedClientCount == 0 || (!Summoned && EngineJoinedCount <= 0)) return;
            if (!((Mode == 120 || Mode == 124 || Mode == 137 || EngineMode == 120 || EngineMode == 124 || EngineMode == 137 || BananaLegsWalkSim.BotLegsModeRequested) && !CopyMovement && !FreezeBots)) return;
            VRRig rig = VRRig.LocalRig;
            if (rig == null) return;

            bool puppetWs = BananaLegsWalkSim.IsPuppetWalkSimActive;
            float now = Time.realtimeSinceStartup;
            if (networkSyncTick)
            {
                if (now - lastSyncLegPushAt < 0.012f) return;
                lastSyncLegPushAt = now;
            }
            else
            {
                float minPushInterval = ((Mode == 124 && (NemesisPuppetRide || puppetWs)) || Mode == 137) ? 0.014f : 0.030f;
                if (now - lastFastLegPushAt < minPushInterval) return;
            }

            Vector3 pos;
            if (puppetWs)
                pos = BananaLegsWalkSim.PuppetWalkSimPos;
            else if (Mode == 124 && NemesisPuppetRide && BananaLegsWalkSim.HasLivePuppetPose)
                pos = BananaLegsWalkSim.LivePuppetBodyPos;
            else if (Mode == 124 && NemesisPuppetRide)
                pos = BananaLegsWalkSim.GetPuppetPilotPosition();
            else
                pos = rig.transform.position;
            Vector3 fwd;
            if (puppetWs)
            {
                fwd = BananaLegsWalkSim.PuppetWalkSimForward;
            }
            else if (Mode == 124 && NemesisPuppetRide && BananaLegsWalkSim.HasLivePuppetPose)
            {
                fwd = Vector3.ProjectOnPlane(BananaLegsWalkSim.LivePuppetBodyRot * Vector3.forward, Vector3.up);
                fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            }
            else
            {
                fwd = BananaLegsWalkSim.GetWalkSimForward(rig);
            }

            Vector3 vel;
            if (puppetWs)
            {
                vel = BananaLegsWalkSim.CurrentVelocity;
            }
            else if (Mode == 124 && NemesisPuppetRide && QuestFullBodyTracker.IsVrChatLocomotionActive)
            {
                Vector3 vh = QuestFullBodyTracker.VrChatHorizVelocity;
                vel = new Vector3(vh.x, 0f, vh.z);
            }
            else if (Mode == 124 && NemesisPuppetRide && QuestFullBodyTracker.Enabled)
            {
                vel = Vector3.zero;
            }
            else if (BananaLegsWalkSim.WalkSimLegsEnabled)
            {
                vel = BananaLegsWalkSim.CurrentVelocity;
            }
            else
            {
                float dt = now - lastFastLegSampleTime;
                if (hasLastFastLegSample && dt >= 0.002f && dt <= 0.25f)
                {
                    vel = (pos - lastFastLegSamplePos) / dt;
                    if (vel.sqrMagnitude > 25f * 25f) vel = vel.normalized * 25f;
                }
                else
                {
                    vel = GTPlayer.Instance != null ? GTPlayer.Instance.RigidbodyVelocity : Vector3.zero;
                }
            }
            lastFastLegSamplePos = pos;
            lastFastLegSampleTime = now;
            lastFastLegPushAt = now;
            hasLastFastLegSample = true;

            bool hasGy = BananaLegsWalkSim.TryGetWalkSimGroundY(out float gy);
            Vector3 sd = BananaLegsWalkSim.CurrentSlideDir;
            Quaternion bRot = puppetWs
                ? Quaternion.Euler(0f, BananaLegsWalkSim.PuppetWalkSimYaw, 0f)
                : (BananaLegsWalkSim.HasLocalEmoteRigRot
                    ? BananaLegsWalkSim.LocalEmoteBodyRot
                    : ((Mode == 124 && NemesisPuppetRide && BananaLegsWalkSim.HasLivePuppetPose)
                        ? BananaLegsWalkSim.LivePuppetBodyRot
                        : rig.transform.rotation));
            bool hasIk = BananaLegsWalkSim.TryGetForwardKneeIkData(out Quaternion ikBodyInit, out Vector3 ikElbowL, out Vector3 ikElbowR);
            bool hasHoldWeld = BananaLegsWalkSim.TryGetNativeHoldWeld(out int holdViewId, out Vector3 holdOff) && !QuestFullBodyTracker.IsTrackingActive;
            pos = SanV3(pos);
            fwd = SanV3(fwd);
            vel = SanV3(vel);
            bRot = SanQ(bRot);
            sd = SanV3(sd);
            gy = SanF(gy);
            ikBodyInit = SanQ(ikBodyInit);
            ikElbowL = SanV3(ikElbowL);
            ikElbowR = SanV3(ikElbowR);
            holdOff = SanV3(holdOff);
            string line = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{{\"t\":\"lp\",\"px\":{0:F4},\"py\":{1:F4},\"pz\":{2:F4},\"fx\":{3:F4},\"fz\":{4:F4},\"vx\":{5:F3},\"vy\":{6:F3},\"vz\":{7:F3},\"hv\":1,\"gy\":{8:F4},\"hg\":{9},\"ws\":{10},\"wp\":{11:F4},\"wsp\":{12:F3},\"wpi\":{13:F2},\"sdx\":{14:F4},\"sdz\":{15:F4},\"sl\":{16},\"rx\":{17:F4},\"ry\":{18:F4},\"rz\":{19:F4},\"rw\":{20:F4},\"hr\":1,\"sy\":{21},\"hx\":{22:F1},\"hy\":{23:F1},\"hz\":{24:F1},\"hik\":{25},\"bix\":{26:F4},\"biy\":{27:F4},\"biz\":{28:F4},\"biw\":{29:F4},\"elx\":{30:F4},\"ely\":{31:F4},\"elz\":{32:F4},\"erx\":{33:F4},\"ery\":{34:F4},\"erz\":{35:F4},\"nhw\":{36},\"nhv\":{37},\"nhx\":{38:F4},\"nhy\":{39:F4},\"nhz\":{40:F4},\"wg\":{41},\"whg\":{42},\"wfp\":{43:F1},\"wfr\":{44:F1},\"dx\":{45:F3},\"dz\":{46:F3},\"tg\":{47:F3},\"kb\":{48:F3},\"pr\":{49},\"pws\":{50}",
                pos.x, pos.y, pos.z,
                fwd.x, fwd.z,
                vel.x, vel.y, vel.z,
                hasGy ? gy : 0f, hasGy ? 1 : 0,
                BananaLegsWalkSim.CurrentAnimState,
                BananaLegsWalkSim.CurrentWalkPhase,
                BananaLegsWalkSim.CurrentHorizSpeedNorm,
                BananaLegsWalkSim.CurrentBodyPitchDeg,
                sd.x, sd.z,
                BananaLegsWalkSim.CurrentSlideLeftLead ? 1 : 0,
                bRot.x, bRot.y, bRot.z, bRot.w,
                networkSyncTick ? 1 : 0,
                BananaLegsWalkSim.LegHeadRotX, BananaLegsWalkSim.LegHeadRotY, BananaLegsWalkSim.LegHeadRotZ,
                hasIk ? 1 : 0,
                ikBodyInit.x, ikBodyInit.y, ikBodyInit.z, ikBodyInit.w,
                ikElbowL.x, ikElbowL.y, ikElbowL.z,
                ikElbowR.x, ikElbowR.y, ikElbowR.z,
                hasHoldWeld ? 1 : 0,
                holdViewId,
                holdOff.x, holdOff.y, holdOff.z,
                BananaLegsWalkSim.CurrentGesture,
                BananaLegsWalkSim.CurrentHeadGesture,
                BananaLegsWalkSim.CurrentFlipPitchDeg,
                BananaLegsWalkSim.CurrentFlipRollDeg,
                BananaLegsWalkSim.CurrentMoveDirX,
                BananaLegsWalkSim.CurrentMoveDirZ,
                BananaLegsWalkSim.LegTorsoGap,
                BananaLegsWalkSim.LegKneeBend,
                NemesisPuppetRide ? 1 : 0,
                puppetWs ? 1 : 0);
            line += PuppetMechMode ? ",\"pm\":1" : ",\"pm\":0";
            if (BananaLegsWalkSim.HasSpiderSurfaceData &&
                BananaLegsWalkSim.CurrentAnimState == BananaLegsWalkSim.WalkSimAnimState.Spider)
            {
                Quaternion su = SanQ(BananaLegsWalkSim.SpiderUpperBodyRot);
                Quaternion sl = SanQ(BananaLegsWalkSim.SpiderLowerBodyRot);
                Vector3 sn = SanV3(BananaLegsWalkSim.SpiderSurfNormal);
                Vector3 sbn = SanV3(BananaLegsWalkSim.SpiderBackNormal);
                Vector3 fl = SanV3(BananaLegsWalkSim.SpiderWorldFL);
                Vector3 fr = SanV3(BananaLegsWalkSim.SpiderWorldFR);
                Vector3 bl = SanV3(BananaLegsWalkSim.SpiderWorldBL);
                Vector3 br = SanV3(BananaLegsWalkSim.SpiderWorldBR);
                Vector3 nfl = SanV3(BananaLegsWalkSim.SpiderNormFL);
                Vector3 nfr = SanV3(BananaLegsWalkSim.SpiderNormFR);
                Vector3 nbl = SanV3(BananaLegsWalkSim.SpiderNormBL);
                Vector3 nbr = SanV3(BananaLegsWalkSim.SpiderNormBR);
                line += string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    ",\"hs\":1,\"sux\":{0:F4},\"suy\":{1:F4},\"suz\":{2:F4},\"suw\":{3:F4},\"slx\":{4:F4},\"sly\":{5:F4},\"slz\":{6:F4},\"slw\":{7:F4},\"snx\":{8:F3},\"sny\":{9:F3},\"snz\":{10:F3},\"sbnx\":{11:F3},\"sbny\":{12:F3},\"sbnz\":{13:F3},\"sflx\":{14:F3},\"sfly\":{15:F3},\"sflz\":{16:F3},\"sfrx\":{17:F3},\"sfry\":{18:F3},\"sfrz\":{19:F3},\"sblx\":{20:F3},\"sbly\":{21:F3},\"sblz\":{22:F3},\"sbrx\":{23:F3},\"sbry\":{24:F3},\"sbrz\":{25:F3},\"snflx\":{26:F3},\"snfly\":{27:F3},\"snflz\":{28:F3},\"snfrx\":{29:F3},\"snfry\":{30:F3},\"snfrz\":{31:F3},\"snblx\":{32:F3},\"snbly\":{33:F3},\"snblz\":{34:F3},\"snbrx\":{35:F3},\"snbry\":{36:F3},\"snbrz\":{37:F3},\"sk\":{38},\"skl\":{39},\"skf\":{40}",
                    su.x, su.y, su.z, su.w,
                    sl.x, sl.y, sl.z, sl.w,
                    sn.x, sn.y, sn.z,
                    sbn.x, sbn.y, sbn.z,
                    fl.x, fl.y, fl.z,
                    fr.x, fr.y, fr.z,
                    bl.x, bl.y, bl.z,
                    br.x, br.y, br.z,
                    nfl.x, nfl.y, nfl.z,
                    nfr.x, nfr.y, nfr.z,
                    nbl.x, nbl.y, nbl.z,
                    nbr.x, nbr.y, nbr.z,
                    BananaLegsWalkSim.SpiderSkitterSfxEnabled ? BananaLegsWalkSim.SpiderSkitterSeq : 0,
                    BananaLegsWalkSim.SpiderSkitterIsLeft ? 1 : 0,
                    BananaLegsWalkSim.SpiderSkitterIsFront ? 1 : 0);
            }
            else
            {
                line += string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    ",\"hs\":0,\"sk\":{0},\"skl\":{1},\"skf\":{2}",
                    (BananaLegsWalkSim.SpiderSkitterSfxEnabled && BananaLegsWalkSim.CurrentAnimState == BananaLegsWalkSim.WalkSimAnimState.Spider) ? BananaLegsWalkSim.SpiderSkitterSeq : 0,
                    BananaLegsWalkSim.SpiderSkitterIsLeft ? 1 : 0,
                    BananaLegsWalkSim.SpiderSkitterIsFront ? 1 : 0);
            }
            if (!puppetWs && QuestFullBodyTracker.IsTrackingActive &&
                BananaLegsWalkSim.CurrentAnimState != BananaLegsWalkSim.WalkSimAnimState.Spider)
            {
                Vector3 hp = SanV3(QuestFullBodyTracker.WorldHipPos);
                Quaternion hr = SanQ(QuestFullBodyTracker.WorldHipRot);
                Vector3 flp = SanV3(QuestFullBodyTracker.WorldLeftFootPos);
                Vector3 flf = SanV3(QuestFullBodyTracker.WorldLeftFootFwd);
                Vector3 flu = SanV3(QuestFullBodyTracker.WorldLeftFootUp);
                Vector3 frp = SanV3(QuestFullBodyTracker.WorldRightFootPos);
                Vector3 frf = SanV3(QuestFullBodyTracker.WorldRightFootFwd);
                Vector3 fru = SanV3(QuestFullBodyTracker.WorldRightFootUp);
                bool fhk = QuestFullBodyTracker.HasKnees;
                line += string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    ",\"fbt\":1,\"fhpx\":{0:F3},\"fhpy\":{1:F3},\"fhpz\":{2:F3},\"fhrx\":{3:F4},\"fhry\":{4:F4},\"fhrz\":{5:F4},\"fhrw\":{6:F4},\"flpx\":{7:F3},\"flpy\":{8:F3},\"flpz\":{9:F3},\"flfx\":{10:F3},\"flfy\":{11:F3},\"flfz\":{12:F3},\"flux\":{13:F3},\"fluy\":{14:F3},\"fluz\":{15:F3},\"frpx\":{16:F3},\"frpy\":{17:F3},\"frpz\":{18:F3},\"frfx\":{19:F3},\"frfy\":{20:F3},\"frfz\":{21:F3},\"frux\":{22:F3},\"fruy\":{23:F3},\"fruz\":{24:F3},\"fhk\":{25}",
                    hp.x, hp.y, hp.z,
                    hr.x, hr.y, hr.z, hr.w,
                    flp.x, flp.y, flp.z,
                    flf.x, flf.y, flf.z,
                    flu.x, flu.y, flu.z,
                    frp.x, frp.y, frp.z,
                    frf.x, frf.y, frf.z,
                    fru.x, fru.y, fru.z,
                    fhk ? 1 : 0);
                if (fhk)
                {
                    Vector3 lkn = SanV3(QuestFullBodyTracker.WorldLeftKneePos);
                    Vector3 rkn = SanV3(QuestFullBodyTracker.WorldRightKneePos);
                    line += string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        ",\"flkx\":{0:F3},\"flky\":{1:F3},\"flkz\":{2:F3},\"frkx\":{3:F3},\"frky\":{4:F3},\"frkz\":{5:F3}",
                        lkn.x, lkn.y, lkn.z,
                        rkn.x, rkn.y, rkn.z);
                }
                if (QuestFullBodyTracker.HasShKneePoles)
                {
                    Vector3 slk = SanV3(QuestFullBodyTracker.ShKneePoleBotL);
                    Vector3 srk = SanV3(QuestFullBodyTracker.ShKneePoleBotR);
                    line += string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        ",\"fhs\":1,\"fslx\":{0:F4},\"fsly\":{1:F4},\"fslz\":{2:F4},\"fsrx\":{3:F4},\"fsry\":{4:F4},\"fsrz\":{5:F4}",
                        slk.x, slk.y, slk.z,
                        srk.x, srk.y, srk.z);
                }
                else
                {
                    line += ",\"fhs\":0";
                }
            }
            else
            {
                line += ",\"fbt\":0";
            }
            if (!puppetWs && Mode == 124 && NemesisPuppetRide && BananaLegsWalkSim.HasLivePuppetPose)
            {
                Quaternion uhr = SanQ(BananaLegsWalkSim.LivePuppetHeadLocalRot);
                Vector3 ulp = SanV3(BananaLegsWalkSim.LivePuppetLHandLocalPos);
                Quaternion ulr = SanQ(BananaLegsWalkSim.LivePuppetLHandLocalRot);
                Vector3 urp = SanV3(BananaLegsWalkSim.LivePuppetRHandLocalPos);
                Quaternion urr = SanQ(BananaLegsWalkSim.LivePuppetRHandLocalRot);
                line += string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    ",\"up\":1,\"uhx\":{0:F4},\"uhy\":{1:F4},\"uhz\":{2:F4},\"uhw\":{3:F4},\"ulpx\":{4:F3},\"ulpy\":{5:F3},\"ulpz\":{6:F3},\"ulrx\":{7:F4},\"ulry\":{8:F4},\"ulrz\":{9:F4},\"ulrw\":{10:F4},\"urpx\":{11:F3},\"urpy\":{12:F3},\"urpz\":{13:F3},\"urrx\":{14:F4},\"urry\":{15:F4},\"urrz\":{16:F4},\"urrw\":{17:F4},\"uhp\":{18}",
                    uhr.x, uhr.y, uhr.z, uhr.w,
                    ulp.x, ulp.y, ulp.z,
                    ulr.x, ulr.y, ulr.z, ulr.w,
                    urp.x, urp.y, urp.z,
                    urr.x, urr.y, urr.z, urr.w,
                    BananaLegsWalkSim.LivePuppetHandPos) + "}\n";
            }
            else
            {
                line += ",\"up\":0}\n";
            }

            EnsureSendThreadStarted();
            byte[] payload = Encoding.UTF8.GetBytes(line);
            if (networkSyncTick)
                Interlocked.Exchange(ref latestSyncLegPacket, payload);
            else
                Interlocked.Exchange(ref latestFastLegPacket, payload);
            sendSignal.Set();
        }

        private void TickLinkedMenuPresence()
        {
            if (ConnectedClientCount == 0) return;
            float now = Time.realtimeSinceStartup;
            if (!presencePushImmediate && now < nextPresencePushAt - 1.5f) return;

            bool inRoom = false;
            string roomCode = "";
            string roomHash = "";
            string region = "";
            int playerCount = 0;
            int maxPlayers = 0;
            bool isPublic = false;
            string gameMode = "";
            bool isMaster = false;
            int botCount = 0;
            int modCount = 0;
            int pingMs = 0;
            string displayName = "Gorilla";
            string role = "user";
            bool isAdmin = false;
            string menuVer = BananaConsole.MenuVersion;
            string clientId = BananaConsole.ClientInstanceId;

            try
            {
                if (PhotonNetwork.LocalPlayer != null && !string.IsNullOrWhiteSpace(PhotonNetwork.LocalPlayer.NickName))
                {
                    displayName = PhotonNetwork.LocalPlayer.NickName.Trim();
                    if (displayName.Length > 24) displayName = displayName.Substring(0, 24);
                }
                else if (!string.IsNullOrWhiteSpace(PhotonNetwork.NickName))
                {
                    displayName = PhotonNetwork.NickName.Trim();
                    if (displayName.Length > 24) displayName = displayName.Substring(0, 24);
                }

                var console = BananaConsole.Instance;
                if (console != null)
                {
                    role = console.GetLocalRoleKeyPublic() ?? "user";
                    isAdmin = BananaConsole.IsLocalAdmin;
                    modCount = BananaConsole.MenuUsers != null ? BananaConsole.MenuUsers.Count : 0;
                }
                else
                {
                    isAdmin = BananaConsole.IsLocalAdmin;
                    role = isAdmin ? "admin" : "user";
                }

                inRoom = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null;
                if (inRoom)
                {
                    var room = PhotonNetwork.CurrentRoom;
                    string rawName = room.Name ?? "";
                    roomCode = rawName.Trim().ToUpperInvariant();
                    if (roomCode.Length > 24) roomCode = roomCode.Substring(0, 24);
                    if (!string.IsNullOrEmpty(rawName))
                        roomHash = Mathf.Abs(rawName.GetHashCode()).ToString("X8");
                    string rawReg = PhotonNetwork.CloudRegion ?? "";
                    region = NormalizeRegion(rawReg).Trim().ToLowerInvariant();
                    playerCount = room.PlayerCount;
                    maxPlayers = room.MaxPlayers > 0 ? room.MaxPlayers : 10;
                    isPublic = room.IsVisible;
                    isMaster = PhotonNetwork.IsMasterClient;
                    pingMs = Math.Max(0, PhotonNetwork.GetPing());
                    if (room.CustomProperties != null && room.CustomProperties.TryGetValue("gameMode", out object gmObj) && gmObj != null)
                    {
                        string rawGm = gmObj.ToString().Trim();
                        if (rawGm.Length > 48) rawGm = rawGm.Substring(0, 48);
                        gameMode = rawGm;
                    }
                    botCount = Math.Max(0, EngineJoinedCount);
                }
            }
            catch { }

            string sig = $"{(inRoom ? 1 : 0)}|{roomCode}|{playerCount}|{maxPlayers}|{(isPublic ? 1 : 0)}|{gameMode}|{(isMaster ? 1 : 0)}|{botCount}|{modCount}|{displayName}|{region}|{role}";
            if (!presencePushImmediate && sig == lastPresencePushSig && now < nextPresencePushAt)
                return;

            presencePushImmediate = false;
            lastPresencePushSig = sig;
            nextPresencePushAt = now + 2.0f;

            var msg = new MenuPresenceOutboundMsg
            {
                t = "menu_presence",
                clientId = clientId,
                displayName = displayName,
                role = role,
                isAdmin = isAdmin,
                inRoom = inRoom,
                roomCode = roomCode,
                roomHash = roomHash,
                region = region,
                playerCount = playerCount,
                maxPlayers = maxPlayers,
                isPublic = isPublic,
                gameMode = gameMode,
                isMaster = isMaster,
                botCount = botCount,
                modCount = modCount,
                pingMs = pingMs,
                menuVersion = menuVer
            };
            BroadcastLine(JsonUtility.ToJson(msg) + "\n");
        }

        private void EnsureSendThreadStarted()
        {
            if (sendThread != null) return;
            sendThreadStop = false;
            sendThread = new Thread(SendLoop) { IsBackground = true, Name = "YBM_BridgeSend" };
            sendThread.Start();
        }

        private readonly List<TcpClient> sendClientsScratch = new List<TcpClient>(4);
        private int sendFairTick;
        private void SendLoop()
        {
            while (!sendThreadStop)
            {
                byte[] data = null;
                // Alternate priority so high-rate leg packets never starve state/command messages
                if ((sendFairTick++ & 3) == 3)
                {
                    lock (sendQueueLock)
                    {
                        if (sendQueue.Count > 0)
                            data = sendQueue.Dequeue();
                    }
                }
                if (data == null)
                {
                    data = Interlocked.Exchange(ref latestSyncLegPacket, null)
                        ?? Interlocked.Exchange(ref latestFastLegPacket, null);
                }
                if (data == null)
                {
                    lock (sendQueueLock)
                    {
                        if (sendQueue.Count > 0)
                            data = sendQueue.Dequeue();
                    }
                }
                if (data == null)
                {
                    sendSignal.WaitOne(120);
                    continue;
                }
                sendClientsScratch.Clear();
                lock (clients)
                {
                    for (int i = 0; i < clients.Count; i++)
                        sendClientsScratch.Add(clients[i]);
                }
                for (int i = 0; i < sendClientsScratch.Count; i++)
                {
                    var tcp = sendClientsScratch[i];
                    try
                    {
                        if (!tcp.Connected) throw new IOException("Closed");
                        tcp.NoDelay = true;
                        tcp.SendTimeout = 50;
                        tcp.GetStream().Write(data, 0, data.Length);
                    }
                    catch
                    {
                        try { tcp.Close(); } catch { }
                        lock (clients) { clients.Remove(tcp); }
                    }
                }
            }
        }

        private void BroadcastLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (ConnectedClientCount == 0) return;
            EnsureSendThreadStarted();
            byte[] data = Encoding.UTF8.GetBytes(line);
            bool isStateMsg = line.StartsWith("{\"t\":\"state\"", StringComparison.Ordinal);
            lock (sendQueueLock)
            {
                // Drop stale state snapshots if queue builds up so TCP backpressure never stalls Unity main thread
                if (isStateMsg && sendQueue.Count >= 2)
                {
                    while (sendQueue.Count >= 2) sendQueue.Dequeue();
                }
                sendQueue.Enqueue(data);
            }
            sendSignal.Set();
        }

        private StatePayload BuildState()
        {
            Transform head = GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null
                ? GorillaTagger.Instance.headCollider.transform
                : (Camera.main != null ? Camera.main.transform : null);

            Vector3 forward = head != null ? head.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            else forward.Normalize();

            string room = "MOD";
            string regionName = null;
            bool hold = false;

            if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
            {
                room = PhotonNetwork.CurrentRoom.Name;
                regionName = NormalizeRegion(PhotonNetwork.CloudRegion);
                lastRoom = room;
                lastRegion = regionName;
            }
            else
            {
                lastRoom = null;
                lastRegion = null;
                hold = true;
            }

            VRRig rig = VRRig.LocalRig ?? (GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null);
            bool poseValid = rig != null;
            bool usePuppetWs = BananaLegsWalkSim.IsPuppetWalkSimActive;
            bool useLivePuppet = !usePuppetWs && Mode == 124 && NemesisPuppetRide && BananaLegsWalkSim.HasLivePuppetPose;
            Vector3 bodyPos = usePuppetWs
                ? BananaLegsWalkSim.PuppetWalkSimPos
                : (useLivePuppet
                    ? BananaLegsWalkSim.LivePuppetBodyPos
                    : ((Mode == 124 && NemesisPuppetRide)
                        ? BananaLegsWalkSim.GetPuppetPilotPosition()
                        : (rig != null ? rig.transform.position : (head != null ? head.position - Vector3.up * 0.15f : Vector3.zero))));
            Quaternion bodyRot = usePuppetWs
                ? Quaternion.Euler(0f, BananaLegsWalkSim.PuppetWalkSimYaw, 0f)
                : (useLivePuppet
                    ? BananaLegsWalkSim.LivePuppetBodyRot
                    : (rig != null ? rig.transform.rotation : Quaternion.identity));
            Quaternion invBodyRot = Quaternion.Inverse(bodyRot);

            Quaternion ReadRigLocalRot(Transform rigTf, Transform targetTf)
            {
                if (rigTf == null || targetTf == null) return Quaternion.identity;
                return targetTf.parent == rigTf ? targetTf.localRotation : (invBodyRot * targetTf.rotation);
            }
            Vector3 ReadRigLocalPos(Transform rigTf, Transform targetTf, Vector3 fallback)
            {
                if (rigTf == null || targetTf == null) return fallback;
                return targetTf.parent == rigTf ? targetTf.localPosition : rigTf.InverseTransformPoint(targetTf.position);
            }

            Transform rigRoot = rig != null ? rig.transform : null;
            Quaternion headRot = useLivePuppet
                ? BananaLegsWalkSim.LivePuppetHeadLocalRot
                : ReadRigLocalRot(rigRoot, rig != null && rig.head != null ? rig.head.rigTarget : null);
            Vector3 lHandPos = useLivePuppet
                ? BananaLegsWalkSim.LivePuppetLHandLocalPos
                : ReadRigLocalPos(rigRoot, rig != null && rig.leftHand != null ? rig.leftHand.rigTarget : null, new Vector3(-0.18f, 0.9f, 0.15f));
            Quaternion lHandRot = useLivePuppet
                ? BananaLegsWalkSim.LivePuppetLHandLocalRot
                : ReadRigLocalRot(rigRoot, rig != null && rig.leftHand != null ? rig.leftHand.rigTarget : null);
            Vector3 rHandPos = useLivePuppet
                ? BananaLegsWalkSim.LivePuppetRHandLocalPos
                : ReadRigLocalPos(rigRoot, rig != null && rig.rightHand != null ? rig.rightHand.rigTarget : null, new Vector3(0.18f, 0.9f, 0.15f));
            Quaternion rHandRot = useLivePuppet
                ? BananaLegsWalkSim.LivePuppetRHandLocalRot
                : ReadRigLocalRot(rigRoot, rig != null && rig.rightHand != null ? rig.rightHand.rigTarget : null);

            int resolvedActor = 0;
            bool resolvedAuto = false;
            if (TargetMode == 0)
            {
                resolvedActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                resolvedAuto = resolvedActor <= 0;
            }
            else if (TargetMode == 1)
            {
                resolvedAuto = true;
            }
            else
            {
                resolvedActor = TargetActor;
                resolvedAuto = resolvedActor <= 0;
            }

            int targetHz = config != null ? config.GetBotUpdateRateHz() : 60;
            int rate = Mathf.Clamp(((Mode == 120 && !CopyMovement && !FreezeBots) || (Mode == 124 && (QuestFullBodyTracker.Enabled || usePuppetWs) && !CopyMovement && !FreezeBots) || (CopyMovement && CopyDelaySeconds <= 0.01f)) ? Mathf.Max(90, targetHz) : targetHz, 5, 144);

            Color botRgb = CustomBotColor;
            Color myFur = CustomBotColor;
            bool hasMyFur = false;
            if (rig != null)
            {
                try { myFur = rig.playerColor; hasMyFur = true; } catch { }
            }
            if (ColorMode == 1 && hasMyFur)
            {
                botRgb = myFur;
            }

            float liveMic = 0f;
            if (VisualizerEnabled && rig != null)
            {
                try
                {
                    var loud = rig.GetComponent<GorillaSpeakerLoudness>();
                    if (loud != null) liveMic = Mathf.Clamp(loud.Loudness * 3f, 0f, 1.5f);
                }
                catch { }
            }

            Transform vrL = GorillaTagger.Instance != null ? GorillaTagger.Instance.leftHandTransform : null;
            Transform vrR = GorillaTagger.Instance != null ? GorillaTagger.Instance.rightHandTransform : null;
            var poller = ControllerInputPoller.instance;
            bool vrHandsValid = vrL != null && vrR != null;
            bool vrLGrab = poller != null && poller.leftGrab && !suppressLeftGrab;
            bool vrRGrab = poller != null && poller.rightGrab && !suppressRightGrab;
            Vector3 vrLPos = vrL != null ? vrL.position : Vector3.zero;
            Quaternion vrLRot = vrL != null ? vrL.rotation : Quaternion.identity;
            Vector3 vrRPos = vrR != null ? vrR.position : Vector3.zero;
            Quaternion vrRRot = vrR != null ? vrR.rotation : Quaternion.identity;

            ComputeMapCollisions(
                bodyPos,
                out float playerFloorY,
                out float playerSurfaceY,
                out bool hasPlayerFloor,
                out float[] slotFloorY,
                out float[] slotSurfaceY,
                out Vector3[] slotColPos,
                out Vector3[] slotColNorm,
                out Vector3[] slotGroundNorm);
            lastPlayerBodyPos = bodyPos;
            hasLastPlayerBodyPos = true;
            if (hasPlayerFloor) lastPlayerSurfaceY = playerSurfaceY;
            SyncPhysicsProxies(bodyPos, playerSurfaceY);
            ExportPhysicsProxyArrays(
                out int[] slotPhysEpoch,
                out Vector3[] slotPhysPos,
                out Quaternion[] slotPhysRot,
                out Vector3[] slotPhysVel,
                out int[] slotPhysSettled);
            ComputeAiNavPathfinding(
                bodyPos,
                playerSurfaceY,
                out Vector3[] slotNavDir,
                out Vector3[] slotNavLookPos);
            ComputeWallClingTargets(
                out Vector3[] slotWallPos,
                out Vector3[] slotWallNormal);
            ReadDriveJoystick(head, out float jMx, out float jMy, out float jMud, out float jTurnX, out float jYawDeg);

            bool hasLegIk = BananaLegsWalkSim.TryGetForwardKneeIkData(out Quaternion legIkBodyInit, out Vector3 legIkEL, out Vector3 legIkER);
            return new StatePayload
            {
                pos = bodyPos,
                forward = forward,
                mode = Mode,
                radius = Radius,
                orbitSpeed = OrbitSpeed,
                walkSpeed = WalkSpeed,
                room = room,
                regionName = regionName,
                zoneName = CurrentZoneName(),
                botCount = BotCount,
                region = 0,
                nickname = SanitizeNicknameForGorillaTag(Nickname),
                emote = ActiveEmote,
                emoteSeq = EmoteSeq,
                localPlayerEmote = LocalPlayerEmote && !ShouldSuppressLocalPlayerEmote(ActiveEmote),
                hasConcertAnchor = ConcertAnchorActive,
                concertAnchorPos = ConcertAnchorPos,
                concertAnchorYaw = ConcertAnchorYaw,
                concertAnchorGroundY = ConcertAnchorGroundY,
                concertAnchorSeq = ConcertAnchorSeq,
                leggedEmotesAtSpawn = LeggedEmotesAnchorAtSpawn,
                leggedPunchable = LeggedPunchable,
                puppetMech = PuppetMechMode,
                emoteVolume = Mathf.Clamp(EmoteVolume, 1, 10),
                micVolume = 10,
                visualizer = VisualizerMode > 0 ? VisualizerMode : (VisualizerEnabled ? 1 : 0),
                visualizerStrength = VisualizerStrength,
                micLevel = liveMic,
                serializationRate = rate,
                myPing = PhotonNetwork.GetPing(),
                myFps = Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)),
                myTargetFps = Mathf.Max(90, targetHz),
                grab = GrabMode,
                grabPos = GrabPos,
                copyMovement = CopyMovement,
                tpSeq = tpSeq,
                summonSeq = summonSeq,
                slotTargets = BuildSlotArray(),
                slotRotations = BuildSlotRotationsArray(),
                slotOverrides = BuildSlotOverrideArray(),
                config = BuildEngineConfig(),
                hold = hold,
                joinOnly = true,
                poseValid = poseValid,
                bodyPos = bodyPos,
                bodyRot = bodyRot,
                headRot = headRot,
                lHandPos = lHandPos,
                lHandRot = lHandRot,
                rHandPos = rHandPos,
                rHandRot = rHandRot,
                colorR = botRgb.r,
                colorG = botRgb.g,
                colorB = botRgb.b,
                myColorR = myFur.r,
                myColorG = myFur.g,
                myColorB = myFur.b,
                hasMyColor = hasMyFur,
                colorMode = ColorMode == 0 ? 1 : (ColorMode >= 4 ? ColorMode + 1 : ColorMode),
                refreshSeq = refreshSeq,
                colorRpcIndex = GetColorRpcIndex(),
                targetActor = resolvedActor,
                targetAuto = resolvedAuto,
                orbitYOffset = OrbitYOffset,
                orbitStyle = OrbitStyle,
                formationControlMode = FormationControlMode,
                followSpacing = Mathf.Clamp(FollowSpacing, 0.35f, 1.50f),
                formationColorTheme = FormationColorTheme,
                orbitAutoDance = OrbitAutoDance,
                copyDelaySeconds = CopyDelaySeconds,
                copyStepSeconds = CopyStepSeconds,
                copyStagger = CopyStagger,
                botCopyDelays = BuildMirrorDelaysArray(),
                emoteSpeed = Mathf.Clamp(EmoteSpeed, 0.25f, 3.0f),
                emoteAudio = EmoteAudio,
                freezeBots = FreezeBots,
                grabBots = GrabBots,
                grabHands = GrabHands,
                grabHead = GrabHead,
                allowOthersGrab = AllowOthersGrab,
                throwPhysics = ThrowPhysics,
                throwStrength = ThrowStrength,
                punchStrength = Mathf.Clamp(PunchStrength, 0.5f, 10.0f),
                gravityEnabled = GravityEnabled,
                gravityScale = GravityScale,
                autoFloorY = !hasPlayerFloor,
                floorY = playerFloorY,
                bodyPoseMode = BodyPoseMode,
                bodySpinSpeed = BodySpinSpeed,
                headPoseMode = HeadPoseMode,
                headPitch = HeadPitch,
                headYaw = HeadYaw,
                headRoll = HeadRoll,
                headSpinSpeed = HeadSpinSpeed,
                poseResetSeq = poseResetSeq,
                rigPosePreset = RigPosePreset,
                handGesture = HandGesture,
                owlStareMode = OwlStareMode,
                starePoint = StarePoint,
                rigFxMode = RigFxMode,
                flipSeq = flipSeq,
                flipStyle = FlipStyle,
                rigRecMode = RigRecMode,
                rigRecSeq = rigRecSeq,
                rigRecStagger = RigRecStagger,
                copyTargetName = CopyTargetName,
                rainbowSpeed = RainbowSpeed,
                joyMoveX = jMx,
                joyMoveY = jMy,
                joyUpDown = jMud,
                joyTurnX = jTurnX,
                joyYawDeg = jYawDeg,
                vrHandsValid = vrHandsValid,
                localActorNr = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0,
                vrLeftGrab = vrLGrab,
                vrRightGrab = vrRGrab,
                vrLHandPos = vrLPos,
                vrLHandRot = vrLRot,
                vrRHandPos = vrRPos,
                vrRHandRot = vrRRot,
                vrLIndex = SampleVrFingerCurl(true, 0),
                vrLGrip = SampleVrFingerCurl(true, 1),
                vrLThumb = SampleVrFingerCurl(true, 2),
                vrRIndex = SampleVrFingerCurl(false, 0),
                vrRGrip = SampleVrFingerCurl(false, 1),
                vrRThumb = SampleVrFingerCurl(false, 2),
                giantHandSide = GiantHandSide,
                giantHandScale = GiantHandScale,
                giantHandHeight = GiantHandHeight,
                beeStyle = Mathf.Clamp(BeeStyle, 0, BeeStyleLabels.Length - 1),
                beeTeleportDelay = BeeTeleportDelayValues[Mathf.Clamp(BeeTeleportDelayIdx, 0, BeeTeleportDelayValues.Length - 1)],
                beeTeleportHeight = BeeTeleportHeightValues[Mathf.Clamp(BeeTeleportHeightIdx, 0, BeeTeleportHeightValues.Length - 1)],
                beeSyncAll = BeeSyncAll,
                beeIncludeMe = BeeIncludeMe,
                ghostBlinkSpeed = GhostBlinkSpeedValues[Mathf.Clamp(GhostBlinkSpeedIdx, 0, GhostBlinkSpeedValues.Length - 1)],
                scannedSizeMask = BananaConsole.IsLocalBetaUser && BotScannedSizeEnabled ? GetActiveScannedSizeMask() : 0,
                botScaleOrchestraMode = BananaConsole.IsLocalOwnerAdmin ? BotScaleOrchestraMode : 0,
                localNativeSize = BananaConsole.IsLocalOwnerAdmin ? Mathf.Clamp(LocalNativeSize, 0.10f, 10.0f) : 1.0f,
                botCustomModKeys = GetBotSyncedModKeys(),
                botPlatformTag = GetBotSyncedPlatformTag(),
                botCustomPropsSeq = botCustomPropsSeq,
                botCustomStatsEnabled = BotCustomStatsSync && (CustomFpsEnabled || CustomTargetFpsEnabled || CustomPingEnabled),
                botCustomFps = CustomFpsValue,
                botCustomTargetFps = CustomTargetFpsValue,
                botCustomPing = CustomPingValue,
                botSpazStats = BotCustomStatsSync && SpazStatsEnabled,
                slotFloorY = slotFloorY,
                slotSurfaceY = slotSurfaceY,
                slotCollidedPos = slotColPos,
                slotCollidedNormal = slotColNorm,
                slotGroundNormal = slotGroundNorm,
                slotPhysEpoch = slotPhysEpoch,
                slotPhysPos = slotPhysPos,
                slotPhysRot = slotPhysRot,
                slotPhysVel = slotPhysVel,
                slotPhysSettled = slotPhysSettled,
                slotNavDir = slotNavDir,
                slotNavLookPos = slotNavLookPos,
                aiListenEnabled = AiListenEnabled,
                aiListenMode = AiListenMode,
                aiPersona = Mathf.Clamp(AiPersona, 0, MenuConfig.AiPersonaLabels.Length - 1),
                aiAllowedSpeakers = GetAiAllowedCsv(),
                aiHandShapeMode = AiHandShapeMode,
                aiConvoMode = AiConvoMode,
                aiConvoTopic = AiConvoTopic,
                aiVoiceCommands = AiVoiceCommands,
                aiSpatialContext = AiSpatialContext ?? "",
                aiLocalModel = config?.AiLocalModelName ?? "",
                skyShapeMode = SkyShapeMode,
                tourStopIndex = TourStopIndex,
                voiceFilter = Mathf.Clamp(VoiceFilterMode, 0, MenuConfig.VoiceFilterLabels.Length - 1),
                catapultSeq = CatapultSeq,
                bridgeSlope = Mathf.Clamp(BridgeSlope, 0f, 0.75f),
                bipedalGait = Mathf.Clamp(BipedalGait, 0, MenuConfig.BipedalGaitLabels.Length - 1),
                legHeadRotX = BananaLegsWalkSim.LegHeadRotX,
                legHeadRotY = BananaLegsWalkSim.LegHeadRotY,
                legHeadRotZ = BananaLegsWalkSim.LegHeadRotZ,
                legTorsoGap = BananaLegsWalkSim.LegTorsoGap,
                legKneeBend = BananaLegsWalkSim.LegKneeBend,
                hasLegIkData = hasLegIk,
                legIkBodyInitRot = legIkBodyInit,
                legIkLeftElbowDir = legIkEL,
                legIkRightElbowDir = legIkER,
                nemesisPuppetRide = NemesisPuppetRide,
                puppetWalkSim = usePuppetWs,
                walkSimState = BananaLegsWalkSim.CurrentAnimState,
                walkSimGesture = BananaLegsWalkSim.CurrentGesture,
                walkSimHeadGesture = BananaLegsWalkSim.CurrentHeadGesture,
                walkSimFlipPitch = BananaLegsWalkSim.CurrentFlipPitchDeg,
                walkSimFlipRoll = BananaLegsWalkSim.CurrentFlipRollDeg,
                walkSimPhase = BananaLegsWalkSim.CurrentWalkPhase,
                walkSimSpeed = BananaLegsWalkSim.CurrentHorizSpeedNorm,
                walkSimDirX = BananaLegsWalkSim.CurrentMoveDirX,
                walkSimDirZ = BananaLegsWalkSim.CurrentMoveDirZ,
                walkSimPitchDeg = BananaLegsWalkSim.CurrentBodyPitchDeg,
                walkSimCrouchBlend = BananaLegsWalkSim.CurrentCrouchBlend,
                walkSimSlideLeftLead = BananaLegsWalkSim.CurrentSlideLeftLead,
                walkSimSlideDir = BananaLegsWalkSim.CurrentSlideDir,
                customFormationOffsets = (CustomFormationOffsets != null && CustomFormationOffsets.Count > 0) ? CustomFormationOffsets.ToArray() : null,
                gameModeViewId = GetActiveGameModeViewId(),
                reportTagRpcIndex = GetReportTagRpcIndex(),
                infectedActors = (TagAll || TagAura || TagTarget || FlickTag || AutoInfectBots || TagGunSeq > 0)
                    ? GetCurrentInfectedActors()
                    : Array.Empty<int>(),
                tagAll = TagAll,
                tagAura = TagAura,
                tagAuraRadius = Mathf.Clamp(TagAuraRadius, 1.5f, 10f),
                tagTarget = TagTarget,
                flickTag = FlickTag,
                autoInfectBots = AutoInfectBots,
                tagNeverMe = TagNeverMe,
                tagGunActor = TagGunActor,
                tagGunSeq = TagGunSeq,
                ghostPersona = Mathf.Clamp(GhostPersona, 0, MenuConfig.GhostPersonaLabels.Length - 1),
                ghostSeqTrigger = GhostSeqTrigger,
                betaEmoteWaveDelay = BetaEmoteWaveDelay,
                betaMirrorDancers = BetaMirrorDancers,
                betaFreezeFrame = BetaFreezeFrame,
                betaUnlocked = BananaConsole.IsLocalBetaUser,
                trainShrink = BananaConsole.IsLocalBetaUser && BotTrainShrink,
                trainSizeLayerMask = DetectedTrainMask > 0 ? DetectedTrainMask : 2,
                trainScale = Mathf.Clamp(DetectedTrainScale, 0.03f, 0.90f),
                trainEase = DetectedTrainEase,
                trainInstant = DetectedTrainInstant,
                trainKeepSmall = BananaConsole.IsLocalBetaUser && BotTrainShrink,
                trainBoundsCenter = detectedTrainBoundsValid ? detectedTrainOrigBounds.center : detectedTrainEnterPos,
                trainBoundsExtents = detectedTrainBoundsValid ? detectedTrainOrigBounds.extents : Vector3.zero,
                trainEnterPos = detectedTrainEnterPos,
                trainEnterValid = detectedTrainEnterValid,
                hoverboardMode = BananaConsole.IsLocalBetaUser ? BotHoverboardMode : 0,
                hoverboardSkinActor = BotHoverboardSkinActor,
                braceletMode = (BotBraceletMode == 4 && !BananaConsole.IsLocalBetaUser) ? 0 : BotBraceletMode,
                braceletLeftHand = BotBraceletLeft,
                builderWatch = BotBuilderWatch,
                monkeFaceMode = BotMonkeFaceMode,
                expressiveIk = BotExpressiveIk,
                freeHoverboardViewId = cachedFreeHbViewId,
                dropBoardRpcIndex = cachedDropBoardRpcIdx >= 0 ? cachedDropBoardRpcIdx : -1,
                dropBoardSeq = BananaConsole.IsLocalBetaUser ? dropBoardSeq : 0,
                snowballMode = BananaConsole.IsLocalBetaUser ? BotSnowballMode : 0,
                snowballFireRate = SnowballFireRate,
                snowballSpeed = SnowballSpeed,
                snowballAimTarget = BotSnowballAimTarget,
                localSnowballAimDir = Camera.main != null ? Camera.main.transform.forward : Vector3.forward,
                throwableIndex = Mathf.Max(0, cachedThrowableIndex),
                tossSnowballSeq = BananaConsole.IsLocalBetaUser ? tossSnowballSeq : 0,
                nearRopeId = cachedNearRopeId,
                nearRopePos = cachedNearRopePos,
                ropeSwingViewId = cachedRopeSwingViewId,
                ropeSetVelRpcIndex = cachedRopeSetVelRpcIdx >= 0 ? cachedRopeSetVelRpcIdx : -1,
                nearSurfaceId = cachedNearSurfaceId,
                nearSurfacePos = cachedNearSurfacePos,
                nearSurfaceIsBlock = cachedNearSurfaceIsBlock,
                playSplashRpcIndex = cachedPlaySplashRpcIdx >= 0 ? cachedPlaySplashRpcIdx : -1,
                splashSeq = BananaConsole.IsLocalBetaUser ? splashSeq : 0,
                autoSplash = BananaConsole.IsLocalBetaUser && BotAutoSplash,
                cosmeticTryonRpcIndex = cachedCosmeticTryonRpcIdx >= 0 ? cachedCosmeticTryonRpcIdx : -1,
                sparkleSeq = BananaConsole.IsLocalBetaUser ? sparkleSeq : 0,
                autoSparkle = BananaConsole.IsLocalBetaUser && BotAutoSparkle,
                sparkleLoop = BananaConsole.IsLocalBetaUser && BotSparkleLoop,
                highFiveFx = BananaConsole.IsLocalBetaUser && BotHighFiveFx,
                localHandFireMask = BananaConsole.IsLocalBetaUser ? cachedLocalHandFireMask : 0,
                localRHandFirePos = cachedLocalRHandFirePos,
                localRHandFireDir = cachedLocalRHandFireDir,
                localLHandFirePos = cachedLocalLHandFirePos,
                localLHandFireDir = cachedLocalLHandFireDir,
                stealthAutoFire = BananaConsole.IsLocalBetaUser && BotStealthAutoFire,
                playGeodeRpcIndex = cachedPlayGeodeRpcIdx >= 0 ? cachedPlayGeodeRpcIdx : -1,
                onHandTapRpcIndex = cachedOnHandTapRpcIdx >= 0 ? cachedOnHandTapRpcIdx : -1,
                geodeSeq = BananaConsole.IsLocalBetaUser ? geodeSeq : 0,
                geodeFxLoop = BananaConsole.IsLocalBetaUser && BotGeodeFx,
                handTapFxMode = BananaConsole.IsLocalBetaUser ? BotHandTapFxMode : 0,
                surfaceMatIndices = cachedSurfaceMatIndices,
                snowBurstFxMode = BananaConsole.IsLocalBetaUser ? BotSnowBurstFx : 0,
                splashAura = BananaConsole.IsLocalBetaUser && BotSplashAura,
                gtfxShow = BananaConsole.IsLocalBetaUser && BotGtfxShow,
                updateQuestScoreRpcIndex = cachedUpdateQuestScoreRpcIdx >= 0 ? cachedUpdateQuestScoreRpcIdx : -1,
                updateRankedInfoRpcIndex = cachedUpdateRankedInfoRpcIdx >= 0 ? cachedUpdateRankedInfoRpcIdx : -1,
                questScoreMode = BananaConsole.IsLocalBetaUser ? BotQuestScoreMode : 0,
                rankedBadgeMode = BananaConsole.IsLocalBetaUser ? BotRankedBadgeMode : 0,
                rankedMaxTier = Mathf.Clamp(cachedRankedMaxTier, 1, 64),
                roomActorNrs = CollectRoomActorNrs(),
                snowBurstGunActor = BananaConsole.IsLocalBetaUser ? activeSnowBurstGunActor : 0,
                footstepTrailMode = BananaConsole.IsLocalBetaUser ? BotFootstepTrailMode : 0,
                waterWalkTrail = BananaConsole.IsLocalBetaUser && BotWaterWalkTrail,
                beatSyncFx = BananaConsole.IsLocalBetaUser && BotBeatSyncFx,
                hoverboardRampDrop = BananaConsole.IsLocalBetaUser && BotHoverboardRampDrop,
                emoteFreeze = BotEmoteFreeze,
                pcAudioLoopback = PcAudioLoopback,
                projectileColorMode = BananaConsole.IsLocalBetaUser ? ProjectileColorMode : 2,
                projectileColorR = CustomProjectileColor.r,
                projectileColorG = CustomProjectileColor.g,
                projectileColorB = CustomProjectileColor.b,
                goldWaveChoreo = BananaConsole.IsLocalBetaUser && BotGoldWaveChoreo,
                playHandTapRpcIndex = cachedPlayHandTapRpcIdx >= 0 ? cachedPlayHandTapRpcIdx : -1,
                handTapBeatboxMode = BananaConsole.IsLocalBetaUser ? BotHandTapBeatboxMode : 0,
                stiltTapSparkles = BananaConsole.IsLocalBetaUser && BotStiltTapSparkles,
                playSelfInstrumentRpcIndex = cachedPlaySelfInstrRpcIdx >= 0 ? cachedPlaySelfInstrRpcIdx : -1,
                selfInstrumentRiffMode = BananaConsole.IsLocalBetaUser ? BotSelfInstrRiffMode : 0,
                nonCosmHandRpcIndex = cachedNonCosmHandRpcIdx >= 0 ? cachedNonCosmHandRpcIdx : -1,
                nonCosmHandFlash = BananaConsole.IsLocalBetaUser && BotNonCosmHandFlash,
                questPointsChimeSeq = BananaConsole.IsLocalBetaUser ? questPointsChimeSeq : 0,
                rainbowImpactBurst = BananaConsole.IsLocalBetaUser && BotRainbowImpactBurst,
                ownerUnlocked = BananaConsole.IsLocalOwnerAdmin,
                updateNativeSizeRpcIndex = cachedUpdateNativeSizeRpcIdx >= 0 ? cachedUpdateNativeSizeRpcIdx : -1,
                botNativeSizeEnabled = BananaConsole.IsLocalOwnerAdmin && BotNativeSizeEnabled,
                botNativeSizeScale = BananaConsole.IsLocalOwnerAdmin
                    ? Mathf.Clamp(BotNativeSize, 0.10f, 10.0f)
                    : 1.0f,
                botScalePulseMode = BananaConsole.IsLocalOwnerAdmin ? BotScalePulseMode : 0,
                subCosmeticCycleRpcIndex = cachedSubCosmCycleRpcIdx >= 0 ? cachedSubCosmCycleRpcIdx : -1,
                subCosmeticSignalRpcIndex = cachedSubCosmSignalRpcIdx >= 0 ? cachedSubCosmSignalRpcIdx : -1,
                botSubCosmeticCycle = BananaConsole.IsLocalBetaUser && BotSubCosmeticCycle,
                botSubCosmeticPackedId = cachedSubCosmeticPackedId,
                blocksSizeMode = BananaConsole.IsLocalOwnerAdmin ? LocalBotBlocksSizeModeForPayload() : 0,
                blocksShrinkMask = detectedBlocksShrinkMask,
                blocksGrowMask = detectedBlocksGrowMask,
                playDrumRpcIndex = cachedPlayDrumRpcIdx >= 0 ? cachedPlayDrumRpcIdx : -1,
                jamBandMode = BananaConsole.IsLocalBetaUser ? JamBandMode : 0,
                jamBandDrumCount = GetLocalMusicDrumCount(),
                wearableLightshowMode = BananaConsole.IsLocalBetaUser ? WearableLightshowMode : 0,
                paperPlaneSquadLoop = BananaConsole.IsLocalBetaUser && PaperPlaneSquadLoop,
                paperPlaneSquadSeq = BananaConsole.IsLocalBetaUser ? paperPlaneSquadSeq : 0,
                slotWallPos = slotWallPos,
                slotWallNormal = slotWallNormal,
                remoteGrabbers = CollectRemoteGrabbers(PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0)
            };
        }

        private void SamplePcMouseDriveFrame()
        {
            float decay = Mathf.Exp(-14f * Mathf.Max(0.001f, Time.unscaledDeltaTime));
            pcMouseTurnX *= decay;
            pcMouseUpDown *= decay;
            if (Time.realtimeSinceStartup > pcWheelHoldUntil)
                pcWheelUpDown = 0f;

            if (SuppressJoystickDrive || SuppressPcMouseDrive)
            {
                pcMouseTurnX = 0f;
                pcMouseUpDown = 0f;
                pcWheelUpDown = 0f;
                return;
            }

            Vector2 delta = Vector2.zero;
            bool rmbHeld = false;
            bool mmbPressed = false;
            float scrollY = 0f;

            if (Mouse.current != null)
            {
                try
                {
                    rmbHeld = Mouse.current.rightButton.isPressed;
                    mmbPressed = Mouse.current.middleButton.wasPressedThisFrame;
                    if (rmbHeld || Cursor.lockState == CursorLockMode.Locked)
                        delta = Mouse.current.delta.ReadValue();
                    scrollY = Mouse.current.scroll.ReadValue().y;
                }
                catch { }
            }
            else
            {
                try
                {
                    rmbHeld = Input.GetMouseButton(1);
                    mmbPressed = Input.GetMouseButtonDown(2);
                    if (rmbHeld || Cursor.lockState == CursorLockMode.Locked)
                        delta = new Vector2(Input.GetAxis("Mouse X") * 12f, Input.GetAxis("Mouse Y") * 12f);
                    scrollY = Input.mouseScrollDelta.y;
                }
                catch { }
            }

            if (mmbPressed)
                pcDriveYawOffset = 0f;

            if (rmbHeld || Cursor.lockState == CursorLockMode.Locked)
            {
                pcDriveYawOffset = (pcDriveYawOffset + delta.x * 0.35f) % 360f;
                if (pcDriveYawOffset < 0f) pcDriveYawOffset += 360f;
                pcMouseTurnX = Mathf.Lerp(pcMouseTurnX, Mathf.Clamp(delta.x * 0.14f, -1f, 1f), 0.55f);
                pcMouseUpDown = Mathf.Lerp(pcMouseUpDown, Mathf.Clamp(delta.y * 0.12f, -1f, 1f), 0.55f);
            }

            if (Mathf.Abs(scrollY) > 0.05f)
            {
                pcWheelUpDown = scrollY > 0f ? 1f : -1f;
                pcWheelHoldUntil = Time.realtimeSinceStartup + 0.18f;
            }
        }

        private void ReadDriveJoystick(Transform head, out float moveX, out float moveY, out float upDown, out float turnX, out float yawDeg)
        {
            moveX = 0f;
            moveY = 0f;
            upDown = 0f;
            turnX = 0f;
            float baseYaw = head != null ? head.eulerAngles.y : 0f;
            yawDeg = ((baseYaw + pcDriveYawOffset) % 360f + 360f) % 360f;
            if (SuppressJoystickDrive) return;

            Vector2 leftStick = Vector2.zero;
            Vector2 rightStick = Vector2.zero;

            var poller = ControllerInputPoller.instance;
            if (poller != null)
            {
                Vector2 pl = poller.leftControllerPrimary2DAxis;
                Vector2 pr = poller.rightControllerPrimary2DAxis;
                if (pl.sqrMagnitude > leftStick.sqrMagnitude) leftStick = pl;
                if (pr.sqrMagnitude > rightStick.sqrMagnitude) rightStick = pr;

                try
                {
                    if (poller.leftControllerDevice.isValid &&
                        poller.leftControllerDevice.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 dl) &&
                        dl.sqrMagnitude > leftStick.sqrMagnitude)
                        leftStick = dl;
                    if (poller.rightControllerDevice.isValid &&
                        poller.rightControllerDevice.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 dr) &&
                        dr.sqrMagnitude > rightStick.sqrMagnitude)
                        rightStick = dr;
                }
                catch { }
            }

            if (!steamVrDriveUnavailable)
            {
                try
                {
                    ReadSteamVrDriveSticks(out Vector2 sl, out Vector2 sr);
                    if (sl.sqrMagnitude > leftStick.sqrMagnitude) leftStick = sl;
                    if (sr.sqrMagnitude > rightStick.sqrMagnitude) rightStick = sr;
                }
                catch
                {
                    steamVrDriveUnavailable = true;
                }
            }

            bool kLeft = false, kRight = false, kUp = false, kDown = false;
            bool kAltUp = false, kAltDown = false, kTurnL = false, kTurnR = false;
            if (Keyboard.current != null)
            {
                try
                {
                    kLeft = Keyboard.current.leftArrowKey.isPressed || Keyboard.current.jKey.isPressed;
                    kRight = Keyboard.current.rightArrowKey.isPressed || Keyboard.current.lKey.isPressed;
                    kUp = Keyboard.current.upArrowKey.isPressed || Keyboard.current.iKey.isPressed;
                    kDown = Keyboard.current.downArrowKey.isPressed || Keyboard.current.kKey.isPressed;
                    kAltUp = Keyboard.current.pageUpKey.isPressed || Keyboard.current.rightShiftKey.isPressed;
                    kAltDown = Keyboard.current.pageDownKey.isPressed || Keyboard.current.rightCtrlKey.isPressed;
                    kTurnL = Keyboard.current.qKey.isPressed;
                    kTurnR = Keyboard.current.eKey.isPressed;
                }
                catch { }
            }
            else
            {
                try
                {
                    kLeft = Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.J);
                    kRight = Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.L);
                    kUp = Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.I);
                    kDown = Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.K);
                    kAltUp = Input.GetKey(KeyCode.PageUp) || Input.GetKey(KeyCode.RightShift);
                    kAltDown = Input.GetKey(KeyCode.PageDown) || Input.GetKey(KeyCode.RightControl);
                    kTurnL = Input.GetKey(KeyCode.Q);
                    kTurnR = Input.GetKey(KeyCode.E);
                }
                catch { }
            }

            float kbX = (kRight ? 1f : 0f) - (kLeft ? 1f : 0f);
            float kbY = (kUp ? 1f : 0f) - (kDown ? 1f : 0f);
            if (kbX != 0f || kbY != 0f)
            {
                float mag = Mathf.Sqrt(kbX * kbX + kbY * kbY);
                if (mag > 1f) { kbX /= mag; kbY /= mag; }
                Vector2 kbVec = new Vector2(kbX, kbY);
                if (kbVec.sqrMagnitude >= leftStick.sqrMagnitude)
                    leftStick = kbVec;
            }

            float kbUd = (kAltUp ? 1f : 0f) - (kAltDown ? 1f : 0f);
            float kbTurn = (kTurnR ? 1f : 0f) - (kTurnL ? 1f : 0f);
            if (Mathf.Abs(kbTurn) > 0.01f)
            {
                pcDriveYawOffset = ((pcDriveYawOffset + kbTurn * 110f * Mathf.Max(0.001f, Time.unscaledDeltaTime)) % 360f + 360f) % 360f;
                yawDeg = ((baseYaw + pcDriveYawOffset) % 360f + 360f) % 360f;
                if (Mathf.Abs(kbTurn) > Mathf.Abs(rightStick.x))
                    rightStick.x = kbTurn;
            }

            if (Mathf.Abs(pcMouseTurnX) > Mathf.Abs(rightStick.x))
                rightStick.x = pcMouseTurnX;

            if (Mathf.Abs(kbUd) > Mathf.Abs(rightStick.y))
                rightStick.y = kbUd;
            if (Mathf.Abs(pcMouseUpDown) > Mathf.Abs(rightStick.y))
                rightStick.y = pcMouseUpDown;
            if (Mathf.Abs(pcWheelUpDown) > Mathf.Abs(rightStick.y))
                rightStick.y = pcWheelUpDown;

            moveX = Mathf.Clamp(leftStick.x, -1f, 1f);
            moveY = Mathf.Clamp(leftStick.y, -1f, 1f);
            upDown = Mathf.Clamp(rightStick.y, -1f, 1f);
            turnX = Mathf.Clamp(rightStick.x, -1f, 1f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ReadSteamVrDriveSticks(out Vector2 left, out Vector2 right)
        {
            left = SteamVR_Actions.gorillaTag_LeftJoystick2DAxis.GetAxis(SteamVR_Input_Sources.LeftHand);
            right = SteamVR_Actions.gorillaTag_RightJoystick2DAxis.GetAxis(SteamVR_Input_Sources.RightHand);
        }

        private RemotePlayerHandsPayload[] CollectRemoteGrabbers(int localActorNr)
        {
            if (!AllowOthersGrab) return null;
            try
            {
                var active = VRRigCache.ActiveRigs;
                if (active == null || active.Count == 0) return null;

                var list = new List<RemotePlayerHandsPayload>(active.Count);
                for (int i = 0; i < active.Count; i++)
                {
                    VRRig r = active[i];
                    if (r == null || r == VRRig.LocalRig || r.isOfflineVRRig) continue;

                    int actorNr = r.creator != null ? r.creator.ActorNumber : 0;
                    if (actorNr <= 0 || actorNr == localActorNr) continue;

                    Transform lTf = r.leftHandTransform != null ? r.leftHandTransform : (r.leftHand != null ? r.leftHand.rigTarget : null);
                    Transform rTf = r.rightHandTransform != null ? r.rightHandTransform : (r.rightHand != null ? r.rightHand.rigTarget : null);
                    if (lTf == null || rTf == null) continue;

                    bool lGrab = (r.leftMiddle != null && r.leftMiddle.calcT >= 0.40f) || ((Math.Abs(r.handSync) / 10000) % 10 >= 4);
                    bool rGrab = (r.rightMiddle != null && r.rightMiddle.calcT >= 0.40f) || ((Math.Abs(r.handSync) / 10) % 10 >= 4);

                    list.Add(new RemotePlayerHandsPayload
                    {
                        actorNr = actorNr,
                        name = r.creator != null ? (r.creator.NickName ?? "") : "",
                        leftGrab = lGrab,
                        rightGrab = rGrab,
                        lPos = lTf.position,
                        lRot = lTf.rotation,
                        rPos = rTf.position,
                        rRot = rTf.rotation
                    });
                }
                return list.Count > 0 ? list.ToArray() : null;
            }
            catch
            {
                return null;
            }
        }

        private static int MapCollisionMask()
        {
            try
            {
                if (GTPlayer.Instance != null)
                {
                    int v = GTPlayer.Instance.locomotionEnabledLayers.value;
                    if (v != 0) return v;
                }
            }
            catch { }
            return ~((1 << 2) | (1 << 5));
        }

        private static int ResolvePhysicsLayer()
        {
            if (cachedPhysicsLayer >= 0) return cachedPhysicsLayer;
            try
            {
                if (GTPlayer.Instance == null) return 3;
                int environmentMask = GTPlayer.Instance.locomotionEnabledLayers.value;
                int[] avoid = { 8, 10, 11, 13, 14, 15, 18 };
                int bestLayer = 3, bestScore = int.MinValue;
                for (int candidate = 0; candidate < 32; candidate++)
                {
                    if (candidate == 5 || candidate == 19 || candidate == 22) continue;
                    if (candidate != 0 && string.IsNullOrEmpty(LayerMask.LayerToName(candidate))) continue;

                    int score = 0;
                    for (int environment = 0; environment < 32; environment++)
                    {
                        if ((environmentMask & (1 << environment)) != 0 && Physics.GetIgnoreLayerCollision(candidate, environment))
                            score -= 1000;
                    }

                    if ((environmentMask & (1 << candidate)) == 0) score += 20;
                    for (int a = 0; a < avoid.Length; a++)
                    {
                        if (Physics.GetIgnoreLayerCollision(candidate, avoid[a])) score += 3;
                    }

                    if (score <= bestScore) continue;
                    bestScore = score;
                    bestLayer = candidate;
                }
                return cachedPhysicsLayer = bestLayer;
            }
            catch
            {
                return 3;
            }
        }

        private PhysicsMaterial EnsureBotPhysMaterial()
        {
            if (sharedBotPhysMat == null)
            {
                sharedBotPhysMat = new PhysicsMaterial("YellowBot_RigPhysMat")
                {
                    bounciness = 0.28f,
                    dynamicFriction = 0.36f,
                    staticFriction = 0.42f,
                    bounceCombine = PhysicsMaterialCombine.Average,
                    frictionCombine = PhysicsMaterialCombine.Average
                };
            }
            return sharedBotPhysMat;
        }

        public bool IsBotActor(int actorNr, string nick = null) => IsOwnBotActor(actorNr, nick);

        public void SendAdminBotKickRejoin(int actorNr)
        {
            if (actorNr <= 0) return;
            BroadcastLine($"{{\"t\":\"admin_bot\",\"cmd\":\"kick_rejoin\",\"actor\":{actorNr}}}\n");
        }

        public void SendAdminBotKickRejoinAll()
        {
            BroadcastLine("{\"t\":\"admin_bot\",\"cmd\":\"kick_rejoin_all\"}\n");
        }

        public void SendAdminBotFling(int actorNr, Vector3 vel, float strength = 0f)
        {
            string cmd = actorNr <= 0 ? "fling_all" : "fling";
            float s = strength > 0.05f ? Mathf.Clamp(strength, 0.5f, 10f) : Mathf.Clamp(PunchStrength, 0.5f, 10f);
            BroadcastLine(string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{{\"t\":\"admin_bot\",\"cmd\":\"{0}\",\"actor\":{1},\"vx\":{2:F3},\"vy\":{3:F3},\"vz\":{4:F3},\"strength\":{5:F2}",
                cmd, actorNr, vel.x, vel.y, vel.z, s) + "}\n");
        }

        public void SendAdminBotShockwave(Vector3 pos, float radius, float power)
        {
            BroadcastLine(string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{{\"t\":\"admin_bot\",\"cmd\":\"shockwave\",\"x\":{0:F3},\"y\":{1:F3},\"z\":{2:F3},\"radius\":{3:F2},\"power\":{4:F2},\"strength\":{5:F2}",
                pos.x, pos.y, pos.z, Mathf.Clamp(radius, 0.5f, 30f), Mathf.Clamp(power, 2f, 45f), Mathf.Clamp(PunchStrength, 0.5f, 10f)) + "}\n");
        }

        public void SendAdminBotTeleport(int actorNr, Vector3 pos)
        {
            string cmd = actorNr <= 0 ? "tp_all" : "tp";
            BroadcastLine(string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{{\"t\":\"admin_bot\",\"cmd\":\"{0}\",\"actor\":{1},\"x\":{2:F3},\"y\":{3:F3},\"z\":{4:F3}",
                cmd, actorNr, pos.x, pos.y, pos.z) + "}\n");
        }

        public void SendAdminBotVibrate(int actorNr)
        {
            string cmd = actorNr <= 0 ? "vibrate_all" : "vibrate";
            BroadcastLine($"{{\"t\":\"admin_bot\",\"cmd\":\"{cmd}\",\"actor\":{actorNr}}}\n");
        }

        public void SendAdminBotFreezeToggle(int actorNr)
        {
            if (actorNr <= 0) return;
            BroadcastLine($"{{\"t\":\"admin_bot\",\"cmd\":\"freeze_toggle\",\"actor\":{actorNr}}}\n");
        }

        public void HandleAdminBotTargetedCommand(string command, int targetActor, object[] args)
        {
            if (string.IsNullOrEmpty(command) || targetActor <= 0) return;
            string c = command.ToLowerInvariant();
            switch (c)
            {
                case "kick":
                case "silkick":
                case "closegame":
                case "silclosegame":
                    SendAdminBotKickRejoin(targetActor);
                    break;
                case "vel":
                    if (args != null && args.Length > 0 && args[0] is Vector3 v)
                        SendAdminBotFling(targetActor, v, Mathf.Max(PunchStrength, 2.5f));
                    else
                        SendAdminBotFling(targetActor, new Vector3(0f, 30f, 0f), Mathf.Max(PunchStrength, 2.5f));
                    break;
                case "tp":
                case "tpnv":
                    if (args != null && args.Length > 0 && args[0] is Vector3 p)
                        SendAdminBotTeleport(targetActor, p);
                    break;
                case "vibrate":
                    SendAdminBotVibrate(targetActor);
                    break;
                case "togglemenu":
                    SendAdminBotFreezeToggle(targetActor);
                    break;
            }
        }

        public void HandleAdminBotBroadcastCommand(string command, object[] args)
        {
            if (string.IsNullOrEmpty(command) || ConnectedClientCount == 0) return;
            string c = command.ToLowerInvariant();
            switch (c)
            {
                case "kickall":
                case "closegameall":
                    SendAdminBotKickRejoinAll();
                    break;
                case "strike":
                    if (args != null && args.Length > 0 && args[0] is Vector3 sp)
                        SendAdminBotShockwave(sp, 4.2f, Mathf.Clamp(16f + PunchStrength * 2.2f, 16f, 42f));
                    break;
                case "tpnv":
                    if (args != null && args.Length > 0 && args[0] is Vector3 tp)
                        SendAdminBotTeleport(-1, tp);
                    break;
                case "vel":
                    if (args != null && args.Length > 0 && args[0] is Vector3 v)
                        SendAdminBotFling(-1, v, Mathf.Max(PunchStrength, 2.0f));
                    break;
                case "vibrate":
                    SendAdminBotVibrate(-1);
                    break;
                case "shake":
                    if (GorillaTagger.Instance?.headCollider != null)
                        SendAdminBotShockwave(GorillaTagger.Instance.headCollider.transform.position, 14f, 18f);
                    break;
            }
        }

        public bool PunchNearestBotFromPc()
        {
            Transform eye = Camera.main != null ? Camera.main.transform : (GorillaTagger.Instance?.headCollider != null ? GorillaTagger.Instance.headCollider.transform : null);
            if (eye == null || ConnectedClientCount == 0) return false;
            Vector3 origin = eye.position;
            Vector3 fwd = eye.forward;
            int bestActor = -1;
            float bestDist = 5.0f;

            lock (telemetryLock)
            {
                if (lastBotActors == null || lastBotPx == null || lastBotPy == null || lastBotPz == null)
                    return false;
                int n = Math.Min(lastBotActors.Length, Math.Min(lastBotPx.Length, Math.Min(lastBotPy.Length, lastBotPz.Length)));
                for (int i = 0; i < n; i++)
                {
                    int act = lastBotActors[i];
                    if (act <= 0) continue;
                    Vector3 bp = new Vector3(lastBotPx[i], lastBotPy[i], lastBotPz[i]);
                    float d = Vector3.Distance(origin, bp);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestActor = act;
                    }
                }
            }
            if (bestActor <= 0)
            {
                StatusMessage = "No bot in range (5m)";
                return false;
            }
            float spd = Mathf.Clamp(PunchStrength * 8.5f, 6f, 45f);
            Vector3 dir = (fwd + Vector3.up * 0.36f).normalized;
            SendAdminBotFling(bestActor, dir * spd, PunchStrength);
            StatusMessage = $"Punched bot #{bestActor} ({PunchStrength:0.##}x)";
            return true;
        }

        internal void SendLocalBotStatus(bool joined, int actorNr, int botViewId, string room, string region = "")
        {
            string safeRoom = (room ?? "").Replace("\\", "").Replace("\"", "");
            string safeRegion = (region ?? "").Replace("\\", "").Replace("\"", "");
            BroadcastLine($"{{\"t\":\"local_bot_status\",\"joined\":{(joined ? "true" : "false")},\"actor\":{actorNr},\"viewId\":{botViewId},\"room\":\"{safeRoom}\",\"region\":\"{safeRegion}\"}}\n");
        }

        public bool IsOwnBotActor(int actorNr, string nick = null)
        {
            if (actorNr > 0 && InProcessPhotonBot.IsJoined && actorNr == InProcessPhotonBot.ActorNumber)
                return true;
            if (actorNr > 0)
            {
                lock (telemetryLock)
                {
                    if (lastBotActors != null)
                    {
                        for (int i = 0; i < lastBotActors.Length; i++)
                            if (lastBotActors[i] == actorNr) return true;
                    }
                }
            }
            if (ConnectedClientCount > 0 && Summoned && !CopyTargetName &&
                !string.IsNullOrWhiteSpace(Nickname) &&
                !string.IsNullOrWhiteSpace(nick) &&
                string.Equals(nick.Trim(), Nickname.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private void ClearPhysicsProxies()
        {
            if (ConnectedClientCount == 0)
            {
                lock (telemetryLock)
                {
                    lastBotActors = Array.Empty<int>();
                }
            }
            foreach (var kv in physicsProxies)
            {
                if (kv.Value != null && kv.Value.Go != null)
                {
                    try { UnityEngine.Object.Destroy(kv.Value.Go); } catch { }
                }
            }
            physicsProxies.Clear();
        }

        private static void IgnoreLocalPlayerCollisions(Collider col)
        {
            if (col == null) return;
            try
            {
                var tagger = GorillaTagger.Instance;
                if (tagger != null)
                {
                    if (tagger.bodyCollider != null) Physics.IgnoreCollision(col, tagger.bodyCollider, true);
                    if (tagger.headCollider != null) Physics.IgnoreCollision(col, tagger.headCollider, true);
                }
            }
            catch { }
        }

        private static Vector3 ComputeSafePhysicsSpawn(Vector3 rawPos, Vector3 playerBodyPos, bool hasPlayerPos, SphereCollider proxyCol, int mask)
        {
            const float radius = 0.25f;
            Vector3 safe = rawPos;

            // If released while hand is poked through a wall near the player, keep the ball on the player's side.
            if (hasPlayerPos)
            {
                Vector3 toSpawn = safe - playerBodyPos;
                float dist = toSpawn.magnitude;
                if (dist > 0.05f && dist < 4.5f)
                {
                    if (Physics.SphereCast(playerBodyPos, radius - 0.02f, toSpawn / dist, out RaycastHit wallHit, dist, mask, QueryTriggerInteraction.Ignore))
                        safe = wallHit.point + wallHit.normal * (radius + 0.02f);
                }
            }

            // Iteratively push out of any overlapping floor/wall/tree/prop collider.
            if (proxyCol != null)
            {
                for (int iter = 0; iter < 4; iter++)
                {
                    Collider[] hits = Physics.OverlapSphere(safe, radius, mask, QueryTriggerInteraction.Ignore);
                    bool pushed = false;
                    if (hits != null)
                    {
                        for (int h = 0; h < hits.Length; h++)
                        {
                            Collider c = hits[h];
                            if (c == null || c == proxyCol) continue;
                            if (Physics.ComputePenetration(proxyCol, safe, Quaternion.identity, c, c.transform.position, c.transform.rotation, out Vector3 pushDir, out float pushDist) && pushDist > 0.0005f)
                            {
                                safe += pushDir * (pushDist + 0.005f);
                                pushed = true;
                            }
                        }
                    }
                    if (!pushed) break;
                }
            }

            // Never spawn half inside the floor.
            if (Physics.Raycast(safe + Vector3.up * 0.55f, Vector3.down, out RaycastHit gHit, 2.5f, mask, QueryTriggerInteraction.Ignore))
            {
                float minBallY = gHit.point.y + radius + 0.01f;
                if (safe.y < minBallY) safe.y = minBallY;
            }
            return safe;
        }

        private void SyncPhysicsProxies(Vector3 playerBodyPos, float playerSurfaceY)
        {
            int[] slots, phys, physSeq;
            float[] px, py, pz, vx, vy, vz, rx, ry, rz, rw;
            lock (telemetryLock)
            {
                slots = lastBotSlots;
                px = lastBotPx; py = lastBotPy; pz = lastBotPz;
                vx = lastBotVx; vy = lastBotVy; vz = lastBotVz;
                rx = lastBotRx; ry = lastBotRy; rz = lastBotRz; rw = lastBotRw;
                phys = lastBotPhys;
                physSeq = lastBotPhysSeq;
            }

            if (slots == null || slots.Length == 0 || phys == null || physSeq == null)
            {
                if (physicsProxies.Count > 0) ClearPhysicsProxies();
                return;
            }

            float now = Time.realtimeSinceStartup;
            int mask = MapCollisionMask();
            var keepSlots = new HashSet<int>();

            for (int i = 0; i < slots.Length; i++)
            {
                int s = slots[i];
                if (s < 0 || s >= 32) continue;
                bool wantPhys = i < phys.Length && phys[i] != 0 && i < physSeq.Length && physSeq[i] > 0;
                if (!wantPhys) continue;

                keepSlots.Add(s);
                int epoch = physSeq[i];

                if (!physicsProxies.TryGetValue(s, out BotPhysicsProxy proxy) || proxy == null || proxy.Go == null || proxy.Rb == null)
                {
                    var go = new GameObject($"YellowBot_RigPhysics_{s}");
                    go.layer = ResolvePhysicsLayer();
                    var col = go.AddComponent<SphereCollider>();
                    col.radius = 0.25f;
                    col.sharedMaterial = EnsureBotPhysMaterial();
                    var rb = go.AddComponent<Rigidbody>();
                    rb.mass = 1f;
                    rb.interpolation = RigidbodyInterpolation.Interpolate;
                    rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                    rb.useGravity = false;
                    rb.linearDamping = GravityEnabled ? 0.18f : 1.05f;
                    rb.angularDamping = 0.42f;
                    IgnoreLocalPlayerCollisions(col);

                    proxy = new BotPhysicsProxy
                    {
                        Go = go,
                        Col = col,
                        Rb = rb,
                        Epoch = 0,
                        LastSeenRealtime = now
                    };
                    physicsProxies[s] = proxy;
                }

                if (proxy.Epoch != epoch)
                {
                    Vector3 rawPos = new Vector3(px[i], py[i], pz[i]);
                    Vector3 launchVel = Vector3.ClampMagnitude(new Vector3(vx[i], vy[i], vz[i]), 45f);
                    Quaternion initRot = Quaternion.identity;
                    if (rx != null && ry != null && rz != null && rw != null && i < rx.Length)
                    {
                        float qMag = rx[i] * rx[i] + ry[i] * ry[i] + rz[i] * rz[i] + rw[i] * rw[i];
                        if (qMag > 0.01f && !float.IsNaN(qMag))
                            initRot = new Quaternion(rx[i], ry[i], rz[i], rw[i]).normalized;
                    }

                    // Keep spawn above the proxy radius before depenetration so Unity starts cleanly outside colliders.
                    Vector3 safeSpawn = ComputeSafePhysicsSpawn(rawPos, playerBodyPos, hasLastPlayerBodyPos, proxy.Col, mask);
                    if (safeSpawn.y < playerSurfaceY - 25f)
                        safeSpawn.y = playerSurfaceY + 0.29f;

                    proxy.Go.transform.position = safeSpawn;
                    proxy.Go.transform.rotation = initRot;
                    proxy.Rb.position = safeSpawn;
                    proxy.Rb.rotation = initRot;
                    proxy.Rb.linearVelocity = launchVel;
                    if (launchVel.sqrMagnitude > 0.5f)
                    {
                        Vector3 axis = Vector3.Cross(Vector3.up, launchVel);
                        if (axis.sqrMagnitude > 0.001f)
                            proxy.Rb.angularVelocity = axis.normalized * Mathf.Clamp(launchVel.magnitude * 0.8f, 0f, 22f);
                        else
                            proxy.Rb.angularVelocity = Vector3.zero;
                    }
                    else
                    {
                        proxy.Rb.angularVelocity = Vector3.zero;
                    }
                    proxy.Rb.WakeUp();
                    proxy.Epoch = epoch;
                    proxy.Settled = false;
                    proxy.SettleTimer = 0f;
                    proxy.SettleAnchor = safeSpawn;
                }

                proxy.LastSeenRealtime = now;
            }

            proxyRemoveScratch.Clear();
            foreach (var kv in physicsProxies)
            {
                if (!keepSlots.Contains(kv.Key) || kv.Value == null || kv.Value.Go == null || (now - kv.Value.LastSeenRealtime) > 1.5f)
                    proxyRemoveScratch.Add(kv.Key);
            }
            for (int i = 0; i < proxyRemoveScratch.Count; i++)
            {
                int slot = proxyRemoveScratch[i];
                if (physicsProxies.TryGetValue(slot, out var p) && p != null && p.Go != null)
                {
                    try { UnityEngine.Object.Destroy(p.Go); } catch { }
                }
                physicsProxies.Remove(slot);
            }
        }

        private void ExportPhysicsProxyArrays(
            out int[] slotPhysEpoch,
            out Vector3[] slotPhysPos,
            out Quaternion[] slotPhysRot,
            out Vector3[] slotPhysVel,
            out int[] slotPhysSettled)
        {
            if (physicsProxies.Count == 0)
            {
                slotPhysEpoch = null;
                slotPhysPos = null;
                slotPhysRot = null;
                slotPhysVel = null;
                slotPhysSettled = null;
                return;
            }

            int maxSlot = 0;
            foreach (int k in physicsProxies.Keys)
                if (k > maxSlot) maxSlot = k;
            int len = Math.Min(32, maxSlot + 1);
            const float NoCol = -99999f;

            slotPhysEpoch = new int[len];
            slotPhysPos = new Vector3[len];
            slotPhysRot = new Quaternion[len];
            slotPhysVel = new Vector3[len];
            slotPhysSettled = new int[len];
            for (int i = 0; i < len; i++)
            {
                slotPhysPos[i] = new Vector3(NoCol, NoCol, NoCol);
                slotPhysRot[i] = Quaternion.identity;
            }

            foreach (var kv in physicsProxies)
            {
                int s = kv.Key;
                var p = kv.Value;
                if (s < 0 || s >= len || p == null || p.Rb == null || p.Epoch <= 0) continue;
                slotPhysEpoch[s] = p.Epoch;
                slotPhysPos[s] = p.Rb.position;
                slotPhysRot[s] = p.Rb.rotation;
                slotPhysVel[s] = p.Settled ? Vector3.zero : p.Rb.linearVelocity;
                slotPhysSettled[s] = p.Settled ? 1 : 0;
            }
        }

        private void TickPlayerConstructPhysics()
        {
            if (!Summoned || CopyMovement || FreezeBots)
            {
                IsRidingConstruct = false;
                return;
            }

            var tagger = GorillaTagger.Instance;
            var rb = tagger != null ? tagger.rigidbody : null;
            if (rb == null) return;

            var poller = ControllerInputPoller.instance;
            var kb = Keyboard.current;

            // Mode 87: Flying Wing / Jet Pack (Exact ii's Stupid Menu BarkFly physics)
            if (Mode == 87)
            {
                IsRidingConstruct = false;
                if (SuppressJoystickDrive) return;

                float lx = 0f, ly = 0f, ry = 0f;
                if (poller != null)
                {
                    Vector2 lStick = poller.leftControllerPrimary2DAxis;
                    Vector2 rStick = poller.rightControllerPrimary2DAxis;
                    lx = lStick.x;
                    ly = lStick.y;
                    ry = rStick.y;
                }
                if (kb != null && !SuppressPcMouseDrive && Mathf.Abs(lx) < 0.08f && Mathf.Abs(ly) < 0.08f && Mathf.Abs(ry) < 0.08f)
                {
                    if (kb.dKey.isPressed) lx += 1f;
                    if (kb.aKey.isPressed) lx -= 1f;
                    if (kb.wKey.isPressed) ly += 1f;
                    if (kb.sKey.isPressed) ly -= 1f;
                    if (kb.spaceKey.isPressed || kb.eKey.isPressed) ry += 1f;
                    if (kb.leftCtrlKey.isPressed || kb.qKey.isPressed) ry -= 1f;
                }

                Transform refTf = (GTPlayer.Instance != null && GTPlayer.Instance.bodyCollider != null)
                    ? GTPlayer.Instance.bodyCollider.transform
                    : (Camera.main != null ? Camera.main.transform : null);
                Vector3 playerFwd = refTf != null ? refTf.forward : Vector3.forward;
                Vector3 playerRight = refTf != null ? refTf.right : Vector3.right;
                playerFwd.y = 0f;
                playerRight.y = 0f;
                if (playerFwd.sqrMagnitude > 0.0001f) playerFwd.Normalize(); else playerFwd = Vector3.forward;
                if (playerRight.sqrMagnitude > 0.0001f) playerRight.Normalize(); else playerRight = Vector3.right;

                Vector3 inputDir = new Vector3(lx, ry, ly);
                Vector3 targetVel = (inputDir.x * playerRight + inputDir.y * Vector3.up + inputDir.z * playerFwd) * Mathf.Clamp(BarkFlySpeed, 4f, 24f);
                rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, targetVel, 0.12875f);
                rb.AddForce(-Physics.gravity, ForceMode.Acceleration);
                return;
            }

            // Modes 86 (Rideable King Kong) & 89 (Monke Throne / Royal Chariot)
            if (Mode == 86 || Mode == 89)
            {
                Vector3[] bots = GetBotPositionsSnapshot();
                if (bots == null || bots.Length == 0)
                {
                    IsRidingConstruct = false;
                    return;
                }

                Vector3 playerBodyPos = (tagger.bodyCollider != null)
                    ? tagger.bodyCollider.transform.position
                    : (GTPlayer.Instance != null ? GTPlayer.Instance.transform.position : Vector3.zero);

                Vector3 seatPos;
                if (Mode == 86)
                {
                    Vector3 topBotPos = bots[0];
                    for (int i = 1; i < bots.Length; i++)
                        if (bots[i].y > topBotPos.y) topBotPos = bots[i];
                    Vector3 flatRight = Camera.main != null ? Camera.main.transform.right : Vector3.right;
                    flatRight.y = 0f;
                    if (flatRight.sqrMagnitude > 0.0001f) flatRight.Normalize(); else flatRight = Vector3.right;
                    seatPos = topBotPos + flatRight * 0.42f + Vector3.up * 0.25f;
                }
                else
                {
                    int coreCount = Math.Min(3, bots.Length);
                    Vector3 sum = Vector3.zero;
                    for (int i = 0; i < coreCount; i++) sum += bots[i];
                    seatPos = (sum / coreCount) + Vector3.up * 0.45f;
                }

                bool gripDown = poller != null && !SuppressJoystickDrive && (poller.leftGrab || poller.rightGrab);
                bool gripEdge = gripDown && !prevMountGripDown;
                prevMountGripDown = gripDown;

                bool dismountDown = (poller != null && !SuppressJoystickDrive && poller.rightControllerSecondaryButton) ||
                                    (kb != null && !SuppressPcMouseDrive && kb.spaceKey.isPressed);
                bool dismountEdge = dismountDown && !prevDismountBtnDown;
                prevDismountBtnDown = dismountDown;

                if (!IsRidingConstruct && gripEdge && Vector3.Distance(playerBodyPos, seatPos) <= 1.45f)
                    IsRidingConstruct = true;
                else if (IsRidingConstruct && dismountEdge)
                    IsRidingConstruct = false;

                if (IsRidingConstruct)
                {
                    Vector3 delta = seatPos - playerBodyPos;
                    Vector3 carryVel = Vector3.ClampMagnitude(delta * 14f, 24f);
                    rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, carryVel, 0.35f);
                    rb.AddForce(-Physics.gravity, ForceMode.Acceleration);
                }
                return;
            }

            IsRidingConstruct = false;

            // Mode 90: Bot Trampoline / Launch Pad
            if (Mode == 90)
            {
                Vector3[] bots = GetBotPositionsSnapshot();
                if (bots == null || bots.Length == 0) return;

                Vector3 padCenter = Vector3.zero;
                for (int i = 0; i < bots.Length; i++) padCenter += bots[i];
                padCenter /= bots.Length;
                float padRadius = Mathf.Clamp(1.05f + bots.Length * 0.12f, 1.15f, 2.25f);

                Vector3 bodyPos = (tagger.bodyCollider != null)
                    ? tagger.bodyCollider.transform.position
                    : (GTPlayer.Instance != null ? GTPlayer.Instance.transform.position : Vector3.zero);
                float feetY = bodyPos.y - 0.45f;
                float horizDist = Vector2.Distance(new Vector2(bodyPos.x, bodyPos.z), new Vector2(padCenter.x, padCenter.z));

                if (horizDist <= padRadius && Mathf.Abs(feetY - padCenter.y) <= 0.85f &&
                    rb.linearVelocity.y <= 2.5f && Time.realtimeSinceStartup >= nextTrampolineBounceAt)
                {
                    nextTrampolineBounceAt = Time.realtimeSinceStartup + 0.45f;
                    float launchSpeed = Mathf.Clamp(12f + bots.Length * 0.8f, 12f, 22f);
                    Vector3 v = rb.linearVelocity;
                    rb.linearVelocity = new Vector3(v.x * 1.15f, launchSpeed, v.z * 1.15f);
                    try
                    {
                        tagger.StartVibration(true, 0.55f, 0.08f);
                        tagger.StartVibration(false, 0.55f, 0.08f);
                    }
                    catch { }
                }
            }

            // Mode 74: Catapult launch impulse on local player near arm at apex
            if (Mode == 74)
            {
                if (CatapultSeq != lastCatapultSeqSeen)
                {
                    lastCatapultSeqSeen = CatapultSeq;
                    Vector3[] bots = GetBotPositionsSnapshot();
                    if (bots != null && bots.Length > 0)
                    {
                        Vector3 center = Vector3.zero;
                        for (int i = 0; i < bots.Length; i++) center += bots[i];
                        center /= bots.Length;
                        Vector3 bodyPos = (tagger.bodyCollider != null)
                            ? tagger.bodyCollider.transform.position
                            : (GTPlayer.Instance != null ? GTPlayer.Instance.transform.position : Vector3.zero);
                        if (Vector3.Distance(bodyPos, center) <= 2.4f)
                            catapultLaunchAt = Time.realtimeSinceStartup + 0.30f;
                    }
                }
                if (catapultLaunchAt > 0f && Time.realtimeSinceStartup >= catapultLaunchAt)
                {
                    catapultLaunchAt = -1f;
                    Transform refTf = (tagger.bodyCollider != null)
                        ? tagger.bodyCollider.transform
                        : (Camera.main != null ? Camera.main.transform : null);
                    Vector3 fwd = refTf != null ? refTf.forward : Vector3.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude > 0.0001f) fwd.Normalize(); else fwd = Vector3.forward;
                    rb.linearVelocity = fwd * 14f + Vector3.up * 11f;
                    try
                    {
                        tagger.StartVibration(true, 0.65f, 0.10f);
                        tagger.StartVibration(false, 0.65f, 0.10f);
                    }
                    catch { }
                }
            }
            else
            {
                lastCatapultSeqSeen = CatapultSeq;
                catapultLaunchAt = -1f;
            }
        }

        public void FixedTick()
        {
            if (!Summoned || ConnectedClientCount == 0)
            {
                IsRidingConstruct = false;
                if (physicsProxies.Count > 0) ClearPhysicsProxies();
                return;
            }

            TickPlayerConstructPhysics();

            SyncPhysicsProxies(lastPlayerBodyPos, lastPlayerSurfaceY);
            if (physicsProxies.Count == 0) return;

            int mask = MapCollisionMask();
            float gScale = Mathf.Clamp(GravityScale > 0.01f ? GravityScale : 1f, 0.05f, 5f);
            float fdt = Time.fixedDeltaTime;

            foreach (var kv in physicsProxies)
            {
                var proxy = kv.Value;
                if (proxy == null || proxy.Rb == null) continue;
                var rb = proxy.Rb;

                if (proxy.Settled)
                {
                    if (!rb.IsSleeping())
                    {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                    continue;
                }

                rb.linearDamping = GravityEnabled ? 0.18f : 1.05f;
                rb.angularDamping = 0.42f;
                if (GravityEnabled)
                    rb.AddForce(Physics.gravity * gScale, ForceMode.Acceleration);

                Vector3 vel = rb.linearVelocity;
                if (vel.sqrMagnitude > 28f * 28f)
                    rb.linearVelocity = vel.normalized * 28f;

                Vector3 pos = rb.position;
                if (pos.y < lastPlayerSurfaceY - 25f)
                {
                    Vector3 rescueOrigin = new Vector3(pos.x, Mathf.Max(pos.y, lastPlayerSurfaceY) + 35f, pos.z);
                    if (Physics.Raycast(rescueOrigin, Vector3.down, out RaycastHit rescueHit, 140f, mask, QueryTriggerInteraction.Ignore))
                    {
                        rb.position = rescueHit.point + Vector3.up * 0.26f;
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                        proxy.SettleAnchor = rb.position;
                        proxy.SettleTimer = 0f;
                    }
                    continue;
                }

                bool grounded = Physics.SphereCast(pos + Vector3.up * 0.08f, 0.21f, Vector3.down, out RaycastHit gHit, 0.24f, mask, QueryTriggerInteraction.Ignore);
                float spd = rb.linearVelocity.magnitude;
                bool nearAnchor = Vector3.Distance(pos, proxy.SettleAnchor) < 0.05f;

                if (grounded && spd < 0.18f && (!GravityEnabled || gHit.normal.y > 0.96f || nearAnchor))
                {
                    proxy.SettleTimer += fdt;
                    if (proxy.SettleTimer >= 0.45f)
                    {
                        proxy.Settled = true;
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                }
                else if (!nearAnchor)
                {
                    proxy.SettleAnchor = pos;
                    proxy.SettleTimer = 0f;
                }
            }
        }

        private static bool TryRaycastWaterSurfaceY(Vector3 origin, float maxDist, out float waterY)
        {
            waterY = 0f;
            bool found = false;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maxDist, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                bool isWater = col.gameObject.layer == 4;
                if (!isWater)
                {
                    string n = col.name ?? "";
                    if (n.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0)
                        isWater = true;
                    else
                    {
                        string tg = col.tag ?? "";
                        if (tg.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0)
                            isWater = true;
                    }
                }
                if (isWater && (!found || hits[i].point.y > waterY))
                {
                    waterY = hits[i].point.y;
                    found = true;
                }
            }
            return found;
        }

        private void ComputeMapCollisions(
            Vector3 playerBodyPos,
            out float playerFloorY,
            out float playerSurfaceY,
            out bool hasPlayerFloor,
            out float[] slotFloorY,
            out float[] slotSurfaceY,
            out Vector3[] slotColPos,
            out Vector3[] slotColNorm,
            out Vector3[] slotGroundNorm)
        {
            float now = Time.realtimeSinceStartup;
            if (!anyBotPhysics && physicsProxies.Count == 0 && now < nextMapColAt && cachedHasPlayerFloor)
            {
                playerFloorY = cachedPlayerFloorY;
                playerSurfaceY = cachedPlayerSurfaceY;
                hasPlayerFloor = cachedHasPlayerFloor;
                slotFloorY = cachedSlotFloorY;
                slotSurfaceY = cachedSlotSurfaceY;
                slotColPos = cachedSlotColPos;
                slotColNorm = cachedSlotColNorm;
                slotGroundNorm = cachedSlotGroundNorm;
                return;
            }
            nextMapColAt = now + ((anyBotPhysics || physicsProxies.Count > 0) ? 0.05f : 0.10f);

            const float RigStandingHeight = 0.56f;
            const float RigBallHeight = 0.29f;
            const float NoCol = -99999f;
            int mask = MapCollisionMask();

            if (Physics.Raycast(playerBodyPos + Vector3.up * 0.45f, Vector3.down, out RaycastHit pHit, 60f, mask, QueryTriggerInteraction.Ignore))
            {
                playerSurfaceY = pHit.point.y;
                playerFloorY = playerSurfaceY + RigStandingHeight;
                hasPlayerFloor = true;
            }
            else
            {
                playerSurfaceY = playerBodyPos.y - RigStandingHeight;
                playerFloorY = playerBodyPos.y;
                hasPlayerFloor = false;
            }
            if (Mode == 59 && TryRaycastWaterSurfaceY(playerBodyPos + Vector3.up * 2.0f, 60f, out float pWaterY))
            {
                playerSurfaceY = hasPlayerFloor ? Mathf.Max(playerSurfaceY, pWaterY) : pWaterY;
                playerFloorY = playerSurfaceY + RigStandingHeight;
                hasPlayerFloor = true;
            }

            cachedPlayerFloorY = playerFloorY;
            cachedPlayerSurfaceY = playerSurfaceY;
            cachedHasPlayerFloor = hasPlayerFloor;

            int[] slots;
            float[] px, py, pz, vx, vy, vz;
            int[] phys;
            lock (telemetryLock)
            {
                slots = lastBotSlots;
                px = lastBotPx; py = lastBotPy; pz = lastBotPz;
                vx = lastBotVx; vy = lastBotVy; vz = lastBotVz;
                phys = lastBotPhys;
            }

            if (slots == null || slots.Length == 0)
            {
                slotFloorY = cachedSlotFloorY = null;
                slotSurfaceY = cachedSlotSurfaceY = null;
                slotColPos = cachedSlotColPos = null;
                slotColNorm = cachedSlotColNorm = null;
                slotGroundNorm = cachedSlotGroundNorm = null;
                return;
            }

            int maxSlot = 0;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] > maxSlot) maxSlot = slots[i];

            int len = Math.Min(32, maxSlot + 1);
            if (cachedSlotFloorY == null || cachedSlotFloorY.Length != len)
            {
                cachedSlotFloorY = new float[len];
                cachedSlotSurfaceY = new float[len];
                cachedSlotColPos = new Vector3[len];
                cachedSlotColNorm = new Vector3[len];
                cachedSlotGroundNorm = new Vector3[len];
            }
            slotFloorY = cachedSlotFloorY;
            slotSurfaceY = cachedSlotSurfaceY;
            slotColPos = cachedSlotColPos;
            slotColNorm = cachedSlotColNorm;
            slotGroundNorm = cachedSlotGroundNorm;
            for (int i = 0; i < len; i++)
            {
                if (lastColRayValid[i] && cachedSlotSurfaceY != null && i < cachedSlotSurfaceY.Length && cachedSlotSurfaceY[i] > -90000f)
                    continue;
                slotFloorY[i] = NoCol;
                slotSurfaceY[i] = NoCol;
                slotColPos[i] = new Vector3(NoCol, NoCol, NoCol);
                slotColNorm[i] = new Vector3(NoCol, NoCol, NoCol);
                slotGroundNorm[i] = new Vector3(NoCol, NoCol, NoCol);
            }

            for (int i = 0; i < slots.Length; i++)
            {
                int s = slots[i];
                if (s < 0 || s >= len) continue;

                Vector3 bPos = new Vector3(px[i], py[i], pz[i]);
                Vector3 bVel = new Vector3(vx[i], vy[i], vz[i]);
                bool isPhys = phys != null && i < phys.Length && phys[i] != 0;

                if (!isPhys && lastColRayValid[s] &&
                    Mathf.Abs(bPos.x - lastColRayX[s]) < 0.15f &&
                    Mathf.Abs(bPos.z - lastColRayZ[s]) < 0.15f &&
                    Mathf.Abs(bPos.y - lastColRayY[s]) < 0.45f)
                {
                    slotColPos[s] = new Vector3(NoCol, NoCol, NoCol);
                    slotColNorm[s] = new Vector3(NoCol, NoCol, NoCol);
                    continue;
                }

                float surfaceY;
                float groundY;
                Vector3 groundNormal = Vector3.up;
                bool hasGround = false;
                RaycastHit gHit = default;
                if (Physics.Raycast(bPos + Vector3.up * 0.65f, Vector3.down, out RaycastHit directHit, 80f, mask, QueryTriggerInteraction.Ignore) && directHit.normal.y >= 0.35f)
                {
                    gHit = directHit;
                    hasGround = true;
                }
                else if (Physics.Raycast(bPos + Vector3.up * 1.2f, Vector3.down, out RaycastHit highHit, 100f, mask, QueryTriggerInteraction.Ignore))
                {
                    gHit = highHit;
                    hasGround = true;
                }
                lastColRayX[s] = bPos.x;
                lastColRayY[s] = bPos.y;
                lastColRayZ[s] = bPos.z;
                lastColRayValid[s] = hasGround;

                if (hasGround)
                {
                    surfaceY = gHit.point.y;
                    groundY = surfaceY + RigStandingHeight;
                    groundNormal = gHit.normal.sqrMagnitude > 0.01f ? gHit.normal.normalized : Vector3.up;
                }
                else
                {
                    surfaceY = playerSurfaceY;
                    groundY = playerFloorY;
                }
                if (Mode == 59 && TryRaycastWaterSurfaceY(bPos + Vector3.up * 2.0f, 80f, out float sWaterY))
                {
                    surfaceY = Mathf.Max(surfaceY, sWaterY);
                    groundY = surfaceY + RigStandingHeight;
                }

                // Anti-void recovery: if bot went under terrain or deep below the player, probe high above it for the true map surface.
                if (!hasGround || bPos.y < playerSurfaceY - 25f)
                {
                    Vector3 rescueOrigin = new Vector3(bPos.x, Mathf.Max(bPos.y, playerBodyPos.y) + 35f, bPos.z);
                    if (Physics.Raycast(rescueOrigin, Vector3.down, out RaycastHit aboveHit, 140f, mask, QueryTriggerInteraction.Ignore))
                    {
                        surfaceY = aboveHit.point.y;
                        groundY = surfaceY + RigStandingHeight;
                        groundNormal = aboveHit.normal.sqrMagnitude > 0.01f ? aboveHit.normal.normalized : Vector3.up;
                        float liftY = isPhys ? (surfaceY + RigBallHeight) : groundY;
                        slotColPos[s] = new Vector3(bPos.x, liftY, bPos.z);
                        slotColNorm[s] = groundNormal;
                    }
                    else
                    {
                        surfaceY = playerSurfaceY;
                        groundY = playerFloorY;
                        float liftY = isPhys ? (surfaceY + RigBallHeight) : groundY;
                        if (bPos.y < liftY - 0.5f)
                        {
                            slotColPos[s] = new Vector3(bPos.x, liftY, bPos.z);
                            slotColNorm[s] = Vector3.up;
                        }
                    }
                }

                slotSurfaceY[s] = surfaceY;
                slotFloorY[s] = groundY;
                slotGroundNorm[s] = groundNormal;

                // Fallback wall/slope/floor sweep when no active Unity Rigidbody proxy is driving this slot.
                bool hasLiveProxy = physicsProxies.TryGetValue(s, out var activeProxy) && activeProxy != null && activeProxy.Rb != null && activeProxy.Epoch > 0;
                if (!hasLiveProxy && isPhys && bVel.sqrMagnitude > 0.04f)
                {
                    float lookDist = Mathf.Clamp(bVel.magnitude * 0.075f + 0.35f, 0.35f, 2.5f);
                    if (Physics.SphereCast(bPos, 0.25f, bVel.normalized, out RaycastHit wHit, lookDist, mask, QueryTriggerInteraction.Ignore))
                    {
                        Vector3 safe = wHit.point + wHit.normal * 0.29f;
                        if (wHit.normal.y > 0.45f)
                        {
                            float surfBallY = wHit.point.y + RigBallHeight;
                            safe.y = Mathf.Max(safe.y, surfBallY);
                            slotSurfaceY[s] = Mathf.Max(slotSurfaceY[s], wHit.point.y);
                            slotFloorY[s] = Mathf.Max(slotFloorY[s], wHit.point.y + RigStandingHeight);
                        }
                        slotColPos[s] = safe;
                        slotColNorm[s] = wHit.normal;
                    }
                }

                float floorClampY = isPhys ? (surfaceY + RigBallHeight) : groundY;
                if (!hasLiveProxy && slotColPos[s].x <= -90000f && bPos.y < floorClampY - 0.02f)
                {
                    slotColPos[s] = new Vector3(bPos.x, floorClampY, bPos.z);
                    slotColNorm[s] = Vector3.up;
                }
            }
        }

        private void ComputeWallClingTargets(out Vector3[] slotWallPos, out Vector3[] slotWallNormal)
        {
            slotWallPos = null;
            slotWallNormal = null;

            bool anyWall = (Mode == 41);
            if (!anyWall && SlotOverrides.Count > 0)
            {
                foreach (var ov in SlotOverrides.Values)
                {
                    if (ov != null && ov.enabled && ov.action == 43)
                    {
                        anyWall = true;
                        break;
                    }
                }
            }
            if (!anyWall) return;

            int[] slots;
            float[] px, py, pz;
            lock (telemetryLock)
            {
                slots = lastBotSlots;
                px = lastBotPx; py = lastBotPy; pz = lastBotPz;
            }
            if (slots == null || slots.Length == 0) return;

            int maxSlot = 0;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] > maxSlot) maxSlot = slots[i];
            int len = Math.Min(32, maxSlot + 1);
            slotWallPos = new Vector3[len];
            slotWallNormal = new Vector3[len];

            const float NoCol = -99999f;
            for (int i = 0; i < len; i++)
            {
                slotWallPos[i] = new Vector3(NoCol, NoCol, NoCol);
                slotWallNormal[i] = new Vector3(NoCol, NoCol, NoCol);
            }

            int mask = MapCollisionMask();
            for (int i = 0; i < slots.Length; i++)
            {
                int s = slots[i];
                if (s < 0 || s >= len) continue;
                Vector3 origin = new Vector3(px[i], py[i] + 0.1f, pz[i]);
                float bestDist = 6.01f;
                bool found = false;
                Vector3 bestPt = default, bestNorm = default;
                for (int r = 0; r < 8; r++)
                {
                    float ang = r * (Mathf.PI * 0.25f);
                    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    if (Physics.Raycast(origin, dir, out RaycastHit hit, 6.0f, mask, QueryTriggerInteraction.Ignore))
                    {
                        if (Mathf.Abs(hit.normal.y) < 0.45f && hit.distance < bestDist)
                        {
                            bestDist = hit.distance;
                            bestPt = hit.point;
                            bestNorm = hit.normal.normalized;
                            found = true;
                        }
                    }
                }
                if (found)
                {
                    slotWallPos[s] = bestPt;
                    slotWallNormal[s] = bestNorm;
                }
            }
        }

        private void ComputeAiNavPathfinding(
            Vector3 playerBodyPos,
            float playerSurfaceY,
            out Vector3[] slotNavDir,
            out Vector3[] slotNavLookPos)
        {
            slotNavDir = null;
            slotNavLookPos = null;

            bool anyAi = (Mode == 30 || Mode == 38 || Mode == 45 || Mode == 79);
            if (!anyAi && SlotOverrides.Count > 0)
            {
                foreach (var ov in SlotOverrides.Values)
                {
                    if (ov != null && ov.enabled && (ov.action == 32 || ov.action == 40 || ov.action == 81))
                    {
                        anyAi = true;
                        break;
                    }
                }
            }
            bool guiOpen = config != null && config.AiLoggingGuiEnabled;
            if (!anyAi && !guiOpen)
            {
                AiNavDebug.HasLeadBot = false;
                AiNavDebug.HasGoal = false;
                AiNavDebug.StateLabel = "idle";
                return;
            }

            int[] slots;
            float[] px, py, pz;
            float[] rx, ry, rz, rw;
            int[] actors;
            lock (telemetryLock)
            {
                slots = lastBotSlots;
                px = lastBotPx; py = lastBotPy; pz = lastBotPz;
                rx = lastBotRx; ry = lastBotRy; rz = lastBotRz; rw = lastBotRw;
                actors = lastBotActors;
            }

            // Always gather live real-player positions relative to lead bot (or local player if no bots spawned yet)
            Vector3 refPos = playerBodyPos;
            Vector3 refFwd = Vector3.forward;
            try
            {
                if (Camera.main != null)
                {
                    Vector3 cf = Camera.main.transform.forward;
                    cf.y = 0f;
                    if (cf.sqrMagnitude > 0.01f) refFwd = cf.normalized;
                }
            }
            catch { }

            bool hasLeadBot = false;
            int leadActorNr = -1;
            if (slots != null && slots.Length > 0 && px != null && px.Length > 0)
            {
                refPos = new Vector3(px[0], py[0], pz[0]);
                hasLeadBot = true;
                if (actors != null && actors.Length > 0) leadActorNr = actors[0];
                if (rx != null && rx.Length > 0 && rw != null && rw.Length > 0)
                {
                    Quaternion bq = new Quaternion(rx[0], ry[0], rz[0], rw[0]);
                    float qSq = bq.x * bq.x + bq.y * bq.y + bq.z * bq.z + bq.w * bq.w;
                    if (qSq > 0.1f && !float.IsNaN(qSq))
                    {
                        Vector3 bf = bq * Vector3.forward;
                        bf.y = 0f;
                        if (bf.sqrMagnitude > 0.01f) refFwd = bf.normalized;
                    }
                }
            }
            Vector3 refRight = new Vector3(refFwd.z, 0f, -refFwd.x);

            // Build infected set once so we know if lead bot is lava / which players are lava
            var infectedSet = new HashSet<int>();
            try
            {
                int[] inf = GetCurrentInfectedActors();
                if (inf != null)
                    for (int k = 0; k < inf.Length; k++) infectedSet.Add(inf[k]);
            }
            catch { }

            var botActorSet = new HashSet<int>();
            if (actors != null)
                for (int k = 0; k < actors.Length; k++)
                    if (actors[k] > 0) botActorSet.Add(actors[k]);

            var nearbyList = AiNavDebug.NearbyPlayers;
            nearbyList.Clear();
            bool leadIsLava = leadActorNr > 0 && infectedSet.Contains(leadActorNr);
            NearbyPlayerInfo manualTarget = null;
            NearbyPlayerInfo recentSpeakerTarget = null;
            NearbyPlayerInfo nearestUntagged = null;
            float bestUntaggedDist = float.MaxValue;
            float now = Time.realtimeSinceStartup;
            bool speakerRecent = !string.IsNullOrEmpty(AiLastSpeaker) && (now - AiLastSpeakerAt) < 12f;

            try
            {
                var rigs = UnityEngine.Object.FindObjectsByType<VRRig>(FindObjectsSortMode.None);
                for (int i = 0; i < rigs.Length; i++)
                {
                    VRRig rig = rigs[i];
                    if (rig == null) continue;
                    var creator = rig.creator;
                    int actorNr = creator != null ? creator.ActorNumber : -1;
                    if (actorNr > 0 && botActorSet.Contains(actorNr)) continue;
                    if (rig == VRRig.LocalRig && !hasLeadBot) continue;

                    string nm = (creator != null && !string.IsNullOrWhiteSpace(creator.NickName))
                        ? creator.NickName
                        : (rig == VRRig.LocalRig ? (PhotonNetwork.LocalPlayer?.NickName ?? "You") : "Player");
                    Vector3 pos = rig.transform.position;
                    Vector3 d = pos - refPos;
                    float dist = d.magnitude;
                    bool isLava = actorNr > 0 && infectedSet.Contains(actorNr);

                    Vector3 dFlat = new Vector3(d.x, 0f, d.z);
                    float fDot = dFlat.sqrMagnitude > 0.01f ? Vector3.Dot(dFlat.normalized, refFwd) : 1f;
                    float rDot = dFlat.sqrMagnitude > 0.01f ? Vector3.Dot(dFlat.normalized, refRight) : 0f;
                    string horiz = fDot > 0.55f ? "in front of me" : fDot < -0.55f ? "behind me" : (rDot >= 0f ? "on my right" : "on my left");
                    string vert = d.y > 1.8f ? ", up high" : d.y < -1.6f ? ", down below" : "";

                    var info = new NearbyPlayerInfo
                    {
                        ActorNr = actorNr,
                        Name = nm,
                        Position = pos,
                        Distance = dist,
                        RelativeDesc = $"{dist:0} m {horiz}{vert}",
                        IsLava = isLava
                    };
                    nearbyList.Add(info);

                    if (ManualWalkToActorNr > 0 && actorNr == ManualWalkToActorNr)
                        manualTarget = info;
                    if (speakerRecent && string.Equals(nm, AiLastSpeaker, StringComparison.OrdinalIgnoreCase))
                        recentSpeakerTarget = info;
                    if (!isLava && dist < bestUntaggedDist && dist > 0.5f)
                    {
                        bestUntaggedDist = dist;
                        nearestUntagged = info;
                    }
                }
            }
            catch { }
            nearbyList.Sort((a, b) => a.Distance.CompareTo(b.Distance));

            // Compact spatial context pushed to BotEngine for local LLM situational awareness
            var ctxSb = new System.Text.StringBuilder(160);
            ctxSb.Append("Room=").Append(string.IsNullOrEmpty(EngineRoom) ? "Offline" : EngineRoom);
            ctxSb.Append(" Zone=").Append(CurrentZoneName());
            ctxSb.Append(" Action=").Append(AiNavDebug.StateLabel);
            if (nearbyList.Count > 0)
            {
                ctxSb.Append(" Nearby: ");
                int take = Math.Min(4, nearbyList.Count);
                for (int i = 0; i < take; i++)
                {
                    if (i > 0) ctxSb.Append(", ");
                    var np = nearbyList[i];
                    ctxSb.Append(np.Name).Append(np.IsLava ? "(lava)" : "").Append($"({np.RelativeDesc})");
                }
            }
            AiSpatialContext = ctxSb.ToString();

            AiNavDebug.LeadBotPos = refPos;
            AiNavDebug.LeadBotForward = refFwd;
            AiNavDebug.HasLeadBot = hasLeadBot;

            if (!anyAi || slots == null || slots.Length == 0)
            {
                AiNavDebug.HasGoal = false;
                AiNavDebug.Waypoints.Clear();
                AiNavDebug.PathCount = 0;
                if (Mode == 45) AiNavDebug.StateLabel = AiIsSpeaking ? $"talking to {AiLastSpeaker}" : "standing & listening";
                return;
            }

            int maxSlot = 0;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] > maxSlot) maxSlot = slots[i];
            int len = Math.Min(32, maxSlot + 1);
            slotNavDir = new Vector3[len];
            slotNavLookPos = new Vector3[len];

            const float NoNav = -99999f;
            for (int i = 0; i < len; i++)
                slotNavLookPos[i] = new Vector3(NoNav, NoNav, NoNav);

            int mask = MapCollisionMask();
            bool loggedLead = false;

            for (int i = 0; i < slots.Length; i++)
            {
                int s = slots[i];
                if (s < 0 || s >= len) continue;

                int effMode = Mode;
                if (SlotOverrides.TryGetValue(s, out var ov) && ov != null && ov.enabled && ov.action >= 0)
                    effMode = ov.action == 32 ? 30 : (ov.action == 40 ? 38 : (ov.action == 81 ? 79 : -1));
                if (effMode != 30 && effMode != 38 && effMode != 79) continue;

                Vector3 botPos = new Vector3(px[i], py[i], pz[i]);
                if (!aiNavAgents.TryGetValue(s, out var ag))
                {
                    ag = new AiNavAgent { LastPos = botPos };
                    aiNavAgents[s] = ag;
                }

                float movedSq = (new Vector2(botPos.x - ag.LastPos.x, botPos.z - ag.LastPos.z)).sqrMagnitude;
                ag.LastPos = botPos;
                if (movedSq < 0.0004f) ag.StuckTimer += 0.05f;
                else ag.StuckTimer = Mathf.Max(0f, ag.StuckTimer - 0.07f);

                bool forceGoalReplan = false;
                if (effMode == 38)
                {
                    int stopIdx = Mathf.Clamp(TourStopIndex, 0, ForestTourLandmarks.Length - 1);
                    Vector3 lm = ForestTourLandmarks[stopIdx];
                    Vector3 goal = (Vector3.Distance(playerBodyPos, ForestTourLandmarks[0]) <= 50f)
                        ? lm
                        : (playerBodyPos + (lm - ForestTourLandmarks[0]) * 0.45f);
                    ag.GoalPos = goal;
                    ag.HasGoal = true;
                    ag.StateLabel = $"tour: {TourStopLabels[stopIdx]}";
                }
                else if (manualTarget != null)
                {
                    ag.GoalPos = manualTarget.Position;
                    ag.HasGoal = true;
                    ag.StateLabel = $"walking to {manualTarget.Name}";
                }
                else if (AiIsSpeaking && recentSpeakerTarget != null)
                {
                    ag.GoalPos = recentSpeakerTarget.Position;
                    ag.HasGoal = true;
                    ag.StateLabel = $"talking to {recentSpeakerTarget.Name}";
                }
                else if (recentSpeakerTarget != null && recentSpeakerTarget.Distance > 2.2f && recentSpeakerTarget.Distance < 25f)
                {
                    ag.GoalPos = recentSpeakerTarget.Position;
                    ag.HasGoal = true;
                    ag.StateLabel = $"approaching {recentSpeakerTarget.Name}";
                }
                else if (leadIsLava && nearestUntagged != null)
                {
                    ag.GoalPos = nearestUntagged.Position;
                    ag.HasGoal = true;
                    ag.StateLabel = $"chasing {nearestUntagged.Name}";
                }
                else
                {
                    bool reachedGoal = ag.HasGoal && new Vector2(ag.GoalPos.x - botPos.x, ag.GoalPos.z - botPos.z).magnitude < 1.35f;
                    if (!ag.HasGoal || reachedGoal || ag.StuckTimer > 1.25f || now >= ag.NextGoalAt)
                    {
                        if (ag.StuckTimer > 1.25f) ag.StateLabel = "rerouting";
                        ag.StuckTimer = 0f;
                        forceGoalReplan = true;
                        // Alternate between visiting real lobby players and exploring walkable map spots
                        if (nearbyList.Count > 0 && UnityEngine.Random.value < 0.55f)
                        {
                            var pick = nearbyList[UnityEngine.Random.Range(0, Math.Min(nearbyList.Count, 5))];
                            ag.GoalPos = pick.Position;
                            ag.StateLabel = $"visiting {pick.Name}";
                        }
                        else
                        {
                            ag.GoalPos = PickAiRoamGoal(playerBodyPos, playerSurfaceY, botPos, s, mask);
                            ag.StateLabel = "wandering";
                        }
                        ag.HasGoal = true;
                        ag.NextGoalAt = now + UnityEngine.Random.Range(5.0f, 9.5f);
                    }
                }

                float goalShift = Vector2.Distance(new Vector2(ag.GoalPos.x, ag.GoalPos.z), new Vector2(ag.LastPlannedGoal.x, ag.LastPlannedGoal.z));
                if (forceGoalReplan || now >= ag.NextPathAt || ag.Waypoints.Count == 0 || goalShift > 1.2f || ag.StuckTimer > 0.75f)
                {
                    var swPlan = System.Diagnostics.Stopwatch.StartNew();
                    ag.NextPathAt = now + 0.25f;
                    ag.LastPlannedGoal = ag.GoalPos;
                    BuildAiGridAStarPath(botPos, ag.GoalPos, mask, ag.Waypoints);
                    ag.WpIndex = 0;
                    ag.LastPlanMs = (float)swPlan.Elapsed.TotalMilliseconds;
                }

                while (ag.WpIndex < ag.Waypoints.Count - 1)
                {
                    Vector3 wp = ag.Waypoints[ag.WpIndex];
                    float wd = new Vector2(wp.x - botPos.x, wp.z - botPos.z).magnitude;
                    if (wd < 0.85f) ag.WpIndex++;
                    else break;
                }

                Vector3 lookTarget = ag.WpIndex < ag.Waypoints.Count ? ag.Waypoints[ag.WpIndex] : ag.GoalPos;
                Vector3 toWp = lookTarget - botPos;
                toWp.y = 0f;
                float dist = toWp.magnitude;

                if (!loggedLead)
                {
                    loggedLead = true;
                    AiNavDebug.GoalPos = ag.GoalPos;
                    AiNavDebug.HasGoal = ag.HasGoal;
                    AiNavDebug.StateLabel = ag.StateLabel;
                    AiNavDebug.GoalDistMeters = Vector2.Distance(new Vector2(botPos.x, botPos.z), new Vector2(ag.GoalPos.x, ag.GoalPos.z));
                    AiNavDebug.StuckTimer = ag.StuckTimer;
                    AiNavDebug.LastPlanMs = ag.LastPlanMs;
                    AiNavDebug.Waypoints.Clear();
                    for (int wi = ag.WpIndex; wi < ag.Waypoints.Count; wi++)
                        AiNavDebug.Waypoints.Add(ag.Waypoints[wi]);
                    AiNavDebug.PathCount = AiNavDebug.Waypoints.Count;
                    AiNavDebug.MapAlertText = ag.StuckTimer > 0.65f ? "BANANABOT LOOKS AT THE MAP: finding a way out" : (ag.StateLabel.StartsWith("chasing") ? $"HUNTING: {ag.StateLabel.Substring(8)}" : "");
                }

                if (dist < 0.2f)
                {
                    slotNavDir[s] = Vector3.zero;
                    slotNavLookPos[s] = lookTarget;
                    continue;
                }

                Vector3 desired = toWp / dist;
                // Add gentle separation away from other bots so squads don't stack inside each other
                Vector3 sep = Vector3.zero;
                for (int bi = 0; bi < slots.Length; bi++)
                {
                    if (bi == i) continue;
                    Vector3 diff = new Vector3(botPos.x - px[bi], 0f, botPos.z - pz[bi]);
                    float dSq = diff.sqrMagnitude;
                    if (dSq > 0.001f && dSq < 1.15f * 1.15f)
                        sep += diff.normalized * (1.15f - Mathf.Sqrt(dSq)) * 0.45f;
                }
                if (sep.sqrMagnitude > 0.001f)
                    desired = (desired + sep).normalized;

                Vector3 steered = SteerWithWhiskers(botPos, desired, mask);
                float throttle = Mathf.Clamp01(dist > 1.2f ? 1.0f : dist / 1.2f);
                slotNavDir[s] = new Vector3(steered.x, throttle, steered.z);
                slotNavLookPos[s] = lookTarget;
            }
        }

        private Vector3 PickAiRoamGoal(Vector3 playerPos, float playerSurfY, Vector3 botPos, int slot, int mask)
        {
            // Periodically pick a nearby walkable spot around the player or random map point so AI explores naturally.
            float seedBase = Time.realtimeSinceStartup * 0.73f + slot * 2.17f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                bool towardPlayer = (attempt == 0 && UnityEngine.Random.value < 0.40f);
                float angle = towardPlayer
                    ? UnityEngine.Random.Range(0f, Mathf.PI * 2f)
                    : (seedBase + attempt * 1.13f + UnityEngine.Random.Range(-0.5f, 0.5f));
                float radius = towardPlayer
                    ? UnityEngine.Random.Range(2.0f, 4.5f)
                    : UnityEngine.Random.Range(4.0f, 11.5f);
                Vector3 center = towardPlayer ? playerPos : botPos;
                Vector3 probe = new Vector3(
                    center.x + Mathf.Cos(angle) * radius,
                    Mathf.Max(center.y, playerSurfY + 0.6f) + 3.0f,
                    center.z + Mathf.Sin(angle) * radius);
                if (TrySampleWalkableGround(probe, playerSurfY + 4.5f, mask, out Vector3 hitPos))
                {
                    if (Mathf.Abs(hitPos.y - (botPos.y - 0.56f)) <= 4.5f)
                        return hitPos;
                }
            }
            return new Vector3(playerPos.x + Mathf.Cos(seedBase) * 2.5f, playerSurfY, playerPos.z + Mathf.Sin(seedBase) * 2.5f);
        }

        private static bool TrySampleWalkableGround(Vector3 probeAbove, float refY, int mask, out Vector3 groundPoint)
        {
            groundPoint = Vector3.zero;
            if (!Physics.Raycast(probeAbove, Vector3.down, out RaycastHit hit, 12f, mask, QueryTriggerInteraction.Ignore))
                return false;
            if (hit.normal.y < 0.58f) return false;
            if (Mathf.Abs(hit.point.y - refY) > 6.5f) return false;
            groundPoint = hit.point;
            return true;
        }

        private static bool CanStepBetween(Vector3 fromGround, Vector3 toGround, int mask)
        {
            if (Mathf.Abs(toGround.y - fromGround.y) > 0.95f) return false;
            Vector3 p0 = fromGround + Vector3.up * 0.45f;
            Vector3 p1 = toGround + Vector3.up * 0.45f;
            Vector3 delta = p1 - p0;
            float dist = delta.magnitude;
            if (dist < 0.05f) return true;
            return !Physics.SphereCast(p0, 0.22f, delta / dist, out _, dist, mask, QueryTriggerInteraction.Ignore);
        }

        private static void BuildAiGridAStarPath(Vector3 startWorld, Vector3 goalWorld, int mask, List<Vector3> outPath)
        {
            outPath.Clear();
            const float cell = 0.85f;
            const int maxExpansions = 160;
            const int searchRadius = 18;

            float refY = startWorld.y - 0.56f;
            Vector3 startGround = new Vector3(startWorld.x, refY, startWorld.z);
            if (TrySampleWalkableGround(startWorld + Vector3.up * 1.2f, refY, mask, out Vector3 sg))
                startGround = sg;

            int gx = Mathf.RoundToInt((goalWorld.x - startGround.x) / cell);
            int gz = Mathf.RoundToInt((goalWorld.z - startGround.z) / cell);
            int goalKey = PackGridKey(gx, gz);
            int startKey = PackGridKey(0, 0);
            if (startKey == goalKey)
            {
                outPath.Add(goalWorld);
                return;
            }

            var open = new List<int>(64) { startKey };
            var closed = new HashSet<int>();
            var cameFrom = new Dictionary<int, int>(64);
            var gScore = new Dictionary<int, float>(64) { [startKey] = 0f };
            var fScore = new Dictionary<int, float>(64) { [startKey] = Mathf.Sqrt(gx * gx + gz * gz) };
            var groundCache = new Dictionary<int, Vector3>(64) { [startKey] = startGround };

            int bestKey = startKey;
            float bestH = fScore[startKey];
            int expansions = 0;

            while (open.Count > 0 && expansions < maxExpansions)
            {
                int bestIdx = 0;
                float bestF = float.MaxValue;
                for (int i = 0; i < open.Count; i++)
                {
                    int k = open[i];
                    float f = fScore.TryGetValue(k, out float fv) ? fv : float.MaxValue;
                    if (f < bestF) { bestF = f; bestIdx = i; }
                }

                int cur = open[bestIdx];
                open.RemoveAt(bestIdx);
                if (cur == goalKey) { bestKey = cur; break; }
                if (!closed.Add(cur)) continue;
                expansions++;

                UnpackGridKey(cur, out int cx, out int cz);
                Vector3 curGround = groundCache[cur];
                float curG = gScore[cur];

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + AiNbrDx[d];
                    int nz = cz + AiNbrDz[d];
                    if (Mathf.Abs(nx) > searchRadius || Mathf.Abs(nz) > searchRadius) continue;
                    int nk = PackGridKey(nx, nz);
                    if (closed.Contains(nk)) continue;

                    if (!groundCache.TryGetValue(nk, out Vector3 nGround))
                    {
                        Vector3 probe = new Vector3(startGround.x + nx * cell, curGround.y + 1.8f, startGround.z + nz * cell);
                        if (!TrySampleWalkableGround(probe, curGround.y, mask, out nGround))
                        {
                            closed.Add(nk);
                            continue;
                        }
                        groundCache[nk] = nGround;
                    }

                    if (!CanStepBetween(curGround, nGround, mask)) continue;

                    float stepCost = (d >= 4) ? 1.414f : 1.0f;
                    float slopePenalty = Mathf.Abs(nGround.y - curGround.y) * 0.6f;
                    float tentG = curG + stepCost + slopePenalty;
                    if (!gScore.TryGetValue(nk, out float prevG) || tentG < prevG)
                    {
                        cameFrom[nk] = cur;
                        gScore[nk] = tentG;
                        float h = Mathf.Sqrt((gx - nx) * (gx - nx) + (gz - nz) * (gz - nz));
                        fScore[nk] = tentG + h;
                        if (h < bestH) { bestH = h; bestKey = nk; }
                        if (!open.Contains(nk)) open.Add(nk);
                    }
                }
            }

            // Reconstruct path from bestKey back to startKey
            var rev = new List<Vector3>(16);
            int trace = bestKey;
            int guard = 0;
            while (trace != startKey && guard++ < 64)
            {
                if (groundCache.TryGetValue(trace, out Vector3 pt))
                    rev.Add(pt);
                if (!cameFrom.TryGetValue(trace, out trace)) break;
            }
            for (int i = rev.Count - 1; i >= 0; i--)
                outPath.Add(rev[i]);
            SmoothPathWithLineOfSight(outPath, mask);
            if (outPath.Count == 0)
                outPath.Add(goalWorld);
        }

        private static void SmoothPathWithLineOfSight(List<Vector3> path, int mask)
        {
            if (path.Count <= 2) return;
            int i = 0;
            while (i < path.Count - 2)
            {
                if (CanStepBetween(path[i], path[i + 2], mask))
                    path.RemoveAt(i + 1);
                else
                    i++;
            }
        }

        private static Vector3 SteerWithWhiskers(Vector3 botPos, Vector3 desired, int mask)
        {
            float[] anglesDeg = { 0f, 22f, -22f, 45f, -45f, 72f, -72f, 100f, -100f };
            Vector3 origin = botPos + Vector3.up * 0.05f;
            float bestScore = -10f;
            Vector3 bestDir = desired;

            for (int i = 0; i < anglesDeg.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, anglesDeg[i], 0f) * desired;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.001f) continue;
                dir.Normalize();

                float score = Vector3.Dot(dir, desired);
                if (Physics.SphereCast(origin, 0.24f, dir, out RaycastHit hit, 1.55f, mask, QueryTriggerInteraction.Ignore))
                    score -= (1.55f - hit.distance) * 1.35f;

                // Penalize steep drop-offs ahead so bot stays on walkable ledges.
                Vector3 ahead = botPos + dir * 1.05f + Vector3.up * 0.6f;
                if (!Physics.Raycast(ahead, Vector3.down, out RaycastHit dropHit, 2.4f, mask, QueryTriggerInteraction.Ignore) || dropHit.normal.y < 0.55f)
                    score -= 0.90f;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestDir = dir;
                }
            }
            return bestDir;
        }

        private static int PackGridKey(int x, int z) => ((x + 128) << 8) | (z + 128);
        private static void UnpackGridKey(int key, out int x, out int z)
        {
            x = (key >> 8) - 128;
            z = (key & 0xFF) - 128;
        }

        private SlotOverridePayload[] BuildSlotOverrideArray()
        {
            if (SlotOverrides.Count == 0) return null;
            int n = Math.Max(1, BotCount);
            var arr = new SlotOverridePayload[n];
            for (int i = 0; i < n; i++)
            {
                if (SlotOverrides.TryGetValue(i, out var ov) && ov != null && ov.enabled)
                    arr[i] = ov;
                else
                    arr[i] = new SlotOverridePayload { enabled = false, useGlobalTarget = true, emote = -1, rigPosePreset = -1, handGesture = -1 };
            }
            return arr;
        }

        private Vector3[] BuildSlotArray()
        {
            if (SlotTargets.Count == 0) return null;
            int max = 0;
            foreach (int k in SlotTargets.Keys) if (k > max) max = k;
            var arr = new Vector3[max + 1];
            for (int i = 0; i <= max; i++)
                arr[i] = SlotTargets.TryGetValue(i, out Vector3 v) ? v : new Vector3(float.NaN, 0f, 0f);
            return arr;
        }

        private Quaternion[] BuildSlotRotationsArray()
        {
            if (SlotRotations.Count == 0) return null;
            int max = 0;
            foreach (int k in SlotRotations.Keys) if (k > max) max = k;
            var arr = new Quaternion[max + 1];
            for (int i = 0; i <= max; i++)
                arr[i] = SlotRotations.TryGetValue(i, out Quaternion q) ? q : default;
            return arr;
        }

        private int GetColorRpcIndex()
        {
            if (cachedColorRpcIndex != -2) return cachedColorRpcIndex;
            try { cachedColorRpcIndex = PhotonNetwork.PhotonServerSettings.RpcList.IndexOf("RPC_InitializeNoobMaterial"); }
            catch { cachedColorRpcIndex = -1; }
            return cachedColorRpcIndex;
        }

        private int GetReportTagRpcIndex()
        {
            if (cachedReportTagRpcIndex != -2) return cachedReportTagRpcIndex;
            try { cachedReportTagRpcIndex = PhotonNetwork.PhotonServerSettings.RpcList.IndexOf("RPC_ReportTag"); }
            catch { cachedReportTagRpcIndex = -1; }
            return cachedReportTagRpcIndex;
        }

        private static int GetActiveGameModeViewId()
        {
            try
            {
                if (!PhotonNetwork.InRoom)
                {
                    cachedGameModeSerializer = null;
                    return 0;
                }
                if (!activeNetHandlerFieldResolved)
                {
                    activeNetHandlerFieldResolved = true;
                    activeNetHandlerField = typeof(GameMode).GetField("activeNetworkHandler",
                        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                }
                var ser = activeNetHandlerField?.GetValue(null) as GameModeSerializer;
                if (ser == null)
                {
                    if (cachedGameModeSerializer == null && Time.realtimeSinceStartup >= nextGameModeScanAt)
                    {
                        nextGameModeScanAt = Time.realtimeSinceStartup + 3.0f;
                        cachedGameModeSerializer = UnityEngine.Object.FindFirstObjectByType<GameModeSerializer>();
                    }
                    ser = cachedGameModeSerializer;
                }
                else
                {
                    cachedGameModeSerializer = ser;
                }
                if (ser != null && ser.NetView != null && ser.NetView.GetView != null)
                    return ser.NetView.GetView.ViewID;
            }
            catch { }
            return 0;
        }

        private static int[] GetCurrentInfectedActors()
        {
            try
            {
                if (!PhotonNetwork.InRoom)
                {
                    cachedInfectedActors = Array.Empty<int>();
                    return cachedInfectedActors;
                }
                float now = Time.realtimeSinceStartup;
                if (now < nextInfectedScanAt)
                    return cachedInfectedActors;
                nextInfectedScanAt = now + 0.15f;

                var list = new List<int>(16);
                var allPlayers = NetworkSystem.Instance != null ? NetworkSystem.Instance.AllNetPlayers : null;
                if (allPlayers != null)
                {
                    for (int i = 0; i < allPlayers.Length; i++)
                    {
                        var np = allPlayers[i];
                        if (np != null && np.ActorNumber > 0 && GameMode.LocalIsTagged(np))
                            list.Add(np.ActorNumber);
                    }
                }
                else if (VRRigCache.ActiveRigs != null)
                {
                    foreach (var rig in VRRigCache.ActiveRigs)
                    {
                        if (rig != null && rig.Creator != null && rig.Creator.ActorNumber > 0 && GameMode.LocalIsTagged(rig.Creator))
                            list.Add(rig.Creator.ActorNumber);
                    }
                }
                cachedInfectedActors = list.Count > 0 ? list.ToArray() : Array.Empty<int>();
                return cachedInfectedActors;
            }
            catch { return Array.Empty<int>(); }
        }

        public static bool IsActorCurrentlyTagged(int actorNr)
        {
            if (actorNr <= 0) return false;
            var arr = GetCurrentInfectedActors();
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] == actorNr) return true;
            return false;
        }

        private EngineConfigPayload BuildEngineConfig()
        {
            float now = Time.realtimeSinceStartup;
            bool isConn = false;
            string curRoom = "";
            try
            {
                isConn = PhotonNetwork.IsConnected;
                if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
                    curRoom = PhotonNetwork.CurrentRoom.Name ?? "";
            }
            catch { }

            if (cachedEngineConfig != null && now < nextEngineConfigRefreshAt &&
                isConn == cachedEngineConfigConnected &&
                string.Equals(curRoom, cachedEngineConfigRoom, StringComparison.Ordinal))
            {
                return cachedEngineConfig;
            }
            nextEngineConfigRefreshAt = now + 2.0f;
            cachedEngineConfigConnected = isConn;
            cachedEngineConfigRoom = curRoom;

            string punAppId = PhotonAuthenticatorSettings.PunAppId;
            string voiceAppId = PhotonAuthenticatorSettings.VoiceAppId;
            string nscAppVer = null;
            try
            {
                if (!cachedNscResolved)
                {
                    cachedNscResolved = true;
                    Type tNsc = AccessTools.TypeByName("NetworkSystemConfig");
                    cachedNscAppVerProp = tNsc != null ? AccessTools.Property(tNsc, "AppVersion") : null;
                }
                if (cachedNscAppVerProp != null)
                    nscAppVer = cachedNscAppVerProp.GetValue(null, null) as string;
            }
            catch { }

            string livePunAppVer = null;
            string liveAuthAppVer = null;
            try
            {
                var ss = PhotonNetwork.PhotonServerSettings;
                var lbc = PhotonNetwork.NetworkingClient;
                if (lbc != null && !string.IsNullOrEmpty(lbc.AppId))
                    punAppId = lbc.AppId;
                else if (ss != null && ss.AppSettings != null && !string.IsNullOrEmpty(ss.AppSettings.AppIdRealtime))
                    punAppId = ss.AppSettings.AppIdRealtime;

                if (ss != null && ss.AppSettings != null && !string.IsNullOrEmpty(ss.AppSettings.AppIdVoice))
                    voiceAppId = ss.AppSettings.AppIdVoice;

                if (isConn && lbc != null && !string.IsNullOrEmpty(lbc.AppVersion))
                    livePunAppVer = lbc.AppVersion;
                else if (!string.IsNullOrEmpty(PhotonNetwork.GameVersion))
                    livePunAppVer = PhotonNetwork.GameVersion;
                else if (!string.IsNullOrEmpty(nscAppVer))
                    livePunAppVer = nscAppVer;
                else if (ss != null && ss.AppSettings != null && !string.IsNullOrEmpty(ss.AppSettings.AppVersion))
                    livePunAppVer = ss.AppSettings.AppVersion;

                if (lbc != null && lbc.AuthValues != null && lbc.AuthValues.AuthPostData is IDictionary<string, object> authData)
                {
                    if (authData.TryGetValue("AppVersion", out object avObj) && avObj is string avStr && !string.IsNullOrEmpty(avStr))
                        liveAuthAppVer = avStr;
                }
            }
            catch { }

            if (string.IsNullOrEmpty(liveAuthAppVer))
                liveAuthAppVer = !string.IsNullOrEmpty(nscAppVer) ? nscAppVer : livePunAppVer;
            string liveVoiceAppVer = liveAuthAppVer;

            string diag = $"appId={punAppId ?? ""} punVer={livePunAppVer ?? ""} authVer={liveAuthAppVer ?? ""}";
            if (!string.Equals(diag, lastLoggedPhotonDiag, StringComparison.Ordinal))
            {
                lastLoggedPhotonDiag = diag;
                try { UnityEngine.Debug.Log("[BananaBotMenu] Photon live config: " + diag); } catch { }
            }

            cachedEngineConfig = new EngineConfigPayload
            {
                photonAppId = punAppId,
                photonVoiceAppId = voiceAppId,
                photonAppVersion = livePunAppVer,
                photonVoiceAppVersion = liveVoiceAppVer,
                photonAuthAppVersion = liveAuthAppVer,
                playfabTitleId = PlayFabAuthenticatorSettings.TitleId,
                authApiBase = PlayFabAuthenticatorSettings.AuthApiBaseUrl,
                mothershipBase = MothershipClientApiUnity.MothershipBaseUrl,
                mothershipEnvId = MothershipClientApiUnity.EnvironmentId,
                mothershipDeploymentId = MothershipClientApiUnity.DeploymentId,
                steamAppId = GetSteamAppId(),
                regions = GetLiveRegions()
            };
            return cachedEngineConfig;
        }

        private string[] GetLiveRegions()
        {
            try
            {
                var ns = NetworkSystem.Instance;
                if (ns != null && ns.regionNames != null && ns.regionNames.Length > 0)
                    cachedRegions = ns.regionNames;
            }
            catch { }
            return cachedRegions;
        }

        private string GetSteamAppId()
        {
            if (cachedSteamAppId != null) return cachedSteamAppId;
            cachedSteamAppId = "1533390";
            try
            {
                string exeDir = Path.GetDirectoryName(Application.dataPath);
                string idFile = exeDir != null ? Path.Combine(exeDir, "steam_appid.txt") : null;
                if (idFile != null && File.Exists(idFile))
                {
                    string v = File.ReadAllText(idFile).Trim();
                    if (!string.IsNullOrEmpty(v)) cachedSteamAppId = v;
                }
            }
            catch { }
            return cachedSteamAppId;
        }

        private static string NormalizeRegion(string r)
        {
            if (string.IsNullOrEmpty(r)) return r;
            int slash = r.IndexOf('/');
            return slash > 0 ? r.Substring(0, slash) : r;
        }

        private static string CurrentZoneName()
        {
            try
            {
                var zm = ZoneManagement.instance;
                if (zm != null && zm.activeZones != null && zm.activeZones.Count > 0)
                    return zm.activeZones[0].ToString().ToLowerInvariant();
            }
            catch { }
            return "forest";
        }

        private int[] CollectRoomActorNrs()
        {
            bool inRoom = PhotonNetwork.InRoom;
            int pCount = (inRoom && PhotonNetwork.CurrentRoom != null) ? PhotonNetwork.CurrentRoom.PlayerCount : 0;
            float now = Time.realtimeSinceStartup;
            if (inRoom == cachedRoomActorsInRoom && pCount == cachedRoomActorsCount && now < nextRoomActorsRefreshAt)
                return cachedRoomActorNrs;

            cachedRoomActorsInRoom = inRoom;
            cachedRoomActorsCount = pCount;
            nextRoomActorsRefreshAt = now + 0.5f;

            if (!inRoom)
            {
                cachedRoomActorNrs = Array.Empty<int>();
                return cachedRoomActorNrs;
            }
            try
            {
                var plist = PhotonNetwork.PlayerList;
                if (plist == null || plist.Length == 0)
                {
                    cachedRoomActorNrs = Array.Empty<int>();
                    return cachedRoomActorNrs;
                }
                int n = Mathf.Min(plist.Length, 20);
                var actors = new int[n];
                int k = 0;
                for (int i = 0; i < plist.Length && k < n; i++)
                {
                    if (plist[i] != null && plist[i].ActorNumber > 0)
                        actors[k++] = plist[i].ActorNumber;
                }
                if (k == n)
                {
                    cachedRoomActorNrs = actors;
                    return cachedRoomActorNrs;
                }
                var trimmed = new int[k];
                Array.Copy(actors, trimmed, k);
                cachedRoomActorNrs = trimmed;
                return cachedRoomActorNrs;
            }
            catch
            {
                cachedRoomActorNrs = Array.Empty<int>();
                return cachedRoomActorNrs;
            }
        }

        public void Dispose()
        {
            DisposeVisualMods();
            RestoreStealthBotRenderers();
            CleanupSnowBurstGunPointer();
            ClearPhysicsProxies();
            BananaLegsWalkSim.ClearLocalEmoteFrame();
            BananaEmoteWheel.StopLocalSoloEmote();
            try
            {
                byte[] quitBytes = Encoding.UTF8.GetBytes("{\"t\":\"quit\"}\n");
                lock (clients)
                {
                    foreach (var tcp in clients)
                    {
                        try
                        {
                            if (tcp.Connected)
                            {
                                tcp.SendTimeout = 50;
                                tcp.GetStream().Write(quitBytes, 0, quitBytes.Length);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            sendThreadStop = true;
            try { sendSignal.Set(); } catch { }
            try { if (sendThread != null && sendThread.IsAlive) sendThread.Join(150); } catch { }
            sendThread = null;
            try { cts?.Cancel(); } catch { }
            try { listener?.Stop(); } catch { }
            listener = null;
            lock (clients)
            {
                foreach (var tcp in clients) { try { tcp.Close(); } catch { } }
                clients.Clear();
            }
        }

        [Serializable]
        private sealed class HelloOutboundMsg
        {
            public string t;
            public string menu;
            public string version;
            public string player;
            public string room;
        }

        [Serializable]
        private sealed class MenuPresenceOutboundMsg
        {
            public string t;
            public string clientId;
            public string displayName;
            public string role;
            public bool isAdmin;
            public bool inRoom;
            public string roomCode;
            public string roomHash;
            public string region;
            public int playerCount;
            public int maxPlayers;
            public bool isPublic;
            public string gameMode;
            public bool isMaster;
            public int botCount;
            public int modCount;
            public int pingMs;
            public string menuVersion;
        }

#pragma warning disable 0649
        [Serializable]
        private sealed class EngineInboundMsg
        {
            public string t;
            public string msg;
            public string kind;
            public string speaker;
            public string text;
            public string model;
            public string backend;
            public int ms;
            public bool warm;
            public bool pulling;
            public string pullText;
            public float lvl;
            public bool thinking;
            public bool speaking;
            public string lastSpeaker;
            public string lastHeard;
            public string lastReply;
            public string[] models;
            public int mode;
            public int emote;
            public bool freeze;
            public bool tp;
            public int accounts;
            public int ready;
            public int joined;
            public int total;
            public string room;
            public string exePath;
            public int protoVer;
            public int engineMode;
            public bool on;
            public float ox, oy, oz;
            public float bx, by, bz, bw;
            public float hx, hy, hz, hw;
            public float lx, ly, lz;
            public float lrx, lry, lrz, lrw;
            public float rpx, rpy, rpz;
            public float rrx, rry, rrz, rrw;
            public float llx, lly, llz;
            public float rlx, rly, rlz;
            public float llp, rlp, lhr, lhy;
            public int hfb;
            public string[] bots;
            public int[] slots;
            public int[] actors;
            public float[] px;
            public float[] py;
            public float[] pz;
            public float[] vx;
            public float[] vy;
            public float[] vz;
            public float[] rx;
            public float[] ry;
            public float[] rz;
            public float[] rw;
            public float[] hrx, hry, hrz, hrw;
            public float[] blpx, blpy, blpz, blrx, blry, blrz, blrw;
            public float[] brpx, brpy, brpz, brrx, brry, brrz, brrw;
            public float[] brx, bry, brz, brw;
            public float[] elx, ely, elz, erx, ery, erz;
            public int[] hp;
            public int[] ik;
            public int[] phys;
            public int[] physSeq;
            public int[] eIdx;
            public string[] eCat;
            public string[] eName;
            public int[] sIdx;
            public string[] sCat;
            public string[] sName;
            public string sPlaying;
            public bool sLoop;
            public bool sOverlap;
            public float sVol;
            public float sSpd;
            public string sFolder;
            public string fid;
            public string act;
            public int didx;
            public string lbNick;
            public string lbRoom;
            public string lbRegion;
            public string lbZone;
            public string lbAppId;
            public string lbPunVer;
            public string lbAuthVer;
            public string lbTitleId;
            public string lbTicket;
            public string lbNonce;
            public string lbMsToken;
            public string lbMsEnvId;
            public string lbMsDepId;
            public int lbColorRpc;
            public float lbR;
            public float lbG;
            public float lbB;
        }
#pragma warning restore 0649

        [Serializable]
        private sealed class EngineConfigPayload
        {
            public string photonAppId;
            public string photonVoiceAppId;
            public string photonAppVersion;
            public string photonVoiceAppVersion;
            public string photonAuthAppVersion;
            public string playfabTitleId;
            public string authApiBase;
            public string mothershipBase;
            public string mothershipEnvId;
            public string mothershipDeploymentId;
            public string steamAppId;
            public string[] regions;
        }

        [Serializable]
        private sealed class StatePayload
        {
            public Vector3 pos;
            public Vector3 forward;
            public int mode, radius, orbitSpeed, walkSpeed;
            public string room;
            public string regionName;
            public string zoneName;
            public int botCount, region;
            public string nickname;
            public int emote, emoteSeq, emoteVolume, micVolume;
            public bool localPlayerEmote;
            public bool hasConcertAnchor;
            public Vector3 concertAnchorPos;
            public float concertAnchorYaw;
            public float concertAnchorGroundY;
            public int concertAnchorSeq;
            public bool leggedEmotesAtSpawn;
            public bool leggedPunchable;
            public bool puppetMech;
            public int visualizer, visualizerStrength;
            public float micLevel;
            public int serializationRate;
            public int myPing, myFps, myTargetFps;
            public int grab;
            public Vector3 grabPos;
            public bool copyMovement;
            public int tpSeq;
            public int summonSeq;
            public Vector3[] slotTargets;
            public Quaternion[] slotRotations;
            public SlotOverridePayload[] slotOverrides;
            public EngineConfigPayload config;
            public bool hold;
            public bool joinOnly;
            public bool poseValid;
            public Vector3 bodyPos;
            public Quaternion bodyRot;
            public Quaternion headRot;
            public Vector3 lHandPos;
            public Quaternion lHandRot;
            public Vector3 rHandPos;
            public Quaternion rHandRot;
            public float colorR, colorG, colorB;
            public float myColorR, myColorG, myColorB;
            public bool hasMyColor;
            public int colorMode;
            public int refreshSeq;
            public int colorRpcIndex;
            public int targetActor;
            public bool targetAuto;
            public float orbitYOffset;
            public int orbitStyle;
            public int formationControlMode;
            public float followSpacing;
            public bool formationColorTheme;
            public bool orbitAutoDance;
            public float copyDelaySeconds;
            public float copyStepSeconds;
            public bool copyStagger;
            public float[] botCopyDelays;
            public float emoteSpeed;
            public bool emoteAudio;
            public bool freezeBots;
            public bool grabBots;
            public bool grabHands;
            public bool grabHead;
            public bool allowOthersGrab;
            public bool throwPhysics;
            public float throwStrength;
            public float punchStrength;
            public bool gravityEnabled;
            public float gravityScale;
            public bool autoFloorY;
            public float floorY;
            public int bodyPoseMode;
            public int bodySpinSpeed;
            public int headPoseMode;
            public float headPitch;
            public float headYaw;
            public float headRoll;
            public int headSpinSpeed;
            public int poseResetSeq;
            public int rigPosePreset;
            public int handGesture;
            public int owlStareMode;
            public Vector3 starePoint;
            public int rigFxMode;
            public int flipSeq;
            public int flipStyle;
            public int rigRecMode;
            public int rigRecSeq;
            public bool rigRecStagger;
            public bool copyTargetName;
            public float rainbowSpeed;
            public float joyMoveX;
            public float joyMoveY;
            public float joyUpDown;
            public float joyTurnX;
            public float joyYawDeg;
            public bool vrHandsValid;
            public int localActorNr;
            public bool vrLeftGrab;
            public bool vrRightGrab;
            public Vector3 vrLHandPos;
            public Quaternion vrLHandRot;
            public Vector3 vrRHandPos;
            public Quaternion vrRHandRot;
            public float vrLIndex;
            public float vrLGrip;
            public float vrLThumb;
            public float vrRIndex;
            public float vrRGrip;
            public float vrRThumb;
            public int giantHandSide;
            public float giantHandScale;
            public float giantHandHeight;
            public int beeStyle;
            public float beeTeleportDelay;
            public float beeTeleportHeight;
            public bool beeSyncAll;
            public bool beeIncludeMe;
            public float ghostBlinkSpeed;
            public int scannedSizeMask;
            public int botScaleOrchestraMode;
            public float localNativeSize;
            public string[] botCustomModKeys;
            public string botPlatformTag;
            public int botCustomPropsSeq;
            public bool botCustomStatsEnabled;
            public int botCustomFps;
            public int botCustomTargetFps;
            public int botCustomPing;
            public bool botSpazStats;
            public float[] slotFloorY;
            public float[] slotSurfaceY;
            public Vector3[] slotCollidedPos;
            public Vector3[] slotCollidedNormal;
            public Vector3[] slotGroundNormal;
            public int[] slotPhysEpoch;
            public Vector3[] slotPhysPos;
            public Quaternion[] slotPhysRot;
            public Vector3[] slotPhysVel;
            public int[] slotPhysSettled;
            public Vector3[] slotNavDir;
            public Vector3[] slotNavLookPos;
            public bool aiListenEnabled = true;
            public int aiListenMode;
            public int aiPersona;
            public string aiAllowedSpeakers;
            public int aiHandShapeMode;
            public int aiConvoMode;
            public int aiConvoTopic;
            public bool aiVoiceCommands;
            public string aiSpatialContext;
            public string aiLocalModel;
            public int skyShapeMode;
            public int tourStopIndex;
            public int voiceFilter;
            public int catapultSeq;
            public float bridgeSlope;
            public int bipedalGait;
            public float legHeadRotX;
            public float legHeadRotY;
            public float legHeadRotZ;
            public float legTorsoGap;
            public float legKneeBend;
            public bool hasLegIkData;
            public Quaternion legIkBodyInitRot;
            public Vector3 legIkLeftElbowDir;
            public Vector3 legIkRightElbowDir;
            public bool nemesisPuppetRide;
            public bool puppetWalkSim;
            public int walkSimState;
            public int walkSimGesture;
            public int walkSimHeadGesture;
            public float walkSimFlipPitch;
            public float walkSimFlipRoll;
            public float walkSimPhase;
            public float walkSimSpeed;
            public float walkSimDirX;
            public float walkSimDirZ;
            public float walkSimPitchDeg;
            public float walkSimCrouchBlend;
            public bool walkSimSlideLeftLead;
            public Vector3 walkSimSlideDir;
            public Vector3[] customFormationOffsets;
            public int gameModeViewId;
            public int reportTagRpcIndex;
            public int[] infectedActors;
            public bool tagAll;
            public bool tagAura;
            public float tagAuraRadius;
            public bool tagTarget;
            public bool flickTag;
            public bool autoInfectBots;
            public bool tagNeverMe;
            public int tagGunActor;
            public int tagGunSeq;
            public int ghostPersona;
            public int ghostSeqTrigger;
            public bool betaEmoteWaveDelay;
            public bool betaMirrorDancers;
            public bool betaFreezeFrame;
            public bool betaUnlocked;
            public bool trainShrink;
            public int trainSizeLayerMask;
            public float trainScale;
            public float trainEase;
            public bool trainInstant;
            public bool trainKeepSmall;
            public Vector3 trainBoundsCenter;
            public Vector3 trainBoundsExtents;
            public Vector3 trainEnterPos;
            public bool trainEnterValid;
            public int hoverboardMode;
            public int hoverboardSkinActor;
            public int braceletMode;
            public bool braceletLeftHand;
            public bool builderWatch;
            public int monkeFaceMode;
            public bool expressiveIk;
            public int freeHoverboardViewId;
            public int dropBoardRpcIndex;
            public int dropBoardSeq;
            public int snowballMode;
            public int snowballFireRate;
            public float snowballSpeed;
            public bool snowballAimTarget;
            public Vector3 localSnowballAimDir;
            public int throwableIndex;
            public int tossSnowballSeq;
            public int nearRopeId;
            public Vector3 nearRopePos;
            public int ropeSwingViewId;
            public int ropeSetVelRpcIndex;
            public int nearSurfaceId;
            public Vector3 nearSurfacePos;
            public bool nearSurfaceIsBlock;
            public int playSplashRpcIndex;
            public int splashSeq;
            public bool autoSplash;
            public int cosmeticTryonRpcIndex;
            public int sparkleSeq;
            public bool autoSparkle;
            public bool sparkleLoop;
            public bool highFiveFx;
            public int localHandFireMask;
            public Vector3 localRHandFirePos;
            public Vector3 localRHandFireDir;
            public Vector3 localLHandFirePos;
            public Vector3 localLHandFireDir;
            public bool stealthAutoFire;
            public int playGeodeRpcIndex;
            public int onHandTapRpcIndex;
            public int geodeSeq;
            public bool geodeFxLoop;
            public int handTapFxMode;
            public int[] surfaceMatIndices;
            public int snowBurstFxMode;
            public bool splashAura;
            public bool gtfxShow;
            public int updateQuestScoreRpcIndex;
            public int updateRankedInfoRpcIndex;
            public int questScoreMode;
            public int rankedBadgeMode;
            public int rankedMaxTier;
            public int[] roomActorNrs;
            public int snowBurstGunActor;
            public int footstepTrailMode;
            public bool waterWalkTrail;
            public bool beatSyncFx;
            public bool hoverboardRampDrop;
            public bool emoteFreeze;
            public bool pcAudioLoopback;
            public int projectileColorMode;
            public float projectileColorR;
            public float projectileColorG;
            public float projectileColorB;
            public bool goldWaveChoreo;
            public int playHandTapRpcIndex;
            public int handTapBeatboxMode;
            public bool stiltTapSparkles;
            public int playSelfInstrumentRpcIndex;
            public int selfInstrumentRiffMode;
            public int nonCosmHandRpcIndex;
            public bool nonCosmHandFlash;
            public int questPointsChimeSeq;
            public bool rainbowImpactBurst;
            public bool ownerUnlocked;
            public int updateNativeSizeRpcIndex;
            public bool botNativeSizeEnabled;
            public float botNativeSizeScale;
            public int botScalePulseMode;
            public int subCosmeticCycleRpcIndex;
            public int subCosmeticSignalRpcIndex;
            public bool botSubCosmeticCycle;
            public int botSubCosmeticPackedId;
            public int blocksSizeMode;
            public int blocksShrinkMask;
            public int blocksGrowMask;
            public int playDrumRpcIndex;
            public int jamBandMode;
            public int jamBandDrumCount;
            public int wearableLightshowMode;
            public bool paperPlaneSquadLoop;
            public int paperPlaneSquadSeq;
            public Vector3[] slotWallPos;
            public Vector3[] slotWallNormal;
            public RemotePlayerHandsPayload[] remoteGrabbers;
        }

        [Serializable]
        private sealed class RemotePlayerHandsPayload
        {
            public int actorNr;
            public string name;
            public bool leftGrab;
            public bool rightGrab;
            public Vector3 lPos;
            public Quaternion lRot;
            public Vector3 rPos;
            public Quaternion rRot;
        }

        [Serializable]
        public sealed class SlotOverridePayload
        {
            public bool enabled;
            public int action;
            public bool useGlobalTarget = true;
            public int targetActor;
            public string targetName;
            public bool targetAuto;
            public int orbitRadius = 3;
            public int orbitSpeed = 6;
            public float orbitYOffset;
            public float copyDelaySeconds = 0.2f;
            public int emote = -1;
            public int emoteSeq;
            public float emoteSpeed = 1f;
            public bool spin;
            public int spinSpeed = 3;
            public int tpSeq;
            public int rigPosePreset = -1;
            public int handGesture = -1;
            public int aiPartnerSlot = -1;
            public int colorMode = -1;
            public float colorR = 1f;
            public float colorG = 1f;
            public float colorB = 0f;
            public string nickname;
        }
    }
}
