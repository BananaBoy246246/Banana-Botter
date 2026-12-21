# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.2.0)

```diff
ADDED:
+ One-click BananaBotterInstaller.exe (auto-detects Gorilla Tag, installs BepInEx 5 x64 if missing, installs plugin & BotEngine to Downloads, checks VC++/.NET runtimes)
+ Stealth Hand Blaster (hidden bots fire custom-tinted snowballs smoothly from your hand)
+ In-Stump VR Headset portal FX burst & loop (menu user + bots)
+ Native GTFX Suite: Geode Crystal Crack, Surface Hand-Tap particles/audio, Snow Burst Aura, Water Ripple Aura & Lightshow Combo
+ Dual-protocol Console networking (Event 68 + 69) with late-joiner sync & menu-color user detection
+ Floating GTConsole-style Admin Nameplates, stacked live screen notification feed & Stump Console Status Board
+ Ultra obfuscation (--ultra) across YellowBotMenu.dll, BotEngine.exe & BananaBotterInstaller.exe

CHANGED:
+ Upgraded HeavyObfuscator --ultra (12 string vault decoders, 10 call-proxy classes, 92% call proxying, deeper CFLOW, 3-key constant mutation, 120 decoy classes)
+ Improved Lightning Strike & Admin Laser to dual-layer beams with hit sparks and thunder tap audio
+ Expanded asset-* console commands (settransform, submove, smoothtp, settext, setvideo, settexture, setvolume, destroycolliders)

FIXED:
+ Train Shrink now stays small with zero teleporting or snap-back flicker
+ Wired previously stubbed remote console handlers (holotext, beacon, beacon_clear, holdablefx, fireworks, badge-icon)
+ Fixed mute/unmute to sync with Gorilla Tag scoreboard mute buttons and setfog/resetfog to drive ZoneShaderSettings
+ Cleaned up unused shrink-pulse state fields in BotEngine

REMOVED:
- Shrink teleport/pulse cycling and snap-back timers
- Unrequested fake muzzle flash and non-repo placeholder admin guns
- Legacy cluttered buttons on the wrist hand GUI
```

## Highlights
- **One-Click Quick Installer (`BananaBotterInstaller.exe`)** -- Auto-detects Gorilla Tag (Steam & Oculus), installs official BepInEx 5 (x64) if missing, copies `YellowBotMenu.dll` into `BepInEx\plugins\`, extracts `BotEngine.exe` + `Accounts\` into `Downloads\BananaBotter\`, checks/installs missing runtimes (VC++ 2015-2022 x64 / .NET 8), and optionally creates a Desktop shortcut.
- **412+ Emotes & Dances** -- Full `fn`, `atlasemotes` (with 3D body rotations), and `colossalemotes` built straight into `BotEngine.exe`, plus bundled soundboard audio.
- **100+ Bot Formations & Modes** -- Orbit, Follow, Walk Sim, Bipedal Linked Monke, Centaur, Mech, Sky Dragon, Punch Mod (Ragdoll), Wall-Climb Parkour, Rope Swing, Moving Platform Ride, AI voice chat & trivia host, and more.
- **Stealth Hand Blaster** -- Bots tuck hidden underground within native Gorilla Tag validation range (`< 4.0m`) and fire staggered custom-tinted snowballs smoothly straight from your hand.
- **Native GTFX Suite & Stump VR Headset FX** -- Rate-limited, unmodded-visible Geode Crystal Crack, Surface Hand-Tap particles/audio, Snow Burst Aura, Water Ripple Aura, GTFX Lightshow Combo, and In-Stump VR Headset portal FX.
- **Dual-Protocol Console (`Event 68 + 69`)** -- Compatible admin networking with late-joiner sync, floating Admin Nameplates, stacked live screen notification feed, Stump Console Status Board, and dual-layer lightning/laser effects.

## Files
- **`BananaBotterInstaller.exe`** -- Self-contained one-click Windows quick installer.
- **`YellowBotMenu.dll`** -- BepInEx plugin for Gorilla Tag (`netstandard2.1`), with embedded live event assets and ultra obfuscation.
- **`BotEngine.exe`** -- Self-contained Windows x64 bot engine with all 412+ emotes, built-in soundboard MP3s, and required native runtime libraries compiled inside.
- **`SHA256SUMS.txt`** -- SHA-256 verification checksums for all release binaries.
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

## Verification
Compare downloaded files against `SHA256SUMS.txt`:
```powershell
Get-FileHash .\BananaBotterInstaller.exe, .\YellowBotMenu.dll, .\BotEngine.exe -Algorithm SHA256
```
