using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Concentus;
using Concentus.Enums;
using Concentus.Structs;
using ExitGames.Client.Photon;
using Photon.Realtime;

namespace BotEngine;

public sealed class VoiceClient
{
    public const string DefaultVoiceAppId = "c5fddf06-024c-41f9-81ec-9411dc9c1b27";
    private const string VoiceRoomSuffix = "_voice_";
    private const int SamplingRate = 24000;
    private const int Channels = 1;
    private const int FrameDurationUs = 60000;
    private const int CodecAudioOpus = 11;
    private const byte VoiceChannel = 2;
    private const byte EvVoice = 202;
    private const byte EvVoiceFrame = 203;
    private const byte FlagEndOfStream = 0x08;
    private const int MaxQueuedFrames = 2;

    public bool Joined => client != null && client.State == ClientState.Joined;
    public bool IsTransmitting => Joined && (Clock.Now - lastTxTime) < 0.25;
    internal byte CurrentVoiceId => voiceId;
    internal byte CurrentEvNumber => evNumber;
    internal int PendingFrameCount { get { lock (qLock) return playback.Count; } }
    internal bool HasPendingStopFrame { get { lock (qLock) return pendingStopFrame != null; } }
    internal bool HasPendingNaturalEnd { get { lock (qLock) return pendingNaturalEndFrame != null; } }
    internal bool HasPendingRemoveVoice { get { lock (qLock) return pendingRemoveVoice; } }
    internal double NextFrameAt => Volatile.Read(ref nextFrameAt);
    public bool Failed;
    public string Error;
    public int BotSlot { get; set; } = -1;

    private LoadBalancingClient client;
    private volatile bool pendingConnectOnTick;
    private string connectVoiceVer = "";
    private readonly int rigViewId;
    private readonly string punRoom;
    private readonly string region;
    private readonly string zone;
    private int registeredVoiceActorNr;
    private byte voiceId = 1;
    private byte evNumber;
    private bool announced;
    private double nextFrameAt;
    private double lastTxTime = -10.0;
    private readonly Queue<byte[]> playback = new();
    private byte[] pendingStopFrame;
    private byte[] pendingNaturalEndFrame;
    private bool pendingRemoveVoice;
    private bool voiceNeedsReannounce;
    private double postJoinReannounceAt;
    private readonly object qLock = new();

    public VoiceClient(int rigViewId, string punRoom, string region, string zone = "forest")
    {
        this.rigViewId = rigViewId;
        this.punRoom = punRoom;
        this.region = region;
        this.zone = string.IsNullOrEmpty(zone) ? "forest" : zone;
    }

    public async Task Connect(AuthBundle bundle)
    {
        try
        {
            var cfg = Auth.Config;
            string voiceAppId = string.IsNullOrEmpty(cfg.photonVoiceAppId) ? DefaultVoiceAppId : cfg.photonVoiceAppId;
            // PhotonVoiceNetwork uses Settings.AppVersion without "_2.40".
            string voiceVer = Auth.StripPunVersion(!string.IsNullOrEmpty(cfg.photonVoiceAppVersion) ? cfg.photonVoiceAppVersion : cfg.photonAppVersion);
            string authVer = Auth.StripPunVersion(!string.IsNullOrEmpty(cfg.photonAuthAppVersion) ? cfg.photonAuthAppVersion : cfg.photonAppVersion);

            string nonce = await bundle.NewNonce();
            var authDict = new Dictionary<string, object>
            {
                { "AppId", cfg.playfabTitleId },
                { "AppVersion", authVer },
                { "Ticket", bundle.SessionTicket },
                { "Nonce", nonce },
                { "MothershipEnvId", cfg.mothershipEnvId },
                { "MothershipDeploymentId", cfg.mothershipDeploymentId },
                { "MothershipToken", bundle.MothershipToken },
                { "Zone", zone },
                { "SubZone", "none" },
                { "IsPublic", true }
            };

            var c = new LoadBalancingClient(ConnectionProtocol.Udp)
            {
                AppId = voiceAppId,
                AppVersion = voiceVer,
                NickName = "voice"
            };
            c.AuthValues = new AuthenticationValues { AuthType = CustomAuthenticationType.Custom };
            c.AuthValues.SetAuthPostData(authDict);
            c.StateChanged += OnState;
            c.OpResponseReceived += OnOpResponse;
            c.EventReceived += OnVoiceEvent;

            // voice events ride channel 2; the peer defaults to 2 channels (0,1)
            try { c.LoadBalancingPeer.ChannelCount = 4; } catch { }
            Bot.ConfigureReliablePeer(c.LoadBalancingPeer, maxUnreliable: 16);

            connectVoiceVer = voiceVer;
            pendingConnectOnTick = true;
            client = c;
        }
        catch (Exception e)
        {
            Failed = true;
            Error = "voice connect: " + e.Message;
            Log.Write($"[voice] {Error}");
        }
    }

    private void OnOpResponse(OperationResponse response)
    {
        if (response.ReturnCode == 0) return;

        string msg = response.DebugMessage;
        if (response.Parameters != null && response.Parameters.TryGetValue(230, out object am) && am is string s)
            msg = s;
        Log.Write($"[voice] op {response.OperationCode} failed ({response.ReturnCode}: {msg})");

        if (response.OperationCode == 230 || response.OperationCode == 231 || response.OperationCode == 226 || response.OperationCode == 227)
        {
            Failed = true;
            Error = $"voice op {response.OperationCode} ({response.ReturnCode}): {msg}";
        }
    }

    private void OnState(ClientState from, ClientState to)
    {
        var c = client;
        if (c == null) return;
        if (to == ClientState.ConnectedToMasterServer)
        {
            Log.Write($"[voice] master ok, joining {punRoom + VoiceRoomSuffix}");
            c.OpJoinOrCreateRoom(new EnterRoomParams
            {
                RoomName = punRoom + VoiceRoomSuffix,
                RoomOptions = new RoomOptions { IsVisible = false, IsOpen = true, PublishUserId = true }
            });
        }
        else if (to == ClientState.Joined && !announced)
        {
            registeredVoiceActorNr = c.LocalPlayer?.ActorNumber ?? 0;
            if (registeredVoiceActorNr > 0) VoiceRelay.RegisterBotVoiceActor(registeredVoiceActorNr);
            int peers = Math.Max(0, (c.CurrentRoom?.PlayerCount ?? 1) - 1);
            Log.Write($"[voice] joined {punRoom + VoiceRoomSuffix} slot={BotSlot} actor={registeredVoiceActorNr} peers={peers} rig={rigViewId}");
            Announce();
            announced = true;
            postJoinReannounceAt = Clock.Now + 1.2;
            MicPipeline.Subscribe(this);
        }
        else if (to == ClientState.Disconnected)
        {
            postJoinReannounceAt = 0;
            if (registeredVoiceActorNr > 0)
            {
                VoiceRelay.UnregisterBotVoiceActor(registeredVoiceActorNr);
                registeredVoiceActorNr = 0;
            }
            if (!Failed && c.State != ClientState.Joined)
            {
                Failed = true;
                Error = "voice disconnected: " + c.DisconnectedCause;
                Log.Write($"[voice] {Error}");
            }
        }
    }

    private void OnVoiceEvent(EventData e)
    {
        if (e == null) return;

        if (e.Code == EventCode.Join)
        {
            var c = client;
            int myActor = c?.LocalPlayer?.ActorNumber ?? 0;
            if (e.Sender > 0 && e.Sender != myActor)
                Announce(new[] { e.Sender });
            return;
        }

        if (e.Code == EvVoice)
        {
            if (e.CustomData is object[] arr && arr.Length >= 3)
            {
                if (arr[0] is byte m0 && m0 == 0 && arr[1] is byte sub && sub == 1 && arr[2] is object[] infos)
                {
                    foreach (object item in infos)
                    {
                        if (item is IDictionary infoDict)
                            VoiceRelay.OnVoiceInfo(e.Sender, infoDict);
                    }
                }
                else if (arr[0] is byte vId && vId != 0 && arr[1] is byte evNum && arr[2] is byte[] payload && payload.Length > 0)
                {
                    VoiceRelay.OnVoiceFrame(e.Sender, vId, evNum, payload);
                }
            }
            return;
        }

        if (e.Code == EvVoiceFrame)
        {
            byte[] buf = null;
            int offset = 0;
            int count = 0;
            if (e.CustomData is ByteArraySlice slice && slice.Buffer != null)
            {
                buf = slice.Buffer;
                offset = slice.Offset;
                count = slice.Count;
            }
            else if (e.CustomData is byte[] raw)
            {
                buf = raw;
                offset = 0;
                count = raw.Length;
            }

            if (buf == null || count < 4) return;
            byte dataOffset = buf[offset];
            byte voiceId = buf[offset + 1];
            byte evNum = buf[offset + 2];
            int frameLen = count - dataOffset;
            if (dataOffset < 3 || frameLen <= 0 || frameLen > 500) return;

            var opus = new byte[frameLen];
            Buffer.BlockCopy(buf, offset + dataOffset, opus, 0, frameLen);
            VoiceRelay.OnVoiceFrame(e.Sender, voiceId, evNum, opus);
        }
    }

    /// <summary>Event 202: broadcast our stream description (Opus 24k mono 60ms, userdata = rig view id).</summary>
    public void Announce(int[] targetActors = null)
    {
        var c = client;
        if (c == null || c.State != ClientState.Joined) return;
        if (targetActors == null)
            voiceNeedsReannounce = false;
        // Must be Dictionary<byte,object>, not Hashtable: Photon serializes a Hashtable as
        // wire type 0x68 which the client deserializes back to Hashtable, but Photon Voice
        // casts the payload to Dictionary<byte,object> -> InvalidCastException. A byte-keyed
        // Dictionary serializes as 0x54 and round-trips to Dictionary<byte,object>.
        var info = new Dictionary<byte, object>
        {
            { 1, voiceId },               // (byte) VoiceId
            { 2, SamplingRate },          // (int)
            { 3, Channels },              // (int)
            { 4, FrameDurationUs },       // (int)
            { 5, MicPipeline.Bitrate },   // (int)
            { 6, 0 }, { 7, 0 }, { 8, 0 }, { 9, 0 },  // (int) video zeros
            { 10, rigViewId },            // (int) UserData = PhotonView id
            { 11, (byte)((evNumber - 1) & 0xFF) }, // (byte) LastEventNumber so first SendFrame has byteDiff == 1
            { 12, CodecAudioOpus }        // (int) Codec - must be int, byte throws
        };
        var content = new object[] { (byte)0, (byte)1, new object[] { info } };
        var opts = (targetActors != null && targetActors.Length > 0)
            ? new RaiseEventOptions { TargetActors = targetActors }
            : new RaiseEventOptions { Receivers = ReceiverGroup.Others };
        var send = new SendOptions { Reliability = true, Channel = VoiceChannel };
        try { c.OpRaiseEvent(EvVoice, content, opts, send); c.Service(); } catch { }
    }

    private void SendRemoveVoice()
    {
        var c = client;
        if (c == null || c.State != ClientState.Joined) return;
        byte removedId = voiceId;
        // Photon Voice VoiceRemove subcode=2 tears down remote Speaker buffers immediately instead of draining ~300ms tail audio.
        var content = new object[] { (byte)0, (byte)2, new byte[] { removedId } };
        var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
        var send = new SendOptions { Reliability = true, Channel = VoiceChannel };
        try { c.OpRaiseEvent(EvVoice, content, opts, send); } catch { }
        // Rotate VoiceId after removal so remote Photon Voice clients always bind a fresh Speaker cleanly on next Announce.
        RotateVoiceId();
    }

    internal void RotateVoiceId()
    {
        voiceId = voiceId >= 250 ? (byte)1 : (byte)(voiceId + 1);
    }

