using System;
using System.Collections.Generic;

namespace BotEngine;

public sealed class BotPartyCoordinator
{
    public const int ModeCongaLine = 31;
    public const int ModeRedLightGreenLight = 32;
    public const int ModeHighFive = 33;
    public const int ModeVipBodyguards = 34;
    public const int ModeCheerleader = 35;
    public const int ModeParkourTrail = 36;
    public const int ModeFreezeDance = 37;
    public const int ModeAiTourGuide = 38;
    public const int ModeSkyShapes = 39;
    public const int ModeGestureCompanion = 40;
    public const int ModeWallCling = 41;
    public const int ModeTrampolineBounce = 42;
    public const int ModeInvertedMirror = 43;
    public const int ModeRollerCoaster = 44;
    public const int ModeSimonSays = 47;
    public const int ModeTriviaHost = 53;
    public const int ModeLobbyNarrator = 54;
    public const int ModeHeroSquad = 55;
    public const int ModeDominoWave = 66;
    public const int ModeFlipTroupe = 67;
    public const int ModeBreakdanceCrew = 68;
    public const int ModeHandCongaChain = 69;
    public const int ModeZeroGMatrix = 70;
    public const int ModeTagEvader = 77;
    public const int ModeBoomboxConcert = 94;
    public const int ModeGhostPersona = 95;
    public const int ModeEchoGhost = 96;
    public const int ModeGhostSequencer = 97;
    public const int ModeCinematicDirector = 98;
    public const int ModeDanceBattle = 99;
    public const int ModeBetaRedLightGreenLight = 100;
    public const int ModeWallClimbParkour = 101;

    // Static trivia state so AiBotBrain voice recognition can submit answers immediately
    private static readonly object triviaGate = new();
    private static volatile bool triviaActive;
    private static int triviaQuestionIdx = -1;
    private static bool triviaWaitingAnswer;
    private static double triviaAskedAt = -100.0;
    private static double triviaCelebrateUntil = -100.0;
    private static double triviaNextAt = -100.0;
    private static string triviaLastWinner = "";
    private static readonly Dictionary<string, int> triviaScores = new(StringComparer.OrdinalIgnoreCase);

    private static readonly (string Question, string Letter, string Keyword, string Reveal)[] TriviaBank =
    {
        ("What is the main hub tree in Gorilla Tag called? A: The Stump, B: The Tower, C: The Nest.", "A", "stump", "A, The Stump"),
        ("How many planets are in our solar system? A: Seven, B: Eight, C: Nine.", "B", "eight", "B, Eight"),
        ("Which planet is known as the Red Planet? A: Venus, B: Mars, C: Jupiter.", "B", "mars", "B, Mars"),
        ("What is the fastest land animal? A: Cheetah, B: Lion, C: Ostrich.", "A", "cheetah", "A, Cheetah"),
        ("What color are Shiny Rocks in Gorilla Tag? A: Green, B: Blue, C: Shiny white and blue.", "C", "white", "C, Shiny white and blue"),
        ("What is 9 times 7? A: 56, B: 63, C: 72.", "B", "63", "B, 63"),
        ("Which ocean is the largest on Earth? A: Atlantic, B: Indian, C: Pacific.", "C", "pacific", "C, Pacific"),
        ("How many hearts does an octopus have? A: One, B: Two, C: Three.", "C", "three", "C, Three"),
        ("In Gorilla Tag, what mode gives you lava color? A: Infection, B: Hunt, C: Casual.", "A", "infection", "A, Infection"),
        ("What is the capital of France? A: Rome, B: Paris, C: Berlin.", "B", "paris", "B, Paris"),
        ("Which gas do plants breathe in? A: Carbon dioxide, B: Oxygen, C: Nitrogen.", "A", "carbon", "A, Carbon dioxide"),
        ("What is the tallest mountain on Earth? A: K2, B: Mount Everest, C: Denali.", "B", "everest", "B, Mount Everest")
    };

    public static bool IsTriviaActive => triviaActive;
    internal static int TriviaQuestionIndex { get { lock (triviaGate) return triviaQuestionIdx; } }
    internal static string LastTriviaWinner { get { lock (triviaGate) return triviaLastWinner; } }
    internal static int GetTriviaScore(string player)
    {
        lock (triviaGate)
            return !string.IsNullOrWhiteSpace(player) && triviaScores.TryGetValue(player.Trim(), out int sc) ? sc : 0;
    }

    internal static void ResetTriviaForTest()
    {
        lock (triviaGate)
        {
            triviaActive = false;
            triviaQuestionIdx = -1;
            triviaWaitingAnswer = false;
            triviaAskedAt = -100.0;
            triviaCelebrateUntil = -100.0;
            triviaNextAt = -100.0;
            triviaLastWinner = "";
            triviaScores.Clear();
        }
    }

    /// <summary>Checks spoken/typed trivia answers while Mode 53 is active; returns true if the answer scored.</summary>
    public static bool SubmitTriviaAnswer(string speakerName, string spokenText, double? nowOverride = null, bool allowTts = true)
    {
        if (string.IsNullOrWhiteSpace(spokenText)) return false;
        double now = nowOverride ?? Clock.Now;
        string cleanWho = string.IsNullOrWhiteSpace(speakerName) ? "Player" : speakerName.Trim();
        string lower = spokenText.Trim().ToLowerInvariant();
        string msg = null;

        lock (triviaGate)
        {
            if (!triviaActive || !triviaWaitingAnswer || triviaQuestionIdx < 0 || triviaQuestionIdx >= TriviaBank.Length)
                return false;

            var q = TriviaBank[triviaQuestionIdx];
            string wantLetter = q.Letter.ToLowerInvariant();
            bool matchLetter =
                lower == wantLetter ||
                lower == $"option {wantLetter}" ||
                lower == $"answer {wantLetter}" ||
                lower == $"letter {wantLetter}" ||
                lower == $"it's {wantLetter}" ||
                lower == $"its {wantLetter}";
            bool matchKeyword = lower.Contains(q.Keyword, StringComparison.OrdinalIgnoreCase);
            if (!matchLetter && !matchKeyword)
                return false;

            triviaScores.TryGetValue(cleanWho, out int sc);
            sc++;
            triviaScores[cleanWho] = sc;
            triviaWaitingAnswer = false;
            triviaLastWinner = cleanWho;
            triviaCelebrateUntil = now + 4.0;
            triviaNextAt = now + 5.5;
            msg = $"Ding ding ding! {cleanWho} got it right! That's {sc} {(sc == 1 ? "point" : "points")}!";
        }

        if (allowTts && msg != null)
            AiBotBrain.SpeakCachedCallout(msg, interrupt: true);
        return true;
    }

    // Lobby Narrator tracking state
    private readonly Dictionary<int, (V3 Pos, double Time, string Nick)> narratorTrack = new();
    private double narratorNextLineAt = -100.0;
    private int narratorIdleIdx;
    public string LastNarratorLine { get; private set; } = "";

    private const int MaxCongaTrail = 240;
    private const int MaxParkourTrail = 600;
    private static readonly V3 DefaultL = new(-0.22f, -0.32f, 0.24f);
    private static readonly V3 DefaultR = new(0.22f, -0.32f, 0.24f);

    public static readonly (string Name, V3 Pos, string Narration)[] ForestTourStops =
    {
        ("Stump", new V3(-67.9f, 11.9f, -84.2f), "Welcome to the Stump! This is the home base of Gorilla Tag where every adventure starts."),
        ("Stump Ramp", new V3(-64.2f, 8.2f, -72.0f), "This is the Stump ramp. Watch your step or slide right down into Forest!"),
        ("Forest Gazebo", new V3(-52.5f, 3.6f, -58.0f), "Here is the Forest Gazebo, a classic hangout spot for players and minigames."),
        ("Treehouse", new V3(-42.5f, 6.2f, -68.5f), "Look up, that is the Treehouse! Great spot for branching and hiding."),
        ("Slide", new V3(-56.0f, 3.7f, -45.5f), "Welcome to the Slide, perfect for fast jukes and escapes."),
        ("Bridge", new V3(-68.5f, 3.8f, -52.5f), "And here is the Bridge! That completes our Forest tour, looping back to Stump.")
    };

    private static readonly string[] HypeLines =
    {
        "Whoa, nice jump!",
        "Let's gooo! You are flying!",
        "Clean moves, monke!",
        "Ten out of ten!"
    };

    private sealed class BotWalkState
    {
        public readonly BotWalkSimulator Walk = new();
        public V3 Pos;
        public float Yaw;
        public bool Initialized;
        public float LastHighFiveAt = -100f;
        public double HighFiveHoldUntil = -100.0;
        public bool HighFiveIsFist;
        public V3 HighFiveHandWorld;
        public V3 FrozenPos;
        public float FrozenYaw;
        public bool HasFrozenPose;
        public float BounceCycleTime;
        public int BounceTier;
        public float WallClimbPhase;
    }

    private struct TrailSample
    {
        public V3 Pos;
        public Q4 BodyRot;
        public Q4 HeadRot;
        public V3 LHandPos;
        public Q4 LHandRot;
        public V3 RHandPos;
        public Q4 RHandRot;
        public float CumDist;
    }

    private readonly Dictionary<int, BotWalkState> slotStates = new();
    private readonly Dictionary<int, BotFormationPose> slotPoses = new();
    private readonly List<V3> congaTrail = new(MaxCongaTrail);
    private readonly List<TrailSample> parkourTrail = new(MaxParkourTrail);
    private readonly List<V3> wallClimbTrail = new(160);

