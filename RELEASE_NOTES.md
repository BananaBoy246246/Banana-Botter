# Banana Botter v1.6.0

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
FIXED:
+ Gorilla Tag 1.1.155 bot lobby join fix: updated AppVersion to 2027prependnewyearyay.live1.1.1.155 and Mothership Deployment ID to 629d42fe-696a-42f5-aebf-790674eadd35
+ Automatic stale config.json upgrade on startup and live Mothership/PlayFab token refresh without dropping Steam sessions when game endpoints update
+ Menu BuildEngineConfig now prioritizes live runtime NetworkSystemConfig.AppVersion over stale editor PhotonServerSettings
+ Verified 107/107 isolated selftests (Selftests #1-#91) with zero compiler warnings in HeavyObfuscator and Banana_Botter_Menu.dll

ADDED:
+ Player-Colored Wireframe ESP (FOR EVERYONE under Players -> Visuals & ESP and Players -> Lobby): through-wall mesh wireframe dynamically colored to each player's RGB color
+ Minecraft-Style Nametags (FOR EVERYONE under Players -> Visuals & ESP and Players -> Lobby): dark translucent plate with crisp drop shadow, procedural pixel-art Steam/Quest/Oculus/PC platform icons, color-coded FPS & Ping, Gorilla Tag 0-9 RGB color code, detected community mods, and through-wall toggle
+ 12 Public Profile, Mod-Checker Property & GTPlayerStats Features (FOR EVERYONE under Players -> Profile & Stats): Clean Vanilla Props Guard, 36-mod Custom Mod List Picker, Custom Mod Key Input, All-Mods Showcase, Bot Mod Tags & Platform Sync, Live Lobby Mod Checker Inspector, My Platform Tag, My Ranked Badge & ELO Override, Custom FPS / Target FPS / Ping Display, Spaz Stats, and Bot Custom Stats Sync

CHANGED:
+ Renamed mod menu plugin DLL from YellowBotMenu.dll to Banana_Botter_Menu.dll (BananaBotterInstaller.exe automatically removes any legacy YellowBotMenu.dll)
+ Moved Wireframe ESP, Minecraft Nametags, and all Profile & Stats controls out of Beta so everyone can use them
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.
