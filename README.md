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
Changelog vs. 1.10.4

ADDED:
+ Full open-source repository release for BotModMenu, PhotonBotsNET, and Installer
+ Interactive keybinds menu on L-Ctrl + K (Setup -> Keybinds) supporting 21 rebindable actions with live capture, ESC cancel, and Backspace reset
+ Portable GorillaTagDir MSBuild configuration and Directory.Build.props

CHANGED:
+ Published unobfuscated Banana_Botter_Menu.dll and BotEngine.exe builds
+ Renamed fused two-bot puppet mode to Legged Puppet (2 Bots) and cleaned HUD, nametag, and console labels
+ Upgraded Bipedal Monke formations to use the fused leg rig, hip-tucked head placement, ground-aligned sit/slide poses, and walk scaling

FIXED:
+ Fixed upper arm counter-swing direction in Bipedal Monke walk cycles
+ Updated Bipedal Monke and scaled bipedal selftest assertions for the fused rig geometry
```

### SHA-256 Checksums (v1.10.5)
```
e5c0798d615c7cb7bbe05f746a1fcdae75b468452bda33c6c1c44b20b3f8d0ac  BotEngine.exe
19ca5c75de46a29ebc20fadf4d8cf0c42d15069859715a963b4b8e5ed419eda5  Banana_Botter_Menu.dll
```
