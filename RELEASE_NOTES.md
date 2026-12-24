# Banana Botter v1.10.2

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
FIXED & IMPROVED:
+ Grounded Standing Emotes: dampened non-acrobatic pitch/roll groove to +-6 deg (down from +-16 deg combined 22.5 deg tilt), tightened Mode 124 vertical body offset clamping to [-0.22m, +0.05m], and raised floor-pinning jumpFade threshold so Take The L, Billy Bounce, Electro Shuffle, Running Man, and other standing emotes stay firmly planted on the floor (acrobatic floor emotes unchanged)
+ Fixed Wrong Emote Audio: added cross-bundle audio overrides so JEFFREY EPSTEIN DANCING MEME (zloth) uses atlas:jeffreyepstein and SOCIAL CREDIT maps cleanly to atlas:socialcredit, added lushlifeintro audio mapping, hardened EmoteAudioPlayer.PlaySynced against rapid-switch races, and synced EmoteCatalogVersion refreshes on the PC Emote Wheel
+ Toggleable PC Emote Wheel (B Key): added "Open Emote Wheel with B" toggle in both the Emotes and Settings tabs (plus Emote Wheel Toggle Mode ON by default so B cleanly opens/closes without playing an emote and Space/Enter plays; Hold Mode remains available)
+ Verified zero remote VRRig client-sided overrides, zero warnings in Banana_Botter_Menu.dll, zero PII leaks, zero emojis, and 100% isolated empty-folder selftest pass (111/111) across Release, Obfuscated, and GitHub Release builds
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.

### SHA-256 Checksums
```
84c05f968189e411ded2c5430d95659722295ec01a0adde60cf1754b324f7279  BananaBotterInstaller.exe
b96cb32f5a43fc715e5f7c1eacbad279f34be93937cc426b6b39c6708aa63b3a  BotEngine.exe
ccddef14f4c346b927d1d7a5327a8898faa3504e20adee31bd5d8f2f41be6c3a  Banana_Botter_Menu.dll
```
