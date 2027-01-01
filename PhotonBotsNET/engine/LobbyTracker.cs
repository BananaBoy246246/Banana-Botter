using System.Collections;
using System.Collections.Generic;
using Photon.Realtime;

namespace BotEngine;

public struct RigPose
{
    public double Time;
    public V3 BodyPos;
    public Q4 BodyRot;
    public Q4 HeadRot;
    public V3 LHandPos;
    public Q4 LHandRot;
    public V3 RHandPos;
    public Q4 RHandRot;
    public V3 Forward;
    public int HandPosition;
    public bool UsingNewIK;
    public Q4 TargetBodyRot;
    public short UpperArm1;
    public short UpperArm2;
    public bool Valid;
    public long Seq;
    public int LeftHandGrabbedActor;
    public bool LeftGrabbedHandIsLeft;
    public int RightHandGrabbedActor;
    public bool RightGrabbedHandIsLeft;
}

public static class RigMath
{
    public static Q4 Identity => new() { x = 0f, y = 0f, z = 0f, w = 1f };

    public static Q4 Normalize(Q4 q)
    {
        if (!float.IsFinite(q.x) || !float.IsFinite(q.y) || !float.IsFinite(q.z) || !float.IsFinite(q.w))
            return Identity;
        float m = (float)Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
        if (!float.IsFinite(m) || m < 1e-6f) return Identity;
        return new Q4 { x = q.x / m, y = q.y / m, z = q.z / m, w = q.w / m };
    }

    public static Q4 Conjugate(Q4 q) => new() { x = -q.x, y = -q.y, z = -q.z, w = q.w };

    public static Q4 Mul(Q4 a, Q4 b) => new()
    {
        x = a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
        y = a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
        z = a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
        w = a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z
    };

    public static V3 Rotate(Q4 q, V3 v)
    {
        float tx = 2f * (q.y * v.z - q.z * v.y);
        float ty = 2f * (q.z * v.x - q.x * v.z);
        float tz = 2f * (q.x * v.y - q.y * v.x);
        return new V3(
            v.x + q.w * tx + (q.y * tz - q.z * ty),
            v.y + q.w * ty + (q.z * tx - q.x * tz),
            v.z + q.w * tz + (q.x * ty - q.y * tx));
    }

    public static Q4 Slerp(Q4 a, Q4 b, float t)
    {
        a = Normalize(a);
        b = Normalize(b);
        float dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        if (dot < 0f)
        {
            b = new Q4 { x = -b.x, y = -b.y, z = -b.z, w = -b.w };
            dot = -dot;
        }
        if (dot > 0.9995f)
        {
            return Normalize(new Q4
            {
                x = a.x + (b.x - a.x) * t,
                y = a.y + (b.y - a.y) * t,
                z = a.z + (b.z - a.z) * t,
                w = a.w + (b.w - a.w) * t
            });
        }
        double theta0 = Math.Acos(Math.Clamp(dot, -1f, 1f));
        double theta = theta0 * t;
        double sinTheta = Math.Sin(theta);
        double sinTheta0 = Math.Sin(theta0);
        float s0 = (float)(Math.Cos(theta) - dot * sinTheta / sinTheta0);
        float s1 = (float)(sinTheta / sinTheta0);
        return Normalize(new Q4
        {
            x = s0 * a.x + s1 * b.x,
            y = s0 * a.y + s1 * b.y,
            z = s0 * a.z + s1 * b.z,
            w = s0 * a.w + s1 * b.w
        });
    }

    public static V3 Lerp(V3 a, V3 b, float t) => new(
        a.x + (b.x - a.x) * t,
        a.y + (b.y - a.y) * t,
        a.z + (b.z - a.z) * t);

    public static V3 ForwardFrom(Q4 q)
    {
        V3 f = Rotate(q, new V3(0f, 0f, 1f));
        float m = (float)Math.Sqrt(f.x * f.x + f.z * f.z);
        return m < 1e-4f ? new V3(0f, 0f, 1f) : new V3(f.x / m, 0f, f.z / m);
    }

    public static Q4 FromYawDeg(float yawDeg)
    {
        double half = yawDeg * Math.PI / 180.0 * 0.5;
        return new Q4 { x = 0f, y = (float)Math.Sin(half), z = 0f, w = (float)Math.Cos(half) };
    }

    public static Q4 FromAxisAngleX(float rad)
    {
        float h = rad * 0.5f;
        return new Q4 { x = (float)Math.Sin(h), y = 0f, z = 0f, w = (float)Math.Cos(h) };
    }

