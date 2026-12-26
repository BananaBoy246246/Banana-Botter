using System.Collections.Generic;

namespace BotEngine;

public enum BodyPoseMode
{
    Normal = 0,
    UpsideDown = 1,
    FaceDown = 2,
    FlatOnBack = 3,
    SidewaysLeft = 4,
    SidewaysRight = 5,
    SpazWholeBody = 6,
    SpinX = 7,
    SpinY = 8,
    SpinZ = 9,
    UpsideDownSpin = 10,
    Twerk = 11,
    JoystickTilt = 12
}

public enum HeadPoseMode
{
    Normal = 0,
    SpazAll = 1,
    RandomSpaz = 2,
    SpazX = 3,
    SpazY = 4,
    SpazZ = 5,
    SpinX = 6,
    SpinY = 7,
    SpinZ = 8
}

/// <summary>
/// Helpers for decoding Gorilla Tag's base-10 packed VR grip digits, converting between bot-local
/// and world coordinates, and sampling Shoemake uniform random quaternions for Rig/Body/Head spaz.
/// </summary>
public static class BotPosePhysics
{
    /// <summary>Decodes the left controller grip digit (0..9) from VRRig.ReturnHandPosition.</summary>
    public static int GetLeftGripDigit(int handPosition) => (Math.Abs(handPosition) / 10000) % 10;

    /// <summary>Decodes the right controller grip digit (0..9) from VRRig.ReturnHandPosition.</summary>
    public static int GetRightGripDigit(int handPosition) => (Math.Abs(handPosition) / 10) % 10;

    public static V3 LocalToWorldPos(V3 bodyPos, Q4 bodyRot, V3 localPos)
    {
        V3 r = RigMath.Rotate(RigMath.Normalize(bodyRot), localPos);
        return new V3(bodyPos.x + r.x, bodyPos.y + r.y, bodyPos.z + r.z);
    }

    public static Q4 LocalToWorldRot(Q4 bodyRot, Q4 localRot) =>
        RigMath.Normalize(RigMath.Mul(RigMath.Normalize(bodyRot), RigMath.Normalize(localRot)));

    public static V3 WorldToLocalPos(V3 bodyPos, Q4 bodyRot, V3 worldPos, float clamp = 1.85f)
    {
        V3 delta = new(worldPos.x - bodyPos.x, worldPos.y - bodyPos.y, worldPos.z - bodyPos.z);
        V3 local = RigMath.Rotate(RigMath.Conjugate(RigMath.Normalize(bodyRot)), delta);
        if (clamp > 0f)
        {
            local.x = Math.Clamp(local.x, -clamp, clamp);
            local.y = Math.Clamp(local.y, -clamp, clamp);
            local.z = Math.Clamp(local.z, -clamp, clamp);
        }
        return local;
    }

    public static Q4 WorldToLocalRot(Q4 bodyRot, Q4 worldRot) =>
        RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(RigMath.Normalize(bodyRot)), RigMath.Normalize(worldRot)));

    /// <summary>Samples a uniform random unit quaternion (mirrors UnityEngine.Random.rotationUniform).</summary>
    public static Q4 RandomUniformQuaternion(Random rng)
    {
        double u1 = rng.NextDouble();
        double u2 = rng.NextDouble() * Math.PI * 2.0;
        double u3 = rng.NextDouble() * Math.PI * 2.0;
        double s1 = Math.Sqrt(1.0 - u1);
        double s2 = Math.Sqrt(u1);
        return RigMath.Normalize(new Q4
        {
            x = (float)(s1 * Math.Sin(u2)),
            y = (float)(s1 * Math.Cos(u2)),
            z = (float)(s2 * Math.Sin(u3)),
            w = (float)(s2 * Math.Cos(u3))
        });
    }

    public static float Distance(V3 a, V3 b)
    {
        float dx = a.x - b.x;
        float dy = a.y - b.y;
        float dz = a.z - b.z;
        return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>
    /// Computes expressive body-local 3D hand positions &amp; wrist rotations in front of the bot's chest
    /// so AI bots trace recognizable shapes (Circle, Heart, Triangle, Square, Star, Infinity, Arrow, Big/Small, Talk) while speaking.
    /// </summary>
    public static void ComputeSpeakingHandShape(
        int shapeId,
        float phase,
        float talkLvl,
        out V3 lHandPos,
        out Q4 lHandRot,
        out V3 rHandPos,
        out Q4 rHandRot)
    {
        float lvl = Math.Clamp(talkLvl, 0.05f, 1.35f);
        float amp = 0.85f + 0.20f * lvl;
        const float twoPi = (float)(Math.PI * 2.0);
        float wrapped = phase % twoPi;
        if (wrapped < 0f) wrapped += twoPi;
        float u = wrapped / twoPi; // 0..1
        float zBase = 0.42f;
        float yCenter = 0.08f;

        V3 lPos;
        V3 rPos;
        float lRoll = 0f;
        float rRoll = 0f;

        switch (shapeId)
        {
            case 1: // Circle
                {
                    float r = 0.22f * amp;
                    float a = u * (float)Math.PI; // 0..PI sweeps bottom->top symmetrically
                    float x = (float)Math.Sin(a) * r;
                    float y = yCenter - (float)Math.Cos(a) * r;
                    lPos = new V3(-x, y, zBase);
                    rPos = new V3(x, y, zBase);
                    lRoll = (a * 57.2958f) - 90f;
                    rRoll = -(a * 57.2958f) + 90f;
                    break;
                }
            case 2: // Heart (parametric heart halves)
                {
                    float s = 0.0155f * amp;
                    float tR = u * (float)Math.PI; // 0 = top cleft, PI = bottom tip
                    float sinT = (float)Math.Sin(tR);
                    float hx = Math.Abs(16f * sinT * sinT * sinT) * s;
                    float hy = (13f * (float)Math.Cos(tR) - 5f * (float)Math.Cos(2f * tR) - 2f * (float)Math.Cos(3f * tR) - (float)Math.Cos(4f * tR)) * s;
                    lPos = new V3(-hx, yCenter + 0.03f + hy, zBase + 0.02f);
                    rPos = new V3(hx, yCenter + 0.03f + hy, zBase + 0.02f);
                    lRoll = -25f;
                    rRoll = 25f;
                    break;
                }
            case 3: // Triangle (bottom-center -> bottom corners -> top apex)
                {
                    float halfW = 0.24f * amp;
                    float botY = -0.06f;
                    float topY = 0.30f * amp;
                    float sx, sy;
                    if (u < 0.333f)
                    {
                        float k = u / 0.333f;
                        sx = halfW * k;
                        sy = botY;
                    }
                    else if (u < 0.666f)
                    {
                        float k = (u - 0.333f) / 0.333f;
                        sx = halfW * (1f - k);
                        sy = botY + (topY - botY) * k;
                    }
                    else
                    {
                        float k = (u - 0.666f) / 0.334f;
                        sx = 0f;
                        sy = topY + (botY - topY) * k;
                    }
                    lPos = new V3(-sx, sy, zBase);
                    rPos = new V3(sx, sy, zBase);
                    lRoll = -15f;
                    rRoll = 15f;
                    break;
                }
            case 4: // Square frame (0.38m x 0.36m)
                {
                    float halfW = 0.19f * amp;
                    float botY = -0.08f;
                    float topY = botY + 0.36f * amp;
                    float sx, sy;
                    if (u < 0.25f)
                    {
                        float k = u / 0.25f;
                        sx = halfW * k;
                        sy = topY;
                    }
                    else if (u < 0.50f)
                    {
                        float k = (u - 0.25f) / 0.25f;
                        sx = halfW;
                        sy = topY + (botY - topY) * k;
                    }
                    else if (u < 0.75f)
                    {
                        float k = (u - 0.50f) / 0.25f;
                        sx = halfW * (1f - k);
                        sy = botY;
                    }
                    else
                    {
                        float k = (u - 0.75f) / 0.25f;
                        sx = 0f;
                        sy = botY + (topY - botY) * k;
                    }
                    lPos = new V3(-sx, sy, zBase);
                    rPos = new V3(sx, sy, zBase);
                    lRoll = 0f;
                    rRoll = 0f;
                    break;
                }
            case 5: // 5-point Star silhouette (opposite hands tracing star vertices)
                {
                    float outerR = 0.26f * amp;
                    float innerR = 0.11f * amp;
                    static V3 StarPt(float t01, float oR, float iR, float yc, float zc)
                    {
                        float scaled = t01 * 10f;
                        int idx0 = ((int)Math.Floor(scaled)) % 10;
                        int idx1 = (idx0 + 1) % 10;
                        float frac = scaled - (float)Math.Floor(scaled);
                        float r0 = (idx0 % 2 == 0) ? oR : iR;
                        float r1 = (idx1 % 2 == 0) ? oR : iR;
                        float a0 = (float)(Math.PI * 0.5 - idx0 * Math.PI * 0.2);
                        float a1 = (float)(Math.PI * 0.5 - idx1 * Math.PI * 0.2);
                        float x0 = (float)Math.Cos(a0) * r0, y0 = yc + (float)Math.Sin(a0) * r0;
                        float x1 = (float)Math.Cos(a1) * r1, y1 = yc + (float)Math.Sin(a1) * r1;
                        return new V3(x0 + (x1 - x0) * frac, y0 + (y1 - y0) * frac, zc);
                    }
                    rPos = StarPt(u, outerR, innerR, yCenter + 0.02f, zBase + 0.02f);
                    lPos = StarPt((u + 0.5f) % 1f, outerR, innerR, yCenter + 0.02f, zBase - 0.02f);
                    lRoll = -30f * (float)Math.Sin(wrapped);
                    rRoll = 30f * (float)Math.Sin(wrapped);
                    break;
                }
            case 6: // Infinity (lemniscate figure-8)
                {
                    float a = 0.30f * amp;
                    float sL = (float)Math.Sin(wrapped);
                    float cL = (float)Math.Cos(wrapped);
                    float dL = 1f + sL * sL;
                    float tR = wrapped + (float)Math.PI;
                    float sR = (float)Math.Sin(tR);
                    float cR = (float)Math.Cos(tR);
                    float dR = 1f + sR * sR;
                    lPos = new V3(a * cL / dL, yCenter + a * sL * cL / dL, zBase);
                    rPos = new V3(a * cR / dR, yCenter + a * sR * cR / dR, zBase + 0.02f);
                    lRoll = sL * 25f;
                    rRoll = sR * 25f;
                    break;
                }
            case 7: // Arrow (left hand steady shaft, right hand pulses pointing arrow forward/up)
                {
                    float pulse = (float)Math.Sin(wrapped);
                    lPos = new V3(-0.18f, 0.04f, 0.38f);
                    rPos = new V3(0.14f + 0.06f * pulse, 0.06f + 0.14f * (pulse * 0.5f + 0.5f), 0.38f + 0.12f * amp + 0.06f * pulse);
                    lRoll = 0f;
                    rRoll = -20f;
                    break;
                }
            case 8: // Big / Small expansion synced to talkLvl
                {
                    float span = Math.Clamp(0.12f + 0.32f * (0.5f + 0.5f * (float)Math.Sin(wrapped)) * (0.7f + 0.4f * lvl), 0.12f, 0.46f);
                    lPos = new V3(-span, yCenter + 0.04f * (float)Math.Cos(wrapped), zBase);
                    rPos = new V3(span, yCenter + 0.04f * (float)Math.Cos(wrapped), zBase);
                    lRoll = -70f;
                    rRoll = 70f;
                    break;
                }
            default: // 9 = Expressive conversational talk gestures
                {
                    float waveL = (float)Math.Sin(phase) * (0.09f + 0.08f * lvl);
                    float waveR = (float)Math.Cos(phase * 1.15f) * (0.10f + 0.09f * lvl);
                    lPos = new V3(-0.24f - Math.Abs(waveL) * 0.4f, 0.00f + waveL * 0.9f, 0.36f + Math.Abs(waveL) * 0.45f);
                    rPos = new V3(0.24f + Math.Abs(waveR) * 0.4f, 0.02f + waveR * 0.9f, 0.38f + Math.Abs(waveR) * 0.45f);
                    lRoll = -28f + waveL * 80f;
                    rRoll = 28f - waveR * 80f;
                    break;
                }
        }

        lHandPos = new V3(
            Math.Clamp(lPos.x, -0.52f, 0.52f),
            Math.Clamp(lPos.y, -0.22f, 0.42f),
            Math.Clamp(lPos.z, 0.18f, 0.56f));
        rHandPos = new V3(
            Math.Clamp(rPos.x, -0.52f, 0.52f),
            Math.Clamp(rPos.y, -0.22f, 0.42f),
            Math.Clamp(rPos.z, 0.18f, 0.56f));
        lHandRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(-10f, 12f, lRoll));
        rHandRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(-10f, -12f, rRoll));
    }
}

