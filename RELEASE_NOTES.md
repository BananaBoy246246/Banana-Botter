# Banana Botter v1.9.0

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
ADDED:
+ Full-screen PC Fortnite Emote Wheel (hold B to open, move mouse to select, Left/Right click to change pages at 8 per page, press N to stop all emotes) with real icons, Burbank font, audio SFX, and smart target auto-mode
+ NullAgent local AI voice assistant integration (github.com/toasta-xx/AI-LIB)
+ Persistent config saving for all mod-check spoofs, ESP overlays, and Minecraft nametag settings
+ Dedicated Beta "Legs" tab with 1:1 zero-delay Mode 120 Bot Legs + Networked Hamburbur/ZlothY Legs WalkSim (walk, sprint, crouch, baseball slide, jump, lp instant menu-to-engine sync, Slot 0 priority wire rate, VRRig.PostTick/RemoteRigUpdate/GorillaIKMgr/PreCull lock)

CHANGED:
+ Lobby join retries now fire every 0.5 seconds across regions, room-full/closed responses, and send/auth retries (keeping ghost timeout safety on 32750/32746)
+ BotEngine.exe now always auto-launches on menu startup with a retry watchdog and faster 500ms menu auto-link loop
+ Moved all Legs features (My Legs Mode 120, WASD Bot-Legs WalkSim, WASD Legs WalkSim, Legs Not Arms, Speed, and Footstep/Slide SFX) to Beta-only access

FIXED:
+ Eliminated per-packet JsonSerializerOptions allocations in BotEngine.exe and added latest-wins ~180-byte lp pose packets to prevent queue lag
+ Added live velocity and ground height sync for running, jumping, and baseball slides in Mode 120
+ Verified 110/110 isolated BotEngine selftests and Installer selftests with zero warnings in HeavyObfuscator and Banana_Botter_Menu.dll
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.