    public static Q4 FromAxisAngleY(float rad)
    {
        float h = rad * 0.5f;
        return new Q4 { x = 0f, y = (float)Math.Sin(h), z = 0f, w = (float)Math.Cos(h) };
    }

    public static Q4 FromAxisAngleZ(float rad)
    {
        float h = rad * 0.5f;
        return new Q4 { x = 0f, y = 0f, z = (float)Math.Sin(h), w = (float)Math.Cos(h) };
    }

    public static Q4 FromAxisAngle(V3 axis, float rad)
    {
        float lenSq = axis.x * axis.x + axis.y * axis.y + axis.z * axis.z;
        if (lenSq < 1e-8f) return Identity;
        float invLen = 1f / (float)Math.Sqrt(lenSq);
        float h = rad * 0.5f;
        float s = (float)Math.Sin(h);
        return Normalize(new Q4
        {
            x = axis.x * invLen * s,
            y = axis.y * invLen * s,
            z = axis.z * invLen * s,
            w = (float)Math.Cos(h)
        });
    }

    // Unity Euler order: Z, X, Y (intrinsic ZXY) -> qY * qX * qZ
    public static Q4 FromUnityEulerDeg(float ex, float ey, float ez)
    {
        const float d2r = (float)(Math.PI / 180.0);
        return Normalize(Mul(Mul(FromAxisAngleY(ey * d2r), FromAxisAngleX(ex * d2r)), FromAxisAngleZ(ez * d2r)));
    }

    public static Q4 LookRotation(V3 forward)
    {
        float m = (float)Math.Sqrt(forward.x * forward.x + forward.y * forward.y + forward.z * forward.z);
        if (m < 1e-5f) return Identity;
        float fx = forward.x / m;
        float fy = Math.Clamp(forward.y / m, -1f, 1f);
        float fz = forward.z / m;
        float yawDeg = (float)(Math.Atan2(fx, fz) * 180.0 / Math.PI);
        float pitchDeg = (float)(-Math.Asin(fy) * 180.0 / Math.PI);
        return FromUnityEulerDeg(pitchDeg, yawDeg, 0f);
    }

    /// <summary>Matches Unity's Quaternion.LookRotation(forward, up) with orthonormal basis [x=right, y=up, z=forward].</summary>
    public static Q4 LookRotation(V3 forward, V3 up)
    {
        float fm = (float)Math.Sqrt(forward.x * forward.x + forward.y * forward.y + forward.z * forward.z);
        if (fm < 1e-5f) return Identity;
        V3 z = new(forward.x / fm, forward.y / fm, forward.z / fm);

        float um = (float)Math.Sqrt(up.x * up.x + up.y * up.y + up.z * up.z);
        V3 u = um > 1e-5f ? new V3(up.x / um, up.y / um, up.z / um) : new V3(0f, 1f, 0f);

        // x = normalize(cross(u, z)) (Unity left-handed basis: right = up x forward)
        V3 x = new(
            u.y * z.z - u.z * z.y,
            u.z * z.x - u.x * z.z,
            u.x * z.y - u.y * z.x);
        float xm = (float)Math.Sqrt(x.x * x.x + x.y * x.y + x.z * x.z);
        if (xm < 1e-5f)
        {
            V3 fallbackUp = Math.Abs(z.y) < 0.9f ? new V3(0f, 1f, 0f) : new V3(1f, 0f, 0f);
            x = new V3(
                fallbackUp.y * z.z - fallbackUp.z * z.y,
                fallbackUp.z * z.x - fallbackUp.x * z.z,
                fallbackUp.x * z.y - fallbackUp.y * z.x);
            xm = (float)Math.Sqrt(x.x * x.x + x.y * x.y + x.z * x.z);
            if (xm < 1e-5f) return Identity;
        }
        x = new V3(x.x / xm, x.y / xm, x.z / xm);

        // y = cross(z, x)
        V3 y = new(
            z.y * x.z - z.z * x.y,
            z.z * x.x - z.x * x.z,
            z.x * x.y - z.y * x.x);

        // Rotation matrix columns are [x, y, z] -> Shepperd matrix-to-quaternion conversion
        float m00 = x.x, m01 = y.x, m02 = z.x;
        float m10 = x.y, m11 = y.y, m12 = z.y;
        float m20 = x.z, m21 = y.z, m22 = z.z;
        float trace = m00 + m11 + m22;
        Q4 q;
        if (trace > 0f)
        {
            float s = (float)Math.Sqrt(trace + 1.0f) * 2f;
            q = new Q4 { w = 0.25f * s, x = (m21 - m12) / s, y = (m02 - m20) / s, z = (m10 - m01) / s };
        }
        else if (m00 > m11 && m00 > m22)
        {
            float s = (float)Math.Sqrt(1.0f + m00 - m11 - m22) * 2f;
            q = new Q4 { w = (m21 - m12) / s, x = 0.25f * s, y = (m01 + m10) / s, z = (m02 + m20) / s };
        }
        else if (m11 > m22)
        {
            float s = (float)Math.Sqrt(1.0f + m11 - m00 - m22) * 2f;
            q = new Q4 { w = (m02 - m20) / s, x = (m01 + m10) / s, y = 0.25f * s, z = (m12 + m21) / s };
        }
        else
        {
            float s = (float)Math.Sqrt(1.0f + m22 - m00 - m11) * 2f;
            q = new Q4 { w = (m10 - m01) / s, x = (m02 + m20) / s, y = (m12 + m21) / s, z = 0.25f * s };
        }
        return Normalize(q);
    }