/// <summary>
/// Tracks the local/target VR player's left and right hands, grip state, and throw velocities
/// so the player can physically grab & move bots or grab & pose their individual arms/hands.
/// </summary>
public sealed class BotGrabCoordinator
{
    private enum HoldKind
    {
        None = 0,
        BotBody = 1,
        BotLeftHand = 2,
        BotRightHand = 3,
        BotHead = 4
    }

    private struct PosSample
    {
        public double Time;
        public V3 Pos;
    }

    private sealed class HandTracker
    {
        public bool GripHeld;
        public V3 WorldPos;
        public Q4 WorldRot = RigMath.Identity;
        public V3 Velocity;
        public readonly List<PosSample> Samples = new();

        public void Update(double now, V3 pos, Q4 rot, int gripDigit)
        {
            WorldPos = pos;
            WorldRot = RigMath.Normalize(rot);

            // Hysteresis prevents accidental flicker right near the grip analog midpoint while allowing light squeezes.
            if (!GripHeld && gripDigit >= 4) GripHeld = true;
            else if (GripHeld && gripDigit < 2) GripHeld = false;

            Samples.Add(new PosSample { Time = now, Pos = pos });
            while (Samples.Count > 16 || (Samples.Count > 2 && now - Samples[0].Time > 0.14))
                Samples.RemoveAt(0);

            if (Samples.Count >= 2)
            {
                PosSample first = Samples[0];
                PosSample last = Samples[Samples.Count - 1];
                double span = last.Time - first.Time;
                if (span > 0.012)
                {
                    float vx = (float)((last.Pos.x - first.Pos.x) / span);
                    float vy = (float)((last.Pos.y - first.Pos.y) / span);
                    float vz = (float)((last.Pos.z - first.Pos.z) / span);
                    float spd = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
                    if (spd > 24f)
                    {
                        float s = 24f / spd;
                        vx *= s; vy *= s; vz *= s;
                    }
                    Velocity = new V3(vx, vy, vz);
                    return;
                }
            }
            Velocity = default;
        }

        public void Reset()
        {
            GripHeld = false;
            Velocity = default;
            Samples.Clear();
        }
    }

    private sealed class HandHold
    {
        public HoldKind Kind;
        public int BotSlot = -1;
        public V3 GrabLocalPosOffset;
        public Q4 GrabLocalRotOffset = RigMath.Identity;
        public bool SnappedOnce;

        public void Clear()
        {
            Kind = HoldKind.None;
            BotSlot = -1;
            GrabLocalPosOffset = default;
            GrabLocalRotOffset = RigMath.Identity;
            SnappedOnce = false;
        }
    }

    private const float HandGrabRadius = 0.28f;
    private const float HeadGrabRadius = 0.28f;
    private const float BodyGrabRadius = 0.85f;

    public Action<int> OnNeckSnapped;

    private sealed class PlayerGrabber
    {
        public int Key;
        public string Label = "";
        public readonly HandTracker LeftHand = new();
        public readonly HandTracker RightHand = new();
        public readonly HandHold LeftHold = new();
        public readonly HandHold RightHold = new();
        public bool TwoHandHeadActive;
        public int TwoHandHeadSlot = -1;
        public V3 TwoHandInitLocalSpan;
        public Q4 TwoHandInitHeadRot = RigMath.Identity;
        public bool TwoHandSnappedOnce;
    }

    private readonly object gate = new();
    private readonly Dictionary<int, PlayerGrabber> grabbers = new();
    private bool hasPrevBody;
    private double prevBodyTime;
    private float prevBodyY;
    private bool hasFloorEstimate;
    private float estimatedFloorY = 11.9f;

    public float EstimatedFloorY
    {
        get { lock (gate) return estimatedFloorY; }
    }

    public bool HasFloorEstimate
    {
        get { lock (gate) return hasFloorEstimate; }
    }

    public void Clear()
    {
        lock (gate)
        {
            foreach (var g in grabbers.Values)
            {
                g.LeftHand.Reset();
                g.RightHand.Reset();
                g.LeftHold.Clear();
                g.RightHold.Clear();
                g.TwoHandHeadActive = false;
                g.TwoHandHeadSlot = -1;
                g.TwoHandSnappedOnce = false;
            }
            grabbers.Clear();
            hasPrevBody = false;
            hasFloorEstimate = false;
            estimatedFloorY = 11.9f;
        }
    }

    public float GetFloorY(BotState state)
    {
        if (state == null) return 11.9f;
        lock (gate)
        {
            return (state.autoFloorY && hasFloorEstimate) ? estimatedFloorY : state.floorY;
        }
    }

    private PlayerGrabber GetOrCreateGrabber(int key, string label)
    {
        if (!grabbers.TryGetValue(key, out var g))
        {
            g = new PlayerGrabber { Key = key, Label = label ?? "" };
            grabbers[key] = g;
        }
        else if (!string.IsNullOrEmpty(label))
        {
            g.Label = label;
        }
        else if (key == 0)
        {
            g.Label = "";
        }
        return g;
    }