    private void UpdateWallClimbParkour(List<Bot> active, V3 anchorPos, V3 anchorFwd, float baseFloorY, double now)
    {
        if (wallClimbTrail.Count == 0)
        {
            wallClimbTrail.Add(anchorPos);
        }
        else
        {
            V3 last = wallClimbTrail[wallClimbTrail.Count - 1];
            float dx = anchorPos.x - last.x;
            float dy = anchorPos.y - last.y;
            float dz = anchorPos.z - last.z;
            if (dx * dx + dy * dy + dz * dz >= 0.22f * 0.22f)
            {
                wallClimbTrail.Add(anchorPos);
                if (wallClimbTrail.Count > 160)
                    wallClimbTrail.RemoveAt(0);
            }
        }

        // Compute cumulative arc lengths backwards from head of trail
        int count = wallClimbTrail.Count;
        float[] cumDist = new float[count];
        for (int i = count - 2; i >= 0; i--)
        {
            V3 a = wallClimbTrail[i];
            V3 b = wallClimbTrail[i + 1];
            float seg = MathF.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y) + (b.z - a.z) * (b.z - a.z));
            cumDist[i] = cumDist[i + 1] + seg;
        }

        float flLen = MathF.Sqrt(anchorFwd.x * anchorFwd.x + anchorFwd.z * anchorFwd.z);
        V3 fwd = flLen > 0.001f ? new V3(anchorFwd.x / flLen, 0f, anchorFwd.z / flLen) : new V3(0f, 0f, 1f);
        for (int i = 0; i < active.Count; i++)
        {
            int slot = active[i].Slot;
            float wantBack = 0.65f * (i + 1);
            V3 pos = new(anchorPos.x - fwd.x * wantBack, Math.Max(anchorPos.y, baseFloorY + 0.35f), anchorPos.z - fwd.z * wantBack);
            V3 dir = fwd;
            float slope = 0f;

            if (count >= 2)
            {
                int found = 0;
                for (int k = count - 1; k >= 0; k--)
                {
                    if (cumDist[k] >= wantBack) { found = k; break; }
                }
                int nextIdx = Math.Min(count - 1, found + 1);
                V3 a = wallClimbTrail[found];
                V3 b = wallClimbTrail[nextIdx];
                float dx = b.x - a.x;
                float dy = b.y - a.y;
                float dz = b.z - a.z;
                float segLen = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                float hDist = MathF.Sqrt(dx * dx + dz * dz);
                pos = a;
                if (segLen > 0.01f)
                {
                    dir = hDist > 0.01f ? new V3(dx / hDist, 0f, dz / hDist) : fwd;
                    slope = dy / Math.Max(0.08f, hDist);
                }
            }

            float yawDeg = YawDegFrom(dir);
            float phase = (float)(now * 6.5 + i * 1.15);
            Q4 bRot;
            Q4 hRot;
            V3 lLocal;
            V3 rLocal;

            if (slope > 0.55f)
            {
                float reach = MathF.Sin(phase);
                bRot = RigMath.FromUnityEulerDeg(16f, yawDeg, 0f);
                hRot = RigMath.FromUnityEulerDeg(-20f, yawDeg, 0f);
                lLocal = new V3(-0.24f, 0.22f + reach * 0.22f, 0.36f);
                rLocal = new V3(0.24f, 0.22f - reach * 0.22f, 0.36f);
            }
            else if (slope > 0.14f)
            {
                float swing = MathF.Sin(phase * 1.15f);
                bRot = RigMath.FromUnityEulerDeg(10f, yawDeg, 0f);
                hRot = RigMath.FromUnityEulerDeg(-6f, yawDeg, 0f);
                lLocal = new V3(-0.26f, -0.05f + swing * 0.18f, 0.40f + swing * 0.08f);
                rLocal = new V3(0.26f, -0.05f - swing * 0.18f, 0.40f - swing * 0.08f);
            }
            else
            {
                float stride = MathF.Sin(phase);
                bRot = RigMath.FromUnityEulerDeg(7f, yawDeg, 0f);
                hRot = RigMath.FromYawDeg(yawDeg);
                lLocal = new V3(-0.28f, -0.26f + Math.Max(0f, stride) * 0.20f, 0.26f + stride * 0.16f);
                rLocal = new V3(0.28f, -0.26f + Math.Max(0f, -stride) * 0.20f, 0.26f - stride * 0.16f);
            }

            if (!float.IsFinite(pos.x) || !float.IsFinite(pos.y) || !float.IsFinite(pos.z))
                pos = anchorPos;

            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = bRot,
                HeadRot = hRot,
                LHandPos = BotPosePhysics.LocalToWorldPos(pos, bRot, lLocal),
                LHandRot = bRot,
                RHandPos = BotPosePhysics.LocalToWorldPos(pos, bRot, rLocal),
                RHandRot = bRot,
                Yaw = yawDeg
            };
        }
    }

    private int lastMode = -1;
    private float phase;
    private float skyAngle;
    private float skyShapeTimer;
    private bool allowTtsCallouts = true;
    private double vipLastWarnAt = -100.0;
    private double ghostAudioLastAt = -100.0;
    private int lastGhostSeqTrigger = -1;
    private double ghostSeqStartAt = -100.0;
    private int lastGhostSeqCyclePlayed = -1;
    private bool ghostSeqStingerPlayedThisCycle;
    private bool ghostSeqDaisyPlayedThisCycle;
    public int CurrentGhostStage { get; private set; }
    public bool CurrentRlglRedLight { get; private set; }
    private bool rlglWasRedLight;
    private V3 rlglTargetSnapPos;
    private bool rlglHasSnap;
    private double rlglMovedAlertUntil = -100.0;

    // Red Light, Green Light state
    private bool rlglIsRed;
    private double rlglPhaseStart;
    private bool rlglSnapTaken;
    private readonly Dictionary<int, V3> rlglSnapPos = new();
    private string lastCaughtMover = "";
    private V3 lastCaughtPos;
    private double lastCaughtAt = -100.0;

    // Cheerleader hype detection
    private V3 prevTargetPos;
    private bool hasPrevTargetPos;
    private float targetFloorRefY = 12.0f;
    private double hypeActiveUntil = -100.0;
    private double nextHypeCalloutAt = -100.0;
    private int hypeLineIdx;

    // Freeze-dance auto music fallback timer
    private bool freezeDanceFrozen;
    private double freezeNextToggleAt;

    // AI Tour Guide state
    private int tourStopIdx;
    private bool tourNarratedThisStop;
    private double tourAdvanceAt = -100.0;
    private int lastExternalTourStop = -1;

    // Gesture Companion tracking
    private int gestureKind; // 0=Idle, 1=Wave, 2=Nod, 3=Point
    private V3 gesturePointDir = new(0f, 0f, 1f);
    private double gestureActiveUntil = -100.0;
    private float lastHandX;
    private float lastHandWaveSign;
    private int handWaveFlips;
    private double handWaveWindowEnd;
    private float lastHeadPitch;
    private float lastHeadNodSign;
    private int headNodFlips;
    private double headNodWindowEnd;
    private bool hasPrevGesture;
    private double coasterT;
    private float coasterYaw;
    private V3 coasterRoot;
    private bool coasterInit;

    // Simon Says / Mirror Game state (Mode 47)
    private static readonly string[] SimonCmdNames =
    {
        "touch your head",
        "wave hello",
        "put both hands up",
        "hit a T-pose",
        "freeze like a statue",
        "spin in a circle",
        "jump up",
        "draw a heart"
    };
    private int simonRound;
    private int simonCommandIdx;
    private bool simonIsReal = true;
    private double simonRoundStart = -100.0;
    private bool simonSnapTaken;
    private bool simonJudged;
    private readonly Dictionary<int, (V3 Pos, float Yaw)> simonSnaps = new();
    private string lastSimonVerdict = "";
    private V3 simonPointPos;
    private double simonPointUntil = -100.0;

    public bool AllowTtsCallouts { get => allowTtsCallouts; set => allowTtsCallouts = value; }
    public bool CurrentRlglIsRed => rlglIsRed;
    public string LastCaughtMoverName => lastCaughtMover;
    public bool IsFreezeDanceFrozen => freezeDanceFrozen;
    public bool IsCheerHypeActive(double now) => now < hypeActiveUntil;
    public int CurrentTourStopIndex => tourStopIdx;
    public int CurrentGestureKind => gestureKind; // 0=Idle, 1=Wave, 2=Nod, 3=Point
    public int HighFiveTouchCount { get; private set; }
    public int CurrentSimonCommand => simonCommandIdx;
    public bool CurrentSimonIsReal => simonIsReal;
    public int SimonRoundCount => simonRound;
    public string LastSimonVerdict => lastSimonVerdict;
    public static float GetCongaEmoteRippleDelay(int rank) => Math.Max(0, rank) * 0.18f;
    public static bool IsPartyMode(int mode) =>
        (mode >= ModeCongaLine && mode <= ModeRollerCoaster) ||
        mode == ModeSimonSays ||
        mode == ModeTriviaHost ||
        mode == ModeLobbyNarrator ||
        mode == ModeHeroSquad ||
        (mode >= ModeDominoWave && mode <= ModeZeroGMatrix) ||
        mode == ModeTagEvader ||
        (mode >= ModeBoomboxConcert && mode <= ModeWallClimbParkour);

    public void Reset()
    {
        lastMode = -1;
        phase = 0f;
        skyAngle = 0f;
        skyShapeTimer = 0f;
        vipLastWarnAt = -100.0;
        ghostAudioLastAt = -100.0;
        lastGhostSeqTrigger = -1;
        ghostSeqStartAt = -100.0;
        lastGhostSeqCyclePlayed = -1;
        ghostSeqStingerPlayedThisCycle = false;
        ghostSeqDaisyPlayedThisCycle = false;
        CurrentGhostStage = 0;
        CurrentRlglRedLight = false;
        rlglWasRedLight = false;
        rlglHasSnap = false;
        rlglMovedAlertUntil = -100.0;
        VoiceParrotRecorder.Enabled = false;
        slotStates.Clear();
        slotPoses.Clear();
        congaTrail.Clear();
        parkourTrail.Clear();
        wallClimbTrail.Clear();
        rlglIsRed = false;
        rlglSnapTaken = false;
        rlglSnapPos.Clear();
        lastCaughtMover = "";
        hasPrevTargetPos = false;
        hypeActiveUntil = -100.0;
        freezeDanceFrozen = false;
        freezeNextToggleAt = 0.0;
        tourNarratedThisStop = false;
        tourAdvanceAt = -100.0;
        gestureKind = 0;
        hasPrevGesture = false;
        coasterT = 0.0;
        coasterInit = false;
        HighFiveTouchCount = 0;
        simonRound = 0;
        simonCommandIdx = 0;
        simonIsReal = true;
        simonRoundStart = -100.0;
        simonSnapTaken = false;
        simonJudged = false;
        simonSnaps.Clear();
        lastSimonVerdict = "";
        simonPointUntil = -100.0;
    }

    public bool TryGetPose(int slot, out BotFormationPose pose) => slotPoses.TryGetValue(slot, out pose);

    public void Update(
        IReadOnlyList<Bot> bots,
        BotState s,
        V3 fallbackAnchorPos,
        V3 fallbackAnchorFwd,
        double now,
        float dt,
        bool requireJoined = true,
        bool emoteAudioActive = false)
    {
        slotPoses.Clear();
        if (s == null || bots == null || bots.Count == 0 || !IsPartyMode(s.mode) || s.copyMovement || s.freezeBots || s.grab != 0)
        {
            if (s == null || !IsPartyMode(s.mode))
            {
                lastMode = -1;
                slotStates.Clear();
                triviaActive = false;
                VoiceParrotRecorder.Enabled = false;
            }
            else if (s.mode != ModeTriviaHost)
            {
                triviaActive = false;
            }
            if (s == null || s.mode != ModeEchoGhost)
                VoiceParrotRecorder.Enabled = false;
            return;
        }
        if (s.mode != ModeTriviaHost)
            triviaActive = false;
        if (s.mode != ModeEchoGhost)
            VoiceParrotRecorder.Enabled = false;

        float stepDt = Math.Clamp(dt, 0.001f, 0.1f);
        phase += stepDt;

        if (s.mode != lastMode)
        {
            lastMode = s.mode;
            phase = 0f;
            skyAngle = 0f;
            skyShapeTimer = 0f;
            congaTrail.Clear();
            parkourTrail.Clear();
        wallClimbTrail.Clear();
            rlglIsRed = false;
            rlglPhaseStart = now;
            rlglSnapTaken = false;
            rlglSnapPos.Clear();
            lastCaughtMover = "";
            hasPrevTargetPos = false;
            hypeActiveUntil = -100.0;
            freezeDanceFrozen = false;
            freezeNextToggleAt = now + 4.5;
            tourStopIdx = Math.Clamp(s.tourStopIndex, 0, ForestTourStops.Length - 1);
            lastExternalTourStop = s.tourStopIndex;
            tourNarratedThisStop = false;
            tourAdvanceAt = -100.0;
            gestureKind = 0;
            simonRound = 0;
            simonCommandIdx = 0;
            simonIsReal = true;
            simonRoundStart = now - 99.0;
            simonSnapTaken = false;
            simonJudged = false;
            simonSnaps.Clear();
            lastSimonVerdict = "";
            simonPointUntil = -100.0;
            hasPrevGesture = false;
            foreach (var st in slotStates.Values)
            {
                st.Walk.Reset();
                st.Initialized = false;
                st.HasFrozenPose = false;
            }
            if (s.mode == ModeRedLightGreenLight && allowTtsCallouts)
                AiBotBrain.SpeakCachedCallout("Green light! Walk forward!", interrupt: false);
        }

        var active = new List<Bot>(bots.Count);
        for (int i = 0; i < bots.Count; i++)
        {
            var b = bots[i];
            if (b == null || b.Failed) continue;
            if (requireJoined && !b.Joined) continue;
            if (b.IsAnyGrabActive || b.IsPhysicsOrSuspended) continue;

            var eff = Bot.ResolveEffectiveState(s, b.Slot);
            if (eff == null || eff.mode != s.mode || eff.copyMovement || eff.freezeBots || eff.grab != 0)
                continue;
            active.Add(b);
        }
        if (active.Count == 0) return;

        // Resolve target player pose
        V3 anchorPos = fallbackAnchorPos;
        V3 anchorFwd = NormXZ(fallbackAnchorFwd);
        RigPose targetRig = default;
        bool hasTargetRig = false;
        int resolvedActor = 0;

        bool useLocalLivePose = s.poseValid &&
            s.localActorNr > 0 &&
            s.targetActor == s.localActorNr &&
            (Math.Abs(s.bodyPos.x) > 0.001f || Math.Abs(s.bodyPos.y) > 0.001f || Math.Abs(s.bodyPos.z) > 0.001f);

        if (useLocalLivePose)
        {
            anchorPos = s.bodyPos;
            anchorFwd = NormXZ(s.forward);
            targetRig = new RigPose
            {
                Time = now,
                BodyPos = s.bodyPos,
                BodyRot = RigMath.Normalize(s.bodyRot),
                HeadRot = RigMath.Normalize(s.headRot),
                LHandPos = s.lHandPos,
                LHandRot = RigMath.Normalize(s.lHandRot),
                RHandPos = s.rHandPos,
                RHandRot = RigMath.Normalize(s.rHandRot),
                Forward = anchorFwd,
                Valid = true
            };
            hasTargetRig = true;
            resolvedActor = s.localActorNr;
        }
        else if (LobbyTracker.TryResolveTarget(s.targetActor, s.targetName, s.targetAuto, now, 0f, out RigPose lp, out int ra))
        {
            targetRig = lp;
            anchorPos = lp.BodyPos;
            anchorFwd = NormXZ(lp.Forward);
            hasTargetRig = true;
            resolvedActor = ra;
        }
        else if (s.poseValid)
        {
            targetRig = new RigPose
            {
                Time = now,
                BodyPos = s.bodyPos,
                BodyRot = RigMath.Normalize(s.bodyRot),
                HeadRot = RigMath.Normalize(s.headRot),
                LHandPos = s.lHandPos,
                LHandRot = RigMath.Normalize(s.lHandRot),
                RHandPos = s.rHandPos,
                RHandRot = RigMath.Normalize(s.rHandRot),
                Forward = anchorFwd,
                Valid = true
            };
            anchorPos = s.bodyPos;
            hasTargetRig = true;
            resolvedActor = s.localActorNr;
        }

        float baseFloorY = (!s.autoFloorY) ? s.floorY : anchorPos.y;
        float baseSurfY = baseFloorY - 0.56f;

        switch (s.mode)
        {
            case ModeCongaLine:
                UpdateCongaLine(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, stepDt);
                break;
            case ModeRedLightGreenLight:
                UpdateRedLightGreenLight(active, s, anchorPos, anchorFwd, baseFloorY, now, stepDt);
                break;
            case ModeHighFive:
                UpdateHighFive(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, now, stepDt);
                break;
            case ModeVipBodyguards:
                UpdateVipBodyguards(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, resolvedActor, now, stepDt);
                break;
            case ModeCheerleader:
                UpdateCheerleader(active, s, anchorPos, anchorFwd, baseFloorY, now, stepDt);
                break;
            case ModeParkourTrail:
                UpdateParkourTrail(active, anchorPos, anchorFwd, targetRig, hasTargetRig, baseFloorY);
                break;
            case ModeFreezeDance:
                UpdateFreezeDance(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, now, stepDt, emoteAudioActive);
                break;
            case ModeAiTourGuide:
                UpdateAiTourGuide(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, now, stepDt);
                break;
            case ModeSkyShapes:
                UpdateSkyShapes(active, s, anchorPos, baseFloorY, stepDt);
                break;
            case ModeGestureCompanion:
                UpdateGestureCompanion(active, s, anchorPos, anchorFwd, targetRig, hasTargetRig, baseFloorY, baseSurfY, now, stepDt);
                break;
            case ModeWallCling:
                UpdateWallCling(active, s, anchorPos, anchorFwd, baseFloorY, stepDt);
                break;
            case ModeTrampolineBounce:
                UpdateTrampolineBounce(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, stepDt);
                break;
            case ModeInvertedMirror:
                UpdateInvertedChaosMirror(active, s, anchorPos, anchorFwd, targetRig, hasTargetRig, baseFloorY, baseSurfY);
                break;
            case ModeRollerCoaster:
                UpdateRollerCoaster(active, s, anchorPos, anchorFwd, baseFloorY, stepDt);
                break;
            case ModeSimonSays:
                UpdateSimonSays(active, s, anchorPos, anchorFwd, baseFloorY, now, stepDt);
                break;
            case ModeTriviaHost:
                UpdateTriviaHost(active, s, anchorPos, anchorFwd, baseFloorY, now, stepDt);
                break;
            case ModeLobbyNarrator:
                UpdateLobbyNarrator(active, s, anchorPos, anchorFwd, baseFloorY, now, stepDt);
                break;
            case ModeHeroSquad:
                UpdateHeroSquad(active, s, anchorPos, anchorFwd, targetRig, hasTargetRig, baseFloorY, now, stepDt);
                break;
            case ModeDominoWave:
                UpdateDominoWave(active, s, anchorPos, anchorFwd, baseFloorY, now);
                break;
            case ModeFlipTroupe:
                UpdateFlipTroupe(active, s, anchorPos, anchorFwd, baseFloorY, now);
                break;
            case ModeBreakdanceCrew:
                UpdateBreakdanceCrew(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, now);
                break;
            case ModeHandCongaChain:
                UpdateHandCongaChain(active, s, anchorPos, anchorFwd, baseFloorY, baseSurfY, stepDt);
                break;
            case ModeZeroGMatrix:
                UpdateZeroGMatrix(active, s, anchorPos, anchorFwd, baseFloorY, now);
                break;
            case ModeTagEvader:
                UpdateTagEvader(active, s, anchorPos, anchorFwd, baseFloorY, now, stepDt);
                break;
            case ModeBoomboxConcert:
                UpdateBoomboxConcert(active, s, anchorPos, anchorFwd, baseFloorY, now);
                break;
            case ModeGhostPersona:
                UpdateGhostPersona(active, s, anchorPos, anchorFwd, targetRig, hasTargetRig, baseFloorY, now, stepDt);
                break;
            case ModeEchoGhost:
                UpdateEchoGhost(active, s, anchorPos, anchorFwd, baseFloorY, now, stepDt);
                break;
            case ModeGhostSequencer:
                UpdateGhostSequencer(active, s, anchorPos, anchorFwd, targetRig, hasTargetRig, baseFloorY, now, stepDt);
                break;
            case ModeCinematicDirector:
                UpdateCinematicDirector(active, s, anchorPos, anchorFwd, baseFloorY, now);
                break;
            case ModeDanceBattle:
                UpdateDanceBattle(active, s, anchorPos, anchorFwd, baseFloorY, now);
                break;
            case ModeBetaRedLightGreenLight:
                UpdateRedLightGreenLight(active, s, anchorPos, anchorFwd, baseFloorY, now);
                break;
            case ModeWallClimbParkour:
                UpdateWallClimbParkour(active, anchorPos, anchorFwd, baseFloorY, now);
                break;
        }
    }

    /// <summary>Computes the matching host gesture for a Simon Says command (0..7).</summary>
    public static void ComputeSimonCommandPoseForTest(int cmdIdx, float elapsed, out V3 lHand, out V3 rHand, out float yawOffsetDeg, out float yHop)
    {
        yawOffsetDeg = 0f;
        yHop = 0f;
        switch (Math.Clamp(cmdIdx, 0, 7))
        {
            case 0: // Touch your head
                lHand = new V3(-0.16f, 0.34f, 0.08f);
                rHand = new V3(0.16f, 0.34f, 0.08f);
                break;
            case 1: // Wave hello
                lHand = new V3(-0.24f, -0.22f, 0.20f);
                rHand = new V3(0.34f + (float)Math.Sin(elapsed * 9.0) * 0.16f, 0.34f, 0.22f);
                break;
            case 2: // Hands up
                lHand = new V3(-0.28f, 0.44f, 0.16f);
                rHand = new V3(0.28f, 0.44f, 0.16f);
                break;
            case 3: // T-Pose
                lHand = new V3(-0.52f, 0.06f, 0.04f);
                rHand = new V3(0.52f, 0.06f, 0.04f);
                break;
            case 4: // Freeze like a statue
                lHand = new V3(-0.22f, -0.24f, 0.16f);
                rHand = new V3(0.22f, -0.24f, 0.16f);
                break;
            case 5: // Spin in a circle
                lHand = new V3(-0.44f, 0.08f, 0.06f);
                rHand = new V3(0.44f, 0.08f, 0.06f);
                yawOffsetDeg = (elapsed * 280f) % 360f;
                break;
            case 6: // Jump up
                lHand = new V3(-0.30f, 0.26f, 0.18f);
                rHand = new V3(0.30f, 0.26f, 0.18f);
                yHop = Math.Abs((float)Math.Sin(elapsed * 5.0)) * 0.32f;
                break;
            default: // 7: Draw a heart
                BotPosePhysics.ComputeSpeakingHandShape(2, elapsed * 3.8f, 0.9f, out lHand, out _, out rHand, out _);
                break;
        }
    }

    private static bool PlayerPerformedSimonCommand(int cmdIdx, (V3 Pos, float Yaw) snap, V3 curPos, float curYaw, V3 lHandLocal, V3 rHandLocal)
    {
        float handSpan = BotPosePhysics.Distance(lHandLocal, rHandLocal);
        float maxHandY = Math.Max(lHandLocal.y, rHandLocal.y);
        float moveXZ = DistXZ(snap.Pos, curPos);
        float yawDelta = Math.Abs(((curYaw - snap.Yaw + 540f) % 360f) - 180f);
        float riseY = curPos.y - snap.Pos.y;
        return cmdIdx switch
        {
            0 => maxHandY > 0.14f,
            1 => maxHandY > 0.08f,
            2 => maxHandY > 0.14f,
            3 => handSpan > 0.85f,
            4 => moveXZ > 0.35f, // broke freeze!
            5 => yawDelta > 50f,
            6 => riseY > 0.22f,
            7 => maxHandY > -0.15f && (lHandLocal.z > 0.15f || rHandLocal.z > 0.15f),
            _ => moveXZ > 0.35f
        };
    }

    // Mode 47: AI Simon Says / Mirror Game (Standing host + trick rounds)

    private void UpdateSimonSays(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now, float dt)
    {
        const double RoundDuration = 5.5;
        double elapsed = now - simonRoundStart;
        if (simonRound == 0 || elapsed >= RoundDuration)
        {
            simonRound++;
            simonCommandIdx = (simonRound - 1) % SimonCmdNames.Length;
            simonIsReal = (simonRound % 4) != 0; // Rounds 1,2,3 real; round 4 trick!
            simonRoundStart = now;
            elapsed = 0.0;
            simonSnapTaken = false;
            simonJudged = false;
            simonSnaps.Clear();
            string phrase = SimonCmdNames[simonCommandIdx];
            string callout = simonIsReal ? $"Simon says, {phrase}!" : $"{char.ToUpperInvariant(phrase[0])}{phrase.Substring(1)}!";
            if (allowTtsCallouts)
            {
                AiBotBrain.RecordGlobalSpeakingText(callout);
                AiBotBrain.SpeakCachedCallout(callout, interrupt: true);
            }
        }

        if (elapsed >= 0.70 && !simonSnapTaken)
        {
            simonSnaps.Clear();
            var others = LobbyTracker.GetAllNonBotLatestPoses(now, 3.0);
            foreach (var (actorNr, _, p) in others)
            {
                float pyaw = YawDegFrom(NormXZ(p.Forward));
                simonSnaps[actorNr] = (p.BodyPos, pyaw);
            }
            if (s.poseValid)
                simonSnaps[-1] = (s.bodyPos, YawDegFrom(NormXZ(anchorFwd)));
            simonSnapTaken = true;
        }
        else if (elapsed >= 3.4 && !simonJudged)
        {
            simonJudged = true;
            string caughtNick = null;
            V3 caughtPos = default;
            int obeyedCount = 0;

            var others = LobbyTracker.GetAllNonBotLatestPoses(now, 3.0);
            foreach (var (actorNr, nick, p) in others)
            {
                if (!simonSnaps.TryGetValue(actorNr, out var snap)) continue;
                float pyaw = YawDegFrom(NormXZ(p.Forward));
                bool didAction = PlayerPerformedSimonCommand(simonCommandIdx, snap, p.BodyPos, pyaw, p.LHandPos, p.RHandPos);
                if (!simonIsReal)
                {
                    if (didAction)
                    {
                        caughtNick = nick;
                        caughtPos = p.BodyPos;
                        break;
                    }
                }
                else
                {
                    bool obeyed = simonCommandIdx == 4 ? !didAction : didAction;
                    if (obeyed) obeyedCount++;
                }
            }

            if (caughtNick == null && s.poseValid && simonSnaps.TryGetValue(-1, out var localSnap))
            {
                float lyaw = YawDegFrom(NormXZ(anchorFwd));
                bool didLocal = PlayerPerformedSimonCommand(simonCommandIdx, localSnap, s.bodyPos, lyaw, s.lHandPos, s.rHandPos);
                if (!simonIsReal && didLocal)
                {
                    caughtNick = "Player";
                    caughtPos = s.bodyPos;
                }
                else if (simonIsReal)
                {
                    bool obeyed = simonCommandIdx == 4 ? !didLocal : didLocal;
                    if (obeyed) obeyedCount++;
                }
            }

            if (!simonIsReal)
            {
                if (caughtNick != null)
                {
                    lastSimonVerdict = $"Gotcha {caughtNick}! Simon didn't say!";
                    simonPointPos = caughtPos;
                    simonPointUntil = now + 1.8;
                    if (allowTtsCallouts)
                        AiBotBrain.SpeakCachedCallout($"Haha, gotcha {caughtNick}! Simon didn't say that!", interrupt: true);
                }
                else
                {
                    lastSimonVerdict = "Everyone avoided the trick!";
                    if (allowTtsCallouts)
                        AiBotBrain.SpeakCachedCallout("Nice catch! Nobody fell for the trick!", interrupt: true);
                }
            }
            else
            {
                lastSimonVerdict = obeyedCount > 0 ? "Simon approves!" : "Come on, try it!";
                if (allowTtsCallouts)
                    AiBotBrain.SpeakCachedCallout(obeyedCount > 0 ? "Nice job! Simon approves!" : "Come on, follow Simon says!", interrupt: true);
            }
        }

        V3 hostBase = new(anchorPos.x + anchorFwd.x * 2.8f, floorY, anchorPos.z + anchorFwd.z * 2.8f);
        V3 toPlayers = NormXZ(new V3(anchorPos.x - hostBase.x, 0f, anchorPos.z - hostBase.z));
        float facePlayersYaw = YawDegFrom(toPlayers);
        V3 right = new(toPlayers.z, 0f, -toPlayers.x);
        bool pointing = now < simonPointUntil;

        ComputeSimonCommandPoseForTest(simonCommandIdx, (float)elapsed, out V3 cmdL, out V3 cmdR, out float yawOff, out float yHop);

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float spread = (rank - (active.Count - 1) * 0.5f) * 1.15f;
            float hostFloorY = ResolveSlotGround(s, b.Slot, floorY, floorY - 0.56f).FloorY;
            V3 pos = new(hostBase.x + right.x * spread, hostFloorY + yHop, hostBase.z + right.z * spread);
            float yaw = pointing
                ? YawDegFrom(new V3(simonPointPos.x - pos.x, 0f, simonPointPos.z - pos.z))
                : (facePlayersYaw + yawOff);

            V3 lHand = pointing ? new V3(-0.22f, -0.20f, 0.20f) : cmdL;
            V3 rHand = pointing ? new V3(0.14f, 0.14f, 0.56f) : cmdR;

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = simonIsReal ? RigMath.Identity : RigMath.FromUnityEulerDeg(0f, (float)Math.Sin(elapsed * 4.0) * 12f, 0f),
                LHandPos = lHand,
                LHandRot = RigMath.Identity,
                RHandPos = rHand,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    private BotWalkState GetSlotState(Bot b, V3 defaultPos, float defaultYaw)
    {
        if (!slotStates.TryGetValue(b.Slot, out var st))
        {
            st = new BotWalkState
            {
                Pos = defaultPos,
                Yaw = defaultYaw,
                Initialized = true
            };
            slotStates[b.Slot] = st;
        }
        else if (!st.Initialized)
        {
            st.Pos = defaultPos;
            st.Yaw = defaultYaw;
            st.Initialized = true;
        }
        return st;
    }

    private static (float FloorY, float SurfY, V3 Norm) ResolveSlotGround(BotState s, int slot, float fallbackFloorY, float fallbackSurfY)
    {
        float fY = fallbackFloorY;
        float sY = fallbackSurfY;
        bool hasFloor = false;
        bool hasSurf = false;
        V3 norm = new(0f, 1f, 0f);
        if (s.slotFloorY != null && slot >= 0 && slot < s.slotFloorY.Length && s.slotFloorY[slot] > -90000f && float.IsFinite(s.slotFloorY[slot]))
        {
            fY = s.slotFloorY[slot];
            hasFloor = true;
        }
        if (s.slotSurfaceY != null && slot >= 0 && slot < s.slotSurfaceY.Length && s.slotSurfaceY[slot] > -90000f && float.IsFinite(s.slotSurfaceY[slot]))
        {
            sY = s.slotSurfaceY[slot];
            hasSurf = true;
        }
        if (hasSurf && !hasFloor)
            fY = sY + 0.56f;
        else if (hasFloor && !hasSurf)
            sY = fY - 0.56f;
        if (s.slotGroundNormal != null && slot >= 0 && slot < s.slotGroundNormal.Length)
        {
            var gn = s.slotGroundNormal[slot];
            if (gn.y > 0.25f && float.IsFinite(gn.x)) norm = gn;
        }
        return (fY, sY, norm);
    }

    private void StepWalkToward(
        Bot bot, BotState s, BotWalkState st, V3 goal, float fallbackFloorY, float fallbackSurfY,
        float stopDist, float speed, float dt, out BotFormationPose outPose)
    {
        var (fY, sY, gNorm) = ResolveSlotGround(s, bot.Slot, fallbackFloorY, fallbackSurfY);
        float dx = goal.x - st.Pos.x;
        float dz = goal.z - st.Pos.z;
        float dist = (float)Math.Sqrt(dx * dx + dz * dz);
        V3 dir = dist > 0.05f ? new V3(dx / dist, 0f, dz / dist) : default;
        float throttle = dist > stopDist ? Math.Clamp((dist - stopDist) / 0.9f, 0.3f, 1.0f) : 0f;

        st.Walk.StepManualDirection(
            ref st.Pos, ref st.Yaw, dir, throttle, fY, Math.Max(2f, speed), dt,
            out Q4 bRot, out Q4 hRot, out V3 lPos, out Q4 lRot, out V3 rPos, out Q4 rRot,
            groundNormal: gNorm, groundSurfaceY: sY);

        outPose = new BotFormationPose
        {
            Valid = true,
            Pos = st.Pos,
            BodyRot = bRot,
            HeadRot = hRot,
            LHandPos = lPos,
            LHandRot = lRot,
            RHandPos = rPos,
            RHandRot = rRot,
            Yaw = st.Yaw
        };
    }

    // Mode 31: Conga Line & Sync Dance Ripple

    private void UpdateCongaLine(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, float dt)
    {
        if (congaTrail.Count == 0)
        {
            for (int i = 0; i < 40; i++)
                congaTrail.Add(new V3(anchorPos.x - anchorFwd.x * (i * 0.15f), floorY, anchorPos.z - anchorFwd.z * (i * 0.15f)));
        }
        else
        {
            V3 head = congaTrail[0];
            float dSq = (anchorPos.x - head.x) * (anchorPos.x - head.x) + (anchorPos.z - head.z) * (anchorPos.z - head.z);
            if (dSq >= 0.0225f) // 0.15m
            {
                congaTrail.Insert(0, new V3(anchorPos.x, floorY, anchorPos.z));
                if (congaTrail.Count > MaxCongaTrail) congaTrail.RemoveAt(congaTrail.Count - 1);
            }
        }

        float walkSpd = Math.Max(4f, s.walkSpeed);
        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float targetDist = 1.15f + rank * 0.78f;
            var (slotFY, _, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            V3 goal = SampleCongaPoint(targetDist, anchorPos, anchorFwd, slotFY);
            goal.y = slotFY;
            var st = GetSlotState(b, goal, YawDegFrom(anchorFwd));
            StepWalkToward(b, s, st, goal, floorY, surfY, stopDist: 0.25f, speed: walkSpd, dt, out var fp);

            // Rhythmic conga hip sway & side-reach hands
            float sway = (float)Math.Sin(phase * 6.5f - rank * 0.7f);
            fp.BodyRot = RigMath.Mul(fp.BodyRot, RigMath.FromUnityEulerDeg(0f, 0f, sway * 7f));
            fp.LHandPos = new V3(-0.26f, -0.10f + Math.Abs(sway) * 0.05f, 0.36f);
            fp.RHandPos = new V3(0.26f, -0.10f + Math.Abs(sway) * 0.05f, 0.36f);
            slotPoses[b.Slot] = fp;
        }
    }

    private V3 SampleCongaPoint(float distBehind, V3 anchorPos, V3 anchorFwd, float floorY)
    {
        float acc = 0f;
        for (int i = 1; i < congaTrail.Count; i++)
        {
            float seg = DistXZ(congaTrail[i - 1], congaTrail[i]);
            if (acc + seg >= distBehind && seg > 1e-4f)
            {
                float t = (distBehind - acc) / seg;
                return RigMath.Lerp(congaTrail[i - 1], congaTrail[i], t);
            }
            acc += seg;
        }
        return new V3(anchorPos.x - anchorFwd.x * distBehind, floorY, anchorPos.z - anchorFwd.z * distBehind);
    }

    // Mode 32: Red Light, Green Light Host Mode

    private void UpdateRedLightGreenLight(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now, float dt)
    {
        double elapsed = now - rlglPhaseStart;
        double phaseLen = rlglIsRed ? 4.0 : 5.0;
        if (elapsed >= phaseLen)
        {
            rlglIsRed = !rlglIsRed;
            rlglPhaseStart = now;
            elapsed = 0.0;
            rlglSnapTaken = false;
            if (allowTtsCallouts)
                AiBotBrain.SpeakCachedCallout(rlglIsRed ? "Red light! Freeze!" : "Green light! Go!", interrupt: true);
        }

        V3 hostBase = new(anchorPos.x + anchorFwd.x * 3.8f, floorY, anchorPos.z + anchorFwd.z * 3.8f);
        V3 toPlayers = NormXZ(new V3(anchorPos.x - hostBase.x, 0f, anchorPos.z - hostBase.z));
        float facePlayersYaw = YawDegFrom(toPlayers);
        float awayYaw = facePlayersYaw + 180f;

        if (rlglIsRed && elapsed >= 0.45)
        {
            var others = LobbyTracker.GetAllNonBotLatestPoses(now, 3.0);
            if (!rlglSnapTaken)
            {
                rlglSnapPos.Clear();
                foreach (var (actorNr, _, p) in others)
                    rlglSnapPos[actorNr] = p.BodyPos;
                if (s.poseValid) rlglSnapPos[-1] = s.bodyPos;
                rlglSnapTaken = true;
            }
            else if (now - lastCaughtAt > 2.2)
            {
                foreach (var (actorNr, nick, p) in others)
                {
                    if (rlglSnapPos.TryGetValue(actorNr, out var prev) && DistXZ(prev, p.BodyPos) > 0.35f)
                    {
                        lastCaughtMover = nick;
                        lastCaughtPos = p.BodyPos;
                        lastCaughtAt = now;
                        rlglSnapPos[actorNr] = p.BodyPos;
                        if (allowTtsCallouts)
                            AiBotBrain.SpeakCachedCallout($"Hey {nick}, you moved! You're out!", interrupt: true);
                        break;
                    }
                }
                if (s.poseValid && now - lastCaughtAt > 2.2 && rlglSnapPos.TryGetValue(-1, out var prevLocal) && DistXZ(prevLocal, s.bodyPos) > 0.35f)
                {
                    lastCaughtMover = "Player";
                    lastCaughtPos = s.bodyPos;
                    lastCaughtAt = now;
                    rlglSnapPos[-1] = s.bodyPos;
                    if (allowTtsCallouts)
                        AiBotBrain.SpeakCachedCallout("Hey, I saw you move! Red light!", interrupt: true);
                }
            }
        }

        bool pointing = rlglIsRed && (now - lastCaughtAt < 1.8) && !string.IsNullOrEmpty(lastCaughtMover);
        V3 right = new(toPlayers.z, 0f, -toPlayers.x);
        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float spread = (rank - (active.Count - 1) * 0.5f) * 1.15f;
            float hostFloorY = ResolveSlotGround(s, b.Slot, floorY, floorY - 0.56f).FloorY;
            V3 pos = new(hostBase.x + right.x * spread, hostFloorY, hostBase.z + right.z * spread);
            float yaw = rlglIsRed ? facePlayersYaw : awayYaw;
            if (pointing)
                yaw = YawDegFrom(new V3(lastCaughtPos.x - pos.x, 0f, lastCaughtPos.z - pos.z));

            Q4 bRot = RigMath.FromYawDeg(yaw);
            V3 lHand = pointing ? new V3(-0.14f, 0.12f, 0.58f) : (rlglIsRed ? new V3(-0.32f, 0.28f, 0.26f) : new V3(-0.24f, -0.20f, 0.20f));
            V3 rHand = pointing ? new V3(0.14f, 0.12f, 0.58f) : (rlglIsRed ? new V3(0.32f, 0.28f, 0.26f) : new V3(0.24f, -0.20f, 0.20f));

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = bRot,
                HeadRot = rlglIsRed ? RigMath.FromUnityEulerDeg(-6f, 0f, 0f) : RigMath.Identity,
                LHandPos = lHand,
                LHandRot = RigMath.Identity,
                RHandPos = rHand,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 33: Interactive High-Five & Fist-Bump

    private void UpdateHighFive(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, double now, float dt)
    {
        // Collect all raised player hands (local VR + remoteGrabbers + LobbyTracker)
        var hands = new List<(V3 Pos, bool IsFist)>(12);
        if (s.vrHandsValid)
        {
            hands.Add((s.vrLHandPos, s.vrLeftGrab));
            hands.Add((s.vrRHandPos, s.vrRightGrab));
        }
        if (s.remoteGrabbers != null)
        {
            for (int i = 0; i < s.remoteGrabbers.Length; i++)
            {
                var rp = s.remoteGrabbers[i];
                if (rp == null) continue;
                hands.Add((rp.lPos, rp.leftGrab));
                hands.Add((rp.rPos, rp.rightGrab));
            }
        }
        var lobby = LobbyTracker.GetAllNonBotLatestPoses(now, 3.0);
        for (int i = 0; i < lobby.Count; i++)
        {
            var p = lobby[i].Pose;
            hands.Add((BotPosePhysics.LocalToWorldPos(p.BodyPos, p.BodyRot, p.LHandPos), BotPosePhysics.GetLeftGripDigit(p.HandPosition) >= 5));
            hands.Add((BotPosePhysics.LocalToWorldPos(p.BodyPos, p.BodyRot, p.RHandPos), BotPosePhysics.GetRightGripDigit(p.HandPosition) >= 5));
        }

        V3 right = new(anchorFwd.z, 0f, -anchorFwd.x);
        float walkSpd = Math.Max(4f, s.walkSpeed);

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            var (slotFY, _, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            float spread = (rank - (active.Count - 1) * 0.5f) * 1.05f;
            V3 idleSpot = new(anchorPos.x + anchorFwd.x * 1.65f + right.x * spread, slotFY, anchorPos.z + anchorFwd.z * 1.65f + right.z * spread);
            var st = GetSlotState(b, idleSpot, YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z)));

            bool foundHand = false;
            V3 bestHand = default;
            bool bestFist = false;
            float bestDist = 1.65f;
            for (int h = 0; h < hands.Count; h++)
            {
                var (hp, isFist) = hands[h];
                if (hp.y < slotFY - 0.12f) continue; // raised hand only
                float d = BotPosePhysics.Distance(hp, st.Pos);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestHand = hp;
                    bestFist = isFist;
                    foundHand = true;
                }
            }

            if (foundHand)
            {
                V3 toHand = NormXZ(new V3(bestHand.x - st.Pos.x, 0f, bestHand.z - st.Pos.z));
                V3 goal = new(bestHand.x - toHand.x * 0.52f, floorY, bestHand.z - toHand.z * 0.52f);
                StepWalkToward(b, s, st, goal, floorY, surfY, stopDist: 0.18f, speed: walkSpd, dt, out var fp);
                fp.Yaw = YawDegFrom(toHand);
                fp.BodyRot = RigMath.FromYawDeg(fp.Yaw);
                V3 localTarget = BotPosePhysics.WorldToLocalPos(fp.Pos, fp.BodyRot, bestHand);
                fp.RHandPos = new V3(Math.Clamp(localTarget.x, -0.4f, 0.55f), Math.Clamp(localTarget.y, -0.2f, 0.65f), Math.Clamp(localTarget.z, 0.15f, 0.62f));
                fp.RHandRot = bestFist ? RigMath.FromUnityEulerDeg(90f, 0f, 0f) : RigMath.Identity;

                V3 worldBotHand = BotPosePhysics.LocalToWorldPos(fp.Pos, fp.BodyRot, fp.RHandPos);
                if (BotPosePhysics.Distance(worldBotHand, bestHand) < 0.28f && (now - st.LastHighFiveAt) > 2.5)
                {
                    st.LastHighFiveAt = (float)now;
                    st.HighFiveHoldUntil = now + 0.55;
                    st.HighFiveIsFist = bestFist;
                    st.HighFiveHandWorld = bestHand;
                    HighFiveTouchCount++;
                    if (allowTtsCallouts)
                        AiBotBrain.SpeakCachedCallout(bestFist ? "Nice fist bump!" : "Awesome high five!", interrupt: false);
                }
                slotPoses[b.Slot] = fp;
            }
            else if (now < st.HighFiveHoldUntil)
            {
                float wave = (float)Math.Sin(now * 16.0) * 0.14f;
                StepWalkToward(b, s, st, st.Pos, floorY, surfY, stopDist: 0.1f, speed: walkSpd, dt, out var fp);
                fp.RHandPos = new V3(0.28f + wave, 0.42f, 0.22f);
                slotPoses[b.Slot] = fp;
            }
            else
            {
                StepWalkToward(b, s, st, idleSpot, floorY, surfY, stopDist: 0.22f, speed: walkSpd, dt, out var fp);
                slotPoses[b.Slot] = fp;
            }
        }
    }

    // Mode 34: VIP Bodyguard Escort Squad

    private void UpdateVipBodyguards(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, int targetActor, double now, float dt)
    {
        V3 right = new(anchorFwd.z, 0f, -anchorFwd.x);
        var others = LobbyTracker.GetAllNonBotLatestPoses(now, 3.0);
        float walkSpd = Math.Max(5f, s.walkSpeed);

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            var (slotFY, _, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            int pair = (rank / 2) + 1;
            float side = (rank % 2 == 0) ? -1f : 1f;
            float sideOff = side * (0.95f + (pair - 1) * 0.65f);
            float fwdOff = pair == 1 ? 1.15f : (pair == 2 ? -0.15f : -1.25f - (pair - 3) * 0.55f);

            V3 guardSpot = new(
                anchorPos.x + anchorFwd.x * fwdOff + right.x * sideOff,
                slotFY,
                anchorPos.z + anchorFwd.z * fwdOff + right.z * sideOff);
            var st = GetSlotState(b, guardSpot, YawDegFrom(anchorFwd));
            StepWalkToward(b, s, st, guardSpot, floorY, surfY, stopDist: 0.2f, speed: walkSpd, dt, out var fp);

            // Scan nearest non-target player with head tracking + proximity warning
            float bestD = 12f;
            float minIntruderDist = float.MaxValue;
            V3 lookTarget = new(fp.Pos.x + anchorFwd.x * 4f, fp.Pos.y, fp.Pos.z + anchorFwd.z * 4f);
            for (int i = 0; i < others.Count; i++)
            {
                if (targetActor > 0 && others[i].ActorNumber == targetActor) continue;
                float d = DistXZ(fp.Pos, others[i].Pose.BodyPos);
                if (d < bestD) { bestD = d; lookTarget = others[i].Pose.BodyPos; }
                float da = DistXZ(anchorPos, others[i].Pose.BodyPos);
                if (da < minIntruderDist) minIntruderDist = da;
            }
            if (AllowTtsCallouts && rank == 0 && minIntruderDist < 2.25f && now - vipLastWarnAt >= 4.5)
            {
                vipLastWarnAt = now;
                AiBotBrain.SpeakCachedCallout("Get the fuck away!", interrupt: false);
            }
            V3 localLook = RigMath.Rotate(RigMath.Conjugate(fp.BodyRot), new V3(lookTarget.x - fp.Pos.x, 0f, lookTarget.z - fp.Pos.z));
            float scanYaw = Math.Clamp(YawDegFrom(localLook), -75f, 75f);
            fp.HeadRot = RigMath.FromUnityEulerDeg(0f, scanYaw, 0f);
            slotPoses[b.Slot] = fp;
        }
    }

    // Mode 35: Cheerleader / Hype Squad

    private void UpdateCheerleader(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now, float dt)
    {
        if (hasPrevTargetPos)
        {
            float speed = DistXZ(prevTargetPos, anchorPos) / Math.Max(0.01f, dt);
            float heightAboveFloor = anchorPos.y - targetFloorRefY;
            if (anchorPos.y < targetFloorRefY) targetFloorRefY = anchorPos.y;
            else targetFloorRefY += (anchorPos.y - targetFloorRefY) * Math.Min(1f, dt * 0.4f);

            if (heightAboveFloor > 0.45f || speed > 4.2f)
            {
                hypeActiveUntil = now + 2.4;
                if (allowTtsCallouts && now >= nextHypeCalloutAt)
                {
                    nextHypeCalloutAt = now + 4.8;
                    AiBotBrain.SpeakCachedCallout(HypeLines[hypeLineIdx++ % HypeLines.Length], interrupt: false);
                }
            }
        }
        else
        {
            targetFloorRefY = anchorPos.y;
            hasPrevTargetPos = true;
        }
        prevTargetPos = anchorPos;

        bool megaHype = now < hypeActiveUntil;
        float bounceSpeed = megaHype ? 11.5f : 6.2f;
        float bounceAmp = megaHype ? 0.34f : 0.14f;
        V3 right = new(anchorFwd.z, 0f, -anchorFwd.x);

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float ang = active.Count == 1 ? 0f : (-0.75f + 1.50f * rank / (active.Count - 1));
            float r = 2.15f;
            V3 sideDir = new(
                anchorFwd.x * (float)Math.Cos(ang) + right.x * (float)Math.Sin(ang),
                0f,
                anchorFwd.z * (float)Math.Cos(ang) + right.z * (float)Math.Sin(ang));
            float jump = Math.Abs((float)Math.Sin(phase * bounceSpeed + rank * 0.45f)) * bounceAmp;
            float cheerFloorY = ResolveSlotGround(s, b.Slot, floorY, floorY - 0.56f).FloorY;
            V3 pos = new(anchorPos.x + sideDir.x * r, cheerFloorY + jump, anchorPos.z + sideDir.z * r);
            float yaw = YawDegFrom(new V3(-sideDir.x, 0f, -sideDir.z));
            float clap = (float)Math.Sin(phase * (megaHype ? 14f : 8f) + rank * 0.4f);
            float handX = megaHype ? (0.14f + Math.Abs(clap) * 0.22f) : (0.28f + clap * 0.08f);
            float handY = megaHype ? (0.42f + Math.Abs(clap) * 0.14f) : (0.30f + Math.Abs(clap) * 0.12f);

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = RigMath.FromUnityEulerDeg(-10f * Math.Abs(clap), 0f, clap * 8f),
                LHandPos = new V3(-handX, handY, 0.26f),
                LHandRot = RigMath.FromUnityEulerDeg(-35f, 0f, 18f),
                RHandPos = new V3(handX, handY, 0.26f),
                RHandRot = RigMath.FromUnityEulerDeg(-35f, 0f, -18f),
                Yaw = yaw
            };
        }
    }

    // Mode 36: Follow-The-Leader Parkour Trail (3D arc-length RigPose replay)

    private void UpdateParkourTrail(List<Bot> active, V3 anchorPos, V3 anchorFwd, RigPose targetRig, bool hasTargetRig, float floorY)
    {
        Q4 bRot = hasTargetRig && targetRig.Valid ? targetRig.BodyRot : RigMath.FromYawDeg(YawDegFrom(anchorFwd));
        Q4 hRot = hasTargetRig && targetRig.Valid ? targetRig.HeadRot : RigMath.Identity;
        V3 lp = hasTargetRig && targetRig.Valid ? targetRig.LHandPos : DefaultL;
        Q4 lr = hasTargetRig && targetRig.Valid ? targetRig.LHandRot : RigMath.Identity;
        V3 rp = hasTargetRig && targetRig.Valid ? targetRig.RHandPos : DefaultR;
        Q4 rr = hasTargetRig && targetRig.Valid ? targetRig.RHandRot : RigMath.Identity;

        if (parkourTrail.Count == 0)
        {
            parkourTrail.Add(new TrailSample { Pos = anchorPos, BodyRot = bRot, HeadRot = hRot, LHandPos = lp, LHandRot = lr, RHandPos = rp, RHandRot = rr, CumDist = 0f });
        }
        else
        {
            var last = parkourTrail[parkourTrail.Count - 1];
            float d = BotPosePhysics.Distance(last.Pos, anchorPos);
            if (d >= 0.12f)
            {
                parkourTrail.Add(new TrailSample
                {
                    Pos = anchorPos,
                    BodyRot = bRot,
                    HeadRot = hRot,
                    LHandPos = lp,
                    LHandRot = lr,
                    RHandPos = rp,
                    RHandRot = rr,
                    CumDist = last.CumDist + d
                });
                if (parkourTrail.Count > MaxParkourTrail)
                    parkourTrail.RemoveAt(0);
            }
        }

        float latestDist = parkourTrail[parkourTrail.Count - 1].CumDist;
        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float wantedArc = latestDist - (0.85f + rank * 0.75f);
            TrailSample sample;
            if (parkourTrail.Count < 2 || wantedArc <= parkourTrail[0].CumDist)
            {
                float back = 0.85f + rank * 0.75f;
                sample = new TrailSample
                {
                    Pos = new V3(anchorPos.x - anchorFwd.x * back, floorY, anchorPos.z - anchorFwd.z * back),
                    BodyRot = bRot, HeadRot = hRot, LHandPos = lp, LHandRot = lr, RHandPos = rp, RHandRot = rr
                };
            }
            else
            {
                sample = SampleParkourArc(wantedArc);
            }
            V3 fwd = RigMath.ForwardFrom(sample.BodyRot);
            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = sample.Pos,
                BodyRot = sample.BodyRot,
                HeadRot = sample.HeadRot,
                LHandPos = sample.LHandPos,
                LHandRot = sample.LHandRot,
                RHandPos = sample.RHandPos,
                RHandRot = sample.RHandRot,
                Yaw = YawDegFrom(fwd)
            };
        }
    }

    private TrailSample SampleParkourArc(float wantedArc)
    {
        for (int i = parkourTrail.Count - 1; i >= 1; i--)
        {
            var a = parkourTrail[i - 1];
            var b = parkourTrail[i];
            if (a.CumDist <= wantedArc && wantedArc <= b.CumDist)
            {
                float span = Math.Max(1e-4f, b.CumDist - a.CumDist);
                float t = Math.Clamp((wantedArc - a.CumDist) / span, 0f, 1f);
                return new TrailSample
                {
                    Pos = RigMath.Lerp(a.Pos, b.Pos, t),
                    BodyRot = RigMath.Slerp(a.BodyRot, b.BodyRot, t),
                    HeadRot = RigMath.Slerp(a.HeadRot, b.HeadRot, t),
                    LHandPos = RigMath.Lerp(a.LHandPos, b.LHandPos, t),
                    LHandRot = RigMath.Slerp(a.LHandRot, b.LHandRot, t),
                    RHandPos = RigMath.Lerp(a.RHandPos, b.RHandPos, t),
                    RHandRot = RigMath.Slerp(a.RHandRot, b.RHandRot, t),
                    CumDist = wantedArc
                };
            }
        }
        return parkourTrail[0];
    }

    // Mode 37: Musical Freeze-Dance Party

    private void UpdateFreezeDance(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, double now, float dt, bool emoteAudioActive)
    {
        bool realMusic = MicPipeline.ActiveSoundboardTrackCount > 0 || emoteAudioActive || MicPipeline.CurrentLevel > 0.04f;
        bool shouldFreeze;
        if (realMusic)
        {
            shouldFreeze = false;
            freezeNextToggleAt = now + 1.2;
        }
        else
        {
            if (now >= freezeNextToggleAt)
            {
                freezeDanceFrozen = !freezeDanceFrozen;
                freezeNextToggleAt = now + (freezeDanceFrozen ? 2.5 : 4.5);
                if (allowTtsCallouts && freezeDanceFrozen)
                    AiBotBrain.SpeakCachedCallout("Freeze!", interrupt: false);
            }
            shouldFreeze = freezeDanceFrozen;
        }

        float rad = Math.Clamp(s.radius > 0 ? s.radius : 2.6f, 1.8f, 5.5f);
        float walkSpd = Math.Max(4f, s.walkSpeed);

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            var (slotFY, _, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            float angle = phase * 0.9f + (float)(Math.PI * 2.0 * rank / Math.Max(1, active.Count));
            V3 circleSpot = new(anchorPos.x + (float)Math.Cos(angle) * rad, slotFY, anchorPos.z + (float)Math.Sin(angle) * rad);
            var st = GetSlotState(b, circleSpot, YawDegFrom(anchorFwd));

            if (shouldFreeze)
            {
                if (!st.HasFrozenPose)
                {
                    st.FrozenPos = st.Pos;
                    st.FrozenYaw = st.Yaw;
                    st.HasFrozenPose = true;
                }
                var (fY, sY, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
                Q4 baseYaw = RigMath.FromYawDeg(st.FrozenYaw);
                // Deterministic funny freeze pose per bot
                int poseKind = b.Slot % 4;
                V3 frozenGroundPos = new(st.FrozenPos.x, poseKind == 1 ? (sY + 0.36f) : fY, st.FrozenPos.z);
                Q4 bRot = poseKind switch
                {
                    0 => baseYaw, // T-Pose
                    1 => RigMath.Mul(baseYaw, RigMath.FromUnityEulerDeg(0f, 0f, 180f)), // Upside down
                    2 => RigMath.Mul(baseYaw, RigMath.FromUnityEulerDeg(32f, 0f, -16f)), // Dramatic lean
                    _ => RigMath.Mul(baseYaw, RigMath.FromUnityEulerDeg(-25f, 0f, 22f)) // Disco freeze
                };
                V3 lH = poseKind == 0 ? new V3(-0.75f, 0.15f, 0f) : new V3(-0.48f, 0.42f, 0.25f);
                V3 rH = poseKind == 0 ? new V3(0.75f, 0.15f, 0f) : new V3(0.45f, -0.10f, 0.35f);
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true, Pos = frozenGroundPos, BodyRot = bRot,
                    HeadRot = RigMath.FromUnityEulerDeg(0f, poseKind % 2 == 0 ? 28f : -28f, 15f),
                    LHandPos = lH, LHandRot = RigMath.Identity, RHandPos = rH, RHandRot = RigMath.Identity, Yaw = st.FrozenYaw
                };
            }
            else
            {
                st.HasFrozenPose = false;
                StepWalkToward(b, s, st, circleSpot, floorY, surfY, stopDist: 0.2f, speed: walkSpd, dt, out var fp);
                slotPoses[b.Slot] = fp;
            }
        }
    }

    // Mode 38: AI Tour Guide Mode (6 Forest Landmarks + A* WalkSim + Male TTS)

    private void UpdateAiTourGuide(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, double now, float dt)
    {
        if (s.tourStopIndex != lastExternalTourStop)
        {
            lastExternalTourStop = s.tourStopIndex;
            tourStopIdx = Math.Clamp(s.tourStopIndex, 0, ForestTourStops.Length - 1);
            tourNarratedThisStop = false;
            tourAdvanceAt = -100.0;
        }

        var stop = ForestTourStops[tourStopIdx];
        bool nearForest = BotPosePhysics.Distance(anchorPos, ForestTourStops[0].Pos) <= 50f;
        V3 goalBase = nearForest
            ? stop.Pos
            : new V3(
                anchorPos.x + (stop.Pos.x - ForestTourStops[0].Pos.x) * 0.35f,
                floorY,
                anchorPos.z + (stop.Pos.z - ForestTourStops[0].Pos.z) * 0.35f);

        V3 right = new(anchorFwd.z, 0f, -anchorFwd.x);
        float walkSpd = Math.Max(4f, s.walkSpeed);
        bool leaderArrived = false;

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            var (slotFY, _, _) = ResolveSlotGround(s, b.Slot, nearForest ? stop.Pos.y : floorY, (nearForest ? stop.Pos.y : floorY) - 0.56f);
            float spread = (rank - (active.Count - 1) * 0.5f) * 0.9f;
            V3 goal = new(goalBase.x + right.x * spread, slotFY, goalBase.z + right.z * spread);
            var st = GetSlotState(b, new V3(anchorPos.x, slotFY, anchorPos.z), YawDegFrom(anchorFwd));

            bool usedNav = false;
            if (s.slotNavDir != null && b.Slot >= 0 && b.Slot < s.slotNavDir.Length)
            {
                V3 nav = s.slotNavDir[b.Slot];
                float lenSq = nav.x * nav.x + nav.z * nav.z;
                if (lenSq > 0.0025f && nav.y > 0.05f && DistXZ(st.Pos, goal) > 1.8f)
                {
                    var (fY, sY, gNorm) = ResolveSlotGround(s, b.Slot, goal.y, goal.y - 0.56f);
                    float inv = 1f / (float)Math.Sqrt(lenSq);
                    st.Walk.StepManualDirection(ref st.Pos, ref st.Yaw, new V3(nav.x * inv, 0f, nav.z * inv), Math.Clamp(nav.y, 0.3f, 1f), fY, walkSpd, dt,
                        out Q4 bRot, out Q4 hRot, out V3 lPos, out Q4 lRot, out V3 rPos, out Q4 rRot, groundNormal: gNorm, groundSurfaceY: sY);
                    slotPoses[b.Slot] = new BotFormationPose { Valid = true, Pos = st.Pos, BodyRot = bRot, HeadRot = hRot, LHandPos = lPos, LHandRot = lRot, RHandPos = rPos, RHandRot = rRot, Yaw = st.Yaw };
                    usedNav = true;
                }
            }

            if (!usedNav)
            {
                float dToGoal = DistXZ(st.Pos, goal);
                if (rank == 0 && dToGoal <= 2.2f) leaderArrived = true;
                if (dToGoal <= 2.2f)
                {
                    float faceYaw = YawDegFrom(new V3(anchorPos.x - st.Pos.x, 0f, anchorPos.z - st.Pos.z));
                    float wave = (float)Math.Sin(phase * 6.5f) * 0.14f;
                    float arriveFloorY = ResolveSlotGround(s, b.Slot, nearForest ? stop.Pos.y : floorY, (nearForest ? stop.Pos.y : floorY) - 0.56f).FloorY;
                    slotPoses[b.Slot] = new BotFormationPose
                    {
                        Valid = true,
                        Pos = new V3(st.Pos.x, arriveFloorY, st.Pos.z),
                        BodyRot = RigMath.FromYawDeg(faceYaw),
                        HeadRot = RigMath.FromUnityEulerDeg((float)Math.Sin(phase * 4.0f) * 6f, 0f, 0f),
                        LHandPos = DefaultL, LHandRot = RigMath.Identity,
                        RHandPos = new V3(0.32f + wave, 0.35f, 0.25f), RHandRot = RigMath.Identity,
                        Yaw = faceYaw
                    };
                }
                else
                {
                    StepWalkToward(b, s, st, goal, nearForest ? stop.Pos.y : floorY, (nearForest ? stop.Pos.y : floorY) - 0.56f, stopDist: 0.4f, speed: walkSpd, dt, out var fp);
                    slotPoses[b.Slot] = fp;
                }
            }
        }

        if (leaderArrived)
        {
            if (!tourNarratedThisStop)
            {
                tourNarratedThisStop = true;
                tourAdvanceAt = now + 5.0;
                if (allowTtsCallouts)
                    AiBotBrain.SpeakCachedCallout(stop.Narration, interrupt: false);
            }
            else if (now >= tourAdvanceAt)
            {
                tourStopIdx = (tourStopIdx + 1) % ForestTourStops.Length;
                tourNarratedThisStop = false;
            }
        }
    }

    // Mode 39: 3D Sky Formations (Heart, Star, Crown, Arrow)

    private void UpdateSkyShapes(List<Bot> active, BotState s, V3 anchorPos, float floorY, float dt)
    {
        skyAngle += dt * (0.45f + Math.Clamp(s.orbitSpeed, 1, 20) * 0.08f);
        skyShapeTimer += dt;
        int shape = s.skyShapeMode;
        if (shape <= 0) shape = 1 + ((int)(skyShapeTimer / 10f) % 4); // Auto cycle every 10s

        float baseH = Math.Max(floorY, anchorPos.y) + 3.2f;
        Q4 spinQ = RigMath.FromYawDeg((float)(skyAngle * 180.0 / Math.PI));
        int n = active.Count;

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float u = (float)rank / Math.Max(1, n);
            V3 localPt = SampleSkyShapePoint(shape, u);
            V3 worldOff = RigMath.Rotate(spinQ, localPt);
            V3 pos = new(anchorPos.x + worldOff.x, baseH + worldOff.y, anchorPos.z + worldOff.z);
            float yaw = YawDegFrom(new V3(pos.x - anchorPos.x, 0f, pos.z - anchorPos.z));

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.62f, 0.08f, 0.06f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.62f, 0.08f, 0.06f),
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    public static V3 SampleSkyShapePoint(int shape, float u01)
    {
        double t = u01 * Math.PI * 2.0;
        switch (shape)
        {
            case 1: // Heart (parametric curve in XY plane)
                {
                    float sx = (float)(16.0 * Math.Pow(Math.Sin(t), 3));
                    float sy = (float)(13.0 * Math.Cos(t) - 5.0 * Math.Cos(2 * t) - 2.0 * Math.Cos(3 * t) - Math.Cos(4 * t));
                    return new V3(sx * 0.16f, sy * 0.16f, 0f);
                }
            case 2: // 5-Point Star
                {
                    double sector = u01 * 10.0;
                    int idx = (int)Math.Floor(sector) % 10;
                    double frac = sector - Math.Floor(sector);
                    double a0 = idx * Math.PI / 5.0 - Math.PI / 2.0;
                    double a1 = (idx + 1) * Math.PI / 5.0 - Math.PI / 2.0;
                    float r0 = (idx % 2 == 0) ? 2.2f : 0.95f;
                    float r1 = (idx % 2 == 0) ? 0.95f : 2.2f;
                    float x0 = (float)Math.Cos(a0) * r0, y0 = (float)Math.Sin(a0) * r0;
                    float x1 = (float)Math.Cos(a1) * r1, y1 = (float)Math.Sin(a1) * r1;
                    return new V3(x0 + (x1 - x0) * (float)frac, y0 + (y1 - y0) * (float)frac, 0f);
                }
            case 3: // Crown (ring with alternating peaks)
                {
                    float rad = 1.9f;
                    float y = (float)Math.Abs(Math.Sin(t * 2.5)) * 1.15f - 0.35f;
                    return new V3((float)Math.Cos(t) * rad, y, (float)Math.Sin(t) * rad);
                }
            default: // 4 = Arrow (chevron pointing forward +Z)
                {
                    if (u01 < 0.5f)
                    {
                        float k = u01 * 2f;
                        return new V3(0f, 0.2f * (float)Math.Sin(k * Math.PI), -1.8f + k * 3.6f);
                    }
                    else
                    {
                        float k = (u01 - 0.5f) * 2f;
                        float side = k < 0.5f ? -1f : 1f;
                        float s = k < 0.5f ? (k * 2f) : ((k - 0.5f) * 2f);
                        return new V3(side * s * 1.45f, 0f, 1.8f - s * 1.65f);
                    }
                }
        }
    }

    // Mode 40: Gesture-Reacting Companion (wave back, nod back, point back)

    private void UpdateGestureCompanion(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, RigPose targetRig, bool hasTargetRig, float floorY, float surfY, double now, float dt)
    {
        if (hasTargetRig && targetRig.Valid)
        {
            V3 rHand = targetRig.RHandPos;
            V3 headFwd = RigMath.Rotate(targetRig.HeadRot, new V3(0f, 0f, 1f));
            float headPitch = headFwd.y;

            if (hasPrevGesture)
            {
                // Detect high lateral hand wave
                if (rHand.y > 0.08f)
                {
                    float dx = rHand.x - lastHandX;
                    if (Math.Abs(dx) > 0.025f)
                    {
                        float sgn = Math.Sign(dx);
                        if (sgn != lastHandWaveSign)
                        {
                            lastHandWaveSign = sgn;
                            if (now > handWaveWindowEnd) { handWaveFlips = 1; handWaveWindowEnd = now + 1.0; }
                            else handWaveFlips++;
                            if (handWaveFlips >= 3)
                            {
                                gestureKind = 1; // Wave back
                                gestureActiveUntil = now + 1.8;
                                handWaveFlips = 0;
                            }
                        }
                    }
                }

                // Detect head pitch nod
                float dp = headPitch - lastHeadPitch;
                if (Math.Abs(dp) > 0.04f)
                {
                    float ns = Math.Sign(dp);
                    if (ns != lastHeadNodSign)
                    {
                        lastHeadNodSign = ns;
                        if (now > headNodWindowEnd) { headNodFlips = 1; headNodWindowEnd = now + 1.0; }
                        else headNodFlips++;
                        if (headNodFlips >= 3)
                        {
                            gestureKind = 2; // Nod back
                            gestureActiveUntil = now + 1.8;
                            headNodFlips = 0;
                        }
                    }
                }

                // Detect extended single-arm point
                float rDist = (float)Math.Sqrt(rHand.x * rHand.x + rHand.y * rHand.y + rHand.z * rHand.z);
                float lDist = (float)Math.Sqrt(targetRig.LHandPos.x * targetRig.LHandPos.x + targetRig.LHandPos.y * targetRig.LHandPos.y + targetRig.LHandPos.z * targetRig.LHandPos.z);
                if (rDist > 0.42f && lDist < 0.36f && gestureKind != 1)
                {
                    gestureKind = 3; // Point same direction
                    gesturePointDir = NormXZ(RigMath.Rotate(targetRig.BodyRot, rHand));
                    gestureActiveUntil = now + 1.0;
                }
            }
            lastHandX = rHand.x;
            lastHeadPitch = headPitch;
            hasPrevGesture = true;
        }
        if (now > gestureActiveUntil) gestureKind = 0;

        V3 right = new(anchorFwd.z, 0f, -anchorFwd.x);
        float walkSpd = Math.Max(4f, s.walkSpeed);

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            var (slotFY, _, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            float spread = (rank - (active.Count - 1) * 0.5f) * 0.95f;
            V3 spot = new(anchorPos.x + anchorFwd.x * 1.9f + right.x * spread, slotFY, anchorPos.z + anchorFwd.z * 1.9f + right.z * spread);
            var st = GetSlotState(b, spot, YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z)));
            StepWalkToward(b, s, st, spot, floorY, surfY, stopDist: 0.25f, speed: walkSpd, dt, out var fp);

            if (gestureKind == 1) // Wave back
            {
                float wave = (float)Math.Sin(phase * 12f) * 0.18f;
                fp.RHandPos = new V3(0.32f + wave, 0.38f, 0.25f);
            }
            else if (gestureKind == 2) // Nod back
            {
                fp.HeadRot = RigMath.FromUnityEulerDeg((float)Math.Sin(phase * 11f) * 22f, 0f, 0f);
            }
            else if (gestureKind == 3) // Point where player points
            {
                fp.Yaw = YawDegFrom(gesturePointDir);
                fp.BodyRot = RigMath.FromYawDeg(fp.Yaw);
                fp.RHandPos = new V3(0.18f, 0.12f, 0.60f);
            }
            slotPoses[b.Slot] = fp;
        }
    }

    // Mode 41: Wall-Cling / Spider-Man Tree Climb

    private void UpdateWallCling(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float dt)
    {
        V3 worldUp = new(0f, 1f, 0f);
        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            var st = GetSlotState(b, new V3(anchorPos.x + anchorFwd.x * 2.2f, floorY + 0.8f, anchorPos.z + anchorFwd.z * 2.2f), YawDegFrom(anchorFwd));
            st.WallClimbPhase += dt * (2.2f + Math.Clamp(s.walkSpeed, 2, 16) * 0.16f);

            V3 wallPt;
            V3 wallNorm;
            if (s.slotWallPos != null && b.Slot >= 0 && b.Slot < s.slotWallPos.Length &&
                s.slotWallNormal != null && b.Slot < s.slotWallNormal.Length &&
                s.slotWallPos[b.Slot].x > -90000f && float.IsFinite(s.slotWallPos[b.Slot].x) &&
                s.slotWallNormal[b.Slot].x > -90000f && float.IsFinite(s.slotWallNormal[b.Slot].x))
            {
                wallPt = s.slotWallPos[b.Slot];
                wallNorm = NormXZ(s.slotWallNormal[b.Slot]);
            }
            else
            {
                // Virtual wall 2.2m ahead of anchor when headless
                wallPt = new V3(anchorPos.x + anchorFwd.x * 2.2f, floorY, anchorPos.z + anchorFwd.z * 2.2f);
                wallNorm = new V3(-anchorFwd.x, 0f, -anchorFwd.z);
            }

            // wallRight = cross(Up, wallNorm)
            V3 wallRight = NormXZ(new V3(
                worldUp.y * wallNorm.z - worldUp.z * wallNorm.y,
                0f,
                worldUp.x * wallNorm.y - worldUp.y * wallNorm.x));

            float climbT = st.WallClimbPhase + rank * 0.9f;
            float baseH = (s.slotWallPos != null && b.Slot < s.slotWallPos.Length && s.slotWallPos[b.Slot].x > -90000f) ? wallPt.y - 0.5f : floorY;
            float upOff = 0.65f + (1f - (float)Math.Cos(climbT)) * 1.45f;
            float sideOff = (rank - (active.Count - 1) * 0.5f) * 0.95f + (float)Math.Sin(climbT * 0.5f) * 0.45f;

            V3 pos = new(
                wallPt.x + wallNorm.x * 0.24f + wallRight.x * sideOff,
                baseH + upOff,
                wallPt.z + wallNorm.z * 0.24f + wallRight.z * sideOff);

            // Press belly flat against the wall with head pointing straight up along the climb direction
            Q4 bRot = RigMath.LookRotation(worldUp, wallNorm);
            float lReach = (float)Math.Sin(climbT * 2.6f) * 0.28f;
            float rReach = -(float)Math.Sin(climbT * 2.6f) * 0.28f;

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = bRot,
                HeadRot = RigMath.FromUnityEulerDeg(-25f, 0f, 0f),
                LHandPos = new V3(-0.34f, 0.22f, 0.28f + lReach),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.34f, 0.22f, 0.28f + rReach),
                RHandRot = RigMath.Identity,
                Yaw = YawDegFrom(new V3(-wallNorm.x, 0f, -wallNorm.z))
            };
        }
    }

    // Mode 42: Trampoline Super-Bounce (progressive hops + mid-air flips)

    private static readonly float[] BouncePeaks = { 0.75f, 1.45f, 2.35f, 3.40f };
    private static readonly float[] BounceDurations = { 0.65f, 0.85f, 1.05f, 1.25f };

    private void UpdateTrampolineBounce(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, float dt)
    {
        V3 right = new(anchorFwd.z, 0f, -anchorFwd.x);
        float faceYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            var (groundY, _, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            float spread = (rank - (active.Count - 1) * 0.5f) * 1.15f;
            V3 baseSpot = new(anchorPos.x + anchorFwd.x * 2.2f + right.x * spread, groundY, anchorPos.z + anchorFwd.z * 2.2f + right.z * spread);
            var st = GetSlotState(b, baseSpot, faceYaw);
            if (st.BounceCycleTime <= 0f && rank > 0)
                st.BounceCycleTime = (rank * 0.22f) % BounceDurations[0];

            float dur = BounceDurations[st.BounceTier % BounceDurations.Length];
            float peak = BouncePeaks[st.BounceTier % BouncePeaks.Length];

            st.BounceCycleTime += dt;
            if (st.BounceCycleTime >= dur)
            {
                st.BounceCycleTime -= dur;
                st.BounceTier = (st.BounceTier + 1) % BouncePeaks.Length;
                dur = BounceDurations[st.BounceTier];
                peak = BouncePeaks[st.BounceTier];
            }

            float u = Math.Clamp(st.BounceCycleTime / Math.Max(0.1f, dur), 0f, 1f);
            float h = peak * 4f * u * (1f - u);
            bool crouch = u < 0.08f || u > 0.92f;
            float crouchDip = crouch ? -0.10f : 0f;

            Q4 bRot = RigMath.FromYawDeg(faceYaw);
            V3 lHand = DefaultL, rHand = DefaultR;
            if (st.BounceTier >= 1 && u >= 0.12f && u <= 0.88f)
            {
                float fu = (u - 0.12f) / 0.76f;
                Q4 flipQ = st.BounceTier switch
                {
                    1 => RigMath.FromUnityEulerDeg(360f * fu, 0f, 0f), // Frontflip
                    2 => RigMath.FromUnityEulerDeg(-360f * fu, 0f, 0f), // Backflip
                    _ => RigMath.FromUnityEulerDeg(360f * fu, 0f, 720f * fu) // Double-twist flip
                };
                bRot = RigMath.Normalize(RigMath.Mul(bRot, flipQ));
                lHand = new V3(-0.18f, -0.05f, 0.28f); // Tucked arms
                rHand = new V3(0.18f, -0.05f, 0.28f);
            }
            else if (!crouch)
            {
                lHand = new V3(-0.42f, 0.36f, 0.15f);
                rHand = new V3(0.42f, 0.36f, 0.15f);
            }

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(baseSpot.x, groundY + h + crouchDip, baseSpot.z),
                BodyRot = bRot,
                HeadRot = RigMath.Identity,
                LHandPos = lHand,
                LHandRot = RigMath.Identity,
                RHandPos = rHand,
                RHandRot = RigMath.Identity,
                Yaw = faceYaw
            };
        }
    }

    // Mode 43: Inverted Chaos Mirror (swapped L/R hands, upside-down, inverted head)

    private void UpdateInvertedChaosMirror(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, RigPose targetRig, bool hasTargetRig, float floorY, float surfY)
    {
        V3 right = new(anchorFwd.z, 0f, -anchorFwd.x);
        float faceYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));

        V3 srcL = hasTargetRig && targetRig.Valid ? targetRig.LHandPos : DefaultL;
        V3 srcR = hasTargetRig && targetRig.Valid ? targetRig.RHandPos : DefaultR;
        Q4 srcLRot = hasTargetRig && targetRig.Valid ? targetRig.LHandRot : RigMath.Identity;
        Q4 srcRRot = hasTargetRig && targetRig.Valid ? targetRig.RHandRot : RigMath.Identity;
        Q4 srcHead = hasTargetRig && targetRig.Valid ? targetRig.HeadRot : RigMath.Identity;

        // Swap L/R and invert X/Y + 180° Z flip; invert head rotation via Conjugate
        V3 invL = new(-srcR.x, -srcR.y, srcR.z);
        V3 invR = new(-srcL.x, -srcL.y, srcL.z);
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        Q4 invLRot = RigMath.Normalize(RigMath.Mul(srcRRot, flipZ));
        Q4 invRRot = RigMath.Normalize(RigMath.Mul(srcLRot, flipZ));
        Q4 invHead = RigMath.Normalize(RigMath.Conjugate(srcHead));

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float spread = (rank - (active.Count - 1) * 0.5f) * 0.95f;
            var (_, sY, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            V3 pos = new(anchorPos.x + anchorFwd.x * 1.8f + right.x * spread, sY + 0.36f, anchorPos.z + anchorFwd.z * 1.8f + right.z * spread);
            Q4 bRot = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(faceYaw), flipZ));

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = bRot,
                HeadRot = invHead,
                LHandPos = invL,
                LHandRot = invLRot,
                RHandPos = invR,
                RHandRot = invRRot,
                Yaw = faceYaw
            };
        }
    }

    // Mode 44: Roller Coaster Train (3D sweeping track + vertical loop-the-loop)

    private void UpdateRollerCoaster(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float dt)
    {
        bool joyOnly = s.formationControlMode == 1;
        float speedMul = 0.24f + Math.Clamp(s.walkSpeed, 2, 18) * 0.015f;
        if (!coasterInit)
        {
            coasterInit = true;
            coasterRoot = new V3(anchorPos.x, Math.Max(floorY, anchorPos.y) + 1.8f, anchorPos.z);
            coasterYaw = YawDegFrom(anchorFwd);
            coasterT = 0.0;
        }

        if (joyOnly)
        {
            float turnX = Math.Abs(s.joyTurnX) > 0.12f ? s.joyTurnX : 0f;
            coasterYaw += turnX * 95f * dt;
            double yr = s.joyYawDeg * Math.PI / 180.0;
            V3 jFwd = new((float)Math.Sin(yr), 0f, (float)Math.Cos(yr));
            V3 jRight = new(jFwd.z, 0f, -jFwd.x);
            float mx = Math.Abs(s.joyMoveX) > 0.12f ? s.joyMoveX : 0f;
            float my = Math.Abs(s.joyMoveY) > 0.12f ? s.joyMoveY : 0f;
            float ud = Math.Abs(s.joyUpDown) > 0.12f ? s.joyUpDown : 0f;
            float moveSpd = Math.Max(3f, s.walkSpeed);
            coasterRoot = new V3(
                coasterRoot.x + (jRight.x * mx + jFwd.x * my) * moveSpd * dt,
                Math.Max(floorY + 1.6f, coasterRoot.y + ud * moveSpd * 0.8f * dt),
                coasterRoot.z + (jRight.z * mx + jFwd.z * my) * moveSpd * dt);
            speedMul *= my < -0.12f ? -1f : (1f + Math.Abs(my) * 0.5f);
        }
        else
        {
            V3 targetCenter = new(anchorPos.x, Math.Max(floorY, anchorPos.y) + 1.8f, anchorPos.z);
            float followAlpha = 1f - (float)Math.Exp(-3.0 * dt);
            coasterRoot = RigMath.Lerp(coasterRoot, targetCenter, followAlpha);
        }

        coasterT = Repeat01Double(coasterT + dt * speedMul);
        Q4 trackYawQ = RigMath.FromYawDeg(coasterYaw);

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            double uCar = Repeat01Double(coasterT - rank * 0.042);
            EvaluateRollerCoasterTrack(uCar, out V3 localPos, out V3 localFwd, out V3 localUp);

            V3 worldOff = RigMath.Rotate(trackYawQ, localPos);
            V3 wPos = new(coasterRoot.x + worldOff.x, coasterRoot.y + worldOff.y, coasterRoot.z + worldOff.z);
            V3 wFwd = RigMath.Rotate(trackYawQ, localFwd);
            V3 wUp = RigMath.Rotate(trackYawQ, localUp);
            Q4 bRot = RigMath.LookRotation(wFwd, wUp);
            float cheerWave = (float)Math.Sin(phase * 10.5f + rank * 0.8f) * 0.08f;

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = wPos,
                BodyRot = bRot,
                HeadRot = RigMath.FromUnityEulerDeg(-12f, 0f, 0f),
                LHandPos = new V3(-0.34f, 0.46f + cheerWave, 0.14f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.20f, 0.18f, 0.34f),
                RHandRot = RigMath.Identity,
                Yaw = YawDegFrom(wFwd),
                HandPosition = BotFormationCoordinator.HandClosedRight,
                RideRightGrabbable = true
            };
        }
    }

    /// <summary>Evaluates a closed 3D roller-coaster track with a smooth vertical loop-the-loop (u in [0,1)).</summary>
    public static void EvaluateRollerCoasterTrack(double uRaw, out V3 pos, out V3 fwd, out V3 up)
    {
        double u = Repeat01Double(uRaw);
        const float loopR = 2.2f;
        const float sideR = 3.2f;

        // Vertical loop occupies [0.20, 0.60); horizontal banked figure oval occupies the remaining [0.60, 1.20)
        if (u >= 0.20 && u < 0.60)
        {
            double k = (u - 0.20) / 0.40;
            double th = k * Math.PI * 2.0; // 0=bottom, PI=upside-down top, 2PI=bottom
            float x = -sideR + (float)(k * 1.4);
            float y = loopR * (1f - (float)Math.Cos(th));
            float z = loopR * (float)Math.Sin(th);
            pos = new V3(x, y, z);
            fwd = Norm3DLocal(new V3(0.18f, loopR * (float)Math.Sin(th), loopR * (float)Math.Cos(th)));
            // Continuous inward centripetal loop normal -> smoothly flips upside-down (0, -1, 0) at apex!
            up = Norm3DLocal(new V3(0f, (float)Math.Cos(th), -(float)Math.Sin(th)));
        }
        else
        {
            double k = u >= 0.60 ? (u - 0.60) / 0.60 : (u + 0.40) / 0.60; // 0..1 around return arc
            double ang = Math.PI - k * Math.PI * 2.0;
            float cx = 0.7f;
            float halfW = sideR - 0.7f;
            float x = cx + (float)(Math.Cos(ang) * (u >= 0.60 ? (halfW + 0.7f * (1.0 - k)) : sideR));
            float z = (float)(Math.Sin(ang) * 3.8);
            float y = 0.45f * (float)Math.Sin(k * Math.PI);
            pos = new V3(x, y, z);
            // Smooth forward tangent via small step
            double k2 = Math.Min(1.0, k + 0.01);
            double ang2 = Math.PI - k2 * Math.PI * 2.0;
            float x2 = cx + (float)(Math.Cos(ang2) * sideR);
            float z2 = (float)(Math.Sin(ang2) * 3.8);
            float y2 = 0.45f * (float)Math.Sin(k2 * Math.PI);
            fwd = Norm3DLocal(new V3(x2 - x, y2 - y, z2 - z));
            // Subtle inward bank toward center
            up = Norm3DLocal(new V3(-x * 0.08f, 1f, -z * 0.08f));
        }
    }

    private static float SampleSlotFloorY(BotState s, int slot, float fallbackFloorY)
    {
        if (s?.slotFloorY != null && slot >= 0 && slot < s.slotFloorY.Length)
        {
            float fy = s.slotFloorY[slot];
            if (float.IsFinite(fy) && fy > -90000f && fy < 90000f) return fy;
        }
        if (s?.slotSurfaceY != null && slot >= 0 && slot < s.slotSurfaceY.Length)
        {
            float sy = s.slotSurfaceY[slot];
            if (float.IsFinite(sy) && sy > -90000f && sy < 90000f) return sy + 0.56f;
        }
        return fallbackFloorY;
    }

    // Mode 53: AI Trivia & Quiz Host (#8) - asks MC questions, scores voice answers, celebrates

    private void UpdateTriviaHost(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now, float dt)
    {
        string speakLine = null;
        bool celebrating;
        lock (triviaGate)
        {
            triviaActive = true;
            celebrating = now < triviaCelebrateUntil;

            if (triviaWaitingAnswer && now - triviaAskedAt >= 13.0)
            {
                var q = TriviaBank[Math.Clamp(triviaQuestionIdx, 0, TriviaBank.Length - 1)];
                triviaWaitingAnswer = false;
                triviaNextAt = now + 4.0;
                speakLine = $"Time's up! The answer was {q.Reveal}.";
            }
            else if (!triviaWaitingAnswer && now >= triviaNextAt && !celebrating)
            {
                triviaQuestionIdx = (triviaQuestionIdx + 1) % TriviaBank.Length;
                triviaWaitingAnswer = true;
                triviaAskedAt = now;
                triviaNextAt = now + 18.0;
                var q = TriviaBank[triviaQuestionIdx];
                speakLine = $"Trivia time! Question {triviaQuestionIdx + 1}: {q.Question}";
            }
        }

        if (speakLine != null && allowTtsCallouts)
            AiBotBrain.SpeakCachedCallout(speakLine, interrupt: false);

        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;
        bool speaking = AiBotBrain.IsSpeaking;

        for (int rank = 0; rank < k; rank++)
        {
            var b = active[rank];
            float yFloor = SampleSlotFloorY(s, b.Slot, floorY);
            float spread = (rank - (k - 1) * 0.5f) * 0.92f;
            float arcBack = rank == 0 ? 0f : 0.35f + Math.Abs(rank - (k - 1) * 0.5f) * 0.14f;
            V3 pos = new(anchorPos.x + fwd.x * (2.6f + arcBack) + right.x * spread, yFloor, anchorPos.z + fwd.z * (2.6f + arcBack) + right.z * spread);
            float faceYaw = YawDegFrom(new V3(anchorPos.x - pos.x, 0f, anchorPos.z - pos.z));

            float hop = celebrating ? Math.Abs((float)Math.Sin(now * 9.0 + rank * 0.7)) * 0.24f : 0f;
            V3 lPos, rPos;
            Q4 lRot = RigMath.Identity, rRot = RigMath.Identity;
            Q4 hRot;

            if (rank == 0)
            {
                if (speaking)
                {
                    float lvl = Math.Clamp(MicPipeline.CurrentLevel, 0.2f, 1.2f);
                    BotPosePhysics.ComputeSpeakingHandShape(9, (float)(now * 5.0), lvl, out lPos, out lRot, out rPos, out rRot);
                    hRot = RigMath.FromUnityEulerDeg((float)Math.Sin(now * 7.0) * 10f, 0f, 0f);
                }
                else
                {
                    float w = (float)Math.Sin(now * 2.6) * 0.08f;
                    lPos = new V3(-0.36f, 0.02f + w, 0.38f);
                    rPos = new V3(0.36f, 0.02f - w, 0.38f);
                    hRot = RigMath.FromUnityEulerDeg(-6f, (float)Math.Sin(now * 1.4) * 18f, 0f);
                }
            }
            else if (celebrating)
            {
                float clap = (float)Math.Sin(now * 12.0 + rank);
                lPos = new V3(-0.28f + clap * 0.14f, 0.32f + hop * 0.4f, 0.26f);
                rPos = new V3(0.28f - clap * 0.14f, 0.32f + hop * 0.4f, 0.26f);
                hRot = RigMath.FromUnityEulerDeg(-14f, clap * 14f, 0f);
            }
            else
            {
                float bob = (float)Math.Sin(now * 2.2 + rank) * 0.05f;
                lPos = new V3(-0.26f, -0.18f + bob, 0.26f);
                rPos = new V3(0.26f, -0.18f - bob, 0.26f);
                hRot = RigMath.FromUnityEulerDeg(-4f, (float)Math.Sin(now * 1.6 + rank) * 12f, 0f);
            }

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(pos.x, yFloor + hop, pos.z),
                BodyRot = RigMath.FromYawDeg(faceYaw),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = faceYaw
            };
        }
    }

    // Mode 54: AI Live Lobby Narrator (#9) - sports-style play-by-play commentary

    private void UpdateLobbyNarrator(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now, float dt)
    {
        var livePlayers = LobbyTracker.GetAllNonBotLatestPoses(now, maxStaleAgeSeconds: 4.0);
        V3 focusPos = anchorPos;
        string fastestName = "";
        float fastestSpeed = 0f;
        string highFlyer = "";
        float highestClimb = 0f;

        for (int i = 0; i < livePlayers.Count; i++)
        {
            var (actorNr, nick, pose) = livePlayers[i];
            string label = string.IsNullOrWhiteSpace(nick) ? $"Player {actorNr}" : nick;
            if (narratorTrack.TryGetValue(actorNr, out var prev))
            {
                double el = now - prev.Time;
                if (el > 0.05 && el < 4.0)
                {
                    float dx = pose.BodyPos.x - prev.Pos.x;
                    float dz = pose.BodyPos.z - prev.Pos.z;
                    float spd = (float)(Math.Sqrt(dx * dx + dz * dz) / el);
                    float climb = (float)((pose.BodyPos.y - prev.Pos.y) / el);
                    if (spd > fastestSpeed) { fastestSpeed = spd; fastestName = label; focusPos = pose.BodyPos; }
                    if (climb > highestClimb) { highestClimb = climb; highFlyer = label; }
                }
            }
            narratorTrack[actorNr] = (pose.BodyPos, now, label);
        }

        string chaseA = null, chaseB = null;
        float bestChaseDist = 2.2f;
        for (int i = 0; i < livePlayers.Count; i++)
        {
            for (int j = i + 1; j < livePlayers.Count; j++)
            {
                float d = BotPosePhysics.Distance(livePlayers[i].Pose.BodyPos, livePlayers[j].Pose.BodyPos);
                if (d < bestChaseDist)
                {
                    bestChaseDist = d;
                    chaseA = string.IsNullOrWhiteSpace(livePlayers[i].Nickname) ? $"Player {livePlayers[i].ActorNumber}" : livePlayers[i].Nickname;
                    chaseB = string.IsNullOrWhiteSpace(livePlayers[j].Nickname) ? $"Player {livePlayers[j].ActorNumber}" : livePlayers[j].Nickname;
                }
            }
        }

        if (now >= narratorNextLineAt && !AiBotBrain.IsSpeaking)
        {
            string line;
            if (chaseA != null && chaseB != null)
                line = $"Oh! {chaseA} and {chaseB} are neck and neck in a crazy close chase!";
            else if (highestClimb > 3.2f && !string.IsNullOrEmpty(highFlyer))
                line = $"Whoa! {highFlyer} just launched high into the air!";
            else if (fastestSpeed > 4.5f && !string.IsNullOrEmpty(fastestName))
                line = $"Look at {fastestName} blazing across the map at top speed!";
            else
            {
                string[] hype =
                {
                    "The lobby is warming up! Who is making the next big juke?",
                    "Welcome back to BananaBot Live! Keep those arms swinging!",
                    "What a vibe out here in the lobby — someone hit a branch line!"
                };
                line = hype[narratorIdleIdx++ % hype.Length];
            }
            LastNarratorLine = line;
            narratorNextLineAt = now + 7.5;
            if (allowTtsCallouts)
                AiBotBrain.SpeakCachedCallout(line, interrupt: false);
        }

        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;
        bool speaking = AiBotBrain.IsSpeaking;
        for (int rank = 0; rank < k; rank++)
        {
            var b = active[rank];
            float yFloor = SampleSlotFloorY(s, b.Slot, floorY);
            float spread = (rank - (k - 1) * 0.5f) * 0.85f;
            V3 pos = new(anchorPos.x + fwd.x * 2.4f + right.x * spread, yFloor, anchorPos.z + fwd.z * 2.4f + right.z * spread);
            float faceYaw = YawDegFrom(new V3(focusPos.x - pos.x, 0f, focusPos.z - pos.z));

            float talkWave = (float)Math.Sin(now * (speaking ? 7.5 : 2.5) + rank);
            V3 lPos = rank == 0
                ? new V3(-0.24f, 0.08f + talkWave * 0.08f, 0.36f)
                : new V3(-0.34f, -0.06f + talkWave * 0.06f, 0.30f);
            V3 rPos = rank == 0
                ? new V3(0.24f, 0.08f - talkWave * 0.08f, 0.36f)
                : new V3(0.34f, -0.06f - talkWave * 0.06f, 0.30f);
            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromYawDeg(faceYaw),
                HeadRot = RigMath.FromUnityEulerDeg(talkWave * 8f, 0f, 0f),
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = faceYaw
            };
        }
    }

    // Mode 55: Sync Hero / Cheer Squad (#10) - 6 coordinated routines with wave ripple

    private void UpdateHeroSquad(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, RigPose targetRig, bool hasTargetRig, float floorY, double now, float dt)
    {
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;

        for (int rank = 0; rank < k; rank++)
        {
            var b = active[rank];
            float yFloor = SampleSlotFloorY(s, b.Slot, floorY);
            float spread = (rank - (k - 1) * 0.5f) * 0.88f;
            float vBack = Math.Abs(rank - (k - 1) * 0.5f) * 0.34f;
            V3 pos = new(anchorPos.x + fwd.x * (2.2f + vBack) + right.x * spread, yFloor, anchorPos.z + fwd.z * (2.2f + vBack) + right.z * spread);
            float faceYaw = YawDegFrom(new V3(anchorPos.x - pos.x, 0f, anchorPos.z - pos.z));

            double localT = now - rank * 0.16;
            int routine = ((int)Math.Floor(Math.Max(0.0, localT) / 4.0)) % 6;
            float rt = (float)(localT % 4.0);
            float pulse = (float)Math.Sin(rt * 4.5);

            V3 lPos = DefaultL, rPos = DefaultR;
            Q4 lRot = RigMath.Identity, rRot = RigMath.Identity;
            Q4 hRot = RigMath.Identity;
            float pitch = 0f, roll = 0f, hopY = 0f;

            switch (routine)
            {
                case 0: // Superhero Landing
                    pitch = 26f;
                    lPos = new V3(-0.34f, -0.36f, 0.24f);
                    rPos = new V3(0.46f, -0.18f, -0.22f);
                    hRot = RigMath.FromUnityEulerDeg(-18f, 0f, 0f);
                    break;
                case 1: // Power Salute
                    lPos = new V3(-0.28f, -0.30f, 0.12f);
                    rPos = new V3(0.16f, 0.28f, 0.26f);
                    rRot = RigMath.FromUnityEulerDeg(-25f, 0f, -45f);
                    hRot = RigMath.FromUnityEulerDeg(-8f, 0f, 0f);
                    break;
                case 2: // Double Bicep Flex
                    lPos = new V3(-0.48f, 0.24f + pulse * 0.04f, 0.10f);
                    rPos = new V3(0.48f, 0.24f + pulse * 0.04f, 0.10f);
                    lRot = RigMath.FromUnityEulerDeg(0f, 0f, -65f);
                    rRot = RigMath.FromUnityEulerDeg(0f, 0f, 65f);
                    break;
                case 3: // Star Burst Jump
                    hopY = Math.Max(0f, (float)Math.Sin(rt * 3.14f)) * 0.42f;
                    lPos = new V3(-0.82f, 0.36f, 0.10f);
                    rPos = new V3(0.82f, 0.36f, 0.10f);
                    hRot = RigMath.FromUnityEulerDeg(-16f, 0f, 0f);
                    break;
                case 4: // Victory Wave
                    roll = pulse * 10f;
                    lPos = new V3(-0.46f + pulse * 0.18f, 0.46f, 0.16f);
                    rPos = new V3(0.46f + pulse * 0.18f, 0.46f, 0.16f);
                    hRot = RigMath.FromUnityEulerDeg(-10f, pulse * 18f, 0f);
                    break;
                default: // Live Target Mirror Ripple
                    if (hasTargetRig)
                    {
                        lPos = targetRig.LHandPos;
                        rPos = targetRig.RHandPos;
                        lRot = targetRig.LHandRot;
                        rRot = targetRig.RHandRot;
                        hRot = targetRig.HeadRot;
                    }
                    else
                    {
                        lPos = new V3(-0.62f, 0.18f + pulse * 0.16f, 0.22f);
                        rPos = new V3(0.62f, 0.18f - pulse * 0.16f, 0.22f);
                    }
                    break;
            }

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(pos.x, yFloor + hopY, pos.z),
                BodyRot = RigMath.FromUnityEulerDeg(pitch, faceYaw, roll),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = faceYaw
            };
        }
    }

    // Mode 66: Domino Wave / Mexican Wave (#11)

    private void UpdateDominoWave(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now)
    {
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;
        for (int rank = 0; rank < k; rank++)
        {
            var b = active[rank];
            float yFloor = SampleSlotFloorY(s, b.Slot, floorY);
            float spread = (rank - (k - 1) * 0.5f) * 0.85f;
            V3 pos = new(anchorPos.x + fwd.x * 2.25f + right.x * spread, yFloor, anchorPos.z + fwd.z * 2.25f + right.z * spread);
            float faceYaw = YawDegFrom(new V3(anchorPos.x - pos.x, 0f, anchorPos.z - pos.z));

            float wave = (float)Math.Sin(now * 4.6 - rank * 0.72);
            float lift = Math.Max(0f, wave);
            float hopY = lift * 0.48f;
            float armY = -0.18f + lift * 0.74f;
            float tiltBack = -lift * 18f;
            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(pos.x, yFloor + hopY, pos.z),
                BodyRot = RigMath.FromUnityEulerDeg(tiltBack, faceYaw, 0f),
                HeadRot = RigMath.FromUnityEulerDeg(-lift * 16f, 0f, 0f),
                LHandPos = new V3(-0.36f, armY, 0.22f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.36f, armY, 0.22f),
                RHandRot = RigMath.Identity,
                Yaw = faceYaw
            };
        }
    }

    // Mode 67: Synchronized Backflip / Cartwheel Troupe (#12)

    private void UpdateFlipTroupe(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now)
    {
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;
        for (int rank = 0; rank < k; rank++)
        {
            var b = active[rank];
            float yFloor = SampleSlotFloorY(s, b.Slot, floorY);
            float spread = (rank - (k - 1) * 0.5f) * 1.05f;
            V3 pos = new(anchorPos.x + fwd.x * 2.4f + right.x * spread, yFloor, anchorPos.z + fwd.z * 2.4f + right.z * spread);
            float faceYaw = YawDegFrom(new V3(anchorPos.x - pos.x, 0f, anchorPos.z - pos.z));

            double cycleT = Repeat01Double(now * 0.55 - rank * 0.11);
            bool isCartwheel = (rank % 2 == 1);
            float airArc = (float)Math.Sin(cycleT * Math.PI);
            float flipDeg = (float)(cycleT * 360.0);
            float hopY = airArc * 1.15f;
            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(pos.x, yFloor + hopY, pos.z),
                BodyRot = isCartwheel
                    ? RigMath.FromUnityEulerDeg(0f, faceYaw, flipDeg)
                    : RigMath.FromUnityEulerDeg(-flipDeg, faceYaw, 0f),
                HeadRot = RigMath.FromUnityEulerDeg(isCartwheel ? 0f : -18f, 0f, 0f),
                LHandPos = isCartwheel ? new V3(-0.82f, 0.32f, 0.08f) : new V3(-0.34f, 0.38f, 0.24f),
                LHandRot = RigMath.Identity,
                RHandPos = isCartwheel ? new V3(0.82f, 0.32f, 0.08f) : new V3(0.34f, 0.38f, 0.24f),
                RHandRot = RigMath.Identity,
                Yaw = faceYaw
            };
        }
    }

    // Mode 68: Breakdance Crew (#13) - 180-degree headspin grounded at surfY + 0.36f

    private void UpdateBreakdanceCrew(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, double now)
    {
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;
        for (int rank = 0; rank < k; rank++)
        {
            var b = active[rank];
            var (_, slotSurf, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            float spread = (rank - (k - 1) * 0.5f) * 1.15f;
            V3 pos = new(anchorPos.x + fwd.x * 2.25f + right.x * spread, slotSurf + 0.36f, anchorPos.z + fwd.z * 2.25f + right.z * spread);
            float spinYaw = (float)((now * (360.0 + (rank % 3) * 85.0) + rank * 60.0) % 360.0);
            float flare = (float)Math.Sin(now * 6.5 + rank * 1.1);
            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromUnityEulerDeg(180f, spinYaw, 8f * flare),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.62f, 0.24f + flare * 0.14f, 0.16f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.62f, 0.24f - flare * 0.14f, 0.16f),
                RHandRot = RigMath.Identity,
                Yaw = spinYaw
            };
        }
    }

    // Mode 69: Hand-Holding Conga Chain (#17) - closed grabbable hands linked along chain

    private void UpdateHandCongaChain(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, float surfY, float dt)
    {
        if (congaTrail.Count == 0)
        {
            for (int i = 0; i < 40; i++)
                congaTrail.Add(new V3(anchorPos.x - anchorFwd.x * (i * 0.15f), floorY, anchorPos.z - anchorFwd.z * (i * 0.15f)));
        }
        else
        {
            V3 head = congaTrail[0];
            float dSq = (anchorPos.x - head.x) * (anchorPos.x - head.x) + (anchorPos.z - head.z) * (anchorPos.z - head.z);
            if (dSq >= 0.0225f)
            {
                congaTrail.Insert(0, new V3(anchorPos.x, floorY, anchorPos.z));
                if (congaTrail.Count > MaxCongaTrail) congaTrail.RemoveAt(congaTrail.Count - 1);
            }
        }

        float walkSpd = Math.Max(4.2f, s.walkSpeed);
        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float targetDist = 1.05f + rank * 0.72f;
            var (slotFY, _, _) = ResolveSlotGround(s, b.Slot, floorY, surfY);
            V3 goal = SampleCongaPoint(targetDist, anchorPos, anchorFwd, slotFY);
            goal.y = slotFY;
            var st = GetSlotState(b, goal, YawDegFrom(anchorFwd));
            StepWalkToward(b, s, st, goal, floorY, surfY, stopDist: 0.22f, speed: walkSpd, dt, out var fp);

            float sway = (float)Math.Sin(phase * 6.0f - rank * 0.65f);
            fp.BodyRot = RigMath.Mul(fp.BodyRot, RigMath.FromUnityEulerDeg(0f, 0f, sway * 8f));
            fp.LHandPos = new V3(-0.34f, -0.04f + Math.Abs(sway) * 0.04f, 0.34f);
            fp.RHandPos = new V3(0.34f, -0.04f + Math.Abs(sway) * 0.04f, 0.34f);
            fp.HandPosition = BotFormationCoordinator.HandClosedBoth;
            fp.RideLeftGrabbable = true;
            fp.RideRightGrabbable = true;
            slotPoses[b.Slot] = fp;
        }
    }

    // Mode 70: Zero-G Moonwalk & Slow-Mo Matrix Dodge (#18) - -62° lean-back

    private void UpdateZeroGMatrix(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now)
    {
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;
        for (int rank = 0; rank < k; rank++)
        {
            var b = active[rank];
            float yFloor = SampleSlotFloorY(s, b.Slot, floorY);
            float spread = (rank - (k - 1) * 0.5f) * 1.05f;
            float drift = (float)Math.Sin(now * 0.9 + rank * 0.8) * 0.45f;
            float floatY = 0.72f + 0.36f * (float)Math.Sin(now * 1.4 + rank * 0.9);
            V3 pos = new(anchorPos.x + fwd.x * (2.3f + drift) + right.x * spread, yFloor + floatY, anchorPos.z + fwd.z * (2.3f + drift) + right.z * spread);
            float faceYaw = YawDegFrom(new V3(anchorPos.x - pos.x, 0f, anchorPos.z - pos.z));
            float wind = (float)Math.Sin(now * 2.1 + rank * 0.7);

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromUnityEulerDeg(-62f + wind * 8f, faceYaw, wind * 10f),
                HeadRot = RigMath.FromUnityEulerDeg(28f, wind * 18f, 0f),
                LHandPos = new V3(-0.62f, 0.08f + wind * 0.16f, 0.24f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.62f, 0.08f - wind * 0.16f, 0.24f),
                RHandRot = RigMath.Identity,
                Yaw = faceYaw
            };
        }
    }

    // Mode 77: Auto-Dodge / Tag Evader AI (#14) - Sprint, juke, and taunt

    private void UpdateTagEvader(List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now, float dt)
    {
        float stepDt = Math.Clamp(dt, 0.005f, 0.1f);
        float walkSpd = Math.Clamp(s.walkSpeed <= 0 ? 6f : s.walkSpeed, 2.5f, 11f);
        var remotePoses = new List<V3>();
        try
        {
            var others = LobbyTracker.GetAllNonBotLatestPoses(now, 5.0);
            if (others != null)
            {
                for (int i = 0; i < others.Count; i++)
                    if (others[i].Pose.Valid) remotePoses.Add(others[i].Pose.BodyPos);
            }
        }
        catch { }

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float yFloor = SampleSlotFloorY(s, b.Slot, floorY);
            if (!slotStates.TryGetValue(b.Slot, out var st))
            {
                float initAng = rank * (2f * (float)Math.PI / Math.Max(1, active.Count));
                st = new BotWalkState
                {
                    Initialized = true,
                    Pos = new V3(anchorPos.x + (float)Math.Cos(initAng) * 3.8f, yFloor, anchorPos.z + (float)Math.Sin(initAng) * 3.8f),
                    Yaw = YawDegFrom(anchorFwd)
                };
                slotStates[b.Slot] = st;
            }

            // Pick closest pursuing threat (fall back to anchorPos if no remote lobby players)
            V3 threat = anchorPos;
            float bestDist = DistXZ(st.Pos, anchorPos);
            for (int i = 0; i < remotePoses.Count; i++)
            {
                float d = DistXZ(st.Pos, remotePoses[i]);
                if (d < bestDist)
                {
                    bestDist = d;
                    threat = remotePoses[i];
                }
            }

            V3 away = NormXZ(new V3(st.Pos.x - threat.x, 0f, st.Pos.z - threat.z));
            if (bestDist < 0.05f)
            {
                float a = (float)(rank * 1.4 + now * 0.5);
                away = new V3((float)Math.Cos(a), 0f, (float)Math.Sin(a));
            }
            V3 perp = new(-away.z, 0f, away.x);
            float juke = (float)Math.Sin(now * 2.8 + rank * 1.7) * 0.55f;
            V3 moveDir = new(away.x + perp.x * juke, 0f, away.z + perp.z * juke);

            // Blend Unity nav obstacle avoidance when provided
            if (s.slotNavDir != null && b.Slot >= 0 && b.Slot < s.slotNavDir.Length)
            {
                V3 nd = s.slotNavDir[b.Slot];
                if (nd.y > 0.05f && (Math.Abs(nd.x) > 0.01f || Math.Abs(nd.z) > 0.01f))
                {
                    V3 navXZ = NormXZ(nd);
                    moveDir = new V3(moveDir.x * 0.55f + navXZ.x * 0.45f, 0f, moveDir.z * 0.55f + navXZ.z * 0.45f);
                }
            }
            moveDir = NormXZ(moveDir);

            // Sprint faster when threat is close; orbit/taunt comfortably when safe (> 6.0m)
            bool safe = bestDist > 6.0f;
            float speed = safe ? walkSpd * 0.25f : (bestDist < 2.8f ? walkSpd * 1.25f : walkSpd * 0.90f);
            float nx = st.Pos.x + moveDir.x * speed * stepDt;
            float nz = st.Pos.z + moveDir.z * speed * stepDt;

            // Keep bots inside a playful 16m leash around anchorPos so they never wander off map
            float ax = nx - anchorPos.x, az = nz - anchorPos.z;
            float ad = (float)Math.Sqrt(ax * ax + az * az);
            if (ad > 16f)
            {
                nx = anchorPos.x + ax * (16f / ad);
                nz = anchorPos.z + az * (16f / ad);
            }

            V3 goal = new(nx, yFloor, nz);
            if (safe)
            {
                st.Pos = new V3(nx, yFloor, nz);
                float faceYaw = YawDegFrom(new V3(threat.x - nx, 0f, threat.z - nz));
                st.Yaw = faceYaw;
                float tauntWave = (float)Math.Sin(now * 7.5 + rank) * 0.24f;
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = st.Pos,
                    BodyRot = RigMath.FromYawDeg(faceYaw),
                    HeadRot = RigMath.FromUnityEulerDeg(-4f, (float)Math.Sin(now * 3.0 + rank) * 18f, 0f),
                    LHandPos = new V3(-0.34f, 0.28f + tauntWave, 0.34f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.34f, 0.28f - tauntWave, 0.34f),
                    RHandRot = RigMath.Identity,
                    Yaw = faceYaw
                };
            }
            else
            {
                StepWalkToward(b, s, st, goal, floorY, floorY - 0.56f, stopDist: 0.05f, speed: speed, stepDt, out var fp);
                float hopY = bestDist < 2.5f ? Math.Abs((float)Math.Sin(now * 7.5 + rank)) * 0.42f : 0f;
                fp.Pos = new V3(fp.Pos.x, Math.Max(yFloor, fp.Pos.y) + hopY, fp.Pos.z);
                fp.HeadRot = RigMath.FromUnityEulerDeg(-6f, (float)Math.Sin(now * 3.6 + rank) * 32f, 0f);
                slotPoses[b.Slot] = fp;
            }
        }
    }

    private const float StandingRigHeight = 0.56f;

    private static float SampleSurface(BotState s, int slot, float fallbackSurfY)
        => ResolveSlotGround(s, slot, fallbackSurfY + StandingRigHeight, fallbackSurfY).SurfY;

    // Mode 94: Spatial 3D Boombox Concert Circle (bass-reactive surround ring)

    private void UpdateBoomboxConcert(
        List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now)
    {
        int n = active.Count;
        float baseR = Math.Clamp(Math.Max(1, s.radius) * 0.85f, 1.8f, 4.5f);
        float strength = Math.Clamp((s.visualizerStrength <= 0 ? 3 : s.visualizerStrength) / 3.0f, 0.5f, 2.5f);
        float bass = Math.Clamp(Math.Max(MicPipeline.CurrentLevel, BotMusicDj.CurrentBassLevel) * strength, 0f, 1.6f);
        float pulseR = baseR + bass * 0.45f;
        float rotAng = (float)(now * (0.35 + Math.Clamp(s.orbitSpeed, 1, 20) * 0.04));

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float ang = rotAng + (float)(Math.PI * 2.0 * rank / Math.Max(1, n));
            float wx = anchorPos.x + (float)Math.Cos(ang) * pulseR;
            float wz = anchorPos.z + (float)Math.Sin(ang) * pulseR;
            float surfY = SampleSurface(s, b.Slot, floorY - 0.56f);
            float wave = (float)Math.Sin(now * 6.5 + rank * 0.9) * (0.12f + bass * 0.42f);
            float wy = surfY + StandingRigHeight + 0.12f + wave + bass * 0.28f;

            V3 toCenter = NormXZ(new V3(anchorPos.x - wx, 0f, anchorPos.z - wz));
            float yaw = YawDegFrom(toCenter);
            float pump = (float)Math.Sin(now * 8.4 + rank * 1.1) * (0.18f + bass * 0.24f);
            float headNod = (float)Math.Sin(now * 8.4 + rank * 0.5) * (8f + bass * 18f);

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(wx, wy, wz),
                BodyRot = RigMath.FromUnityEulerDeg(bass * 8f, yaw, (float)Math.Sin(now * 4.2 + rank) * (4f + bass * 8f)),
                HeadRot = RigMath.FromUnityEulerDeg(headNod, 0f, 0f),
                LHandPos = new V3(-0.34f, 0.28f + pump, 0.34f),
                LHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, 0f),
                RHandPos = new V3(0.34f, 0.28f - pump, 0.34f),
                RHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, 0f),
                Yaw = yaw
            };
        }
    }

    // Mode 95: Classic Ghost Persona Pack (0=PBBV, 1=Daisy09, 2=Statue, 3=J3VU, 4=Banshee)

    private void UpdateGhostPersona(
        List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, RigPose targetRig, bool hasTargetRig,
        float floorY, double now, float stepDt)
    {
        int persona = Math.Clamp(s.ghostPersona, 0, 4);
        V3 targetLook = hasTargetRig
            ? NormXZ(RigMath.Rotate(RigMath.Normalize(RigMath.Mul(targetRig.BodyRot, targetRig.HeadRot)), new V3(0f, 0f, 1f)))
            : NormXZ(anchorFwd);
        V3 right = new(targetLook.z, 0f, -targetLook.x);
        int n = active.Count;

        if (allowTtsCallouts && !BotMusicDj.SuppressAudioForTest && MicPipeline.ActiveSoundboardTrackCount == 0)
        {
            if (persona == 1 && now - ghostAudioLastAt >= 11.0)
            {
                ghostAudioLastAt = now;
                MicPipeline.PlaySoundboard(GhostAudioSynth.GetDaisyMusicBoxPcm(), "Daisy09", loop: false, overlap: false, 0.72f, 1.0f);
            }
            else if (persona == 4 && now - ghostAudioLastAt >= 12.0)
            {
                ghostAudioLastAt = now;
                MicPipeline.PlaySoundboard(GhostAudioSynth.GetBansheeHumPcm(), "Banshee", loop: false, overlap: false, 0.65f, 1.0f);
            }
        }

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float lat = n > 1 ? (rank - (n - 1) * 0.5f) * 1.15f : 0f;
            float surfY = SampleSurface(s, b.Slot, floorY - StandingRigHeight);
            float spawnDist = persona switch { 0 => 5.2f, 2 => 4.2f, 4 => 2.1f, _ => 1.6f };
            float spawnY = persona == 3 ? surfY + 0.34f : (persona == 4 ? surfY + 1.55f : surfY + StandingRigHeight);
            V3 spawnPos = new(anchorPos.x + targetLook.x * spawnDist + right.x * lat, spawnY, anchorPos.z + targetLook.z * spawnDist + right.z * lat);
            float spawnYaw = YawDegFrom(NormXZ(new V3(anchorPos.x - spawnPos.x, 0f, anchorPos.z - spawnPos.z)));
            var st = GetSlotState(b, spawnPos, spawnYaw);
            V3 toBot = NormXZ(new V3(st.Pos.x - anchorPos.x, 0f, st.Pos.z - anchorPos.z));
            float dist = DistXZ(st.Pos, anchorPos);
            float dotLook = targetLook.x * toBot.x + targetLook.z * toBot.z;
            V3 toTarget = NormXZ(new V3(anchorPos.x - st.Pos.x, 0f, anchorPos.z - st.Pos.z));
            float stareYaw = YawDegFrom(toTarget);

            if (persona == 0) // PBBV: rigid T-pose stare; bursts forward when looked away or close
            {
                if (dotLook <= 0.55f || dist < 4.5f)
                {
                    float speed = dist < 4.5f ? 3.8f : 2.1f;
                    V3 goal = new(anchorPos.x - targetLook.x * 1.15f + right.x * lat * 0.5f, st.Pos.y, anchorPos.z - targetLook.z * 1.15f + right.z * lat * 0.5f);
                    float dx = goal.x - st.Pos.x, dz = goal.z - st.Pos.z;
                    float dm = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (dm > 0.25f)
                    {
                        float step = Math.Min(dm, speed * stepDt);
                        st.Pos = new V3(st.Pos.x + (dx / dm) * step, surfY + StandingRigHeight, st.Pos.z + (dz / dm) * step);
                    }
                }
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(st.Pos.x, surfY + StandingRigHeight, st.Pos.z),
                    BodyRot = RigMath.FromYawDeg(stareYaw),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.84f, 0.05f, 0.0f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.84f, 0.05f, 0.0f),
                    RHandRot = RigMath.Identity,
                    Yaw = stareYaw
                };
            }
            else if (persona == 1) // Daisy09: slow mechanical straight-arm march + jerky head tilt
            {
                V3 goal = new(anchorPos.x + targetLook.x * 1.6f + right.x * lat, surfY + StandingRigHeight, anchorPos.z + targetLook.z * 1.6f + right.z * lat);
                StepWalkToward(b, s, st, goal, surfY + StandingRigHeight, surfY, stopDist: 0.2f, speed: 1.35f, stepDt, out var fp);
                float jerkyTilt = ((int)(now * 2.5 + rank) % 2 == 0) ? 18f : -18f;
                fp.BodyRot = RigMath.FromYawDeg(stareYaw);
                fp.HeadRot = RigMath.FromUnityEulerDeg(4f, 0f, jerkyTilt);
                fp.LHandPos = new V3(-0.34f, 0.02f, 0.56f);
                fp.RHandPos = new V3(0.34f, 0.02f, 0.56f);
                fp.Yaw = stareYaw;
                slotPoses[b.Slot] = fp;
            }
            else if (persona == 2) // Statue: freezes stone-still when looked at (>0.615); stalks behind when looked away
            {
                if (!st.HasFrozenPose)
                {
                    st.HasFrozenPose = true;
                    st.FrozenPos = st.Pos;
                    st.FrozenYaw = stareYaw;
                }
                if (dotLook > 0.615f)
                {
                    // Completely frozen stone pose
                    slotPoses[b.Slot] = new BotFormationPose
                    {
                        Valid = true,
                        Pos = st.FrozenPos,
                        BodyRot = RigMath.FromYawDeg(st.FrozenYaw),
                        HeadRot = RigMath.Identity,
                        LHandPos = new V3(-0.84f, 0.06f, 0.0f),
                        LHandRot = RigMath.Identity,
                        RHandPos = new V3(0.84f, 0.06f, 0.0f),
                        RHandRot = RigMath.Identity,
                        Yaw = st.FrozenYaw
                    };
                }
                else
                {
                    // Looked away: silently advance / creep directly behind target
                    V3 goal = new(anchorPos.x - targetLook.x * 1.35f + right.x * lat * 0.5f, surfY + StandingRigHeight, anchorPos.z - targetLook.z * 1.35f + right.z * lat * 0.5f);
                    float dx = goal.x - st.Pos.x, dz = goal.z - st.Pos.z;
                    float dm = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (dm > 0.05f)
                    {
                        float step = Math.Min(dm, 8.5f * stepDt);
                        st.Pos = new V3(st.Pos.x + (dx / dm) * step, surfY + StandingRigHeight, st.Pos.z + (dz / dm) * step);
                    }
                    st.FrozenPos = st.Pos;
                    st.FrozenYaw = YawDegFrom(NormXZ(new V3(anchorPos.x - st.Pos.x, 0f, anchorPos.z - st.Pos.z)));
                    slotPoses[b.Slot] = new BotFormationPose
                    {
                        Valid = true,
                        Pos = st.Pos,
                        BodyRot = RigMath.FromYawDeg(st.FrozenYaw),
                        HeadRot = RigMath.Identity,
                        LHandPos = new V3(-0.34f, 0.14f, 0.58f),
                        LHandRot = RigMath.Identity,
                        RHandPos = new V3(0.34f, 0.14f, 0.58f),
                        RHandRot = RigMath.Identity,
                        Yaw = st.FrozenYaw
                    };
                }
            }
            else if (persona == 3) // J3VU: low hunched spider-crawl + frantic head spaz + twitch lunges
            {
                float jitterX = (float)Math.Sin(now * 23.0 + rank * 3.1) * 0.55f;
                V3 goal = new(anchorPos.x + targetLook.x * 1.4f + right.x * (lat + jitterX), surfY + 0.34f, anchorPos.z + targetLook.z * 1.4f + right.z * (lat + jitterX));
                float dx = goal.x - st.Pos.x, dz = goal.z - st.Pos.z;
                float dm = (float)Math.Sqrt(dx * dx + dz * dz);
                if (!st.Initialized || dm > 12f)
                {
                    st.Pos = goal;
                    st.Initialized = true;
                }
                else if (dm > 0.1f)
                {
                    float step = Math.Min(dm, 4.2f * stepDt);
                    st.Pos = new V3(st.Pos.x + (dx / dm) * step, surfY + 0.34f, st.Pos.z + (dz / dm) * step);
                }
                float spaz = (float)Math.Sin(now * 38.0 + rank * 1.7) * 48f;
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(st.Pos.x, surfY + 0.34f, st.Pos.z),
                    BodyRot = RigMath.FromUnityEulerDeg(52f, stareYaw, spaz * 0.25f),
                    HeadRot = RigMath.FromUnityEulerDeg(spaz * 0.5f, spaz, -spaz * 0.65f),
                    LHandPos = new V3(-0.56f, -0.22f, 0.38f + (float)Math.Sin(now * 22.0 + rank) * 0.18f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.56f, -0.22f, 0.38f - (float)Math.Sin(now * 22.0 + rank) * 0.18f),
                    RHandRot = RigMath.Identity,
                    Yaw = stareYaw
                };
            }
            else // Banshee: levitating drifting ghost with outstretched claw arms
            {
                float hoverY = surfY + 1.55f + (float)Math.Sin(now * 2.4 + rank) * 0.22f;
                V3 goal = new(anchorPos.x + targetLook.x * 2.1f + right.x * lat, hoverY, anchorPos.z + targetLook.z * 2.1f + right.z * lat);
                if (!st.Initialized)
                {
                    st.Pos = goal;
                    st.Initialized = true;
                }
                else
                {
                    float a = 1f - (float)Math.Exp(-1.8 * stepDt);
                    st.Pos = new V3(st.Pos.x + (goal.x - st.Pos.x) * a, hoverY, st.Pos.z + (goal.z - st.Pos.z) * a);
                }
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = st.Pos,
                    BodyRot = RigMath.FromUnityEulerDeg(18f, stareYaw, (float)Math.Sin(now * 1.9 + rank) * 10f),
                    HeadRot = RigMath.FromUnityEulerDeg(-10f, 0f, (float)Math.Sin(now * 2.6 + rank) * 14f),
                    LHandPos = new V3(-0.46f, 0.12f, 0.56f),
                    LHandRot = RigMath.FromUnityEulerDeg(-35f, 0f, 15f),
                    RHandPos = new V3(0.46f, 0.12f, 0.56f),
                    RHandRot = RigMath.FromUnityEulerDeg(-35f, 0f, -15f),
                    Yaw = stareYaw
                };
            }
        }
    }

    // Mode 96: Echo Ghost / Voice Parrot (listens w/ tilted ear -> freezes & repeats)

    private void UpdateEchoGhost(
        List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now, float stepDt)
    {
        VoiceParrotRecorder.Enabled = true;
        VoiceParrotRecorder.PreferredTargetActor = s.targetActor;
        bool parroting = VoiceParrotRecorder.IsPlayingParrot;
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int n = active.Count;

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float lat = n > 1 ? (rank - (n - 1) * 0.5f) * 1.1f : 0f;
            float surfY = SampleSurface(s, b.Slot, floorY - StandingRigHeight);
            V3 goal = new(anchorPos.x + fwd.x * 2.2f + right.x * lat, surfY + StandingRigHeight, anchorPos.z + fwd.z * 2.2f + right.z * lat);
            var st = GetSlotState(b, goal, YawDegFrom(NormXZ(new V3(anchorPos.x - goal.x, 0f, anchorPos.z - goal.z))));
            float yaw = YawDegFrom(NormXZ(new V3(anchorPos.x - st.Pos.x, 0f, anchorPos.z - st.Pos.z)));

            if (parroting)
            {
                float vib = (float)Math.Sin(now * 44.0 + rank) * 0.04f;
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(st.Pos.x + vib, surfY + StandingRigHeight, st.Pos.z),
                    BodyRot = RigMath.FromYawDeg(yaw),
                    HeadRot = RigMath.FromUnityEulerDeg(-8f, (float)Math.Sin(now * 28.0) * 12f, 0f),
                    LHandPos = new V3(-0.42f, 0.14f, 0.58f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.42f, 0.14f, 0.58f),
                    RHandRot = RigMath.Identity,
                    Yaw = yaw
                };
            }
            else
            {
                StepWalkToward(b, s, st, goal, surfY + StandingRigHeight, surfY, stopDist: 0.25f, speed: 1.9f, stepDt, out var fp);
                fp.BodyRot = RigMath.FromYawDeg(yaw);
                fp.HeadRot = RigMath.FromUnityEulerDeg(4f, 0f, 24f);
                fp.LHandPos = new V3(-0.28f, -0.18f, 0.24f);
                fp.RHandPos = new V3(0.28f, 0.28f, 0.12f); // raised near ear listening
                fp.Yaw = yaw;
                slotPoses[b.Slot] = fp;
            }
        }
    }

    // Mode 97: Scripted Ghost Event Sequencer (6 stages over 21s cycle)

    private void UpdateGhostSequencer(
        List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, RigPose targetRig, bool hasTargetRig,
        float floorY, double now, float stepDt)
    {
        if (ghostSeqStartAt < -50.0 || s.ghostSeqTrigger != lastGhostSeqTrigger)
        {
            lastGhostSeqTrigger = s.ghostSeqTrigger;
            ghostSeqStartAt = now;
            lastGhostSeqCyclePlayed = -1;
            ghostSeqStingerPlayedThisCycle = false;
            ghostSeqDaisyPlayedThisCycle = false;
        }

        double elapsed = Math.Max(0.0, now - ghostSeqStartAt);
        int cycle = (int)(elapsed / 21.0);
        if (cycle != lastGhostSeqCyclePlayed)
        {
            lastGhostSeqCyclePlayed = cycle;
            ghostSeqStingerPlayedThisCycle = false;
            ghostSeqDaisyPlayedThisCycle = false;
        }
        double t = elapsed % 21.0;

        int stage = t < 3.5 ? 0 : (t < 7.5 ? 1 : (t < 13.0 ? 2 : (t < 15.0 ? 3 : (t < 17.5 ? 4 : 5))));
        CurrentGhostStage = stage;

        V3 look = hasTargetRig
            ? NormXZ(RigMath.Rotate(RigMath.Normalize(RigMath.Mul(targetRig.BodyRot, targetRig.HeadRot)), new V3(0f, 0f, 1f)))
            : NormXZ(anchorFwd);
        V3 right = new(look.z, 0f, -look.x);

        if (allowTtsCallouts && !BotMusicDj.SuppressAudioForTest && MicPipeline.ActiveSoundboardTrackCount == 0)
        {
            if (stage == 2 && !ghostSeqDaisyPlayedThisCycle)
            {
                ghostSeqDaisyPlayedThisCycle = true;
                MicPipeline.PlaySoundboard(GhostAudioSynth.GetDaisyMusicBoxPcm(), "GhostSeqDaisy", loop: false, overlap: false, 0.72f, 1.0f);
            }
            else if (stage == 5 && !ghostSeqStingerPlayedThisCycle)
            {
                ghostSeqStingerPlayedThisCycle = true;
                MicPipeline.PlaySoundboard(GhostAudioSynth.GetScareStingerPcm(), "GhostSeqStinger", loop: false, overlap: false, 0.95f, 1.0f);
            }
        }

        int n = active.Count;
        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float lat = n > 1 ? (rank - (n - 1) * 0.5f) * 1.15f : 0f;
            float surfY = SampleSurface(s, b.Slot, floorY - 0.56f);
            V3 pos;
            Q4 hRot = RigMath.Identity;
            V3 lH = new(-0.84f, 0.05f, 0f), rH = new(0.84f, 0.05f, 0f);

            switch (stage)
            {
                case 0: // Perch hidden high & far
                    pos = new V3(anchorPos.x + look.x * 7.5f + right.x * lat, surfY + StandingRigHeight + 2.6f, anchorPos.z + look.z * 7.5f + right.z * lat);
                    hRot = RigMath.FromUnityEulerDeg(18f, 0f, 0f);
                    break;
                case 1: // Lock-on ground stare
                    pos = new V3(anchorPos.x + look.x * 6.0f + right.x * lat, surfY + StandingRigHeight, anchorPos.z + look.z * 6.0f + right.z * lat);
                    break;
                case 2: // Slow stiff-arm approach 6.0m -> 2.4m
                    {
                        float p = (float)((t - 7.5) / 5.5);
                        float d = 6.0f + (2.4f - 6.0f) * Math.Clamp(p, 0f, 1f);
                        pos = new V3(anchorPos.x + look.x * d + right.x * lat, surfY + StandingRigHeight, anchorPos.z + look.z * d + right.z * lat);
                        lH = new V3(-0.34f, 0.02f, 0.56f);
                        rH = new V3(0.34f, 0.02f, 0.56f);
                        hRot = RigMath.FromUnityEulerDeg(4f, 0f, (float)Math.Sin(now * 3.0) * 14f);
                        break;
                    }
                case 3: // Flicker glitch lateral teleports + head spaz
                    {
                        float flick = (((int)(now * 16.0 + rank)) % 2 == 0) ? 0.45f : -0.45f;
                        pos = new V3(anchorPos.x + look.x * 2.2f + right.x * (lat + flick), surfY + StandingRigHeight, anchorPos.z + look.z * 2.2f + right.z * (lat + flick));
                        float spaz = (float)Math.Sin(now * 42.0 + rank) * 44f;
                        hRot = RigMath.FromUnityEulerDeg(spaz * 0.4f, spaz, -spaz * 0.5f);
                        break;
                    }
                case 4: // Vanish straight up out of sight
                    pos = new V3(anchorPos.x + right.x * lat, surfY + StandingRigHeight + 18.0f, anchorPos.z + right.z * lat);
                    break;
                default: // Reappear 1.15m directly behind target's back!
                    pos = new V3(anchorPos.x - look.x * 1.15f + right.x * lat * 0.5f, surfY + StandingRigHeight, anchorPos.z - look.z * 1.15f + right.z * lat * 0.5f);
                    lH = new V3(-0.38f, 0.16f, 0.62f);
                    rH = new V3(0.38f, 0.16f, 0.62f);
                    break;
            }

            float yaw = YawDegFrom(NormXZ(new V3(anchorPos.x - pos.x, 0f, anchorPos.z - pos.z)));
            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = hRot,
                LHandPos = lH,
                LHandRot = RigMath.Identity,
                RHandPos = rH,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 98: Cinematic Director & Freeze-Frame Mannequins [BETA]

    private void UpdateCinematicDirector(
        List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now)
    {
        if (!s.betaUnlocked) return;
        V3 fwd = NormXZ(anchorFwd);
        float baseYaw = YawDegFrom(fwd);
        int n = active.Count;
        float radius = 2.8f;

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float surfY = SampleSurface(s, b.Slot, floorY - StandingRigHeight);
            float spread = n > 1 ? ((rank / (float)(n - 1)) - 0.5f) * 2.2f : 0f;
            float angRad = (baseYaw * (float)(Math.PI / 180.0)) + spread;
            float wx = anchorPos.x + (float)Math.Sin(angRad) * radius;
            float wz = anchorPos.z + (float)Math.Cos(angRad) * radius;
            float crouch = (rank % 2 == 1) ? -0.18f : 0.06f;
            float wy = surfY + StandingRigHeight + crouch;
            float yaw = YawDegFrom(NormXZ(new V3(anchorPos.x - wx, 0f, anchorPos.z - wz)));

            var st = GetSlotState(b, new V3(wx, wy, wz), yaw);
            if (s.betaFreezeFrame && st.HasFrozenPose)
            {
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = st.FrozenPos,
                    BodyRot = RigMath.FromYawDeg(st.FrozenYaw),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.18f, 0.24f, 0.42f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.18f, 0.28f, 0.42f),
                    RHandRot = RigMath.Identity,
                    Yaw = st.FrozenYaw
                };
                continue;
            }

            float sway = s.betaFreezeFrame ? 0f : (float)Math.Sin(now * 2.4 + rank) * 0.06f;
            float camBob = s.betaFreezeFrame ? 0f : (float)Math.Cos(now * 3.1 + rank * 0.7) * 0.05f;
            V3 pos = new(wx + sway, wy + camBob, wz);
            st.FrozenPos = pos;
            st.FrozenYaw = yaw;
            st.HasFrozenPose = true;

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = RigMath.FromUnityEulerDeg(crouch < 0 ? -8f : 6f, 0f, 0f),
                LHandPos = new V3(-0.18f, 0.24f + camBob * 0.5f, 0.42f),
                LHandRot = RigMath.FromUnityEulerDeg(-15f, 20f, 0f),
                RHandPos = new V3(0.18f, 0.28f - camBob * 0.5f, 0.42f),
                RHandRot = RigMath.FromUnityEulerDeg(-15f, -20f, 0f),
                Yaw = yaw
            };
        }
    }

    // Mode 99: 1v1 Dance Battle Circle [BETA]

    private void UpdateDanceBattle(
        List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now)
    {
        if (!s.betaUnlocked) return;
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        V3 stageCenter = new(anchorPos.x + fwd.x * 2.4f, anchorPos.y, anchorPos.z + fwd.z * 2.4f);
        int n = active.Count;
        int dancerTurn = ((int)(now / 4.0)) % 2;

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float surfY = SampleSurface(s, b.Slot, floorY - StandingRigHeight);
            if (rank < 2)
            {
                float side = rank == 0 ? -0.78f : 0.78f;
                float wx = stageCenter.x + right.x * side;
                float wz = stageCenter.z + right.z * side;
                bool activeSolo = rank == dancerTurn;
                float hop = activeSolo ? Math.Abs((float)Math.Sin(now * 9.0)) * 0.26f : (float)Math.Sin(now * 4.5 + rank) * 0.04f;
                float yaw = YawDegFrom(NormXZ(new V3(stageCenter.x - wx, 0f, stageCenter.z - wz)));
                float armWave = activeSolo ? (float)Math.Sin(now * 11.5) * 0.34f : 0f;

                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(wx, surfY + StandingRigHeight + hop, wz),
                    BodyRot = RigMath.FromUnityEulerDeg(activeSolo ? (float)Math.Sin(now * 5.8) * 14f : 0f, yaw, activeSolo ? (float)Math.Cos(now * 6.0) * 12f : 0f),
                    HeadRot = RigMath.FromUnityEulerDeg((float)Math.Sin(now * 9.0) * (activeSolo ? 16f : 6f), 0f, 0f),
                    LHandPos = new V3(-0.32f, activeSolo ? 0.22f + armWave : -0.10f, activeSolo ? 0.36f : 0.18f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.32f, activeSolo ? 0.22f - armWave : -0.10f, activeSolo ? 0.36f : 0.18f),
                    RHandRot = RigMath.Identity,
                    Yaw = yaw
                };
            }
            else
            {
                int crowdCount = Math.Max(1, n - 2);
                int crowdIdx = rank - 2;
                float ang = (float)(Math.PI * 2.0 * crowdIdx / crowdCount);
                float wx = stageCenter.x + (float)Math.Cos(ang) * 2.9f;
                float wz = stageCenter.z + (float)Math.Sin(ang) * 2.9f;
                float yaw = YawDegFrom(NormXZ(new V3(stageCenter.x - wx, 0f, stageCenter.z - wz)));
                float cheer = Math.Abs((float)Math.Sin(now * 7.2 + rank * 0.8)) * 0.16f;
                float pump = (float)Math.Sin(now * 8.4 + rank) * 0.18f;

                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(wx, surfY + StandingRigHeight + cheer, wz),
                    BodyRot = RigMath.FromYawDeg(yaw),
                    HeadRot = RigMath.FromUnityEulerDeg(-10f, 0f, 0f),
                    LHandPos = new V3(-0.30f, 0.34f + pump, 0.26f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.30f, 0.34f - pump, 0.26f),
                    RHandRot = RigMath.Identity,
                    Yaw = yaw
                };
            }
        }
    }

    // Mode 100: Red Light Green Light Host [BETA]

    private void UpdateRedLightGreenLight(
        List<Bot> active, BotState s, V3 anchorPos, V3 anchorFwd, float floorY, double now)
    {
        if (!s.betaUnlocked) return;
        double cycle = Repeat01Double(now / 8.5) * 8.5;
        bool redLight = cycle >= 5.0; // 0..5s Green Light, 5..8.5s Red Light
        CurrentRlglRedLight = redLight;

        if (redLight && !rlglWasRedLight)
        {
            rlglTargetSnapPos = anchorPos;
            rlglHasSnap = true;
        }
        else if (!redLight)
        {
            rlglHasSnap = false;
        }
        rlglWasRedLight = redLight;

        if (redLight && rlglHasSnap && DistXZ(anchorPos, rlglTargetSnapPos) > 0.35f)
            rlglMovedAlertUntil = now + 1.5;

        bool caught = now < rlglMovedAlertUntil;
        V3 fwd = NormXZ(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int n = active.Count;

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            float surfY = SampleSurface(s, b.Slot, floorY - StandingRigHeight);
            float lat = n > 1 ? (rank - (n - 1) * 0.5f) * 1.15f : 0f;
            float dist = caught ? 1.45f : 4.2f;
            float wx = anchorPos.x + fwd.x * dist + right.x * lat;
            float wz = anchorPos.z + fwd.z * dist + right.z * lat;
            float stareYaw = YawDegFrom(NormXZ(new V3(anchorPos.x - wx, 0f, anchorPos.z - wz)));

            if (redLight)
            {
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(wx, surfY + StandingRigHeight + (caught ? 0.14f : 0f), wz),
                    BodyRot = RigMath.FromYawDeg(stareYaw),
                    HeadRot = RigMath.Identity,
                    LHandPos = caught ? new V3(-0.24f, 0.12f, 0.64f) : new V3(-0.82f, 0.04f, 0f),
                    LHandRot = RigMath.Identity,
                    RHandPos = caught ? new V3(0.24f, 0.12f, 0.64f) : new V3(0.82f, 0.04f, 0f),
                    RHandRot = RigMath.Identity,
                    Yaw = stareYaw
                };
            }
            else
            {
                float groove = (float)Math.Sin(now * 6.0 + rank * 0.6) * 0.14f;
                float awayYaw = stareYaw + 180f;
                slotPoses[b.Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(wx, surfY + StandingRigHeight + Math.Abs(groove) * 0.5f, wz),
                    BodyRot = RigMath.FromYawDeg(awayYaw),
                    HeadRot = RigMath.FromUnityEulerDeg(0f, (float)Math.Sin(now * 3.0 + rank) * 20f, 0f),
                    LHandPos = new V3(-0.34f, 0.18f + groove, 0.30f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.34f, 0.18f - groove, 0.30f),
                    RHandRot = RigMath.Identity,
                    Yaw = awayYaw
                };
            }
        }
    }

    private static double Repeat01Double(double x)
    {
        double r = x - Math.Floor(x);
        return r < 0.0 ? r + 1.0 : r;
    }

    private static V3 Norm3DLocal(V3 v)
    {
        float m = (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        return m < 1e-5f ? new V3(0f, 0f, 1f) : new V3(v.x / m, v.y / m, v.z / m);
    }

    private static V3 NormXZ(V3 v)
    {
        float m = (float)Math.Sqrt(v.x * v.x + v.z * v.z);
        return m < 1e-4f ? new V3(0f, 0f, 1f) : new V3(v.x / m, 0f, v.z / m);
    }

    private static float DistXZ(V3 a, V3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return (float)Math.Sqrt(dx * dx + dz * dz);
    }

    private static float YawDegFrom(V3 dir) => (float)(Math.Atan2(dir.x, dir.z) * 180.0 / Math.PI);
}

