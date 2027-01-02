using System;
using System.Collections.Generic;

namespace BotEngine;

public struct BotFormationPose
{
    public bool Valid;
    public V3 Pos;
    public Q4 BodyRot;
    public Q4 HeadRot;
    public V3 LHandPos;
    public Q4 LHandRot;
    public V3 RHandPos;
    public Q4 RHandRot;
    public float Yaw;
    public int HandPosition;
    public bool RideLeftGrabbable;
    public bool RideRightGrabbable;
    public bool IsLowerLimbRole;
    public bool UseForwardKneeIK;
    public Q4 TargetBodyRot;
    public V3 LeftElbowDir;
    public V3 RightElbowDir;
    public bool UseNativeHoldWeld;
    public int NativeHoldViewId;
    public V3 NativeHoldOffset;
    public bool EmoteHandled;
    public bool ForceTeleport;
}

/// <summary>
/// Coordinates multi-bot articulated creatures, vehicles, and flying constructs (modes 14..29),
/// densely re-indexing active eligible bots and supporting both VR joystick control and target following/circling.
/// </summary>
public sealed partial class BotFormationCoordinator
{
    public const int HandClosedRight = 999;
    public const int HandClosedLeft = 999_000;
    public const int HandClosedBoth = 999_999;

    private const int SpineCap = 400;
    private const float StandingRigHeight = 0.56f;
    private static readonly V3 DefaultL = new(-0.22f, -0.35f, 0.25f);
    private static readonly V3 DefaultR = new(0.22f, -0.35f, 0.25f);
    // 170 deg pitch around local X folds the head mesh along torso local -Y (deep inside the torso)
    // and tilts the snout inward into the chest core so nothing pokes out front or back.
    private static readonly Q4 HiddenBackwardsHeadRot = RigMath.FromUnityEulerDeg(170f, 0f, 0f);
    // 180 deg Z-roll folds the skull straight down into the torso core and +35 deg X buries face/mouth well behind the chest wall so nothing z-fights through.
    private static readonly Q4 HiddenInsideBodyHeadRot = RigMath.FromUnityEulerDeg(165f, 95f, -5f);

    private static float EffectiveRigScale(BotState s) =>
        (s != null && s.betaUnlocked && s.trainShrink)
            ? Math.Clamp(s.trainScale > 0.05f ? s.trainScale : 0.38f, 0.15f, 0.90f)
            : 1.0f;

    private int lastMode = -1;
    private bool initialized;
    private V3 rootPos;
    private float rootYaw;
    private float rootPitch;
    private float rootRoll;
    private float phase;
    private float movePhase;
    private float moveBlend;
    private float orbitAngle;
    private float wheelAngle;
    private float heliRotorAngle;
    private float treadProgress;
    private float dominoTime;
    private int lastCatapultSeq;
    private float catapultLaunchTimer;
    private V3 aiBipedalGoal;
    private bool aiBipedalHasGoal;
    private double aiBipedalNextPickAt = -100.0;
    private float aiBipedalTalkPhase;
    private int aiBipedalSeed;
    private bool userLegsInit;
    private int mode120EmoteFbSeq = -1;
    private int mode120EmoteFbIdx = -1;
    private double mode120EmoteFbStart;
    private int mode124EmoteFbSeq = -1;
    private int mode124EmoteFbIdx = -1;
    private double mode124EmoteFbStart;
    private float mode124RideStepPhase;
    private float mode124RideAmp;
    private V3 mode124RidePrevPos;
    private float mode124RidePrevYaw;
    private V3 mode124RideVel;
    private bool mode124RideInit;
    private int bipedalEmoteFbSeq = -1;
    private int bipedalEmoteFbIdx = -1;
    private double bipedalEmoteFbStart;

    private static double ResolveFormationEmoteSampleTime(
        int emoteSeq, int emoteIdx, float emoteSpeed, bool emoteFreeze, double now,
        ref int fbSeq, ref int fbIdx, ref double fbStart)
    {
        if (emoteSeq != fbSeq || emoteIdx != fbIdx)
        {
            fbSeq = emoteSeq;
            fbIdx = emoteIdx;
            fbStart = now;
        }
        float eSpeed = emoteSpeed > 0.05f ? emoteSpeed : 1f;
        double syncStart = fbStart;
        if (EmoteSyncClock.TryGetState(emoteSeq, emoteIdx, out bool sPrep, out bool sReady, out double sStartAt))
        {
            if (sReady)
                syncStart = sStartAt;
            else if (sPrep && (now - fbStart) < 12.0)
                syncStart = now;
        }
        double sampleTime = Math.Max(0.0, (now - syncStart) * eSpeed);
        if (emoteFreeze) sampleTime = 0.25;
        return sampleTime;
    }
    private V3 userLegsPrevPos;
    private float userLegsPrevYaw;
    private float userLegsSmoothedYaw;
    private V3 userLegsVel;
    private float userLegsStepPhase;
    private float userLegsAmp;
    private float userLegsAirBlend;
    private float userLegsDancePhase;
    private float spiderLegYaw;
    private bool hasSpiderLegYaw;
    private float spiderTurnStepPhase;
    // Procedural 4-limb world-space foot-locking fallback (for !hasSpiderSurface, Mode 78/79, & selftests): 0=FL, 1=FR, 2=BL, 3=BR
    private bool spiderFootInit;
    private readonly V3[] spiderPlantedPos = new V3[4];
    private readonly bool[] spiderLimbStepping = new bool[4];
    private readonly float[] spiderStepT = new float[4];
    private readonly V3[] spiderStepStart = new V3[4];
    private readonly V3[] spiderStepTarget = new V3[4];
    private readonly float[] spiderStepDur = { 0.16f, 0.16f, 0.16f, 0.16f };
    private readonly float[] spiderStepStartAt = { -10f, -10f, -10f, -10f };
    private readonly float[] spiderLastStepEndAt = { -10f, -10f, -10f, -10f };
    private readonly float[] spiderStepLiftMax = new float[4];
    private V3 spiderPrevUpperPos;
    private V3 spiderPrevFwd = new(0f, 0f, 1f);
    private bool spiderHasPrevFrame;
    private float spiderIdleSince = -10f;
    private float spiderSimClock;
    private int spiderNextGroup;
    private float spiderLastGroupAt = -10f;

    private void ResetSpiderFootLocker()
    {
        spiderFootInit = false;
        spiderHasPrevFrame = false;
        spiderIdleSince = -10f;
        spiderSimClock = 0f;
        spiderNextGroup = 0;
        spiderLastGroupAt = -10f;
        for (int i = 0; i < 4; i++)
        {
            spiderPlantedPos[i] = default;
            spiderLimbStepping[i] = false;
            spiderStepT[i] = 0f;
            spiderStepStart[i] = default;
            spiderStepTarget[i] = default;
            spiderStepDur[i] = 0.16f;
            spiderStepStartAt[i] = -10f;
            spiderLastStepEndAt[i] = -10f;
            spiderStepLiftMax[i] = 0f;
        }
    }

    private void UpdateSpiderFootLockerFlat(
        V3 upperPos, V3 legPos, float frontYaw, float legYaw, float surfY, float rigSc, float dt,
        out V3 worldFL, out V3 worldFR, out V3 worldBL, out V3 worldBR)
    {
        float clampedDt = Math.Clamp(dt, 0.001f, 0.08f);
        spiderSimClock += clampedDt;
        V3 fFront = ForwardFromYaw(frontYaw);
        V3 rFront = new(fFront.z, 0f, -fFront.x);
        V3 fBack = ForwardFromYaw(legYaw);
        V3 rBack = new(fBack.z, 0f, -fBack.x);

        V3 bodyVel = default;
        float yawRateDeg = 0f;
        if (spiderHasPrevFrame)
        {
            float dx = upperPos.x - spiderPrevUpperPos.x;
            float dz = upperPos.z - spiderPrevUpperPos.z;
            bodyVel = new V3(dx / clampedDt, 0f, dz / clampedDt);
            float prevYaw = YawDegFrom(spiderPrevFwd);
            yawRateDeg = DeltaAngleDeg(prevYaw, frontYaw) / clampedDt;
        }
        spiderPrevUpperPos = upperPos;
        spiderPrevFwd = fFront;
        spiderHasPrevFrame = true;

        float speed = (float)Math.Sqrt(bodyVel.x * bodyVel.x + bodyVel.z * bodyVel.z);
        float fwdSpeed = bodyVel.x * fFront.x + bodyVel.z * fFront.z;
        float latSpeed = bodyVel.x * rFront.x + bodyVel.z * rFront.z;
        float absLat = Math.Abs(latSpeed);
        float absFwd = Math.Abs(fwdSpeed);
        float crabBlend = speed > 0.35f * rigSc
            ? Math.Clamp((absLat - absFwd * 0.45f) / Math.Max(0.4f, speed * 0.55f), 0f, 1f)
            : 0f;
        float fwdMove01 = Math.Clamp(fwdSpeed / Math.Max(0.5f, 5.5f * rigSc), 0f, 1f);
        float latSpreadF = (0.44f + 0.04f * crabBlend) * rigSc;
        float latSpreadB = (0.44f + 0.05f * crabBlend) * rigSc;
        float backRestFwd = LerpFloat(LerpFloat(-0.18f, 0.04f, fwdMove01), -0.08f, crabBlend) * rigSc;
        float yawLead = Math.Clamp(yawRateDeg * 0.0035f, -0.18f, 0.18f) * rigSc;
        float leadFactor = LerpFloat(0.14f, 0.17f, crabBlend);
        float maxFrontLead = LerpFloat(0.32f, 0.36f, crabBlend) * rigSc;
        float maxBackLead = LerpFloat(0.28f, 0.34f, crabBlend) * rigSc;
        float frontLeadX = Math.Clamp(bodyVel.x * leadFactor, -maxFrontLead, maxFrontLead);
        float frontLeadZ = Math.Clamp(bodyVel.z * leadFactor, -maxFrontLead, maxFrontLead);
        float backLeadX = Math.Clamp(bodyVel.x * leadFactor, -maxBackLead, maxBackLead);
        float backLeadZ = Math.Clamp(bodyVel.z * leadFactor, -maxBackLead, maxBackLead);
        float footY = surfY + 0.04f * rigSc;

        V3[] ideal =
        {
            new(upperPos.x - rFront.x * latSpreadF + fFront.x * 0.44f * rigSc + frontLeadX + rFront.x * yawLead, footY, upperPos.z - rFront.z * latSpreadF + fFront.z * 0.44f * rigSc + frontLeadZ + rFront.z * yawLead),
            new(upperPos.x + rFront.x * latSpreadF + fFront.x * 0.44f * rigSc + frontLeadX + rFront.x * yawLead, footY, upperPos.z + rFront.z * latSpreadF + fFront.z * 0.44f * rigSc + frontLeadZ + rFront.z * yawLead),
            new(legPos.x   - rBack.x  * latSpreadB + fBack.x  * backRestFwd + backLeadX  - rBack.x  * yawLead, footY, legPos.z   - rBack.z  * latSpreadB + fBack.z  * backRestFwd + backLeadZ  - rBack.z  * yawLead),
            new(legPos.x   + rBack.x  * latSpreadB + fBack.x  * backRestFwd + backLeadX  - rBack.x  * yawLead, footY, legPos.z   + rBack.z  * latSpreadB + fBack.z  * backRestFwd + backLeadZ  - rBack.z  * yawLead)
        };
        V3[] anchors = { upperPos, upperPos, legPos, legPos };
        V3[] outDirs = { new(-rFront.x, 0f, -rFront.z), rFront, new(-rBack.x, 0f, -rBack.z), rBack };

        if (!spiderFootInit)
        {
            spiderFootInit = true;
            for (int i = 0; i < 4; i++)
            {
                spiderPlantedPos[i] = ideal[i];
                spiderLimbStepping[i] = false;
                spiderStepT[i] = 0f;
                spiderStepStartAt[i] = -10f;
                spiderLastStepEndAt[i] = -10f;
            }
        }

        bool isStationary = speed < 0.16f * rigSc && Math.Abs(yawRateDeg) < 10f;
        if (isStationary)
        {
            if (spiderIdleSince < 0f) spiderIdleSince = spiderSimClock;
        }
        else
        {
            spiderIdleSince = -10f;
        }
        bool settleMode = isStationary && spiderIdleSince >= 0f && (spiderSimClock - spiderIdleSince) >= 0.07f;

        float spWalkNorm = Math.Clamp(speed / Math.Max(0.5f, 4.4f * rigSc), 0f, 1f);
        float spSprintNorm = Math.Clamp((speed - 4.4f * rigSc) / Math.Max(0.5f, 4.8f * rigSc), 0f, 1f);
        float stepDur = spSprintNorm > 0f
            ? LerpFloat(0.175f, 0.095f, spSprintNorm)
            : LerpFloat(0.22f, 0.175f, spWalkNorm);
        float diagDelay = stepDur * 0.26f;
        float groupPause = spSprintNorm > 0f
            ? LerpFloat(0.022f, 0.004f, spSprintNorm)
            : LerpFloat(0.045f, 0.022f, spWalkNorm);
        if (crabBlend > 0.01f)
        {
            stepDur *= LerpFloat(1f, 0.84f, crabBlend);
            groupPause *= LerpFloat(1f, 0.55f, crabBlend);
        }
        float stepTrackRate = LerpFloat(20f, 30f, spSprintNorm);
        V3[] outPos = new V3[4];
        float hardLeashFront = 0.90f * rigSc;
        float hardLeashRear = 0.76f * rigSc;
        float followSpeed = speed > 3.2f * rigSc ? (speed - 3.2f * rigSc) * 0.45f : 0f;
        float dirPlanarX = speed > 0.001f ? bodyVel.x / speed : 0f;
        float dirPlanarZ = speed > 0.001f ? bodyVel.z / speed : 0f;
        static float DistFlat(V3 a, V3 b)
        {
            float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        for (int i = 0; i < 4; i++)
        {
            // Teleport-only recovery snap
            if (DistFlat(anchors[i], spiderPlantedPos[i]) > 1.35f * rigSc)
            {
                spiderPlantedPos[i] = ideal[i];
                spiderLimbStepping[i] = false;
                spiderStepT[i] = 0f;
            }
            // Smooth planted follow-through during fast sprinting (prevents drag without emergency spam)
            if (followSpeed > 0f && (!spiderLimbStepping[i] || spiderStepT[i] < 0f))
            {
                float adv = followSpeed * clampedDt;
                spiderPlantedPos[i] = new V3(spiderPlantedPos[i].x + dirPlanarX * adv, footY, spiderPlantedPos[i].z + dirPlanarZ * adv);
            }
            if (spiderLimbStepping[i])
            {
                float alpha = 1f - (float)Math.Exp(-stepTrackRate * clampedDt);
                if (spiderStepT[i] < 0f)
                {
                    // Metachronal front-to-rear delay before lifting the rear diagonal limb
                    spiderStepT[i] += clampedDt / Math.Max(0.085f, spiderStepDur[i]);
                    spiderStepStart[i] = spiderPlantedPos[i];
                    spiderStepTarget[i] = new V3(
                        LerpFloat(spiderStepTarget[i].x, ideal[i].x, alpha),
                        LerpFloat(spiderStepTarget[i].y, ideal[i].y, alpha),
                        LerpFloat(spiderStepTarget[i].z, ideal[i].z, alpha));
                    outPos[i] = spiderPlantedPos[i];
                }
                else
                {
                    spiderStepTarget[i] = new V3(
                        LerpFloat(spiderStepTarget[i].x, ideal[i].x, alpha),
                        LerpFloat(spiderStepTarget[i].y, ideal[i].y, alpha),
                        LerpFloat(spiderStepTarget[i].z, ideal[i].z, alpha));
                    spiderStepT[i] += clampedDt / Math.Max(0.085f, spiderStepDur[i]);
                    if (spiderStepT[i] >= 1f)
                    {
                        spiderPlantedPos[i] = spiderStepTarget[i];
                        spiderLimbStepping[i] = false;
                        spiderStepT[i] = 0f;
                        spiderLastStepEndAt[i] = spiderSimClock;
                        outPos[i] = spiderPlantedPos[i];
                    }
                    else
                    {
                        float t = Math.Clamp(spiderStepT[i], 0f, 1f);
                        float u = t * t * (3f - 2f * t);
                        float tPeak = (float)Math.Pow(t, 0.78);
                        float arc = (float)Math.Pow(Math.Sin(tPeak * Math.PI), 0.75);
                        float splay = (float)Math.Sin(t * Math.PI) * (0.075f * rigSc);
                        float scisAmt = crabBlend > 0.1f ? (float)Math.Sin(t * Math.PI) * (0.04f * crabBlend * rigSc) : 0f;
                        float scisX = (i < 2 ? fFront.x : -fBack.x) * scisAmt;
                        float scisZ = (i < 2 ? fFront.z : -fBack.z) * scisAmt;
                        outPos[i] = new V3(
                            LerpFloat(spiderStepStart[i].x, spiderStepTarget[i].x, u) + outDirs[i].x * splay + scisX,
                            LerpFloat(spiderStepStart[i].y, spiderStepTarget[i].y, u) + arc * spiderStepLiftMax[i],
                            LerpFloat(spiderStepStart[i].z, spiderStepTarget[i].z, u) + outDirs[i].z * splay + scisZ);
                    }
                }
            }
            else
            {
                outPos[i] = spiderPlantedPos[i];
            }
            // Prevent rear feet (planted or stepping) from trailing straight behind the hips during forward walk/sprint
            if (i >= 2)
            {
                float bDist = (anchors[i].x - outPos[i].x) * fFront.x + (anchors[i].z - outPos[i].z) * fFront.z;
                float maxBehind = (spiderLimbStepping[i] && spiderStepT[i] >= 0f ? 0.34f : 0.32f) * rigSc;
                if (bDist > maxBehind)
                {
                    float pull = bDist - maxBehind;
                    outPos[i] = new V3(outPos[i].x + fFront.x * pull, outPos[i].y, outPos[i].z + fFront.z * pull);
                }
            }
            // Hard foot leash keeps both planted and stepping limbs within reach during speed bursts
            float hardLeash = i < 2 ? hardLeashFront : hardLeashRear;
            float dxL = outPos[i].x - anchors[i].x;
            float dyL = outPos[i].y - anchors[i].y;
            float dzL = outPos[i].z - anchors[i].z;
            float dL = (float)Math.Sqrt(dxL * dxL + dyL * dyL + dzL * dzL);
            if (dL > hardLeash && dL > 1e-4f)
            {
                if ((!spiderLimbStepping[i] || spiderStepT[i] < 0f) && Math.Abs(footY - anchors[i].y) < hardLeash)
                {
                    float dyF = footY - anchors[i].y;
                    float maxHoriz = (float)Math.Sqrt(Math.Max(0f, hardLeash * hardLeash - dyF * dyF));
                    float dH = (float)Math.Sqrt(dxL * dxL + dzL * dzL);
                    if (dH > maxHoriz && dH > 1e-4f)
                    {
                        float scH = maxHoriz / dH;
                        outPos[i] = new V3(anchors[i].x + dxL * scH, footY, anchors[i].z + dzL * scH);
                    }
                    else
                    {
                        outPos[i] = new V3(outPos[i].x, footY, outPos[i].z);
                    }
                }
                else
                {
                    float scL = hardLeash / dL;
                    outPos[i] = new V3(anchors[i].x + dxL * scL, anchors[i].y + dyL * scL, anchors[i].z + dzL * scL);
                }
            }
        }

        // Trigger alternating diagonal pairs: Group 0 = (FL=0, BR=3), Group 1 = (FR=1, BL=2)
        int prefG = spiderNextGroup;
        int otherG = 1 - prefG;
        int oF = otherG;
        int oB = 3 - otherG;
        bool allIdle = !spiderLimbStepping[0] && !spiderLimbStepping[1] && !spiderLimbStepping[2] && !spiderLimbStepping[3];
        bool canStartGroup = settleMode
            ? allIdle
            : (!spiderLimbStepping[oF] && (!spiderLimbStepping[oB] || spiderStepT[oB] >= 0.85f) && (spiderSimClock - spiderLastGroupAt) >= groupPause);

        if (canStartGroup)
        {
            float thresh = settleMode ? (0.065f * rigSc) : (0.24f * rigSc);
            float[] errs =
            {
                DistFlat(spiderPlantedPos[0], ideal[0]),
                DistFlat(spiderPlantedPos[1], ideal[1]),
                DistFlat(spiderPlantedPos[2], ideal[2]),
                DistFlat(spiderPlantedPos[3], ideal[3])
            };
            float bDist2 = (anchors[2].x - spiderPlantedPos[2].x) * fFront.x + (anchors[2].z - spiderPlantedPos[2].z) * fFront.z;
            float bDist3 = (anchors[3].x - spiderPlantedPos[3].x) * fFront.x + (anchors[3].z - spiderPlantedPos[3].z) * fFront.z;
            bool needG0 = errs[0] >= thresh || errs[3] >= thresh || bDist3 > 0.28f * rigSc;
            bool needG1 = errs[1] >= thresh || errs[2] >= thresh || bDist2 > 0.28f * rigSc;
            bool prefNeeds = prefG == 0 ? needG0 : needG1;
            bool otherNeeds = otherG == 0 ? needG0 : needG1;
            bool prefIdle = !spiderLimbStepping[prefG] && !spiderLimbStepping[3 - prefG];
            bool otherIdle = !spiderLimbStepping[oF] && !spiderLimbStepping[oB];

            int chosenG = -1;
            if (prefNeeds && prefIdle) chosenG = prefG;
            else if (otherNeeds && otherIdle && allIdle) chosenG = otherG;

            if (chosenG >= 0)
            {
                int fIdx = chosenG;
                int bIdx = 3 - chosenG;
                float dur = settleMode ? 0.19f : stepDur;
                bool stepF = !settleMode || errs[fIdx] >= thresh;
                bool stepB = !settleMode || errs[bIdx] >= thresh;
                float liftMin = LerpFloat(0.14f, 0.11f, crabBlend);
                float liftMax = LerpFloat(0.24f, 0.19f, crabBlend);
                if (stepF)
                {
                    float distF = DistFlat(spiderPlantedPos[fIdx], ideal[fIdx]);
                    spiderLimbStepping[fIdx] = true;
                    spiderStepT[fIdx] = 0f;
                    spiderStepStart[fIdx] = outPos[fIdx];
                    spiderStepTarget[fIdx] = ideal[fIdx];
                    spiderStepDur[fIdx] = dur;
                    spiderStepStartAt[fIdx] = spiderSimClock;
                    spiderStepLiftMax[fIdx] = Math.Clamp(liftMin + distF * 0.30f, liftMin, liftMax) * rigSc;
                }
                if (stepB)
                {
                    float distB = DistFlat(spiderPlantedPos[bIdx], ideal[bIdx]);
                    spiderLimbStepping[bIdx] = true;
                    spiderStepT[bIdx] = stepF ? -(diagDelay / dur) : 0f;
                    spiderStepStart[bIdx] = outPos[bIdx];
                    spiderStepTarget[bIdx] = ideal[bIdx];
                    spiderStepDur[bIdx] = dur;
                    spiderStepStartAt[bIdx] = spiderSimClock;
                    spiderStepLiftMax[bIdx] = Math.Clamp(liftMin + distB * 0.30f, liftMin, liftMax) * rigSc;
                }
                spiderNextGroup = 1 - chosenG;
                spiderLastGroupAt = spiderSimClock;
            }
        }

        worldFL = outPos[0];
        worldFR = outPos[1];
        worldBL = outPos[2];
        worldBR = outPos[3];
    }
    private bool headTotemInit;
    private V3 headTotemPrevPos;
    private float headTotemPrevYaw;
    private float headTotemSmoothedYaw;
    private V3 headTotemVel;
    private float headTotemTurnRate;
    private enum PuppetHoldKind { None, Body, UpperLeftHand, UpperRightHand, LowerLeftFoot, LowerRightFoot, Head }

    private sealed class LinkedBipedalPuppet
    {
        public bool Initialized;
        public bool IsSolo;
        public V3 RootPos;
        public Q4 RootRot = RigMath.Identity;
        public Q4 HeadRot = RigMath.Identity;
        public V3 TopLPos = new(-0.26f, -0.58f, 0.04f);
        public Q4 TopLRot = RigMath.Identity;
        public V3 TopRPos = new(0.26f, -0.58f, 0.04f);
        public Q4 TopRRot = RigMath.Identity;
        public V3 LegLPos = new(-0.16f, 0.74f, 0.04f);
        public Q4 LegLRot = RigMath.Identity;
        public V3 LegRPos = new(0.16f, 0.74f, 0.04f);
        public Q4 LegRRot = RigMath.Identity;
        public V3 Velocity;
        public V3 AngVel;
        public bool PhysicsActive;
        public bool Settled;
    }

    private sealed class PuppetHandHold
    {
        public PuppetHoldKind Kind = PuppetHoldKind.None;
        public int PuppetIdx = -1;
        public V3 LocalPosOffset;
        public Q4 LocalRotOffset = RigMath.Identity;
        public V3 PrevPos;
        public V3 SmoothedVel;
        public bool HasPrev;
    }

    private sealed class PuppetGrabberState
    {
        public readonly PuppetHandHold Left = new();
        public readonly PuppetHandHold Right = new();
        public bool TwoHandBodyActive;
        public int TwoHandPuppetIdx = -1;
        public V3 TwoHandInitSpan;
        public V3 TwoHandInitMidOffset;
        public Q4 TwoHandInitRot = RigMath.Identity;
    }

    private readonly List<LinkedBipedalPuppet> bipedalPuppets = new();
    private readonly Dictionary<int, PuppetGrabberState> puppetGrabbers = new();
    private int lastPuppetPoseResetSeq = -1;
    private double lastUpdateClock = double.NaN;
    private readonly List<V3> spineTrail = new(SpineCap);
    private readonly Dictionary<int, BotFormationPose> slotPoses = new();

    public static bool IsFormationMode(int mode) =>
        (mode >= 14 && mode <= 29) ||
        (mode >= 48 && mode <= 52) ||
        (mode >= 56 && mode <= 65) ||
        (mode >= 71 && mode <= 76) ||
        (mode >= 78 && mode <= 93) ||
        mode == 120 ||
        mode == 123 ||
        mode == 124 ||
        (mode >= 125 && mode <= 137);

    public void Reset()
    {
        lastMode = -1;
        initialized = false;
        spineTrail.Clear();
        slotPoses.Clear();
        phase = 0f;
        movePhase = 0f;
        moveBlend = 0f;
        orbitAngle = 0f;
        wheelAngle = 0f;
        heliRotorAngle = 0f;
        treadProgress = 0f;
        dominoTime = 0f;
        lastCatapultSeq = 0;
        catapultLaunchTimer = 0f;
        aiBipedalHasGoal = false;
        aiBipedalNextPickAt = -100.0;
        aiBipedalTalkPhase = 0f;
        aiBipedalSeed = 0;
        userLegsInit = false;
        userLegsPrevPos = default;
        userLegsPrevYaw = 0f;
        userLegsSmoothedYaw = 0f;
        userLegsVel = default;
        userLegsStepPhase = 0f;
        userLegsAmp = 0f;
        userLegsAirBlend = 0f;
        userLegsDancePhase = 0f;
        headTotemInit = false;
        headTotemPrevPos = default;
        headTotemPrevYaw = 0f;
        headTotemSmoothedYaw = 0f;
        headTotemVel = default;
        headTotemTurnRate = 0f;
        bipedalPuppets.Clear();
        puppetGrabbers.Clear();
        lastPuppetPoseResetSeq = -1;
        lastUpdateClock = double.NaN;
        rootPitch = 0f;
        rootRoll = 0f;
        ResetCombatRagdollState();
    }

    public bool TryGetPose(int slot, out BotFormationPose pose) => slotPoses.TryGetValue(slot, out pose);

    public void Update(
        IReadOnlyList<Bot> bots,
        BotState s,
        V3 fallbackAnchorPos,
        V3 fallbackAnchorFwd,
        double now,
        float dt,
        bool requireJoined = true)
    {
        slotPoses.Clear();
        if (s == null || bots == null || bots.Count == 0 || !IsFormationMode(s.mode) || s.copyMovement || s.freezeBots || s.grab != 0)
        {
            if (s == null || !IsFormationMode(s.mode))
            {
                initialized = false;
                lastMode = -1;
                lastUpdateClock = double.NaN;
            }
            return;
        }

        if (!double.IsNaN(lastUpdateClock))
        {
            double clockDelta = now - lastUpdateClock;
            if (clockDelta <= 1e-6 && clockDelta > -1.0)
                dt = 0f;
            else if (clockDelta > 1e-6 && clockDelta < 0.25)
                dt = Math.Min(dt, (float)clockDelta);
        }
        lastUpdateClock = now;

        if (s.mode != lastMode)
        {
            lastMode = s.mode;
            initialized = false;
            spineTrail.Clear();
            phase = 0f;
            movePhase = 0f;
            moveBlend = 0f;
            dominoTime = 0f;
            heliRotorAngle = 0f;
            aiBipedalHasGoal = false;
            aiBipedalNextPickAt = -100.0;
            aiBipedalTalkPhase = 0f;
            userLegsInit = false;
            userLegsPrevPos = default;
            userLegsPrevYaw = 0f;
            userLegsSmoothedYaw = 0f;
            userLegsVel = default;
            userLegsStepPhase = 0f;
            ResetCombatRagdollState();
            userLegsAmp = 0f;
            userLegsAirBlend = 0f;
            userLegsDancePhase = 0f;
            hasSpiderLegYaw = false;
            spiderTurnStepPhase = 0f;
            ResetSpiderFootLocker();
            headTotemInit = false;
            headTotemPrevPos = default;
            headTotemPrevYaw = 0f;
            headTotemSmoothedYaw = 0f;
            headTotemVel = default;
            headTotemTurnRate = 0f;
            bipedalPuppets.Clear();
            puppetGrabbers.Clear();
            lastPuppetPoseResetSeq = -1;
        lastUpdateClock = double.NaN;
            rootPitch = 0f;
            rootRoll = 0f;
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

            if (eff.slotTargets != null && b.Slot >= 0 && b.Slot < eff.slotTargets.Length)
            {
                var st = eff.slotTargets[b.Slot];
                if (!(st.x == 0f && st.y == 0f && st.z == 0f) && float.IsFinite(st.x))
                    continue;
            }
            active.Add(b);
        }

        if (active.Count == 0) return;

        float stepDt = Math.Clamp(dt, 0.001f, 0.08f);
        if (s.walkSimState != 14)
        {
            hasSpiderLegYaw = false;
            spiderTurnStepPhase = 0f;
            ResetSpiderFootLocker();
        }

        bool useLobbyTarget = s.targetActor > 0 || !string.IsNullOrEmpty(s.targetName) || s.targetAuto;
        bool useLocalLivePose = s.poseValid &&
            s.localActorNr > 0 &&
            s.targetActor == s.localActorNr &&
            (Math.Abs(s.bodyPos.x) > 0.001f || Math.Abs(s.bodyPos.y) > 0.001f || Math.Abs(s.bodyPos.z) > 0.001f);
        V3 anchorPos = fallbackAnchorPos;
        V3 anchorFwd = fallbackAnchorFwd;
        if (useLocalLivePose)
        {
            anchorPos = s.bodyPos;
            anchorFwd = s.forward;
        }
        else if (useLobbyTarget && LobbyTracker.TryResolveTarget(s.targetActor, s.targetName, s.targetAuto, now, 0f, out var tPose, out _))
        {
            anchorPos = tPose.BodyPos;
            anchorFwd = tPose.Forward;
        }
        anchorFwd = NormFlat(anchorFwd);

        float surfaceY = ResolveSurfaceY(s, active, anchorPos);
        float airY = anchorPos.y + 2.8f;

        bool joyOnly = s.formationControlMode == 1;
        float mx = joyOnly && Math.Abs(s.joyMoveX) > 0.12f ? Math.Clamp(s.joyMoveX, -1f, 1f) : 0f;
        float my = joyOnly && Math.Abs(s.joyMoveY) > 0.12f ? Math.Clamp(s.joyMoveY, -1f, 1f) : 0f;
        float mud = joyOnly && Math.Abs(s.joyUpDown) > 0.12f ? Math.Clamp(s.joyUpDown, -1f, 1f) : 0f;
        float turnX = joyOnly && Math.Abs(s.joyTurnX) > 0.12f ? Math.Clamp(s.joyTurnX, -1f, 1f) : 0f;
        bool hasJoyMove = joyOnly && (mx * mx + my * my) > 0.01f;
        bool hasJoy = joyOnly && (hasJoyMove || Math.Abs(mud) > 0.01f || Math.Abs(turnX) > 0.01f);

        double joyYawRad = s.joyYawDeg * Math.PI / 180.0;
        V3 jFwd = new((float)Math.Sin(joyYawRad), 0f, (float)Math.Cos(joyYawRad));
        V3 jRight = new(jFwd.z, 0f, -jFwd.x);
        V3 joyDir = new(jRight.x * mx + jFwd.x * my, 0f, jRight.z * mx + jFwd.z * my);
        float joyMag = (float)Math.Sqrt(joyDir.x * joyDir.x + joyDir.z * joyDir.z);
        V3 joyUnit = joyMag > 0.01f ? new V3(joyDir.x / joyMag, 0f, joyDir.z / joyMag) : jFwd;

        int k = active.Count;
        float walkSpd = Math.Max(2.2f, s.walkSpeed);
        float orbitSpd = Math.Max(1.0f, s.orbitSpeed);
        float orbitR = Math.Max(1.8f, s.radius);

        float flatFloorY = surfaceY + 0.20f;
        float standFloorY = surfaceY + 0.56f;

        switch (s.mode)
        {
            case 14:
                UpdateCentipede(s, active, anchorPos, anchorFwd, flatFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 15:
                UpdateHelicopter(active, anchorPos, airY, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 16:
                UpdateSkyDragon(active, anchorPos, airY, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 17:
                UpdateGiantMech(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 18:
                UpdateFighterJet(active, anchorPos, airY + 0.6f, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, Math.Max(2.8f, orbitR), now, stepDt);
                break;
            case 19:
                UpdateRollingWheel(s, active, anchorPos, anchorFwd, surfaceY, flatFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 20:
                UpdateSpiderScorpion(s, active, anchorPos, anchorFwd, surfaceY, surfaceY + 0.26f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 21:
                UpdateTankTreads(s, active, anchorPos, anchorFwd, surfaceY, flatFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 22:
                UpdateSpinningUfo(active, anchorPos, airY + 0.4f, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 23:
                UpdateInchworm(s, active, anchorPos, anchorFwd, flatFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 24:
                UpdateHumanPyramid(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 25:
                UpdateConveyorBelt(s, active, anchorPos, anchorFwd, surfaceY + 0.20f, 0f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 26:
                UpdateTornadoVortex(active, anchorPos, surfaceY + 0.28f, 0f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, orbitSpd, orbitR, stepDt);
                break;
            case 27:
                UpdateDominoChain(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 28:
                UpdateStadiumWave(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 29:
                UpdateBoxingSpar(s, active, anchorPos, surfaceY, standFloorY, orbitSpd, orbitR, stepDt);
                break;
            case 48:
                UpdatePirateShip(s, active, anchorPos, anchorFwd, surfaceY, surfaceY + 0.24f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 49:
                UpdateGorillaTrain(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 50:
                UpdateCobraHydra(s, active, anchorPos, anchorFwd, surfaceY, flatFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 51:
                UpdateMonsterTruck(s, active, anchorPos, anchorFwd, surfaceY, surfaceY + 0.36f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 52:
                UpdateFerrisWheel(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, stepDt);
                break;
            case 56:
                UpdateRocketShip(active, anchorPos, airY + 0.8f, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 57:
                UpdateHotAirBalloon(active, anchorPos, airY + 1.0f, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 58:
                UpdateSubmarine(active, anchorPos, airY + 0.2f, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 59:
                UpdateSpeedboat(s, active, anchorPos, anchorFwd, surfaceY, surfaceY + 0.28f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 60:
                UpdateGiantTarantula(s, active, anchorPos, anchorFwd, surfaceY, surfaceY + 0.34f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 61:
                UpdateGiantTRex(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 62:
                UpdatePartyBus(s, active, anchorPos, anchorFwd, surfaceY, surfaceY + 0.32f, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 63:
                UpdateGiantWindmill(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 64:
                UpdateMagicCarpet(active, anchorPos, airY, surfaceY + 0.35f, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 65:
                UpdateBoxingGodzilla(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt);
                break;
            case 71:
                UpdateRideableMechSuit(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, now, stepDt);
                break;
            case 72:
                UpdateSkyBridgeStairs(s, active, anchorPos, anchorFwd, flatFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, mud, walkSpd, stepDt);
                break;
            case 73:
                UpdateUfoTractorBeam(active, anchorPos, airY, standFloorY, joyOnly, joyUnit, joyMag, mx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, stepDt);
                break;
            case 74:
                UpdateCatapultTrebuchet(s, active, anchorPos, anchorFwd, surfaceY, standFloorY, joyOnly, joyUnit, joyMag, mud, hasJoyMove, walkSpd, stepDt);
                break;
            case 75:
                UpdateGiantAnalogClock(s, active, anchorPos, anchorFwd, standFloorY, orbitSpd, orbitR, turnX, now);
                break;
            case 76:
                UpdateCustomFormation(s, active, anchorPos, anchorFwd, surfaceY, standFloorY);
                break;
            case 78:
                UpdateBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, aiMode: false, turnX: turnX);
                break;
            case 79:
                UpdateBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly: false, joyUnit, joyMag: 0f, hasJoy: false, walkSpd, now, stepDt, aiMode: true, turnX: 0f);
                break;
            case 80:
                UpdateGiantSlenderman(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 81:
                UpdateCentaur(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 82:
                UpdateBipedalEmoteDancer(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 83:
                UpdateBipedalMirrorClone(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 84:
                UpdateBipedalTagEvader(s, active, anchorPos, anchorFwd, surfaceY, walkSpd, now, stepDt);
                break;
            case 85:
                UpdateScaledBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 86:
                UpdateRideableKingKong(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 87:
                UpdateFlyingWingJetpack(s, active, anchorPos, anchorFwd, now);
                break;
            case 88:
                UpdateScaledSpiderHydra(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 89:
                UpdateMonkeThroneChariot(s, active, anchorPos, anchorFwd, standFloorY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 90:
                UpdateBotTrampolinePad(s, active, anchorPos, anchorFwd, surfaceY, now);
                break;
            case 91:
                UpdateBipedalFightClub(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 92:
                UpdateBipedalSquadSync(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, walkSpd, now, stepDt, turnX: turnX);
                break;
            case 93:
                UpdateGrabbableLinkedBipedal(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoyMove, mud, turnX, walkSpd, now, stepDt);
                break;
            case 120:
                UpdateMenuUserLegs(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 123:
                UpdateHeadStackTotem(s, active, anchorPos, anchorFwd, now, stepDt);
                break;
            case 124:
                UpdateLeggedPuppetPair(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                if (s.puppetMech) ApplyPuppetSixBotMechAddition(s, active, surfaceY, EffectiveRigScale(s), now, stepDt);
                if (s.leggedPunchable) ApplyOptionalPuppetPunchRagdoll(s, active, surfaceY, EffectiveRigScale(s), now, stepDt);
                break;
            case 125:
                UpdateLeggedPunchableRagdoll(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 126:
                UpdateLeggedPunchBeatdown(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 127:
                UpdateBotCannon(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 128:
                UpdateBotGatlingGun(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 129:
                UpdateBotFling(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 130:
                UpdateTallSpider(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 131:
                UpdateFullbox(s, active, anchorPos, anchorFwd, surfaceY, now);
                break;
            case 132:
                UpdateMonkeyGun(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 133:
                UpdateEagle(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 134:
                UpdateOrbitWave(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
            case 135:
                UpdateLineUp(s, active, anchorPos, anchorFwd, surfaceY, now);
                break;
            case 136:
                UpdateCircle(s, active, anchorPos, anchorFwd, surfaceY, now);
                break;
            case 137:
                UpdateSixBotLeggedMech(s, active, anchorPos, anchorFwd, surfaceY, now, stepDt);
                break;
        }

        if (s.hasLegIkData)
        {
            for (int i = 0; i < active.Count; i++)
            {
                int sl = active[i].Slot;
                if (slotPoses.TryGetValue(sl, out var fp) && fp.Valid && fp.IsLowerLimbRole)
                {
                    ApplyForwardKneeIk(s, ref fp);
                    slotPoses[sl] = fp;
                }
            }
        }
    }

    private static void ApplyForwardKneeIk(BotState s, ref BotFormationPose pose)
    {
        if (pose.IsLowerLimbRole && s != null && s.hasLegIkData)
        {
            // Preserve live tracked FBT knee poles computed by ApplyFullBodyLegs
            if (s.hasFbtLegs && (s.fbtHasShKneeDirs || s.fbtHasKnees) && pose.UseForwardKneeIK && s.walkSimState != 14 && !pose.EmoteHandled)
            {
                pose.TargetBodyRot = s.legIkBodyInitRot;
                return;
            }
            bool invertKneePole = !pose.EmoteHandled && (
                (s.walkSimState == 14 && (!s.hasSpiderSurface || s.spiderSurfNormal.y < 0.70f || s.walkSimPitchDeg >= 26f)) ||
                s.walkSimState == 16);
            float sign = invertKneePole ? -1f : 1f;
            pose.UseForwardKneeIK = true;
            pose.TargetBodyRot = s.legIkBodyInitRot;
            pose.LeftElbowDir = new V3(s.legIkLeftElbowDir.x * sign, s.legIkLeftElbowDir.y * sign, s.legIkLeftElbowDir.z * sign);
            pose.RightElbowDir = new V3(s.legIkRightElbowDir.x * sign, s.legIkRightElbowDir.y * sign, s.legIkRightElbowDir.z * sign);
        }
    }

    private static void EvaluateSpiderStep(
        float phase01, float moveAmp, float strideFwd, float strideBack, float liftHeight, float latSplay,
        out float stepFwd, out float stepLift, out float stepOut)
    {
        float p = ((phase01 % 1f) + 1f) % 1f;
        float amp = Math.Clamp(moveAmp, 0f, 1f);
        if (p < 0.62f)
        {
            float u = p / 0.62f;
            stepFwd = (strideFwd + (-strideBack - strideFwd) * u) * amp;
            stepLift = 0f;
            stepOut = 0f;
        }
        else
        {
            float u = (p - 0.62f) / 0.38f;
            float sinU = (float)Math.Sin(u * Math.PI);
            stepFwd = (-strideBack + (strideFwd - (-strideBack)) * u) * amp;
            stepLift = sinU * liftHeight * amp;
            stepOut = sinU * latSplay * amp;
        }
    }

    private static V3 WorldToLocalHand(V3 bodyPos, Q4 bodyRot, V3 worldTarget, float rigSc, float maxLen = 0.94f)
    {
        if (!float.IsFinite(worldTarget.x) || !float.IsFinite(worldTarget.y) || !float.IsFinite(worldTarget.z) ||
            !float.IsFinite(bodyPos.x) || !float.IsFinite(bodyPos.y) || !float.IsFinite(bodyPos.z))
            return default;
        float invSc = rigSc > 0.01f ? 1f / rigSc : 1f;
        V3 d = new((worldTarget.x - bodyPos.x) * invSc, (worldTarget.y - bodyPos.y) * invSc, (worldTarget.z - bodyPos.z) * invSc);
        V3 loc = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(bodyRot)), d);
        float len = (float)Math.Sqrt(loc.x * loc.x + loc.y * loc.y + loc.z * loc.z);
        if (!float.IsFinite(len)) return default;
        if (len > maxLen && len > 1e-5f)
        {
            float sc = maxLen / len;
            loc = new V3(loc.x * sc, loc.y * sc, loc.z * sc);
        }
        return loc;
    }

    private float AdvanceSpiderLegYaw(float targetYaw, float dt, out float yawDelta)
    {
        if (!hasSpiderLegYaw)
        {
            hasSpiderLegYaw = true;
            spiderLegYaw = targetYaw;
            yawDelta = 0f;
            return spiderLegYaw;
        }
        float clampedDt = Math.Clamp(dt, 0.001f, 0.08f);
        spiderLegYaw = LerpAngleDeg(spiderLegYaw, targetYaw, 1f - (float)Math.Exp(-6.8 * clampedDt));
        yawDelta = DeltaAngleDeg(targetYaw, spiderLegYaw);
        if (Math.Abs(yawDelta) > 42f)
        {
            yawDelta = Math.Clamp(yawDelta, -42f, 42f);
            spiderLegYaw = targetYaw + yawDelta;
        }
        if (Math.Abs(yawDelta) > 4f)
        {
            spiderTurnStepPhase = (spiderTurnStepPhase + clampedDt * Math.Clamp(Math.Abs(yawDelta) / 22f, 0.6f, 2.2f)) % 1f;
        }
        return spiderLegYaw;
    }

    private static void ComputeSpiderUpperHands(
        V3 upperPos, Q4 upperRot, V3 fwd, V3 right, float surfY, float rigSc, float basePhase, float spAmp,
        out V3 uLPos, out Q4 uLRot, out V3 uRPos, out Q4 uRRot)
    {
        EvaluateSpiderStep(basePhase + 0.00f, spAmp, 0.22f, 0.18f, 0.18f, 0.08f, out float flFwd, out float flLift, out float flOut);
        EvaluateSpiderStep(basePhase + 0.50f, spAmp, 0.22f, 0.18f, 0.18f, 0.08f, out float frFwd, out float frLift, out float frOut);
        float flLat = (0.44f + flOut) * rigSc;
        float flReach = (0.44f + flFwd) * rigSc;
        float frLat = (0.44f + frOut) * rigSc;
        float frReach = (0.44f + frFwd) * rigSc;
        V3 worldFL = new(
            upperPos.x - right.x * flLat + fwd.x * flReach,
            surfY + (0.04f + flLift) * rigSc,
            upperPos.z - right.z * flLat + fwd.z * flReach);
        V3 worldFR = new(
            upperPos.x + right.x * frLat + fwd.x * frReach,
            surfY + (0.04f + frLift) * rigSc,
            upperPos.z + right.z * frLat + fwd.z * frReach);
        uLPos = WorldToLocalHand(upperPos, upperRot, worldFL, rigSc);
        uRPos = WorldToLocalHand(upperPos, upperRot, worldFR, rigSc);
        V3 flFinger = NormVec(new V3(fwd.x * 0.82f - right.x * 0.45f, -0.25f, fwd.z * 0.82f - right.z * 0.45f), fwd);
        V3 frFinger = NormVec(new V3(fwd.x * 0.82f + right.x * 0.45f, -0.25f, fwd.z * 0.82f + right.z * 0.45f), fwd);
        uLRot = ComputeFusedUpperHandRot(upperRot, fwd, right, isLeft: true, flFinger, new V3(0f, -1f, 0f));
        uRRot = ComputeFusedUpperHandRot(upperRot, fwd, right, isLeft: false, frFinger, new V3(0f, -1f, 0f));
    }

    private static V3 ProjectOntoPlaneNorm(V3 vec, V3 normal, V3 fallback)
    {
        float d = vec.x * normal.x + vec.y * normal.y + vec.z * normal.z;
        V3 p = new(vec.x - normal.x * d, vec.y - normal.y * d, vec.z - normal.z * d);
        if (p.x * p.x + p.y * p.y + p.z * p.z > 0.0004f)
            return NormVec(p, fallback);
        float df = fallback.x * normal.x + fallback.y * normal.y + fallback.z * normal.z;
        V3 pf = new(fallback.x - normal.x * df, fallback.y - normal.y * df, fallback.z - normal.z * df);
        if (pf.x * pf.x + pf.y * pf.y + pf.z * pf.z > 0.0004f)
            return NormVec(pf, new V3(0f, 0f, 1f));
        return Math.Abs(normal.y) < 0.85f ? new V3(0f, 1f, 0f) : new V3(0f, 0f, 1f);
    }

    private static void ApplySpiderSurfaceUpper(
        V3 upperPos, Q4 upperRot, V3 fwd, V3 right,
        V3 worldFL, V3 normFL, V3 worldFR, V3 normFR, float rigSc,
        out V3 uLPos, out Q4 uLRot, out V3 uRPos, out Q4 uRRot)
    {
        Q4 normUpper = RigMath.Normalize(upperRot);
        uLPos = WorldToLocalHand(upperPos, normUpper, worldFL, rigSc);
        uRPos = WorldToLocalHand(upperPos, normUpper, worldFR, rigSc);
        V3 nL = NormVec(normFL, new V3(0f, 1f, 0f));
        V3 nR = NormVec(normFR, new V3(0f, 1f, 0f));
        // Under +76 deg face-down pitch on any surface (floor/wall/ceiling), local +X is right and local +Y is surface-forward.
        V3 uRight = NormVec(RigMath.Rotate(normUpper, new V3(1f, 0f, 0f)), right);
        V3 uFwdRaw = RigMath.Rotate(normUpper, new V3(0f, 1f, 0f));
        V3 uFwdL = ProjectOntoPlaneNorm(uFwdRaw, nL, fwd);
        V3 uFwdR = ProjectOntoPlaneNorm(uFwdRaw, nR, fwd);
        V3 uRightL = ProjectOntoPlaneNorm(uRight, nL, right);
        V3 uRightR = ProjectOntoPlaneNorm(uRight, nR, right);
        V3 fL = ProjectOntoPlaneNorm(new V3(uFwdL.x * 0.82f - uRightL.x * 0.45f, uFwdL.y * 0.82f - uRightL.y * 0.45f, uFwdL.z * 0.82f - uRightL.z * 0.45f), nL, uFwdL);
        V3 fR = ProjectOntoPlaneNorm(new V3(uFwdR.x * 0.82f + uRightR.x * 0.45f, uFwdR.y * 0.82f + uRightR.y * 0.45f, uFwdR.z * 0.82f + uRightR.z * 0.45f), nR, uFwdR);
        fL = NormVec(new V3(fL.x - nL.x * 0.20f, fL.y - nL.y * 0.20f, fL.z - nL.z * 0.20f), uFwdL);
        fR = NormVec(new V3(fR.x - nR.x * 0.20f, fR.y - nR.y * 0.20f, fR.z - nR.z * 0.20f), uFwdR);
        uLRot = ComputeFusedUpperHandRot(normUpper, uFwdL, uRightL, isLeft: true, fL, new V3(-nL.x, -nL.y, -nL.z));
        uRRot = ComputeFusedUpperHandRot(normUpper, uFwdR, uRightR, isLeft: false, fR, new V3(-nR.x, -nR.y, -nR.z));
    }

    private static void ApplySpiderSurfaceLower(
        V3 upperPos, Q4 upperRot, Q4 lowerRot, V3 fwd, V3 right,
        float topGap, float fwdBias,
        V3 worldBL, V3 normBL, V3 worldBR, V3 normBR, float rigSc,
        out V3 legPos, out Q4 legRot,
        out V3 legBotLPos, out Q4 legBotLRot,
        out V3 legBotRPos, out Q4 legBotRRot)
    {
        Q4 normUpper = RigMath.Normalize(upperRot);
        legRot = RigMath.Normalize(lowerRot);
        V3 hipOff = RigMath.Rotate(normUpper, new V3(0f, -topGap, fwdBias));
        // No groundY clamp so spider can climb vertical walls and hang upside-down on ceilings!
        legPos = new V3(upperPos.x + hipOff.x, upperPos.y + hipOff.y, upperPos.z + hipOff.z);
        // Under Rz(180°), bot.rightHand (legBotRPos) is world Back-Left; bot.leftHand (legBotLPos) is world Back-Right
        legBotRPos = WorldToLocalHand(legPos, legRot, worldBL, rigSc);
        legBotLPos = WorldToLocalHand(legPos, legRot, worldBR, rigSc);
        V3 nBL = NormVec(normBL, new V3(0f, 1f, 0f));
        V3 nBR = NormVec(normBR, new V3(0f, 1f, 0f));
        // Under Rz(180°) +76 deg pitch on any surface, local -X is world surface-right and local +Y is surface-backward.
        V3 lRight = NormVec(RigMath.Rotate(legRot, new V3(-1f, 0f, 0f)), right);
        V3 lBackRaw = RigMath.Rotate(legRot, new V3(0f, 1f, 0f));
        V3 lBackBL = ProjectOntoPlaneNorm(lBackRaw, nBL, new V3(-fwd.x, -fwd.y, -fwd.z));
        V3 lBackBR = ProjectOntoPlaneNorm(lBackRaw, nBR, new V3(-fwd.x, -fwd.y, -fwd.z));
        V3 lRightBL = ProjectOntoPlaneNorm(lRight, nBL, right);
        V3 lRightBR = ProjectOntoPlaneNorm(lRight, nBR, right);
        V3 fBL = ProjectOntoPlaneNorm(new V3(lBackBL.x * 0.55f - lRightBL.x * 0.78f, lBackBL.y * 0.55f - lRightBL.y * 0.78f, lBackBL.z * 0.55f - lRightBL.z * 0.78f), nBL, lBackBL);
        V3 fBR = ProjectOntoPlaneNorm(new V3(lBackBR.x * 0.55f + lRightBR.x * 0.78f, lBackBR.y * 0.55f + lRightBR.y * 0.78f, lBackBR.z * 0.55f + lRightBR.z * 0.78f), nBR, lBackBR);
        fBL = NormVec(new V3(fBL.x - nBL.x * 0.25f, fBL.y - nBL.y * 0.25f, fBL.z - nBL.z * 0.25f), lBackBL);
        fBR = NormVec(new V3(fBR.x - nBR.x * 0.25f, fBR.y - nBR.y * 0.25f, fBR.z - nBR.z * 0.25f), lBackBR);
        legBotRRot = ComputeFusedUpperHandRot(legRot, lBackBL, lRightBL, isLeft: false, fBL, new V3(-nBL.x, -nBL.y, -nBL.z));
        legBotLRot = ComputeFusedUpperHandRot(legRot, lBackBR, lRightBR, isLeft: true, fBR, new V3(-nBR.x, -nBR.y, -nBR.z));
    }

    private static V3 Cross3(V3 a, V3 b) =>
        new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

    private static bool TryComputeKneeElbowDirLocal(
        Q4 legRot, V3 hipSocketWorld, V3 kneeWorld, V3 footWorld,
        V3 bodyFwd, V3 bodyRight, bool isLeftLeg, float rigSc, out V3 elbowDirLocal)
    {
        V3 rawRefFwd = NormVec(
            new V3(
                bodyFwd.x + (isLeftLeg ? bodyRight.x : -bodyRight.x) * 0.14f,
                bodyFwd.y + (isLeftLeg ? bodyRight.y : -bodyRight.y) * 0.14f,
                bodyFwd.z + (isLeftLeg ? bodyRight.z : -bodyRight.z) * 0.14f),
            bodyFwd);

        V3 hf = new(footWorld.x - hipSocketWorld.x, footWorld.y - hipSocketWorld.y, footWorld.z - hipSocketWorld.z);
        float hfSq = hf.x * hf.x + hf.y * hf.y + hf.z * hf.z;
        V3 worldDir = rawRefFwd;
        if (hfSq >= 0.005f)
        {
            float hfInv = 1f / (float)Math.Sqrt(hfSq);
            V3 axisDir = new(hf.x * hfInv, hf.y * hfInv, hf.z * hfInv);
            float refDotAxis = rawRefFwd.x * axisDir.x + rawRefFwd.y * axisDir.y + rawRefFwd.z * axisDir.z;
            V3 refProj = new(rawRefFwd.x - axisDir.x * refDotAxis, rawRefFwd.y - axisDir.y * refDotAxis, rawRefFwd.z - axisDir.z * refDotAxis);
            V3 refFwd = NormVec(refProj, bodyFwd);

            V3 mid = new((hipSocketWorld.x + footWorld.x) * 0.5f, (hipSocketWorld.y + footWorld.y) * 0.5f, (hipSocketWorld.z + footWorld.z) * 0.5f);
            V3 toKnee = new(kneeWorld.x - mid.x, kneeWorld.y - mid.y, kneeWorld.z - mid.z);
            float proj = toKnee.x * axisDir.x + toKnee.y * axisDir.y + toKnee.z * axisDir.z;
            V3 ortho = new(toKnee.x - axisDir.x * proj, toKnee.y - axisDir.y * proj, toKnee.z - axisDir.z * proj);
            float orthoLen = (float)Math.Sqrt(ortho.x * ortho.x + ortho.y * ortho.y + ortho.z * ortho.z);
            float w = Math.Clamp((orthoLen - 0.03f * rigSc) / (0.09f * rigSc), 0f, 1f);
            if (w <= 0.001f)
            {
                worldDir = refFwd;
            }
            else
            {
                float invO = 1f / orthoLen;
                V3 orthoDir = new(ortho.x * invO, ortho.y * invO, ortho.z * invO);
                V3 sideDir = NormVec(Cross3(axisDir, refFwd), bodyRight);
                float dotFwd = Math.Max(orthoDir.x * refFwd.x + orthoDir.y * refFwd.y + orthoDir.z * refFwd.z, 0.78f);
                float dotSide = Math.Clamp(orthoDir.x * sideDir.x + orthoDir.y * sideDir.y + orthoDir.z * sideDir.z, -0.45f, 0.45f);
                V3 clamped = NormVec(
                    new V3(refFwd.x * dotFwd + sideDir.x * dotSide, refFwd.y * dotFwd + sideDir.y * dotSide, refFwd.z * dotFwd + sideDir.z * dotSide),
                    refFwd);
                worldDir = NormVec(
                    new V3(refFwd.x + (clamped.x - refFwd.x) * w, refFwd.y + (clamped.y - refFwd.y) * w, refFwd.z + (clamped.z - refFwd.z) * w),
                    refFwd);
            }
        }

        V3 loc = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(legRot)), worldDir);
        elbowDirLocal = NormVec(loc, new V3(0f, 0f, 1f));
        return true;
    }

    private static int ComputeLiveVrHandPosition(BotState s)
    {
        if (s == null) return 0;
        if (s.hasLiveHandPos) return s.liveHandPos;
        int lT = Math.Clamp((int)Math.Round(s.vrLThumb * 9f), 0, 9);
        int lG = Math.Clamp((int)Math.Round(s.vrLGrip * 9f), 0, 9);
        int lI = Math.Clamp((int)Math.Round(s.vrLIndex * 9f), 0, 9);
        int rT = Math.Clamp((int)Math.Round(s.vrRThumb * 9f), 0, 9);
        int rG = Math.Clamp((int)Math.Round(s.vrRGrip * 9f), 0, 9);
        int rI = Math.Clamp((int)Math.Round(s.vrRIndex * 9f), 0, 9);
        return (lT * 100 + lG * 10 + lI) * 1000 + (rT * 100 + rG * 10 + rI);
    }

    private static void ApplyFullBodyLegs(
        V3 upperPos, Q4 upperRot, float rigSc, float topGap, float fwdBias, Q4 flipZ, BotState s, V3 fallbackFwd, V3 fallbackRight,
        out V3 legPos, out Q4 legRot,
        out V3 legBotLPos, out Q4 legBotLRot,
        out V3 legBotRPos, out Q4 legBotRRot,
        out bool hasKneeIk, out V3 kneeLeftElbowDir, out V3 kneeRightElbowDir,
        float surfY = float.NaN, bool hasSurfY = false)
    {
        // Keep the lower body rigidly welded to the upper body at the exact existing connection;
        // FBT height calibration only scales foot/knee tracking relative to legPos.
        upperRot = RigMath.Normalize(upperRot);
        V3 hipOff = RigMath.Rotate(upperRot, new V3(0f, -topGap, fwdBias));
        legPos = new V3(upperPos.x + hipOff.x, upperPos.y + hipOff.y, upperPos.z + hipOff.z);

        bool fbtValid = float.IsFinite(s.fbtHipPos.x) && float.IsFinite(s.fbtHipPos.y) && float.IsFinite(s.fbtHipPos.z)
            && float.IsFinite(s.fbtLFootPos.x) && float.IsFinite(s.fbtLFootPos.y) && float.IsFinite(s.fbtLFootPos.z)
            && float.IsFinite(s.fbtRFootPos.x) && float.IsFinite(s.fbtRFootPos.y) && float.IsFinite(s.fbtRFootPos.z);
        float dlx = s.fbtLFootPos.x - s.fbtHipPos.x, dly = s.fbtLFootPos.y - s.fbtHipPos.y, dlz = s.fbtLFootPos.z - s.fbtHipPos.z;
        float drx = s.fbtRFootPos.x - s.fbtHipPos.x, dry = s.fbtRFootPos.y - s.fbtHipPos.y, drz = s.fbtRFootPos.z - s.fbtHipPos.z;
        float maxReachSq = (2.5f * rigSc) * (2.5f * rigSc);
        if (!fbtValid || (dlx * dlx + dly * dly + dlz * dlz) > maxReachSq || (drx * drx + dry * dry + drz * drz) > maxReachSq)
        {
            legRot = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));
            float fallbackStandY = (hasSurfY && float.IsFinite(surfY))
                ? Math.Clamp((legPos.y - (surfY + 0.09f * rigSc)) / rigSc, 0.34f, 0.82f)
                : 0.75f;
            legBotRPos = new(0.115f, fallbackStandY, 0.02f);
            legBotLPos = new(-0.115f, fallbackStandY, 0.02f);
            legBotRRot = ComputeFusedFootRot(legRot, fallbackFwd, fallbackRight, isLeftHandBone: false, 0f);
            legBotLRot = ComputeFusedFootRot(legRot, fallbackFwd, fallbackRight, isLeftHandBone: true, 0f);
            hasKneeIk = false;
            kneeLeftElbowDir = new V3(0f, 0f, 1f);
            kneeRightElbowDir = new V3(0f, 0f, 1f);
            return;
        }

        V3 lFootTarget = new(legPos.x + dlx, legPos.y + dly, legPos.z + dlz);
        V3 rFootTarget = new(legPos.x + drx, legPos.y + dry, legPos.z + drz);
        V3 lKneeTarget = new(legPos.x + (s.fbtLKneePos.x - s.fbtHipPos.x), legPos.y + (s.fbtLKneePos.y - s.fbtHipPos.y), legPos.z + (s.fbtLKneePos.z - s.fbtHipPos.z));
        V3 rKneeTarget = new(legPos.x + (s.fbtRKneePos.x - s.fbtHipPos.x), legPos.y + (s.fbtRKneePos.y - s.fbtHipPos.y), legPos.z + (s.fbtRKneePos.z - s.fbtHipPos.z));

        if (hasSurfY && float.IsFinite(surfY))
        {
            float minFootY = surfY + 0.09f * rigSc;
            if (lFootTarget.y < minFootY)
            {
                float lift = minFootY - lFootTarget.y;
                lFootTarget = new(lFootTarget.x, minFootY, lFootTarget.z);
                lKneeTarget = new(lKneeTarget.x, lKneeTarget.y + lift, lKneeTarget.z);
            }
            if (rFootTarget.y < minFootY)
            {
                float lift = minFootY - rFootTarget.y;
                rFootTarget = new(rFootTarget.x, minFootY, rFootTarget.z);
                rKneeTarget = new(rKneeTarget.x, rKneeTarget.y + lift, rKneeTarget.z);
            }
        }

        // Lock lower torso rotation 1:1 with upperRot (identical to normal Mode 124 puppet!)
        legRot = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));

        // Under Rz(180°), bot.rightHand (legBotRPos) is world Left Foot; bot.leftHand (legBotLPos) is world Right Foot.
        legBotRPos = WorldToLocalHand(legPos, legRot, lFootTarget, rigSc, maxLen: 0.96f);
        legBotLPos = WorldToLocalHand(legPos, legRot, rFootTarget, rigSc, maxLen: 0.96f);

        V3 lUp = NormVec(s.fbtLFootUp, new V3(0f, 1f, 0f));
        V3 rUp = NormVec(s.fbtRFootUp, new V3(0f, 1f, 0f));
        V3 lFwd = ProjectOntoPlaneNorm(s.fbtLFootFwd, lUp, fallbackFwd);
        V3 rFwd = ProjectOntoPlaneNorm(s.fbtRFootFwd, rUp, fallbackFwd);
        V3 lRight = NormVec(Cross3(lUp, lFwd), fallbackRight);
        V3 rRight = NormVec(Cross3(rUp, rFwd), fallbackRight);

        legBotRRot = ComputeFusedUpperHandRot(legRot, lFwd, lRight, isLeft: false, lFwd, new V3(-lUp.x, -lUp.y, -lUp.z));
        legBotLRot = ComputeFusedUpperHandRot(legRot, rFwd, rRight, isLeft: true, rFwd, new V3(-rUp.x, -rUp.y, -rUp.z));

        hasKneeIk = false;
        V3 fwdFallbackPole = new(0f, 0f, 1f);
        V3 safeFallbackL = (s.legIkLeftElbowDir.x * s.legIkLeftElbowDir.x + s.legIkLeftElbowDir.y * s.legIkLeftElbowDir.y + s.legIkLeftElbowDir.z * s.legIkLeftElbowDir.z) > 0.001f
            ? s.legIkLeftElbowDir : fwdFallbackPole;
        V3 safeFallbackR = (s.legIkRightElbowDir.x * s.legIkRightElbowDir.x + s.legIkRightElbowDir.y * s.legIkRightElbowDir.y + s.legIkRightElbowDir.z * s.legIkRightElbowDir.z) > 0.001f
            ? s.legIkRightElbowDir : fwdFallbackPole;
        kneeLeftElbowDir = safeFallbackL;
        kneeRightElbowDir = safeFallbackR;
        if (s.fbtHasShKneeDirs)
        {
            hasKneeIk = true;
            kneeLeftElbowDir = NormVec(s.fbtShLeftElbowDir, safeFallbackL);
            kneeRightElbowDir = NormVec(s.fbtShRightElbowDir, safeFallbackR);
        }
        else if (s.fbtHasKnees)
        {
            V3 fbtFwd = NormFlat(RigMath.Rotate(upperRot, new V3(0f, 0f, 1f)));
            V3 fbtRight = new(fbtFwd.z, 0f, -fbtFwd.x);
            V3 hipSocketL = new(legPos.x - fbtRight.x * (0.115f * rigSc), legPos.y, legPos.z - fbtRight.z * (0.115f * rigSc));
            V3 hipSocketR = new(legPos.x + fbtRight.x * (0.115f * rigSc), legPos.y, legPos.z + fbtRight.z * (0.115f * rigSc));
            // bot.rightHand drives world Left leg (lKneeTarget / lFootTarget); bot.leftHand drives world Right leg.
            bool okR = TryComputeKneeElbowDirLocal(legRot, hipSocketL, lKneeTarget, lFootTarget, fbtFwd, fbtRight, isLeftLeg: true, rigSc, out V3 elbowForLeftLeg);
            bool okL = TryComputeKneeElbowDirLocal(legRot, hipSocketR, rKneeTarget, rFootTarget, fbtFwd, fbtRight, isLeftLeg: false, rigSc, out V3 elbowForRightLeg);
            if (okR || okL)
            {
                hasKneeIk = true;
                if (okR) kneeRightElbowDir = elbowForLeftLeg;
                if (okL) kneeLeftElbowDir = elbowForRightLeg;
            }
        }
    }

    private static void ComputeSpiderLowerLimbs(
        V3 upperPos, Q4 upperRot, float legYaw, float spPitch, float spRoll,
        float surfY, float rigSc, float topGap, float fwdBias, float basePhase, float spAmp, Q4 flipZ,
        out V3 legPos, out Q4 legRot,
        out V3 legBotLPos, out Q4 legBotLRot,
        out V3 legBotRPos, out Q4 legBotRRot)
    {
        V3 hipOff = RigMath.Rotate(upperRot, new V3(0f, -topGap, fwdBias));
        legPos = new V3(upperPos.x + hipOff.x, Math.Max(surfY + 0.36f * rigSc, upperPos.y + hipOff.y), upperPos.z + hipOff.z);
        legRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(spPitch, legYaw, -spRoll * 0.5f), flipZ));
        V3 legFwd = ForwardFromYaw(legYaw);
        V3 legRight = new(legFwd.z, 0f, -legFwd.x);
        // Metachronal delay: back-left (+0.75) & back-right (+0.25) lag 0.25 cycle after front arms
        EvaluateSpiderStep(basePhase + 0.75f, spAmp, 0.22f, 0.18f, 0.19f, 0.09f, out float blFwd, out float blLift, out float blOut);
        EvaluateSpiderStep(basePhase + 0.25f, spAmp, 0.22f, 0.18f, 0.19f, 0.09f, out float brFwd, out float brLift, out float brOut);
        float blLat = (0.44f + blOut) * rigSc;
        float blBack = (0.44f - blFwd) * rigSc;
        float brLat = (0.44f + brOut) * rigSc;
        float brBack = (0.44f - brFwd) * rigSc;
        V3 worldBL = new(
            legPos.x - legRight.x * blLat - legFwd.x * blBack,
            surfY + (0.04f + blLift) * rigSc,
            legPos.z - legRight.z * blLat - legFwd.z * blBack);
        V3 worldBR = new(
            legPos.x + legRight.x * brLat - legFwd.x * brBack,
            surfY + (0.04f + brLift) * rigSc,
            legPos.z + legRight.z * brLat - legFwd.z * brBack);
        // Under Rz(180°), bot.rightHand (legBotRPos) is world LEFT leg; bot.leftHand (legBotLPos) is world RIGHT leg
        legBotRPos = WorldToLocalHand(legPos, legRot, worldBL, rigSc);
        legBotLPos = WorldToLocalHand(legPos, legRot, worldBR, rigSc);
        V3 blFinger = NormVec(new V3(-legFwd.x * 0.55f - legRight.x * 0.78f, -0.28f, -legFwd.z * 0.55f - legRight.z * 0.78f), new V3(-legFwd.x, 0f, -legFwd.z));
        V3 brFinger = NormVec(new V3(-legFwd.x * 0.55f + legRight.x * 0.78f, -0.28f, -legFwd.z * 0.55f + legRight.z * 0.78f), new V3(-legFwd.x, 0f, -legFwd.z));
        legBotRRot = ComputeFusedUpperHandRot(legRot, new V3(-legFwd.x, 0f, -legFwd.z), legRight, isLeft: false, blFinger, new V3(0f, -1f, 0f));
        legBotLRot = ComputeFusedUpperHandRot(legRot, new V3(-legFwd.x, 0f, -legFwd.z), legRight, isLeft: true, brFinger, new V3(0f, -1f, 0f));
    }

    private static bool TryApplyWeldedPairEmote(
        BotState s,
        float baseYaw,
        float surfY,
        float rigSc,
        float topGap,
        Q4 flipZ,
        Q4 legHeadRot,
        double now,
        bool mirrorPair,
        ref int fbSeq,
        ref int fbIdx,
        ref double fbStart,
        ref V3 upperPos,
        ref Q4 upperRot,
        ref Q4 upperHeadRot,
        ref V3 uLPos,
        ref Q4 uLRot,
        ref V3 uRPos,
        ref Q4 uRRot,
        ref int upperHandPos,
        ref V3 legPos,
        ref Q4 legRot,
        ref V3 legBotLPos,
        ref Q4 legBotLRot,
        ref V3 legBotRPos,
        ref Q4 legBotRRot)
    {
        if (s.emote < 0 || !FortniteEmoteLibrary.TryGetBakedClipAsync(s.emote, out var clip) || clip == null)
        {
            fbSeq = -1;
            fbIdx = -1;
            return false;
        }

        double sampleTime = ResolveFormationEmoteSampleTime(
            s.emoteSeq, s.emote, s.emoteSpeed, s.emoteFreeze, now,
            ref fbSeq, ref fbIdx, ref fbStart);
        bool travisHidden = FortniteEmoteLibrary.EvaluateTravisVisibility(clip, sampleTime, out double animSampleTime);
        if (!clip.Loop && animSampleTime >= clip.Duration)
            return false;
        if (travisHidden)
        {
            float hideY = surfY - FortniteEmoteLibrary.TravisUndergroundDepth * rigSc;
            upperPos = new(upperPos.x, hideY, upperPos.z);
            upperRot = RigMath.FromUnityEulerDeg(0f, baseYaw, 0f);
            upperHeadRot = RigMath.Identity;
            uLPos = new(-0.34f, -0.78f, 0.04f);
            uRPos = new(0.34f, -0.78f, 0.04f);
            uLRot = RigMath.Identity;
            uRRot = RigMath.Identity;
            upperHandPos = 0;
            legPos = new(upperPos.x, hideY - topGap, upperPos.z);
            legRot = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));
            legBotLPos = new(-0.115f, 0.65f, 0.02f);
            legBotRPos = new(0.115f, 0.65f, 0.02f);
            legBotLRot = RigMath.Identity;
            legBotRRot = RigMath.Identity;
            _ = legHeadRot;
            return true;
        }
        var ef = clip.Sample(animSampleTime, clip.Loop);
        bool isConcert = clip.IsConcertEvent;
        bool isAnchoredStyle = isConcert || s.leggedEmotesAtSpawn;
        bool fullBody = clip.HasFullBodyRotation && !isConcert;

        float maxXZ = isConcert ? 3.80f : (fullBody ? 0.85f : 0.35f);
        float minYOff = isConcert ? -0.85f : (fullBody ? -1.40f : -0.22f);
        float maxYOff = isConcert ? 3.50f : (fullBody ? 0.90f : 0.05f);
        float baseOffX = (isAnchoredStyle && clip.Frames != null && clip.Frames.Length > 0) ? clip.Frames[0].BodyOffset.x : 0f;
        float baseOffZ = (isAnchoredStyle && clip.Frames != null && clip.Frames.Length > 0) ? clip.Frames[0].BodyOffset.z : 0f;
        float eOffX = Math.Clamp(ef.BodyOffset.x - baseOffX, -maxXZ, maxXZ) * rigSc;
        float eOffY = Math.Clamp(ef.BodyOffset.y, minYOff, maxYOff) * rigSc;
        float eOffZ = Math.Clamp(ef.BodyOffset.z - baseOffZ, -maxXZ, maxXZ) * rigSc;
        if (mirrorPair)
        {
            eOffX = -eOffX;
            V3 oldL = ef.LHandPos;
            V3 oldR = ef.RHandPos;
            ef.LHandPos = new V3(-oldR.x, oldR.y, oldR.z);
            ef.RHandPos = new V3(-oldL.x, oldL.y, oldL.z);
            Q4 oldLr = ef.LHandRot;
            Q4 oldRr = ef.RHandRot;
            ef.LHandRot = new Q4 { x = oldRr.x, y = -oldRr.y, z = -oldRr.z, w = oldRr.w };
            ef.RHandRot = new Q4 { x = oldLr.x, y = -oldLr.y, z = -oldLr.z, w = oldLr.w };
            ef.BodyRot = new Q4 { x = ef.BodyRot.x, y = -ef.BodyRot.y, z = -ef.BodyRot.z, w = ef.BodyRot.w };
            ef.HeadRot = new Q4 { x = ef.HeadRot.x, y = -ef.HeadRot.y, z = -ef.HeadRot.z, w = ef.HeadRot.w };
        }

        V3 rotatedOff = RigMath.Rotate(RigMath.FromUnityEulerDeg(0f, baseYaw, 0f), new V3(eOffX, eOffY, eOffZ));
        upperPos = new(upperPos.x + rotatedOff.x, upperPos.y + rotatedOff.y, upperPos.z + rotatedOff.z);

        upperRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(0f, baseYaw, 0f), ef.BodyRot));
        upperHeadRot = ef.HeadRot;
        if (clip.UsesRawConcertHands)
        {
            ResolveConcertHandPose(
                upperRot, ef.LHandPos, ef.LHandRot, ef.RHandPos, ef.RHandRot, animSampleTime,
                out uLPos, out uLRot, out uRPos, out uRRot);
        }
        else
        {
            uLPos = ef.LHandPos;
            uRPos = ef.RHandPos;
            uLRot = ef.LHandRot;
            uRRot = ef.RHandRot;
        }

        var emoteDef = (s.emote >= 0 && s.emote < FortniteEmoteCatalog.All.Count)
            ? FortniteEmoteCatalog.All[s.emote]
            : null;
        upperHandPos = Bot.ResolveEmoteHandPosition(emoteDef, ef, animSampleTime);

        V3 eFwd = NormFlat(RigMath.Rotate(upperRot, new V3(0f, 0f, 1f)));
        V3 eRight = new(eFwd.z, 0f, -eFwd.x);

        FortniteEmoteLibrary.ResolveEmoteLegPose(
            ef, animSampleTime,
            out _, out V3 lFootZ, out V3 rFootZ,
            out float lFootPitch, out float rFootPitch, out _, out _);
        if (mirrorPair)
        {
            V3 tmpL = lFootZ;
            lFootZ = new V3(-rFootZ.x, rFootZ.y, rFootZ.z);
            rFootZ = new V3(-tmpL.x, tmpL.y, tmpL.z);
            float tmpP = lFootPitch;
            lFootPitch = rFootPitch;
            rFootPitch = tmpP;
        }

        V3 hipOff = RigMath.Rotate(upperRot, new V3(0f, -topGap, 0f));
        legPos = new(upperPos.x + hipOff.x, upperPos.y + hipOff.y, upperPos.z + hipOff.z);
        legRot = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));

        float minUpperY = surfY + 0.14f * rigSc;
        if (upperPos.y < minUpperY)
        {
            float lift = minUpperY - upperPos.y;
            upperPos = new(upperPos.x, upperPos.y + lift, upperPos.z);
            legPos = new(legPos.x, legPos.y + lift, legPos.z);
        }
        float minLegY = surfY + 0.12f * rigSc;
        if (legPos.y < minLegY)
        {
            float lift = minLegY - legPos.y;
            upperPos = new(upperPos.x, upperPos.y + lift, upperPos.z);
            legPos = new(legPos.x, legPos.y + lift, legPos.z);
        }

        float floorFootY = Math.Clamp((legPos.y - (surfY + 0.04f * rigSc)) / rigSc, 0.42f, isAnchoredStyle ? 0.88f : 0.84f);
        float lY = lFootZ.y, rY = rFootZ.y;
        if (isAnchoredStyle && !fullBody)
        {
            // Keep feet firmly planted on the ground unless the animation actually jumps/leaps (BodyOffset.y > 0.12m)
            float jumpFade = 1f - Math.Clamp((ef.BodyOffset.y - 0.12f) / 0.16f, 0f, 1f);
            if (jumpFade > 0.01f)
            {
                float maxRawY = Math.Max(lY, rY);
                float pinShift = Math.Clamp(floorFootY - maxRawY, -0.30f, 0.38f) * jumpFade;
                lY += pinShift;
                rY += pinShift;
            }
        }
        else if (!fullBody)
        {
            float maxRawY = Math.Max(lY, rY);
            float jumpFade = 1f - Math.Clamp((ef.BodyOffset.y - 0.26f) / 0.14f, 0f, 1f);
            if (maxRawY > 0.15f && jumpFade > 0.01f)
            {
                float pinShift = Math.Clamp(floorFootY - maxRawY, -0.25f, 0.30f) * jumpFade;
                lY += pinShift;
                rY += pinShift;
            }
        }
        float minFootY = fullBody ? 0.24f : 0.06f;
        float maxFootY = (isAnchoredStyle && ef.BodyOffset.y > 0.20f) ? 0.88f : (fullBody ? 0.86f : floorFootY);
        legBotRPos = new(Math.Clamp(lFootZ.x, -0.62f, 0.62f), Math.Clamp(lY, minFootY, maxFootY), Math.Clamp(lFootZ.z, -0.62f, 0.68f));
        legBotLPos = new(Math.Clamp(rFootZ.x, -0.62f, 0.62f), Math.Clamp(rY, minFootY, maxFootY), Math.Clamp(rFootZ.z, -0.62f, 0.68f));
        legBotRRot = ComputeFusedFootRot(legRot, eFwd, eRight, isLeftHandBone: false, lFootPitch, pointAlongShin: fullBody);
        legBotLRot = ComputeFusedFootRot(legRot, eFwd, eRight, isLeftHandBone: true, rFootPitch, pointAlongShin: fullBody);
        _ = legHeadRot;
        return true;
    }

    // Mode 14: Articulated Centipede (rank 0 leads directly; arms/legs move only when moving)

    private void UpdateCentipede(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, groundY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            spineTrail.Clear();
            V3 back = ForwardFromYaw(rootYaw + 180f);
            for (int i = 0; i < 60; i++)
                spineTrail.Add(new V3(rootPos.x + back.x * (i * 0.14f), groundY, rootPos.z + back.z * (i * 0.14f)));
        }

        V3 before = rootPos;
        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.1f, slither: true);
        float moved = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (moved > 0.003f)
            PushSpineSample(rootPos);

        const float segSpacing = 0.68f;
        float amp = moveBlend;
        V3 prevPos = rootPos;
        for (int rank = 0; rank < active.Count; rank++)
        {
            V3 segPos;
            float segYaw;
            if (rank == 0)
            {
                // Front leader bot sits directly at the driven head root and leads all trailing joints.
                segPos = rootPos;
                segYaw = rootYaw;
            }
            else
            {
                var (sp, sDir) = SampleSpineAtDistance(rank * segSpacing, ForwardFromYaw(rootYaw));
                segPos = sp;
                float dx = prevPos.x - segPos.x;
                float dz = prevPos.z - segPos.z;
                segYaw = (dx * dx + dz * dz > 0.0004f) ? YawDegFrom(new V3(dx, 0f, dz)) : YawDegFrom(sDir);
            }
            prevPos = segPos;

            float segY = SampleSlotSurfaceY(s, active[rank].Slot, groundY - 0.20f) + 0.20f;
            float legWave = movePhase * 3.2f - rank * 1.15f;
            float rollSway = (float)Math.Sin(legWave) * 10f * amp;
            Q4 bRot = FaceDownYawRot(segYaw, pitchBiasDeg: 0f, rollDeg: rollSway);

            float lStep = (float)Math.Sin(legWave) * amp;
            float rStep = (float)Math.Sin(legWave + Math.PI) * amp;
            V3 lPos, rPos;
            Q4 lRot, rRot, hRot;
            if (rank == 0)
            {
                float lReach = (float)Math.Cos(legWave) * 0.24f * amp;
                float rReach = (float)Math.Cos(legWave + Math.PI) * 0.24f * amp;
                lPos = new V3(-0.34f - 0.04f * amp, -0.14f + lStep * 0.12f, 0.34f + lReach);
                rPos = new V3(0.34f + 0.04f * amp, -0.14f + rStep * 0.12f, 0.34f + rReach);
                lRot = RigMath.FromUnityEulerDeg(lStep * 28f, 0f, -15f);
                rRot = RigMath.FromUnityEulerDeg(rStep * 28f, 0f, 15f);
                hRot = RigMath.FromUnityEulerDeg(-54f + (float)Math.Cos(legWave) * 8f * amp, (float)Math.Sin(legWave) * 20f * amp, 0f);
            }
            else
            {
                lPos = new V3(-0.68f - 0.06f * amp, -0.14f + lStep * 0.14f, 0.28f * (float)Math.Cos(legWave) * amp);
                rPos = new V3(0.68f + 0.06f * amp, -0.14f + rStep * 0.14f, 0.28f * (float)Math.Cos(legWave + Math.PI) * amp);
                lRot = RigMath.FromUnityEulerDeg(lStep * 32f, 0f, -20f);
                rRot = RigMath.FromUnityEulerDeg(rStep * 32f, 0f, 20f);
                hRot = RigMath.FromUnityEulerDeg(-15f, (float)Math.Sin(legWave) * 14f * amp, 0f);
            }

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(segPos.x, segY, segPos.z),
                BodyRot = bRot,
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = segYaw
            };
        }
    }

    // Mode 15: Combined Multi-Bot Helicopter (dual-stick flyable w/ yaw/pitch/roll/landing skids OR circling target)

    private void UpdateHelicopter(
        List<Bot> active, V3 anchorPos, float airY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickX, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            orbitAngle = 0f;
            heliRotorAngle = 0f;
            rootPos = new V3(anchorPos.x + orbitR, airY, anchorPos.z);
            rootYaw = 0f;
        }

        float effOrbitR = Math.Max(2.2f, orbitR);
        float minFloorY = groundY + 0.32f;
        if (joyOnly)
        {
            float alpha = 1f - (float)Math.Exp(-6.0 * dt);
            if (hasJoy)
            {
                float flySpd = walkSpd * 1.45f;
                rootPos = new V3(
                    Math.Clamp(rootPos.x + joyUnit.x * joyMag * flySpd * dt, -900f, 900f),
                    Math.Clamp(Math.Max(minFloorY, rootPos.y + stickMud * flySpd * dt), -900f, 900f),
                    Math.Clamp(rootPos.z + joyUnit.z * joyMag * flySpd * dt, -900f, 900f));

                if (Math.Abs(turnX) > 0.01f)
                    rootYaw = (rootYaw + turnX * 135f * dt) % 360f;
                else if (joyMag > 0.08f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(joyUnit), 1f - (float)Math.Exp(-8.0 * dt));

                rootPitch = LerpFloat(rootPitch, 18f * joyMag, 1f - (float)Math.Exp(-8.0 * dt));
                rootRoll = LerpFloat(rootRoll, -24f * stickX - 16f * turnX, 1f - (float)Math.Exp(-8.0 * dt));
            }
            else
            {
                rootPitch = LerpFloat(rootPitch, 0f, alpha);
                rootRoll = LerpFloat(rootRoll, 0f, alpha);
            }
        }
        else
        {
            orbitAngle += orbitSpd * 0.38f * dt;
            V3 desired = new(
                anchorPos.x + (float)Math.Cos(orbitAngle) * effOrbitR,
                airY + 0.18f * (float)Math.Sin(now * 2.1),
                anchorPos.z + (float)Math.Sin(orbitAngle) * effOrbitR);
            float alpha = 1f - (float)Math.Exp(-14.0 * dt);
            rootPos = RigMath.Lerp(rootPos, desired, alpha);
            V3 tangent = new(-(float)Math.Sin(orbitAngle), 0f, (float)Math.Cos(orbitAngle));
            rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(tangent), alpha);
            rootPitch = LerpFloat(rootPitch, 12f, alpha);
            rootRoll = LerpFloat(rootRoll, -16f, alpha); // Bank inward toward target while circling
        }

        bool landed = joyOnly && rootPos.y <= minFloorY + 0.12f && !hasJoy;
        float rotorRpm = landed ? 260f : (920f + joyMag * 220f);
        heliRotorAngle = (heliRotorAngle + rotorRpm * dt) % 360f;

        int k = active.Count;
        int rotorCount = k >= 10 ? 4 : (k >= 8 ? 3 : (k >= 5 ? 2 : 1));
        int tailCount = k >= 4 ? 1 : 0;
        int skidCount = k >= 6 ? 2 : 0;
        int bodyCount = Math.Max(0, k - rotorCount - tailCount - skidCount);

        Q4 heliRot = RigMath.FromUnityEulerDeg(rootPitch, rootYaw, rootRoll);
        V3 wideL = new(-1.05f, 0.08f, 0f);
        V3 wideR = new(1.05f, 0.08f, 0f);
        float rBlade = rotorCount <= 1 ? 0f : (rotorCount == 2 ? 0.24f : 0.44f);

        for (int rank = 0; rank < k; rank++)
        {
            V3 localOff;
            Q4 bRot;
            Q4 hRot = RigMath.Identity;
            V3 lPos = DefaultL;
            V3 rPos = DefaultR;
            Q4 lRot = RigMath.Identity;
            Q4 rRot = RigMath.Identity;
            int handPos = 0;
            bool rideL = false, rideR = false;

            if (rank < rotorCount)
            {
                // Rank 0 sits dead-center on the main rotor mast; extra blades fan radially around it at dynamic RPM.
                float spinDeg = (heliRotorAngle + rank * (360f / rotorCount)) % 360f;
                double rad = spinDeg * Math.PI / 180.0;
                float bladeOffset = rank == 0 ? 0f : rBlade;
                localOff = new V3((float)Math.Sin(rad) * bladeOffset, 0.76f + (rank > 0 ? 0.04f * (rank % 2) : 0f), (float)Math.Cos(rad) * bladeOffset);
                Q4 localBlade = RigMath.Mul(RigMath.FromYawDeg(spinDeg), RigMath.FromUnityEulerDeg(90f, 0f, 0f));
                bRot = RigMath.Normalize(RigMath.Mul(heliRot, localBlade));
                float coneY = landed ? -0.04f : (0.14f + 0.04f * (float)Math.Sin(now * 24.0 + rank));
                float bladePitch = landed ? 4f : 14f;
                lPos = new V3(wideL.x, coneY, wideL.z);
                rPos = new V3(wideR.x, coneY, wideR.z);
                lRot = RigMath.FromUnityEulerDeg(bladePitch, 0f, 0f);
                rRot = RigMath.FromUnityEulerDeg(-bladePitch, 0f, 0f);
                hRot = RigMath.FromUnityEulerDeg(18f, 0f, 0f);
                if (bodyCount == 0 && rank == 0)
                {
                    // Solo 1-bot helicopter ride handle hanging directly underneath rotor mast
                    rPos = new V3(0.25f, -0.45f, 0f);
                    rRot = RigMath.Identity;
                    handPos = HandClosedRight;
                    rideR = true;
                }
            }
            else if (rank < rotorCount + bodyCount)
            {
                // Front pilot cockpit + cabin & tail boom
                int bi = rank - rotorCount;
                if (bi == 0)
                {
                    localOff = new V3(0f, 0.02f, 0.48f);
                    bRot = RigMath.Normalize(RigMath.Mul(heliRot, RigMath.FromUnityEulerDeg(26f, 0f, 0f)));
                    lPos = new V3(-0.34f, -0.14f + stickMud * 0.22f + (float)Math.Sin(now * 2.1) * 0.05f, 0.44f);
                    // Closed rideable cockpit seat handle in the open cabin directly under the rotor mast
                    rPos = new V3(0.06f, -0.10f, -0.36f);
                    lRot = RigMath.FromUnityEulerDeg(-35f, 0f, 0f);
                    rRot = RigMath.Identity;
                    hRot = RigMath.FromUnityEulerDeg(12f + rootPitch * 0.4f, Math.Clamp(-rootRoll * 1.1f, -38f, 38f), -rootRoll * 0.25f);
                    handPos = HandClosedRight;
                    rideR = true;
                }
                else
                {
                    localOff = new V3(0f, -0.02f, 0.48f - bi * 0.68f);
                    bRot = RigMath.Normalize(RigMath.Mul(heliRot, RigMath.FromUnityEulerDeg(82f, 0f, 0f)));
                    float downwashVib = (float)Math.Sin(now * 28.0 + bi) * 0.02f;
                    lPos = new V3(-0.68f, -0.18f + downwashVib, 0.08f);
                    if (bi == 1)
                    {
                        // Second passenger cabin seat grab handle
                        rPos = new V3(0.28f, -0.08f, 0.18f);
                        rRot = RigMath.Identity;
                        handPos = HandClosedRight;
                        rideR = true;
                    }
                    else
                    {
                        rPos = new V3(0.68f, -0.18f - downwashVib, 0.08f);
                    }
                    hRot = RigMath.FromUnityEulerDeg(22f, 0f, 0f);
                }
            }
            else if (skidCount > 0 && rank < rotorCount + bodyCount + skidCount)
            {
                // Horizontal landing skids underneath cabin touching down cleanly when landed
                int si = rank - rotorCount - bodyCount;
                float side = si == 0 ? -1f : 1f;
                localOff = new V3(side * 0.50f, -0.46f, 0.12f);
                bRot = RigMath.Normalize(RigMath.Mul(heliRot, RigMath.FromUnityEulerDeg(90f, 0f, 0f)));
                float skidFlex = landed ? 0.06f : 0f;
                lPos = new V3(-0.14f - skidFlex, 0f, 0.62f);
                rPos = new V3(0.14f + skidFlex, 0f, -0.62f);
                lRot = RigMath.FromUnityEulerDeg(90f, 0f, 0f);
                rRot = RigMath.FromUnityEulerDeg(90f, 0f, 0f);
                hRot = RigMath.FromUnityEulerDeg(34f, 0f, 0f);
            }
            else
            {
                // Sideways spinning vertical tail rotor at back of tail boom
                float tailDeg = (heliRotorAngle * 1.45f) % 360f;
                localOff = new V3(0.18f, 0.24f, -0.85f - Math.Max(0, bodyCount - 1) * 0.56f);
                Q4 localTail = RigMath.FromUnityEulerDeg(tailDeg, 90f, 90f);
                bRot = RigMath.Normalize(RigMath.Mul(heliRot, localTail));
                lPos = new V3(-0.98f, 0f, 0f);
                rPos = new V3(0.98f, 0f, 0f);
                lRot = RigMath.FromUnityEulerDeg(16f, 0f, 0f);
                rRot = RigMath.FromUnityEulerDeg(-16f, 0f, 0f);
                hRot = RigMath.Identity;
            }

            V3 worldOff = RigMath.Rotate(heliRot, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + worldOff.x, rootPos.y + worldOff.y, rootPos.z + worldOff.z),
                BodyRot = bRot,
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideLeftGrabbable = rideL,
                RideRightGrabbable = rideR
            };
        }
    }

    // Mode 16: Sky Dragon / Winged Serpent (scaled spine + multi-bot flapping wings + horned head)

    private void UpdateSkyDragon(
        List<Bot> active, V3 anchorPos, float airY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickX, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            orbitAngle = 0f;
            rootPos = new V3(anchorPos.x + orbitR, airY, anchorPos.z);
            rootYaw = 0f;
            spineTrail.Clear();
            for (int i = 0; i < 60; i++)
                spineTrail.Add(new V3(rootPos.x, airY, rootPos.z - i * 0.16f));
        }

        phase += dt * 3.8f;
        float effR = Math.Max(2.5f, orbitR);
        V3 before = rootPos;
        if (joyOnly)
        {
            if (hasJoy)
            {
                float spd = walkSpd * 1.55f;
                float waveY = 0.28f * (float)Math.Sin(phase) * dt * 2f;
                rootPos = new V3(
                    Math.Clamp(rootPos.x + joyUnit.x * joyMag * spd * dt, -900f, 900f),
                    Math.Clamp(Math.Max(groundY + 0.5f, rootPos.y + stickMud * spd * dt + waveY), -900f, 900f),
                    Math.Clamp(rootPos.z + joyUnit.z * joyMag * spd * dt, -900f, 900f));
                if (Math.Abs(turnX) > 0.01f)
                    rootYaw = (rootYaw + turnX * 135f * dt) % 360f;
                else if (joyMag > 0.08f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(joyUnit), 1f - (float)Math.Exp(-8.0 * dt));
            }
        }
        else
        {
            orbitAngle += orbitSpd * 0.42f * dt;
            float swoopY = (float)Math.Sin(orbitAngle * 2.0f) * 0.95f;
            V3 desired = new(
                anchorPos.x + (float)Math.Cos(orbitAngle) * effR,
                Math.Max(groundY + 0.6f, airY + swoopY),
                anchorPos.z + (float)Math.Sin(orbitAngle) * effR);
            rootPos = RigMath.Lerp(rootPos, desired, 1f - (float)Math.Exp(-14.0 * dt));
            V3 tang = new(-(float)Math.Sin(orbitAngle), 0f, (float)Math.Cos(orbitAngle));
            rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(tang), 1f - (float)Math.Exp(-10.0 * dt));
        }
        float dMoved = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.y - before.y) * (rootPos.y - before.y) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (dMoved > 0.003f)
            PushSpineSample(rootPos);

        int k = active.Count;
        int wingPairs = k <= 3 ? 0 : (k <= 6 ? 1 : (k <= 10 ? 2 : Math.Min(4, (k - 3) / 3)));
        int totalWingBots = wingPairs * 2;
        int spineCount = Math.Max(1, k - totalWingBots);

        const float segSpacing = 0.72f;
        float flap = (float)Math.Sin(now * 5.6);

        V3 chestPos = rootPos;
        float chestYaw = rootYaw;
        float chestPitch = 0f;
        V3 prevPos = rootPos;

        for (int sIdx = 0; sIdx < spineCount; sIdx++)
        {
            V3 segPos;
            float segYaw;
            float pitchDelta = 0f;
            if (sIdx == 0)
            {
                segPos = rootPos;
                segYaw = rootYaw;
            }
            else
            {
                var (sp, segDir) = SampleSpineAtDistance(sIdx * segSpacing, ForwardFromYaw(rootYaw));
                segPos = sp;
                float dx = prevPos.x - segPos.x;
                float dz = prevPos.z - segPos.z;
                segYaw = (dx * dx + dz * dz > 0.0004f) ? YawDegFrom(new V3(dx, 0f, dz)) : YawDegFrom(new V3(segDir.x, 0f, segDir.z));
                pitchDelta = Math.Clamp(-(float)(Math.Asin(Math.Clamp(segDir.y, -0.5f, 0.5f)) * 180.0 / Math.PI), -25f, 25f);
            }
            prevPos = segPos;

            float weaveY = (float)Math.Sin(phase * 1.4f - sIdx * 0.75f) * (sIdx == 0 ? 0.08f : 0.22f);
            float roll = -stickX * 18f + (float)Math.Sin(phase - sIdx * 0.6f) * 12f;
            V3 placedPos = new(segPos.x, segPos.y + weaveY, segPos.z);

            if (sIdx == 1 || (sIdx == 0 && spineCount == 1))
            {
                chestPos = placedPos;
                chestYaw = segYaw;
                chestPitch = pitchDelta;
            }

            V3 lPos, rPos;
            Q4 lRot = RigMath.Identity, rRot = RigMath.Identity;
            Q4 hRot = RigMath.Identity;
            float pBias = pitchDelta;

            if (sIdx == 0)
            {
                // Horned Dragon Head raised slightly leading the spine, sweeping into turns & wingbeats
                pBias = pitchDelta - 14f;
                hRot = RigMath.FromUnityEulerDeg(-30f + flap * 12f, Math.Clamp(-stickX * 26f + (float)Math.Sin(phase * 0.9f) * 18f, -40f, 40f), -stickX * 10f);
                float flare = 0.08f * flap;
                lPos = new V3(-0.34f - flare, 0.32f + flare * 0.5f, -0.35f);
                rPos = new V3(0.34f + flare, 0.32f + flare * 0.5f, -0.35f);
                lRot = RigMath.FromUnityEulerDeg(-35f + flap * 14f, 0f, -20f - flap * 12f);
                rRot = RigMath.FromUnityEulerDeg(-35f + flap * 14f, 0f, 20f + flap * 12f);
            }
            else if (wingPairs == 0 && sIdx == 1)
            {
                // Small dragon (<= 3 bots): chest bot spreads wide flapping wings
                lPos = new V3(-1.04f, flap * 0.48f, -0.05f);
                rPos = new V3(1.04f, flap * 0.48f, -0.05f);
                lRot = RigMath.FromUnityEulerDeg(0f, 0f, flap * 30f);
                rRot = RigMath.FromUnityEulerDeg(0f, 0f, -flap * 30f);
                hRot = RigMath.FromUnityEulerDeg(-18f + (float)Math.Cos(phase * 1.4f - sIdx * 0.75f) * 10f, (float)Math.Sin(phase * 1.4f - sIdx * 0.75f) * 22f, 0f);
            }
            else if (sIdx == spineCount - 1)
            {
                // Whipping tail tip with wide tail fins
                float whip = (float)Math.Sin(phase * 2.2f) * 0.16f;
                hRot = RigMath.FromUnityEulerDeg(-18f + (float)Math.Cos(phase * 1.4f - sIdx * 0.75f) * 10f, (float)Math.Sin(phase * 1.4f - sIdx * 0.75f) * 22f, 0f);
                lPos = new V3(-0.76f, whip * 0.6f, -0.45f + whip);
                rPos = new V3(0.76f, -whip * 0.6f, -0.45f - whip);
                lRot = RigMath.FromUnityEulerDeg(0f, whip * 90f, 0f);
                rRot = RigMath.FromUnityEulerDeg(0f, -whip * 90f, 0f);
            }
            else if (wingPairs > 0 && sIdx == 1)
            {
                // Chest with tucked raptor claws flexing with wingbeats
                hRot = RigMath.FromUnityEulerDeg(-18f + (float)Math.Cos(phase * 1.4f - sIdx * 0.75f) * 10f, (float)Math.Sin(phase * 1.4f - sIdx * 0.75f) * 22f, 0f);
                float clawFlex = 0.06f * flap;
                lPos = new V3(-0.44f, -0.34f + clawFlex, 0.22f - clawFlex * 0.5f);
                rPos = new V3(0.44f, -0.34f + clawFlex, 0.22f - clawFlex * 0.5f);
                lRot = RigMath.FromUnityEulerDeg(20f - flap * 16f, 0f, -12f);
                rRot = RigMath.FromUnityEulerDeg(20f - flap * 16f, 0f, 12f);
            }
            else
            {
                // Sleek tapered body weaving smoothly with the serpentine wave
                hRot = RigMath.FromUnityEulerDeg(-18f + (float)Math.Cos(phase * 1.4f - sIdx * 0.75f) * 10f, (float)Math.Sin(phase * 1.4f - sIdx * 0.75f) * 22f, 0f);
                lPos = new V3(-0.26f, -0.10f, -0.45f);
                rPos = new V3(0.26f, -0.10f, -0.45f);
            }

            // Closed rideable saddle handle on the dragon's back (FaceDownYawRot maps local -Z upward!)
            bool isSaddle = (sIdx == 1) || (sIdx == 0 && spineCount == 1);
            int dHandPos = 0;
            bool dRideR = false;
            if (isSaddle)
            {
                rPos = new V3(0.0f, 0.10f, -0.52f);
                rRot = RigMath.Identity;
                dHandPos = HandClosedRight;
                dRideR = true;
            }

            slotPoses[active[sIdx].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = placedPos,
                BodyRot = FaceDownYawRot(segYaw, pitchBiasDeg: pBias, rollDeg: roll),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = segYaw,
                HandPosition = dHandPos,
                RideRightGrabbable = dRideR
            };
        }

        // Attach symmetrical sweeping multi-bot dragon wings to chest segment
        V3 chestFwd = ForwardFromYaw(chestYaw);
        V3 chestRight = new(chestFwd.z, 0f, -chestFwd.x);
        for (int wi = 0; wi < totalWingBots; wi++)
        {
            int rank = spineCount + wi;
            int span = (wi / 2) + 1;
            float side = (wi % 2 == 0) ? -1f : 1f;
            float wFlap = (float)Math.Sin(now * 5.6 - (span - 1) * 0.55);
            float outX = side * (0.78f * span);
            float backZ = 0.08f - 0.38f * span;
            float liftY = wFlap * (0.45f * span) + 0.12f * span;
            float wingYaw = chestYaw + side * (-14f);

            V3 wPos = new(
                chestPos.x + chestRight.x * outX + chestFwd.x * backZ,
                chestPos.y + liftY,
                chestPos.z + chestRight.z * outX + chestFwd.z * backZ);

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = wPos,
                BodyRot = FaceDownYawRot(wingYaw, pitchBiasDeg: chestPitch, rollDeg: side * (wFlap * 36f)),
                HeadRot = RigMath.FromUnityEulerDeg(-16f, side * 12f, side * wFlap * 22f),
                LHandPos = new V3(-1.04f, wFlap * 0.34f, -0.08f),
                LHandRot = RigMath.FromUnityEulerDeg(wFlap * 18f, 0f, wFlap * 28f),
                RHandPos = new V3(1.04f, wFlap * 0.34f, -0.08f),
                RHandRot = RigMath.FromUnityEulerDeg(wFlap * 18f, 0f, -wFlap * 28f),
                Yaw = wingYaw
            };
        }
    }

    // Mode 17: Giant Mech / Voltron Gorilla (connected humanoid anatomy scaled to bot count)

    private void UpdateGiantMech(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        float kBase = active.Count;
        float footSurfY = kBase == 1
            ? SampleSlotSurfaceY(s, active[0].Slot, surfaceY)
            : (kBase == 2
                ? SampleSlotSurfaceY(s, active[1].Slot, surfaceY)
                : 0.5f * (SampleSlotSurfaceY(s, active[1].Slot, surfaceY) + SampleSlotSurfaceY(s, active[2].Slot, surfaceY)));
        groundY = footSurfY + StandingRigHeight;

        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.5f, groundY, anchorPos.z + anchorFwd.z * 2.5f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 0.9f, dt, stopDist: 1.5f, slither: false);
        float amp = moveBlend;
        float stride = (float)Math.Sin(movePhase * 2.1f) * amp;
        float stompBob = Math.Abs(stride) * 0.09f;
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;

        void PlaceMech(int rank, V3 localOff, Q4 localRot, V3 lPos, V3 rPos, Q4 headRot = default, Q4 lRot = default, Q4 rRot = default, int handPos = 0, bool rideLeft = false, bool rideRight = false)
        {
            if (rank < 0 || rank >= k) return;
            if (headRot.w == 0f && headRot.x == 0f && headRot.y == 0f && headRot.z == 0f)
                headRot = RigMath.Identity;
            if (lRot.w == 0f && lRot.x == 0f && lRot.y == 0f && lRot.z == 0f)
                lRot = RigMath.Identity;
            if (rRot.w == 0f && rRot.x == 0f && rRot.y == 0f && rRot.z == 0f)
                rRot = RigMath.Identity;
            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, rootPos.y + wOff.y, rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, localRot)),
                HeadRot = headRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideLeftGrabbable = rideLeft,
                RideRightGrabbable = rideRight
            };
        }

        // Straight-down arms for leg & arm monkes so they hang cleanly vertically
        float mechHeadYaw = (float)Math.Sin(phase * 1.35f) * 22f;
        float mechHeadPitch = -6f + stompBob * 110f;
        Q4 mechVisorHead = RigMath.FromUnityEulerDeg(mechHeadPitch, mechHeadYaw, 0f);
        float antPulse = (float)Math.Sin(phase * 2.4f) * 0.05f;
        V3 mechAntL = new(-0.34f, 0.22f + antPulse, 0.16f);
        V3 mechAntR = new(0.34f, 0.22f + antPulse, 0.16f);

        V3 mechFootL = new(-0.22f, -0.72f, 0.04f);
        V3 mechFootR = new(0.22f, -0.72f, 0.04f);
        V3 mechUpperLegL = new(-0.22f, -0.70f, 0.04f);
        V3 mechUpperLegR = new(0.22f, -0.70f, 0.04f);
        V3 mechLeftArmL = new(-0.22f, -0.72f, 0.06f);
        V3 mechLeftArmR = new(0.22f, -0.72f, 0.06f);
        V3 mechRightArmL = new(-0.22f, -0.72f, 0.06f);
        V3 mechRightArmR = new(0.22f, -0.72f, 0.06f);

        V3 LegL(V3 b, float swing) => new(b.x, b.y + Math.Abs(swing) * 0.06f, b.z + swing * 0.14f);
        V3 LegR(V3 b, float swing) => new(b.x, b.y + Math.Abs(swing) * 0.06f, b.z + swing * 0.14f);
        Q4 LegLRot(float swing) => RigMath.FromUnityEulerDeg(8f - swing * 16f, 0f, 0f);
        Q4 LegRRot(float swing) => RigMath.FromUnityEulerDeg(8f - swing * 16f, 0f, 0f);
        Q4 LegHead(float swing) => RigMath.FromUnityEulerDeg(14f - swing * 10f, 0f, 0f);

        float armIdle = (float)Math.Sin(phase * 2.2f) * 0.04f;
        V3 ArmPos(V3 b, float swing) => new(b.x, b.y + Math.Abs(swing) * 0.04f, b.z + swing * 0.18f + armIdle);
        Q4 ArmLRot(float swing) => RigMath.FromUnityEulerDeg(6f - swing * 16f, 0f, 0f);
        Q4 ArmRRot(float swing) => RigMath.FromUnityEulerDeg(6f - swing * 16f, 0f, 0f);
        Q4 ArmHead(float side) => RigMath.FromUnityEulerDeg(-10f, side * 24f, side * 10f);

        if (k == 1)
        {
            PlaceMech(0, new V3(0f, stompBob, 0f), RigMath.Identity, new V3(-0.22f, -0.70f, 0.06f), new V3(0.18f, -0.02f, 0.42f), mechVisorHead, handPos: HandClosedRight, rideRight: true);
            return;
        }
        if (k == 2)
        {
            PlaceMech(0, new V3(0f, 0.58f + stompBob, 0f), RigMath.Identity, new V3(-0.22f, -0.70f, 0.06f), new V3(0.16f, -0.06f, 0.46f), mechVisorHead, handPos: HandClosedRight, rideRight: true);
            PlaceMech(1, new V3(0f, stompBob * 0.4f, stride * 0.25f), RigMath.FromUnityEulerDeg(-stride * 12f, 0f, 0f), LegL(mechFootL, stride), LegR(mechFootR, stride), LegHead(stride), LegLRot(stride), LegRRot(stride));
            return;
        }
        if (k == 3)
        {
            PlaceMech(0, new V3(0f, 0.58f + stompBob, 0f), RigMath.Identity, new V3(-0.22f, -0.70f, 0.06f), new V3(0.16f, -0.06f, 0.46f), mechVisorHead, handPos: HandClosedRight, rideRight: true);
            PlaceMech(1, new V3(-0.36f, Math.Max(0f, stride) * 0.16f, stride * 0.32f), RigMath.FromUnityEulerDeg(-stride * 16f, 0f, 0f), LegL(mechFootL, stride), LegR(mechFootR, stride), LegHead(stride), LegLRot(stride), LegRRot(stride));
            PlaceMech(2, new V3(0.36f, Math.Max(0f, -stride) * 0.16f, -stride * 0.32f), RigMath.FromUnityEulerDeg(stride * 16f, 0f, 0f), LegL(mechFootL, -stride), LegR(mechFootR, -stride), LegHead(-stride), LegLRot(-stride), LegRRot(-stride));
            return;
        }
        if (k == 4)
        {
            PlaceMech(0, new V3(0f, 1.14f + stompBob, 0.04f), RigMath.Identity, mechAntL, mechAntR, mechVisorHead);
            PlaceMech(1, new V3(-0.38f, Math.Max(0f, stride) * 0.16f, stride * 0.34f), RigMath.FromUnityEulerDeg(-stride * 16f, 0f, 0f), LegL(mechFootL, stride), LegR(mechFootR, stride), LegHead(stride), LegLRot(stride), LegRRot(stride));
            PlaceMech(2, new V3(0.38f, Math.Max(0f, -stride) * 0.16f, -stride * 0.34f), RigMath.FromUnityEulerDeg(stride * 16f, 0f, 0f), LegL(mechFootL, -stride), LegR(mechFootR, -stride), LegHead(-stride), LegLRot(-stride), LegRRot(-stride));
            PlaceMech(3, new V3(0f, 0.58f + stompBob, 0f), RigMath.Identity, new V3(-0.22f, -0.70f, 0.06f), new V3(0.14f, -0.02f, 0.48f), handPos: HandClosedRight, rideRight: true);
            return;
        }
        if (k == 5)
        {
            PlaceMech(0, new V3(0f, 0.60f + stompBob, 0f), RigMath.Identity, new V3(-0.36f, -0.18f, 0.25f), new V3(0.16f, -0.06f, 0.46f), mechVisorHead, handPos: HandClosedRight, rideRight: true);
            PlaceMech(1, new V3(-0.40f, Math.Max(0f, stride) * 0.16f, stride * 0.34f), RigMath.FromUnityEulerDeg(-stride * 16f, 0f, 0f), LegL(mechFootL, stride), LegR(mechFootR, stride), LegHead(stride), LegLRot(stride), LegRRot(stride));
            PlaceMech(2, new V3(0.40f, Math.Max(0f, -stride) * 0.16f, -stride * 0.34f), RigMath.FromUnityEulerDeg(stride * 16f, 0f, 0f), LegL(mechFootL, -stride), LegR(mechFootR, -stride), LegHead(-stride), LegLRot(-stride), LegRRot(-stride));
            PlaceMech(3, new V3(-0.76f, 0.66f + stompBob, -stride * 0.28f), RigMath.FromUnityEulerDeg(-20f + stride * 18f, 0f, 0f), ArmPos(mechLeftArmL, -stride), ArmPos(mechLeftArmR, -stride), ArmHead(-1f), ArmLRot(-stride), ArmRRot(-stride));
            PlaceMech(4, new V3(0.76f, 0.66f + stompBob, stride * 0.28f), RigMath.FromUnityEulerDeg(-20f - stride * 18f, 0f, 0f), ArmPos(mechRightArmL, stride), ArmPos(mechRightArmR, stride), ArmHead(1f), ArmLRot(stride), ArmRRot(stride));
            return;
        }

        // k >= 6: full connected humanoid Mech scaled seamlessly to bot count (symmetric arms at k=6,7,8,9,10+)
        int legSegs = k >= 14 ? 3 : (k >= 8 ? 2 : 1);
        int armSegs = k >= 10 ? 2 : 1;
        int torsoCore = k >= 12 ? 3 : ((k == 7 || k == 9 || k >= 11) ? 2 : 1);
        float hipW = 0.40f + (legSegs - 1) * 0.08f;
        const float vStep = 0.58f;
        float hipY = legSegs * vStep;
        float chestY = hipY + (torsoCore >= 2 ? vStep : 0f);
        float headY = chestY + vStep;
        float shoulderW = torsoCore >= 3 ? 0.96f : 0.76f;

        int next = 0;

        // Mech Head / Antenna Visor (rank 0)
        PlaceMech(
            next++,
            new V3(0f, headY + stompBob, 0.04f),
            RigMath.Identity,
            mechAntL,
            mechAntR,
            mechVisorHead);

        // Left & Right Leg Chains (grounded at y = 0 when stopped, alternating march when moving)
        for (int seg = 0; seg < legSegs; seg++)
        {
            float frac = (seg + 1f) / legSegs;
            float lSwing = stride;
            float rSwing = -stride;
            V3 legL = seg == 0 ? mechFootL : mechUpperLegL;
            V3 legR = seg == 0 ? mechFootR : mechUpperLegR;
            PlaceMech(
                next++,
                new V3(-hipW, seg * vStep + Math.Max(0f, lSwing) * 0.18f * (1f - seg * 0.25f), lSwing * 0.38f * frac),
                RigMath.FromUnityEulerDeg(-lSwing * 16f, 0f, 0f),
                LegL(legL, lSwing),
                LegR(legR, lSwing),
                LegHead(lSwing),
                LegLRot(lSwing),
                LegRRot(lSwing));
            PlaceMech(
                next++,
                new V3(hipW, seg * vStep + Math.Max(0f, rSwing) * 0.18f * (1f - seg * 0.25f), rSwing * 0.38f * frac),
                RigMath.FromUnityEulerDeg(-rSwing * 16f, 0f, 0f),
                LegL(legL, rSwing),
                LegR(legR, rSwing),
                LegHead(rSwing),
                LegLRot(rSwing),
                LegRRot(rSwing));
        }

        // Solid Pelvis & Armored Chest Core bridging legs to head (+ closed rideable cockpit seat handle)
        if (torsoCore == 1)
        {
            PlaceMech(next++, new V3(0f, hipY + stompBob, 0f), RigMath.Identity, new V3(-0.38f, -0.18f, 0.24f), new V3(0.08f, 0.04f, 0.48f), handPos: HandClosedRight, rideRight: true);
        }
        else if (torsoCore == 2)
        {
            PlaceMech(next++, new V3(0f, hipY + stompBob, 0f), RigMath.Identity, new V3(-0.36f, -0.25f, 0.18f), new V3(0.36f, -0.25f, 0.18f));
            PlaceMech(next++, new V3(0f, chestY + stompBob, 0.04f), RigMath.Identity, new V3(-0.46f, -0.08f, 0.28f), new V3(0.08f, 0.02f, 0.50f), handPos: HandClosedRight, rideRight: true);
        }
        else
        {
            PlaceMech(next++, new V3(0f, hipY + stompBob, 0f), RigMath.Identity, new V3(-0.36f, -0.25f, 0.18f), new V3(0.36f, -0.25f, 0.18f));
            PlaceMech(next++, new V3(-0.34f, chestY + stompBob, 0.05f), RigMath.Identity, new V3(-0.42f, -0.08f, 0.30f), new V3(0.18f, -0.08f, 0.22f));
            PlaceMech(next++, new V3(0.34f, chestY + stompBob, 0.05f), RigMath.Identity, new V3(-0.24f, 0.02f, 0.50f), new V3(0.42f, -0.08f, 0.30f), handPos: HandClosedLeft, rideLeft: true);
        }

        // Left & Right Mech Arms / Forearm Cannons (contra-lateral swing)
        for (int seg = 0; seg < armSegs; seg++)
        {
            float armY = chestY + 0.04f - seg * 0.42f + stompBob;
            float armPitch = seg == 0 ? 12f : -28f;
            float lSwing = -stride;
            float rSwing = stride;
            PlaceMech(
                next++,
                new V3(-(shoulderW + seg * 0.34f), armY, lSwing * 0.32f + seg * 0.18f),
                RigMath.FromUnityEulerDeg(armPitch - lSwing * 20f, 0f, 0f),
                ArmPos(mechLeftArmL, lSwing),
                ArmPos(mechLeftArmR, lSwing),
                ArmHead(-1f),
                ArmLRot(lSwing),
                ArmRRot(lSwing));
            PlaceMech(
                next++,
                new V3(shoulderW + seg * 0.34f, armY, rSwing * 0.32f + seg * 0.18f),
                RigMath.FromUnityEulerDeg(armPitch - rSwing * 20f, 0f, 0f),
                ArmPos(mechRightArmL, rSwing),
                ArmPos(mechRightArmR, rSwing),
                ArmHead(1f),
                ArmLRot(rSwing),
                ArmRRot(rSwing));
        }

        // Extra Bots: Shoulder Pauldrons first, then sleek Back Jetpack Thrusters
        int extraIdx = 0;
        while (next < k)
        {
            float side = (extraIdx % 2 == 0) ? -1f : 1f;
            if (extraIdx < 2)
            {
                PlaceMech(
                    next++,
                    new V3(side * (shoulderW + 0.15f), chestY + 0.38f + stompBob, -0.10f),
                    RigMath.FromUnityEulerDeg(10f, 0f, 0f),
                    new V3(-0.22f, -0.68f, 0.04f),
                    new V3(0.22f, -0.68f, 0.04f));
            }
            else
            {
                int jetRow = (extraIdx - 2) / 2;
                float jetFlutter = (float)Math.Sin(now * 24.0 + extraIdx) * 0.08f;
                PlaceMech(
                    next++,
                    new V3(side * (0.34f + jetRow * 0.36f), chestY + 0.10f + stompBob, -0.48f),
                    RigMath.FromUnityEulerDeg(24f, side * 12f, side * 18f),
                    new V3(-0.38f, -0.44f + jetFlutter, -0.24f),
                    new V3(0.38f, -0.44f - jetFlutter, -0.24f),
                    RigMath.FromUnityEulerDeg(24f, 0f, 0f));
            }
            extraIdx++;
        }
    }

    // Mode 18: Fighter Jet / Airplane (fast banked overhead flight or 3D joystick flight)

    private void UpdateFighterJet(
        List<Bot> active, V3 anchorPos, float airY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickX, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            orbitAngle = 0f;
            rootPos = new V3(anchorPos.x + orbitR, airY, anchorPos.z);
            rootYaw = 0f;
        }

        if (joyOnly)
        {
            if (hasJoy)
            {
                float spd = walkSpd * 1.85f;
                rootPos = new V3(
                    Math.Clamp(rootPos.x + joyUnit.x * joyMag * spd * dt, -900f, 900f),
                    Math.Clamp(Math.Max(groundY + 0.6f, rootPos.y + stickMud * spd * dt), -900f, 900f),
                    Math.Clamp(rootPos.z + joyUnit.z * joyMag * spd * dt, -900f, 900f));
                if (Math.Abs(turnX) > 0.01f)
                    rootYaw = (rootYaw + turnX * 135f * dt) % 360f;
                else if (joyMag > 0.08f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(joyUnit), 1f - (float)Math.Exp(-10.0 * dt));
                rootPitch = LerpFloat(rootPitch, -stickMud * 32f, 1f - (float)Math.Exp(-8.0 * dt));
                rootRoll = LerpFloat(rootRoll, -40f * stickX, 1f - (float)Math.Exp(-8.0 * dt));
            }
            else
            {
                float alpha = 1f - (float)Math.Exp(-6.0 * dt);
                rootPitch = LerpFloat(rootPitch, 0f, alpha);
                rootRoll = LerpFloat(rootRoll, 0f, alpha);
            }
        }
        else
        {
            orbitAngle += orbitSpd * 0.56f * dt;
            V3 desired = new(
                anchorPos.x + (float)Math.Cos(orbitAngle) * orbitR,
                airY + 0.35f * (float)Math.Sin(now * 2.5),
                anchorPos.z + (float)Math.Sin(orbitAngle) * orbitR);
            float alpha = 1f - (float)Math.Exp(-16.0 * dt);
            rootPos = RigMath.Lerp(rootPos, desired, alpha);
            V3 tangent = new(-(float)Math.Sin(orbitAngle), 0f, (float)Math.Cos(orbitAngle));
            rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(tangent), alpha);
            rootPitch = LerpFloat(rootPitch, 0f, alpha);
            rootRoll = LerpFloat(rootRoll, -38f, alpha);
        }

        Q4 jetRot = RigMath.FromUnityEulerDeg(rootPitch, rootYaw, rootRoll);
        int k = active.Count;
        int fuselageCount = k >= 6 ? Math.Min(3, k / 3) : 1;
        bool hasTailFin = k >= 4;
        bool hasRearStabs = k >= 9;
        int wingStart = fuselageCount;
        int wingEnd = k - (hasTailFin ? 1 : 0) - (hasRearStabs ? 2 : 0);

        for (int rank = 0; rank < k; rank++)
        {
            V3 localOff;
            Q4 localRot;
            V3 lPos = new(-0.98f, 0f, -0.10f);
            V3 rPos = new(0.98f, 0f, -0.10f);
            Q4 lRot = RigMath.Identity;
            Q4 rRot = RigMath.Identity;
            Q4 hRot = RigMath.FromUnityEulerDeg(-45f, 0f, 0f);
            int jHandPos = 0;
            bool jRideR = false;
            if (rank < fuselageCount)
            {
                // Nose cone + fuselage spine laid flat front-to-back
                localOff = new V3(0f, 0f, 0.80f - rank * 0.72f);
                localRot = RigMath.FromUnityEulerDeg(90f, 0f, 0f);
                if (rank == 0)
                {
                    lPos = new V3(-0.30f - rootRoll * 0.002f, -0.05f + rootPitch * 0.003f, 0.36f);
                    // Closed rideable cockpit canopy handle (+90° X pitch maps local -Z straight UP)
                    rPos = new V3(0.0f, -0.18f, -0.46f);
                    rRot = RigMath.Identity;
                    jHandPos = HandClosedRight;
                    jRideR = true;
                    hRot = RigMath.FromUnityEulerDeg(-38f - rootPitch * 0.35f, Math.Clamp(-rootRoll * 0.75f, -36f, 36f), -rootRoll * 0.2f);
                }
                else
                {
                    lPos = new V3(-0.42f, -0.08f, 0.06f);
                    rPos = new V3(0.42f, -0.08f, 0.06f);
                    hRot = RigMath.FromUnityEulerDeg(-52f, 0f, 0f);
                }
            }
            else if (hasTailFin && rank == k - 1)
            {
                // Vertical tail stabilizer with active rudder head
                localOff = new V3(0f, 0.45f, -0.65f - (fuselageCount - 1) * 0.55f);
                localRot = RigMath.FromUnityEulerDeg(-10f, 0f, 0f);
                lPos = new V3(-0.18f, 0.56f, -0.18f);
                rPos = new V3(0.18f, -0.24f, -0.18f);
                hRot = RigMath.FromUnityEulerDeg(-20f, Math.Clamp(-rootRoll * 0.65f, -30f, 30f), 0f);
            }
            else if (hasRearStabs && rank >= wingEnd && rank < k - 1)
            {
                // Twin rear horizontal tailplanes acting as live elevators
                float side = ((rank - wingEnd) == 0) ? -1f : 1f;
                localOff = new V3(side * 0.62f, 0.05f, -0.68f - (fuselageCount - 1) * 0.55f);
                localRot = RigMath.FromUnityEulerDeg(90f, side * 14f, 0f);
                lRot = RigMath.FromUnityEulerDeg(rootPitch * 0.9f, 0f, 0f);
                rRot = RigMath.FromUnityEulerDeg(rootPitch * 0.9f, 0f, 0f);
                hRot = RigMath.FromUnityEulerDeg(-48f, side * 10f, 0f);
            }
            else
            {
                // Swept delta wings with live differential ailerons
                int w = rank - wingStart;
                float side = (w % 2 == 0) ? -1f : 1f;
                int spanStep = (w / 2) + 1;
                localOff = new V3(side * (spanStep * 0.78f), 0f, 0.15f - spanStep * 0.44f);
                localRot = RigMath.FromUnityEulerDeg(90f, side * 18f, 0f);
                float aileronY = side * rootRoll * 0.004f;
                lPos = new V3(-0.98f, aileronY, -0.10f);
                rPos = new V3(0.98f, -aileronY, -0.10f);
                lRot = RigMath.FromUnityEulerDeg(side * rootRoll * 0.75f, 0f, 0f);
                rRot = RigMath.FromUnityEulerDeg(-side * rootRoll * 0.75f, 0f, 0f);
                hRot = RigMath.FromUnityEulerDeg(-50f, side * 12f, 0f);
            }

            V3 wOff = RigMath.Rotate(jetRot, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, rootPos.y + wOff.y, rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(jetRot, localRot)),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = rootYaw,
                HandPosition = jHandPos,
                RideRightGrabbable = jRideR
            };
        }
    }

    // Mode 19: Rolling Giant Wheel / Vertical Ferris Wheel (rolls over ground with joystick)

    private void UpdateRollingWheel(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        int k = active.Count;
        float wheelR = Math.Clamp((k * 0.68f) / (float)(2.0 * Math.PI), 0.78f, 2.8f);
        float centerY = groundY + wheelR;

        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, centerY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            wheelAngle = 0f;
        }

        V3 before = rootPos;
        SteerGroundRoot(anchorPos, centerY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 0.4f, slither: false, circleTargetWhenIdle: !joyOnly, now: now);
        float traveled = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (joyOnly)
        {
            if (traveled > 0.002f) wheelAngle += traveled / wheelR;
        }
        else
        {
            wheelAngle += Math.Max(traveled / wheelR, 1.8f * dt);
        }

        Q4 facing = RigMath.FromYawDeg(rootYaw);
        for (int rank = 0; rank < k; rank++)
        {
            float rimAng = wheelAngle + (float)(Math.PI * 2.0 * rank / k);
            V3 localRim = new(0f, (float)Math.Sin(rimAng) * wheelR, (float)Math.Cos(rimAng) * wheelR);
            float tangPitchDeg = (float)(rimAng * 180.0 / Math.PI) + 90f;
            V3 wOff = RigMath.Rotate(facing, localRim);
            float minSlotY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY) + 0.20f;

            float rimFlex = (float)Math.Sin(rimAng);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(rootPos.y + wOff.y, minSlotY), rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, RigMath.FromUnityEulerDeg(tangPitchDeg, 0f, 0f))),
                HeadRot = RigMath.FromUnityEulerDeg(-36f + (float)Math.Cos(rimAng) * 14f, 0f, 0f),
                LHandPos = new V3(-0.94f, 0f, rimFlex * 0.08f),
                LHandRot = RigMath.FromUnityEulerDeg(0f, 0f, rimFlex * 28f),
                RHandPos = new V3(0.94f, 0f, -rimFlex * 0.08f),
                RHandRot = RigMath.FromUnityEulerDeg(0f, 0f, -rimFlex * 28f),
                Yaw = rootYaw
            };
        }
    }

    // Mode 20: Articulated Spider / Scorpion Walker (tripod crawling legs + overhead tail)

    private void UpdateSpiderScorpion(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        float thoraxSurfY = SampleSlotSurfaceY(s, active[0].Slot, surfaceY);
        groundY = thoraxSurfY + 0.26f;
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.3f, groundY, anchorPos.z + anchorFwd.z * 2.3f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.2f, slither: false);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        float amp = moveBlend;
        int k = active.Count;
        int tailCount = k >= 7 ? 2 : (k >= 3 ? 1 : 0);
        bool hasAbdomen = k >= 8;
        int legStart = 1 + (hasAbdomen ? 1 : 0) + tailCount;
        double strikeCycle = now % 2.4;
        float strike = strikeCycle < 0.35 ? (float)Math.Sin((strikeCycle / 0.35) * Math.PI) : 0f;

        for (int rank = 0; rank < k; rank++)
        {
            V3 localOff;
            Q4 localRot;
            Q4 hRot = RigMath.Identity;
            V3 lPos = DefaultL;
            V3 rPos = DefaultR;
            Q4 lRot = RigMath.Identity;
            Q4 rRot = RigMath.Identity;
            float placedYOverride = float.NaN;

            if (rank == 0)
            {
                // Thorax / menacing scanning head + wide snapping pincers
                localOff = new V3(0f, 0.12f, 0.25f);
                localRot = RigMath.FromUnityEulerDeg(85f, 0f, 0f);
                float snap = (float)Math.Sin(now * 8.0) * 0.22f * (0.25f + 0.75f * amp);
                lPos = new V3(-0.72f + snap, -0.30f, 0.65f + strike * 0.32f);
                rPos = new V3(0.72f - snap, -0.30f, 0.65f + strike * 0.32f);
                lRot = RigMath.FromUnityEulerDeg(-25f, 20f + snap * 80f, 0f);
                rRot = RigMath.FromUnityEulerDeg(-25f, -(20f + snap * 80f), 0f);
                hRot = RigMath.FromUnityEulerDeg(-46f + (float)Math.Sin(now * 6.4) * 8f, (float)Math.Sin(now * 3.2) * 24f, 0f);
            }
            else if (hasAbdomen && rank == 1)
            {
                // Armored rear abdomen connecting thorax to tail
                localOff = new V3(0f, 0.16f, -0.38f);
                localRot = RigMath.FromUnityEulerDeg(82f, 0f, 0f);
                lPos = new V3(-0.36f, -0.22f, 0.10f);
                rPos = new V3(0.36f, -0.22f, 0.10f);
                hRot = RigMath.FromUnityEulerDeg(-22f, 0f, 0f);
            }
            else if (rank < legStart)
            {
                // Scaled arching scorpion tail curling forward over thorax
                int ti = rank - (1 + (hasAbdomen ? 1 : 0));
                float tNorm = tailCount > 1 ? ti / (float)(tailCount - 1) : 0.6f;
                float stingWave = (float)Math.Sin(now * 4.5 + ti * 0.5);
                float stingBob = stingWave * 10f;
                localOff = new V3(0f, 0.62f + tNorm * 0.68f, -0.78f + tNorm * 0.58f);
                localRot = RigMath.FromUnityEulerDeg(-98f - tNorm * 58f + stingBob, 0f, 0f);
                hRot = RigMath.FromUnityEulerDeg(-35f - tNorm * 25f, 0f, 0f);
                if (ti == tailCount - 1)
                {
                    float thrust = (float)Math.Sin(now * 4.5) * 0.14f + strike * 0.48f;
                    lPos = new V3(-0.16f, -0.35f - strike * 0.18f, 0.68f + thrust);
                    rPos = new V3(0.16f, -0.35f - strike * 0.18f, 0.68f + thrust);
                    lRot = RigMath.FromUnityEulerDeg(-40f - strike * 55f, 0f, 0f);
                    rRot = RigMath.FromUnityEulerDeg(-40f - strike * 55f, 0f, 0f);
                }
                else
                {
                    lPos = new V3(-0.24f, -0.45f, 0.35f);
                    rPos = new V3(0.24f, -0.45f, 0.35f);
                }
            }
            else
            {
                // Alternating tripod flanking spider legs (outstretched claws, grounded on per-slot terrain!)
                int legIdx = rank - legStart;
                float side = (legIdx % 2 == 0) ? -1f : 1f;
                int pair = legIdx / 2;
                float tripodPhase = movePhase * 3.5f + (((legIdx + pair) % 2 == 0) ? 0f : (float)Math.PI);
                float stepY = Math.Max(0f, (float)Math.Sin(tripodPhase)) * 0.28f * amp;
                float stepZ = (float)Math.Cos(tripodPhase) * 0.32f * amp;

                float legSurfY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
                placedYOverride = legSurfY + 0.20f + stepY;
                localOff = new V3(side * 0.92f, 0.0f, 0.35f - pair * 0.58f + stepZ);
                localRot = RigMath.FromUnityEulerDeg(86f, side * (62f + pair * 14f), 0f);
                lPos = new V3(-0.86f, -0.22f + stepY, 0.35f + stepZ * 0.5f);
                rPos = new V3(0.86f, -0.22f + stepY, 0.35f - stepZ * 0.5f);
                lRot = RigMath.FromUnityEulerDeg(25f - stepY * 120f, 0f, side * 25f);
                rRot = RigMath.FromUnityEulerDeg(25f - stepY * 120f, 0f, side * 25f);
                hRot = RigMath.FromUnityEulerDeg(-24f, side * 28f, 0f);
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            float outY = float.IsNaN(placedYOverride) ? (rootPos.y + wOff.y) : placedYOverride;
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, outY, rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, localRot)),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = rootYaw
            };
        }
    }

    // Mode 21: Caterpillar Tank Treads (rolling vertical tread loop driven by joystick)

    private void UpdateTankTreads(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, groundY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            treadProgress = 0f;
        }

        V3 before = rootPos;
        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.0f, slither: false);
        float traveled = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (joyOnly)
        {
            if (traveled > 0.002f) treadProgress += traveled;
        }
        else
        {
            treadProgress += Math.Max(traveled, 1.4f * dt);
        }

        int k = active.Count;
        int turretCount = k >= 4 ? (k >= 10 ? 2 : 1) : 0;
        int treadCount = Math.Max(1, k - turretCount);
        float rCurve = 0.44f;
        float straight = Math.Clamp(0.55f + treadCount * 0.22f, 0.85f, 2.8f);
        float perim = 2f * straight + 2f * (float)(Math.PI * rCurve);
        Q4 facing = RigMath.FromYawDeg(rootYaw);

        for (int rank = 0; rank < k; rank++)
        {
            if (rank < turretCount)
            {
                // Armored tank turret (scanning commander head) & forward recoiling cannon
                bool isCannon = rank == 1;
                float recoilWave = Math.Max(0f, (float)Math.Sin(phase * 2.1f));
                float recoil = recoilWave * recoilWave * 0.18f;
                V3 tLocal = isCannon ? new V3(0f, rCurve * 2f + 0.56f, 0.82f - recoil * 0.5f) : new V3(0f, rCurve * 2f + 0.52f, 0f);
                Q4 tRot = isCannon ? RigMath.FromUnityEulerDeg(90f, 0f, 0f) : RigMath.Identity;
                Q4 tHead = isCannon
                    ? RigMath.FromUnityEulerDeg(-40f, 0f, 0f)
                    : RigMath.FromUnityEulerDeg(-6f, (float)Math.Sin(phase * 1.15f) * 38f, 0f);
                V3 twOff = RigMath.Rotate(facing, tLocal);
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + twOff.x, rootPos.y + twOff.y, rootPos.z + twOff.z),
                    BodyRot = RigMath.Normalize(RigMath.Mul(facing, tRot)),
                    HeadRot = tHead,
                    LHandPos = isCannon ? new V3(-0.16f, -0.12f, 0.78f - recoil) : new V3(-0.68f, -0.14f, 0.42f),
                    LHandRot = RigMath.Identity,
                    RHandPos = isCannon ? new V3(0.16f, -0.12f, 0.78f - recoil) : new V3(0.14f, 0.28f, -0.18f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw,
                    HandPosition = !isCannon ? HandClosedRight : 0,
                    RideRightGrabbable = !isCannon
                };
                continue;
            }

            int trIdx = rank - turretCount;
            float sDist = (treadProgress + perim * trIdx / treadCount) % perim;
            if (sDist < 0f) sDist += perim;

            float ly, lz, pitchDeg;
            float halfS = straight * 0.5f;
            float halfCurve = (float)(Math.PI * rCurve);

            if (sDist < straight)
            {
                // Top run moving forward (+Z)
                lz = -halfS + sDist;
                ly = rCurve * 2f;
                pitchDeg = 90f;
            }
            else if (sDist < straight + halfCurve)
            {
                // Front roller arc looping down
                float a = (sDist - straight) / rCurve; // 0.. PI
                lz = halfS + (float)Math.Sin(a) * rCurve;
                ly = rCurve + (float)Math.Cos(a) * rCurve;
                pitchDeg = 90f + (float)(a * 180.0 / Math.PI);
            }
            else if (sDist < 2f * straight + halfCurve)
            {
                // Bottom ground run returning (-Z)
                lz = halfS - (sDist - straight - halfCurve);
                ly = 0f;
                pitchDeg = 270f;
            }
            else
            {
                // Rear roller arc climbing back up
                float a = (sDist - 2f * straight - halfCurve) / rCurve; // 0.. PI
                lz = -halfS - (float)Math.Sin(a) * rCurve;
                ly = rCurve - (float)Math.Cos(a) * rCurve;
                pitchDeg = 270f + (float)(a * 180.0 / Math.PI);
            }

            V3 wOff = RigMath.Rotate(facing, new V3(0f, ly, lz));
            float slotFloor = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY) + 0.20f;
            float outY = ly < 0.05f ? slotFloor : Math.Max(rootPos.y + wOff.y, slotFloor);
            bool trRideR = turretCount == 0 && rank == 0;
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, outY, rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, RigMath.FromUnityEulerDeg(pitchDeg, 0f, 0f))),
                HeadRot = RigMath.FromUnityEulerDeg(-30f, 0f, 0f),
                LHandPos = new V3(-0.84f, 0f, 0.10f),
                LHandRot = RigMath.FromUnityEulerDeg(90f, 0f, 0f),
                RHandPos = new V3(0.84f, 0f, 0.10f),
                RHandRot = RigMath.FromUnityEulerDeg(90f, 0f, 0f),
                Yaw = rootYaw,
                HandPosition = trRideR ? HandClosedBoth : 0,
                RideLeftGrabbable = trRideR,
                RideRightGrabbable = trRideR
            };
        }
    }

    // Mode 22: Spinning UFO / Flying Saucer (disk above target at adjustable height + beam core)

    private void UpdateSpinningUfo(
        List<Bot> active, V3 anchorPos, float airY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x, airY, anchorPos.z);
            rootYaw = 0f;
        }

        if (joyOnly)
        {
            if (hasJoy)
            {
                float spd = walkSpd * 1.4f;
                rootPos = new V3(
                    Math.Clamp(rootPos.x + joyUnit.x * joyMag * spd * dt, -900f, 900f),
                    Math.Clamp(Math.Max(groundY + 0.6f, rootPos.y + stickMud * spd * dt), -900f, 900f),
                    Math.Clamp(rootPos.z + joyUnit.z * joyMag * spd * dt, -900f, 900f));
                if (Math.Abs(turnX) > 0.01f)
                    rootYaw = (rootYaw + turnX * 135f * dt) % 360f;
            }
        }
        else
        {
            V3 desired = new(anchorPos.x, airY + 0.18f * (float)Math.Sin(now * 2.2), anchorPos.z);
            rootPos = RigMath.Lerp(rootPos, desired, 1f - (float)Math.Exp(-12.0 * dt));
        }

        int k = active.Count;
        bool hasCore = k >= 3;
        bool hasDome = k >= 5;
        int outerRimStart = (hasCore ? 1 : 0) + (hasDome ? 1 : 0);
        int innerRingCount = k >= 11 ? 3 : 0;
        int rimCount = Math.Max(1, k - outerRimStart - innerRingCount);
        float rimR = Math.Clamp((rimCount * 0.74f) / (float)(2.0 * Math.PI), 1.05f, Math.Max(3.6f, orbitR));
        double diskSpin = now * Math.Max(3.5, orbitSpd * 1.15);

        for (int rank = 0; rank < k; rank++)
        {
            if (hasCore && rank == 0)
            {
                float beamBob = (float)Math.Sin(now * 4.5) * 0.55f;
                float coreYaw = (float)((now * 220.0) % 360.0);
                float beamPulse = 0.62f + 0.28f * (float)Math.Sin(now * 5.0);
                bool coreRideR = !hasDome;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x, rootPos.y - 0.85f + beamBob, rootPos.z),
                    BodyRot = RigMath.FromUnityEulerDeg(180f, coreYaw, 0f),
                    HeadRot = RigMath.FromUnityEulerDeg(15f, (float)Math.Sin(now * 4.0) * 32f, 0f),
                    LHandPos = new V3(-beamPulse, -0.50f, 0f),
                    LHandRot = RigMath.FromUnityEulerDeg((float)Math.Sin(now * 5.0) * 28f, 0f, -20f),
                    RHandPos = coreRideR ? new V3(0.24f, -0.18f, 0.22f) : new V3(beamPulse, -0.50f, 0f),
                    RHandRot = coreRideR ? RigMath.Identity : RigMath.FromUnityEulerDeg(-(float)Math.Sin(now * 5.0) * 28f, 0f, 20f),
                    Yaw = coreYaw,
                    HandPosition = coreRideR ? HandClosedRight : 0,
                    RideRightGrabbable = coreRideR
                };
            }
            else if (hasDome && rank == 1)
            {
                // Top glass-dome alien pilot riding above saucer disk scanning & tapping console (+ closed ride seat handle)
                float domeYaw = (float)((now * 140.0) % 360.0);
                float tap = (float)Math.Sin(now * 7.0) * 0.08f;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x, rootPos.y + 0.58f, rootPos.z),
                    BodyRot = RigMath.FromYawDeg(domeYaw),
                    HeadRot = RigMath.FromUnityEulerDeg(20f + (float)Math.Sin(now * 3.5) * 10f, (float)Math.Sin(now * 2.1) * 32f, 0f),
                    LHandPos = new V3(-0.34f, -0.18f + tap, 0.30f),
                    LHandRot = RigMath.FromUnityEulerDeg(-20f, 0f, 0f),
                    RHandPos = new V3(0.12f, 0.14f, 0.28f),
                    RHandRot = RigMath.Identity,
                    Yaw = domeYaw,
                    HandPosition = HandClosedRight,
                    RideRightGrabbable = true
                };
            }
            else if (innerRingCount > 0 && rank >= outerRimStart && rank < outerRimStart + innerRingCount)
            {
                int inIdx = rank - outerRimStart;
                double ang = -diskSpin * 1.25 + Math.PI * 2.0 * inIdx / innerRingCount;
                float yawOut = (float)(ang * 180.0 / Math.PI);
                float inR = Math.Max(0.68f, rimR * 0.52f);
                float finY = (float)Math.Sin(now * 6.0 + inIdx) * 0.14f;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + (float)Math.Sin(ang) * inR, rootPos.y + 0.24f, rootPos.z + (float)Math.Cos(ang) * inR),
                    BodyRot = FaceDownYawRot(yawOut, pitchBiasDeg: 0f, rollDeg: 0f),
                    HeadRot = RigMath.FromUnityEulerDeg(-25f + finY * 40f, 0f, finY * 32f),
                    LHandPos = new V3(-0.92f, finY, 0.1f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.92f, -finY, 0.1f),
                    RHandRot = RigMath.Identity,
                    Yaw = yawOut
                };
            }
            else
            {
                int rimIdx = rank - outerRimStart - innerRingCount;
                double ang = diskSpin + Math.PI * 2.0 * rimIdx / rimCount;
                float yawOut = (float)(ang * 180.0 / Math.PI);
                float tilt = (float)Math.Sin(now * 3.0) * 6f;
                float finY = (float)Math.Sin(now * 6.0 + rimIdx) * 0.14f;
                bool ufoRimRideR = !hasCore && !hasDome && rank == 0;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + (float)Math.Sin(ang) * rimR, rootPos.y, rootPos.z + (float)Math.Cos(ang) * rimR),
                    BodyRot = FaceDownYawRot(yawOut, pitchBiasDeg: tilt, rollDeg: 0f),
                    HeadRot = RigMath.FromUnityEulerDeg(-25f + tilt, 0f, tilt * 0.8f),
                    LHandPos = new V3(-0.98f, finY, 0.1f),
                    LHandRot = RigMath.Identity,
                    RHandPos = ufoRimRideR ? new V3(0.24f, 0.10f, -0.35f) : new V3(0.98f, -finY, 0.1f),
                    RHandRot = RigMath.Identity,
                    Yaw = yawOut,
                    HandPosition = ufoRimRideR ? HandClosedRight : 0,
                    RideRightGrabbable = ufoRimRideR
                };
            }
        }
    }

    // Mode 23: Articulated Inchworm (compress-arch-extend cycle, joystick-steerable)

    private void UpdateInchworm(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, groundY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            spineTrail.Clear();
            V3 back = ForwardFromYaw(rootYaw + 180f);
            for (int i = 0; i < 60; i++)
                spineTrail.Add(new V3(rootPos.x + back.x * (i * 0.14f), groundY, rootPos.z + back.z * (i * 0.14f)));
        }

        // Inchworm surges and arches strictly while moving; rests flat with rank 0 leading when stopped.
        float cycle = movePhase * 1.9f;
        float surge = (joyOnly && !hasJoy) ? 1.0f : Math.Max(0.28f, 0.5f + 0.5f * (float)Math.Sin(cycle));
        V3 before = rootPos;
        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * surge * 1.15f, dt, stopDist: 1.0f, slither: false);
        float moved = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (moved > 0.003f)
            PushSpineSample(rootPos);

        float archAmt = Math.Max(0f, -(float)Math.Sin(movePhase * 1.9f)) * moveBlend;
        int k = active.Count;
        float spacing = 0.66f - 0.24f * archAmt;
        V3 prevPos = rootPos;
        for (int rank = 0; rank < k; rank++)
        {
            float tNorm = k > 1 ? (rank / (float)(k - 1)) : 0f;
            float archY = (float)Math.Sin(tNorm * Math.PI) * 0.95f * archAmt;
            float archSlope = (float)Math.Cos(tNorm * Math.PI) * 58f * archAmt;

            V3 segPos;
            float segYaw;
            if (rank == 0)
            {
                segPos = rootPos;
                segYaw = rootYaw;
            }
            else
            {
                var (sp, sDir) = SampleSpineAtDistance(rank * spacing, ForwardFromYaw(rootYaw));
                segPos = sp;
                float dx = prevPos.x - segPos.x;
                float dz = prevPos.z - segPos.z;
                segYaw = (dx * dx + dz * dz > 0.0004f) ? YawDegFrom(new V3(dx, 0f, dz)) : YawDegFrom(sDir);
            }
            prevPos = segPos;
            float segBaseY = SampleSlotSurfaceY(s, active[rank].Slot, groundY - 0.20f) + 0.20f;

            V3 iLPos, iRPos;
            Q4 iLRot = RigMath.Identity, iRRot = RigMath.Identity;
            Q4 iHead;
            if (rank == 0)
            {
                float probe = (float)Math.Sin(cycle) * 0.22f * moveBlend;
                iLPos = new V3(-0.46f, -0.22f + Math.Max(0f, probe) * 0.4f, 0.34f + probe);
                iRPos = new V3(0.46f, -0.22f + Math.Max(0f, -probe) * 0.4f, 0.34f - probe);
                iLRot = RigMath.FromUnityEulerDeg(probe * 90f, 0f, -18f);
                iRRot = RigMath.FromUnityEulerDeg(-probe * 90f, 0f, 18f);
                iHead = RigMath.FromUnityEulerDeg(-50f + (float)Math.Sin(cycle) * 14f * moveBlend, (float)Math.Sin(cycle * 0.5f) * 20f * moveBlend, 0f);
            }
            else
            {
                float gripY = -0.25f + archAmt * 0.14f;
                iLPos = new V3(-0.64f, gripY, 0.26f - archAmt * 0.12f);
                iRPos = new V3(0.64f, gripY, 0.26f - archAmt * 0.12f);
                iLRot = RigMath.FromUnityEulerDeg(archAmt * 28f, 0f, -18f);
                iRRot = RigMath.FromUnityEulerDeg(archAmt * 28f, 0f, 18f);
                iHead = RigMath.FromUnityEulerDeg(-archSlope * 0.55f, 0f, 0f);
            }

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(segPos.x, segBaseY + archY, segPos.z),
                BodyRot = FaceDownYawRot(segYaw, pitchBiasDeg: -archSlope, rollDeg: 0f),
                HeadRot = iHead,
                LHandPos = iLPos,
                LHandRot = iLRot,
                RHandPos = iRPos,
                RHandRot = iRRot,
                Yaw = segYaw
            };
        }
    }

    // Mode 24: Human Pyramid / Cheerleader Tower (multi-row stacked triangle)

    private void UpdateHumanPyramid(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.5f, groundY, anchorPos.z + anchorFwd.z * 2.5f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 2.2f, slither: false);
        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float faceYaw = joyOnly ? rootYaw : YawDegFrom(new V3(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z));

        int k = active.Count;
        int rows = 1;
        while (rows * (rows + 1) / 2 < k) rows++;

        int idx = 0;
        const float colSpacing = 0.78f;
        const float rowHeight = 0.82f;
        for (int row = 0; row < rows && idx < k; row++)
        {
            int maxInRow = rows - row;
            int countInRow = Math.Min(maxInRow, k - idx);
            bool isTop = (row == rows - 1) || (idx + countInRow >= k && countInRow == 1);

            for (int col = 0; col < countInRow; col++)
            {
                float y = row == 0
                    ? SampleSlotSurfaceY(s, active[idx].Slot, surfaceY) + StandingRigHeight
                    : rootPos.y + row * rowHeight;
                float xOff = (col - (countInRow - 1) * 0.5f) * colSpacing;
                V3 pos = new(rootPos.x + right.x * xOff, y, rootPos.z + right.z * xOff);

                float wave = (float)Math.Sin(phase * 7.0f + idx * 0.5f);
                V3 lPos = isTop
                    ? new V3(-0.62f, 0.48f + wave * 0.14f, 0.12f)
                    : new V3(-0.68f, -0.18f, 0.24f);
                V3 rPos = isTop
                    ? new V3(0.62f, 0.48f - wave * 0.14f, 0.12f)
                    : new V3(0.68f, -0.18f, 0.24f);
                Q4 headRot = isTop
                    ? RigMath.FromUnityEulerDeg(-18f, wave * 18f, 0f)
                    : RigMath.FromUnityEulerDeg(-4f, (float)Math.Sin(phase * 2.5f + idx) * 10f, 0f);
                float sway = isTop ? wave * 8f : (float)Math.Sin(phase * 2.5f) * 2.5f;

                slotPoses[active[idx].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = pos,
                    BodyRot = RigMath.FromUnityEulerDeg(0f, faceYaw, sway),
                    HeadRot = headRot,
                    LHandPos = lPos,
                    LHandRot = RigMath.FromUnityEulerDeg(isTop ? -45f : 20f, 0f, isTop ? 25f : -15f),
                    RHandPos = rPos,
                    RHandRot = RigMath.FromUnityEulerDeg(isTop ? -45f : 20f, 0f, isTop ? -25f : 15f),
                    Yaw = faceYaw
                };
                idx++;
            }
        }
    }

    // Mode 25: Conveyor Belt / Human Escalator (flat row + rotating arm rollers)

    private void UpdateConveyorBelt(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float groundY, float yOffset,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, groundY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(anchorFwd);
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 2.0f, slither: false);
        V3 fwd = ForwardFromYaw(rootYaw);
        int k = active.Count;
        const float spacing = 0.72f;
        float beltTravel = (phase * 1.15f) % Math.Max(1, k);

        for (int rank = 0; rank < k; rank++)
        {
            float cyc = (rank + beltTravel) % Math.Max(1, k);
            float centered = cyc - (k - 1) * 0.5f;
            float segFloor = SampleSlotSurfaceY(s, active[rank].Slot, groundY - 0.20f) + 0.20f;
            V3 pos = new(
                rootPos.x + fwd.x * (centered * spacing),
                segFloor,
                rootPos.z + fwd.z * (centered * spacing));

            float cp = phase * 9.0f - rank * 0.9f;
            float armY = 0.12f + (float)Math.Sin(cp) * 0.28f;
            float armZ = 0.25f + (float)Math.Cos(cp) * 0.34f;
            float armPitch = -(float)Math.Sin(cp) * 70f;

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = FaceDownYawRot(rootYaw, pitchBiasDeg: 0f, rollDeg: 0f),
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.34f, armY, armZ),
                LHandRot = RigMath.FromUnityEulerDeg(armPitch, 0f, 0f),
                RHandPos = new V3(0.34f, armY, armZ),
                RHandRot = RigMath.FromUnityEulerDeg(armPitch, 0f, 0f),
                Yaw = rootYaw
            };
        }
    }

    // Mode 26: Tornado / Vortex Funnel (conical upward spinning spiral)

    private void UpdateTornadoVortex(
        List<Bot> active, V3 anchorPos, float groundY, float yOffset,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float orbitSpd, float orbitR, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x, groundY, anchorPos.z);
            rootYaw = 0f;
        }

        if (joyOnly)
        {
            SteerGroundRoot(anchorPos, groundY, true, joyUnit, joyMag, hasJoy, walkSpd * 1.15f, dt, stopDist: 0.2f, slither: false);
        }
        else
        {
            phase += dt * 1.15f;
            float alpha = 1f - (float)Math.Exp(-3.5 * dt);
            rootPos = new V3(
                LerpFloat(rootPos.x, anchorPos.x, alpha),
                LerpFloat(rootPos.y, groundY, alpha),
                LerpFloat(rootPos.z, anchorPos.z, alpha));
        }

        int k = active.Count;
        float funnelHeight = Math.Max(2.5f, 4.0f + yOffset);
        float maxRadius = Math.Max(1.8f, orbitR);
        float speedMul = Math.Max(0.4f, orbitSpd / 6.0f);

        for (int rank = 0; rank < k; rank++)
        {
            float t = k > 1 ? (float)rank / (k - 1) : 0.45f;
            float y = rootPos.y + t * funnelHeight;
            float rad = 0.55f + t * (maxRadius - 0.55f);
            float ang = phase * (4.5f - t * 1.4f) * speedMul + rank * 1.35f;

            float x = rootPos.x + (float)Math.Cos(ang) * rad;
            float z = rootPos.z + (float)Math.Sin(ang) * rad;
            float tangentYaw = (float)(Math.Atan2((float)Math.Cos(ang), -(float)Math.Sin(ang)) * 180.0 / Math.PI);
            float leanOut = 22f + t * 15f;

            float vWave = (float)Math.Sin(phase * 5.0f + rank) * 0.20f;
            float wristRoll = (float)Math.Sin(phase * 6.0f + rank) * 28f;
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(x, y, z),
                BodyRot = RigMath.FromUnityEulerDeg(10f, tangentYaw, leanOut),
                HeadRot = RigMath.FromUnityEulerDeg(-10f, (float)Math.Sin(phase * 4f + rank) * 20f, 0f),
                LHandPos = new V3(-0.86f, 0.22f + vWave, 0.14f),
                LHandRot = RigMath.FromUnityEulerDeg(wristRoll, 0f, 30f),
                RHandPos = new V3(0.86f, 0.22f - vWave, 0.14f),
                RHandRot = RigMath.FromUnityEulerDeg(-wristRoll, 0f, -30f),
                Yaw = tangentYaw
            };
        }
    }

    // Mode 27: Bouncing Bowling Pins / Domino Chain (cascade topple & reset)

    private void UpdateDominoChain(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.0f, groundY, anchorPos.z + anchorFwd.z * 2.0f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            dominoTime = 0f;
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.8f, slither: false);
        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int k = active.Count;

        float distToHead = (float)Math.Sqrt(
            (anchorPos.x - rootPos.x) * (anchorPos.x - rootPos.x) +
            (anchorPos.z - rootPos.z) * (anchorPos.z - rootPos.z));
        dominoTime += dt * (distToHead < 2.2f ? 1.5f : 1.0f);
        float cycleDuration = Math.Max(4.2f, k * 0.24f + 2.8f);
        float cycleT = dominoTime % cycleDuration;

        for (int rank = 0; rank < k; rank++)
        {
            V3 basePos;
            if (k <= 3)
            {
                // Compact bowling-pin triangle
                float rowOff = rank == 0 ? 0f : 0.72f;
                float sideOff = rank == 0 ? 0f : (rank == 1 ? -0.45f : 0.45f);
                basePos = new V3(rootPos.x - fwd.x * rowOff + right.x * sideOff, rootPos.y, rootPos.z - fwd.z * rowOff + right.z * sideOff);
            }
            else
            {
                // Snaking domino chain
                float sCurve = (float)Math.Sin(rank * 0.62f) * 0.52f;
                float along = rank * 0.72f;
                basePos = new V3(rootPos.x - fwd.x * along + right.x * sCurve, rootPos.y, rootPos.z - fwd.z * along + right.z * sCurve);
            }

            float triggerAt = 0.4f + rank * 0.18f;
            float localT = cycleT - triggerAt;
            float fallFrac = 0f;
            float hopY = 0f;
            if (localT >= 0f && localT < 0.35f)
            {
                float u = localT / 0.35f;
                fallFrac = u * u;
                hopY = (float)Math.Sin(u * Math.PI) * 0.18f;
            }
            else if (localT >= 0.35f && localT < 1.75f)
            {
                fallFrac = 1f;
                float settle = localT - 0.35f;
                hopY = settle < 0.22f ? (float)Math.Sin((settle / 0.22f) * Math.PI) * 0.10f : 0f;
            }
            else if (localT >= 1.75f && localT < 2.25f)
            {
                float u = (localT - 1.75f) / 0.50f;
                fallFrac = 1f - u;
            }

            float fallPitch = fallFrac * 88f;
            float wobble = fallFrac > 0.05f ? (float)Math.Sin(now * 16.0 + rank) * (1f - fallFrac) * 8f : 0f;
            float armSplay = 0.28f + fallFrac * 0.50f;
            float glanceBack = (rank > 0 && localT > -0.35f && localT < 0.05f)
                ? Math.Clamp(1f - Math.Abs(localT + 0.15f) / 0.20f, 0f, 1f) * ((rank % 2 == 0) ? 35f : -35f)
                : 0f;
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            float standY = slotSurf + StandingRigHeight;
            float fallenY = slotSurf + 0.20f;
            float y = standY + (fallenY - standY) * fallFrac + hopY;

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(basePos.x, y, basePos.z),
                BodyRot = RigMath.FromUnityEulerDeg(fallPitch, rootYaw, wobble),
                HeadRot = RigMath.FromUnityEulerDeg(-fallFrac * 25f, glanceBack, 0f),
                LHandPos = new V3(-armSplay, -0.10f + fallFrac * 0.35f, 0.20f),
                LHandRot = RigMath.FromUnityEulerDeg(fallFrac * -35f, 0f, fallFrac * -25f),
                RHandPos = new V3(armSplay, -0.10f + fallFrac * 0.35f, 0.20f),
                RHandRot = RigMath.FromUnityEulerDeg(fallFrac * -35f, 0f, fallFrac * 25f),
                Yaw = rootYaw
            };
        }
    }

    // Mode 28: Synchronized Stadium Mexican Wave

    private void UpdateStadiumWave(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, groundY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 2.2f, slither: false);
        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float faceYaw = joyOnly ? rootYaw : YawDegFrom(new V3(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z));

        int k = active.Count;
        const float spacing = 0.82f;
        for (int rank = 0; rank < k; rank++)
        {
            float sideOff = (rank - (k - 1) * 0.5f) * spacing;
            float w = (float)Math.Sin(phase * 4.5f - rank * 0.72f);
            float yOff = w >= 0f ? (w * w * 0.58f) : (w * 0.22f);
            float armY = w >= 0f ? (0.10f + w * 0.44f) : (-0.34f + w * 0.06f);
            float armX = w >= 0f ? 0.34f : 0.24f;
            float tilt = w >= 0f ? (-w * 14f) : (-w * 20f);
            float slotBaseY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY) + StandingRigHeight;

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + right.x * sideOff, slotBaseY + yOff, rootPos.z + right.z * sideOff),
                BodyRot = RigMath.FromUnityEulerDeg(tilt, faceYaw, 0f),
                HeadRot = RigMath.FromUnityEulerDeg(w >= 0f ? -26f * w : 18f * (-w), 0f, 0f),
                LHandPos = new V3(-armX, armY, 0.14f),
                LHandRot = RigMath.FromUnityEulerDeg(w >= 0f ? -65f * w : 15f, 0f, 0f),
                RHandPos = new V3(armX, armY, 0.14f),
                RHandRot = RigMath.FromUnityEulerDeg(w >= 0f ? -65f * w : 15f, 0f, 0f),
                Yaw = faceYaw
            };
        }
    }

    // Mode 29: Boxing / Sparring Bot Mode (tight circle, bob/weave, jabs & uppercuts)

    private void UpdateBoxingSpar(
        BotState s, List<Bot> active, V3 anchorPos, float surfaceY, float groundY, float orbitSpd, float orbitR, float dt)
    {
        phase += dt * Math.Max(0.8f, orbitSpd / 6.0f);
        int k = active.Count;
        float rad = Math.Clamp(orbitR * 0.45f, 1.15f, 1.75f);

        for (int rank = 0; rank < k; rank++)
        {
            float baseAng = (float)(Math.PI * 2.0 * rank / Math.Max(1, k));
            float ang = baseAng + phase * 0.72f;
            float p = phase * 5.6f + rank * 1.9f;
            float bob = Math.Abs((float)Math.Sin(p)) * 0.14f;
            float weave = (float)Math.Sin(p * 0.5f) * 10f;

            float x = anchorPos.x + (float)Math.Cos(ang) * rad;
            float z = anchorPos.z + (float)Math.Sin(ang) * rad;
            float faceYaw = YawDegFrom(new V3(anchorPos.x - x, 0f, anchorPos.z - z));

            int beat = ((int)Math.Floor(p * 0.55f)) % 4;
            float punchWave = (float)Math.Max(0.0, Math.Sin(p * 1.35f));
            punchWave *= punchWave;

            V3 lPos = new(-0.24f, 0.08f, 0.34f);
            V3 rPos = new(0.24f, 0.08f, 0.34f);
            float torsoTwist = 0f;

            if (beat == 0) // Left jab
            {
                lPos = new V3(-0.18f, 0.12f, 0.34f + punchWave * 0.44f);
                torsoTwist = -punchWave * 18f;
            }
            else if (beat == 1) // Right cross
            {
                rPos = new V3(0.18f, 0.12f, 0.34f + punchWave * 0.48f);
                torsoTwist = punchWave * 22f;
            }
            else if (beat == 2) // Left uppercut
            {
                lPos = new V3(-0.14f, 0.06f + punchWave * 0.36f, 0.34f + punchWave * 0.31f);
                torsoTwist = -punchWave * 14f;
            }
            else // Guard bob
            {
                lPos = new V3(-0.22f, 0.10f + bob * 0.4f, 0.36f);
                rPos = new V3(0.22f, 0.10f + bob * 0.4f, 0.36f);
            }

            float slotBaseY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY) + StandingRigHeight;
            Q4 bLRot = beat == 0 ? RigMath.FromUnityEulerDeg(0f, 0f, -punchWave * 75f) : (beat == 2 ? RigMath.FromUnityEulerDeg(-65f, 0f, -20f) : RigMath.Identity);
            Q4 bRRot = beat == 1 ? RigMath.FromUnityEulerDeg(0f, 0f, punchWave * 75f) : RigMath.Identity;
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(x, slotBaseY + bob, z),
                BodyRot = RigMath.FromUnityEulerDeg(8f, faceYaw + torsoTwist, weave),
                HeadRot = RigMath.FromUnityEulerDeg(-8f, -torsoTwist * 0.6f, -weave * 0.4f),
                LHandPos = lPos,
                LHandRot = bLRot,
                RHandPos = rPos,
                RHandRot = bRRot,
                Yaw = faceYaw
            };
        }
    }

    // Mode 48: Pirate Ship / Speedboat (captain, bowsprit, sail mast, & rowing oars)

    private void UpdatePirateShip(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, groundY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        float prevYaw = rootYaw;
        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.8f, slither: false);
        float yawDelta = Math.Clamp((rootYaw - prevYaw) / Math.Max(0.01f, dt), -120f, 120f);
        float wavePitch = (float)Math.Sin(phase * 2.2f) * 5f;
        float waveRoll = (float)Math.Sin(phase * 1.7f) * 4.5f;
        Q4 shipRot = RigMath.FromUnityEulerDeg(wavePitch, rootYaw, waveRoll);
        float oarAmp = 0.25f + 0.75f * moveBlend;
        float oarStroke = (float)Math.Sin(phase * 4.8f) * oarAmp;
        float oarLift = (float)Math.Cos(phase * 4.8f) * oarAmp;
        int k = active.Count;

        for (int rank = 0; rank < k; rank++)
        {
            V3 localOff;
            Q4 localRot;
            Q4 hRot;
            V3 lPos, rPos;
            Q4 lRot = RigMath.Identity, rRot = RigMath.Identity;
            int sHandPos = 0;
            bool sRideR = false;

            if (rank == 0)
            {
                // Captain at helm steering the wheel (+ closed rideable deck seat handle on both hands)
                localOff = new V3(0f, 0.58f, -0.35f);
                localRot = RigMath.Identity;
                float steer = Math.Clamp(yawDelta * 0.002f, -0.18f, 0.18f);
                lPos = new V3(-0.30f, -0.05f + steer, 0.44f);
                rPos = new V3(0.32f, 0.10f, 0.28f);
                lRot = RigMath.FromUnityEulerDeg(-25f, 0f, steer * 160f);
                rRot = RigMath.Identity;
                hRot = RigMath.FromUnityEulerDeg(-6f, (float)Math.Sin(now * 2.2) * 24f, 0f);
                sHandPos = HandClosedBoth;
                sRideR = true;
            }
            else if (rank == 1)
            {
                // Bowsprit / Figurehead cutting the waves at the prow
                localOff = new V3(0f, 0.24f, 0.92f);
                localRot = RigMath.FromUnityEulerDeg(52f, 0f, 0f);
                lPos = new V3(-0.82f, 0.06f, 0.22f);
                rPos = new V3(0.82f, 0.06f, 0.22f);
                hRot = RigMath.FromUnityEulerDeg(-28f, 0f, 0f);
            }
            else if (rank == 2)
            {
                // Main Mast & Billowing Sail high above deck
                float billow = 0.14f + (float)Math.Sin(phase * 3.0f) * 0.10f;
                localOff = new V3(0f, 0.95f, 0.12f);
                localRot = RigMath.Identity;
                lPos = new V3(-1.00f, 0.12f, billow);
                rPos = new V3(1.00f, 0.12f, billow);
                hRot = RigMath.FromUnityEulerDeg(-10f, (float)Math.Sin(now * 1.8) * 16f, 0f);
            }
            else
            {
                // Hull planks & synchronized rowing oars flanking left and right (dense 6-8 bot hull)
                int hullIdx = rank - 3;
                float side = (hullIdx % 2 == 0) ? -1f : 1f;
                int row = hullIdx / 2;
                float zOff = 0.44f - row * 0.52f;
                float sweepZ = oarStroke * 0.34f;
                float liftY = oarLift * 0.18f;
                localOff = new V3(side * 0.64f, 0.04f, zOff);
                localRot = RigMath.FromUnityEulerDeg(78f, side * 14f, side * 12f);
                lPos = new V3(-0.92f, liftY, sweepZ);
                rPos = new V3(0.92f, liftY, sweepZ);
                lRot = RigMath.FromUnityEulerDeg(oarLift * 35f, oarStroke * 28f, 0f);
                rRot = RigMath.FromUnityEulerDeg(oarLift * 35f, -oarStroke * 28f, 0f);
                hRot = RigMath.FromUnityEulerDeg(-22f, side * 24f, 0f);
            }

            V3 wOff = RigMath.Rotate(shipRot, localOff);
            float floorMin = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY) + 0.20f;
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(rootPos.y + wOff.y, floorMin), rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(shipRot, localRot)),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = rootYaw,
                HandPosition = sHandPos,
                RideLeftGrabbable = sRideR,
                RideRightGrabbable = sRideR
            };
        }
    }

    // Mode 49: Giant Gorilla Train / Subway (locomotive + linked cars + piston arms)

    private void UpdateGorillaTrain(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, groundY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            spineTrail.Clear();
            V3 back = ForwardFromYaw(rootYaw + 180f);
            for (int i = 0; i < 60; i++)
                spineTrail.Add(new V3(rootPos.x + back.x * (i * 0.16f), groundY, rootPos.z + back.z * (i * 0.16f)));
        }

        V3 before = rootPos;
        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.4f, slither: false);
        float moved = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (moved > 0.003f)
            PushSpineSample(rootPos);

        const float carSpacing = 0.82f;
        float amp = moveBlend;
        V3 prevPos = rootPos;
        for (int rank = 0; rank < active.Count; rank++)
        {
            V3 segPos;
            float segYaw;
            if (rank == 0)
            {
                segPos = rootPos;
                segYaw = rootYaw;
            }
            else
            {
                var (sp, sDir) = SampleSpineAtDistance(rank * carSpacing, ForwardFromYaw(rootYaw));
                segPos = sp;
                float dx = prevPos.x - segPos.x;
                float dz = prevPos.z - segPos.z;
                segYaw = (dx * dx + dz * dz > 0.0004f) ? YawDegFrom(new V3(dx, 0f, dz)) : YawDegFrom(sDir);
            }
            prevPos = segPos;

            float carY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY) + StandingRigHeight;
            float pistonAng = movePhase * 3.0f - rank * 0.45f;
            float chugY = Math.Abs((float)Math.Sin(pistonAng)) * 0.06f * amp;
            float rodY = (float)Math.Sin(pistonAng) * 0.20f * amp;
            float rodZ = (float)Math.Cos(pistonAng) * 0.28f * amp;

            Q4 bRot, hRot;
            V3 lPos, rPos;
            Q4 lRot, rRot;
            if (rank == 0)
            {
                bRot = RigMath.FromUnityEulerDeg(10f, segYaw, 0f);
                hRot = RigMath.FromUnityEulerDeg(-8f + (float)Math.Sin(pistonAng) * 8f * amp, 0f, 0f);
                lPos = new V3(-0.42f, -0.05f + rodY * 0.5f, 0.72f + rodZ * 0.4f);
                // Closed rideable locomotive cab handle
                rPos = new V3(0.28f, 0.16f, -0.22f);
                lRot = RigMath.FromUnityEulerDeg(-25f, 0f, 0f);
                rRot = RigMath.Identity;
            }
            else
            {
                float lookSide = (rank % 2 == 0) ? 28f : -28f;
                bRot = RigMath.FromUnityEulerDeg(0f, segYaw, (float)Math.Sin(pistonAng) * 4f * amp);
                hRot = RigMath.FromUnityEulerDeg(-4f, lookSide * (0.4f + 0.6f * amp), 0f);
                lPos = new V3(-0.72f, -0.18f + rodY, 0.14f + rodZ);
                // Closed rideable passenger car seat handle
                rPos = new V3(0.34f, 0.14f, 0.16f);
                lRot = RigMath.FromUnityEulerDeg(rodZ * 90f, 0f, -15f);
                rRot = RigMath.Identity;
            }

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(segPos.x, carY + chugY, segPos.z),
                BodyRot = bRot,
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = lRot,
                RHandPos = rPos,
                RHandRot = rRot,
                Yaw = segYaw,
                HandPosition = HandClosedBoth,
                RideLeftGrabbable = true,
                RideRightGrabbable = true
            };
        }
    }

    // Mode 50: Giant Slithering Cobra / Multi-Head Hydra (raised flared hood + coils)

    private void UpdateCobraHydra(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, groundY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            spineTrail.Clear();
            V3 back = ForwardFromYaw(rootYaw + 180f);
            for (int i = 0; i < 60; i++)
                spineTrail.Add(new V3(rootPos.x + back.x * (i * 0.14f), groundY, rootPos.z + back.z * (i * 0.14f)));
        }

        V3 before = rootPos;
        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.4f, slither: true);
        float moved = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (moved > 0.003f)
            PushSpineSample(rootPos);

        int k = active.Count;
        int headCount = k >= 10 ? 3 : (k >= 8 ? 2 : 1);
        bool hasNeck = k > headCount;
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        V3 prevPos = rootPos;

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            if (rank < headCount)
            {
                // Towering Cobra Hood (or fanned 2/3-head Hydra at 8+/10+ bots) with periodic lunge
                float fanOff = headCount == 1 ? 0f : (rank - (headCount - 1) * 0.5f) * 0.72f;
                float sway = (float)Math.Sin(now * 2.8 + rank * 1.4);
                float lungeRaw = Math.Max(0f, (float)Math.Sin(now * 1.6 + rank * 0.9));
                float lunge = lungeRaw * lungeRaw * lungeRaw * 0.36f;
                V3 localOff = new(fanOff + sway * 0.12f, 0.92f, 0.25f + lunge);
                V3 wOff = RigMath.Rotate(facing, localOff);
                float headYaw = rootYaw + (headCount == 1 ? 0f : (rank - (headCount - 1) * 0.5f) * 24f) + sway * 14f;

                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, slotSurf + localOff.y, rootPos.z + wOff.z),
                    BodyRot = RigMath.FromUnityEulerDeg(12f + lunge * 45f, headYaw, sway * 8f),
                    HeadRot = RigMath.FromUnityEulerDeg(-14f + lunge * 35f, sway * 20f, 0f),
                    LHandPos = new V3(-0.98f, 0.18f, 0.15f + lunge * 0.5f),
                    LHandRot = RigMath.FromUnityEulerDeg(-20f, -25f, 15f),
                    RHandPos = new V3(0.98f, 0.18f, 0.15f + lunge * 0.5f),
                    RHandRot = RigMath.FromUnityEulerDeg(-20f, 25f, -15f),
                    Yaw = headYaw
                };
            }
            else if (hasNeck && rank == headCount)
            {
                // Arched neck bridging grounded coils to the raised cobra hood
                V3 wOff = RigMath.Rotate(facing, new V3(0f, 0.52f, 0.05f));
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, slotSurf + wOff.y, rootPos.z + wOff.z),
                    BodyRot = RigMath.FromUnityEulerDeg(34f, rootYaw, 0f),
                    HeadRot = RigMath.FromUnityEulerDeg(-18f, 0f, 0f),
                    LHandPos = new V3(-0.62f, -0.05f, 0.18f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.62f, -0.05f, 0.18f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
            else
            {
                // Grounded slithering coils along spineTrail (+ rapid tail rattle at tip)
                int coilIdx = rank - headCount - (hasNeck ? 1 : 0) + 1;
                var (sp, sDir) = SampleSpineAtDistance(coilIdx * 0.68f, ForwardFromYaw(rootYaw));
                float dx = prevPos.x - sp.x;
                float dz = prevPos.z - sp.z;
                float segYaw = (dx * dx + dz * dz > 0.0004f) ? YawDegFrom(new V3(dx, 0f, dz)) : YawDegFrom(sDir);
                prevPos = sp;

                bool isTailTip = rank == k - 1;
                float rattle = isTailTip ? (float)Math.Sin(now * 28.0) * 0.24f : (float)Math.Sin(phase * 3.0f - coilIdx * 0.8f) * 0.08f * moveBlend;
                float armX = isTailTip ? 0.48f : 0.34f;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(sp.x, slotSurf + 0.20f, sp.z),
                    BodyRot = FaceDownYawRot(segYaw, pitchBiasDeg: 0f, rollDeg: rattle * 30f),
                    HeadRot = RigMath.FromUnityEulerDeg(-15f, rattle * 45f, 0f),
                    LHandPos = new V3(-armX, -0.14f, -0.22f + rattle),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(armX, -0.14f, -0.22f - rattle),
                    RHandRot = RigMath.Identity,
                    Yaw = segYaw
                };
            }
        }
    }

    // Mode 51: Monster Truck / Race Car (4 grounded spinning wheels + cab + hood + spoiler)

    private void UpdateMonsterTruck(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, groundY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            wheelAngle = 0f;
        }

        V3 before = rootPos;
        float prevYaw = rootYaw;
        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 1.15f, dt, stopDist: 1.6f, slither: false);
        float traveled = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        if (traveled > 0.002f)
            wheelAngle += traveled / 0.42f;
        float steerDeg = Math.Clamp((rootYaw - prevYaw) * 8f, -28f, 28f);
        float wheelPitchDeg = wheelAngle * (float)(180.0 / Math.PI);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;

        V3[] wheelCoords =
        {
            new(-0.88f, 0f, 0.72f),  // FL
            new(0.88f, 0f, 0.72f),   // FR
            new(-0.88f, 0f, -0.72f), // RL
            new(0.88f, 0f, -0.72f)   // RR
        };

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            if (rank < 4)
            {
                V3 lc = wheelCoords[rank];
                V3 wOff = RigMath.Rotate(facing, lc);
                float frontSteer = rank < 2 ? steerDeg : 0f;
                Q4 wRot = RigMath.Normalize(RigMath.Mul(facing, RigMath.FromUnityEulerDeg(wheelPitchDeg, frontSteer, 0f)));
                bool wheelRideR = k < 5 && rank == 0;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, slotSurf + 0.36f, rootPos.z + wOff.z),
                    BodyRot = wRot,
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.86f, 0f, 0f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.86f, 0f, 0f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw + frontSteer,
                    HandPosition = wheelRideR ? HandClosedBoth : 0,
                    RideLeftGrabbable = wheelRideR,
                    RideRightGrabbable = wheelRideR
                };
            }
            else if (rank == 4)
            {
                // Raised driver / cab gripping wheel (+ closed rideable passenger seat handle on both hands)
                V3 wOff = RigMath.Rotate(facing, new V3(0f, 0.86f, 0f));
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, rootSurfOr(slotSurf, 0.86f), rootPos.z + wOff.z),
                    BodyRot = facing,
                    HeadRot = RigMath.FromUnityEulerDeg(-4f, steerDeg * 1.2f, 0f),
                    LHandPos = new V3(-0.34f, -0.05f, 0.44f),
                    LHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, steerDeg),
                    RHandPos = new V3(0.26f, 0.10f, 0.16f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw,
                    HandPosition = HandClosedBoth,
                    RideLeftGrabbable = true,
                    RideRightGrabbable = true
                };
            }
            else if (rank == 5)
            {
                // Front hood / bullbar
                V3 wOff = RigMath.Rotate(facing, new V3(0f, 0.54f, 0.78f));
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, slotSurf + 0.54f, rootPos.z + wOff.z),
                    BodyRot = FaceDownYawRot(rootYaw, pitchBiasDeg: 0f, rollDeg: 0f),
                    HeadRot = RigMath.FromUnityEulerDeg(-35f, 0f, 0f),
                    LHandPos = new V3(-0.88f, -0.06f, 0.16f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.88f, -0.06f, 0.16f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
            else if (rank == 6)
            {
                // Rear spoiler / aero wing
                V3 wOff = RigMath.Rotate(facing, new V3(0f, 1.08f, -0.86f));
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, slotSurf + 1.08f, rootPos.z + wOff.z),
                    BodyRot = RigMath.Normalize(RigMath.Mul(facing, RigMath.FromUnityEulerDeg(-14f, 0f, 0f))),
                    HeadRot = RigMath.FromUnityEulerDeg(-20f, 0f, 0f),
                    LHandPos = new V3(-1.02f, 0.08f, -0.10f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(1.02f, 0.08f, -0.10f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
            else
            {
                // Extra bots: chassis & twin vibrating exhaust stacks
                int ex = rank - 7;
                float side = (ex % 2 == 0) ? -0.45f : 0.45f;
                int row = ex / 2;
                float vib = (float)Math.Sin(phase * 18.0f + ex) * 0.04f;
                V3 wOff = RigMath.Rotate(facing, new V3(side, 0.62f + row * 0.25f, -0.42f - row * 0.36f));
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, slotSurf + 0.62f + row * 0.25f, rootPos.z + wOff.z),
                    BodyRot = RigMath.Normalize(RigMath.Mul(facing, RigMath.FromUnityEulerDeg(18f, 0f, 0f))),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.32f, 0.20f + vib, -0.18f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.32f, 0.20f - vib, -0.18f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
        }

        static float rootSurfOr(float surf, float off) => surf + off;
    }

    // Mode 52: Ferris Wheel / Carousel (upright carnival riders on rotating vertical wheel)

    private void UpdateFerrisWheel(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, float dt)
    {
        int k = active.Count;
        float wheelR = Math.Clamp(1.35f + k * 0.14f, 1.55f, 2.85f);
        float centerY = groundY + wheelR;

        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.8f, centerY, anchorPos.z + anchorFwd.z * 2.8f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            wheelAngle = 0f;
        }

        SteerGroundRoot(anchorPos, centerY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 0.75f, dt, stopDist: 2.6f, slither: false);
        wheelAngle += 0.95f * dt; // Carnival wheel smoothly rotates even when parked!

        Q4 facing = RigMath.FromYawDeg(rootYaw);
        for (int rank = 0; rank < k; rank++)
        {
            float rimAng = wheelAngle + (float)(Math.PI * 2.0 * rank / Math.Max(1, k));
            V3 localRim = new(0f, (float)Math.Sin(rimAng) * wheelR, (float)Math.Cos(rimAng) * wheelR);
            V3 wOff = RigMath.Rotate(facing, localRim);
            float minSlotY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY) + StandingRigHeight;
            float gondolaRoll = (float)Math.Sin(rimAng) * 8f;
            float wave = (float)Math.Sin(wheelAngle * 3.0f + rank * 1.1f) * 0.22f;

            // Keep riders UPRIGHT in their gondolas (+ closed rideable seat grab handle on each gondola!)
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(rootPos.y + wOff.y, minSlotY), rootPos.z + wOff.z),
                BodyRot = RigMath.FromUnityEulerDeg(0f, rootYaw, gondolaRoll),
                HeadRot = RigMath.FromUnityEulerDeg(-6f, (float)Math.Sin(wheelAngle * 1.8f + rank) * 26f, 0f),
                LHandPos = new V3(-0.74f, 0.14f + wave, 0.18f),
                LHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, 18f),
                RHandPos = new V3(0.34f, 0.12f, 0.24f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = HandClosedRight,
                RideRightGrabbable = true
            };
        }
    }

    // Shared Air Steering Helper for Rideable Flying Vehicles (Modes 56, 57, 58, 64)

    private void SteerAirVehicle(
        V3 anchorPos, float airY, float minFloorY, bool joyOnly, V3 joyUnit, float joyMag,
        float stickMx, float stickMud, float turnX, bool hasJoy, float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            orbitAngle = 0f;
            rootPos = new V3(anchorPos.x, airY, anchorPos.z);
            rootYaw = 0f;
        }

        if (joyOnly)
        {
            if (hasJoy)
            {
                float spd = walkSpd * 1.45f;
                rootPos = new V3(
                    Math.Clamp(rootPos.x + joyUnit.x * joyMag * spd * dt, -900f, 900f),
                    Math.Clamp(Math.Max(minFloorY, rootPos.y + stickMud * spd * dt), -900f, 900f),
                    Math.Clamp(rootPos.z + joyUnit.z * joyMag * spd * dt, -900f, 900f));
                if (joyMag > 0.05f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(joyUnit), 1f - (float)Math.Exp(-7.0 * dt));
                else if (Math.Abs(turnX) > 0.01f)
                    rootYaw = (rootYaw + turnX * 130f * dt) % 360f;
            }
            rootPitch = LerpFloat(rootPitch, stickMud * 14f, 1f - (float)Math.Exp(-8.0 * dt));
            rootRoll = LerpFloat(rootRoll, -stickMx * 18f, 1f - (float)Math.Exp(-8.0 * dt));
        }
        else
        {
            float r = Math.Max(2.2f, orbitR);
            orbitAngle += dt * Math.Max(0.45f, orbitSpd / Math.Max(1.8f, r));
            V3 target = new(
                anchorPos.x + (float)Math.Cos(orbitAngle) * r,
                airY + (float)Math.Sin(now * 2.2) * 0.25f,
                anchorPos.z + (float)Math.Sin(orbitAngle) * r);
            float tx = -(float)Math.Sin(orbitAngle);
            float tz = (float)Math.Cos(orbitAngle);
            rootPos = RigMath.Lerp(rootPos, target, 1f - (float)Math.Exp(-9.0 * dt));
            rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(new V3(tx, 0f, tz)), 1f - (float)Math.Exp(-7.0 * dt));
            rootPitch = LerpFloat(rootPitch, 0f, 1f - (float)Math.Exp(-7.0 * dt));
            rootRoll = LerpFloat(rootRoll, -12f, 1f - (float)Math.Exp(-7.0 * dt));
        }
        phase += dt * 2.4f;
    }

    // Mode 56: Rideable Rocket Ship (vertical stacked fuselage + thruster skirt)

    private void UpdateRocketShip(
        List<Bot> active, V3 anchorPos, float airY, float minFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickMx, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        SteerAirVehicle(anchorPos, airY, minFloorY, joyOnly, joyUnit, joyMag, stickMx, stickMud, turnX, hasJoy, walkSpd, orbitSpd, orbitR, now, dt);
        float fwdTilt = Math.Clamp((hasJoy ? joyMag * 18f : 14f) + Math.Abs(rootPitch) * 0.4f, 0f, 34f);
        Q4 facing = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(rootYaw), RigMath.FromUnityEulerDeg(fwdTilt + rootPitch * 1.25f, 0f, rootRoll * 1.35f)));
        int k = active.Count;
        for (int rank = 0; rank < k; rank++)
        {
            bool isNose = rank == 0;
            bool isFin = k >= 4 && rank >= Math.Max(2, k - 3);
            V3 localOff;
            Q4 lRot = RigMath.Identity;
            V3 lPos = DefaultL;
            V3 rPos = DefaultR;
            Q4 hRot = RigMath.Identity;
            int handPos = 0;
            bool rideR = false;

            if (isNose)
            {
                localOff = new V3(0f, 1.05f, 0f);
                lPos = new V3(-0.18f, 0.36f, 0.24f);
                rPos = new V3(0.22f, 0.14f, 0.26f);
                hRot = RigMath.FromUnityEulerDeg(-18f, 0f, 0f);
                handPos = HandClosedBoth;
                rideR = true;
            }
            else if (isFin)
            {
                int finIdx = rank - Math.Max(2, k - 3);
                int finTotal = Math.Max(1, k - Math.Max(2, k - 3));
                double ang = Math.PI * 2.0 * finIdx / finTotal;
                float rFin = 0.68f;
                float flicker = (float)Math.Sin(now * 26.0 + finIdx) * 0.14f;
                localOff = new V3((float)Math.Sin(ang) * rFin, -0.78f + flicker * 0.25f, (float)Math.Cos(ang) * rFin);
                lRot = RigMath.FromUnityEulerDeg(180f, (float)(ang * 180.0 / Math.PI), 0f);
                lPos = new V3(-0.42f, -0.35f + flicker, 0.12f);
                rPos = new V3(0.42f, -0.35f - flicker, 0.12f);
                hRot = RigMath.FromUnityEulerDeg(24f, 0f, 0f);
            }
            else
            {
                float stackY = 0.42f - (rank - 1) * 0.56f;
                localOff = new V3(0f, stackY, 0f);
                lPos = new V3(-0.56f, -0.18f, 0.16f);
                rPos = new V3(0.56f, -0.18f, 0.16f);
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(minFloorY, rootPos.y + wOff.y), rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, lRot)),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideLeftGrabbable = rideR,
                RideRightGrabbable = rideR
            };
        }
    }

    // Mode 57: Rideable Hot Air Balloon (gondola basket + inflated canopy ring)

    private void UpdateHotAirBalloon(
        List<Bot> active, V3 anchorPos, float airY, float minFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickMx, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        SteerAirVehicle(anchorPos, airY, minFloorY, joyOnly, joyUnit, joyMag, stickMx, stickMud, turnX, hasJoy, walkSpd * 0.72f, orbitSpd * 0.6f, orbitR, now, dt);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;
        int basketCount = k >= 9 ? 2 : 1;
        int canopyCount = Math.Max(0, k - basketCount);
        float canopyR = k <= 8 ? 0.72f : Math.Clamp(0.85f + canopyCount * 0.12f, 0.95f, 1.85f);
        float bob = (float)Math.Sin(now * 2.0) * 0.12f;

        for (int rank = 0; rank < k; rank++)
        {
            V3 localOff;
            Q4 lRot = RigMath.Identity;
            V3 lPos = DefaultL;
            V3 rPos = DefaultR;
            int handPos = 0;
            bool rideR = false;

            if (rank < basketCount)
            {
                float bx = basketCount == 2 ? (rank == 0 ? -0.34f : 0.34f) : 0f;
                localOff = new V3(bx, -0.62f + bob, 0f);
                lPos = new V3(-0.28f, 0.28f, 0.20f);
                rPos = rank == 0 ? new V3(0.24f, 0.16f, 0.24f) : new V3(0.32f, 0.42f, 0.18f);
                if (rank == 0) { handPos = HandClosedBoth; rideR = true; }
            }
            else
            {
                int ci = rank - basketCount;
                double ang = now * 0.45 + Math.PI * 2.0 * ci / Math.Max(1, canopyCount);
                float puff = 0.08f * (float)Math.Sin(now * 3.5 + ci);
                float domeY = k <= 8 ? ((ci % 2 == 0) ? 1.10f : 1.48f) : 1.35f;
                localOff = new V3((float)Math.Sin(ang) * (canopyR + puff), domeY + bob, (float)Math.Cos(ang) * (canopyR + puff));
                lRot = RigMath.FromUnityEulerDeg(24f, (float)(ang * 180.0 / Math.PI), 0f);
                lPos = new V3(-0.88f, 0.24f, 0.26f);
                rPos = new V3(0.88f, 0.24f, 0.26f);
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(minFloorY, rootPos.y + wOff.y), rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, lRot)),
                HeadRot = RigMath.Identity,
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideLeftGrabbable = rideR,
                RideRightGrabbable = rideR
            };
        }
    }

    // Mode 58: Rideable Submarine (hull + periscope tower + spinning stern prop)

    private void UpdateSubmarine(
        List<Bot> active, V3 anchorPos, float airY, float minFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickMx, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        SteerAirVehicle(anchorPos, airY, minFloorY, joyOnly, joyUnit, joyMag, stickMx, stickMud, turnX, hasJoy, walkSpd * 0.9f, orbitSpd * 0.85f, orbitR, now, dt);
        Q4 facing = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(rootYaw), RigMath.FromUnityEulerDeg(rootPitch * 0.4f, 0f, rootRoll * 0.4f)));
        int k = active.Count;
        for (int rank = 0; rank < k; rank++)
        {
            V3 localOff;
            Q4 lRot = RigMath.FromUnityEulerDeg(88f, 0f, 0f);
            V3 lPos = new(-0.56f, -0.10f, 0.14f);
            V3 rPos = new(0.56f, -0.10f, 0.14f);
            int handPos = 0;
            bool rideR = false;

            if (rank == 0)
            {
                // Conning tower / periscope captain (+ rideable handle)
                localOff = new V3(0f, 0.62f, 0.12f);
                lRot = RigMath.Identity;
                lPos = new V3(-0.30f, 0.46f, 0.20f);
                rPos = new V3(0.24f, 0.14f, 0.26f);
                handPos = HandClosedBoth;
                rideR = true;
            }
            else if (k >= 3 && rank == k - 1)
            {
                // Spinning stern propeller
                localOff = new V3(0f, 0.0f, -0.55f - (k - 2) * 0.56f);
                lRot = RigMath.FromUnityEulerDeg(0f, 0f, (float)((now * 540.0) % 360.0));
                lPos = new V3(-0.88f, 0f, 0f);
                rPos = new V3(0.88f, 0f, 0f);
            }
            else
            {
                float zOff = 0.68f - (rank - 1) * 0.56f;
                localOff = new V3(0f, 0f, zOff);
                if (rank == 1)
                {
                    lPos = new V3(-0.92f, 0f, 0.16f);
                    rPos = new V3(0.92f, 0f, 0.16f);
                }
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(minFloorY, rootPos.y + wOff.y), rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, lRot)),
                HeadRot = RigMath.Identity,
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideLeftGrabbable = rideR,
                RideRightGrabbable = rideR
            };
        }
    }

    // Mode 59: Rideable Speedboat / Jet Ski (grounded V-hull skimming terrain)

    private void UpdateSpeedboat(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, groundY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 1.45f, dt, stopDist: 1.5f, slither: false);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;
        float bob = (float)Math.Sin(now * 5.2) * 0.04f;

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            V3 localOff;
            Q4 lRot = FaceDownYawRot(0f, pitchBiasDeg: -6f, rollDeg: 0f);
            V3 lPos = new(-0.54f, -0.10f, 0.25f);
            V3 rPos = new(0.54f, -0.10f, 0.25f);
            int handPos = 0;
            bool rideR = false;

            if (rank == 0)
            {
                // Bow / helm rider seat with closed rideable handle
                localOff = new V3(0f, 0.34f + bob, 0.35f);
                lRot = RigMath.FromUnityEulerDeg(10f, 0f, 0f);
                lPos = new V3(-0.32f, -0.10f, 0.34f);
                rPos = new V3(0.24f, 0.08f, 0.28f);
                handPos = HandClosedBoth;
                rideR = true;
            }
            else
            {
                int sideIdx = rank - 1;
                float side = (sideIdx % 2 == 0) ? -1f : 1f;
                int row = sideIdx / 2;
                float wake = (float)Math.Sin(now * 9.0 + sideIdx) * 0.08f;
                localOff = new V3(side * (0.42f + row * 0.14f), 0.22f + wake, -0.15f - row * 0.56f);
                lPos = new V3(-0.78f, -0.06f, 0.12f);
                rPos = new V3(0.78f, -0.06f, 0.12f);
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(rootPos.y + wOff.y, slotSurf + 0.20f), rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, lRot)),
                HeadRot = RigMath.Identity,
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideLeftGrabbable = rideR,
                RideRightGrabbable = rideR
            };
        }
    }

    // Mode 60: Giant Gorilla Spider / Tarantula (8-leg arachnid + thorax saddle)

    private void UpdateGiantTarantula(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.5f, groundY, anchorPos.z + anchorFwd.z * 2.5f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 1.15f, dt, stopDist: 1.5f, slither: false);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        float amp = Math.Max(0.25f, moveBlend);
        int k = active.Count;

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            V3 localOff;
            Q4 lRot;
            V3 lPos;
            V3 rPos;
            int handPos = 0;
            bool rideR = false;
            float outY;

            if (rank == 0)
            {
                // Thorax body with skyward local -Z closed ride handle!
                localOff = new V3(0f, 0.42f, 0.08f);
                lRot = RigMath.FromUnityEulerDeg(88f, 0f, 0f);
                float fang = (float)Math.Sin(now * 7.5) * 0.14f;
                lPos = new V3(-0.66f + fang, -0.20f, 0.56f);
                rPos = new V3(0.20f, 0.06f, -0.28f); // skyward local -Z handle
                outY = slotSurf + 0.54f;
                handPos = HandClosedRight;
                rideR = true;
            }
            else if (k >= 6 && k % 2 == 0 && rank == 1)
            {
                // Big bulbous rear abdomen (only when leg pairs remain symmetrical!)
                localOff = new V3(0f, 0.48f, -0.68f);
                lRot = RigMath.FromUnityEulerDeg(82f, 0f, 0f);
                lPos = new V3(-0.52f, -0.20f, 0.12f);
                rPos = new V3(0.52f, -0.20f, 0.12f);
                outY = slotSurf + 0.60f;
            }
            else
            {
                bool hasAbd = k >= 6 && k % 2 == 0;
                int legIdx = rank - (hasAbd ? 2 : 1);
                float side = (legIdx % 2 == 0) ? -1f : 1f;
                int pair = legIdx / 2;
                float gait = movePhase * 4.0f + (((legIdx + pair) % 2 == 0) ? 0f : (float)Math.PI);
                float stepY = Math.Max(0f, (float)Math.Sin(gait)) * 0.28f * amp;
                float stepZ = (float)Math.Cos(gait) * 0.30f * amp;
                localOff = new V3(side * 0.90f, 0f, 0.48f - pair * 0.54f + stepZ);
                lRot = RigMath.FromUnityEulerDeg(86f, side * (72f + pair * 10f), 0f);
                lPos = new V3(-0.98f, -0.22f + stepY, 0.32f);
                rPos = new V3(0.98f, -0.22f + stepY, 0.32f);
                outY = slotSurf + 0.22f + stepY;
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, outY, rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, lRot)),
                HeadRot = RigMath.FromUnityEulerDeg(-32f, 0f, 0f),
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideRightGrabbable = rideR
            };
        }
    }

    // Mode 61: Giant T-Rex Dinosaur (stomping legs + tiny arms + snapping jaw)

    private void UpdateGiantTRex(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.8f, groundY, anchorPos.z + anchorFwd.z * 2.8f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.8f, slither: false);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;
        float stomp = (float)Math.Sin(movePhase * 2.8f) * moveBlend;

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            V3 localOff;
            Q4 lRot = RigMath.Identity;
            Q4 hRot = RigMath.Identity;
            V3 lPos = DefaultL;
            V3 rPos = DefaultR;
            int handPos = 0;
            bool rideR = false;
            float outY;

            if (rank == 0)
            {
                // Torso + tiny T-Rex arms + saddle seat handle
                localOff = new V3(0f, 0.92f + Math.Abs(stomp) * 0.08f, 0.12f);
                lRot = RigMath.FromUnityEulerDeg(28f, 0f, 0f);
                lPos = new V3(-0.30f, -0.10f, 0.36f);
                rPos = new V3(0.24f, 0.14f, 0.28f);
                outY = slotSurf + 1.05f + Math.Abs(stomp) * 0.08f;
                handPos = HandClosedRight;
                rideR = true;
            }
            else if (rank == 1)
            {
                // Snapping giant head leaning forward
                float chomp = (float)Math.Sin(now * 5.6) * 0.14f;
                localOff = new V3(0f, 1.56f, 0.72f);
                lRot = RigMath.FromUnityEulerDeg(72f, 0f, 0f);
                hRot = RigMath.FromUnityEulerDeg(-25f + chomp * 80f, 0f, 0f);
                lPos = new V3(-0.34f, -0.22f + chomp, 0.62f);
                rPos = new V3(0.34f, -0.22f - chomp, 0.62f);
                outY = slotSurf + 1.68f;
            }
            else if (rank == 2 || rank == 3)
            {
                // Heavy stomping straight-down pillar hind legs touching floor
                float side = rank == 2 ? -0.44f : 0.44f;
                float lift = Math.Max(0f, rank == 2 ? stomp : -stomp) * 0.34f;
                localOff = new V3(side, 0f, (rank == 2 ? stomp : -stomp) * 0.28f);
                hRot = HiddenBackwardsHeadRot;
                lPos = new V3(-0.20f, -0.68f, 0.04f);
                rPos = new V3(0.20f, -0.68f, 0.04f);
                outY = slotSurf + StandingRigHeight + lift;
            }
            else
            {
                // Articulated wagging counterweight tail
                int ti = rank - 3;
                float wag = (float)Math.Sin(now * 3.8 - ti * 0.65) * 0.22f * ti;
                localOff = new V3(wag, 0.72f - ti * 0.08f, -0.42f - ti * 0.52f);
                lRot = RigMath.FromUnityEulerDeg(92f, wag * 45f, 0f);
                lPos = new V3(-0.24f, -0.18f, 0.10f);
                rPos = new V3(0.24f, -0.18f, 0.10f);
                outY = Math.Max(slotSurf + 0.22f, slotSurf + 0.85f - ti * 0.08f);
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, outY, rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, lRot)),
                HeadRot = hRot,
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideRightGrabbable = rideR
            };
        }
    }

    // Mode 62: Double-Decker Party Bus (lower deck + waving upper deck seats)

    private void UpdatePartyBus(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.8f, groundY, anchorPos.z + anchorFwd.z * 2.8f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 0.95f, dt, stopDist: 2.2f, slither: false);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            bool isUpper = rank >= Math.Max(2, (k + 1) / 2);
            int deckIdx = isUpper ? (rank - Math.Max(2, (k + 1) / 2)) : rank;
            float side = (deckIdx % 2 == 0) ? -0.58f : 0.58f;
            int row = deckIdx / 2;
            float zOff = 0.72f - row * 0.72f;
            float bounce = (float)Math.Abs(Math.Sin(now * 5.4 + rank * 0.6)) * (isUpper ? 0.14f : 0.05f);
            float outY = slotSurf + (isUpper ? 1.48f : StandingRigHeight) + bounce;
            bool isSeat = rank == 0 || (isUpper && deckIdx == 0);
            float wave = (float)Math.Sin(now * 6.0 + rank) * 0.24f;

            V3 wOff = RigMath.Rotate(facing, new V3(side, 0f, zOff));
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, outY, rootPos.z + wOff.z),
                BodyRot = facing,
                HeadRot = RigMath.FromUnityEulerDeg(isUpper ? -12f : 0f, (float)Math.Sin(now * 3.0 + rank) * 22f, 0f),
                LHandPos = isUpper ? new V3(-0.66f, 0.36f + wave, 0.16f) : new V3(-0.56f, -0.06f, 0.28f),
                LHandRot = RigMath.Identity,
                RHandPos = isSeat ? new V3(0.24f, 0.12f, 0.26f) : (isUpper ? new V3(0.66f, 0.36f - wave, 0.16f) : new V3(0.56f, -0.06f, 0.28f)),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = isSeat ? HandClosedBoth : 0,
                RideLeftGrabbable = isSeat,
                RideRightGrabbable = isSeat
            };
        }
    }

    // Mode 63: Giant Spinning Windmill / Tornado (grounded mast + spinning rotor)

    private void UpdateGiantWindmill(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.8f, groundY, anchorPos.z + anchorFwd.z * 2.8f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 0.6f, dt, stopDist: 2.6f, slither: false);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;
        int mastCount = k >= 6 ? 2 : 1;
        int bladeCount = Math.Max(0, k - mastCount);
        float spin = (float)(now * 3.1);

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            if (rank < mastCount)
            {
                float outY = slotSurf + StandingRigHeight + rank * 1.15f;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x, outY, rootPos.z),
                    BodyRot = facing,
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.38f, 0.25f, 0.25f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.38f, 0.25f, 0.25f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
            else
            {
                int bi = rank - mastCount;
                float arm = bi % 4;
                int layer = bi / 4;
                float ang = spin + arm * (float)(Math.PI * 0.5);
                float rad = 1.05f + layer * 0.85f;
                float hubY = slotSurf + (mastCount >= 2 ? 2.15f : 1.75f);
                V3 localBlade = new((float)Math.Cos(ang) * rad, (float)Math.Sin(ang) * rad, 0.45f);
                V3 wOff = RigMath.Rotate(facing, localBlade);
                float outY = Math.Max(slotSurf + 0.22f, hubY + wOff.y);
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + wOff.x, outY, rootPos.z + wOff.z),
                    BodyRot = RigMath.Normalize(RigMath.Mul(facing, RigMath.FromUnityEulerDeg(0f, 0f, (float)(ang * 180.0 / Math.PI) - 90f))),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.88f, 0f, 0.08f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.88f, 0f, 0.08f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
        }
    }

    // Mode 64: Rideable Magic Carpet (undulating flying carpet + local -Z handle)

    private void UpdateMagicCarpet(
        List<Bot> active, V3 anchorPos, float airY, float minFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickMx, float stickMud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        SteerAirVehicle(anchorPos, airY, minFloorY, joyOnly, joyUnit, joyMag, stickMx, stickMud, turnX, hasJoy, walkSpd * 1.25f, orbitSpd, orbitR, now, dt);
        Q4 facing = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(rootYaw), RigMath.FromUnityEulerDeg(rootPitch * 0.45f, 0f, rootRoll * 0.55f)));
        int k = active.Count;
        int cols = k >= 4 ? 2 : 1;

        for (int rank = 0; rank < k; rank++)
        {
            int col = cols == 2 ? (rank % 2) : 0;
            int row = cols == 2 ? (rank / 2) : rank;
            float xOff = cols == 2 ? (col == 0 ? -0.44f : 0.44f) : 0f;
            float zOff = 0.45f - row * 0.62f;
            float wave = (float)Math.Sin(now * 5.2 - row * 0.9) * 0.12f;
            V3 wOff = RigMath.Rotate(facing, new V3(xOff, wave, zOff));
            bool isSeat = rank == 0;
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, Math.Max(minFloorY, rootPos.y + wOff.y), rootPos.z + wOff.z),
                BodyRot = FaceDownYawRot(rootYaw, pitchBiasDeg: rootPitch * 0.45f + (float)Math.Cos(now * 5.2 - row * 0.9) * 10f, rollDeg: rootRoll * 0.55f),
                HeadRot = RigMath.FromUnityEulerDeg(-35f, 0f, 0f),
                LHandPos = new V3(-0.78f, -0.05f, 0.18f),
                LHandRot = RigMath.Identity,
                RHandPos = isSeat ? new V3(0.22f, 0.06f, -0.28f) : new V3(0.78f, -0.05f, 0.18f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = isSeat ? HandClosedBoth : 0,
                RideLeftGrabbable = isSeat,
                RideRightGrabbable = isSeat
            };
        }
    }

    // Mode 65: Giant Boxing Robot / Godzilla (chest cockpit handle + jabbing fists)

    private void UpdateBoxingGodzilla(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float groundY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.8f, groundY, anchorPos.z + anchorFwd.z * 2.8f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, groundY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, dt, stopDist: 1.8f, slither: false);
        Q4 facing = RigMath.FromYawDeg(rootYaw);
        int k = active.Count;
        float jabL = Math.Max(0f, (float)Math.Sin(now * 5.8)) * 0.72f;
        float jabR = Math.Max(0f, (float)Math.Sin(now * 5.8 + Math.PI)) * 0.72f;
        float stomp = (float)Math.Sin(movePhase * 2.6f) * moveBlend;

        for (int rank = 0; rank < k; rank++)
        {
            float slotSurf = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            V3 localOff;
            Q4 lRot = RigMath.Identity;
            V3 lPos = DefaultL;
            V3 rPos = DefaultR;
            int handPos = 0;
            bool rideR = false;
            float outY;

            if (rank == 0)
            {
                // Chest cockpit with closed rideable handle
                localOff = new V3(0f, 0.85f, 0.08f);
                lPos = new V3(-0.36f, 0.06f, 0.30f);
                rPos = new V3(0.22f, 0.14f, 0.28f);
                outY = slotSurf + 1.05f;
                handPos = HandClosedRight;
                rideR = true;
            }
            else if (rank == 1)
            {
                // Left boxing arm punching forward
                localOff = new V3(-0.78f, 0.92f, 0.25f + jabL);
                lRot = RigMath.FromUnityEulerDeg(78f, 0f, 0f);
                lPos = new V3(-0.30f, 0f, 0.56f + jabL * 0.4f);
                rPos = new V3(0.30f, 0f, 0.56f + jabL * 0.4f);
                outY = slotSurf + 1.12f;
            }
            else if (rank == 2)
            {
                // Right boxing arm punching forward
                localOff = new V3(0.78f, 0.92f, 0.25f + jabR);
                lRot = RigMath.FromUnityEulerDeg(78f, 0f, 0f);
                lPos = new V3(-0.30f, 0f, 0.56f + jabR * 0.4f);
                rPos = new V3(0.30f, 0f, 0.56f + jabR * 0.4f);
                outY = slotSurf + 1.12f;
            }
            else if (rank == 3 || rank == 4)
            {
                // Heavy stomping straight-down legs planted on ground
                float side = rank == 3 ? -0.46f : 0.46f;
                float lift = Math.Max(0f, rank == 3 ? stomp : -stomp) * 0.28f;
                localOff = new V3(side, 0f, (rank == 3 ? stomp : -stomp) * 0.24f);
                lPos = new V3(-0.20f, -0.68f, 0.04f);
                rPos = new V3(0.20f, -0.68f, 0.04f);
                outY = slotSurf + StandingRigHeight + lift;
            }
            else if (rank == 5)
            {
                // Armored head crest scanning
                localOff = new V3(0f, 1.48f, 0.12f);
                lPos = new V3(-0.38f, 0.24f, 0.20f);
                rPos = new V3(0.38f, 0.24f, 0.20f);
                outY = slotSurf + 1.58f;
            }
            else
            {
                // Tail spines behind kaiju
                int ti = rank - 5;
                localOff = new V3((float)Math.Sin(now * 3.0 - ti * 0.7) * 0.20f * ti, 0.32f, -0.45f - ti * 0.52f);
                lRot = RigMath.FromUnityEulerDeg(88f, 0f, 0f);
                lPos = new V3(-0.42f, -0.10f, 0.12f);
                rPos = new V3(0.42f, -0.10f, 0.12f);
                outY = slotSurf + 0.38f;
            }

            V3 wOff = RigMath.Rotate(facing, localOff);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + wOff.x, outY, rootPos.z + wOff.z),
                BodyRot = RigMath.Normalize(RigMath.Mul(facing, lRot)),
                HeadRot = RigMath.FromUnityEulerDeg(-10f, (float)Math.Sin(now * 2.2) * 18f, 0f),
                LHandPos = lPos,
                LHandRot = RigMath.Identity,
                RHandPos = rPos,
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                HandPosition = handPos,
                RideRightGrabbable = rideR
            };
        }
    }

    // Shared Navigation, Spine Sampling & Quaternion Helpers

    private float SteerGroundRoot(
        V3 anchorPos, float groundY, bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy,
        float speed, float dt, float stopDist, bool slither,
        bool circleTargetWhenIdle = false, double now = 0.0, float turnX = 0f)
    {
        phase += dt * (joyOnly ? (hasJoy ? (0.85f + joyMag) : 0.75f) : 1.55f);
        V3 before = rootPos;
        float yawBefore = rootYaw;
        float targetYaw = rootYaw;
        float moveSpeed = 0f;

        if (joyOnly)
        {
            if (hasJoy)
            {
                targetYaw = YawDegFrom(joyUnit);
                moveSpeed = speed * joyMag;
            }
            else if (Math.Abs(turnX) > 0.12f)
            {
                rootYaw = (rootYaw + Math.Clamp(turnX, -1f, 1f) * 140f * dt) % 360f;
                targetYaw = rootYaw;
            }
            // When joystick is centered in Joystick-Only mode, hold position & facing in place!
        }
        else if (circleTargetWhenIdle)
        {
            double ang = now * 0.85;
            float rad = 2.4f;
            V3 want = new(anchorPos.x + (float)Math.Cos(ang) * rad, groundY, anchorPos.z + (float)Math.Sin(ang) * rad);
            V3 d = new(want.x - rootPos.x, 0f, want.z - rootPos.z);
            float dist = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
            if (dist > 0.05f)
            {
                targetYaw = YawDegFrom(new V3(d.x / dist, 0f, d.z / dist));
                moveSpeed = Math.Min(speed, dist / dt);
            }
        }
        else
        {
            float dx = anchorPos.x - rootPos.x;
            float dz = anchorPos.z - rootPos.z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist > stopDist)
            {
                targetYaw = YawDegFrom(new V3(dx / dist, 0f, dz / dist));
                moveSpeed = Math.Min(speed, (dist - stopDist * 0.7f) / dt);
            }
        }

        if (slither && moveSpeed > 0.2f)
            targetYaw += (float)Math.Sin(movePhase * 2.6f) * 24f;

        float turnAlpha = 1f - (float)Math.Exp(-9.0 * dt);
        rootYaw = LerpAngleDeg(rootYaw, targetYaw, turnAlpha);

        V3 moveDir = (joyOnly && hasJoy) ? joyUnit : ForwardFromYaw(rootYaw);
        float ny = LerpFloat(rootPos.y, groundY, 1f - (float)Math.Exp(-14.0 * dt));
        rootPos = new V3(
            Math.Clamp(rootPos.x + moveDir.x * moveSpeed * dt, -900f, 900f),
            ny,
            Math.Clamp(rootPos.z + moveDir.z * moveSpeed * dt, -900f, 900f));

        float yawDelta = Math.Abs(((rootYaw - yawBefore + 540f) % 360f) - 180f);
        float yawSpeedDeg = dt > 1e-4f ? (yawDelta / dt) : 0f;
        float movedDist = (float)Math.Sqrt((rootPos.x - before.x) * (rootPos.x - before.x) + (rootPos.z - before.z) * (rootPos.z - before.z));
        float actualSpeed = dt > 1e-4f ? (movedDist / dt) : 0f;
        if (actualSpeed > 0.08f)
            movePhase += movedDist * 2.2f;
        else if (yawSpeedDeg > 22f)
            movePhase += yawDelta * 0.014f;
        float targetBlend = actualSpeed > 0.08f
            ? Math.Clamp(actualSpeed / 1.8f, 0.2f, 1f)
            : (yawSpeedDeg > 22f ? Math.Clamp(yawSpeedDeg / 140f, 0.25f, 0.55f) : 0f);
        double bRate = targetBlend > moveBlend ? 12.0 : 9.0;
        moveBlend += (targetBlend - moveBlend) * (1f - (float)Math.Exp(-bRate * dt));
        if (moveBlend < 0.005f && targetBlend == 0f) moveBlend = 0f;
        return actualSpeed;
    }

    private void PushSpineSample(V3 head)
    {
        if (spineTrail.Count == 0)
        {
            spineTrail.Add(head);
            return;
        }
        V3 prev = spineTrail[0];
        float dx = head.x - prev.x, dy = head.y - prev.y, dz = head.z - prev.z;
        if (dx * dx + dy * dy + dz * dz >= 0.0064f) // >= 0.08m
        {
            spineTrail.Insert(0, head);
            if (spineTrail.Count > SpineCap)
                spineTrail.RemoveRange(SpineCap, spineTrail.Count - SpineCap);
        }
        else
        {
            spineTrail[0] = head;
        }
    }

    private (V3 Pos, V3 Dir) SampleSpineAtDistance(float targetDist, V3 fallbackDir)
    {
        if (spineTrail.Count == 0) return (rootPos, fallbackDir);
        if (targetDist <= 0.001f || spineTrail.Count == 1)
        {
            V3 d = spineTrail.Count > 1
                ? NormVec(new V3(spineTrail[0].x - spineTrail[1].x, spineTrail[0].y - spineTrail[1].y, spineTrail[0].z - spineTrail[1].z), fallbackDir)
                : fallbackDir;
            return (spineTrail[0], d);
        }

        float accum = 0f;
        for (int i = 0; i < spineTrail.Count - 1; i++)
        {
            V3 a = spineTrail[i];
            V3 b = spineTrail[i + 1];
            V3 seg = new(b.x - a.x, b.y - a.y, b.z - a.z);
            float segLen = (float)Math.Sqrt(seg.x * seg.x + seg.y * seg.y + seg.z * seg.z);
            if (segLen < 1e-5f) continue;

            if (accum + segLen >= targetDist)
            {
                float t = (targetDist - accum) / segLen;
                V3 pos = new(a.x + seg.x * t, a.y + seg.y * t, a.z + seg.z * t);
                V3 fwd = new(-seg.x / segLen, -seg.y / segLen, -seg.z / segLen);
                return (pos, fwd);
            }
            accum += segLen;
        }

        V3 tailA = spineTrail[spineTrail.Count - 2];
        V3 tailB = spineTrail[spineTrail.Count - 1];
        V3 tailDir = NormVec(new V3(tailA.x - tailB.x, tailA.y - tailB.y, tailA.z - tailB.z), fallbackDir);
        float extra = targetDist - accum;
        return (new V3(tailB.x - tailDir.x * extra, tailB.y - tailDir.y * extra, tailB.z - tailDir.z * extra), tailDir);
    }

    private static float SampleSlotSurfaceY(BotState s, int slot, float fallbackSurfaceY)
    {
        if (s != null && s.slotSurfaceY != null && slot >= 0 && slot < s.slotSurfaceY.Length)
        {
            float sy = s.slotSurfaceY[slot];
            if (float.IsFinite(sy) && sy > -90000f && sy < 90000f)
                return sy;
        }
        if (s != null && s.slotFloorY != null && slot >= 0 && slot < s.slotFloorY.Length)
        {
            float fy = s.slotFloorY[slot];
            if (float.IsFinite(fy) && fy > -90000f && fy < 90000f)
                return fy - StandingRigHeight;
        }
        return fallbackSurfaceY;
    }

    private static float ResolveSurfaceY(BotState s, List<Bot> active, V3 fallbackAnchor)
    {
        if (s != null && s.slotSurfaceY != null)
        {
            float sum = 0f;
            int cnt = 0;
            for (int i = 0; i < active.Count; i++)
            {
                int slot = active[i].Slot;
                if (slot >= 0 && slot < s.slotSurfaceY.Length)
                {
                    float sy = s.slotSurfaceY[slot];
                    if (float.IsFinite(sy) && sy > -90000f && sy < 90000f)
                    {
                        sum += sy;
                        cnt++;
                    }
                }
            }
            if (cnt > 0) return sum / cnt;
        }
        if (s != null && s.slotFloorY != null)
        {
            float sum = 0f;
            int cnt = 0;
            for (int i = 0; i < active.Count; i++)
            {
                int slot = active[i].Slot;
                if (slot >= 0 && slot < s.slotFloorY.Length)
                {
                    float fy = s.slotFloorY[slot];
                    if (float.IsFinite(fy) && fy > -90000f && fy < 90000f)
                    {
                        sum += fy - StandingRigHeight;
                        cnt++;
                    }
                }
            }
            if (cnt > 0) return sum / cnt;
        }
        float raw = s != null && !s.autoFloorY ? s.floorY : fallbackAnchor.y;
        return raw - StandingRigHeight;
    }

    private static Q4 FaceDownYawRot(float yawDeg, float pitchBiasDeg = 0f, float rollDeg = 0f)
        => RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(pitchBiasDeg, yawDeg, rollDeg), RigMath.FromUnityEulerDeg(88f, 0f, 0f)));

    private static V3 NormFlat(V3 v)
    {
        float m = (float)Math.Sqrt(v.x * v.x + v.z * v.z);
        return m > 1e-4f ? new V3(v.x / m, 0f, v.z / m) : new V3(0f, 0f, 1f);
    }

    private static V3 NormVec(V3 v, V3 fallback)
    {
        float m = (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        return m > 1e-4f ? new V3(v.x / m, v.y / m, v.z / m) : fallback;
    }

    private static V3 ForwardFromYaw(float yawDeg)
    {
        double rad = yawDeg * Math.PI / 180.0;
        return new V3((float)Math.Sin(rad), 0f, (float)Math.Cos(rad));
    }

    private static float YawDegFrom(V3 v) => (float)(Math.Atan2(v.x, v.z) * 180.0 / Math.PI);

    private static float LerpFloat(float a, float b, float t) => a + (b - a) * t;

    private static float DeltaAngleDeg(float current, float target)
    {
        float d = target - current;
        while (d > 180f) d -= 360f;
        while (d < -180f) d += 360f;
        return d;
    }

    private static float LerpAngleDeg(float current, float target, float t)
    {
        return current + DeltaAngleDeg(current, target) * t;
    }

    // Mode 71: Rideable Mech Suit (First-Person Exoskeleton Cockpit) (#1)

    private void UpdateRideableMechSuit(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float standFloorY, double now, float dt)
    {
        V3 fwd = NormFlat(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float yaw = YawDegFrom(fwd);
        float bob = (float)Math.Sin(now * 2.6) * 0.04f;
        bool hasHands = s != null && s.vrHandsValid;

        for (int rank = 0; rank < active.Count; rank++)
        {
            var b = active[rank];
            float yFloor = standFloorY;
            if (s != null && s.slotFloorY != null && b.Slot >= 0 && b.Slot < s.slotFloorY.Length)
            {
                float fy = s.slotFloorY[b.Slot];
                if (float.IsFinite(fy) && fy > -90000f && fy < 90000f) yFloor = fy;
            }

            V3 pos;
            Q4 bodyRot = RigMath.FromUnityEulerDeg(0f, yaw, 0f);
            Q4 headRot = RigMath.Identity;
            V3 lHand = new(-0.34f, -0.10f, 0.42f);
            V3 rHand = new(0.34f, -0.10f, 0.42f);
            int handPos = HandClosedBoth;

            if (rank == 0 || rank == 1)
            {
                // Left (0) & Right (1) giant exoskeleton arms flanking the player
                float side = rank == 0 ? -1f : 1f;
                float armSwing = (float)Math.Sin(now * 3.0 + rank * Math.PI) * 0.14f;
                if (hasHands)
                {
                    V3 hv = rank == 0 ? s.vrLHandPos : s.vrRHandPos;
                    pos = new(
                        anchorPos.x + right.x * (side * 0.68f) + fwd.x * 0.22f + (hv.x - anchorPos.x) * 0.45f,
                        anchorPos.y + 0.12f + (hv.y - anchorPos.y) * 0.45f + bob,
                        anchorPos.z + right.z * (side * 0.68f) + fwd.z * 0.22f + (hv.z - anchorPos.z) * 0.45f);
                }
                else
                {
                    pos = new(
                        anchorPos.x + right.x * (side * 0.68f) + fwd.x * (0.24f + armSwing),
                        anchorPos.y + 0.14f + bob,
                        anchorPos.z + right.z * (side * 0.68f) + fwd.z * (0.24f + armSwing));
                }
                lHand = new(-0.22f, -0.70f, 0.06f);
                rHand = new(0.22f, -0.70f, 0.06f);
                bodyRot = RigMath.FromUnityEulerDeg(4f, yaw, 0f);
            }
            else if (rank == 2 || rank == 3)
            {
                // Grounded exoskeleton legs stepping cleanly at floor height
                float side = rank == 2 ? -1f : 1f;
                float stride = (float)Math.Sin(now * 4.2 + rank * Math.PI) * 0.18f;
                pos = new(
                    anchorPos.x + right.x * (side * 0.44f) + fwd.x * (0.06f + stride),
                    yFloor,
                    anchorPos.z + right.z * (side * 0.44f) + fwd.z * (0.06f + stride));
                lHand = new(-0.22f, -0.72f, 0.04f);
                rHand = new(0.22f, -0.72f, 0.04f);
            }
            else
            {
                // Chest armor / shoulder cannons behind player
                int extra = rank - 4;
                float sideOff = ((extra % 2 == 0) ? -1f : 1f) * (0.36f + (extra / 2) * 0.26f);
                float pulse = (float)Math.Sin(now * 5.0 + extra) * 0.08f;
                pos = new(
                    anchorPos.x - fwd.x * 0.42f + right.x * sideOff,
                    anchorPos.y + 0.55f + (extra / 2) * 0.34f + bob,
                    anchorPos.z - fwd.z * 0.42f + right.z * sideOff);
                lHand = new(-0.18f, 0.16f, 0.62f + pulse);
                rHand = new(0.18f, 0.16f, 0.62f - pulse);
            }

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = bodyRot,
                HeadRot = headRot,
                LHandPos = lHand,
                LHandRot = RigMath.Identity,
                RHandPos = rHand,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                HandPosition = handPos
            };
        }
    }

    // Mode 72: Articulated Suspension Bridge / Sky Stairs (#2)

    private void UpdateSkyBridgeStairs(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float flatFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoyMove, float mud, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x, flatFloorY, anchorPos.z);
            rootYaw = YawDegFrom(anchorFwd);
        }

        if (joyOnly && hasJoyMove)
            rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(joyUnit), Math.Clamp(dt * 4f, 0f, 1f));
        else if (!joyOnly)
        {
            rootPos = new V3(anchorPos.x, flatFloorY, anchorPos.z);
            rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(anchorFwd), Math.Clamp(dt * 6f, 0f, 1f));
        }

        if (joyOnly && hasJoyMove)
        {
            float spd = walkSpd * joyMag;
            rootPos = new V3(rootPos.x + joyUnit.x * spd * dt, rootPos.y + mud * spd * 0.6f * dt, rootPos.z + joyUnit.z * spd * dt);
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        float slope = s != null ? Math.Clamp(s.bridgeSlope, 0f, 0.75f) : 0.28f;
        bool isFlatBridge = slope <= 0.02f;
        int n = active.Count;

        for (int rank = 0; rank < n; rank++)
        {
            float dist = 1.05f + rank * 0.78f;
            float rise = isFlatBridge
                ? -0.05f * (float)Math.Sin(Math.PI * (n > 1 ? rank / (float)(n - 1) : 0f)) // subtle suspension sag, anchored at ends
                : rank * slope;
            float baseBridgeY = joyOnly ? rootPos.y : flatFloorY;
            float y = Math.Max(flatFloorY, baseBridgeY + rise);
            if (isFlatBridge && !joyOnly && (rank == 0 || rank == n - 1)) y = flatFloorY;

            V3 pos = new(rootPos.x + fwd.x * dist, y, rootPos.z + fwd.z * dist);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = FaceDownYawRot(rootYaw, isFlatBridge ? 0f : -Math.Min(18f, slope * 28f), 0f),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.48f, -0.04f, 0.16f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.48f, -0.04f, 0.16f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw
            };
        }
    }

    // Mode 73: Rideable UFO Tractor Beam (#3)

    private void UpdateUfoTractorBeam(
        List<Bot> active, V3 anchorPos, float airY, float standFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, float stickMx, float mud, float turnX, bool hasJoy,
        float walkSpd, float orbitSpd, float orbitR, double now, float dt)
    {
        float saucerY = airY + 1.85f;
        SteerAirVehicle(anchorPos, saucerY, standFloorY + 1.5f, joyOnly, joyUnit, joyMag, stickMx, mud, turnX, hasJoy, walkSpd, orbitSpd, orbitR * 0.4f, now, dt);

        float beamCycle = (float)(0.5 - 0.5 * Math.Cos(now * 1.15)); // 0=ground, 1=saucer belly
        float liftY = LerpFloat(standFloorY, Math.Max(standFloorY + 0.5f, rootPos.y - 1.25f), beamCycle);
        float ringR = Math.Max(1.5f, orbitR * 0.68f);
        int ringCount = Math.Max(1, active.Count - 1);
        orbitAngle += dt * (1.2f + orbitSpd * 0.32f);

        for (int rank = 0; rank < active.Count; rank++)
        {
            if (rank == 0)
            {
                // Abduction lift bot directly under the saucer with rideable closed right hand
                float pulse = (float)Math.Sin(now * 6.5) * 0.18f;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x, liftY, rootPos.z),
                    BodyRot = RigMath.FromUnityEulerDeg(0f, (float)(now * 90.0), 0f),
                    HeadRot = RigMath.FromUnityEulerDeg(-25f, 0f, 0f),
                    LHandPos = new V3(-0.36f - pulse, 0.25f, 0.22f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.0f, 0.08f, 0.42f),
                    RHandRot = RigMath.Identity,
                    Yaw = (float)(now * 90.0),
                    HandPosition = HandClosedRight,
                    RideRightGrabbable = true
                };
            }
            else
            {
                float a = orbitAngle + (rank - 1) * (2f * (float)Math.PI / ringCount);
                float ox = (float)Math.Cos(a) * ringR;
                float oz = (float)Math.Sin(a) * ringR;
                float faceOut = (float)(Math.Atan2(ox, oz) * 180.0 / Math.PI);
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + ox, rootPos.y + (float)Math.Sin(now * 2.5 + rank) * 0.06f, rootPos.z + oz),
                    BodyRot = FaceDownYawRot(faceOut, 0f, 0f),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.55f, 0f, 0.18f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.55f, 0f, 0.18f),
                    RHandRot = RigMath.Identity,
                    Yaw = faceOut
                };
            }
        }
    }

    // Mode 74: Catapult / Trebuchet Launcher (#4)

    private void UpdateCatapultTrebuchet(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float standFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, float mud, bool hasJoyMove, float walkSpd, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, standFloorY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(anchorFwd);
            lastCatapultSeq = s != null ? s.catapultSeq : 0;
        }

        if (joyOnly && hasJoyMove)
            SteerGroundRoot(anchorPos, standFloorY, true, joyUnit, joyMag, true, walkSpd, dt, stopDist: 0f, slither: false);
        else
        {
            rootPos = new V3(rootPos.x, standFloorY, rootPos.z);
            rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(anchorFwd), Math.Clamp(dt * 3f, 0f, 1f));
        }

        if ((s != null && s.catapultSeq != lastCatapultSeq) || (mud > 0.45f && catapultLaunchTimer <= 0f))
        {
            if (s != null) lastCatapultSeq = s.catapultSeq;
            catapultLaunchTimer = 1.35f;
        }

        float armAngleDeg = -55f; // cocked back rest angle
        bool inReleaseApex = false;
        if (catapultLaunchTimer > 0f)
        {
            catapultLaunchTimer = Math.Max(0f, catapultLaunchTimer - dt);
            float t = 1f - (catapultLaunchTimer / 1.35f);
            inReleaseApex = t >= 0.24f && t < 0.55f;
            if (t < 0.28f)
            {
                float u = t / 0.28f;
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                armAngleDeg = LerpFloat(-55f, 68f, ease);
            }
            else if (t < 0.48f)
            {
                armAngleDeg = 68f;
            }
            else
            {
                float u = (t - 0.48f) / 0.52f;
                armAngleDeg = LerpFloat(68f, -55f, u * u);
            }
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int n = active.Count;
        int armRank = n - 1;
        double armRad = armAngleDeg * Math.PI / 180.0;
        const float armLen = 1.65f;

        for (int rank = 0; rank < n; rank++)
        {
            if (rank == armRank)
            {
                float yPivot = standFloorY + 0.55f;
                float ax = fwd.x * (float)Math.Sin(armRad) * armLen;
                float ay = (float)Math.Cos(armRad) * armLen;
                float az = fwd.z * (float)Math.Sin(armRad) * armLen;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + ax, Math.Max(standFloorY, yPivot + ay * 0.65f), rootPos.z + az),
                    BodyRot = RigMath.FromUnityEulerDeg(armAngleDeg, rootYaw, 0f),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.22f, 0.24f, 0.35f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.0f, 0.32f, 0.45f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw,
                    HandPosition = inReleaseApex ? 0 : HandClosedRight,
                    RideRightGrabbable = !inReleaseApex
                };
            }
            else
            {
                // Grounded A-frame base pillars flanking fulcrum
                float side = (rank % 2 == 0) ? -1f : 1f;
                float row = (rank / 2) * 0.68f;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + right.x * (side * 0.62f) - fwd.x * row, standFloorY, rootPos.z + right.z * (side * 0.62f) - fwd.z * row),
                    BodyRot = RigMath.FromUnityEulerDeg(12f, rootYaw, 0f),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.28f, -0.34f, 0.28f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.28f, -0.34f, 0.28f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
        }
    }

    // Mode 75: Giant Working Analog Clock (#5)

    private void UpdateGiantAnalogClock(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float standFloorY,
        float orbitSpd, float orbitR, float turnX, double now)
    {
        V3 fwd = NormFlat(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float faceYaw = YawDegFrom(new V3(-fwd.x, 0f, -fwd.z));
        int n = active.Count;
        float radius = Math.Clamp(1.35f + n * 0.14f, 1.4f, 2.65f);
        V3 center = new(anchorPos.x + fwd.x * Math.Max(2.5f, orbitR), standFloorY + radius, anchorPos.z + fwd.z * Math.Max(2.5f, orbitR));

        bool hasHands = n >= 3;
        int dialCount = hasHands ? (n - 2) : n;
        bool turbo = orbitSpd >= 9f || Math.Abs(turnX) > 0.25f;
        DateTime dtNow = DateTime.Now;
        float hourDeg = turbo ? (float)((now * 45.0) % 360.0) : ((dtNow.Hour % 12) + dtNow.Minute / 60f) * 30f;
        float minDeg = turbo ? (float)((now * 320.0) % 360.0) : (dtNow.Minute + dtNow.Second / 60f) * 6f;

        for (int rank = 0; rank < n; rank++)
        {
            if (hasHands && rank == n - 2)
            {
                double hr = hourDeg * Math.PI / 180.0;
                float hx = (float)Math.Sin(hr) * (radius * 0.45f);
                float hy = (float)Math.Cos(hr) * (radius * 0.45f);
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(center.x + right.x * hx, Math.Max(standFloorY, center.y + hy), center.z + right.z * hx),
                    BodyRot = RigMath.FromUnityEulerDeg(0f, faceYaw, -hourDeg),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.08f, 0.36f, 0.12f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.08f, 0.36f, 0.12f),
                    RHandRot = RigMath.Identity,
                    Yaw = faceYaw
                };
            }
            else if (hasHands && rank == n - 1)
            {
                double mr = minDeg * Math.PI / 180.0;
                float mx = (float)Math.Sin(mr) * (radius * 0.68f);
                float my = (float)Math.Cos(mr) * (radius * 0.68f);
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(center.x + right.x * mx, Math.Max(standFloorY, center.y + my), center.z + right.z * mx),
                    BodyRot = RigMath.FromUnityEulerDeg(0f, faceYaw, -minDeg),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.06f, 0.56f, 0.14f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.06f, 0.56f, 0.14f),
                    RHandRot = RigMath.Identity,
                    Yaw = faceYaw
                };
            }
            else
            {
                float a = rank * (2f * (float)Math.PI / Math.Max(1, dialCount));
                float dx = (float)Math.Sin(a) * radius;
                float dy = (float)Math.Cos(a) * radius;
                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(center.x + right.x * dx, Math.Max(standFloorY, center.y + dy), center.z + right.z * dx),
                    BodyRot = RigMath.FromUnityEulerDeg(0f, faceYaw, 0f),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.34f, 0.1f, 0.15f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.34f, 0.1f, 0.15f),
                    RHandRot = RigMath.Identity,
                    Yaw = faceYaw
                };
            }
        }
    }

    // Mode 76: Custom Formation Choreographer (#6)

    private void UpdateCustomFormation(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, float standFloorY)
    {
        V3 fwd = NormFlat(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float yaw = YawDegFrom(fwd);
        V3[] offs = s?.customFormationOffsets;
        bool hasCustom = offs != null && offs.Length > 0;
        int n = active.Count;

        for (int rank = 0; rank < n; rank++)
        {
            var b = active[rank];
            V3 local;
            if (hasCustom)
            {
                local = offs[rank % offs.Length];
            }
            else
            {
                // Clean default semi-circle in front of player until points are tapped with Choreographer gun
                float frac = n > 1 ? (rank / (float)(n - 1)) - 0.5f : 0f;
                float ang = frac * 1.9f;
                local = new V3((float)Math.Sin(ang) * 2.2f, 0f, (float)Math.Cos(ang) * 2.2f + 0.6f);
            }

            float yFloor = standFloorY;
            if (s != null && s.slotFloorY != null && b.Slot >= 0 && b.Slot < s.slotFloorY.Length)
            {
                float fy = s.slotFloorY[b.Slot];
                if (float.IsFinite(fy) && fy > -90000f && fy < 90000f) yFloor = fy;
            }

            float wx = anchorPos.x + right.x * local.x + fwd.x * local.z;
            float wz = anchorPos.z + right.z * local.x + fwd.z * local.z;
            float wy = local.y < 0.35f ? yFloor : (anchorPos.y + local.y);

            slotPoses[b.Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(wx, wy, wz),
                BodyRot = RigMath.FromUnityEulerDeg(0f, yaw, 0f),
                HeadRot = RigMath.Identity,
                LHandPos = DefaultL,
                LHandRot = RigMath.Identity,
                RHandPos = DefaultR,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    private static void ComputeBipedalGaitParams(
        int gait, double now,
        out float speedMult, out float phaseMult, out float strideZ, out float liftY,
        out float bobY, out float crouchDrop, out float jumpY, out float leanDeg, out bool isSitting)
    {
        isSitting = false;
        jumpY = 0f;
        switch (gait)
        {
            case 1: // Jog
                speedMult = 1.30f; phaseMult = 3.8f; strideZ = 0.44f; liftY = 0.30f; bobY = 0.075f; crouchDrop = 0.03f; leanDeg = 12f;
                break;
            case 2: // Sprint
                speedMult = 1.75f; phaseMult = 4.9f; strideZ = 0.50f; liftY = 0.35f; bobY = 0.095f; crouchDrop = 0.06f; leanDeg = 18f;
                break;
            case 3: // Stomp
                speedMult = 0.78f; phaseMult = 2.4f; strideZ = 0.34f; liftY = 0.40f; bobY = 0.090f; crouchDrop = 0.02f; leanDeg = 4f;
                break;
            case 4: // Crouch
                speedMult = 0.55f; phaseMult = 2.2f; strideZ = 0.26f; liftY = 0.16f; bobY = 0.030f; crouchDrop = 0.26f; leanDeg = 16f;
                break;
            case 5: // Sit
                speedMult = 0.00f; phaseMult = 0.0f; strideZ = 0.00f; liftY = 0.00f; bobY = 0.000f; crouchDrop = 0.40f; leanDeg = -6f; isSitting = true;
                break;
            case 6: // Jump Hop
                speedMult = 1.18f; phaseMult = 3.4f; strideZ = 0.38f; liftY = 0.26f; bobY = 0.060f; crouchDrop = 0.00f; leanDeg = 10f;
                jumpY = Math.Abs((float)Math.Sin(now * 3.4)) * 0.55f;
                break;
            default: // Walk
                speedMult = 0.95f; phaseMult = 2.9f; strideZ = 0.38f; liftY = 0.24f; bobY = 0.055f; crouchDrop = 0.00f; leanDeg = 6f;
                break;
        }
    }

    private static Q4 ComputeBipedalFootRot(Q4 legBodyRot, V3 fwd, V3 right, bool isLeftHandBone, float toePitchDeg, bool pointAlongShin = false)
    {
        const float d2r = (float)(Math.PI / 180.0);
        Q4 normBody = RigMath.Normalize(legBodyRot);
        V3 handFwd;
        V3 handUp;
        if (pointAlongShin)
        {
            V3 legDown = RigMath.Rotate(normBody, new V3(0f, 1f, 0f));
            V3 legRight = RigMath.Rotate(normBody, new V3(1f, 0f, 0f));
            handFwd = RigMath.Rotate(RigMath.FromAxisAngle(legRight, toePitchDeg * d2r), legDown);
            handUp = isLeftHandBone ? legRight : new V3(-legRight.x, -legRight.y, -legRight.z);
        }
        else
        {
            handFwd = RigMath.Rotate(RigMath.FromAxisAngle(right, toePitchDeg * d2r), fwd);
            handUp = isLeftHandBone ? right : new V3(-right.x, -right.y, -right.z);
        }
        Q4 ctrlWorld = RigMath.LookRotation(handFwd, handUp);
        Q4 rigWorld = RigMath.Mul(ctrlWorld, isLeftHandBone ? BotWalkSimulator.LeftHandTrackingOffset : BotWalkSimulator.RightHandTrackingOffset);
        return RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(normBody), rigWorld));
    }

    private static Q4 ComputeBipedalArmHandRot(Q4 bodyRot, V3 fwd, V3 right, bool isLeftHandBone, float swingFwdDeg)
    {
        const float d2r = (float)(Math.PI / 180.0);
        Q4 swingQ = RigMath.FromAxisAngle(right, -swingFwdDeg * d2r);
        V3 handFwd = RigMath.Rotate(swingQ, new V3(0f, -1f, 0f)); // fingers point straight down at rest, swing forward/back
        V3 handUp = RigMath.Rotate(swingQ, fwd);                 // thumbs point forward, palms face inward toward thighs
        Q4 ctrlWorld = RigMath.LookRotation(handFwd, handUp);
        Q4 rigWorld = RigMath.Mul(ctrlWorld, isLeftHandBone ? BotWalkSimulator.LeftHandTrackingOffset : BotWalkSimulator.RightHandTrackingOffset);
        return RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(RigMath.Normalize(bodyRot)), rigWorld));
    }

    // Mode 78: Bipedal Monke (2-Bot Linked Upright Upper + Upside-Down Leg Bot)
    // Mode 79: AI Bipedal Monke (Autonomous Roam + Voice Listening + Talking Gestures)

    private void UpdateBipedalMonke(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, bool aiMode, float turnX = 0f)
    {
        ComputeBipedalGaitParams(s.bipedalGait, now,
            out float gSpeed, out float gPhase, out float gStrideZ, out float gLiftY,
            out float gBobY, out float gCrouch, out float gJumpY, out float gLean, out bool gSit);

        float rigSc = EffectiveRigScale(s);
        float topGap = Math.Clamp(s.legTorsoGap > 0.05f ? s.legTorsoGap : 0.34f, 0.24f, 0.52f) * rigSc;
        float kneeBend = Math.Clamp(s.legKneeBend, 0.00f, 0.16f);
        float legH = (0.84f - kneeBend * 0.6f) * rigSc;
        float soloH = StandingRigHeight * rigSc;
        float legSurfY = active.Count >= 2
            ? SampleSlotSurfaceY(s, active[1].Slot, surfaceY)
            : SampleSlotSurfaceY(s, active[0].Slot, surfaceY);
        float baseLegTorsoY = legSurfY + legH - gCrouch * rigSc + gJumpY * rigSc;

        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, baseLegTorsoY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
            aiBipedalHasGoal = false;
            aiBipedalNextPickAt = -100.0;
        }

        bool aiSpeaking = aiMode && (AiBotBrain.IsSpeaking || MicPipeline.AnySlotTtsPlaying);
        phase += dt * 1.6f;

        if (aiMode)
        {
            if (aiSpeaking || gSit)
            {
                moveBlend = Math.Max(0f, moveBlend - dt * 5.0f);
                rootPos = new V3(rootPos.x, baseLegTorsoY, rootPos.z);

                if (aiSpeaking)
                {
                    V3 speakTarget = anchorPos;
                    if (AiBotBrain.LastSpeakerActor > 0 &&
                        LobbyTracker.TryResolveTarget(AiBotBrain.LastSpeakerActor, null, false, now, 0f, out RigPose spPose, out _))
                    {
                        speakTarget = spPose.BodyPos;
                    }
                    V3 toSpeaker = new(speakTarget.x - rootPos.x, 0f, speakTarget.z - rootPos.z);
                    if (toSpeaker.x * toSpeaker.x + toSpeaker.z * toSpeaker.z > 0.04f)
                        rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toSpeaker), 1f - (float)Math.Exp(-8.0 * dt));

                    float maxLvl = Math.Clamp(MicPipeline.CurrentLevel, 0.14f, 1.35f);
                    aiBipedalTalkPhase += dt * (4.0f + maxLvl * 2.2f);
                }
            }
            else
            {
                bool usedUnityNav = false;
                V3 navUnit = default;
                float navThrottle = 0f;
                int leadSlot = active[0].Slot;
                if (s.slotNavDir != null && leadSlot >= 0 && leadSlot < s.slotNavDir.Length)
                {
                    V3 nav = s.slotNavDir[leadSlot];
                    float lenSq = nav.x * nav.x + nav.z * nav.z;
                    if (!float.IsNaN(nav.x) && !float.IsNaN(nav.z) && lenSq > 0.0025f && nav.y > 0.02f)
                    {
                        float inv = 1f / (float)Math.Sqrt(lenSq);
                        navUnit = new V3(nav.x * inv, 0f, nav.z * inv);
                        navThrottle = Math.Clamp(nav.y, 0f, 1f);
                        usedUnityNav = true;
                    }
                }

                if (usedUnityNav)
                {
                    SteerGroundRoot(anchorPos, baseLegTorsoY, joyOnly: true, navUnit, navThrottle, hasJoy: true, walkSpd * 0.82f * Math.Max(0.4f, gSpeed), dt, stopDist: 0f, slither: false);
                }
                else
                {
                    float gx = aiBipedalGoal.x - rootPos.x;
                    float gz = aiBipedalGoal.z - rootPos.z;
                    float gDistSq = gx * gx + gz * gz;
                    if (!aiBipedalHasGoal || now >= aiBipedalNextPickAt || gDistSq < 0.75f * 0.75f)
                    {
                        aiBipedalSeed++;
                        aiBipedalHasGoal = true;
                        aiBipedalNextPickAt = now + 3.5 + (aiBipedalSeed % 4) * 0.8;
                        if (aiBipedalSeed % 3 == 0)
                        {
                            // Periodically approach player anchor
                            aiBipedalGoal = new V3(anchorPos.x, baseLegTorsoY, anchorPos.z);
                        }
                        else
                        {
                            double ang = aiBipedalSeed * 2.3999632; // golden-angle spread around player
                            float r = 2.0f + (aiBipedalSeed % 5) * 0.70f;
                            aiBipedalGoal = new V3(
                                anchorPos.x + (float)Math.Cos(ang) * r,
                                baseLegTorsoY,
                                anchorPos.z + (float)Math.Sin(ang) * r);
                        }
                    }
                    SteerGroundRoot(aiBipedalGoal, baseLegTorsoY, joyOnly: false, joyUnit, joyMag: 0f, hasJoy: false, walkSpd * 0.82f * Math.Max(0.4f, gSpeed), dt, stopDist: 0.70f, slither: false);
                }
            }
        }
        else if (gSit)
        {
            moveBlend = Math.Max(0f, moveBlend - dt * 5.0f);
            rootPos = new V3(rootPos.x, baseLegTorsoY, rootPos.z);
        }
        else
        {
            SteerGroundRoot(anchorPos, baseLegTorsoY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * gSpeed, dt, stopDist: 1.55f, slither: false, turnX: turnX);
            if (!joyOnly && moveBlend < 0.08f)
            {
                V3 toTarget = new(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z);
                if (toTarget.x * toTarget.x + toTarget.z * toTarget.z > 0.04f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toTarget), 1f - (float)Math.Exp(-6.0 * dt));
            }
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        Q4 legHeadRot = (float.IsFinite(s.legHeadRotX) && float.IsFinite(s.legHeadRotY) && float.IsFinite(s.legHeadRotZ))
            ? RigMath.FromUnityEulerDeg(s.legHeadRotX, s.legHeadRotY, s.legHeadRotZ)
            : HiddenInsideBodyHeadRot;
        int k = active.Count;
        int pairCount = k / 2;

        for (int p = 0; p < pairCount; p++)
        {
            int topRank = p * 2;
            int legRank = p * 2 + 1;
            float latOff = pairCount > 1 ? (p - (pairCount - 1) * 0.5f) * 1.15f : 0f;
            float pairSurfY = SampleSlotSurfaceY(s, active[legRank].Slot, surfaceY);

            float wPhase = movePhase * gPhase + p * 0.75f;
            float cycle01 = wPhase / (float)(Math.PI * 2.0);
            float amp = (aiSpeaking || gSit) ? 0f : moveBlend;
            float sinW = (float)Math.Sin(wPhase);
            float cosW = (float)Math.Cos(wPhase);

            float walkBob = (Math.Abs(cosW) * gBobY - Math.Abs(sinW) * 0.03f) * amp;
            float breathe = (float)Math.Sin(phase * 1.8f + p) * 0.010f * (1f - amp * 0.6f);
            float torsoTwist = sinW * (gLean > 14f ? 6.5f : 3.5f) * amp;
            float walkLean = gSit ? -4f : (gCrouch > 0.1f ? 6f : (gLean * 0.5f * amp));

            float wx = rootPos.x + right.x * latOff;
            float wz = rootPos.z + right.z * latOff;

            if (s.walkSimState == 14) // Spider Mode (default I) — procedural world-space foot-locking with delayed rear legs
            {
                float spPitch = s.walkSimPitchDeg > 5f ? Math.Min(s.walkSimPitchDeg, 78f) : 76f;
                float spBaseCycle = s.walkSimPhase > 0.001f ? s.walkSimPhase : cycle01;
                // Weld upper & lower torsos 1:1 — zero yaw lag between bodies; delay lives strictly in the 4 limbs!
                float spLegYaw = rootYaw;
                float spRawSpd = s.walkSimSpeed > 0.01f ? s.walkSimSpeed : amp;
                float spAmp = Math.Clamp(spRawSpd > 0.05f ? Math.Clamp(spRawSpd * 1.15f, 0.35f, 1.25f) : 0f, 0f, 1.25f);
                float spRoll = (float)Math.Sin(spBaseCycle * Math.PI * 2.0) * 5.5f * Math.Clamp(spAmp, 0f, 1f);
                Q4 spUpperRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(spPitch, rootYaw, spRoll));
                V3 spTopPos = new(wx, pairSurfY + 0.54f * rigSc + gJumpY * rigSc, wz);
                Q4 spLowerRot = RigMath.Normalize(RigMath.Mul(spUpperRot, flipZ));
                V3 spLegPos, spArmL, spArmR, spLegL, spLegR;
                Q4 spArmLRot, spArmRRot, spLegLRot, spLegRRot;
                if (p == 0)
                {
                    V3 hipOffSp = RigMath.Rotate(spUpperRot, new V3(0f, -topGap, 0f));
                    V3 legAnchorSp = new(spTopPos.x + hipOffSp.x, Math.Max(pairSurfY + 0.36f * rigSc, spTopPos.y + hipOffSp.y), spTopPos.z + hipOffSp.z);
                    UpdateSpiderFootLockerFlat(spTopPos, legAnchorSp, rootYaw, spLegYaw, pairSurfY, rigSc, dt,
                        out V3 wFL, out V3 wFR, out V3 wBL, out V3 wBR);
                    V3 upN = new(0f, 1f, 0f);
                    ApplySpiderSurfaceUpper(spTopPos, spUpperRot, fwd, right, wFL, upN, wFR, upN, rigSc, out spArmL, out spArmLRot, out spArmR, out spArmRRot);
                    ApplySpiderSurfaceLower(spTopPos, spUpperRot, spLowerRot, fwd, right, topGap, 0f, wBL, upN, wBR, upN, rigSc,
                        out spLegPos, out spLowerRot, out spLegL, out spLegLRot, out spLegR, out spLegRRot);
                }
                else
                {
                    float spBasePhase = spBaseCycle + spiderTurnStepPhase + p * 0.25f;
                    ComputeSpiderUpperHands(spTopPos, spUpperRot, fwd, right, pairSurfY, rigSc, spBasePhase, spAmp, out spArmL, out spArmLRot, out spArmR, out spArmRRot);
                    ComputeSpiderLowerLimbs(spTopPos, spUpperRot, spLegYaw, spPitch, spRoll, pairSurfY, rigSc, topGap, 0f, spBasePhase, spAmp, flipZ,
                        out spLegPos, out spLowerRot, out spLegL, out spLegLRot, out spLegR, out spLegRRot);
                }
                slotPoses[active[legRank].Slot] = new BotFormationPose
                {
                    Valid = true, Pos = spLegPos, BodyRot = spLowerRot, HeadRot = legHeadRot,
                    LHandPos = spLegL, LHandRot = spLegLRot,
                    RHandPos = spLegR, RHandRot = spLegRRot,
                    Yaw = spLegYaw, IsLowerLimbRole = true,
                    UseForwardKneeIK = s.hasLegIkData,
                    TargetBodyRot = s.legIkBodyInitRot,
                    LeftElbowDir = new V3(-s.legIkLeftElbowDir.x, -s.legIkLeftElbowDir.y, -s.legIkLeftElbowDir.z),
                    RightElbowDir = new V3(-s.legIkRightElbowDir.x, -s.legIkRightElbowDir.y, -s.legIkRightElbowDir.z)
                };
                slotPoses[active[topRank].Slot] = new BotFormationPose
                {
                    Valid = true, Pos = spTopPos, BodyRot = spUpperRot,
                    HeadRot = RigMath.FromUnityEulerDeg(-Math.Min(68f, spPitch * 0.90f), 0f, 0f),
                    LHandPos = spArmL, LHandRot = spArmLRot,
                    RHandPos = spArmR, RHandRot = spArmRRot,
                    Yaw = rootYaw,
                    IsLowerLimbRole = false,
                    UseForwardKneeIK = s.hasLegIkData,
                    TargetBodyRot = s.legIkBodyInitRot,
                    LeftElbowDir = new V3(-s.legIkLeftElbowDir.x, -s.legIkLeftElbowDir.y, -s.legIkLeftElbowDir.z),
                    RightElbowDir = new V3(-s.legIkRightElbowDir.x, -s.legIkRightElbowDir.y, -s.legIkRightElbowDir.z)
                };
                continue;
            }
            if (s.walkSimState is 15 or 16 or 17) // Snake (L), Dog 4-Leg (J), Bird (O)
            {
                float cPhase = s.walkSimPhase > 0.001f ? s.walkSimPhase : cycle01;
                float cSpd = s.walkSimSpeed > 0.01f ? s.walkSimSpeed : amp;
                V3 cAnchor = new(wx, pairSurfY + gJumpY * rigSc, wz);
                V3 cTopPos, cLegPos, cArmL, cArmR, cLegL, cLegR;
                Q4 cUpperRot, cHeadRot, cLowerRot, cArmLRot, cArmRRot, cLegLRot, cLegRRot;
                if (s.walkSimState == 15)
                    ComputeSnakePose(cAnchor, rootYaw, pairSurfY, rigSc, topGap, cPhase, cSpd, flipZ, hasPilotPos: false,
                        out cTopPos, out cUpperRot, out cHeadRot, out cArmL, out cArmLRot, out cArmR, out cArmRRot,
                        out cLegPos, out cLowerRot, out cLegL, out cLegLRot, out cLegR, out cLegRRot);
                else if (s.walkSimState == 16)
                    ComputeDogPose(cAnchor, rootYaw, pairSurfY, rigSc, topGap, cPhase, cSpd, now, flipZ, hasPilotPos: false,
                        out cTopPos, out cUpperRot, out cHeadRot, out cArmL, out cArmLRot, out cArmR, out cArmRRot,
                        out cLegPos, out cLowerRot, out cLegL, out cLegLRot, out cLegR, out cLegRRot);
                else
                    ComputeBirdPose(cAnchor, rootYaw, pairSurfY, rigSc, topGap, cPhase, cSpd, now, s.walkSimPitchDeg, -s.walkSimDirX * 16f, s.walkSimDirX, s.walkSimDirZ, flipZ, hasPilotPos: false,
                        out cTopPos, out cUpperRot, out cHeadRot, out cArmL, out cArmLRot, out cArmR, out cArmRRot,
                        out cLegPos, out cLowerRot, out cLegL, out cLegLRot, out cLegR, out cLegRRot);
                float cLowSign = s.walkSimState == 16 ? -1f : 1f;
                float cTopSign = s.walkSimState == 15 ? 1f : -1f;
                slotPoses[active[legRank].Slot] = new BotFormationPose
                {
                    Valid = true, Pos = cLegPos, BodyRot = cLowerRot, HeadRot = legHeadRot,
                    LHandPos = cLegL, LHandRot = cLegLRot,
                    RHandPos = cLegR, RHandRot = cLegRRot,
                    Yaw = rootYaw, IsLowerLimbRole = true,
                    UseForwardKneeIK = s.hasLegIkData,
                    TargetBodyRot = s.legIkBodyInitRot,
                    LeftElbowDir = new V3(s.legIkLeftElbowDir.x * cLowSign, s.legIkLeftElbowDir.y * cLowSign, s.legIkLeftElbowDir.z * cLowSign),
                    RightElbowDir = new V3(s.legIkRightElbowDir.x * cLowSign, s.legIkRightElbowDir.y * cLowSign, s.legIkRightElbowDir.z * cLowSign)
                };
                slotPoses[active[topRank].Slot] = new BotFormationPose
                {
                    Valid = true, Pos = cTopPos, BodyRot = cUpperRot, HeadRot = cHeadRot,
                    LHandPos = cArmL, LHandRot = cArmLRot,
                    RHandPos = cArmR, RHandRot = cArmRRot,
                    Yaw = rootYaw, IsLowerLimbRole = false,
                    UseForwardKneeIK = s.hasLegIkData,
                    TargetBodyRot = s.legIkBodyInitRot,
                    LeftElbowDir = new V3(s.legIkLeftElbowDir.x * cTopSign, s.legIkLeftElbowDir.y * cTopSign, s.legIkLeftElbowDir.z * cTopSign),
                    RightElbowDir = new V3(s.legIkRightElbowDir.x * cTopSign, s.legIkRightElbowDir.y * cTopSign, s.legIkRightElbowDir.z * cTopSign)
                };
                continue;
            }
            // Welded upper + lower rig matching the Legged Puppet / Mode 120 leg system
            float legGap = gSit ? Math.Max(0.24f * rigSc, topGap - 0.02f * rigSc) : topGap;
            float baseLegY = gSit
                ? Math.Max(pairSurfY + 0.10f * rigSc, pairSurfY + 0.10f * rigSc + gJumpY * rigSc)
                : (pairSurfY + legH - gCrouch * rigSc + gJumpY * rigSc + walkBob * rigSc);

            Q4 topBodyRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(walkLean, rootYaw + torsoTwist, cosW * 1.8f * amp));
            V3 topPos = new(wx, baseLegY + legGap + breathe * rigSc, wz);
            V3 hipOff = RigMath.Rotate(topBodyRot, new V3(0f, -legGap, 0f));
            V3 legPos = new(topPos.x + hipOff.x, topPos.y + hipOff.y, topPos.z + hipOff.z);
            Q4 legBodyRot = RigMath.Normalize(RigMath.Mul(topBodyRot, flipZ));

            // New leg poses (Sit straight out on ground, Crouch classic walk, Walk/Sprint classic walk, Idle narrow extended stance)
            V3 legBotRPos, legBotLPos;
            Q4 legBotRRot, legBotLRot;
            if (gSit)
            {
                float sitFootY = Math.Clamp((legPos.y - (pairSurfY + 0.04f * rigSc)) / rigSc + 0.04f, 0.08f, 0.16f);
                legBotRPos = new V3(0.12f, sitFootY, 0.80f);
                legBotLPos = new V3(-0.12f, sitFootY, 0.80f);
                legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, -45f);
                legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, -45f);
            }
            else if (gCrouch > 0.1f)
            {
                float baseY = Math.Clamp((legPos.y - (pairSurfY + 0.04f * rigSc)) / rigSc, 0.44f, 0.54f);
                if (amp > 0.04f)
                {
                    EvaluateClassicWalkLeg(cycle01, 0f, 1f, Math.Clamp(amp, 0.20f, 1.20f), 0.14f, 0.12f, 0.06f, baseY, 0.34f, true, out float lx, out float ly, out float lz, out float lp);
                    EvaluateClassicWalkLeg(cycle01 + 0.5f, 0f, 1f, Math.Clamp(amp, 0.20f, 1.20f), 0.14f, 0.12f, 0.06f, baseY, 0.34f, false, out float rx, out float ry, out float rz, out float rp);
                    legBotRPos = new V3(lx + 0.01f, ly, lz + 0.06f);
                    legBotLPos = new V3(rx - 0.01f, ry, rz + 0.06f);
                    legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, lp * 0.6f);
                    legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, rp * 0.6f);
                }
                else
                {
                    legBotRPos = new V3(0.145f, baseY, 0.08f);
                    legBotLPos = new V3(-0.145f, baseY, 0.08f);
                    legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, -4f);
                    legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, -4f);
                }
            }
            else if (amp > 0.04f)
            {
                float standY = Math.Clamp((legPos.y - (pairSurfY + 0.04f * rigSc)) / rigSc - kneeBend, 0.76f, 0.84f);
                float wkNorm = Math.Clamp(amp * Math.Max(0.45f, gSpeed), 0.15f, 1.35f);
                EvaluateClassicWalkLeg(cycle01, 0f, 1f, wkNorm, gStrideZ, Math.Min(0.28f, gStrideZ), gLiftY, standY, 0.52f, true, out float lx, out float ly, out float lz, out float lp);
                EvaluateClassicWalkLeg(cycle01 + 0.5f, 0f, 1f, wkNorm, gStrideZ, Math.Min(0.28f, gStrideZ), gLiftY, standY, 0.52f, false, out float rx, out float ry, out float rz, out float rp);
                legBotRPos = new V3(lx, ly, lz);
                legBotLPos = new V3(rx, ry, rz);
                legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, lp);
                legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, rp);
            }
            else
            {
                float standY = Math.Clamp((legPos.y - (pairSurfY + 0.04f * rigSc)) / rigSc - kneeBend, 0.76f, 0.84f);
                legBotRPos = new V3(0.115f, standY, 0.02f);
                legBotLPos = new V3(-0.115f, standY, 0.02f);
                legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, 0f);
                legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, 0f);
            }

            // Upper bot arms & palms matching the new Legged Puppet / WalkSim rig
            V3 topLPos, topRPos;
            Q4 topLRot, topRRot, topHeadRot;

            if (aiSpeaking)
            {
                float talkLvl = Math.Clamp(Math.Max(MicPipeline.CurrentLevel, MicPipeline.GetSlotLevel(active[topRank].Slot)), 0.14f, 1.35f);
                int shapeId = AiBotBrain.GetEffectiveSpeakingShape(active[topRank].Slot, s.aiHandShapeMode);
                BotPosePhysics.ComputeSpeakingHandShape(shapeId, aiBipedalTalkPhase, talkLvl, out topLPos, out topLRot, out topRPos, out topRRot);
                topHeadRot = RigMath.FromAxisAngleX((float)Math.Sin(aiBipedalTalkPhase * 1.4f) * (0.09f + 0.12f * talkLvl));
            }
            else if (gSit)
            {
                topLPos = new V3(-0.22f, -0.44f + breathe, 0.18f);
                topRPos = new V3(0.22f, -0.44f + breathe, 0.18f);
                V3 sitF = new(fwd.x * 0.72f, -0.69f, fwd.z * 0.72f);
                topLRot = ComputeFusedUpperHandRot(topBodyRot, fwd, right, isLeft: true, sitF, new V3(0f, -1f, 0f));
                topRRot = ComputeFusedUpperHandRot(topBodyRot, fwd, right, isLeft: false, sitF, new V3(0f, -1f, 0f));
                topHeadRot = RigMath.FromUnityEulerDeg(-2f, (float)Math.Sin(phase * 0.9f + p) * 18f, 0f);
            }
            else if (gCrouch > 0.1f)
            {
                float waddle = amp > 0.04f ? sinW * 0.08f * amp : 0f;
                topLPos = new V3(-0.24f, -0.34f + breathe, 0.16f + waddle);
                topRPos = new V3(0.24f, -0.34f + breathe, 0.16f - waddle);
                V3 crF = new(fwd.x * 0.85f, -0.52f, fwd.z * 0.85f);
                topLRot = ComputeFusedUpperHandRot(topBodyRot, fwd, right, isLeft: true, crF, right);
                topRRot = ComputeFusedUpperHandRot(topBodyRot, fwd, right, isLeft: false, crF, new V3(-right.x, 0f, -right.z));
                topHeadRot = RigMath.FromUnityEulerDeg(-2f + breathe * 90f, (float)Math.Sin(phase * 0.9f + p) * 10f, 0f);
            }
            else
            {
                bool isFast = gSpeed > 1.25f;
                float armRad = isFast ? 0.66f : 0.69f;
                float sw = -cosW * (isFast ? 0.30f : 0.24f) * amp;
                float armY = amp > 0.04f ? -(float)Math.Sqrt(Math.Max(0.30f, armRad * armRad - sw * sw)) : -0.70f;
                float baseZ = amp > 0.04f ? (isFast ? 0.12f : 0.10f) : 0.11f;
                float fwdF = amp > 0.04f ? 0.28f : 0.34f;
                float downF = amp > 0.04f ? -0.90f : -0.94f;
                topLPos = new V3(-0.38f, armY + breathe, baseZ + sw);
                topRPos = new V3(0.38f, armY + breathe, baseZ - sw);
                V3 lF = new(fwd.x * (fwdF + sw * 1.4f), downF, fwd.z * (fwdF + sw * 1.4f));
                V3 rF = new(fwd.x * (fwdF - sw * 1.4f), downF, fwd.z * (fwdF - sw * 1.4f));
                topLRot = ComputeFusedUpperHandRot(topBodyRot, fwd, right, isLeft: true, lF, right);
                topRRot = ComputeFusedUpperHandRot(topBodyRot, fwd, right, isLeft: false, rF, new V3(-right.x, 0f, -right.z));
                topHeadRot = RigMath.FromUnityEulerDeg(-2f + breathe * 90f, (float)Math.Sin(phase * 0.9f + p) * 10f, 0f);
            }

            int upperHandPos = 0;
            bool emoteWelded = false;
            if (s.emote >= 0 && !aiSpeaking)
            {
                bool mirrorPair = s.betaUnlocked && s.betaMirrorDancers && (p % 2 == 1);
                emoteWelded = TryApplyWeldedPairEmote(
                    s, rootYaw, pairSurfY, rigSc, topGap, flipZ, legHeadRot, now, mirrorPair,
                    ref bipedalEmoteFbSeq, ref bipedalEmoteFbIdx, ref bipedalEmoteFbStart,
                    ref topPos, ref topBodyRot, ref topHeadRot,
                    ref topLPos, ref topLRot, ref topRPos, ref topRRot, ref upperHandPos,
                    ref legPos, ref legBodyRot,
                    ref legBotLPos, ref legBotLRot, ref legBotRPos, ref legBotRRot);
            }
            else if (s.emote < 0)
            {
                bipedalEmoteFbSeq = -1;
                bipedalEmoteFbIdx = -1;
            }

            slotPoses[active[legRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = legPos,
                BodyRot = legBodyRot,
                HeadRot = legHeadRot,
                LHandPos = legBotLPos,
                LHandRot = legBotLRot,
                RHandPos = legBotRPos,
                RHandRot = legBotRRot,
                HandPosition = 0,
                Yaw = rootYaw,
                IsLowerLimbRole = true,
                EmoteHandled = emoteWelded
            };

            bool bipedalUpperLockIk = !emoteWelded && !aiSpeaking && !gSit && gCrouch <= 0.1f && s.hasLegIkData;
            slotPoses[active[topRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = topPos,
                BodyRot = topBodyRot,
                HeadRot = topHeadRot,
                LHandPos = topLPos,
                LHandRot = topLRot,
                RHandPos = topRPos,
                RHandRot = topRRot,
                HandPosition = upperHandPos,
                Yaw = rootYaw,
                UseForwardKneeIK = bipedalUpperLockIk,
                TargetBodyRot = s.legIkBodyInitRot,
                LeftElbowDir = new V3(-s.legIkLeftElbowDir.x, -s.legIkLeftElbowDir.y, -s.legIkLeftElbowDir.z),
                RightElbowDir = new V3(-s.legIkRightElbowDir.x, -s.legIkRightElbowDir.y, -s.legIkRightElbowDir.z),
                EmoteHandled = emoteWelded
            };
        }

        // Odd leftover solo bot walks cleanly beside the last bipedal pair
        if (k % 2 == 1)
        {
            int soloRank = k - 1;
            float soloLat = pairCount > 0 ? (pairCount * 0.5f + 0.45f) * 1.15f : 0f;
            float soloSurfY = SampleSlotSurfaceY(s, active[soloRank].Slot, surfaceY);
            float wPhase = movePhase * gPhase + pairCount * 0.75f;
            float amp = (aiSpeaking || gSit) ? 0f : moveBlend;
            float sinW = (float)Math.Sin(wPhase);
            V3 sLPos, sRPos;
            Q4 sLRot, sRRot, sHeadRot;
            if (aiSpeaking)
            {
                float talkLvl = Math.Clamp(Math.Max(MicPipeline.CurrentLevel, MicPipeline.GetSlotLevel(active[soloRank].Slot)), 0.14f, 1.35f);
                int shapeId = AiBotBrain.GetEffectiveSpeakingShape(active[soloRank].Slot, s.aiHandShapeMode);
                BotPosePhysics.ComputeSpeakingHandShape(shapeId, aiBipedalTalkPhase, talkLvl, out sLPos, out sLRot, out sRPos, out sRRot);
                sHeadRot = RigMath.FromAxisAngleX((float)Math.Sin(aiBipedalTalkPhase * 1.4f) * (0.09f + 0.12f * talkLvl));
            }
            else
            {
                sLPos = new V3(-0.30f, -0.34f + Math.Max(0f, -sinW) * 0.10f * amp, 0.22f - sinW * 0.22f * amp);
                sLRot = RigMath.FromUnityEulerDeg(8f + sinW * 16f * amp, 0f, 0f);
                sRPos = new V3(0.30f, -0.34f + Math.Max(0f, sinW) * 0.10f * amp, 0.22f + sinW * 0.22f * amp);
                sRRot = RigMath.FromUnityEulerDeg(8f - sinW * 16f * amp, 0f, 0f);
                sHeadRot = RigMath.Identity;
            }
            slotPoses[active[soloRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + right.x * soloLat, soloSurfY + soloH - gCrouch * 0.5f * rigSc + gJumpY * rigSc, rootPos.z + right.z * soloLat),
                BodyRot = RigMath.FromYawDeg(rootYaw),
                HeadRot = sHeadRot,
                LHandPos = sLPos,
                LHandRot = sLRot,
                RHandPos = sRPos,
                RHandRot = sRRot,
                Yaw = rootYaw
            };
        }
    }

    // Mode 80: 3-Bot Giant Slenderman / Tall Stalker

    private void UpdateGiantSlenderman(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        ComputeBipedalGaitParams(s.bipedalGait, now,
            out float gSpeed, out float gPhase, out float gStrideZ, out float gLiftY,
            out float gBobY, out float gCrouch, out float gJumpY, out float gLean, out bool gSit);

        float rigSc = EffectiveRigScale(s);
        float surfY = active.Count >= 3 ? SampleSlotSurfaceY(s, active[2].Slot, surfaceY) : SampleSlotSurfaceY(s, active[0].Slot, surfaceY);
        float baseLegY = surfY + 0.78f * rigSc - gCrouch * rigSc + gJumpY * rigSc;
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.8f, baseLegY, anchorPos.z + anchorFwd.z * 2.8f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        phase += dt * 1.3f;
        if (gSit)
        {
            moveBlend = Math.Max(0f, moveBlend - dt * 5.0f);
            rootPos = new V3(rootPos.x, baseLegY, rootPos.z);
        }
        else
        {
            SteerGroundRoot(anchorPos, baseLegY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 0.78f * Math.Max(0.45f, gSpeed), dt, stopDist: 2.0f, slither: false, turnX: turnX);
            if (!joyOnly && moveBlend < 0.08f)
            {
                V3 toTarget = new(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z);
                if (toTarget.x * toTarget.x + toTarget.z * toTarget.z > 0.04f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toTarget), 1f - (float)Math.Exp(-5.0 * dt));
            }
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        int k = active.Count;
        int trioCount = k / 3;
        if (trioCount == 0)
        {
            UpdateBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, now, dt, aiMode: false, turnX: turnX);
            return;
        }

        for (int t = 0; t < trioCount; t++)
        {
            int topRank = t * 3;
            int midRank = t * 3 + 1;
            int legRank = t * 3 + 2;
            float latOff = trioCount > 1 ? (t - (trioCount - 1) * 0.5f) * 1.35f : 0f;
            float wx = rootPos.x + right.x * latOff;
            float wz = rootPos.z + right.z * latOff;
            float trioSurfY = SampleSlotSurfaceY(s, active[legRank].Slot, surfaceY);

            float wPhase = movePhase * (gPhase * 0.8f) + t * 0.9f;
            float amp = gSit ? 0f : moveBlend;
            float sinW = (float)Math.Sin(wPhase);
            float cosW = (float)Math.Cos(wPhase);
            float sway = (float)Math.Sin(phase * 1.4f + t) * 4.5f;
            float bob = Math.Abs(sinW) * gBobY * 0.85f * amp;

            float legY = trioSurfY + (0.78f - gCrouch + gJumpY + bob) * rigSc;
            float stanceFootY = Math.Clamp((legY - (trioSurfY + 0.04f * rigSc)) / rigSc, 0.30f, 0.76f);
            Q4 legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(gLean * 0.3f * amp, rootYaw - sinW * 5f * amp, -cosW * 2.0f * amp), flipZ));

            // Stilt legs (upside-down Z-180, head hidden upside-down & backwards)
            slotPoses[active[legRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(wx, legY, wz),
                BodyRot = legBodyRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.16f, Math.Max(0.26f, stanceFootY - Math.Max(0f, -cosW) * gLiftY * amp), (gSit ? 0.54f : 0.04f) - sinW * gStrideZ * amp),
                LHandRot = ComputeBipedalFootRot(legBodyRot, fwd, right, isLeftHandBone: true, gSit ? -35f : (sinW * 18f * amp)),
                RHandPos = new V3(0.16f, Math.Max(0.26f, stanceFootY - Math.Max(0f, cosW) * gLiftY * amp), (gSit ? 0.54f : 0.04f) + sinW * gStrideZ * amp),
                RHandRot = ComputeBipedalFootRot(legBodyRot, fwd, right, isLeftHandBone: false, gSit ? -35f : (-sinW * 18f * amp)),
                HandPosition = 0,
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };

            // Elongated narrow mid-torso (head hidden backwards, arms tucked straight down into legs)
            float midY = legY + 0.46f * rigSc;
            Q4 midBodyRot = RigMath.FromUnityEulerDeg(gLean * 0.5f * amp, rootYaw + sinW * 3.5f * amp, sway * 0.4f);
            slotPoses[active[midRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(wx, midY, wz),
                BodyRot = midBodyRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.14f, -0.58f, 0.02f),
                LHandRot = ComputeBipedalArmHandRot(midBodyRot, fwd, right, isLeftHandBone: true, 0f),
                RHandPos = new V3(0.14f, -0.58f, 0.02f),
                RHandRot = ComputeBipedalArmHandRot(midBodyRot, fwd, right, isLeftHandBone: false, 0f),
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };

            // Tall eerie head/chest with long swaying hanging arms
            float topY = midY + 0.46f * rigSc;
            float creepyTilt = (float)Math.Sin(phase * 1.1f + t) * 14f;
            Q4 topBodyRot = RigMath.FromUnityEulerDeg(gLean * 0.7f * amp, rootYaw + sinW * 6f * amp, sway);
            slotPoses[active[topRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(wx, topY, wz),
                BodyRot = topBodyRot,
                HeadRot = RigMath.FromUnityEulerDeg(8f, (float)Math.Sin(phase * 0.9f) * 18f, creepyTilt),
                LHandPos = new V3(-0.32f, -0.62f + Math.Max(0f, -sinW) * 0.14f * amp, 0.06f - sinW * 0.34f * amp),
                LHandRot = ComputeBipedalArmHandRot(topBodyRot, fwd, right, isLeftHandBone: true, -sinW * 28f * amp),
                RHandPos = new V3(0.32f, -0.62f + Math.Max(0f, sinW) * 0.14f * amp, 0.06f + sinW * 0.34f * amp),
                RHandRot = ComputeBipedalArmHandRot(topBodyRot, fwd, right, isLeftHandBone: false, sinW * 28f * amp),
                Yaw = rootYaw
            };
        }

        // Leftover bots beyond full trios integrate cleanly:
        // rem == 1 extends lead Slenderman into a taller 4-bot torso stack;
        // rem == 2 forms a linked 2-bot Bipedal Shadow Minion alongside.
        int remS = k - trioCount * 3;
        if (remS == 1 && trioCount > 0)
        {
            int extraRank = trioCount * 3;
            int leadTopSlot = active[0].Slot;
            int leadMidSlot = active[1].Slot;
            if (slotPoses.TryGetValue(leadMidSlot, out var leadMid) && slotPoses.TryGetValue(leadTopSlot, out var leadTop))
            {
                float extY = leadMid.Pos.y + 0.36f;
                float sway = (float)Math.Sin(phase * 1.4f) * 4.5f;
                Q4 extRot = RigMath.FromUnityEulerDeg(gLean * 0.5f * (gSit ? 0f : moveBlend), rootYaw, sway * 0.3f);
                slotPoses[active[extraRank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(leadMid.Pos.x, extY, leadMid.Pos.z),
                    BodyRot = extRot,
                    HeadRot = HiddenBackwardsHeadRot,
                    LHandPos = new V3(-0.14f, -0.58f, 0.02f),
                    LHandRot = ComputeBipedalArmHandRot(extRot, fwd, right, isLeftHandBone: true, 0f),
                    RHandPos = new V3(0.14f, -0.58f, 0.02f),
                    RHandRot = ComputeBipedalArmHandRot(extRot, fwd, right, isLeftHandBone: false, 0f),
                    Yaw = rootYaw,
                    IsLowerLimbRole = true
                };
                leadTop.Pos = new V3(leadTop.Pos.x, extY + 0.46f, leadTop.Pos.z);
                slotPoses[leadTopSlot] = leadTop;
            }
        }
        else if (remS == 2)
        {
            int mTopRank = trioCount * 3;
            int mLegRank = trioCount * 3 + 1;
            float lat = ((trioCount - 1) * 0.5f + 1.05f) * 1.35f;
            float mx = rootPos.x + right.x * lat;
            float mz = rootPos.z + right.z * lat;
            float mSurfY = SampleSlotSurfaceY(s, active[mLegRank].Slot, surfaceY);
            float wPhase = movePhase * (gPhase * 0.85f) + 0.6f;
            float amp = gSit ? 0f : moveBlend;
            float sinW = (float)Math.Sin(wPhase);
            float cosW = (float)Math.Cos(wPhase);
            float bob = Math.Abs(sinW) * gBobY * 0.8f * amp;
            float mLegY = mSurfY + 0.78f - gCrouch + gJumpY + bob;
            float mFootY = Math.Clamp(mLegY - (mSurfY + 0.04f), 0.30f, 0.76f);
            Q4 mLegRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(gLean * 0.3f * amp, rootYaw - sinW * 5f * amp, -cosW * 2f * amp), flipZ));
            Q4 mTopRot = RigMath.FromUnityEulerDeg(gLean * 0.6f * amp, rootYaw + sinW * 6f * amp, 0f);
            slotPoses[active[mLegRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(mx, mLegY, mz),
                BodyRot = mLegRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.16f, Math.Max(0.26f, mFootY - Math.Max(0f, -cosW) * gLiftY * amp), 0.04f - sinW * gStrideZ * amp),
                LHandRot = ComputeBipedalFootRot(mLegRot, fwd, right, isLeftHandBone: true, sinW * 18f * amp),
                RHandPos = new V3(0.16f, Math.Max(0.26f, mFootY - Math.Max(0f, cosW) * gLiftY * amp), 0.04f + sinW * gStrideZ * amp),
                RHandRot = ComputeBipedalFootRot(mLegRot, fwd, right, isLeftHandBone: false, -sinW * 18f * amp),
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };
            slotPoses[active[mTopRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(mx, mLegY + 0.41f, mz),
                BodyRot = mTopRot,
                HeadRot = RigMath.FromUnityEulerDeg(6f, (float)Math.Sin(phase * 0.9f) * 14f, 0f),
                LHandPos = new V3(-0.28f, -0.58f + Math.Max(0f, -sinW) * 0.12f * amp, 0.04f - sinW * 0.28f * amp),
                LHandRot = ComputeBipedalArmHandRot(mTopRot, fwd, right, isLeftHandBone: true, -sinW * 24f * amp),
                RHandPos = new V3(0.28f, -0.58f + Math.Max(0f, sinW) * 0.12f * amp, 0.04f + sinW * 0.28f * amp),
                RHandRot = ComputeBipedalArmHandRot(mTopRot, fwd, right, isLeftHandBone: false, sinW * 24f * amp),
                Yaw = rootYaw
            };
        }
    }

    // Mode 81: 4-Bot Centaur (2-bot horse body + 4 walking legs + upright rider torso)

    private void UpdateCentaur(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        ComputeBipedalGaitParams(s.bipedalGait, now,
            out float gSpeed, out float gPhase, out float gStrideZ, out float gLiftY,
            out float gBobY, out float gCrouch, out float gJumpY, out float gLean, out bool gSit);

        float rigSc = EffectiveRigScale(s);
        float surfY = SampleSlotSurfaceY(s, active[0].Slot, surfaceY);
        float baseLegY = surfY + 0.78f * rigSc - gCrouch * 0.8f * rigSc + gJumpY * rigSc;
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.6f, baseLegY, anchorPos.z + anchorFwd.z * 2.6f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        phase += dt * 1.8f;
        if (gSit)
        {
            moveBlend = Math.Max(0f, moveBlend - dt * 5.0f);
            rootPos = new V3(rootPos.x, baseLegY, rootPos.z);
        }
        else
        {
            SteerGroundRoot(anchorPos, baseLegY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 1.08f * Math.Max(0.45f, gSpeed), dt, stopDist: 1.9f, slither: false, turnX: turnX);
            if (!joyOnly && moveBlend < 0.08f)
            {
                V3 toTarget = new(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z);
                if (toTarget.x * toTarget.x + toTarget.z * toTarget.z > 0.04f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toTarget), 1f - (float)Math.Exp(-6.0 * dt));
            }
        }

        if (active.Count < 4)
        {
            UpdateBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, now, dt, aiMode: false, turnX: turnX);
            return;
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        int quadCount = active.Count / 4;

        for (int q = 0; q < quadCount; q++)
        {
            int frontRank = q * 4;
            int rearRank = q * 4 + 1;
            int backRank = q * 4 + 2;
            int riderRank = q * 4 + 3;
            float latOff = quadCount > 1 ? (q - (quadCount - 1) * 0.5f) * 1.45f : 0f;
            float qSurfY = SampleSlotSurfaceY(s, active[frontRank].Slot, surfaceY);

            float tPhase = movePhase * gPhase * 1.15f + q * 0.7f;
            float amp = gSit ? 0f : moveBlend;
            float sinA = (float)Math.Sin(tPhase);
            float cosA = (float)Math.Cos(tPhase);
            float gallopBob = (Math.Abs(cosA) * gBobY - Math.Abs(sinA) * 0.04f) * amp;
            float legBaseY = qSurfY + (0.78f - gCrouch * 0.8f + gJumpY + gallopBob) * rigSc;
            float footY = Math.Clamp((legBaseY - (qSurfY + 0.04f * rigSc)) / rigSc, 0.30f, 0.76f);

            float cx = rootPos.x + right.x * latOff * rigSc;
            float cz = rootPos.z + right.z * latOff * rigSc;
            float fx = cx + fwd.x * 0.44f * rigSc, fz = cz + fwd.z * 0.44f * rigSc;
            float rx = cx - fwd.x * 0.44f * rigSc, rz = cz - fwd.z * 0.44f * rigSc;

            // Front legs (diagonal trot phase, head hidden upside-down & backwards)
            Q4 frontBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(gLean * 0.35f * amp, rootYaw, 0f), flipZ));
            slotPoses[active[frontRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(fx, legBaseY, fz),
                BodyRot = frontBodyRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.16f, Math.Max(0.26f, footY - Math.Max(0f, -cosA) * gLiftY * amp), 0.04f - sinA * gStrideZ * amp),
                LHandRot = ComputeBipedalFootRot(frontBodyRot, fwd, right, isLeftHandBone: true, sinA * 18f * amp),
                RHandPos = new V3(0.16f, Math.Max(0.26f, footY - Math.Max(0f, cosA) * gLiftY * amp), 0.04f + sinA * gStrideZ * amp),
                RHandRot = ComputeBipedalFootRot(frontBodyRot, fwd, right, isLeftHandBone: false, -sinA * 18f * amp),
                HandPosition = 0,
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };

            // Rear legs (opposite diagonal trot phase, head hidden upside-down & backwards)
            Q4 rearBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(-gLean * 0.2f * amp, rootYaw, 0f), flipZ));
            slotPoses[active[rearRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rx, legBaseY - gallopBob * 0.2f, rz),
                BodyRot = rearBodyRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.16f, Math.Max(0.26f, footY - Math.Max(0f, cosA) * gLiftY * amp), 0.04f + sinA * gStrideZ * amp),
                LHandRot = ComputeBipedalFootRot(rearBodyRot, fwd, right, isLeftHandBone: true, -sinA * 18f * amp),
                RHandPos = new V3(0.16f, Math.Max(0.26f, footY - Math.Max(0f, -cosA) * gLiftY * amp), 0.04f - sinA * gStrideZ * amp),
                RHandRot = ComputeBipedalFootRot(rearBodyRot, fwd, right, isLeftHandBone: false, sinA * 18f * amp),
                HandPosition = 0,
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };

            // Horizontal horse barrel/spine pushed forward with head hidden inside chest
            slotPoses[active[backRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(cx + fwd.x * 0.06f * rigSc, legBaseY + 0.14f * rigSc, cz + fwd.z * 0.06f * rigSc),
                BodyRot = FaceDownYawRot(rootYaw, pitchBiasDeg: sinA * 4f * amp),
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.18f, -0.22f, 0.22f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.18f, -0.22f, 0.22f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };

            // Upright humanoid upper torso mounted tightly over front shoulders
            Q4 riderRot = RigMath.FromUnityEulerDeg(gLean * 0.6f * amp, rootYaw + sinA * 6f * amp, 0f);
            slotPoses[active[riderRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(cx + fwd.x * 0.44f * rigSc, legBaseY + 0.41f * rigSc, cz + fwd.z * 0.44f * rigSc),
                BodyRot = riderRot,
                HeadRot = RigMath.FromUnityEulerDeg(-4f, (float)Math.Sin(phase * 1.1f + q) * 16f, 0f),
                LHandPos = new V3(-0.26f, -0.58f + Math.Max(0f, -sinA) * 0.10f * amp, 0.04f - sinA * 0.24f * amp),
                LHandRot = ComputeBipedalArmHandRot(riderRot, fwd, right, isLeftHandBone: true, -sinA * 24f * amp),
                RHandPos = new V3(0.26f, -0.58f + Math.Max(0f, sinA) * 0.10f * amp, 0.04f + sinA * 0.24f * amp),
                RHandRot = ComputeBipedalArmHandRot(riderRot, fwd, right, isLeftHandBone: false, sinA * 24f * amp),
                Yaw = rootYaw
            };
        }

        // Leftover bots beyond full quads: pair into 2-bot Bipedal Foot Soldiers marching alongside the centaur
        int extraStart = quadCount * 4;
        int pairIdx = 0;
        while (extraStart + 1 < active.Count)
        {
            int fTopRank = extraStart;
            int fLegRank = extraStart + 1;
            float lat = ((quadCount - 1) * 0.5f + 1.05f + pairIdx * 0.85f) * 1.45f;
            float fx = rootPos.x + right.x * lat;
            float fz = rootPos.z + right.z * lat;
            float fSurfY = SampleSlotSurfaceY(s, active[fLegRank].Slot, surfaceY);
            float wPhase = movePhase * gPhase + pairIdx * 0.7f;
            float amp = gSit ? 0f : moveBlend;
            float sinW = (float)Math.Sin(wPhase);
            float cosW = (float)Math.Cos(wPhase);
            float fLegY = fSurfY + 0.78f - gCrouch * 0.8f + gJumpY + Math.Abs(sinW) * gBobY * 0.75f * amp;
            float fFootY = Math.Clamp(fLegY - (fSurfY + 0.04f), 0.30f, 0.76f);
            Q4 fLegRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(gLean * 0.3f * amp, rootYaw - sinW * 5f * amp, 0f), flipZ));
            Q4 fTopRot = RigMath.FromUnityEulerDeg(gLean * 0.5f * amp, rootYaw + sinW * 5f * amp, 0f);
            slotPoses[active[fLegRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(fx, fLegY, fz),
                BodyRot = fLegRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.16f, Math.Max(0.26f, fFootY - Math.Max(0f, -cosW) * gLiftY * amp), 0.04f - sinW * gStrideZ * amp),
                LHandRot = ComputeBipedalFootRot(fLegRot, fwd, right, isLeftHandBone: true, sinW * 18f * amp),
                RHandPos = new V3(0.16f, Math.Max(0.26f, fFootY - Math.Max(0f, cosW) * gLiftY * amp), 0.04f + sinW * gStrideZ * amp),
                RHandRot = ComputeBipedalFootRot(fLegRot, fwd, right, isLeftHandBone: false, -sinW * 18f * amp),
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };
            slotPoses[active[fTopRank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(fx, fLegY + 0.41f, fz),
                BodyRot = fTopRot,
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.26f, -0.58f + Math.Max(0f, -sinW) * 0.10f * amp, 0.04f - sinW * 0.24f * amp),
                LHandRot = ComputeBipedalArmHandRot(fTopRot, fwd, right, isLeftHandBone: true, -sinW * 24f * amp),
                RHandPos = new V3(0.26f, -0.58f + Math.Max(0f, sinW) * 0.10f * amp, 0.04f + sinW * 0.24f * amp),
                RHandRot = ComputeBipedalArmHandRot(fTopRot, fwd, right, isLeftHandBone: false, sinW * 24f * amp),
                Yaw = rootYaw
            };
            extraStart += 2;
            pairIdx++;
        }
        for (int extra = extraStart; extra < active.Count; extra++)
        {
            int idx = extra - quadCount * 4;
            float lat = ((quadCount - 1) * 0.5f + 1.05f + pairIdx * 0.85f) * 1.45f;
            float eSurfY = SampleSlotSurfaceY(s, active[extra].Slot, surfaceY);
            float wPhase = movePhase * gPhase + idx * 0.6f;
            float amp = gSit ? 0f : moveBlend;
            float sinW = (float)Math.Sin(wPhase);
            slotPoses[active[extra].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + right.x * lat, eSurfY + StandingRigHeight - gCrouch * 0.5f + gJumpY, rootPos.z + right.z * lat),
                BodyRot = RigMath.FromYawDeg(rootYaw),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.30f, -0.34f + Math.Max(0f, -sinW) * 0.10f * amp, 0.22f - sinW * 0.22f * amp),
                LHandRot = RigMath.FromUnityEulerDeg(8f + sinW * 16f * amp, 0f, 0f),
                RHandPos = new V3(0.30f, -0.34f + Math.Max(0f, sinW) * 0.10f * amp, 0.22f + sinW * 0.22f * amp),
                RHandRot = RigMath.FromUnityEulerDeg(8f - sinW * 16f * amp, 0f, 0f),
                Yaw = rootYaw
            };
        }
    }

    // Mode 82: 2-Bot Bipedal Emote Dancer (grounded legs + Fortnite emoting upper bot)

    private void UpdateBipedalEmoteDancer(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        UpdateBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, now, dt, aiMode: false, turnX: turnX);
        if (s.emote >= 0) return; // Welded emote already locks upper & lower rigs together cleanly
        // Add subtle rhythm bounce on lower-limb leg bots while keeping IsLowerLimbRole = true so emotes only drive top bots
        float beat = (float)Math.Sin(now * 6.2) * 0.03f;
        for (int p = 0; p < active.Count / 2; p++)
        {
            int topSlot = active[p * 2].Slot;
            int legSlot = active[p * 2 + 1].Slot;
            if (slotPoses.TryGetValue(legSlot, out var lp))
            {
                lp.IsLowerLimbRole = true;
                lp.Pos = new V3(lp.Pos.x, lp.Pos.y + Math.Abs(beat) * 0.5f, lp.Pos.z);
                lp.LHandPos = new V3(lp.LHandPos.x, Math.Max(0.45f, lp.LHandPos.y - Math.Abs(beat) * 0.5f), lp.LHandPos.z);
                lp.RHandPos = new V3(lp.RHandPos.x, Math.Max(0.45f, lp.RHandPos.y - Math.Abs(beat) * 0.5f), lp.RHandPos.z);
                slotPoses[legSlot] = lp;
            }
            if (slotPoses.TryGetValue(topSlot, out var tp))
            {
                tp.IsLowerLimbRole = false;
                if (s.emote < 0 && !s.orbitAutoDance)
                {
                    // Lively procedural groove if no Fortnite emote is actively selected
                    float gWave = (float)Math.Sin(now * 6.2 + p * 0.6);
                    tp.LHandPos = new V3(-0.38f, -0.04f + gWave * 0.26f, 0.28f);
                    tp.RHandPos = new V3(0.38f, -0.04f - gWave * 0.26f, 0.28f);
                    tp.BodyRot = RigMath.FromUnityEulerDeg(4f, tp.Yaw + gWave * 16f, gWave * 8f);
                }
                slotPoses[topSlot] = tp;
            }
        }
        if (active.Count % 2 == 1 && s.emote < 0 && !s.orbitAutoDance)
        {
            int soloSlot = active[active.Count - 1].Slot;
            if (slotPoses.TryGetValue(soloSlot, out var sp))
            {
                float gWave = (float)Math.Sin(now * 6.2 + (active.Count / 2) * 0.6);
                sp.LHandPos = new V3(-0.38f, -0.04f + gWave * 0.26f, 0.28f);
                sp.RHandPos = new V3(0.38f, -0.04f - gWave * 0.26f, 0.28f);
                sp.BodyRot = RigMath.FromUnityEulerDeg(4f, sp.Yaw + gWave * 16f, gWave * 8f);
                slotPoses[soloSlot] = sp;
            }
        }
    }

    // Mode 83: 2-Bot Bipedal Bodyguard / Mirror Clone (copies target head & hands)

    private void UpdateBipedalMirrorClone(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        UpdateBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, now, dt, aiMode: false, turnX: turnX);

        bool hasMirror = false;
        Q4 mHead = RigMath.Identity, mLRot = RigMath.Identity, mRRot = RigMath.Identity;
        V3 mLPos = DefaultL, mRPos = DefaultR;

        if (s.poseValid && (s.targetActor <= 0 || s.targetActor == s.localActorNr))
        {
            hasMirror = true;
            mHead = s.headRot;
            mLPos = s.lHandPos; mLRot = s.lHandRot;
            mRPos = s.rHandPos; mRRot = s.rHandRot;
        }
        else if (LobbyTracker.TryResolveTarget(s.targetActor, s.targetName, s.targetAuto, now, 0f, out var tPose, out _))
        {
            hasMirror = true;
            mHead = tPose.HeadRot;
            mLPos = tPose.LHandPos; mLRot = tPose.LHandRot;
            mRPos = tPose.RHandPos; mRRot = tPose.RHandRot;
        }

        if (!hasMirror) return;
        for (int p = 0; p < active.Count / 2; p++)
        {
            int topSlot = active[p * 2].Slot;
            if (slotPoses.TryGetValue(topSlot, out var tp))
            {
                tp.HeadRot = mHead;
                tp.LHandPos = mLPos;
                tp.LHandRot = mLRot;
                tp.RHandPos = mRPos;
                tp.RHandRot = mRRot;
                slotPoses[topSlot] = tp;
            }
        }
        if (active.Count % 2 == 1)
        {
            int soloSlot = active[active.Count - 1].Slot;
            if (slotPoses.TryGetValue(soloSlot, out var sp))
            {
                sp.HeadRot = mHead;
                sp.LHandPos = mLPos;
                sp.LHandRot = mLRot;
                sp.RHandPos = mRPos;
                sp.RHandRot = mRRot;
                slotPoses[soloSlot] = sp;
            }
        }
    }

    // Mode 84: 2-Bot Linked Tag Evader (runs & jukes away from pursuers on 2 legs)

    private void UpdateBipedalTagEvader(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        float walkSpd, double now, float dt)
    {
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, surfaceY + 0.78f, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        V3 pursuer = anchorPos;
        float bestDistSq = float.MaxValue;
        var others = LobbyTracker.GetAllNonBotLatestPoses(now, 5.0);
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i].Pose.BodyPos;
            float dx = o.x - rootPos.x, dz = o.z - rootPos.z;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestDistSq) { bestDistSq = d2; pursuer = o; }
        }

        float awayX = rootPos.x - pursuer.x;
        float awayZ = rootPos.z - pursuer.z;
        float len = (float)Math.Sqrt(awayX * awayX + awayZ * awayZ);
        if (len < 0.05f) { awayX = anchorFwd.x; awayZ = anchorFwd.z; len = 1f; }
        awayX /= len; awayZ /= len;

        // Lateral juke weave so evasion looks playful and lively
        float juke = (float)Math.Sin(now * 2.1) * 0.55f;
        float dirX = awayX - awayZ * juke;
        float dirZ = awayZ + awayX * juke;
        V3 evadeGoal = new(rootPos.x + dirX * 4.5f, surfaceY + 0.86f, rootPos.z + dirZ * 4.5f);

        int savedGait = s.bipedalGait;
        var runState = s.ShallowCopy();
        runState.bipedalGait = savedGait == 0 ? 2 : savedGait; // default to Sprint when evading!
        UpdateBipedalMonke(runState, active, evadeGoal, anchorFwd, surfaceY, joyOnly: false, default, 0f, false, Math.Max(walkSpd, 6.2f), now, dt, aiMode: false);
    }

    // Mode 85: Scaled Bipedal Monke (Assembles ALL bots into ONE count-scaled giant)

    private void UpdateScaledBipedalMonke(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        int k = active.Count;
        if (k <= 2)
        {
            UpdateBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, now, dt, aiMode: false, turnX: turnX);
            return;
        }

        ComputeBipedalGaitParams(s.bipedalGait, now,
            out float gSpeed, out float gPhase, out float gStrideZ, out float gLiftY,
            out float gBobY, out float gCrouch, out float gJumpY, out float gLean, out bool gSit);

        float scale = Math.Clamp((float)Math.Sqrt(k / 2.0), 1.0f, 3.2f);
        float scaledStrideZ = gStrideZ * Math.Clamp(0.85f + 0.35f * scale, 1.0f, 2.2f);
        float scaledLiftY = gLiftY * Math.Clamp(0.85f + 0.25f * scale, 1.0f, 1.8f);
        float scaledBobY = gBobY * Math.Clamp(0.85f + 0.25f * scale, 1.0f, 1.8f);
        float scaledCrouch = Math.Min(0.42f, gCrouch * Math.Clamp(scale * 0.75f, 1.0f, 1.6f));
        float scaledJumpY = gJumpY * Math.Clamp(0.85f + 0.35f * scale, 1.0f, 2.0f);
        float hipWidth = 0.22f * scale;
        float shoulderWidth = 0.42f * scale;
        float stopDist = 1.55f + 0.45f * (scale - 1f);

        float rigSc = EffectiveRigScale(s);
        float refSurfY = SampleSlotSurfaceY(s, active[k - 1].Slot, surfaceY);
        float baseLegTorsoY = Math.Max(refSurfY + 0.40f * rigSc, refSurfY + (0.78f - scaledCrouch + scaledJumpY) * rigSc);

        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, baseLegTorsoY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        phase += dt * 1.45f;
        if (gSit)
        {
            moveBlend = Math.Max(0f, moveBlend - dt * 5.0f);
            rootPos = new V3(rootPos.x, baseLegTorsoY, rootPos.z);
        }
        else
        {
            SteerGroundRoot(anchorPos, baseLegTorsoY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * gSpeed, dt, stopDist: 1.55f, slither: false, turnX: turnX);
            if (!joyOnly && moveBlend < 0.08f)
            {
                V3 toTarget = new(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z);
                if (toTarget.x * toTarget.x + toTarget.z * toTarget.z > 0.04f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toTarget), 1f - (float)Math.Exp(-5.5 * dt));
            }
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);

        float wPhase = movePhase * gPhase;
        float amp = gSit ? 0f : moveBlend;
        float sinW = (float)Math.Sin(wPhase);
        float cosW = (float)Math.Cos(wPhase);
        float walkBob = (Math.Abs(cosW) * gBobY - Math.Abs(sinW) * 0.045f) * amp;
        float hipSway = cosW * 0.045f * amp;
        float breathe = (float)Math.Sin(phase * 1.6f) * 0.014f * (1f - amp * 0.55f);
        float torsoTwist = sinW * (gLean > 14f ? 10.5f : 7.0f) * amp;
        float walkLean = gSit ? gLean : (gCrouch > 0.1f ? gLean : gLean * amp);

        float wx = rootPos.x + right.x * hipSway;
        float wz = rootPos.z + right.z * hipSway;
        float legBaseY = baseLegTorsoY + walkBob * rigSc;
        float stanceFootY = Math.Clamp((legBaseY - (refSurfY + 0.04f * rigSc)) / rigSc, 0.30f, 0.76f);
        float lLiftRaw = Math.Max(0f, cosW);
        float lLiftFrac = lLiftRaw > 0f ? (float)Math.Pow(lLiftRaw, 0.75) : 0f;
        float rLiftRaw = Math.Max(0f, -cosW);
        float rLiftFrac = rLiftRaw > 0f ? (float)Math.Pow(rLiftRaw, 0.75) : 0f;
        float lLift = lLiftFrac * gLiftY * amp;
        float rLift = rLiftFrac * gLiftY * amp;
        float baseFootZ = gSit ? 0.54f : (gCrouch > 0.1f ? 0.18f : 0.04f);
        float lStrideZ = baseFootZ + sinW * gStrideZ * amp;
        float rStrideZ = baseFootZ - sinW * gStrideZ * amp;

        // Same silhouette as Bipedal Monke, stacking ALL extra bots (k - 2) tightly in the middle torso column!
        // Bottom upside-down leg bot (rank = k - 1, hidden backwards head)
        Q4 legRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(walkLean * 0.45f, rootYaw - torsoTwist * 0.5f, -cosW * 2.5f * amp), flipZ));
        slotPoses[active[k - 1].Slot] = new BotFormationPose
        {
            Valid = true,
            Pos = new V3(wx, legBaseY, wz),
            BodyRot = legRot,
            HeadRot = HiddenBackwardsHeadRot,
            LHandPos = new V3(-0.16f, Math.Max(0.26f, stanceFootY - rLift), rStrideZ),
            LHandRot = ComputeBipedalFootRot(legRot, fwd, right, isLeftHandBone: true, gSit ? -35f : (sinW * 20f * rLiftFrac * amp)),
            RHandPos = new V3(0.16f, Math.Max(0.26f, stanceFootY - lLift), lStrideZ),
            RHandRot = ComputeBipedalFootRot(legRot, fwd, right, isLeftHandBone: false, gSit ? -35f : (-sinW * 20f * lLiftFrac * amp)),
            HandPosition = 0,
            Yaw = rootYaw,
            IsLowerLimbRole = true
        };

        // Stacked middle torso bots (ranks 1.. k - 2, hidden backwards heads & tucked arms)
        float segStep = 0.38f * rigSc;
        int midCount = k - 2;
        for (int mIdx = 0; mIdx < midCount; mIdx++)
        {
            int rank = k - 2 - mIdx; // rank 1 is highest mid-torso, rank k-2 is right above leg bot
            float tFrac = (mIdx + 1f) / (midCount + 1f);
            float leanFwd = (float)Math.Sin(walkLean * 0.45f * Math.PI / 180.0) * ((mIdx + 1) * segStep);
            Q4 midRot = RigMath.FromUnityEulerDeg(walkLean * (0.5f + 0.45f * tFrac), rootYaw + torsoTwist * tFrac, cosW * 2.4f * amp);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(wx + fwd.x * leanFwd, legBaseY + (mIdx + 1) * segStep + breathe * tFrac * rigSc, wz + fwd.z * leanFwd),
                BodyRot = midRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.16f, -0.42f, 0.02f),
                LHandRot = ComputeBipedalArmHandRot(midRot, fwd, right, isLeftHandBone: true, 0f),
                RHandPos = new V3(0.16f, -0.42f, 0.02f),
                RHandRot = ComputeBipedalArmHandRot(midRot, fwd, right, isLeftHandBone: false, 0f),
                Yaw = rootYaw,
                IsLowerLimbRole = true
            };
        }

        // Top head & counter-swinging long arms bot (rank = 0)
        float topY = legBaseY + (k - 1) * segStep + 0.03f * rigSc + breathe * rigSc;
        float topLeanFwd = (float)Math.Sin(walkLean * 0.45f * Math.PI / 180.0) * ((k - 1) * segStep);
        float armSwingZ = gStrideZ * 0.95f;
        float lSwing = -sinW * amp;
        float rSwing = sinW * amp;
        Q4 topRot = RigMath.FromUnityEulerDeg(walkLean, rootYaw + torsoTwist, cosW * 3.0f * amp);
        slotPoses[active[0].Slot] = new BotFormationPose
        {
            Valid = true,
            Pos = new V3(wx + fwd.x * topLeanFwd, topY, wz + fwd.z * topLeanFwd),
            BodyRot = topRot,
            HeadRot = RigMath.FromUnityEulerDeg(-2f + breathe * 90f, (float)Math.Sin(phase * 0.9f) * 10f, 0f),
            LHandPos = gSit ? new V3(-0.28f, -0.34f + breathe, 0.24f) : new V3(-0.26f - Math.Abs(lSwing) * 0.03f, -0.58f + Math.Abs(lSwing) * 0.10f + Math.Max(0f, lSwing) * 0.06f + breathe, 0.04f + lSwing * armSwingZ),
            LHandRot = gSit ? ComputeBipedalArmHandRot(topRot, fwd, right, isLeftHandBone: true, 28f) : ComputeBipedalArmHandRot(topRot, fwd, right, isLeftHandBone: true, lSwing * 32f),
            RHandPos = gSit ? new V3(0.28f, -0.34f + breathe, 0.24f) : new V3(0.26f + Math.Abs(rSwing) * 0.03f, -0.58f + Math.Abs(rSwing) * 0.10f + Math.Max(0f, rSwing) * 0.06f + breathe, 0.04f + rSwing * armSwingZ),
            RHandRot = gSit ? ComputeBipedalArmHandRot(topRot, fwd, right, isLeftHandBone: false, 28f) : ComputeBipedalArmHandRot(topRot, fwd, right, isLeftHandBone: false, rSwing * 32f),
            Yaw = rootYaw
        };
    }

    // Mode 86: Rideable King Kong (Count-scaled giant bipedal + shoulder ride seat)

    private void UpdateRideableKingKong(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        UpdateScaledBipedalMonke(s, active, anchorPos, anchorFwd, surfaceY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd, now, dt, turnX: turnX);
        if (active.Count == 0) return;

        int seatSlot = active[0].Slot;
        float bestY = float.MinValue;
        for (int i = 0; i < active.Count; i++)
        {
            if (slotPoses.TryGetValue(active[i].Slot, out var p) && p.Valid && p.Pos.y > bestY)
            {
                bestY = p.Pos.y;
                seatSlot = active[i].Slot;
            }
        }
        if (slotPoses.TryGetValue(seatSlot, out var seatPose))
        {
            seatPose.RHandPos = new V3(0.42f, 0.14f, 0.12f);
            seatPose.RHandRot = RigMath.Identity;
            seatPose.HandPosition = HandClosedRight;
            seatPose.RideRightGrabbable = true;
            slotPoses[seatSlot] = seatPose;
        }
    }

    // Mode 87: Flying Wing / Jet Pack (Attaches directly behind player; BarkFly)

    private void UpdateFlyingWingJetpack(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, double now)
    {
        int k = active.Count;
        if (k == 0) return;
        V3 fwd = NormFlat(anchorFwd);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float yaw = YawDegFrom(fwd);
        float flapDeg = (float)Math.Sin(now * 8.5) * 28f;

        if (k == 1)
        {
            float flap = (float)Math.Sin(now * 8.5) * 0.18f;
            slotPoses[active[0].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(anchorPos.x - fwd.x * 0.42f, anchorPos.y + 0.08f, anchorPos.z - fwd.z * 0.42f),
                BodyRot = RigMath.FromUnityEulerDeg(10f, yaw, 0f),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.68f, 0.12f + flap, -0.18f),
                LHandRot = RigMath.FromUnityEulerDeg(0f, 0f, 35f + flapDeg),
                RHandPos = new V3(0.68f, 0.12f + flap, -0.18f),
                RHandRot = RigMath.FromUnityEulerDeg(0f, 0f, -35f - flapDeg),
                Yaw = yaw
            };
            return;
        }

        int idx = 0;
        if (k >= 5)
        {
            slotPoses[active[idx++].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(anchorPos.x - fwd.x * 0.40f, anchorPos.y + 0.04f, anchorPos.z - fwd.z * 0.40f),
                BodyRot = RigMath.FromUnityEulerDeg(14f, yaw, 0f),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.22f, -0.45f, -0.10f),
                LHandRot = RigMath.FromUnityEulerDeg(-15f, 0f, 0f),
                RHandPos = new V3(0.22f, -0.45f, -0.10f),
                RHandRot = RigMath.FromUnityEulerDeg(-15f, 0f, 0f),
                Yaw = yaw
            };
        }

        int wingTotal = k - idx;
        for (int w = 0; w < wingTotal; w++)
        {
            bool isLeft = (w % 2) == 0;
            int tier = w / 2;
            float sideSign = isLeft ? -1f : 1f;
            float wingSpan = 0.52f + tier * 0.48f;
            float sweepBack = -0.35f - tier * 0.18f;
            float flapWave = (float)Math.Sin(now * 8.5 - tier * 0.45);
            float flapY = flapWave * (0.28f + tier * 0.12f);
            float bankRoll = sideSign * (-flapWave * 28f - 10f);

            slotPoses[active[idx++].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(
                    anchorPos.x + right.x * (sideSign * wingSpan) + fwd.x * sweepBack,
                    anchorPos.y + 0.16f + tier * 0.06f + flapY,
                    anchorPos.z + right.z * (sideSign * wingSpan) + fwd.z * sweepBack),
                BodyRot = FaceDownYawRot(yaw, pitchBiasDeg: 18f, rollDeg: bankRoll),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.32f, 0f, -0.22f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.32f, 0f, -0.22f),
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 88: Count-Scaled Giant Spider / Hydra (Follow + Joystick)

    private void UpdateScaledSpiderHydra(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        int k = active.Count;
        if (k == 0) return;

        float scale = Math.Clamp((float)Math.Sqrt(k / 3.0), 1.0f, 2.6f);
        float baseY = surfaceY + 0.62f;
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * (2.4f + 0.4f * (scale - 1f)), baseY, anchorPos.z + anchorFwd.z * (2.4f + 0.4f * (scale - 1f)));
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        phase += dt * 2.2f;
        SteerGroundRoot(anchorPos, baseY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 0.92f, dt, stopDist: 1.85f + 0.4f * (scale - 1f), slither: false, turnX: turnX);
        if (!joyOnly && moveBlend < 0.08f)
        {
            V3 toTarget = new(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z);
            if (toTarget.x * toTarget.x + toTarget.z * toTarget.z > 0.04f)
                rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toTarget), 1f - (float)Math.Exp(-5.5 * dt));
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float amp = Math.Max(0.18f, moveBlend);

        int headCount, bodyCount, legCount;
        if (k <= 3)
        {
            bodyCount = 1;
            headCount = k - 1;
            legCount = 0;
        }
        else
        {
            headCount = Math.Clamp(k / 3, 1, 5);
            bodyCount = k >= 10 ? 2 : 1;
            legCount = k - headCount - bodyCount;
        }

        int rank = 0;
        // Central thorax/abdomen
        for (int b = 0; b < bodyCount; b++)
        {
            float bOff = -b * 0.72f;
            float bob = (float)Math.Sin(phase * 2.0f + b) * 0.05f * amp;
            slotPoses[active[rank++].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + fwd.x * bOff, rootPos.y + bob, rootPos.z + fwd.z * bOff),
                BodyRot = FaceDownYawRot(rootYaw, pitchBiasDeg: 0f, rollDeg: (float)Math.Sin(phase + b) * 4f * amp),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.34f, -0.25f, 0.25f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.34f, -0.25f, 0.25f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw
            };
        }

        // Elevated sinuous hydra heads
        for (int h = 0; h < headCount; h++)
        {
            float spread = headCount > 1 ? (h - (headCount - 1) * 0.5f) * 0.62f : 0f;
            float swayX = (float)Math.Sin(phase * 1.9f + h * 1.4f) * 0.22f;
            float strikeZ = (float)Math.Cos(phase * 2.3f + h * 1.7f) * 0.20f;
            float headLift = 0.58f + (headCount - Math.Abs(h - (headCount - 1) * 0.5f)) * 0.14f + (float)Math.Sin(phase * 1.6f + h) * 0.12f;
            float hYaw = rootYaw + (h - (headCount - 1) * 0.5f) * 14f + swayX * 35f;

            slotPoses[active[rank++].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(
                    rootPos.x + right.x * (spread + swayX) + fwd.x * (0.78f + strikeZ),
                    rootPos.y + headLift,
                    rootPos.z + right.z * (spread + swayX) + fwd.z * (0.78f + strikeZ)),
                BodyRot = RigMath.FromUnityEulerDeg(22f, hYaw, swayX * 18f),
                HeadRot = RigMath.FromUnityEulerDeg(-18f, swayX * 40f, 0f),
                LHandPos = new V3(-0.22f, -0.18f, 0.40f),
                LHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, 0f),
                RHandPos = new V3(0.22f, -0.18f, 0.40f),
                RHandRot = RigMath.FromUnityEulerDeg(-25f, 0f, 0f),
                Yaw = hYaw
            };
        }

        // Articulated crawling spider legs in alternating tripod wave gait
        for (int l = 0; l < legCount; l++)
        {
            bool isLeft = (l % 2) == 0;
            int pairIdx = l / 2;
            int totalPairs = Math.Max(1, (legCount + 1) / 2);
            float sideSign = isLeft ? -1f : 1f;
            float rowZ = (totalPairs > 1 ? (0.55f - pairIdx * (1.5f / (totalPairs - 1))) : 0f);
            float legSpan = 0.85f + (pairIdx % 2) * 0.25f + 0.12f * (scale - 1f);
            float gaitPhase = movePhase * 2.8f + pairIdx * 1.1f + (isLeft ? 0f : (float)Math.PI);
            float stepLift = Math.Max(0f, (float)Math.Sin(gaitPhase)) * 0.26f * amp;
            float stepFwd = (float)Math.Cos(gaitPhase) * 0.24f * amp;
            float legSurfY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);

            slotPoses[active[rank++].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(
                    rootPos.x + right.x * (sideSign * legSpan) + fwd.x * (rowZ + stepFwd),
                    legSurfY + 0.34f + stepLift,
                    rootPos.z + right.z * (sideSign * legSpan) + fwd.z * (rowZ + stepFwd)),
                BodyRot = RigMath.FromUnityEulerDeg(0f, rootYaw + sideSign * 75f, sideSign * -22f),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.28f, -0.32f, 0.25f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.28f, -0.32f, 0.25f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw
            };
        }
    }

    // Mode 89: Rideable Monke Throne / Royal Chariot (Hovering seat + escorts)

    private void UpdateMonkeThroneChariot(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float standFloorY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        int k = active.Count;
        if (k == 0) return;

        float hoverY = standFloorY + 0.70f + (float)Math.Sin(now * 2.2) * 0.08f;
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, hoverY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        SteerGroundRoot(anchorPos, hoverY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * 0.95f, dt, stopDist: 1.65f, slither: false, turnX: turnX);
        if (!joyOnly && moveBlend < 0.08f)
        {
            V3 toTarget = new(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z);
            if (toTarget.x * toTarget.x + toTarget.z * toTarget.z > 0.04f)
                rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toTarget), 1f - (float)Math.Exp(-6.0 * dt));
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        int coreCount = Math.Min(k, 3);

        // Rank 0: Seat Base with closed rideable right hand
        slotPoses[active[0].Slot] = new BotFormationPose
        {
            Valid = true,
            Pos = new V3(rootPos.x, rootPos.y, rootPos.z),
            BodyRot = FaceDownYawRot(rootYaw, pitchBiasDeg: 0f, rollDeg: 0f),
            HeadRot = RigMath.Identity,
            LHandPos = new V3(-0.34f, 0.14f, 0.20f),
            LHandRot = RigMath.Identity,
            RHandPos = new V3(0.0f, 0.22f, 0.36f),
            RHandRot = RigMath.Identity,
            Yaw = rootYaw,
            HandPosition = HandClosedRight,
            RideRightGrabbable = true
        };

        // Rank 1: Ornate Backrest
        if (coreCount >= 2)
        {
            slotPoses[active[1].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x - fwd.x * 0.48f, rootPos.y + 0.56f, rootPos.z - fwd.z * 0.48f),
                BodyRot = RigMath.FromYawDeg(rootYaw),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.42f, 0.18f, 0.30f),
                LHandRot = RigMath.FromUnityEulerDeg(-15f, 0f, -25f),
                RHandPos = new V3(0.42f, 0.18f, 0.30f),
                RHandRot = RigMath.FromUnityEulerDeg(-15f, 0f, 25f),
                Yaw = rootYaw
            };
        }

        // Rank 2: Lower Chariot Carrier / Armrest Support
        if (coreCount >= 3)
        {
            slotPoses[active[2].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x + fwd.x * 0.42f, rootPos.y - 0.16f, rootPos.z + fwd.z * 0.42f),
                BodyRot = RigMath.FromUnityEulerDeg(-12f, rootYaw, 0f),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.46f, 0.24f, -0.32f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.46f, 0.24f, -0.32f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw
            };
        }

        // Remaining bots: Royal Escort Guards flanking left/right/ahead with salute poses
        int escortCount = k - coreCount;
        for (int e = 0; e < escortCount; e++)
        {
            int rank = coreCount + e;
            float side = (e % 2 == 0) ? -1f : 1f;
            int row = e / 2;
            float fwdOff = row == 0 ? 1.15f : (0.55f - row * 0.95f);
            float latOff = side * (1.28f + (row % 2) * 0.38f);
            float bob = (float)Math.Sin(now * 3.0 + e * 0.9) * 0.08f;

            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(
                    rootPos.x + fwd.x * fwdOff + right.x * latOff,
                    rootPos.y + 0.08f + bob,
                    rootPos.z + fwd.z * fwdOff + right.z * latOff),
                BodyRot = RigMath.FromYawDeg(rootYaw),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.28f, -0.22f, 0.20f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.24f, 0.34f, 0.26f),
                RHandRot = RigMath.FromUnityEulerDeg(-45f, -20f, 0f),
                Yaw = rootYaw
            };
        }
    }

    // Mode 90: Bot Trampoline / Launch Pad (Flat circle locked hands + bounce flex)

    private void UpdateBotTrampolinePad(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now)
    {
        int k = active.Count;
        if (k == 0) return;

        float padY = surfaceY + 0.14f;
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.2f, padY, anchorPos.z + anchorFwd.z * 2.2f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        float radius = k <= 1 ? 0f : Math.Clamp(0.55f + k * 0.09f, 0.65f, 1.45f);
        float flex = (float)Math.Sin(now * 5.2) * 0.055f;

        for (int i = 0; i < k; i++)
        {
            float ang = (float)(Math.PI * 2.0 * i / Math.Max(1, k));
            float px = rootPos.x + (float)Math.Cos(ang) * radius;
            float pz = rootPos.z + (float)Math.Sin(ang) * radius;
            float faceInYaw = k <= 1 ? rootYaw : YawDegFrom(new V3(rootPos.x - px, 0f, rootPos.z - pz));

            slotPoses[active[i].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(px, padY + flex, pz),
                BodyRot = FaceDownYawRot(faceInYaw, pitchBiasDeg: 0f, rollDeg: 0f),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.24f, 0.10f, 0.56f),
                LHandRot = RigMath.FromUnityEulerDeg(-10f, 15f, 0f),
                RHandPos = new V3(0.24f, 0.10f, 0.56f),
                RHandRot = RigMath.FromUnityEulerDeg(-10f, -15f, 0f),
                Yaw = faceInYaw
            };
        }
    }

    // Mode 91: Bipedal Fight Club (Two 2-bot bipedal monkes box + cheering crowd)

    private void UpdateBipedalFightClub(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        int k = active.Count;
        if (k == 0) return;

        float rigSc = EffectiveRigScale(s);
        float legY = surfaceY + 0.78f * rigSc;
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.6f, legY, anchorPos.z + anchorFwd.z * 2.6f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        phase += dt * 3.8f;
        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);

        float bout = (float)Math.Sin(phase * 0.9f);
        float aPunch = Math.Max(0f, (float)Math.Sin(phase * 2.4f));
        float bPunch = Math.Max(0f, (float)Math.Sin(phase * 2.4f + Math.PI));

        void PlaceFighterBoxer(int topSlot, int legSlot, bool isA, float sideSign, float punch, float enemyPunch)
        {
            float yaw = YawDegFrom(new V3(-right.x * sideSign, 0f, -right.z * sideSign));
            V3 fFwd = ForwardFromYaw(yaw);
            V3 fRight = new(fFwd.z, 0f, -fFwd.x);
            float bounce = Math.Abs((float)Math.Sin(phase * 1.8f + (isA ? 0f : 1.5f))) * 0.08f;
            float sway = (isA ? bout : -bout) * 0.14f;
            float fx = rootPos.x + right.x * (sideSign * 0.72f) + fFwd.x * (punch * 0.14f - enemyPunch * 0.10f) + fwd.x * sway;
            float fz = rootPos.z + right.z * (sideSign * 0.72f) + fFwd.z * (punch * 0.14f - enemyPunch * 0.10f) + fwd.z * sway;
            float footW = (float)Math.Sin(phase * 2.0f + (isA ? 0f : 2.1f));

            if (legSlot >= 0)
            {
                Q4 legRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(enemyPunch * -8f, yaw, 0f), flipZ));
                slotPoses[legSlot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(fx, legY + bounce, fz),
                    BodyRot = legRot,
                    HeadRot = HiddenBackwardsHeadRot,
                    LHandPos = new V3(-0.16f, 0.74f, 0.04f - footW * 0.18f),
                    LHandRot = ComputeBipedalFootRot(legRot, fFwd, fRight, isLeftHandBone: true, footW * 12f),
                    RHandPos = new V3(0.16f, 0.74f, 0.04f + footW * 0.18f),
                    RHandRot = ComputeBipedalFootRot(legRot, fFwd, fRight, isLeftHandBone: false, -footW * 12f),
                    HandPosition = 0,
                    Yaw = yaw,
                    IsLowerLimbRole = true
                };
            }

            float topY = legSlot >= 0 ? (legY + 0.41f * rigSc + bounce * rigSc) : (surfaceY + StandingRigHeight * rigSc + bounce * rigSc);
            float twist = (punch - enemyPunch * 0.5f) * 26f * (isA ? 1f : -1f);
            bool jabLeft = Math.Sin(phase * 1.2f + (isA ? 0f : 1.0f)) >= 0.0;
            V3 lHand = jabLeft
                ? new V3(-0.16f, 0.08f, 0.34f + punch * 0.48f)
                : new V3(-0.22f, 0.14f, 0.32f);
            V3 rHand = !jabLeft
                ? new V3(0.16f, 0.08f, 0.34f + punch * 0.48f)
                : new V3(0.22f, 0.14f, 0.32f);

            slotPoses[topSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(fx, topY, fz),
                BodyRot = RigMath.FromUnityEulerDeg(punch * 16f - enemyPunch * 12f, yaw + twist, sway * 18f),
                HeadRot = RigMath.FromUnityEulerDeg(enemyPunch * -15f, -twist * 0.5f, sway * 35f),
                LHandPos = lHand,
                LHandRot = RigMath.FromUnityEulerDeg(-15f, 0f, 0f),
                RHandPos = rHand,
                RHandRot = RigMath.FromUnityEulerDeg(-15f, 0f, 0f),
                Yaw = yaw
            };
        }

        if (k >= 4)
        {
            PlaceFighterBoxer(active[0].Slot, active[1].Slot, isA: true, sideSign: -1f, punch: aPunch, enemyPunch: bPunch);
            PlaceFighterBoxer(active[2].Slot, active[3].Slot, isA: false, sideSign: 1f, punch: bPunch, enemyPunch: aPunch);

            int crowdCount = k - 4;
            for (int c = 0; c < crowdCount; c++)
            {
                int rank = 4 + c;
                float ang = (float)(Math.PI * 2.0 * c / Math.Max(1, crowdCount)) + (float)Math.PI * 0.5f;
                float cx = rootPos.x + (float)Math.Cos(ang) * 2.4f;
                float cz = rootPos.z + (float)Math.Sin(ang) * 2.4f;
                float cYaw = YawDegFrom(new V3(rootPos.x - cx, 0f, rootPos.z - cz));
                float cheer = Math.Max(0f, (float)Math.Sin(phase * 1.9f + c * 1.3f));
                float cSurfY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);

                slotPoses[active[rank].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(cx, cSurfY + StandingRigHeight + cheer * 0.24f, cz),
                    BodyRot = RigMath.FromYawDeg(cYaw),
                    HeadRot = RigMath.FromUnityEulerDeg(-8f * cheer, 0f, 0f),
                    LHandPos = new V3(-0.32f, 0.28f + cheer * 0.28f, 0.20f),
                    LHandRot = RigMath.FromUnityEulerDeg(-45f, 0f, 0f),
                    RHandPos = new V3(0.32f, 0.28f + cheer * 0.28f, 0.20f),
                    RHandRot = RigMath.FromUnityEulerDeg(-45f, 0f, 0f),
                    Yaw = cYaw
                };
            }
        }
        else if (k >= 2)
        {
            PlaceFighterBoxer(active[0].Slot, -1, isA: true, sideSign: -1f, punch: aPunch, enemyPunch: bPunch);
            PlaceFighterBoxer(active[1].Slot, -1, isA: false, sideSign: 1f, punch: bPunch, enemyPunch: aPunch);
            if (k == 3)
            {
                float cSurfY = SampleSlotSurfaceY(s, active[2].Slot, surfaceY);
                slotPoses[active[2].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x - fwd.x * 1.85f, cSurfY + StandingRigHeight, rootPos.z - fwd.z * 1.85f),
                    BodyRot = RigMath.FromYawDeg(rootYaw),
                    HeadRot = RigMath.Identity,
                    LHandPos = new V3(-0.30f, 0.20f, 0.24f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.30f, 0.20f, 0.24f),
                    RHandRot = RigMath.Identity,
                    Yaw = rootYaw
                };
            }
        }
        else
        {
            PlaceFighterBoxer(active[0].Slot, -1, isA: true, sideSign: 0f, punch: aPunch, enemyPunch: bPunch);
        }
    }

    // Mode 92: Bipedal Squad Sync (V-formation synced bipedal squad + commander)

    private void UpdateBipedalSquadSync(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float walkSpd, double now, float dt, float turnX = 0f)
    {
        int k = active.Count;
        if (k == 0) return;

        ComputeBipedalGaitParams(s.bipedalGait, now,
            out float gSpeed, out float gPhase, out float gStrideZ, out float gLiftY,
            out float gBobY, out float gCrouch, out float gJumpY, out float gLean, out bool gSit);

        float rigSc = EffectiveRigScale(s);
        float baseLegY = Math.Max(surfaceY + 0.40f * rigSc, surfaceY + (0.78f - gCrouch + gJumpY) * rigSc);
        if (!initialized)
        {
            initialized = true;
            rootPos = new V3(anchorPos.x + anchorFwd.x * 2.4f, baseLegY, anchorPos.z + anchorFwd.z * 2.4f);
            rootYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        }

        phase += dt * 1.55f;
        if (gSit)
        {
            moveBlend = Math.Max(0f, moveBlend - dt * 5.0f);
            rootPos = new V3(rootPos.x, baseLegY, rootPos.z);
        }
        else
        {
            SteerGroundRoot(anchorPos, baseLegY, joyOnly, joyUnit, joyMag, hasJoy, walkSpd * gSpeed, dt, stopDist: 1.75f, slither: false, turnX: turnX);
            if (!joyOnly && moveBlend < 0.08f)
            {
                V3 toTarget = new(anchorPos.x - rootPos.x, 0f, anchorPos.z - rootPos.z);
                if (toTarget.x * toTarget.x + toTarget.z * toTarget.z > 0.04f)
                    rootYaw = LerpAngleDeg(rootYaw, YawDegFrom(toTarget), 1f - (float)Math.Exp(-6.0 * dt));
            }
        }

        V3 fwd = ForwardFromYaw(rootYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        float wPhase = movePhase * gPhase;
        float amp = gSit ? 0f : moveBlend;
        float sinW = (float)Math.Sin(wPhase);
        float cosW = (float)Math.Cos(wPhase);
        float walkBob = (Math.Abs(cosW) * gBobY - Math.Abs(sinW) * 0.045f) * amp;
        float hipSway = cosW * 0.045f * amp;
        float walkLean = gSit ? gLean : (gCrouch > 0.1f ? gLean : gLean * amp);
        float torsoTwist = sinW * 7.5f * amp;
        float lLiftRaw = Math.Max(0f, cosW);
        float lLiftFrac = lLiftRaw > 0f ? (float)Math.Pow(lLiftRaw, 0.75) : 0f;
        float rLiftRaw = Math.Max(0f, -cosW);
        float rLiftFrac = rLiftRaw > 0f ? (float)Math.Pow(rLiftRaw, 0.75) : 0f;
        float lLift = lLiftFrac * gLiftY * amp;
        float rLift = rLiftFrac * gLiftY * amp;
        float baseFootZ = gSit ? 0.54f : (gCrouch > 0.1f ? 0.18f : 0.04f);
        float lStrideZ = baseFootZ + sinW * gStrideZ * amp;
        float rStrideZ = baseFootZ - sinW * gStrideZ * amp;

        void PlaceSyncPair(int topSlot, int legSlot, float lat, float back)
        {
            float px = rootPos.x + right.x * (lat + hipSway) + fwd.x * back;
            float pz = rootPos.z + right.z * (lat + hipSway) + fwd.z * back;
            float pSurfY = SampleSlotSurfaceY(s, legSlot, surfaceY);
            float pLegY = Math.Max(pSurfY + 0.40f * rigSc, pSurfY + (0.78f - gCrouch + gJumpY + walkBob) * rigSc);
            float stanceFootY = Math.Clamp((pLegY - (pSurfY + 0.04f * rigSc)) / rigSc, 0.30f, 0.76f);
            float topGap = Math.Clamp(s.legTorsoGap > 0.05f ? s.legTorsoGap : 0.34f, 0.24f, 0.52f) * rigSc;
            Q4 legHeadRot = (float.IsFinite(s.legHeadRotX) && float.IsFinite(s.legHeadRotY) && float.IsFinite(s.legHeadRotZ))
                ? RigMath.FromUnityEulerDeg(s.legHeadRotX, s.legHeadRotY, s.legHeadRotZ)
                : HiddenInsideBodyHeadRot;
            Q4 legRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(walkLean * 0.45f, rootYaw - torsoTwist * 0.5f, -cosW * 2.5f * amp), flipZ));
            V3 legPos = new(px, pLegY, pz);
            V3 legLPos = new(-0.16f, Math.Max(0.26f, stanceFootY - rLift), rStrideZ);
            Q4 legLRot = ComputeBipedalFootRot(legRot, fwd, right, isLeftHandBone: true, gSit ? -35f : (sinW * 20f * rLiftFrac * amp));
            V3 legRPos = new(0.16f, Math.Max(0.26f, stanceFootY - lLift), lStrideZ);
            Q4 legRRot = ComputeBipedalFootRot(legRot, fwd, right, isLeftHandBone: false, gSit ? -35f : (-sinW * 20f * lLiftFrac * amp));

            float armSwingZ = gStrideZ * 0.95f;
            float lSwing = -sinW * amp;
            float rSwing = sinW * amp;
            float leanFwdOff = (float)Math.Sin(walkLean * 0.45f * Math.PI / 180.0) * 0.41f * rigSc;
            Q4 topRot = RigMath.FromUnityEulerDeg(walkLean, rootYaw + torsoTwist, cosW * 3.0f * amp);
            V3 topPos = new(px + fwd.x * leanFwdOff, pLegY + topGap, pz + fwd.z * leanFwdOff);
            Q4 topHeadRot = RigMath.Identity;
            V3 topLPos = new(-0.26f - Math.Abs(lSwing) * 0.03f, -0.58f + Math.Abs(lSwing) * 0.10f + Math.Max(0f, lSwing) * 0.06f, 0.04f + lSwing * armSwingZ);
            Q4 topLRot = ComputeBipedalArmHandRot(topRot, fwd, right, isLeftHandBone: true, lSwing * 32f);
            V3 topRPos = new(0.26f + Math.Abs(rSwing) * 0.03f, -0.58f + Math.Abs(rSwing) * 0.10f + Math.Max(0f, rSwing) * 0.06f, 0.04f + rSwing * armSwingZ);
            Q4 topRRot = ComputeBipedalArmHandRot(topRot, fwd, right, isLeftHandBone: false, rSwing * 32f);
            int topHandPos = 0;

            bool emoteWelded = false;
            if (s.emote >= 0)
            {
                emoteWelded = TryApplyWeldedPairEmote(
                    s, rootYaw, pSurfY, rigSc, topGap, flipZ, legHeadRot, now, mirrorPair: false,
                    ref bipedalEmoteFbSeq, ref bipedalEmoteFbIdx, ref bipedalEmoteFbStart,
                    ref topPos, ref topRot, ref topHeadRot,
                    ref topLPos, ref topLRot, ref topRPos, ref topRRot, ref topHandPos,
                    ref legPos, ref legRot,
                    ref legLPos, ref legLRot, ref legRPos, ref legRRot);
            }

            slotPoses[legSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = legPos,
                BodyRot = legRot,
                HeadRot = legHeadRot,
                LHandPos = legLPos,
                LHandRot = legLRot,
                RHandPos = legRPos,
                RHandRot = legRRot,
                HandPosition = 0,
                Yaw = rootYaw,
                IsLowerLimbRole = true,
                EmoteHandled = emoteWelded
            };
            slotPoses[topSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = topPos,
                BodyRot = topRot,
                HeadRot = topHeadRot,
                LHandPos = topLPos,
                LHandRot = topLRot,
                RHandPos = topRPos,
                RHandRot = topRRot,
                HandPosition = topHandPos,
                Yaw = rootYaw,
                EmoteHandled = emoteWelded
            };
        }

        int rank = 0;
        if (k >= 8)
        {
            // 4-bot Mini-Scaled Squad Commander at V-formation apex (ranks 0..3)
            float cmdSurfY = SampleSlotSurfaceY(s, active[3].Slot, surfaceY);
            float cmdLegY = Math.Max(cmdSurfY + 0.40f, cmdSurfY + 0.78f - gCrouch + gJumpY + walkBob);
            float cmdStanceFootY = Math.Clamp(cmdLegY - (cmdSurfY + 0.04f), 0.30f, 0.76f);
            for (int side = 0; side < 2; side++)
            {
                bool isLeft = side == 0;
                float sgn = isLeft ? -1f : 1f;
                int legR = isLeft ? 2 : 3;
                float strideS = isLeft ? lStrideZ : rStrideZ;
                float liftS = isLeft ? lLift : rLift;
                float liftFracS = isLeft ? lLiftFrac : rLiftFrac;
                Q4 legRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(walkLean * 0.35f, rootYaw - torsoTwist * 0.4f, -cosW * 2.0f * amp), flipZ));
                slotPoses[active[legR].Slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(rootPos.x + right.x * (sgn * 0.30f) + fwd.x * (strideS * 0.4f), cmdLegY + liftS * 0.25f, rootPos.z + right.z * (sgn * 0.30f) + fwd.z * (strideS * 0.4f)),
                    BodyRot = legRot,
                    HeadRot = HiddenBackwardsHeadRot,
                    LHandPos = new V3(-0.16f, Math.Max(0.26f, cmdStanceFootY - liftS), strideS * 0.65f),
                    LHandRot = ComputeBipedalFootRot(legRot, fwd, right, isLeftHandBone: true, gSit ? -35f : ((isLeft ? -sinW : sinW) * 20f * liftFracS * amp)),
                    RHandPos = new V3(0.16f, Math.Max(0.26f, cmdStanceFootY - liftS), strideS * 0.65f),
                    RHandRot = ComputeBipedalFootRot(legRot, fwd, right, isLeftHandBone: false, gSit ? -35f : ((isLeft ? -sinW : sinW) * 20f * liftFracS * amp)),
                    HandPosition = 0,
                    Yaw = rootYaw,
                    IsLowerLimbRole = true
                };
            }
            // Stacked torso (rank 1) + head/crown (rank 0)
            slotPoses[active[1].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x, cmdLegY + 0.46f, rootPos.z),
                BodyRot = RigMath.FromUnityEulerDeg(walkLean * 0.7f, rootYaw + torsoTwist * 0.6f, 0f),
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = new V3(-0.28f, -0.18f, 0.14f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.28f, -0.18f, 0.14f),
                RHandRot = RigMath.Identity,
                Yaw = rootYaw
            };
            float cArmZ = gStrideZ * 0.95f;
            slotPoses[active[0].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x, cmdLegY + 0.96f, rootPos.z),
                BodyRot = RigMath.FromUnityEulerDeg(walkLean, rootYaw + torsoTwist, sinW * 3.0f * amp),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.42f, -0.44f, 0.08f - sinW * cArmZ * amp),
                LHandRot = RigMath.FromUnityEulerDeg(10f + sinW * 24f * amp, 0f, 0f),
                RHandPos = new V3(0.42f, -0.44f, 0.08f + sinW * cArmZ * amp),
                RHandRot = RigMath.FromUnityEulerDeg(10f - sinW * 24f * amp, 0f, 0f),
                Yaw = rootYaw
            };
            rank = 4;

            int wingPairs = (k - rank) / 2;
            for (int w = 0; w < wingPairs; w++)
            {
                int wingRow = (w / 2) + 1;
                float sideSign = (w % 2 == 0) ? -1f : 1f;
                float lat = sideSign * (1.35f + (wingRow - 1) * 1.15f);
                float back = -1.25f * wingRow;
                PlaceSyncPair(active[rank].Slot, active[rank + 1].Slot, lat, back);
                rank += 2;
            }
        }
        else
        {
            int pairCount = k / 2;
            for (int p = 0; p < pairCount; p++)
            {
                if (p == 0)
                {
                    PlaceSyncPair(active[rank].Slot, active[rank + 1].Slot, 0f, 0f);
                }
                else
                {
                    int wingRow = (p + 1) / 2;
                    float sideSign = (p % 2 == 1) ? -1f : 1f;
                    float lat = sideSign * (1.25f + (wingRow - 1) * 1.10f);
                    float back = -1.20f * wingRow;
                    PlaceSyncPair(active[rank].Slot, active[rank + 1].Slot, lat, back);
                }
                rank += 2;
            }
        }

        // Odd leftover solo scout marches cleanly behind apex
        if (rank < k)
        {
            float soloSurfY = SampleSlotSurfaceY(s, active[rank].Slot, surfaceY);
            slotPoses[active[rank].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(rootPos.x - fwd.x * 1.5f, soloSurfY + StandingRigHeight - gCrouch * 0.5f + gJumpY, rootPos.z - fwd.z * 1.5f),
                BodyRot = RigMath.FromYawDeg(rootYaw),
                HeadRot = RigMath.Identity,
                LHandPos = new V3(-0.30f, -0.34f, 0.22f - sinW * 0.22f * amp),
                LHandRot = RigMath.FromUnityEulerDeg(8f + sinW * 16f * amp, 0f, 0f),
                RHandPos = new V3(0.30f, -0.34f, 0.22f + sinW * 0.22f * amp),
                RHandRot = RigMath.FromUnityEulerDeg(8f - sinW * 16f * amp, 0f, 0f),
                Yaw = rootYaw
            };
        }
    }

    // Mode 93: Grabbable Linked Bipedal (6-DOF Grab, Orient & Limb Pose Puppet)

    private static float DistPuppet(V3 a, V3 b)
    {
        float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
        return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static V3 ClampPuppetLocalLen(V3 v, float maxLen)
    {
        float d2 = v.x * v.x + v.y * v.y + v.z * v.z;
        if (d2 <= maxLen * maxLen) return v;
        float k = maxLen / (float)Math.Sqrt(d2);
        return new V3(v.x * k, v.y * k, v.z * k);
    }

    private void UpdateGrabbableLinkedBipedal(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        bool joyOnly, V3 joyUnit, float joyMag, bool hasJoy, float mud, float turnX, float walkSpd, double now, float dt)
    {
        int k = active.Count;
        if (k == 0) return;

        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        if (lastPuppetPoseResetSeq != -1 && s.poseResetSeq != lastPuppetPoseResetSeq)
        {
            bipedalPuppets.Clear();
            puppetGrabbers.Clear();
        }
        lastPuppetPoseResetSeq = s.poseResetSeq;

        int pairCount = k / 2;
        bool hasSolo = (k % 2) == 1;
        int puppetCount = pairCount + (hasSolo ? 1 : 0);

        while (bipedalPuppets.Count > puppetCount)
            bipedalPuppets.RemoveAt(bipedalPuppets.Count - 1);
        while (bipedalPuppets.Count < puppetCount)
            bipedalPuppets.Add(new LinkedBipedalPuppet());

        V3 right0 = new(anchorFwd.z, 0f, -anchorFwd.x);
        float spawnYaw = YawDegFrom(new V3(-anchorFwd.x, 0f, -anchorFwd.z));
        for (int i = 0; i < puppetCount; i++)
        {
            bool isSolo = hasSolo && i == puppetCount - 1;
            var pp = bipedalPuppets[i];
            if (!pp.Initialized || pp.IsSolo != isSolo)
            {
                pp.Initialized = true;
                pp.IsSolo = isSolo;
                float latOff = puppetCount > 1 ? (i - (puppetCount - 1) * 0.5f) * 1.25f : 0f;
                int refSlot = isSolo ? active[k - 1].Slot : active[i * 2 + 1].Slot;
                float refSurfY = SampleSlotSurfaceY(s, refSlot, surfaceY);
                float spawnY = isSolo
                    ? (refSurfY + StandingRigHeight)
                    : (refSurfY + 0.78f);
                pp.RootPos = new V3(
                    anchorPos.x + anchorFwd.x * 1.6f + right0.x * latOff,
                    spawnY,
                    anchorPos.z + anchorFwd.z * 1.6f + right0.z * latOff);
                pp.RootRot = RigMath.FromYawDeg(spawnYaw);
                pp.HeadRot = RigMath.Identity;
                V3 pFwd = RigMath.Rotate(pp.RootRot, new V3(0f, 0f, 1f));
                V3 pRight = RigMath.Rotate(pp.RootRot, new V3(1f, 0f, 0f));
                pp.TopLPos = new V3(-0.26f, -0.58f, 0.04f);
                pp.TopLRot = ComputeBipedalArmHandRot(pp.RootRot, pFwd, pRight, isLeftHandBone: true, 0f);
                pp.TopRPos = new V3(0.26f, -0.58f, 0.04f);
                pp.TopRRot = ComputeBipedalArmHandRot(pp.RootRot, pFwd, pRight, isLeftHandBone: false, 0f);
                Q4 legBodyRot = RigMath.Normalize(RigMath.Mul(pp.RootRot, flipZ));
                pp.LegLPos = new V3(-0.16f, 0.74f, 0.04f);
                pp.LegLRot = ComputeBipedalFootRot(legBodyRot, pFwd, pRight, isLeftHandBone: true, 0f);
                pp.LegRPos = new V3(0.16f, 0.74f, 0.04f);
                pp.LegRRot = ComputeBipedalFootRot(legBodyRot, pFwd, pRight, isLeftHandBone: false, 0f);
            }
        }

        // Gather active grabber hand pairs (Priority A: local VR hands, B: remote grabbers, C: target fallback)
        var grabInputs = new List<(int Key, V3 LPos, Q4 LRot, bool LGrip, V3 RPos, Q4 RRot, bool RGrip)>();
        var activeKeys = new HashSet<int>();
        if (s.vrHandsValid)
        {
            grabInputs.Add((0, s.vrLHandPos, RigMath.Normalize(s.vrLHandRot), s.vrLeftGrab, s.vrRHandPos, RigMath.Normalize(s.vrRHandRot), s.vrRightGrab));
            activeKeys.Add(0);
        }
        if (s.allowOthersGrab && s.remoteGrabbers != null)
        {
            for (int i = 0; i < s.remoteGrabbers.Length; i++)
            {
                var rp = s.remoteGrabbers[i];
                if (rp == null || rp.actorNr <= 0 || activeKeys.Contains(rp.actorNr)) continue;
                if (s.vrHandsValid && s.localActorNr > 0 && rp.actorNr == s.localActorNr) continue;
                grabInputs.Add((rp.actorNr, rp.lPos, RigMath.Normalize(rp.lRot), rp.leftGrab, rp.rPos, RigMath.Normalize(rp.rRot), rp.rightGrab));
                activeKeys.Add(rp.actorNr);
            }
        }
        if (!s.vrHandsValid &&
            (s.targetActor > 0 || !string.IsNullOrEmpty(s.targetName) || s.targetAuto) &&
            LobbyTracker.TryResolveTarget(s.targetActor, s.targetName, s.targetAuto, now, 0f, out var tPose, out int tActor) &&
            tActor > 0 && !activeKeys.Contains(tActor))
        {
            V3 tLPos = BotPosePhysics.LocalToWorldPos(tPose.BodyPos, tPose.BodyRot, tPose.LHandPos);
            Q4 tLRot = RigMath.Normalize(RigMath.Mul(tPose.BodyRot, tPose.LHandRot));
            V3 tRPos = BotPosePhysics.LocalToWorldPos(tPose.BodyPos, tPose.BodyRot, tPose.RHandPos);
            Q4 tRRot = RigMath.Normalize(RigMath.Mul(tPose.BodyRot, tPose.RHandRot));
            bool lG = BotPosePhysics.GetLeftGripDigit(tPose.HandPosition) >= 5;
            bool rG = BotPosePhysics.GetRightGripDigit(tPose.HandPosition) >= 5;
            grabInputs.Add((tActor, tLPos, tLRot, lG, tRPos, tRRot, rG));
            activeKeys.Add(tActor);
        }

        if (puppetGrabbers.Count > activeKeys.Count)
        {
            var stale = new List<int>();
            foreach (int key in puppetGrabbers.Keys)
                if (!activeKeys.Contains(key)) stale.Add(key);
            for (int i = 0; i < stale.Count; i++)
                puppetGrabbers.Remove(stale[i]);
        }

        void UpdateHandAcquireOrRelease(PuppetGrabberState gs, PuppetHandHold hold, PuppetHandHold other, V3 handPos, Q4 handRot, bool grip)
        {
            if (hold.HasPrev && dt > 1e-4f)
            {
                V3 rawV = new(
                    (handPos.x - hold.PrevPos.x) / dt,
                    (handPos.y - hold.PrevPos.y) / dt,
                    (handPos.z - hold.PrevPos.z) / dt);
                float rm = (float)Math.Sqrt(rawV.x * rawV.x + rawV.y * rawV.y + rawV.z * rawV.z);
                if (rm > 28f)
                {
                    float sc = 28f / rm;
                    rawV = new V3(rawV.x * sc, rawV.y * sc, rawV.z * sc);
                }
                hold.SmoothedVel = new V3(
                    hold.SmoothedVel.x * 0.45f + rawV.x * 0.55f,
                    hold.SmoothedVel.y * 0.45f + rawV.y * 0.55f,
                    hold.SmoothedVel.z * 0.45f + rawV.z * 0.55f);
            }
            else
            {
                hold.SmoothedVel = default;
            }
            hold.PrevPos = handPos;
            hold.HasPrev = true;

            if (!grip)
            {
                if (hold.Kind != PuppetHoldKind.None)
                {
                    int releasedIdx = hold.PuppetIdx;
                    bool wasBody = hold.Kind == PuppetHoldKind.Body;
                    V3 relVel = hold.SmoothedVel;
                    hold.Kind = PuppetHoldKind.None;
                    hold.PuppetIdx = -1;
                    if (gs.TwoHandBodyActive)
                    {
                        gs.TwoHandBodyActive = false;
                        gs.TwoHandPuppetIdx = -1;
                    }
                    if (wasBody && releasedIdx >= 0 && releasedIdx < bipedalPuppets.Count &&
                        !(other.Kind == PuppetHoldKind.Body && other.PuppetIdx == releasedIdx))
                    {
                        var ppRel = bipedalPuppets[releasedIdx];
                        float spd = (float)Math.Sqrt(relVel.x * relVel.x + relVel.y * relVel.y + relVel.z * relVel.z);
                        if (s.throwPhysics && spd >= 1.2f)
                        {
                            float str = Math.Clamp(s.throwStrength <= 0.05f ? 1.0f : s.throwStrength, 0.25f, 4.0f);
                            V3 v = new(relVel.x * str, relVel.y * str, relVel.z * str);
                            float vm = (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
                            if (vm > 28f)
                            {
                                float sc = 28f / vm;
                                v = new V3(v.x * sc, v.y * sc, v.z * sc);
                            }
                            ppRel.Velocity = v;
                            ppRel.AngVel = new V3(Math.Clamp(v.z * 0.4f, -4f, 4f), Math.Clamp(v.x * 0.35f, -4f, 4f), Math.Clamp(-v.x * 0.25f, -4f, 4f));
                            ppRel.PhysicsActive = true;
                            ppRel.Settled = false;
                        }
                        else
                        {
                            ppRel.PhysicsActive = false;
                            ppRel.Velocity = default;
                            ppRel.AngVel = default;
                        }
                    }
                }
                return;
            }
            if (hold.Kind != PuppetHoldKind.None)
            {
                if (hold.PuppetIdx < 0 || hold.PuppetIdx >= bipedalPuppets.Count)
                {
                    hold.Kind = PuppetHoldKind.None;
                    hold.PuppetIdx = -1;
                }
                else
                {
                    return;
                }
            }

            const float BodyRadius = 0.72f;
            const float LimbRadius = 0.26f;
            int bestBodyIdx = -1;
            float bestBodyDist = BodyRadius;
            int bestLimbIdx = -1;
            PuppetHoldKind bestLimbKind = PuppetHoldKind.None;
            float bestLimbDist = LimbRadius;

            for (int i = 0; i < bipedalPuppets.Count; i++)
            {
                var pp = bipedalPuppets[i];
                V3 topPos = pp.IsSolo ? pp.RootPos : BotPosePhysics.LocalToWorldPos(pp.RootPos, pp.RootRot, new V3(0f, 0.41f, 0f));
                V3 waistPos = pp.IsSolo ? pp.RootPos : BotPosePhysics.LocalToWorldPos(pp.RootPos, pp.RootRot, new V3(0f, 0.205f, 0f));
                float bd = Math.Min(DistPuppet(handPos, pp.RootPos), Math.Min(DistPuppet(handPos, waistPos), DistPuppet(handPos, topPos)));
                if (bd < bestBodyDist)
                {
                    bestBodyDist = bd;
                    bestBodyIdx = i;
                }

                void CheckLimb(PuppetHoldKind kind, V3 worldPt)
                {
                    float ld = DistPuppet(handPos, worldPt);
                    if (ld < bestLimbDist)
                    {
                        bestLimbDist = ld;
                        bestLimbIdx = i;
                        bestLimbKind = kind;
                    }
                }

                CheckLimb(PuppetHoldKind.UpperLeftHand, BotPosePhysics.LocalToWorldPos(topPos, pp.RootRot, pp.TopLPos));
                CheckLimb(PuppetHoldKind.UpperRightHand, BotPosePhysics.LocalToWorldPos(topPos, pp.RootRot, pp.TopRPos));
                CheckLimb(PuppetHoldKind.Head, BotPosePhysics.LocalToWorldPos(topPos, pp.RootRot, new V3(0f, 0.22f, 0f)));
                if (!pp.IsSolo)
                {
                    Q4 legRot = RigMath.Normalize(RigMath.Mul(pp.RootRot, flipZ));
                    CheckLimb(PuppetHoldKind.LowerLeftFoot, BotPosePhysics.LocalToWorldPos(pp.RootPos, legRot, pp.LegRPos));
                    CheckLimb(PuppetHoldKind.LowerRightFoot, BotPosePhysics.LocalToWorldPos(pp.RootPos, legRot, pp.LegLPos));
                }
            }

            // Pick limb/head only if clearly closer than body (0.72x bias); otherwise grab the rigid linked body.
            if (bestLimbIdx >= 0 && (bestBodyIdx < 0 || bestLimbDist <= bestBodyDist * 0.72f))
            {
                var pp = bipedalPuppets[bestLimbIdx];
                hold.Kind = bestLimbKind;
                hold.PuppetIdx = bestLimbIdx;
                Q4 invHand = RigMath.Conjugate(handRot);
                Q4 limbWorldRot = pp.RootRot;
                switch (bestLimbKind)
                {
                    case PuppetHoldKind.UpperLeftHand:
                        limbWorldRot = RigMath.Normalize(RigMath.Mul(pp.RootRot, pp.TopLRot));
                        break;
                    case PuppetHoldKind.UpperRightHand:
                        limbWorldRot = RigMath.Normalize(RigMath.Mul(pp.RootRot, pp.TopRRot));
                        break;
                    case PuppetHoldKind.LowerLeftFoot:
                        limbWorldRot = RigMath.Normalize(RigMath.Mul(RigMath.Normalize(RigMath.Mul(pp.RootRot, flipZ)), pp.LegRRot));
                        break;
                    case PuppetHoldKind.LowerRightFoot:
                        limbWorldRot = RigMath.Normalize(RigMath.Mul(RigMath.Normalize(RigMath.Mul(pp.RootRot, flipZ)), pp.LegLRot));
                        break;
                    case PuppetHoldKind.Head:
                        limbWorldRot = RigMath.Normalize(RigMath.Mul(pp.RootRot, pp.HeadRot));
                        break;
                }
                hold.LocalRotOffset = RigMath.Normalize(RigMath.Mul(invHand, limbWorldRot));
            }
            else if (bestBodyIdx >= 0)
            {
                var pp = bipedalPuppets[bestBodyIdx];
                hold.Kind = PuppetHoldKind.Body;
                hold.PuppetIdx = bestBodyIdx;
                Q4 invHand = RigMath.Conjugate(handRot);
                V3 delta = new(pp.RootPos.x - handPos.x, pp.RootPos.y - handPos.y, pp.RootPos.z - handPos.z);
                hold.LocalPosOffset = RigMath.Rotate(invHand, delta);
                hold.LocalRotOffset = RigMath.Normalize(RigMath.Mul(invHand, pp.RootRot));
            }
            _ = other;
        }

        var bodyHeldPuppets = new HashSet<int>();
        for (int i = 0; i < grabInputs.Count; i++)
        {
            var inp = grabInputs[i];
            if (!puppetGrabbers.TryGetValue(inp.Key, out var gs))
            {
                gs = new PuppetGrabberState();
                puppetGrabbers[inp.Key] = gs;
            }
            UpdateHandAcquireOrRelease(gs, gs.Left, gs.Right, inp.LPos, inp.LRot, inp.LGrip);
            UpdateHandAcquireOrRelease(gs, gs.Right, gs.Left, inp.RPos, inp.RRot, inp.RGrip);

            // Stage 1: Apply rigid 6-DOF Body holds BEFORE limbs
            bool twoHandBody = gs.Left.Kind == PuppetHoldKind.Body &&
                               gs.Right.Kind == PuppetHoldKind.Body &&
                               gs.Left.PuppetIdx == gs.Right.PuppetIdx &&
                               gs.Left.PuppetIdx >= 0 && gs.Left.PuppetIdx < bipedalPuppets.Count;
            if (twoHandBody)
            {
                int idx = gs.Left.PuppetIdx;
                var pp = bipedalPuppets[idx];
                V3 mid = new((inp.LPos.x + inp.RPos.x) * 0.5f, (inp.LPos.y + inp.RPos.y) * 0.5f, (inp.LPos.z + inp.RPos.z) * 0.5f);
                V3 span = new(inp.RPos.x - inp.LPos.x, inp.RPos.y - inp.LPos.y, inp.RPos.z - inp.LPos.z);
                if (!gs.TwoHandBodyActive || gs.TwoHandPuppetIdx != idx)
                {
                    gs.TwoHandBodyActive = true;
                    gs.TwoHandPuppetIdx = idx;
                    gs.TwoHandInitSpan = span;
                    gs.TwoHandInitMidOffset = new V3(pp.RootPos.x - mid.x, pp.RootPos.y - mid.y, pp.RootPos.z - mid.z);
                    gs.TwoHandInitRot = pp.RootRot;
                }
                Q4 delta = BotGrabCoordinator.FromToRotation(gs.TwoHandInitSpan, span);
                pp.RootRot = RigMath.Normalize(RigMath.Mul(delta, gs.TwoHandInitRot));
                V3 rotOff = RigMath.Rotate(delta, gs.TwoHandInitMidOffset);
                pp.RootPos = new V3(mid.x + rotOff.x, mid.y + rotOff.y, mid.z + rotOff.z);
                pp.PhysicsActive = false;
                pp.Settled = false;
                pp.Velocity = default;
                pp.AngVel = default;

                // Keep single-hand offsets refreshed so releasing either hand transitions with zero snap
                Q4 invL = RigMath.Conjugate(inp.LRot);
                gs.Left.LocalPosOffset = RigMath.Rotate(invL, new V3(pp.RootPos.x - inp.LPos.x, pp.RootPos.y - inp.LPos.y, pp.RootPos.z - inp.LPos.z));
                gs.Left.LocalRotOffset = RigMath.Normalize(RigMath.Mul(invL, pp.RootRot));
                Q4 invR = RigMath.Conjugate(inp.RRot);
                gs.Right.LocalPosOffset = RigMath.Rotate(invR, new V3(pp.RootPos.x - inp.RPos.x, pp.RootPos.y - inp.RPos.y, pp.RootPos.z - inp.RPos.z));
                gs.Right.LocalRotOffset = RigMath.Normalize(RigMath.Mul(invR, pp.RootRot));
                bodyHeldPuppets.Add(idx);
            }
            else
            {
                gs.TwoHandBodyActive = false;
                gs.TwoHandPuppetIdx = -1;
                void ApplySingleBody(PuppetHandHold hold, V3 hPos, Q4 hRot)
                {
                    if (hold.Kind != PuppetHoldKind.Body || hold.PuppetIdx < 0 || hold.PuppetIdx >= bipedalPuppets.Count) return;
                    var pp = bipedalPuppets[hold.PuppetIdx];
                    V3 wOff = RigMath.Rotate(hRot, hold.LocalPosOffset);
                    pp.RootPos = new V3(hPos.x + wOff.x, hPos.y + wOff.y, hPos.z + wOff.z);
                    pp.RootRot = RigMath.Normalize(RigMath.Mul(hRot, hold.LocalRotOffset));
                    pp.PhysicsActive = false;
                    pp.Settled = false;
                    pp.Velocity = default;
                    pp.AngVel = default;
                    bodyHeldPuppets.Add(hold.PuppetIdx);
                }
                ApplySingleBody(gs.Left, inp.LPos, inp.LRot);
                ApplySingleBody(gs.Right, inp.RPos, inp.RRot);
            }

            // Stage 2: Apply Limb & Head holds in the updated puppet frame
            void ApplyLimb(PuppetHandHold hold, V3 hPos, Q4 hRot)
            {
                if (hold.Kind == PuppetHoldKind.None || hold.Kind == PuppetHoldKind.Body ||
                    hold.PuppetIdx < 0 || hold.PuppetIdx >= bipedalPuppets.Count) return;
                var pp = bipedalPuppets[hold.PuppetIdx];
                V3 topPos = pp.IsSolo ? pp.RootPos : BotPosePhysics.LocalToWorldPos(pp.RootPos, pp.RootRot, new V3(0f, 0.41f, 0f));
                Q4 legRot = RigMath.Normalize(RigMath.Mul(pp.RootRot, flipZ));
                Q4 targetWorldRot = RigMath.Normalize(RigMath.Mul(hRot, hold.LocalRotOffset));
                switch (hold.Kind)
                {
                    case PuppetHoldKind.UpperLeftHand:
                        pp.TopLPos = ClampPuppetLocalLen(BotPosePhysics.WorldToLocalPos(topPos, pp.RootRot, hPos), 0.78f);
                        pp.TopLRot = BotPosePhysics.WorldToLocalRot(pp.RootRot, targetWorldRot);
                        break;
                    case PuppetHoldKind.UpperRightHand:
                        pp.TopRPos = ClampPuppetLocalLen(BotPosePhysics.WorldToLocalPos(topPos, pp.RootRot, hPos), 0.78f);
                        pp.TopRRot = BotPosePhysics.WorldToLocalRot(pp.RootRot, targetWorldRot);
                        break;
                    case PuppetHoldKind.LowerLeftFoot:
                        pp.LegRPos = ClampPuppetLocalLen(BotPosePhysics.WorldToLocalPos(pp.RootPos, legRot, hPos), 0.80f);
                        pp.LegRRot = BotPosePhysics.WorldToLocalRot(legRot, targetWorldRot);
                        break;
                    case PuppetHoldKind.LowerRightFoot:
                        pp.LegLPos = ClampPuppetLocalLen(BotPosePhysics.WorldToLocalPos(pp.RootPos, legRot, hPos), 0.80f);
                        pp.LegLRot = BotPosePhysics.WorldToLocalRot(legRot, targetWorldRot);
                        break;
                    case PuppetHoldKind.Head:
                        pp.HeadRot = BotPosePhysics.WorldToLocalRot(pp.RootRot, targetWorldRot);
                        break;
                }
            }
            ApplyLimb(gs.Left, inp.LPos, inp.LRot);
            ApplyLimb(gs.Right, inp.RPos, inp.RRot);
        }

        // Integrate throw physics / gravity / floor bounce for released puppets
        for (int i = 0; i < bipedalPuppets.Count; i++)
        {
            if (bodyHeldPuppets.Contains(i)) continue;
            var pp = bipedalPuppets[i];
            if (!pp.PhysicsActive) continue;

            if (s.gravityEnabled)
                pp.Velocity = new V3(pp.Velocity.x, pp.Velocity.y - 9.81f * Math.Clamp(s.gravityScale, 0.1f, 3.0f) * dt, pp.Velocity.z);
            float drag = (float)Math.Pow(0.985, dt * 60.0);
            pp.Velocity = new V3(pp.Velocity.x * drag, pp.Velocity.y * drag, pp.Velocity.z * drag);
            pp.RootPos = new V3(
                Math.Clamp(pp.RootPos.x + pp.Velocity.x * dt, -900f, 900f),
                Math.Clamp(pp.RootPos.y + pp.Velocity.y * dt, -900f, 900f),
                Math.Clamp(pp.RootPos.z + pp.Velocity.z * dt, -900f, 900f));

            float angMag = (float)Math.Sqrt(pp.AngVel.x * pp.AngVel.x + pp.AngVel.y * pp.AngVel.y + pp.AngVel.z * pp.AngVel.z);
            if (angMag > 0.02f)
            {
                V3 axis = new(pp.AngVel.x / angMag, pp.AngVel.y / angMag, pp.AngVel.z / angMag);
                pp.RootRot = RigMath.Normalize(RigMath.Mul(RigMath.FromAxisAngle(axis, angMag * dt), pp.RootRot));
            }

            int refSlot = pp.IsSolo ? active[k - 1].Slot : active[i * 2 + 1].Slot;
            float floorMinY = SampleSlotSurfaceY(s, refSlot, surfaceY) + (pp.IsSolo ? StandingRigHeight : 0.78f);
            if (pp.RootPos.y < floorMinY)
            {
                pp.RootPos = new V3(pp.RootPos.x, floorMinY, pp.RootPos.z);
                float vy = pp.Velocity.y < 0f ? -pp.Velocity.y * 0.42f : pp.Velocity.y;
                float vx = pp.Velocity.x * 0.68f;
                float vz = pp.Velocity.z * 0.68f;
                pp.Velocity = new V3(vx, vy, vz);
                pp.AngVel = new V3(pp.AngVel.x * 0.5f, pp.AngVel.y * 0.5f, pp.AngVel.z * 0.5f);
                float hSpd = (float)Math.Sqrt(vx * vx + vz * vz);
                if (Math.Abs(vy) < 0.35f && hSpd < 0.35f)
                {
                    pp.Velocity = default;
                    pp.AngVel = default;
                    pp.PhysicsActive = false;
                    pp.Settled = true;
                }
            }
        }

        // Optional Joystick move/turn on puppets not currently body-held
        if (joyOnly && (hasJoy || Math.Abs(mud) > 0.01f || Math.Abs(turnX) > 0.12f))
        {
            for (int i = 0; i < bipedalPuppets.Count; i++)
            {
                if (bodyHeldPuppets.Contains(i)) continue;
                var pp = bipedalPuppets[i];
                if (hasJoy || Math.Abs(mud) > 0.01f)
                {
                    pp.RootPos = new V3(
                        Math.Clamp(pp.RootPos.x + joyUnit.x * walkSpd * joyMag * dt, -900f, 900f),
                        Math.Clamp(pp.RootPos.y + mud * walkSpd * 0.7f * dt, -900f, 900f),
                        Math.Clamp(pp.RootPos.z + joyUnit.z * walkSpd * joyMag * dt, -900f, 900f));
                }
                if (Math.Abs(turnX) > 0.12f)
                {
                    pp.RootRot = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(Math.Clamp(turnX, -1f, 1f) * 140f * dt), pp.RootRot));
                }
            }
        }

        // Emit rigidly linked poses for every pair (and optional odd solo bot)
        for (int p = 0; p < pairCount; p++)
        {
            var pp = bipedalPuppets[p];
            int topSlot = active[p * 2].Slot;
            int legSlot = active[p * 2 + 1].Slot;
            Q4 legBodyRot = RigMath.Normalize(RigMath.Mul(pp.RootRot, flipZ));
            V3 topWorldPos = BotPosePhysics.LocalToWorldPos(pp.RootPos, pp.RootRot, new V3(0f, 0.41f * EffectiveRigScale(s), 0f));
            float yawDeg = YawDegFrom(RigMath.Rotate(pp.RootRot, new V3(0f, 0f, 1f)));

            slotPoses[legSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = pp.RootPos,
                BodyRot = legBodyRot,
                HeadRot = HiddenBackwardsHeadRot,
                LHandPos = pp.LegLPos,
                LHandRot = pp.LegLRot,
                RHandPos = pp.LegRPos,
                RHandRot = pp.LegRRot,
                HandPosition = 0,
                Yaw = yawDeg,
                IsLowerLimbRole = true
            };
            slotPoses[topSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = topWorldPos,
                BodyRot = pp.RootRot,
                HeadRot = pp.HeadRot,
                LHandPos = pp.TopLPos,
                LHandRot = pp.TopLRot,
                RHandPos = pp.TopRPos,
                RHandRot = pp.TopRRot,
                Yaw = yawDeg
            };
        }

        if (hasSolo)
        {
            var pp = bipedalPuppets[puppetCount - 1];
            float yawDeg = YawDegFrom(RigMath.Rotate(pp.RootRot, new V3(0f, 0f, 1f)));
            slotPoses[active[k - 1].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pp.RootPos,
                BodyRot = pp.RootRot,
                HeadRot = pp.HeadRot,
                LHandPos = pp.TopLPos,
                LHandRot = pp.TopLRot,
                RHandPos = pp.TopRPos,
                RHandRot = pp.TopRRot,
                Yaw = yawDeg
            };
        }
    }

    internal static Q4 ComputeFusedFootRot(Q4 legBodyRot, V3 fwd, V3 right, bool isLeftHandBone, float toePitchDeg, bool pointAlongShin = false)
    {
        const float d2r = (float)(Math.PI / 180.0);
        Q4 normBody = RigMath.Normalize(legBodyRot);
        V3 legDown = RigMath.Rotate(normBody, new V3(0f, 1f, 0f));
        V3 baseDir = pointAlongShin
            ? legDown
            : NormVec(new V3(legDown.x * 0.65f + fwd.x * 0.76f, legDown.y * 0.65f + fwd.y * 0.76f, legDown.z * 0.65f + fwd.z * 0.76f), fwd);
        V3 handFwd = RigMath.Rotate(RigMath.FromAxisAngle(right, toePitchDeg * d2r), baseDir);
        V3 handUp = isLeftHandBone ? new V3(-right.x, -right.y, -right.z) : right;
        Q4 ctrlWorld = RigMath.LookRotation(handFwd, handUp);
        Q4 rigWorld = RigMath.Mul(ctrlWorld, isLeftHandBone ? BotWalkSimulator.LeftHandTrackingOffset : BotWalkSimulator.RightHandTrackingOffset);
        return RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(normBody), rigWorld));
    }

    private static Q4 ComputeFusedUpperHandRot(Q4 upperBodyRot, V3 fwd, V3 right, bool isLeft, V3 fingerDir, V3 palmDir)
    {
        V3 fNorm = NormVec(fingerDir, fwd);
        float dot = palmDir.x * fNorm.x + palmDir.y * fNorm.y + palmDir.z * fNorm.z;
        V3 pOrtho = new(palmDir.x - fNorm.x * dot, palmDir.y - fNorm.y * dot, palmDir.z - fNorm.z * dot);
        float pSq = pOrtho.x * pOrtho.x + pOrtho.y * pOrtho.y + pOrtho.z * pOrtho.z;
        if (pSq < 0.0001f)
        {
            V3 fb = Math.Abs(fNorm.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(0f, 0f, 1f);
            pOrtho = new V3(fb.y * fNorm.z - fb.z * fNorm.y, fb.z * fNorm.x - fb.x * fNorm.z, fb.x * fNorm.y - fb.y * fNorm.x);
        }
        pOrtho = NormVec(pOrtho, right);
        V3 ctrlRight = isLeft ? pOrtho : new V3(-pOrtho.x, -pOrtho.y, -pOrtho.z);
        V3 ctrlUp = NormVec(new V3(
            fNorm.y * ctrlRight.z - fNorm.z * ctrlRight.y,
            fNorm.z * ctrlRight.x - fNorm.x * ctrlRight.z,
            fNorm.x * ctrlRight.y - fNorm.y * ctrlRight.x), new V3(0f, 1f, 0f));
        Q4 ctrlWorld = RigMath.LookRotation(fNorm, ctrlUp);
        Q4 rigWorld = RigMath.Mul(ctrlWorld, isLeft ? BotWalkSimulator.LeftHandTrackingOffset : BotWalkSimulator.RightHandTrackingOffset);
        return RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(RigMath.Normalize(upperBodyRot)), rigWorld));
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float denom = edge1 - edge0;
        if (Math.Abs(denom) < 1e-6f) return x >= edge1 ? 1f : 0f;
        float t = Math.Clamp((x - edge0) / denom, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    internal static bool IsConcertEmoteIndex(int emoteIndex)
    {
        if (emoteIndex < 0 || emoteIndex >= FortniteEmoteCatalog.All.Count) return false;
        var def = FortniteEmoteCatalog.All[emoteIndex];
        if (def == null) return false;
        string title = def.Title ?? "";
        string anim = def.AnimationName ?? "";
        return string.Equals(def.Category, "LIVE EVENTS", StringComparison.OrdinalIgnoreCase)
            || string.Equals(def.BundleKey, "concert_medley", StringComparison.OrdinalIgnoreCase)
            || title.EndsWith(" EVENT", StringComparison.OrdinalIgnoreCase)
            || anim.EndsWith("_concert", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool ShouldStreamLocalPlayerEmote(BotState s)
    {
        if (s == null || !s.localPlayerEmote || s.emote < 0) return false;
        if (s.mode == 124 || s.hasConcertAnchor || s.leggedEmotesAtSpawn) return false;
        if (IsConcertEmoteIndex(s.emote)) return false;
        return true;
    }

    internal static void ResolveConcertHandPose(
        Q4 upperBodyRot,
        V3 rawLPos, Q4 rawLRot,
        V3 rawRPos, Q4 rawRRot,
        double sampleTime,
        out V3 adjLPos, out Q4 adjLRot,
        out V3 adjRPos, out Q4 adjRRot)
    {
        adjLPos = new V3(
            Math.Clamp(rawLPos.x, -0.88f, 0.42f),
            Math.Clamp(rawLPos.y, -0.45f, 0.88f),
            Math.Clamp(rawLPos.z, -0.35f, 0.82f));
        adjRPos = new V3(
            Math.Clamp(rawRPos.x, -0.42f, 0.88f),
            Math.Clamp(rawRPos.y, -0.45f, 0.88f),
            Math.Clamp(rawRPos.z, -0.35f, 0.82f));

        Q4 normUpper = RigMath.Normalize(upperBodyRot);
        V3 uFwd = NormFlat(RigMath.Rotate(normUpper, new V3(0f, 0f, 1f)));
        V3 uRight = new(uFwd.z, 0f, -uFwd.x);

        Q4 BuildHand(V3 p, Q4 rawRot, bool isLeft)
        {
            float sideSign = isLeft ? 1f : -1f; // +X is inward for left hand, -X is inward for right hand
            V3 shoulder = new(isLeft ? -0.23f : 0.23f, 0.04f, 0.0f);
            V3 armVec = new(p.x - shoulder.x, p.y - shoulder.y, p.z - shoulder.z);
            V3 armDir = NormVec(armVec, new V3(0f, 0f, 1f));

            V3 rawFwd = NormVec(RigMath.Rotate(RigMath.Normalize(rawRot), new V3(0f, 0f, 1f)), armDir);
            float align = rawFwd.x * armDir.x + rawFwd.y * armDir.y + rawFwd.z * armDir.z;
            V3 fingerLocal = align < -0.20f
                ? NormVec(new V3(
                    armDir.x * 0.82f + rawFwd.x * 0.18f,
                    armDir.y * 0.82f + rawFwd.y * 0.18f,
                    armDir.z * 0.82f + rawFwd.z * 0.18f), armDir)
                : NormVec(new V3(
                    rawFwd.x * 0.68f + armDir.x * 0.32f,
                    rawFwd.y * 0.68f + armDir.y * 0.32f,
                    rawFwd.z * 0.68f + armDir.z * 0.32f), armDir);

            // Blend palm orientation smoothly across mic grip, crowd point, sky raise, wide hype & low groove
            float wMic = SmoothStep(0.32f, 0.14f, Math.Abs(p.x))
                       * SmoothStep(-0.14f, 0.06f, p.y)
                       * SmoothStep(0.42f, 0.24f, p.y)
                       * SmoothStep(0.10f, 0.24f, p.z)
                       * SmoothStep(0.52f, 0.36f, p.z);
            float wSky = SmoothStep(0.26f, 0.56f, p.y);
            float wPointFwd = SmoothStep(0.34f, 0.58f, p.z) * SmoothStep(-0.18f, 0.08f, p.y);
            float wWide = SmoothStep(0.36f, 0.62f, Math.Abs(p.x));
            float wBase = 0.65f + 0.55f * SmoothStep(0.05f, -0.25f, p.y);

            float px = wMic * (sideSign * 0.82f) + wSky * (sideSign * 0.38f) + wPointFwd * (sideSign * 0.78f) + wWide * (sideSign * 0.22f) + wBase * (sideSign * 0.58f);
            float py = wMic * (-0.15f)            + wSky * (-0.18f)            + wPointFwd * (-0.52f)            + wWide * (0.42f)             + wBase * (-0.78f);
            float pz = wMic * (-0.55f)            + wSky * (0.90f)             + wPointFwd * (0.18f)             + wWide * (0.88f)             + wBase * (0.16f);
            V3 palmLocal = NormVec(new V3(px, py, pz), new V3(sideSign, 0f, 0f));

            // Subtle live wrist twist so hands breathe and flex dynamically throughout the concert
            float wristTwistDeg = (float)(Math.Sin(sampleTime * 3.8 + (isLeft ? 0.0 : 1.7)) * 12.0) * sideSign;
            palmLocal = NormVec(
                RigMath.Rotate(RigMath.FromAxisAngle(fingerLocal, wristTwistDeg * (float)(Math.PI / 180.0)), palmLocal),
                palmLocal);

            V3 fingerWorld = RigMath.Rotate(normUpper, fingerLocal);
            V3 palmWorld = RigMath.Rotate(normUpper, palmLocal);
            return ComputeFusedUpperHandRot(normUpper, uFwd, uRight, isLeft, fingerWorld, palmWorld);
        }

        adjLRot = BuildHand(adjLPos, rawLRot, true);
        adjRRot = BuildHand(adjRPos, rawRRot, false);
    }

    internal static void EvaluateDirectionalLegStride(
        float legPhase01, float dirX, float dirZ,
        float strideFwd, float strideBack, float strideLat, float liftAmp,
        float baseY, float minY, float kneeBend, bool isLeftLeg,
        out float footX, out float footY, out float footZ, out float toePitchDeg)
    {
        float lp = legPhase01 - (float)Math.Floor(legPhase01);
        float dMag = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
        float ux = dMag > 0.05f ? dirX / dMag : 0f;
        float uz = dMag > 0.05f ? dirZ / dMag : 1f;
        float baseX = isLeftLeg ? 0.16f : -0.16f;
        float restZ = 0.04f + kneeBend * 0.45f;
        float along;
        float rawToe;
        if (lp < 0.55f)
        {
            float t = lp / 0.55f;
            along = strideFwd + (-strideBack - strideFwd) * t;
            footY = baseY;
            rawToe = t > 0.72f ? ((t - 0.72f) / 0.28f) * 14f : 0f;
        }
        else
        {
            float st = (lp - 0.55f) / 0.45f;
            float ease = 0.5f - 0.5f * (float)Math.Cos(st * Math.PI);
            along = -strideBack + (strideFwd + strideBack) * ease;
            float liftShape = (float)Math.Sin(st * Math.PI) * (1.20f - 0.45f * st);
            footY = Math.Max(minY, baseY - liftShape * liftAmp);
            rawToe = (1f - st) * 20f - st * 4f;
        }
        float stepZ = along * uz;
        // Under Rz(180°): +X is world LEFT, -X is world RIGHT, +Z is world FORWARD
        float stepX = -ux * along * (strideLat / Math.Max(0.01f, strideFwd));
        footX = isLeftLeg ? Math.Max(0.08f, baseX + stepX) : Math.Min(-0.08f, baseX + stepX);
        footZ = restZ + stepZ;
        toePitchDeg = (uz >= 0f ? 1f : -1f) * rawToe;
    }

    internal static void EvaluateClassicWalkLeg(
        float legPhase01, float dirX, float dirZ, float speedNorm,
        float strideFwd, float strideBack, float liftAmp,
        float baseY, float minY, bool isLeftLeg,
        out float footX, out float footY, out float footZ, out float toePitchDeg)
    {
        float spdScale = Math.Clamp(speedNorm, 0.12f, 1.35f);
        float liftScale = Math.Clamp(speedNorm, 0.18f, 1.25f);
        float sFwd = strideFwd * spdScale;
        float sBack = strideBack * spdScale;
        float lAmp = liftAmp * liftScale;

        float dMag = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
        float ux = dMag > 0.05f ? dirX / dMag : 0f;
        float uz = dMag > 0.05f ? dirZ / dMag : 1f;

        float latRaw = Math.Clamp((Math.Abs(ux) - 0.15f) / 0.70f, 0f, 1f);
        float sagRaw = Math.Clamp((Math.Abs(uz) - 0.15f) / 0.70f, 0f, 1f);
        float wSum = Math.Max(0.001f, latRaw + sagRaw);
        float wLat = latRaw / wSum;
        float wSag = sagRaw / wSum;

        float baseX = isLeftLeg ? 0.115f : -0.115f;
        float lp = legPhase01 - (float)Math.Floor(legPhase01);
        bool rev = uz < -0.15f;

        float sagY, worldFwdZ, sagToe;
        float latX, latY, latToe;
        bool strafeRight = ux >= 0f;
        bool isLead = (strafeRight && !isLeftLeg) || (!strafeRight && isLeftLeg);
        float sideSign = isLeftLeg ? 1f : -1f;
        float latReach = 0.16f * spdScale;
        float latPull = 0.08f * spdScale;

        if (lp < 0.55f)
        {
            float t = lp / 0.55f;
            sagY = baseY;
            if (!rev)
            {
                worldFwdZ = sFwd + (-sBack - sFwd) * t;
                sagToe = t > 0.72f ? ((t - 0.72f) / 0.28f) * 14f : 0f;
            }
            else
            {
                worldFwdZ = -sBack + (sFwd + sBack) * t;
                sagToe = t > 0.72f ? -((t - 0.72f) / 0.28f) * 12f : 0f;
            }
            latX = isLead
                ? (baseX - sideSign * 0.03f * spdScale)
                : (baseX + sideSign * 0.05f * spdScale);
            latY = baseY;
            latToe = 0f;
        }
        else
        {
            float st = (lp - 0.55f) / 0.45f;
            float ease = 0.5f - 0.5f * (float)Math.Cos(st * Math.PI);
            float liftShape = (float)Math.Sin(st * Math.PI) * (1.20f - 0.45f * st);
            sagY = Math.Max(minY, baseY - liftShape * lAmp);
            if (!rev)
            {
                worldFwdZ = -sBack + (sFwd + sBack) * ease;
                sagToe = (1f - st) * 20f - st * 4f;
            }
            else
            {
                worldFwdZ = sFwd + (-sBack - sFwd) * ease;
                sagToe = -((1f - st) * 18f - st * 4f);
            }
            latX = isLead
                ? (baseX + sideSign * latReach)
                : (baseX - sideSign * latPull);
            latY = Math.Max(minY, baseY - liftShape * lAmp * 0.90f);
            latToe = 10f * (float)Math.Sin(st * Math.PI);
        }
        latX = isLeftLeg ? Math.Max(0.075f, latX) : Math.Min(-0.075f, latX);
        float sagZ = 0.02f + worldFwdZ;
        float latZ = 0.02f + (isLead ? 0.025f : -0.025f) * (float)Math.Sin(lp * Math.PI * 2.0) * spdScale;

        footX = baseX * wSag + latX * wLat;
        footY = sagY * wSag + latY * wLat;
        footZ = sagZ * wSag + latZ * wLat;
        toePitchDeg = sagToe * wSag + latToe * wLat;
    }

    internal static void EvaluateUserBLegStride(
        float legPhase01, float strideFwd, float strideBack, float liftAmp,
        float baseY, float minY, out float footY, out float footZ, out float toePitchDeg)
    {
        float lp = legPhase01 - (float)Math.Floor(legPhase01);
        if (lp < 0.55f)
        {
            float t = lp / 0.55f;
            float worldFwdZ = strideFwd + (-strideBack - strideFwd) * t;
            footY = baseY;
            footZ = -(0.02f + worldFwdZ);
            toePitchDeg = t > 0.72f ? ((t - 0.72f) / 0.28f) * 14f : 0f;
        }
        else
        {
            float st = (lp - 0.55f) / 0.45f;
            float ease = 0.5f - 0.5f * (float)Math.Cos(st * Math.PI);
            float worldFwdZ = -strideBack + (strideFwd + strideBack) * ease;
            float liftShape = (float)Math.Sin(st * Math.PI) * (1.20f - 0.45f * st);
            footY = Math.Max(minY, baseY - liftShape * liftAmp);
            footZ = -(0.02f + worldFwdZ);
            toePitchDeg = (1f - st) * 20f - st * 4f;
        }
    }

    // Mode 120: My Legs (Menu User Legs) - attaches hidden-head leg bot beneath user

    private void UpdateMenuUserLegs(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        if (active == null || active.Count == 0) return;

        bool targetingLocal = s.targetActor <= 0 || s.targetActor == s.localActorNr;
        bool hasLiveBody = s.poseValid &&
            (Math.Abs(s.bodyPos.x) > 0.001f || Math.Abs(s.bodyPos.y) > 0.001f || Math.Abs(s.bodyPos.z) > 0.001f);

        V3 userPos = anchorPos;
        V3 userFwd = NormFlat(anchorFwd);
        if (targetingLocal && hasLiveBody)
        {
            userPos = s.bodyPos;
            float qm = s.bodyRot.x * s.bodyRot.x + s.bodyRot.y * s.bodyRot.y + s.bodyRot.z * s.bodyRot.z + s.bodyRot.w * s.bodyRot.w;
            if (float.IsFinite(qm) && qm > 0.01f)
            {
                V3 bodyFwd = RigMath.Rotate(RigMath.Normalize(s.bodyRot), new V3(0f, 0f, 1f));
                if (bodyFwd.x * bodyFwd.x + bodyFwd.z * bodyFwd.z > 0.01f)
                    userFwd = NormFlat(bodyFwd);
            }
        }

        float targetYaw = YawDegFrom(userFwd);
        float yawRate = 0f;

        if (!userLegsInit)
        {
            userLegsInit = true;
            userLegsPrevPos = userPos;
            userLegsPrevYaw = targetYaw;
            userLegsSmoothedYaw = targetYaw;
            userLegsVel = default;
            userLegsStepPhase = 0f;
            ResetCombatRagdollState();
            userLegsAmp = 0f;
            userLegsAirBlend = 0f;
            userLegsDancePhase = 0f;
        }
        else if (targetingLocal && hasLiveBody && s.hasLiveVel)
        {
            userLegsVel = new V3(s.liveVelX, s.liveVelY, s.liveVelZ);
            userLegsSmoothedYaw = targetYaw;
            if (dt > 0.0005f)
                yawRate = Math.Abs(DeltaAngleDeg(userLegsPrevYaw, targetYaw)) / dt;
            userLegsPrevPos = userPos;
            userLegsPrevYaw = targetYaw;
        }
        else if (dt > 0.0005f)
        {
            float dx = userPos.x - userLegsPrevPos.x;
            float dy = userPos.y - userLegsPrevPos.y;
            float dz = userPos.z - userLegsPrevPos.z;
            float distSq = dx * dx + dy * dy + dz * dz;
            V3 rawVel = default;
            if (distSq <= 2.5f * 2.5f)
            {
                rawVel = new V3(dx / dt, dy / dt, dz / dt);
                float hSq = rawVel.x * rawVel.x + rawVel.z * rawVel.z;
                if (hSq > 14f * 14f)
                {
                    float sc = 14f / (float)Math.Sqrt(hSq);
                    rawVel = new V3(rawVel.x * sc, Math.Clamp(rawVel.y, -14f, 14f), rawVel.z * sc);
                }
                else
                {
                    rawVel = new V3(rawVel.x, Math.Clamp(rawVel.y, -14f, 14f), rawVel.z);
                }
            }

            float vAlpha = 1f - (float)Math.Exp(-(targetingLocal ? 45.0 : 12.0) * dt);
            userLegsVel = new V3(
                userLegsVel.x + (rawVel.x - userLegsVel.x) * vAlpha,
                userLegsVel.y + (rawVel.y - userLegsVel.y) * vAlpha,
                userLegsVel.z + (rawVel.z - userLegsVel.z) * vAlpha);

            float yAlpha = 1f - (float)Math.Exp(-14.0 * dt);
            userLegsSmoothedYaw = (targetingLocal && hasLiveBody) ? targetYaw : LerpAngleDeg(userLegsSmoothedYaw, targetYaw, yAlpha);

            float yawDeltaDeg = DeltaAngleDeg(userLegsPrevYaw, targetYaw);
            yawRate = Math.Abs(yawDeltaDeg) / dt;

            userLegsPrevPos = userPos;
            userLegsPrevYaw = targetYaw;
        }

        ComputeBipedalGaitParams(s.bipedalGait, now,
            out float _, out float gPhase, out float gStrideZ, out float gLiftY,
            out float _, out float gCrouch, out float gJumpY, out float gLean, out bool gSit);

        float rigSc = EffectiveRigScale(s);
        float topGap = Math.Clamp(s.legTorsoGap > 0.05f ? s.legTorsoGap : 0.34f, 0.24f, 0.52f) * rigSc;
        float kneeBend = Math.Clamp(s.legKneeBend, 0.00f, 0.16f);
        float fwdBias = -0.02f * rigSc;
        V3 fwd = ForwardFromYaw(userLegsSmoothedYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float horizSpd = (float)Math.Sqrt(userLegsVel.x * userLegsVel.x + userLegsVel.z * userLegsVel.z);
        bool useHoldWeld = targetingLocal && s.hasNativeHoldWeld && s.nativeHoldViewId > 0 && !s.hasFbtLegs;
        float leadX = 0f, leadY = 0f, leadZ = 0f;
        if (targetingLocal && hasLiveBody)
        {
            bool phaseLocked = s.lastLegSyncAt > 0.0 && (now - s.lastLegSyncAt) <= 0.30;
            float leadSec = useHoldWeld ? 0f : (phaseLocked ? 0.045f : 0.065f);
            if (horizSpd > 0.25f)
            {
                float maxLead = (s.walkSimState == 6 ? 0.55f : (useHoldWeld ? 0.35f : 0.40f)) * rigSc;
                float leadMag = Math.Min(maxLead, horizSpd * leadSec);
                leadX = (userLegsVel.x / horizSpd) * leadMag;
                leadZ = (userLegsVel.z / horizSpd) * leadMag;
            }
            if (Math.Abs(userLegsVel.y) > 0.5f)
            {
                float maxVert = (useHoldWeld ? 0.16f : 0.18f) * rigSc;
                leadY = Math.Clamp(userLegsVel.y * leadSec, -maxVert, maxVert);
            }
        }
        float baseX = userPos.x + fwd.x * fwdBias + leadX;
        float baseZ = userPos.z + fwd.z * fwdBias + leadZ;
        float fwdVel = userLegsVel.x * fwd.x + userLegsVel.z * fwd.z;
        float rightVel = userLegsVel.x * right.x + userLegsVel.z * right.z;

        int legSlot = active[0].Slot;
        float groundY = (targetingLocal && s.hasLiveGroundY)
            ? s.liveGroundY
            : (!s.autoFloorY
                ? SampleSlotSurfaceY(s, legSlot, surfaceY)
                : (userPos.y - (0.72f + 0.51f) * rigSc));

        float legTorsoY = userPos.y + leadY - topGap - (gSit ? 0.14f : gCrouch * 0.4f) * rigSc + gJumpY * 0.35f * rigSc;
        float heightAboveGround = legTorsoY - (groundY + 0.04f * rigSc);

        float targetAir = (!s.autoFloorY && heightAboveGround > 0.86f * rigSc)
            ? Math.Clamp((heightAboveGround - 0.86f * rigSc) / (0.35f * rigSc), 0f, 1f)
            : 0f;
        userLegsAirBlend += (targetAir - userLegsAirBlend) * (1f - (float)Math.Exp(-10.0 * dt));

        bool moving = horizSpd > 0.14f;
        bool pivoting = !moving && yawRate > 24f;
        bool dancingBob = !moving && !pivoting && Math.Abs(userLegsVel.y) > 0.16f;
        float phaseScale = gPhase > 0.01f ? (gPhase / 2.9f) : 1.0f;

        if (gSit)
        {
            userLegsAmp += (0f - userLegsAmp) * (1f - (float)Math.Exp(-10.0 * dt));
        }
        else if (moving)
        {
            float targetAmp = Math.Clamp(horizSpd / 2.0f, 0.18f, 1.0f);
            userLegsStepPhase += dt * Math.Clamp(horizSpd * 2.5f * phaseScale, 2.2f, 13.5f);
            userLegsAmp += (targetAmp - userLegsAmp) * (1f - (float)Math.Exp(-10.0 * dt));
        }
        else if (pivoting)
        {
            userLegsStepPhase += dt * Math.Clamp(yawRate * 0.065f, 2.2f, 7.5f);
            userLegsAmp += (0.38f - userLegsAmp) * (1f - (float)Math.Exp(-8.0 * dt));
        }
        else if (dancingBob)
        {
            userLegsDancePhase += dt * 5.2f;
            userLegsAmp += (0.25f - userLegsAmp) * (1f - (float)Math.Exp(-8.0 * dt));
        }
        else
        {
            userLegsAmp *= (float)Math.Exp(-8.0 * dt);
        }

        float sinW = (float)Math.Sin(userLegsStepPhase);
        float cosW = (float)Math.Cos(userLegsStepPhase);
        float amp = gSit ? 0f : userLegsAmp * (1f - userLegsAirBlend * 0.7f);

        float dirFwd = moving ? Math.Clamp(fwdVel / Math.Max(0.25f, horizSpd), -1f, 1f) : 0.45f;
        float dirRight = moving ? Math.Clamp(rightVel / Math.Max(0.25f, horizSpd), -1f, 1f) : 0f;

        float stanceFootY = Math.Clamp(heightAboveGround / rigSc, 0.26f, 0.72f);
        float airFootY = Math.Clamp(0.74f - Math.Max(0f, userLegsVel.y) * 0.06f, 0.50f, 0.80f);
        float baseFootY = stanceFootY * (1f - userLegsAirBlend) + airFootY * userLegsAirBlend;
        float baseFootZ = (gSit ? 0.54f : (gCrouch > 0.1f ? 0.16f : 0.04f)) - userLegsAirBlend * Math.Clamp(fwdVel * 0.06f, -0.22f, 0.28f);

        float lLiftRaw = Math.Max(0f, cosW);
        float lLiftFrac = lLiftRaw > 0f ? (float)Math.Pow(lLiftRaw, 0.75) : 0f;
        float rLiftRaw = Math.Max(0f, -cosW);
        float rLiftFrac = rLiftRaw > 0f ? (float)Math.Pow(rLiftRaw, 0.75) : 0f;
        float danceKnee = dancingBob ? Math.Abs((float)Math.Sin(userLegsDancePhase)) * 0.08f : 0f;
        float lLift = lLiftFrac * gLiftY * amp;
        float rLift = rLiftFrac * gLiftY * amp;
        float strideAmt = gStrideZ * amp;

        // custom Rz(180°) orientation: upside-down, chest facing FORWARD so both chests overlap cleanly
        // and the back is 100% solid seamless fur. Local +Y -> world DOWN, Local +Z -> world FORWARD,
        // Local +X -> world LEFT (bot.rightHand = user's LEFT leg), Local -X -> world RIGHT (bot.leftHand = user's RIGHT leg).
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        V3 legPos;
        Q4 legBodyRot;
        Q4 legBotRRot;
        Q4 legBotLRot;
        V3 legBotRPos;
        V3 legBotLPos;
        bool m120FbtKneeIk = false;
        V3 m120FbtLeftElbow = s.legIkLeftElbowDir;
        V3 m120FbtRightElbow = s.legIkRightElbowDir;

        if (s.localPlayerEmote && s.emote >= 0)
        {
            bool hasLegClip = FortniteEmoteLibrary.TryGetBakedClipAsync(s.emote, out var legClip) && legClip != null;
            bool fullBodyAcrobatic = hasLegClip && legClip.HasFullBodyRotation;
            double m120SampleTime = hasLegClip
                ? ResolveFormationEmoteSampleTime(s.emoteSeq, s.emote, s.emoteSpeed, s.emoteFreeze, now, ref mode120EmoteFbSeq, ref mode120EmoteFbIdx, ref mode120EmoteFbStart)
                : 0.0;
            EmoteFrame m120Ef = hasLegClip ? legClip.Sample(m120SampleTime, legClip.Loop) : default;

            Q4 worldUpperRot;
            if (targetingLocal && s.hasLiveBodyRot)
            {
                worldUpperRot = RigMath.Normalize(s.liveBodyRot);
            }
            else if (hasLegClip)
            {
                worldUpperRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(0f, userLegsSmoothedYaw, 0f), m120Ef.BodyRot));
            }
            else
            {
                worldUpperRot = RigMath.FromUnityEulerDeg(0f, userLegsSmoothedYaw, 0f);
            }

            V3 emoteFwd = NormFlat(RigMath.Rotate(worldUpperRot, new V3(0f, 0f, 1f)));
            float eYaw = YawDegFrom(emoteFwd);
            V3 emoteRight = new(emoteFwd.z, 0f, -emoteFwd.x);

            V3 hipWorldOff = RigMath.Rotate(worldUpperRot, new V3(0f, -topGap, 0f));
            legPos = new V3(
                userPos.x + hipWorldOff.x,
                userPos.y + hipWorldOff.y,
                userPos.z + hipWorldOff.z);

            if (hasLegClip)
            {
                double sampleTime = m120SampleTime;
                var ef = m120Ef;
                FortniteEmoteLibrary.ResolveEmoteLegPose(
                    ef, sampleTime,
                    out _, out V3 lFootZ, out V3 rFootZ,
                    out float lFootPitch, out float rFootPitch, out float hipRoll, out float hipYaw);

                legBodyRot = RigMath.Normalize(RigMath.Mul(worldUpperRot, flipZ));

                // Rz(180°): user LEFT foot (lFootZ) -> bot.rightHand (legBotRPos); user RIGHT foot (rFootZ) -> bot.leftHand (legBotLPos)
                bool isConcert120 = legClip.IsConcertEvent;
                float floorFootY = Math.Clamp((legPos.y - (groundY + 0.04f * rigSc)) / rigSc, 0.42f, isConcert120 ? 0.88f : 0.84f);
                float lY = lFootZ.y, rY = rFootZ.y;
                if (isConcert120)
                {
                    float jumpFade = 1f - Math.Clamp((ef.BodyOffset.y - 0.12f) / 0.16f, 0f, 1f);
                    if (jumpFade > 0.01f)
                    {
                        float maxRawY = Math.Max(lY, rY);
                        float pinShift = Math.Clamp(floorFootY - maxRawY, -0.30f, 0.38f) * jumpFade;
                        lY += pinShift;
                        rY += pinShift;
                    }
                }
                else if (!fullBodyAcrobatic)
                {
                    float maxRawY = Math.Max(lY, rY);
                    float jumpFade = 1f - Math.Clamp((ef.BodyOffset.y - 0.26f) / 0.14f, 0f, 1f);
                    if (maxRawY > 0.15f && jumpFade > 0.01f)
                    {
                        float pinShift = Math.Clamp(floorFootY - maxRawY, -0.25f, 0.30f) * jumpFade;
                        lY += pinShift;
                        rY += pinShift;
                    }
                }
                float maxFootY = (fullBodyAcrobatic || (isConcert120 && ef.BodyOffset.y > 0.20f)) ? 0.88f : floorFootY;
                legBotRPos = new V3(Math.Clamp(lFootZ.x, -0.62f, 0.62f), Math.Clamp(lY, 0.06f, maxFootY), Math.Clamp(lFootZ.z, -0.62f, 0.68f));
                legBotLPos = new V3(Math.Clamp(rFootZ.x, -0.62f, 0.62f), Math.Clamp(rY, 0.06f, maxFootY), Math.Clamp(rFootZ.z, -0.62f, 0.68f));
                legBotRRot = ComputeFusedFootRot(legBodyRot, emoteFwd, emoteRight, isLeftHandBone: false, lFootPitch, pointAlongShin: fullBodyAcrobatic);
                legBotLRot = ComputeFusedFootRot(legBodyRot, emoteFwd, emoteRight, isLeftHandBone: true, rFootPitch, pointAlongShin: fullBodyAcrobatic);
            }
            else
            {
                legBodyRot = RigMath.Normalize(RigMath.Mul(worldUpperRot, flipZ));
                float standY = Math.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                legBotRPos = new V3(0.115f, standY, 0.02f);
                legBotLPos = new V3(-0.115f, standY, 0.02f);
                legBotRRot = ComputeFusedFootRot(legBodyRot, emoteFwd, emoteRight, isLeftHandBone: false, 0f);
                legBotLRot = ComputeFusedFootRot(legBodyRot, emoteFwd, emoteRight, isLeftHandBone: true, 0f);
            }
        }
        else if (s.hasFbtLegs && s.walkSimState != 14)
        {
            mode120EmoteFbSeq = -1;
            mode120EmoteFbIdx = -1;
            Q4 fbtUpperRot = (targetingLocal && s.hasLiveBodyRot)
                ? RigMath.Normalize(s.liveBodyRot)
                : RigMath.FromUnityEulerDeg(0f, userLegsSmoothedYaw, 0f);
            ApplyFullBodyLegs(
                userPos, fbtUpperRot, rigSc, topGap, fwdBias, flipZ, s, fwd, right,
                out legPos, out legBodyRot,
                out legBotLPos, out legBotLRot,
                out legBotRPos, out legBotRRot,
                out m120FbtKneeIk, out m120FbtLeftElbow, out m120FbtRightElbow,
                groundY, targetingLocal && s.hasLiveGroundY);
        }
        else if (s.walkSimState > 0)
        {
            mode120EmoteFbSeq = -1;
            mode120EmoteFbIdx = -1;
            float phaseRad = s.walkSimPhase * (float)(Math.PI * 2.0);
            float wsSin = (float)Math.Sin(phaseRad);
            float wsCos = (float)Math.Cos(phaseRad);
            float wsSpd = Math.Clamp(s.walkSimSpeed, 0f, 1.5f);

            switch (s.walkSimState)
            {
                case 6: // Rigid -55 deg power slide matching custom Rz(180°)
                    {
                        V3 slideFwd = (s.walkSimSlideDir.x * s.walkSimSlideDir.x + s.walkSimSlideDir.z * s.walkSimSlideDir.z > 0.01f)
                            ? NormFlat(s.walkSimSlideDir)
                            : fwd;
                        V3 slideRight = new(slideFwd.z, 0f, -slideFwd.x);
                        float slideYaw = YawDegFrom(slideFwd);
                        bool leftLead = s.walkSimSlideLeftLead;
                        float slidePitch = (s.walkSimPitchDeg < -0.5f) ? Math.Clamp(s.walkSimPitchDeg, -55f, 0f) : -55f;
                        Q4 upperSlideRot = RigMath.FromUnityEulerDeg(slidePitch, slideYaw, 0f);
                        V3 slideHipOff = RigMath.Rotate(upperSlideRot, new V3(0f, -(topGap + 0.02f * rigSc), fwdBias));

                        legBodyRot = RigMath.Normalize(RigMath.Mul(upperSlideRot, flipZ));
                        legPos = new V3(
                            userPos.x + slideHipOff.x + leadX,
                            Math.Max(groundY + 0.16f * rigSc, userPos.y + slideHipOff.y + leadY),
                            userPos.z + slideHipOff.z + leadZ);

                        legBotRPos = leftLead ? new V3(0.12f, 0.78f, 0.39f) : new V3(0.13f, 0.75f, 0.37f);
                        legBotLPos = leftLead ? new V3(-0.13f, 0.75f, 0.37f) : new V3(-0.12f, 0.78f, 0.39f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, slideFwd, slideRight, isLeftHandBone: false, 0f, pointAlongShin: true);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, slideFwd, slideRight, isLeftHandBone: true, 0f, pointAlongShin: true);
                        break;
                    }
                case 4: // Crouch Idle
                case 5: // Crouch Walk
                    {
                        bool cwMoving = s.walkSimState == 5;
                        float baseY = Math.Clamp(heightAboveGround / rigSc, 0.44f, 0.54f);
                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(6f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, legTorsoY, baseZ);
                        if (cwMoving)
                        {
                            float cwNormSpd = Math.Clamp(wsSpd / 0.30f, 0.20f, 1.20f);
                            EvaluateClassicWalkLeg(s.walkSimPhase, s.walkSimDirX, s.walkSimDirZ, cwNormSpd, 0.14f, 0.12f, 0.06f, baseY, 0.34f, true, out float lx, out float ly, out float lz, out float lp);
                            EvaluateClassicWalkLeg(s.walkSimPhase + 0.5f, s.walkSimDirX, s.walkSimDirZ, cwNormSpd, 0.14f, 0.12f, 0.06f, baseY, 0.34f, false, out float rx, out float ry, out float rz, out float rp);
                            legBotRPos = new V3(lx + 0.01f, ly, lz + 0.06f);
                            legBotLPos = new V3(rx - 0.01f, ry, rz + 0.06f);
                            legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, lp * 0.6f);
                            legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, rp * 0.6f);
                        }
                        else
                        {
                            legBotRPos = new V3(0.145f, baseY, 0.08f);
                            legBotLPos = new V3(-0.145f, baseY, 0.08f);
                            legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, -4f);
                            legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, -4f);
                        }
                        break;
                    }
                case 3: // Sprint
                    {
                        float baseY = Math.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                        float spNorm = Math.Clamp(wsSpd, 0.35f, 1.35f);
                        EvaluateClassicWalkLeg(s.walkSimPhase, s.walkSimDirX, s.walkSimDirZ, spNorm, 0.30f, 0.28f, 0.24f, baseY, 0.48f, true, out float lx, out float ly, out float lz, out float lp);
                        EvaluateClassicWalkLeg(s.walkSimPhase + 0.5f, s.walkSimDirX, s.walkSimDirZ, spNorm, 0.30f, 0.28f, 0.24f, baseY, 0.48f, false, out float rx, out float ry, out float rz, out float rp);

                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(6f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, legTorsoY - 0.02f * rigSc, baseZ);
                        legBotRPos = new V3(lx, ly, lz);
                        legBotLPos = new V3(rx, ry, rz);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, lp);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, rp);
                        break;
                    }
                case 2: // Walk
                    {
                        float baseY = Math.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                        float wkNorm = Math.Clamp(wsSpd / 0.55f, 0.15f, 1.35f);
                        EvaluateClassicWalkLeg(s.walkSimPhase, s.walkSimDirX, s.walkSimDirZ, wkNorm, 0.26f, 0.24f, 0.16f, baseY, 0.56f, true, out float lx, out float ly, out float lz, out float lp);
                        EvaluateClassicWalkLeg(s.walkSimPhase + 0.5f, s.walkSimDirX, s.walkSimDirZ, wkNorm, 0.26f, 0.24f, 0.16f, baseY, 0.56f, false, out float rx, out float ry, out float rz, out float rp);

                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(1.0f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, legTorsoY - 0.02f * rigSc, baseZ);
                        legBotRPos = new V3(lx, ly, lz);
                        legBotLPos = new V3(rx, ry, rz);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, lp);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, rp);
                        break;
                    }
                case 7: // JumpUp
                    {
                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(-6f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, userPos.y + leadY - topGap, baseZ);
                        legBotRPos = new V3(0.115f, 0.64f, 0.16f);
                        legBotLPos = new V3(-0.115f, 0.76f, -0.10f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, 12f);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, 16f);
                        break;
                    }
                case 8: // JumpFall
                    {
                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(4f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, userPos.y + leadY - topGap, baseZ);
                        legBotRPos = new V3(0.115f, 0.80f, 0.06f);
                        legBotLPos = new V3(-0.115f, 0.80f, 0.06f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, -8f);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, -8f);
                        break;
                    }
                case 9: // Land
                    {
                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(6f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, userPos.y + leadY - 0.44f * rigSc, baseZ);
                        legBotRPos = new V3(0.14f, 0.66f, 0.06f);
                        legBotLPos = new V3(-0.14f, 0.66f, 0.06f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, -6f);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, -6f);
                        break;
                    }
                case 11: // Sit
                    {
                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(-4f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, Math.Max(groundY + 0.10f * rigSc, userPos.y + leadY - 0.40f * rigSc), baseZ);
                        float sitFootY = Math.Clamp((legPos.y - (groundY + 0.04f * rigSc)) / rigSc + 0.04f, 0.08f, 0.16f);
                        legBotRPos = new V3(0.12f, sitFootY, 0.80f);
                        legBotLPos = new V3(-0.12f, sitFootY, 0.80f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, -45f);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, -45f);
                        break;
                    }
                case 12: // LieDown
                    {
                        float liePitch = (s.walkSimPitchDeg < -5f) ? s.walkSimPitchDeg : -86f;
                        Q4 upperLieRot = RigMath.FromUnityEulerDeg(liePitch, userLegsSmoothedYaw, 0f);
                        V3 lieHipOff = RigMath.Rotate(upperLieRot, new V3(0f, -0.44f * rigSc, -0.01f * rigSc));
                        legBodyRot = RigMath.Normalize(RigMath.Mul(upperLieRot, flipZ));
                        legPos = new V3(userPos.x + lieHipOff.x + leadX, userPos.y + lieHipOff.y + leadY, userPos.z + lieHipOff.z + leadZ);
                        legBotRPos = new V3(0.12f, 0.82f, 0.04f);
                        legBotLPos = new V3(-0.12f, 0.82f, 0.04f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, 0f, pointAlongShin: true);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, 0f, pointAlongShin: true);
                        break;
                    }
                case 13: // Flip
                    {
                        Q4 upperFlipRot = RigMath.FromUnityEulerDeg(s.walkSimPitchDeg + s.walkSimFlipPitch, userLegsSmoothedYaw, s.walkSimFlipRoll);
                        V3 flipHipOff = RigMath.Rotate(upperFlipRot, new V3(0f, -0.44f * rigSc, -0.01f * rigSc));
                        legBodyRot = RigMath.Normalize(RigMath.Mul(upperFlipRot, flipZ));
                        legPos = new V3(userPos.x + flipHipOff.x + leadX, userPos.y + flipHipOff.y + leadY, userPos.z + flipHipOff.z + leadZ);
                        legBotRPos = new V3(0.13f, 0.44f, 0.22f);
                        legBotLPos = new V3(-0.13f, 0.44f, 0.22f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, 0f);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, 0f);
                        break;
                    }
                case 10: // Fly
                    {
                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(4f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, userPos.y + leadY - topGap, baseZ);
                        legBotRPos = new V3(0.115f, 0.82f, -0.12f);
                        legBotLPos = new V3(-0.115f, 0.82f, -0.12f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, 22f);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, 22f);
                        break;
                    }
                case 14: // Spider Mode (default I) — surface wall/ceiling IK or flat floor delayed rear legs
                    {
                        if (s.hasSpiderSurface)
                        {
                            V3 upperSpPosS = new(userPos.x, userPos.y, userPos.z);
                            ApplySpiderSurfaceLower(upperSpPosS, s.spiderUpperRot, s.spiderLowerRot, fwd, right,
                                topGap, -0.02f * rigSc, s.spiderBL, s.spiderNormBL, s.spiderBR, s.spiderNormBR, rigSc,
                                out legPos, out legBodyRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                            float spTrans120 = Math.Clamp(s.walkSimPitchDeg / 76f, 0f, 1f);
                            if (spTrans120 < 0.999f)
                            {
                                Q4 stR = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, 0f);
                                Q4 stL = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, 0f);
                                legBotRRot = RigMath.Normalize(RigMath.Slerp(stR, legBotRRot, spTrans120));
                                legBotLRot = RigMath.Normalize(RigMath.Slerp(stL, legBotLRot, spTrans120));
                            }
                            break;
                        }
                        float spPitch = s.walkSimPitchDeg > 5f ? Math.Min(s.walkSimPitchDeg, 78f) : 76f;
                        // Weld lower body 1:1 with upper body yaw/rotation (no torso twist lag)
                        float spLegYaw = userLegsSmoothedYaw;
                        float spAmp = Math.Clamp(wsSpd > 0.05f ? Math.Clamp(wsSpd * 1.15f, 0.35f, 1.25f) : 0f, 0f, 1.25f);
                        float spRoll = (float)Math.Sin(phaseRad) * 5.5f * Math.Clamp(spAmp, 0f, 1f);
                        Q4 upperSpRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(spPitch, userLegsSmoothedYaw, spRoll));
                        V3 upperSpPos = new(userPos.x + leadX, userPos.y + leadY, userPos.z + leadZ);
                        ComputeSpiderLowerLimbs(upperSpPos, upperSpRot, spLegYaw, spPitch, spRoll, groundY, rigSc, topGap, -0.02f * rigSc, s.walkSimPhase + spiderTurnStepPhase, spAmp, flipZ,
                            out legPos, out legBodyRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                        break;
                    }
                case 15: // Snake Mode (default L) — prone slithering tail
                    {
                        ComputeSnakePose(new V3(baseX, userPos.y, baseZ), userLegsSmoothedYaw, groundY, rigSc, topGap, s.walkSimPhase, wsSpd, flipZ, hasPilotPos: false,
                            out _, out _, out _, out _, out _, out _, out _,
                            out legPos, out legBodyRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                        break;
                    }
                case 16: // Dog 4-Leg Mode (default J) — narrow hind paws & diagonal trot / gallop
                    {
                        ComputeDogPose(new V3(baseX, userPos.y, baseZ), userLegsSmoothedYaw, groundY, rigSc, topGap, s.walkSimPhase, wsSpd, now, flipZ, hasPilotPos: false,
                            out _, out _, out _, out _, out _, out _, out _,
                            out legPos, out legBodyRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                        break;
                    }
                case 17: // Bird Mode (default O) — flat horizontal body & wide flapping wings
                    {
                        ComputeBirdPose(new V3(baseX, userPos.y, baseZ), userLegsSmoothedYaw, groundY, rigSc, topGap, s.walkSimPhase, wsSpd, now, s.walkSimPitchDeg, -s.walkSimDirX * 16f, s.walkSimDirX, s.walkSimDirZ, flipZ, hasPilotPos: false,
                            out _, out _, out _, out _, out _, out _, out _,
                            out legPos, out legBodyRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                        break;
                    }
                default: // 1 = Idle
                    {
                        float standY = Math.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                        legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(0f, userLegsSmoothedYaw, 0f), flipZ));
                        legPos = new V3(baseX, legTorsoY, baseZ);
                        legBotRPos = new V3(0.115f, standY, 0.02f);
                        legBotLPos = new V3(-0.115f, standY, 0.02f);
                        legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, 0f);
                        legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, 0f);
                        break;
                    }
            }
        }
        else
        {
            float walkLean = gSit ? gLean : Math.Clamp(fwdVel * 1.4f, -6f, 8f);
            legBodyRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(walkLean * 0.45f, userLegsSmoothedYaw, 0f), flipZ));
            float vrBaseY = Math.Clamp(baseFootY, 0.76f, 0.84f);
            if (gSit || amp <= 0.02f)
            {
                legBotRPos = new(0.115f, vrBaseY - danceKnee, baseFootZ);
                legBotLPos = new(-0.115f, vrBaseY - danceKnee, baseFootZ);
                legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, gSit ? -35f : 0f);
                legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, gSit ? -35f : 0f);
            }
            else
            {
                float vrPhase = userLegsStepPhase / (float)(Math.PI * 2.0);
                EvaluateClassicWalkLeg(vrPhase, dirRight, dirFwd, amp, 0.26f, 0.24f, 0.16f, vrBaseY, 0.56f, true, out float lx, out float ly, out float lz, out float lp);
                EvaluateClassicWalkLeg(vrPhase + 0.5f, dirRight, dirFwd, amp, 0.26f, 0.24f, 0.16f, vrBaseY, 0.56f, false, out float rx, out float ry, out float rz, out float rp);
                legBotRPos = new(lx, Math.Max(0.56f, ly - danceKnee), lz);
                legBotLPos = new(rx, Math.Max(0.56f, ry - danceKnee), rz);
                legBotRRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: false, lp);
                legBotLRot = ComputeFusedFootRot(legBodyRot, fwd, right, isLeftHandBone: true, rp);
            }
            legPos = new V3(baseX, legTorsoY, baseZ);
        }

        Q4 legHeadRot = (float.IsFinite(s.legHeadRotX) && float.IsFinite(s.legHeadRotY) && float.IsFinite(s.legHeadRotZ))
            ? RigMath.FromUnityEulerDeg(s.legHeadRotX, s.legHeadRotY, s.legHeadRotZ)
            : HiddenInsideBodyHeadRot;

        bool mlInvertIk = (s.walkSimState == 14 && (!s.hasSpiderSurface || s.spiderSurfNormal.y < 0.70f || s.walkSimPitchDeg >= 26f)) || s.walkSimState == 16;
        float mlIkSign = mlInvertIk ? -1f : 1f;
        bool mlUseIk = m120FbtKneeIk || s.hasLegIkData;
        V3 mlLeftElbow = m120FbtKneeIk
            ? m120FbtLeftElbow
            : new V3(s.legIkLeftElbowDir.x * mlIkSign, s.legIkLeftElbowDir.y * mlIkSign, s.legIkLeftElbowDir.z * mlIkSign);
        V3 mlRightElbow = m120FbtKneeIk
            ? m120FbtRightElbow
            : new V3(s.legIkRightElbowDir.x * mlIkSign, s.legIkRightElbowDir.y * mlIkSign, s.legIkRightElbowDir.z * mlIkSign);
        slotPoses[legSlot] = new BotFormationPose
        {
            Valid = true,
            Pos = legPos,
            BodyRot = legBodyRot,
            HeadRot = legHeadRot,
            LHandPos = legBotLPos,
            LHandRot = legBotLRot,
            RHandPos = legBotRPos,
            RHandRot = legBotRRot,
            HandPosition = 0,
            Yaw = userLegsSmoothedYaw,
            IsLowerLimbRole = true,
            UseForwardKneeIK = mlUseIk,
            TargetBodyRot = s.legIkBodyInitRot,
            LeftElbowDir = mlLeftElbow,
            RightElbowDir = mlRightElbow,
            UseNativeHoldWeld = useHoldWeld,
            NativeHoldViewId = useHoldWeld ? s.nativeHoldViewId : -1,
            NativeHoldOffset = useHoldWeld ? s.nativeHoldOffset : default
        };

        // Extra bots cleanly orbit in a non-overlapping companion ring around the user
        int extraCount = active.Count - 1;
        if (extraCount > 0)
        {
            float ringR = Math.Max(2.4f, s.radius);
            for (int rank = 1; rank < active.Count; rank++)
            {
                int extraSlot = active[rank].Slot;
                double ang = (Math.PI * 2.0 * (rank - 1)) / extraCount + now * 0.25;
                float ex = userPos.x + (float)Math.Cos(ang) * ringR;
                float ez = userPos.z + (float)Math.Sin(ang) * ringR;
                float ey = SampleSlotSurfaceY(s, extraSlot, surfaceY) + StandingRigHeight * rigSc;
                float bounce = Math.Abs((float)Math.Sin(now * 3.6 + rank * 0.8)) * 0.08f * rigSc;
                float faceYaw = YawDegFrom(new V3(userPos.x - ex, 0f, userPos.z - ez));
                float clap = (float)Math.Sin(now * 4.2 + rank) * 0.08f;

                slotPoses[extraSlot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = new V3(ex, ey + bounce, ez),
                    BodyRot = RigMath.FromYawDeg(faceYaw),
                    HeadRot = RigMath.FromUnityEulerDeg((float)Math.Sin(now * 2.8 + rank) * 8f, 0f, 0f),
                    LHandPos = new V3(-0.22f + clap * 0.8f, -0.10f + Math.Abs(clap) * 0.5f, 0.34f),
                    LHandRot = RigMath.Identity,
                    RHandPos = new V3(0.22f - clap * 0.8f, -0.10f + Math.Abs(clap) * 0.5f, 0.34f),
                    RHandRot = RigMath.Identity,
                    HandPosition = 0,
                    Yaw = faceYaw,
                    IsLowerLimbRole = false
                };
            }
        }
    }

    // Mode 123: Head-Stack Totem (On Me) - bots balance vertically on user's head

    private void UpdateHeadStackTotem(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, double now, float dt)
    {
        if (active == null || active.Count == 0) return;

        bool targetingLocal = s.targetActor <= 0 || s.targetActor == s.localActorNr;
        bool hasLiveBody = s.poseValid &&
            (Math.Abs(s.bodyPos.x) > 0.001f || Math.Abs(s.bodyPos.y) > 0.001f || Math.Abs(s.bodyPos.z) > 0.001f);

        V3 userPos = anchorPos;
        V3 userFwd = NormFlat(anchorFwd);
        if (targetingLocal && hasLiveBody)
        {
            userPos = s.bodyPos;
            float qm = s.bodyRot.x * s.bodyRot.x + s.bodyRot.y * s.bodyRot.y + s.bodyRot.z * s.bodyRot.z + s.bodyRot.w * s.bodyRot.w;
            if (float.IsFinite(qm) && qm > 0.01f)
            {
                V3 bodyFwd = RigMath.Rotate(RigMath.Normalize(s.bodyRot), new V3(0f, 0f, 1f));
                if (bodyFwd.x * bodyFwd.x + bodyFwd.z * bodyFwd.z > 0.01f)
                    userFwd = NormFlat(bodyFwd);
            }
        }

        float targetYaw = YawDegFrom(userFwd);
        if (!headTotemInit)
        {
            headTotemInit = true;
            headTotemPrevPos = userPos;
            headTotemPrevYaw = targetYaw;
            headTotemSmoothedYaw = targetYaw;
            headTotemVel = default;
            headTotemTurnRate = 0f;
        }
        else if (dt > 0.0005f)
        {
            float dx = userPos.x - headTotemPrevPos.x;
            float dy = userPos.y - headTotemPrevPos.y;
            float dz = userPos.z - headTotemPrevPos.z;
            V3 rawVel = (dx * dx + dy * dy + dz * dz <= 9f)
                ? new V3(Math.Clamp(dx / dt, -10f, 10f), Math.Clamp(dy / dt, -10f, 10f), Math.Clamp(dz / dt, -10f, 10f))
                : default;
            float vAlpha = 1f - (float)Math.Exp(-9.0 * dt);
            headTotemVel = new V3(
                headTotemVel.x + (rawVel.x - headTotemVel.x) * vAlpha,
                headTotemVel.y + (rawVel.y - headTotemVel.y) * vAlpha,
                headTotemVel.z + (rawVel.z - headTotemVel.z) * vAlpha);

            float rawTurn = Math.Clamp(DeltaAngleDeg(headTotemPrevYaw, targetYaw) / dt, -240f, 240f);
            float tAlpha = 1f - (float)Math.Exp(-8.0 * dt);
            headTotemTurnRate += (rawTurn - headTotemTurnRate) * tAlpha;
            headTotemSmoothedYaw = LerpAngleDeg(headTotemSmoothedYaw, targetYaw, 1f - (float)Math.Exp(-11.0 * dt));

            headTotemPrevPos = userPos;
            headTotemPrevYaw = targetYaw;
        }

        float rigSc = EffectiveRigScale(s);
        V3 fwd = ForwardFromYaw(headTotemSmoothedYaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        float velRight = headTotemVel.x * right.x + headTotemVel.z * right.z;

        for (int rank = 0; rank < active.Count; rank++)
        {
            int slot = active[rank].Slot;
            float swayFactor = (rank + 1) * 0.055f;
            float trailX = Math.Clamp(-headTotemVel.x * swayFactor, -0.55f, 0.55f);
            float trailZ = Math.Clamp(-headTotemVel.z * swayFactor, -0.55f, 0.55f);
            float idleSway = (float)Math.Sin(now * 2.4 + rank * 0.65) * 0.035f * (rank + 1);
            float turnLean = Math.Clamp(headTotemTurnRate * 0.0028f * (rank + 1), -0.35f, 0.35f);

            float px = userPos.x + trailX + right.x * (idleSway + turnLean * 0.4f);
            float pz = userPos.z + trailZ + right.z * (idleSway + turnLean * 0.4f);
            float py = userPos.y + (0.64f + rank * 0.62f) * rigSc;

            float rankYaw = headTotemSmoothedYaw - Math.Clamp(headTotemTurnRate * 0.08f * rank, -32f, 32f);
            float rollDeg = Math.Clamp(-velRight * 3.5f * (rank + 1) + idleSway * 35f, -22f, 22f);
            float tilt = Math.Clamp((idleSway + turnLean) * 0.35f, -0.18f, 0.18f);

            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new V3(px, py, pz),
                BodyRot = RigMath.FromUnityEulerDeg(Math.Clamp(-headTotemVel.z * 2.2f, -10f, 10f), rankYaw, rollDeg),
                HeadRot = RigMath.FromUnityEulerDeg((float)Math.Sin(now * 2.1 + rank) * 6f, 0f, -rollDeg * 0.4f),
                LHandPos = new V3(-0.42f, 0.06f + tilt, 0.14f),
                LHandRot = RigMath.Identity,
                RHandPos = new V3(0.42f, 0.06f - tilt, 0.14f),
                RHandRot = RigMath.Identity,
                HandPosition = 0,
                Yaw = rankYaw,
                IsLowerLimbRole = false
            };
        }
    }

    // Shared server-sided creature modes: Snake (ws=15), Dog 4-Leg (ws=16), Bird (ws=17)
    private static void ComputeSnakePose(
        V3 anchorPos, float yawDeg, float surfY, float rigSc, float topGap,
        float phase01, float wsSpd, Q4 flipZ, bool hasPilotPos,
        out V3 upperPos, out Q4 upperRot, out Q4 upperHeadRot,
        out V3 uLPos, out Q4 uLRot, out V3 uRPos, out Q4 uRRot,
        out V3 legPos, out Q4 legRot,
        out V3 legBotLPos, out Q4 legBotLRot, out V3 legBotRPos, out Q4 legBotRRot)
    {
        float pRad = phase01 * (float)(Math.PI * 2.0);
        float amp = Math.Clamp(wsSpd > 0.05f ? Math.Clamp(wsSpd * 1.15f, 0.35f, 1.25f) : 0.18f, 0.18f, 1.25f);
        float headYaw = yawDeg + (float)Math.Sin(pRad) * 14f * amp;
        float bodyRoll = (float)Math.Sin(pRad) * 8f * amp;
        float upperY = hasPilotPos ? Math.Clamp(anchorPos.y, surfY + 0.14f * rigSc, surfY + 0.20f * rigSc) : (surfY + 0.16f * rigSc);
        upperPos = new(anchorPos.x, upperY, anchorPos.z);
        upperRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(86f, headYaw, bodyRoll));
        upperHeadRot = RigMath.FromUnityEulerDeg(-74f, (float)Math.Sin(pRad - 0.5f) * 8f * amp, 0f);

        V3 uFwd = NormFlat(RigMath.Rotate(upperRot, new V3(0f, 0f, 1f)));
        V3 uRight = new(uFwd.z, 0f, -uFwd.x);
        // Tuck front arms tightly inward, back, and down under the belly (zero protruding arms)
        float armWave = (float)Math.Sin(pRad) * 0.025f * amp;
        uLPos = new(-0.06f + armWave, -0.68f, 0.10f);
        uRPos = new(0.06f + armWave, -0.68f, 0.10f);
        V3 tuckFinger = new(-uFwd.x * 0.90f, -0.35f, -uFwd.z * 0.90f);
        uLRot = ComputeFusedUpperHandRot(upperRot, uFwd, uRight, isLeft: true, tuckFinger, uRight);
        uRRot = ComputeFusedUpperHandRot(upperRot, uFwd, uRight, isLeft: false, tuckFinger, new V3(-uRight.x, 0f, -uRight.z));

        // Zero-gap welded spine along upperRot's actual -Y axis
        float snakeWeldGap = Math.Clamp(topGap - 0.10f * rigSc, 0.18f * rigSc, 0.26f * rigSc);
        V3 spineOff = RigMath.Rotate(upperRot, new V3(0f, -snakeWeldGap, 0f));
        float legY = Math.Max(surfY + 0.14f * rigSc, upperPos.y + spineOff.y);
        legPos = new(upperPos.x + spineOff.x, legY, upperPos.z + spineOff.z);
        float tailYaw = yawDeg + (float)Math.Sin(pRad - 1.35f) * 20f * amp;
        V3 tailDir = ForwardFromYaw(tailYaw);
        Q4 tailUpperRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(86f, tailYaw, (float)Math.Sin(pRad - 1.35f) * 6f * amp));
        legRot = RigMath.Normalize(RigMath.Mul(tailUpperRot, flipZ));

        // Sleek fused ground-hugging tail
        float tailWaveX = (float)Math.Sin(pRad - 2.3f) * 0.20f * amp;
        legBotLPos = new(-0.03f + tailWaveX, 0.80f, 0.06f);
        legBotRPos = new(0.03f + tailWaveX, 0.76f, 0.06f);
        V3 backFwd = new(-tailDir.x, 0f, -tailDir.z);
        V3 backRight = new(tailDir.z, 0f, -tailDir.x);
        legBotLRot = ComputeFusedFootRot(legRot, backFwd, backRight, isLeftHandBone: true, 0f, pointAlongShin: true);
        legBotRRot = ComputeFusedFootRot(legRot, backFwd, backRight, isLeftHandBone: false, 0f, pointAlongShin: true);
    }

    private static void ComputeDogPose(
        V3 anchorPos, float yawDeg, float surfY, float rigSc, float topGap,
        float phase01, float wsSpd, double now, Q4 flipZ, bool hasPilotPos,
        out V3 upperPos, out Q4 upperRot, out Q4 upperHeadRot,
        out V3 uLPos, out Q4 uLRot, out V3 uRPos, out Q4 uRRot,
        out V3 legPos, out Q4 legRot,
        out V3 legBotLPos, out Q4 legBotLRot, out V3 legBotRPos, out Q4 legBotRRot)
    {
        float pRad = phase01 * (float)(Math.PI * 2.0);
        bool moving = wsSpd > 0.05f;
        bool gallop = moving && wsSpd > 0.72f;
        float amp = moving ? Math.Clamp(wsSpd * 1.15f, 0.35f, 1.25f) : 0f;
        float pitchRock = gallop ? (float)Math.Sin(pRad) * 8f * Math.Min(1f, amp) : 0f;
        float rollWobble = moving ? (float)Math.Sin(pRad) * 4f * Math.Min(1f, amp) : 0f;
        float bounceY = gallop ? Math.Abs((float)Math.Sin(pRad)) * 0.06f * rigSc : 0f;
        float upperY = hasPilotPos ? Math.Max(surfY + 0.76f * rigSc, anchorPos.y) : (surfY + 0.76f * rigSc + bounceY);
        upperPos = new(anchorPos.x, upperY, anchorPos.z);
        upperRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(82f + pitchRock, yawDeg, rollWobble));
        float headBob = moving ? (float)Math.Sin(pRad * 2f) * 6f : (float)Math.Sin(now * 2.2) * 3f;
        float headTilt = moving ? 0f : (float)Math.Sin(now * 1.4) * 7f;
        upperHeadRot = RigMath.FromUnityEulerDeg(-70f + headBob, 0f, headTilt);

        V3 dFwd = ForwardFromYaw(yawDeg);
        V3 dRight = new(dFwd.z, 0f, -dFwd.x);
        float pawFloorY = surfY + 0.05f * rigSc;

        // Front paws: diagonal trot (FL + BR, FR + BL) or bounding gallop (both front together)
        float flP = phase01;
        float frP = gallop ? phase01 : (phase01 + 0.5f);
        float flSw = (float)Math.Sin(flP * Math.PI * 2.0) * (gallop ? 0.24f : 0.18f) * amp;
        float frSw = (float)Math.Sin(frP * Math.PI * 2.0) * (gallop ? 0.24f : 0.18f) * amp;
        float flLift = Math.Max(0f, (float)Math.Cos(flP * Math.PI * 2.0)) * (gallop ? 0.14f : 0.09f) * amp;
        float frLift = Math.Max(0f, (float)Math.Cos(frP * Math.PI * 2.0)) * (gallop ? 0.14f : 0.09f) * amp;

        V3 wFL = new(upperPos.x - dRight.x * (0.20f * rigSc) + dFwd.x * ((0.22f + flSw) * rigSc), pawFloorY + flLift * rigSc, upperPos.z - dRight.z * (0.20f * rigSc) + dFwd.z * ((0.22f + flSw) * rigSc));
        V3 wFR = new(upperPos.x + dRight.x * (0.20f * rigSc) + dFwd.x * ((0.22f + frSw) * rigSc), pawFloorY + frLift * rigSc, upperPos.z + dRight.z * (0.20f * rigSc) + dFwd.z * ((0.22f + frSw) * rigSc));
        uLPos = WorldToLocalHand(upperPos, upperRot, wFL, rigSc, maxLen: 0.94f);
        uRPos = WorldToLocalHand(upperPos, upperRot, wFR, rigSc, maxLen: 0.94f);
        V3 pawFinger = new(dFwd.x * 0.92f, -0.25f, dFwd.z * 0.92f);
        V3 pawPalm = new(0f, -1f, 0f);
        uLRot = ComputeFusedUpperHandRot(upperRot, dFwd, dRight, isLeft: true, pawFinger, pawPalm);
        uRRot = ComputeFusedUpperHandRot(upperRot, dFwd, dRight, isLeft: false, pawFinger, pawPalm);

        // Tightly welded rear hips at full standing dog height (no sag/no gap) with locked inverted knee poles (-1f)
        float dogGap = Math.Clamp(topGap * 0.92f, 0.24f * rigSc, 0.36f * rigSc);
        V3 hipOff = RigMath.Rotate(upperRot, new V3(0f, -dogGap, 0f));
        legPos = new(upperPos.x + hipOff.x, Math.Max(surfY + 0.70f * rigSc, upperPos.y + hipOff.y), upperPos.z + hipOff.z);
        legRot = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));

        float blP = gallop ? (phase01 + 0.42f) : (phase01 + 0.5f);
        float brP = gallop ? (phase01 + 0.42f) : phase01;
        float blSw = (float)Math.Sin(blP * Math.PI * 2.0) * (gallop ? 0.22f : 0.17f) * amp;
        float brSw = (float)Math.Sin(brP * Math.PI * 2.0) * (gallop ? 0.22f : 0.17f) * amp;
        float blLift = Math.Max(0f, (float)Math.Cos(blP * Math.PI * 2.0)) * (gallop ? 0.13f : 0.09f) * amp;
        float brLift = Math.Max(0f, (float)Math.Cos(brP * Math.PI * 2.0)) * (gallop ? 0.13f : 0.09f) * amp;

        V3 wBL = new(legPos.x - dRight.x * (0.17f * rigSc) + dFwd.x * ((-0.18f + blSw) * rigSc), pawFloorY + blLift * rigSc, legPos.z - dRight.z * (0.17f * rigSc) + dFwd.z * ((-0.18f + blSw) * rigSc));
        V3 wBR = new(legPos.x + dRight.x * (0.17f * rigSc) + dFwd.x * ((-0.18f + brSw) * rigSc), pawFloorY + brLift * rigSc, legPos.z + dRight.z * (0.17f * rigSc) + dFwd.z * ((-0.18f + brSw) * rigSc));
        // On Rz(180°) flipped lower bot: rHandPos = world LEFT foot, lHandPos = world RIGHT foot
        legBotRPos = WorldToLocalHand(legPos, legRot, wBL, rigSc, maxLen: 0.94f);
        legBotLPos = WorldToLocalHand(legPos, legRot, wBR, rigSc, maxLen: 0.94f);
        legBotRRot = ComputeFusedUpperHandRot(legRot, dFwd, dRight, isLeft: false, pawFinger, pawPalm);
        legBotLRot = ComputeFusedUpperHandRot(legRot, dFwd, dRight, isLeft: true, pawFinger, pawPalm);
    }

    private static void ComputeBirdPose(
        V3 anchorPos, float yawDeg, float surfY, float rigSc, float topGap,
        float phase01, float wsSpd, double now, float bodyPitchDeg, float bodyRollDeg,
        float moveDirX, float moveDirZ, Q4 flipZ, bool hasPilotPos,
        out V3 upperPos, out Q4 upperRot, out Q4 upperHeadRot,
        out V3 uLPos, out Q4 uLRot, out V3 uRPos, out Q4 uRRot,
        out V3 legPos, out Q4 legRot,
        out V3 legBotLPos, out Q4 legBotLRot, out V3 legBotRPos, out Q4 legBotRRot)
    {
        float effPhase = phase01 > 0.0001f ? phase01 : (float)((now * 2.2) % 1.0);
        float pRad = effPhase * (float)(Math.PI * 2.0);
        // Always rotated FLAT horizontal on both ground and flight
        float pitch = bodyPitchDeg > 70f ? Math.Clamp(bodyPitchDeg, 76f, 88f) : 84f;
        float upperY = hasPilotPos ? anchorPos.y : (surfY + 0.72f * rigSc);
        upperPos = new(anchorPos.x, upperY, anchorPos.z);
        upperRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(pitch, yawDeg, bodyRollDeg));
        upperHeadRot = RigMath.FromUnityEulerDeg(-Math.Min(76f, pitch * 0.90f), 0f, 0f);

        V3 bFwd = ForwardFromYaw(yawDeg);
        V3 bRight = new(bFwd.z, 0f, -bFwd.x);
        // Full sweeping vertical wing flap in WORLD space (~110-128 deg total arc)
        float flapMaxRad = wsSpd > 0.05f ? 1.12f : 0.95f;
        float flapAng = (float)Math.Sin(pRad) * flapMaxRad;
        float wingLen = 0.86f * rigSc;
        float wingOut = (float)Math.Cos(flapAng) * wingLen;
        float wingUp = (float)Math.Sin(flapAng) * wingLen;
        float wingFwd = (-0.06f - (float)Math.Cos(pRad) * 0.14f) * rigSc;

        V3 wL = new(upperPos.x - bRight.x * wingOut + bFwd.x * wingFwd, upperPos.y + wingUp, upperPos.z - bRight.z * wingOut + bFwd.z * wingFwd);
        V3 wR = new(upperPos.x + bRight.x * wingOut + bFwd.x * wingFwd, upperPos.y + wingUp, upperPos.z + bRight.z * wingOut + bFwd.z * wingFwd);
        uLPos = WorldToLocalHand(upperPos, upperRot, wL, rigSc, maxLen: 0.96f);
        uRPos = WorldToLocalHand(upperPos, upperRot, wR, rigSc, maxLen: 0.96f);
        float cosF = (float)Math.Cos(flapAng);
        float sinF = (float)Math.Sin(flapAng);
        V3 lFinger = NormVec(new V3(-bRight.x * cosF - bFwd.x * 0.25f, sinF, -bRight.z * cosF - bFwd.z * 0.25f), new V3(-bRight.x, 0f, -bRight.z));
        V3 rFinger = NormVec(new V3(bRight.x * cosF - bFwd.x * 0.25f, sinF, bRight.z * cosF - bFwd.z * 0.25f), new V3(bRight.x, 0f, bRight.z));
        V3 downPalm = new(0f, -1f, 0f);
        uLRot = ComputeFusedUpperHandRot(upperRot, bFwd, bRight, isLeft: true, lFinger, downPalm);
        uRRot = ComputeFusedUpperHandRot(upperRot, bFwd, bRight, isLeft: false, rFinger, downPalm);

        // Tightly welded trailing tail-legs (zero gap)
        float birdGap = Math.Clamp(topGap * 0.90f, 0.22f * rigSc, 0.34f * rigSc);
        V3 hipOff = RigMath.Rotate(upperRot, new V3(0f, -birdGap, 0f));
        legPos = new(upperPos.x + hipOff.x, upperPos.y + hipOff.y, upperPos.z + hipOff.z);
        legRot = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));
        float tailBob = -(float)Math.Sin(pRad) * 0.05f;
        legBotRPos = new(0.09f, 0.78f, -0.04f + tailBob);
        legBotLPos = new(-0.09f, 0.78f, -0.04f + tailBob);
        legBotRRot = ComputeFusedFootRot(legRot, bFwd, bRight, isLeftHandBone: false, 18f, pointAlongShin: true);
        legBotLRot = ComputeFusedFootRot(legRot, bFwd, bRight, isLeftHandBone: true, 18f, pointAlongShin: true);
    }

    // Mode 124: Legged Puppet (2 Bots) - upper + lower rig computed and
    // serialized from the exact same BotEngine tick loop = 0.00ms separation.

    private void UpdateLeggedPuppetPair(
        BotState s, List<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        if (active == null || active.Count == 0) return;

        V3 baseFwd = NormFlat(anchorFwd);
        V3 baseRight = new(baseFwd.z, 0f, -baseFwd.x);
        float baseYaw = YawDegFrom(baseFwd);
        bool isConcertEmote = s.emote >= 0 && IsConcertEmoteIndex(s.emote);
        bool isAnchoredEmote = s.emote >= 0 && (isConcertEmote || s.leggedEmotesAtSpawn);
        bool useConcertAnchor = isAnchoredEmote && s.hasConcertAnchor
            && float.IsFinite(s.concertAnchorPos.x)
            && float.IsFinite(s.concertAnchorPos.y)
            && float.IsFinite(s.concertAnchorPos.z);
        if (useConcertAnchor)
        {
            anchorPos = s.concertAnchorPos;
            baseFwd = float.IsFinite(s.concertAnchorYaw) ? ForwardFromYaw(s.concertAnchorYaw) : NormFlat(anchorFwd);
            baseRight = new(baseFwd.z, 0f, -baseFwd.x);
            baseYaw = YawDegFrom(baseFwd);
            if (float.IsFinite(s.concertAnchorGroundY))
                surfaceY = s.concertAnchorGroundY;
        }
        float rigSc = EffectiveRigScale(s);
        float topGap = Math.Clamp(s.legTorsoGap > 0.05f ? s.legTorsoGap : 0.34f, 0.24f, 0.52f) * rigSc;
        float kneeBend = Math.Clamp(s.legKneeBend, 0.00f, 0.16f);
        float fwdBias = 0f;
        Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
        Q4 legHeadRot = (float.IsFinite(s.legHeadRotX) && float.IsFinite(s.legHeadRotY) && float.IsFinite(s.legHeadRotZ))
            ? RigMath.FromUnityEulerDeg(s.legHeadRotX, s.legHeadRotY, s.legHeadRotZ)
            : HiddenInsideBodyHeadRot;

        int ws = s.walkSimState;
        float phaseRad = s.walkSimPhase * (float)(Math.PI * 2.0);
        float wsSin = (float)Math.Sin(phaseRad);
        float wsCos = (float)Math.Cos(phaseRad);
        float wsSpd = Math.Clamp(s.walkSimSpeed, 0f, 1.5f);
        float dirRev = s.walkSimDirZ < -0.15f ? -1f : 1f;

        int pairCount = active.Count / 2;
        for (int p = 0; p < pairCount; p++)
        {
            int upperSlot = active[p * 2].Slot;
            int lowerSlot = active[p * 2 + 1].Slot;

            bool isRidePair = !useConcertAnchor && s.nemesisPuppetRide && p == 0;
            bool isPuppetWsPair = !useConcertAnchor && s.puppetWalkSim && p == 0;
            bool isPilotPair = isRidePair || isPuppetWsPair;
            bool useSpiderSurfPair = !useConcertAnchor && s.walkSimState == 14 && s.hasSpiderSurface && isPilotPair;
            float latOff = useConcertAnchor
                ? (p == 0 ? 0f : ((p % 2 == 1 ? 1f : -1f) * ((p + 1) / 2) * 1.65f))
                : (isPilotPair ? 0f : ((s.nemesisPuppetRide || s.puppetWalkSim) ? (1.45f + (p - 1) * 1.15f) : (1.45f + p * 1.15f)));
            float fwdOff = useConcertAnchor ? 0f : (isPilotPair ? 0f : 0.45f);
            float rideLeadX = 0f, rideLeadY = 0f, rideLeadZ = 0f;
            if (isRidePair && s.hasLiveVel && !useSpiderSurfPair)
            {
                bool fbtOrVrRide = s.hasFbtLegs || ws == 0;
                rideLeadX = Math.Clamp(s.liveVelX * (fbtOrVrRide ? 0.055f : 0.08f), -0.35f * rigSc, 0.35f * rigSc);
                rideLeadY = fbtOrVrRide ? 0f : Math.Clamp(s.liveVelY * 0.06f, -0.15f * rigSc, 0.15f * rigSc);
                rideLeadZ = Math.Clamp(s.liveVelZ * (fbtOrVrRide ? 0.055f : 0.08f), -0.35f * rigSc, 0.35f * rigSc);
            }
            float px = anchorPos.x + baseRight.x * latOff + baseFwd.x * fwdOff + rideLeadX;
            float pz = anchorPos.z + baseRight.z * latOff + baseFwd.z * fwdOff + rideLeadZ;
            float fallbackSurfY = s.hasLiveGroundY && float.IsFinite(s.liveGroundY) ? s.liveGroundY : surfaceY;
            float surfY = useConcertAnchor
                ? (float.IsFinite(s.concertAnchorGroundY) ? s.concertAnchorGroundY : surfaceY)
                : ((isPilotPair && s.hasLiveGroundY) ? s.liveGroundY : SampleSlotSurfaceY(s, lowerSlot, fallbackSurfY));

            V3 slideFwd = (ws == 6 && s.walkSimSlideDir.x * s.walkSimSlideDir.x + s.walkSimSlideDir.z * s.walkSimSlideDir.z > 0.01f)
                ? NormFlat(s.walkSimSlideDir)
                : baseFwd;
            V3 slideRight = new(slideFwd.z, 0f, -slideFwd.x);
            float pairYaw = useConcertAnchor ? baseYaw : (ws == 6 ? YawDegFrom(slideFwd) : baseYaw);

            float upperHeight = useConcertAnchor
                ? (1.18f + (topGap / rigSc - 0.34f))
                : ws switch
                {
                    14 => 0.54f, // Spider Mode (suspended chest height matching reference)
                    12 => 0.13f, // LieDown
                    11 => (0.44f + (topGap / rigSc - 0.34f)), // Sit
                    6 => (0.38f + (topGap / rigSc - 0.34f) * 0.58f),  // Slide
                    4 or 5 => (0.86f + (topGap / rigSc - 0.34f)), // Crouch
                    _ => (1.18f + (topGap / rigSc - 0.34f) - kneeBend * 0.6f)
                };
            V3 upperPos = (!useConcertAnchor && isPilotPair)
                ? new V3(px, anchorPos.y + rideLeadY, pz)
                : new V3(px, surfY + upperHeight * rigSc, pz);
            float upperPitch = useConcertAnchor
                ? 0f
                : ws switch
                {
                    14 => (s.walkSimPitchDeg > 5f ? Math.Min(s.walkSimPitchDeg, 78f) : 76f),
                    12 => (s.walkSimPitchDeg < -5f ? s.walkSimPitchDeg : -86f),
                    11 => -4f,
                    6 => (s.walkSimPitchDeg < -0.5f ? Math.Clamp(s.walkSimPitchDeg, -55f, 0f) : -55f),
                    3 or 4 or 5 or 9 => 6f,
                    2 => 1f,
                    7 => -6f,
                    8 or 10 => 4f,
                    _ => 0f
                };
            float spLegYaw = pairYaw;
            float spAmp = 0f;
            float upperRoll = 0f;
            if (ws == 14)
            {
                // Weld upper & lower torsos 1:1 at all times — delay lives strictly in the 4 individual limbs!
                spLegYaw = pairYaw;
                spAmp = Math.Clamp(wsSpd > 0.05f ? Math.Clamp(wsSpd * 1.15f, 0.35f, 1.25f) : 0f, 0f, 1.25f);
                upperRoll = (float)Math.Sin(phaseRad) * 5.5f * Math.Clamp(spAmp, 0f, 1f);
            }
            else if (ws == 13)
            {
                upperPitch = s.walkSimPitchDeg + s.walkSimFlipPitch;
                upperRoll = s.walkSimFlipRoll;
            }
            Q4 upperRot = useSpiderSurfPair
                ? RigMath.Normalize(s.spiderUpperRot)
                : RigMath.Normalize(RigMath.FromUnityEulerDeg(upperPitch, pairYaw, upperRoll));

            float spTransPitch = useSpiderSurfPair ? Math.Clamp(s.walkSimPitchDeg, 0f, 78f) : upperPitch;
            float spTrans = useSpiderSurfPair ? Math.Clamp(spTransPitch / 76f, 0f, 1f) : 1f;
            Q4 upperHeadRot = ws == 14
                ? RigMath.FromUnityEulerDeg(-Math.Min(68f, spTransPitch * 0.90f), 0f, 0f)
                : s.walkSimHeadGesture switch
                {
                    1 => RigMath.FromUnityEulerDeg((float)Math.Sin(now * 9.5) * 20f, 0f, 0f),
                    2 => RigMath.FromUnityEulerDeg(0f, (float)Math.Sin(now * 11.0) * 26f, 0f),
                    _ => RigMath.Identity
                };

            // Default upper-body arms & palm orientations: clear gap outside thighs with subtle natural bend
            V3 uLPos = new(-0.38f, -0.70f, 0.11f);
            V3 uRPos = new(0.38f, -0.70f, 0.11f);
            V3 uLFinger = new(baseFwd.x * 0.34f, -0.94f, baseFwd.z * 0.34f);
            V3 uRFinger = new(baseFwd.x * 0.34f, -0.94f, baseFwd.z * 0.34f);
            V3 uLPalm = baseRight;
            V3 uRPalm = new(-baseRight.x, 0f, -baseRight.z);

            if (ws == 2 || ws == 3)
            {
                float latB = Math.Clamp((Math.Abs(s.walkSimDirX) - 0.15f) / 0.70f, 0f, 1f);
                float swAmp = Math.Clamp(wsSpd * 1.25f, 0.10f, 1.30f) * dirRev * (1f - latB * 0.75f);
                float armRad = ws == 3 ? 0.66f : 0.69f;
                float sw = (float)Math.Cos(phaseRad) * (ws == 3 ? 0.30f : 0.24f) * swAmp;
                float latLift = Math.Abs((float)Math.Sin(phaseRad)) * (ws == 3 ? 0.025f : 0.02f) * latB;
                float armX = 0.38f + 0.05f * latB;
                float armY = -(float)Math.Sqrt(Math.Max(0.30f, armRad * armRad - sw * sw)) + latLift;
                float baseZ = ws == 3 ? 0.12f : 0.10f;
                uLPos = new(-armX, armY, baseZ + sw);
                uRPos = new(armX, armY, baseZ - sw);
                uLFinger = new(baseFwd.x * (0.28f + sw * 1.4f), -0.90f, baseFwd.z * (0.28f + sw * 1.4f));
                uRFinger = new(baseFwd.x * (0.28f - sw * 1.4f), -0.90f, baseFwd.z * (0.28f - sw * 1.4f));
            }
            else if (ws == 11)
            {
                uLPos = new(-0.22f, -0.44f, 0.18f);
                uRPos = new(0.22f, -0.44f, 0.18f);
                uLFinger = new(baseFwd.x * 0.72f, -0.69f, baseFwd.z * 0.72f);
                uRFinger = new(baseFwd.x * 0.72f, -0.69f, baseFwd.z * 0.72f);
                uLPalm = new(0f, -1f, 0f);
                uRPalm = new(0f, -1f, 0f);
            }
            else if (ws == 12)
            {
                uLPos = new(-0.26f, -0.12f, -0.10f);
                uRPos = new(0.26f, -0.12f, -0.10f);
            }
            else if (ws == 4 || ws == 5)
            {
                float cLat = ws == 5 ? Math.Clamp((Math.Abs(s.walkSimDirX) - 0.15f) / 0.70f, 0f, 1f) : 0f;
                float cSpd = ws == 5 ? Math.Clamp(wsSpd / 0.30f, 0.20f, 1.20f) : 0f;
                float waddle = ws == 5 ? wsSin * 0.08f * cSpd * dirRev * (1f - cLat * 0.75f) : 0f;
                uLPos = new(-0.24f, -0.34f, 0.16f + waddle);
                uRPos = new(0.24f, -0.34f, 0.16f - waddle);
                uLFinger = new(baseFwd.x * 0.85f, -0.52f, baseFwd.z * 0.85f);
                uRFinger = new(baseFwd.x * 0.85f, -0.52f, baseFwd.z * 0.85f);
            }
            else if (ws == 6)
            {
                bool leftLead = s.walkSimSlideLeftLead;
                if (leftLead)
                {
                    uLPos = new(-0.32f, -0.18f, 0.16f);
                    uRPos = new(0.32f, -0.18f, -0.32f);
                    uLFinger = new(slideFwd.x * 0.96f, -0.25f, slideFwd.z * 0.96f);
                    uRFinger = new(-slideFwd.x * 0.96f, -0.28f, -slideFwd.z * 0.96f);
                    uRPalm = new(0f, -1f, 0f);
                }
                else
                {
                    uLPos = new(-0.32f, -0.18f, -0.32f);
                    uRPos = new(0.32f, -0.18f, 0.16f);
                    uLFinger = new(-slideFwd.x * 0.96f, -0.28f, -slideFwd.z * 0.96f);
                    uRFinger = new(slideFwd.x * 0.96f, -0.25f, slideFwd.z * 0.96f);
                    uLPalm = new(0f, -1f, 0f);
                }
            }
            else if (ws == 7)
            {
                uLPos = new(-0.28f, -0.30f, 0.18f);
                uRPos = new(0.28f, -0.30f, 0.18f);
                uLFinger = new(baseFwd.x * 0.95f, 0.25f, baseFwd.z * 0.95f);
                uRFinger = new(baseFwd.x * 0.95f, 0.25f, baseFwd.z * 0.95f);
            }
            else if (ws == 8)
            {
                uLPos = new(-0.30f, -0.34f, 0.12f);
                uRPos = new(0.30f, -0.34f, 0.12f);
                uLFinger = new(baseFwd.x * 0.95f, -0.20f, baseFwd.z * 0.95f);
                uRFinger = new(baseFwd.x * 0.95f, -0.20f, baseFwd.z * 0.95f);
            }
            else if (ws == 9)
            {
                uLPos = new(-0.26f, -0.42f, 0.14f);
                uRPos = new(0.26f, -0.42f, 0.14f);
                uLPalm = new(0f, -1f, 0f);
                uRPalm = new(0f, -1f, 0f);
            }
            else if (ws == 10)
            {
                uLPos = new(-0.28f, -0.38f, 0.08f);
                uRPos = new(0.28f, -0.38f, 0.08f);
            }

            // Apply live WalkSim gestures on upper bot with rotated palms
            switch (s.walkSimGesture)
            {
                case 1: // Wave (open palm forward)
                    float wSin = (float)Math.Sin(now * 9.5);
                    uLPos = new(-0.34f + wSin * 0.18f, 0.34f, 0.14f);
                    uLFinger = new(baseRight.x * (wSin * 0.38f), 1f, baseRight.z * (wSin * 0.38f));
                    uLPalm = baseFwd;
                    break;
                case 2: // Point
                    uLPos = new(-0.14f, -0.06f, 0.56f);
                    uLFinger = baseFwd;
                    uLPalm = new(baseRight.x * 0.76f, -0.65f, baseRight.z * 0.76f);
                    break;
                case 3: // Salute (flat knife hand at brow)
                    uLPos = new(-0.12f, 0.14f, 0.20f);
                    uLFinger = new(baseRight.x * 0.82f + baseFwd.x * 0.38f, 0.42f, baseRight.z * 0.82f + baseFwd.z * 0.38f);
                    uLPalm = new(baseFwd.x * 0.52f, -0.85f, baseFwd.z * 0.52f);
                    break;
                case 4: // Clap (palms flat facing each other!)
                    float gap = 0.025f + 0.145f * (0.5f - 0.5f * (float)Math.Cos(now * 11.0));
                    uLPos = new(-gap, -0.24f, 0.34f);
                    uRPos = new(gap, -0.24f, 0.34f);
                    uLFinger = new(baseFwd.x * 0.45f, 0.89f, baseFwd.z * 0.45f);
                    uRFinger = new(baseFwd.x * 0.45f, 0.89f, baseFwd.z * 0.45f);
                    uLPalm = baseRight;
                    uRPalm = new(-baseRight.x, 0f, -baseRight.z);
                    break;
                case 5: // HandsUp (palms forward)
                    uLPos = new(-0.34f, 0.34f, 0.10f);
                    uRPos = new(0.34f, 0.34f, 0.10f);
                    uLFinger = new(baseFwd.x * 0.38f, 0.92f, baseFwd.z * 0.38f);
                    uRFinger = new(baseFwd.x * 0.38f, 0.92f, baseFwd.z * 0.38f);
                    uLPalm = baseFwd;
                    uRPalm = baseFwd;
                    break;
            }

            Q4 uLRot = ComputeFusedUpperHandRot(upperRot, baseFwd, baseRight, isLeft: true, uLFinger, uLPalm);
            Q4 uRRot = ComputeFusedUpperHandRot(upperRot, baseFwd, baseRight, isLeft: false, uRFinger, uRPalm);
            bool useSpiderLockerFlat = !useConcertAnchor && ws == 14 && !useSpiderSurfPair && p == 0;
            V3 flatSpFL = default, flatSpFR = default, flatSpBL = default, flatSpBR = default;
            if (useSpiderLockerFlat)
            {
                float spLegGapPre = topGap;
                V3 hipOffPre = RigMath.Rotate(upperRot, new V3(0f, -spLegGapPre, fwdBias));
                V3 legAnchorPre = new(upperPos.x + hipOffPre.x, Math.Max(surfY + 0.36f * rigSc, upperPos.y + hipOffPre.y), upperPos.z + hipOffPre.z);
                UpdateSpiderFootLockerFlat(upperPos, legAnchorPre, pairYaw, spLegYaw, surfY, rigSc, dt,
                    out flatSpFL, out flatSpFR, out flatSpBL, out flatSpBR);
            }
            if (!useConcertAnchor && ws == 14 && s.walkSimGesture == 0)
            {
                if (useSpiderSurfPair)
                {
                    Q4 standULRot = uLRot;
                    Q4 standURRot = uRRot;
                    ApplySpiderSurfaceUpper(upperPos, upperRot, baseFwd, baseRight, s.spiderFL, s.spiderNormFL, s.spiderFR, s.spiderNormFR, rigSc,
                        out uLPos, out uLRot, out uRPos, out uRRot);
                    if (spTrans < 0.999f)
                    {
                        uLRot = RigMath.Normalize(RigMath.Slerp(standULRot, uLRot, spTrans));
                        uRRot = RigMath.Normalize(RigMath.Slerp(standURRot, uRRot, spTrans));
                    }
                }
                else if (useSpiderLockerFlat)
                    ApplySpiderSurfaceUpper(upperPos, upperRot, baseFwd, baseRight, flatSpFL, new V3(0f, 1f, 0f), flatSpFR, new V3(0f, 1f, 0f), rigSc,
                        out uLPos, out uLRot, out uRPos, out uRRot);
                else
                    ComputeSpiderUpperHands(upperPos, upperRot, baseFwd, baseRight, surfY, rigSc, s.walkSimPhase + spiderTurnStepPhase + p * 0.25f, spAmp,
                        out uLPos, out uLRot, out uRPos, out uRRot);
            }

            // Lower Rz(180°) leg rig welded tightly to upperPos
            float legGap = ws == 11 ? Math.Max(0.24f * rigSc, topGap - 0.02f * rigSc) : (ws == 6 ? (topGap + 0.02f * rigSc) : topGap);
            V3 hipOff = RigMath.Rotate(upperRot, new V3(0f, -legGap, fwdBias));
            V3 legPos = new(upperPos.x + hipOff.x, upperPos.y + hipOff.y, upperPos.z + hipOff.z);
            Q4 legRot = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));
            float standClearance = isPilotPair ? 0.09f : 0.06f;
            float standY = Math.Clamp((legPos.y - (surfY + standClearance * rigSc)) / rigSc - kneeBend, 0.34f, 0.82f);
            float restZ = 0.04f + kneeBend * 0.45f;

            V3 legBotRPos = new(0.115f, standY, 0.02f);
            V3 legBotLPos = new(-0.115f, standY, 0.02f);
            Q4 legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, 0f);
            Q4 legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, 0f);
            int upperHandPos = 0;

            bool emoteWelded = TryApplyWeldedPairEmote(
                s, baseYaw, surfY, rigSc, topGap, flipZ, legHeadRot, now, mirrorPair: false,
                ref mode124EmoteFbSeq, ref mode124EmoteFbIdx, ref mode124EmoteFbStart,
                ref upperPos, ref upperRot, ref upperHeadRot,
                ref uLPos, ref uLRot, ref uRPos, ref uRRot, ref upperHandPos,
                ref legPos, ref legRot,
                ref legBotLPos, ref legBotLRot, ref legBotRPos, ref legBotRRot);
            bool lpFbtKneeIk = false;
            V3 lpFbtLeftElbow = s.legIkLeftElbowDir;
            V3 lpFbtRightElbow = s.legIkRightElbowDir;
            bool useFbtPair = p == 0 && s.hasFbtLegs && ws is not (14 or 15 or 16 or 17) && !s.puppetWalkSim;
            if (!useConcertAnchor && ws is 15 or 16 or 17 && !emoteWelded)
            {
                V3 crAnchor = new(px, isPilotPair ? (anchorPos.y + rideLeadY) : surfY, pz);
                if (ws == 15)
                    ComputeSnakePose(crAnchor, pairYaw, surfY, rigSc, topGap, s.walkSimPhase, wsSpd, flipZ, hasPilotPos: isPilotPair,
                        out upperPos, out upperRot, out upperHeadRot, out uLPos, out uLRot, out uRPos, out uRRot,
                        out legPos, out legRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                else if (ws == 16)
                    ComputeDogPose(crAnchor, pairYaw, surfY, rigSc, topGap, s.walkSimPhase, wsSpd, now, flipZ, hasPilotPos: isPilotPair,
                        out upperPos, out upperRot, out upperHeadRot, out uLPos, out uLRot, out uRPos, out uRRot,
                        out legPos, out legRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                else
                    ComputeBirdPose(crAnchor, pairYaw, surfY, rigSc, topGap, s.walkSimPhase, wsSpd, now, s.walkSimPitchDeg, -s.walkSimDirX * 16f, s.walkSimDirX, s.walkSimDirZ, flipZ, hasPilotPos: isPilotPair,
                        out upperPos, out upperRot, out upperHeadRot, out uLPos, out uLRot, out uRPos, out uRRot,
                        out legPos, out legRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
            }
            else if (emoteWelded)
            {
                // Keep emoteWelded flag set on both upper and lower poses below
            }
            else if (useFbtPair)
            {
                if (s.poseValid)
                {
                    upperRot = s.hasLiveBodyRot ? RigMath.Normalize(s.liveBodyRot) : RigMath.Normalize(s.bodyRot);
                    upperHeadRot = RigMath.Normalize(s.headRot);
                    uLPos = s.lHandPos;
                    uLRot = RigMath.Normalize(s.lHandRot);
                    uRPos = s.rHandPos;
                    uRRot = RigMath.Normalize(s.rHandRot);
                }
                upperHandPos = ComputeLiveVrHandPosition(s);
                ApplyFullBodyLegs(
                    upperPos, upperRot, rigSc, legGap, fwdBias, flipZ, s, baseFwd, baseRight,
                    out legPos, out legRot,
                    out legBotLPos, out legBotLRot,
                    out legBotRPos, out legBotRRot,
                    out lpFbtKneeIk, out lpFbtLeftElbow, out lpFbtRightElbow,
                    surfY, s.hasLiveGroundY || !s.autoFloorY);

                // Smoothly stride legs while cruising with the VRChat joystick if real FBT feet are standing still on the floor
                if (ws == 0 && isRidePair)
                {
                    float effDt = Math.Clamp(dt, 0.004f, 0.1f);
                    V3 rideFwd = NormFlat(RigMath.Rotate(upperRot, new V3(0f, 0f, 1f)));
                    V3 rideRight = new(rideFwd.z, 0f, -rideFwd.x);
                    float curRideYaw = YawDegFrom(rideFwd);
                    V3 rawVel = default;
                    if (s.hasLiveVel && (s.liveVelX * s.liveVelX + s.liveVelZ * s.liveVelZ) > 0.0025f)
                    {
                        rawVel = new V3(s.liveVelX, 0f, s.liveVelZ);
                    }
                    else if (mode124RideInit)
                    {
                        float dx = upperPos.x - mode124RidePrevPos.x;
                        float dz = upperPos.z - mode124RidePrevPos.z;
                        if (dx * dx + dz * dz < 9.0f) rawVel = new V3(dx / effDt, 0f, dz / effDt);
                    }
                    float vBlend = 1f - (float)Math.Exp(-18.0 * effDt);
                    mode124RideVel = new V3(mode124RideVel.x + (rawVel.x - mode124RideVel.x) * vBlend, 0f, mode124RideVel.z + (rawVel.z - mode124RideVel.z) * vBlend);
                    float yawRate = mode124RideInit ? Math.Abs(DeltaAngleDeg(mode124RidePrevYaw, curRideYaw)) / effDt : 0f;
                    mode124RidePrevPos = upperPos;
                    mode124RidePrevYaw = curRideYaw;
                    mode124RideInit = true;
                    float horizSpd = (float)Math.Sqrt(mode124RideVel.x * mode124RideVel.x + mode124RideVel.z * mode124RideVel.z);
                    float targetAmp = 0f;
                    if (horizSpd > 0.14f)
                    {
                        mode124RideStepPhase += effDt * Math.Clamp(horizSpd * 0.45f, 0.70f, 2.35f);
                        targetAmp = Math.Clamp(horizSpd / 2.2f, 0.25f, 1.0f);
                    }
                    else if (yawRate > 25f)
                    {
                        mode124RideStepPhase += effDt * Math.Clamp(yawRate / 120f, 0.65f, 1.75f);
                        targetAmp = Math.Clamp(yawRate / 140f, 0.25f, 0.55f);
                    }
                    mode124RideAmp += (targetAmp - mode124RideAmp) * (1f - (float)Math.Exp(-12.0 * effDt));

                    float fdx = s.fbtLFootPos.x - s.fbtRFootPos.x;
                    float fdz = s.fbtLFootPos.z - s.fbtRFootPos.z;
                    float footSepXZ = (float)Math.Sqrt(fdx * fdx + fdz * fdz);
                    bool feetFlatStill = Math.Abs(s.fbtLFootPos.y - s.fbtRFootPos.y) < 0.05f * rigSc
                        && footSepXZ < 0.36f * rigSc;
                    if (mode124RideAmp > 0.04f && s.hasLiveVel && horizSpd > 0.45f && feetFlatStill)
                    {
                        float rideBaseY = Math.Clamp((legPos.y - (surfY + 0.09f * rigSc)) / rigSc - kneeBend, 0.34f, 0.80f);
                        float dX = (mode124RideVel.x * rideRight.x + mode124RideVel.z * rideRight.z) / horizSpd;
                        float dZ = (mode124RideVel.x * rideFwd.x + mode124RideVel.z * rideFwd.z) / horizSpd;
                        bool sprinting = horizSpd > 5.0f * rigSc;
                        float sf = sprinting ? 0.30f : 0.25f, sb = sprinting ? 0.26f : 0.22f, la = sprinting ? 0.22f : 0.16f;
                        float minY = Math.Max(0.24f, rideBaseY - la);
                        EvaluateClassicWalkLeg(mode124RideStepPhase, dX, dZ, mode124RideAmp, sf, sb, la, rideBaseY, minY, true, out float lx, out float ly, out float lz, out float lp);
                        EvaluateClassicWalkLeg(mode124RideStepPhase + 0.5f, dX, dZ, mode124RideAmp, sf, sb, la, rideBaseY, minY, false, out float rx, out float ry, out float rz, out float rp);
                        legBotRPos = new(
                            legBotRPos.x + (lx - legBotRPos.x) * mode124RideAmp,
                            legBotRPos.y + (ly - legBotRPos.y) * mode124RideAmp,
                            legBotRPos.z + (lz - legBotRPos.z) * mode124RideAmp);
                        legBotLPos = new(
                            legBotLPos.x + (rx - legBotLPos.x) * mode124RideAmp,
                            legBotLPos.y + (ry - legBotLPos.y) * mode124RideAmp,
                            legBotLPos.z + (rz - legBotLPos.z) * mode124RideAmp);
                        Q4 wRRot = ComputeFusedFootRot(legRot, rideFwd, rideRight, isLeftHandBone: false, lp * mode124RideAmp);
                        Q4 wLRot = ComputeFusedFootRot(legRot, rideFwd, rideRight, isLeftHandBone: true, rp * mode124RideAmp);
                        legBotRRot = RigMath.Normalize(RigMath.Slerp(legBotRRot, wRRot, mode124RideAmp));
                        legBotLRot = RigMath.Normalize(RigMath.Slerp(legBotLRot, wLRot, mode124RideAmp));
                    }
                }
            }
            else if (isRidePair && ws == 0 && s.poseValid)
            {
                upperRot = s.hasLiveBodyRot ? RigMath.Normalize(s.liveBodyRot) : RigMath.Normalize(s.bodyRot);
                upperHeadRot = RigMath.Normalize(s.headRot);
                uLPos = s.lHandPos;
                uLRot = RigMath.Normalize(s.lHandRot);
                uRPos = s.rHandPos;
                uRRot = RigMath.Normalize(s.rHandRot);
                upperHandPos = ComputeLiveVrHandPosition(s);
                Q4 hipOffRot = RigMath.Mul(upperRot, flipZ);
                V3 rideHipOff = RigMath.Rotate(upperRot, new V3(0f, -legGap, fwdBias));
                legPos = new V3(upperPos.x + rideHipOff.x, upperPos.y + rideHipOff.y, upperPos.z + rideHipOff.z);
                legRot = RigMath.Normalize(hipOffRot);

                float effDt = Math.Clamp(dt, 0.004f, 0.1f);
                V3 rideFwd = NormFlat(RigMath.Rotate(upperRot, new V3(0f, 0f, 1f)));
                V3 rideRight = new(rideFwd.z, 0f, -rideFwd.x);
                float curRideYaw = YawDegFrom(rideFwd);
                V3 rawVel = default;
                if (s.hasLiveVel && (s.liveVelX * s.liveVelX + s.liveVelZ * s.liveVelZ) > 0.0025f)
                {
                    rawVel = new V3(s.liveVelX, 0f, s.liveVelZ);
                }
                else if (mode124RideInit)
                {
                    float dx = upperPos.x - mode124RidePrevPos.x;
                    float dz = upperPos.z - mode124RidePrevPos.z;
                    if (dx * dx + dz * dz < 9.0f) rawVel = new V3(dx / effDt, 0f, dz / effDt);
                }
                float vBlend = 1f - (float)Math.Exp(-18.0 * effDt);
                mode124RideVel = new V3(mode124RideVel.x + (rawVel.x - mode124RideVel.x) * vBlend, 0f, mode124RideVel.z + (rawVel.z - mode124RideVel.z) * vBlend);
                float yawRate = mode124RideInit ? Math.Abs(DeltaAngleDeg(mode124RidePrevYaw, curRideYaw)) / effDt : 0f;
                mode124RidePrevPos = upperPos;
                mode124RidePrevYaw = curRideYaw;
                mode124RideInit = true;
                float horizSpd = (float)Math.Sqrt(mode124RideVel.x * mode124RideVel.x + mode124RideVel.z * mode124RideVel.z);
                float targetAmp = 0f;
                if (horizSpd > 0.14f)
                {
                    mode124RideStepPhase += effDt * Math.Clamp(horizSpd * 0.45f, 0.70f, 2.35f);
                    targetAmp = Math.Clamp(horizSpd / 2.2f, 0.25f, 1.0f);
                }
                else if (yawRate > 25f)
                {
                    mode124RideStepPhase += effDt * Math.Clamp(yawRate / 120f, 0.65f, 1.75f);
                    targetAmp = Math.Clamp(yawRate / 140f, 0.25f, 0.55f);
                }
                mode124RideAmp += (targetAmp - mode124RideAmp) * (1f - (float)Math.Exp(-12.0 * effDt));

                float rideBaseY = Math.Clamp((legPos.y - (surfY + 0.09f * rigSc)) / rigSc - kneeBend, 0.34f, 0.80f);
                if (mode124RideAmp > 0.015f)
                {
                    float dX = horizSpd > 0.14f ? (mode124RideVel.x * rideRight.x + mode124RideVel.z * rideRight.z) / horizSpd : 0f;
                    float dZ = horizSpd > 0.14f ? (mode124RideVel.x * rideFwd.x + mode124RideVel.z * rideFwd.z) / horizSpd : 1f;
                    bool sprinting = horizSpd > 5.0f * rigSc;
                    float sf = sprinting ? 0.30f : 0.25f, sb = sprinting ? 0.26f : 0.22f, la = sprinting ? 0.22f : 0.16f;
                    float minY = Math.Max(0.24f, rideBaseY - la);
                    EvaluateClassicWalkLeg(mode124RideStepPhase, dX, dZ, mode124RideAmp, sf, sb, la, rideBaseY, minY, true, out float lx, out float ly, out float lz, out float lp);
                    EvaluateClassicWalkLeg(mode124RideStepPhase + 0.5f, dX, dZ, mode124RideAmp, sf, sb, la, rideBaseY, minY, false, out float rx, out float ry, out float rz, out float rp);
                    legBotRPos = new(
                        0.115f + (lx - 0.115f) * mode124RideAmp,
                        rideBaseY + (ly - rideBaseY) * mode124RideAmp,
                        0.02f + (lz - 0.02f) * mode124RideAmp);
                    legBotLPos = new(
                        -0.115f + (rx - (-0.115f)) * mode124RideAmp,
                        rideBaseY + (ry - rideBaseY) * mode124RideAmp,
                        0.02f + (rz - 0.02f) * mode124RideAmp);
                    legBotRRot = ComputeFusedFootRot(legRot, rideFwd, rideRight, isLeftHandBone: false, lp * mode124RideAmp);
                    legBotLRot = ComputeFusedFootRot(legRot, rideFwd, rideRight, isLeftHandBone: true, rp * mode124RideAmp);
                }
                else
                {
                    legBotRPos = new(0.115f, rideBaseY, 0.02f);
                    legBotLPos = new(-0.115f, rideBaseY, 0.02f);
                    legBotRRot = ComputeFusedFootRot(legRot, rideFwd, rideRight, isLeftHandBone: false, 0f);
                    legBotLRot = ComputeFusedFootRot(legRot, rideFwd, rideRight, isLeftHandBone: true, 0f);
                }
            }
            else if (!useConcertAnchor && ws == 14) // Spider Mode (default I) — surface wall/ceiling IK or procedural foot-locking rear legs
            {
                if (useSpiderSurfPair)
                {
                    ApplySpiderSurfaceLower(upperPos, upperRot, s.spiderLowerRot, baseFwd, baseRight,
                        legGap, fwdBias, s.spiderBL, s.spiderNormBL, s.spiderBR, s.spiderNormBR, rigSc,
                        out legPos, out legRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                    if (spTrans < 0.999f)
                    {
                        Q4 stFootR = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, 0f);
                        Q4 stFootL = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, 0f);
                        legBotRRot = RigMath.Normalize(RigMath.Slerp(stFootR, legBotRRot, spTrans));
                        legBotLRot = RigMath.Normalize(RigMath.Slerp(stFootL, legBotLRot, spTrans));
                    }
                }
                else if (useSpiderLockerFlat)
                {
                    Q4 spLegRotFlat = RigMath.Normalize(RigMath.Mul(upperRot, flipZ));
                    ApplySpiderSurfaceLower(upperPos, upperRot, spLegRotFlat, baseFwd, baseRight,
                        legGap, fwdBias, flatSpBL, new V3(0f, 1f, 0f), flatSpBR, new V3(0f, 1f, 0f), rigSc,
                        out legPos, out legRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
                }
                else
                    ComputeSpiderLowerLimbs(upperPos, upperRot, spLegYaw, upperPitch, upperRoll, surfY, rigSc, legGap, fwdBias, s.walkSimPhase + spiderTurnStepPhase + p * 0.25f, spAmp, flipZ,
                        out legPos, out legRot, out legBotLPos, out legBotLRot, out legBotRPos, out legBotRRot);
            }
            else if (ws == 7) // JumpUp
            {
                legBotRPos = new(0.115f, 0.64f, 0.16f);
                legBotLPos = new(-0.115f, 0.76f, -0.10f);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, 12f);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, 16f);
            }
            else if (ws == 8) // JumpFall
            {
                legBotRPos = new(0.115f, 0.80f, 0.06f);
                legBotLPos = new(-0.115f, 0.80f, 0.06f);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, -8f);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, -8f);
            }
            else if (ws == 9) // Land
            {
                legBotRPos = new(0.14f, 0.66f, 0.06f);
                legBotLPos = new(-0.14f, 0.66f, 0.06f);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, -6f);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, -6f);
            }
            else if (ws == 10) // Fly
            {
                legBotRPos = new(0.115f, 0.82f, -0.12f);
                legBotLPos = new(-0.115f, 0.82f, -0.12f);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, 22f);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, 22f);
            }
            else if (ws == 11) // Sit
            {
                float minSitY = surfY + 0.10f * rigSc;
                if (legPos.y < minSitY)
                {
                    float lift = minSitY - legPos.y;
                    upperPos = new(upperPos.x, upperPos.y + lift, upperPos.z);
                    legPos = new(legPos.x, legPos.y + lift, legPos.z);
                }
                float sitFootY = Math.Clamp((legPos.y - (surfY + 0.04f * rigSc)) / rigSc + 0.04f, 0.08f, 0.16f);
                legBotRPos = new(0.12f, sitFootY, 0.80f);
                legBotLPos = new(-0.12f, sitFootY, 0.80f);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, -45f);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, -45f);
            }
            else if (ws == 12) // LieDown
            {
                float minLieY = surfY + 0.10f * rigSc;
                if (legPos.y < minLieY)
                {
                    float lift = minLieY - legPos.y;
                    upperPos = new(upperPos.x, upperPos.y + lift, upperPos.z);
                    legPos = new(legPos.x, legPos.y + lift, legPos.z);
                }
                legBotRPos = new(0.12f, 0.82f, 0.04f);
                legBotLPos = new(-0.12f, 0.82f, 0.04f);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, 0f, pointAlongShin: true);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, 0f, pointAlongShin: true);
            }
            else if (ws == 13) // Flip
            {
                legBotRPos = new(0.13f, 0.44f, 0.22f);
                legBotLPos = new(-0.13f, 0.44f, 0.22f);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, 0f);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, 0f);
            }
            else if (ws == 6) // Slide
            {
                float minSlideY = surfY + 0.16f * rigSc;
                if (legPos.y < minSlideY)
                {
                    float lift = minSlideY - legPos.y;
                    upperPos = new(upperPos.x, upperPos.y + lift, upperPos.z);
                    legPos = new(legPos.x, legPos.y + lift, legPos.z);
                }
                legBotRPos = s.walkSimSlideLeftLead ? new(0.12f, 0.78f, 0.39f) : new(0.13f, 0.75f, 0.37f);
                legBotLPos = s.walkSimSlideLeftLead ? new(-0.13f, 0.75f, 0.37f) : new(-0.12f, 0.78f, 0.39f);
                legBotRRot = ComputeFusedFootRot(legRot, slideFwd, slideRight, isLeftHandBone: false, 0f, pointAlongShin: true);
                legBotLRot = ComputeFusedFootRot(legRot, slideFwd, slideRight, isLeftHandBone: true, 0f, pointAlongShin: true);
            }
            else if (ws == 2 || ws == 3) // Walk / Sprint (speed-scaled, sideways strafe, reversed backup)
            {
                float baseY = Math.Clamp(standY, 0.76f, 0.84f);
                float sf = ws == 3 ? 0.30f : 0.26f;
                float sb = ws == 3 ? 0.28f : 0.24f;
                float la = ws == 3 ? 0.24f : 0.16f;
                float my = ws == 3 ? 0.48f : 0.56f;
                float gaitSpd = ws == 3 ? Math.Clamp(wsSpd, 0.35f, 1.35f) : Math.Clamp(wsSpd / 0.55f, 0.15f, 1.35f);
                EvaluateClassicWalkLeg(s.walkSimPhase, s.walkSimDirX, s.walkSimDirZ, gaitSpd, sf, sb, la, baseY, my, true, out float lx, out float ly, out float lz, out float lp);
                EvaluateClassicWalkLeg(s.walkSimPhase + 0.5f, s.walkSimDirX, s.walkSimDirZ, gaitSpd, sf, sb, la, baseY, my, false, out float rx, out float ry, out float rz, out float rp);
                legBotRPos = new(lx, ly, lz);
                legBotLPos = new(rx, ry, rz);
                legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, lp);
                legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, rp);
            }
            else if (ws == 4 || ws == 5) // Crouch
            {
                float cy = Math.Clamp((legPos.y - (surfY + 0.04f * rigSc)) / rigSc, 0.44f, 0.54f);
                if (ws == 5)
                {
                    float cwNormSpd = Math.Clamp(wsSpd / 0.30f, 0.20f, 1.20f);
                    EvaluateClassicWalkLeg(s.walkSimPhase, s.walkSimDirX, s.walkSimDirZ, cwNormSpd, 0.14f, 0.12f, 0.06f, cy, 0.34f, true, out float lx, out float ly, out float lz, out float lp);
                    EvaluateClassicWalkLeg(s.walkSimPhase + 0.5f, s.walkSimDirX, s.walkSimDirZ, cwNormSpd, 0.14f, 0.12f, 0.06f, cy, 0.34f, false, out float rx, out float ry, out float rz, out float rp);
                    legBotRPos = new(lx + 0.01f, ly, lz + 0.06f);
                    legBotLPos = new(rx - 0.01f, ry, rz + 0.06f);
                    legBotRRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: false, lp * 0.6f);
                    legBotLRot = ComputeFusedFootRot(legRot, baseFwd, baseRight, isLeftHandBone: true, rp * 0.6f);
                }
                else
                {
                    legBotRPos = new(0.145f, cy, 0.08f);
                    legBotLPos = new(-0.145f, cy, 0.08f);
                }
            }

            bool upperLockIk = !emoteWelded && !useFbtPair && !(isRidePair && ws == 0) && s.walkSimGesture == 0 && (ws is 0 or 1 or 2 or 3 or 14 or 15 or 16 or 17);
            float upperIkSign = (!emoteWelded && ws == 15) ? 1f : -1f;
            slotPoses[upperSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = upperPos,
                BodyRot = upperRot,
                HeadRot = upperHeadRot,
                LHandPos = uLPos,
                LHandRot = uLRot,
                RHandPos = uRPos,
                RHandRot = uRRot,
                HandPosition = upperHandPos,
                Yaw = baseYaw,
                IsLowerLimbRole = false,
                UseForwardKneeIK = upperLockIk && s.hasLegIkData,
                TargetBodyRot = s.legIkBodyInitRot,
                LeftElbowDir = new V3(s.legIkLeftElbowDir.x * upperIkSign, s.legIkLeftElbowDir.y * upperIkSign, s.legIkLeftElbowDir.z * upperIkSign),
                RightElbowDir = new V3(s.legIkRightElbowDir.x * upperIkSign, s.legIkRightElbowDir.y * upperIkSign, s.legIkRightElbowDir.z * upperIkSign),
                EmoteHandled = emoteWelded
            };

            bool lpSpiderArch = !useConcertAnchor && ws == 14 && !emoteWelded &&
                ((useSpiderSurfPair && (s.spiderSurfNormal.y < 0.70f || s.walkSimPitchDeg >= 26f)) ||
                 (!useSpiderSurfPair && !s.hasSpiderSurface));
            bool lpInvertIk = lpSpiderArch || (!useConcertAnchor && ws == 16 && !emoteWelded);
            float lpIkSign = lpInvertIk ? -1f : 1f;
            bool lpUseIk = lpFbtKneeIk || (!useConcertAnchor && s.hasLegIkData);
            V3 lpLeftElbow = lpFbtKneeIk
                ? lpFbtLeftElbow
                : new V3(s.legIkLeftElbowDir.x * lpIkSign, s.legIkLeftElbowDir.y * lpIkSign, s.legIkLeftElbowDir.z * lpIkSign);
            V3 lpRightElbow = lpFbtKneeIk
                ? lpFbtRightElbow
                : new V3(s.legIkRightElbowDir.x * lpIkSign, s.legIkRightElbowDir.y * lpIkSign, s.legIkRightElbowDir.z * lpIkSign);
            slotPoses[lowerSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = legPos,
                BodyRot = legRot,
                HeadRot = legHeadRot,
                LHandPos = legBotLPos,
                LHandRot = legBotLRot,
                RHandPos = legBotRPos,
                RHandRot = legBotRRot,
                HandPosition = 0,
                Yaw = lpSpiderArch ? spLegYaw : baseYaw,
                IsLowerLimbRole = true,
                UseForwardKneeIK = lpUseIk,
                TargetBodyRot = s.legIkBodyInitRot,
                LeftElbowDir = lpLeftElbow,
                RightElbowDir = lpRightElbow,
                EmoteHandled = emoteWelded
            };
        }

        // Odd leftover bot stands upright as a companion beside the pairs
        if (active.Count % 2 == 1)
        {
            int oddSlot = active[active.Count - 1].Slot;
            float latOff = useConcertAnchor
                ? (pairCount == 0 ? 0f : 1.65f * ((pairCount + 1) / 2))
                : (1.45f + pairCount * 1.15f);
            float fwdOff = useConcertAnchor ? 0f : 0.45f;
            float ox = anchorPos.x + baseRight.x * latOff + baseFwd.x * fwdOff;
            float oz = anchorPos.z + baseRight.z * latOff + baseFwd.z * fwdOff;
            float oddSurfY = (useConcertAnchor && float.IsFinite(s.concertAnchorGroundY))
                ? s.concertAnchorGroundY
                : SampleSlotSurfaceY(s, oddSlot, surfaceY);
            float oy = oddSurfY + StandingRigHeight * rigSc;
            if (isConcertEmote && s.emote >= 0 && FortniteEmoteLibrary.TryGetBakedClipAsync(s.emote, out var oddClip) && FortniteEmoteLibrary.IsTravisConcertClip(oddClip))
            {
                double oddT = ResolveFormationEmoteSampleTime(s.emoteSeq, s.emote, s.emoteSpeed, s.emoteFreeze, now, ref mode124EmoteFbSeq, ref mode124EmoteFbIdx, ref mode124EmoteFbStart);
                if (FortniteEmoteLibrary.EvaluateTravisVisibility(oddClip, oddT, out _))
                    oy = oddSurfY - FortniteEmoteLibrary.TravisUndergroundDepth * rigSc;
            }
            slotPoses[oddSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = new(ox, oy, oz),
                BodyRot = RigMath.FromYawDeg(baseYaw),
                HeadRot = RigMath.Identity,
                LHandPos = new(-0.34f, -0.78f, 0.04f),
                LHandRot = RigMath.Identity,
                RHandPos = new(0.34f, -0.78f, 0.04f),
                RHandRot = RigMath.Identity,
                HandPosition = 0,
                Yaw = baseYaw,
                IsLowerLimbRole = false
            };
        }
    }
}
