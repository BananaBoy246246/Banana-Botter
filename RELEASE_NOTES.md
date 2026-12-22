# Banana Botter v1.7.0

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
FIXED:
+ Case-sensitive Photon room join fix: preserved exact room name casing (e.g. lowercase rooms like "jr2") instead of forcing uppercase, with automatic uppercase fallback across regions if not found
+ Fixed region-retry loop skipping the primary region (usw) after cycling through usw -> us -> eu
+ Aligned Photon auth post-data (SubZone = "None", IsPublic) with Gorilla Tag 1.1.155
+ Eliminated startup Steam AutoSignIn vs menu summon concurrent login race (steam session disconnected) via per-account sign-in locking
+ Verified 109/109 isolated selftests (Selftests #1-#93) with zero compiler warnings in HeavyObfuscator and Banana_Botter_Menu.dll

ADDED:
+ Mode 120: My Legs (Give Yourself Legs) (FOR EVERYONE under Bots -> Core): attaches a color-matched, hidden-head leg bot directly beneath your torso with velocity-driven walk/run stride, in-place pivot stepping, dance knee-flex & hip sway, airborne dangle, 7 selectable gaits (Walk, Jog, Sprint, Stomp, Crouch, Sit, Jump Hop), non-overlapping companion ring for extra bots, and AI voice commands ("give me legs", "my legs")

CHANGED:
+ Menu BuildEngineConfig() now mirrors the live connected PhotonNetwork.NetworkingClient AppId, AppVersion, and AuthPostData["AppVersion"] directly from the running Gorilla Tag client
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.