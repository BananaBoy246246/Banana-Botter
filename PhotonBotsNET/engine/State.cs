using System.Text.Json.Serialization;

namespace BotEngine;

public struct V3
{
    public float x { get; set; }
    public float y { get; set; }
    public float z { get; set; }
    public V3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}

public struct Q4
{
    public float x { get; set; }
    public float y { get; set; }
    public float z { get; set; }
    public float w { get; set; }
}

/// <summary>Optional per-bot override so individual bots can act, target, mirror, or emote independently.</summary>
public sealed class BotSlotOverride
{
    public bool enabled { get; set; }
    public int action { get; set; } // 0=Idle,..., 32=AI Roam & Talk (mode 30), 33..46=Party/Interactive/Rig (modes 31..44), 47=AI Stand Still (mode 45), 48=AI Bot-to-Bot Conversation (mode 46), 49=AI Simon Says (mode 47)
    public int aiPartnerSlot { get; set; } = -1; // -1 = auto pair/circle, 0..9 = specific AI partner bot slot
    public bool useGlobalTarget { get; set; } = true;
    public int targetActor { get; set; }
    public string targetName { get; set; }
    public bool targetAuto { get; set; }
    public int orbitRadius { get; set; } = 3;
    public int orbitSpeed { get; set; } = 6;
    public float orbitYOffset { get; set; }
    public float copyDelaySeconds { get; set; } = 0.2f;
    public int emote { get; set; } = -1;
    public int emoteSeq { get; set; }
    public bool localPlayerEmote { get; set; }
    public float emoteSpeed { get; set; } = 1f;
    public bool spin { get; set; }
    public int spinSpeed { get; set; } = 3;
    public int tpSeq { get; set; }
    public int rigPosePreset { get; set; } = -1; // -1 = inherit global, 0..13 = override
    public int handGesture { get; set; } = -1;   // -1 = inherit global, 0..5 = override
    // In-Game Per-Bot Inspector overrides (-1 = inherit global)
    public int colorMode { get; set; } = -1;
    public float colorR { get; set; } = 1f;
    public float colorG { get; set; } = 1f;
    public float colorB { get; set; } = 0f;
    public string nickname { get; set; }
}

/// <summary>Mirrors the menu's State (JsonUtility field names) pushed as {t:"state",d:{...}}.</summary>
public sealed class BotState
{
    public V3 pos { get; set; }
    public V3 forward { get; set; }
    public int mode { get; set; }
    public int radius { get; set; }
    public int orbitSpeed { get; set; }
    public int walkSpeed { get; set; }
    public string room { get; set; }
    public string regionName { get; set; }
    public string zoneName { get; set; }
    public int botCount { get; set; }
    public int region { get; set; }
    public string nickname { get; set; }
    public int emote { get; set; } = -1;
    public int emoteSeq { get; set; }
    public bool localPlayerEmote { get; set; }
    public int emoteVolume { get; set; }
    public int micVolume { get; set; }
    public int visualizer { get; set; }
    public int visualizerStrength { get; set; }
    public float micLevel { get; set; }
    public int grab { get; set; }
    public V3 grabPos { get; set; }
    public int serializationRate { get; set; }
    public bool snappy { get; set; }
    public int statsMode { get; set; }
    public int myPing { get; set; }
    public int myFps { get; set; }
    public int myTargetFps { get; set; }
    public bool spin { get; set; }
    public int spinSpeed { get; set; }
    public bool mic { get; set; }
    public bool hqMic { get; set; }
    public bool copyMovement { get; set; }
    public bool copyMovementTrail { get; set; }
    public int trailDelay { get; set; }
    public int tpSeq { get; set; }
    public int summonSeq { get; set; }
    public V3[] slotTargets { get; set; }
    public Q4[] slotRotations { get; set; }
    public EngineConfig config { get; set; }
    public bool hold { get; set; }
    public bool joinOnly { get; set; }

    // Full local pose captured from the player's real rig (feet position + raw quaternions + hands).
    // Used verbatim when copyMovement is on so the rig matches exactly (no synthetic offsets).
    public bool poseValid { get; set; }
    public V3 bodyPos { get; set; }
    public Q4 bodyRot { get; set; }
    public Q4 headRot { get; set; }
    public V3 lHandPos { get; set; }
    public Q4 lHandRot { get; set; }
    public V3 rHandPos { get; set; }
    public Q4 rHandRot { get; set; }
    public float colorR { get; set; }
    public float colorG { get; set; }
    public float colorB { get; set; }
    public float[] colorGradient { get; set; }
    public int colorMode { get; set; }
    public int refreshSeq { get; set; }
    public int colorRpcIndex { get; set; } = -1;

