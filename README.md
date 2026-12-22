# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.7.0)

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

## Highlights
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