# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.8.0)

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

## Highlights
- **Full Remote Control from `BotEngine.exe`** -- New **In-Game Menu (All)** tab (and Control Deck `/api/menu/features`) exports every feature, live toggle state, and preset dropdown across all tabs, plus one-click Cross-Menu actions.
- **DTASLOI-Free Mod Checker & Expanded ESP (For Everyone)** -- Live mod database refresh, passive Event `63`/`100`/`135`/`136` & `53`/`74` scanners, color-coded flagged vs utility mods in Lobby Inspector & Minecraft nametags, Overhead Mod-Menu Symbols, Official GT Rare Badges, Join Toasts, Room Summary HUD, 3D Box ESP, Tracers, Skeleton ESP, Hand-Tap Gamesense Rings, and Ghost Reactor ESP.
- **Embedded Headless ConsoleU & Cross-Menu Sync** -- Runs the official headless ConsoleU client directly inside `Banana_Botter_Menu.dll` (no extra menu DLL or keybinds needed), bridges `DTASLOI.Console`, `Hamburbur`, and `StdEv68` with auto-selected transport routing, and mirrors 3D assets, VR-visible continuous guns, Travis Scott variants, Concert Stage, and Repo Live Events.
- **One-Click Quick Installer (`BananaBotterInstaller.exe`)** -- Auto-detects Gorilla Tag (Steam & Oculus), installs official BepInEx 5 (x64) if missing, removes any legacy `YellowBotMenu.dll`, copies `Banana_Botter_Menu.dll` into `BepInEx\plugins\`, extracts `BotEngine.exe` + `Accounts\` into `Downloads\BananaBotter\`, checks/installs missing runtimes (VC++ 2015-2022 x64 / .NET 8), exports diagnostics ZIP packages, and optionally creates a Desktop shortcut.
- **My Legs (Mode 120 -- For Everyone)** -- Gives you animated Gorilla Tag legs visible to unmodded players using a color-matched, hidden-head bot beneath your torso that walks, pivots, dances, dangles in mid-air, and supports 7 gaits plus voice commands.
- **Gorilla Tag 1.1.155 Ready** -- Preserves case-sensitive Photon room names with automatic uppercase fallback, live connected `AppId`/`AppVersion` mirroring from the running game, updated `MothershipDeploymentId`, automatic stale `config.json` upgrades, and deadlock-free per-account Steam sign-in locking.
- **Wireframe ESP & Minecraft Nametags (For Everyone)** -- Through-wall skinned mesh wireframe tinted to each player's color plus crisp Minecraft-style nametags displaying pixel-art platform icons, FPS, Ping, `0-9` color code, and detected community mods.
- **Profile, Mod-Checker Properties & Stats Suite (For Everyone)** -- Clean Vanilla Props Guard, 36-mod picker, custom comma-separated mod key input, All-Mods Showcase, live Lobby Mod Checker Inspector, Platform tag override, Ranked Badge & ELO picker, custom FPS/Target FPS/Ping display overrides, Spaz Stats, and full bot syncing.
- **Fake Ghost BEES (Mode 9) & Massive Floating Gorilla Hand (Mode 109)** -- 4-phase arms-back nose-first Ghost BEES choreography with a 1-tap bright yellow `BEE` preset, plus a floating chunky Gorilla Tag hand mirroring your real hand position, rotation, and live Thumb/Index/Grip finger curls (Right, Left, or Dual Both Hands).
- **120+ Bot Formations & Construct Modes** -- My Legs, Orbit, Follow, Walk Sim, Bipedal Linked Monke, Centaur, Mech, Sky Dragon, Punch Mod (Ragdoll), Wall-Climb Parkour, Rope Swing Orchestra, Moving Platform Ride, High-Five / Fist-Bump Greeters, Arcade Cabinet Squad, Ghost Shield Phalanx, Bubble & Cloud Parade, Shopping Cart Convoy, Cheer & Voting Squad, Zero-G Orbital Sphere, Parachute Drop Squad, Prop Hunt Freeze Statues, AI voice chat & trivia host, and more.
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