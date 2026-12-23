# Banana Botter v1.9.1

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
FIXED:
+ Fixed bots disconnecting/getting kicked when entering Stump, City, or changing maps inside private rooms (sameRoom now compares room/region/joinOnly case-insensitively instead of respawning on zone changes)
+ Fixed Photon Cloud & MonkeAgent kicks on Mode 120 leg bot (safe 28 Hz Slot 0 wire cap, calmer reliable Event 206 keyframes, 35ms-gated FlushLegBotImmediate, 2.5s color RPC cooldown, genuine-only teleport bursts)
+ Buried Mode 120 leg bot head deep behind chest wall (Euler(35, 0, 180) + local (0, -0.14, -0.04) tuck) so face/mouth never z-fight or poke through
+ Aligned Mode 120 leg bot coaxially with main body (fwdBias 0.00f), lowered height (topGap 0.48f, crouch/land 0.38f), kept Baseball Slide anchored below hips (-0.34f, pitch -22 deg, floor-level feet), and forced exact player fur color code matching
+ Fixed flailing walk/sprint leg animations by calibrating bipedal cadence (1.05-1.75 Hz walk, 1.6-2.45 Hz sprint), removing lateral hip sway, and keeping strides inside natural IK reach
+ Added WalkSim center-screen FPS mouse lock on PC (automatically unlocks when opening the Insert GUI, B Emote Wheel, or text input) and V key 1st-person / 3rd-person camera toggle
+ Fixed WalkSim 1st-person (V) black screen on PC by snapping the desktop camera with Cinemachine disabled and MirrorOnly masked out instead of deactivating thirdPersonCamera
+ Fixed post-emote stuck tilted head on non-VR PC by capturing/restoring VRRig.LocalRig.head.rigTarget.localRotation, stopping BotEngine emotes on WASD cancel, and keeping zero roll on solo emote turn-back
+ Fixed WalkSim + Mode 120 animations (natural hip-height upper arms with zero jump bunny ears, raised walk/sprint leg extension eliminating crab knees, matched slide/crouch torso pitch and forward tuck hiding bot chest)
+ Verified 110/110 isolated BotEngine selftests and Installer selftests with zero warnings in HeavyObfuscator and Banana_Botter_Menu.dll
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.
