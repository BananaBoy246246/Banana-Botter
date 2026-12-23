# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.9.1)

```diff
FIXED:
+ Fixed bots disconnecting/getting kicked when entering Stump, City, or changing maps inside private rooms (sameRoom now compares room/region/joinOnly case-insensitively instead of respawning on zone changes)
+ Fixed Photon Cloud & MonkeAgent kicks on Mode 120 leg bot (safe 28 Hz Slot 0 wire cap, calmer reliable Event 206 keyframes, 35ms-gated FlushLegBotImmediate, 2.5s color RPC cooldown, genuine-only teleport bursts)
+ Buried Mode 120 leg bot head deep behind chest wall (Euler(35, 0, 180) + local (0, -0.14, -0.04) tuck) so face/mouth never z-fight or poke through
+ Aligned Mode 120 leg bot coaxially with main body (fwdBias 0.00f), lowered height (topGap 0.48f, crouch/land 0.38f), kept Baseball Slide anchored below hips (-0.34f, pitch -22 deg, floor-level feet), and forced exact player fur color code matching
+ Fixed flailing walk/sprint leg animations by calibrating bipedal cadence (1.05-1.75 Hz walk, 1.6-2.45 Hz sprint), removing lateral hip sway, and keeping strides inside natural IK reach
+ Added WalkSim center-screen FPS mouse lock on PC (automatically unlocks when opening the Insert GUI, B Emote Wheel, or text input) and V key 1st-person / 3rd-person camera toggle
+ Fixed WalkSim 1st-person (V) black screen on PC by snapping the desktop camera with Cinemachine disabled and MirrorOnly masked out instead of deactivating thirdPersonCamera
+ Fixed post-emote stuck tilted head on non-VR PC by capturing/restoring VRRig.LocalRig.head.rigTarget.localRotation, stopping BotEngine emotes on WASD cancel, and keeping zero roll on solo emote turn-back
+ Fixed WalkSim + Mode 120 animations (natural hip-height upper arms with zero jump bunny ears, raised walk/sprint leg extension eliminating crab knees, matched slide/crouch torso pitch and forward tuck hiding bot chest)
+ Verified 110/110 isolated BotEngine selftests and Installer selftests with zero warnings in HeavyObfuscator and Banana_Botter_Menu.dll
```

## Highlights
- **Full Remote Control from `BotEngine.exe`** -- New **In-Game Menu (All)** tab (and Control Deck `/api/menu/features`) exports every feature, live toggle state, and preset dropdown across all tabs, plus one-click Cross-Menu actions.
- **DTASLOI-Free Mod Checker & Expanded ESP (For Everyone)** -- Live mod database refresh, passive Event `63`/`100`/`135`/`136` & `53`/`74` scanners, color-coded flagged vs utility mods in Lobby Inspector & Minecraft nametags, Overhead Mod-Menu Symbols, Official GT Rare Badges, Join Toasts, Room Summary HUD, 3D Box ESP, Tracers, Skeleton ESP, Hand-Tap Gamesense Rings, and Ghost Reactor ESP.
- **Embedded Headless ConsoleU & Cross-Menu Sync** -- Runs the official headless ConsoleU client directly inside `Banana_Botter_Menu.dll` (no extra menu DLL or keybinds needed), bridges `DTASLOI.Console`, `Hamburbur`, and `StdEv68` with auto-selected transport routing, and mirrors 3D assets, VR-visible continuous guns, Travis Scott variants, Concert Stage, and Repo Live Events.
- **One-Click Quick Installer (`BananaBotterInstaller.exe`)** -- Auto-detects Gorilla Tag (Steam & Oculus), installs official BepInEx 5 (x64) if missing, removes any legacy `YellowBotMenu.dll`, copies `Banana_Botter_Menu.dll` into `BepInEx\plugins\`, extracts `BotEngine.exe` + `Accounts\` into `Downloads\BananaBotter\`, checks/installs missing runtimes (VC++ 2015-2022 x64 / .NET 8), exports diagnostics ZIP packages, and optionally creates a Desktop shortcut.
- **My Legs & WalkSim (Mode 120 -- Beta Only)** -- Gives you animated Gorilla Tag legs visible to unmodded players (and networked Hamburbur/ZlothY `LegsNotArms`) with 1:1 zero-delay local lockstep, instant `lp` pose sync, Priority Slot 0 wire rate, walk/sprint/crouch/baseball-slide/jump animations, 7 gaits, and voice commands.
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

## Credits
- **Local AI Voice Assistant:** **NullAgent by Toast** ([github.com/toasta-xx/AI-LIB](https://github.com/toasta-xx/AI-LIB)) — runs Llama 3.2 3B (llama.cpp) and Whisper.cpp locally on your PC with no API keys. See `BotModMenu/NullAgentLib/LICENSE` and `TRADEMARK.md` for full attribution terms.