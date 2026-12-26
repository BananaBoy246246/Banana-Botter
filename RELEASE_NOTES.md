# Banana Botter v1.10.6

Open-source release with unobfuscated `Banana_Botter_Menu.dll` and `BotEngine.exe`. No accounts, tokens, or personal data are included.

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

## Downloads
Download `Banana_Botter_Menu.dll` and `BotEngine.exe` from this release.

### SHA-256 Checksums
```
da1c4e5e0ac73ff2fd7223d2f699d895c304f476710f456a479e8bc20fcce060  BotEngine.exe
4cdf73bae455933a96792c055bd17780105e85e9858866de7480d49bdf0f96c3  Banana_Botter_Menu.dll
```