    public int targetActor { get; set; }
    public string targetName { get; set; }
    public bool targetAuto { get; set; }
    public float orbitYOffset { get; set; }
    public int orbitStyle { get; set; } // 0=Auto (By Bot Count), 1=Single Auto-Ring, 2=Multi-Ring (Concentric), 3=Classic Fixed
    public int formationControlMode { get; set; } // 0=Follow Target only, 1=Joystick Only (holds in place when idle)
    public float followSpacing { get; set; } = 0.52f;
    public bool formationColorTheme { get; set; }
    public bool orbitAutoDance { get; set; }
    public float copyDelaySeconds { get; set; }
    public float copyStepSeconds { get; set; }
    public bool copyStagger { get; set; }
    public float[] botCopyDelays { get; set; }
    public float emoteSpeed { get; set; } = 1f;
    public bool emoteAudio { get; set; } = true;
    public BotSlotOverride[] slotOverrides { get; set; }
    public int slotTpSeq { get; set; }

    // Freeze, VR grab/arm posing, throw physics, gravity, body orientation/spaz, and head rotation/spaz
    public bool freezeBots { get; set; }
    public bool grabBots { get; set; } = true;
    public bool grabHands { get; set; } = true;
    public bool grabHead { get; set; } = true;
    public bool allowOthersGrab { get; set; } = true;
    public bool throwPhysics { get; set; } = true;
    public float throwStrength { get; set; } = 1.5f;
    public float punchStrength { get; set; } = 1.8f;
    public bool gravityEnabled { get; set; } = true;
    public float gravityScale { get; set; } = 1.0f;
    public bool autoFloorY { get; set; } = true;
    public float floorY { get; set; } = 11.9f;
    public int bodyPoseMode { get; set; } // 0..12 (12=Joystick Tilt/Roll)
    public float bodyPitch { get; set; }
    public float bodyYaw { get; set; }
    public float bodyRoll { get; set; }
    public int bodySpinSpeed { get; set; } = 6;
    public int headPoseMode { get; set; }
    public float headPitch { get; set; }
    public float headYaw { get; set; }
    public float headRoll { get; set; }
    public int headSpinSpeed { get; set; } = 10;
    public int poseResetSeq { get; set; }

    // Rig Poses, Gestures, Owl Stare, Rig FX & Live Appearance
    public int rigPosePreset { get; set; }      // 0=None, 1..8 classic, 9..13 crawl/belly/butt/minecraft, 14=Rec Room, 15=Still Beyblade, 16=Auto-Griddy, 17=Pinch Climb, 18=Elevator Climb, 19=Funny Run
    public int handGesture { get; set; }        // 0=Open, 1=Fist/Grip, 2=Point, 3=Thumbs Up, 4=Finger Gun, 5=Wave
    public int owlStareMode { get; set; }       // 0=Off, 1=Target, 2=Nearest, 3=Eye Contact Only, 4=Stare At Gun, 5=Stare At All
    public V3 starePoint { get; set; }
    public int rigFxMode { get; set; }          // 0=Normal, 1=Ghost Slow-Step, 2=Laggy (0.5s), 3=Snappy
    public int flipSeq { get; set; }
    public int flipStyle { get; set; }          // 0=Backflip, 1=Frontflip, 2=Barrel Roll L, 3=Barrel Roll R
    public int rigRecMode { get; set; }         // 0=Off, 1=Recording, 2=Playing Loop
    public int rigRecSeq { get; set; }
    public bool rigRecStagger { get; set; }
    public bool copyTargetName { get; set; }
    public float rainbowSpeed { get; set; } = 1.0f;

    // VR Joystick Bot Drive (used by mode=11 Joystick Fly, mode=12 Joystick WalkSim, & aerial constructs)
    public float joyMoveX { get; set; }
    public float joyMoveY { get; set; }
    public float joyUpDown { get; set; }
    public float joyTurnX { get; set; }
    public float joyYawDeg { get; set; }