    public static V3 UnpackWorldPos(long packed)
    {
        const long mask = 0x1FFFFFL;
        float x = ((packed & mask) - 1048576L) / 1024f;
        float y = (((packed >> 21) & mask) - 1048576L) / 1024f;
        float z = (((packed >> 42) & mask) - 1048576L) / 1024f;
        return new V3(x, y, z);
    }

    public static Q4 UnpackQuaternion(int packed)
    {
        int i9 = packed & 511;
        int i10 = (packed >> 9) & 511;
        int i11 = (packed >> 18) & 511;
        int axis = (packed >> 27) & 3;
        float a = i9 / 361.33145f - 0.707107f;
        float b = i10 / 361.33145f - 0.707107f;
        float c = i11 / 361.33145f - 0.707107f;
        float d = (float)Math.Sqrt(Math.Max(0f, 1f - a * a - b * b - c * c));
        return axis switch
        {
            0 => Normalize(new Q4 { x = d, y = a, z = b, w = c }),
            1 => Normalize(new Q4 { x = a, y = d, z = b, w = c }),
            2 => Normalize(new Q4 { x = a, y = b, z = d, w = c }),
            _ => Normalize(new Q4 { x = a, y = b, z = c, w = d })
        };
    }

    public static (V3 pos, Q4 rot) UnpackHandPosRot(long packed)
    {
        int n1 = (int)(packed & 2047L);
        int n2 = (int)((packed >> 11) & 2047L);
        int n3 = (int)((packed >> 22) & 2047L);
        int n4 = (int)((packed >> 33) & 0xFFFFFFFFL);
        var pos = new V3((n1 - 1024) / 512f, (n2 - 1024) / 512f, (n3 - 1024) / 512f);
        var rot = UnpackQuaternion(n4);
        return (pos, rot);
    }

    public static RigPose Interpolate(RigPose a, RigPose b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        bool bothIk = a.UsingNewIK && b.UsingNewIK;
        return new RigPose
        {
            Time = a.Time + (b.Time - a.Time) * t,
            BodyPos = Lerp(a.BodyPos, b.BodyPos, t),
            BodyRot = Slerp(a.BodyRot, b.BodyRot, t),
            HeadRot = Slerp(a.HeadRot, b.HeadRot, t),
            LHandPos = Lerp(a.LHandPos, b.LHandPos, t),
            LHandRot = Slerp(a.LHandRot, b.LHandRot, t),
            RHandPos = Lerp(a.RHandPos, b.RHandPos, t),
            RHandRot = Slerp(a.RHandRot, b.RHandRot, t),
            Forward = ForwardFrom(Slerp(a.BodyRot, b.BodyRot, t)),
            HandPosition = t < 0.5f ? a.HandPosition : b.HandPosition,
            UsingNewIK = bothIk,
            TargetBodyRot = bothIk ? Slerp(a.TargetBodyRot, b.TargetBodyRot, t) : (t < 0.5f ? a.TargetBodyRot : b.TargetBodyRot),
            UpperArm1 = t < 0.5f ? a.UpperArm1 : b.UpperArm1,
            UpperArm2 = t < 0.5f ? a.UpperArm2 : b.UpperArm2,
            Valid = true,
            Seq = t < 0.5f ? a.Seq : b.Seq,
            LeftHandGrabbedActor = t < 0.5f ? a.LeftHandGrabbedActor : b.LeftHandGrabbedActor,
            LeftGrabbedHandIsLeft = t < 0.5f ? a.LeftGrabbedHandIsLeft : b.LeftGrabbedHandIsLeft,
            RightHandGrabbedActor = t < 0.5f ? a.RightHandGrabbedActor : b.RightHandGrabbedActor,
            RightGrabbedHandIsLeft = t < 0.5f ? a.RightGrabbedHandIsLeft : b.RightGrabbedHandIsLeft
        };
    }
}

