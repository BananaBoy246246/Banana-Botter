# Banana Botter -- Photon Bots & Console Menu for Gorilla Tag

Self-contained, ultra-obfuscated release package for **Gorilla Tag** with **no saved accounts** and **no personal data**.

## Latest Updates (v1.3.0)

```diff
FIXED:
+ Fixed --ultra obfuscated YellowBotMenu.dll Unity 6 Mono JIT OverflowException crash so the menu loads cleanly in-game
+ Fixed Stealth Snowball from My Hand remote visibility on unmodded clients (safe server timestamp, reliable throwable arming, scale range guard & dual-hand anchor)
+ Fixed Console ServerData asset URL alignment (assets-url / custom-assets-url) so remote console items load properly
+ Fixed Forest Train SizeChanger detection and enabled unmodded-visible Train Shrink sync pulse for both player and bots

ADDED:
+ Hyper-Speed Friendship Bracelet Particle Spam [BETA] (alternating L/R break+appear burst for bots & player)
+ Quest Score Badge Counter [BETA] (100 / 999 / 9999 / Live Counter via RPC_UpdateQuestScore)
+ Ranked Tier Badge Flex [BETA] (Bronze through Max 4000 ELO / Cycle Tiers via RPC_UpdateRankedInfo)
+ High-Five / Fist-Bump Fireworks Ring [BETA] (Mode 105 paired ring triggering vanilla hand explosions)
+ Lobby-Wide Snow Burst Wave & Snow Burst Target Gun [BETA] (Event 3 subcode 6 snow-puff gun & lobby ripple)
+ Critters Zone FX Spawner [BETA] (authority-safe Stun Explosion, Noise Maker, Sticky Deploy & Sticky Pop)

CHANGED:
+ Moved all FX spam tools and Hoverboard controls into the Beta tab
+ Upgraded Water Splash FX to Gorilla Tag max safe scale (1.0 scale, 0.5 radius)
+ Expanded Surface Hand-Tap FX to 10 surfaces (Snow, Ice, Crystal, Water, Metal, Wood, Leaves, Glass, Trampoline, Stone + Cycle All) at full particle intensity

REMOVED:
- Stump Console Status Board and In-Stump VR Headset FX
- SHA256SUMS.txt from GitHub releases
```

## Highlights
- **One-Click Quick Installer (`BananaBotterInstaller.exe`)** -- Auto-detects Gorilla Tag (Steam & Oculus), installs official BepInEx 5 (x64) if missing, copies `YellowBotMenu.dll` into `BepInEx\plugins\`, extracts `BotEngine.exe` + `Accounts\` into `Downloads\BananaBotter\`, checks/installs missing runtimes (VC++ 2015-2022 x64 / .NET 8), and optionally creates a Desktop shortcut.
- **412+ Emotes & Dances** -- Full `fn`, `atlasemotes` (with 3D body rotations), and `colossalemotes` built straight into `BotEngine.exe`, plus bundled soundboard audio.
- **100+ Bot Formations & Modes** -- Orbit, Follow, Walk Sim, Bipedal Linked Monke, Centaur, Mech, Sky Dragon, Punch Mod (Ragdoll), Wall-Climb Parkour, Rope Swing, Moving Platform Ride, High-Five Fireworks Ring, AI voice chat & trivia host, and more.
- **Stealth Hand Blaster** -- Bots tuck hidden underground within native Gorilla Tag validation range (`< 4.0m`) and fire staggered custom-tinted snowballs smoothly straight from your hand.
- **Unmodded-Visible Beta FX Suite** -- Hyper-Speed Friendship Bracelet Particle Spam, Quest Score Badge Counter, Ranked Tier Badge Flex, High-Five / Fist-Bump Fireworks Ring, Lobby-Wide Snow Burst Wave & Target Gun, authority-safe Critters Zone FX Spawner, max-scale Water Splash FX (1.0 / 0.5), 10-surface full-intensity Hand-Tap FX, and Geode Crystal Crack audio loop.
- **Dual-Protocol Console (`Event 68 + 69`)** -- Compatible admin networking with late-joiner sync, ServerData asset URL alignment, floating Admin Nameplates, stacked live screen notification feed, and dual-layer lightning/laser effects.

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