    public void Update(IReadOnlyList<Bot> bots, BotState state, double now, float dt)
    {
        if (bots == null || state == null) return;

        bool grabAny = state.mode != 93 && (state.grabBots || state.grabHands || state.grabHead);
        bool useTarget = state.targetActor > 0 || !string.IsNullOrEmpty(state.targetName) || state.targetAuto;

        RigPose pPose = default;
        int targetResolvedActor = 0;
        bool hasPlayerPose = useTarget &&
            LobbyTracker.TryResolveTarget(state.targetActor, state.targetName, state.targetAuto, now, 0f, out pPose, out targetResolvedActor);

        var botActorNrs = new HashSet<int>();
        for (int i = 0; i < bots.Count; i++)
        {
            int nr = bots[i].ActorNumber;
            if (nr > 0) botActorNrs.Add(nr);
        }

        lock (gate)
        {
            float trackY = 0f;
            bool hasTrackY = false;
            if (state.vrHandsValid && (state.poseValid || Math.Abs(state.pos.x) > 0.001f || Math.Abs(state.pos.z) > 0.001f))
            {
                trackY = state.poseValid ? state.bodyPos.y : state.pos.y;
                hasTrackY = true;
            }
            else if (hasPlayerPose)
            {
                trackY = pPose.BodyPos.y;
                hasTrackY = true;
            }

            if (hasTrackY)
            {
                if (!hasFloorEstimate)
                {
                    estimatedFloorY = trackY;
                    hasFloorEstimate = true;
                }
                else if (hasPrevBody)
                {
                    double bodyDt = now - prevBodyTime;
                    if (bodyDt > 0.01)
                    {
                        float velY = (float)((trackY - prevBodyY) / bodyDt);
                        if (Math.Abs(velY) < 0.4f)
                            estimatedFloorY = trackY;
                    }
                }
                prevBodyY = trackY;
                prevBodyTime = now;
                hasPrevBody = true;
            }

            bool punchMode = state.mode == 102 || HasSlotPunchMode(state);
            if (!grabAny && !punchMode)
            {
                foreach (var g in grabbers.Values)
                {
                    ReleaseHold(bots, g, g.LeftHold, g.RightHold, false, default, 0f);
                    ReleaseHold(bots, g, g.RightHold, g.LeftHold, false, default, 0f);
                    g.LeftHand.Reset();
                    g.RightHand.Reset();
                    g.TwoHandHeadActive = false;
                    g.TwoHandHeadSlot = -1;
                }
                grabbers.Clear();
                return;
            }
            if (!grabAny)
            {
                foreach (var g in grabbers.Values)
                {
                    ReleaseHold(bots, g, g.LeftHold, g.RightHold, false, default, 0f);
                    ReleaseHold(bots, g, g.RightHold, g.LeftHold, false, default, 0f);
                    g.TwoHandHeadActive = false;
                    g.TwoHandHeadSlot = -1;
                }
            }

            var activeKeys = new HashSet<int>();
            var orderedGrabbers = new List<PlayerGrabber>();

            // Priority A: Direct local VR player hands from YellowBotMenu.
            if (state.vrHandsValid)
            {
                var localG = GetOrCreateGrabber(0, "");
                localG.LeftHand.Update(now, state.vrLHandPos, state.vrLHandRot, state.vrLeftGrab ? 9 : 0);
                localG.RightHand.Update(now, state.vrRHandPos, state.vrRHandRot, state.vrRightGrab ? 9 : 0);
                activeKeys.Add(0);
                orderedGrabbers.Add(localG);
            }
            // Priority B: Selected target player via LobbyTracker when standalone (no direct VR stream).
            else if (hasPlayerPose && targetResolvedActor > 0 && !botActorNrs.Contains(targetResolvedActor))
            {
                var targetG = GetOrCreateGrabber(targetResolvedActor, "");
                UpdateGrabberFromRigPose(targetG, now, pPose);
                activeKeys.Add(targetResolvedActor);
                orderedGrabbers.Add(targetG);
            }

            // Priority C: All other non-bot players in the Photon lobby when allowOthersGrab is enabled.
            if (state.allowOthersGrab)
            {
                // Direct live Unity world hand transforms streamed from VRRigCache.ActiveRigs at 30 Hz.
                if (state.remoteGrabbers != null)
                {
                    for (int i = 0; i < state.remoteGrabbers.Length; i++)
                    {
                        var rp = state.remoteGrabbers[i];
                        if (rp == null || rp.actorNr <= 0 || botActorNrs.Contains(rp.actorNr) || activeKeys.Contains(rp.actorNr))
                            continue;
                        if (state.vrHandsValid && state.localActorNr > 0 && rp.actorNr == state.localActorNr)
                            continue;

                        string nick = string.IsNullOrEmpty(rp.name) ? $"Player #{rp.actorNr}" : rp.name;
                        var otherG = GetOrCreateGrabber(rp.actorNr, nick);
                        otherG.LeftHand.Update(now, rp.lPos, rp.lRot, rp.leftGrab ? 9 : 0);
                        otherG.RightHand.Update(now, rp.rPos, rp.rRot, rp.rightGrab ? 9 : 0);
                        activeKeys.Add(rp.actorNr);
                        orderedGrabbers.Add(otherG);
                    }
                }

                // Fallback: Photon PUN VRRig serialization history for any player not already covered above.
                var lobbyPoses = LobbyTracker.GetAllNonBotLatestPoses(now, 5.0);
                for (int i = 0; i < lobbyPoses.Count; i++)
                {
                    var (actorNr, nick, pose) = lobbyPoses[i];
                    if (actorNr <= 0 || botActorNrs.Contains(actorNr) || activeKeys.Contains(actorNr))
                        continue;
                    if (state.vrHandsValid && state.localActorNr > 0 && actorNr == state.localActorNr)
                        continue;

                    var otherG = GetOrCreateGrabber(actorNr, nick);
                    UpdateGrabberFromRigPose(otherG, now, pose);
                    activeKeys.Add(actorNr);
                    orderedGrabbers.Add(otherG);
                }
            }

            // Clean up any disconnected / disallowed / stale grabbers cleanly.
            if (grabbers.Count > activeKeys.Count)
            {
                var toRemove = new List<int>();
                foreach (int k in grabbers.Keys)
                {
                    if (!activeKeys.Contains(k)) toRemove.Add(k);
                }
                for (int i = 0; i < toRemove.Count; i++)
                {
                    int k = toRemove[i];
                    if (grabbers.TryGetValue(k, out var stale))
                    {
                        ReleaseHold(bots, stale, stale.LeftHold, stale.RightHold, false, default, 0f);
                        ReleaseHold(bots, stale, stale.RightHold, stale.LeftHold, false, default, 0f);
                        stale.LeftHand.Reset();
                        stale.RightHand.Reset();
                        grabbers.Remove(k);
                    }
                }
            }

            for (int i = 0; i < orderedGrabbers.Count; i++)
            {
                var g = orderedGrabbers[i];
                if (grabAny)
                {
                    ProcessHand(bots, state, g, g.LeftHand, g.LeftHold, g.RightHold);
                    ProcessHand(bots, state, g, g.RightHand, g.RightHold, g.LeftHold);

                    if (state.grabHead &&
                        g.LeftHold.Kind == HoldKind.BotHead &&
                        g.RightHold.Kind == HoldKind.BotHead &&
                        g.LeftHold.BotSlot == g.RightHold.BotSlot &&
                        g.LeftHand.GripHeld &&
                        g.RightHand.GripHeld)
                    {
                        Bot headBot = FindBotBySlot(bots, g.LeftHold.BotSlot);
                        if (headBot != null)
                            ApplyTwoHandHeadTwist(g, headBot);
                    }
                    else
                    {
                        g.TwoHandHeadActive = false;
                        g.TwoHandHeadSlot = -1;
                    }
                }
                if (punchMode)
                {
                    ProcessImpulseHand(bots, state, g.LeftHand, now);
                    ProcessImpulseHand(bots, state, g.RightHand, now);
                }
            }
        }
    }

    private static bool HasSlotPunchMode(BotState state)
    {
        if (state?.slotOverrides == null) return false;
        for (int i = 0; i < state.slotOverrides.Length; i++)
        {
            var ov = state.slotOverrides[i];
            if (ov != null && ov.enabled && ov.action == 104) return true;
        }
        return false;
    }