    // Live VR hand transforms & controller grips from YellowBotMenu (works regardless of LobbyTracker target)
    public bool vrHandsValid { get; set; }
    public int localActorNr { get; set; }
    public bool vrLeftGrab { get; set; }
    public bool vrRightGrab { get; set; }
    public V3 vrLHandPos { get; set; }
    public Q4 vrLHandRot { get; set; }
    public V3 vrRHandPos { get; set; }
    public Q4 vrRHandRot { get; set; }

    // Per-bot live Gorilla Tag map collision results (floor height, raw surface height, surface normal & SphereCast wall/ground hits; <= -90000 or NaN means unused).
    public float[] slotFloorY { get; set; }
    public float[] slotSurfaceY { get; set; }
    public V3[] slotCollidedPos { get; set; }
    public V3[] slotCollidedNormal { get; set; }
    public V3[] slotGroundNormal { get; set; }

    // Per-bot live Unity 6 Rigidbody physics proxy state streamed from YellowBotMenu (RigPhysics).
    public int[] slotPhysEpoch { get; set; }
    public V3[] slotPhysPos { get; set; }
    public Q4[] slotPhysRot { get; set; }
    public V3[] slotPhysVel { get; set; }
    public int[] slotPhysSettled { get; set; }

    // Live world hand/grip states for all other non-bot lobby players streamed from VRRigCache.ActiveRigs.
    public RemotePlayerHands[] remoteGrabbers { get; set; }

    // AI Mode (Mode 30 & 38): per-bot Unity A* + 5-whisker nav direction (x/z=unit dir, y=throttle 0..1), look target, listen filters, & party settings.
    public V3[] slotNavDir { get; set; }
    public V3[] slotNavLookPos { get; set; }
    public bool aiListenEnabled { get; set; } = true;
    public int aiListenMode { get; set; } // 0=All Players, 1=Target Only, 2=Selected People (Whitelist)
    public int aiPersona { get; set; }    // 0=Chill Teammate, 1=Fast Roast, 2=Hype Announcer, 3=Whispering Ghost
    public string aiAllowedSpeakers { get; set; }
    public int aiHandShapeMode { get; set; } // 0=Auto from Speech, 1=Circle, 2=Heart, 3=Triangle, 4=Square, 5=Star, 6=Infinity, 7=Arrow, 8=Big/Small, 9=Expressive Talk
    public int aiConvoMode { get; set; }     // 0=Auto Pairs, 1=Group Circle, 2=Custom Partner
    public int aiConvoTopic { get; set; }    // 0=Random Mix, 1=Gorilla Tag, 2=Comedy/Roasts, 3=Space/Science, 4=Debates, 5=Shapes Show-and-Tell
    public bool aiVoiceCommands { get; set; } = true; // spoken "Hey BananaBot <command>" switches modes/emotes/freeze/tp
    public int skyShapeMode { get; set; } = 1; // 0=Auto Cycle, 1=Heart, 2=Star, 3=Crown, 4=Arrow
    public int tourStopIndex { get; set; }
    // Mode 41 (Wall-Cling Climb): closest wall/tree surface hit & normal per bot slot (<= -90000 means none).
    public V3[] slotWallPos { get; set; }
    public V3[] slotWallNormal { get; set; }

