Changelog vs. 1.10.7

```diff
CHANGED:
+ Removed all client-sided bot movement, sync-buffer delay swap, and local shadow-lerp overrides so local view matches what every other vanilla player sees
+ Locked two-legged forward-knee IK (usingNewIK=true) server-side across all bipedal and leg modes (Modes 78, 79, 80, 81, 82, 83, 84, 85, 91, 92, 93, 120, 124)
+ Locked all two-legged emotes server-side using shared welded body offsets, upperRot * Rz(180) rotations, synchronized floor clamps, hidden leg head orientation, and fused foot rotations
+ Extended back-to-back lockstep pair serialization to all bipedal modes so upper and lower bots update on the same network tick for everyone
+ Wired live GorillaIK forward-knee pole vectors (hasLegIkData, legIkBodyInitRot, legIkLeftElbowDir, legIkRightElbowDir) from BotModMenu to BotEngine over IPC

FIXED:
+ Prevented right-hand hold-weld from whipping or detaching the leg bot during emotes, Clap, HandsUp, and Spider mode while enabling both arms in Spider mode
+ Guarded RefreshSingleRig and LegsNotArmsIkPatch so client-side LegsNotArms overrides never touch any bot rig
+ Removed procedural beat drift during Mode 82 emotes and zeroed velocity lead during Mode 120 emotes
+ Blocked expressiveIk and body/rig pose presets from overriding lower-limb leg-bot joints
+ Added Selftest #97 verifying server-sided forward-knee IK and welded two-legged emote lock across Modes 78, 82, 92, 120, and 124
```