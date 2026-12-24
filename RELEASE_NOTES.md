# Banana Botter v1.10.0

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
NEW & IMPROVED:
+ Unlocked Legs, WalkSim, Mode 120 (My Legs), Mode 124 (Nemesis Fused Pair), and 2-Bot Puppet Avatar Ride for ALL users (moved out of Beta into the Poses -> Legs tab)
+ Added 2-Bot Puppet Avatar Ride (Mode 124): pilot the fused 2-bot avatar directly with split audio (your live mic streams through Top Bot Slot 0 with independent lip-sync while emotes/soundboard/TTS stream from Leg Bot Slot 1+)
+ Real player rig is automatically muted and parked visibly on the ground watching your 2-bot avatar; press RightShift + > anytime to instantly switch back to your main account and restore your mic
+ Rebuilt 1:1 reference bot proportions & posture (compact 0.34m torso gap, 0.07m natural knee bend, hidden leg head at 112/0/0) with live Torso Gap, Knee Bend, and 0-50ms Sync Delay sliders plus Nemesis 1:1 / Tall Athletic / Chibi Compact presets
+ Rebuilt WalkSim & bot walk animations to scale smoothly with velocity, adapt to full 2D movement direction (forward, strafe left/right, diagonals), and cleanly reverse when backing up (fixed inverted Z stride sign under Rz(180))
+ Added controller-space palm/hand rotations for Idle, Walk, Sprint, Crouch, Sit, Slide, Wave, Point, Salute, Clap (palms facing each other), Hands Up (palms forward), and Mode 124 emotes (preserving real ef.LHandRot / ef.RHandRot + clamped BodyOffset)
+ Added natural +-28 deg dance torso groove to non-acrobatic emotes while keeping upside-down over-tilts blocked
+ Upgraded Mode 120 server-sided sync: always-on native hold-weld through emotes/gestures, 30 Hz paired back-to-back UDP flushes, removal of shadow backward drag, and tunable 0-50ms Main-Rig Sync Buffer
+ Added Nemesis Nametags customizer, Visuals & ESP suite, World & Cam tools, and pixel-width-sorted Advanced ArrayList matching the active menu theme
+ Added top-right Emote Wheel search bar with live click/star results and dedicated Hold-M Favorites-Only wheel
+ Verified zero client-sided bot overrides, zero PII leaks, zero warnings in Banana_Botter_Menu.dll, and 100% isolated empty-folder selftest pass across Release, Obfuscated, and GitHub Release builds
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.