    // Approved features: Voice DSP filter (#16), Sky Bridge/Stairs (#2), Catapult trigger (#4), Custom Formation (#6)
    public int voiceFilter { get; set; } // 0=Normal, 1=Deep Bass, 2=Radio/Walkie, 3=Robot, 4=Helium/Chipmunk, 5=Echo Hall
    public int catapultSeq { get; set; }
    public float bridgeSlope { get; set; } = 0.28f;
    public int bipedalGait { get; set; } // 0=Walk, 1=Jog, 2=Sprint, 3=Stomp, 4=Crouch, 5=Sit, 6=Jump Hop
    public int walkSimState { get; set; } // 0=Off, 1=Idle, 2=Walk, 3=Sprint, 4=Crouch, 5=CrouchWalk, 6=Slide, 7=JumpUp, 8=JumpFall, 9=Land, 10=Fly, 11=Sit, 12=LieDown, 13=Flip, 14=Spider
    public int walkSimGesture { get; set; } // 0=None, 1=Wave, 2=Point, 3=Salute, 4=Clap, 5=HandsUp
    public int walkSimHeadGesture { get; set; } // 0=None, 1=NodYes, 2=ShakeNo
    public float walkSimFlipPitch { get; set; }
    public float walkSimFlipRoll { get; set; }
    public float walkSimPhase { get; set; }
    public float walkSimSpeed { get; set; }
    public float walkSimDirX { get; set; }
    public float walkSimDirZ { get; set; }
    public float walkSimPitchDeg { get; set; }
    public float walkSimCrouchBlend { get; set; }
    public bool walkSimSlideLeftLead { get; set; }
    public V3 walkSimSlideDir { get; set; }
    public bool hasSpiderSurface { get; set; }
    public Q4 spiderUpperRot { get; set; } = RigMath.Identity;
    public Q4 spiderLowerRot { get; set; } = RigMath.Identity;
    public V3 spiderSurfNormal { get; set; } = new(0f, 1f, 0f);
    public V3 spiderBackNormal { get; set; } = new(0f, 1f, 0f);
    public V3 spiderFL { get; set; }
    public V3 spiderFR { get; set; }
    public V3 spiderBL { get; set; }
    public V3 spiderBR { get; set; }
    public V3 spiderNormFL { get; set; } = new(0f, 1f, 0f);
    public V3 spiderNormFR { get; set; } = new(0f, 1f, 0f);
    public V3 spiderNormBL { get; set; } = new(0f, 1f, 0f);
    public V3 spiderNormBR { get; set; } = new(0f, 1f, 0f);
    public int spiderSkitterSeq { get; set; }
    public bool spiderSkitterIsLeft { get; set; }
    public bool spiderSkitterIsFront { get; set; }
    public float liveVelX { get; set; }
    public float liveVelY { get; set; }
    public float liveVelZ { get; set; }
    public bool hasLiveVel { get; set; }
    public float liveGroundY { get; set; }
    public bool hasLiveGroundY { get; set; }
    public Q4 liveBodyRot { get; set; } = RigMath.Identity;
    public bool hasLiveBodyRot { get; set; }
    public long legPoseSeq { get; set; }
    public double lastLegSyncAt { get; set; }
    public float legHeadRotX { get; set; } = 165f;
    public float legHeadRotY { get; set; } = 95f;
    public float legHeadRotZ { get; set; } = -5f;
    public float legTorsoGap { get; set; } = 0.34f;
    public float legKneeBend { get; set; } = 0.00f;
    public bool nemesisPuppetRide { get; set; }
    public bool leggedPunchable { get; set; }
    public bool puppetWalkSim { get; set; }
    public bool puppetMech { get; set; }
    public bool hasLegIkData { get; set; }
    public Q4 legIkBodyInitRot { get; set; } = RigMath.Identity;
    public V3 legIkLeftElbowDir { get; set; }
    public V3 legIkRightElbowDir { get; set; }
    public bool hasNativeHoldWeld { get; set; }
    public int nativeHoldViewId { get; set; }
    public V3 nativeHoldOffset { get; set; }
    public V3[] customFormationOffsets { get; set; }
    // Live local-player fur color sync (used by Mode 120 "My Legs" auto-match)
    public float myColorR { get; set; }
    public float myColorG { get; set; }
    public float myColorB { get; set; }
    public bool hasMyColor { get; set; }
    // Customizable ii's Stupid Menu Bees (Mode 9)
    public int beeStyle { get; set; } // 0=ii's Stupid Bees (TP), 1=Ghost BEES (4-Phase Flight), 2=Hybrid (TP + Hover Buzz)
    public float beeTeleportDelay { get; set; } = 0.777f;
    public float beeTeleportHeight { get; set; } = 1.0f;
    public bool beeSyncAll { get; set; }
    public bool beeIncludeMe { get; set; }
    // Mode 122: Ghost Flicker / Blink Teleport speed (seconds per step)
    public float ghostBlinkSpeed { get; set; } = 1.35f;

