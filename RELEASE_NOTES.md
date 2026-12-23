# Banana Botter v1.8.0

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
FIXED:
+ VR stereo visibility for 3D admin held items, guns, and props (forced Default layer 0 across children and URP/UberShader shader remap preserving textures and colors)
+ Continuous 3D gun firing, animation restart from frame 0, sequence-safe pistol reset, pitch-jittered audio fallbacks, and throttled Event 68/ConsoleU gun animation + sound sync
+ Cross-menu Event 68 wire formats (setmaterial, setfog, weather, platf, togglemenu, asset-spawn prefab resolution), full-room broadcast on Filter 0, boosted fling velocity, and Photon outgoing flushes
+ Overhead symbol reflection initialization order and full-RGB sprite overlay shader fix
+ Verified 110/110 isolated BotEngine selftests and Installer selftests with zero warnings in HeavyObfuscator and Banana_Botter_Menu.dll

ADDED:
+ DTASLOI-Free mod checker integration (seeded public database + live startup refresh, passive Event 63/100/135/136 and 53/74 scanners, color-coded flagged vs utility mods in Lobby Inspector and Minecraft nametags, Flagged Menu Join Toast)
+ Public Overhead Mod-Menu Symbols (with DTASLOI, Gemstone, Flagged, Hamburbur, ii Stupid, ii Reborn & more), Official GT Rare Badges + Join Toast, Room & Mod Summary HUD, 3D Box ESP, Tracers, Skeleton ESP, Hand-Tap Gamesense Rings, and Ghost Reactor ESP
+ Embedded headless ConsoleU client directly inside Banana_Botter_Menu.dll (no external menu DLL or keybinds needed in BepInEx/plugins) + DTASLOI.Console.Console, Hamburbur, and StdEv68 bridge with auto-selected cross-menu transport routing
+ Live Event cross-menu mirroring (Travis Scott variants, Concert Stage, and Repo Live Events visible to other Console 68 / ConsoleU users)
+ New "In-Game Menu (All)" tab in BotEngine.exe (plus Control Deck /api/menu/features) to search, toggle, run, and change presets for every in-game menu feature directly from BotEngine
+ Live lobby room code, player count, region, game mode, host status, bot count, mod count, and ping telemetry for Banana Bot Watcher

CHANGED:
+ Upgraded Lobby Mod Checker (default ON) and Minecraft nametags to list exact detected menus, custom property mods, and official GT rare badges
+ Auto-kick and Cross-Menu actions automatically pick the matching transport (Bot rejoin, Ev69, ConsoleU+Ev68, Ev68, or Auto)
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.