    public void Enqueue(byte[] opusFrame)
    {
        if (opusFrame == null || opusFrame.Length == 0) return;
        lock (qLock)
        {
            while (playback.Count >= MaxQueuedFrames) playback.Dequeue();
            pendingStopFrame = null;
            pendingNaturalEndFrame = null;
            playback.Enqueue(opusFrame);
        }
    }

    /// <summary>
    /// Marks the natural end of a clip after all queued frames are transmitted, sending FlagEndOfStream
    /// without clearing playback or emitting VoiceRemove so remote Speakers finish playing cleanly.
    /// </summary>
    public void EnqueueNaturalEnd(byte[] silentOpus)
    {
        if (silentOpus == null || silentOpus.Length == 0) return;
        lock (qLock)
        {
            pendingNaturalEndFrame = silentOpus;
        }
    }

    public void FlushAndStop(byte[] silentOpus = null)
    {
        lock (qLock)
        {
            playback.Clear();
            pendingStopFrame = silentOpus;
            pendingNaturalEndFrame = null;
            pendingRemoveVoice = false; // Keep Gorilla Tag Speaker linked; reliable FlagEndOfStream flushes audioOutput immediately.
        }
        lastTxTime = -10.0;
    }

    public void AlignStart(double startAt)
    {
        Volatile.Write(ref nextFrameAt, startAt);
    }

    /// <summary>
    /// Flushes stale queued frames and aligns the shared start barrier WITHOUT emitting VoiceRemove,
    /// so switching clips never destroys and recreates active remote Photon Voice Speakers.
    /// </summary>
    public void PrepareSyncedStart(double startAt)
    {
        lock (qLock)
        {
            playback.Clear();
            pendingStopFrame = null;
            pendingNaturalEndFrame = null;
            pendingRemoveVoice = false;
        }
        Volatile.Write(ref nextFrameAt, startAt);
    }

    /// <summary>Advance the connection and, every 60 ms, send one queued Opus frame.</summary>
    public void Tick()
    {
        var c = client;
        if (c == null || Failed) return;
        try
        {
            if (pendingConnectOnTick)
            {
                pendingConnectOnTick = false;
                if (!c.ConnectToRegionMaster(region))
                {
                    Failed = true;
                    Error = "voice ConnectToRegionMaster failed";
                    Log.Write($"[voice] {Error} ({region}, ver={connectVoiceVer})");
                    return;
                }
                Log.Write($"[voice] connecting slot={BotSlot} ({region}, ver={connectVoiceVer}) for {punRoom + VoiceRoomSuffix}");
            }

            c.Service();

            double now = Clock.Now;
            if (c.State == ClientState.Joined)
            {
                if (postJoinReannounceAt > 0 && now >= postJoinReannounceAt)
                {
                    postJoinReannounceAt = 0;
                    Announce();
                }
                byte[] stopFrame = null;
                bool doRemove;
                lock (qLock)
                {
                    doRemove = pendingRemoveVoice;
                    pendingRemoveVoice = false;
                    if (pendingStopFrame != null)
                    {
                        stopFrame = pendingStopFrame;
                        pendingStopFrame = null;
                        playback.Clear();
                    }
                }
                if (stopFrame != null)
                    SendFrame(stopFrame, FlagEndOfStream, markTransmitting: false, reliable: true);
                if (doRemove)
                {
                    SendRemoveVoice();
                    voiceNeedsReannounce = true;
                }
                if (stopFrame != null || doRemove)
                {
                    if (Volatile.Read(ref nextFrameAt) <= now)
                        Volatile.Write(ref nextFrameAt, now);
                    try { c.Service(); } catch { }
                }

                double curNext = Volatile.Read(ref nextFrameAt);
                if (now >= curNext)
                {
                    byte[] frame = null;
                    byte[] naturalEnd = null;
                    lock (qLock)
                    {
                        if (playback.Count > 0)
                            frame = playback.Dequeue();
                        else if (pendingNaturalEndFrame != null)
                        {
                            naturalEnd = pendingNaturalEndFrame;
                            pendingNaturalEndFrame = null;
                        }
                    }
                    if (frame != null)
                    {
                        const double frameSec = FrameDurationUs / 1000000.0;
                        double updated = (now - curNext > frameSec * 2.0) ? (now + frameSec) : (curNext + frameSec);
                        Volatile.Write(ref nextFrameAt, updated);
                        if (voiceNeedsReannounce)
                            Announce();
                        SendFrame(frame);
                        try { c.Service(); } catch { }
                    }
                    else if (naturalEnd != null)
                    {
                        SendFrame(naturalEnd, FlagEndOfStream, markTransmitting: false, reliable: true);
                        try { c.Service(); } catch { }
                    }
                }
            }
        }
        catch (Exception e)
        {
            Failed = true;
            Error = "voice tick: " + e.Message;
            Log.Write($"[voice] {Error}");
        }
    }

    private void SendFrame(byte[] opus, byte flags = 0, bool markTransmitting = true, bool reliable = false)
    {
        var c = client;
        if (c == null || c.State != ClientState.Joined) return;
        var payload = new byte[4 + opus.Length];
        payload[0] = 4;           // data offset
        payload[1] = voiceId;
        payload[2] = evNumber;
        payload[3] = flags;
        Buffer.BlockCopy(opus, 0, payload, 4, opus.Length);

        var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
        var send = new SendOptions { Reliability = reliable, Channel = VoiceChannel };
        try { c.OpRaiseEvent(EvVoiceFrame, payload, opts, send); } catch { }
        evNumber = (byte)((evNumber + 1) & 0xff);
        if (markTransmitting)
            lastTxTime = Clock.Now;

        txFrames++;
        if (txFrames == 1 || txFrames % 60 == 0)
            Log.Write($"[voice] tx slot={BotSlot} {txFrames} frames (last {payload.Length}B ev={payload[2]})");
    }

    private int txFrames;

    public void Leave()
    {
        postJoinReannounceAt = 0;
        if (registeredVoiceActorNr > 0)
        {
            VoiceRelay.UnregisterBotVoiceActor(registeredVoiceActorNr);
            registeredVoiceActorNr = 0;
        }
        MicPipeline.Unsubscribe(this);
        try { if (client != null) { if (Joined) client.OpLeaveRoom(false); client.Disconnect(); } } catch { }
        client = null;
        lock (qLock)
        {
            playback.Clear();
            pendingStopFrame = null;
            pendingNaturalEndFrame = null;
        }
    }

    private static float Now() => (float)Clock.Now;
}

/// <summary>
/// Links remote Photon Voice actors to PUN rig actors via VoiceInfo UserData (viewId) and
/// decodes the targeted player's Opus stream into 24 kHz mono PCM for MicPipeline relay.
/// </summary>
public static class VoiceRelay
{
    private static readonly object gate = new();
    private static readonly HashSet<int> botVoiceActors = new();
    private static readonly Dictionary<(int actor, byte voiceId), int> voiceToPunActor = new();
    private static readonly Dictionary<int, int> voiceActorLastPun = new();
    private static readonly Dictionary<(int actor, byte voiceId), byte> lastEvNum = new();
    private static readonly Dictionary<(int actor, byte voiceId), double> lastEvTime = new();
    private static readonly Dictionary<(int actor, byte voiceId), OpusDecoder> decoders = new();
    private static readonly HashSet<(int actor, byte voiceId)> loggedLinks = new();
    private static readonly HashSet<(int actor, byte voiceId)> loggedUnlinked = new();
    private static readonly Dictionary<int, double> lastPunActorVoiceAt = new();
    private static double lastAnyRemoteVoiceAt = -100.0;
    private static volatile int targetPunActorNr;

    public static int TargetPunActorNr => targetPunActorNr;

    public static void RegisterBotVoiceActor(int actorNr)
    {
        if (actorNr <= 0) return;
        lock (gate) botVoiceActors.Add(actorNr);
    }

    public static void UnregisterBotVoiceActor(int actorNr)
    {
        if (actorNr <= 0) return;
        lock (gate) botVoiceActors.Remove(actorNr);
    }

    public static void SetTargetPunActor(int punActorNr)
    {
        targetPunActorNr = punActorNr;
    }

    internal static void RecordVoiceActivityForTest(int punActor, double atTime)
    {
        if (punActor <= 0) return;
        lock (gate)
        {
            lastPunActorVoiceAt[punActor] = atTime;
            if (atTime > lastAnyRemoteVoiceAt) lastAnyRemoteVoiceAt = atTime;
        }
    }

    public static bool IsTargetTalking(double quietGraceSeconds = 0.60) =>
        IsTargetTalkingAt(Clock.Now, quietGraceSeconds);

    internal static bool IsTargetTalkingAt(double now, double quietGraceSeconds = 0.60)
    {
        int actor = targetPunActorNr > 0
            ? targetPunActorNr
            : (AiBotBrain.TargetSpeakerActor > 0 ? AiBotBrain.TargetSpeakerActor : AiBotBrain.LastSpeakerActor);
        lock (gate)
        {
            if (actor > 0)
                return lastPunActorVoiceAt.TryGetValue(actor, out double t) && (now - t) < quietGraceSeconds;
            return (now - lastAnyRemoteVoiceAt) < quietGraceSeconds;
        }
    }

    public static void Clear()
    {
        lock (gate)
        {
            botVoiceActors.Clear();
            voiceToPunActor.Clear();
            voiceActorLastPun.Clear();
            lastEvNum.Clear();
            lastEvTime.Clear();
            decoders.Clear();
            loggedLinks.Clear();
            loggedUnlinked.Clear();
            lastPunActorVoiceAt.Clear();
            lastAnyRemoteVoiceAt = -100.0;
            targetPunActorNr = 0;
        }
    }

    internal static bool TryGetLinkedPunActor(int voiceActor, byte voiceId, out int punActor)
    {
        lock (gate)
            return voiceToPunActor.TryGetValue((voiceActor, voiceId), out punActor) ||
                   voiceActorLastPun.TryGetValue(voiceActor, out punActor);
    }

    public static void OnVoiceInfo(int voiceActor, IDictionary info)
    {
        if (voiceActor <= 0 || info == null) return;

        byte voiceId = 1;
        if (info.Contains((byte)1) && TryToInt(info[(byte)1], out int vid))
            voiceId = (byte)vid;

        int punViewId = 0;
        if (info.Contains((byte)10))
            TryExtractPunViewId(info[(byte)10], out punViewId);
        if (punViewId <= 0) return;

        int punActor = punViewId / 1000;
        if (punActor <= 0) return;

        lock (gate)
        {
            if (botVoiceActors.Contains(voiceActor)) return;
            var key = (voiceActor, voiceId);
            voiceToPunActor[key] = punActor;
            voiceActorLastPun[voiceActor] = punActor;
            if (loggedLinks.Add(key))
                Log.Write($"[voice] linked remote voice actor={voiceActor} v={voiceId} -> punActor=#{punActor}");
        }
    }