    // Bot Tag Mods (ii's Stupid Menu-style automated RPC_ReportTag + close-range snap)
    public int gameModeViewId { get; set; }
    public int reportTagRpcIndex { get; set; } = -1;
    public int[] infectedActors { get; set; }
    public bool tagAll { get; set; }
    public bool tagAura { get; set; }
    public float tagAuraRadius { get; set; } = 4.5f;
    public bool tagTarget { get; set; }
    public bool flickTag { get; set; }
    public bool autoInfectBots { get; set; }
    public bool tagNeverMe { get; set; } = true;
    public int tagGunActor { get; set; }
    public int tagGunSeq { get; set; }

    // Ghost Persona Pack (Mode 95) & Scripted Ghost Event Sequencer (Mode 97)
    public int ghostPersona { get; set; } // 0=PBBV, 1=Daisy09, 2=Statue, 3=J3VU, 4=Banshee
    public int ghostSeqTrigger { get; set; }
    public bool betaEmoteWaveDelay { get; set; }
    public bool betaMirrorDancers { get; set; }
    public bool betaFreezeFrame { get; set; }
    public bool betaUnlocked { get; set; }

    // Server-sided Forest Train Shrink (VRRigReliableState.sizeLayerMask + enter-trigger pulse + ground height scaling)
    public bool trainShrink { get; set; }
    public int trainSizeLayerMask { get; set; } = 2;
    public float trainScale { get; set; } = 0.38f;
    public float trainEase { get; set; } = 0.33f;
    public bool trainInstant { get; set; }
    public bool trainKeepSmall { get; set; } = false;
    public V3 trainBoundsCenter { get; set; }
    public V3 trainBoundsExtents { get; set; }
    public V3 trainEnterPos { get; set; }
    public bool trainEnterValid { get; set; }

    // Unmodded-visible Rig & Visuals
    public int hoverboardMode { get; set; } // 0=Off, 1=Hold Right, 2=Hold Left, 3=Surf Underfoot, 4=Spin Finger, 5=Rainbow Surf
    public int hoverboardSkinActor { get; set; }
    public int braceletMode { get; set; }   // 0=Off, 1=Rainbow, 2=Gold Banana, 3=Squad Sync, 4=Sparkle Cycle
    public bool braceletLeftHand { get; set; }
    public bool builderWatch { get; set; }
    public int monkeFaceMode { get; set; }  // 0=Off, 1=Monke Chatter, 2=Shocked Eyes, 3=Auto Reactive
    public bool expressiveIk { get; set; }

    // Unmodded-visible World & Interactive
    public int freeHoverboardViewId { get; set; }
    public int dropBoardRpcIndex { get; set; } = -1;
    public int dropBoardSeq { get; set; }
    public int snowballMode { get; set; }   // 0=Off, 1=Hold Right, 2=Hold Both, 3=Juggle & Toss, 4=Rapid Hand Fire, 5=Stealth From My Hand
    public int snowballFireRate { get; set; } = 1; // 0=Normal 0.34s, 1=Fast 0.16s, 2=Rapid 0.105s
    public float snowballSpeed { get; set; } = 18f;
    public bool snowballAimTarget { get; set; } = true;
    public V3 localSnowballAimDir { get; set; }
    public int throwableIndex { get; set; }
    public int tossSnowballSeq { get; set; }
    public int nearRopeId { get; set; } = -1;
    public V3 nearRopePos { get; set; }
    public int ropeSwingViewId { get; set; }
    public int ropeSetVelRpcIndex { get; set; } = -1;
    public int nearSurfaceId { get; set; } = -1;
    public V3 nearSurfacePos { get; set; }
    public bool nearSurfaceIsBlock { get; set; }

    // Unmodded-visible Bot Showmanship
    public int playSplashRpcIndex { get; set; } = -1;
    public int splashSeq { get; set; }
    public bool autoSplash { get; set; }
    public int cosmeticTryonRpcIndex { get; set; } = -1;
    public int sparkleSeq { get; set; }
    public bool autoSparkle { get; set; }
    public bool sparkleLoop { get; set; }
    public bool highFiveFx { get; set; }

    // Stealth Hand Blaster (snowballMode == 5: bots tuck hidden underground <4m below menu user's hand)
    public int localHandFireMask { get; set; } // 0=idle, 1=right, 2=left, 3=both
    public V3 localRHandFirePos { get; set; }
    public V3 localRHandFireDir { get; set; }
    public V3 localLHandFirePos { get; set; }
    public V3 localLHandFireDir { get; set; }
    public bool stealthAutoFire { get; set; }

