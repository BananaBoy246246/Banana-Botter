Changelog vs. 1.10.10

```diff
ADDED:
+ Re-added bundled one-click BananaBotterInstaller.exe (self-contained with latest Banana_Botter_Menu.dll and BotEngine.exe, automatic Steam detection, BepInEx 5 check/install, and SHA-256 verification)
+ Quest 3 / Quest 3S Full-Body Tracking via Virtual Desktop forwarded trackers and Meta AI leg tracking with persistent T-pose trigger calibration, VRChat-style dual-joystick movement, and finger tracking on the top bot
+ Legged Fortnite Live Events and full multi-act concert choreography (Travis Scott, Juice WRLD, Fortnite Remix, Hatsune Miku, Marshmello, Ariana Grande, The Weeknd, and Drake Out of Time)
+ New Snake (L), Dog 4-Leg (J), and Bird (O) leg modes with locked joint IK and flat wing flapping
+ WalkSim WASD Puppet Spider mode that leaves VR player movement unaffected
+ Always-on player color code sync across lobby players
+ Local small-LLM AI Mode via Ollama (qwen2.5:0.5b / llama3.2:1b) with real-time A* pathfinding, AI Mode confirmation warning modal, and toggleable AI Logging GUI (F7)

CHANGED:
+ Embedded emote bundles directly inside BotEngine.exe so only the .exe and .dll (or bundled installer) are required
+ Completely removed legacy NullAgent / NullAgentLib code and payloads
+ Live events now start at the player's location without forcing the local player to mimic the bot's top half
+ Unslopped the top-right Room Joiner HUD layout and styling

FIXED:
+ Fixed Dog hind-leg IK pole locking, Bird horizontal rotation/flap amplitude, and Snake tucked arm alignment
+ Fixed local player rig/WASD movement stopping during bot emotes and concerts
+ Fixed clean rig restoration when disabling Full-Body Tracking
+ Fixed spider crawling animations and unintended auto-jumping off surfaces
```

## Downloads
- **`BananaBotterInstaller.exe`** — One-click bundled installer containing both `Banana_Botter_Menu.dll` and `BotEngine.exe`.
- **`Banana_Botter_Menu.dll`** — BepInEx 5 plugin for `Gorilla Tag\BepInEx\plugins\`.
- **`BotEngine.exe`** — Standalone self-contained Windows x64 bot engine (all emotes & soundboard assets embedded).

## SHA-256 Checksums
```
e81aad57092d1edf50a48da6499139566285dae06914a63f177ac366734881d8  BananaBotterInstaller.exe
532c7bb665ea29a5fab58aabff6e10e5551d428d3d92a94c82644f3c5cd4b268  Banana_Botter_Menu.dll
ce2093e855de4448f2b10c83bd84f1cdef701b3536eef07e545fe75ba940b610  BotEngine.exe
```
