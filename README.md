# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.4.0)

```diff
FIXED:
+ Fixed Golden Sparkles (My Gold Pulse & Bots Gold Pulse [BETA]) visibility on local and remote rigs (MirrorOnly layer fix, particle clear-before-replay, CosmeticsController sync trigger & safe replay cadence)

ADDED:
+ Custom Projectile Color [BETA] with 11 modes (Match Bot Color, Custom RGB, Rainbow, White, Banana Gold, Crimson Fire, Electric Cyan, Toxic Lime, Hot Pink, Midnight Purple, Strobe Random) and live RGB picker across bot launchers, Mode 5 Stealth From My Hand (hidden blaster), held throwables, local throws, and Impact Burst
+ 19 Unmodded-Visible World FX [BETA] (Status Particle Aura, Gold Wave Choreography, Quest Points Chime, Magic Cauldron Splash, Self-Only Instrument Riff, Ambient Hand-Tap Beatbox, Stilt Tap Sparkles, VStump Teleport VFX, Free Kiosk Celebration, Material Cycler Wave, Ballista Fire, Barrel Cannon Blast, Whack-a-Mole Start, Non-Cosmetic Hand Item Flash, authority-guarded Guardian Shockwave, authority-guarded Soda Bubble Burst, Tappable Crystal Idol Pulse, Flag Color Cycle, Rainbow Impact Burst)
+ New Bot Construct Modes: Bot Escalator / Staircase, 3D Rotating Cube Cage, Bot Swarm Wings, and Bot Giant Hand Puppet
+ Mini-Map Bot Radar (VR wrist / PC corner), Floating Mini HUD Bar, and 3rd-Person Multi-Bot PiP Mosaic Camera
+ 5 New Material Menu Themes (Obsidian Gold, Netherite Ember, Prismarine Ocean, Amethyst Crystal, Bamboo Moss)
+ Direct-URL Cinema Screen support (including authenticated streaming sessions via host browser), Bot Music DJ & Beat-Sync FX, Browser BotDeck Remote Control Server, and Installer Diagnostics ZIP export

CHANGED:
+ Expanded BotEngine self-test verification suite to 101 passing checks
```

## Highlights
- **One-Click Quick Installer (`BananaBotterInstaller.exe`)** -- Auto-detects Gorilla Tag (Steam & Oculus), installs official BepInEx 5 (x64) if missing, copies `YellowBotMenu.dll` into `BepInEx\plugins\`, extracts `BotEngine.exe` + `Accounts\` into `Downloads\BananaBotter\`, checks/installs missing runtimes (VC++ 2015-2022 x64 / .NET 8), exports diagnostics ZIP packages, and optionally creates a Desktop shortcut.
- **Custom Projectile Color [BETA]** -- 11 color modes plus a live RGB picker wired into all bot projectile launchers, Mode 5 Stealth From My Hand (hidden blaster), held throwables, local throws, and Impact Burst.
- **412+ Emotes & Dances** -- Full `fn`, `atlasemotes` (with 3D body rotations), and `colossalemotes` built straight into `BotEngine.exe`, plus bundled soundboard audio and Bot Music DJ with beat-sync FX.
- **100+ Bot Formations & Construct Modes** -- Orbit, Follow, Walk Sim, Bipedal Linked Monke, Centaur, Mech, Sky Dragon, Punch Mod (Ragdoll), Wall-Climb Parkour, Rope Swing, Moving Platform Ride, High-Five Fireworks Ring, Bot Escalator / Staircase, 3D Rotating Cube Cage, Bot Swarm Wings, Bot Giant Hand Puppet, AI voice chat & trivia host, and more.
- **Stealth Hand Blaster** -- Bots tuck hidden underground within native Gorilla Tag validation range (`< 4.0m`) and fire staggered custom-tinted snowballs smoothly straight from your hand.
- **Unmodded-Visible World FX [BETA] Suite** -- Golden Sparkles (fixed for local & remote rigs), Status Particle Aura, Gold Wave Choreography, Quest Points Chime, Magic Cauldron Splash, Self-Only Instrument Riff, Ambient Hand-Tap Beatbox, Stilt Tap Sparkles, VStump Teleport VFX, Free Kiosk Celebration, Material Cycler Wave, Ballista Fire, Barrel Cannon Blast, Whack-a-Mole Start, Non-Cosmetic Hand Item Flash, authority-guarded Guardian Shockwave & Soda Bubble Burst, Tappable Crystal Idol Pulse, Flag Color Cycle, Rainbow Impact Burst, Hyper-Speed Friendship Bracelet Particle Spam, Quest Score Badge Counter, Ranked Tier Badge Flex, Snow Burst Wave & Target Gun, Water Splash FX, and 10-surface Hand-Tap FX.
- **HUD, Camera & Material Themes** -- Mini-Map Bot Radar (VR wrist / PC corner), Floating Mini HUD Bar, 3rd-Person Multi-Bot PiP Mosaic Camera, 28 themes including 5 new material themes (Obsidian Gold, Netherite Ember, Prismarine Ocean, Amethyst Crystal, Bamboo Moss), and Custom Studio.
- **Remote Control & Cinema Screen** -- Browser BotDeck Remote Control Server, direct-URL Cinema Screen (including authenticated streaming sessions via host browser), and Dual-Protocol Console (`Event 68 + 69`).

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
