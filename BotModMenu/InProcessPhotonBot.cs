using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace YellowBotMenu
{
    internal sealed class LocalBotAuthConfig
    {
        public int slot;
        public string nick;
        public string room;
        public string region;
        public string zone;
        public string photonAppId;
        public string punVer;
        public string authVer;
        public string playFabTitleId;
        public string ticket;
        public string nonce;
        public string mothershipToken;
        public string mothershipEnvId;
        public string mothershipDeploymentId;
        public int colorRpcIndex = -1;
        public float r = 1f;
        public float g = 1f;
        public float b = 0f;
    }

    internal static class InProcessPhotonBot
    {
        private static readonly object cmdLock = new object();
        private static LocalBotAuthConfig pendingStart;
        private static bool pendingStop;

        private static LoadBalancingClient client;
        private static LocalBotAuthConfig activeCfg;
        private static LocalBotAuthConfig lastGoodCfg;
        private static bool spawned;
        private static bool firstBody = true;
        private static int viewId;
        private static int actorNumber;
        private static string joinedRoom = "";
        private static bool triedUpperFallback;
        private static float lastSerializeAt = -10f;
        private static float lastColorSyncAt = -10f;
        private static int lastRoomPlayerCount;
        private static int reconnectAttempts;
        private static float reconnectAt = -1f;
        private static float nextJoinRetryAt = -1f;
        private static float lastRetryLogAt = -10f;
        private static int joinRetryCount;
        private static bool authFailedDisconnect;
        private static bool authExpiredNotified;
        private const float JoinRetryIntervalSec = 0.25f;
        private static float lastReconnectRequestLogAt = -10f;
        private static readonly string[] FallbackRegions = { "us", "usw", "eu" };
        private static int regionIndex;
        private static string currentRegion = "us";
        private static bool pendingRegionSwitch;
        private static string nextRegionToConnect;
        private static int regionsTriedCount;
        private static Color lastSentColor;
        private static bool hasSentColor;
        private static Vector3 lastSentSyncPos;
        private static bool hasLastSentSyncPos;
        private static bool savedPhotonRates;
        private static int origSerializationRate = 10;
        private static int origSendRate = 20;

        public static bool IsActive => client != null || pendingStart != null || reconnectAt > 0f;
        public static bool IsJoined => client != null && client.State == ClientState.Joined && spawned && actorNumber > 0 && client.CurrentRoom != null;
        public static int ActorNumber => actorNumber;
        public static int ViewId => viewId;
        public static string CurrentRoom => joinedRoom;
        public static string StatusText { get; private set; } = "Off";

        internal static void EnqueueStart(LocalBotAuthConfig cfg)
        {
            if (cfg == null) return;
            lock (cmdLock)
            {
                pendingStop = false;
                pendingStart = cfg;
                reconnectAt = -1f;
                reconnectAttempts = 0;
            }
        }

        internal static void EnqueueStop()
        {
            lock (cmdLock)
            {
                pendingStart = null;
                pendingStop = true;
                lastGoodCfg = null;
                reconnectAt = -1f;
                reconnectAttempts = 0;
            }
        }

        internal static void StopImmediate()
        {
            lock (cmdLock)
            {
                pendingStart = null;
                pendingStop = false;
                lastGoodCfg = null;
                reconnectAt = -1f;
                reconnectAttempts = 0;
            }
            TeardownClient(notifyEngine: false, allowReconnect: false);
        }

        public static void Tick()
        {
            LocalBotAuthConfig toStart = null;
            bool doStop = false;
            lock (cmdLock)
            {
                if (pendingStop)
                {
                    doStop = true;
                    pendingStop = false;
                }
                if (pendingStart != null)
                {
                    toStart = pendingStart;
                    pendingStart = null;
                    doStop = true;
                }
            }

            if (doStop)
                TeardownClient(notifyEngine: toStart == null, allowReconnect: false);

            if (toStart != null)
                StartInternal(toStart);

            if (client == null && reconnectAt > 0f && Time.realtimeSinceStartup >= reconnectAt)
            {
                reconnectAt = -1f;
                if (PhotonNetwork.InRoom && BananaLegsWalkSim.ActiveBridge != null && BananaLegsWalkSim.ActiveBridge.Summoned &&
                    (BananaLegsWalkSim.ActiveBridge.Mode == 120 || BananaLegsWalkSim.BotLegsModeRequested))
                {
                    float nowLog = Time.realtimeSinceStartup;
                    if (reconnectAttempts <= 1 || nowLog - lastReconnectRequestLogAt >= 5.0f)
                    {
                        lastReconnectRequestLogAt = nowLog;
                        Log($"requesting fresh rejoin from BotEngine (attempt {reconnectAttempts})...");
                    }
                    BananaLegsWalkSim.ActiveBridge.SendLocalBotStatus(false, 0, 0, "rejoin_needed", currentRegion);
                    reconnectAt = nowLog + 2.0f;
                }
                else
                {
                    lastGoodCfg = null;
                    reconnectAttempts = 0;
                }
            }

            if (client == null) return;

            try
            {
                client.Service();
            }
            catch (Exception ex)
            {
                Log($"service error: {ex.Message}");
                TeardownClient(notifyEngine: true, allowReconnect: true);
                return;
            }

            if (pendingRegionSwitch && client != null &&
                (client.State == ClientState.Disconnected || client.State == ClientState.PeerCreated))
            {
                pendingRegionSwitch = false;
                currentRegion = string.IsNullOrWhiteSpace(nextRegionToConnect) ? "us" : nextRegionToConnect;
                triedUpperFallback = false;
                StatusText = $"Switching region to {currentRegion}...";
                Log($"switching region to {currentRegion} for \"{activeCfg?.room}\"");
                if (!client.ConnectToRegionMaster(currentRegion))
                {
                    Log($"ConnectToRegionMaster({currentRegion}) returned false");
                    TeardownClient(notifyEngine: true, allowReconnect: false);
                }
                return;
            }

            if (IsActive && !PhotonNetwork.InRoom)
            {
                Log("local player left room — disconnecting in-process bot.");
                lastGoodCfg = null;
                reconnectAt = -1f;
                reconnectAttempts = 0;
                nextJoinRetryAt = -1f;
                pendingRegionSwitch = false;
                TeardownClient(notifyEngine: true, allowReconnect: false);
                return;
            }

            if (client != null && client.State == ClientState.ConnectedToMasterServer &&
                nextJoinRetryAt > 0f && Time.realtimeSinceStartup >= nextJoinRetryAt && activeCfg != null)
            {
                nextJoinRetryAt = -1f;
                if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null && !string.IsNullOrEmpty(PhotonNetwork.CurrentRoom.Name))
                    activeCfg.room = PhotonNetwork.CurrentRoom.Name;
                if (!string.IsNullOrEmpty(activeCfg.room))
                {
                    client.OpJoinRoom(new EnterRoomParams { RoomName = activeCfg.room });
                }
            }

            if (IsJoined && spawned)
            {
                float now = Time.realtimeSinceStartup;
                int curCount = client.CurrentRoom != null ? client.CurrentRoom.PlayerCount : lastRoomPlayerCount;
                if (curCount > lastRoomPlayerCount && lastRoomPlayerCount > 0)
                {
                    SendInitialReliableState();
                    SyncColorIfChanged(force: true);
                }
                lastRoomPlayerCount = curCount;

                if (now - lastColorSyncAt >= 1.5f)
                {
                    lastColorSyncAt = now;
                    SyncColorIfChanged(force: false);
                }
                // Stale-watchdog fallback only: normal sends happen in exact 1:1 lockstep with VRRig.SerializeWriteShared.
                if (now - lastSerializeAt >= 0.20f)
                {
                    OnLocalRigSerialized(minInterval: 0.005f);
                }
            }
        }

        private static void StartInternal(LocalBotAuthConfig cfg)
        {
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.photonAppId) || string.IsNullOrWhiteSpace(cfg.ticket))
            {
                Log("invalid local_bot_spawn credentials");
                return;
            }

            activeCfg = cfg;
            lastGoodCfg = cfg;
            spawned = false;
            firstBody = true;
            actorNumber = 0;
            viewId = 0;
            joinedRoom = "";
            triedUpperFallback = false;
            hasSentColor = false;
            hasLastSentSyncPos = false;
            if (savedPhotonRates)
            {
                try
                {
                    PhotonNetwork.SerializationRate = origSerializationRate;
                    PhotonNetwork.SendRate = origSendRate;
                }
                catch { }
                savedPhotonRates = false;
            }
            lastRoomPlayerCount = 0;
            lastSerializeAt = -10f;
            lastColorSyncAt = -10f;
            StatusText = "Connecting...";

            string targetRoom = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null && !string.IsNullOrEmpty(PhotonNetwork.CurrentRoom.Name)
                ? PhotonNetwork.CurrentRoom.Name
                : (cfg.room ?? "").Trim();
            activeCfg.room = targetRoom;
            string liveCloudRegion = "";
            if (PhotonNetwork.InRoom && !string.IsNullOrWhiteSpace(PhotonNetwork.CloudRegion))
            {
                liveCloudRegion = PhotonNetwork.CloudRegion.Trim().ToLowerInvariant();
                int slash = liveCloudRegion.IndexOf('/');
                if (slash >= 0) liveCloudRegion = liveCloudRegion.Substring(0, slash);
            }
            string region = !string.IsNullOrWhiteSpace(liveCloudRegion)
                ? liveCloudRegion
                : (string.IsNullOrWhiteSpace(cfg.region) ? "us" : cfg.region.Trim().ToLowerInvariant());
            string zone = string.IsNullOrWhiteSpace(cfg.zone) ? "forest" : cfg.zone.Trim().ToLowerInvariant();
            nextJoinRetryAt = -1f;
            lastRetryLogAt = -10f;
            joinRetryCount = 0;
            authFailedDisconnect = false;
            authExpiredNotified = false;
            pendingRegionSwitch = false;
            nextRegionToConnect = null;
            regionsTriedCount = 0;
            currentRegion = region;
            regionIndex = Array.IndexOf(FallbackRegions, currentRegion);
            if (regionIndex < 0) regionIndex = 0;

            var authDict = new Dictionary<string, object>
            {
                { "AppId", cfg.playFabTitleId ?? "" },
                { "AppVersion", cfg.authVer ?? "" },
                { "Ticket", cfg.ticket ?? "" },
                { "Nonce", cfg.nonce ?? "" },
                { "MothershipEnvId", cfg.mothershipEnvId ?? "" },
                { "MothershipDeploymentId", cfg.mothershipDeploymentId ?? "" },
                { "MothershipToken", cfg.mothershipToken ?? "" },
                { "Zone", zone },
                { "SubZone", "None" },
                { "IsPublic", string.IsNullOrEmpty(targetRoom) }
            };

            var lbc = new LoadBalancingClient(ConnectionProtocol.Udp)
            {
                AppId = cfg.photonAppId,
                AppVersion = cfg.punVer,
                NickName = string.IsNullOrWhiteSpace(cfg.nick) ? "BananaBot" : cfg.nick
            };

            var peer = lbc.LoadBalancingPeer;
            if (peer != null)
            {
                peer.DisconnectTimeout = 30000;
                peer.SentCountAllowance = 9;
                peer.QuickResendAttempts = 3;
                peer.MaximumTransferUnit = 1200;
                peer.ReuseEventInstance = false;
            }

            lbc.AuthValues = new AuthenticationValues { AuthType = CustomAuthenticationType.Custom };
            lbc.AuthValues.SetAuthPostData(authDict);
            lbc.StateChanged += OnStateChanged;
            lbc.OpResponseReceived += OnOpResponse;
            client = lbc;

            Log($"connecting in-process to region={region} room=\"{targetRoom}\" punVer={cfg.punVer}");
            if (!lbc.ConnectToRegionMaster(region))
            {
                Log($"ConnectToRegionMaster({region}) returned false");
                TeardownClient(notifyEngine: true, allowReconnect: true);
            }
        }

        private static void OnStateChanged(ClientState from, ClientState to)
        {
            if (client == null || activeCfg == null) return;
            if (to == ClientState.ConnectedToMasterServer)
            {
                if (from == ClientState.Joining) return;
                if (nextJoinRetryAt > 0f) return;
                string room = activeCfg.room ?? "";
                if (string.IsNullOrEmpty(room))
                {
                    Log("no room name to join");
                    TeardownClient(notifyEngine: true, allowReconnect: false);
                    return;
                }
                StatusText = $"Joining {room}...";
                Log($"master connected ({currentRegion}), joining \"{room}\"...");
                client.OpJoinRoom(new EnterRoomParams { RoomName = room });
            }
            else if (to == ClientState.Joined)
            {
                actorNumber = client.LocalPlayer != null ? client.LocalPlayer.ActorNumber : 0;
                joinedRoom = client.CurrentRoom != null ? client.CurrentRoom.Name : (activeCfg.room ?? "");
                lastRoomPlayerCount = client.CurrentRoom != null ? client.CurrentRoom.PlayerCount : 1;
                reconnectAttempts = 0;
                reconnectAt = -1f;
                nextJoinRetryAt = -1f;
                joinRetryCount = 0;
                regionsTriedCount = 0;
                authFailedDisconnect = false;
                authExpiredNotified = false;
                StatusText = $"Joined {joinedRoom} (#{actorNumber})";
                if (!savedPhotonRates)
                {
                    origSerializationRate = PhotonNetwork.SerializationRate;
                    origSendRate = PhotonNetwork.SendRate;
                    savedPhotonRates = true;
                }
                try
                {
                    PhotonNetwork.SerializationRate = 30;
                    PhotonNetwork.SendRate = 30;
                }
                catch { }
                SpawnRig();
                BananaLegsWalkSim.ActiveLegBotActorNr = actorNumber;
                BananaLegsWalkSim.InvalidateLegBotRigCache();
                Log($"joined \"{joinedRoom}\" actor={actorNumber} view={viewId} (IN-PROCESS ZERO-IPC)");
                BananaLegsWalkSim.ActiveBridge?.SendLocalBotStatus(true, actorNumber, viewId, joinedRoom, currentRegion);
            }
            else if (to == ClientState.Disconnected && from != ClientState.PeerCreated)
            {
                if (pendingRegionSwitch)
                    return;
                if (authFailedDisconnect || client.DisconnectedCause == DisconnectCause.CustomAuthenticationFailed)
                {
                    if (!authExpiredNotified)
                    {
                        authExpiredNotified = true;
                        Log($"auth failed ({client.DisconnectedCause}) — requesting fresh auth from BotEngine...");
                        lastGoodCfg = null;
                        BananaLegsWalkSim.ActiveBridge?.SendLocalBotStatus(false, 0, 0, "auth_expired");
                    }
                    TeardownClient(notifyEngine: false, allowReconnect: false);
                    return;
                }
                Log($"disconnected ({client.DisconnectedCause})");
                TeardownClient(notifyEngine: true, allowReconnect: true);
            }
        }

        private static void OnOpResponse(OperationResponse resp)
        {
            if (resp == null || client == null || activeCfg == null) return;
            if (resp.ReturnCode == 0) return;

            if ((resp.OperationCode == OperationCode.Authenticate || resp.OperationCode == OperationCode.AuthenticateOnce) &&
                resp.ReturnCode == ErrorCode.CustomAuthenticationFailed)
            {
                authFailedDisconnect = true;
                if (!authExpiredNotified)
                {
                    authExpiredNotified = true;
                    Log($"auth rejected ({resp.ReturnCode}: {resp.DebugMessage}) — requesting fresh auth from BotEngine...");
                    lastGoodCfg = null;
                    BananaLegsWalkSim.ActiveBridge?.SendLocalBotStatus(false, 0, 0, "auth_expired");
                }
                TeardownClient(notifyEngine: false, allowReconnect: false);
                return;
            }

            if (resp.OperationCode == OperationCode.JoinGame && resp.ReturnCode == ErrorCode.GameFull)
            {
                joinRetryCount++;
                nextJoinRetryAt = Time.realtimeSinceStartup + JoinRetryIntervalSec;
                StatusText = $"Room {activeCfg.room} full — retrying ({joinRetryCount})...";
                float now = Time.realtimeSinceStartup;
                if (joinRetryCount == 1 || now - lastRetryLogAt >= 5.0f)
                {
                    lastRetryLogAt = now;
                    Log($"room \"{activeCfg.room}\" full (32765) — retrying every 0.25s (attempt {joinRetryCount})...");
                }
                return;
            }

            if (resp.OperationCode == OperationCode.JoinGame && resp.ReturnCode == ErrorCode.GameDoesNotExist)
            {
                if (!triedUpperFallback)
                {
                    string upper = (activeCfg.room ?? "").ToUpperInvariant();
                    if (!string.IsNullOrEmpty(upper) && !string.Equals(upper, activeCfg.room, StringComparison.Ordinal))
                    {
                        triedUpperFallback = true;
                        activeCfg.room = upper;
                        Log($"room not found; trying uppercase \"{upper}\"");
                        client.OpJoinRoom(new EnterRoomParams { RoomName = upper });
                        return;
                    }
                    triedUpperFallback = true;
                }

                if (regionsTriedCount < FallbackRegions.Length)
                {
                    regionsTriedCount++;
                    string liveReg = (PhotonNetwork.InRoom && !string.IsNullOrEmpty(PhotonNetwork.CloudRegion))
                        ? PhotonNetwork.CloudRegion.TrimEnd('*').Trim().ToLowerInvariant()
                        : null;
                    if (regionsTriedCount == 1 && !string.IsNullOrEmpty(liveReg) && !string.Equals(liveReg, currentRegion, StringComparison.OrdinalIgnoreCase))
                    {
                        nextRegionToConnect = liveReg;
                    }
                    else
                    {
                        regionIndex = (regionIndex + 1) % FallbackRegions.Length;
                        nextRegionToConnect = FallbackRegions[regionIndex];
                    }
                    pendingRegionSwitch = true;
                    Log($"\"{activeCfg.room}\" not found in {currentRegion}; switching to {nextRegionToConnect}...");
                    try { client.Disconnect(); } catch { }
                    return;
                }

                joinRetryCount++;
                nextJoinRetryAt = Time.realtimeSinceStartup + JoinRetryIntervalSec;
                StatusText = $"Waiting for {activeCfg.room} ({joinRetryCount})...";
                float now = Time.realtimeSinceStartup;
                if (joinRetryCount == 1 || now - lastRetryLogAt >= 5.0f)
                {
                    lastRetryLogAt = now;
                    Log($"\"{activeCfg.room}\" not found in {string.Join(", ", FallbackRegions)} — retrying every 0.25s (attempt {joinRetryCount})...");
                }
                return;
            }
            Log($"op {resp.OperationCode} failed code={resp.ReturnCode} msg={resp.DebugMessage}");
        }

        private static void SpawnRig()
        {
            if (client == null || client.LocalPlayer == null || activeCfg == null) return;
            viewId = actorNumber * 1000 + 1;
            int[] viewIds = { viewId, viewId + 1, viewId + 2, viewId + 3 };

            VRRig localRig = VRRig.LocalRig;
            Vector3 spawnPos = localRig != null ? (localRig.transform.position - Vector3.up * 0.53f) : new Vector3(-67f, 12f, -82f);
            float yaw = localRig != null ? localRig.transform.eulerAngles.y : 0f;
            Quaternion spawnRot = Quaternion.Euler(0f, yaw, 0f);
            Color col = localRig != null ? localRig.playerColor : new Color(activeCfg.r, activeCfg.g, activeCfg.b);

            string nick = string.IsNullOrWhiteSpace(activeCfg.nick) ? "BananaBot" : activeCfg.nick;
            client.NickName = nick;
            try
            {
                client.LocalPlayer.NickName = nick;
                client.LocalPlayer.SetCustomProperties(new Hashtable { { (byte)255, nick }, { "didTutorial", true } });
            }
            catch { }

            var spawnData = new Hashtable
            {
                { (byte)0, "Player Network Controller" },
                { (byte)1, spawnPos },
                { (byte)2, spawnRot },
                { (byte)4, viewIds },
                { (byte)5, new object[] { col.r, col.g, col.b } },
                { (byte)6, (int)(Time.realtimeSinceStartup * 1000f) },
                { (byte)7, viewId }
            };
            client.OpRaiseEvent(202, spawnData, new RaiseEventOptions { Receivers = ReceiverGroup.All, CachingOption = EventCaching.AddToRoomCache }, SendOptions.SendReliable);
            spawned = true;
            firstBody = true;

            SendColorRpc(col);
            SendInitialReliableState();
            try { client.LoadBalancingPeer?.SendOutgoingCommands(); } catch { }
        }

        private static void SendColorRpc(Color col)
        {
            if (client == null || activeCfg == null || viewId <= 0) return;
            try
            {
                var rpc = new Hashtable
                {
                    { (byte)0, viewId },
                    { (byte)2, client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(Time.realtimeSinceStartup * 1000f) },
                    { (byte)4, new object[] { col.r, col.g, col.b } }
                };
                if (activeCfg.colorRpcIndex >= 0)
                    rpc[(byte)5] = (byte)activeCfg.colorRpcIndex;
                else
                    rpc[(byte)3] = "RPC_InitializeNoobMaterial";
                client.OpRaiseEvent(200, rpc, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
                lastSentColor = col;
                hasSentColor = true;
            }
            catch { }
        }

        private static void SyncColorIfChanged(bool force = false)
        {
            VRRig localRig = VRRig.LocalRig;
            if (localRig == null) return;
            Color c = localRig.playerColor;
            if (force || !hasSentColor ||
                Mathf.Abs(c.r - lastSentColor.r) > 0.04f ||
                Mathf.Abs(c.g - lastSentColor.g) > 0.04f ||
                Mathf.Abs(c.b - lastSentColor.b) > 0.04f)
            {
                SendColorRpc(c);
            }
        }

        private static void SendInitialReliableState()
        {
            if (client == null || viewId <= 0) return;
            try
            {
                int relView = viewId + 1;
                var body = new object[]
                {
                    relView, false, null,
                    0x20L,
                    0, 0, 0, 0, 0, 0,
                    0, 0, 0, 0
                };
                int ts = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(Time.realtimeSinceStartup * 1000f);
                client.OpRaiseEvent(206, new object[] { ts, null, body }, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
            }
            catch { }
        }

        internal static void FlushLateUpdate()
        {
            if (!IsJoined || !spawned || client == null || client.State != ClientState.Joined || viewId <= 0) return;
            // Do NOT send extra out-of-sync Event 201 packets here - VRRig.SerializeWriteShared drives 1:1 paired sends
            // so botRig and mainPlayerRig arrive and lerp on identical ticks on every remote client.
            try { client.Service(); } catch { }
        }

        internal static void OnLocalRigSerialized(float minInterval = 0.005f)
        {
            if (!IsJoined || !spawned || client == null || client.State != ClientState.Joined || viewId <= 0) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastSerializeAt < minInterval) return;
            lastSerializeAt = now;

            VRRig localRig = VRRig.LocalRig;
            if (localRig == null) return;

            bool emotePlaying = BananaLegsWalkSim.IsLocalEmotePlaying;
            // Disable native right-hand hold weld whenever the right hand actively animates (emotes, Clap, HandsUp, Spider)
            // so remote clients never whip/detach the leg bot along with the swinging right hand.
            bool allowHoldWeld = !emotePlaying
                && !QuestFullBodyTracker.IsTrackingActive
                && BananaLegsWalkSim.CurrentGesture != BananaLegsWalkSim.WalkSimGesture.Clap
                && BananaLegsWalkSim.CurrentGesture != BananaLegsWalkSim.WalkSimGesture.HandsUp
                && BananaLegsWalkSim.CurrentAnimState != BananaLegsWalkSim.WalkSimAnimState.Spider;
            const float poseLeadSec = 0f;

            Vector3 legPos;
            Quaternion legBodyRot, legHeadRot, lRot, rRot;
            Vector3 lPos, rPos;

            if (emotePlaying &&
                BananaLegsWalkSim.TryGetLocalEmoteLegPose(out legPos, out legBodyRot, out legHeadRot, out lPos, out lRot, out rPos, out rRot))
            {
                // pose populated from active emote
            }
            else if (BananaLegsWalkSim.ComputeLocalMode120Pose(out legPos, out legBodyRot, out legHeadRot, out lPos, out lRot, out rPos, out rRot, poseLeadSec))
            {
                // pose populated from WalkSim / VR Mode 120
            }
            else
            {
                return;
            }

            bool hasIk = BananaLegsWalkSim.TryGetForwardKneeIkData(out Quaternion ikBodyInit, out Vector3 ikEL, out Vector3 ikER);
            if (hasIk && !emotePlaying && BananaLegsWalkSim.CurrentAnimState == BananaLegsWalkSim.WalkSimAnimState.Spider)
            {
                // Flip elbow poles upward so vanilla GorillaIK bends the back spider legs into a high ^ arch.
                ikEL = -ikEL;
                ikER = -ikER;
            }
            else if (hasIk && !emotePlaying && BananaLegsWalkSim.CurrentAnimState != BananaLegsWalkSim.WalkSimAnimState.Spider &&
                     QuestFullBodyTracker.IsTrackingActive && QuestFullBodyTracker.HasShKneePoles)
            {
                ikEL = QuestFullBodyTracker.ShKneePoleBotL;
                ikER = QuestFullBodyTracker.ShKneePoleBotR;
            }
            int holdViewId = 0;
            Vector3 holdOff = Vector3.zero;
            bool hasHold = allowHoldWeld && BananaLegsWalkSim.TryGetNativeHoldWeld(out holdViewId, out holdOff) && holdViewId > 0;

            // Zero backward drag: always send exact legPos in lockstep with VRRig.SerializeWriteShared.
            Vector3 finalSyncPos = legPos;
            bool teleport = firstBody || (hasLastSentSyncPos && (finalSyncPos - lastSentSyncPos).sqrMagnitude > 1.05f);
            lastSentSyncPos = finalSyncPos;
            hasLastSentSyncPos = true;
            int packedFields = (teleport ? 256 : 0) | (hasHold ? (0x400 | 0x800) : 0);
            short packedCompetitiveData = (short)(90 | (22 << 8));
            long packedGTPlayerStats = 20L | (90L << 16) | (90L << 32);

            var stream = new List<object>(24)
            {
                viewId,
                false,
                null,
                BitPackUtils.PackQuaternionForNetwork(legHeadRot),
                BitPackUtils.PackQuaternionForNetwork(legBodyRot),
                hasIk
            };
            if (hasIk)
            {
                stream.Add(BitPackUtils.PackQuaternionForNetwork(ikBodyInit));
                stream.Add((short)BitPackUtils.PackRelativePos16(ikEL, Vector3.zero, 1f));
                stream.Add((short)BitPackUtils.PackRelativePos16(ikER, Vector3.zero, 1f));
            }
            stream.Add(BitPackUtils.PackHandPosRotForNetwork(rPos, rRot));
            stream.Add(BitPackUtils.PackHandPosRotForNetwork(lPos, lRot));
            stream.Add(BitPackUtils.PackWorldPosForNetwork(finalSyncPos));
            stream.Add(0);
            stream.Add(packedFields);
            stream.Add(packedCompetitiveData);
            if (hasHold)
            {
                stream.Add(holdViewId);
                stream.Add(0);
                stream.Add(false);
                stream.Add(true);
                stream.Add(holdOff);
            }
            stream.Add(packedGTPlayerStats);
            stream.Add(0);

            int ts = client.LoadBalancingPeer != null ? client.LoadBalancingPeer.ServerTimeInMilliSeconds : (int)(now * 1000f);
            object[] payload = { ts, null, stream.ToArray() };

            bool reliableTick = firstBody;
            firstBody = false;
            try
            {
                if (reliableTick)
                {
                    client.OpRaiseEvent(206, payload, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, new SendOptions { Reliability = true, Channel = 0 });
                    SendInitialReliableState();
                }
                else
                {
                    client.OpRaiseEvent(201, payload, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, new SendOptions { Reliability = false, Channel = 0 });
                }
                // Immediately flush BOTH UDP peers back-to-back so main player + leg bot leave the PC in the exact same millisecond
                try { PhotonNetwork.NetworkingClient?.LoadBalancingPeer?.SendOutgoingCommands(); } catch { }
                client.LoadBalancingPeer?.SendOutgoingCommands();
            }
            catch { }
        }

        private static void TeardownClient(bool notifyEngine, bool allowReconnect)
        {
            var old = client;
            bool wasJoined = actorNumber > 0 || spawned;
            client = null;
            activeCfg = null;
            spawned = false;
            firstBody = true;
            actorNumber = 0;
            viewId = 0;
            joinedRoom = "";
            lastRoomPlayerCount = 0;
            hasSentColor = false;
            hasLastSentSyncPos = false;
            if (savedPhotonRates)
            {
                try
                {
                    PhotonNetwork.SerializationRate = origSerializationRate;
                    PhotonNetwork.SendRate = origSendRate;
                }
                catch { }
                savedPhotonRates = false;
            }
            nextJoinRetryAt = -1f;
            joinRetryCount = 0;
            pendingRegionSwitch = false;
            nextRegionToConnect = null;
            regionsTriedCount = 0;
            authFailedDisconnect = false;
            authExpiredNotified = false;
            StatusText = "Off";
            BananaLegsWalkSim.ActiveLegBotActorNr = 0;
            BananaLegsWalkSim.InvalidateLegBotRigCache();

            if (old != null)
            {
                try { old.StateChanged -= OnStateChanged; } catch { }
                try { old.OpResponseReceived -= OnOpResponse; } catch { }
                try { if (old.IsConnected) old.Disconnect(); } catch { }
            }
            if (notifyEngine && wasJoined)
            {
                BananaLegsWalkSim.ActiveBridge?.SendLocalBotStatus(false, 0, 0, "");
            }
            if (allowReconnect && PhotonNetwork.InRoom &&
                BananaLegsWalkSim.ActiveBridge != null && BananaLegsWalkSim.ActiveBridge.Summoned)
            {
                reconnectAttempts++;
                reconnectAt = Time.realtimeSinceStartup + JoinRetryIntervalSec;
                StatusText = $"Rejoining ({reconnectAttempts})...";
            }
        }

        private static void Log(string msg)
        {
            string line = $"[InProcessPhotonBot] {msg}";
            try { Debug.Log(line); } catch { }
            try { BananaLegsWalkSim.ActiveBridge?.AddLocalLog(line); } catch { }
        }
    }
}
