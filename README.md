# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.5.0)

```diff
ADDED:
+ Fake Ghost BEES (Mode 9) + 1-Tap Preset: arms-back nose-first glide, synchronized hovering row, tight converging face dive-swoops, high sky spiral, eerie upright perch stare, bright Bee Yellow theme, and 'BEE' nickname preset
+ Massive Floating Gorilla Tag Hand (Mode 109): chunky floating Gorilla Tag hand in the air mirroring your real hand delta, rotation, and live Thumb / Index / Grip finger curls, plus Right / Left / Dual Both Hands, Scale, and Air Height controls
+ 31 Beta World, Stage, Toy, Ghost Reactor & Super Infection FX features under new Band & Stage, Ghost & SI, and Toys & Props chips (Paper Plane Squadron, Artillery Cannon, Photo Booth, Social Camera Director, Arcade Cabinet, GR Flash/Lantern/Shield, SI Zipline/Wing/Teleporter/Dash Yo-Yo, Spinner Turbo, Metro Spotlights, Bubble & Cloud Parade, Party Horn & Wizard Staff, Wearable State Lightshow, Guitar & Drum Jam Band, Toy Car Fleet, Fishing & Fish Flock, Butterfly & Bee Swarm Director, Kite & Pinwheel Wind, Shopping Cart Derby, Second-Look Skeleton, X-Ray Skeleton, Ghost Pal, Battery Charger Crank, ID Card Scanner, Geode ATM & Builder Kiosk visual sparkle, Flag Cauldron Wave, Voting Card Applause, Finger Flag Twirl, and World Clock Sweep)
+ 8 New Bot Formation Modes (Modes 112-119): Arcade Cabinet Squad, Ghost Shield Phalanx, Bubble & Cloud Parade, Shopping Cart Convoy, Cheer & Voting Squad, Zero-G Orbital Sphere, Parachute Drop Squad, and Prop Hunt Freeze Statues
+ All-Map SizeChanger Scanner (auto-scans SizeChanger & NativeSizeVolume masks in the loaded map), Size-Reactive Movement, Zero-G & Radial Planet Gravity, Max-Slip Ice Skating / Super-Sticky Climb, Bubble Gum Pop, Hand FX & Sticky Slap, Parachute & Paintbrawl Balloons, and Prop Hunt & Material Mirror FX
+ Networked World & Rig Suite: High-Five / Fist-Bump Greeters (Mode 110), Bot Rope Swing Orchestra (Mode 111), Player Effect & Balloon Pop Guns, Giant Growing Snowballs, Monke Blocks Paint & BuilderResizeWatch Size, RC Bumper, Ghost Lab Doors, and Owner-Only SS Size Changer (VR Right Trigger Grow / Grip Shrink / A Reset) + Bot Scale Orchestra

FIXED:
+ Fixed Golden Sparkles (My Gold Pulse / Bots Gold Pulse / Gold Wave) reflection access and local particle visibility
+ Hardened BotEngine & YellowBotMenu with 105 passing isolated selftests (Selftests #1-#89) and zero compiler warnings

CHANGED:
+ Organized Beta tab with dedicated Band & Stage, Ghost & SI, and Toys & Props filter chips
```

