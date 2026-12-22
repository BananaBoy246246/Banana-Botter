# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.6.0)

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

## Highlights
- **One-Click Quick Installer (`BananaBotterInstaller.exe`)** -- Auto-detects Gorilla Tag (Steam & Oculus), installs official BepInEx 5 (x64) if missing, removes any legacy `YellowBotMenu.dll`, copies `Banana_Botter_Menu.dll` into `BepInEx\plugins\`, extracts `BotEngine.exe` + `Accounts\` into `Downloads\BananaBotter\`, checks/installs missing runtimes (VC++ 2015-2022 x64 / .NET 8), exports diagnostics ZIP packages, and optionally creates a Desktop shortcut.
- **Gorilla Tag 1.1.155 Ready** -- Updated live `AppVersion` and `MothershipDeploymentId` with automatic stale `config.json` upgrades and seamless Mothership/PlayFab token refreshes when future game updates roll out.
- **Wireframe ESP & Minecraft Nametags (For Everyone)** -- Through-wall skinned mesh wireframe tinted to each player's color plus crisp Minecraft-style nametags displaying pixel-art platform icons, FPS, Ping, `0-9` color code, and detected community mods.
- **Profile, Mod-Checker Properties & Stats Suite (For Everyone)** -- Clean Vanilla Props Guard, 36-mod picker, custom comma-separated mod key input, All-Mods Showcase, live Lobby Mod Checker Inspector, Platform tag override, Ranked Badge & ELO picker, custom FPS/Target FPS/Ping display overrides, Spaz Stats, and full bot syncing.
- **Fake Ghost BEES (Mode 9) & Massive Floating Gorilla Hand (Mode 109)** -- 4-phase arms-back nose-first Ghost BEES choreography with a 1-tap bright yellow `BEE` preset, plus a floating chunky Gorilla Tag hand mirroring your real hand position, rotation, and live Thumb/Index/Grip finger curls (Right, Left, or Dual Both Hands).
- **119+ Bot Formations & Construct Modes** -- Orbit, Follow, Walk Sim, Bipedal Linked Monke, Centaur, Mech, Sky Dragon, Punch Mod (Ragdoll), Wall-Climb Parkour, Rope Swing Orchestra, Moving Platform Ride, High-Five / Fist-Bump Greeters, Arcade Cabinet Squad, Ghost Shield Phalanx, Bubble & Cloud Parade, Shopping Cart Convoy, Cheer & Voting Squad, Zero-G Orbital Sphere, Parachute Drop Squad, Prop Hunt Freeze Statues, AI voice chat & trivia host, and more.
- **31+ Stage, Toy, Ghost Reactor & Super Infection FX [BETA]** -- Organized under dedicated `Band & Stage`, `Ghost & SI`, and `Toys & Props` chips with rate-limited cached-reflection triggers and loops.
- **412+ Emotes & Dances** -- Full `fn`, `atlasemotes` (with 3D body rotations), and `colossalemotes` built straight into `BotEngine.exe`, plus bundled soundboard audio and Bot Music DJ with beat-sync FX.
- **HUD, Camera, Themes & Custom Backdrops** -- Mini-Map Bot Radar (VR wrist / PC corner), Floating Mini HUD Bar, 3rd-Person Multi-Bot PiP Mosaic Camera, 28 themes, Custom Studio, and Custom Menu Backdrop Images (`BananaBotMenu\Backdrops\`).

## Files
- **`BananaBotterInstaller.exe`** -- Self-contained one-click Windows quick installer.
- **`Banana_Botter_Menu.dll`** -- BepInEx plugin for Gorilla Tag (`netstandard2.1`), with embedded live event assets and ultra obfuscation.
- **`BotEngine.exe`** -- Self-contained Windows x64 bot engine with all 412+ emotes, built-in soundboard MP3s, and required native runtime libraries compiled inside.
- **`RELEASE_NOTES.md`** -- Full changelog for the latest release (see the **Releases** tab to download the binaries).

## Install & Run
### Quick Install (Recommended)
1. Download **`BananaBotterInstaller.exe`** from the **Releases** tab.
2. Run it and click **Install Now**.
3. It automatically finds Gorilla Tag, installs official BepInEx 5 (x64) if needed, removes any old `YellowBotMenu.dll`, puts `Banana_Botter_Menu.dll` in `BepInEx\plugins\`, extracts `BotEngine.exe` to `Downloads\BananaBotter\`, and checks required runtimes.

### Manual Install
1. Remove any old `YellowBotMenu.dll` and copy `Banana_Botter_Menu.dll` into your Gorilla Tag `BepInEx\plugins\` folder.
2. Put `BotEngine.exe` in its own folder and run it directly -- no extra asset folders or DLLs required.
3. Add your own accounts inside `BotEngine.exe` (none are included in this release).

## Controls
- **PC:** Press **`Insert`** to open/close the in-game menu overlay.
- **VR:** Use the controller chord configured in the menu to open/close, poke or laser-point to click buttons, and grab the separate pulled-out keyboard when typing.