    public static void OnVoiceFrame(int voiceActor, byte voiceId, byte evNum, byte[] opus)
    {
        if (voiceActor <= 0 || opus == null || opus.Length == 0) return;
        bool wantCopy = MicPipeline.CopyTargetMic;
        bool wantAi = AiBotBrain.ShouldListenLobby;

        short[] pcm = null;
        int sampleCount = 0;
        int punActor = 0;
        bool matchesCopyTarget = false;
        bool aiAllowed = false;
        string aiSpeakerNick = null;
        double now = Clock.Now;

        lock (gate)
        {
            if (botVoiceActors.Contains(voiceActor)) return;

            var key = (voiceActor, voiceId);
            bool linked = voiceToPunActor.TryGetValue(key, out punActor) && punActor > 0;
            if (!linked && voiceActorLastPun.TryGetValue(voiceActor, out int fallbackPun) && fallbackPun > 0)
            {
                punActor = fallbackPun;
                linked = true;
            }

            if (!linked)
            {
                if (!wantAi)
                {
                    if (opus.Length >= 8) lastAnyRemoteVoiceAt = now;
                    return;
                }
                if (AiBotBrain.EffectiveListenMode == 0)
                {
                    // Decode unlinked players (e.g. already in room before bots joined) for AI Mode "All Lobby Players".
                    punActor = 100000 + voiceActor;
                    aiAllowed = true;
                    aiSpeakerNick = $"Player #{voiceActor}";
                    if (loggedUnlinked.Add(key))
                        Log.Write($"[voice] decoding unlinked remote voice actor={voiceActor} v={voiceId} for AI");
                }
                else
                {
                    var humans = LobbyTracker.GetLobbyPlayers().Where(p => !p.IsBot).ToList();
                    if (humans.Count == 1)
                    {
                        punActor = humans[0].ActorNumber;
                        aiSpeakerNick = string.IsNullOrWhiteSpace(humans[0].Nickname) ? $"Player #{punActor}" : humans[0].Nickname;
                        aiAllowed = AiBotBrain.CanListenToActor(punActor, aiSpeakerNick);
                    }
                    else if (humans.Count == 0 && AiBotBrain.LocalPlayerActor > 0)
                    {
                        punActor = AiBotBrain.LocalPlayerActor;
                        aiSpeakerNick = "You";
                        aiAllowed = AiBotBrain.CanListenToActor(punActor, aiSpeakerNick);
                    }
                    if (!aiAllowed)
                    {
                        if (opus.Length >= 8) lastAnyRemoteVoiceAt = now;
                        return;
                    }
                    if (loggedUnlinked.Add(key))
                        Log.Write($"[voice] decoding unlinked remote voice actor={voiceActor} v={voiceId} for selected speaker {aiSpeakerNick} (#{punActor})");
                }
            }
            else
            {
                // Track speaking state even when Copy Target Mic / AI Mode are off (non-DTX Photon Voice frame >= 8B).
                if (!wantCopy && !wantAi)
                {
                    if (opus.Length >= 8)
                    {
                        lastPunActorVoiceAt[punActor] = now;
                        lastAnyRemoteVoiceAt = now;
                    }
                    return;
                }

                matchesCopyTarget = wantCopy && targetPunActorNr > 0 && punActor == targetPunActorNr;
                if (wantAi)
                {
                    aiSpeakerNick = LobbyTracker.TryGetPlayerNickname(punActor, out string foundNick) ? foundNick : $"Player #{punActor}";
                    aiAllowed = AiBotBrain.CanListenToActor(punActor, aiSpeakerNick);
                }

                bool needDecode = matchesCopyTarget || aiAllowed || (targetPunActorNr > 0 && punActor == targetPunActorNr);
                if (!needDecode)
                {
                    if (opus.Length >= 8)
                    {
                        lastPunActorVoiceAt[punActor] = now;
                        lastAnyRemoteVoiceAt = now;
                    }
                    return;
                }
            }

            if (lastEvNum.TryGetValue(key, out byte prevEv) && prevEv == evNum &&
                lastEvTime.TryGetValue(key, out double prevT) && (now - prevT) < 0.5)
            {
                return;
            }
            lastEvNum[key] = evNum;
            lastEvTime[key] = now;

            if (!decoders.TryGetValue(key, out var decoder))
            {
                decoder = new OpusDecoder(24000, 1);
                decoders[key] = decoder;
            }

            pcm = new short[2880];
            try
            {
                sampleCount = decoder.Decode(opus.AsSpan(), pcm.AsSpan(), pcm.Length, false);
            }
            catch
            {
                return;
            }
        }

        if (sampleCount > 0)
        {
            double sumSq = 0.0;
            for (int i = 0; i < sampleCount; i++)
            {
                float s = pcm[i] / 32768f;
                sumSq += s * s;
            }
            float rms = (float)Math.Sqrt(sumSq / sampleCount);
            if (rms >= 0.014f)
            {
                lock (gate)
                {
                    lastPunActorVoiceAt[punActor] = now;
                    lastAnyRemoteVoiceAt = now;
                }
            }
            if (matchesCopyTarget)
                MicPipeline.FeedTargetMic24k(pcm, sampleCount);
            if (aiAllowed && punActor > 0)
                AiBotBrain.IngestSpeechPcm24k(punActor, aiSpeakerNick, pcm, sampleCount);
            VoiceParrotRecorder.Ingest24k(punActor, pcm, sampleCount, now);
        }
    }

    private static bool TryExtractPunViewId(object o, out int viewId)
    {
        viewId = 0;
        if (o == null) return false;
        if (TryToInt(o, out int direct) && direct > 0)
        {
            viewId = direct;
            return true;
        }
        if (o is string s && int.TryParse(s.Trim(), out int parsed) && parsed > 0)
        {
            viewId = parsed;
            return true;
        }
        if (o is int[] iArr)
        {
            for (int i = 0; i < iArr.Length; i++)
            {
                if (iArr[i] > 0) { viewId = iArr[i]; return true; }
            }
            return false;
        }
        if (o is object[] oArr)
        {
            for (int i = 0; i < oArr.Length; i++)
            {
                if (TryToInt(oArr[i], out int elem) && elem > 0) { viewId = elem; return true; }
            }
            return false;
        }
        return false;
    }

    private static bool TryToInt(object o, out int val)
    {
        switch (o)
        {
            case int i: val = i; return true;
            case byte b: val = b; return true;
            case short s: val = s; return true;
            case long l: val = (int)l; return true;
            default: val = 0; return false;
        }
    }
}