## Highlights
- **One-Click Quick Installer (`BananaBotterInstaller.exe`)** -- Auto-detects Gorilla Tag (Steam & Oculus), installs official BepInEx 5 (x64) if missing, copies `YellowBotMenu.dll` into `BepInEx\plugins\`, extracts `BotEngine.exe` + `Accounts\` into `Downloads\BananaBotter\`, checks/installs missing runtimes (VC++ 2015-2022 x64 / .NET 8), exports diagnostics ZIP packages, and optionally creates a Desktop shortcut.
- **Fake Ghost BEES (Mode 9) & Massive Floating Gorilla Hand (Mode 109)** -- 4-phase arms-back nose-first Ghost BEES choreography with a 1-tap bright yellow `BEE` preset, plus a floating chunky Gorilla Tag hand mirroring your real hand position, rotation, and live Thumb/Index/Grip finger curls (Right, Left, or Dual Both Hands).
- **119+ Bot Formations & Construct Modes** -- Orbit, Follow, Walk Sim, Bipedal Linked Monke, Centaur, Mech, Sky Dragon, Punch Mod (Ragdoll), Wall-Climb Parkour, Rope Swing Orchestra, Moving Platform Ride, High-Five / Fist-Bump Greeters, Arcade Cabinet Squad, Ghost Shield Phalanx, Bubble & Cloud Parade, Shopping Cart Convoy, Cheer & Voting Squad, Zero-G Orbital Sphere, Parachute Drop Squad, Prop Hunt Freeze Statues, AI voice chat & trivia host, and more.
- **31+ Stage, Toy, Ghost Reactor & Super Infection FX [BETA]** -- Organized under dedicated `Band & Stage`, `Ghost & SI`, and `Toys & Props` chips with rate-limited cached-reflection triggers and loops.
- **All-Map SizeChanger Scanner & Rig Modifiers** -- Auto-discovers `SizeChanger` and `NativeSizeVolume` masks in loaded maps, plus Size-Reactive Movement, Zero-G & Radial Planet Gravity, Max-Slip Ice Skating / Super-Sticky Climb, Bubble Gum Pop, Hand FX & Sticky Slap, Parachute & Paintbrawl Balloons, Prop Hunt & Material Mirror FX, and Owner-Only SS Size Changer + Bot Scale Orchestra.
- **Custom Projectile Color [BETA] & Stealth Hand Blaster** -- 11 color modes plus a live RGB picker wired into all bot projectile launchers, Mode 5 Stealth From My Hand, held throwables, local throws, and Impact Burst.
- **412+ Emotes & Dances** -- Full `fn`, `atlasemotes` (with 3D body rotations), and `colossalemotes` built straight into `BotEngine.exe`, plus bundled soundboard audio and Bot Music DJ with beat-sync FX.
- **HUD, Camera, Themes & Custom Backdrops** -- Mini-Map Bot Radar (VR wrist / PC corner), Floating Mini HUD Bar, 3rd-Person Multi-Bot PiP Mosaic Camera, 28 themes, Custom Studio, and Custom Menu Backdrop Images (`BananaBotMenu\Backdrops\`).
- **Remote Control & Cinema Screen** -- Browser BotDeck Remote Control Server, direct-URL Cinema Screen, and Dual-Protocol Console (`Event 68 + 69`).

## Files
- **`BananaBotterInstaller.exe`** -- Self-contained one-click Windows quick installer.
- **`YellowBotMenu.dll`** -- BepInEx plugin for Gorilla Tag (`netstandard2.1`), with embedded live event assets and ultra obfuscation.
- **`BotEngine.exe`** -- Self-contained Windows x64 bot engine with all 412+ emotes, built-in soundboard MP3s, and required native runtime libraries compiled inside.
- **`RELEASE_NOTES.md`** -- Full changelog for the latest release (see the **Releases** tab to download the binaries).

## Install & Run
### Quick Install (Recommended)
1. Download **`BananaBotterInstaller.exe`** from the **Releases** tab.
2. Run it and click **Install Now**.
3. It automatically finds Gorilla Tag, installs official BepInEx 5 (x64) if needed, puts `YellowBotMenu.dll` in `BepInEx\plugins\`, extracts `BotEngine.exe` to `Downloads\BananaBotter\`, and checks required runtimes.

### Manual Install
1. Copy `YellowBotMenu.dll` into your Gorilla Tag `BepInEx\plugins\` folder.
2. Put `BotEngine.exe` in its own folder and run it directly -- no extra asset folders or DLLs required.
3. Add your own accounts inside `BotEngine.exe` (none are included in this release).

## Controls
- **PC:** Press **`Insert`** to open/close the in-game menu overlay.
- **VR:** Use the controller chord configured in the menu to open/close, poke or laser-point to click buttons, and grab the separate pulled-out keyboard when typing.
