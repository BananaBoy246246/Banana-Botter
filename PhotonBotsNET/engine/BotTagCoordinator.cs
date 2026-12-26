using System;
using System.Collections.Generic;

namespace BotEngine;

public struct BotTagOverride
{
    public bool Active;
    public bool BodyWarp;
    public V3 Pos;
    public Q4 BodyRot;
    public V3 RHandPos;
    public Q4 RHandRot;
    public int TargetActor;
    public bool ForceImmediateSerialize;
}

public sealed class BotTagCoordinator
{
    private readonly Dictionary<int, BotTagOverride> slotOverrides = new();
    private readonly Dictionary<int, (int targetActor, int syncedFrames, double lockedAt)> slotSnapState = new();
    private readonly Dictionary<int, double> botLastRpcAt = new();
    private readonly Dictionary<int, double> targetLastRpcAt = new();

    private int lastTagGunSeq;
    private int activeGunTargetActor;
    private double activeGunExpiresAt;
    private int tagAllRoundRobin;

    public const double BotRpcCooldownSec = 0.15;
    public const double TargetRpcCooldownSec = 0.20;
    public const float FlickMaxReach = 4.8f;

    public void Reset()
    {
        slotOverrides.Clear();
        slotSnapState.Clear();
        botLastRpcAt.Clear();
        targetLastRpcAt.Clear();
        lastTagGunSeq = 0;
        activeGunTargetActor = 0;
        activeGunExpiresAt = 0;
        tagAllRoundRobin = 0;
    }

    public bool TryGetOverride(int slot, out BotTagOverride ov) => slotOverrides.TryGetValue(slot, out ov);

    public static bool IsAnyTagModActive(BotState s) =>
        s != null && (s.tagAll || s.tagAura || s.tagTarget || s.flickTag || s.autoInfectBots || s.tagGunSeq > 0);