/// <summary>
/// Captures Windows' default microphone at 24 kHz 16-bit mono PCM via winmm.dll (CALLBACK_EVENT)
/// and feeds it to MicPipeline for standalone Copy Default Mic.
/// </summary>
public static class WindowsMicCapture
{
    private const uint WAVE_MAPPER = unchecked((uint)-1);
    private const uint CALLBACK_EVENT = 0x00050000;
    private const uint WHDR_DONE = 0x00000001;
    private const int SampleRate = 24000;
    private const int FrameSamples = 1440;
    private const int BufferBytes = FrameSamples * 2;
    private const int BufferCount = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveInOpen(out IntPtr phwi, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")]
    private static extern uint waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    private static extern uint waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    private static extern uint waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    private static extern uint waveInStart(IntPtr hwi);
    [DllImport("winmm.dll")]
    private static extern uint waveInReset(IntPtr hwi);
    [DllImport("winmm.dll")]
    private static extern uint waveInClose(IntPtr hwi);

    private static readonly object gate = new();
    private static volatile bool running;
    private static IntPtr hWaveIn;
    private static AutoResetEvent frameEvent;
    private static Thread captureThread;
    private static byte[][] managedBuffers;
    private static GCHandle[] pinnedBuffers;
    private static IntPtr[] hdrPtrs;

    public static bool IsRunning => running;

    public static bool Start(out string error)
    {
        error = null;
        lock (gate)
        {
            if (running) return true;

            try
            {
                frameEvent = new AutoResetEvent(false);
                var fmt = new WAVEFORMATEX
                {
                    wFormatTag = 1,
                    nChannels = 1,
                    nSamplesPerSec = SampleRate,
                    nAvgBytesPerSec = SampleRate * 2,
                    nBlockAlign = 2,
                    wBitsPerSample = 16,
                    cbSize = 0
                };

                uint rc = waveInOpen(out hWaveIn, WAVE_MAPPER, ref fmt, frameEvent.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
                if (rc != 0 || hWaveIn == IntPtr.Zero)
                {
                    error = $"waveInOpen failed (code {rc})";
                    CleanupLocked();
                    return false;
                }

                uint hdrSize = (uint)Marshal.SizeOf<WAVEHDR>();
                managedBuffers = new byte[BufferCount][];
                pinnedBuffers = new GCHandle[BufferCount];
                hdrPtrs = new IntPtr[BufferCount];

                for (int i = 0; i < BufferCount; i++)
                {
                    managedBuffers[i] = new byte[BufferBytes];
                    pinnedBuffers[i] = GCHandle.Alloc(managedBuffers[i], GCHandleType.Pinned);
                    hdrPtrs[i] = Marshal.AllocHGlobal((int)hdrSize);
                    var hdr = new WAVEHDR
                    {
                        lpData = pinnedBuffers[i].AddrOfPinnedObject(),
                        dwBufferLength = BufferBytes
                    };
                    Marshal.StructureToPtr(hdr, hdrPtrs[i], false);
                    waveInPrepareHeader(hWaveIn, hdrPtrs[i], hdrSize);
                    waveInAddBuffer(hWaveIn, hdrPtrs[i], hdrSize);
                }

                rc = waveInStart(hWaveIn);
                if (rc != 0)
                {
                    error = $"waveInStart failed (code {rc})";
                    CleanupLocked();
                    return false;
                }

                running = true;
                captureThread = new Thread(CaptureLoop) { IsBackground = true, Name = "BotDefaultMicCapture" };
                captureThread.Start();
                Log.Write("[mic] started default Windows microphone capture (24 kHz mono).");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                CleanupLocked();
                return false;
            }
        }
    }

    public static void Stop()
    {
        Thread toJoin = null;
        lock (gate)
        {
            if (!running && hWaveIn == IntPtr.Zero) return;
            running = false;
            try { frameEvent?.Set(); } catch { }
            if (hWaveIn != IntPtr.Zero)
            {
                try { waveInReset(hWaveIn); } catch { }
            }
            toJoin = captureThread;
        }

        if (toJoin != null && toJoin != Thread.CurrentThread)
        {
            try { toJoin.Join(400); } catch { }
        }

        lock (gate)
        {
            CleanupLocked();
        }
        Log.Write("[mic] stopped default Windows microphone capture.");
    }

    private static void CaptureLoop()
    {
        uint hdrSize = (uint)Marshal.SizeOf<WAVEHDR>();
        while (running)
        {
            try { frameEvent?.WaitOne(100); } catch { break; }
            if (!running) break;

            IntPtr dev = hWaveIn;
            var headers = hdrPtrs;
            var bufs = managedBuffers;
            if (dev == IntPtr.Zero || headers == null || bufs == null) break;

            for (int i = 0; i < BufferCount; i++)
            {
                if (!running || headers[i] == IntPtr.Zero) continue;
                var hdr = Marshal.PtrToStructure<WAVEHDR>(headers[i]);
                if ((hdr.dwFlags & WHDR_DONE) == 0) continue;

                int bytes = (int)Math.Min(hdr.dwBytesRecorded, (uint)bufs[i].Length);
                int samplesCount = bytes / 2;
                if (samplesCount > 0)
                {
                    var samples = new short[samplesCount];
                    Buffer.BlockCopy(bufs[i], 0, samples, 0, samplesCount * 2);
                    if (MicPipeline.CopyDefaultMic || MicPipeline.PuppetSplitAudioMode)
                        MicPipeline.FeedDefaultMic24k(samples, samplesCount);
                    if (AiBotBrain.ShouldListenOwnMic)
                        AiBotBrain.IngestOwnMicPcm24k(samples, samplesCount);
                }

                hdr.dwFlags &= ~WHDR_DONE;
                hdr.dwBytesRecorded = 0;
                Marshal.StructureToPtr(hdr, headers[i], false);
                waveInAddBuffer(dev, headers[i], hdrSize);
            }
        }
    }

    private static void CleanupLocked()
    {
        uint hdrSize = (uint)Marshal.SizeOf<WAVEHDR>();
        if (hWaveIn != IntPtr.Zero && hdrPtrs != null)
        {
            for (int i = 0; i < hdrPtrs.Length; i++)
            {
                if (hdrPtrs[i] != IntPtr.Zero)
                {
                    try { waveInUnprepareHeader(hWaveIn, hdrPtrs[i], hdrSize); } catch { }
                    try { Marshal.FreeHGlobal(hdrPtrs[i]); } catch { }
                    hdrPtrs[i] = IntPtr.Zero;
                }
            }
        }
        if (pinnedBuffers != null)
        {
            for (int i = 0; i < pinnedBuffers.Length; i++)
            {
                if (pinnedBuffers[i].IsAllocated)
                {
                    try { pinnedBuffers[i].Free(); } catch { }
                }
            }
        }
        if (hWaveIn != IntPtr.Zero)
        {
            try { waveInClose(hWaveIn); } catch { }
            hWaveIn = IntPtr.Zero;
        }
        try { frameEvent?.Dispose(); } catch { }
        frameEvent = null;
        hdrPtrs = null;
        pinnedBuffers = null;
        managedBuffers = null;
        captureThread = null;
    }
}

public static class MicPipeline
{
    private const int SamplingRate = 24000;
    private const int FrameSamples = 1440;
    private const int MaxFrameBytes = 1275;
    private const int MaxMicQueueSamples = 14400; // 0.6s cap

    public static volatile bool CopyTargetMic;
    public static volatile bool CopyDefaultMic;
    public static volatile bool CopyMicDuringEmotes;
    /// <summary>When true (2-Bot Puppet Avatar Ride), routes user's mic strictly to Slot 0 (Top Bot)
    /// and emotes/soundboard/TTS strictly to Slot 1+ (Leg Bot) concurrently.</summary>
    public static volatile bool PuppetSplitAudioMode;
    private static float puppetMicLevel;
    public static float PuppetMicLevel => Volatile.Read(ref puppetMicLevel);

    public static float MasterVolume { get; set; } = 1.0f;
    public static readonly string[] VoiceFilterLabels =
    {
        "Normal", "Deep Bass", "Radio / Walkie", "Robot", "Helium / Chipmunk", "Echo Hall"
    };
    private static int voiceFilterMode;
    public static int VoiceFilterMode
    {
        get => Volatile.Read(ref voiceFilterMode);
        set => Volatile.Write(ref voiceFilterMode, Math.Clamp(value, 0, VoiceFilterLabels.Length - 1));
    }
    private static readonly VoiceDspProcessor globalVoiceDsp = new();
    private static readonly Dictionary<int, VoiceDspProcessor> soloVoiceDsps = new();
    public static void ApplyVoiceFilterForTest(float[] samples, int filterMode)
    {
        if (samples == null || samples.Length == 0) return;
        var dsp = new VoiceDspProcessor();
        dsp.Process(samples, samples.Length, Math.Clamp(filterMode, 0, VoiceFilterLabels.Length - 1));
    }
    public static float TargetMicVolume { get; set; } = 1.0f;
    public static float TargetMicSpeed { get; set; } = 1.0f;
    public static float DefaultMicVolume { get; set; } = 1.0f;
    public static float DefaultMicSpeed { get; set; } = 1.0f;
    public static float EmoteAudioVolume
    {
        get { lock (gate) return emoteVolume; }
        set { lock (gate) emoteVolume = Math.Clamp(value, 0f, 2f); }
    }
    public static float EmoteAudioSpeed
    {
        get { lock (gate) return emoteSpeed; }
        set { lock (gate) emoteSpeed = Math.Clamp(value, 0.3f, 3f); }
    }
    public static float SoundboardVolume
    {
        get { lock (gate) return soundboardVolume; }
        set { lock (gate) soundboardVolume = Math.Clamp(value, 0f, 2.5f); }
    }
    public static float SoundboardSpeed
    {
        get { lock (gate) return soundboardSpeed; }
        set { lock (gate) soundboardSpeed = Math.Clamp(value, 0.4f, 2.5f); }
    }
    public static bool SoundboardLoop
    {
        get { lock (gate) return soundboardLoop; }
        set { lock (gate) soundboardLoop = value; }
    }
    public static bool SoundboardOverlap
    {
        get { lock (gate) return soundboardOverlap; }
        set { lock (gate) soundboardOverlap = value; }
    }
    public static string ActiveSoundboardName
    {
        get { lock (gate) return soundboardTracks.Count > 0 ? soundboardTracks[soundboardTracks.Count - 1].Name : ""; }
    }
    public static int ActiveSoundboardTrackCount
    {
        get { lock (gate) return soundboardTracks.Count; }
    }

    private static int InputRate = 16000;
    public static int Bitrate { get; private set; } = 20000;
    private static bool highQuality;

    private static readonly List<VoiceClient> subscribers = new();
    private static readonly object gate = new();
    private static OpusEncoder encoder;
    private static OpusEncoder puppetMicEncoder;

    // Game menu bridge PCM -> 24 kHz queue
    private static readonly List<short> menuInput = new();
    private static double menuReadPos;
    private static readonly List<short> menuMic24k = new();

    // Target player & default Windows mic 24 kHz queues
    private static readonly List<short> targetMic24k = new();
    private static double targetMicReadPos;
    private static readonly List<short> defaultMic24k = new();
    private static double defaultMicReadPos;

    // Emote audio source
    private static float[] emotePcm;
    private static bool emoteLoop;
    private static float emoteVolume = 0.5f;
    private static float emoteSpeed = 1f;
    private static double emotePos;
    private static int emoteGeneration;

    // Soundboard tracks (supports overlap up to 8 concurrent clips, live volume/speed/loop)
    private sealed class SoundboardTrack
    {
        public float[] Pcm;
        public string Name;
        public bool Loop;
        public double Pos;
    }
    private const int MaxSoundboardTracks = 8;
    private static readonly List<SoundboardTrack> soundboardTracks = new();
    private static float soundboardVolume = 1.0f;
    private static float soundboardSpeed = 1.0f;
    private static bool soundboardLoop;
    private static bool soundboardOverlap;

    // Per-bot spatial solo TTS tracks (for AI Bot-to-Bot conversations so each bot speaks from its own VoiceClient/rig!)
    private sealed class SoloTtsTrack
    {
        public float[] Pcm;
        public int Pos;
        public float Volume = 1.25f;
        public int DrainFrames;
        public bool Draining;
        public OpusEncoder Encoder;
        public float Level;
    }
    private static readonly Dictionary<int, SoloTtsTrack> soloTtsTracks = new();

    // AI Male TTS audio source (24 kHz mono float PCM)
    private const int NaturalDrainFrameCount = 6; // 360ms of live-encoded silence to drain Opus lookahead & remote Speaker jitter buffer
    private static int naturalDrainFrames;
    private static bool ttsDraining;
    private static float[] ttsPcm;
    private static int ttsPos;
    private static float ttsVolume = 1.25f;
    public static bool IsTtsPlaying
    {
        get { lock (gate) return (ttsPcm != null && ttsPos < ttsPcm.Length) || ttsDraining; }
    }
    public static float TtsVolume
    {
        get { lock (gate) return ttsVolume; }
        set { lock (gate) ttsVolume = Math.Clamp(value, 0f, 2.5f); }
    }

    private static readonly AutoResetEvent pumpWake = new(false);
    private static byte[] cachedSilentOpus;
    private static float currentLevel;

    /// <summary>Real-time smoothed audio RMS level (0..1.5) for bot visualizer bounce.</summary>
    public static float CurrentLevel => Volatile.Read(ref currentLevel);

    private static Thread pumpThread;
    private static double lastSyncScheduleAt;

    /// <summary>Switch between normal (16 kHz / 20 kbps) and high quality (24 kHz / 30 kbps).</summary>
    public static void SetHighQuality(bool on)
    {
        lock (gate)
        {
            if (highQuality == on) return;
            highQuality = on;
            InputRate = on ? 24000 : 16000;
            Bitrate = on ? 30000 : 20000;
            encoder = null;
            menuInput.Clear();
            menuMic24k.Clear();
            menuReadPos = 0;
        }
    }

    public static void Subscribe(VoiceClient vc)
    {
        double snapStart = 0.0;
        lock (gate)
        {
            if (!subscribers.Contains(vc)) subscribers.Add(vc);
            bool anyActive = (emotePcm != null && emotePcm.Length > 0) ||
                             soundboardTracks.Count > 0 ||
                             (ttsPcm != null && ttsPos < ttsPcm.Length);
            if (anyActive && lastSyncScheduleAt > 0.0)
            {
                const double frameSec = 0.060;
                double now = Clock.Now;
                if (lastSyncScheduleAt >= now)
                {
                    snapStart = lastSyncScheduleAt;
                }
                else
                {
                    double k = Math.Ceiling((now - lastSyncScheduleAt) / frameSec);
                    snapStart = lastSyncScheduleAt + Math.Max(0.0, k) * frameSec;
                }
            }
            EnsurePumpStartedLocked();
        }
        if (snapStart > 0.0)
            vc.AlignStart(snapStart);
    }

    public static void Unsubscribe(VoiceClient vc)
    {
        lock (gate) subscribers.Remove(vc);
    }

    public static void AnnounceAll()
    {
        VoiceClient[] list;
        lock (gate) list = subscribers.ToArray();
        for (int i = 0; i < list.Length; i++)
        {
            try { list[i].Announce(); } catch { }
        }
    }

    private static byte[] GetSilentOpusFrame()
    {
        var existing = cachedSilentOpus;
        if (existing != null) return existing;
        var silence = new short[FrameSamples];
        var outBuf = new byte[MaxFrameBytes];
        var enc = new OpusEncoder(SamplingRate, 1, OpusApplication.OPUS_APPLICATION_VOIP) { Bitrate = 20000 };
        int len = enc.Encode(silence.AsSpan(), FrameSamples, outBuf.AsSpan(), MaxFrameBytes);
        if (len <= 0) return null;
        var copy = new byte[len];
        Buffer.BlockCopy(outBuf, 0, copy, 0, len);
        cachedSilentOpus = copy;
        return copy;
    }

    public static void Clear()
    {
        Interlocked.Increment(ref emoteGeneration);
        lock (gate)
        {
            subscribers.Clear();
            menuInput.Clear();
            menuMic24k.Clear();
            targetMic24k.Clear();
            targetMicReadPos = 0;
            defaultMic24k.Clear();
            defaultMicReadPos = 0;
            menuReadPos = 0;
            emotePcm = null;
            emotePos = 0;
            soundboardTracks.Clear();
            soloTtsTracks.Clear();
            ttsPcm = null;
            ttsPos = 0;
            ttsDraining = false;
            naturalDrainFrames = 0;
            encoder = null;
            puppetMicEncoder = null;
            lastSyncScheduleAt = 0.0;
        }
        Volatile.Write(ref currentLevel, 0f);
        Volatile.Write(ref puppetMicLevel, 0f);
    }

    private static bool IsEffectiveSplitLocked() =>
        PuppetSplitAudioMode && (subscribers.Count == 0 || subscribers.Any(v => v.BotSlot != 0));

    private static VoiceClient[] GetGlobalAudioTargetsLocked() =>
        (IsEffectiveSplitLocked() && subscribers.Count > 0)
            ? subscribers.Where(v => v.BotSlot != 0).ToArray()
            : subscribers.ToArray();

    public static void SetEmoteAudioSource(float[] pcm24k, bool loop, float volume, float speed, double? syncStartAt = null)
    {
        Interlocked.Increment(ref emoteGeneration);
        VoiceClient[] targets;
        double startAt = syncStartAt ?? (Clock.Now + 0.025);
        lock (gate)
        {
            emotePcm = pcm24k;
            emoteLoop = loop;
            emoteVolume = Math.Clamp(volume, 0f, 2f);
            emoteSpeed = Math.Clamp(speed, 0.3f, 3f);
            emotePos = 0;
            naturalDrainFrames = 0;
            encoder = null;
            lastSyncScheduleAt = startAt;
            targets = GetGlobalAudioTargetsLocked();
            EnsurePumpStartedLocked();
        }
        for (int i = 0; i < targets.Length; i++)
            targets[i].PrepareSyncedStart(startAt);
        pumpWake.Set();
    }

    public static void ClearEmoteAudioSource()
    {
        Interlocked.Increment(ref emoteGeneration);
        VoiceClient[] targets;
        bool otherActive;
        lock (gate)
        {
            emotePcm = null;
            emotePos = 0;
            otherActive = soundboardTracks.Count > 0 || (ttsPcm != null && ttsPos < ttsPcm.Length) || CopyTargetMic || CopyDefaultMic;
            if (!otherActive) naturalDrainFrames = 0;
            encoder = null;
            targets = GetGlobalAudioTargetsLocked();
        }
        if (!otherActive)
            Volatile.Write(ref currentLevel, 0f);
        byte[] stopOpus = GetSilentOpusFrame();
        for (int i = 0; i < targets.Length; i++)
            targets[i].FlushAndStop(stopOpus);
    }

    public static void PlaySoundboard(float[] pcm24k, string name, bool loop, bool overlap, float volume, float speed, double? syncStartAt = null)
    {
        if (pcm24k == null || pcm24k.Length == 0) return;
        Interlocked.Increment(ref emoteGeneration);
        VoiceClient[] targets;
        lock (gate)
        {
            soundboardVolume = Math.Clamp(volume, 0f, 2.5f);
            soundboardSpeed = Math.Clamp(speed, 0.4f, 2.5f);
            soundboardLoop = loop;
            soundboardOverlap = overlap;
            if (!overlap)
                soundboardTracks.Clear();
            else if (soundboardTracks.Count >= MaxSoundboardTracks)
                soundboardTracks.RemoveAt(0);

            soundboardTracks.Add(new SoundboardTrack
            {
                Pcm = pcm24k,
                Name = string.IsNullOrEmpty(name) ? "Clip" : name,
                Loop = loop,
                Pos = 0
            });
            naturalDrainFrames = 0;
            encoder = null;
            targets = GetGlobalAudioTargetsLocked();
            EnsurePumpStartedLocked();
        }
        double startAt = syncStartAt ?? (Clock.Now + 0.025);
        if (!overlap)
        {
            lock (gate) lastSyncScheduleAt = startAt;
            for (int i = 0; i < targets.Length; i++)
                targets[i].PrepareSyncedStart(startAt);
        }
        pumpWake.Set();
    }

    public static void StopSoundboard()
    {
        Interlocked.Increment(ref emoteGeneration);
        VoiceClient[] targets;
        bool otherActive;
        lock (gate)
        {
            soundboardTracks.Clear();
            otherActive = (emotePcm != null && emotePcm.Length > 0) || (ttsPcm != null && ttsPos < ttsPcm.Length) || CopyTargetMic || CopyDefaultMic;
            if (!otherActive) naturalDrainFrames = 0;
            encoder = null;
            targets = GetGlobalAudioTargetsLocked();
        }
        if (!otherActive)
            Volatile.Write(ref currentLevel, 0f);
        byte[] stopOpus = GetSilentOpusFrame();
        for (int i = 0; i < targets.Length; i++)
            targets[i].FlushAndStop(stopOpus);
    }

    public static void PlayTts(float[] pcm24k, float volume = 1.25f, double? syncStartAt = null)
    {
        if (pcm24k == null || pcm24k.Length == 0) return;
        Interlocked.Increment(ref emoteGeneration);
        VoiceClient[] targets;
        double startAt = syncStartAt ?? (Clock.Now + 0.025);
        lock (gate)
        {
            ttsPcm = pcm24k;
            ttsPos = 0;
            ttsDraining = false;
            naturalDrainFrames = 0;
            ttsVolume = Math.Clamp(volume, 0f, 2.5f);
            lastSyncScheduleAt = startAt;
            targets = GetGlobalAudioTargetsLocked();
            EnsurePumpStartedLocked();
        }
        for (int i = 0; i < targets.Length; i++)
            targets[i].PrepareSyncedStart(startAt);
        pumpWake.Set();
    }

    public static void PlaySlotTts(int botSlot, float[] pcm24k, float volume = 1.25f)
    {
        if (botSlot < 0)
        {
            PlayTts(pcm24k, volume);
            return;
        }
        if (pcm24k == null || pcm24k.Length == 0) return;
        VoiceClient[] targets;
        double startAt = Clock.Now + 0.025;
        lock (gate)
        {
            soloTtsTracks[botSlot] = new SoloTtsTrack
            {
                Pcm = pcm24k,
                Pos = 0,
                Volume = Math.Clamp(volume, 0f, 2.5f),
                DrainFrames = 0,
                Draining = false,
                Encoder = null,
                Level = 0f
            };
            targets = subscribers.Where(v => v.BotSlot == botSlot).ToArray();
            EnsurePumpStartedLocked();
        }
        for (int i = 0; i < targets.Length; i++)
            targets[i].PrepareSyncedStart(startAt);
        pumpWake.Set();
    }

    public static void StopSlotTts(int botSlot)
    {
        VoiceClient[] targets;
        lock (gate)
        {
            soloTtsTracks.Remove(botSlot);
            targets = subscribers.Where(v => v.BotSlot == botSlot).ToArray();
        }
        if (targets.Length > 0)
        {
            byte[] stopOpus = GetSilentOpusFrame();
            for (int i = 0; i < targets.Length; i++)
                targets[i].FlushAndStop(stopOpus);
        }
    }

    public static void StopAllSlotTts()
    {
        VoiceClient[] targets;
        lock (gate)
        {
            if (soloTtsTracks.Count == 0) return;
            var activeSlots = soloTtsTracks.Keys.ToHashSet();
            soloTtsTracks.Clear();
            targets = subscribers.Where(v => activeSlots.Contains(v.BotSlot)).ToArray();
        }
        if (targets.Length > 0)
        {
            byte[] stopOpus = GetSilentOpusFrame();
            for (int i = 0; i < targets.Length; i++)
                targets[i].FlushAndStop(stopOpus);
        }
    }

    public static bool IsSlotTtsPlaying(int botSlot)
    {
        lock (gate)
        {
            return soloTtsTracks.TryGetValue(botSlot, out var tr) &&
                   ((tr.Pcm != null && tr.Pos < tr.Pcm.Length) || tr.Draining);
        }
    }

    public static bool AnySlotTtsPlaying
    {
        get { lock (gate) return soloTtsTracks.Count > 0; }
    }

    public static float GetSlotLevel(int botSlot)
    {
        lock (gate)
        {
            return soloTtsTracks.TryGetValue(botSlot, out var tr) ? tr.Level : 0f;
        }
    }

    public static void StopTts()
    {
        Interlocked.Increment(ref emoteGeneration);
        VoiceClient[] targets;
        bool otherActive;
        lock (gate)
        {
            ttsPcm = null;
            ttsPos = 0;
            ttsDraining = false;
            naturalDrainFrames = 0;
            soloTtsTracks.Clear();
            otherActive = (emotePcm != null && emotePcm.Length > 0) || soundboardTracks.Count > 0 || CopyTargetMic || CopyDefaultMic;
            encoder = null;
            targets = subscribers.ToArray();
        }
        AiBotBrain.NotifyTtsPlaybackEnded();
        if (!otherActive)
            Volatile.Write(ref currentLevel, 0f);
        byte[] stopOpus = GetSilentOpusFrame();
        for (int i = 0; i < targets.Length; i++)
            targets[i].FlushAndStop(stopOpus);
    }

    public static void FeedTargetMic24k(short[] samples, int count)
    {
        if (samples == null || count <= 0) return;
        lock (gate)
        {
            AppendCapped(targetMic24k, samples, count);
            EnsurePumpStartedLocked();
        }
    }

    public static void FeedDefaultMic24k(short[] samples, int count)
    {
        if (samples == null || count <= 0) return;
        lock (gate)
        {
            AppendCapped(defaultMic24k, samples, count);
            EnsurePumpStartedLocked();
        }
    }

    public static void BroadcastOpus(byte[] opus)
    {
        if (opus == null || opus.Length == 0 || opus.Length > 496) return;
        lock (gate)
        {
            for (int i = 0; i < subscribers.Count; i++)
                subscribers[i].Enqueue(opus);
        }
    }

    /// <summary>Feed little-endian s16 mono PCM chunks from the Game Menu bridge.</summary>
    public static void Feed(byte[] pcm16le)
    {
        if (pcm16le == null || pcm16le.Length < 2) return;

        lock (gate)
        {
            for (int i = 0; i + 1 < pcm16le.Length; i += 2)
                menuInput.Add((short)(pcm16le[i] | (pcm16le[i + 1] << 8)));

            double step = (double)InputRate / SamplingRate;
            while (true)
            {
                int i0 = (int)menuReadPos;
                if (i0 + 1 >= menuInput.Count) break;
                double frac = menuReadPos - i0;
                double sample = menuInput[i0] + (menuInput[i0 + 1] - menuInput[i0]) * frac;
                menuMic24k.Add((short)Math.Round(Math.Clamp(sample, short.MinValue, short.MaxValue)));
                menuReadPos += step;
            }

            int consumed = Math.Min((int)menuReadPos, menuInput.Count);
            if (consumed > 0)
            {
                menuInput.RemoveRange(0, consumed);
                menuReadPos -= consumed;
            }

            if (menuMic24k.Count > MaxMicQueueSamples)
                menuMic24k.RemoveRange(0, menuMic24k.Count - MaxMicQueueSamples);
            if (menuInput.Count > InputRate)
                menuInput.RemoveRange(0, menuInput.Count - InputRate);

            EnsurePumpStartedLocked();
        }
    }

    internal static byte[] TestMixAndEncodeOnce() => TestMixAndEncodeOnce(out _);

    internal static byte[] TestMixAndEncodeOnce(out bool naturalEnded)
    {
        lock (gate) return MixAndEncodeOneFrameLocked(out _, out naturalEnded);
    }

    internal static void TestMixPuppetSplitOnce(out byte[] topMicOpus, out byte[] legAudioOpus)
    {
        lock (gate)
        {
            legAudioOpus = MixAndEncodeOneFrameLocked(out _, out _);
            topMicOpus = MixAndEncodePuppetMicFrameLocked(out _);
        }
    }

    internal static void TestMixPuppetSplitWithSubscribers(out byte[] outOpus, out VoiceClient[] outTargets)
    {
        lock (gate)
        {
            outOpus = MixAndEncodeOneFrameLocked(out outTargets, out _);
        }
    }

    internal static void TestSubscribeOnly(VoiceClient vc)
    {
        lock (gate)
        {
            if (!subscribers.Contains(vc)) subscribers.Add(vc);
        }
    }

    internal static int TestStepSoloTtsOnce()
    {
        var emitted = StepSoloTtsTracksOnce(out var endedTargets);
        int count = 0;
        for (int i = 0; i < emitted.Count; i++)
        {
            var (opus, targets) = emitted[i];
            for (int j = 0; j < targets.Length; j++)
            {
                targets[j].Enqueue(opus);
                count++;
            }
        }
        if (endedTargets.Count > 0)
        {
            byte[] stopOpus = GetSilentOpusFrame();
            for (int i = 0; i < endedTargets.Count; i++)
                endedTargets[i].EnqueueNaturalEnd(stopOpus);
        }
        return count;
    }

    private static List<(byte[] Opus, VoiceClient[] Targets)> StepSoloTtsTracksOnce(out List<VoiceClient> endedTargets)
    {
        var results = new List<(byte[] Opus, VoiceClient[] Targets)>();
        endedTargets = new List<VoiceClient>();
        lock (gate)
        {
            if (soloTtsTracks.Count == 0) return results;
            float master = Math.Clamp(MasterVolume, 0f, 2f);
            var finishedSlots = new List<int>();
            var frame = new short[FrameSamples];
            var outBuf = new byte[MaxFrameBytes];

            foreach (var kv in soloTtsTracks)
            {
                int slot = kv.Key;
                var tr = kv.Value;
                Array.Clear(frame, 0, frame.Length);

                if (tr.Pcm != null && tr.Pos < tr.Pcm.Length)
                {
                    int take = Math.Min(FrameSamples, tr.Pcm.Length - tr.Pos);
                    int vFilter = Volatile.Read(ref voiceFilterMode);
                    float[] soloBuf = new float[take];
                    for (int i = 0; i < take; i++)
                        soloBuf[i] = tr.Pcm[tr.Pos + i] * tr.Volume;
                    if (vFilter != 0)
                    {
                        if (!soloVoiceDsps.TryGetValue(slot, out var sdsp))
                        {
                            sdsp = new VoiceDspProcessor();
                            soloVoiceDsps[slot] = sdsp;
                        }
                        sdsp.Process(soloBuf, take, vFilter);
                    }
                    double sumSq = 0.0;
                    for (int i = 0; i < take; i++)
                    {
                        float sample = soloBuf[i] * master * 32767f;
                        short s = (short)Math.Clamp((int)Math.Round(sample), short.MinValue, short.MaxValue);
                        frame[i] = s;
                        double n = s / 32768.0;
                        sumSq += n * n;
                    }
                    tr.Pos += take;
                    float rms = (float)Math.Sqrt(sumSq / FrameSamples);
                    float targetLvl = Math.Clamp(rms * 2.4f, 0f, 1.5f);
                    tr.Level = targetLvl > tr.Level ? targetLvl : tr.Level * 0.72f + targetLvl * 0.28f;
                    if (tr.Pos >= tr.Pcm.Length)
                    {
                        tr.Draining = true;
                        tr.DrainFrames = NaturalDrainFrameCount;
                    }
                }
                else if (tr.Draining)
                {
                    tr.Level *= 0.65f;
                    if (tr.Level < 0.005f) tr.Level = 0f;
                    tr.DrainFrames--;
                    if (tr.DrainFrames <= 0)
                    {
                        tr.Draining = false;
                        tr.Level = 0f;
                        finishedSlots.Add(slot);
                    }
                }
                else
                {
                    finishedSlots.Add(slot);
                    continue;
                }

                tr.Encoder ??= new OpusEncoder(SamplingRate, 1, OpusApplication.OPUS_APPLICATION_VOIP) { Bitrate = Bitrate };
                int len;
                try { len = tr.Encoder.Encode(frame.AsSpan(), FrameSamples, outBuf.AsSpan(), MaxFrameBytes); }
                catch { continue; }
                if (len <= 0 || len > 496) continue;

                var opus = new byte[len];
                Buffer.BlockCopy(outBuf, 0, opus, 0, len);
                var targets = subscribers.Where(v => v.BotSlot == slot).ToArray();
                if (targets.Length > 0)
                {
                    results.Add((opus, targets));
                    if (finishedSlots.Contains(slot))
                        endedTargets.AddRange(targets);
                }
            }

            for (int i = 0; i < finishedSlots.Count; i++)
                soloTtsTracks.Remove(finishedSlots[i]);
        }
        return results;
    }

    private static void EnsurePumpStartedLocked()
    {
        if (pumpThread != null) return;
        pumpThread = new Thread(PumpLoop) { IsBackground = true, Name = "MicPipelinePump" };
        pumpThread.Start();
    }

    private static void PumpLoop()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long nextTickMs = 60;
        while (true)
        {
            try
            {
                long elapsed = sw.ElapsedMilliseconds;
                int waitMs = (int)(nextTickMs - elapsed);
                if (waitMs > 0 && pumpWake.WaitOne(waitMs))
                    nextTickMs = sw.ElapsedMilliseconds;
                nextTickMs += 60;
                if (sw.ElapsedMilliseconds - nextTickMs > 240)
                    nextTickMs = sw.ElapsedMilliseconds + 60;

                byte[] opus;
                VoiceClient[] targets;
                byte[] puppetMicOpus = null;
                VoiceClient[] puppetMicTargets = null;
                bool naturalEnded;
                int gen;
                bool splitMode;
                HashSet<int> activeSoloSlots = null;
                bool hasSolo;
                lock (gate)
                {
                    splitMode = IsEffectiveSplitLocked();
                    hasSolo = soloTtsTracks.Count > 0;
                    if (subscribers.Count == 0 && !hasSolo && emotePcm == null && soundboardTracks.Count == 0 && ttsPcm == null && !ttsDraining && naturalDrainFrames <= 0 && targetMic24k.Count == 0 && defaultMic24k.Count == 0 && menuMic24k.Count == 0)
                        continue;
                    if (hasSolo)
                        activeSoloSlots = soloTtsTracks.Keys.ToHashSet();
                    gen = Volatile.Read(ref emoteGeneration);
                    opus = MixAndEncodeOneFrameLocked(out targets, out naturalEnded);
                    naturalEnded = naturalEnded && soundboardTracks.Count == 0 && ttsPcm == null && !ttsDraining && !CopyTargetMic && !CopyDefaultMic;
                    if (splitMode)
                        puppetMicOpus = MixAndEncodePuppetMicFrameLocked(out puppetMicTargets);
                }

                if (splitMode && puppetMicOpus != null && puppetMicTargets != null)
                {
                    for (int i = 0; i < puppetMicTargets.Length; i++)
                        puppetMicTargets[i].Enqueue(puppetMicOpus);
                }

                if (Volatile.Read(ref emoteGeneration) == gen)
                {
                    if (opus != null && targets != null)
                    {
                        for (int i = 0; i < targets.Length; i++)
                        {
                            var vc = targets[i];
                            if (activeSoloSlots != null && vc.BotSlot >= 0 && activeSoloSlots.Contains(vc.BotSlot))
                                continue;
                            vc.Enqueue(opus);
                        }
                    }
                    if (naturalEnded && targets != null)
                    {
                        byte[] stopOpus = GetSilentOpusFrame();
                        for (int i = 0; i < targets.Length; i++)
                        {
                            var vc = targets[i];
                            if (activeSoloSlots != null && vc.BotSlot >= 0 && activeSoloSlots.Contains(vc.BotSlot))
                                continue;
                            vc.EnqueueNaturalEnd(stopOpus);
                        }
                    }
                }

                if (hasSolo)
                {
                    var soloFrames = StepSoloTtsTracksOnce(out var soloEnded);
                    for (int i = 0; i < soloFrames.Count; i++)
                    {
                        var (sOpus, sTargets) = soloFrames[i];
                        for (int j = 0; j < sTargets.Length; j++)
                            sTargets[j].Enqueue(sOpus);
                    }
                    if (soloEnded.Count > 0)
                    {
                        byte[] stopOpus = GetSilentOpusFrame();
                        for (int i = 0; i < soloEnded.Count; i++)
                            soloEnded[i].EnqueueNaturalEnd(stopOpus);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write($"[voice] pump error (recovered): {ex.Message}");
                try { Thread.Sleep(30); } catch { }
            }
        }
    }

    private static byte[] MixAndEncodePuppetMicFrameLocked(out VoiceClient[] micTargets)
    {
        micTargets = null;
        bool hasDefault = defaultMic24k.Count > 0;
        int menuTake = menuMic24k.Count > 0 ? Math.Min(FrameSamples, menuMic24k.Count) : 0;
        if (!hasDefault && menuTake == 0)
        {
            float prevIdle = Volatile.Read(ref puppetMicLevel);
            float decayed = prevIdle * 0.65f;
            Volatile.Write(ref puppetMicLevel, decayed < 0.002f ? 0f : decayed);
            return null;
        }

        var mix = new int[FrameSamples];
        if (hasDefault)
            MixResampledMicLocked(defaultMic24k, ref defaultMicReadPos, mix, DefaultMicVolume, DefaultMicSpeed);
        if (menuTake > 0)
        {
            for (int i = 0; i < menuTake; i++) mix[i] += menuMic24k[i];
            menuMic24k.RemoveRange(0, menuTake);
        }

        if (puppetMicEncoder == null)
            puppetMicEncoder = new OpusEncoder(SamplingRate, 1, OpusApplication.OPUS_APPLICATION_VOIP) { Bitrate = Bitrate };

        float master = Math.Clamp(MasterVolume, 0f, 2f);
        var frame = new short[FrameSamples];
        double sumSq = 0.0;
        for (int i = 0; i < FrameSamples; i++)
        {
            short s = (short)Math.Clamp((int)Math.Round(mix[i] * master), short.MinValue, short.MaxValue);
            frame[i] = s;
            double n = s / 32768.0;
            sumSq += n * n;
        }
        float rms = (float)Math.Sqrt(sumSq / FrameSamples);
        float prevLvl = Volatile.Read(ref puppetMicLevel);
        float targetLvl = Math.Clamp(rms * 2.4f, 0f, 1.5f);
        Volatile.Write(ref puppetMicLevel, targetLvl > prevLvl ? targetLvl : prevLvl * 0.72f + targetLvl * 0.28f);

        var outBuf = new byte[MaxFrameBytes];
        int len;
        try { len = puppetMicEncoder.Encode(frame.AsSpan(), FrameSamples, outBuf.AsSpan(), MaxFrameBytes); }
        catch { return null; }
        if (len <= 0 || len > 496) return null;

        var opus = new byte[len];
        Buffer.BlockCopy(outBuf, 0, opus, 0, len);
        if (subscribers.Count > 0)
            micTargets = subscribers.Where(v => v.BotSlot == 0).ToArray();
        return opus;
    }

    private static byte[] MixAndEncodeOneFrameLocked(out VoiceClient[] targets, out bool naturalEnded)
    {
        targets = null;
        naturalEnded = false;
        bool splitMode = IsEffectiveSplitLocked();
        bool emoteActive = emotePcm != null && emotePcm.Length > 0;
        bool ttsActive = ttsPcm != null && ttsPos < ttsPcm.Length;
        bool allowMic = !emoteActive || CopyMicDuringEmotes;

        if (!allowMic && !splitMode)
        {
            targetMic24k.Clear();
            targetMicReadPos = 0;
            defaultMic24k.Clear();
            defaultMicReadPos = 0;
            menuMic24k.Clear();
            menuReadPos = 0;
        }
        else if (!allowMic && splitMode)
        {
            // Keep defaultMic24k & menuMic24k untouched for Top Bot (Slot 0) even while Leg Bot plays emotes!
            targetMic24k.Clear();
            targetMicReadPos = 0;
        }

        bool hasTarget = allowMic && CopyTargetMic && targetMic24k.Count > 0;
        bool hasDefault = !splitMode && allowMic && CopyDefaultMic && defaultMic24k.Count > 0;
        bool hasSoundboard = soundboardTracks.Count > 0;
        int menuTake = (!splitMode && allowMic && menuMic24k.Count > 0) ? Math.Min(FrameSamples, menuMic24k.Count) : 0;
        bool hasAnyLive = emoteActive || hasSoundboard || ttsActive || hasTarget || hasDefault || menuTake > 0;

        if (!hasAnyLive && naturalDrainFrames <= 0)
        {
            if (ttsDraining)
            {
                ttsDraining = false;
                AiBotBrain.NotifyTtsPlaybackEnded();
            }
            float prevIdle = Volatile.Read(ref currentLevel);
            float decayed = prevIdle * 0.65f;
            Volatile.Write(ref currentLevel, decayed < 0.002f ? 0f : decayed);
            return null;
        }

        var mix = new int[FrameSamples];
        if (hasAnyLive)
        {
            naturalDrainFrames = 0;
            if (ttsDraining)
            {
                ttsDraining = false;
                if (!ttsActive)
                    AiBotBrain.NotifyTtsPlaybackEnded();
            }

            int vFilter = Volatile.Read(ref voiceFilterMode);
            float[] fxBuf = (vFilter != 0 && (ttsActive || hasSoundboard)) ? new float[FrameSamples] : null;

            if (ttsActive)
            {
                int take = Math.Min(FrameSamples, ttsPcm.Length - ttsPos);
                if (fxBuf != null)
                {
                    for (int i = 0; i < take; i++)
                        fxBuf[i] += ttsPcm[ttsPos + i] * ttsVolume;
                }
                else
                {
                    for (int i = 0; i < take; i++)
                        mix[i] += (int)Math.Round(ttsPcm[ttsPos + i] * ttsVolume * 32767f);
                }
                ttsPos += take;
                if (ttsPos >= ttsPcm.Length)
                {
                    ttsPcm = null;
                    ttsPos = 0;
                    if (!emoteActive && !hasSoundboard && !hasTarget && !hasDefault && menuTake == 0)
                    {
                        ttsDraining = true;
                        naturalDrainFrames = NaturalDrainFrameCount;
                    }
                    else
                    {
                        ttsDraining = false;
                        AiBotBrain.NotifyTtsPlaybackEnded();
                    }
                }
            }
            if (hasSoundboard)
            {
                for (int t = soundboardTracks.Count - 1; t >= 0; t--)
                {
                    var tr = soundboardTracks[t];
                    bool finished = false;
                    for (int i = 0; i < FrameSamples; i++)
                    {
                        int idx = (int)tr.Pos;
                        if (idx >= tr.Pcm.Length)
                        {
                            if (tr.Loop || soundboardLoop)
                            {
                                tr.Pos %= tr.Pcm.Length;
                                idx = (int)tr.Pos;
                            }
                            else
                            {
                                finished = true;
                                break;
                            }
                        }
                        if (fxBuf != null)
                            fxBuf[i] += tr.Pcm[idx] * soundboardVolume;
                        else
                            mix[i] += (int)Math.Round(tr.Pcm[idx] * soundboardVolume * 32767f);
                        tr.Pos += soundboardSpeed;
                    }
                    if (finished)
                        soundboardTracks.RemoveAt(t);
                }
                if (soundboardTracks.Count == 0 && !emoteActive && ttsPcm == null && !hasTarget && !hasDefault && menuTake == 0)
                    naturalDrainFrames = Math.Max(naturalDrainFrames, NaturalDrainFrameCount);
            }
            if (fxBuf != null)
            {
                globalVoiceDsp.Process(fxBuf, FrameSamples, vFilter);
                for (int i = 0; i < FrameSamples; i++)
                    mix[i] += (int)Math.Round(fxBuf[i] * 32767f);
            }
            if (emoteActive)
            {
                for (int i = 0; i < FrameSamples; i++)
                {
                    int idx = (int)emotePos;
                    if (idx >= emotePcm.Length)
                    {
                        if (emoteLoop)
                        {
                            emotePos %= emotePcm.Length;
                            idx = (int)emotePos;
                        }
                        else
                        {
                            emotePcm = null;
                            emotePos = 0;
                            if (soundboardTracks.Count == 0 && ttsPcm == null && !hasTarget && !hasDefault && menuTake == 0)
                                naturalDrainFrames = Math.Max(naturalDrainFrames, NaturalDrainFrameCount);
                            break;
                        }
                    }
                    mix[i] += (int)Math.Round(emotePcm[idx] * emoteVolume * 32767f);
                    emotePos += emoteSpeed;
                }
            }

            if (hasTarget)
                MixResampledMicLocked(targetMic24k, ref targetMicReadPos, mix, TargetMicVolume, TargetMicSpeed);
            if (hasDefault)
                MixResampledMicLocked(defaultMic24k, ref defaultMicReadPos, mix, DefaultMicVolume, DefaultMicSpeed);
            if (menuTake > 0)
            {
                for (int i = 0; i < menuTake; i++) mix[i] += menuMic24k[i];
                menuMic24k.RemoveRange(0, menuTake);
            }
        }
        else
        {
            // Smooth natural drain: encode silent frames through the live Opus encoder so Opus lookahead
            // and remote Photon Voice Speaker jitter buffers finish playing the tail cleanly.
            naturalDrainFrames--;
            if (naturalDrainFrames <= 0)
            {
                naturalDrainFrames = 0;
                if (ttsDraining)
                {
                    ttsDraining = false;
                    AiBotBrain.NotifyTtsPlaybackEnded();
                }
                naturalEnded = true;
            }
        }

        if (encoder == null)
        {
            encoder = new OpusEncoder(SamplingRate, 1, OpusApplication.OPUS_APPLICATION_VOIP) { Bitrate = Bitrate };
        }

        float master = Math.Clamp(MasterVolume, 0f, 2f);
        var frame = new short[FrameSamples];
        double sumSq = 0.0;
        for (int i = 0; i < FrameSamples; i++)
        {
            short s = (short)Math.Clamp((int)Math.Round(mix[i] * master), short.MinValue, short.MaxValue);
            frame[i] = s;
            double n = s / 32768.0;
            sumSq += n * n;
        }
        float rms = (float)Math.Sqrt(sumSq / FrameSamples);
        float prevLvl = Volatile.Read(ref currentLevel);
        float targetLvl = Math.Clamp(rms * 2.4f, 0f, 1.5f);
        Volatile.Write(ref currentLevel, targetLvl > prevLvl ? targetLvl : prevLvl * 0.72f + targetLvl * 0.28f);

        var outBuf = new byte[MaxFrameBytes];
        int len;
        try { len = encoder.Encode(frame.AsSpan(), FrameSamples, outBuf.AsSpan(), MaxFrameBytes); }
        catch { return null; }

        if (len <= 0 || len > 496) return null;

        var opus = new byte[len];
        Buffer.BlockCopy(outBuf, 0, opus, 0, len);
        if (subscribers.Count > 0)
            targets = splitMode ? subscribers.Where(v => v.BotSlot != 0).ToArray() : subscribers.ToArray();
        return opus;
    }

    private static bool MixResampledMicLocked(List<short> buf, ref double readPos, int[] mix, float gain, float speed)
    {
        if (buf.Count == 0)
        {
            readPos = 0;
            return false;
        }
        float spd = Math.Clamp(speed, 0.5f, 2.0f);
        float g = Math.Clamp(gain, 0f, 3.0f);
        for (int i = 0; i < FrameSamples; i++)
        {
            int i0 = (int)readPos;
            if (i0 >= buf.Count) break;
            int i1 = Math.Min(i0 + 1, buf.Count - 1);
            double frac = readPos - i0;
            double sample = buf[i0] + (buf[i1] - buf[i0]) * frac;
            mix[i] += (int)Math.Round(sample * g);
            readPos += spd;
        }
        int consumed = Math.Min((int)readPos, buf.Count);
        if (consumed > 0)
        {
            buf.RemoveRange(0, consumed);
            readPos = buf.Count > 0 ? Math.Max(0.0, readPos - consumed) : 0.0;
        }
        return true;
    }

    private static void AppendCapped(List<short> dst, short[] src, int count)
    {
        for (int i = 0; i < count; i++) dst.Add(src[i]);
        if (dst.Count > MaxMicQueueSamples)
            dst.RemoveRange(0, dst.Count - MaxMicQueueSamples);
    }

    private sealed class VoiceDspProcessor
    {
        private const int SampleRate = 24000;
        private const int PitchBufLen = 4096;
        private const int PitchGrain = 960;
        private const int EchoLen = (SampleRate * 220) / 1000; // 220 ms
        private const int CombLen = (SampleRate * 11) / 1000;  // 11 ms

        private readonly float[] pitchRing = new float[PitchBufLen];
        private int pitchWrite;
        private double grainPhase;

        private float lpState;
        private float hpPrevIn;
        private float hpPrevOut;
        private uint noiseSeed = 0x9E3779B9u;

        private double robotPhase;
        private readonly float[] combBuf = new float[CombLen];
        private int combPos;

        private readonly float[] echoBuf = new float[EchoLen];
        private int echoPos;
        private float echoLp;

        public void Process(float[] buf, int count, int mode)
        {
            if (buf == null || count <= 0 || mode == 0) return;
            switch (mode)
            {
                case 1: ProcessPitchAndBass(buf, count, ratio: 0.78, bassBoost: true); break;
                case 2: ProcessRadio(buf, count); break;
                case 3: ProcessRobot(buf, count); break;
                case 4: ProcessPitchAndBass(buf, count, ratio: 1.38, bassBoost: false); break;
                case 5: ProcessEcho(buf, count); break;
            }
        }

        private void ProcessPitchAndBass(float[] buf, int count, double ratio, bool bassBoost)
        {
            for (int i = 0; i < count; i++)
            {
                float x = buf[i];
                pitchRing[pitchWrite] = x;

                double offsetA = grainPhase * PitchGrain;
                double offsetB = ((grainPhase + 0.5) % 1.0) * PitchGrain;
                float winA = 0.5f - 0.5f * (float)Math.Cos(2.0 * Math.PI * grainPhase);
                float winB = 1.0f - winA;

                double delayA = ratio < 1.0 ? offsetA * (1.0 - ratio) : (PitchGrain - offsetA) * (ratio - 1.0);
                double delayB = ratio < 1.0 ? offsetB * (1.0 - ratio) : (PitchGrain - offsetB) * (ratio - 1.0);

                float sA = ReadRing(pitchWrite - delayA);
                float sB = ReadRing(pitchWrite - delayB);
                float y = sA * winA + sB * winB;

                if (bassBoost)
                {
                    lpState += 0.22f * (y - lpState);
                    y = y * 0.62f + lpState * 0.68f;
                }

                buf[i] = Math.Clamp(y, -1.4f, 1.4f);
                pitchWrite = (pitchWrite + 1) % PitchBufLen;
                grainPhase += 1.0 / PitchGrain;
                if (grainPhase >= 1.0) grainPhase -= 1.0;
            }
        }

        private float ReadRing(double idx)
        {
            while (idx < 0.0) idx += PitchBufLen;
            int i0 = ((int)idx) % PitchBufLen;
            int i1 = (i0 + 1) % PitchBufLen;
            float f = (float)(idx - Math.Floor(idx));
            return pitchRing[i0] + (pitchRing[i1] - pitchRing[i0]) * f;
        }

        private void ProcessRadio(float[] buf, int count)
        {
            const float hpA = 0.895f; // ~420 Hz highpass at 24 kHz
            const float lpA = 0.56f;  // ~3200 Hz lowpass at 24 kHz
            for (int i = 0; i < count; i++)
            {
                float x = buf[i];
                float hp = hpA * (hpPrevOut + x - hpPrevIn);
                hpPrevIn = x;
                hpPrevOut = hp;
                lpState += lpA * (hp - lpState);

                float drive = lpState * 2.4f;
                float sat = (float)Math.Tanh(drive) * 0.92f;
                float env = Math.Abs(x);
                noiseSeed = noiseSeed * 1664525u + 1013904223u;
                float n = ((noiseSeed >> 8) / 16777215f) * 2f - 1f;
                float hiss = env > 0.01f ? n * 0.025f : 0f;
                buf[i] = Math.Clamp(sat + hiss, -1.2f, 1.2f);
            }
        }

        private void ProcessRobot(float[] buf, int count)
        {
            const double step = (2.0 * Math.PI * 85.0) / SampleRate;
            for (int i = 0; i < count; i++)
            {
                float x = buf[i];
                float ring = x * (float)Math.Sin(robotPhase);
                robotPhase += step;
                if (robotPhase >= 2.0 * Math.PI) robotPhase -= 2.0 * Math.PI;

                float delayed = combBuf[combPos];
                float comb = x * 0.45f + ring * 0.65f + delayed * 0.48f;
                combBuf[combPos] = Math.Clamp(comb * 0.8f, -1.0f, 1.0f);
                combPos = (combPos + 1) % CombLen;
                buf[i] = Math.Clamp(comb, -1.35f, 1.35f);
            }
        }

        private void ProcessEcho(float[] buf, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float x = buf[i];
                float d = echoBuf[echoPos];
                echoLp += 0.35f * (d - echoLp);
                float outS = x + echoLp * 0.44f;
                echoBuf[echoPos] = Math.Clamp(x + echoLp * 0.42f, -1.2f, 1.2f);
                echoPos = (echoPos + 1) % EchoLen;
                buf[i] = Math.Clamp(outS, -1.4f, 1.4f);
            }
        }
    }
}

public static class VoiceParrotRecorder
{
    private const int SampleRate = 24000;
    private const int MaxCaptureSamples = 84_000; // 3.5s
    private const int MinSpeechSamples = 7_200;   // 0.30s
    private const float SpeechRmsThreshold = 0.018f;
    private const double SilenceEndSec = 0.55;

    private static readonly object gate = new();
    private static readonly List<float> capture = new(24_000);
    private static int activeActor;
    private static bool inSpeech;
    private static double lastSpeechAt = -100.0;
    private static double parrotPlayingUntil = -100.0;

    public static volatile bool Enabled;
    public static volatile int PreferredTargetActor;
    public static bool SuppressPlaybackForTest { get; set; }
    public static int LastClipLengthSamples { get; private set; }
    public static int ParrotCount { get; private set; }

    public static bool IsPlayingParrot => Clock.Now < parrotPlayingUntil;

    public static void Reset()
    {
        lock (gate)
        {
            capture.Clear();
            activeActor = 0;
            inSpeech = false;
            lastSpeechAt = -100.0;
            parrotPlayingUntil = -100.0;
            LastClipLengthSamples = 0;
            ParrotCount = 0;
        }
    }

    public static void Ingest24k(int actorNr, short[] pcm, int sampleCount, double now)
    {
        if (!Enabled || pcm == null || sampleCount <= 0) return;
        if (now < parrotPlayingUntil) return;
        if (!SuppressPlaybackForTest && (MicPipeline.ActiveSoundboardTrackCount > 0 || AiBotBrain.IsSpeaking)) return;

        int pref = PreferredTargetActor;
        double sumSq = 0.0;
        for (int i = 0; i < sampleCount; i++)
        {
            float s = pcm[i] / 32768f;
            sumSq += s * s;
        }
        float rms = (float)Math.Sqrt(sumSq / sampleCount);

        float[] finishBuf = null;
        lock (gate)
        {
            if (activeActor > 0 && actorNr != activeActor)
            {
                // Ignore other voices while locked onto a speaker unless preferred target overrides
                if (!(pref > 0 && actorNr == pref && rms >= SpeechRmsThreshold))
                    return;
                capture.Clear();
                activeActor = actorNr;
                inSpeech = false;
            }

            if (rms >= SpeechRmsThreshold)
            {
                if (!inSpeech)
                {
                    if (pref > 0 && actorNr != pref && activeActor == pref)
                        return;
                    capture.Clear();
                    activeActor = actorNr;
                    inSpeech = true;
                }
                lastSpeechAt = now;
                int room = MaxCaptureSamples - capture.Count;
                int copy = Math.Min(sampleCount, room);
                for (int i = 0; i < copy; i++)
                    capture.Add(Math.Clamp(pcm[i] / 32768f, -1f, 1f));
                if (capture.Count >= 76_800) // >= 3.2s
                {
                    finishBuf = PopCaptureLocked(now);
                }
            }
            else if (inSpeech)
            {
                int room = MaxCaptureSamples - capture.Count;
                int copy = Math.Min(sampleCount, room);
                for (int i = 0; i < copy; i++)
                    capture.Add(Math.Clamp(pcm[i] / 32768f, -1f, 1f));
                if (now - lastSpeechAt >= SilenceEndSec)
                {
                    finishBuf = PopCaptureLocked(now);
                }
            }
        }

        if (finishBuf != null)
        {
            MicPipeline.ApplyVoiceFilterForTest(finishBuf, 1); // Deep Bass
            MicPipeline.ApplyVoiceFilterForTest(finishBuf, 5); // Echo Hall
            LastClipLengthSamples = finishBuf.Length;
            ParrotCount++;
            parrotPlayingUntil = now + finishBuf.Length / (double)SampleRate + 0.45;
            if (!SuppressPlaybackForTest)
                MicPipeline.PlaySoundboard(finishBuf, "EchoGhost", loop: false, overlap: false, 1.15f, 0.94f);
        }
    }

    private static float[] PopCaptureLocked(double now)
    {
        inSpeech = false;
        activeActor = 0;
        if (capture.Count < MinSpeechSamples)
        {
            capture.Clear();
            return null;
        }
        var buf = capture.ToArray();
        capture.Clear();
        lastSpeechAt = now;
        return buf;
    }
}

public static class SystemAudioLoopback
{
    private const int CLSCTX_ALL = 23;
    private const int eRender = 0;
    private const int eConsole = 0;
    private const int AUDCLNT_SHAREMODE_SHARED = 0;
    private const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
    private const int WAVE_FORMAT_PCM = 1;
    private const int WAVE_FORMAT_IEEE_FLOAT = 3;
    private const int WAVE_FORMAT_EXTENSIBLE = 0xFFFE;
    private const int TargetRate = 24000;

    private static readonly Guid CLSID_MMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    private static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
    private static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new("00000003-0000-0010-8000-00aa00389b71");

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        int Initialize(int shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
        int GetBufferSize(out uint pNumBufferFrames);
        int GetStreamLatency(out long phnsLatency);
        int GetCurrentPadding(out uint pNumPaddingFrames);
        int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
        int GetMixFormat(out IntPtr ppDeviceFormat);
        int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
        int Start();
        int Stop();
        int Reset();
        int SetEventHandle(IntPtr eventHandle);
        int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
        int ReleaseBuffer(uint numFramesRead);
        int GetNextPacketSize(out uint pNumPacketSizes);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX_RAW
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    private static readonly object gate = new();
    private static CancellationTokenSource cts;
    private static Thread worker;
    private static volatile bool running;
    public static bool IsRunning => running;

    public static bool Start(out string error)
    {
        error = null;
        lock (gate)
        {
            if (running) return true;
            cts = new CancellationTokenSource();
            var token = cts.Token;
            running = true;
            worker = new Thread(() => CaptureLoop(token))
            {
                IsBackground = true,
                Name = "YBM_WasapiLoopback"
            };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            return true;
        }
    }

    public static void Stop()
    {
        CancellationTokenSource oldCts;
        lock (gate)
        {
            running = false;
            oldCts = cts;
            cts = null;
            worker = null;
        }
        try { oldCts?.Cancel(); } catch { }
        try { oldCts?.Dispose(); } catch { }
    }

    private static void CaptureLoop(CancellationToken ct)
    {
        IAudioClient audioClient = null;
        IntPtr fmtPtr = IntPtr.Zero;
        try
        {
            Type enumType = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator);
            if (enumType == null) { running = false; return; }
            var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(enumType);
            if (enumerator == null || enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out var device) != 0 || device == null)
            {
                running = false;
                return;
            }

            Guid iidClient = IID_IAudioClient;
            if (device.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out var clientObj) != 0 || clientObj is not IAudioClient ac)
            {
                running = false;
                return;
            }
            audioClient = ac;

            if (audioClient.GetMixFormat(out fmtPtr) != 0 || fmtPtr == IntPtr.Zero)
            {
                running = false;
                return;
            }

            var wf = Marshal.PtrToStructure<WAVEFORMATEX_RAW>(fmtPtr);
            int channels = Math.Max(1, (int)wf.nChannels);
            int srcRate = Math.Max(8000, (int)wf.nSamplesPerSec);
            int bits = Math.Max(8, (int)wf.wBitsPerSample);
            bool isFloat = wf.wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
            if (wf.wFormatTag == WAVE_FORMAT_EXTENSIBLE && wf.cbSize >= 22)
            {
                byte[] subBytes = new byte[16];
                Marshal.Copy(IntPtr.Add(fmtPtr, 24), subBytes, 0, 16);
                isFloat = new Guid(subBytes) == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;
            }
            else if (wf.wFormatTag != WAVE_FORMAT_PCM && !isFloat)
            {
                isFloat = bits == 32;
            }

            long hnsRequestedDuration = 10_000_000 / 5; // 200ms buffer
            if (audioClient.Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, hnsRequestedDuration, 0, fmtPtr, IntPtr.Zero) != 0)
            {
                running = false;
                return;
            }

            Guid iidCap = IID_IAudioCaptureClient;
            if (audioClient.GetService(ref iidCap, out var capObj) != 0 || capObj is not IAudioCaptureClient cap)
            {
                running = false;
                return;
            }

            if (audioClient.Start() != 0)
            {
                running = false;
                return;
            }

            double step = srcRate / (double)TargetRate;
            double readPos = 0.0;
            var monoList = new List<float>(4096);
            var outBuf = new short[1024];

            while (!ct.IsCancellationRequested && running)
            {
                int hr = cap.GetNextPacketSize(out uint packetFrames);
                if (hr != 0) break;

                if (packetFrames == 0)
                {
                    Thread.Sleep(8);
                    continue;
                }

                while (packetFrames > 0 && !ct.IsCancellationRequested && running)
                {
                    if (cap.GetBuffer(out IntPtr dataPtr, out uint numFrames, out uint flags, out _, out _) != 0)
                        break;

                    bool silent = (flags & 0x2) != 0 || dataPtr == IntPtr.Zero;
                    if (!silent && numFrames > 0)
                    {
                        int frameBytes = wf.nBlockAlign > 0 ? wf.nBlockAlign : channels * (bits / 8);
                        byte[] raw = new byte[numFrames * frameBytes];
                        Marshal.Copy(dataPtr, raw, 0, raw.Length);

                        for (int f = 0; f < numFrames; f++)
                        {
                            float sum = 0f;
                            int baseOff = f * frameBytes;
                            for (int c = 0; c < channels; c++)
                            {
                                if (isFloat && bits == 32)
                                    sum += BitConverter.ToSingle(raw, baseOff + c * 4);
                                else if (bits == 16)
                                    sum += BitConverter.ToInt16(raw, baseOff + c * 2) / 32768f;
                                else if (bits == 24)
                                {
                                    int s24 = raw[baseOff + c * 3] | (raw[baseOff + c * 3 + 1] << 8) | ((sbyte)raw[baseOff + c * 3 + 2] << 16);
                                    sum += s24 / 8388608f;
                                }
                            }
                            monoList.Add(sum / channels);
                        }
                    }

                    cap.ReleaseBuffer(numFrames);

                    int outCount = 0;
                    while (readPos < monoList.Count - 1 && outCount < outBuf.Length)
                    {
                        int i0 = (int)readPos;
                        double frac = readPos - i0;
                        float s = (float)(monoList[i0] + (monoList[i0 + 1] - monoList[i0]) * frac);
                        outBuf[outCount++] = (short)Math.Clamp((int)Math.Round(s * 32767f), short.MinValue, short.MaxValue);
                        readPos += step;
                    }
                    if (outCount > 0)
                        MicPipeline.FeedDefaultMic24k(outBuf, outCount);

                    int consumed = Math.Min((int)readPos, monoList.Count);
                    if (consumed > 0)
                    {
                        monoList.RemoveRange(0, consumed);
                        readPos = Math.Max(0.0, readPos - consumed);
                    }

                    if (cap.GetNextPacketSize(out packetFrames) != 0)
                        break;
                }
            }
        }
        catch { }
        finally
        {
            try { audioClient?.Stop(); } catch { }
            if (fmtPtr != IntPtr.Zero)
            {
                try { Marshal.FreeCoTaskMem(fmtPtr); } catch { }
            }
            running = false;
        }
    }
}