    // Expanded Native GTFX Suite (100% rate-limited, unmodded-visible, zero SendReport)
    public int playGeodeRpcIndex { get; set; } = -1;
    public int onHandTapRpcIndex { get; set; } = -1;
    public int geodeSeq { get; set; }
    public bool geodeFxLoop { get; set; }
    public int handTapFxMode { get; set; } // 0=Off, 1..10=Surface presets, 11=Cycle All
    public int[] surfaceMatIndices { get; set; }
    public int snowBurstFxMode { get; set; } // 0=Off, 1=On Bots, 2=On Me, 3=On Target, 4=Lobby Wave
    public bool splashAura { get; set; }
    public bool gtfxShow { get; set; }

    // Expanded Unmodded-Visible Badges & Snow Burst Target Gun
    public int updateQuestScoreRpcIndex { get; set; } = -1;
    public int updateRankedInfoRpcIndex { get; set; } = -1;
    public int questScoreMode { get; set; } // 0=Off, 1=100, 2=999, 3=9999, 4=Live Counter
    public int rankedBadgeMode { get; set; } // 0=Off, 1=Bronze, 2=Gold, 3=Diamond, 4=Max 4000 ELO, 5=Cycle Tiers
    public int rankedMaxTier { get; set; } = 17;
    public int[] roomActorNrs { get; set; } = Array.Empty<int>();
    public int snowBurstGunActor { get; set; }

    // Approved FX Trails, Beat Sync, Ramp Drop, Emote Freeze & Watch-Together PC Audio Loopback
    public int footstepTrailMode { get; set; } // 0=Off, 1..10=Surface presets, 11=Cycle All
    public bool waterWalkTrail { get; set; }
    public bool beatSyncFx { get; set; }
    public bool hoverboardRampDrop { get; set; }
    public bool emoteFreeze { get; set; }
    public bool pcAudioLoopback { get; set; }

    // Custom Projectile Color (Bot-launched + Stealth From My Hand + Held Throwables, Beta)
    public int projectileColorMode { get; set; } = 2; // 0=Match Bot, 1=Custom RGB, 2=Rainbow, 3=White, 4=Banana Gold, 5=Crimson Fire, 6=Electric Cyan, 7=Toxic Lime, 8=Hot Pink, 9=Midnight Purple, 10=Strobe Random
    public float projectileColorR { get; set; } = 1f;
    public float projectileColorG { get; set; } = 0.85f;
    public float projectileColorB { get; set; } = 0.1f;

    // Approved 19 Unmodded-Visible Beta FX Extensions (1,2,3,4,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20)
    public bool goldWaveChoreo { get; set; }
    public int playHandTapRpcIndex { get; set; } = -1;
    public int handTapBeatboxMode { get; set; }
    public bool stiltTapSparkles { get; set; }
    public int playSelfInstrumentRpcIndex { get; set; } = -1;
    public int selfInstrumentRiffMode { get; set; }
    public int nonCosmHandRpcIndex { get; set; } = -1;
    public bool nonCosmHandFlash { get; set; }
    public int questPointsChimeSeq { get; set; }
    public bool rainbowImpactBurst { get; set; }

    // Approved Networked World & Rig Features (1,2,3,6,7,8,9,11,12,13,14,15,16)
    public bool ownerUnlocked { get; set; }
    public int updateNativeSizeRpcIndex { get; set; } = -1;
    public bool botNativeSizeEnabled { get; set; }
    public float botNativeSizeScale { get; set; } = 1.0f;
    public int botScalePulseMode { get; set; } // 0=Off, 1=Breathing Wave, 2=Staggered Ripple, 3=Audio-Reactive
    public int subCosmeticCycleRpcIndex { get; set; } = -1;
    public int subCosmeticSignalRpcIndex { get; set; } = -1;
    public bool botSubCosmeticCycle { get; set; }
    public int botSubCosmeticPackedId { get; set; }

    // Monke Blocks BuilderResizeWatch unmodded-visible sizeLayerMask (0=Off, 1=Shrink, 2=Grow)
    public int blocksSizeMode { get; set; }
    public int blocksShrinkMask { get; set; } = 2;
    public int blocksGrowMask { get; set; } = 1;