    private static void ProcessImpulseHand(IReadOnlyList<Bot> bots, BotState state, HandTracker hand, double now)
    {
        if (hand == null) return;
        float vx = hand.Velocity.x, vy = hand.Velocity.y, vz = hand.Velocity.z;
        float handSpeed = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
        if (!float.IsFinite(handSpeed) || handSpeed < 1.15f) return;

        float strength = Math.Clamp(state.punchStrength <= 0.05f ? 1.8f : state.punchStrength, 0.5f, 10.0f);
        float maxLaunch = Math.Clamp(Math.Max(25f, 12f * strength), 25f, 45f);
        V3 hVelNorm = new(vx / handSpeed, vy / handSpeed, vz / handSpeed);

        for (int i = 0; i < bots.Count; i++)
        {
            var bot = bots[i];
            if (bot == null || !bot.CanReceiveImpulse(now)) continue;
            var eff = Bot.ResolveEffectiveState(state, bot.Slot);
            if (eff == null || eff.mode != 102) continue;

            V3 bp = bot.CurrentPos;
            V3 headCenter = new(bp.x, bp.y + 0.25f, bp.z);
            if (BotPosePhysics.Distance(hand.WorldPos, bp) > 0.62f &&
                BotPosePhysics.Distance(hand.WorldPos, headCenter) > 0.52f)
                continue;

            V3 push = new(bp.x - hand.WorldPos.x, bp.y - hand.WorldPos.y, bp.z - hand.WorldPos.z);
            float pLen = (float)Math.Sqrt(push.x * push.x + push.y * push.y + push.z * push.z);
            V3 pNorm = pLen > 0.001f ? new V3(push.x / pLen, push.y / pLen, push.z / pLen) : hVelNorm;

            float lift = Math.Clamp(0.24f + handSpeed * 0.045f, 0.24f, 0.58f);
            V3 rawDir = new(
                0.65f * hVelNorm.x + 0.35f * pNorm.x,
                0.65f * hVelNorm.y + 0.35f * pNorm.y + lift,
                0.65f * hVelNorm.z + 0.35f * pNorm.z);
            float dLen = (float)Math.Sqrt(rawDir.x * rawDir.x + rawDir.y * rawDir.y + rawDir.z * rawDir.z);
            V3 dir = dLen > 0.001f ? new V3(rawDir.x / dLen, rawDir.y / dLen, rawDir.z / dLen) : new V3(0f, 1f, 0f);

            float launchSpeed = Math.Clamp(handSpeed * strength * 1.45f, 3.8f, maxLaunch);
            bot.ApplyRagdollImpulse(new V3(dir.x * launchSpeed, dir.y * launchSpeed, dir.z * launchSpeed), hand.WorldPos, strength, now);
        }
    }

    private static void UpdateGrabberFromRigPose(PlayerGrabber g, double now, RigPose pose)
    {
        V3 pLWorldPos = BotPosePhysics.LocalToWorldPos(pose.BodyPos, pose.BodyRot, pose.LHandPos);
        Q4 pLWorldRot = BotPosePhysics.LocalToWorldRot(pose.BodyRot, pose.LHandRot);
        V3 pRWorldPos = BotPosePhysics.LocalToWorldPos(pose.BodyPos, pose.BodyRot, pose.RHandPos);
        Q4 pRWorldRot = BotPosePhysics.LocalToWorldRot(pose.BodyRot, pose.RHandRot);

        g.LeftHand.Update(now, pLWorldPos, pLWorldRot, BotPosePhysics.GetLeftGripDigit(pose.HandPosition));
        g.RightHand.Update(now, pRWorldPos, pRWorldRot, BotPosePhysics.GetRightGripDigit(pose.HandPosition));
    }

    private bool IsPartHeldByOther(PlayerGrabber self, int botSlot, HoldKind kind)
    {
        foreach (var g in grabbers.Values)
        {
            if (kind == HoldKind.BotHead && ReferenceEquals(g, self)) continue;
            if ((g.LeftHold.Kind == kind && g.LeftHold.BotSlot == botSlot) ||
                (g.RightHold.Kind == kind && g.RightHold.BotSlot == botSlot))
                return true;
        }
        return false;
    }

    private static string GrabWhoPrefix(PlayerGrabber g) =>
        (g == null || string.IsNullOrEmpty(g.Label)) ? "" : g.Label + " ";

    private void ApplyTwoHandHeadTwist(PlayerGrabber g, Bot bot)
    {
        Q4 invBody = RigMath.Conjugate(RigMath.Normalize(bot.CurrentBodyRot));
        V3 worldSpan = new(
            g.RightHand.WorldPos.x - g.LeftHand.WorldPos.x,
            g.RightHand.WorldPos.y - g.LeftHand.WorldPos.y,
            g.RightHand.WorldPos.z - g.LeftHand.WorldPos.z);
        float lenSq = worldSpan.x * worldSpan.x + worldSpan.y * worldSpan.y + worldSpan.z * worldSpan.z;
        if (lenSq < 1e-4f) return;
        V3 curLocalSpan = RigMath.Rotate(invBody, worldSpan);

        if (!g.TwoHandHeadActive || g.TwoHandHeadSlot != bot.Slot)
        {
            g.TwoHandHeadActive = true;
            g.TwoHandHeadSlot = bot.Slot;
            g.TwoHandInitLocalSpan = curLocalSpan;
            g.TwoHandInitHeadRot = bot.CurrentHeadRot;
            g.TwoHandSnappedOnce = false;
            return;
        }

        Q4 deltaTwist = FromToRotation(g.TwoHandInitLocalSpan, curLocalSpan);
        Q4 newHead = RigMath.Normalize(RigMath.Mul(deltaTwist, g.TwoHandInitHeadRot));
        bot.ApplyGrabbedHeadPose(newHead);

        float dot = Math.Abs(g.TwoHandInitHeadRot.x * newHead.x + g.TwoHandInitHeadRot.y * newHead.y + g.TwoHandInitHeadRot.z * newHead.z + g.TwoHandInitHeadRot.w * newHead.w);
        if (!g.TwoHandSnappedOnce && dot < 0.74f) // > ~85 deg sudden twist
        {
            g.TwoHandSnappedOnce = true;
            Log.Write($"[grab] {GrabWhoPrefix(g)}SNAPPED Bot {bot.Slot} neck!");
            OnNeckSnapped?.Invoke(bot.Slot);
        }
    }

