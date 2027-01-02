using System;
using System.Collections.Generic;

namespace BotEngine;

public sealed partial class BotFormationCoordinator
{
    private const float RagdollPairHipOffset = 0.54f;
    private const float RagdollGravity = 16.5f;
    private const float RagdollFloorPad = 0.24f;
    private const float MaxTrackedHandSpeed = 18.0f;

    private struct TrackedHandSample
    {
        public bool Valid;
        public V3 LeftPos;
        public V3 RightPos;
        public V3 LeftVel;
        public V3 RightVel;
        public bool LeftClosed;
        public bool RightClosed;
        public double Time;
    }

    private struct LiveHandInfo
    {
        public int ActorId;
        public bool IsLeft;
        public V3 Pos;
        public V3 Vel;
        public float Speed;
        public bool Closed;
    }

    private enum RagdollPhase
    {
        Standing = 0,
        Airborne = 1,
        Sprawled = 2,
        Recovering = 3
    }

    private struct RagdollPairState
    {
        public bool Init;
        public V3 Pos;
        public V3 Vel;
        public Q4 Rot;
        public V3 AngVel;
        public RagdollPhase Phase;
        public float Timer;
        public float Cooldown;
        public int Bounces;
        public float Yaw;
        public float FlailPhase;
    }

    private struct SingleFlingState
    {
        public bool Init;
        public V3 Pos;
        public V3 Vel;
        public Q4 Rot;
        public V3 AngVel;
        public RagdollPhase Phase;
        public float Timer;
        public float Cooldown;
        public int GrabActor;
        public bool GrabIsLeft;
        public V3 GrabOffset;
        public int Bounces;
        public float Yaw;
    }

    private struct ProjectileBotState
    {
        public bool Flying;
        public V3 Pos;
        public V3 Vel;
        public float Spin;
        public float FlightTime;
        public int Bounces;
        public Q4 Rot;
    }

    private readonly Dictionary<int, TrackedHandSample> trackedHands = new();
    private readonly List<LiveHandInfo> frameHands = new(24);
    private readonly Dictionary<int, RagdollPairState> ragdollPairs = new();
    private readonly Dictionary<int, SingleFlingState> flingBots = new();
    private readonly Dictionary<int, ProjectileBotState> weaponProjectiles = new();
    private RagdollPairState puppetRagdoll;
    private float weaponSpinAngle;
    private float weaponRecoil;
    private double weaponNextFireAt;
    private int weaponNextSlotCursor;
    private float beatdownCycle;
    private int beatdownHitSeq;
    private float orbitWavePhase;
    private float eagleOrbitAngle;
    private float eagleFlapPhase;
    private float mechStepPhase;
    private float mechSmoothSpeed;
    private V3 mechPrevPos;
    private bool mechInit;

    private void ResetCombatRagdollState()
    {
        trackedHands.Clear();
        frameHands.Clear();
        ragdollPairs.Clear();
        flingBots.Clear();
        weaponProjectiles.Clear();
        puppetRagdoll = default;
        weaponSpinAngle = 0f;
        weaponRecoil = 0f;
        weaponNextFireAt = 0.0;
        weaponNextSlotCursor = 0;
        beatdownCycle = 0f;
        beatdownHitSeq = 0;
        orbitWavePhase = 0f;
        eagleOrbitAngle = 0f;
        eagleFlapPhase = 0f;
        mechStepPhase = 0f;
        mechSmoothSpeed = 0f;
        mechPrevPos = default;
        mechInit = false;
    }

