# Banana Botter v1.2.0

Self-contained, ultra-obfuscated release for Gorilla Tag (`YellowBotMenu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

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

## Downloads & Verification
Attach/download `BananaBotterInstaller.exe`, `YellowBotMenu.dll`, `BotEngine.exe`, and `SHA256SUMS.txt` from this release. Verify integrity in PowerShell:
```powershell
Get-FileHash .\BananaBotterInstaller.exe, .\YellowBotMenu.dll, .\BotEngine.exe -Algorithm SHA256
```