    internal static Q4 FromToRotation(V3 from, V3 to)
    {
        float fm = (float)Math.Sqrt(from.x * from.x + from.y * from.y + from.z * from.z);
        float tm = (float)Math.Sqrt(to.x * to.x + to.y * to.y + to.z * to.z);
        if (fm < 1e-5f || tm < 1e-5f) return RigMath.Identity;
        V3 a = new(from.x / fm, from.y / fm, from.z / fm);
        V3 b = new(to.x / tm, to.y / tm, to.z / tm);
        float dot = a.x * b.x + a.y * b.y + a.z * b.z;
        if (dot > 0.9999f) return RigMath.Identity;
        if (dot < -0.9999f)
        {
            V3 ortho = Math.Abs(a.y) < 0.85f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f);
            return RigMath.Normalize(new Q4 { x = ortho.x, y = ortho.y, z = ortho.z, w = 0f });
        }
        V3 cr = new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        return RigMath.Normalize(new Q4 { x = cr.x, y = cr.y, z = cr.z, w = 1f + dot });
    }

    private static Bot FindBotBySlot(IReadOnlyList<Bot> bots, int slot)
    {
        for (int i = 0; i < bots.Count; i++)
        {
            if (bots[i].Slot == slot) return bots[i];
        }
        return null;
    }

    private static void ReleaseHold(IReadOnlyList<Bot> bots, PlayerGrabber g, HandHold hold, HandHold otherHold, bool throwPhysics, V3 handVel, float throwStrength)
    {
        if (hold.Kind == HoldKind.None) return;
        string who = GrabWhoPrefix(g);
        Bot bot = FindBotBySlot(bots, hold.BotSlot);
        if (bot != null)
        {
            switch (hold.Kind)
            {
                case HoldKind.BotBody:
                    bot.ReleaseBodyGrab(throwPhysics, handVel, throwStrength);
                    Log.Write($"[grab] {who}released Bot {bot.Slot} body (throw={(throwPhysics ? "ON" : "OFF")})");
                    break;
                case HoldKind.BotLeftHand:
                    bot.ReleaseHandGrab(true);
                    Log.Write($"[grab] {who}released Bot {bot.Slot} left hand");
                    break;
                case HoldKind.BotRightHand:
                    bot.ReleaseHandGrab(false);
                    Log.Write($"[grab] {who}released Bot {bot.Slot} right hand");
                    break;
                case HoldKind.BotHead:
                    if (otherHold == null || otherHold.Kind != HoldKind.BotHead || otherHold.BotSlot != hold.BotSlot)
                    {
                        bot.ReleaseHeadGrab();
                        Log.Write($"[grab] {who}released Bot {bot.Slot} head/neck");
                    }
                    break;
            }
        }
        hold.Clear();
    }

    private void ProcessHand(IReadOnlyList<Bot> bots, BotState state, PlayerGrabber g, HandTracker hand, HandHold hold, HandHold otherHold)
    {
        if (hold.Kind != HoldKind.None)
        {
            Bot heldBot = FindBotBySlot(bots, hold.BotSlot);
            bool allowHold = heldBot != null &&
                             ((hold.Kind == HoldKind.BotBody && state.grabBots) ||
                              (hold.Kind == HoldKind.BotHead && state.grabHead) ||
                              ((hold.Kind == HoldKind.BotLeftHand || hold.Kind == HoldKind.BotRightHand) && state.grabHands));

            if (!allowHold)
            {
                ReleaseHold(bots, g, hold, otherHold, false, default, 0f);
                return;
            }

            if (hand.GripHeld)
            {
                bool deferTwoHandHead = hold.Kind == HoldKind.BotHead &&
                                        otherHold.Kind == HoldKind.BotHead &&
                                        otherHold.BotSlot == hold.BotSlot &&
                                        (ReferenceEquals(hand, g.RightHand) || g.LeftHand.GripHeld);
                if (!deferTwoHandHead)
                    ApplyHoldPose(heldBot, g, hand, hold);
            }
            else
            {
                ReleaseHold(bots, g, hold, otherHold, state.throwPhysics, hand.Velocity, state.throwStrength);
            }
            return;
        }

        if (!hand.GripHeld) return;

        Bot bestHeadBot = null;
        float bestHeadDist = HeadGrabRadius;
        if (state.grabHead)
        {
            for (int i = 0; i < bots.Count; i++)
            {
                Bot b = bots[i];
                if (IsPartHeldByOther(g, b.Slot, HoldKind.BotHead)) continue;
                float d = BotPosePhysics.Distance(hand.WorldPos, b.GetWorldHeadPos());
                if (d <= bestHeadDist)
                {
                    bestHeadDist = d;
                    bestHeadBot = b;
                }
            }
        }

        Bot bestHandBot = null;
        bool bestIsLeft = false;
        float bestHandDist = HandGrabRadius;

        if (state.grabHands)
        {
            for (int i = 0; i < bots.Count; i++)
            {
                Bot b = bots[i];
                for (int side = 0; side < 2; side++)
                {
                    bool isLeft = side == 0;
                    HoldKind kind = isLeft ? HoldKind.BotLeftHand : HoldKind.BotRightHand;
                    if (otherHold.Kind == kind && otherHold.BotSlot == b.Slot) continue;
                    if (IsPartHeldByOther(g, b.Slot, kind)) continue;

                    float d = BotPosePhysics.Distance(hand.WorldPos, b.GetWorldHandPos(isLeft));
                    if (d <= bestHandDist)
                    {
                        bestHandDist = d;
                        bestHandBot = b;
                        bestIsLeft = isLeft;
                    }
                }
            }
        }

        Bot bestBodyBot = null;
        float bestBodyDist = BodyGrabRadius;

        if (state.grabBots)
        {
            for (int i = 0; i < bots.Count; i++)
            {
                Bot b = bots[i];
                if (otherHold.Kind == HoldKind.BotBody && otherHold.BotSlot == b.Slot) continue;
                if (IsPartHeldByOther(g, b.Slot, HoldKind.BotBody)) continue;

                float dRoot = BotPosePhysics.Distance(hand.WorldPos, b.CurrentPos);
                float dCenter = BotPosePhysics.Distance(hand.WorldPos, b.GetWorldBodyCenter());
                float d = Math.Min(dRoot, dCenter);
                if (!state.grabHead)
                    d = Math.Min(d, BotPosePhysics.Distance(hand.WorldPos, b.GetWorldHeadPos()));
                if (d <= bestBodyDist)
                {
                    bestBodyDist = d;
                    bestBodyBot = b;
                }
            }
        }

        string who = GrabWhoPrefix(g);

        // Priority 1: Grab head to twist / snap neck when reaching directly onto bot's head.
        if (bestHeadBot != null &&
            (bestHandBot == null || bestHeadDist <= bestHandDist) &&
            (bestBodyBot == null || bestHeadDist <= bestBodyDist * 0.85f))
        {
            Q4 headWorldRot = BotPosePhysics.LocalToWorldRot(bestHeadBot.CurrentBodyRot, bestHeadBot.CurrentHeadRot);
            hold.Kind = HoldKind.BotHead;
            hold.BotSlot = bestHeadBot.Slot;
            hold.GrabLocalRotOffset = RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(hand.WorldRot), headWorldRot));
            hold.SnappedOnce = false;
            bestHeadBot.BeginHeadGrab();
            if (!(otherHold.Kind == HoldKind.BotHead && otherHold.BotSlot == bestHeadBot.Slot))
                ApplyHoldPose(bestHeadBot, g, hand, hold);
            Log.Write($"[grab] {who}grabbed Bot {bestHeadBot.Slot} head/neck");
            return;
        }

        // Priority 2: Grab hand/arm unless clearly grabbing torso.
        bool pickHand = bestHandBot != null && (!state.grabBots || bestBodyBot == null || bestHandDist <= bestBodyDist * 0.70f);
        if (pickHand)
        {
            hold.Kind = bestIsLeft ? HoldKind.BotLeftHand : HoldKind.BotRightHand;
            hold.BotSlot = bestHandBot.Slot;
            bestHandBot.BeginHandGrab(bestIsLeft);
            ApplyHoldPose(bestHandBot, g, hand, hold);
            Log.Write($"[grab] {who}grabbed Bot {bestHandBot.Slot} {(bestIsLeft ? "left" : "right")} hand");
            return;
        }

        if (bestBodyBot != null)
        {
            Q4 invHand = RigMath.Conjugate(hand.WorldRot);
            V3 delta = new(
                bestBodyBot.CurrentPos.x - hand.WorldPos.x,
                bestBodyBot.CurrentPos.y - hand.WorldPos.y,
                bestBodyBot.CurrentPos.z - hand.WorldPos.z);

            hold.Kind = HoldKind.BotBody;
            hold.BotSlot = bestBodyBot.Slot;
            hold.GrabLocalPosOffset = RigMath.Rotate(invHand, delta);
            hold.GrabLocalRotOffset = RigMath.Normalize(RigMath.Mul(invHand, bestBodyBot.CurrentBodyRot));
            bestBodyBot.BeginBodyGrab();
            ApplyHoldPose(bestBodyBot, g, hand, hold);
            Log.Write($"[grab] {who}grabbed Bot {bestBodyBot.Slot} body");
        }
    }

    private void ApplyHoldPose(Bot bot, PlayerGrabber g, HandTracker hand, HandHold hold)
    {
        if (hold.Kind == HoldKind.BotBody)
        {
            V3 worldOffset = RigMath.Rotate(hand.WorldRot, hold.GrabLocalPosOffset);
            V3 newPos = new(hand.WorldPos.x + worldOffset.x, hand.WorldPos.y + worldOffset.y, hand.WorldPos.z + worldOffset.z);
            Q4 newRot = RigMath.Normalize(RigMath.Mul(hand.WorldRot, hold.GrabLocalRotOffset));
            bot.ApplyGrabbedBodyPose(newPos, newRot);
        }
        else if (hold.Kind == HoldKind.BotLeftHand || hold.Kind == HoldKind.BotRightHand)
        {
            bool isLeft = hold.Kind == HoldKind.BotLeftHand;
            V3 bPos = bot.CurrentPos;
            Q4 bRot = bot.CurrentBodyRot;
            V3 localPos = BotPosePhysics.WorldToLocalPos(bPos, bRot, hand.WorldPos);
            Q4 localRot = BotPosePhysics.WorldToLocalRot(bRot, hand.WorldRot);
            bot.ApplyGrabbedHandPose(isLeft, localPos, localRot);
        }
        else if (hold.Kind == HoldKind.BotHead)
        {
            Q4 targetWorldHeadRot = RigMath.Normalize(RigMath.Mul(hand.WorldRot, hold.GrabLocalRotOffset));
            Q4 localHeadRot = BotPosePhysics.WorldToLocalRot(bot.CurrentBodyRot, targetWorldHeadRot);
            bot.ApplyGrabbedHeadPose(localHeadRot);
            if (!hold.SnappedOnce && Math.Abs(localHeadRot.w) < 0.67f) // > ~95 deg twist
            {
                hold.SnappedOnce = true;
                Log.Write($"[grab] {GrabWhoPrefix(g)}SNAPPED Bot {bot.Slot} neck!");
                OnNeckSnapped?.Invoke(bot.Slot);
            }
        }
    }
}

public sealed class BotWalkSimulator
{
    private sealed class WalkLimb
    {
        public readonly bool Left;
        public readonly float PhaseOffset;
        public bool Planted = true;
        public float SwingT;
        public V3 LiftWorld;
        public V3 PlantWorld;
        public V3 Travel;
        public V3 CurrentWorld;
        public bool Placed;

        public WalkLimb(bool left, float phaseOffset)
        {
            Left = left;
            PhaseOffset = phaseOffset;
        }
    }