    public void Update(
        IReadOnlyList<Bot> bots,
        BotState s,
        double now,
        float dt,
        bool requireJoined = true,
        Action<Bot, int, int, int> sendTagRpc = null)
    {
        slotOverrides.Clear();
        if (s == null || bots == null || bots.Count == 0)
        {
            slotSnapState.Clear();
            return;
        }

        if (s.tagGunSeq != lastTagGunSeq)
        {
            lastTagGunSeq = s.tagGunSeq;
            if (s.tagGunActor > 0)
            {
                activeGunTargetActor = s.tagGunActor;
                activeGunExpiresAt = now + 1.5;
            }
        }

        if (activeGunTargetActor > 0 && now > activeGunExpiresAt)
            activeGunTargetActor = 0;

        bool anyActive = s.tagAll || s.tagAura || s.tagTarget || s.flickTag || s.autoInfectBots || activeGunTargetActor > 0;
        if (!anyActive)
        {
            slotSnapState.Clear();
            return;
        }

        int gameModeViewId = s.gameModeViewId > 0 ? s.gameModeViewId : LobbyTracker.DetectedGameModeViewId;
        var infected = new HashSet<int>();
        if (s.localActorNr > 0 && s.gameModeViewId > 0 && s.infectedActors != null)
        {
            for (int i = 0; i < s.infectedActors.Length; i++)
            {
                if (s.infectedActors[i] > 0) infected.Add(s.infectedActors[i]);
            }
            LobbyTracker.SyncAuthoritativeInfected(s.infectedActors);
        }
        else
        {
            if (s.infectedActors != null)
            {
                for (int i = 0; i < s.infectedActors.Length; i++)
                {
                    if (s.infectedActors[i] > 0) infected.Add(s.infectedActors[i]);
                }
            }
            LobbyTracker.CopyTrackedInfected(infected);
        }

        if (activeGunTargetActor > 0 && infected.Contains(activeGunTargetActor))
            activeGunTargetActor = 0;

        var ourBotActors = new HashSet<int>();
        var infectedBots = new List<Bot>(bots.Count);
        var uninfectedBots = new List<Bot>(bots.Count);
        for (int i = 0; i < bots.Count; i++)
        {
            var b = bots[i];
            if (b == null) continue;
            if (requireJoined && !b.Joined) continue;
            if (b.ActorNumber > 0) ourBotActors.Add(b.ActorNumber);
            if (b.ActorNumber > 0 && infected.Contains(b.ActorNumber))
                infectedBots.Add(b);
            else
                uninfectedBots.Add(b);
        }

        // Gather non-bot players and their live world positions.
        var allPlayers = new List<(int actor, V3 pos)>(16);
        var seenActors = new HashSet<int>();
        var lobbyPoses = LobbyTracker.GetAllNonBotLatestPoses(now, 8.0);
        for (int i = 0; i < lobbyPoses.Count; i++)
        {
            int act = lobbyPoses[i].ActorNumber;
            if (act <= 0 || ourBotActors.Contains(act) || !seenActors.Add(act)) continue;
            allPlayers.Add((act, lobbyPoses[i].Pose.BodyPos));
        }

        if (s.localActorNr > 0 && !ourBotActors.Contains(s.localActorNr) && !seenActors.Contains(s.localActorNr))
        {
            V3 localPos = s.poseValid ? s.bodyPos : s.pos;
            if (float.IsFinite(localPos.x) && float.IsFinite(localPos.y) && float.IsFinite(localPos.z))
            {
                allPlayers.Add((s.localActorNr, localPos));
                seenActors.Add(s.localActorNr);
            }
        }

        var untaggedTargets = new List<(int actor, V3 pos)>(allPlayers.Count);
        var untaggedAllIncludingLocal = new List<(int actor, V3 pos)>(allPlayers.Count);
        var infectedPlayers = new List<(int actor, V3 pos)>(allPlayers.Count);

        for (int i = 0; i < allPlayers.Count; i++)
        {
            var p = allPlayers[i];
            if (infected.Contains(p.actor))
            {
                infectedPlayers.Add(p);
            }
            else
            {
                untaggedAllIncludingLocal.Add(p);
                if (!(s.tagNeverMe && s.localActorNr > 0 && p.actor == s.localActorNr))
                    untaggedTargets.Add(p);
            }
        }

        var usedSlots = new HashSet<int>();
        Action<Bot, int, int, int> rpcSender = sendTagRpc ?? ((b, tgt, vid, idx) => b.SendReportTagRpc(tgt, vid, idx));

        bool TrySnapAndTag(Bot bot, int targetActor, V3 targetPos, bool bodyWarp)
        {
            V3 snapPos;
            Q4 snapBodyRot;
            V3 handLocal;

            if (bodyWarp)
            {
                V3 toBot = new(bot.CurrentPos.x - targetPos.x, 0f, bot.CurrentPos.z - targetPos.z);
                float lenSq = toBot.x * toBot.x + toBot.z * toBot.z;
                float dirX = lenSq > 0.0001f ? toBot.x / (float)Math.Sqrt(lenSq) : 0f;
                float dirZ = lenSq > 0.0001f ? toBot.z / (float)Math.Sqrt(lenSq) : 1f;
                snapPos = new V3(targetPos.x + dirX * 0.38f, targetPos.y, targetPos.z + dirZ * 0.38f);
                snapBodyRot = RigMath.LookRotation(new V3(targetPos.x - snapPos.x, 0f, targetPos.z - snapPos.z));
                handLocal = new V3(0.08f, 0.0f, 0.44f);
            }
            else
            {
                // Bot Flick Tag: keep body stationary, reach right hand straight toward target (clamped to 4.8m)
                snapPos = bot.CurrentPos;
                snapBodyRot = bot.CurrentBodyRot;
                V3 worldDelta = new(targetPos.x - snapPos.x, targetPos.y - snapPos.y, targetPos.z - snapPos.z);
                float dLen = (float)Math.Sqrt(worldDelta.x * worldDelta.x + worldDelta.y * worldDelta.y + worldDelta.z * worldDelta.z);
                if (dLen > FlickMaxReach)
                {
                    float sc = FlickMaxReach / dLen;
                    worldDelta = new V3(worldDelta.x * sc, worldDelta.y * sc, worldDelta.z * sc);
                }
                handLocal = RigMath.Rotate(RigMath.Conjugate(snapBodyRot), worldDelta);
            }

            bool forceImm = false;
            bool firedRpc = false;

            if (!slotSnapState.TryGetValue(bot.Slot, out var st) || st.targetActor != targetActor)
            {
                // Frame 0: fastest aggressive 1-frame snap serialize BEFORE firing RPC_ReportTag
                slotSnapState[bot.Slot] = (targetActor, 1, now);
                forceImm = true;
            }
            else
            {
                slotSnapState[bot.Slot] = (targetActor, st.syncedFrames + 1, st.lockedAt);
                if (gameModeViewId > 0)
                {
                    bool botReady = !botLastRpcAt.TryGetValue(bot.Slot, out double lastB) || (now - lastB) >= BotRpcCooldownSec;
                    bool tgtReady = !targetLastRpcAt.TryGetValue(targetActor, out double lastT) || (now - lastT) >= TargetRpcCooldownSec;
                    if (botReady && tgtReady)
                    {
                        botLastRpcAt[bot.Slot] = now;
                        targetLastRpcAt[targetActor] = now;
                        rpcSender(bot, targetActor, gameModeViewId, s.reportTagRpcIndex);
                        firedRpc = true;
                    }
                }
            }

            slotOverrides[bot.Slot] = new BotTagOverride
            {
                Active = true,
                BodyWarp = bodyWarp,
                Pos = snapPos,
                BodyRot = snapBodyRot,
                RHandPos = handLocal,
                RHandRot = RigMath.Identity,
                TargetActor = targetActor,
                ForceImmediateSerialize = forceImm
            };
            usedSlots.Add(bot.Slot);
            return firedRpc;
        }

        // Bot Tag Gun (highest priority - respects explicit player shot even in Casual/uninfected lobbies)
        if (activeGunTargetActor > 0)
        {
            bool foundGun = false;
            V3 gunPos = default;
            for (int i = 0; i < untaggedAllIncludingLocal.Count; i++)
            {
                if (untaggedAllIncludingLocal[i].actor == activeGunTargetActor)
                {
                    gunPos = untaggedAllIncludingLocal[i].pos;
                    foundGun = true;
                    break;
                }
            }
            if (!foundGun)
            {
                for (int i = 0; i < allPlayers.Count; i++)
                {
                    if (allPlayers[i].actor == activeGunTargetActor)
                    {
                        gunPos = allPlayers[i].pos;
                        foundGun = true;
                        break;
                    }
                }
            }
            if (foundGun)
            {
                if (infectedBots.Count > 0)
                {
                    Bot bestBot = FindNearestFreeBot(infectedBots, usedSlots, gunPos);
                    if (bestBot != null)
                        TrySnapAndTag(bestBot, activeGunTargetActor, gunPos, bodyWarp: true);
                }
                else if (infectedPlayers.Count > 0 && uninfectedBots.Count > 0)
                {
                    Bot freeBot = FindNearestFreeBot(uninfectedBots, usedSlots, gunPos);
                    var lava = FindNearestPlayer(infectedPlayers, freeBot != null ? freeBot.CurrentPos : gunPos, float.MaxValue, out _);
                    if (freeBot != null && lava.actor > 0)
                    {
                        slotOverrides[freeBot.Slot] = new BotTagOverride
                        {
                            Active = true,
                            BodyWarp = true,
                            Pos = new V3(lava.pos.x, lava.pos.y, lava.pos.z),
                            BodyRot = RigMath.LookRotation(new V3(0f, 0f, 1f)),
                            RHandPos = new V3(0.08f, 0f, 0.35f),
                            RHandRot = RigMath.Identity,
                            TargetActor = lava.actor,
                            ForceImmediateSerialize = true
                        };
                        slotSnapState[freeBot.Slot] = (lava.actor, 1, now);
                        usedSlots.Add(freeBot.Slot);
                    }
                }
                else if (uninfectedBots.Count > 0)
                {
                    Bot bestBot = FindNearestFreeBot(uninfectedBots, usedSlots, gunPos);
                    if (bestBot != null)
                        TrySnapAndTag(bestBot, activeGunTargetActor, gunPos, bodyWarp: true);
                }
            }
        }

        // Bot Auto-Infect / Tag Self (uninfected bots snap onto nearest lava monkey so they get infected fast)
        if (s.autoInfectBots && infectedPlayers.Count > 0 && uninfectedBots.Count > 0)
        {
            for (int i = 0; i < uninfectedBots.Count; i++)
            {
                var b = uninfectedBots[i];
                if (usedSlots.Contains(b.Slot)) continue;
                var lava = FindNearestPlayer(infectedPlayers, b.CurrentPos, float.MaxValue, out _);
                if (lava.actor > 0)
                {
                    float bob = (float)Math.Sin(now * 9.0 + b.Slot * 1.3) * 0.14f;
                    V3 lavaPos = new(lava.pos.x, lava.pos.y + bob, lava.pos.z);
                    Q4 faceLava = RigMath.LookRotation(new V3(0f, 0f, 1f));
                    slotOverrides[b.Slot] = new BotTagOverride
                    {
                        Active = true,
                        BodyWarp = true,
                        Pos = lavaPos,
                        BodyRot = faceLava,
                        RHandPos = new V3(0.08f, 0f, 0.35f),
                        RHandRot = RigMath.Identity,
                        TargetActor = lava.actor,
                        ForceImmediateSerialize = !slotSnapState.ContainsKey(b.Slot)
                    };
                    slotSnapState[b.Slot] = (lava.actor, 1, now);
                    usedSlots.Add(b.Slot);
                }
            }
        }

        // Bot Tag All (round-robin sweep across all untagged non-protected players)
        if (s.tagAll && untaggedTargets.Count > 0 && infectedBots.Count > 0)
        {
            int assigned = 0;
            for (int i = 0; i < infectedBots.Count; i++)
            {
                var b = infectedBots[i];
                if (usedSlots.Contains(b.Slot)) continue;
                int idx = (tagAllRoundRobin + assigned) % untaggedTargets.Count;
                var tgt = untaggedTargets[idx];
                assigned++;
                if (TrySnapAndTag(b, tgt.actor, tgt.pos, bodyWarp: true))
                    tagAllRoundRobin = (idx + 1) % untaggedTargets.Count;
            }
        }

        // Bot Tag Target / Nearest
        if (s.tagTarget && untaggedTargets.Count > 0 && infectedBots.Count > 0)
        {
            (int actor, V3 pos) chosen = default;
            if (s.targetActor > 0)
            {
                for (int i = 0; i < untaggedTargets.Count; i++)
                {
                    if (untaggedTargets[i].actor == s.targetActor)
                    {
                        chosen = untaggedTargets[i];
                        break;
                    }
                }
            }
            if (chosen.actor <= 0)
            {
                V3 refPos = s.poseValid ? s.bodyPos : s.pos;
                chosen = FindNearestPlayer(untaggedTargets, refPos, float.MaxValue, out _);
            }
            if (chosen.actor > 0)
            {
                for (int i = 0; i < infectedBots.Count; i++)
                {
                    var b = infectedBots[i];
                    if (usedSlots.Contains(b.Slot)) continue;
                    TrySnapAndTag(b, chosen.actor, chosen.pos, bodyWarp: true);
                }
            }
        }

        // Bot Tag Aura (auto-tag anyone inside tagAuraRadius of an infected bot)
        if (s.tagAura && untaggedTargets.Count > 0 && infectedBots.Count > 0)
        {
            float auraR = Math.Clamp(s.tagAuraRadius <= 0f ? 4.5f : s.tagAuraRadius, 1.5f, 10.0f);
            for (int i = 0; i < infectedBots.Count; i++)
            {
                var b = infectedBots[i];
                if (usedSlots.Contains(b.Slot)) continue;
                var tgt = FindNearestPlayer(untaggedTargets, b.CurrentPos, auraR, out bool found);
                if (found)
                    TrySnapAndTag(b, tgt.actor, tgt.pos, bodyWarp: true);
            }
        }

        // Bot Flick Tag (no body warp - reach right hand out to slap nearby target within 4.8m)
        if (s.flickTag && untaggedTargets.Count > 0 && infectedBots.Count > 0)
        {
            for (int i = 0; i < infectedBots.Count; i++)
            {
                var b = infectedBots[i];
                if (usedSlots.Contains(b.Slot)) continue;
                var tgt = FindNearestPlayer(untaggedTargets, b.CurrentPos, FlickMaxReach, out bool found);
                if (found)
                    TrySnapAndTag(b, tgt.actor, tgt.pos, bodyWarp: false);
            }
        }

        // Prune stale snap states for bots no longer running any tag action.
        if (slotSnapState.Count > usedSlots.Count)
        {
            var stale = new List<int>();
            foreach (int slot in slotSnapState.Keys)
            {
                if (!usedSlots.Contains(slot)) stale.Add(slot);
            }
            for (int i = 0; i < stale.Count; i++)
                slotSnapState.Remove(stale[i]);
        }
    }

    private static Bot FindNearestFreeBot(List<Bot> bots, HashSet<int> usedSlots, V3 pos)
    {
        Bot best = null;
        float bestD2 = float.MaxValue;
        for (int i = 0; i < bots.Count; i++)
        {
            var b = bots[i];
            if (usedSlots.Contains(b.Slot)) continue;
            float dx = b.CurrentPos.x - pos.x, dy = b.CurrentPos.y - pos.y, dz = b.CurrentPos.z - pos.z;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 < bestD2) { bestD2 = d2; best = b; }
        }
        return best;
    }

    private static (int actor, V3 pos) FindNearestPlayer(List<(int actor, V3 pos)> list, V3 origin, float maxDist, out bool found)
    {
        found = false;
        (int actor, V3 pos) best = default;
        float maxD2 = maxDist < 1e9f ? maxDist * maxDist : float.MaxValue;
        float bestD2 = maxD2;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            float dx = p.pos.x - origin.x, dy = p.pos.y - origin.y, dz = p.pos.z - origin.z;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 <= bestD2)
            {
                bestD2 = d2;
                best = p;
                found = true;
            }
        }
        return best;
    }
}