/// <summary>Procedural 24kHz mono eerie ghost SFX cached once in memory (zero external files).</summary>
internal static class GhostAudioSynth
{
    private const int SR = 24000;
    private static readonly object gate = new();
    private static float[] daisyCache;
    private static float[] bansheeCache;
    private static float[] stingerCache;

    public static float[] GetDaisyMusicBoxPcm()
    {
        lock (gate)
        {
            if (daisyCache != null) return daisyCache;
            // Slightly detuned eerie music-box chime sequence
            float[] notes = { 587.3f, 493.9f, 392.0f, 293.7f, 329.6f, 369.9f, 392.0f, 329.6f };
            float noteDur = 0.40f;
            int total = (int)(notes.Length * noteDur * SR);
            var pcm = new float[total];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(n * noteDur * SR);
                int len = (int)(noteDur * SR);
                float freq = notes[n] * (n % 2 == 0 ? 0.992f : 1.006f);
                for (int i = 0; i < len && start + i < total; i++)
                {
                    float t = i / (float)SR;
                    float env = MathF.Exp(-t * 4.8f) * Math.Min(1f, t * 80f);
                    float s = MathF.Sin(2f * MathF.PI * freq * t) * 0.55f +
                              MathF.Sin(2f * MathF.PI * freq * 2.008f * t) * 0.22f;
                    pcm[start + i] = s * env * 0.55f;
                }
            }
            daisyCache = pcm;
            return daisyCache;
        }
    }

    public static float[] GetBansheeHumPcm()
    {
        lock (gate)
        {
            if (bansheeCache != null) return bansheeCache;
            int total = (int)(2.4f * SR);
            var pcm = new float[total];
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)SR;
                float env = MathF.Sin(MathF.PI * (t / 2.4f));
                float vib = 1.0f + 0.04f * MathF.Sin(2f * MathF.PI * 5.2f * t);
                float s = MathF.Sin(2f * MathF.PI * 310f * vib * t) * 0.45f +
                          MathF.Sin(2f * MathF.PI * 466f * vib * t) * 0.30f +
                          MathF.Sin(2f * MathF.PI * 622f * vib * t) * 0.12f;
                pcm[i] = s * env * 0.45f;
            }
            bansheeCache = pcm;
            return bansheeCache;
        }
    }

    public static float[] GetScareStingerPcm()
    {
        lock (gate)
        {
            if (stingerCache != null) return stingerCache;
            int total = (int)(1.1f * SR);
            var pcm = new float[total];
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)SR;
                float env = MathF.Exp(-t * 3.2f) * Math.Min(1f, t * 120f);
                float s = MathF.Sin(2f * MathF.PI * 92.5f * t) * 0.55f +
                          MathF.Sin(2f * MathF.PI * 98.0f * t) * 0.45f +
                          MathF.Sin(2f * MathF.PI * 622.2f * t) * 0.25f;
                pcm[i] = Math.Clamp(s * env * 0.72f, -0.95f, 0.95f);
            }
            stingerCache = pcm;
            return stingerCache;
        }
    }
}