    private readonly WalkLimb leftLimb = new(true, 0.0f);
    private readonly WalkLimb rightLimb = new(false, 0.5f);
    private bool initialized;
    private float walkPhase;
    private bool wasMoving;
    private float velX;
    private float velZ;
    private float baseY;
    private float smoothYaw;
    private bool hasSmoothYaw;
    private V3 latchedFwd = new(0f, 0f, 1f);
    private V3 latchedTargetPos;
    private bool hasLatchedHeading;
    private float smoothMoveBlend;
    private float smoothLeanPitch;
    private float smoothRollDeg;
    private float smoothTwistDeg;
    private float idleClock;
    // Exact Gorilla Tag VRRig hand VRMap.trackingRotationOffset extracted from level0 & sharedassets0.assets:
    // rigTarget.rotation = controller.rotation * Quaternion.Euler(trackingRotationOffset).
    internal static readonly Q4 LeftHandTrackingOffset = RigMath.FromUnityEulerDeg(-90f, 180f, -20f);
    internal static readonly Q4 RightHandTrackingOffset = RigMath.FromUnityEulerDeg(-90f, 180f, 20f);
    private static readonly Q4 DefaultWalkLHandRot = RigMath.Mul(RigMath.FromUnityEulerDeg(0f, 0f, -90f), LeftHandTrackingOffset);
    private static readonly Q4 DefaultWalkRHandRot = RigMath.Mul(RigMath.FromUnityEulerDeg(0f, 0f, 90f), RightHandTrackingOffset);

    private Q4 curLHandRot = DefaultWalkLHandRot;
    private Q4 curRHandRot = DefaultWalkRHandRot;

    public void Reset()
    {
        initialized = false;
        walkPhase = 0f;
        wasMoving = false;
        velX = 0f;
        velZ = 0f;
        hasSmoothYaw = false;
        hasLatchedHeading = false;
        smoothMoveBlend = 0f;
        smoothLeanPitch = 0f;
        smoothRollDeg = 0f;
        smoothTwistDeg = 0f;
        idleClock = 0f;
        curLHandRot = DefaultWalkLHandRot;
        curRHandRot = DefaultWalkRHandRot;
        ResetLimbs();
    }

    private void ResetLimbs()
    {
        leftLimb.Planted = true;
        leftLimb.SwingT = 0f;
        leftLimb.Placed = false;
        leftLimb.Travel = default;
        rightLimb.Planted = true;
        rightLimb.SwingT = 0f;
        rightLimb.Placed = false;
        rightLimb.Travel = default;
    }

    /// <summary>Computes tight front-facing row offsets directly in front of the target player.</summary>
    public static void ComputeFrontFollowOffset(int slot, int botCount, float radius, float followSpacing, out float frontDist, out float sideDist)
    {
        int n = Math.Max(1, botCount);
        float spacing = Math.Clamp(followSpacing > 0.05f ? followSpacing : 0.52f, 0.35f, 1.50f);
        float baseFront = Math.Clamp(radius * 0.45f, 1.05f, 2.00f);
        const int maxPerRow = 4;
        int row = Math.Max(0, slot) / maxPerRow;
        int col = Math.Max(0, slot) % maxPerRow;
        int rowCount = Math.Min(maxPerRow, Math.Max(1, n - row * maxPerRow));
        sideDist = (col - (rowCount - 1) * 0.5f) * spacing;
        frontDist = baseFront + row * Math.Max(0.56f, spacing * 1.10f);
    }

    public void Step(
        ref V3 pose,
        ref float yaw,
        V3 targetPos,
        V3 targetFwd,
        int slot,
        int botCount,
        float radius,
        float walkSpeed,
        float yOffset,
        float dt,
        out Q4 bodyRot,
        out Q4 headRot,
        out V3 lHandLocalPos,
        out Q4 lHandLocalRot,
        out V3 rHandLocalPos,
        out Q4 rHandLocalRot,
        out bool snapped,
        bool inFront = true,
        float? groundFloorY = null,
        float followSpacing = 0.52f,
        V3? groundNormal = null,
        float? groundSurfaceY = null,
        bool immediateStart = false,
        float? customFollowDist = null)
    {
        snapped = false;
        float stepDt = Math.Clamp(dt, 0.001f, 0.1f);
        int n = Math.Max(1, botCount);

        float fm = (float)Math.Sqrt(targetFwd.x * targetFwd.x + targetFwd.z * targetFwd.z);
        V3 rawFwd = fm > 1e-4f ? new V3(targetFwd.x / fm, 0f, targetFwd.z / fm) : new V3(0f, 0f, 1f);

        if (!hasLatchedHeading)
        {
            latchedFwd = rawFwd;
            latchedTargetPos = targetPos;
            hasLatchedHeading = true;
        }
        else
        {
            float mdx = targetPos.x - latchedTargetPos.x;
            float mdz = targetPos.z - latchedTargetPos.z;
            float movedSq = mdx * mdx + mdz * mdz;
            float fwdDot = rawFwd.x * latchedFwd.x + rawFwd.z * latchedFwd.z;
            if (movedSq > 0.09f || fwdDot < 0.72f)
            {
                float blend = 1f - (float)Math.Exp(-6.0 * stepDt);
                float bx = latchedFwd.x + (rawFwd.x - latchedFwd.x) * blend;
                float bz = latchedFwd.z + (rawFwd.z - latchedFwd.z) * blend;
                float bm = (float)Math.Sqrt(bx * bx + bz * bz);
                if (bm > 1e-4f)
                    latchedFwd = new V3(bx / bm, 0f, bz / bm);
                latchedTargetPos = targetPos;
            }
        }

        V3 fwd = inFront ? latchedFwd : rawFwd;
        V3 right = new(fwd.z, 0f, -fwd.x);

        ComputeFrontFollowOffset(slot, n, radius, followSpacing, out float followDist, out float spread);
        if (customFollowDist.HasValue)
            followDist = customFollowDist.Value;
        float sign = inFront ? 1f : -1f;
        V3 dest = new(
            targetPos.x + fwd.x * (followDist * sign) + right.x * spread,
            groundFloorY.HasValue ? groundFloorY.Value : (targetPos.y + yOffset),
            targetPos.z + fwd.z * (followDist * sign) + right.z * spread);

        if (!initialized)
        {
            float snapDx = dest.x - pose.x;
            float snapDz = dest.z - pose.z;
            if (snapDx * snapDx + snapDz * snapDz > 256f)
            {
                pose = dest;
                snapped = true;
            }
            baseY = groundFloorY ?? dest.y;
            if (Math.Abs(pose.y - baseY) > 0.75f)
                pose.y = baseY;
            smoothYaw = yaw;
            hasSmoothYaw = true;
            initialized = true;
            ResetLimbs();
        }
        else
        {
            float ddx = dest.x - pose.x;
            float ddz = dest.z - pose.z;
            float snapLimit = Math.Max(16f, radius * 4f);
            if (ddx * ddx + ddz * ddz > snapLimit * snapLimit)
            {
                pose = dest;
                baseY = dest.y;
                velX = 0f;
                velZ = 0f;
                snapped = true;
                ResetLimbs();
            }
        }

        float dx = dest.x - pose.x;
        float dz = dest.z - pose.z;
        float dist = (float)Math.Sqrt(dx * dx + dz * dz);

        float startThreshold = immediateStart ? 0.14f : 0.32f;
        bool shouldMove = wasMoving ? dist > 0.16f : dist > startThreshold;
        bool sprint = shouldMove && dist > 4.0f;
        float baseSpd = Math.Max(1.5f, walkSpeed);
        float maxSpd = baseSpd * (immediateStart ? (sprint ? 1.25f : 1.05f) : (sprint ? 1.15f : 0.90f));

        if (shouldMove && dist > 0.001f)
        {
            float slowRadius = 1.1f;
            float ramp = dist < slowRadius ? Math.Clamp(dist / slowRadius, 0.25f, 1f) : 1f;
            float wantVx = (dx / dist) * maxSpd * ramp;
            float wantVz = (dz / dist) * maxSpd * ramp;
            float accelRate = immediateStart ? 24.0f : 18.0f;
            float accel = 1f - (float)Math.Exp(-accelRate * stepDt);
            velX += (wantVx - velX) * accel;
            velZ += (wantVz - velZ) * accel;
        }
        else
        {
            float brake = 1f - (float)Math.Exp(-12.0 * stepDt);
            velX *= (1f - brake);
            velZ *= (1f - brake);
            if (Math.Abs(velX) < 0.02f) velX = 0f;
            if (Math.Abs(velZ) < 0.02f) velZ = 0f;
        }

        pose.x += velX * stepDt;
        pose.z += velZ * stepDt;
        float yBlend = 1f - (float)Math.Exp(-10.0 * stepDt);
        baseY += (dest.y - baseY) * yBlend;

        float speed = (float)Math.Sqrt(velX * velX + velZ * velZ);
        bool moving = speed > 0.15f;

        // Smoothly steer body yaw along travel direction while walking, or toward target when stopped.
        float wantYaw = yaw;
        if (moving)
        {
            wantYaw = (float)(Math.Atan2(velX, velZ) * 180.0 / Math.PI);
        }
        else
        {
            float lx = targetPos.x - pose.x;
            float lz = targetPos.z - pose.z;
            if (lx * lx + lz * lz > 0.0025f)
                wantYaw = (float)(Math.Atan2(lx, lz) * 180.0 / Math.PI);
        }

        StepGaitAndPose(
            ref pose, ref yaw, wantYaw, speed, moving, sprint,
            targetPos, lookAtTarget: true, stepDt,
            out bodyRot, out headRot, out lHandLocalPos, out lHandLocalRot, out rHandLocalPos, out rHandLocalRot,
            groundNormal, groundSurfaceY);
    }