public readonly struct LobbyPlayerInfo
{
    public int ActorNumber { get; init; }
    public string Nickname { get; init; }
    public bool HasPose { get; init; }
    public bool IsBot { get; init; }
    public V3 LastPos { get; init; }
}

public static class LobbyTracker
{
    private const double MaxHistoryAge = 15.0;

    private sealed class TrackedPlayer
    {
        public int ActorNumber;
        public string Nickname = "";
        public readonly Dictionary<int, object[]> ViewsById = new();
        public int LastServerTimestamp;
        public bool HasServerTimestamp;
        public double LastIngestTime;
        public bool LoggedLock;
        public bool LoggedDecodeFail;
        public readonly List<RigPose> History = new();
    }

    private static readonly object gate = new();
    private static readonly Dictionary<int, TrackedPlayer> players = new();
    private static readonly HashSet<int> ourBotActors = new();
    private static readonly HashSet<int> trackedInfected = new();
    private static int detectedGameModeViewId;
    private static long nextPoseSeq;

    public static int DetectedGameModeViewId
    {
        get { lock (gate) return detectedGameModeViewId; }
    }

    public static void CopyTrackedInfected(HashSet<int> dst)
    {
        if (dst == null) return;
        lock (gate)
        {
            foreach (int a in trackedInfected)
                dst.Add(a);
        }
    }

    public static void SyncAuthoritativeInfected(int[] actors)
    {
        lock (gate)
        {
            trackedInfected.Clear();
            if (actors != null)
            {
                for (int i = 0; i < actors.Length; i++)
                    if (actors[i] > 0) trackedInfected.Add(actors[i]);
            }
        }
    }

    public static void RegisterBotActor(int actorNr)
    {
        if (actorNr <= 0) return;
        lock (gate) ourBotActors.Add(actorNr);
    }

    public static void UnregisterBotActor(int actorNr)
    {
        if (actorNr <= 0) return;
        lock (gate) ourBotActors.Remove(actorNr);
    }

    public static void Clear()
    {
        lock (gate)
        {
            players.Clear();
            ourBotActors.Clear();
            trackedInfected.Clear();
            detectedGameModeViewId = 0;
        }
    }

    public static void SyncRoster(Room room)
    {
        if (room?.Players == null) return;
        lock (gate)
        {
            var present = new HashSet<int>();
            foreach (var kv in room.Players)
            {
                int nr = kv.Key;
                present.Add(nr);
                if (!players.TryGetValue(nr, out var tp))
                {
                    tp = new TrackedPlayer { ActorNumber = nr };
                    players[nr] = tp;
                }

                string nick = kv.Value?.NickName;
                if (string.IsNullOrEmpty(nick) && kv.Value?.CustomProperties != null)
                {
                    if (kv.Value.CustomProperties.TryGetValue((byte)255, out object nObj) && nObj is string ns)
                        nick = ns;
                }
                if (!string.IsNullOrEmpty(nick))
                    tp.Nickname = nick;
            }

            var toRemove = new List<int>();
            foreach (int nr in players.Keys)
            {
                if (!present.Contains(nr)) toRemove.Add(nr);
            }
            foreach (int nr in toRemove) players.Remove(nr);
        }
    }