    private static V3 SafeV3(V3 v, V3 fallback = default)
        => (float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z)) ? v : fallback;

    private static V3 SafeNorm(V3 v, V3 fallback)
    {
        float mSq = v.x * v.x + v.y * v.y + v.z * v.z;
        if (!float.IsFinite(mSq) || mSq < 1e-6f) return fallback;
        float inv = 1f / (float)Math.Sqrt(mSq);
        return new V3(v.x * inv, v.y * inv, v.z * inv);
    }

    private static float V3Len(V3 v) => (float)Math.Sqrt(Math.Max(0f, v.x * v.x + v.y * v.y + v.z * v.z));

    private static float V3Dist(V3 a, V3 b)
    {
        float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
        return (float)Math.Sqrt(Math.Max(0f, dx * dx + dy * dy + dz * dz));
    }

    private static V3 ClampLen(V3 v, float maxLen)
    {
        float mSq = v.x * v.x + v.y * v.y + v.z * v.z;
        if (!float.IsFinite(mSq) || mSq <= maxLen * maxLen) return SafeV3(v);
        float inv = maxLen / (float)Math.Sqrt(mSq);
        return new V3(v.x * inv, v.y * inv, v.z * inv);
    }

    private static Q4 IntegrateAngularVelocity(Q4 rot, V3 angVel, float dt)
    {
        float speed = V3Len(angVel);
        if (!float.IsFinite(speed) || speed < 1e-4f || dt <= 0f)
            return RigMath.Normalize(rot);
        V3 axis = new(angVel.x / speed, angVel.y / speed, angVel.z / speed);
        Q4 dq = RigMath.FromAxisAngle(axis, speed * dt);
        return RigMath.Normalize(RigMath.Mul(dq, rot));
    }

    private void SampleTrackedHands(BotState s, double now)
    {
        frameHands.Clear();

        void UpdateActorHand(int actorId, V3 lPos, V3 rPos, bool lClosed, bool rClosed)
        {
            lPos = SafeV3(lPos);
            rPos = SafeV3(rPos);
            V3 lVel = default;
            V3 rVel = default;
            if (trackedHands.TryGetValue(actorId, out var prev) && prev.Valid)
            {
                double dt = now - prev.Time;
                if (dt >= 0.002 && dt <= 0.45)
                {
                    float inv = 1f / (float)dt;
                    lVel = ClampLen(new V3((lPos.x - prev.LeftPos.x) * inv, (lPos.y - prev.LeftPos.y) * inv, (lPos.z - prev.LeftPos.z) * inv), MaxTrackedHandSpeed);
                    rVel = ClampLen(new V3((rPos.x - prev.RightPos.x) * inv, (rPos.y - prev.RightPos.y) * inv, (rPos.z - prev.RightPos.z) * inv), MaxTrackedHandSpeed);
                }
            }
            trackedHands[actorId] = new TrackedHandSample
            {
                Valid = true,
                LeftPos = lPos,
                RightPos = rPos,
                LeftVel = lVel,
                RightVel = rVel,
                LeftClosed = lClosed,
                RightClosed = rClosed,
                Time = now
            };
            frameHands.Add(new LiveHandInfo { ActorId = actorId, IsLeft = true, Pos = lPos, Vel = lVel, Speed = V3Len(lVel), Closed = lClosed });
            frameHands.Add(new LiveHandInfo { ActorId = actorId, IsLeft = false, Pos = rPos, Vel = rVel, Speed = V3Len(rVel), Closed = rClosed });
        }

        // Local menu player (actor = -1)
        if (s != null && s.poseValid)
        {
            Q4 bRot = RigMath.Normalize(s.bodyRot);
            V3 wL = new(
                s.bodyPos.x + RigMath.Rotate(bRot, s.lHandPos).x,
                s.bodyPos.y + RigMath.Rotate(bRot, s.lHandPos).y,
                s.bodyPos.z + RigMath.Rotate(bRot, s.lHandPos).z);
            V3 wR = new(
                s.bodyPos.x + RigMath.Rotate(bRot, s.rHandPos).x,
                s.bodyPos.y + RigMath.Rotate(bRot, s.rHandPos).y,
                s.bodyPos.z + RigMath.Rotate(bRot, s.rHandPos).z);
            UpdateActorHand(-1, wL, wR, lClosed: false, rClosed: false);
        }

        // Remote non-bot lobby players
        try
        {
            var others = LobbyTracker.GetAllNonBotLatestPoses(now, 3.0);
            for (int i = 0; i < others.Count; i++)
            {
                var p = others[i].Pose;
                if (!p.Valid) continue;
                Q4 bRot = RigMath.Normalize(p.BodyRot);
                V3 lOff = RigMath.Rotate(bRot, p.LHandPos);
                V3 rOff = RigMath.Rotate(bRot, p.RHandPos);
                V3 wL = new(p.BodyPos.x + lOff.x, p.BodyPos.y + lOff.y, p.BodyPos.z + lOff.z);
                V3 wR = new(p.BodyPos.x + rOff.x, p.BodyPos.y + rOff.y, p.BodyPos.z + rOff.z);
                bool lClosed = ((p.HandPosition / 1000) % 1000) >= 500;
                bool rClosed = (p.HandPosition % 1000) >= 500;
                UpdateActorHand(others[i].ActorNumber, wL, wR, lClosed, rClosed);
            }
        }
        catch { }
    }

    private bool TryDetectPunchHit(V3 bodyPos, float hitRadius, float minSpeed, out V3 punchVel, out V3 hitFromPos)
    {
        punchVel = default;
        hitFromPos = default;
        float bestSpeed = minSpeed;
        bool hit = false;
        for (int i = 0; i < frameHands.Count; i++)
        {
            var h = frameHands[i];
            if (h.Speed < bestSpeed) continue;
            if (V3Dist(h.Pos, bodyPos) <= hitRadius)
            {
                bestSpeed = h.Speed;
                punchVel = h.Vel;
                hitFromPos = h.Pos;
                hit = true;
            }
        }
        return hit;
    }

    private void ResolveTargetHandAim(BotState s, V3 anchorPos, V3 anchorFwd, double now, out V3 handPos, out V3 aimDir, out float handSpeed)
    {
        V3 safeFwd = SafeNorm(new V3(anchorFwd.x, 0f, anchorFwd.z), new V3(0f, 0f, 1f));
        handPos = new V3(anchorPos.x + safeFwd.x * 0.65f, anchorPos.y + 0.08f, anchorPos.z + safeFwd.z * 0.65f);
        aimDir = safeFwd;
        handSpeed = 0f;

        if (s != null && s.poseValid)
        {
            Q4 bRot = RigMath.Normalize(s.bodyRot);
            V3 rOff = RigMath.Rotate(bRot, s.rHandPos);
            handPos = new V3(s.bodyPos.x + rOff.x, s.bodyPos.y + rOff.y, s.bodyPos.z + rOff.z);
            Q4 wRRot = RigMath.Normalize(RigMath.Mul(bRot, s.rHandRot));
            aimDir = SafeNorm(RigMath.Rotate(wRRot, new V3(0f, 0f, 1f)), safeFwd);
            if (trackedHands.TryGetValue(-1, out var th) && th.Valid)
                handSpeed = V3Len(th.RightVel);
            return;
        }

        if (s != null && s.targetActor > 0 && LobbyTracker.TryResolveTarget(s.targetActor, null, false, now, 0f, out var tPose, out _))
        {
            Q4 bRot = RigMath.Normalize(tPose.BodyRot);
            V3 rOff = RigMath.Rotate(bRot, tPose.RHandPos);
            handPos = new V3(tPose.BodyPos.x + rOff.x, tPose.BodyPos.y + rOff.y, tPose.BodyPos.z + rOff.z);
            Q4 wRRot = RigMath.Normalize(RigMath.Mul(bRot, tPose.RHandRot));
            aimDir = SafeNorm(RigMath.Rotate(wRRot, new V3(0f, 0f, 1f)), safeFwd);
            if (trackedHands.TryGetValue(s.targetActor, out var th) && th.Valid)
                handSpeed = V3Len(th.RightVel);
        }
    }

    private void StepRagdollState(ref RagdollPairState r, float floorY, float rigSc, float dt, bool allowStandUp = true)
    {
        if (r.Cooldown > 0f) r.Cooldown = Math.Max(0f, r.Cooldown - dt);
        if (r.Phase == RagdollPhase.Airborne)
        {
            r.Timer += dt;
            r.FlailPhase += dt * 16f;
            r.Vel = new V3(r.Vel.x * Math.Max(0f, 1f - 0.18f * dt), r.Vel.y - RagdollGravity * dt, r.Vel.z * Math.Max(0f, 1f - 0.18f * dt));
            r.Pos = new V3(r.Pos.x + r.Vel.x * dt, r.Pos.y + r.Vel.y * dt, r.Pos.z + r.Vel.z * dt);
            r.Rot = IntegrateAngularVelocity(r.Rot, r.AngVel, dt);

            float groundY = floorY + RagdollFloorPad * rigSc;
            if (r.Pos.y <= groundY && r.Vel.y < 0f)
            {
                r.Pos = new V3(r.Pos.x, groundY, r.Pos.z);
                float impactSpeed = Math.Abs(r.Vel.y);
                if (impactSpeed > 2.4f && r.Bounces < 3)
                {
                    r.Vel = new V3(r.Vel.x * 0.58f, impactSpeed * 0.44f, r.Vel.z * 0.58f);
                    r.AngVel = new V3(r.AngVel.x * 0.65f, r.AngVel.y * 0.65f, r.AngVel.z * 0.65f);
                    r.Bounces++;
                }
                else
                {
                    r.Vel = new V3(r.Vel.x * 0.25f, 0f, r.Vel.z * 0.25f);
                    r.AngVel = default;
                    r.Phase = RagdollPhase.Sprawled;
                    r.Timer = 0f;
                }
            }
        }
        else if (r.Phase == RagdollPhase.Sprawled)
        {
            r.Timer += dt;
            r.Vel = new V3(r.Vel.x * Math.Max(0f, 1f - 5.5f * dt), 0f, r.Vel.z * Math.Max(0f, 1f - 5.5f * dt));
            r.Pos = new V3(r.Pos.x + r.Vel.x * dt, floorY + RagdollFloorPad * rigSc, r.Pos.z + r.Vel.z * dt);
            Q4 flatRot = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(r.Yaw), RigMath.FromUnityEulerDeg(88f, 0f, 12f)));
            r.Rot = RigMath.Slerp(r.Rot, flatRot, Math.Clamp(dt * 8f, 0f, 1f));
            if (allowStandUp && r.Timer >= 1.65f)
            {
                r.Phase = RagdollPhase.Recovering;
                r.Timer = 0f;
            }
        }
        else if (r.Phase == RagdollPhase.Recovering)
        {
            r.Timer += dt;
            float t = Math.Clamp(r.Timer / 0.45f, 0f, 1f);
            float standY = floorY + (StandingRigHeight + RagdollPairHipOffset) * rigSc;
            r.Pos = new V3(r.Pos.x, LerpFloat(r.Pos.y, standY, t * 0.35f + 0.12f), r.Pos.z);
            r.Rot = RigMath.Slerp(r.Rot, RigMath.FromYawDeg(r.Yaw), Math.Clamp(dt * 10f, 0f, 1f));
            if (r.Timer >= 0.45f)
            {
                r.Phase = RagdollPhase.Standing;
                r.Timer = 0f;
                r.Bounces = 0;
                r.Vel = default;
                r.AngVel = default;
            }
        }
    }

    private void EmitWeldedRagdollPair(
        int topSlot, int lowSlot,
        V3 topPos, Q4 topRot, float yawDeg, float flailPhase,
        bool airborneOrSprawled, bool lowerHasIdleStand, float rigSc)
    {
        topRot = RigMath.Normalize(topRot);
        V3 hipOffsetLocal = new(0f, -RagdollPairHipOffset * rigSc, 0f);
        V3 hipOffsetWorld = RigMath.Rotate(topRot, hipOffsetLocal);
        V3 legPos = new(topPos.x + hipOffsetWorld.x, topPos.y + hipOffsetWorld.y, topPos.z + hipOffsetWorld.z);

        V3 topL, topR, legL, legR;
        if (airborneOrSprawled)
        {
            float s1 = (float)Math.Sin(flailPhase);
            float c1 = (float)Math.Cos(flailPhase * 0.85f);
            topL = new(-0.56f * rigSc, 0.28f * rigSc + 0.22f * s1 * rigSc, 0.14f * c1 * rigSc);
            topR = new(0.56f * rigSc, 0.24f * rigSc - 0.22f * s1 * rigSc, -0.16f * c1 * rigSc);
            legL = new(-0.36f * rigSc, -0.58f * rigSc + 0.20f * c1 * rigSc, 0.22f * s1 * rigSc);
            legR = new(0.36f * rigSc, -0.56f * rigSc - 0.20f * c1 * rigSc, -0.22f * s1 * rigSc);
        }
        else if (lowerHasIdleStand)
        {
            topL = new(-0.38f * rigSc, -0.60f * rigSc, 0.10f * rigSc);
            topR = new(0.38f * rigSc, -0.60f * rigSc, 0.10f * rigSc);
            legL = new(-0.20f * rigSc, -0.58f * rigSc, 0.02f * rigSc);
            legR = new(0.20f * rigSc, -0.58f * rigSc, 0.02f * rigSc);
        }
        else
        {
            topL = new(-0.34f * rigSc, -0.45f * rigSc, 0.12f * rigSc);
            topR = new(0.34f * rigSc, -0.45f * rigSc, 0.12f * rigSc);
            legL = new(-0.20f * rigSc, -0.58f * rigSc, 0.02f * rigSc);
            legR = new(0.20f * rigSc, -0.58f * rigSc, 0.02f * rigSc);
        }

        slotPoses[topSlot] = new BotFormationPose
        {
            Valid = true,
            Pos = SafeV3(topPos),
            BodyRot = topRot,
            HeadRot = airborneOrSprawled ? RigMath.FromUnityEulerDeg((float)Math.Sin(flailPhase * 0.7f) * 28f, (float)Math.Cos(flailPhase * 0.5f) * 24f, 0f) : RigMath.Identity,
            LHandPos = topL,
            LHandRot = RigMath.Identity,
            RHandPos = topR,
            RHandRot = RigMath.Identity,
            Yaw = yawDeg,
            IsLowerLimbRole = false
        };

        slotPoses[lowSlot] = new BotFormationPose
        {
            Valid = true,
            Pos = SafeV3(legPos),
            BodyRot = topRot,
            HeadRot = HiddenInsideBodyHeadRot,
            LHandPos = legL,
            LHandRot = RigMath.Identity,
            RHandPos = legR,
            RHandRot = RigMath.Identity,
            Yaw = yawDeg,
            IsLowerLimbRole = true
        };
    }

    // Optional punch-ragdoll overlay for Mode 124 (Legged Puppet Pair) when s.leggedPunchable is true
    private void ApplyOptionalPuppetPunchRagdoll(BotState s, IReadOnlyList<Bot> active, float surfaceY, float rigSc, double now, float dt)
    {
        if (s == null || !s.leggedPunchable || active.Count < 2)
        {
            puppetRagdoll.Phase = RagdollPhase.Standing;
            return;
        }
        SampleTrackedHands(s, now);
        int topSlot = active[0].Slot;
        int lowSlot = active[1].Slot;
        if (!slotPoses.TryGetValue(topSlot, out var tp) || !tp.Valid) return;

        float floorY = SampleSlotSurfaceY(s, lowSlot, surfaceY);
        if (puppetRagdoll.Phase == RagdollPhase.Standing)
        {
            puppetRagdoll.Pos = tp.Pos;
            puppetRagdoll.Rot = tp.BodyRot;
            puppetRagdoll.Yaw = tp.Yaw;
            if (puppetRagdoll.Cooldown > 0f)
                puppetRagdoll.Cooldown = Math.Max(0f, puppetRagdoll.Cooldown - dt);
            else if (TryDetectPunchHit(tp.Pos, 0.95f * rigSc, 2.8f, out var pVel, out var hitPos))
            {
                V3 dir = SafeNorm(new V3(tp.Pos.x - hitPos.x + pVel.x * 0.4f, 0f, tp.Pos.z - hitPos.z + pVel.z * 0.4f), new V3(0f, 0f, 1f));
                float power = Math.Clamp(V3Len(pVel) * 1.45f, 6.5f, 17f);
                puppetRagdoll.Vel = new V3(dir.x * power, Math.Clamp(5.5f + power * 0.42f, 6.0f, 13.5f), dir.z * power);
                puppetRagdoll.AngVel = new V3((dir.z) * 10f, 6.5f, (-dir.x) * 10f);
                puppetRagdoll.Phase = RagdollPhase.Airborne;
                puppetRagdoll.Timer = 0f;
                puppetRagdoll.Bounces = 0;
                puppetRagdoll.Cooldown = 0.55f;
            }
            return;
        }

        StepRagdollState(ref puppetRagdoll, floorY, rigSc, dt, allowStandUp: true);
        if (puppetRagdoll.Phase != RagdollPhase.Standing)
            EmitWeldedRagdollPair(topSlot, lowSlot, puppetRagdoll.Pos, puppetRagdoll.Rot, puppetRagdoll.Yaw, puppetRagdoll.FlailPhase, airborneOrSprawled: true, lowerHasIdleStand: false, rigSc);
    }

    // Mode 125: Legged Punchable Ragdoll (2-Bot Pairs)
    private void UpdateLeggedPunchableRagdoll(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        SampleTrackedHands(s, now);
        float rigSc = EffectiveRigScale(s);
        V3 fwd = SafeNorm(new V3(anchorFwd.x, 0f, anchorFwd.z), new V3(0f, 0f, 1f));
        V3 right = new(fwd.z, 0f, -fwd.x);
        int pairCount = active.Count / 2;

        for (int p = 0; p < pairCount; p++)
        {
            int topSlot = active[p * 2].Slot;
            int lowSlot = active[p * 2 + 1].Slot;
            float floorY = SampleSlotSurfaceY(s, lowSlot, surfaceY);
            float lateral = (p - (pairCount - 1) * 0.5f) * 1.45f * rigSc;
            V3 standTopPos = new(
                anchorPos.x + fwd.x * 1.65f * rigSc + right.x * lateral,
                floorY + (StandingRigHeight + RagdollPairHipOffset) * rigSc,
                anchorPos.z + fwd.z * 1.65f * rigSc + right.z * lateral);
            float faceYaw = YawDegFrom(new V3(anchorPos.x - standTopPos.x, 0f, anchorPos.z - standTopPos.z));

            if (!ragdollPairs.TryGetValue(p, out var r) || !r.Init)
            {
                r = new RagdollPairState
                {
                    Init = true,
                    Pos = standTopPos,
                    Rot = RigMath.FromYawDeg(faceYaw),
                    Yaw = faceYaw,
                    Phase = RagdollPhase.Standing
                };
            }

            if (r.Phase == RagdollPhase.Standing)
            {
                r.Pos = RigMath.Lerp(r.Pos, standTopPos, Math.Clamp(dt * 8f, 0f, 1f));
                r.Yaw = faceYaw;
                r.Rot = RigMath.Slerp(r.Rot, RigMath.FromYawDeg(faceYaw), Math.Clamp(dt * 8f, 0f, 1f));
                if (r.Cooldown > 0f) r.Cooldown = Math.Max(0f, r.Cooldown - dt);

                if (r.Cooldown <= 0f && TryDetectPunchHit(r.Pos, 0.95f * rigSc, 2.5f, out var pVel, out var hitPos))
                {
                    V3 dir = SafeNorm(new V3(r.Pos.x - hitPos.x + pVel.x * 0.5f, 0f, r.Pos.z - hitPos.z + pVel.z * 0.5f), fwd);
                    float power = Math.Clamp(V3Len(pVel) * 1.5f, 6.8f, 18.0f);
                    r.Vel = new V3(dir.x * power, Math.Clamp(6.0f + power * 0.45f, 6.5f, 14.0f), dir.z * power);
                    r.AngVel = new V3(dir.z * 11f, 7.2f, -dir.x * 11f);
                    r.Phase = RagdollPhase.Airborne;
                    r.Timer = 0f;
                    r.Bounces = 0;
                    r.Cooldown = 0.50f;
                }
            }
            else
            {
                StepRagdollState(ref r, floorY, rigSc, dt, allowStandUp: true);
            }

            ragdollPairs[p] = r;
            EmitWeldedRagdollPair(topSlot, lowSlot, r.Pos, r.Rot, r.Yaw, r.FlailPhase, r.Phase != RagdollPhase.Standing, lowerHasIdleStand: true, rigSc);
        }

        if (active.Count % 2 == 1)
        {
            int oddSlot = active[active.Count - 1].Slot;
            float ox = anchorPos.x + right.x * (pairCount * 1.1f + 1.0f) * rigSc;
            float oz = anchorPos.z + right.z * (pairCount * 1.1f + 1.0f) * rigSc;
            float oy = SampleSlotSurfaceY(s, oddSlot, surfaceY) + StandingRigHeight * rigSc;
            slotPoses[oddSlot] = new BotFormationPose { Valid = true, Pos = new(ox, oy, oz), BodyRot = RigMath.FromYawDeg(YawDegFrom(fwd)), HeadRot = RigMath.Identity, LHandPos = new(-0.34f * rigSc, -0.58f * rigSc, 0.08f * rigSc), RHandPos = new(0.34f * rigSc, -0.58f * rigSc, 0.08f * rigSc), LHandRot = RigMath.Identity, RHandRot = RigMath.Identity, Yaw = YawDegFrom(fwd) };
        }
    }

    // Mode 126: Legged Punch Beatdown (2-Bot attacker winds up haymakers onto victim pair / target)
    private void UpdateLeggedPunchBeatdown(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        float rigSc = EffectiveRigScale(s);
        beatdownCycle += dt;
        const float cycleLen = 2.6f;
        float t = beatdownCycle % cycleLen;
        int curHit = (int)(beatdownCycle / cycleLen);

        V3 fwd = SafeNorm(new V3(anchorFwd.x, 0f, anchorFwd.z), new V3(0f, 0f, 1f));
        V3 right = new(fwd.z, 0f, -fwd.x);
        float yaw = YawDegFrom(fwd);
        float floorY = SampleSlotSurfaceY(s, active[0].Slot, surfaceY);

        V3 atkTop = new(
            anchorPos.x + fwd.x * 1.45f * rigSc - right.x * 0.42f * rigSc,
            floorY + (StandingRigHeight + RagdollPairHipOffset) * rigSc,
            anchorPos.z + fwd.z * 1.45f * rigSc - right.z * 0.42f * rigSc);

        // Wind-up -> haymaker smash -> follow-through
        float punchSwing;
        float torsoTwistDeg;
        if (t < 0.7f)
        {
            float p = t / 0.7f;
            punchSwing = -p; // draw right fist way back
            torsoTwistDeg = -34f * p;
        }
        else if (t < 0.92f)
        {
            float p = (t - 0.7f) / 0.22f;
            punchSwing = LerpFloat(-1f, 1.3f, p);
            torsoTwistDeg = LerpFloat(-34f, 42f, p);
        }
        else
        {
            float p = Math.Clamp((t - 0.92f) / 0.55f, 0f, 1f);
            punchSwing = LerpFloat(1.3f, 0f, p);
            torsoTwistDeg = LerpFloat(42f, 0f, p);
        }

        if (active.Count >= 2)
        {
            Q4 atkRot = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(yaw + torsoTwistDeg), RigMath.FromUnityEulerDeg(punchSwing > 0f ? 14f * punchSwing : -8f, 0f, 0f)));
            V3 hipOff = RigMath.Rotate(atkRot, new V3(0f, -RagdollPairHipOffset * rigSc, 0f));
            slotPoses[active[0].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = atkTop,
                BodyRot = atkRot,
                HeadRot = RigMath.FromUnityEulerDeg(8f, -torsoTwistDeg * 0.5f, 0f),
                LHandPos = new(-0.32f * rigSc, -0.05f * rigSc, 0.52f * rigSc), // grabbing collar/shoulder
                RHandPos = new((0.55f - 0.22f * Math.Max(0f, punchSwing)) * rigSc, (0.16f + 0.14f * Math.Max(0f, -punchSwing)) * rigSc, (0.12f + 0.62f * punchSwing) * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw + torsoTwistDeg,
                IsLowerLimbRole = false
            };
            slotPoses[active[1].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new(atkTop.x + hipOff.x, atkTop.y + hipOff.y, atkTop.z + hipOff.z),
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = HiddenInsideBodyHeadRot,
                LHandPos = new(-0.22f * rigSc, -0.58f * rigSc, 0.08f * rigSc),
                RHandPos = new(0.22f * rigSc, -0.58f * rigSc, -0.10f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = true
            };
        }

        // Rival/victim pair gets hunched over and knocked into a tumbling ragdoll on impact
        if (active.Count >= 4)
        {
            V3 vicHome = new(atkTop.x + fwd.x * 0.72f * rigSc + right.x * 0.18f * rigSc, atkTop.y - 0.08f * rigSc, atkTop.z + fwd.z * 0.72f * rigSc + right.z * 0.18f * rigSc);
            if (!ragdollPairs.TryGetValue(1, out var vr) || !vr.Init)
            {
                vr = new RagdollPairState { Init = true, Pos = vicHome, Rot = RigMath.FromYawDeg(yaw + 180f), Yaw = yaw + 180f, Phase = RagdollPhase.Standing };
            }

            if (t >= 0.85f && curHit != beatdownHitSeq)
            {
                beatdownHitSeq = curHit;
                vr.Phase = RagdollPhase.Airborne;
                vr.Pos = vicHome;
                vr.Vel = new V3(fwd.x * 7.8f + right.x * 2.2f, 5.2f, fwd.z * 7.8f + right.z * 2.2f);
                vr.AngVel = new V3(9.5f, 5.0f, -6.5f);
                vr.Timer = 0f;
                vr.Bounces = 0;
            }

            if (vr.Phase == RagdollPhase.Standing)
            {
                vr.Pos = RigMath.Lerp(vr.Pos, vicHome, Math.Clamp(dt * 10f, 0f, 1f));
                vr.Rot = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(yaw + 180f), RigMath.FromUnityEulerDeg(42f, 0f, 0f)));
            }
            else
            {
                StepRagdollState(ref vr, floorY, rigSc, dt, allowStandUp: true);
            }
            ragdollPairs[1] = vr;
            EmitWeldedRagdollPair(active[2].Slot, active[3].Slot, vr.Pos, vr.Rot, vr.Yaw, vr.FlailPhase, vr.Phase != RagdollPhase.Standing, lowerHasIdleStand: false, rigSc);
        }

        // Extra bots watch/circle as spectators
        for (int i = 4; i < active.Count; i++)
        {
            float ang = (i - 4) * 1.15f + (float)now * 0.45f;
            float sx = atkTop.x + (float)Math.Cos(ang) * 2.3f * rigSc;
            float sz = atkTop.z + (float)Math.Sin(ang) * 2.3f * rigSc;
            float sy = floorY + StandingRigHeight * rigSc;
            float sYaw = YawDegFrom(new V3(atkTop.x - sx, 0f, atkTop.z - sz));
            slotPoses[active[i].Slot] = new BotFormationPose { Valid = true, Pos = new(sx, sy, sz), BodyRot = RigMath.FromYawDeg(sYaw), HeadRot = RigMath.Identity, LHandPos = new(-0.32f * rigSc, 0.25f * rigSc, 0.15f * rigSc), RHandPos = new(0.32f * rigSc, 0.25f * rigSc, 0.15f * rigSc), LHandRot = RigMath.Identity, RHandRot = RigMath.Identity, Yaw = sYaw };
        }
    }

    // Shared projectile launcher for Bot Cannon (127), Bot Gatling Gun (128), and Monkey Gun (132)
    private void UpdateWeaponMode(
        BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY,
        double now, float dt, int barrelCount, float fireInterval, float projSpeed, float barrelSpinSpeed, float barrelRadius)
    {
        SampleTrackedHands(s, now);
        ResolveTargetHandAim(s, anchorPos, anchorFwd, now, out V3 handPos, out V3 aimDir, out float handSpeed);
        float rigSc = EffectiveRigScale(s);

        aimDir = SafeNorm(aimDir, new V3(0f, 0f, 1f));
        V3 worldUp = Math.Abs(aimDir.y) > 0.92f ? new V3(1f, 0f, 0f) : new V3(0f, 1f, 0f);
        V3 right = SafeNorm(new V3(worldUp.y * aimDir.z - worldUp.z * aimDir.y, worldUp.z * aimDir.x - worldUp.x * aimDir.z, worldUp.x * aimDir.y - worldUp.y * aimDir.x), new V3(1f, 0f, 0f));
        V3 up = SafeNorm(new V3(aimDir.y * right.z - aimDir.z * right.y, aimDir.z * right.x - aimDir.x * right.z, aimDir.x * right.y - aimDir.y * right.x), new V3(0f, 1f, 0f));
        Q4 aimRot = RigMath.LookRotation(aimDir, up);

        weaponSpinAngle += dt * barrelSpinSpeed;
        weaponRecoil = Math.Max(0f, weaponRecoil - dt * 2.2f);

        int n = active.Count;
        int actualBarrel = Math.Clamp(barrelCount, 1, Math.Max(1, n - 1));
        if (n == 1) actualBarrel = 1;
        int ammoCount = Math.Max(0, n - actualBarrel);

        // Fire next ammo bot on cadence or hand flick
        bool triggerFire = ammoCount > 0 && now >= weaponNextFireAt;
        if (handSpeed > 4.2f && ammoCount > 0 && now >= weaponNextFireAt - fireInterval * 0.65)
            triggerFire = true;

        if (triggerFire)
        {
            int ammoIdx = actualBarrel + (weaponNextSlotCursor % ammoCount);
            weaponNextSlotCursor++;
            int slot = active[ammoIdx].Slot;
            V3 muzzlePos = new(
                handPos.x + aimDir.x * (1.25f * rigSc),
                handPos.y + aimDir.y * (1.25f * rigSc),
                handPos.z + aimDir.z * (1.25f * rigSc));
            weaponProjectiles[slot] = new ProjectileBotState
            {
                Flying = true,
                Pos = muzzlePos,
                Vel = new V3(aimDir.x * projSpeed, aimDir.y * projSpeed + 1.8f, aimDir.z * projSpeed),
                Spin = 0f,
                FlightTime = 0f,
                Bounces = 0,
                Rot = aimRot
            };
            weaponRecoil = Math.Min(0.32f, weaponRecoil + 0.14f);
            weaponNextFireAt = now + fireInterval;
        }

        // Pose barrel cluster locked to target right hand
        for (int i = 0; i < actualBarrel; i++)
        {
            int slot = active[i].Slot;
            float ringAngle = weaponSpinAngle + (float)(i * 2.0 * Math.PI / Math.Max(1, actualBarrel));
            float fwdDepth = (0.38f + (i / 3) * 0.36f - weaponRecoil) * rigSc;
            float rad = actualBarrel == 1 ? 0f : barrelRadius * rigSc;
            float cx = (float)Math.Cos(ringAngle) * rad;
            float cy = (float)Math.Sin(ringAngle) * rad;

            V3 bPos = new(
                handPos.x + aimDir.x * fwdDepth + right.x * cx + up.x * cy,
                handPos.y + aimDir.y * fwdDepth + right.y * cx + up.y * cy,
                handPos.z + aimDir.z * fwdDepth + right.z * cx + up.z * cy);

            Q4 barrelRot = RigMath.Normalize(RigMath.Mul(aimRot, RigMath.FromUnityEulerDeg(90f, 0f, 0f)));
            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bPos),
                BodyRot = barrelRot,
                HeadRot = HiddenInsideBodyHeadRot,
                LHandPos = new(-0.18f * rigSc, -0.18f * rigSc, 0.45f * rigSc),
                RHandPos = new(0.18f * rigSc, -0.18f * rigSc, 0.45f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = YawDegFrom(aimDir)
            };
        }

        // Pose ammo/projectile bots (flying downrange or stacked behind chamber)
        for (int i = actualBarrel; i < n; i++)
        {
            int slot = active[i].Slot;
            if (weaponProjectiles.TryGetValue(slot, out var proj) && proj.Flying)
            {
                proj.FlightTime += dt;
                proj.Spin += dt * 22f;
                proj.Vel = new V3(proj.Vel.x, proj.Vel.y - RagdollGravity * 0.65f * dt, proj.Vel.z);
                proj.Pos = new V3(proj.Pos.x + proj.Vel.x * dt, proj.Pos.y + proj.Vel.y * dt, proj.Pos.z + proj.Vel.z * dt);
                proj.Rot = RigMath.Normalize(RigMath.Mul(aimRot, RigMath.FromUnityEulerDeg(proj.Spin * 30f, proj.Spin * 18f, 0f)));

                float floorY = SampleSlotSurfaceY(s, slot, surfaceY) + 0.22f * rigSc;
                if (proj.Pos.y <= floorY && proj.Vel.y < 0f)
                {
                    proj.Pos = new V3(proj.Pos.x, floorY, proj.Pos.z);
                    proj.Vel = new V3(proj.Vel.x * 0.62f, Math.Abs(proj.Vel.y) * 0.45f, proj.Vel.z * 0.62f);
                    proj.Bounces++;
                }

                if (proj.FlightTime > 2.4f)
                    proj.Flying = false;
                weaponProjectiles[slot] = proj;

                slotPoses[slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = SafeV3(proj.Pos),
                    BodyRot = proj.Rot,
                    HeadRot = RigMath.Identity,
                    LHandPos = new(-0.14f * rigSc, -0.10f * rigSc, 0.35f * rigSc),
                    RHandPos = new(0.14f * rigSc, -0.10f * rigSc, 0.35f * rigSc),
                    LHandRot = RigMath.Identity,
                    RHandRot = RigMath.Identity,
                    Yaw = YawDegFrom(aimDir)
                };
            }
            else
            {
                int qIdx = i - actualBarrel;
                float backOff = (-0.28f - qIdx * 0.26f - weaponRecoil * 0.5f) * rigSc;
                V3 qPos = new(
                    handPos.x + aimDir.x * backOff,
                    handPos.y + aimDir.y * backOff,
                    handPos.z + aimDir.z * backOff);
                slotPoses[slot] = new BotFormationPose
                {
                    Valid = true,
                    Pos = SafeV3(qPos),
                    BodyRot = aimRot,
                    HeadRot = HiddenInsideBodyHeadRot,
                    LHandPos = new(-0.18f * rigSc, -0.18f * rigSc, 0.25f * rigSc),
                    RHandPos = new(0.18f * rigSc, -0.18f * rigSc, 0.25f * rigSc),
                    LHandRot = RigMath.Identity,
                    RHandRot = RigMath.Identity,
                    Yaw = YawDegFrom(aimDir)
                };
            }
        }
    }

    // Mode 127: Bot Cannon (stacked barrel firing heavy ballistic bot shells)
    private void UpdateBotCannon(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
        => UpdateWeaponMode(s, active, anchorPos, anchorFwd, surfaceY, now, dt,
            barrelCount: Math.Max(1, Math.Min(4, active.Count - 1)),
            fireInterval: 0.72f, projSpeed: 19.5f, barrelSpinSpeed: 1.5f, barrelRadius: 0.24f);

    // Mode 128: Bot Gatling Gun / Minigun (fast spinning rotary barrel firing rapid stream)
    private void UpdateBotGatlingGun(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
        => UpdateWeaponMode(s, active, anchorPos, anchorFwd, surfaceY, now, dt,
            barrelCount: Math.Max(1, Math.Min(3, active.Count - 1)),
            fireInterval: 0.16f, projSpeed: 24.0f, barrelSpinSpeed: 18.0f, barrelRadius: 0.20f);

    // Mode 132: Monkey Gun (compact 1-bot pistol/rifle held in target right hand)
    private void UpdateMonkeyGun(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
        => UpdateWeaponMode(s, active, anchorPos, anchorFwd, surfaceY, now, dt,
            barrelCount: 1,
            fireInterval: 0.38f, projSpeed: 22.0f, barrelSpinSpeed: 0f, barrelRadius: 0f);

    // Mode 129: Bot Fling (super-impulse punch & grab-throw fling)
    private void UpdateBotFling(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        SampleTrackedHands(s, now);
        float rigSc = EffectiveRigScale(s);
        V3 fwd = SafeNorm(new V3(anchorFwd.x, 0f, anchorFwd.z), new V3(0f, 0f, 1f));
        V3 right = new(fwd.z, 0f, -fwd.x);
        int n = active.Count;

        for (int i = 0; i < n; i++)
        {
            int slot = active[i].Slot;
            float floorY = SampleSlotSurfaceY(s, slot, surfaceY);
            float lateral = (i - (n - 1) * 0.5f) * 0.95f * rigSc;
            V3 homePos = new(
                anchorPos.x + fwd.x * 1.45f * rigSc + right.x * lateral,
                floorY + StandingRigHeight * rigSc,
                anchorPos.z + fwd.z * 1.45f * rigSc + right.z * lateral);
            float faceYaw = YawDegFrom(new V3(anchorPos.x - homePos.x, 0f, anchorPos.z - homePos.z));

            if (!flingBots.TryGetValue(slot, out var fb) || !fb.Init)
            {
                fb = new SingleFlingState { Init = true, Pos = homePos, Rot = RigMath.FromYawDeg(faceYaw), Yaw = faceYaw, Phase = RagdollPhase.Standing };
            }

            if (fb.Cooldown > 0f) fb.Cooldown = Math.Max(0f, fb.Cooldown - dt);

            if (fb.GrabActor != 0)
            {
                bool stillHeld = false;
                for (int h = 0; h < frameHands.Count; h++)
                {
                    var fh = frameHands[h];
                    if (fh.ActorId == fb.GrabActor && fh.IsLeft == fb.GrabIsLeft)
                    {
                        if (fh.Closed)
                        {
                            fb.Pos = fh.Pos;
                            fb.Vel = fh.Vel;
                            stillHeld = true;
                        }
                        else
                        {
                            V3 throwDir = SafeNorm(fh.Vel, fwd);
                            float power = Math.Clamp(V3Len(fh.Vel) * 2.4f, 14.0f, 30.0f);
                            fb.Vel = new V3(throwDir.x * power, Math.Clamp(6.5f + fh.Vel.y * 1.6f, 7.0f, 18.0f), throwDir.z * power);
                            fb.AngVel = new V3(throwDir.z * 16f, 12f, -throwDir.x * 16f);
                            fb.Phase = RagdollPhase.Airborne;
                            fb.Timer = 0f;
                            fb.Bounces = 0;
                            fb.Cooldown = 0.45f;
                        }
                        break;
                    }
                }
                if (!stillHeld && fb.GrabActor != 0)
                {
                    fb.GrabActor = 0;
                    fb.GrabIsLeft = false;
                    fb.GrabOffset = default;
                }
            }
            else if (fb.Phase == RagdollPhase.Standing)
            {
                fb.Pos = RigMath.Lerp(fb.Pos, homePos, Math.Clamp(dt * 8f, 0f, 1f));
                fb.Yaw = faceYaw;
                fb.Rot = RigMath.Slerp(fb.Rot, RigMath.FromYawDeg(faceYaw), Math.Clamp(dt * 8f, 0f, 1f));

                if (fb.Cooldown <= 0f)
                {
                    // Check grab first (closed fist near bot)
                    for (int h = 0; h < frameHands.Count; h++)
                    {
                        var fh = frameHands[h];
                        if (fh.Closed && V3Dist(fh.Pos, fb.Pos) <= 0.72f * rigSc)
                        {
                            fb.GrabActor = fh.ActorId;
                            fb.GrabIsLeft = fh.IsLeft;
                            fb.GrabOffset = new V3(fb.Pos.x - fh.Pos.x, fb.Pos.y - fh.Pos.y, fb.Pos.z - fh.Pos.z);
                            break;
                        }
                    }
                }

                if (fb.GrabActor == 0 && fb.Cooldown <= 0f && TryDetectPunchHit(fb.Pos, 0.92f * rigSc, 2.2f, out var pVel, out var hitPos))
                {
                    V3 dir = SafeNorm(new V3(fb.Pos.x - hitPos.x + pVel.x * 0.6f, 0f, fb.Pos.z - hitPos.z + pVel.z * 0.6f), fwd);
                    float power = Math.Clamp(V3Len(pVel) * 2.2f, 14.0f, 28.0f);
                    fb.Vel = new V3(dir.x * power, Math.Clamp(8.5f + power * 0.35f, 9.0f, 18.0f), dir.z * power);
                    fb.AngVel = new V3(dir.z * 16f, 11f, -dir.x * 16f);
                    fb.Phase = RagdollPhase.Airborne;
                    fb.Timer = 0f;
                    fb.Bounces = 0;
                    fb.Cooldown = 0.45f;
                }
            }
            else if (fb.Phase == RagdollPhase.Airborne)
            {
                fb.Timer += dt;
                fb.Vel = new V3(fb.Vel.x * Math.Max(0f, 1f - 0.14f * dt), fb.Vel.y - RagdollGravity * dt, fb.Vel.z * Math.Max(0f, 1f - 0.14f * dt));
                fb.Pos = new V3(fb.Pos.x + fb.Vel.x * dt, fb.Pos.y + fb.Vel.y * dt, fb.Pos.z + fb.Vel.z * dt);
                fb.Rot = IntegrateAngularVelocity(fb.Rot, fb.AngVel, dt);
                float gY = floorY + 0.22f * rigSc;
                if (fb.Pos.y <= gY && fb.Vel.y < 0f)
                {
                    fb.Pos = new V3(fb.Pos.x, gY, fb.Pos.z);
                    if (Math.Abs(fb.Vel.y) > 2.5f && fb.Bounces < 4)
                    {
                        fb.Vel = new V3(fb.Vel.x * 0.68f, Math.Abs(fb.Vel.y) * 0.56f, fb.Vel.z * 0.68f);
                        fb.Bounces++;
                    }
                    else
                    {
                        fb.Phase = RagdollPhase.Sprawled;
                        fb.Timer = 0f;
                    }
                }
                if (fb.Timer > 3.2f)
                {
                    fb.Phase = RagdollPhase.Standing;
                    fb.Pos = homePos;
                    fb.Vel = default;
                }
            }
            else
            {
                fb.Timer += dt;
                if (fb.Timer > 1.2f)
                {
                    fb.Phase = RagdollPhase.Standing;
                    fb.Pos = homePos;
                    fb.Vel = default;
                }
            }

            flingBots[slot] = fb;
            bool air = fb.Phase != RagdollPhase.Standing;
            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(fb.Pos),
                BodyRot = RigMath.Normalize(fb.Rot),
                HeadRot = RigMath.Identity,
                LHandPos = air ? new(-0.55f * rigSc, 0.30f * rigSc, 0.08f * rigSc) : new(-0.34f * rigSc, -0.56f * rigSc, 0.08f * rigSc),
                RHandPos = air ? new(0.55f * rigSc, 0.30f * rigSc, 0.08f * rigSc) : new(0.34f * rigSc, -0.56f * rigSc, 0.08f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = fb.Yaw
            };
        }
    }

    // Mode 130: Tall Spider (2-Bot towering lanky elevated spider with wide diagonal gait)
    private void UpdateTallSpider(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        float rigSc = EffectiveRigScale(s);
        V3 fwd = SafeNorm(new V3(anchorFwd.x, 0f, anchorFwd.z), new V3(0f, 0f, 1f));
        V3 right = new(fwd.z, 0f, -fwd.x);
        float yaw = YawDegFrom(fwd);
        float walkCycle = (float)now * 6.5f;
        int pairCount = Math.Max(1, active.Count / 2);

        for (int p = 0; p < pairCount && p * 2 + 1 < active.Count; p++)
        {
            int topSlot = active[p * 2].Slot;
            int lowSlot = active[p * 2 + 1].Slot;
            float floorY = SampleSlotSurfaceY(s, lowSlot, surfaceY);
            float lateral = (p - (pairCount - 1) * 0.5f) * 1.9f * rigSc;
            V3 bodyPos = new(
                anchorPos.x - fwd.x * 1.25f * rigSc + right.x * lateral,
                floorY + (1.55f + 0.08f * (float)Math.Sin(walkCycle * 2f)) * rigSc,
                anchorPos.z - fwd.z * 1.25f * rigSc + right.z * lateral);
            float sA = (float)Math.Sin(walkCycle + p * 1.2f);
            float sB = (float)Math.Sin(walkCycle + p * 1.2f + Math.PI);
            Q4 topRot = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(yaw), RigMath.FromUnityEulerDeg(58f, 0f, sA * 4f)));

            slotPoses[topSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = bodyPos,
                BodyRot = topRot,
                HeadRot = RigMath.FromUnityEulerDeg(-50f, 0f, 0f),
                LHandPos = new(-0.88f * rigSc, -1.02f * rigSc + Math.Max(0f, sA) * 0.28f * rigSc, (0.48f + 0.22f * sA) * rigSc),
                RHandPos = new(0.88f * rigSc, -1.02f * rigSc + Math.Max(0f, sB) * 0.28f * rigSc, (0.48f + 0.22f * sB) * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = false
            };

            V3 lowPos = new(bodyPos.x - fwd.x * 0.36f * rigSc, bodyPos.y - 0.14f * rigSc, bodyPos.z - fwd.z * 0.36f * rigSc);
            slotPoses[lowSlot] = new BotFormationPose
            {
                Valid = true,
                Pos = lowPos,
                BodyRot = topRot,
                HeadRot = HiddenInsideBodyHeadRot,
                LHandPos = new(-0.86f * rigSc, -1.05f * rigSc + Math.Max(0f, sB) * 0.28f * rigSc, (-0.42f + 0.22f * sB) * rigSc),
                RHandPos = new(0.86f * rigSc, -1.05f * rigSc + Math.Max(0f, sA) * 0.28f * rigSc, (-0.42f + 0.22f * sA) * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = true
            };
        }
    }

    // Mode 131: Fullbox (enclosing 3D box/cage around target player)
    private void UpdateFullbox(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now)
    {
        float rigSc = EffectiveRigScale(s);
        float boxR = 0.85f * rigSc;
        float midY = anchorPos.y + 0.12f * rigSc;
        V3[] offsets =
        {
            new(0f, 0f, boxR),
            new(0f, 0f, -boxR),
            new(boxR, 0f, 0f),
            new(-boxR, 0f, 0f),
            new(0f, 0.95f * rigSc, 0f),
            new(boxR * 0.72f, 0.1f * rigSc, boxR * 0.72f),
            new(-boxR * 0.72f, 0.1f * rigSc, -boxR * 0.72f),
            new(-boxR * 0.72f, 0.1f * rigSc, boxR * 0.72f),
            new(boxR * 0.72f, 0.1f * rigSc, -boxR * 0.72f)
        };
        for (int i = 0; i < active.Count; i++)
        {
            V3 off = offsets[i % offsets.Length];
            V3 pos = new(anchorPos.x + off.x, midY + off.y, anchorPos.z + off.z);
            float yaw = YawDegFrom(new V3(anchorPos.x - pos.x, 0f, anchorPos.z - pos.z));
            bool roof = i % offsets.Length == 4;
            Q4 rot = roof
                ? RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(yaw), RigMath.FromUnityEulerDeg(90f, 0f, 0f)))
                : RigMath.FromYawDeg(yaw);
            slotPoses[active[i].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = rot,
                HeadRot = RigMath.Identity,
                LHandPos = new(-0.72f * rigSc, 0.08f * rigSc, 0.05f * rigSc),
                RHandPos = new(0.72f * rigSc, 0.08f * rigSc, 0.05f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 133: Eagle (giant soaring V-winged eagle circling overhead)
    private void UpdateEagle(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        float rigSc = EffectiveRigScale(s);
        eagleOrbitAngle += dt * 1.15f;
        eagleFlapPhase += dt * 6.0f;
        float radius = 3.2f * rigSc;
        float cx = anchorPos.x + (float)Math.Cos(eagleOrbitAngle) * radius;
        float cz = anchorPos.z + (float)Math.Sin(eagleOrbitAngle) * radius;
        float swoop = (float)Math.Sin(eagleOrbitAngle * 2.0f) * 0.65f * rigSc;
        float cy = Math.Max(surfaceY + 2.8f * rigSc, anchorPos.y + 3.2f * rigSc + swoop);
        V3 tangent = SafeNorm(new V3(-(float)Math.Sin(eagleOrbitAngle), 0f, (float)Math.Cos(eagleOrbitAngle)), new V3(0f, 0f, 1f));
        V3 right = new(tangent.z, 0f, -tangent.x);
        float yaw = YawDegFrom(tangent);
        float flap = (float)Math.Sin(eagleFlapPhase);

        for (int i = 0; i < active.Count; i++)
        {
            V3 pos;
            if (i == 0)
            {
                pos = new(cx, cy, cz);
            }
            else
            {
                int side = (i % 2 == 1) ? -1 : 1;
                int rank = (i + 1) / 2;
                float wingY = flap * 0.34f * rank * rigSc + 0.14f * rank * rigSc;
                pos = new(
                    cx + right.x * side * rank * 0.68f * rigSc - tangent.x * rank * 0.32f * rigSc,
                    cy + wingY,
                    cz + right.z * side * rank * 0.68f * rigSc - tangent.z * rank * 0.32f * rigSc);
            }
            Q4 rot = RigMath.Normalize(RigMath.Mul(RigMath.FromYawDeg(yaw), RigMath.FromUnityEulerDeg(82f, 0f, flap * 16f)));
            slotPoses[active[i].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = pos,
                BodyRot = rot,
                HeadRot = RigMath.FromUnityEulerDeg(-75f, 0f, 0f),
                LHandPos = new(-0.78f * rigSc, 0.25f * flap * rigSc, 0.05f * rigSc),
                RHandPos = new(0.78f * rigSc, 0.25f * flap * rigSc, 0.05f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 134: Orbit Wave (3D sinusoidal vertical wave ring around target)
    private void UpdateOrbitWave(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        float rigSc = EffectiveRigScale(s);
        orbitWavePhase += dt * Math.Max(0.8f, s.orbitSpeed * 0.42f);
        float rad = Math.Max(1.8f, s.radius > 0 ? s.radius : 3.0f) * rigSc;
        int n = Math.Max(1, active.Count);
        for (int i = 0; i < n; i++)
        {
            float ang = orbitWavePhase + (float)(i * 2.0 * Math.PI / n);
            float waveY = (float)Math.Sin(orbitWavePhase * 2.4f + i * 0.85f) * 1.15f * rigSc;
            float px = anchorPos.x + (float)Math.Cos(ang) * rad;
            float pz = anchorPos.z + (float)Math.Sin(ang) * rad;
            float py = anchorPos.y + 0.55f * rigSc + waveY;
            float yaw = YawDegFrom(new V3(anchorPos.x - px, 0f, anchorPos.z - pz));
            slotPoses[active[i].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new(px, py, pz),
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = RigMath.Identity,
                LHandPos = new(-0.34f * rigSc, 0.18f * rigSc + waveY * 0.22f, 0.22f * rigSc),
                RHandPos = new(0.34f * rigSc, 0.18f * rigSc - waveY * 0.22f, 0.22f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 135: Line Up (straight squad line-up facing target)
    private void UpdateLineUp(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now)
    {
        float rigSc = EffectiveRigScale(s);
        V3 fwd = SafeNorm(new V3(anchorFwd.x, 0f, anchorFwd.z), new V3(0f, 0f, 1f));
        V3 right = new(fwd.z, 0f, -fwd.x);
        int n = active.Count;
        for (int i = 0; i < n; i++)
        {
            int slot = active[i].Slot;
            float lateral = (i - (n - 1) * 0.5f) * 0.92f * rigSc;
            float px = anchorPos.x + fwd.x * 2.15f * rigSc + right.x * lateral;
            float pz = anchorPos.z + fwd.z * 2.15f * rigSc + right.z * lateral;
            float py = SampleSlotSurfaceY(s, slot, surfaceY) + StandingRigHeight * rigSc;
            float yaw = YawDegFrom(new V3(anchorPos.x - px, 0f, anchorPos.z - pz));
            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new(px, py, pz),
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = RigMath.Identity,
                LHandPos = new(-0.30f * rigSc, -0.45f * rigSc, 0.05f * rigSc),
                RHandPos = new(0.18f * rigSc, 0.38f * rigSc, 0.20f * rigSc), // salute
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 136: Circle (grounded inward-facing circle surrounding target)
    private void UpdateCircle(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now)
    {
        float rigSc = EffectiveRigScale(s);
        float rad = Math.Max(1.8f, s.radius > 0 ? s.radius : 2.6f) * rigSc;
        int n = Math.Max(1, active.Count);
        for (int i = 0; i < n; i++)
        {
            int slot = active[i].Slot;
            float ang = (float)(i * 2.0 * Math.PI / n);
            float px = anchorPos.x + (float)Math.Cos(ang) * rad;
            float pz = anchorPos.z + (float)Math.Sin(ang) * rad;
            float py = SampleSlotSurfaceY(s, slot, surfaceY) + StandingRigHeight * rigSc;
            float yaw = YawDegFrom(new V3(anchorPos.x - px, 0f, anchorPos.z - pz));
            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = new(px, py, pz),
                BodyRot = RigMath.FromYawDeg(yaw),
                HeadRot = RigMath.Identity,
                LHandPos = new(-0.34f * rigSc, -0.45f * rigSc, 0.14f * rigSc),
                RHandPos = new(0.34f * rigSc, -0.45f * rigSc, 0.14f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    private static bool IsFiniteV3(V3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    private static bool IsFiniteQ4(Q4 q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);

    private static V3 WorldToBotLocal(V3 worldTarget, V3 botPos, Q4 botRot, float maxReach)
    {
        V3 delta = new(
            worldTarget.x - botPos.x,
            worldTarget.y - botPos.y,
            worldTarget.z - botPos.z);
        V3 local = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(botRot)), delta);
        return SafeV3(ClampLen(local, maxReach));
    }

    private static V3 MechLocalToWorld(V3 origin, V3 right, V3 fwd, float lx, float ly, float lz) =>
        new(
            origin.x + right.x * lx + fwd.x * lz,
            origin.y + ly,
            origin.z + right.z * lx + fwd.z * lz);

    // Mode 124 Puppet Addition: 6-Bot Legged Mech Armor overlay — Idea credit: v30n666_alt2
    // Drives the 6-bot armored gorilla mech directly from the live Mode 124 Legged Puppet pose so it
    // automatically inherits Puppet Ride (VR hands/head/mic), WalkSim (WASD/sprint/jump/crouch), FBT, and emotes.
    private void ApplyPuppetSixBotMechAddition(BotState s, IReadOnlyList<Bot> active, float surfaceY, float rigSc, double now, float dt)
    {
        int n = active.Count;
        if (n < 2) return;
        if (!slotPoses.TryGetValue(active[0].Slot, out var topPose) || !topPose.Valid) return;
        if (!slotPoses.TryGetValue(active[1].Slot, out var lowPose) || !lowPose.Valid) return;

        float maxArmReach = 1.05f * rigSc;
        float floorY = (s.hasLiveGroundY && float.IsFinite(s.liveGroundY))
            ? s.liveGroundY
            : SampleSlotSurfaceY(s, active[1].Slot, surfaceY);

        float yaw = topPose.Yaw;
        V3 fwd = ForwardFromYaw(yaw);
        V3 right = new(fwd.z, 0f, -fwd.x);
        Q4 yawRot = RigMath.FromYawDeg(yaw);
        Q4 yawInv = RigMath.Conjugate(RigMath.Normalize(yawRot));
        V3 root = new(topPose.Pos.x, floorY, topPose.Pos.z);

        // Derive live crouch drop & jump elevation directly from the Mode 124 Puppet upper torso height.
        float topHeight = topPose.Pos.y - floorY;
        float crouchDrop = Math.Clamp(topHeight - 1.18f * rigSc, -0.34f * rigSc, 0f);
        float jumpOffset = Math.Max(0f, topHeight - 1.28f * rigSc);

        // Read live Puppet world-space feet from the Z-flipped lower bot (RHand = left foot, LHand = right foot).
        V3 footLOff = RigMath.Rotate(RigMath.Normalize(lowPose.BodyRot), lowPose.RHandPos);
        V3 footROff = RigMath.Rotate(RigMath.Normalize(lowPose.BodyRot), lowPose.LHandPos);
        V3 footLWorld = new(lowPose.Pos.x + footLOff.x, lowPose.Pos.y + footLOff.y, lowPose.Pos.z + footLOff.z);
        V3 footRWorld = new(lowPose.Pos.x + footROff.x, lowPose.Pos.y + footROff.y, lowPose.Pos.z + footROff.z);

        float strideL = Math.Clamp(((footLWorld.x - root.x) * fwd.x + (footLWorld.z - root.z) * fwd.z) * 1.45f, -0.55f * rigSc, 0.55f * rigSc);
        float strideR = Math.Clamp(((footRWorld.x - root.x) * fwd.x + (footRWorld.z - root.z) * fwd.z) * 1.45f, -0.55f * rigSc, 0.55f * rigSc);
        float liftL = Math.Clamp((footLWorld.y - floorY - 0.04f * rigSc) * 1.15f, 0f, 0.55f * rigSc);
        float liftR = Math.Clamp((footRWorld.y - floorY - 0.04f * rigSc) * 1.15f, 0f, 0.55f * rigSc);

        // Read live Puppet hands (VR hands, WalkSim swing, gestures, emotes).
        V3 handLOff = RigMath.Rotate(RigMath.Normalize(topPose.BodyRot), topPose.LHandPos);
        V3 handROff = RigMath.Rotate(RigMath.Normalize(topPose.BodyRot), topPose.RHandPos);
        V3 pL = RigMath.Rotate(yawInv, new V3(handLOff.x, handLOff.y, handLOff.z));
        V3 pR = RigMath.Rotate(yawInv, new V3(handROff.x, handROff.y, handROff.z));

        // Core world positions (compact Blender 6-bot armored gorilla mech layout)
        V3 bot0Pos = MechLocalToWorld(root, right, fwd, 0f, 1.46f * rigSc + crouchDrop + jumpOffset, 0f);
        V3 bot1Pos = MechLocalToWorld(root, right, fwd, 0f, 1.00f * rigSc + crouchDrop * 0.90f + jumpOffset, 0.02f * rigSc);
        V3 bot2Pos = MechLocalToWorld(root, right, fwd, -0.42f * rigSc, 1.34f * rigSc + crouchDrop + jumpOffset, 0.02f * rigSc);
        V3 bot3Pos = MechLocalToWorld(root, right, fwd, 0.42f * rigSc, 1.34f * rigSc + crouchDrop + jumpOffset, 0.02f * rigSc);
        V3 bot4Pos = MechLocalToWorld(root, right, fwd, -0.32f * rigSc, 0.23f * rigSc + liftL + jumpOffset, strideL);
        V3 bot5Pos = MechLocalToWorld(root, right, fwd, 0.32f * rigSc, 0.23f * rigSc + liftR + jumpOffset, strideR);

        // Anchor outer mech claws relative to shoulder height so crouching drops them cleanly with zero folding/inversion.
        float shLocalY = bot2Pos.y - floorY;
        bool liveHandDrive = topPose.EmoteHandled || s.walkSimGesture != 0 || (s.nemesisPuppetRide && s.walkSimState == 0);
        V3 mechLHandWorld;
        V3 mechRHandWorld;
        if (!liveHandDrive)
        {
            float swingZL = Math.Clamp(pL.z * 0.75f, -0.35f * rigSc, 0.35f * rigSc);
            float swingZR = Math.Clamp(pR.z * 0.75f, -0.35f * rigSc, 0.35f * rigSc);
            float handY = Math.Max(0.28f * rigSc + jumpOffset, shLocalY - 0.52f * rigSc);
            mechLHandWorld = MechLocalToWorld(root, right, fwd, -0.74f * rigSc, handY, 0.10f * rigSc + swingZL);
            mechRHandWorld = MechLocalToWorld(root, right, fwd, 0.74f * rigSc, handY, 0.10f * rigSc + swingZR);
        }
        else
        {
            mechLHandWorld = MechLocalToWorld(root, right, fwd,
                Math.Clamp(-0.42f * rigSc + pL.x * 1.05f, -1.25f * rigSc, 0.25f * rigSc),
                Math.Max(0.26f * rigSc + jumpOffset, Math.Min(2.25f * rigSc + jumpOffset, shLocalY + pL.y * 1.05f)),
                Math.Clamp(0.10f * rigSc + pL.z * 1.05f, -0.50f * rigSc, 1.10f * rigSc));
            mechRHandWorld = MechLocalToWorld(root, right, fwd,
                Math.Clamp(0.42f * rigSc + pR.x * 1.05f, -0.25f * rigSc, 1.25f * rigSc),
                Math.Max(0.26f * rigSc + jumpOffset, Math.Min(2.25f * rigSc + jumpOffset, shLocalY + pR.y * 1.05f)),
                Math.Clamp(0.10f * rigSc + pR.z * 1.05f, -0.50f * rigSc, 1.10f * rigSc));
        }

        // Bot 0 waist-armor arms drop straight down along Bot 1's sides (black-line target)
        float waistY = (bot1Pos.y - floorY) - 0.16f * rigSc;
        V3 leftWaistTarget = MechLocalToWorld(root, right, fwd, -0.23f * rigSc, waistY, 0.01f * rigSc);
        V3 rightWaistTarget = MechLocalToWorld(root, right, fwd, 0.23f * rigSc, waistY, 0.01f * rigSc);

        // Pelvis & knee anchor targets tucked cleanly inside Bot 1's pelvis (no back spikes)
        float pelvisY = Math.Max(0.64f * rigSc + jumpOffset, (bot1Pos.y - floorY) - 0.20f * rigSc);
        V3 leftOuterHipTarget = MechLocalToWorld(root, right, fwd, -0.17f * rigSc, pelvisY, 0.04f * rigSc);
        V3 leftInnerPelvisTarget = MechLocalToWorld(root, right, fwd, -0.06f * rigSc, pelvisY - 0.02f * rigSc, 0.04f * rigSc);
        V3 rightInnerPelvisTarget = MechLocalToWorld(root, right, fwd, 0.06f * rigSc, pelvisY - 0.02f * rigSc, 0.04f * rigSc);
        V3 rightOuterHipTarget = MechLocalToWorld(root, right, fwd, 0.17f * rigSc, pelvisY, 0.04f * rigSc);

        V3 leftKneeTarget = MechLocalToWorld(root, right, fwd, -0.32f * rigSc, 0.40f * rigSc + liftL * 0.55f + jumpOffset, 0.02f * rigSc + strideL * 0.5f);
        V3 rightKneeTarget = MechLocalToWorld(root, right, fwd, 0.32f * rigSc, 0.40f * rigSc + liftR * 0.55f + jumpOffset, 0.02f * rigSc + strideR * 0.5f);

        // Rotations driven live from Puppet pose
        Q4 coreRot = IsFiniteQ4(topPose.BodyRot) ? RigMath.Normalize(topPose.BodyRot) : yawRot;
        Q4 pelvisRot = yawRot;
        float reachPitchL = Math.Clamp(-pL.z * 20f, -16f, 16f);
        float reachPitchR = Math.Clamp(-pR.z * 20f, -16f, 16f);
        Q4 leftShoulderRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(12f + reachPitchL, 14f, 108f)));
        Q4 rightShoulderRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(12f + reachPitchR, -14f, -108f)));
        Q4 leftBootRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(Math.Clamp(-strideL * 24f / rigSc, -12f, 12f), 0f, 0f)));
        Q4 rightBootRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(Math.Clamp(-strideR * 24f / rigSc, -12f, 12f), 0f, 0f)));
        V3 spread = new(right.x * 0.045f * rigSc, 0f, right.z * 0.045f * rigSc);

        // Slot 0: Upper Chest / Head Core (arms drop straight down along Bot 1's waist)
        slotPoses[active[0].Slot] = new BotFormationPose
        {
            Valid = true,
            Pos = SafeV3(bot0Pos),
            BodyRot = coreRot,
            HeadRot = IsFiniteQ4(topPose.HeadRot) ? RigMath.Normalize(topPose.HeadRot) : RigMath.Identity,
            LHandPos = WorldToBotLocal(leftWaistTarget, bot0Pos, coreRot, maxArmReach),
            RHandPos = WorldToBotLocal(rightWaistTarget, bot0Pos, coreRot, maxArmReach),
            LHandRot = RigMath.Identity,
            RHandRot = RigMath.Identity,
            HandPosition = topPose.HandPosition,
            Yaw = yaw,
            IsLowerLimbRole = false,
            EmoteHandled = topPose.EmoteHandled
        };

        // Slot 1: Lower Torso / Pelvis Core
        slotPoses[active[1].Slot] = new BotFormationPose
        {
            Valid = true,
            Pos = SafeV3(bot1Pos),
            BodyRot = pelvisRot,
            HeadRot = RigMath.Identity,
            LHandPos = WorldToBotLocal(leftKneeTarget, bot1Pos, pelvisRot, maxArmReach),
            RHandPos = WorldToBotLocal(rightKneeTarget, bot1Pos, pelvisRot, maxArmReach),
            LHandRot = RigMath.Identity,
            RHandRot = RigMath.Identity,
            Yaw = yaw,
            IsLowerLimbRole = true,
            EmoteHandled = topPose.EmoteHandled
        };

        // Slot 2: Left Shoulder Pauldron + Twin-Arm Claw
        if (n > 2)
        {
            V3 lOuter = new(mechLHandWorld.x - spread.x, mechLHandWorld.y, mechLHandWorld.z - spread.z);
            V3 lInner = new(mechLHandWorld.x + spread.x, mechLHandWorld.y, mechLHandWorld.z + spread.z);
            slotPoses[active[2].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot2Pos),
                BodyRot = leftShoulderRot,
                HeadRot = RigMath.FromUnityEulerDeg(-6f, 24f, 0f),
                LHandPos = WorldToBotLocal(lOuter, bot2Pos, leftShoulderRot, maxArmReach),
                RHandPos = WorldToBotLocal(lInner, bot2Pos, leftShoulderRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                HandPosition = topPose.HandPosition,
                Yaw = yaw,
                EmoteHandled = topPose.EmoteHandled
            };
        }

        // Slot 3: Right Shoulder Pauldron + Twin-Arm Claw
        if (n > 3)
        {
            V3 rInner = new(mechRHandWorld.x - spread.x, mechRHandWorld.y, mechRHandWorld.z - spread.z);
            V3 rOuter = new(mechRHandWorld.x + spread.x, mechRHandWorld.y, mechRHandWorld.z + spread.z);
            slotPoses[active[3].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot3Pos),
                BodyRot = rightShoulderRot,
                HeadRot = RigMath.FromUnityEulerDeg(-6f, -24f, 0f),
                LHandPos = WorldToBotLocal(rInner, bot3Pos, rightShoulderRot, maxArmReach),
                RHandPos = WorldToBotLocal(rOuter, bot3Pos, rightShoulderRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                HandPosition = topPose.HandPosition,
                Yaw = yaw,
                EmoteHandled = topPose.EmoteHandled
            };
        }

        // Slot 4: Left Grounded Boot (both arms reach UPWARD into pelvis)
        if (n > 4)
        {
            slotPoses[active[4].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot4Pos),
                BodyRot = leftBootRot,
                HeadRot = RigMath.Identity,
                LHandPos = WorldToBotLocal(leftOuterHipTarget, bot4Pos, leftBootRot, maxArmReach),
                RHandPos = WorldToBotLocal(leftInnerPelvisTarget, bot4Pos, leftBootRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = true,
                EmoteHandled = topPose.EmoteHandled
            };
        }

        // Slot 5: Right Grounded Boot (both arms reach UPWARD into pelvis)
        if (n > 5)
        {
            slotPoses[active[5].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot5Pos),
                BodyRot = rightBootRot,
                HeadRot = RigMath.Identity,
                LHandPos = WorldToBotLocal(rightInnerPelvisTarget, bot5Pos, rightBootRot, maxArmReach),
                RHandPos = WorldToBotLocal(rightOuterHipTarget, bot5Pos, rightBootRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = true,
                EmoteHandled = topPose.EmoteHandled
            };
        }

        // Extra bots beyond 6 flank cleanly beside the mech as armored escorts
        for (int i = 6; i < n; i++)
        {
            int side = (i % 2 == 0) ? -1 : 1;
            int rank = ((i - 6) / 2) + 1;
            float escX = side * (1.85f + rank * 0.85f) * rigSc;
            float escZ = -rank * 0.65f * rigSc;
            int slot = active[i].Slot;
            float escY = SampleSlotSurfaceY(s, slot, floorY) + StandingRigHeight * rigSc;
            V3 escPos = MechLocalToWorld(new V3(root.x, escY, root.z), right, fwd, escX, 0f, escZ);
            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(escPos),
                BodyRot = yawRot,
                HeadRot = RigMath.Identity,
                LHandPos = new(-0.34f * rigSc, -0.45f * rigSc, 0.14f * rigSc),
                RHandPos = new(0.34f * rigSc, -0.45f * rigSc, 0.14f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }

    // Mode 137: 6-Bot Legged Mech (Legs Edition) — Idea credit: v30n666_alt2
    // Armored 6-bot gorilla mech:
    //   Slot 0: Upper chest / head core
    //   Slot 1: Lower torso / pelvis core (arms bridge down to boot knees)
    //   Slot 2: Left shoulder pauldron (rolled outward ~146 deg, both arms form outer left forearm/claw)
    //   Slot 3: Right shoulder pauldron (mirrored -146 deg, both arms form outer right forearm/claw)
    //   Slot 4: Left grounded armored boot (both arms reach UPWARD into pelvis in inverted-V hydraulic truss)
    //   Slot 5: Right grounded armored boot (mirrored inverted-V hydraulic truss)
    private void UpdateSixBotLeggedMech(BotState s, IReadOnlyList<Bot> active, V3 anchorPos, V3 anchorFwd, float surfaceY, double now, float dt)
    {
        int n = active.Count;
        if (n <= 0) return;

        float rigSc = EffectiveRigScale(s);
        float maxArmReach = 1.05f * rigSc;
        float clampedDt = Math.Clamp(dt, 0.001f, 0.1f);

        V3 fwd = SafeNorm(new V3(anchorFwd.x, 0f, anchorFwd.z), new V3(0f, 0f, 1f));
        V3 right = new(fwd.z, 0f, -fwd.x);
        float yaw = YawDegFrom(fwd);
        Q4 yawRot = RigMath.FromYawDeg(yaw);

        float floorY = SampleSlotSurfaceY(s, active[0].Slot, surfaceY);
        V3 root = new(anchorPos.x, floorY, anchorPos.z);

        // Compute horizontal movement speed from both displacement and walkSim inputs
        float measuredSpeed = 0f;
        if (mechInit)
        {
            float dx = anchorPos.x - mechPrevPos.x;
            float dz = anchorPos.z - mechPrevPos.z;
            measuredSpeed = (float)Math.Sqrt(dx * dx + dz * dz) / clampedDt;
        }
        mechPrevPos = anchorPos;
        mechInit = true;

        int ws = s.walkSimState;
        float inputSpeed = ws switch
        {
            2 => Math.Max(1.0f, s.walkSimSpeed * 0.85f),
            3 => Math.Max(1.8f, s.walkSimSpeed * 1.35f),
            5 => Math.Max(0.75f, s.walkSimSpeed * 0.55f),
            _ => s.walkSimSpeed > 0.05f ? s.walkSimSpeed : 0f
        };
        float targetSpeed = Math.Clamp(Math.Max(measuredSpeed, inputSpeed), 0f, 8f);
        mechSmoothSpeed = LerpFloat(mechSmoothSpeed, targetSpeed, Math.Clamp(clampedDt * 10f, 0f, 1f));

        bool isMoving = mechSmoothSpeed > 0.08f || ws == 2 || ws == 3 || ws == 5;
        bool isSprinting = ws == 3 || mechSmoothSpeed > 3.6f;
        float strideFreq = isSprinting ? 8.2f : (isMoving ? Math.Clamp(3.6f + mechSmoothSpeed * 1.05f, 3.6f, 6.8f) : 0f);
        if (isMoving)
            mechStepPhase += clampedDt * strideFreq;

        float walkBlend = isMoving ? Math.Clamp(Math.Max(mechSmoothSpeed / 1.4f, ws == 2 || ws == 3 || ws == 5 ? 1f : 0f), 0f, 1f) : 0f;
        float sprintBlend = isSprinting ? 1f : 0f;

        float crouchBlend = (ws == 4 || ws == 5)
            ? 1f
            : Math.Clamp(s.walkSimCrouchBlend, 0f, 1f);
        float crouchDrop = -0.34f * crouchBlend * rigSc;

        float elevAboveGround = Math.Max(0f, anchorPos.y - (floorY + StandingRigHeight * rigSc));
        float jumpOffset = (ws == 7 || ws == 8)
            ? Math.Max(elevAboveGround, 0.45f * rigSc)
            : (elevAboveGround > 0.18f * rigSc ? Math.Min(elevAboveGround, 2.5f * rigSc) : 0f);

        float sinStep = (float)Math.Sin(mechStepPhase);
        float cosStep = (float)Math.Cos(mechStepPhase);
        float bob = (Math.Abs(sinStep) * 0.09f * walkBlend + (float)Math.Sin(now * 2.2) * 0.02f * (1f - walkBlend)) * rigSc;
        float leanPitch = (s.walkSimPitchDeg != 0f ? Math.Clamp(s.walkSimPitchDeg * 0.25f, -12f, 14f) : 0f) + sprintBlend * 9f + crouchBlend * 10f;

        float strideAmp = (0.30f + 0.14f * sprintBlend) * walkBlend * rigSc;
        float liftAmp = (0.14f + 0.09f * sprintBlend) * walkBlend * rigSc;
        float strideL = sinStep * strideAmp;
        float strideR = -sinStep * strideAmp;
        float liftL = Math.Max(0f, cosStep) * liftAmp;
        float liftR = Math.Max(0f, -cosStep) * liftAmp;

        // Core world positions (compact Blender 6-bot armored gorilla mech layout)
        V3 bot0Pos = MechLocalToWorld(root, right, fwd, 0f, 1.46f * rigSc + bob + crouchDrop + jumpOffset, 0f);
        V3 bot1Pos = MechLocalToWorld(root, right, fwd, 0f, 1.00f * rigSc + bob * 0.8f + crouchDrop * 0.90f + jumpOffset, 0.02f * rigSc);
        V3 bot2Pos = MechLocalToWorld(root, right, fwd, -0.42f * rigSc, 1.34f * rigSc + bob + crouchDrop + jumpOffset, 0.02f * rigSc);
        V3 bot3Pos = MechLocalToWorld(root, right, fwd, 0.42f * rigSc, 1.34f * rigSc + bob + crouchDrop + jumpOffset, 0.02f * rigSc);
        V3 bot4Pos = MechLocalToWorld(root, right, fwd, -0.32f * rigSc, 0.23f * rigSc + liftL + jumpOffset, strideL);
        V3 bot5Pos = MechLocalToWorld(root, right, fwd, 0.32f * rigSc, 0.23f * rigSc + liftR + jumpOffset, strideR);

        // Shared hand target points anchored relative to shoulder height (prevents crouch inversion)
        float shLocalY = bot2Pos.y - floorY;
        float mechHandY = Math.Max(0.28f * rigSc + jumpOffset, shLocalY - 0.52f * rigSc);
        float armSwingAmp = (0.28f + 0.18f * sprintBlend) * walkBlend * rigSc;
        V3 mechLHandWorld = MechLocalToWorld(root, right, fwd,
            -0.74f * rigSc,
            mechHandY,
            0.10f * rigSc - sinStep * armSwingAmp);
        V3 mechRHandWorld = MechLocalToWorld(root, right, fwd,
            0.74f * rigSc,
            mechHandY,
            0.10f * rigSc + sinStep * armSwingAmp);

        // Live VR hand blending when user raises hands above waist
        if (s.poseValid)
        {
            V3 bodyRef = SafeV3(s.bodyPos, anchorPos);
            V3 invBodyL = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(s.bodyRot)),
                new V3(s.lHandPos.x - bodyRef.x, s.lHandPos.y - bodyRef.y, s.lHandPos.z - bodyRef.z));
            V3 invBodyR = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(s.bodyRot)),
                new V3(s.rHandPos.x - bodyRef.x, s.rHandPos.y - bodyRef.y, s.rHandPos.z - bodyRef.z));
            if (IsFiniteV3(invBodyL) && invBodyL.y > -0.25f)
            {
                V3 vrTargetL = MechLocalToWorld(root, right, fwd,
                    Math.Clamp(-0.42f + invBodyL.x * 1.05f, -1.25f, 0.25f) * rigSc,
                    Math.Max(0.26f * rigSc + jumpOffset, Math.Min(2.25f * rigSc + jumpOffset, shLocalY + invBodyL.y * 1.05f * rigSc)),
                    Math.Clamp(0.10f + invBodyL.z * 1.05f, -0.50f, 1.10f) * rigSc);
                mechLHandWorld = RigMath.Lerp(mechLHandWorld, vrTargetL, 0.78f);
            }
            if (IsFiniteV3(invBodyR) && invBodyR.y > -0.25f)
            {
                V3 vrTargetR = MechLocalToWorld(root, right, fwd,
                    Math.Clamp(0.42f + invBodyR.x * 1.05f, -0.25f, 1.25f) * rigSc,
                    Math.Max(0.26f * rigSc + jumpOffset, Math.Min(2.25f * rigSc + jumpOffset, shLocalY + invBodyR.y * 1.05f * rigSc)),
                    Math.Clamp(0.10f + invBodyR.z * 1.05f, -0.50f, 1.10f) * rigSc);
                mechRHandWorld = RigMath.Lerp(mechRHandWorld, vrTargetR, 0.78f);
            }
        }

        // Bot 0 waist-armor arms drop straight down along Bot 1's sides (black-line target)
        float waistY = (bot1Pos.y - floorY) - 0.16f * rigSc;
        V3 leftWaistTarget = MechLocalToWorld(root, right, fwd, -0.23f * rigSc, waistY, 0.01f * rigSc);
        V3 rightWaistTarget = MechLocalToWorld(root, right, fwd, 0.23f * rigSc, waistY, 0.01f * rigSc);

        // Pelvis & knee anchor targets tucked cleanly inside Bot 1's pelvis (no back spikes)
        float pelvisY = Math.Max(0.64f * rigSc + jumpOffset, (bot1Pos.y - floorY) - 0.20f * rigSc);
        V3 leftOuterHipTarget = MechLocalToWorld(root, right, fwd, -0.17f * rigSc, pelvisY, 0.04f * rigSc);
        V3 leftInnerPelvisTarget = MechLocalToWorld(root, right, fwd, -0.06f * rigSc, pelvisY - 0.02f * rigSc, 0.04f * rigSc);
        V3 rightInnerPelvisTarget = MechLocalToWorld(root, right, fwd, 0.06f * rigSc, pelvisY - 0.02f * rigSc, 0.04f * rigSc);
        V3 rightOuterHipTarget = MechLocalToWorld(root, right, fwd, 0.17f * rigSc, pelvisY, 0.04f * rigSc);

        V3 leftKneeTarget = MechLocalToWorld(root, right, fwd, -0.32f * rigSc, 0.40f * rigSc + liftL * 0.55f + jumpOffset, 0.02f * rigSc + strideL * 0.5f);
        V3 rightKneeTarget = MechLocalToWorld(root, right, fwd, 0.32f * rigSc, 0.40f * rigSc + liftR * 0.55f + jumpOffset, 0.02f * rigSc + strideR * 0.5f);

        // Rotations
        Q4 coreRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(leanPitch, 0f, -sinStep * 2.5f * walkBlend)));
        Q4 pelvisRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(leanPitch * 0.65f, 0f, sinStep * 3.0f * walkBlend)));
        float armPitchSwingL = Math.Clamp(-sinStep * 14f * walkBlend, -16f, 16f);
        float armPitchSwingR = Math.Clamp(sinStep * 14f * walkBlend, -16f, 16f);
        Q4 leftShoulderRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(12f + armPitchSwingL, 14f, 108f)));
        Q4 rightShoulderRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(12f + armPitchSwingR, -14f, -108f)));
        Q4 leftBootRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(Math.Clamp(-cosStep * 10f * walkBlend, -12f, 12f), 0f, 0f)));
        Q4 rightBootRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(Math.Clamp(cosStep * 10f * walkBlend, -12f, 12f), 0f, 0f)));

        Q4 lookHeadRot = RigMath.Identity;
        if (s.poseValid && IsFiniteQ4(s.headRot))
        {
            Q4 relHead = RigMath.Mul(RigMath.Conjugate(RigMath.Normalize(s.bodyRot)), RigMath.Normalize(s.headRot));
            if (IsFiniteQ4(relHead)) lookHeadRot = RigMath.Normalize(relHead);
        }

        // Slot 0: Upper Chest / Head Core (arms drop straight down along Bot 1's waist)
        slotPoses[active[0].Slot] = new BotFormationPose
        {
            Valid = true,
            Pos = SafeV3(bot0Pos),
            BodyRot = coreRot,
            HeadRot = lookHeadRot,
            LHandPos = WorldToBotLocal(leftWaistTarget, bot0Pos, coreRot, maxArmReach),
            RHandPos = WorldToBotLocal(rightWaistTarget, bot0Pos, coreRot, maxArmReach),
            LHandRot = RigMath.Identity,
            RHandRot = RigMath.Identity,
            Yaw = yaw
        };

        // Slot 1: Lower Torso / Pelvis Core
        if (n > 1)
        {
            slotPoses[active[1].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot1Pos),
                BodyRot = pelvisRot,
                HeadRot = RigMath.Identity,
                LHandPos = WorldToBotLocal(leftKneeTarget, bot1Pos, pelvisRot, maxArmReach),
                RHandPos = WorldToBotLocal(rightKneeTarget, bot1Pos, pelvisRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = true
            };
        }

        // Slot 2: Left Shoulder Pauldron + Twin-Arm Forearm/Claw
        if (n > 2)
        {
            V3 spread = new(right.x * 0.045f * rigSc, 0f, right.z * 0.045f * rigSc);
            V3 lOuter = new(mechLHandWorld.x - spread.x, mechLHandWorld.y, mechLHandWorld.z - spread.z);
            V3 lInner = new(mechLHandWorld.x + spread.x, mechLHandWorld.y, mechLHandWorld.z + spread.z);
            slotPoses[active[2].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot2Pos),
                BodyRot = leftShoulderRot,
                HeadRot = RigMath.FromUnityEulerDeg(-6f, 24f, 0f),
                LHandPos = WorldToBotLocal(lOuter, bot2Pos, leftShoulderRot, maxArmReach),
                RHandPos = WorldToBotLocal(lInner, bot2Pos, leftShoulderRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }

        // Slot 3: Right Shoulder Pauldron + Twin-Arm Forearm/Claw
        if (n > 3)
        {
            V3 spread = new(right.x * 0.045f * rigSc, 0f, right.z * 0.045f * rigSc);
            V3 rInner = new(mechRHandWorld.x - spread.x, mechRHandWorld.y, mechRHandWorld.z - spread.z);
            V3 rOuter = new(mechRHandWorld.x + spread.x, mechRHandWorld.y, mechRHandWorld.z + spread.z);
            slotPoses[active[3].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot3Pos),
                BodyRot = rightShoulderRot,
                HeadRot = RigMath.FromUnityEulerDeg(-6f, -24f, 0f),
                LHandPos = WorldToBotLocal(rInner, bot3Pos, rightShoulderRot, maxArmReach),
                RHandPos = WorldToBotLocal(rOuter, bot3Pos, rightShoulderRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }

        // Slot 4: Left Grounded Armored Boot (both arms reach UPWARD into pelvis)
        if (n > 4)
        {
            slotPoses[active[4].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot4Pos),
                BodyRot = leftBootRot,
                HeadRot = RigMath.Identity,
                LHandPos = WorldToBotLocal(leftOuterHipTarget, bot4Pos, leftBootRot, maxArmReach),
                RHandPos = WorldToBotLocal(leftInnerPelvisTarget, bot4Pos, leftBootRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = true
            };
        }

        // Slot 5: Right Grounded Armored Boot (both arms reach UPWARD into pelvis)
        if (n > 5)
        {
            slotPoses[active[5].Slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(bot5Pos),
                BodyRot = rightBootRot,
                HeadRot = RigMath.Identity,
                LHandPos = WorldToBotLocal(rightInnerPelvisTarget, bot5Pos, rightBootRot, maxArmReach),
                RHandPos = WorldToBotLocal(rightOuterHipTarget, bot5Pos, rightBootRot, maxArmReach),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw,
                IsLowerLimbRole = true
            };
        }

        // Extra bots beyond 6 flank cleanly beside the mech as armored escorts
        for (int i = 6; i < n; i++)
        {
            int side = (i % 2 == 0) ? -1 : 1;
            int rank = ((i - 6) / 2) + 1;
            float escX = side * (1.85f + rank * 0.85f) * rigSc;
            float escZ = -rank * 0.65f * rigSc;
            int slot = active[i].Slot;
            float escY = SampleSlotSurfaceY(s, slot, floorY) + StandingRigHeight * rigSc;
            V3 escPos = MechLocalToWorld(new V3(root.x, escY, root.z), right, fwd, escX, 0f, escZ);
            slotPoses[slot] = new BotFormationPose
            {
                Valid = true,
                Pos = SafeV3(escPos),
                BodyRot = yawRot,
                HeadRot = RigMath.Identity,
                LHandPos = new(-0.34f * rigSc, -0.45f * rigSc, 0.14f * rigSc),
                RHandPos = new(0.34f * rigSc, -0.45f * rigSc, 0.14f * rigSc),
                LHandRot = RigMath.Identity,
                RHandRot = RigMath.Identity,
                Yaw = yaw
            };
        }
    }
}