    // Approved 31 World, Stage, Toy, Ghost & SI Features (Beta)
    public int playDrumRpcIndex { get; set; } = -1;
    public int jamBandMode { get; set; } // 0=Off, 1=Acoustic Jam, 2=Rock Groove, 3=Drumline Cascade, 4=Bongo Rhythm
    public int jamBandDrumCount { get; set; } = 2;
    public int wearableLightshowMode { get; set; } // 0=Off, 1=Strobe Wave, 2=Slot Chase, 3=Binary Ripple, 4=Beat Sync
    public bool paperPlaneSquadLoop { get; set; }
    public int paperPlaneSquadSeq { get; set; }

    // Live 3-channel finger curls for Massive Floating Gorilla Tag Hand (0..1)
    public float vrLIndex { get; set; }
    public float vrLGrip { get; set; }
    public float vrLThumb { get; set; }
    public float vrRIndex { get; set; }
    public float vrRGrip { get; set; }
    public float vrRThumb { get; set; }

    // Giant Hand options (#2 + Mode 109)
    public int giantHandSide { get; set; } // 0=Right Hand, 1=Left Hand, 2=Dual Both Hands
    public float giantHandScale { get; set; } = 1.0f; // 0.5..2.5
    public float giantHandHeight { get; set; } = 2.4f; // 0.5..6.0

    // All-Map SizeChanger Scanner (#1) & Owner-Only Bot Scale Orchestra (#4)
    public int scannedSizeMask { get; set; }
    public int botScaleOrchestraMode { get; set; } // 0=Off, 1=Match My Size, 2=Inverted, 3=Small-to-Giant Cascade
    public float localNativeSize { get; set; } = 1.0f;

    // Mod-Checker Custom Properties, Platform & Custom Stats Sync (#5, #11, #12)
    public string[] botCustomModKeys { get; set; } = Array.Empty<string>();
    public string botPlatformTag { get; set; } = "";
    public int botCustomPropsSeq { get; set; }
    public bool botCustomStatsEnabled { get; set; }
    public int botCustomFps { get; set; } = 90;
    public int botCustomTargetFps { get; set; } = 90;
    public int botCustomPing { get; set; } = 32;
    public bool botSpazStats { get; set; }

    // Quest 3 / 3S Full-Body Tracking (FBT) live leg pose
    public bool hasFbtLegs { get; set; }
    public V3 fbtHipPos { get; set; }
    public Q4 fbtHipRot { get; set; } = RigMath.Identity;
    public V3 fbtLFootPos { get; set; }
    public V3 fbtLFootFwd { get; set; } = new(0f, 0f, 1f);
    public V3 fbtLFootUp { get; set; } = new(0f, 1f, 0f);
    public V3 fbtRFootPos { get; set; }
    public V3 fbtRFootFwd { get; set; } = new(0f, 0f, 1f);
    public V3 fbtRFootUp { get; set; } = new(0f, 1f, 0f);
    public bool fbtHasKnees { get; set; }
    public V3 fbtLKneePos { get; set; }
    public V3 fbtRKneePos { get; set; }
    public bool fbtHasShKneeDirs { get; set; }
    public V3 fbtShLeftElbowDir { get; set; }
    public V3 fbtShRightElbowDir { get; set; }

    // Fixed concert stage anchor captured when user clicks Travis Scott / Juice WRLD event
    public bool hasConcertAnchor { get; set; }
    public V3 concertAnchorPos { get; set; }
    public float concertAnchorYaw { get; set; }
    public float concertAnchorGroundY { get; set; }
    public int concertAnchorSeq { get; set; }
    public bool leggedEmotesAtSpawn { get; set; }
    public bool hasLiveHandPos { get; set; }
    public int liveHandPos { get; set; }
    public string aiSpatialContext { get; set; } = "";
    public string aiLocalModel { get; set; } = "";

    public BotState ShallowCopy() => (BotState)MemberwiseClone();
}

public sealed class RemotePlayerHands
{
    public int actorNr { get; set; }
    public string name { get; set; }
    public bool leftGrab { get; set; }
    public bool rightGrab { get; set; }
    public V3 lPos { get; set; }
    public Q4 lRot { get; set; }
    public V3 rPos { get; set; }
    public Q4 rRot { get; set; }
}

public sealed class Envelope
{
    public string t { get; set; }
    public BotState d { get; set; }
    public string msg { get; set; }
}
