# Banana Botter

Gorilla Tag mod menu, standalone Photon bot engine, and Windows installer.

## Repository Layout

| Path | Description |
| --- | --- |
| `BotModMenu/` | BepInEx 5 plugin (`Banana_Botter_Menu.dll`), VR/PC menu UI, emote wheel, Edge streamer, keybinds, and embedded player models |
| `PhotonBotsNET/` | Standalone .NET 8 bot engine (`BotEngine.exe`), formations, emotes, voice/TTS, and Unity facade/shim libraries |
| `Installer/` | Windows quick installer source that checks BepInEx and deploys the plugin and engine |

## Install

Copy `Banana_Botter_Menu.dll` from the latest [release](https://github.com/BananaBoy246246/Banana-Botter/releases/latest) into `Gorilla Tag\BepInEx\plugins\` and place `BotEngine.exe` in its own folder.

## Default Keybinds

- `INSERT`: toggle PC overlay menu
- `L-Ctrl + K`: open Setup -> Keybinds page (21 rebindable actions, `ESC` to cancel, `Backspace` to unbind/reset)
- `B`: emote wheel toggle (plays selected emote on release)
- `F8` / `RightShift` / `A+B+X+Y`: toggle VR floating menu

## Build From Source

Requires the .NET 8 SDK (and Gorilla Tag with BepInEx 5 installed for the menu plugin).

```powershell
# Build menu plugin (override GorillaTagDir if Steam is on another drive)
dotnet build BotModMenu/YellowBotMenu.csproj -c Release -p:SkipAutoDeploy=true "-p:GorillaTagDir=C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag"

# Build standalone BotEngine (unobfuscated)
dotnet publish PhotonBotsNET/engine/BotEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:ObfuscateBuild=false
```

## Latest Changes

```diff
Changelog vs. 1.10.5

ADDED:
+ Single-instance guard in BotEngine.exe that restores and focuses the existing window instead of colliding on duplicate launches
+ Startup crash logging (botengine_crash.log) and error dialog in BotEngine.exe so failures never exit silently

CHANGED:
+ BotBridgeClient now launches BotEngine.exe directly (UseShellExecute = false first) and strips Mark-of-the-Web Zone.Identifier streams before launch
+ OpenEngineGuiNow restores existing BotEngine GUI windows and ignores stale windowless processes

FIXED:
+ Isolated non-fatal MainForm startup steps (config, prefs, soundboard, watcher, HTTP deck) so corrupt local files or busy ports cannot stop BotEngine.exe from opening
+ Updated local BotEngine.exe deployment and removed a stale hardcoded fallback config path
```

### SHA-256 Checksums (v1.10.6)
```
da1c4e5e0ac73ff2fd7223d2f699d895c304f476710f456a479e8bc20fcce060  BotEngine.exe
4cdf73bae455933a96792c055bd17780105e85e9858866de7480d49bdf0f96c3  Banana_Botter_Menu.dll
```
