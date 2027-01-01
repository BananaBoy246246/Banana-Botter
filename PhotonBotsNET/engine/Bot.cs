using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Realtime;

namespace BotEngine;

/// <summary>One bot's Photon connection, driven by the menu's live state.</summary>
public sealed class Bot
{
    public int Slot;
    public string Nickname;
    public bool Joined => client != null && client.State == ClientState.Joined && spawned && client.CurrentRoom != null;
    public bool Reconnecting => reconnecting;
    public bool Failed;
    public string Error;
    public string Room;
    private string primaryRoom = "";
    private string altRoomCase = "";
    private bool triedAltRoomCase;

    internal static string NormalizeRoomName(string room) => (room ?? "").Trim();

    internal static string GetAlternateRoomCase(string room)
    {
        if (string.IsNullOrEmpty(room)) return "";
        string upper = room.ToUpperInvariant();
        return string.Equals(room, upper, StringComparison.Ordinal) ? "" : upper;
    }
    public int ActorNumber => TestActorNumberOverride ?? client?.LocalPlayer?.ActorNumber ?? 0;
    internal int? TestActorNumberOverride;
    public Room CurrentRoom => client?.CurrentRoom;

    private LoadBalancingClient client;
    private int registeredActorNr;
    private double nextRosterSync;
    private int lastEmoteSeq = -1;
    private int lastConcertAnchorSeq = -1;
    private bool travisUndergroundHidden;
    private bool wasTravisUndergroundHidden;
    private int activeEmote = -1;
    private double emoteStartTime;
    private BakedEmoteClip activeEmoteClip;
    private bool emoteFinishedForSeq;
    private V3 emoteWorldOffset;
    private bool emoteActive;
    private bool lastEmoteActive;
    private bool immediateEmotePush;
    private bool emoteStartPushed;
    private bool autoDanceDriving;
    private static readonly int[] OrbitAutoDancePool = { 14, 8, 4, 12, 1, 3 };
    private AuthBundle bundle;
    private bool spawned;
    private bool firstBody = true;
    private int viewId;
    private double postSpawnNickPushAt;
    public static readonly V3 DefaultStumpSpawn = new(-67.9299f, 11.9144f, -84.2019f);
    public static readonly V3 DefaultForestSpawn = new(-63f, 3.634f, -65f);
    public static readonly V3 DefaultBotColor = new(1f, 1f, 0f); // R:255 G:255 B:0

    /// <summary>
    /// Enforces Gorilla Tag's VRRig.NormalizeName rules (strictly ASCII letters/digits, 1..12 chars)
    /// so other clients never replace a bot's nametag with "BADGORILLA".
    /// </summary>
    public static string SanitizeGorillaTagNickname(string raw, string fallback = "BananaBot")
    {
        string src = string.IsNullOrWhiteSpace(raw) ? fallback : raw;
        var sb = new System.Text.StringBuilder(12);
        if (!string.IsNullOrEmpty(src))
        {
            for (int i = 0; i < src.Length && sb.Length < 12; i++)
            {
                char c = src[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                    sb.Append(c);
            }
        }
        if (sb.Length == 0)
        {
            string fb = string.IsNullOrWhiteSpace(fallback) ? "BananaBot" : fallback;
            for (int i = 0; i < fb.Length && sb.Length < 12; i++)
            {
                char c = fb[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                    sb.Append(c);
            }
        }
        return sb.Length > 0 ? sb.ToString() : "BananaBot";
    }

    // Offset from the main rig PhotonView to the VrrigReliableSerializer PhotonView on the
    // "Player Network Controller" prefab (main is viewId+0, reliable state is the next view).
    public const int MaxSerializationRateHz = 144;
    private const int ReliableViewOffset = 1;
    private V3 pose = DefaultStumpSpawn;
    private float yaw;
    private double nextSerialize;
    private double lastReliableSerializeAt = -10.0;
    private float spinPhase;
    private int lastTpSeq;
    private int lastSlotTpSeq;
    private bool pendingTeleport;
    private bool hasPositioned;
    private int lastAnchorActor = -1;
    private bool lastHadTargetPose;
    private int teleportSendsRemaining;

    private float nextJoinAttempt;
    private bool retryingJoin;
    private double lastJoinRetryLogAt = -10.0;
    private bool intentionalLeave;
    private bool authFatalError;
    private bool reconnecting;
    private bool reconnectInFlight;
    private int reconnectAttempts;
    private double nextReconnectAt;
    private double lastReconnectLogAt = -10.0;
    private Func<Task<AuthBundle>> refreshAuthCallback;
    private int authRetryCount;
    private volatile bool pendingDisconnectForSwitch;
    private volatile bool pendingConnectOnTick;
    private string pendingNonce;
    private double nextConnectOnTickAt;
    private double connectAttemptStartedAt;
    private bool needFreshAuthOnReconnect;
    private double lastReliableHeaderSentAt = -10.0;
    private double lastBraceletSpamSentAt = -10.0;
    private bool braceletSpamFlip;
    private long lastReliableHeader = -1;
    private int lastReliableSizeLayerMask = -1;
    private long lastReliablePayloadHash = -1;
    private bool lastTrainShrinkState;
    private double trainReliableReconfirmAt;
    private bool trainPulseActive;
    private bool trainShrinkPrimed;
    private double trainPulsePhaseEndAt;
    private bool trainReturnTeleportPending;
    private V3? trainPulsePos;
    private int lastDropBoardSeq;
    private int lastTossSnowballSeq;
    private double nextAutoTossAt;
    private int projectileCounter;
    private bool rapidSnowballLeftNext;
    private double lastRapidThrowAnimAt = -10.0;
    private bool lastRapidThrowWasLeft;
    private double lastTossHoldUntil;
    private V3 lastAimTargetPos;
    private bool hasLastAimTargetPos;
    private int lastSplashSeq;
    private double lastSplashSentAt = -10.0;
    private int lastSparkleSeq;
    private int lastSparkleTpSeq;
    private double lastSparkleSentAt = -10.0;
    private bool stealthStreamArmed;
    private int lastSnowballMode;
    private int lastSnowballThrowIdx = -1;
    private double snowballReliableArmedAt;
    private int lastProjServerTs;
    private int lastSnowBurstServerTs;
    private int lastGeodeSeq;
    private double lastGeodeSentAt = -10.0;
    private double lastHandTapFxSentAt = -10.0;
    private bool handTapFxLeftNext;
    private int handTapCycleCursor;
    internal const float MaxSafeSplashScale = 1.0f;
    internal const float MaxSafeSplashRadius = 0.5f;
    private double lastSnowBurstSentAt = -10.0;
    private int snowBurstWaveCursor;
    private int lastQuestScoreSent;
    private int lastQuestScoreMode;
    private double lastQuestScoreSentAt = -10.0;
    private int lastRankedBadgeMode;
    private int rankedBadgeCycleStep;
    private double lastRankedBadgeSentAt = -10.0;
    private double lastGtfxShowStepAt = -10.0;
    private double lastHandTapBeatboxAt = -10.0;
    private int beatboxStep;
    private int lastSpiderSkitterSeq;
    private double lastSpiderSkitterAt = -10.0;
    private double lastSelfInstrAt = -10.0;
    private int selfInstrStep;
    private double lastJamBandAt = -10.0;
    private int jamBandStep;
    private double lastNonCosmFlashAt = -10.0;
    private bool nonCosmFlashState;
    private bool nonCosmFlashLeft;
    private int lastQuestPointsChimeSeq;
    private int lastBotCustomPropsSeq;
    private readonly HashSet<string> appliedBotModKeys = new HashSet<string>(StringComparer.Ordinal);
    private string appliedBotPlatformTag = "";
    private double lastQuestChimeAt = -10.0;
    private double lastImpactBurstAt = -10.0;
    private int lastImpactServerTs;
    private int stiltFanStep;
    private double lastRopeWhipAt = -100.0;
    private double lastSubCosmCycleAt = -100.0;
    private int subCosmCycleStep;
    private double highFiveContactUntil = -100.0;
    private V3 lastFootstepPos;
    private bool hasLastFootstepPos;
    private double lastFootstepTrailAt = -10.0;
    private int footstepCycleCursor;
    private V3 lastWaterWalkPos;
    private bool hasLastWaterWalkPos;
    private double lastWaterWalkAt = -10.0;
    private double lastBeatSyncFxAt = -10.0;
    private int beatSyncStep;
    private long lastSnowballFireworkEpoch = -1;
    private double fireworksHopUntil;
    private double nextRampDropAt = -10.0;
    private bool wasEmoteFrozen;
    private double emoteFrozenTime;
    private float lastWingTargetY;
    private int gtfxShowStep;
    private double nextRopeVelAt;
    private bool wasFlipActive;
    private bool lastRagdollForFace;
    private double shockedFaceUntil;
    private int activeRopeId = -1;
    private int activeRopeBone = 5;
    private bool activeRopeIsLeft;
    private bool activeRopeIsBody;
    private bool activeRopeIsPhotonView;
    private V3 activeRopeOffset;
    private int activeSurfaceId = -1;
    private bool activeSurfaceIsBlock;
    private V3 activeSurfaceOffset;
    private bool lastHoverboardHeld;
    private bool lastHoverboardLeft;
    private V3 lastHoverboardLocalPos;
    private Q4 lastHoverboardLocalRot = RigMath.Identity;
    private short lastHoverboardColor;
    private int lastHoverboardSkin;
    private bool lastMonkeReplacementVoice;
    private byte lastMonkeLoudness;
    private Dictionary<string, object> authDict;
    private string[] joinRegions;
    private int joinRegionIndex;
    private bool switchingRegion;
    private V3 spawnPos = DefaultStumpSpawn;
    private float spawnYaw;
    private float spawnR = 1f, spawnG = 1f, spawnB = 0f;

    // Full pose copied straight from the player's rig (used when copyMovement is on).
    private bool fullPose;
    private Q4 headRot, bodyRot, lHandRot, rHandRot;
    private V3 lHandPos, rHandPos;
    private int handPosition;
    private bool rideLeftGrabbable, rideRightGrabbable;
    private double lastPoseNow;
    private bool copyUsingNewIK;
    private Q4 targetBodyRot = RigMath.Identity;
    private V3 localLeftElbowDir;
    private V3 localRightElbowDir;
    private short upperArm1;
    private short upperArm2;
    private long lastMirroredSeq;
    private double lastImmediateSend;
    private bool immediateMirrorSend;
    private bool zeroDelayMirrorActive;
    private V3 lastLocalMirrorPos, lastLocalMirrorLPos, lastLocalMirrorRPos;
    private Q4 lastLocalMirrorBodyRot = RigMath.Identity, lastLocalMirrorHeadRot = RigMath.Identity;

    private static readonly V3 DefaultLHandPos = new(-0.22f, -0.28f, 0.20f);
    private static readonly V3 DefaultRHandPos = new(0.22f, -0.28f, 0.20f);
    private bool isBodyGrabbed, isLeftHandGrabbed, isRightHandGrabbed, isHeadGrabbed;
    private bool hasCustomBodyRot;
    private Q4 customBodyRot = RigMath.Identity;
    private bool hasCustomHeadRot;
    private Q4 customHeadRot = RigMath.Identity;
    private bool hasCustomLeftHand;
    private V3 customLHandPos = DefaultLHandPos;
    private Q4 customLHandRot = RigMath.Identity;
    private bool hasCustomRightHand;
    private V3 customRHandPos = DefaultRHandPos;
    private Q4 customRHandRot = RigMath.Identity;
    private V3 velocity;
    private bool physicsActive;
    private bool suspendedInAir;
    private int physicsEpoch;
    private bool ragdollActive;
    private float ragdollRecoverTimer;
    private float ragdollImpactForce;
    private V3 ragdollLastVel;
    private V3 ragdollSpinAxis = new(1f, 0f, 0f);
    private float ragdollSpinSpeed;
    private V3 ragLPos = new(-0.34f, -0.18f, 0.16f);
    private V3 ragLVel;
    private V3 ragRPos = new(0.34f, -0.18f, 0.16f);
    private V3 ragRVel;
    private V3 ragHeadEuler;
    private V3 ragHeadAngVel;
    private double ragdollCooldownUntil;
    private double vibrateUntil;
    internal bool AdminFrozen;
    private float bodySpinAngle, headSpinAngle;
    private bool headRandomSpazOn;
    private double nextHeadRandomSpazToggle;
    private int lastPoseResetSeq;
    private float currentFloorY = 11.9f;
    private float currentSurfaceY = float.NaN;
    private readonly BotWalkSimulator walkSim = new();
    private bool walkSimActive;
    private float rigPoseSpinAngle;
    private double nextBeeSwitchTime;
    private int beeTargetActor;
    private long beeLastBucket = long.MinValue;
    private int ghostBlinkLastStage = -1;
    private V3 ghostBlinkHeldPos;
    private Q4 ghostBlinkHeldBodyRot = RigMath.Identity;
    private Q4 ghostBlinkHeldHeadRot = RigMath.Identity;
    private V3 ghostBlinkHeldLHand = DefaultLHandPos;
    private V3 ghostBlinkHeldRHand = DefaultRHandPos;
    private V3 beeScatterVel;
    private double beeScatterUntil;
    private V3 prevTargetLHand;
    private V3 prevTargetRHand;
    private bool hasPrevTargetHands;
    private double lastRainbowRefresh;
    private bool lastColorThemeActive;
    private int lastColorThemeMode = -1;
    private bool lastFormationLowerLimb;
    private int lastAutoLegMode = -1;
    private float lastAutoLegR = -1f;
    private float lastAutoLegG = -1f;
    private float lastAutoLegB = -1f;
    private double lastAutoLegColorRefresh = -10.0;
    private double lastBodySentAt;
    public double LastBodySentAt => lastBodySentAt;
    private bool weepingAngelFrozen;
    private double lastGhostStepTime;
    private V3 ghostHeldPos;
    private Q4 ghostHeldHeadRot = RigMath.Identity;
    private V3 ghostHeldLHandPos = DefaultLHandPos;
    private Q4 ghostHeldLHandRot = RigMath.Identity;
    private V3 ghostHeldRHandPos = DefaultRHandPos;
    private Q4 ghostHeldRHandRot = RigMath.Identity;
    private bool hasGhostHeldPos;
    private bool hasManualPlacedPos;
    private int lastTrackedMode = -1;
    private bool lastTrackedCopyMovement;
    private bool hasLastSlotPin;
    private V3 lastSlotPin;
    private V3 currentGroundNormal = new(0f, 1f, 0f);
    private V3 holeSettleAnchor;
    private float holeSettleTimer;
    private bool hasHoleSettleAnchor;
    private bool hasStillBeybladeAnchor;
    private V3 stillBeybladeAnchor;
    private int lastFlipSeq;
    private bool flipActive;
    private double flipStartTime;
    private int activeFlipStyle;
    private float joyTiltPitch;
    private float joyTiltRoll;
    private V3 aiPatrolGoal;
    private bool hasAiPatrolGoal;
    private double aiNextGoalAt;
    private float aiTalkPhase;
    private V3 aiStandAnchor;
    private bool hasAiStandAnchor;
    private int lastAiMode = -1;
    private bool forceTagImmediateSerialize;
    private bool forceTagTeleportSerialize;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, V3> latestSlotPoses = new();
    public static bool TryGetLatestSlotPose(int slot, out V3 pos) => latestSlotPoses.TryGetValue(slot, out pos);

    internal V3 CurrentPos => pose;
    internal Q4 CurrentBodyRot => fullPose ? bodyRot : (hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw));
    internal Q4 CurrentHeadRot => headRot;
    internal V3 CurrentLHandPos => lHandPos;
    internal V3 CurrentRHandPos => rHandPos;
    internal Q4 CurrentLHandRot => lHandRot;
    internal Q4 CurrentRHandRot => rHandRot;
    internal int CurrentHandPosition => handPosition;
    internal bool CurrentRideLeftGrabbable => rideLeftGrabbable;
    internal bool CurrentRideRightGrabbable => rideRightGrabbable;
    internal bool IsWeepingAngelFrozen => weepingAngelFrozen;
    internal bool IsEmoteActiveForTest => emoteActive;
    internal bool HasImmediateEmotePushForTest => immediateEmotePush;
    internal V3 CurrentVelocity => velocity;
    internal bool IsAnyGrabActive => isBodyGrabbed || isLeftHandGrabbed || isRightHandGrabbed || isHeadGrabbed;
    internal bool IsPhysicsOrSuspended => physicsActive || suspendedInAir || isBodyGrabbed;
    internal bool IsRagdollActive => ragdollActive;
    internal bool CanReceiveImpulse(double now) => now >= ragdollCooldownUntil;
    internal int PhysicsEpoch => physicsEpoch;
    internal bool HasPhysicsEpoch => physicsEpoch > 0;
    internal bool IsWalkSimActive => walkSimActive;

    internal V3 GetWorldHandPos(bool isLeft)
    {
        V3 local = isLeft
            ? (hasCustomLeftHand ? customLHandPos : lHandPos)
            : (hasCustomRightHand ? customRHandPos : rHandPos);
        if (Math.Abs(local.x) < 0.0001f && Math.Abs(local.y) < 0.0001f && Math.Abs(local.z) < 0.0001f)
            local = isLeft ? DefaultLHandPos : DefaultRHandPos;
        return BotPosePhysics.LocalToWorldPos(pose, CurrentBodyRot, local);
    }

    internal V3 GetWorldBodyCenter() => BotPosePhysics.LocalToWorldPos(pose, CurrentBodyRot, new V3(0f, -0.12f, 0f));
    internal V3 GetWorldHeadPos() => BotPosePhysics.LocalToWorldPos(pose, CurrentBodyRot, new V3(0f, 0.22f, 0f));

    internal void SetFloorY(float y) => currentFloorY = y;

    internal void SetInitialPoseForTest(V3 p)
    {
        pose = p;
        hasPositioned = true;
        lHandPos = DefaultLHandPos;
        rHandPos = DefaultRHandPos;
        lHandRot = RigMath.Identity;
        rHandRot = RigMath.Identity;
        bodyRot = RigMath.Identity;
        headRot = RigMath.Identity;
    }

    internal void StepPoseForTest(BotState s, V3 worldPos, float dt, double now, int activeBots = 1, int orbitRank = -1, int orbitCount = 0, BotFormationPose? formationPose = null, BotTagOverride? tagOverride = null)
    {
        UpdatePose(ResolveEffectiveState(s, Slot), worldPos, dt, now, activeBots, orbitRank, orbitCount, formationPose, tagOverride);
    }

    internal object[] PackForTest(bool teleport = false) => Pack(teleport, new NetStats { ping = 20, fps = 90, targetFps = 90, flags = 0 });

    public bool SendReportTagRpc(int targetActor, int gameModeViewId, int reportTagRpcIndex = -1)
    {
        if (!Joined || client == null || targetActor <= 0 || gameModeViewId <= 0) return false;
        try
        {
            var rpc = new Hashtable
            {
                { (byte)0, gameModeViewId },
                { (byte)2, (int)(Clock.Now * 1000.0) },
                { (byte)4, new object[] { targetActor } }
            };
            if (reportTagRpcIndex >= 0)
                rpc[(byte)5] = (byte)reportTagRpcIndex;
            else
                rpc[(byte)3] = "RPC_ReportTag";
            client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
            return true;
        }
        catch { return false; }
    }

    internal void BeginBodyGrab()
    {
        isBodyGrabbed = true;
        hasManualPlacedPos = true;
        velocity = default;
        physicsActive = false;
        suspendedInAir = true;
        hasPositioned = true;
        holeSettleTimer = 0f;
        hasHoleSettleAnchor = false;
        walkSim.Reset();
    }

    internal void ApplyGrabbedBodyPose(V3 worldPos, Q4 worldRot)
    {
        pose = worldPos;
        customBodyRot = RigMath.Normalize(worldRot);
        hasCustomBodyRot = true;
        hasManualPlacedPos = true;
        bodyRot = customBodyRot;
        fullPose = true;
        hasPositioned = true;
        suspendedInAir = true;
    }

    internal void ReleaseBodyGrab(bool throwEnabled, V3 handVel, float throwStrength)
    {
        isBodyGrabbed = false;
        hasManualPlacedPos = true;
        suspendedInAir = true;
        holeSettleTimer = 0f;
        hasHoleSettleAnchor = false;
        if (throwEnabled)
        {
            float scale = Math.Clamp(throwStrength, 0.1f, 5f);
            float vx = handVel.x * scale;
            float vy = handVel.y * scale;
            float vz = handVel.z * scale;
            float spd = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
            if (spd > 25f)
            {
                float k = 25f / spd;
                vx *= k; vy *= k; vz *= k;
            }
            velocity = new V3(vx, vy, vz);
            physicsActive = spd > 0.05f;
        }
        else
        {
            velocity = default;
            physicsActive = false;
        }

        // Increment epoch whenever thrown OR dropped in midair so YellowBotMenu spawns a fresh Unity RigPhysics ball.
        if (physicsActive || suspendedInAir)
            physicsEpoch++;

        float ballFloorY = ResolvePhysicsFloorY(null);
        if (pose.y < ballFloorY)
        {
            pose.y = ballFloorY;
            if (velocity.y < 0f) velocity.y = 0f;
            suspendedInAir = false;
        }
    }

    internal void BeginHandGrab(bool isLeft)
    {
        if (isLeft) isLeftHandGrabbed = true;
        else isRightHandGrabbed = true;
    }

    internal void ApplyGrabbedHandPose(bool isLeft, V3 localPos, Q4 localRot)
    {
        Q4 norm = RigMath.Normalize(localRot);
        if (isLeft)
        {
            hasCustomLeftHand = true;
            customLHandPos = localPos;
            customLHandRot = norm;
            lHandPos = localPos;
            lHandRot = norm;
        }
        else
        {
            hasCustomRightHand = true;
            customRHandPos = localPos;
            customRHandRot = norm;
            rHandPos = localPos;
            rHandRot = norm;
        }
        fullPose = true;
    }

    internal void ReleaseHandGrab(bool isLeft)
    {
        if (isLeft) isLeftHandGrabbed = false;
        else isRightHandGrabbed = false;
    }

    internal void BeginHeadGrab()
    {
        isHeadGrabbed = true;
    }

    internal void ApplyGrabbedHeadPose(Q4 localHeadRot)
    {
        Q4 norm = RigMath.Normalize(localHeadRot);
        hasCustomHeadRot = true;
        customHeadRot = norm;
        headRot = norm;
        fullPose = true;
        copyUsingNewIK = false;
    }

    internal void ReleaseHeadGrab()
    {
        isHeadGrabbed = false;
    }

    internal void ApplyRagdollImpulse(V3 impulseVel, V3 contactWorld, float strengthScale, double now)
    {
        float spd = (float)Math.Sqrt(impulseVel.x * impulseVel.x + impulseVel.y * impulseVel.y + impulseVel.z * impulseVel.z);
        if (!float.IsFinite(spd) || spd < 0.05f) return;

        float effStr = Math.Clamp(strengthScale <= 0.05f ? 1.8f : strengthScale, 0.5f, 10f);
        float maxSpd = Math.Clamp(Math.Max(25f, 12f * effStr), 25f, 45f);
        if (spd > maxSpd)
        {
            float k = maxSpd / spd;
            impulseVel = new V3(impulseVel.x * k, impulseVel.y * k, impulseVel.z * k);
            spd = maxSpd;
        }

        V3 dir = new(impulseVel.x / spd, impulseVel.y / spd, impulseVel.z / spd);
        velocity = impulseVel;
        physicsActive = spd > 0.25f;
        suspendedInAir = true;
        hasManualPlacedPos = false;
        holeSettleTimer = 0f;
        hasHoleSettleAnchor = false;
        walkSim.Reset();
        physicsEpoch++;

        // Spin axis = Up x impulseDir (fallback X-axis for purely vertical launches)
        V3 cross = new(dir.z, 0f, -dir.x);
        float cLen = (float)Math.Sqrt(cross.x * cross.x + cross.z * cross.z);
        ragdollSpinAxis = cLen > 0.08f ? new V3(cross.x / cLen, 0f, cross.z / cLen) : new V3(1f, 0f, 0f);
        ragdollSpinSpeed = Math.Clamp(spd * 0.72f, 2.5f, 22f);

        // Seed limb whip velocities in body-local space, biased by which side was hit
        V3 localHit = BotPosePhysics.WorldToLocalPos(pose, CurrentBodyRot, contactWorld, 1.5f);
        float leftBias = localHit.x < 0f ? 1.35f : 0.85f;
        float rightBias = localHit.x >= 0f ? 1.35f : 0.85f;
        V3 localImpDir = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(CurrentBodyRot)), dir);
        float whip = Math.Clamp(spd * 0.55f, 2.5f, 18f);

        ragLVel = new V3(
            (-0.9f - localImpDir.x * 0.6f) * whip * leftBias,
            (0.95f - localImpDir.y * 0.3f) * whip * leftBias,
            (-localImpDir.z * 0.8f + 0.3f) * whip * leftBias);
        ragRVel = new V3(
            (0.9f - localImpDir.x * 0.6f) * whip * rightBias,
            (0.95f - localImpDir.y * 0.3f) * whip * rightBias,
            (-localImpDir.z * 0.8f + 0.3f) * whip * rightBias);
        ragHeadAngVel = new V3(
            Math.Clamp(-localImpDir.z * whip * 28f, -420f, 420f),
            Math.Clamp(localHit.x * whip * 45f, -380f, 380f),
            Math.Clamp(localImpDir.x * whip * 32f, -380f, 380f));

        ragdollActive = true;
        ragdollImpactForce = spd;
        ragdollLastVel = impulseVel;
        ragdollRecoverTimer = Math.Clamp(0.85f + spd * 0.065f, 0.95f, 2.8f);
        ragdollCooldownUntil = now + 0.30;

        if (!hasCustomBodyRot)
        {
            customBodyRot = RigMath.FromYawDeg(yaw);
            hasCustomBodyRot = true;
        }
        float ballFloorY = ResolvePhysicsFloorY(null);
        if (pose.y < ballFloorY)
            pose.y = ballFloorY;
    }

    internal void ApplyAdminTeleport(V3 worldPos)
    {
        pose = worldPos;
        velocity = default;
        physicsActive = false;
        ragdollActive = false;
        ragdollSpinSpeed = 0f;
        ragdollRecoverTimer = 0f;
        ragLVel = default;
        ragRVel = default;
        ragHeadAngVel = default;
        suspendedInAir = false;
        hasManualPlacedPos = false;
        hasPositioned = true;
        pendingTeleport = true;
        teleportSendsRemaining = 3;
        walkSim.Reset();
    }

    internal void TriggerVibrate(double now, double durationSec = 1.0)
    {
        vibrateUntil = Math.Max(vibrateUntil, now + Math.Max(0.1, durationSec));
    }

    private VoiceClient voice;
    private bool voiceStarted;
    private double nextVoiceReconnectAt;
    private int voiceReconnectAttempts;
    private double voiceHealthySince;
    private double voiceStartedAt;
    private bool voiceRefreshAuthNext;

    internal static double ComputeVoiceReconnectDelay(int attempt) => Math.Min(12.0, 2.5 + Math.Max(1, attempt) * 1.5);
    private string region;
    private string zone = "forest";
    private bool joinOnly;
    private bool walkedAllRegionsForJoin;

    public async Task Begin(AuthBundle auth, int slot, string nickname, string room, string region, string zone, bool joinOnly, Func<Task<AuthBundle>> refreshAuth = null)
    {
        bundle = auth;
        refreshAuthCallback = refreshAuth;
        authRetryCount = 0;
        authFatalError = false;
        lastJoinRetryLogAt = -10.0;
        lastReconnectLogAt = -10.0;
        Failed = false;
        Error = null;
        needFreshAuthOnReconnect = false;
        pendingDisconnectForSwitch = false;
        pendingConnectOnTick = false;
        pendingNonce = null;
        nextVoiceReconnectAt = 0;
        voiceReconnectAttempts = 0;
        voiceHealthySince = 0;
        voiceStartedAt = 0;
        voiceRefreshAuthNext = false;
        connectAttemptStartedAt = Clock.Now;
        Slot = slot;
        Nickname = SanitizeGorillaTagNickname(nickname);
        Room = NormalizeRoomName(room);
        primaryRoom = Room;
        altRoomCase = GetAlternateRoomCase(Room);
        triedAltRoomCase = false;
        this.region = region;
        this.zone = string.IsNullOrEmpty(zone) ? "forest" : zone;
        this.joinOnly = joinOnly;
        joinRegions = BuildJoinRegions(region);
        joinRegionIndex = 0;
        walkedAllRegionsForJoin = false;

        string punVer = Auth.EnsurePunVersion(Auth.Config.photonAppVersion);
        string authVer = Auth.StripPunVersion(!string.IsNullOrEmpty(Auth.Config.photonAuthAppVersion)
            ? Auth.Config.photonAuthAppVersion
            : Auth.Config.photonAppVersion);

        string nonce = await auth.NewNonce();
        authDict = new Dictionary<string, object>
        {
            { "AppId", Auth.Config.playfabTitleId },
            { "AppVersion", authVer },
            { "Ticket", auth.SessionTicket },
            { "Nonce", nonce },
            { "MothershipEnvId", Auth.Config.mothershipEnvId },
            { "MothershipDeploymentId", Auth.Config.mothershipDeploymentId },
            { "MothershipToken", auth.MothershipToken },
            { "Zone", string.IsNullOrEmpty(zone) ? "forest" : zone },
            { "SubZone", "None" },
            { "IsPublic", string.IsNullOrEmpty(Room) }
        };

        client = new LoadBalancingClient(ConnectionProtocol.Udp)
        {
            AppId = Auth.Config.photonAppId,
            AppVersion = punVer,
            NickName = Nickname
        };
        ConfigureReliablePeer(client.LoadBalancingPeer, maxUnreliable: 20);
        Log.Write($"[bot {slot}] photon appId={Auth.Config.photonAppId} punVer={punVer} authVer={authVer} room=\"{Room}\" region={region}");
        client.AuthValues = new AuthenticationValues { AuthType = CustomAuthenticationType.Custom };
        client.AuthValues.SetAuthPostData(authDict);
        client.StateChanged += OnState;
        client.EventReceived += OnEvent;
        client.OpResponseReceived += OnOpResponse;

        if (!client.ConnectToRegionMaster(region))
        {
            Log.Write($"[bot {slot}] initial ConnectToRegionMaster failed ({region}) — scheduling retry");
            ScheduleAutoReconnect("initial ConnectToRegionMaster failed");
        }
    }

    internal static bool ShouldJoinOnMasterConnected(bool retryingJoin, bool switchingRegion) =>
        ShouldJoinOnMasterConnected(ClientState.Authenticating, retryingJoin, switchingRegion);

    internal static bool ShouldJoinOnMasterConnected(ClientState from, bool retryingJoin, bool switchingRegion) =>
        !retryingJoin && !switchingRegion && from != ClientState.Joining;

    private void OnState(ClientState from, ClientState to)
    {
        if (to == ClientState.ConnectedToMasterServer)
        {
            if (!ShouldJoinOnMasterConnected(from, retryingJoin, switchingRegion))
                return;
            connectAttemptStartedAt = Clock.Now;
            Log.Write($"[bot {Slot}] master connected ({region}), joining \"{Room}\"...");
            JoinRoom();
        }
        else if (to == ClientState.Joined)
        {
            reconnectAttempts = 0;
            authRetryCount = 0;
            reconnecting = false;
            lastJoinRetryLogAt = -10.0;
            lastReconnectLogAt = -10.0;
            connectAttemptStartedAt = 0;
            Error = null;
            if (!spawned)
                SpawnRig();
        }
        else if (to == ClientState.Disconnected)
        {
            if (registeredActorNr > 0)
            {
                LobbyTracker.UnregisterBotActor(registeredActorNr);
                registeredActorNr = 0;
            }
            if (switchingRegion)
            {
                // Queue the region-master reconnect onto the tick thread instead of calling Connect inside the callback.
                switchingRegion = false;
                pendingConnectOnTick = true;
                nextConnectOnTickAt = Clock.Now + 0.15;
                connectAttemptStartedAt = Clock.Now;
                return;
            }
            if (voice != null)
            {
                MicPipeline.Unsubscribe(voice);
                try { voice.Leave(); } catch { }
                voice = null;
                voiceStarted = false;
                nextVoiceReconnectAt = 0;
                voiceHealthySince = 0;
                voiceStartedAt = 0;
                voiceRefreshAuthNext = false;
            }
            if (!intentionalLeave && !authFatalError && !Failed && bundle != null)
            {
                ScheduleAutoReconnect(client.DisconnectedCause.ToString());
                return;
            }
            if (!Failed)
            {
                Failed = true;
                Error = "disconnected: " + client.DisconnectedCause;
                Log.Write($"[bot {Slot}] {Error}");
            }
        }
    }

    internal static void ConfigureReliablePeer(PhotonPeer peer, int maxUnreliable)
    {
        if (peer == null) return;
        try
        {
            peer.DisconnectTimeout = 30000;
            peer.SentCountAllowance = 12;
            peer.QuickResendAttempts = 2;
            peer.LimitOfUnreliableCommands = maxUnreliable;
            peer.TimePingInterval = 2000;
            peer.MaximumTransferUnit = 1200;
        }
        catch { }
    }

    internal static int ComputeSafeWireRateHz(int requestedHz, int roomPlayerCount, int activeBotCount)
    {
        int others = Math.Max(1, roomPlayerCount - 1);
        int bots = Math.Max(1, activeBotCount);
        // Stay comfortably below Photon Cloud's ~500 msg/s room limit across all bots & receivers.
        int safePerBot = Math.Clamp(280 / (others * bots), 10, 45);
        return Math.Min(Math.Clamp(requestedHz, 1, MaxSerializationRateHz), safePerBot);
    }

    internal static int ComputeMode120SafeWireRateHz(int requestedHz, int roomPlayerCount, int activeBotCount, int slot)
    {
        int req = Math.Clamp(requestedHz, 1, MaxSerializationRateHz);
        int others = Math.Max(1, roomPlayerCount - 1);
        int bots = Math.Max(1, activeBotCount);
        // Match real Gorilla Tag SerializationRate (<= 28 Hz) and keep total bot room traffic <= ~210 msg/s
        // so Photon Cloud's 500 msg/s room limit & per-client flood kick never trigger.
        if (bots <= 1)
            return Math.Min(req, Math.Clamp(200 / others, 16, 28));
        int compHz = Math.Clamp(60 / (others * (bots - 1)), 1, 10);
        if (slot != 0)
            return Math.Min(req, compHz);
        int compBudget = others * (bots - 1) * compHz;
        int slot0Cap = Math.Clamp((210 - compBudget) / others, 15, 28);
        return Math.Min(req, slot0Cap);
    }

    private void ScheduleAutoReconnect(string reason)
    {
        if (intentionalLeave || authFatalError || bundle == null) return;
        reconnecting = true;
        spawned = false;
        firstBody = true;
        lastReliableHeader = -1;
        lastReliableHeaderSentAt = -10.0;
        reconnectAttempts++;
        double delay = ComputeReconnectBackoffSeconds(reconnectAttempts);
        nextReconnectAt = Clock.Now + delay;
        Error = $"reconnecting ({reason})";
        double now = Clock.Now;
        if (reconnectAttempts == 1 || now - lastReconnectLogAt >= 5.0)
        {
            lastReconnectLogAt = now;
            Log.Write($"[bot {Slot}] disconnected ({reason}) — auto-reconnecting every {delay:0.00}s (attempt #{reconnectAttempts})");
        }
    }

    private async Task ReconnectAsync()
    {
        if (reconnectInFlight || intentionalLeave || authFatalError || bundle == null || client == null) return;
        reconnectInFlight = true;
        try
        {
            if (needFreshAuthOnReconnect && refreshAuthCallback != null)
            {
                Log.Write($"[bot {Slot}] refreshing PlayFab/Mothership auth bundle...");
                var fresh = await refreshAuthCallback();
                if (intentionalLeave || client == null) return;
                if (fresh != null)
                {
                    bundle = fresh;
                    if (authDict != null)
                    {
                        authDict["Ticket"] = bundle.SessionTicket;
                        authDict["MothershipToken"] = bundle.MothershipToken;
                        authDict["MothershipEnvId"] = Auth.Config.mothershipEnvId;
                        authDict["MothershipDeploymentId"] = Auth.Config.mothershipDeploymentId;
                        string liveAuthVer = Auth.StripPunVersion(!string.IsNullOrEmpty(Auth.Config.photonAuthAppVersion)
                            ? Auth.Config.photonAuthAppVersion
                            : Auth.Config.photonAppVersion);
                        if (!string.IsNullOrEmpty(liveAuthVer))
                            authDict["AppVersion"] = liveAuthVer;
                    }
                    needFreshAuthOnReconnect = false;
                }
            }

            string nonce = await bundle.NewNonce();
            if (intentionalLeave || client == null) return;
            pendingNonce = nonce;
            pendingConnectOnTick = true;
            nextConnectOnTickAt = Clock.Now + 0.05;
            connectAttemptStartedAt = Clock.Now;
            reconnecting = false;
            double nowLog = Clock.Now;
            if (reconnectAttempts <= 1 || nowLog - lastReconnectLogAt >= 5.0)
            {
                lastReconnectLogAt = nowLog;
                Log.Write($"[bot {Slot}] queued reconnect to {region} master for \"{Room}\"...");
            }
        }
        catch (Exception ex)
        {
            ScheduleAutoReconnect(ex.Message);
        }
        finally
        {
            reconnectInFlight = false;
        }
    }

    private void JoinRoom()
    {
        Nickname = SanitizeGorillaTagNickname(Nickname);
        client.NickName = Nickname;
        if (client.LocalPlayer != null) client.LocalPlayer.NickName = Nickname;

        bool sent;
        if (string.IsNullOrEmpty(Room))
        {
            sent = client.OpJoinRandomRoom(new OpJoinRandomRoomParams());
        }
        else
        {
            var props = new Hashtable { { (byte)255, Nickname }, { "didTutorial", true } };
            if (joinOnly || !walkedAllRegionsForJoin)
            {
                // Always search existing rooms across us -> usw -> eu before creating a new room,
                // so bots land in the player's actual lobby instead of creating a duplicate in the first region.
                sent = client.OpJoinRoom(new EnterRoomParams
                {
                    RoomName = Room,
                    PlayerProperties = props
                });
            }
            else
            {
                sent = client.OpJoinOrCreateRoom(new EnterRoomParams
                {
                    RoomName = Room,
                    RoomOptions = new RoomOptions { IsVisible = true, IsOpen = true, PublishUserId = true },
                    PlayerProperties = props
                });
            }
        }
        if (!sent)
        {
            double nowLog = Clock.Now;
            if (!retryingJoin || nowLog - lastJoinRetryLogAt >= 5.0)
            {
                lastJoinRetryLogAt = nowLog;
                Log.Write($"[bot {Slot}] join op not sent (state={client.State}); retrying in {JoinRetryIntervalSeconds:0.00}s");
            }
            retryingJoin = true;
            nextJoinAttempt = (float)Clock.Now + JoinRetryIntervalSeconds;
        }
    }

    /// <summary>
    /// A full or briefly-closed room rejects the join. Wait and retry on the master server
    /// until it opens up, instead of leaving the bot stuck connected-but-not-in-room.
    /// </summary>
    private void OnOpResponse(OperationResponse response)
    {
        if (client != null && !string.IsNullOrEmpty(Nickname) &&
            !string.Equals(client.NickName, Nickname, StringComparison.Ordinal))
        {
            client.NickName = Nickname;
        }
        if (response.ReturnCode == 0 || client == null)
            return;

        byte op = response.OperationCode;
        // Photon protocol op codes: Authenticate = 230, AuthenticateOnce = 231, CreateGame = 227, JoinGame = 226, JoinRandomGame = 225.
        if (op == 230 || op == 231)
        {
            string authErr = response.DebugMessage;
            if (response.Parameters != null && response.Parameters.TryGetValue(230, out object am))
                authErr = am as string ?? authErr;
            if (ShouldRetryAuth(authRetryCount))
            {
                authRetryCount++;
                needFreshAuthOnReconnect = true;
                Log.Write($"[bot {Slot}] photon auth {response.ReturnCode}: {authErr} — refreshing auth & retrying ({authRetryCount}/{MaxAuthRetries})");
                ScheduleAutoReconnect($"auth {response.ReturnCode}");
                return;
            }
            authFatalError = true;
            Failed = true;
            Error = $"photon auth {response.ReturnCode}: {authErr}";
            Log.Write($"[bot {Slot}] {Error} (exhausted {MaxAuthRetries} retries)");
            return;
        }

        if (op != 226 && op != 225 && op != 227)
            return;

        string reason = response.DebugMessage;
        if (response.Parameters != null && response.Parameters.TryGetValue(230, out object m))
            reason = m as string ?? reason;

        int code = response.ReturnCode;

        // 32758 = Game does not exist: walk all regions (primary -> us -> usw -> eu) first.
        if (code == 32758 && !string.IsNullOrEmpty(Room) && joinRegions != null && joinRegions.Length > 0)
        {
            if (joinRegionIndex < joinRegions.Length - 1)
            {
                joinRegionIndex++;
                string next = joinRegions[joinRegionIndex];
                Log.Write($"[bot {Slot}] \"{Room}\" not found in {region}; trying region {next}");
                _ = SwitchRegionAsync(next);
                return;
            }

            if (!string.IsNullOrEmpty(altRoomCase) && !triedAltRoomCase)
            {
                triedAltRoomCase = true;
                Room = altRoomCase;
                joinRegionIndex = 0;
                string firstReg = joinRegions[0];
                Log.Write($"[bot {Slot}] \"{primaryRoom}\" not found in {string.Join(", ", joinRegions)}; trying uppercase \"{Room}\" in {firstReg}");
                if (!string.Equals(region, firstReg, StringComparison.OrdinalIgnoreCase))
                    _ = SwitchRegionAsync(firstReg);
                else
                    JoinRoom();
                return;
            }

            if (!joinOnly && !walkedAllRegionsForJoin)
            {
                Room = primaryRoom;
                triedAltRoomCase = false;
                walkedAllRegionsForJoin = true;
                joinRegionIndex = 0;
                string primary = joinRegions[0];
                Log.Write($"[bot {Slot}] \"{Room}\" not found in any region ({string.Join(", ", joinRegions)}); creating in {primary}");
                if (!string.Equals(region, primary, StringComparison.OrdinalIgnoreCase))
                {
                    _ = SwitchRegionAsync(primary);
                }
                else
                {
                    JoinRoom();
                }
                return;
            }

            // Exhausted every region (and any case fallback): restore primary room & loop back to primary region after a pause.
            Room = primaryRoom;
            triedAltRoomCase = false;
            joinRegionIndex = 0;
            double nowMissing = Clock.Now;
            if (!retryingJoin || nowMissing - lastJoinRetryLogAt >= 5.0)
            {
                lastJoinRetryLogAt = nowMissing;
                Log.Write($"[bot {Slot}] \"{Room}\" not found in {string.Join(", ", joinRegions)}; retrying every {JoinRetryIntervalSeconds:0.00}s");
            }
            retryingJoin = true;
            nextJoinAttempt = (float)nowMissing + JoinRetryIntervalSeconds;
            connectAttemptStartedAt = nowMissing;
            return;
        }

        // Retry every 0.25s on full/ghost/transient join errors (log throttled to once per 5s).
        float delay = JoinRetryIntervalSeconds;
        double nowErr = Clock.Now;
        if (!retryingJoin || nowErr - lastJoinRetryLogAt >= 5.0)
        {
            lastJoinRetryLogAt = nowErr;
            Log.Write($"[bot {Slot}] op {op} failed ({code}: {reason}); retrying every {delay:0.00}s");
        }

        retryingJoin = true;
        nextJoinAttempt = (float)nowErr + delay;
        connectAttemptStartedAt = nowErr;
    }

    /// <summary>Ordered regions to try for a named room: the primary (from the menu, if the player is
    /// in a room) then the standard fallbacks.</summary>
    private static string[] BuildJoinRegions(string primary)
    {
        var list = new List<string>();
        void Add(string r) { if (!string.IsNullOrEmpty(r) && !list.Contains(r)) list.Add(r); }
        Add(primary);
        Add("us");
        Add("usw");
        Add("eu");
        return list.ToArray();
    }

    /// <summary>Re-mints the single-use Photon nonce, then reconnects to another region's master so
    /// the same room name can be looked up there. The reconnection itself happens in OnState once the
    /// client reports Disconnected.</summary>
    internal const int MaxAuthRetries = 3;
    internal const float JoinRetryIntervalSeconds = 0.25f;
    internal const double ReconnectRetryIntervalSeconds = 0.25;
    internal static bool ShouldRetryAuth(int currentRetryCount) => currentRetryCount < MaxAuthRetries;
    internal static double ComputeReconnectBackoffSeconds(int attempt) => ReconnectRetryIntervalSeconds;

    private async Task SwitchRegionAsync(string newRegion)
    {
        if (switchingRegion || client == null) return;
        switchingRegion = true;
        retryingJoin = false;
        try
        {
            string nonce = await bundle.NewNonce();
            pendingNonce = nonce;
        }
        catch (Exception e)
        {
            switchingRegion = false;
            Log.Write($"[bot {Slot}] region switch auth failed: {e.Message}");
            retryingJoin = true;
            nextJoinAttempt = (float)Clock.Now + JoinRetryIntervalSeconds;
            return;
        }
        region = newRegion;
        pendingDisconnectForSwitch = true;
        Log.Write($"[bot {Slot}] queued region switch to {newRegion} master for \"{Room}\"");
    }

    private void StartVoice()
    {
        if (voiceStarted || voice != null) return;
        voiceStarted = true;
        voiceStartedAt = Clock.Now;
        bool doRefresh = voiceRefreshAuthNext;
        voiceRefreshAuthNext = false;
        string joinedRoom = client.CurrentRoom != null ? client.CurrentRoom.Name : Room;
        var vc = new VoiceClient(viewId, joinedRoom, region, zone) { BotSlot = Slot };
        voice = vc;
        _ = Task.Run(async () =>
        {
            try
            {
                var useBundle = bundle;
                if (doRefresh && refreshAuthCallback != null)
                {
                    Log.Write($"[bot {Slot}] refreshing game auth before voice reconnect...");
                    var fresh = await refreshAuthCallback();
                    if (fresh != null)
                    {
                        bundle = fresh;
                        useBundle = fresh;
                    }
                }
                if (ReferenceEquals(voice, vc) && !vc.Failed)
                    await vc.Connect(useBundle);
            }
            catch (Exception e)
            {
                vc.Failed = true;
                vc.Error = "voice start: " + e.Message;
                Log.Write($"[bot {Slot}] voice error: {e.Message}");
            }
        });
    }

    private void SpawnRig()
    {
        viewId = client.LocalPlayer.ActorNumber * 1000 + 1;
        var viewIds = new int[4];
        for (int i = 0; i < 4; i++) viewIds[i] = viewId + i;

        // Spawn at the menu player's position/rotation (what NetworkSystemPUN.NetInstantiate passes:
        // GTPlayer.Instance.transform.position/rotation). Without keys 1/2 the prefab spawns at the
        // world origin, which is the "stuck at 0,0,0" symptom. Timestamp (key 6) must be an int,
        // because NetworkInstantiate casts it with (int).
        float half = (float)(spawnYaw * Math.PI / 180.0 * 0.5);
        var spawnData = new Hashtable
        {
            { (byte)0, "Player Network Controller" },
            { (byte)1, new UnityEngine.Vector3(spawnPos.x, spawnPos.y, spawnPos.z) },
            { (byte)2, new UnityEngine.Quaternion(0f, (float)Math.Sin(half), 0f, (float)Math.Cos(half)) },
            { (byte)4, viewIds },
            { (byte)5, new object[] { spawnR, spawnG, spawnB } },
            { (byte)6, (int)(Clock.Now * 1000.0) },
            { (byte)7, viewId }
        };
        // Enforce sanitized ASCII alphanumeric nickname + tutorial property BEFORE spawning the rig so
        // remote clients don't evaluate an empty or server-clobbered name as "BADGORILLA".
        Nickname = SanitizeGorillaTagNickname(Nickname);
        client.NickName = Nickname;
        if (client.LocalPlayer != null)
        {
            try
            {
                client.LocalPlayer.NickName = Nickname;
                client.LocalPlayer.SetCustomProperties(new Hashtable { { (byte)255, Nickname }, { "didTutorial", true } });
            }
            catch { }
        }
        postSpawnNickPushAt = Clock.Now + 0.45;

        // PUN instantiate event (PunEvent.Instantiation = 202). The.NET SDK sets the event code
        // from the first argument, so pass 202 directly with the instantiation data as the content
        // (the node engine's 253/244/245 wrapper is raw-protocol only; the SDK does that itself).
        client.OpRaiseEvent(202, spawnData, new RaiseEventOptions { Receivers = ReceiverGroup.All, CachingOption = EventCaching.AddToRoomCache }, SendOptions.SendReliable);
        spawned = true;
        firstBody = true;
        lastTrainShrinkState = false;
        lastReliableSizeLayerMask = -1;
        lastReliablePayloadHash = -1;
        trainReliableReconfirmAt = 0;
        trainPulseActive = false;
        trainShrinkPrimed = false;
        trainPulsePhaseEndAt = 0;
        trainReturnTeleportPending = false;
        trainPulsePos = null;
        lastBraceletSpamSentAt = -10.0;
        braceletSpamFlip = false;
        lastSnowballMode = 0;
        lastSnowballThrowIdx = -1;
        snowballReliableArmedAt = 0;
        lastProjServerTs = 0;
        lastSnowBurstServerTs = 0;
        snowBurstWaveCursor = 0;
        lastQuestScoreSent = 0;
        lastQuestScoreMode = 0;
        lastQuestScoreSentAt = -10.0;
        lastRankedBadgeMode = 0;
        rankedBadgeCycleStep = 0;
        lastRankedBadgeSentAt = -10.0;
        lastHandTapBeatboxAt = -10.0;
        beatboxStep = 0;
        lastSelfInstrAt = -10.0;
        selfInstrStep = 0;
        lastJamBandAt = -10.0;
        jamBandStep = 0;
        lastNonCosmFlashAt = -10.0;
        nonCosmFlashState = false;
        nonCosmFlashLeft = false;
        lastQuestPointsChimeSeq = 0;
        lastBotCustomPropsSeq = -1;
        appliedBotModKeys.Clear();
        appliedBotPlatformTag = "";
        lastQuestChimeAt = -10.0;
        lastImpactBurstAt = -10.0;
        lastImpactServerTs = 0;
        stiltFanStep = 0;
        lastRopeWhipAt = -100.0;
        lastSubCosmCycleAt = -100.0;
        subCosmCycleStep = 0;
        highFiveContactUntil = -100.0;
        hasLastFootstepPos = false;
        lastFootstepTrailAt = -10.0;
        footstepCycleCursor = 0;
        hasLastWaterWalkPos = false;
        lastWaterWalkAt = -10.0;
        lastBeatSyncFxAt = -10.0;
        beatSyncStep = 0;
        lastSnowballFireworkEpoch = -1;
        fireworksHopUntil = 0;
        nextRampDropAt = -10.0;
        wasEmoteFrozen = false;
        emoteFrozenTime = 0;
        stealthStreamArmed = false;
        activeRopeId = -1;
        activeRopeIsBody = false;
        activeRopeIsPhotonView = false;
        activeSurfaceId = -1;
        lastHoverboardHeld = false;
        lastMonkeReplacementVoice = false;
        lastMonkeLoudness = 0;
        registeredActorNr = client.LocalPlayer?.ActorNumber ?? 0;
        if (registeredActorNr > 0) LobbyTracker.RegisterBotActor(registeredActorNr);
        LobbyTracker.SyncRoster(client.CurrentRoom);
        Log.Write($"[bot {Slot}] joined \"{client.CurrentRoom?.Name}\" actor={client.LocalPlayer.ActorNumber} nick=\"{Nickname}\" view={viewId} at ({spawnPos.x:0.0},{spawnPos.y:0.0},{spawnPos.z:0.0}) color=({spawnR:0.##},{spawnG:0.##},{spawnB:0.##})");
        StartVoice();
    }

    private void OnEvent(EventData e)
    {
        LobbyTracker.IngestPunEvent(e.Sender, e.Code, e.CustomData, Clock.Now);
    }

    internal static BotState ResolveEffectiveState(BotState s, int slot)
    {
        if (s == null || s.slotOverrides == null || slot < 0 || slot >= s.slotOverrides.Length)
            return s;
        var ov = s.slotOverrides[slot];
        if (ov == null || !ov.enabled)
            return s;

        bool inheritGlobal = ov.action < 0;
        bool mirror = inheritGlobal ? s.copyMovement : (ov.action == 4);
        bool blockVision = !inheritGlobal && ov.action == 5;
        bool frozen = inheritGlobal ? s.freezeBots : (ov.action == 6);
        bool walkSimMode = !inheritGlobal && ov.action == 7;
        int mappedMode = inheritGlobal
            ? s.mode
            : (ov.action switch
            {
                4 => 0,
                5 => 4,
                6 => 0,
                7 => 5,
                8 => 6,
                9 => 7,
                10 => 8,
                11 => 9,
                12 => 10,
                13 => 11,
                14 => 12,
                15 => 13,
                >= 16 and <= 104 => ov.action - 2,
                _ => Math.Clamp(ov.action, 0, 3)
            });
        int effPosePreset = ov.rigPosePreset >= 0 ? ov.rigPosePreset : s.rigPosePreset;
        int effGesture = ov.handGesture >= 0 ? ov.handGesture : s.handGesture;
        bool highRateAction = mirror || blockVision || walkSimMode || ov.action == 1 || ov.action == 2 || ov.action >= 8;
        return new BotState
        {
            pos = s.pos,
            forward = s.forward,
            mode = mappedMode,
            radius = Math.Max(1, ov.orbitRadius),
            orbitSpeed = Math.Max(1, ov.orbitSpeed),
            walkSpeed = s.walkSpeed,
            room = s.room,
            regionName = s.regionName,
            zoneName = s.zoneName,
            botCount = s.botCount,
            region = s.region,
            nickname = s.nickname,
            emote = ov.emote,
            emoteSeq = ov.emoteSeq,
            emoteVolume = s.emoteVolume,
            micVolume = s.micVolume,
            visualizer = s.visualizer,
            visualizerStrength = s.visualizerStrength,
            micLevel = s.micLevel,
            grab = s.grab,
            grabPos = s.grabPos,
            serializationRate = (mirror && ov.copyDelaySeconds <= 0.01f)
                ? Math.Clamp(Math.Max(30, s.serializationRate), 1, MaxSerializationRateHz)
                : ((highRateAction || s.grabBots || s.grabHands || s.bodyPoseMode >= 6 || s.headPoseMode >= 1 || effPosePreset >= 2)
                    ? Math.Clamp(Math.Max(20, s.serializationRate), 1, MaxSerializationRateHz)
                    : Math.Clamp(s.serializationRate, 1, MaxSerializationRateHz)),
            snappy = s.snappy,
            statsMode = s.statsMode,
            myPing = s.myPing,
            myFps = s.myFps,
            myTargetFps = s.myTargetFps,
            spin = ov.spin,
            spinSpeed = ov.spinSpeed > 0 ? ov.spinSpeed : 3,
            mic = s.mic,
            hqMic = s.hqMic,
            copyMovement = mirror,
            copyMovementTrail = false,
            trailDelay = s.trailDelay,
            tpSeq = s.tpSeq,
            slotTpSeq = ov.tpSeq,
            slotTargets = s.slotTargets,
            slotRotations = s.slotRotations,
            config = s.config,
            hold = s.hold,
            joinOnly = s.joinOnly,
            poseValid = s.poseValid,
            bodyPos = s.bodyPos,
            bodyRot = s.bodyRot,
            headRot = s.headRot,
            lHandPos = s.lHandPos,
            lHandRot = s.lHandRot,
            rHandPos = s.rHandPos,
            rHandRot = s.rHandRot,
            colorR = ov.colorMode >= 0 ? ov.colorR : s.colorR,
            colorG = ov.colorMode >= 0 ? ov.colorG : s.colorG,
            colorB = ov.colorMode >= 0 ? ov.colorB : s.colorB,
            myColorR = s.myColorR,
            myColorG = s.myColorG,
            myColorB = s.myColorB,
            hasMyColor = s.hasMyColor,
            colorGradient = s.colorGradient,
            colorMode = ov.colorMode >= 0 ? ov.colorMode : s.colorMode,
            refreshSeq = s.refreshSeq,
            colorRpcIndex = s.colorRpcIndex,
            targetActor = ov.useGlobalTarget ? s.targetActor : ov.targetActor,
            targetName = ov.useGlobalTarget ? s.targetName : ov.targetName,
            targetAuto = ov.useGlobalTarget ? s.targetAuto : ov.targetAuto,
            orbitYOffset = ov.orbitYOffset,
            orbitStyle = s.orbitStyle,
            formationControlMode = s.formationControlMode,
            followSpacing = s.followSpacing,
            formationColorTheme = s.formationColorTheme,
            orbitAutoDance = s.orbitAutoDance,
            copyDelaySeconds = Math.Clamp(ov.copyDelaySeconds, 0f, 10f),
            copyStepSeconds = 0f,
            copyStagger = false,
            botCopyDelays = null,
            emoteSpeed = ov.emoteSpeed > 0.05f ? ov.emoteSpeed : 1f,
            emoteAudio = s.emoteAudio,
            freezeBots = frozen || s.freezeBots,
            grabBots = s.grabBots,
            grabHands = s.grabHands,
            grabHead = s.grabHead,
            allowOthersGrab = s.allowOthersGrab,
            throwPhysics = s.throwPhysics,
            throwStrength = s.throwStrength,
            punchStrength = s.punchStrength,
            gravityEnabled = s.gravityEnabled,
            gravityScale = s.gravityScale,
            autoFloorY = s.autoFloorY,
            floorY = s.floorY,
            bodyPoseMode = s.bodyPoseMode,
            bodyPitch = s.bodyPitch,
            bodyYaw = s.bodyYaw,
            bodyRoll = s.bodyRoll,
            bodySpinSpeed = s.bodySpinSpeed,
            headPoseMode = s.headPoseMode,
            headPitch = s.headPitch,
            headYaw = s.headYaw,
            headRoll = s.headRoll,
            headSpinSpeed = s.headSpinSpeed,
            poseResetSeq = s.poseResetSeq,
            rigPosePreset = effPosePreset,
            handGesture = effGesture,
            owlStareMode = s.owlStareMode,
            starePoint = s.starePoint,
            rigFxMode = s.rigFxMode,
            flipSeq = s.flipSeq,
            flipStyle = s.flipStyle,
            rigRecMode = s.rigRecMode,
            rigRecSeq = s.rigRecSeq,
            rigRecStagger = s.rigRecStagger,
            copyTargetName = s.copyTargetName,
            rainbowSpeed = s.rainbowSpeed,
            joyMoveX = s.joyMoveX,
            joyMoveY = s.joyMoveY,
            joyUpDown = s.joyUpDown,
            joyTurnX = s.joyTurnX,
            joyYawDeg = s.joyYawDeg,
            vrHandsValid = s.vrHandsValid,
            localActorNr = s.localActorNr,
            vrLeftGrab = s.vrLeftGrab,
            vrRightGrab = s.vrRightGrab,
            vrLHandPos = s.vrLHandPos,
            beeStyle = s.beeStyle,
            beeTeleportDelay = s.beeTeleportDelay,
            beeTeleportHeight = s.beeTeleportHeight,
            beeSyncAll = s.beeSyncAll,
            beeIncludeMe = s.beeIncludeMe,
            ghostBlinkSpeed = s.ghostBlinkSpeed,
            vrLHandRot = s.vrLHandRot,
            vrRHandPos = s.vrRHandPos,
            vrRHandRot = s.vrRHandRot,
            slotFloorY = s.slotFloorY,
            slotSurfaceY = s.slotSurfaceY,
            slotCollidedPos = s.slotCollidedPos,
            slotCollidedNormal = s.slotCollidedNormal,
            slotGroundNormal = s.slotGroundNormal,
            slotPhysEpoch = s.slotPhysEpoch,
            slotPhysPos = s.slotPhysPos,
            slotPhysRot = s.slotPhysRot,
            slotPhysVel = s.slotPhysVel,
            slotPhysSettled = s.slotPhysSettled,
            slotNavDir = s.slotNavDir,
            slotNavLookPos = s.slotNavLookPos,
            aiListenEnabled = s.aiListenEnabled,
            aiListenMode = s.aiListenMode,
            aiAllowedSpeakers = s.aiAllowedSpeakers,
            aiHandShapeMode = s.aiHandShapeMode,
            aiConvoMode = s.aiConvoMode,
            aiConvoTopic = s.aiConvoTopic,
            aiVoiceCommands = s.aiVoiceCommands,
            skyShapeMode = s.skyShapeMode,
            tourStopIndex = s.tourStopIndex,
            slotWallPos = s.slotWallPos,
            slotWallNormal = s.slotWallNormal,
            voiceFilter = s.voiceFilter,
            catapultSeq = s.catapultSeq,
            bridgeSlope = s.bridgeSlope,
            bipedalGait = s.bipedalGait,
            customFormationOffsets = s.customFormationOffsets,
            gameModeViewId = s.gameModeViewId,
            reportTagRpcIndex = s.reportTagRpcIndex,
            infectedActors = s.infectedActors,
            tagAll = s.tagAll,
            tagAura = s.tagAura,
            tagAuraRadius = s.tagAuraRadius,
            tagTarget = s.tagTarget,
            flickTag = s.flickTag,
            autoInfectBots = s.autoInfectBots,
            tagNeverMe = s.tagNeverMe,
            tagGunActor = s.tagGunActor,
            tagGunSeq = s.tagGunSeq,
            ghostPersona = s.ghostPersona,
            ghostSeqTrigger = s.ghostSeqTrigger,
            betaEmoteWaveDelay = s.betaEmoteWaveDelay,
            betaMirrorDancers = s.betaMirrorDancers,
            betaFreezeFrame = s.betaFreezeFrame,
            betaUnlocked = s.betaUnlocked,
            trainShrink = s.trainShrink,
            trainSizeLayerMask = s.trainSizeLayerMask,
            trainScale = s.trainScale,
            trainEase = s.trainEase,
            trainInstant = s.trainInstant,
            trainKeepSmall = s.trainKeepSmall,
            trainBoundsCenter = s.trainBoundsCenter,
            trainBoundsExtents = s.trainBoundsExtents,
            trainEnterPos = s.trainEnterPos,
            trainEnterValid = s.trainEnterValid,
            hoverboardMode = s.hoverboardMode,
            hoverboardSkinActor = s.hoverboardSkinActor,
            braceletMode = s.braceletMode,
            braceletLeftHand = s.braceletLeftHand,
            builderWatch = s.builderWatch,
            monkeFaceMode = s.monkeFaceMode,
            expressiveIk = s.expressiveIk,
            freeHoverboardViewId = s.freeHoverboardViewId,
            dropBoardRpcIndex = s.dropBoardRpcIndex,
            dropBoardSeq = s.dropBoardSeq,
            snowballMode = s.snowballMode,
            snowballFireRate = s.snowballFireRate,
            snowballSpeed = s.snowballSpeed,
            snowballAimTarget = s.snowballAimTarget,
            localSnowballAimDir = s.localSnowballAimDir,
            throwableIndex = s.throwableIndex,
            tossSnowballSeq = s.tossSnowballSeq,
            nearRopeId = s.nearRopeId,
            nearRopePos = s.nearRopePos,
            ropeSwingViewId = s.ropeSwingViewId,
            ropeSetVelRpcIndex = s.ropeSetVelRpcIndex,
            nearSurfaceId = s.nearSurfaceId,
            nearSurfacePos = s.nearSurfacePos,
            nearSurfaceIsBlock = s.nearSurfaceIsBlock,
            playSplashRpcIndex = s.playSplashRpcIndex,
            splashSeq = s.splashSeq,
            autoSplash = s.autoSplash,
            cosmeticTryonRpcIndex = s.cosmeticTryonRpcIndex,
            sparkleSeq = s.sparkleSeq,
            autoSparkle = s.autoSparkle,
            sparkleLoop = s.sparkleLoop,
            highFiveFx = s.highFiveFx,
            localHandFireMask = s.localHandFireMask,
            localRHandFirePos = s.localRHandFirePos,
            localRHandFireDir = s.localRHandFireDir,
            localLHandFirePos = s.localLHandFirePos,
            localLHandFireDir = s.localLHandFireDir,
            stealthAutoFire = s.stealthAutoFire,
            playGeodeRpcIndex = s.playGeodeRpcIndex,
            onHandTapRpcIndex = s.onHandTapRpcIndex,
            geodeSeq = s.geodeSeq,
            geodeFxLoop = s.geodeFxLoop,
            handTapFxMode = s.handTapFxMode,
            surfaceMatIndices = s.surfaceMatIndices,
            snowBurstFxMode = s.snowBurstFxMode,
            splashAura = s.splashAura,
            gtfxShow = s.gtfxShow,
            updateQuestScoreRpcIndex = s.updateQuestScoreRpcIndex,
            updateRankedInfoRpcIndex = s.updateRankedInfoRpcIndex,
            questScoreMode = s.questScoreMode,
            rankedBadgeMode = s.rankedBadgeMode,
            rankedMaxTier = s.rankedMaxTier,
            roomActorNrs = s.roomActorNrs,
            snowBurstGunActor = s.snowBurstGunActor,
            footstepTrailMode = s.footstepTrailMode,
            waterWalkTrail = s.waterWalkTrail,
            beatSyncFx = s.beatSyncFx,
            hoverboardRampDrop = s.hoverboardRampDrop,
            emoteFreeze = s.emoteFreeze,
            pcAudioLoopback = s.pcAudioLoopback,
            projectileColorMode = s.projectileColorMode,
            projectileColorR = s.projectileColorR,
            projectileColorG = s.projectileColorG,
            projectileColorB = s.projectileColorB,
            goldWaveChoreo = s.goldWaveChoreo,
            playHandTapRpcIndex = s.playHandTapRpcIndex,
            handTapBeatboxMode = s.handTapBeatboxMode,
            stiltTapSparkles = s.stiltTapSparkles,
            playSelfInstrumentRpcIndex = s.playSelfInstrumentRpcIndex,
            selfInstrumentRiffMode = s.selfInstrumentRiffMode,
            nonCosmHandRpcIndex = s.nonCosmHandRpcIndex,
            nonCosmHandFlash = s.nonCosmHandFlash,
            questPointsChimeSeq = s.questPointsChimeSeq,
            rainbowImpactBurst = s.rainbowImpactBurst,
            ownerUnlocked = s.ownerUnlocked,
            hasConcertAnchor = s.hasConcertAnchor,
            concertAnchorPos = s.concertAnchorPos,
            concertAnchorYaw = s.concertAnchorYaw,
            concertAnchorGroundY = s.concertAnchorGroundY,
            concertAnchorSeq = s.concertAnchorSeq,
            hasLiveHandPos = s.hasLiveHandPos,
            liveHandPos = s.liveHandPos,
            updateNativeSizeRpcIndex = s.updateNativeSizeRpcIndex,
            botNativeSizeEnabled = s.botNativeSizeEnabled,
            botNativeSizeScale = s.botNativeSizeScale,
            botScalePulseMode = s.botScalePulseMode,
            subCosmeticCycleRpcIndex = s.subCosmeticCycleRpcIndex,
            subCosmeticSignalRpcIndex = s.subCosmeticSignalRpcIndex,
            botSubCosmeticCycle = s.botSubCosmeticCycle,
            botSubCosmeticPackedId = s.botSubCosmeticPackedId,
            blocksSizeMode = s.blocksSizeMode,
            blocksShrinkMask = s.blocksShrinkMask,
            blocksGrowMask = s.blocksGrowMask,
            remoteGrabbers = s.remoteGrabbers
        };
    }

    /// <summary>Services the Photon connection to drain incoming events before pose updates.</summary>
    public void ServiceNetwork()
    {
        if (client == null || Failed || reconnecting) return;
        try { client.Service(); }
        catch (Exception ex) { ScheduleAutoReconnect("service: " + ex.Message); }
    }

    /// <summary>Advances the connection and, at the serialization rate, sends the body.</summary>
    public void Tick(BotState state, V3 worldPos, float dt, double now, int activeBots = 0, int orbitRank = -1, int orbitCount = 0, BotFormationPose? formationPose = null, BotTagOverride? tagOverride = null, bool forcePhaseSyncSend = false)
    {
        voice?.Tick();
        if (Joined && spawned && !intentionalLeave && bundle != null)
        {
            if (voice != null && voice.Joined)
            {
                if (voiceHealthySince <= 0) voiceHealthySince = now;
                else if (now - voiceHealthySince >= 45.0) voiceReconnectAttempts = 0;
            }
            else if (voice != null && !voice.Failed && voiceStartedAt > 0 && (now - voiceStartedAt) >= 12.0)
            {
                voice.Failed = true;
                voice.Error = "voice connect timeout (12s)";
            }
            else if (voice != null && voice.Failed)
            {
                voiceHealthySince = 0;
                if (nextVoiceReconnectAt <= 0)
                {
                    voiceReconnectAttempts++;
                    string vErr = voice.Error ?? "";
                    if (vErr.Contains("230") || vErr.Contains("231") || vErr.Contains("32755") ||
                        vErr.Contains("401") || vErr.Contains("403") ||
                        vErr.Contains("CustomAuthenticationFailed", StringComparison.OrdinalIgnoreCase) ||
                        voiceReconnectAttempts >= 2)
                    {
                        voiceRefreshAuthNext = true;
                    }
                    double delay = ComputeVoiceReconnectDelay(voiceReconnectAttempts);
                    nextVoiceReconnectAt = now + delay;
                    Log.Write($"[bot {Slot}] voice dropped ({voice.Error}) — auto-reconnecting voice in {delay:0.0}s (attempt #{voiceReconnectAttempts}{(voiceRefreshAuthNext ? ", refreshing auth" : "")})");
                }
                else if (now >= nextVoiceReconnectAt)
                {
                    MicPipeline.Unsubscribe(voice);
                    try { voice.Leave(); } catch { }
                    voice = null;
                    voiceStarted = false;
                    voiceStartedAt = 0;
                    nextVoiceReconnectAt = 0;
                    StartVoice();
                }
            }
        }

        if (client == null || Failed) return;
        if (reconnecting)
        {
            if (!intentionalLeave && now >= nextReconnectAt)
                _ = ReconnectAsync();
            return;
        }

        state = ResolveEffectiveState(state, Slot);

        if (client.State == ClientState.Joined && now >= nextRosterSync)
        {
            nextRosterSync = now + 0.25;
            LobbyTracker.SyncRoster(client.CurrentRoom);
        }

        // Track the menu or lobby target player's pose so SpawnRig (which fires during Service on join)
        // can spawn the rig near them instead of at the world origin.
        if (state != null)
        {
            bool useLobbyTarget = state.targetActor > 0 || !string.IsNullOrEmpty(state.targetName) || state.targetAuto;
            if (useLobbyTarget && LobbyTracker.TryResolveTarget(state.targetActor, state.targetName, state.targetAuto, now, 0f, out var initialTarget, out _))
            {
                spawnPos = initialTarget.BodyPos;
                spawnYaw = YawFrom(initialTarget.Forward);
            }
            else if (Math.Abs(state.pos.x) > 0.001f || Math.Abs(state.pos.z) > 0.001f)
            {
                spawnPos = state.pos;
                spawnYaw = YawFrom(state.forward);
            }
            else
            {
                spawnPos = DefaultStumpSpawn;
                spawnYaw = YawFrom(state.forward);
            }
            var c = BotColor(state, now);
            spawnR = c.x; spawnG = c.y; spawnB = c.z;
        }

        if (pendingDisconnectForSwitch)
        {
            pendingDisconnectForSwitch = false;
            try
            {
                if (!string.IsNullOrEmpty(pendingNonce) && authDict != null)
                {
                    authDict["Nonce"] = pendingNonce;
                    client.AuthValues.SetAuthPostData(authDict);
                    pendingNonce = null;
                }
                client.Disconnect();
            }
            catch (Exception ex)
            {
                switchingRegion = false;
                ScheduleAutoReconnect("region disconnect: " + ex.Message);
            }
        }
        if (pendingConnectOnTick && now >= nextConnectOnTickAt)
        {
            pendingConnectOnTick = false;
            try
            {
                if (!string.IsNullOrEmpty(pendingNonce) && authDict != null)
                {
                    authDict["Nonce"] = pendingNonce;
                    client.AuthValues.SetAuthPostData(authDict);
                    pendingNonce = null;
                }
                connectAttemptStartedAt = now;
                if (!client.ConnectToRegionMaster(region))
                {
                    Log.Write($"[bot {Slot}] ConnectToRegionMaster returned false ({region}) — scheduling retry");
                    ScheduleAutoReconnect("ConnectToRegionMaster returned false");
                    return;
                }
                Log.Write($"[bot {Slot}] connecting to {region} master for \"{Room}\"...");
            }
            catch (Exception ex)
            {
                ScheduleAutoReconnect("connect: " + ex.Message);
                return;
            }
        }

        try { client.Service(); }
        catch (Exception ex) { ScheduleAutoReconnect("service: " + ex.Message); return; }

        if (retryingJoin && client.State == ClientState.ConnectedToMasterServer && now >= nextJoinAttempt)
        {
            retryingJoin = false;
            connectAttemptStartedAt = now;
            string wantRegion = (joinRegions != null && joinRegionIndex >= 0 && joinRegionIndex < joinRegions.Length)
                ? joinRegions[joinRegionIndex]
                : region;
            if (!string.IsNullOrEmpty(wantRegion) && !string.Equals(region, wantRegion, StringComparison.OrdinalIgnoreCase))
                _ = SwitchRegionAsync(wantRegion);
            else
                JoinRoom();
        }
        else if (!Joined && !reconnecting && !switchingRegion && !pendingDisconnectForSwitch && !pendingConnectOnTick &&
                 !retryingJoin && !intentionalLeave && !Failed && connectAttemptStartedAt > 0 && (now - connectAttemptStartedAt) >= 15.0)
        {
            Log.Write($"[bot {Slot}] join timed out in state={client.State}; reconnecting...");
            connectAttemptStartedAt = 0;
            try { if (client.IsConnected) client.Disconnect(); } catch { }
            ScheduleAutoReconnect($"timeout ({client.State})");
            return;
        }

        UpdatePose(state, worldPos, dt, now, activeBots, orbitRank, orbitCount, formationPose, tagOverride);

        if (spawned && state != null)
        {
            if (postSpawnNickPushAt > 0 && now >= postSpawnNickPushAt)
            {
                postSpawnNickPushAt = 0;
                try
                {
                    if (client.LocalPlayer != null)
                    {
                        client.LocalPlayer.NickName = Nickname;
                        client.LocalPlayer.SetCustomProperties(new Hashtable { { (byte)255, Nickname }, { "didTutorial", true } });
                        lastBotCustomPropsSeq = -1;
                    }
                }
                catch { }
            }

            if (state.botCustomPropsSeq != lastBotCustomPropsSeq)
            {
                lastBotCustomPropsSeq = state.botCustomPropsSeq;
                try
                {
                    if (client.LocalPlayer != null)
                    {
                        var diff = BuildBotCustomPropsDiff(state.botCustomModKeys, state.botPlatformTag, appliedBotModKeys, ref appliedBotPlatformTag);
                        if (diff.Count > 0)
                            client.LocalPlayer.SetCustomProperties(diff);
                    }
                }
                catch { }
            }

            // Server-sided Forest Train Shrink transition & unmodded-visible box pulse (Beta only)
            if (UpdateTrainShrinkState(state, now))
            {
                if (trainReturnTeleportPending)
                {
                    pendingTeleport = true;
                    teleportSendsRemaining = 2;
                    trainReturnTeleportPending = false;
                }
                int wantMask = ResolveTrainSizeLayerMask(state);
                bool maskChanged = lastReliableSizeLayerMask != wantMask;
                SerializeReliable(state, now, force: maskChanged);
                SerializeBody(state, forceTeleport: trainPulseActive || pendingTeleport, forceReliable: maskChanged);
                nextSerialize = now + 0.030;
                try { client.Service(); } catch { }
            }
            if (trainReliableReconfirmAt > 0 && now >= trainReliableReconfirmAt)
            {
                trainReliableReconfirmAt = 0;
                SerializeReliable(state, now, force: true);
                try { client.Service(); } catch { }
            }

            // Unmodded-visible world & showmanship RPCs (strictly rate-limited & MonkeAgent-safe)
            TickVanillaWorldAndShowmanshipRpcs(state, now);

            // Live color/name change (instant-teleport style): serialize a "teleported" body, wait
            // ~2 frames (2/72s), then push the new color RPC + nickname and serialize back. This
            // forces receivers to re-read the rig so the change sticks anywhere, not just at spawn.
            bool refreshing = false;
            if (state.refreshSeq != lastRefreshSeq)
            {
                lastRefreshSeq = state.refreshSeq;
                overridePos = new V3(pose.x, pose.y - 16f, pose.z);
                SerializeBody(state, true);
                overridePos = null;
                refreshApplyAt = now + 2.0 / 72.0;
                refreshing = true;
            }

            if (refreshApplyAt > 0)
            {
                if (now >= refreshApplyAt)
                {
                    refreshApplyAt = 0;
                    ApplyLiveAppearance(state);
                    pendingTeleport = true;
                    SerializeBody(state, true);
                }
                else refreshing = true;
            }
            else if (state.formationColorTheme != lastColorThemeActive || (state.formationColorTheme && state.mode != lastColorThemeMode))
            {
                lastColorThemeActive = state.formationColorTheme;
                lastColorThemeMode = state.mode;
                lastRainbowRefresh = now;
                var tc = BotColor(state, now);
                spawnR = tc.x; spawnG = tc.y; spawnB = tc.z;
                ApplyLiveAppearance(state, sendColor: true, sendNickname: false);
            }
            else if (state.mode != lastAutoLegMode && (state.mode == 120 || lastAutoLegMode == 120))
            {
                lastAutoLegMode = state.mode;
                lastAutoLegR = state.myColorR;
                lastAutoLegG = state.myColorG;
                lastAutoLegB = state.myColorB;
                lastAutoLegColorRefresh = now;
                var lc = BotColor(state, now);
                if (Math.Abs(spawnR - lc.x) > 0.04f || Math.Abs(spawnG - lc.y) > 0.04f || Math.Abs(spawnB - lc.z) > 0.04f)
                {
                    spawnR = lc.x; spawnG = lc.y; spawnB = lc.z;
                    ApplyLiveAppearance(state, sendColor: true, sendNickname: false);
                }
            }
            else if (state.mode == 120 && state.hasMyColor && (Slot == 0 || lastFormationLowerLimb) &&
                     now - lastAutoLegColorRefresh >= 2.5 &&
                     (Math.Abs(state.myColorR - lastAutoLegR) > 0.04f ||
                      Math.Abs(state.myColorG - lastAutoLegG) > 0.04f ||
                      Math.Abs(state.myColorB - lastAutoLegB) > 0.04f))
            {
                lastAutoLegR = state.myColorR;
                lastAutoLegG = state.myColorG;
                lastAutoLegB = state.myColorB;
                lastAutoLegColorRefresh = now;
                var lc = BotColor(state, now);
                spawnR = lc.x; spawnG = lc.y; spawnB = lc.z;
                ApplyLiveAppearance(state, sendColor: true, sendNickname: false);
            }
            else if (!(state.mode == 120 && state.hasMyColor && (Slot == 0 || lastFormationLowerLimb)) &&
                     (((state.colorMode == 3 || (state.colorMode >= 5 && state.colorMode <= 8)) &&
                       now - lastRainbowRefresh >= ((state.colorMode >= 5 && state.colorMode <= 7) ? 0.45 : 0.75)) ||
                      (state.formationColorTheme && (state.mode == 2 || state.mode == 95 || BotFormationCoordinator.IsFormationMode(state.mode)) &&
                       now - lastRainbowRefresh >= 0.85) ||
                      (state.visualizer >= 2 && Math.Max(state.micLevel, MicPipeline.CurrentLevel) > 0.01f &&
                       now - lastRainbowRefresh >= 0.35)))
            {
                lastRainbowRefresh = now;
                var rc = BotColor(state, now);
                spawnR = rc.x; spawnG = rc.y; spawnB = rc.z;
                ApplyLiveAppearance(state, sendColor: true, sendNickname: false);
            }

            if (!refreshing)
            {
                bool laggyFx = state.rigFxMode == 2;
                int rate = ResolveEffectiveRateHz(state, laggyFx, zeroDelayMirrorActive, IsAnyGrabActive, physicsActive || ragdollActive, walkSimActive);
                bool isLegBotPriority = !laggyFx && state.mode == 120 && !state.copyMovement && !state.freezeBots;
                bool isLockstepPair = !laggyFx && IsLockstepBipedalMode(state.mode) && !state.copyMovement && !state.freezeBots;
                int wireRate = laggyFx
                    ? rate
                    : (isLegBotPriority
                        ? ComputeMode120SafeWireRateHz(rate, client.CurrentRoom?.PlayerCount ?? 1, Math.Max(1, activeBots), Slot)
                        : ComputeSafeWireRateHz(rate, client.CurrentRoom?.PlayerCount ?? 1, Math.Max(1, activeBots)));
                double interval = laggyFx ? 0.5 : (1.0 / wireRate);
                double minImmInterval = (isLegBotPriority && Slot == 0) ? Math.Max(interval, 0.035) : Math.Max(interval, 0.025);
                bool phaseLockedMode120 = isLegBotPriority && Slot == 0 && state.lastLegSyncAt > 0.0 && (now - state.lastLegSyncAt) <= 0.30;

                if (!laggyFx && forceTagImmediateSerialize)
                {
                    bool tagTp = forceTagTeleportSerialize;
                    forceTagImmediateSerialize = false;
                    forceTagTeleportSerialize = false;
                    nextSerialize = now + interval;
                    SerializeBody(state, forceTeleport: tagTp, forceReliable: tagTp);
                    try { client.Service(); } catch { }
                }
                else if (!laggyFx && immediateEmotePush)
                {
                    immediateEmotePush = false;
                    nextSerialize = now + interval;
                    SerializeBody(state, forceTeleport: false, forceReliable: true);
                    try { client.Service(); } catch { }
                }
                else if (!laggyFx && phaseLockedMode120)
                {
                    if (forcePhaseSyncSend || now >= nextSerialize)
                    {
                        lastImmediateSend = now;
                        nextSerialize = now + 0.14; // safety fallback only if sync ticks stop
                        immediateMirrorSend = false;
                        SerializeBody(state);
                        try { client.LoadBalancingPeer?.SendOutgoingCommands(); } catch { }
                        try { client.Service(); } catch { }
                    }
                }
                else if (isLockstepPair)
                {
                    if (forcePhaseSyncSend || now >= nextSerialize)
                    {
                        lastImmediateSend = now;
                        nextSerialize = now + 0.14; // strictly driven together by MainForm lockstep trigger (0.14s safety fallback)
                        immediateMirrorSend = false;
                        SerializeBody(state);
                        try { client.LoadBalancingPeer?.SendOutgoingCommands(); } catch { }
                    }
                }
                else if (!laggyFx && immediateMirrorSend && (now - lastImmediateSend) >= minImmInterval)
                {
                    lastImmediateSend = now;
                    nextSerialize = now + interval;
                    immediateMirrorSend = false;
                    SerializeBody(state);
                    try { client.Service(); } catch { }
                }
                else if (now >= nextSerialize)
                {
                    nextSerialize = (now - nextSerialize > interval * 2.0) ? (now + interval) : (nextSerialize + interval);
                    immediateMirrorSend = false;
                    SerializeBody(state);
                    if (!laggyFx && (wireRate >= 30 || zeroDelayMirrorActive || IsAnyGrabActive))
                    {
                        try { client.Service(); } catch { }
                    }
                }
            }
        }
    }

    internal static bool IsLockstepBipedalMode(int mode)
        => mode is 78 or 79 or 80 or 81 or 82 or 83 or 84 or 85 or 91 or 92 or 93 or 124;

    internal static int ResolveEffectiveRateHz(BotState s, bool laggyFx, bool zeroDelayMirror, bool anyGrab, bool physicsActive, bool walkSimActive)
    {
        if (laggyFx) return 2;
        int req = Math.Clamp(s != null && s.serializationRate > 0 ? s.serializationRate : 60, 1, MaxSerializationRateHz);
        if (zeroDelayMirror || anyGrab || (s != null && (s.mode == 4 || s.mode >= 14 || s.emote >= 0 || (s.orbitAutoDance && s.mode == 2))))
            return Math.Clamp(Math.Max(30, req), 1, MaxSerializationRateHz);
        if (physicsActive || walkSimActive || (s != null && (s.bodyPoseMode >= 6 || s.headPoseMode >= 1 || s.rigPosePreset >= 2 || s.mode >= 6)))
            return Math.Clamp(Math.Max(20, req), 1, MaxSerializationRateHz);
        return req;
    }

    internal static bool ShouldSendReliableKeyframe(double now, double lastSentAt, bool forceTeleport, bool teleport) =>
        forceTeleport || teleport || (now - lastSentAt >= 0.25);

    // Pushes the current color (RPC_InitializeNoobMaterial on the rig's PhotonView) and nickname
    // (actor property 255) to the room, for the live appearance refresh.
    private void ApplyLiveAppearance(BotState s, bool sendColor = true, bool sendNickname = true)
    {
        if (sendNickname)
        {
            string nick = s.nickname;
            if (s.copyTargetName && lastAnchorActor > 0 && LobbyTracker.TryGetPlayerNickname(lastAnchorActor, out string tNick))
                nick = tNick;

            nick = SanitizeGorillaTagNickname(nick, Nickname);
            if (!string.IsNullOrEmpty(nick))
            {
                try
                {
                    Nickname = nick;
                    client.NickName = nick;
                    var props = new Hashtable { { (byte)255, nick } };
                    client.LocalPlayer.SetCustomProperties(props);
                    client.LocalPlayer.NickName = nick;
                }
                catch { }
            }
        }

        if (sendColor)
        {
            try
            {
                var rpc = new Hashtable
                {
                    { (byte)0, viewId },                              // keyByteZero: PhotonView id
                    { (byte)2, (int)(Clock.Now * 1000.0) },           // keyByteTwo: timestamp (RPC has PhotonMessageInfo)
                    { (byte)4, new object[] { spawnR, spawnG, spawnB } } // keyByteFour: args (r,g,b)
                };
                if (s.colorRpcIndex >= 0)
                    rpc[(byte)5] = (byte)s.colorRpcIndex;             // keyByteFive: RPC shortcut index
                else
                    rpc[(byte)3] = "RPC_InitializeNoobMaterial";      // keyByteThree: RPC name fallback for standalone mode
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
            }
            catch { }
        }
    }

    internal static V3 ComputeOrbitOffset(double now, int slot, int count, float radius, float orbitSpeed, float yOffset)
        => ComputeOrbitOffset(now, slot, count, radius, orbitSpeed, yOffset, orbitStyle: 3);

    internal static V3 ComputeOrbitOffset(double now, int slot, int count, float radius, float orbitSpeed, float yOffset, int orbitStyle)
    {
        int n = Math.Max(1, count);
        int rank = ((slot % n) + n) % n;
        float baseR = Math.Max(1f, radius);
        float scale = baseR / 3f;
        int style = Math.Clamp(orbitStyle, 0, 3);

        if (style == 3)
        {
            float angle = (float)now * orbitSpeed * 0.5f + (float)(Math.PI * 2.0 * rank / n);
            return new V3((float)Math.Cos(angle) * baseR, yOffset, (float)Math.Sin(angle) * baseR);
        }

        if (style == 1)
        {
            float r = Math.Clamp((1.05f + n * 0.35f) * scale, 1.0f, 18.0f);
            float angle = (float)now * orbitSpeed * 0.5f + (float)(Math.PI * 2.0 * rank / n);
            return new V3((float)Math.Cos(angle) * r, yOffset, (float)Math.Sin(angle) * r);
        }

        if (style == 2)
            return ComputeMultiRingOrbitOffset(now, rank, n, scale, orbitSpeed, yOffset);

        // style == 0: Auto (adapt formation & radius smoothly based on active orbiting bot count)
        if (n == 1)
        {
            float r = Math.Clamp(1.35f * scale, 1.0f, 12.0f);
            float angle = (float)now * orbitSpeed * 0.55f;
            float bobY = 0.22f * (float)Math.Sin(now * 2.4);
            return new V3((float)Math.Cos(angle) * r, yOffset + bobY, (float)Math.Sin(angle) * r);
        }
        if (n == 2)
        {
            float r = Math.Clamp(1.70f * scale, 1.15f, 14.0f);
            float angle = (float)now * orbitSpeed * 0.52f + rank * (float)Math.PI;
            float bobY = 0.28f * (float)Math.Sin(now * 2.6 + rank * Math.PI);
            return new V3((float)Math.Cos(angle) * r, yOffset + bobY, (float)Math.Sin(angle) * r);
        }
        if (n == 3)
        {
            float r = Math.Clamp(2.05f * scale, 1.30f, 16.0f);
            float angle = (float)now * orbitSpeed * 0.50f + (float)(Math.PI * 2.0 * rank / 3.0);
            return new V3((float)Math.Cos(angle) * r, yOffset, (float)Math.Sin(angle) * r);
        }
        if (n <= 6)
        {
            float r = Math.Clamp((1.05f + n * 0.35f) * scale, 1.50f, 18.0f);
            float angle = (float)now * orbitSpeed * 0.50f + (float)(Math.PI * 2.0 * rank / n);
            return new V3((float)Math.Cos(angle) * r, yOffset, (float)Math.Sin(angle) * r);
        }
        if (n <= 9)
        {
            float r = Math.Clamp((1.15f + n * 0.32f) * scale, 2.40f, 18.0f);
            float angle = (float)now * orbitSpeed * 0.48f + (float)(Math.PI * 2.0 * rank / n);
            float waveY = ((rank % 2 == 0) ? 1f : -1f) * 0.45f * (float)Math.Cos(now * 2.2) + 0.15f;
            return new V3((float)Math.Cos(angle) * r, yOffset + waveY, (float)Math.Sin(angle) * r);
        }
        return ComputeMultiRingOrbitOffset(now, rank, n, scale, orbitSpeed, yOffset);
    }

    private static V3 ComputeMultiRingOrbitOffset(double now, int rank, int n, float scale, float orbitSpeed, float yOffset)
    {
        if (n <= 3)
        {
            float r = Math.Clamp((1.05f + n * 0.35f) * scale, 1.0f, 18.0f);
            float angle = (float)now * orbitSpeed * 0.5f + (float)(Math.PI * 2.0 * rank / n);
            return new V3((float)Math.Cos(angle) * r, yOffset, (float)Math.Sin(angle) * r);
        }

        int innerCount = Math.Max(2, (int)Math.Round(n * 0.40));
        int outerCount = n - innerCount;
        float rInner = Math.Clamp((1.15f + innerCount * 0.25f) * scale, 1.15f, 12.0f);
        if (rank < innerCount)
        {
            float angle = (float)now * orbitSpeed * 0.62f + (float)(Math.PI * 2.0 * rank / innerCount);
            return new V3((float)Math.Cos(angle) * rInner, yOffset + 0.15f, (float)Math.Sin(angle) * rInner);
        }

        int outerRank = rank - innerCount;
        float rOuter = Math.Max(
            rInner + 1.15f * Math.Max(0.7f, scale),
            Math.Clamp((1.85f + outerCount * 0.32f) * scale, 2.2f, 18.0f));
        float outerAngle = -(float)now * orbitSpeed * 0.42f + (float)(Math.PI * 2.0 * outerRank / outerCount);
        return new V3((float)Math.Cos(outerAngle) * rOuter, yOffset - 0.10f, (float)Math.Sin(outerAngle) * rOuter);
    }

    /// <summary>
    /// Computes dense gapless (rank, groupSize) assignments for currently active, ungrabbed orbiting bots
    /// sharing the same target so adding/removing/grabbing a bot re-spaces the remaining ring without gaps.
    /// </summary>
    internal static void ComputeOrbitGroupMembership(
        IReadOnlyList<Bot> bots,
        BotState globalState,
        out int[] orbitRanks,
        out int[] orbitCounts,
        out int joinedCount,
        bool requireJoined = true)
    {
        int count = bots?.Count ?? 0;
        orbitRanks = new int[count];
        orbitCounts = new int[count];
        Array.Fill(orbitRanks, -1);

        int jCount = 0;
        for (int i = 0; i < count; i++)
        {
            var b = bots[i];
            if (b != null && !b.Failed && b.Joined) jCount++;
        }
        joinedCount = jCount > 0 ? jCount : count;
        if (count == 0 || globalState == null) return;

        var groups = new Dictionary<(bool auto, int actor, string name), List<int>>();
        for (int i = 0; i < count; i++)
        {
            var b = bots[i];
            if (b == null || b.Failed) continue;
            if (requireJoined && !b.Joined) continue;
            if (b.IsAnyGrabActive || b.IsPhysicsOrSuspended) continue;

            var eff = ResolveEffectiveState(globalState, b.Slot);
            if (eff == null || eff.mode != 2 || eff.copyMovement || eff.freezeBots || eff.grab != 0)
                continue;

            if (eff.slotTargets != null && b.Slot >= 0 && b.Slot < eff.slotTargets.Length)
            {
                var st = eff.slotTargets[b.Slot];
                if (!(st.x == 0f && st.y == 0f && st.z == 0f) && float.IsFinite(st.x))
                    continue;
            }

            var key = (eff.targetAuto, eff.targetActor, eff.targetName ?? "");
            if (!groups.TryGetValue(key, out var members))
            {
                members = new List<int>();
                groups[key] = members;
            }
            members.Add(i);
        }

        foreach (var members in groups.Values)
        {
            int gSize = members.Count;
            for (int r = 0; r < gSize; r++)
            {
                int idx = members[r];
                orbitRanks[idx] = r;
                orbitCounts[idx] = gSize;
            }
        }
    }

    internal static V3 ComputeBlockVisionPos(V3 anchorPos, V3 lookDir, int slot, int count, float yOffset, float distance = 0.75f)
    {
        float lm = (float)Math.Sqrt(lookDir.x * lookDir.x + lookDir.y * lookDir.y + lookDir.z * lookDir.z);
        V3 dir = lm > 1e-4f
            ? new V3(lookDir.x / lm, lookDir.y / lm, lookDir.z / lm)
            : new V3(0f, 0f, 1f);

        float hm = (float)Math.Sqrt(dir.x * dir.x + dir.z * dir.z);
        V3 right = hm > 1e-4f
            ? new V3(dir.z / hm, 0f, -dir.x / hm)
            : new V3(1f, 0f, 0f);

        int n = Math.Max(1, count);
        float spread = slot == 0 ? 0f : (((slot % 2 == 1) ? 1 : -1) * ((slot + 1) / 2) * 0.28f);
        return new V3(
            anchorPos.x + dir.x * distance + right.x * spread,
            anchorPos.y + dir.y * distance + yOffset,
            anchorPos.z + dir.z * distance + right.z * spread);
    }

    internal static V3 ComputeShadowCloneOffset(Q4 targetBodyRot, int slot, float spacing = 1.05f)
    {
        int side = (slot % 2 == 0) ? 1 : -1;
        int rank = (slot / 2) + 1;
        return RigMath.Rotate(RigMath.Normalize(targetBodyRot), new V3(side * rank * spacing, 0f, 0f));
    }

    internal static bool IsTargetLookingAtBot(V3 targetPos, Q4 targetBodyRot, Q4 targetHeadRot, V3 botPos, float dotThreshold = 0.55f)
    {
        V3 lookDir = RigMath.Rotate(RigMath.Normalize(RigMath.Mul(targetBodyRot, targetHeadRot)), new V3(0f, 0f, 1f));
        float lm = (float)Math.Sqrt(lookDir.x * lookDir.x + lookDir.y * lookDir.y + lookDir.z * lookDir.z);
        if (lm < 1e-4f) lookDir = new V3(0f, 0f, 1f);
        else lookDir = new V3(lookDir.x / lm, lookDir.y / lm, lookDir.z / lm);

        V3 toBot = new V3(botPos.x - targetPos.x, botPos.y - targetPos.y, botPos.z - targetPos.z);
        float bm = (float)Math.Sqrt(toBot.x * toBot.x + toBot.y * toBot.y + toBot.z * toBot.z);
        if (bm < 0.05f) return true;
        toBot = new V3(toBot.x / bm, toBot.y / bm, toBot.z / bm);

        float dot = lookDir.x * toBot.x + lookDir.y * toBot.y + lookDir.z * toBot.z;
        return dot > dotThreshold;
    }

    internal static V3 ComputePiggybackPos(V3 anchorPos, int slot, float yOffset)
        => new(anchorPos.x, anchorPos.y + 0.65f * (slot + 1) + yOffset, anchorPos.z);

    internal static V3 ComputeJumpscarePos(V3 anchorPos, V3 lookDir, int slot, int count, float yOffset)
        => ComputeBlockVisionPos(anchorPos, lookDir, slot, count, yOffset, 0.42f);

    internal static int GestureToHandPosition(int gesture) => gesture switch
    {
        1 => 999999, // Fist / Grip
        2 => 990990, // Point (Both)
        3 => 99099,  // Thumbs Up
        4 => 90090,  // Finger Gun
        _ => 0       // Open / Wave
    };

    /// <summary>
    /// Computes authentic Gorilla Tag 6-digit handPosition (Left*1000 + Right; per hand: Thumb*100 + Grip*10 + Index)
    /// for expressive emotes like Take The L (grip held = L shape with thumb &amp; index extended on raised hand by head).
    /// </summary>
    private static int ResolveConcertSingleHandFingers(V3 p, bool isLeft, double t)
    {
        float sx = isLeft ? -0.23f : 0.23f;
        float dx = p.x - sx;
        float dy = p.y - 0.04f;
        float reach = (float)Math.Sqrt(dx * dx + dy * dy + p.z * p.z);
        double beat = Math.Sin(t * 6.8 + (isLeft ? 0.0 : 1.9));

        // Mic grip when hand is near chest/face
        if (Math.Abs(p.x) < 0.24f && p.y > -0.14f && p.y < 0.36f && p.z > 0.14f && p.z < 0.48f)
            return beat > 0.55 ? 997 : 999;

        // Pointing at crowd or sky when arm extends forward or high
        if ((p.z > 0.40f && p.y > -0.10f) || (p.y > 0.34f && reach > 0.48f && Math.Abs(p.x) < 0.56f))
            return (p.z > 0.50f && beat > 0.45) ? 90 : 990;

        // High wide crowd wave / praise
        if (p.y > 0.38f && Math.Abs(p.x) >= 0.42f)
            return beat > 0.20 ? 0 : 33;

        // Low pump / groove
        if (p.y <= -0.10f)
        {
            if (p.z > 0.28f)
                return beat > 0.55 ? 990 : 999;
            return beat > 0.30 ? 0 : (beat < -0.30 ? 444 : 220);
        }

        // Mid-range rap cadence
        if (p.z > 0.28f)
            return beat > 0.15 ? 990 : (beat < -0.35 ? 0 : 999);
        return beat > 0.35 ? 990 : (beat < -0.20 ? 0 : 999);
    }

    internal static int ResolveEmoteHandPosition(FortniteEmoteDef def, in EmoteFrame ef, double sampleTime = 0.0)
    {
        if (def == null) return 0;
        string raw = $"{def.Title} {def.AnimationName}";
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (char c in raw)
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        string key = sb.ToString();

        int left = 0, right = 0;
        if (string.Equals(def.Category, "LIVE EVENTS", StringComparison.OrdinalIgnoreCase)
            || BotFormationCoordinator.IsConcertEmoteIndex(def.Index))
        {
            left = ResolveConcertSingleHandFingers(ef.LHandPos, true, sampleTime);
            right = ResolveConcertSingleHandFingers(ef.RHandPos, false, sampleTime);
            return left * 1000 + right;
        }
        if (key.Contains("takethel") || key.Contains("loser"))
        {
            // Hold Grip (090 = Thumb & Index extended -> L shape) on the raised hand near the head.
            if (ef.RHandPos.y >= ef.LHandPos.y) right = 90;
            else left = 90;
        }
        else if (key.Contains("fingergun") || key.Contains("pew") || key.Contains("bang"))
        {
            left = 90;
            right = 90;
        }
        else if (key.Contains("pointitout") || key.Contains("disagree") || key.Contains("laughitup") || key.Contains("fingerwag"))
        {
            bool rUp = ef.RHandPos.y > 0.10f;
            bool lUp = ef.LHandPos.y > 0.10f;
            if (rUp && lUp) { left = 990; right = 990; }
            else if (ef.RHandPos.y >= ef.LHandPos.y) right = 990;
            else left = 990;
        }
        else if (key.Contains("thumbsup") || key.Contains("respect"))
        {
            left = 99;
            right = 99;
        }
        else if (key.Contains("dab") || key.Contains("punch") || key.Contains("boxer") || key.Contains("flex") || key.Contains("pumpernickel"))
        {
            left = 999;
            right = 999;
        }
        return left * 1000 + right;
    }

    internal static V3 HsvToRgb(float h, float s, float v)
    {
        h = h - (float)Math.Floor(h);
        if (s <= 0.0001f) return new V3(v, v, v);
        float hf = h * 6f;
        int i = (int)Math.Floor(hf) % 6;
        float f = hf - (int)Math.Floor(hf);
        float p = v * (1f - s);
        float q = v * (1f - s * f);
        float t = v * (1f - s * (1f - f));
        return i switch
        {
            0 => new V3(v, t, p),
            1 => new V3(q, v, p),
            2 => new V3(p, v, t),
            3 => new V3(p, q, v),
            4 => new V3(t, p, v),
            _ => new V3(v, p, q)
        };
    }

    private void ApplySmoothedOrSnappedPose(V3 desired, V3 anchorPos, float radius, float dt, bool targetSwitched)
    {
        float dx = pose.x - anchorPos.x, dy = pose.y - anchorPos.y, dz = pose.z - anchorPos.z;
        float distToAnchor = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (!hasPositioned || targetSwitched || distToAnchor > Math.Max(4.5f, radius * 2.0f))
        {
            pose = desired;
            teleportSendsRemaining = 3;
            hasPositioned = true;
            return;
        }

        float alpha = 1f - (float)Math.Exp(-24.0 * Math.Clamp(dt, 0f, 0.25f));
        pose = RigMath.Lerp(pose, desired, alpha);
    }

    internal static float ComputeCopyDelay(BotState s, int slot, int botCount)
    {
        if (s == null) return 0f;
        if (s.botCopyDelays != null && slot >= 0 && slot < s.botCopyDelays.Length && s.botCopyDelays[slot] >= 0f)
            return Math.Clamp(s.botCopyDelays[slot], 0f, 10f);

        float baseDelay = Math.Max(0f, s.copyDelaySeconds);
        if (!s.copyStagger)
            return baseDelay;

        if (s.copyStepSeconds > 0.0001f)
        {
            int count = Math.Max(1, botCount > 0 ? botCount : Math.Max(1, s.botCount));
            if (count > 1 && baseDelay < 2.0f && baseDelay + (count - 1) * s.copyStepSeconds > 2.0f)
            {
                float effStep = (2.0f - baseDelay) / (count - 1);
                return Math.Clamp(baseDelay + slot * effStep, 0.0f, 2.0f);
            }
            return Math.Clamp(baseDelay + slot * s.copyStepSeconds, 0f, 10f);
        }

        return baseDelay * (slot + 1);
    }

    internal static float ComputeEmoteDelay(BotState s, int slot, int botCount)
    {
        if (s == null || slot <= 0) return 0f;
        if (!s.copyStagger && (s.botCopyDelays == null || s.botCopyDelays.Length <= slot))
            return 0f;
        float d0 = ComputeCopyDelay(s, 0, botCount);
        float dSlot = ComputeCopyDelay(s, slot, botCount);
        return Math.Max(0f, dSlot - d0);
    }

    private void UpdatePose(BotState s, V3 p, float dt, double now, int activeBots, int orbitRank = -1, int orbitCount = 0, BotFormationPose? formationPose = null, BotTagOverride? tagOverride = null)
    {
        if (s == null) return;

        bool concertAnchorTriggered = s.hasConcertAnchor && s.concertAnchorSeq > 0 && s.concertAnchorSeq != lastConcertAnchorSeq;
        if (concertAnchorTriggered)
        {
            lastConcertAnchorSeq = s.concertAnchorSeq;
            teleportSendsRemaining = 3;
            immediateEmotePush = true;
            hasPositioned = true;
        }

        if (s.poseResetSeq != lastPoseResetSeq)
        {
            lastPoseResetSeq = s.poseResetSeq;
            hasCustomBodyRot = false;
            customBodyRot = RigMath.Identity;
            hasCustomHeadRot = false;
            customHeadRot = RigMath.Identity;
            hasCustomLeftHand = false;
            customLHandPos = DefaultLHandPos;
            customLHandRot = RigMath.Identity;
            hasCustomRightHand = false;
            customRHandPos = DefaultRHandPos;
            customRHandRot = RigMath.Identity;
            velocity = default;
            physicsActive = false;
            suspendedInAir = false;
            bodySpinAngle = 0f;
            headSpinAngle = 0f;
            rigPoseSpinAngle = 0f;
            weepingAngelFrozen = false;
            hasGhostHeldPos = false;
            hasManualPlacedPos = false;
            beeTargetActor = 0;
            beeLastBucket = long.MinValue;
            ghostBlinkLastStage = -1;
            holeSettleTimer = 0f;
            hasHoleSettleAnchor = false;
            hasStillBeybladeAnchor = false;
            flipActive = false;
            joyTiltPitch = 0f;
            joyTiltRoll = 0f;
            currentGroundNormal = new V3(0f, 1f, 0f);
            walkSim.Reset();
        }

        V3 prevPose = pose;
        bool haveForcedYaw = false;
        float forcedYaw = 0f;
        bool copied = false;
        bool poseHandled = false;
        walkSimActive = false;
        weepingAngelFrozen = false;
        fullPose = hasCustomBodyRot || hasCustomLeftHand || hasCustomRightHand || hasCustomHeadRot;
        headRot = hasCustomHeadRot ? customHeadRot : RigMath.Identity;
        bodyRot = hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw);
        lHandPos = hasCustomLeftHand ? customLHandPos : DefaultLHandPos;
        lHandRot = hasCustomLeftHand ? customLHandRot : RigMath.Identity;
        rHandPos = hasCustomRightHand ? customRHandPos : DefaultRHandPos;
        rHandRot = hasCustomRightHand ? customRHandRot : RigMath.Identity;
        lastPoseNow = now;
        handPosition = 0;
        rideLeftGrabbable = false;
        rideRightGrabbable = false;
        copyUsingNewIK = false;
        targetBodyRot = RigMath.Identity;
        upperArm1 = 0;
        upperArm2 = 0;
        emoteWorldOffset = new V3(0f, 0f, 0f);
        emoteActive = false;
        travisUndergroundHidden = false;
        if (!zeroDelayMirrorActive) immediateMirrorSend = false;
        zeroDelayMirrorActive = false;

        int n = activeBots > 0 ? activeBots : Math.Max(1, s.botCount);
        bool useLobbyTarget = s.targetActor > 0 || !string.IsNullOrEmpty(s.targetName) || s.targetAuto;
        float copyDelay = ComputeCopyDelay(s, Slot, n);
        float anchorDelay = s.copyMovement ? copyDelay : 0f;

        RigPose targetPose = default;
        int resolvedActorNr = 0;
        bool hasTargetPose = useLobbyTarget &&
            LobbyTracker.TryResolveTarget(s.targetActor, s.targetName, s.targetAuto, now, anchorDelay, out targetPose, out resolvedActorNr);

        bool useLocalLivePose = s.poseValid &&
            s.localActorNr > 0 &&
            s.targetActor == s.localActorNr &&
            !s.copyMovement &&
            (Math.Abs(s.bodyPos.x) > 0.001f || Math.Abs(s.bodyPos.y) > 0.001f || Math.Abs(s.bodyPos.z) > 0.001f);

        V3 anchorPos = useLocalLivePose ? s.bodyPos : (hasTargetPose ? targetPose.BodyPos : p);
        V3 anchorFwd = useLocalLivePose ? s.forward : (hasTargetPose ? targetPose.Forward : s.forward);
        bool targetSwitched = hasTargetPose && (!lastHadTargetPose || resolvedActorNr != lastAnchorActor);
        float r = Math.Max(1f, s.radius);

        bool hasValidSlotPin = false;
        V3 slotPinPos = default;
        if (s.slotTargets != null && Slot < s.slotTargets.Length)
        {
            var t = s.slotTargets[Slot];
            if (!(t.x == 0 && t.y == 0 && t.z == 0) && !float.IsNaN(t.x) && float.IsFinite(t.x) && float.IsFinite(t.y) && float.IsFinite(t.z))
            {
                hasValidSlotPin = true;
                slotPinPos = t;
            }
        }
        bool newSlotPinArrived = hasValidSlotPin && (!hasLastSlotPin || BotPosePhysics.Distance(slotPinPos, lastSlotPin) > 0.02f);
        if (hasValidSlotPin)
        {
            lastSlotPin = slotPinPos;
            hasLastSlotPin = true;
        }
        else
        {
            hasLastSlotPin = false;
        }

        if ((lastTrackedMode >= 0 && s.mode != lastTrackedMode) ||
            (s.copyMovement && !lastTrackedCopyMovement) ||
            s.grab != 0 ||
            newSlotPinArrived)
        {
            hasManualPlacedPos = false;
            if (lastTrackedMode >= 0 && s.mode != lastTrackedMode)
            {
                walkSim.Reset();
                physicsActive = false;
                suspendedInAir = false;
                velocity = default;
                if (s.mode != 93)
                {
                    hasCustomBodyRot = false;
                    customBodyRot = RigMath.Identity;
                    hasCustomHeadRot = false;
                    customHeadRot = RigMath.Identity;
                    hasCustomLeftHand = false;
                    hasCustomRightHand = false;
                    customLHandPos = DefaultLHandPos;
                    customLHandRot = RigMath.Identity;
                    customRHandPos = DefaultRHandPos;
                    customRHandRot = RigMath.Identity;
                }
            }
        }
        lastTrackedMode = s.mode;
        lastTrackedCopyMovement = s.copyMovement;

        bool doTp = (s.tpSeq != lastTpSeq) || (s.slotTpSeq > 0 && s.slotTpSeq != lastSlotTpSeq);
        if (isBodyGrabbed)
        {
            bodyRot = customBodyRot;
            fullPose = true;
            hasPositioned = true;
            poseHandled = true;
        }
        else if (doTp)
        {
            lastTpSeq = s.tpSeq;
            if (s.slotTpSeq > 0) lastSlotTpSeq = s.slotTpSeq;
            hasManualPlacedPos = false;
            bool hasMenuBodyPos = Math.Abs(s.bodyPos.x) > 0.001f || Math.Abs(s.bodyPos.z) > 0.001f;
            pose = (useLobbyTarget && hasTargetPose)
                ? targetPose.BodyPos
                : (hasMenuBodyPos ? s.bodyPos : anchorPos);
            velocity = default;
            physicsActive = false;
            suspendedInAir = false;
            walkSim.Reset();
            pendingTeleport = true;
            teleportSendsRemaining = 3;
            hasPositioned = true;
            copied = true;
            poseHandled = true;
            forcedYaw = YawFrom(anchorFwd);
            haveForcedYaw = true;
        }
        else if (s.freezeBots || AdminFrozen)
        {
            hasPositioned = true;
            if (newSlotPinArrived)
            {
                float dx = slotPinPos.x - pose.x, dy = slotPinPos.y - pose.y, dz = slotPinPos.z - pose.z;
                pose = slotPinPos;
                velocity = default;
                physicsActive = false;
                suspendedInAir = false;
                if (dx * dx + dy * dy + dz * dz > 2.25f)
                    teleportSendsRemaining = 3;
            }
            else if (physicsActive || (s.gravityEnabled && suspendedInAir))
            {
                StepPhysics(s, dt);
            }
            bodyRot = hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw);
            fullPose = true;
            poseHandled = true;
        }
        else if (physicsActive || (s.gravityEnabled && suspendedInAir))
        {
            hasPositioned = true;
            StepPhysics(s, dt);
            bodyRot = hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw);
            fullPose = true;
            poseHandled = true;
        }
        else if (ragdollActive)
        {
            hasPositioned = true;
            bodyRot = hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw);
            fullPose = true;
            poseHandled = true;
        }
        else if (hasManualPlacedPos)
        {
            hasPositioned = true;
            float effFloorY = ResolvePhysicsFloorY(s);
            if (pose.y < effFloorY)
                pose.y = effFloorY;
            bodyRot = hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw);
            fullPose = true;
            poseHandled = true;
        }
        else if (s.rigRecMode == 2 && !isBodyGrabbed && !doTp && !emoteActive && RigClipRecorder.FrameCount > 0)
        {
            float recDelay = s.rigRecStagger ? ComputeCopyDelay(s, Slot, n) : 0f;
            V3 clipOrigin = RigClipRecorder.OriginPos;
            if (clipOrigin.x == 0f && clipOrigin.y == 0f && clipOrigin.z == 0f)
                clipOrigin = anchorPos;
            if (RigClipRecorder.TrySampleLoop(now, recDelay, clipOrigin, out RigPose recPose))
            {
                pose = recPose.BodyPos;
                bodyRot = recPose.BodyRot;
                headRot = recPose.HeadRot;
                lHandPos = recPose.LHandPos;
                lHandRot = recPose.LHandRot;
                rHandPos = recPose.RHandPos;
                rHandRot = recPose.RHandRot;
                handPosition = recPose.HandPosition;
                copyUsingNewIK = false;
                fullPose = true;
                copied = true;
                poseHandled = true;
            }
        }
        else if (s.copyMovement)
        {
            static bool VecChanged(V3 a, V3 b)
            {
                float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
                return (dx * dx + dy * dy + dz * dz) > 1e-8f;
            }
            static bool QuatChanged(Q4 a, Q4 b)
            {
                float dot = Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w);
                return dot < 0.99999f;
            }
            void ApplyLiveLocalMirror(bool zeroDelay)
            {
                pose = s.bodyPos;
                bodyRot = s.bodyRot;
                headRot = s.headRot;
                lHandPos = s.lHandPos;
                lHandRot = s.lHandRot;
                rHandPos = s.rHandPos;
                rHandRot = s.rHandRot;
                handPosition = hasTargetPose ? targetPose.HandPosition : 0;
                copyUsingNewIK = false;
                fullPose = true;
                copied = true;
                if (zeroDelay)
                {
                    zeroDelayMirrorActive = true;
                    if (VecChanged(pose, lastLocalMirrorPos) ||
                        VecChanged(lHandPos, lastLocalMirrorLPos) ||
                        VecChanged(rHandPos, lastLocalMirrorRPos) ||
                        QuatChanged(bodyRot, lastLocalMirrorBodyRot) ||
                        QuatChanged(headRot, lastLocalMirrorHeadRot))
                    {
                        lastLocalMirrorPos = pose;
                        lastLocalMirrorLPos = lHandPos;
                        lastLocalMirrorRPos = rHandPos;
                        lastLocalMirrorBodyRot = bodyRot;
                        lastLocalMirrorHeadRot = headRot;
                        immediateMirrorSend = true;
                    }
                }
            }
            void ApplyPoseStruct(in RigPose rp)
            {
                pose = rp.BodyPos;
                bodyRot = rp.BodyRot;
                headRot = rp.HeadRot;
                lHandPos = rp.LHandPos;
                lHandRot = rp.LHandRot;
                rHandPos = rp.RHandPos;
                rHandRot = rp.RHandRot;
                handPosition = rp.HandPosition;
                copyUsingNewIK = rp.UsingNewIK;
                targetBodyRot = rp.TargetBodyRot;
                upperArm1 = rp.UpperArm1;
                upperArm2 = rp.UpperArm2;
                fullPose = true;
                copied = true;
            }

            bool targetingSelf = s.poseValid &&
                (s.targetActor <= 0 || (s.localActorNr > 0 && s.targetActor == s.localActorNr)) &&
                !s.targetAuto &&
                string.IsNullOrEmpty(s.targetName);

            if (targetingSelf)
            {
                if (copyDelay <= 0.005f)
                {
                    ApplyLiveLocalMirror(zeroDelay: true);
                }
                else if (MotionHistory.SamplePoseAt(now, copyDelay, out var histPose))
                {
                    ApplyPoseStruct(in histPose);
                }
                else if (hasTargetPose)
                {
                    ApplyPoseStruct(in targetPose);
                }
                else
                {
                    ApplyLiveLocalMirror(zeroDelay: false);
                }
            }
            else
            {
                if (!hasTargetPose && useLobbyTarget && anchorDelay > 0.001f)
                {
                    hasTargetPose = LobbyTracker.TryResolveTarget(s.targetActor, s.targetName, s.targetAuto, now, 0f, out targetPose, out resolvedActorNr);
                }

                if (hasTargetPose)
                {
                    ApplyPoseStruct(in targetPose);
                    if (copyDelay <= 0.005f)
                    {
                        zeroDelayMirrorActive = true;
                        if (targetPose.Seq > 0 && targetPose.Seq != lastMirroredSeq)
                        {
                            lastMirroredSeq = targetPose.Seq;
                            immediateMirrorSend = true;
                        }
                    }
                }
                else if (s.targetAuto && s.poseValid)
                {
                    if (copyDelay <= 0.005f)
                        ApplyLiveLocalMirror(zeroDelay: true);
                    else if (MotionHistory.SamplePoseAt(now, copyDelay, out var histPose))
                        ApplyPoseStruct(in histPose);
                    else
                        ApplyLiveLocalMirror(zeroDelay: false);
                }
                else if (!useLobbyTarget && s.poseValid)
                {
                    if (copyDelay <= 0.005f)
                        ApplyLiveLocalMirror(zeroDelay: true);
                    else if (MotionHistory.SamplePoseAt(now, copyDelay, out var histPose))
                        ApplyPoseStruct(in histPose);
                    else
                        ApplyLiveLocalMirror(zeroDelay: false);
                }
                else
                {
                    // Hold position while waiting for remote target's first pose packet;
                    // never fall through into switch (s.mode).
                    poseHandled = true;
                    hasPositioned = true;
                }
            }
        }
        else if (s.copyMovementTrail)
        {
            float delay = Math.Max(0f, s.trailDelay * 0.1f) * (Slot + 1);
            if (MotionHistory.SampleAt(now, delay, out V3 hp, out V3 hf))
            {
                pose = hp;
                forcedYaw = YawFrom(hf);
                haveForcedYaw = true;
                copied = true;
            }
        }

        if (copied || poseHandled)
        {
            float dx = pose.x - prevPose.x, dy = pose.y - prevPose.y, dz = pose.z - prevPose.z;
            if (!hasPositioned || targetSwitched || dx * dx + dy * dy + dz * dz > 2.25f)
            {
                teleportSendsRemaining = 3;
                hasPositioned = true;
            }
        }
        else
        {
            if (s.slotTargets != null && Slot < s.slotTargets.Length && s.slotTargets[Slot].x == s.slotTargets[Slot].x)
            {
                var t = s.slotTargets[Slot];
                if (!(t.x == 0 && t.y == 0 && t.z == 0) && !float.IsNaN(t.x))
                {
                    float dx = t.x - pose.x, dy = t.y - pose.y, dz = t.z - pose.z;
                    pose = new V3(t.x, t.y, t.z);
                    velocity = default;
                    physicsActive = false;
                    suspendedInAir = false;
                    if (!hasPositioned || dx * dx + dy * dy + dz * dz > 2.25f)
                        teleportSendsRemaining = 3;
                    hasPositioned = true;
                }
            }
            else if (s.grab != 0)
            {
                V3 fwd = Norm(anchorFwd);
                V3 right = new V3(fwd.z, 0f, -fwd.x);
                float off = (Slot - (n - 1) / 2f) * 0.7f;
                pose = new V3(s.grabPos.x + right.x * off, s.grabPos.y, s.grabPos.z + right.z * off);
                teleportSendsRemaining = 2;
                hasPositioned = true;
            }
            else
            {
                switch (s.mode)
                {
                    case 2:
                        {
                            int orbIdx = orbitRank >= 0 ? orbitRank : Slot;
                            int orbCnt = orbitCount > 0 ? orbitCount : n;
                            V3 off = ComputeOrbitOffset(now, orbIdx, orbCnt, s.radius, s.orbitSpeed, s.orbitYOffset, s.orbitStyle);
                            V3 desired = new V3(anchorPos.x + off.x, anchorPos.y + off.y, anchorPos.z + off.z);
                            float effR = Math.Max(r, (float)Math.Sqrt(off.x * off.x + off.z * off.z) + 1.0f);
                            ApplySmoothedOrSnappedPose(desired, anchorPos, effR, dt, targetSwitched);
                        }
                        break;
                    case 1:
                        {
                            V3 fwd = Norm(anchorFwd);
                            V3 right = new V3(fwd.z, 0f, -fwd.x);
                            BotWalkSimulator.ComputeFrontFollowOffset(Slot, n, r, s.followSpacing, out float frontDist, out float spread);
                            bool hasSlotFloor = HasValidSlotFloor(s);
                            float followY = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float gSurf1) && !IsFlyingModeOrPose(s))
                                ? (gSurf1 + StandingRigHeight)
                                : (hasSlotFloor ? ResolveEffectiveFloorY(s) : anchorPos.y);
                            V3 desired = new V3(
                                anchorPos.x + fwd.x * frontDist + right.x * spread,
                                followY,
                                anchorPos.z + fwd.z * frontDist + right.z * spread);
                            ApplySmoothedOrSnappedPose(desired, anchorPos, Math.Max(frontDist + 0.5f, 1.8f), dt, targetSwitched);
                        }
                        break;
                    case 3:
                        {
                            V3 fwd = Norm(anchorFwd);
                            V3 right = new V3(fwd.z, 0f, -fwd.x);
                            BotWalkSimulator.ComputeFrontFollowOffset(Slot, n, r, s.followSpacing, out float stopDist, out float spread);
                            bool hasSlotFloor = HasValidSlotFloor(s);
                            float destY = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float gSurf3) && !IsFlyingModeOrPose(s))
                                ? (gSurf3 + StandingRigHeight)
                                : (hasSlotFloor ? ResolveEffectiveFloorY(s) : anchorPos.y);
                            V3 dest = new V3(
                                anchorPos.x + fwd.x * stopDist + right.x * spread,
                                destY,
                                anchorPos.z + fwd.z * stopDist + right.z * spread);
                            if (!hasPositioned)
                            {
                                double slotAng = Math.PI * 2.0 * Slot / n;
                                pose = new V3(anchorPos.x + (float)Math.Cos(slotAng) * r, dest.y, anchorPos.z + (float)Math.Sin(slotAng) * r);
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            float dx = dest.x - pose.x, dz = dest.z - pose.z;
                            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                            float smoothY = pose.y + (dest.y - pose.y) * (1f - (float)Math.Exp(-10.0 * Math.Clamp(dt, 0.001f, 0.1f)));
                            if (dist > 0.12f)
                            {
                                float step = Math.Min(dist, Math.Max(0.1f, s.walkSpeed) * dt);
                                pose = new V3(pose.x + dx / dist * step, smoothY, pose.z + dz / dist * step);
                            }
                            else
                            {
                                pose = new V3(pose.x, smoothY, pose.z);
                            }
                        }
                        break;
                    case 4:
                        {
                            V3 eyePos;
                            V3 lookDir;
                            if (useLocalLivePose)
                            {
                                Q4 sHeadWorld = RigMath.Normalize(RigMath.Mul(s.bodyRot, s.headRot));
                                eyePos = BotPosePhysics.LocalToWorldPos(s.bodyPos, s.bodyRot, new V3(0f, 0.22f, 0f));
                                lookDir = RigMath.Rotate(sHeadWorld, new V3(0f, 0f, 1f));
                            }
                            else if (hasTargetPose)
                            {
                                Q4 tHeadWorld = RigMath.Normalize(RigMath.Mul(targetPose.BodyRot, targetPose.HeadRot));
                                eyePos = BotPosePhysics.LocalToWorldPos(targetPose.BodyPos, targetPose.BodyRot, new V3(0f, 0.22f, 0f));
                                lookDir = RigMath.Rotate(tHeadWorld, new V3(0f, 0f, 1f));
                            }
                            else if (s.poseValid)
                            {
                                Q4 sHeadWorld = RigMath.Normalize(RigMath.Mul(s.bodyRot, s.headRot));
                                eyePos = BotPosePhysics.LocalToWorldPos(anchorPos, s.bodyRot, new V3(0f, 0.22f, 0f));
                                lookDir = RigMath.Rotate(sHeadWorld, new V3(0f, 0f, 1f));
                            }
                            else
                            {
                                eyePos = new V3(anchorPos.x, anchorPos.y + 0.22f, anchorPos.z);
                                lookDir = Norm(anchorFwd);
                            }
                            V3 desired = ComputeBlockVisionPos(eyePos, lookDir, Slot, n, -0.04f, 0.75f);
                            float dx = desired.x - pose.x, dy = desired.y - pose.y, dz = desired.z - pose.z;
                            pose = desired;
                            forcedYaw = YawFrom(new V3(-lookDir.x, 0f, -lookDir.z));
                            haveForcedYaw = true;
                            bodyRot = RigMath.FromYawDeg(forcedYaw);
                            lHandPos = new V3(-0.34f, 0.04f, 0.08f);
                            lHandRot = RigMath.Identity;
                            rHandPos = new V3(0.34f, 0.04f, 0.08f);
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                            if (!hasPositioned || targetSwitched || dx * dx + dy * dy + dz * dz > 5.0625f)
                            {
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                        }
                        break;
                    case 5:
                        {
                            if (targetSwitched) walkSim.Reset();
                            bool hasSlotFloor = HasValidSlotFloor(s);
                            float? liveFloor = hasSlotFloor ? ResolveEffectiveFloorY(s) : (float?)null;
                            float? liveSurf = TryResolveSurfaceY(s, out float surfY) ? surfY : (float?)null;
                            V3 gNorm = ResolveEffectiveGroundNormal(s);
                            walkSim.Step(
                                ref pose,
                                ref yaw,
                                anchorPos,
                                anchorFwd,
                                Slot,
                                n,
                                r,
                                Math.Max(1, s.walkSpeed),
                                0f,
                                dt,
                                out Q4 wBodyRot,
                                out Q4 wHeadRot,
                                out V3 wLPos,
                                out Q4 wLRot,
                                out V3 wRPos,
                                out Q4 wRRot,
                                out bool wSnapped,
                                inFront: true,
                                groundFloorY: liveFloor,
                                followSpacing: s.followSpacing,
                                groundNormal: gNorm,
                                groundSurfaceY: liveSurf);
                            if (!hasPositioned || targetSwitched || wSnapped)
                            {
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            bodyRot = wBodyRot;
                            headRot = wHeadRot;
                            lHandPos = wLPos;
                            lHandRot = wLRot;
                            rHandPos = wRPos;
                            rHandRot = wRRot;
                            copyUsingNewIK = false;
                            fullPose = true;
                            walkSimActive = true;
                        }
                        break;
                    case 6: // Shadow Clones: mirror full target pose side-by-side in a synchronized line
                        {
                            Q4 refBodyRot = hasTargetPose
                                ? targetPose.BodyRot
                                : (s.poseValid ? s.bodyRot : RigMath.FromYawDeg(YawFrom(anchorFwd)));
                            V3 cloneOff = ComputeShadowCloneOffset(refBodyRot, Slot);
                            float cloneY = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float gSurf6) && !IsFlyingModeOrPose(s))
                                ? (gSurf6 + StandingRigHeight)
                                : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : (anchorPos.y + cloneOff.y));
                            V3 desired = new V3(
                                anchorPos.x + cloneOff.x,
                                cloneY,
                                anchorPos.z + cloneOff.z);
                            float dx = desired.x - pose.x, dy = desired.y - pose.y, dz = desired.z - pose.z;
                            pose = desired;
                            if (hasTargetPose)
                            {
                                bodyRot = targetPose.BodyRot;
                                headRot = targetPose.HeadRot;
                                lHandPos = targetPose.LHandPos;
                                lHandRot = targetPose.LHandRot;
                                rHandPos = targetPose.RHandPos;
                                rHandRot = targetPose.RHandRot;
                                handPosition = targetPose.HandPosition;
                                copyUsingNewIK = targetPose.UsingNewIK;
                                targetBodyRot = targetPose.TargetBodyRot;
                                upperArm1 = targetPose.UpperArm1;
                                upperArm2 = targetPose.UpperArm2;
                                fullPose = true;
                                if (copyDelay <= 0.005f)
                                {
                                    zeroDelayMirrorActive = true;
                                    if (targetPose.Seq > 0 && targetPose.Seq != lastMirroredSeq)
                                    {
                                        lastMirroredSeq = targetPose.Seq;
                                        immediateMirrorSend = true;
                                    }
                                }
                            }
                            else if (s.poseValid)
                            {
                                bodyRot = s.bodyRot;
                                headRot = s.headRot;
                                lHandPos = s.lHandPos;
                                lHandRot = s.lHandRot;
                                rHandPos = s.rHandPos;
                                rHandRot = s.rHandRot;
                                fullPose = true;
                            }
                            if (!hasPositioned || targetSwitched || dx * dx + dy * dy + dz * dz > 2.25f)
                            {
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                        }
                        break;
                    case 7: // Weeping Angel: walk toward target when NOT looked at, freeze as statue when watched
                        {
                            if (!hasPositioned)
                            {
                                walkSim.Reset();
                                V3 fwd = Norm(anchorFwd);
                                V3 right = new V3(fwd.z, 0f, -fwd.x);
                                float spread = (Slot - (n - 1) / 2f) * 1.15f;
                                float dist0 = Math.Max(2.5f, r);
                                float waInitY = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sy7))
                                    ? (sy7 + StandingRigHeight)
                                    : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : anchorPos.y);
                                pose = new V3(
                                    anchorPos.x - fwd.x * dist0 + right.x * spread,
                                    waInitY,
                                    anchorPos.z - fwd.z * dist0 + right.z * spread);
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            else if (targetSwitched)
                            {
                                walkSim.Reset();
                            }

                            bool watched = useLocalLivePose
                                ? IsTargetLookingAtBot(s.bodyPos, s.bodyRot, s.headRot, pose)
                                : (hasTargetPose
                                    ? IsTargetLookingAtBot(targetPose.BodyPos, targetPose.BodyRot, targetPose.HeadRot, pose)
                                    : (s.poseValid
                                        ? IsTargetLookingAtBot(anchorPos, s.bodyRot, s.headRot, pose)
                                        : IsTargetLookingAtBot(anchorPos, RigMath.FromYawDeg(YawFrom(anchorFwd)), RigMath.Identity, pose)));

                            weepingAngelFrozen = watched;
                            if (watched)
                            {
                                walkSim.Reset();
                                lHandPos = new V3(-0.22f, 0.08f, 0.42f);
                                lHandRot = RigMath.Identity;
                                rHandPos = new V3(0.22f, 0.08f, 0.42f);
                                rHandRot = RigMath.Identity;
                                fullPose = true;
                            }
                            else
                            {
                                //  ChaseWeepingAngelPrey: move grounded toward prey with menacing outstretched arms.
                                bool hasSlotFloor = HasValidSlotFloor(s);
                                float? liveFloor = hasSlotFloor ? ResolveEffectiveFloorY(s) : (float?)null;
                                float? liveSurf = TryResolveSurfaceY(s, out float surfY) ? surfY : (float?)null;
                                V3 gNorm = ResolveEffectiveGroundNormal(s);
                                walkSim.Step(
                                    ref pose,
                                    ref yaw,
                                    anchorPos,
                                    anchorFwd,
                                    Slot,
                                    n,
                                    Math.Max(0.85f, r * 0.4f),
                                    Math.Max(3, s.walkSpeed),
                                    0f,
                                    dt,
                                    out Q4 wBodyRot,
                                    out Q4 _,
                                    out V3 _,
                                    out Q4 _,
                                    out V3 _,
                                    out Q4 _,
                                    out bool wSnapped,
                                    inFront: false,
                                    groundFloorY: liveFloor,
                                    groundNormal: gNorm,
                                    groundSurfaceY: liveSurf,
                                    immediateStart: true,
                                    customFollowDist: 0.60f);
                                if (wSnapped) teleportSendsRemaining = 3;
                                bodyRot = wBodyRot;
                                headRot = RigMath.Identity;
                                lHandPos = new V3(-0.30f, 0.20f, 0.50f);
                                lHandRot = RigMath.Identity;
                                rHandPos = new V3(0.30f, 0.20f, 0.50f);
                                rHandRot = RigMath.Identity;
                                copyUsingNewIK = false;
                                fullPose = true;
                                walkSimActive = true;
                            }
                        }
                        break;
                    case 8: // Piggyback / Gorilla Totem Stack on target's head
                        {
                            V3 desired = ComputePiggybackPos(anchorPos, Slot, 0f);
                            float dx = desired.x - pose.x, dy = desired.y - pose.y, dz = desired.z - pose.z;
                            pose = desired;
                            if (!hasPositioned || targetSwitched || dx * dx + dy * dy + dz * dz > 2.25f)
                            {
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            forcedYaw = YawFrom(anchorFwd);
                            haveForcedYaw = true;
                            lHandPos = new V3(-0.22f, -0.22f, 0.22f);
                            lHandRot = RigMath.Identity;
                            rHandPos = new V3(0.22f, -0.22f, 0.22f);
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                        }
                        break;
                    case 9: // BEES: 0=ii's Stupid Bees (TP), 1=Ghost BEES (4-Phase Flight), 2=Hybrid (TP + Hover Buzz)
                        {
                            int beeStyle = Math.Clamp(s.beeStyle, 0, 2);
                            if (beeStyle == 1)
                            {
                                float spdMul = Math.Clamp(s.orbitSpeed, 1, 20) / 5.0f;
                                bool switchedPlayer = false;
                                if (now >= nextBeeSwitchTime || beeTargetActor <= 0)
                                {
                                    nextBeeSwitchTime = now + Math.Clamp(2.2 / Math.Max(0.45f, spdMul), 0.70, 2.8);
                                    int excl = s.beeIncludeMe ? -1 : s.localActorNr;
                                    var candidates = LobbyTracker.GetActiveActors(excl);
                                    if (candidates.Count > 0)
                                    {
                                        if (candidates.Count > 1 && beeTargetActor > 0)
                                        {
                                            var filtered = new List<int>(candidates.Count);
                                            for (int ci = 0; ci < candidates.Count; ci++)
                                                if (candidates[ci] != beeTargetActor) filtered.Add(candidates[ci]);
                                            if (filtered.Count > 0) candidates = filtered;
                                        }
                                        int chosenActor = candidates[rng.Next(candidates.Count)];
                                        switchedPlayer = chosenActor != beeTargetActor;
                                        beeTargetActor = chosenActor;
                                    }
                                    else if (s.beeIncludeMe && LobbyTracker.TryGetRandomPlayer(rng, out _, out int chosenAny, beeTargetActor))
                                    {
                                        switchedPlayer = chosenAny != beeTargetActor;
                                        beeTargetActor = chosenAny;
                                    }
                                }

                                V3 swarmAnchor = anchorPos;
                                V3 swarmFwd = Norm(anchorFwd);
                                V3 curLHand = default, curRHand = default;
                                bool haveTargetHands = false;

                                if (useLocalLivePose && s.vrHandsValid)
                                {
                                    curLHand = s.vrLHandPos;
                                    curRHand = s.vrRHandPos;
                                    haveTargetHands = true;
                                }
                                else if (beeTargetActor > 0 && LobbyTracker.TryResolveTarget(beeTargetActor, null, false, now, 0f, out var beePose, out _))
                                {
                                    swarmAnchor = beePose.BodyPos;
                                    swarmFwd = Norm(beePose.Forward);
                                    curLHand = new V3(beePose.BodyPos.x + beePose.LHandPos.x, beePose.BodyPos.y + beePose.LHandPos.y, beePose.BodyPos.z + beePose.LHandPos.z);
                                    curRHand = new V3(beePose.BodyPos.x + beePose.RHandPos.x, beePose.BodyPos.y + beePose.RHandPos.y, beePose.BodyPos.z + beePose.RHandPos.z);
                                    haveTargetHands = true;
                                }
                                else if (hasTargetPose)
                                {
                                    curLHand = new V3(targetPose.BodyPos.x + targetPose.LHandPos.x, targetPose.BodyPos.y + targetPose.LHandPos.y, targetPose.BodyPos.z + targetPose.LHandPos.z);
                                    curRHand = new V3(targetPose.BodyPos.x + targetPose.RHandPos.x, targetPose.BodyPos.y + targetPose.RHandPos.y, targetPose.BodyPos.z + targetPose.RHandPos.z);
                                    haveTargetHands = true;
                                }

                                // Swat-scatter detection: fast hand swing within 0.95m scatters the bee outward for 1.1s
                                if (haveTargetHands && hasPrevTargetHands && dt > 0.001f)
                                {
                                    V3 vL = new V3((curLHand.x - prevTargetLHand.x) / dt, (curLHand.y - prevTargetLHand.y) / dt, (curLHand.z - prevTargetLHand.z) / dt);
                                    V3 vR = new V3((curRHand.x - prevTargetRHand.x) / dt, (curRHand.y - prevTargetRHand.y) / dt, (curRHand.z - prevTargetRHand.z) / dt);
                                    float spdL = (float)Math.Sqrt(vL.x * vL.x + vL.y * vL.y + vL.z * vL.z);
                                    float spdR = (float)Math.Sqrt(vR.x * vR.x + vR.y * vR.y + vR.z * vR.z);
                                    float dL = BotPosePhysics.Distance(pose, curLHand);
                                    float dR = BotPosePhysics.Distance(pose, curRHand);
                                    bool swatL = dL <= 0.95f && spdL >= 2.2f;
                                    bool swatR = dR <= 0.95f && spdR >= 2.2f;
                                    if (swatL || swatR)
                                    {
                                        V3 handPos = (swatL && (!swatR || dL <= dR)) ? curLHand : curRHand;
                                        V3 away = new V3(pose.x - handPos.x, pose.y - handPos.y + 0.35f, pose.z - handPos.z);
                                        float am = (float)Math.Sqrt(away.x * away.x + away.y * away.y + away.z * away.z);
                                        if (am < 0.05f) { away = new V3(swarmFwd.x, 0.4f, swarmFwd.z); am = 1f; }
                                        float burst = Math.Clamp(Math.Max(spdL, spdR) * 1.15f, 3.8f, 7.5f);
                                        beeScatterVel = new V3((away.x / am) * burst, (away.y / am) * burst, (away.z / am) * burst);
                                        beeScatterUntil = now + 1.1;
                                    }
                                }
                                if (haveTargetHands)
                                {
                                    prevTargetLHand = curLHand;
                                    prevTargetRHand = curRHand;
                                    hasPrevTargetHands = true;
                                }

                                V3 desired;
                                Q4 beeBodyRot;
                                Q4 beeHeadRot;
                                V3 beeLHand, beeRHand;
                                Q4 beeLRot, beeRRot;
                                int beeHandPos;
                                if (now < beeScatterUntil)
                                {
                                    float drag = (float)Math.Exp(-2.2 * Math.Max(0.001f, dt));
                                    beeScatterVel = new V3(beeScatterVel.x * drag, beeScatterVel.y * drag, beeScatterVel.z * drag);
                                    desired = new V3(pose.x + beeScatterVel.x * dt, pose.y + beeScatterVel.y * dt, pose.z + beeScatterVel.z * dt);
                                    float sYaw = YawFrom(beeScatterVel);
                                    float buzz = MathF.Sin((float)(now * 38.0 + Slot * 2.1)) * 0.06f;
                                    beeBodyRot = RigMath.FromUnityEulerDeg(64f, sYaw, MathF.Sin((float)(now * 14.0 + Slot)) * 18f);
                                    beeHeadRot = RigMath.FromUnityEulerDeg(-42f, 0f, 0f);
                                    beeLHand = new V3(-0.16f, 0.56f + buzz, -0.84f);
                                    beeRHand = new V3(0.16f, 0.56f - buzz, -0.84f);
                                    beeLRot = RigMath.FromUnityEulerDeg(-75f, 0f, -12f);
                                    beeRRot = RigMath.FromUnityEulerDeg(-75f, 0f, 12f);
                                    beeHandPos = 0;
                                }
                                else
                                {
                                    ComputeGhostBeesPoseForTest(
                                        swarmAnchor, swarmFwd, spdMul, Slot, n, now,
                                        out desired, out beeBodyRot, out beeHeadRot,
                                        out beeLHand, out beeRHand, out beeLRot, out beeRRot,
                                        out beeHandPos, out _);
                                }

                                float dx = desired.x - pose.x, dy = desired.y - pose.y, dz = desired.z - pose.z;
                                float alpha = now < beeScatterUntil ? 1f : (1f - (float)Math.Exp(-10.0 * Math.Max(0.001f, dt)));
                                pose = new V3(pose.x + dx * alpha, pose.y + dy * alpha, pose.z + dz * alpha);
                                if (!hasPositioned || switchedPlayer || targetSwitched || dx * dx + dy * dy + dz * dz > 9.0f)
                                {
                                    pose = desired;
                                    teleportSendsRemaining = 3;
                                    hasPositioned = true;
                                }
                                bodyRot = beeBodyRot;
                                headRot = beeHeadRot;
                                lHandPos = beeLHand;
                                rHandPos = beeRHand;
                                lHandRot = beeLRot;
                                rHandRot = beeRRot;
                                handPosition = beeHandPos;
                                yaw = YawFrom(new V3(swarmAnchor.x - pose.x, 0f, swarmAnchor.z - pose.z));
                                fullPose = true;
                                copyUsingNewIK = false;
                            }
                            else
                            {
                                // ii's Stupid Menu Bees (0=exact TP snap, 2=hybrid TP + hover buzz)
                                float tpDelay = Math.Clamp(s.beeTeleportDelay > 0.05f ? s.beeTeleportDelay : 0.777f, 0.10f, 10.0f);
                                float tpHeight = Math.Clamp(float.IsFinite(s.beeTeleportHeight) ? s.beeTeleportHeight : 1.0f, -0.5f, 4.0f);
                                bool switchedPlayer = false;
                                int excl = s.beeIncludeMe ? -1 : s.localActorNr;

                                if (s.beeSyncAll)
                                {
                                    long bucket = (long)Math.Floor(Math.Max(0.0, now) / tpDelay);
                                    if (bucket != beeLastBucket || beeTargetActor <= 0)
                                    {
                                        beeLastBucket = bucket;
                                        var candidates = LobbyTracker.GetActiveActors(excl);
                                        if (candidates.Count > 0)
                                        {
                                            int idx = (int)(Math.Abs(bucket * 2654435761L) % candidates.Count);
                                            int chosen = candidates[idx];
                                            switchedPlayer = chosen != beeTargetActor || !hasPositioned;
                                            beeTargetActor = chosen;
                                        }
                                        else
                                        {
                                            beeTargetActor = 0;
                                            switchedPlayer = true;
                                        }
                                    }
                                }
                                else if (now >= nextBeeSwitchTime || beeTargetActor <= 0)
                                {
                                    double stagger = !hasPositioned ? (Slot % Math.Max(1, n)) * (tpDelay / Math.Max(1, n)) : 0.0;
                                    nextBeeSwitchTime = now + tpDelay + stagger;
                                    var candidates = LobbyTracker.GetActiveActors(excl);
                                    if (candidates.Count > 0)
                                    {
                                        if (candidates.Count > 1 && beeTargetActor > 0)
                                        {
                                            var filtered = new List<int>(candidates.Count);
                                            for (int ci = 0; ci < candidates.Count; ci++)
                                                if (candidates[ci] != beeTargetActor) filtered.Add(candidates[ci]);
                                            if (filtered.Count > 0) candidates = filtered;
                                        }
                                        int chosen = candidates[rng.Next(candidates.Count)];
                                        switchedPlayer = chosen != beeTargetActor || !hasPositioned;
                                        beeTargetActor = chosen;
                                    }
                                    else
                                    {
                                        beeTargetActor = 0;
                                        switchedPlayer = true;
                                    }
                                }

                                V3 tPos = anchorPos;
                                V3 tFwd = Norm(anchorFwd);
                                if (beeTargetActor > 0 && LobbyTracker.TryResolveTarget(beeTargetActor, null, false, now, 0f, out var bPose, out _))
                                {
                                    tPos = bPose.BodyPos;
                                    tFwd = Norm(bPose.Forward);
                                }

                                ComputeIiBeesPoseForTest(
                                    tPos, tFwd, tpHeight, beeStyle == 2, s.beeSyncAll, Slot, n, now,
                                    out V3 desired, out Q4 beeBodyRot, out Q4 beeHeadRot,
                                    out V3 beeLHand, out V3 beeRHand, out float beeYaw);

                                pose = desired;
                                if (!hasPositioned || switchedPlayer || targetSwitched)
                                {
                                    teleportSendsRemaining = 3;
                                    hasPositioned = true;
                                }
                                bodyRot = beeBodyRot;
                                headRot = beeHeadRot;
                                lHandPos = beeLHand;
                                rHandPos = beeRHand;
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                                handPosition = 0;
                                yaw = beeYaw;
                                fullPose = true;
                                copyUsingNewIK = false;
                            }
                        }
                        break;
                    case 10: // Jumpscare Face-Pop: snap 0.42m in front of target face staring back with raised arms
                        {
                            V3 lookDir = useLocalLivePose
                                ? RigMath.Rotate(RigMath.Normalize(RigMath.Mul(s.bodyRot, s.headRot)), new V3(0f, 0f, 1f))
                                : (hasTargetPose
                                    ? RigMath.Rotate(RigMath.Normalize(RigMath.Mul(targetPose.BodyRot, targetPose.HeadRot)), new V3(0f, 0f, 1f))
                                    : Norm(anchorFwd));
                            V3 desired = ComputeJumpscarePos(anchorPos, lookDir, Slot, n, 0f);
                            float dx = desired.x - pose.x, dy = desired.y - pose.y, dz = desired.z - pose.z;
                            pose = desired;
                            if (!hasPositioned || targetSwitched || dx * dx + dy * dy + dz * dz > 1.0f)
                            {
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            forcedYaw = YawFrom(new V3(-lookDir.x, 0f, -lookDir.z));
                            haveForcedYaw = true;
                            lHandPos = new V3(-0.42f, 1.05f, 0.48f);
                            lHandRot = RigMath.Identity;
                            rHandPos = new V3(0.42f, 1.05f, 0.48f);
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                        }
                        break;
                    case 11: // Joystick Fly Control: steer & fly bots in 3D via VR thumbsticks
                        {
                            if (!hasPositioned)
                            {
                                V3 right0 = new(Norm(anchorFwd).z, 0f, -Norm(anchorFwd).x);
                                float spread0 = (Slot - (n - 1) / 2f) * 0.9f;
                                pose = new V3(anchorPos.x + right0.x * spread0, anchorPos.y, anchorPos.z + right0.z * spread0);
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            float mx = Math.Abs(s.joyMoveX) > 0.12f ? Math.Clamp(s.joyMoveX, -1f, 1f) : 0f;
                            float my = Math.Abs(s.joyMoveY) > 0.12f ? Math.Clamp(s.joyMoveY, -1f, 1f) : 0f;
                            float mud = Math.Abs(s.joyUpDown) > 0.12f ? Math.Clamp(s.joyUpDown, -1f, 1f) : 0f;

                            double yawRad = s.joyYawDeg * Math.PI / 180.0;
                            V3 jFwd = new((float)Math.Sin(yawRad), 0f, (float)Math.Cos(yawRad));
                            V3 jRight = new(jFwd.z, 0f, -jFwd.x);
                            float flySpeed = Math.Max(2f, s.walkSpeed) * 1.35f;
                            float stepDt = Math.Clamp(dt, 0.001f, 0.1f);

                            float vx = jRight.x * mx + jFwd.x * my;
                            float vz = jRight.z * mx + jFwd.z * my;
                            float effFloorY = ResolveEffectiveFloorY(s);
                            float nx = Math.Clamp(pose.x + vx * flySpeed * stepDt, -900f, 900f);
                            float ny = Math.Clamp(Math.Max(effFloorY, pose.y + mud * flySpeed * stepDt), -900f, 900f);
                            float nz = Math.Clamp(pose.z + vz * flySpeed * stepDt, -900f, 900f);
                            pose = new V3(nx, ny, nz);

                            float hMag = (float)Math.Sqrt(vx * vx + vz * vz);
                            if (hMag > 0.05f)
                            {
                                float wantYaw = (float)(Math.Atan2(vx, vz) * 180.0 / Math.PI);
                                float deltaYaw = wantYaw - yaw;
                                while (deltaYaw > 180f) deltaYaw -= 360f;
                                while (deltaYaw < -180f) deltaYaw += 360f;
                                yaw += deltaYaw * (1f - (float)Math.Exp(-10.0 * stepDt));
                                bodyRot = RigMath.FromUnityEulerDeg(18f * Math.Clamp(hMag, 0f, 1f), yaw, -14f * mx);
                                lHandPos = new V3(-0.34f, -0.18f, -0.22f);
                                lHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, 12f);
                                rHandPos = new V3(0.34f, -0.18f, -0.22f);
                                rHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, -12f);
                            }
                            else
                            {
                                bodyRot = RigMath.FromYawDeg(yaw);
                                lHandPos = DefaultLHandPos;
                                lHandRot = RigMath.Identity;
                                rHandPos = DefaultRHandPos;
                                rHandRot = RigMath.Identity;
                            }
                            fullPose = true;
                        }
                        break;
                    case 12: // Joystick WalkSim Control: knuckle-walk bots smoothly with thumbstick
                        {
                            if (!hasPositioned)
                            {
                                V3 right0 = new(Norm(anchorFwd).z, 0f, -Norm(anchorFwd).x);
                                float spread0 = (Slot - (n - 1) / 2f) * 0.9f;
                                float ws12Y = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sy12))
                                    ? (sy12 + StandingRigHeight)
                                    : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : anchorPos.y);
                                pose = new V3(anchorPos.x + right0.x * spread0, ws12Y, anchorPos.z + right0.z * spread0);
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            float mx = Math.Abs(s.joyMoveX) > 0.12f ? Math.Clamp(s.joyMoveX, -1f, 1f) : 0f;
                            float my = Math.Abs(s.joyMoveY) > 0.12f ? Math.Clamp(s.joyMoveY, -1f, 1f) : 0f;
                            double yawRad = s.joyYawDeg * Math.PI / 180.0;
                            V3 jFwd = new((float)Math.Sin(yawRad), 0f, (float)Math.Cos(yawRad));
                            V3 jRight = new(jFwd.z, 0f, -jFwd.x);
                            V3 dir = new(jRight.x * mx + jFwd.x * my, 0f, jRight.z * mx + jFwd.z * my);
                            float mag = Math.Clamp((float)Math.Sqrt(dir.x * dir.x + dir.z * dir.z), 0f, 1f);
                            V3 moveDir = mag > 0.05f ? new V3(dir.x / mag, 0f, dir.z / mag) : default;
                            bool hasSlotFloor = HasValidSlotFloor(s);
                            float walkFloorY = hasSlotFloor ? ResolveEffectiveFloorY(s) : anchorPos.y;
                            float? walkSurfY = TryResolveSurfaceY(s, out float jSurfY) ? jSurfY : (float?)null;
                            V3 gNorm = ResolveEffectiveGroundNormal(s);

                            walkSim.StepManualDirection(
                                ref pose, ref yaw, moveDir, mag, walkFloorY, Math.Max(2, s.walkSpeed), dt,
                                out Q4 wBodyRot, out Q4 wHeadRot,
                                out V3 wLPos, out Q4 wLRot, out V3 wRPos, out Q4 wRRot,
                                groundNormal: gNorm, groundSurfaceY: walkSurfY);
                            bodyRot = wBodyRot;
                            headRot = wHeadRot;
                            lHandPos = wLPos;
                            lHandRot = wLRot;
                            rHandPos = wRPos;
                            rHandRot = wRRot;
                            copyUsingNewIK = false;
                            fullPose = true;
                            walkSimActive = true;
                        }
                        break;
                    case 13: // WalkSim Flee / Walk Away: turn away from target & knuckle-walk away
                        {
                            if (!hasPositioned)
                            {
                                V3 fwd0 = Norm(anchorFwd);
                                V3 right0 = new(fwd0.z, 0f, -fwd0.x);
                                float spread0 = (Slot - (n - 1) / 2f) * 0.9f;
                                float ws13Y = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sy13))
                                    ? (sy13 + StandingRigHeight)
                                    : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : anchorPos.y);
                                pose = new V3(
                                    anchorPos.x + fwd0.x * 1.4f + right0.x * spread0,
                                    ws13Y,
                                    anchorPos.z + fwd0.z * 1.4f + right0.z * spread0);
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            float ax = pose.x - anchorPos.x;
                            float az = pose.z - anchorPos.z;
                            float aLen = (float)Math.Sqrt(ax * ax + az * az);
                            V3 awayDir;
                            if (aLen >= 0.15f)
                            {
                                awayDir = new V3(ax / aLen, 0f, az / aLen);
                            }
                            else
                            {
                                V3 baseFwd = Norm(anchorFwd);
                                float fanDeg = (Slot - (n - 1) / 2f) * 20f;
                                awayDir = RigMath.Rotate(RigMath.FromYawDeg(fanDeg), baseFwd);
                            }
                            bool hasSlotFloor = HasValidSlotFloor(s);
                            float walkFloorY = hasSlotFloor ? ResolveEffectiveFloorY(s) : anchorPos.y;
                            float? walkSurfY = TryResolveSurfaceY(s, out float fSurfY) ? fSurfY : (float?)null;
                            V3 gNorm = ResolveEffectiveGroundNormal(s);

                            walkSim.StepManualDirection(
                                ref pose, ref yaw, awayDir, 1.0f, walkFloorY, Math.Max(3, s.walkSpeed), dt,
                                out Q4 wBodyRot, out Q4 wHeadRot,
                                out V3 wLPos, out Q4 wLRot, out V3 wRPos, out Q4 wRRot,
                                groundNormal: gNorm, groundSurfaceY: walkSurfY);
                            bodyRot = wBodyRot;
                            headRot = wHeadRot;
                            lHandPos = wLPos;
                            lHandRot = wLRot;
                            rHandPos = wRPos;
                            rHandRot = wRRot;
                            copyUsingNewIK = false;
                            fullPose = true;
                            walkSimActive = true;
                        }
                        break;
                    case >= 14 and <= 29:
                    case >= 31 and <= 44:
                    case >= 47 and <= 70:
                    case >= 71 and <= 100:
                    case 120:
                    case 123:
                    case 124:
                        if (formationPose.HasValue && formationPose.Value.Valid)
                        {
                            var fp = formationPose.Value;
                            float dx = fp.Pos.x - pose.x, dy = fp.Pos.y - pose.y, dz = fp.Pos.z - pose.z;
                            if ((s.mode == 120 && fp.IsLowerLimbRole) || IsLockstepBipedalMode(s.mode))
                            {
                                bool legMoved = (dx * dx + dy * dy + dz * dz) > 1e-6f
                                    || Math.Abs(fp.BodyRot.x - bodyRot.x) + Math.Abs(fp.BodyRot.y - bodyRot.y) + Math.Abs(fp.BodyRot.z - bodyRot.z) + Math.Abs(fp.BodyRot.w - bodyRot.w) > 1e-4f
                                    || Math.Abs(fp.HeadRot.x - headRot.x) + Math.Abs(fp.HeadRot.y - headRot.y) + Math.Abs(fp.HeadRot.z - headRot.z) + Math.Abs(fp.HeadRot.w - headRot.w) > 1e-4f
                                    || Math.Abs(fp.LHandPos.x - lHandPos.x) + Math.Abs(fp.LHandPos.y - lHandPos.y) + Math.Abs(fp.LHandPos.z - lHandPos.z) > 1e-3f
                                    || Math.Abs(fp.RHandPos.x - rHandPos.x) + Math.Abs(fp.RHandPos.y - rHandPos.y) + Math.Abs(fp.RHandPos.z - rHandPos.z) > 1e-3f
                                    || fp.HandPosition != handPosition;
                                zeroDelayMirrorActive = true;
                                if (legMoved)
                                    immediateMirrorSend = true;
                            }
                            if ((s.mode == 120 && fp.IsLowerLimbRole) || IsLockstepBipedalMode(s.mode))
                            {
                                if (!hasPositioned || targetSwitched || dx * dx + dy * dy + dz * dz > 16.0f || fp.ForceTeleport)
                                {
                                    teleportSendsRemaining = (fp.ForceTeleport || dy * dy > 100.0f) ? 3 : 1;
                                    hasPositioned = true;
                                }
                            }
                            else if (!hasPositioned || targetSwitched || dx * dx + dy * dy + dz * dz > 2.25f)
                            {
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            pose = fp.Pos;
                            bodyRot = fp.BodyRot;
                            headRot = fp.HeadRot;
                            lHandPos = fp.LHandPos;
                            lHandRot = fp.LHandRot;
                            rHandPos = fp.RHandPos;
                            rHandRot = fp.RHandRot;
                            handPosition = fp.HandPosition;
                            rideLeftGrabbable = fp.RideLeftGrabbable;
                            rideRightGrabbable = fp.RideRightGrabbable;
                            forcedYaw = fp.Yaw;
                            haveForcedYaw = true;
                            if (fp.UseForwardKneeIK)
                            {
                                copyUsingNewIK = true;
                                targetBodyRot = fp.TargetBodyRot;
                                localLeftElbowDir = fp.LeftElbowDir;
                                localRightElbowDir = fp.RightElbowDir;
                                upperArm1 = PackRelativePos16(fp.LeftElbowDir);
                                upperArm2 = PackRelativePos16(fp.RightElbowDir);
                            }
                            else
                            {
                                copyUsingNewIK = false;
                                localLeftElbowDir = default;
                                localRightElbowDir = default;
                            }
                            if (s.mode == 120 && fp.IsLowerLimbRole && fp.UseNativeHoldWeld && fp.NativeHoldViewId > 0)
                            {
                                activeRopeId = fp.NativeHoldViewId;
                                activeRopeBone = 0;
                                activeRopeIsLeft = false;
                                activeRopeIsBody = true;
                                activeRopeIsPhotonView = true;
                                activeRopeOffset = fp.NativeHoldOffset;
                            }
                            else if (s.mode == 120)
                            {
                                activeRopeId = -1;
                                activeRopeIsBody = false;
                                activeRopeIsPhotonView = false;
                            }
                            fullPose = true;
                        }
                        break;
                    case 30: // AI Roam & Talk: WalkSim autonomous pathfinding + live Male TTS conversation
                        {
                            if (!hasPositioned)
                            {
                                V3 right0 = new(Norm(anchorFwd).z, 0f, -Norm(anchorFwd).x);
                                float spread0 = (Slot - (n - 1) / 2f) * 1.1f;
                                float ai30Y = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sy30))
                                    ? (sy30 + StandingRigHeight)
                                    : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : anchorPos.y);
                                pose = new V3(anchorPos.x + right0.x * spread0, ai30Y, anchorPos.z + right0.z * spread0);
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }

                            bool hasSlotFloor = HasValidSlotFloor(s);
                            float walkFloorY = hasSlotFloor ? ResolveEffectiveFloorY(s) : anchorPos.y;
                            float? walkSurfY = TryResolveSurfaceY(s, out float aiSurfY) ? aiSurfY : (float?)null;
                            V3 gNorm = ResolveEffectiveGroundNormal(s);

                            if (AiBotBrain.IsSpeaking || MicPipeline.IsSlotTtsPlaying(Slot))
                            {
                                // Pause roaming, turn toward the player who asked, and draw 3D hand shape + nod synced with TTS level.
                                V3 speakTarget = anchorPos;
                                if (AiBotBrain.LastSpeakerActor > 0 &&
                                    LobbyTracker.TryResolveTarget(AiBotBrain.LastSpeakerActor, null, false, now, 0f, out RigPose spPose, out _))
                                {
                                    speakTarget = spPose.BodyPos;
                                }
                                float tx = speakTarget.x - pose.x;
                                float tz = speakTarget.z - pose.z;
                                if (tx * tx + tz * tz > 0.04f)
                                    yaw = (float)(Math.Atan2(tx, tz) * 180.0 / Math.PI);

                                walkSim.StepManualDirection(
                                    ref pose, ref yaw, default, 0f, walkFloorY, Math.Max(2, s.walkSpeed), dt,
                                    out Q4 wBodyRot, out Q4 wHeadRot,
                                    out _, out _, out _, out _,
                                    groundNormal: gNorm, groundSurfaceY: walkSurfY);

                                float talkLvl = Math.Clamp(MicPipeline.PuppetSplitAudioMode && Slot == 0 ? MicPipeline.PuppetMicLevel : Math.Max(MicPipeline.CurrentLevel, MicPipeline.GetSlotLevel(Slot)), 0.10f, 1.35f);
                                aiTalkPhase += dt * (4.2f + talkLvl * 2.2f);
                                float nodRad = (float)Math.Sin(aiTalkPhase * 1.4f) * (0.10f + 0.12f * talkLvl);
                                int shapeId = AiBotBrain.GetEffectiveSpeakingShape(Slot, s.aiHandShapeMode);

                                bodyRot = wBodyRot;
                                headRot = RigMath.Mul(wHeadRot, RigMath.FromAxisAngleX(nodRad));
                                BotPosePhysics.ComputeSpeakingHandShape(shapeId, aiTalkPhase, talkLvl, out lHandPos, out lHandRot, out rHandPos, out rHandRot);
                                copyUsingNewIK = false;
                                fullPose = true;
                                walkSimActive = true;
                            }
                            else
                            {
                                V3 moveDir = default;
                                float throttle = 0f;
                                bool usedUnityNav = false;

                                if (s.slotNavDir != null && Slot >= 0 && Slot < s.slotNavDir.Length)
                                {
                                    V3 nav = s.slotNavDir[Slot];
                                    float lenSq = nav.x * nav.x + nav.z * nav.z;
                                    if (!float.IsNaN(nav.x) && !float.IsNaN(nav.z) && lenSq > 0.0025f && nav.y > 0.02f)
                                    {
                                        float inv = 1f / (float)Math.Sqrt(lenSq);
                                        moveDir = new V3(nav.x * inv, 0f, nav.z * inv);
                                        throttle = Math.Clamp(nav.y, 0f, 1f);
                                        usedUnityNav = true;
                                    }
                                }

                                if (!usedUnityNav)
                                {
                                    // Headless / standalone fallback patrol so AI walks smoothly around anchor even without Unity A*.
                                    float gx = aiPatrolGoal.x - pose.x;
                                    float gz = aiPatrolGoal.z - pose.z;
                                    if (!hasAiPatrolGoal || now >= aiNextGoalAt || (gx * gx + gz * gz) < 0.75f)
                                    {
                                        double ang = now * 0.65 + Slot * 2.094 + Math.Sin(now * 0.27 + Slot) * 1.1;
                                        float rad = 3.2f + (Slot % 3) * 1.2f;
                                        aiPatrolGoal = new V3(anchorPos.x + (float)Math.Cos(ang) * rad, walkFloorY, anchorPos.z + (float)Math.Sin(ang) * rad);
                                        hasAiPatrolGoal = true;
                                        aiNextGoalAt = now + 5.5 + (Slot % 3) * 1.5;
                                        gx = aiPatrolGoal.x - pose.x;
                                        gz = aiPatrolGoal.z - pose.z;
                                    }
                                    float gLen = (float)Math.Sqrt(gx * gx + gz * gz);
                                    if (gLen > 0.2f)
                                    {
                                        moveDir = new V3(gx / gLen, 0f, gz / gLen);
                                        throttle = Math.Clamp(gLen / 1.4f, 0.35f, 1.0f);
                                    }
                                }

                                walkSim.StepManualDirection(
                                    ref pose, ref yaw, moveDir, throttle, walkFloorY, Math.Max(3, s.walkSpeed), dt,
                                    out Q4 wBodyRot, out Q4 wHeadRot,
                                    out V3 wLPos, out Q4 wLRot, out V3 wRPos, out Q4 wRRot,
                                    groundNormal: gNorm, groundSurfaceY: walkSurfY);
                                bodyRot = wBodyRot;
                                headRot = wHeadRot;
                                lHandPos = wLPos;
                                lHandRot = wLRot;
                                rHandPos = wRPos;
                                rHandRot = wRRot;
                                copyUsingNewIK = false;
                                fullPose = true;
                                walkSimActive = true;
                            }
                        }
                        break;
                    case 45: // AI Stand Still & Talk: stays firmly planted on ground, turns toward speaker, & draws 3D hand shapes while speaking
                        {
                            float standY = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sy45))
                                ? (sy45 + StandingRigHeight)
                                : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : anchorPos.y);
                            if (!hasAiStandAnchor || lastAiMode != 45 || targetSwitched)
                            {
                                V3 f0 = Norm(anchorFwd);
                                V3 right0 = new(f0.z, 0f, -f0.x);
                                float spread0 = (Slot - (n - 1) / 2f) * Math.Clamp(s.followSpacing > 0.2f ? s.followSpacing : 1.05f, 0.7f, 2.2f);
                                float baseX = hasPositioned ? pose.x : (anchorPos.x + f0.x * 1.4f + right0.x * spread0);
                                float baseZ = hasPositioned ? pose.z : (anchorPos.z + f0.z * 1.4f + right0.z * spread0);
                                aiStandAnchor = new V3(baseX, standY, baseZ);
                                hasAiStandAnchor = true;
                                lastAiMode = 45;
                                if (!hasPositioned)
                                {
                                    teleportSendsRemaining = 3;
                                    hasPositioned = true;
                                }
                            }
                            else
                            {
                                aiStandAnchor = new V3(aiStandAnchor.x, standY, aiStandAnchor.z);
                            }
                            pose = aiStandAnchor;

                            V3 lookTarget = anchorPos;
                            if (AiBotBrain.LastSpeakerActor > 0 &&
                                LobbyTracker.TryResolveTarget(AiBotBrain.LastSpeakerActor, null, false, now, 0f, out RigPose sp45, out _))
                            {
                                lookTarget = sp45.BodyPos;
                            }
                            float dx45 = lookTarget.x - pose.x;
                            float dz45 = lookTarget.z - pose.z;
                            if (dx45 * dx45 + dz45 * dz45 > 0.04f)
                                yaw = (float)(Math.Atan2(dx45, dz45) * 180.0 / Math.PI);
                            forcedYaw = yaw;
                            haveForcedYaw = true;

                            bool isTalk45 = AiBotBrain.IsSpeaking || MicPipeline.IsSlotTtsPlaying(Slot);
                            bodyRot = RigMath.FromYawDeg(yaw);
                            if (isTalk45)
                            {
                                float talkLvl = Math.Clamp(MicPipeline.PuppetSplitAudioMode && Slot == 0 ? MicPipeline.PuppetMicLevel : Math.Max(MicPipeline.CurrentLevel, MicPipeline.GetSlotLevel(Slot)), 0.12f, 1.35f);
                                aiTalkPhase += dt * (4.0f + talkLvl * 2.1f);
                                float nodRad = (float)Math.Sin(aiTalkPhase * 1.3f) * (0.08f + 0.11f * talkLvl);
                                int shapeId = AiBotBrain.GetEffectiveSpeakingShape(Slot, s.aiHandShapeMode);
                                headRot = RigMath.FromAxisAngleX(nodRad);
                                BotPosePhysics.ComputeSpeakingHandShape(shapeId, aiTalkPhase, talkLvl, out lHandPos, out lHandRot, out rHandPos, out rHandRot);
                            }
                            else
                            {
                                aiTalkPhase += dt * 1.4f;
                                float breathe = (float)Math.Sin(aiTalkPhase) * 0.025f;
                                headRot = RigMath.FromAxisAngleX(breathe * 0.8f);
                                lHandPos = new V3(-0.26f, -0.30f + breathe, 0.20f);
                                rHandPos = new V3(0.26f, -0.30f + breathe, 0.20f);
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                            }
                            copyUsingNewIK = false;
                            fullPose = true;
                        }
                        break;
                    case 46: // AI Bot-to-Bot Conversation: pairs/circle face each other on the ground, speak with spatial solo TTS & 3D hand shapes
                        {
                            float convoY = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sy46))
                                ? (sy46 + StandingRigHeight)
                                : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : anchorPos.y);
                            if (!hasAiStandAnchor || lastAiMode != 46 || targetSwitched)
                            {
                                V3 f0 = Norm(anchorFwd);
                                V3 right0 = new(f0.z, 0f, -f0.x);
                                float centerX = anchorPos.x + f0.x * 2.0f;
                                float centerZ = anchorPos.z + f0.z * 2.0f;
                                float px46, pz46;
                                if (s.aiConvoMode == 1 && n >= 2) // Group Circle
                                {
                                    float circR = Math.Clamp(0.95f + n * 0.16f, 1.15f, 2.4f);
                                    double ang = Math.PI * 2.0 * Slot / n;
                                    px46 = centerX + (float)Math.Cos(ang) * circR;
                                    pz46 = centerZ + (float)Math.Sin(ang) * circR;
                                }
                                else // Paired clusters (1.5m apart facing each other)
                                {
                                    int pairIdx = Slot / 2;
                                    bool isSecond = (Slot % 2) == 1;
                                    float pairOff = (pairIdx - Math.Max(0, ((n + 1) / 2 - 1) * 0.5f)) * 2.4f;
                                    float side = isSecond ? 0.78f : -0.78f;
                                    px46 = centerX + right0.x * (pairOff + side);
                                    pz46 = centerZ + right0.z * (pairOff + side);
                                }
                                aiStandAnchor = new V3(px46, convoY, pz46);
                                hasAiStandAnchor = true;
                                lastAiMode = 46;
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            else
                            {
                                aiStandAnchor = new V3(aiStandAnchor.x, convoY, aiStandAnchor.z);
                            }
                            pose = aiStandAnchor;

                            int partnerSlot = AiConversationManager.GetPartnerSlot(Slot);
                            V3 facePos = anchorPos;
                            if (partnerSlot >= 0 && TryGetLatestSlotPose(partnerSlot, out V3 pPos))
                                facePos = pPos;
                            else
                            {
                                int activeSpk = AiConversationManager.GetCurrentSpeakerForGroup(Slot);
                                if (activeSpk >= 0 && activeSpk != Slot && TryGetLatestSlotPose(activeSpk, out V3 sPos))
                                    facePos = sPos;
                            }
                            float fx = facePos.x - pose.x;
                            float fz = facePos.z - pose.z;
                            if (fx * fx + fz * fz > 0.04f)
                                yaw = (float)(Math.Atan2(fx, fz) * 180.0 / Math.PI);
                            forcedYaw = yaw;
                            haveForcedYaw = true;

                            bool isSelfSpeaking = MicPipeline.IsSlotTtsPlaying(Slot) || (AiBotBrain.IsSpeaking && !MicPipeline.AnySlotTtsPlaying);
                            bodyRot = RigMath.FromYawDeg(yaw);
                            if (isSelfSpeaking)
                            {
                                float talkLvl = Math.Clamp(MicPipeline.PuppetSplitAudioMode && Slot == 0 ? MicPipeline.PuppetMicLevel : Math.Max(MicPipeline.GetSlotLevel(Slot), MicPipeline.CurrentLevel), 0.14f, 1.35f);
                                aiTalkPhase += dt * (4.2f + talkLvl * 2.3f);
                                float nodRad = (float)Math.Sin(aiTalkPhase * 1.4f) * (0.09f + 0.12f * talkLvl);
                                int shapeId = AiBotBrain.GetEffectiveSpeakingShape(Slot, s.aiHandShapeMode);
                                headRot = RigMath.FromAxisAngleX(nodRad);
                                BotPosePhysics.ComputeSpeakingHandShape(shapeId, aiTalkPhase, talkLvl, out lHandPos, out lHandRot, out rHandPos, out rHandRot);
                            }
                            else
                            {
                                aiTalkPhase += dt * 2.2f;
                                float listenNod = (float)Math.Sin(aiTalkPhase) * 0.06f;
                                headRot = RigMath.FromAxisAngleX(listenNod);
                                lHandPos = new V3(-0.24f, -0.26f + listenNod * 0.25f, 0.24f);
                                rHandPos = new V3(0.24f, -0.26f - listenNod * 0.25f, 0.24f);
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                            }
                            copyUsingNewIK = false;
                            fullPose = true;
                        }
                        break;
                    case 102: // Punch Mod (Ragdoll): stand in reachable arc facing player so VR swings launch them
                        {
                            float row = Slot / 3;
                            int col = Slot % 3;
                            int rowCount = Math.Min(3, Math.Max(1, n - (int)row * 3));
                            float lateral = (col - (rowCount - 1) * 0.5f) * 1.15f;
                            float dist = 1.35f + row * 0.65f;
                            V3 fwd = Norm(anchorFwd);
                            V3 rightVec = new(fwd.z, 0f, -fwd.x);
                            V3 slotGoal = new(
                                anchorPos.x + fwd.x * dist + rightVec.x * lateral,
                                (!IsFlyingModeOrPose(s) && HasValidSlotFloor(s)) ? ResolveEffectiveFloorY(s) : anchorPos.y,
                                anchorPos.z + fwd.z * dist + rightVec.z * lateral);
                            if (!hasPositioned || targetSwitched)
                            {
                                pose = slotGoal;
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            float gdx = slotGoal.x - pose.x;
                            float gdz = slotGoal.z - pose.z;
                            float gDistSq = gdx * gdx + gdz * gdz;
                            if (gDistSq > 0.55f * 0.55f)
                            {
                                float gDist = (float)Math.Sqrt(gDistSq);
                                V3 moveDir = new(gdx / gDist, 0f, gdz / gDist);
                                float walkFloorY = HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : anchorPos.y;
                                float? walkSurfY = TryResolveSurfaceY(s, out float pSurfY) ? pSurfY : (float?)null;
                                V3 gNorm = ResolveEffectiveGroundNormal(s);
                                walkSimActive = true;
                                walkSim.StepManualDirection(
                                    ref pose, ref yaw, moveDir, 1f, walkFloorY, Math.Max(2, s.walkSpeed), dt,
                                    out Q4 wBodyRot, out Q4 wHeadRot,
                                    out V3 wLPos, out Q4 wLRot, out V3 wRPos, out Q4 wRRot,
                                    groundNormal: gNorm, groundSurfaceY: walkSurfY);
                                bodyRot = wBodyRot;
                                headRot = wHeadRot;
                                lHandPos = wLPos;
                                lHandRot = wLRot;
                                rHandPos = wRPos;
                                rHandRot = wRRot;
                                fullPose = true;
                            }
                            else
                            {
                                walkSim.Reset();
                                float fdx = anchorPos.x - pose.x;
                                float fdz = anchorPos.z - pose.z;
                                if (fdx * fdx + fdz * fdz > 0.01f)
                                    yaw = (float)(Math.Atan2(fdx, fdz) * 180.0 / Math.PI);
                                bodyRot = RigMath.FromYawDeg(yaw);
                                lHandPos = new V3(-0.26f, -0.22f, 0.20f);
                                rHandPos = new V3(0.26f, -0.22f, 0.20f);
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                                headRot = RigMath.Identity;
                                fullPose = true;
                            }
                            copyUsingNewIK = false;
                        }
                        break;
                    case 103: // Real Physics Rope Swing (vanilla-visible bend/sway via packedFields 0x400 + SetVelocity RPC)
                        {
                            if (s.nearRopeId >= 0)
                            {
                                activeRopeId = s.nearRopeId;
                                activeRopeBone = 5;
                                activeRopeIsLeft = (Slot & 1) == 1;
                                activeRopeOffset = new V3(0f, 0f, 0f);
                                float swingPh = (float)(now * 2.2 + Slot * 0.9);
                                pose = new V3(
                                    s.nearRopePos.x + (float)Math.Sin(swingPh) * 0.55f,
                                    s.nearRopePos.y - 0.15f + (float)Math.Cos(swingPh * 2f) * 0.12f,
                                    s.nearRopePos.z + (float)Math.Cos(swingPh) * 0.25f);
                                yaw = (float)(Math.Sin(swingPh) * 28.0);
                                bodyRot = RigMath.FromYawDeg(yaw);
                                headRot = RigMath.Identity;
                                lHandPos = activeRopeIsLeft ? new V3(-0.14f, 0.38f, 0.18f) : new V3(-0.28f, -0.10f, 0.24f);
                                rHandPos = activeRopeIsLeft ? new V3(0.28f, -0.10f, 0.24f) : new V3(0.14f, 0.38f, 0.18f);
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                                handPosition = activeRopeIsLeft ? 999 : 999000;
                                fullPose = true;
                                copyUsingNewIK = false;
                                hasPositioned = true;
                            }
                            else
                            {
                                activeRopeId = -1;
                                if (!hasPositioned || targetSwitched)
                                {
                                    double slotAng = Math.PI * 2.0 * Slot / n;
                                    pose = new V3(anchorPos.x + (float)Math.Cos(slotAng) * r, anchorPos.y, anchorPos.z + (float)Math.Sin(slotAng) * r);
                                    teleportSendsRemaining = 2;
                                    hasPositioned = true;
                                }
                            }
                        }
                        break;
                    case 104: // Moving Platform Ride (vanilla-visible smooth surface lock via packedFields 0x8000)
                        {
                            if (s.nearSurfaceId >= 0)
                            {
                                float spread = (Slot - (n - 1) * 0.5f) * 0.55f;
                                activeSurfaceId = s.nearSurfaceId;
                                activeSurfaceIsBlock = s.nearSurfaceIsBlock;
                                activeSurfaceOffset = new V3(spread, 0.58f, 0f);
                                pose = new V3(s.nearSurfacePos.x + spread, s.nearSurfacePos.y + 0.58f, s.nearSurfacePos.z);
                                float wave = (float)Math.Sin(now * 2.4 + Slot * 0.7);
                                bodyRot = RigMath.FromYawDeg(yaw);
                                headRot = RigMath.FromUnityEulerDeg(wave * 6f, 0f, 0f);
                                lHandPos = new V3(-0.30f, -0.14f + wave * 0.08f, 0.22f);
                                rHandPos = new V3(0.30f, -0.14f - wave * 0.08f, 0.22f);
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                                fullPose = true;
                                copyUsingNewIK = false;
                                hasPositioned = true;
                            }
                            else
                            {
                                activeSurfaceId = -1;
                                if (!hasPositioned || targetSwitched)
                                {
                                    double slotAng = Math.PI * 2.0 * Slot / n;
                                    pose = new V3(anchorPos.x + (float)Math.Cos(slotAng) * r, anchorPos.y, anchorPos.z + (float)Math.Sin(slotAng) * r);
                                    teleportSendsRemaining = 2;
                                    hasPositioned = true;
                                }
                            }
                        }
                        break;
                    case 105: // High-Five / Fist-Bump Fireworks Ring (paired bots triggering vanilla HandEffectsTrigger explosions)
                        {
                            var fw = ComputeFireworksRingPoseForTest(anchorPos, Slot, n, now);
                            pose = fw.bodyPos;
                            int pairCount = Math.Max(1, (Math.Max(2, n) + 1) / 2);
                            int pairIdx = Slot / 2;
                            bool isB = (Slot & 1) == 1;
                            float ang = (pairIdx / (float)pairCount) * MathF.PI * 2f + (float)(now * 0.22);
                            float faceYaw = YawFrom(new V3(isB ? MathF.Sin(ang) : -MathF.Sin(ang), 0f, isB ? -MathF.Cos(ang) : MathF.Cos(ang)));
                            yaw = faceYaw;
                            bodyRot = RigMath.FromYawDeg(yaw);
                            headRot = RigMath.Identity;
                            Q4 invBody = RigMath.Conjugate(RigMath.Normalize(bodyRot));
                            rHandPos = RigMath.Rotate(invBody, new V3(fw.rHandWorld.x - pose.x, fw.rHandWorld.y - pose.y, fw.rHandWorld.z - pose.z));
                            rHandRot = fw.isFist ? RigMath.FromUnityEulerDeg(90f, 180f, 0f) : RigMath.FromUnityEulerDeg(0f, 180f, 90f);
                            lHandPos = new V3(-0.24f, -0.05f, 0.22f);
                            lHandRot = RigMath.Identity;
                            handPosition = fw.handPos;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 106: // Bot Escalator / Staircase (#22)
                        {
                            var esc = ComputeEscalatorPoseForTest(anchorPos, s.bodyYaw, Slot, n, now);
                            pose = esc.bodyPos;
                            yaw = esc.yawDeg;
                            bodyRot = RigMath.FromYawDeg(yaw);
                            headRot = RigMath.FromUnityEulerDeg(25f, 0f, 0f);
                            lHandPos = new V3(-0.26f, -0.22f, 0.28f);
                            rHandPos = new V3(0.26f, -0.22f, 0.28f);
                            lHandRot = RigMath.Identity;
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 107: // 3D Rotating Cube / Tesseract Cage (#28)
                        {
                            pose = ComputeCubeCagePosForTest(anchorPos, Slot, n, now);
                            yaw = YawFrom(new V3(anchorPos.x - pose.x, 0f, anchorPos.z - pose.z));
                            bodyRot = RigMath.FromYawDeg(yaw);
                            headRot = RigMath.Identity;
                            lHandPos = new V3(-0.34f, 0.14f, 0.24f);
                            rHandPos = new V3(0.34f, 0.14f, 0.24f);
                            lHandRot = RigMath.Identity;
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 108: // Bot Swarm Wings (#29)
                        {
                            float vVel = hasTargetPose ? (targetPose.BodyPos.y - lastWingTargetY) / Math.Max(0.01f, dt) : 0f;
                            if (hasTargetPose) lastWingTargetY = targetPose.BodyPos.y;
                            var wg = ComputeSwarmWingPoseForTest(anchorPos, s.bodyYaw, vVel, Slot, n, now);
                            pose = wg.bodyPos;
                            yaw = s.bodyYaw;
                            bool isRight = (Slot & 1) == 1;
                            bodyRot = RigMath.Mul(RigMath.FromYawDeg(yaw), RigMath.FromUnityEulerDeg(0f, 0f, isRight ? wg.flapAngleDeg : -wg.flapAngleDeg));
                            headRot = RigMath.Identity;
                            lHandPos = new V3(-0.42f, 0.08f, -0.10f);
                            rHandPos = new V3(0.42f, 0.08f, -0.10f);
                            lHandRot = RigMath.Identity;
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 109: // Massive Floating Gorilla Tag Hand (#2)
                        {
                            bool dual = s.giantHandSide == 2;
                            bool useLeft = s.giantHandSide == 1 || (dual && (Slot & 1) == 0);
                            int subSlot = dual ? (Slot / 2) : Slot;
                            int subCount = dual ? Math.Max(1, useLeft ? ((n + 1) / 2) : (n / 2)) : n;

                            V3 bPos = s.poseValid ? s.bodyPos : anchorPos;
                            Q4 bRot = s.poseValid ? RigMath.Normalize(s.bodyRot) : RigMath.FromYawDeg(s.bodyYaw);
                            V3 hPos;
                            Q4 hRot;
                            float idxCurl, grpCurl, thmCurl;

                            if (s.vrHandsValid)
                            {
                                hPos = useLeft ? s.vrLHandPos : s.vrRHandPos;
                                hRot = useLeft ? s.vrLHandRot : s.vrRHandRot;
                                idxCurl = useLeft ? s.vrLIndex : s.vrRIndex;
                                grpCurl = useLeft ? s.vrLGrip : s.vrRGrip;
                                thmCurl = useLeft ? s.vrLThumb : s.vrRThumb;
                                if (idxCurl <= 0.001f && grpCurl <= 0.001f && (useLeft ? s.vrLeftGrab : s.vrRightGrab))
                                    grpCurl = 1.0f;
                            }
                            else
                            {
                                V3 sideOffset = RigMath.Rotate(bRot, new V3(useLeft ? -0.35f : 0.35f, 0.25f, 0.55f));
                                hPos = new V3(bPos.x + sideOffset.x, bPos.y + sideOffset.y, bPos.z + sideOffset.z);
                                hRot = bRot;
                                idxCurl = (s.handGesture == 1 || s.handGesture == 3) ? 1.0f : 0.0f;
                                grpCurl = (s.handGesture == 1 || s.handGesture == 2 || s.handGesture == 3 || s.handGesture == 4) ? 1.0f : 0.0f;
                                thmCurl = (s.handGesture == 1 || s.handGesture == 2) ? 1.0f : 0.0f;
                            }

                            ComputeGorillaHandPoseForTest(
                                bPos, bRot, hPos, hRot, useLeft,
                                idxCurl, grpCurl, thmCurl,
                                s.giantHandScale, s.giantHandHeight,
                                subSlot, subCount, now,
                                out pose, out bodyRot, out headRot, out lHandPos, out rHandPos, out handPosition);
                            yaw = s.bodyYaw;
                            lHandRot = RigMath.Identity;
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 110: // Interactive High-Five / Fist-Bump Greeters (#9)
                        {
                            V3 tp = anchorPos;
                            V3 tLHand = s.vrHandsValid ? s.vrLHandPos : new V3(anchorPos.x - 0.25f, anchorPos.y + 0.1f, anchorPos.z + 0.35f);
                            V3 tRHand = s.vrHandsValid ? s.vrRHandPos : new V3(anchorPos.x + 0.25f, anchorPos.y + 0.1f, anchorPos.z + 0.35f);
                            float faceRad = s.bodyYaw * MathF.PI / 180f;
                            V3 fwd = new V3(MathF.Sin(faceRad), 0f, MathF.Cos(faceRad));
                            if (s.remoteGrabbers != null && s.remoteGrabbers.Length > 0)
                            {
                                var rh = s.remoteGrabbers[Slot % s.remoteGrabbers.Length];
                                if (rh != null)
                                {
                                    tLHand = rh.lPos;
                                    tRHand = rh.rPos;
                                    tp = new V3((rh.lPos.x + rh.rPos.x) * 0.5f, (rh.lPos.y + rh.rPos.y) * 0.5f, (rh.lPos.z + rh.rPos.z) * 0.5f);
                                }
                            }
                            float spread = (Slot - (n - 1) * 0.5f) * 0.95f;
                            V3 right = new V3(MathF.Cos(faceRad), 0f, -MathF.Sin(faceRad));
                            pose = new V3(tp.x + fwd.x * 1.05f + right.x * spread, tp.y, tp.z + fwd.z * 1.05f + right.z * spread);
                            yaw = YawFrom(new V3(tp.x - pose.x, 0f, tp.z - pose.z));
                            bodyRot = RigMath.FromYawDeg(yaw);
                            headRot = RigMath.Identity;
                            Q4 invBody = RigMath.Conjugate(RigMath.Normalize(bodyRot));
                            V3 idleRWorld = new V3(pose.x + (tp.x - pose.x) * 0.48f, pose.y + 0.16f + MathF.Sin((float)(now * 2.2 + Slot)) * 0.08f, pose.z + (tp.z - pose.z) * 0.48f);
                            float dL = MathF.Sqrt((tLHand.x - idleRWorld.x) * (tLHand.x - idleRWorld.x) + (tLHand.y - idleRWorld.y) * (tLHand.y - idleRWorld.y) + (tLHand.z - idleRWorld.z) * (tLHand.z - idleRWorld.z));
                            float dR = MathF.Sqrt((tRHand.x - idleRWorld.x) * (tRHand.x - idleRWorld.x) + (tRHand.y - idleRWorld.y) * (tRHand.y - idleRWorld.y) + (tRHand.z - idleRWorld.z) * (tRHand.z - idleRWorld.z));
                            bool nearHand = Math.Min(dL, dR) <= 0.45f;
                            if (nearHand) highFiveContactUntil = now + 0.25;
                            V3 rWorld = (nearHand || now < highFiveContactUntil) ? (dL < dR ? tLHand : tRHand) : idleRWorld;
                            rHandPos = RigMath.Rotate(invBody, new V3(rWorld.x - pose.x, rWorld.y - pose.y, rWorld.z - pose.z));
                            bool fistBump = (Slot & 1) == 1;
                            rHandRot = fistBump ? RigMath.FromUnityEulerDeg(90f, 180f, 0f) : RigMath.FromUnityEulerDeg(0f, 180f, 90f);
                            lHandPos = new V3(-0.22f, -0.06f, 0.22f);
                            lHandRot = RigMath.Identity;
                            handPosition = fistBump ? 999999 : 0;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 111: // Bot Rope Swing Orchestra (#6)
                        {
                            pose = ComputeRopeOrchestraPoseForTest(s, anchorPos, Slot, n, now);
                            if (s.nearRopeId >= 0)
                            {
                                yaw = YawFrom(new V3(s.nearRopePos.x - pose.x, 0f, s.nearRopePos.z - pose.z));
                                bodyRot = RigMath.FromYawDeg(yaw);
                                headRot = RigMath.Identity;
                                float pump = MathF.Sin((float)(now * 2.4 + Slot));
                                lHandPos = new V3(-0.18f, 0.34f + pump * 0.14f, 0.32f);
                                rHandPos = new V3(0.18f, 0.34f - pump * 0.14f, 0.32f);
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                                handPosition = 999999;
                            }
                            else
                            {
                                double a = now * 1.1 + Math.PI * 2.0 * Slot / n;
                                yaw = (float)((a * 180.0 / Math.PI) + 180.0);
                                bodyRot = RigMath.FromYawDeg(yaw);
                                headRot = RigMath.Identity;
                                lHandPos = new V3(-0.22f, 0.05f, 0.25f);
                                rHandPos = new V3(0.22f, 0.05f, 0.25f);
                                lHandRot = RigMath.Identity;
                                rHandRot = RigMath.Identity;
                                handPosition = 0;
                            }
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 112: // Arcade Cabinet Squad (#5)
                    case 113: // Shield Phalanx Formation (#8)
                    case 114: // Bubble & Cloud Umbrella Parade (#12)
                    case 115: // Shopping Cart Convoy Derby (#20)
                    case 116: // Cheer & Voting Squad (#33 + #34)
                        {
                            ComputeStageModePoseForTest(s.mode, anchorPos, Slot, n, now, out pose, out bodyRot, out headRot, out lHandPos, out rHandPos, out handPosition);
                            lHandRot = RigMath.Identity;
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 117: // Zero-G Orbital Sphere (#6)
                    case 118: // Parachute Drop Squad (#15)
                    case 119: // Prop Hunt Freeze Statues (#16)
                        {
                            ComputeModifierModePoseForTest(s.mode, anchorPos, Slot, n, now, out pose, out bodyRot, out headRot, out lHandPos, out rHandPos, out handPosition);
                            lHandRot = RigMath.Identity;
                            rHandRot = RigMath.Identity;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 121: // Giant Gorilla Avatar (Full Body Puppet)
                        {
                            V3 bPos = s.poseValid ? s.bodyPos : anchorPos;
                            Q4 bRot = s.poseValid ? RigMath.Normalize(s.bodyRot) : RigMath.FromYawDeg(s.bodyYaw);
                            Q4 hRot = s.poseValid ? RigMath.Normalize(s.headRot) : RigMath.Identity;
                            V3 lPos = s.vrHandsValid ? s.vrLHandPos : new V3(bPos.x - 0.35f, bPos.y + 0.15f, bPos.z + 0.50f);
                            V3 rPos = s.vrHandsValid ? s.vrRHandPos : new V3(bPos.x + 0.35f, bPos.y + 0.15f, bPos.z + 0.50f);
                            Q4 lRot = s.vrHandsValid ? RigMath.Normalize(s.vrLHandRot) : RigMath.Identity;
                            Q4 rRot = s.vrHandsValid ? RigMath.Normalize(s.vrRHandRot) : RigMath.Identity;
                            ComputeGiantGorillaAvatarPoseForTest(
                                bPos, bRot, hRot, lPos, lRot, rPos, rRot,
                                s.vrLIndex, s.vrLGrip, s.vrLThumb,
                                s.vrRIndex, s.vrRGrip, s.vrRThumb,
                                s.giantHandScale, s.giantHandHeight,
                                Slot, n,
                                out pose, out bodyRot, out headRot, out lHandPos, out rHandPos, out lHandRot, out rHandRot, out handPosition);
                            yaw = s.bodyYaw;
                            fullPose = true;
                            copyUsingNewIK = false;
                            hasPositioned = true;
                        }
                        break;
                    case 122: // Ghost Flicker / Blink Teleport
                        {
                            float stepSec = Math.Clamp(s.ghostBlinkSpeed > 0.15f ? s.ghostBlinkSpeed : 1.35f, 0.20f, 5.0f);
                            double phaseT = Math.Max(0.0, now) / stepSec + Slot * 0.35;
                            int stage = ((int)Math.Floor(phaseT)) % 5;
                            if (stage != ghostBlinkLastStage || !hasPositioned || targetSwitched)
                            {
                                ghostBlinkLastStage = stage;
                                ComputeGhostBlinkPoseForTest(
                                    anchorPos, anchorFwd, Slot, n, stage,
                                    out ghostBlinkHeldPos, out ghostBlinkHeldBodyRot, out ghostBlinkHeldHeadRot,
                                    out ghostBlinkHeldLHand, out ghostBlinkHeldRHand, out float blinkYaw);
                                yaw = blinkYaw;
                                teleportSendsRemaining = 3;
                                hasPositioned = true;
                            }
                            pose = ghostBlinkHeldPos;
                            bodyRot = ghostBlinkHeldBodyRot;
                            headRot = ghostBlinkHeldHeadRot;
                            lHandPos = ghostBlinkHeldLHand;
                            rHandPos = ghostBlinkHeldRHand;
                            lHandRot = RigMath.Identity;
                            rHandRot = RigMath.Identity;
                            handPosition = 0;
                            fullPose = true;
                            copyUsingNewIK = false;
                        }
                        break;
                    default:
                        if (!hasPositioned || targetSwitched)
                        {
                            double slotAng = Math.PI * 2.0 * Slot / n;
                            float idleY = (!IsFlyingModeOrPose(s) && HasValidSlotFloor(s)) ? ResolveEffectiveFloorY(s) : anchorPos.y;
                            pose = new V3(anchorPos.x + (float)Math.Cos(slotAng) * r, idleY, anchorPos.z + (float)Math.Sin(slotAng) * r);
                            teleportSendsRemaining = 3;
                            hasPositioned = true;
                        }
                        break;
                }
            }
        }

        float visLevel = Math.Max(s.micLevel, MicPipeline.CurrentLevel);
        if (s.visualizer > 0 && visLevel > 0.005f)
        {
            int strength = s.visualizerStrength > 0 ? s.visualizerStrength : s.visualizer;
            if (s.visualizer >= 2)
            {
                // Live Audio Visualizer Ring - staggered wave height + reactive arm lift
                float wave = 0.65f + 0.55f * (0.5f + 0.5f * (float)Math.Sin(now * 9.0 + Slot * 1.15));
                float slotVis = Math.Clamp(visLevel * wave, 0f, 1.5f);
                float lift = slotVis * Math.Max(1, strength) * 0.32f;
                pose = new V3(pose.x, pose.y + lift, pose.z);
                float armLift = Math.Clamp(slotVis * 0.55f, 0f, 0.75f);
                lHandPos = new V3(lHandPos.x - armLift * 0.25f, lHandPos.y + armLift, lHandPos.z);
                rHandPos = new V3(rHandPos.x + armLift * 0.25f, rHandPos.y + armLift, rHandPos.z);
                fullPose = true;
            }
            else
            {
                pose = new V3(pose.x, pose.y + visLevel * Math.Max(1, strength) * 0.25f, pose.z);
            }
        }

        if (s.rigFxMode == 1 && !doTp && !isBodyGrabbed)
        {
            //  GhostAnimations: thresholded step-pursuit on body, head & hands.
            const float posThreshold = 0.05f;
            const float posStep = 0.015f;
            const float rotThresholdDeg = 11.5f;
            const float rotStepDeg = 2.5f;

            if (!hasGhostHeldPos || targetSwitched)
            {
                ghostHeldPos = pose;
                ghostHeldHeadRot = RigMath.Normalize(headRot);
                ghostHeldLHandPos = lHandPos;
                ghostHeldLHandRot = RigMath.Normalize(lHandRot);
                ghostHeldRHandPos = rHandPos;
                ghostHeldRHandRot = RigMath.Normalize(rHandRot);
                hasGhostHeldPos = true;
                lastGhostStepTime = now;
            }
            else
            {
                float ticks = Math.Clamp((float)((now - lastGhostStepTime) * 60.0), 0.5f, 6f);
                lastGhostStepTime = now;
                ghostHeldPos = StepTowardsThreshold(ghostHeldPos, pose, posThreshold, posStep * ticks);
                ghostHeldLHandPos = StepTowardsThreshold(ghostHeldLHandPos, lHandPos, posThreshold, posStep * ticks);
                ghostHeldRHandPos = StepTowardsThreshold(ghostHeldRHandPos, rHandPos, posThreshold, posStep * ticks);
                ghostHeldHeadRot = RotateTowardsThreshold(ghostHeldHeadRot, headRot, rotThresholdDeg, rotStepDeg * ticks);
                ghostHeldLHandRot = RotateTowardsThreshold(ghostHeldLHandRot, lHandRot, rotThresholdDeg, rotStepDeg * ticks);
                ghostHeldRHandRot = RotateTowardsThreshold(ghostHeldRHandRot, rHandRot, rotThresholdDeg, rotStepDeg * ticks);

                pose = ghostHeldPos;
                headRot = ghostHeldHeadRot;
                lHandPos = ghostHeldLHandPos;
                lHandRot = ghostHeldLHandRot;
                rHandPos = ghostHeldRHandPos;
                rHandRot = ghostHeldRHandRot;
                fullPose = true;
            }
        }
        else
        {
            hasGhostHeldPos = false;
        }

        lastHadTargetPose = hasTargetPose;
        if (hasTargetPose) lastAnchorActor = resolvedActorNr;

        if (!walkSimActive)
            walkSim.Reset();

        if (isBodyGrabbed || s.freezeBots || AdminFrozen || physicsActive || ragdollActive || hasManualPlacedPos || walkSimActive || weepingAngelFrozen ||
            s.mode == 11 || s.mode == 12 || s.mode == 13 || s.rigPosePreset == 15 || s.rigPosePreset == 16)
        {
            // Keep manual/frozen/thrown/walk-sim/angel-frozen/joystick-driven orientation instead of snapping yaw to target.
        }
        else if (s.spin)
        {
            spinPhase += dt * s.spinSpeed * 30f;
            yaw = spinPhase % 360f;
        }
        else if (haveForcedYaw)
        {
            yaw = forcedYaw;
        }
        else
        {
            var d = new V3(anchorPos.x - pose.x, 0, anchorPos.z - pose.z);
            if (d.x * d.x + d.z * d.z > 0.0001f) yaw = (float)(Math.Atan2(d.x, d.z) * 180.0 / Math.PI);
        }

        if (s.slotRotations != null && Slot < s.slotRotations.Length)
        {
            var q = s.slotRotations[Slot];
            float qm = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (float.IsFinite(qm) && qm > 0.01f)
            {
                yaw = (float)(Math.Atan2(2 * (q.w * q.y + q.x * q.z), 1 - 2 * (q.y * q.y + q.x * q.x)) * 180.0 / Math.PI);
                if (!isBodyGrabbed && !hasCustomBodyRot && s.freezeBots)
                    bodyRot = RigMath.FromYawDeg(yaw);
            }
        }

        // Fortnite Emotes playback (works both standing and while VR-grabbed or pinned/frozen; async baked so tick never stalls)
        bool isLowerLimbRole = formationPose.HasValue && formationPose.Value.Valid && formationPose.Value.IsLowerLimbRole;
        lastFormationLowerLimb = isLowerLimbRole;
        bool wantAutoDance = s.orbitAutoDance && s.emote < 0 && (s.mode == 82 || (!isLowerLimbRole && (s.mode == 2 || s.mode == 15 || s.mode == 22 || s.mode == 26)));
        int autoDanceIdx = wantAutoDance ? OrbitAutoDancePool[((int)Math.Floor(Math.Max(0.0, now) / 12.0)) % OrbitAutoDancePool.Length] : -1;

        if (s.emoteSeq != lastEmoteSeq)
        {
            lastEmoteSeq = s.emoteSeq;
            emoteFinishedForSeq = false;
            emoteStartPushed = false;
            if (s.emote >= 0)
            {
                autoDanceDriving = false;
                activeEmote = s.emote;
                emoteStartTime = now;
                activeEmoteClip = null;
                if (lastEmoteActive) immediateEmotePush = true;
            }
            else if (wantAutoDance)
            {
                autoDanceDriving = true;
                activeEmote = autoDanceIdx;
                emoteStartTime = now;
                activeEmoteClip = null;
                if (lastEmoteActive) immediateEmotePush = true;
            }
            else
            {
                autoDanceDriving = false;
                activeEmote = -1;
                activeEmoteClip = null;
            }
        }
        else if (s.emote >= 0)
        {
            autoDanceDriving = false;
            if (!emoteFinishedForSeq && activeEmote != s.emote)
            {
                activeEmote = s.emote;
                emoteStartTime = now;
                emoteStartPushed = false;
                activeEmoteClip = null;
                if (lastEmoteActive) immediateEmotePush = true;
            }
        }
        else if (wantAutoDance)
        {
            autoDanceDriving = true;
            emoteFinishedForSeq = false;
            if (activeEmote != autoDanceIdx)
            {
                activeEmote = autoDanceIdx;
                emoteStartTime = now;
                emoteStartPushed = false;
                activeEmoteClip = null;
                if (lastEmoteActive) immediateEmotePush = true;
            }
        }
        else if (autoDanceDriving || activeEmote >= 0 || emoteFinishedForSeq)
        {
            autoDanceDriving = false;
            activeEmote = -1;
            activeEmoteClip = null;
            emoteFinishedForSeq = false;
            emoteStartPushed = false;
        }

        bool syncPreparing = false;
        bool syncReady = false;
        double syncStartAt = 0.0;
        bool hasEmoteSync = activeEmote >= 0 && EmoteSyncClock.TryGetState(s.emoteSeq, activeEmote, out syncPreparing, out syncReady, out syncStartAt);
        bool waitForSync = hasEmoteSync && !syncReady;

        if (activeEmote >= 0 && activeEmoteClip == null && !emoteFinishedForSeq && !waitForSync)
        {
            if (FortniteEmoteLibrary.TryGetBakedClipAsync(activeEmote, out var bakedClip))
            {
                activeEmoteClip = bakedClip;
                emoteStartTime = (hasEmoteSync && syncReady) ? syncStartAt : now;
            }
        }
        else if (activeEmote >= 0 && hasEmoteSync && syncReady && Math.Abs(emoteStartTime - syncStartAt) > 1e-4)
        {
            emoteStartTime = syncStartAt;
        }

        if (activeEmote >= 0 && activeEmoteClip != null && !emoteFinishedForSeq && !waitForSync && !(s.mode == 120 && isLowerLimbRole) && s.mode != 124 && !(formationPose.HasValue && formationPose.Value.EmoteHandled))
        {
            float speed = s.emoteSpeed > 0.05f ? s.emoteSpeed : 1f;
            double rawElapsed = (now - emoteStartTime) * speed;
            if (!activeEmoteClip.Loop && rawElapsed >= activeEmoteClip.Duration + (FortniteEmoteLibrary.IsTravisConcertClip(activeEmoteClip) ? FortniteEmoteLibrary.TravisIntroHideSec : 0.0))
            {
                activeEmote = -1;
                activeEmoteClip = null;
                emoteFinishedForSeq = true;
            }
            else
            {
                if (rawElapsed >= 0.0 && !emoteStartPushed)
                {
                    emoteStartPushed = true;
                    immediateEmotePush = true;
                }
                double rawSampleTime = Math.Max(0.0, rawElapsed - (s.betaUnlocked && s.betaEmoteWaveDelay ? Slot * 0.18 : 0.0));
                double sampleTime = ResolveEmoteSampleTime(rawSampleTime, s.emoteFreeze, ref wasEmoteFrozen, ref emoteFrozenTime);
                bool travisHiddenNow = FortniteEmoteLibrary.EvaluateTravisVisibility(activeEmoteClip, sampleTime, out double animSampleTime);
                if (travisHiddenNow != wasTravisUndergroundHidden)
                {
                    wasTravisUndergroundHidden = travisHiddenNow;
                    teleportSendsRemaining = 3;
                }
                if (travisHiddenNow)
                {
                    travisUndergroundHidden = true;
                    emoteActive = true;
                    float cgY = (s.hasConcertAnchor && float.IsFinite(s.concertAnchorGroundY))
                        ? s.concertAnchorGroundY
                        : (TryResolveSurfaceY(s, out float liveSurfY) ? liveSurfY : (pose.y - 1.18f));
                    float hx = (s.hasConcertAnchor && float.IsFinite(s.concertAnchorPos.x)) ? s.concertAnchorPos.x : pose.x;
                    float hz = (s.hasConcertAnchor && float.IsFinite(s.concertAnchorPos.z)) ? s.concertAnchorPos.z : pose.z;
                    pose = new V3(hx, cgY - FortniteEmoteLibrary.TravisUndergroundDepth, hz);
                    emoteWorldOffset = default;
                    bodyRot = RigMath.FromYawDeg(yaw);
                    headRot = RigMath.Identity;
                    lHandPos = DefaultLHandPos;
                    rHandPos = DefaultRHandPos;
                    handPosition = 0;
                    fullPose = true;
                }
                else
                {
                var ef = activeEmoteClip.Sample(animSampleTime, activeEmoteClip.Loop);
                if (isLowerLimbRole)
                {
                    FortniteEmoteLibrary.ResolveEmoteLegPose(
                        ef, sampleTime,
                        out V3 legOff, out V3 lFootLocal, out V3 rFootLocal,
                        out float lFootPitch, out float rFootPitch, out float hipRoll, out float hipYaw);

                    if (s.betaUnlocked && s.betaMirrorDancers && (Slot % 2 == 1))
                    {
                        V3 tmpL = lFootLocal;
                        lFootLocal = new V3(-rFootLocal.x, rFootLocal.y, rFootLocal.z);
                        rFootLocal = new V3(-tmpL.x, tmpL.y, tmpL.z);
                        hipRoll = -hipRoll;
                        hipYaw = -hipYaw;
                    }

                    emoteActive = true;
                    Q4 facing = RigMath.FromYawDeg(yaw);
                    if (s.mode == 120)
                    {
                        Q4 flipBackUp = RigMath.FromUnityEulerDeg(180f, 0f, 0f);
                        emoteWorldOffset = default;
                        bodyRot = RigMath.Normalize(RigMath.Mul(RigMath.Mul(facing, RigMath.FromUnityEulerDeg(0f, hipYaw, hipRoll)), flipBackUp));
                        headRot = RigMath.FromUnityEulerDeg(178f, 0f, 0f);
                        // flipBackUp: -X = world LEFT (lHandPos), +X = world RIGHT (rHandPos), -Z = world FORWARD
                        lHandPos = new V3(-lFootLocal.x, lFootLocal.y, -lFootLocal.z);
                        rHandPos = new V3(-rFootLocal.x, rFootLocal.y, -rFootLocal.z);
                        lHandRot = RigMath.FromUnityEulerDeg(lFootPitch, 0f, 0f);
                        rHandRot = RigMath.FromUnityEulerDeg(rFootPitch, 0f, 0f);
                    }
                    else
                    {
                        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
                        emoteWorldOffset = RigMath.Rotate(facing, ef.BodyOffset);
                        bodyRot = RigMath.Normalize(RigMath.Mul(RigMath.Mul(facing, ef.BodyRot), flipZ));
                        headRot = (float.IsFinite(s.legHeadRotX) && float.IsFinite(s.legHeadRotY) && float.IsFinite(s.legHeadRotZ))
                            ? RigMath.FromUnityEulerDeg(s.legHeadRotX, s.legHeadRotY, s.legHeadRotZ)
                            : RigMath.FromUnityEulerDeg(165f, 95f, -5f);
                        V3 eFwd = RigMath.Rotate(RigMath.Normalize(RigMath.Mul(facing, ef.BodyRot)), new V3(0f, 0f, 1f));
                        float eFlat = (float)Math.Sqrt(eFwd.x * eFwd.x + eFwd.z * eFwd.z);
                        eFwd = eFlat > 0.01f ? new V3(eFwd.x / eFlat, 0f, eFwd.z / eFlat) : new V3(0f, 0f, 1f);
                        V3 eRight = new(eFwd.z, 0f, -eFwd.x);
                        // Z-180 flipped leg bot: rHandPos = world LEFT foot, lHandPos = world RIGHT foot
                        rHandPos = lFootLocal;
                        lHandPos = rFootLocal;
                        bool fbRot = activeEmoteClip.HasFullBodyRotation;
                        rHandRot = BotFormationCoordinator.ComputeFusedFootRot(bodyRot, eFwd, eRight, isLeftHandBone: false, lFootPitch, pointAlongShin: fbRot);
                        lHandRot = BotFormationCoordinator.ComputeFusedFootRot(bodyRot, eFwd, eRight, isLeftHandBone: true, rFootPitch, pointAlongShin: fbRot);
                    }
                    if (s.hasLegIkData)
                    {
                        copyUsingNewIK = true;
                        targetBodyRot = s.legIkBodyInitRot;
                        localLeftElbowDir = s.legIkLeftElbowDir;
                        localRightElbowDir = s.legIkRightElbowDir;
                        upperArm1 = PackRelativePos16(s.legIkLeftElbowDir);
                        upperArm2 = PackRelativePos16(s.legIkRightElbowDir);
                    }
                    else
                    {
                        copyUsingNewIK = false;
                    }
                    handPosition = 0;
                    fullPose = true;
                }
                else
                {
                    if (s.betaUnlocked && s.betaMirrorDancers && (Slot % 2 == 1))
                    {
                        V3 oldL = ef.LHandPos;
                        V3 oldR = ef.RHandPos;
                        ef.LHandPos = new V3(-oldR.x, oldR.y, oldR.z);
                        ef.RHandPos = new V3(-oldL.x, oldL.y, oldL.z);
                        Q4 oldLr = ef.LHandRot;
                        Q4 oldRr = ef.RHandRot;
                        ef.LHandRot = new Q4 { x = oldRr.x, y = -oldRr.y, z = -oldRr.z, w = oldRr.w };
                        ef.RHandRot = new Q4 { x = oldLr.x, y = -oldLr.y, z = -oldLr.z, w = oldLr.w };
                    }
                    emoteActive = true;
                    bool isConcertSingle = activeEmoteClip.IsConcertEvent;
                    bool isAnchoredSingle = isConcertSingle || s.leggedEmotesAtSpawn;
                    if (isAnchoredSingle && s.hasConcertAnchor && float.IsFinite(s.concertAnchorPos.x)
                        && float.IsFinite(s.concertAnchorPos.y) && float.IsFinite(s.concertAnchorPos.z))
                    {
                        float cgY = float.IsFinite(s.concertAnchorGroundY) ? s.concertAnchorGroundY : (s.concertAnchorPos.y - 1.18f);
                        pose = new V3(s.concertAnchorPos.x, cgY + 1.18f, s.concertAnchorPos.z);
                        if (float.IsFinite(s.concertAnchorYaw))
                        {
                            yaw = s.concertAnchorYaw;
                            haveForcedYaw = true;
                            forcedYaw = yaw;
                        }
                    }
                    if (isBodyGrabbed)
                    {
                        // Anchor emote around grabbed root and compose dance tilt onto user-held orientation
                        emoteWorldOffset = default;
                        bodyRot = RigMath.Normalize(RigMath.Mul(customBodyRot, ef.BodyRot));
                    }
                    else
                    {
                        Q4 facing = RigMath.FromYawDeg(yaw);
                        V3 effOff = ef.BodyOffset;
                        if (isAnchoredSingle && activeEmoteClip.Frames != null && activeEmoteClip.Frames.Length > 0)
                        {
                            effOff = new V3(
                                effOff.x - activeEmoteClip.Frames[0].BodyOffset.x,
                                effOff.y,
                                effOff.z - activeEmoteClip.Frames[0].BodyOffset.z);
                        }
                        emoteWorldOffset = RigMath.Rotate(facing, effOff);
                        if (s.mode == 82 && !activeEmoteClip.HasFullBodyRotation)
                            emoteWorldOffset = new V3(emoteWorldOffset.x, Math.Max(-0.18f, emoteWorldOffset.y), emoteWorldOffset.z);
                        bodyRot = RigMath.Normalize(RigMath.Mul(facing, ef.BodyRot));
                    }
                    headRot = ef.HeadRot;
                    if (activeEmoteClip.UsesRawConcertHands)
                    {
                        BotFormationCoordinator.ResolveConcertHandPose(
                            bodyRot, ef.LHandPos, ef.LHandRot, ef.RHandPos, ef.RHandRot, animSampleTime,
                            out lHandPos, out lHandRot, out rHandPos, out rHandRot);
                    }
                    else
                    {
                        lHandPos = ef.LHandPos;
                        lHandRot = ef.LHandRot;
                        rHandPos = ef.RHandPos;
                        rHandRot = ef.RHandRot;
                    }
                    copyUsingNewIK = false;
                    var activeEmoteDef = (s.emote >= 0 && s.emote < FortniteEmoteCatalog.All.Count)
                        ? FortniteEmoteCatalog.All[s.emote]
                        : null;
                    handPosition = ResolveEmoteHandPosition(activeEmoteDef, ef, animSampleTime);
                    fullPose = true;
                }
                }
            }
        }

        if (emoteActive != lastEmoteActive)
        {
            immediateEmotePush = true;
            lastEmoteActive = emoteActive;
        }

        // Preserve posed arms/hands after grab release or during live hand grabbing.
        if (hasCustomLeftHand && (isLeftHandGrabbed || (!s.copyMovement && !emoteActive)))
        {
            lHandPos = customLHandPos;
            lHandRot = customLHandRot;
            fullPose = true;
        }
        if (hasCustomRightHand && (isRightHandGrabbed || (!s.copyMovement && !emoteActive)))
        {
            rHandPos = customRHandPos;
            rHandRot = customRHandRot;
            fullPose = true;
        }

        bool lockLowerLimbRole = formationPose.HasValue && formationPose.Value.IsLowerLimbRole;

        // Whole-body orientation & Spaz (disabled while actively grabbed, emoting, or lower-limb leg bot).
        if (!isBodyGrabbed && !emoteActive && !lockLowerLimbRole)
            ApplyBodyPoseOverride(s, dt);

        // ii's Stupid Menu Rig Pose presets (1..19 including Rec Room, Still Beyblade, Auto-Griddy, Climbs, Funny Run)
        if (!isBodyGrabbed && !emoteActive && !lockLowerLimbRole)
            ApplyRigPosePreset(s, now, dt);
        else
            hasStillBeybladeAnchor = false;

        // Enforce ground contact for all non-flying modes, body poses, and rig poses (except during flight/jumps/flips).
        EnforceGroundContact(s, visLevel);

        // Clear rope / moving surface flags whenever outside modes 103 / 104 (preserve Mode 120 native hold weld)
        if (s.mode != 103 && !(s.mode == 120 && activeRopeIsPhotonView))
        {
            activeRopeId = -1;
            activeRopeIsBody = false;
            activeRopeIsPhotonView = false;
        }
        if (s.mode != 104) activeSurfaceId = -1;

        // Unmodded-visible Hoverboard, Monke Face, Expressive Elbow IK, and High-Five/Fist-Bump FX
        ApplyVanillaShowmanshipPose(s, now, hasTargetPose, targetPose);

        // Feature 8: Flip Trick (1-second 360-deg backflip / frontflip / barrel roll)
        if (s.flipSeq > 0 && s.flipSeq != lastFlipSeq)
        {
            lastFlipSeq = s.flipSeq;
            flipActive = true;
            flipStartTime = now;
            activeFlipStyle = Math.Clamp(s.flipStyle, 0, 3);
        }
        if (flipActive && !isBodyGrabbed)
        {
            float ft = (float)((now - flipStartTime) / 1.0);
            if (ft >= 1.0f || ft < 0f)
            {
                flipActive = false;
            }
            else
            {
                pose = new V3(pose.x, pose.y + (float)Math.Sin(ft * Math.PI) * 0.95f, pose.z);
                Q4 baseRot = fullPose ? bodyRot : RigMath.FromYawDeg(yaw);
                Q4 flipQ = activeFlipStyle <= 1
                    ? RigMath.FromUnityEulerDeg((activeFlipStyle == 0 ? -360f : 360f) * ft, 0f, 0f)
                    : RigMath.FromUnityEulerDeg(0f, 0f, (activeFlipStyle == 2 ? 360f : -360f) * ft);
                bodyRot = RigMath.Normalize(RigMath.Mul(baseRot, flipQ));
                copyUsingNewIK = false;
                fullPose = true;
            }
        }

        if (ragdollActive && !isBodyGrabbed)
        {
            StepRagdollLimbs(s, dt, now);
        }
        else if (now < vibrateUntil && !isBodyGrabbed)
        {
            float jx = (float)Math.Sin(now * 83.0 + Slot * 1.7) * 0.12f;
            float jy = (float)Math.Cos(now * 97.0 + Slot * 2.3) * 0.12f;
            float jz = (float)Math.Sin(now * 71.0 + Slot * 0.9) * 0.10f;
            lHandPos = new V3(lHandPos.x + jx, lHandPos.y + jy, lHandPos.z + jz);
            rHandPos = new V3(rHandPos.x - jx, rHandPos.y - jy, rHandPos.z + jz);
            headRot = RigMath.FromUnityEulerDeg(
                (float)Math.Sin(now * 91.0 + Slot) * 28f,
                (float)Math.Cos(now * 79.0 + Slot) * 28f,
                (float)Math.Sin(now * 107.0 + Slot) * 22f);
            fullPose = true;
            copyUsingNewIK = false;
        }

        // Finger hand gestures (Open, Fist/Grip, Point, Thumbs Up, Finger Gun, Wave)
        if (!ragdollActive)
            ApplyHandGesture(s, now);

        // Owl / Eye Contact head look-at (skipped if manually twisting, holding snapped neck, ragdoll, or lower-limb hidden head)
        bool lockHiddenHead = formationPose.HasValue && formationPose.Value.IsLowerLimbRole;
        if (!ragdollActive && s.owlStareMode > 0 && s.headPoseMode == 0 && !emoteActive && !isHeadGrabbed && !hasCustomHeadRot && !lockHiddenHead)
            ApplyOwlStare(s, hasTargetPose, targetPose, now);

        // Preserve posed/snapped neck rotation after grab release or during live head grabbing.
        if (!ragdollActive && hasCustomHeadRot && !lockHiddenHead && (isHeadGrabbed || (!s.copyMovement && !emoteActive)))
        {
            headRot = customHeadRot;
            fullPose = true;
            copyUsingNewIK = false;
        }

        // Head rotation & Spaz (disabled while actively grabbing head, ragdoll, or on hidden lower-limb heads).
        if (!ragdollActive && !isHeadGrabbed)
            ApplyHeadPoseOverride(s, now, dt, lockHiddenHead);

        if (tagOverride.HasValue && tagOverride.Value.Active)
        {
            var ov = tagOverride.Value;
            if (ov.BodyWarp)
            {
                pose = ov.Pos;
                bodyRot = RigMath.Normalize(ov.BodyRot);
                headRot = RigMath.Identity;
                rHandPos = ov.RHandPos;
                rHandRot = ov.RHandRot;
                fullPose = true;
                copyUsingNewIK = false;
                hasPositioned = true;
                teleportSendsRemaining = Math.Max(teleportSendsRemaining, 1);
            }
            else
            {
                // Bot Flick Tag: keep body in place, reach right hand straight to target
                rHandPos = ov.RHandPos;
                rHandRot = ov.RHandRot;
                fullPose = true;
                copyUsingNewIK = false;
            }
            if (ov.ForceImmediateSerialize)
            {
                forceTagImmediateSerialize = true;
                forceTagTeleportSerialize = ov.BodyWarp;
            }
        }

        if (s.mode != 45 && s.mode != 46)
            hasAiStandAnchor = false;
        latestSlotPoses[Slot] = pose;
    }

    private void ApplyRigPosePreset(BotState s, double now, float dt)
    {
        int preset = Math.Clamp(s.rigPosePreset, 0, 19);
        if (preset != 15) hasStillBeybladeAnchor = false;
        if (preset == 0) return;

        switch (preset)
        {
            case 1: // T-Pose
                lHandPos = new V3(-1.0f, 0.05f, 0.0f);
                lHandRot = RigMath.Identity;
                rHandPos = new V3(1.0f, 0.05f, 0.0f);
                rHandRot = RigMath.Identity;
                headRot = RigMath.Identity;
                break;
            case 2: // Helicopter
                rigPoseSpinAngle = (rigPoseSpinAngle + dt * 540f) % 360f;
                bodyRot = RigMath.FromYawDeg(rigPoseSpinAngle);
                pose = new V3(pose.x, pose.y + 0.40f + (float)Math.Sin(now * 5.0) * 0.15f, pose.z);
                lHandPos = new V3(-1.0f, 0.08f, 0.0f);
                lHandRot = RigMath.Identity;
                rHandPos = new V3(1.0f, 0.08f, 0.0f);
                rHandRot = RigMath.Identity;
                break;
            case 3: // Beyblade
                rigPoseSpinAngle = (rigPoseSpinAngle + dt * 780f) % 360f;
                bodyRot = RigMath.FromUnityEulerDeg(8f, rigPoseSpinAngle, 0f);
                lHandPos = new V3(-0.95f, 0.02f, 0.0f);
                lHandRot = RigMath.FromUnityEulerDeg(0f, 0f, -15f);
                rHandPos = new V3(0.95f, 0.02f, 0.0f);
                rHandRot = RigMath.FromUnityEulerDeg(0f, 0f, 15f);
                break;
            case 4: // Fan
                {
                    float a = (float)(now * 16.0);
                    lHandPos = new V3(-0.30f, (float)Math.Sin(a) * 0.75f, (float)Math.Cos(a) * 0.75f);
                    rHandPos = new V3(0.30f, -(float)Math.Sin(a) * 0.75f, -(float)Math.Cos(a) * 0.75f);
                    lHandRot = RigMath.Identity;
                    rHandRot = RigMath.Identity;
                }
                break;
            case 5: // Spaz Arms
                lHandRot = BotPosePhysics.RandomUniformQuaternion(rng);
                rHandRot = BotPosePhysics.RandomUniformQuaternion(rng);
                {
                    V3 lf = RigMath.Rotate(lHandRot, new V3(0f, 0f, 1.15f));
                    V3 rf = RigMath.Rotate(rHandRot, new V3(0f, 0f, 1.15f));
                    lHandPos = new V3(-0.22f + lf.x, -0.05f + lf.y, 0.20f + lf.z);
                    rHandPos = new V3(0.22f + rf.x, -0.05f + rf.y, 0.20f + rf.z);
                }
                break;
            case 6: // Chicken Rig
                {
                    float flap = (float)Math.Sin(now * 14.0) * 0.18f;
                    lHandPos = new V3(-0.24f - Math.Abs(flap), -0.25f + flap, 0.05f);
                    rHandPos = new V3(0.24f + Math.Abs(flap), -0.25f + flap, 0.05f);
                    lHandRot = RigMath.FromUnityEulerDeg(0f, 0f, -55f);
                    rHandRot = RigMath.FromUnityEulerDeg(0f, 0f, 55f);
                }
                break;
            case 7: // Paralyze Rig
                lHandPos = new V3(-0.08f, -0.03f, 0.04f);
                rHandPos = new V3(0.08f, -0.03f, 0.04f);
                lHandRot = RigMath.FromUnityEulerDeg(0f, 180f, 180f);
                rHandRot = RigMath.FromUnityEulerDeg(0f, 180f, 180f);
                break;
            case 8: // Decapitate Head
                headRot = RigMath.FromUnityEulerDeg(160f, 90f, 0f);
                break;
            case 9: // Spider Crawl (hugs floor surface)
                {
                    float ph = (float)(now * 14.0 + Slot * 1.3);
                    bodyRot = RigMath.FromUnityEulerDeg(72f, yaw, (float)Math.Sin(ph) * 6f);
                    pose = new V3(pose.x, TryResolveSurfaceY(s, out float spiderSurf) ? (spiderSurf + 0.26f) : (pose.y - 0.26f), pose.z);
                    lHandPos = new V3(-0.44f, -0.34f + Math.Max(0f, (float)Math.Sin(ph)) * 0.16f, 0.25f + (float)Math.Cos(ph) * 0.26f);
                    rHandPos = new V3(0.44f, -0.34f + Math.Max(0f, -(float)Math.Sin(ph)) * 0.16f, 0.25f - (float)Math.Cos(ph) * 0.26f);
                    lHandRot = RigMath.FromUnityEulerDeg(35f, 0f, -25f);
                    rHandRot = RigMath.FromUnityEulerDeg(35f, 0f, 25f);
                }
                break;
            case 10: // Crawling Rig (hugs floor surface)
                {
                    float ph = (float)(now * 7.0 + Slot);
                    bodyRot = RigMath.FromUnityEulerDeg(82f, yaw, 0f);
                    pose = new V3(pose.x, TryResolveSurfaceY(s, out float crawlSurf) ? (crawlSurf + 0.20f) : (pose.y - 0.32f), pose.z);
                    lHandPos = new V3(-0.28f, -0.36f + Math.Max(0f, (float)Math.Sin(ph)) * 0.10f, 0.32f + (float)Math.Cos(ph) * 0.22f);
                    rHandPos = new V3(0.28f, -0.36f + Math.Max(0f, -(float)Math.Sin(ph)) * 0.10f, 0.32f - (float)Math.Cos(ph) * 0.22f);
                    lHandRot = RigMath.FromUnityEulerDeg(20f, 0f, -12f);
                    rHandRot = RigMath.FromUnityEulerDeg(20f, 0f, 12f);
                }
                break;
            case 11: // Bellydance
                {
                    float t = (float)(now * 8.0 + Slot * 0.7);
                    bodyRot = RigMath.FromUnityEulerDeg((float)Math.Sin(t) * 8f, yaw + (float)Math.Sin(t * 0.5f) * 18f, (float)Math.Sin(t) * 18f);
                    lHandPos = new V3(-0.42f - (float)Math.Sin(t) * 0.08f, 0.20f + (float)Math.Cos(t) * 0.12f, 0.18f);
                    rHandPos = new V3(0.42f - (float)Math.Sin(t) * 0.08f, 0.20f - (float)Math.Cos(t) * 0.12f, 0.18f);
                    lHandRot = RigMath.FromUnityEulerDeg(0f, 0f, 35f);
                    rHandRot = RigMath.FromUnityEulerDeg(0f, 0f, -35f);
                }
                break;
            case 12: // Butt Head
                bodyRot = RigMath.FromUnityEulerDeg(28f, yaw, 0f);
                headRot = RigMath.FromUnityEulerDeg(165f, 0f, 0f);
                lHandPos = new V3(-0.24f, -0.30f, -0.20f);
                rHandPos = new V3(0.24f, -0.30f, -0.20f);
                lHandRot = RigMath.Identity;
                rHandRot = RigMath.Identity;
                break;
            case 13: // Minecraft Walk
                {
                    float sw = (float)Math.Sin(now * 6.0 + Slot);
                    bodyRot = RigMath.FromYawDeg(yaw);
                    headRot = RigMath.Identity;
                    lHandPos = new V3(-0.25f, -0.52f, sw * 0.45f);
                    rHandPos = new V3(0.25f, -0.52f, -sw * 0.45f);
                    lHandRot = RigMath.Identity;
                    rHandRot = RigMath.Identity;
                }
                break;
            case 14: // Rec Room / Semi-Full Body Pose
                {
                    float t = (float)(now * 3.2 + Slot * 0.4);
                    float bob = Math.Abs((float)Math.Sin(t)) * 0.06f;
                    float rrBaseY = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float rrSurf)) ? (rrSurf + StandingRigHeight) : pose.y;
                    pose = new V3(pose.x, rrBaseY + bob, pose.z);
                    bodyRot = RigMath.FromUnityEulerDeg((float)Math.Sin(t) * 4f, yaw, (float)Math.Cos(now * 2.4 + Slot * 0.4) * 5f);
                    headRot = RigMath.FromUnityEulerDeg((float)Math.Sin(t * 0.7f) * 5f, 0f, 0f);
                    lHandPos = new V3(-0.32f, -0.14f + (float)Math.Sin(t) * 0.06f, 0.34f);
                    rHandPos = new V3(0.32f, -0.14f - (float)Math.Sin(t) * 0.06f, 0.34f);
                    lHandRot = RigMath.FromUnityEulerDeg(18f, 0f, -12f);
                    rHandRot = RigMath.FromUnityEulerDeg(18f, 0f, 12f);
                }
                break;
            case 15: // Still Beyblade (locks position in place while rapidly spinning on vertical axis)
                {
                    if (!hasStillBeybladeAnchor)
                    {
                        float sbY = HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sbSurf0) ? (sbSurf0 + StandingRigHeight) : pose.y;
                        stillBeybladeAnchor = new V3(pose.x, sbY, pose.z);
                        hasStillBeybladeAnchor = true;
                    }
                    else if (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float sbSurfLive))
                    {
                        stillBeybladeAnchor = new V3(stillBeybladeAnchor.x, sbSurfLive + StandingRigHeight, stillBeybladeAnchor.z);
                    }
                    pose = stillBeybladeAnchor;
                    rigPoseSpinAngle = (rigPoseSpinAngle + dt * 780f) % 360f;
                    bodyRot = RigMath.FromYawDeg(rigPoseSpinAngle);
                    headRot = RigMath.Identity;
                    lHandPos = new V3(-1.0f, 0.02f, 0.0f);
                    rHandPos = new V3(1.0f, 0.02f, 0.0f);
                    lHandRot = RigMath.Identity;
                    rHandRot = RigMath.Identity;
                }
                break;
            case 16: // Auto-Griddy March
                {
                    double yr = yaw * Math.PI / 180.0;
                    float fwdX = (float)Math.Sin(yr);
                    float fwdZ = (float)Math.Cos(yr);
                    float ny = (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float grSurf))
                        ? (grSurf + StandingRigHeight)
                        : (HasValidSlotFloor(s) ? ResolveEffectiveFloorY(s) : pose.y);
                    pose = new V3(
                        Math.Clamp(pose.x + fwdX * 4.2f * dt, -900f, 900f),
                        ny,
                        Math.Clamp(pose.z + fwdZ * 4.2f * dt, -900f, 900f));
                    float t = (float)(now * 6.0 + Slot * 0.3);
                    float zSwing = 0.50f * (float)Math.Cos(t);
                    float ySwing = -0.50f * Math.Abs((float)Math.Sin(t));
                    bodyRot = RigMath.FromYawDeg(yaw);
                    headRot = RigMath.Identity;
                    lHandPos = new V3(-0.33f, ySwing, zSwing);
                    rHandPos = new V3(0.33f, ySwing, zSwing);
                    lHandRot = RigMath.Identity;
                    rHandRot = RigMath.Identity;
                }
                break;
            case 17: // Auto-Pinch-Climb
                {
                    float t = (float)(now * 10.0 + Slot * 0.5);
                    float cx = 0.40f + (float)Math.Cos(t) * 0.35f;
                    float cy = (float)Math.Sin(t) * 0.55f;
                    bodyRot = RigMath.FromYawDeg(yaw);
                    headRot = RigMath.Identity;
                    lHandPos = new V3(-cx, cy, 0.65f);
                    rHandPos = new V3(cx, cy, 0.65f);
                    lHandRot = RigMath.Identity;
                    rHandRot = RigMath.Identity;
                }
                break;
            case 18: // Auto-Elevator-Climb
                {
                    float t = (float)(now * 10.0 + Slot * 0.5);
                    bodyRot = RigMath.FromYawDeg(yaw);
                    headRot = RigMath.Identity;
                    lHandPos = new V3(-0.24f, -0.32f, 0.14f);
                    rHandPos = new V3(0.40f + (float)Math.Cos(t) * 0.35f, (float)Math.Sin(t) * 0.55f, 0.65f);
                    lHandRot = RigMath.Identity;
                    rHandRot = RigMath.Identity;
                }
                break;
            case 19: // Auto-Funny-Run
                {
                    float t = (float)(now * 22.0 + Slot * 0.4);
                    bodyRot = RigMath.FromUnityEulerDeg(8f, yaw, 0f);
                    headRot = RigMath.Identity;
                    rHandPos = new V3(-0.05f, Math.Max(-0.52f, -0.45f - (float)Math.Sin(t) * 0.16f), (float)Math.Cos(t) * 0.14f);
                    lHandPos = new V3(0.05f, Math.Max(-0.52f, -0.45f - (float)Math.Sin(t + Math.PI) * 0.16f), (float)Math.Cos(t + Math.PI) * 0.14f);
                    lHandRot = RigMath.Identity;
                    rHandRot = RigMath.Identity;
                }
                break;
        }
        copyUsingNewIK = false;
        fullPose = true;
    }

    private void ApplyHandGesture(BotState s, double now)
    {
        if (s.handGesture <= 0) return;
        handPosition = GestureToHandPosition(s.handGesture);
        if (rideRightGrabbable)
            handPosition = (handPosition / 1000) * 1000 + BotFormationCoordinator.HandClosedRight;
        if (rideLeftGrabbable)
            handPosition = (handPosition % 1000) + BotFormationCoordinator.HandClosedLeft;
        if (s.handGesture == 5 && !emoteActive && !isRightHandGrabbed && !rideRightGrabbable && s.rigPosePreset == 0)
        {
            float waveX = 0.36f + (float)Math.Sin(now * 10.0) * 0.14f;
            rHandPos = new V3(waveX, 0.34f, 0.22f);
            rHandRot = RigMath.FromUnityEulerDeg(0f, 0f, (float)Math.Sin(now * 10.0) * 25f);
            copyUsingNewIK = false;
            fullPose = true;
        }
    }

    private void ApplyOwlStare(BotState s, bool hasTargetPose, RigPose targetPose, double now)
    {
        V3 gazePos = default;
        if (s.owlStareMode == 3)
        {
            // Eye Contact Only: snap eye contact toward whichever non-bot player is currently looking directly at this bot.
            float bestDistSq = float.MaxValue;
            bool foundWatcher = false;
            var lobbyPoses = LobbyTracker.GetAllNonBotLatestPoses(now, 4.0);
            int myActor = ActorNumber;
            for (int i = 0; i < lobbyPoses.Count; i++)
            {
                var (actorNr, _, p) = lobbyPoses[i];
                if (myActor > 0 && actorNr == myActor) continue;
                if (IsTargetLookingAtBot(p.BodyPos, p.BodyRot, p.HeadRot, pose, 0.72f))
                {
                    float dSq = BotPosePhysics.Distance(p.BodyPos, pose);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        gazePos = p.BodyPos;
                        foundWatcher = true;
                    }
                }
            }
            if (!foundWatcher && s.poseValid &&
                IsTargetLookingAtBot(s.bodyPos, s.bodyRot, s.headRot, pose, 0.72f))
            {
                gazePos = s.bodyPos;
                foundWatcher = true;
            }
            if (!foundWatcher)
            {
                headRot = RigMath.FromUnityEulerDeg(14f, 54f + 10f * (float)Math.Sin(now * 0.8 + Slot), 0f);
                fullPose = true;
                return;
            }
        }
        else if (s.owlStareMode == 4)
        {
            // Stare At Gun: lock onto the gun's live aimed world point (fallback to anchorPos).
            if (IsValidMapFloat(s.starePoint.x) && IsValidMapFloat(s.starePoint.y) && IsValidMapFloat(s.starePoint.z) &&
                (Math.Abs(s.starePoint.x) > 0.001f || Math.Abs(s.starePoint.y) > 0.001f || Math.Abs(s.starePoint.z) > 0.001f))
                gazePos = s.starePoint;
            else if (hasTargetPose)
                gazePos = targetPose.BodyPos;
            else
                return;
        }
        else if (s.owlStareMode == 5)
        {
            // Stare At All: each bot locks onto a distinct lobby player (round-robin by actorNr).
            var lobbyPoses = LobbyTracker.GetAllNonBotLatestPoses(now, 5.0);
            int myActor = ActorNumber;
            lobbyPoses.RemoveAll(e => myActor > 0 && e.ActorNumber == myActor);
            if (lobbyPoses.Count > 0)
            {
                lobbyPoses.Sort((a, b) => a.ActorNumber.CompareTo(b.ActorNumber));
                gazePos = lobbyPoses[Math.Abs(Slot) % lobbyPoses.Count].Pose.BodyPos;
            }
            else if (hasTargetPose)
                gazePos = targetPose.BodyPos;
            else if (Math.Abs(s.pos.x) > 0.001f || Math.Abs(s.pos.z) > 0.001f)
                gazePos = s.pos;
            else
                return;
        }
        else if (s.owlStareMode == 2 && LobbyTracker.TryGetNearestPlayer(pose, out var nearest, out _, 0.01))
            gazePos = nearest.BodyPos;
        else if (hasTargetPose)
            gazePos = targetPose.BodyPos;
        else if (Math.Abs(s.pos.x) > 0.001f || Math.Abs(s.pos.z) > 0.001f)
            gazePos = s.pos;
        else
            return;

        V3 worldDir = new V3(gazePos.x - pose.x, gazePos.y - pose.y, gazePos.z - pose.z);
        float lenSq = worldDir.x * worldDir.x + worldDir.y * worldDir.y + worldDir.z * worldDir.z;
        if (lenSq < 0.0004f) return;

        Q4 curBody = fullPose ? bodyRot : (hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw));
        V3 localDir = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(curBody)), worldDir);
        headRot = RigMath.LookRotation(localDir);
        fullPose = true;
    }

    private const float StandingRigHeight = 0.56f;
    private const float BallRigHeight = 0.29f;
    private const float FlatRigHeight = 0.20f;

    private static bool IsValidMapFloat(float v) => float.IsFinite(v) && v > -90000f;

    /// <summary>True when the bot's active mode, rig pose, or height offset is meant to fly/hover/stack in the air.</summary>
    internal static bool IsFlyingModeOrPose(BotState s)
    {
        if (s == null) return false;
        if (s.mode is 2 or 4 or 8 or 9 or 10 or 11 or 15 or 16 or 18 or 22 or 24 or 25 or 26 or 36 or 39 or 41 or 44 or 56 or 57 or 58 or 64 or 70 or 73 or 75 or 103 or 104)
            return true;
        if (s.rigPosePreset == 2) // Helicopter rig pose
            return true;
        if (s.mode == 2 && s.orbitYOffset > 0.15f)
            return true;
        if (s.copyMovement || s.rigRecMode == 2)
            return true;
        return false;
    }

    private bool HasLiveMapSurface(BotState s) =>
        (s != null && s.slotSurfaceY != null && Slot >= 0 && Slot < s.slotSurfaceY.Length && IsValidMapFloat(s.slotSurfaceY[Slot])) ||
        (s != null && s.slotFloorY != null && Slot >= 0 && Slot < s.slotFloorY.Length && IsValidMapFloat(s.slotFloorY[Slot])) ||
        !float.IsNaN(currentSurfaceY);

    private void EnforceGroundContact(BotState s, float visLevel)
    {
        if (s == null || IsFlyingModeOrPose(s) || travisUndergroundHidden) return;
        if (isBodyGrabbed || physicsActive || suspendedInAir || hasManualPlacedPos || s.grab != 0 || s.freezeBots) return;
        if (BotFormationCoordinator.IsFormationMode(s.mode)) return; // handled by BotFormationCoordinator ground logic
        if (s.mode is 35 or 42 or 47 or 55 or 66 or 67 or 68 or 94 or 95 or 96 or 97 or 98 or 99 or 100) return; // Party/Ghost/Concert/Beta modes manage their own ground + vertical motion
        if (s.visualizer > 0 && visLevel > 0.02f) return;
        if (!HasLiveMapSurface(s) || !TryResolveSurfaceY(s, out float surfY)) return;

        bool shrinkActive = IsTrainShrinkActive(s);
        float standH = (shrinkActive ? Math.Clamp(s.trainScale > 0.05f ? s.trainScale : 0.38f, 0.15f, 0.90f) : 1.0f) * StandingRigHeight;
        float flatH = (shrinkActive ? Math.Clamp(s.trainScale > 0.05f ? s.trainScale : 0.38f, 0.15f, 0.90f) : 1.0f) * FlatRigHeight;
        float invStandH = (shrinkActive ? Math.Clamp(s.trainScale > 0.05f ? s.trainScale : 0.38f, 0.15f, 0.90f) : 1.0f) * 0.36f;

        V3 bodyUp = fullPose ? RigMath.Rotate(RigMath.Normalize(bodyRot), new V3(0f, 1f, 0f)) : new V3(0f, 1f, 0f);
        float targetY;
        if (s.rigPosePreset == 9)
        {
            targetY = surfY + 0.26f * (shrinkActive ? Math.Clamp(s.trainScale > 0.05f ? s.trainScale : 0.38f, 0.15f, 0.90f) : 1.0f); // Spider Crawl
        }
        else if (s.rigPosePreset == 10 || s.bodyPoseMode is 2 or 3 or 4 or 5)
        {
            targetY = surfY + flatH; // Crawling Rig / FaceDown / FlatOnBack / Sideways
        }
        else if (s.bodyPoseMode is 1 or 10 || s.mode == 43)
        {
            targetY = surfY + invStandH; // UpsideDown / UpsideDownSpin / Inverted Chaos Mirror (head touches floor)
        }
        else if (s.mode == 37 && fullPose && bodyUp.y < -0.5f)
        {
            targetY = surfY + invStandH; // Freeze-Dance upside-down frozen bot
        }
        else if (s.bodyPoseMode is 6 or 7 or 9 or 12 || Math.Abs(s.bodyPitch) > 10f || Math.Abs(s.bodyRoll) > 10f)
        {
            // Orientation-aware ground contact for tilted/spinning/spazzing torsos
            targetY = bodyUp.y >= 0f
                ? surfY + flatH + (standH - flatH) * bodyUp.y
                : surfY + flatH + (invStandH - flatH) * (-bodyUp.y);
        }
        else
        {
            targetY = surfY + standH;
        }

        if (walkSimActive)
        {
            pose = new V3(pose.x, Math.Clamp(pose.y, surfY + flatH, surfY + standH + 0.14f), pose.z);
        }
        else if (s.rigPosePreset == 14)
        {
            // Rec Room gentle bob above ground contact height
            pose = new V3(pose.x, Math.Clamp(pose.y, targetY, targetY + 0.08f), pose.z);
        }
        else
        {
            pose = new V3(pose.x, targetY, pose.z);
        }

        if (emoteActive && !isBodyGrabbed && pose.y + emoteWorldOffset.y < surfY + flatH)
        {
            emoteWorldOffset = new V3(emoteWorldOffset.x, (surfY + flatH) - pose.y, emoteWorldOffset.z);
        }
    }

    private bool HasValidSlotFloor(BotState s) =>
        s != null && s.slotFloorY != null && Slot >= 0 && Slot < s.slotFloorY.Length && IsValidMapFloat(s.slotFloorY[Slot]);

    private bool TryResolveSurfaceY(BotState s, out float surfaceY)
    {
        if (s != null && s.slotSurfaceY != null && Slot >= 0 && Slot < s.slotSurfaceY.Length && IsValidMapFloat(s.slotSurfaceY[Slot]))
        {
            currentSurfaceY = s.slotSurfaceY[Slot];
            surfaceY = currentSurfaceY;
            return true;
        }
        if (s != null && s.slotFloorY != null && Slot >= 0 && Slot < s.slotFloorY.Length && IsValidMapFloat(s.slotFloorY[Slot]))
        {
            surfaceY = s.slotFloorY[Slot] - StandingRigHeight;
            return true;
        }
        if (!float.IsNaN(currentSurfaceY))
        {
            surfaceY = currentSurfaceY;
            return true;
        }
        surfaceY = currentFloorY - StandingRigHeight;
        return false;
    }

    private float ResolvePhysicsFloorY(BotState s)
    {
        if (s != null && s.slotSurfaceY != null && Slot >= 0 && Slot < s.slotSurfaceY.Length && IsValidMapFloat(s.slotSurfaceY[Slot]))
        {
            currentSurfaceY = s.slotSurfaceY[Slot];
            return currentSurfaceY + BallRigHeight;
        }
        if (!float.IsNaN(currentSurfaceY))
            return currentSurfaceY + BallRigHeight;
        return ResolveEffectiveFloorY(s);
    }

    private float ResolveEffectiveFloorY(BotState s)
    {
        if (s != null && s.slotFloorY != null && Slot >= 0 && Slot < s.slotFloorY.Length && IsValidMapFloat(s.slotFloorY[Slot]))
            currentFloorY = s.slotFloorY[Slot];
        if (s != null && s.slotSurfaceY != null && Slot >= 0 && Slot < s.slotSurfaceY.Length && IsValidMapFloat(s.slotSurfaceY[Slot]))
            currentSurfaceY = s.slotSurfaceY[Slot];
        return currentFloorY;
    }

    private V3 ResolveEffectiveGroundNormal(BotState s)
    {
        if (s != null && s.slotGroundNormal != null && Slot >= 0 && Slot < s.slotGroundNormal.Length)
        {
            V3 n = s.slotGroundNormal[Slot];
            if (IsValidMapFloat(n.x) && IsValidMapFloat(n.y) && IsValidMapFloat(n.z))
            {
                float lenSq = n.x * n.x + n.y * n.y + n.z * n.z;
                if (lenSq > 0.1f && n.y > 0.15f)
                {
                    float inv = 1f / (float)Math.Sqrt(lenSq);
                    currentGroundNormal = new V3(n.x * inv, n.y * inv, n.z * inv);
                }
            }
        }
        return currentGroundNormal;
    }

    private void StepPhysics(BotState s, float dt)
    {
        float step = Math.Clamp(dt, 0f, 0.1f);
        if (step <= 0f) return;

        float effFloorY = ResolvePhysicsFloorY(s);
        V3 gNorm = ResolveEffectiveGroundNormal(s);
        float slopeSin = (float)Math.Sqrt(gNorm.x * gNorm.x + gNorm.z * gNorm.z);

        // Priority 1: Live Unity 6 Rigidbody + SphereCollider physics proxy.
        if (physicsEpoch > 0 &&
            s.slotPhysEpoch != null && Slot >= 0 && Slot < s.slotPhysEpoch.Length && s.slotPhysEpoch[Slot] == physicsEpoch &&
            s.slotPhysPos != null && Slot < s.slotPhysPos.Length)
        {
            V3 pPos = s.slotPhysPos[Slot];
            if (IsValidMapFloat(pPos.x) && IsValidMapFloat(pPos.y) && IsValidMapFloat(pPos.z))
            {
                pose = new V3(
                    Math.Clamp(pPos.x, -900f, 900f),
                    Math.Clamp(pPos.y + 0.04f, -900f, 900f), // 0.25m sphere radius + 0.04m torso offset = 0.29m grounded height
                    Math.Clamp(pPos.z, -900f, 900f));

                if (s.slotPhysRot != null && Slot < s.slotPhysRot.Length)
                {
                    Q4 pRot = s.slotPhysRot[Slot];
                    float qSq = pRot.x * pRot.x + pRot.y * pRot.y + pRot.z * pRot.z + pRot.w * pRot.w;
                    if (qSq > 0.01f && float.IsFinite(qSq))
                    {
                        customBodyRot = RigMath.Normalize(pRot);
                        hasCustomBodyRot = true;
                        bodyRot = customBodyRot;
                    }
                }

                if (s.slotPhysVel != null && Slot < s.slotPhysVel.Length)
                {
                    V3 pVel = s.slotPhysVel[Slot];
                    if (float.IsFinite(pVel.x) && float.IsFinite(pVel.y) && float.IsFinite(pVel.z))
                        velocity = pVel;
                }

                if (s.slotPhysSettled != null && Slot < s.slotPhysSettled.Length && s.slotPhysSettled[Slot] != 0)
                {
                    velocity = default;
                    physicsActive = false;
                    suspendedInAir = false;
                    holeSettleTimer = 0f;
                    hasHoleSettleAnchor = false;
                }
                else
                {
                    suspendedInAir = pose.y > effFloorY + 0.08f;
                }
                return;
            }
        }

        // Priority 2: Standalone / fallback Unity map wall/slope/ceiling/ground collision response (fixed 3D normal!).
        if (s.slotCollidedPos != null && Slot >= 0 && Slot < s.slotCollidedPos.Length)
        {
            V3 cPos = s.slotCollidedPos[Slot];
            if (IsValidMapFloat(cPos.x) && IsValidMapFloat(cPos.y) && IsValidMapFloat(cPos.z))
            {
                V3 rawN = (s.slotCollidedNormal != null && Slot < s.slotCollidedNormal.Length)
                    ? s.slotCollidedNormal[Slot]
                    : new V3(0f, 1f, 0f);
                V3 cNorm = (IsValidMapFloat(rawN.x) && IsValidMapFloat(rawN.y) && IsValidMapFloat(rawN.z))
                    ? Norm3D(rawN)
                    : new V3(0f, 1f, 0f);
                if (cNorm.x * cNorm.x + cNorm.y * cNorm.y + cNorm.z * cNorm.z < 0.1f)
                    cNorm = new V3(0f, 1f, 0f);

                float vDotN = velocity.x * cNorm.x + velocity.y * cNorm.y + velocity.z * cNorm.z;
                if (vDotN < 0f)
                {
                    float targetY = cNorm.y < -0.5f ? cPos.y : Math.Max(cPos.y, effFloorY);
                    pose = new V3(
                        Math.Clamp(cPos.x, -900f, 900f),
                        Math.Clamp(targetY, -900f, 900f),
                        Math.Clamp(cPos.z, -900f, 900f));

                    float bounce = Math.Abs(vDotN) > 1.2f ? 0.28f : 0f;
                    float rvx = velocity.x - (1f + bounce) * vDotN * cNorm.x;
                    float rvy = velocity.y - (1f + bounce) * vDotN * cNorm.y;
                    float rvz = velocity.z - (1f + bounce) * vDotN * cNorm.z;

                    // Apply tangential surface friction while keeping reflected normal bounce intact.
                    float nAfter = rvx * cNorm.x + rvy * cNorm.y + rvz * cNorm.z;
                    float tx = rvx - nAfter * cNorm.x;
                    float ty = rvy - nAfter * cNorm.y;
                    float tz = rvz - nAfter * cNorm.z;
                    velocity = new V3(
                        nAfter * cNorm.x + tx * 0.72f,
                        nAfter * cNorm.y + ty * 0.72f,
                        nAfter * cNorm.z + tz * 0.72f);

                    if (cNorm.y > 0.55f)
                        suspendedInAir = false;
                }
                else if (cNorm.y > 0.7f && pose.y < Math.Max(cPos.y, effFloorY))
                {
                    pose.y = Math.Max(cPos.y, effFloorY);
                    if (velocity.y < 0f) velocity.y = 0f;
                    suspendedInAir = false;
                }
            }
        }

        // Sub-stepped integration prevents high-speed throws (up to 25 m/s) from tunneling through floor.
        float spd = (float)Math.Sqrt(velocity.x * velocity.x + velocity.y * velocity.y + velocity.z * velocity.z);
        int subSteps = Math.Clamp((int)Math.Ceiling(Math.Max(spd * step, 0.01f) / 0.15f), 1, 8);
        float subDt = step / subSteps;
        float gScale = Math.Clamp(s.gravityScale > 0.01f ? s.gravityScale : 1f, 0.05f, 5f);
        float drag = s.gravityEnabled ? 0.25f : 1.1f;

        for (int sub = 0; sub < subSteps; sub++)
        {
            if (s.gravityEnabled)
                velocity.y -= 9.81f * gScale * subDt;

            pose = new V3(
                Math.Clamp(pose.x + velocity.x * subDt, -900f, 900f),
                Math.Clamp(pose.y + velocity.y * subDt, -900f, 900f),
                Math.Clamp(pose.z + velocity.z * subDt, -900f, 900f));

            float d = (float)Math.Exp(-drag * subDt);
            velocity.x *= d;
            velocity.z *= d;
            if (!s.gravityEnabled)
                velocity.y *= d;

            // Floor clamp is ALWAYS enforced even when gravityEnabled is false so downward throws never fall under the map.
            if (pose.y <= effFloorY + 0.04f)
            {
                pose.y = effFloorY;
                if (velocity.y < -1.2f)
                    velocity.y = -velocity.y * 0.28f;
                else if (velocity.y < 0f)
                    velocity.y = 0f;

                suspendedInAir = false;

                if (s.gravityEnabled && slopeSin > 0.08f)
                {
                    // Slope / hill rolling: accelerate downhill along gravity projected onto the ground plane.
                    float rollG = 9.81f * gScale * 0.78f * gNorm.y;
                    velocity.x += rollG * gNorm.x * subDt;
                    velocity.z += rollG * gNorm.z * subDt;

                    float rd = (float)Math.Exp(-0.85 * subDt);
                    velocity.x *= rd;
                    velocity.z *= rd;

                    float rSpd = (float)Math.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
                    if (rSpd > 16f)
                    {
                        float k = 16f / rSpd;
                        velocity.x *= k;
                        velocity.z *= k;
                    }
                }
                else
                {
                    // Flat / even ground: gently roll to a natural stop instead of snapping dead.
                    float hSpdNow = (float)Math.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
                    float flatDrag = (float)Math.Exp(-(hSpdNow > 0.6f ? 3.0 : 7.0) * subDt);
                    velocity.x *= flatDrag;
                    velocity.z *= flatDrag;
                }

                // Tumble the rig physically along the ground normal x travel direction while rolling.
                if (ragdollActive)
                    ragdollSpinSpeed *= (float)Math.Exp(-2.2f * subDt);
                float hSpd = (float)Math.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
                if (hSpd > 0.12f)
                {
                    V3 dir = new(velocity.x / hSpd, 0f, velocity.z / hSpd);
                    V3 rollAxis = new(
                        gNorm.y * dir.z - gNorm.z * dir.y,
                        gNorm.z * dir.x - gNorm.x * dir.z,
                        gNorm.x * dir.y - gNorm.y * dir.x);
                    float angleRad = (hSpd / 0.34f) * subDt;
                    Q4 baseRot = hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw);
                    customBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromAxisAngle(rollAxis, angleRad), baseRot));
                    hasCustomBodyRot = true;
                    bodyRot = customBodyRot;
                }
            }
            else if (ragdollActive && ragdollSpinSpeed > 0.1f)
            {
                Q4 baseRot = hasCustomBodyRot ? customBodyRot : RigMath.FromYawDeg(yaw);
                customBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromAxisAngle(ragdollSpinAxis, ragdollSpinSpeed * subDt), baseRot));
                hasCustomBodyRot = true;
                bodyRot = customBodyRot;
                ragdollSpinSpeed *= (float)Math.Exp(-0.35f * subDt);
            }
        }

        // Detect settling inside a concave pocket/hole so oscillating bots come cleanly to rest.
        float endHSpd = (float)Math.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
        if (pose.y <= effFloorY + 0.04f && endHSpd < 0.55f)
        {
            if (!hasHoleSettleAnchor || BotPosePhysics.Distance(pose, holeSettleAnchor) >= 0.06f)
            {
                holeSettleAnchor = pose;
                holeSettleTimer = 0f;
                hasHoleSettleAnchor = true;
            }
            else
            {
                holeSettleTimer += step;
            }
        }
        else
        {
            holeSettleTimer = 0f;
            hasHoleSettleAnchor = false;
        }

        bool flatSettled = (!s.gravityEnabled || slopeSin <= 0.08f) &&
            Math.Abs(velocity.x) < 0.04f && Math.Abs(velocity.y) < 0.04f && Math.Abs(velocity.z) < 0.04f &&
            (!s.gravityEnabled || pose.y <= effFloorY + 0.02f);
        bool pocketSettled = holeSettleTimer >= 0.45f && pose.y <= effFloorY + 0.04f;

        if (flatSettled || pocketSettled)
        {
            velocity = default;
            physicsActive = false;
            holeSettleTimer = 0f;
            hasHoleSettleAnchor = false;
            if (pose.y <= effFloorY + 0.04f)
                suspendedInAir = false;
        }
    }

    private void StepRagdollLimbs(BotState s, float dt, double now)
    {
        float step = Math.Clamp(dt, 0.004f, 0.06f);
        V3 accWorld = new(
            (velocity.x - ragdollLastVel.x) / Math.Max(dt, 0.008f),
            (velocity.y - ragdollLastVel.y) / Math.Max(dt, 0.008f),
            (velocity.z - ragdollLastVel.z) / Math.Max(dt, 0.008f));
        float accMag = (float)Math.Sqrt(accWorld.x * accWorld.x + accWorld.y * accWorld.y + accWorld.z * accWorld.z);
        if (!float.IsFinite(accMag)) accWorld = default;
        else if (accMag > 65f)
        {
            float k = 65f / accMag;
            accWorld = new V3(accWorld.x * k, accWorld.y * k, accWorld.z * k);
        }

        V3 localInertia = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(bodyRot)), new V3(-accWorld.x, -accWorld.y, -accWorld.z));
        float cent = Math.Clamp(ragdollSpinSpeed * 0.65f, 0f, 14f);
        float flutter = physicsActive ? Math.Clamp(ragdollImpactForce * 0.35f, 0f, 6f) : 0f;
        float flX = flutter * (float)Math.Sin(now * 19.0 + Slot * 1.9);
        float flY = flutter * (float)Math.Cos(now * 23.0 + Slot * 2.7);
        float flZ = flutter * (float)Math.Sin(now * 17.0 + Slot * 1.1);

        const float kArm = 28f, cArm = 4.2f, maxReach = 0.90f;
        V3 restL = new(-0.34f, -0.18f, 0.16f);
        V3 restR = new(0.34f, -0.18f, 0.16f);

        V3 forceL = new(
            (restL.x - ragLPos.x) * kArm - ragLVel.x * cArm + localInertia.x * 0.18f - cent + flX,
            (restL.y - ragLPos.y) * kArm - ragLVel.y * cArm + localInertia.y * 0.18f + cent * 0.55f + flY,
            (restL.z - ragLPos.z) * kArm - ragLVel.z * cArm + localInertia.z * 0.18f + flZ);
        V3 forceR = new(
            (restR.x - ragRPos.x) * kArm - ragRVel.x * cArm + localInertia.x * 0.18f + cent - flX,
            (restR.y - ragRPos.y) * kArm - ragRVel.y * cArm + localInertia.y * 0.18f + cent * 0.55f - flY,
            (restR.z - ragRPos.z) * kArm - ragRVel.z * cArm + localInertia.z * 0.18f - flZ);

        ragLVel = new V3(ragLVel.x + forceL.x * step, ragLVel.y + forceL.y * step, ragLVel.z + forceL.z * step);
        ragRVel = new V3(ragRVel.x + forceR.x * step, ragRVel.y + forceR.y * step, ragRVel.z + forceR.z * step);
        ragLPos = new V3(ragLPos.x + ragLVel.x * step, ragLPos.y + ragLVel.y * step, ragLPos.z + ragLVel.z * step);
        ragRPos = new V3(ragRPos.x + ragRVel.x * step, ragRPos.y + ragRVel.y * step, ragRPos.z + ragRVel.z * step);

        float lLen = (float)Math.Sqrt(ragLPos.x * ragLPos.x + ragLPos.y * ragLPos.y + ragLPos.z * ragLPos.z);
        if (lLen > maxReach)
        {
            float k = maxReach / lLen;
            ragLPos = new V3(ragLPos.x * k, ragLPos.y * k, ragLPos.z * k);
            ragLVel = new V3(ragLVel.x * 0.45f, ragLVel.y * 0.45f, ragLVel.z * 0.45f);
        }
        float rLen = (float)Math.Sqrt(ragRPos.x * ragRPos.x + ragRPos.y * ragRPos.y + ragRPos.z * ragRPos.z);
        if (rLen > maxReach)
        {
            float k = maxReach / rLen;
            ragRPos = new V3(ragRPos.x * k, ragRPos.y * k, ragRPos.z * k);
            ragRVel = new V3(ragRVel.x * 0.45f, ragRVel.y * 0.45f, ragRVel.z * 0.45f);
        }

        const float kHead = 36f, cHead = 5.0f;
        V3 hAcc = new(
            -ragHeadEuler.x * kHead - ragHeadAngVel.x * cHead + localInertia.z * 14f,
            -ragHeadEuler.y * kHead - ragHeadAngVel.y * cHead + localInertia.x * 10f,
            -ragHeadEuler.z * kHead - ragHeadAngVel.z * cHead - localInertia.x * 12f);
        ragHeadAngVel = new V3(ragHeadAngVel.x + hAcc.x * step, ragHeadAngVel.y + hAcc.y * step, ragHeadAngVel.z + hAcc.z * step);
        ragHeadEuler = new V3(
            Math.Clamp(ragHeadEuler.x + ragHeadAngVel.x * step, -75f, 75f),
            Math.Clamp(ragHeadEuler.y + ragHeadAngVel.y * step, -70f, 70f),
            Math.Clamp(ragHeadEuler.z + ragHeadAngVel.z * step, -55f, 55f));

        lHandPos = ragLPos;
        rHandPos = ragRPos;
        lHandRot = RigMath.FromUnityEulerDeg(ragLPos.z * 95f, ragLVel.y * 12f, -ragLPos.x * 80f);
        rHandRot = RigMath.FromUnityEulerDeg(ragRPos.z * 95f, -ragRVel.y * 12f, -ragRPos.x * 80f);
        headRot = RigMath.FromUnityEulerDeg(ragHeadEuler.x, ragHeadEuler.y, ragHeadEuler.z);
        fullPose = true;
        copyUsingNewIK = false;
        ragdollLastVel = velocity;

        if (!physicsActive && !suspendedInAir)
        {
            ragdollRecoverTimer -= step;
            ragdollSpinSpeed *= (float)Math.Exp(-6f * step);
            if (ragdollRecoverTimer <= 0.45f && hasCustomBodyRot)
            {
                Q4 upright = RigMath.FromYawDeg(yaw);
                customBodyRot = RigMath.Normalize(RigMath.Slerp(customBodyRot, upright, Math.Clamp(step * 6.5f, 0f, 1f)));
                bodyRot = customBodyRot;
            }
            if (ragdollRecoverTimer <= 0f)
            {
                ragdollActive = false;
                ragdollSpinSpeed = 0f;
                ragdollRecoverTimer = 0f;
                hasCustomBodyRot = false;
                ragLPos = restL;
                ragRPos = restR;
                ragLVel = default;
                ragRVel = default;
                ragHeadEuler = default;
                ragHeadAngVel = default;
            }
        }
    }

    private void ApplyBodyPoseOverride(BotState s, float dt)
    {
        BodyPoseMode bm = (BodyPoseMode)Math.Clamp(s.bodyPoseMode, 0, 12);
        bool hasManual = Math.Abs(s.bodyPitch) > 0.01f || Math.Abs(s.bodyYaw) > 0.01f || Math.Abs(s.bodyRoll) > 0.01f;
        if (bm == BodyPoseMode.Normal && !hasManual)
            return;

        Q4 manual = hasManual
            ? RigMath.FromUnityEulerDeg(s.bodyPitch, s.bodyYaw, s.bodyRoll)
            : RigMath.Identity;

        float spd = Math.Clamp(s.bodySpinSpeed > 0 ? s.bodySpinSpeed : 6, 1, 30);
        Q4 target;
        switch (bm)
        {
            case BodyPoseMode.UpsideDown:
                target = RigMath.FromUnityEulerDeg(0f, yaw, 180f);
                if (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float udSurf)) pose = new V3(pose.x, udSurf + 0.36f, pose.z);
                break;
            case BodyPoseMode.FaceDown:
                target = RigMath.FromUnityEulerDeg(87f, yaw, 0f);
                if (TryResolveSurfaceY(s, out float fdSurf)) pose = new V3(pose.x, fdSurf + FlatRigHeight, pose.z);
                break;
            case BodyPoseMode.FlatOnBack:
                target = RigMath.FromUnityEulerDeg(-86f, yaw, 0f);
                if (TryResolveSurfaceY(s, out float fbSurf)) pose = new V3(pose.x, fbSurf + FlatRigHeight, pose.z);
                break;
            case BodyPoseMode.SidewaysLeft:
                target = RigMath.FromUnityEulerDeg(0f, yaw, 90f);
                if (TryResolveSurfaceY(s, out float slSurf)) pose = new V3(pose.x, slSurf + FlatRigHeight, pose.z);
                break;
            case BodyPoseMode.SidewaysRight:
                target = RigMath.FromUnityEulerDeg(0f, yaw, -90f);
                if (TryResolveSurfaceY(s, out float srSurf)) pose = new V3(pose.x, srSurf + FlatRigHeight, pose.z);
                break;
            case BodyPoseMode.SpazWholeBody:
                target = BotPosePhysics.RandomUniformQuaternion(rng);
                break;
            case BodyPoseMode.SpinX:
                bodySpinAngle = (bodySpinAngle + dt * spd * 45f) % 360f;
                target = RigMath.FromUnityEulerDeg(bodySpinAngle, yaw, 0f);
                break;
            case BodyPoseMode.SpinY:
                bodySpinAngle = (bodySpinAngle + dt * spd * 45f) % 360f;
                target = RigMath.FromUnityEulerDeg(0f, bodySpinAngle, 0f);
                break;
            case BodyPoseMode.SpinZ:
                bodySpinAngle = (bodySpinAngle + dt * spd * 45f) % 360f;
                target = RigMath.FromUnityEulerDeg(0f, yaw, bodySpinAngle);
                break;
            case BodyPoseMode.UpsideDownSpin:
                bodySpinAngle = (bodySpinAngle + dt * spd * 45f) % 360f;
                target = RigMath.FromUnityEulerDeg(0f, bodySpinAngle, 180f);
                if (HasLiveMapSurface(s) && TryResolveSurfaceY(s, out float udsSurf)) pose = new V3(pose.x, udsSurf + 0.36f, pose.z);
                break;
            case BodyPoseMode.Twerk:
                bodySpinAngle += dt * spd * 3.5f;
                target = RigMath.FromUnityEulerDeg(
                    35f + (float)Math.Sin(bodySpinAngle) * 20f,
                    yaw + (float)Math.Cos(bodySpinAngle) * 10f,
                    0f);
                break;
            case BodyPoseMode.JoystickTilt:
                {
                    float wantPitch = -Math.Clamp(s.joyMoveY, -1f, 1f) * 75f;
                    float wantRoll = -Math.Clamp(s.joyMoveX, -1f, 1f) * 75f;
                    float alpha = 1f - (float)Math.Exp(-10.0 * Math.Clamp(dt, 0.001f, 0.1f));
                    joyTiltPitch += (wantPitch - joyTiltPitch) * alpha;
                    joyTiltRoll += (wantRoll - joyTiltRoll) * alpha;
                    target = RigMath.FromUnityEulerDeg(joyTiltPitch, yaw, joyTiltRoll);
                }
                break;
            default:
                target = RigMath.FromUnityEulerDeg(0f, yaw, 0f);
                break;
        }

        bodyRot = (hasManual && bm != BodyPoseMode.SpazWholeBody)
            ? RigMath.Normalize(RigMath.Mul(target, manual))
            : target;
        copyUsingNewIK = false;
        fullPose = true;
    }

    private void ApplyHeadPoseOverride(BotState s, double now, float dt, bool lockHiddenHead = false)
    {
        if (lockHiddenHead) return;
        HeadPoseMode hm = (HeadPoseMode)Math.Clamp(s.headPoseMode, 0, 8);
        bool hasManual = Math.Abs(s.headPitch) > 0.01f || Math.Abs(s.headYaw) > 0.01f || Math.Abs(s.headRoll) > 0.01f;
        if (hm == HeadPoseMode.Normal && !hasManual)
            return;

        Q4 manual = hasManual
            ? RigMath.FromUnityEulerDeg(s.headPitch, s.headYaw, s.headRoll)
            : RigMath.Identity;

        float spd = Math.Clamp(s.headSpinSpeed > 0 ? s.headSpinSpeed : 10, 1, 30);
        Q4 extra = RigMath.Identity;
        switch (hm)
        {
            case HeadPoseMode.SpazAll:
                headRot = BotPosePhysics.RandomUniformQuaternion(rng);
                fullPose = true;
                return;
            case HeadPoseMode.RandomSpaz:
                if (now >= nextHeadRandomSpazToggle)
                {
                    headRandomSpazOn = !headRandomSpazOn;
                    nextHeadRandomSpazToggle = headRandomSpazOn
                        ? now + 0.2 + rng.NextDouble() * 0.8
                        : now + 1.0 + rng.NextDouble() * 3.0;
                }
                if (!headRandomSpazOn)
                {
                    if (hasManual)
                    {
                        headRot = RigMath.Normalize(RigMath.Mul(headRot, manual));
                        fullPose = true;
                    }
                    return;
                }
                headRot = BotPosePhysics.RandomUniformQuaternion(rng);
                fullPose = true;
                return;
            case HeadPoseMode.SpazX:
                extra = RigMath.FromUnityEulerDeg((float)(rng.NextDouble() * 360.0), 0f, 0f);
                break;
            case HeadPoseMode.SpazY:
                extra = RigMath.FromUnityEulerDeg(0f, (float)(rng.NextDouble() * 360.0), 0f);
                break;
            case HeadPoseMode.SpazZ:
                extra = RigMath.FromUnityEulerDeg(0f, 0f, (float)(rng.NextDouble() * 360.0));
                break;
            case HeadPoseMode.SpinX:
                headSpinAngle = (headSpinAngle + dt * spd * 45f) % 360f;
                extra = RigMath.FromUnityEulerDeg(headSpinAngle, 0f, 0f);
                break;
            case HeadPoseMode.SpinY:
                headSpinAngle = (headSpinAngle + dt * spd * 45f) % 360f;
                extra = RigMath.FromUnityEulerDeg(0f, headSpinAngle, 0f);
                break;
            case HeadPoseMode.SpinZ:
                headSpinAngle = (headSpinAngle + dt * spd * 45f) % 360f;
                extra = RigMath.FromUnityEulerDeg(0f, 0f, headSpinAngle);
                break;
            default:
                break;
        }

        Q4 combined = RigMath.Mul(headRot, manual);
        if (hm != HeadPoseMode.Normal)
            combined = RigMath.Mul(combined, extra);
        headRot = RigMath.Normalize(combined);
        fullPose = true;
    }

    private int lastRefreshSeq;
    private double refreshApplyAt;
    private V3? overridePos;

    internal static bool IsTrainShrinkActive(BotState s) => s != null && s.betaUnlocked && s.trainShrink;

    internal static int ResolveTrainSizeLayerMask(BotState s)
    {
        if (s != null && s.ownerUnlocked && s.blocksSizeMode > 0)
        {
            if (s.blocksSizeMode == 1) return s.blocksShrinkMask > 0 ? s.blocksShrinkMask : 2;
            if (s.blocksSizeMode == 2) return s.blocksGrowMask > 0 ? s.blocksGrowMask : 1;
        }
        if (s != null && s.betaUnlocked && s.scannedSizeMask > 0)
            return s.scannedSizeMask;
        return (IsTrainShrinkActive(s) && !(s.betaUnlocked && s.snowballMode == 5))
            ? (s.trainSizeLayerMask > 0 ? s.trainSizeLayerMask : 2)
            : 1;
    }

    internal static int ComputeSafeRoomEventTimestamp(int rawServerMs, ref int lastTs)
    {
        // Bias 120ms behind server clock so remote clients never hit CallLimiter +50ms CheckCallServerTime rejection
        int ts = rawServerMs - 120;
        if (lastTs != 0 && ts <= lastTs)
            ts = lastTs + 1;
        lastTs = ts;
        return ts;
    }

    private static bool IsPosInsideTrainBounds(V3 p, BotState s)
    {
        if (s == null || s.trainBoundsExtents.x <= 0.1f || s.trainBoundsExtents.y <= 0.1f || s.trainBoundsExtents.z <= 0.1f)
            return false;
        return Math.Abs(p.x - s.trainBoundsCenter.x) <= s.trainBoundsExtents.x &&
               Math.Abs(p.y - s.trainBoundsCenter.y) <= s.trainBoundsExtents.y &&
               Math.Abs(p.z - s.trainBoundsCenter.z) <= s.trainBoundsExtents.z;
    }

    internal static (double primeDur, double pulseDur, double stayDur) ResolveTrainPulseSchedule(BotState state)
    {
        if (state != null && (state.trainInstant || state.trainEase <= 0.05f))
            return (0.10, 0.06, 0.22);
        if (state != null && state.trainEase <= 0.26f)
            return (0.26, 0.12, 0.13);
        return (0.34, 0.14, 0.12);
    }

    internal static (double pulseDur, double stayDur) ResolveTrainPulseTiming(BotState state)
    {
        var sched = ResolveTrainPulseSchedule(state);
        return (sched.pulseDur, sched.stayDur);
    }

    private V3 ComputeTrainPulsePos(BotState state)
    {
        float maxX = state.trainBoundsExtents.x > 0.2f ? Math.Min(0.8f, state.trainBoundsExtents.x * 0.4f) : 0.4f;
        float maxZ = state.trainBoundsExtents.z > 0.2f ? Math.Min(0.8f, state.trainBoundsExtents.z * 0.4f) : 0.4f;
        float angle = (Slot % 12) * (MathF.PI * 2f / 12f);
        float ox = (float)Math.Cos(angle) * maxX * (Slot == 0 ? 0f : 0.65f);
        float oz = (float)Math.Sin(angle) * maxZ * (Slot == 0 ? 0f : 0.65f);
        return new V3(state.trainEnterPos.x + ox, state.trainEnterPos.y, state.trainEnterPos.z + oz);
    }

    internal bool UpdateTrainShrinkState(BotState state, double now)
    {
        if (state == null) return false;
        bool shrinkActive = IsTrainShrinkActive(state);
        bool stealthBlocksShrink = state.betaUnlocked && state.snowballMode == 5;
        bool wantPulse = shrinkActive && !stealthBlocksShrink && state.trainEnterValid && !IsPosInsideTrainBounds(pose, state);
        var (primeDur, pulseDur, stayDur) = ResolveTrainPulseSchedule(state);

        if (shrinkActive != lastTrainShrinkState)
        {
            lastTrainShrinkState = shrinkActive;
            lastReliableSizeLayerMask = -1;
            lastReliablePayloadHash = -1;
            trainReliableReconfirmAt = now + 0.28;
            if (shrinkActive)
            {
                trainShrinkPrimed = false;
                if (wantPulse)
                {
                    trainPulseActive = true;
                    trainPulsePos = ComputeTrainPulsePos(state);
                    trainPulsePhaseEndAt = now + primeDur;
                    trainReturnTeleportPending = false;
                }
                else
                {
                    trainPulseActive = false;
                    trainPulsePos = null;
                    trainPulsePhaseEndAt = 0;
                    trainReturnTeleportPending = false;
                }
            }
            else
            {
                if (trainPulseActive)
                    trainReturnTeleportPending = true;
                trainPulseActive = false;
                trainShrinkPrimed = false;
                trainPulsePos = null;
                trainPulsePhaseEndAt = 0;
            }
            return true;
        }

        if (!shrinkActive)
            return false;

        if (!wantPulse)
        {
            if (trainPulseActive)
            {
                trainPulseActive = false;
                trainPulsePos = null;
                trainReturnTeleportPending = true;
                trainPulsePhaseEndAt = 0;
                return true;
            }
            return false;
        }

        if (!trainPulseActive && trainPulsePhaseEndAt <= 0)
        {
            trainPulseActive = true;
            trainPulsePos = ComputeTrainPulsePos(state);
            trainPulsePhaseEndAt = now + (trainShrinkPrimed ? pulseDur : primeDur);
            trainReturnTeleportPending = false;
            return true;
        }

        if (now >= trainPulsePhaseEndAt)
        {
            if (trainPulseActive)
            {
                trainPulseActive = false;
                trainShrinkPrimed = true;
                trainPulsePos = null;
                trainReturnTeleportPending = true;
                trainPulsePhaseEndAt = now + stayDur;
            }
            else
            {
                trainPulseActive = true;
                trainPulsePos = ComputeTrainPulsePos(state);
                trainReturnTeleportPending = false;
                trainPulsePhaseEndAt = now + pulseDur;
            }
            return true;
        }

        if (trainPulseActive)
            trainPulsePos = ComputeTrainPulsePos(state);
        return false;
    }

    internal (int mask, bool pulsing, bool returnTp, bool reconfirmDue) InspectTrainShrinkCycleForTest(BotState s, double now)
    {
        UpdateTrainShrinkState(s, now);
        return (ResolveTrainSizeLayerMask(s), trainPulseActive, trainReturnTeleportPending, trainReliableReconfirmAt > now);
    }

    internal void SetPoseForTest(V3 p) => pose = p;
    internal V3 CurrentPoseForTest() => pose;

    private void SerializeBody(BotState s, bool forceTeleport = false, bool forceReliable = false)
    {
        double nowSec = Clock.Now;
        if (s != null && (s.snappy || s.rigFxMode == 3) && !forceTeleport && overridePos == null && trainPulsePos == null)
        {
            int savedTp = teleportSendsRemaining;
            overridePos = new V3(pose.x, pose.y - 4f, pose.z);
            SerializeBody(s, true, false);
            overridePos = null;
            teleportSendsRemaining = savedTp;
            forceTeleport = true;
        }
        lastBodySentAt = nowSec;
        bool teleport = forceTeleport || pendingTeleport || firstBody || teleportSendsRemaining > 0;
        if (teleportSendsRemaining > 0) teleportSendsRemaining--;

        object[] body = Pack(teleport, Stats(s));
        firstBody = false;
        pendingTeleport = false;

        // Outer event data mirrors PUN.SendSerializeViewBatch: [serverTimestamp(int), levelPrefix(null),
        // perViewArray]. networkTime is read with (int)array[0], so it must be an int, not a long.
        int ts = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(Clock.Now * 1000.0);
        var data = new object[] { ts, null, body };

        // Send strictly ONE rig serialize packet (either 206 reliable OR 201 unreliable, never both)
        // so remote clients' NetworkVector3.distanceTraveled is never zeroed out by a duplicate position.
        int roomPlayers = client.CurrentRoom?.PlayerCount ?? 1;
        bool isMode120Leg = s != null && ((s.mode == 120 && Slot == 0) || IsLockstepBipedalMode(s.mode));
        double relInterval = isMode120Leg ? 2.50 : (roomPlayers >= 4 ? 1.50 : 0.75);
        bool reliableTick = forceReliable || forceTeleport || teleport || (nowSec - lastReliableSerializeAt >= relInterval);
        if (reliableTick)
        {
            lastReliableSerializeAt = nowSec;
            try { client.OpRaiseEvent(206, data, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, new SendOptions { Reliability = true, Channel = 0 }); } catch { }
            if (s != null && s.betaUnlocked && s.braceletMode == 4)
                braceletSpamFlip = !braceletSpamFlip;
            SerializeReliable(s, nowSec, forceTeleport || forceReliable);
        }
        else
        {
            try { client.OpRaiseEvent(201, data, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, new SendOptions { Reliability = false, Channel = 0 }); } catch { }
            if (s != null && s.betaUnlocked && s.braceletMode == 4 && (nowSec - lastBraceletSpamSentAt) >= ResolveBraceletSpamInterval(roomPlayers))
            {
                lastBraceletSpamSentAt = nowSec;
                braceletSpamFlip = !braceletSpamFlip;
                SerializeReliable(s, nowSec, force: true, unreliable: true);
            }
        }
    }

    // The rig's reliable state lives in a separate component (VrrigReliableSerializer -> VRRigReliableState)
    // on its own PhotonView. Without it the bot has no mic icon / cosmetic state. Mirror
    // VRRigReliableState.OnSerializeWrite for a bot with no transferables or bracelet: header (long,
    // 0x20 = mic enabled), then wearables/throwable/size/random ints, then 4 cosmetic state ints
    // (slots Hat, Shirt, Face, Pants = m_cosmeticStates.Length == 4).
    internal static double ResolveSnowballFireInterval(int fireRate)
    {
        if (fireRate <= 0) return 0.34;
        if (fireRate == 1) return 0.16;
        return 0.105;
    }

    internal static double ResolveStealthSnowballInterval(int fireRate)
    {
        // Per-bot interval strictly below Gorilla Tag's detected projectile rate average;
        // multiple hidden bots stagger evenly across the interval for a smooth constant stream.
        if (fireRate <= 0) return 0.52;
        if (fireRate == 1) return 0.38;
        return 0.28;
    }

    internal static double ResolveBraceletSpamInterval(int roomPlayers)
    {
        // Unreliable Event 206 hand-flip rate: ~40Hz in small rooms, ~25Hz in medium, ~16Hz in large rooms.
        // Each flip triggers BOTH break + appear particle bursts on every unmodded client with zero reliable-queue bloat.
        if (roomPlayers <= 4) return 0.025;
        if (roomPlayers <= 8) return 0.040;
        return 0.060;
    }

    internal static long PackVector3ToLong(V3 v)
    {
        long x = ClampInt((int)Math.Round(v.x * 1024f) + 1048576, 0, 2097151);
        long y = ClampInt((int)Math.Round(v.y * 1024f) + 1048576, 0, 2097151);
        long z = ClampInt((int)Math.Round(v.z * 1024f) + 1048576, 0, 2097151);
        return x + (y << 21) + (z << 42);
    }

    internal static V3 UnpackVector3FromLong(long data)
    {
        long x = data & 0x1FFFFFL;
        long y = (data >> 21) & 0x1FFFFFL;
        long z = (data >> 42) & 0x1FFFFFL;
        return new V3((x - 1048576) * (1f / 1024f), (y - 1048576) * (1f / 1024f), (z - 1048576) * (1f / 1024f));
    }

    private void SerializeReliable(BotState s, double nowSec = 0.0, bool force = false, bool unreliable = false)
    {
        int relView = viewId + ReliableViewOffset;
        bool micEnabled = (voice != null && voice.Joined) || (s != null && s.monkeFaceMode > 0);
        int sizeMask = ResolveTrainSizeLayerMask(s);
        bool forceHold = nowSec < lastTossHoldUntil;
        var body = BuildReliableBody(relView, s, micEnabled, sizeMask, Slot, nowSec, out long header, out long payloadHash, forceHold, braceletSpamFlip);
        double refreshGap = (s != null && s.betaUnlocked && s.braceletMode == 4) ? 0.025 : ((s != null && s.betaUnlocked && s.snowballMode > 0) ? 1.5 : 2.5);
        if (!force && header == lastReliableHeader && sizeMask == lastReliableSizeLayerMask && payloadHash == lastReliablePayloadHash && (nowSec - lastReliableHeaderSentAt) < refreshGap)
            return;
        lastReliableHeader = header;
        lastReliableSizeLayerMask = sizeMask;
        lastReliablePayloadHash = payloadHash;
        lastReliableHeaderSentAt = nowSec;
        int ts = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(Clock.Now * 1000.0);
        var data = new object[] { ts, null, body };
        try { client.OpRaiseEvent(206, data, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, unreliable ? SendOptions.SendUnreliable : SendOptions.SendReliable); } catch { }
    }

    internal static object[] BuildReliableBodyForTest(int relView, BotState s, bool micEnabled, int sizeMask, int slot, double nowSec, bool spamFlipLeft = false)
        => BuildReliableBody(relView, s, micEnabled, sizeMask, slot, nowSec, out _, out _, false, spamFlipLeft);

    private static object[] BuildReliableBody(int relView, BotState s, bool micEnabled, int sizeMask, int slot, double nowSec, out long header, out long payloadHash, bool forceHoldThrowables = false, bool spamFlipLeft = false)
    {
        header = micEnabled ? 0x20L : 0L;
        int lThrowIdx = -1;
        int rThrowIdx = -1;
        int braceletMode = s != null ? ((s.braceletMode == 4 && !s.betaUnlocked) ? 0 : s.braceletMode) : 0;
        bool braceletLeft = braceletMode == 4 ? spamFlipLeft : (s != null && s.braceletLeftHand);
        bool builderWatch = s != null && s.builderWatch;
        int snowballMode = (s != null && s.betaUnlocked) ? s.snowballMode : 0;
        int throwIdx = s != null ? Math.Max(0, s.throwableIndex) : 0;

        if (braceletMode > 0 && braceletLeft)
            header |= 0x40L;
        if (builderWatch)
            header |= 0x80L;

        V3[] beads = BuildBraceletBeads(s, slot, nowSec);
        int beadCount = Math.Min(10, beads.Length);
        if (beadCount > 0)
            header |= ((long)(beadCount & 0xF)) << 12;

        byte tR = 255, tG = 255, tB = 255;
        if (snowballMode > 0 || forceHoldThrowables)
        {
            V3 tc = ResolveProjectileColor(s, slot, nowSec);
            tR = (byte)ClampInt((int)Math.Round(tc.x * 255f), 0, 255);
            tG = (byte)ClampInt((int)Math.Round(tc.y * 255f), 0, 255);
            tB = (byte)ClampInt((int)Math.Round(tc.z * 255f), 0, 255);
            lThrowIdx = (snowballMode == 2 || snowballMode == 3 || snowballMode == 4 || snowballMode == 5 || snowballMode == 6 || snowballMode == 7 || forceHoldThrowables) ? throwIdx : -1;
            rThrowIdx = throwIdx;
            header |= ((long)tR << 16) | ((long)tG << 24) | ((long)tB << 32);
            header |= ((long)tR << 40) | ((long)tG << 48) | ((long)tB << 56);
        }

        int wearablePacked = (s != null && s.betaUnlocked && s.wearableLightshowMode > 0)
            ? ComputeWearableLightshowBits(s.wearableLightshowMode, slot, nowSec, s.micLevel)
            : 0;

        var list = new List<object>(16)
        {
            relView,   // [0] PhotonView id
            false,     // [1]
            null,      // [2]
            header,    // [3] long GetHeader
            wearablePacked, // [4] int wearablesPackedStates
            lThrowIdx, // [5] int lThrowableProjectileIndex
            rThrowIdx, // [6] int rThrowableProjectileIndex
            sizeMask,  // [7] int sizeLayerMask
            -1,        // [8] int randomThrowableIndex
            -1, -1, -1, -1 // [9..12] int[4] cosmeticStates (Hat, Shirt, Face, Pants)
        };

        long hash = header ^ ((long)sizeMask * 31L) ^ ((long)lThrowIdx * 131L) ^ ((long)rThrowIdx * 257L);
        if (beadCount > 0)
        {
            int selfIdx = braceletMode == 2 ? 0 : Math.Min(beadCount - 1, slot % Math.Max(1, beadCount - 1));
            long packed0 = PackBeadColors(beads, 0, beadCount);
            if (beadCount <= 3)
            {
                int iv = (int)(packed0 | ((long)selfIdx << 30));
                list.Add(iv);
                hash ^= (long)iv * 997L;
            }
            else
            {
                long lv0 = packed0 | ((long)selfIdx << 60);
                list.Add(lv0);
                hash ^= lv0;
                if (beadCount > 6)
                {
                    long lv1 = PackBeadColors(beads, 6, beadCount);
                    list.Add(lv1);
                    hash ^= lv1 * 17L;
                }
            }
        }
        payloadHash = hash;
        return list.ToArray();
    }

    private static V3[] BuildBraceletBeads(BotState s, int slot, double nowSec)
    {
        if (s == null || s.braceletMode <= 0 || (s.braceletMode == 4 && !s.betaUnlocked)) return Array.Empty<V3>();
        switch (s.braceletMode)
        {
            case 1: // Rainbow (8 beads)
                {
                    var arr = new V3[8];
                    for (int i = 0; i < 8; i++)
                        arr[i] = HsvToRgb((float)(((i / 8.0) + slot * 0.08 + nowSec * 0.12) % 1.0), 1f, 1f);
                    return arr;
                }
            case 2: // Gold Banana (3 beads -> int packed)
                return new[] { new V3(1f, 0.88f, 0.05f), new V3(1f, 0.96f, 0.35f), new V3(0.42f, 0.24f, 0.06f) };
            case 3: // Squad Sync (6 beads -> single long)
                {
                    var arr = new V3[6];
                    V3 c = ComputeShowmanshipColor(s, slot, nowSec);
                    for (int i = 0; i < 6; i++)
                        arr[i] = (i % 2 == 0) ? c : new V3(1f, 0.95f, 0.15f);
                    return arr;
                }
            default: // 4 = Particle Spam [BETA] (10 fast-cycling beads -> long + long)
                {
                    var arr = new V3[10];
                    for (int i = 0; i < 10; i++)
                        arr[i] = HsvToRgb((float)(((i / 10.0) + nowSec * 6.5 + slot * 0.17) % 1.0), 1f, 1f);
                    return arr;
                }
        }
    }

    // Mirrors FriendshipGroupDetection.PackColor: r + g*10 + b*100 (different order from BitPackUtils!)
    internal static short PackBraceletColor(float r, float g, float b)
    {
        int ri = ClampInt((int)Math.Round(Math.Clamp(r, 0f, 1f) * 9f), 0, 9);
        int gi = ClampInt((int)Math.Round(Math.Clamp(g, 0f, 1f) * 9f), 0, 9);
        int bi = ClampInt((int)Math.Round(Math.Clamp(b, 0f, 1f) * 9f), 0, 9);
        return (short)(ri + gi * 10 + bi * 100);
    }

    // Mirrors BitPackUtils.PackColorForNetwork: r*900 + g*90 + b*9
    internal static short PackColorForNetwork(float r, float g, float b)
    {
        int ri = ClampInt((int)Math.Round(Math.Clamp(r, 0f, 1f) * 9f), 0, 9);
        int gi = ClampInt((int)Math.Round(Math.Clamp(g, 0f, 1f) * 9f), 0, 9);
        int bi = ClampInt((int)Math.Round(Math.Clamp(b, 0f, 1f) * 9f), 0, 9);
        return (short)(ri * 100 + gi * 10 + bi);
    }

    private static long PackBeadColors(V3[] beads, int fromIndex, int totalCount)
    {
        long packed = 0L;
        int end = Math.Min(fromIndex + 6, totalCount);
        int shift = 0;
        for (int i = fromIndex; i < end; i++)
        {
            long c = PackBraceletColor(beads[i].x, beads[i].y, beads[i].z);
            packed |= c << shift;
            shift += 10;
        }
        return packed;
    }

    private static V3 ComputeShowmanshipColor(BotState s, int slot, double now)
    {
        if (s != null && s.betaUnlocked && s.hoverboardMode == 5)
            return HsvToRgb((float)((now * 0.45 + slot * 0.14) % 1.0), 1f, 1f);
        if (s != null && (s.colorMode == 1 || s.colorMode == 4))
            return new V3(Math.Clamp(s.colorR, 0f, 1f), Math.Clamp(s.colorG, 0f, 1f), Math.Clamp(s.colorB, 0f, 1f));
        if (s != null && s.colorMode == 3)
            return HsvToRgb((float)((now * 0.30 + slot * 0.14) % 1.0), 1f, 1f);
        return HsvToRgb((float)((now * 0.35 + slot * 0.18) % 1.0), 0.95f, 1f);
    }

    private static readonly float[] RadialLogLUT = BuildRadialLogLut();
    private static float[] BuildRadialLogLut()
    {
        var lut = new float[32];
        double ln16 = Math.Log(16.0);
        for (int i = 0; i < 16; i++)
        {
            lut[i + 16] = (float)(-(Math.Log(1.0 - i / 16.0) / ln16));
            lut[15 - i] = -lut[i + 16];
        }
        return lut;
    }

    internal static short PackRelativePos16(V3 dir)
    {
        if (!float.IsFinite(dir.x) || !float.IsFinite(dir.y) || !float.IsFinite(dir.z))
            dir = new V3(0f, 0f, 1f);
        float m = (float)Math.Sqrt(dir.x * dir.x + dir.y * dir.y + dir.z * dir.z);
        if (!float.IsFinite(m) || m < 0.001f)
            return (short)((16u << 10) | (16u << 5) | 31u); // safe forward (0,0,1) instead of LUT[0] = (-1,-1,-1)
        float x = Math.Clamp(dir.x / m, -1f, 1f);
        float y = Math.Clamp(dir.y / m, -1f, 1f);
        float z = Math.Clamp(dir.z / m, -1f, 1f);
        uint bx = NearestLutIndex(x);
        uint by = NearestLutIndex(y);
        uint bz = NearestLutIndex(z);
        return (short)((bx << 10) | (by << 5) | bz);
    }

    private static uint NearestLutIndex(float v)
    {
        if (v >= 0.999f) return 31u;
        if (Math.Abs(v) <= 0.001f) return 16u;
        uint best = 16u;
        float bestD = float.MaxValue;
        for (uint i = 0; i < 32; i++)
        {
            float d = Math.Abs(v - RadialLogLUT[i]);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    private void ApplyVanillaShowmanshipPose(BotState s, double now, bool hasTargetPose, RigPose targetPose)
    {
        if (s == null) return;

        // Track landing / ragdoll events for reactive face & auto-splash
        bool flipJustEnded = wasFlipActive && !flipActive;
        wasFlipActive = flipActive;
        bool ragdollJustStarted = ragdollActive && !lastRagdollForFace;
        lastRagdollForFace = ragdollActive;
        if (ragdollJustStarted) shockedFaceUntil = now + 1.25;

        // #1 Hoverboard Hold & Surfing (Beta only)
        lastHoverboardHeld = false;
        if (s.betaUnlocked && s.hoverboardMode > 0)
        {
            lastHoverboardHeld = true;
            lastHoverboardLeft = s.hoverboardMode == 2;
            V3 hc = ComputeShowmanshipColor(s, Slot, now);
            lastHoverboardColor = PackColorForNetwork(hc.x, hc.y, hc.z);
            lastHoverboardSkin = s.hoverboardSkinActor;
            switch (s.hoverboardMode)
            {
                case 1: // Hold Right
                    lastHoverboardLocalPos = new V3(0.02f, -0.06f, 0.14f);
                    lastHoverboardLocalRot = RigMath.FromUnityEulerDeg(8f, 90f, 0f);
                    break;
                case 2: // Hold Left
                    lastHoverboardLocalPos = new V3(-0.02f, -0.06f, 0.14f);
                    lastHoverboardLocalRot = RigMath.FromUnityEulerDeg(8f, -90f, 0f);
                    break;
                case 3: // Surf Underfoot
                case 5: // Rainbow Surf
                    {
                        float tilt = (float)Math.Sin(now * 2.6 + Slot * 0.8) * 10f;
                        lastHoverboardLocalPos = new V3(-0.22f, -0.45f, -0.05f);
                        lastHoverboardLocalRot = RigMath.FromUnityEulerDeg(tilt, 0f, -tilt * 0.8f);
                    }
                    break;
                default: // 4 = Spin Finger
                    lastHoverboardLocalPos = new V3(0.0f, 0.16f, 0.0f);
                    lastHoverboardLocalRot = RigMath.FromUnityEulerDeg(0f, (float)((now * 320.0 + Slot * 45.0) % 360.0), 0f);
                    break;
            }
        }

        // #4 Expressive Monke Face (Chatter + Shocked Eyes)
        lastMonkeReplacementVoice = false;
        lastMonkeLoudness = 0;
        if (s.monkeFaceMode == 1)
        {
            lastMonkeReplacementVoice = true;
            lastMonkeLoudness = (byte)(70 + (int)(Math.Abs(Math.Sin(now * 7.5 + Slot * 1.3)) * 160.0));
        }
        else if (s.monkeFaceMode == 2)
        {
            lastMonkeLoudness = 220;
        }
        else if (s.monkeFaceMode == 3)
        {
            if (now < shockedFaceUntil || flipActive)
            {
                lastMonkeReplacementVoice = true;
                lastMonkeLoudness = 225;
            }
            else if (emoteActive || (voice != null && voice.IsTransmitting))
            {
                lastMonkeReplacementVoice = false;
                lastMonkeLoudness = (byte)(65 + (int)(Math.Abs(Math.Sin(now * 9.0 + Slot * 0.9)) * 130.0));
            }
        }

        // #5 Expressive Torso Swagger & Animated Elbow IK (only when not mirroring target IK or lower-limb Mode 120)
        if (s.expressiveIk && s.mode != 120 && s.mode != 124 && !emoteActive && !lastFormationLowerLimb && !s.copyMovement && !isBodyGrabbed && !ragdollActive)
        {
            float sway = (float)Math.Sin(now * 3.1 + Slot * 0.9);
            float sway2 = (float)Math.Cos(now * 2.3 + Slot * 0.6);
            Q4 swagger = RigMath.FromUnityEulerDeg(sway2 * 9f, 0f, sway * 11f);
            targetBodyRot = RigMath.Normalize(swagger);
            localLeftElbowDir = new V3(-0.85f, -0.35f + sway * 0.45f, -0.25f);
            localRightElbowDir = new V3(0.85f, -0.35f - sway * 0.45f, -0.25f);
            upperArm1 = PackRelativePos16(localLeftElbowDir);
            upperArm2 = PackRelativePos16(localRightElbowDir);
            copyUsingNewIK = true;
            fullPose = true;
        }

        // #11 Real Vanilla High-Five & Fist-Bump Explosions (Beta only - satisfy HandEffectsTrigger speed + palm alignment + finger curl)
        if (s.betaUnlocked && s.highFiveFx && !isBodyGrabbed && !ragdollActive && !emoteActive)
        {
            bool fistPhase = ((int)Math.Floor(now * 0.65 + Slot)) % 2 == 1;
            V3 contactWorld = new V3(pose.x, pose.y + 0.08f, pose.z + 0.55f);
            bool foundHand = false;
            float bestDistSq = 2.4f * 2.4f;
            if (hasTargetPose)
            {
                V3 tp = targetPose.RHandPos;
                float d2 = DistSq(pose, tp);
                if (d2 < bestDistSq) { bestDistSq = d2; contactWorld = tp; foundHand = true; }
            }
            if (!foundHand && s.remoteGrabbers != null)
            {
                for (int i = 0; i < s.remoteGrabbers.Length; i++)
                {
                    var rg = s.remoteGrabbers[i];
                    if (rg == null) continue;
                    float d2 = DistSq(pose, rg.rPos);
                    if (d2 < bestDistSq) { bestDistSq = d2; contactWorld = rg.rPos; foundHand = true; }
                }
            }
            if (foundHand)
            {
                float sweep = (float)Math.Sin(now * 10.5 + Slot * 1.1) * 0.24f;
                V3 worldHand = new V3(contactWorld.x, contactWorld.y, contactWorld.z + sweep);
                Q4 invBody = RigMath.Conjugate(RigMath.Normalize(fullPose ? bodyRot : RigMath.FromYawDeg(yaw)));
                rHandPos = RigMath.Rotate(invBody, new V3(worldHand.x - pose.x, worldHand.y - pose.y, worldHand.z - pose.z));
                rHandRot = fistPhase ? RigMath.FromUnityEulerDeg(90f, 180f, 0f) : RigMath.FromUnityEulerDeg(0f, 180f, 90f);
                handPosition = fistPhase ? 999999 : 0;
                fullPose = true;
            }
        }

        if (hasTargetPose)
        {
            lastAimTargetPos = targetPose.BodyPos;
            hasLastAimTargetPos = true;
        }
        else if (Math.Abs(s.pos.x) > 0.001f || Math.Abs(s.pos.z) > 0.001f)
        {
            lastAimTargetPos = s.pos;
            hasLastAimTargetPos = true;
        }

        // #7 Rapid Hand Fire throwing arm whip animation (Beta only, alternating L/R)
        if (s.betaUnlocked && s.snowballMode == 4 && !isBodyGrabbed && !ragdollActive && !emoteActive)
        {
            double dtThrow = now - lastRapidThrowAnimAt;
            if (dtThrow >= 0.0 && dtThrow < 0.14)
            {
                float k = (float)(dtThrow / 0.14);
                float reachZ = 0.16f + (float)Math.Sin(k * Math.PI) * 0.34f;
                float liftY = 0.10f + (1f - k) * 0.14f;
                if (lastRapidThrowWasLeft)
                {
                    lHandPos = new V3(-0.24f, liftY, reachZ);
                    lHandRot = RigMath.FromUnityEulerDeg(-35f + k * 65f, 0f, 0f);
                }
                else
                {
                    rHandPos = new V3(0.24f, liftY, reachZ);
                    rHandRot = RigMath.FromUnityEulerDeg(-35f + k * 65f, 0f, 0f);
                }
                fullPose = true;
            }
        }

        // #7B Stealth Hand Blaster (Beta only - bots tuck hidden underground 2.15m below menu user's hand for generous < 4.0m IsPositionInRange margin)
        if (s.betaUnlocked && s.snowballMode == 5 && !isBodyGrabbed && !ragdollActive)
        {
            bool useLeftAnchor = (s.localHandFireMask == 2) || (s.localHandFireMask == 3 && (Slot & 1) == 1);
            V3 handAnchor = useLeftAnchor ? s.localLHandFirePos : s.localRHandFirePos;
            float aSq = handAnchor.x * handAnchor.x + handAnchor.y * handAnchor.y + handAnchor.z * handAnchor.z;
            if (aSq <= 1e-4f)
            {
                if (s.vrHandsValid) handAnchor = useLeftAnchor ? s.vrLHandPos : s.vrRHandPos;
                else handAnchor = s.pos;
            }
            float gx = ((Slot % 3) - 1) * 0.14f;
            float gz = (((Slot / 3) % 3) - 1) * 0.14f;
            pose = new V3(handAnchor.x + gx, handAnchor.y - 2.15f, handAnchor.z + gz);
            bodyRot = RigMath.Identity;
            headRot = RigMath.Identity;
            lHandPos = new V3(-0.08f, -0.15f, 0.05f);
            rHandPos = new V3(0.08f, -0.15f, 0.05f);
            lHandRot = RigMath.Identity;
            rHandRot = RigMath.Identity;
            fullPose = true;
            copyUsingNewIK = false;
        }

        if (flipJustEnded && s.betaUnlocked && s.autoSplash)
            pendingAutoSplash = true;
    }

    private bool pendingAutoSplash;

    private static float DistSq(V3 a, V3 b)
    {
        float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
        return dx * dx + dy * dy + dz * dz;
    }

    internal static bool ShouldTriggerBeatFx(float level, double now, double lastAt) =>
        level >= 0.32f && (now - lastAt) >= 0.55;

    internal static double ResolveEmoteSampleTime(double liveTime, bool freeze, ref bool wasFrozen, ref double frozenAt)
    {
        if (freeze)
        {
            if (!wasFrozen)
            {
                wasFrozen = true;
                frozenAt = Math.Max(0.0, liveTime);
            }
            return frozenAt;
        }
        wasFrozen = false;
        return Math.Max(0.0, liveTime);
    }

    internal static (V3 bodyPos, float yawDeg) ComputeEscalatorPoseForTest(V3 anchor, float anchorYawDeg, int slot, int botCount, double now)
    {
        int n = Math.Max(2, botCount);
        float t = (float)((slot + now * 0.65) % n) / n;
        if (t < 0f) t += 1f;
        Q4 rot = RigMath.FromYawDeg(anchorYawDeg);
        V3 fwd = RigMath.Rotate(rot, new V3(0f, 0f, 1f));
        float dist = 0.85f + t * (n * 0.52f);
        float rise = t * (n * 0.36f);
        return (new V3(anchor.x + fwd.x * dist, anchor.y + rise, anchor.z + fwd.z * dist), anchorYawDeg);
    }

    internal static V3 ComputeCubeCagePosForTest(V3 anchor, int slot, int botCount, double now)
    {
        const float h = 1.65f;
        V3[] verts =
        {
            new(-h, -h, -h), new(h, -h, -h), new(h, -h, h), new(-h, -h, h),
            new(-h,  h, -h), new(h,  h, -h), new(h,  h, h), new(-h,  h, h)
        };
        V3 local;
        if (slot < 8)
            local = verts[slot];
        else
        {
            int[,] edges =
            {
                {0,1},{1,2},{2,3},{3,0},
                {4,5},{5,6},{6,7},{7,4},
                {0,4},{1,5},{2,6},{3,7}
            };
            int eIdx = (slot - 8) % 12;
            V3 a = verts[edges[eIdx, 0]];
            V3 b = verts[edges[eIdx, 1]];
            local = new V3((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f);
        }
        Q4 spin = RigMath.FromUnityEulerDeg((float)(now * 31.5), (float)(now * 45.8), (float)(now * 20.0));
        V3 w = RigMath.Rotate(spin, local);
        return new V3(anchor.x + w.x, anchor.y + 0.8f + w.y, anchor.z + w.z);
    }

    internal static (V3 bodyPos, float flapAngleDeg) ComputeSwarmWingPoseForTest(V3 anchor, float anchorYawDeg, float verticalVel, int slot, int botCount, double now)
    {
        bool isRight = (slot & 1) == 1;
        int rank = slot / 2;
        float freq = Math.Abs(verticalVel) > 0.6f ? 5.5f : 2.4f;
        float flap = MathF.Sin((float)now * freq * MathF.PI * 2f) * 28f;
        Q4 rot = RigMath.FromYawDeg(anchorYawDeg);
        V3 fwd = RigMath.Rotate(rot, new V3(0f, 0f, 1f));
        V3 right = RigMath.Rotate(rot, new V3(1f, 0f, 0f));
        float span = 0.65f + rank * 0.52f;
        float sweepBack = 0.55f + rank * 0.14f - MathF.Sin(flap * MathF.PI / 180f) * 0.22f;
        float lift = 0.35f + MathF.Sin(flap * MathF.PI / 180f) * (0.28f + rank * 0.18f) + (rank == 0 ? 0.12f : -rank * 0.08f);
        float side = isRight ? span : -span;
        V3 pos = new V3(
            anchor.x - fwd.x * sweepBack + right.x * side,
            anchor.y + lift,
            anchor.z - fwd.z * sweepBack + right.z * side);
        return (pos, flap);
    }

    internal static V3 ComputeGiantHandPosForTest(V3 anchor, Q4 handRot, bool fistCurl, int slot, int botCount, double now)
    {
        Q4 norm = RigMath.Normalize(handRot);
        V3 fwd = RigMath.Rotate(norm, new V3(0f, 0f, 1f));
        V3 center = new V3(anchor.x + fwd.x * 2.4f, anchor.y + 1.1f + fwd.y * 0.6f, anchor.z + fwd.z * 2.4f);
        V3 local;
        if (slot == 0)
            local = new V3(0f, -0.35f, 0f);
        else
        {
            int finger = (slot - 1) % 5;
            int seg = (slot - 1) / 5;
            float fx = (finger - 2) * 0.42f;
            float fLen = (finger == 0 ? 0.58f : (finger == 2 ? 0.92f : 0.78f)) + seg * 0.48f;
            if (fistCurl)
                local = new V3(fx * 0.85f, 0.05f + fLen * 0.22f, -0.35f - fLen * 0.45f);
            else
                local = new V3(fx, fLen, 0f);
        }
        V3 w = RigMath.Rotate(norm, local);
        return new V3(center.x + w.x, center.y + w.y, center.z + w.z);
    }

    internal static void ComputeGorillaHandPoseForTest(
        V3 bodyPos, Q4 bodyRot, V3 handPos, Q4 handRot, bool isLeft,
        float indexCurl, float gripCurl, float thumbCurl,
        float scale, float airHeight, int slot, int slotCount, double now,
        out V3 pose, out Q4 outBodyRot, out Q4 outHeadRot,
        out V3 outLHand, out V3 outRHand, out int outHandPos)
    {
        float sScale = Math.Clamp(float.IsFinite(scale) ? scale : 1.0f, 0.5f, 2.5f);
        float sHeight = Math.Clamp(float.IsFinite(airHeight) ? airHeight : 2.4f, 0.5f, 6.0f);
        float idxC = Math.Clamp(float.IsFinite(indexCurl) ? indexCurl : 0f, 0f, 1f);
        float grpC = Math.Clamp(float.IsFinite(gripCurl) ? gripCurl : 0f, 0f, 1f);
        float thmC = Math.Clamp(float.IsFinite(thumbCurl) ? thumbCurl : 0f, 0f, 1f);

        Q4 bNorm = RigMath.Normalize(bodyRot);
        Q4 hNorm = RigMath.Normalize(handRot);
        V3 bodyFwd = RigMath.Rotate(bNorm, new V3(0f, 0f, 1f));

        // Amplified floating hand anchor driven directly by real hand delta from body
        float dx = handPos.x - bodyPos.x;
        float dy = handPos.y - bodyPos.y;
        float dz = handPos.z - bodyPos.z;
        float dLen = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        if (!float.IsFinite(dLen)) { dx = 0f; dy = 0f; dz = 0f; dLen = 0f; }
        if (dLen > 2.5f)
        {
            float k = 2.5f / dLen;
            dx *= k; dy *= k; dz *= k;
        }
        V3 airCenter = new V3(
            bodyPos.x + dx * (2.6f * sScale) + bodyFwd.x * (2.0f * sScale),
            bodyPos.y + sHeight + dy * (2.6f * sScale) + bodyFwd.y * (0.4f * sScale),
            bodyPos.z + dz * (2.6f * sScale) + bodyFwd.z * (2.0f * sScale));

        int n = Math.Max(1, slotCount);
        int s = Math.Clamp(slot, 0, n - 1);
        float mirrorX = isLeft ? 1.0f : -1.0f;

        // Deterministic Gorilla Tag chunky hand layout:
        // slot 0: wrist cuff | palm core | opposable thumb | index finger | middle/ring/pinky mitten block
        int palmCount = n <= 1 ? 0 : Math.Max(1, n / 4);
        int thumbCount = n <= 3 ? 0 : Math.Max(2, n / 5);
        int indexCount = n <= 5 ? 0 : Math.Max(2, n / 4);
        int palmStart = 1;
        int thumbStart = palmStart + palmCount;
        int indexStart = thumbStart + thumbCount;
        int mittenStart = indexStart + indexCount;
        int mittenCount = Math.Max(0, n - mittenStart);

        V3 local;
        if (s == 0)
        {
            // Wrist / lower cuff
            local = new V3(0f, -0.42f, -0.10f);
        }
        else if (s < thumbStart)
        {
            // Chunky Gorilla Tag rectangular palm
            int pIdx = s - palmStart;
            float frac = palmCount > 1 ? (float)pIdx / (palmCount - 1) - 0.5f : 0f;
            float row = (pIdx & 1) == 0 ? -0.10f : 0.24f;
            local = new V3(frac * 0.72f * mirrorX, row, 0.0f);
        }
        else if (s < indexStart)
        {
            // Opposable thumb (angles outward when open, curls across palm front with thumbCurl)
            int tIdx = s - thumbStart;
            int seg = tIdx + 1;
            float reach = seg * 0.34f;
            float ang = thmC * 1.15f;
            float tx = (-0.52f - MathF.Cos(ang) * reach * 0.55f + MathF.Sin(ang) * reach * 0.65f) * mirrorX;
            float ty = 0.05f + reach * (0.45f - thmC * 0.35f);
            float tz = 0.08f - MathF.Sin(ang) * reach * 0.75f;
            local = new V3(tx, ty, tz);
        }
        else if (s < mittenStart)
        {
            // Independent Index Finger (curls smoothly with indexCurl so Point works cleanly!)
            int iIdx = s - indexStart;
            float segF = iIdx + 1;
            float bend = idxC * 1.55f;
            float iy = 0.32f + MathF.Cos(bend) * (segF * 0.36f);
            float iz = 0.02f - MathF.Sin(bend) * (segF * 0.42f);
            local = new V3(-0.30f * mirrorX, iy, iz);
        }
        else
        {
            // Unified chunky Middle/Ring/Pinky Mitten block (curls together with gripCurl)
            int mIdx = s - mittenStart;
            int colCount = Math.Min(3, Math.Max(1, mittenCount));
            int col = mIdx % colCount;
            int row = mIdx / colCount;
            float colFrac = colCount > 1 ? (float)col / (colCount - 1) : 0.5f;
            float mx = (0.05f + colFrac * 0.39f) * mirrorX;
            float segF = row + 1;
            float bend = grpC * 1.65f;
            float my = 0.30f + MathF.Cos(bend) * (segF * 0.38f);
            float mz = 0.0f - MathF.Sin(bend) * (segF * 0.44f);
            local = new V3(mx, my, mz);
        }

        V3 scaledLocal = new V3(local.x * sScale, local.y * sScale, local.z * sScale);
        V3 worldOff = RigMath.Rotate(hNorm, scaledLocal);
        pose = new V3(airCenter.x + worldOff.x, airCenter.y + worldOff.y, airCenter.z + worldOff.z);
        outBodyRot = hNorm;
        outHeadRot = RigMath.Identity;
        // Tuck arms closely along the chunky palm/knuckle silhouette
        outLHand = new V3(-0.22f, 0.14f, 0.08f);
        outRHand = new V3(0.22f, 0.14f, 0.08f);
        outHandPos = (grpC > 0.5f || idxC > 0.5f) ? 999999 : 0;
    }

    internal static void ComputeModifierModePoseForTest(int mode, V3 anchorPos, int slot, int n, double now, out V3 pose, out Q4 bodyRot, out Q4 headRot, out V3 lHandPos, out V3 rHandPos, out int handPosition)
    {
        int count = Math.Max(1, n);
        int s = Math.Max(0, slot);
        double t = double.IsFinite(now) ? now : 0.0;
        switch (mode)
        {
            case 117: // Zero-G Orbital Sphere (#6)
                {
                    float y = 1f - (s / (float)Math.Max(1, count - 1)) * 2f;
                    if (count == 1) y = 0f;
                    float radiusAtY = MathF.Sqrt(Math.Max(0f, 1f - y * y));
                    float golden = 2.39996323f * s + (float)(t * 0.55);
                    float r = 2.6f;
                    float x = MathF.Cos(golden) * radiusAtY * r;
                    float z = MathF.Sin(golden) * radiusAtY * r;
                    float wy = y * r * 0.72f + 1.4f;
                    pose = new V3(anchorPos.x + x, anchorPos.y + wy, anchorPos.z + z);
                    bodyRot = RigMath.FromUnityEulerDeg((float)(t * 22.0 + s * 37.0), (float)(t * 34.0 + s * 51.0), (float)(t * 17.0));
                    headRot = RigMath.FromUnityEulerDeg(MathF.Sin((float)(t * 1.4 + s)) * 18f, 0f, 0f);
                    float pad = MathF.Sin((float)(t * 2.1 + s * 1.2)) * 0.25f;
                    lHandPos = new V3(-0.32f, 0.12f + pad, 0.26f);
                    rHandPos = new V3(0.32f, 0.12f - pad, 0.26f);
                    handPosition = 0;
                    break;
                }
            case 118: // Parachute Drop Squad (#15)
                {
                    float spread = (s - (count - 1) * 0.5f) * 1.45f;
                    float cycle = (float)((t * 0.28 + s * 0.23) % 1.0);
                    float py = 5.0f - cycle * 4.8f;
                    float sway = MathF.Sin((float)(t * 1.8 + s * 1.3)) * 0.75f;
                    pose = new V3(anchorPos.x + spread + sway, anchorPos.y + py, anchorPos.z + 2.2f);
                    bodyRot = RigMath.FromUnityEulerDeg(MathF.Cos((float)(t * 1.8 + s)) * 10f, 0f, -sway * 18f);
                    headRot = RigMath.Identity;
                    lHandPos = new V3(-0.24f, 0.64f, 0.12f);
                    rHandPos = new V3(0.24f, 0.64f, 0.12f);
                    handPosition = 999999;
                    break;
                }
            default: // 119: Prop Hunt Freeze Statues (#16)
                {
                    double ang = (Math.PI * 2.0 * s) / count;
                    pose = new V3(anchorPos.x + (float)Math.Cos(ang) * 2.4f, anchorPos.y, anchorPos.z + (float)Math.Sin(ang) * 2.4f);
                    float poseYaw = (s * 73.0f) % 360.0f;
                    bodyRot = RigMath.FromYawDeg(poseYaw);
                    headRot = RigMath.FromUnityEulerDeg((s % 3 - 1) * 18f, (s % 5 - 2) * 16f, (s % 2 == 0 ? 12f : -12f));
                    int sil = s % 4;
                    lHandPos = sil == 0 ? new V3(-0.38f, 0.55f, 0.15f) : (sil == 1 ? new V3(-0.45f, 0.05f, 0.08f) : new V3(-0.18f, -0.15f, 0.38f));
                    rHandPos = sil == 0 ? new V3(0.38f, 0.55f, 0.15f) : (sil == 2 ? new V3(0.45f, 0.62f, 0.05f) : new V3(0.24f, 0.12f, 0.42f));
                    handPosition = (sil & 1) == 0 ? 999999 : 0;
                    break;
                }
        }
    }

    internal static void ComputeGhostBeesPoseForTest(
        V3 swarmAnchor, V3 swarmFwd, float spdMul, int slot, int n, double now,
        out V3 desired, out Q4 bodyRot, out Q4 headRot,
        out V3 lHandPos, out V3 rHandPos, out Q4 lHandRot, out Q4 rHandRot,
        out int handPosition, out int phase)
    {
        int count = Math.Max(1, n);
        int s = Math.Max(0, slot);
        double t = double.IsFinite(now) ? now : 0.0;
        float spd = Math.Clamp(float.IsFinite(spdMul) ? spdMul : 1.0f, 0.5f, 2.5f);
        double cyc = ((t * spd) % 21.5 + 21.5) % 21.5;

        V3 fwdN = Norm(swarmFwd);
        if (!float.IsFinite(fwdN.x) || (fwdN.x * fwdN.x + fwdN.z * fwdN.z) < 0.001f)
            fwdN = new V3(0f, 0f, 1f);
        V3 rightN = new V3(fwdN.z, 0f, -fwdN.x);
        float buzz = MathF.Sin((float)(t * 38.0 + s * 2.1)) * 0.06f;

        if (cyc < 8.0)
        {
            // Phase 0: Synchronized Echelon Hover Row - arms stretched straight back, nose-first
            phase = 0;
            float baseAng = (float)(Math.Sin(cyc * 0.55) * 1.15);
            float baseX = (fwdN.x * MathF.Cos(baseAng) - fwdN.z * MathF.Sin(baseAng)) * 3.2f;
            float baseZ = (fwdN.x * MathF.Sin(baseAng) + fwdN.z * MathF.Cos(baseAng)) * 3.2f;
            float rowOff = (s - (count - 1) * 0.5f) * 0.68f;
            float vBack = MathF.Abs(rowOff) * 0.25f;
            float hoverY = 0.95f + MathF.Sin((float)(t * 3.2 + s * 0.55)) * 0.16f;
            desired = new V3(
                swarmAnchor.x + baseX + rightN.x * rowOff + fwdN.x * vBack,
                swarmAnchor.y + hoverY,
                swarmAnchor.z + baseZ + rightN.z * rowOff + fwdN.z * vBack);
            float yawTo = YawFrom(new V3(swarmAnchor.x - desired.x, 0f, swarmAnchor.z - desired.z));
            float bank = MathF.Cos((float)(cyc * 0.55)) * 14f;
            bodyRot = RigMath.FromUnityEulerDeg(58f, yawTo, bank);
            headRot = RigMath.FromUnityEulerDeg(-42f, 0f, 0f);
            lHandPos = new V3(-0.16f, 0.56f + buzz, -0.84f);
            rHandPos = new V3(0.16f, 0.56f - buzz, -0.84f);
            lHandRot = RigMath.FromUnityEulerDeg(-75f, 0f, -12f);
            rHandRot = RigMath.FromUnityEulerDeg(-75f, 0f, 12f);
            handPosition = 0;
        }
        else if (cyc < 13.0)
        {
            // Phase 1: Tight Cluster Converge & Face Dive-Swoop
            phase = 1;
            double pt = (cyc - 8.0) / 5.0; // 0..1
            float arc = MathF.Sin((float)(pt * Math.PI));
            float tightIdx = s - (count - 1) * 0.5f;
            float lateral = (float)(Math.Cos(pt * Math.PI * 2.0) * 2.8);
            float depth = 3.2f - arc * 2.6f; // swoops right down to ~0.60m in front of victim face
            desired = new V3(
                swarmAnchor.x + fwdN.x * depth + rightN.x * (lateral + tightIdx * 0.26f),
                swarmAnchor.y + 0.55f + (1f - arc) * 0.95f + (s % 2) * 0.22f,
                swarmAnchor.z + fwdN.z * depth + rightN.z * (lateral + tightIdx * 0.26f));
            float yawTo = YawFrom(new V3(swarmAnchor.x - desired.x, 0f, swarmAnchor.z - desired.z));
            bodyRot = RigMath.FromUnityEulerDeg(68f, yawTo, MathF.Sin((float)(pt * Math.PI * 2.0)) * 20f);
            headRot = RigMath.FromUnityEulerDeg(-46f, 0f, 0f);
            lHandPos = new V3(-0.15f, 0.78f + buzz, -0.72f);
            rHandPos = new V3(0.15f, 0.78f - buzz, -0.72f);
            lHandRot = RigMath.FromUnityEulerDeg(-82f, 0f, -10f);
            rHandRot = RigMath.FromUnityEulerDeg(-82f, 0f, 10f);
            handPosition = 0;
        }
        else if (cyc < 18.0)
        {
            // Phase 2: High-Altitude Sky Swarm Spiral
            phase = 2;
            double st = (cyc - 13.0) / 5.0; // 0..1
            double ang = st * Math.PI * 4.0 + (Math.PI * 2.0 * s / count);
            float sr = 2.8f + MathF.Sin((float)(st * Math.PI)) * 1.4f;
            float sy = 2.8f + MathF.Sin((float)(st * Math.PI)) * 3.7f; // 2.8m -> 6.5m -> 2.8m
            desired = new V3(
                swarmAnchor.x + (float)Math.Cos(ang) * sr,
                swarmAnchor.y + sy,
                swarmAnchor.z + (float)Math.Sin(ang) * sr);
            float tx = (float)(-Math.Sin(ang) * sr);
            float tz = (float)(Math.Cos(ang) * sr);
            float yawTan = YawFrom(new V3(tx, 0f, tz));
            bodyRot = RigMath.FromUnityEulerDeg(64f, yawTan, -28f);
            headRot = RigMath.FromUnityEulerDeg(-36f, 0f, 0f);
            lHandPos = new V3(-0.16f, 0.52f + buzz, -0.88f);
            rHandPos = new V3(0.16f, 0.52f - buzz, -0.88f);
            lHandRot = RigMath.FromUnityEulerDeg(-78f, 0f, -14f);
            rHandRot = RigMath.FromUnityEulerDeg(-78f, 0f, 14f);
            handPosition = 0;
        }
        else
        {
            // Phase 3: Eerie Upright Perch & Stare
            phase = 3;
            float spread = count > 1 ? ((float)s / (count - 1) - 0.5f) : 0f;
            float ang = spread * 1.75f;
            float perchX = fwdN.x * MathF.Cos(ang) - fwdN.z * MathF.Sin(ang);
            float perchZ = fwdN.x * MathF.Sin(ang) + fwdN.z * MathF.Cos(ang);
            float perchY = 0.45f + (s % 3) * 0.40f;
            desired = new V3(
                swarmAnchor.x + perchX * 2.6f,
                swarmAnchor.y + perchY,
                swarmAnchor.z + perchZ * 2.6f);
            float yawTo = YawFrom(new V3(swarmAnchor.x - desired.x, 0f, swarmAnchor.z - desired.z));
            bodyRot = RigMath.FromYawDeg(yawTo);
            headRot = RigMath.Identity;
            lHandPos = new V3(-0.24f, -0.34f, 0.14f);
            rHandPos = new V3(0.24f, -0.34f, 0.14f);
            lHandRot = RigMath.Identity;
            rHandRot = RigMath.Identity;
            handPosition = 0;
        }
    }

    internal static void ComputeIiBeesPoseForTest(
        V3 targetPos, V3 targetFwd, float tpHeight, bool hybridBuzz, bool syncAll, int slot, int n, double now,
        out V3 desired, out Q4 bodyRot, out Q4 headRot,
        out V3 lHandPos, out V3 rHandPos, out float yawDeg)
    {
        int count = Math.Max(1, n);
        int s = Math.Max(0, slot);
        float h = Math.Clamp(float.IsFinite(tpHeight) ? tpHeight : 1.0f, -0.5f, 4.0f);
        float offX = 0f, offZ = 0f, offY = 0f;
        if (hybridBuzz)
        {
            double ang = now * 11.5 + s * 1.65;
            offX = (float)Math.Sin(ang) * 0.55f;
            offZ = (float)Math.Sin(ang * 2.0) * 0.32f;
            offY = (float)Math.Cos(ang * 1.5) * 0.14f;
        }
        else if (syncAll && count > 1 && s > 0)
        {
            double ang = Math.PI * 2.0 * (s - 1) / Math.Max(1, count - 1);
            offX = (float)Math.Cos(ang) * 0.22f;
            offZ = (float)Math.Sin(ang) * 0.22f;
        }

        desired = new V3(targetPos.x + offX, targetPos.y + h + offY, targetPos.z + offZ);
        V3 fwdN = Norm(targetFwd);
        yawDeg = hybridBuzz
            ? YawFrom(new V3(targetPos.x - desired.x, 0f, targetPos.z - desired.z))
            : YawFrom(fwdN);
        bodyRot = hybridBuzz
            ? RigMath.FromUnityEulerDeg(22f, yawDeg, MathF.Sin((float)(now * 24.0 + s)) * 12f)
            : RigMath.FromYawDeg(yawDeg);
        headRot = RigMath.FromUnityEulerDeg(25f, 0f, 0f);
        float buzz = hybridBuzz ? MathF.Sin((float)(now * 38.0 + s * 1.9)) * 0.08f : 0f;
        lHandPos = new V3(-0.10f, -h + buzz, 0.06f);
        rHandPos = new V3(0.10f, -h - buzz, 0.06f);
    }

    internal static void ComputeGiantGorillaAvatarPoseForTest(
        V3 userPos, Q4 userBodyRot, Q4 userHeadRot,
        V3 vrLPos, Q4 vrLRot, V3 vrRPos, Q4 vrRRot,
        float lIdx, float lGrp, float lThm,
        float rIdx, float rGrp, float rThm,
        float scale, float airHeight,
        int slot, int n,
        out V3 pose, out Q4 bodyRot, out Q4 headRot,
        out V3 lHandPos, out V3 rHandPos, out Q4 lHandRot, out Q4 rHandRot, out int handPosition)
    {
        float sc = Math.Clamp(float.IsFinite(scale) && scale > 0.1f ? scale : 1.4f, 0.5f, 3.0f);
        float airH = Math.Clamp(float.IsFinite(airHeight) && airHeight > 0.2f ? airHeight : 3.2f, 1.0f, 8.0f);
        Q4 bNorm = RigMath.Normalize(userBodyRot);
        V3 fwd = Norm(RigMath.Rotate(bNorm, new V3(0f, 0f, 1f)));
        V3 flatFwd = new V3(fwd.x, 0f, fwd.z);
        float fl = (float)Math.Sqrt(flatFwd.x * flatFwd.x + flatFwd.z * flatFwd.z);
        if (fl < 0.01f) flatFwd = new V3(0f, 0f, 1f);
        else flatFwd = new V3(flatFwd.x / fl, 0f, flatFwd.z / fl);
        V3 right = new V3(flatFwd.z, 0f, -flatFwd.x);

        V3 skyOrigin = new V3(
            userPos.x - flatFwd.x * (2.2f * sc),
            userPos.y + airH,
            userPos.z - flatFwd.z * (2.2f * sc));

        float armScale = 2.4f * sc;
        V3 lGiant = new V3(
            skyOrigin.x + (vrLPos.x - userPos.x) * armScale,
            skyOrigin.y + (vrLPos.y - userPos.y) * armScale,
            skyOrigin.z + (vrLPos.z - userPos.z) * armScale);
        V3 rGiant = new V3(
            skyOrigin.x + (vrRPos.x - userPos.x) * armScale,
            skyOrigin.y + (vrRPos.y - userPos.y) * armScale,
            skyOrigin.z + (vrRPos.z - userPos.z) * armScale);
        V3 lShoulder = new V3(skyOrigin.x - right.x * (0.65f * sc), skyOrigin.y + 0.35f * sc, skyOrigin.z - right.z * (0.65f * sc));
        V3 rShoulder = new V3(skyOrigin.x + right.x * (0.65f * sc), skyOrigin.y + 0.35f * sc, skyOrigin.z + right.z * (0.65f * sc));

        int lCurl = (int)(Math.Clamp(lThm, 0f, 1f) * 9) * 100 + (int)(Math.Clamp(lIdx, 0f, 1f) * 9) * 10 + (int)(Math.Clamp(lGrp, 0f, 1f) * 9);
        int rCurl = (int)(Math.Clamp(rThm, 0f, 1f) * 9) * 100 + (int)(Math.Clamp(rIdx, 0f, 1f) * 9) * 10 + (int)(Math.Clamp(rGrp, 0f, 1f) * 9);

        bodyRot = bNorm;
        headRot = RigMath.Identity;
        lHandPos = new V3(-0.26f, -0.18f, 0.22f);
        rHandPos = new V3(0.26f, -0.18f, 0.22f);
        lHandRot = RigMath.Identity;
        rHandRot = RigMath.Identity;
        handPosition = 0;

        int s = Math.Max(0, slot);
        switch (s)
        {
            case 0: // Giant Head
                pose = new V3(skyOrigin.x, skyOrigin.y + 1.15f * sc, skyOrigin.z);
                bodyRot = RigMath.Normalize(RigMath.Mul(bNorm, RigMath.Normalize(userHeadRot)));
                headRot = RigMath.Normalize(userHeadRot);
                break;
            case 1: // Giant Left Hand
                pose = lGiant;
                bodyRot = RigMath.Normalize(vrLRot);
                lHandRot = RigMath.Normalize(vrLRot);
                handPosition = lCurl * 1000;
                break;
            case 2: // Giant Right Hand
                pose = rGiant;
                bodyRot = RigMath.Normalize(vrRRot);
                rHandRot = RigMath.Normalize(vrRRot);
                handPosition = rCurl;
                break;
            case 3: // Giant Torso / Chest Core
                pose = skyOrigin;
                break;
            case 4: // Left Shoulder / Upper Arm
                pose = new V3((lShoulder.x + lGiant.x) * 0.5f, (lShoulder.y + lGiant.y) * 0.5f, (lShoulder.z + lGiant.z) * 0.5f);
                break;
            case 5: // Right Shoulder / Upper Arm
                pose = new V3((rShoulder.x + rGiant.x) * 0.5f, (rShoulder.y + rGiant.y) * 0.5f, (rShoulder.z + rGiant.z) * 0.5f);
                break;
            case 6: // Lower Torso / Pelvis
                pose = new V3(skyOrigin.x, skyOrigin.y - 0.75f * sc, skyOrigin.z);
                break;
            default:
                {
                    int extraIdx = s - 7;
                    if ((extraIdx & 1) == 0)
                    {
                        float t = 0.25f + 0.5f * ((extraIdx / 2) % 3) / 2f;
                        pose = new V3(
                            lShoulder.x + (lGiant.x - lShoulder.x) * t,
                            lShoulder.y + (lGiant.y - lShoulder.y) * t,
                            lShoulder.z + (lGiant.z - lShoulder.z) * t);
                    }
                    else
                    {
                        float t = 0.25f + 0.5f * ((extraIdx / 2) % 3) / 2f;
                        pose = new V3(
                            rShoulder.x + (rGiant.x - rShoulder.x) * t,
                            rShoulder.y + (rGiant.y - rShoulder.y) * t,
                            rShoulder.z + (rGiant.z - rShoulder.z) * t);
                    }
                    break;
                }
        }
    }

    internal static void ComputeGhostBlinkPoseForTest(
        V3 anchorPos, V3 anchorFwd, int slot, int n, int stage,
        out V3 pose, out Q4 bodyRot, out Q4 headRot,
        out V3 lHandPos, out V3 rHandPos, out float yawDeg)
    {
        int count = Math.Max(1, n);
        int s = Math.Max(0, slot);
        int st = ((stage % 5) + 5) % 5;
        float dist = st switch
        {
            0 => 16.0f,
            1 => 9.5f,
            2 => 5.5f,
            3 => 2.8f,
            _ => 1.05f
        };

        V3 fwdN = Norm(anchorFwd);
        float baseAng = YawFrom(fwdN) * (MathF.PI / 180f);
        float fan = count > 1 ? (((float)s / (count - 1)) - 0.5f) * 1.15f : 0f;
        float ang = st == 0 ? (baseAng + MathF.PI + fan) : (baseAng + fan * (st == 4 ? 0.55f : 0.9f));
        float px = anchorPos.x + MathF.Sin(ang) * dist;
        float pz = anchorPos.z + MathF.Cos(ang) * dist;
        float py = anchorPos.y + (st == 0 ? 0.8f : (st == 4 ? 0.08f : 0.12f * (s % 2)));

        pose = new V3(px, py, pz);
        yawDeg = YawFrom(new V3(anchorPos.x - px, 0f, anchorPos.z - pz));
        bodyRot = RigMath.FromYawDeg(yawDeg);
        headRot = st == 4
            ? RigMath.FromUnityEulerDeg(-10f, 0f, (s & 1) == 0 ? 22f : -22f)
            : RigMath.FromUnityEulerDeg(5f, 0f, 0f);
        if (st == 4)
        {
            lHandPos = new V3(-0.34f, 0.28f, 0.42f);
            rHandPos = new V3(0.34f, 0.28f, 0.42f);
        }
        else
        {
            lHandPos = new V3(-0.24f, -0.34f, 0.10f);
            rHandPos = new V3(0.24f, -0.34f, 0.10f);
        }
    }

    internal static int ResolveQuestScoreForTick(int mode, int prevSentScore, int slot, bool betaUnlocked)
    {
        if (!betaUnlocked || mode <= 0) return -1;
        int desired = mode switch
        {
            1 => 100,
            2 => 999,
            3 => 9999,
            4 => Math.Max(100, prevSentScore + 10 + (slot % 3)),
            _ => -1
        };
        if (desired < 0) return -1;
        return Math.Max(prevSentScore, desired);
    }

    internal static (bool valid, float elo, int tier) ResolveRankedBadgeForTick(int mode, int maxTier, int cycleStep, int slot, bool betaUnlocked)
    {
        if (!betaUnlocked || mode <= 0) return (false, 100f, 0);
        int mt = ClampInt(maxTier, 1, 64);
        int tier;
        float elo;
        switch (mode)
        {
            case 1: tier = 1; elo = 400f; break;
            case 2: tier = Math.Max(1, mt / 2); elo = 1500f; break;
            case 3: tier = Math.Max(1, (mt * 3) / 4); elo = 2800f; break;
            case 4: tier = mt; elo = 4000f; break;
            case 5:
                tier = (Math.Max(0, cycleStep) + Math.Max(0, slot)) % (mt + 1);
                elo = 100f + (tier / (float)mt) * 3900f;
                break;
            default:
                return (false, 100f, 0);
        }
        return (true, Math.Clamp(elo, 100f, 4000f), ClampInt(tier, 0, mt));
    }

    internal static (V3 bodyPos, V3 rHandWorld, int handPos, bool isFist) ComputeFireworksRingPoseForTest(V3 anchor, int slot, int botCount, double now)
    {
        int n = Math.Max(2, botCount);
        int pairCount = Math.Max(1, (n + 1) / 2);
        int pairIdx = slot / 2;
        bool isB = (slot & 1) == 1;
        float ang = (pairIdx / (float)pairCount) * MathF.PI * 2f + (float)(now * 0.22);
        float rx = MathF.Cos(ang) * 1.9f;
        float rz = MathF.Sin(ang) * 1.9f;
        V3 mid = new V3(anchor.x + rx, anchor.y + 0.15f, anchor.z + rz);
        float tx = -MathF.Sin(ang);
        float tz = MathF.Cos(ang);
        float side = isB ? 0.31f : -0.31f;
        V3 bodyPos = new V3(mid.x + tx * side, mid.y, mid.z + tz * side);
        double phase = now * 1.45 + pairIdx * 0.65;
        bool fist = ((int)Math.Floor(phase * 0.5)) % 2 == 1;
        float swing = MathF.Abs(MathF.Sin((float)phase * MathF.PI)) * 0.18f;
        float hOff = isB ? swing : -swing;
        V3 rHandWorld = new V3(mid.x + tx * hOff, mid.y + 0.14f, mid.z + tz * hOff);
        return (bodyPos, rHandWorld, fist ? 999999 : 0, fist);
    }

    internal static int ResolveSnowBurstTargetActor(BotState s, int selfActor, int slot, ref int waveCursor)
    {
        if (s == null || !s.betaUnlocked) return 0;
        if (s.snowBurstGunActor > 0) return s.snowBurstGunActor;
        return s.snowBurstFxMode switch
        {
            1 => selfActor,
            2 => s.localActorNr,
            3 => s.targetActor > 0 ? s.targetActor : selfActor,
            4 => (s.roomActorNrs != null && s.roomActorNrs.Length > 0)
                ? s.roomActorNrs[(Math.Max(0, waveCursor++) + Math.Max(0, slot)) % s.roomActorNrs.Length]
                : selfActor,
            _ => 0
        };
    }

    private void SendSplashEffectRpcInternal(BotState s)
    {
        try
        {
            object[] parms =
            {
                new UnityEngine.Vector3(pose.x, pose.y, pose.z),
                new UnityEngine.Quaternion(0f, 0f, 0f, 1f),
                MaxSafeSplashScale,
                MaxSafeSplashRadius,
                true,
                true
            };
            var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
            if (s.playSplashRpcIndex >= 0) rpc[(byte)5] = (byte)s.playSplashRpcIndex;
            else rpc[(byte)3] = "RPC_PlaySplashEffect";
            client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
        }
        catch { }
    }

    private void SendCosmeticSparkleRpcInternal(BotState s)
    {
        try
        {
            object[] parms = { new[] { 0, 0 }, new[] { 0, 0 }, true };
            var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
            if (s.cosmeticTryonRpcIndex >= 0) rpc[(byte)5] = (byte)s.cosmeticTryonRpcIndex;
            else rpc[(byte)3] = "RPC_UpdateCosmeticsWithTryonPacked";
            client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
        }
        catch { }
    }

    private void SendGeodeEffectRpcInternal(BotState s)
    {
        try
        {
            object[] parms = { new UnityEngine.Vector3(pose.x, pose.y, pose.z) };
            var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
            if (s.playGeodeRpcIndex >= 0) rpc[(byte)5] = (byte)s.playGeodeRpcIndex;
            else rpc[(byte)3] = "RPC_PlayGeodeEffect";
            client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
        }
        catch { }
    }

    internal static V3 ResolveProjectileColor(BotState s, int slot, double now)
    {
        if (s == null) return new V3(1f, 0.85f, 0.10f);
        return s.projectileColorMode switch
        {
            0 => ComputeShowmanshipColor(s, slot, now),
            1 => new V3(Math.Clamp(s.projectileColorR, 0f, 1f), Math.Clamp(s.projectileColorG, 0f, 1f), Math.Clamp(s.projectileColorB, 0f, 1f)),
            2 => HsvToRgb((float)(((now * 0.42 + slot * 0.11) % 1.0 + 1.0) % 1.0), 1f, 1f),
            3 => new V3(1f, 1f, 1f),
            4 => new V3(1f, 0.85f, 0.10f),
            5 => new V3(1f, 0.18f, 0.12f),
            6 => new V3(0.08f, 0.92f, 1f),
            7 => new V3(0.32f, 1f, 0.22f),
            8 => new V3(1f, 0.22f, 0.68f),
            9 => new V3(0.62f, 0.24f, 1f),
            10 => HsvToRgb((float)(((((int)Math.Floor(now * 4.0) * 0.371) + slot * 0.293) % 1.0 + 1.0) % 1.0), 1f, 1f),
            _ => ComputeShowmanshipColor(s, slot, now)
        };
    }

    internal static bool IsGoldWaveDue(int slot, int botCount, double now, double lastSentAt)
    {
        if (now - lastSentAt < 3.10) return false;
        int n = Math.Max(1, botCount);
        double period = Math.Max(3.25, n * 0.65);
        double phase = ((now % period) + period) % period;
        double target = (slot % n) * (period / n);
        double diff = Math.Abs(phase - target);
        if (diff > period * 0.5) diff = period - diff;
        return diff <= 0.28;
    }

    internal bool ShouldEmitSpiderSkitterTap(BotState s, double now, bool isLowerLimbRole)
    {
        if (s == null || s.walkSimState != 14 || s.spiderSkitterSeq <= 0)
            return false;
        if (s.spiderSkitterSeq == lastSpiderSkitterSeq)
            return false;
        if ((now - lastSpiderSkitterAt) < 0.11)
            return false;
        bool roleMatches = (s.spiderSkitterIsFront && !isLowerLimbRole) || (!s.spiderSkitterIsFront && isLowerLimbRole);
        return roleMatches;
    }

    internal static V3 ComputeStiltFanDir(int step, int slot)
    {
        float ang = (step * 0.785398f) + (slot * 0.523598f);
        return Norm3D(new V3(MathF.Cos(ang) * 0.85f, 0.52f, MathF.Sin(ang) * 0.85f));
    }

    private void SendHandTapFxRpcInternal(BotState s, int presetIdx)
    {
        try
        {
            int idx = ClampInt(presetIdx, 0, 9);
            int matIdx = (s.surfaceMatIndices != null && idx < s.surfaceMatIndices.Length && s.surfaceMatIndices[idx] >= 0)
                ? s.surfaceMatIndices[idx]
                : 0;
            bool isLeft = handTapFxLeftNext;
            handTapFxLeftNext = !handTapFxLeftNext;
            V3 tapDir = s.stiltTapSparkles ? ComputeStiltFanDir(stiltFanStep++, Slot) : new V3(0f, 1f, 0f);
            object[] parms = { matIdx, true, isLeft, -1, 2.5f, PackVector3ToLong(tapDir) };
            var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
            if (s.onHandTapRpcIndex >= 0) rpc[(byte)5] = (byte)s.onHandTapRpcIndex;
            else rpc[(byte)3] = "OnHandTapRPC";
            client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
        }
        catch { }
    }

    private void SendQuestScoreRpcInternal(BotState s, int score)
    {
        try
        {
            object[] parms = { score };
            var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
            if (s.updateQuestScoreRpcIndex >= 0) rpc[(byte)5] = (byte)s.updateQuestScoreRpcIndex;
            else rpc[(byte)3] = "RPC_UpdateQuestScore";
            client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
        }
        catch { }
    }

    private void SendRankedInfoRpcInternal(BotState s, float elo, int tier)
    {
        try
        {
            object[] parms = { elo, tier, tier };
            var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
            if (s.updateRankedInfoRpcIndex >= 0) rpc[(byte)5] = (byte)s.updateRankedInfoRpcIndex;
            else rpc[(byte)3] = "RPC_UpdateRankedInfo";
            client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
        }
        catch { }
    }

    private void SendSnowBurstPlayerEffectInternal(int targetActor, double now)
    {
        if (targetActor <= 0) return;
        try
        {
            int rawTs = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(now * 1000.0);
            int ts = ComputeSafeRoomEventTimestamp(rawTs, ref lastSnowBurstServerTs);
            object[] ev3 = { ts, (byte)6, new object[] { targetActor, 0 } };
            client.OpRaiseEvent(3, ev3, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
        }
        catch { }
    }

    private void TickVanillaWorldAndShowmanshipRpcs(BotState s, double now)
    {
        if (s == null || client == null) return;

        bool beta = s.betaUnlocked;
        if (!beta)
        {
            // Keep sequence counters synchronized so unlocking Beta later never replays stale bursts
            lastDropBoardSeq = s.dropBoardSeq;
            lastTossSnowballSeq = s.tossSnowballSeq;
            lastSplashSeq = s.splashSeq;
            lastSparkleSeq = s.sparkleSeq;
            lastGeodeSeq = s.geodeSeq;
            lastSnowballMode = 0;
            lastSnowballThrowIdx = -1;
            stealthStreamArmed = false;
            pendingAutoSplash = false;
        }

        // #6 Hoverboard Valet (Beta only - DropBoard_RPC within 5m of bot rig)
        if (beta && s.dropBoardSeq != lastDropBoardSeq)
        {
            lastDropBoardSeq = s.dropBoardSeq;
            if (s.freeHoverboardViewId > 0)
            {
                try
                {
                    V3 fwd = RigMath.Rotate(RigMath.FromYawDeg(yaw), new V3(0f, 0f, 1f));
                    V3 dropPos = new V3(pose.x + fwd.x * 0.55f, pose.y + 0.15f, pose.z + fwd.z * 0.55f);
                    V3 dropVel = new V3(fwd.x * 2.4f, 1.4f, fwd.z * 2.4f);
                    V3 hc = ComputeShowmanshipColor(s, Slot, now);
                    object[] parms =
                    {
                        (Slot & 1) == 1,
                        PackWorldPosForNetwork(dropPos),
                        PackQuaternionForNetwork(bodyRot.x, bodyRot.y, bodyRot.z, bodyRot.w),
                        PackWorldPosForNetwork(dropVel),
                        PackWorldPosForNetwork(new V3(0f, 1.8f, 0f)),
                        PackColorForNetwork(hc.x, hc.y, hc.z),
                        s.hoverboardSkinActor
                    };
                    var rpc = new Hashtable { { (byte)0, s.freeHoverboardViewId }, { (byte)4, parms } };
                    if (s.dropBoardRpcIndex >= 0) rpc[(byte)5] = (byte)s.dropBoardRpcIndex;
                    else rpc[(byte)3] = "DropBoard_RPC";
                    client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
                }
                catch { }
            }
        }

        // #7 Custom-Tinted Snowball / Water Balloon Toss, Rapid Hand Fire & Stealth Hand Blaster (Beta only - RoomSystem Event 3, subcode 0, within 4m of rig)
        if (!beta)
            goto AfterSnowballLaunch;

        int curThrowIdx = Math.Max(0, s.throwableIndex);
        if (s.snowballMode != lastSnowballMode || (s.snowballMode > 0 && curThrowIdx != lastSnowballThrowIdx))
        {
            bool enteringActive = s.snowballMode > 0 && (lastSnowballMode == 0 || curThrowIdx != lastSnowballThrowIdx);
            lastSnowballMode = s.snowballMode;
            lastSnowballThrowIdx = curThrowIdx;
            SerializeReliable(s, now, force: true);
            if (enteringActive)
                snowballReliableArmedAt = now + 0.14;
        }

        bool tossTriggered = s.tossSnowballSeq != lastTossSnowballSeq;
        if (tossTriggered)
        {
            lastTossSnowballSeq = s.tossSnowballSeq;
            lastTossHoldUntil = now + 2.2;
            if (s.snowballMode == 0)
            {
                SerializeReliable(s, now, force: true);
                snowballReliableArmedAt = now + 0.14;
            }
        }
        bool rapidMode = s.snowballMode == 4;
        bool stealthMode = s.snowballMode == 5;
        bool fountainMode = s.snowballMode == 6;
        bool fireworksMode = s.snowballMode == 7;
        bool stealthTriggerActive = stealthMode && (s.stealthAutoFire || s.localHandFireMask != 0);
        bool autoJuggle = s.snowballMode == 3 && now >= nextAutoTossAt;
        bool autoRapid = rapidMode && now >= nextAutoTossAt;
        bool autoFountain = fountainMode && now >= nextAutoTossAt;
        long fwEpoch = (long)Math.Floor(now / 1.80);
        bool autoFireworks = fireworksMode && fwEpoch != lastSnowballFireworkEpoch;
        if (autoFireworks)
        {
            lastSnowballFireworkEpoch = fwEpoch;
            fireworksHopUntil = now + 0.42;
        }
        bool stealthFire = false;
        if (!stealthTriggerActive)
        {
            stealthStreamArmed = false;
        }
        else if (!stealthStreamArmed)
        {
            stealthStreamArmed = true;
            int activeN = Math.Max(1, s.botCount);
            double interval = ResolveStealthSnowballInterval(s.snowballFireRate);
            int slotInSquad = Slot % activeN;
            nextAutoTossAt = now + ((double)slotInSquad / activeN) * interval;
            stealthFire = slotInSquad == 0;
        }
        else
        {
            stealthFire = now >= nextAutoTossAt;
        }
        if ((tossTriggered || autoJuggle || autoRapid || autoFountain || autoFireworks || stealthFire) && now >= snowballReliableArmedAt)
        {
            if (stealthMode)
            {
                double interval = ResolveStealthSnowballInterval(s.snowballFireRate);
                nextAutoTossAt = now + interval;
            }
            else if (fountainMode)
            {
                nextAutoTossAt = now + 0.24 + (Slot % 5) * 0.04;
            }
            else if (rapidMode)
            {
                double interval = ResolveSnowballFireInterval(s.snowballFireRate);
                nextAutoTossAt = (nextAutoTossAt <= 0.0 || now - nextAutoTossAt > 1.0)
                    ? (now + interval + (Slot % 6) * 0.035)
                    : (now + interval);
            }
            else
            {
                nextAutoTossAt = now + 1.8 + Slot * 0.35;
            }

            try
            {
                bool useLeft;
                V3 start;
                V3 dir;
                float speed;
                float yBoost = 0f;

                if (stealthMode)
                {
                    if (s.localHandFireMask == 2) useLeft = true;
                    else if (s.localHandFireMask == 1) useLeft = false;
                    else if (s.localHandFireMask == 3) useLeft = (Slot & 1) == 1;
                    else useLeft = false;

                    V3 handPos = useLeft ? s.localLHandFirePos : s.localRHandFirePos;
                    if (handPos.x * handPos.x + handPos.y * handPos.y + handPos.z * handPos.z <= 1e-4f)
                        handPos = s.vrHandsValid ? (useLeft ? s.vrLHandPos : s.vrRHandPos) : new V3(pose.x, pose.y + 2.15f, pose.z);

                    V3 handDir = useLeft ? s.localLHandFireDir : s.localRHandFireDir;
                    if (handDir.x * handDir.x + handDir.y * handDir.y + handDir.z * handDir.z <= 1e-4f)
                        handDir = s.localSnowballAimDir;
                    if (handDir.x * handDir.x + handDir.y * handDir.y + handDir.z * handDir.z <= 1e-4f)
                        handDir = new V3(0f, 0f, 1f);

                    dir = Norm3D(handDir);
                    start = new V3(handPos.x + dir.x * 0.22f, handPos.y + dir.y * 0.22f, handPos.z + dir.z * 0.22f);

                    // Strict Gorilla Tag IsPositionInRange(start, 4.0f) guard with pull-in clamp for remote syncPos lag
                    float d2 = DistSq(pose, start);
                    if (d2 > 3.1f * 3.1f)
                    {
                        if (d2 > 5.5f * 5.5f)
                            goto AfterSnowballLaunch;
                        float invD = 3.0f / (float)Math.Sqrt(d2);
                        start = new V3(pose.x + (start.x - pose.x) * invD, pose.y + (start.y - pose.y) * invD, pose.z + (start.z - pose.z) * invD);
                    }

                    speed = Math.Clamp(s.snowballSpeed > 1f ? s.snowballSpeed : 22f, 6f, 34f);
                    yBoost = 0.8f;
                }
                else
                {
                    useLeft = rapidMode && rapidSnowballLeftNext;
                    if (rapidMode)
                    {
                        rapidSnowballLeftNext = !rapidSnowballLeftNext;
                        lastRapidThrowAnimAt = now;
                        lastRapidThrowWasLeft = useLeft;
                    }

                    V3 handLocal = useLeft ? lHandPos : rHandPos;
                    V3 handOffset = RigMath.Rotate(fullPose ? bodyRot : RigMath.FromYawDeg(yaw), handLocal);
                    float hLenSq = handOffset.x * handOffset.x + handOffset.y * handOffset.y + handOffset.z * handOffset.z;
                    if (hLenSq > 1.2f * 1.2f)
                    {
                        float hs = 1.2f / (float)Math.Sqrt(hLenSq);
                        handOffset = new V3(handOffset.x * hs, handOffset.y * hs, handOffset.z * hs);
                    }
                    start = new V3(pose.x + handOffset.x, pose.y + handOffset.y, pose.z + handOffset.z);

                    if (fountainMode)
                    {
                        dir = Norm3D(new V3((float)Math.Sin(now * 3.1 + Slot) * 0.22f, 1.0f, (float)Math.Cos(now * 2.7 + Slot) * 0.22f));
                        speed = 12.5f;
                    }
                    else if (fireworksMode)
                    {
                        int nBots = Math.Max(1, s.botCount);
                        float ang = (Slot / (float)nBots) * MathF.PI * 2f + (fwEpoch * 0.7f);
                        float elev = (Slot & 1) == 0 ? 0.35f : 0.75f;
                        dir = Norm3D(new V3(MathF.Cos(ang), elev, MathF.Sin(ang)));
                        speed = 16.5f;
                    }
                    else if (rapidMode && s.snowballAimTarget && hasLastAimTargetPos)
                    {
                        float dx = lastAimTargetPos.x - start.x;
                        float dy = lastAimTargetPos.y - start.y;
                        float dz = lastAimTargetPos.z - start.z;
                        float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        dir = Norm3D(new V3(dx, dy + Math.Clamp(dist * 0.10f, 0f, 1.8f), dz));
                        speed = Math.Clamp(s.snowballSpeed > 1f ? s.snowballSpeed : 18f, 6f, 36f);
                    }
                    else if (rapidMode && (s.localSnowballAimDir.x * s.localSnowballAimDir.x + s.localSnowballAimDir.y * s.localSnowballAimDir.y + s.localSnowballAimDir.z * s.localSnowballAimDir.z) > 0.01f)
                    {
                        dir = Norm3D(s.localSnowballAimDir);
                        speed = Math.Clamp(s.snowballSpeed > 1f ? s.snowballSpeed : 18f, 6f, 36f);
                    }
                    else
                    {
                        V3 fwd = RigMath.Rotate(RigMath.FromYawDeg(yaw), new V3(0f, 0.16f, 1f));
                        dir = Norm3D(fwd);
                        speed = rapidMode
                            ? Math.Clamp(s.snowballSpeed > 1f ? s.snowballSpeed : 18f, 6f, 36f)
                            : 8.6f;
                    }
                }

                V3 vel = new V3(dir.x * speed, dir.y * speed + yBoost, dir.z * speed);
                V3 tc = ResolveProjectileColor(s, Slot, now);
                byte r = (byte)ClampInt((int)Math.Round(tc.x * 255f), 0, 255);
                byte g = (byte)ClampInt((int)Math.Round(tc.y * 255f), 0, 255);
                byte b = (byte)ClampInt((int)Math.Round(tc.z * 255f), 0, 255);
                int rawTs = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(now * 1000.0);
                int ts = ComputeSafeRoomEventTimestamp(rawTs, ref lastProjServerTs);
                object[] projData =
                {
                    new UnityEngine.Vector3(start.x, start.y, start.z),
                    new UnityEngine.Vector3(vel.x, vel.y, vel.z),
                    useLeft ? 1 : 2, // ProjectileSource.LeftHand / RightHand
                    ++projectileCounter,
                    true,
                    r, g, b, (byte)255
                };
                object[] ev3 = { ts, (byte)0, projData };
                client.OpRaiseEvent(3, ev3, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
            }
            catch { }
        }
    AfterSnowballLaunch:

        // #8 Rope swing push RPC (Mode 103, safe within 5m)
        if (s.mode == 103 && activeRopeId >= 0 && s.ropeSwingViewId > 0 && now >= nextRopeVelAt)
        {
            nextRopeVelAt = now + 1.25;
            try
            {
                float dir = Math.Sin(now * 2.2 + Slot * 0.9) >= 0 ? 1f : -1f;
                object[] parms = { activeRopeId, activeRopeBone, new UnityEngine.Vector3(dir * 3.2f, 0f, 0f), true };
                var rpc = new Hashtable { { (byte)0, s.ropeSwingViewId }, { (byte)4, parms } };
                if (s.ropeSetVelRpcIndex >= 0) rpc[(byte)5] = (byte)s.ropeSetVelRpcIndex;
                else rpc[(byte)3] = "SetVelocity";
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendUnreliable);
            }
            catch { }
        }

        if (!beta)
            return;

        // #9 Anywhere Water Splash & Expanding Ripple FX (Beta only - own viewId, pos == rig, >= 0.70s spacing)
        bool splashTriggered = s.splashSeq != lastSplashSeq;
        if (splashTriggered) lastSplashSeq = s.splashSeq;
        bool autoSplashFire = pendingAutoSplash;
        pendingAutoSplash = false;
        bool splashAuraDue = s.splashAura && (now - lastSplashSentAt) >= (0.95 + (Slot % 5) * 0.14);
        if ((splashTriggered || autoSplashFire || splashAuraDue) && now - lastSplashSentAt >= 0.70)
        {
            lastSplashSentAt = now;
            SendSplashEffectRpcInternal(s);
        }

        // #10 Golden Cosmetic Sparkle Burst & Chime (own viewId, empty valid packed arrays + playfx = true)
        bool sparkleTriggered = s.sparkleSeq != lastSparkleSeq;
        if (sparkleTriggered) lastSparkleSeq = s.sparkleSeq;
        bool tpSparkle = s.autoSparkle && s.tpSeq != lastSparkleTpSeq;
        if (tpSparkle) lastSparkleTpSeq = s.tpSeq;
        bool sparkleLoopDue = s.sparkleLoop && (now - lastSparkleSentAt) >= (3.15 + (Slot % 5) * 0.25);
        if ((sparkleTriggered || tpSparkle || sparkleLoopDue) && now - lastSparkleSentAt >= 1.0)
        {
            lastSparkleSentAt = now;
            SendCosmeticSparkleRpcInternal(s);
        }

        // #13 Geode Crystal Crack FX (RPC_PlayGeodeEffect, 0m < 3m safe)
        bool geodeBurst = s.geodeSeq != lastGeodeSeq;
        if (geodeBurst) lastGeodeSeq = s.geodeSeq;
        bool geodeLoopDue = s.geodeFxLoop && (now - lastGeodeSentAt) >= (0.95 + (Slot % 5) * 0.16);
        if ((geodeBurst || geodeLoopDue) && now - lastGeodeSentAt >= 0.85)
        {
            lastGeodeSentAt = now;
            SendGeodeEffectRpcInternal(s);
        }

        // #14 Surface Hand-Tap Particle & Audio FX (OnHandTapRPC, bounded material index, StiltID.None = -1)
        if (s.handTapFxMode > 0 && (now - lastHandTapFxSentAt) >= (0.55 + (Slot % 5) * 0.10))
        {
            lastHandTapFxSentAt = now;
            int presetIdx = s.handTapFxMode == 11 ? (handTapCycleCursor++ % 10) : ClampInt(s.handTapFxMode - 1, 0, 9);
            SendHandTapFxRpcInternal(s, presetIdx);
        }

        // #15 Snowball Burst Aura & Target Gun (RoomSystem Event 3, subcode 6, PlayerEffect.SNOWBALL_IMPACT = 0)
        bool snowBurstActive = s.snowBurstGunActor > 0 || s.snowBurstFxMode > 0;
        double snowBurstGap = s.snowBurstGunActor > 0 ? 0.95 : (1.15 + (Slot % 6) * 0.22);
        if (snowBurstActive && (now - lastSnowBurstSentAt) >= snowBurstGap)
        {
            int burstTarget = ResolveSnowBurstTargetActor(s, ActorNumber, Slot, ref snowBurstWaveCursor);
            if (burstTarget > 0)
            {
                lastSnowBurstSentAt = now;
                SendSnowBurstPlayerEffectInternal(burstTarget, now);
            }
        }

        // #16 Quest Score Badge Counter (RPC_UpdateQuestScore, strictly monotonic non-decreasing)
        if (s.questScoreMode > 0)
        {
            bool modeChanged = s.questScoreMode != lastQuestScoreMode;
            double gap = s.questScoreMode == 4 ? (1.6 + (Slot % 5) * 0.2) : 8.0;
            if (modeChanged || (now - lastQuestScoreSentAt) >= gap)
            {
                lastQuestScoreMode = s.questScoreMode;
                int nextScore = ResolveQuestScoreForTick(s.questScoreMode, lastQuestScoreSent, Slot, s.betaUnlocked);
                if (nextScore >= 0 && (modeChanged || nextScore > lastQuestScoreSent || (now - lastQuestScoreSentAt) >= 8.0))
                {
                    lastQuestScoreSent = nextScore;
                    lastQuestScoreSentAt = now;
                    SendQuestScoreRpcInternal(s, nextScore);
                }
            }
        }
        else
        {
            lastQuestScoreMode = 0;
        }

        // #17 Ranked Tier Badge Flex (RPC_UpdateRankedInfo, strictly clamped 100..4000 ELO & 0..MaxRank)
        if (s.rankedBadgeMode > 0)
        {
            bool modeChanged = s.rankedBadgeMode != lastRankedBadgeMode;
            double gap = s.rankedBadgeMode == 5 ? (2.2 + (Slot % 5) * 0.25) : 10.0;
            if (modeChanged || (now - lastRankedBadgeSentAt) >= gap)
            {
                lastRankedBadgeMode = s.rankedBadgeMode;
                var rb = ResolveRankedBadgeForTick(s.rankedBadgeMode, s.rankedMaxTier, rankedBadgeCycleStep, Slot, s.betaUnlocked);
                if (rb.valid)
                {
                    rankedBadgeCycleStep++;
                    lastRankedBadgeSentAt = now;
                    SendRankedInfoRpcInternal(s, rb.elo, rb.tier);
                }
            }
        }
        else
        {
            lastRankedBadgeMode = 0;
        }

        // #18 GTFX Lightshow Combo (choreographed 5-step cycle at safe rate)
        if (s.gtfxShow && (now - lastGtfxShowStepAt) >= (0.85 + (Slot % 5) * 0.12))
        {
            lastGtfxShowStepAt = now;
            int step = gtfxShowStep;
            gtfxShowStep = (gtfxShowStep + 1) % 5;
            switch (step)
            {
                case 0:
                    if (now - lastSparkleSentAt >= 3.10) { lastSparkleSentAt = now; SendCosmeticSparkleRpcInternal(s); }
                    break;
                case 1:
                    if (now - lastSplashSentAt >= 0.70) { lastSplashSentAt = now; SendSplashEffectRpcInternal(s); }
                    break;
                case 2:
                    if (now - lastGeodeSentAt >= 0.85) { lastGeodeSentAt = now; SendGeodeEffectRpcInternal(s); }
                    break;
                case 3:
                    SendSnowBurstPlayerEffectInternal(ActorNumber, now);
                    break;
                default:
                    if (now - lastHandTapFxSentAt >= 0.45) { lastHandTapFxSentAt = now; SendHandTapFxRpcInternal(s, 2); }
                    break;
            }
        }
        // #19 Hoverboard Stunt Ramp Drop (#9, Beta only)
        if (s.hoverboardRampDrop && s.freeHoverboardViewId > 0 && now >= nextRampDropAt)
        {
            nextRampDropAt = now + 2.8 + Slot * 0.55;
            try
            {
                V3 fwd = RigMath.Rotate(RigMath.FromYawDeg(yaw), new V3(0f, 0f, 1f));
                V3 dropPos = new V3(pose.x + fwd.x * 0.65f, pose.y + 0.35f, pose.z + fwd.z * 0.65f);
                V3 dropVel = new V3(fwd.x * 4.2f, 4.5f, fwd.z * 4.2f);
                V3 hc = ComputeShowmanshipColor(s, Slot, now);
                object[] parms =
                {
                    (Slot & 1) == 1,
                    PackWorldPosForNetwork(dropPos),
                    PackQuaternionForNetwork(bodyRot.x, bodyRot.y, bodyRot.z, bodyRot.w),
                    PackWorldPosForNetwork(dropVel),
                    PackWorldPosForNetwork(new V3(2.4f, 1.8f, 0f)),
                    PackColorForNetwork(hc.x, hc.y, hc.z),
                    s.hoverboardSkinActor
                };
                var rpc = new Hashtable { { (byte)0, s.freeHoverboardViewId }, { (byte)4, parms } };
                if (s.dropBoardRpcIndex >= 0) rpc[(byte)5] = (byte)s.dropBoardRpcIndex;
                else rpc[(byte)3] = "DropBoard_RPC";
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
            }
            catch { }
        }

        // #20 Footstep Surface Trail (#3, Beta only)
        if (s.footstepTrailMode > 0 && (now - lastFootstepTrailAt) >= (0.38 + (Slot % 4) * 0.06))
        {
            if (!hasLastFootstepPos || DistSq(pose, lastFootstepPos) > 0.25f * 0.25f)
            {
                hasLastFootstepPos = true;
                lastFootstepPos = pose;
                lastFootstepTrailAt = now;
                int pIdx = s.footstepTrailMode == 11 ? (footstepCycleCursor++ % 10) : ClampInt(s.footstepTrailMode - 1, 0, 9);
                SendHandTapFxRpcInternal(s, pIdx);
            }
        }

        // #21 Water-Walk Ripple Trail (#4, Beta only)
        if (s.waterWalkTrail && (now - lastWaterWalkAt) >= (0.62 + (Slot % 5) * 0.10))
        {
            if (!hasLastWaterWalkPos || DistSq(pose, lastWaterWalkPos) > 0.20f * 0.20f)
            {
                hasLastWaterWalkPos = true;
                lastWaterWalkPos = pose;
                lastWaterWalkAt = now;
                try
                {
                    object[] parms =
                    {
                        new UnityEngine.Vector3(pose.x, pose.y - 0.35f, pose.z),
                        new UnityEngine.Quaternion(0f, 0f, 0f, 1f),
                        MaxSafeSplashScale,
                        MaxSafeSplashRadius,
                        false,
                        true
                    };
                    var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
                    if (s.playSplashRpcIndex >= 0) rpc[(byte)5] = (byte)s.playSplashRpcIndex;
                    else rpc[(byte)3] = "RPC_PlaySplashEffect";
                    client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
                }
                catch { }
            }
        }

        // #22 Beat-Synced FX Pulse (#5, Beta only)
        if (s.beatSyncFx)
        {
            float beatLvl = Math.Max(BotMusicDj.CurrentBassLevel, Math.Max(s.micLevel, MicPipeline.CurrentLevel));
            if (ShouldTriggerBeatFx(beatLvl, now, lastBeatSyncFxAt))
            {
                lastBeatSyncFxAt = now;
                int bStep = beatSyncStep;
                beatSyncStep = (beatSyncStep + 1) % 4;
                switch (bStep)
                {
                    case 0:
                        if (now - lastSparkleSentAt >= 3.10) { lastSparkleSentAt = now; SendCosmeticSparkleRpcInternal(s); }
                        break;
                    case 1:
                        if (now - lastSplashSentAt >= 0.65) { lastSplashSentAt = now; SendSplashEffectRpcInternal(s); }
                        break;
                    case 2:
                        SendSnowBurstPlayerEffectInternal(ActorNumber, now);
                        break;
                    default:
                        if (now - lastHandTapFxSentAt >= 0.40) { lastHandTapFxSentAt = now; SendHandTapFxRpcInternal(s, 2); }
                        break;
                }
            }
        }

        // #2 Staggered Gold Wave Choreography (Beta only, >= 2.45s gap per bot so unmodded PS never drops)
        if (s.goldWaveChoreo && IsGoldWaveDue(Slot, Math.Max(1, s.botCount), now, lastSparkleSentAt))
        {
            lastSparkleSentAt = now;
            SendCosmeticSparkleRpcInternal(s);
        }

        // #3 Quest Points Celebration Chime (RoomSystem Event 13, slot 0 only to keep lobby crisp)
        if (s.questPointsChimeSeq != lastQuestPointsChimeSeq)
        {
            lastQuestPointsChimeSeq = s.questPointsChimeSeq;
            if (Slot == 0 && (now - lastQuestChimeAt) >= 1.5)
            {
                lastQuestChimeAt = now;
                try
                {
                    int rawTs = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(now * 1000.0);
                    int ts = ComputeSafeRoomEventTimestamp(rawTs, ref lastSnowBurstServerTs);
                    object[] ev3 = { ts, (byte)13, new object[] { 8 } };
                    client.OpRaiseEvent(3, ev3, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
                }
                catch { }
            }
        }

        // #6 Self-Only Instrument Riff (RPC_PlaySelfOnlyInstrument, Beta only)
        if (s.selfInstrumentRiffMode > 0 && (now - lastSelfInstrAt) >= (0.42 + (Slot % 4) * 0.08))
        {
            lastSelfInstrAt = now;
            try
            {
                int[] penta = { 0, 2, 4, 7, 9, 12, 9, 7, 4, 2 };
                int[] arp = { 0, 4, 7, 11, 7, 4 };
                int step = selfInstrStep++;
                int noteIdx = s.selfInstrumentRiffMode switch
                {
                    1 => penta[step % penta.Length],
                    2 => arp[(step + Slot) % arp.Length],
                    _ => Math.Abs((step * 7 + Slot * 3) % 12)
                };
                object[] parms = { 0, noteIdx, 0.85f };
                var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
                if (s.playSelfInstrumentRpcIndex >= 0) rpc[(byte)5] = (byte)s.playSelfInstrumentRpcIndex;
                else rpc[(byte)3] = "RPC_PlaySelfOnlyInstrument";
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
            }
            catch { }
        }

        // #15 One-String Guitar & Drum Jam Band (RPC_PlayDrum + RPC_PlaySelfOnlyInstrument, Beta only)
        if (s.betaUnlocked && s.jamBandMode > 0 && (now - lastJamBandAt) >= (0.60 + (Slot % 4) * 0.15))
        {
            lastJamBandAt = now;
            try
            {
                var beat = ComputeJamBandBeat(s.jamBandMode, Slot, s.jamBandDrumCount, jamBandStep++);
                if (beat.playDrum)
                {
                    object[] parms = { beat.drumIndex, beat.drumVol };
                    var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
                    if (s.playDrumRpcIndex >= 0) rpc[(byte)5] = (byte)s.playDrumRpcIndex;
                    else rpc[(byte)3] = "RPC_PlayDrum";
                    client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
                }
                else
                {
                    object[] parms = { beat.selfOnlyIdx, beat.noteIndex, beat.drumVol };
                    var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
                    if (s.playSelfInstrumentRpcIndex >= 0) rpc[(byte)5] = (byte)s.playSelfInstrumentRpcIndex;
                    else rpc[(byte)3] = "RPC_PlaySelfOnlyInstrument";
                    client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
                }
            }
            catch { }
        }

        // #8 Spider Skitter Footstep SFX (vanilla RPC_PlayHandTap synced to procedural limb touchdowns)
        if (ShouldEmitSpiderSkitterTap(s, now, lastFormationLowerLimb))
        {
            lastSpiderSkitterSeq = s.spiderSkitterSeq;
            lastSpiderSkitterAt = now;
            try
            {
                int soundIdx = (s.surfaceMatIndices != null && s.surfaceMatIndices.Length > 0 && s.surfaceMatIndices[0] >= 0)
                    ? s.surfaceMatIndices[0]
                    : 0;
                object[] parms = { soundIdx, s.spiderSkitterIsLeft, 0.09f };
                var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
                if (s.playHandTapRpcIndex >= 0) rpc[(byte)5] = (byte)s.playHandTapRpcIndex;
                else rpc[(byte)3] = "RPC_PlayHandTap";
                client?.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
            }
            catch { }
        }

        // #7 Ambient Hand-Tap Beatbox Loop (RPC_PlayHandTap, tapVolume strictly <= 0.1f)
        if (s.handTapBeatboxMode > 0 && (now - lastHandTapBeatboxAt) >= (0.36 + (Slot % 3) * 0.06))
        {
            lastHandTapBeatboxAt = now;
            try
            {
                int step = beatboxStep++;
                int presetIdx = s.handTapBeatboxMode switch
                {
                    1 => (step & 1) == 0 ? 5 : 6, // Wood / Leaves bongo feel
                    2 => (step % 3) == 0 ? 2 : 7, // Crystal / Glass chimes
                    3 => (step & 1) == 0 ? 4 : 9, // Metal / Stone tech
                    _ => step % 10
                };
                int soundIdx = (s.surfaceMatIndices != null && presetIdx < s.surfaceMatIndices.Length && s.surfaceMatIndices[presetIdx] >= 0)
                    ? s.surfaceMatIndices[presetIdx]
                    : presetIdx;
                bool isLeft = (step & 1) == 1;
                object[] parms = { soundIdx, isLeft, 0.09f };
                var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
                if (s.playHandTapRpcIndex >= 0) rpc[(byte)5] = (byte)s.playHandTapRpcIndex;
                else rpc[(byte)3] = "RPC_PlayHandTap";
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
            }
            catch { }
        }

        // #15 Non-Cosmetic Hand Item Toggle Flash (owner-only safe RPC)
        if (s.nonCosmHandFlash && (now - lastNonCosmFlashAt) >= 0.65)
        {
            lastNonCosmFlashAt = now;
            nonCosmFlashState = !nonCosmFlashState;
            if (nonCosmFlashState) nonCosmFlashLeft = !nonCosmFlashLeft;
            try
            {
                object[] parms = { nonCosmFlashState, nonCosmFlashLeft };
                var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms } };
                if (s.nonCosmHandRpcIndex >= 0) rpc[(byte)5] = (byte)s.nonCosmHandRpcIndex;
                else rpc[(byte)3] = "EnableNonCosmeticHandItemRPC";
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
            }
            catch { }
        }

        // #20 Tag-Effect Rainbow Impact Burst (RoomSystem Event 1, uses custom projectile color)
        if (s.rainbowImpactBurst && (now - lastImpactBurstAt) >= (0.75 + (Slot % 4) * 0.12))
        {
            lastImpactBurstAt = now;
            try
            {
                V3 ic = ResolveProjectileColor(s, Slot, now);
                int rawTs = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(now * 1000.0);
                int ts = ComputeSafeRoomEventTimestamp(rawTs, ref lastImpactServerTs);
                object[] impactData =
                {
                    new UnityEngine.Vector3(pose.x, pose.y + 0.25f, pose.z),
                    ic.x, ic.y, ic.z, 1.0f,
                    ++projectileCounter
                };
                object[] ev3 = { ts, (byte)1, impactData };
                client.OpRaiseEvent(3, ev3, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
            }
            catch { }
        }

        // #1 & #2 Native Size Sync note:
        // VRRigSerializer.RPC_UpdateNativeSize has NO [PunRPC] attribute in live Gorilla Tag,
        // so bots never send it over Photon PUN. Scale sync is handled cleanly through
        // GTPlayer.SetNativeScale + SizeManager Harmony override + BananaConsole Event 69.

        // #6 Bot Rope Swing Orchestra (Mode 111: synchronized wave whips within <= 1.2m of rope bone)
        if (s.mode == 111 && s.nearRopeId >= 0 && s.ropeSwingViewId > 0 && (now - lastRopeWhipAt) >= 0.65)
        {
            lastRopeWhipAt = now;
            try
            {
                int boneIdx = Math.Clamp(2 + (Slot % 5), 1, 7);
                float phase = (float)(now * 2.4 + Slot * 0.85);
                var vel = new UnityEngine.Vector3(MathF.Sin(phase) * 18f, 2.5f, MathF.Cos(phase) * 18f);
                object[] parms = { s.nearRopeId, boneIdx, vel, true };
                var rpc = new Hashtable { { (byte)0, s.ropeSwingViewId }, { (byte)4, parms } };
                if (s.ropeSetVelRpcIndex >= 0) rpc[(byte)5] = (byte)s.ropeSetVelRpcIndex;
                else rpc[(byte)3] = "SetVelocity";
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendUnreliable);
            }
            catch { }
        }

        // #11 Synced Sub-Cosmetic & Collectible Cycle (RPC_SetCollectionCycleIndex / RPC_BroadcastSubCosmeticSignal)
        if (s.betaUnlocked && s.botSubCosmeticCycle && s.botSubCosmeticPackedId > 0 && (now - lastSubCosmCycleAt) >= 0.85)
        {
            lastSubCosmCycleAt = now;
            subCosmCycleStep = (subCosmCycleStep + 1) % 8;
            try
            {
                if (s.subCosmeticCycleRpcIndex >= 0)
                {
                    object[] parms = { new[] { s.botSubCosmeticPackedId, subCosmCycleStep, 1 << subCosmCycleStep } };
                    var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms }, { (byte)5, (byte)s.subCosmeticCycleRpcIndex } };
                    client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
                }
                else if (s.subCosmeticSignalRpcIndex >= 0)
                {
                    object[] parms = { new[] { s.botSubCosmeticPackedId, subCosmCycleStep } };
                    var rpc = new Hashtable { { (byte)0, viewId }, { (byte)4, parms }, { (byte)5, (byte)s.subCosmeticSignalRpcIndex } };
                    client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendUnreliable);
                }
            }
            catch { }
        }
    }

    public static bool CanSendNativeSizeRpc(double lastSentAt, double now) => (now - lastSentAt) >= 1.50;

    public static float ResolveBotNativeSize(BotState s, int slot, double now, float audioLevel)
    {
        if (s == null || !s.ownerUnlocked) return 1.0f;
        float maxAllowed = s.ownerUnlocked ? 10.0f : 1.0f;
        if (s.botScaleOrchestraMode > 0)
        {
            float localScale = float.IsFinite(s.localNativeSize) ? Math.Clamp(s.localNativeSize, 0.10f, 10.0f) : 1.0f;
            return s.botScaleOrchestraMode switch
            {
                1 => localScale, // Match My Size
                2 => Math.Clamp(1.0f / Math.Max(0.10f, localScale), 0.10f, maxAllowed), // Inverted
                3 => Math.Clamp(0.25f + (Math.Abs(slot) % 8) * 0.45f, 0.10f, maxAllowed), // Small-to-Giant Cascade
                _ => 1.0f
            };
        }
        if (s.botScalePulseMode > 0)
        {
            float wave;
            switch (s.botScalePulseMode)
            {
                case 1:
                    wave = 0.5f + 0.5f * MathF.Sin((float)(now * 1.15));
                    break;
                case 2:
                    wave = 0.5f + 0.5f * MathF.Sin((float)(now * 1.35 + slot * 0.85));
                    break;
                default:
                    wave = audioLevel > 0.02f
                        ? Math.Clamp(audioLevel * 1.8f, 0f, 1f)
                        : (0.5f + 0.5f * MathF.Sin((float)(now * 0.9 + slot * 0.5)));
                    break;
            }
            float lo = 0.28f;
            float baseTarget = float.IsFinite(s.botNativeSizeScale) ? s.botNativeSizeScale : 1.0f;
            float hi = s.ownerUnlocked ? Math.Clamp(Math.Max(1.8f, baseTarget), 1.0f, 5.0f) : 1.0f;
            return Math.Clamp(lo + (hi - lo) * wave, 0.10f, maxAllowed);
        }
        if (s.botNativeSizeEnabled)
        {
            float raw = float.IsFinite(s.botNativeSizeScale) ? s.botNativeSizeScale : 1.0f;
            return Math.Clamp(raw, 0.10f, maxAllowed);
        }
        return 1.0f;
    }

    internal static int ComputeWearableLightshowBits(int mode, int slot, double nowSec, float audioLevel)
    {
        if (mode <= 0) return 0;
        double t = double.IsFinite(nowSec) ? nowSec : 0.0;
        float lvl = float.IsFinite(audioLevel) ? Math.Clamp(audioLevel, 0f, 1f) : 0f;
        int s = Math.Abs(slot);
        return mode switch
        {
            1 => ((int)(t * 2.5 + s) % 3) switch
            {
                0 => 0x00010101,
                1 => 0x00020202,
                _ => 0x00000000
            },
            2 => 1 << ((int)(t * 3.0 + s) & 7),
            3 => ((int)(t * 4.0 + s * 3) & 0xFF) | 0x01,
            4 => (Math.Sin(t * 6.283185 + s * 0.5) + lvl * 0.6 > 0.25) ? 0x00030303 : 0x00010100,
            _ => 0
        };
    }

    internal static (bool playDrum, int drumIndex, float drumVol, int selfOnlyIdx, int noteIndex) ComputeJamBandBeat(int jamMode, int slot, int drumCount, int stepIndex)
    {
        int safeDrumCount = Math.Max(1, Math.Min(drumCount, 16));
        int s = Math.Abs(slot);
        int st = Math.Abs(stepIndex);
        int drumIndex = (st + s) % safeDrumCount;
        bool playDrum = (jamMode == 3 || jamMode == 4) || (s % 2 == 0);
        int[] scale = jamMode == 2 ? new[] { 0, 3, 5, 7, 10, 7, 5, 3 } : new[] { 0, 2, 4, 7, 9, 7, 4, 2 };
        int noteIndex = scale[(st + s) % scale.Length];
        float rawVol = jamMode switch
        {
            1 => 0.62f + 0.14f * (st % 2),
            2 => 0.72f + 0.12f * (st % 2),
            3 => 0.55f + 0.25f * ((st + s) % 2),
            4 => 0.45f + 0.10f * ((st + s) % 4),
            _ => 0.55f
        };
        float vol = Math.Clamp(float.IsFinite(rawVol) ? rawVol : 0.55f, 0.35f, 0.85f);
        return (playDrum, drumIndex, vol, 0, noteIndex);
    }

    internal static void ComputeStageModePoseForTest(int mode, V3 anchorPos, int slot, int n, double now, out V3 pose, out Q4 bodyRot, out Q4 headRot, out V3 lHandPos, out V3 rHandPos, out int handPosition)
    {
        int count = Math.Max(1, n);
        int s = Math.Max(0, slot);
        double t = double.IsFinite(now) ? now : 0.0;
        switch (mode)
        {
            case 112: // Arcade Cabinet Squad (#5)
                {
                    float offsetX = (s - (count - 1) * 0.5f) * 1.1f;
                    pose = new V3(anchorPos.x + offsetX, anchorPos.y, anchorPos.z + 1.8f);
                    bodyRot = RigMath.FromYawDeg(0f);
                    float bob = MathF.Sin((float)(t * 3.8 + s * 0.9)) * 0.08f;
                    headRot = RigMath.FromUnityEulerDeg(bob * 80f, MathF.Cos((float)(t * 2.1 + s)) * 10f, 0f);
                    float joyX = MathF.Sin((float)(t * 6.5 + s * 1.4)) * 0.10f;
                    float tapY = MathF.Abs(MathF.Sin((float)(t * 9.0 + s * 0.7))) * 0.09f;
                    lHandPos = new V3(-0.18f + joyX, 0.08f, 0.38f);
                    rHandPos = new V3(0.18f, 0.06f + tapY, 0.38f);
                    handPosition = 999999;
                    break;
                }
            case 113: // Shield Phalanx Formation (#8)
                {
                    float spread = count > 1 ? ((float)s / (count - 1) - 0.5f) : 0f;
                    float ang = spread * 1.35f;
                    pose = new V3(anchorPos.x + MathF.Sin(ang) * 1.9f, anchorPos.y, anchorPos.z + MathF.Cos(ang) * 1.9f);
                    float yaw = YawFrom(new V3(pose.x - anchorPos.x, 0f, pose.z - anchorPos.z));
                    bodyRot = RigMath.FromYawDeg(yaw);
                    headRot = RigMath.Identity;
                    float brace = MathF.Sin((float)(t * 2.6 + s * 0.6)) * 0.05f;
                    lHandPos = new V3(-0.22f, 0.18f + brace, 0.44f);
                    rHandPos = new V3(0.22f, 0.18f + brace, 0.44f);
                    handPosition = 999999;
                    break;
                }
            case 114: // Bubble & Cloud Umbrella Parade (#12)
                {
                    int col = s % 2;
                    int row = s / 2;
                    float track = (float)(t * 0.85 + row * 1.15);
                    float x = (col == 0 ? -0.95f : 0.95f) + MathF.Sin(track) * 2.0f;
                    float z = MathF.Cos(track) * 2.4f;
                    float y = anchorPos.y + 0.35f + MathF.Sin((float)(t * 2.2 + s)) * 0.14f;
                    pose = new V3(anchorPos.x + x, y, anchorPos.z + z);
                    bodyRot = RigMath.FromYawDeg(YawFrom(new V3(MathF.Cos(track), 0f, -MathF.Sin(track))));
                    headRot = RigMath.Identity;
                    float sweep = MathF.Sin((float)(t * 3.1 + s * 0.8)) * 0.24f;
                    lHandPos = new V3(-0.22f + sweep, 0.12f, 0.36f);
                    rHandPos = new V3(0.14f, 0.62f, 0.12f);
                    handPosition = 0;
                    break;
                }
            case 115: // Shopping Cart Convoy Derby (#20)
                {
                    double a = t * 1.35 + (Math.PI * 2.0 * s / count);
                    float rx = 3.2f;
                    float rz = 2.1f;
                    pose = new V3(anchorPos.x + (float)Math.Cos(a) * rx, anchorPos.y, anchorPos.z + (float)Math.Sin(a) * rz);
                    float dx = (float)(-Math.Sin(a) * rx);
                    float dz = (float)(Math.Cos(a) * rz);
                    bodyRot = RigMath.FromYawDeg(YawFrom(new V3(dx, 0f, dz)));
                    headRot = RigMath.FromUnityEulerDeg(14f, 0f, MathF.Sin((float)a) * 12f);
                    float bump = MathF.Sin((float)(t * 8.0 + s)) * 0.04f;
                    lHandPos = new V3(-0.22f, -0.04f + bump, 0.42f);
                    rHandPos = new V3(0.22f, -0.04f - bump, 0.42f);
                    handPosition = 999999;
                    break;
                }
            default: // 116: Cheer & Voting Squad (#33 + #34)
                {
                    float spread = count > 1 ? ((float)s / (count - 1) - 0.5f) : 0f;
                    float ang = spread * 1.9f;
                    pose = new V3(anchorPos.x + MathF.Sin(ang) * 2.2f, anchorPos.y, anchorPos.z + MathF.Cos(ang) * 2.2f);
                    bodyRot = RigMath.FromYawDeg(YawFrom(new V3(anchorPos.x - pose.x, 0f, anchorPos.z - pose.z)));
                    headRot = RigMath.FromUnityEulerDeg(-8f, MathF.Sin((float)(t * 2.0 + s)) * 10f, 0f);
                    float twirl = (float)(t * 4.5 + s * 1.1);
                    bool raiseLeft = (((int)(t * 1.6) + s) & 1) == 0;
                    lHandPos = raiseLeft
                        ? new V3(-0.22f + MathF.Cos(twirl) * 0.14f, 0.62f + MathF.Sin(twirl) * 0.08f, 0.18f)
                        : new V3(-0.24f, 0.10f, 0.34f);
                    rHandPos = !raiseLeft
                        ? new V3(0.22f + MathF.Cos(twirl) * 0.14f, 0.62f + MathF.Sin(twirl) * 0.08f, 0.18f)
                        : new V3(0.24f, 0.10f, 0.34f);
                    handPosition = 0;
                    break;
                }
        }
    }

    internal static V3 ComputeRopeOrchestraPoseForTest(BotState s, V3 anchorPos, int slot, int n, double now)
    {
        if (s != null && s.nearRopeId >= 0)
        {
            int count = Math.Max(1, n);
            float ang = slot * (MathF.PI * 2f / count) + (float)(now * 0.35);
            return new V3(
                s.nearRopePos.x + MathF.Cos(ang) * 0.85f,
                s.nearRopePos.y + (slot % 4) * 0.28f,
                s.nearRopePos.z + MathF.Sin(ang) * 0.85f);
        }
        double a = now * 1.1 + Math.PI * 2.0 * slot / Math.Max(1, n);
        return new V3(anchorPos.x + (float)Math.Cos(a) * 2.6f, anchorPos.y + 0.35f, anchorPos.z + (float)Math.Sin(a) * 2.6f);
    }

    static float YawFrom(V3 f) => (float)(Math.Atan2(f.x, f.z) * 180.0 / Math.PI);

    internal V3 EvaluateColorForTest(BotState s, double now) => BotColor(s, now);

    internal static V3 EvaluateFormationThemeColor(int mode, int slot, int count, double now)
    {
        int n = Math.Max(1, count);
        float t = n > 1 ? (float)slot / (n - 1) : 0f;
        float pulse = 0.85f + 0.15f * (float)Math.Sin(now * 2.8 + slot * 0.6);
        return mode switch
        {
            2 => new V3(1.0f, 0.78f + 0.22f * pulse, 0.08f), // Orbit: Neon Gold / Solar Amber
            9 => new V3(1.0f, 0.94f, 0.04f), // Fake Ghost BEES: Bright Bee Yellow
            14 or 23 => slot == 0 ? new V3(0.75f, 1.0f, 0.08f) : ((slot % 2 == 0) ? new V3(0.08f, 0.92f, 0.28f) : new V3(0.32f, 1.0f, 0.14f)), // Centipede / Inchworm: Toxic Lime
            15 or 17 or 18 => slot == 0 ? new V3(1.0f, 0.82f, 0.10f) : ((slot % 2 == 0) ? new V3(0.22f, 0.58f, 0.95f) : new V3(0.45f, 0.54f, 0.64f)), // Heli / Mech / Jet: Tactical Steel/Cyan + Gold
            16 => new V3(1.0f, Math.Clamp(0.10f + t * 0.72f, 0f, 1f), 0.04f), // Sky Dragon: Crimson -> Orange -> Gold
            19 or 21 => (slot % 2 == 0) ? new V3(1.0f, 0.65f, 0.05f) : new V3(0.20f, 0.22f, 0.26f), // Rolling Wheel / Tank Treads: Amber & Gunmetal
            20 => slot == 0 ? new V3(0.95f, 0.08f, 0.18f) : ((slot % 2 == 0) ? new V3(0.38f, 0.12f, 0.72f) : new V3(0.10f, 0.08f, 0.16f)), // Spider/Scorpion: Crimson & Violet/Black
            22 or 26 => (slot % 2 == 0) ? new V3(0.05f, 0.92f * pulse, 1.0f) : new V3(0.25f, 1.0f, 0.60f), // UFO / Tornado: Sci-Fi Cyan & Neon Mint
            24 or 28 => (slot % 2 == 0) ? new V3(1.0f, 0.86f, 0.12f) : new V3(0.96f, 0.96f, 1.0f), // Pyramid / Wave: Championship Gold & White
            25 or 27 => (slot % 2 == 0) ? new V3(1.0f, 0.90f, 0.06f) : new V3(0.12f, 0.12f, 0.14f), // Conveyor / Domino: Hazard Yellow & Black
            29 => (slot % 2 == 0) ? new V3(0.95f, 0.12f, 0.16f) : new V3(1.0f, 0.84f, 0.10f), // Boxing Spar: Crimson & Champion Gold
            48 => slot == 0 ? new V3(1.0f, 0.84f, 0.10f) : ((slot % 2 == 0) ? new V3(0.10f, 0.45f, 0.96f) : new V3(0.56f, 0.34f, 0.16f)), // Pirate Ship: Gold, Ocean Blue & Wood
            49 => slot == 0 ? new V3(0.95f, 0.12f, 0.12f) : ((slot % 2 == 0) ? new V3(0.75f, 0.80f, 0.88f) : new V3(0.16f, 0.18f, 0.22f)), // Gorilla Train: Locomotive Red & Steel
            50 => slot == 0 ? new V3(0.95f, 1.0f, 0.08f) : ((slot % 2 == 0) ? new V3(0.06f, 0.85f, 0.34f) : new V3(0.22f, 0.95f, 0.14f)), // Cobra / Hydra: Venom Emerald & Neon Yellow
            51 => (slot < 4) ? new V3(0.12f, 0.12f, 0.15f) : ((slot % 2 == 0) ? new V3(1.0f, 0.14f, 0.12f) : new V3(1.0f, 0.78f, 0.06f)), // Monster Truck: Racing Crimson & Tire Charcoal
            52 => HsvToRgb(t + (float)(now * 0.08), 0.92f, 1.0f), // Ferris Wheel: Carnival Rainbow/Gold
            55 => (slot % 2 == 0) ? new V3(1.0f, 0.84f, 0.08f) : new V3(0.14f, 0.42f, 1.0f), // Hero Squad: Heroic Gold & Royal Blue
            105 => (slot % 2 == 0) ? new V3(1.0f, 0.84f, 0.10f) : new V3(0.10f, 0.90f, 1.0f), // High-Five Fireworks Ring: Gold & Electric Cyan
            106 => (slot % 2 == 0) ? new V3(0.85f, 0.88f, 0.94f) : new V3(1.0f, 0.82f, 0.10f), // Escalator: Brushed Steel & Safety Gold
            107 => HsvToRgb((float)((now * 0.12 + t) % 1.0), 0.92f, 1.0f), // 3D Cube Cage: Rotating Prism
            108 => (slot % 2 == 0) ? new V3(0.96f, 0.98f, 1.0f) : new V3(0.96f, 0.86f, 0.25f), // Swarm Wings: White & Gold Feathers
            109 => slot == 0 ? new V3(1.0f, 0.82f, 0.14f) : HsvToRgb(t, 0.88f, 1.0f), // Giant Hand Puppet: Gold Palm & Rainbow Fingers
            _ => DefaultBotColor
        };
    }

    // Per-slot color from ColorMode: 0 default yellow, 1 custom/copy RGB, 2 gradient, 3 live rainbow, 4 copy target, 5 flash, 6 strobe random, 7 hard rainbow, 8 fade to black.
    V3 BotColor(BotState s, double now = 0)
    {
        if (s != null && s.mode == 120 && s.hasMyColor && (Slot == 0 || lastFormationLowerLimb))
        {
            return new V3(Math.Clamp(s.myColorR, 0f, 1f), Math.Clamp(s.myColorG, 0f, 1f), Math.Clamp(s.myColorB, 0f, 1f));
        }
        if (s != null && s.visualizer >= 2)
        {
            float visLevel = Math.Max(s.micLevel, MicPipeline.CurrentLevel);
            if (visLevel > 0.01f)
            {
                float wave = 0.65f + 0.55f * (0.5f + 0.5f * (float)Math.Sin(now * 9.0 + Slot * 1.15));
                float slotVis = Math.Clamp(visLevel * wave, 0f, 1.0f);
                float hue = (float)((now * 0.35 + Slot * 0.12 + slotVis * 0.25) % 1.0);
                if (hue < 0f) hue += 1f;
                return HsvToRgb(hue, 0.95f, 0.35f + 0.65f * slotVis);
            }
        }
        if (s != null && s.formationColorTheme && s.mode == 95)
        {
            return Math.Clamp(s.ghostPersona, 0, 4) switch
            {
                0 => new V3(1.0f, 0.42f, 0.48f), // PBBV salmon
                1 => new V3(1.0f, 0.70f, 0.85f), // Daisy09 pale pink
                2 => new V3(0.55f, 0.56f, 0.60f), // Statue stone grey
                3 => new V3(0.18f, 0.92f, 0.34f), // J3VU eerie green
                _ => new V3(0.52f, 0.92f, 1.0f),  // Banshee icy cyan
            };
        }
        if (s != null && s.formationColorTheme && (s.mode == 2 || BotFormationCoordinator.IsFormationMode(s.mode)))
            return EvaluateFormationThemeColor(s.mode, Slot, Math.Max(1, s.botCount), now);
        float spd = s.rainbowSpeed > 0.05f ? s.rainbowSpeed : 1f;
        switch (s.colorMode)
        {
            case 1:
            case 4:
                return new V3(Math.Clamp(s.colorR, 0f, 1f), Math.Clamp(s.colorG, 0f, 1f), Math.Clamp(s.colorB, 0f, 1f));
            case 2:
                if (s.colorGradient != null && s.colorGradient.Length >= 4)
                {
                    int n = Math.Max(1, s.botCount);
                    float t = n > 1 ? (float)Slot / (n - 1) : 0.5f;
                    return SampleGradient(s.colorGradient, t);
                }
                else
                {
                    int n = Math.Max(1, s.botCount);
                    float t = n > 1 ? (float)Slot / (float)n : 0f;
                    return HsvToRgb(t, 1f, 1f);
                }
            case 3:
                {
                    float hue = (float)((now * 0.25 * spd + Slot * 0.14) % 1.0);
                    return HsvToRgb(hue, 1f, 1f);
                }
            case 5: // Flash Color
                {
                    bool bright = ((int)Math.Floor(now * 2.5 * spd + Slot)) % 2 == 0;
                    return bright ? new V3(1f, 1f, 0f) : new V3(0.05f, 0.05f, 0.05f);
                }
            case 6: // Strobe Random Color
                {
                    float h = (float)(((int)Math.Floor(now * 2.6 * spd) * 0.371 + Slot * 0.293) % 1.0);
                    if (h < 0f) h += 1f;
                    return HsvToRgb(h, 1f, 1f);
                }
            case 7: // Hard Rainbow (Red, Green, Blue, Magenta)
                {
                    int idx = ((int)Math.Floor(now * 2.2 * spd) + Slot) & 3;
                    return idx switch
                    {
                        0 => new V3(1f, 0f, 0f),
                        1 => new V3(0f, 1f, 0f),
                        2 => new V3(0f, 0f, 1f),
                        _ => new V3(1f, 0f, 1f)
                    };
                }
            case 8: // Fade To Black
                {
                    float k = 0.5f + 0.5f * (float)Math.Cos(now * 1.8 * spd);
                    bool hasCustom = (s.colorR > 0.02f || s.colorG > 0.02f || s.colorB > 0.02f) &&
                                     (Math.Abs(s.colorR - 1f) > 0.02f || Math.Abs(s.colorG - 1f) > 0.02f || Math.Abs(s.colorB) > 0.02f);
                    V3 baseC = hasCustom
                        ? new V3(Math.Clamp(s.colorR, 0f, 1f), Math.Clamp(s.colorG, 0f, 1f), Math.Clamp(s.colorB, 0f, 1f))
                        : DefaultBotColor;
                    return new V3(baseC.x * k, baseC.y * k, baseC.z * k);
                }
            case 9: // RGB Wave Ripple (#6)
                {
                    float waveHue = (float)((now * 0.45 * spd - Slot * 0.14) % 1.0);
                    if (waveHue < 0f) waveHue += 1f;
                    return HsvToRgb(waveHue, 0.96f, 1.0f);
                }
        }
        return DefaultBotColor;
    }

    static V3 SampleGradient(float[] g, float t)
    {
        int keys = g.Length / 4;
        if (keys == 0) return DefaultBotColor;
        if (t <= g[0]) return new V3(g[1], g[2], g[3]);
        for (int i = 1; i < keys; i++)
        {
            float t1 = g[i * 4];
            if (t <= t1)
            {
                float t0 = g[(i - 1) * 4];
                float span = t1 - t0;
                float f = span > 0.0001f ? (t - t0) / span : 0f;
                int a = (i - 1) * 4, b = i * 4;
                return new V3(
                    g[a + 1] + (g[b + 1] - g[a + 1]) * f,
                    g[a + 2] + (g[b + 2] - g[a + 2]) * f,
                    g[a + 3] + (g[b + 3] - g[a + 3]) * f);
            }
        }
        int last = (keys - 1) * 4;
        return new V3(g[last + 1], g[last + 2], g[last + 3]);
    }

    public void Leave()
    {
        intentionalLeave = true;
        reconnecting = false;
        if (registeredActorNr > 0)
        {
            LobbyTracker.UnregisterBotActor(registeredActorNr);
            registeredActorNr = 0;
        }
        if (voice != null) { MicPipeline.Unsubscribe(voice); try { voice.Leave(); } catch { } voice = null; }
        voiceStarted = false;
        nextVoiceReconnectAt = 0;
        voiceReconnectAttempts = 0;
        voiceHealthySince = 0;
        try { if (client != null) { if (Joined) client.OpLeaveRoom(false); client.Disconnect(); } } catch { }
        client = null;
    }

    // ---- packing: byte-for-byte mirror of VRRig.OnSerializeWrite (see decompiled VRRig.cs) ----
    // The per-view array must match PUN's OnSerializeWrite output: [viewId, isDelta(bool=false),
    // deltaKeys(null),...VRRig fields]. OnSerializeRead does SetReadStream(data, 3), so the VRRig
    // fields MUST start at index 3 - the first 3 slots are the viewId/delta header.
    // VRRig fields with usingNewIK=false (from index 3): headRotation, rotation, usingNewIK=false,
    // rightHandLong, leftHandLong, position, handPosition, packedFields,
    // packedCompetitiveData, packedGTPlayerStats, gtPlayerStatsFlags.
    // Using usingNewIK=false keeps remote GorillaIKMgr.bodyBone at bodyInitialRot (upright) instead
    // of writing a yaw quaternion into bodyBone.localRotation (which knocks the torso onto its side).
    struct NetStats { public int ping, fps, targetFps, flags; }

    static readonly Random rng = new Random();

    // Builds the ping/fps/targetFps/flags the body reports, per the menu's StatsMode:
    // 0 = match the player, 1 = all zero, 2 = valid random values.
    internal static Hashtable BuildBotCustomPropsDiff(string[] desiredKeys, string platformTag, HashSet<string> prevAppliedKeys, ref string prevPlatformTag)
    {
        var diff = new Hashtable();
        var nextKeys = new HashSet<string>(StringComparer.Ordinal);
        if (desiredKeys != null)
        {
            for (int i = 0; i < desiredKeys.Length && nextKeys.Count < 40; i++)
            {
                string raw = desiredKeys[i];
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string k = raw.Trim();
                if (k.Length > 48) k = k.Substring(0, 48);
                if (k == "didTutorial" || k == "platform") continue;
                nextKeys.Add(k);
            }
        }
        if (prevAppliedKeys != null)
        {
            foreach (var oldKey in prevAppliedKeys)
            {
                if (!nextKeys.Contains(oldKey))
                    diff[oldKey] = null;
            }
        }
        foreach (var nk in nextKeys)
            diff[nk] = true;
        if (prevAppliedKeys != null)
        {
            prevAppliedKeys.Clear();
            foreach (var nk in nextKeys) prevAppliedKeys.Add(nk);
        }

        string plat = string.IsNullOrWhiteSpace(platformTag) ? "" : platformTag.Trim();
        if (plat.Length > 24) plat = plat.Substring(0, 24);
        if (plat != prevPlatformTag)
        {
            if (string.IsNullOrEmpty(plat) && !string.IsNullOrEmpty(prevPlatformTag))
                diff["platform"] = null;
            else if (!string.IsNullOrEmpty(plat))
                diff["platform"] = plat;
            prevPlatformTag = plat;
        }
        return diff;
    }

    internal static (int ping, int fps, int targetFps, int flags) ResolveBotNetStatsForTest(BotState s, int seed)
    {
        if (s != null && s.botSpazStats)
        {
            uint h = (uint)(seed * 1103515245 + 12345);
            int ping = (int)(h % 1000u);
            h = h * 1664525u + 1013904223u;
            int fps = 1 + (int)(h % 240u);
            h = h * 1664525u + 1013904223u;
            int[] targets = { 60, 72, 90, 120, 144 };
            int tfps = targets[(int)(h % (uint)targets.Length)];
            return (ping, fps, tfps, 0x1000);
        }
        if (s != null && s.botCustomStatsEnabled)
        {
            return (
                Math.Clamp(s.botCustomPing, 0, 999),
                Math.Clamp(s.botCustomFps, 1, 240),
                Math.Clamp(s.botCustomTargetFps, 1, 240),
                0x1000);
        }
        return (Math.Max(0, s?.myPing ?? 0), s != null && s.myFps > 0 ? s.myFps : 90, s != null && s.myTargetFps > 0 ? s.myTargetFps : 90, 0x1000);
    }

    static NetStats Stats(BotState s)
    {
        if (s != null && (s.botSpazStats || s.botCustomStatsEnabled))
        {
            var ov = ResolveBotNetStatsForTest(s, rng.Next(1, 1000000));
            return new NetStats { ping = ov.ping, fps = ov.fps, targetFps = ov.targetFps, flags = ov.flags };
        }
        var n = new NetStats();
        switch (s.statsMode)
        {
            case 1: // zero
                break;
            case 2: // random but valid
                n.ping = rng.Next(18, 95);
                n.fps = rng.Next(58, 144);
                int[] targets = { 60, 72, 90, 120, 144 };
                n.targetFps = targets[rng.Next(targets.Length)];
                n.flags = 0x1000; // RefreshRate
                break;
            default: // match mine
                n.ping = Math.Max(0, s.myPing);
                n.fps = s.myFps > 0 ? s.myFps : 90;
                n.targetFps = s.myTargetFps > 0 ? s.myTargetFps : 90;
                n.flags = 0x1000; // RefreshRate
                break;
        }
        return n;
    }

    internal struct LocalBotRenderPose
    {
        public V3 Pos;
        public Q4 BodyRot;
        public Q4 HeadRot;
        public V3 LHandPos;
        public Q4 LHandRot;
        public V3 RHandPos;
        public Q4 RHandRot;
        public int HandPosition;
        public bool UsingNewIK;
        public Q4 TargetBodyRot;
        public V3 LeftElbowDir;
        public V3 RightElbowDir;
    }

    internal LocalBotRenderPose GetLocalRenderPose()
    {
        V3 finalPos = overridePos ?? trainPulsePos ?? (emoteActive
            ? new V3(pose.x + emoteWorldOffset.x, pose.y + emoteWorldOffset.y, pose.z + emoteWorldOffset.z)
            : pose);
        if (fullPose)
        {
            return new LocalBotRenderPose
            {
                Pos = finalPos,
                BodyRot = RigMath.Normalize(bodyRot),
                HeadRot = RigMath.Normalize(headRot),
                LHandPos = lHandPos,
                LHandRot = RigMath.Normalize(lHandRot),
                RHandPos = rHandPos,
                RHandRot = RigMath.Normalize(rHandRot),
                HandPosition = handPosition,
                UsingNewIK = copyUsingNewIK,
                TargetBodyRot = copyUsingNewIK ? RigMath.Normalize(targetBodyRot) : RigMath.Identity,
                LeftElbowDir = copyUsingNewIK ? localLeftElbowDir : default,
                RightElbowDir = copyUsingNewIK ? localRightElbowDir : default
            };
        }
        return new LocalBotRenderPose
        {
            Pos = finalPos,
            BodyRot = RigMath.FromYawDeg(yaw),
            HeadRot = RigMath.Identity,
            LHandPos = DefaultLHandPos,
            LHandRot = RigMath.Identity,
            RHandPos = DefaultRHandPos,
            RHandRot = RigMath.Identity,
            HandPosition = handPosition,
            UsingNewIK = false,
            TargetBodyRot = RigMath.Identity
        };
    }

    object[] Pack(bool teleport, NetStats n)
    {
        V3 finalPos = overridePos ?? trainPulsePos ?? (emoteActive
            ? new V3(pose.x + emoteWorldOffset.x, pose.y + emoteWorldOffset.y, pose.z + emoteWorldOffset.z)
            : pose);
        byte voiceLoud = MicPipeline.PuppetSplitAudioMode
            ? (byte)Math.Clamp((int)Math.Round((Slot == 0 ? MicPipeline.PuppetMicLevel : MicPipeline.CurrentLevel) * 240f), 0, 255)
            : (byte)((voice != null && voice.IsTransmitting) ? 180 : 0);
        byte loudness = Math.Max(voiceLoud, lastMonkeLoudness);

        int leftGrabbedActor = 0, rightGrabbedActor = 0;
        bool leftGrabbedIsLeft = false, rightGrabbedIsLeft = false;
        int myActor = ActorNumber;
        if (myActor > 0)
        {
            if (rideLeftGrabbable && LobbyTracker.TryGetActiveHandGrabber(myActor, true, lastPoseNow, out int lgAct, out bool lgLeft))
            {
                leftGrabbedActor = lgAct;
                leftGrabbedIsLeft = lgLeft;
            }
            if (rideRightGrabbable && LobbyTracker.TryGetActiveHandGrabber(myActor, false, lastPoseNow, out int rgAct, out bool rgLeft))
            {
                rightGrabbedActor = rgAct;
                rightGrabbedIsLeft = rgLeft;
            }
        }
        bool holdingHands = leftGrabbedActor > 0 || rightGrabbedActor > 0;
        bool leftGrabbable = rideLeftGrabbable && leftGrabbedActor == 0;
        bool rightGrabbable = rideRightGrabbable && rightGrabbedActor == 0;

        long hbPosRot = lastHoverboardHeld
            ? PackHandPosRotForNetwork(
                lastHoverboardLocalPos.x, lastHoverboardLocalPos.y, lastHoverboardLocalPos.z,
                lastHoverboardLocalRot.x, lastHoverboardLocalRot.y, lastHoverboardLocalRot.z, lastHoverboardLocalRot.w)
            : 0L;

        return PackRigBody(
            viewId, fullPose, finalPos, yaw, headRot, bodyRot, lHandPos, lHandRot, rHandPos, rHandRot,
            teleport, n.ping, n.fps, n.targetFps, n.flags, loudness,
            handPosition, copyUsingNewIK, targetBodyRot, upperArm1, upperArm2,
            leftGrabbable, rightGrabbable, holdingHands,
            leftGrabbedActor, leftGrabbedIsLeft, rightGrabbedActor, rightGrabbedIsLeft,
            (float)Math.Max(0.0, lastPoseNow),
            useReplacementVoice: lastMonkeReplacementVoice,
            hoverboardHeld: lastHoverboardHeld,
            hoverboardLeftHanded: lastHoverboardLeft,
            hoverboardPosRot: hbPosRot,
            hoverboardColor: lastHoverboardColor,
            hoverboardSkinActor: lastHoverboardSkin,
            grabbedRopeId: activeRopeId,
            ropeBoneIndex: activeRopeBone,
            ropeGrabIsLeft: activeRopeIsLeft,
            ropeGrabOffset: activeRopeOffset,
            ropeIsPhotonView: activeRopeIsPhotonView,
            ropeGrabIsBody: activeRopeIsBody,
            mountedSurfaceId: activeSurfaceId,
            mountedSurfaceIsBlock: activeSurfaceIsBlock,
            mountedSurfaceOffset: activeSurfaceOffset);
    }

    internal static object[] PackRigBody(
        int viewId,
        bool fullPose,
        V3 finalPos,
        float yaw,
        Q4 headRot,
        Q4 bodyRot,
        V3 lHandPos,
        Q4 lHandRot,
        V3 rHandPos,
        Q4 rHandRot,
        bool teleport,
        int ping,
        int fps,
        int targetFps,
        int flags,
        byte speakingLoudness = 0,
        int handPosition = 0,
        bool usingNewIK = false,
        Q4 targetBodyRot = default,
        short upperArm1 = 0,
        short upperArm2 = 0,
        bool leftHandGrabbable = false,
        bool rightHandGrabbable = false,
        bool holdingHands = false,
        int leftGrabbedActor = 0,
        bool leftGrabbedIsLeft = false,
        int rightGrabbedActor = 0,
        bool rightGrabbedIsLeft = false,
        float groundTime = 0f,
        bool useReplacementVoice = false,
        bool hoverboardHeld = false,
        bool hoverboardLeftHanded = false,
        long hoverboardPosRot = 0L,
        short hoverboardColor = 0,
        int hoverboardSkinActor = 0,
        int grabbedRopeId = -1,
        int ropeBoneIndex = 5,
        bool ropeGrabIsLeft = false,
        V3 ropeGrabOffset = default,
        bool ropeIsPhotonView = false,
        bool ropeGrabIsBody = false,
        int mountedSurfaceId = -1,
        bool mountedSurfaceIsBlock = false,
        V3 mountedSurfaceOffset = default)
    {
        int headRotation, rotation;
        long rightHand, leftHand;

        if (fullPose)
        {
            headRotation = PackQuaternionForNetwork(headRot.x, headRot.y, headRot.z, headRot.w);
            rotation = PackQuaternionForNetwork(bodyRot.x, bodyRot.y, bodyRot.z, bodyRot.w);
            rightHand = PackHandPosRotForNetwork(rHandPos.x, rHandPos.y, rHandPos.z, rHandRot.x, rHandRot.y, rHandRot.z, rHandRot.w);
            leftHand = PackHandPosRotForNetwork(lHandPos.x, lHandPos.y, lHandPos.z, lHandRot.x, lHandRot.y, lHandRot.z, lHandRot.w);
        }
        else
        {
            float half = (float)(yaw * Math.PI / 180.0 * 0.5);
            float qy = (float)Math.Sin(half), qw = (float)Math.Cos(half);
            headRotation = PackQuaternionForNetwork(0f, 0f, 0f, 1f);
            rotation = PackQuaternionForNetwork(0f, qy, 0f, qw);
            rightHand = PackHandPosRotForNetwork(0.22f, -0.28f, 0.20f, 0f, 0f, 0f, 1f);
            leftHand = PackHandPosRotForNetwork(-0.22f, -0.28f, 0.20f, 0f, 0f, 0f, 1f);
        }

        long position = PackWorldPosForNetwork(finalPos);
        bool onRope = grabbedRopeId >= 0;
        bool onSurface = !onRope && mountedSurfaceId >= 0;

        int packedFields = (teleport ? 256 : 0)
                         | (useReplacementVoice ? 0x200 : 0)
                         | (onRope ? 0x400 : 0)
                         | ((onRope && ropeIsPhotonView) ? 0x800 : 0)
                         | (holdingHands ? 0x1000 : 0)
                         | (hoverboardHeld ? 0x2000 : 0)
                         | ((hoverboardHeld && hoverboardLeftHanded) ? 0x4000 : 0)
                         | (onSurface ? 0x8000 : 0)
                         | (leftHandGrabbable ? 0x40000 : 0)
                         | (rightHandGrabbable ? 0x80000 : 0)
                         | ((int)speakingLoudness << 24);

        int fpsClamped = Math.Min(Math.Max(fps, 0), 255);
        int turnNum = ping == 0 && fps == 0 ? 0 : 22;
        short packedCompetitiveData = (short)(fpsClamped + (turnNum << 8));

        long packedGTPlayerStats = (long)(ushort)ping
                                 | ((long)(ushort)fps << 16)
                                 | ((long)(ushort)targetFps << 32);

        bool emitNewIk = usingNewIK && fullPose;
        var stream = new List<object>(28)
        {
            viewId,
            false,
            null,
            headRotation,
            rotation,
            emitNewIk
        };
        if (emitNewIk)
        {
            stream.Add(PackQuaternionForNetwork(targetBodyRot.x, targetBodyRot.y, targetBodyRot.z, targetBodyRot.w));
            stream.Add(upperArm1);
            stream.Add(upperArm2);
        }
        stream.Add(rightHand);
        stream.Add(leftHand);
        stream.Add(position);
        stream.Add(handPosition);
        stream.Add(packedFields);
        stream.Add(packedCompetitiveData);

        if (onRope)
        {
            stream.Add(grabbedRopeId);
            stream.Add(ropeBoneIndex);
            stream.Add(ropeGrabIsLeft);
            stream.Add(ropeGrabIsBody);
            stream.Add(new UnityEngine.Vector3(ropeGrabOffset.x, ropeGrabOffset.y, ropeGrabOffset.z));
        }
        else if (onSurface)
        {
            stream.Add(mountedSurfaceId);
            stream.Add(false);
            stream.Add(true);
            stream.Add(new UnityEngine.Vector3(mountedSurfaceOffset.x, mountedSurfaceOffset.y, mountedSurfaceOffset.z));
            stream.Add(mountedSurfaceIsBlock);
        }
        if (hoverboardHeld)
        {
            stream.Add(hoverboardPosRot);
            stream.Add(hoverboardColor);
            stream.Add(hoverboardSkinActor);
        }
        if (holdingHands)
        {
            stream.Add(true);
            stream.Add(true);
            stream.Add(leftGrabbedActor);
            stream.Add(leftGrabbedIsLeft);
            stream.Add(rightGrabbedActor);
            stream.Add(rightGrabbedIsLeft);
            stream.Add(groundTime);
            stream.Add(groundTime);
        }
        stream.Add(packedGTPlayerStats);
        stream.Add(flags);
        return stream.ToArray();
    }

    // Mirrors BitPackUtils.PackQuaternionForNetwork: pick largest axis, store 3 comps in 9 bits each.
    internal static int PackQuaternionForNetwork(float qx, float qy, float qz, float qw)
    {
        if (!float.IsFinite(qx) || !float.IsFinite(qy) || !float.IsFinite(qz) || !float.IsFinite(qw))
        { qx = 0f; qy = 0f; qz = 0f; qw = 1f; }
        float m = (float)Math.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
        if (float.IsFinite(m) && m > 1e-6f) { qx /= m; qy /= m; qz /= m; qw /= m; }
        else { qx = 0f; qy = 0f; qz = 0f; qw = 1f; }

        float ax = Math.Abs(qx), ay = Math.Abs(qy), az = Math.Abs(qz), aw = Math.Abs(qw);
        float max = ax; int axis = 0;
        if (ay > max) { max = ay; axis = 1; }
        if (az > max) { max = az; axis = 2; }
        if (aw > max) { max = aw; axis = 3; }

        bool neg; float a, b, c;
        switch (axis)
        {
            case 0: neg = qx < 0f; a = qy; b = qz; c = qw; break;
            case 1: neg = qy < 0f; a = qx; b = qz; c = qw; break;
            case 2: neg = qz < 0f; a = qx; b = qy; c = qw; break;
            default: neg = qw < 0f; a = qx; b = qy; c = qz; break;
        }
        if (neg) { a = -a; b = -b; c = -c; }

        int i9 = ClampInt((int)Math.Round((a + 0.707107f) * 361.33145f), 0, 511);
        int i10 = ClampInt((int)Math.Round((b + 0.707107f) * 361.33145f), 0, 511);
        int i11 = ClampInt((int)Math.Round((c + 0.707107f) * 361.33145f), 0, 511);
        return i9 + (i10 << 9) + (i11 << 18) + (axis << 27);
    }

    // Mirrors BitPackUtils.PackHandPosRotForNetwork.
    internal static long PackHandPosRotForNetwork(float px, float py, float pz, float qx, float qy, float qz, float qw)
    {
        if (!float.IsFinite(px)) px = 0f;
        if (!float.IsFinite(py)) py = 0f;
        if (!float.IsFinite(pz)) pz = 0f;
        long n1 = ClampInt((int)Math.Round(px * 512f) + 1024, 0, 2047);
        long n2 = ClampInt((int)Math.Round(py * 512f) + 1024, 0, 2047);
        long n3 = ClampInt((int)Math.Round(pz * 512f) + 1024, 0, 2047);
        long n4 = PackQuaternionForNetwork(qx, qy, qz, qw);
        return n1 + (n2 << 11) + (n3 << 22) + (n4 << 33);
    }

    // Mirrors BitPackUtils.PackWorldPosForNetwork.
    internal static long PackWorldPosForNetwork(V3 p) => PackAxis(p.x) + (PackAxis(p.y) << 21) + (PackAxis(p.z) << 42);
    static long PackAxis(float v) => float.IsFinite(v) ? ClampInt((int)Math.Round(v * 1024f) + 1048576, 0, 2097151) : 1048576;

    static int ClampInt(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);

    static V3 Norm(V3 v)
    {
        float m = (float)Math.Sqrt(v.x * v.x + v.z * v.z);
        return m < 0.0001f ? new V3(0, 0, 1) : new V3(v.x / m, 0, v.z / m);
    }

    static V3 Norm3D(V3 v)
    {
        float m = (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        return m < 0.0001f ? new V3(0, 1, 0) : new V3(v.x / m, v.y / m, v.z / m);
    }

    static V3 StepTowardsThreshold(V3 current, V3 target, float threshold, float maxStep)
    {
        float dx = target.x - current.x, dy = target.y - current.y, dz = target.z - current.z;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (dist <= threshold) return current;
        if (dist <= maxStep || dist < 0.0001f) return target;
        float s = maxStep / dist;
        return new V3(current.x + dx * s, current.y + dy * s, current.z + dz * s);
    }

    static Q4 RotateTowardsThreshold(Q4 current, Q4 target, float thresholdDeg, float maxStepDeg)
    {
        Q4 a = RigMath.Normalize(current);
        Q4 b = RigMath.Normalize(target);
        float dot = Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w);
        if (dot > 1f) dot = 1f;
        float angleDeg = (float)(2.0 * Math.Acos(dot) * 180.0 / Math.PI);
        if (angleDeg <= thresholdDeg) return a;
        if (angleDeg <= maxStepDeg || angleDeg < 0.001f) return b;
        return RigMath.Normalize(RigMath.Slerp(a, b, maxStepDeg / angleDeg));
    }

    static V3 MoveTowards(V3 a, V3 b, float step)
    {
        float dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (dist <= step || dist < 0.0001f) return b;
        return new V3(a.x + dx / dist * step, a.y + dy / dist * step, a.z + dz / dist * step);
    }
}
