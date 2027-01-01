# Banana Botter

Gorilla Tag mod menu, standalone Photon bot engine, and Windows installer.

## Repository Layout

| Path | Description |
| --- | --- |
| `BotModMenu/` | BepInEx 5 plugin (`Banana_Botter_Menu.dll`), VR/PC menu UI, emote wheel, Full-Body Tracking, AI Logging GUI, keybinds, and embedded player models |
| `PhotonBotsNET/` | Standalone .NET 8 bot engine (`BotEngine.exe`), formations, embedded emotes/concerts, local Ollama AI brain, voice/TTS, and Unity facade/shim libraries |
| `Installer/` | Windows quick installer source that checks BepInEx and deploys the bundled plugin and engine |

## Install

**Option 1 (Recommended):** Download and run **`BananaBotterInstaller.exe`** from the latest [release](https://github.com/BananaBoy246246/Banana-Botter/releases/latest). It auto-detects Gorilla Tag, installs BepInEx 5 if missing, and extracts both `Banana_Botter_Menu.dll` and `BotEngine.exe`.

**Option 2 (Manual):** Copy `Banana_Botter_Menu.dll` into `Gorilla Tag\BepInEx\plugins\` and place `BotEngine.exe` in its own folder (all emote bundles and soundboard assets are built in).

## Default Keybinds

- `INSERT`: toggle PC overlay menu
- `L-Ctrl + K`: open Setup -> Keybinds page (rebindable actions, `ESC` to cancel, `Backspace` to unbind/reset)
- `B`: emote wheel toggle (plays selected emote on release)
- `F7`: toggle AI Mode Logging GUI
- `I` / `L` / `J` / `O`: Spider / Snake / Dog 4-Leg / Bird modes
- `F8` / `RightShift` / `A+B+X+Y`: toggle VR floating menu

## Build From Source

Requires the .NET 8 SDK (and Gorilla Tag with BepInEx 5 installed for the menu plugin).

```powershell
# Build menu plugin (override GorillaTagDir if Steam is on another drive)
dotnet build BotModMenu/YellowBotMenu.csproj -c Release -p:SkipAutoDeploy=true "-p:GorillaTagDir=C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag"

# Build standalone BotEngine (unobfuscated)
dotnet publish PhotonBotsNET/engine/BotEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:ObfuscateBuild=false

# Build bundled one-click installer (expects Release\Banana_Botter_Menu.dll and Release\BotEngine.exe)
dotnet publish Installer/BananaBotterInstaller.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:ObfuscateBuild=false
```

## Latest Changes

```diff
Changelog vs. 1.10.10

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

### SHA-256 Checksums (v1.10.11)
```
e81aad57092d1edf50a48da6499139566285dae06914a63f177ac366734881d8  BananaBotterInstaller.exe
532c7bb665ea29a5fab58aabff6e10e5551d428d3d92a94c82644f3c5cd4b268  Banana_Botter_Menu.dll
ce2093e855de4448f2b10c83bd84f1cdef701b3536eef07e545fe75ba940b610  BotEngine.exe
```