    /// <summary>Drives WalkSim knuckle-walk along an arbitrary world direction (for Joystick WalkSim & WalkSim Flee Away).</summary>
    public void StepManualDirection(
        ref V3 pose,
        ref float yaw,
        V3 moveDirWorld,
        float throttle01,
        float floorY,
        float walkSpeed,
        float dt,
        out Q4 bodyRot,
        out Q4 headRot,
        out V3 lHandLocalPos,
        out Q4 lHandLocalRot,
        out V3 rHandLocalPos,
        out Q4 rHandLocalRot,
        V3? groundNormal = null,
        float? groundSurfaceY = null)
    {
        float stepDt = Math.Clamp(dt, 0.001f, 0.1f);
        if (!initialized)
        {
            baseY = floorY;
            if (Math.Abs(pose.y - baseY) > 0.75f)
                pose.y = baseY;
            smoothYaw = yaw;
            hasSmoothYaw = true;
            initialized = true;
            ResetLimbs();
        }

        float th = Math.Clamp(throttle01, 0f, 1f);
        float dm = (float)Math.Sqrt(moveDirWorld.x * moveDirWorld.x + moveDirWorld.z * moveDirWorld.z);
        bool sprint = th > 0.85f && dm > 0.001f;
        if (th >= 0.05f && dm > 0.001f)
        {
            float baseSpd = Math.Max(1.5f, walkSpeed);
            float maxSpd = baseSpd * (sprint ? 1.05f : 0.75f) * th;
            float wantVx = (moveDirWorld.x / dm) * maxSpd;
            float wantVz = (moveDirWorld.z / dm) * maxSpd;
            float accel = 1f - (float)Math.Exp(-10.0 * stepDt);
            velX += (wantVx - velX) * accel;
            velZ += (wantVz - velZ) * accel;
        }
        else
        {
            float brake = 1f - (float)Math.Exp(-12.0 * stepDt);
            velX *= (1f - brake);
            velZ *= (1f - brake);
            if (Math.Abs(velX) < 0.02f) velX = 0f;
            if (Math.Abs(velZ) < 0.02f) velZ = 0f;
        }

        pose.x += velX * stepDt;
        pose.z += velZ * stepDt;
        float yBlend = 1f - (float)Math.Exp(-10.0 * stepDt);
        baseY += (floorY - baseY) * yBlend;

        float speed = (float)Math.Sqrt(velX * velX + velZ * velZ);
        bool moving = speed > 0.15f;
        float wantYaw = moving
            ? (float)(Math.Atan2(velX, velZ) * 180.0 / Math.PI)
            : (dm > 0.001f && th >= 0.05f ? (float)(Math.Atan2(moveDirWorld.x, moveDirWorld.z) * 180.0 / Math.PI) : yaw);

        StepGaitAndPose(
            ref pose, ref yaw, wantYaw, speed, moving, sprint,
            default, lookAtTarget: false, stepDt,
            out bodyRot, out headRot, out lHandLocalPos, out lHandLocalRot, out rHandLocalPos, out rHandLocalRot,
            groundNormal, groundSurfaceY);
    }

