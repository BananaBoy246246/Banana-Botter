# Banana Botter v1.10.1

Self-contained, ultra-obfuscated release for Gorilla Tag (`Banana_Botter_Menu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

```diff
FIXED & IMPROVED:
+ 1-Day Auth Cache TTL: raised AuthCache TTL to 24 hours (1 day) and removed the 16-minute background cache re-check loop; live Steam sessions stay intact and game tokens refresh on-demand only if Photon explicitly rejects auth
+ 0.25s Join & Rejoin Retries: tightened all bot room-join retries, full/missing/ghost room retries, auto-reconnects, kick_rejoin, kick_rejoin_all, and Mode 120 in-process bot rejoins to 0.25s (with 5-second log throttling)
+ Fixed Mode 120 in-process reconnects to request a fresh single-use nonce from BotEngine via rejoin_needed without clearing the 1-day auth cache (with a 2.0s safety watchdog and no 3-attempt hard cap)
+ Accurate Joined Status: bots only report Joined once spawned and active inside a room (no stale Joined status before spawn or after room exit)
+ Upgraded classic Walk animation with smooth speed scaling (creep to sprint), a dedicated sideways strafe side-shuffle animation (zero leg crossover, widened arm balance), and a reversed backup animation, while keeping pure +-0.18m forward/back tracking, classic Slide, compact 0.34m whole-chest body positioning, and classic (165, 95, -5) leg head positioning
+ Fixed Mode 124 2-Bot Puppet Ride camera lock in both 1st-person and 3rd-person (tracks the actual rendered puppet rig with wall-safe SphereCast and velocity lead so the camera is never ahead of the puppet)
+ Fixed Mode 124 double-emote overwrite bug in Bot.cs and upgraded Take The L, Billy Bounce, and all Fortnite emotes for 1:1 fidelity from all sides (authentic L-hand finger pose, upright leg projection against torso lean, emote yaw sync, widened high-kick foot reach, and +-32 deg dance groove)
+ Mode 124 forward-knee IK, upright leg extension with microscopic standing bend, crouch bend, zero-floor-gap Sit/LieDown/straight ground Slide, and lockstep upper/lower pair synchronization (eliminating lag and body separation during movement and emotes)
+ Full-body floor emotes (The Worm, Pushups, Breakdance) grounded cleanly with rigidly welded upper/lower bodies and floor-pinned feet on standing emotes
+ Fixed emote Frame-0 freezes with persistent fallback timestamps, 0.65s sync watchdog, O(N) streamed curve evaluation, transform-only clip rotation, and removal of 5 broken intro-only stubs (409 verified emotes total)
+ Fixed silent emote audio in 2-Bot Puppet: split-audio Slot-0 fallback when Slot 1 voice is unavailable, non-disruptive Slot-0 mic isolation, 12s voice connect timeout with auto auth refresh on voice reconnect, and 30+ ZlothY audio mappings (including Toothless Dance, Spooky Scary Skeleton, Squash & Stretch, and Worm)
+ Verified zero client-sided bot overrides, zero PII leaks, zero warnings in Banana_Botter_Menu.dll, and 100% isolated empty-folder selftest pass (111/111) across Release, Obfuscated, and GitHub Release builds
```

## Downloads
Download `BananaBotterInstaller.exe`, `Banana_Botter_Menu.dll`, and `BotEngine.exe` from this release.

### SHA-256 Checksums
```
c856a9343f6eb699f86ecd746569d73a0da4553432dc291e23ff660e8e488074  BananaBotterInstaller.exe
d3826705bfcea913950249f6d70dac8218605cc64d473c0f4e98d62e8bacffbf  BotEngine.exe
ed031ea772ff2c25deb802e488b28273516c63e5b421b6c3b2607e298b2f70fc  Banana_Botter_Menu.dll
```