    public static void IngestPunEvent(int senderActorNr, byte eventCode, object customData, double now)
    {
        if (eventCode == 202 && customData is ExitGames.Client.Photon.Hashtable spawnHt)
        {
            string prefab = spawnHt[(byte)0] as string;
            if (!string.IsNullOrEmpty(prefab) &&
                (prefab.IndexOf("GameMode", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 prefab.IndexOf("GorillaTagManager", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                int vid = 0;
                if (spawnHt[(byte)7] is int singleVid) vid = singleVid;
                else if (spawnHt[(byte)7] is int[] vidArr && vidArr.Length > 0) vid = vidArr[0];
                if (vid > 0)
                {
                    lock (gate) detectedGameModeViewId = vid;
                }
            }
            return;
        }
        if (eventCode == 200 && customData is ExitGames.Client.Photon.Hashtable rpcHt)
        {
            string rpcName = rpcHt[(byte)3] as string;
            if (string.Equals(rpcName, "RPC_BroadcastTag", StringComparison.Ordinal))
            {
                if (TryToInt(rpcHt[(byte)0], out int rpcVid) && rpcVid > 0)
                {
                    lock (gate) detectedGameModeViewId = rpcVid;
                }
                if (rpcHt[(byte)4] is object[] args && args.Length >= 2 && TryToInt(args[1], out int taggedAct) && taggedAct > 0)
                {
                    lock (gate) trackedInfected.Add(taggedAct);
                }
            }
            return;
        }
        if (eventCode != 201 && eventCode != 206) return;

        bool hasServerTs = false;
        int serverTs = 0;
        var views = new List<object[]>();

        if (customData is object[] batch)
        {
            if (batch.Length < 3) return;
            hasServerTs = TryToInt(batch[0], out serverTs);
            for (int i = 2; i < batch.Length; i++)
            {
                if (batch[i] is object[] v) views.Add(v);
            }
        }
        else if (customData is IDictionary dict)
        {
            foreach (DictionaryEntry entry in dict)
            {
                if (entry.Value is object[] v) views.Add(v);
            }
        }
        else
        {
            return;
        }

        for (int i = 0; i < views.Count; i++)
        {
            object[] view = views[i];
            if (view == null || view.Length < 9) continue;
            if (!TryToInt(view[0], out int viewId) || viewId <= 0) continue;

            int actorNr = senderActorNr > 0 ? senderActorNr : viewId / 1000;
            if (actorNr <= 0) continue;

            lock (gate)
            {
                if (ourBotActors.Contains(actorNr)) continue;

                if (!players.TryGetValue(actorNr, out var tp))
                {
                    tp = new TrackedPlayer { ActorNumber = actorNr };
                    players[actorNr] = tp;
                }

                // Multiple bots in the same room receive the same PUN event; skip duplicate timestamps.
                if (hasServerTs && tp.HasServerTimestamp && (now - tp.LastIngestTime) < 1.0)
                {
                    int diff = unchecked(serverTs - tp.LastServerTimestamp);
                    if (diff <= 0) continue;
                }

                tp.ViewsById.TryGetValue(viewId, out var prevView);
                object[] merged = MergeView(prevView, view);
                tp.ViewsById[viewId] = merged;

                if (!TryDecodeRigPose(merged, now, out var pose))
                {
                    if (!tp.LoggedDecodeFail && merged.Length > 5 && merged[5] is bool)
                    {
                        tp.LoggedDecodeFail = true;
                        Log.Write($"[tracker] decode failed for actor #{actorNr} (view={viewId}): {DescribeViewTypes(merged)}");
                    }
                    continue;
                }

                tp.LastServerTimestamp = serverTs;
                tp.HasServerTimestamp = hasServerTs;
                tp.LastIngestTime = now;
                pose.Seq = System.Threading.Interlocked.Increment(ref nextPoseSeq);

                tp.History.Add(pose);
                int drop = 0;
                while (drop < tp.History.Count && now - tp.History[drop].Time > MaxHistoryAge) drop++;
                if (drop > 0) tp.History.RemoveRange(0, drop);

                if (!tp.LoggedLock)
                {
                    tp.LoggedLock = true;
                    string nick = string.IsNullOrEmpty(tp.Nickname) ? "unknown" : tp.Nickname;
                    Log.Write($"[tracker] locked onto actor #{actorNr} ({nick}) at ({pose.BodyPos.x:0.0}, {pose.BodyPos.y:0.0}, {pose.BodyPos.z:0.0}) usingNewIK={merged[5]} len={merged.Length}");
                }
            }
        }
    }

    private static string DescribeViewTypes(object[] v)
    {
        if (v == null) return "null";
        int limit = Math.Min(12, v.Length);
        var parts = new string[limit];
        for (int i = 0; i < limit; i++)
        {
            object el = v[i];
            parts[i] = el == null ? $"{i}:null" : $"{i}:{el.GetType().Name}";
        }
        return $"len={v.Length} [{string.Join(", ", parts)}]";
    }

    private static object[] MergeView(object[] prev, object[] next)
    {
        if (prev != null && prev.Length > 5 && next.Length > 5 &&
            prev[5] is bool pb && next[5] is bool nb && pb != nb)
        {
            var fresh = new object[next.Length];
            Array.Copy(next, fresh, next.Length);
            return fresh;
        }

        int len = Math.Max(prev?.Length ?? 0, next.Length);
        var merged = new object[len];
        if (prev != null)
            Array.Copy(prev, merged, prev.Length);
        for (int i = 0; i < next.Length; i++)
        {
            if (next[i] != null) merged[i] = next[i];
        }
        return merged;
    }

    private static bool TryDecodeRigPose(object[] v, double now, out RigPose pose)
    {
        pose = default;
        if (v.Length < 9 || v[3] is not int || v[4] is not int || v[5] is not bool usingNewIK) return false;

        int rHandIdx = usingNewIK ? 9 : 6;
        int lHandIdx = usingNewIK ? 10 : 7;
        int posIdx = usingNewIK ? 11 : 8;
        int handPosIdx = usingNewIK ? 12 : 9;

        if (v.Length <= posIdx) return false;
        if (!TryToLong(v[posIdx], out long packedPos)) return false;

        V3 worldPos = RigMath.UnpackWorldPos(packedPos);
        if (!IsValidWorldPos(worldPos)) return false;

        Q4 headRot = TryToInt(v[3], out int hPack) ? RigMath.UnpackQuaternion(hPack) : RigMath.Identity;
        Q4 rootRot = TryToInt(v[4], out int rPack) ? RigMath.UnpackQuaternion(rPack) : RigMath.Identity;
        // Always use transform.rotation (v[4]); when usingNewIK is true, v[6] is local bone targetBodyRot, not world orientation.
        Q4 bodyRot = rootRot;

        bool poseUsingNewIK = false;
        Q4 targetBodyRot = RigMath.Identity;
        short upperArm1 = 0;
        short upperArm2 = 0;
        if (usingNewIK && TryToInt(v[6], out int tbPack))
        {
            targetBodyRot = RigMath.UnpackQuaternion(tbPack);
            poseUsingNewIK = true;
            TryToShort(v[7], out upperArm1);
            TryToShort(v[8], out upperArm2);
        }

        V3 lPos = new(-0.18f, 0.9f, 0.15f);
        Q4 lRot = RigMath.Identity;
        if (lHandIdx < v.Length && TryToLong(v[lHandIdx], out long lPack))
            (lPos, lRot) = RigMath.UnpackHandPosRot(lPack);

        V3 rPos = new(0.18f, 0.9f, 0.15f);
        Q4 rRot = RigMath.Identity;
        if (rHandIdx < v.Length && TryToLong(v[rHandIdx], out long rhPack))
            (rPos, rRot) = RigMath.UnpackHandPosRot(rhPack);

        int handPosition = 0;
        if (handPosIdx < v.Length && TryToInt(v[handPosIdx], out int hp))
            handPosition = hp;

        int packedFieldsIdx = handPosIdx + 1;
        int leftGrabActor = 0, rightGrabActor = 0;
        bool leftGrabIsLeft = false, rightGrabIsLeft = false;
        if (packedFieldsIdx < v.Length && TryToInt(v[packedFieldsIdx], out int packedFields) && (packedFields & 0x1000) != 0)
        {
            int cur = packedFieldsIdx + 2; // skip packedCompetitiveData
            if ((packedFields & 0x400) != 0) cur += 5;
            else if ((packedFields & 0x8000) != 0) cur += 5;
            if ((packedFields & 0x2000) != 0) cur += 3;
            if (cur + 5 < v.Length)
            {
                TryToInt(v[cur + 2], out leftGrabActor);
                leftGrabIsLeft = v[cur + 3] is bool lb && lb;
                TryToInt(v[cur + 4], out rightGrabActor);
                rightGrabIsLeft = v[cur + 5] is bool rb && rb;
            }
        }

        pose = new RigPose
        {
            Time = now,
            BodyPos = worldPos,
            BodyRot = bodyRot,
            HeadRot = headRot,
            LHandPos = lPos,
            LHandRot = lRot,
            RHandPos = rPos,
            RHandRot = rRot,
            Forward = RigMath.ForwardFrom(rootRot),
            HandPosition = handPosition,
            UsingNewIK = poseUsingNewIK,
            TargetBodyRot = targetBodyRot,
            UpperArm1 = upperArm1,
            UpperArm2 = upperArm2,
            Valid = true,
            LeftHandGrabbedActor = leftGrabActor,
            LeftGrabbedHandIsLeft = leftGrabIsLeft,
            RightHandGrabbedActor = rightGrabActor,
            RightGrabbedHandIsLeft = rightGrabIsLeft
        };
        return true;
    }

    private static bool IsValidWorldPos(V3 p) =>
        float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z) &&
        Math.Abs(p.x) < 950f && Math.Abs(p.y) < 950f && Math.Abs(p.z) < 950f;

    private static bool TryToInt(object o, out int val)
    {
        switch (o)
        {
            case int i: val = i; return true;
            case short s: val = s; return true;
            case byte b: val = b; return true;
            case long l: val = (int)l; return true;
            default: val = 0; return false;
        }
    }

    private static bool TryToShort(object o, out short val)
    {
        switch (o)
        {
            case short s: val = s; return true;
            case int i: val = (short)i; return true;
            case byte b: val = b; return true;
            case sbyte sb: val = sb; return true;
            case ushort us: val = (short)us; return true;
            default: val = 0; return false;
        }
    }

    private static bool TryToLong(object o, out long val)
    {
        switch (o)
        {
            case long l: val = l; return true;
            case ulong ul: val = (long)ul; return true;
            default: val = 0; return false;
        }
    }

    public static List<LobbyPlayerInfo> GetLobbyPlayers()
    {
        lock (gate)
        {
            var list = new List<LobbyPlayerInfo>(players.Count);
            foreach (var tp in players.Values)
            {
                bool hasPose = tp.History.Count > 0;
                list.Add(new LobbyPlayerInfo
                {
                    ActorNumber = tp.ActorNumber,
                    Nickname = string.IsNullOrEmpty(tp.Nickname) ? $"Player #{tp.ActorNumber}" : tp.Nickname,
                    HasPose = hasPose,
                    IsBot = ourBotActors.Contains(tp.ActorNumber),
                    LastPos = hasPose ? tp.History[tp.History.Count - 1].BodyPos : default
                });
            }
            list.Sort((a, b) => a.ActorNumber.CompareTo(b.ActorNumber));
            return list;
        }
    }

    public static bool TryResolveTarget(
        int targetActorNr,
        string targetName,
        bool autoFirst,
        double now,
        float delaySeconds,
        out RigPose pose,
        out int resolvedActorNr)
    {
        pose = default;
        resolvedActorNr = 0;

        lock (gate)
        {
            TrackedPlayer chosen = null;

            if (targetActorNr > 0 && players.TryGetValue(targetActorNr, out var byId) && byId.History.Count > 0)
            {
                chosen = byId;
            }
            else if (!string.IsNullOrEmpty(targetName))
            {
                foreach (var tp in players.Values)
                {
                    if (ourBotActors.Contains(tp.ActorNumber)) continue;
                    if (string.Equals(tp.Nickname, targetName, StringComparison.OrdinalIgnoreCase) && tp.History.Count > 0)
                    {
                        chosen = tp;
                        break;
                    }
                }
            }
            else if (autoFirst)
            {
                int bestNr = int.MaxValue;
                foreach (var tp in players.Values)
                {
                    if (ourBotActors.Contains(tp.ActorNumber)) continue;
                    if (tp.History.Count == 0) continue;
                    if (tp.ActorNumber < bestNr)
                    {
                        bestNr = tp.ActorNumber;
                        chosen = tp;
                    }
                }
            }

            if (chosen == null) return false;
            resolvedActorNr = chosen.ActorNumber;
            return SampleHistory(chosen.History, now, delaySeconds, out pose);
        }
    }

    internal static bool SampleHistory(List<RigPose> history, double now, float delaySeconds, out RigPose pose)
    {
        pose = default;
        if (history.Count == 0) return false;

        if (delaySeconds <= 0.001f || history.Count == 1)
        {
            pose = history[history.Count - 1];
            return pose.Valid;
        }

        double target = now - delaySeconds;
        if (target <= history[0].Time)
        {
            pose = history[0];
            return pose.Valid;
        }
        if (target >= history[history.Count - 1].Time)
        {
            pose = history[history.Count - 1];
            return pose.Valid;
        }

        for (int i = history.Count - 1; i >= 1; i--)
        {
            var prev = history[i - 1];
            var next = history[i];
            if (prev.Time <= target && target <= next.Time)
            {
                double span = next.Time - prev.Time;
                float t = span > 1e-6 ? (float)((target - prev.Time) / span) : 0f;
                pose = RigMath.Interpolate(prev, next, t);
                return true;
            }
        }

        pose = history[history.Count - 1];
        return pose.Valid;
    }

    public static bool TryGetNearestPlayer(V3 fromPos, out RigPose pose, out int actorNr, double minDistSq = 0.0)
    {
        pose = default;
        actorNr = 0;
        lock (gate)
        {
            double bestDistSq = double.MaxValue;
            TrackedPlayer best = null;
            foreach (var tp in players.Values)
            {
                if (ourBotActors.Contains(tp.ActorNumber) || tp.History.Count == 0) continue;
                var latest = tp.History[tp.History.Count - 1];
                if (!latest.Valid) continue;
                double dx = latest.BodyPos.x - fromPos.x;
                double dy = latest.BodyPos.y - fromPos.y;
                double dz = latest.BodyPos.z - fromPos.z;
                double d2 = dx * dx + dy * dy + dz * dz;
                if (d2 >= minDistSq && d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = tp;
                    pose = latest;
                }
            }
            if (best == null) return false;
            actorNr = best.ActorNumber;
            return true;
        }
    }

    public static List<int> GetActiveActors(int excludeActorNr = 0)
    {
        lock (gate)
        {
            var result = new List<int>();
            foreach (var tp in players.Values)
            {
                if (ourBotActors.Contains(tp.ActorNumber) || tp.History.Count == 0) continue;
                if (excludeActorNr > 0 && tp.ActorNumber == excludeActorNr) continue;
                var latest = tp.History[tp.History.Count - 1];
                if (!latest.Valid) continue;
                result.Add(tp.ActorNumber);
            }
            result.Sort();
            return result;
        }
    }

    public static bool TryGetRandomPlayer(Random rng, out RigPose pose, out int actorNr, int excludeActorNr = -1)
    {
        pose = default;
        actorNr = 0;
        lock (gate)
        {
            var candidates = new List<TrackedPlayer>();
            foreach (var tp in players.Values)
            {
                if (ourBotActors.Contains(tp.ActorNumber) || tp.History.Count == 0) continue;
                var latest = tp.History[tp.History.Count - 1];
                if (!latest.Valid) continue;
                candidates.Add(tp);
            }
            if (candidates.Count == 0) return false;
            if (candidates.Count > 1 && excludeActorNr > 0)
            {
                var filtered = new List<TrackedPlayer>(candidates.Count);
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (candidates[i].ActorNumber != excludeActorNr)
                        filtered.Add(candidates[i]);
                }
                if (filtered.Count > 0) candidates = filtered;
            }
            var chosen = candidates[rng != null ? rng.Next(candidates.Count) : 0];
            actorNr = chosen.ActorNumber;
            pose = chosen.History[chosen.History.Count - 1];
            return pose.Valid;
        }
    }

    public static List<(int ActorNumber, string Nickname, RigPose Pose)> GetAllNonBotLatestPoses(double now, double maxStaleAgeSeconds = 5.0)
    {
        lock (gate)
        {
            var result = new List<(int ActorNumber, string Nickname, RigPose Pose)>(players.Count);
            foreach (var tp in players.Values)
            {
                if (ourBotActors.Contains(tp.ActorNumber) || tp.History.Count == 0) continue;
                var latest = tp.History[tp.History.Count - 1];
                if (!latest.Valid || now - latest.Time > maxStaleAgeSeconds) continue;
                string nick = string.IsNullOrEmpty(tp.Nickname) ? $"Player #{tp.ActorNumber}" : tp.Nickname;
                result.Add((tp.ActorNumber, nick, latest));
            }
            result.Sort((a, b) => a.ActorNumber.CompareTo(b.ActorNumber));
            return result;
        }
    }

    public static bool TryGetPlayerNickname(int actorNr, out string nickname)
    {
        nickname = null;
        if (actorNr <= 0) return false;
        lock (gate)
        {
            if (players.TryGetValue(actorNr, out var tp) && !string.IsNullOrEmpty(tp.Nickname))
            {
                nickname = tp.Nickname;
                return true;
            }
            return false;
        }
    }

    public static bool TryGetActiveHandGrabber(
        int botActorNr,
        bool botIsLeftHand,
        double now,
        out int grabberActorNr,
        out bool grabberIsLeftHand,
        double maxAgeSec = 1.5)
    {
        grabberActorNr = 0;
        grabberIsLeftHand = false;
        if (botActorNr <= 0) return false;
        lock (gate)
        {
            foreach (var tp in players.Values)
            {
                if (ourBotActors.Contains(tp.ActorNumber) || tp.History.Count == 0) continue;
                var latest = tp.History[tp.History.Count - 1];
                if (!latest.Valid || (now - latest.Time) > maxAgeSec) continue;
                if (latest.LeftHandGrabbedActor == botActorNr && latest.LeftGrabbedHandIsLeft == botIsLeftHand)
                {
                    grabberActorNr = tp.ActorNumber;
                    grabberIsLeftHand = true;
                    return true;
                }
                if (latest.RightHandGrabbedActor == botActorNr && latest.RightGrabbedHandIsLeft == botIsLeftHand)
                {
                    grabberActorNr = tp.ActorNumber;
                    grabberIsLeftHand = false;
                    return true;
                }
            }
            return false;
        }
    }
}
