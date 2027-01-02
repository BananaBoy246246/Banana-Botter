using System.Drawing;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace BotEngine;

public sealed class MainForm : Form
{
    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    internal static void ComputeKeyboardMouseJoystick(
        bool up, bool down, bool left, bool right,
        bool altUp, bool altDown, bool turnLeft, bool turnRight,
        float padX, float padY,
        float mouseTurnX, float mouseUpDown, float wheelUpDown,
        out float joyX, out float joyY, out float joyUd, out float joyTurn)
    {
        float kx = (right ? 1f : 0f) - (left ? 1f : 0f);
        float ky = (up ? 1f : 0f) - (down ? 1f : 0f);
        if (kx != 0f || ky != 0f)
        {
            float km = (float)Math.Sqrt(kx * kx + ky * ky);
            if (km > 1f) { kx /= km; ky /= km; }
        }

        float px = Math.Clamp(padX, -1f, 1f);
        float py = Math.Clamp(padY, -1f, 1f);
        float kMagSq = kx * kx + ky * ky;
        float pMagSq = px * px + py * py;
        if (pMagSq > kMagSq) { joyX = px; joyY = py; }
        else { joyX = kx; joyY = ky; }

        float kbUd = (altUp ? 1f : 0f) - (altDown ? 1f : 0f);
        float bestUd = kbUd;
        if (Math.Abs(mouseUpDown) > Math.Abs(bestUd)) bestUd = mouseUpDown;
        if (Math.Abs(wheelUpDown) > Math.Abs(bestUd)) bestUd = wheelUpDown;
        joyUd = Math.Clamp(bestUd, -1f, 1f);

        float kbTurn = (turnRight ? 1f : 0f) - (turnLeft ? 1f : 0f);
        float bestTurn = kbTurn;
        if (Math.Abs(mouseTurnX) > Math.Abs(bestTurn)) bestTurn = mouseTurnX;
        joyTurn = Math.Clamp(bestTurn, -1f, 1f);
    }

    private static readonly Color BgWindow = Color.FromArgb(24, 26, 31);
    private static readonly Color BgPanel = Color.FromArgb(34, 37, 44);
    private static readonly Color BgInput = Color.FromArgb(44, 48, 58);
    private static readonly Color BgLog = Color.FromArgb(16, 18, 22);
    private static readonly Color FgText = Color.FromArgb(232, 236, 241);
    private static readonly Color FgMuted = Color.FromArgb(154, 164, 178);
    private static readonly Color AccentBlue = Color.FromArgb(59, 130, 246);
    private static readonly Color AccentRed = Color.FromArgb(200, 56, 56);
    private static readonly Color AccentGreen = Color.FromArgb(46, 160, 96);
    private static readonly Color BtnSecondary = Color.FromArgb(56, 62, 74);

    private readonly string configPath;
    private readonly string accountsDir;
    private readonly int defaultPort;

    private List<BotAccount> accounts = new();
    private readonly object sessionsLock = new();
    private readonly Dictionary<string, SteamSession> liveSessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> steamSignInLocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> accountStatusNotes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> manuallySignedOut = new(StringComparer.OrdinalIgnoreCase);
    private int sessionWatchdogBusy;
    private int watchdogTickDivider;
    private FileSystemWatcher accountsWatcher;
    private System.Windows.Forms.Timer accountsReloadDebounceTimer;
    private long suppressAccountsWatcherUntilTicks;
    private volatile bool pendingWatcherReload;

    private readonly object botsLock = new();
    private readonly List<Bot> bots = new();
    private readonly Dictionary<int, string> botAccountMap = new();
    private readonly HashSet<int> rejoiningSlots = new();
    private volatile bool rejoiningAll;

    private CancellationTokenSource loginCts;
    private CancellationTokenSource autoLoginCts;
    private bool loginInProgress;

    private CancellationTokenSource tickCts;
    private volatile bool spawning;
    private volatile BotState menuState;
    private volatile BotState uiStateSnapshot;
    private TcpClient menuTcp;
    private NetworkStream menuStream;
    private CancellationTokenSource menuCts;
    private CancellationTokenSource autoLinkCts;
    private readonly object menuWriteLock = new();
    private volatile bool menuConnecting;
    private static readonly JsonSerializerOptions MenuStateJsonOptions = new() { PropertyNameCaseInsensitive = true };
    private sealed class FastLegPoseOverlay
    {
        public V3 Pos;
        public V3 Forward;
        public V3 Vel;
        public bool HasVel;
        public float GroundY;
        public bool HasGroundY;
        public Q4 BodyRot;
        public bool HasBodyRot;
        public int WalkSimState;
        public int WalkSimGesture;
        public int WalkSimHeadGesture;
        public float WalkSimFlipPitch;
        public float WalkSimFlipRoll;
        public float WalkSimPhase;
        public float WalkSimSpeed;
        public float WalkSimDirX;
        public float WalkSimDirZ;
        public float WalkSimPitchDeg;
        public V3 WalkSimSlideDir;
        public bool WalkSimSlideLeftLead;
        public long Seq;
        public double ReceivedAt;
        public bool SyncTick;
        public V3 HeadRotEuler;
        public bool HasHeadRot;
        public float LegTorsoGap;
        public bool HasLegTorsoGap;
        public float LegKneeBend;
        public bool HasLegKneeBend;
        public bool NemesisPuppetRide;
        public bool PuppetWalkSim;
        public bool PuppetMech;
        public bool HasPuppetMech;
        public bool HasIkData;
        public Q4 IkBodyInitRot;
        public V3 IkLeftElbow;
        public V3 IkRightElbow;
        public bool HasNativeHoldWeld;
        public int NativeHoldViewId;
        public V3 NativeHoldOffset;
        public bool HasSpiderSurface;
        public Q4 SpiderUpperRot = RigMath.Identity;
        public Q4 SpiderLowerRot = RigMath.Identity;
        public V3 SpiderSurfNormal = new(0f, 1f, 0f);
        public V3 SpiderBackNormal = new(0f, 1f, 0f);
        public V3 SpiderFL;
        public V3 SpiderFR;
        public V3 SpiderBL;
        public V3 SpiderBR;
        public V3 SpiderNormFL = new(0f, 1f, 0f);
        public V3 SpiderNormFR = new(0f, 1f, 0f);
        public V3 SpiderNormBL = new(0f, 1f, 0f);
        public V3 SpiderNormBR = new(0f, 1f, 0f);
        public int SpiderSkitterSeq;
        public bool SpiderSkitterIsLeft;
        public bool SpiderSkitterIsFront;
        public bool HasFbtLegs;
        public V3 FbtHipPos;
        public Q4 FbtHipRot = RigMath.Identity;
        public V3 FbtLFootPos;
        public V3 FbtLFootFwd = new(0f, 0f, 1f);
        public V3 FbtLFootUp = new(0f, 1f, 0f);
        public V3 FbtRFootPos;
        public V3 FbtRFootFwd = new(0f, 0f, 1f);
        public V3 FbtRFootUp = new(0f, 1f, 0f);
        public bool FbtHasKnees;
        public V3 FbtLKneePos;
        public V3 FbtRKneePos;
        public bool FbtHasShKneeDirs;
        public V3 FbtShLeftElbowDir;
        public V3 FbtShRightElbowDir;
        public bool HasUpperPose;
        public Q4 UpperHeadRot;
        public V3 UpperLHandPos;
        public Q4 UpperLHandRot;
        public V3 UpperRHandPos;
        public Q4 UpperRHandRot;
        public bool HasUpperHandPos;
        public int UpperHandPos;
    }
    private volatile FastLegPoseOverlay latestLegPose;
    private long legPoseSeqCounter;
    private double lastLegFlushAt;
    private double nextMode124PairSendAt;
    private double lastLegSyncReceivedAt;
    private double lastBotPosLoopbackAt;
    private bool inProcessSlot0Active;
    private bool inProcessSlot0Joined;
    private bool inProcessSlot0Spawning;
    private int inProcessSlot0Actor;
    private int inProcessSlot0ViewId;
    private string inProcessSlot0Room = "";
    private string inProcessSlot0Nick = "BananaBot";
    private string inProcessSlot0Account = "";
    private readonly object inProcessVoiceLock = new();
    private VoiceClient inProcessSlot0Voice;
    private AuthBundle inProcessSlot0Bundle;
    private string inProcessSlot0Region = "us";
    private string inProcessSlot0Zone = "forest";
    private double inProcessVoiceNextReconnectAt;
    private int inProcessVoiceReconnectAttempts;
    private int inProcessAuthRefreshCount;
    private string inProcessAuthRefreshRoom = "";
    private double lastInProcessRejoinLogAt = -10.0;
    private bool lastLoggedLegPoseActive;
    private bool lastLoggedLegWeldActive;
    private int lastLoggedLegWeldView;
    private bool hasCachedLegIk;
    private Q4 cachedLegIkBodyInit = RigMath.Identity;
    private V3 cachedLegIkLeftElbow;
    private V3 cachedLegIkRightElbow;
    private bool lastLoggedLegIkActive;
    private double lastMenuParseErrLogAt;
    private string lastMenuRoom;
    private string lastMenuRegion;
    private string lastMenuZone;
    private int lastMenuDesired = -1;
    private bool lastMenuJoinOnly;
    private int lastMenuEmoteSeq = -1;
    private bool lastMenuEmoteAudio = true;
    private bool puppetMicAutoStarted;
    private int lastMenuEmoteVolume = -1;
    private float lastMenuEmoteSpeed = -1f;
    private int menuEmoteAudioGen;
    private int lastMenuMode = -1;
    private int statusPushDivider;

    // Left panel controls
    private TextBox txtUsername;
    private TextBox txtPassword;
    private CheckBox chkShowPassword;
    private TextBox txtSharedSecret;
    private CheckBox chkRememberPassword;
    private CheckBox chkPreferGuardCode;
    private Button btnSignIn;
    private Button btnCancelLogin;
    private Button btnImportAccount;
    private Label lblLoginStatus;
    private ListView lvAccounts;
    private Button btnSignInSelected;
    private Button btnSignOut;
    private Button btnRemoveAccount;
    private Button btnReloadAccounts;
    private Button btnSignInAll;
    private Button btnOpenAccountsDir;

    // Bot controls tab
    private TextBox txtRoom;
    private ComboBox cmbRegion;
    private ComboBox cmbZone;
    private TextBox txtNickname;
    private NumericUpDown numBotCount;
    private bool userEditedBotCount;
    private bool suppressBotCountEvent;
    private ComboBox cmbMode;
    private CheckBox chkJoinOnly;
    private Button btnSpawnBots;
    private Button btnDisconnectAll;
    private Button btnQuickFreeze;
    private ListView lvBots;

    // Emotes & Targeting tab
    private ComboBox cmbTargetPlayer;
    private Button btnRefreshTargets;
    private NumericUpDown numOrbitRadius;
    private NumericUpDown numOrbitSpeed;
    private NumericUpDown numOrbitYOffset;
    private ComboBox cmbOrbitStyle;
    private ComboBox cmbFormationControl;
    private ComboBox cmbVoiceFilter;
    private TextBox txtProfileName;
    private float desktopBridgeSlope = 0.28f;
    private int desktopBipedalGait;
    private V3[] desktopCustomOffsets;
    private Button btnOrbitTarget;
    private Button btnTeleportTarget;
    private CheckBox chkCopyMovement;
    private NumericUpDown numCopyDelay;
    private NumericUpDown numCopyStep;
    private CheckBox chkCopyStagger;
    private ComboBox cmbDelayBot;
    private NumericUpDown numBotCustomDelay;
    private Label lblBotDelaySummary;
    private readonly Dictionary<int, float> customBotDelays = new();
    private bool suppressDelayUiEvents;
    private int uiTpSeq;
    private TextBox txtEmoteSearch;
    private ComboBox cmbEmote;
    private NumericUpDown numEmoteSpeed;
    private CheckBox chkEmoteAudio;
    private CheckBox chkCopyTargetMic;
    private CheckBox chkCopyDefaultMic;
    private CheckBox chkCopyMicDuringEmotes;
    private bool suppressDefaultMicEvent;
    private NumericUpDown numEmoteVolume;
    private Button btnPlayEmote;
    private Button btnStopEmote;
    private Label lblEmoteStatus;
    private int activeEmoteIndex = -1;
    private int activeEmoteSeq;
    private string lastLobbyRosterKey = "";

    // Per-Bot Control tab
    private TabControl rightTabs;
    private TabPage tabPerBot;
    private ListView lvPerBot;

    // In-Game Menu (All) remote control tab
    private sealed class RemoteMenuFeature
    {
        public string Id { get; set; } = "";
        public string Tab { get; set; } = "";
        public string Cat { get; set; } = "";
        public string Title { get; set; } = "";
        public string Status { get; set; } = "";
        public bool IsToggle { get; set; }
        public bool IsOn { get; set; }
        public string ActionLabel { get; set; } = "Run";
        public bool HasDropdown { get; set; }
        public string DropdownTitle { get; set; } = "";
        public int DropdownIndex { get; set; }
        public string[] DropdownOptions { get; set; } = Array.Empty<string>();
    }
    private readonly object remoteMenuLock = new();
    private List<RemoteMenuFeature> remoteMenuFeatures = new();
    private bool remoteMenuIsAdmin;
    private bool remoteMenuIsBeta;
    private string remoteMenuRoom = "";
    private readonly object linkedMenuPresenceLock = new();
    private BotDeckHttpServer.DeckLinkedMenuInfo linkedMenuPresence;
    private DateTime linkedMenuPresenceUtc = DateTime.MinValue;
    private string linkedMenuName = "BananaBotMenu";
    private string lastLinkedMenuBanner = "";
    private ComboBox cmbMenuTabFilter;
    private ComboBox cmbMenuCatFilter;
    private TextBox txtMenuSearch;
    private Label lblMenuCatStatus;
    private ListView lvMenuFeatures;
    private Label lblMenuPresetTitle;
    private ComboBox cmbMenuFeaturePreset;
    private Button btnMenuApplyPreset;
    private Button btnMenuActivate;
    private bool suppressMenuFilterEvents;
    private Label lblPerBotSelected;
    private CheckBox chkPerBotEnabled;
    private ComboBox cmbPerBotAction;
    private ComboBox cmbPerBotTarget;
    private NumericUpDown numPerBotRadius;
    private NumericUpDown numPerBotOrbitSpeed;
    private NumericUpDown numPerBotYOffset;
    private NumericUpDown numPerBotDelay;
    private CheckBox chkPerBotSpin;
    private NumericUpDown numPerBotSpinSpeed;
    private ComboBox cmbPerBotEmote;
    private NumericUpDown numPerBotEmoteSpeed;
    private readonly Dictionary<int, BotSlotOverride> slotOverrides = new();
    private int selectedPerBotSlot;
    private int nextSlotTpSeq = 1;
    private bool suppressPerBotUiEvents;

    // Speeds & Sound tab
    private NumericUpDown numWalkSpeed;
    private CheckBox chkGlobalSpin;
    private NumericUpDown numGlobalSpinSpeed;
    private NumericUpDown numUpdateRateHz;
    private NumericUpDown numSpdOrbitSpeed;
    private NumericUpDown numSpdEmoteAnim;
    private NumericUpDown numSndMasterVol;
    private CheckBox chkHqMic;
    private NumericUpDown numSndEmoteVol;
    private NumericUpDown numSndEmoteSpeed;
    private NumericUpDown numSndTargetMicVol;
    private NumericUpDown numSndTargetMicSpeed;
    private NumericUpDown numSndDefaultMicVol;
    private NumericUpDown numSndDefaultMicSpeed;
    private bool suppressSpeedSoundSync;

    // Soundboard tab controls
    private TextBox txtSbFolder;
    private TextBox txtSbSearch;
    private ComboBox cmbSbCategory;
    private ListView lvSoundboard;
    private CheckBox chkSbLoop;
    private CheckBox chkSbOverlap;
    private CheckBox chkSbHearLocal;
    private NumericUpDown numSbVol;
    private NumericUpDown numSbSpeed;
    private Label lblSbNowPlaying;
    private bool suppressSbEvents;

    // AI Bot tab controls
    private CheckBox chkAiEnabled;
    private CheckBox chkAiListenLobby;
    private CheckBox chkAiListenMic;
    private ComboBox cmbAiListenMode;
    private ComboBox cmbAiHandShape;
    private ComboBox cmbAiConvoMode;
    private ComboBox cmbAiConvoTopic;
    private ComboBox cmbPerBotAiPartner;
    private TextBox txtAiAllowedPeople;
    private NumericUpDown numAiPauseMs;
    private ComboBox cmbSkyShape;
    private int uiTourStopIdx;
    private ComboBox cmbAiVoice;
    private NumericUpDown numAiRate;
    private NumericUpDown numAiVolume;
    private TextBox txtAiWakeWord;
    private TextBox txtAiAsk;
    private TextBox txtAiApiUrl;
    private TextBox txtAiApiModel;
    private TextBox txtAiApiKey;
    private RichTextBox rtbAiLog;
    private Label lblAiStatus;
    private TextBox txtQuickTts;
    private CheckBox chkQuickWaitTarget;
    private CheckBox chkAiWaitTarget;
    private volatile bool aiModeForceEnabled = true;
    private bool suppressAiEvents;

    // Pose & Physics tab + VR Grab & Multi-Bot Formation coordinators
    private readonly BotGrabCoordinator grabCoordinator = new();
    private readonly BotFormationCoordinator formationCoordinator = new();
    private readonly BotPartyCoordinator partyCoordinator = new();
    private readonly BotTagCoordinator tagCoordinator = new();
    private CheckBox chkFreezeBots;
    private CheckBox chkGrabBots;
    private CheckBox chkGrabHands;
    private CheckBox chkGrabHead;
    private CheckBox chkAllowOthersGrab;
    private CheckBox chkTagAll;
    private CheckBox chkTagAura;
    private NumericUpDown numTagAuraRadius;
    private CheckBox chkTagTarget;
    private CheckBox chkFlickTag;
    private CheckBox chkAutoInfectBots;
    private CheckBox chkTagNeverMe;
    private CheckBox chkThrowPhysics;
    private NumericUpDown numThrowStrength;
    private CheckBox chkGravity;
    private NumericUpDown numGravityScale;
    private CheckBox chkAutoFloorY;
    private NumericUpDown numFloorY;
    private ComboBox cmbBodyPose;
    private NumericUpDown numBodyPitch;
    private NumericUpDown numBodyYaw;
    private NumericUpDown numBodyRoll;
    private NumericUpDown numBodySpinSpeed;
    private ComboBox cmbHeadPose;
    private NumericUpDown numHeadPitch;
    private NumericUpDown numHeadYaw;
    private NumericUpDown numHeadRoll;
    private NumericUpDown numHeadSpinSpeed;
    private ComboBox cmbRigPose;
    private ComboBox cmbHandGesture;
    private ComboBox cmbOwlStare;
    private ComboBox cmbRigFx;
    private ComboBox cmbFlipStyle;
    private CheckBox chkRigRecStagger;
    private int uiFlipSeq;
    private int uiRigRecMode;
    private int uiRigRecSeq;
    private ComboBox cmbColorMode;
    private Button btnPickColor;
    private NumericUpDown numRainbowSpeed;
    private CheckBox chkCopyTargetName;
    private CheckBox chkVisualizer;
    private NumericUpDown numVisualizerStrength;
    private float customColorR = 1f, customColorG = 1f, customColorB = 0f;
    private int uiRefreshSeq;
    private bool suppressPoseUiEvents;
    private int uiPoseResetSeq;
    private double nextBotPosPush;
    private int lastMenuSummonSeq = -1;
    private readonly object fileLogLock = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> pendingUiLogs = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> pendingFileLogs = new();
    private static string FileLogPath => Path.Combine(AppContext.BaseDirectory, "botengine.log");

    private sealed class PerBotTargetItem
    {
        public bool UseGlobal { get; init; }
        public int ActorNumber { get; init; }
        public bool IsAuto { get; init; }
        public string Label { get; init; }
        public override string ToString() => Label;
    }

    private sealed class PerBotEmoteItem
    {
        public int Index { get; init; }
        public string Label { get; init; }
        public override string ToString() => Label;
    }

    // Game Menu Bridge controls
    private TextBox txtMenuPort;
    private Button btnMenuConnect;
    private CheckBox chkAutoLinkMenu;
    private Label lblMenuStatus;

    // Config tab
    private TextBox txtCfgPhotonAppId;
    private TextBox txtCfgPhotonVoiceAppId;
    private TextBox txtCfgPhotonAppVersion;
    private TextBox txtCfgPhotonVoiceAppVersion;
    private TextBox txtCfgPhotonAuthAppVersion;
    private TextBox txtCfgPlayfabTitleId;
    private TextBox txtCfgAuthApiBase;
    private TextBox txtCfgMothershipBase;
    private TextBox txtCfgMothershipEnvId;
    private TextBox txtCfgMothershipDeploymentId;
    private TextBox txtCfgSteamAppId;
    private Button btnLoadConfig;
    private Button btnSaveConfig;

    // Log panel
    private RichTextBox rtbLog;
    private Button btnClearLog;
    private System.Windows.Forms.Timer uiRefreshTimer;

    private volatile bool desktopWindowFocused;
    private volatile bool desktopTextInputFocused;
    private volatile float padJoyX, padJoyY, padMouseTurnX, padMouseUpDown, padWheelUpDown, padYawDeg;
    private volatile float liveDeskJoyX, liveDeskJoyY, liveDeskJoyUd, liveDeskJoyTurn;
    private double padWheelUntil;
    private bool padLeftDrag, padRightDrag;
    private Point padLastMouse;
    private Panel pnlJoyPad;
    private Label lblJoyReadout;
    private IntPtr cachedFormHandle;

    private bool IsTextOrListFocused() =>
        ActiveControl is TextBoxBase or ComboBox or NumericUpDown or ListView;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys keyCode = keyData & Keys.KeyCode;
        if (keyCode is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown)
        {
            if (desktopWindowFocused && !IsTextOrListFocused())
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public MainForm(string configPath, string accountsDir, int defaultPort, bool autoConnectMenu = true)
    {
        this.configPath = configPath;
        this.accountsDir = accountsDir;
        this.defaultPort = defaultPort;

        Text = "BotEngine — BananaBot Controller & Menu Bridge";
        Size = new Size(1080, 720);
        MinimumSize = new Size(760, 520);
        AutoScroll = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgWindow;
        ForeColor = FgText;
        Font = new Font("Segoe UI", 9f);

        BuildUi();

        Log.SetSink(AppendLog);
        AiBotBrain.OnAiLogEvent += (kind, speaker, text, model, ms) =>
        {
            if (menuTcp == null) return;
            try
            {
                SendMenuJson(JsonSerializer.Serialize(new
                {
                    t = "ai_event",
                    kind,
                    speaker,
                    text,
                    model,
                    ms
                }));
            }
            catch { }
        };

        try { LoadConfigFromDisk(quiet: true); } catch (Exception ex) { Log.Write($"[startup] LoadConfigFromDisk: {ex.Message}"); }
        try { LoadDesktopPrefs(); } catch (Exception ex) { Log.Write($"[startup] LoadDesktopPrefs: {ex.Message}"); }
        try { EnsureAccountsDir(); } catch (Exception ex) { Log.Write($"[startup] EnsureAccountsDir: {ex.Message}"); }
        try { ReloadAccounts(); } catch (Exception ex) { Log.Write($"[startup] ReloadAccounts: {ex.Message}"); }
        try { SetupAccountsWatcher(); } catch (Exception ex) { Log.Write($"[startup] SetupAccountsWatcher: {ex.Message}"); }
        try { SoundboardLibrary.Initialize(AppContext.BaseDirectory); } catch (Exception ex) { Log.Write($"[startup] SoundboardLibrary.Initialize: {ex.Message}"); }
        grabCoordinator.OnNeckSnapped += _ => { };
        uiStateSnapshot = CaptureUiBotState();
        StartTickLoop();
        try {
        BotDeckHttpServer.Start(
            () =>
            {
                var s = uiStateSnapshot ?? menuState ?? new BotState();
                var botList = new List<BotDeckHttpServer.DeckBotInfo>();
                int joined = 0;
                lock (botsLock)
                {
                    foreach (var b in bots)
                    {
                        bool j = b.Joined;
                        if (j) joined++;
                        botList.Add(new BotDeckHttpServer.DeckBotInfo { slot = b.Slot, name = b.Nickname ?? $"Bot {b.Slot}", joined = j, actorNr = b.ActorNumber, x = b.CurrentPos.x, z = b.CurrentPos.z });
                    }
                }
                BotDeckHttpServer.DeckLinkedMenuInfo linkedSnap;
                DateTime linkedUtc;
                lock (linkedMenuPresenceLock)
                {
                    linkedSnap = linkedMenuPresence;
                    linkedUtc = linkedMenuPresenceUtc;
                }
                double linkedAge = linkedSnap != null ? Math.Max(0, (DateTime.UtcNow - linkedUtc).TotalSeconds) : double.MaxValue;
                bool isMenuLinked = menuTcp != null && linkedSnap != null && linkedAge <= 30.0;
                BotDeckHttpServer.DeckLinkedMenuInfo linkedClone = null;
                if (isMenuLinked)
                {
                    linkedClone = new BotDeckHttpServer.DeckLinkedMenuInfo
                    {
                        linked = true,
                        clientId = linkedSnap.clientId ?? "",
                        displayName = linkedSnap.displayName ?? "Gorilla",
                        role = linkedSnap.role ?? "user",
                        isAdmin = linkedSnap.isAdmin,
                        inRoom = linkedSnap.inRoom,
                        roomCode = linkedSnap.roomCode ?? "",
                        roomHash = linkedSnap.roomHash ?? "",
                        region = linkedSnap.region ?? "",
                        playerCount = linkedSnap.playerCount,
                        maxPlayers = linkedSnap.maxPlayers,
                        isPublic = linkedSnap.isPublic,
                        gameMode = linkedSnap.gameMode ?? "",
                        isMaster = linkedSnap.isMaster,
                        botCount = linkedSnap.botCount > 0 ? linkedSnap.botCount : joined,
                        modCount = linkedSnap.modCount,
                        pingMs = linkedSnap.pingMs,
                        menuVersion = linkedSnap.menuVersion ?? "",
                        updatedSecAgo = (int)Math.Max(0, Math.Round(linkedAge))
                    };
                }
                return new BotDeckHttpServer.DeckStatus
                {
                    ok = true,
                    engineOnline = true,
                    menuLinked = isMenuLinked,
                    linkedMenu = linkedClone,
                    room = !string.IsNullOrWhiteSpace(s.room) ? s.room : (isMenuLinked && linkedClone.inRoom ? linkedClone.roomCode : ""),
                    mode = s.mode,
                    botCount = s.botCount,
                    joinedCount = joined,
                    radius = s.radius,
                    orbitYOffset = s.orbitYOffset,
                    visualizer = s.visualizer,
                    visualizerStrength = s.visualizerStrength,
                    aiListenEnabled = s.aiListenEnabled,
                    voiceFilter = MicPipeline.VoiceFilterMode,
                    soundboardNowPlaying = MicPipeline.ActiveSoundboardName ?? "",
                    emoteCount = FortniteEmoteCatalog.All.Count,
                    soundboardCount = SoundboardLibrary.GetEntriesSnapshot().Count,
                    djNowPlaying = BotMusicDj.NowPlayingTitle,
                    djPlaying = BotMusicDj.IsPlaying,
                    djPaused = BotMusicDj.IsPaused,
                    djAutoDance = BotMusicDj.AutoDance,
                    djQueue = BotMusicDj.QueueTitlesSnapshot,
                    ghostPersona = s.ghostPersona,
                    ghostStage = partyCoordinator.CurrentGhostStage,
                    lanEnabled = BotDeckHttpServer.LanEnabled,
                    lanUrl = BotDeckHttpServer.LanUrl,
                    anchorX = s.pos.x,
                    anchorZ = s.pos.z,
                    trainShrink = s.trainShrink,
                    activeEmoteName = (s.emote >= 0 && s.emote < FortniteEmoteCatalog.All.Count) ? FortniteEmoteCatalog.All[s.emote].Title : "",
                    pcAudioLoopback = s.pcAudioLoopback,
                    bots = botList,
                    soundboard = BotDeckHttpServer.BuildSoundboardList(),
                    emotesSample = BotDeckHttpServer.BuildEmoteSampleList(),
                    recentLogs = Log.GetRecentLines(12)
                };
            },
            cmd =>
            {
                if (cmd.TryGetProperty("cmd", out var cmdEl) && cmdEl.ValueKind == JsonValueKind.String)
                {
                    string deckCmd = cmdEl.GetString() ?? "";
                    if (string.Equals(deckCmd, "menu_catalog_req", StringComparison.OrdinalIgnoreCase))
                    {
                        SendMenuJson("{\"t\":\"menu_catalog_req\"}");
                        return (true, "Requested in-game menu feature catalog.");
                    }
                    if (string.Equals(deckCmd, "menu_feat", StringComparison.OrdinalIgnoreCase))
                    {
                        string fid = cmd.TryGetProperty("fid", out var fEl) && fEl.ValueKind == JsonValueKind.String ? (fEl.GetString() ?? "") : "";
                        string act = cmd.TryGetProperty("act", out var aEl) && aEl.ValueKind == JsonValueKind.String ? (aEl.GetString() ?? "primary") : "primary";
                        int didx = cmd.TryGetProperty("didx", out var dEl) && dEl.ValueKind == JsonValueKind.Number ? dEl.GetInt32() : -1;
                        if (string.IsNullOrWhiteSpace(fid)) return (false, "Missing fid.");
                        SendMenuFeatureAction(fid, act, didx);
                        return (true, $"Sent menu feature {fid}.");
                    }
                }
                return BotDeckHttpServer.ApplyStandardCommand(
                    cmd,
                    () => menuState ??= (uiStateSnapshot?.ShallowCopy() ?? new BotState()),
                    ns => { menuState = ns; uiStateSnapshot = ns; });
            });
        } catch (Exception ex) { Log.Write($"[startup] BotDeckHttpServer.Start: {ex.Message}"); }

        uiRefreshTimer = new System.Windows.Forms.Timer { Interval = 250 };
        uiRefreshTimer.Tick += (_, _) =>
        {
            if (IsHandleCreated && !IsDisposed)
            {
                cachedFormHandle = Handle;
                desktopWindowFocused = GetForegroundWindow() == cachedFormHandle;
                desktopTextInputFocused = ActiveControl is TextBoxBase or ComboBox or NumericUpDown;
            }
            UpdateDesktopJoyUi();
            FlushPendingLogs();
            RefreshTargetPlayersList(force: false);
            uiStateSnapshot = CaptureUiBotState();
            RefreshBotsList();
            UpdateSoundboardNowPlayingLabel();
            if (++statusPushDivider % 2 == 0)
                PushMenuStatusSnapshot();
            if (++watchdogTickDivider >= 180)
            {
                watchdogTickDivider = 0;
                MaybeRunSessionWatchdog();
            }
        };
        uiRefreshTimer.Start();

        Activated += (_, _) =>
        {
            if (IsHandleCreated) cachedFormHandle = Handle;
            desktopWindowFocused = true;
            desktopTextInputFocused = ActiveControl is TextBoxBase or ComboBox or NumericUpDown;
        };
        Deactivate += (_, _) =>
        {
            desktopWindowFocused = false;
            padLeftDrag = false;
            padRightDrag = false;
            padJoyX = 0f;
            padJoyY = 0f;
            padMouseTurnX = 0f;
            padMouseUpDown = 0f;
        };

        Shown += (_, _) =>
        {
            SoundboardLibrary.CatalogChanged += OnSoundboardCatalogChanged;
            RefreshSoundboardUi();
            _ = AutoSignInSavedAccountsAsync();
            if (autoConnectMenu)
                StartMenuAutoLinkLoop();
            _ = Task.Run(() =>
            {
                if (FortniteEmoteLibrary.EnsureLoaded(out _))
                {
                    if (menuStream != null)
                        SendMenuJson(FortniteEmoteCatalog.BuildMenuCatalogJson());
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                            BeginInvoke(RefreshEmoteLists);
                    }
                    catch { }
                }
            });
        };
        FormClosing += OnFormClosing;
    }

    private void BuildUi()
    {
        var leftPanel = new Panel
        {
            Dock = DockStyle.Left,
            Width = 390,
            Padding = new Padding(10),
            AutoScroll = true,
            BackColor = BgWindow
        };

        var rightPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 10, 10, 10),
            AutoScroll = true,
            BackColor = BgWindow
        };

        // Add rightPanel first so DockStyle.Fill respects DockStyle.Left properly
        Controls.Add(rightPanel);
        Controls.Add(leftPanel);

        BuildLeftPanel(leftPanel);
        BuildRightPanel(rightPanel);
    }

    private void BuildLeftPanel(Panel parent)
    {
        // Steam Login Group
        var grpLogin = MakeGroupBox("Steam Login", DockStyle.Top, 282);

        int y = 24;
        grpLogin.Controls.Add(MakeLabel("Username:", 12, y + 3, 95));
        txtUsername = MakeTextBox(112, y, 244);
        grpLogin.Controls.Add(txtUsername);
        y += 30;

        grpLogin.Controls.Add(MakeLabel("Password:", 12, y + 3, 95));
        txtPassword = MakeTextBox(112, y, 184);
        txtPassword.UseSystemPasswordChar = true;
        grpLogin.Controls.Add(txtPassword);

        chkShowPassword = new CheckBox
        {
            Text = "Show",
            Location = new Point(302, y + 2),
            Size = new Size(56, 20),
            ForeColor = FgMuted,
            BackColor = BgPanel
        };
        chkShowPassword.CheckedChanged += (_, _) => txtPassword.UseSystemPasswordChar = !chkShowPassword.Checked;
        grpLogin.Controls.Add(chkShowPassword);
        y += 30;

        grpLogin.Controls.Add(MakeLabel("Shared Secret:", 12, y + 3, 95));
        txtSharedSecret = MakeTextBox(112, y, 244);
        txtSharedSecret.PlaceholderText = "Optional Base32 2FA secret";
        grpLogin.Controls.Add(txtSharedSecret);
        y += 28;

        chkRememberPassword = new CheckBox
        {
            Text = "Remember password in Accounts file (refresh token always saved)",
            Location = new Point(12, y),
            Size = new Size(348, 22),
            ForeColor = FgMuted,
            BackColor = BgPanel,
            Checked = true
        };
        grpLogin.Controls.Add(chkRememberPassword);
        y += 24;

        chkPreferGuardCode = new CheckBox
        {
            Text = "Enter 2FA code instead of phone push",
            Location = new Point(12, y),
            Size = new Size(348, 22),
            ForeColor = FgMuted,
            BackColor = BgPanel,
            Checked = false
        };
        grpLogin.Controls.Add(chkPreferGuardCode);
        y += 26;

        btnSignIn = MakeButton("Sign In to Steam", 12, y, 130, 30, AccentBlue);
        btnSignIn.Click += async (_, _) => await SignInFromInputsAsync();
        grpLogin.Controls.Add(btnSignIn);

        btnCancelLogin = MakeButton("Cancel", 148, y, 76, 30, BtnSecondary);
        btnCancelLogin.Enabled = false;
        btnCancelLogin.Click += (_, _) => CancelActiveLogin();
        grpLogin.Controls.Add(btnCancelLogin);

        btnImportAccount = MakeButton("Import File...", 230, y, 126, 30, BtnSecondary);
        btnImportAccount.Click += (_, _) => ImportAccountFile();
        grpLogin.Controls.Add(btnImportAccount);
        y += 38;

        lblLoginStatus = new Label
        {
            Text = "Ready to sign in to Steam.",
            Location = new Point(12, y),
            Size = new Size(346, 44),
            ForeColor = FgMuted,
            BackColor = BgPanel
        };
        grpLogin.Controls.Add(lblLoginStatus);

        // Accounts Group
        var grpAccounts = MakeGroupBox("Saved Accounts", DockStyle.Fill, 0);
        grpAccounts.MinimumSize = new Size(0, 220);

        var accountsBtnPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 72,
            BackColor = BgPanel,
            Padding = new Padding(8, 4, 8, 8)
        };

        btnSignInSelected = MakeButton("Sign In Selected", 8, 4, 114, 28, AccentGreen);
        btnSignInSelected.Click += async (_, _) => await SignInSelectedAccountAsync();
        accountsBtnPanel.Controls.Add(btnSignInSelected);

        btnSignOut = MakeButton("Sign Out", 128, 4, 78, 28, BtnSecondary);
        btnSignOut.Click += (_, _) => SignOutSelectedAccount();
        accountsBtnPanel.Controls.Add(btnSignOut);

        btnRemoveAccount = MakeButton("Remove", 212, 4, 74, 28, AccentRed);
        btnRemoveAccount.Click += (_, _) => RemoveSelectedAccount();
        accountsBtnPanel.Controls.Add(btnRemoveAccount);

        btnReloadAccounts = MakeButton("Reload", 292, 4, 68, 28, BtnSecondary);
        btnReloadAccounts.Click += (_, _) => ReloadAccounts();
        accountsBtnPanel.Controls.Add(btnReloadAccounts);

        btnSignInAll = MakeButton("Sign In All Saved", 8, 38, 146, 26, AccentBlue);
        btnSignInAll.Click += async (_, _) => await SignInAllSavedAsync();
        accountsBtnPanel.Controls.Add(btnSignInAll);

        btnOpenAccountsDir = MakeButton("Open Accounts Folder", 160, 38, 200, 26, BtnSecondary);
        btnOpenAccountsDir.Click += (_, _) => OpenAccountsFolder();
        accountsBtnPanel.Controls.Add(btnOpenAccountsDir);

        lvAccounts = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            GridLines = true,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        lvAccounts.Columns.Add("Username", 108);
        lvAccounts.Columns.Add("Status", 96);
        lvAccounts.Columns.Add("SteamID", 106);
        lvAccounts.Columns.Add("Token", 44);
        lvAccounts.SelectedIndexChanged += (_, _) => OnAccountSelected();

        var lvContainer = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 6, 8, 4),
            BackColor = BgPanel
        };
        lvContainer.Controls.Add(lvAccounts);

        grpAccounts.Controls.Add(lvContainer);
        grpAccounts.Controls.Add(accountsBtnPanel);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = BgWindow };

        parent.Controls.Add(grpAccounts);
        parent.Controls.Add(spacer);
        parent.Controls.Add(grpLogin);
    }

    private void BuildRightPanel(Panel parent)
    {
        var tabs = new TabControl
        {
            Dock = DockStyle.Top,
            Height = 425
        };
        rightTabs = tabs;

        var tabBots = new TabPage("Bot Controls") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true };
        var tabInGameMenu = new TabPage("In-Game Menu (All)") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(8) };
        var tabEmotes = new TabPage("Emotes & Targeting") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true, AutoScrollMargin = new Size(10, 14) };
        var tabPosePhysics = new TabPage("Pose & Physics") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true, AutoScrollMargin = new Size(10, 14) };
        tabPerBot = new TabPage("Per-Bot Control") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true, AutoScrollMargin = new Size(10, 14) };
        var tabSpeedSound = new TabPage("Speeds & Sound") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true, AutoScrollMargin = new Size(10, 14) };
        var tabSoundboard = new TabPage("Soundboard") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true, AutoScrollMargin = new Size(10, 14) };
        var tabAiBot = new TabPage("AI Bot") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true, AutoScrollMargin = new Size(10, 14) };
        var tabConfig = new TabPage("Config (config.json)") { BackColor = BgPanel, ForeColor = FgText, Padding = new Padding(10), AutoScroll = true, AutoScrollMargin = new Size(10, 14) };

        BuildBotControlsTab(tabBots);
        BuildInGameMenuTab(tabInGameMenu);
        BuildEmotesTargetingTab(tabEmotes);
        BuildPosePhysicsTab(tabPosePhysics);
        BuildPerBotTab(tabPerBot);
        BuildSpeedsSoundTab(tabSpeedSound);
        BuildSoundboardTab(tabSoundboard);
        BuildAiBotTab(tabAiBot);
        BuildConfigTab(tabConfig);

        tabs.TabPages.Add(tabBots);
        tabs.TabPages.Add(tabInGameMenu);
        tabs.TabPages.Add(tabEmotes);
        tabs.TabPages.Add(tabPosePhysics);
        tabs.TabPages.Add(tabPerBot);
        tabs.TabPages.Add(tabSpeedSound);
        tabs.TabPages.Add(tabSoundboard);
        tabs.TabPages.Add(tabAiBot);
        tabs.TabPages.Add(tabConfig);

        var grpLog = MakeGroupBox("Live Log", DockStyle.Fill, 0);

        var logHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 30,
            BackColor = BgPanel,
            Padding = new Padding(8, 2, 8, 2)
        };
        btnClearLog = MakeButton("Clear", 0, 2, 70, 24, BtnSecondary);
        btnClearLog.Dock = DockStyle.Right;
        btnClearLog.Click += (_, _) => rtbLog.Clear();
        var btnPhoneQr = MakeButton("Phone QR", 0, 2, 88, 24, BtnSecondary);
        btnPhoneQr.Dock = DockStyle.Right;
        btnPhoneQr.Click += (_, _) => ShowPhoneQrDialog();
        logHeader.Controls.Add(btnPhoneQr);
        logHeader.Controls.Add(btnClearLog);

        rtbLog = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = BgLog,
            ForeColor = Color.FromArgb(213, 220, 230),
            Font = new Font("Consolas", 9f),
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Both,
            BorderStyle = BorderStyle.FixedSingle
        };

        var logBody = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 2, 8, 8),
            BackColor = BgPanel
        };
        logBody.Controls.Add(rtbLog);

        grpLog.Controls.Add(logBody);
        grpLog.Controls.Add(logHeader);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = BgWindow };

        parent.Controls.Add(grpLog);
        parent.Controls.Add(spacer);
        parent.Controls.Add(tabs);
    }

    private void BuildBotControlsTab(TabPage tab)
    {
        var topPanel = new Panel
        {
            Dock = DockStyle.Top,
            Size = new Size(655, 308),
            AutoScroll = true,
            BackColor = BgPanel
        };

        // Top row of bot parameters
        int x1 = 10, x2 = 225, x3 = 445;
        int y = 10;

        topPanel.Controls.Add(MakeLabel("Room Code:", x1, y + 3, 75));
        txtRoom = MakeTextBox(x1 + 80, y, 118, "MOD");
        topPanel.Controls.Add(txtRoom);

        topPanel.Controls.Add(MakeLabel("Region:", x2, y + 3, 55));
        cmbRegion = MakeComboBox(x2 + 60, y, 130, new[] { "us", "usw", "eu", "Auto" }, 0);
        topPanel.Controls.Add(cmbRegion);

        topPanel.Controls.Add(MakeLabel("Zone:", x3, y + 3, 45));
        cmbZone = MakeComboBox(x3 + 50, y, 145,
            new[] { "forest", "city", "canyons", "clouds", "mountains", "beach", "basement", "rotating", "bayou" }, 0);
        topPanel.Controls.Add(cmbZone);
        y += 30;

        topPanel.Controls.Add(MakeLabel("Nickname:", x1, y + 3, 75));
        txtNickname = MakeTextBox(x1 + 80, y, 118, "BananaBot");
        txtNickname.TextChanged += (_, _) => { if (!suppressDesktopPrefsSave) SaveDesktopPrefs(); };
        topPanel.Controls.Add(txtNickname);

        topPanel.Controls.Add(MakeLabel("Count:", x2, y + 3, 55));
        numBotCount = new NumericUpDown
        {
            Location = new Point(x2 + 60, y),
            Size = new Size(65, 23),
            Minimum = 1,
            Maximum = 20,
            Value = 1,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numBotCount.ValueChanged += (_, _) =>
        {
            if (!suppressBotCountEvent)
            {
                userEditedBotCount = true;
                if (!suppressDesktopPrefsSave) SaveDesktopPrefs();
            }
            RefreshDelayControls();
            RefreshPerBotList();
            SyncUiStateSnapshot();
        };
        topPanel.Controls.Add(numBotCount);

        var btnAllBots = MakeButton("All", x2 + 131, y - 1, 44, 25, BtnSecondary);
        btnAllBots.Click += (_, _) =>
        {
            suppressBotCountEvent = true;
            numBotCount.Value = Math.Clamp(Math.Max(1, accounts.Count), 1, (int)numBotCount.Maximum);
            suppressBotCountEvent = false;
            userEditedBotCount = true;
            RefreshDelayControls();
            RefreshPerBotList();
            SyncUiStateSnapshot();
        };
        topPanel.Controls.Add(btnAllBots);

        topPanel.Controls.Add(MakeLabel("Mode:", x3, y + 3, 45));
        cmbMode = MakeComboBox(x3 + 50, y, 145,
            new[]
            {
                "Idle", "Follow", "Orbit", "Walk Towards", "Block Vision", "Walk Sim Follow",
                "Shadow Clones", "Weeping Angel", "Piggyback Totem", "Bees Swarm", "Jumpscare Face-Pop",
                "Joystick Fly", "Joystick WalkSim", "WalkSim Away",
                "Centipede (Joystick)", "Combined Helicopter", "Sky Dragon (Joystick)", "Giant Mech / Voltron",
                "Fighter Jet", "Rolling Wheel", "Spider / Scorpion", "Tank Treads", "Spinning UFO", "Inchworm (Joystick)",
                "Human Pyramid", "Conveyor Belt", "Tornado Vortex", "Domino Chain", "Stadium Wave", "Boxing Spar",
                "AI Roam & Talk (Voice + Pathfind)",
                "Conga Line", "Red Light Green Light", "High-Five / Fist-Bump", "VIP Bodyguards", "Cheerleader Squad",
                "Parkour 3D Trail", "Musical Freeze-Dance", "AI Tour Guide", "3D Sky Shapes", "Gesture Companion",
                "Wall-Cling Climb", "Trampoline Bounce", "Inverted Mirror", "Roller Coaster",
                "AI Stand Still & Talk", "AI Bot-to-Bot Conversation", "AI Simon Says (Host Game)",
                "Pirate Ship / Speedboat", "Giant Gorilla Train", "Cobra / Hydra",
                "Monster Truck / Race Car", "Ferris Wheel / Carousel",
                "AI Trivia & Quiz Host", "AI Live Lobby Narrator", "Sync Hero / Cheer Squad",
                "Rideable Rocket Ship", "Rideable Hot Air Balloon", "Rideable Submarine",
                "Rideable Speedboat", "Giant Tarantula", "Giant T-Rex",
                "Double-Decker Party Bus", "Giant Spinning Windmill", "Rideable Magic Carpet",
                "Giant Boxing Godzilla", "Domino Wave", "Backflip / Cartwheel Troupe",
                "Breakdance Crew", "Hand-Holding Conga Chain", "Zero-G Matrix Dodge",
                "Rideable Mech Suit", "Sky Bridge / Stairs", "UFO Tractor Beam",
                "Catapult / Trebuchet", "Giant Analog Clock", "Custom Formation", "Tag Evader AI",
                "Bipedal Monke (2-Bot Linked)", "AI Bipedal Monke (Voice + Walk)",
                "Giant Slenderman (3-Bot)", "Centaur (4-Bot)", "Bipedal Emote Dancer (2-Bot)",
                "Bipedal Mirror Clone (2-Bot)", "Linked Bipedal Tag Evader",
                "Scaled Bipedal Monke (Count-Scaled)",
                "Rideable King Kong", "Flying Wing / Jet Pack", "Scaled Giant Spider / Hydra",
                "Monke Throne / Royal Chariot", "Bot Trampoline / Launch Pad",
                "Bipedal Fight Club", "Bipedal Squad Sync",
                "Grabbable Linked Bipedal",
                "Legged Punchable Ragdoll (2-Bot)",
                "Legged Punch Beatdown (2-Bot)",
                "Bot Cannon",
                "Bot Gatling Gun (Minigun)",
                "Bot Fling (Punch & Throw)",
                "Tall Spider (2-Bot)",
                "Fullbox",
                "Monkey Gun",
                "Eagle",
                "Orbit Wave",
                "Line Up",
                "Circle",
                "6-Bot Legged Mech (Legs Edition · Idea: v30n666_alt2)"
            }, 0);
        cmbMode.SelectedIndexChanged += (_, _) =>
        {
            if (chkCopyMovement != null && chkCopyMovement.Checked) chkCopyMovement.Checked = false;
            if (chkFreezeBots != null && chkFreezeBots.Checked) chkFreezeBots.Checked = false;
            SyncUiStateSnapshot();
        };
        topPanel.Controls.Add(cmbMode);
        y += 32;

        chkJoinOnly = new CheckBox
        {
            Text = "Join Existing Only",
            Location = new Point(x1, y + 4),
            Size = new Size(135, 22),
            ForeColor = FgMuted,
            BackColor = BgPanel,
            Checked = false
        };
        topPanel.Controls.Add(chkJoinOnly);

        btnSpawnBots = MakeButton("Spawn Bots", x1 + 145, y, 125, 28, AccentGreen);
        btnSpawnBots.Click += async (_, _) => await SpawnBotsStandaloneAsync();
        topPanel.Controls.Add(btnSpawnBots);

        btnDisconnectAll = MakeButton("Disconnect All", x1 + 278, y, 125, 28, AccentRed);
        btnDisconnectAll.Click += (_, _) => DisconnectAllBots();
        topPanel.Controls.Add(btnDisconnectAll);

        btnQuickFreeze = MakeButton("Freeze Bots", x1 + 411, y, 115, 28, BtnSecondary);
        btnQuickFreeze.Click += (_, _) =>
        {
            if (chkFreezeBots != null)
                chkFreezeBots.Checked = !chkFreezeBots.Checked;
        };
        topPanel.Controls.Add(btnQuickFreeze);

        topPanel.Controls.Add(MakeLabel("Ctrl:", x3, y + 5, 45));
        cmbFormationControl = MakeComboBox(x3 + 50, y + 2, 145, new[] { "Follow Target", "Joystick Only" }, 0);
        cmbFormationControl.SelectedIndexChanged += (_, _) => SyncUiStateSnapshot();
        topPanel.Controls.Add(cmbFormationControl);
        y += 36;

        // Game Menu Bridge bar
        var grpBridge = new GroupBox
        {
            Text = "Game Menu Bridge (Auto-Links with YellowBotMenu.dll & streams logs/connections)",
            Location = new Point(10, y),
            Size = new Size(635, 54),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgMuted,
            BackColor = BgPanel
        };
        grpBridge.Controls.Add(MakeLabel("Port:", 10, 23, 34));
        txtMenuPort = MakeTextBox(46, 20, 58, defaultPort.ToString());
        grpBridge.Controls.Add(txtMenuPort);

        btnMenuConnect = MakeButton("Connect Menu", 110, 19, 108, 26, AccentBlue);
        btnMenuConnect.Click += async (_, _) => await ToggleMenuConnectionAsync();
        grpBridge.Controls.Add(btnMenuConnect);

        chkAutoLinkMenu = new CheckBox
        {
            Text = "Auto-Link",
            Location = new Point(226, 22),
            Size = new Size(84, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        grpBridge.Controls.Add(chkAutoLinkMenu);

        lblMenuStatus = MakeLabel($"Waiting to auto-link :{defaultPort}", 314, 23, 314);
        grpBridge.Controls.Add(lblMenuStatus);
        topPanel.Controls.Add(grpBridge);

        // Desktop PC Joystick Control (Arrow Keys + Mouse Pad)
        var grpJoy = new GroupBox
        {
            Text = "PC Joystick Control (Arrows + Mouse)",
            Location = new Point(10, y + 58),
            Size = new Size(635, 62),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgMuted,
            BackColor = BgPanel
        };

        pnlJoyPad = new Panel
        {
            Location = new Point(10, 16),
            Size = new Size(56, 40),
            BackColor = BgInput,
            BorderStyle = BorderStyle.FixedSingle,
            Cursor = Cursors.Cross
        };
        pnlJoyPad.Paint += (_, e) =>
        {
            var g = e.Graphics;
            int w = pnlJoyPad.ClientSize.Width;
            int h = pnlJoyPad.ClientSize.Height;
            int cx = w / 2;
            int cy = h / 2;
            using var penAxis = new Pen(Color.FromArgb(80, 90, 108), 1f);
            g.DrawLine(penAxis, cx, 2, cx, h - 2);
            g.DrawLine(penAxis, 2, cy, w - 2, cy);
            float dx = Math.Clamp(liveDeskJoyX, -1f, 1f);
            float dy = Math.Clamp(liveDeskJoyY, -1f, 1f);
            int px = cx + (int)Math.Round(dx * (cx - 6));
            int py = cy - (int)Math.Round(dy * (cy - 6));
            using var brDot = new SolidBrush(Color.FromArgb(255, 224, 32));
            g.FillEllipse(brDot, px - 4, py - 4, 8, 8);
            double yr = padYawDeg * Math.PI / 180.0;
            int hx = cx + (int)Math.Round(Math.Sin(yr) * 14.0);
            int hy = cy - (int)Math.Round(Math.Cos(yr) * 14.0);
            using var penYaw = new Pen(Color.FromArgb(140, 255, 224, 32), 1.5f);
            g.DrawLine(penYaw, cx, cy, hx, hy);
        };
        pnlJoyPad.MouseDown += (_, e) =>
        {
            pnlJoyPad.Focus();
            padLastMouse = e.Location;
            if (e.Button == MouseButtons.Middle)
            {
                padYawDeg = 0f;
                pnlJoyPad.Invalidate();
            }
            else if (e.Button == MouseButtons.Left)
            {
                padLeftDrag = true;
                UpdatePadFromPoint(e.Location);
            }
            else if (e.Button == MouseButtons.Right)
            {
                padRightDrag = true;
            }
        };
        pnlJoyPad.MouseMove += (_, e) =>
        {
            if (padLeftDrag)
            {
                UpdatePadFromPoint(e.Location);
            }
            if (padRightDrag)
            {
                float ddx = e.X - padLastMouse.X;
                float ddy = padLastMouse.Y - e.Y;
                padYawDeg = ((padYawDeg + ddx * 0.65f) % 360f + 360f) % 360f;
                padMouseTurnX = Math.Clamp(ddx * 0.14f, -1f, 1f);
                padMouseUpDown = Math.Clamp(ddy * 0.12f, -1f, 1f);
            }
            padLastMouse = e.Location;
        };
        pnlJoyPad.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                padLeftDrag = false;
                padJoyX = 0f;
                padJoyY = 0f;
            }
            else if (e.Button == MouseButtons.Right)
            {
                padRightDrag = false;
                padMouseTurnX = 0f;
                padMouseUpDown = 0f;
            }
            pnlJoyPad.Invalidate();
        };
        pnlJoyPad.MouseWheel += (_, e) =>
        {
            if (e.Delta != 0)
            {
                padWheelUpDown = e.Delta > 0 ? 1f : -1f;
                padWheelUntil = Clock.Now + 0.18;
            }
        };
        grpJoy.Controls.Add(pnlJoyPad);

        lblJoyReadout = MakeLabel("Arrows: Move | PgUp/PgDn or Wheel: Height | Q/E or RMB+Drag: Turn | LMB Pad: Analog Stick", 74, 20, 474);
        lblJoyReadout.ForeColor = FgText;
        grpJoy.Controls.Add(lblJoyReadout);

        var btnResetYaw = MakeButton("Reset Yaw", 554, 22, 72, 26, BtnSecondary);
        btnResetYaw.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnResetYaw.Click += (_, _) =>
        {
            padYawDeg = 0f;
            pnlJoyPad?.Invalidate();
            UpdateDesktopJoyUi();
        };
        grpJoy.Controls.Add(btnResetYaw);
        topPanel.Controls.Add(grpJoy);

        // Quick TTS Say bar (always visible right on Bot Controls tab)
        var pnlQuickTts = new Panel
        {
            Location = new Point(10, y + 124),
            Size = new Size(635, 32),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = BgPanel
        };
        pnlQuickTts.Controls.Add(MakeLabel("TTS Say:", 0, 7, 62));
        txtQuickTts = new TextBox
        {
            Location = new Point(66, 4),
            Size = new Size(320, 23),
            PlaceholderText = "Type what bots should say in TTS (Enter to speak)...",
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        txtQuickTts.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                SendQuickTts(txtQuickTts.Text);
                txtQuickTts.Clear();
            }
        };
        pnlQuickTts.Controls.Add(txtQuickTts);

        var btnQuickSay = MakeButton("Say (TTS)", 392, 3, 78, 26, AccentGreen);
        btnQuickSay.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnQuickSay.Click += (_, _) =>
        {
            SendQuickTts(txtQuickTts.Text);
            txtQuickTts.Clear();
            txtQuickTts.Focus();
        };
        pnlQuickTts.Controls.Add(btnQuickSay);

        chkQuickWaitTarget = new CheckBox
        {
            Text = "Wait Target",
            Location = new Point(476, 6),
            Size = new Size(94, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = AiBotBrain.Config.WaitForTargetSilence,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        chkQuickWaitTarget.CheckedChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            SetWaitForTargetSilence(chkQuickWaitTarget.Checked);
        };
        pnlQuickTts.Controls.Add(chkQuickWaitTarget);

        var btnQuickStopTts = MakeButton("Stop", 574, 3, 60, 26, AccentRed);
        btnQuickStopTts.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnQuickStopTts.Click += (_, _) => AiBotBrain.StopSpeaking();
        pnlQuickTts.Controls.Add(btnQuickStopTts);
        topPanel.Controls.Add(pnlQuickTts);

        // Live Voice Filter (#16) + Config Profile Bar (#40) - zero account credentials
        var pnlFxProfile = new Panel
        {
            Location = new Point(10, 268),
            Size = new Size(635, 32),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = BgPanel
        };
        pnlFxProfile.Controls.Add(MakeLabel("Voice FX:", 0, 7, 56));
        cmbVoiceFilter = MakeComboBox(58, 4, 128, MicPipeline.VoiceFilterLabels, 0);
        cmbVoiceFilter.SelectedIndexChanged += (_, _) =>
        {
            MicPipeline.VoiceFilterMode = Math.Max(0, cmbVoiceFilter.SelectedIndex);
            SyncUiStateSnapshot();
            if (!suppressDesktopPrefsSave) SaveDesktopPrefs();
        };
        pnlFxProfile.Controls.Add(cmbVoiceFilter);

        pnlFxProfile.Controls.Add(MakeLabel("Profile:", 196, 7, 44));
        txtProfileName = MakeTextBox(242, 4, 102, "Default");
        pnlFxProfile.Controls.Add(txtProfileName);

        var btnProfSave = MakeButton("Save", 350, 3, 56, 25, AccentGreen);
        btnProfSave.Click += (_, _) =>
        {
            string nm = string.IsNullOrWhiteSpace(txtProfileName?.Text) ? "Default" : txtProfileName.Text.Trim();
            var p = BuildCurrentDesktopPrefs(nm);
            BotProfileManager.SaveProfile(nm, p);
            AppendLog($"[profile] saved '{nm}' (no credentials stored).");
        };
        pnlFxProfile.Controls.Add(btnProfSave);

        var btnProfLoad = MakeButton("Load", 410, 3, 56, 25, AccentBlue);
        btnProfLoad.Click += (_, _) =>
        {
            string nm = string.IsNullOrWhiteSpace(txtProfileName?.Text) ? "Default" : txtProfileName.Text.Trim();
            var p = BotProfileManager.LoadProfile(nm);
            if (p != null) { ApplyDesktopPrefs(p); AppendLog($"[profile] loaded '{nm}'."); }
            else AppendLog($"[profile] '{nm}' not found.");
        };
        pnlFxProfile.Controls.Add(btnProfLoad);

        var btnProfImport = MakeButton("Import", 470, 3, 62, 25, Color.FromArgb(62, 72, 92));
        btnProfImport.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "Profile JSON (*.json)|*.json", Title = "Import BotEngine Profile (No Accounts)" };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                var p = BotProfileManager.ImportProfile(dlg.FileName);
                if (p != null) { ApplyDesktopPrefs(p); AppendLog($"[profile] imported '{Path.GetFileName(dlg.FileName)}'."); }
                else AppendLog("[profile] invalid profile JSON.");
            }
        };
        pnlFxProfile.Controls.Add(btnProfImport);

        var btnProfExport = MakeButton("Export", 536, 3, 62, 25, Color.FromArgb(62, 72, 92));
        btnProfExport.Click += (_, _) =>
        {
            string nm = string.IsNullOrWhiteSpace(txtProfileName?.Text) ? "Default" : txtProfileName.Text.Trim();
            using var dlg = new SaveFileDialog { Filter = "Profile JSON (*.json)|*.json", FileName = $"{nm}.json", Title = "Export BotEngine Profile (No Accounts)" };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                BotProfileManager.ExportProfile(dlg.FileName, BuildCurrentDesktopPrefs(nm));
                AppendLog($"[profile] exported '{Path.GetFileName(dlg.FileName)}'.");
            }
        };
        pnlFxProfile.Controls.Add(btnProfExport);
        topPanel.Controls.Add(pnlFxProfile);

        // Active Bots ListView inside docked container so vertical & horizontal scrolling work properly
        lvBots = new ListView
        {
            Dock = DockStyle.Fill,
            Scrollable = true,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        lvBots.Columns.Add("Slot", 42);
        lvBots.Columns.Add("Account", 115);
        lvBots.Columns.Add("Nickname", 105);
        lvBots.Columns.Add("Room", 65);
        lvBots.Columns.Add("Status", 80);
        lvBots.Columns.Add("Task", 190);
        lvBots.DoubleClick += (_, _) =>
        {
            if (lvBots.SelectedItems.Count == 0) return;
            if (!int.TryParse(lvBots.SelectedItems[0].SubItems[0].Text, out int slot)) return;
            selectedPerBotSlot = Math.Max(0, slot);
            RefreshPerBotList();
            LoadPerBotEditorFromSlot(selectedPerBotSlot);
            if (rightTabs != null && tabPerBot != null)
                rightTabs.SelectedTab = tabPerBot;
        };

        var botsContainer = new Panel
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(0, 140),
            Padding = new Padding(10, 4, 10, 8),
            BackColor = BgPanel
        };
        botsContainer.Controls.Add(lvBots);

        // Add Fill container before Dock.Top panel so DockStyle.Fill receives the exact remaining bounds
        tab.Controls.Add(botsContainer);
        tab.Controls.Add(topPanel);
    }

    private sealed class TargetPlayerItem
    {
        public int ActorNumber { get; init; }
        public bool IsAuto { get; init; }
        public string Label { get; init; }
        public override string ToString() => Label;
    }

    private sealed class EmoteComboItem
    {
        public FortniteEmoteDef Def { get; init; }
        public override string ToString() => Def.DisplayName;
    }

    private void BuildEmotesTargetingTab(TabPage tab)
    {
        // Group 1: Target Player, Orbit & Delayed Copy Movement
        var grpTarget = new GroupBox
        {
            Text = "Target Player, Orbit & Mirror Movement",
            Location = new Point(10, 8),
            Size = new Size(635, 202),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int y = 22;
        grpTarget.Controls.Add(MakeLabel("Target Player:", 12, y + 3, 86));
        cmbTargetPlayer = new ComboBox
        {
            Location = new Point(102, y),
            Size = new Size(230, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbTargetPlayer.SelectedIndexChanged += (_, _) => SyncUiStateSnapshot();
        grpTarget.Controls.Add(cmbTargetPlayer);

        btnRefreshTargets = MakeButton("Refresh", 338, y - 1, 58, 25, BtnSecondary);
        btnRefreshTargets.Click += (_, _) => RefreshTargetPlayersList(force: true);
        grpTarget.Controls.Add(btnRefreshTargets);

        btnOrbitTarget = MakeButton("Orbit", 400, y - 1, 54, 25, AccentBlue);
        btnOrbitTarget.Click += (_, _) =>
        {
            if (chkCopyMovement != null && chkCopyMovement.Checked) chkCopyMovement.Checked = false;
            cmbMode.SelectedIndex = 2; // Orbit
            SyncUiStateSnapshot();
            AppendLog($"[orbit] mode set to Orbit -> {cmbTargetPlayer.SelectedItem}");
        };
        grpTarget.Controls.Add(btnOrbitTarget);

        var btnBlockVision = MakeButton("Block Vision", 458, y - 1, 92, 25, AccentBlue);
        btnBlockVision.Click += (_, _) =>
        {
            if (chkCopyMovement != null && chkCopyMovement.Checked) chkCopyMovement.Checked = false;
            cmbMode.SelectedIndex = 4; // Block Vision
            SyncUiStateSnapshot();
            AppendLog($"[block-vision] mode set to Block Vision (0.75m in front) -> {cmbTargetPlayer.SelectedItem}");
        };
        grpTarget.Controls.Add(btnBlockVision);

        btnTeleportTarget = MakeButton("TP Target", 554, y - 1, 72, 25, BtnSecondary);
        btnTeleportTarget.Click += (_, _) =>
        {
            uiTpSeq++;
            SyncUiStateSnapshot();
            AppendLog($"[tp] teleporting bots to -> {cmbTargetPlayer.SelectedItem}");
        };
        grpTarget.Controls.Add(btnTeleportTarget);
        y += 30;

        grpTarget.Controls.Add(MakeLabel("Orbit Radius:", 12, y + 3, 86));
        numOrbitRadius = new NumericUpDown
        {
            Location = new Point(102, y),
            Size = new Size(64, 23),
            Minimum = 1,
            Maximum = 20,
            Value = 3,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numOrbitRadius.ValueChanged += (_, _) => SyncUiStateSnapshot();
        grpTarget.Controls.Add(numOrbitRadius);

        grpTarget.Controls.Add(MakeLabel("Orbit Speed:", 178, y + 3, 80));
        numOrbitSpeed = new NumericUpDown
        {
            Location = new Point(262, y),
            Size = new Size(64, 23),
            Minimum = 1,
            Maximum = 30,
            Value = 6,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numOrbitSpeed.ValueChanged += (_, _) =>
        {
            if (!suppressSpeedSoundSync && numSpdOrbitSpeed != null)
            {
                suppressSpeedSoundSync = true;
                numSpdOrbitSpeed.Value = Math.Clamp(numOrbitSpeed.Value, numSpdOrbitSpeed.Minimum, numSpdOrbitSpeed.Maximum);
                suppressSpeedSoundSync = false;
            }
            SyncUiStateSnapshot();
        };
        grpTarget.Controls.Add(numOrbitSpeed);

        grpTarget.Controls.Add(MakeLabel("Y Offset:", 338, y + 3, 60));
        numOrbitYOffset = new NumericUpDown
        {
            Location = new Point(402, y),
            Size = new Size(68, 23),
            Minimum = -5.0m,
            Maximum = 15.0m,
            DecimalPlaces = 1,
            Increment = 0.5m,
            Value = 0.0m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numOrbitYOffset.ValueChanged += (_, _) => SyncUiStateSnapshot();
        grpTarget.Controls.Add(numOrbitYOffset);

        var btnWalkSimFollow = MakeButton("Walk Sim Follow", 480, y - 1, 144, 25, AccentGreen);
        btnWalkSimFollow.Click += (_, _) =>
        {
            if (chkCopyMovement != null && chkCopyMovement.Checked) chkCopyMovement.Checked = false;
            if (chkFreezeBots != null && chkFreezeBots.Checked) chkFreezeBots.Checked = false;
            cmbMode.SelectedIndex = 5; // Walk Sim Follow
            SyncUiStateSnapshot();
            AppendLog($"[walk-sim] mode set to Walk Sim Follow -> {cmbTargetPlayer.SelectedItem}");
        };
        grpTarget.Controls.Add(btnWalkSimFollow);
        y += 30;

        grpTarget.Controls.Add(MakeLabel("Orbit Style:", 12, y + 3, 86));
        cmbOrbitStyle = new ComboBox
        {
            Location = new Point(102, y),
            Size = new Size(194, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbOrbitStyle.Items.AddRange(new object[]
        {
            "Auto (By Bot Count)",
            "Single Ring (Auto-Radius)",
            "Multi-Ring (Concentric)",
            "Classic Fixed Circle"
        });
        cmbOrbitStyle.SelectedIndex = 0;
        cmbOrbitStyle.SelectedIndexChanged += (_, _) => SyncUiStateSnapshot();
        grpTarget.Controls.Add(cmbOrbitStyle);

        grpTarget.Controls.Add(new Label
        {
            Text = "Auto: 1=Halo, 2=Twin, 3=Tri, 4-6=Ring, 7-9=Wave, 10+=2-Ring",
            Location = new Point(304, y + 4),
            Size = new Size(322, 18),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        y += 28;

        chkCopyMovement = new CheckBox
        {
            Text = "Mirror Limbs & Movement",
            Location = new Point(12, y + 2),
            Size = new Size(172, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkCopyMovement.CheckedChanged += (_, _) => SyncUiStateSnapshot();
        grpTarget.Controls.Add(chkCopyMovement);

        grpTarget.Controls.Add(MakeLabel("Base(s):", 188, y + 3, 48));
        numCopyDelay = new NumericUpDown
        {
            Location = new Point(238, y),
            Size = new Size(62, 23),
            Minimum = 0.00m,
            Maximum = 2.00m,
            DecimalPlaces = 2,
            Increment = 0.05m,
            Value = 0.00m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numCopyDelay.ValueChanged += (_, _) =>
        {
            if (suppressDelayUiEvents) return;
            RefreshDelayControls();
            SyncUiStateSnapshot();
        };
        grpTarget.Controls.Add(numCopyDelay);

        grpTarget.Controls.Add(MakeLabel("+Step(s):", 306, y + 3, 56));
        numCopyStep = new NumericUpDown
        {
            Location = new Point(364, y),
            Size = new Size(62, 23),
            Minimum = 0.00m,
            Maximum = 1.00m,
            DecimalPlaces = 2,
            Increment = 0.05m,
            Value = 0.25m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numCopyStep.ValueChanged += (_, _) =>
        {
            if (suppressDelayUiEvents) return;
            RefreshDelayControls();
            SyncUiStateSnapshot();
        };
        grpTarget.Controls.Add(numCopyStep);

        chkCopyStagger = new CheckBox
        {
            Text = "Stagger per bot",
            Location = new Point(434, y + 2),
            Size = new Size(122, 22),
            ForeColor = FgMuted,
            BackColor = BgPanel,
            Checked = true
        };
        chkCopyStagger.CheckedChanged += (_, _) =>
        {
            if (suppressDelayUiEvents) return;
            RefreshDelayControls();
            SyncUiStateSnapshot();
        };
        grpTarget.Controls.Add(chkCopyStagger);

        var btnSpreadDelays = MakeButton("0.1-2s", 562, y - 1, 62, 25, BtnSecondary);
        btnSpreadDelays.Click += (_, _) =>
        {
            customBotDelays.Clear();
            suppressDelayUiEvents = true;
            chkCopyStagger.Checked = true;
            numCopyDelay.Value = 0.10m;
            int cnt = Math.Max(1, (int)numBotCount.Value);
            decimal step = cnt > 1 ? Math.Round(1.90m / (cnt - 1), 2) : 0.20m;
            numCopyStep.Value = Math.Clamp(step, numCopyStep.Minimum, numCopyStep.Maximum);
            suppressDelayUiEvents = false;
            RefreshDelayControls();
            SyncUiStateSnapshot();
        };
        grpTarget.Controls.Add(btnSpreadDelays);
        y += 28;

        grpTarget.Controls.Add(MakeLabel("Bot Delay:", 12, y + 3, 64));
        cmbDelayBot = new ComboBox
        {
            Location = new Point(78, y),
            Size = new Size(92, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbDelayBot.SelectedIndexChanged += (_, _) =>
        {
            if (suppressDelayUiEvents || cmbDelayBot.SelectedIndex < 0) return;
            int slot = cmbDelayBot.SelectedIndex;
            float[] arr = ComputeUiBotDelays(Math.Max(1, (int)numBotCount.Value));
            decimal val = slot < arr.Length ? (decimal)Math.Round(arr[slot], 2) : 0.20m;
            suppressDelayUiEvents = true;
            numBotCustomDelay.Value = Math.Clamp(val, numBotCustomDelay.Minimum, numBotCustomDelay.Maximum);
            suppressDelayUiEvents = false;
        };
        grpTarget.Controls.Add(cmbDelayBot);

        numBotCustomDelay = new NumericUpDown
        {
            Location = new Point(176, y),
            Size = new Size(68, 23),
            Minimum = 0.00m,
            Maximum = 2.00m,
            DecimalPlaces = 2,
            Increment = 0.05m,
            Value = 0.00m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numBotCustomDelay.ValueChanged += (_, _) =>
        {
            if (suppressDelayUiEvents || cmbDelayBot == null || cmbDelayBot.SelectedIndex < 0) return;
            customBotDelays[cmbDelayBot.SelectedIndex] = (float)numBotCustomDelay.Value;
            RefreshDelayControls();
            SyncUiStateSnapshot();
        };
        grpTarget.Controls.Add(numBotCustomDelay);

        grpTarget.Controls.Add(MakeLabel("s (0.0-2.0)", 248, y + 3, 68));

        var btnResetStagger = MakeButton("Auto Stagger", 322, y - 1, 98, 25, BtnSecondary);
        btnResetStagger.Click += (_, _) =>
        {
            customBotDelays.Clear();
            suppressDelayUiEvents = true;
            numCopyDelay.Value = 0.00m;
            numCopyStep.Value = 0.25m;
            chkCopyStagger.Checked = true;
            suppressDelayUiEvents = false;
            RefreshDelayControls();
            SyncUiStateSnapshot();
        };
        grpTarget.Controls.Add(btnResetStagger);

        var btnZeroSync = MakeButton("0s Sync", 426, y - 1, 92, 25, AccentGreen);
        btnZeroSync.Click += (_, _) =>
        {
            customBotDelays.Clear();
            suppressDelayUiEvents = true;
            chkCopyStagger.Checked = false;
            numCopyDelay.Value = 0.00m;
            numCopyStep.Value = 0.00m;
            suppressDelayUiEvents = false;
            chkCopyMovement.Checked = true;
            RefreshDelayControls();
            SyncUiStateSnapshot();
            AppendLog("[mirror] 0s Sync enabled — copying target with minimum (~0s) delay.");
        };
        grpTarget.Controls.Add(btnZeroSync);
        y += 28;

        lblBotDelaySummary = new Label
        {
            Text = "Mirrors body, head, arms, hands & fingers (Bot0: 0.00s, +0.25s per bot).",
            Location = new Point(12, y),
            Size = new Size(610, 32),
            ForeColor = FgMuted,
            BackColor = BgPanel
        };
        grpTarget.Controls.Add(lblBotDelaySummary);

        tab.Controls.Add(grpTarget);

        // Group 2: Fortnite Emotes & Voice Mic Copy
        var grpEmotes = new GroupBox
        {
            Text = "Fortnite & Atlas Emotes & Voice Mic",
            Location = new Point(10, 212),
            Size = new Size(635, 170),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int ey = 24;
        grpEmotes.Controls.Add(MakeLabel("Search:", 12, ey + 3, 55));
        txtEmoteSearch = MakeTextBox(72, ey, 160);
        txtEmoteSearch.PlaceholderText = "Filter emotes...";
        txtEmoteSearch.TextChanged += (_, _) => PopulateEmoteCombo(txtEmoteSearch.Text);
        grpEmotes.Controls.Add(txtEmoteSearch);

        grpEmotes.Controls.Add(MakeLabel("Emote:", 244, ey + 3, 50));
        cmbEmote = new ComboBox
        {
            Location = new Point(298, ey),
            Size = new Size(324, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        grpEmotes.Controls.Add(cmbEmote);
        ey += 32;

        grpEmotes.Controls.Add(MakeLabel("Speed:", 12, ey + 3, 55));
        numEmoteSpeed = new NumericUpDown
        {
            Location = new Point(72, ey),
            Size = new Size(68, 23),
            Minimum = 0.3m,
            Maximum = 3.0m,
            DecimalPlaces = 1,
            Increment = 0.1m,
            Value = 1.0m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numEmoteSpeed.ValueChanged += (_, _) =>
        {
            float spd = (float)numEmoteSpeed.Value;
            MicPipeline.EmoteAudioSpeed = spd;
            if (!suppressSpeedSoundSync)
            {
                suppressSpeedSoundSync = true;
                if (numSpdEmoteAnim != null) numSpdEmoteAnim.Value = Math.Clamp(numEmoteSpeed.Value, numSpdEmoteAnim.Minimum, numSpdEmoteAnim.Maximum);
                if (numSndEmoteSpeed != null) numSndEmoteSpeed.Value = Math.Clamp(numEmoteSpeed.Value, numSndEmoteSpeed.Minimum, numSndEmoteSpeed.Maximum);
                suppressSpeedSoundSync = false;
            }
            SyncUiStateSnapshot();
        };
        grpEmotes.Controls.Add(numEmoteSpeed);

        chkEmoteAudio = new CheckBox
        {
            Text = "Play Audio over Voice",
            Location = new Point(156, ey + 2),
            Size = new Size(150, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkEmoteAudio.CheckedChanged += (_, _) =>
        {
            if (activeEmoteIndex >= 0)
            {
                if (chkEmoteAudio.Checked)
                {
                    float sndSpd = numSndEmoteSpeed != null ? (float)numSndEmoteSpeed.Value : (float)numEmoteSpeed.Value;
                    EmoteAudioPlayer.Play(activeEmoteIndex, (float)numEmoteVolume.Value / 100f, sndSpd);
                }
                else
                    EmoteAudioPlayer.Stop();
            }
        };
        grpEmotes.Controls.Add(chkEmoteAudio);

        grpEmotes.Controls.Add(MakeLabel("Vol %:", 314, ey + 3, 45));
        numEmoteVolume = new NumericUpDown
        {
            Location = new Point(362, ey),
            Size = new Size(64, 23),
            Minimum = 0,
            Maximum = 200,
            Increment = 10,
            Value = 50,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numEmoteVolume.ValueChanged += (_, _) =>
        {
            MicPipeline.EmoteAudioVolume = (float)numEmoteVolume.Value / 100f;
            if (!suppressSpeedSoundSync && numSndEmoteVol != null)
            {
                suppressSpeedSoundSync = true;
                numSndEmoteVol.Value = Math.Clamp(numEmoteVolume.Value, numSndEmoteVol.Minimum, numSndEmoteVol.Maximum);
                suppressSpeedSoundSync = false;
            }
            SyncUiStateSnapshot();
        };
        grpEmotes.Controls.Add(numEmoteVolume);

        btnPlayEmote = MakeButton("Play Emote", 440, ey - 2, 92, 27, AccentGreen);
        btnPlayEmote.Click += (_, _) => PlaySelectedEmote();
        grpEmotes.Controls.Add(btnPlayEmote);

        btnStopEmote = MakeButton("Stop Emote", 538, ey - 2, 86, 27, AccentRed);
        btnStopEmote.Click += (_, _) => StopActiveEmote();
        grpEmotes.Controls.Add(btnStopEmote);
        ey += 32;

        chkCopyTargetMic = new CheckBox
        {
            Text = "Copy Target Mic",
            Location = new Point(12, ey),
            Size = new Size(138, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkCopyTargetMic.CheckedChanged += (_, _) =>
        {
            MicPipeline.CopyTargetMic = chkCopyTargetMic.Checked;
            if (chkCopyTargetMic.Checked) MicPipeline.AnnounceAll();
            AppendLog($"[voice] copy target mic: {(chkCopyTargetMic.Checked ? "ON" : "OFF")}");
        };
        grpEmotes.Controls.Add(chkCopyTargetMic);

        chkCopyDefaultMic = new CheckBox
        {
            Text = "Copy Default Mic",
            Location = new Point(156, ey),
            Size = new Size(148, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkCopyDefaultMic.CheckedChanged += (_, _) => OnCopyDefaultMicToggled();
        grpEmotes.Controls.Add(chkCopyDefaultMic);

        chkCopyMicDuringEmotes = new CheckBox
        {
            Text = "Copy Mic During Emotes",
            Location = new Point(312, ey),
            Size = new Size(205, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkCopyMicDuringEmotes.CheckedChanged += (_, _) =>
        {
            MicPipeline.CopyMicDuringEmotes = chkCopyMicDuringEmotes.Checked;
            AppendLog($"[voice] copy mic during emotes: {(chkCopyMicDuringEmotes.Checked ? "ON" : "OFF")}");
        };
        grpEmotes.Controls.Add(chkCopyMicDuringEmotes);
        ey += 28;

        lblEmoteStatus = new Label
        {
            Text = FortniteEmoteLibrary.FindBundlePath() != null
                ? (FortniteEmoteLibrary.FindAtlasBundlePath() != null
                    ? "Loading fn + atlasemotes bundles..."
                    : "Emotes ready (fn bundle detected).")
                : "Warning: 'fn' bundle not found next to BotEngine.exe.",
            Location = new Point(12, ey),
            Size = new Size(610, 38),
            ForeColor = FgMuted,
            BackColor = BgPanel
        };
        grpEmotes.Controls.Add(lblEmoteStatus);

        tab.Controls.Add(grpEmotes);

        RefreshTargetPlayersList(force: true);
        PopulateEmoteCombo("");
        RefreshDelayControls();
        RefreshPerBotList();
    }

    private void BuildPerBotTab(TabPage tab)
    {
        lvPerBot = new ListView
        {
            Location = new Point(10, 8),
            Size = new Size(635, 132),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            GridLines = true,
            Scrollable = true,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        lvPerBot.Columns.Add("Bot", 115);
        lvPerBot.Columns.Add("Action", 125);
        lvPerBot.Columns.Add("Target", 145);
        lvPerBot.Columns.Add("Emote", 145);
        lvPerBot.Columns.Add("Settings", 100);
        lvPerBot.SelectedIndexChanged += (_, _) =>
        {
            if (suppressPerBotUiEvents || lvPerBot.SelectedItems.Count == 0) return;
            if (lvPerBot.SelectedItems[0].Tag is int slot)
            {
                selectedPerBotSlot = slot;
                LoadPerBotEditorFromSlot(slot);
            }
        };
        tab.Controls.Add(lvPerBot);

        var grpPerBot = new GroupBox
        {
            Text = "Selected Bot Independent Controls",
            Location = new Point(10, 146),
            Size = new Size(635, 258),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int y = 22;
        lblPerBotSelected = MakeLabel("Editing: Bot 0", 12, y + 3, 110);
        lblPerBotSelected.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        grpPerBot.Controls.Add(lblPerBotSelected);

        chkPerBotEnabled = new CheckBox
        {
            Text = "Custom Override",
            Location = new Point(126, y + 2),
            Size = new Size(132, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkPerBotEnabled.CheckedChanged += (_, _) =>
        {
            if (suppressPerBotUiEvents) return;
            if (chkPerBotEnabled.Checked)
            {
                ApplyPerBotEditorToSlot(autoEnable: true);
            }
            else
            {
                if (slotOverrides.TryGetValue(selectedPerBotSlot, out var ov))
                    ov.enabled = false;
                RefreshPerBotList();
                SyncUiStateSnapshot();
                RefreshBotsList();
            }
        };
        grpPerBot.Controls.Add(chkPerBotEnabled);

        var btnPerBotTp = MakeButton("TP This Bot", 266, y - 1, 95, 25, AccentBlue);
        btnPerBotTp.Click += (_, _) =>
        {
            ApplyPerBotEditorToSlot(autoEnable: true);
            if (slotOverrides.TryGetValue(selectedPerBotSlot, out var ov))
                ov.tpSeq = ++nextSlotTpSeq;
            RefreshPerBotList();
            SyncUiStateSnapshot();
            RefreshBotsList();
            AppendLog($"[tp] teleporting Bot {selectedPerBotSlot} independently.");
        };
        grpPerBot.Controls.Add(btnPerBotTp);

        var btnPerBotReset = MakeButton("Reset Bot", 367, y - 1, 86, 25, BtnSecondary);
        btnPerBotReset.Click += (_, _) =>
        {
            slotOverrides.Remove(selectedPerBotSlot);
            LoadPerBotEditorFromSlot(selectedPerBotSlot);
            RefreshPerBotList();
            SyncUiStateSnapshot();
            RefreshBotsList();
        };
        grpPerBot.Controls.Add(btnPerBotReset);

        var btnPerBotResetAll = MakeButton("Reset All", 459, y - 1, 86, 25, AccentRed);
        btnPerBotResetAll.Click += (_, _) =>
        {
            slotOverrides.Clear();
            LoadPerBotEditorFromSlot(selectedPerBotSlot);
            RefreshPerBotList();
            SyncUiStateSnapshot();
            RefreshBotsList();
            AppendLog("[per-bot] reset all bots back to global controls.");
        };
        grpPerBot.Controls.Add(btnPerBotResetAll);
        y += 34;

        grpPerBot.Controls.Add(MakeLabel("Action:", 12, y + 3, 52));
        cmbPerBotAction = MakeComboBox(66, y, 136,
            new[]
            {
                "Idle", "Follow", "Orbit", "Walk Towards", "Mirror Limbs", "Block Vision",
                "Frozen / Puppet", "Walk Sim Follow", "Shadow Clones", "Weeping Angel",
                "Piggyback Totem", "Bees Swarm", "Jumpscare Face-Pop",
                "Joystick Fly", "Joystick WalkSim", "WalkSim Away",
                "Centipede", "Helicopter", "Sky Dragon", "Giant Mech",
                "Fighter Jet", "Rolling Wheel", "Spider/Scorpion", "Tank Treads", "Spinning UFO", "Inchworm",
                "Human Pyramid", "Conveyor Belt", "Tornado Vortex", "Domino Chain", "Stadium Wave", "Boxing Spar",
                "AI Roam & Talk (Voice + Pathfind)",
                "Conga Line", "Red Light Green Light", "High-Five / Fist-Bump", "VIP Bodyguards", "Cheerleader Squad",
                "Parkour 3D Trail", "Musical Freeze-Dance", "AI Tour Guide", "3D Sky Shapes", "Gesture Companion",
                "Wall-Cling Climb", "Trampoline Bounce", "Inverted Mirror", "Roller Coaster",
                "AI Stand Still & Talk", "AI Bot-to-Bot Conversation", "AI Simon Says (Host Game)",
                "Pirate Ship / Speedboat", "Giant Gorilla Train", "Cobra / Hydra",
                "Monster Truck / Race Car", "Ferris Wheel / Carousel",
                "AI Trivia & Quiz Host", "AI Live Lobby Narrator", "Sync Hero / Cheer Squad",
                "Rideable Rocket Ship", "Rideable Hot Air Balloon", "Rideable Submarine",
                "Rideable Speedboat", "Giant Tarantula", "Giant T-Rex",
                "Double-Decker Party Bus", "Giant Spinning Windmill", "Rideable Magic Carpet",
                "Giant Boxing Godzilla", "Domino Wave", "Backflip / Cartwheel Troupe",
                "Breakdance Crew", "Hand-Holding Conga Chain", "Zero-G Matrix Dodge",
                "Rideable Mech Suit", "Sky Bridge / Stairs", "UFO Tractor Beam",
                "Catapult / Trebuchet", "Giant Analog Clock", "Custom Formation", "Tag Evader AI",
                "Bipedal Monke (2-Bot Linked)", "AI Bipedal Monke (Voice + Walk)",
                "Giant Slenderman (3-Bot)", "Centaur (4-Bot)", "Bipedal Emote Dancer (2-Bot)",
                "Bipedal Mirror Clone (2-Bot)", "Linked Bipedal Tag Evader",
                "Scaled Bipedal Monke (Count-Scaled)",
                "Rideable King Kong", "Flying Wing / Jet Pack", "Scaled Giant Spider / Hydra",
                "Monke Throne / Royal Chariot", "Bot Trampoline / Launch Pad",
                "Bipedal Fight Club", "Bipedal Squad Sync",
                "Grabbable Linked Bipedal",
                "Legged Punchable Ragdoll (2-Bot)",
                "Legged Punch Beatdown (2-Bot)",
                "Bot Cannon",
                "Bot Gatling Gun (Minigun)",
                "Bot Fling (Punch & Throw)",
                "Tall Spider (2-Bot)",
                "Fullbox",
                "Monkey Gun",
                "Eagle",
                "Orbit Wave",
                "Line Up",
                "Circle",
                "6-Bot Legged Mech (Legs Edition · Idea: v30n666_alt2)"
            }, 0);
        cmbPerBotAction.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(cmbPerBotAction);

        grpPerBot.Controls.Add(MakeLabel("Target:", 212, y + 3, 50));
        cmbPerBotTarget = new ComboBox
        {
            Location = new Point(264, y),
            Size = new Size(356, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbPerBotTarget.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(cmbPerBotTarget);
        y += 34;

        grpPerBot.Controls.Add(MakeLabel("Orbit R:", 12, y + 3, 52));
        numPerBotRadius = new NumericUpDown
        {
            Location = new Point(66, y),
            Size = new Size(54, 23),
            Minimum = 1,
            Maximum = 20,
            Value = 3,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numPerBotRadius.ValueChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(numPerBotRadius);

        grpPerBot.Controls.Add(MakeLabel("Spd:", 128, y + 3, 34));
        numPerBotOrbitSpeed = new NumericUpDown
        {
            Location = new Point(164, y),
            Size = new Size(54, 23),
            Minimum = 1,
            Maximum = 30,
            Value = 6,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numPerBotOrbitSpeed.ValueChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(numPerBotOrbitSpeed);

        grpPerBot.Controls.Add(MakeLabel("Y:", 226, y + 3, 20));
        numPerBotYOffset = new NumericUpDown
        {
            Location = new Point(248, y),
            Size = new Size(60, 23),
            Minimum = -5.0m,
            Maximum = 15.0m,
            DecimalPlaces = 1,
            Increment = 0.5m,
            Value = 0.0m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numPerBotYOffset.ValueChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(numPerBotYOffset);

        grpPerBot.Controls.Add(MakeLabel("Mirror Delay:", 316, y + 3, 82));
        numPerBotDelay = new NumericUpDown
        {
            Location = new Point(400, y),
            Size = new Size(64, 23),
            Minimum = 0.00m,
            Maximum = 2.00m,
            DecimalPlaces = 2,
            Increment = 0.05m,
            Value = 0.00m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numPerBotDelay.ValueChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(numPerBotDelay);

        chkPerBotSpin = new CheckBox
        {
            Text = "Spin",
            Location = new Point(474, y + 2),
            Size = new Size(56, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkPerBotSpin.CheckedChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(chkPerBotSpin);

        numPerBotSpinSpeed = new NumericUpDown
        {
            Location = new Point(534, y),
            Size = new Size(52, 23),
            Minimum = 1,
            Maximum = 30,
            Value = 3,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numPerBotSpinSpeed.ValueChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(numPerBotSpinSpeed);
        y += 34;

        grpPerBot.Controls.Add(MakeLabel("Emote:", 12, y + 3, 52));
        cmbPerBotEmote = new ComboBox
        {
            Location = new Point(66, y),
            Size = new Size(290, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbPerBotEmote.Items.Add(new PerBotEmoteItem { Index = -1, Label = "(None)" });
        foreach (var def in FortniteEmoteCatalog.All)
            cmbPerBotEmote.Items.Add(new PerBotEmoteItem { Index = def.Index, Label = def.DisplayName });
        cmbPerBotEmote.SelectedIndex = 0;
        cmbPerBotEmote.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(cmbPerBotEmote);

        grpPerBot.Controls.Add(MakeLabel("Spd:", 364, y + 3, 34));
        numPerBotEmoteSpeed = new NumericUpDown
        {
            Location = new Point(400, y),
            Size = new Size(64, 23),
            Minimum = 0.3m,
            Maximum = 3.0m,
            DecimalPlaces = 1,
            Increment = 0.1m,
            Value = 1.0m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numPerBotEmoteSpeed.ValueChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(numPerBotEmoteSpeed);

        var btnPerBotStopEmote = MakeButton("Stop Emote", 474, y - 1, 90, 25, BtnSecondary);
        btnPerBotStopEmote.Click += (_, _) =>
        {
            suppressPerBotUiEvents = true;
            if (cmbPerBotEmote.Items.Count > 0) cmbPerBotEmote.SelectedIndex = 0;
            suppressPerBotUiEvents = false;
            ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(btnPerBotStopEmote);
        y += 34;

        grpPerBot.Controls.Add(MakeLabel("AI Chat Partner:", 12, y + 3, 102));
        cmbPerBotAiPartner = MakeComboBox(118, y, 160, new[]
        {
            "Auto Pair / Circle", "Bot 0", "Bot 1", "Bot 2", "Bot 3", "Bot 4", "Bot 5", "Bot 6", "Bot 7", "Bot 8", "Bot 9"
        }, 0);
        cmbPerBotAiPartner.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPerBotUiEvents) ApplyPerBotEditorToSlot(autoEnable: true);
        };
        grpPerBot.Controls.Add(cmbPerBotAiPartner);
        grpPerBot.Controls.Add(MakeLabel("(Used in AI Bot-to-Bot Chat with Custom Partner pairing)", 286, y + 3, 336));
        y += 32;

        grpPerBot.Controls.Add(new Label
        {
            Text = "Enabled bots run their own Action, Target, AI Chat Partner, Orbit/Mirror settings & Fortnite Emote. Bots without Custom Override follow the global controls.",
            Location = new Point(12, y),
            Size = new Size(610, 34),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });

        tab.Controls.Add(grpPerBot);

        RefreshPerBotTargetCombo(LobbyTracker.GetLobbyPlayers());
        RefreshPerBotList();
        LoadPerBotEditorFromSlot(0);
    }

    private void BuildSpeedsSoundTab(TabPage tab)
    {
        var grpSpeeds = new GroupBox
        {
            Text = "Movement & Action Speeds",
            Location = new Point(10, 8),
            Size = new Size(635, 136),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int sy = 24;
        grpSpeeds.Controls.Add(MakeLabel("Orbit Speed:", 12, sy + 3, 84));
        numSpdOrbitSpeed = new NumericUpDown
        {
            Location = new Point(100, sy),
            Size = new Size(62, 23),
            Minimum = 1,
            Maximum = 30,
            Value = 6,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSpdOrbitSpeed.ValueChanged += (_, _) =>
        {
            if (!suppressSpeedSoundSync && numOrbitSpeed != null)
            {
                suppressSpeedSoundSync = true;
                numOrbitSpeed.Value = Math.Clamp(numSpdOrbitSpeed.Value, numOrbitSpeed.Minimum, numOrbitSpeed.Maximum);
                suppressSpeedSoundSync = false;
            }
            SyncUiStateSnapshot();
        };
        grpSpeeds.Controls.Add(numSpdOrbitSpeed);

        grpSpeeds.Controls.Add(MakeLabel("Walk Speed:", 184, sy + 3, 82));
        numWalkSpeed = new NumericUpDown
        {
            Location = new Point(270, sy),
            Size = new Size(62, 23),
            Minimum = 1,
            Maximum = 30,
            Value = 8,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numWalkSpeed.ValueChanged += (_, _) => SyncUiStateSnapshot();
        grpSpeeds.Controls.Add(numWalkSpeed);

        grpSpeeds.Controls.Add(MakeLabel("Update Hz:", 360, sy + 3, 74));
        numUpdateRateHz = new NumericUpDown
        {
            Location = new Point(438, sy),
            Size = new Size(62, 23),
            Minimum = 5,
            Maximum = Bot.MaxSerializationRateHz,
            Increment = 5,
            Value = 60,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numUpdateRateHz.ValueChanged += (_, _) => SyncUiStateSnapshot();
        grpSpeeds.Controls.Add(numUpdateRateHz);
        sy += 34;

        chkGlobalSpin = new CheckBox
        {
            Text = "Global Spin",
            Location = new Point(12, sy + 2),
            Size = new Size(92, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkGlobalSpin.CheckedChanged += (_, _) => SyncUiStateSnapshot();
        grpSpeeds.Controls.Add(chkGlobalSpin);

        grpSpeeds.Controls.Add(MakeLabel("Spin Speed:", 112, sy + 3, 78));
        numGlobalSpinSpeed = new NumericUpDown
        {
            Location = new Point(194, sy),
            Size = new Size(62, 23),
            Minimum = 1,
            Maximum = 30,
            Value = 3,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numGlobalSpinSpeed.ValueChanged += (_, _) => SyncUiStateSnapshot();
        grpSpeeds.Controls.Add(numGlobalSpinSpeed);

        grpSpeeds.Controls.Add(MakeLabel("Emote Anim Speed:", 278, sy + 3, 126));
        numSpdEmoteAnim = new NumericUpDown
        {
            Location = new Point(408, sy),
            Size = new Size(68, 23),
            Minimum = 0.3m,
            Maximum = 3.0m,
            DecimalPlaces = 1,
            Increment = 0.1m,
            Value = 1.0m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSpdEmoteAnim.ValueChanged += (_, _) =>
        {
            if (!suppressSpeedSoundSync && numEmoteSpeed != null)
            {
                suppressSpeedSoundSync = true;
                numEmoteSpeed.Value = Math.Clamp(numSpdEmoteAnim.Value, numEmoteSpeed.Minimum, numEmoteSpeed.Maximum);
                suppressSpeedSoundSync = false;
            }
            SyncUiStateSnapshot();
        };
        grpSpeeds.Controls.Add(numSpdEmoteAnim);
        sy += 34;

        grpSpeeds.Controls.Add(new Label
        {
            Text = "Stagger per bot (Emotes & Targeting tab) also delays each bot slightly behind the previous one across tracking, Block Vision & emotes.",
            Location = new Point(12, sy),
            Size = new Size(610, 34),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        tab.Controls.Add(grpSpeeds);

        var grpSound = new GroupBox
        {
            Text = "Sound Volumes & Audio Speeds (Live)",
            Location = new Point(10, 150),
            Size = new Size(635, 206),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int ay = 24;
        grpSound.Controls.Add(MakeLabel("Master Vol %:", 12, ay + 3, 92));
        numSndMasterVol = new NumericUpDown
        {
            Location = new Point(108, ay),
            Size = new Size(68, 23),
            Minimum = 0,
            Maximum = 200,
            Increment = 10,
            Value = 100,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSndMasterVol.ValueChanged += (_, _) => MicPipeline.MasterVolume = (float)numSndMasterVol.Value / 100f;
        grpSound.Controls.Add(numSndMasterVol);

        chkHqMic = new CheckBox
        {
            Text = "HQ Voice (24 kHz / 30 kbps)",
            Location = new Point(196, ay + 2),
            Size = new Size(195, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkHqMic.CheckedChanged += (_, _) => SyncUiStateSnapshot();
        grpSound.Controls.Add(chkHqMic);

        var btnResetAudio = MakeButton("Reset Audio", 412, ay - 1, 108, 25, BtnSecondary);
        btnResetAudio.Click += (_, _) =>
        {
            suppressSpeedSoundSync = true;
            numSndMasterVol.Value = 100;
            numSndEmoteVol.Value = 50;
            numSndEmoteSpeed.Value = 1.0m;
            numSndTargetMicVol.Value = 100;
            numSndTargetMicSpeed.Value = 1.00m;
            numSndDefaultMicVol.Value = 100;
            numSndDefaultMicSpeed.Value = 1.00m;
            if (numEmoteVolume != null) numEmoteVolume.Value = 50;
            if (numEmoteSpeed != null) numEmoteSpeed.Value = 1.0m;
            if (numSpdEmoteAnim != null) numSpdEmoteAnim.Value = 1.0m;
            suppressSpeedSoundSync = false;

            MicPipeline.MasterVolume = 1.0f;
            MicPipeline.EmoteAudioVolume = 0.5f;
            MicPipeline.EmoteAudioSpeed = 1.0f;
            MicPipeline.TargetMicVolume = 1.0f;
            MicPipeline.TargetMicSpeed = 1.0f;
            MicPipeline.DefaultMicVolume = 1.0f;
            MicPipeline.DefaultMicSpeed = 1.0f;
            SyncUiStateSnapshot();
            AppendLog("[audio] reset all sound volumes & speeds to defaults.");
        };
        grpSound.Controls.Add(btnResetAudio);
        ay += 34;

        grpSound.Controls.Add(MakeLabel("Emote Vol %:", 12, ay + 3, 92));
        numSndEmoteVol = new NumericUpDown
        {
            Location = new Point(108, ay),
            Size = new Size(68, 23),
            Minimum = 0,
            Maximum = 200,
            Increment = 10,
            Value = 50,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSndEmoteVol.ValueChanged += (_, _) =>
        {
            MicPipeline.EmoteAudioVolume = (float)numSndEmoteVol.Value / 100f;
            if (!suppressSpeedSoundSync && numEmoteVolume != null)
            {
                suppressSpeedSoundSync = true;
                numEmoteVolume.Value = Math.Clamp(numSndEmoteVol.Value, numEmoteVolume.Minimum, numEmoteVolume.Maximum);
                suppressSpeedSoundSync = false;
            }
        };
        grpSound.Controls.Add(numSndEmoteVol);

        grpSound.Controls.Add(MakeLabel("Emote Sound Speed:", 212, ay + 3, 134));
        numSndEmoteSpeed = new NumericUpDown
        {
            Location = new Point(350, ay),
            Size = new Size(68, 23),
            Minimum = 0.3m,
            Maximum = 3.0m,
            DecimalPlaces = 1,
            Increment = 0.1m,
            Value = 1.0m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSndEmoteSpeed.ValueChanged += (_, _) => MicPipeline.EmoteAudioSpeed = (float)numSndEmoteSpeed.Value;
        grpSound.Controls.Add(numSndEmoteSpeed);
        ay += 34;

        grpSound.Controls.Add(MakeLabel("Target Mic %:", 12, ay + 3, 92));
        numSndTargetMicVol = new NumericUpDown
        {
            Location = new Point(108, ay),
            Size = new Size(68, 23),
            Minimum = 0,
            Maximum = 300,
            Increment = 10,
            Value = 100,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSndTargetMicVol.ValueChanged += (_, _) => MicPipeline.TargetMicVolume = (float)numSndTargetMicVol.Value / 100f;
        grpSound.Controls.Add(numSndTargetMicVol);

        grpSound.Controls.Add(MakeLabel("Target Mic Speed:", 212, ay + 3, 134));
        numSndTargetMicSpeed = new NumericUpDown
        {
            Location = new Point(350, ay),
            Size = new Size(68, 23),
            Minimum = 0.50m,
            Maximum = 2.00m,
            DecimalPlaces = 2,
            Increment = 0.05m,
            Value = 1.00m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSndTargetMicSpeed.ValueChanged += (_, _) => MicPipeline.TargetMicSpeed = (float)numSndTargetMicSpeed.Value;
        grpSound.Controls.Add(numSndTargetMicSpeed);
        ay += 34;

        grpSound.Controls.Add(MakeLabel("Default Mic %:", 12, ay + 3, 92));
        numSndDefaultMicVol = new NumericUpDown
        {
            Location = new Point(108, ay),
            Size = new Size(68, 23),
            Minimum = 0,
            Maximum = 300,
            Increment = 10,
            Value = 100,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSndDefaultMicVol.ValueChanged += (_, _) => MicPipeline.DefaultMicVolume = (float)numSndDefaultMicVol.Value / 100f;
        grpSound.Controls.Add(numSndDefaultMicVol);

        grpSound.Controls.Add(MakeLabel("Default Mic Speed:", 212, ay + 3, 134));
        numSndDefaultMicSpeed = new NumericUpDown
        {
            Location = new Point(350, ay),
            Size = new Size(68, 23),
            Minimum = 0.50m,
            Maximum = 2.00m,
            DecimalPlaces = 2,
            Increment = 0.05m,
            Value = 1.00m,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numSndDefaultMicSpeed.ValueChanged += (_, _) => MicPipeline.DefaultMicSpeed = (float)numSndDefaultMicSpeed.Value;
        grpSound.Controls.Add(numSndDefaultMicSpeed);
        ay += 34;

        grpSound.Controls.Add(new Label
        {
            Text = "All sound volumes and playback speeds apply live in real time without restarting voice or emotes.",
            Location = new Point(12, ay),
            Size = new Size(610, 30),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        tab.Controls.Add(grpSound);
    }

    private NumericUpDown MakeAngleNumeric(int x, int y, decimal min = -180m, decimal max = 180m, decimal inc = 15m, decimal val = 0m, int decimals = 0, int width = 62)
    {
        var num = new NumericUpDown
        {
            Location = new Point(x, y),
            Size = new Size(width, 23),
            Minimum = min,
            Maximum = max,
            DecimalPlaces = decimals,
            Increment = inc,
            Value = Math.Clamp(val, min, max),
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        num.ValueChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        return num;
    }

    private void SyncFreezeButtonVisual()
    {
        if (btnQuickFreeze == null || chkFreezeBots == null) return;
        bool frozen = chkFreezeBots.Checked;
        btnQuickFreeze.Text = frozen ? "Unfreeze Bots" : "Freeze Bots";
        btnQuickFreeze.BackColor = frozen ? Color.FromArgb(204, 112, 24) : BtnSecondary;
    }

    private void BuildPosePhysicsTab(TabPage tab)
    {
        // Group 1: Freeze, VR Grab & Move Bots, Arm Posing, Throw Physics & Gravity
        var grpGrab = new GroupBox
        {
            Text = "Freeze, VR Grab, Arm Posing & Physics",
            Location = new Point(10, 8),
            Size = new Size(635, 162),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int y = 24;
        chkFreezeBots = new CheckBox
        {
            Text = "Freeze Bots (Stop Moving)",
            Location = new Point(12, y + 2),
            Size = new Size(176, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkFreezeBots.CheckedChanged += (_, _) =>
        {
            SyncFreezeButtonVisual();
            if (!suppressPoseUiEvents)
            {
                SyncUiStateSnapshot();
                AppendLog($"[pose] freeze bots: {(chkFreezeBots.Checked ? "ON (stopped)" : "OFF")}");
            }
        };
        grpGrab.Controls.Add(chkFreezeBots);

        chkGrabBots = new CheckBox
        {
            Text = "Grab Bots (VR)",
            Location = new Point(194, y + 2),
            Size = new Size(134, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkGrabBots.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpGrab.Controls.Add(chkGrabBots);

        chkGrabHands = new CheckBox
        {
            Text = "Pose Arms",
            Location = new Point(332, y + 2),
            Size = new Size(106, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkGrabHands.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpGrab.Controls.Add(chkGrabHands);

        chkGrabHead = new CheckBox
        {
            Text = "Grab & Snap Neck",
            Location = new Point(442, y + 2),
            Size = new Size(182, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkGrabHead.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpGrab.Controls.Add(chkGrabHead);
        y += 32;

        chkThrowPhysics = new CheckBox
        {
            Text = "Throw Physics",
            Location = new Point(12, y + 2),
            Size = new Size(112, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkThrowPhysics.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpGrab.Controls.Add(chkThrowPhysics);

        grpGrab.Controls.Add(MakeLabel("Throw:", 130, y + 3, 46));
        numThrowStrength = MakeAngleNumeric(178, y, 0.5m, 4.0m, 0.1m, 1.5m, 1, 58);
        grpGrab.Controls.Add(numThrowStrength);

        chkGravity = new CheckBox
        {
            Text = "Gravity",
            Location = new Point(252, y + 2),
            Size = new Size(74, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkGravity.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpGrab.Controls.Add(chkGravity);

        grpGrab.Controls.Add(MakeLabel("Scale:", 332, y + 3, 44));
        numGravityScale = MakeAngleNumeric(378, y, 0.1m, 3.0m, 0.1m, 1.0m, 1, 58);
        grpGrab.Controls.Add(numGravityScale);

        chkAllowOthersGrab = new CheckBox
        {
            Text = "Let Others Grab",
            Location = new Point(444, y + 2),
            Size = new Size(176, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkAllowOthersGrab.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpGrab.Controls.Add(chkAllowOthersGrab);
        y += 32;

        chkAutoFloorY = new CheckBox
        {
            Text = "Auto Floor (Target Y)",
            Location = new Point(12, y + 2),
            Size = new Size(148, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = true
        };
        chkAutoFloorY.CheckedChanged += (_, _) =>
        {
            if (numFloorY != null) numFloorY.Enabled = !chkAutoFloorY.Checked;
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpGrab.Controls.Add(chkAutoFloorY);

        grpGrab.Controls.Add(MakeLabel("Floor Y:", 166, y + 3, 52));
        numFloorY = MakeAngleNumeric(220, y, -500m, 500m, 0.5m, 11.9m, 2, 72);
        numFloorY.Enabled = false;
        grpGrab.Controls.Add(numFloorY);

        var btnFloorFromTarget = MakeButton("Set Floor = Target", 302, y - 1, 134, 25, BtnSecondary);
        btnFloorFromTarget.Click += (_, _) =>
        {
            float fy = grabCoordinator.HasFloorEstimate ? grabCoordinator.EstimatedFloorY : 11.9f;
            if (uiStateSnapshot != null && LobbyTracker.TryResolveTarget(
                    uiStateSnapshot.targetActor, uiStateSnapshot.targetName, uiStateSnapshot.targetAuto,
                    Clock.Now, 0f, out var tp, out _))
            {
                fy = tp.BodyPos.y;
            }
            suppressPoseUiEvents = true;
            chkAutoFloorY.Checked = false;
            numFloorY.Enabled = true;
            numFloorY.Value = Math.Clamp((decimal)Math.Round(fy, 2), numFloorY.Minimum, numFloorY.Maximum);
            suppressPoseUiEvents = false;
            SyncUiStateSnapshot();
            AppendLog($"[physics] locked Floor Y = {fy:0.00}");
        };
        grpGrab.Controls.Add(btnFloorFromTarget);

        var btnResetAllPoses = MakeButton("Reset Poses & Hands", 444, y - 1, 174, 25, AccentRed);
        btnResetAllPoses.Click += (_, _) =>
        {
            uiPoseResetSeq++;
            grabCoordinator.Clear();
            suppressPoseUiEvents = true;
            if (cmbBodyPose != null) cmbBodyPose.SelectedIndex = 0;
            if (numBodyPitch != null) numBodyPitch.Value = 0;
            if (numBodyYaw != null) numBodyYaw.Value = 0;
            if (numBodyRoll != null) numBodyRoll.Value = 0;
            if (cmbHeadPose != null) cmbHeadPose.SelectedIndex = 0;
            if (numHeadPitch != null) numHeadPitch.Value = 0;
            if (numHeadYaw != null) numHeadYaw.Value = 0;
            if (numHeadRoll != null) numHeadRoll.Value = 0;
            if (cmbRigPose != null) cmbRigPose.SelectedIndex = 0;
            if (cmbHandGesture != null) cmbHandGesture.SelectedIndex = 0;
            if (cmbOwlStare != null) cmbOwlStare.SelectedIndex = 0;
            if (cmbRigFx != null) cmbRigFx.SelectedIndex = 0;
            suppressPoseUiEvents = false;
            SyncUiStateSnapshot();
            AppendLog("[pose] reset posed arms, grabbed body orientation, body pose & head pose.");
        };
        grpGrab.Controls.Add(btnResetAllPoses);
        y += 32;

        grpGrab.Controls.Add(new Label
        {
            Text = "Tip: Hold VR Grip near a bot's hand to pose its arm, or near its torso to pick up, rotate, and throw it.",
            Location = new Point(12, y),
            Size = new Size(610, 32),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        tab.Controls.Add(grpGrab);

        // Group 2: Whole Body Orientation & Spaz (ii's Stupid Menu Style)
        var grpBody = new GroupBox
        {
            Text = "Whole Body Orientation & Spaz (ii's Stupid Menu Style)",
            Location = new Point(10, 176),
            Size = new Size(635, 114),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int by = 24;
        grpBody.Controls.Add(MakeLabel("Body Pose:", 12, by + 3, 72));
        cmbBodyPose = MakeComboBox(88, by, 210, new[]
        {
            "Normal",
            "Upside Down",
            "Face Down / Crawling",
            "Flat On Back",
            "Sideways Left",
            "Sideways Right",
            "Spaz Whole Body",
            "Spin Body X",
            "Spin Body Y",
            "Spin Body Z",
            "Upside Down Spin",
            "Twerk Body",
            "Joystick Tilt / Roll"
        }, 0);
        cmbBodyPose.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpBody.Controls.Add(cmbBodyPose);

        var btnUpsideDown = MakeButton("Upside Down", 306, by - 1, 98, 25, AccentBlue);
        btnUpsideDown.Click += (_, _) =>
        {
            cmbBodyPose.SelectedIndex = (int)BodyPoseMode.UpsideDown;
            SyncUiStateSnapshot();
        };
        grpBody.Controls.Add(btnUpsideDown);

        var btnSpazBody = MakeButton("Spaz Body", 410, by - 1, 94, 25, Color.FromArgb(165, 72, 195));
        btnSpazBody.Click += (_, _) =>
        {
            cmbBodyPose.SelectedIndex = (int)BodyPoseMode.SpazWholeBody;
            SyncUiStateSnapshot();
        };
        grpBody.Controls.Add(btnSpazBody);

        var btnResetBody = MakeButton("Reset Body", 510, by - 1, 108, 25, BtnSecondary);
        btnResetBody.Click += (_, _) =>
        {
            suppressPoseUiEvents = true;
            cmbBodyPose.SelectedIndex = 0;
            numBodyPitch.Value = 0;
            numBodyYaw.Value = 0;
            numBodyRoll.Value = 0;
            suppressPoseUiEvents = false;
            SyncUiStateSnapshot();
        };
        grpBody.Controls.Add(btnResetBody);
        by += 36;

        grpBody.Controls.Add(MakeLabel("Pitch:", 12, by + 3, 42));
        numBodyPitch = MakeAngleNumeric(56, by);
        grpBody.Controls.Add(numBodyPitch);

        grpBody.Controls.Add(MakeLabel("Yaw:", 130, by + 3, 36));
        numBodyYaw = MakeAngleNumeric(168, by);
        grpBody.Controls.Add(numBodyYaw);

        grpBody.Controls.Add(MakeLabel("Roll:", 242, by + 3, 36));
        numBodyRoll = MakeAngleNumeric(280, by);
        grpBody.Controls.Add(numBodyRoll);

        grpBody.Controls.Add(MakeLabel("Spin/Spaz Spd:", 360, by + 3, 98));
        numBodySpinSpeed = MakeAngleNumeric(462, by, 1m, 30m, 1m, 6m, 0, 62);
        grpBody.Controls.Add(numBodySpinSpeed);

        grpBody.Controls.Add(MakeLabel("(deg)", 532, by + 3, 44));
        tab.Controls.Add(grpBody);

        // Group 3: Head Rotation & Head Spaz
        var grpHead = new GroupBox
        {
            Text = "Head Rotation & Head Spaz",
            Location = new Point(10, 296),
            Size = new Size(635, 114),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int hy = 24;
        grpHead.Controls.Add(MakeLabel("Head Mode:", 12, hy + 3, 76));
        cmbHeadPose = MakeComboBox(90, hy, 178, new[]
        {
            "Normal / Manual",
            "Spaz Head (All)",
            "Random Spaz Head",
            "Spaz Head X",
            "Spaz Head Y",
            "Spaz Head Z",
            "Spin Head X",
            "Spin Head Y",
            "Spin Head Z"
        }, 0);
        cmbHeadPose.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpHead.Controls.Add(cmbHeadPose);

        var btnSpazHead = MakeButton("Spaz Head", 274, hy - 1, 86, 25, Color.FromArgb(165, 72, 195));
        btnSpazHead.Click += (_, _) =>
        {
            cmbHeadPose.SelectedIndex = (int)HeadPoseMode.SpazAll;
            SyncUiStateSnapshot();
        };
        grpHead.Controls.Add(btnSpazHead);

        var btnHeadBackwards = MakeButton("Backwards", 365, hy - 1, 82, 25, AccentBlue);
        btnHeadBackwards.Click += (_, _) =>
        {
            suppressPoseUiEvents = true;
            cmbHeadPose.SelectedIndex = 0;
            numHeadPitch.Value = 0;
            numHeadYaw.Value = 180;
            numHeadRoll.Value = 0;
            suppressPoseUiEvents = false;
            SyncUiStateSnapshot();
        };
        grpHead.Controls.Add(btnHeadBackwards);

        var btnHeadUpside = MakeButton("Flip Z", 452, hy - 1, 68, 25, AccentBlue);
        btnHeadUpside.Click += (_, _) =>
        {
            suppressPoseUiEvents = true;
            cmbHeadPose.SelectedIndex = 0;
            numHeadPitch.Value = 0;
            numHeadYaw.Value = 0;
            numHeadRoll.Value = 180;
            suppressPoseUiEvents = false;
            SyncUiStateSnapshot();
        };
        grpHead.Controls.Add(btnHeadUpside);

        var btnResetHead = MakeButton("Reset", 525, hy - 1, 92, 25, BtnSecondary);
        btnResetHead.Click += (_, _) =>
        {
            suppressPoseUiEvents = true;
            cmbHeadPose.SelectedIndex = 0;
            numHeadPitch.Value = 0;
            numHeadYaw.Value = 0;
            numHeadRoll.Value = 0;
            suppressPoseUiEvents = false;
            SyncUiStateSnapshot();
        };
        grpHead.Controls.Add(btnResetHead);
        hy += 36;

        grpHead.Controls.Add(MakeLabel("Pitch:", 12, hy + 3, 42));
        numHeadPitch = MakeAngleNumeric(56, hy);
        grpHead.Controls.Add(numHeadPitch);

        grpHead.Controls.Add(MakeLabel("Yaw:", 130, hy + 3, 36));
        numHeadYaw = MakeAngleNumeric(168, hy);
        grpHead.Controls.Add(numHeadYaw);

        grpHead.Controls.Add(MakeLabel("Roll:", 242, hy + 3, 36));
        numHeadRoll = MakeAngleNumeric(280, hy);
        grpHead.Controls.Add(numHeadRoll);

        grpHead.Controls.Add(MakeLabel("Spin Speed:", 360, hy + 3, 84));
        numHeadSpinSpeed = MakeAngleNumeric(448, hy, 1m, 30m, 1m, 10m, 0, 62);
        grpHead.Controls.Add(numHeadSpinSpeed);

        grpHead.Controls.Add(MakeLabel("(deg)", 518, hy + 3, 44));
        tab.Controls.Add(grpHead);

        // Group 4: ii's Stupid Menu Rig Poses, Gestures, Owl Stare & Rig FX
        var grpRigPoses = new GroupBox
        {
            Text = "ii's Menu Rig Poses, Gestures, Owl Stare & Rig FX",
            Location = new Point(10, 416),
            Size = new Size(635, 148),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int ry = 24;
        grpRigPoses.Controls.Add(MakeLabel("Rig Pose:", 12, ry + 3, 66));
        cmbRigPose = MakeComboBox(82, ry, 152, new[]
        {
            "None", "T-Pose", "Helicopter", "Beyblade", "Fan",
            "Spaz Arms", "Chicken Rig", "Paralyze", "Decapitate",
            "Spider Crawl", "Crawling Rig", "Bellydance", "Butt Head", "Minecraft Walk",
            "Rec Room Body", "Still Beyblade", "Auto-Griddy", "Pinch Climb", "Elevator Climb", "Funny Run"
        }, 0);
        cmbRigPose.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpRigPoses.Controls.Add(cmbRigPose);

        var btnTPose = MakeButton("T-Pose", 242, ry - 1, 70, 25, AccentBlue);
        btnTPose.Click += (_, _) => { cmbRigPose.SelectedIndex = 1; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnTPose);

        var btnHeli = MakeButton("Heli", 318, ry - 1, 62, 25, AccentBlue);
        btnHeli.Click += (_, _) => { cmbRigPose.SelectedIndex = 2; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnHeli);

        var btnSpazArms = MakeButton("Spaz Arms", 386, ry - 1, 88, 25, Color.FromArgb(165, 72, 195));
        btnSpazArms.Click += (_, _) => { cmbRigPose.SelectedIndex = 5; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnSpazArms);

        var btnDecap = MakeButton("Decapitate", 480, ry - 1, 90, 25, AccentRed);
        btnDecap.Click += (_, _) => { cmbRigPose.SelectedIndex = 8; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnDecap);
        ry += 36;

        grpRigPoses.Controls.Add(MakeLabel("Fingers:", 12, ry + 3, 66));
        cmbHandGesture = MakeComboBox(82, ry, 140, new[]
        {
            "Open", "Fist / Grip", "Point", "Thumbs Up", "Finger Gun", "Wave"
        }, 0);
        cmbHandGesture.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpRigPoses.Controls.Add(cmbHandGesture);

        grpRigPoses.Controls.Add(MakeLabel("Owl Stare:", 234, ry + 3, 68));
        cmbOwlStare = MakeComboBox(306, ry, 140, new[]
        {
            "Off", "Stare At Target", "Stare Nearest", "Eye Contact Only", "Stare At Gun", "Stare At All"
        }, 0);
        cmbOwlStare.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpRigPoses.Controls.Add(cmbOwlStare);

        grpRigPoses.Controls.Add(MakeLabel("Rig FX:", 456, ry + 3, 48));
        cmbRigFx = MakeComboBox(506, ry, 118, new[]
        {
            "Normal", "Ghost Step", "Laggy 0.5s", "Snappy"
        }, 0);
        cmbRigFx.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpRigPoses.Controls.Add(cmbRigFx);
        ry += 36;

        grpRigPoses.Controls.Add(MakeLabel("Flip:", 12, ry + 5, 36));
        cmbFlipStyle = MakeComboBox(50, ry + 2, 118, new[]
        {
            "Backflip", "Frontflip", "Barrel Roll L", "Barrel Roll R"
        }, 0);
        grpRigPoses.Controls.Add(cmbFlipStyle);

        var btnFlipNow = MakeButton("Flip 360°", 174, ry + 1, 74, 25, Color.FromArgb(200, 140, 0));
        btnFlipNow.ForeColor = Color.Black;
        btnFlipNow.Click += (_, _) => { uiFlipSeq++; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnFlipNow);

        grpRigPoses.Controls.Add(MakeLabel("Clip:", 260, ry + 5, 34));
        var btnRecStart = MakeButton("Rec", 296, ry + 1, 50, 25, AccentRed);
        btnRecStart.Click += (_, _) => { uiRigRecMode = 1; uiRigRecSeq++; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnRecStart);

        var btnRecPlay = MakeButton("Play Loop", 352, ry + 1, 78, 25, AccentGreen);
        btnRecPlay.ForeColor = Color.Black;
        btnRecPlay.Click += (_, _) => { uiRigRecMode = 2; uiRigRecSeq++; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnRecPlay);

        var btnRecStop = MakeButton("Stop", 436, ry + 1, 52, 25, BtnSecondary);
        btnRecStop.Click += (_, _) => { uiRigRecMode = 0; uiRigRecSeq++; SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(btnRecStop);

        chkRigRecStagger = new CheckBox
        {
            Text = "Stagger",
            Checked = true,
            Location = new Point(496, ry + 4),
            Size = new Size(76, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkRigRecStagger.CheckedChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpRigPoses.Controls.Add(chkRigRecStagger);
        tab.Controls.Add(grpRigPoses);

        // Group 5: Live Appearance (Color / Rainbow / Name) & Mic Visualizer Bounce
        var grpAppearance = new GroupBox
        {
            Text = "Live Appearance & Mic / Music Visualizer Bounce",
            Location = new Point(10, 570),
            Size = new Size(635, 134),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int cy = 24;
        grpAppearance.Controls.Add(MakeLabel("Color Mode:", 12, cy + 3, 80));
        cmbColorMode = MakeComboBox(96, cy, 138, new[]
        {
            "Default Yellow", "Custom RGB", "Gradient Spread", "Live Rainbow",
            "Flash Color", "Strobe Random", "Hard Rainbow", "Fade To Black"
        }, 0);
        cmbColorMode.SelectedIndexChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents)
            {
                uiRefreshSeq++;
                SyncUiStateSnapshot();
                if (!suppressDesktopPrefsSave) SaveDesktopPrefs();
            }
        };
        grpAppearance.Controls.Add(cmbColorMode);

        btnPickColor = MakeButton("Pick RGB", 242, cy - 1, 88, 25, Color.FromArgb(200, 185, 0));
        btnPickColor.ForeColor = Color.Black;
        btnPickColor.Click += (_, _) =>
        {
            using var dlg = new ColorDialog
            {
                Color = Color.FromArgb(
                    Math.Clamp((int)Math.Round(customColorR * 255f), 0, 255),
                    Math.Clamp((int)Math.Round(customColorG * 255f), 0, 255),
                    Math.Clamp((int)Math.Round(customColorB * 255f), 0, 255)),
                FullOpen = true
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                customColorR = dlg.Color.R / 255f;
                customColorG = dlg.Color.G / 255f;
                customColorB = dlg.Color.B / 255f;
                btnPickColor.BackColor = dlg.Color;
                btnPickColor.ForeColor = (dlg.Color.R * 0.299 + dlg.Color.G * 0.587 + dlg.Color.B * 0.114) > 150 ? Color.Black : Color.White;
                suppressPoseUiEvents = true;
                cmbColorMode.SelectedIndex = 1;
                suppressPoseUiEvents = false;
                uiRefreshSeq++;
                SyncUiStateSnapshot();
                SaveDesktopPrefs();
                AppendLog($"[color] custom RGB ({dlg.Color.R},{dlg.Color.G},{dlg.Color.B}) applied live.");
            }
        };
        grpAppearance.Controls.Add(btnPickColor);

        grpAppearance.Controls.Add(MakeLabel("Rainbow Spd:", 340, cy + 3, 86));
        numRainbowSpeed = MakeAngleNumeric(430, cy, 0.2m, 5.0m, 0.2m, 1.0m, 1, 58);
        grpAppearance.Controls.Add(numRainbowSpeed);

        var btnPushAppearance = MakeButton("Push Live", 498, cy - 1, 120, 25, AccentGreen);
        btnPushAppearance.Click += (_, _) =>
        {
            uiRefreshSeq++;
            SyncUiStateSnapshot();
            AppendLog("[appearance] pushed live color & nickname update to bots.");
        };
        grpAppearance.Controls.Add(btnPushAppearance);
        cy += 36;

        chkCopyTargetName = new CheckBox
        {
            Text = "Copy Target Nickname",
            Location = new Point(12, cy + 2),
            Size = new Size(165, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkCopyTargetName.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents)
            {
                uiRefreshSeq++;
                SyncUiStateSnapshot();
            }
        };
        grpAppearance.Controls.Add(chkCopyTargetName);

        chkVisualizer = new CheckBox
        {
            Text = "Mic / Music Visualizer Bounce",
            Location = new Point(192, cy + 2),
            Size = new Size(216, 22),
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkVisualizer.CheckedChanged += (_, _) =>
        {
            if (!suppressPoseUiEvents) SyncUiStateSnapshot();
        };
        grpAppearance.Controls.Add(chkVisualizer);

        grpAppearance.Controls.Add(MakeLabel("Strength:", 420, cy + 3, 60));
        numVisualizerStrength = MakeAngleNumeric(484, cy, 1m, 20m, 1m, 6m, 0, 58);
        grpAppearance.Controls.Add(numVisualizerStrength);
        cy += 34;

        grpAppearance.Controls.Add(new Label
        {
            Text = "Live Color/Rainbow updates bot fur color in-room without rejoining. Visualizer bounces bots to mic & emote audio.",
            Location = new Point(12, cy),
            Size = new Size(610, 28),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        tab.Controls.Add(grpAppearance);

        // Group 6: Bot Tag Mods (ii's Stupid Menu Style)
        var grpTagMods = new GroupBox
        {
            Text = "Bot Tag Mods (ii's Stupid Menu Style)",
            Location = new Point(10, 712),
            Size = new Size(635, 108),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int ty = 24;
        chkTagAll = new CheckBox { Text = "Tag All", Location = new Point(12, ty + 2), Size = new Size(86, 22), ForeColor = FgText, BackColor = BgPanel };
        chkTagAll.CheckedChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpTagMods.Controls.Add(chkTagAll);

        chkTagAura = new CheckBox { Text = "Tag Aura", Location = new Point(104, ty + 2), Size = new Size(88, 22), ForeColor = FgText, BackColor = BgPanel };
        chkTagAura.CheckedChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpTagMods.Controls.Add(chkTagAura);

        grpTagMods.Controls.Add(MakeLabel("Radius:", 198, ty + 3, 50));
        numTagAuraRadius = MakeAngleNumeric(250, ty, 1.5m, 10.0m, 0.5m, 4.5m, 1, 58);
        numTagAuraRadius.ValueChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpTagMods.Controls.Add(numTagAuraRadius);

        chkTagTarget = new CheckBox { Text = "Tag Target / Nearest", Location = new Point(324, ty + 2), Size = new Size(156, 22), ForeColor = FgText, BackColor = BgPanel };
        chkTagTarget.CheckedChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpTagMods.Controls.Add(chkTagTarget);

        chkFlickTag = new CheckBox { Text = "Flick Tag (No Warp)", Location = new Point(484, ty + 2), Size = new Size(142, 22), ForeColor = FgText, BackColor = BgPanel };
        chkFlickTag.CheckedChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpTagMods.Controls.Add(chkFlickTag);
        ty += 32;

        chkAutoInfectBots = new CheckBox { Text = "Auto-Infect Bots (Tag Self)", Location = new Point(12, ty + 2), Size = new Size(195, 22), ForeColor = FgText, BackColor = BgPanel };
        chkAutoInfectBots.CheckedChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpTagMods.Controls.Add(chkAutoInfectBots);

        chkTagNeverMe = new CheckBox { Text = "Never Tag Me (Safe)", Location = new Point(220, ty + 2), Size = new Size(160, 22), ForeColor = FgText, BackColor = BgPanel, Checked = true };
        chkTagNeverMe.CheckedChanged += (_, _) => { if (!suppressPoseUiEvents) SyncUiStateSnapshot(); };
        grpTagMods.Controls.Add(chkTagNeverMe);
        ty += 28;

        grpTagMods.Controls.Add(new Label
        {
            Text = "Fastest Aggressive 1-frame snap + RPC_ReportTag. Tag Gun is available in the in-game VR/PC menu (Bots -> Tag).",
            Location = new Point(12, ty),
            Size = new Size(610, 20),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        tab.Controls.Add(grpTagMods);
    }

    private void PopulateEmoteCombo(string filter)
    {
        int prevIdx = (cmbEmote.SelectedItem as EmoteComboItem)?.Def.Index ?? -1;
        string q = (filter ?? "").Trim();

        cmbEmote.BeginUpdate();
        cmbEmote.Items.Clear();
        foreach (var def in FortniteEmoteCatalog.All)
        {
            if (!string.IsNullOrEmpty(q) &&
                def.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                def.AnimationName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            var item = new EmoteComboItem { Def = def };
            cmbEmote.Items.Add(item);
            if (def.Index == prevIdx)
                cmbEmote.SelectedItem = item;
        }
        if (cmbEmote.SelectedIndex < 0 && cmbEmote.Items.Count > 0)
            cmbEmote.SelectedIndex = 0;
        cmbEmote.EndUpdate();
    }

    private void RefreshEmoteLists()
    {
        if (IsDisposed) return;

        if (cmbEmote != null && !cmbEmote.IsDisposed)
            PopulateEmoteCombo(txtEmoteSearch?.Text ?? "");

        if (cmbPerBotEmote != null && !cmbPerBotEmote.IsDisposed)
        {
            int prevPerBot = (cmbPerBotEmote.SelectedItem as PerBotEmoteItem)?.Index ?? -1;
            bool wasSuppressed = suppressPerBotUiEvents;
            suppressPerBotUiEvents = true;
            try
            {
                cmbPerBotEmote.BeginUpdate();
                cmbPerBotEmote.Items.Clear();
                cmbPerBotEmote.Items.Add(new PerBotEmoteItem { Index = -1, Label = "(None)" });
                foreach (var def in FortniteEmoteCatalog.All)
                    cmbPerBotEmote.Items.Add(new PerBotEmoteItem { Index = def.Index, Label = def.DisplayName });
                SelectPerBotEmote(prevPerBot);
                cmbPerBotEmote.EndUpdate();
            }
            finally
            {
                suppressPerBotUiEvents = wasSuppressed;
            }
        }

        if (lblEmoteStatus != null && !lblEmoteStatus.IsDisposed && activeEmoteIndex < 0)
        {
            lblEmoteStatus.Text = FortniteEmoteLibrary.AtlasEmoteCount > 0
                ? $"Emotes ready: {FortniteEmoteCatalog.All.Count} total ({FortniteEmoteLibrary.FnEmoteCount} FN + {FortniteEmoteLibrary.AtlasEmoteCount} Atlas)."
                : $"Emotes ready: {FortniteEmoteCatalog.All.Count} FN emotes.";
        }
        RefreshPerBotList();
    }

    private void RefreshTargetPlayersList(bool force)
    {
        if (cmbTargetPlayer == null || cmbTargetPlayer.IsDisposed) return;

        var players = LobbyTracker.GetLobbyPlayers();
        var keySb = new StringBuilder();
        foreach (var p in players)
            keySb.Append(p.ActorNumber).Append(':').Append(p.Nickname).Append(':').Append(p.IsBot ? 'B' : 'P').Append(':').Append(p.HasPose ? '1' : '0').Append('|');
        string key = keySb.ToString();

        if (!force && key == lastLobbyRosterKey) return;
        lastLobbyRosterKey = key;

        var prev = cmbTargetPlayer.SelectedItem as TargetPlayerItem;
        int prevActor = prev?.ActorNumber ?? 0;
        bool prevAuto = prev?.IsAuto ?? true;

        cmbTargetPlayer.BeginUpdate();
        cmbTargetPlayer.Items.Clear();

        var autoItem = new TargetPlayerItem { ActorNumber = 0, IsAuto = true, Label = "Auto (First Lobby Player)" };
        var menuItem = new TargetPlayerItem { ActorNumber = 0, IsAuto = false, Label = "Menu Player (Self)" };
        cmbTargetPlayer.Items.Add(autoItem);
        cmbTargetPlayer.Items.Add(menuItem);

        TargetPlayerItem restore = prevAuto ? autoItem : menuItem;
        foreach (var p in players)
        {
            if (p.IsBot) continue;
            string tag = p.HasPose ? " (tracked)" : " (waiting pose)";
            var item = new TargetPlayerItem
            {
                ActorNumber = p.ActorNumber,
                IsAuto = false,
                Label = $"[{p.ActorNumber}] {p.Nickname}{tag}"
            };
            cmbTargetPlayer.Items.Add(item);
            if (!prevAuto && prevActor == p.ActorNumber)
                restore = item;
        }

        cmbTargetPlayer.SelectedItem = restore;
        cmbTargetPlayer.EndUpdate();

        RefreshPerBotTargetCombo(players);
    }

    private void RefreshPerBotTargetCombo(IReadOnlyList<LobbyPlayerInfo> players)
    {
        if (cmbPerBotTarget == null || cmbPerBotTarget.IsDisposed) return;

        var prev = cmbPerBotTarget.SelectedItem as PerBotTargetItem;
        bool prevGlobal = prev?.UseGlobal ?? true;
        int prevActor = prev?.ActorNumber ?? 0;
        bool prevAuto = prev?.IsAuto ?? false;

        bool wasSuppressed = suppressPerBotUiEvents;
        suppressPerBotUiEvents = true;
        try
        {
            cmbPerBotTarget.BeginUpdate();
            cmbPerBotTarget.Items.Clear();

            var globalItem = new PerBotTargetItem { UseGlobal = true, ActorNumber = 0, IsAuto = false, Label = "Use Global Target" };
            var autoItem = new PerBotTargetItem { UseGlobal = false, ActorNumber = 0, IsAuto = true, Label = "Auto (First Lobby Player)" };
            var menuItem = new PerBotTargetItem { UseGlobal = false, ActorNumber = 0, IsAuto = false, Label = "Menu Player (Self)" };
            cmbPerBotTarget.Items.Add(globalItem);
            cmbPerBotTarget.Items.Add(autoItem);
            cmbPerBotTarget.Items.Add(menuItem);

            PerBotTargetItem restore = prevGlobal ? globalItem : (prevAuto ? autoItem : menuItem);
            if (players != null)
            {
                foreach (var p in players)
                {
                    if (p.IsBot) continue;
                    string tag = p.HasPose ? " (tracked)" : " (waiting pose)";
                    var item = new PerBotTargetItem
                    {
                        UseGlobal = false,
                        ActorNumber = p.ActorNumber,
                        IsAuto = false,
                        Label = $"[{p.ActorNumber}] {p.Nickname}{tag}"
                    };
                    cmbPerBotTarget.Items.Add(item);
                    if (!prevGlobal && !prevAuto && prevActor == p.ActorNumber)
                        restore = item;
                }
            }
            cmbPerBotTarget.SelectedItem = restore;
            cmbPerBotTarget.EndUpdate();
        }
        finally
        {
            suppressPerBotUiEvents = wasSuppressed;
        }
    }

    private static string ActionName(int action) => action switch
    {
        1 => "Follow",
        2 => "Orbit",
        3 => "Walk Towards",
        4 => "Mirror Limbs",
        5 => "Block Vision",
        6 => "Frozen / Puppet",
        7 => "Walk Sim Follow",
        8 => "Shadow Clones",
        9 => "Weeping Angel",
        10 => "Piggyback Totem",
        11 => "Bees Swarm",
        12 => "Jumpscare",
        13 => "Joystick Fly",
        14 => "Joystick WalkSim",
        15 => "WalkSim Away",
        16 => "Centipede",
        17 => "Helicopter",
        18 => "Sky Dragon",
        19 => "Giant Mech",
        20 => "Fighter Jet",
        21 => "Rolling Wheel",
        22 => "Spider/Scorpion",
        23 => "Tank Treads",
        24 => "Spinning UFO",
        25 => "Inchworm",
        26 => "Human Pyramid",
        27 => "Conveyor Belt",
        28 => "Tornado Vortex",
        29 => "Domino Chain",
        30 => "Stadium Wave",
        31 => "Boxing Spar",
        32 => "AI Roam & Talk",
        33 => "Conga Line",
        34 => "Red Light Green Light",
        35 => "High-Five / Fist-Bump",
        36 => "VIP Bodyguards",
        37 => "Cheerleader Squad",
        38 => "Parkour 3D Trail",
        39 => "Musical Freeze-Dance",
        40 => "AI Tour Guide",
        41 => "3D Sky Shapes",
        42 => "Gesture Companion",
        43 => "Wall-Cling Climb",
        44 => "Trampoline Bounce",
        45 => "Inverted Mirror",
        46 => "Roller Coaster",
        47 => "AI Stand Still",
        48 => "AI Bot-to-Bot Chat",
        49 => "AI Simon Says",
        50 => "Pirate Ship",
        51 => "Gorilla Train",
        52 => "Cobra / Hydra",
        53 => "Monster Truck",
        54 => "Ferris Wheel",
        55 => "AI Trivia Host",
        56 => "AI Lobby Narrator",
        57 => "Sync Hero Squad",
        58 => "Rideable Rocket Ship",
        59 => "Rideable Hot Air Balloon",
        60 => "Rideable Submarine",
        61 => "Rideable Speedboat",
        62 => "Giant Tarantula",
        63 => "Giant T-Rex",
        64 => "Party Bus",
        65 => "Giant Windmill",
        66 => "Magic Carpet",
        67 => "Boxing Godzilla",
        68 => "Domino Wave",
        69 => "Flip Troupe",
        70 => "Breakdance Crew",
        71 => "Hand Conga Chain",
        72 => "Zero-G Matrix Dodge",
        73 => "Rideable Mech Suit",
        74 => "Sky Bridge / Stairs",
        75 => "UFO Tractor Beam",
        76 => "Catapult / Trebuchet",
        77 => "Giant Analog Clock",
        78 => "Custom Formation",
        79 => "Tag Evader AI",
        80 => "Bipedal Monke",
        81 => "AI Bipedal Monke",
        82 => "Giant Slenderman (3-Bot)",
        83 => "Centaur (4-Bot)",
        84 => "Bipedal Emote Dancer",
        85 => "Bipedal Mirror Clone",
        86 => "Linked Bipedal Tag Evader",
        87 => "Scaled Bipedal Monke",
        88 => "Rideable King Kong",
        89 => "Flying Wing / Jet Pack",
        90 => "Scaled Giant Spider / Hydra",
        91 => "Monke Throne / Royal Chariot",
        92 => "Bot Trampoline / Launch Pad",
        93 => "Bipedal Fight Club",
        94 => "Bipedal Squad Sync",
        95 => "Grabbable Linked Bipedal",
        _ => "Idle"
    };

    private string DescribeSlotTask(int slot)
    {
        if (!slotOverrides.TryGetValue(slot, out var ov) || ov == null || !ov.enabled)
            return "Global";

        string act = ActionName(ov.action);
        string tgt = ov.useGlobalTarget
            ? "Global"
            : (ov.targetAuto ? "Auto" : (ov.targetActor > 0 ? $"#{ov.targetActor}" : "Self"));
        string emote = (ov.emote >= 0 && ov.emote < FortniteEmoteCatalog.All.Count)
            ? $" | {FortniteEmoteCatalog.All[ov.emote].Title}"
            : "";
        return $"{act} -> {tgt}{emote}";
    }

    private void RefreshPerBotList()
    {
        if (lvPerBot == null || lvPerBot.IsDisposed || numBotCount == null) return;

        int count = Math.Max(1, (int)numBotCount.Value);
        if (selectedPerBotSlot >= count) selectedPerBotSlot = count - 1;
        if (selectedPerBotSlot < 0) selectedPerBotSlot = 0;

        bool wasSuppressed = suppressPerBotUiEvents;
        suppressPerBotUiEvents = true;
        lvPerBot.BeginUpdate();
        try
        {
            while (lvPerBot.Items.Count > count)
                lvPerBot.Items.RemoveAt(lvPerBot.Items.Count - 1);

            for (int i = 0; i < count; i++)
            {
                string botCol = $"Bot {i}";
                string actionCol = "Global (Default)";
                string targetCol = "Global";
                string emoteCol = "-";
                string settingsCol = "-";
                Color rowColor = FgMuted;

                if (slotOverrides.TryGetValue(i, out var ov) && ov != null && ov.enabled)
                {
                    actionCol = ActionName(ov.action);
                    targetCol = ov.useGlobalTarget
                        ? "Global"
                        : (ov.targetAuto ? "Auto" : (ov.targetActor > 0 ? $"Actor #{ov.targetActor}" : "Self"));
                    emoteCol = (ov.emote >= 0 && ov.emote < FortniteEmoteCatalog.All.Count)
                        ? $"{FortniteEmoteCatalog.All[ov.emote].Title} ({ov.emoteSpeed:0.0}x)"
                        : "(None)";
                    settingsCol = ov.action == 4
                        ? $"Delay {ov.copyDelaySeconds:0.00}s"
                        : ov.action == 5
                            ? $"0.75m Y:{ov.orbitYOffset:0.0}"
                            : $"R:{ov.orbitRadius} S:{ov.orbitSpeed} Y:{ov.orbitYOffset:0.0}";
                    if (ov.spin) settingsCol += " Spin";
                    rowColor = Color.FromArgb(120, 230, 160);
                }

                if (i >= lvPerBot.Items.Count)
                {
                    var item = new ListViewItem(new[] { botCol, actionCol, targetCol, emoteCol, settingsCol })
                    {
                        Tag = i,
                        ForeColor = rowColor
                    };
                    lvPerBot.Items.Add(item);
                }
                else
                {
                    var item = lvPerBot.Items[i];
                    while (item.SubItems.Count < 5) item.SubItems.Add("");
                    if (item.SubItems[0].Text != botCol) item.SubItems[0].Text = botCol;
                    if (item.SubItems[1].Text != actionCol) item.SubItems[1].Text = actionCol;
                    if (item.SubItems[2].Text != targetCol) item.SubItems[2].Text = targetCol;
                    if (item.SubItems[3].Text != emoteCol) item.SubItems[3].Text = emoteCol;
                    if (item.SubItems[4].Text != settingsCol) item.SubItems[4].Text = settingsCol;
                    item.Tag = i;
                    if (item.ForeColor != rowColor) item.ForeColor = rowColor;
                }

                lvPerBot.Items[i].Selected = (i == selectedPerBotSlot);
            }
        }
        finally
        {
            lvPerBot.EndUpdate();
            suppressPerBotUiEvents = wasSuppressed;
        }
    }

    private void LoadPerBotEditorFromSlot(int slot)
    {
        if (lblPerBotSelected == null || chkPerBotEnabled == null) return;
        suppressPerBotUiEvents = true;
        try
        {
            lblPerBotSelected.Text = $"Editing: Bot {slot}";
            slotOverrides.TryGetValue(slot, out var ov);

            if (ov != null)
            {
                chkPerBotEnabled.Checked = ov.enabled;
                cmbPerBotAction.SelectedIndex = Math.Clamp(ov.action, 0, cmbPerBotAction.Items.Count - 1);
                numPerBotRadius.Value = Math.Clamp(ov.orbitRadius, (int)numPerBotRadius.Minimum, (int)numPerBotRadius.Maximum);
                numPerBotOrbitSpeed.Value = Math.Clamp(ov.orbitSpeed, (int)numPerBotOrbitSpeed.Minimum, (int)numPerBotOrbitSpeed.Maximum);
                numPerBotYOffset.Value = Math.Clamp((decimal)ov.orbitYOffset, numPerBotYOffset.Minimum, numPerBotYOffset.Maximum);
                numPerBotDelay.Value = Math.Clamp((decimal)Math.Round(ov.copyDelaySeconds, 2), numPerBotDelay.Minimum, numPerBotDelay.Maximum);
                chkPerBotSpin.Checked = ov.spin;
                numPerBotSpinSpeed.Value = Math.Clamp(ov.spinSpeed > 0 ? ov.spinSpeed : 3, (int)numPerBotSpinSpeed.Minimum, (int)numPerBotSpinSpeed.Maximum);
                numPerBotEmoteSpeed.Value = Math.Clamp((decimal)Math.Round(ov.emoteSpeed, 1), numPerBotEmoteSpeed.Minimum, numPerBotEmoteSpeed.Maximum);

                SelectPerBotTarget(ov.useGlobalTarget, ov.targetActor, ov.targetAuto);
                SelectPerBotEmote(ov.emote);
                if (cmbPerBotAiPartner != null)
                    cmbPerBotAiPartner.SelectedIndex = ov.aiPartnerSlot >= 0 ? Math.Clamp(ov.aiPartnerSlot + 1, 1, cmbPerBotAiPartner.Items.Count - 1) : 0;
            }
            else
            {
                chkPerBotEnabled.Checked = false;
                int defAct = cmbMode?.SelectedIndex switch
                {
                    4 => 5,
                    5 => 7,
                    >= 6 and <= 55 => cmbMode.SelectedIndex + 2,
                    _ => cmbMode != null ? Math.Clamp(cmbMode.SelectedIndex, 0, cmbPerBotAction.Items.Count - 1) : 0
                };
                cmbPerBotAction.SelectedIndex = defAct;
                if (numOrbitRadius != null) numPerBotRadius.Value = Math.Clamp(numOrbitRadius.Value, numPerBotRadius.Minimum, numPerBotRadius.Maximum);
                if (numOrbitSpeed != null) numPerBotOrbitSpeed.Value = Math.Clamp(numOrbitSpeed.Value, numPerBotOrbitSpeed.Minimum, numPerBotOrbitSpeed.Maximum);
                if (numOrbitYOffset != null) numPerBotYOffset.Value = Math.Clamp(numOrbitYOffset.Value, numPerBotYOffset.Minimum, numPerBotYOffset.Maximum);
                float[] delays = ComputeUiBotDelays(Math.Max(1, (int)numBotCount.Value));
                decimal defDelay = slot < delays.Length ? (decimal)Math.Round(delays[slot], 2) : 0.20m;
                numPerBotDelay.Value = Math.Clamp(defDelay, numPerBotDelay.Minimum, numPerBotDelay.Maximum);
                chkPerBotSpin.Checked = false;
                if (numGlobalSpinSpeed != null && numPerBotSpinSpeed != null)
                    numPerBotSpinSpeed.Value = Math.Clamp(numGlobalSpinSpeed.Value, numPerBotSpinSpeed.Minimum, numPerBotSpinSpeed.Maximum);
                if (numEmoteSpeed != null) numPerBotEmoteSpeed.Value = Math.Clamp(numEmoteSpeed.Value, numPerBotEmoteSpeed.Minimum, numPerBotEmoteSpeed.Maximum);
                SelectPerBotTarget(true, 0, false);
                SelectPerBotEmote(-1);
                if (cmbPerBotAiPartner != null) cmbPerBotAiPartner.SelectedIndex = 0;
            }
        }
        finally
        {
            suppressPerBotUiEvents = false;
        }
    }

    private void SelectPerBotTarget(bool useGlobal, int actorNr, bool isAuto)
    {
        if (cmbPerBotTarget == null || cmbPerBotTarget.Items.Count == 0) return;
        foreach (var itemObj in cmbPerBotTarget.Items)
        {
            if (itemObj is not PerBotTargetItem ti) continue;
            if (useGlobal && ti.UseGlobal) { cmbPerBotTarget.SelectedItem = ti; return; }
            if (!useGlobal && isAuto && !ti.UseGlobal && ti.IsAuto) { cmbPerBotTarget.SelectedItem = ti; return; }
            if (!useGlobal && !isAuto && !ti.UseGlobal && !ti.IsAuto && ti.ActorNumber == actorNr) { cmbPerBotTarget.SelectedItem = ti; return; }
        }
        cmbPerBotTarget.SelectedIndex = 0;
    }

    private void SelectPerBotEmote(int emoteIdx)
    {
        if (cmbPerBotEmote == null || cmbPerBotEmote.Items.Count == 0) return;
        foreach (var itemObj in cmbPerBotEmote.Items)
        {
            if (itemObj is PerBotEmoteItem ei && ei.Index == emoteIdx)
            {
                cmbPerBotEmote.SelectedItem = ei;
                return;
            }
        }
        cmbPerBotEmote.SelectedIndex = 0;
    }

    private void ApplyPerBotEditorToSlot(bool autoEnable)
    {
        if (cmbPerBotAction == null || cmbPerBotTarget == null || cmbPerBotEmote == null) return;

        int slot = selectedPerBotSlot;
        if (!slotOverrides.TryGetValue(slot, out var ov) || ov == null)
        {
            ov = new BotSlotOverride();
            slotOverrides[slot] = ov;
        }

        if (autoEnable && !chkPerBotEnabled.Checked)
        {
            suppressPerBotUiEvents = true;
            chkPerBotEnabled.Checked = true;
            suppressPerBotUiEvents = false;
        }

        int newEmote = (cmbPerBotEmote.SelectedItem as PerBotEmoteItem)?.Index ?? -1;
        if (newEmote >= 0 && !FortniteEmoteLibrary.EnsureLoaded(out string err))
            AppendLog($"[per-bot] emote bundle warning: {err}");

        if (newEmote != ov.emote)
            ov.emoteSeq++;

        var ti = cmbPerBotTarget.SelectedItem as PerBotTargetItem;
        ov.enabled = chkPerBotEnabled.Checked;
        ov.action = Math.Max(0, cmbPerBotAction.SelectedIndex);
        ov.useGlobalTarget = ti == null || ti.UseGlobal;
        ov.targetActor = ti?.ActorNumber ?? 0;
        ov.targetAuto = ti?.IsAuto ?? false;
        ov.orbitRadius = (int)numPerBotRadius.Value;
        ov.orbitSpeed = (int)numPerBotOrbitSpeed.Value;
        ov.orbitYOffset = (float)numPerBotYOffset.Value;
        ov.copyDelaySeconds = (float)numPerBotDelay.Value;
        ov.spin = chkPerBotSpin.Checked;
        ov.spinSpeed = (int)numPerBotSpinSpeed.Value;
        ov.emote = newEmote;
        ov.emoteSpeed = (float)numPerBotEmoteSpeed.Value;
        ov.aiPartnerSlot = (cmbPerBotAiPartner != null && cmbPerBotAiPartner.SelectedIndex > 0)
            ? (cmbPerBotAiPartner.SelectedIndex - 1)
            : -1;

        RefreshPerBotList();
        SyncUiStateSnapshot();
        RefreshBotsList();
    }

    private void PlaySelectedEmote()
    {
        if (cmbEmote.SelectedItem is not EmoteComboItem item) return;

        if (!FortniteEmoteLibrary.EnsureLoaded(out string err))
        {
            lblEmoteStatus.Text = err;
            MessageBox.Show(this, err, "Fortnite Emotes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        activeEmoteIndex = item.Def.Index;
        activeEmoteSeq++;
        int seq = activeEmoteSeq;
        int idx = activeEmoteIndex;
        float speed = (float)numEmoteSpeed.Value;
        float soundSpeed = numSndEmoteSpeed != null ? (float)numSndEmoteSpeed.Value : speed;
        float vol = (float)numEmoteVolume.Value / 100f;
        bool withAudio = chkEmoteAudio.Checked && !string.IsNullOrEmpty(item.Def.SoundName);

        EmoteSyncClock.BeginSync(seq, idx);
        uiStateSnapshot = CaptureUiBotState();
        _ = Task.Run(() =>
        {
            try
            {
                EmoteAudioPlayer.PlaySynced(seq, idx, withAudio, vol, soundSpeed, () => activeEmoteSeq != seq);
            }
            catch { }
        });

        string audioTag = string.IsNullOrEmpty(item.Def.SoundName)
            ? ", no audio"
            : (withAudio ? $", audio {numEmoteVolume.Value}%" : ", muted");
        lblEmoteStatus.Text = $"Playing: {item.Def.DisplayName} (speed {speed:0.0}x{audioTag})";
        AppendLog($"[emote] playing synced #{idx} {item.Def.DisplayName}");
    }

    private void StopActiveEmote()
    {
        activeEmoteIndex = -1;
        activeEmoteSeq++;
        EmoteAudioPlayer.Stop();
        uiStateSnapshot = CaptureUiBotState();
        lblEmoteStatus.Text = "Emote stopped.";
        AppendLog("[emote] stopped.");
    }

    private static bool HasSlotAiAction(BotState s)
    {
        if (s?.slotOverrides == null) return false;
        for (int i = 0; i < s.slotOverrides.Length; i++)
        {
            var ov = s.slotOverrides[i];
            if (ov != null && ov.enabled && (ov.action == 32 || ov.action == 40 || ov.action == 47 || ov.action == 48 || ov.action == 49 || ov.action == 55 || ov.action == 56)) return true;
        }
        return false;
    }

    private void BuildAiBotTab(TabPage tab)
    {
        var grpAi = new GroupBox
        {
            Text = "AI Bot — Instant Voice Listening, Male TTS, Hand Shapes & Bot-to-Bot Chat",
            Location = new Point(10, 8),
            Size = new Size(635, 380),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int y = 26;
        chkAiEnabled = new CheckBox
        {
            Text = "Always Listen for 'Hey BananaBot' (All Modes)",
            Location = new Point(12, y),
            Size = new Size(305, 22),
            Checked = true,
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkAiEnabled.CheckedChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            aiModeForceEnabled = chkAiEnabled.Checked;
            AiBotBrain.Enabled = chkAiEnabled.Checked;
            SyncUiStateSnapshot();
            UpdateAiStatusLabel();
        };
        grpAi.Controls.Add(chkAiEnabled);

        lblAiStatus = new Label
        {
            Text = "Idle",
            Location = new Point(320, y + 3),
            Size = new Size(300, 18),
            ForeColor = FgMuted,
            BackColor = BgPanel,
            TextAlign = ContentAlignment.MiddleRight
        };
        grpAi.Controls.Add(lblAiStatus);
        y += 28;

        chkAiListenLobby = new CheckBox
        {
            Text = "Listen Lobby Players (STT)",
            Location = new Point(12, y),
            Size = new Size(210, 22),
            Checked = AiBotBrain.Config.ListenLobby,
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkAiListenLobby.CheckedChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            AiBotBrain.Config.ListenLobby = chkAiListenLobby.Checked;
            AiBotBrain.SaveConfig();
        };
        grpAi.Controls.Add(chkAiListenLobby);

        chkAiListenMic = new CheckBox
        {
            Text = "Listen Own Windows Mic",
            Location = new Point(230, y),
            Size = new Size(200, 22),
            Checked = AiBotBrain.Config.ListenOwnMic,
            ForeColor = FgText,
            BackColor = BgPanel
        };
        chkAiListenMic.CheckedChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            if (chkAiListenMic.Checked)
            {
                if (WindowsMicCapture.Start(out string err))
                {
                    AiBotBrain.Config.ListenOwnMic = true;
                    AiBotBrain.SaveConfig();
                }
                else
                {
                    suppressAiEvents = true;
                    chkAiListenMic.Checked = false;
                    suppressAiEvents = false;
                    MessageBox.Show(this, $"Could not start Windows mic:\n{err}", "AI Mic", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                AiBotBrain.Config.ListenOwnMic = false;
                AiBotBrain.SaveConfig();
                if (!MicPipeline.CopyDefaultMic)
                    WindowsMicCapture.Stop();
            }
        };
        grpAi.Controls.Add(chkAiListenMic);
        y += 30;

        grpAi.Controls.Add(MakeLabel("Male TTS Voice:", 12, y + 3, 102));
        var voices = AiBotBrain.GetInstalledMaleFirstVoices();
        if (voices.Count == 0) voices.Add("Microsoft David Desktop");
        cmbAiVoice = new ComboBox
        {
            Location = new Point(118, y),
            Size = new Size(265, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText
        };
        foreach (var v in voices) cmbAiVoice.Items.Add(v);
        int vIdx = voices.FindIndex(v => string.Equals(v, AiBotBrain.Config.VoiceName, StringComparison.OrdinalIgnoreCase));
        cmbAiVoice.SelectedIndex = vIdx >= 0 ? vIdx : 0;
        cmbAiVoice.SelectedIndexChanged += (_, _) =>
        {
            if (suppressAiEvents || cmbAiVoice.SelectedItem == null) return;
            AiBotBrain.Config.VoiceName = cmbAiVoice.SelectedItem.ToString();
            AiBotBrain.SaveConfig();
        };
        grpAi.Controls.Add(cmbAiVoice);

        grpAi.Controls.Add(MakeLabel("Rate:", 394, y + 3, 38));
        numAiRate = new NumericUpDown
        {
            Location = new Point(434, y),
            Size = new Size(52, 23),
            Minimum = -6,
            Maximum = 6,
            Value = Math.Clamp(AiBotBrain.Config.SpeechRate, -6, 6),
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numAiRate.ValueChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            AiBotBrain.Config.SpeechRate = (int)numAiRate.Value;
            AiBotBrain.SaveConfig();
        };
        grpAi.Controls.Add(numAiRate);

        grpAi.Controls.Add(MakeLabel("Vol%:", 496, y + 3, 38));
        numAiVolume = new NumericUpDown
        {
            Location = new Point(536, y),
            Size = new Size(64, 23),
            Minimum = 10,
            Maximum = 250,
            Increment = 10,
            Value = Math.Clamp((int)Math.Round(AiBotBrain.Config.TtsVolume * 100f), 10, 250),
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numAiVolume.ValueChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            float vol = (float)numAiVolume.Value / 100f;
            AiBotBrain.Config.TtsVolume = vol;
            MicPipeline.TtsVolume = vol;
            AiBotBrain.SaveConfig();
        };
        grpAi.Controls.Add(numAiVolume);
        y += 32;

        grpAi.Controls.Add(MakeLabel("Wake Word:", 12, y + 3, 108));
        txtAiWakeWord = new TextBox
        {
            Location = new Point(122, y),
            Size = new Size(170, 23),
            Text = AiBotBrain.Config.WakeWord ?? "",
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        txtAiWakeWord.TextChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            AiBotBrain.Config.WakeWord = txtAiWakeWord.Text.Trim();
            AiBotBrain.SaveConfig();
        };
        grpAi.Controls.Add(txtAiWakeWord);

        grpAi.Controls.Add(new Label
        {
            Text = "(Default: Hey BananaBot — say it then ask, or blank for all speech)",
            Location = new Point(300, y + 4),
            Size = new Size(330, 18),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        y += 34;

        grpAi.Controls.Add(MakeLabel("Ask / Say:", 12, y + 3, 72));
        txtAiAsk = new TextBox
        {
            Location = new Point(86, y),
            Size = new Size(310, 23),
            Text = "Tell me a joke!",
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        txtAiAsk.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                AiBotBrain.AskQuestionAsync(txtAiAsk.Text, "You", 0);
            }
        };
        grpAi.Controls.Add(txtAiAsk);

        var btnAiAsk = MakeButton("Ask AI", 404, y - 1, 72, 26, AccentBlue);
        btnAiAsk.Click += (_, _) => AiBotBrain.AskQuestionAsync(txtAiAsk.Text, "You", 0);
        grpAi.Controls.Add(btnAiAsk);

        var btnAiSpeak = MakeButton("Speak", 482, y - 1, 68, 26, AccentGreen);
        btnAiSpeak.Click += (_, _) => _ = AiBotBrain.SpeakTextAsync(txtAiAsk.Text);
        grpAi.Controls.Add(btnAiSpeak);

        var btnAiStop = MakeButton("Stop", 556, y - 1, 62, 26, AccentRed);
        btnAiStop.Click += (_, _) => AiBotBrain.StopSpeaking();
        grpAi.Controls.Add(btnAiStop);
        y += 34;

        var btnAiWalkNow = MakeButton("Switch Bots to Mode 30 (AI Roam & Talk)", 12, y, 270, 28, AccentBlue);
        btnAiWalkNow.Click += (_, _) =>
        {
            aiModeForceEnabled = true;
            AiBotBrain.Enabled = true;
            if (chkAiEnabled != null)
            {
                suppressAiEvents = true;
                chkAiEnabled.Checked = true;
                suppressAiEvents = false;
            }
            if (cmbMode != null && cmbMode.Items.Count > 30) cmbMode.SelectedIndex = 30;
            SyncUiStateSnapshot();
            UpdateAiStatusLabel();
        };
        grpAi.Controls.Add(btnAiWalkNow);

        var btnAiClear = MakeButton("Clear AI History", 290, y, 130, 28, BtnSecondary);
        btnAiClear.Click += (_, _) =>
        {
            AiBotBrain.ClearHistory();
            if (rtbAiLog != null) rtbAiLog.Clear();
        };
        grpAi.Controls.Add(btnAiClear);

        chkAiWaitTarget = new CheckBox
        {
            Text = "Wait for target to stop talking",
            Location = new Point(430, y + 5),
            Size = new Size(195, 22),
            ForeColor = FgText,
            BackColor = BgPanel,
            Checked = AiBotBrain.Config.WaitForTargetSilence
        };
        chkAiWaitTarget.CheckedChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            SetWaitForTargetSilence(chkAiWaitTarget.Checked);
        };
        grpAi.Controls.Add(chkAiWaitTarget);
        y += 34;

        grpAi.Controls.Add(MakeLabel("Listen Scope:", 12, y + 3, 86));
        cmbAiListenMode = MakeComboBox(100, y, 155, new[]
        {
            "All Lobby Players", "Target Player Only", "Selected People Only"
        }, Math.Clamp(AiBotBrain.Config.ListenMode, 0, 2));
        cmbAiListenMode.SelectedIndexChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            AiBotBrain.Config.ListenMode = Math.Clamp(cmbAiListenMode.SelectedIndex, 0, 2);
            AiBotBrain.RuntimeListenModeOverride = AiBotBrain.Config.ListenMode;
            AiBotBrain.SaveConfig();
            SyncUiStateSnapshot();
            UpdateAiStatusLabel();
        };
        grpAi.Controls.Add(cmbAiListenMode);

        grpAi.Controls.Add(MakeLabel("Pause (ms):", 266, y + 3, 74));
        numAiPauseMs = new NumericUpDown
        {
            Location = new Point(342, y),
            Size = new Size(64, 23),
            Minimum = 140,
            Maximum = 1200,
            Increment = 20,
            Value = Math.Clamp(AiBotBrain.Config.VoicePauseEndMs, 140, 1200),
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        numAiPauseMs.ValueChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            AiBotBrain.Config.VoicePauseEndMs = (int)numAiPauseMs.Value;
            AiBotBrain.SaveConfig();
        };
        grpAi.Controls.Add(numAiPauseMs);

        grpAi.Controls.Add(MakeLabel("Sky Shape:", 416, y + 3, 70));
        cmbSkyShape = MakeComboBox(488, y, 130, new[] { "Auto Cycle", "Heart", "Star", "Crown", "Arrow" }, 0);
        cmbSkyShape.SelectedIndexChanged += (_, _) => SyncUiStateSnapshot();
        grpAi.Controls.Add(cmbSkyShape);
        y += 30;

        grpAi.Controls.Add(MakeLabel("Allowed People:", 12, y + 3, 98));
        txtAiAllowedPeople = new TextBox
        {
            Location = new Point(112, y),
            Size = new Size(270, 23),
            Text = AiBotBrain.GetAllowedSpeakersCsv(),
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        txtAiAllowedPeople.TextChanged += (_, _) =>
        {
            if (suppressAiEvents) return;
            AiBotBrain.RuntimeAllowedSpeakersCsv = txtAiAllowedPeople.Text;
            AiBotBrain.SetWhitelistFromCsv(txtAiAllowedPeople.Text);
            SyncUiStateSnapshot();
        };
        grpAi.Controls.Add(txtAiAllowedPeople);

        var btnAddTgt = MakeButton("+ Target", 388, y - 1, 70, 26, AccentBlue);
        btnAddTgt.Click += (_, _) =>
        {
            string tok = null;
            if (cmbTargetPlayer?.SelectedItem is TargetPlayerItem ti)
            {
                if (ti.ActorNumber > 0)
                    tok = $"#{ti.ActorNumber}";
                else if (!string.IsNullOrWhiteSpace(ti.Label) && !ti.IsAuto)
                    tok = ti.Label;
            }
            if (!string.IsNullOrWhiteSpace(tok))
            {
                AiBotBrain.ToggleAllowedSpeaker(tok);
                suppressAiEvents = true;
                txtAiAllowedPeople.Text = AiBotBrain.GetAllowedSpeakersCsv();
                cmbAiListenMode.SelectedIndex = 2;
                suppressAiEvents = false;
                AiBotBrain.Config.ListenMode = 2;
                AiBotBrain.RuntimeListenModeOverride = 2;
                AiBotBrain.SaveConfig();
                SyncUiStateSnapshot();
            }
        };
        grpAi.Controls.Add(btnAddTgt);

        var btnClrPeople = MakeButton("Clear", 462, y - 1, 56, 26, BtnSecondary);
        btnClrPeople.Click += (_, _) =>
        {
            txtAiAllowedPeople.Text = "";
            AiBotBrain.RuntimeAllowedSpeakersCsv = "";
            AiBotBrain.SetWhitelistFromCsv("");
            SyncUiStateSnapshot();
        };
        grpAi.Controls.Add(btnClrPeople);

        var btnNextStop = MakeButton("Next Stop", 522, y - 1, 96, 26, AccentGreen);
        btnNextStop.Click += (_, _) =>
        {
            uiTourStopIdx = (uiTourStopIdx + 1) % BotPartyCoordinator.ForestTourStops.Length;
            AppendLog($"[tour] next stop: {BotPartyCoordinator.ForestTourStops[uiTourStopIdx].Name}");
            SyncUiStateSnapshot();
        };
        grpAi.Controls.Add(btnNextStop);
        y += 32;

        var btnAiStandNow = MakeButton("Mode 45: AI Stand Still", 12, y - 1, 162, 26, AccentBlue);
        btnAiStandNow.Click += (_, _) =>
        {
            aiModeForceEnabled = true;
            AiBotBrain.Enabled = true;
            if (chkAiEnabled != null)
            {
                suppressAiEvents = true;
                chkAiEnabled.Checked = true;
                suppressAiEvents = false;
            }
            if (cmbMode != null && cmbMode.Items.Count > 45) cmbMode.SelectedIndex = 45;
            SyncUiStateSnapshot();
            UpdateAiStatusLabel();
        };
        grpAi.Controls.Add(btnAiStandNow);

        var btnAiConvoNow = MakeButton("Mode 46: Bot-to-Bot Chat", 180, y - 1, 174, 26, Color.FromArgb(145, 76, 210));
        btnAiConvoNow.Click += (_, _) =>
        {
            aiModeForceEnabled = true;
            AiBotBrain.Enabled = true;
            if (chkAiEnabled != null)
            {
                suppressAiEvents = true;
                chkAiEnabled.Checked = true;
                suppressAiEvents = false;
            }
            if (cmbMode != null && cmbMode.Items.Count > 46) cmbMode.SelectedIndex = 46;
            SyncUiStateSnapshot();
            UpdateAiStatusLabel();
        };
        grpAi.Controls.Add(btnAiConvoNow);

        grpAi.Controls.Add(MakeLabel("Hand Shape:", 366, y + 3, 76));
        cmbAiHandShape = MakeComboBox(444, y, 174, new[]
        {
            "Auto from Speech", "Circle", "Heart", "Triangle", "Square", "Star", "Infinity", "Arrow", "Big / Small", "Expressive Talk"
        }, 0);
        cmbAiHandShape.SelectedIndexChanged += (_, _) => SyncUiStateSnapshot();
        grpAi.Controls.Add(cmbAiHandShape);
        y += 32;

        grpAi.Controls.Add(MakeLabel("Chat Pairing:", 12, y + 3, 84));
        cmbAiConvoMode = MakeComboBox(98, y, 172, new[]
        {
            "Auto Pairs (0↔1, 2↔3)", "Group Circle (All)", "Custom Partner (Per-Bot)"
        }, 0);
        cmbAiConvoMode.SelectedIndexChanged += (_, _) => SyncUiStateSnapshot();
        grpAi.Controls.Add(cmbAiConvoMode);

        grpAi.Controls.Add(MakeLabel("Topic:", 284, y + 3, 46));
        cmbAiConvoTopic = MakeComboBox(332, y, 286, new[]
        {
            "Random Mix", "Gorilla Tag & Movement", "Comedy & Friendly Roasts",
            "Space, Science & Facts", "Gaming & Debates", "Shapes Show-and-Tell"
        }, 0);
        cmbAiConvoTopic.SelectedIndexChanged += (_, _) => SyncUiStateSnapshot();
        grpAi.Controls.Add(cmbAiConvoTopic);
        tab.Controls.Add(grpAi);

        // Optional OpenAI/Groq/Ollama-compatible LLM settings
        var grpLlm = new GroupBox
        {
            Text = "Optional LLM API (Leave Blank For Built-In Offline Gorilla Tag AI)",
            Location = new Point(10, 396),
            Size = new Size(635, 118),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgText,
            BackColor = BgPanel
        };

        int ly = 24;
        grpLlm.Controls.Add(MakeLabel("API Base URL:", 12, ly + 3, 92));
        txtAiApiUrl = new TextBox
        {
            Location = new Point(106, ly),
            Size = new Size(310, 23),
            Text = AiBotBrain.Config.ApiBaseUrl ?? "",
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        grpLlm.Controls.Add(txtAiApiUrl);

        grpLlm.Controls.Add(MakeLabel("Model:", 424, ly + 3, 46));
        txtAiApiModel = new TextBox
        {
            Location = new Point(472, ly),
            Size = new Size(148, 23),
            Text = AiBotBrain.Config.ApiModel ?? "gpt-4o-mini",
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        grpLlm.Controls.Add(txtAiApiModel);
        ly += 30;

        grpLlm.Controls.Add(MakeLabel("API Key:", 12, ly + 3, 92));
        txtAiApiKey = new TextBox
        {
            Location = new Point(106, ly),
            Size = new Size(370, 23),
            Text = AiBotBrain.Config.ApiKey ?? "",
            UseSystemPasswordChar = true,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        grpLlm.Controls.Add(txtAiApiKey);

        var btnSaveAi = MakeButton("Save AI Config", 486, ly - 1, 134, 26, AccentGreen);
        btnSaveAi.Click += (_, _) =>
        {
            AiBotBrain.Config.ApiBaseUrl = txtAiApiUrl.Text.Trim();
            AiBotBrain.Config.ApiModel = txtAiApiModel.Text.Trim();
            AiBotBrain.Config.ApiKey = txtAiApiKey.Text.Trim();
            AiBotBrain.SaveConfig();
            AppendLog("[ai] saved ai_config.json");
            UpdateAiStatusLabel();
        };
        grpLlm.Controls.Add(btnSaveAi);
        ly += 30;

        grpLlm.Controls.Add(new Label
        {
            Text = "Examples: http://localhost:11434/v1 (Ollama, no key)  |  https://api.groq.com/openai/v1  |  https://api.openai.com/v1",
            Location = new Point(12, ly),
            Size = new Size(610, 20),
            ForeColor = FgMuted,
            BackColor = BgPanel
        });
        tab.Controls.Add(grpLlm);

        // Live conversation log
        var grpAiLog = new GroupBox
        {
            Text = "AI Conversation Transcript",
            Location = new Point(10, 522),
            Size = new Size(635, 170),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = FgText,
            BackColor = BgPanel
        };
        rtbAiLog = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = BgLog,
            ForeColor = FgText,
            BorderStyle = BorderStyle.None,
            Font = new Font("Consolas", 8.5f)
        };
        grpAiLog.Controls.Add(rtbAiLog);
        tab.Controls.Add(grpAiLog);

        AiBotBrain.OnTranscriptUpdated += (sender, heard, reply) =>
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(() =>
                {
                    if (rtbAiLog != null && !rtbAiLog.IsDisposed)
                    {
                        rtbAiLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {sender}: {heard}\n  AI ({AiBotBrain.ActiveVoiceName}): {reply}\n\n");
                        rtbAiLog.ScrollToCaret();
                    }
                    UpdateAiStatusLabel();
                });
            }
        };
        UpdateAiStatusLabel();
    }

    private void SendQuickTts(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string trimmed = text.Trim();
        bool wait = AiBotBrain.Config.WaitForTargetSilence;
        AppendLog($"[tts] queued{(wait ? " (wait target)" : "")}: \"{trimmed}\"");
        _ = AiBotBrain.SpeakTextAsync(trimmed, waitForTarget: wait);
        UpdateAiStatusLabel();
    }

    private void SetWaitForTargetSilence(bool wait)
    {
        AiBotBrain.Config.WaitForTargetSilence = wait;
        AiBotBrain.SaveConfig();
        suppressAiEvents = true;
        if (chkQuickWaitTarget != null) chkQuickWaitTarget.Checked = wait;
        if (chkAiWaitTarget != null) chkAiWaitTarget.Checked = wait;
        suppressAiEvents = false;
        UpdateAiStatusLabel();
    }

    private void UpdateAiStatusLabel()
    {
        if (lblAiStatus == null || lblAiStatus.IsDisposed) return;
        string state = AiBotBrain.WaitingForTarget
            ? "Waiting for target to finish talking..."
            : (AiBotBrain.IsSpeaking ? "Speaking" : (AiBotBrain.IsThinking ? "Thinking" : (AiBotBrain.Enabled ? "Listening" : "Idle")));
        string backend = string.IsNullOrWhiteSpace(AiBotBrain.Config.ApiBaseUrl) ? "Offline AI" : "LLM API";
        lblAiStatus.Text = $"{state} | {backend} | {AiBotBrain.ActiveVoiceName}";
    }

    private void BuildConfigTab(TabPage tab)
    {
        var lblNote = new Label
        {
            Text = "Steam login works standalone without config.json. Room spawning needs game config (edit below, load config.json, or connect to the Game Menu).",
            Location = new Point(10, 8),
            Size = new Size(635, 32),
            ForeColor = FgMuted,
            BackColor = BgPanel
        };
        tab.Controls.Add(lblNote);

        int y = 46;
        int col1Label = 10, col1Box = 125;
        int col2Label = 335, col2Box = 470;
        int w = 185;

        txtCfgPhotonAppId = AddConfigRow(tab, "Photon App ID:", col1Label, col1Box, y, w);
        txtCfgPhotonVoiceAppId = AddConfigRow(tab, "Voice App ID:", col2Label, col2Box, y, w);
        y += 28;

        txtCfgPhotonAppVersion = AddConfigRow(tab, "Photon AppVer:", col1Label, col1Box, y, w);
        txtCfgPhotonVoiceAppVersion = AddConfigRow(tab, "Voice AppVer:", col2Label, col2Box, y, w);
        y += 28;

        txtCfgPhotonAuthAppVersion = AddConfigRow(tab, "Auth AppVer:", col1Label, col1Box, y, w);
        txtCfgPlayfabTitleId = AddConfigRow(tab, "PlayFab Title ID:", col2Label, col2Box, y, w);
        y += 28;

        txtCfgAuthApiBase = AddConfigRow(tab, "Auth API Base:", col1Label, col1Box, y, w);
        txtCfgMothershipBase = AddConfigRow(tab, "Mothership Base:", col2Label, col2Box, y, w);
        y += 28;

        txtCfgMothershipEnvId = AddConfigRow(tab, "MS Env ID:", col1Label, col1Box, y, w);
        txtCfgMothershipDeploymentId = AddConfigRow(tab, "MS Deploy ID:", col2Label, col2Box, y, w);
        y += 28;

        txtCfgSteamAppId = AddConfigRow(tab, "Steam App ID:", col1Label, col1Box, y, w);
        txtCfgSteamAppId.Text = "1533390";
        y += 38;

        btnLoadConfig = MakeButton("Load config.json...", 10, y, 145, 28, BtnSecondary);
        btnLoadConfig.Click += (_, _) => BrowseAndLoadConfig();
        tab.Controls.Add(btnLoadConfig);

        btnSaveConfig = MakeButton("Save config.json", 165, y, 145, 28, AccentBlue);
        btnSaveConfig.Click += (_, _) => SaveConfigToDisk();
        tab.Controls.Add(btnSaveConfig);

        var btnGtDefaults = MakeButton("Gorilla Tag Defaults", 320, y, 155, 28, BtnSecondary);
        btnGtDefaults.Click += (_, _) =>
        {
            Auth.Config = CreateGorillaTagDefaults();
            PopulateConfigUi(Auth.Config);
            AppendLog("[config] restored Gorilla Tag default config values.");
        };
        tab.Controls.Add(btnGtDefaults);
    }

    private TextBox AddConfigRow(Control parent, string label, int lx, int bx, int y, int width)
    {
        parent.Controls.Add(MakeLabel(label, lx, y + 3, bx - lx - 4));
        var tb = MakeTextBox(bx, y, width);
        parent.Controls.Add(tb);
        return tb;
    }

    private GroupBox MakeGroupBox(string title, DockStyle dock, int height)
    {
        var grp = new GroupBox
        {
            Text = title,
            Dock = dock,
            ForeColor = FgText,
            BackColor = BgPanel,
            Padding = new Padding(6)
        };
        if (height > 0) grp.Height = height;
        return grp;
    }

    private Label MakeLabel(string text, int x, int y, int width) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(width, 20),
        ForeColor = FgText,
        BackColor = BgPanel
    };

    private TextBox MakeTextBox(int x, int y, int width, string initial = "") => new()
    {
        Text = initial,
        Location = new Point(x, y),
        Size = new Size(width, 23),
        BackColor = BgInput,
        ForeColor = FgText,
        BorderStyle = BorderStyle.FixedSingle
    };

    private ComboBox MakeComboBox(int x, int y, int width, string[] items, int selectedIndex)
    {
        var cb = new ComboBox
        {
            Location = new Point(x, y),
            Size = new Size(width, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cb.Items.AddRange(items);
        if (selectedIndex >= 0 && selectedIndex < cb.Items.Count) cb.SelectedIndex = selectedIndex;
        return cb;
    }

    private Button MakeButton(string text, int x, int y, int w, int h, Color bg)
    {
        var btn = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, h),
            BackColor = bg,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    // ─── Steam Login & Accounts ─────────────────────────────────────────

    private void EnsureAccountsDir()
    {
        try { Directory.CreateDirectory(accountsDir); } catch { }
    }

    private void SuppressAccountsWatcher(int ms = 1200)
    {
        long until = DateTime.UtcNow.AddMilliseconds(ms).Ticks;
        Interlocked.Exchange(ref suppressAccountsWatcherUntilTicks, until);
    }

    private void SetupAccountsWatcher()
    {
        BotAccount.OnLocalAccountJsonWritten = () => SuppressAccountsWatcher(1200);
        try
        {
            EnsureAccountsDir();
            accountsReloadDebounceTimer = new System.Windows.Forms.Timer { Interval = 450 };
            accountsReloadDebounceTimer.Tick += (_, _) =>
            {
                accountsReloadDebounceTimer.Stop();
                if (!pendingWatcherReload || IsDisposed) return;
                pendingWatcherReload = false;
                ReloadAccounts(fromWatcher: true);
                bool needAutoSignIn;
                lock (sessionsLock)
                {
                    needAutoSignIn = accounts.Exists(a =>
                        !manuallySignedOut.Contains(a.Username) &&
                        (!liveSessions.TryGetValue(a.Username, out var s) || s == null || !s.IsSignedIn));
                }
                if (needAutoSignIn)
                    _ = AutoSignInSavedAccountsAsync(onlyRetryFailed: false);
            };

            accountsWatcher = new FileSystemWatcher(accountsDir)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                Filter = "*.*"
            };

            void OnAccountFileEvent(string fullPath)
            {
                if (string.IsNullOrEmpty(fullPath)) return;
                string ext = Path.GetExtension(fullPath).ToLowerInvariant();
                if (ext is not (".json" or ".mafile" or ".txt" or ".list")) return;
                if (DateTime.UtcNow.Ticks < Interlocked.Read(ref suppressAccountsWatcherUntilTicks)) return;
                pendingWatcherReload = true;
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(() =>
                    {
                        if (IsDisposed || accountsReloadDebounceTimer == null) return;
                        accountsReloadDebounceTimer.Stop();
                        accountsReloadDebounceTimer.Start();
                    });
                }
                catch { }
            }

            accountsWatcher.Created += (_, e) => OnAccountFileEvent(e.FullPath);
            accountsWatcher.Changed += (_, e) => OnAccountFileEvent(e.FullPath);
            accountsWatcher.Deleted += (_, e) => OnAccountFileEvent(e.FullPath);
            accountsWatcher.Renamed += (_, e) => { OnAccountFileEvent(e.OldFullPath); OnAccountFileEvent(e.FullPath); };
            accountsWatcher.EnableRaisingEvents = true;
        }
        catch { }
    }

    private void ReloadAccounts(bool fromWatcher = false)
    {
        EnsureAccountsDir();
        SuppressAccountsWatcher(1200);
        accounts = BotAccount.LoadAll(accountsDir);

        RefreshAccountsUi();

        if (!userEditedBotCount && accounts.Count > 0 && numBotCount != null)
        {
            suppressBotCountEvent = true;
            numBotCount.Value = Math.Clamp(accounts.Count, 1, (int)numBotCount.Maximum);
            suppressBotCountEvent = false;
        }
        RefreshDelayControls();
        RefreshPerBotList();

        AppendLog(fromWatcher
            ? $"[accounts] auto-reloaded {accounts.Count} account(s) from {accountsDir} (folder change)"
            : $"[accounts] loaded {accounts.Count} account(s) from {accountsDir}");
    }

    private void RefreshAccountsUi()
    {
        if (IsDisposed || lvAccounts == null || lvAccounts.IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(RefreshAccountsUi); } catch { }
            return;
        }

        var snapshotSessions = new Dictionary<string, SteamSession>(StringComparer.OrdinalIgnoreCase);
        var snapshotNotes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        lock (sessionsLock)
        {
            foreach (var kv in liveSessions) snapshotSessions[kv.Key] = kv.Value;
            foreach (var kv in accountStatusNotes) snapshotNotes[kv.Key] = kv.Value;
        }

        var rows = new List<(BotAccount acc, string status, string steamId, string tokenFlag, Color color)>(accounts.Count);
        foreach (var a in accounts)
        {
            bool signedIn = snapshotSessions.TryGetValue(a.Username, out var sess) && sess != null && sess.IsSignedIn;
            bool ready = AuthCache.IsReady(a.Username);
            var (savedTok, _) = BotSessions.Load(a.Username);
            bool hasToken = a.HasToken || !string.IsNullOrEmpty(savedTok);

            string status;
            Color color;
            if (ready)
            {
                status = "Ready";
                color = Color.FromArgb(110, 235, 155);
            }
            else if (signedIn)
            {
                if (snapshotNotes.TryGetValue(a.Username, out var note) && string.Equals(note, "Warming...", StringComparison.OrdinalIgnoreCase))
                {
                    status = "Warming...";
                    color = Color.FromArgb(225, 225, 125);
                }
                else if (snapshotNotes.TryGetValue(a.Username, out note) && string.Equals(note, "Game Auth Failed", StringComparison.OrdinalIgnoreCase))
                {
                    status = "Game Auth Failed";
                    color = Color.FromArgb(245, 150, 130);
                }
                else
                {
                    status = "Signed In";
                    color = Color.FromArgb(145, 220, 175);
                }
            }
            else if (snapshotNotes.TryGetValue(a.Username, out var note) && !string.IsNullOrEmpty(note))
            {
                status = note;
                color = note.StartsWith("Signing", StringComparison.OrdinalIgnoreCase)
                    ? Color.FromArgb(245, 210, 110)
                    : Color.FromArgb(245, 130, 130);
            }
            else if (hasToken)
            {
                status = "Token Saved";
                color = FgText;
            }
            else if (a.HasPassword)
            {
                status = "Password";
                color = FgText;
            }
            else
            {
                status = "No Creds";
                color = FgMuted;
            }

            string steamId = signedIn ? sess.SteamId.ConvertToUInt64().ToString() : "";
            rows.Add((a, status, steamId, hasToken ? "Yes" : "No", color));
        }

        lvAccounts.BeginUpdate();
        try
        {
            while (lvAccounts.Items.Count > rows.Count)
                lvAccounts.Items.RemoveAt(lvAccounts.Items.Count - 1);

            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (i >= lvAccounts.Items.Count)
                {
                    var item = new ListViewItem(new[] { r.acc.Username, r.status, r.steamId, r.tokenFlag })
                    {
                        Tag = r.acc,
                        ForeColor = r.color
                    };
                    lvAccounts.Items.Add(item);
                }
                else
                {
                    var item = lvAccounts.Items[i];
                    while (item.SubItems.Count < 4) item.SubItems.Add("");
                    if (item.SubItems[0].Text != r.acc.Username) item.SubItems[0].Text = r.acc.Username;
                    if (item.SubItems[1].Text != r.status) item.SubItems[1].Text = r.status;
                    if (item.SubItems[2].Text != r.steamId) item.SubItems[2].Text = r.steamId;
                    if (item.SubItems[3].Text != r.tokenFlag) item.SubItems[3].Text = r.tokenFlag;
                    item.Tag = r.acc;
                    if (item.ForeColor != r.color) item.ForeColor = r.color;
                }
            }
        }
        finally
        {
            lvAccounts.EndUpdate();
        }
    }

    private async Task SignInAllSavedAsync()
    {
        lock (sessionsLock)
            manuallySignedOut.Clear();
        await AutoSignInSavedAccountsAsync(onlyRetryFailed: false);
    }

    private void MaybeRunSessionWatchdog()
    {
        if (IsDisposed || loginInProgress || accounts.Count == 0) return;
        if (Interlocked.CompareExchange(ref sessionWatchdogBusy, 1, 0) != 0) return;

        bool haveGameCfg = ValidateGameConfig(out _);
        bool needRetry = false;
        lock (sessionsLock)
        {
            foreach (var a in accounts)
            {
                if (manuallySignedOut.Contains(a.Username)) continue;
                bool liveOk = liveSessions.TryGetValue(a.Username, out var s) && s != null && s.IsSignedIn;
                accountStatusNotes.TryGetValue(a.Username, out var note);
                if (string.Equals(note, "Needs 2FA / Sign In", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(note, "Signing in...", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(note, "Warming...", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(note, "Game Auth Failed", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (liveOk)
                {
                    if (haveGameCfg && AuthCache.NeedsGameAuthWarmup(a.Username))
                    {
                        needRetry = true;
                        break;
                    }
                    continue;
                }

                if (s != null || string.Equals(note, "Retrying...", StringComparison.OrdinalIgnoreCase))
                {
                    needRetry = true;
                    break;
                }
            }
        }

        if (!needRetry)
        {
            Interlocked.Exchange(ref sessionWatchdogBusy, 0);
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await AutoSignInSavedAccountsAsync(onlyRetryFailed: true);
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref sessionWatchdogBusy, 0);
            }
        });
    }

    private async Task AutoSignInSavedAccountsAsync(bool onlyRetryFailed = false)
    {
        if (!onlyRetryFailed)
        {
            try { autoLoginCts?.Cancel(); } catch { }
            autoLoginCts?.Dispose();
            autoLoginCts = new CancellationTokenSource();
        }
        else if (autoLoginCts == null || autoLoginCts.IsCancellationRequested)
        {
            autoLoginCts?.Dispose();
            autoLoginCts = new CancellationTokenSource();
        }
        var ct = autoLoginCts.Token;

        if (!onlyRetryFailed)
        {
            try { await Task.Delay(250, ct); }
            catch (OperationCanceledException) { return; }
        }

        if (IsDisposed) return;

        bool haveGameCfg = ValidateGameConfig(out _);
        var targets = new List<BotAccount>();
        foreach (var a in accounts)
        {
            bool alreadySignedIn;
            bool skip;
            lock (sessionsLock)
            {
                skip = manuallySignedOut.Contains(a.Username);
                alreadySignedIn = liveSessions.TryGetValue(a.Username, out var existing) && existing != null && existing.IsSignedIn;
                if (!skip)
                {
                    accountStatusNotes.TryGetValue(a.Username, out var note);
                    if (alreadySignedIn)
                    {
                        if (!haveGameCfg)
                        {
                            skip = true;
                        }
                        else if (onlyRetryFailed)
                        {
                            if (!AuthCache.NeedsGameAuthWarmup(a.Username) ||
                                string.Equals(note, "Game Auth Failed", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(note, "Warming...", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(note, "Signing in...", StringComparison.OrdinalIgnoreCase))
                                skip = true;
                        }
                        else if (AuthCache.IsReady(a.Username))
                        {
                            skip = true;
                        }
                    }
                    else if (onlyRetryFailed)
                    {
                        if (string.Equals(note, "Needs 2FA / Sign In", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(note, "Signing in...", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(note, "Warming...", StringComparison.OrdinalIgnoreCase))
                            skip = true;
                    }
                }
            }
            if (skip) continue;

            if (alreadySignedIn)
            {
                targets.Add(a);
                continue;
            }

            var (savedTok, savedGuard) = BotSessions.Load(a.Username);
            string tok = !string.IsNullOrEmpty(a.RefreshToken) ? a.RefreshToken : savedTok;
            string guard = !string.IsNullOrEmpty(a.GuardData) ? a.GuardData : savedGuard;
            bool canAuto = !string.IsNullOrEmpty(tok)
                || !string.IsNullOrEmpty(guard)
                || !string.IsNullOrEmpty(a.SharedSecret)
                || a.HasPassword;
            if (canAuto)
                targets.Add(a);
        }

        if (targets.Count == 0) return;

        SetLoginStatus(onlyRetryFailed
            ? $"Refreshing {targets.Count} saved account(s)..."
            : $"Auto-signing in {targets.Count} saved account(s)...");
        AppendLog($"[steam] {(onlyRetryFailed ? "refreshing" : "auto-signing in")} {targets.Count} saved account(s)...");

        using var concurrency = new SemaphoreSlim(2);
        var tasks = new List<Task>(targets.Count);

        for (int i = 0; i < targets.Count; i++)
        {
            int idx = i;
            var acc = targets[i];
            tasks.Add(Task.Run(async () =>
            {
                if (idx > 0)
                {
                    try { await Task.Delay(idx * 350, ct); }
                    catch (OperationCanceledException) { return; }
                }

                try { await concurrency.WaitAsync(ct); }
                catch (OperationCanceledException) { return; }

                SteamSession steam = null;
                try
                {
                    SteamSession existingSignedIn = null;
                    var signInLock = steamSignInLocks.GetOrAdd(acc.Username, _ => new SemaphoreSlim(1, 1));
                    bool holdingSignInLock = false;
                    SteamSession freshSteam = null;
                    try
                    {
                        await signInLock.WaitAsync(ct);
                        holdingSignInLock = true;

                        lock (sessionsLock)
                        {
                            if (manuallySignedOut.Contains(acc.Username))
                                return;
                            if (liveSessions.TryGetValue(acc.Username, out var existing) && existing != null && existing.IsSignedIn)
                            {
                                existingSignedIn = existing;
                                accountStatusNotes[acc.Username] = "Warming...";
                            }
                            else
                            {
                                accountStatusNotes[acc.Username] = "Signing in...";
                            }
                        }
                        RefreshAccountsUi();

                        if (existingSignedIn == null)
                        {
                            // Step A: Steam sign-in with automatic CM refresh & transient retry (guarded per account).
                            var res = await SteamSession.ConnectAndLogOnAsync(
                                acc,
                                null,
                                ct,
                                allowInteractive: false,
                                maxAttempts: 3);

                            if (!res.ok || res.session == null)
                            {
                                if (!ct.IsCancellationRequested)
                                {
                                    lock (sessionsLock)
                                        accountStatusNotes[acc.Username] = res.transient ? "Retrying..." : "Needs 2FA / Sign In";
                                    AppendLog($"[steam:{acc.Username}] auto-login {(res.transient ? "deferred (transient)" : "needs sign-in")}: {res.error}");
                                    RefreshAccountsUi();
                                }
                                return;
                            }

                            freshSteam = res.session;
                            steam = freshSteam;
                            lock (sessionsLock)
                            {
                                if (liveSessions.TryGetValue(acc.Username, out var prev) && !ReferenceEquals(prev, steam))
                                {
                                    try { prev.Dispose(); } catch { }
                                }
                                liveSessions[acc.Username] = steam;
                                if (haveGameCfg) accountStatusNotes[acc.Username] = "Warming...";
                                else accountStatusNotes.Remove(acc.Username);
                            }
                        }
                    }
                    finally
                    {
                        if (holdingSignInLock)
                            signInLock.Release();
                    }

                    if (existingSignedIn != null)
                    {
                        steam = existingSignedIn;
                        if (haveGameCfg && !ct.IsCancellationRequested)
                        {
                            try
                            {
                                if (AuthCache.NeedsGameAuthWarmup(acc.Username))
                                {
                                    if (AuthCache.IsReady(acc.Username))
                                        await AuthCache.RefreshGameAuth(acc, existingSignedIn, m => AppendLog($"[{acc.Username}] {m}"));
                                    else
                                        await AuthCache.Get(acc, existingSignedIn, m => AppendLog($"[{acc.Username}] {m}"), allowInteractive: false);
                                }

                                lock (sessionsLock)
                                    accountStatusNotes.Remove(acc.Username);
                            }
                            catch (Exception ex)
                            {
                                bool permanent = Auth.IsPermanentGameAuthError(ex.Message);
                                lock (sessionsLock)
                                {
                                    if (permanent) accountStatusNotes[acc.Username] = "Game Auth Failed";
                                    else accountStatusNotes.Remove(acc.Username);
                                }
                                AppendLog($"[{acc.Username}] game auth refresh failed (keeping Steam session): {ex.Message}");
                            }
                            RefreshAccountsUi();
                        }
                        return;
                    }

                    if (!string.IsNullOrEmpty(steam.LastRefreshToken))
                        acc.RefreshToken = steam.LastRefreshToken;
                    if (!string.IsNullOrEmpty(steam.LastGuardData))
                        acc.GuardData = steam.LastGuardData;
                    BotSessions.Save(acc.Username, acc.RefreshToken, acc.GuardData);
                    try { BotAccount.SaveJson(accountsDir, acc, includePassword: true, allowClearPassword: false); } catch { }

                    string id64 = steam.SteamId?.ConvertToUInt64().ToString() ?? "?";
                    AppendLog($"[steam:{acc.Username}] auto-signed in (SteamID={id64})");
                    RefreshAccountsUi();

                    // Step B: Optional PlayFab/Mothership pre-warm. Never drop a live Steam session on game-auth failure.
                    if (haveGameCfg && !ct.IsCancellationRequested)
                    {
                        try
                        {
                            await AuthCache.Get(acc, steam, m => AppendLog($"[{acc.Username}] {m}"), allowInteractive: false);
                            lock (sessionsLock)
                                accountStatusNotes.Remove(acc.Username);
                            RefreshAccountsUi();
                        }
                        catch (Exception ex)
                        {
                            bool permanent = Auth.IsPermanentGameAuthError(ex.Message);
                            lock (sessionsLock)
                            {
                                if (permanent) accountStatusNotes[acc.Username] = "Game Auth Failed";
                                else accountStatusNotes.Remove(acc.Username);
                            }
                            AppendLog($"[{acc.Username}] game auth pre-warm failed (keeping Steam session): {ex.Message}");
                            RefreshAccountsUi();
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (steam != null)
                    {
                        bool owned = false;
                        lock (sessionsLock)
                            owned = liveSessions.TryGetValue(acc.Username, out var cur) && ReferenceEquals(cur, steam);
                        if (!owned)
                        {
                            try { steam.Dispose(); } catch { }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (steam != null)
                    {
                        bool owned = false;
                        lock (sessionsLock)
                            owned = liveSessions.TryGetValue(acc.Username, out var cur) && ReferenceEquals(cur, steam);
                        if (!owned)
                        {
                            try { steam.Dispose(); } catch { }
                        }
                    }
                    if (!ct.IsCancellationRequested)
                    {
                        bool transient = SteamSession.IsTransientErrorText(ex.Message);
                        lock (sessionsLock)
                            accountStatusNotes[acc.Username] = transient ? "Retrying..." : "Needs 2FA / Sign In";
                        AppendLog($"[steam:{acc.Username}] auto-login error: {ex.Message}");
                        RefreshAccountsUi();
                    }
                }
                finally
                {
                    concurrency.Release();
                }
            }));
        }

        try { await Task.WhenAll(tasks); } catch { }

        if (ct.IsCancellationRequested || IsDisposed) return;

        int okCount = 0;
        int readyCount = 0;
        lock (sessionsLock)
        {
            foreach (var acc in accounts)
            {
                if (liveSessions.TryGetValue(acc.Username, out var s) && s != null && s.IsSignedIn)
                    okCount++;
                if (AuthCache.IsReady(acc.Username))
                    readyCount++;
            }
        }
        SetLoginStatus(haveGameCfg
            ? $"Ready {readyCount}/{accounts.Count} saved account(s) ({okCount} signed in)."
            : $"Signed in {okCount}/{accounts.Count} saved account(s).");
        RefreshAccountsUi();
    }

    private void OnAccountSelected()
    {
        if (lvAccounts.SelectedItems.Count == 0) return;
        if (lvAccounts.SelectedItems[0].Tag is not BotAccount acc) return;

        txtUsername.Text = acc.Username;
        txtPassword.Text = acc.Password ?? "";
        txtSharedSecret.Text = acc.SharedSecret ?? "";
    }

    private async Task SignInFromInputsAsync()
    {
        string user = txtUsername.Text.Trim();
        string pass = txtPassword.Text;
        string secret = txtSharedSecret.Text.Trim();
        bool rememberPw = chkRememberPassword.Checked;

        if (string.IsNullOrEmpty(user))
        {
            SetLoginStatus("Enter a Steam username first.", isError: true);
            return;
        }

        var existing = accounts.Find(a => string.Equals(a.Username, user, StringComparison.OrdinalIgnoreCase));
        var (savedTok, savedGuard) = BotSessions.Load(user);
        string token = existing?.RefreshToken;
        if (string.IsNullOrEmpty(token)) token = savedTok;

        if (string.IsNullOrEmpty(pass) && string.IsNullOrEmpty(token))
        {
            SetLoginStatus("Enter a Steam password (or select an account with a saved refresh token).", isError: true);
            return;
        }

        bool passwordChanged = !string.IsNullOrEmpty(pass) && !string.Equals(pass, existing?.Password, StringComparison.Ordinal);

        var account = new BotAccount
        {
            Username = user,
            Password = string.IsNullOrEmpty(pass) ? existing?.Password : pass,
            SharedSecret = string.IsNullOrEmpty(secret) ? existing?.SharedSecret : secret,
            RefreshToken = token,
            GuardData = existing?.GuardData ?? savedGuard,
            Source = existing?.Source
        };

        await PerformSteamLoginAsync(account, rememberPw, skipSavedTokens: passwordChanged);
    }

    private async Task SignInSelectedAccountAsync()
    {
        if (lvAccounts.SelectedItems.Count == 0 || lvAccounts.SelectedItems[0].Tag is not BotAccount acc)
        {
            SetLoginStatus("Select an account from the list first.", isError: true);
            return;
        }

        txtUsername.Text = acc.Username;
        if (!string.IsNullOrEmpty(acc.Password)) txtPassword.Text = acc.Password;
        if (!string.IsNullOrEmpty(acc.SharedSecret)) txtSharedSecret.Text = acc.SharedSecret;

        var copy = new BotAccount
        {
            Username = acc.Username,
            Password = !string.IsNullOrEmpty(txtPassword.Text) ? txtPassword.Text : acc.Password,
            SharedSecret = !string.IsNullOrEmpty(txtSharedSecret.Text.Trim()) ? txtSharedSecret.Text.Trim() : acc.SharedSecret,
            RefreshToken = acc.RefreshToken,
            GuardData = acc.GuardData,
            Source = acc.Source
        };

        await PerformSteamLoginAsync(copy, chkRememberPassword.Checked || acc.HasPassword, skipSavedTokens: false);
    }

    private async Task PerformSteamLoginAsync(BotAccount account, bool rememberPassword, bool skipSavedTokens = false)
    {
        if (loginInProgress)
        {
            SetLoginStatus("A Steam login is already in progress.", isError: true);
            return;
        }

        lock (sessionsLock)
            manuallySignedOut.Remove(account.Username);

        loginInProgress = true;
        loginCts?.Dispose();
        loginCts = new CancellationTokenSource();
        var ct = loginCts.Token;

        SetLoginUiBusy(true);
        SetLoginStatus($"Starting Steam login for {account.Username}...");
        AppendLog($"[steam:{account.Username}] signing in...");

        bool preferCode = chkPreferGuardCode != null && chkPreferGuardCode.Checked;
        SteamSession steam = null;
        try
        {
            var result = await Task.Run(async () =>
                await SteamSession.ConnectAndLogOnAsync(
                    account,
                    msg => SetLoginStatus($"[{account.Username}] {msg}"),
                    ct,
                    allowInteractive: true,
                    maxAttempts: 2,
                    skipSavedTokens: skipSavedTokens,
                    preferGuardCode: preferCode), ct);

            if (!result.ok || result.session == null)
            {
                if (rememberPassword && !string.IsNullOrEmpty(account.Password))
                {
                    try
                    {
                        SuppressAccountsWatcher(1200);
                        BotAccount.SaveJson(accountsDir, account, includePassword: true, allowClearPassword: false, allowClearTokens: false);
                        ReloadAccounts();
                    }
                    catch { }
                }
                SetLoginStatus($"Login failed: {result.error}", isError: true);
                AppendLog($"[steam:{account.Username}] login failed: {result.error}");
                return;
            }

            steam = result.session;
            lock (sessionsLock)
            {
                if (liveSessions.TryGetValue(account.Username, out var prev) && !ReferenceEquals(prev, steam))
                {
                    try { prev.Dispose(); } catch { }
                }
                liveSessions[account.Username] = steam;
                accountStatusNotes.Remove(account.Username);
            }

            if (!string.IsNullOrEmpty(steam.LastRefreshToken))
                account.RefreshToken = steam.LastRefreshToken;
            if (!string.IsNullOrEmpty(steam.LastGuardData))
                account.GuardData = steam.LastGuardData;

            BotSessions.Save(account.Username, account.RefreshToken, account.GuardData);
            SuppressAccountsWatcher(1200);
            string savedFile = BotAccount.SaveJson(accountsDir, account, rememberPassword, allowClearPassword: false);

            string id64 = steam.SteamId?.ConvertToUInt64().ToString() ?? "?";
            SetLoginStatus($"Signed in as {account.Username} (SteamID {id64})");
            AppendLog($"[steam:{account.Username}] signed in (SteamID={id64}), saved to {Path.GetFileName(savedFile)}");
            ReloadAccounts();

            if (ValidateGameConfig(out _))
            {
                lock (sessionsLock)
                    accountStatusNotes[account.Username] = "Warming...";
                RefreshAccountsUi();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await AuthCache.Get(account, steam, m => AppendLog($"[{account.Username}] {m}"), allowInteractive: false);
                        lock (sessionsLock)
                            accountStatusNotes.Remove(account.Username);
                        RefreshAccountsUi();
                    }
                    catch (Exception ex)
                    {
                        bool permanent = Auth.IsPermanentGameAuthError(ex.Message);
                        lock (sessionsLock)
                        {
                            if (permanent) accountStatusNotes[account.Username] = "Game Auth Failed";
                            else accountStatusNotes.Remove(account.Username);
                        }
                        AppendLog($"[{account.Username}] game auth pre-warm failed: {ex.Message}");
                        RefreshAccountsUi();
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            try { steam?.Dispose(); } catch { }
            SetLoginStatus("Steam login cancelled.", isError: true);
            AppendLog($"[steam:{account.Username}] login cancelled.");
        }
        catch (Exception ex)
        {
            try { steam?.Dispose(); } catch { }
            SetLoginStatus($"Login error: {ex.Message}", isError: true);
            AppendLog($"[steam:{account.Username}] login error: {ex.Message}");
        }
        finally
        {
            loginInProgress = false;
            SetLoginUiBusy(false);
        }
    }

    private void CancelActiveLogin()
    {
        try { loginCts?.Cancel(); } catch { }
        SetLoginStatus("Cancelling Steam login...");
    }

    private void SetLoginUiBusy(bool busy)
    {
        if (InvokeRequired) { BeginInvoke(() => SetLoginUiBusy(busy)); return; }
        btnSignIn.Enabled = !busy;
        btnSignInSelected.Enabled = !busy;
        if (btnSignInAll != null) btnSignInAll.Enabled = !busy;
        btnCancelLogin.Enabled = busy;
    }

    private void SetLoginStatus(string text, bool isError = false)
    {
        if (InvokeRequired) { BeginInvoke(() => SetLoginStatus(text, isError)); return; }
        lblLoginStatus.Text = text;
        lblLoginStatus.ForeColor = isError
            ? Color.FromArgb(245, 130, 130)
            : (text.StartsWith("Signed in") ? Color.FromArgb(120, 230, 160) : FgMuted);
    }

    private void ImportAccountFile()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Import Steam Account File",
            Filter = "Account files (*.maFile;*.json;*.txt;*.list)|*.maFile;*.json;*.txt;*.list|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            EnsureAccountsDir();
            SuppressAccountsWatcher(1200);
            string dest = Path.Combine(accountsDir, Path.GetFileName(dlg.FileName));
            File.Copy(dlg.FileName, dest, overwrite: true);
            AppendLog($"[accounts] imported {Path.GetFileName(dlg.FileName)}");
            ReloadAccounts();
            _ = AutoSignInSavedAccountsAsync(onlyRetryFailed: false);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not import file:\n{ex.Message}", "Import Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SignOutSelectedAccount()
    {
        if (lvAccounts.SelectedItems.Count == 0 || lvAccounts.SelectedItems[0].Tag is not BotAccount acc)
            return;

        SteamSession sess;
        lock (sessionsLock)
        {
            manuallySignedOut.Add(acc.Username);
            liveSessions.Remove(acc.Username, out sess);
            accountStatusNotes.Remove(acc.Username);
        }
        if (sess != null)
        {
            try { sess.Dispose(); } catch { }
        }
        AuthCache.Invalidate(acc.Username);
        BotSessions.Clear(acc.Username);

        // Clear cached refreshToken & guardData from <username>.json if present (preserve saved password!)
        if (!string.IsNullOrEmpty(acc.Source) && acc.Source.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            string jsonPath = Path.Combine(accountsDir, acc.Source);
            if (File.Exists(jsonPath))
            {
                acc.RefreshToken = null;
                acc.GuardData = null;
                if (acc.HasPassword || !string.IsNullOrEmpty(acc.SharedSecret))
                    BotAccount.SaveJson(accountsDir, acc, includePassword: acc.HasPassword, allowClearPassword: false, allowClearTokens: true);
            }
        }

        SetLoginStatus($"Signed out {acc.Username}.");
        AppendLog($"[steam:{acc.Username}] signed out.");
        ReloadAccounts();
    }

    private void RemoveSelectedAccount()
    {
        if (lvAccounts.SelectedItems.Count == 0 || lvAccounts.SelectedItems[0].Tag is not BotAccount acc)
            return;

        SteamSession sess;
        lock (sessionsLock)
        {
            manuallySignedOut.Remove(acc.Username);
            liveSessions.Remove(acc.Username, out sess);
            accountStatusNotes.Remove(acc.Username);
        }
        if (sess != null)
        {
            try { sess.Dispose(); } catch { }
        }
        AuthCache.Invalidate(acc.Username);
        BotSessions.Clear(acc.Username);

        if (!string.IsNullOrEmpty(acc.Source))
        {
            string ext = Path.GetExtension(acc.Source).ToLowerInvariant();
            if (ext is ".json" or ".mafile")
            {
                SuppressAccountsWatcher(1200);
                BotAccount.DeleteAccount(accountsDir, acc);
            }
            else
            {
                MessageBox.Show(this,
                    $"Signed out and cleared cached session for \"{acc.Username}\".\nNote: \"{acc.Source}\" may contain multiple accounts, so it was left untouched on disk.",
                    "Account Session Cleared", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        else
        {
            SuppressAccountsWatcher(1200);
            BotAccount.DeleteAccount(accountsDir, acc);
        }

        ReloadAccounts();
    }

    private void OpenAccountsFolder()
    {
        EnsureAccountsDir();
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = accountsDir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppendLog($"[accounts] failed to open folder: {ex.Message}");
        }
    }

    // ─── Bot Spawning & Tick Loop ───────────────────────────────────────

    private static bool HasZeroDelayMirror(BotState s)
    {
        if (s == null) return false;
        if (s.copyMovement)
        {
            if (Bot.ComputeCopyDelay(s, 0, Math.Max(1, s.botCount)) <= 0.01f)
                return true;
            if (s.botCopyDelays != null)
            {
                for (int i = 0; i < s.botCopyDelays.Length; i++)
                {
                    if (s.botCopyDelays[i] >= 0f && s.botCopyDelays[i] <= 0.01f)
                        return true;
                }
            }
        }
        if (s.slotOverrides != null)
        {
            for (int i = 0; i < s.slotOverrides.Length; i++)
            {
                var ov = s.slotOverrides[i];
                if (ov != null && ov.enabled && ov.action == 4 && ov.copyDelaySeconds <= 0.01f)
                    return true;
            }
        }
        return false;
    }

    private void StartTickLoop()
    {
        tickCts = new CancellationTokenSource();
        var ct = tickCts.Token;
        _ = Task.Run(async () =>
        {
            var last = DateTime.UtcNow;
            bool hiResTimer = false;
            int lastPhysPushSig = 0;
            int lastRigRecMode = 0;
            int lastRigRecSeq = -1;
            double lastLoopErrLog = -10.0;
            bool lastSentLocalEmoteActive = false;
            double nextLocalEmotePushAt = 0.0;
            double nextAiStatusPushAt = 0.0;
            string lastAppliedAiLocalModel = null;
            int localEmoteFallbackSeq = -1;
            double localEmoteFallbackStart = 0.0;
            var lastBotErrLog = new Dictionary<int, double>();
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    int loopDelayMs = 8;
                    try
                    {
                        var now = DateTime.UtcNow;
                        float dt = (float)(now - last).TotalSeconds;
                        last = now;

                        var mState = menuState;
                        if (mState != null)
                        {
                            ReconcileMenuState(mState);
                        }

                        BotState tickState = mState ?? uiStateSnapshot;
                        MicPipeline.SetHighQuality(tickState?.hqMic ?? false);
                        bool modeNeedsAi = tickState != null && (tickState.mode == 30 || tickState.mode == 38 || tickState.mode == 45 || tickState.mode == 46 || tickState.mode == 47 || tickState.mode == 53 || tickState.mode == 54 || tickState.mode == 79 || HasSlotAiAction(tickState));
                        bool wantAiOn = tickState != null ? (tickState.aiListenEnabled || modeNeedsAi) : aiModeForceEnabled;
                        AiBotBrain.Enabled = wantAiOn;
                        AiBotBrain.VoiceCommandsEnabled = tickState?.aiVoiceCommands ?? true;
                        if (tickState != null)
                        {
                            AiBotBrain.RuntimeListenModeOverride = tickState.aiListenMode;
                            AiBotBrain.RuntimePersonaOverride = tickState.aiPersona;
                            AiBotBrain.TargetSpeakerActor = tickState.targetActor;
                            AiBotBrain.TargetSpeakerName = tickState.targetName ?? "";
                            AiBotBrain.LocalPlayerActor = tickState.localActorNr;
                            AiBotBrain.RuntimeAllowedSpeakersCsv = tickState.aiAllowedSpeakers ?? "";
                            AiBotBrain.LiveSpatialContext = tickState.aiSpatialContext ?? "";
                            if (tickState.aiLocalModel != null && !string.Equals(tickState.aiLocalModel, lastAppliedAiLocalModel, StringComparison.OrdinalIgnoreCase))
                            {
                                lastAppliedAiLocalModel = tickState.aiLocalModel;
                                if (tickState.aiLocalModel.Length > 0 || !string.IsNullOrEmpty(AiBotBrain.Config.LocalModelName))
                                    AiBotBrain.SetPreferredLocalModel(tickState.aiLocalModel);
                            }
                        }
                        if (menuTcp != null && Clock.Now >= nextAiStatusPushAt)
                        {
                            nextAiStatusPushAt = Clock.Now + 0.5;
                            try
                            {
                                SendMenuJson(JsonSerializer.Serialize(new
                                {
                                    t = "ai_status",
                                    on = wantAiOn,
                                    thinking = AiBotBrain.IsThinking,
                                    speaking = AiBotBrain.IsSpeaking,
                                    model = AiBotBrain.ActiveLlmModel ?? "",
                                    backend = AiBotBrain.ActiveLlmBackend ?? "",
                                    ms = AiBotBrain.LastLlmLatencyMs,
                                    warm = AiBotBrain.LlmWarmReady,
                                    pulling = AiBotBrain.IsPullingModel,
                                    pullText = AiBotBrain.PullStatusText ?? "",
                                    lvl = MicPipeline.CurrentLevel,
                                    lastSpeaker = AiBotBrain.LastSpeakerName ?? "",
                                    lastHeard = AiBotBrain.LastHeardText ?? "",
                                    lastReply = AiBotBrain.LastReplyText ?? "",
                                    models = AiBotBrain.GetInstalledLocalModelsSnapshot()
                                }));
                            }
                            catch { }
                        }
                        if (wantAiOn)
                            AiBotBrain.FlushTimedOutSpeakers();

                        // Stream synced upper-body Fortnite/Atlas/Colossal emote frames for Full-Body Player Emote (Me + Mode 120 My Legs)
                        if (menuTcp != null && BotFormationCoordinator.ShouldStreamLocalPlayerEmote(tickState))
                        {
                            if (tickState.emoteSeq != localEmoteFallbackSeq)
                            {
                                localEmoteFallbackSeq = tickState.emoteSeq;
                                localEmoteFallbackStart = Clock.Now;
                            }
                            if (Clock.Now >= nextLocalEmotePushAt && FortniteEmoteLibrary.TryGetBakedClipAsync(tickState.emote, out var localClip))
                            {
                                nextLocalEmotePushAt = Clock.Now + (1.0 / 60.0);
                                double syncStart = localEmoteFallbackStart;
                                if (EmoteSyncClock.TryGetState(tickState.emoteSeq, tickState.emote, out _, out bool sReady, out double sStartAt) && sReady)
                                    syncStart = sStartAt;
                                float spd = tickState.emoteSpeed > 0.05f ? tickState.emoteSpeed : 1f;
                                double elapsed = Math.Max(0.0, (Clock.Now - syncStart) * spd);
                                if (tickState.emoteFreeze) elapsed = 0.25;
                                var ef = localClip.Sample(elapsed, localClip.Loop);
                                FortniteEmoteLibrary.ResolveEmoteLegPose(
                                    ef, elapsed,
                                    out _, out V3 lFootZ, out V3 rFootZ,
                                    out float lFootPitch, out float rFootPitch, out float hipRoll, out float hipYaw);
                                string emJson = JsonSerializer.Serialize(new
                                {
                                    t = "local_emote",
                                    on = true,
                                    ox = ef.BodyOffset.x, oy = ef.BodyOffset.y, oz = ef.BodyOffset.z,
                                    bx = ef.BodyRot.x, by = ef.BodyRot.y, bz = ef.BodyRot.z, bw = ef.BodyRot.w,
                                    hx = ef.HeadRot.x, hy = ef.HeadRot.y, hz = ef.HeadRot.z, hw = ef.HeadRot.w,
                                    lx = ef.LHandPos.x, ly = ef.LHandPos.y, lz = ef.LHandPos.z,
                                    lrx = ef.LHandRot.x, lry = ef.LHandRot.y, lrz = ef.LHandRot.z, lrw = ef.LHandRot.w,
                                    rpx = ef.RHandPos.x, rpy = ef.RHandPos.y, rpz = ef.RHandPos.z,
                                    rrx = ef.RHandRot.x, rry = ef.RHandRot.y, rrz = ef.RHandRot.z, rrw = ef.RHandRot.w,
                                    llx = lFootZ.x, lly = lFootZ.y, llz = lFootZ.z,
                                    rlx = rFootZ.x, rly = rFootZ.y, rlz = rFootZ.z,
                                    llp = lFootPitch, rlp = rFootPitch,
                                    lhr = hipRoll, lhy = hipYaw,
                                    hfb = localClip.HasFullBodyRotation ? 1 : 0
                                });
                                SendMenuJson(emJson);
                                lastSentLocalEmoteActive = true;
                            }
                        }
                        else if (lastSentLocalEmoteActive)
                        {
                            SendMenuJson("{\"t\":\"local_emote\",\"on\":false}");
                            lastSentLocalEmoteActive = false;
                        }

                        // Drain spoken AI Voice Command Actions (#6) and apply to menu + standalone controls
                        while (AiBotBrain.TryDequeueVoiceCommand(out var vcmd))
                        {
                            if (vcmd == null) continue;
                            if (mState != null)
                            {
                                if (vcmd.Kind == "mode" && vcmd.Mode >= 0)
                                {
                                    mState.mode = vcmd.Mode;
                                    mState.copyMovement = false;
                                    mState.freezeBots = false;
                                    if (!string.IsNullOrWhiteSpace(vcmd.TargetName))
                                    {
                                        mState.targetName = vcmd.TargetName;
                                        mState.targetAuto = false;
                                    }
                                }
                                else if (vcmd.Kind == "botcount" && vcmd.BotCount >= 1) { mState.botCount = Math.Clamp(vcmd.BotCount, 1, 20); }
                                else if (vcmd.Kind == "freeze") { mState.freezeBots = vcmd.Freeze; }
                                else if (vcmd.Kind == "tp") { mState.tpSeq++; }
                                else if (vcmd.Kind == "emote") { mState.emote = vcmd.Emote; mState.emoteSeq++; }
                                else if (vcmd.Kind == "soundboard")
                                {
                                    if (vcmd.StopSoundboard) SoundboardLibrary.StopAll();
                                    else if (vcmd.SoundboardIndex >= 0) SoundboardLibrary.PlayIndex(vcmd.SoundboardIndex);
                                    SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
                                }
                                string cmdJson = JsonSerializer.Serialize(new
                                {
                                    t = "ai_cmd",
                                    kind = vcmd.Kind,
                                    mode = vcmd.Mode,
                                    emote = vcmd.Emote,
                                    freeze = vcmd.Freeze,
                                    tp = vcmd.Teleport
                                });
                                SendMenuJson(cmdJson);
                            }
                            else if (vcmd.Kind == "soundboard")
                            {
                                if (vcmd.StopSoundboard) SoundboardLibrary.StopAll();
                                else if (vcmd.SoundboardIndex >= 0) SoundboardLibrary.PlayIndex(vcmd.SoundboardIndex);
                            }
                            try
                            {
                                BeginInvoke(() =>
                                {
                                    if (vcmd.Kind == "mode" && vcmd.Mode >= 0 && cmbMode != null && vcmd.Mode < cmbMode.Items.Count)
                                        cmbMode.SelectedIndex = vcmd.Mode;
                                    else if (vcmd.Kind == "freeze" && chkFreezeBots != null)
                                        chkFreezeBots.Checked = vcmd.Freeze;
                                    else if (vcmd.Kind == "tp")
                                    {
                                        uiTpSeq++;
                                        SyncUiStateSnapshot();
                                    }
                                    else if (vcmd.Kind == "emote")
                                    {
                                        if (vcmd.Emote < 0) StopActiveEmote();
                                        else
                                        {
                                            activeEmoteIndex = vcmd.Emote;
                                            activeEmoteSeq++;
                                            uiStateSnapshot = CaptureUiBotState();
                                        }
                                    }
                                });
                            }
                            catch { }
                        }

                        // Collect bots participating in Mode 46 / Action 48 (AI Bot-to-Bot Conversation)
                        if (tickState != null)
                        {
                            List<int> convoSlots = null;
                            Bot[] activeSnapshot;
                            lock (botsLock) activeSnapshot = bots.ToArray();
                            for (int bi = 0; bi < activeSnapshot.Length; bi++)
                            {
                                var bt = activeSnapshot[bi];
                                if (bt == null || !bt.Joined) continue;
                                int effM = tickState.mode;
                                if (tickState.slotOverrides != null && bt.Slot >= 0 && bt.Slot < tickState.slotOverrides.Length)
                                {
                                    var ov = tickState.slotOverrides[bt.Slot];
                                    if (ov != null && ov.enabled)
                                        effM = ov.action == 48 ? 46 : -1;
                                }
                                if (effM == 46)
                                {
                                    convoSlots ??= new List<int>();
                                    convoSlots.Add(bt.Slot);
                                }
                            }
                            if (convoSlots != null && convoSlots.Count > 0)
                                AiConversationManager.Tick(tickState, convoSlots, Clock.Now);
                            else
                                AiConversationManager.Tick(tickState, Array.Empty<int>(), Clock.Now);
                        }

                        int desiredHz = Math.Clamp(tickState?.serializationRate ?? 60, 5, Bot.MaxSerializationRateHz);
                        bool fastSync = HasZeroDelayMirror(tickState) || BotTagCoordinator.IsAnyTagModActive(tickState) || (tickState != null && (tickState.mode == 120 || tickState.mode == 124) && !tickState.copyMovement && !tickState.freezeBots);
                        bool needHiRes = fastSync || desiredHz > 30;
                        bool grabActive = tickState != null && (tickState.grabBots || tickState.grabHands || tickState.grabHead || tickState.allowOthersGrab);
                        if (needHiRes && !hiResTimer)
                        {
                            try { timeBeginPeriod(1); hiResTimer = true; } catch { }
                        }
                        else if (!needHiRes && hiResTimer)
                        {
                            try { timeEndPeriod(1); } catch { }
                            hiResTimer = false;
                        }

                        double clockNow = Clock.Now;
                        if (padWheelUntil > 0 && clockNow > padWheelUntil)
                        {
                            padWheelUpDown = 0f;
                            padWheelUntil = 0;
                        }
                        if (!padRightDrag)
                        {
                            float decay = (float)Math.Exp(-14.0 * Math.Clamp(dt, 0.001f, 0.1f));
                            padMouseTurnX *= decay;
                            padMouseUpDown *= decay;
                            if (Math.Abs(padMouseTurnX) < 0.01f) padMouseTurnX = 0f;
                            if (Math.Abs(padMouseUpDown) < 0.01f) padMouseUpDown = 0f;
                        }

                        bool pollKeys = desktopWindowFocused && !desktopTextInputFocused;
                        static bool KeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
                        bool kUp = pollKeys && KeyDown(0x26);       // VK_UP
                        bool kDown = pollKeys && KeyDown(0x28);     // VK_DOWN
                        bool kLeft = pollKeys && KeyDown(0x25);     // VK_LEFT
                        bool kRight = pollKeys && KeyDown(0x27);    // VK_RIGHT
                        bool kAltUp = pollKeys && (KeyDown(0x21) || KeyDown(0xA1));   // VK_PRIOR / VK_RSHIFT
                        bool kAltDown = pollKeys && (KeyDown(0x22) || KeyDown(0xA3)); // VK_NEXT / VK_RCONTROL
                        bool kTurnL = pollKeys && KeyDown(0x51);    // Q
                        bool kTurnR = pollKeys && KeyDown(0x45);    // E

                        if (kTurnL || kTurnR)
                        {
                            float turnDir = (kTurnR ? 1f : 0f) - (kTurnL ? 1f : 0f);
                            padYawDeg = ((padYawDeg + turnDir * 110f * Math.Clamp(dt, 0.001f, 0.1f)) % 360f + 360f) % 360f;
                        }

                        ComputeKeyboardMouseJoystick(
                            kUp, kDown, kLeft, kRight, kAltUp, kAltDown, kTurnL, kTurnR,
                            padJoyX, padJoyY, padMouseTurnX, padMouseUpDown, padWheelUpDown,
                            out float deskX, out float deskY, out float deskUd, out float deskTurn);
                        liveDeskJoyX = deskX;
                        liveDeskJoyY = deskY;
                        liveDeskJoyUd = deskUd;
                        liveDeskJoyTurn = deskTurn;
                        bool deskActive = Math.Abs(deskX) > 0.05f || Math.Abs(deskY) > 0.05f ||
                                          Math.Abs(deskUd) > 0.05f || Math.Abs(deskTurn) > 0.05f;

                        if (tickState != null)
                        {
                            if (mState == null)
                            {
                                tickState.joyMoveX = deskX;
                                tickState.joyMoveY = deskY;
                                tickState.joyUpDown = deskUd;
                                tickState.joyTurnX = deskTurn;
                                tickState.joyYawDeg = padYawDeg;
                            }
                            else if (deskActive)
                            {
                                var overlay = tickState.ShallowCopy();
                                overlay.joyMoveX = deskX;
                                overlay.joyMoveY = deskY;
                                overlay.joyUpDown = deskUd;
                                overlay.joyTurnX = deskTurn;
                                overlay.joyYawDeg = ((tickState.joyYawDeg + padYawDeg) % 360f + 360f) % 360f;
                                tickState = overlay;
                            }
                        }

                        if (tickState != null)
                        {
                            if ((tickState.targetActor > 0 || !string.IsNullOrEmpty(tickState.targetName) || tickState.targetAuto) &&
                                LobbyTracker.TryResolveTarget(tickState.targetActor, tickState.targetName, tickState.targetAuto, clockNow, 0f, out _, out int resolvedTarget))
                            {
                                VoiceRelay.SetTargetPunActor(resolvedTarget);
                            }
                            else
                            {
                                int fallbackActor = tickState.targetActor > 0
                                    ? tickState.targetActor
                                    : (!tickState.targetAuto && string.IsNullOrEmpty(tickState.targetName) ? tickState.localActorNr : 0);
                                VoiceRelay.SetTargetPunActor(fallbackActor);
                            }

                            if (tickState.poseValid)
                            {
                                var livePose = new RigPose
                                {
                                    Time = clockNow,
                                    BodyPos = tickState.bodyPos,
                                    BodyRot = tickState.bodyRot,
                                    HeadRot = tickState.headRot,
                                    LHandPos = tickState.lHandPos,
                                    LHandRot = tickState.lHandRot,
                                    RHandPos = tickState.rHandPos,
                                    RHandRot = tickState.rHandRot,
                                    Forward = tickState.forward,
                                    Valid = true
                                };
                                MotionHistory.Push(clockNow, livePose);

                                if (tickState.rigRecMode == 1)
                                {
                                    if (lastRigRecMode != 1 || tickState.rigRecSeq != lastRigRecSeq)
                                        RigClipRecorder.StartRecording(clockNow, livePose);
                                    else
                                        RigClipRecorder.PushFrame(clockNow, livePose);
                                }
                                else if (tickState.rigRecMode == 2 && (lastRigRecMode != 2 || tickState.rigRecSeq != lastRigRecSeq))
                                {
                                    RigClipRecorder.StartPlayback(clockNow);
                                }
                                else if (tickState.rigRecMode == 0 && RigClipRecorder.IsRecording)
                                {
                                    RigClipRecorder.StopRecording();
                                }
                                lastRigRecMode = tickState.rigRecMode;
                                lastRigRecSeq = tickState.rigRecSeq;
                            }
                            else
                            {
                                MotionHistory.Push(clockNow, tickState.pos, tickState.forward);
                                if (tickState.rigRecMode == 2 && (lastRigRecMode != 2 || tickState.rigRecSeq != lastRigRecSeq))
                                {
                                    RigClipRecorder.StartPlayback(clockNow);
                                    lastRigRecMode = 2;
                                    lastRigRecSeq = tickState.rigRecSeq;
                                }
                                else if (tickState.rigRecMode == 0 && RigClipRecorder.IsRecording)
                                {
                                    RigClipRecorder.StopRecording();
                                    lastRigRecMode = 0;
                                }
                            }
                        }

                        var worldPos = tickState?.pos ?? Bot.DefaultStumpSpawn;
                        bool pushBotPosNow = false;
                        lock (botsLock)
                        {
                            int activeCount = bots.Count;
                            if (grabActive && activeCount > 1)
                            {
                                for (int i = 0; i < activeCount; i++)
                                {
                                    try
                                    {
                                        bots[i].ServiceNetwork();
                                    }
                                    catch (Exception ex)
                                    {
                                        int slot = bots[i].Slot;
                                        if (!lastBotErrLog.TryGetValue(slot, out double lastAt) || clockNow - lastAt >= 2.0)
                                        {
                                            lastBotErrLog[slot] = clockNow;
                                            AppendLog($"[bot {slot}] service error: {ex.GetType().Name}: {ex.Message}");
                                        }
                                    }
                                }
                            }
                            if (tickState != null)
                            {
                                grabCoordinator.Update(bots, tickState, clockNow, dt);
                                float curFloorY = grabCoordinator.GetFloorY(tickState);
                                for (int i = 0; i < activeCount; i++)
                                    bots[i].SetFloorY(curFloorY);
                            }
                            bool anyHighPosPush = false;
                            int physPushSig = 0;
                            Bot.ComputeOrbitGroupMembership(bots, tickState, out var orbRanks, out var orbCounts, out int joinedCount);
                            ApplyFastLegPoseOverlay(tickState, clockNow);
                            formationCoordinator.Update(bots, tickState, worldPos, tickState?.forward ?? new V3(0, 0, 1), clockNow, dt);
                            partyCoordinator.Update(bots, tickState, worldPos, tickState?.forward ?? new V3(0, 0, 1), clockNow, dt, requireJoined: true, emoteAudioActive: activeEmoteIndex >= 0);
                            BotMusicDj.Tick(tickState, clockNow, emoteIdx =>
                            {
                                var st = menuState ?? uiStateSnapshot;
                                if (st != null)
                                {
                                    st.emote = emoteIdx;
                                    st.emoteSeq++;
                                    menuState = st;
                                }
                            });
                            tagCoordinator.Update(bots, tickState, clockNow, dt);
                            bool bipedalPairSend = tickState != null && Bot.IsLockstepBipedalMode(tickState.mode) && !tickState.copyMovement && !tickState.freezeBots && clockNow >= nextMode124PairSendAt;
                            if (bipedalPairSend)
                            {
                                double pairInterval = 0.032;
                                if (tickState.mode == 124 && joinedCount > 0)
                                {
                                    int roomP = Math.Max(2, joinedCount + 1);
                                    for (int bi = 0; bi < activeCount; bi++)
                                    {
                                        if (bots[bi].Joined && bots[bi].CurrentRoom != null)
                                        {
                                            roomP = Math.Max(roomP, bots[bi].CurrentRoom.PlayerCount);
                                            break;
                                        }
                                    }
                                    int safeM124Hz = Math.Clamp(340 / (Math.Max(1, roomP - 1) * Math.Max(1, joinedCount)), 18, 45);
                                    pairInterval = (roomP <= 4 && joinedCount <= 2)
                                        ? 0.018
                                        : (1.0 / safeM124Hz);
                                }
                                nextMode124PairSendAt = clockNow + pairInterval;
                            }
                            for (int i = 0; i < activeCount; i++)
                            {
                                BotFormationPose? fPose = null;
                                if (formationCoordinator.TryGetPose(bots[i].Slot, out var fp)) fPose = fp;
                                else if (partyCoordinator.TryGetPose(bots[i].Slot, out var pp)) fPose = pp;
                                BotTagOverride? tOv = tagCoordinator.TryGetOverride(bots[i].Slot, out var tov) ? tov : null;
                                try
                                {
                                    bots[i].Tick(tickState, worldPos, dt, clockNow, joinedCount, orbRanks[i], orbCounts[i], fPose, tOv, forcePhaseSyncSend: bipedalPairSend);
                                }
                                catch (Exception ex)
                                {
                                    int slot = bots[i].Slot;
                                    if (!lastBotErrLog.TryGetValue(slot, out double lastAt) || clockNow - lastAt >= 2.0)
                                    {
                                        lastBotErrLog[slot] = clockNow;
                                        string topFrame = ex.StackTrace?.Split('\n')[0].Trim() ?? "";
                                        AppendLog($"[bot {slot}] tick error: {ex.GetType().Name}: {ex.Message} @ {topFrame}");
                                    }
                                }
                                if (bots[i].IsPhysicsOrSuspended || bots[i].IsWalkSimActive) anyHighPosPush = true;
                                physPushSig = unchecked(physPushSig * 31 + (bots[i].IsPhysicsOrSuspended ? (bots[i].PhysicsEpoch * 2 + 1) : 0));
                            }
                            if (tickState != null && joinedCount > 0)
                                anyHighPosPush = true;
                            bool physStateChanged = physPushSig != lastPhysPushSig;
                            if (menuStream != null && activeCount > 0 && (physStateChanged || clockNow >= nextBotPosPush))
                            {
                                lastPhysPushSig = physPushSig;
                                nextBotPosPush = clockNow + (anyHighPosPush ? 0.050 : 0.12);
                                pushBotPosNow = true;
                            }
                        }
                        VoiceClient inProcVc;
                        lock (inProcessVoiceLock) inProcVc = inProcessSlot0Voice;
                        if (inProcVc != null)
                        {
                            try { inProcVc.Tick(); } catch { }
                            if (inProcVc.Joined)
                            {
                                inProcessVoiceReconnectAttempts = 0;
                                inProcessVoiceNextReconnectAt = 0;
                            }
                            else if (inProcVc.Failed && inProcessSlot0Joined && inProcessSlot0ViewId > 0)
                            {
                                if (inProcessVoiceNextReconnectAt <= 0)
                                {
                                    inProcessVoiceReconnectAttempts++;
                                    double delay = Bot.ComputeVoiceReconnectDelay(inProcessVoiceReconnectAttempts);
                                    inProcessVoiceNextReconnectAt = clockNow + delay;
                                    AppendLog($"[inproc voice] failed ({inProcVc.Error}) — reconnecting in {delay:0.0}s...");
                                }
                                else if (clockNow >= inProcessVoiceNextReconnectAt)
                                {
                                    inProcessVoiceNextReconnectAt = 0;
                                    string vErr = inProcVc.Error ?? "";
                                    bool isAuthErr = vErr.Contains("230") || vErr.Contains("231") || vErr.Contains("32755")
                                        || vErr.Contains("CustomAuthenticationFailed", StringComparison.OrdinalIgnoreCase);
                                    StartInProcessSlot0Voice(
                                        inProcessSlot0ViewId,
                                        inProcessSlot0Room,
                                        inProcessSlot0Region,
                                        inProcessSlot0Zone,
                                        forceRefreshAuth: isAuthErr || inProcessVoiceReconnectAttempts >= 2);
                                }
                            }
                        }
                        if (pushBotPosNow)
                            PushMenuBotPosSnapshot();

                        loopDelayMs = desiredHz >= 90 ? 4 : ((fastSync || desiredHz >= 45) ? 8 : (desiredHz >= 25 ? 10 : 16));
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        double errNow = Clock.Now;
                        if (errNow - lastLoopErrLog >= 2.0)
                        {
                            lastLoopErrLog = errNow;
                            string topFrame = ex.StackTrace?.Split('\n')[0].Trim() ?? "";
                            AppendLog($"[tick] error: {ex.GetType().Name}: {ex.Message} @ {topFrame}");
                        }
                    }

                    try { await Task.Delay(loopDelayMs, ct); } catch { break; }
                }
            }
            finally
            {
                if (hiResTimer)
                {
                    try { timeEndPeriod(1); } catch { }
                }
            }
        }, ct);
    }

    private float[] ComputeUiBotDelays(int count)
    {
        count = Math.Max(1, count);
        float baseDelay = numCopyDelay != null ? (float)numCopyDelay.Value : 0.0f;
        float step = numCopyStep != null ? (float)numCopyStep.Value : 0.25f;
        bool stagger = chkCopyStagger != null && chkCopyStagger.Checked;

        float effStep = step;
        if (stagger && count > 1 && baseDelay < 2.0f && baseDelay + (count - 1) * step > 2.0f)
            effStep = (2.0f - baseDelay) / (count - 1);

        var delays = new float[count];
        for (int i = 0; i < count; i++)
        {
            if (customBotDelays.TryGetValue(i, out float custom))
                delays[i] = Math.Clamp(custom, 0.00f, 2.00f);
            else if (stagger)
                delays[i] = Math.Clamp(baseDelay + i * effStep, 0.00f, 2.00f);
            else
                delays[i] = Math.Clamp(baseDelay, 0.00f, 2.00f);
        }
        return delays;
    }

    private void RefreshDelayControls()
    {
        if (cmbDelayBot == null || numBotCustomDelay == null || lblBotDelaySummary == null || numBotCount == null)
            return;

        int count = Math.Max(1, (int)numBotCount.Value);
        float[] delays = ComputeUiBotDelays(count);

        suppressDelayUiEvents = true;
        try
        {
            int prevIdx = cmbDelayBot.SelectedIndex;
            if (cmbDelayBot.Items.Count != count)
            {
                cmbDelayBot.BeginUpdate();
                cmbDelayBot.Items.Clear();
                for (int i = 0; i < count; i++)
                    cmbDelayBot.Items.Add($"Bot {i}");
                cmbDelayBot.SelectedIndex = (prevIdx >= 0 && prevIdx < count) ? prevIdx : 0;
                cmbDelayBot.EndUpdate();
            }
            else if (cmbDelayBot.SelectedIndex < 0 && count > 0)
            {
                cmbDelayBot.SelectedIndex = 0;
            }

            int sel = Math.Clamp(cmbDelayBot.SelectedIndex, 0, delays.Length - 1);
            decimal selVal = (decimal)Math.Round(delays[sel], 2);
            numBotCustomDelay.Value = Math.Clamp(selVal, numBotCustomDelay.Minimum, numBotCustomDelay.Maximum);
        }
        finally
        {
            suppressDelayUiEvents = false;
        }

        var sb = new StringBuilder("Mirrors body, head, arms, hands & fingers | ");
        int shown = Math.Min(count, 8);
        for (int i = 0; i < shown; i++)
        {
            if (i > 0) sb.Append("  ");
            string mark = customBotDelays.ContainsKey(i) ? "*" : "";
            sb.Append($"Bot{i}: {delays[i]:0.00}s{mark}");
        }
        if (count > shown) sb.Append($"  (+{count - shown} more)");
        lblBotDelaySummary.Text = sb.ToString();
    }

    private void SyncUiStateSnapshot()
    {
        if (cmbMode != null && numOrbitYOffset != null && chkCopyStagger != null)
            uiStateSnapshot = CaptureUiBotState();
    }

    private BotState CaptureUiBotState()
    {
        string region = cmbRegion.SelectedItem?.ToString() ?? "us";
        if (region == "Auto") region = "us";

        var targetItem = cmbTargetPlayer?.SelectedItem as TargetPlayerItem;
        int targetActor = targetItem?.ActorNumber ?? 0;
        bool targetAuto = targetItem?.IsAuto ?? false;
        int botCnt = Math.Max(1, (int)numBotCount.Value);
        bool copyOn = chkCopyMovement != null && chkCopyMovement.Checked;
        float[] delays = ComputeUiBotDelays(botCnt);
        bool zeroDelayCopy = false;
        if (copyOn)
        {
            for (int i = 0; i < delays.Length; i++)
            {
                if (delays[i] <= 0.01f) { zeroDelayCopy = true; break; }
            }
        }
        int baseHz = numUpdateRateHz != null ? Math.Clamp((int)numUpdateRateHz.Value, 5, Bot.MaxSerializationRateHz) : 60;
        int bodyModeIdx = cmbBodyPose != null ? Math.Max(0, cmbBodyPose.SelectedIndex) : 0;
        int headModeIdx = cmbHeadPose != null ? Math.Max(0, cmbHeadPose.SelectedIndex) : 0;
        int rigPoseIdx = cmbRigPose != null ? Math.Max(0, cmbRigPose.SelectedIndex) : 0;
        int gestureIdx = cmbHandGesture != null ? Math.Max(0, cmbHandGesture.SelectedIndex) : 0;
        int owlIdx = cmbOwlStare != null ? Math.Max(0, cmbOwlStare.SelectedIndex) : 0;
        int rigFxIdx = cmbRigFx != null ? Math.Max(0, cmbRigFx.SelectedIndex) : 0;
        int colorModeIdx = cmbColorMode != null ? Math.Max(0, cmbColorMode.SelectedIndex) : 0;
        bool grabOn = (chkGrabBots != null && chkGrabBots.Checked) || (chkGrabHands != null && chkGrabHands.Checked);
        bool highRatePose = grabOn || bodyModeIdx >= 6 || headModeIdx >= 1 || rigPoseIdx >= 2;

        BotSlotOverride[] ovCopy = null;
        if (slotOverrides.Count > 0)
        {
            ovCopy = new BotSlotOverride[botCnt];
            for (int i = 0; i < botCnt; i++)
            {
                if (slotOverrides.TryGetValue(i, out var src) && src != null && src.enabled)
                {
                    ovCopy[i] = new BotSlotOverride
                    {
                        enabled = true,
                        action = src.action,
                        useGlobalTarget = src.useGlobalTarget,
                        targetActor = src.targetActor,
                        targetName = src.targetName,
                        targetAuto = src.targetAuto,
                        orbitRadius = src.orbitRadius,
                        orbitSpeed = src.orbitSpeed,
                        orbitYOffset = src.orbitYOffset,
                        copyDelaySeconds = src.copyDelaySeconds,
                        emote = src.emote,
                        emoteSeq = src.emoteSeq,
                        emoteSpeed = src.emoteSpeed,
                        spin = src.spin,
                        spinSpeed = src.spinSpeed,
                        tpSeq = src.tpSeq,
                        rigPosePreset = src.rigPosePreset,
                        handGesture = src.handGesture
                    };
                }
            }
        }

        return new BotState
        {
            room = txtRoom.Text.Trim(),
            regionName = region,
            zoneName = cmbZone.SelectedItem?.ToString() ?? "forest",
            nickname = txtNickname.Text,
            botCount = botCnt,
            mode = ModeIdFromComboIndex(cmbMode.SelectedIndex),
            aiListenEnabled = (chkAiEnabled?.Checked ?? true) && (chkAiListenLobby?.Checked ?? true),
            aiListenMode = cmbAiListenMode != null ? Math.Max(0, cmbAiListenMode.SelectedIndex) : AiBotBrain.Config.ListenMode,
            aiAllowedSpeakers = txtAiAllowedPeople?.Text ?? AiBotBrain.GetAllowedSpeakersCsv(),
            aiHandShapeMode = cmbAiHandShape != null ? Math.Max(0, cmbAiHandShape.SelectedIndex) : 0,
            aiConvoMode = cmbAiConvoMode != null ? Math.Max(0, cmbAiConvoMode.SelectedIndex) : 0,
            aiConvoTopic = cmbAiConvoTopic != null ? Math.Max(0, cmbAiConvoTopic.SelectedIndex) : 0,
            skyShapeMode = cmbSkyShape != null ? Math.Max(0, cmbSkyShape.SelectedIndex) : 0,
            tourStopIndex = uiTourStopIdx,
            voiceFilter = cmbVoiceFilter != null ? Math.Max(0, cmbVoiceFilter.SelectedIndex) : MicPipeline.VoiceFilterMode,
            bridgeSlope = desktopBridgeSlope,
            bipedalGait = desktopBipedalGait,
            customFormationOffsets = desktopCustomOffsets,
            joinOnly = chkJoinOnly.Checked,
            radius = numOrbitRadius != null ? (int)numOrbitRadius.Value : 3,
            orbitSpeed = numOrbitSpeed != null ? (int)numOrbitSpeed.Value : 6,
            orbitYOffset = numOrbitYOffset != null ? (float)numOrbitYOffset.Value : 0f,
            orbitStyle = cmbOrbitStyle != null ? Math.Max(0, cmbOrbitStyle.SelectedIndex) : 0,
            formationControlMode = cmbFormationControl != null ? Math.Max(0, cmbFormationControl.SelectedIndex) : 0,
            tpSeq = uiTpSeq,
            walkSpeed = numWalkSpeed != null ? (int)numWalkSpeed.Value : 8,
            serializationRate = zeroDelayCopy
                ? Math.Clamp(Math.Max(30, baseHz), 5, Bot.MaxSerializationRateHz)
                : ((copyOn || highRatePose || cmbMode.SelectedIndex == 1 || cmbMode.SelectedIndex == 2 || cmbMode.SelectedIndex >= 4)
                    ? Math.Clamp(Math.Max(20, baseHz), 5, Bot.MaxSerializationRateHz)
                    : Math.Clamp(baseHz, 5, Bot.MaxSerializationRateHz)),
            spin = chkGlobalSpin != null && chkGlobalSpin.Checked,
            spinSpeed = numGlobalSpinSpeed != null ? (int)numGlobalSpinSpeed.Value : 3,
            hqMic = chkHqMic != null && chkHqMic.Checked,
            statsMode = 0,
            myFps = 90,
            myTargetFps = 90,
            pos = Bot.DefaultStumpSpawn,
            bodyPos = Bot.DefaultStumpSpawn,
            forward = new V3(0, 0, 1),
            colorMode = colorModeIdx >= 4 ? colorModeIdx + 1 : colorModeIdx,
            colorR = colorModeIdx == 1 ? customColorR : Bot.DefaultBotColor.x,
            colorG = colorModeIdx == 1 ? customColorG : Bot.DefaultBotColor.y,
            colorB = colorModeIdx == 1 ? customColorB : Bot.DefaultBotColor.z,
            refreshSeq = uiRefreshSeq,
            colorRpcIndex = -1,
            config = Auth.Config,
            targetActor = targetActor,
            targetAuto = targetAuto,
            copyMovement = copyOn,
            copyDelaySeconds = numCopyDelay != null ? (float)numCopyDelay.Value : 0.0f,
            copyStepSeconds = numCopyStep != null ? (float)numCopyStep.Value : 0.25f,
            copyStagger = chkCopyStagger != null && chkCopyStagger.Checked,
            botCopyDelays = delays,
            emote = activeEmoteIndex,
            emoteSeq = activeEmoteSeq,
            emoteSpeed = numEmoteSpeed != null ? (float)numEmoteSpeed.Value : 1f,
            emoteAudio = chkEmoteAudio == null || chkEmoteAudio.Checked,
            emoteVolume = numEmoteVolume != null ? (int)numEmoteVolume.Value / 10 : 5,
            visualizer = (chkVisualizer != null && chkVisualizer.Checked) ? 1 : 0,
            visualizerStrength = numVisualizerStrength != null ? (int)numVisualizerStrength.Value : 6,
            slotOverrides = ovCopy,
            freezeBots = chkFreezeBots != null && chkFreezeBots.Checked,
            grabBots = chkGrabBots != null && chkGrabBots.Checked,
            grabHands = chkGrabHands == null || chkGrabHands.Checked,
            grabHead = chkGrabHead == null || chkGrabHead.Checked,
            allowOthersGrab = chkAllowOthersGrab == null || chkAllowOthersGrab.Checked,
            tagAll = chkTagAll != null && chkTagAll.Checked,
            tagAura = chkTagAura != null && chkTagAura.Checked,
            tagAuraRadius = numTagAuraRadius != null ? (float)numTagAuraRadius.Value : 4.5f,
            tagTarget = chkTagTarget != null && chkTagTarget.Checked,
            flickTag = chkFlickTag != null && chkFlickTag.Checked,
            autoInfectBots = chkAutoInfectBots != null && chkAutoInfectBots.Checked,
            tagNeverMe = chkTagNeverMe == null || chkTagNeverMe.Checked,
            throwPhysics = chkThrowPhysics == null || chkThrowPhysics.Checked,
            throwStrength = numThrowStrength != null ? (float)numThrowStrength.Value : 1.5f,
            gravityEnabled = chkGravity == null || chkGravity.Checked,
            gravityScale = numGravityScale != null ? (float)numGravityScale.Value : 1.0f,
            autoFloorY = chkAutoFloorY == null || chkAutoFloorY.Checked,
            floorY = numFloorY != null ? (float)numFloorY.Value : 11.9f,
            bodyPoseMode = bodyModeIdx,
            bodyPitch = numBodyPitch != null ? (float)numBodyPitch.Value : 0f,
            bodyYaw = numBodyYaw != null ? (float)numBodyYaw.Value : 0f,
            bodyRoll = numBodyRoll != null ? (float)numBodyRoll.Value : 0f,
            bodySpinSpeed = numBodySpinSpeed != null ? (int)numBodySpinSpeed.Value : 6,
            headPoseMode = headModeIdx,
            headPitch = numHeadPitch != null ? (float)numHeadPitch.Value : 0f,
            headYaw = numHeadYaw != null ? (float)numHeadYaw.Value : 0f,
            headRoll = numHeadRoll != null ? (float)numHeadRoll.Value : 0f,
            headSpinSpeed = numHeadSpinSpeed != null ? (int)numHeadSpinSpeed.Value : 10,
            poseResetSeq = uiPoseResetSeq,
            rigPosePreset = rigPoseIdx,
            handGesture = gestureIdx,
            owlStareMode = owlIdx,
            rigFxMode = rigFxIdx,
            flipSeq = uiFlipSeq,
            flipStyle = cmbFlipStyle != null ? Math.Max(0, cmbFlipStyle.SelectedIndex) : 0,
            rigRecMode = uiRigRecMode,
            rigRecSeq = uiRigRecSeq,
            rigRecStagger = chkRigRecStagger != null && chkRigRecStagger.Checked,
            copyTargetName = chkCopyTargetName != null && chkCopyTargetName.Checked,
            rainbowSpeed = numRainbowSpeed != null ? (float)numRainbowSpeed.Value : 1.0f,
            joyMoveX = liveDeskJoyX,
            joyMoveY = liveDeskJoyY,
            joyUpDown = liveDeskJoyUd,
            joyTurnX = liveDeskJoyTurn,
            joyYawDeg = padYawDeg
        };
    }

    private void UpdatePadFromPoint(Point pt)
    {
        if (pnlJoyPad == null) return;
        float w = Math.Max(1f, pnlJoyPad.ClientSize.Width);
        float h = Math.Max(1f, pnlJoyPad.ClientSize.Height);
        float nx = ((pt.X / w) * 2f - 1f);
        float ny = -((pt.Y / h) * 2f - 1f);
        float m = (float)Math.Sqrt(nx * nx + ny * ny);
        if (m > 1f) { nx /= m; ny /= m; }
        padJoyX = Math.Clamp(nx, -1f, 1f);
        padJoyY = Math.Clamp(ny, -1f, 1f);
        pnlJoyPad.Invalidate();
    }

    private void UpdateDesktopJoyUi()
    {
        if (pnlJoyPad == null || lblJoyReadout == null || IsDisposed) return;
        pnlJoyPad.Invalidate();
        bool active = Math.Abs(liveDeskJoyX) > 0.05f || Math.Abs(liveDeskJoyY) > 0.05f ||
                      Math.Abs(liveDeskJoyUd) > 0.05f || Math.Abs(liveDeskJoyTurn) > 0.05f;
        lblJoyReadout.Text = active
            ? $"Stick: ({liveDeskJoyX:+0.00;-0.00;0.00}, {liveDeskJoyY:+0.00;-0.00;0.00})  Height: {liveDeskJoyUd:+0.00;-0.00;0.00}  Turn: {liveDeskJoyTurn:+0.00;-0.00;0.00}  Yaw: {padYawDeg:0}°"
            : $"Arrows: Move | PgUp/PgDn or Wheel: Height | Q/E or RMB+Drag: Turn | LMB Pad: Analog (Yaw {padYawDeg:0}°)";
    }

    private async Task SpawnBotsStandaloneAsync()
    {
        if (spawning) return;

        ApplyConfigFromUi();
        uiStateSnapshot = CaptureUiBotState();
        if (!ValidateGameConfig(out string missingMsg))
        {
            MessageBox.Show(this,
                $"Cannot spawn bots into a room yet — missing game config:\n{missingMsg}\n\nFill in the Config tab (or load config.json, or connect to the Game Menu).",
                "Missing Game Config", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (accounts.Count == 0)
        {
            MessageBox.Show(this, "Sign in to at least one Steam account first.", "No Accounts", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string room = txtRoom.Text.Trim();
        txtRoom.Text = room;
        string reg = cmbRegion.SelectedItem?.ToString() ?? "us";
        if (reg == "Auto") reg = "us";
        string zone = cmbZone.SelectedItem?.ToString() ?? "forest";
        string nick = txtNickname.Text;
        int desired = Math.Min(Math.Max(1, (int)numBotCount.Value), accounts.Count);
        bool joinOnly = chkJoinOnly.Checked;

        await SpawnPassAsync(room, reg, zone, desired, nick, joinOnly);
    }

    private async Task SpawnPassAsync(string room, string reg, string zone, int desired, string nickTemplate, bool joinOnly)
    {
        spawning = true;
        lock (botsLock)
        {
            foreach (var b in bots) { try { b.Leave(); } catch { } }
            bots.Clear();
            botAccountMap.Clear();
        }

        AppendLog($"[spawn] room=\"{room}\" region={reg} zone={zone} count={desired}{(joinOnly ? " [join-only]" : "")}");

        var tasks = new List<Task>();
        for (int i = 0; i < desired; i++)
        {
            int slot = i;
            var account = accounts[slot % accounts.Count];
            tasks.Add(Task.Run(() => SpawnOneAsync(slot, account, room, reg, zone, nickTemplate, joinOnly)));
        }

        try { await Task.WhenAll(tasks); } catch { }
        spawning = false;
    }

    private async Task SpawnOneAsync(int slot, BotAccount account, string room, string reg, string zone, string nickTemplate, bool joinOnly)
    {
        const int maxAttempts = 3;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                if (attempt == 1 && slot > 0)
                    await Task.Delay(slot * 400);
                else if (attempt > 1)
                {
                    double delaySec = 0.25;
                    AppendLog($"[{account.Username}] bot {slot} retrying spawn in {delaySec:0.00}s (attempt {attempt}/{maxAttempts})...");
                    await Task.Delay(TimeSpan.FromSeconds(delaySec));
                }

                SteamSession existingSteam;
                lock (sessionsLock)
                    liveSessions.TryGetValue(account.Username, out existingSteam);

                AuthBundle bundle;
                if (existingSteam != null && existingSteam.IsSignedIn)
                {
                    bundle = await AuthCache.Get(account, existingSteam, m => AppendLog($"[{account.Username}] {m}"));
                }
                else
                {
                    var signInLock = steamSignInLocks.GetOrAdd(account.Username, _ => new SemaphoreSlim(1, 1));
                    await signInLock.WaitAsync();
                    try
                    {
                        lock (sessionsLock)
                            liveSessions.TryGetValue(account.Username, out existingSteam);
                        if (existingSteam != null && !existingSteam.IsSignedIn)
                            existingSteam = null;
                        bundle = await AuthCache.Get(account, existingSteam, m => AppendLog($"[{account.Username}] {m}"));
                        if (bundle.Steam != null && bundle.Steam.IsSignedIn)
                        {
                            lock (sessionsLock)
                            {
                                liveSessions[account.Username] = bundle.Steam;
                                accountStatusNotes.Remove(account.Username);
                            }
                        }
                    }
                    finally
                    {
                        signInLock.Release();
                    }
                }
                if (bundle.Steam != null && bundle.Steam.IsSignedIn)
                {
                    lock (sessionsLock)
                    {
                        liveSessions[account.Username] = bundle.Steam;
                        accountStatusNotes.Remove(account.Username);
                    }
                    RefreshAccountsUi();
                }

                string expandedNick = Program.ExpandNick(nickTemplate, slot);
                if (slot == 0 && menuStream != null && menuState != null && menuState.mode == 120)
                {
                    string punVer = Auth.EnsurePunVersion(Auth.Config.photonAppVersion);
                    string authVer = Auth.StripPunVersion(!string.IsNullOrEmpty(Auth.Config.photonAuthAppVersion)
                        ? Auth.Config.photonAuthAppVersion
                        : Auth.Config.photonAppVersion);
                    string nonce = await bundle.NewNonce();
                    int colorRpc = menuState != null ? menuState.colorRpcIndex : -1;
                    var payload = new
                    {
                        t = "local_bot_spawn",
                        lbNick = Bot.SanitizeGorillaTagNickname(expandedNick),
                        lbRoom = room ?? "",
                        lbRegion = reg ?? "us",
                        lbZone = string.IsNullOrEmpty(zone) ? "forest" : zone,
                        lbAppId = Auth.Config.photonAppId ?? "",
                        lbPunVer = punVer ?? "",
                        lbAuthVer = authVer ?? "",
                        lbTitleId = Auth.Config.playfabTitleId ?? "",
                        lbTicket = bundle.SessionTicket ?? "",
                        lbNonce = nonce ?? "",
                        lbMsToken = bundle.MothershipToken ?? "",
                        lbMsEnvId = Auth.Config.mothershipEnvId ?? "",
                        lbMsDepId = Auth.Config.mothershipDeploymentId ?? "",
                        lbColorRpc = colorRpc,
                        lbR = menuState != null && menuState.hasMyColor ? menuState.myColorR : 1f,
                        lbG = menuState != null && menuState.hasMyColor ? menuState.myColorG : 1f,
                        lbB = menuState != null && menuState.hasMyColor ? menuState.myColorB : 0f
                    };
                    inProcessSlot0Active = true;
                    inProcessSlot0Joined = false;
                    inProcessSlot0Spawning = false;
                    inProcessSlot0Actor = 0;
                    inProcessSlot0ViewId = 0;
                    inProcessSlot0Room = room ?? "";
                    inProcessSlot0Nick = Bot.SanitizeGorillaTagNickname(expandedNick);
                    inProcessSlot0Account = account.Username;
                    inProcessSlot0Bundle = bundle;
                    inProcessSlot0Region = string.IsNullOrWhiteSpace(reg) ? "us" : reg;
                    inProcessSlot0Zone = string.IsNullOrEmpty(zone) ? "forest" : zone;
                    if (!string.Equals(inProcessAuthRefreshRoom, room ?? "", StringComparison.OrdinalIgnoreCase))
                    {
                        inProcessAuthRefreshRoom = room ?? "";
                        inProcessAuthRefreshCount = 0;
                    }
                    SendMenuJson(JsonSerializer.Serialize(payload));
                    AppendLog($"[{account.Username}] bot 0 handed off IN-PROCESS to Gorilla Tag for \"{room}\" ({reg}) — zero IPC delay!");
                    PushMenuStatusSnapshot();
                    return;
                }

                var bot = new Bot();
                Func<Task<AuthBundle>> refreshAuth = () =>
                {
                    SteamSession live;
                    lock (sessionsLock)
                        liveSessions.TryGetValue(account.Username, out live);
                    if (live != null && !live.IsSignedIn) live = null;
                    return AuthCache.RefreshGameAuth(account, live, m => AppendLog($"[{account.Username}] {m}"));
                };
                await bot.Begin(bundle, slot, expandedNick, room, reg, zone, joinOnly, refreshAuth);
                lock (botsLock)
                {
                    bots.Add(bot);
                    botAccountMap[slot] = account.Username;
                }
                AppendLog($"[{account.Username}] bot {slot} connecting to \"{room}\" as \"{expandedNick}\"");
                return;
            }
            catch (Exception ex)
            {
                AppendLog($"[{account.Username}] bot {slot} failed (attempt {attempt}/{maxAttempts}): {ex.Message}");
                SteamSession liveCheck;
                lock (sessionsLock)
                    liveSessions.TryGetValue(account.Username, out liveCheck);
                if (liveCheck == null || !liveCheck.IsSignedIn)
                    AuthCache.Invalidate(account.Username);
                if (attempt >= maxAttempts)
                    return;
            }
        }
    }

    private void StartInProcessSlot0Voice(int rigViewId, string room, string region, string zone, bool forceRefreshAuth = false)
    {
        StopInProcessSlot0Voice();
        var bundle = inProcessSlot0Bundle;
        if (rigViewId <= 0 || string.IsNullOrWhiteSpace(room) || (bundle == null && accounts.Count == 0))
            return;
        string useRegion = string.IsNullOrWhiteSpace(region) ? "us" : region.Trim().ToLowerInvariant();
        string useZone = string.IsNullOrWhiteSpace(zone) ? "forest" : zone.Trim().ToLowerInvariant();
        var vc = new VoiceClient(rigViewId, room, useRegion, useZone) { BotSlot = 0 };
        lock (inProcessVoiceLock)
            inProcessSlot0Voice = vc;
        AppendLog($"[inproc voice] connecting ({useRegion}) for {room}_voice_ (view={rigViewId}{(forceRefreshAuth ? ", refreshing auth" : "")})");
        _ = Task.Run(async () =>
        {
            try
            {
                var useBundle = bundle;
                if (forceRefreshAuth || useBundle == null)
                {
                    BotAccount acc = accounts.FirstOrDefault(a =>
                        !string.IsNullOrEmpty(inProcessSlot0Account) &&
                        string.Equals(a.Username, inProcessSlot0Account, StringComparison.OrdinalIgnoreCase))
                        ?? (accounts.Count > 0 ? accounts[0] : null);
                    if (acc != null)
                    {
                        SteamSession live;
                        lock (sessionsLock)
                            liveSessions.TryGetValue(acc.Username, out live);
                        if (live != null && !live.IsSignedIn) live = null;
                        useBundle = await AuthCache.RefreshGameAuth(acc, live, m => AppendLog($"[inproc voice] {m}"));
                        if (useBundle != null)
                            inProcessSlot0Bundle = useBundle;
                    }
                }
                if (useBundle == null)
                {
                    vc.Failed = true;
                    vc.Error = "voice start: no auth bundle";
                    return;
                }
                await vc.Connect(useBundle);
            }
            catch (Exception ex)
            {
                vc.Failed = true;
                vc.Error = "voice start: " + ex.Message;
                AppendLog($"[inproc voice] error: {ex.Message}");
            }
        });
    }

    private void StopInProcessSlot0Voice()
    {
        VoiceClient vc;
        lock (inProcessVoiceLock)
        {
            vc = inProcessSlot0Voice;
            inProcessSlot0Voice = null;
        }
        inProcessVoiceNextReconnectAt = 0;
        inProcessVoiceReconnectAttempts = 0;
        if (vc != null)
        {
            MicPipeline.Unsubscribe(vc);
            try { vc.Leave(); } catch { }
        }
    }

    private void StopInProcessSlot0()
    {
        StopInProcessSlot0Voice();
        if (!inProcessSlot0Active && !inProcessSlot0Joined) return;
        inProcessSlot0Active = false;
        inProcessSlot0Joined = false;
        inProcessSlot0Spawning = false;
        inProcessSlot0Actor = 0;
        inProcessSlot0ViewId = 0;
        inProcessSlot0Room = "";
        SendMenuJson("{\"t\":\"local_bot_stop\"}");
    }

    private void DisconnectAllBots()
    {
        StopInProcessSlot0();
        AiConversationManager.Reset();
        activeEmoteIndex = -1;
        activeEmoteSeq++;
        EmoteAudioPlayer.Stop();
        SoundboardLibrary.StopAll();
        WindowsMicCapture.Stop();
        if (chkCopyDefaultMic != null && chkCopyDefaultMic.Checked)
        {
            suppressDefaultMicEvent = true;
            chkCopyDefaultMic.Checked = false;
            suppressDefaultMicEvent = false;
        }
        MicPipeline.CopyDefaultMic = false;
        lock (botsLock)
        {
            foreach (var b in bots) { try { b.Leave(); } catch { } }
            bots.Clear();
            botAccountMap.Clear();
        }
        LobbyTracker.Clear();
        VoiceRelay.Clear();
        MicPipeline.Clear();
        grabCoordinator.Clear();
        formationCoordinator.Reset();
        partyCoordinator.Reset();
        tagCoordinator.Reset();
        AppendLog("[bots] disconnected all bots.");
        RefreshTargetPlayersList(force: true);
        RefreshBotsList();
    }

    private void OnCopyDefaultMicToggled()
    {
        if (suppressDefaultMicEvent || chkCopyDefaultMic == null) return;
        if (chkCopyDefaultMic.Checked)
        {
            if (WindowsMicCapture.Start(out string err))
            {
                MicPipeline.CopyDefaultMic = true;
                MicPipeline.AnnounceAll();
                AppendLog("[voice] copy default Windows mic: ON");
            }
            else
            {
                MicPipeline.CopyDefaultMic = false;
                suppressDefaultMicEvent = true;
                chkCopyDefaultMic.Checked = false;
                suppressDefaultMicEvent = false;
                AppendLog($"[mic] could not start default mic: {err}");
                MessageBox.Show(this, $"Could not open default Windows microphone:\n{err}", "Microphone", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        else
        {
            MicPipeline.CopyDefaultMic = false;
            if (!AiBotBrain.ShouldListenOwnMic)
                WindowsMicCapture.Stop();
            AppendLog("[voice] copy default Windows mic: OFF");
        }
    }

    private void RefreshBotsList()
    {
        if (lvBots == null || lvBots.IsDisposed) return;

        var snapshot = new List<(string slot, string account, string nick, string room, string status, string task, int slotNum)>();
        lock (botsLock)
        {
            foreach (var b in bots)
            {
                string acc = botAccountMap.TryGetValue(b.Slot, out var u) ? u : "-";
                string status = b.Failed
                    ? $"Failed: {b.Error}"
                    : (b.Reconnecting ? $"Reconnecting ({b.Error})" : (b.Joined ? "Joined" : "Connecting..."));
                snapshot.Add((b.Slot.ToString(), acc, b.Nickname ?? "", b.Room ?? "", status, DescribeSlotTask(b.Slot), b.Slot));
            }
        }
        snapshot.Sort((a, b) => a.slotNum.CompareTo(b.slotNum));

        bool changed = lvBots.Items.Count != snapshot.Count;
        if (!changed)
        {
            for (int i = 0; i < snapshot.Count; i++)
            {
                var row = lvBots.Items[i];
                var s = snapshot[i];
                if (row.SubItems.Count < 6 ||
                    row.SubItems[0].Text != s.slot ||
                    row.SubItems[1].Text != s.account ||
                    row.SubItems[2].Text != s.nick ||
                    row.SubItems[3].Text != s.room ||
                    row.SubItems[4].Text != s.status ||
                    row.SubItems[5].Text != s.task)
                {
                    changed = true;
                    break;
                }
            }
        }
        if (!changed) return;

        lvBots.BeginUpdate();
        try
        {
            while (lvBots.Items.Count > snapshot.Count)
                lvBots.Items.RemoveAt(lvBots.Items.Count - 1);

            for (int i = 0; i < snapshot.Count; i++)
            {
                var s = snapshot[i];
                if (i >= lvBots.Items.Count)
                {
                    lvBots.Items.Add(new ListViewItem(new[] { s.slot, s.account, s.nick, s.room, s.status, s.task }));
                }
                else
                {
                    var row = lvBots.Items[i];
                    while (row.SubItems.Count < 6) row.SubItems.Add("");
                    if (row.SubItems[0].Text != s.slot) row.SubItems[0].Text = s.slot;
                    if (row.SubItems[1].Text != s.account) row.SubItems[1].Text = s.account;
                    if (row.SubItems[2].Text != s.nick) row.SubItems[2].Text = s.nick;
                    if (row.SubItems[3].Text != s.room) row.SubItems[3].Text = s.room;
                    if (row.SubItems[4].Text != s.status) row.SubItems[4].Text = s.status;
                    if (row.SubItems[5].Text != s.task) row.SubItems[5].Text = s.task;
                }
            }
        }
        finally
        {
            lvBots.EndUpdate();
        }
    }

    // ─── Game Menu Bridge (TCP) ─────────────────────────────────────────

    private void StartMenuAutoLinkLoop()
    {
        try { autoLinkCts?.Cancel(); } catch { }
        autoLinkCts?.Dispose();
        autoLinkCts = new CancellationTokenSource();
        var ct = autoLinkCts.Token;

        _ = Task.Run(async () =>
        {
            try { await Task.Delay(150, ct); } catch { return; }
            while (!ct.IsCancellationRequested && !IsDisposed)
            {
                try
                {
                    bool wantAuto = false;
                    int port = defaultPort;
                    if (IsHandleCreated && !IsDisposed)
                    {
                        Invoke(() =>
                        {
                            wantAuto = chkAutoLinkMenu != null && chkAutoLinkMenu.Checked;
                            if (txtMenuPort != null && int.TryParse(txtMenuPort.Text.Trim(), out int p) && p > 0 && p <= 65535)
                                port = p;
                        });
                    }
                    if (wantAuto && menuTcp == null && !menuConnecting)
                    {
                        await ConnectToMenuBridgeAsync(port, quiet: true, ct);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch { }

                try { await Task.Delay(500, ct); } catch { break; }
            }
        }, ct);
    }

    private async Task ToggleMenuConnectionAsync()
    {
        if (menuTcp != null)
        {
            if (chkAutoLinkMenu != null) chkAutoLinkMenu.Checked = false;
            DisconnectMenuBridge();
            return;
        }

        if (!int.TryParse(txtMenuPort.Text.Trim(), out int port) || port <= 0 || port > 65535)
        {
            lblMenuStatus.Text = "Invalid port number";
            return;
        }

        await ConnectToMenuBridgeAsync(port, quiet: false, CancellationToken.None);
    }

    private async Task ConnectToMenuBridgeAsync(int port, bool quiet, CancellationToken ct)
    {
        if (menuTcp != null || menuConnecting) return;
        menuConnecting = true;

        void SetConnectingUi()
        {
            if (!quiet && IsHandleCreated && !IsDisposed)
            {
                btnMenuConnect.Enabled = false;
                lblMenuStatus.ForeColor = FgMuted;
                lblMenuStatus.Text = $"Connecting :{port}...";
            }
        }
        if (InvokeRequired && IsHandleCreated && !IsDisposed) BeginInvoke(SetConnectingUi);
        else SetConnectingUi();

        TcpClient tcp = null;
        try
        {
            tcp = new TcpClient { NoDelay = true, SendTimeout = 250 };
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(quiet ? 450 : 2500);
            await tcp.ConnectAsync("127.0.0.1", port, timeoutCts.Token);

            menuTcp = tcp;
            menuStream = tcp.GetStream();
            menuCts = new CancellationTokenSource();

            void SetConnectedUi()
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    btnMenuConnect.Enabled = true;
                    btnMenuConnect.Text = "Disconnect Menu";
                    btnMenuConnect.BackColor = AccentRed;
                    lblMenuStatus.ForeColor = Color.FromArgb(110, 235, 155);
                    lblMenuStatus.Text = $"Linked 127.0.0.1:{port}";
                }
            }
            if (InvokeRequired && IsHandleCreated && !IsDisposed) BeginInvoke(SetConnectedUi);
            else SetConnectedUi();

            AppendLog($"[menu] linked to in-game menu on 127.0.0.1:{port}");
            PushRecentLogsToMenu();
            PushMenuStatusSnapshot();
            _ = Task.Run(() =>
            {
                SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
                SendMenuJson(FortniteEmoteCatalog.BuildMenuCatalogJson());
            });
            _ = Task.Run(() => MenuReadLoopAsync(tcp, menuStream, menuCts.Token));
        }
        catch (Exception ex)
        {
            try { tcp?.Close(); } catch { }
            void SetFailedUi()
            {
                if (!quiet && IsHandleCreated && !IsDisposed)
                {
                    btnMenuConnect.Enabled = true;
                    lblMenuStatus.ForeColor = Color.FromArgb(245, 130, 130);
                    lblMenuStatus.Text = $"Connect failed: {ex.Message}";
                }
            }
            if (InvokeRequired && IsHandleCreated && !IsDisposed) BeginInvoke(SetFailedUi);
            else SetFailedUi();

            if (!quiet)
                AppendLog($"[menu] connect failed: {ex.Message}");
        }
        finally
        {
            menuConnecting = false;
        }
    }

    private void SendMenuJson(string jsonLine)
    {
        var stream = menuStream;
        if (stream == null || string.IsNullOrEmpty(jsonLine)) return;
        byte[] data = Encoding.UTF8.GetBytes(jsonLine.EndsWith('\n') ? jsonLine : jsonLine + "\n");
        lock (menuWriteLock)
        {
            try
            {
                if (menuTcp != null && menuTcp.Connected)
                    stream.Write(data, 0, data.Length);
            }
            catch { }
        }
    }

    private void PushRecentLogsToMenu()
    {
        if (menuStream == null || IsDisposed || !IsHandleCreated) return;
        try
        {
            string[] tail = null;
            if (InvokeRequired)
            {
                Invoke(() =>
                {
                    var lines = rtbLog.Lines;
                    int take = Math.Min(16, lines.Length);
                    tail = new string[take];
                    for (int i = 0; i < take; i++)
                        tail[i] = lines[lines.Length - take + i];
                });
            }
            else
            {
                var lines = rtbLog.Lines;
                int take = Math.Min(16, lines.Length);
                tail = new string[take];
                for (int i = 0; i < take; i++)
                    tail[i] = lines[lines.Length - take + i];
            }
            if (tail != null)
            {
                foreach (var l in tail)
                {
                    if (!string.IsNullOrWhiteSpace(l))
                        SendMenuJson(JsonSerializer.Serialize(new { t = "log", msg = l }));
                }
            }
        }
        catch { }
    }

    private void PushMenuStatusSnapshot()
    {
        if (menuStream == null) return;
        try
        {
            int readyCount = 0;
            for (int i = 0; i < accounts.Count; i++)
            {
                if (AuthCache.IsReady(accounts[i].Username)) readyCount++;
            }

            var botLines = new List<string>();
            int joined = 0;
            int total = 0;
            string room = "";
            lock (botsLock)
            {
                total = bots.Count + (inProcessSlot0Active ? 1 : 0);
                if (inProcessSlot0Active)
                {
                    if (inProcessSlot0Joined) joined++;
                    if (string.IsNullOrEmpty(room) && !string.IsNullOrEmpty(inProcessSlot0Room)) room = inProcessSlot0Room;
                    string ipSt = inProcessSlot0Joined ? "Joined (In-Process)" : "Connecting (In-Process)...";
                    botLines.Add($"0|{inProcessSlot0Nick}|{ipSt}");
                }
                foreach (var b in bots)
                {
                    if (b.Joined) joined++;
                    if (string.IsNullOrEmpty(room) && !string.IsNullOrEmpty(b.Room)) room = b.Room;
                    string st = b.Failed ? $"Failed: {b.Error}" : (b.Joined ? "Joined" : "Connecting...");
                    botLines.Add($"{b.Slot}|{b.Nickname}|{st}");
                }
            }
            botLines.Sort((a, b) =>
            {
                int.TryParse(a.Split('|')[0], out int sa);
                int.TryParse(b.Split('|')[0], out int sb);
                return sa.CompareTo(sb);
            });

            var payload = new
            {
                t = "status",
                accounts = accounts.Count,
                ready = readyCount,
                joined,
                total,
                protoVer = 110,
                engineMode = (menuState ?? uiStateSnapshot)?.mode ?? 0,
                exePath = Environment.ProcessPath ?? "",
                room,
                bots = botLines.ToArray()
            };
            SendMenuJson(JsonSerializer.Serialize(payload));
        }
        catch { }
    }

    private void PushMenuBotPosSnapshot()
    {
        if (menuStream == null) return;
        try
        {
            int count;
            int[] slots, actors, hp, ik;
            float[] px, py, pz, vx, vy, vz;
            float[] rx, ry, rz, rw;
            float[] hrx, hry, hrz, hrw;
            float[] blpx, blpy, blpz, blrx, blry, blrz, blrw;
            float[] brpx, brpy, brpz, brrx, brry, brrz, brrw;
            float[] brx, bry, brz, brw;
            float[] elx, ely, elz, erx, ery, erz;
            int[] phys, physSeq;
            lock (botsLock)
            {
                count = bots.Count;
                if (count == 0) return;
                slots = new int[count];
                actors = new int[count];
                hp = new int[count];
                ik = new int[count];
                px = new float[count]; py = new float[count]; pz = new float[count];
                vx = new float[count]; vy = new float[count]; vz = new float[count];
                rx = new float[count]; ry = new float[count]; rz = new float[count]; rw = new float[count];
                hrx = new float[count]; hry = new float[count]; hrz = new float[count]; hrw = new float[count];
                blpx = new float[count]; blpy = new float[count]; blpz = new float[count];
                blrx = new float[count]; blry = new float[count]; blrz = new float[count]; blrw = new float[count];
                brpx = new float[count]; brpy = new float[count]; brpz = new float[count];
                brrx = new float[count]; brry = new float[count]; brrz = new float[count]; brrw = new float[count];
                brx = new float[count]; bry = new float[count]; brz = new float[count]; brw = new float[count];
                elx = new float[count]; ely = new float[count]; elz = new float[count];
                erx = new float[count]; ery = new float[count]; erz = new float[count];
                phys = new int[count];
                physSeq = new int[count];
                for (int i = 0; i < count; i++)
                {
                    var b = bots[i];
                    var rp = b.GetLocalRenderPose();
                    var v = b.CurrentVelocity;
                    slots[i] = b.Slot;
                    actors[i] = b.ActorNumber;
                    px[i] = rp.Pos.x; py[i] = rp.Pos.y; pz[i] = rp.Pos.z;
                    vx[i] = v.x; vy[i] = v.y; vz[i] = v.z;
                    rx[i] = rp.BodyRot.x; ry[i] = rp.BodyRot.y; rz[i] = rp.BodyRot.z; rw[i] = rp.BodyRot.w;
                    hrx[i] = rp.HeadRot.x; hry[i] = rp.HeadRot.y; hrz[i] = rp.HeadRot.z; hrw[i] = rp.HeadRot.w;
                    blpx[i] = rp.LHandPos.x; blpy[i] = rp.LHandPos.y; blpz[i] = rp.LHandPos.z;
                    blrx[i] = rp.LHandRot.x; blry[i] = rp.LHandRot.y; blrz[i] = rp.LHandRot.z; blrw[i] = rp.LHandRot.w;
                    brpx[i] = rp.RHandPos.x; brpy[i] = rp.RHandPos.y; brpz[i] = rp.RHandPos.z;
                    brrx[i] = rp.RHandRot.x; brry[i] = rp.RHandRot.y; brrz[i] = rp.RHandRot.z; brrw[i] = rp.RHandRot.w;
                    hp[i] = rp.HandPosition;
                    ik[i] = rp.UsingNewIK ? 1 : 0;
                    brx[i] = rp.TargetBodyRot.x; bry[i] = rp.TargetBodyRot.y; brz[i] = rp.TargetBodyRot.z; brw[i] = rp.TargetBodyRot.w;
                    elx[i] = rp.LeftElbowDir.x; ely[i] = rp.LeftElbowDir.y; elz[i] = rp.LeftElbowDir.z;
                    erx[i] = rp.RightElbowDir.x; ery[i] = rp.RightElbowDir.y; erz[i] = rp.RightElbowDir.z;
                    phys[i] = b.IsPhysicsOrSuspended ? 1 : 0;
                    physSeq[i] = b.PhysicsEpoch;
                }
            }
            lastBotPosLoopbackAt = Clock.Now;
            var msg = new
            {
                t = "botpos",
                slots, actors,
                px, py, pz, vx, vy, vz,
                rx, ry, rz, rw,
                hrx, hry, hrz, hrw,
                blpx, blpy, blpz, blrx, blry, blrz, blrw,
                brpx, brpy, brpz, brrx, brry, brrz, brrw,
                hp, ik,
                brx, bry, brz, brw,
                elx, ely, elz, erx, ery, erz,
                phys, physSeq
            };
            SendMenuJson(JsonSerializer.Serialize(msg));
        }
        catch { }
    }

    private void ShowPhoneQrDialog()
    {
        using var dlg = new Form
        {
            Text = "BANANA BOTTER - Phone / LAN Remote",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(380, 470),
            BackColor = Color.FromArgb(22, 17, 36),
            ForeColor = Color.FromArgb(244, 242, 250)
        };
        var chk = new CheckBox
        {
            Text = "Enable LAN Mobile Remote (port 17324)",
            Checked = BotDeckHttpServer.LanEnabled,
            Location = new Point(22, 14),
            Size = new Size(336, 26),
            ForeColor = Color.FromArgb(255, 225, 36),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        var pic = new PictureBox
        {
            Location = new Point(55, 48),
            Size = new Size(270, 270),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        var lblUrl = new Label
        {
            Location = new Point(18, 328),
            Size = new Size(344, 48),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(244, 242, 250),
            Font = new Font("Segoe UI", 9f, FontStyle.Regular)
        };
        var lblPin = new Label
        {
            Location = new Point(18, 378),
            Size = new Size(344, 28),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(255, 225, 36),
            Font = new Font("Segoe UI", 11f, FontStyle.Bold)
        };
        var btnCopy = MakeButton("Copy URL", 68, 416, 118, 34, BtnSecondary);
        var btnClose = MakeButton("Close", 198, 416, 118, 34, BtnSecondary);

        void RefreshQr()
        {
            if (BotDeckHttpServer.LanEnabled)
            {
                string url = BotDeckHttpServer.LanUrl;
                var old = pic.Image;
                pic.Image = BotDeckHttpServer.RenderQrBitmap(url, 8);
                old?.Dispose();
                lblUrl.Text = url;
                lblPin.Text = $"PIN: {BotDeckHttpServer.LanPin}";
                btnCopy.Enabled = true;
            }
            else
            {
                var old = pic.Image;
                pic.Image = null;
                old?.Dispose();
                lblUrl.Text = "LAN Remote is OFF.\nCheck the box above to generate a QR code.";
                lblPin.Text = "PIN: ----";
                btnCopy.Enabled = false;
            }
        }

        chk.CheckedChanged += (_, _) =>
        {
            if (chk.Checked) BotDeckHttpServer.StartLan();
            else BotDeckHttpServer.StopLan();
            RefreshQr();
        };
        btnCopy.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(BotDeckHttpServer.LanUrl))
            {
                try { Clipboard.SetText(BotDeckHttpServer.LanUrl); } catch { }
            }
        };
        btnClose.Click += (_, _) => dlg.Close();

        dlg.Controls.AddRange(new Control[] { chk, pic, lblUrl, lblPin, btnCopy, btnClose });
        RefreshQr();
        dlg.ShowDialog(this);
        pic.Image?.Dispose();
    }

    private void DisconnectMenuBridge()
    {
        try { menuCts?.Cancel(); } catch { }
        lock (menuWriteLock)
        {
            try { menuTcp?.Close(); } catch { }
            menuTcp = null;
            menuStream = null;
        }
        menuState = null;
        latestLegPose = null;
        hasCachedLegIk = false;
        lock (linkedMenuPresenceLock)
        {
            linkedMenuPresence = null;
            linkedMenuPresenceUtc = DateTime.MinValue;
            lastLinkedMenuBanner = "";
        }
        lastMenuRoom = null;
        lastMenuDesired = -1;
        lastMenuSummonSeq = -1;
        lastMenuEmoteSeq = -1;
        lastMenuEmoteAudio = true;
        lastMenuEmoteVolume = -1;
        lastMenuEmoteSpeed = -1f;
        lastLoggedLegPoseActive = false;
        lastLoggedLegIkActive = false;
        lastLoggedLegWeldActive = false;
        lastLoggedLegWeldView = 0;
        inProcessSlot0Active = false;
        inProcessSlot0Joined = false;
        inProcessSlot0Spawning = false;
        inProcessSlot0Actor = 0;
        inProcessSlot0ViewId = 0;
        inProcessSlot0Room = "";
        Interlocked.Increment(ref menuEmoteAudioGen);
        lastMenuMode = -1;

        if (IsHandleCreated && !IsDisposed)
        {
            BeginInvoke(() =>
            {
                btnMenuConnect.Enabled = true;
                btnMenuConnect.Text = "Connect Menu";
                btnMenuConnect.BackColor = AccentBlue;
                lblMenuStatus.ForeColor = FgMuted;
                lblMenuStatus.Text = (chkAutoLinkMenu != null && chkAutoLinkMenu.Checked)
                    ? $"Waiting to auto-link :{txtMenuPort.Text.Trim()}"
                    : "Menu bridge disconnected";
            });
        }
        AppendLog("[menu] disconnected from game menu.");
    }

    private async Task MenuReadLoopAsync(TcpClient tcp, NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[16384];
        var sb = new StringBuilder();
        try
        {
            while (!ct.IsCancellationRequested && tcp.Connected)
            {
                int n = await stream.ReadAsync(buffer, 0, buffer.Length, ct);
                if (n <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, n));
                string all = sb.ToString();
                int idx;
                while ((idx = all.IndexOf('\n')) >= 0)
                {
                    string line = all.Substring(0, idx).Trim();
                    all = all.Substring(idx + 1);
                    if (line.Length > 0) HandleMenuMessage(line);
                }
                sb.Clear();
                sb.Append(all);
            }
        }
        catch { }

        if (ReferenceEquals(menuTcp, tcp))
            DisconnectMenuBridge();
    }

    private void ApplyFastLegPoseOverlay(BotState st, double clockNow)
    {
        if (st == null || (st.mode != 120 && st.mode != 124) || st.copyMovement || st.freezeBots) return;
        if (hasCachedLegIk)
        {
            st.hasLegIkData = true;
            st.legIkBodyInitRot = cachedLegIkBodyInit;
            st.legIkLeftElbowDir = cachedLegIkLeftElbow;
            st.legIkRightElbowDir = cachedLegIkRightElbow;
        }
        var lp = latestLegPose;
        if (lp == null || (clockNow - lp.ReceivedAt) > 0.25)
        {
            st.hasLiveVel = false;
            st.hasLiveGroundY = false;
            st.hasLiveBodyRot = false;
            st.hasNativeHoldWeld = false;
            st.hasSpiderSurface = false;
            st.hasFbtLegs = false;
            st.hasLiveHandPos = false;
            return;
        }
        st.poseValid = true;
        st.bodyPos = lp.Pos;
        st.pos = lp.Pos;
        st.forward = lp.Forward;
        st.bodyRot = RigMath.FromYawDeg((float)(Math.Atan2(lp.Forward.x, lp.Forward.z) * 180.0 / Math.PI));
        st.liveVelX = lp.Vel.x;
        st.liveVelY = lp.Vel.y;
        st.liveVelZ = lp.Vel.z;
        st.hasLiveVel = lp.HasVel;
        st.liveGroundY = lp.GroundY;
        st.hasLiveGroundY = lp.HasGroundY;
        st.liveBodyRot = lp.BodyRot;
        st.hasLiveBodyRot = lp.HasBodyRot;
        st.walkSimState = lp.WalkSimState;
        st.walkSimGesture = lp.WalkSimGesture;
        st.walkSimHeadGesture = lp.WalkSimHeadGesture;
        st.walkSimFlipPitch = lp.WalkSimFlipPitch;
        st.walkSimFlipRoll = lp.WalkSimFlipRoll;
        st.walkSimPhase = lp.WalkSimPhase;
        st.walkSimSpeed = lp.WalkSimSpeed;
        st.walkSimDirX = lp.WalkSimDirX;
        st.walkSimDirZ = lp.WalkSimDirZ;
        st.walkSimPitchDeg = lp.WalkSimPitchDeg;
        st.walkSimSlideDir = lp.WalkSimSlideDir;
        st.walkSimSlideLeftLead = lp.WalkSimSlideLeftLead;
        st.nemesisPuppetRide = lp.NemesisPuppetRide;
        st.puppetWalkSim = lp.PuppetWalkSim;
        if (lp.HasPuppetMech) st.puppetMech = lp.PuppetMech;
        if (lp.HasLegTorsoGap) st.legTorsoGap = Math.Clamp(lp.LegTorsoGap, 0.24f, 0.52f);
        if (lp.HasLegKneeBend) st.legKneeBend = Math.Clamp(lp.LegKneeBend, 0.00f, 0.16f);
        SyncPuppetSplitAudio(st);
        st.legPoseSeq = lp.Seq;
        if (lastLegSyncReceivedAt > 0.0) st.lastLegSyncAt = lastLegSyncReceivedAt;
        if (lp.HasHeadRot)
        {
            st.legHeadRotX = lp.HeadRotEuler.x;
            st.legHeadRotY = lp.HeadRotEuler.y;
            st.legHeadRotZ = lp.HeadRotEuler.z;
        }
        if (lp.HasIkData)
        {
            st.hasLegIkData = true;
            st.legIkBodyInitRot = lp.IkBodyInitRot;
            st.legIkLeftElbowDir = lp.IkLeftElbow;
            st.legIkRightElbowDir = lp.IkRightElbow;
        }
        st.hasNativeHoldWeld = lp.HasNativeHoldWeld && lp.NativeHoldViewId > 0;
        st.nativeHoldViewId = st.hasNativeHoldWeld ? lp.NativeHoldViewId : 0;
        st.nativeHoldOffset = st.hasNativeHoldWeld ? lp.NativeHoldOffset : default;
        st.hasSpiderSurface = lp.HasSpiderSurface;
        if (lp.HasSpiderSurface)
        {
            st.spiderUpperRot = lp.SpiderUpperRot;
            st.spiderLowerRot = lp.SpiderLowerRot;
            st.spiderSurfNormal = lp.SpiderSurfNormal;
            st.spiderBackNormal = lp.SpiderBackNormal;
            st.spiderFL = lp.SpiderFL;
            st.spiderFR = lp.SpiderFR;
            st.spiderBL = lp.SpiderBL;
            st.spiderBR = lp.SpiderBR;
            st.spiderNormFL = lp.SpiderNormFL;
            st.spiderNormFR = lp.SpiderNormFR;
            st.spiderNormBL = lp.SpiderNormBL;
            st.spiderNormBR = lp.SpiderNormBR;
        }
        st.spiderSkitterSeq = lp.SpiderSkitterSeq;
        st.spiderSkitterIsLeft = lp.SpiderSkitterIsLeft;
        st.spiderSkitterIsFront = lp.SpiderSkitterIsFront;
        st.hasFbtLegs = lp.HasFbtLegs;
        if (lp.HasUpperPose)
        {
            st.poseValid = true;
            st.headRot = lp.UpperHeadRot;
            st.lHandPos = lp.UpperLHandPos;
            st.lHandRot = lp.UpperLHandRot;
            st.rHandPos = lp.UpperRHandPos;
            st.rHandRot = lp.UpperRHandRot;
            if (lp.HasUpperHandPos)
            {
                st.hasLiveHandPos = true;
                st.liveHandPos = lp.UpperHandPos;
            }
            else
            {
                st.hasLiveHandPos = false;
            }
        }
        else
        {
            st.hasLiveHandPos = false;
        }
        if (lp.HasFbtLegs)
        {
            st.fbtHipPos = lp.FbtHipPos;
            st.fbtHipRot = lp.FbtHipRot;
            st.fbtLFootPos = lp.FbtLFootPos;
            st.fbtLFootFwd = lp.FbtLFootFwd;
            st.fbtLFootUp = lp.FbtLFootUp;
            st.fbtRFootPos = lp.FbtRFootPos;
            st.fbtRFootFwd = lp.FbtRFootFwd;
            st.fbtRFootUp = lp.FbtRFootUp;
            st.fbtHasKnees = lp.FbtHasKnees;
            st.fbtLKneePos = lp.FbtLKneePos;
            st.fbtRKneePos = lp.FbtRKneePos;
            st.fbtHasShKneeDirs = lp.FbtHasShKneeDirs;
            st.fbtShLeftElbowDir = lp.FbtShLeftElbowDir;
            st.fbtShRightElbowDir = lp.FbtShRightElbowDir;
        }
    }

    private void SyncPuppetSplitAudio(BotState st)
    {
        bool wantSplit = st != null && st.mode == 124 && st.nemesisPuppetRide;
        MicPipeline.PuppetSplitAudioMode = wantSplit;
        if (wantSplit && !puppetMicAutoStarted)
        {
            if (!WindowsMicCapture.IsRunning)
            {
                if (WindowsMicCapture.Start(out string err))
                    AppendLog("[voice] 2-Bot Puppet split audio ON (Mic -> Slot 0 Top, Emotes/Sounds -> Slot 1 Legs)");
                else
                    AppendLog($"[voice] 2-Bot Puppet split mic start warning: {err}");
            }
            else
            {
                AppendLog("[voice] 2-Bot Puppet split audio ON (Mic -> Slot 0 Top, Emotes/Sounds -> Slot 1 Legs)");
            }
            MicPipeline.AnnounceAll();
            puppetMicAutoStarted = true;
        }
        else if (!wantSplit && puppetMicAutoStarted)
        {
            puppetMicAutoStarted = false;
            if (!MicPipeline.CopyDefaultMic && !AiBotBrain.ShouldListenOwnMic)
                WindowsMicCapture.Stop();
            AppendLog("[voice] 2-Bot Puppet split audio OFF");
        }
    }

    private void FlushLegBotImmediate(double now, bool isSyncTick = false)
    {
        try
        {
            var st = menuState ?? uiStateSnapshot;
            if (st == null || (st.mode != 120 && st.mode != 124) || st.copyMovement || st.freezeBots) return;
            ApplyFastLegPoseOverlay(st, now);
            lock (botsLock)
            {
                if (st.mode == 124)
                {
                    var joinedBots = new List<Bot>();
                    for (int i = 0; i < bots.Count; i++)
                    {
                        if (bots[i].Joined) joinedBots.Add(bots[i]);
                    }
                    if (joinedBots.Count == 0) return;
                    joinedBots.Sort((a, b) => a.Slot.CompareTo(b.Slot));
                    double newestSend = 0.0;
                    for (int i = 0; i < joinedBots.Count; i++)
                        if (joinedBots[i].LastBodySentAt > newestSend) newestSend = joinedBots[i].LastBodySentAt;
                    int roomP = joinedBots[0].CurrentRoom != null ? Math.Max(2, (int)joinedBots[0].CurrentRoom.PlayerCount) : Math.Max(2, joinedBots.Count + 1);
                    int safeM124Hz = Math.Clamp(340 / (Math.Max(1, roomP - 1) * Math.Max(1, joinedBots.Count)), 18, 45);
                    double pairInterval = (roomP <= 4 && joinedBots.Count <= 2)
                        ? 0.018
                        : (1.0 / safeM124Hz);
                    if (now - newestSend < pairInterval) return;
                    float flushDt = (float)Math.Clamp(lastLegFlushAt > 0.0 ? (now - lastLegFlushAt) : pairInterval, 0.004, 0.05);
                    lastLegFlushAt = now;
                    nextMode124PairSendAt = now + pairInterval;
                    formationCoordinator.Update(bots, st, st.bodyPos, st.forward, now, flushDt);
                    int jCount = joinedBots.Count;
                    for (int i = 0; i < jCount; i++)
                    {
                        var jb = joinedBots[i];
                        if (formationCoordinator.TryGetPose(jb.Slot, out var jfp))
                            jb.Tick(st, st.bodyPos, flushDt, now, jCount, i, jCount, jfp, null, forcePhaseSyncSend: true);
                    }
                }
                else
                {
                    Bot legBot = null;
                    int joinedCount = 0;
                    for (int i = 0; i < bots.Count; i++)
                    {
                        if (bots[i].Joined)
                        {
                            joinedCount++;
                            if (legBot == null && bots[i].Slot == 0)
                                legBot = bots[i];
                        }
                    }
                    if (legBot == null) return;
                    if (!isSyncTick && now - legBot.LastBodySentAt < 0.035) return;
                    if (isSyncTick && now - legBot.LastBodySentAt < 0.016) return;
                    float flushDt = (float)Math.Clamp(lastLegFlushAt > 0.0 ? (now - lastLegFlushAt) : 0.035, 0.004, 0.05);
                    lastLegFlushAt = now;
                    formationCoordinator.Update(bots, st, st.bodyPos, st.forward, now, flushDt);
                    if (formationCoordinator.TryGetPose(legBot.Slot, out var fp))
                        legBot.Tick(st, st.bodyPos, flushDt, now, joinedCount, 0, Math.Max(1, joinedCount), fp, null, forcePhaseSyncSend: isSyncTick);
                }
            }
            if (menuStream != null && (now - lastBotPosLoopbackAt) >= 0.045)
                PushMenuBotPosSnapshot();
        }
        catch { }
    }

    private void HandleMenuMessage(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (!root.TryGetProperty("t", out var tEl)) return;
            string t = tEl.GetString();

            if (t == "hello")
            {
                string menuName = root.TryGetProperty("menu", out var mn) ? mn.GetString() : "YellowBotMenu";
                string ver = root.TryGetProperty("version", out var vr) ? vr.GetString() : "";
                string player = root.TryGetProperty("player", out var pl) ? pl.GetString() : "";
                string room = root.TryGetProperty("room", out var rm) ? rm.GetString() : "";
                string upperRoom = (room ?? "").Trim().ToUpperInvariant();
                lock (linkedMenuPresenceLock)
                {
                    linkedMenuName = string.IsNullOrWhiteSpace(menuName) ? "BananaBotMenu" : menuName;
                    linkedMenuPresence = new BotDeckHttpServer.DeckLinkedMenuInfo
                    {
                        linked = true,
                        displayName = string.IsNullOrWhiteSpace(player) ? "Gorilla" : player,
                        inRoom = !string.IsNullOrWhiteSpace(upperRoom),
                        roomCode = upperRoom,
                        menuVersion = ver ?? ""
                    };
                    linkedMenuPresenceUtc = DateTime.UtcNow;
                    lastLinkedMenuBanner = $"Linked: {linkedMenuName} ({(string.IsNullOrEmpty(upperRoom) ? "Idle" : upperRoom)})";
                }
                AppendLog($"[menu] linked: {menuName} {ver} (player={player}, room={room})");
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(() =>
                    {
                        lblMenuStatus.ForeColor = Color.FromArgb(110, 235, 155);
                        lblMenuStatus.Text = $"Linked: {menuName} ({(string.IsNullOrEmpty(upperRoom) ? "Idle" : upperRoom)})";
                    });
                }
                PushRecentLogsToMenu();
                PushMenuStatusSnapshot();
                _ = Task.Run(() =>
                {
                    SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
                    SendMenuJson(FortniteEmoteCatalog.BuildMenuCatalogJson());
                    SendMenuJson("{\"t\":\"menu_catalog_req\"}");
                });
            }
            else if (t == "menu_presence")
            {
                static string GetStr(JsonElement obj, string prop, string fallback = "") =>
                    obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? (el.GetString() ?? fallback) : fallback;
                static int GetInt(JsonElement obj, string prop) =>
                    obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v) ? v : 0;
                static bool GetBool(JsonElement obj, string prop) =>
                    obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.True;

                string rc = GetStr(root, "roomCode").Trim().ToUpperInvariant();
                if (rc.Length > 24) rc = rc.Substring(0, 24);
                bool inRm = GetBool(root, "inRoom") && !string.IsNullOrWhiteSpace(rc);
                int pCnt = GetInt(root, "playerCount");
                int maxP = GetInt(root, "maxPlayers");
                var info = new BotDeckHttpServer.DeckLinkedMenuInfo
                {
                    linked = true,
                    clientId = GetStr(root, "clientId"),
                    displayName = GetStr(root, "displayName", "Gorilla"),
                    role = GetStr(root, "role", "user"),
                    isAdmin = GetBool(root, "isAdmin"),
                    inRoom = inRm,
                    roomCode = rc,
                    roomHash = GetStr(root, "roomHash"),
                    region = GetStr(root, "region").ToLowerInvariant(),
                    playerCount = pCnt,
                    maxPlayers = maxP,
                    isPublic = GetBool(root, "isPublic"),
                    gameMode = GetStr(root, "gameMode"),
                    isMaster = GetBool(root, "isMaster"),
                    botCount = GetInt(root, "botCount"),
                    modCount = GetInt(root, "modCount"),
                    pingMs = GetInt(root, "pingMs"),
                    menuVersion = GetStr(root, "menuVersion")
                };

                string banner;
                bool bannerChanged;
                lock (linkedMenuPresenceLock)
                {
                    linkedMenuPresence = info;
                    linkedMenuPresenceUtc = DateTime.UtcNow;
                    int shownMax = maxP > 0 ? maxP : 10;
                    banner = inRm && !string.IsNullOrWhiteSpace(rc)
                        ? $"Linked: {linkedMenuName} ({rc} {pCnt}/{shownMax})"
                        : $"Linked: {linkedMenuName} (Idle)";
                    bannerChanged = !string.Equals(banner, lastLinkedMenuBanner, StringComparison.Ordinal);
                    if (bannerChanged) lastLinkedMenuBanner = banner;
                }
                if (bannerChanged && IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(() =>
                    {
                        lblMenuStatus.ForeColor = Color.FromArgb(110, 235, 155);
                        lblMenuStatus.Text = banner;
                    });
                }
            }
            else if (t == "lp")
            {
                static float GetF(JsonElement obj, string prop) =>
                    obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out float v) && float.IsFinite(v) ? v : 0f;
                static int GetI(JsonElement obj, string prop) =>
                    obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v) ? v : 0;
                static bool GetB(JsonElement obj, string prop) =>
                    obj.TryGetProperty(prop, out var el) && (el.ValueKind == JsonValueKind.True || (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int n) && n != 0));

                float fx = GetF(root, "fx"), fz = GetF(root, "fz");
                float rx = GetF(root, "rx"), ry = GetF(root, "ry"), rz = GetF(root, "rz"), rw = GetF(root, "rw");
                bool hr = GetB(root, "hr") && (rx * rx + ry * ry + rz * rz + rw * rw > 0.01f);
                bool sy = GetB(root, "sy");
                bool hasHeadRot = root.TryGetProperty("hx", out _);
                float hx = GetF(root, "hx"), hy = GetF(root, "hy"), hz = GetF(root, "hz");
                float bix = GetF(root, "bix"), biy = GetF(root, "biy"), biz = GetF(root, "biz"), biw = GetF(root, "biw");
                bool hik = GetB(root, "hik") && (bix * bix + biy * biy + biz * biz + biw * biw > 0.01f);
                if (hik)
                {
                    cachedLegIkBodyInit = RigMath.Normalize(new Q4 { x = bix, y = biy, z = biz, w = biw });
                    cachedLegIkLeftElbow = new V3(GetF(root, "elx"), GetF(root, "ely"), GetF(root, "elz"));
                    cachedLegIkRightElbow = new V3(GetF(root, "erx"), GetF(root, "ery"), GetF(root, "erz"));
                    hasCachedLegIk = true;
                    if (!lastLoggedLegIkActive)
                    {
                        lastLoggedLegIkActive = true;
                        AppendLog($"[legs-ik] ACTIVE eL=({cachedLegIkLeftElbow.x:F2},{cachedLegIkLeftElbow.y:F2},{cachedLegIkLeftElbow.z:F2}) eR=({cachedLegIkRightElbow.x:F2},{cachedLegIkRightElbow.y:F2},{cachedLegIkRightElbow.z:F2})");
                    }
                }
                int nhv = GetI(root, "nhv");
                bool nhw = GetB(root, "nhw") && nhv > 0;
                V3 nhOff = new V3(GetF(root, "nhx"), GetF(root, "nhy"), GetF(root, "nhz"));
                if (!float.IsFinite(nhOff.x) || !float.IsFinite(nhOff.y) || !float.IsFinite(nhOff.z) ||
                    nhOff.x * nhOff.x + nhOff.y * nhOff.y + nhOff.z * nhOff.z > 1_000_000f)
                    nhw = false;
                if (nhw != lastLoggedLegWeldActive || (nhw && nhv != lastLoggedLegWeldView))
                {
                    lastLoggedLegWeldActive = nhw;
                    lastLoggedLegWeldView = nhw ? nhv : 0;
                    if (nhw)
                        AppendLog($"[legs-weld] ACTIVE view={nhv} off=({nhOff.x:F3},{nhOff.y:F3},{nhOff.z:F3})");
                    else
                        AppendLog("[legs-weld] INACTIVE");
                }
                var lp = new FastLegPoseOverlay
                {
                    Pos = new V3(GetF(root, "px"), GetF(root, "py"), GetF(root, "pz")),
                    Forward = (fx * fx + fz * fz > 0.0001f) ? new V3(fx, 0f, fz) : new V3(0f, 0f, 1f),
                    Vel = new V3(GetF(root, "vx"), GetF(root, "vy"), GetF(root, "vz")),
                    HasVel = GetB(root, "hv"),
                    GroundY = GetF(root, "gy"),
                    HasGroundY = GetB(root, "hg"),
                    BodyRot = hr ? RigMath.Normalize(new Q4 { x = rx, y = ry, z = rz, w = rw }) : RigMath.Identity,
                    HasBodyRot = hr,
                    WalkSimState = GetI(root, "ws"),
                    WalkSimGesture = GetI(root, "wg"),
                    WalkSimHeadGesture = GetI(root, "whg"),
                    WalkSimFlipPitch = GetF(root, "wfp"),
                    WalkSimFlipRoll = GetF(root, "wfr"),
                    WalkSimPhase = GetF(root, "wp"),
                    WalkSimSpeed = GetF(root, "wsp"),
                    WalkSimDirX = GetF(root, "dx"),
                    WalkSimDirZ = GetF(root, "dz"),
                    WalkSimPitchDeg = GetF(root, "wpi"),
                    WalkSimSlideDir = new V3(GetF(root, "sdx"), 0f, GetF(root, "sdz")),
                    WalkSimSlideLeftLead = GetB(root, "sl"),
                    Seq = Interlocked.Increment(ref legPoseSeqCounter),
                    ReceivedAt = Clock.Now,
                    SyncTick = sy,
                    HeadRotEuler = new V3(hx, hy, hz),
                    HasHeadRot = hasHeadRot,
                    LegTorsoGap = GetF(root, "tg"),
                    HasLegTorsoGap = root.TryGetProperty("tg", out _),
                    LegKneeBend = GetF(root, "kb"),
                    HasLegKneeBend = root.TryGetProperty("kb", out _),
                    NemesisPuppetRide = GetB(root, "pr"),
                    PuppetWalkSim = GetB(root, "pws"),
                    HasPuppetMech = root.TryGetProperty("pm", out _),
                    PuppetMech = GetB(root, "pm"),
                    HasIkData = hik,
                    IkBodyInitRot = hik ? RigMath.Normalize(new Q4 { x = bix, y = biy, z = biz, w = biw }) : RigMath.Identity,
                    IkLeftElbow = new V3(GetF(root, "elx"), GetF(root, "ely"), GetF(root, "elz")),
                    IkRightElbow = new V3(GetF(root, "erx"), GetF(root, "ery"), GetF(root, "erz")),
                    HasNativeHoldWeld = nhw,
                    NativeHoldViewId = nhw ? nhv : 0,
                    NativeHoldOffset = nhw ? nhOff : default
                };
                bool hasSpSurf = GetB(root, "hs");
                if (hasSpSurf)
                {
                    lp.HasSpiderSurface = true;
                    lp.SpiderUpperRot = RigMath.Normalize(new Q4 { x = GetF(root, "sux"), y = GetF(root, "suy"), z = GetF(root, "suz"), w = GetF(root, "suw") });
                    lp.SpiderLowerRot = RigMath.Normalize(new Q4 { x = GetF(root, "slx"), y = GetF(root, "sly"), z = GetF(root, "slz"), w = GetF(root, "slw") });
                    lp.SpiderSurfNormal = new V3(GetF(root, "snx"), GetF(root, "sny"), GetF(root, "snz"));
                    lp.SpiderBackNormal = new V3(GetF(root, "sbnx"), GetF(root, "sbny"), GetF(root, "sbnz"));
                    lp.SpiderFL = new V3(GetF(root, "sflx"), GetF(root, "sfly"), GetF(root, "sflz"));
                    lp.SpiderFR = new V3(GetF(root, "sfrx"), GetF(root, "sfry"), GetF(root, "sfrz"));
                    lp.SpiderBL = new V3(GetF(root, "sblx"), GetF(root, "sbly"), GetF(root, "sblz"));
                    lp.SpiderBR = new V3(GetF(root, "sbrx"), GetF(root, "sbry"), GetF(root, "sbrz"));
                    lp.SpiderNormFL = new V3(GetF(root, "snflx"), GetF(root, "snfly"), GetF(root, "snflz"));
                    lp.SpiderNormFR = new V3(GetF(root, "snfrx"), GetF(root, "snfry"), GetF(root, "snfrz"));
                    lp.SpiderNormBL = new V3(GetF(root, "snblx"), GetF(root, "snbly"), GetF(root, "snblz"));
                    lp.SpiderNormBR = new V3(GetF(root, "snbrx"), GetF(root, "snbry"), GetF(root, "snbrz"));
                }
                lp.SpiderSkitterSeq = GetI(root, "sk");
                lp.SpiderSkitterIsLeft = GetB(root, "skl");
                lp.SpiderSkitterIsFront = GetB(root, "skf");
                if (GetB(root, "fbt"))
                {
                    lp.HasFbtLegs = true;
                    lp.FbtHipPos = new V3(GetF(root, "fhpx"), GetF(root, "fhpy"), GetF(root, "fhpz"));
                    lp.FbtHipRot = RigMath.Normalize(new Q4 { x = GetF(root, "fhrx"), y = GetF(root, "fhry"), z = GetF(root, "fhrz"), w = GetF(root, "fhrw") });
                    lp.FbtLFootPos = new V3(GetF(root, "flpx"), GetF(root, "flpy"), GetF(root, "flpz"));
                    lp.FbtLFootFwd = new V3(GetF(root, "flfx"), GetF(root, "flfy"), GetF(root, "flfz"));
                    lp.FbtLFootUp = new V3(GetF(root, "flux"), GetF(root, "fluy"), GetF(root, "fluz"));
                    lp.FbtRFootPos = new V3(GetF(root, "frpx"), GetF(root, "frpy"), GetF(root, "frpz"));
                    lp.FbtRFootFwd = new V3(GetF(root, "frfx"), GetF(root, "frfy"), GetF(root, "frfz"));
                    lp.FbtRFootUp = new V3(GetF(root, "frux"), GetF(root, "fruy"), GetF(root, "fruz"));
                    if (GetB(root, "fhk"))
                    {
                        lp.FbtHasKnees = true;
                        lp.FbtLKneePos = new V3(GetF(root, "flkx"), GetF(root, "flky"), GetF(root, "flkz"));
                        lp.FbtRKneePos = new V3(GetF(root, "frkx"), GetF(root, "frky"), GetF(root, "frkz"));
                    }
                    if (GetB(root, "fhs"))
                    {
                        lp.FbtHasShKneeDirs = true;
                        lp.FbtShLeftElbowDir = new V3(GetF(root, "fslx"), GetF(root, "fsly"), GetF(root, "fslz"));
                        lp.FbtShRightElbowDir = new V3(GetF(root, "fsrx"), GetF(root, "fsry"), GetF(root, "fsrz"));
                    }
                }
                if (GetI(root, "up") != 0)
                {
                    lp.HasUpperPose = true;
                    lp.UpperHeadRot = RigMath.Normalize(new Q4 { x = GetF(root, "uhx"), y = GetF(root, "uhy"), z = GetF(root, "uhz"), w = GetF(root, "uhw") });
                    lp.UpperLHandPos = new V3(GetF(root, "ulpx"), GetF(root, "ulpy"), GetF(root, "ulpz"));
                    lp.UpperLHandRot = RigMath.Normalize(new Q4 { x = GetF(root, "ulrx"), y = GetF(root, "ulry"), z = GetF(root, "ulrz"), w = GetF(root, "ulrw") });
                    lp.UpperRHandPos = new V3(GetF(root, "urpx"), GetF(root, "urpy"), GetF(root, "urpz"));
                    lp.UpperRHandRot = RigMath.Normalize(new Q4 { x = GetF(root, "urrx"), y = GetF(root, "urry"), z = GetF(root, "urrz"), w = GetF(root, "urrw") });
                    lp.HasUpperHandPos = root.TryGetProperty("uhp", out _);
                    lp.UpperHandPos = lp.HasUpperHandPos ? GetI(root, "uhp") : 0;
                }
                latestLegPose = lp;
                if (!lastLoggedLegPoseActive)
                {
                    lastLoggedLegPoseActive = true;
                    AppendLog($"[lp] ACTIVE sy={(sy ? 1 : 0)} hik={(hik ? 1 : 0)} nhw={(nhw ? 1 : 0)} ws={lp.WalkSimState}");
                }
                if (sy)
                {
                    lastLegSyncReceivedAt = lp.ReceivedAt;
                    FlushLegBotImmediate(lp.ReceivedAt, isSyncTick: true);
                }
                else if (lp.HasUpperPose || lp.HasFbtLegs || (menuState != null && menuState.mode == 124) || (lp.ReceivedAt - lastLegSyncReceivedAt) > 0.30)
                {
                    FlushLegBotImmediate(lp.ReceivedAt, isSyncTick: false);
                }
            }
            else if (t == "state" && root.TryGetProperty("d", out var dEl))
            {
                var st = dEl.Deserialize<BotState>(MenuStateJsonOptions);
                if (st != null && st.emoteSeq != lastMenuEmoteSeq && st.emote >= 0)
                    EmoteSyncClock.BeginSync(st.emoteSeq, st.emote);
                if (st != null)
                    ApplyFastLegPoseOverlay(st, Clock.Now);
                menuState = st;
                if (st != null)
                {
                    SyncPuppetSplitAudio(st);
                    MicPipeline.VoiceFilterMode = Math.Clamp(st.voiceFilter, 0, MicPipeline.VoiceFilterLabels.Length - 1);
                    desktopBridgeSlope = st.bridgeSlope;
                    desktopBipedalGait = Math.Clamp(st.bipedalGait, 0, 6);
                    if (st.customFormationOffsets != null) desktopCustomOffsets = st.customFormationOffsets;
                    if (st.mode != lastMenuMode)
                    {
                        lastMenuMode = st.mode;
                        AppendLog($"[menu] mode -> {st.mode} (target={(st.targetAuto ? "Auto" : (st.targetActor > 0 ? "#" + st.targetActor : "Self"))})");
                    }
                    bool seqChanged = st.emoteSeq != lastMenuEmoteSeq;
                    bool audioChanged = st.emoteAudio != lastMenuEmoteAudio;
                    bool volChanged = st.emoteVolume != lastMenuEmoteVolume;
                    bool spdChanged = Math.Abs(st.emoteSpeed - lastMenuEmoteSpeed) > 0.005f;
                    if (seqChanged || audioChanged)
                    {
                        bool firstSync = lastMenuEmoteSeq == -1;
                        lastMenuEmoteSeq = st.emoteSeq;
                        lastMenuEmoteAudio = st.emoteAudio;
                        lastMenuEmoteVolume = st.emoteVolume;
                        lastMenuEmoteSpeed = st.emoteSpeed;
                        if (st.emote >= 0)
                        {
                            if (seqChanged && !firstSync)
                                AppendLog($"[menu] emote #{st.emote} started synced (audio={(st.emoteAudio ? "ON" : "OFF")})");
                            else if (audioChanged && !firstSync)
                                AppendLog($"[menu] emote #{st.emote} audio -> {(st.emoteAudio ? "ON" : "OFF")}");

                            if (seqChanged)
                            {
                                int gen = Interlocked.Increment(ref menuEmoteAudioGen);
                                int emoteSeq = st.emoteSeq;
                                int emoteIdx = st.emote;
                                bool wantAudio = st.emoteAudio;
                                float vol = st.emoteVolume > 0 ? st.emoteVolume / 10f : 0.5f;
                                float spd = st.emoteSpeed > 0.05f ? st.emoteSpeed : 1f;
                                _ = Task.Run(() =>
                                {
                                    try
                                    {
                                        if (Volatile.Read(ref menuEmoteAudioGen) != gen) return;
                                        if (FortniteEmoteLibrary.EnsureLoaded(out _) && Volatile.Read(ref menuEmoteAudioGen) == gen)
                                            EmoteAudioPlayer.PlaySynced(emoteSeq, emoteIdx, wantAudio, vol, spd, () => Volatile.Read(ref menuEmoteAudioGen) != gen);
                                    }
                                    catch (Exception ex)
                                    {
                                        AppendLog($"[emote] play error #{emoteIdx}: {ex.Message}");
                                        if (Volatile.Read(ref menuEmoteAudioGen) == gen)
                                            EmoteSyncClock.CommitStart(emoteSeq, emoteIdx, Clock.Now);
                                    }
                                });
                            }
                            else if (st.emoteAudio)
                            {
                                int gen = Interlocked.Increment(ref menuEmoteAudioGen);
                                int emoteIdx = st.emote;
                                float vol = st.emoteVolume > 0 ? st.emoteVolume / 10f : 0.5f;
                                float spd = st.emoteSpeed > 0.05f ? st.emoteSpeed : 1f;
                                _ = Task.Run(() =>
                                {
                                    try
                                    {
                                        if (Volatile.Read(ref menuEmoteAudioGen) != gen) return;
                                        if (FortniteEmoteLibrary.EnsureLoaded(out _) && Volatile.Read(ref menuEmoteAudioGen) == gen)
                                            EmoteAudioPlayer.Play(emoteIdx, vol, spd);
                                    }
                                    catch (Exception ex)
                                    {
                                        AppendLog($"[emote] audio toggle error #{emoteIdx}: {ex.Message}");
                                    }
                                });
                            }
                            else
                            {
                                Interlocked.Increment(ref menuEmoteAudioGen);
                                MicPipeline.ClearEmoteAudioSource();
                            }
                        }
                        else if (seqChanged)
                        {
                            Interlocked.Increment(ref menuEmoteAudioGen);
                            if (!firstSync)
                                AppendLog("[menu] emote stopped.");
                            EmoteAudioPlayer.Stop();
                        }
                    }
                    else if (st.emote >= 0 && st.emoteAudio && (volChanged || spdChanged))
                    {
                        lastMenuEmoteVolume = st.emoteVolume;
                        lastMenuEmoteSpeed = st.emoteSpeed;
                        MicPipeline.EmoteAudioVolume = st.emoteVolume > 0 ? st.emoteVolume / 10f : 0.5f;
                        MicPipeline.EmoteAudioSpeed = st.emoteSpeed > 0.05f ? st.emoteSpeed : 1f;
                    }
                }
            }
            else if (t == "mic" && root.TryGetProperty("d", out var micEl) && micEl.ValueKind == JsonValueKind.String)
            {
                try { MicPipeline.Feed(Convert.FromBase64String(micEl.GetString())); } catch { }
            }
            else if (t == "sb_play")
            {
                int id = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number ? idEl.GetInt32() : -1;
                float? vol = root.TryGetProperty("vol", out var vEl) && vEl.ValueKind == JsonValueKind.Number ? (float)vEl.GetDouble() : null;
                float? spd = root.TryGetProperty("spd", out var sEl) && sEl.ValueKind == JsonValueKind.Number ? (float)sEl.GetDouble() : null;
                bool? loop = root.TryGetProperty("loop", out var lEl) && (lEl.ValueKind == JsonValueKind.True || lEl.ValueKind == JsonValueKind.False) ? lEl.GetBoolean() : null;
                bool? overlap = root.TryGetProperty("overlap", out var oEl) && (oEl.ValueKind == JsonValueKind.True || oEl.ValueKind == JsonValueKind.False) ? oEl.GetBoolean() : null;
                if (id >= 0)
                {
                    AppendLog($"[menu] soundboard play #{id}");
                    SoundboardLibrary.PlayIndex(id, vol, spd, loop, overlap,
                        onError: err => AppendLog($"[soundboard] {err}"),
                        onStarted: () =>
                        {
                            SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
                            if (IsHandleCreated && !IsDisposed) BeginInvoke(UpdateSoundboardNowPlayingLabel);
                        });
                }
            }
            else if (t == "sb_stop")
            {
                SoundboardLibrary.StopAll();
                AppendLog("[menu] soundboard stopped.");
                SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
                if (IsHandleCreated && !IsDisposed) BeginInvoke(UpdateSoundboardNowPlayingLabel);
            }
            else if (t == "pc_audio_loopback")
            {
                bool on = root.TryGetProperty("on", out var lbEl) && lbEl.ValueKind == JsonValueKind.True;
                if (on)
                {
                    bool ok = SystemAudioLoopback.Start(out string err);
                    AppendLog(ok ? "[audio] PC Audio Loopback started (Watch Together)." : $"[audio] Loopback failed: {err}");
                }
                else
                {
                    SystemAudioLoopback.Stop();
                    AppendLog("[audio] PC Audio Loopback stopped.");
                }
            }
            else if (t == "sb_cfg")
            {
                float? vol = root.TryGetProperty("vol", out var vEl) && vEl.ValueKind == JsonValueKind.Number ? (float)vEl.GetDouble() : null;
                float? spd = root.TryGetProperty("spd", out var sEl) && sEl.ValueKind == JsonValueKind.Number ? (float)sEl.GetDouble() : null;
                bool? loop = root.TryGetProperty("loop", out var lEl) && (lEl.ValueKind == JsonValueKind.True || lEl.ValueKind == JsonValueKind.False) ? lEl.GetBoolean() : null;
                bool? overlap = root.TryGetProperty("overlap", out var oEl) && (oEl.ValueKind == JsonValueKind.True || oEl.ValueKind == JsonValueKind.False) ? oEl.GetBoolean() : null;
                SoundboardLibrary.UpdateSettings(vol, spd, loop, overlap);
                if (IsHandleCreated && !IsDisposed) BeginInvoke(SyncSoundboardControlsFromConfig);
            }
            else if (t == "sb_refresh")
            {
                SoundboardLibrary.Refresh();
                SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
            }
            else if (t == "req_emotes")
            {
                _ = Task.Run(() => SendMenuJson(FortniteEmoteCatalog.BuildMenuCatalogJson()));
            }
            else if (t == "admin_bot")
            {
                HandleAdminBotCommand(root);
            }
            else if (t == "dj")
            {
                string op = root.TryGetProperty("op", out var opEl) && opEl.ValueKind == JsonValueKind.String ? (opEl.GetString() ?? "").Trim().ToLowerInvariant() : "";
                int idx = root.TryGetProperty("idx", out var idxEl) && idxEl.TryGetInt32(out int iv) ? iv : -1;
                bool flag = root.TryGetProperty("flag", out var flEl) && flEl.ValueKind == JsonValueKind.True;
                string url = root.TryGetProperty("url", out var uEl) && uEl.ValueKind == JsonValueKind.String ? (uEl.GetString() ?? "") : "";
                switch (op)
                {
                    case "play": BotMusicDj.Play(idx); AppendLog($"[dj] play: {BotMusicDj.NowPlayingTitle}"); break;
                    case "pause": BotMusicDj.Pause(); AppendLog("[dj] paused."); break;
                    case "resume": BotMusicDj.Resume(); AppendLog("[dj] resumed."); break;
                    case "next": BotMusicDj.Next(); AppendLog($"[dj] next: {BotMusicDj.NowPlayingTitle}"); break;
                    case "prev": BotMusicDj.Prev(); AppendLog($"[dj] prev: {BotMusicDj.NowPlayingTitle}"); break;
                    case "stop": BotMusicDj.Stop(); AppendLog("[dj] stopped."); break;
                    case "clear": BotMusicDj.Clear(); AppendLog("[dj] queue cleared."); break;
                    case "enqueue_sb":
                        if (idx >= 0) { BotMusicDj.EnqueueSoundboardIndex(idx); AppendLog($"[dj] queued soundboard #{idx}"); }
                        else { int n = BotMusicDj.EnqueueAllSoundboard(); AppendLog($"[dj] queued {n} soundboard tracks."); }
                        break;
                    case "enqueue_url":
                        if (!string.IsNullOrWhiteSpace(url))
                            _ = Task.Run(async () => { var (_, msg) = await BotMusicDj.EnqueueUrlAsync(url).ConfigureAwait(false); AppendLog($"[dj] {msg}"); });
                        break;
                    case "autodance": BotMusicDj.AutoDance = flag; AppendLog($"[dj] auto-dance={(flag ? "ON" : "OFF")}"); break;
                    case "loop": BotMusicDj.LoopPlaylist = flag; AppendLog($"[dj] loop={(flag ? "ON" : "OFF")}"); break;
                }
            }
            else if (t == "menu_catalog")
            {
                BotDeckHttpServer.SetMenuCatalogJson(line);
                var parsed = new List<RemoteMenuFeature>();
                bool isAdm = root.TryGetProperty("isAdmin", out var admEl) && admEl.ValueKind == JsonValueKind.True;
                bool isBeta = root.TryGetProperty("isBeta", out var betaEl) && betaEl.ValueKind == JsonValueKind.True;
                string roomStr = root.TryGetProperty("room", out var rmEl) && rmEl.ValueKind == JsonValueKind.String ? (rmEl.GetString() ?? "") : "";
                if (root.TryGetProperty("features", out var featArr) && featArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in featArr.EnumerateArray())
                    {
                        if (el.ValueKind != JsonValueKind.Object) continue;
                        string id = el.TryGetProperty("id", out var idE) && idE.ValueKind == JsonValueKind.String ? (idE.GetString() ?? "") : "";
                        if (string.IsNullOrEmpty(id)) continue;
                        string[] opts = Array.Empty<string>();
                        if (el.TryGetProperty("ddOpts", out var oArr) && oArr.ValueKind == JsonValueKind.Array)
                        {
                            var ol = new List<string>();
                            foreach (var oe in oArr.EnumerateArray())
                                if (oe.ValueKind == JsonValueKind.String) ol.Add(oe.GetString() ?? "");
                            opts = ol.ToArray();
                        }
                        parsed.Add(new RemoteMenuFeature
                        {
                            Id = id,
                            Tab = el.TryGetProperty("tab", out var tabE) && tabE.ValueKind == JsonValueKind.String ? (tabE.GetString() ?? "") : "",
                            Cat = el.TryGetProperty("cat", out var catE) && catE.ValueKind == JsonValueKind.String ? (catE.GetString() ?? "") : "",
                            Title = el.TryGetProperty("title", out var ttlE) && ttlE.ValueKind == JsonValueKind.String ? (ttlE.GetString() ?? id) : id,
                            Status = el.TryGetProperty("status", out var stE) && stE.ValueKind == JsonValueKind.String ? (stE.GetString() ?? "") : "",
                            IsToggle = el.TryGetProperty("isToggle", out var tgE) && tgE.ValueKind == JsonValueKind.True,
                            IsOn = el.TryGetProperty("isOn", out var onE) && onE.ValueKind == JsonValueKind.True,
                            ActionLabel = el.TryGetProperty("action", out var acE) && acE.ValueKind == JsonValueKind.String ? (acE.GetString() ?? "Run") : "Run",
                            HasDropdown = el.TryGetProperty("hasDd", out var hdE) && hdE.ValueKind == JsonValueKind.True,
                            DropdownTitle = el.TryGetProperty("ddTitle", out var dtE) && dtE.ValueKind == JsonValueKind.String ? (dtE.GetString() ?? "") : "",
                            DropdownIndex = el.TryGetProperty("ddIdx", out var diE) && diE.ValueKind == JsonValueKind.Number ? diE.GetInt32() : 0,
                            DropdownOptions = opts
                        });
                    }
                }
                lock (remoteMenuLock)
                {
                    remoteMenuFeatures = parsed;
                    remoteMenuIsAdmin = isAdm;
                    remoteMenuIsBeta = isBeta;
                    remoteMenuRoom = roomStr;
                }
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(RefreshInGameMenuList);
            }
            else if (t == "ai_ask")
            {
                string q = root.TryGetProperty("q", out var qEl) && qEl.ValueKind == JsonValueKind.String ? qEl.GetString() : "";
                if (!string.IsNullOrWhiteSpace(q))
                {
                    AppendLog($"[menu] AI ask: \"{q}\"");
                    AiBotBrain.AskQuestionAsync(q, "MenuUser", 0);
                }
            }
            else if (t == "ai_set_model")
            {
                string mdl = root.TryGetProperty("model", out var mEl) && mEl.ValueKind == JsonValueKind.String ? mEl.GetString() : "";
                AiBotBrain.SetPreferredLocalModel(mdl);
                AppendLog($"[menu] AI local model set to: {(string.IsNullOrWhiteSpace(mdl) ? "Auto Fastest" : mdl)}");
            }
            else if (t == "ai_pull_model")
            {
                string mdl = root.TryGetProperty("model", out var mEl) && mEl.ValueKind == JsonValueKind.String ? mEl.GetString() : "qwen2.5:0.5b";
                AppendLog($"[menu] AI pulling fast local model: {mdl}");
                _ = AiBotBrain.PullLocalModelAsync(mdl);
            }
            else if (t == "ai_warmup")
            {
                _ = AiBotBrain.EnsureLocalOllamaReadyAsync(warmup: true);
            }
            else if (t == "ai_set_wake")
            {
                string wk = root.TryGetProperty("wake", out var wkEl) && wkEl.ValueKind == JsonValueKind.String ? wkEl.GetString() : "";
                AiBotBrain.Config.WakeWord = (wk ?? "").Trim();
                AiBotBrain.SaveConfig();
                AppendLog($"[menu] AI wake word set to: {(string.IsNullOrEmpty(AiBotBrain.Config.WakeWord) ? "(Direct / none)" : AiBotBrain.Config.WakeWord)}");
            }
            else if (t == "tts_speak")
            {
                string text = root.TryGetProperty("text", out var txEl) && txEl.ValueKind == JsonValueKind.String ? txEl.GetString() : "";
                bool waitTgt = !root.TryGetProperty("wait", out var wEl) ||
                               (wEl.ValueKind == JsonValueKind.True || (wEl.ValueKind != JsonValueKind.False && AiBotBrain.Config.WaitForTargetSilence));
                if (!string.IsNullOrWhiteSpace(text))
                {
                    AppendLog($"[menu] TTS say{(waitTgt ? " (wait target)" : "")}: \"{text}\"");
                    _ = AiBotBrain.SpeakTextAsync(text, waitForTarget: waitTgt);
                }
            }
            else if (t == "tts_stop")
            {
                AiBotBrain.StopSpeaking();
                AppendLog("[menu] TTS stopped.");
            }
            else if (t == "profile_save")
            {
                string pName = root.TryGetProperty("name", out var pn) && pn.ValueKind == JsonValueKind.String ? pn.GetString() : "Default";
                if (string.IsNullOrWhiteSpace(pName)) pName = "Default";
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(() =>
                    {
                        var prefs = BuildCurrentDesktopPrefs(pName);
                        BotProfileManager.SaveProfile(pName, prefs);
                        if (txtProfileName != null) txtProfileName.Text = pName;
                        AppendLog($"[profile] saved '{pName}' from menu.");
                    });
                }
            }
            else if (t == "profile_load")
            {
                string pName = root.TryGetProperty("name", out var pn) && pn.ValueKind == JsonValueKind.String ? pn.GetString() : "Default";
                if (string.IsNullOrWhiteSpace(pName)) pName = "Default";
                var loaded = BotProfileManager.LoadProfile(pName);
                if (loaded != null && IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(() =>
                    {
                        ApplyDesktopPrefs(loaded);
                        if (txtProfileName != null) txtProfileName.Text = pName;
                        AppendLog($"[profile] loaded '{pName}' from menu.");
                    });
                }
                else
                {
                    AppendLog($"[profile] '{pName}' not found.");
                }
            }
            else if (t == "disconnect")
            {
                AppendLog("[menu] disconnect bots requested from in-game menu.");
                menuState = null;
        latestLegPose = null;
        hasCachedLegIk = false;
                lastMenuRoom = null;
                lastMenuDesired = -1;
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(DisconnectAllBots);
                else
                    DisconnectAllBots();
                PushMenuStatusSnapshot();
            }
            else if (t == "local_bot_status")
            {
                bool joined = root.TryGetProperty("joined", out var jEl) && jEl.ValueKind == JsonValueKind.True;
                int actor = root.TryGetProperty("actor", out var aEl) && aEl.TryGetInt32(out int av) ? av : 0;
                int vId = root.TryGetProperty("viewId", out var vEl) && vEl.TryGetInt32(out int vv) ? vv : 0;
                string rm = root.TryGetProperty("room", out var rEl) && rEl.ValueKind == JsonValueKind.String ? (rEl.GetString() ?? "") : "";
                string regMsg = root.TryGetProperty("region", out var rgEl) && rgEl.ValueKind == JsonValueKind.String ? (rgEl.GetString() ?? "") : "";
                if (!string.IsNullOrWhiteSpace(regMsg)) inProcessSlot0Region = regMsg.Trim().ToLowerInvariant();
                inProcessSlot0Joined = joined;
                inProcessSlot0Actor = joined ? actor : 0;
                inProcessSlot0ViewId = joined ? vId : 0;
                if (joined)
                {
                    if (!string.IsNullOrEmpty(rm)) inProcessSlot0Room = rm;
                    inProcessSlot0Active = true;
                    inProcessAuthRefreshCount = 0;
                    inProcessAuthRefreshRoom = inProcessSlot0Room;
                    AppendLog($"[inproc] bot 0 joined \"{rm}\" actor={actor} view={vId} (0ms IPC!)");
                    StartInProcessSlot0Voice(vId, inProcessSlot0Room, inProcessSlot0Region, inProcessSlot0Zone);
                }
                else if (string.Equals(rm, "auth_expired", StringComparison.OrdinalIgnoreCase))
                {
                    StopInProcessSlot0Voice();
                    inProcessSlot0Active = false;
                    AppendLog("[inproc] bot 0 auth expired — refreshing game auth (keeping live Steam session)...");
                    var ms = menuState;
                    if (ms != null && !ms.hold && ms.mode == 120 && !inProcessSlot0Spawning && accounts.Count > 0)
                    {
                        string targetRoom = !string.IsNullOrWhiteSpace(ms.room) ? ms.room : inProcessSlot0Room;
                        if (!string.Equals(inProcessAuthRefreshRoom, targetRoom, StringComparison.OrdinalIgnoreCase))
                        {
                            inProcessAuthRefreshRoom = targetRoom;
                            inProcessAuthRefreshCount = 0;
                        }
                        if (inProcessAuthRefreshCount < 5)
                        {
                            inProcessAuthRefreshCount++;
                            inProcessSlot0Spawning = true;
                            var acc0 = accounts.FirstOrDefault(a =>
                                !string.IsNullOrEmpty(inProcessSlot0Account) &&
                                string.Equals(a.Username, inProcessSlot0Account, StringComparison.OrdinalIgnoreCase))
                                ?? accounts[0];
                            string reg0 = !string.IsNullOrEmpty(ms.regionName) ? NormalizeRegion(ms.regionName) : (ms.region switch { 1 => "us", 2 => "usw", 3 => "eu", _ => "us" });
                            string zone0 = !string.IsNullOrWhiteSpace(ms.zoneName) ? ms.zoneName : "forest";
                            string nick0 = Bot.SanitizeGorillaTagNickname(ms.nickname, "BananaBot");
                            bool joinOnly0 = ms.joinOnly;
                            _ = Task.Run(async () =>
                            {
                                try
                                {
                                    await Task.Delay(250).ConfigureAwait(false);
                                    SteamSession live;
                                    lock (sessionsLock)
                                        liveSessions.TryGetValue(acc0.Username, out live);
                                    if (live != null && !live.IsSignedIn) live = null;
                                    await AuthCache.RefreshGameAuth(acc0, live, m => AppendLog($"[{acc0.Username}] {m}")).ConfigureAwait(false);
                                    await SpawnOneAsync(0, acc0, targetRoom, reg0, zone0, nick0, joinOnly0).ConfigureAwait(false);
                                }
                                finally { inProcessSlot0Spawning = false; }
                            });
                        }
                        else
                        {
                            AppendLog("[inproc] bot 0 auth refresh limit (5) reached for this room.");
                        }
                    }
                }
                else if (string.Equals(rm, "rejoin_needed", StringComparison.OrdinalIgnoreCase))
                {
                    StopInProcessSlot0Voice();
                    inProcessSlot0Active = false;
                    inProcessSlot0Joined = false;
                    var ms = menuState;
                    if (ms != null && !ms.hold && ms.mode == 120 && !inProcessSlot0Spawning && accounts.Count > 0)
                    {
                        string targetRoom = !string.IsNullOrWhiteSpace(ms.room) ? ms.room : inProcessSlot0Room;
                        string reg0 = !string.IsNullOrEmpty(ms.regionName) ? NormalizeRegion(ms.regionName) : (ms.region switch { 1 => "us", 2 => "usw", 3 => "eu", _ => "us" });
                        string zone0 = !string.IsNullOrWhiteSpace(ms.zoneName) ? ms.zoneName : "forest";
                        string nick0 = Bot.SanitizeGorillaTagNickname(ms.nickname, "BananaBot");
                        bool joinOnly0 = ms.joinOnly;
                        var acc0 = accounts.FirstOrDefault(a =>
                            !string.IsNullOrEmpty(inProcessSlot0Account) &&
                            string.Equals(a.Username, inProcessSlot0Account, StringComparison.OrdinalIgnoreCase))
                            ?? accounts[0];
                        double nowRej = Clock.Now;
                        if (nowRej - lastInProcessRejoinLogAt >= 5.0)
                        {
                            lastInProcessRejoinLogAt = nowRej;
                            AppendLog($"[inproc] bot 0 rejoining \"{targetRoom}\" in 0.25s using cached auth...");
                        }
                        inProcessSlot0Spawning = true;
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await Task.Delay(250).ConfigureAwait(false);
                                if (IsDisposed || (menuState != null && menuState.hold)) return;
                                await SpawnOneAsync(0, acc0, targetRoom, reg0, zone0, nick0, joinOnly0).ConfigureAwait(false);
                            }
                            finally { inProcessSlot0Spawning = false; }
                        });
                    }
                }
                else
                {
                    StopInProcessSlot0Voice();
                    if (!string.IsNullOrEmpty(rm)) inProcessSlot0Room = rm;
                    inProcessSlot0Active = false;
                    AppendLog("[inproc] bot 0 disconnected.");
                }
                PushMenuStatusSnapshot();
            }
            else if (t == "quit" || t == "shutdown")
            {
                DisconnectMenuBridge();
            }
        }
        catch (Exception ex)
        {
            double nowErr = Clock.Now;
            if (nowErr - lastMenuParseErrLogAt >= 5.0)
            {
                lastMenuParseErrLogAt = nowErr;
                AppendLog($"[menu] parse error: {ex.Message}");
            }
        }
    }

    private bool HasAnyActiveBot()
    {
        if (inProcessSlot0Active) return true;
        lock (botsLock)
        {
            for (int i = 0; i < bots.Count; i++)
            {
                if (!bots[i].Failed) return true;
            }
        }
        return false;
    }

    private void HandleAdminBotCommand(JsonElement root)
    {
        string cmd = root.TryGetProperty("cmd", out var cEl) && cEl.ValueKind == JsonValueKind.String
            ? (cEl.GetString() ?? "").Trim().ToLowerInvariant()
            : "";
        int actor = root.TryGetProperty("actor", out var aEl) && aEl.TryGetInt32(out int av) ? av : -1;
        float vx = root.TryGetProperty("vx", out var vxEl) && vxEl.TryGetSingle(out float vxf) ? vxf : 0f;
        float vy = root.TryGetProperty("vy", out var vyEl) && vyEl.TryGetSingle(out float vyf) ? vyf : 0f;
        float vz = root.TryGetProperty("vz", out var vzEl) && vzEl.TryGetSingle(out float vzf) ? vzf : 0f;
        float px = root.TryGetProperty("x", out var pxEl) && pxEl.TryGetSingle(out float pxf) ? pxf : 0f;
        float py = root.TryGetProperty("y", out var pyEl) && pyEl.TryGetSingle(out float pyf) ? pyf : 0f;
        float pz = root.TryGetProperty("z", out var pzEl) && pzEl.TryGetSingle(out float pzf) ? pzf : 0f;
        float radius = root.TryGetProperty("radius", out var rEl) && rEl.TryGetSingle(out float rf) ? Math.Clamp(rf, 0.5f, 30f) : 3.8f;
        float power = root.TryGetProperty("power", out var pEl) && pEl.TryGetSingle(out float pwf) ? Math.Clamp(pwf, 2f, 45f) : 22f;
        float strength = root.TryGetProperty("strength", out var sEl) && sEl.TryGetSingle(out float stf) && stf > 0.05f
            ? Math.Clamp(stf, 0.5f, 10f)
            : Math.Clamp(menuState?.punchStrength ?? 1.8f, 0.5f, 10f);
        double now = Clock.Now;

        switch (cmd)
        {
            case "kick_rejoin":
                {
                    Bot victim = null;
                    int slot = -1;
                    string accUser = null;
                    lock (botsLock)
                    {
                        for (int i = 0; i < bots.Count; i++)
                        {
                            if (bots[i].ActorNumber == actor)
                            {
                                victim = bots[i];
                                slot = victim.Slot;
                                botAccountMap.TryGetValue(slot, out accUser);
                                if (!rejoiningSlots.Add(slot)) return;
                                bots.RemoveAt(i);
                                break;
                            }
                        }
                    }
                    if (victim == null) return;
                    try { victim.Leave(); } catch { }
                    AppendLog($"[admin] disconnected bot #{slot} (actor={actor}) — auto-rejoining in 0.25s...");
                    BotAccount acc = accounts.FirstOrDefault(a => string.Equals(a.Username, accUser, StringComparison.OrdinalIgnoreCase))
                        ?? (accounts.Count > 0 ? accounts[Math.Abs(slot) % accounts.Count] : null);
                    if (acc == null)
                    {
                        lock (botsLock) rejoiningSlots.Remove(slot);
                        return;
                    }
                    string room = menuState?.room ?? lastMenuRoom ?? "";
                    string reg = !string.IsNullOrEmpty(menuState?.regionName) ? NormalizeRegion(menuState.regionName) : (lastMenuRegion ?? "us");
                    string zone = !string.IsNullOrEmpty(menuState?.zoneName) ? menuState.zoneName : (lastMenuZone ?? "forest");
                    string nick = Bot.SanitizeGorillaTagNickname(menuState?.nickname, "BananaBot");
                    bool joinOnly = menuState?.joinOnly ?? lastMenuJoinOnly;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(250).ConfigureAwait(false);
                            if (IsDisposed || (menuState != null && menuState.hold)) return;
                            await SpawnOneAsync(slot, acc, room, reg, zone, nick, joinOnly).ConfigureAwait(false);
                        }
                        catch { }
                        finally
                        {
                            lock (botsLock) rejoiningSlots.Remove(slot);
                        }
                    });
                }
                break;

            case "kick_rejoin_all":
                {
                    if (rejoiningAll) return;
                    rejoiningAll = true;
                    List<Bot> snapshot;
                    lock (botsLock)
                    {
                        snapshot = new List<Bot>(bots);
                        bots.Clear();
                        botAccountMap.Clear();
                    }
                    foreach (var b in snapshot)
                    {
                        try { b.Leave(); } catch { }
                    }
                    AppendLog($"[admin] disconnected {snapshot.Count} bot(s) — auto-rejoining in 0.25s...");
                    string room = menuState?.room ?? lastMenuRoom ?? "";
                    string reg = !string.IsNullOrEmpty(menuState?.regionName) ? NormalizeRegion(menuState.regionName) : (lastMenuRegion ?? "us");
                    string zone = !string.IsNullOrEmpty(menuState?.zoneName) ? menuState.zoneName : (lastMenuZone ?? "forest");
                    int desired = Math.Max(1, menuState?.botCount ?? Math.Max(1, snapshot.Count));
                    string nick = Bot.SanitizeGorillaTagNickname(menuState?.nickname, "BananaBot");
                    bool joinOnly = menuState?.joinOnly ?? lastMenuJoinOnly;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(250).ConfigureAwait(false);
                            if (IsDisposed || (menuState != null && menuState.hold)) return;
                            await SpawnPassAsync(room, reg, zone, desired, nick, joinOnly).ConfigureAwait(false);
                        }
                        catch { }
                        finally
                        {
                            rejoiningAll = false;
                        }
                    });
                }
                break;

            case "fling":
            case "punch":
                lock (botsLock)
                {
                    var imp = new V3(vx, vy, vz);
                    for (int i = 0; i < bots.Count; i++)
                    {
                        var b = bots[i];
                        if (actor <= 0 || b.ActorNumber == actor)
                            b.ApplyRagdollImpulse(imp, b.CurrentPos, strength, now);
                    }
                }
                break;

            case "fling_all":
                lock (botsLock)
                {
                    var imp = new V3(vx, vy, vz);
                    for (int i = 0; i < bots.Count; i++)
                        bots[i].ApplyRagdollImpulse(imp, bots[i].CurrentPos, strength, now);
                }
                break;

            case "shockwave":
                lock (botsLock)
                {
                    var origin = new V3(px, py, pz);
                    for (int i = 0; i < bots.Count; i++)
                    {
                        var b = bots[i];
                        V3 bp = b.CurrentPos;
                        float dx = bp.x - origin.x, dy = bp.y - origin.y, dz = bp.z - origin.z;
                        float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (dist > radius) continue;
                        float falloff = 1f - 0.55f * (dist / radius);
                        float hLen = (float)Math.Sqrt(dx * dx + dz * dz);
                        float nx = hLen > 0.05f ? dx / hLen : (float)Math.Cos(b.Slot * 2.1);
                        float nz = hLen > 0.05f ? dz / hLen : (float)Math.Sin(b.Slot * 2.1);
                        float spd = power * falloff;
                        b.ApplyRagdollImpulse(new V3(nx * spd, Math.Max(4.5f, spd * 0.65f), nz * spd), origin, strength, now);
                    }
                }
                break;

            case "tp":
                lock (botsLock)
                {
                    var dst = new V3(px, py, pz);
                    for (int i = 0; i < bots.Count; i++)
                    {
                        if (bots[i].ActorNumber == actor)
                        {
                            bots[i].ApplyAdminTeleport(dst);
                            break;
                        }
                    }
                }
                break;

            case "tp_all":
                lock (botsLock)
                {
                    int n = Math.Max(1, bots.Count);
                    for (int i = 0; i < bots.Count; i++)
                    {
                        double ang = Math.PI * 2.0 * i / n;
                        float off = n > 1 ? 0.55f : 0f;
                        bots[i].ApplyAdminTeleport(new V3(px + (float)Math.Cos(ang) * off, py, pz + (float)Math.Sin(ang) * off));
                    }
                }
                break;

            case "vibrate":
                lock (botsLock)
                {
                    for (int i = 0; i < bots.Count; i++)
                    {
                        if (actor <= 0 || bots[i].ActorNumber == actor)
                            bots[i].TriggerVibrate(now, 1.0);
                    }
                }
                break;

            case "vibrate_all":
                lock (botsLock)
                {
                    for (int i = 0; i < bots.Count; i++)
                        bots[i].TriggerVibrate(now, 1.0);
                }
                break;

            case "freeze_toggle":
                lock (botsLock)
                {
                    for (int i = 0; i < bots.Count; i++)
                    {
                        if (bots[i].ActorNumber == actor)
                        {
                            bots[i].AdminFrozen = !bots[i].AdminFrozen;
                            AppendLog($"[admin] bot #{bots[i].Slot} frozen={bots[i].AdminFrozen}");
                            break;
                        }
                    }
                }
                break;
        }
    }

    private void ReconcileMenuState(BotState s)
    {
        if (s.config != null)
        {
            NormalizeConfig(s.config);
            if (ConfigChanged(Auth.Config, s.config))
            {
                bool authChanged = IsAuthEndpointChanged(Auth.Config, s.config);
                Auth.Config = s.config;
                SaveConfigSilent(s.config);
                BeginInvoke(() => PopulateConfigUi(s.config));
                AppendLog($"[menu] synced game config (appId={s.config.photonAppId} appVersion={s.config.photonAppVersion} deploy={s.config.mothershipDeploymentId})");
                lastMenuRoom = null;
                lastMenuDesired = -1;
                if (authChanged)
                {
                    AppendLog("[menu] auth/Mothership endpoint updated — refreshing PlayFab/Mothership tokens...");
                    AuthCache.ClearGameAuthOnly();
                    _ = AutoSignInSavedAccountsAsync(onlyRetryFailed: false);
                }
                else
                {
                    _ = AutoSignInSavedAccountsAsync(onlyRetryFailed: true);
                }
            }
        }

        if (spawning || rejoiningAll || s.hold) return;
        if (Auth.Config == null || string.IsNullOrEmpty(Auth.Config.photonAppVersion)) return;
        if (accounts.Count == 0) return;

        string room = s.room ?? "";
        string reg = !string.IsNullOrEmpty(s.regionName) ? NormalizeRegion(s.regionName) : (s.region switch { 1 => "us", 2 => "usw", 3 => "eu", _ => "us" });
        string zone = string.IsNullOrEmpty(s.zoneName) ? "forest" : s.zoneName;
        bool joinOnly = s.joinOnly;
        int desired = Math.Min(Math.Max(1, s.botCount), Math.Max(1, accounts.Count));
        string nick = Bot.SanitizeGorillaTagNickname(s.nickname, "BananaBot");

        bool forceSummon = s.summonSeq > 0 && s.summonSeq != lastMenuSummonSeq;
        bool sameRoom = string.Equals(room, lastMenuRoom, StringComparison.OrdinalIgnoreCase)
            && string.Equals(reg, lastMenuRegion, StringComparison.OrdinalIgnoreCase)
            && joinOnly == lastMenuJoinOnly;
        if (!forceSummon && sameRoom && desired == lastMenuDesired && HasAnyActiveBot())
        {
            lastMenuZone = zone;
            // Seamless handoff of Slot 0 between external BotEngine and in-process Gorilla Tag when Mode 120 toggles
            if (s.mode == 120 && menuStream != null && !inProcessSlot0Active && !inProcessSlot0Spawning && accounts.Count > 0)
            {
                inProcessSlot0Spawning = true;
                lock (botsLock)
                {
                    for (int i = bots.Count - 1; i >= 0; i--)
                    {
                        if (bots[i].Slot == 0)
                        {
                            try { bots[i].Leave(); } catch { }
                            bots.RemoveAt(i);
                        }
                    }
                    botAccountMap.Remove(0);
                }
                var acc0 = accounts[0];
                _ = Task.Run(async () =>
                {
                    try { await SpawnOneAsync(0, acc0, room, reg, zone, nick, joinOnly); }
                    finally { inProcessSlot0Spawning = false; }
                });
            }
            else if (s.mode != 120 && inProcessSlot0Active && !inProcessSlot0Spawning && accounts.Count > 0)
            {
                inProcessSlot0Spawning = true;
                StopInProcessSlot0();
                var acc0 = accounts[0];
                _ = Task.Run(async () =>
                {
                    try { await SpawnOneAsync(0, acc0, room, reg, zone, nick, joinOnly); }
                    finally { inProcessSlot0Spawning = false; }
                });
            }
            return;
        }

        if (!forceSummon && sameRoom && desired != lastMenuDesired && HasAnyActiveBot())
        {
            lastMenuDesired = desired;
            lastMenuZone = zone;
            lastMenuSummonSeq = s.summonSeq;
            AppendLog($"[menu] adjust bots -> {desired} in \"{room}\" (keeping joined bots)");
            _ = AdjustBotCountAsync(room, reg, zone, desired, nick, joinOnly);
            return;
        }

        lastMenuRoom = room;
        lastMenuRegion = reg;
        lastMenuDesired = desired;
        lastMenuJoinOnly = joinOnly;
        lastMenuZone = zone;
        lastMenuSummonSeq = s.summonSeq;

        if (IsHandleCreated && !IsDisposed)
        {
            BeginInvoke(() =>
            {
                if (!string.IsNullOrEmpty(room) && txtRoom != null) txtRoom.Text = room;
                if (txtNickname != null && !string.IsNullOrWhiteSpace(nick)) txtNickname.Text = nick;
            });
        }
        AppendLog($"[menu] summon -> room=\"{room}\" region={reg} zone={zone} bots={desired} nick=\"{nick}\" (seq={s.summonSeq})");

        _ = SpawnPassAsync(room, reg, zone, desired, nick, joinOnly);
    }

    private async Task AdjustBotCountAsync(string room, string reg, string zone, int desired, string nickTemplate, bool joinOnly)
    {
        spawning = true;
        try
        {
            var existingSlots = new HashSet<int>();
            var toLeave = new List<Bot>();
            lock (botsLock)
            {
                for (int i = bots.Count - 1; i >= 0; i--)
                {
                    var b = bots[i];
                    if (b.Slot >= desired)
                    {
                        toLeave.Add(b);
                        botAccountMap.Remove(b.Slot);
                        bots.RemoveAt(i);
                    }
                    else
                    {
                        existingSlots.Add(b.Slot);
                    }
                }
            }
            foreach (var b in toLeave)
            {
                try { b.Leave(); } catch { }
            }

            var tasks = new List<Task>();
            for (int slot = 0; slot < desired; slot++)
            {
                if (existingSlots.Contains(slot)) continue;
                var account = accounts[slot % accounts.Count];
                int s = slot;
                tasks.Add(Task.Run(() => SpawnOneAsync(s, account, room, reg, zone, nickTemplate, joinOnly)));
            }
            if (tasks.Count > 0)
                await Task.WhenAll(tasks);
        }
        catch { }
        finally
        {
            spawning = false;
        }
    }

    private static string NormalizeRegion(string r)
    {
        if (string.IsNullOrEmpty(r)) return r;
        int slash = r.IndexOf('/');
        return slash > 0 ? r.Substring(0, slash) : r;
    }

    private static bool ConfigChanged(EngineConfig a, EngineConfig b)
    {
        if (a == null) return true;
        return a.photonAppId != b.photonAppId
            || a.photonVoiceAppId != b.photonVoiceAppId
            || a.photonAppVersion != b.photonAppVersion
            || a.photonVoiceAppVersion != b.photonVoiceAppVersion
            || a.photonAuthAppVersion != b.photonAuthAppVersion
            || a.playfabTitleId != b.playfabTitleId
            || a.authApiBase != b.authApiBase
            || a.mothershipBase != b.mothershipBase
            || a.mothershipEnvId != b.mothershipEnvId
            || a.mothershipDeploymentId != b.mothershipDeploymentId
            || a.steamAppId != b.steamAppId;
    }

    // ─── Config Tab ─────────────────────────────────────────────────────

    private static EngineConfig CreateGorillaTagDefaults() => new()
    {
        photonAppId = "75dc33b5-d5fc-4b4c-bf88-eb70baabe183",
        photonVoiceAppId = "c5fddf06-024c-41f9-81ec-9411dc9c1b27",
        photonAppVersion = "2027prependnewyearyay.live1.1.1.155_2.40",
        photonVoiceAppVersion = "2027prependnewyearyay.live1.1.1.155",
        photonAuthAppVersion = "2027prependnewyearyay.live1.1.1.155",
        playfabTitleId = "63FDD",
        authApiBase = "https://auth-prod.gtag-cf.com",
        mothershipBase = "https://f3e9fb19.prod.aa-mothership.com",
        mothershipEnvId = "7f3a99dd-5598-4725-98cf-6538d28feb9f",
        mothershipDeploymentId = "629d42fe-696a-42f5-aebf-790674eadd35",
        steamAppId = "1533390"
    };

    internal static EngineConfig CreateGorillaTagDefaultsForTest() => CreateGorillaTagDefaults();

    internal static bool IsAuthEndpointChanged(EngineConfig a, EngineConfig b)
    {
        if (a == null || b == null) return true;
        return !string.Equals(a.mothershipDeploymentId, b.mothershipDeploymentId, StringComparison.Ordinal)
            || !string.Equals(a.mothershipEnvId, b.mothershipEnvId, StringComparison.Ordinal)
            || !string.Equals(a.mothershipBase, b.mothershipBase, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(a.playfabTitleId, b.playfabTitleId, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(a.authApiBase, b.authApiBase, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool UpgradeStaleConfigIfNeeded(EngineConfig cfg)
    {
        if (cfg == null) return false;
        var def = CreateGorillaTagDefaults();
        bool upgraded = false;

        int defMinor2 = ParseMinor2Build(def.photonAppVersion);
        int curMinor2 = ParseMinor2Build(cfg.photonAppVersion);
        bool isOldVer = (curMinor2 > 0 && defMinor2 > 0 && curMinor2 < defMinor2)
            || (!string.IsNullOrEmpty(cfg.photonAppVersion) && cfg.photonAppVersion.Contains("crossprependplay", StringComparison.OrdinalIgnoreCase))
            || string.IsNullOrWhiteSpace(cfg.photonAppVersion);
        if (isOldVer)
        {
            cfg.photonAppVersion = def.photonAppVersion;
            cfg.photonVoiceAppVersion = def.photonVoiceAppVersion;
            cfg.photonAuthAppVersion = def.photonAuthAppVersion;
            upgraded = true;
        }
        if (string.IsNullOrWhiteSpace(cfg.mothershipDeploymentId)
            || string.Equals(cfg.mothershipDeploymentId, "5390a772-3c20-4329-9266-6a822867c42e", StringComparison.OrdinalIgnoreCase))
        {
            cfg.mothershipDeploymentId = def.mothershipDeploymentId;
            upgraded = true;
        }
        if (string.IsNullOrWhiteSpace(cfg.photonAppId)) { cfg.photonAppId = def.photonAppId; upgraded = true; }
        if (string.IsNullOrWhiteSpace(cfg.photonVoiceAppId)) { cfg.photonVoiceAppId = def.photonVoiceAppId; upgraded = true; }
        if (string.IsNullOrWhiteSpace(cfg.playfabTitleId)) { cfg.playfabTitleId = def.playfabTitleId; upgraded = true; }
        if (string.IsNullOrWhiteSpace(cfg.authApiBase)) { cfg.authApiBase = def.authApiBase; upgraded = true; }
        if (string.IsNullOrWhiteSpace(cfg.mothershipBase)) { cfg.mothershipBase = def.mothershipBase; upgraded = true; }
        if (string.IsNullOrWhiteSpace(cfg.mothershipEnvId)) { cfg.mothershipEnvId = def.mothershipEnvId; upgraded = true; }
        return upgraded;
    }

    private static int ParseMinor2Build(string appVersion)
    {
        if (string.IsNullOrWhiteSpace(appVersion)) return -1;
        string stripped = Auth.StripPunVersion(appVersion);
        var m = System.Text.RegularExpressions.Regex.Match(stripped, @"\.(\d+)\.(\d+)\.(\d+)$");
        if (m.Success && int.TryParse(m.Groups[3].Value, out int build))
            return build;
        return -1;
    }

    private void SaveConfigSilent(EngineConfig cfg)
    {
        if (cfg == null) return;
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(configPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(configPath, JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    internal static void NormalizeConfig(EngineConfig cfg)
    {
        if (cfg == null) return;
        if (string.IsNullOrEmpty(cfg.steamAppId)) cfg.steamAppId = "1533390";
        if (!string.IsNullOrEmpty(cfg.photonAppVersion))
        {
            if (string.IsNullOrEmpty(cfg.photonAuthAppVersion))
                cfg.photonAuthAppVersion = Auth.StripPunVersion(cfg.photonAppVersion);
            else
                cfg.photonAuthAppVersion = Auth.StripPunVersion(cfg.photonAuthAppVersion);

            cfg.photonAppVersion = Auth.EnsurePunVersion(cfg.photonAppVersion);
        }
        // PhotonVoiceNetwork uses AppVersion without "_2.40" (PUN suffix puts bots in an isolated voice pool).
        string rawVoiceVer = !string.IsNullOrEmpty(cfg.photonVoiceAppVersion) ? cfg.photonVoiceAppVersion : cfg.photonAppVersion;
        if (!string.IsNullOrEmpty(rawVoiceVer))
            cfg.photonVoiceAppVersion = Auth.StripPunVersion(rawVoiceVer);
    }

    private void LoadConfigFromDisk(bool quiet)
    {
        string[] candidates =
        {
            configPath
        };

        foreach (string path in candidates)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                var cfg = JsonSerializer.Deserialize<EngineConfig>(File.ReadAllText(path));
                if (cfg != null)
                {
                    bool upgraded = UpgradeStaleConfigIfNeeded(cfg);
                    NormalizeConfig(cfg);
                    Auth.Config = cfg;
                    if (upgraded)
                    {
                        SaveConfigSilent(cfg);
                        AppendLog($"[config] auto-upgraded stale config -> {cfg.photonAppVersion} (deploy={cfg.mothershipDeploymentId})");
                    }
                    PopulateConfigUi(cfg);
                    AppendLog($"[config] loaded {path}");
                    return;
                }
            }
            catch (Exception ex)
            {
                if (!quiet)
                    MessageBox.Show(this, $"Failed to load config:\n{ex.Message}", "Config Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        Auth.Config = CreateGorillaTagDefaults();
        PopulateConfigUi(Auth.Config);
        AppendLog("[config] initialized with Gorilla Tag defaults.");
    }

    private void PopulateConfigUi(EngineConfig cfg)
    {
        if (cfg == null) return;
        txtCfgPhotonAppId.Text = cfg.photonAppId ?? "";
        txtCfgPhotonVoiceAppId.Text = cfg.photonVoiceAppId ?? "";
        txtCfgPhotonAppVersion.Text = cfg.photonAppVersion ?? "";
        txtCfgPhotonVoiceAppVersion.Text = cfg.photonVoiceAppVersion ?? "";
        txtCfgPhotonAuthAppVersion.Text = cfg.photonAuthAppVersion ?? "";
        txtCfgPlayfabTitleId.Text = cfg.playfabTitleId ?? "";
        txtCfgAuthApiBase.Text = cfg.authApiBase ?? "";
        txtCfgMothershipBase.Text = cfg.mothershipBase ?? "";
        txtCfgMothershipEnvId.Text = cfg.mothershipEnvId ?? "";
        txtCfgMothershipDeploymentId.Text = cfg.mothershipDeploymentId ?? "";
        txtCfgSteamAppId.Text = string.IsNullOrEmpty(cfg.steamAppId) ? "1533390" : cfg.steamAppId;
    }

    private void ApplyConfigFromUi()
    {
        Auth.Config = new EngineConfig
        {
            photonAppId = txtCfgPhotonAppId.Text.Trim(),
            photonVoiceAppId = txtCfgPhotonVoiceAppId.Text.Trim(),
            photonAppVersion = txtCfgPhotonAppVersion.Text.Trim(),
            photonVoiceAppVersion = txtCfgPhotonVoiceAppVersion.Text.Trim(),
            photonAuthAppVersion = txtCfgPhotonAuthAppVersion.Text.Trim(),
            playfabTitleId = txtCfgPlayfabTitleId.Text.Trim(),
            authApiBase = txtCfgAuthApiBase.Text.Trim(),
            mothershipBase = txtCfgMothershipBase.Text.Trim(),
            mothershipEnvId = txtCfgMothershipEnvId.Text.Trim(),
            mothershipDeploymentId = txtCfgMothershipDeploymentId.Text.Trim(),
            steamAppId = string.IsNullOrWhiteSpace(txtCfgSteamAppId.Text) ? "1533390" : txtCfgSteamAppId.Text.Trim()
        };
    }

    private bool ValidateGameConfig(out string missing)
    {
        var c = Auth.Config;
        var list = new List<string>();
        if (c == null)
        {
            missing = "All config fields";
            return false;
        }
        if (string.IsNullOrEmpty(c.photonAppId)) list.Add("photonAppId");
        if (string.IsNullOrEmpty(c.photonAppVersion)) list.Add("photonAppVersion");
        if (string.IsNullOrEmpty(c.playfabTitleId)) list.Add("playfabTitleId");
        if (string.IsNullOrEmpty(c.authApiBase)) list.Add("authApiBase");
        if (string.IsNullOrEmpty(c.mothershipBase)) list.Add("mothershipBase");
        if (string.IsNullOrEmpty(c.mothershipEnvId)) list.Add("mothershipEnvId");
        if (string.IsNullOrEmpty(c.mothershipDeploymentId)) list.Add("mothershipDeploymentId");

        missing = string.Join(", ", list);
        return list.Count == 0;
    }

    private void BrowseAndLoadConfig()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Load config.json",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var cfg = JsonSerializer.Deserialize<EngineConfig>(File.ReadAllText(dlg.FileName));
            if (cfg != null)
            {
                NormalizeConfig(cfg);
                Auth.Config = cfg;
                PopulateConfigUi(cfg);
                AppendLog($"[config] loaded {dlg.FileName}");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not read config.json:\n{ex.Message}", "Config Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveConfigToDisk()
    {
        try
        {
            ApplyConfigFromUi();
            var dir = Path.GetDirectoryName(Path.GetFullPath(configPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(configPath, JsonSerializer.Serialize(Auth.Config, new JsonSerializerOptions { WriteIndented = true }));
            AppendLog($"[config] saved {configPath}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save config.json:\n{ex.Message}", "Config Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ─── Logging & Cleanup ──────────────────────────────────────────────

    private void AppendFileLog(string batch)
    {
        if (string.IsNullOrEmpty(batch)) return;
        try
        {
            lock (fileLogLock)
            {
                string path = FileLogPath;
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
                {
                    string[] lines = File.ReadAllLines(path);
                    int keep = Math.Min(lines.Length, 400);
                    File.WriteAllLines(path, lines[(lines.Length - keep)..]);
                }
                File.AppendAllText(path, batch);
            }
        }
        catch { }
    }

    private void AppendLog(string msg)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        pendingFileLogs.Enqueue(line);
        while (pendingFileLogs.Count > 2000 && pendingFileLogs.TryDequeue(out _)) { }
        pendingUiLogs.Enqueue(line);
        while (pendingUiLogs.Count > 1500 && pendingUiLogs.TryDequeue(out _)) { }
    }

    private void FlushPendingLogs()
    {
        if (!pendingFileLogs.IsEmpty)
        {
            var fb = new StringBuilder();
            while (pendingFileLogs.TryDequeue(out string fl))
                fb.Append(fl);
            if (fb.Length > 0)
                AppendFileLog(fb.ToString());
        }

        if (IsDisposed || !IsHandleCreated || rtbLog == null || rtbLog.IsDisposed) return;
        if (pendingUiLogs.IsEmpty) return;

        var drained = new List<string>();
        var ub = new StringBuilder();
        while (pendingUiLogs.TryDequeue(out string ul))
        {
            drained.Add(ul);
            ub.Append(ul);
        }
        if (drained.Count == 0) return;

        rtbLog.AppendText(ub.ToString());
        if (rtbLog.Lines.Length > 1000)
        {
            int cut = rtbLog.GetFirstCharIndexFromLine(200);
            if (cut > 0) rtbLog.Text = rtbLog.Text.Substring(cut);
        }
        rtbLog.SelectionStart = rtbLog.TextLength;
        rtbLog.ScrollToCaret();

        if (menuStream != null)
        {
            int start = Math.Max(0, drained.Count - 16);
            for (int i = start; i < drained.Count; i++)
                SendMenuJson(JsonSerializer.Serialize(new { t = "log", msg = drained[i].TrimEnd('\r', '\n') }));
        }
    }

    private GroupBox MakeSbGroupBox(string title, int x, int y, int w, int h) => new GroupBox
    {
        Text = title,
        Location = new Point(x, y),
        Size = new Size(w, h),
        BackColor = BgPanel,
        ForeColor = FgText
    };

    private void BuildSoundboardTab(TabPage tab)
    {
        int x = 10, y = 10;
        var grpFolder = MakeSbGroupBox("Sounds Folder (.mp3, .wav, .ogg, .aiff — Subfolders = Categories)", x, y, 760, 74);
        tab.Controls.Add(grpFolder);

        txtSbFolder = new TextBox
        {
            Location = new Point(12, 26),
            Size = new Size(340, 24),
            ReadOnly = true,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        grpFolder.Controls.Add(txtSbFolder);

        var btnOpen = MakeButton("Open Folder", 360, 24, 96, 26, AccentBlue);
        btnOpen.Click += (_, _) =>
        {
            try
            {
                string f = SoundboardLibrary.FolderPath;
                if (!Directory.Exists(f)) Directory.CreateDirectory(f);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = f, UseShellExecute = true });
            }
            catch (Exception ex) { AppendLog($"[soundboard] could not open folder: {ex.Message}"); }
        };
        grpFolder.Controls.Add(btnOpen);

        var btnChange = MakeButton("Change...", 462, 24, 84, 26, BgInput);
        btnChange.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Choose Soundboard Folder (.mp3, .wav, .ogg, .aiff)",
                SelectedPath = SoundboardLibrary.FolderPath
            };
            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
            {
                SoundboardLibrary.SetFolder(dlg.SelectedPath);
                AppendLog($"[soundboard] folder changed -> {dlg.SelectedPath}");
            }
        };
        grpFolder.Controls.Add(btnChange);

        var btnAdd = MakeButton("Add Files...", 552, 24, 96, 26, AccentGreen);
        btnAdd.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Add Sound Files To Soundboard",
                Filter = "Audio Files (*.mp3;*.wav;*.ogg;*.aiff;*.aif)|*.mp3;*.wav;*.ogg;*.aiff;*.aif|All Files (*.*)|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                string destDir = SoundboardLibrary.FolderPath;
                int added = 0;
                foreach (string src in dlg.FileNames)
                {
                    try
                    {
                        string dst = Path.Combine(destDir, Path.GetFileName(src));
                        File.Copy(src, dst, overwrite: true);
                        added++;
                    }
                    catch (Exception ex) { AppendLog($"[soundboard] copy failed: {ex.Message}"); }
                }
                if (added > 0)
                {
                    AppendLog($"[soundboard] added {added} audio file(s) to {destDir}");
                    SoundboardLibrary.Refresh();
                }
            }
        };
        grpFolder.Controls.Add(btnAdd);

        var btnRefresh = MakeButton("Refresh", 654, 24, 90, 26, BgInput);
        btnRefresh.Click += (_, _) => SoundboardLibrary.Refresh();
        grpFolder.Controls.Add(btnRefresh);

        y += 82;
        var grpCtrl = MakeSbGroupBox("Playback Through Bot Microphones", x, y, 760, 86);
        tab.Controls.Add(grpCtrl);

        var btnPlay = MakeButton("▶ Play Selected", 12, 24, 130, 28, AccentGreen);
        btnPlay.Click += (_, _) => PlaySelectedSoundboardEntry();
        grpCtrl.Controls.Add(btnPlay);

        var btnStop = MakeButton("■ Stop All", 150, 24, 96, 28, AccentRed);
        btnStop.Click += (_, _) =>
        {
            SoundboardLibrary.StopAll();
            UpdateSoundboardNowPlayingLabel();
            SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
        };
        grpCtrl.Controls.Add(btnStop);

        chkSbLoop = new CheckBox { Text = "Loop", Location = new Point(260, 28), Size = new Size(58, 22), ForeColor = FgText, BackColor = BgPanel };
        chkSbLoop.CheckedChanged += (_, _) => SaveSoundboardControls();
        grpCtrl.Controls.Add(chkSbLoop);

        chkSbOverlap = new CheckBox { Text = "Overlap", Location = new Point(322, 28), Size = new Size(74, 22), ForeColor = FgText, BackColor = BgPanel };
        chkSbOverlap.CheckedChanged += (_, _) => SaveSoundboardControls();
        grpCtrl.Controls.Add(chkSbOverlap);

        chkSbHearLocal = new CheckBox { Text = "Hear Locally", Location = new Point(400, 28), Size = new Size(98, 22), ForeColor = FgText, BackColor = BgPanel };
        chkSbHearLocal.CheckedChanged += (_, _) => SaveSoundboardControls();
        grpCtrl.Controls.Add(chkSbHearLocal);

        grpCtrl.Controls.Add(MakeLabel("Vol %:", 506, 29, 44));
        numSbVol = new NumericUpDown
        {
            Location = new Point(550, 26),
            Size = new Size(58, 24),
            Minimum = 10,
            Maximum = 200,
            Increment = 10,
            Value = 100,
            BackColor = BgInput,
            ForeColor = FgText
        };
        numSbVol.ValueChanged += (_, _) => SaveSoundboardControls();
        grpCtrl.Controls.Add(numSbVol);

        grpCtrl.Controls.Add(MakeLabel("Spd:", 618, 29, 34));
        numSbSpeed = new NumericUpDown
        {
            Location = new Point(654, 26),
            Size = new Size(64, 24),
            DecimalPlaces = 2,
            Minimum = 0.50M,
            Maximum = 2.00M,
            Increment = 0.10M,
            Value = 1.00M,
            BackColor = BgInput,
            ForeColor = FgText
        };
        numSbSpeed.ValueChanged += (_, _) => SaveSoundboardControls();
        grpCtrl.Controls.Add(numSbSpeed);

        lblSbNowPlaying = new Label
        {
            Text = "Idle — Double-click any sound below to play through all bots' mics.",
            Location = new Point(12, 58),
            Size = new Size(730, 20),
            ForeColor = FgMuted,
            BackColor = BgPanel
        };
        grpCtrl.Controls.Add(lblSbNowPlaying);

        y += 94;
        var grpList = MakeSbGroupBox("Sound Clips", x, y, 760, 250);
        tab.Controls.Add(grpList);

        grpList.Controls.Add(MakeLabel("Search:", 12, 25, 54));
        txtSbSearch = new TextBox
        {
            Location = new Point(68, 22),
            Size = new Size(340, 23),
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        txtSbSearch.TextChanged += (_, _) => PopulateSoundboardListView();
        grpList.Controls.Add(txtSbSearch);

        grpList.Controls.Add(MakeLabel("Category:", 424, 25, 64));
        cmbSbCategory = new ComboBox
        {
            Location = new Point(492, 22),
            Size = new Size(254, 23),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbSbCategory.SelectedIndexChanged += (_, _) => PopulateSoundboardListView();
        grpList.Controls.Add(cmbSbCategory);

        lvSoundboard = new ListView
        {
            Location = new Point(12, 52),
            Size = new Size(734, 186),
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        lvSoundboard.Columns.Add("Name", 390);
        lvSoundboard.Columns.Add("Category", 160);
        lvSoundboard.Columns.Add("Format", 72);
        lvSoundboard.Columns.Add("Size", 86);
        lvSoundboard.DoubleClick += (_, _) => PlaySelectedSoundboardEntry();
        grpList.Controls.Add(lvSoundboard);
    }

    private void OnSoundboardCatalogChanged()
    {
        if (IsHandleCreated && !IsDisposed)
            try { BeginInvoke(RefreshSoundboardUi); } catch { }
        SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
    }

    private void RefreshSoundboardUi()
    {
        if (txtSbFolder == null || cmbSbCategory == null || lvSoundboard == null) return;
        txtSbFolder.Text = SoundboardLibrary.FolderPath;
        SyncSoundboardControlsFromConfig();

        string prevCat = cmbSbCategory.SelectedItem as string ?? "All Categories";
        suppressSbEvents = true;
        cmbSbCategory.Items.Clear();
        cmbSbCategory.Items.Add("All Categories");
        foreach (string cat in SoundboardLibrary.GetCategories())
            cmbSbCategory.Items.Add(cat);
        int idx = cmbSbCategory.Items.IndexOf(prevCat);
        cmbSbCategory.SelectedIndex = idx >= 0 ? idx : 0;
        suppressSbEvents = false;

        PopulateSoundboardListView();
        UpdateSoundboardNowPlayingLabel();
    }

    private void SyncSoundboardControlsFromConfig()
    {
        if (chkSbLoop == null) return;
        var cfg = SoundboardLibrary.Config;
        suppressSbEvents = true;
        chkSbLoop.Checked = cfg.Loop;
        chkSbOverlap.Checked = cfg.Overlap;
        chkSbHearLocal.Checked = cfg.HearLocally;
        numSbVol.Value = Math.Clamp((int)Math.Round(cfg.Volume * 100f), (int)numSbVol.Minimum, (int)numSbVol.Maximum);
        numSbSpeed.Value = Math.Clamp((decimal)cfg.Speed, numSbSpeed.Minimum, numSbSpeed.Maximum);
        suppressSbEvents = false;
    }

    private void SaveSoundboardControls()
    {
        if (suppressSbEvents) return;
        SoundboardLibrary.UpdateSettings(
            volume: (float)numSbVol.Value / 100f,
            speed: (float)numSbSpeed.Value,
            loop: chkSbLoop.Checked,
            overlap: chkSbOverlap.Checked,
            hearLocally: chkSbHearLocal.Checked);
        SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
    }

    private void PopulateSoundboardListView()
    {
        if (lvSoundboard == null) return;
        string q = (txtSbSearch?.Text ?? "").Trim().ToLowerInvariant();
        string selCat = cmbSbCategory?.SelectedIndex > 0 ? cmbSbCategory.SelectedItem as string : null;

        lvSoundboard.BeginUpdate();
        lvSoundboard.Items.Clear();
        foreach (var e in SoundboardLibrary.GetSnapshot())
        {
            if (selCat != null && !string.Equals(e.Category, selCat, StringComparison.OrdinalIgnoreCase)) continue;
            if (q.Length > 0 && !e.Name.ToLowerInvariant().Contains(q) && !e.Category.ToLowerInvariant().Contains(q)) continue;
            string kb = e.SizeBytes >= 1024 * 1024 ? $"{e.SizeBytes / 1048576.0:F1} MB" : $"{Math.Max(1, e.SizeBytes / 1024)} KB";
            var item = new ListViewItem(new[] { e.Name, e.Category, e.Extension, kb }) { Tag = e.Index };
            lvSoundboard.Items.Add(item);
        }
        lvSoundboard.EndUpdate();
    }

    private void PlaySelectedSoundboardEntry()
    {
        if (lvSoundboard == null || lvSoundboard.SelectedItems.Count == 0) return;
        if (lvSoundboard.SelectedItems[0].Tag is not int idx) return;
        SoundboardLibrary.PlayIndex(idx,
            onError: err => AppendLog($"[soundboard] {err}"),
            onStarted: () =>
            {
                SendMenuJson(SoundboardLibrary.BuildMenuCatalogJson());
                if (IsHandleCreated && !IsDisposed) BeginInvoke(UpdateSoundboardNowPlayingLabel);
            });
    }

    private void UpdateSoundboardNowPlayingLabel()
    {
        if (lblSbNowPlaying == null) return;
        string cur = SoundboardLibrary.NowPlayingName;
        int tracks = MicPipeline.ActiveSoundboardTrackCount;
        if (tracks > 0 || !string.IsNullOrEmpty(cur))
        {
            lblSbNowPlaying.ForeColor = Color.FromArgb(110, 235, 155);
            lblSbNowPlaying.Text = $"Playing ({Math.Max(1, tracks)}): {cur}";
        }
        else
        {
            lblSbNowPlaying.ForeColor = FgMuted;
            lblSbNowPlaying.Text = $"Idle — {SoundboardLibrary.GetSnapshot().Length} clip(s) loaded. Double-click to play through bot mics.";
        }
    }

    private bool suppressDesktopPrefsSave;
    private static string DesktopPrefsPath => Path.Combine(AppContext.BaseDirectory, "bot_prefs.json");

    private void LoadDesktopPrefs()
    {
        try
        {
            var prefs = BotDesktopPrefs.Load(DesktopPrefsPath);
            if (prefs != null) ApplyDesktopPrefs(prefs);
        }
        catch { }
    }

    private void ApplyDesktopPrefs(BotDesktopPrefs prefs)
    {
        if (prefs == null) return;
        try
        {
            suppressDesktopPrefsSave = true;
            suppressBotCountEvent = true;
            suppressPoseUiEvents = true;
            if (numBotCount != null && prefs.BotCount > 0)
            {
                numBotCount.Value = Math.Clamp(prefs.BotCount, (int)numBotCount.Minimum, (int)numBotCount.Maximum);
                userEditedBotCount = true;
            }
            if (txtNickname != null && !string.IsNullOrWhiteSpace(prefs.Nickname))
                txtNickname.Text = prefs.Nickname.Trim();
            customColorR = Math.Clamp(prefs.ColorR, 0f, 1f);
            customColorG = Math.Clamp(prefs.ColorG, 0f, 1f);
            customColorB = Math.Clamp(prefs.ColorB, 0f, 1f);
            if (btnPickColor != null)
            {
                var col = Color.FromArgb(
                    Math.Clamp((int)Math.Round(customColorR * 255f), 0, 255),
                    Math.Clamp((int)Math.Round(customColorG * 255f), 0, 255),
                    Math.Clamp((int)Math.Round(customColorB * 255f), 0, 255));
                btnPickColor.BackColor = col;
                btnPickColor.ForeColor = (col.R * 0.299 + col.G * 0.587 + col.B * 0.114) > 150 ? Color.Black : Color.White;
            }
            if (cmbColorMode != null && prefs.ColorMode >= 0 && prefs.ColorMode < cmbColorMode.Items.Count)
                cmbColorMode.SelectedIndex = prefs.ColorMode;
            if (numOrbitRadius != null && prefs.OrbitRadius >= (int)numOrbitRadius.Minimum && prefs.OrbitRadius <= (int)numOrbitRadius.Maximum)
                numOrbitRadius.Value = prefs.OrbitRadius;
            if (numOrbitYOffset != null)
                numOrbitYOffset.Value = Math.Clamp((decimal)prefs.OrbitYOffset, numOrbitYOffset.Minimum, numOrbitYOffset.Maximum);
            if (cmbMode != null && prefs.Mode >= 0)
            {
                int mIdx = ComboIndexFromModeId(prefs.Mode);
                if (mIdx >= 0 && mIdx < cmbMode.Items.Count) cmbMode.SelectedIndex = mIdx;
            }
            if (cmbVoiceFilter != null && prefs.VoiceFilter >= 0 && prefs.VoiceFilter < cmbVoiceFilter.Items.Count)
                cmbVoiceFilter.SelectedIndex = prefs.VoiceFilter;
            MicPipeline.VoiceFilterMode = Math.Clamp(prefs.VoiceFilter, 0, MicPipeline.VoiceFilterLabels.Length - 1);
            desktopBridgeSlope = Math.Clamp(prefs.BridgeSlope, 0f, 0.75f);
            desktopCustomOffsets = prefs.CustomFormationOffsets;
            SoundboardLibrary.UpdateSettings(
                volume: Math.Clamp(prefs.SoundboardVolume > 0.01f ? prefs.SoundboardVolume : 1.0f, 0.05f, 2.5f),
                speed: Math.Clamp(prefs.SoundboardSpeed > 0.05f ? prefs.SoundboardSpeed : 1.0f, 0.4f, 2.5f),
                save: false);
            AiBotBrain.Config.ListenLobby = prefs.AiListenEnabled;
            AiBotBrain.Config.ListenMode = Math.Clamp(prefs.AiListenMode, 0, 2);
            if (txtProfileName != null && !string.IsNullOrWhiteSpace(prefs.ProfileName))
                txtProfileName.Text = prefs.ProfileName;
            SyncUiStateSnapshot();
        }
        catch { }
        finally
        {
            suppressDesktopPrefsSave = false;
            suppressBotCountEvent = false;
            suppressPoseUiEvents = false;
        }
    }

    private static int ModeIdFromComboIndex(int idx) => idx >= 94 ? 125 + (idx - 94) : Math.Max(0, idx);
    private static int ComboIndexFromModeId(int modeId) => (modeId >= 125 && modeId <= 137) ? 94 + (modeId - 125) : Math.Max(0, modeId);

    private BotDesktopPrefs BuildCurrentDesktopPrefs(string profileName = null) => new BotDesktopPrefs
    {
        ProfileName = string.IsNullOrWhiteSpace(profileName) ? (string.IsNullOrWhiteSpace(txtProfileName?.Text) ? "Default" : txtProfileName.Text.Trim()) : profileName.Trim(),
        BotCount = numBotCount != null ? Math.Max(1, (int)numBotCount.Value) : 4,
        Nickname = txtNickname != null && !string.IsNullOrWhiteSpace(txtNickname.Text) ? txtNickname.Text.Trim() : "BananaBot",
        ColorMode = cmbColorMode != null ? Math.Max(0, cmbColorMode.SelectedIndex) : 0,
        ColorR = customColorR,
        ColorG = customColorG,
        ColorB = customColorB,
        Mode = cmbMode != null ? ModeIdFromComboIndex(cmbMode.SelectedIndex) : 0,
        OrbitRadius = numOrbitRadius != null ? (int)numOrbitRadius.Value : 3,
        OrbitYOffset = numOrbitYOffset != null ? (float)numOrbitYOffset.Value : 0f,
        WalkSpeed = 6,
        OrbitSpeed = 6,
        VoiceFilter = cmbVoiceFilter != null ? Math.Max(0, cmbVoiceFilter.SelectedIndex) : MicPipeline.VoiceFilterMode,
        SoundboardVolume = SoundboardLibrary.Config.Volume,
        SoundboardSpeed = SoundboardLibrary.Config.Speed,
        AiListenEnabled = AiBotBrain.Config.ListenLobby,
        AiListenMode = AiBotBrain.Config.ListenMode,
        BridgeSlope = desktopBridgeSlope,
        CustomFormationOffsets = desktopCustomOffsets
    };

    private void SaveDesktopPrefs()
    {
        if (suppressDesktopPrefsSave) return;
        try
        {
            BotDesktopPrefs.Save(DesktopPrefsPath, BuildCurrentDesktopPrefs());
        }
        catch { }
    }

    private void OnFormClosing(object sender, FormClosingEventArgs e)
    {
        try { BotAccount.OnLocalAccountJsonWritten = null; } catch { }
        try
        {
            if (accountsWatcher != null)
            {
                accountsWatcher.EnableRaisingEvents = false;
                accountsWatcher.Dispose();
                accountsWatcher = null;
            }
        }
        catch { }
        try
        {
            if (accountsReloadDebounceTimer != null)
            {
                accountsReloadDebounceTimer.Stop();
                accountsReloadDebounceTimer.Dispose();
                accountsReloadDebounceTimer = null;
            }
        }
        catch { }
        try { BotAccount.SaveAllJson(accountsDir, accounts); } catch { }
        try { SaveDesktopPrefs(); } catch { }
        try { FlushPendingLogs(); } catch { }
        try { uiRefreshTimer?.Stop(); } catch { }
        try { autoLinkCts?.Cancel(); } catch { }
        try { autoLinkCts?.Dispose(); } catch { }
        try { autoLoginCts?.Cancel(); } catch { }
        try { autoLoginCts?.Dispose(); } catch { }
        try { loginCts?.Cancel(); } catch { }
        try { tickCts?.Cancel(); } catch { }
        try { menuCts?.Cancel(); } catch { }
        lock (menuWriteLock)
        {
            try { menuTcp?.Close(); } catch { }
            menuTcp = null;
            menuStream = null;
        }

        BotDeckHttpServer.Stop();
        EmoteAudioPlayer.Stop();
        SoundboardLibrary.CatalogChanged -= OnSoundboardCatalogChanged;
        SoundboardLibrary.Dispose();
        WindowsMicCapture.Stop();
        lock (botsLock)
        {
            foreach (var b in bots) { try { b.Leave(); } catch { } }
            bots.Clear();
        }
        LobbyTracker.Clear();
        VoiceRelay.Clear();
        MicPipeline.Clear();
        grabCoordinator.Clear();
        List<SteamSession> toDispose;
        lock (sessionsLock)
        {
            toDispose = new List<SteamSession>(liveSessions.Values);
            liveSessions.Clear();
            accountStatusNotes.Clear();
        }
        foreach (var sess in toDispose)
        {
            try { sess.Dispose(); } catch { }
        }
        AuthCache.DisposeAll();
    }

    private void SendMenuFeatureAction(string featureId, string action = "primary", int dropdownIndex = -1)
    {
        if (string.IsNullOrWhiteSpace(featureId)) return;
        if (menuStream == null)
        {
            AppendLog($"[menu] not linked -- cannot run '{featureId}'. Launch Gorilla Tag with Banana_Botter_Menu.dll.");
            return;
        }
        var payload = new { t = "menu_feat", fid = featureId, act = string.IsNullOrEmpty(action) ? "primary" : action, didx = dropdownIndex };
        SendMenuJson(JsonSerializer.Serialize(payload));
        AppendLog($"[menu] triggered feature '{featureId}' ({action}{(dropdownIndex >= 0 ? $" #{dropdownIndex}" : "")})");
    }

    private void BuildInGameMenuTab(TabPage tab)
    {
        var topPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = BgPanel,
            Padding = new Padding(0, 2, 0, 2)
        };
        topPanel.Controls.Add(new Label { Text = "Tab:", AutoSize = true, ForeColor = FgMuted, Margin = new Padding(2, 7, 2, 0) });
        cmbMenuTabFilter = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 96,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbMenuTabFilter.Items.AddRange(new object[] { "All", "Home", "Bots", "Poses", "Players", "Setup", "Admin", "Beta" });
        cmbMenuTabFilter.SelectedIndex = 0;
        cmbMenuTabFilter.SelectedIndexChanged += (_, _) => { if (!suppressMenuFilterEvents) RefreshInGameMenuList(); };
        topPanel.Controls.Add(cmbMenuTabFilter);

        topPanel.Controls.Add(new Label { Text = "Cat:", AutoSize = true, ForeColor = FgMuted, Margin = new Padding(8, 7, 2, 0) });
        cmbMenuCatFilter = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 115,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat
        };
        cmbMenuCatFilter.Items.Add("All");
        cmbMenuCatFilter.SelectedIndex = 0;
        cmbMenuCatFilter.SelectedIndexChanged += (_, _) => { if (!suppressMenuFilterEvents) RefreshInGameMenuList(); };
        topPanel.Controls.Add(cmbMenuCatFilter);

        txtMenuSearch = new TextBox
        {
            Width = 155,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "Search features...",
            Margin = new Padding(8, 4, 4, 0)
        };
        txtMenuSearch.TextChanged += (_, _) => { if (!suppressMenuFilterEvents) RefreshInGameMenuList(); };
        topPanel.Controls.Add(txtMenuSearch);

        var btnRefresh = new Button
        {
            Text = "Refresh",
            Width = 70,
            Height = 25,
            BackColor = AccentBlue,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(4, 2, 4, 0)
        };
        btnRefresh.FlatAppearance.BorderSize = 0;
        btnRefresh.Click += (_, _) => SendMenuJson("{\"t\":\"menu_catalog_req\"}");
        topPanel.Controls.Add(btnRefresh);

        lblMenuCatStatus = new Label
        {
            Text = "Link to game menu to control all features",
            AutoSize = true,
            ForeColor = FgMuted,
            Margin = new Padding(6, 7, 2, 0)
        };
        topPanel.Controls.Add(lblMenuCatStatus);

        var quickPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = BgPanel,
            Padding = new Padding(0, 1, 0, 1)
        };
        void AddQuick(string label, string fid, Color bg)
        {
            var b = new Button
            {
                Text = label,
                AutoSize = true,
                Height = 24,
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(2, 2, 3, 2),
                Padding = new Padding(5, 0, 5, 0)
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (_, _) => SendMenuFeatureAction(fid, "primary", -1);
            quickPanel.Controls.Add(b);
        }
        AddQuick("Fling All", "xm_vel", Color.FromArgb(196, 68, 52));
        AddQuick("Bring All", "xm_tp", Color.FromArgb(52, 128, 196));
        AddQuick("Scale", "xm_scale", Color.FromArgb(118, 72, 198));
        AddQuick("Shake", "xm_shake", Color.FromArgb(176, 108, 32));
        AddQuick("Vibrate", "xm_vibrate", Color.FromArgb(148, 86, 186));
        AddQuick("Lightning", "xm_strike", Color.FromArgb(194, 152, 24));
        AddQuick("Travis Scott", "adm_travis_toggle", Color.FromArgb(164, 52, 118));
        AddQuick("Concert", "adm_concert_toggle", Color.FromArgb(36, 146, 122));
        AddQuick("Stop Events", "adm_stop_events", Color.FromArgb(118, 42, 42));
        AddQuick("Link ConsoleU", "xm_cu_link", Color.FromArgb(46, 128, 88));

        var bottomPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 38,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = BgPanel,
            Padding = new Padding(0, 5, 0, 2)
        };
        btnMenuActivate = new Button
        {
            Text = "Activate / Toggle Selected",
            Width = 175,
            Height = 27,
            BackColor = AccentBlue,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(2, 1, 10, 0)
        };
        btnMenuActivate.FlatAppearance.BorderSize = 0;
        btnMenuActivate.Click += (_, _) =>
        {
            if (lvMenuFeatures?.SelectedItems.Count > 0 && lvMenuFeatures.SelectedItems[0].Tag is RemoteMenuFeature rf)
                SendMenuFeatureAction(rf.Id, "primary", -1);
        };
        bottomPanel.Controls.Add(btnMenuActivate);

        lblMenuPresetTitle = new Label
        {
            Text = "Option:",
            AutoSize = true,
            ForeColor = FgMuted,
            Margin = new Padding(2, 7, 4, 0)
        };
        bottomPanel.Controls.Add(lblMenuPresetTitle);

        cmbMenuFeaturePreset = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 220,
            Enabled = false,
            BackColor = BgInput,
            ForeColor = FgText,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 2, 6, 0)
        };
        bottomPanel.Controls.Add(cmbMenuFeaturePreset);

        btnMenuApplyPreset = new Button
        {
            Text = "Apply Option",
            Width = 100,
            Height = 27,
            Enabled = false,
            BackColor = Color.FromArgb(52, 146, 98),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 1, 2, 0)
        };
        btnMenuApplyPreset.FlatAppearance.BorderSize = 0;
        btnMenuApplyPreset.Click += (_, _) =>
        {
            if (lvMenuFeatures?.SelectedItems.Count > 0 && lvMenuFeatures.SelectedItems[0].Tag is RemoteMenuFeature rf && rf.HasDropdown && cmbMenuFeaturePreset.SelectedIndex >= 0)
                SendMenuFeatureAction(rf.Id, "dropdown", cmbMenuFeaturePreset.SelectedIndex);
        };
        bottomPanel.Controls.Add(btnMenuApplyPreset);

        lvMenuFeatures = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = false,
            HideSelection = false,
            MultiSelect = false,
            BackColor = BgInput,
            ForeColor = FgText,
            BorderStyle = BorderStyle.FixedSingle
        };
        lvMenuFeatures.Columns.Add("Tab", 80);
        lvMenuFeatures.Columns.Add("Category", 115);
        lvMenuFeatures.Columns.Add("Feature", 230);
        lvMenuFeatures.Columns.Add("State / Status", 340);
        lvMenuFeatures.SelectedIndexChanged += (_, _) => UpdateMenuFeaturePresetBar();
        lvMenuFeatures.DoubleClick += (_, _) =>
        {
            if (lvMenuFeatures.SelectedItems.Count > 0 && lvMenuFeatures.SelectedItems[0].Tag is RemoteMenuFeature rf)
                SendMenuFeatureAction(rf.Id, "primary", -1);
        };

        tab.Controls.Add(lvMenuFeatures);
        tab.Controls.Add(bottomPanel);
        tab.Controls.Add(quickPanel);
        tab.Controls.Add(topPanel);
    }

    private void UpdateMenuFeaturePresetBar()
    {
        if (lvMenuFeatures == null || cmbMenuFeaturePreset == null || btnMenuApplyPreset == null || lblMenuPresetTitle == null)
            return;
        if (lvMenuFeatures.SelectedItems.Count == 0 || lvMenuFeatures.SelectedItems[0].Tag is not RemoteMenuFeature rf || !rf.HasDropdown || rf.DropdownOptions.Length == 0)
        {
            lblMenuPresetTitle.Text = "Option:";
            cmbMenuFeaturePreset.Items.Clear();
            cmbMenuFeaturePreset.Enabled = false;
            btnMenuApplyPreset.Enabled = false;
            return;
        }
        lblMenuPresetTitle.Text = string.IsNullOrWhiteSpace(rf.DropdownTitle) ? "Option:" : (rf.DropdownTitle.Length > 18 ? rf.DropdownTitle.Substring(0, 18) + ":" : rf.DropdownTitle + ":");
        cmbMenuFeaturePreset.BeginUpdate();
        cmbMenuFeaturePreset.Items.Clear();
        for (int i = 0; i < rf.DropdownOptions.Length; i++)
            cmbMenuFeaturePreset.Items.Add(rf.DropdownOptions[i]);
        cmbMenuFeaturePreset.SelectedIndex = Math.Clamp(rf.DropdownIndex, 0, rf.DropdownOptions.Length - 1);
        cmbMenuFeaturePreset.EndUpdate();
        cmbMenuFeaturePreset.Enabled = true;
        btnMenuApplyPreset.Enabled = true;
    }

    private void RefreshInGameMenuList()
    {
        if (lvMenuFeatures == null || cmbMenuTabFilter == null || cmbMenuCatFilter == null || txtMenuSearch == null)
            return;

        List<RemoteMenuFeature> snapshot;
        bool isAdm, isBeta;
        string rm;
        lock (remoteMenuLock)
        {
            snapshot = remoteMenuFeatures;
            isAdm = remoteMenuIsAdmin;
            isBeta = remoteMenuIsBeta;
            rm = remoteMenuRoom;
        }

        string selTab = cmbMenuTabFilter.SelectedItem?.ToString() ?? "All";
        string prevCat = cmbMenuCatFilter.SelectedItem?.ToString() ?? "All";
        string query = (txtMenuSearch.Text ?? "").Trim();

        // Refresh category dropdown cleanly for active tab
        var cats = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < snapshot.Count; i++)
        {
            var f = snapshot[i];
            if (selTab != "All" && !string.Equals(f.Tab, selTab, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrEmpty(f.Cat)) cats.Add(f.Cat);
        }
        suppressMenuFilterEvents = true;
        try
        {
            cmbMenuCatFilter.Items.Clear();
            cmbMenuCatFilter.Items.Add("All");
            foreach (var c in cats) cmbMenuCatFilter.Items.Add(c);
            int catIdx = cmbMenuCatFilter.Items.IndexOf(prevCat);
            cmbMenuCatFilter.SelectedIndex = catIdx >= 0 ? catIdx : 0;
        }
        finally
        {
            suppressMenuFilterEvents = false;
        }
        string selCat = cmbMenuCatFilter.SelectedItem?.ToString() ?? "All";

        string prevSelectedId = lvMenuFeatures.SelectedItems.Count > 0 && lvMenuFeatures.SelectedItems[0].Tag is RemoteMenuFeature prf ? prf.Id : "";

        lvMenuFeatures.BeginUpdate();
        lvMenuFeatures.Items.Clear();
        int shown = 0;
        ListViewItem restoreItem = null;
        for (int i = 0; i < snapshot.Count; i++)
        {
            var f = snapshot[i];
            if (selTab != "All" && !string.Equals(f.Tab, selTab, StringComparison.OrdinalIgnoreCase)) continue;
            if (selCat != "All" && !string.Equals(f.Cat, selCat, StringComparison.OrdinalIgnoreCase)) continue;
            if (query.Length > 0 &&
                f.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                f.Status.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                f.Cat.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                f.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            string stateStr = f.IsToggle ? (f.IsOn ? "[ON] " : "[OFF] ") : $"[{f.ActionLabel}] ";
            if (!string.IsNullOrEmpty(f.Status)) stateStr += f.Status;
            var item = new ListViewItem(new[] { f.Tab, f.Cat, f.Title, stateStr }) { Tag = f };
            if (f.IsToggle && f.IsOn)
                item.ForeColor = Color.FromArgb(110, 235, 155);
            else if (f.HasDropdown)
                item.ForeColor = Color.FromArgb(165, 210, 255);
            else
                item.ForeColor = FgText;

            lvMenuFeatures.Items.Add(item);
            if (f.Id == prevSelectedId) restoreItem = item;
            shown++;
        }
        if (restoreItem != null)
        {
            restoreItem.Selected = true;
            restoreItem.EnsureVisible();
        }
        lvMenuFeatures.EndUpdate();

        if (lblMenuCatStatus != null)
            lblMenuCatStatus.Text = $"{shown}/{snapshot.Count} features | Admin:{(isAdm ? "Y" : "N")} Beta:{(isBeta ? "Y" : "N")}{(string.IsNullOrEmpty(rm) ? "" : $" | {rm}")}";
        UpdateMenuFeaturePresetBar();
    }
}

public sealed class BotDesktopPrefs
{
    public string ProfileName { get; set; } = "Default";
    public int BotCount { get; set; } = 4;
    public string Nickname { get; set; } = "BananaBot";
    public int ColorMode { get; set; } = 0;
    public float ColorR { get; set; } = 1.0f;
    public float ColorG { get; set; } = 1.0f;
    public float ColorB { get; set; } = 0.0f;
    public int Mode { get; set; } = 0;
    public int OrbitRadius { get; set; } = 3;
    public float OrbitYOffset { get; set; } = 0f;
    public int WalkSpeed { get; set; } = 6;
    public int OrbitSpeed { get; set; } = 6;
    public int VoiceFilter { get; set; } = 0;
    public float SoundboardVolume { get; set; } = 1.0f;
    public float SoundboardSpeed { get; set; } = 1.0f;
    public bool AiListenEnabled { get; set; } = true;
    public int AiListenMode { get; set; } = 0;
    public float BridgeSlope { get; set; } = 0.28f;
    public V3[] CustomFormationOffsets { get; set; }

    public static BotDesktopPrefs Load(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                string raw = File.ReadAllText(path).TrimStart('\uFEFF');
                return JsonSerializer.Deserialize<BotDesktopPrefs>(raw);
            }
        }
        catch { }
        return null;
    }

    public static void Save(string path, BotDesktopPrefs prefs)
    {
        if (string.IsNullOrEmpty(path) || prefs == null) return;
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(prefs, new JsonSerializerOptions { WriteIndented = true }));
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }
}

/// <summary>
/// Manages named BotEngine JSON config profiles under Profiles/ with zero account credentials.
/// </summary>
public static class BotProfileManager
{
    public static string ProfilesDir => Path.Combine(AppContext.BaseDirectory, "Profiles");

    private static string SanitizeName(string name)
    {
        string raw = string.IsNullOrWhiteSpace(name) ? "Default" : name.Trim();
        foreach (char c in Path.GetInvalidFileNameChars())
            raw = raw.Replace(c, '_');
        return string.IsNullOrWhiteSpace(raw) ? "Default" : raw;
    }

    public static string GetProfilePath(string name) => Path.Combine(ProfilesDir, SanitizeName(name) + ".json");

    public static string[] ListProfiles()
    {
        try
        {
            if (!Directory.Exists(ProfilesDir)) return Array.Empty<string>();
            var files = Directory.GetFiles(ProfilesDir, "*.json");
            var names = new string[files.Length];
            for (int i = 0; i < files.Length; i++)
                names[i] = Path.GetFileNameWithoutExtension(files[i]);
            Array.Sort(names, StringComparer.OrdinalIgnoreCase);
            return names;
        }
        catch { return Array.Empty<string>(); }
    }

    public static void SaveProfile(string name, BotDesktopPrefs prefs)
    {
        if (prefs == null) return;
        prefs.ProfileName = SanitizeName(name);
        BotDesktopPrefs.Save(GetProfilePath(name), prefs);
    }

    public static BotDesktopPrefs LoadProfile(string name) => BotDesktopPrefs.Load(GetProfilePath(name));

    public static void ExportProfile(string filePath, BotDesktopPrefs prefs)
    {
        if (string.IsNullOrWhiteSpace(filePath) || prefs == null) return;
        BotDesktopPrefs.Save(filePath, prefs);
    }

    public static BotDesktopPrefs ImportProfile(string filePath) => BotDesktopPrefs.Load(filePath);
}
