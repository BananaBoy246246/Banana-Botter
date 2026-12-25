# Banana Botter v1.10.3

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
ADDED & IMPROVED:
+ Networked Player Models (Admin -> Models): NachoEngine-style FastIKFabric 2-bone arm IK with 4 built-in embedded models (Buff Gorilla, Monkus, Penguin Paradise, Yeeps Hide & Seek) plus 19 on-demand .gtmodel presets, GorillaTag/UberShader stereo rendering for both VR eyes, 1st-person local head scale guard, Gorilla color sync, and Self / Selected Target / All Players lobby modes synced via Event 69
+ Massive 14m Networked Christmas Tree Event (Admin -> Events): summons a ground-raycasted 14m pine tree right where the activator stands with 7 snow-capped tiers, rotating glowing star topper, 64 twinkling multicolor lights, 36 ornaments, 10 wrapped gifts with ribbons, falling snow particles, and procedural 3D Jingle Bells audio
+ Video / Phone URL Resolver & Floating Control GUI: clicking any video-capable asset (iPhone, Samsung Phone, Video Player, Media Player, TV, Netflix, or Cinema Screen) opens a YouTube / Hulu / search / direct MP4 URL prompt followed by a synced floating Screen Controller GUI (Play/Pause, -10s/+10s, Restart, Vol -/+, Mute, Loop, Size -/+, Move To Me, Stop Screen; detects Widevine DRM links)
+ Expanded Console Assets & Individual Holdable Modules: added 41 additional console assets and separated every holdable item in Admin -> Items into its own toggleable module

FIXED:
+ Seravyn Console Asset Alignment & Audio: fixed Noli Star RangedMusic to use Layer1/Layer2/Layer3 and NoliLayer1/NoliLayer2/NoliLayer3 looping audio, added direct player-hit detection and KillStar/BreakStar explosion SFX, fixed Mini Travis Right Hand placement with Sound/minitravis audio and 12 auto-started animators, added Basketball < 0.35m dunk-kick, matched Rainbow Sword and Pistol 5x transforms, and added Bait Menu (World Prop)
+ PC Emote Wheel Cleanup: always opens on Hold B and plays on Release B, removed Favorites Wheel, and kept the "Open Emote Wheel with B" toggle in Emotes and Settings
+ VR Scale With Player Fix: fixed UpdateVrFollowAndDrag so the main menu panel and wrist/head-follow offsets scale with player size alongside the arc side panels
+ Owner Banana Badge Cleanup: removed floating OWNER and BANANA text labels above the Owner Banana icon
+ Verified zero warnings across HeavyObfuscator and Banana_Botter_Menu.dll, zero illegal proxies, zero PII leaks, zero emojis, and 111/111 isolated selftests across Release, Obfuscated, and GitHub Release builds
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.

### SHA-256 Checksums
```
35766284897576bf4e995df5bdace6bd2fc4f7fe1577716c3ff657aaac807ec1  BananaBotterInstaller.exe
b96cb32f5a43fc715e5f7c1eacbad279f34be93937cc426b6b39c6708aa63b3a  BotEngine.exe
430f9710af769d7ce0f29b1d18d03c75fccc8a28a67b9166121b4b3e6afbe0fe  Banana_Botter_Menu.dll
```
