using System.Collections.Generic;

namespace BotEngine;

public static class MotionHistory
{
    public struct Sample
    {
        public double t;
        public V3 pos;
        public V3 fwd;
        public RigPose fullPose;
    }

    private const double MaxAge = 15.0;
    private static readonly List<Sample> buf = new();
    private static readonly object gate = new();

    public static void Push(double t, V3 pos, V3 fwd)
    {
        Push(t, pos, fwd, default);
    }

    public static void Push(double t, RigPose pose)
    {
        Push(t, pose.BodyPos, pose.Forward, pose);
    }

    public static void Push(double t, V3 pos, V3 fwd, RigPose fullPose)
    {
        lock (gate)
        {
            fullPose.Time = t;
            buf.Add(new Sample { t = t, pos = pos, fwd = fwd, fullPose = fullPose });
            int drop = 0;
            while (drop < buf.Count && t - buf[drop].t > MaxAge) drop++;
            if (drop > 0) buf.RemoveRange(0, drop);
        }
    }

    /// <summary>Returns the newest sample at or before (now - delaySeconds), or false if none.</summary>
    public static bool SampleAt(double now, float delaySeconds, out V3 pos, out V3 fwd)
    {
        lock (gate)
        {
            if (buf.Count == 0) { pos = default; fwd = default; return false; }
            if (delaySeconds <= 0.001f)
            {
                var latest = buf[buf.Count - 1];
                pos = latest.pos;
                fwd = latest.fwd;
                return true;
            }
            double target = now - delaySeconds;
            Sample best = buf[0];
            for (int i = buf.Count - 1; i >= 0; i--)
            {
                if (buf[i].t <= target) { best = buf[i]; break; }
            }
            pos = best.pos;
            fwd = best.fwd;
            return true;
        }
    }

    /// <summary>Returns an interpolated full RigPose at (now - delaySeconds), or false if none.</summary>
    public static bool SamplePoseAt(double now, float delaySeconds, out RigPose pose)
    {
        pose = default;
        lock (gate)
        {
            if (buf.Count == 0) return false;
            if (delaySeconds <= 0.001f || buf.Count == 1)
            {
                var s = buf[buf.Count - 1];
                pose = s.fullPose.Valid ? s.fullPose : FallbackPose(s);
                return true;
            }

            double target = now - delaySeconds;
            if (target <= buf[0].t)
            {
                pose = buf[0].fullPose.Valid ? buf[0].fullPose : FallbackPose(buf[0]);
                return true;
            }
            if (target >= buf[buf.Count - 1].t)
            {
                var last = buf[buf.Count - 1];
                pose = last.fullPose.Valid ? last.fullPose : FallbackPose(last);
                return true;
            }

            for (int i = buf.Count - 1; i >= 1; i--)
            {
                var a = buf[i - 1];
                var b = buf[i];
                if (a.t <= target && target <= b.t)
                {
                    double span = b.t - a.t;
                    float t = span > 1e-6 ? (float)((target - a.t) / span) : 0f;
                    var pa = a.fullPose.Valid ? a.fullPose : FallbackPose(a);
                    var pb = b.fullPose.Valid ? b.fullPose : FallbackPose(b);
                    pose = RigMath.Interpolate(pa, pb, t);
                    return true;
                }
            }

            var fb = buf[buf.Count - 1];
            pose = fb.fullPose.Valid ? fb.fullPose : FallbackPose(fb);
            return true;
        }
    }

    private static RigPose FallbackPose(Sample s)
    {
        float yaw = (float)(Math.Atan2(s.fwd.x, s.fwd.z) * 180.0 / Math.PI);
        Q4 rot = RigMath.FromYawDeg(yaw);
        return new RigPose
        {
            Time = s.t,
            BodyPos = s.pos,
            BodyRot = rot,
            HeadRot = rot,
            LHandPos = new V3(-0.18f, 0.9f, 0.15f),
            LHandRot = RigMath.Identity,
            RHandPos = new V3(0.18f, 0.9f, 0.15f),
            RHandRot = RigMath.Identity,
            Forward = s.fwd,
            Valid = true
        };
    }
}

/// <summary>
/// Records up to 30 seconds of live VR rig movement (body/head/hands/grips) and loops it back
/// on all bots with optional per-bot stagger delay.
/// </summary>
public static class RigClipRecorder
{
    private struct ClipFrame
    {
        public float RelTime;
        public V3 DeltaPos;
        public Q4 BodyRot;
        public Q4 HeadRot;
        public V3 LHandPos;
        public Q4 LHandRot;
        public V3 RHandPos;
        public Q4 RHandRot;
        public int HandPosition;
    }

    public const double MaxDurationSeconds = 30.0;
    private const double MinSampleInterval = 0.014;
    private static readonly object gate = new();
    private static readonly List<ClipFrame> frames = new(512);
    private static bool isRecording;
    private static double recordStartTime;
    private static double lastSampleTime;
    private static double playStartTime;
    private static V3 originPos;

    public static bool IsRecording { get { lock (gate) return isRecording; } }
    public static int FrameCount { get { lock (gate) return frames.Count; } }
    public static float DurationSeconds { get { lock (gate) return frames.Count > 0 ? frames[frames.Count - 1].RelTime : 0f; } }
    public static V3 OriginPos { get { lock (gate) return originPos; } }
    public static double PlayStartTime { get { lock (gate) return playStartTime; } }

