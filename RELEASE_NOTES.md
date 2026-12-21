# Banana Botter v1.3.0

Self-contained, ultra-obfuscated release for Gorilla Tag (`YellowBotMenu.dll`, `BotEngine.exe`, and one-click `BananaBotterInstaller.exe`). No saved accounts or personal data are included.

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

## Downloads
Download `BananaBotterInstaller.exe`, `YellowBotMenu.dll`, and `BotEngine.exe` from this release.
