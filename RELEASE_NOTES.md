# Banana Botter v1.10.4

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
ADDED & IMPROVED:
+ All 23 Player Models Built-In & Embedded (Admin -> Models): all 4 re-baked clean 8-bone .blend models (Buff Gorilla, Monkus, Penguin Paradise, Yeeps Hide & Seek) plus all 19 NachoEngine .gtmodel AssetBundles are now embedded directly inside Banana_Botter_Menu.dll for instant offline loading with zero downloads required (external custom .gtmodel fallback retained)
+ Desktop Microsoft Edge URL Launcher & Live Stream Controller: video-capable console items (iPhone, Admin iPhone, Samsung Phone, Video Player, Media Player, TV Screen, Netflix, and Cinema Screen) now open native Windows desktop popups instead of in-game overlays, launching Microsoft Edge with a persistent login profile and software compositing (--disable-gpu) and streaming live cropped 854x480 BGRA frames straight onto the in-game screen with browser controls (Back, Forward, Reload, Fill Video), playback controls (Play/Pause, -10s/+10s, Restart, Mute, Vol -/+), in-game screen controls (Size -/+, Move To Me, Stop & Close), and PC Audio -> Bots loopback toggle

FIXED:
+ Player Model Limb Explosions & FastIKFabric Math: fixed inverted GetRotationRootSpace in FastIKFabric, removed premature Awake() initialization, added ConfigureAndInit, matched NachoEngine AssignModel parenting order, and applied V3 100x torso scaling before measuring IK bone lengths so arm chains match real world size
+ Built-In Model Rigging, Normals & Colors: re-baked all 4 .blend rigs onto contiguous 8-bone skeletons with (-x, z, -y) conversion and swapped (p0, p2, p1) winding for outward normals, kept all 8 bones connected at fixed localPosition with zero-stretch segment-aligned arm driving, synthesized Penguin Paradise's missing Head bone, preserved authored/Principled BSDF material colors, respected CustomColors/colorMat matching on .gtmodel rigs, and set double-sided (_Cull = 0) stereo materials so both VR eyes render cleanly
+ Verified zero warnings across HeavyObfuscator and Banana_Botter_Menu.dll, zero illegal proxies, zero PII leaks, zero emojis, and isolated selftests across Release, Obfuscated, and GitHub Release builds
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.

### SHA-256 Checksums
```
fb3f1e2eae4a834eb8f6051739cfbcde6610ce126cc473a9aaca2ec4b0b0d40c  BananaBotterInstaller.exe
b96cb32f5a43fc715e5f7c1eacbad279f34be93937cc426b6b39c6708aa63b3a  BotEngine.exe
ac70517eaa5760134c08d93cecafd85a90b6127f063a469c87032256bc51d942  Banana_Botter_Menu.dll
```