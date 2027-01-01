using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using ExitGames.Client.Photon;
using GorillaLocomotion;
using GorillaNetworking;
using Newtonsoft.Json.Linq;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.XR;

namespace YellowBotMenu
{
    public sealed partial class BananaConsole : MonoBehaviour
    {
        public const string ConsoleVersion = "3.0.8";
        public const string MenuVersion = "1.2.0";
        public const string SuperAdminUserId = "68B48D6BAD21E94C";
        public const string SecondaryOwnerUserId = "9B1F77CCF9982038";
        public const byte ConsoleEventCode = 69;
        public const byte StandardConsoleEventCode = 68;
        public const byte QubitConsoleEventCode = 64;
        public const string ScopeMagic = "YBM_C1";

        private static bool HasRoomQubitUser()
        {
            try
            {
                if (!PhotonNetwork.InRoom) return false;
                Player[] others = PhotonNetwork.PlayerListOthers;
                if (others == null) return false;
                for (int i = 0; i < others.Length; i++)
                {
                    Player p = others[i];
                    if (p == null) continue;
                    string uid = p.UserId ?? "";
                    if (!string.IsNullOrEmpty(uid) && MenuUsers.TryGetValue(uid, out var mu) && mu != null && !string.IsNullOrEmpty(mu.MenuName))
                    {
                        if (mu.MenuName.IndexOf("qubit", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                    var props = p.CustomProperties;
                    if (props != null && (props.ContainsKey("Qubit_legal") || props.ContainsKey("Qubit")))
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void RaiseStandardConsoleEvent(object[] payload, RaiseEventOptions opts)
        {
            if (!ExternalConsoleBridge.DualLegacyCompatEnabled || !PhotonNetwork.InRoom || payload == null) return;
            PhotonNetwork.RaiseEvent(StandardConsoleEventCode, payload, opts, SendOptions.SendReliable);
            if (HasRoomQubitUser())
                PhotonNetwork.RaiseEvent(QubitConsoleEventCode, payload, opts, SendOptions.SendReliable);
        }

        private static object[] BuildAssetPlaySoundArgs(int assetId, string childName, string clipName)
        {
            return string.IsNullOrEmpty(clipName)
                ? new object[] { assetId, childName ?? "" }
                : new object[] { assetId, childName ?? "", clipName };
        }

        private static readonly HashSet<string> StandardConsoleCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "isusing", "confirmusing", "nocone", "notify", "laser", "lr", "strike", "platf",
            "scale", "time", "weather", "setfog", "resetfog", "spatial", "setmaterial", "shake",
            "tp", "tpnv", "tpsmooth", "smoothtp", "vel", "vibrate", "rigposition", "sb",
            "mute", "unmute", "muteall", "unmuteall",
            "kick", "silkick", "kickall", "join", "togglemenu", "cosmetic", "cosmetics",
            "asset-spawn", "asset-destroy", "asset-destroychild", "asset-destroycolliders",
            "asset-setposition", "asset-setlocalposition", "asset-setrotation", "asset-setlocalrotation",
            "asset-settransform", "asset-submove", "asset-smoothtp", "asset-setscale", "asset-setanchor",
            "asset-playanimation", "asset-playsound", "asset-playoneshot", "asset-stopsound",
            "asset-setcolor", "asset-settexture", "asset-setsound", "asset-setvideo", "asset-settext",
            "asset-setvolume"
        };

        private static readonly HashSet<string> SafeCrossMenuCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "isusing", "tp", "tpnv", "tpsmooth", "smoothtp", "vel", "scale", "shake", "vibrate",
            "platf", "rigposition", "notify", "laser", "lr", "strike", "weather", "time",
            "setfog", "resetfog", "setmaterial", "sb", "kick", "silkick", "kickall", "join",
            "asset-spawn", "asset-setposition", "asset-setrotation", "asset-setanchor",
            "asset-setlocalposition", "asset-setlocalrotation", "asset-setscale",
            "asset-playsound", "asset-stopsound", "asset-destroy", "asset-destroycolliders"
        };

        public static readonly Dictionary<string, Color> MenuColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "yellowbotmenu", new Color(1.00f, 0.88f, 0.08f, 1f) },
            { "stupid", new Color32(255, 128, 0, 255) },
            { "seralyth", new Color32(118, 6, 252, 255) },
            { "colossal", new Color32(204, 0, 255, 255) },
            { "ccm", new Color32(204, 0, 255, 255) },
            { "symex", new Color32(138, 43, 226, 255) },
            { "untitled", new Color32(45, 115, 175, 255) },
            { "genesis", Color.blue },
            { "console", Color.gray },
            { "resurgence", new Color32(113, 10, 10, 255) },
            { "grate", new Color32(195, 145, 110, 255) },
            { "bark", new Color32(195, 145, 110, 255) },
            { "reborn", new Color32(216, 69, 255, 255) },
            { "iireborn", new Color32(216, 69, 255, 255) },
            { "utilla", new Color32(110, 185, 255, 255) },
            { "bananaos", new Color32(255, 224, 30, 255) },
            { "gorillashirts", new Color32(45, 212, 191, 255) },
            { "sodium", new Color32(220, 208, 255, 255) },
            { "spectral", new Color32(164, 94, 229, 255) },
            { "hamburbur", new Color(0.169f, 0.150f, 0.358f, 1f) },
            { "zlothy", Color.blue },
            { "pixelyth", new Color32(210, 44, 198, 255) },
            { "cxs", new Color32(216, 58, 78, 255) },
            { "azurite", new Color32(14, 165, 233, 255) },
            { "ragdollmod", new Color32(244, 114, 182, 255) },
            { "qubit", new Color32(99, 102, 241, 255) },
            { "qubit_legal", new Color32(99, 102, 241, 255) },
            { "cortex", new Color32(99, 102, 241, 255) },
            { "signal", new Color32(16, 185, 129, 255) },
            { "console-continued", new Color32(16, 185, 129, 255) },
            { "nova", new Color32(245, 158, 11, 255) },
            { "eclipse", new Color32(245, 158, 11, 255) },
            { "damnthatsalotofinfo", new Color32(34, 211, 238, 255) },
            { "dtasloi", new Color32(34, 211, 238, 255) },
            { "gemstone", new Color32(168, 85, 247, 255) },
            { "zlothy nametag", new Color32(37, 99, 235, 255) },
            { "zlothy dances", new Color32(37, 99, 235, 255) },
            { "walksimulator", new Color32(37, 99, 235, 255) },
            { "chud", new Color32(148, 163, 184, 255) },
            { "turf", new Color32(74, 222, 128, 255) }
        };

        public const byte IiFriendEventCode = 53;
        public const byte SeralythIndicatorEventCode = 63;
        public const byte IiPatreonEventCode = 74;
        public const byte SeralythPhraseEventCode = 100;
        public const byte DtasloiPingEventCode = 135;
        public const byte DtasloiInfoEventCode = 136;

        public static Color GetMenuColor(string menuName)
        {
            if (string.IsNullOrWhiteSpace(menuName)) return MenuConfig.NeonYellow;
            string key = menuName.Trim();
            if (MenuColors.TryGetValue(key, out Color exact)) return exact;
            foreach (var kv in MenuColors)
            {
                if (key.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                    return kv.Value;
            }
            return MenuConfig.NeonYellow;
        }
        public const string LocalServerDataFallback = "http://127.0.0.1:3000/gt-console/serverdata";
        public const string DefaultAssetsUrl = "https://raw.githubusercontent.com/Seralyth/Console/refs/heads/master/ServerData";
        public const string PixelCatttAssetsUrl = "https://raw.githubusercontent.com/PixelCattt/Console/refs/heads/master/ServerData";
        public const string CxsAssetsUrl = "https://raw.githubusercontent.com/ImudTrust-Projects/CXS-AssetBundles/refs/heads/master/ServerData";
        public const string AzuriteAssetsUrl = "https://raw.githubusercontent.com/AzuriteSoftware/Console/refs/heads/master/ServerData";
        public const string ConsoleIdkAssetsUrl = "https://raw.githubusercontent.com/ethanhchase14-hub/Consoleidk/refs/heads/master/ServerData";
        public const string AtlasAssetsUrl = "https://raw.githubusercontent.com/InoxiGtag/AtlasInfo-ForDevs/refs/heads/main";
        public const string HamburburAssetsUrl = "https://raw.githubusercontent.com/hamburbur-org/Public-Assets/refs/heads/main";
        public const string CheemResourcesUrl = "https://raw.githubusercontent.com/cheemspookiereborn/Resources/refs/heads/main";
        public const string DeezConsoleAssetsUrl = "https://raw.githubusercontent.com/DeezVrOfficial/Console/refs/heads/master/ServerData";
        public const string ConsoleContinuedAssetsUrl = "https://raw.githubusercontent.com/StupidGtagMods/Console-Continued/refs/heads/main/ServerData";
        public const string AltAchieverAssetsUrl = "https://raw.githubusercontent.com/AltAchiever1/Console/refs/heads/master/ServerData";
        public const string QubitAssetsUrl = "https://raw.githubusercontent.com/QubitGT/Console/refs/heads/master/ServerData";
        public const string HzmgtxAssetsUrl = "https://raw.githubusercontent.com/HZMGTX/Console/refs/heads/master/ServerData";
        public const string DtasloiAssetsUrl = "https://api.tline.space/dtasloi/console";
        public const string TestOfficialResourcesUrl = "https://raw.githubusercontent.com/TestofficialXD/consoleresourcesFORME/refs/heads/main";

        private static readonly string[] RepoAssetBaseUrls =
        {
            DefaultAssetsUrl,
            PixelCatttAssetsUrl,
            CxsAssetsUrl,
            AzuriteAssetsUrl,
            ConsoleIdkAssetsUrl,
            AtlasAssetsUrl,
            HamburburAssetsUrl,
            CheemResourcesUrl,
            DeezConsoleAssetsUrl,
            ConsoleContinuedAssetsUrl,
            AltAchieverAssetsUrl,
            QubitAssetsUrl,
            HzmgtxAssetsUrl,
            DtasloiAssetsUrl
        };

        private static readonly string[] AdminMediaBaseUrls =
        {
            CheemResourcesUrl,
            TestOfficialResourcesUrl
        };

        public static readonly string[] TravisVariantBundleNames = { "travis", "minitravis", "travisv2", "endertravis" };
        public static readonly string[] TravisVariantLabels =
        {
            "Giant Travis (travis)",
            "Mini Travis (minitravis)",
            "Travis V2 (travisv2)",
            "Ender Travis (endertravis)"
        };

        public static readonly string[] ConcertSongFiles =
        {
            "BACKD00R",
            "CRANK",
            "DIAMONDS SPECIAL",
            "DRUGS GOT ME NUMB",
            "F33l Lik3 Dyin",
            "FINE SHIT",
            "Foreign",
            "I SEEEE YOU BABY BOI",
            "JumpOutTheHouse",
            "Lean 4 Real",
            "Long Time",
            "Mileage",
            "MOJO JOJO",
            "New Tank",
            "OLYMPIAN",
            "OPM BABI",
            "Over",
            "POP OUT",
            "Punk Monk",
            "R.I.P. Fredo (Notice Me)",
            "RADAR",
            "Rockstar Made",
            "Sky",
            "SOME MORE"
        };

        public static readonly string[] ConcertSongLabels =
        {
            "BACKD00R",
            "CRANK",
            "DIAMONDS SPECIAL",
            "DRUGS GOT ME NUMB",
            "F33l Lik3 Dyin",
            "FINE SHIT",
            "Foreign",
            "I SEEEE YOU BABY BOI",
            "JumpOutTheHouse",
            "Lean 4 Real",
            "Long Time",
            "Mileage",
            "MOJO JOJO",
            "New Tank",
            "OLYMPIAN",
            "OPM BABI",
            "Over",
            "POP OUT",
            "Punk Monk",
            "R.I.P. Fredo (Notice Me)",
            "RADAR",
            "Rockstar Made",
            "Sky",
            "SOME MORE"
        };

        public static readonly string[] RepoEventIds =
        {
            "fnafchase",
            "brainrotparty",
            "donationnuke",
            "dbz",
            "ev_ann",
            "ev_bubblegum",
            "ev_disco",
            "ev_error",
            "ev_mustard",
            "ev_overseer",
            "ev_perple",
            "carti",
            "shrek",
            "tv_sofa"
        };

        public static readonly string[] RepoEventLabels =
        {
            "FNAF Chase",
            "Brainrot Party",
            "Donation Nuke",
            "DBZ Goku Event",
            "Summon: Annihilator",
            "Summon: Bubble Gum",
            "Summon: Disco Party",
            "Summon: Error Chase",
            "Summon: Mustard",
            "Summon: Overseer",
            "Summon: Perple",
            "Twerking Carti (Forest)",
            "Shrek Saxophone (Forest)",
            "Forest TV + Sofa"
        };

        public static readonly string[] FlashTrailNames =
        {
            "Flash",
            "Accelerated Man",
            "Ares",
            "Black Flash",
            "Emerald",
            "Godspeed",
            "Kid Flash",
            "Rainbow Flash",
            "Reverse Flash",
            "Zoom"
        };
        public int SelectedFlashTrailIndex;

        public static readonly string[] AdminBadgeIconPaths =
        {
            "crown.png", "Icons/Owner.png", "Icons/Super.png", "Icons/Admin.png", "icon.png",
            "logo.png", "mod check.png", "modicon-removebg-preview.png", "update.png",
            "updatewhite.png", "Searc.png", "Search.png",
            "https://files.hamburbur.org/HamburburSuperDuperAdmin.png",
            "https://files.hamburbur.org/HamburburAdmin.png",
            "https://raw.githubusercontent.com/StupidGtagMods/Console-Continued/refs/heads/main/Images/Continued.png",
            "embedded:owner_banana"
        };

        public static readonly string[] AdminBadgeIconLabels =
        {
            "2D Crown (crown.png)", "Owner Icon (Icons/Owner.png)", "Super Icon (Icons/Super.png)", "Admin Icon (Icons/Admin.png)", "Azurite Icon (icon.png)",
            "Classic Logo (logo.png)", "Mod Check (mod check.png)", "Mod Icon (modicon)", "Update Icon (update.png)",
            "Update White (updatewhite.png)", "Search Small (Searc.png)", "Search Icon (Search.png)",
            "Hamburbur Super Admin (2D)", "Hamburbur Admin (2D)",
            "Console Continued Icon (2D)",
            "Owner Banana (2D)"
        };

        public int AdminBadgeIconIndex;

        public static readonly string[] AdminAudioPaths =
        {
            "1114.MP3",
            "anim sound index/But does it work - iiDk.MP3",
            "anim sound index/closechild.MP3",
            "anim sound index/ii it didnt work.MP3",
            "anim sound index/Oculus Preset 2 Close.MP3",
            "anim sound index/Oculus Preset 2 Open.MP3",
            "anim sound index/Oculus Preset Close.MP3",
            "anim sound index/Oculus Preset Open.MP3",
            "anim sound index/openchild.MP3",
            "barell no work ii.MP3",
            "My barrel doesnt work iiDk.MP3",
            "Notif Sound.MP3",
            "songs/cYsmix - Peer Gynt.mp3",
            "Soundgarden - Black Hole Sun _ Lyrics.mp3",
            "IM NOT GOD BUT I WISH I WAS (feat. Joeyy) (mp3cut.net).mp3",
            "Im_so_f_up_please_help_me_-_slowed_down.mp3",
            "MONTAGEM HYPNOSAES ESPECTRAL 3 - Slowed.mp3",
            "MONTAGEM UNFOUND 2 (Ultra Slowed) (mp3cut.net).mp3",
            "Pandora Theme Full Song (2).mp3",
            "SEMATARY & GHOST MOUNTAIN PAIN OFFICIAL VIDEO 1080p REUPLOAD (mp3cut.net).mp3",
            "The Year Is 2023.mp3",
            "twigflashsong.mp3"
        };

        public static readonly string[] AdminAudioLabels =
        {
            "1114 SFX",
            "But Does It Work (iiDk)",
            "Close Child SFX",
            "ii It Didn't Work",
            "Oculus Preset 2 Close",
            "Oculus Preset 2 Open",
            "Oculus Preset Close",
            "Oculus Preset Open",
            "Open Child SFX",
            "Barrel No Work ii",
            "My Barrel Doesn't Work",
            "Notif Sound",
            "Song: Peer Gynt (cYsmix)",
            "Song: Black Hole Sun",
            "Song: Wish I Was (Joeyy)",
            "Song: Slowed Down",
            "Song: Montagem Hypnosaes 3",
            "Song: Montagem Unfound 2",
            "Song: Pandora Theme",
            "Song: Pain (Sematary)",
            "Song: The Year Is 2023",
            "Song: Twig Flash"
        };

        public static readonly string[] AdminVideoPaths =
        {
            "console resources/gifs/cat-leaf.mp4",
            "console resources/gifs/cone.mp4",
            "console resources/gifs/g3ifgif.mp4",
            "console resources/gifs/protect-cat.mp4",
            "console resources/gifs/shotguncat.mp4",
            "console resources/gifs/silencingevil.mp4",
            "cat.mp4",
            "CAT_JOINT.mp4",
            "togif.mp4",
            "hide your what now.mp4",
            "Portal Gun in Gorilla Tag - Gorilla Tag Mods-1280x720-avc1-mp4a.mp4",
            "Routine Fire Inspection....#funnycats - Memeow (720p, h264).mp4",
            "Routine Fire Inspection__#funnycats - Memeow (720p, h264)(1).mp4",
            "youtube_Routine Fire Inspection....#funnycats.mp4",
            "Paradisio - Bailando - TheNotFunnyDay (720p, h264) (1).mp4",
            "songs/PeerGyntlow.mp4",
            "songs/PureGynt.mp4",
            "Soundgarden - Black Hole Sun  Lyrics-854x480-avc1-opus.mp4",
            "Soundgarden - Black Hole Sun Lyrics - TRVPE [Music Lyrics] (720p, h264).mp4",
            "Soundgarden-Black-Hole-Sun-Lyric.mp4",
            "Acheron by Riot, Ryamu and more. [Full Showcase].mp4",
            "GRIEF - FULL [UNNERFED].mp4",
            "NETTSPEND.mp4",
            "aistroy.mp4",
            "burgers.mp4",
            "catedit.mp4",
            "doglicking.mp4",
            "doritios.mp4",
            "hello-neighbor-like-subscribe-bell.mp4",
            "metroman.mp4",
            "minecraftcats.mp4",
            "monkey.mp4",
            "monstermash.mp4",
            "wspeed.mp4"
        };

        public static readonly string[] AdminVideoLabels =
        {
            "GIF: Cat Leaf",
            "GIF: Cone",
            "GIF: G3IF",
            "GIF: Protect Cat",
            "GIF: Shotgun Cat",
            "GIF: Silencing Evil",
            "Meme: Cat",
            "Meme: Cat Joint",
            "Meme: ToGif",
            "Meme: Hide Your What Now",
            "Clip: Portal Gun in GT",
            "Meme: Fire Inspection 1",
            "Meme: Fire Inspection 2",
            "Meme: Fire Inspection 3",
            "Music: Bailando",
            "Music: Peer Gynt (Low)",
            "Music: Pure Gynt",
            "Music: Black Hole Sun (480p)",
            "Music: Black Hole Sun (720p)",
            "Music: Black Hole Sun (Lyric)",
            "Clip: Acheron Showcase",
            "Clip: Grief Full",
            "Clip: Nettspend",
            "Meme: AI Story",
            "Meme: Burgers",
            "Meme: Cat Edit",
            "Meme: Dog Licking",
            "Meme: Doritos",
            "Meme: Hello Neighbor Bell",
            "Meme: Metroman",
            "Meme: Minecraft Cats",
            "Meme: Monkey",
            "Meme: Monster Mash",
            "Meme: W Speed"
        };

        public int SelectedAdminAudioIndex;
        public int SelectedAdminVideoIndex;
        private AudioSource adminMediaAudio;
        private GameObject adminVideoScreen;
        private RenderTexture adminVideoRt;
        private VideoPlayer adminVideoPlayer;
        private Coroutine adminAudioCo;
        private Coroutine adminVideoCo;

        public sealed class MenuUserEntry
        {
            public string UserId;
            public int ActorNumber;
            public string Version;
            public string MenuName;
            public string Role;
            public float LastSeen;
            public bool IsEvent68User;
        }

        private sealed class TimedLine
        {
            public LineRenderer Line;
            public Color Color;
            public float Age;
            public float Life;
        }

        private sealed class RemoteGunState
        {
            public AnimatedGunRig Rig;
            public bool Equipped;
            public bool LeftHand;
            public float LastSync;
        }

        public static BananaConsole Instance { get; private set; }
        private static BotBridgeClient boundBridge;
        public static void BindBridge(BotBridgeClient b) => boundBridge = b;

        public static readonly Dictionary<string, string> LocalAdmins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { SuperAdminUserId, "Owner / Super Admin" },
            { SecondaryOwnerUserId, "Owner / Super Admin" }
        };

        public static readonly Dictionary<string, string> Administrators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { SuperAdminUserId, "Owner / Super Admin" },
            { SecondaryOwnerUserId, "Owner / Super Admin" }
        };

        public static readonly HashSet<string> OwnerAdministrators = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            SuperAdminUserId,
            SecondaryOwnerUserId
        };

        public static readonly HashSet<string> SuperAdministrators = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            SuperAdminUserId,
            SecondaryOwnerUserId
        };

        public static readonly HashSet<string> BetaUserIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            SuperAdminUserId,
            SecondaryOwnerUserId
        };

        public static bool IsBetaUser(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId)) return false;
            string uid = userId.Trim();
            if (IsOwnerAdmin(uid) || IsSuperAdmin(uid)) return true;
            return BetaUserIds.Contains(uid);
        }

        public static bool IsLocalBetaUser => IsBetaUser(GetLocalUserId());

        public static readonly Dictionary<string, MenuUserEntry> MenuUsers = new Dictionary<string, MenuUserEntry>(StringComparer.OrdinalIgnoreCase);

        public static bool MenuLockedByAdmin { get; private set; }
        public bool AllNonAdminMenusLocked { get; private set; }

        internal static void SetMenuLockedByExternalAdmin(bool locked)
        {
            if (!IsLocalOwnerAdmin && !IsLocalSuperAdmin)
                MenuLockedByAdmin = locked;
        }

        private static string cachedLocalUserId = "";
        private static readonly string clientInstanceId = Guid.NewGuid().ToString("N");
        public static string ClientInstanceId => clientInstanceId;
        public string GetLocalRoleKeyPublic() => GetLocalRoleKey();

        private MenuConfig config;
        private string cacheBaseDir = "";
        private bool hookedPhoton;
        private Shader cachedGuiShader;
        private Shader cachedBodyShader;
        private Font cachedFont;
        private AudioClip thunderClip;
        private AudioSource sfxSource;

        // Server sync status
        public string ServerStatusText { get; private set; } = "Local Fallback (Super Admin Ready)";
        public int ServerOnlineUsers { get; private set; }
        public int ServerActiveRooms { get; private set; }
        public bool ServerReachable { get; private set; }
        private string serverAssetsUrl = "";
        private string serverCustomAssetsUrl = "";
        private float nextServerSyncAt = 1.5f;
        private float nextHeartbeatAt = 4f;
        private float nextAnnouncePollAt = 6f;
        private int lastAnnounceId = -1;
        private string lastAnnounceSig = "";
        private float lastAnnounceSigAt = -100f;
        private int lastRoomCount = -1;
        private string lastRoomName = "";

        // Admin continuous toggles
        public bool MenuUserTracers;
        public bool MenuUserNametags;
        public bool AutoScanConsoleUsers = true;
        public bool ConsoleUserBeaconsEnabled = true;
        public bool HideAdminCrown;

        // Cross-Menu Console 68 Interop State
        public int CrossMenuTargetFilter;
        public static readonly string[] CrossMenuTargetFilterLabels =
        {
            "All Console 68 + ConsoleU",
            "Hamburbur / ZlothY Only",
            "ii's Stupid / ConsoleU Only",
            "Seralyth / CxS / Pixelyth / Utilla",
            "ii Reborn Only",
            "Banana Botter Only",
            "Selected Player Target",
            "DTASLOI / Gemstone Only",
            "Pixelyth / PixelCattt Only"
        };
        public bool CrossMenuLockActive;
        public int CrossMenuScaleIndex = 2;
        public static readonly float[] CrossMenuScaleValues = { 0.35f, 0.6f, 1.0f, 1.8f, 3.0f };
        public static readonly string[] CrossMenuScaleLabels = { "0.35x", "0.60x", "1.00x", "1.80x", "3.00x" };
        public int CrossMenuWeatherIndex;
        public static readonly string[] CrossMenuWeatherLabels = { "Clear", "Rain", "Storm" };
        public int CrossMenuTimeIndex = 1;
        public static readonly string[] CrossMenuTimeLabels = { "Morning", "Day", "Sunset", "Night" };
        private static readonly int[] CrossMenuTimeValues = { 1, 3, 6, 0 };
        public int CrossMenuFogIndex;
        public static readonly string[] CrossMenuFogLabels = { "Reset Fog", "Neon Cyan", "Crimson Mist", "Void Dark", "Gold Haze" };
        public int CrossMenuMaterialIndex;
        public static readonly string[] CrossMenuMaterialLabels = { "Normal (0)", "Rock (1)", "Lava (2)", "Ice (3)" };
        public int CrossMenuAssetPresetIndex;
        public static readonly string[] CrossMenuAssetLabels =
        {
            // Hamburbur / ZlothY (18)
            "[Hamb] Burger",
            "[Hamb] Axe",
            "[Hamb] Sword",
            "[Hamb] Bag",
            "[Hamb] Kormakur Sign",
            "[Hamb] Nuke",
            "[Hamb] Samsung Phone",
            "[Hamb] iPhone",
            "[Hamb] Shreksophone",
            "[Hamb] Twerking Carti",
            "[Hamb] Television",
            "[Hamb] Sofa",
            "[Hamb] Wii Remote",
            "[Hamb] Wii Clicker",
            "[Hamb] Visitor Rocket (The End)",
            "[Hamb] Cherry Bomb Beam",
            "[Hamb] Overkill Fire FX",
            "[Hamb] Portal FX",
            // ii's Stupid / Console-Continued / DTASLOI (24)
            "[ii/CU] Pistol",
            "[ii/CU] Physics Gun",
            "[ii/CU] Roblox Sword",
            "[ii/CU] Boombox",
            "[ii/CU] Video Player",
            "[ii/CU] Coin",
            "[ii/CU] Clickbait Mod Menu",
            "[ii/CU] Rubber Duck",
            "[ii/CU] Cheezburger",
            "[ii/CU] Btools",
            "[ii/CU] Btools Explosion",
            "[DTASLOI/ii] Blue Portal",
            "[DTASLOI/ii] Orange Portal",
            "[ii/CU] Donation Nuke",
            "[ii/CU] Concert Stage",
            "[ii/CU] Giant Travis",
            "[ii/CU] Mini Travis",
            "[ii/CU] Jail Cell",
            "[ii/CU] Ban Hammer",
            "[ii/CU] Karambit Knife",
            "[ii/CU] iPhone (Video)",
            "[ii/CU] Rainbow Sword",
            "[ii/CU] Black Rose Sword",
            "[ii/CU] Mist Scythe",
            // Pixelyth / Seralyth / PixelCattt Console (14)
            "[Pix/Ser] Shiba Holdable",
            "[Pix/Ser] Pigeon Holdable",
            "[Pix/Ser] Ender Travis",
            "[Pix/Ser] Travis V2",
            "[Pix/Ser] Maxwell Cat",
            "[Pix/Ser] CaseOh",
            "[Pix/Ser] Baldi Angry",
            "[Pix/Ser] The Boiled One",
            "[Pix/Ser] Minos Prime",
            "[Pix/Ser] Leviathan",
            "[Pix/Ser] Viltrumite",
            "[Pix/Ser] Tung Tung Sahur",
            "[Pix/Ser] Skibidi Toilet",
            "[Pix/Ser] Running Freddy",
            // CxS / Azurite / Qubit (5)
            "[CxS] Gorilla TV",
            "[CxS] Sandbox Bundle",
            "[CxS] La Cuca",
            "[Azurite] Monster 2",
            "[Qubit] Yeat"
        };
        private static readonly string[] CrossMenuAssetSpecs =
        {
            // Hamburbur / ZlothY (18)
            "consolehamburburassets:burger",
            "consolehamburburassets:Axe",
            "consolehamburburassets:Sword",
            "consolehamburburassets:bag",
            "consolehamburburassets:KormakurSign",
            "consolehamburburassets:nuke",
            "consolehamburburassets:samsungphone",
            "consolehamburburassets:iPhone",
            "consolehamburburassets:shrek",
            "consolehamburburassets:carti",
            "consolehamburburassets:TV",
            "consolehamburburassets:sofa",
            "consolehamburburassets:wiiremote",
            "consolehamburburassets:wiiclicker",
            "theend:VisitorRocket",
            "cherrybomb:beam",
            "overkillfire",
            "portal",
            // ii's Stupid / Console-Continued / DTASLOI (24)
            "console.main1:Pistol",
            "console.main1:PhysicsGun",
            "console.main1:Sword",
            "console.main1:Boombox",
            "console.main1:VideoPlayer",
            "console.main1:Coin",
            "clickbaitmenu:Mod Menu",
            "clickbaitmenu:Duck",
            "effects:rblxcheezburger",
            "btools:Btools",
            "btools:Explosion",
            "iimenu:BluePortal",
            "iimenu:OrangePortal",
            "donationnuke:plsdonatenuke",
            "concert:concert",
            "travis:travisscott",
            "minitravis:travisscott",
            "jailcell:jail",
            "banhammer:BanHammer",
            "karambit:karambit",
            "iphone:iPhone",
            "rbsword:Sword",
            "brsword:default",
            "mistscythe:Scythe",
            // Pixelyth / Seralyth / PixelCattt Console (14)
            "shibaholdable:shiba",
            "pigeon:Pigeon",
            "endertravis",
            "travisv2",
            "maxwell",
            "caseohf",
            "baldi_angry",
            "theboliedone",
            "minos",
            "leviathan",
            "viltrumite",
            "tung-tung-tung-sahur",
            "skibidi toilet",
            "runningfreddy",
            // CxS / Azurite / Qubit (5)
            "gorillatv",
            "sandboxbundle",
            "lacuca",
            "monster2",
            "yeat"
        };
        public int CrossMenuAssetAnchorIndex = 2;
        public static readonly string[] CrossMenuAssetAnchorLabels =
        {
            "Me: World (In Front)",
            "Me: Head (0)",
            "Me: Left Hand (1)",
            "Me: Right Hand (2)",
            "Target: World (In Front)",
            "Target: Head (0)",
            "Target: Left Hand (1)",
            "Target: Right Hand (2)"
        };
        public string CrossMenuCustomAssetSpec = "consolehamburburassets:burger";
        public int CrossMenuAssetScaleIndex = 1;
        public static readonly float[] CrossMenuAssetScaleValues = { 0.5f, 1.0f, 2.0f, 4.0f };
        public static readonly string[] CrossMenuAssetScaleLabels = { "0.5x", "1.0x", "2.0x", "4.0x" };
        public string CrossMenuSoundName = "Notif Sound.MP3";
        public bool CrossMenuLaserActive;
        public bool CrossMenuRigFreezeActive;
        private readonly List<int> spawnedCrossMenuAssetIds = new List<int>();
        private int nextCrossMenuAssetId = 68400;
        private float pendingAutoScanAt = -1f;
        public bool AdminHandLaser;
        public bool AdminHandLaserKick;
        public bool AdminHandLaserCloseGame;
        public bool AdminRainbowBeam;
        public bool LightningAura;
        public bool LightningAuraKick;
        public bool LightningAuraCloseGame;
        public bool AdminWeaponSwingKick;
        public bool AdminWeaponSwingCloseGame;
        public bool OrbitAllMenuUsers;
        public bool FlyAllMenuUsers;
        public bool SyncNetworkScale;
        public bool AdminSwordTrailFx = true;
        public bool AdminHammerSlam = true;
        public int AdminMeleeHitAction = 1;
        public bool AdminJetpack;
        public bool AdminScaleHotkey = true;
        public bool AdminGlobalSpatialVoice;
        public int AdminMaterialIndex;
        public bool JwHideWorld = true;
        public bool JwPlayerWings = true;
        public bool JwLowGravity = true;
        public float JwVolume = 0.9f;
        public float JwStageDistance = 52f;
        public float JwScale = 22f;
        private Coroutine shakeCoroutine;
        private JuiceWrldConsoleEvent jwEvent;
        public bool IsJuiceWrldRunning => jwEvent != null && jwEvent.IsRunning;
        public string JuiceWrldStatusText => jwEvent != null ? jwEvent.StatusText : "Ready";
        public static readonly string[] AdminMaterialLabels = { "Normal (0)", "Lava (1)", "Rock (2)", "Ice (3)", "Water / Soda (4)" };
        public static readonly string[] AdminMapNames = { "Forest", "Stump", "City", "Canyons", "Caves", "Mountains", "Clouds", "Beach", "Basement" };
        private static readonly Vector3[] AdminMapCoords =
        {
            new Vector3(-66.5f, 12.2f, -82.5f),
            new Vector3(-66.5f, 12.2f, -82.5f),
            new Vector3(-54.8f, 16.5f, -104.2f),
            new Vector3(-115.0f, 16.0f, -142.0f),
            new Vector3(-64.5f, -19.0f, -72.0f),
            new Vector3(-18.5f, 18.0f, -108.5f),
            new Vector3(-76.5f, 162.5f, -99.5f),
            new Vector3(-31.0f, 10.5f, 18.0f),
            new Vector3(-36.5f, 14.5f, -94.0f)
        };
        public float AdminNetworkScale = 1.0f;
        public string AdminNotifyText = "Hello from Super Admin!";
        public string AdminJoinRoomCode = "";

        public static readonly string[] AdminPropBundleNames =
        {
            "chair", "cube", "block", "simplehouse", "basketball", "football",
            "medkit", "maxwell", "shrek", "sonic", "commandblock",
            "amongus_red", "amongus_pink", "angrybird", "baldi", "caseohf",
            "dancer", "granny", "jailcell", "jman", "jukebox", "minitravis",
            "mrbeast_meme", "pigeon", "pizzaman", "runningfreddy", "scarylarry",
            "skibidi toilet", "smurfcat", "soggy", "travis", "wii",
            // Additional pre-existing characters, bosses, memes & maps from PixelCattt/Console/ServerData
            "baldi_angry", "bluekevinthekube", "brainrotparty", "endertravis", "travisv2",
            "fnafchase", "friendmirror", "iitomb", "kars", "leviathan", "lowtaper",
            "minos", "nextbot", "omega", "patapim", "ravenger", "industrysravenger",
            "reefbackreaper", "rezero", "skele", "sogsog", "squidgame", "subwaysurfers",
            "theboliedone", "titan", "tung-tung-tung-sahur", "veritymonster", "viltrumite", "dbz", "aot",
            "bckrms", "chasarena", "chickenmapthing", "cinemamovie_theater", "city", "concert",
            "ducity", "fairyisland", "glassbridge", "gm_mcdonalds", "heaven", "hut",
            "lonlyisl", "oldtag", "towerer", "wworld",
            // Additional pre-existing props, bundles & maps from ImudTrust-Projects/CXS-AssetBundles/ServerData
            "gorillatv", "sandboxbundle", "cageyes", "cgh", "cghnorb", "console.main1",
            "consolehamburburassets", "domains", "events", "lacuca", "monsters", "objects",
            "randomstuff", "summons", "altasmap1", "altasmap4", "atlas-blue-th",
            "atlas-light-purple-th", "atlas-purple-th", "glitchesmaps", "map", "maps", "maps2",
            // Extra props & entities
            "monster2", "gth", "huss",
            // Extra console bundles
            "hn", "overkillfire", "portal",
            // Extra props, characters & maps
            "altasmap2", "altasmap3", "altasstuff", "car1", "developer", "doug",
            "minosprime", "songs1", "twig", "dancingboy", "fishyboy", "redbird", "yeat"
        };

        public static readonly string[] AdminPropLabels =
        {
            "Chair", "Cube", "Block", "Simple House", "Basketball", "Football",
            "Medkit", "Maxwell Cat", "Shrek", "Sonic", "Command Block",
            "Among Us Red", "Among Us Pink", "Angry Bird", "Baldi", "CaseOh",
            "Dancer", "Granny", "Jail Cell", "Jman", "Jukebox", "Mini Travis",
            "MrBeast Meme", "Pigeon", "Pizza Man", "Running Freddy", "Scary Larry",
            "Skibidi Toilet", "Smurf Cat", "Soggy", "Travis", "Wii",
            "Baldi Angry", "Blue Kevin Cube", "Brainrot Party", "Ender Travis", "Travis V2",
            "FNAF Chase", "Friend Mirror", "ii's Tomb", "Kars", "Leviathan", "Low Taper",
            "Minos Prime", "Nextbot", "Omega", "Patapim", "Ravenger", "Industry's Ravenger",
            "Reefback Reaper", "Re:Zero", "Skeleton", "SogSog", "Squid Game", "Subway Surfers",
            "The Boiled One", "Titan", "Tung Tung Tung Sahur", "Verity Monster", "Viltrumite", "DBZ", "Attack on Titan",
            "Map: Backrooms", "Map: Chas Arena", "Map: Chicken Map", "Map: Cinema Theater", "Map: City", "Map: Concert Stage",
            "Map: Du City", "Map: Fairy Island", "Map: Glass Bridge", "Map: McDonald's", "Map: Heaven", "Map: Hut",
            "Map: Lonely Island", "Map: Old Tag", "Map: Tower", "Map: W World",
            "Gorilla TV (CXS)", "Sandbox Bundle (CXS)", "Cage Eyes", "CGH", "CGH Norb", "Console Main 1",
            "Console Pack Assets", "Domains Pack", "Events Pack", "La Cuca", "Monsters Pack", "Objects Pack",
            "Random Stuff", "Summons Pack", "Map: Atlas Map 1", "Map: Atlas Map 4", "Map: Atlas Blue",
            "Map: Atlas Light Purple", "Map: Atlas Purple", "Map: Glitches Maps", "Map: Custom Map", "Map: Maps Pack 1", "Map: Maps Pack 2",
            "Monster 2 (Azurite)", "GTH (Azurite)", "Huss (Azurite)",
            "HN FX", "Overkill Fire FX", "Portal FX",
            "Map: Atlas Map 2", "Map: Atlas Map 3", "Atlas Stuff Pack", "Car 1 (Alt)", "Developer Entity (Alt)", "Doug the Bug (Alt)",
            "Minos Prime (Alt)", "Songs Pack 1 (Alt)", "Twig (Alt)", "Dancing Boy (Qubit)", "Fishy Boy (Qubit)", "Red Bird (Qubit)", "Yeat (Qubit)"
        };

        public int SelectedAdminPropIndex;
        private readonly List<int> spawnedPropOrder = new List<int>();

        private bool lastLaserActive;
        private float nextLaserAt;
        private float nextBeamAt;
        private float nextAuraAt;
        private float nextMoveAt;
        private float nextScaleAt;
        private float lastSentScale = 1f;
        private float beaconUntil;
        private bool hasPrevHeldHandPos;
        private Vector3 prevHeldHandPos;
        private float portalCooldownUntil;
        private bool hasBluePortal;
        private bool hasOrangePortal;
        private Vector3 bluePortalPos;
        private Vector3 bluePortalNormal = Vector3.forward;
        private Vector3 orangePortalPos;
        private Vector3 orangePortalNormal = Vector3.forward;
        private GameObject bluePortalObj;
        private GameObject orangePortalObj;
        private readonly Dictionary<int, GameObject> jetpackFlames = new Dictionary<int, GameObject>();
        private readonly HashSet<int> jetpackActiveActors = new HashSet<int>();
        private AudioClip whooshClip;
        private AudioClip slamClip;
        private AudioClip equipClip;
        private AudioClip wandClip;
        private AudioClip sprayClip;
        private AudioClip squeakClip;
        private float nextItemUseAt;
        private float nextSwingCheckAt;
        private float nextLaserActionAt;
        private float nextCheezburgerEatAt;
        private float nextBasketballDunkAt;
        private bool miniTravisHandEventActive;

        // Bait Menu (World) state
        public bool BaitMenuWorldActive { get; private set; }
        private int baitMenuWorldAssetId = -1;

        // Noli Star state
        public bool NoliStarEnabled { get; private set; }
        public int NoliStarPlacementMode { get; set; } = 0; // 0 = Right Hand, 1 = Left Hand, 2 = Above Head
        public static readonly string[] NoliStarPlacementLabels = { "Right Hand", "Left Hand", "Above Head" };
        public bool NoliStarSilent { get; set; } = false;
        private enum NoliStarState { Idle, Aiming, Throwing, Exploding }
        private NoliStarState noliState = NoliStarState.Idle;
        private int noliStarAssetId = -1;
        private int noliMusicAssetId = -1;
        private Vector3 noliStarPos;
        private Quaternion noliStarRot = Quaternion.identity;
        private Vector3 noliThrowDir = Vector3.forward;
        private Vector3 noliAimPoint;
        private float noliThrowStartTime;
        private float noliRespawnTime;
        private float noliNextNetSyncAt;
        private GameObject noliAimIndicator;
        private bool noliPrevTriggerHeld;
        private bool lastWeaponVelTooHigh;
        private readonly List<VRRig> lastWeaponHits = new List<VRRig>(4);
        private readonly Dictionary<int, float> swingHitCooldowns = new Dictionary<int, float>();
        private Coroutine donationNukeAutoStopCo;

        private sealed class TempSpark
        {
            public GameObject Go;
            public Vector3 Vel;
            public Color BaseColor;
            public float Age;
            public float Life;
        }
        private readonly List<TempSpark> tempSparks = new List<TempSpark>(48);

        // Visual pools (menu users only)
        private sealed class AdminCrownEntry
        {
            public GameObject Go;
            public Renderer Ren;
            public Material Mat;
            public GameObject NameCanvasGo;
            public Text NameLabel;
        }
        private sealed class UserNametagEntry
        {
            public GameObject Go;
            public Text Label;
        }
        private sealed class ConsoleAssetRecord
        {
            public int AssetId;
            public string BundleName;
            public string AssetName;
            public GameObject Go;
            public bool ModifiedPos;
            public Vector3 Pos;
            public bool ModifiedRot;
            public Quaternion Rot = Quaternion.identity;
            public bool ModifiedLocalPos;
            public Vector3 LocalPos;
            public bool ModifiedLocalRot;
            public Quaternion LocalRot = Quaternion.identity;
            public bool ModifiedScale;
            public Vector3 Scale = Vector3.one;
            public int AnchorIndex = -1;
            public int AnchorActor;
            public bool HasColor;
            public Color Color = Color.white;
            public string Text;
            public string VideoUrl;
            public float Volume = -1f;
        }
        private sealed class ToastFeedEntry
        {
            public string Key;
            public string RichLine;
            public int Count;
            public float ExpireAt;
        }
        private const int LocalCrownKey = -999;
        private const int MaxToastFeedLines = 6;
        private readonly Dictionary<int, AdminCrownEntry> adminCrowns = new Dictionary<int, AdminCrownEntry>();
        private readonly Dictionary<int, int> remoteAdminBadgeIndices = new Dictionary<int, int>();
        private readonly Dictionary<string, Texture2D> badgeIconTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> pendingBadgeIconPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, LineRenderer> activeLaserCores = new Dictionary<int, LineRenderer>();
        private readonly Dictionary<string, float> recentCmdTimestamps = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, ConsoleAssetRecord> consoleAssetRecords = new Dictionary<int, ConsoleAssetRecord>();
        private readonly Dictionary<int, int> indicatorFrameCounts = new Dictionary<int, int>();
        private int lastIndicatorFrame = -1;
        private readonly List<ToastFeedEntry> toastFeed = new List<ToastFeedEntry>(16);
        private bool hookedNetworkSystem;
        private bool lastBroadcastGunEquipped;
        private bool lastBroadcastGunLeft;
        private string lastBroadcastGunBundle = "console.main1:Pistol";
        private Vector3 lastLiveEventPos;
        private Quaternion lastLiveEventRot = Quaternion.identity;
        private Vector3 lastLiveEventScale = Vector3.one;
        private int lastLiveEventSongIdx;
        private bool lastJwHideWorld = true, lastJwPlayerWings = true, lastJwLogo = true;
        private float lastJwVol = 0.9f, lastJwDist = 52f, lastJwScale = 22f;
        private string lastHoloBannerText = "";
        private bool lastHoloBannerOnBots;
        private readonly HashSet<int> badgeSeenCache = new HashSet<int>();
        private readonly List<int> badgeRemoveCache = new List<int>(16);
        private Texture2D adminCrownTexture;
        private Texture2D ownerBananaTexture;
        private Material adminCrownMaterial;
        private bool crownTextureRequested;
        private readonly Dictionary<int, UserNametagEntry> userNametags = new Dictionary<int, UserNametagEntry>();
        private bool anyUserOverlaysShown;
        private readonly Dictionary<int, LineRenderer> activeLasers = new Dictionary<int, LineRenderer>();
        private readonly Dictionary<int, LineRenderer> tracerLines = new Dictionary<int, LineRenderer>();
        private readonly Dictionary<int, RemoteGunState> remoteGuns = new Dictionary<int, RemoteGunState>();
        private readonly Dictionary<int, GameObject> spawnedAssets = new Dictionary<int, GameObject>();
        private readonly List<GameObject> spawnedPlatforms = new List<GameObject>();
        private readonly List<TimedLine> tempLines = new List<TimedLine>(24);
        private readonly List<GameObject> tempLights = new List<GameObject>(8);
        private GameObject activeLiveEventRoot;
        private AudioSource activeLiveEventAudio;
        private string activeLiveEventId = "";
        private string activeLiveEventBundle = "";
        private Coroutine activeLiveEventCo;
        public int SelectedTravisVariantIndex;
        public int SelectedConcertSongIndex;
        public int SelectedRepoEventIndex;
        public string ActiveLiveEventId => activeLiveEventId;
        public string ActiveLiveEventBundle => activeLiveEventBundle;
        public bool IsTravisEventRunning => (!string.IsNullOrEmpty(activeLiveEventId) && activeLiveEventId.StartsWith("travis", StringComparison.OrdinalIgnoreCase)) || (miniTravisHandEventActive && EquippedAdminItemIndex > 0 && EquippedAdminItemIndex < AdminItemBundleNames.Length && string.Equals(AdminItemBundleNames[EquippedAdminItemIndex], "minitravis:travisscott", StringComparison.OrdinalIgnoreCase));
        public bool IsConcertEventRunning => string.Equals(activeLiveEventId, "concert", StringComparison.OrdinalIgnoreCase);
        public bool IsAnyLiveEventRunning => IsJuiceWrldRunning || !string.IsNullOrEmpty(activeLiveEventId);
        // Admin Hand Items (strictly attached to the ADMIN's VR hand, never bots!) - all pre-existing Seralyth/Console & PixelCattt/Console ServerData holdables
        public static readonly string[] AdminItemBundleNames =
        {
            "none", "banhammer", "zeldasword", "mcsword", "mccsword", "heavenswordfixed", "heavensword",
            "enderscythe", "mistscythe", "bouncyhammer", "enderhammer", "starwand", "broom",
            "powerglove", "medkit", "shibaholdable", "spraypaint", "basketball", "enderbasketball",
            "portalsword", "stormblade", "rgbendersword", "boryrosesword", "icesroseword", "kittysword",
            "blackrsword", "brsword", "rbsword", "dragonclaw", "karambit", "knife", "realknife",
            "btools", "rblxcarpet", "iphone", "jukebox", "wings", "super-crown",
            "clickbaitmenu", "iimenu", "jobapplication",
            // Additional pre-existing holdables/weapons/FX from PixelCattt/Console/ServerData
            "rosesword", "scythe", "whiterose", "cherrybomb", "boomywoomy", "donationnuke",
            "flamething", "flasheffects", "beam", "namelesslaser", "purpleshoot",
            "blackstar", "bloodstar", "endportalstar", "errorstar", "star_win", "starpe",
            "starglitcher", "domain", "novadomain", "cosmetics", "hishiba",
            "netflix", "roblox", "menuobject", "overkillcharge",
            // Additional pre-existing holdables/weapons/FX/cosmetics from ImudTrust-Projects/CXS-AssetBundles/ServerData
            "energysword", "aura", "cosmetics2", "brite", "crosser", "effects",
            "nameless", "novaindihcatah", "ra", "raa", "ravyravy", "saoplayericon",
            "sis", "sp", "tri", "ccc", "colii", "fullysetcoli",
            // Additional pre-existing holdables/FX from AzuriteSoftware/Console/ServerData
            "blue", "red", "purple", "raaa", "raaaa",
            // Additional pre-existing weapon from ethanhchase14-hub/Consoleidk/ServerData
            "starpiercer",
            // Additional exact multi-asset holdables from PixelCattt/Pixelyth-Menu/Mods/Admin.cs
            "console.main1:Pistol",
            "consolehamburburassets:Sword",
            "console.main1:Sword",
            "consolehamburburassets:Axe",
            "clickbaitmenu:Duck",
            "effects:rblxcheezburger",
            "minitravis:travisscott",
            "console.main1:Coin",
            "pigeon",
            "consolehamburburassets:bag",
            "consolehamburburassets:KormakurSign",
            "console.main1:Boombox",
            "console.main1:VideoPlayer",
            "consolehamburburassets:samsungphone",
            "consolehamburburassets:iPhone",
            // Discovered Console-API fork holdables/weapons/FX (Deez, HZMGTX, AltAchiever1)
            "l115a33", "portalgun", "sawgun", "shotgun1", "glockgunglockgun",
            "bluelasergun", "redlasergun", "raygun", "diamondpick", "makerpen",
            "bloxycola", "nukacola", "gnukacola", "snukacola", "rblxpizza",
            "invispot", "plumbus", "greennes", "bothblackholes",
            // Additional Console assets from console.main1, consolehamburburassets, Seralyth, PixelCattt, QubitGT, HZMGTX, AltAchiever1
            "console.main1:PhysicsGun", "console.main1:MediaPlayer", "console.main1:ImageRenderer", "console.main1:SoundPlayer",
            "consolehamburburassets:wiiremote", "consolehamburburassets:wiiclicker", "consolehamburburassets:barkmenu", "consolehamburburassets:burger",
            "consolehamburburassets:rat", "consolehamburburassets:nuke", "consolehamburburassets:TV", "consolehamburburassets:sofa",
            "overkillgun", "overkillfire", "football", "wii", "commandblock", "friendmirror",
            "maxwell", "dancingboy", "fishyboy", "redbird", "yeat", "twig", "chair", "gun", "vr",
            "soggy", "smurfcat", "mrbeast_meme", "lowtaper", "skibidi toilet", "tung-tung-tung-sahur",
            "patapim", "pizzaman", "runningfreddy", "scarylarry", "sonic", "baldi", "amongus_red", "amongus_pink"
        };

        public static readonly string[] AdminItemLabels =
        {
            "None (Unequip)", "Ban Hammer", "Zelda Sword", "Minecraft Sword", "MC Sword (Alt)", "Heaven Sword (Fixed)", "Heaven Sword",
            "Ender Scythe", "Mist Scythe", "Bouncy Hammer", "Ender Hammer", "Star Wand", "Magic Broom",
            "Power Glove", "Medkit", "Shiba Holdable", "Spray Paint", "Basketball", "Ender Basketball",
            "Portal Sword", "Storm Blade", "RGB Ender Sword", "Bory Rose Sword", "Ice Rose Sword", "Kitty Sword",
            "Black Rose Sword", "BR Sword", "RB Sword", "Dragon Claw", "Karambit", "Knife", "Real Knife",
            "BTools", "Roblox Carpet", "iPhone", "Jukebox", "Wings", "Super Crown",
            "Clickbait Menu", "ii Menu", "Job Application",
            "Rose Sword (PixelCattt)", "Scythe (PixelCattt)", "White Rose Sword", "Cherry Bomb", "Boomy Woomy", "Donation Nuke",
            "Flame Thing", "Flash Effects", "Beam", "Nameless Laser", "Purple Shoot",
            "Black Star", "Blood Star", "End Portal Star", "Error Star", "Star Win", "Star PE",
            "Star Glitcher", "Domain", "Nova Domain", "Cosmetics", "Hi Shiba",
            "Netflix", "Roblox", "Menu Object", "Overkill Charge",
            "Energy Sword (CXS)", "Aura FX (CXS)", "Cosmetics 2 (CXS)", "Brite", "Crosser", "Effects Pack",
            "Nameless", "Nova Indicator", "RA FX", "RAA FX", "Ravy Ravy", "SAO Player Icon",
            "SIS Holdable", "SP Holdable", "Tri Holdable", "CCC Pack", "Colii", "Fully Set Coli",
            "Blue FX (Azurite)", "Red FX (Azurite)", "Hollow Purple (Azurite)", "RAAA FX (Azurite)", "RAAAA FX (Azurite)",
            "Star Piercer (Consoleidk)",
            "Pistol (console.main1)",
            "Greatsword",
            "Roblox Sword (console.main1)",
            "Admin Axe",
            "Rubber Duck (clickbaitmenu)",
            "Cheeseburger (effects)",
            "Mini Travis Held (minitravis)",
            "Admin Coin (console.main1)",
            "Pigeon (Holdable)",
            "Admin Bag",
            "Caution Sign",
            "Boombox (Left Hand)",
            "Video Player (Left Hand)",
            "Samsung Phone (Left Hand)",
            "Admin iPhone (Left Hand)",
            "L115A3 Sniper (Deez)", "Portal Gun (Deez)", "Saw Gun (Deez)", "Shotgun (Deez)", "Glock Gun (HZMGTX)",
            "Blue Laser Gun (Alt)", "Red Laser Gun (Alt)", "Ray Gun (Alt)", "Diamond Pickaxe (Alt)", "Maker Pen (Alt)",
            "Bloxy Cola (Alt)", "Nuka-Cola (Alt)", "G Nuka-Cola (Alt)", "S Nuka-Cola (Alt)", "Roblox Pizza (Alt)",
            "Invisibility Potion (Alt)", "Plumbus (Alt)", "Green NES (Alt)", "Dual Black Holes (Alt)",
            "Physics Gun (console.main1)", "Media Player Screen (Video)", "Image Renderer (console.main1)", "Sound Player (console.main1)",
            "Wii Remote", "Wii Clicker", "Bark Menu", "Burger",
            "Rat", "Nuke", "TV Screen (Video)", "Sofa",
            "Overkill Gun", "Overkill Fire", "Football", "Wii Console", "Command Block", "Friend Mirror",
            "Maxwell Cat", "Dancing Boy", "Fishy Boy", "Red Bird", "Yeat", "Twig", "Chair", "Console Gun", "VR Headset",
            "Soggy Cat", "Smurf Cat", "MrBeast Meme", "Low Taper Fade", "Skibidi Toilet", "Tung Tung Sahur",
            "Patapim", "Pizza Man", "Running Freddy", "Scary Larry", "Sonic", "Baldi", "Among Us Red", "Among Us Pink"
        };

        private readonly struct HoldableSpec
        {
            public readonly string BundleName;
            public readonly string AssetName;
            public readonly int DefaultAnchor;      // 1 = LeftHand, 2 = RightHand, 3 = Body, 0 = respect toggle
            public readonly bool HasCustomTransform;
            public readonly Vector3 LocalPos;
            public readonly Vector3 LocalEuler;
            public readonly Vector3 LocalScale;
            public readonly string EquipSoundChild;
            public readonly string EquipSoundClip;
            public readonly string UseSoundChild;
            public readonly string UseSoundClip;
            public readonly string UseAnimChild;
            public readonly string UseAnimState;
            public readonly bool IsMeleeWeapon;
            public readonly float EquipMusicVolume;
            public readonly bool PreservePrefabTransform;
            public readonly bool ApplyScaleOnly;

            public HoldableSpec(
                string bundleName,
                string assetName,
                int defaultAnchor,
                bool hasCustomTransform,
                Vector3 localPos,
                Vector3 localEuler,
                Vector3 localScale,
                string equipSoundChild = "",
                string useSoundChild = "",
                string useAnimChild = "",
                string useAnimState = "",
                bool isMeleeWeapon = false,
                float equipMusicVolume = 0f,
                string equipSoundClip = "",
                string useSoundClip = "",
                bool preservePrefabTransform = false,
                bool applyScaleOnly = false)
            {
                BundleName = bundleName;
                AssetName = assetName;
                DefaultAnchor = defaultAnchor;
                HasCustomTransform = hasCustomTransform;
                LocalPos = localPos;
                LocalEuler = localEuler;
                LocalScale = localScale;
                EquipSoundChild = equipSoundChild;
                EquipSoundClip = equipSoundClip;
                UseSoundChild = useSoundChild;
                UseSoundClip = useSoundClip;
                UseAnimChild = useAnimChild;
                UseAnimState = useAnimState;
                IsMeleeWeapon = isMeleeWeapon;
                EquipMusicVolume = equipMusicVolume;
                PreservePrefabTransform = preservePrefabTransform;
                ApplyScaleOnly = applyScaleOnly;
            }
        }

        private static readonly HashSet<string> MultiAssetBundleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "console.main1", "consolehamburburassets", "effects", "btools", "events",
            "objects", "randomstuff", "monsters", "summons", "domains", "clickbaitmenu",
            "theend", "iimenu", "flasheffects"
        };

        public static bool IsMultiAssetBundle(string specOrBundle)
        {
            if (string.IsNullOrWhiteSpace(specOrBundle)) return false;
            ParseAssetKey(specOrBundle, out string bName, out _);
            return MultiAssetBundleNames.Contains(bName);
        }

        private static readonly Dictionary<string, HoldableSpec> AdminHoldableSpecs = new Dictionary<string, HoldableSpec>(StringComparer.OrdinalIgnoreCase)
        {
            { "console.main1:Pistol", new HoldableSpec("console.main1", "Pistol", 2, false, Vector3.zero, Vector3.zero, Vector3.one * 5f, "", "Model", "Model", "Shoot", false, 0f, "", "pistolshoot", preservePrefabTransform: true, applyScaleOnly: true) },
            { "consolehamburburassets:Sword", new HoldableSpec("consolehamburburassets", "Sword", 2, true, new Vector3(0.065f, 0.075f, 0.175f), new Vector3(0f, 92.6f, 87.1f), Vector3.one * 0.075f, "", "Model", "", "", true, 0f, "", "slash") },
            { "console.main1:Sword", new HoldableSpec("console.main1", "Sword", 2, true, Vector3.zero, Vector3.zero, Vector3.one, "Model", "Model", "", "", true, 0f, "unsheath", "slash") },
            { "rosesword", new HoldableSpec("rosesword", "RoseSword", 2, true, new Vector3(0.04f, 0.08f, 0.16f), new Vector3(355f, 360f, 255f), Vector3.one, "", "Model", "", "", true, 0f, "", "slash") },
            { "rbsword", new HoldableSpec("rbsword", "Sword", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "Sword", "Sword/SFX", "", "", true, 0.25f, "Music", "Swing1", preservePrefabTransform: true) },
            { "consolehamburburassets:Axe", new HoldableSpec("consolehamburburassets", "Axe", 2, true, new Vector3(0.05f, 0.05f, -0.025f), new Vector3(0f, 0f, 90f), Vector3.one * 5f, "", "Model", "", "", true, 0f, "", "slash") },
            { "karambit", new HoldableSpec("karambit", "Karambit", 2, true, new Vector3(0.04f, 0.065f, 0f), new Vector3(1.75f, 97.15f, 315.75f), Vector3.one, "Collider", "Stab", "", "", true, 0f, "csgo knife", "Stab") },
            { "scythe", new HoldableSpec("scythe", "Scythe", 2, true, new Vector3(0.0982f, 0.0146f, -0.28f), new Vector3(351.8879f, 354.9388f, 180f), Vector3.one, "", "Stab", "", "", true, 0f, "", "Stab") },
            { "clickbaitmenu", new HoldableSpec("clickbaitmenu", "Mod Menu", 2, true, new Vector3(0.112f, 0.118f, 0.036f), new Vector3(343.854f, 272.642f, 332.974f), Vector3.one) },
            { "clickbaitmenu:Duck", new HoldableSpec("clickbaitmenu", "Duck", 2, true, new Vector3(0.1f, 0.05f, 0.05f), new Vector3(0f, 0f, 160f), new Vector3(0.001f, 0.001f, 0.001f)) },
            { "effects:rblxcheezburger", new HoldableSpec("effects", "rblxcheezburger", 2, true, Vector3.zero, Vector3.zero, Vector3.one, "Sound", "Sound", "", "", false, 0f, "canihaveachezburger", "mmmchezburger") },
            { "minitravis:travisscott", new HoldableSpec("minitravis", "TravisScott", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "Sound", "", "", "", false, 0.85f, "minitravis", "", preservePrefabTransform: true) },
            { "basketball", new HoldableSpec("basketball", "Basketball", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "Model", "", "", "", false, 0.70f, "Music", "", preservePrefabTransform: true) },
            { "iphone", new HoldableSpec("iphone", "iPhone", 1, false, Vector3.zero, Vector3.zero, Vector3.one, preservePrefabTransform: true) },
            { "console.main1:PhysicsGun", new HoldableSpec("console.main1", "PhysicsGun", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "Audio", "", "", false, 0f, "", "zap", preservePrefabTransform: true) },
            { "console.main1:MediaPlayer", new HoldableSpec("console.main1", "MediaPlayer", 1, true, new Vector3(0f, 0.04f, 0.14f), Vector3.zero, new Vector3(0.05f, 0.05f, 0.05f)) },
            { "consolehamburburassets:wiiremote", new HoldableSpec("consolehamburburassets", "wiiremote", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", false, 0f, "wiistart", "wiiclick", preservePrefabTransform: true) },
            { "consolehamburburassets:TV", new HoldableSpec("consolehamburburassets", "TV", 1, true, new Vector3(0f, 0.06f, 0.25f), Vector3.zero, new Vector3(0.22f, 0.22f, 0.22f)) },
            { "console.main1:Coin", new HoldableSpec("console.main1", "Coin", 2, true, new Vector3(0.01f, 0.005f, 0f), Vector3.zero, Vector3.one, "", "CoinHolder", "CoinHolder", "Heads", false, 0f, "", "flip") },
            { "shibaholdable", new HoldableSpec("shibaholdable", "shiba", 2, true, new Vector3(0.0291f, 0.0927f, 0.1826f), new Vector3(9.0192f, 18.5675f, 68.2654f), new Vector3(25f, 25f, 25f)) },
            { "pigeon", new HoldableSpec("pigeon", "Pigeon", 2, true, new Vector3(0.16f, 0.0236f, -0.0764f), new Vector3(345.613f, 303.5778f, 89.6919f), Vector3.one) },
            { "consolehamburburassets:bag", new HoldableSpec("consolehamburburassets", "bag", 2, true, new Vector3(0.2f, -0.05f, 0f), new Vector3(0f, 0f, 90f), Vector3.one * 15f) },
            { "consolehamburburassets:KormakurSign", new HoldableSpec("consolehamburburassets", "KormakurSign", 2, true, new Vector3(0.26f, -0.225f, -0.027f), new Vector3(350.215f, 264.852f, 275.7f), Vector3.one) },
            { "console.main1:Boombox", new HoldableSpec("console.main1", "Boombox", 1, true, new Vector3(-0.025f, 0.025f, 0.15f), new Vector3(0f, 90f, 90f), Vector3.one) },
            { "console.main1:VideoPlayer", new HoldableSpec("console.main1", "VideoPlayer", 1, true, new Vector3(0f, 0.04f, 0.12f), Vector3.zero, new Vector3(0.05f, 0.05f, 0.05f)) },
            { "consolehamburburassets:samsungphone", new HoldableSpec("consolehamburburassets", "samsungphone", 1, true, new Vector3(-0.075f, 0.1f, 0f), new Vector3(80f, 90f, 180f), Vector3.one * 0.3f) },
            { "consolehamburburassets:iPhone", new HoldableSpec("consolehamburburassets", "iPhone", 1, true, new Vector3(-0.075f, 0.1f, 0f), new Vector3(80f, 90f, 180f), Vector3.one * 0.3f) },
            // Existing Seralyth/Console melee weapons (keep baked prefab transform + enable SwingWeapon hit detection)
            { "banhammer", new HoldableSpec("banhammer", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "zeldasword", new HoldableSpec("zeldasword", "MasterSword", 2, true, new Vector3(0.048f, 0.082f, 0.425f), new Vector3(0f, 180f, 0f), Vector3.one * 1.15f, "", "Slash", "", "", true, 0f, "", "slash") },
            { "mcsword", new HoldableSpec("mcsword", "Sword", 2, true, new Vector3(0.048f, 0.082f, 0.057f), new Vector3(45f, 0f, 90f), Vector3.one * 0.020f, "", "Swing", "", "", true) },
            { "mccsword", new HoldableSpec("mccsword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "heavenswordfixed", new HoldableSpec("heavenswordfixed", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "heavensword", new HoldableSpec("heavensword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "enderscythe", new HoldableSpec("enderscythe", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "mistscythe", new HoldableSpec("mistscythe", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "bouncyhammer", new HoldableSpec("bouncyhammer", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "enderhammer", new HoldableSpec("enderhammer", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "portalsword", new HoldableSpec("portalsword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "stormblade", new HoldableSpec("stormblade", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "rgbendersword", new HoldableSpec("rgbendersword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "boryrosesword", new HoldableSpec("boryrosesword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "icesroseword", new HoldableSpec("icesroseword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "kittysword", new HoldableSpec("kittysword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "blackrsword", new HoldableSpec("blackrsword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "brsword", new HoldableSpec("brsword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "dragonclaw", new HoldableSpec("dragonclaw", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "knife", new HoldableSpec("knife", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "realknife", new HoldableSpec("realknife", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "whiterose", new HoldableSpec("whiterose", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "energysword", new HoldableSpec("energysword", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) },
            { "starpiercer", new HoldableSpec("starpiercer", "", 2, false, Vector3.zero, Vector3.zero, Vector3.one, "", "", "", "", true) }
        };

        private static bool IsMeleeWeaponKey(string specKey)
        {
            if (string.IsNullOrWhiteSpace(specKey)) return false;
            return AdminHoldableSpecs.TryGetValue(specKey.Trim(), out var spec) && spec.IsMeleeWeapon;
        }

        private static void ParseAssetKey(string spec, out string bundleName, out string assetName)
        {
            if (string.IsNullOrWhiteSpace(spec))
            {
                bundleName = "console.main1";
                assetName = "Pistol";
                return;
            }
            string s = spec.Trim();
            int colon = s.IndexOf(':');
            if (colon > 0 && colon < s.Length - 1)
            {
                bundleName = s.Substring(0, colon).Trim().ToLowerInvariant();
                assetName = s.Substring(colon + 1).Trim();
            }
            else
            {
                bundleName = s.ToLowerInvariant();
                assetName = "";
            }
        }

        public static void AlignAssetLightsAndEffects(GameObject root, float scaleFactor, bool isLiveEvent)
        {
            if (root == null) return;
            try
            {
                // Preserve repository lights, particles, and visual styling untouched;
                // only clear TrailRenderer history so trails do not streak from (0,0,0) on spawn.
                var trails = root.GetComponentsInChildren<TrailRenderer>(true);
                for (int i = 0; i < trails.Length; i++)
                {
                    if (trails[i] != null) trails[i].Clear();
                }
            }
            catch { }
        }

        private static bool IsLongOrLoopingAdminClip(AudioClip clip, string sourceName = "")
        {
            if (clip == null) return true;
            if (clip.length > 5.0f) return true;
            string cName = clip.name ?? "";
            string sName = sourceName ?? "";
            string[] bad = { "music", "song", "theme", "ambient", "master", "loop", "noli", "nulli", "track", "bgm", "soundtrack" };
            for (int i = 0; i < bad.Length; i++)
            {
                if (cName.IndexOf(bad[i], StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sName.IndexOf(bad[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static AudioClip PickShortAdminSfxClip(AudioClip[] clips, bool preferUseSound)
        {
            if (clips == null || clips.Length == 0) return null;
            var shortClips = new List<AudioClip>(clips.Length);
            string[] useKeywords = { "swing", "slash", "stab", "hit", "use", "fire", "shoot", "flip", "mmm", "bonk", "clang", "whoosh", "slice" };
            string[] equipKeywords = { "equip", "unsheath", "draw", "knife", "canihave", "click", "open" };
            string[] keywords = preferUseSound ? useKeywords : equipKeywords;

            var preferred = new List<AudioClip>(clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[i];
                if (c == null || c.length <= 0.02f || c.length > 4.5f || IsLongOrLoopingAdminClip(c)) continue;
                shortClips.Add(c);
                string cn = c.name ?? "";
                for (int k = 0; k < keywords.Length; k++)
                {
                    if (cn.IndexOf(keywords[k], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        preferred.Add(c);
                        break;
                    }
                }
            }
            if (preferred.Count > 0)
                return preferred[UnityEngine.Random.Range(0, preferred.Count)];
            if (preferUseSound && shortClips.Count > 0)
                return shortClips[UnityEngine.Random.Range(0, shortClips.Count)];
            return null;
        }

        private static void StopAndMuteHierarchyAudio(GameObject go)
        {
            if (go == null) return;
            try
            {
                var auds = go.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < auds.Length; i++)
                {
                    var aud = auds[i];
                    if (aud == null) continue;
                    try
                    {
                        aud.Stop();
                        aud.loop = false;
                        aud.playOnAwake = false;
                        aud.mute = true;
                    }
                    catch { }
                }
            }
            catch { }
        }

        private bool PlayAssetChildSound(GameObject root, string bundleSpec, string childPath, string clipName, Vector3 fallbackPos, float volume = 0.80f, bool loop = false, AudioSource itemFallbackSrc = null)
        {
            AudioClip clip = !string.IsNullOrEmpty(clipName) ? FindBundleAudioClip(bundleSpec, clipName) : null;
            AudioSource src = !string.IsNullOrEmpty(childPath) ? FindChildAudioSource(root, childPath) : null;
            if (src != null)
            {
                if (clip == null) clip = src.clip;
                if (clip != null)
                {
                    if (!loop && IsLongOrLoopingAdminClip(clip, src.gameObject.name))
                        return false;
                    src.playOnAwake = false;
                    src.mute = false;
                    src.spatialBlend = 0.25f;
                    src.minDistance = 2f;
                    src.maxDistance = 30f;
                    src.volume = volume;
                    src.loop = loop;
                    if (loop) { src.clip = clip; try { src.Play(); return true; } catch { } }
                    else { try { src.pitch = UnityEngine.Random.Range(0.95f, 1.05f); src.PlayOneShot(clip); return true; } catch { } }
                }
            }
            if (clip != null)
            {
                if (!loop && IsLongOrLoopingAdminClip(clip))
                    return false;
                if (itemFallbackSrc != null)
                {
                    try
                    {
                        itemFallbackSrc.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
                        itemFallbackSrc.PlayOneShot(clip, Mathf.Clamp01(volume));
                        return true;
                    }
                    catch { }
                }
                PlaySfxAt(clip, fallbackPos, volume);
                return true;
            }
            return false;
        }

        private static AudioSource FindChildAudioSource(GameObject root, string childPath)
        {
            if (root == null || string.IsNullOrEmpty(childPath)) return null;
            Transform tf = root.transform.Find(childPath);
            if (tf != null)
            {
                var a = tf.GetComponent<AudioSource>();
                if (a != null) return a;
                a = tf.GetComponentInChildren<AudioSource>(true);
                if (a != null) return a;
            }
            int slash = childPath.LastIndexOf('/');
            string leaf = slash >= 0 ? childPath.Substring(slash + 1) : childPath;
            string parentPath = slash >= 0 ? childPath.Substring(0, slash) : "";
            if (!string.IsNullOrEmpty(parentPath))
            {
                Transform ptf = root.transform.Find(parentPath);
                if (ptf != null)
                {
                    foreach (var a in ptf.GetComponentsInChildren<AudioSource>(true))
                    {
                        if (a != null && ((a.gameObject.name != null && a.gameObject.name.IndexOf(leaf, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                          (a.clip != null && a.clip.name != null && a.clip.name.IndexOf(leaf, StringComparison.OrdinalIgnoreCase) >= 0)))
                            return a;
                    }
                }
            }
            foreach (var a in root.GetComponentsInChildren<AudioSource>(true))
            {
                if (a != null && ((a.gameObject.name != null && a.gameObject.name.IndexOf(leaf, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                  (a.clip != null && a.clip.name != null && a.clip.name.IndexOf(leaf, StringComparison.OrdinalIgnoreCase) >= 0)))
                    return a;
            }
            return null;
        }

        private static Animator FindChildAnimator(GameObject root, string childPath)
        {
            if (root == null) return null;
            if (!string.IsNullOrEmpty(childPath))
            {
                Transform tf = root.transform.Find(childPath);
                if (tf != null)
                {
                    var an = tf.GetComponent<Animator>();
                    if (an != null) return an;
                    an = tf.GetComponentInChildren<Animator>(true);
                    if (an != null) return an;
                }
            }
            return root.GetComponentInChildren<Animator>(true);
        }

        private sealed class AdminHandItemState
        {
            public GameObject Root;
            public readonly List<GameObject> ExtraRoots = new List<GameObject>();
            public string BundleName;
            public string AssetSpecKey;
            public bool LeftHand;
            public bool IsMultiAnchorFx;
            public Animator[] Animators = Array.Empty<Animator>();
            public Animation[] LegacyAnims = Array.Empty<Animation>();
            public ParticleSystem[] Particles = Array.Empty<ParticleSystem>();
            public AudioSource[] AudioSources = Array.Empty<AudioSource>();
            public AudioSource ItemSfxSource;
            public AudioClip[] BundleClips = Array.Empty<AudioClip>();
            public Vector3 BaseLocalPos;
            public Quaternion BaseLocalRot = Quaternion.identity;
            public Vector3 BaseLocalScale = Vector3.one;
            public float UseKick;
            public int PistolResetSeq;

            public void DestroyAll()
            {
                if (ItemSfxSource != null)
                {
                    try { ItemSfxSource.Stop(); ItemSfxSource.loop = false; ItemSfxSource.playOnAwake = false; ItemSfxSource.mute = true; } catch { }
                    ItemSfxSource = null;
                }
                if (AudioSources != null)
                {
                    for (int i = 0; i < AudioSources.Length; i++)
                    {
                        var aud = AudioSources[i];
                        if (aud == null) continue;
                        try { aud.Stop(); aud.loop = false; aud.playOnAwake = false; aud.mute = true; } catch { }
                    }
                    AudioSources = Array.Empty<AudioSource>();
                }
                if (Root != null)
                {
                    StopAndMuteHierarchyAudio(Root);
                    UnityEngine.Object.Destroy(Root);
                }
                Root = null;
                for (int i = 0; i < ExtraRoots.Count; i++)
                {
                    if (ExtraRoots[i] != null)
                    {
                        StopAndMuteHierarchyAudio(ExtraRoots[i]);
                        UnityEngine.Object.Destroy(ExtraRoots[i]);
                    }
                }
                ExtraRoots.Clear();
            }
        }

        private readonly Dictionary<int, (float scale, int spinMode)> adminHoldableFx = new Dictionary<int, (float scale, int spinMode)>();

        public int EquippedAdminItemIndex;
        public bool AdminItemLeftHand;
        private readonly Dictionary<int, AdminHandItemState> adminHandItems = new Dictionary<int, AdminHandItemState>();
        private readonly Dictionary<int, int> adminHandItemVersion = new Dictionary<int, int>();
        private readonly Dictionary<int, (string bundleName, bool leftHand)> pendingRemoteAdminItems = new Dictionary<int, (string, bool)>();
        private float nextPendingItemRetryAt;
        private const int HeldItemStdAssetIdBase = 770000;
        private const int LiveEventStdAssetId = 68950;
        private const int AdminVideoStdAssetId = 68350;
        private const int HeldGunStdAssetIdBase = 780000;
        private float lastGunAnimBroadcastAt = -10f;
        private bool dtasloiFeedStarted;

        private readonly Dictionary<string, AssetBundle> bundleCache = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, GameObject> loadedGunPrefabs = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip[]> bundleAudioClips = new Dictionary<string, AudioClip[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, AudioClip>> bundleAudioClipsByName = new Dictionary<string, Dictionary<string, AudioClip>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Action<AssetBundle>>> pendingBundleCallbacks = new Dictionary<string, List<Action<AssetBundle>>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> failedBundleCache = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public AudioClip[] GetBundleAudioClips(string bundleName)
        {
            if (string.IsNullOrWhiteSpace(bundleName)) return Array.Empty<AudioClip>();
            ParseAssetKey(bundleName, out string bName, out _);
            if (bundleAudioClips.TryGetValue(bName, out var clips) && clips != null)
                return clips;
            return Array.Empty<AudioClip>();
        }

        public AudioClip FindBundleAudioClip(string bundleName, string clipNamePart)
        {
            if (string.IsNullOrWhiteSpace(bundleName)) return null;
            ParseAssetKey(bundleName, out string key, out _);
            if (!string.IsNullOrWhiteSpace(clipNamePart))
            {
                string rawTarget = clipNamePart.Trim();
                string target = Path.GetFileNameWithoutExtension(rawTarget).ToLowerInvariant();
                if (bundleAudioClipsByName.TryGetValue(key, out var map) && map != null)
                {
                    if (map.TryGetValue(target, out var exact) && exact != null) return exact;
                    foreach (var kv in map)
                    {
                        if (kv.Value != null && kv.Key.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0)
                            return kv.Value;
                    }
                }
                if (bundleCache.TryGetValue(key, out var bundle) && bundle != null)
                {
                    try
                    {
                        var direct = bundle.LoadAsset<AudioClip>(rawTarget);
                        if (direct == null && !string.Equals(rawTarget, target, StringComparison.OrdinalIgnoreCase))
                            direct = bundle.LoadAsset<AudioClip>(target);
                        if (direct != null)
                        {
                            if (!bundleAudioClipsByName.TryGetValue(key, out var cacheMap) || cacheMap == null)
                            {
                                cacheMap = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
                                bundleAudioClipsByName[key] = cacheMap;
                            }
                            cacheMap[target] = direct;
                            if (!string.IsNullOrEmpty(direct.name)) cacheMap[direct.name] = direct;
                            return direct;
                        }
                    }
                    catch { }
                }
                return null;
            }
            var arr = GetBundleAudioClips(key);
            return arr.Length > 0 ? arr[0] : null;
        }

        // Notification banner HUD (VR + PC)
        private GameObject toastCanvasObj;
        private Canvas toastCanvas;
        private Text toastText;
        private Image toastBg;
        private Image toastBorder;
        private float toastUntil;
        private string toastMessage = "";

        private GameObject announceCanvasObj;
        private Canvas announceCanvas;
        private Text announceHeaderText;
        private Text announceBodyText;
        private Image announceBg;
        private Image announceAccentBar;
        private Image announceBorder;
        private float announceUntil;
        private string announceMessage = "";
        private AudioClip announceChimeClip;

        private bool savedFog;
        private Color savedFogColor;
        private float savedFogStart;
        private float savedFogEnd;
        private bool fogSaved;

        public static BananaConsole EnsureInitialized(MenuConfig cfg, string baseDir = "")
        {
            if (Instance != null)
            {
                if (cfg != null) { Instance.config = cfg; Instance.LoadFromConfig(cfg); }
                if (!string.IsNullOrEmpty(baseDir)) Instance.cacheBaseDir = baseDir;
                return Instance;
            }
            var go = new GameObject("YellowBotMenu_BananaConsole");
            DontDestroyOnLoad(go);
            var c = go.AddComponent<BananaConsole>();
            c.config = cfg ?? new MenuConfig();
            c.cacheBaseDir = baseDir ?? "";
            c.LoadFromConfig(c.config);
            Instance = c;
            return c;
        }

        public void LoadFromConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            AdminSwordTrailFx = cfg.AdminSwordTrailFx;
            AdminHammerSlam = cfg.AdminHammerSlam;
            AdminMeleeHitAction = Mathf.Clamp(cfg.AdminMeleeHitAction, 0, 3);
            AdminScaleHotkey = cfg.AdminScaleHotkey;
            SelectedAdminPropIndex = Mathf.Clamp(cfg.SelectedAdminPropIndex, 0, AdminPropBundleNames.Length - 1);
            HideAdminCrown = cfg.HideAdminCrown;
            EquippedAdminItemIndex = Mathf.Clamp(cfg.EquippedAdminItemIndex, 0, AdminItemBundleNames.Length - 1);
            AdminItemLeftHand = cfg.AdminItemLeftHand;
            AdminBadgeIconIndex = Mathf.Clamp(cfg.AdminBadgeIconIndex, 0, AdminBadgeIconPaths.Length - 1);
            if (!string.IsNullOrWhiteSpace(cfg.AdminNotifyText))
                AdminNotifyText = cfg.AdminNotifyText;
            MenuUserTracers = cfg.MenuUserTracers;
            MenuUserNametags = cfg.MenuUserNametags;
            AutoScanConsoleUsers = cfg.AutoScanConsoleUsers;
            ConsoleUserBeaconsEnabled = cfg.ConsoleUserBeaconsEnabled;

            // Admin & Console Toggles
            AdminHandLaser = cfg.AdminHandLaser;
            AdminHandLaserKick = cfg.AdminHandLaserKick;
            AdminHandLaserCloseGame = cfg.AdminHandLaserCloseGame;
            AdminRainbowBeam = cfg.AdminRainbowBeam;
            LightningAura = cfg.LightningAura;
            LightningAuraKick = cfg.LightningAuraKick;
            LightningAuraCloseGame = cfg.LightningAuraCloseGame;
            AdminWeaponSwingKick = cfg.AdminWeaponSwingKick;
            AdminWeaponSwingCloseGame = cfg.AdminWeaponSwingCloseGame;
            OrbitAllMenuUsers = cfg.OrbitAllMenuUsers;
            FlyAllMenuUsers = cfg.FlyAllMenuUsers;
            SyncNetworkScale = cfg.SyncNetworkScale;
            AdminNetworkScale = cfg.AdminNetworkScale <= 0.05f ? 1.0f : Mathf.Clamp(cfg.AdminNetworkScale, 0.25f, 4.0f);
            AdminJetpack = cfg.AdminJetpack;
            AdminGlobalSpatialVoice = cfg.AdminGlobalSpatialVoice;
            AdminMaterialIndex = Mathf.Clamp(cfg.AdminMaterialIndex, 0, AdminMaterialLabels.Length - 1);
            SelectedFlashTrailIndex = Mathf.Clamp(cfg.SelectedFlashTrailIndex, 0, FlashTrailNames.Length - 1);
            SelectedAdminAudioIndex = Mathf.Max(0, cfg.SelectedAdminAudioIndex);
            SelectedAdminVideoIndex = Mathf.Max(0, cfg.SelectedAdminVideoIndex);
            SelectedTravisVariantIndex = Mathf.Clamp(cfg.SelectedTravisVariantIndex, 0, TravisVariantBundleNames.Length - 1);
            SelectedConcertSongIndex = Mathf.Clamp(cfg.SelectedConcertSongIndex, 0, ConcertSongFiles.Length - 1);
            SelectedRepoEventIndex = Mathf.Clamp(cfg.SelectedRepoEventIndex, 0, RepoEventIds.Length - 1);
            CrossMenuTargetFilter = Mathf.Max(0, cfg.CrossMenuTargetFilter);
            CrossMenuScaleIndex = Mathf.Max(0, cfg.CrossMenuScaleIndex);
            CrossMenuWeatherIndex = Mathf.Max(0, cfg.CrossMenuWeatherIndex);
            CrossMenuTimeIndex = Mathf.Max(0, cfg.CrossMenuTimeIndex);
            CrossMenuFogIndex = Mathf.Max(0, cfg.CrossMenuFogIndex);
            CrossMenuMaterialIndex = Mathf.Max(0, cfg.CrossMenuMaterialIndex);
            CrossMenuAssetPresetIndex = Mathf.Max(0, cfg.CrossMenuAssetPresetIndex);
            CrossMenuAssetAnchorIndex = Mathf.Max(0, cfg.CrossMenuAssetAnchorIndex);
            CrossMenuCustomAssetSpec = cfg.CrossMenuCustomAssetSpec ?? "";
            CrossMenuAssetScaleIndex = Mathf.Clamp(cfg.CrossMenuAssetScaleIndex, 0, CrossMenuAssetScaleValues.Length - 1);
            CrossMenuSoundName = string.IsNullOrWhiteSpace(cfg.CrossMenuSoundName) ? "Notif Sound.MP3" : cfg.CrossMenuSoundName;
            JwHideWorld = cfg.JwHideWorld;
            JwPlayerWings = cfg.JwPlayerWings;
            JwLowGravity = cfg.JwLowGravity;
            JwVolume = cfg.JwVolume <= 0.01f ? 0.9f : Mathf.Clamp(cfg.JwVolume, 0.05f, 1.5f);
            JwStageDistance = cfg.JwStageDistance <= 1f ? 52f : Mathf.Clamp(cfg.JwStageDistance, 10f, 150f);
            JwScale = cfg.JwScale <= 1f ? 22f : Mathf.Clamp(cfg.JwScale, 1f, 80f);
            NoliStarSilent = cfg.NoliStarSilent;
            DualConsoleCompatEnabled = cfg.DualConsoleCompatEnabled;
            appliedSavedAdminMods = false;
        }

        private bool appliedSavedAdminMods;

        public void WriteToConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            cfg.AdminSwordTrailFx = AdminSwordTrailFx;
            cfg.AdminHammerSlam = AdminHammerSlam;
            cfg.AdminMeleeHitAction = Mathf.Clamp(AdminMeleeHitAction, 0, 3);
            cfg.AdminScaleHotkey = AdminScaleHotkey;
            cfg.SelectedAdminPropIndex = Mathf.Clamp(SelectedAdminPropIndex, 0, AdminPropBundleNames.Length - 1);
            cfg.HideAdminCrown = HideAdminCrown;
            cfg.EquippedAdminItemIndex = Mathf.Clamp(EquippedAdminItemIndex, 0, AdminItemBundleNames.Length - 1);
            cfg.AdminItemLeftHand = AdminItemLeftHand;
            cfg.AdminBadgeIconIndex = Mathf.Clamp(AdminBadgeIconIndex, 0, AdminBadgeIconPaths.Length - 1);
            cfg.AdminNotifyText = AdminNotifyText ?? "Hello from Super Admin!";
            cfg.MenuUserTracers = MenuUserTracers;
            cfg.MenuUserNametags = MenuUserNametags;
            cfg.AutoScanConsoleUsers = AutoScanConsoleUsers;
            cfg.ConsoleUserBeaconsEnabled = ConsoleUserBeaconsEnabled;

            // Admin & Console Toggles
            cfg.AdminHandLaser = AdminHandLaser;
            cfg.AdminHandLaserKick = AdminHandLaserKick;
            cfg.AdminHandLaserCloseGame = AdminHandLaserCloseGame;
            cfg.AdminRainbowBeam = AdminRainbowBeam;
            cfg.LightningAura = LightningAura;
            cfg.LightningAuraKick = LightningAuraKick;
            cfg.LightningAuraCloseGame = LightningAuraCloseGame;
            cfg.AdminWeaponSwingKick = AdminWeaponSwingKick;
            cfg.AdminWeaponSwingCloseGame = AdminWeaponSwingCloseGame;
            cfg.OrbitAllMenuUsers = OrbitAllMenuUsers;
            cfg.FlyAllMenuUsers = FlyAllMenuUsers;
            cfg.SyncNetworkScale = SyncNetworkScale;
            cfg.AdminNetworkScale = Mathf.Clamp(AdminNetworkScale, 0.25f, 4.0f);
            cfg.AdminJetpack = AdminJetpack;
            cfg.AdminGlobalSpatialVoice = AdminGlobalSpatialVoice;
            cfg.AdminMaterialIndex = Mathf.Clamp(AdminMaterialIndex, 0, AdminMaterialLabels.Length - 1);
            cfg.SelectedFlashTrailIndex = Mathf.Clamp(SelectedFlashTrailIndex, 0, FlashTrailNames.Length - 1);
            cfg.SelectedAdminAudioIndex = Mathf.Max(0, SelectedAdminAudioIndex);
            cfg.SelectedAdminVideoIndex = Mathf.Max(0, SelectedAdminVideoIndex);
            cfg.SelectedTravisVariantIndex = Mathf.Clamp(SelectedTravisVariantIndex, 0, TravisVariantBundleNames.Length - 1);
            cfg.SelectedConcertSongIndex = Mathf.Clamp(SelectedConcertSongIndex, 0, ConcertSongFiles.Length - 1);
            cfg.SelectedRepoEventIndex = Mathf.Clamp(SelectedRepoEventIndex, 0, RepoEventIds.Length - 1);
            cfg.CrossMenuTargetFilter = Mathf.Max(0, CrossMenuTargetFilter);
            cfg.CrossMenuScaleIndex = Mathf.Max(0, CrossMenuScaleIndex);
            cfg.CrossMenuWeatherIndex = Mathf.Max(0, CrossMenuWeatherIndex);
            cfg.CrossMenuTimeIndex = Mathf.Max(0, CrossMenuTimeIndex);
            cfg.CrossMenuFogIndex = Mathf.Max(0, CrossMenuFogIndex);
            cfg.CrossMenuMaterialIndex = Mathf.Max(0, CrossMenuMaterialIndex);
            cfg.CrossMenuAssetPresetIndex = Mathf.Max(0, CrossMenuAssetPresetIndex);
            cfg.CrossMenuAssetAnchorIndex = Mathf.Max(0, CrossMenuAssetAnchorIndex);
            cfg.CrossMenuCustomAssetSpec = CrossMenuCustomAssetSpec ?? "";
            cfg.CrossMenuAssetScaleIndex = Mathf.Clamp(CrossMenuAssetScaleIndex, 0, CrossMenuAssetScaleValues.Length - 1);
            cfg.CrossMenuSoundName = string.IsNullOrWhiteSpace(CrossMenuSoundName) ? "Notif Sound.MP3" : CrossMenuSoundName;
            cfg.JwHideWorld = JwHideWorld;
            cfg.JwPlayerWings = JwPlayerWings;
            cfg.JwLowGravity = JwLowGravity;
            cfg.JwVolume = Mathf.Clamp(JwVolume, 0.05f, 1.5f);
            cfg.JwStageDistance = Mathf.Clamp(JwStageDistance, 10f, 150f);
            cfg.JwScale = Mathf.Clamp(JwScale, 1f, 80f);
            cfg.NoliStarEnabled = NoliStarEnabled;
            cfg.NoliStarSilent = NoliStarSilent;
            cfg.DualConsoleCompatEnabled = DualConsoleCompatEnabled;
        }

        public void SetAdminBadgeIcon(int idx)
        {
            AdminBadgeIconIndex = Mathf.Clamp(idx, 0, AdminBadgeIconPaths.Length - 1);
            StartCoroutine(LoadAdminBadgeTextureCoroutine(AdminBadgeIconPaths[AdminBadgeIconIndex]));
            if (IsLocalAdmin && PhotonNetwork.InRoom)
                ExecuteCommand("badge-icon", ReceiverGroup.Others, AdminBadgeIconIndex);
        }

        private void EnsureBadgeIconLoaded(string relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath)) return;
            if (badgeIconTextures.ContainsKey(relPath) || pendingBadgeIconPaths.Contains(relPath)) return;
            pendingBadgeIconPaths.Add(relPath);
            StartCoroutine(LoadAdminBadgeTextureCoroutine(relPath, updateLocalDefault: false));
        }

        public static string GetLocalUserId()
        {
            try
            {
                string id = PhotonNetwork.LocalPlayer?.UserId;
                if (string.IsNullOrEmpty(id))
                    id = NetworkSystem.Instance?.LocalPlayer?.UserId;
                if (string.IsNullOrEmpty(id))
                    id = GorillaNetworking.PlayFabAuthenticator.instance?.GetPlayFabPlayerId();
                if (!string.IsNullOrEmpty(id))
                    cachedLocalUserId = id.Trim().ToUpperInvariant();
            }
            catch { }
            return cachedLocalUserId;
        }

        public static bool IsOwnerAdmin(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return false;
            return OwnerAdministrators.Contains(userId.Trim());
        }

        public static bool IsAdmin(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return false;
            string uid = userId.Trim();
            return OwnerAdministrators.Contains(uid) || SuperAdministrators.Contains(uid) || Administrators.ContainsKey(uid);
        }

        public static bool IsSuperAdmin(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return false;
            string uid = userId.Trim();
            return OwnerAdministrators.Contains(uid) || SuperAdministrators.Contains(uid);
        }

        public static bool IsLocalOwnerAdmin => IsOwnerAdmin(GetLocalUserId());
        public static bool IsLocalAdmin => IsAdmin(GetLocalUserId());
        public static bool IsLocalSuperAdmin => IsSuperAdmin(GetLocalUserId());

        private Shader GetGuiShader()
        {
            if (cachedGuiShader == null)
                cachedGuiShader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default");
            return cachedGuiShader;
        }

        private Shader GetBodyShader()
        {
            if (cachedBodyShader == null)
                cachedBodyShader = Shader.Find("GorillaTag/UberShader")
                    ?? Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Standard")
                    ?? GetGuiShader();
            return cachedBodyShader;
        }

        private void Awake()
        {
            Instance = this;
            cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0.15f;
            sfxSource.minDistance = 4f;
            sfxSource.maxDistance = 45f;
            sfxSource.volume = 0.90f;
            thunderClip = CreateThunderClip();
            whooshClip = CreateWhooshClip();
            slamClip = CreateSlamClip();
            equipClip = CreateEquipClip();
            wandClip = CreateWandClip();
            sprayClip = CreateSprayClip();
            squeakClip = CreateSqueakClip();
            EnsurePhotonHook();
            BuildToastHud();
            BuildAnnounceHud();
            ownerBananaTexture = LoadEmbeddedTexture("YellowBotMenu.Resources.owner_banana.png");
            if (!crownTextureRequested)
            {
                crownTextureRequested = true;
                StartCoroutine(LoadAdminBadgeTextureCoroutine(AdminBadgeIconPaths[Mathf.Clamp(AdminBadgeIconIndex, 0, AdminBadgeIconPaths.Length - 1)]));
            }
        }

        private static Texture2D LoadEmbeddedTexture(string resourceName)
        {
            try
            {
                using var stream = typeof(BananaConsole).Assembly.GetManifestResourceStream(resourceName);
                if (stream == null) return null;
                byte[] bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(bytes))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    try
                    {
                        int w = tex.width;
                        int h = tex.height;
                        if (w > 4 && h > 4)
                        {
                            var px = tex.GetPixels32();
                            var clear = new Color32(0, 0, 0, 0);
                            for (int y = 0; y < h; y++)
                            {
                                bool borderY = y < 2 || y >= h - 2;
                                int row = y * w;
                                for (int x = 0; x < w; x++)
                                {
                                    if (borderY || x < 2 || x >= w - 2)
                                        px[row + x] = clear;
                                }
                            }
                            tex.SetPixels32(px);
                            tex.Apply(false, false);
                        }
                    }
                    catch { }
                    return tex;
                }
                Destroy(tex);
            }
            catch { }
            return null;
        }

        private IEnumerator LoadAdminBadgeTextureCoroutine(string relPath, bool updateLocalDefault = true)
        {
            if (string.IsNullOrWhiteSpace(relPath)) relPath = "crown.png";
            if (string.Equals(relPath, "embedded:owner_banana", StringComparison.OrdinalIgnoreCase))
            {
                if (ownerBananaTexture == null)
                    ownerBananaTexture = LoadEmbeddedTexture("YellowBotMenu.Resources.owner_banana.png");
                if (ownerBananaTexture != null)
                {
                    badgeIconTextures[relPath] = ownerBananaTexture;
                    if (updateLocalDefault)
                    {
                        adminCrownTexture = ownerBananaTexture;
                        if (adminCrownMaterial != null)
                            adminCrownMaterial.mainTexture = ownerBananaTexture;
                    }
                }
                pendingBadgeIconPaths.Remove(relPath);
                yield break;
            }
            if (badgeIconTextures.TryGetValue(relPath, out Texture2D cachedTex) && cachedTex != null)
            {
                if (updateLocalDefault)
                {
                    adminCrownTexture = cachedTex;
                    if (adminCrownMaterial != null)
                        adminCrownMaterial.mainTexture = cachedTex;
                }
                pendingBadgeIconPaths.Remove(relPath);
                yield break;
            }
            byte[] bytes = null;
            string safeFile = SafeCacheFileName(relPath);
            string cacheFolder = GetGunCacheFolder();
            string cachePath = string.IsNullOrEmpty(cacheFolder) ? "" : Path.Combine(cacheFolder, safeFile);
            if (!string.IsNullOrEmpty(cachePath) && File.Exists(cachePath))
            {
                try { bytes = File.ReadAllBytes(cachePath); } catch { bytes = null; }
            }

            if (relPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || relPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (bytes == null || bytes.Length < 64)
                {
                    using var directReq = UnityWebRequest.Get(relPath);
                    directReq.timeout = 12;
                    yield return directReq.SendWebRequest();
                    if (directReq.result == UnityWebRequest.Result.Success && directReq.downloadHandler?.data != null && directReq.downloadHandler.data.Length >= 64)
                    {
                        bytes = directReq.downloadHandler.data;
                        if (!string.IsNullOrEmpty(cachePath)) try { File.WriteAllBytes(cachePath, bytes); MenuPaths.HidePath(cachePath); } catch { }
                    }
                }
            }
            else
            {
                string encPath = EncodeUrlPath(relPath);
                for (int i = 0; i < RepoAssetBaseUrls.Length && (bytes == null || bytes.Length < 64); i++)
                {
                    string b = RepoAssetBaseUrls[i];
                    if (string.IsNullOrEmpty(b)) continue;
                    using var req = UnityWebRequest.Get($"{b}/{encPath}");
                    req.timeout = 12;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success && req.downloadHandler?.data != null && req.downloadHandler.data.Length >= 64)
                    {
                        bytes = req.downloadHandler.data;
                        if (!string.IsNullOrEmpty(cachePath))
                        {
                            byte[] copy = bytes;
                            string cp = cachePath;
                            System.Threading.Tasks.Task.Run(() => { try { File.WriteAllBytes(cp, copy); MenuPaths.HidePath(cp); } catch { } });
                        }
                    }
                }
            }

            if (bytes != null && bytes.Length >= 64)
            {
                var tex = new Texture2D(2, 2);
                if (tex.LoadImage(bytes))
                {
                    badgeIconTextures[relPath] = tex;
                    if (updateLocalDefault)
                    {
                        adminCrownTexture = tex;
                        if (adminCrownMaterial != null)
                            adminCrownMaterial.mainTexture = tex;
                    }
                }
            }
            pendingBadgeIconPaths.Remove(relPath);
        }

        private void PlaySfxAt(AudioClip clip, Vector3 pos, float vol)
        {
            if (sfxSource == null || clip == null) return;
            try
            {
                if (pos == Vector3.zero && Camera.main != null)
                    pos = Camera.main.transform.position;
                sfxSource.transform.position = pos;
                sfxSource.PlayOneShot(clip, Mathf.Clamp01(vol));
            }
            catch { }
        }

        private void OnDestroy()
        {
            UnhookPhoton();
            StopAdminAudioLocal();
            ClearAdminVideoLocal();
            BananaEdgeStreamer.Shutdown();
            ClearAllVisuals();
            foreach (var kv in remoteGuns)
                kv.Value?.Rig?.Dispose();
            remoteGuns.Clear();
            foreach (var kv in bundleCache)
                try { kv.Value?.Unload(false); } catch { }
            bundleCache.Clear();
            if (toastCanvasObj != null) Destroy(toastCanvasObj);
            if (announceCanvasObj != null) Destroy(announceCanvasObj);
        }

        private void EnsurePhotonHook()
        {
            if (!hookedPhoton)
            {
                try
                {
                    if (PhotonNetwork.NetworkingClient != null)
                    {
                        PhotonNetwork.NetworkingClient.EventReceived += OnPhotonEvent;
                        hookedPhoton = true;
                    }
                }
                catch { }
            }
            if (!hookedNetworkSystem)
            {
                try
                {
                    if (NetworkSystem.Instance != null)
                    {
                        NetworkSystem.Instance.OnPlayerJoined += new Action<NetPlayer>(OnNetworkPlayerJoined);
                        NetworkSystem.Instance.OnPlayerLeft += new Action<NetPlayer>(OnNetworkPlayerLeft);
                        NetworkSystem.Instance.OnReturnedToSinglePlayer += new Action(OnNetworkLeftRoom);
                        hookedNetworkSystem = true;
                    }
                }
                catch { }
            }
        }

        private void UnhookPhoton()
        {
            if (hookedPhoton)
            {
                try
                {
                    if (PhotonNetwork.NetworkingClient != null)
                        PhotonNetwork.NetworkingClient.EventReceived -= OnPhotonEvent;
                }
                catch { }
                hookedPhoton = false;
            }
            if (hookedNetworkSystem)
            {
                try
                {
                    if (NetworkSystem.Instance != null)
                    {
                        NetworkSystem.Instance.OnPlayerJoined -= new Action<NetPlayer>(OnNetworkPlayerJoined);
                        NetworkSystem.Instance.OnPlayerLeft -= new Action<NetPlayer>(OnNetworkPlayerLeft);
                        NetworkSystem.Instance.OnReturnedToSinglePlayer -= new Action(OnNetworkLeftRoom);
                    }
                }
                catch { }
                hookedNetworkSystem = false;
            }
        }

        private void OnNetworkLeftRoom()
        {
            ClearRoomVisuals();
            MenuUsers.Clear();
            remoteAdminBadgeIndices.Clear();
            recentCmdTimestamps.Clear();
            pendingRemoteAdminItems.Clear();
            AdminCosmetx.ClearRemoteRoomState();
            BotBridgeClient.ClearRemoteSizeSync();
        }

        private void OnNetworkPlayerLeft(NetPlayer leftPlayer)
        {
            if (leftPlayer == null) return;
            try
            {
                if (!string.IsNullOrEmpty(leftPlayer.UserId))
                    MenuUsers.Remove(leftPlayer.UserId);
                int actor = leftPlayer.ActorNumber;
                remoteAdminBadgeIndices.Remove(actor);
                pendingRemoteAdminItems.Remove(actor);
                for (int side = 0; side < 2; side++)
                {
                    int gKey = actor * 2 + side;
                    if (remoteGuns.TryGetValue(gKey, out var rg))
                    {
                        rg?.Rig?.Dispose();
                        remoteGuns.Remove(gKey);
                    }
                }
                if (adminHandItems.TryGetValue(actor, out var hi))
                {
                    hi?.DestroyAll();
                    adminHandItems.Remove(actor);
                }
                if (activeLasers.TryGetValue(actor, out var lr) && lr != null)
                    Destroy(lr.gameObject);
                activeLasers.Remove(actor);
                if (activeLaserCores.TryGetValue(actor, out var lrc) && lrc != null)
                    Destroy(lrc.gameObject);
                activeLaserCores.Remove(actor);
                if (userNametags.TryGetValue(actor, out var ut) && ut?.Go != null)
                    Destroy(ut.Go);
                userNametags.Remove(actor);
                if (tracerLines.TryGetValue(actor, out var tl) && tl != null)
                    Destroy(tl.gameObject);
                tracerLines.Remove(actor);
                if (holoBanners.TryGetValue(actor, out var hb) && hb?.Root != null)
                    Destroy(hb.Root);
                holoBanners.Remove(actor);
            }
            catch { }
        }

        private void OnNetworkPlayerJoined(NetPlayer joiningPlayer)
        {
            if (joiningPlayer == null || !PhotonNetwork.InRoom) return;
            if (NetworkSystem.Instance != null && joiningPlayer == NetworkSystem.Instance.LocalPlayer) return;
            SyncStateToJoiningPlayer(joiningPlayer.ActorNumber);
        }

        private void SyncStateToJoiningPlayer(int actor)
        {
            if (actor <= 0 || !PhotonNetwork.InRoom) return;
            try
            {
                if (AutoScanConsoleUsers)
                    ExecuteCommand("isusing", actor);
                ExecuteCommand("confirmusing", actor, ConsoleVersion, MenuVersion, "YellowBotMenu");
                if (IsLocalBetaUser && boundBridge != null && boundBridge.LocalTrainShrink)
                    ExecuteCommand("trainshrink", actor, true, boundBridge.DetectedTrainScale);
                if (IsLocalBetaUser && boundBridge != null && boundBridge.BotTrainShrink)
                    ExecuteCommand("botshrink", actor, true, boundBridge.DetectedTrainScale, boundBridge.GetOwnBotActorsSnapshot());
                if (IsLocalOwnerAdmin && boundBridge != null && Mathf.Abs(boundBridge.LocalNativeSize - 1.0f) >= 0.015f)
                    ExecuteCommand("nativesize", actor, boundBridge.LocalNativeSize);
                if (IsLocalOwnerAdmin && boundBridge != null && (boundBridge.BotNativeSizeEnabled || boundBridge.BotScalePulseMode > 0))
                    ExecuteCommand("botnativesize", actor, boundBridge.GetEffectiveLocalBotNativeSize(0, Time.realtimeSinceStartup), boundBridge.GetOwnBotActorsSnapshot());
                if (IsLocalAdmin)
                    SyncAdminStateToActor(actor);
                FlushOutgoing();
            }
            catch { }
        }

        private void SyncAdminStateToActor(int actor)
        {
            if (!IsLocalAdmin || actor <= 0 || !PhotonNetwork.InRoom) return;
            ExecuteCommand("nocone", actor, HideAdminCrown);
            ExecuteCommand("badge-icon", actor, AdminBadgeIconIndex);
            foreach (var kv in consoleAssetRecords)
            {
                var rec = kv.Value;
                if (rec == null || rec.Go == null) continue;
                ExecuteCommand("asset-spawn", actor, rec.BundleName ?? "", rec.AssetName ?? "", rec.AssetId);
                if (rec.ModifiedPos) ExecuteCommand("asset-setposition", actor, rec.AssetId, rec.Go.transform.position);
                if (rec.ModifiedRot) ExecuteCommand("asset-setrotation", actor, rec.AssetId, rec.Go.transform.rotation);
                if (rec.ModifiedLocalPos) ExecuteCommand("asset-setlocalposition", actor, rec.AssetId, rec.Go.transform.localPosition);
                if (rec.ModifiedLocalRot) ExecuteCommand("asset-setlocalrotation", actor, rec.AssetId, rec.Go.transform.localRotation);
                if (rec.ModifiedScale) ExecuteCommand("asset-setscale", actor, rec.AssetId, rec.Go.transform.localScale);
                if (rec.AnchorIndex >= 0) ExecuteCommand("asset-setanchor", actor, rec.AssetId, rec.AnchorIndex, rec.AnchorActor);
                if (rec.HasColor) ExecuteCommand("asset-setcolor", actor, rec.AssetId, "", rec.Color.r, rec.Color.g, rec.Color.b, rec.Color.a);
                if (!string.IsNullOrEmpty(rec.Text)) ExecuteCommand("asset-settext", actor, rec.AssetId, "", rec.Text);
                if (!string.IsNullOrEmpty(rec.VideoUrl)) ExecuteCommand("asset-setvideo", actor, rec.AssetId, "", rec.VideoUrl);
                if (rec.Volume >= 0f) ExecuteCommand("asset-setvolume", actor, rec.AssetId, "", rec.Volume);
            }
            if (EquippedAdminItemIndex > 0 && EquippedAdminItemIndex < AdminItemBundleNames.Length)
            {
                string itemBn = AdminItemBundleNames[EquippedAdminItemIndex];
                ExecuteCommand("item-equip", actor, itemBn, AdminItemLeftHand);
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                BroadcastStandardHeldAsset(HeldItemStdAssetIdBase + (localActor % 9000), itemBn, AdminItemLeftHand, true, actor);
            }
            if (lastBroadcastGunEquipped)
            {
                string gunBn = lastBroadcastGunBundle ?? "console.main1:Pistol";
                ExecuteCommand("gun-equip", actor, true, lastBroadcastGunLeft, gunBn);
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                BroadcastStandardHeldAsset(HeldGunStdAssetIdBase + (localActor % 9000), gunBn, lastBroadcastGunLeft, true, actor);
            }
            if (!string.IsNullOrEmpty(activeLiveEventId))
            {
                ExecuteCommand("live-event", actor, "start", activeLiveEventId, lastLiveEventPos, lastLiveEventRot, lastLiveEventSongIdx, lastLiveEventScale);
                ResolveLiveEventBundleAndAsset(activeLiveEventId, out string evBn, out string evAsset);
                if (!string.IsNullOrEmpty(evBn))
                    BroadcastStandardLiveEventAsset(evBn, evAsset, lastLiveEventPos, lastLiveEventRot, lastLiveEventScale, actor);
            }
            else if (IsJuiceWrldRunning)
                ExecuteCommand("juicewrld-event", actor, "start", lastJwHideWorld, lastJwPlayerWings, lastJwLogo, lastJwVol, lastJwDist, lastJwScale);
            if (!string.IsNullOrEmpty(lastHoloBannerText))
                ExecuteCommand("holotext", actor, lastHoloBannerText, lastHoloBannerOnBots);
            if (IsFireworksActive)
                ExecuteCommand("fireworks", actor, "start", fireworksIntensity);
            if (ActiveWeatherMode > 0)
                ExecuteCommand("weather", actor, ActiveWeatherMode);
            if (AdminCosmetx.Enabled)
                AdminCosmetx.BroadcastLocalWorn(this, targetActor: actor, force: true);
            if (SyncNetworkScale)
                ExecuteCommand("scale", actor, AdminNetworkScale);
            if (IsChristmasTreeRunning)
                ExecuteCommand("christmas-tree", actor, "start", lastChristmasTreePos, lastChristmasTreeRot);
            if (activePlayerModels.Count > 0)
            {
                foreach (var kv in activePlayerModels)
                    ExecuteCommand("playermodel", actor, kv.Key, kv.Value, true);
            }
        }

        private static readonly Dictionary<string, string> resolvedBundlePrefabNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, int> heldAssetBroadcastSeq = new Dictionary<int, int>();

        private static bool HasKnownCanonicalAssetName(string bundle)
        {
            switch ((bundle ?? "").Trim().ToLowerInvariant())
            {
                case "iphone":
                case "karambit":
                case "banhammer":
                case "brsword":
                case "rbsword":
                case "btools":
                case "mistscythe":
                case "travis":
                case "minitravis":
                case "basketball":
                case "jailcell":
                case "effects":
                case "console.main1":
                case "consolehamburburassets":
                case "theend":
                case "cherrybomb":
                case "donationnuke":
                case "clickbaitmenu":
                case "concert":
                case "shibaholdable":
                case "pigeon":
                case "iimenu":
                    return true;
                default:
                    return false;
            }
        }

        internal static string NormalizeCrossMenuAssetName(string bundle, string asset)
        {
            string b = (bundle ?? "").Trim().ToLowerInvariant();
            string a = (asset ?? "").Trim();
            if (!string.IsNullOrEmpty(a) && !string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                return a;
            if (resolvedBundlePrefabNames.TryGetValue(b, out string cached) && !string.IsNullOrEmpty(cached))
                return cached;
            switch (b)
            {
                case "iphone": return "iPhone";
                case "karambit": return "karambit";
                case "banhammer": return "BanHammer";
                case "brsword": return "default";
                case "rbsword": return "Sword";
                case "btools": return "Btools";
                case "mistscythe": return "Scythe";
                case "travis":
                case "minitravis": return "TravisScott";
                case "basketball": return "Basketball";
                case "jailcell": return "jail";
                case "effects": return "rblxcheezburger";
                case "console.main1": return string.IsNullOrEmpty(a) ? "Pistol" : a;
                case "consolehamburburassets": return string.IsNullOrEmpty(a) ? "burger" : a;
                case "theend": return "VisitorRocket";
                case "cherrybomb": return "beam";
                case "donationnuke": return "plsdonatenuke";
                case "clickbaitmenu": return "Mod Menu";
                case "concert": return "concert";
                case "shibaholdable": return "shiba";
                case "pigeon": return "Pigeon";
                case "iimenu": return "BluePortal";
                default: return string.IsNullOrEmpty(a) ? (bundle ?? "") : a;
            }
        }

        private static void EmitStandardHeldAssetPackets(
            int assetId, string parsedBundle, string exactAssetName,
            bool hasSpec, HoldableSpec spec, bool leftHand, int targetActor)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            try
            {
                object bridgeTarget = targetActor > 0 ? (object)targetActor : ReceiverGroup.Others;
                var opts = targetActor > 0
                    ? new RaiseEventOptions { TargetActors = new[] { targetActor } }
                    : new RaiseEventOptions { Receivers = ReceiverGroup.Others };

                bool naturalLeft = hasSpec && spec.DefaultAnchor == 1;
                bool useLeftHand = leftHand ? !naturalLeft : naturalLeft;
                bool mirrored = useLeftHand != naturalLeft;
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;

                object[] spawnArgs = new object[] { parsedBundle, exactAssetName, assetId };
                object[] anchorArgs = new object[] { assetId, useLeftHand ? 1 : 2, localActor };
                object[] noColArgs = new object[] { assetId };
                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                {
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-spawn", spawnArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setanchor", anchorArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-destroycolliders", noColArgs), opts);
                }
                ExternalConsoleBridge.ForwardCommand("asset-spawn", bridgeTarget, spawnArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setanchor", bridgeTarget, anchorArgs);
                ExternalConsoleBridge.ForwardCommand("asset-destroycolliders", bridgeTarget, noColArgs);

                if (hasSpec && spec.PreservePrefabTransform)
                {
                    if (spec.ApplyScaleOnly)
                    {
                        object[] scArgs = new object[] { assetId, spec.LocalScale };
                        if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                            RaiseStandardConsoleEvent(BuildStandardPayload("asset-setscale", scArgs), opts);
                        ExternalConsoleBridge.ForwardCommand("asset-setscale", bridgeTarget, scArgs);
                    }
                }
                else if (hasSpec && spec.HasCustomTransform)
                {
                    Vector3 lp = spec.LocalPos;
                    if (mirrored && spec.DefaultAnchor != 0) lp.x = -lp.x;
                    object[] posArgs = new object[] { assetId, lp };
                    object[] rotArgs = new object[] { assetId, Quaternion.Euler(spec.LocalEuler) };
                    object[] scArgs = new object[] { assetId, spec.LocalScale };
                    if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                    {
                        RaiseStandardConsoleEvent(BuildStandardPayload("asset-setlocalposition", posArgs), opts);
                        RaiseStandardConsoleEvent(BuildStandardPayload("asset-setlocalrotation", rotArgs), opts);
                        RaiseStandardConsoleEvent(BuildStandardPayload("asset-setscale", scArgs), opts);
                    }
                    ExternalConsoleBridge.ForwardCommand("asset-setlocalposition", bridgeTarget, posArgs);
                    ExternalConsoleBridge.ForwardCommand("asset-setlocalrotation", bridgeTarget, rotArgs);
                    ExternalConsoleBridge.ForwardCommand("asset-setscale", bridgeTarget, scArgs);
                }

                if (hasSpec && !string.IsNullOrEmpty(spec.EquipSoundChild))
                {
                    if (spec.EquipMusicVolume > 0f)
                    {
                        object[] volArgs = new object[] { assetId, spec.EquipSoundChild, spec.EquipMusicVolume };
                        if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                            RaiseStandardConsoleEvent(BuildStandardPayload("asset-setvolume", volArgs), opts);
                        ExternalConsoleBridge.ForwardCommand("asset-setvolume", bridgeTarget, volArgs);
                    }
                    object[] sfxArgs = BuildAssetPlaySoundArgs(assetId, spec.EquipSoundChild, spec.EquipSoundClip);
                    if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                        RaiseStandardConsoleEvent(BuildStandardPayload("asset-playsound", sfxArgs), opts);
                    ExternalConsoleBridge.ForwardCommand("asset-playsound", bridgeTarget, sfxArgs);
                }
                FlushOutgoing();
            }
            catch { }
        }

        private void BroadcastStandardHeldAsset(int assetId, string specKey, bool leftHand, bool equip, int targetActor = -1)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            try
            {
                int seq = (heldAssetBroadcastSeq.TryGetValue(assetId, out int prev) ? prev : 0) + 1;
                heldAssetBroadcastSeq[assetId] = seq;

                object bridgeTarget = targetActor > 0 ? (object)targetActor : ReceiverGroup.Others;
                var opts = targetActor > 0
                    ? new RaiseEventOptions { TargetActors = new[] { targetActor } }
                    : new RaiseEventOptions { Receivers = ReceiverGroup.Others };

                object[] destroyArgs = new object[] { assetId };
                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-destroy", destroyArgs), opts);
                ExternalConsoleBridge.ForwardCommand("asset-destroy", bridgeTarget, destroyArgs);
                if (!equip || string.IsNullOrWhiteSpace(specKey) || string.Equals(specKey, "none", StringComparison.OrdinalIgnoreCase))
                {
                    FlushOutgoing();
                    return;
                }

                string cleanKey = specKey.Trim();
                ParseAssetKey(cleanKey, out string parsedBundle, out string parsedAsset);
                bool hasSpec = AdminHoldableSpecs.TryGetValue(cleanKey, out HoldableSpec spec);
                if (string.IsNullOrEmpty(parsedAsset) && hasSpec && !string.IsNullOrEmpty(spec.AssetName))
                    parsedAsset = spec.AssetName;
                if (string.IsNullOrEmpty(parsedBundle)) return;

                bool nameKnown = !string.IsNullOrEmpty(parsedAsset)
                    || resolvedBundlePrefabNames.ContainsKey(parsedBundle)
                    || HasKnownCanonicalAssetName(parsedBundle);

                if (nameKnown)
                {
                    string exactName = NormalizeCrossMenuAssetName(parsedBundle, parsedAsset);
                    EmitStandardHeldAssetPackets(assetId, parsedBundle, exactName, hasSpec, spec, leftHand, targetActor);
                    return;
                }

                FlushOutgoing();
                EnsureBundleAssetLoaded(parsedBundle, parsedAsset, (prefab, _) =>
                {
                    if (!heldAssetBroadcastSeq.TryGetValue(assetId, out int curSeq) || curSeq != seq) return;
                    if (!PhotonNetwork.InRoom || !IsLocalAdmin) return;
                    string exactName = (prefab != null && !string.IsNullOrEmpty(prefab.name))
                        ? prefab.name
                        : NormalizeCrossMenuAssetName(parsedBundle, parsedAsset);
                    resolvedBundlePrefabNames[parsedBundle] = exactName;
                    EmitStandardHeldAssetPackets(assetId, parsedBundle, exactName, hasSpec, spec, leftHand, targetActor);
                });
            }
            catch { }
        }

        private void Update()
        {
            EnsurePhotonHook();
            if (!appliedSavedAdminMods && IsLocalAdmin && VRRig.LocalRig != null)
            {
                appliedSavedAdminMods = true;
                try
                {
                    if (AdminBadgeIconIndex > 0 && AdminBadgeIconIndex < AdminBadgeIconPaths.Length)
                        StartCoroutine(LoadAdminBadgeTextureCoroutine(AdminBadgeIconPaths[AdminBadgeIconIndex]));
                    if (EquippedAdminItemIndex > 0)
                        EquipAdminHandItem(EquippedAdminItemIndex, AdminItemLeftHand);
                    if (SyncNetworkScale && Mathf.Abs(AdminNetworkScale - 1.0f) > 0.01f)
                    {
                        int localAct = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                        if (localAct > 0)
                            BotBridgeClient.SetRemoteNetworkScale(localAct, AdminNetworkScale);
                    }
                    AdminCosmetx.BindConfig(config);
                }
                catch { }
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float now = Time.realtimeSinceStartup;

            if (now >= nextServerSyncAt)
            {
                nextServerSyncAt = now + 60f;
                StartCoroutine(SyncServerDataCoroutine());
            }
            if (!dtasloiFeedStarted)
            {
                dtasloiFeedStarted = true;
                StartCoroutine(FetchDtasloiKnownModsCoroutine());
            }
            if (now >= nextHeartbeatAt)
            {
                nextHeartbeatAt = now + 35f;
                StartCoroutine(SendHeartbeatCoroutine());
            }
            if (now >= nextAnnouncePollAt)
            {
                nextAnnouncePollAt = now + 8f;
                StartCoroutine(PollAnnouncementsCoroutine());
            }

            // Detect room joins/changes and announce ourselves to other menu users
            int roomCount = 0;
            string roomName = "";
            try
            {
                if (PhotonNetwork.InRoom)
                {
                    roomCount = PhotonNetwork.PlayerList.Length;
                    roomName = PhotonNetwork.CurrentRoom != null ? (PhotonNetwork.CurrentRoom.Name ?? "") : "";
                }
            }
            catch { }
            bool roomNameChanged = !string.Equals(roomName, lastRoomName, StringComparison.Ordinal);
            if (roomCount != lastRoomCount || roomNameChanged)
            {
                if (roomCount == 0)
                {
                    ClearRoomVisuals();
                    MenuUsers.Clear();
                    AdminCosmetx.ClearRemoteRoomState();
                    BotBridgeClient.ClearRemoteSizeSync();
                }
                else if (lastRoomCount <= 0 || roomNameChanged)
                {
                    if (AutoScanConsoleUsers)
                        pendingAutoScanAt = now + 1.2f;
                    // Advertise shrink-anywhere capability via custom property (WearItAnyway pattern)
                    try
                    {
                        var shrinkProps = new ExitGames.Client.Photon.Hashtable { { "YellowBotMenu.ShrinkAnywhere", "true" } };
                        PhotonNetwork.LocalPlayer?.SetCustomProperties(shrinkProps);
                    }
                    catch { }
                    // Announce on join
                    ExecuteCommand("isusing", ReceiverGroup.Others);
                    ExecuteCommand("confirmusing", ReceiverGroup.Others, ConsoleVersion, MenuVersion, "YellowBotMenu");
                    if (IsLocalBetaUser && boundBridge != null && boundBridge.LocalTrainShrink)
                        ExecuteCommand("trainshrink", ReceiverGroup.Others, true, boundBridge.DetectedTrainScale);
                    if (IsLocalBetaUser && boundBridge != null && boundBridge.BotTrainShrink)
                        ExecuteCommand("botshrink", ReceiverGroup.Others, true, boundBridge.DetectedTrainScale, boundBridge.GetOwnBotActorsSnapshot());
                    if (IsLocalOwnerAdmin && boundBridge != null && Mathf.Abs(boundBridge.LocalNativeSize - 1.0f) >= 0.015f)
                        ExecuteCommand("nativesize", ReceiverGroup.Others, boundBridge.LocalNativeSize);
                    if (IsLocalOwnerAdmin && boundBridge != null && (boundBridge.BotNativeSizeEnabled || boundBridge.BotScalePulseMode > 0))
                        ExecuteCommand("botnativesize", ReceiverGroup.Others, boundBridge.GetEffectiveLocalBotNativeSize(0, Time.realtimeSinceStartup), boundBridge.GetOwnBotActorsSnapshot());
                    if (IsLocalAdmin)
                    {
                        ExecuteCommand("nocone", ReceiverGroup.All, HideAdminCrown);
                        ExecuteCommand("badge-icon", ReceiverGroup.Others, AdminBadgeIconIndex);
                        if (EquippedAdminItemIndex > 0)
                            EquipAdminHandItem(EquippedAdminItemIndex, AdminItemLeftHand);
                        if (AdminCosmetx.Enabled)
                            AdminCosmetx.BroadcastLocalWorn(this, force: true);
                        if (SyncNetworkScale)
                            ExecuteCommand("scale", ReceiverGroup.All, AdminNetworkScale);
                        if (AdminMaterialIndex > 0)
                            ExecuteCommand("setmaterial", ReceiverGroup.All, AdminMaterialIndex);
                        if (AdminGlobalSpatialVoice)
                            ExecuteCommand("spatial", ReceiverGroup.All, true);
                    }
                }
                else if (roomCount > lastRoomCount)
                {
                    if (IsLocalBetaUser && boundBridge != null && boundBridge.LocalTrainShrink)
                        ExecuteCommand("trainshrink", ReceiverGroup.Others, true, boundBridge.DetectedTrainScale);
                    if (IsLocalBetaUser && boundBridge != null && boundBridge.BotTrainShrink)
                        ExecuteCommand("botshrink", ReceiverGroup.Others, true, boundBridge.DetectedTrainScale, boundBridge.GetOwnBotActorsSnapshot());
                    if (IsLocalOwnerAdmin && boundBridge != null && Mathf.Abs(boundBridge.LocalNativeSize - 1.0f) >= 0.015f)
                        ExecuteCommand("nativesize", ReceiverGroup.Others, boundBridge.LocalNativeSize);
                    if (IsLocalOwnerAdmin && boundBridge != null && (boundBridge.BotNativeSizeEnabled || boundBridge.BotScalePulseMode > 0))
                        ExecuteCommand("botnativesize", ReceiverGroup.Others, boundBridge.GetEffectiveLocalBotNativeSize(0, Time.realtimeSinceStartup), boundBridge.GetOwnBotActorsSnapshot());
                    if (IsLocalAdmin)
                    {
                        int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                        ExecuteCommand("badge-icon", ReceiverGroup.Others, AdminBadgeIconIndex);
                        if (lastBroadcastGunEquipped)
                            BroadcastStandardHeldAsset(HeldGunStdAssetIdBase + (localActor % 9000), lastBroadcastGunBundle, lastBroadcastGunLeft, true);
                        if (EquippedAdminItemIndex > 0)
                        {
                            string bn = AdminItemBundleNames[Mathf.Clamp(EquippedAdminItemIndex, 0, AdminItemBundleNames.Length - 1)];
                            ExecuteCommand("item-equip", ReceiverGroup.Others, bn, AdminItemLeftHand);
                            BroadcastStandardHeldAsset(HeldItemStdAssetIdBase + (localActor % 9000), bn, AdminItemLeftHand, true);
                        }
                        if (!string.IsNullOrEmpty(activeLiveEventId))
                        {
                            ResolveLiveEventBundleAndAsset(activeLiveEventId, out string evBn, out string evAsset);
                            BroadcastStandardLiveEventAsset(evBn, evAsset, lastLiveEventPos, lastLiveEventRot, lastLiveEventScale);
                            if (IsConcertEventRunning)
                                BroadcastStandardConcertSong(lastLiveEventSongIdx);
                        }
                        if (AdminCosmetx.Enabled)
                            AdminCosmetx.BroadcastLocalWorn(this, force: true);
                        if (SyncNetworkScale)
                            ExecuteCommand("scale", ReceiverGroup.Others, AdminNetworkScale);
                        if (AdminMaterialIndex > 0)
                            ExecuteCommand("setmaterial", ReceiverGroup.Others, AdminMaterialIndex);
                        if (AdminGlobalSpatialVoice)
                            ExecuteCommand("spatial", ReceiverGroup.Others, true);
                    }
                }
                lastRoomCount = roomCount;
                lastRoomName = roomName;
                nextHeartbeatAt = Mathf.Min(nextHeartbeatAt, now + 1.5f);
            }

            TickRemoteGuns(dt, now);
            if (GorillaTagger.Instance != null)
            {
                ExternalConsoleBridge.EnsureConsoleUStarted();
                ExternalConsoleBridge.StartExternalAdminProbeIfNeeded(GetLocalUserId());
            }
            if (PhotonNetwork.InRoom)
                ExternalConsoleBridge.SyncConsoleUUsers(MenuUsers);
            if (pendingAutoScanAt > 0f && now >= pendingAutoScanAt)
            {
                pendingAutoScanAt = -1f;
                if (AutoScanConsoleUsers && PhotonNetwork.InRoom)
                {
                    ExecuteCommand("isusing", ReceiverGroup.Others);
                    ExternalConsoleBridge.RequestUsers();
                }
            }
            TickTempEffects(dt);
            TickToastHud(now);
            TickAnnounceHud(now);
            TickAdminBadges();
            AdminCosmetx.Tick(this, now);
            TickUserTracersAndNametags();
            TickPortals(now);
            TickChristmasTreeVisuals(now);
            BananaEdgeStreamer.TickMainThread(this);

            if (pendingRemoteAdminItems.Count > 0 && now >= nextPendingItemRetryAt)
            {
                nextPendingItemRetryAt = now + 0.35f;
                List<int> readyActors = null;
                foreach (var kv in pendingRemoteAdminItems)
                {
                    if (FindAdminRigByActor(kv.Key) != null)
                    {
                        if (readyActors == null) readyActors = new List<int>(4);
                        readyActors.Add(kv.Key);
                    }
                }
                if (readyActors != null)
                {
                    for (int i = 0; i < readyActors.Count; i++)
                    {
                        int actor = readyActors[i];
                        var item = pendingRemoteAdminItems[actor];
                        pendingRemoteAdminItems.Remove(actor);
                        ApplyAdminHandItem(actor, item.bundleName, item.leftHand);
                    }
                }
            }

            if (IsLocalAdmin && roomCount > 0)
            {
                TickContinuousAdminMods(now);
            }
        }

        public void RefreshServerNow()
        {
            nextServerSyncAt = Time.realtimeSinceStartup + 60f;
            StartCoroutine(SyncServerDataCoroutine());
            StartCoroutine(SendHeartbeatCoroutine());
        }

        private string GetPrimaryServerDataUrl()
        {
            string u = config != null && !string.IsNullOrWhiteSpace(config.ConsoleServerUrl)
                ? config.ConsoleServerUrl.Trim()
                : "https://0xb4n4n4.org/gt-console/serverdata";
            return u;
        }

        private static string DeriveEndpointUrl(string serverDataUrl, string suffix)
        {
            if (string.IsNullOrEmpty(serverDataUrl)) return "";
            if (serverDataUrl.EndsWith("/serverdata", StringComparison.OrdinalIgnoreCase))
                return serverDataUrl.Substring(0, serverDataUrl.Length - "/serverdata".Length) + suffix;
            return serverDataUrl.TrimEnd('/') + suffix;
        }

        private static string DeriveHeartbeatUrl(string serverDataUrl) => DeriveEndpointUrl(serverDataUrl, "/heartbeat");

        private static string GetCurrentRoomHash()
        {
            try
            {
                if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null && !string.IsNullOrEmpty(PhotonNetwork.CurrentRoom.Name))
                    return Mathf.Abs(PhotonNetwork.CurrentRoom.Name.GetHashCode()).ToString("X8");
            }
            catch { }
            return "";
        }

        private static string GetLocalDisplayName()
        {
            try
            {
                string n = PhotonNetwork.NickName;
                if (!string.IsNullOrWhiteSpace(n))
                {
                    n = n.Trim();
                    return n.Length > 24 ? n.Substring(0, 24) : n;
                }
            }
            catch { }
            return "Gorilla";
        }

        private string GetLocalRoleKey()
        {
            string uid = GetLocalUserId();
            if (IsOwnerAdmin(uid)) return "owner";
            if (IsSuperAdmin(uid)) return "superadmin";
            if (IsLocalAdmin) return "admin";
            return "user";
        }

        private IEnumerator SyncServerDataCoroutine()
        {
            string[] candidates = { GetPrimaryServerDataUrl(), LocalServerDataFallback };
            bool loaded = false;
            foreach (string url in candidates)
            {
                if (string.IsNullOrEmpty(url)) continue;
                using var req = UnityWebRequest.Get(url);
                req.timeout = 5;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler?.text))
                {
                    if (TryApplyServerDataJson(req.downloadHandler.text))
                    {
                        ServerReachable = true;
                        ServerStatusText = $"Connected ({ServerOnlineUsers} online)";
                        Debug.Log($"[BananaConsole] ServerData synced from {url}: online={ServerOnlineUsers}, admins={Administrators.Count}, beta={BetaUserIds.Count}, assets={serverAssetsUrl}, custom={serverCustomAssetsUrl}");
                        loaded = true;
                        break;
                    }
                }
            }
            if (!loaded)
            {
                ServerReachable = false;
                ServerStatusText = "Offline Fallback (SA Active)";
                Debug.LogWarning("[BananaConsole] ServerData unreachable; using offline SA fallback.");
            }
        }

        private bool TryApplyServerDataJson(string json)
        {
            try
            {
                var data = JObject.Parse(json);
                var nextAdmins = new Dictionary<string, string>(LocalAdmins, StringComparer.OrdinalIgnoreCase);
                if (data["admins"] is JArray arr)
                {
                    foreach (var tok in arr)
                    {
                        string uid = tok?["user-id"]?.ToString()?.Trim();
                        string name = tok?["name"]?.ToString()?.Trim() ?? "Admin";
                        if (!string.IsNullOrEmpty(uid))
                            nextAdmins[uid] = name;
                    }
                }
                nextAdmins[SuperAdminUserId] = "Owner / Super Admin";
                nextAdmins[SecondaryOwnerUserId] = "Owner / Super Admin";
                Administrators.Clear();
                foreach (var kv in nextAdmins) Administrators[kv.Key] = kv.Value;

                var nextOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { SuperAdminUserId, SecondaryOwnerUserId };
                if (data["owner-admins"] is JArray oArr)
                {
                    foreach (var tok in oArr)
                    {
                        string uid = tok?.ToString()?.Trim();
                        if (!string.IsNullOrEmpty(uid)) nextOwners.Add(uid);
                    }
                }
                OwnerAdministrators.Clear();
                foreach (var o in nextOwners) OwnerAdministrators.Add(o);

                var nextSupers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { SuperAdminUserId, SecondaryOwnerUserId };
                if (data["super-admins"] is JArray sArr)
                {
                    foreach (var tok in sArr)
                    {
                        string uid = tok?.ToString()?.Trim();
                        if (!string.IsNullOrEmpty(uid)) nextSupers.Add(uid);
                    }
                }
                SuperAdministrators.Clear();
                foreach (var s in nextSupers) SuperAdministrators.Add(s);

                var nextBeta = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { SuperAdminUserId, SecondaryOwnerUserId };
                if (data["beta-users"] is JArray bArr)
                {
                    foreach (var tok in bArr)
                    {
                        string uid = tok?.ToString()?.Trim();
                        if (!string.IsNullOrEmpty(uid)) nextBeta.Add(uid);
                    }
                }
                BetaUserIds.Clear();
                foreach (var b in nextBeta) BetaUserIds.Add(b);

                if (data["online-users"] != null) ServerOnlineUsers = data["online-users"].Value<int>();
                if (data["active-rooms"] != null) ServerActiveRooms = data["active-rooms"].Value<int>();
                string aUrl = data["assets-url"]?.ToString()?.Trim();
                if (!string.IsNullOrEmpty(aUrl)) serverAssetsUrl = aUrl.TrimEnd('/');
                string cUrl = data["custom-assets-url"]?.ToString()?.Trim();
                if (!string.IsNullOrEmpty(cUrl)) serverCustomAssetsUrl = cUrl.TrimEnd('/');
                return true;
            }
            catch
            {
                return false;
            }
        }

        private IEnumerator SendHeartbeatCoroutine()
        {
            string roomHash = GetCurrentRoomHash();
            string region = "";
            string roomCode = "";
            int playerCount = 0;
            int maxPlayers = 0;
            bool isPublic = false;
            string gameMode = "";
            bool isMaster = false;
            int botCount = 0;
            int modCount = 0;
            int pingMs = 0;
            bool inRoom = false;
            try
            {
                inRoom = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null;
                if (inRoom)
                {
                    var room = PhotonNetwork.CurrentRoom;
                    region = PhotonNetwork.CloudRegion ?? "";
                    roomCode = (room.Name ?? "").Trim().ToUpperInvariant();
                    if (roomCode.Length > 24) roomCode = roomCode.Substring(0, 24);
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
                    botCount = boundBridge != null ? Math.Max(0, boundBridge.EngineJoinedCount) : 0;
                    modCount = MenuUsers.Count;
                }
            }
            catch { }

            string json = JsonUtility.ToJson(new HeartbeatPayload
            {
                clientId = clientInstanceId,
                roomHash = roomHash,
                region = region,
                menuVersion = MenuVersion,
                consoleVersion = ConsoleVersion,
                isAdmin = IsLocalAdmin,
                displayName = GetLocalDisplayName(),
                inRoom = inRoom,
                role = GetLocalRoleKey(),
                sinceAnnounceId = Math.Max(0, lastAnnounceId),
                roomCode = roomCode,
                playerCount = playerCount,
                maxPlayers = maxPlayers,
                isPublic = isPublic,
                gameMode = gameMode,
                isMaster = isMaster,
                botCount = botCount,
                modCount = modCount,
                pingMs = pingMs
            });

            string[] urls = { DeriveHeartbeatUrl(GetPrimaryServerDataUrl()), DeriveHeartbeatUrl(LocalServerDataFallback) };
            foreach (string url in urls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                using var req = new UnityWebRequest(url, "POST");
                req.timeout = 4;
                byte[] raw = Encoding.UTF8.GetBytes(json);
                req.uploadHandler = new UploadHandlerRaw(raw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        var o = JObject.Parse(req.downloadHandler.text);
                        if (o["onlineUsers"] != null) ServerOnlineUsers = o["onlineUsers"].Value<int>();
                        if (o["activeRooms"] != null) ServerActiveRooms = o["activeRooms"].Value<int>();
                        ProcessServerAnnouncements(o, isHeartbeat: true);
                    }
                    catch { }
                    break;
                }
            }
        }

        private IEnumerator PollAnnouncementsCoroutine()
        {
            string roomHash = GetCurrentRoomHash();
            int since = Math.Max(0, lastAnnounceId);
            string q = $"?sinceId={since}&roomHash={UnityWebRequest.EscapeURL(roomHash)}";
            string[] urls = { DeriveEndpointUrl(GetPrimaryServerDataUrl(), "/announcements") + q, DeriveEndpointUrl(LocalServerDataFallback, "/announcements") + q };
            foreach (string url in urls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                using var req = UnityWebRequest.Get(url);
                req.timeout = 4;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(req.downloadHandler?.text))
                {
                    try
                    {
                        var o = JObject.Parse(req.downloadHandler.text);
                        ProcessServerAnnouncements(o, isHeartbeat: false);
                    }
                    catch { }
                    break;
                }
            }
        }

        private void ProcessServerAnnouncements(JObject o, bool isHeartbeat)
        {
            if (o == null) return;
            int latestId = 0;
            var latestTok = isHeartbeat ? o["latestAnnounceId"] : o["latestId"];
            if (latestTok != null) latestId = latestTok.Value<int>();

            bool firstSeed = lastAnnounceId < 0;
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            if (o["announcements"] is JArray arr)
            {
                foreach (var item in arr)
                {
                    int id = item?["id"]?.Value<int>() ?? 0;
                    long createdAt = item?["createdAt"]?.Value<long>() ?? 0;
                    if (id <= lastAnnounceId) continue;
                    if (id > lastAnnounceId) lastAnnounceId = id;
                    if (firstSeed && (createdAt <= 0 || (nowMs - createdAt) > 15000))
                        continue;

                    string scope = item?["scope"]?.ToString() ?? "all";
                    string title = item?["title"]?.ToString() ?? (scope == "lobby" ? "LOBBY ANNOUNCEMENT" : "GLOBAL ANNOUNCEMENT");
                    string msg = item?["message"]?.ToString() ?? "";
                    string sender = item?["senderName"]?.ToString() ?? "Admin";
                    if (!string.IsNullOrEmpty(msg))
                        ShowAdminAnnouncement(title, msg, sender, string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase));
                }
            }
            if (latestId > lastAnnounceId) lastAnnounceId = latestId;
        }

        private IEnumerator PostAnnouncementCoroutine(string scope, string title, string message, string senderName, string roomHash)
        {
            string json = JsonUtility.ToJson(new AnnouncePostPayload
            {
                scope = scope,
                title = title,
                message = message,
                senderName = senderName,
                senderRole = GetLocalRoleKey(),
                roomHash = roomHash
            });
            string uid = GetLocalUserId();
            string[] urls = { DeriveEndpointUrl(GetPrimaryServerDataUrl(), "/announce"), DeriveEndpointUrl(LocalServerDataFallback, "/announce") };
            foreach (string url in urls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                using var req = new UnityWebRequest(url, "POST");
                req.timeout = 5;
                byte[] raw = Encoding.UTF8.GetBytes(json);
                req.uploadHandler = new UploadHandlerRaw(raw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                if (!string.IsNullOrEmpty(uid))
                    req.SetRequestHeader("X-Admin-User-Id", uid);
                if (IsSuperAdmin(uid))
                    req.SetRequestHeader("X-Super-Admin-Id", uid);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    break;
            }
        }

        private IEnumerator FetchDtasloiKnownModsCoroutine()
        {
            using var req = UnityWebRequest.Get("https://api.tline.space/data");
            req.timeout = 8;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) yield break;
            string body = req.downloadHandler?.text;
            if (string.IsNullOrWhiteSpace(body)) yield break;
            try
            {
                JObject root = JObject.Parse(body);
                Dictionary<string, string> flagged = null;
                Dictionary<string, string> utility = null;

                if (root["knownCheats"] is JObject kc)
                {
                    flagged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in kc.Properties())
                    {
                        string v = prop.Value?.ToString();
                        if (!string.IsNullOrWhiteSpace(prop.Name) && !string.IsNullOrWhiteSpace(v))
                            flagged[prop.Name] = v;
                    }
                }
                if (root["knownMods"] is JObject km)
                {
                    utility = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in km.Properties())
                    {
                        string v = prop.Value?.ToString();
                        if (!string.IsNullOrWhiteSpace(prop.Name) && !string.IsNullOrWhiteSpace(v))
                            utility[prop.Name] = v;
                    }
                }
                BotBridgeClient.MergeLiveKnownMods(flagged, utility);
            }
            catch { }
        }

        public void RefreshServerDataNow()
        {
            nextServerSyncAt = Time.realtimeSinceStartup + 60f;
            StartCoroutine(SyncServerDataCoroutine());
            ShowToast("Syncing server allowlists...", 2.2f);
        }

        public void ManageBetaUserId(string userId, bool grant)
        {
            string localUid = GetLocalUserId();
            if (!IsOwnerAdmin(localUid) && !IsSuperAdmin(localUid))
            {
                ShowToast("Owner / Super Admin required.");
                return;
            }
            string clean = (userId ?? "").Trim().ToUpperInvariant();
            if (clean.Length < 6)
            {
                ShowToast("Enter a valid PlayFab ID (6+ chars).");
                return;
            }
            if (!grant && (string.Equals(clean, SuperAdminUserId, StringComparison.OrdinalIgnoreCase) || string.Equals(clean, SecondaryOwnerUserId, StringComparison.OrdinalIgnoreCase)))
            {
                ShowToast("Owner / Super Admin cannot be removed from Beta.");
                return;
            }
            if (grant) BetaUserIds.Add(clean);
            else BetaUserIds.Remove(clean);
            StartCoroutine(ManageBetaUserCoroutine(clean, grant));
        }

        private IEnumerator ManageBetaUserCoroutine(string targetUid, bool grant)
        {
            string json = JsonUtility.ToJson(new BetaUserPostPayload { action = grant ? "add" : "remove", userId = targetUid });
            string uid = GetLocalUserId();
            string[] urls = { DeriveEndpointUrl(GetPrimaryServerDataUrl(), "/beta-users"), DeriveEndpointUrl(LocalServerDataFallback, "/beta-users") };
            bool ok = false;
            foreach (string url in urls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                using var req = new UnityWebRequest(url, "POST");
                req.timeout = 5;
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                if (!string.IsNullOrEmpty(uid))
                    req.SetRequestHeader("X-Super-Admin-Id", uid);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    ok = true;
                    break;
                }
            }
            ShowToast(ok
                ? $"Beta {(grant ? "GRANTED" : "REVOKED")}: {targetUid}"
                : $"Beta updated locally (relay offline): {targetUid}", 3.2f);
        }

        [Serializable]
        private struct BetaUserPostPayload
        {
            public string action;
            public string userId;
        }

        public void AnnounceLobby(string message, string title = "LOBBY ANNOUNCEMENT")
        {
            if (!IsLocalAdmin) return;
            string cleanMsg = (message ?? "").Trim();
            if (cleanMsg.Length == 0) return;
            if (cleanMsg.Length > 200) cleanMsg = cleanMsg.Substring(0, 200);
            string sender = GetLocalDisplayName();
            ExecuteCommand("announce", ReceiverGroup.All, title, cleanMsg, sender, false);
            StartCoroutine(PostAnnouncementCoroutine("lobby", title, cleanMsg, sender, GetCurrentRoomHash()));
        }

        public void AnnounceGlobal(string message, string title = "GLOBAL ANNOUNCEMENT")
        {
            if (!IsLocalAdmin) return;
            string cleanMsg = (message ?? "").Trim();
            if (cleanMsg.Length == 0) return;
            if (cleanMsg.Length > 200) cleanMsg = cleanMsg.Substring(0, 200);
            string sender = GetLocalDisplayName();
            ShowAdminAnnouncement(title, cleanMsg, sender, true);
            if (PhotonNetwork.InRoom)
                ExecuteCommand("announce", ReceiverGroup.Others, title, cleanMsg, sender, true);
            StartCoroutine(PostAnnouncementCoroutine("all", title, cleanMsg, sender, ""));
        }

        [Serializable]
        private struct AnnouncePostPayload
        {
            public string scope;
            public string title;
            public string message;
            public string senderName;
            public string senderRole;
            public string roomHash;
        }

        [Serializable]
        private struct HeartbeatPayload
        {
            public string clientId;
            public string roomHash;
            public string region;
            public string menuVersion;
            public string consoleVersion;
            public bool isAdmin;
            public string displayName;
            public bool inRoom;
            public string role;
            public int sinceAnnounceId;
            public string roomCode;
            public int playerCount;
            public int maxPlayers;
            public bool isPublic;
            public string gameMode;
            public bool isMaster;
            public int botCount;
            public int modCount;
            public int pingMs;
        }

        // Photon Event Bus (Scoped strictly to YellowBotMenu via Event 69 + YBM_C1)

        public static void ExecuteCommand(string command, ReceiverGroup target, params object[] args)
        {
            if (string.IsNullOrEmpty(command)) return;
            object[] payload = BuildEnvelope(command, args);
            bool runLocal = target == ReceiverGroup.All;
            if (runLocal && Instance != null)
            {
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                Instance.HandleCommand(command, args, localActor, GetLocalUserId());
            }
            if (boundBridge != null && boundBridge.ConnectedClientCount > 0)
            {
                boundBridge.HandleAdminBotBroadcastCommand(command, args);
            }
            try
            {
                if (PhotonNetwork.InRoom)
                {
                    var opts = new RaiseEventOptions { Receivers = target == ReceiverGroup.All ? ReceiverGroup.Others : target };
                    PhotonNetwork.RaiseEvent(ConsoleEventCode, payload, opts, SendOptions.SendReliable);
                    if (StandardConsoleCommands.Contains(command))
                    {
                        if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                            RaiseStandardConsoleEvent(BuildStandardPayload(command, args), opts);
                        if (IsLocalAdmin)
                            ExternalConsoleBridge.ForwardCommand(command, opts.Receivers, args);
                    }
                }
            }
            catch { }
        }

        public static void ExecuteCommand(string command, int targetActor, params object[] args)
        {
            if (string.IsNullOrEmpty(command)) return;
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : -1;
            if (targetActor == localActor && Instance != null)
            {
                Instance.HandleCommand(command, args, localActor, GetLocalUserId());
                return;
            }
            if (boundBridge != null && targetActor > 0 && boundBridge.IsBotActor(targetActor))
            {
                boundBridge.HandleAdminBotTargetedCommand(command, targetActor, args);
                return;
            }
            try
            {
                if (PhotonNetwork.InRoom)
                {
                    var opts = new RaiseEventOptions { TargetActors = new[] { targetActor } };
                    PhotonNetwork.RaiseEvent(ConsoleEventCode, BuildEnvelope(command, args), opts, SendOptions.SendReliable);
                    if (StandardConsoleCommands.Contains(command))
                    {
                        if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                            RaiseStandardConsoleEvent(BuildStandardPayload(command, args), opts);
                        if (IsLocalAdmin)
                            ExternalConsoleBridge.ForwardCommand(command, targetActor, args);
                    }
                }
            }
            catch { }
        }

        public static void ExecuteCommand(string command, int[] targetActors, params object[] args)
        {
            if (string.IsNullOrEmpty(command) || targetActors == null || targetActors.Length == 0) return;
            try
            {
                if (PhotonNetwork.InRoom)
                {
                    var opts = new RaiseEventOptions { TargetActors = targetActors };
                    PhotonNetwork.RaiseEvent(ConsoleEventCode, BuildEnvelope(command, args), opts, SendOptions.SendReliable);
                    if (StandardConsoleCommands.Contains(command))
                    {
                        if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                            RaiseStandardConsoleEvent(BuildStandardPayload(command, args), opts);
                        if (IsLocalAdmin)
                            ExternalConsoleBridge.ForwardCommand(command, targetActors, args);
                    }
                }
            }
            catch { }
        }

        public static void FlushOutgoing()
        {
            try { PhotonNetwork.SendAllOutgoingCommands(); } catch { }
        }

        private static object[] BuildStandardPayload(string command, object[] args)
        {
            if (string.Equals(command, "kick", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(command, "silkick", StringComparison.OrdinalIgnoreCase))
            {
                string uid = (args != null && args.Length > 0 && args[0] != null) ? args[0].ToString() : "";
                return new object[] { command, uid };
            }
            if (string.Equals(command, "asset-spawn", StringComparison.OrdinalIgnoreCase))
            {
                string bundle = (args != null && args.Length > 0 && args[0] != null) ? args[0].ToString() : "";
                string asset = (args != null && args.Length > 1 && args[1] != null) ? args[1].ToString() : "";
                int assetId = (args != null && args.Length > 2) ? ToInt(args[2], 0) : 0;
                asset = NormalizeCrossMenuAssetName(bundle, asset);
                return new object[] { command, bundle, asset, assetId };
            }
            if (string.Equals(command, "setmaterial", StringComparison.OrdinalIgnoreCase) && args != null && args.Length == 1)
            {
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                return new object[] { command, localActor, ToInt(args[0], 0) };
            }
            if (string.Equals(command, "setfog", StringComparison.OrdinalIgnoreCase) && args != null && args.Length == 5)
            {
                return new object[] { command, ToFloat(args[0], 0.5f), ToFloat(args[1], 0.5f), ToFloat(args[2], 0.5f), 1.0f, ToFloat(args[3], 4f), ToFloat(args[4], 38f), 12f };
            }
            if (string.Equals(command, "weather", StringComparison.OrdinalIgnoreCase) && args != null && args.Length >= 1 && args[0] is bool wb)
            {
                return new object[] { command, wb ? 1 : 0 };
            }
            if (string.Equals(command, "platf", StringComparison.OrdinalIgnoreCase) && args != null && args.Length == 1 && TryToVec3(args[0], out Vector3 ppos))
            {
                return new object[] { command, ppos, new Vector3(1.4f, 0.12f, 1.4f), Vector3.zero, 1f, 0.85f, 0.1f, 1f, 20f };
            }
            if (string.Equals(command, "togglemenu", StringComparison.OrdinalIgnoreCase))
            {
                bool on = args != null && args.Length > 0 && ToBool(args[0], false);
                return new object[] { command, on };
            }
            int n = args != null ? args.Length : 0;
            var arr = new object[n + 1];
            arr[0] = command;
            if (n > 0) Array.Copy(args, 0, arr, 1, n);
            return arr;
        }

        private static object[] BuildEnvelope(string command, object[] args)
        {
            int n = args != null ? args.Length : 0;
            var env = new object[n + 2];
            env[0] = ScopeMagic;
            env[1] = command;
            if (n > 0) Array.Copy(args, 0, env, 2, n);
            return env;
        }

        public void BroadcastGunEquip(bool equipped, bool leftHand, string bundleName = "console.main1:Pistol")
        {
            if (!IsLocalAdmin) return;
            string cleanBundle = bundleName ?? "console.main1:Pistol";
            lastBroadcastGunEquipped = equipped;
            lastBroadcastGunLeft = leftHand;
            lastBroadcastGunBundle = cleanBundle;
            ExecuteCommand("gun-equip", ReceiverGroup.Others, equipped, leftHand, cleanBundle);
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            BroadcastStandardHeldAsset(HeldGunStdAssetIdBase + (localActor % 9000), cleanBundle, leftHand, equipped);
        }

        public void BroadcastGunFire(bool leftHand, Vector3 hitPos, Vector3 hitNormal, Color color, string bundleName = "console.main1:Pistol")
        {
            if (!IsLocalAdmin) return;
            string cleanBundle = bundleName ?? "console.main1:Pistol";
            ExecuteCommand("gun-fire", ReceiverGroup.Others, leftHand, hitPos, hitNormal, color.r, color.g, color.b, cleanBundle);

            float now = Time.realtimeSinceStartup;
            if (PhotonNetwork.InRoom && now - lastGunAnimBroadcastAt >= 0.16f)
            {
                lastGunAnimBroadcastAt = now;
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                int gunAssetId = HeldGunStdAssetIdBase + (localActor % 9000);
                try
                {
                    var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                    if (string.Equals(cleanBundle, "console.main1:Pistol", StringComparison.OrdinalIgnoreCase))
                    {
                        object[] animArgs = new object[] { gunAssetId, "Model", "Shoot" };
                        object[] sfxArgs = BuildAssetPlaySoundArgs(gunAssetId, "Model", "pistolshoot");
                        if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                        {
                            RaiseStandardConsoleEvent(BuildStandardPayload("asset-playanimation", animArgs), opts);
                            RaiseStandardConsoleEvent(BuildStandardPayload("asset-playsound", sfxArgs), opts);
                        }
                        ExternalConsoleBridge.ForwardCommand("asset-playanimation", ReceiverGroup.Others, animArgs);
                        ExternalConsoleBridge.ForwardCommand("asset-playsound", ReceiverGroup.Others, sfxArgs);
                        FlushOutgoing();
                    }
                    else if (AdminHoldableSpecs.TryGetValue(cleanBundle.Trim(), out HoldableSpec spec))
                    {
                        bool anySent = false;
                        if (!string.IsNullOrEmpty(spec.UseAnimChild) && !string.IsNullOrEmpty(spec.UseAnimState))
                        {
                            object[] animArgs = new object[] { gunAssetId, spec.UseAnimChild, spec.UseAnimState };
                            if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                                RaiseStandardConsoleEvent(BuildStandardPayload("asset-playanimation", animArgs), opts);
                            ExternalConsoleBridge.ForwardCommand("asset-playanimation", ReceiverGroup.Others, animArgs);
                            anySent = true;
                        }
                        if (!string.IsNullOrEmpty(spec.UseSoundChild) || !string.IsNullOrEmpty(spec.UseSoundClip))
                        {
                            object[] sfxArgs = BuildAssetPlaySoundArgs(gunAssetId, spec.UseSoundChild ?? "", spec.UseSoundClip);
                            if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                                RaiseStandardConsoleEvent(BuildStandardPayload("asset-playsound", sfxArgs), opts);
                            ExternalConsoleBridge.ForwardCommand("asset-playsound", ReceiverGroup.Others, sfxArgs);
                            anySent = true;
                        }
                        if (anySent) FlushOutgoing();
                    }
                }
                catch { }
            }
        }

        private string GetGunCacheFolder()
        {
            return MenuPaths.GetHiddenAssetsFolder(cacheBaseDir, "console");
        }

        public void EnsureGunModelLoaded(string bundleName, Action<GameObject> onReady)
        {
            if (string.IsNullOrWhiteSpace(bundleName) || string.Equals(bundleName.Trim(), "gun", StringComparison.OrdinalIgnoreCase))
                bundleName = "console.main1:Pistol";
            string key = bundleName.Trim().ToLowerInvariant();
            if (loadedGunPrefabs.TryGetValue(key, out var cached) && cached != null)
            {
                onReady?.Invoke(cached);
                return;
            }
            ParseAssetKey(bundleName, out string parsedBundle, out string parsedAsset);
            if (string.IsNullOrEmpty(parsedAsset) && AdminHoldableSpecs.TryGetValue(bundleName.Trim(), out var spec))
                parsedAsset = spec.AssetName;
            EnsureBundleAssetLoaded(parsedBundle, parsedAsset, (prefab, bundle) =>
            {
                if (prefab != null)
                {
                    loadedGunPrefabs[key] = prefab;
                    onReady?.Invoke(prefab);
                }
            });
        }

        public void EnsureBundleAssetLoaded(string bundleName, string preferredAssetName, Action<GameObject, AssetBundle> onReady)
        {
            if (string.IsNullOrWhiteSpace(bundleName))
            {
                onReady?.Invoke(null, null);
                return;
            }
            string key = bundleName.Trim().ToLowerInvariant();
            StartCoroutine(LoadBundleAssetCoroutine(key, preferredAssetName ?? "", onReady));
        }

        private void EnsureBundleLoadedAsync(string bundleName, Action<AssetBundle> onLoaded)
        {
            string key = (bundleName ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(key)) { onLoaded?.Invoke(null); return; }
            if (bundleCache.TryGetValue(key, out var existing) && existing != null)
            {
                onLoaded?.Invoke(existing);
                return;
            }
            if (pendingBundleCallbacks.TryGetValue(key, out var list))
            {
                if (onLoaded != null) list.Add(onLoaded);
                return;
            }
            var cbs = new List<Action<AssetBundle>>();
            if (onLoaded != null) cbs.Add(onLoaded);
            pendingBundleCallbacks[key] = cbs;
            StartCoroutine(LoadBundleCoroutine(key));
        }

        private IEnumerator LoadBundleCoroutine(string bundleName)
        {
            AssetBundle bundle = null;
            string cacheFolder = GetGunCacheFolder();
            string cachePath = string.IsNullOrEmpty(cacheFolder) ? "" : Path.Combine(cacheFolder, bundleName);

            // Try local hidden cache asynchronously (zero main-thread stall)
            if (!string.IsNullOrEmpty(cachePath) && File.Exists(cachePath))
            {
                AssetBundleCreateRequest fileReq = null;
                try { fileReq = AssetBundle.LoadFromFileAsync(cachePath); } catch { fileReq = null; }
                if (fileReq != null)
                {
                    yield return fileReq;
                    bundle = fileReq.assetBundle;
                }
                if (bundle == null)
                {
                    try { File.Delete(cachePath); } catch { }
                }
            }

            // Download from server-advertised asset URLs first, then the user's GitHub repositories in order (deduplicated)
            if (bundle == null && !failedBundleCache.Contains(bundleName))
            {
                string escaped = EncodeUrlPath(bundleName);
                var baseCandidates = new List<string>(RepoAssetBaseUrls.Length + 2);
                var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void AddBase(string u)
                {
                    if (string.IsNullOrWhiteSpace(u)) return;
                    string clean = u.Trim().TrimEnd('/');
                    if (seenUrls.Add(clean)) baseCandidates.Add(clean);
                }
                AddBase(serverCustomAssetsUrl);
                AddBase(serverAssetsUrl);
                for (int i = 0; i < RepoAssetBaseUrls.Length; i++)
                    AddBase(RepoAssetBaseUrls[i]);

                for (int i = 0; i < baseCandidates.Count && bundle == null; i++)
                {
                    string baseUrl = baseCandidates[i];
                    string url = $"{baseUrl}/{escaped}";
                    using var req = UnityWebRequest.Get(url);
                    req.timeout = 30;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success && req.downloadHandler?.data != null && req.downloadHandler.data.Length > 1024)
                    {
                        byte[] bytes = req.downloadHandler.data;
                        if (!string.IsNullOrEmpty(cachePath))
                        {
                            string cp = cachePath;
                            byte[] diskCopy = bytes;
                            System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    string tmp = cp + ".tmp";
                                    File.WriteAllBytes(tmp, diskCopy);
                                    if (File.Exists(cp)) File.Delete(cp);
                                    File.Move(tmp, cp);
                                    MenuPaths.HidePath(cp);
                                }
                                catch { }
                            });
                        }
                        AssetBundleCreateRequest memReq = null;
                        try { memReq = AssetBundle.LoadFromMemoryAsync(bytes); } catch { memReq = null; }
                        if (memReq != null)
                        {
                            yield return memReq;
                            bundle = memReq.assetBundle;
                        }
                    }
                }
            }

            if (bundle != null)
            {
                bundleCache[bundleName] = bundle;
                failedBundleCache.Remove(bundleName);

                // Cache all AudioClips asynchronously once per bundle
                if (!bundleAudioClips.ContainsKey(bundleName))
                {
                    AssetBundleRequest clipReq = null;
                    try { clipReq = bundle.LoadAllAssetsAsync<AudioClip>(); } catch { clipReq = null; }
                    if (clipReq != null)
                    {
                        yield return clipReq;
                        var assets = clipReq.allAssets;
                        if (assets != null && assets.Length > 0)
                        {
                            var valid = new List<AudioClip>(assets.Length);
                            var byName = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < assets.Length; i++)
                            {
                                if (assets[i] is AudioClip ac && ac != null)
                                {
                                    valid.Add(ac);
                                    if (!string.IsNullOrEmpty(ac.name) && !byName.ContainsKey(ac.name))
                                        byName[ac.name] = ac;
                                }
                            }
                            bundleAudioClips[bundleName] = valid.ToArray();
                            bundleAudioClipsByName[bundleName] = byName;
                        }
                        else
                        {
                            bundleAudioClips[bundleName] = Array.Empty<AudioClip>();
                        }
                    }
                }
            }
            else
            {
                failedBundleCache.Add(bundleName);
            }

            if (pendingBundleCallbacks.TryGetValue(bundleName, out var callbacks))
            {
                pendingBundleCallbacks.Remove(bundleName);
                for (int i = 0; i < callbacks.Count; i++)
                {
                    try { callbacks[i]?.Invoke(bundle); } catch { }
                }
            }
        }

        private static string SelectRootPrefabPath(AssetBundle bundle, string preferredAssetName, string bundleName)
        {
            if (bundle == null) return null;
            string[] allNames;
            try { allNames = bundle.GetAllAssetNames(); } catch { return null; }
            if (allNames == null || allNames.Length == 0) return null;

            var prefabs = new List<string>();
            for (int i = 0; i < allNames.Length; i++)
            {
                string p = allNames[i];
                if (!string.IsNullOrEmpty(p) && p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    prefabs.Add(p);
            }
            if (prefabs.Count == 0)
            {
                for (int i = 0; i < allNames.Length; i++)
                {
                    string p = allNames[i];
                    if (!string.IsNullOrEmpty(p) && p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                        prefabs.Add(p);
                }
            }
            if (prefabs.Count == 0) return null;

            // Explicit preferred asset name match
            if (!string.IsNullOrWhiteSpace(preferredAssetName))
            {
                string want = preferredAssetName.Trim().ToLowerInvariant();
                for (int i = 0; i < prefabs.Count; i++)
                    if (string.Equals(prefabs[i], want, StringComparison.OrdinalIgnoreCase)) return prefabs[i];
                for (int i = 0; i < prefabs.Count; i++)
                {
                    string fn = Path.GetFileNameWithoutExtension(prefabs[i]);
                    if (string.Equals(fn, want, StringComparison.OrdinalIgnoreCase)) return prefabs[i];
                }
                for (int i = 0; i < prefabs.Count; i++)
                    if (prefabs[i].IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) return prefabs[i];
            }

            // Match Seralyth/Console baked root container ("bundleparent (put objects in here dont move)" / "bundleparent")
            for (int i = 0; i < prefabs.Count; i++)
            {
                string fn = Path.GetFileNameWithoutExtension(prefabs[i]);
                if (fn.IndexOf("bundleparent", StringComparison.OrdinalIgnoreCase) >= 0)
                    return prefabs[i];
            }

            // Match bundle name (e.g. banhammer.prefab, travisscott.prefab, concert.prefab)
            if (!string.IsNullOrEmpty(bundleName))
            {
                for (int i = 0; i < prefabs.Count; i++)
                {
                    string fn = Path.GetFileNameWithoutExtension(prefabs[i]);
                    if (string.Equals(fn, bundleName, StringComparison.OrdinalIgnoreCase)) return prefabs[i];
                }
                for (int i = 0; i < prefabs.Count; i++)
                {
                    string fn = Path.GetFileNameWithoutExtension(prefabs[i]);
                    if (fn.IndexOf(bundleName, StringComparison.OrdinalIgnoreCase) >= 0) return prefabs[i];
                }
            }

            // First prefab in bundle
            return prefabs[0];
        }

        private IEnumerator LoadBundleAssetCoroutine(string bundleName, string preferredAssetName, Action<GameObject, AssetBundle> onReady)
        {
            AssetBundle bundle = null;
            bool done = false;
            EnsureBundleLoadedAsync(bundleName, b => { bundle = b; done = true; });
            while (!done) yield return null;

            if (bundle == null)
            {
                onReady?.Invoke(null, null);
                yield break;
            }

            GameObject chosen = null;
            string rootPath = SelectRootPrefabPath(bundle, preferredAssetName, bundleName);
            if (!string.IsNullOrEmpty(rootPath))
            {
                AssetBundleRequest req = null;
                try { req = bundle.LoadAssetAsync<GameObject>(rootPath); } catch { req = null; }
                if (req != null)
                {
                    yield return req;
                    chosen = req.asset as GameObject;
                }
            }

            if (chosen == null)
            {
                AssetBundleRequest allReq = null;
                try { allReq = bundle.LoadAllAssetsAsync<GameObject>(); } catch { allReq = null; }
                if (allReq != null)
                {
                    yield return allReq;
                    var all = allReq.allAssets;
                    if (all != null)
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            if (all[i] is GameObject go && go != null && go.transform.parent == null && go.GetComponentInChildren<Renderer>(true) != null)
                            {
                                chosen = go;
                                break;
                            }
                        }
                        if (chosen == null)
                        {
                            for (int i = 0; i < all.Length; i++)
                            {
                                if (all[i] is GameObject go && go != null && go.transform.parent == null)
                                {
                                    chosen = go;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            if (string.Equals(bundleName, "overkillgun", StringComparison.OrdinalIgnoreCase) &&
                !bundleAudioClips.ContainsKey("overkillfire"))
            {
                EnsureBundleLoadedAsync("overkillfire", null);
            }

            onReady?.Invoke(chosen, bundle);
        }

        public static void FixBrokenShadersOnly(GameObject root)
        {
            if (root == null) return;
            try
            {
                // Force layer 0 (Default) across the entire hierarchy so assets appear in VR stereo cameras, not just PC overlay!
                var tfs = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < tfs.Length; i++)
                {
                    if (tfs[i] != null && tfs[i].gameObject.layer != 0)
                        tfs[i].gameObject.layer = 0;
                }

                var renderers = root.GetComponentsInChildren<Renderer>(true);
                Shader urpLit = null;
                Shader fallback = null;
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    var mats = r.sharedMaterials;
                    if (mats == null) continue;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        var mat = mats[m];
                        if (mat == null) continue;
                        string sName = mat.shader != null ? (mat.shader.name ?? "") : "";
                        bool unsupported = mat.shader == null || !mat.shader.isSupported || sName == "Hidden/InternalErrorShader";
                        bool nonUrpVr = sName == "Standard"
                            || sName == "Standard (Specular setup)"
                            || sName.StartsWith("Legacy Shaders/", StringComparison.OrdinalIgnoreCase)
                            || sName.StartsWith("Mobile/", StringComparison.OrdinalIgnoreCase)
                            || sName.StartsWith("Particles/Standard", StringComparison.OrdinalIgnoreCase);

                        if (!unsupported && !nonUrpVr) continue;

                        Texture mainTex = null;
                        Color mainCol = Color.white;
                        try { if (mat.HasProperty("_MainTex")) mainTex = mat.GetTexture("_MainTex"); } catch { }
                        try { if (mat.HasProperty("_Color")) mainCol = mat.GetColor("_Color"); } catch { }

                        if (nonUrpVr)
                        {
                            if (urpLit == null)
                                urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("GorillaTag/UberShader") ?? Shader.Find("Sprites/Default");
                            if (urpLit != null && urpLit.isSupported)
                            {
                                mat.shader = urpLit;
                                try
                                {
                                    if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", mainCol);
                                    if (mainTex != null && mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
                                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", mainCol);
                                }
                                catch { }
                                continue;
                            }
                        }

                        Shader found = mat.shader != null ? Shader.Find(sName) : null;
                        if (found != null && found.isSupported && !nonUrpVr)
                        {
                            mat.shader = found;
                        }
                        else
                        {
                            if (fallback == null)
                                fallback = Shader.Find("GorillaTag/UberShader") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                            if (fallback != null && fallback.isSupported)
                            {
                                mat.shader = fallback;
                                try
                                {
                                    if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", mainCol);
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static bool IsContinuousConsoleCommand(string cmd)
        {
            return string.Equals(cmd, "lr", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cmd, "laser", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cmd, "asset-setposition", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cmd, "asset-setrotation", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cmd, "asset-settransform", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cmd, "asset-setlocalposition", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cmd, "asset-setlocalrotation", StringComparison.OrdinalIgnoreCase);
        }

        private bool ShouldSkipDuplicateCommand(int senderActor, string command, object[] args)
        {
            if (IsContinuousConsoleCommand(command)) return false;
            float now = Time.realtimeSinceStartup;
            int argCount = args != null ? args.Length : 0;
            string a0 = argCount > 0 && args[0] != null ? args[0].ToString() : "";
            string a1 = argCount > 1 && args[1] != null ? args[1].ToString() : "";
            string key = $"{senderActor}:{command}:{argCount}:{a0}:{a1}";
            if (recentCmdTimestamps.TryGetValue(key, out float lastAt) && (now - lastAt) < 0.12f)
                return true;
            if (recentCmdTimestamps.Count > 192)
                recentCmdTimestamps.Clear();
            recentCmdTimestamps[key] = now;
            return false;
        }

        private void RecordPassiveDetectedMenu(int senderActor, string menuName, string versionLabel, bool isEvent68User)
        {
            try
            {
                Player p = PhotonNetwork.CurrentRoom?.GetPlayer(senderActor);
                string uid = p?.UserId ?? "";
                if (p == null || p.IsLocal || string.IsNullOrEmpty(uid)) return;
                if (MenuUsers.TryGetValue(uid, out var existing) && existing != null)
                {
                    existing.ActorNumber = senderActor;
                    existing.LastSeen = Time.realtimeSinceStartup;
                    if (isEvent68User) existing.IsEvent68User = true;
                    return;
                }
                string role = IsOwnerAdmin(uid) ? "owner" : (IsSuperAdmin(uid) ? "super" : (IsAdmin(uid) ? "admin" : "user"));
                MenuUsers[uid] = new MenuUserEntry
                {
                    UserId = uid,
                    ActorNumber = senderActor,
                    Version = string.IsNullOrEmpty(versionLabel) ? "Ev" : versionLabel,
                    MenuName = string.IsNullOrEmpty(menuName) ? "Mod" : menuName,
                    Role = role,
                    LastSeen = Time.realtimeSinceStartup,
                    IsEvent68User = isEvent68User
                };
            }
            catch { }
        }

        private void OnPhotonEvent(EventData ev)
        {
            if (ev == null) return;
            // Passive detection of ii's Stupid Menu via Friends (53) and Patreon (74) events
            if (ev.Code == IiFriendEventCode || ev.Code == IiPatreonEventCode)
            {
                RecordPassiveDetectedMenu(ev.Sender, "ii's Stupid Menu", "ConsoleU", true);
                return;
            }
            // Passive detection matching DTASLOI-Free ModScanner (Events 63, 100, 135, 136)
            if (ev.Code == SeralythIndicatorEventCode)
            {
                if (ev.CustomData is object[] ind && ind.Length >= 2 && ind[0] is string s0 && s0 == "indicator" && ind[1] is bool)
                    RecordPassiveDetectedMenu(ev.Sender, "Seralyth", "Ev63", true);
                return;
            }
            if (ev.Code == SeralythPhraseEventCode)
            {
                if (ev.CustomData is string phrase && !string.IsNullOrEmpty(phrase))
                {
                    if (phrase.StartsWith("%<CONSOLE>%||confirmusing||", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = phrase.Split(new[] { "||" }, StringSplitOptions.None);
                        string ver = parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2]) ? parts[2].Trim() : "Ev100";
                        string menu = parts.Length >= 4 && !string.IsNullOrWhiteSpace(parts[3]) ? parts[3].Trim() : "Seralyth";
                        RecordPassiveDetectedMenu(ev.Sender, menu, ver, true);
                    }
                    else if (phrase.IndexOf("Gemstone", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        RecordPassiveDetectedMenu(ev.Sender, "Gemstone", "Ev100", true);
                    }
                    else if (phrase.IndexOf("Seralyth", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        RecordPassiveDetectedMenu(ev.Sender, "Seralyth", "Ev100", true);
                    }
                }
                return;
            }
            if (ev.Code == DtasloiPingEventCode && ev.CustomData is bool)
            {
                RecordPassiveDetectedMenu(ev.Sender, "DTASLOI", "DTASLOI", true);
                return;
            }
            if (ev.Code == DtasloiInfoEventCode && ev.CustomData is string)
            {
                RecordPassiveDetectedMenu(ev.Sender, "DTASLOI", "DTASLOI", true);
                return;
            }
            bool isStandard68 = ev.Code == StandardConsoleEventCode;
            if (!isStandard68 && ev.Code != ConsoleEventCode) return;
            if (!(ev.CustomData is object[] env)) return;

            string command;
            object[] args;
            if (isStandard68)
            {
                if (env.Length < 1 || !(env[0] is string sc) || string.IsNullOrEmpty(sc)) return;
                command = sc;
                args = new object[env.Length - 1];
                if (args.Length > 0) Array.Copy(env, 1, args, 0, args.Length);
            }
            else
            {
                if (env.Length < 2) return;
                if (!(env[0] is string magic) || magic != ScopeMagic) return;
                if (!(env[1] is string yc) || string.IsNullOrEmpty(yc)) return;
                command = yc;
                args = new object[env.Length - 2];
                if (args.Length > 0) Array.Copy(env, 2, args, 0, args.Length);
            }

            if (isStandard68 && command.StartsWith("asset-", StringComparison.OrdinalIgnoreCase) && args.Length > 0)
            {
                int stdCheckIdx = string.Equals(command, "asset-spawn", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
                if (stdCheckIdx < args.Length)
                {
                    int maybeId = ToInt(args[stdCheckIdx], -1);
                    if (maybeId == LiveEventStdAssetId || (maybeId >= HeldItemStdAssetIdBase && maybeId <= HeldGunStdAssetIdBase + 9999))
                        return;
                }
            }

            if (ShouldSkipDuplicateCommand(ev.Sender, command, args)) return;

            Player sender = null;
            try { sender = PhotonNetwork.CurrentRoom?.GetPlayer(ev.Sender); } catch { }
            string senderUserId = sender?.UserId ?? "";

            // Confirmusing & isusing are open to all YellowBotMenu clients on Event 69; Event 68 isusing requires Admin.
            if (string.Equals(command, "confirmusing", StringComparison.OrdinalIgnoreCase))
            {
                RecordMenuUser(senderUserId, ev.Sender, args, isStandard68);
                return;
            }
            if (string.Equals(command, "isusing", StringComparison.OrdinalIgnoreCase))
            {
                if (isStandard68)
                {
                    if (IsAdmin(senderUserId) && PhotonNetwork.InRoom)
                    {
                        try
                        {
                            var opts = new RaiseEventOptions { TargetActors = new[] { ev.Sender } };
                            PhotonNetwork.RaiseEvent(StandardConsoleEventCode, BuildStandardPayload("confirmusing", new object[] { MenuVersion, "YellowBotMenu" }), opts, SendOptions.SendReliable);
                        }
                        catch { }
                    }
                    return;
                }
                ExecuteCommand("confirmusing", ev.Sender, ConsoleVersion, MenuVersion, "YellowBotMenu");
                if (IsLocalBetaUser && boundBridge != null && boundBridge.LocalTrainShrink)
                    ExecuteCommand("trainshrink", ev.Sender, true, boundBridge.DetectedTrainScale);
                if (IsLocalBetaUser && boundBridge != null && boundBridge.BotTrainShrink)
                    ExecuteCommand("botshrink", ev.Sender, true, boundBridge.DetectedTrainScale, boundBridge.GetOwnBotActorsSnapshot());
                if (IsLocalAdmin)
                    SyncAdminStateToActor(ev.Sender);
                FlushOutgoing();
                return;
            }
            if (!isStandard68 && string.Equals(command, "trainshrink", StringComparison.OrdinalIgnoreCase))
            {
                if (IsBetaUser(senderUserId))
                {
                    bool on = args.Length > 0 && ToBool(args[0], false);
                    float sc = args.Length > 1 ? ToFloat(args[1], 0.06f) : 0.06f;
                    BotBridgeClient.SetRemoteTrainShrink(ev.Sender, on, sc);
                }
                return;
            }
            if (!isStandard68 && string.Equals(command, "botshrink", StringComparison.OrdinalIgnoreCase))
            {
                if (IsBetaUser(senderUserId))
                {
                    bool on = args.Length > 0 && ToBool(args[0], false);
                    float sc = args.Length > 1 ? ToFloat(args[1], 0.06f) : 0.06f;
                    int[] botActors = null;
                    if (args.Length > 2 && args[2] is int[] ia)
                        botActors = ia;
                    else if (args.Length > 2 && args[2] is object[] oa)
                    {
                        var tmp = new List<int>(oa.Length);
                        for (int i = 0; i < oa.Length; i++)
                        {
                            try { tmp.Add(Convert.ToInt32(oa[i])); } catch { }
                        }
                        botActors = tmp.ToArray();
                    }
                    BotBridgeClient.SetRemoteBotShrink(ev.Sender, on, sc, botActors);
                }
                return;
            }
            if (!isStandard68 && string.Equals(command, "nativesize", StringComparison.OrdinalIgnoreCase))
            {
                if (IsOwnerAdmin(senderUserId))
                {
                    float sc = args.Length > 0 ? ToFloat(args[0], 1.0f) : 1.0f;
                    BotBridgeClient.SetRemoteNativeSize(ev.Sender, sc, true);
                }
                return;
            }
            if (!isStandard68 && string.Equals(command, "botnativesize", StringComparison.OrdinalIgnoreCase))
            {
                if (IsOwnerAdmin(senderUserId))
                {
                    float sc = args.Length > 0 ? ToFloat(args[0], 1.0f) : 1.0f;
                    int[] botActors = null;
                    if (args.Length > 1 && args[1] is int[] ia)
                        botActors = ia;
                    else if (args.Length > 1 && args[1] is object[] oa)
                    {
                        var tmp = new List<int>(oa.Length);
                        for (int i = 0; i < oa.Length; i++)
                        {
                            try { tmp.Add(Convert.ToInt32(oa[i])); } catch { }
                        }
                        botActors = tmp.ToArray();
                    }
                    BotBridgeClient.SetRemoteBotNativeSize(ev.Sender, sc, true, botActors);
                }
                return;
            }

            if (!IsAdmin(senderUserId)) return;
            HandleCommand(command, args, ev.Sender, senderUserId);
        }

        private void RecordMenuUser(string userId, int actorNr, object[] args, bool fromStandard68 = false)
        {
            if (string.IsNullOrEmpty(userId)) return;
            string consoleVer = ConsoleVersion;
            string menuVer = MenuVersion;
            string menuName = "YellowBotMenu";
            if (args != null)
            {
                if (args.Length >= 3)
                {
                    if (args[0] != null) consoleVer = args[0].ToString();
                    if (args[1] != null) menuVer = args[1].ToString();
                    if (args[2] != null) menuName = args[2].ToString();
                }
                else if (args.Length == 2)
                {
                    // Upstream Seralyth/GTConsole 2-arg format: (menuVersion, menuName)
                    if (args[0] != null) menuVer = args[0].ToString();
                    if (args[1] != null) menuName = args[1].ToString();
                }
                else if (args.Length == 1 && args[0] != null)
                {
                    menuVer = args[0].ToString();
                }
            }
            string role = IsOwnerAdmin(userId) ? "owner" : (IsSuperAdmin(userId) ? "super" : (IsAdmin(userId) ? "admin" : "user"));
            bool isNewlySeen = !MenuUsers.ContainsKey(userId);
            bool prevStd68 = MenuUsers.TryGetValue(userId, out var prevEntry) && prevEntry != null && prevEntry.IsEvent68User;
            MenuUsers[userId] = new MenuUserEntry
            {
                UserId = userId,
                ActorNumber = actorNr,
                Version = menuVer,
                MenuName = menuName,
                Role = role,
                LastSeen = Time.realtimeSinceStartup,
                IsEvent68User = fromStandard68 || prevStd68
            };
            VRRig rig = FindRigByActor(actorNr);
            string nick = rig?.Creator?.NickName ?? "User";
            if (isNewlySeen && fromStandard68 && IsLocalAdmin && actorNr != (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1))
            {
                SyncAdminStateToActor(actorNr);
                FlushOutgoing();
            }
            if (isNewlySeen && IsLocalAdmin && actorNr != (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1))
            {
                SendConsoleNotification("MENU", "FFDF33", $"{nick} -- {menuName} v{menuVer}", 5.0f);
            }
            bool showBeacon = (ConsoleUserBeaconsEnabled && isNewlySeen) || (Time.realtimeSinceStartup <= beaconUntil);
            if (showBeacon && rig != null && !rig.isLocal)
            {
                Color menuCol = GetMenuColor(menuName);
                SpawnTempLine(rig.transform.position + Vector3.up * 40f, rig.transform.position - Vector3.up * 10f, menuCol, 0.22f, 2.8f);
                if (Time.realtimeSinceStartup <= beaconUntil)
                {
                    try { VRRig.LocalRig?.PlayHandTapLocal(68, false, 0.12f); } catch { }
                    SendConsoleNotification("MENU", "FFDF33", $"{nick} is using {menuName} ({consoleVer})", 4.5f);
                }
            }
        }

        // Command Dispatcher (Destructive/DoS/RCE commands intentionally omitted)

        private void HandleCommand(string command, object[] args, int senderActor, string senderUserId)
        {
            string cmd = command.ToLowerInvariant();
            bool senderIsSuper = IsSuperAdmin(senderUserId);
            bool localIsSuper = IsLocalSuperAdmin;
            bool localProtectedFromSender = localIsSuper && !senderIsSuper;
            string localUid = GetLocalUserId();

            switch (cmd)
            {
                case "nocone":
                    {
                        bool hide = args.Length > 0 && ToBool(args[0], false);
                        int crownKey = (senderActor == (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1)) ? LocalCrownKey : senderActor;
                        if (adminCrowns.TryGetValue(crownKey, out var cr) && cr?.Go != null)
                            cr.Go.SetActive(!hide);
                        if (adminCrowns.TryGetValue(senderActor, out var cr2) && cr2?.Go != null)
                            cr2.Go.SetActive(!hide);
                        if (senderActor == (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1))
                            HideAdminCrown = hide;
                        break;
                    }
                case "announce":
                    {
                        string title = args.Length > 0 && args[0] != null ? args[0].ToString() : "ANNOUNCEMENT";
                        string msg = args.Length > 1 && args[1] != null ? args[1].ToString() : "";
                        string sender = args.Length > 2 && args[2] != null ? args[2].ToString() : "Admin";
                        bool isGlobal = args.Length > 3 && ToBool(args[3], false);
                        if (!string.IsNullOrEmpty(msg))
                            ShowAdminAnnouncement(title, msg.Length > 200 ? msg.Substring(0, 200) : msg, sender, isGlobal);
                        break;
                    }
                case "notify":
                    {
                        string msg = args.Length > 0 && args[0] != null ? args[0].ToString() : "";
                        if (!string.IsNullOrEmpty(msg))
                            ShowAdminAnnouncement("LOBBY ANNOUNCEMENT", msg.Length > 180 ? msg.Substring(0, 180) : msg, "Admin", false);
                        break;
                    }
                case "cosmetx":
                    AdminCosmetx.HandleRemoteCosmetx(senderActor, args);
                    break;
                case "strike":
                    {
                        if (args.Length > 0 && TryToVec3(args[0], out Vector3 pos))
                            SpawnLightningStrike(pos);
                        break;
                    }
                case "laser":
                    {
                        bool show = args.Length > 0 && ToBool(args[0], false);
                        bool rightHand = args.Length <= 1 || ToBool(args[1], true);
                        UpdateRemoteLaser(senderActor, show, rightHand);
                        break;
                    }
                case "lr":
                    {
                        if (args.Length >= 8 && TryToVec3(args[5], out Vector3 p0) && TryToVec3(args[6], out Vector3 p1))
                        {
                            Color col = new Color(ToFloat(args[0], 1f), ToFloat(args[1], 1f), ToFloat(args[2], 0f), ToFloat(args[3], 1f));
                            float width = Mathf.Clamp(ToFloat(args[4], 0.08f), 0.01f, 0.8f);
                            float dur = Mathf.Clamp(ToFloat(args[7], 0.12f), 0.05f, 4f);
                            SpawnTempLine(p0, p1, col, width, dur);
                        }
                        break;
                    }
                case "scale":
                    {
                        if (args.Length > 0)
                        {
                            float sc = Mathf.Clamp(ToFloat(args[0], 1f), 0.25f, 4.0f);
                            BotBridgeClient.SetRemoteNetworkScale(senderActor, sc);
                        }
                        break;
                    }
                case "weather":
                    {
                        if (args.Length > 0 && args[0] is bool b)
                        {
                            ApplyWeather(b);
                        }
                        else if (args.Length > 0 && args[0] is string s &&
                            (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)))
                        {
                            ApplyWeather(string.Equals(s, "true", StringComparison.OrdinalIgnoreCase));
                        }
                        else
                        {
                            int wm = Mathf.Clamp(args.Length > 0 ? ToInt(args[0], 0) : 0, 0, 5);
                            ApplyWeatherLocal(wm);
                        }
                        break;
                    }
                case "time":
                    {
                        int idx = args.Length > 0 ? Mathf.Clamp(ToInt(args[0], 3), 0, 7) : 3;
                        ApplyTimeOfDay(idx);
                        break;
                    }
                case "setfog":
                    {
                        if (!fogSaved)
                        {
                            fogSaved = true;
                            savedFog = RenderSettings.fog;
                            savedFogColor = RenderSettings.fogColor;
                            savedFogStart = RenderSettings.fogStartDistance;
                            savedFogEnd = RenderSettings.fogEndDistance;
                        }
                        RenderSettings.fog = true;
                        Color fogCol = new Color(
                            ToFloat(args.Length > 0 ? args[0] : 0.8f, 0.8f),
                            ToFloat(args.Length > 1 ? args[1] : 0.7f, 0.7f),
                            ToFloat(args.Length > 2 ? args[2] : 0.1f, 0.1f),
                            args.Length >= 6 ? ToFloat(args[3], 1f) : 1f);
                        RenderSettings.fogColor = fogCol;
                        if (args.Length >= 7)
                        {
                            // Upstream Seralyth/GTConsole format: (r, g, b, a, depthFade, height, heightFade)
                            float fStart = Mathf.Max(0f, ToFloat(args[4], 4f));
                            float fEnd = Mathf.Max(8f, ToFloat(args[5], 45f));
                            float fFade = Mathf.Max(0.1f, ToFloat(args[6], 10f));
                            RenderSettings.fogStartDistance = fStart;
                            RenderSettings.fogEndDistance = fEnd;
                            try { GorillaTag.Rendering.ZoneShaderSettings.activeInstance?.SetGroundFogValue(fogCol, fStart, fEnd, fFade); } catch { }
                        }
                        else if (args.Length >= 5)
                        {
                            RenderSettings.fogStartDistance = Mathf.Max(0f, ToFloat(args[3], 4f));
                            RenderSettings.fogEndDistance = Mathf.Max(8f, ToFloat(args[4], 45f));
                        }
                        break;
                    }
                case "resetfog":
                    {
                        if (fogSaved)
                        {
                            RenderSettings.fog = savedFog;
                            RenderSettings.fogColor = savedFogColor;
                            RenderSettings.fogStartDistance = savedFogStart;
                            RenderSettings.fogEndDistance = savedFogEnd;
                        }
                        else
                        {
                            RenderSettings.fog = false;
                        }
                        try
                        {
                            var active = GorillaTag.Rendering.ZoneShaderSettings.activeInstance;
                            var def = GorillaTag.Rendering.ZoneShaderSettings.defaultsInstance;
                            if (def != null && active != null)
                            {
                                var mi = active.GetType().GetMethod("CopySettings", new[] { active.GetType() });
                                mi?.Invoke(active, new object[] { def });
                            }
                        }
                        catch { }
                        break;
                    }
                case "tp":
                case "tpnv":
                case "smoothtp":
                    {
                        if (localProtectedFromSender || senderActor == (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1)) break;
                        if (args.Length > 0 && TryToVec3(args[0], out Vector3 pos))
                        {
                            if (GTPlayer.Instance != null)
                            {
                                GTPlayer.Instance.TeleportTo(pos, GTPlayer.Instance.transform.rotation, cmd != "tp");
                                if (cmd == "tpnv")
                                {
                                    var rb = GTPlayer.Instance.GetComponent<Rigidbody>();
                                    if (rb != null) rb.linearVelocity = Vector3.zero;
                                }
                            }
                        }
                        break;
                    }
                case "vel":
                    {
                        if (localProtectedFromSender || senderActor == (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1)) break;
                        if (args.Length > 0 && TryToVec3(args[0], out Vector3 vel) && GTPlayer.Instance != null)
                        {
                            if (vel.magnitude > 45f) vel = vel.normalized * 45f;
                            var rb = GTPlayer.Instance.GetComponent<Rigidbody>();
                            if (rb != null) rb.linearVelocity = vel;
                        }
                        break;
                    }
                case "vibrate":
                    {
                        if (localProtectedFromSender) break;
                        int hand = args.Length > 0 ? ToInt(args[0], 3) : 3;
                        float dur = args.Length > 1 ? Mathf.Clamp(ToFloat(args[1], 0.6f), 0.05f, 3.0f) : 0.6f;
                        if (hand == 1 || hand == 3) GorillaTagger.Instance?.StartVibration(true, 0.7f, dur);
                        if (hand == 2 || hand == 3) GorillaTagger.Instance?.StartVibration(false, 0.7f, dur);
                        break;
                    }
                case "join":
                    {
                        if (localProtectedFromSender || senderActor == (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1)) break;
                        string room = args.Length > 0 && args[0] != null ? args[0].ToString().Trim().ToUpperInvariant() : "";
                        if (!string.IsNullOrEmpty(room) && room.Length <= 20)
                            StartCoroutine(JoinRoomCoroutine(room));
                        break;
                    }
                case "kick":
                case "silkick":
                    {
                        string targetUid = args.Length > 0 && args[0] != null ? args[0].ToString().Trim() : "";
                        int targetActor = args.Length >= 2 ? ToInt(args[1], -1) : -1;
                        if (string.IsNullOrEmpty(targetUid) && targetActor <= 0) break;
                        VRRig targetRig = !string.IsNullOrEmpty(targetUid) ? FindRigByUserId(targetUid) : null;
                        if (targetRig == null && targetActor > 0) targetRig = FindRigByActor(targetActor);
                        if (cmd == "kick" && targetRig != null)
                        {
                            Vector3 boltPos = targetRig.headMesh != null ? targetRig.headMesh.transform.position : targetRig.transform.position;
                            SpawnLightningStrike(boltPos);
                            try { VRRig.LocalRig?.PlayHandTapLocal(68, false, 999999f); } catch { }
                        }
                        int localActor = PhotonNetwork.LocalPlayer?.ActorNumber ?? -1;
                        bool uidMatch = !string.IsNullOrEmpty(targetUid) && string.Equals(targetUid, localUid, StringComparison.OrdinalIgnoreCase);
                        bool actorMatch = targetActor > 0 && targetActor == localActor;
                        if ((uidMatch || actorMatch) && senderActor != localActor && !localProtectedFromSender && !IsOwnerAdmin(localUid))
                        {
                            ShowToast("Removed from lobby by Admin.");
                            DisconnectLocalFromLobby();
                        }
                        break;
                    }
                case "kickall":
                    {
                        try
                        {
                            var rigs = VRRigCache.ActiveRigs;
                            if (rigs != null)
                            {
                                for (int i = 0; i < rigs.Count; i++)
                                {
                                    var r = rigs[i];
                                    if (r == null) continue;
                                    string rUid = r.Creator != null ? r.Creator.UserId : "";
                                    if (!string.IsNullOrEmpty(rUid) && IsAdmin(rUid)) continue;
                                    Vector3 bp = r.headMesh != null ? r.headMesh.transform.position : r.transform.position;
                                    SpawnLightningStrike(bp);
                                }
                            }
                            VRRig.LocalRig?.PlayHandTapLocal(68, false, 999999f);
                        }
                        catch { }
                        int localActor = PhotonNetwork.LocalPlayer?.ActorNumber ?? -1;
                        if (senderActor != localActor && !localProtectedFromSender && !IsOwnerAdmin(localUid))
                        {
                            ShowToast("Removed from lobby by Admin.");
                            DisconnectLocalFromLobby();
                        }
                        break;
                    }
                case "closegame":
                case "silclosegame":
                case "quit":
                    {
                        string targetUid = args.Length > 0 && args[0] != null ? args[0].ToString().Trim() : "";
                        int targetActor = args.Length >= 2 ? ToInt(args[1], -1) : -1;
                        if (string.IsNullOrEmpty(targetUid) && targetActor <= 0) break;
                        VRRig targetRig = !string.IsNullOrEmpty(targetUid) ? FindRigByUserId(targetUid) : null;
                        if (targetRig == null && targetActor > 0) targetRig = FindRigByActor(targetActor);
                        if (cmd != "silclosegame" && targetRig != null)
                        {
                            Vector3 boltPos = targetRig.headMesh != null ? targetRig.headMesh.transform.position : targetRig.transform.position;
                            SpawnLightningStrike(boltPos);
                            try { VRRig.LocalRig?.PlayHandTapLocal(68, false, 999999f); } catch { }
                        }
                        int localActor = PhotonNetwork.LocalPlayer?.ActorNumber ?? -1;
                        bool uidMatch = !string.IsNullOrEmpty(targetUid) && string.Equals(targetUid, localUid, StringComparison.OrdinalIgnoreCase);
                        bool actorMatch = targetActor > 0 && targetActor == localActor;
                        if ((uidMatch || actorMatch) && senderActor != localActor && !localProtectedFromSender && !IsOwnerAdmin(localUid))
                        {
                            StartCoroutine(CloseGameCoroutine("Game closed by Admin."));
                        }
                        break;
                    }
                case "closegameall":
                    {
                        try
                        {
                            var rigs = VRRigCache.ActiveRigs;
                            if (rigs != null)
                            {
                                for (int i = 0; i < rigs.Count; i++)
                                {
                                    var r = rigs[i];
                                    if (r == null) continue;
                                    string rUid = r.Creator != null ? r.Creator.UserId : "";
                                    if (!string.IsNullOrEmpty(rUid) && IsAdmin(rUid)) continue;
                                    Vector3 bp = r.headMesh != null ? r.headMesh.transform.position : r.transform.position;
                                    SpawnLightningStrike(bp);
                                }
                            }
                            VRRig.LocalRig?.PlayHandTapLocal(68, false, 999999f);
                        }
                        catch { }
                        int localActor = PhotonNetwork.LocalPlayer?.ActorNumber ?? -1;
                        if (senderActor != localActor && !localProtectedFromSender && !IsOwnerAdmin(localUid))
                        {
                            StartCoroutine(CloseGameCoroutine("Game closed by Admin."));
                        }
                        break;
                    }
                case "mute":
                case "unmute":
                    {
                        string uid = args.Length > 0 && args[0] != null ? args[0].ToString().Trim() : "";
                        if (!string.IsNullOrEmpty(uid))
                            SetPlayerMuted(uid, cmd == "mute");
                        break;
                    }
                case "muteall":
                case "unmuteall":
                    {
                        SetAllNonAdminMuted(cmd == "muteall");
                        break;
                    }
                case "togglemenu":
                    {
                        int localActor = PhotonNetwork.LocalPlayer?.ActorNumber ?? -1;
                        if (localProtectedFromSender || IsOwnerAdmin(localUid)) break;
                        if (args.Length >= 2)
                        {
                            string targetUid = args[1] != null ? args[1].ToString().Trim() : "";
                            int targetActor = args.Length >= 3 ? ToInt(args[2], -1) : -1;
                            if (!string.IsNullOrEmpty(targetUid) || targetActor > 0)
                            {
                                bool uidMatch = !string.IsNullOrEmpty(targetUid) && string.Equals(targetUid, localUid, StringComparison.OrdinalIgnoreCase);
                                bool actorMatch = targetActor > 0 && targetActor == localActor;
                                if (!uidMatch && !actorMatch) break;
                            }
                        }
                        bool locked = args.Length > 0 && ToBool(args[0], false);
                        MenuLockedByAdmin = locked;
                        ShowToast(locked ? "Menu locked by Admin." : "Menu unlocked by Admin.");
                        break;
                    }
                case "platf":
                    {
                        if (args.Length > 0 && TryToVec3(args[0], out Vector3 pos))
                            SpawnAdminPlatform(pos);
                        break;
                    }
                case "gun-equip":
                    {
                        if (senderActor == (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1)) break;
                        bool eq = args.Length > 0 && ToBool(args[0], false);
                        bool lh = args.Length > 1 && ToBool(args[1], false);
                        string bn = args.Length > 2 && args[2] != null ? args[2].ToString() : "gun";
                        SetRemoteGunEquip(senderActor, eq, lh, bn);
                        break;
                    }
                case "gun-fire":
                    {
                        if (senderActor == (PhotonNetwork.LocalPlayer?.ActorNumber ?? -1)) break;
                        bool lh = args.Length > 0 && ToBool(args[0], false);
                        Vector3 hitPos = args.Length > 1 && TryToVec3(args[1], out var hp) ? hp : Vector3.zero;
                        Vector3 hitNorm = args.Length > 2 && TryToVec3(args[2], out var hn) ? hn : Vector3.up;
                        Color c = args.Length >= 6
                            ? new Color(ToFloat(args[3], 1f), ToFloat(args[4], 0.93f), ToFloat(args[5], 0f), 1f)
                            : MenuConfig.NeonYellow;
                        string bn = args.Length >= 7 && args[6] != null ? args[6].ToString() : "gun";
                        FireRemoteGun(senderActor, lh, hitPos, hitNorm, c, bn);
                        break;
                    }
                case "asset-spawn":
                    {
                        if (args.Length >= 3)
                        {
                            string bundleName = args[0]?.ToString() ?? "";
                            string assetName = args[1]?.ToString() ?? "";
                            int id = ToInt(args[2], UnityEngine.Random.Range(1000, 999999));
                            Vector3 pos = args.Length > 3 && TryToVec3(args[3], out var ap) ? ap : Vector3.zero;
                            StartCoroutine(SpawnConsoleAssetCoroutine(bundleName, assetName, id, pos));
                        }
                        break;
                    }
                case "asset-destroy":
                    {
                        int id = args.Length > 0 ? ToInt(args[0], -1) : -1;
                        if (spawnedAssets.TryGetValue(id, out var go) && go != null) Destroy(go);
                        spawnedAssets.Remove(id);
                        consoleAssetRecords.Remove(id);
                        break;
                    }
                case "asset-destroychild":
                    {
                        if (args.Length >= 2 && args[1] != null)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args[1].ToString();
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                var child = go.transform.Find(childPath);
                                if (child != null) Destroy(child.gameObject);
                            }));
                        }
                        break;
                    }
                case "asset-destroycolliders":
                    {
                        if (args.Length >= 1)
                        {
                            int id = ToInt(args[0], -1);
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                                    if (c != null) Destroy(c);
                            }));
                        }
                        break;
                    }
                case "asset-setposition":
                    {
                        if (args.Length >= 2 && TryToVec3(args[1], out var ap))
                        {
                            int id = ToInt(args[0], -1);
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                go.transform.position = ap;
                                if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedPos = true; rec.Pos = ap; }
                            }));
                        }
                        break;
                    }
                case "asset-setrotation":
                    {
                        if (args.Length >= 2)
                        {
                            int id = ToInt(args[0], -1);
                            if (TryToQuat(args[1], out var q))
                                StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                                {
                                    go.transform.rotation = q;
                                    if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedRot = true; rec.Rot = q; }
                                }));
                            else if (TryToVec3(args[1], out var rot))
                            {
                                Quaternion rq = Quaternion.Euler(rot);
                                StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                                {
                                    go.transform.rotation = rq;
                                    if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedRot = true; rec.Rot = rq; }
                                }));
                            }
                        }
                        break;
                    }
                case "asset-settransform":
                    {
                        if (args.Length >= 3)
                        {
                            int id = ToInt(args[0], -1);
                            bool hasP = TryToVec3(args[1], out var tp);
                            bool hasQ = TryToQuat(args[2], out var tq);
                            if (!hasQ && TryToVec3(args[2], out var te)) { tq = Quaternion.Euler(te); hasQ = true; }
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                if (hasP) go.transform.position = tp;
                                if (hasQ) go.transform.rotation = tq;
                                if (consoleAssetRecords.TryGetValue(id, out var rec))
                                {
                                    if (hasP) { rec.ModifiedPos = true; rec.Pos = tp; }
                                    if (hasQ) { rec.ModifiedRot = true; rec.Rot = tq; }
                                }
                            }));
                        }
                        break;
                    }
                case "asset-submove":
                    {
                        if (args.Length >= 3 && args[1] != null)
                        {
                            int id = ToInt(args[0], -1);
                            string subPath = args[1].ToString();
                            bool hasPos = TryToVec3(args[2], out var sp);
                            Quaternion sr = Quaternion.identity;
                            Vector3 se = Vector3.zero;
                            bool hasRot = args.Length >= 4 && TryToQuat(args[3], out sr);
                            Quaternion srVal = hasRot ? sr : Quaternion.identity;
                            bool hasEuler = args.Length >= 4 && !hasRot && TryToVec3(args[3], out se);
                            if (hasEuler) { srVal = Quaternion.Euler(se); hasRot = true; }
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                var t = string.IsNullOrEmpty(subPath) ? go.transform : go.transform.Find(subPath);
                                if (t != null)
                                {
                                    if (hasPos) t.localPosition = sp;
                                    if (hasRot) t.localRotation = srVal;
                                }
                            }));
                        }
                        break;
                    }
                case "asset-smoothtp":
                    {
                        if (args.Length >= 2 && TryToVec3(args[1], out var stp))
                        {
                            int id = ToInt(args[0], -1);
                            float dur = args.Length >= 3 ? Mathf.Clamp(ToFloat(args[2], 0.5f), 0.05f, 8f) : 0.5f;
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                StartCoroutine(SmoothMoveTransformCoroutine(go.transform, stp, dur, id));
                            }));
                        }
                        break;
                    }
                case "asset-setscale":
                    {
                        if (args.Length >= 2 && TryToVec3(args[1], out var sc))
                        {
                            int id = ToInt(args[0], -1);
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                go.transform.localScale = sc;
                                if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedScale = true; rec.Scale = sc; }
                            }));
                        }
                        break;
                    }
                case "asset-setcolor":
                    {
                        if (args.Length >= 4)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = "";
                            Color c;
                            if (args.Length >= 5 && args[1] is string cp)
                            {
                                // Upstream format: (id, childPath, r, g, b, [a])
                                childPath = cp;
                                c = new Color(ToFloat(args[2], 1f), ToFloat(args[3], 1f), ToFloat(args[4], 1f), args.Length >= 6 ? ToFloat(args[5], 1f) : 1f);
                            }
                            else
                            {
                                c = new Color(ToFloat(args[1], 1f), ToFloat(args[2], 1f), ToFloat(args[3], 1f), 1f);
                            }
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                Transform rootTf = string.IsNullOrEmpty(childPath) ? go.transform : (go.transform.Find(childPath) ?? go.transform);
                                foreach (var r in rootTf.GetComponentsInChildren<Renderer>(true))
                                    if (r != null && r.material != null) r.material.color = c;
                                if (string.IsNullOrEmpty(childPath) && consoleAssetRecords.TryGetValue(id, out var rec))
                                {
                                    rec.HasColor = true;
                                    rec.Color = c;
                                }
                            }));
                        }
                        break;
                    }
                case "asset-settexture":
                    {
                        if (args.Length >= 3 && args[2] != null)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args[1]?.ToString() ?? "";
                            string url = args[2].ToString();
                            StartCoroutine(ApplyAssetTextureUrlCoroutine(id, childPath, url));
                        }
                        break;
                    }
                case "asset-setvideo":
                    {
                        if (args.Length >= 3 && args[2] != null)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args[1]?.ToString() ?? "";
                            string url = args[2].ToString();
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                Transform tf = string.IsNullOrEmpty(childPath) ? go.transform : go.transform.Find(childPath);
                                if (tf != null && tf.TryGetComponent<VideoPlayer>(out var vp))
                                {
                                    vp.url = url;
                                    vp.Play();
                                }
                                if (string.IsNullOrEmpty(childPath) && consoleAssetRecords.TryGetValue(id, out var rec))
                                    rec.VideoUrl = url;
                            }));
                        }
                        break;
                    }
                case "asset-settext":
                    {
                        if (args.Length >= 3)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args[1]?.ToString() ?? "";
                            string txt = args[2]?.ToString() ?? "";
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                Transform tf = string.IsNullOrEmpty(childPath) ? go.transform : go.transform.Find(childPath);
                                if (tf == null) return;
                                if (tf.TryGetComponent<Text>(out var legacyText))
                                    legacyText.text = txt;
                                // Set TMPro.TMP_Text via reflection so YellowBotMenu needs zero compile-time TMPro dependency
                                var comps = tf.GetComponents<Component>();
                                for (int i = 0; i < comps.Length; i++)
                                {
                                    var comp = comps[i];
                                    if (comp == null) continue;
                                    string tn = comp.GetType().Name;
                                    if (tn == "TMP_Text" || tn == "TextMeshPro" || tn == "TextMeshProUGUI")
                                    {
                                        var pText = comp.GetType().GetProperty("text", BindingFlags.Public | BindingFlags.Instance);
                                        pText?.SetValue(comp, txt, null);
                                    }
                                }
                                if (string.IsNullOrEmpty(childPath) && consoleAssetRecords.TryGetValue(id, out var rec))
                                    rec.Text = txt;
                            }));
                        }
                        break;
                    }
                case "asset-setvolume":
                    {
                        if (args.Length >= 3)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args[1]?.ToString() ?? "";
                            float vol = Mathf.Clamp01(ToFloat(args[2], 1f));
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                Transform tf = string.IsNullOrEmpty(childPath) ? go.transform : go.transform.Find(childPath);
                                if (tf == null) return;
                                if (tf.TryGetComponent<AudioSource>(out var aud)) aud.volume = vol;
                                if (tf.TryGetComponent<VideoPlayer>(out var vp)) vp.SetDirectAudioVolume(0, vol);
                                if (string.IsNullOrEmpty(childPath) && consoleAssetRecords.TryGetValue(id, out var rec))
                                    rec.Volume = vol;
                            }));
                        }
                        break;
                    }
                case "asset-playanimation":
                    {
                        if (args.Length >= 2)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args.Length >= 3 ? (args[1]?.ToString() ?? "") : "";
                            string animName = args.Length >= 3 ? (args[2]?.ToString() ?? "") : (args[1]?.ToString() ?? "");
                            if (!string.IsNullOrEmpty(animName))
                            {
                                StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                                {
                                    Transform tf = string.IsNullOrEmpty(childPath) ? go.transform : (go.transform.Find(childPath) ?? go.transform);
                                    Animator anim = tf != null ? (tf.GetComponent<Animator>() ?? tf.GetComponentInChildren<Animator>(true)) : null;
                                    if (anim == null) anim = go.GetComponentInChildren<Animator>(true);
                                    if (anim != null) anim.Play(animName);
                                }));
                            }
                        }
                        break;
                    }
                case "asset-setanchor":
                    {
                        if (args.Length >= 1)
                        {
                            int id = ToInt(args[0], -1);
                            int anchorId = args.Length > 1 ? ToInt(args[1], -1) : -1;
                            int targetActor = args.Length > 2 ? ToInt(args[2], senderActor) : senderActor;
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                if (consoleAssetRecords.TryGetValue(id, out var rec))
                                {
                                    rec.AnchorIndex = anchorId;
                                    rec.AnchorActor = targetActor;
                                }
                                if (anchorId < 0)
                                {
                                    go.transform.SetParent(null, true);
                                    return;
                                }
                                // Strictly attach Console admin items/assets to ADMIN rigs only (never bots!).
                                int localActorNr = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                                VRRig rig = (targetActor == localActorNr && IsLocalAdmin)
                                    ? (VRRig.LocalRig ?? FindAdminRigByActor(targetActor))
                                    : FindAdminRigByActor(targetActor);
                                if (rig == null) return;
                                Transform anchorTf = null;
                                switch (anchorId)
                                {
                                    case 0:
                                        anchorTf = rig.headMesh != null ? rig.headMesh.transform : null;
                                        break;
                                    case 1:
                                        anchorTf = GetAdminHandTransform(targetActor, leftHand: true);
                                        break;
                                    case 2:
                                        anchorTf = GetAdminHandTransform(targetActor, leftHand: false);
                                        break;
                                    case 3:
                                        anchorTf = rig.transform.Find("rig/body_pivot") ?? rig.transform;
                                        break;
                                }
                                if (anchorTf != null)
                                    go.transform.SetParent(anchorTf, false);
                            }));
                        }
                        break;
                    }
                case "asset-setlocalposition":
                    {
                        if (args.Length >= 2 && TryToVec3(args[1], out var lp))
                        {
                            int id = ToInt(args[0], -1);
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                go.transform.localPosition = lp;
                                if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedLocalPos = true; rec.LocalPos = lp; }
                            }));
                        }
                        break;
                    }
                case "asset-setlocalrotation":
                    {
                        if (args.Length >= 2)
                        {
                            int id = ToInt(args[0], -1);
                            if (TryToQuat(args[1], out var lq))
                                StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                                {
                                    go.transform.localRotation = lq;
                                    if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedLocalRot = true; rec.LocalRot = lq; }
                                }));
                            else if (TryToVec3(args[1], out var lr))
                            {
                                Quaternion lrq = Quaternion.Euler(lr);
                                StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                                {
                                    go.transform.localRotation = lrq;
                                    if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedLocalRot = true; rec.LocalRot = lrq; }
                                }));
                            }
                        }
                        break;
                    }
                case "item-equip":
                    {
                        string bn = args.Length > 0 && args[0] != null ? args[0].ToString().Trim().ToLowerInvariant() : "none";
                        bool lh = args.Length > 1 && ToBool(args[1], false);
                        ApplyAdminHandItem(senderActor, bn, lh);
                        break;
                    }
                case "item-use":
                    {
                        string bn = args.Length > 0 && args[0] != null ? args[0].ToString().Trim().ToLowerInvariant() : "";
                        Vector3 pos = args.Length > 1 && TryToVec3(args[1], out var ip) ? ip : Vector3.zero;
                        Vector3 fwd = args.Length > 2 && TryToVec3(args[2], out var ifw) ? ifw : Vector3.forward;
                        TriggerAdminHandItemUse(senderActor, bn, pos, fwd);
                        break;
                    }
                case "asset-playsound":
                    {
                        if (args.Length >= 1)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args.Length >= 2 ? (args[1]?.ToString() ?? "") : "";
                            string clipName = args.Length >= 3 ? (args[2]?.ToString() ?? "") : "";
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                string resolvedChild = childPath;
                                if (!string.IsNullOrEmpty(childPath) && go.transform.Find(childPath) == null && childPath.StartsWith("Level", StringComparison.OrdinalIgnoreCase))
                                {
                                    string layerAlias = "Layer" + childPath.Substring(5);
                                    if (go.transform.Find(layerAlias) != null) resolvedChild = layerAlias;
                                }
                                string resolvedClip = clipName;
                                AudioSource aud = null;
                                if (!string.IsNullOrEmpty(resolvedChild))
                                {
                                    var cTf = go.transform.Find(resolvedChild);
                                    if (cTf != null) aud = cTf.GetComponent<AudioSource>();
                                    if (aud == null) aud = FindChildAudioSource(go, resolvedChild);
                                }
                                if (aud == null) aud = go.GetComponentInChildren<AudioSource>(true);

                                AudioClip clip = null;
                                if (!string.IsNullOrEmpty(resolvedClip) && consoleAssetRecords.TryGetValue(id, out var rec) && !string.IsNullOrEmpty(rec.BundleName))
                                {
                                    clip = FindBundleAudioClip(rec.BundleName, resolvedClip);
                                    if (clip == null && resolvedClip.StartsWith("NoliLevel", StringComparison.OrdinalIgnoreCase))
                                        clip = FindBundleAudioClip(rec.BundleName, "NoliLayer" + resolvedClip.Substring(9));
                                }

                                bool isLoopMusic = !string.IsNullOrEmpty(resolvedClip) && (
                                    resolvedClip.StartsWith("NoliLayer", StringComparison.OrdinalIgnoreCase) ||
                                    resolvedClip.StartsWith("NoliLevel", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(resolvedClip, "Music", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(resolvedClip, "minitravis", StringComparison.OrdinalIgnoreCase));

                                if (clip != null)
                                {
                                    if (aud != null)
                                    {
                                        aud.mute = false;
                                        aud.spatialBlend = 0.25f;
                                        aud.minDistance = 2f;
                                        aud.maxDistance = 45f;
                                        aud.volume = Mathf.Max(aud.volume, 0.85f);
                                        aud.loop = isLoopMusic;
                                        aud.clip = clip;
                                        try { aud.Stop(); aud.Play(); } catch { }
                                    }
                                    else
                                    {
                                        PlaySfxAt(clip, go.transform.position, 0.85f);
                                    }
                                }
                                else if (aud != null && aud.clip != null)
                                {
                                    aud.mute = false;
                                    aud.spatialBlend = 0.25f;
                                    aud.minDistance = 2f;
                                    aud.maxDistance = 45f;
                                    aud.volume = Mathf.Max(aud.volume, 0.85f);
                                    try { aud.Stop(); aud.Play(); } catch { }
                                }
                                else
                                {
                                    PlaySfxAt(equipClip, go.transform.position, 0.7f);
                                }
                            }));
                        }
                        break;
                    }
                case "asset-playoneshot":
                    {
                        if (args.Length >= 1 && spawnedAssets.TryGetValue(ToInt(args[0], -1), out var go) && go != null)
                        {
                            var aud = go.GetComponentInChildren<AudioSource>();
                            if (aud != null && aud.clip != null) aud.PlayOneShot(aud.clip);
                            else PlaySfxAt(equipClip, go.transform.position, 0.7f);
                        }
                        break;
                    }
                case "asset-stopsound":
                    {
                        if (args.Length >= 1)
                        {
                            int id = ToInt(args[0], -1);
                            string childPath = args.Length >= 2 ? (args[1]?.ToString() ?? "") : "";
                            StartCoroutine(ModifySpawnedAssetCoroutine(id, go =>
                            {
                                if (string.IsNullOrEmpty(childPath))
                                {
                                    foreach (var a in go.GetComponentsInChildren<AudioSource>(true))
                                        if (a != null) a.Stop();
                                    return;
                                }
                                var aud = FindChildAudioSource(go, childPath);
                                if (aud != null)
                                {
                                    aud.Stop();
                                    return;
                                }
                                foreach (var a in go.GetComponentsInChildren<AudioSource>(true))
                                {
                                    if (a == null) continue;
                                    if ((a.gameObject.name != null && a.gameObject.name.IndexOf(childPath, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                        (a.clip != null && a.clip.name != null && a.clip.name.IndexOf(childPath, StringComparison.OrdinalIgnoreCase) >= 0))
                                    {
                                        a.Stop();
                                    }
                                }
                            }));
                        }
                        break;
                    }
                case "sword-slash":
                case "hammer-slam":
                case "jetpack":
                    break;
                case "holotext":
                    {
                        string text = args.Length > 0 && args[0] != null ? args[0].ToString() : "";
                        bool onBots = args.Length > 1 && ToBool(args[1], false);
                        SetHoloBannerForActor(senderActor, text, onBots);
                        break;
                    }
                case "beacon":
                    {
                        Vector3 bPos = Vector3.zero;
                        string bLabel = "Admin";
                        if (args.Length >= 4)
                        {
                            bPos = new Vector3(ToFloat(args[0], 0f), ToFloat(args[1], 0f), ToFloat(args[2], 0f));
                            if (args[3] != null) bLabel = args[3].ToString();
                        }
                        else if (args.Length >= 1 && TryToVec3(args[0], out var bp))
                        {
                            bPos = bp;
                            if (args.Length >= 2 && args[1] != null) bLabel = args[1].ToString();
                        }
                        SpawnBeaconLocal(bPos, bLabel);
                        break;
                    }
                case "beacon_clear":
                    ClearBeaconsLocal();
                    break;
                case "holdablefx":
                    {
                        float sc = Mathf.Clamp(args.Length > 0 ? ToFloat(args[0], 1f) : 1f, 0.25f, 3.5f);
                        int sp = Mathf.Clamp(args.Length > 1 ? ToInt(args[1], 0) : 0, 0, 3);
                        adminHoldableFx[senderActor] = (sc, sp);
                        break;
                    }
                case "fireworks":
                    {
                        bool fwStart = args.Length > 0 && string.Equals(args[0]?.ToString(), "start", StringComparison.OrdinalIgnoreCase);
                        int fwInten = Mathf.Clamp(args.Length > 1 ? ToInt(args[1], 2) : 2, 1, 3);
                        SetFireworksLocal(fwStart, fwInten);
                        break;
                    }
                case "badge-icon":
                    {
                        int iconIdx = Mathf.Clamp(args.Length > 0 ? ToInt(args[0], 0) : 0, 0, AdminBadgeIconPaths.Length - 1);
                        remoteAdminBadgeIndices[senderActor] = iconIdx;
                        EnsureBadgeIconLoaded(AdminBadgeIconPaths[iconIdx]);
                        break;
                    }
                case "portal-set":
                    {
                        if (args.Length >= 3 && TryToVec3(args[1], out Vector3 pPos) && TryToVec3(args[2], out Vector3 pNorm))
                            SetPortalLocal(ToBool(args[0], false), pPos, pNorm);
                        break;
                    }
                case "portal-clear":
                    {
                        ClearPortalsLocal();
                        break;
                    }
                case "cheem-audio":
                    {
                        string rel = args.Length > 0 && args[0] != null ? args[0].ToString() : "";
                        if (!string.IsNullOrWhiteSpace(rel))
                        {
                            StopAdminAudioLocal();
                            adminAudioCo = StartCoroutine(PlayCheemAudioCoroutine(rel));
                        }
                        break;
                    }
                case "cheem-audio-stop":
                    {
                        StopAdminAudioLocal();
                        break;
                    }
                case "cheem-video":
                    {
                        string rel = args.Length > 0 && args[0] != null ? args[0].ToString() : "";
                        Vector3 pos = args.Length > 1 && TryToVec3(args[1], out var vp) ? vp : Vector3.zero;
                        Quaternion rot = args.Length > 2 && TryToQuat(args[2], out var vr) ? vr : Quaternion.identity;
                        if (!string.IsNullOrWhiteSpace(rel))
                        {
                            ClearAdminVideoLocal();
                            adminVideoCo = StartCoroutine(PlayCheemVideoCoroutine(rel, pos, rot));
                        }
                        break;
                    }
                case "cheem-video-stop":
                    {
                        ClearAdminVideoLocal();
                        break;
                    }
                case "shake":
                    {
                        float strength = args.Length > 0 ? ToFloat(args[0], 0.35f) : 0.35f;
                        float dur = args.Length > 1 ? ToFloat(args[1], 1.2f) : 1.2f;
                        bool doVel = args.Length > 2 && ToBool(args[2], false);
                        if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
                        shakeCoroutine = StartCoroutine(ScreenShakeCoroutine(Mathf.Clamp(strength, 0.05f, 2.5f), Mathf.Clamp(dur, 0.1f, 8f), doVel));
                        break;
                    }
                case "setmaterial":
                    {
                        int targetActor = args.Length >= 2 ? ToInt(args[0], senderActor) : senderActor;
                        int matIdx = args.Length >= 2 ? ToInt(args[1], 0) : (args.Length > 0 ? ToInt(args[0], 0) : 0);
                        try
                        {
                            if (args.Length >= 2)
                            {
                                VRRig targetRig = FindRigByActor(targetActor);
                                if (targetRig != null) targetRig.ChangeMaterialLocal(matIdx);
                            }
                            else
                            {
                                if (VRRig.LocalRig != null)
                                    VRRig.LocalRig.ChangeMaterialLocal(matIdx);
                                foreach (var r in VRRigCache.ActiveRigs)
                                {
                                    if (r == null || r == VRRig.LocalRig) continue;
                                    if (r.Creator != null && r.Creator.ActorNumber == senderActor)
                                        r.ChangeMaterialLocal(matIdx);
                                }
                            }
                        }
                        catch { }
                        break;
                    }
                case "spatial":
                    {
                        bool spOn = args.Length > 0 && ToBool(args[0], false);
                        try
                        {
                            var rig = FindRigByActor(senderActor);
                            if (rig != null && rig.voiceAudio != null)
                            {
                                rig.voiceAudio.spatialBlend = spOn ? 1f : 0.9f;
                                rig.voiceAudio.maxDistance = spOn ? float.MaxValue : 500f;
                            }
                        }
                        catch { }
                        break;
                    }
                case "map":
                    {
                        string mapName = args.Length > 0 && args[0] != null ? args[0].ToString() : "Stump";
                        for (int mi = 0; mi < AdminMapNames.Length; mi++)
                        {
                            if (string.Equals(AdminMapNames[mi], mapName, StringComparison.OrdinalIgnoreCase))
                            {
                                if (GTPlayer.Instance != null)
                                    GTPlayer.Instance.TeleportTo(AdminMapCoords[mi], GTPlayer.Instance.transform.rotation, true);
                                break;
                            }
                        }
                        break;
                    }
                case "juicewrld-event":
                    {
                        string act = args.Length > 0 && args[0] != null ? args[0].ToString() : "stop";
                        if (jwEvent == null)
                            jwEvent = JuiceWrldConsoleEvent.EnsureInitialized(MenuPaths.GetHiddenAssetsFolder(cacheBaseDir, "events"));
                        if (string.Equals(act, "start", StringComparison.OrdinalIgnoreCase))
                        {
                            StopRepoLiveEventLocal();
                            bool hw = args.Length > 1 ? ToBool(args[1], true) : true;
                            bool pw = args.Length > 2 ? ToBool(args[2], true) : true;
                            bool lg = args.Length > 3 ? ToBool(args[3], true) : true;
                            float vol = args.Length > 4 ? ToFloat(args[4], 0.9f) : 0.9f;
                            float dist = args.Length > 5 ? ToFloat(args[5], 52f) : 52f;
                            float sc = args.Length > 6 ? ToFloat(args[6], 22f) : 22f;
                            lastJwHideWorld = hw; lastJwPlayerWings = pw; lastJwLogo = lg;
                            lastJwVol = vol; lastJwDist = dist; lastJwScale = sc;
                            jwEvent.StartEvent(hw, pw, lg, vol, dist, sc);
                            ShowToast("Juice WRLD Live Event STARTED!");
                        }
                        else
                        {
                            jwEvent.StopEvent();
                            ShowToast("Juice WRLD Live Event ended.");
                        }
                        break;
                    }
                case "live-event":
                    {
                        string act = args.Length > 0 && args[0] != null ? args[0].ToString() : "stop";
                        if (string.Equals(act, "stop", StringComparison.OrdinalIgnoreCase))
                        {
                            StopRepoLiveEventLocal();
                            ShowToast("Live event stopped.");
                        }
                        else if (string.Equals(act, "concert-song", StringComparison.OrdinalIgnoreCase))
                        {
                            int sIdx = Mathf.Clamp(args.Length > 1 ? ToInt(args[1], 0) : 0, 0, ConcertSongFiles.Length - 1);
                            SelectedConcertSongIndex = sIdx;
                            SwitchConcertSongLocal(sIdx);
                        }
                        else if (string.Equals(act, "start", StringComparison.OrdinalIgnoreCase))
                        {
                            string evId = args.Length > 1 && args[1] != null ? args[1].ToString() : "travis";
                            ResolveCanonicalEventTransform(evId, out Vector3 canonPos, out Quaternion canonRot, out Vector3 canonScale);
                            Vector3 pos = args.Length > 2 && TryToVec3(args[2], out var ep) ? ep : canonPos;
                            Quaternion rot = args.Length > 3 && TryToQuat(args[3], out var er) ? er : canonRot;
                            int extraIdx = args.Length > 4 ? ToInt(args[4], SelectedConcertSongIndex) : SelectedConcertSongIndex;
                            Vector3 scale = args.Length > 5 && TryToVec3(args[5], out var es) ? es : canonScale;
                            StartRepoLiveEventLocal(evId, pos, rot, scale, extraIdx);
                        }
                        break;
                    }
                case "video-ctrl":
                    {
                        HandleVideoCtrlCommand(args);
                        break;
                    }
                case "christmas-tree":
                    {
                        string act = args.Length > 0 && args[0] != null ? args[0].ToString() : "stop";
                        if (string.Equals(act, "stop", StringComparison.OrdinalIgnoreCase))
                            StopChristmasTreeLocal();
                        else if (string.Equals(act, "start", StringComparison.OrdinalIgnoreCase))
                        {
                            Vector3 pos = args.Length > 1 && TryToVec3(args[1], out var cp) ? cp : Vector3.zero;
                            Quaternion rot = args.Length > 2 && TryToQuat(args[2], out var cr) ? cr : Quaternion.identity;
                            SpawnChristmasTreeLocal(pos, rot);
                        }
                        break;
                    }
                case "playermodel":
                    {
                        if (IsAdmin(senderUserId) && args.Length >= 3)
                        {
                            int targetActor = ToInt(args[0], -1);
                            string modelId = args[1]?.ToString() ?? "";
                            bool enabled = ToBool(args[2], false);
                            ApplyNetworkPlayerModelLocal(targetActor, modelId, enabled);
                        }
                        break;
                    }
            }
        }

        // Admin Helper Actions

        public bool DualConsoleCompatEnabled
        {
            get => ExternalConsoleBridge.DualLegacyCompatEnabled;
            set
            {
                ExternalConsoleBridge.DualLegacyCompatEnabled = value;
                BuiltInConsoleULoader.EnableLegacyTenant = value;
            }
        }

        public string GetExternalConsoleStatus() => ExternalConsoleBridge.GetBridgeStatusLine();

        public string GetDetailedExternalConsoleStatus() => ExternalConsoleBridge.GetDetailedConsoleLinksSummary();

        public void BeginLegacyConsoleULinkFromMenu()
        {
            ExternalConsoleBridge.EnsureConsoleUStarted();
            if (!ExternalConsoleBridge.IsConsoleULoaded)
            {
                ShowToast("ConsoleU headless loader unavailable.", 3.5f);
                return;
            }
            ExternalConsoleBridge.TryBeginLegacyConsoleULink(out string detail);
            ShowToast(detail, 4.0f);
        }

        public void BeginConsoleULinkFromMenu()
        {
            ExternalConsoleBridge.EnsureConsoleUStarted();
            if (!ExternalConsoleBridge.IsConsoleULoaded)
            {
                ShowToast("ConsoleU headless loader unavailable.", 3.5f);
                return;
            }
            ExternalConsoleBridge.TryBeginConsoleULink(out string detail);
            ShowToast(detail, 4.0f);
        }

        public void FindMenuUsersNow()
        {
            beaconUntil = Time.realtimeSinceStartup + 6f;
            ExecuteCommand("isusing", ReceiverGroup.Others);
            ExternalConsoleBridge.RequestUsers();
            ShowToast("Scanning lobby for YellowBotMenu & Console 68 users...");
        }

        public void TriggerScreenShake(float intensity = 0.45f, float duration = 1.4f, bool shakeVel = false)
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("shake", ReceiverGroup.All, intensity, duration, shakeVel);
            FlushOutgoing();
            ShowToast("Triggered screen shake (menu users)");
        }

        public void SetUsersMaterial(int matIdx)
        {
            if (!IsLocalAdmin) return;
            AdminMaterialIndex = Mathf.Clamp(matIdx, 0, AdminMaterialLabels.Length - 1);
            ExecuteCommand("setmaterial", ReceiverGroup.All, AdminMaterialIndex);
            FlushOutgoing();
            ShowToast($"Set material: {AdminMaterialLabels[AdminMaterialIndex]}");
        }

        public void ToggleSpatialVoice()
        {
            if (!IsLocalAdmin) return;
            AdminGlobalSpatialVoice = !AdminGlobalSpatialVoice;
            ExecuteCommand("spatial", ReceiverGroup.All, AdminGlobalSpatialVoice);
            ShowToast(AdminGlobalSpatialVoice ? "Spatial Voice: GLOBAL (Infinite)" : "Spatial Voice: Normal");
        }

        public void TeleportUsersToMap(int mapIdx)
        {
            if (!IsLocalAdmin) return;
            int idx = Mathf.Clamp(mapIdx, 0, AdminMapNames.Length - 1);
            ExecuteCommand("map", ReceiverGroup.All, AdminMapNames[idx]);
            ShowToast($"Teleporting menu users to {AdminMapNames[idx]}");
        }

        public void StartJuiceWrldEvent()
        {
            if (!IsLocalAdmin) return;
            if (jwEvent == null) jwEvent = JuiceWrldConsoleEvent.EnsureInitialized(MenuPaths.GetHiddenAssetsFolder(cacheBaseDir, "events"));
            ExecuteCommand("juicewrld-event", ReceiverGroup.All, "start", JwHideWorld, JwPlayerWings, JwLowGravity, JwVolume, JwStageDistance, JwScale);
        }

        public void StopJuiceWrldEvent()
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("juicewrld-event", ReceiverGroup.All, "stop");
        }

        private Vector3 GetDefaultEventAnchor(out Quaternion rot, float distanceAhead = 14f)
        {
            Transform head = GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform;
            if (head == null)
            {
                rot = Quaternion.identity;
                return Vector3.zero;
            }
            Vector3 fwd = head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 origin = head.position + fwd * distanceAhead;
            float y = head.position.y - 1.2f;
            if (Physics.Raycast(new Vector3(origin.x, head.position.y + 8f, origin.z), Vector3.down, out RaycastHit gh, 60f))
                y = gh.point.y;
            // Face the admin / players
            rot = Quaternion.LookRotation(-fwd, Vector3.up);
            return new Vector3(origin.x, y, origin.z);
        }

        private static bool IsPlayerNearPos(Vector3 target, float maxDist)
        {
            Transform head = GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform;
            Vector3 p = head != null ? head.position : (VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : Vector3.zero);
            return (p - target).sqrMagnitude <= maxDist * maxDist;
        }

        private static bool IsForestActive()
        {
            try
            {
                var forest = GameObject.Find("Environment Objects/LocalObjects_Prefab/Forest");
                if (forest != null && forest.activeInHierarchy) return true;
            }
            catch { }
            return IsPlayerNearPos(new Vector3(-64f, 6f, -66f), 110f);
        }

        private void ResolveCanonicalEventTransform(string eventId, out Vector3 pos, out Quaternion rot, out Vector3 scale)
        {
            string id = (eventId ?? "").Trim().ToLowerInvariant();
            bool inForest = IsForestActive();
            switch (id)
            {
                case "travis":
                case "travisv2":
                case "endertravis":
                    scale = Vector3.one * 0.38f;
                    if (inForest) { pos = new Vector3(-70f, 2f, -52f); rot = Quaternion.identity; }
                    else { pos = GetDefaultEventAnchor(out rot, 18f); }
                    break;
                case "minitravis":
                    scale = Vector3.one;
                    pos = GetDefaultEventAnchor(out rot, 6.5f);
                    break;
                case "concert":
                    if (inForest)
                    {
                        pos = new Vector3(-27f, 2.4f, -49.9f);
                        rot = Quaternion.Euler(0f, 250f, 0f);
                        scale = new Vector3(0.5f, 0.5f, 0.5f);
                    }
                    else if (IsPlayerNearPos(new Vector3(-28.4873f, 15.5272f, -117.8634f), 130f))
                    {
                        pos = new Vector3(-28.4873f, 15.5272f, -117.8634f);
                        rot = Quaternion.Euler(0f, 300f, 0f);
                        scale = new Vector3(0.8f, 0.8f, 0.8f);
                    }
                    else
                    {
                        pos = GetDefaultEventAnchor(out rot, 22f);
                        scale = new Vector3(0.5f, 0.5f, 0.5f);
                    }
                    break;
                case "donationnuke":
                    scale = Vector3.one;
                    if (inForest) { pos = new Vector3(-64.16f, 2.99f, -82.07f); rot = Quaternion.identity; }
                    else { pos = GetDefaultEventAnchor(out rot, 8f); }
                    break;
                case "carti":
                case "shrek":
                    scale = Vector3.one * 5f;
                    if (inForest) { pos = new Vector3(-76f, 1.7f, -80f); rot = Quaternion.Euler(0f, 40f, 0f); }
                    else { pos = GetDefaultEventAnchor(out rot, 10f); }
                    break;
                case "tv_sofa":
                    scale = Vector3.one;
                    if (inForest) { pos = new Vector3(-57.1f, 5.6f, -37f); rot = Quaternion.Euler(270f, 0f, 0f); }
                    else { pos = GetDefaultEventAnchor(out rot, 8f); }
                    break;
                default:
                    scale = Vector3.one;
                    pos = GetDefaultEventAnchor(out rot, 12f);
                    break;
            }
        }

        private static void ResolveLiveEventBundleAndAsset(string eventId, out string bundleName, out string assetName)
        {
            switch ((eventId ?? "").Trim().ToLowerInvariant())
            {
                case "travis": bundleName = "travis"; assetName = "TravisScott"; break;
                case "minitravis": bundleName = "minitravis"; assetName = "TravisScott"; break;
                case "travisv2": bundleName = "travisv2"; assetName = "TravisScott"; break;
                case "endertravis": bundleName = "endertravis"; assetName = "TravisScott"; break;
                case "concert": bundleName = "concert"; assetName = "concert"; break;
                case "fnafchase": bundleName = "fnafchase"; assetName = "bundleparent"; break;
                case "brainrotparty": bundleName = "brainrotparty"; assetName = "bundleparent"; break;
                case "donationnuke": bundleName = "donationnuke"; assetName = "plsdonatenuke"; break;
                case "dbz": bundleName = "dbz"; assetName = "ssgodss"; break;
                case "ev_ann": bundleName = "events"; assetName = "ann"; break;
                case "ev_bubblegum": bundleName = "events"; assetName = "bubblegum"; break;
                case "ev_disco": bundleName = "events"; assetName = "disco"; break;
                case "ev_error": bundleName = "events"; assetName = "error"; break;
                case "ev_mustard": bundleName = "events"; assetName = "mustard"; break;
                case "ev_overseer": bundleName = "events"; assetName = "overseer"; break;
                case "ev_perple": bundleName = "events"; assetName = "perple"; break;
                case "carti": bundleName = "consolehamburburassets"; assetName = "carti"; break;
                case "shrek": bundleName = "consolehamburburassets"; assetName = "shrek"; break;
                case "tv_sofa": bundleName = "consolehamburburassets"; assetName = "TV"; break;
                default: bundleName = (eventId ?? "").Trim(); assetName = bundleName; break;
            }
        }

        private void BroadcastStandardLiveEventAsset(string bundleName, string assetName, Vector3 pos, Quaternion rot, Vector3 scale, int targetActor = -1)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom || string.IsNullOrEmpty(bundleName)) return;
            try
            {
                string exactAsset = NormalizeCrossMenuAssetName(bundleName, assetName);
                object bridgeTarget = targetActor > 0 ? (object)targetActor : ReceiverGroup.Others;
                var opts = targetActor > 0
                    ? new RaiseEventOptions { TargetActors = new[] { targetActor } }
                    : new RaiseEventOptions { Receivers = ReceiverGroup.Others };

                object[] destroyArgs = { LiveEventStdAssetId };
                object[] spawnArgs = { bundleName, exactAsset, LiveEventStdAssetId };
                object[] posArgs = { LiveEventStdAssetId, pos };
                object[] rotArgs = { LiveEventStdAssetId, rot };
                object[] scArgs = { LiveEventStdAssetId, scale };

                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                {
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-destroy", destroyArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-spawn", spawnArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setposition", posArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setrotation", rotArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setscale", scArgs), opts);
                }

                ExternalConsoleBridge.ForwardCommand("asset-destroy", bridgeTarget, destroyArgs);
                ExternalConsoleBridge.ForwardCommand("asset-spawn", bridgeTarget, spawnArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setposition", bridgeTarget, posArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setrotation", bridgeTarget, rotArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setscale", bridgeTarget, scArgs);
                FlushOutgoing();
            }
            catch { }
        }

        private void DestroyStandardLiveEventAsset(int targetActor = -1)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            try
            {
                object bridgeTarget = targetActor > 0 ? (object)targetActor : ReceiverGroup.Others;
                var opts = targetActor > 0
                    ? new RaiseEventOptions { TargetActors = new[] { targetActor } }
                    : new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                object[] destroyArgs = { LiveEventStdAssetId };
                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-destroy", destroyArgs), opts);
                ExternalConsoleBridge.ForwardCommand("asset-destroy", bridgeTarget, destroyArgs);
                FlushOutgoing();
            }
            catch { }
        }

        private void BroadcastStandardConcertSong(int songIdx, int targetActor = -1)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            try
            {
                string clip = ConcertSongFiles[Mathf.Clamp(songIdx, 0, ConcertSongFiles.Length - 1)];
                object bridgeTarget = targetActor > 0 ? (object)targetActor : ReceiverGroup.Others;
                var opts = targetActor > 0
                    ? new RaiseEventOptions { TargetActors = new[] { targetActor } }
                    : new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                object[] sfxArgs = BuildAssetPlaySoundArgs(LiveEventStdAssetId, "audio", clip);
                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-playsound", sfxArgs), opts);
                ExternalConsoleBridge.ForwardCommand("asset-playsound", bridgeTarget, sfxArgs);
                FlushOutgoing();
            }
            catch { }
        }

        private void BroadcastStandardVideoPlayer(string videoUrl, Vector3 pos, Quaternion rot)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom || string.IsNullOrEmpty(videoUrl)) return;
            try
            {
                var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                object[] destroyArgs = { AdminVideoStdAssetId };
                object[] spawnArgs = { "console.main1", "VideoPlayer", AdminVideoStdAssetId };
                object[] noColArgs = { AdminVideoStdAssetId };
                object[] posArgs = { AdminVideoStdAssetId, pos };
                object[] rotArgs = { AdminVideoStdAssetId, rot };
                object[] scArgs = { AdminVideoStdAssetId, new Vector3(0.18f, 0.18f, 0.18f) };
                object[] vidArgs = { AdminVideoStdAssetId, "Video", videoUrl };

                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                {
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-destroy", destroyArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-spawn", spawnArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-destroycolliders", noColArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setposition", posArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setrotation", rotArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setscale", scArgs), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-setvideo", vidArgs), opts);
                }
                ExternalConsoleBridge.ForwardCommand("asset-destroy", ReceiverGroup.Others, destroyArgs);
                ExternalConsoleBridge.ForwardCommand("asset-spawn", ReceiverGroup.Others, spawnArgs);
                ExternalConsoleBridge.ForwardCommand("asset-destroycolliders", ReceiverGroup.Others, noColArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setposition", ReceiverGroup.Others, posArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setrotation", ReceiverGroup.Others, rotArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setscale", ReceiverGroup.Others, scArgs);
                ExternalConsoleBridge.ForwardCommand("asset-setvideo", ReceiverGroup.Others, vidArgs);
                FlushOutgoing();
            }
            catch { }
        }

        private void DestroyStandardVideoPlayer()
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            try
            {
                var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                object[] destroyArgs = { AdminVideoStdAssetId };
                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-destroy", destroyArgs), opts);
                ExternalConsoleBridge.ForwardCommand("asset-destroy", ReceiverGroup.Others, destroyArgs);
                FlushOutgoing();
            }
            catch { }
        }

        public void StartTravisScottEvent(int variantIndex = -1)
        {
            if (!IsLocalAdmin) return;
            if (variantIndex >= 0)
                SelectedTravisVariantIndex = Mathf.Clamp(variantIndex, 0, TravisVariantBundleNames.Length - 1);
            string bn = TravisVariantBundleNames[Mathf.Clamp(SelectedTravisVariantIndex, 0, TravisVariantBundleNames.Length - 1)];
            if (string.Equals(bn, "minitravis", StringComparison.OrdinalIgnoreCase))
            {
                if (IsJuiceWrldRunning) StopJuiceWrldEvent();
                if (!string.IsNullOrEmpty(activeLiveEventId))
                {
                    StopRepoLiveEventLocal();
                    ExecuteCommand("live-event", ReceiverGroup.All, "stop");
                    DestroyStandardLiveEventAsset();
                }
                int miniIdx = Array.FindIndex(AdminItemBundleNames, s => string.Equals(s, "minitravis:travisscott", StringComparison.OrdinalIgnoreCase));
                if (miniIdx >= 0)
                {
                    miniTravisHandEventActive = true;
                    EquipAdminHandItem(miniIdx, leftHand: false);
                    ShowToast("Mini Travis equipped in Right Hand.");
                }
                return;
            }
            if (miniTravisHandEventActive)
            {
                miniTravisHandEventActive = false;
                if (EquippedAdminItemIndex > 0 && EquippedAdminItemIndex < AdminItemBundleNames.Length &&
                    string.Equals(AdminItemBundleNames[EquippedAdminItemIndex], "minitravis:travisscott", StringComparison.OrdinalIgnoreCase))
                    EquipAdminHandItem(0, AdminItemLeftHand);
            }
            ResolveCanonicalEventTransform(bn, out Vector3 pos, out Quaternion rot, out Vector3 scale);
            if (IsJuiceWrldRunning) StopJuiceWrldEvent();
            ExecuteCommand("live-event", ReceiverGroup.All, "start", bn, pos, rot, 0, scale);
            BroadcastStandardLiveEventAsset(bn, "TravisScott", pos, rot, scale);
            FlushOutgoing();
        }

        public void StartConcertEvent(int songIndex = -1)
        {
            if (!IsLocalAdmin) return;
            if (songIndex >= 0)
                SelectedConcertSongIndex = Mathf.Clamp(songIndex, 0, ConcertSongFiles.Length - 1);
            ResolveCanonicalEventTransform("concert", out Vector3 pos, out Quaternion rot, out Vector3 scale);
            if (IsJuiceWrldRunning) StopJuiceWrldEvent();
            ExecuteCommand("live-event", ReceiverGroup.All, "start", "concert", pos, rot, SelectedConcertSongIndex, scale);
            BroadcastStandardLiveEventAsset("concert", "concert", pos, rot, scale);
            BroadcastStandardConcertSong(SelectedConcertSongIndex);
            FlushOutgoing();
        }

        public void SelectConcertSong(int songIndex)
        {
            if (!IsLocalAdmin) return;
            SelectedConcertSongIndex = Mathf.Clamp(songIndex, 0, ConcertSongFiles.Length - 1);
            if (IsConcertEventRunning)
            {
                ExecuteCommand("live-event", ReceiverGroup.All, "concert-song", SelectedConcertSongIndex);
                BroadcastStandardConcertSong(SelectedConcertSongIndex);
            }
            else
                ShowToast($"Concert song queued: {ConcertSongLabels[SelectedConcertSongIndex]}", 2.0f);
        }

        public void StartRepoLiveEvent(int eventIndex = -1)
        {
            if (!IsLocalAdmin) return;
            if (eventIndex >= 0)
                SelectedRepoEventIndex = Mathf.Clamp(eventIndex, 0, RepoEventIds.Length - 1);
            string evId = RepoEventIds[Mathf.Clamp(SelectedRepoEventIndex, 0, RepoEventIds.Length - 1)];
            ResolveCanonicalEventTransform(evId, out Vector3 pos, out Quaternion rot, out Vector3 scale);
            if (IsJuiceWrldRunning) StopJuiceWrldEvent();
            ExecuteCommand("live-event", ReceiverGroup.All, "start", evId, pos, rot, 0, scale);
            ResolveLiveEventBundleAndAsset(evId, out string evBn, out string evAsset);
            BroadcastStandardLiveEventAsset(evBn, evAsset, pos, rot, scale);
            FlushOutgoing();
        }

        public void RunLobbyDirectorPreset(int idx, Action<int> setBotMode = null, Action<bool> setTagAura = null)
        {
            if (!IsLocalAdmin) return;
            switch (idx)
            {
                case 0: // Night Concert
                    ExecuteCommand("time", ReceiverGroup.All, 0);
                    ExecuteCommand("setfog", ReceiverGroup.All, 0.95f, 0.78f, 0.18f, 6f, 42f);
                    StartConcertEvent(SelectedConcertSongIndex);
                    setBotMode?.Invoke(94);
                    ShowAdminAnnouncement("Night Concert", "Stage lights active in the lobby", PhotonNetwork.LocalPlayer?.NickName ?? "Admin", false, 5.5f);
                    break;
                case 1: // Haunted Forest
                    ExecuteCommand("time", ReceiverGroup.All, 0);
                    ExecuteCommand("setfog", ReceiverGroup.All, 0.06f, 0.06f, 0.10f, 3f, 20f);
                    ExecuteCommand("weather", ReceiverGroup.All, true);
                    setBotMode?.Invoke(97);
                    ShowAdminAnnouncement("Haunted Forest", "Ghost event sequence started", PhotonNetwork.LocalPlayer?.NickName ?? "Admin", false, 5.5f);
                    break;
                case 2: // Tag Arena
                    ExecuteCommand("time", ReceiverGroup.All, 3);
                    ExecuteCommand("resetfog", ReceiverGroup.All);
                    ExecuteCommand("weather", ReceiverGroup.All, false);
                    setTagAura?.Invoke(true);
                    ShowAdminAnnouncement("Tag Arena", "Arena lighting reset and tag aura enabled", PhotonNetwork.LocalPlayer?.NickName ?? "Admin", false, 5.0f);
                    break;
                default: // Reset World
                    ExecuteCommand("weather", ReceiverGroup.All, false);
                    ExecuteCommand("resetfog", ReceiverGroup.All);
                    ExecuteCommand("time", ReceiverGroup.All, 3);
                    StopAllLiveEvents();
                    ShowToast("World reset to clear daytime");
                    break;
            }
        }

        public void StopAllLiveEvents()
        {
            if (!IsLocalAdmin) return;
            if (jwEvent != null) jwEvent.StopEvent();
            StopRepoLiveEventLocal();
            StopChristmasTreeLocal();
            ExecuteCommand("juicewrld-event", ReceiverGroup.All, "stop");
            ExecuteCommand("live-event", ReceiverGroup.All, "stop");
            ExecuteCommand("christmas-tree", ReceiverGroup.All, "stop");
            DestroyStandardLiveEventAsset();
            bool holdingMiniTravis = EquippedAdminItemIndex > 0 && EquippedAdminItemIndex < AdminItemBundleNames.Length &&
                string.Equals(AdminItemBundleNames[EquippedAdminItemIndex], "minitravis:travisscott", StringComparison.OrdinalIgnoreCase);
            if (miniTravisHandEventActive || holdingMiniTravis)
            {
                miniTravisHandEventActive = false;
                if (holdingMiniTravis)
                    EquipAdminHandItem(0, AdminItemLeftHand);
                else
                    EmitMiniTravisStopSound();
            }
            ShowToast("Stopped all live events.");
        }

        private void StopRepoLiveEventLocal()
        {
            if (donationNukeAutoStopCo != null)
            {
                try { StopCoroutine(donationNukeAutoStopCo); } catch { }
                donationNukeAutoStopCo = null;
            }
            if (activeLiveEventCo != null)
            {
                try { StopCoroutine(activeLiveEventCo); } catch { }
                activeLiveEventCo = null;
            }
            if (activeLiveEventAudio != null)
            {
                try { activeLiveEventAudio.Stop(); } catch { }
                activeLiveEventAudio = null;
            }
            if (activeLiveEventRoot != null)
            {
                StopAndMuteHierarchyAudio(activeLiveEventRoot);
                Destroy(activeLiveEventRoot);
                activeLiveEventRoot = null;
            }
            activeLiveEventId = "";
            activeLiveEventBundle = "";
        }

        private void StartRepoLiveEventLocal(string eventId, Vector3 pos, Quaternion rot, Vector3 scale, int songIdx)
        {
            StopRepoLiveEventLocal();
            activeLiveEventId = eventId ?? "travis";
            lastLiveEventPos = pos;
            lastLiveEventRot = rot;
            lastLiveEventScale = scale;
            lastLiveEventSongIdx = songIdx;
            activeLiveEventCo = StartCoroutine(SpawnLiveEventCoroutine(activeLiveEventId, pos, rot, scale, songIdx));
        }

        private void SwitchConcertSongLocal(int songIdx)
        {
            if (!IsConcertEventRunning || activeLiveEventRoot == null) return;
            songIdx = Mathf.Clamp(songIdx, 0, ConcertSongFiles.Length - 1);
            AudioClip clip = FindBundleAudioClip("concert", ConcertSongFiles[songIdx]);
            if (clip == null) return;
            if (activeLiveEventAudio == null)
            {
                var childAud = FindChildAudioSource(activeLiveEventRoot, "audio");
                if (childAud != null)
                {
                    activeLiveEventAudio = childAud;
                }
                else
                {
                    activeLiveEventAudio = activeLiveEventRoot.AddComponent<AudioSource>();
                    activeLiveEventAudio.playOnAwake = false;
                    activeLiveEventAudio.loop = true;
                    activeLiveEventAudio.spatialBlend = 0.15f;
                    activeLiveEventAudio.volume = 0.85f;
                    activeLiveEventAudio.minDistance = 8f;
                    activeLiveEventAudio.maxDistance = 160f;
                }
            }
            activeLiveEventAudio.clip = clip;
            activeLiveEventAudio.Play();
            ShowToast($"Concert: {ConcertSongLabels[songIdx]}", 2.2f);
        }

        private IEnumerator AutoStopLiveEventAfterDelay(GameObject expectedRoot, float delaySeconds)
        {
            yield return new WaitForSecondsRealtime(delaySeconds);
            if (activeLiveEventRoot == expectedRoot && expectedRoot != null)
            {
                StopRepoLiveEventLocal();
            }
            donationNukeAutoStopCo = null;
        }

        private IEnumerator SpawnLiveEventCoroutine(string eventId, Vector3 pos, Quaternion rot, Vector3 scale, int songIdx)
        {
            string bundleName;
            string preferredAsset;
            string preferredAudio = "";
            string fallbackAudioBundle = "";
            string fallbackAudioClip = "";
            string displayTitle = eventId;

            switch ((eventId ?? "").Trim().ToLowerInvariant())
            {
                case "travis":
                    bundleName = "travis"; preferredAsset = "TravisScott"; preferredAudio = "travis.wav"; displayTitle = "Travis Scott Live Event"; break;
                case "minitravis":
                    bundleName = "minitravis"; preferredAsset = "TravisScott"; preferredAudio = "minitravis.ogg"; displayTitle = "Mini Travis Event"; break;
                case "travisv2":
                    bundleName = "travisv2"; preferredAsset = "TravisScott"; fallbackAudioBundle = "travis"; fallbackAudioClip = "travis.wav"; displayTitle = "Travis Scott V2 Event"; break;
                case "endertravis":
                    bundleName = "endertravis"; preferredAsset = "TravisScott"; fallbackAudioBundle = "travis"; fallbackAudioClip = "travis.wav"; displayTitle = "Ender Travis Event"; break;
                case "concert":
                    bundleName = "concert"; preferredAsset = "concert"; preferredAudio = ConcertSongFiles[Mathf.Clamp(songIdx, 0, ConcertSongFiles.Length - 1)]; displayTitle = "Concert Stage Event"; break;
                case "fnafchase":
                    bundleName = "fnafchase"; preferredAsset = "bundleparent"; displayTitle = "FNAF Chase Event"; break;
                case "brainrotparty":
                    bundleName = "brainrotparty"; preferredAsset = "bundleparent"; displayTitle = "Brainrot Party Event"; break;
                case "donationnuke":
                    bundleName = "donationnuke"; preferredAsset = "plsdonatenuke"; preferredAudio = "nukesound"; displayTitle = "Donation Nuke Event"; break;
                case "dbz":
                    bundleName = "dbz"; preferredAsset = "ssgodss"; displayTitle = "DBZ Goku Event"; break;
                case "ev_ann":
                    bundleName = "events"; preferredAsset = "ann"; displayTitle = "Annihilator Event"; break;
                case "ev_bubblegum":
                    bundleName = "events"; preferredAsset = "bubblegum"; displayTitle = "Bubble Gum Event"; break;
                case "ev_disco":
                    bundleName = "events"; preferredAsset = "disco"; displayTitle = "Disco Party Event"; break;
                case "ev_error":
                    bundleName = "events"; preferredAsset = "error"; displayTitle = "Error Chase Event"; break;
                case "ev_mustard":
                    bundleName = "events"; preferredAsset = "mustard"; displayTitle = "Mustard Event"; break;
                case "ev_overseer":
                    bundleName = "events"; preferredAsset = "overseer"; displayTitle = "Overseer Event"; break;
                case "ev_perple":
                    bundleName = "events"; preferredAsset = "perple"; displayTitle = "Perple Event"; break;
                case "carti":
                    bundleName = "consolehamburburassets"; preferredAsset = "carti"; displayTitle = "Twerking Carti Event"; break;
                case "shrek":
                    bundleName = "consolehamburburassets"; preferredAsset = "shrek"; displayTitle = "Shrek Saxophone Event"; break;
                case "tv_sofa":
                    bundleName = "consolehamburburassets"; preferredAsset = "TV"; displayTitle = "Forest TV + Sofa"; break;
                default:
                    bundleName = eventId; preferredAsset = ""; break;
            }

            ShowToast($"Loading {displayTitle}...", 3.5f);
            activeLiveEventBundle = bundleName;

            GameObject prefab = null;
            AssetBundle bundle = null;
            bool done = false;
            EnsureBundleAssetLoaded(bundleName, preferredAsset, (p, b) => { prefab = p; bundle = b; done = true; });
            while (!done) yield return null;

            if (!string.Equals(activeLiveEventId, eventId, StringComparison.OrdinalIgnoreCase))
            {
                activeLiveEventCo = null;
                yield break;
            }

            if (bundle == null)
            {
                ShowToast($"Could not load '{bundleName}' from GitHub repos.", 3.0f);
                activeLiveEventId = "";
                activeLiveEventBundle = "";
                activeLiveEventCo = null;
                yield break;
            }

            var root = new GameObject($"YellowBotMenu_LiveEvent_{eventId}");
            DontDestroyOnLoad(root);
            root.transform.SetPositionAndRotation(pos, rot);
            root.transform.localScale = scale.sqrMagnitude > 0.0001f ? scale : Vector3.one;
            activeLiveEventRoot = root;

            if (prefab != null)
            {
                var inst = Instantiate(prefab, root.transform, false);
                inst.name = $"EventPrefab_{bundleName}";
                FixBrokenShadersOnly(inst);
                AlignAssetLightsAndEffects(inst, scale.sqrMagnitude > 0.0001f ? scale.x : 1f, isLiveEvent: true);

                // Strip rigidbodies/triggers that could knock local player around unexpectedly unless stage mesh colliders
                foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true))
                    if (rb != null) Destroy(rb);

                // Exact Pixelyth concert cleanup: remove stage/Targetphoto
                if (string.Equals(eventId, "concert", StringComparison.OrdinalIgnoreCase))
                {
                    var tp = inst.transform.Find("stage/Targetphoto");
                    if (tp != null) Destroy(tp.gameObject);
                    var stageAud = FindChildAudioSource(inst, "audio");
                    if (stageAud != null) activeLiveEventAudio = stageAud;
                }

                // Exact Pixelyth donationnuke sound & 15s auto-destroy
                if (string.Equals(eventId, "donationnuke", StringComparison.OrdinalIgnoreCase))
                {
                    var ns = FindChildAudioSource(inst, "nuke/nukesound");
                    if (ns != null)
                    {
                        ns.mute = false;
                        ns.spatialBlend = 0.15f;
                        ns.volume = Mathf.Max(ns.volume, 0.92f);
                        try { ns.Play(); activeLiveEventAudio = ns; } catch { }
                    }
                    SpawnLightningStrike(pos);
                    if (shakeCoroutine == null)
                        shakeCoroutine = StartCoroutine(ScreenShakeCoroutine(0.75f, 1.8f, false));
                    donationNukeAutoStopCo = StartCoroutine(AutoStopLiveEventAfterDelay(root, 15f));
                }

                var anims = inst.GetComponentsInChildren<Animator>(true);
                for (int i = 0; i < anims.Length; i++)
                {
                    if (anims[i] == null) continue;
                    anims[i].enabled = true;
                    try { anims[i].Play(0, 0, 0f); } catch { }
                }
                var legAnims = inst.GetComponentsInChildren<Animation>(true);
                for (int i = 0; i < legAnims.Length; i++)
                {
                    if (legAnims[i] == null) continue;
                    legAnims[i].enabled = true;
                    try { legAnims[i].Play(); } catch { }
                }
                var parts = inst.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i] != null) try { parts[i].Play(true); } catch { }
                }
                var auds = inst.GetComponentsInChildren<AudioSource>(true);
                bool anyOwnAudioPlaying = activeLiveEventAudio != null && activeLiveEventAudio.isPlaying;
                for (int i = 0; i < auds.Length; i++)
                {
                    var a = auds[i];
                    if (a == null) continue;
                    a.mute = false;
                    a.spatialBlend = 0.25f;
                    a.minDistance = 6f;
                    a.maxDistance = 150f;
                    a.volume = Mathf.Max(a.volume, 0.85f);
                    if (a.clip != null && !a.isPlaying && !a.playOnAwake)
                    {
                        try { a.Play(); anyOwnAudioPlaying = true; } catch { }
                    }
                    else if (a.isPlaying || (a.clip != null && a.playOnAwake)) anyOwnAudioPlaying = true;
                    if (activeLiveEventAudio == null && a.clip != null) activeLiveEventAudio = a;
                }

                // Special companion prefabs from multi-prefab bundles (DBZ / Events pack / TV + Sofa)
                if (string.Equals(eventId, "tv_sofa", StringComparison.OrdinalIgnoreCase))
                {
                    string sofaPath = SelectRootPrefabPath(bundle, "sofa", "");
                    if (!string.IsNullOrEmpty(sofaPath) && sofaPath.IndexOf("sofa", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var sofaPref = bundle.LoadAsset<GameObject>(sofaPath);
                        if (sofaPref != null)
                        {
                            var sofaInst = Instantiate(sofaPref);
                            sofaInst.name = "EventCompanion_sofa";
                            sofaInst.transform.SetParent(root.transform, true);
                            if (IsForestActive() && Vector3.Distance(pos, new Vector3(-57.1f, 5.6f, -37f)) < 2f)
                            {
                                sofaInst.transform.position = new Vector3(-51.8f, 4.2f, -37.4f);
                                sofaInst.transform.rotation = Quaternion.Euler(270f, 270f, 0f);
                            }
                            else
                            {
                                sofaInst.transform.position = pos + root.transform.up * 4.0f + Vector3.down * 1.4f;
                                sofaInst.transform.rotation = rot * Quaternion.Euler(0f, 0f, 180f);
                            }
                            FixBrokenShadersOnly(sofaInst);
                        }
                    }
                }
                else if (string.Equals(eventId, "dbz", StringComparison.OrdinalIgnoreCase))
                {
                    TryInstantiateCompanion(bundle, "kamashoot", root.transform);
                    TryInstantiateCompanion(bundle, "audio", root.transform);
                }
                else if (string.Equals(eventId, "ev_disco", StringComparison.OrdinalIgnoreCase))
                {
                    TryInstantiateCompanion(bundle, "disco3dsound", root.transform);
                }
                else if (string.Equals(eventId, "ev_error", StringComparison.OrdinalIgnoreCase))
                {
                    TryInstantiateCompanion(bundle, "errorchaseeffects", root.transform);
                }
                else if (string.Equals(eventId, "ev_overseer", StringComparison.OrdinalIgnoreCase))
                {
                    TryInstantiateCompanion(bundle, "overseereffects", root.transform);
                }

                if (!anyOwnAudioPlaying || string.Equals(eventId, "concert", StringComparison.OrdinalIgnoreCase))
                {
                    AudioClip clip = !string.IsNullOrEmpty(preferredAudio) ? FindBundleAudioClip(bundleName, preferredAudio) : null;
                    if (clip == null && !string.Equals(eventId, "concert", StringComparison.OrdinalIgnoreCase))
                    {
                        var allClips = GetBundleAudioClips(bundleName);
                        if (allClips.Length > 0) clip = allClips[0];
                    }
                    if (clip != null)
                    {
                        if (activeLiveEventAudio == null)
                        {
                            var es = root.AddComponent<AudioSource>();
                            es.playOnAwake = false;
                            es.loop = !string.Equals(eventId, "donationnuke", StringComparison.OrdinalIgnoreCase);
                            es.spatialBlend = 0.18f;
                            es.minDistance = 8f;
                            es.maxDistance = 160f;
                            es.volume = 0.85f;
                            activeLiveEventAudio = es;
                        }
                        activeLiveEventAudio.clip = clip;
                        activeLiveEventAudio.Play();
                    }
                }
            }
            else
            {
                // Audio-only fallback bundle (e.g. donationnuke audio-only copy)
                AudioClip clip = !string.IsNullOrEmpty(preferredAudio) ? FindBundleAudioClip(bundleName, preferredAudio) : null;
                if (clip == null)
                {
                    var allClips = GetBundleAudioClips(bundleName);
                    if (allClips.Length > 0) clip = allClips[0];
                }
                if (clip != null)
                {
                    var es = root.AddComponent<AudioSource>();
                    es.playOnAwake = false;
                    es.loop = false;
                    es.spatialBlend = 0.10f;
                    es.volume = 0.92f;
                    es.clip = clip;
                    es.Play();
                    activeLiveEventAudio = es;
                }
                if (string.Equals(eventId, "donationnuke", StringComparison.OrdinalIgnoreCase))
                {
                    SpawnLightningStrike(pos);
                    if (shakeCoroutine == null)
                        shakeCoroutine = StartCoroutine(ScreenShakeCoroutine(0.75f, 1.8f, false));
                    donationNukeAutoStopCo = StartCoroutine(AutoStopLiveEventAfterDelay(root, 15f));
                }
            }

            // Fallback audio bundle (e.g. travisv2 / endertravis reusing travis.wav)
            if (activeLiveEventAudio == null && !string.IsNullOrEmpty(fallbackAudioBundle))
            {
                bool fbDone = false;
                EnsureBundleLoadedAsync(fallbackAudioBundle, _ => fbDone = true);
                while (!fbDone) yield return null;
                if (activeLiveEventRoot == root)
                {
                    AudioClip fbClip = FindBundleAudioClip(fallbackAudioBundle, fallbackAudioClip);
                    if (fbClip != null)
                    {
                        var es = root.AddComponent<AudioSource>();
                        es.playOnAwake = false;
                        es.loop = true;
                        es.spatialBlend = 0.18f;
                        es.minDistance = 8f;
                        es.maxDistance = 160f;
                        es.volume = 0.85f;
                        es.clip = fbClip;
                        es.Play();
                        activeLiveEventAudio = es;
                    }
                }
            }

            ShowToast($"{displayTitle} LIVE!", 2.8f);
            activeLiveEventCo = null;
        }

        private static void TryInstantiateCompanion(AssetBundle bundle, string namePart, Transform parent)
        {
            if (bundle == null || parent == null) return;
            try
            {
                string path = SelectRootPrefabPath(bundle, namePart, "");
                if (string.IsNullOrEmpty(path)) return;
                if (path.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) < 0) return;
                var pref = bundle.LoadAsset<GameObject>(path);
                if (pref != null)
                {
                    var inst = Instantiate(pref, parent, false);
                    FixBrokenShadersOnly(inst);
                }
            }
            catch { }
        }

        private IEnumerator ScreenShakeCoroutine(float intensity, float duration, bool shakeVel)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                try
                {
                    if (GorillaTagger.Instance != null)
                    {
                        float falloff = 1f - Mathf.Clamp01(elapsed / duration);
                        Vector3 rnd = UnityEngine.Random.insideUnitSphere * (intensity * falloff);
                        var rb = GorillaTagger.Instance.rigidbody;
                        if (shakeVel && rb != null)
                            rb.linearVelocity += rnd * 4.5f;
                        GorillaTagger.Instance.StartVibration(true, Mathf.Clamp01(intensity * falloff), 0.05f);
                        GorillaTagger.Instance.StartVibration(false, Mathf.Clamp01(intensity * falloff), 0.05f);
                    }
                }
                catch { }
                yield return null;
            }
            shakeCoroutine = null;
        }

        public void SpawnPlatformAtLocalFeet()
        {
            Vector3 pos = VRRig.LocalRig != null
                ? VRRig.LocalRig.transform.position - Vector3.up * 0.85f
                : (Camera.main != null ? Camera.main.transform.position - Vector3.up * 1.4f : Vector3.zero);
            ExecuteCommand("platf", ReceiverGroup.All, pos);
        }

        private void EmitMiniTravisStopSound()
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            try
            {
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                int assetId = HeldItemStdAssetIdBase + (localActor % 9000);
                var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                object[] stopArgs1 = new object[] { assetId, "Sound" };
                object[] stopArgs2 = new object[] { assetId, "minitravis" };
                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                {
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-stopsound", stopArgs1), opts);
                    RaiseStandardConsoleEvent(BuildStandardPayload("asset-stopsound", stopArgs2), opts);
                }
                ExternalConsoleBridge.ForwardCommand("asset-stopsound", ReceiverGroup.Others, stopArgs1);
                ExternalConsoleBridge.ForwardCommand("asset-stopsound", ReceiverGroup.Others, stopArgs2);
            }
            catch { }
        }

        public void EquipAdminHandItem(int index, bool leftHand)
        {
            if (!IsLocalAdmin) return;
            string prevBn = (EquippedAdminItemIndex >= 0 && EquippedAdminItemIndex < AdminItemBundleNames.Length)
                ? AdminItemBundleNames[EquippedAdminItemIndex]
                : "";
            EquippedAdminItemIndex = Mathf.Clamp(index, 0, AdminItemBundleNames.Length - 1);
            AdminItemLeftHand = leftHand;
            string bn = AdminItemBundleNames[EquippedAdminItemIndex];
            bool wasMiniTravis = string.Equals(prevBn, "minitravis:travisscott", StringComparison.OrdinalIgnoreCase);
            bool isMiniTravisNow = string.Equals(bn, "minitravis:travisscott", StringComparison.OrdinalIgnoreCase);
            if (wasMiniTravis && !isMiniTravisNow)
            {
                miniTravisHandEventActive = false;
                EmitMiniTravisStopSound();
            }
            ExecuteCommand("item-equip", ReceiverGroup.All, bn, leftHand);
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            bool isEquip = EquippedAdminItemIndex > 0 && !string.IsNullOrEmpty(bn) && !string.Equals(bn, "none", StringComparison.OrdinalIgnoreCase);
            BroadcastStandardHeldAsset(HeldItemStdAssetIdBase + (localActor % 9000), bn, leftHand, isEquip);
        }

        private static readonly HashSet<string> NonHandheldFxHoldables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wings", "super-crown", "aura", "domain", "novadomain", "cosmetics", "cosmetics2",
            "flasheffects", "flamething", "beam", "namelesslaser", "purpleshoot", "blackstar",
            "bloodstar", "endportalstar", "errorstar", "star_win", "starpe", "starglitcher",
            "effects", "blue", "red", "purple", "ra", "raa", "raaa", "raaaa", "ravyravy",
            "nameless", "novaindihcatah", "saoplayericon", "brite", "crosser", "ccc", "colii",
            "fullysetcoli", "overkillcharge"
        };

        private static bool TryComputeLocalMeshBounds(GameObject inst, Transform handTf, out Vector3 minL, out Vector3 maxL)
        {
            minL = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            maxL = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            bool found = false;
            if (inst == null || handTf == null) return false;

            var mfs = inst.GetComponentsInChildren<MeshFilter>(false);
            for (int i = 0; i < mfs.Length; i++)
            {
                var mf = mfs[i];
                if (mf == null || mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                AccumulateLocalBounds(mf.transform, mf.sharedMesh.bounds, handTf, ref minL, ref maxL, ref found);
            }

            var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            for (int i = 0; i < smrs.Length; i++)
            {
                var smr = smrs[i];
                if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;
                AccumulateLocalBounds(smr.transform, smr.sharedMesh.bounds, handTf, ref minL, ref maxL, ref found);
            }

            return found;
        }

        private static void AccumulateLocalBounds(Transform tf, Bounds localB, Transform handTf, ref Vector3 minL, ref Vector3 maxL, ref bool found)
        {
            Vector3 c = localB.center;
            Vector3 e = localB.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 cornerLocal = new Vector3(c.x + e.x * sx, c.y + e.y * sy, c.z + e.z * sz);
                        Vector3 pHand = handTf.InverseTransformPoint(tf.TransformPoint(cornerLocal));
                        if (pHand.x < minL.x) minL.x = pHand.x;
                        if (pHand.y < minL.y) minL.y = pHand.y;
                        if (pHand.z < minL.z) minL.z = pHand.z;
                        if (pHand.x > maxL.x) maxL.x = pHand.x;
                        if (pHand.y > maxL.y) maxL.y = pHand.y;
                        if (pHand.z > maxL.z) maxL.z = pHand.z;
                        found = true;
                    }
                }
            }
        }

        private static void EnsureHoldableSitsInHand(GameObject inst, Transform handTf, bool useLeftHand, bool isMeleeWeapon, string specKey)
        {
            if (inst == null || handTf == null) return;
            ParseAssetKey(specKey, out string bundleName, out _);
            if (!string.IsNullOrEmpty(bundleName) && NonHandheldFxHoldables.Contains(bundleName))
                return;

            if (!TryComputeLocalMeshBounds(inst, handTf, out Vector3 minL, out Vector3 maxL))
            {
                if (inst.transform.localPosition.sqrMagnitude > 0.5f * 0.5f)
                    inst.transform.localPosition = Vector3.zero;
                return;
            }

            Vector3 fistLocal = new Vector3(useLeftHand ? -0.048f : 0.048f, 0.082f, 0.155f);
            Vector3 closest = new Vector3(
                Mathf.Clamp(fistLocal.x, minL.x, maxL.x),
                Mathf.Clamp(fistLocal.y, minL.y, maxL.y),
                Mathf.Clamp(fistLocal.z, minL.z, maxL.z));
            float distToFist = Vector3.Distance(fistLocal, closest);
            Vector3 sizeL = maxL - minL;
            float maxDim = Mathf.Max(sizeL.x, Mathf.Max(sizeL.y, sizeL.z));
            if (maxDim < 0.0001f) return;

            bool alreadyInHand = distToFist <= 0.14f && maxDim >= 0.08f && maxDim <= 1.35f;
            bool rawUnalignedWeapon = isMeleeWeapon && inst.transform.localPosition.sqrMagnitude < 0.0001f && sizeL.z < maxDim * 0.55f;
            if (alreadyInHand && !rawUnalignedWeapon)
                return;

            if (maxDim > 1.35f || maxDim < 0.08f)
            {
                float targetDim = isMeleeWeapon ? 0.92f : 0.42f;
                inst.transform.localScale *= (targetDim / maxDim);
                if (!TryComputeLocalMeshBounds(inst, handTf, out minL, out maxL))
                    return;
            }

            sizeL = maxL - minL;
            maxDim = Mathf.Max(sizeL.x, Mathf.Max(sizeL.y, sizeL.z));
            if (isMeleeWeapon && sizeL.z < maxDim * 0.55f)
            {
                if (sizeL.x >= sizeL.y)
                    inst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f) * inst.transform.localRotation;
                else
                    inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * inst.transform.localRotation;
                if (!TryComputeLocalMeshBounds(inst, handTf, out minL, out maxL))
                    return;
            }

            Vector3 gripL = isMeleeWeapon
                ? new Vector3((minL.x + maxL.x) * 0.5f, (minL.y + maxL.y) * 0.5f, Mathf.Lerp(minL.z, maxL.z, 0.24f))
                : (minL + maxL) * 0.5f;
            inst.transform.localPosition += (fistLocal - gripL);
        }

        private void ApplyAdminHandItem(int actorNr, string bundleName, bool leftHand)
        {
            int reqVersion = (adminHandItemVersion.TryGetValue(actorNr, out int curV) ? curV : 0) + 1;
            adminHandItemVersion[actorNr] = reqVersion;

            if (adminHandItems.TryGetValue(actorNr, out var old))
            {
                old?.DestroyAll();
                adminHandItems.Remove(actorNr);
            }
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            if (string.IsNullOrEmpty(bundleName) || string.Equals(bundleName, "none", StringComparison.OrdinalIgnoreCase))
            {
                pendingRemoteAdminItems.Remove(actorNr);
                if (actorNr == localActor && sfxSource != null)
                {
                    try { sfxSource.Stop(); } catch { }
                }
                return;
            }

            // Only attach to a verified ADMIN's own hand (never bots or non-admins!)
            bool isSelf = actorNr == localActor && IsLocalAdmin;
            if (!isSelf && FindAdminRigByActor(actorNr) == null)
            {
                pendingRemoteAdminItems[actorNr] = (bundleName, leftHand);
                return;
            }
            pendingRemoteAdminItems.Remove(actorNr);

            string specKey = bundleName.Trim();

            // Special 5-anchor Flash Trails (exact pixelyth_admin.cs SpawnTrailEffect)
            if (string.Equals(specKey, "flasheffects", StringComparison.OrdinalIgnoreCase))
            {
                string trailName = FlashTrailNames[Mathf.Clamp(SelectedFlashTrailIndex, 0, FlashTrailNames.Length - 1)];
                EnsureBundleLoadedAsync("flasheffects", bundle =>
                {
                    if (!adminHandItemVersion.TryGetValue(actorNr, out int latestV) || latestV != reqVersion)
                        return;
                    if (bundle == null) return;
                    Transform leftTf = GetAdminHandTransform(actorNr, true);
                    Transform rightTf = GetAdminHandTransform(actorNr, false);
                    VRRig rig = isSelf ? VRRig.LocalRig : FindAdminRigByActor(actorNr);
                    Transform bodyTf = rig != null ? (rig.transform.Find("rig/body_pivot") ?? rig.transform) : null;
                    if (leftTf == null && rightTf == null && bodyTf == null) return;

                    if (adminHandItems.TryGetValue(actorNr, out var prev)) prev?.DestroyAll();

                    var state = new AdminHandItemState
                    {
                        BundleName = "flasheffects",
                        AssetSpecKey = "flasheffects",
                        LeftHand = leftHand,
                        IsMultiAnchorFx = true
                    };

                    void AttachPart(string suffix, Transform anchor)
                    {
                        if (anchor == null) return;
                        string path = SelectRootPrefabPath(bundle, trailName + " " + suffix, "");
                        if (string.IsNullOrEmpty(path)) return;
                        var pf = bundle.LoadAsset<GameObject>(path);
                        if (pf == null) return;
                        var inst = Instantiate(pf);
                        inst.transform.SetParent(anchor, false);
                        inst.transform.localPosition = Vector3.zero;
                        inst.transform.localRotation = Quaternion.identity;
                        inst.transform.localScale = Vector3.one;
                        inst.name = $"YellowBotMenu_Flash_{actorNr}_{suffix}";
                        foreach (var col in inst.GetComponentsInChildren<Collider>(true)) if (col != null) Destroy(col);
                        foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true)) if (rb != null) Destroy(rb);
                        FixBrokenShadersOnly(inst);
                        AlignAssetLightsAndEffects(inst, 1f, isLiveEvent: false);
                        if (state.Root == null) state.Root = inst;
                        else state.ExtraRoots.Add(inst);
                    }

                    AttachPart("Left Hand Trail", leftTf);
                    AttachPart("Left Hand Lightning", leftTf);
                    AttachPart("Right Hand Trail", rightTf);
                    AttachPart("Right Hand Lightning", rightTf);
                    AttachPart("Body Trail", bodyTf);

                    if (state.Root != null)
                    {
                        adminHandItems[actorNr] = state;
                        if (leftTf != null) PlaySfxAt(equipClip, leftTf.position, 0.65f);
                    }
                });
                return;
            }

            bool hasSpec = AdminHoldableSpecs.TryGetValue(specKey, out HoldableSpec spec);
            // Respect natural hand anchor (1=LeftHand for Boombox/VideoPlayer/Phones, 2=RightHand for weapons/etc.);
            // toggling AdminItemLeftHand flips to the opposite hand cleanly.
            bool naturalLeft = hasSpec && spec.DefaultAnchor == 1;
            bool useLeftHand = leftHand ? !naturalLeft : naturalLeft;
            bool mirrored = useLeftHand != naturalLeft;

            EnsureGunModelLoaded(specKey, prefab =>
            {
                if (!adminHandItemVersion.TryGetValue(actorNr, out int latestV) || latestV != reqVersion)
                    return;
                if (prefab == null) return;
                Transform handTf = GetAdminHandTransform(actorNr, useLeftHand);
                if (handTf == null) return;
                if (adminHandItems.TryGetValue(actorNr, out var prev))
                    prev?.DestroyAll();

                var inst = Instantiate(prefab);
                inst.transform.SetParent(handTf, false);
                inst.name = $"YellowBotMenu_AdminItem_{actorNr}_{specKey}";

                if (hasSpec && spec.PreservePrefabTransform)
                {
                    if (spec.ApplyScaleOnly)
                        inst.transform.localScale = spec.LocalScale;
                }
                else if (hasSpec && spec.HasCustomTransform)
                {
                    Vector3 lp = spec.LocalPos;
                    if (mirrored && spec.DefaultAnchor != 0) lp.x = -lp.x;
                    inst.transform.localPosition = lp;
                    inst.transform.localRotation = Quaternion.Euler(spec.LocalEuler);
                    inst.transform.localScale = spec.LocalScale;
                }
                else
                {
                    EnsureHoldableSitsInHand(inst, handTf, useLeftHand, hasSpec && spec.IsMeleeWeapon, specKey);
                }

                // Immediately stop & reset all prefab AudioSources BEFORE configuring anything,
                // because Instantiate(prefab) auto-starts playOnAwake=true looping sources.
                var auds = inst.GetComponentsInChildren<AudioSource>(true) ?? Array.Empty<AudioSource>();
                for (int i = 0; i < auds.Length; i++)
                {
                    var aud = auds[i];
                    if (aud == null) continue;
                    try { aud.Stop(); } catch { }
                    aud.playOnAwake = false;
                    aud.loop = false;
                    aud.mute = false;
                    aud.spatialBlend = 0.25f;
                    aud.minDistance = 2f;
                    aud.maxDistance = 30f;
                    aud.volume = Mathf.Max(aud.volume, 0.72f);
                }

                // Preserve Karambit "Collider/csgo knife" or other equip sounds stored under collider objects before stripping colliders!
                AudioClip equipChildClip = null;
                AudioSource startedEquipMusicSrc = null;
                bool startedEquipMusic = false;
                if (hasSpec && !string.IsNullOrEmpty(spec.EquipSoundClip))
                    equipChildClip = FindBundleAudioClip(specKey, spec.EquipSoundClip);
                if (hasSpec && spec.EquipMusicVolume > 0f)
                {
                    AudioSource eqSrc = !string.IsNullOrEmpty(spec.EquipSoundChild) ? FindChildAudioSource(inst, spec.EquipSoundChild) : null;
                    if (eqSrc == null && auds.Length > 0) eqSrc = auds[0];
                    if (eqSrc != null && equipChildClip == null) equipChildClip = eqSrc.clip;
                    if (equipChildClip != null)
                    {
                        if (eqSrc == null)
                        {
                            eqSrc = inst.AddComponent<AudioSource>();
                        }
                        eqSrc.clip = equipChildClip;
                        eqSrc.playOnAwake = false;
                        eqSrc.mute = false;
                        eqSrc.loop = true;
                        eqSrc.spatialBlend = 0.25f;
                        eqSrc.minDistance = 2f;
                        eqSrc.maxDistance = 40f;
                        eqSrc.volume = spec.EquipMusicVolume;
                        try { eqSrc.Play(); startedEquipMusic = true; startedEquipMusicSrc = eqSrc; } catch { }
                    }
                }
                else if (hasSpec && !string.IsNullOrEmpty(spec.EquipSoundChild))
                {
                    var eqSrc = FindChildAudioSource(inst, spec.EquipSoundChild);
                    if (eqSrc != null && equipChildClip == null) equipChildClip = eqSrc.clip;
                }

                // Strip ALL colliders & rigidbodies so held items never affect VR physics,
                // while preserving the pre-existing GitHub model's materials & shaders untouched.
                foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                    if (col != null) Destroy(col);
                foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true))
                    if (rb != null) Destroy(rb);
                FixBrokenShadersOnly(inst);
                AlignAssetLightsAndEffects(inst, Mathf.Max(0.05f, inst.transform.localScale.x), isLiveEvent: false);

                // Re-verify no AudioSource (other than explicitly started equip music) is playing.
                for (int i = 0; i < auds.Length; i++)
                {
                    var aud = auds[i];
                    if (aud == null || aud == startedEquipMusicSrc) continue;
                    try { if (aud.isPlaying) aud.Stop(); } catch { }
                    aud.playOnAwake = false;
                    aud.loop = false;
                }

                Vector3 basePos = inst.transform.localPosition;
                Quaternion baseRot = inst.transform.localRotation;

                var anims = inst.GetComponentsInChildren<Animator>(true) ?? Array.Empty<Animator>();
                var legAnims = inst.GetComponentsInChildren<Animation>(true) ?? Array.Empty<Animation>();
                bool autoPlayAnim = !hasSpec || string.IsNullOrEmpty(spec.UseAnimState);
                if (autoPlayAnim)
                {
                    for (int i = 0; i < anims.Length; i++)
                    {
                        try
                        {
                            if (anims[i] != null && anims[i].runtimeAnimatorController != null)
                            {
                                anims[i].enabled = true;
                                anims[i].Rebind();
                                anims[i].Play(0, 0, 0f);
                            }
                        }
                        catch { }
                    }
                    for (int i = 0; i < legAnims.Length; i++)
                    {
                        try
                        {
                            if (legAnims[i] != null)
                            {
                                legAnims[i].enabled = true;
                                legAnims[i].Play();
                            }
                        }
                        catch { }
                    }
                }
                var parts = inst.GetComponentsInChildren<ParticleSystem>(true) ?? Array.Empty<ParticleSystem>();
                for (int i = 0; i < parts.Length; i++)
                {
                    try
                    {
                        if (parts[i] != null && parts[i].main.playOnAwake && !parts[i].isPlaying)
                            parts[i].Play(true);
                    }
                    catch { }
                }

                // Dedicated item-owned SFX source so unequip/switch immediately cuts off 100% of this tool's audio.
                var itemSfx = inst.AddComponent<AudioSource>();
                itemSfx.playOnAwake = false;
                itemSfx.loop = false;
                itemSfx.spatialBlend = 0.25f;
                itemSfx.minDistance = 2f;
                itemSfx.maxDistance = 30f;
                itemSfx.volume = 0.80f;

                var bClips = GetBundleAudioClips(specKey);
                adminHandItems[actorNr] = new AdminHandItemState
                {
                    Root = inst,
                    BundleName = specKey.ToLowerInvariant(),
                    AssetSpecKey = specKey,
                    LeftHand = useLeftHand,
                    Animators = anims,
                    LegacyAnims = legAnims,
                    Particles = parts,
                    AudioSources = auds,
                    ItemSfxSource = itemSfx,
                    BundleClips = bClips,
                    BaseLocalPos = basePos,
                    BaseLocalRot = baseRot,
                    BaseLocalScale = inst.transform.localScale
                };

                if (equipChildClip != null && !startedEquipMusic && !IsLongOrLoopingAdminClip(equipChildClip))
                {
                    try { itemSfx.PlayOneShot(equipChildClip, 0.80f); } catch { }
                }
                else if (!startedEquipMusic && !IsMultiAssetBundle(specKey) && bClips.Length > 0)
                {
                    var eqClip = PickShortAdminSfxClip(bClips, preferUseSound: false);
                    if (eqClip != null)
                    {
                        try { itemSfx.PlayOneShot(eqClip, 0.75f); } catch { }
                    }
                }
            });
        }

        public void ClearAdminProps()
        {
            foreach (var p in spawnedPlatforms)
                if (p != null) Destroy(p);
            spawnedPlatforms.Clear();
            foreach (var kv in spawnedAssets)
            {
                if (kv.Value != null)
                {
                    StopAndMuteHierarchyAudio(kv.Value);
                    Destroy(kv.Value);
                }
            }
            spawnedAssets.Clear();
            spawnedPropOrder.Clear();
            foreach (var kv in adminHandItems)
                kv.Value?.DestroyAll();
            adminHandItems.Clear();
            ClearPortalsLocal();
            StopAdminAudioLocal();
            ClearAdminVideoLocal();
            BananaEdgeStreamer.StopStream(closeEdge: true);
            StopNoliStar(broadcast: PhotonNetwork.InRoom && IsLocalAdmin);
            StopBaitMenuWorld(broadcast: PhotonNetwork.InRoom && IsLocalAdmin);
            StopChristmasTreeLocal();
            miniTravisHandEventActive = false;
            EquippedAdminItemIndex = 0;
            ShowToast("Cleared admin props, items, portals & platforms.");
        }

        public void SpawnAdminPropAt(int propIndex, Vector3 pos)
        {
            if (!IsLocalAdmin) return;
            int idx = Mathf.Clamp(propIndex, 0, AdminPropBundleNames.Length - 1);
            string bn = AdminPropBundleNames[idx];
            ParseAssetKey(bn, out string parsedBundle, out string parsedAsset);
            if (string.IsNullOrEmpty(parsedAsset) && AdminHoldableSpecs.TryGetValue(bn.Trim(), out var spec) && !string.IsNullOrEmpty(spec.AssetName))
                parsedAsset = spec.AssetName;
            int id = UnityEngine.Random.Range(10000, 999999);
            spawnedPropOrder.Add(id);

            bool nameKnown = !string.IsNullOrEmpty(parsedAsset)
                || resolvedBundlePrefabNames.ContainsKey(parsedBundle)
                || HasKnownCanonicalAssetName(parsedBundle);
            if (nameKnown)
            {
                string exactName = NormalizeCrossMenuAssetName(parsedBundle, parsedAsset);
                ExecuteCommand("asset-spawn", ReceiverGroup.All, parsedBundle, exactName, id, pos);
                ExecuteCommand("asset-setposition", ReceiverGroup.All, id, pos);
                FlushOutgoing();
                ShowToast($"Spawned prop: {AdminPropLabels[idx]}", 2.0f);
                return;
            }

            EnsureBundleAssetLoaded(parsedBundle, parsedAsset, (prefab, _) =>
            {
                if (!PhotonNetwork.InRoom || !IsLocalAdmin) return;
                string exactName = (prefab != null && !string.IsNullOrEmpty(prefab.name))
                    ? prefab.name
                    : NormalizeCrossMenuAssetName(parsedBundle, parsedAsset);
                resolvedBundlePrefabNames[parsedBundle] = exactName;
                ExecuteCommand("asset-spawn", ReceiverGroup.All, parsedBundle, exactName, id, pos);
                ExecuteCommand("asset-setposition", ReceiverGroup.All, id, pos);
                FlushOutgoing();
                ShowToast($"Spawned prop: {AdminPropLabels[idx]}", 2.0f);
            });
        }

        public void UndoLastAdminProp()
        {
            if (!IsLocalAdmin || spawnedPropOrder.Count == 0)
            {
                ShowToast("No admin props to undo.", 1.8f);
                return;
            }
            int lastId = spawnedPropOrder[spawnedPropOrder.Count - 1];
            spawnedPropOrder.RemoveAt(spawnedPropOrder.Count - 1);
            ExecuteCommand("asset-destroy", ReceiverGroup.All, lastId);
            ShowToast("Undid last spawned prop.", 1.8f);
        }

        public bool TryFindSpawnedAssetByTransform(Transform tf, out int assetId, out GameObject root)
        {
            assetId = -1;
            root = null;
            if (tf == null) return false;
            foreach (var kv in spawnedAssets)
            {
                if (kv.Value == null) continue;
                if (tf == kv.Value.transform || tf.IsChildOf(kv.Value.transform))
                {
                    assetId = kv.Key;
                    root = kv.Value;
                    return true;
                }
            }
            return false;
        }

        public void MoveSpawnedAsset(int assetId, Vector3 pos)
        {
            if (!IsLocalAdmin || assetId < 0) return;
            if (spawnedAssets.TryGetValue(assetId, out var go) && go != null)
                go.transform.position = pos;
            ExecuteCommand("asset-setposition", ReceiverGroup.Others, assetId, pos);
        }

        public void PlaceAdminPortal(bool isOrange, Vector3 pos, Vector3 normal)
        {
            if (!IsLocalAdmin) return;
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            ExecuteCommand("portal-set", ReceiverGroup.All, isOrange, pos, n);
            ShowToast(isOrange ? "Placed ORANGE portal!" : "Placed BLUE portal!", 1.8f);
        }

        public void ClearAdminPortals()
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("portal-clear", ReceiverGroup.All);
            ShowToast("Cleared linked portals.", 1.8f);
        }

        private void SpawnAdminPlatform(Vector3 pos)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "YellowBotMenu_AdminPlatform";
            go.transform.position = pos;
            go.transform.localScale = new Vector3(1.8f, 0.14f, 1.8f);
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                if (GetGuiShader() != null) r.material = new Material(GetGuiShader());
                r.material.color = new Color(1.0f, 0.90f, 0.08f, 0.90f);
            }
            spawnedPlatforms.Add(go);
        }

        private void TickContinuousAdminMods(float now)
        {
            var poller = ControllerInputPoller.instance;
            bool leftP = poller != null && poller.leftControllerPrimaryButton;
            bool rightP = poller != null && poller.rightControllerPrimaryButton;
            bool rightT = poller != null && poller.rightControllerIndexFloat > 0.65f;
            bool pcL = BananaKeybinds.IsHeld(BindAction.AdminLaserHold);

            bool anyLaserEnabled = AdminHandLaser || AdminHandLaserKick || AdminHandLaserCloseGame;
            if (anyLaserEnabled)
            {
                bool active = leftP || rightP || pcL;
                bool useRight = rightP || (!leftP && pcL);
                if (active && now >= nextLaserAt)
                {
                    nextLaserAt = now + 0.12f;
                    ExecuteCommand("laser", ReceiverGroup.All, true, useRight);
                }
                else if (!active && lastLaserActive)
                {
                    ExecuteCommand("laser", ReceiverGroup.All, false, false);
                }
                lastLaserActive = active;

                // Exact Pixelyth Laser(kick) raycast + 1:1 Close Game duplicate
                if (active && (AdminHandLaserKick || AdminHandLaserCloseGame) && now >= nextLaserActionAt)
                {
                    Transform lHand = useRight ? GorillaTagger.Instance?.rightHandTransform : GorillaTagger.Instance?.leftHandTransform;
                    if (lHand != null)
                    {
                        Vector3 lDir = useRight ? lHand.right : -lHand.right;
                        if (Physics.Raycast(lHand.position, lDir, out RaycastHit lHit, 512f) && lHit.collider != null)
                        {
                            VRRig hitRig = lHit.collider.GetComponentInParent<VRRig>();
                            if (hitRig != null && !hitRig.isLocal && hitRig.Creator != null)
                            {
                                nextLaserActionAt = now + 0.15f;
                                if (AdminHandLaserKick)
                                    KickMenuUser(hitRig.Creator.UserId ?? "", hitRig.Creator.NickName, hitRig.Creator.ActorNumber, silent: true);
                                else
                                    CloseMenuUserGame(hitRig.Creator.UserId ?? "", hitRig.Creator.NickName, hitRig.Creator.ActorNumber, silent: true);
                            }
                        }
                    }
                }
            }
            else if (lastLaserActive)
            {
                lastLaserActive = false;
                ExecuteCommand("laser", ReceiverGroup.All, false, false);
            }

            if (AdminRainbowBeam && rightT && now >= nextBeamAt && GorillaTagger.Instance?.headCollider != null)
            {
                nextBeamAt = now + 0.07f;
                Color col = Color.HSVToRGB((Time.frameCount / 140f) % 1f, 1f, 1f);
                Vector3 head = GorillaTagger.Instance.headCollider.transform.position + Vector3.up * 0.4f;
                Vector3 end = head + new Vector3(Mathf.Cos(Time.time * 4f) * 40f, 0f, Mathf.Sin(Time.time * 4f) * 40f);
                ExecuteCommand("lr", ReceiverGroup.All, col.r, col.g, col.b, 1f, 0.28f, head, end, 0.12f);
            }

            if ((LightningAura || LightningAuraKick || LightningAuraCloseGame) && now >= nextAuraAt && GorillaTagger.Instance?.headCollider != null)
            {
                if (LightningAuraKick || LightningAuraCloseGame)
                {
                    nextAuraAt = now + 0.08f;
                    Vector3 rainStart = GorillaTagger.Instance.headCollider.transform.position +
                                        new Vector3(UnityEngine.Random.Range(-10f, 10f), 10f, UnityEngine.Random.Range(-10f, 10f));
                    if (Physics.Raycast(rainStart, Vector3.down, out RaycastHit rHit, 512f) && rHit.collider != null)
                    {
                        VRRig hitRig = rHit.collider.GetComponentInParent<VRRig>();
                        if (hitRig != null && !hitRig.isLocal && hitRig.Creator != null)
                        {
                            if (LightningAuraKick)
                                KickMenuUser(hitRig.Creator.UserId ?? "", hitRig.Creator.NickName, hitRig.Creator.ActorNumber, silent: false);
                            else
                                CloseMenuUserGame(hitRig.Creator.UserId ?? "", hitRig.Creator.NickName, hitRig.Creator.ActorNumber, silent: false);
                        }
                        else
                        {
                            ExecuteCommand("strike", ReceiverGroup.All, rHit.point);
                        }
                    }
                    else
                    {
                        ExecuteCommand("strike", ReceiverGroup.All, rainStart);
                    }
                }
                else
                {
                    nextAuraAt = now + 0.16f;
                    Vector3 p = GorillaTagger.Instance.headCollider.transform.position + new Vector3(Mathf.Cos(Time.time * 3f) * 1.4f, 0f, Mathf.Sin(Time.time * 3f) * 1.4f);
                    ExecuteCommand("strike", ReceiverGroup.All, p);
                }
            }

            if (OrbitAllMenuUsers && now >= nextMoveAt && GorillaTagger.Instance?.headCollider != null)
            {
                nextMoveAt = now + 0.09f;
                Vector3 p = GorillaTagger.Instance.headCollider.transform.position + new Vector3(Mathf.Cos(Time.time * 2.2f) * 1.8f, 0.4f, Mathf.Sin(Time.time * 2.2f) * 1.8f);
                ExecuteCommand("tpnv", ReceiverGroup.Others, p);
            }
            else if (FlyAllMenuUsers && now >= nextMoveAt)
            {
                nextMoveAt = now + 0.09f;
                ExecuteCommand("vel", ReceiverGroup.Others, new Vector3(0f, 10f, 0f));
            }

            if (SyncNetworkScale && now >= nextScaleAt && Mathf.Abs(lastSentScale - AdminNetworkScale) > 0.02f)
            {
                nextScaleAt = now + 0.12f;
                lastSentScale = AdminNetworkScale;
                ExecuteCommand("scale", ReceiverGroup.All, AdminNetworkScale);
            }

            // #27: Admin Sword Trail FX, #28: Ban Hammer Ground Slam & exact Pixelyth SwingWeapon Kick / Close Game
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            if (EquippedAdminItemIndex > 0)
            {
                string bn = AdminItemBundleNames[Mathf.Clamp(EquippedAdminItemIndex, 0, AdminItemBundleNames.Length - 1)];
                bool hasSpec = AdminHoldableSpecs.TryGetValue(bn, out HoldableSpec spec);
                bool naturalLeft = hasSpec && spec.DefaultAnchor == 1;
                bool useLeftHand = AdminItemLeftHand ? !naturalLeft : naturalLeft;
                Transform heldHand = GetAdminHandTransform(localActor, useLeftHand);
                if (heldHand != null)
                {
                    Vector3 cur = heldHand.position;
                    float dt = Mathf.Max(0.008f, Time.unscaledDeltaTime);

                    // Cheeseburger proximity auto-eat (exact pixelyth_admin.cs 0.4m head distance)
                    if (string.Equals(bn, "effects:rblxcheezburger", StringComparison.OrdinalIgnoreCase) &&
                        GorillaTagger.Instance?.headCollider != null && now >= nextCheezburgerEatAt &&
                        Vector3.Distance(cur, GorillaTagger.Instance.headCollider.transform.position) < 0.4f)
                    {
                        nextCheezburgerEatAt = now + 2.2f;
                        ExecuteCommand("item-use", ReceiverGroup.All, bn, cur, heldHand.forward);
                    }

                    // Basketball Dunk-Kick proximity (exact 0.35m distance, 1s cooldown)
                    if (string.Equals(bn, "basketball", StringComparison.OrdinalIgnoreCase) && now >= nextBasketballDunkAt)
                    {
                        Transform ballTf = heldHand;
                        AdminHandItemState ballState = null;
                        if (adminHandItems.TryGetValue(localActor, out ballState) && ballState?.Root != null)
                        {
                            Transform modelTf = ballState.Root.transform.Find("Model");
                            if (modelTf != null) ballTf = modelTf;
                        }
                        Vector3 ballPos = ballTf.position;
                        var rigs = VRRigCache.ActiveRigs;
                        if (rigs != null)
                        {
                            foreach (var rig in rigs)
                            {
                                if (rig == null || rig.isLocal || rig.Creator == null) continue;
                                bool hitBody = Vector3.Distance(ballPos, rig.transform.position) < 0.35f;
                                bool hitHead = rig.headMesh != null && Vector3.Distance(ballPos, rig.headMesh.transform.position) < 0.35f;
                                if (hitBody || hitHead)
                                {
                                    nextBasketballDunkAt = now + 1.0f;
                                    if (ballState?.Root != null)
                                    {
                                        var dunkSrc = FindChildAudioSource(ballState.Root, "Model/Dunk");
                                        AudioClip dunkClip = FindBundleAudioClip("basketball", "Dunk");
                                        if (dunkSrc != null)
                                        {
                                            if (dunkClip != null) dunkSrc.clip = dunkClip;
                                            if (dunkSrc.clip != null) { dunkSrc.mute = false; dunkSrc.Play(); }
                                        }
                                        else if (dunkClip != null && ballState.ItemSfxSource != null)
                                        {
                                            ballState.ItemSfxSource.PlayOneShot(dunkClip, 0.85f);
                                        }
                                    }
                                    int heldAssetId = HeldItemStdAssetIdBase + (localActor % 9000);
                                    object[] sfxArgs = BuildAssetPlaySoundArgs(heldAssetId, "Model/Dunk", "Dunk");
                                    if (PhotonNetwork.InRoom)
                                    {
                                        if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                                            RaiseStandardConsoleEvent(BuildStandardPayload("asset-playsound", sfxArgs), new RaiseEventOptions { Receivers = ReceiverGroup.Others });
                                        ExternalConsoleBridge.ForwardCommand("asset-playsound", ReceiverGroup.Others, sfxArgs);
                                    }
                                    KickMenuUser(rig.Creator.UserId ?? "", rig.Creator.NickName, rig.Creator.ActorNumber, silent: true);
                                    break;
                                }
                            }
                        }
                    }

                    bool isBladeOrHammer = IsMeleeWeaponKey(bn) || bn == "starwand" || bn == "broom";
                    int effectiveSwingAction = AdminWeaponSwingCloseGame ? 2 : (AdminWeaponSwingKick ? 1 : AdminMeleeHitAction);

                    if (hasPrevHeldHandPos)
                    {
                        Vector3 handVel = (cur - prevHeldHandPos) / dt;
                        Vector3 bodyVel = Vector3.zero;
                        try
                        {
                            if (GorillaTagger.Instance?.rigidbody != null)
                                bodyVel = GorillaTagger.Instance.rigidbody.linearVelocity;
                        }
                        catch { }
                        float relSpd = (handVel - bodyVel).magnitude;
                        float spd = handVel.magnitude;

                        // Exact Pixelyth 3-frame SphereCast hit buffer for SwingWeapon Kick / Close Game
                        if (isBladeOrHammer && (effectiveSwingAction == 1 || effectiveSwingAction == 2))
                        {
                            VRRig frameHitRig = null;
                            try
                            {
                                var hits = Physics.SphereCastAll(cur, 1.5f, heldHand.up, 5f);
                                for (int hi = 0; hi < hits.Length; hi++)
                                {
                                    var col = hits[hi].collider;
                                    if (col == null) continue;
                                    var vr = col.GetComponentInParent<VRRig>();
                                    if (vr != null && !vr.isLocal && vr.Creator != null)
                                    {
                                        frameHitRig = vr;
                                        break;
                                    }
                                }
                            }
                            catch { }
                            lastWeaponHits.Add(frameHitRig);
                            while (lastWeaponHits.Count > 3) lastWeaponHits.RemoveAt(0);

                            bool velHigh = relSpd > 5f;
                            if (velHigh && !lastWeaponVelTooHigh && now >= nextSwingCheckAt)
                            {
                                nextSwingCheckAt = now + 0.25f;
                                for (int hi = 0; hi < lastWeaponHits.Count; hi++)
                                {
                                    var hitRig = lastWeaponHits[hi];
                                    if (hitRig == null || hitRig.Creator == null) continue;
                                    int hAct = hitRig.Creator.ActorNumber;
                                    if (swingHitCooldowns.TryGetValue(hAct, out float cd) && now < cd) continue;
                                    swingHitCooldowns[hAct] = now + 0.45f;
                                    if (effectiveSwingAction == 1)
                                        KickMenuUser(hitRig.Creator.UserId ?? "", hitRig.Creator.NickName, hAct, silent: true);
                                    else if (effectiveSwingAction == 2)
                                        CloseMenuUserGame(hitRig.Creator.UserId ?? "", hitRig.Creator.NickName, hAct, silent: true);
                                }
                            }
                            lastWeaponVelTooHigh = velHigh;
                        }
                        else
                        {
                            lastWeaponHits.Clear();
                            lastWeaponVelTooHigh = false;
                        }
                    }

                    prevHeldHandPos = cur;
                    hasPrevHeldHandPos = true;

                    // Interactive holdable trigger (VR trigger on held hand, or PC G key)
                    float vrHoldTrig = poller != null ? ControllerInputPoller.TriggerFloat(useLeftHand ? XRNode.LeftHand : XRNode.RightHand) : 0f;
                    bool pcUseKey = BananaKeybinds.IsHeld(BindAction.AdminItemUseHold);
                    bool isRapidGunItem = bn.IndexOf("pistol", StringComparison.OrdinalIgnoreCase) >= 0 || bn.IndexOf("gun", StringComparison.OrdinalIgnoreCase) >= 0;
                    float cooldown = bn == "spraypaint" ? 0.12f : (isRapidGunItem ? 0.18f : 0.32f);
                    if ((vrHoldTrig > 0.65f || pcUseKey) && now >= nextItemUseAt)
                    {
                        nextItemUseAt = now + cooldown;
                        Vector3 fwd = heldHand.forward;
                        ExecuteCommand("item-use", ReceiverGroup.All, bn, cur + fwd * 0.25f, fwd);
                    }
                }
            }
            else
            {
                hasPrevHeldHandPos = false;
                lastWeaponVelTooHigh = false;
                lastWeaponHits.Clear();
            }

            if (NoliStarEnabled)
                TickNoliStar(now);
        }

        // Console Assets: Bait Menu (World) & Noli Star (Throwable + RangedMusic)

        private void BroadcastDualAssetCmd(string cmd, params object[] args)
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand(cmd, ReceiverGroup.All, args);
            if (!PhotonNetwork.InRoom) return;
            try
            {
                if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                    RaiseStandardConsoleEvent(BuildStandardPayload(cmd, args), new RaiseEventOptions { Receivers = ReceiverGroup.Others });
                ExternalConsoleBridge.ForwardCommand(cmd, ReceiverGroup.Others, args);
            }
            catch { }
        }

        public void ToggleBaitMenuWorld()
        {
            if (!IsLocalAdmin) return;
            if (BaitMenuWorldActive)
            {
                StopBaitMenuWorld(broadcast: true);
                ShowToast("Bait Menu (World) removed.");
                return;
            }
            baitMenuWorldAssetId = UnityEngine.Random.Range(200000, 899999);
            BaitMenuWorldActive = true;
            BroadcastDualAssetCmd("asset-spawn", "clickbaitmenu", "Mod Menu", baitMenuWorldAssetId);
            FlushOutgoing();
            ShowToast("Bait Menu (World) spawned.");
        }

        private void StopBaitMenuWorld(bool broadcast)
        {
            int id = baitMenuWorldAssetId;
            baitMenuWorldAssetId = -1;
            BaitMenuWorldActive = false;
            if (id < 0) return;
            if (broadcast && PhotonNetwork.InRoom && IsLocalAdmin)
            {
                BroadcastDualAssetCmd("asset-destroy", id);
                FlushOutgoing();
            }
            else
            {
                if (spawnedAssets.TryGetValue(id, out var go) && go != null) Destroy(go);
                spawnedAssets.Remove(id);
                consoleAssetRecords.Remove(id);
            }
        }

        public void ToggleNoliStar() => SetNoliStarEnabled(!NoliStarEnabled);

        public void SetNoliStarEnabled(bool enabled)
        {
            if (!IsLocalAdmin) return;
            if (!enabled)
            {
                StopNoliStar(broadcast: true);
                ShowToast("Noli Star disabled.");
                return;
            }
            StopNoliStar(broadcast: true);
            NoliStarEnabled = true;
            noliState = NoliStarState.Idle;
            noliPrevTriggerHeld = false;
            noliNextNetSyncAt = 0f;
            noliStarAssetId = UnityEngine.Random.Range(300000, 899999);

            BroadcastDualAssetCmd("asset-spawn", "console.main1", "Star", noliStarAssetId);
            BroadcastDualAssetCmd("asset-destroycolliders", noliStarAssetId);
            BroadcastDualAssetCmd("asset-playanimation", noliStarAssetId, "Model", "Default");
            if (!NoliStarSilent)
            {
                BroadcastDualAssetCmd("asset-playsound", noliStarAssetId, "Model", "StarSpawn");
                SpawnNoliRangedMusic();
            }
            FlushOutgoing();
            ShowToast($"Noli Star enabled ({NoliStarPlacementLabels[Mathf.Clamp(NoliStarPlacementMode, 0, NoliStarPlacementLabels.Length - 1)]}). Hold Grip+Trig / G to throw.");
        }

        public void SetNoliStarSilent(bool silent)
        {
            if (NoliStarSilent == silent) return;
            NoliStarSilent = silent;
            if (!NoliStarEnabled) return;
            if (silent)
            {
                DestroyNoliRangedMusic(broadcast: true);
            }
            else if (noliMusicAssetId < 0)
            {
                SpawnNoliRangedMusic();
                FlushOutgoing();
            }
        }

        private void SpawnNoliRangedMusic()
        {
            DestroyNoliRangedMusic(broadcast: true);
            if (!IsLocalAdmin) return;
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            noliMusicAssetId = UnityEngine.Random.Range(300000, 899999);
            BroadcastDualAssetCmd("asset-spawn", "console.main1", "RangedMusic", noliMusicAssetId);
            BroadcastDualAssetCmd("asset-setanchor", noliMusicAssetId, 0, localActor);
            BroadcastDualAssetCmd("asset-playsound", noliMusicAssetId, "Layer1", "NoliLayer1");
            BroadcastDualAssetCmd("asset-playsound", noliMusicAssetId, "Layer2", "NoliLayer2");
            BroadcastDualAssetCmd("asset-playsound", noliMusicAssetId, "Layer3", "NoliLayer3");
        }

        private void DestroyNoliRangedMusic(bool broadcast)
        {
            int mid = noliMusicAssetId;
            noliMusicAssetId = -1;
            if (mid < 0) return;
            if (broadcast && PhotonNetwork.InRoom && IsLocalAdmin)
            {
                BroadcastDualAssetCmd("asset-destroy", mid);
            }
            else
            {
                if (spawnedAssets.TryGetValue(mid, out var go) && go != null) Destroy(go);
                spawnedAssets.Remove(mid);
                consoleAssetRecords.Remove(mid);
            }
        }

        private void StopNoliStar(bool broadcast)
        {
            NoliStarEnabled = false;
            noliState = NoliStarState.Idle;
            noliPrevTriggerHeld = false;
            DestroyNoliAimIndicator();
            int sid = noliStarAssetId;
            noliStarAssetId = -1;
            if (sid >= 0)
            {
                if (broadcast && PhotonNetwork.InRoom && IsLocalAdmin)
                {
                    BroadcastDualAssetCmd("asset-destroy", sid);
                }
                else
                {
                    if (spawnedAssets.TryGetValue(sid, out var go) && go != null) Destroy(go);
                    spawnedAssets.Remove(sid);
                    consoleAssetRecords.Remove(sid);
                }
            }
            DestroyNoliRangedMusic(broadcast);
            if (broadcast && PhotonNetwork.InRoom && IsLocalAdmin)
                FlushOutgoing();
        }

        private void EnsureNoliAimIndicator()
        {
            if (noliAimIndicator != null) return;
            noliAimIndicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            noliAimIndicator.name = "YellowBotMenu_NoliAim";
            noliAimIndicator.transform.localScale = Vector3.one * 0.05f;
            var col = noliAimIndicator.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var ren = noliAimIndicator.GetComponent<Renderer>();
            if (ren != null)
            {
                Shader sh = GetGuiShader();
                if (sh != null) ren.material = new Material(sh);
                ren.material.color = Color.white;
            }
            DontDestroyOnLoad(noliAimIndicator);
        }

        private void DestroyNoliAimIndicator()
        {
            if (noliAimIndicator != null)
            {
                Destroy(noliAimIndicator);
                noliAimIndicator = null;
            }
        }

        private Vector3 GetNoliHoverPosition()
        {
            var tagger = GorillaTagger.Instance;
            if (tagger == null) return Vector3.zero;
            switch (NoliStarPlacementMode)
            {
                case 1:
                    return tagger.leftHandTransform != null ? tagger.leftHandTransform.position + Vector3.up * 0.2f : Vector3.zero;
                case 2:
                    return tagger.headCollider != null ? tagger.headCollider.transform.position + Vector3.up * (NoliStarSilent ? 0.4f : 0.3f) : Vector3.zero;
                default:
                    return tagger.rightHandTransform != null ? tagger.rightHandTransform.position + Vector3.up * 0.2f : Vector3.zero;
            }
        }

        private void TickNoliStar(float now)
        {
            if (!IsLocalAdmin || !NoliStarEnabled || noliStarAssetId < 0 || GorillaTagger.Instance == null)
                return;

            var tagger = GorillaTagger.Instance;
            var poller = ControllerInputPoller.instance;
            Vector3 hoverPos = GetNoliHoverPosition();

            bool useLeftInput = NoliStarPlacementMode == 1;
            bool vrGrab = poller != null && (useLeftInput ? poller.leftGrab : poller.rightGrab);
            float vrTrig = poller != null ? (useLeftInput ? poller.leftControllerIndexFloat : poller.rightControllerIndexFloat) : 0f;
            bool pcAimHeld = BananaKeybinds.IsHeld(BindAction.AdminItemUseHold);
            bool aimHeld = (vrGrab && vrTrig > 0.5f) || pcAimHeld;

            int layerMask = ~0;
            try
            {
                if (GorillaLocomotion.GTPlayer.Instance != null)
                    layerMask = GorillaLocomotion.GTPlayer.Instance.locomotionEnabledLayers.value;
            }
            catch { }

            switch (noliState)
            {
                case NoliStarState.Idle:
                    noliStarPos = hoverPos;
                    noliStarRot = Quaternion.Euler(Time.time * 32f, Time.time * 10f, Time.time * 47f);
                    if (aimHeld)
                    {
                        noliState = NoliStarState.Aiming;
                    }
                    break;

                case NoliStarState.Aiming:
                    noliStarPos = hoverPos;
                    noliStarRot = Quaternion.Euler(Time.time * 32f, Time.time * 10f, Time.time * 47f);
                    if (tagger.headCollider != null)
                    {
                        Vector3 headPos = tagger.headCollider.transform.position;
                        Vector3 headFwd = tagger.headCollider.transform.forward;
                        if (Physics.Raycast(headPos, headFwd, out RaycastHit aimHit, 512f, layerMask))
                            noliAimPoint = aimHit.point;
                        else
                            noliAimPoint = headPos + headFwd * 50f;
                        EnsureNoliAimIndicator();
                        if (noliAimIndicator != null) noliAimIndicator.transform.position = noliAimPoint;
                    }
                    if (!aimHeld && noliPrevTriggerHeld)
                    {
                        DestroyNoliAimIndicator();
                        Vector3 dir = noliAimPoint - noliStarPos;
                        noliThrowDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : (tagger.headCollider != null ? tagger.headCollider.transform.forward : Vector3.forward);
                        noliThrowStartTime = now;
                        noliState = NoliStarState.Throwing;
                        BroadcastDualAssetCmd("asset-playanimation", noliStarAssetId, "Model", "Throw");
                        if (!NoliStarSilent)
                            BroadcastDualAssetCmd("asset-playsound", noliStarAssetId, "Model", "ThrowStar");
                    }
                    break;

                case NoliStarState.Throwing:
                    noliStarPos += noliThrowDir * (15f * Time.deltaTime);
                    noliStarRot = Quaternion.Euler(Time.time * 239f, Time.time * 201f, Time.time * 170f);
                    bool wallHit = Physics.Raycast(noliStarPos, noliThrowDir, 0.5f, layerMask);
                    bool directPlayerHit = false;
                    var flyRigs = VRRigCache.ActiveRigs;
                    if (flyRigs != null)
                    {
                        foreach (var rig in flyRigs)
                        {
                            if (rig == null || rig.isLocal || rig.Creator == null) continue;
                            if (Vector3.Distance(noliStarPos, rig.transform.position) < 1.15f ||
                                (rig.headMesh != null && Vector3.Distance(noliStarPos, rig.headMesh.transform.position) < 0.85f))
                            {
                                directPlayerHit = true;
                                break;
                            }
                        }
                    }
                    if (wallHit || directPlayerHit || (now - noliThrowStartTime) > 8f)
                    {
                        noliState = NoliStarState.Exploding;
                        noliRespawnTime = now + 3f;
                        BroadcastDualAssetCmd("asset-playanimation", noliStarAssetId, "Model", "Explode");
                        bool hitAny = directPlayerHit;
                        if (flyRigs != null)
                        {
                            foreach (var rig in flyRigs)
                            {
                                if (rig == null || rig.isLocal || rig.Creator == null) continue;
                                if (Vector3.Distance(noliStarPos, rig.transform.position) <= 2.32775f)
                                {
                                    hitAny = true;
                                    KickMenuUser(rig.Creator.UserId ?? "", rig.Creator.NickName, rig.Creator.ActorNumber, silent: true);
                                }
                            }
                        }
                        if (!NoliStarSilent)
                            BroadcastDualAssetCmd("asset-playsound", noliStarAssetId, "Model", hitAny ? "KillStar" : "BreakStar");
                    }
                    break;

                case NoliStarState.Exploding:
                    if (now >= noliRespawnTime)
                    {
                        noliState = NoliStarState.Idle;
                        noliStarPos = hoverPos;
                        BroadcastDualAssetCmd("asset-playanimation", noliStarAssetId, "Model", "Default");
                        if (!NoliStarSilent)
                            BroadcastDualAssetCmd("asset-playsound", noliStarAssetId, "Model", "StarSpawn");
                    }
                    break;
            }

            noliPrevTriggerHeld = aimHeld;

            if (spawnedAssets.TryGetValue(noliStarAssetId, out var starGo) && starGo != null)
                starGo.transform.SetPositionAndRotation(noliStarPos, noliStarRot);

            if (now >= noliNextNetSyncAt)
            {
                noliNextNetSyncAt = now + 0.05f;
                BroadcastDualAssetCmd("asset-setposition", noliStarAssetId, noliStarPos);
                BroadcastDualAssetCmd("asset-setrotation", noliStarAssetId, noliStarRot);
            }
        }

        // Visuals: Lightning, Lasers, Crowns, Tracers, Remote Animated Guns, Toast

        private void SpawnLightningStrike(Vector3 pos)
        {
            const int segs = 12;
            Vector3[] pts = new Vector3[segs];
            Vector3 top = pos + new Vector3(UnityEngine.Random.Range(-1.2f, 1.2f), 26f, UnityEngine.Random.Range(-1.2f, 1.2f));
            pts[0] = top;
            for (int i = 1; i < segs - 1; i++)
            {
                float t = i / (float)(segs - 1);
                pts[i] = Vector3.Lerp(top, pos, t) + new Vector3(UnityEngine.Random.Range(-0.9f, 0.9f), 0f, UnityEngine.Random.Range(-0.9f, 0.9f));
            }
            pts[segs - 1] = pos;

            // Upstream Seralyth/GTConsole dual-layer bolt: cyan outer glow + crisp white core
            var outerGo = new GameObject("YellowBotMenu_LightningOuter");
            DontDestroyOnLoad(outerGo);
            var lrOuter = outerGo.AddComponent<LineRenderer>();
            lrOuter.useWorldSpace = true;
            lrOuter.positionCount = segs;
            lrOuter.SetPositions(pts);
            lrOuter.startWidth = 0.25f;
            lrOuter.endWidth = 0.14f;
            if (GetGuiShader() != null) lrOuter.material = new Material(GetGuiShader());
            Color outerCol = Color.cyan;
            lrOuter.startColor = outerCol;
            lrOuter.endColor = outerCol;
            tempLines.Add(new TimedLine { Line = lrOuter, Color = outerCol, Age = 0f, Life = 0.38f });

            var innerGo = new GameObject("YellowBotMenu_LightningInner");
            DontDestroyOnLoad(innerGo);
            var lrInner = innerGo.AddComponent<LineRenderer>();
            lrInner.useWorldSpace = true;
            lrInner.positionCount = segs;
            lrInner.SetPositions(pts);
            lrInner.startWidth = 0.14f;
            lrInner.endWidth = 0.06f;
            if (GetGuiShader() != null)
            {
                var matIn = new Material(GetGuiShader());
                matIn.renderQueue = (lrOuter.material != null ? lrOuter.material.renderQueue : 3000) + 1;
                lrInner.material = matIn;
            }
            lrInner.startColor = Color.white;
            lrInner.endColor = Color.white;
            tempLines.Add(new TimedLine { Line = lrInner, Color = Color.white, Age = 0f, Life = 0.38f });

            var lGo = new GameObject("YellowBotMenu_LightningFlash");
            DontDestroyOnLoad(lGo);
            lGo.transform.position = pos + Vector3.up * 0.6f;
            var lt = lGo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.shadows = LightShadows.None;
            lt.color = new Color(0.65f, 0.95f, 1.0f, 1f);
            lt.range = 18f;
            lt.intensity = 6.5f;
            tempLights.Add(lGo);

            try { VRRig.LocalRig?.PlayHandTapLocal(68, false, 0.22f); } catch { }
            PlaySfxAt(thunderClip, pos, 0.72f);
        }

        private void SpawnTempLine(Vector3 p0, Vector3 p1, Color col, float width, float duration)
        {
            var go = new GameObject("YellowBotMenu_TempBeam");
            DontDestroyOnLoad(go);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, p0);
            lr.SetPosition(1, p1);
            lr.startWidth = width;
            lr.endWidth = width;
            if (GetGuiShader() != null) lr.material = new Material(GetGuiShader());
            lr.startColor = col;
            lr.endColor = col;
            tempLines.Add(new TimedLine { Line = lr, Color = col, Age = 0f, Life = duration });
        }

        private void UpdateRemoteLaser(int actorNr, bool show, bool rightHand)
        {
            if (!show)
            {
                if (activeLasers.TryGetValue(actorNr, out var old) && old != null) Destroy(old.gameObject);
                activeLasers.Remove(actorNr);
                if (activeLaserCores.TryGetValue(actorNr, out var oldC) && oldC != null) Destroy(oldC.gameObject);
                activeLaserCores.Remove(actorNr);
                return;
            }
            VRRig rig = FindAdminRigByActor(actorNr);
            if (rig == null) return;
            if (!activeLasers.TryGetValue(actorNr, out var lr) || lr == null)
            {
                var go = new GameObject($"YellowBotMenu_AdminLaser_{actorNr}");
                DontDestroyOnLoad(go);
                lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.085f;
                lr.endWidth = 0.085f;
                if (GetGuiShader() != null) lr.material = new Material(GetGuiShader());
                lr.startColor = Color.red;
                lr.endColor = MenuConfig.NeonYellow;
                activeLasers[actorNr] = lr;
            }
            if (!activeLaserCores.TryGetValue(actorNr, out var lrCore) || lrCore == null)
            {
                var cGo = new GameObject($"YellowBotMenu_AdminLaserCore_{actorNr}");
                DontDestroyOnLoad(cGo);
                lrCore = cGo.AddComponent<LineRenderer>();
                lrCore.useWorldSpace = true;
                lrCore.positionCount = 2;
                lrCore.startWidth = 0.038f;
                lrCore.endWidth = 0.038f;
                if (GetGuiShader() != null)
                {
                    var mCore = new Material(GetGuiShader());
                    mCore.renderQueue = (lr.material != null ? lr.material.renderQueue : 3000) + 1;
                    lrCore.material = mCore;
                }
                lrCore.startColor = Color.white;
                lrCore.endColor = Color.white;
                activeLaserCores[actorNr] = lrCore;
            }
            Transform hand = GetAdminHandTransform(actorNr, !rightHand);
            if (hand != null)
            {
                Vector3 dir = rightHand ? hand.right : -hand.right;
                Vector3 startPos = hand.position;
                Vector3 endPos = startPos + dir * 45f;
                if (Physics.Raycast(startPos + dir * 0.15f, dir, out var hit, 128f))
                {
                    endPos = hit.point;
                    if (Time.frameCount % 6 == 0)
                        SpawnTempSparkBurst(endPos, hit.normal, MenuConfig.NeonYellow, 2, 2.2f, 0.035f, 0.25f);
                }
                lr.SetPosition(0, startPos);
                lr.SetPosition(1, endPos);
                lrCore.SetPosition(0, startPos);
                lrCore.SetPosition(1, endPos);
            }
        }

        private void SetRemoteGunEquip(int actorNr, bool equipped, bool leftHand, string bundleName = "console.main1:Pistol")
        {
            int key = actorNr * 2 + (leftHand ? 1 : 0);
            if (!equipped)
            {
                if (remoteGuns.TryGetValue(key, out var existing))
                {
                    existing.Equipped = false;
                    existing.Rig?.SetVisible(false);
                }
                return;
            }
            if (!remoteGuns.TryGetValue(key, out var st))
            {
                st = new RemoteGunState { Rig = new AnimatedGunRig($"YellowBotMenu_RemoteGun_{actorNr}_{(leftHand ? "L" : "R")}", isRemote: true) };
                remoteGuns[key] = st;
            }
            st.Equipped = true;
            st.LeftHand = leftHand;
            st.LastSync = Time.realtimeSinceStartup;
            string wantBundle = string.IsNullOrWhiteSpace(bundleName) ? "gun" : bundleName.Trim().ToLowerInvariant();
            if (!string.Equals(st.Rig.AttachedBundleName, wantBundle, StringComparison.OrdinalIgnoreCase))
            {
                var captured = st.Rig;
                var capturedState = st;
                EnsureGunModelLoaded(wantBundle, prefab =>
                {
                    if (capturedState != null) capturedState.LastSync = Time.realtimeSinceStartup;
                    captured?.AttachCustomModel(prefab, wantBundle, GetBundleAudioClips(wantBundle));
                });
            }
        }

        private void FireRemoteGun(int actorNr, bool leftHand, Vector3 hitPos, Vector3 hitNorm, Color color, string bundleName = "console.main1:Pistol")
        {
            SetRemoteGunEquip(actorNr, true, leftHand, bundleName);
            int key = actorNr * 2 + (leftHand ? 1 : 0);
            if (remoteGuns.TryGetValue(key, out var st) && st.Rig != null)
            {
                VRRig rig = FindAdminRigByActor(actorNr);
                if (rig != null)
                {
                    Transform hand = GetAdminHandTransform(actorNr, leftHand);
                    if (hand != null && st.Rig.HasCustomModel)
                    {
                        st.Rig.AttachToHandAnchor(hand, color, true);
                        st.Rig.SetVisible(true);
                    }
                }
                if (st.Rig.HasCustomModel)
                    st.Rig.Fire(hitPos, hitNorm, color);
            }
        }

        private void TickRemoteGuns(float dt, float now)
        {
            if (remoteGuns.Count == 0) return;
            foreach (var kv in remoteGuns)
            {
                var st = kv.Value;
                if (st?.Rig == null) continue;
                st.Rig.TickEffects(dt);
                if (!st.Equipped || !st.Rig.HasCustomModel)
                {
                    st.Rig.SetVisible(false);
                    continue;
                }
                int actorNr = kv.Key / 2;
                VRRig rig = FindAdminRigByActor(actorNr);
                if (rig == null)
                {
                    st.Rig.SetVisible(false);
                    continue;
                }
                Transform hand = GetAdminHandTransform(actorNr, st.LeftHand);
                if (hand == null) continue;
                st.Rig.AttachToHandAnchor(hand, MenuConfig.NeonYellow, false);
                st.Rig.SetVisible(true);
            }
        }

        private void TickTempEffects(float dt)
        {
            if (tempLines.Count == 0 && tempLights.Count == 0 && tempSparks.Count == 0) return;
            for (int i = tempLines.Count - 1; i >= 0; i--)
            {
                var tl = tempLines[i];
                tl.Age += dt;
                if (tl.Line == null || tl.Age >= tl.Life)
                {
                    if (tl.Line != null)
                    {
                        if (tl.Line.material != null) Destroy(tl.Line.material);
                        Destroy(tl.Line.gameObject);
                    }
                    tempLines.RemoveAt(i);
                    continue;
                }
                float u = 1f - Mathf.Clamp01(tl.Age / tl.Life);
                Color c = tl.Color;
                c.a = u;
                tl.Line.startColor = c;
                tl.Line.endColor = c;
            }
            for (int i = tempLights.Count - 1; i >= 0; i--)
            {
                var go = tempLights[i];
                if (go == null) { tempLights.RemoveAt(i); continue; }
                var lt = go.GetComponent<Light>();
                if (lt == null || lt.intensity <= 0.1f) { Destroy(go); tempLights.RemoveAt(i); continue; }
                lt.intensity = Mathf.MoveTowards(lt.intensity, 0f, dt * 28f);
            }
            for (int i = tempSparks.Count - 1; i >= 0; i--)
            {
                var sp = tempSparks[i];
                sp.Age += dt;
                if (sp.Go == null || sp.Age >= sp.Life)
                {
                    if (sp.Go != null)
                    {
                        var rOld = sp.Go.GetComponent<Renderer>();
                        if (rOld != null && rOld.material != null) Destroy(rOld.material);
                        Destroy(sp.Go);
                    }
                    tempSparks.RemoveAt(i);
                    continue;
                }
                sp.Vel += Physics.gravity * 0.45f * dt;
                sp.Go.transform.position += sp.Vel * dt;
                float u = 1f - Mathf.Clamp01(sp.Age / sp.Life);
                var r = sp.Go.GetComponent<Renderer>();
                if (r != null && r.material != null)
                {
                    Color c = sp.BaseColor;
                    c.a = u;
                    r.material.color = c;
                }
            }
        }

        private void SpawnTempSparkBurst(Vector3 pos, Vector3 dir, Color color, int count, float speed, float size, float life)
        {
            Shader sh = GetGuiShader();
            Vector3 dNorm = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.up;
            for (int i = 0; i < count; i++)
            {
                if (tempSparks.Count >= 48)
                {
                    var old = tempSparks[0];
                    if (old?.Go != null)
                    {
                        var ro = old.Go.GetComponent<Renderer>();
                        if (ro != null && ro.material != null) Destroy(ro.material);
                        Destroy(old.Go);
                    }
                    tempSparks.RemoveAt(0);
                }
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "YellowBotMenu_ItemSpark";
                DontDestroyOnLoad(go);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                go.transform.position = pos;
                go.transform.localScale = Vector3.one * (size * UnityEngine.Random.Range(0.7f, 1.3f));
                var r = go.GetComponent<Renderer>();
                if (r != null)
                {
                    if (sh != null) r.material = new Material(sh);
                    r.material.color = color;
                }
                Vector3 spread = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-0.4f, 1f), UnityEngine.Random.Range(-1f, 1f));
                tempSparks.Add(new TempSpark
                {
                    Go = go,
                    Vel = (dNorm * speed + spread * (speed * 0.6f)),
                    BaseColor = color,
                    Age = 0f,
                    Life = life * UnityEngine.Random.Range(0.75f, 1.25f)
                });
            }
        }

        private IEnumerator ResetPistolAnimAfterDelay(AdminHandItemState st, Animator an, int seq, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (st != null && st.PistolResetSeq != seq) yield break;
            if (an != null && an.isActiveAndEnabled)
            {
                try { an.Play("Default", 0, 0f); } catch { }
            }
        }

        private void TriggerAdminHandItemUse(int actorNr, string bundleName, Vector3 pos, Vector3 fwd)
        {
            string specKey = (bundleName ?? "").Trim();
            string bn = specKey.ToLowerInvariant();
            if (adminHandItems.TryGetValue(actorNr, out var st) && st?.Root != null)
            {
                st.UseKick = 1f;
                bool hasSpec = AdminHoldableSpecs.TryGetValue(specKey, out HoldableSpec spec);

                // Exact Pixelyth Coin Flip: CoinHolder -> "Heads"/"Tails" + "flip"
                if (string.Equals(specKey, "console.main1:Coin", StringComparison.OrdinalIgnoreCase))
                {
                    var coinAnim = FindChildAnimator(st.Root, "CoinHolder");
                    if (coinAnim != null && coinAnim.isActiveAndEnabled)
                    {
                        try { coinAnim.Play(UnityEngine.Random.Range(0, 2) == 0 ? "Heads" : "Tails"); } catch { }
                    }
                    if (PlayAssetChildSound(st.Root, "console.main1", "CoinHolder", "flip", pos, 0.80f, false, st.ItemSfxSource))
                        return;
                }

                // Exact Pixelyth Pistol Shoot: Model/"Shoot" -> "Default" + pistolshoot gunfire ONLY (no bomb explosion, no random tracks!)
                if (string.Equals(specKey, "console.main1:Pistol", StringComparison.OrdinalIgnoreCase))
                {
                    var pAnim = FindChildAnimator(st.Root, "Model");
                    if (pAnim != null && pAnim.isActiveAndEnabled)
                    {
                        try
                        {
                            int seq = ++st.PistolResetSeq;
                            pAnim.Play("Shoot", 0, 0f);
                            pAnim.Update(0f);
                            StartCoroutine(ResetPistolAnimAfterDelay(st, pAnim, seq, 0.38f));
                        }
                        catch { }
                    }
                    PlayAssetChildSound(st.Root, "console.main1", "Model", "pistolshoot", pos, 0.85f, false, st.ItemSfxSource);
                    return;
                }

                // Exact Pixelyth UseAnimChild/UseAnimState & UseSoundChild/UseSoundClip triggers
                bool playedChild = false;
                if (hasSpec && !string.IsNullOrEmpty(spec.UseAnimChild) && !string.IsNullOrEmpty(spec.UseAnimState))
                {
                    var cAnim = FindChildAnimator(st.Root, spec.UseAnimChild);
                    if (cAnim != null && cAnim.isActiveAndEnabled)
                    {
                        try { cAnim.Play(spec.UseAnimState); } catch { }
                    }
                }
                if (hasSpec && (!string.IsNullOrEmpty(spec.UseSoundChild) || !string.IsNullOrEmpty(spec.UseSoundClip)))
                {
                    string sndClip = spec.UseSoundClip;
                    if (string.Equals(specKey, "rbsword", StringComparison.OrdinalIgnoreCase))
                        sndClip = $"Swing{UnityEngine.Random.Range(1, 3)}";
                    playedChild = PlayAssetChildSound(st.Root, specKey, spec.UseSoundChild, sndClip, pos, 0.80f, false, st.ItemSfxSource);
                }

                for (int i = 0; i < st.Animators.Length; i++)
                {
                    var an = st.Animators[i];
                    if (an == null || !an.isActiveAndEnabled) continue;
                    try
                    {
                        bool fired = false;
                        foreach (var pr in an.parameters)
                        {
                            if (pr.type == AnimatorControllerParameterType.Trigger &&
                                (pr.name.IndexOf("fire", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 pr.name.IndexOf("swing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 pr.name.IndexOf("use", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 pr.name.IndexOf("attack", StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                an.SetTrigger(pr.nameHash);
                                fired = true;
                            }
                        }
                        if (!fired) an.Play(0, 0, 0f);
                    }
                    catch { }
                }
                for (int i = 0; i < st.LegacyAnims.Length; i++)
                {
                    var la = st.LegacyAnims[i];
                    if (la == null || !la.isActiveAndEnabled) continue;
                    try { la.Stop(); la.Play(); } catch { }
                }
                for (int i = 0; i < st.Particles.Length; i++)
                {
                    var ps = st.Particles[i];
                    if (ps == null) continue;
                    try { ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); ps.Play(true); } catch { }
                }
                bool isMultiBundle = IsMultiAssetBundle(specKey);
                bool playedOwn = playedChild;
                if (!playedOwn && !isMultiBundle)
                {
                    for (int i = 0; i < st.AudioSources.Length; i++)
                    {
                        var aud = st.AudioSources[i];
                        if (aud == null || aud == st.ItemSfxSource || !aud.isActiveAndEnabled || aud.clip == null) continue;
                        if (aud.loop || aud.clip.length <= 0.02f || aud.clip.length > 4.5f || IsLongOrLoopingAdminClip(aud.clip, aud.gameObject.name)) continue;
                        try { aud.loop = false; aud.pitch = UnityEngine.Random.Range(0.94f, 1.06f); aud.PlayOneShot(aud.clip); playedOwn = true; } catch { }
                    }
                }
                if (!playedOwn && !isMultiBundle && st.BundleClips != null && st.BundleClips.Length > 0)
                {
                    AudioClip bc = PickShortAdminSfxClip(st.BundleClips, preferUseSound: true);
                    if (bc != null)
                    {
                        if (st.ItemSfxSource != null)
                        {
                            try { st.ItemSfxSource.pitch = UnityEngine.Random.Range(0.95f, 1.05f); st.ItemSfxSource.PlayOneShot(bc, 0.80f); playedOwn = true; } catch { }
                        }
                        else
                        {
                            PlaySfxAt(bc, pos, 0.80f);
                            playedOwn = true;
                        }
                    }
                }
                // Only play the repository bundle's own animations, particles & sounds (no fake lines/sparks/SFX).
            }
        }

        private void TickAdminHandItems(float dt)
        {
            // Intentionally empty: repository holdables stay 100% locked to their exact hand transform
            // with zero artificial spinning, bobbing, or rescaling.
        }

        private void TickAdminBadges()
        {
            try
            {
                badgeSeenCache.Clear();
                if (ownerBananaTexture == null)
                    ownerBananaTexture = LoadEmbeddedTexture("YellowBotMenu.Resources.owner_banana.png");

                Transform camTf = Camera.main != null ? Camera.main.transform : null;
                Transform tagHeadTf = GorillaTagger.Instance?.headCollider != null ? GorillaTagger.Instance.headCollider.transform : camTf;
                Vector3 camPos = tagHeadTf != null ? tagHeadTf.position : Vector3.zero;
                Vector3 camFwd = tagHeadTf != null ? tagHeadTf.forward : Vector3.forward;

                // Always show the local admin/owner badge above their own head (works offline in Stump AND inside Photon rooms!)
                if (IsLocalAdmin && !HideAdminCrown)
                {
                    VRRig localRig = VRRig.LocalRig ?? GorillaTagger.Instance?.offlineVRRig;
                    Transform localHead = (localRig != null && localRig.headMesh != null) ? localRig.headMesh.transform : tagHeadTf;
                    if (localHead != null)
                    {
                        float sc = localRig != null ? Mathf.Max(0.3f, localRig.scaleFactor) : 1f;
                        Color rCol = localRig != null ? localRig.playerColor : MenuConfig.NeonYellow;
                        UpdateSingleAdminBadge(LocalCrownKey, GetLocalUserId(), isLocal: true, localHead, sc, rCol, camPos, camFwd);
                    }
                }

                // Remote admins inside the active Photon room
                if (PhotonNetwork.InRoom)
                {
                    var players = PhotonNetwork.PlayerList;
                    if (players != null)
                    {
                        for (int i = 0; i < players.Length; i++)
                        {
                            var p = players[i];
                            if (p == null || p.IsLocal || string.IsNullOrEmpty(p.UserId) || !IsAdmin(p.UserId)) continue;
                            VRRig rig = FindAdminRigByActor(p.ActorNumber);
                            if (rig == null || rig.headMesh == null) continue;
                            UpdateSingleAdminBadge(p.ActorNumber, p.UserId, isLocal: false, rig.headMesh.transform, Mathf.Max(0.3f, rig.scaleFactor), rig.playerColor, camPos, camFwd);
                        }
                    }
                }

                if (adminCrowns.Count > badgeSeenCache.Count)
                {
                    badgeRemoveCache.Clear();
                    foreach (var kv in adminCrowns)
                    {
                        if (!badgeSeenCache.Contains(kv.Key))
                        {
                            if (kv.Value?.Go != null) Destroy(kv.Value.Go);
                            if (kv.Value?.Mat != null) Destroy(kv.Value.Mat);
                            if (kv.Value?.NameCanvasGo != null) Destroy(kv.Value.NameCanvasGo);
                            badgeRemoveCache.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < badgeRemoveCache.Count; i++)
                        adminCrowns.Remove(badgeRemoveCache[i]);
                }
            }
            catch { }
        }

        private float GetIndicatorDistance(int rigKey)
        {
            if (lastIndicatorFrame != Time.frameCount)
            {
                lastIndicatorFrame = Time.frameCount;
                indicatorFrameCounts.Clear();
            }
            indicatorFrameCounts.TryGetValue(rigKey, out int count);
            count++;
            indicatorFrameCounts[rigKey] = count;
            return 0.68f + (count - 1) * 0.42f;
        }

        private void UpdateSingleAdminBadge(int key, string userId, bool isLocal, Transform headTf, float sc, Color rigColor, Vector3 camPos, Vector3 camFwd)
        {
            badgeSeenCache.Add(key);
            bool isOwner = IsOwnerAdmin(userId);
            bool isSuper = IsSuperAdmin(userId);
            if (!adminCrowns.TryGetValue(key, out var entry) || entry == null || entry.Go == null)
            {
                var crown = BuildAdminCrown(isSuper, out GameObject nameCanvasGo, out Text nameLabel);
                var ren = crown.GetComponent<Renderer>();
                entry = new AdminCrownEntry
                {
                    Go = crown,
                    Ren = ren,
                    Mat = ren != null ? ren.material : null,
                    NameCanvasGo = nameCanvasGo,
                    NameLabel = nameLabel
                };
                adminCrowns[key] = entry;
            }
            if (!entry.Go.activeSelf) entry.Go.SetActive(true);

            Texture2D desiredTex = null;
            if (entry.Mat != null)
            {
                if (!isLocal && remoteAdminBadgeIndices.TryGetValue(key, out int remoteIdx) &&
                    remoteIdx >= 0 && remoteIdx < AdminBadgeIconPaths.Length)
                {
                    string rPath = AdminBadgeIconPaths[remoteIdx];
                    if (badgeIconTextures.TryGetValue(rPath, out Texture2D rt) && rt != null)
                        desiredTex = rt;
                    else
                        EnsureBadgeIconLoaded(rPath);
                }
                if (desiredTex == null)
                    desiredTex = (isOwner && ownerBananaTexture != null) ? ownerBananaTexture : adminCrownTexture;
                if (desiredTex != null)
                {
                    if (entry.Mat.mainTexture != desiredTex)
                        entry.Mat.mainTexture = desiredTex;
                    if (entry.Mat.HasProperty("_BaseMap") && entry.Mat.GetTexture("_BaseMap") != desiredTex)
                        entry.Mat.SetTexture("_BaseMap", desiredTex);
                }
                Color desiredCol = (desiredTex != null && desiredTex == ownerBananaTexture)
                    ? Color.white
                    : (isSuper ? MenuConfig.CyberGold : rigColor);
                entry.Mat.color = desiredCol;
                if (entry.Mat.HasProperty("_BaseColor"))
                    entry.Mat.SetColor("_BaseColor", desiredCol);
            }

            float dist = GetIndicatorDistance(key);
            Vector3 pos = headTf.position + Vector3.up * (dist * sc);
            entry.Go.transform.position = pos;
            entry.Go.transform.localScale = new Vector3(0.42f, 0.42f, 1f) * sc;

            Quaternion faceRot;
            if (isLocal)
            {
                Vector3 fwd = camFwd;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.0001f)
                {
                    fwd = headTf.forward;
                    fwd.y = 0f;
                }
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                faceRot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            }
            else
            {
                Vector3 toCam = camPos - pos;
                toCam.y = 0f;
                faceRot = toCam.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(-toCam.normalized, Vector3.up)
                    : Quaternion.identity;
            }
            entry.Go.transform.rotation = faceRot;

            // Hide floating role nameplate when showing the Owner Banana icon
            bool showingOwnerBanana = isOwner || (desiredTex != null && desiredTex == ownerBananaTexture);
            if (entry.NameCanvasGo != null && entry.NameLabel != null)
            {
                if (showingOwnerBanana)
                {
                    if (entry.NameCanvasGo.activeSelf) entry.NameCanvasGo.SetActive(false);
                }
                else
                {
                    if (!entry.NameCanvasGo.activeSelf) entry.NameCanvasGo.SetActive(true);
                    string roleText;
                    if (isSuper) roleText = "SUPER ADMIN";
                    else if (Administrators.TryGetValue(userId, out string admName) && !string.IsNullOrWhiteSpace(admName))
                        roleText = admName.Length > 18 ? admName.Substring(0, 18) : admName;
                    else roleText = "ADMIN";

                    if (entry.NameLabel.text != roleText) entry.NameLabel.text = roleText;
                    entry.NameLabel.color = isSuper ? MenuConfig.CyberGold : rigColor;
                    entry.NameCanvasGo.transform.position = pos + Vector3.up * (0.28f * sc);
                    entry.NameCanvasGo.transform.localScale = Vector3.one * (0.0024f * sc);
                    entry.NameCanvasGo.transform.rotation = faceRot;
                }
            }
        }

        private GameObject BuildAdminCrown(bool isSuper, out GameObject nameCanvasGo, out Text nameLabel)
        {
            var crownObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            crownObj.name = isSuper ? "YellowBotMenu_SuperAdminCrown2D" : "YellowBotMenu_AdminCrown2D";
            DontDestroyOnLoad(crownObj);
            var col = crownObj.GetComponent<Collider>();
            if (col != null) Destroy(col);

            if (adminCrownMaterial == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? GetGuiShader();
                adminCrownMaterial = new Material(sh)
                {
                    mainTexture = ownerBananaTexture ?? adminCrownTexture
                };
                if (adminCrownMaterial.HasProperty("_Surface")) adminCrownMaterial.SetFloat("_Surface", 1f);
                if (adminCrownMaterial.HasProperty("_Blend")) adminCrownMaterial.SetFloat("_Blend", 0f);
                if (adminCrownMaterial.HasProperty("_SrcBlend")) adminCrownMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (adminCrownMaterial.HasProperty("_DstBlend")) adminCrownMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (adminCrownMaterial.HasProperty("_ZWrite")) adminCrownMaterial.SetFloat("_ZWrite", 0f);
                adminCrownMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                adminCrownMaterial.renderQueue = (int)RenderQueue.Transparent;
            }
            else if (adminCrownTexture != null && adminCrownMaterial.mainTexture != adminCrownTexture)
            {
                adminCrownMaterial.mainTexture = adminCrownTexture;
            }

            var r = crownObj.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.material = new Material(adminCrownMaterial);
                r.material.color = isSuper ? MenuConfig.CyberGold : MenuConfig.NeonYellow;
            }

            nameCanvasGo = new GameObject("YellowBotMenu_AdminNameCanvas");
            DontDestroyOnLoad(nameCanvasGo);
            var cv = nameCanvasGo.AddComponent<Canvas>();
            cv.renderMode = RenderMode.WorldSpace;
            cv.sortingOrder = 450;
            var cvRt = nameCanvasGo.GetComponent<RectTransform>();
            cvRt.sizeDelta = new Vector2(220f, 44f);
            nameCanvasGo.transform.localScale = Vector3.one * 0.0024f;

            var tGo = new GameObject("Label");
            tGo.transform.SetParent(cvRt, false);
            var tRt = tGo.AddComponent<RectTransform>();
            tRt.sizeDelta = new Vector2(220f, 44f);
            nameLabel = tGo.AddComponent<Text>();
            nameLabel.font = cachedFont;
            nameLabel.fontSize = 24;
            nameLabel.fontStyle = FontStyle.Bold;
            nameLabel.alignment = TextAnchor.MiddleCenter;
            nameLabel.color = isSuper ? MenuConfig.CyberGold : MenuConfig.NeonYellow;
            nameLabel.raycastTarget = false;
            var outline = tGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            return crownObj;
        }

        private void TickUserTracersAndNametags()
        {
            if (!IsLocalAdmin || (!MenuUserTracers && !MenuUserNametags) || !PhotonNetwork.InRoom)
            {
                if (anyUserOverlaysShown)
                {
                    foreach (var kv in tracerLines) if (kv.Value != null) kv.Value.gameObject.SetActive(false);
                    foreach (var kv in userNametags) if (kv.Value?.Go != null) kv.Value.Go.SetActive(false);
                    anyUserOverlaysShown = false;
                }
                return;
            }
            anyUserOverlaysShown = true;
            Transform rHand = GorillaTagger.Instance?.rightHandTransform;
            Vector3 start = rHand != null ? rHand.position : Vector3.zero;
            Camera cam = Camera.main;

            foreach (var kv in MenuUsers)
            {
                VRRig rig = FindRigByActor(kv.Value.ActorNumber);
                if (rig == null || rig.isLocal) continue;
                Color col = (kv.Value.Role == "owner" || kv.Value.Role == "super") ? MenuConfig.CyberGold : (kv.Value.Role == "admin" ? Color.red : MenuConfig.NeonYellow);

                if (MenuUserTracers && rHand != null)
                {
                    if (!tracerLines.TryGetValue(kv.Value.ActorNumber, out var lr) || lr == null)
                    {
                        var go = new GameObject($"YellowBotMenu_UserTracer_{kv.Value.ActorNumber}");
                        DontDestroyOnLoad(go);
                        lr = go.AddComponent<LineRenderer>();
                        lr.useWorldSpace = true;
                        lr.positionCount = 2;
                        lr.startWidth = 0.015f;
                        lr.endWidth = 0.015f;
                        if (GetGuiShader() != null) lr.material = new Material(GetGuiShader());
                        tracerLines[kv.Value.ActorNumber] = lr;
                    }
                    if (!lr.gameObject.activeSelf) lr.gameObject.SetActive(true);
                    lr.startColor = col;
                    lr.endColor = col;
                    lr.SetPosition(0, start);
                    lr.SetPosition(1, rig.transform.position);
                }

                if (MenuUserNametags && cam != null)
                {
                    if (!userNametags.TryGetValue(kv.Value.ActorNumber, out var entry) || entry == null || entry.Go == null)
                    {
                        var tag = new GameObject($"YellowBotMenu_UserTag_{kv.Value.ActorNumber}");
                        DontDestroyOnLoad(tag);
                        var cv = tag.AddComponent<Canvas>();
                        cv.renderMode = RenderMode.WorldSpace;
                        var rt = tag.GetComponent<RectTransform>();
                        rt.sizeDelta = new Vector2(260f, 52f);
                        tag.transform.localScale = Vector3.one * 0.0032f;
                        var tGo = new GameObject("Txt");
                        tGo.transform.SetParent(rt, false);
                        var trt = tGo.AddComponent<RectTransform>();
                        trt.sizeDelta = new Vector2(260f, 52f);
                        var txt = tGo.AddComponent<Text>();
                        txt.font = cachedFont;
                        txt.fontSize = 22;
                        txt.fontStyle = FontStyle.Bold;
                        txt.alignment = TextAnchor.MiddleCenter;
                        txt.raycastTarget = false;
                        entry = new UserNametagEntry { Go = tag, Label = txt };
                        userNametags[kv.Value.ActorNumber] = entry;
                    }
                    if (!entry.Go.activeSelf) entry.Go.SetActive(true);
                    if (entry.Label != null)
                    {
                        string roleTag = kv.Value.Role == "owner" ? " [OWNER / SA]" : (kv.Value.Role == "super" ? " [SA]" : (kv.Value.Role == "admin" ? " [AD]" : " [MENU]"));
                        string desired = $"{rig.Creator?.NickName ?? "User"}{roleTag}";
                        if (entry.Label.text != desired) entry.Label.text = desired;
                        entry.Label.color = col;
                    }
                    entry.Go.transform.position = rig.transform.position + Vector3.up * 0.92f;
                    entry.Go.transform.LookAt(cam.transform.position);
                    entry.Go.transform.Rotate(0f, 180f, 0f);
                }
            }
        }

        private void BuildToastHud()
        {
            toastCanvasObj = new GameObject("YellowBotMenu_ConsoleToast");
            DontDestroyOnLoad(toastCanvasObj);
            toastCanvas = toastCanvasObj.AddComponent<Canvas>();
            toastCanvas.renderMode = RenderMode.WorldSpace;
            toastCanvas.sortingOrder = 500;
            var rt = toastCanvasObj.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(540f, 188f);
            toastCanvasObj.transform.localScale = Vector3.one * 0.00108f;

            var bgGo = new GameObject("Bg");
            bgGo.transform.SetParent(rt, false);
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.sizeDelta = new Vector2(540f, 188f);
            toastBg = bgGo.AddComponent<Image>();
            toastBg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, 12);
            toastBg.type = Image.Type.Sliced;
            toastBg.color = config != null ? config.GetWindowImageTint() : new Color(0.140f, 0.122f, 0.198f, 0.88f);

            var bdGo = new GameObject("Border");
            bdGo.transform.SetParent(bgRt, false);
            var bdRt = bdGo.AddComponent<RectTransform>();
            bdRt.sizeDelta = new Vector2(540f, 188f);
            toastBorder = bdGo.AddComponent<Image>();
            toastBorder.sprite = MenuSprites.GetRoundBorder(12, 1.0f);
            toastBorder.type = Image.Type.Sliced;
            toastBorder.enabled = false;

            var txGo = new GameObject("Text");
            txGo.transform.SetParent(bgRt, false);
            var txRt = txGo.AddComponent<RectTransform>();
            txRt.sizeDelta = new Vector2(508f, 166f);
            toastText = txGo.AddComponent<Text>();
            toastText.font = cachedFont;
            toastText.fontSize = 16;
            toastText.lineSpacing = 1.18f;
            toastText.supportRichText = true;
            toastText.fontStyle = FontStyle.Normal;
            toastText.alignment = TextAnchor.LowerLeft;
            toastText.horizontalOverflow = HorizontalWrapMode.Wrap;
            toastText.verticalOverflow = VerticalWrapMode.Truncate;
            toastText.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
            toastText.raycastTarget = false;

            toastCanvasObj.SetActive(false);
        }

        private void BuildAnnounceHud()
        {
            announceCanvasObj = new GameObject("YellowBotMenu_AdminAnnounce");
            DontDestroyOnLoad(announceCanvasObj);
            announceCanvas = announceCanvasObj.AddComponent<Canvas>();
            announceCanvas.renderMode = RenderMode.WorldSpace;
            announceCanvas.sortingOrder = 510;
            var rt = announceCanvasObj.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(640f, 112f);
            announceCanvasObj.transform.localScale = Vector3.one * 0.00125f;

            var bgGo = new GameObject("Bg");
            bgGo.transform.SetParent(rt, false);
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.sizeDelta = new Vector2(640f, 112f);
            announceBg = bgGo.AddComponent<Image>();
            announceBg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, 12);
            announceBg.type = Image.Type.Sliced;
            announceBg.color = config != null ? config.GetWindowImageTint() : new Color(0.140f, 0.122f, 0.198f, 0.94f);

            var bdGo = new GameObject("Border");
            bdGo.transform.SetParent(bgRt, false);
            var bdRt = bdGo.AddComponent<RectTransform>();
            bdRt.sizeDelta = new Vector2(640f, 112f);
            announceBorder = bdGo.AddComponent<Image>();
            announceBorder.sprite = MenuSprites.GetRoundBorder(12, 1.0f);
            announceBorder.type = Image.Type.Sliced;
            announceBorder.enabled = false;

            var accGo = new GameObject("AccentBar");
            accGo.transform.SetParent(bgRt, false);
            var accRt = accGo.AddComponent<RectTransform>();
            accRt.anchoredPosition = new Vector2(-306f, 0f);
            accRt.sizeDelta = new Vector2(4f, 80f);
            announceAccentBar = accGo.AddComponent<Image>();
            announceAccentBar.sprite = MenuSprites.GetRoundFill(2);
            announceAccentBar.type = Image.Type.Sliced;
            announceAccentBar.color = MenuConfig.NeonYellow;
            announceAccentBar.raycastTarget = false;

            var hdGo = new GameObject("Header");
            hdGo.transform.SetParent(bgRt, false);
            var hdRt = hdGo.AddComponent<RectTransform>();
            hdRt.anchoredPosition = new Vector2(8f, 28f);
            hdRt.sizeDelta = new Vector2(588f, 26f);
            announceHeaderText = hdGo.AddComponent<Text>();
            announceHeaderText.font = cachedFont;
            announceHeaderText.fontSize = 15;
            announceHeaderText.fontStyle = FontStyle.Bold;
            announceHeaderText.alignment = TextAnchor.MiddleLeft;
            announceHeaderText.color = MenuConfig.NeonYellow;
            announceHeaderText.raycastTarget = false;

            var bdTxGo = new GameObject("Body");
            bdTxGo.transform.SetParent(bgRt, false);
            var bdTxRt = bdTxGo.AddComponent<RectTransform>();
            bdTxRt.anchoredPosition = new Vector2(8f, -14f);
            bdTxRt.sizeDelta = new Vector2(588f, 60f);
            announceBodyText = bdTxGo.AddComponent<Text>();
            announceBodyText.font = cachedFont;
            announceBodyText.fontSize = 19;
            announceBodyText.fontStyle = FontStyle.Normal;
            announceBodyText.alignment = TextAnchor.MiddleLeft;
            announceBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            announceBodyText.verticalOverflow = VerticalWrapMode.Truncate;
            announceBodyText.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
            announceBodyText.raycastTarget = false;

            announceCanvasObj.SetActive(false);

            try
            {
                const int sr = 24000;
                int len = (int)(sr * 0.34f);
                var data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = t < 0.16f ? (1f - t / 0.16f) : Math.Max(0f, 1f - (t - 0.16f) / 0.18f);
                    float freq = t < 0.16f ? 660f : 880f;
                    data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.25f;
                }
                announceChimeClip = AudioClip.Create("AdminAnnounceChime", len, 1, sr, false);
                announceChimeClip.SetData(data, 0);
            }
            catch { }
        }

        public void ShowAdminAnnouncement(string title, string message, string sender, bool isGlobal, float seconds = 6.5f)
        {
            string cleanTitle = string.IsNullOrWhiteSpace(title) ? (isGlobal ? "Global announcement" : "Lobby announcement") : title.Trim();
            string cleanMsg = (message ?? "").Trim();
            string cleanSender = string.IsNullOrWhiteSpace(sender) ? "Admin" : sender.Trim();
            if (cleanMsg.Length == 0) return;

            string sig = $"{cleanTitle}|{cleanMsg}|{cleanSender}";
            float now = Time.realtimeSinceStartup;
            if (sig == lastAnnounceSig && (now - lastAnnounceSigAt) < 10f)
                return;
            lastAnnounceSig = sig;
            lastAnnounceSigAt = now;

            Color scopeCol = isGlobal ? MenuConfig.NeonYellow : new Color(0.96f, 0.62f, 0.12f, 1f);
            announceMessage = cleanMsg;
            announceUntil = now + Mathf.Clamp(seconds, 3.0f, 10.0f);
            int annR = config != null ? config.ResolveRadius(12) : 12;
            if (announceBg != null)
            {
                announceBg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, annR);
                announceBg.type = Image.Type.Sliced;
                announceBg.color = config != null ? config.GetWindowImageTint() : new Color(0.140f, 0.122f, 0.198f, 0.94f);
            }
            if (announceHeaderText != null)
            {
                announceHeaderText.text = $"{(isGlobal ? "Global" : "Lobby")} · {cleanTitle} · {cleanSender}";
                announceHeaderText.color = config != null && config.IsLightTheme ? config.GetAccentColor() : scopeCol;
            }
            if (announceBodyText != null)
            {
                announceBodyText.text = cleanMsg;
                announceBodyText.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
            }
            if (announceBorder != null)
            {
                bool showOut = config == null || config.WindowOutlineEnabled;
                announceBorder.enabled = showOut;
                if (showOut)
                {
                    announceBorder.sprite = MenuSprites.GetRoundBorder(annR, config?.GetOutlineThicknessPx() ?? 1.6f);
                    announceBorder.type = Image.Type.Sliced;
                    announceBorder.color = config != null ? config.GetWindowOutlineColor() : new Color(0.56f, 0.55f, 0.60f, 0.82f);
                }
            }
            if (announceAccentBar != null) announceAccentBar.color = scopeCol;
            if (announceCanvasObj != null)
                announceCanvasObj.SetActive(true);

            SendConsoleNotification(isGlobal ? "GLOBAL" : "ANNOUNCE", isGlobal ? "FFDF33" : "FF5E5E", $"{cleanSender}: {cleanMsg}", seconds);

            try
            {
                if (announceChimeClip != null)
                {
                    if (sfxSource != null) sfxSource.PlayOneShot(announceChimeClip, 0.65f);
                    else if (Camera.main != null) AudioSource.PlayClipAtPoint(announceChimeClip, Camera.main.transform.position, 0.65f);
                }
            }
            catch { }
        }

        private void TickAnnounceHud(float now)
        {
            if (announceCanvasObj == null) return;
            if (now >= announceUntil || string.IsNullOrEmpty(announceMessage))
            {
                if (announceCanvasObj.activeSelf) announceCanvasObj.SetActive(false);
                return;
            }
            if (!announceCanvasObj.activeSelf) announceCanvasObj.SetActive(true);
            Camera cam = Camera.main;
            if (cam != null)
            {
                announceCanvasObj.transform.position = cam.transform.position + cam.transform.forward * 1.25f + cam.transform.up * 0.42f;
                announceCanvasObj.transform.rotation = Quaternion.LookRotation(announceCanvasObj.transform.position - cam.transform.position, Vector3.up);
            }
        }

        public void SendConsoleNotification(string tag, string tagColorHex, string message, float seconds = 4.5f)
        {
            string cleanMsg = (message ?? "").Trim();
            if (cleanMsg.Length == 0) return;
            string cleanTag = string.IsNullOrWhiteSpace(tag) ? "CONSOLE" : tag.Trim().ToUpperInvariant();
            string hex = string.IsNullOrWhiteSpace(tagColorHex) ? "FFDF33" : tagColorHex.Trim().TrimStart('#');
            string key = $"{cleanTag}|{cleanMsg}";
            float expire = Time.realtimeSinceStartup + Mathf.Clamp(seconds, 1.5f, 10.0f);

            for (int i = toastFeed.Count - 1; i >= 0; i--)
            {
                if (string.Equals(toastFeed[i].Key, key, StringComparison.Ordinal))
                {
                    toastFeed[i].Count++;
                    toastFeed[i].ExpireAt = expire;
                    RebuildToastFeedText();
                    return;
                }
            }

            if (toastFeed.Count >= MaxToastFeedLines)
                toastFeed.RemoveAt(0);

            toastFeed.Add(new ToastFeedEntry
            {
                Key = key,
                RichLine = $"<color=#999999>[</color><color=#{hex}>{cleanTag}</color><color=#999999>]</color> {cleanMsg}",
                Count = 1,
                ExpireAt = expire
            });
            RebuildToastFeedText();
        }

        private void RebuildToastFeedText()
        {
            if (toastFeed.Count == 0)
            {
                toastMessage = "";
                toastUntil = 0f;
                if (toastCanvasObj != null && toastCanvasObj.activeSelf) toastCanvasObj.SetActive(false);
                return;
            }
            var sb = new StringBuilder(256);
            float maxExp = 0f;
            for (int i = 0; i < toastFeed.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                var e = toastFeed[i];
                sb.Append(e.RichLine);
                if (e.Count > 1) sb.Append(" <color=#AAAAAA>(x").Append(e.Count).Append(")</color>");
                if (e.ExpireAt > maxExp) maxExp = e.ExpireAt;
            }
            toastMessage = sb.ToString();
            toastUntil = maxExp;
            int toastR = config != null ? config.ResolveRadius(12) : 12;
            if (toastBg != null)
            {
                toastBg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, toastR);
                toastBg.type = Image.Type.Sliced;
                toastBg.color = config != null ? config.GetWindowImageTint() : new Color(0.140f, 0.122f, 0.198f, 0.88f);
            }
            if (toastBorder != null)
            {
                bool showOut = config == null || config.WindowOutlineEnabled;
                toastBorder.enabled = showOut;
                if (showOut)
                {
                    toastBorder.sprite = MenuSprites.GetRoundBorder(toastR, config?.GetOutlineThicknessPx() ?? 1.6f);
                    toastBorder.type = Image.Type.Sliced;
                    toastBorder.color = config != null ? config.GetWindowOutlineColor() : new Color(0.56f, 0.55f, 0.60f, 0.82f);
                }
            }
            if (toastText != null)
            {
                toastText.text = toastMessage;
                toastText.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
            }
            if (toastCanvasObj != null && !toastCanvasObj.activeSelf) toastCanvasObj.SetActive(true);
        }

        public void ShowToast(string message, float seconds = 4.0f)
        {
            SendConsoleNotification("CONSOLE", "FFDF33", message, seconds);
        }

        private void TickToastHud(float now)
        {
            if (toastCanvasObj == null) return;
            bool removed = false;
            for (int i = toastFeed.Count - 1; i >= 0; i--)
            {
                if (now >= toastFeed[i].ExpireAt)
                {
                    toastFeed.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed) RebuildToastFeedText();
            if (toastFeed.Count == 0 || now >= toastUntil || string.IsNullOrEmpty(toastMessage))
            {
                if (toastCanvasObj.activeSelf) toastCanvasObj.SetActive(false);
                return;
            }
            if (!toastCanvasObj.activeSelf) toastCanvasObj.SetActive(true);
            Camera cam = Camera.main;
            if (cam != null)
            {
                toastCanvasObj.transform.position = cam.transform.position + cam.transform.forward * 1.18f - cam.transform.right * 0.34f - cam.transform.up * 0.24f;
                toastCanvasObj.transform.rotation = Quaternion.LookRotation(toastCanvasObj.transform.position - cam.transform.position, Vector3.up);
            }
        }

        private IEnumerator JoinRoomCoroutine(string roomCode)
        {
            ShowToast($"Admin redirecting to room {roomCode}...");
            try { PhotonNetwork.Disconnect(); } catch { }
            yield return new WaitForSeconds(3.0f);
            try { PhotonNetworkController.Instance?.AttemptToJoinSpecificRoom(roomCode, GorillaNetworking.JoinType.Solo); } catch { }
        }

        private IEnumerator ModifySpawnedAssetCoroutine(int id, Action<GameObject> action)
        {
            if (id < 0 || action == null) yield break;
            if (!spawnedAssets.TryGetValue(id, out var go) || go == null)
            {
                float deadline = Time.realtimeSinceStartup + 10f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    if (spawnedAssets.TryGetValue(id, out go) && go != null) break;
                    yield return null;
                }
            }
            if (go != null)
            {
                try { action(go); } catch { }
            }
        }

        private IEnumerator SpawnConsoleAssetCoroutine(string bundleName, string assetName, int id, Vector3 pos)
        {
            if (string.IsNullOrEmpty(bundleName)) yield break;
            string key = bundleName.Trim().ToLowerInvariant();
            GameObject prefab = null;
            AssetBundle bundle = null;
            bool done = false;
            EnsureBundleAssetLoaded(key, assetName, (p, b) => { prefab = p; bundle = b; done = true; });
            while (!done) yield return null;

            if (bundle == null || prefab == null)
            {
                ShowToast($"Asset '{bundleName}' unavailable from GitHub repos.", 2.6f);
                yield break;
            }

            var spawned = Instantiate(prefab, pos, Quaternion.identity);
            spawned.name = $"YellowBotMenu_Asset_{id}_{key}";
            FixBrokenShadersOnly(spawned);
            AlignAssetLightsAndEffects(spawned, 1f, isLiveEvent: false);

            // Preserve exact unmodified pre-existing GitHub AssetBundle model (original scale, materials & shaders).
            bool isRangedMusic = string.Equals(assetName, "RangedMusic", StringComparison.OrdinalIgnoreCase);
            bool playedOwn = false;
            var auds = spawned.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < auds.Length; i++)
            {
                var aud = auds[i];
                if (aud == null) continue;
                bool keepLoop = aud.loop && (isRangedMusic || (aud.gameObject.name != null && aud.gameObject.name.StartsWith("Layer", StringComparison.OrdinalIgnoreCase)));
                if (!keepLoop)
                {
                    try { aud.Stop(); } catch { }
                    aud.playOnAwake = false;
                    aud.loop = false;
                }
                aud.mute = false;
                aud.spatialBlend = 0.25f;
                aud.minDistance = 2f;
                aud.maxDistance = 45f;
                aud.volume = Mathf.Max(aud.volume, 0.78f);
                if (keepLoop && aud.clip != null && !aud.isPlaying)
                {
                    try { aud.Play(); playedOwn = true; } catch { }
                }
                else if (!playedOwn && !keepLoop && aud.clip != null && aud.clip.length > 0.02f && aud.clip.length <= 4.5f && !IsLongOrLoopingAdminClip(aud.clip, aud.gameObject.name))
                {
                    try { aud.PlayOneShot(aud.clip); playedOwn = true; } catch { }
                }
            }
            if (!playedOwn && !IsMultiAssetBundle(key))
            {
                var bClips = GetBundleAudioClips(key);
                var spawnClip = PickShortAdminSfxClip(bClips, preferUseSound: false);
                if (spawnClip != null) PlaySfxAt(spawnClip, pos, 0.78f);
                else PlaySfxAt(equipClip, pos, 0.65f);
            }
            if (spawnedAssets.TryGetValue(id, out var old) && old != null) Destroy(old);
            spawnedAssets[id] = spawned;
            consoleAssetRecords[id] = new ConsoleAssetRecord
            {
                AssetId = id,
                BundleName = key,
                AssetName = assetName ?? "",
                Go = spawned,
                ModifiedPos = true,
                Pos = pos
            };
        }

        private IEnumerator SmoothMoveTransformCoroutine(Transform tf, Vector3 targetPos, float duration, int id)
        {
            if (tf == null) yield break;
            Vector3 startPos = tf.position;
            float elapsed = 0f;
            while (elapsed < duration && tf != null)
            {
                elapsed += Time.unscaledDeltaTime;
                tf.position = Vector3.Lerp(startPos, targetPos, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            if (tf != null) tf.position = targetPos;
            if (consoleAssetRecords.TryGetValue(id, out var rec)) { rec.ModifiedPos = true; rec.Pos = targetPos; }
        }

        private IEnumerator ApplyAssetTextureUrlCoroutine(int id, string childPath, string url)
        {
            if (string.IsNullOrWhiteSpace(url)) yield break;
            using var req = UnityWebRequest.Get(url);
            req.timeout = 12;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success || req.downloadHandler?.data == null || req.downloadHandler.data.Length < 64) yield break;
            var tex = new Texture2D(2, 2);
            if (!tex.LoadImage(req.downloadHandler.data)) { Destroy(tex); yield break; }
            yield return ModifySpawnedAssetCoroutine(id, go =>
            {
                Transform tf = string.IsNullOrEmpty(childPath) ? go.transform : go.transform.Find(childPath);
                if (tf != null && tf.TryGetComponent<Renderer>(out var ren) && ren.material != null)
                    ren.material.SetTexture("_MainTex", tex);
            });
        }

        private static void ApplyWeather(bool raining)
        {
            try
            {
                var bdn = BetterDayNightManager.instance;
                if (bdn == null) return;
                var field = bdn.GetType().GetField("weatherCycle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && field.GetValue(bdn) is Array arr && arr.Length > 0)
                {
                    object val = Enum.ToObject(arr.GetValue(0).GetType(), raining ? 1 : 0);
                    for (int i = 0; i < arr.Length; i++) arr.SetValue(val, i);
                }
            }
            catch { }
        }

        private static void ApplyTimeOfDay(int timeIdx)
        {
            try
            {
                BetterDayNightManager.instance?.SetTimeOfDay(timeIdx);
            }
            catch { }
        }

        private static void SetPlayerMuted(string userId, bool muted)
        {
            try
            {
                if (!string.IsNullOrEmpty(userId) && GorillaScoreboardTotalUpdater.allScoreboardLines != null)
                {
                    for (int i = 0; i < GorillaScoreboardTotalUpdater.allScoreboardLines.Count; i++)
                    {
                        var line = GorillaScoreboardTotalUpdater.allScoreboardLines[i];
                        if (line == null || line.linePlayer == null) continue;
                        if (string.Equals(line.linePlayer.UserId, userId, StringComparison.OrdinalIgnoreCase))
                            line.PressButton(muted, GorillaPlayerLineButton.ButtonType.Mute);
                    }
                }
                VRRig rig = FindRigByUserId(userId);
                if (rig == null || rig.isLocal) return;
                var src = rig.GetComponentInChildren<AudioSource>();
                if (src != null) src.mute = muted;
            }
            catch { }
        }

        private static void SetAllNonAdminMuted(bool muted)
        {
            try
            {
                if (!PhotonNetwork.InRoom) return;
                foreach (var p in PhotonNetwork.PlayerListOthers)
                {
                    if (p == null || string.IsNullOrEmpty(p.UserId)) continue;
                    if (muted && IsAdmin(p.UserId)) continue;
                    SetPlayerMuted(p.UserId, muted);
                }
            }
            catch { }
        }

        /// <summary>
        /// Returns a VRRig ONLY if its Photon Creator is a verified Console Admin/Super Admin/Owner.
        /// Guarantees Console admin guns, holdable items, lasers, and crowns never appear on bots or non-admins.
        /// </summary>
        private static VRRig FindAdminRigByActor(int actorNr)
        {
            VRRig rig = FindRigByActor(actorNr);
            if (rig == null || rig.Creator == null || !IsAdmin(rig.Creator.UserId))
                return null;
            return rig;
        }

        /// <summary>
        /// Exact Seralyth/Console hand anchor: Rig.leftHandTransform.parent / Rig.rightHandTransform.parent
        /// (Console.cs:1886-1898), so every pre-existing GitHub model sits in the hand identically to Seralyth/Console.
        /// </summary>
        public static Transform GetLocalAdminHandAnchor(bool leftHand)
        {
            try
            {
                if (VRRig.LocalRig != null)
                {
                    Transform rigHand = leftHand ? VRRig.LocalRig.leftHandTransform : VRRig.LocalRig.rightHandTransform;
                    if (rigHand != null) return rigHand.parent != null ? rigHand.parent : rigHand;
                }
                Transform tagHand = leftHand ? GorillaTagger.Instance?.leftHandTransform : GorillaTagger.Instance?.rightHandTransform;
                if (tagHand != null) return tagHand.parent != null ? tagHand.parent : tagHand;
            }
            catch { }
            return null;
        }

        private static Transform GetAdminHandTransform(int actorNr, bool leftHand)
        {
            try
            {
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                if (actorNr == localActor && IsLocalAdmin)
                    return GetLocalAdminHandAnchor(leftHand);
                VRRig rig = FindAdminRigByActor(actorNr);
                if (rig != null)
                {
                    Transform rigHand = leftHand ? rig.leftHandTransform : rig.rightHandTransform;
                    if (rigHand != null) return rigHand.parent != null ? rigHand.parent : rigHand;
                }
            }
            catch { }
            return null;
        }

        private static VRRig FindRigByActor(int actorNr)
        {
            try
            {
                var rigs = VRRigCache.ActiveRigs;
                if (rigs == null) return null;
                foreach (var rig in rigs)
                {
                    if (rig != null && rig.Creator != null && rig.Creator.ActorNumber == actorNr)
                        return rig;
                }
            }
            catch { }
            return null;
        }

        private static VRRig FindRigByUserId(string userId)
        {
            try
            {
                if (string.IsNullOrEmpty(userId)) return null;
                var rigs = VRRigCache.ActiveRigs;
                if (rigs == null) return null;
                foreach (var rig in rigs)
                {
                    if (rig != null && rig.Creator != null && string.Equals(rig.Creator.UserId, userId, StringComparison.OrdinalIgnoreCase))
                        return rig;
                }
            }
            catch { }
            return null;
        }

        private void ClearRoomVisuals()
        {
            foreach (var kv in adminCrowns)
            {
                if (kv.Value?.Go != null) Destroy(kv.Value.Go);
                if (kv.Value?.Mat != null) Destroy(kv.Value.Mat);
                if (kv.Value?.NameCanvasGo != null) Destroy(kv.Value.NameCanvasGo);
            }
            adminCrowns.Clear();
            remoteAdminBadgeIndices.Clear();
            pendingRemoteAdminItems.Clear();
            consoleAssetRecords.Clear();
            foreach (var kv in userNametags) if (kv.Value?.Go != null) Destroy(kv.Value.Go);
            userNametags.Clear();
            anyUserOverlaysShown = false;
            foreach (var kv in activeLasers) if (kv.Value != null) Destroy(kv.Value.gameObject);
            activeLasers.Clear();
            foreach (var kv in activeLaserCores) if (kv.Value != null) Destroy(kv.Value.gameObject);
            activeLaserCores.Clear();
            foreach (var kv in tracerLines) if (kv.Value != null) Destroy(kv.Value.gameObject);
            tracerLines.Clear();
            foreach (var kv in remoteGuns) if (kv.Value?.Rig != null) kv.Value.Rig.SetVisible(false);
            foreach (var kv in adminHandItems) kv.Value?.DestroyAll();
            adminHandItems.Clear();
            miniTravisHandEventActive = false;
            foreach (var kv in jetpackFlames) if (kv.Value != null) Destroy(kv.Value);
            jetpackFlames.Clear();
            jetpackActiveActors.Clear();
            StopRepoLiveEventLocal();
            StopNoliStar(broadcast: false);
            StopBaitMenuWorld(broadcast: false);
            StopChristmasTreeLocal();
            ClearAllPlayerModelsLocal();
            ClearPortalsLocal();
            ClearHoloBannersLocal();
            ClearBeaconsLocal();
            SetFireworksLocal(false, 2);
            ApplyWeatherLocal(0);
        }

        // Synced 3D Holo Text Banner (#33) & Vertical Ping Beacons (#35)

        private sealed class HoloBannerEntry
        {
            public GameObject Root;
            public UnityEngine.UI.Text Label;
            public bool OnBots;
            public string Text;
        }

        private sealed class BeaconEntry
        {
            public GameObject Root;
            public UnityEngine.Renderer PillarRenderer;
            public UnityEngine.Renderer RingRenderer;
            public UnityEngine.Transform LabelTransform;
            public float ExpiresAt;
            public float SpawnedAt;
        }

        private readonly Dictionary<int, HoloBannerEntry> holoBanners = new Dictionary<int, HoloBannerEntry>();
        private readonly List<BeaconEntry> activeBeacons = new List<BeaconEntry>(8);

        public void BroadcastHoloText(string text, bool onBots = false)
        {
            if (!IsLocalAdmin) return;
            string clean = (text ?? "").Trim();
            if (clean.Length > 64) clean = clean.Substring(0, 64);
            lastHoloBannerText = clean;
            lastHoloBannerOnBots = onBots;
            if (config != null)
            {
                config.HoloBannerText = clean;
                config.HoloBannerOnBots = onBots;
            }
            int localAct = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            SetHoloBannerForActor(localAct, clean, onBots);
            if (PhotonNetwork.InRoom)
                ExecuteCommand("holotext", ReceiverGroup.Others, clean, onBots);
            ShowToast(string.IsNullOrEmpty(clean) ? "Holo banner cleared" : $"Holo banner: {clean}");
        }

        public void BroadcastBeacon(Vector3 pos, string label)
        {
            if (!IsLocalAdmin) return;
            string clean = string.IsNullOrWhiteSpace(label) ? "Admin" : label.Trim();
            if (clean.Length > 24) clean = clean.Substring(0, 24);
            SpawnBeaconLocal(pos, clean);
            if (PhotonNetwork.InRoom)
                ExecuteCommand("beacon", ReceiverGroup.Others, pos.x, pos.y, pos.z, clean);
            ShowToast($"Ping beacon dropped ({clean})");
        }

        public void ClearAllBeacons()
        {
            ClearBeaconsLocal();
            if (IsLocalAdmin && PhotonNetwork.InRoom)
                ExecuteCommand("beacon_clear", ReceiverGroup.Others);
            ShowToast("Cleared all ping beacons.");
        }

        public void ClearAllAdminVisuals()
        {
            try
            {
                if (jwEvent != null) jwEvent.StopEvent();
            }
            catch { }
            StopRepoLiveEventLocal();
            StopChristmasTreeLocal();
            ClearBeaconsLocal();
            ClearHoloBannersLocal();
            SetFireworksLocal(false, 2);
            ApplyWeatherLocal(0);
            if (IsLocalAdmin && PhotonNetwork.InRoom)
            {
                ExecuteCommand("juicewrld-event", ReceiverGroup.All, "stop");
                ExecuteCommand("live-event", ReceiverGroup.All, "stop");
                ExecuteCommand("christmas-tree", ReceiverGroup.All, "stop");
                ExecuteCommand("beacon_clear", ReceiverGroup.All);
                ExecuteCommand("holotext", ReceiverGroup.All, "", false);
                ExecuteCommand("fireworks", ReceiverGroup.All, "stop", 2);
                ExecuteCommand("weather", ReceiverGroup.All, 0);
            }
            ShowToast("Cleared all admin visuals & events.");
        }

        public void BroadcastHoldableFx(float scale, int spinMode)
        {
            if (!IsLocalAdmin) return;
            float sc = Mathf.Clamp(scale, 0.25f, 3.5f);
            int sp = Mathf.Clamp(spinMode, 0, 3);
            int localAct = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            adminHoldableFx[localAct] = (sc, sp);
            if (PhotonNetwork.InRoom)
                ExecuteCommand("holdablefx", ReceiverGroup.Others, sc, sp);
            ShowToast($"Holdable FX: {sc:0.0}x · {MenuConfig.HoldableSpinLabels[sp]}");
        }

        // Synced Fireworks & Sky Laser Concert (#30) + Weather / Skybox (#31)

        public bool IsFireworksActive { get; private set; }
        public int ActiveWeatherMode { get; private set; }

        private int fireworksIntensity = 2;
        private float nextFireworkAt;
        private GameObject concertBeamsRoot;
        private readonly List<Transform> concertBeams = new List<Transform>(6);
        private readonly List<Renderer> concertBeamRenderers = new List<Renderer>(6);

        private sealed class FireworkSpark
        {
            public GameObject Go;
            public Renderer Ren;
            public Vector3 Vel;
            public Color BaseCol;
            public float Age;
            public float Life;
        }
        private readonly List<FireworkSpark> fireworkSparks = new List<FireworkSpark>(64);

        private bool weatherSavedOrig;
        private bool origFog;
        private Color origFogColor;
        private float origFogDensity;
        private Color origAmbient;
        private GameObject weatherRoot;
        private readonly List<Transform> weatherDrops = new List<Transform>(48);
        private GameObject skyOrb;
        private GameObject synthGridRoot;
        private float nextStormBoltAt;

        public void ToggleFireworksConcert(bool start, int intensity = 2)
        {
            if (!IsLocalAdmin) return;
            int inten = Mathf.Clamp(intensity, 1, 3);
            SetFireworksLocal(start, inten);
            if (PhotonNetwork.InRoom)
                ExecuteCommand("fireworks", ReceiverGroup.Others, start ? "start" : "stop", inten);
            ShowToast(start ? "Fireworks & Sky Laser Concert STARTED" : "Fireworks concert stopped.");
        }

        public void BroadcastWeather(int mode)
        {
            if (!IsLocalAdmin) return;
            int wm = Mathf.Clamp(mode, 0, MenuConfig.WeatherLabels.Length - 1);
            ApplyWeatherLocal(wm);
            if (PhotonNetwork.InRoom)
                ExecuteCommand("weather", ReceiverGroup.Others, wm);
            ShowToast($"Weather: {MenuConfig.WeatherLabels[wm]}");
        }

        private void SetFireworksLocal(bool start, int intensity)
        {
            fireworksIntensity = Mathf.Clamp(intensity, 1, 3);
            IsFireworksActive = start;
            if (!start)
            {
                if (concertBeamsRoot != null) { Destroy(concertBeamsRoot); concertBeamsRoot = null; }
                concertBeams.Clear();
                concertBeamRenderers.Clear();
                for (int i = 0; i < fireworkSparks.Count; i++)
                    if (fireworkSparks[i]?.Go != null) Destroy(fireworkSparks[i].Go);
                fireworkSparks.Clear();
                return;
            }
            if (concertBeamsRoot == null)
            {
                concertBeamsRoot = new GameObject("YBM_ConcertBeams");
                DontDestroyOnLoad(concertBeamsRoot);
                var sh = GetGuiShader() ?? Shader.Find("Sprites/Default");
                for (int i = 0; i < 6; i++)
                {
                    var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    beam.transform.SetParent(concertBeamsRoot.transform, false);
                    beam.transform.localScale = new Vector3(0.45f, 26f, 0.45f);
                    var c = beam.GetComponent<Collider>();
                    if (c != null) Destroy(c);
                    var r = beam.GetComponent<Renderer>();
                    if (r != null && sh != null)
                        r.material = new Material(sh) { color = new Color(1f, 0.93f, 0f, 0.22f), renderQueue = 3100 };
                    concertBeams.Add(beam.transform);
                    concertBeamRenderers.Add(r);
                }
            }
            nextFireworkAt = Time.realtimeSinceStartup + 0.1f;
        }

        private void SpawnFireworkBurst(Vector3 center)
        {
            Color[] palette = { MenuConfig.NeonYellow, MenuConfig.ElectricCyan, MenuConfig.HotPink, MenuConfig.ToxicLime, MenuConfig.NeonOrange };
            Color col = palette[UnityEngine.Random.Range(0, palette.Length)];
            var sh = GetGuiShader() ?? Shader.Find("Sprites/Default");
            int count = fireworksIntensity >= 3 ? 16 : 12;
            for (int i = 0; i < count; i++)
            {
                if (fireworkSparks.Count >= 64)
                {
                    var old = fireworkSparks[0];
                    if (old?.Ren != null && old.Ren.material != null) Destroy(old.Ren.material);
                    if (old?.Go != null) Destroy(old.Go);
                    fireworkSparks.RemoveAt(0);
                }
                var sp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sp.transform.position = center;
                sp.transform.localScale = Vector3.one * 0.26f;
                var c = sp.GetComponent<Collider>();
                if (c != null) Destroy(c);
                var r = sp.GetComponent<Renderer>();
                if (r != null && sh != null)
                    r.material = new Material(sh) { color = col, renderQueue = 3300 };
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                float spd = UnityEngine.Random.Range(4.5f, 9.5f);
                fireworkSparks.Add(new FireworkSpark { Go = sp, Ren = r, Vel = dir * spd, BaseCol = col, Age = 0f, Life = UnityEngine.Random.Range(0.9f, 1.45f) });
            }
            if (slamClip != null) PlaySfxAt(slamClip, center, 0.42f);
        }

        private void ApplyWeatherLocal(int mode)
        {
            mode = Mathf.Clamp(mode, 0, 5);
            if (!weatherSavedOrig)
            {
                weatherSavedOrig = true;
                origFog = RenderSettings.fog;
                origFogColor = RenderSettings.fogColor;
                origFogDensity = RenderSettings.fogDensity;
                origAmbient = RenderSettings.ambientLight;
            }
            if (weatherRoot != null) { Destroy(weatherRoot); weatherRoot = null; }
            if (skyOrb != null) { Destroy(skyOrb); skyOrb = null; }
            if (synthGridRoot != null) { Destroy(synthGridRoot); synthGridRoot = null; }
            weatherDrops.Clear();
            ActiveWeatherMode = mode;

            if (mode == 0)
            {
                RenderSettings.fog = origFog;
                RenderSettings.fogColor = origFogColor;
                RenderSettings.fogDensity = origFogDensity;
                RenderSettings.ambientLight = origAmbient;
                return;
            }

            var sh = GetGuiShader() ?? Shader.Find("Sprites/Default");
            weatherRoot = new GameObject("YBM_WeatherFx");
            DontDestroyOnLoad(weatherRoot);

            switch (mode)
            {
                case 1: // Rain
                    RenderSettings.fog = true;
                    RenderSettings.fogColor = new Color(0.28f, 0.34f, 0.42f, 1f);
                    RenderSettings.fogDensity = 0.024f;
                    RenderSettings.ambientLight = new Color(0.45f, 0.50f, 0.58f, 1f);
                    BuildWeatherPool(44, new Vector3(0.025f, 0.55f, 0.025f), new Color(0.68f, 0.84f, 1.0f, 0.55f), sh);
                    break;
                case 2: // Snow
                    RenderSettings.fog = true;
                    RenderSettings.fogColor = new Color(0.76f, 0.82f, 0.90f, 1f);
                    RenderSettings.fogDensity = 0.022f;
                    RenderSettings.ambientLight = new Color(0.78f, 0.82f, 0.90f, 1f);
                    BuildWeatherPool(44, new Vector3(0.10f, 0.10f, 0.10f), new Color(0.96f, 0.98f, 1.0f, 0.85f), sh, sphere: true);
                    break;
                case 3: // Lightning Storm
                    RenderSettings.fog = true;
                    RenderSettings.fogColor = new Color(0.10f, 0.11f, 0.18f, 1f);
                    RenderSettings.fogDensity = 0.032f;
                    RenderSettings.ambientLight = new Color(0.24f, 0.26f, 0.38f, 1f);
                    BuildWeatherPool(44, new Vector3(0.03f, 0.72f, 0.03f), new Color(0.74f, 0.86f, 1.0f, 0.62f), sh);
                    nextStormBoltAt = Time.realtimeSinceStartup + 2.2f;
                    break;
                case 4: // Blood Moon
                    RenderSettings.fog = true;
                    RenderSettings.fogColor = new Color(0.22f, 0.04f, 0.06f, 1f);
                    RenderSettings.fogDensity = 0.020f;
                    RenderSettings.ambientLight = new Color(0.55f, 0.18f, 0.18f, 1f);
                    skyOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    skyOrb.name = "YBM_BloodMoon";
                    DontDestroyOnLoad(skyOrb);
                    var mc = skyOrb.GetComponent<Collider>();
                    if (mc != null) Destroy(mc);
                    skyOrb.transform.localScale = Vector3.one * 18f;
                    var mr = skyOrb.GetComponent<Renderer>();
                    if (mr != null && sh != null) mr.material = new Material(sh) { color = new Color(0.95f, 0.12f, 0.14f, 0.95f), renderQueue = 2900 };
                    break;
                case 5: // Synthwave Grid
                    RenderSettings.fog = true;
                    RenderSettings.fogColor = new Color(0.16f, 0.06f, 0.26f, 1f);
                    RenderSettings.fogDensity = 0.018f;
                    RenderSettings.ambientLight = new Color(0.68f, 0.30f, 0.78f, 1f);
                    skyOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    skyOrb.name = "YBM_SynthSun";
                    DontDestroyOnLoad(skyOrb);
                    var sc = skyOrb.GetComponent<Collider>();
                    if (sc != null) Destroy(sc);
                    skyOrb.transform.localScale = Vector3.one * 22f;
                    var sr = skyOrb.GetComponent<Renderer>();
                    if (sr != null && sh != null) sr.material = new Material(sh) { color = new Color(1.0f, 0.56f, 0.12f, 0.92f), renderQueue = 2850 };
                    synthGridRoot = new GameObject("YBM_SynthGrid");
                    DontDestroyOnLoad(synthGridRoot);
                    for (int g = -5; g <= 5; g++)
                    {
                        var l1 = new GameObject($"G1_{g}").AddComponent<LineRenderer>();
                        l1.transform.SetParent(synthGridRoot.transform, false);
                        l1.useWorldSpace = false;
                        l1.positionCount = 2;
                        l1.startWidth = 0.08f; l1.endWidth = 0.08f;
                        if (sh != null) l1.material = new Material(sh);
                        l1.startColor = MenuConfig.ElectricCyan; l1.endColor = MenuConfig.HotPink;
                        l1.SetPosition(0, new Vector3(g * 4f, -0.4f, -20f));
                        l1.SetPosition(1, new Vector3(g * 4f, -0.4f, 20f));
                        var l2 = new GameObject($"G2_{g}").AddComponent<LineRenderer>();
                        l2.transform.SetParent(synthGridRoot.transform, false);
                        l2.useWorldSpace = false;
                        l2.positionCount = 2;
                        l2.startWidth = 0.08f; l2.endWidth = 0.08f;
                        if (sh != null) l2.material = new Material(sh);
                        l2.startColor = MenuConfig.HotPink; l2.endColor = MenuConfig.ElectricCyan;
                        l2.SetPosition(0, new Vector3(-20f, -0.4f, g * 4f));
                        l2.SetPosition(1, new Vector3(20f, -0.4f, g * 4f));
                    }
                    break;
            }
        }

        private void BuildWeatherPool(int count, Vector3 scale, Color color, Shader sh, bool sphere = false)
        {
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(sphere ? PrimitiveType.Sphere : PrimitiveType.Cube);
                go.transform.SetParent(weatherRoot.transform, false);
                go.transform.localScale = scale;
                go.transform.localPosition = new Vector3(UnityEngine.Random.Range(-11f, 11f), UnityEngine.Random.Range(-2f, 12f), UnityEngine.Random.Range(-11f, 11f));
                var c = go.GetComponent<Collider>();
                if (c != null) Destroy(c);
                var r = go.GetComponent<Renderer>();
                if (r != null && sh != null) r.material = new Material(sh) { color = color, renderQueue = 3250 };
                weatherDrops.Add(go.transform);
            }
        }

        private void TickWeatherAndFireworks(float dt, float now)
        {
            if (!IsFireworksActive && fireworkSparks.Count == 0 && ActiveWeatherMode == 0)
                return;
            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;

            if (IsFireworksActive && concertBeamsRoot != null)
            {
                concertBeamsRoot.transform.position = camPos;
                Color[] beamCols = { MenuConfig.NeonYellow, MenuConfig.ElectricCyan, MenuConfig.HotPink, MenuConfig.ToxicLime };
                for (int i = 0; i < concertBeams.Count; i++)
                {
                    float ang = (i * 60f) + now * (22f + fireworksIntensity * 8f);
                    float tilt = 22f + 16f * Mathf.Sin(now * (1.2f + i * 0.25f));
                    float rad = ang * Mathf.Deg2Rad;
                    concertBeams[i].localPosition = new Vector3(Mathf.Cos(rad) * 16f, 6f, Mathf.Sin(rad) * 16f);
                    concertBeams[i].localRotation = Quaternion.Euler(tilt * Mathf.Cos(rad), ang, tilt * Mathf.Sin(rad));
                    var r = concertBeamRenderers[i];
                    if (r != null && r.material != null)
                    {
                        Color c = beamCols[(i + (int)(now * 0.7f)) % beamCols.Length];
                        r.material.color = new Color(c.r, c.g, c.b, 0.20f);
                    }
                }
                if (now >= nextFireworkAt)
                {
                    nextFireworkAt = now + (fireworksIntensity == 3 ? 0.65f : (fireworksIntensity == 2 ? 1.05f : 1.55f));
                    Vector3 offset = new Vector3(UnityEngine.Random.Range(-18f, 18f), UnityEngine.Random.Range(12f, 22f), UnityEngine.Random.Range(-18f, 18f));
                    SpawnFireworkBurst(camPos + offset);
                }
            }

            for (int i = fireworkSparks.Count - 1; i >= 0; i--)
            {
                var sp = fireworkSparks[i];
                if (sp == null || sp.Go == null) { fireworkSparks.RemoveAt(i); continue; }
                sp.Age += dt;
                if (sp.Age >= sp.Life)
                {
                    if (sp.Ren != null && sp.Ren.material != null) Destroy(sp.Ren.material);
                    Destroy(sp.Go);
                    fireworkSparks.RemoveAt(i);
                    continue;
                }
                sp.Vel += Vector3.down * (4.8f * dt);
                sp.Go.transform.position += sp.Vel * dt;
                float fade = 1f - (sp.Age / sp.Life);
                sp.Go.transform.localScale = Vector3.one * (0.26f * fade);
                if (sp.Ren != null && sp.Ren.material != null)
                    sp.Ren.material.color = new Color(sp.BaseCol.r, sp.BaseCol.g, sp.BaseCol.b, fade);
            }

            if (ActiveWeatherMode != 0)
            {
                if (weatherRoot != null)
                    weatherRoot.transform.position = camPos;
                if (ActiveWeatherMode == 1 || ActiveWeatherMode == 3)
                {
                    float fallSpd = ActiveWeatherMode == 3 ? 16f : 12f;
                    for (int i = 0; i < weatherDrops.Count; i++)
                    {
                        var d = weatherDrops[i];
                        Vector3 lp = d.localPosition;
                        lp.y -= fallSpd * dt;
                        if (lp.y < -3f) { lp.y = 12f; lp.x = UnityEngine.Random.Range(-11f, 11f); lp.z = UnityEngine.Random.Range(-11f, 11f); }
                        d.localPosition = lp;
                    }
                    if (ActiveWeatherMode == 3 && now >= nextStormBoltAt)
                    {
                        nextStormBoltAt = now + UnityEngine.Random.Range(3.2f, 5.8f);
                        Vector3 top = camPos + new Vector3(UnityEngine.Random.Range(-20f, 20f), 28f, UnityEngine.Random.Range(-20f, 20f));
                        Vector3 bot = new Vector3(top.x, camPos.y - 2f, top.z);
                        var boltGo = new GameObject("YBM_StormBolt");
                        DontDestroyOnLoad(boltGo);
                        var lr = boltGo.AddComponent<LineRenderer>();
                        lr.useWorldSpace = true;
                        lr.positionCount = 6;
                        lr.startWidth = 0.24f; lr.endWidth = 0.08f;
                        if (GetGuiShader() != null) lr.material = new Material(GetGuiShader());
                        lr.startColor = Color.white; lr.endColor = MenuConfig.ElectricCyan;
                        for (int k = 0; k < 6; k++)
                        {
                            float t = k / 5f;
                            Vector3 p = Vector3.Lerp(top, bot, t);
                            if (k > 0 && k < 5) p += new Vector3(UnityEngine.Random.Range(-1.8f, 1.8f), 0f, UnityEngine.Random.Range(-1.8f, 1.8f));
                            lr.SetPosition(k, p);
                        }
                        tempLines.Add(new TimedLine { Line = lr, Color = Color.white, Age = 0f, Life = 0.22f });
                    }
                }
                else if (ActiveWeatherMode == 2)
                {
                    for (int i = 0; i < weatherDrops.Count; i++)
                    {
                        var d = weatherDrops[i];
                        Vector3 lp = d.localPosition;
                        lp.y -= 1.8f * dt;
                        lp.x += Mathf.Sin(now + i) * 0.65f * dt;
                        if (lp.y < -3f) { lp.y = 11f; lp.x = UnityEngine.Random.Range(-11f, 11f); lp.z = UnityEngine.Random.Range(-11f, 11f); }
                        d.localPosition = lp;
                    }
                }
                if (skyOrb != null)
                {
                    if (ActiveWeatherMode == 4)
                        skyOrb.transform.position = camPos + new Vector3(36f, 42f, 52f);
                    else if (ActiveWeatherMode == 5)
                        skyOrb.transform.position = camPos + new Vector3(0f, 10f, 68f);
                }
                if (synthGridRoot != null)
                    synthGridRoot.transform.position = new Vector3(camPos.x, camPos.y - 1.2f, camPos.z);
            }
        }

        private void SetHoloBannerForActor(int actorNr, string text, bool onBots)
        {
            string clean = (text ?? "").Trim();
            if (string.IsNullOrEmpty(clean))
            {
                if (holoBanners.TryGetValue(actorNr, out var old))
                {
                    if (old?.Root != null) Destroy(old.Root);
                    holoBanners.Remove(actorNr);
                }
                return;
            }
            if (clean.Length > 64) clean = clean.Substring(0, 64);

            if (!holoBanners.TryGetValue(actorNr, out var entry) || entry == null || entry.Root == null)
            {
                var root = new GameObject($"YBM_HoloBanner_{actorNr}");
                DontDestroyOnLoad(root);
                var cv = root.AddComponent<Canvas>();
                cv.renderMode = RenderMode.WorldSpace;
                cv.sortingOrder = 420;
                var rt = root.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(440f, 84f);
                root.transform.localScale = Vector3.one * 0.0022f;

                var bgGo = new GameObject("Bg");
                var bgRt = bgGo.AddComponent<RectTransform>();
                bgRt.SetParent(rt, false);
                bgRt.sizeDelta = new Vector2(440f, 84f);
                var bgImg = bgGo.AddComponent<UnityEngine.UI.Image>();
                bgImg.sprite = MenuSprites.GetRoundFill(16);
                bgImg.type = UnityEngine.UI.Image.Type.Sliced;
                bgImg.color = new Color(0.165f, 0.138f, 0.230f, 0.88f);
                bgImg.raycastTarget = false;

                var bdGo = new GameObject("Border");
                var bdRt = bdGo.AddComponent<RectTransform>();
                bdRt.SetParent(rt, false);
                bdRt.sizeDelta = new Vector2(440f, 84f);
                var bdImg = bdGo.AddComponent<UnityEngine.UI.Image>();
                bdImg.sprite = MenuSprites.GetRoundBorder(16, 2.2f);
                bdImg.type = UnityEngine.UI.Image.Type.Sliced;
                bdImg.color = MenuConfig.NeonYellow;
                bdImg.raycastTarget = false;

                var txGo = new GameObject("Text");
                var txRt = txGo.AddComponent<RectTransform>();
                txRt.SetParent(rt, false);
                txRt.sizeDelta = new Vector2(408f, 64f);
                var tx = txGo.AddComponent<UnityEngine.UI.Text>();
                tx.font = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 28);
                tx.fontSize = 30;
                tx.fontStyle = FontStyle.Bold;
                tx.alignment = TextAnchor.MiddleCenter;
                tx.color = new Color(0.96f, 0.95f, 0.99f, 1f);
                tx.resizeTextForBestFit = true;
                tx.resizeTextMinSize = 14;
                tx.resizeTextMaxSize = 30;
                tx.raycastTarget = false;

                entry = new HoloBannerEntry { Root = root, Label = tx };
                holoBanners[actorNr] = entry;
            }
            entry.Text = clean;
            entry.OnBots = onBots;
            if (entry.Label != null) entry.Label.text = clean;
        }

        private void SpawnBeaconLocal(Vector3 pos, string label)
        {
            while (activeBeacons.Count >= 6)
            {
                var oldest = activeBeacons[0];
                if (oldest?.Root != null) Destroy(oldest.Root);
                activeBeacons.RemoveAt(0);
            }

            var root = new GameObject("YBM_PingBeacon");
            DontDestroyOnLoad(root);
            root.transform.position = pos;

            var shader = GetGuiShader() ?? Shader.Find("Sprites/Default");
            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.transform.SetParent(root.transform, false);
            pillar.transform.localPosition = new Vector3(0f, 9f, 0f);
            pillar.transform.localScale = new Vector3(0.22f, 9f, 0.22f);
            var pCol = pillar.GetComponent<Collider>();
            if (pCol != null) Destroy(pCol);
            var pRen = pillar.GetComponent<Renderer>();
            if (pRen != null && shader != null)
                pRen.material = new Material(shader) { color = new Color(1.0f, 0.93f, 0.0f, 0.34f), renderQueue = 3200 };

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            ring.transform.localScale = new Vector3(1.1f, 0.03f, 1.1f);
            var rCol = ring.GetComponent<Collider>();
            if (rCol != null) Destroy(rCol);
            var rRen = ring.GetComponent<Renderer>();
            if (rRen != null && shader != null)
                rRen.material = new Material(shader) { color = new Color(1.0f, 0.93f, 0.0f, 0.72f), renderQueue = 3205 };

            var lblRoot = new GameObject("Label");
            lblRoot.transform.SetParent(root.transform, false);
            lblRoot.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            var cv = lblRoot.AddComponent<Canvas>();
            cv.renderMode = RenderMode.WorldSpace;
            cv.sortingOrder = 415;
            var lrt = lblRoot.GetComponent<RectTransform>();
            lrt.sizeDelta = new Vector2(360f, 56f);
            lblRoot.transform.localScale = Vector3.one * 0.004f;

            var bgGo = new GameObject("Bg");
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.SetParent(lrt, false);
            bgRt.sizeDelta = new Vector2(360f, 56f);
            var bgImg = bgGo.AddComponent<UnityEngine.UI.Image>();
            bgImg.sprite = MenuSprites.GetRoundFill(12);
            bgImg.type = UnityEngine.UI.Image.Type.Sliced;
            bgImg.color = new Color(0.165f, 0.138f, 0.230f, 0.88f);
            bgImg.raycastTarget = false;

            var bdGo = new GameObject("Border");
            var bdRt = bdGo.AddComponent<RectTransform>();
            bdRt.SetParent(lrt, false);
            bdRt.sizeDelta = new Vector2(360f, 56f);
            var bdImg = bdGo.AddComponent<UnityEngine.UI.Image>();
            bdImg.sprite = MenuSprites.GetRoundBorder(12, 2f);
            bdImg.type = UnityEngine.UI.Image.Type.Sliced;
            bdImg.color = MenuConfig.NeonYellow;
            bdImg.raycastTarget = false;

            var txGo = new GameObject("Text");
            var txRt = txGo.AddComponent<RectTransform>();
            txRt.SetParent(lrt, false);
            txRt.sizeDelta = new Vector2(336f, 44f);
            var tx = txGo.AddComponent<UnityEngine.UI.Text>();
            tx.font = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 22);
            tx.fontSize = 22;
            tx.fontStyle = FontStyle.Bold;
            tx.alignment = TextAnchor.MiddleCenter;
            tx.color = Color.white;
            tx.text = $"BEACON - {label}";
            tx.raycastTarget = false;

            float now = Time.realtimeSinceStartup;
            activeBeacons.Add(new BeaconEntry
            {
                Root = root,
                PillarRenderer = pRen,
                RingRenderer = rRen,
                LabelTransform = lblRoot.transform,
                SpawnedAt = now,
                ExpiresAt = now + 20f
            });
        }

        private void ClearHoloBannersLocal()
        {
            foreach (var kv in holoBanners)
                if (kv.Value?.Root != null) Destroy(kv.Value.Root);
            holoBanners.Clear();
        }

        private void ClearBeaconsLocal()
        {
            for (int i = 0; i < activeBeacons.Count; i++)
                if (activeBeacons[i]?.Root != null) Destroy(activeBeacons[i].Root);
            activeBeacons.Clear();
        }

        private void TickHoloBannersAndBeacons(float now)
        {
            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            int localAct = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;

            if (holoBanners.Count > 0)
            {
                var toRemove = new List<int>();
                foreach (var kv in holoBanners)
                {
                    var e = kv.Value;
                    if (e == null || e.Root == null) { toRemove.Add(kv.Key); continue; }
                    VRRig rig = kv.Key == localAct ? VRRig.LocalRig : FindRigByActor(kv.Key);
                    if (rig == null || rig.headMesh == null) { e.Root.SetActive(false); continue; }
                    e.Root.SetActive(true);
                    e.Root.transform.position = rig.headMesh.transform.position + Vector3.up * (0.68f + Mathf.Sin(now * 2.2f) * 0.04f);
                    if (cam != null)
                        e.Root.transform.rotation = Quaternion.LookRotation(e.Root.transform.position - camPos, Vector3.up);
                }
                for (int i = 0; i < toRemove.Count; i++) holoBanners.Remove(toRemove[i]);
            }

            for (int i = activeBeacons.Count - 1; i >= 0; i--)
            {
                var b = activeBeacons[i];
                if (b == null || b.Root == null || now >= b.ExpiresAt)
                {
                    if (b?.Root != null) Destroy(b.Root);
                    activeBeacons.RemoveAt(i);
                    continue;
                }
                float remain = b.ExpiresAt - now;
                float fade = remain < 3f ? Mathf.Clamp01(remain / 3f) : 1f;
                float pulse = 0.72f + 0.28f * Mathf.Sin(now * 4.5f);
                if (b.PillarRenderer != null && b.PillarRenderer.material != null)
                    b.PillarRenderer.material.color = new Color(1.0f, 0.93f, 0.0f, 0.30f * pulse * fade);
                if (b.RingRenderer != null && b.RingRenderer.material != null)
                {
                    float s = 1.0f + 0.25f * Mathf.Sin(now * 4.0f);
                    b.RingRenderer.transform.localScale = new Vector3(s, 0.03f, s);
                    b.RingRenderer.material.color = new Color(1.0f, 0.93f, 0.0f, 0.70f * fade);
                }
                if (b.LabelTransform != null && cam != null)
                    b.LabelTransform.rotation = Quaternion.LookRotation(b.LabelTransform.position - camPos, Vector3.up);
            }
        }

        public VRRig FindRigByActorPublic(int actorNumber) => FindRigByActor(actorNumber);

        private enum TargetKickTransport
        {
            Bot,
            BananaEv69,
            ConsoleU,
            Event68,
            AutoAll
        }

        private static string DescribeTargetTransport(Player p, string userId, out TargetKickTransport transport)
        {
            transport = TargetKickTransport.AutoAll;
            string modName = "Unknown";
            string mk = "";
            bool isEv68User = false;

            if (!string.IsNullOrEmpty(userId) && MenuUsers.TryGetValue(userId, out var mu) && mu != null && !string.IsNullOrEmpty(mu.MenuName))
            {
                modName = mu.MenuName;
                mk = BotBridgeClient.NormalizeMenuKey(mu.MenuName);
                isEv68User = mu.IsEvent68User;
            }
            else if (p != null && BotBridgeClient.DetectPlayerPrimaryMod(p, userId, out string detKey, out string mLbl, out _))
            {
                modName = mLbl;
                mk = detKey;
            }

            if (mk == "yellowbotmenu")
                transport = TargetKickTransport.BananaEv69;
            else if (mk == "stupid")
                transport = TargetKickTransport.ConsoleU;
            else if (isEv68User || mk == "dtasloi" || mk == "hamburbur" || mk == "seralyth" || mk == "gemstone"
                || mk == "pixelyth" || mk == "pixelcattt" || mk == "console-continued" || mk == "cxs" || mk == "azurite"
                || mk == "zlothy" || mk == "ragdollmod" || mk == "qubit" || mk == "signal" || mk == "nova"
                || mk == "colossal" || mk == "symex" || mk == "untitled" || mk == "genesis" || mk == "resurgence"
                || mk == "sodium" || mk == "spectral" || mk == "violet" || mk == "void" || mk == "eclipse"
                || mk == "cortex" || mk == "prism" || mk == "utilla" || mk == "chud" || mk == "turf")
                transport = TargetKickTransport.Event68;
            else
                transport = TargetKickTransport.AutoAll;

            return modName;
        }

        private string ExecuteAutoKickForTarget(string userId, string nick, int targetActor, bool silent, out bool dispatched)
        {
            dispatched = false;
            if (!IsLocalAdmin || (string.IsNullOrEmpty(userId) && targetActor <= 0)) return "Invalid";
            if (boundBridge != null && targetActor > 0 && boundBridge.IsBotActor(targetActor, nick))
            {
                boundBridge.SendAdminBotKickRejoin(targetActor);
                dispatched = true;
                return "Bot(Rejoin)";
            }
            if (!string.IsNullOrEmpty(userId) && (IsOwnerAdmin(userId) || (IsSuperAdmin(userId) && !IsLocalSuperAdmin)))
            {
                return "Immune";
            }

            Player p = (targetActor > 0 && PhotonNetwork.CurrentRoom != null) ? PhotonNetwork.CurrentRoom.GetPlayer(targetActor) : null;
            string cmd = silent ? "silkick" : "kick";
            string uid = userId ?? "";
            string modLabel = DescribeTargetTransport(p, uid, out TargetKickTransport transport);
            object[] fullArgs = new object[] { uid, targetActor };
            object[] ev68Args = new object[] { uid };
            object cuTarget = targetActor > 0 ? (object)targetActor : ReceiverGroup.Others;

            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : -1;
            if (targetActor == localActor)
            {
                HandleCommand(cmd, fullArgs, localActor, GetLocalUserId());
                dispatched = true;
                return $"{modLabel}/Local";
            }

            try
            {
                if (!PhotonNetwork.InRoom) return "NotInRoom";
                var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                switch (transport)
                {
                    case TargetKickTransport.BananaEv69:
                        PhotonNetwork.RaiseEvent(ConsoleEventCode, BuildEnvelope(cmd, fullArgs), opts, SendOptions.SendReliable);
                        dispatched = true;
                        return $"{modLabel}/Ev69";
                    case TargetKickTransport.ConsoleU:
                        ExternalConsoleBridge.ForwardConsoleUOnly(cmd, cuTarget, fullArgs);
                        PhotonNetwork.RaiseEvent(StandardConsoleEventCode, BuildStandardPayload(cmd, ev68Args), opts, SendOptions.SendReliable);
                        dispatched = true;
                        if (!ExternalConsoleBridge.IsConsoleULoaded) return $"{modLabel}/Ev68(NoConsoleU)";
                        if (!ExternalConsoleBridge.IsConsoleUAdmin) return $"{modLabel}/Ev68(LinkConsoleU)";
                        return $"{modLabel}/ConsoleU+Ev68";
                    case TargetKickTransport.Event68:
                        PhotonNetwork.RaiseEvent(StandardConsoleEventCode, BuildStandardPayload(cmd, ev68Args), opts, SendOptions.SendReliable);
                        ExternalConsoleBridge.ForwardInstalledEv68Only(cmd, ReceiverGroup.Others, ev68Args);
                        dispatched = true;
                        return $"{modLabel}/Ev68";
                    default:
                        PhotonNetwork.RaiseEvent(ConsoleEventCode, BuildEnvelope(cmd, fullArgs), opts, SendOptions.SendReliable);
                        PhotonNetwork.RaiseEvent(StandardConsoleEventCode, BuildStandardPayload(cmd, ev68Args), opts, SendOptions.SendReliable);
                        ExternalConsoleBridge.ForwardCommand(cmd, cuTarget, fullArgs);
                        dispatched = true;
                        return $"Auto:Ev69+Ev68{(ExternalConsoleBridge.IsConsoleUAdmin ? "+ConsoleU" : "")}";
                }
            }
            catch
            {
                return "Error";
            }
        }

        public void KickMenuUser(string userId, string nick = "", int targetActor = -1, bool silent = false)
        {
            if (!IsLocalAdmin || (string.IsNullOrEmpty(userId) && targetActor <= 0)) return;
            string route = ExecuteAutoKickForTarget(userId, nick, targetActor, silent, out bool dispatched);
            FlushOutgoing();
            if (!dispatched)
            {
                if (route == "Immune") ShowToast("Target is immune (Admin).");
                return;
            }
            string who = string.IsNullOrEmpty(nick) ? "target" : nick;
            ShowToast($"Kick [{route}] -> {who}", 2.8f);
        }

        public void CloseMenuUserGame(string userId, string nick = "", int targetActor = -1, bool silent = false)
        {
            if (!IsLocalAdmin || (string.IsNullOrEmpty(userId) && targetActor <= 0)) return;
            if (boundBridge != null && targetActor > 0 && boundBridge.IsBotActor(targetActor, nick))
            {
                boundBridge.SendAdminBotKickRejoin(targetActor);
                ShowToast($"Kicked bot{(string.IsNullOrEmpty(nick) ? "" : $": {nick}")} (auto-rejoining...)");
                return;
            }
            if (!string.IsNullOrEmpty(userId) && (IsOwnerAdmin(userId) || (IsSuperAdmin(userId) && !IsLocalSuperAdmin)))
            {
                ShowToast("Target is immune (Admin).");
                return;
            }
            ExecuteCommand(silent ? "silclosegame" : "closegame", ReceiverGroup.All, userId ?? "", targetActor);
            ShowToast($"Closed game of menu user{(string.IsNullOrEmpty(nick) ? "" : $": {nick}")}");
        }

        public void KickAllMenuUsers()
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("kickall", ReceiverGroup.All);
            FlushOutgoing();
            ShowToast("Kicked all non-admin menu users (bots auto-rejoin).");
        }

        public void CloseAllMenuUsersGame()
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("closegameall", ReceiverGroup.All);
            ShowToast("Closed game for menu users (bots kick & auto-rejoin).");
        }

        public void SpawnExplosionFxAt(Vector3 pos)
        {
            StartCoroutine(SpawnExplosionFxCoroutine(pos));
        }

        private IEnumerator SpawnExplosionFxCoroutine(Vector3 pos)
        {
            GameObject prefab = null;
            bool done = false;
            EnsureBundleAssetLoaded("btools", "Explosion", (p, _) => { prefab = p; done = true; });
            while (!done) yield return null;
            if (prefab == null) yield break;
            var go = Instantiate(prefab);
            go.name = "YellowBotMenu_PistolExplosion";
            go.transform.position = pos;
            go.transform.localScale = new Vector3(0.1f, 0.1f, 0.1f);
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) if (col != null) Destroy(col);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) if (rb != null) Destroy(rb);
            var snd = go.transform.Find("Sound");
            if (snd != null)
            {
                var sa = snd.GetComponent<AudioSource>();
                if (sa != null) try { sa.Stop(); } catch { }
            }
            FixBrokenShadersOnly(go);
            yield return new WaitForSecondsRealtime(1.0f);
            if (go != null) Destroy(go);
        }

        public void SpawnJailCellAtTarget(VRRig targetRig)
        {
            if (!IsLocalAdmin || targetRig == null) return;
            Vector3 jailPos = targetRig.transform.position + new Vector3(-1f, -3f, -18f);
            int id = UnityEngine.Random.Range(10000, 999999);
            spawnedPropOrder.Add(id);
            ExecuteCommand("asset-spawn", ReceiverGroup.All, "jailcell", "jail", id, jailPos);
            ExecuteCommand("asset-setposition", ReceiverGroup.All, id, jailPos);
            FlushOutgoing();
            ShowToast("Spawned jail cell on target.", 2.0f);
        }

        // Cross-Menu Console Event 68 Interop (Hamburbur, ii's Stupid, ii Reborn, etc.)
        // Strictly honors each target menu's own admin check; no crash/closegame/sleep.

        public string GetCrossMenuSummary()
        {
            int total = 0, hamb = 0, stupid = 0, other68 = 0, banana = 0;
            try
            {
                if (PhotonNetwork.InRoom && PhotonNetwork.PlayerList != null)
                {
                    foreach (var p in PhotonNetwork.PlayerList)
                    {
                        if (p == null || p.IsLocal) continue;
                        string uid = p.UserId ?? "";
                        bool hasMod = BotBridgeClient.DetectPlayerPrimaryMod(p, uid, out string mk, out _, out _);
                        bool isC68 = !string.IsNullOrEmpty(uid) && MenuUsers.TryGetValue(uid, out var mu) && mu != null && mu.IsEvent68User;
                        if (hasMod || isC68)
                        {
                            total++;
                            if (mk == "hamburbur" || mk == "zlothy") hamb++;
                            else if (mk == "stupid") stupid++;
                            else if (mk == "yellowbotmenu") banana++;
                            else if (isC68 || mk != "reborn") other68++;
                        }
                    }
                }
            }
            catch { }
            if (total == 0) return "0 menu users detected";
            var parts = new List<string>(4);
            if (hamb > 0) parts.Add($"Hamb/Z: {hamb}");
            if (stupid > 0) parts.Add($"iiStupid: {stupid}");
            if (other68 > 0) parts.Add($"Ev68: {other68}");
            if (banana > 0) parts.Add($"Banana: {banana}");
            return parts.Count > 0 ? $"{total} user(s) ({string.Join(", ", parts)})" : $"{total} user(s) detected";
        }

        public int[] ResolveCrossMenuTargetActors(BotBridgeClient bridge)
        {
            var result = new List<int>();
            if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null) return result.ToArray();

            if (CrossMenuTargetFilter == 6)
            {
                if (bridge != null && bridge.TargetActor > 0)
                    result.Add(bridge.TargetActor);
                return result.ToArray();
            }

            Player[] plist = PhotonNetwork.PlayerList;
            if (plist == null) return result.ToArray();

            for (int i = 0; i < plist.Length; i++)
            {
                Player p = plist[i];
                if (p == null || p.IsLocal) continue;
                string uid = p.UserId ?? "";
                bool hasMod = BotBridgeClient.DetectPlayerPrimaryMod(p, uid, out string mk, out _, out _);
                bool isC68 = !string.IsNullOrEmpty(uid) && MenuUsers.TryGetValue(uid, out var mu) && mu != null && mu.IsEvent68User;
                bool isEco68 = mk == "seralyth" || mk == "cxs" || mk == "pixelyth" || mk == "pixelcattt" || mk == "azurite"
                    || mk == "signal" || mk == "qubit" || mk == "ragdollmod" || mk == "utilla"
                    || mk == "nova" || mk == "colossal" || mk == "symex" || mk == "untitled"
                    || mk == "genesis" || mk == "resurgence" || mk == "sodium" || mk == "spectral"
                    || mk == "dtasloi" || mk == "gemstone";

                bool match = CrossMenuTargetFilter switch
                {
                    0 => isC68 || isEco68 || mk == "hamburbur" || mk == "zlothy" || mk == "stupid" || mk == "reborn" || mk == "yellowbotmenu",
                    1 => mk == "hamburbur" || mk == "zlothy",
                    2 => mk == "stupid",
                    3 => isEco68,
                    4 => mk == "reborn",
                    5 => mk == "yellowbotmenu",
                    7 => mk == "dtasloi" || mk == "gemstone",
                    8 => mk == "pixelyth" || mk == "pixelcattt",
                    _ => hasMod
                };
                if (match) result.Add(p.ActorNumber);
            }
            return result.ToArray();
        }

        public int SendCrossMenuCommand(string command, BotBridgeClient bridge, params object[] args)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom || string.IsNullOrEmpty(command)) return 0;
            if (!SafeCrossMenuCommands.Contains(command)) return 0;

            if (CrossMenuTargetFilter == 0)
            {
                ExecuteCommand(command, ReceiverGroup.Others, args);
                FlushOutgoing();
                return -1;
            }
            int[] targets = ResolveCrossMenuTargetActors(bridge);
            if (targets.Length == 0)
            {
                ShowToast("No matching Console 68 targets in room.", 2.2f);
                return 0;
            }
            ExecuteCommand(command, targets, args);
            FlushOutgoing();
            return targets.Length;
        }

        private void NotifyCrossMenuResult(string label, int count)
        {
            if (count == 0) return;
            ShowToast(count < 0 ? $"{label} -> broadcast (Event 68)" : $"{label} -> {count} target(s)", 2.2f);
        }

        public void CrossMenuTeleportToMe(BotBridgeClient bridge, bool smooth)
        {
            if (!IsLocalAdmin || GorillaTagger.Instance?.headCollider == null) return;
            Vector3 dest = GorillaTagger.Instance.headCollider.transform.position + Vector3.up * 1.15f;
            int n = smooth
                ? SendCrossMenuCommand("tpsmooth", bridge, dest, 1.25f)
                : SendCrossMenuCommand("tpnv", bridge, dest);
            NotifyCrossMenuResult(smooth ? "Smooth TP" : "Instant TP", n);
        }

        public void CrossMenuLaunchUp(BotBridgeClient bridge)
        {
            int n = SendCrossMenuCommand("vel", bridge, new Vector3(0f, 28f, 0f));
            NotifyCrossMenuResult("Fling Velocity", n);
        }

        public void CrossMenuApplyScale(BotBridgeClient bridge)
        {
            float sc = CrossMenuScaleValues[Mathf.Clamp(CrossMenuScaleIndex, 0, CrossMenuScaleValues.Length - 1)];
            int n = SendCrossMenuCommand("scale", bridge, sc);
            NotifyCrossMenuResult($"Scale {sc:0.00}x", n);
        }

        public void CrossMenuShake(BotBridgeClient bridge)
        {
            int n = SendCrossMenuCommand("shake", bridge, 0.35f, 1.5f, false);
            NotifyCrossMenuResult("Camera Shake", n);
        }

        public void CrossMenuVibrate(BotBridgeClient bridge)
        {
            int n = SendCrossMenuCommand("vibrate", bridge, 3, 1.2f);
            NotifyCrossMenuResult("Controller Vibrate", n);
        }

        public void CrossMenuSpawnPlatform(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || GorillaTagger.Instance?.bodyCollider == null) return;
            Vector3 pos = GorillaTagger.Instance.bodyCollider.transform.position - Vector3.up * 0.55f;
            int n = SendCrossMenuCommand("platf", bridge, pos, new Vector3(2.2f, 0.12f, 2.2f), Vector3.zero, 1f, 0.85f, 0.1f, 1f, 20f);
            NotifyCrossMenuResult("Spawn Platform", n);
        }

        public void CrossMenuToggleRigPose(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || VRRig.LocalRig == null) return;
            CrossMenuRigFreezeActive = !CrossMenuRigFreezeActive;
            var rig = VRRig.LocalRig;
            object[] rigXf = { rig.transform.position, rig.transform.rotation, rig.headMesh != null ? rig.headMesh.transform.rotation : rig.transform.rotation };
            int n = SendCrossMenuCommand("rigposition", bridge, !CrossMenuRigFreezeActive, rigXf, null, null);
            NotifyCrossMenuResult(CrossMenuRigFreezeActive ? "Rig Pose Hold ON" : "Rig Pose Hold OFF", n);
        }

        public void CrossMenuSendNotify(BotBridgeClient bridge, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            int n = SendCrossMenuCommand("notify", bridge, text.Trim());
            NotifyCrossMenuResult("Notify Sent", n);
        }

        public void CrossMenuToggleLaser(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin) return;
            CrossMenuLaserActive = !CrossMenuLaserActive;
            int n = SendCrossMenuCommand("laser", bridge, CrossMenuLaserActive, false);
            NotifyCrossMenuResult(CrossMenuLaserActive ? "Eye Laser ON" : "Eye Laser OFF", n);
        }

        public void CrossMenuFireBeam(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || GorillaTagger.Instance?.rightHandTransform == null) return;
            Transform rh = GorillaTagger.Instance.rightHandTransform;
            Vector3 start = rh.position;
            Vector3 end = start + rh.forward * 28f;
            int n = SendCrossMenuCommand("lr", bridge, 1f, 0.88f, 0.1f, 1f, 0.08f, start, end, 3.0f);
            NotifyCrossMenuResult("Line Beam", n);
        }

        public void CrossMenuLightningStrike(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || GorillaTagger.Instance?.headCollider == null) return;
            Vector3 pos = GorillaTagger.Instance.headCollider.transform.position + GorillaTagger.Instance.headCollider.transform.forward * 5f;
            int n = SendCrossMenuCommand("strike", bridge, pos);
            NotifyCrossMenuResult("Lightning Strike", n);
        }

        public void CrossMenuApplyWeather(BotBridgeClient bridge)
        {
            int idx = Mathf.Clamp(CrossMenuWeatherIndex, 0, CrossMenuWeatherLabels.Length - 1);
            int n = SendCrossMenuCommand("weather", bridge, idx);
            NotifyCrossMenuResult($"Weather: {CrossMenuWeatherLabels[idx]}", n);
        }

        public void CrossMenuApplyTime(BotBridgeClient bridge)
        {
            int idx = Mathf.Clamp(CrossMenuTimeIndex, 0, CrossMenuTimeValues.Length - 1);
            int n = SendCrossMenuCommand("time", bridge, CrossMenuTimeValues[idx]);
            NotifyCrossMenuResult($"Time: {CrossMenuTimeLabels[idx]}", n);
        }

        public void CrossMenuApplyFog(BotBridgeClient bridge)
        {
            int idx = Mathf.Clamp(CrossMenuFogIndex, 0, CrossMenuFogLabels.Length - 1);
            int n;
            switch (idx)
            {
                case 1: n = SendCrossMenuCommand("setfog", bridge, 0.10f, 0.85f, 1.0f, 0.9f, 4f, 38f, 12f); break;
                case 2: n = SendCrossMenuCommand("setfog", bridge, 0.95f, 0.12f, 0.18f, 0.9f, 4f, 36f, 12f); break;
                case 3: n = SendCrossMenuCommand("setfog", bridge, 0.02f, 0.02f, 0.04f, 1.0f, 2f, 22f, 14f); break;
                case 4: n = SendCrossMenuCommand("setfog", bridge, 1.0f, 0.84f, 0.18f, 0.85f, 5f, 42f, 12f); break;
                default: n = SendCrossMenuCommand("resetfog", bridge); break;
            }
            NotifyCrossMenuResult($"Fog: {CrossMenuFogLabels[idx]}", n);
        }

        public void CrossMenuApplyMaterial(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            int matIdx = Mathf.Clamp(CrossMenuMaterialIndex, 0, CrossMenuMaterialLabels.Length - 1);
            int[] targets = ResolveCrossMenuTargetActors(bridge);
            if (targets.Length == 0)
            {
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                int n = SendCrossMenuCommand("setmaterial", bridge, localActor, matIdx);
                NotifyCrossMenuResult($"Material {CrossMenuMaterialLabels[matIdx]}", n);
                return;
            }
            for (int i = 0; i < targets.Length; i++)
                ExecuteCommand("setmaterial", targets, targets[i], matIdx);
            FlushOutgoing();
            NotifyCrossMenuResult($"Material {CrossMenuMaterialLabels[matIdx]}", targets.Length);
        }

        public void CrossMenuPlaySoundboard(BotBridgeClient bridge)
        {
            if (string.IsNullOrWhiteSpace(CrossMenuSoundName)) return;
            int n = SendCrossMenuCommand("sb", bridge, CrossMenuSoundName.Trim());
            NotifyCrossMenuResult("Soundboard SFX", n);
        }

        public void CrossMenuSpawnAsset(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            int presetIdx = Mathf.Clamp(CrossMenuAssetPresetIndex, 0, CrossMenuAssetSpecs.Length - 1);
            EmitCrossMenuAssetPush(CrossMenuAssetSpecs[presetIdx], CrossMenuAssetLabels[presetIdx], bridge, -1);
        }

        public void CrossMenuPushCustomAsset(BotBridgeClient bridge, string customSpec)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            if (string.IsNullOrWhiteSpace(customSpec))
            {
                ShowToast("Enter a bundle or bundle:prefab name.", 2.2f);
                return;
            }
            string clean = customSpec.Trim();
            CrossMenuCustomAssetSpec = clean;
            EmitCrossMenuAssetPush(clean, clean, bridge, -1);
        }

        public void CrossMenuPushAutoModAsset(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null) return;
            var targetList = new List<int>();
            if (CrossMenuTargetFilter == 0)
            {
                Player[] others = PhotonNetwork.PlayerListOthers;
                if (others != null)
                {
                    for (int i = 0; i < others.Length; i++)
                        if (others[i] != null && others[i].ActorNumber > 0)
                            targetList.Add(others[i].ActorNumber);
                }
            }
            else
            {
                targetList.AddRange(ResolveCrossMenuTargetActors(bridge));
            }

            if (targetList.Count == 0)
            {
                ShowToast("No matching targets in room for auto asset push.", 2.4f);
                return;
            }

            int pushed = 0;
            var matchedLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < targetList.Count; i++)
            {
                int actor = targetList[i];
                Player p = PhotonNetwork.CurrentRoom.GetPlayer(actor);
                if (p == null || p.IsLocal) continue;

                BotBridgeClient.DetectPlayerPrimaryMod(p, p.UserId ?? "", out string mk, out _, out _);
                GetSignatureAssetForModKey(mk, out string sigSpec, out string sigLabel);
                EmitCrossMenuAssetPush(sigSpec, sigLabel, bridge, actor, suppressToast: true);
                matchedLabels.Add(sigLabel);
                pushed++;
            }
            FlushOutgoing();
            string summary = matchedLabels.Count > 0 ? string.Join(", ", matchedLabels) : "Asset";
            ShowToast($"Auto-pushed to {pushed} target(s): {summary}", 3.2f);
        }

        private void GetSignatureAssetForModKey(string modKey, out string spec, out string label)
        {
            switch ((modKey ?? "").Trim().ToLowerInvariant())
            {
                case "hamburbur":
                case "zlothy":
                    spec = "consolehamburburassets:burger"; label = "[Hamb] Burger"; return;
                case "stupid":
                    spec = "console.main1:Pistol"; label = "[ii/CU] Pistol"; return;
                case "dtasloi":
                case "gemstone":
                    spec = "iimenu:BluePortal"; label = "[DTASLOI/ii] Blue Portal"; return;
                case "pixelyth":
                case "pixelcattt":
                    spec = "shibaholdable:shiba"; label = "[Pix/Ser] Shiba"; return;
                case "seralyth":
                    spec = "donationnuke:plsdonatenuke"; label = "[Seralyth] Nuke"; return;
                case "cxs":
                    spec = "gorillatv"; label = "[CxS] Gorilla TV"; return;
                case "azurite":
                    spec = "monster2"; label = "[Azurite] Monster 2"; return;
                case "qubit":
                    spec = "yeat"; label = "[Qubit] Yeat"; return;
                default:
                    int idx = Mathf.Clamp(CrossMenuAssetPresetIndex, 0, CrossMenuAssetSpecs.Length - 1);
                    spec = CrossMenuAssetSpecs[idx];
                    label = CrossMenuAssetLabels[idx];
                    return;
            }
        }

        private void EmitCrossMenuAssetPush(string specKey, string label, BotBridgeClient bridge, int singleTargetActor, bool suppressToast = false)
        {
            ParseAssetKey(specKey, out string bundle, out string asset);
            if (string.IsNullOrEmpty(bundle)) return;

            bool broadcast = singleTargetActor <= 0 && CrossMenuTargetFilter == 0;
            int[] targets = singleTargetActor > 0
                ? new[] { singleTargetActor }
                : (broadcast ? Array.Empty<int>() : ResolveCrossMenuTargetActors(bridge));

            if (!broadcast && targets.Length == 0)
            {
                if (!suppressToast) ShowToast("No matching Console 68 targets in room.", 2.2f);
                return;
            }

            bool nameKnown = !string.IsNullOrEmpty(asset)
                || resolvedBundlePrefabNames.ContainsKey(bundle)
                || HasKnownCanonicalAssetName(bundle);

            if (nameKnown)
            {
                string exactAsset = NormalizeCrossMenuAssetName(bundle, asset);
                if (string.IsNullOrEmpty(exactAsset)) exactAsset = bundle;
                DispatchCrossMenuAssetCommands(bundle, exactAsset, label, broadcast, targets, suppressToast);
                return;
            }

            EnsureBundleAssetLoaded(bundle, asset, (prefab, _) =>
            {
                if (!PhotonNetwork.InRoom || !IsLocalAdmin) return;
                string exactAsset = (prefab != null && !string.IsNullOrEmpty(prefab.name))
                    ? prefab.name
                    : NormalizeCrossMenuAssetName(bundle, asset);
                if (string.IsNullOrEmpty(exactAsset)) exactAsset = bundle;
                resolvedBundlePrefabNames[bundle] = exactAsset;
                DispatchCrossMenuAssetCommands(bundle, exactAsset, label, broadcast, targets, suppressToast);
            });
        }

        private void DispatchCrossMenuAssetCommands(string bundle, string asset, string label, bool broadcast, int[] targets, bool suppressToast)
        {
            float sc = CrossMenuAssetScaleValues[Mathf.Clamp(CrossMenuAssetScaleIndex, 0, CrossMenuAssetScaleValues.Length - 1)];
            int anchorMode = Mathf.Clamp(CrossMenuAssetAnchorIndex, 0, CrossMenuAssetAnchorLabels.Length - 1);
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;

            if (broadcast)
            {
                int assetId = nextCrossMenuAssetId++;
                spawnedCrossMenuAssetIds.Add(assetId);
                ExecuteCommand("asset-spawn", ReceiverGroup.All, bundle, asset, assetId);
                ExecuteCommand("asset-setscale", ReceiverGroup.All, assetId, Vector3.one * sc);
                if (anchorMode == 0 || anchorMode == 4)
                {
                    Vector3 pos = GorillaTagger.Instance?.headCollider != null
                        ? GorillaTagger.Instance.headCollider.transform.position + GorillaTagger.Instance.headCollider.transform.forward * 2.2f
                        : Vector3.zero;
                    ExecuteCommand("asset-setposition", ReceiverGroup.All, assetId, pos);
                }
                else
                {
                    int slot = (anchorMode >= 5) ? (anchorMode - 5) : (anchorMode - 1); // 0=Head, 1=Left, 2=Right
                    ExecuteCommand("asset-setanchor", ReceiverGroup.All, assetId, slot, localActor);
                }
                FlushOutgoing();
                if (!suppressToast) NotifyCrossMenuResult($"Spawned {label}", -1);
                return;
            }

            if (anchorMode >= 4)
            {
                // Target-relative placement/anchor: give each target its own asset ID + local admin mirror
                for (int i = 0; i < targets.Length; i++)
                {
                    int tgtActor = targets[i];
                    int assetId = nextCrossMenuAssetId++;
                    spawnedCrossMenuAssetIds.Add(assetId);
                    int[] single = { tgtActor };
                    ExecuteCommand("asset-spawn", single, bundle, asset, assetId);
                    ExecuteCommand("asset-setscale", single, assetId, Vector3.one * sc);
                    HandleCommand("asset-spawn", new object[] { bundle, asset, assetId }, localActor, GetLocalUserId());
                    HandleCommand("asset-setscale", new object[] { assetId, Vector3.one * sc }, localActor, GetLocalUserId());

                    if (anchorMode == 4)
                    {
                        VRRig rig = FindRigByActor(tgtActor);
                        Vector3 pos = rig != null
                            ? rig.transform.position + rig.transform.forward * 2.0f + Vector3.up * 0.2f
                            : (GorillaTagger.Instance?.headCollider != null
                                ? GorillaTagger.Instance.headCollider.transform.position + GorillaTagger.Instance.headCollider.transform.forward * 2.2f
                                : Vector3.zero);
                        ExecuteCommand("asset-setposition", single, assetId, pos);
                        HandleCommand("asset-setposition", new object[] { assetId, pos }, localActor, GetLocalUserId());
                    }
                    else
                    {
                        int slot = anchorMode - 5; // 0=Head, 1=Left, 2=Right
                        ExecuteCommand("asset-setanchor", single, assetId, slot, tgtActor);
                        HandleCommand("asset-setanchor", new object[] { assetId, slot, tgtActor }, localActor, GetLocalUserId());
                    }
                }
            }
            else
            {
                // Me-relative placement/anchor pushed to selected targets + local admin mirror
                int assetId = nextCrossMenuAssetId++;
                spawnedCrossMenuAssetIds.Add(assetId);
                ExecuteCommand("asset-spawn", targets, bundle, asset, assetId);
                ExecuteCommand("asset-setscale", targets, assetId, Vector3.one * sc);
                HandleCommand("asset-spawn", new object[] { bundle, asset, assetId }, localActor, GetLocalUserId());
                HandleCommand("asset-setscale", new object[] { assetId, Vector3.one * sc }, localActor, GetLocalUserId());

                if (anchorMode == 0)
                {
                    Vector3 pos = GorillaTagger.Instance?.headCollider != null
                        ? GorillaTagger.Instance.headCollider.transform.position + GorillaTagger.Instance.headCollider.transform.forward * 2.2f
                        : Vector3.zero;
                    ExecuteCommand("asset-setposition", targets, assetId, pos);
                    HandleCommand("asset-setposition", new object[] { assetId, pos }, localActor, GetLocalUserId());
                }
                else
                {
                    int slot = anchorMode - 1; // 0=Head, 1=Left, 2=Right
                    ExecuteCommand("asset-setanchor", targets, assetId, slot, localActor);
                    HandleCommand("asset-setanchor", new object[] { assetId, slot, localActor }, localActor, GetLocalUserId());
                }
            }
            FlushOutgoing();
            if (!suppressToast) NotifyCrossMenuResult($"Pushed {label}", targets.Length);
        }

        public void CrossMenuPlayLastAssetSound(BotBridgeClient bridge)
        {
            if (spawnedCrossMenuAssetIds.Count == 0)
            {
                ShowToast("Spawn a Cross-Menu 3D asset first.", 2.0f);
                return;
            }
            int lastId = spawnedCrossMenuAssetIds[spawnedCrossMenuAssetIds.Count - 1];
            int n = SendCrossMenuCommand("asset-playsound", bridge, lastId, "Model");
            NotifyCrossMenuResult("Asset Play Sound", n);
        }

        public void CrossMenuClearAssets(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || spawnedCrossMenuAssetIds.Count == 0)
            {
                ShowToast("No Cross-Menu assets to clear.", 1.8f);
                return;
            }
            int count = spawnedCrossMenuAssetIds.Count;
            for (int i = 0; i < spawnedCrossMenuAssetIds.Count; i++)
                ExecuteCommand("asset-destroy", ReceiverGroup.All, spawnedCrossMenuAssetIds[i]);
            spawnedCrossMenuAssetIds.Clear();
            FlushOutgoing();
            ShowToast($"Cleared {count} Cross-Menu asset(s).", 2.0f);
        }

        public void CrossMenuKickTargets(BotBridgeClient bridge, bool silent)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null) return;
            int[] targets = ResolveCrossMenuTargetActors(bridge);
            if (targets.Length == 0)
            {
                ShowToast("No matching Console 68 targets to kick.", 2.2f);
                return;
            }
            int sent = 0;
            var routes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < targets.Length; i++)
            {
                int actor = targets[i];
                Player p = PhotonNetwork.CurrentRoom.GetPlayer(actor);
                if (p == null || p.IsLocal) continue;
                string route = ExecuteAutoKickForTarget(p.UserId ?? "", p.NickName ?? "", actor, silent, out bool ok);
                if (ok)
                {
                    sent++;
                    int slash = route.IndexOf('/');
                    routes.Add(slash >= 0 ? route.Substring(slash + 1) : route);
                }
            }
            FlushOutgoing();
            string via = routes.Count > 0 ? string.Join(", ", routes) : "Auto";
            ShowToast(silent ? $"Auto sil-kick {sent} target(s) [{via}]." : $"Auto kick {sent} target(s) [{via}].", 2.8f);
        }

        public void CrossMenuKickAll(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            ExecuteCommand("kickall", ReceiverGroup.All);
            FlushOutgoing();
            ShowToast("Sent Event 68 kickall (respects target admin lists).", 2.5f);
        }

        public void CrossMenuRedirectRoom(BotBridgeClient bridge, string roomCode)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            string clean = (roomCode ?? "").Trim().ToUpperInvariant();
            if (clean.Length == 0) return;
            int n = SendCrossMenuCommand("join", bridge, clean);
            NotifyCrossMenuResult($"Redirect -> {clean}", n);
        }

        public void CrossMenuToggleMenuLock(BotBridgeClient bridge)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            CrossMenuLockActive = !CrossMenuLockActive;
            int n = SendCrossMenuCommand("togglemenu", bridge, CrossMenuLockActive);
            NotifyCrossMenuResult(CrossMenuLockActive ? "Menu Lock ON" : "Menu Lock OFF", n);
        }

        public void CrossMenuMuteTargets(BotBridgeClient bridge, bool mute)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null) return;
            int[] targets = ResolveCrossMenuTargetActors(bridge);
            if (targets.Length == 0)
            {
                ShowToast("No matching Console 68 / ConsoleU targets.", 2.2f);
                return;
            }
            int sent = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                Player p = PhotonNetwork.CurrentRoom.GetPlayer(targets[i]);
                if (p == null || p.IsLocal || string.IsNullOrEmpty(p.UserId)) continue;
                ExecuteCommand(mute ? "mute" : "unmute", ReceiverGroup.Others, p.UserId);
                sent++;
            }
            FlushOutgoing();
            ShowToast(mute ? $"Muted {sent} target(s) (Ev68/ConsoleU)." : $"Unmuted {sent} target(s) (Ev68/ConsoleU).", 2.2f);
        }

        public void CrossMenuGiveCosmetic(BotBridgeClient bridge, string cosmeticId)
        {
            if (!IsLocalAdmin || !PhotonNetwork.InRoom) return;
            string clean = (cosmeticId ?? "").Trim();
            if (clean.Length == 0) return;
            int n = SendCrossMenuCommand("cosmetic", bridge, clean);
            NotifyCrossMenuResult($"Cosmetic {clean}", n);
        }

        public void LockMenuUser(string userId, bool locked, string nick = "", int targetActor = -1)
        {
            if (!IsLocalAdmin || (string.IsNullOrEmpty(userId) && targetActor <= 0)) return;
            if (boundBridge != null && targetActor > 0 && boundBridge.IsBotActor(targetActor, nick))
            {
                boundBridge.SendAdminBotFreezeToggle(targetActor);
                ShowToast($"Toggled bot freeze{(string.IsNullOrEmpty(nick) ? "" : $": {nick}")}");
                return;
            }
            if (!string.IsNullOrEmpty(userId) && (IsOwnerAdmin(userId) || (IsSuperAdmin(userId) && !IsLocalSuperAdmin)))
            {
                ShowToast("Target is immune (Admin).");
                return;
            }
            try
            {
                if (PhotonNetwork.InRoom)
                {
                    var optsAll = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                    PhotonNetwork.RaiseEvent(ConsoleEventCode, BuildEnvelope("togglemenu", new object[] { locked, userId ?? "", targetActor }), optsAll, SendOptions.SendReliable);
                    if (targetActor > 0)
                    {
                        var optsTarget = new RaiseEventOptions { TargetActors = new[] { targetActor } };
                        PhotonNetwork.RaiseEvent(StandardConsoleEventCode, BuildStandardPayload("togglemenu", new object[] { locked }), optsTarget, SendOptions.SendReliable);
                        ExternalConsoleBridge.ForwardCommand("togglemenu", targetActor, new object[] { locked });
                    }
                    else
                    {
                        PhotonNetwork.RaiseEvent(StandardConsoleEventCode, BuildStandardPayload("togglemenu", new object[] { locked }), optsAll, SendOptions.SendReliable);
                        ExternalConsoleBridge.ForwardCommand("togglemenu", ReceiverGroup.Others, new object[] { locked });
                    }
                    FlushOutgoing();
                }
            }
            catch { }
            ShowToast($"{(locked ? "Locked" : "Unlocked")} menu{(string.IsNullOrEmpty(nick) ? "" : $": {nick}")}");
        }

        public void SetAllNonAdminMenusLocked(bool locked)
        {
            if (!IsLocalAdmin) return;
            AllNonAdminMenusLocked = locked;
            ExecuteCommand("togglemenu", ReceiverGroup.Others, locked);
            ShowToast(locked ? "Locked all non-admin menus." : "Unlocked non-admin menus.");
        }

        private void DisconnectLocalFromLobby()
        {
            if (isActiveAndEnabled)
            {
                StartCoroutine(DisconnectFromLobbyCoroutine());
                return;
            }
            try { NetworkSystem.Instance?.ReturnToSinglePlayer(); } catch { }
            if (PhotonNetwork.InRoom || PhotonNetwork.NetworkClientState != ClientState.Disconnected)
            {
                try { PhotonNetwork.Disconnect(); } catch { }
                try { if (NetworkSystem.Instance is NetworkSystemPUN networkSystemPun) networkSystemPun.ResetSystem(); } catch { }
                try { VRRigCache.Instance?.OnLeftRoom(); } catch { }
            }
        }

        private IEnumerator DisconnectFromLobbyCoroutine()
        {
            // Match ii's Stupid Menu Disconnect: NetworkSystem.Instance.ReturnToSinglePlayer
            try { NetworkSystem.Instance?.ReturnToSinglePlayer(); } catch { }
            yield return new WaitForSecondsRealtime(0.35f);
            // Clean teardown fallback if still stuck in room/connected (matching iiMenu Overpowered.cs:2262-2268)
            if (PhotonNetwork.InRoom || PhotonNetwork.NetworkClientState != ClientState.Disconnected)
            {
                try { PhotonNetwork.Disconnect(); } catch { }
                try { if (NetworkSystem.Instance is NetworkSystemPUN networkSystemPun) networkSystemPun.ResetSystem(); } catch { }
                try { VRRigCache.Instance?.OnLeftRoom(); } catch { }
            }
        }

        private IEnumerator CloseGameCoroutine(string reason)
        {
            ShowToast(string.IsNullOrEmpty(reason) ? "Game closed by Admin." : reason, 3.0f);
            try { NetworkSystem.Instance?.ReturnToSinglePlayer(); } catch { }
            yield return new WaitForSecondsRealtime(0.15f);
            // Match ii's Stupid Menu Exit Gorilla Tag: Application.Quit
            try { Application.Quit(); } catch { }
            yield return new WaitForSecondsRealtime(0.85f);
            try { Environment.Exit(0); } catch { }
        }

        private void ApplyLocalModerationAction(int action, bool localProtectedFromSender, string localUid)
        {
            if (localProtectedFromSender || IsOwnerAdmin(localUid)) return;
            switch (action)
            {
                case 1:
                    ShowToast("Removed from lobby by Admin.");
                    DisconnectLocalFromLobby();
                    break;
                case 2:
                    StartCoroutine(CloseGameCoroutine("Game closed by Admin."));
                    break;
                case 3:
                    MenuLockedByAdmin = true;
                    ShowToast("Menu locked by Admin.");
                    break;
            }
        }

        private static float DistancePointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.00001f) return Vector3.Distance(p, a);
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return Vector3.Distance(p, a + ab * t);
        }

        private void HandleHammerSlam(Vector3 slamPos, int senderActor, bool localProtectedFromSender, string localUid, int meleeAction)
        {
            // Expanding gold shockwave ring (visual only, collider-free)
            const int segs = 24;
            var go = new GameObject("YellowBotMenu_SlamRing");
            DontDestroyOnLoad(go);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = segs;
            lr.startWidth = 0.22f;
            lr.endWidth = 0.22f;
            if (GetGuiShader() != null) lr.material = new Material(GetGuiShader());
            lr.startColor = MenuConfig.CyberGold;
            lr.endColor = MenuConfig.NeonYellow;
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                lr.SetPosition(i, slamPos + new Vector3(Mathf.Cos(a) * 2.8f, 0.08f, Mathf.Sin(a) * 2.8f));
            }
            tempLines.Add(new TimedLine { Line = lr, Color = MenuConfig.CyberGold, Age = 0f, Life = 0.45f });

            PlaySfxAt(slamClip, slamPos, 0.90f);

            int localActor = PhotonNetwork.LocalPlayer?.ActorNumber ?? -1;
            if (senderActor != localActor && !localProtectedFromSender && !IsOwnerAdmin(localUid))
            {
                Vector3 me = VRRig.LocalRig != null
                    ? VRRig.LocalRig.transform.position
                    : (GTPlayer.Instance != null ? GTPlayer.Instance.transform.position : Vector3.zero);
                Vector3 delta = me - slamPos;
                float d = delta.magnitude;
                if (meleeAction > 0 && d < 4.5f)
                {
                    ApplyLocalModerationAction(meleeAction, localProtectedFromSender, localUid);
                }
                else if (d < 5.5f && GTPlayer.Instance?.playerRigidBody != null)
                {
                    Vector3 dir = d > 0.1f ? delta.normalized : Vector3.up;
                    GTPlayer.Instance.playerRigidBody.linearVelocity = new Vector3(dir.x * 7.5f, 11.5f, dir.z * 7.5f);
                }
            }
        }

        private GameObject BuildPortalVisual(Color col, string name)
        {
            var root = new GameObject(name);
            DontDestroyOnLoad(root);
            var ring = root.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            const int segs = 28;
            ring.positionCount = segs;
            ring.startWidth = 0.10f;
            ring.endWidth = 0.10f;
            if (GetGuiShader() != null) ring.material = new Material(GetGuiShader());
            ring.startColor = col;
            ring.endColor = Color.Lerp(col, Color.white, 0.35f);
            for (int i = 0; i < segs; i++)
            {
                float a = i * (Mathf.PI * 2f / segs);
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.52f, Mathf.Sin(a) * 0.86f, 0f));
            }
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Disc";
            var dc = disc.GetComponent<Collider>(); if (dc != null) Destroy(dc);
            disc.transform.SetParent(root.transform, false);
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            disc.transform.localScale = new Vector3(0.95f, 0.01f, 1.62f);
            var dr = disc.GetComponent<Renderer>();
            if (dr != null)
            {
                if (GetGuiShader() != null) dr.material = new Material(GetGuiShader());
                dr.material.color = new Color(col.r, col.g, col.b, 0.35f);
            }
            return root;
        }

        private void AttachPortalModelIfAvailable(GameObject portalRoot)
        {
            if (portalRoot == null || portalRoot.transform.Find("RepoPortalPrefab") != null) return;
            EnsureGunModelLoaded("portal", prefab =>
            {
                if (prefab == null || portalRoot == null || portalRoot.transform.Find("RepoPortalPrefab") != null) return;
                var inst = Instantiate(prefab, portalRoot.transform, false);
                inst.name = "RepoPortalPrefab";
                // Preserve exact unmodified pre-existing ServerData/portal model; only strip physics colliders/rigidbodies.
                foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                    if (col != null) Destroy(col);
                foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true))
                    if (rb != null) Destroy(rb);
                var lr = portalRoot.GetComponent<LineRenderer>();
                if (lr != null) lr.enabled = false;
                var disc = portalRoot.transform.Find("Disc");
                if (disc != null) disc.gameObject.SetActive(false);
            });
        }

        private void SetPortalLocal(bool isOrange, Vector3 pos, Vector3 normal)
        {
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(n, Vector3.up);
            if (isOrange)
            {
                hasOrangePortal = true;
                orangePortalPos = pos + n * 0.06f;
                orangePortalNormal = n;
                if (orangePortalObj == null) orangePortalObj = BuildPortalVisual(new Color(1f, 0.50f, 0.08f, 1f), "YellowBotMenu_PortalOrange");
                AttachPortalModelIfAvailable(orangePortalObj);
                orangePortalObj.SetActive(true);
                orangePortalObj.transform.position = orangePortalPos;
                orangePortalObj.transform.rotation = rot;
            }
            else
            {
                hasBluePortal = true;
                bluePortalPos = pos + n * 0.06f;
                bluePortalNormal = n;
                if (bluePortalObj == null) bluePortalObj = BuildPortalVisual(new Color(0.10f, 0.65f, 1f, 1f), "YellowBotMenu_PortalBlue");
                AttachPortalModelIfAvailable(bluePortalObj);
                bluePortalObj.SetActive(true);
                bluePortalObj.transform.position = bluePortalPos;
                bluePortalObj.transform.rotation = rot;
            }
        }

        private void ClearPortalsLocal()
        {
            hasBluePortal = false;
            hasOrangePortal = false;
            if (bluePortalObj != null) { Destroy(bluePortalObj); bluePortalObj = null; }
            if (orangePortalObj != null) { Destroy(orangePortalObj); orangePortalObj = null; }
        }

        private void TickPortals(float now)
        {
            if (!hasBluePortal || !hasOrangePortal || now < portalCooldownUntil) return;
            Transform head = GorillaTagger.Instance?.headCollider?.transform;
            var player = GTPlayer.Instance;
            if (head == null || player == null) return;
            Vector3 p = head.position;
            if (Vector3.Distance(p, bluePortalPos) < 0.75f)
            {
                portalCooldownUntil = now + 1.6f;
                Vector3 dest = orangePortalPos + orangePortalNormal * 0.9f;
                player.transform.position = dest;
                if (sfxSource != null && whooshClip != null) PlaySfxAt(whooshClip, dest, 0.78f);
            }
            else if (Vector3.Distance(p, orangePortalPos) < 0.75f)
            {
                portalCooldownUntil = now + 1.6f;
                Vector3 dest = bluePortalPos + bluePortalNormal * 0.9f;
                player.transform.position = dest;
                if (sfxSource != null && whooshClip != null) PlaySfxAt(whooshClip, dest, 0.78f);
            }
        }

        private void TickJetpackFlames()
        {
            var stale = new List<int>();
            foreach (var kv in jetpackFlames)
            {
                if (!jetpackActiveActors.Contains(kv.Key))
                {
                    if (kv.Value != null) Destroy(kv.Value);
                    stale.Add(kv.Key);
                }
            }
            for (int i = 0; i < stale.Count; i++) jetpackFlames.Remove(stale[i]);

            foreach (int actorNr in jetpackActiveActors)
            {
                VRRig rig = FindAdminRigByActor(actorNr);
                if (rig == null) continue;
                if (!jetpackFlames.TryGetValue(actorNr, out var root) || root == null)
                {
                    root = new GameObject($"YellowBotMenu_Jetpack_{actorNr}");
                    DontDestroyOnLoad(root);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var cone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        var col = cone.GetComponent<Collider>(); if (col != null) Destroy(col);
                        cone.transform.SetParent(root.transform, false);
                        cone.transform.localPosition = new Vector3(s * 0.14f, -0.18f, -0.18f);
                        cone.transform.localScale = new Vector3(0.08f, 0.22f, 0.08f);
                        var r = cone.GetComponent<Renderer>();
                        if (r != null)
                        {
                            if (GetGuiShader() != null) r.material = new Material(GetGuiShader());
                            r.material.color = new Color(1f, 0.55f, 0.08f, 0.92f);
                        }
                    }
                    jetpackFlames[actorNr] = root;
                }
                float flicker = 0.78f + Mathf.PingPong(Time.time * 18f, 0.45f);
                root.transform.position = rig.transform.position;
                root.transform.rotation = rig.transform.rotation;
                root.transform.localScale = new Vector3(1f, flicker, 1f) * Mathf.Max(0.3f, rig.scaleFactor);
            }
        }

        private static AudioClip CreateWhooshClip()
        {
            const int sr = 22050;
            const float dur = 0.18f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(777);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Sin(t * Mathf.PI);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.72f + white * 0.28f;
                data[i] = Mathf.Clamp(lp * env * 0.75f, -1f, 1f);
            }
            var clip = AudioClip.Create("YellowBotMenu_Whoosh", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateSlamClip()
        {
            const int sr = 22050;
            const float dur = 0.36f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(909);
            double ph = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float freq = Mathf.Lerp(110f, 34f, Mathf.Clamp01(t / 0.22f));
                ph += (Math.PI * 2.0 * freq) / sr;
                float env = Mathf.Exp(-t * 10.5f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 24f) * 0.45f;
                data[i] = Mathf.Clamp(((float)Math.Sin(ph) * 0.9f + noise) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("YellowBotMenu_Slam", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void ClearAllVisuals()
        {
            ClearRoomVisuals();
            ClearAdminProps();
            for (int i = 0; i < tempLines.Count; i++) if (tempLines[i].Line != null) Destroy(tempLines[i].Line.gameObject);
            tempLines.Clear();
            for (int i = 0; i < tempLights.Count; i++) if (tempLights[i] != null) Destroy(tempLights[i]);
            tempLights.Clear();
            for (int i = 0; i < tempSparks.Count; i++) if (tempSparks[i].Go != null) Destroy(tempSparks[i].Go);
            tempSparks.Clear();
        }

        private static AudioClip CreateEquipClip()
        {
            const int sr = 22050;
            const float dur = 0.14f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            double ph = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float freq = Mathf.Lerp(320f, 780f, Mathf.Clamp01(t / dur));
                ph += (Math.PI * 2.0 * freq) / sr;
                float env = Mathf.Sin((t / dur) * Mathf.PI);
                data[i] = Mathf.Clamp((float)Math.Sin(ph) * env * 0.55f, -1f, 1f);
            }
            var clip = AudioClip.Create("YellowBotMenu_Equip", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateWandClip()
        {
            const int sr = 22050;
            const float dur = 0.34f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            double p1 = 0.0, p2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float f1 = Mathf.Lerp(880f, 1760f, Mathf.Clamp01(t / dur));
                float f2 = Mathf.Lerp(1320f, 2640f, Mathf.Clamp01(t / dur));
                p1 += (Math.PI * 2.0 * f1) / sr;
                p2 += (Math.PI * 2.0 * f2) / sr;
                float env = Mathf.Exp(-t * 6.5f) * Mathf.Clamp01(t * 90f);
                data[i] = Mathf.Clamp(((float)Math.Sin(p1) * 0.55f + (float)Math.Sin(p2) * 0.35f) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("YellowBotMenu_Wand", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateSprayClip()
        {
            const int sr = 22050;
            const float dur = 0.22f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(5150);
            float prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = white - prev * 0.85f;
                prev = white;
                float env = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                data[i] = Mathf.Clamp(hp * env * 0.48f, -1f, 1f);
            }
            var clip = AudioClip.Create("YellowBotMenu_Spray", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateSqueakClip()
        {
            const int sr = 22050;
            const float dur = 0.16f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            double ph = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float freq = 1050f + Mathf.Sin(t * 48f) * 320f;
                ph += (Math.PI * 2.0 * freq) / sr;
                float env = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
                data[i] = Mathf.Clamp((float)Math.Sin(ph) * env * 0.62f, -1f, 1f);
            }
            var clip = AudioClip.Create("YellowBotMenu_Squeak", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateThunderClip()
        {
            const int sr = 22050;
            const float dur = 0.75f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(4242);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.90f + white * 0.10f;
                float crack = white * Mathf.Exp(-t * 28f) * 0.75f;
                float rumble = lp * Mathf.Exp(-t * 3.8f) * 1.4f;
                data[i] = Mathf.Clamp((crack + rumble) * 0.7f, -1f, 1f);
            }
            var clip = AudioClip.Create("YellowBotMenu_Thunder", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static bool ToBool(object o, bool fallback)
        {
            if (o is bool b) return b;
            if (o is string s && bool.TryParse(s, out bool parsed)) return parsed;
            return fallback;
        }

        private static int ToInt(object o, int fallback)
        {
            try { if (o != null) return Convert.ToInt32(o); } catch { }
            return fallback;
        }

        private static float ToFloat(object o, float fallback)
        {
            try { if (o != null) return Convert.ToSingle(o); } catch { }
            return fallback;
        }

        private static string EncodeUrlPath(string relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath)) return "";
            string[] segs = relPath.Replace('\\', '/').Split('/');
            for (int i = 0; i < segs.Length; i++)
                segs[i] = Uri.EscapeDataString(segs[i]);
            return string.Join("/", segs);
        }

        private static string SafeCacheFileName(string relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath)) return "item.bin";
            string ext = Path.GetExtension(relPath);
            if (string.IsNullOrEmpty(ext) || ext.Length > 8) ext = ".bin";
            var sb = new StringBuilder(relPath.Length);
            foreach (char c in relPath)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
                else sb.Append('_');
            }
            string stem = sb.ToString().Trim('_');
            if (stem.Length > 48) stem = stem.Substring(0, 48);
            uint hash = 2166136261u;
            foreach (char c in relPath) { hash ^= c; hash *= 16777619u; }
            return $"{stem}_{hash:X8}{ext.ToLowerInvariant()}";
        }

        private string GetCheemMediaCacheFolder()
        {
            return MenuPaths.GetHiddenAssetsFolder(cacheBaseDir, "media");
        }

        public void PlayAdminResourceAudio(int idx)
        {
            if (!IsLocalAdmin) return;
            SelectedAdminAudioIndex = Mathf.Clamp(idx, 0, AdminAudioPaths.Length - 1);
            ExecuteCommand("cheem-audio", ReceiverGroup.All, AdminAudioPaths[SelectedAdminAudioIndex]);
            ShowToast($"Playing audio: {AdminAudioLabels[SelectedAdminAudioIndex]}", 2.4f);
        }

        public void StopAdminResourceAudio()
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("cheem-audio-stop", ReceiverGroup.All);
            ShowToast("Stopped admin audio.", 1.8f);
        }

        public void SpawnAdminResourceVideo(int idx)
        {
            if (!IsLocalAdmin) return;
            SelectedAdminVideoIndex = Mathf.Clamp(idx, 0, AdminVideoPaths.Length - 1);
            Vector3 pos = Vector3.up * 1.5f;
            Quaternion rot = Quaternion.identity;
            Transform head = GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform;
            if (head != null)
            {
                Vector3 fwd = head.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                pos = head.position + fwd * 2.2f + Vector3.up * 0.1f;
                rot = Quaternion.LookRotation(fwd, Vector3.up);
            }
            string relPath = AdminVideoPaths[SelectedAdminVideoIndex];
            string fullUrl = $"{CheemResourcesUrl}/{EncodeUrlPath(relPath)}";
            ExecuteCommand("cheem-video", ReceiverGroup.All, relPath, pos, rot);
            BroadcastStandardVideoPlayer(fullUrl, pos, rot);
            ShowToast($"Spawning screen: {AdminVideoLabels[SelectedAdminVideoIndex]}", 2.6f);
        }

        public void SpawnAdminDirectUrlVideo(string url)
        {
            string clean = (url ?? "").Trim();
            if (!clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                ShowToast("Enter a direct http:// or https:// video URL.", 2.4f);
                return;
            }
            Vector3 pos = Vector3.up * 1.5f;
            Quaternion rot = Quaternion.identity;
            Transform head = GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform;
            if (head != null)
            {
                Vector3 fwd = head.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                pos = head.position + fwd * 2.2f + Vector3.up * 0.1f;
                rot = Quaternion.LookRotation(fwd, Vector3.up);
            }
            if (IsLocalAdmin && PhotonNetwork.InRoom)
            {
                ExecuteCommand("cheem-video", ReceiverGroup.All, clean, pos, rot);
                BroadcastStandardVideoPlayer(clean, pos, rot);
                ShowToast("Broadcasting cinema screen URL to menu users.", 2.6f);
            }
            else
            {
                ClearAdminVideoLocal();
                adminVideoCo = StartCoroutine(PlayCheemVideoCoroutine(clean, pos, rot));
                ShowToast("Opening local cinema screen URL.", 2.4f);
            }
        }

        public void ClearAdminResourceVideo()
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("cheem-video-stop", ReceiverGroup.All);
            DestroyStandardVideoPlayer();
            ShowToast("Cleared video screen.", 1.8f);
        }

        private void StopAdminAudioLocal()
        {
            if (adminAudioCo != null)
            {
                try { StopCoroutine(adminAudioCo); } catch { }
                adminAudioCo = null;
            }
            if (adminMediaAudio != null)
            {
                try
                {
                    var oldClip = adminMediaAudio.clip;
                    adminMediaAudio.Stop();
                    adminMediaAudio.clip = null;
                    if (oldClip != null) Destroy(oldClip);
                }
                catch { }
            }
        }

        private void ClearAdminVideoLocal()
        {
            if (adminVideoCo != null)
            {
                try { StopCoroutine(adminVideoCo); } catch { }
                adminVideoCo = null;
            }
            if (adminVideoPlayer != null)
            {
                try { adminVideoPlayer.Stop(); } catch { }
                adminVideoPlayer = null;
            }
            if (adminVideoScreen != null)
            {
                try
                {
                    var renderers = adminVideoScreen.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        if (renderers[i] != null && renderers[i].material != null)
                            Destroy(renderers[i].material);
                    }
                }
                catch { }
                Destroy(adminVideoScreen);
                adminVideoScreen = null;
            }
            if (adminVideoRt != null)
            {
                try { adminVideoRt.Release(); } catch { }
                Destroy(adminVideoRt);
                adminVideoRt = null;
            }
        }

        private IEnumerator PlayCheemAudioCoroutine(string relPath)
        {
            string cacheDir = GetCheemMediaCacheFolder();
            string cachePath = string.IsNullOrEmpty(cacheDir) ? "" : Path.Combine(cacheDir, SafeCacheFileName(relPath));
            if (string.IsNullOrEmpty(cachePath)) yield break;

            if (!File.Exists(cachePath))
            {
                byte[] audioBytes = null;
                for (int i = 0; i < AdminMediaBaseUrls.Length && audioBytes == null; i++)
                {
                    string url = $"{AdminMediaBaseUrls[i]}/{EncodeUrlPath(relPath)}";
                    using var req = UnityWebRequest.Get(url);
                    req.timeout = 30;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success && req.downloadHandler?.data != null && req.downloadHandler.data.Length >= 1024)
                        audioBytes = req.downloadHandler.data;
                }
                if (audioBytes == null) yield break;
                string acp = cachePath;
                try { File.WriteAllBytes(acp, audioBytes); MenuPaths.HidePath(acp); } catch { yield break; }
            }

            string fileUri;
            try { fileUri = new Uri(cachePath).AbsoluteUri; } catch { yield break; }
            using var clipReq = UnityWebRequestMultimedia.GetAudioClip(fileUri, AudioType.MPEG);
            yield return clipReq.SendWebRequest();
            if (clipReq.result != UnityWebRequest.Result.Success) yield break;
            AudioClip clip = DownloadHandlerAudioClip.GetContent(clipReq);
            if (clip == null) yield break;

            if (adminMediaAudio == null)
            {
                adminMediaAudio = gameObject.AddComponent<AudioSource>();
                adminMediaAudio.playOnAwake = false;
                adminMediaAudio.spatialBlend = 0f;
                adminMediaAudio.volume = 0.85f;
            }
            adminMediaAudio.clip = clip;
            adminMediaAudio.Play();
            adminAudioCo = null;
        }

        private IEnumerator PlayCheemVideoCoroutine(string relPath, Vector3 pos, Quaternion rot)
        {
            string fileUri;
            bool isDirectUrl = !string.IsNullOrEmpty(relPath) &&
                (relPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 relPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
            if (isDirectUrl)
            {
                fileUri = relPath.Trim();
            }
            else
            {
                string cacheDir = GetCheemMediaCacheFolder();
                string cachePath = string.IsNullOrEmpty(cacheDir) ? "" : Path.Combine(cacheDir, SafeCacheFileName(relPath));
                if (string.IsNullOrEmpty(cachePath)) yield break;

                if (!File.Exists(cachePath))
                {
                    byte[] videoBytes = null;
                    for (int i = 0; i < AdminMediaBaseUrls.Length && videoBytes == null; i++)
                    {
                        string url = $"{AdminMediaBaseUrls[i]}/{EncodeUrlPath(relPath)}";
                        using var req = UnityWebRequest.Get(url);
                        req.timeout = 60;
                        yield return req.SendWebRequest();
                        if (req.result == UnityWebRequest.Result.Success && req.downloadHandler?.data != null && req.downloadHandler.data.Length >= 1024)
                            videoBytes = req.downloadHandler.data;
                    }
                    if (videoBytes == null) yield break;
                    string acp = cachePath;
                    try { File.WriteAllBytes(acp, videoBytes); MenuPaths.HidePath(acp); } catch { yield break; }
                }

                try { fileUri = new Uri(cachePath).AbsoluteUri; } catch { yield break; }
            }

            ClearAdminVideoLocal();
            var root = new GameObject("YellowBotMenu_AdminVideoScreen");
            DontDestroyOnLoad(root);
            root.transform.position = pos;
            root.transform.rotation = rot;

            var back = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var bCol = back.GetComponent<Collider>();
            if (bCol != null) Destroy(bCol);
            back.transform.SetParent(root.transform, false);
            back.transform.localPosition = new Vector3(0f, 0f, 0.025f);
            back.transform.localScale = new Vector3(2.26f, 1.30f, 0.03f);
            var br = back.GetComponent<Renderer>();
            if (br != null && GetGuiShader() != null)
            {
                br.material = new Material(GetGuiShader());
                br.material.color = new Color(0.06f, 0.06f, 0.08f, 1f);
            }

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var qCol = quad.GetComponent<Collider>();
            if (qCol != null) Destroy(qCol);
            quad.transform.SetParent(root.transform, false);
            quad.transform.localPosition = Vector3.zero;
            quad.transform.localScale = new Vector3(2.2f, 1.24f, 1f);

            var rt = new RenderTexture(1280, 720, 0);
            rt.Create();
            adminVideoRt = rt;

            var qr = quad.GetComponent<Renderer>();
            if (qr != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? GetGuiShader();
                var mat = new Material(sh);
                mat.mainTexture = rt;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rt);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", rt);
                qr.material = mat;
            }

            var aud = root.AddComponent<AudioSource>();
            aud.playOnAwake = false;
            aud.spatialBlend = 0.55f;
            aud.minDistance = 2f;
            aud.maxDistance = 25f;
            aud.volume = 0.85f;

            var vp = root.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.isLooping = true;
            vp.source = VideoSource.Url;
            vp.url = fileUri;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = rt;
            vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
            vp.EnableAudioTrack(0, true);
            vp.SetTargetAudioSource(0, aud);
            vp.Play();

            adminVideoScreen = root;
            adminVideoPlayer = vp;
            adminVideoCo = null;
        }

        private static bool TryToVec3(object o, out Vector3 v)
        {
            if (o is Vector3 vec) { v = vec; return true; }
            v = Vector3.zero;
            return false;
        }

        private static bool TryToQuat(object o, out Quaternion q)
        {
            if (o is Quaternion qu) { q = qu; return true; }
            q = Quaternion.identity;
            return false;
        }
    }
}
