Changelog vs. 1.10.11

```diff
ADDED:
+ 6-Bot Legged Mech Armor as a Mode 124 Legged Puppet addition (inherits Puppet Ride, WalkSim WASD, Full-Body Tracking, Emotes, and Punch Ragdoll) + standalone Mode 137 (Idea credit: v30n666_alt2)
+ 12 new Combat, Ragdoll, Weapon & Formation modes (Modes 125-136): Legged Punchable Ragdoll, Legged Punch Beatdown, Bot Cannon, Bot Gatling Gun, Bot Fling, Tall Spider, Fullbox, Monkey Gun, Eagle, Orbit Wave, Line Up, and Circle + optional Legged Punchable overlay on Mode 124
+ Steam Guard Mobile 2FA "Enter a code instead" option on bot login (choose phone push approval or manual 5-char authenticator code, with automatic push-skip for SharedSecret accounts)
+ Puppet / WalkSim 1st Person (V) toggle in the Legs tab

FIXED:
+ Fixed 3rd-person camera in Unity 6 URP (RenderPipelineManager.beginCameraRendering + LateTick + Cinemachine/parent follow disable + camera depth priority) with pulled-back framing for the 6-Bot Mech
+ Fixed 1st-person camera to look directly out of the top bot's eyes across Puppet Ride, Puppet WalkSim, and 6-Bot Mech (with local top-bot head hiding on PC)
+ Polished 6-Bot Mech proportions: Bot 0 arms aligned down along Bot 1's waist armor, compact flanking shoulders, tucked pelvis leg truss, and shoulder-relative claw anchoring so crouching never distorts the arms
```

## Downloads
- **`BananaBotterInstaller.exe`** — One-click bundled installer containing both `Banana_Botter_Menu.dll` and `BotEngine.exe`.
- **`Banana_Botter_Menu.dll`** — BepInEx 5 plugin for `Gorilla Tag\BepInEx\plugins\`.
- **`BotEngine.exe`** — Standalone self-contained Windows x64 bot engine (all emotes & soundboard assets embedded).

## SHA-256 Checksums
```
5736133bdb27fe41e15d5f2604ff4f7c41b0c7e1a9e706c03a6baed74d113588  BananaBotterInstaller.exe
f2ff5ff3e9215795f4cf6bc2201fe73ddab7637fc1dbf29b0f8a97bd7114fc68  Banana_Botter_Menu.dll
743760526dcf277a3bd6ba8a175974d53e18cbb50fdf9d1a5497b9590a5649a5  BotEngine.exe
```