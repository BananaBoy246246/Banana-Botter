# PhotonBotsNET

C# (.NET 8) in-process Photon bot engine for Gorilla Tag, used by the External Photon Bots feature in ii's Stupid Menu.

Each bot authenticates with its own Steam account through the real Steam -> Mothership -> PlayFab -> Photon chain (SteamKit2), joins a Photon room as a Player Network Controller rig, serializes its body, and speaks through Photon Voice (Opus 16 kHz mono, event 202/203 on channel 2). Logins are cached per account so Steam is only hit once per session.

The engine runs as a small sidecar process the menu launches; it talks to the game over a newline-delimited JSON TCP socket (default `127.0.0.1:17322`).

## Layout

- `engine/` — the bot engine (`BotEngine.csproj`, net8.0). `Auth.cs` (Steam/Mothership/PlayFab/CachePlayFabId + auth cache), `Bot.cs` (PUN connection, rig spawn, serialization, movement), `Voice.cs` (Photon Voice + Opus mic pipeline), `Program.cs` (TCP control loop), `State.cs` (state DTOs).
- `shim/` + `facade/` — minimal UnityEngine shims so the Photon client assemblies load headless (no Unity runtime needed).
- `build.ps1` — builds `BotEngine.exe` and packages `BotEngine.zip`.

## Build

```
pwsh ./build.ps1
```

Requires the .NET 8 SDK. Output `BotEngine.zip` is uploaded to the menu server at `Resources/Server/PhotonBots/BotEngine.zip`.

## Accounts

Drop Steam Desktop Authenticator `.maFile` files (with a `password` key) into the engine's `Accounts` folder. A saved `Session.RefreshToken` is preferred over the password to avoid Steam logon rate limits.