    public static void StartRecording(double now, RigPose firstPose)
    {
        lock (gate)
        {
            frames.Clear();
            originPos = firstPose.BodyPos;
            recordStartTime = now;
            lastSampleTime = now;
            isRecording = true;
            frames.Add(MakeFrame(0f, firstPose));
        }
    }

    public static void PushFrame(double now, RigPose pose)
    {
        lock (gate)
        {
            if (!isRecording) return;
            double rel = now - recordStartTime;
            if (rel > MaxDurationSeconds)
            {
                isRecording = false;
                return;
            }
            if (rel < 0.0 || (now - lastSampleTime) < MinSampleInterval) return;
            lastSampleTime = now;
            frames.Add(MakeFrame((float)rel, pose));
        }
    }

    public static void StopRecording()
    {
        lock (gate) isRecording = false;
    }

    public static void StartPlayback(double now)
    {
        lock (gate)
        {
            isRecording = false;
            playStartTime = now;
        }
    }

    public static void Clear()
    {
        lock (gate)
        {
            isRecording = false;
            frames.Clear();
            originPos = default;
            recordStartTime = 0;
            lastSampleTime = 0;
            playStartTime = 0;
        }
    }

    public static bool TrySampleLoop(double now, float delaySeconds, V3 anchorOrigin, out RigPose pose)
    {
        pose = default;
        lock (gate)
        {
            if (frames.Count == 0) return false;
            V3 baseOrigin = (anchorOrigin.x != 0f || anchorOrigin.y != 0f || anchorOrigin.z != 0f) ? anchorOrigin : originPos;
            if (frames.Count == 1 || frames[frames.Count - 1].RelTime <= 0.001f)
            {
                pose = ToRigPose(frames[0], baseOrigin, now);
                return true;
            }

            double dur = frames[frames.Count - 1].RelTime;
            double elapsed = now - playStartTime - Math.Max(0f, delaySeconds);
            double looped = elapsed % dur;
            if (looped < 0.0) looped += dur;
            float tTarget = (float)looped;

            for (int i = 1; i < frames.Count; i++)
            {
                if (frames[i].RelTime >= tTarget)
                {
                    ClipFrame a = frames[i - 1];
                    ClipFrame b = frames[i];
                    float span = b.RelTime - a.RelTime;
                    float f = span > 1e-5f ? Math.Clamp((tTarget - a.RelTime) / span, 0f, 1f) : 0f;
                    pose = new RigPose
                    {
                        Time = now,
                        BodyPos = new V3(
                            baseOrigin.x + a.DeltaPos.x + (b.DeltaPos.x - a.DeltaPos.x) * f,
                            baseOrigin.y + a.DeltaPos.y + (b.DeltaPos.y - a.DeltaPos.y) * f,
                            baseOrigin.z + a.DeltaPos.z + (b.DeltaPos.z - a.DeltaPos.z) * f),
                        BodyRot = RigMath.Normalize(RigMath.Slerp(a.BodyRot, b.BodyRot, f)),
                        HeadRot = RigMath.Normalize(RigMath.Slerp(a.HeadRot, b.HeadRot, f)),
                        LHandPos = RigMath.Lerp(a.LHandPos, b.LHandPos, f),
                        LHandRot = RigMath.Normalize(RigMath.Slerp(a.LHandRot, b.LHandRot, f)),
                        RHandPos = RigMath.Lerp(a.RHandPos, b.RHandPos, f),
                        RHandRot = RigMath.Normalize(RigMath.Slerp(a.RHandRot, b.RHandRot, f)),
                        HandPosition = f < 0.5f ? a.HandPosition : b.HandPosition,
                        Valid = true
                    };
                    return true;
                }
            }

            pose = ToRigPose(frames[frames.Count - 1], baseOrigin, now);
            return true;
        }
    }

    private static ClipFrame MakeFrame(float relTime, RigPose p) => new()
    {
        RelTime = relTime,
        DeltaPos = new V3(p.BodyPos.x - originPos.x, p.BodyPos.y - originPos.y, p.BodyPos.z - originPos.z),
        BodyRot = RigMath.Normalize(p.BodyRot),
        HeadRot = RigMath.Normalize(p.HeadRot),
        LHandPos = p.LHandPos,
        LHandRot = RigMath.Normalize(p.LHandRot),
        RHandPos = p.RHandPos,
        RHandRot = RigMath.Normalize(p.RHandRot),
        HandPosition = p.HandPosition
    };

    private static RigPose ToRigPose(ClipFrame cf, V3 baseOrigin, double now) => new()
    {
        Time = now,
        BodyPos = new V3(baseOrigin.x + cf.DeltaPos.x, baseOrigin.y + cf.DeltaPos.y, baseOrigin.z + cf.DeltaPos.z),
        BodyRot = cf.BodyRot,
        HeadRot = cf.HeadRot,
        LHandPos = cf.LHandPos,
        LHandRot = cf.LHandRot,
        RHandPos = cf.RHandPos,
        RHandRot = cf.RHandRot,
        HandPosition = cf.HandPosition,
        Valid = true
    };
}