    private void StepGaitAndPose(
        ref V3 pose,
        ref float yaw,
        float wantYaw,
        float speed,
        bool moving,
        bool sprint,
        V3 targetPos,
        bool lookAtTarget,
        float stepDt,
        out Q4 bodyRot,
        out Q4 headRot,
        out V3 lHandLocalPos,
        out Q4 lHandLocalRot,
        out V3 rHandLocalPos,
        out Q4 rHandLocalRot,
        V3? groundNormal = null,
        float? groundSurfaceY = null)
    {
        if (!hasSmoothYaw)
        {
            smoothYaw = wantYaw;
            hasSmoothYaw = true;
        }
        else
        {
            float deltaYaw = wantYaw - smoothYaw;
            while (deltaYaw > 180f) deltaYaw -= 360f;
            while (deltaYaw < -180f) deltaYaw += 360f;
            float turnAlpha = 1f - (float)Math.Exp(-10.0 * stepDt);
            smoothYaw += deltaYaw * turnAlpha;
        }
        yaw = smoothYaw;
        idleClock += stepDt;

        float blendAlpha = 1f - (float)Math.Exp(-9.0 * stepDt);
        float targetMoveBlend = moving ? Math.Clamp(speed / 3.5f, 0.35f, 1f) : 0f;
        smoothMoveBlend += (targetMoveBlend - smoothMoveBlend) * blendAlpha;

        // Matched to ii's Stupid Menu WalkSimulator (Movement.cs:1171-1173).
        float stride = sprint ? 1.80f : 1.00f;
        float duty = sprint ? 0.45f : 0.65f;
        float stepHeight = sprint ? 0.22f : 0.12f;

        V3 gNorm = new(0f, 1f, 0f);
        if (groundNormal.HasValue)
        {
            V3 gn = groundNormal.Value;
            float gm = (float)Math.Sqrt(gn.x * gn.x + gn.y * gn.y + gn.z * gn.z);
            if (gm > 0.1f && gn.y > 0.25f)
                gNorm = new V3(gn.x / gm, gn.y / gm, gn.z / gm);
        }

        float floorSurfY = groundSurfaceY ?? (baseY - 0.56f);
        if (groundSurfaceY.HasValue && baseY < floorSurfY + 0.36f)
            baseY = floorSurfY + 0.36f;

        V3 uprightPos = new(pose.x, baseY, pose.z);
        Q4 facingRot = RigMath.FromYawDeg(yaw);

        V3 HandDefaultWorld(bool isLeft)
        {
            // Idle resting hand matches ii's Stupid Menu WalkHandDefault (head - 0.45 = rig - 0.30).
            // While moving, knuckles plant directly on the physical ground surface (floorSurfY + 0.04f).
            float idleY = baseY - 0.30f;
            float plantedY = floorSurfY + 0.04f;
            float reachY = idleY + (plantedY - idleY) * smoothMoveBlend;
            float idleBreath = (1f - smoothMoveBlend) * 0.012f * (float)Math.Sin(idleClock * 1.9f + (isLeft ? 0f : 0.7f));
            float forwardReach = 0.20f + 0.04f * smoothMoveBlend;
            V3 local = new(isLeft ? -0.25f : 0.25f, 0f, forwardReach);
            V3 horiz = BotPosePhysics.LocalToWorldPos(uprightPos, facingRot, local);
            return new V3(horiz.x, reachY + idleBreath, horiz.z);
        }

        V3 ClampHandWorld(V3 w)
        {
            float hx = w.x - uprightPos.x;
            float hz = w.z - uprightPos.z;
            float hLen = (float)Math.Sqrt(hx * hx + hz * hz);
            if (hLen > 0.72f)
            {
                float k = 0.72f / hLen;
                hx *= k;
                hz *= k;
            }
            float minY = floorSurfY;
            float maxY = Math.Max(minY, uprightPos.y - 0.08f);
            return new V3(uprightPos.x + hx, Math.Clamp(w.y, minY, maxY), uprightPos.z + hz);
        }

        // Plant both hands at resting spots on first active tick.
        WalkLimb[] limbs = { leftLimb, rightLimb };
        if (!leftLimb.Placed && !rightLimb.Placed)
        {
            foreach (var limb in limbs)
            {
                V3 defW = HandDefaultWorld(limb.Left);
                limb.Planted = true;
                limb.SwingT = 0f;
                limb.PlantWorld = defW;
                limb.LiftWorld = defW;
                limb.CurrentWorld = defW;
                limb.Placed = true;
            }
        }

        if (moving)
        {
            V3 travel = new(velX / speed, 0f, velZ / speed);
            if (!wasMoving)
            {
                WalkLimb swinging = !leftLimb.Planted ? leftLimb : (!rightLimb.Planted ? rightLimb : null);
                walkPhase = swinging != null
                    ? Repeat01(duty + swinging.SwingT * (1f - duty) - swinging.PhaseOffset)
                    : Repeat01(duty - leftLimb.PhaseOffset + 0.001f);
            }

            walkPhase = Repeat01(walkPhase + speed * stepDt / stride);

            foreach (var limb in limbs)
            {
                float p = Repeat01(walkPhase + limb.PhaseOffset);
                if (p >= duty)
                {
                    if (limb.Planted)
                    {
                        limb.Planted = false;
                        limb.LiftWorld = limb.PlantWorld;
                    }
                    limb.SwingT = (p - duty) / (1f - duty);
                    limb.Travel = travel;
                }
                else if (!limb.Planted)
                {
                    V3 ahead = HandDefaultWorld(limb.Left);
                    float aheadDist = stride * (duty * 0.5f);
                    limb.Planted = true;
                    limb.SwingT = 0f;
                    limb.PlantWorld = new V3(ahead.x + travel.x * aheadDist, ahead.y, ahead.z + travel.z * aheadDist);
                }
            }
        }
        else
        {
            foreach (var limb in limbs)
            {
                WalkLimb other = limb == leftLimb ? rightLimb : leftLimb;
                limb.Travel = default;
                if (!limb.Planted)
                {
                    limb.SwingT += stepDt / 0.18f;
                    if (limb.SwingT >= 1f)
                    {
                        limb.Planted = true;
                        limb.SwingT = 0f;
                        limb.PlantWorld = HandDefaultWorld(limb.Left);
                    }
                }
                else if (other.Planted)
                {
                    V3 defW = HandDefaultWorld(limb.Left);
                    V3 otherDefW = HandDefaultWorld(other.Left);
                    float err = BotPosePhysics.Distance(limb.PlantWorld, defW);
                    float otherErr = BotPosePhysics.Distance(other.PlantWorld, otherDefW);
                    if (err > 0.18f && err >= otherErr)
                    {
                        limb.Planted = false;
                        limb.SwingT = 0f;
                        limb.LiftWorld = limb.PlantWorld;
                    }
                }
            }
        }

        wasMoving = moving;

        double phaseRad = walkPhase * Math.PI * 2.0;
        float runCrouch = -(sprint ? 0.09f : 0.045f) * smoothMoveBlend;
        float bob = (float)Math.Abs(Math.Sin(phaseRad)) * (sprint ? 0.085f : 0.045f) * smoothMoveBlend;
        pose.y = baseY + runCrouch + bob;

        float targetLean = moving ? (sprint ? 12f : 6.5f) : 0f;
        float targetRoll = (float)Math.Sin(phaseRad) * (sprint ? 7.5f : 4.5f) * smoothMoveBlend;
        float targetTwist = (float)Math.Sin(phaseRad) * (sprint ? 8.5f : 5.0f) * smoothMoveBlend;
        float rotAlpha = 1f - (float)Math.Exp(-10.0 * stepDt);
        smoothLeanPitch += (targetLean - smoothLeanPitch) * rotAlpha;
        smoothRollDeg += (targetRoll - smoothRollDeg) * rotAlpha;
        smoothTwistDeg += (targetTwist - smoothTwistDeg) * rotAlpha;
        bodyRot = RigMath.FromUnityEulerDeg(smoothLeanPitch, yaw + smoothTwistDeg, smoothRollDeg);

        if (lookAtTarget)
        {
            // Compute natural head look-at relative to body orientation.
            V3 headDelta = new(targetPos.x - pose.x, (targetPos.y + 0.1f) - pose.y, targetPos.z - pose.z);
            V3 localTarget = RigMath.Rotate(RigMath.Conjugate(bodyRot), headDelta);
            float lh = (float)Math.Sqrt(localTarget.x * localTarget.x + localTarget.z * localTarget.z);
            float relYaw = lh > 0.05f ? Math.Clamp((float)(Math.Atan2(localTarget.x, localTarget.z) * 180.0 / Math.PI), -55f, 55f) : 0f;
            float relPitch = lh > 0.05f ? Math.Clamp((float)(-Math.Atan2(localTarget.y, lh) * 180.0 / Math.PI), -35f, 35f) : 0f;
            headRot = RigMath.FromUnityEulerDeg(relPitch, relYaw, 0f);
        }
        else
        {
            headRot = RigMath.Identity;
        }

        V3 ComputeLimbWorld(WalkLimb limb, out float arc)
        {
            V3 targetWorld;
            float filterRate;
            if (limb.Planted)
            {
                V3 defW = HandDefaultWorld(limb.Left);
                targetWorld = moving ? limb.PlantWorld : RigMath.Lerp(limb.PlantWorld, defW, 0.25f);
                arc = 0f;
                filterRate = 0.72f;
            }
            else
            {
                V3 defW = HandDefaultWorld(limb.Left);
                float landAhead = stride * (duty * 0.5f);
                V3 spot = (limb.Travel.x == 0f && limb.Travel.z == 0f)
                    ? defW
                    : new V3(defW.x + limb.Travel.x * landAhead, defW.y, defW.z + limb.Travel.z * landAhead);
                float t = SmoothStep01(limb.SwingT);
                arc = (float)Math.Sin(Math.Clamp(limb.SwingT, 0f, 1f) * Math.PI);
                float sideSign = limb.Left ? -1f : 1f;
                float latOut = (limb.Travel.x == 0f && limb.Travel.z == 0f)
                    ? 0f
                    : ((sprint ? 0.13f : 0.08f) * arc * sideSign);
                targetWorld = new V3(
                    limb.LiftWorld.x + (spot.x - limb.LiftWorld.x) * t + limb.Travel.z * latOut + gNorm.x * stepHeight * arc,
                    limb.LiftWorld.y + (spot.y - limb.LiftWorld.y) * t + gNorm.y * stepHeight * arc,
                    limb.LiftWorld.z + (spot.z - limb.LiftWorld.z) * t - limb.Travel.x * latOut + gNorm.z * stepHeight * arc);
                filterRate = 0.65f;
            }

            float k = 1f - (float)Math.Pow(1f - filterRate, stepDt * 50f);
            targetWorld = ClampHandWorld(targetWorld);
            limb.CurrentWorld = limb.Placed ? ClampHandWorld(RigMath.Lerp(limb.CurrentWorld, targetWorld, k)) : targetWorld;
            limb.Placed = true;
            return limb.CurrentWorld;
        }

        V3 lwPos = ComputeLimbWorld(leftLimb, out float lArc);
        V3 rwPos = ComputeLimbWorld(rightLimb, out float rArc);

        lHandLocalPos = BotPosePhysics.WorldToLocalPos(pose, bodyRot, lwPos);
        rHandLocalPos = BotPosePhysics.WorldToLocalPos(pose, bodyRot, rwPos);

        // Exact world-space WalkSimulator ApplyWalkHand orientation + Gorilla Tag VRRig trackingRotationOffset,
        // converted into bodyRot-local space so fingers point straight forward, thumbs inward, palms flat on the ground.
        V3 facingFwd = RigMath.Rotate(facingRot, new V3(0f, 0f, 1f));
        float fDotN = facingFwd.x * gNorm.x + facingFwd.y * gNorm.y + facingFwd.z * gNorm.z;
        V3 walkFwd = new(facingFwd.x - gNorm.x * fDotN, facingFwd.y - gNorm.y * fDotN, facingFwd.z - gNorm.z * fDotN);
        float wfm = (float)Math.Sqrt(walkFwd.x * walkFwd.x + walkFwd.y * walkFwd.y + walkFwd.z * walkFwd.z);
        walkFwd = wfm > 1e-4f ? new V3(walkFwd.x / wfm, walkFwd.y / wfm, walkFwd.z / wfm) : facingFwd;

        V3 walkRight = new(
            gNorm.y * walkFwd.z - gNorm.z * walkFwd.y,
            gNorm.z * walkFwd.x - gNorm.x * walkFwd.z,
            gNorm.x * walkFwd.y - gNorm.y * walkFwd.x);
        float wrm = (float)Math.Sqrt(walkRight.x * walkRight.x + walkRight.y * walkRight.y + walkRight.z * walkRight.z);
        walkRight = wrm > 1e-4f ? new V3(walkRight.x / wrm, walkRight.y / wrm, walkRight.z / wrm) : RigMath.Rotate(facingRot, new V3(1f, 0f, 0f));

        Q4 invBodyRot = RigMath.Conjugate(bodyRot);

        Q4 ComputeTargetWristRot(WalkLimb limb, float arc)
        {
            const float d2r = (float)(Math.PI / 180.0);
            float curlDeg = limb.Planted ? 0f : (25f * arc);
            V3 handFwd = RigMath.Rotate(RigMath.FromAxisAngle(walkRight, curlDeg * d2r), walkFwd);
            V3 handUp = limb.Left ? walkRight : new V3(-walkRight.x, -walkRight.y, -walkRight.z);
            Q4 ctrlWorld = RigMath.LookRotation(handFwd, handUp);
            Q4 rigWorld = RigMath.Mul(ctrlWorld, limb.Left ? LeftHandTrackingOffset : RightHandTrackingOffset);
            return RigMath.Normalize(RigMath.Mul(invBodyRot, rigWorld));
        }

        float wristAlpha = 1f - (float)Math.Exp(-14.0 * stepDt);
        curLHandRot = RigMath.Slerp(curLHandRot, ComputeTargetWristRot(leftLimb, lArc), wristAlpha);
        curRHandRot = RigMath.Slerp(curRHandRot, ComputeTargetWristRot(rightLimb, rArc), wristAlpha);
        lHandLocalRot = curLHandRot;
        rHandLocalRot = curRHandRot;
    }

    private static float Repeat01(float x)
    {
        float r = x - (float)Math.Floor(x);
        return r < 0f ? r + 1f : r;
    }

    private static float SmoothStep01(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
